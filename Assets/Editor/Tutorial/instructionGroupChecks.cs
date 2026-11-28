using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Networking;
using UnityEngine.UI;

// Editor-only checks against Auth/Firestore emulators. No live credentials or data.
public static class instructionGroupChecks
{
    public static string result = "not run";
    private static readonly List<string> checks = new List<string>();
    private const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string database = "http://127.0.0.1:8080/v1/projects/demo-comet-catcher/databases/(default)/documents/";
    private static cloudAccount account => cloudAccount.instance;
    private static gameManager game => gameManager.instance;
    private static tutorialDirector tutorial => tutorialDirector.instance;
    private static bool offline, loseCommit;
    private static string body, email, password;
    private static long status;
    private static object field(object target, string name) => target.GetType().GetField(name, flags).GetValue(target);
    private static object invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, flags).Invoke(target, args);
    private static string player => "players/" + (string)field(account, "userId");
    private static terminalPanel popup => game.GetComponentsInChildren<terminalPanel>(true).FirstOrDefault(p => p.name == "instructions");

    public static void run()
    {
        if (!Application.isPlaying || account.signedIn) throw new Exception("Use a signed-out Play session.");
        checks.Clear(); result = "running"; offline = loseCommit = false;
        cloudAccount.firebaseEmulator = true;
        cloudAccount.testApiTransport = null;
        cloudAccount.testTransport = transport;
        Application.runInBackground = true;
        terminalVisualChecks.size(1280, 720);
        account.StartCoroutine(check());
    }

    private static void ensure(bool ok, string label)
    {
        if (!ok) { result = "FAILED: " + label; report(); throw new Exception(result); }
        checks.Add(label); report();
    }
    private static void report()
    {
        System.IO.Directory.CreateDirectory("Temp/InstructionChecks");
        System.IO.File.WriteAllText("Temp/InstructionChecks/results.json", new JObject { { "result", result }, { "checks", new JArray(checks) } }.ToString());
    }
    private static IEnumerator until(Func<bool> ready, string label, float seconds = 35)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + seconds;
        while (!ready())
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) ensure(false, "timeout: " + label);
            yield return null;
        }
    }
    private static IEnumerator idle()
    { yield return until(() => !account.busy && !account.saving, "account request"); yield return null; yield return null; }
    private static IEnumerator transport(string url, string method, string json, string token, Action<long, string> done)
    {
        if (!url.StartsWith("http://127.0.0.1:")) throw new Exception("Emulator-only check attempted a live request.");
        if (offline) { yield return null; done(0, ""); yield break; }
        using (var web = new UnityWebRequest(url, method))
        {
            web.downloadHandler = new DownloadHandlerBuffer();
            if (json != null)
            {
                web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                web.SetRequestHeader("Content-Type", url.Contains("securetoken") ? "application/x-www-form-urlencoded" : "application/json");
            }
            if (token != null) web.SetRequestHeader("Authorization", "Bearer " + token);
            yield return web.SendWebRequest();
            if (loseCommit && url.EndsWith(":commit") && web.responseCode == 200)
            { loseCommit = false; done(0, ""); }
            else done(web.responseCode, web.downloadHandler.text);
        }
    }
    private static IEnumerator read(string path)
    {
        yield return transport(database + path, "GET", null, (string)field(account, "accessToken"), (s, b) => { status = s; body = b; });
        ensure(status == 200, "Firestore read confirmed");
    }
    private static JObject values() => (JObject)typeof(cloudAccount).GetMethod("decodeFields", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { JObject.Parse(body)["fields"] });
    private static IEnumerator keys(params Key[] pressed)
    { InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(pressed)); yield return null; yield return null; }
    private static void next() => tutorial.GetComponentsInChildren<Button>(true).Single(b => b.name == "continue").onClick.Invoke();
    private static void continuePopup() => popup.GetComponentInChildren<Button>().onClick.Invoke();
    private static IEnumerator screen(string name, terminalPanel panel)
    {
        yield return new WaitForSecondsRealtime(.3f);
        Canvas.ForceUpdateCanvases(); panel.reflow();
        var rect = (RectTransform)panel.transform;
        var parent = (RectTransform)rect.parent;
        ensure(Mathf.Abs(rect.anchoredPosition.y - rect.rect.height * .5f + parent.rect.height * .5f) < 2, "panel is vertically centered: " + name);
        ScreenCapture.CaptureScreenshot("Temp/InstructionChecks/" + name + ".png");
        yield return null; yield return null;
    }
    private static IEnumerator newAccount(bool agrees)
    {
        email = "instructions-" + Guid.NewGuid().ToString("N") + "@example.test";
        password = "Local-only-" + Guid.NewGuid().ToString("N");
        const string auth = "http://127.0.0.1:9099/identitytoolkit.googleapis.com/v1/accounts:";
        yield return transport(auth + "signUp?key=test-key", "POST", new JObject { { "email", email }, { "password", password }, { "returnSecureToken", true } }.ToString(), null, (s, b) => { status = s; body = b; });
        ensure(status == 200, "local test account created");
        string id = (string)JObject.Parse(body)["localId"];
        yield return transport(auth + "update?key=test-key", "POST", new JObject { { "localId", id }, { "emailVerified", true } }.ToString(), "owner", (s, b) => status = s);
        ensure(status == 200, "emulator mailbox verified");
        account.logIn(email, password); yield return idle();
        bool saved = false;
        account.chooseUsername("Study_" + Guid.NewGuid().ToString("N").Substring(0, 10), (ok, error) => saved = ok);
        yield return idle(); ensure(saved, "username saved");
        account.saveConsent(new consentSubmission { requestId = Guid.NewGuid().ToString(), formVersion = researchConsentState.formVersion,
            decision = agrees ? "adultAgreed" : "declined", adultAgreement = agrees, participantName = agrees ? "Local test" : "",
            consentDate = agrees ? "2026-11-24" : "", reminders = agrees ? "no" : "notSpecified" }, ok => saved = ok);
        yield return idle(); ensure(saved, "consent saved without a normal session");
    }
    private static IEnumerator finishFixtureTraining()
    {
        bool saved = false;
        account.completeTutorial(ok => saved = ok); yield return idle();
        ensure(saved, "fixture completion confirmed (mechanical tutorial not replayed by this check)");
        account.enterPlay(); yield return until(() => game != null && !game.isPractice && game.playerController.backupBeam != null, "SampleScene ready");
        yield return null;
    }
    private static void shortRun(int interval)
    {
        game.instructionReminderInterval = interval; game.cloudDuration = .05f;
        gameSettings.instance.isCustomMode = true;
        gameSettings.instance.customPreset = new gameSettings.levelPreset { notesPerSequence = 1, noteDuration = .15f, pauseBetweenNotes = .05f,
            octaveShifts = new[] { 0 }, predictionWindow = 10, cometSpawnDelay = .2f, pauseBetweenRounds = .05f, cometSpeed = 1 };
    }
    private static IEnumerator correctTrial()
    {
        yield return until(() => game.roundState == gameManager.roundStateType.prediction, "next trial");
        yield return keys(); yield return new WaitForSecondsRealtime(.25f);
        int quadrant = (int)field(game, "currentQuadrant");
        yield return keys(controlLayout.key(quadrant, controlLayout.leftHanded), Key.F);
        ensure(game.roundState == gameManager.roundStateType.resolved, "real lane/F input resolves correct prediction");
    }
    private static IEnumerator recoveryTrial()
    {
        yield return until(() => game.roundState == gameManager.roundStateType.prediction, "recovery trial");
        yield return keys();
        yield return new WaitForSecondsRealtime(.25f);
        int quadrant = (int)field(game, "currentQuadrant");
        yield return keys(controlLayout.key((quadrant + 1) % 4, controlLayout.leftHanded), Key.F);
        ensure(game.roundState == gameManager.roundStateType.cometActive, "wrong prediction enters backup phase");
        yield return keys(controlLayout.key(quadrant, controlLayout.leftHanded), Key.F);
        yield return until(() => game.roundState == gameManager.roundStateType.resolved, "beam recovery", 12);
        ensure(game.isGameActive && game.getSessionData().results.Last().outcome == "Destroyed", "real charging beam resolves recovery before reminder");
    }
    private static IEnumerator check()
    {
        ensure(studyInstructions.reminderDue(1, 1) && !studyInstructions.reminderDue(0, 1) &&
            !studyInstructions.reminderDue(2, 3) && studyInstructions.reminderDue(3, 3), "reminder cadence counts completed trials only");
        yield return newAccount(false);
        loseCommit = true; bool loaded = false;
        account.prepareInstructions(ok => loaded = ok); yield return idle();
        ensure(loaded && !account.instructionIntroSeen, "lost assignment response is reconciled by reading the saved group");
        string firstGroup = account.instructions.group;
        string firstEmail = email, firstPassword = password;
        yield return read(player + "/study/instructions"); string assignedAt = (string)values()["assignedAt"];
        account.enterPlay(); yield return until(() => tutorial != null && tutorial.state == tutorialDirector.lesson.controls && tutorial.GetComponentInChildren<terminalPanel>() != null, "tutorial");
        yield return null; next(); next(); yield return idle();
        ensure(tutorial.state == tutorialDirector.lesson.instructions && !game.practiceInputEnabled, "intro sits before mapping and practice input");
        var lessonPanel = tutorial.GetComponentInChildren<terminalPanel>();
        ensure(((TMPro.TMP_Text)field(tutorial, "body")).text == studyInstructions.introduction(firstGroup), "tutorial shows the assigned exact intro");
        yield return screen(firstGroup + "-intro-1280", lessonPanel);
        terminalVisualChecks.size(900, 600); yield return screen(firstGroup + "-intro-900", lessonPanel); terminalVisualChecks.size(1280, 720);
        offline = true; next(); yield return idle(); offline = false;
        ensure(tutorial.state == tutorialDirector.lesson.instructions && !account.instructionIntroSeen, "failed acknowledgment stays on the intro with Retry");
        loseCommit = true; next(); yield return idle();
        ensure(tutorial.state == tutorialDirector.lesson.mapping && account.instructionIntroSeen, "lost acknowledgment response retries without duplicating assignment");
        invoke(tutorial, "setState", tutorialDirector.lesson.assessmentRetry);
        ensure(!((TMPro.TMP_Text)field(tutorial, "hint")).text.Contains("Compare"), "shared corrective hint has no comparison strategy");
        account.requestTutorial(); yield return idle();
        yield return until(() => tutorial != null && tutorial.state == tutorialDirector.lesson.controls && tutorial.GetComponentInChildren<terminalPanel>() != null, "tutorial replay");
        yield return null; next(); next(); yield return idle();
        ensure(account.instructions.group == firstGroup, "tutorial replay keeps the same group");
        next(); yield return idle(); yield return read(player + "/study/instructions");
        ensure((string)values()["assignedAt"] == assignedAt, "replaying does not replace the assignment record");
        yield return finishFixtureTraining(); shortRun(1); game.startGame();
        yield return until(() => game.isGameActive, "run after intro");
        ensure(popup == null, "acknowledged intro does not repeat before a run");
        yield return correctTrial(); yield return until(() => popup != null, "n=1 reminder");
        yield return screen(firstGroup + "-reminder", popup);
        int round = (int)field(game, "roundIndex");
        yield return new WaitForSecondsRealtime(.5f);
        ensure((int)field(game, "roundIndex") == round && game.roundState == gameManager.roundStateType.resolved && !game.frequencyManager.audioSource.isPlaying, "reminder holds before the next sound and trial timer");
        var ui = UnityEngine.Object.FindFirstObjectByType<accountUi>(); invoke(ui, "open"); yield return null;
        ensure(!popup.gameObject.activeSelf && Time.timeScale == 0, "account overlay hides the reminder and keeps its pause");
        invoke(ui, "close"); yield return null;
        ensure(popup.gameObject.activeSelf && Time.timeScale == 1, "closing account restores the reminder without starting a trial");
        var settings = UnityEngine.Object.FindFirstObjectByType<settingsUi>();
        settings.show(); yield return null;
        ensure(!popup.gameObject.activeSelf, "settings overlay hides the reminder");
        settings.close(); yield return null;
        ensure(popup.gameObject.activeSelf && Time.timeScale == 1, "settings restores the waiting reminder");
        int heldLane = (int)field(game, "currentQuadrant");
        yield return keys(controlLayout.key(heldLane, controlLayout.leftHanded), Key.F, Key.Tab);
        ensure(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == popup.GetComponentInChildren<Button>().gameObject, "Tab selects the reminder Continue button");
        yield return keys(controlLayout.key(heldLane, controlLayout.leftHanded), Key.F);
        // The saved scene uses the legacy UI module; new InputSystem keyboard
        // injection cannot drive its Submit axis. Dispatch the normal UI event.
        var events = UnityEngine.EventSystems.EventSystem.current;
        UnityEngine.EventSystems.ExecuteEvents.Execute(events.currentSelectedGameObject,
            new UnityEngine.EventSystems.BaseEventData(events), UnityEngine.EventSystems.ExecuteEvents.submitHandler);
        yield return until(() => game.roundState == gameManager.roundStateType.prediction, "UI Submit continues next trial");
        yield return null; yield return null;
        ensure((int)field(game, "predictedQuadrant") == -1, "held F cannot carry a prediction through the reminder");
        yield return read(player + "/sessions/" + account.activeSessionId);
        ensure((string)values()["instructionGroup"] == firstGroup && (int)values()["instructionReminderInterval"] == 1, "session stores group and interval");
        string declinedSession = player + "/sessions/" + account.activeSessionId;
        account.logOut(); yield return idle();
        ensure(!account.instructionsReady && UnityEngine.GameObject.Find("instructionTerminal") == null, "logout clears cached condition and the instruction panel");
        account.logIn(firstEmail, firstPassword); yield return idle();
        account.prepareInstructions(ok => loaded = ok); yield return idle();
        ensure(loaded && account.instructionIntroSeen && account.instructions.group == firstGroup, "relogin reads the same group and acknowledgment");
        yield return read(declinedSession + "/trials");
        ensure((JObject.Parse(body)["documents"] as JArray)?.Count is null or 0, "declining player still uploads no research trials");
        shortRun(3); game.startGame(); yield return until(() => game.isGameActive, "n=3 run");
        for (int i = 0; i < 3; i++)
        {
            if (i == 2) yield return recoveryTrial();
            else yield return correctTrial();
            if (i < 2) { yield return until(() => game.roundState == gameManager.roundStateType.prediction, "non-reminder boundary"); ensure(popup == null, "n=3 skips trial " + (i + 1)); }
        }
        yield return until(() => popup != null, "third trial reminder");
        ensure(account.activeInstructionReminderInterval == 3, "changed Inspector interval applies on the next run");
        account.logOut(); yield return idle();

        // A trained account is a fixture for players who completed onboarding before this feature.
        yield return newAccount(true); yield return finishFixtureTraining();
        string secondGroup = firstGroup == "intuitive" ? "deliberate" : "intuitive";
        string root = "projects/demo-comet-catcher/databases/(default)/documents/";
        var fixture = new JObject { { "writes", new JArray(new JObject { { "update", new JObject { { "name", root + player + "/study/instructions" }, { "fields", new JObject {
            { "schemaVersion", new JObject { { "integerValue", "1" } } }, { "group", new JObject { { "stringValue", secondGroup } } }, { "introSeenAt", new JObject { { "nullValue", null } } } } } } },
            { "currentDocument", new JObject { { "exists", false } } }, { "updateTransforms", new JArray(new JObject { { "fieldPath", "assignedAt" }, { "setToServerValue", "REQUEST_TIME" } }) } }) } };
        yield return transport(database.TrimEnd('/') + ":commit", "POST", fixture.ToString(), (string)field(account, "accessToken"), (s, b) => { status = s; body = b; });
        ensure(status == 200, "opposite-condition fixture created using owner rules");
        shortRun(1); game.startGame(); yield return until(() => popup != null, "returning player intro");
        yield return null;
        ensure(!game.isGameActive && account.activeSessionId == null, "returning intro precedes cloud session creation");
        var launch = UnityEngine.Object.FindFirstObjectByType<launchSequence>();
        ensure(((CanvasGroup)field(launch, "welcomeGroup")).alpha == 0, "returning intro hides the underlying Start run briefing");
        ensure(popup.content.GetComponentInChildren<TMPro.TMP_Text>().text == studyInstructions.introduction(secondGroup), "account switch uses the other saved group");
        yield return screen(secondGroup + "-intro-1280", popup);
        terminalVisualChecks.size(900, 600); yield return screen(secondGroup + "-intro-900", popup); terminalVisualChecks.size(1280, 720);
        continuePopup(); yield return until(() => game.isGameActive, "returning run");
        yield return correctTrial(); yield return until(() => popup != null, "other reminder");
        ensure(popup.content.GetComponentInChildren<TMPro.TMP_Text>().text == studyInstructions.reminder(secondGroup), "other condition receives its own exact reminder");
        yield return screen(secondGroup + "-reminder", popup);
        string consentingSession = player + "/sessions/" + account.activeSessionId;
        account.retrySave(); yield return idle(); yield return read(consentingSession + "/trials");
        ensure((JObject.Parse(body)["documents"] as JArray)?.Count == 1, "consenting trial saves once alongside condition metadata");
        game.setCurrentHealth(0); yield return null; yield return null;
        ensure(!game.isGameActive && popup == null, "game over removes an open reminder");
        account.logOut(); yield return idle();
        ensure(UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length == 1, "no duplicate EventSystem after scene exits");
        cloudAccount.testTransport = null; cloudAccount.firebaseEmulator = false;
        yield return keys(); result = "PASS " + checks.Count + " checks"; report(); Debug.Log(result);
    }
}
