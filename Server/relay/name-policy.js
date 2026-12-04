'use strict';

const namePattern = /^[a-z0-9][a-z0-9_.-]{2,19}$/i;
const reservedName = 'freezer.wtf';
const reject = () => new Error('Choose a different username.');
const leet = {0:'o',1:'i',2:'z',3:'e',4:'a',5:'s',6:'g',7:'t',8:'b',9:'g'};
const leetAlt = {...leet,1:'l'};
const privileged = new Set(['admin','administrator','owner','mod','moderator','staff','team','developer','dev','support',
  'supportteam','helpdesk','helpteam','trustandsafety','security','official','studio','system','service','verified','billing',
  'payments','refund','refunds','freeplus','freecredits','freegift','giveaway','giveaways','giftcard','claimreward']);
const brand = new Set(['freezer','freezerwtf','foundation','promethium']);
const vulgar = new Set(['ass','bitch','bastard','slut','whore','dick','piss','crap','damn','shit','cunt','fuck','fucker',
  'nigger','nigga','faggot','fag','chink','kike','spic','paki','tranny','retard','retarded','kys']);
const strongEmbedded = /(?:motherfuck|fuck|nigg[ae]r?|faggot|trann(y|ie)|killall)/;
const fold = (value, map) => value.replace(/[0-9]/g,c=>map[c]).replace(/[^a-z]/g,'');
const collapse = value => value.replace(/(.)\1+/g,'$1');
const brandedOrPrivileged = value => brand.has(value) || privileged.has(value) ||
  [...brand].some(brandWord=>[...privileged].some(role=>[brandWord+role,role+brandWord].some(term=>
    value===term || (value.startsWith(term)&&/^(?:chat|team|uk|vr|account|centre|center|help|bot)$/.test(value.slice(term.length)))))) ||
  /^(?:officialstaff|supportbot|accounthelpdesk|accountverification|foundationsupport|freezersupport|freezerwtfsupport|metaquestsupport|discordsupport|freezeradmin|foundationadmin|teamowner|developersupport|staffsupport|billingteam|giftcardredeem|verificationbot)$/.test(value);
function readName(username) {
  if (typeof username!=='string' || !namePattern.test(username)) throw new Error('Use 3-20 letters, numbers, dots, dashes or underscores.');
  return username.toLowerCase();
}
function checkName(username,studio) {
  const lower=readName(username);
  if(lower===reservedName) {
    if(studio)return;
    throw new Error('This username is reserved.');
  }
  // ASCII-only avoids mixed Unicode scripts. Check separated words and separator-free/leet spellings,
  // but only a small high-confidence set as substrings, to avoid rejecting names like Scunthorpe.
  const withoutNoise=lower.replace(/^[\d_.-]+|[\d_.-]+$/g,'');
  const tokens=lower.split(/[_.-]+/).filter(Boolean);
  for(const map of [leet,leetAlt]) {
    const variants=new Set([fold(lower,map),fold(withoutNoise,map),...tokens.map(part=>fold(part,map))]);
    for(const variant of variants) {
      if(!variant)continue;
      if(vulgar.has(variant) || strongEmbedded.test(variant) || brandedOrPrivileged(variant))throw reject();
      // De-repetition catches deliberate repeated letters without treating an innocent substring as profanity.
      if([...brand,...privileged,...vulgar].some(term=>collapse(term)===collapse(variant)))throw reject();
    }
  }
}
module.exports={checkName,readName,namePattern,reservedName};
