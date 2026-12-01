# Changelog

Versions identify game builds; dated entries distinguish repository work and deployment. A Git commit does not automatically update Firebase Hosting.

## 0.2.0 — live, November 30, 2026

- Promoted the exact tested 0.2.0 preview to [the live game](https://comet-catcher.web.app/), including its fixed 16:9 layout and footer outside the game area.
- The project owner confirmed the final layout, unobscured health bar, and fullscreen in Firefox before promotion.
- Live and preview reference Hosting version `c97baa45b00957c9`; HTML, stylesheet, and loader hashes match. No rebuild, game-source changes, Firebase rules changes, or player-data changes were made during promotion.

Dates use America/Chicago; the Hosting release timestamp is December 1, 2026 at 03:39:39 UTC. See [verification scope](docs/TESTING.md).

## Repository presentation — November 28, 2026

- Added a project overview, real browser screenshots, a short silent gameplay video, architecture/source map, setup guide, verification record, and audio-debugging case study.
- Added a synthetic research example and a small offline summary command.
- Added a GitHub workflow for the existing emulator rules tests.
- Replaced contradictory backend status notes with a current summary; retained historical verification notes separately.
- Checkpointed the existing 0.2.0 source in a separate publishing checkout. Gameplay, UI, calibration, Firebase rules, and hosted releases were not changed by the presentation work.

## 0.2.0 — preview, November 25, 2026

- Saved the actual application version with game sessions.
- Added account-persistent randomized instruction groups and configurable trial reminders.
- Capped progression at displayed Level 4 and preserved valid saves at that boundary.
- Applied the 50 Aura missed-prediction penalty to timeouts without fabricating research decisions.
- Fixed Firefox decoded-duration validation without changing calibration.
- Follow-up browser wrapper: fixed 16:9 content, footer outside the game area, and container fullscreen handling; compiled game files unchanged.

This preview was promoted unchanged to the permanent hosted game on November 30. See [test scope](docs/TESTING.md).

## Earlier hosted release — November 14, 2026

- Firebase verified accounts, unique usernames, updated adult/parental consent forms, and account-specific onboarding.
- Charging-beam recovery, revised Aura rewards, and tutorial support.
- Consent-gated session/trial/note storage with retry-safe IDs and local pending-save persistence.
- Browser-specific loudness profile, generated tone clouds for WebGL, and quieter sound effects.

This release's Hosting version was `f79cec3fcc8df2e3`, superseded by 0.2.0 on November 30. Older builds reported `0.1.0`; do not infer exact historical behavior from that version string alone.

## Planned

- Administrator-only research export with separate identifying consent data.
- Asset attribution/license inventory.
- Agreed Aura/milestone/leaderboard changes.
- Safari investigation and a separate in-person timeout, when in scope.
