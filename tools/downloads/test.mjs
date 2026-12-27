// Test only against a loopback server with synthetic video bytes.
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {once} from 'node:events';
import {setTimeout as delay} from 'node:timers/promises';
const data=mkdtempSync(join(tmpdir(),'osdl-'));
Object.assign(process.env,{DATA:data,PORT:'0',TOKEN:'a'.repeat(40),HOSTS:'demo.invalid',CATALOG_KEY:'b'.repeat(40),PUBLIC_URL:'https://test.invalid'});
const http=globalThis.fetch;
globalThis.fetch=async (url,options)=>{
  if(url.endsWith('slow')) await delay(500,null,{signal:options.signal});
  return new Response('123456',{headers:{'content-type':'video/mp4','content-length':'6'}});
};
const {server,db}=await import('./server.mjs');
if(!server.listening)await once(server,'listening');
const base='http://127.0.0.1:'+server.address().port;
const request=(path,body)=>http(base+path,{method:body?'POST':'GET',headers:{Authorization:'Bearer '+process.env.TOKEN},body:body&&JSON.stringify(body)});
try{
  assert.equal((await http(base+'/jobs')).status,401);
  assert.equal((await request('/jobs',{url:'https://unknown.invalid',title:'bad'})).status,403);
  const add=async name=>(await (await request('/jobs',{url:'https://demo.invalid/'+name,title:name})).json()).id;
  const id=await add('slow');
  for(const action of ['pause','resume','cancel']){
    await delay(60);
    assert.equal((await request('/jobs/'+id+'/'+action,{})).status,200);
  }
  const good=await add('clip');
  await delay(150);
  const list=await (await request('/jobs')).json();
  assert.deepEqual(list.map(j=>j.status),['Cancelled','Completed']);
  assert.equal(list[1].bytes,6);
  assert.ok(!('url' in list[1]));
  const {ticket}=await (await request('/jobs/'+good+'/play',{})).json();
  const res=await http(base+'/media/'+ticket,{headers:{Range:'bytes=2-4'}});
  assert.equal(res.status,206);
  assert.equal(await res.text(),'345');
  const catalog=await (await http(base+'/'+process.env.CATALOG_KEY+'/catalog/movie/saved.json')).json();
  assert.equal(catalog.metas[0].name,'clip');
  console.log('PASS auth, host policy, pause, resume, cancel, completion, playback ranges, catalogue');
}finally{
  server.close();
  db.close();
  rmSync(data,{recursive:true,force:true});
}
