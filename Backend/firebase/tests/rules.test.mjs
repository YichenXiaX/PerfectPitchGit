import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';

function instructionWrite(u, group='intuitive') {
  return write(u.path+'/study/instructions', {schemaVersion:1,group,assignedAt:stamp,introSeenAt:null}, false);
}
function acknowledgeInstructions(u) {
  return {update:{name:root+'/'+u.path+'/study/instructions',fields:{}},updateMask:{fieldPaths:[]},
    updateTransforms:[{fieldPath:'introSeenAt',setToServerValue:'REQUEST_TIME'}]};
}

test('instruction assignment is owned, immutable, and survives a new login', async () => {
  const u=await prepared(), stranger=await prepared();
  const path=u.path+'/study/instructions';
  denied(await commit(stranger,[instructionWrite(u)]));
  denied(await commit(null,[instructionWrite(u)]));
  denied(await commit(u,[instructionWrite(u,'choose-my-own')]));
  allowed(await commit(u,[instructionWrite(u)]));
  const original=await read(u,path); allowed(original);
  assert.equal(document(original).introSeenAt,null);
  denied(await read(stranger,path));
  denied(await commit(u,[{update:{name:root+'/'+path,fields:{group:encode('deliberate')}},updateMask:{fieldPaths:['group']}}]));
  denied(await commit(u,[{delete:root+'/'+path}]));
  allowed(await commit(u,[acknowledgeInstructions(u)]));
  const acknowledged=document(await read(u,path));
  assert.equal(acknowledged.group,'intuitive');
  assert.equal(acknowledged.assignedAt,document(original).assignedAt);
  assert.ok(acknowledged.introSeenAt);
  denied(await commit(u,[{update:{name:root+'/'+path,fields:{introSeenAt:encode(null)}},updateMask:{fieldPaths:['introSeenAt']}}]));
  const signed=await call(`${auth}/accounts:signInWithPassword?key=test-key`,null,{email:u.email,password:u.password,returnSecureToken:true});
  allowed(signed);
  assert.deepEqual(document(await read({...u,token:signed.body.idToken},path)),acknowledged);
});

test('concurrent first logins create only one instruction assignment', async () => {
  const u=await prepared();
  const results=await Promise.all(['intuitive','deliberate'].map(group=>commit(u,[instructionWrite(u,group)])));
  assert.equal(results.filter(r=>r.status===200).length,1);
  const first=document(await read(u,u.path+'/study/instructions'));
  const retry=await commit(u,[instructionWrite(u,first.group==='intuitive'?'deliberate':'intuitive')]);
  assert.notEqual(retry.status,200);
  assert.deepEqual(document(await read(u,u.path+'/study/instructions')),first);
});

test('new sessions keep the acknowledged condition and a positive reminder interval', async () => {
  for (const group of ['intuitive','deliberate']) {
    const u=await prepared();
    const savedConsent=document(await read(u,u.path)).consentReceiptId;
    const s={...session({requestId:savedConsent}),instructionGroup:group,instructionReminderInterval:1};
    const path=u.path+'/sessions/'+randomUUID();
    denied(await commit(u,[write(path,s,false)]));
    allowed(await commit(u,[instructionWrite(u,group)]));
    denied(await commit(u,[write(path,s,false)]));
    allowed(await commit(u,[acknowledgeInstructions(u)]));
    allowed(await commit(u,[write(path,s,false)]));
    denied(await commit(u,[write(u.path+'/sessions/'+randomUUID(),{...s,instructionGroup:group==='intuitive'?'deliberate':'intuitive'},false)]));
    for (const n of [0,-1,1.5]) denied(await commit(u,[write(u.path+'/sessions/'+randomUUID(),{...s,instructionReminderInterval:n},false)]));
    allowed(await commit(u,[write(u.path+'/sessions/'+randomUUID(),{...s,instructionReminderInterval:3},false)]));
    denied(await commit(u,[{update:{name:root+'/'+path,fields:{instructionReminderInterval:encode(3)}},updateMask:{fieldPaths:['instructionReminderInterval']}}]));
  }
});

// Use the same REST endpoints as the Unity Editor and WebGL client. No Admin SDK
// participates in database tests: every database request uses an end-user token.
const project = 'demo-comet-catcher';
const authHost = process.env.FIREBASE_AUTH_EMULATOR_HOST;
const dbHost = process.env.FIRESTORE_EMULATOR_HOST;
assert.ok(authHost?.startsWith('127.0.0.1:') && dbHost?.startsWith('127.0.0.1:'), 'Tests run only against local emulators');
const root = `projects/${project}/databases/(default)/documents`;
const db = `http://${dbHost}/v1/${root}`;
const auth = `http://${authHost}/identitytoolkit.googleapis.com/v1`;
const stamp = Symbol('server timestamp');
function encode(v) {
  if (v === null) return { nullValue: null };
  if (Array.isArray(v)) return {arrayValue:{values:v.map(encode)}};
  if (typeof v === 'boolean') return { booleanValue: v };
  if (typeof v === 'number') return Number.isInteger(v) ? { integerValue: String(v) } : { doubleValue: v };
  if (typeof v === 'string') return { stringValue: v };
  return { mapValue: { fields: Object.fromEntries(Object.entries(v).map(([k,x]) => [k,encode(x)])) } };
}
function decode(v) {
  if ('arrayValue' in v) return (v.arrayValue.values??[]).map(decode);
  if ('stringValue' in v) return v.stringValue;
  if ('integerValue' in v) return Number(v.integerValue);
  if ('doubleValue' in v) return v.doubleValue;
  if ('booleanValue' in v) return v.booleanValue;
  if ('timestampValue' in v) return v.timestampValue;
  if ('mapValue' in v) return Object.fromEntries(Object.entries(v.mapValue.fields ?? {}).map(([k,x]) => [k,decode(x)]));
  return null;
}
async function call(url, token, body, method = 'POST') {
  const response = await fetch(url, { method, headers: { 'Content-Type':'application/json', ...(token ? { Authorization:`Bearer ${token}` } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
  return { status:response.status, body:await response.json() };
}
function write(path, fields, exists) {
  const values = Object.fromEntries(Object.entries(fields).filter(([,v]) => v !== stamp).map(([k,v]) => [k,encode(v)]));
  const transforms = Object.entries(fields).filter(([,v]) => v === stamp).map(([fieldPath]) => ({ fieldPath, setToServerValue:'REQUEST_TIME' }));
  return { update:{ name:`${root}/${path}`, fields:values }, ...(transforms.length ? { updateTransforms:transforms } : {}), ...(exists === undefined ? {} : { currentDocument:{ exists } }) };
}
async function commit(user, writes) { return call(db + ':commit', user?.token, {writes}); }
async function read(user, path) { return call(`${db}/${path}`, user?.token, undefined, 'GET'); }
function document(result) { return Object.fromEntries(Object.entries(result.body.fields ?? {}).map(([k,v]) => [k,decode(v)])); }
function allowed(result) { assert.equal(result.status,200, JSON.stringify(result.body)); }
function denied(result) { assert.equal(result.status,403, JSON.stringify(result.body)); }
function freshProfile() { return { schemaVersion:2,nickname:'',usernameKey:'',consentReceiptId:'',tutorialVersion:0,tutorialCompletedAt:null,createdAt:stamp,updatedAt:stamp }; }
async function user(verified=true) {
  const email = `${randomUUID()}@example.test`, password = 'Test-password-123!';
  const created = await call(`${auth}/accounts:signUp?key=test-key`, null, { email,password,returnSecureToken:true });
  allowed(created);
  if (verified) allowed(await call(`${auth}/accounts:update?key=test-key`, 'owner', { localId:created.body.localId,emailVerified:true }));
  const signed = await call(`${auth}/accounts:signInWithPassword?key=test-key`, null, { email,password,returnSecureToken:true });
  allowed(signed);
  return { uid:signed.body.localId, token:signed.body.idToken, email,password, path:`players/${signed.body.localId}` };
}
function consent(decision='adultAgreed') {
  const adult=decision==='adultAgreed', parent=decision==='childAndParentAgreed';
  return {schemaVersion:2,requestId:randomUUID(),formVersion:'2026-11-13',decision,
    adultAgreement:adult,childAgreement:parent,parentAgreement:parent,futureStudies:false,
    participantName:adult?'Test participant':'',childName:parent?'Test child':'',
    guardianName:parent?'Test guardian':'',guardianAssentName:parent?'Test guardian':'',
    guardianSignature:parent?'Test guardian':'',guardianAssentSignature:parent?'Test guardian':'',
    consentDate:adult||parent?'2026-11-13':'',assentDate:parent?'2026-11-13':'',
    reminders:adult?'no':'notSpecified',reminderPhone:'',followUp:parent?'no':'notSpecified',followUpContact:'',savedAt:stamp};
}
async function usernameWrites(u, name) {
  const result=await read(u,u.path); allowed(result);
  return [write('usernames/'+name.toLowerCase(),{reserved:true},false),
    {update:{name:root+'/'+u.path,fields:{nickname:encode(name),usernameKey:encode(name.toLowerCase())}},
      updateMask:{fieldPaths:['nickname','usernameKey']},updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}],
      currentDocument:{updateTime:result.body.updateTime}}];
}
async function readyProfile(u) {
  allowed(await commit(u,[write(u.path,freshProfile(),false)]));
  allowed(await commit(u,await usernameWrites(u,'Pilot_'+randomUUID().replaceAll('-','').slice(0,12))));
}
async function saveConsent(u, c=consent()) {
  const result = await read(u,u.path); allowed(result);
  // Patch only the pointer; preserve typed timestamps on all other fields.
  const profileWrite = { update:{name:`${root}/${u.path}`,fields:{consentReceiptId:encode(c.requestId)}}, updateMask:{fieldPaths:['consentReceiptId']}, updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}], currentDocument:{updateTime:result.body.updateTime} };
  return commit(u,[write(`${u.path}/consents/${c.requestId}`,c,false),profileWrite]);
}
async function train(u) {
  return commit(u,[{ update:{name:`${root}/${u.path}`,fields:{tutorialVersion:encode(1)}}, updateMask:{fieldPaths:['tutorialVersion']}, updateTransforms:[{fieldPath:'tutorialCompletedAt',setToServerValue:'REQUEST_TIME'},{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}] }]);
}
async function prepared(decision='adultAgreed') {
  const u=await user(); await readyProfile(u);
  const c=consent(decision); allowed(await saveConsent(u,c)); allowed(await train(u));
  u.receipt=c; return u;
}
function session(c) { return {schemaVersion:1,gameVersion:'0.1.0',mode:'standard',consentReceiptId:c.requestId,revision:0,score:0,highestLevel:0,elapsedSeconds:0,completed:false,createdAt:stamp,updatedAt:stamp}; }
async function start(u) { const path=`${u.path}/sessions/${randomUUID()}`; allowed(await commit(u,[write(path,session(u.receipt),false)])); return path; }
function trial(count=1) { return {schemaVersion:1,roundIndex:0,correctQuadrant:1,predictedQuadrant:0,secondGuessQuadrant:1,level:0,predictionTime:0.3,resolvedTime:1,outcome:'Destroyed',noteCount:count,savedAt:stamp,audioLoudness:{profileId:'profile',model:'model',playbackCalibration:'relative',pressurePaPerDigitalUnit:0,noteDurationSeconds:0.4,fadeDurationSeconds:0.02,masterVolume:0.7,plannedTargetPeakSones:1}}; }
function note(index=0) { return {schemaVersion:1,index,clipName:'C4',requestedFrequencyHz:392.15,nominalPlaybackFrequencyHz:261.63,pitchRatio:1.499,playbackStartFrame:0,playbackSampleRate:44100,sourceVolume:0.3,plannedPeakSones:1,plannedDurationSeconds:0.4,elapsedSecondsAtResult:0.4,resultBeforePlannedEnd:false,requestedTimeInSequenceSeconds:0}; }
function trialWrites(s,count=1) { return [write(`${s}/trials/0`,trial(count),false), ...Array.from({length:count},(_,i)=>write(`${s}/trials/0/notes/${i}`,note(i),false))]; }

test('live and preview versions can save sessions; unknown versions are rejected',async()=>{
  const u=await prepared();
  for(const gameVersion of ['0.1.0','0.2.0']) {
    const path=`${u.path}/sessions/${randomUUID()}`;
    allowed(await commit(u,[write(path,{...session(u.receipt),gameVersion},false)]));
    assert.equal(document(await read(u,path)).gameVersion,gameVersion);
  }
  const path=`${u.path}/sessions/${randomUUID()}`;
  denied(await commit(u,[write(path,{...session(u.receipt),gameVersion:'9.9.9'},false)]));
});

test('unverified accounts and anonymous requests cannot read or create profiles',async()=>{
  const u=await user(false); denied(await commit(u,[write(u.path,freshProfile(),false)])); denied(await read(u,u.path)); denied(await read(null,u.path));
});
test('verified owner can create profile; another player cannot read or overwrite it',async()=>{
  const a=await user(), b=await user(); await readyProfile(a);
  allowed(await read(a,a.path)); denied(await read(b,a.path)); denied(await commit(b,[write(a.path,freshProfile())]));
  denied(await call(db+'/players',a.token,undefined,'GET'));
});
test('profile cannot forge consent, mark tutorial complete on creation, or add permission flags',async()=>{
  const u=await user();
  denied(await commit(u,[write(u.path,{...freshProfile(),tutorialVersion:1},false)]));
  denied(await commit(u,[write(u.path,{...freshProfile(),researchAllowed:true},false)]));
  await readyProfile(u);
  denied(await train(u));
  denied(await commit(u,[{update:{name:`${root}/${u.path}`,fields:{consentReceiptId:encode(randomUUID())}},updateMask:{fieldPaths:['consentReceiptId']},updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}]}]));
});
test('adult consent is atomic and immutable; retries find one confirmed receipt',async()=>{
  const u=await prepared(); const path=`${u.path}/consents/${u.receipt.requestId}`;
  const result=await read(u,path); allowed(result); assert.equal(document(result).decision,'adultAgreed');
  const duplicate=await saveConsent(u,u.receipt); assert.ok([403,409].includes(duplicate.status));
  allowed(await read(u,path)); const listing=await call(`${db}/${u.path}/consents`,u.token,undefined,'GET'); allowed(listing); assert.equal(listing.body.documents.length,1);
  denied(await commit(u,[write(path,{...u.receipt,participantName:'Changed'})]));
});
test('both parental signature blocks and child assent confirmation are required',async()=>{
  const u=await user(); await readyProfile(u);
  for(const field of ['parentAgreement','childAgreement'])
    denied(await saveConsent(u,{...consent('childAndParentAgreed'),[field]:false}));
  for(const field of ['childName','guardianName','guardianAssentName','guardianSignature','guardianAssentSignature','consentDate','assentDate'])
    for(const value of ['', '   ']) denied(await saveConsent(u,{...consent('childAndParentAgreed'),[field]:value}));
  denied(await saveConsent(u,{...consent('childAndParentAgreed'),guardianSignature:'Someone else'}));
  allowed(await saveConsent(u,consent('childAndParentAgreed')));
});
test('adult requires a name, valid date, reminder choice, and phone only for Yes',async()=>{
  const u=await user(); await readyProfile(u);
  for(const participantName of ['', '   ', '\t', 'x'.repeat(255)])
    denied(await saveConsent(u,{...consent(),participantName}));
  for(const consentDate of ['', '2026-02-29', '2026-04-31', '2026-13-01','2026-11-00','11/13/2026'])
    denied(await saveConsent(u,{...consent(),consentDate}));
  for(const reminders of ['', 'notSpecified']) denied(await saveConsent(u,{...consent(),reminders}));
  for(const reminderPhone of ['', '   ', 'invalid@', 'test@example.test', '123'])
    denied(await saveConsent(u,{...consent(),reminders:'yes',reminderPhone}));
  allowed(await saveConsent(u,{...consent(),reminders:'yes',reminderPhone:'+1 (312) 555-0123'}));
  allowed(await saveConsent(u,{...consent(),consentDate:'2028-02-29',futureStudies:true}));
  denied(await saveConsent(u,{...consent(),reminderPhone:'+13125550123'}));
});
test('parental follow-up permission is independent of future studies and requires contact only for Yes',async()=>{
  const u=await user(); await readyProfile(u);
  allowed(await saveConsent(u,{...consent('childAndParentAgreed'),followUp:'notSpecified'}));
  for(const followUpContact of ['', '   ', 'invalid contact', 'invalid@'])
    denied(await saveConsent(u,{...consent('childAndParentAgreed'),followUp:'yes',followUpContact}));
  for(const followUpContact of ['guardian@example.test','+1 (319) 555-0123'])
    allowed(await saveConsent(u,{...consent('childAndParentAgreed'),followUp:'yes',followUpContact}));
  allowed(await saveConsent(u,{...consent('childAndParentAgreed'),futureStudies:true}));
  denied(await saveConsent(u,{...consent('childAndParentAgreed'),followUpContact:'guardian@example.test'}));
});
test('decline cannot carry names, agreement flags, contacts, old form versions, or extra fields',async()=>{
  const u=await user(); await readyProfile(u);
  for(const fields of [{participantName:'Person'},{adultAgreement:true},{followUpContact:'mail@example.test'},{futureStudies:true},{guardianSignature:'Person'},{formVersion:'old'},{extra:'unexpected'}]) denied(await saveConsent(u,{...consent('declined'),...fields}));
  allowed(await saveConsent(u,consent('declined')));
});
test('saving a run requires consent and training; tutorial sessions are not accepted',async()=>{
  const u=await user(); await readyProfile(u); const c=consent();
  const path=`${u.path}/sessions/${randomUUID()}`;
  denied(await commit(u,[write(path,session(c),false)])); allowed(await saveConsent(u,c)); denied(await commit(u,[write(path,session(c),false)]));
  allowed(await train(u)); denied(await commit(u,[write(path,{...session(c),mode:'tutorial'},false)])); allowed(await commit(u,[write(path,session(c),false)]));
});
test('declining player can save scores but cannot upload research',async()=>{
  const u=await prepared('declined'),s=await start(u); denied(await commit(u,trialWrites(s)));
  allowed(await commit(u,[{update:{name:`${root}/${s}`,fields:{revision:encode(1),score:encode(140),highestLevel:encode(1),elapsedSeconds:encode(10),completed:encode(true)}},updateMask:{fieldPaths:['revision','score','highestLevel','elapsedSeconds','completed']},updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}]}]));
  assert.equal(document(await read(u,s)).score,140);
});
test('checkpoints reject stale revisions, extra data, and mutation after completion',async()=>{
  const u=await prepared(),s=await start(u);
  const patch=(fields)=>({update:{name:`${root}/${s}`,fields:Object.fromEntries(Object.entries(fields).map(([k,v])=>[k,encode(v)]))},updateMask:{fieldPaths:Object.keys(fields)},updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}]});
  denied(await commit(u,[patch({revision:2})])); denied(await commit(u,[patch({revision:1,email:'person@example.test'})]));
  allowed(await commit(u,[patch({revision:1,score:300,elapsedSeconds:2,completed:true})]));
  denied(await commit(u,[patch({revision:2,score:400})])); assert.equal(document(await read(u,s)).revision,1);
});
test('consenting player can atomically save a full 64-note trial with exact pitch details',async()=>{
  const u=await prepared(),s=await start(u); allowed(await commit(u,trialWrites(s,64)));
  const actual=document(await read(u,`${s}/trials/0/notes/0`)); assert.equal(actual.requestedFrequencyHz,392.15);
  denied(await commit(u,[write(`${s}/trials/0/notes/0`,note())]));
  const other=await user(); denied(await read(other,`${s}/trials/0`)); denied(await commit(other,trialWrites(s)));
});
test('invalid note prevents the entire trial from saving; nested identifying data is rejected',async()=>{
  const u=await prepared(),s=await start(u); const writes=trialWrites(s); writes[1]=write(`${s}/trials/0/notes/0`,{...note(),email:'person@example.test'},false);
  denied(await commit(u,writes)); assert.equal((await read(u,`${s}/trials/0`)).status,404);
  for(const invalid of [{pitchRatio:-1},{sourceVolume:2},{requestedFrequencyHz:'bad'},{index:64}]) denied(await commit(u,[write(`${s}/trials/0`,trial(),false),write(`${s}/trials/0/notes/0`,{...note(),...invalid},false)]));
});
test('changing consent immediately blocks queued research from an old session and cannot reactivate an old receipt',async()=>{
  const u=await prepared(),s=await start(u); const old=u.receipt;
  allowed(await saveConsent(u,consent('declined'))); denied(await commit(u,trialWrites(s)));
  allowed(await saveConsent(u,consent())); denied(await commit(u,trialWrites(s)));
  assert.ok([403,409].includes((await saveConsent(u,old)).status));
});
test('direct deletes of consent, profile, or sessions are denied',async()=>{
  const u=await prepared(),s=await start(u);
  for(const path of [u.path,`${u.path}/consents/${u.receipt.requestId}`,s]) denied(await call(`${db}/${path}`,u.token,undefined,'DELETE'));
});

function startedTrial() {
  return {schemaVersion:2,roundIndex:0,correctQuadrant:1,level:0,state:'started',startedAtUnixMs:Date.now(),octaveShift:null,
    settings:{mode:'standard',controlLayout:'right',notesPerSequence:2,consecutiveCorrectToAdvance:5,allowedOctaveShifts:[-1,0,1],
      noteDuration:0.4,pauseBetweenNotes:0.2,predictionWindow:1,cometSpawnDelay:0.5,pauseBetweenRounds:1,cometSpeed:3,shotInterval:0.2},
    firstDecision:null,secondDecision:null,cometSpawnedAtMs:null,resolvedAtMs:null,predictionStatus:'notAttempted',resolution:null,
    interruptionReason:null,wasPaused:false,lostFocus:false,settingsChanged:false,audioLoudness:null,noteCount:0,savedAt:stamp};
}
function resultTrial(t) {
  return {...t,state:'resolved',octaveShift:-1,firstDecision:{quadrant:0,atMs:200,mostRecentToneIndex:0,activeToneIndex:0},
    secondDecision:{quadrant:1,atMs:350,mostRecentToneIndex:0,activeToneIndex:0},cometSpawnedAtMs:700,resolvedAtMs:1000,
    predictionStatus:'wrong',resolution:'Destroyed',noteCount:2,audioLoudness:trial().audioLoudness};
}
function noteV2(i=0) { const n={...note(i),schemaVersion:2,startedAtMs:i*600};delete n.requestedTimeInSequenceSeconds;return n; }
async function startedV2(u,notesPerSequence=2,weaponSettings={}) {
  const s=`${u.path}/sessions/${randomUUID()}`;
  allowed(await commit(u,[write(s,{...session(u.receipt),schemaVersion:2,startedAtUnixMs:null,endedAtUnixMs:null,endReason:null},false)]));
  const t=startedTrial();t.settings={...t.settings,notesPerSequence,...weaponSettings};
  allowed(await commit(u,[write(`${s}/trials/0`,t,false)]));return {s,t};
}
function finalWrites(s,t) {return [write(`${s}/trials/0`,t),...Array.from({length:t.noteCount},(_,i)=>write(`${s}/trials/0/notes/${i}`,noteV2(i),false))];}

test('charging beam conditions and revised second guess save once without replacing the first choice',async()=>{
  const weapon={backupWeapon:'chargingBeam-v1',fullChargeSeconds:1,beamLength:10.5};
  const u=await prepared(),{s,t}=await startedV2(u,2,weapon);
  const final={...resultTrial(t),secondGuessRevised:true};
  allowed(await commit(u,finalWrites(s,final)));
  const actual=document(await read(u,`${s}/trials/0`));
  assert.equal(actual.settings.backupWeapon,'chargingBeam-v1');
  assert.equal(actual.settings.fullChargeSeconds,1);
  assert.equal(actual.secondDecision.quadrant,1);
  assert.equal(actual.secondDecision.atMs,350);
  assert.equal(actual.secondGuessRevised,true);
  denied(await commit(u,finalWrites(s,final)));
  assert.equal((await call(`${db}/${s}/trials`,u.token,undefined,'GET')).body.documents.length,1);
});

test('charging metadata is validated and never bypasses ownership or consent',async()=>{
  const weapon={backupWeapon:'chargingBeam-v1',fullChargeSeconds:1,beamLength:10.5};
  const u=await prepared(),s=await start(u);
  for(const invalid of [{backupWeapon:'chargingBeam-v1'}, {...weapon,fullChargeSeconds:0},
    {...weapon,beamLength:-1}, {...weapon,backupWeapon:'unknown'}]) {
    const t=startedTrial();t.settings={...t.settings,...invalid};
    denied(await commit(u,[write(`${s}/trials/0`,t,false)]));
  }
  const started=await startedV2(u,2,weapon),f=resultTrial(started.t);
  denied(await commit(u,finalWrites(started.s,{...f,secondGuessRevised:true,secondDecision:null})));
  denied(await commit(u,finalWrites(started.s,{...f,secondGuessRevised:'true'})));
  const other=await prepared();
  denied(await commit(other,finalWrites(started.s,{...f,secondGuessRevised:true})));
  allowed(await saveConsent(u,consent('declined')));
  denied(await commit(u,finalWrites(started.s,{...f,secondGuessRevised:true})));
  const declined=await prepared('declined'),ds=await start(declined),marker=startedTrial();
  marker.settings={...marker.settings,...weapon};
  denied(await commit(declined,[write(`${ds}/trials/0`,marker,false)]));
});

test('v2 start marker becomes one immutable result with notes, decision context and octave',async()=>{
  const u=await prepared(),{s,t}=await startedV2(u),final=resultTrial(t);
  allowed(await commit(u,finalWrites(s,final)));
  const actual=document(await read(u,`${s}/trials/0`));assert.equal(actual.secondDecision.atMs,350);assert.equal(actual.octaveShift,-1);
  assert.equal(document(await read(u,`${s}/trials/0/notes/1`)).startedAtMs,600);
  denied(await commit(u,[write(`${s}/trials/0`,final)]));
  denied(await commit(u,[write(`${s}/trials/0/notes/0`,noteV2())]));
  assert.equal((await call(`${db}/${s}/trials`,u.token,undefined,'GET')).body.documents.length,1);
  assert.equal((await call(`${db}/${s}/trials/0/notes`,u.token,undefined,'GET')).body.documents.length,2);
});
test('v2 rejects post-reveal second guesses, same-lane second guesses, invalid timing and extra identifying fields',async()=>{
  const u=await prepared(),{s,t}=await startedV2(u),f=resultTrial(t);
  for(const changes of [
    {secondDecision:{...f.secondDecision,atMs:701}}, {secondDecision:{...f.secondDecision,quadrant:0}},
    {firstDecision:{...f.firstDecision,mostRecentToneIndex:2}}, {cometSpawnedAtMs:1001},
    {settings:{...f.settings,email:'person@example.test'}}, {startedAtUnixMs:t.startedAtUnixMs+1},
    {octaveShift:5}, {predictionStatus:'correct'}, {participantName:'Person'}])
    denied(await commit(u,finalWrites(s,{...f,...changes})));
  const bad=finalWrites(s,f);bad[2]=write(`${s}/trials/0/notes/1`,{...noteV2(1),startedAtMs:1001},false);
  denied(await commit(u,bad));assert.equal(document(await read(u,`${s}/trials/0`)).state,'started');
});

test('Level 4 trials and negative timeout scores save; Level 5 and duplicate records remain rejected',async()=>{
  const u=await prepared(),s=`${u.path}/sessions/${randomUUID()}`;
  allowed(await commit(u,[write(s,{...session(u.receipt),schemaVersion:2,startedAtUnixMs:null,endedAtUnixMs:null,endReason:null},false)]));
  const t={...startedTrial(),level:3};
  allowed(await commit(u,[write(`${s}/trials/0`,t,false)]));
  const final=resultTrial(t);
  allowed(await commit(u,finalWrites(s,final)));
  denied(await commit(u,finalWrites(s,final)));
  assert.equal(document(await read(u,`${s}/trials/0`)).level,3);
  assert.equal((await call(`${db}/${s}/trials`,u.token,undefined,'GET')).body.documents.length,1);
  assert.equal((await call(`${db}/${s}/trials/0/notes`,u.token,undefined,'GET')).body.documents.length,2);
  denied(await commit(u,[write(`${s}/trials/1`,{...startedTrial(),roundIndex:1,level:4},false)]));

  const checkpoint=highestLevel=>({update:{name:`${root}/${s}`,fields:{revision:encode(1),highestLevel:encode(highestLevel),score:encode(-150)}},
    updateMask:{fieldPaths:['revision','highestLevel','score']},updateTransforms:[{fieldPath:'updatedAt',setToServerValue:'REQUEST_TIME'}]});
  denied(await commit(u,[checkpoint(4)]));
  allowed(await commit(u,[checkpoint(3)]));
  assert.equal(document(await read(u,s)).highestLevel,3);
  assert.equal(document(await read(u,s)).score,-150);
});
test('v2 captures no-response timeout, radiation death, and zero-tone interruption without fake decisions',async()=>{
  for(const resolution of ['Hit','RadiationDeath','Interrupted']) {
    const u=await prepared(),{s,t}=await startedV2(u);
    const f=resolution==='Interrupted'?{...t,state:'resolved',resolvedAtMs:10,resolution,interruptionReason:'logout'}:
      {...resultTrial(t),firstDecision:null,secondDecision:null,predictionStatus:'notAttempted',resolution};
    allowed(await commit(u,finalWrites(s,f)));assert.equal(document(await read(u,`${s}/trials/0`)).firstDecision,null);
  }
});
test('v2 declined players cannot save even start markers; consent revocation blocks final notes; foreign players denied',async()=>{
  const d=await prepared('declined'),ds=await start(d);
  denied(await commit(d,[write(`${ds}/trials/0`,startedTrial(),false)]));
  const u=await prepared(),{s,t}=await startedV2(u),other=await prepared();
  denied(await read(other,`${s}/trials/0`));denied(await commit(other,finalWrites(s,resultTrial(t))));
  allowed(await saveConsent(u,consent('declined')));denied(await commit(u,finalWrites(s,resultTrial(t))));
  assert.equal(document(await read(u,`${s}/trials/0`)).state,'started');
});
test('v2 supports maximum-size atomic note sequence and rejects late note append',async()=>{
  const u=await prepared(),{s,t}=await startedV2(u,100);
  const f={...resultTrial(t),noteCount:100,resolvedAtMs:60000};allowed(await commit(u,finalWrites(s,f)));
  assert.equal((await call(`${db}/${s}/trials/0/notes?pageSize=100`,u.token,undefined,'GET')).body.documents.length,100);
  denied(await commit(u,[write(`${s}/trials/0/notes/100`,noteV2(100),false)]));
});

test('v2 rejects more than 100 planned notes and more notes than the saved trial planned',async()=>{
  const u=await prepared(),s=await start(u),oversize=startedTrial();oversize.settings.notesPerSequence=101;
  denied(await commit(u,[write(`${s}/trials/0`,oversize,false)]));
  const started=await startedV2(u),f={...resultTrial(started.t),noteCount:3,resolvedAtMs:1800};
  denied(await commit(u,finalWrites(started.s,f)));
});

test('username reservation and profile must be atomic, owned, and immutable',async()=>{
  const u=await user(), other=await user();
  allowed(await commit(u,[write(u.path,freshProfile(),false)]));
  denied(await saveConsent(u,consent()));
  const name='Pilot_'+randomUUID().slice(0,8), writes=await usernameWrites(u,name);
  denied(await commit(u,[writes[0]])); denied(await commit(u,[writes[1]]));
  denied(await commit(other,writes));
  allowed(await commit(u,writes));
  const reservation=await read(u,'usernames/'+name.toLowerCase()); allowed(reservation);
  assert.deepEqual(document(reservation),{reserved:true});
  denied(await read(null,'usernames/'+name.toLowerCase()));
  const unverified=await user(false);denied(await read(unverified,'usernames/'+name.toLowerCase()));
  denied(await call(db+'/usernames',u.token,undefined,'GET'));
  denied(await commit(u,await usernameWrites(u,'New_'+randomUUID().slice(0,8))));
  denied(await commit(u,[{delete:root+'/usernames/'+name.toLowerCase()}]));
});
test('case-insensitive simultaneous claims produce exactly one winner',async()=>{
  const a=await user(), b=await user(), name='Race_'+randomUUID().slice(0,8);
  for(const u of [a,b]) allowed(await commit(u,[write(u.path,freshProfile(),false)]));
  const writes=await Promise.all([usernameWrites(a,name),usernameWrites(b,name.toUpperCase())]);
  const results=await Promise.all([commit(a,writes[0]),commit(b,writes[1])]);
  assert.equal(results.filter(r=>r.status===200).length,1);
  assert.ok(results.every(r=>[200,403,409].includes(r.status)));
  const profiles=await Promise.all([read(a,a.path),read(b,b.path)]);
  assert.equal(profiles.map(document).filter(p=>p.usernameKey===name.toLowerCase()).length,1);
});
test('username syntax and creation bypasses are rejected',async()=>{
  const u=await user();
  denied(await commit(u,[write(u.path,{...freshProfile(),nickname:'Claimed',usernameKey:'claimed'},false)]));
  allowed(await commit(u,[write(u.path,freshProfile(),false)]));
  for(const name of ['ab','_pilot','1pilot','two words','a'.repeat(21)])
    denied(await commit(u,await usernameWrites(u,name)));
  const mismatched=await usernameWrites(u,'Pilot_'+randomUUID().slice(0,8));
  mismatched[1].update.fields.usernameKey=encode('wrong_name');
  denied(await commit(u,mismatched));
});
