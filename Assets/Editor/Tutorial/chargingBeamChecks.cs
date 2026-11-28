using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Uses real keyboard events, scene colliders and the normal reward path.
// flightTrainingChecks supplies a mock account transport, so no player data is uploaded.
public static class chargingBeamChecks
{
    private static object field(object target, string name)
    {
        return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void set(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }

    private static IEnumerator keys(params Key[] pressed)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(pressed));
        yield return null;
        yield return null;
    }

    private static void round(gameManager manager, int lane)
    {
        manager.StopAllCoroutines();
        manager.frequencyManager.stopSequence();
        foreach (var comet in UnityEngine.Object.FindObjectsByType<cometBehavior>(FindObjectsSortMode.None))
        {
            comet.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(comet.gameObject);
        }
        set(manager, "currentQuadrant", lane);
        set(manager, "predictedQuadrant", -1);
        set(manager, "predictionPenaltyApplied", false);
        set(manager, "roundStartTime", Time.time);
        set(manager, "secondGuessRecorded", false);
        set(manager, "secondGuessQuadrant", -1);
        manager.roundState = gameManager.roundStateType.prediction;
        ((Action<int>)field(manager, "onRoundStart"))?.Invoke(lane);
        manager.playerController.clearHeldInput(true);
    }

    private static GameObject target(gameManager manager, int lane)
    {
        round(manager, lane);
        manager.roundState = gameManager.roundStateType.cometActive;
        typeof(gameManager).GetMethod("spawnComet", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, new object[] { lane });
        var comet = manager.activeComet;
        comet.GetComponent<cometBehavior>().enabled = false;
        comet.GetComponent<radioactiveDamage>()?.stopDamage();
        comet.transform.position = new Vector3(comet.transform.position.x, 5.1f, 0f);
        Physics2D.SyncTransforms();
        return comet;
    }

    public static IEnumerator controls(gameManager manager, Action<bool, string> check)
    {
        var player = manager.playerController;
        var beam = player.backupBeam;
        var preset = gameSettings.instance.getCurrentPreset();
        float originalDelay = preset.cometSpawnDelay;
        float originalInterval = player.shotInterval;
        float originalCharge = beam.fullChargeSeconds;
        int originalFrameRate = Application.targetFrameRate;
        int originalVSync = QualitySettings.vSyncCount;
        bool originalLayout = controlLayout.leftHanded;
        int activations = 0;
        Action<int> countCharge = lane => activations++;
        player.onChargeStarted += countCharge;
        try
        {
            // Boundary examples for the agreed curve, including a near-zero time
            // that previously gave a precharged beam tens of thousands of Aura.
            var reward = typeof(gameManager).GetMethod("calculateAuraReward", BindingFlags.Static | BindingFlags.NonPublic);
            float[] times = { 0f, .01f, 1.5f, 3f, 30f };
            float[] expectedPredictions = { 300f, 299.5f, 225f, 150f, 150f };
            float[] expectedRecoveries = { 50f, 49.916667f, 37.5f, 25f, 25f };
            for (int i = 0; i < times.Length; i++)
            {
                float prediction = (float)reward.Invoke(null, new object[] { 300f, times[i] });
                float recovery = (float)reward.Invoke(null, new object[] { 50f, times[i] });
                check(Mathf.Abs(prediction - expectedPredictions[i]) < .001f, "first-prediction reward at " + times[i] + " seconds");
                check(Mathf.Abs(recovery - expectedRecoveries[i]) < .001f && prediction > 50f, "bounded backup reward at " + times[i] + " seconds");
            }

            preset.cometSpawnDelay = 8f;
            foreach (bool left in new[] { false, true })
            {
                string layout = left ? "left" : "right";
                controlLayout.select(left);
                round(manager, 1);
                yield return keys();
                int results = manager.getSessionData().results.Count;
                float auraBeforePrediction = manager.aura;
                yield return keys(controlLayout.key(1, left), Key.F);
                yield return new WaitForSeconds(.4f);
                check(manager.roundState == gameManager.roundStateType.resolved && !beam.isCharging, layout + ": correct prediction keeps the original laser and ends firing");
                check(manager.getSessionData().results.Count == results + 1, layout + ": held F records one correct prediction");
                float predictionGain = manager.aura - auraBeforePrediction;
                check(predictionGain >= 150f && predictionGain <= 300f, layout + ": actual first prediction earns 150-300 Aura");

                round(manager, 3);
                yield return keys(controlLayout.key(0, left), Key.F);
                yield return new WaitForSeconds(.25f);
                check(manager.roundState == gameManager.roundStateType.prediction, layout + ": new round needs a fresh F press");
                yield return keys();
                player.clearHeldInput(true);
                yield return keys();
                yield return keys(controlLayout.key(0, !left), Key.F);
                check(player.getPlayerQuadrant() == -1 && !beam.isCharging, layout + ": opposite-layout key cannot select or fire");

                yield return keys();
                float auraBefore = manager.aura;
                yield return keys(controlLayout.key(0, left), Key.F);
                yield return new WaitForSeconds(.45f);
                check(beam.isCharging && beam.charge > 0f, layout + ": holding after a miss powers the backup beam");
                check(manager.aura == auraBefore - 50f, layout + ": 50-Aura wrong-prediction penalty applies once");
                check((int)field(manager, "secondGuessQuadrant") == -1, layout + ": original wrong lane does not consume second guess");

                float chargeBefore = beam.charge;
                yield return keys(controlLayout.key(0, left), controlLayout.key(3, !left), Key.F);
                check(player.getPlayerQuadrant() == 0 && beam.charge >= chargeBefore, layout + ": inactive-layout presses do not reset or move the beam");
                yield return keys(controlLayout.key(0, left), controlLayout.key(2, left), Key.F);
                check(player.getPlayerQuadrant() == 2 && beam.charge < .15f, layout + ": latest lane wins and starts from zero charge");
                yield return new WaitForSeconds(.23f);
                check((int)field(manager, "secondGuessQuadrant") == 2, layout + ": first different pre-spawn charge records second guess");
                yield return keys(controlLayout.key(0, left), controlLayout.key(2, left), controlLayout.key(1, left), Key.F);
                yield return new WaitForSeconds(.23f);
                check((int)field(manager, "secondGuessQuadrant") == 2, layout + ": later charging cannot overwrite the second guess");
                yield return keys(controlLayout.key(0, left), controlLayout.key(2, left), Key.F);
                check(!beam.isCharging && beam.charge == 0f && !beam.core.enabled && !beam.glow.enabled, layout + ": releasing selected lane clears beam despite other held keys");
                check(manager.aura == auraBefore - 50f, layout + ": lane changes and backup charge add no penalties");

                yield return keys(controlLayout.key(3, left), Key.F);
                yield return new WaitForSeconds(.25f);
                Time.timeScale = 0f;
                yield return new WaitForSecondsRealtime(.1f);
                check(!beam.isCharging && beam.charge == 0f, layout + ": pausing removes charge and damage immediately");
                Time.timeScale = 1f;
                yield return new WaitForSeconds(.25f);
                check(!beam.isCharging, layout + ": resume cannot inherit held F");
                yield return keys();
                yield return keys(controlLayout.key(3, left), Key.F);
                yield return new WaitForSeconds(.25f);
                check(beam.isCharging, layout + ": fresh F can recharge after pause");

                var ui = UnityEngine.Object.FindFirstObjectByType<accountUi>();
                ui.accountButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.1f);
                check(!beam.isCharging, layout + ": account overlay stops beam");
                ui.closeButton.onClick.Invoke();
                yield return new WaitForSeconds(.2f);
                check(!beam.isCharging, layout + ": closing account requires a fresh press");
            }

            manager.StopAllCoroutines();
            var settings = UnityEngine.Object.FindFirstObjectByType<settingsUi>();
            yield return keys();
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            settings.show();
            yield return new WaitForSecondsRealtime(.1f);
            check(!beam.isCharging, "Settings stops beam");
            settings.close();
            yield return new WaitForSeconds(.2f);
            check(!beam.isCharging, "Settings resume requires fresh F");

            yield return keys();
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            controlLayout.select(!controlLayout.leftHanded);
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            yield return new WaitForSeconds(.25f);
            check(!beam.isCharging, "layout switch discards charge and requires fresh F");
            yield return keys();
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            player.SendMessage("OnApplicationFocus", false);
            yield return null;
            player.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSeconds(.25f);
            check(!beam.isCharging, "focus loss removes beam and requires fresh F");

            // Test the exploit directly: fully charging elsewhere and then sweeping
            // four lanes leaves the distant target alive. Only a held aim reaches it.
            var cometTarget = target(manager, 3);
            yield return keys();
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            yield return new WaitForSeconds(1.1f);
            check(beam.charge == 1f && cometTarget != null, "a full beam in another lane cannot hit the comet");
            terminalVisualChecks.capture("charging-beam-full");
            foreach (int lane in new[] { 3, 0, 1, 2 })
            {
                yield return keys(controlLayout.key(lane, controlLayout.leftHanded), Key.F);
                yield return new WaitForSeconds(.12f);
            }
            yield return new WaitForSeconds(.6f);
            check(cometTarget != null && manager.roundState == gameManager.roundStateType.cometActive, "sweeping lanes leaves no bullets or beams covering old lanes");
            int records = manager.getSessionData().results.Count;
            float auraBeforeRecovery = manager.aura;
            yield return keys(controlLayout.key(3, controlLayout.leftHanded), Key.F);
            yield return new WaitForSeconds(.25f);
            check(cometTarget != null && beam.currentLength < 5f, "partly charged beam cannot hit beyond its visible tip");
            terminalVisualChecks.capture("charging-beam-growing");
            yield return new WaitForSeconds(1f);
            check(cometTarget == null && manager.roundState == gameManager.roundStateType.resolved, "sustained charge destroys the actual scene target");
            check(manager.getSessionData().results.Count == records + 1 && !beam.isCharging, "recovery awards and records exactly once");
            check(Mathf.Abs(manager.aura - auraBeforeRecovery - 25f) < .001f, "late actual interception retains the 25-Aura minimum");
            check((int)field(manager, "predictedQuadrant") == -1 && (int)field(manager, "secondGuessQuadrant") == -1, "post-spawn timeout recovery invents no prediction or second guess");

            // Reproduce the reported spike with real held input: make a mistake,
            // switch to the correct lane, and finish charging before comet spawn.
            // Earlier correct predictions may have advanced to a different preset.
            var prechargePreset = gameSettings.instance.getCurrentPreset();
            float prechargeDelay = prechargePreset.cometSpawnDelay;
            try
            {
                prechargePreset.cometSpawnDelay = 3f;
                round(manager, 3);
                yield return keys();
                float auraBeforeMiss = manager.aura;
                records = manager.getSessionData().results.Count;
                yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
                yield return new WaitForSeconds(.25f);
                yield return keys(controlLayout.key(3, controlLayout.leftHanded), Key.F);
                // The previous lane's activation cooldown still applies after switching.
                yield return new WaitForSeconds(player.shotInterval + beam.fullChargeSeconds + .1f);
                check(beam.charge == 1f && manager.isSecondGuessWindow, "correct second choice can fully charge before spawn");
                check(manager.aura == auraBeforeMiss - 50f, "second choice alone gives no reward before interception");
                float interceptDeadline = Time.time + prechargePreset.cometSpawnDelay;
                while (manager.roundState != gameManager.roundStateType.resolved && Time.time < interceptDeadline)
                    yield return null;
                float recoveryGain = manager.aura - (auraBeforeMiss - 50f);
                check(manager.roundState == gameManager.roundStateType.resolved && recoveryGain >= 25f && recoveryGain <= 50f,
                    "precharged actual interception never exceeds 50 Aura");
                float settledAura = manager.aura;
                yield return new WaitForSeconds(.3f);
                check(manager.aura == settledAura && manager.getSessionData().results.Count == records + 1,
                    "holding after interception cannot award or record twice");
            }
            finally
            {
                prechargePreset.cometSpawnDelay = prechargeDelay;
            }

            // No hidden catch-up projectiles at low frame rates: growth follows game time.
            target(manager, 3);
            beam.fullChargeSeconds = 2f;
            player.shotInterval = .4f;
            Application.targetFrameRate = 12;
            QualitySettings.vSyncCount = 0;
            yield return keys();
            yield return keys(controlLayout.key(0, controlLayout.leftHanded), Key.F);
            yield return new WaitForSeconds(.5f);
            check(beam.charge > .15f && beam.charge < .5f, "charge tuning works at low frame rate using gameplay time");
            int starts = activations;
            yield return new WaitForSeconds(.2f);
            check(activations == starts && UnityEngine.Object.FindObjectsByType<chargingBeam>(FindObjectsSortMode.None).Length == 1, "holding uses one beam with no repeated spawns");
            yield return keys();
            check(!beam.isCharging && beam.charge == 0f, "releasing F discards stored charge");
        }
        finally
        {
            player.onChargeStarted -= countCharge;
            preset.cometSpawnDelay = originalDelay;
            player.shotInterval = originalInterval;
            beam.fullChargeSeconds = originalCharge;
            Application.targetFrameRate = originalFrameRate;
            QualitySettings.vSyncCount = originalVSync;
            controlLayout.select(originalLayout);
            Time.timeScale = 1f;
            player.clearHeldInput(true);
        }
    }
}
