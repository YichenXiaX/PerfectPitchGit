import {readFileSync} from 'node:fs';

// This example reads only the included invented records. It has no cloud access.
const example = JSON.parse(readFileSync(new URL('./research-example.json', import.meta.url), 'utf8'));
if (example.synthetic !== true) throw new Error('Use the bundled synthetic example.');

const trials = example.documents.filter(record => /\/trials\/[^/]+$/.test(record.path));
const resolved = trials.filter(record => record.fields.state === 'resolved');
const correct = resolved.filter(record => record.fields.predictionStatus === 'correct');
const secondChoices = resolved.filter(record => record.fields.secondDecision !== null);

console.log(JSON.stringify({
  synthetic: true,
  resolvedTrials: resolved.length,
  incompleteMarkers: trials.length - resolved.length,
  firstPredictionAccuracy: resolved.length ? correct.length / resolved.length : null,
  trialsWithSecondChoice: secondChoices.length,
  noteRecords: example.documents.filter(record => /\/notes\/[^/]+$/.test(record.path)).length
}, null, 2));
