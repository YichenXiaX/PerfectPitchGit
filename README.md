# Comet Catcher

**A browser-playable space game and research platform for auditory learning.**

Players listen to piano sequences, predict which sector a comet will appear in, and protect the HELIOS carrier. The project combines a Unity game, interactive training, account-based progress, and consent-controlled experimental data collection.

[Play the hosted game](https://comet-catcher.web.app/) · [Run locally](docs/GETTING_STARTED.md) · [Architecture](docs/ARCHITECTURE.md) · [Research data](Backend/firebase/RESEARCH-DATA.md) · [Test evidence](docs/TESTING.md)

**0.2.0 is live as of November 30, 2026.** The tested preview was promoted unchanged to Firebase Hosting. See the [release notes](CHANGELOG.md).

![Comet Catcher's account entry screen with the HELIOS carrier](docs/media/account-entry.png)

## Project at a glance

- **Game:** four sectors, pitch-based predictions, a charging beam for recovery, Aura scoring, and four progression levels.
- **Onboarding:** verified email accounts, unique usernames, adult or parental consent, and an interactive tutorial with higher/lower octave examples.
- **Backend:** Firebase Authentication, Cloud Firestore, and Firebase Hosting. Database rules enforce account ownership, valid record shapes, and research consent.
- **Research:** persistent randomized instruction groups; session, trial, decision, and tone records; immutable results and retry-safe saves.
- **Audio:** offline recording-based loudness analysis, separate Editor/browser profiles, and a shared runtime gain solver.

**Stack:** Unity 6 / C# · WebGL / Web Audio · Firebase REST APIs / Firestore Rules · Node.js tests · Python offline audio analysis.

## Contribution and outcomes

**Ethan Xia — game development and research software.** Develops and maintains the Unity/C# game, browser audio integration, Firebase accounts and saves, and session/trial/tone instrumentation. Research requirements are developed with PI Shannon Heald and the study team. See [credits and asset attribution](CREDITS.md).

- **Playable software:** version 0.2.0 is live, with verified accounts, interactive training, saved progress, and a fixed 16:9 browser layout.
- **Tested data boundaries:** 31 local Auth/Firestore emulator tests passed on November 28, covering ownership, consent, validation, and retry behavior. See [test scope and browser evidence](docs/TESTING.md).
- **Research tooling:** persistent instruction assignment and documented trial/tone records, with a [synthetic example and runnable analysis](docs/examples/README.md). Participant outcomes have not been established; an administrator exporter remains planned.

## See the game

[Watch the 20-second launch and gameplay demo](docs/media/gameplay-demo.webm) (silent browser capture, local test account).

<details>
<summary>View tutorial and gameplay screenshots</summary>

![Interactive tutorial connecting piano pitches, sectors, and octaves](docs/media/tutorial-octaves.png)

![Browser gameplay with the player ship, carrier, and visible hull bar](docs/media/gameplay.png)

</details>

These are actual browser captures from the 0.2.0 preview, using test accounts. They contain no participant records.

Use a desktop keyboard and headphones. Right-hand sector keys are `P`, `[`, `]`, and `\`; the left-hand layout uses `1`, `2`, `3`, `4`. Hold the sector key and **F** to act. Training explains prediction and charging-beam recovery. Account creation and email verification are required; declining research participation still permits play and progress saves.

## Engineering highlights

**A complete account-to-game journey.** Login routes each account through its saved username, consent, instruction, and training state. The game does not assume that a successful login means onboarding is complete.

**Reliable saves with explicit consent boundaries.** Stable session IDs, conditional writes, immutable trial results, and an account-scoped retry queue prevent normal retries from creating duplicate research records. Declining players retain progress without detailed trial or tone uploads.

**Research records that preserve context.** Trials retain the effective settings, instruction condition, first/second decisions, interruption flags, and the sounds preceding a decision. Missing observations remain null or incomplete rather than being converted into incorrect answers.

**Cross-browser audio debugging.** An isolated Firefox test separated successful decoding from a failing duration check. The fix accepted sample-frame rounding without changing the loudness model or calibration. Read the [audio case study](docs/BROWSER_AUDIO.md).

## Explore the implementation

- [Architecture and source map](docs/ARCHITECTURE.md)
- [Local setup, emulator tests, and browser builds](docs/GETTING_STARTED.md)
- [Research schema, timing limits, and export guidance](Backend/firebase/RESEARCH-DATA.md)
- [Synthetic research example and analysis](docs/examples/README.md)
- [Verification record and remaining limits](docs/TESTING.md)
- [Release history and next work](CHANGELOG.md)

## Current status

Version **0.2.0** is live at the permanent hosted link. On November 30, the exact tested preview was promoted after the project owner confirmed the layout, health bar, and fullscreen in Firefox. It includes persistent instruction groups, the Level 4 cap, timeout scoring, Firefox audio validation, and the 16:9 wrapper. GitHub commits do not deploy Firebase automatically.

Chrome and Firefox tutorial/gameplay checks are documented; Safari remains unverified. Research measurements describe software requests and modeled digital audio, not measured sound at the listener's ear. No learning-effect or participant-scale claim is made here.

Next work includes an administrator research exporter and agreed scoring/leaderboard changes. An in-person time limit is deferred. These are roadmap items, not shipped features.

## Run the backend checks

With Node.js 24 and Java 21 installed:

```sh
cd Backend/firebase
npm ci
npm test
```

The tests use local Auth and Firestore emulators under `demo-comet-catcher`; no production account or cloud billing is needed. The [full setup guide](docs/GETTING_STARTED.md) covers Unity and its existing integration checks.

## Data and licensing

Research data is coded by Firebase UID, **not anonymous**: authorized administrators can connect accounts to identifying consent records. Real participant data, exports, and private credentials do not belong in this repository. The included example is entirely synthetic.

This repository does not yet grant a general open-source license. Third-party fonts, packages, art, and recordings retain their own terms; see [CREDITS.md](CREDITS.md).
