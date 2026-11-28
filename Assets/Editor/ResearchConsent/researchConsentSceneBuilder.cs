using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Replaces only the document contents. Existing panels, actions and backdrop stay in place.
public static class researchConsentSceneBuilder
{
    [MenuItem("Tools/Research Consent/Update Approved Documents")]
    public static void apply()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Stop Play before updating the forms.");
        var ui = UnityEngine.Object.FindFirstObjectByType<researchConsentUi>(FindObjectsInactive.Include);
        if (ui == null || ui.gameObject.scene.path != "Assets/Scenes/researchConsent.unity")
            throw new InvalidOperationException("Open researchConsent first.");

        var templates = new GameObject("consentTemplates");
        templates.SetActive(false);
        var input = UnityEngine.Object.Instantiate(ui.adult.nameFields[0], templates.transform);
        var agreement = UnityEngine.Object.Instantiate(ui.adult.agreement, templates.transform);
        var radio = UnityEngine.Object.Instantiate(ui.adult.followUpYes, templates.transform);
        var body = ui.adult.scroll.content.GetComponentsInChildren<TMP_Text>(true)
            .Where(t => t.transform.parent == ui.adult.scroll.content).OrderByDescending(t => t.text.Length).First();
        var font = body.font;

        try
        {
            populate(ui.adult, "adultConsent", false, input, agreement, radio, font);
            populate(ui.parent, "parentConsent", true, input, agreement, radio, font);
            var child = ui.transform.Find("childAssent");
            if (child != null) UnityEngine.Object.DestroyImmediate(child.gameObject);

            foreach (var button in ui.openingPanel.GetComponentsInChildren<Button>(true))
            {
                var label = button.GetComponentInChildren<TMP_Text>(true).text;
                if (label.Contains("Under")) bind(button, ui.showParent);
                else if (label.Contains("18")) bind(button, ui.showAdult);
            }
            foreach (var item in new[] { ui.adult, ui.parent })
            {
                foreach (var button in item.panel.transform.Find("actions").GetComponentsInChildren<Button>(true))
                {
                    string label = button.GetComponentInChildren<TMP_Text>(true).text;
                    if (button == item.continueButton)
                        bind(button, item == ui.adult ? ui.continueAdult : ui.continueParent);
                    else if (label == "Back") bind(button, ui.showOpening);
                    else bind(button, ui.decline);
                }
                item.panel.SetActive(false);
            }
            ui.openingPanel.SetActive(true);
            ui.statusText.text = "";
            ui.GetComponent<consentTerminalLayout>().invalidate();
            ui.GetComponent<consentTerminalLayout>().reflow();
            EditorUtility.SetDirty(ui);
            EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
        }
        finally { UnityEngine.Object.DestroyImmediate(templates); }
        EditorSceneManager.SaveScene(ui.gameObject.scene);
        Debug.Log("Updated both approved consent documents; existing presentation preserved.");
    }

    private static void bind(Button button, UnityEngine.Events.UnityAction action)
    {
        button.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(button.onClick, action);
    }

    private static void populate(researchConsentUi.form form, string asset, bool parent,
        TMP_InputField inputTemplate, Toggle agreementTemplate, Toggle radioTemplate, TMP_FontAsset font)
    {
        var content = form.scroll.content;
        foreach (Transform child in content.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
        var names = new List<TMP_InputField>();
        var signatures = new List<TMP_InputField>();
        var dates = new List<TMP_InputField>();
        var errors = new List<researchConsentUi.fieldError>();
        form.assentAgreement = form.futureStudiesAgain = null;
        var source = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/UI/ResearchConsent/" + asset + ".txt").text;
        foreach (var raw in Regex.Split(source.Trim(), @"\r?\n\s*\r?\n"))
        {
            string paragraph = raw.Trim();
            if (paragraph.StartsWith("☐"))
            {
                string wording = paragraph.Substring(1).Trim();
                bool choice = wording.StartsWith("Yes,") || wording.StartsWith("No,") ||
                    wording.StartsWith("I give permission") || wording.StartsWith("I do not give permission");
                var toggle = UnityEngine.Object.Instantiate(choice ? radioTemplate : agreementTemplate, content);
                toggle.name = "choice"; toggle.gameObject.SetActive(true);
                toggle.group = null; toggle.onValueChanged = new Toggle.ToggleEvent();
                toggle.SetIsOnWithoutNotify(false);
                toggle.GetComponentInChildren<TMP_Text>(true).text = wording;
                if (choice)
                {
                    bool no = wording.StartsWith("No,") || wording.StartsWith("I do not");
                    if (no) { form.followUpNo = toggle; form.choiceError = errorLabel(content, font); }
                    else form.followUpYes = toggle;
                }
                else if (wording.Contains("other studies"))
                {
                    if (form.futureStudies == null) form.futureStudies = toggle;
                    else form.futureStudiesAgain = toggle;
                }
                else if (wording.StartsWith("I confirm"))
                {
                    form.assentAgreement = toggle;
                    form.assentError = errorLabel(content, font);
                }
                else
                {
                    form.agreement = toggle;
                    form.agreementError = errorLabel(content, font);
                }
                continue;
            }

            bool date = paragraph.StartsWith("Date:");
            bool signature = paragraph.StartsWith("Parent/Guardian’s Signature:");
            bool name = paragraph.StartsWith("Full Name:") || paragraph.StartsWith("Child’s Name") ||
                paragraph.StartsWith("Parent/Guardian’s Name");
            bool contact = paragraph.StartsWith("If yes, please provide") || paragraph.StartsWith("If permission is granted");
            if (date || signature || name || contact)
            {
                label(content, Regex.Replace(paragraph, "_+", "").Trim(), font, true);
                var field = UnityEngine.Object.Instantiate(inputTemplate, content);
                field.name = date ? "date" : signature ? "signature" : contact ? "contact" : "printedName";
                field.gameObject.SetActive(true);
                field.onValueChanged = new TMP_InputField.OnChangeEvent();
                field.onEndEdit = new TMP_InputField.SubmitEvent();
                field.SetTextWithoutNotify("");
                field.characterLimit = date ? 10 : 254;
                field.contentType = TMP_InputField.ContentType.Standard;
                field.lineType = TMP_InputField.LineType.SingleLine;
                ((TMP_Text)field.placeholder).text = date ? "YYYY-MM-DD" : signature ? "Type full name" :
                    contact ? (parent ? "Email or phone number" : "Phone number") : "Full name";
                signalTerminal.height((RectTransform)field.transform, 40);
                if (date) dates.Add(field);
                else if (signature) signatures.Add(field);
                else if (contact) form.contactField = field;
                else names.Add(field);
                errors.Add(new researchConsentUi.fieldError { field = field, label = errorLabel(content, font) });
                continue;
            }
            label(content, paragraph, font, Regex.IsMatch(paragraph, @"^\d+\.") || paragraph.StartsWith("INFORMED "));
        }
        form.nameFields = names.ToArray();
        form.signatureFields = signatures.ToArray();
        form.dateFields = dates.ToArray();
        form.errors = errors.ToArray();
        if (form.futureStudies == null || form.followUpNo == null || form.contactField == null ||
            names.Count != (parent ? 3 : 1) || dates.Count != (parent ? 2 : 1) ||
            signatures.Count != (parent ? 2 : 0) || (parent && form.assentAgreement == null))
            throw new InvalidOperationException("The supplied document did not produce all required controls: " + asset);
    }

    private static TMP_Text label(Transform parent, string text, TMP_FontAsset font, bool heading = false)
    {
        var value = signalTerminal.text(parent, heading ? "heading" : "paragraph", text, heading ? 16 : 18, -1, heading);
        if (!heading) value.font = font;
        value.color = heading ? signalTerminal.accent : signalTerminal.ink;
        value.GetComponent<LayoutElement>().minHeight = 0;
        return value;
    }

    private static TMP_Text errorLabel(Transform parent, TMP_FontAsset font)
    {
        var value = label(parent, "", font);
        value.name = "fieldError"; value.fontSize = 14;
        value.color = new Color32(255, 174, 160, 255);
        value.gameObject.SetActive(false);
        return value;
    }
}
