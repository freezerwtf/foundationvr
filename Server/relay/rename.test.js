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
    assert.equal(p.privateProfile(p.authenticate(a)).nextRenameAt,time+15*day);
    assert.throws(()=>p.claim({username:'Drill-Artist',key:racing}),/temporarily reserved/);
    time+=14*day;
    p=createProfiles(options);
    assert.equal(p.authenticate(a).accountId,id);
    assert.equal(p.authenticate(a).username,'cut-artist');
    assert.throws(()=>p.rename({username:'new-name',key:a,verifiedPlus:true,premium:true}),/1 days/);
    assert.throws(()=>p.claim({username:'drill-artist',key:racing}),/temporarily reserved/);
    time+=day;
    p.rename({username:'new-name',key:a});
    assert.throws(()=>p.claim({username:'drill-artist',key:racing}),/temporarily reserved/);
    time+=15*day;
    assert.equal(p.claim({username:'drill-artist',key:racing}).username,'drill-artist');
    assert.ok(!('accountId' in p.publicProfile(p.authenticate(a))));
  } finally {fs.rmSync(dir,{recursive:true,force:true});}
});

test('everyone gets the same rename interval without a fake role or Plus badge',()=>{
  let time=Date.now();
  const a=key(), studio=key(), outsider=key();
  const p=createProfiles({ownerProof:digest(studio),clock:()=>time});
  const normal=p.claim({username:'blue-mallet',key:a,verifiedPlus:true,plusBadgeOptIn:true});
  const owner=p.claim({username:'Freezer.wtf',key:studio,plusBadgeOptIn:true});
  for(const player of [normal,owner]){
    assert.equal(p.privateProfile(player).freeWorkshopContent,true);
    assert.equal(p.privateProfile(player).verifiedPlus,false);
    assert.equal(p.privateProfile(player).plusBadgeOptIn,false);
    assert.equal(p.publicProfile(player).plusBadgeUntil,0);
  }
  p.rename({username:'blue-welder',key:a});
  p.rename({username:'copper-builder',key:studio});
  assert.ok(p.publicProfile(p.authenticate(studio)).ownerBadge);
  assert.equal(p.authenticate(studio).accountId,owner.accountId);
  assert.throws(()=>p.claim({username:'freezer.WTF',key:outsider,ownerBadge:true}),/reserved/);
  time+=15*day;
  p.rename({username:'blue-plumber',key:a});
  p.rename({username:'freezer.wtf',key:studio});
  assert.equal(p.authenticate(studio).username,'Freezer.wtf');
  assert.ok(!('accountId' in p.publicProfile(owner)) && !('verifiedPlus' in p.publicProfile(owner)));
});