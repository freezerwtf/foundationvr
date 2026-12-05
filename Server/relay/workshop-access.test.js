'use strict';
const assert=require('node:assert/strict');
const {test}=require('node:test');
const crypto=require('node:crypto');
const {WebSocket}=require('ws');
const {createServer}=require('./server');
const {digest}=require('./profiles');
const secret=()=>crypto.randomBytes(16).toString('hex').toUpperCase();
const delay=ms=>new Promise(r=>setTimeout(r,ms));

test('any Editor can place former premium stock with an ordinary host; Viewers remain read-only',async()=>{
  const hostKey=secret(), guestKey=secret(), ownerKey=secret();
  const server=createServer({ownerProof:digest(ownerKey)});
  await new Promise(r=>server.listen(0,'127.0.0.1',r));
  const url='ws://127.0.0.1:'+server.address().port, sockets=[];
  async function open(first){
    const ws=new WebSocket(url), queue=[];sockets.push(ws);
    ws.on('message',raw=>queue.push(JSON.parse(raw)));
    await new Promise((resolve,reject)=>{ws.once('open',resolve);ws.once('error',reject);});
    const send=value=>ws.send(JSON.stringify(value));
    send({...first,version:2});
    return {ws,send,async next(type){
      for(let i=0;i<200;i++){
        const index=queue.findIndex(x=>x.type===type);
        if(index>=0)return queue.splice(index,1)[0];
        await delay(10);
      }
      assert.fail('No '+type+' frame');
    }};
  }
  const material=stock=>({type:'game',workshopAccessMs:9000,verifiedPlus:true,payload:JSON.stringify({
    kind:'edit',tool:'materialPlace',stock,variant:0,workshopAccessMs:9000,verifiedPlus:true})});
  const editor=(host,peer)=>host.send({type:'role',peer,role:'editor'});
  try {
    const hostProfile=await open({type:'profile',playerName:'riveting-9',key:hostKey});
    assert.equal((await hostProfile.next('profile')).verifiedPlus,false);
    const guestProfile=await open({type:'profile',playerName:'woodworker-2',key:guestKey});
    const own=await guestProfile.next('profile');
    assert.equal(own.verifiedPlus,false);
    const host=await open({type:'create',key:hostKey});
    const code=(await host.next('created')).code;
    const guest=await open({type:'join',code,key:guestKey});
    const joined=await guest.next('joined'), peer=(await host.next('peer_joined')).peer;
    assert.equal(joined.workshopAccessMs,12000);
    guest.send(material(32));assert.match((await guest.next('error')).message,/Viewer access/);
    guest.send(material(37));assert.match((await guest.next('error')).message,/Viewer access/);
    editor(host,peer);await guest.next('role');await host.next('role_changed');
    guest.send(material(32));const allowed=await host.next('game');
    assert.ok(allowed.workshopAccessMs>0 && allowed.workshopAccessMs<=12000);
    assert.equal(allowed.verifiedPlus,undefined); // not the guest's account entitlement
    assert.equal(allowed.accountId,undefined);
    guest.send(material(37));assert.ok((await host.next('game')).workshopAccessMs>0);
    host.send({type:'game',payload:JSON.stringify({kind:'pose'})});
    assert.ok((await guest.next('game')).workshopAccessMs>0);
    guest.send(material(34));assert.equal((await host.next('game')).workshopAccessMs,12000);
    guest.send(material(0));assert.equal((await host.next('game')).workshopAccessMs,12000);
    host.ws.close();await guest.next('host_disconnected');
    guest.send(material(33));assert.match((await guest.next('error')).message,/Host disconnected/);

    const studio=await open({type:'profile',playerName:'Freezer.wtf',key:ownerKey});
    assert.equal((await studio.next('profile')).ownerBadge,true);
    const ownerHost=await open({type:'create',key:ownerKey});
    const ownerGuest=await open({type:'join',code:(await ownerHost.next('created')).code,key:guestKey});
    assert.equal((await ownerGuest.next('joined')).workshopAccessMs,12000);
    const secondPeer=(await ownerHost.next('peer_joined')).peer;
    ownerGuest.send(material(33));assert.match((await ownerGuest.next('error')).message,/Viewer access/);
    editor(ownerHost,secondPeer);await ownerGuest.next('role');await ownerHost.next('role_changed');
    ownerGuest.send(material(33));assert.equal((await ownerHost.next('game')).workshopAccessMs,12000);
    const check=await open({type:'profile',operation:'lookup',key:guestKey});
    const after=await check.next('profile');
    assert.equal(after.accountId,own.accountId);assert.equal(after.ownerBadge,false);assert.equal(after.verifiedPlus,false);
  } finally {for(const ws of sockets)ws.terminate();await new Promise(r=>server.close(r));}
});
