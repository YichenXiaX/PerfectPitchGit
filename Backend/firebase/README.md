# Firebase backend

Authentication, Cloud Firestore, and static Hosting support the Unity client. There are no Cloud Functions or separate server processes in this design. The game uses REST APIs in both Editor and WebGL. Tokens remain in memory; reopening the game requires login. Saved onboarding and progress are restored, but an interrupted run is not resumed.

## Current status

The configured project is `comet-catcher`; Firestore uses its default Native database in Iowa (`us-central1`). Email/password sign-in is enabled. The repository's client configuration contains only public connection values.

The permanent site serves version 0.2.0 as of November 30, 2026. The exact tested preview was promoted without rebuilding or changing Firebase rules or player data. See [release history](../../CHANGELOG.md) and [verification scope](../../docs/TESTING.md). Historical migration and deployment notes are [archived](../../docs/history/backend-notes-through-nov24.md).

## Records and access

- `players/{uid}`: username, current consent pointer, and tutorial completion.
- `usernames/{lowercaseName}`: immutable availability reservation with no account identifier.
- `players/{uid}/consents/{requestId}`: immutable form decision/details and server timestamp.
- `players/{uid}/study/instructions`: immutable randomized condition, assignment time, and introduction acknowledgement.
- `players/{uid}/sessions/{sessionId}`: ordered progress checkpoints, run version, condition, and completion.
- `.../sessions/{sessionId}/trials/{roundIndex}`: consent-gated sequence result and settings.
- `.../trials/{roundIndex}/notes/{index}`: initiated note's pitch, timing, and playback metadata.

Verified players may access their own records and check a single username reservation. Names cannot be listed by clients. Usernames are 3–20 ASCII letters/digits/underscores, beginning with a letter, and unique without regard to capitalization. Reservation and profile assignment commit together.

Consent receipts and the current profile choice commit atomically. Adult and parental forms enforce required names, agreements, signatures/dates, and conditional contact fields. Declining stores no partially entered identifying form details. The form's daily schedule remains text only. The game stores data in Firebase; any later researcher transfer to lab storage is a separate process.

Only sessions authorized by the currently accepted receipt can upload detailed research. Revocation blocks pending old-receipt uploads; it does not silently erase prior records. Tutorial practice cannot create normal sessions. Rules validate structure and transitions, not the truth of client-reported gameplay. See [architecture](../../docs/ARCHITECTURE.md) and [the data dictionary](RESEARCH-DATA.md).

## Tests

Install Node.js 24 and Java 21, then run from this folder:

```sh
npm ci
npm test
```

The suite runs 31 tests with end-user tokens against loopback Auth/Firestore emulators in `demo-comet-catcher`. No production credentials are required. [The setup guide](../../docs/GETTING_STARTED.md) also explains the existing Unity integration checks.

## Rules deployment

After reviewing changes and authenticating the Firebase CLI to the intended project:

```sh
npx firebase deploy --only firestore:rules,firestore:indexes --project comet-catcher
```

This changes the live backend independently of Hosting. Test compatible old and new client formats before rollout. Never deploy permissive test rules or place administrator keys in a Unity build.

## Hosting

`buildWebRelease.csx` builds the four enabled scenes into ignored `public/`. It refuses Play mode, unsaved scenes, and custom release scripting defines. It uses hashed asset names, Runtime Speed WebAssembly optimization, and no development/debug options.

From the repository root, with the project idle in Unity and Unity CLI connected:

```powershell
$code = Get-Content -LiteralPath 'Backend/firebase/buildWebRelease.csx' -Raw
unity command script eval --project-path . --caller plugin --skill unity-cli --code $code --timeout 60 --format json
```

Wait for `.build-report.json` to say `Succeeded` with zero errors. `Queued` is only an acknowledgement. Build outputs and reports are not source files.

`firebase.json` provides WebAssembly/JavaScript MIME types and cache headers: hashed `Build/` files are immutable, while HTML and other files revalidate. Firebase negotiates compression; upload normal `.wasm`, `.js`, and `.data` files. Do not precompress them without a separately verified Hosting configuration. The reserved `/__/auth/action` route handles verification links.

After Firebase CLI sign-in, deploy a preview from this directory:

```sh
npx firebase hosting:channel:deploy release-candidate --expires 7d --project comet-catcher
```

Preview URLs are public to anyone with the link and use the real Firebase backend. Use designated test accounts. After preview approval, promote the exact tested version:

```sh
npx firebase hosting:clone comet-catcher:release-candidate comet-catcher:live --project comet-catcher
```

The repository's CI does not deploy. Never deploy a player compiled with `COMET_FIREBASE_TEST`, which is reserved for local emulator builds.

## Operational limits

Per-note documents consume writes and storage, including indexes. Monitor actual usage rather than treating a free plan as unlimited. Account deletion/data cleanup and administrator exports are not automated yet. Research records are UID-coded and linkable by authorized administrators; they are not anonymous.

The account-scoped PlayerPrefs outbox preserves unconfirmed payloads without passwords/contact details, but it is not encrypted and WebGL storage is limited. Closing early or clearing storage can lose unsent data. Consent and the 24-hour research acceptance window are rechecked on retry.

Official references: [Auth REST](https://firebase.google.com/docs/reference/rest/auth), [Firestore rules](https://firebase.google.com/docs/firestore/security/get-started), [local emulators](https://firebase.google.com/docs/emulator-suite/install_and_configure), [Hosting configuration](https://firebase.google.com/docs/hosting/full-config).
