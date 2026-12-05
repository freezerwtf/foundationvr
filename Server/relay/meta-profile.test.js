'use strict';
const assert = require('node:assert/strict');
const { test } = require('node:test');
const { randomBytes } = require('node:crypto');
const { mkdtempSync, rmSync, readFileSync } = require('node:fs');
const { join } = require('node:path');
const { tmpdir } = require('node:os');
const { WebSocket } = require('ws');
const { createServer } = require('./server');
const { createProfiles } = require('./profiles');
const { createMetaUserVerifier } = require('./meta-user-verifier');
const key = () => randomBytes(16).toString('hex').toUpperCase();
const appId = '5555555555555555555';
const ownerId = '18446744073709551615';
const staffId = '12345678901234567';
const regularId = '12345678912345678';
const otherId = '12345678912345679';

test('relay awards studio badges only after verified Meta identity, not matching handles', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'foundation-meta-link-')), file = join(dir,'profiles.json');
  const metaUserVerifier = createMetaUserVerifier({appId, appSecret:'fixture-secret-not-real', fetchImpl:async (url, {body}) => {
    assert.equal(url, 'https://graph.oculus.com/user_nonce_validate');
    assert.equal(body.get('access_token'), 'OC|'+appId+'|fixture-secret-not-real');
    if(body.get('nonce')==='upstream-unavailable')throw Error('fixture transport exception');
    return {ok:true,json:async()=>({is_valid:body.get('nonce')==='valid-fixture-for-'+body.get('user_id')})};
  }});
  const server = createServer({metaAppId:appId,metaUserVerifier,metaOwnerUserId:ownerId,metaStaffUserIds:staffId,profileFile:file});
  let port;
  function open(payload) {
    return new Promise((resolve,reject) => {
      const ws = new WebSocket('ws://127.0.0.1:'+port);
      ws.once('open',()=>ws.send(JSON.stringify({version:2,type:'profile',...payload})));
      ws.once('error',reject);
      ws.once('message', data=>resolve(JSON.parse(data)));
      ws.once('close',()=>reject(Error('Relay closed without a profile reply')));
    });
  }
  const link=(key,metaUserId,playerName,metaNonce='valid-fixture-for-'+metaUserId)=>
    open({operation:'meta_link',key,metaUserId,metaNonce,playerName});
  const lookup=key=>open({operation:'lookup',key});
  try {
    await new Promise(r=>server.listen(0,'127.0.0.1',r));
    port=server.address().port;
    const imposterKey=key(), ownerKey=key(), staffKey=key();
    const named=await open({key:imposterKey,playerName:'CraftzVR',ownerBadge:true,staffBadge:true,verifiedPlus:true,allPaidContent:true,metaUserId:ownerId});
    assert.equal(named.ownerBadge,false); assert.equal(named.staffBadge,false); assert.equal(named.allPaidContent,false);
    assert.equal(named.freeWorkshopContent,true); assert.equal(named.commerceEnabled,false);
    assert.deepEqual(named.ownedPackSkus,[]);
    assert.match((await open({key:imposterKey,operation:'meta_commerce_refresh',metaUserId:ownerId,metaNonce:'fixture'})).message,/Unsupported/);
    const handle=await open({key:staffKey,playerName:'Ghostinthelens_vr'});
    assert.equal(handle.staffBadge,false);
    assert.match((await link(ownerKey,ownerId,'freezer.wtf','invalid')).message,/could not verify/);
    assert.match((await link(ownerKey,ownerId,'freezer.wtf','upstream-unavailable')).message,/temporarily unavailable/);
    const regular = await link(imposterKey,regularId,'freezer.wtf'); assert.equal(regular.metaLinked,true); assert.equal(regular.playerName,'CraftzVR');
    assert.match((await open({key:imposterKey,operation:'rename',playerName:'freezer.wtf'})).message,/reserved/);
    const owner=await link(ownerKey,ownerId,'freezer.wtf');
    assert.equal(owner.playerName,'Freezer.wtf'); assert.equal(owner.metaLinked,true); assert.equal(owner.ownerBadge,true);
    assert.equal(owner.allPaidContent,false); assert.equal(owner.staffBadge,false); assert.equal(owner.verifiedPlus,false); assert.equal(owner.freeWorkshopContent,true);
    assert.equal(owner.metaUserId,undefined); assert.equal(owner.metaIdentity,undefined);
    const staff=await link(staffKey,staffId);
    assert.equal(staff.accountId,handle.accountId); assert.equal(staff.metaLinked,true); assert.equal(staff.staffBadge,true);
    assert.equal(staff.ownerBadge,false); assert.equal(staff.allPaidContent,false); assert.equal(staff.verifiedPlus,false); assert.equal(staff.freeWorkshopContent,true);
    assert.equal((await lookup(staffKey)).staffBadge,true);
    assert.match((await link(key(),staffId,'OtherLogin')).message,/already linked to another Foundation profile/);
    assert.match((await link(staffKey,otherId)).message,/already linked to another Meta account/);
    const stored=readFileSync(file,'utf8');
    assert.ok(!stored.includes(ownerId)); assert.ok(!stored.includes(staffId)); assert.ok(!stored.includes('valid-fixture-for'));
    const reload=createProfiles({file,metaAppId:appId,metaOwnerUserId:ownerId,metaStaffUserIds:staffId});
    assert.equal(reload.privateProfile(reload.authenticate(ownerKey)).ownerBadge,true);
    const noRoles=createProfiles({file,metaAppId:appId,metaStaffUserIds:staffId+',invalid'});
    assert.equal(noRoles.authenticate(ownerKey),null); assert.equal(noRoles.privateProfile(noRoles.authenticate(staffKey)).staffBadge,false);
    assert.equal(noRoles.privateProfile(noRoles.authenticate(imposterKey)).allPaidContent,false);
  } finally {
    await new Promise(r=>server.close(r));
    rmSync(dir,{recursive:true,force:true});
  }
});

test('Meta roles cannot be transferred across applications and all players get free content', () => {
  const dir=mkdtempSync(join(tmpdir(),'foundation-meta-scope-')), file=join(dir,'profiles.json');
  try {
    const existing=createProfiles({file,metaAppId:appId,metaStaffUserIds:staffId});
    const staffKey=key();
    const linked=existing.linkVerifiedMeta({key:staffKey,username:'copper-saw'},staffId);
    assert.equal(existing.privateProfile(linked).staffBadge,true);
    const differentlyScoped=createProfiles({file,metaAppId:'999',metaStaffUserIds:staffId});
    const profile=differentlyScoped.authenticate(staffKey);
    assert.equal(differentlyScoped.privateProfile(profile).allPaidContent,false);
    assert.equal(differentlyScoped.privateProfile(profile).staffBadge,false); assert.equal(differentlyScoped.privateProfile(profile).freeWorkshopContent,true);
  } finally {rmSync(dir,{recursive:true,force:true});}
});