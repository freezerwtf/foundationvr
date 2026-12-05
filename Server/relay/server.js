'use strict';
const http = require('node:http');
const crypto = require('node:crypto');
const { WebSocketServer, WebSocket } = require('ws');

const { createProfiles } = require('./profiles');
const { createMetaUserVerifier, isMetaId } = require('./meta-user-verifier');
const { createBugReportHandler } = require('./bug-reports');
const path = require('node:path');
const fs = require('node:fs');
const VERSION = 1;
const PROFILE_VERSION = 2;
const INVITE_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const SHORT_INVITE = /^(?=.*[A-Z])(?=.*[2-9])[A-HJ-NP-Z2-9]{6}$/;
function shortCode() {
  for (;;) {
    const c = Array.from({length:6}, () => INVITE_ALPHABET[crypto.randomInt(INVITE_ALPHABET.length)]).join('');
    if (SHORT_INVITE.test(c)) return c;
  }
}
const MAX_FRAME = 8_000_000;
const CODE_TTL = 15 * 60_000;
const RESUME_TTL = 5 * 60_000;

const token = () => crypto.randomBytes(32).toString('base64url');
const digest = value => crypto.createHash('sha256').update(value).digest('hex');
const code = () => crypto.randomBytes(10).toString('hex').toUpperCase();

function send(socket, value) {
  if (!socket || socket.readyState !== WebSocket.OPEN) return;
  const message=JSON.stringify(value);
  if (value.type==='game' && socket.testDelay>0) {
    setTimeout(() => { if(socket.readyState===WebSocket.OPEN)socket.send(message); },socket.testDelay);
  } else socket.send(message);
}
function error(socket, message) { send(socket, { type: 'error', message }); }
function visibleInvite(room, version) { return { type: 'invite', code: version === PROFILE_VERSION ? room.shortCode : room.code, expiresAt: room.codeExpires }; }
function createServer(options = {}) {
  const now=options.clock || Date.now;
  const rooms=new Map(), invitations=new Map(), onlineWorlds=new Map();
  const profileFile = options.profileFile || process.env.FOUNDATION_PROFILE_FILE || (require.main===module ? path.join(process.cwd(),'profiles.private.json') : null);
  const worldFile = options.worldFile || process.env.FOUNDATION_WORLD_FILE || (profileFile ? path.join(path.dirname(profileFile),'world-invites.private.json') : null);
  const worldCodes=new Map(), usedCodes=new Set();
  if(worldFile && fs.existsSync(worldFile)) {
    const state=JSON.parse(fs.readFileSync(worldFile,'utf8'));
    if(!Array.isArray(state.worlds) || !Array.isArray(state.used))throw new Error('Invalid world invite database');
    for(const c of state.used){if(!SHORT_INVITE.test(c) || usedCodes.has(c))throw new Error('Invalid world invite code');usedCodes.add(c);}
    const current=new Set();
    for(const [id,c] of state.worlds){if(!/^[a-f0-9]{32}:[a-f0-9]{32}$/.test(id) || worldCodes.has(id) || !usedCodes.has(c) || current.has(c))throw new Error('Invalid world invite record');worldCodes.set(id,c);current.add(c);}
  }
  function persistCodes(){
    if(!worldFile)return;
    fs.mkdirSync(path.dirname(worldFile),{recursive:true,mode:0o700});
    const temp=worldFile+'.'+crypto.randomBytes(8).toString('hex')+'.tmp';
    try{
      fs.writeFileSync(temp,JSON.stringify({worlds:[...worldCodes],used:[...usedCodes]}),{mode:0o600,flag:'wx'});
      fs.renameSync(temp,worldFile);
    }finally{try{fs.unlinkSync(temp);}catch(e){if(e.code!=='ENOENT')throw e;}}
  }
function makeInvite(room, version, rotate=false) {
  if(version===PROFILE_VERSION){
    const previous=room.worldKey?worldCodes.get(room.worldKey):null;
    let next=previous;
    if(!next || rotate){
      if(room.worldKey && (usedCodes.size>=100000 || (!previous && worldCodes.size>=10000)))throw new Error('World invite storage is full');
      do next=shortCode(); while(usedCodes.has(next) || invitations.has(digest(next)));
      if(room.worldKey){
        worldCodes.set(room.worldKey,next);usedCodes.add(next);
        try{persistCodes();}catch(e){usedCodes.delete(next);if(previous)worldCodes.set(room.worldKey,previous);else worldCodes.delete(room.worldKey);throw e;}
      }
    }
    if(room.shortCode)invitations.delete(digest(room.shortCode));
    room.shortCode=next;room.codeExpires=0;
    invitations.set(digest(next),room);
  }else{
    if(room.code)invitations.delete(digest(room.code));
    do room.code=code(); while(invitations.has(digest(room.code)));
    room.codeExpires=now()+CODE_TTL;
    invitations.set(digest(room.code),room);
  }
  return visibleInvite(room, version);
}
function endRoom(room) {
  if (!rooms.delete(room.id)) return;
  invitations.delete(digest(room.code));
  invitations.delete(digest(room.shortCode));
  if(room.worldKey)onlineWorlds.delete(room.worldKey);
  for (const member of room.members.values()) {
    send(member.socket, { type: 'ended' });
    member.socket?.close(1000, 'Room closed');
  }
}
  const metaAppId=options.metaAppId ?? process.env.FOUNDATION_META_APP_ID;
  const metaVerifier=options.metaUserVerifier ?? createMetaUserVerifier({
    appId:metaAppId,appSecret:process.env.FOUNDATION_META_APP_SECRET
  });
  const profiles=createProfiles({file:profileFile,ownerProof:options.ownerProof,
    clock:()=>now(),
    staffAccountIds:options.staffAccountIds,metaAppId,
    metaOwnerUserId:options.metaOwnerUserId ?? process.env.FOUNDATION_META_OWNER_USER_ID,
    metaStaffUserIds:options.metaStaffUserIds ?? process.env.FOUNDATION_META_STAFF_USER_IDS});
  // In production Cloudflare rewrites this header. Never trust it on a directly reachable origin.
  const useCloudflareAddress = process.env.FOUNDATION_TRUST_CLOUDFLARE_IP==='1';
  const attempts=new Map();
  function limit(ip, kind, max) {
    const key=kind+':'+ip, time=now();
    let entry=attempts.get(key);
    if (!entry || entry.until<=time) {entry={until:time+60_000,total:0};attempts.set(key,entry);}
    return ++entry.total<=max && attempts.size<=10000;
  }
  const bugReportHandler = createBugReportHandler();
  // Legacy v2 resource-availability field; not a purchase, badge or editor permission.
  function activeWorkshopAccessMs(room) {
    if (room?.protocol!==PROFILE_VERSION) return 0;
    const host=room.members.get(room.owner);
    if (host?.socket?.readyState!==WebSocket.OPEN) return 0;
    return 12_000;
  }
  const server = http.createServer((req, res) => {
    if (bugReportHandler(req,res)) return;
    if (req.method==='GET' && req.url==='/healthz') {
      res.writeHead(200,{'Content-Type':'application/json','Cache-Control':'no-store'});
      res.end(JSON.stringify({status:'ok',protocols:[VERSION,PROFILE_VERSION]}));return;
    }
    res.writeHead(404); res.end();
  });
  const wss = new WebSocketServer({ server, maxPayload: MAX_FRAME, perMessageDeflate: false });
  const addressConnections=new Map();
  const configuredLimit=Number(process.env.FOUNDATION_SOCKET_LIMIT || 64);
  const maxConnections=Number.isInteger(configuredLimit)?Math.min(128,Math.max(8,configuredLimit)):64;
  wss.on('connection', (socket, req) => {
    let protocol=0;
    const addressHeader=req.headers['cf-connecting-ip'];
    const realIp=useCloudflareAddress && typeof addressHeader==='string' && require('node:net').isIP(addressHeader)
      ? addressHeader : req.socket.remoteAddress;
    if(wss.clients.size>maxConnections) return socket.close(1013,'Server busy');
    if(useCloudflareAddress && (addressConnections.get(realIp)||0)>=12) return socket.close(1013,'Too many connections');
    addressConnections.set(realIp,(addressConnections.get(realIp)||0)+1);
    socket.once('close',()=>{
      const remaining=(addressConnections.get(realIp)||1)-1;
      if(remaining>0)addressConnections.set(realIp,remaining);else addressConnections.delete(realIp);
    });
    socket.testDelay=Math.max(0,Math.min(250,Number(process.env.FOUNDATION_RELAY_DELAY_MS)||0));
    let room = null, member = null, count = 0, windowStart = now();
    const timer = setTimeout(() => { if (!member) socket.close(1008, 'Handshake timeout'); }, 8000);
    let profileRequestPending=false;
    socket.on('message', async (raw, binary) => {
      try {
        if (profileRequestPending) return socket.close(1008,'Profile request in progress');
        if (binary) return socket.close(1003, 'Text only');
        if ((!member || member.role !== 'admin') && raw.length > 2048) return socket.close(1009, 'Message too large');
        if (now() - windowStart >= 1000) { windowStart = now(); count = 0; }
        if (++count > 50) return socket.close(1008, 'Rate limit');
        const msg = JSON.parse(raw.toString('utf8'));
        if (!msg || typeof msg !== 'object' || Array.isArray(msg) || typeof msg.type !== 'string') return socket.close(1008, 'Invalid message');
        if (!member) {
          protocol=msg.version;
          if (protocol!==VERSION && protocol!==PROFILE_VERSION) return socket.close(1008,'Unsupported version');
          if (protocol===PROFILE_VERSION && msg.type==='profile') {
            if (!limit(realIp,'profile',30) || !limit('global','profile',120)) {error(socket,'Too many profile requests. Try again in a minute.');return socket.close(1008);}
            try {
              if (msg.operation && !['rename','lookup','meta_link'].includes(msg.operation)) throw new Error('Unsupported player profile operation.');
              let player;
              if (msg.operation==='meta_link') {
                if (!limit(realIp,'meta_link',10) || !limit('global','meta_link',60))
                  throw new Error('Too many Meta verification requests. Try again in a minute.');
                if (!isMetaId(metaAppId)) throw new Error('Meta linking is not configured.');
                if (!isMetaId(msg.metaUserId) || typeof msg.metaNonce!=='string' || !/^[\x21-\x7e]{1,1800}$/.test(msg.metaNonce))
                  throw new Error('Invalid Meta user proof.');
                if (typeof msg.key!=='string' || !/^[A-F0-9]{32,64}$/.test(msg.key)) throw new Error('Invalid player credential.');
                profileRequestPending=true;
                let verification;
                try {verification=await metaVerifier({userId:msg.metaUserId,nonce:msg.metaNonce});}
                catch {throw new Error('Meta verification is temporarily unavailable.');}
                if (socket.readyState!==WebSocket.OPEN) return;
                if (verification?.status==='not_configured') throw new Error('Meta linking is not configured.');
                if (verification?.status==='rejected' || verification?.status==='invalid_input')
                  throw new Error('Meta could not verify that account. Get a fresh proof and try again.');
                if (verification?.status!=='verified') throw new Error('Meta verification is temporarily unavailable.');
                player=profiles.linkVerifiedMeta({...msg,username:msg.playerName},msg.metaUserId);
              } else {
                player = msg.operation==='rename' ? profiles.rename({...msg,username:msg.playerName}) :
                  msg.operation==='lookup' || !msg.playerName ? profiles.authenticate(msg.key) : profiles.claim({...msg,username:msg.playerName});
              }
              if (!player) throw new Error('Profile not found. Choose a username to play online.');
              send(socket,{type:'profile',...profiles.privateProfile(player)});
            } catch (e) {
              error(socket,e.code?'Profile storage unavailable. Please try again later.':e.message);
            }
            return socket.close(1000);
          }
          const profile = protocol===PROFILE_VERSION && msg.type!=='resume' ? profiles.authenticate(msg.key) : null;
          if (protocol===PROFILE_VERSION && msg.type!=='resume' && !profile) return socket.close(1008,'Player profile required');
          if (msg.type === 'create') {
            if (rooms.size>=128 || (protocol===PROFILE_VERSION && !limit(realIp,'create',40))) return socket.close(1008,'Rooms are full. Try again later.');
            if(profile && msg.worldId!=null && (typeof msg.worldId!=='string' || !/^[a-f0-9]{32}$/.test(msg.worldId)))return socket.close(1008,'Invalid world identity');
            const worldKey=profile && msg.worldId ? profile.accountId+':'+msg.worldId : null;
            const existing=worldKey && onlineWorlds.get(worldKey);
            if(existing && existing.members.get(existing.owner)?.socket?.readyState===WebSocket.OPEN){error(socket,'This world is already hosted. Close it on your other device first.');return socket.close(1008);}
            if(existing)endRoom(existing);
            const secret = token();
            room = { id: token(), members: new Map(), banned: new Set(), owner: digest(secret), expires: 0, code: '', shortCode:'', protocol,worldKey };
            let invite;
            try{invite=makeInvite(room,protocol);}catch(e){error(socket,'Could not save this world invite. Try again later.');return socket.close(1011);}
            member = { id: room.owner, role: 'admin', socket, expires: 0, generation: 1, profile };
            room.members.set(member.id, member); rooms.set(room.id, room);
            if(worldKey)onlineWorlds.set(worldKey,room);
            send(socket, { type: 'created', resume: secret, code: invite.code, expiresAt: invite.expiresAt, ...profiles.publicProfile(profile) });
          } else if (msg.type === 'join') {
            const validCode=typeof msg.code==='string' && (protocol===PROFILE_VERSION ? SHORT_INVITE.test(msg.code) : /^[A-F0-9]{20}$/.test(msg.code));
            if (!validCode) return socket.close(1008, 'Invalid invite');
            if (protocol===PROFILE_VERSION && (!limit(realIp,'join',25) || !limit('global','join',200))) return socket.close(1008, 'Too many join attempts');
            room = invitations.get(digest(msg.code));
            if (!room || room.protocol!==protocol || (room.codeExpires>0 && room.codeExpires <= now()) || room.members.get(room.owner)?.socket?.readyState!==WebSocket.OPEN) {
              if(protocol===PROFILE_VERSION)error(socket,'No online world matches that code. Check the code and ask the host to open their world.');
              return socket.close(1008, 'Invite unavailable');
            }
            if (profile && room.banned.has(profile.accountId)) return socket.close(1008,'Invite unavailable');
            if (profile && Array.from(room.members.values()).some(m=>m.profile?.accountId===profile.accountId && m.socket)) return socket.close(1008,'This account is already in the room');
            if (room.members.size >= 32) return socket.close(1008, 'Room session limit');
            if ([...room.members.values()].some(m => m.role !== 'admin' && m.socket)) return socket.close(1008, 'Room full');
            const secret = token(); member = { id: digest(secret), role: 'viewer', socket, expires: 0, generation: 1, profile };
            room.members.set(member.id, member);
            send(socket, { type: 'joined', resume: secret, role: member.role, generation: room.members.get(room.owner).generation, workshopAccessMs:activeWorkshopAccessMs(room), ...profiles.publicProfile(room.members.get(room.owner).profile), ownOwnerBadge:profiles.publicProfile(member.profile).ownerBadge===true });
            send(room.members.get(room.owner).socket, { type: 'peer_joined', peer: member.id, role: member.role, generation: member.generation, ...profiles.publicProfile(member.profile) });
          } else if (msg.type === 'resume') {
            if (typeof msg.resume !== 'string' || msg.resume.length > 64) return socket.close(1008, 'Invalid session');
            const id = digest(msg.resume);
            for (const candidate of rooms.values()) if (candidate.members.has(id)) { room = candidate; break; }
            member = room?.members.get(id);
            if (!member || room.protocol!==protocol || member.socket || member.expires <= now()) return socket.close(1008, 'Session unavailable');
            if (member.profile && (protocol!==PROFILE_VERSION || profiles.authenticate(msg.key)?.accountId!==member.profile.accountId))
              return socket.close(1008,'Session unavailable');
            member.socket = socket; member.expires = 0; member.generation++; room.expires = 0;
            send(socket, { type: 'resumed', role: member.role, generation: room.members.get(room.owner).generation, hostOnline: !!room.members.get(room.owner).socket, workshopAccessMs:activeWorkshopAccessMs(room), ...profiles.publicProfile(room.members.get(room.owner).profile), ownOwnerBadge:profiles.publicProfile(member.profile).ownerBadge===true });
            if (member.role === 'admin') {
              send(socket,visibleInvite(room,protocol));
              for (const guest of room.members.values()) if (guest.role !== 'admin' && guest.socket) {
                send(socket, { type: 'peer_joined', peer: guest.id, role: guest.role, generation: guest.generation, ...profiles.publicProfile(guest.profile) });
                send(guest.socket, { type: 'host_reconnected', generation: member.generation, workshopAccessMs:activeWorkshopAccessMs(room) });
              }
            }
            else send(room.members.get(room.owner)?.socket, { type: 'peer_joined', peer: member.id, role: member.role, generation: member.generation, ...profiles.publicProfile(member.profile) });
          } else return socket.close(1008, 'Handshake required');
          clearTimeout(timer); return;
        }
        if (room.members.get(member.id) !== member) return socket.close(1008,'Session revoked');
        if (member.role === 'admin' && msg.type === 'end') return endRoom(room);
        if (member.role === 'admin' && msg.type === 'rotate') {
          try{return send(socket,makeInvite(room,protocol,true));}
          catch(e){return error(socket,'Could not save a new code. Your current code still works.');}
        }
        if (member.role === 'admin' && ['role','kick','ban'].includes(msg.type)) {
          const peer = room.members.get(msg.peer);
          if (!peer || peer.role === 'admin') return error(socket, 'Unknown player');
          if (msg.type === 'role') {
            if (!['viewer','editor'].includes(msg.role)) return error(socket, 'Invalid role');
            peer.role = msg.role; send(peer.socket, { type: 'role', role: peer.role });
            send(socket, { type: 'role_changed', peer: peer.id, role: peer.role });
          } else {
            room.members.delete(peer.id); send(peer.socket, { type: msg.type === 'ban' ? 'banned' : 'kicked' });
            peer.socket?.close(1000, 'Removed by host');
            if (msg.type === 'ban') {
              if (peer.profile) room.banned.add(peer.profile.accountId);
              if(protocol===VERSION)send(socket,makeInvite(room,protocol));
            }
          }
          return;
        }
        if (msg.type !== 'game' || typeof msg.payload !== 'string') return error(socket, 'Unsupported message');
        let payload; try { payload = JSON.parse(msg.payload); } catch { return socket.close(1008, 'Invalid game message'); }
        if (!payload || typeof payload.kind !== 'string') return socket.close(1008, 'Invalid game message');
        if (member.role === 'admin' && payload.kind !== 'site' && raw.length > 8192) return socket.close(1009, 'Message too large');
        if (member.role === 'admin') {
          if (!['site','move','pose','reply','role','mixerStop','rackGrant','rackRevoke','sawGrant','sawRevoke'].includes(payload.kind)) return error(socket, 'Host message rejected');
          for (const peer of room.members.values()) if (peer.role !== 'admin') send(peer.socket, { type: 'game', generation: member.generation, payload: msg.payload, workshopAccessMs:activeWorkshopAccessMs(room), ...profiles.publicProfile(member.profile) });
        } else {
          if (!['pose','edit','mixer','roll'].includes(payload.kind)) return error(socket, 'Guest message rejected');
          if (payload.kind !== 'pose' && member.role !== 'editor') return error(socket, 'Viewer access');
          const owner = room.members.get(room.owner)?.socket;
          if (!owner || owner.readyState !== WebSocket.OPEN) return error(socket, 'Host disconnected');
          const workshopAccessMs=activeWorkshopAccessMs(room);

          send(owner, { type: 'game', peer: member.id, generation: member.generation, payload: msg.payload, workshopAccessMs, ...profiles.publicProfile(member.profile) });
        }
      } catch { socket.close(1008, 'Malformed message'); }
    });
    socket.on('close', () => {
      clearTimeout(timer);
      if (!member || member.socket !== socket) return;
      member.socket = null; member.expires = now() + RESUME_TTL;
      if (member.role === 'admin') {
        room.expires = member.expires;
        for (const peer of room.members.values()) if (peer.role !== 'admin') send(peer.socket, { type: 'host_disconnected', generation: member.generation });
      } else send(room.members.get(room.owner)?.socket, { type: 'peer_left', peer: member.id, generation: member.generation });
    });
    socket.on('error', () => {});
  });
  const sweep = setInterval(() => {
    for (const [key,entry] of attempts) if (entry.until<=now()) attempts.delete(key);
    for (const room of rooms.values()) {
      if (room.expires && room.expires <= now()) { endRoom(room); continue; }
      for (const member of room.members.values()) if (member.role !== 'admin' && !member.socket && member.expires <= now()) room.members.delete(member.id);
    }
  }, 10000); sweep.unref();
  server.on('close', () => { clearInterval(sweep); wss.close(); });
  return server;
}
if (require.main === module) createServer().listen(Number(process.env.FOUNDATION_PORT || 8787), '127.0.0.1', () => console.log('Foundation relay listening on loopback'));
module.exports = { createServer };
