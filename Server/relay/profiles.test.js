'use strict';
const assert=require('node:assert/strict');
const {test}=require('node:test');
const fs=require('node:fs');
const path=require('node:path');
const os=require('node:os');
const crypto=require('node:crypto');
const {WebSocket}=require('ws');
const {createServer}=require('./server');
const {digest}=require('./profiles');
const wait=ms=>new Promise(r=>setTimeout(r,ms));
const secret=()=>crypto.randomBytes(16).toString('hex').toUpperCase();
const invite=/^(?=.*[A-Z])(?=.*[2-9])[A-HJ-NP-Z2-9]{6}$/;

test('persistent case-insensitive profiles, authenticated Owner, six characters, version isolation and account bans', async () => {
  const storage=fs.mkdtempSync(path.join(os.tmpdir(),'foundation-relay-v2-'));
  const ownerKey=secret(), visitorKey=secret(), intruderKey=secret();
  const options={ profileFile:path.join(storage,'profiles.json'), ownerProof:digest(ownerKey) };
  let server, url;
  const sockets=new Set();
  async function start(){
    server=createServer(options);await new Promise(r=>server.listen(0,'127.0.0.1',r));
    url='ws://127.0.0.1:'+server.address().port;
  }
  async function connect(message){
    const socket=new WebSocket(url), queue=[];
    sockets.add(socket);
    socket.on('message',value=>queue.push(JSON.parse(value)));
    const closed=new Promise(r=>socket.once('close',r));
    await new Promise((resolve,reject)=>{socket.once('open',resolve);socket.once('error',reject);});
    const send=value=>socket.send(JSON.stringify(value));
    send(message);
    return { socket, send, closed, async next(type){
      for(let i=0;i<200;i++){
        const index=queue.findIndex(x=>x.type===type);
        if(index>=0)return queue.splice(index,1)[0];
        await wait(10);
      }
      assert.fail('Did not receive '+type);
    }};
  }
  async function stop(){
    if(!server)return;
    for(const socket of sockets)socket.terminate();
    await new Promise(r=>server.close(r));sockets.clear();server=null;
  }
  const claim=(playerName,key, extra={})=>connect({type:'profile',version:2,key,playerName,...extra});
  const create=key=>connect({type:'create',version:2,key});
  const join=(key,code)=>connect({type:'join',version:2,key,code});
  try {
    await start();
    const attempted=await claim('FREEZER.WTF',intruderKey,{ownerBadge:true});
    assert.match((await attempted.next('error')).message,/reserved/);
    const legitimate=await claim('freezer.wtf',ownerKey,{shirt:2,pants:3});
    const owner=await legitimate.next('profile');
    assert.equal(owner.ownerBadge,true);assert.equal(owner.playerName,'Freezer.wtf');
    assert.equal(owner.shirt,2);assert.equal(owner.pants,3);assert.ok(!('proof' in owner) && !('key' in owner));
    const visitor=await claim('Rivet-17',visitorKey,{ownerBadge:true,shirt:4,pants:1});
    assert.equal((await visitor.next('profile')).ownerBadge,false);
    const collision=await claim('rivet-17',intruderKey);
    assert.match((await collision.next('error')).message,/taken/);

    await stop();
    assert.ok(!fs.readFileSync(options.profileFile,'utf8').includes(ownerKey));
    await start();
    const health=await fetch(url.replace('ws:','http:')+'/healthz');assert.equal(health.status,200);
    const forged=await create(intruderKey);assert.equal(await forged.closed,1008);
    const host=await create(ownerKey);
    const first=await host.next('created');assert.match(first.code,invite);assert.equal(first.ownerBadge,true);
    const guest=await join(visitorKey,first.code);
    const joined=await guest.next('joined');
    assert.equal(joined.playerName,'Freezer.wtf');assert.equal(joined.ownerBadge,true);assert.equal(joined.ownOwnerBadge,false);
    assert.equal(joined.shirt,2);assert.equal(joined.pants,3);
    const added=await host.next('peer_joined');
    assert.equal(added.playerName,'Rivet-17');assert.equal(added.ownerBadge,false);
    guest.send({type:'game',payload:JSON.stringify({kind:'pose',ownerBadge:true,playerName:'Freezer.wtf'})});
    const pose=await host.next('game');assert.equal(pose.ownerBadge,false);assert.equal(pose.playerName,'Rivet-17');
    guest.socket.close();await host.next('peer_left');
    const fakeResume=await connect({type:'resume',version:2,key:ownerKey,resume:joined.resume});assert.equal(await fakeResume.closed,1008);
    const resumed=await connect({type:'resume',version:2,key:visitorKey,resume:joined.resume});await resumed.next('resumed');await host.next('peer_joined');
    host.send({type:'ban',peer:added.peer});await resumed.next('banned');
    const rotated=await host.next('invite'); assert.match(rotated.code,invite);assert.notEqual(rotated.code,first.code);
    const blocked=await join(visitorKey,rotated.code);assert.equal(await blocked.closed,1008);
    const oldProfile=await connect({type:'profile',version:2,operation:'lookup',key:visitorKey});
    const prior=await oldProfile.next('profile');
    const renamed=await connect({type:'profile',version:2,operation:'rename',key:visitorKey,playerName:'Rivet-18',verifiedPlus:true});
    const newProfile=await renamed.next('profile');
    assert.equal(newProfile.playerName,'Rivet-18');assert.equal(newProfile.accountId,prior.accountId);
    assert.equal(newProfile.verifiedPlus,false);
    const bannedAfterRename=await join(visitorKey,rotated.code);assert.equal(await bannedAfterRename.closed,1008);

    const hostV1=await connect({type:'create',version:1});
    const codeV1=(await hostV1.next('created')).code;assert.match(codeV1,/^[A-F0-9]{20}$/);
    // Older payloads cannot represent the new workshop materials and must remain isolated.
    const refusedV2=await join(visitorKey,codeV1);assert.equal(await refusedV2.closed,1008);
    const refusedV1=await connect({type:'join',version:1,code:rotated.code});assert.equal(await refusedV1.closed,1008);
    const guestV1=await connect({type:'join',version:1,code:codeV1});await guestV1.next('joined');await hostV1.next('peer_joined');
  } finally {await stop();fs.rmSync(storage,{recursive:true,force:true});}
});
