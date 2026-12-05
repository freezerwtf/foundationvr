'use strict';
const assert=require('node:assert/strict');
const {test}=require('node:test');
const fs=require('node:fs'), path=require('node:path'), os=require('node:os');
const crypto=require('node:crypto');
const {WebSocket}=require('ws');
const {createServer}=require('./server');
const {createProfiles,digest}=require('./profiles');
const key=()=>crypto.randomBytes(16).toString('hex').toUpperCase();
const wait=ms=>new Promise(r=>setTimeout(r,ms));

test('only an existing authenticated allowlisted account receives staff and workshop access', async ()=>{
  const dir=fs.mkdtempSync(path.join(os.tmpdir(),'foundation-staff-'));
  const file=path.join(dir,'profiles.json');
  const staffKey=key(), regularKey=key(), ownerKey=key(), rogueKey=key();
  const seed=createProfiles({file,ownerProof:digest(ownerKey)});
  const staff=seed.claim({username:'copper-rivet',key:staffKey});
  const regular=seed.claim({username:'weathered-board',key:regularKey});
  const owner=seed.claim({username:'Freezer.wtf',key:ownerKey});
  assert.equal(seed.privateProfile(staff).staffBadge,false);
  const badConfig=createProfiles({file,staffAccountIds:staff.accountId+',not-an-id'});
  assert.equal(badConfig.privateProfile(badConfig.authenticate(staffKey)).staffBadge,false);
  const server=createServer({profileFile:file,ownerProof:digest(ownerKey),staffAccountIds:staff.accountId+' '+owner.accountId});
  const sockets=[];
  async function open(payload){
    const ws=new WebSocket('ws://127.0.0.1:'+server.address().port), queue=[];sockets.push(ws);
    ws.on('message',data=>queue.push(JSON.parse(data)));
    const closed=new Promise(r=>ws.once('close',r));
    await new Promise((resolve,reject)=>{ws.once('open',resolve);ws.once('error',reject);});
    const send=message=>ws.send(JSON.stringify(message));
    send({version:2,...payload});
    return {send,closed,async next(type){
      for(let i=0;i<200;i++){
        const index=queue.findIndex(message=>message.type===type);
        if(index>=0)return queue.splice(index,1)[0];
        await wait(10);
      }
      assert.fail('Missing '+type+' event');
    }};
  }
  try{
    await new Promise(r=>server.listen(0,'127.0.0.1',r));
    const attacker=await open({type:'profile',operation:'lookup',key:rogueKey,staffBadge:true,accountId:staff.accountId});
    assert.match((await attacker.next('error')).message,/not found/);
    const staffUser=await open({type:'profile',operation:'lookup',key:staffKey});
    const actual=await staffUser.next('profile');
    assert.equal(actual.accountId,staff.accountId);
    assert.equal(actual.staffBadge,true);assert.equal(actual.ownerBadge,false);assert.equal(actual.verifiedPlus,false);
    const impostor=await open({type:'profile',key:regularKey,playerName:regular.username,staffBadge:true,
      accountId:staff.accountId,ownerBadge:true,verifiedPlus:true,plusBadgeOptIn:true});
    const ordinary=await impostor.next('profile');
    assert.equal(ordinary.staffBadge,false);assert.equal(ordinary.ownerBadge,false);assert.equal(ordinary.verifiedPlus,false);
    const ownerLookup=await open({type:'profile',operation:'lookup',key:ownerKey});
    const ownerStatus=await ownerLookup.next('profile');
    assert.equal(ownerStatus.ownerBadge,true);assert.equal(ownerStatus.staffBadge,false);
    const rename=await open({type:'profile',operation:'rename',key:staffKey,playerName:'silver-rivet'});
    const renamed=await rename.next('profile');
    assert.equal(renamed.accountId,staff.accountId);assert.equal(renamed.staffBadge,true);
    assert.ok(Math.abs(renamed.nextRenameAt-Date.now()-15*86_400_000)<5000);

    const host=await open({type:'create',key:staffKey}); const world=await host.next('created');
    const guest=await open({type:'join',key:regularKey,code:world.code,staffBadge:true});
    const entered=await guest.next('joined'), peer=await host.next('peer_joined');
    assert.equal(entered.staffBadge,true);assert.equal(entered.ownerBadge,false);assert.equal(entered.workshopAccessMs,12000);
    assert.equal(entered.accountId,undefined);assert.equal(peer.staffBadge,false);assert.equal(peer.role,'viewer');
    guest.send({type:'kick',peer:peer.peer});assert.equal((await guest.next('error')).message,'Unsupported message');
    guest.send({type:'game',staffBadge:true,payload:JSON.stringify({kind:'pose',staffBadge:true})});
    assert.equal((await host.next('game')).staffBadge,false);
    host.send({type:'role',peer:peer.peer,role:'editor'});await guest.next('role');await host.next('role_changed');
    guest.send({type:'game',payload:JSON.stringify({kind:'edit',tool:'materialPlace',stock:32,variant:0})});
    assert.equal((await host.next('game')).workshopAccessMs,12000);

    const revoked=createProfiles({file,ownerProof:digest(ownerKey)});
    assert.equal(revoked.privateProfile(revoked.authenticate(staffKey)).staffBadge,false);
    assert.equal(revoked.privateProfile(revoked.authenticate(staffKey)).freeWorkshopContent,true);
  }finally{for(const ws of sockets)ws.terminate();await new Promise(r=>server.close(r));fs.rmSync(dir,{recursive:true,force:true});}
});
