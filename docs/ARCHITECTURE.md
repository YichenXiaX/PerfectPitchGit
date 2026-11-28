# Architecture

Comet Catcher is a Unity client backed by Firebase Authentication, Firestore, and static Hosting. It uses REST APIs from both the Editor and WebGL rather than a second browser-specific account implementation. No Cloud Functions or custom application server are required by the current flow.

```mermaid
flowchart LR
    Hosting[Firebase Hosting] --> Client[Unity WebGL client]
    Client --> Auth[Firebase Authentication]
    Auth --> Identity[Verified account identity]
    Identity --> Rules[Firestore security rules]
    Client --> Queue[Account-scoped save queue]
    Queue --> Rules
    Rules --> Progress[Profile, consent receipts, progress]
    Rules --> Research[Consenting runs: trials and notes]
    PCM[Recorded piano audio] --> Analysis[Offline loudness analysis]
    Analysis --> Profiles[Editor and browser profiles]
    Profiles --> Client
```

## Player flow

The build starts at `Assets/Scenes/account.unity`. A verified login loads the player's profile and resumes the required setup: unique username, current consent decision, instruction-group introduction, and tutorial completion. `researchConsent.unity`, `flightTraining.unity`, and `SampleScene.unity` supply the remaining screens. Returning players with completed setup enter the launch screen.

The two instruction conditions share controls and presentation. A client-side 50:50 draw is saved once per account; a create precondition resolves concurrent first logins. Rules prevent later reassignment. This is not a balanced-allocation or server-randomization service. A run records its group and reminder interval; reminder reading time falls outside the next trial clock.

## Source map

- `Assets/Scripts/gameManager.cs`: round progression, predictions, scoring, level cap, and reminder interval.
- `Assets/Scripts/playerController.cs` and `chargingBeam.cs`: input and lane-dependent charge/recovery behavior.
- `Assets/Scripts/Tutorial/`: training, shared terminal components, and instruction presentation.
- `Assets/Scripts/Accounts/cloudAccount.cs`: account state and progress queue; companion partial-class files implement Auth, Firestore, consent, research, and instruction requests.
- `Assets/Scripts/researchRecorder.cs` and `researchTrialRecord.cs`: observations and trial timing, separate from gameplay decisions.
- `Assets/Scripts/frequencyManager.cs`: note preparation and playback; loudness support selects and interpolates precomputed profiles.
- `Assets/Scripts/Launch/`: camera transition, starfield, engine glow, and typed briefing.
- `Assets/WebGLTemplates/signalTerminal/`: the 16:9 browser frame, footer, and fullscreen handling.
- `Backend/firebase/firestore.rules`: authoritative client-access and document-shape checks.
- `Backend/firebase/tests/rules.test.mjs`: requests made with end-user tokens against local emulators.

## Identity, consent, and storage

Verified accounts access only their own `players/{uid}` tree. Username reservations use a separate immutable `usernames/{lowercaseName}` document with no UID; a reservation and profile claim are atomic. Availability supports a single-name check, not a directory of players.

Consent receipts are immutable and contain the form decision, required signatures/names, and permitted contact information. The profile points at the current receipt. Research uploads require the same currently accepted receipt that authorized the run. Changing consent blocks pending research from an older receipt even if the player later agrees again. Historical data is not automatically erased.

Declining players can still save normal session summaries and scores. Tutorial practice creates no normal sessions or research trials. Identity/contact fields are not copied into trial/note records. Firebase administrators can still link UID-coded research to Auth and consent, so the data is pseudonymous, not anonymous.

## Retry behavior

Each run has a stable UUID. Checkpoints use increasing revisions and update-time preconditions. A trial-start marker becomes a finished immutable result in an atomic commit with its notes. After a lost acknowledgement, readback compares the stored result before accepting a retry. Stable IDs prevent duplicate observations; conflicting content is not silently overwritten.

Unconfirmed payloads use an account-scoped local outbox. It contains no passwords or contact fields, but is not encrypted. Clearing browser storage or closing before it is flushed can lose unsent observations. Research writes also have a 24-hour acceptance window and must still satisfy current consent.

## What the backend does not prove

Rules validate ownership, consent, structure, and allowed transitions. The client reports scores, gameplay events, and instruction assignment; this is not authoritative anti-cheat or proof that someone heard a note, read a form, or followed an instruction. These limits matter when interpreting research records and designing a future leaderboard.

See [research timing and schema details](../Backend/firebase/RESEARCH-DATA.md), [audio measurements](../Assets/Editor/loudnessCalibration/README.md), and [verification scope](TESTING.md).
