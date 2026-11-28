# Case study: audio decoded, but the game rejected it

## Symptom

The tutorial worked in Chrome but could report that a tone was unavailable in Firefox. The account and game loaded, which initially made the failure look like an audio-format or browser-permission problem.

## Isolate the boundary

An isolated page tested the actual packaged recordings outside the Unity gameplay flow. It recorded HTTP success, decode success, sample rate, frame count, duration, and playback completion. It repeated the duration check used by the game.

The Windows Firefox run decoded **all 88 recordings** and completed scheduled playback with a running audio context. At **48 kHz**, the game's duration comparison rejected **46 recordings**; at **44.1 kHz**, it rejected none.

The first reported failure had a duration difference of `0.04166666666716168 ms` against a tolerance of `0.041666666666666664 ms`: effectively two 48 kHz sample frames, but just outside the strict floating-point comparison. That is very different from a missing or undecodable recording.

## Fix and verification

The compatibility check was changed to compare decoded lengths with an allowance for sample-frame rounding and floating-point representation. The recordings, loudness formulas, and calibration data were not changed for this fix. Invalid or materially mismatched audio still fails validation.

The owner then completed the tutorial—including higher/lower octave examples—and normal gameplay in Firefox without the tone-loading error. Chrome checks also passed. This established the Firefox path tested here; it does not prove Safari compatibility or identical physical audio output.

## Separate concern: calibration

Earlier work had established a browser-specific calibration profile from the actual browser audio, alongside the Editor profile. Both use the same model and runtime solver. The duration-check correction did not replace that analysis or create a new profile.

The full [calibration documentation](../Assets/Editor/loudnessCalibration/README.md) records the model, offline measurements, profile provenance, and limitations. The engineering lesson is to test download, decoding, compatibility validation, and playback separately before changing the sound itself.
