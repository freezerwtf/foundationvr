'use strict';
const assert=require('node:assert/strict');
const {test}=require('node:test');
const {checkName,readName}=require('./name-policy');

test('rejects case-folded impersonation, scam and high-confidence abusive names',()=>{
  for(const name of ['Foundation','F0und4tion','F-o-u-n-d-a-t-i-o-n','Freezer','Freezer-WTF','FrEEEzer','freezerwTf',
    'FoundationStaff','Freezer_WTF-Support','FreezerAdmin123','Foundation0wner','0wner','OfficialStaff','Support-Team',
    'GiftCardRedeem','Giveaway123','F-u-c-k','phuck-Foundation','N1gg3r','F.A.G.G.O.T','Sh1t','FREEZER.WTF'])
    assert.throws(()=>checkName(name,false),/Choose a different username|reserved/,name);
  assert.throws(()=>checkName('Freezer-wtf',true),/different username/);
  assert.doesNotThrow(()=>checkName('Freezer.wtf',true));
  for(const name of ['Rivet-17','Ax3','Scunthorpe','Assassin','sky_smith','Freezersmith','Bookkeeper','crafting.assist','X'.repeat(20)])
    assert.doesNotThrow(()=>checkName(name,false),name);
  for(const name of ['ab','x'.repeat(21),'-saw','white space','fоundation','<owner>','🚧abc'])
    assert.throws(()=>readName(name),/Use 3-20/);
});
