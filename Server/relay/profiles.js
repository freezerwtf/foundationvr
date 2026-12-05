'use strict';
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const {checkName,readName,namePattern,reservedName}=require('./name-policy');
const credentialPattern = /^[A-F0-9]{32,64}$/;
const idPattern = /^[a-f0-9]{32}$/;
const day = 86_400_000;
const digest = value => crypto.createHash('sha256').update(value).digest('hex');
const randomId = () => crypto.randomBytes(16).toString('hex');
function equalProof(a, b) {
  return typeof a === 'string' && typeof b === 'string' &&
    /^[a-f0-9]{64}$/.test(a) && /^[a-f0-9]{64}$/.test(b) &&
    crypto.timingSafeEqual(Buffer.from(a,'hex'), Buffer.from(b,'hex'));
}
function createProfiles({ file, ownerProof, clock=Date.now, verifiedPlusForAccount, staffAccountIds }) {
  const profiles = new Map(), byProof = new Map(), byId = new Map(), holds = new Map();
  let migrated=false;
  if (file && fs.existsSync(file)) for (const data of JSON.parse(fs.readFileSync(file,'utf8'))) {
    if (!data || !namePattern.test(data.username) || !/^[a-f0-9]{64}$/.test(data.proof))
      throw new Error('Invalid Foundation profiles database');
    const key=data.username.toLowerCase();
    if (!data.accountId) {data.accountId=randomId();migrated=true;}
    if (data.isStudioOwner===undefined) {data.isStudioOwner=key===reservedName;migrated=true;}
    if (!Number.isFinite(data.renamedAt)) {data.renamedAt=0;migrated=true;}
    if (!Array.isArray(data.formerNames)) {data.formerNames=[];migrated=true;}
    if(typeof data.plusBadgeOptIn!=="boolean"){data.plusBadgeOptIn=false;migrated=true;}
    if (!idPattern.test(data.accountId) || typeof data.isStudioOwner!=='boolean' ||
        (key===reservedName && !data.isStudioOwner) || profiles.has(key) ||
        byId.has(data.accountId) || byProof.has(data.proof))
      throw new Error('Invalid or duplicated Foundation account');
    profiles.set(key,data);byProof.set(data.proof,data);byId.set(data.accountId,data);
    for(const hold of data.formerNames){
      if(!hold || !namePattern.test(hold.name) || !Number.isFinite(hold.availableAt))throw new Error('Invalid Foundation username reservation');
      if(hold.availableAt>clock())holds.set(hold.name.toLowerCase(),{accountId:data.accountId,availableAt:hold.availableAt});
    }
  }
  function save() {
    if (!file) return;
    fs.mkdirSync(path.dirname(file),{recursive:true,mode:0o700});
    const temp = file+'.'+crypto.randomBytes(8).toString('hex')+'.tmp';
    try {
      fs.writeFileSync(temp,JSON.stringify([...byId.values()]),{mode:0o600,flag:'wx'});
      fs.renameSync(temp,file);
    } finally {
      try {fs.unlinkSync(temp);} catch (e) {if(e.code!=='ENOENT')throw e;}
    }
  }
  if (migrated) save();
  // A private startup allowlist, never a field accepted from a player or saved as part of their editable profile.
  const staffEntries=typeof staffAccountIds==='string' && staffAccountIds.length<=17000
    ? staffAccountIds.trim().split(/[\s,]+/).filter(Boolean) : [];
  const staff=staffEntries.length<=500 && staffEntries.every(id=>idPattern.test(id))
    ? new Set(staffEntries.filter(id=>byId.has(id))) : new Set();
  const isOwner = data => Boolean(data?.isStudioOwner && equalProof(data.proof,ownerProof));
  const isStaff = data => Boolean(data && !data.isStudioOwner && byId.get(data.accountId)===data && staff.has(data.accountId));
  function authenticate(key) {
    if (typeof key !== 'string' || !credentialPattern.test(key)) return null;
    const data = byProof.get(digest(key));
    return data && (!data.isStudioOwner || isOwner(data)) ? data : null;
  }
  function paidPlusUntil(data) {
    if(typeof verifiedPlusForAccount!=='function' || !data)return 0;
    try {
      // Trusted server-side cache/adapter only. Never infer this from client profile fields or local receipts.
      const expiry=verifiedPlusForAccount(data.accountId);
      return Number.isSafeInteger(expiry) && expiry>clock() ? expiry : 0;
    }catch{return 0;}
  }
  function cooldown(data) { return (isOwner(data) || paidPlusUntil(data)>clock()?15:30)*day; }
  function availableName(name,data) {
    if(name===reservedName && !isOwner(data))throw new Error('This username is reserved.');
    const person=profiles.get(name);
    if(person && person.accountId!==data?.accountId)throw new Error('That username is taken.');
    const hold=holds.get(name);
    if(hold && hold.availableAt<=clock())holds.delete(name);
    else if(hold && hold.accountId!==data?.accountId)throw new Error('That username is temporarily reserved.');
  }
  function colors(msg) {
    return {shirt:Number.isInteger(msg.shirt)&&msg.shirt>=0&&msg.shirt<=5?msg.shirt:0,
      pants:Number.isInteger(msg.pants)&&msg.pants>=0&&msg.pants<=5?msg.pants:0};
  }
  function changeColors(data,msg) {
    const {shirt,pants}=colors(msg);
    const optIn=typeof msg.plusBadgeOptIn==='boolean'?msg.plusBadgeOptIn:data.plusBadgeOptIn;
    if(data.shirt===shirt && data.pants===pants && data.plusBadgeOptIn===optIn)return;
    const previous={shirt:data.shirt,pants:data.pants,plusBadgeOptIn:data.plusBadgeOptIn};
    Object.assign(data,{shirt,pants,plusBadgeOptIn:optIn});
    try { save(); } catch(e) {Object.assign(data,previous);throw e;}
  }
  function claim(msg) {
    const {username,key}=msg, name=readName(username);
    if(typeof key!=='string'||!credentialPattern.test(key))throw new Error('Invalid player credential.');
    const proof=digest(key), current=authenticate(key);
    if(byProof.has(proof) && !current)throw new Error('Player account unavailable.');
    if(current){
      if(current.username.toLowerCase()!==name)throw new Error('Use Change username to update an existing profile.');
      changeColors(current,msg);return current;
    }
    const studio=equalProof(proof,ownerProof);
    checkName(username,studio);
    if(studio && name!==reservedName)throw new Error('Set up the reserved studio username first.');
    const data={accountId:randomId(),username:studio?'Freezer.wtf':username,proof,isStudioOwner:studio,renamedAt:0,formerNames:[],plusBadgeOptIn:false,...colors(msg)};
    availableName(name,data);
    if(profiles.size>=10000)throw new Error('Player registration is currently full.');
    profiles.set(name,data);byProof.set(proof,data);byId.set(data.accountId,data);
    try { save(); }
    catch(e){profiles.delete(name);byProof.delete(proof);byId.delete(data.accountId);throw e;}
    return data;
  }
  function rename(msg) {
    const data=authenticate(msg.key);
    if(!data)throw new Error('Sign in to an existing player profile first.');
    const current=data.username.toLowerCase(), target=readName(msg.username), time=clock();
    checkName(msg.username,isOwner(data));
    if(current===target)throw new Error('Enter a different username.');
    const nextAt=data.renamedAt?data.renamedAt+cooldown(data):0;
    if(nextAt>time)throw new Error('You can change your username in '+Math.ceil((nextAt-time)/day)+' days.');
    availableName(target,data);
    const previous={username:data.username,renamedAt:data.renamedAt,formerNames:data.formerNames};
    const previousHold=current===reservedName?null:{name:current,availableAt:time+30*day};
    data.formerNames=data.formerNames.filter(hold=>hold.availableAt>time && hold.name!==target && hold.name!==current);
    if(previousHold)data.formerNames.push(previousHold);
    data.username=target===reservedName?'Freezer.wtf':msg.username;data.renamedAt=time;
    try { save(); }
    catch(e){Object.assign(data,previous);throw e;}
    profiles.delete(current);profiles.set(target,data);holds.delete(target);
    if(previousHold)holds.set(current,{accountId:data.accountId,availableAt:previousHold.availableAt});
    return data;
  }
  function publicProfile(data) {
    if (!data) return {};
    const ownerBadge=isOwner(data), time=clock();
    const plusBadgeUntil=data.plusBadgeOptIn?(ownerBadge?time+150_000:Math.min(time+150_000,paidPlusUntil(data))):0;
    return {playerName:data.username,ownerBadge,staffBadge:isStaff(data),plusBadgeUntil,shirt:data.shirt,pants:data.pants};
  }
  function privateProfile(data) {
    const paidUntil=paidPlusUntil(data), now=clock(), owner=isOwner(data);
    return {...publicProfile(data),accountId:data.accountId,verifiedPlus:owner || paidUntil>now,
      plusExpiresAt:owner?0:paidUntil,plusBadgeOptIn:data.plusBadgeOptIn,nextRenameAt:data.renamedAt?data.renamedAt+cooldown(data):0};
  }
  function workshopAccessMs(data) {
    if (isOwner(data) || isStaff(data)) return 12_000;
    return Math.max(0,Math.min(12_000,paidPlusUntil(data)-clock()));
  }
  return {claim,rename,authenticate,publicProfile,privateProfile,workshopAccessMs};
}
module.exports = { createProfiles, digest };
