// SPDX-License-Identifier: GPL-3.0-only
import {createServer} from 'node:http';
import {randomUUID} from 'node:crypto';
import {DatabaseSync} from 'node:sqlite';
import {mkdirSync, createReadStream, existsSync, statSync, unlinkSync} from 'node:fs';
import {open} from 'node:fs/promises';
import {join} from 'node:path';

const {TOKEN, HOSTS, DATA, PUBLIC_URL} = process.env;
if (!/^[A-Za-z0-9_-]{32,128}$/.test(TOKEN || '') || !HOSTS || !DATA)
  throw Error('Set TOKEN, HOSTS and DATA');
const hosts = HOSTS.split(',');
mkdirSync(DATA,{recursive:true,mode:0o700});
const db = new DatabaseSync(join(DATA,'queue.sqlite'));
db.exec('CREATE TABLE IF NOT EXISTS jobs (id TEXT PRIMARY KEY, data TEXT)');
const save = j => db.prepare('INSERT OR REPLACE INTO jobs VALUES (?,?)').run(j.id,JSON.stringify(j));
const jobs = db.prepare('SELECT data FROM jobs ORDER BY rowid').all().map(row => JSON.parse(row.data));
const file = j => join(DATA,j.id+'.video');
const tickets = new Map();
const issue = j => {
  const ticket = randomUUID();
  tickets.set(ticket,j);
  setTimeout(()=>tickets.delete(ticket), 6*3600000).unref();
  return ticket;
};
function permitted(u) {
  return u.protocol==='https:' && !u.port && !u.username && !u.password && hosts.includes(u.hostname);
}
// Interrupted transfers remain paused until the owner resumes them.
for (const j of jobs) {
  if (j.status==='Downloading') j.status='Paused';
  if (j.status==='Completed' && (!existsSync(file(j)) || statSync(file(j)).size!==j.total)) j.status='Failed';
}
let active;
async function pump() {
  if (active) return;
  const j = jobs.find(x=>x.status==='Queued');
  if (!j) return;
  const controller = new AbortController();
  active={j,controller};
  j.status='Downloading';
  save(j);
  let out;
  try {
    if (!permitted(new URL(j.url))) throw Error();
    // Only append when a strong ETag proves this is still the same resource.
    let offset = j.etag && existsSync(file(j)) ? statSync(file(j)).size : 0;
    const res = await fetch(j.url,{redirect:'error',signal:controller.signal,headers:{
      'Accept-Encoding':'identity', ...(offset ? {Range:'bytes='+offset+'-', 'If-Range':j.etag} : {})
    }});
    const size=Number(res.headers.get('content-length'));
    const mime=res.headers.get('content-type')?.split(';')[0];
    if (!Number.isSafeInteger(size) || size<=0 || res.headers.has('content-encoding') ||
        !['video/mp4','video/webm','video/x-matroska'].includes(mime)) throw Error();
    if (res.status===200) offset=0;
    else if (!offset || res.status!==206 || res.headers.get('content-range')!==
      'bytes '+offset+'-'+(j.total-1)+'/'+j.total || offset+size!==j.total) throw Error();
    if (size+offset>16*1024**3) throw Error();
    controller.signal.throwIfAborted();
    out=await open(file(j),offset?'a':'w',0o600);
    j.mime=mime;
    j.bytes=offset;
    j.total=size+offset;
    const tag=res.headers.get('etag');
    j.etag=tag?.startsWith('"') ? tag : null;
    save(j);
    for await (const chunk of res.body) {
      controller.signal.throwIfAborted();
      await out.writeFile(chunk);
      j.bytes+=chunk.length;
    }
    if (j.bytes!==j.total) throw Error();
    if (j.status==='Downloading') { j.status='Completed'; j.url=''; }
  } catch {
    controller.abort();
    if (j.status==='Downloading') { j.status='Failed'; j.etag=null; }
  } finally {
    await out?.close();
    if (j.status==='Cancelled') remove(j);
    save(j);
    active=null;
    setImmediate(pump);
  }
}
function remove(j) {
  if (existsSync(file(j))) unlinkSync(file(j));
  j.url='';
  j.bytes=0;
}
function media(req,res,j) {
  const range=req.headers.range;
  const match=/^bytes=(\d+)-(\d*)$/.exec(range);
  const start=Number(match?.[1]||0), end=Math.min(j.total-1,Number(match?.[2]||j.total-1));
  if ((range && !match) || start>end || !existsSync(file(j))) return res.writeHead(416).end();
  res.writeHead(range?206:200,{'Content-Type':j.mime,'Accept-Ranges':'bytes','Content-Length':end-start+1,
    ...(range?{'Content-Range':'bytes '+start+'-'+end+'/'+j.total}:{})});
  if(req.method==='HEAD') return res.end();
  const stream=createReadStream(file(j),{start,end});
  res.on('close',()=>stream.destroy());
  stream.on('error',()=>res.destroy()).pipe(res);
}
const server=createServer(async(req,res)=>{
  res.setHeader('Cache-Control','no-store');
  const send=(code,value={})=>res.writeHead(code,{'Content-Type':'application/json'}).end(JSON.stringify(value));
  const path=req.url;
  try {
    if(path.startsWith('/media/')){
      const j=tickets.get(path.slice(7));
      return j?.status==='Completed'?media(req,res,j):send(404);
    }
    // Optional read-only Stremio catalogue uses a separate secret from queue management.
    const key=process.env.CATALOG_KEY;
    if(PUBLIC_URL && /^[A-Za-z0-9_-]{32,128}$/.test(key||'') && key!==TOKEN && path.startsWith('/'+key+'/')){
      res.setHeader('Access-Control-Allow-Origin','*');
      const route=path.slice(key.length+1);
      const done=jobs.filter(j=>j.status==='Completed');
      const meta=j=>({id:'osdl:'+j.id,type:'movie',name:j.title});
      if(route==='/manifest.json') return send(200,{id:'org.openstream.downloads',version:'1.0.0',name:'Open Stream Downloads',resources:['catalog','meta','stream'],types:['movie'],idPrefixes:['osdl:'],catalogs:[{type:'movie',id:'saved',name:'Saved videos'}]});
      if(route==='/catalog/movie/saved.json') return send(200,{metas:done.map(meta)});
      for(const j of done){
        if(decodeURIComponent(route)==='/meta/movie/osdl:'+j.id+'.json') return send(200,{meta:meta(j)});
        if(decodeURIComponent(route)==='/stream/movie/osdl:'+j.id+'.json') return send(200,{streams:[{url:PUBLIC_URL+'/media/'+issue(j)}]});
      }
      return send(404);
    }
    if(req.headers.authorization!=='Bearer '+TOKEN) return send(401);
    if(path==='/jobs' && req.method==='GET') return send(200,jobs.map(({id,title,status,bytes,total})=>({id,title,status,bytes,total})));
    if(req.method!=='POST') return send(405);
    if(path==='/jobs'){
      let body='';
      req.setEncoding('utf8');
      for await(const part of req){body+=part;if(body.length>16384)return send(413);}
      const {title,url}=JSON.parse(body);
      if(typeof title!=='string'||typeof url!=='string'||!permitted(new URL(url)))return send(403);
      if(jobs.some(j=>j.url===url))return send(409);
      const j={id:randomUUID(),title:title.slice(0,200),url,status:'Queued',bytes:0,total:0};
      save(j);jobs.push(j);pump();return send(201,{id:j.id});
    }
    const [,root,id,action]=path.split('/');
    const j=jobs.find(x=>x.id===id);
    if(root!=='jobs'||!j)return send(404);
    if(action==='play' && j.status==='Completed')return send(200,{ticket:issue(j)});
    if(action==='cancel' && !['Completed','Cancelled'].includes(j.status)){
      j.status='Cancelled';
      if(active?.j===j)active.controller.abort();else remove(j);
    } else if(action==='pause' && ['Downloading','Queued'].includes(j.status)){
      j.status='Paused';
      if(active?.j===j)active.controller.abort();
    } else if(action==='resume' && active?.j!==j && ['Failed','Paused'].includes(j.status))j.status='Queued';
    else return send(409);
    save(j);pump();return send(200);
  }catch{return send(400);}
});
// Terminate TLS on the same host, keeping the unauthenticated transport on loopback.
server.listen(Number(process.env.PORT||7482),'127.0.0.1',()=>{console.log('Listening',server.address().port);pump();});

export {server, db};
