'use strict';
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const {checkName,readName,namePattern,reservedName}=require('./name-policy');
const { isMetaId, metaIdentityDigest } = require('./meta-user-verifier');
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
function createProfiles({ file, ownerProof, clock=Date.now, staffAccountIds, metaAppId, metaOwnerUserId, metaStaffUserIds }) {
  const profiles = new Map(), byProof = new Map(), byId = new Map(), byMeta = new Map(), holds = new Map();
  let migrated=false;
  if (file && fs.existsSync(file)) for (const data of JSON.parse(fs.readFileSync(file,'utf8'))) {
    if (!data || !namePattern.test(data.username) || !/^[a-f0-9]{64}$/.test(data.proof))
      throw new Error('Invalid Foundation profiles database');
    const key=data.username.toLowerCase();
    if (!data.accountId) {data.accountId=randomId();migrated=true;}
    if (data.isStudioOwner===undefined) {data.isStudioOwner=false;migrated=true;}
    if (!Number.isFinite(data.renamedAt)) {data.renamedAt=0;migrated=true;}
    if (!Array.isArray(data.formerNames)) {data.formerNames=[];migrated=true;}
    if(typeof data.plusBadgeOptIn!=="boolean"){data.plusBadgeOptIn=false;migrated=true;}
    if (!idPattern.test(data.accountId) || typeof data.isStudioOwner!=='boolean' ||
        (data.metaIdentity !== undefined && (!/^[a-f0-9]{64}$/.test(data.metaIdentity) || byMeta.has(data.metaIdentity))) ||
        profiles.has(key) ||
        byId.has(data.accountId) || byProof.has(data.proof))
      throw new Error('Invalid or duplicated Foundation account');
    profiles.set(key,data);byProof.set(data.proof,data);byId.set(data.accountId,data); if(data.metaIdentity)byMeta.set(data.metaIdentity,data);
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
  const metaOwner = isMetaId(metaOwnerUserId) ? metaIdentityDigest(metaAppId,metaOwnerUserId) : null;
  const metaStaffEntries = typeof metaStaffUserIds==='string' && metaStaffUserIds.length<=11000
    ? metaStaffUserIds.trim().split(/[\s,]+/).filter(Boolean) : [];
  const metaStaff = metaStaffEntries.length<=500 && metaStaffEntries.every(isMetaId)
    ? new Set(metaStaffEntries.map(id=>metaIdentityDigest(metaAppId,id)).filter(Boolean)) : new Set();
  // Explicit constructor-only legacy fixtures; production grants come only from verified Meta links.
  const isLegacyOwner = data => Boolean(data?.isStudioOwner && equalProof(data.proof,ownerProof));
  const isMetaOwner = data => Boolean(metaOwner && data?.metaIdentity===metaOwner);
  const isMetaStaff = data => Boolean(data?.metaIdentity && !isMetaOwner(data) && metaStaff.has(data.metaIdentity));
  const isOwner = data => isMetaOwner(data) || isLegacyOwner(data);
  const isStaff = data => isMetaStaff(data) || Boolean(data && !isOwner(data) && byId.get(data.accountId)===data && staff.has(data.accountId));
  function authenticate(key) {
    if (typeof key !== 'string' || !credentialPattern.test(key)) return null;
    const data = byProof.get(digest(key));
    return data && (!(data.isStudioOwner || data.username.toLowerCase()===reservedName) || isOwner(data)) ? data : null;
  }
  const renameCooldown=15*day;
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
    if(data.shirt===shirt && data.pants===pants)return;
    const previous={shirt:data.shirt,pants:data.pants};
    Object.assign(data,{shirt,pants});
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
    return createAccount(msg,proof,name,undefined);
  }
  function createAccount(msg,proof,name,metaIdentity) {
    const studio=equalProof(proof,ownerProof);
    const metaFields=metaIdentity?{metaIdentity}:{};
    const data={accountId:randomId(),username:name===reservedName?'Freezer.wtf':msg.username,proof,isStudioOwner:studio,renamedAt:0,formerNames:[],plusBadgeOptIn:false,...colors(msg),...metaFields};
    checkName(msg.username,isOwner(data));
    if(studio && !metaIdentity && name!==reservedName)throw new Error('Set up the reserved studio username first.');
    availableName(name,data);
    if(profiles.size>=10000)throw new Error('Player registration is currently full.');
    profiles.set(name,data);byProof.set(proof,data);byId.set(data.accountId,data);
    if(metaIdentity)byMeta.set(metaIdentity,data);
    try { save(); }
    catch(e){profiles.delete(name);byProof.delete(proof);byId.delete(data.accountId);if(metaIdentity)byMeta.delete(metaIdentity);throw e;}
    return data;
  }
  // The server must validate the fresh nonce with Meta before calling this.
  // Raw app-scoped IDs are not persisted or sent in any profile response.
  function linkVerifiedMeta(msg, userId) {
    const metaIdentity=metaIdentityDigest(metaAppId,userId);
    if(!metaIdentity)throw new Error('Meta linking is not configured.');
    if(typeof msg.key!=='string'||!credentialPattern.test(msg.key))throw new Error('Invalid player credential.');
    const proof=digest(msg.key), known=byProof.get(proof), linked=byMeta.get(metaIdentity);
    // A legacy Owner row can be migrated only with its original profile key AND a valid proof
    // for the configured Meta Owner. No migration is inferred from any spelling of its username.
    const current=authenticate(msg.key) || (known?.isStudioOwner && metaIdentity===metaOwner ? known : null);
    if(known && !current)throw new Error('Player account unavailable.');
    if(linked && linked!==current)throw new Error('This Meta account is already linked to another Foundation profile.');
    if(current) {
      if(current.metaIdentity && current.metaIdentity!==metaIdentity)
        throw new Error('This Foundation profile is already linked to another Meta account.');
      if(current.metaIdentity===metaIdentity)return current;
      // Username changes remain a separate deliberate operation.
      current.metaIdentity=metaIdentity;byMeta.set(metaIdentity,current);
      try{save();}catch(e){delete current.metaIdentity;byMeta.delete(metaIdentity);throw e;}
      return current;
    }
    if(!msg.username)throw new Error('Choose a username to create a linked Foundation profile.');
    return createAccount(msg,proof,readName(msg.username),metaIdentity);
  }
  function rename(msg) {
    const data=authenticate(msg.key);
    if(!data)throw new Error('Sign in to an existing player profile first.');
    const current=data.username.toLowerCase(), target=readName(msg.username), time=clock();
    checkName(msg.username,isOwner(data));
    if(current===target)throw new Error('Enter a different username.');
    const nextAt=data.renamedAt?data.renamedAt+renameCooldown:0;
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
    return {playerName:data.username,ownerBadge:isOwner(data),staffBadge:isStaff(data),plusBadgeUntil:0,shirt:data.shirt,pants:data.pants};
  }
  function privateProfile(data) {
    // Keep inert fields for older clients, but free access is not a simulated purchase or badge.
    return {...publicProfile(data),accountId:data.accountId,metaLinked:Boolean(data.metaIdentity),freeWorkshopContent:true,
      allPaidContent:false,verifiedPlus:false,plusExpiresAt:0,plusBadgeOptIn:false,
      commerceEnabled:false,commerceState:'disabled',approvedPackSkus:[],approvedPlusSku:'',ownedPackSkus:[],commerceValidUntil:0,
      nextRenameAt:data.renamedAt?data.renamedAt+renameCooldown:0};
  }
  return {claim,rename,linkVerifiedMeta,authenticate,publicProfile,privateProfile};
}
module.exports = { createProfiles, digest };
