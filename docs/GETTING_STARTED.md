# Run and test Comet Catcher

## Requirements

- Unity **6000.0.59f2**, with WebGL Build Support for browser builds.
- Node.js **24** and Java **21** for the Firebase emulator tests.
- Git. Unity packages and Firebase development dependencies are pinned in their lockfiles.

The committed loudness profiles are sufficient to play; Python is needed only to regenerate or independently analyze calibration data.

## Inspect without using the production backend

```sh
git clone https://github.com/YichenXiaX/PerfectPitchGit.git
cd PerfectPitchGit/Backend/firebase
npm ci
npm test
```

The rules suite starts and stops local Auth and Firestore emulators using `demo-comet-catcher`. Tests refuse non-loopback endpoints. It needs no Firebase login, private key, production account, or billing setup. The first run downloads the emulator. Ports 8080 and 9099 must be available. Java 21 must be the version selected by `JAVA_HOME`/`PATH`.

To inspect the synthetic research example without Firebase:

```sh
node docs/examples/summarize.mjs
```

Run that command from the repository root. It summarizes invented records only; it does not access the live database.

## Open the Unity project

Add the repository root to Unity Hub and open it with the pinned Editor version. Let package import and compilation finish. The enabled build scenes are, in order: `account`, `researchConsent`, `SampleScene`, and `flightTraining`.

Open `Assets/Scenes/account.unity` to inspect the entry flow. **By default, Play mode uses the public configuration in `Assets/Resources/firebaseConfig.json` and contacts the live project.** Use a test account, or use the emulator checks below. That file contains client configuration, not an administrator credential; database access is enforced by Auth and Firestore rules.

## Existing Editor integration checks

In one terminal, keep the local emulators running:

```sh
cd Backend/firebase
npx firebase emulators:start --project demo-comet-catcher --only auth,firestore
```

Open the account scene, enter Play mode, and stay signed out. With Unity CLI connected to this checkout, run:

```powershell
unity command script eval --project-path . --caller plugin --skill unity-cli --code 'firebaseIntegrationChecks.run(); return firebaseIntegrationChecks.result;'
```

The check starts an asynchronous coroutine. Its initial response is not a pass; query `firebaseIntegrationChecks.result` afterward and read the Unity Console for errors. It sets the Editor's emulator flag itself, uses temporary local accounts, exercises real UI/REST requests, and injects connection failure or lost acknowledgements only where required by a test. `researchIntegrationChecks.run()` supplies the corresponding research checks. Read their source requirements before invoking them; do not run multiple suites simultaneously.

For manual emulator play, after starting a signed-out Play session, evaluate `cloudAccount.firebaseEmulator = true;` before any login/signup request. Static state resets at the next Play session, so this must be repeated. A successful emulator verification uses its local mailbox, not real email delivery. No live account needs to be altered.

## Browser builds

Use the existing [release build script](../Backend/firebase/buildWebRelease.csx) and [Hosting instructions](../Backend/firebase/README.md#hosting). It builds the four scenes, checks for a clean Editor state, and writes a result report. Wait for `Succeeded` with zero errors; a queued build is not a completed build.

The release output is `Backend/firebase/public/` and is ignored by Git. The custom template is `Assets/WebGLTemplates/signalTerminal/`. Firebase serves uncompressed build files with negotiated transport compression; hashed build assets are immutable-cacheable while HTML is revalidated.

`COMET_FIREBASE_TEST` is reserved for deliberately built local emulator players. Do not put it in a deployed build. Public client configuration must point at the intended project, and the corresponding rules must be compatible with its record versions.

## Deploying your own copy

Use a Firebase project you control, enable email/password Authentication and Firestore, replace the public client configuration, and deploy the reviewed rules before using real accounts. Review the consent wording with the responsible research team; the included forms are project-specific. Do not reuse the production project for automated experiments.

The GitHub test workflow performs no deployment and receives no Firebase administrator secrets. Hosted previews and the permanent game are deployed deliberately after their browser and save checks.
