# Research data, schema 2

The game still uses Firebase Auth and Firestore rules, without custom server
functions. Research recording observes gameplay without driving it.
Schema 1 records stay readable and are not rewritten. New sessions, trials and
notes use schema 2; consent receipts and profiles keep their existing schema.

## Identity and sessions

Document paths supply participant, session, trial and tone IDs:
`players/{firebaseUid}/sessions/{sessionUuid}/trials/{zeroBasedRound}/notes/{zeroBasedIndex}`.
Do not join by names or email. When exporting documents, retain these path IDs.
Consent names/contact information remains exclusively in consent receipts.

Session summaries retain game version, mode, score, highest level, checkpoint
revision, completion flag, and the consent receipt ID. That immutable receipt
supplies the decision and form version. New `startedAtUnixMs`, `endedAtUnixMs`
and `endReason` describe actual gameplay, using client UTC milliseconds. Server
`createdAt`, `updatedAt` and `savedAt` remain separate receipt timestamps.
An abrupt closure can leave the end time/reason null; never infer them from
`updatedAt`. Deliberately abandoned runs are ended but not counted as completed.

## Instruction conditions

`players/{firebaseUid}/study/instructions` stores one randomly assigned condition
(`intuitive` or `deliberate`), `schemaVersion: 1`, server `assignedAt`, and
`introSeenAt` (null until Continue is confirmed). Assignment is a 50:50 draw on
the client, independent of Unity's gameplay random stream. A create precondition
and Firestore rules lock the first saved choice; concurrent logins read the
winning document. This is random assignment, not guaranteed equal group sizes
or a server-controlled randomization service.

New sessions include immutable `instructionGroup` and
`instructionReminderInterval`. The latter is the effective number of completed
normal-game trials between reminders, sampled when the run is created. Trial
indexes start at zero: with interval N, a reminder follows trials N-1, 2N-1, etc.,
provided the run continues. It follows the tone cloud and precedes the next
trial's sound and reaction clock. Continue is required; reading time is not a
trial response time. No reminder is shown after a lethal final trial.

Older sessions omit these fields; do not infer instruction exposure for them
from an account assignment created later. The study document is account setup
data for both consenting and declining players. Detailed trial/note uploads
remain consent-gated, and tutorial actions still do not upload research data.

The matching backward-compatible Firestore rules were deployed on November 24,
2026. The updated Unity client is included in 0.2.0, promoted unchanged from the
tested preview to the permanent hosted game on November 30. Older session formats
remain accepted; existing records are not rewritten.

## Trials and conditions

Each consenting normal-game trial writes a `state: started` marker, then one
`state: resolved` result. A marker without a result is an incomplete observation,
not a timeout, incorrect answer, zero reaction time or successful completion.

The trial stores its level, correct quadrant, UTC start, chosen octave shift,
and effective settings: control layout, mode, note count/duration/gap, permitted
octaves, prediction window, comet delay/speed, round gap, advancement threshold
and weapon activation interval. Charging-beam builds also store
`backupWeapon: chargingBeam-v1`, `fullChargeSeconds` and `beamLength`. Earlier
schema-2 records omit those fields and retain the old projectile behavior;
do not pool the two weapon conditions without distinguishing them.
Octave shift is constant across this game's sequence, so
it is stored once per trial. `wasPaused` and `lostFocus` identify affected trials;
`settingsChanged` reports settings differing at resolution from the start snapshot.
These observations do not alter the game state or scoring.

`firstDecision` and `secondDecision` contain the accepted weapon action's quadrant,
`atMs`, `mostRecentToneIndex` and `activeToneIndex`. An absent decision or active
tone is **null**, not -1 or zero. Quadrants and tone indexes are zero-based.
For `chargingBeam-v1`, the second decision is the first actual charge start
following an explicit switch away from the initial wrong lane, during the
existing pre-spawn window. It measures the start of a choice, not full charge
or contact with the comet. Charging in the initial lane and visually guided
post-spawn recovery do not become second guesses. Later charge starts cannot
replace the original choice or its time. `secondGuessRevised` becomes true if
another eligible charge starts in a different lane before spawn, including a
return to the original wrong lane. It does not count revisions or measure hold
duration. An absent flag in older data means unmeasured, not false. Older
projectile records used the first eligible backup shot as their second decision.

`predictionStatus` is `correct`, `wrong`, or `notAttempted`. `resolution` is
`Predicted`, `Destroyed`, `Hit`, `RadiationDeath`, or `Interrupted`. Spawn and
resolution have `cometSpawnedAtMs` and `resolvedAtMs`. Deliberate interruptions
identify logout, consent review, tutorial exit, application exit, or unavailable
audio. Browser shutdown callbacks are not guaranteed, hence the start marker.

## Timing and sound

Tone `startedAtMs`, both decision times, spawn and resolution share one research
clock: monotonic real elapsed milliseconds since trial start, excluding observed
`timeScale == 0` pauses. Pause changes are observed on frames; timing is not
sample accurate. The clock only records events and never drives the game.

These are **software playback-request and accepted weapon-action times**, not measured
acoustic onset, raw key-down times, or EEG synchronization markers. An active
tone means Unity's source reported playing, not proof the listener heard it.
An unfocused/stalled frame and audio-device latency can affect measurements.

Only initiated tones are saved. Each note retains requested frequency, effective
playback frequency/pitch ratio, clip/start frame/sample rate, gain, modeled peak
loudness, planned duration and whether resolution interrupted that duration.
The trial audio metadata retains calibration profile/model, master volume,
fade duration and modeled target. These describe digital settings; public
headphones are not calibrated SPL devices. Schema 2 replaces the old tone-relative
`requestedTimeInSequenceSeconds` with the common-clock `startedAtMs`.

From a decision's most-recent index you can derive the count of preceding tones;
subtract that note's onset from `atMs` for time since the latest tone. Keeping
those derived values out of the upload prevents contradictory duplicate fields.

## Saving and consent

The client and Firestore both require accepted current consent. Declining saves
only account/consent, tutorial completion, scores and session summaries. No
research recorder is started. Tutorial practice never creates a normal session
or trial. A consent change blocks pending research from the old receipt, even
if participation is later accepted again. Prior records are not silently deleted.

Stable session UUIDs, round indexes and note indexes provide retry-safe identity.
Finishing a trial uses a conditional atomic commit with all its notes. On a lost
response the client reads and compares the existing records before confirming
success. Conflicting content fails instead of overwriting a result.

Schema 2 accepts up to 100 planned/played notes, matching the saved level presets
and the existing Settings limit. Played note count cannot exceed the trial's
saved planned count. Schema 1 keeps its original 64-note limit.

Unacknowledged payloads are frozen in an account-scoped PlayerPrefs outbox, with
no credentials or contact details. Logging back into that account restores and
flushes them; another account cannot adopt the queue. Scores remain pending even
when research must be dropped because consent changed. Requests are removed
only after confirmation. Research uploads retain the existing 24-hour window.

PlayerPrefs is not encrypted and WebGL has a 1 MB PlayerPrefs limit. Backup
failure leaves requests in memory and shows an existing account-status message.
Do not clear browser data while saves are pending. Abrupt closure can lose the
current unfinished trial's tones: they are bundled at resolution, rather than
making a request for every tone. The start marker makes this missingness visible.

## Verification

`tests/rules.test.mjs` exercises the rules with verified end-user tokens against
local Auth and Firestore emulators, including null responses, malformed notes,
ownership, consent revocation, immutable results and 64-note atomic commits.
In signed-out Editor Play mode, `researchIntegrationChecks.run()` exercises
real SampleScene controls, calibrated playback, correct/wrong predictions,
recovery, pause timing, timeout/collision, deliberate exit and tutorial exclusion.
Only network failures and lost commit acknowledgements are injected; the
database commits are real emulator commits. Its reload test clears volatile
client state and reloads the scene, retaining the actual local outbox.

The existing `firebaseIntegrationChecks.run()` covers account/consent regressions.
No participant data or production consent decision is changed by these tests.

Verified on 2026-11-07: 18 emulator rule tests, 35 research checks in running
Unity Play mode, and the existing 31 account/consent regression checks passed.
The schema-2 rules were deployed to `comet-catcher`. Separate temporary live
accounts confirmed successful schema-2 trial/note writes and readback, one copy
after duplicate attempts, HTTP 403 for declined research/foreign/anonymous reads,
and successful declined-player progress saves. Those temporary live accounts and
their test documents were removed. Existing player data was untouched.
No new WebGL build was produced or browser persistence test performed for this
change; the earlier browser release checks remain necessary.

Charging-beam verification (2026-11-09): all 21 rules tests and 38 in-game
research checks passed using the local Auth/Firestore emulators. The in-game
test confirmed stored charge settings, the unchanged first second-decision
time, the later-revision flag, one result after a lost acknowledgement and
retry, declined-player exclusion, and tutorial exclusion. The compatible
rules update was deployed to `comet-catcher`; old weapon records and existing
accounts were not migrated or rewritten. The hosted game was not updated.

Browser follow-up (2026-11-10): the emulator-only WebGL build saved a real
normal-game trial with `chargingBeam-v1`, a 1-second full charge and 10.5-unit
reach. Reading the database again after a complete tutorial replay still
returned exactly one normal session and one trial; practice created no
research records or extra game sessions. The fixture account was local only.

## Readiness audit, November 24, 2026

Fresh local verification passed 41 running-game research checks and all 29
database-rule tests. These included consent exclusion, actual calibrated
playback, charge-start second decisions, lost acknowledgements, durable retries,
account switching and tutorial exclusion. The deployed rules matched the local
rules during the read-only cloud inspection. No hosted build or rules were
deployed in this audit.

**Level-boundary fix:** gameplay now stops advancing at displayed Level 4
(stored index 3), while correct predictions continue earning Aura. A shared
client limit matches the existing database range of indexes 0–3. Stale starting
settings are capped before any trial or checkpoint is created. Existing research
records are not relabeled, and database validation is unchanged.

Unanswered prediction windows now deduct 50 Aura once, just like a wrong first
prediction. Recovery still awards 25–50 Aura and impact still deducts 100 Aura.
A timeout remains `predictionStatus: notAttempted` with null decision fields;
the penalty does not fabricate a wrong answer or a second guess. Paused game
time does not advance the prediction deadline.

Verification of this fix: 60 running-game checks passed against local Firebase
emulators, including all four levels, play after the final streak, Level 4
checkpoint/trial readback, stale starting settings, timeout pause/recovery,
lost acknowledgements, duplicate protection, consent exclusion and tutorial
exclusion. All 30 database-rule tests passed. No WebGL build, hosted release,
database migration or rules deployment was made for this fix.

The hierarchy supports a straightforward administrator-only JSON export plus
flat sessions/trials/tones CSV files, but that exporter is not implemented.
Retain path IDs, null decisions, schema and audio-profile identifiers, and keep
identifying consent fields separate. That audit identified the old constant gameVersion as a limitation. The 0.2.0
preview now records `Application.version`; older 0.1.0 records still require
release/date context before pooling study data. Browser/device labels are not explicitly recorded.

The live project still has billing disabled and default automatic indexes.
Capacity estimates must include index storage, not only JSON payload size, and
count each note as a document write. Daily operation limits reset; accumulated
storage does not. Review unnecessary indexes before scaling collection. No
index configuration or research fields were changed in this audit.

## Public example

[The synthetic example](../../docs/examples/README.md) demonstrates path-based joins,
null decisions, and incomplete markers without exposing participant data. It is not
an implemented administrator export or evidence of a study result. See also the
[current verification record](../../docs/TESTING.md).
