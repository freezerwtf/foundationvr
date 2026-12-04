'use strict';
const assert = require('node:assert/strict');
const { WebSocket } = require('ws');
const { createServer } = require('./server');
const wait = ms => new Promise(r => setTimeout(r, ms));
async function main() {
  let offset=0; const server = createServer({clock:()=>Date.now()+offset}); await new Promise(r => server.listen(0, '127.0.0.1', r));
  const url = `ws://127.0.0.1:${server.address().port}`;
  async function connect() {
    const ws = new WebSocket(url); const queue = []; let wake;
    ws.on('message', data => { queue.push(JSON.parse(data)); if (wake) { wake(); wake=null; } });
    await new Promise((resolve, reject) => { ws.once('open', resolve); ws.once('error', reject); });
    return { ws, send: value => ws.send(JSON.stringify(value)), async next(type) {
      const until=Date.now()+2500;
      while(Date.now()<until) {
        const index=queue.findIndex(x=>x.type===type); if(index>=0)return queue.splice(index,1)[0];
        await Promise.race([new Promise(r=>wake=r),wait(50)]);
      }
      throw new Error(`Timed out waiting for ${type}: ${JSON.stringify(queue)}`);
    }};
  }
  try {
    const host=await connect(); host.send({type:'create',version:1});
    const created=await host.next('created'); assert.match(created.code,/^[A-F0-9]{20}$/); assert.ok(created.resume.length>30);
    const guest=await connect(); guest.send({type:'join',version:1,code:created.code});
    const joined=await guest.next('joined'); const peer=(await host.next('peer_joined')).peer;
    guest.send({type:'game',payload:JSON.stringify({kind:'edit'})}); assert.equal((await guest.next('error')).message,'Viewer access');
    guest.send({type:'game',payload:JSON.stringify({kind:'site'})}); assert.equal((await guest.next('error')).message,'Guest message rejected');
    guest.send({type:'role',peer,role:'editor'}); assert.equal((await guest.next('error')).message,'Unsupported message');
    host.send({type:'role',peer,role:'editor'}); assert.equal((await guest.next('role')).role,'editor'); await host.next('role_changed');
    guest.send({type:'game',payload:JSON.stringify({kind:'edit',tool:'Brick'})}); assert.equal(JSON.parse((await host.next('game')).payload).tool,'Brick');
    guest.send({type:'game',payload:JSON.stringify({kind:'edit',tool:'materialOrder',badge:0,version:2,quantity:4})}); assert.equal(JSON.parse((await host.next('game')).payload).tool,'materialOrder');
    host.send({type:'game',payload:JSON.stringify({kind:'sawGrant',code:'test'})}); assert.equal(JSON.parse((await guest.next('game')).payload).kind,'sawGrant');
    guest.send({type:'game',payload:JSON.stringify({kind:'sawGrant',code:'forged'})}); assert.equal((await guest.next('error')).message,'Guest message rejected');
    // Revocation must apply immediately to all physical rack commands, not
    // just to the older point-and-click edit. Pose remains valid for viewers.
    host.send({type:'role',peer,role:'viewer'}); assert.equal((await guest.next('role')).role,'viewer'); await host.next('role_changed');
    for (const tool of ['rackGrab','rackCarry','rackDrop','sawGrab','sawPose','sawDrop','materialOrder']) {
      guest.send({type:'game',payload:JSON.stringify({kind:'edit',tool})});
      assert.equal((await guest.next('error')).message,'Viewer access');
    }
    guest.send({type:'game',payload:JSON.stringify({kind:'pose'})});
    assert.equal(JSON.parse((await host.next('game')).payload).kind,'pose');
    host.send({type:'role',peer,role:'editor'}); assert.equal((await guest.next('role')).role,'editor'); await host.next('role_changed');
    host.send({type:'rotate'}); const next=await host.next('invite'); assert.notEqual(next.code,created.code);
    guest.ws.close(); await host.next('peer_left'); await wait(50);
    const resumed=await connect(); resumed.send({type:'resume',version:1,resume:joined.resume}); assert.equal((await resumed.next('resumed')).role,'editor'); await host.next('peer_joined');
    host.send({type:'ban',peer}); await resumed.next('banned'); const rotated=await host.next('invite'); assert.notEqual(rotated.code,next.code);
    const rejected=await connect(); rejected.send({type:'resume',version:1,resume:joined.resume}); await new Promise(r=>rejected.ws.once('close',r));
    const old=await connect(); old.send({type:'join',version:1,code:created.code}); await new Promise(r=>old.ws.once('close',r));
    offset=16*60*1000;
    const expired=await connect(); expired.send({type:'join',version:1,code:rotated.code}); await new Promise(r=>expired.ws.once('close',r));
    offset=0;
    const second=await connect(); second.send({type:'join',version:1,code:rotated.code});
    await second.next('joined'); const secondId=(await host.next('peer_joined')).peer;
    host.send({type:'kick',peer:secondId}); await second.next('kicked');
    const third=await connect(); third.send({type:'join',version:1,code:rotated.code});
    await third.next('joined'); const thirdId=(await host.next('peer_joined')).peer;
    host.send({type:'role',peer:thirdId,role:'editor'}); await third.next('role'); await host.next('role_changed');
    host.ws.close(); await third.next('host_disconnected');
    third.send({type:'game',payload:JSON.stringify({kind:'edit'})}); assert.equal((await third.next('error')).message,'Host disconnected'); third.ws.close();
    const excessive=await connect(); excessive.send({type:'join',version:1,code:'A'.repeat(3000)}); const closeCode=await new Promise(r=>excessive.ws.once('close',r)); assert.equal(closeCode,1009);
    const incompatible=await connect(); incompatible.send({type:'create',version:99}); const badVersion=await new Promise(r=>incompatible.ws.once('close',r)); assert.equal(badVersion,1008);
    const h2=await connect(); h2.send({type:'create',version:1}); const room2=await h2.next('created');
    const g2=await connect(); g2.send({type:'join',version:1,code:room2.code}); await g2.next('joined'); await h2.next('peer_joined');
    h2.send({type:'end'}); await g2.next('ended');
    await wait(50); console.log('PASS create, viewer denial, forged role and host message denial, editor edit, rotation, reconnect, kick, ban, stale and expired codes, frame bound, version gate, host interruption and room end');
  } finally { await new Promise(r=>server.close(r)); }
}
main().catch(e=>{console.error(e);process.exitCode=1;});
