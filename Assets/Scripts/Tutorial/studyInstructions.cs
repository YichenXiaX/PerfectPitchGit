using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// The two conditions share the same presentation and controls. Only this copy differs.
public static class studyInstructions
{
    public static bool validGroup(string group) => group == "intuitive" || group == "deliberate";

    public static string introduction(string group) => group == "intuitive"
        ? "You cannot interpret the tones yet. While you learn, don't think too hard about where an enemy is about to come: let your fingers move for you."
        : "You cannot interpret the tones yet. While you learn, think hard to work at getting better: try to remember and compare what tones from different sectors sound like.";

    public static string reminder(string group) => group == "intuitive"
        ? "Don't think before you shoot. Let your fingers move for you."
        : "Think hard about where to shoot. Try to remember and compare the tones to each other.";

    public static bool reminderDue(int completedTrials, int interval) => completedTrials > 0 && completedTrials % Math.Max(1, interval) == 0;
    public static bool isShowing(gameManager manager) => manager != null && manager.transform.Find("instructionTerminal") != null;

    public static IEnumerator prepareRun(gameManager manager)
    {
        var account = cloudAccount.instance;
        while (!account.instructionsReady)
        {
            bool waiting = true, loaded = false;
            account.prepareInstructions(ok => { loaded = ok; waiting = false; });
            while (waiting) yield return null;
            if (!loaded) yield return show(manager, "Instructions unavailable", account.message, "Retry");
        }
        // Returning players who trained before this feature see their intro once.
        while (!account.instructionIntroSeen)
        {
            yield return show(manager, "Before you begin", introduction(account.instructions.group), "Continue");
            bool waiting = true, saved = false;
            account.acknowledgeInstructions(ok => { saved = ok; waiting = false; });
            while (waiting) yield return null;
            if (!saved) yield return show(manager, "Confirmation not saved", account.message, "Retry");
        }
    }

    public static IEnumerator showReminder(gameManager manager)
    {
        yield return show(manager, "Flight reminder", reminder(cloudAccount.instance.instructions.group), "Continue");
    }

    private static IEnumerator show(gameManager manager, string heading, string message, string action)
    {
        var root = new GameObject("instructionTerminal", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(manager.transform, false);
        root.AddComponent<terminalKeyboardNavigation>().blockWithAccount = true;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        signalTerminal.canvas(canvas);
        var panel = terminalPanel.create(root.transform, "instructions");
        panel.centerVertically = true;
        panel.metadata.text = "HELIOS / FLIGHT CONTROL";
        panel.title.text = heading;
        signalTerminal.text(panel.content, "body", message, 18);
        var settings = UnityEngine.Object.FindFirstObjectByType<settingsUi>();
        bool accepted = false;
        signalTerminal.button(panel.actions, "continue", action, () =>
        {
            if (!blocked(settings)) accepted = true;
        }, signalTerminal.actionStyle.primary, 170);
        manager.playerController.clearHeldInput(true);
        if (UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        panel.reflow();
        try
        {
            // No global pause override: this runs before a run or between resolved
            // trials. Account/settings overlays keep their own pause/restore behavior.
            while (!accepted || blocked(settings))
            {
                panel.gameObject.SetActive(!blocked(settings));
                yield return null;
            }
        }
        finally
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (manager != null) manager.playerController.clearHeldInput(true);
        }
    }

    private static bool blocked(settingsUi settings) => accountUi.isBlocking || Time.timeScale <= 0 ||
        (settings != null && settings.settingPanel != null && settings.settingPanel.activeInHierarchy);

    public static void close(gameManager manager)
    {
        var root = manager.transform.Find("instructionTerminal");
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
    }
}
