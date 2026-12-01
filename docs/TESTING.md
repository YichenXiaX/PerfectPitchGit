# Verification and limitations

This page distinguishes repeatable automated checks from historical browser and human checks. A passing rules suite does not establish that a Unity build renders or sounds correct.

## Live promotion — November 30, 2026

The project owner confirmed that the final 0.2.0 preview's layout, health bar, and fullscreen worked in Firefox. This was a manual playtest, not an automated browser pass. The exact preview was then promoted to [the live game](https://comet-catcher.web.app/) without rebuilding.

After promotion, live and preview both referenced finalized Hosting version `c97baa45b00957c9` (19 files). The live HTML, stylesheet, and loader hashes matched the preview and the pre-promotion checks. This verifies the promoted build's identity; it does not claim a new end-to-end gameplay test after promotion. Game source, Firebase rules, and player data were unchanged.

## Repeated for the repository presentation — November 28, 2026

`npm ci` and `npm test` completed with Node.js 24 and Java 21: **31 tests passed, 0 failed**. The suite used the local Auth/Firestore emulators and verified end-user requests. It covers ownership, verification, both consent forms, required fields, atomic/case-insensitive username claims, persistent instruction assignment, declined-player progress, research exclusion, immutable trial/note results, retries, and level/version boundaries.

The first direct CLI invocation also passed all 31 assertions but returned an error during tool shutdown. Repeating the documented npm command with an isolated local CLI configuration exited successfully. No cloud records were used in these runs.

A selected-pattern scan of tracked/nonignored files found no private-key blocks, service-account JSON, GitHub access tokens, or JWT literals. This is a limited pre-publication check, not a full security audit. Public Firebase client configuration is intentionally tracked.

## Existing browser evidence

**0.2.0 Chrome preview, November 25:** UI-driven checks exercised username/consent entry, the complete tutorial, both control layouts, instruction assignment/reminders, charging-beam choices, the Level 4 cap, timeout scoring, and returning-login progress. Readback found 21 consenting research trials and 72 note records across the test runs, with no duplicate IDs or missing notes. Declined runs saved summaries without research; tutorial practice produced no normal sessions. Temporary cloud fixtures were removed afterward.

**Firefox:** the project owner reported tutorial and gameplay audio working after the isolated audio fix, then reported the 0.2.0 preview working. The final 16:9 layout, health bar, and fullscreen were confirmed on November 30 as recorded above. These are manual reports, not automated Firefox passes.

**16:9 wrapper, November 25:** eight window/fullscreen layout cases and a hosted Chrome gameplay check passed. The four compiled game assets were unchanged. Audio observation counted 88 decoded clips with zero decode errors. The footer was outside the canvas and the hull bar remained visible.

**Earlier live release, November 14:** Chromium checks covered both forms, required and conditional fields, username conflicts, lost consent acknowledgements, training completion, consenting/declined saves, and returning login. Real email delivery and hosted verification were confirmed separately during backend setup. The full historical notes are retained in [the archive](history/backend-notes-through-nov24.md).

## Remaining checks and known limits

- Safari compatibility is not established. Chrome and Firefox are the tested desktop paths.
- Client-side request times are not measured acoustic onset or laboratory synchronization markers.
- Modeled loudness matching does not guarantee equal perceived loudness across listeners or headphones.
- Scores and trial events are client reported; database rules do not constitute anti-cheat.
- Local outbox storage can be lost or exhausted; an unfinished marker is not a completed trial.
- There is no administrator research exporter, automated account-data deletion, public leaderboard, or in-person time cap yet.

## Before a game release

1. Run the rules tests and relevant Editor checks after changes.
2. Build the release and inspect its final report.
3. Test a Firebase preview in Chrome and Firefox with disposable accounts: login, both consent paths, training, gameplay, logout/relogin, and readback of progress/research.
4. Verify declined and tutorial paths upload no detailed research; repeat a save to check stable IDs.
5. Check audio, input, resize/fullscreen, and the displayed game version.
6. Promote the exact tested Hosting version and record its source revision. Do not rebuild between approval and promotion.

The automated GitHub workflow only runs emulator tests. It does not claim a new browser, audio-perception, or Unity compilation check.
