'use strict';
const assert=require('node:assert/strict');
const {test}=require('node:test');
const fs=require('node:fs');
const path=require('node:path');
const os=require('node:os');
const crypto=require('node:crypto');
const {createProfiles,digest}=require('./profiles');
const key=()=>crypto.randomBytes(16).toString('hex').toUpperCase();
const day=86_400_000;

test('renames keep account ids, case-insensitive locks, and old-name holds across restart',()=>{
  const dir=fs.mkdtempSync(path.join(os.tmpdir(),'foundation-rename-'));
  const file=path.join(dir,'profiles.json');
  const a=key(), b=key(), racing=key(); let time=Date.now();
  const options={file,clock:()=>time};
  try {
    let p=createProfiles(options);
    const initial=p.claim({username:'drill-artist',key:a});
    const id=initial.accountId;
    assert.match(id,/^[a-f0-9]{32}$/);
    p.claim({username:'another-player',key:b});
    assert.throws(()=>p.rename({username:'Another-Player',key:a}),/taken/);
    p.rename({username:'cut-artist',key:a});
    assert.equal(p.authenticate(a).accountId,id);
    assert.equal(p.privateProfile(p.authenticate(a)).nextRenameAt,time+30*day);
    assert.throws(()=>p.claim({username:'Drill-Artist',key:racing}),/temporarily reserved/);
    time+=15*day;
    p=createProfiles(options);
    assert.equal(p.authenticate(a).accountId,id);
    assert.equal(p.authenticate(a).username,'cut-artist');
    assert.throws(()=>p.rename({username:'new-name',key:a,verifiedPlus:true,premium:true}),/15 days/);
    assert.throws(()=>p.claim({username:'drill-artist',key:racing}),/temporarily reserved/);
    time+=15*day;
    p.rename({username:'new-name',key:a});
    assert.equal(p.claim({username:'drill-artist',key:racing}).username,'drill-artist');
    assert.ok(!('accountId' in p.publicProfile(p.authenticate(a))));
  } finally {fs.rmSync(dir,{recursive:true,force:true});}
});

test('only a verified subscription or authenticated studio account gets the 15-day rename window',()=>{
  let time=Date.now(), paidId='', until=0;
  const a=key(), studio=key(), outsider=key();
  const p=createProfiles({ownerProof:digest(studio),clock:()=>time,verifiedPlusForAccount:id=>id===paidId?until:0});
  const normal=p.claim({username:'blue-mallet',key:a,verifiedPlus:true});
  const owner=p.claim({username:'Freezer.wtf',key:studio});
  assert.ok(p.privateProfile(owner).verifiedPlus);
  assert.ok(!p.privateProfile(normal).verifiedPlus);
  paidId=normal.accountId; until=time+45*day;
  p.rename({username:'blue-welder',key:a});
  p.rename({username:'copper-builder',key:studio});
  assert.ok(p.publicProfile(p.authenticate(studio)).ownerBadge);
  assert.equal(p.authenticate(studio).accountId,owner.accountId);
  assert.throws(()=>p.claim({username:'freezer.WTF',key:outsider,ownerBadge:true}),/reserved/);
  time+=15*day;
  p.rename({username:'blue-plumber',key:a});
  p.rename({username:'freezer.wtf',key:studio});
  assert.equal(p.authenticate(studio).username,'Freezer.wtf');
  time+=15*day;until=time;
  assert.throws(()=>p.rename({username:'blue-carpenter',key:a}),/15 days/);
  assert.ok(!p.privateProfile(normal).verifiedPlus);
});


test('Plus badge is opt-in, follows verified entitlement and does not leak private account fields',()=>{
  let time=Date.now(), paidUntil=0, paidId='';
  const a=key(), studio=key();
  const p=createProfiles({ownerProof:digest(studio),clock:()=>time,verifiedPlusForAccount:id=>id===paidId?paidUntil:0});
  const regular=p.claim({username:'clean-saw',key:a}); paidId=regular.accountId;
  p.claim({username:'clean-saw',key:a,plusBadgeOptIn:true,verifiedPlus:true,plusBadgeUntil:time+day});
  assert.equal(p.publicProfile(regular).plusBadgeUntil,0);
  paidUntil=time+day;
  assert.equal(p.publicProfile(regular).plusBadgeUntil,time+150_000);
  time+=day;
  assert.equal(p.publicProfile(regular).plusBadgeUntil,0);
  const owner=p.claim({username:'Freezer.wtf',key:studio});
  assert.equal(p.publicProfile(owner).plusBadgeUntil,0);
  p.claim({username:'Freezer.wtf',key:studio,plusBadgeOptIn:true});
  assert.ok(p.publicProfile(owner).plusBadgeUntil>time);
  assert.equal(p.publicProfile(owner).ownerBadge,true);
  assert.ok(!('accountId' in p.publicProfile(owner)) && !('verifiedPlus' in p.publicProfile(owner)));
});