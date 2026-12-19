import http from 'node:http';
import WebTorrent from 'webtorrent';
import { pipeline } from 'node:stream';
const client = new WebTorrent();
const sessions = new Map();
const bind = process.env.BIND_ADDRESS || '127.0.0.1';
const port = Number(process.env.PORT || 11347);
const video = /\.(mp4|m4v|mkv|webm|avi|mov)$/i;
function prepare(hash) {
  if (sessions.has(hash)) return sessions.get(hash);
  if (sessions.size >= 4) throw new Error('Server session limit reached');
  const pending = new Promise((resolve,reject) => {
    const torrent = client.add('magnet:?xt=urn:btih:'+hash, { deselect: true }, t => {
      clearTimeout(timer); resolve(t);
    });
    const timer = setTimeout(() => { torrent.destroy(); reject(new Error('Metadata timeout')); }, 90000);
    torrent.once('error', e => { clearTimeout(timer); reject(e); });
  });
  sessions.set(hash,pending);
  pending.catch(() => sessions.delete(hash));
  return pending;
}
const server = http.createServer(async (req,res) => {
  try {
    const url = new URL(req.url,'http://localhost');
    if (url.pathname === '/settings') {
      res.setHeader('Content-Type','application/json');
      return res.end(JSON.stringify({serverVersion:'Open Stream WebTorrent 1.0'}));
    }
    const match = /^\/([a-f0-9]{40})\/(create|-?\d+)$/i.exec(url.pathname);
    if (!match || !['GET','HEAD','POST'].includes(req.method)) {res.writeHead(404);return res.end();}
    const torrent = await prepare(match[1].toLowerCase());
    const guessed = torrent.files.map((f,i)=>({f,i})).filter(x=>video.test(x.f.name)).sort((a,b)=>b.f.length-a.f.length)[0]?.i;
    if (match[2] === 'create' && req.method === 'POST') {
      req.resume(); res.setHeader('Content-Type','application/json');
      return res.end(JSON.stringify({guessedFileIdx:guessed ?? -1}));
    }
    const file = torrent.files[Number(match[2]) === -1 ? guessed : Number(match[2])];
    if (!file || !video.test(file.name)) {res.writeHead(404);return res.end();}
    let start=0,end=file.length-1;
    const range=req.headers.range;
    if(range){
      const r=/^bytes=(\d*)-(\d*)$/.exec(range);
      if(!r || (!r[1]&&!r[2])) {res.writeHead(416,{'Content-Range':'bytes */'+file.length});return res.end();}
      if(!r[1]) start=Math.max(0,file.length-Number(r[2]));
      else {start=Number(r[1]);if(r[2])end=Math.min(end,Number(r[2]));}
      if(start>end || start>=file.length){res.writeHead(416,{'Content-Range':'bytes */'+file.length});return res.end();}
    }
    const headers={'Accept-Ranges':'bytes','Content-Length':end-start+1,'Content-Type':/\.(mp4|m4v)$/i.test(file.name)?'video/mp4':/\.mkv$/i.test(file.name)?'video/x-matroska':'application/octet-stream'};
    if(range)headers['Content-Range']=`bytes ${start}-${end}/${file.length}`;
    res.writeHead(range?206:200,headers);
    if(req.method==='HEAD')return res.end();
    pipeline(file.createReadStream({start,end}),res,()=>{});
  } catch(e) {if(!res.headersSent)res.writeHead(503);res.end('Torrent unavailable');}
});
client.on('error',e=>console.error(e.message));
server.listen(port,bind,()=>console.log(`WebTorrent listening on http://${bind}:${port}`));
