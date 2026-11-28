# Synthetic research example

Every identifier and observation in `research-example.json` is invented. It contains no participant, account, or consent-form data and was not downloaded from Firebase. The audio values are illustrative, not calibration measurements.

The format wraps decoded document fields with their Firestore-style paths. It shows one session, two resolved trials, one unfinished trial, and four tone records. It is a documentation example, not an implemented administrator export or an upload fixture.

From the repository root:

```sh
node docs/examples/summarize.mjs
```

Expected: 2 resolved trials, 1 incomplete marker, 50% first-prediction accuracy among resolved trials, and 1 recorded second choice. These numbers explain the calculation and are not findings about learning.

Join by participant/session/trial IDs from the document path; never join by username or contact details. `null` means no recorded decision. A `started` marker is incomplete, not a timeout or an incorrect response. The script deliberately excludes it from the accuracy denominator.

An analyst can derive time since the most recent tone by joining `mostRecentToneIndex` to that trial's note `index` and subtracting `startedAtMs` from the decision's `atMs`. Those are software request times, not measured acoustic onset.

For real data, an authorized researcher would need a separate export process. The planned output is structured JSON plus flat session/trial/tone files with stable join IDs, while identity/contact data is kept separately. That live exporter is not part of this example.

See the [complete dictionary and timing limitations](../../Backend/firebase/RESEARCH-DATA.md).
