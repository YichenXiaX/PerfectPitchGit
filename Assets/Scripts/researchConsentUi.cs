using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Both approved documents save an account-owned receipt before onboarding continues.
public class researchConsentUi : MonoBehaviour
{
    [Serializable]
    public class fieldError
    {
        public TMP_InputField field;
        public TMP_Text label;
    }

    [Serializable]
    public class form
    {
        public GameObject panel;
        public ScrollRect scroll;
        public Toggle agreement, assentAgreement, futureStudies, futureStudiesAgain;
        public Toggle followUpYes, followUpNo;
        public Button continueButton;
        public TMP_InputField[] nameFields, signatureFields, dateFields;
        public TMP_InputField contactField;
        public fieldError[] errors;
        public TMP_Text agreementError, assentError, choiceError;
    }

    public GameObject openingPanel;
    public form parent, adult;
    public string gameScene = "SampleScene";
    public TMP_Text statusText;
    private bool transitioning;
    private cloudAccount account;
    private string pendingFingerprint, pendingRequestId;

    private void Awake()
    {
        Time.timeScale = 1f;
        foreach (var item in new[] { parent, adult })
        {
            foreach (var toggle in new[] { item.agreement, item.assentAgreement, item.futureStudies,
                item.futureStudiesAgain, item.followUpYes, item.followUpNo })
            {
                if (toggle == null) continue;
                toggle.SetIsOnWithoutNotify(false);
                toggle.onValueChanged.AddListener(value => refresh());
            }

            // The two future-study boxes in the parental PDF describe one permission.
            item.futureStudies.onValueChanged.AddListener(value => {
                if (item.futureStudiesAgain != null) item.futureStudiesAgain.SetIsOnWithoutNotify(value);
                refresh();
            });
            if (item.futureStudiesAgain != null)
                item.futureStudiesAgain.onValueChanged.AddListener(value => {
                    item.futureStudies.SetIsOnWithoutNotify(value);
                    refresh();
                });

            item.followUpYes.onValueChanged.AddListener(value => {
                if (value) item.followUpNo.SetIsOnWithoutNotify(false);
                refresh();
            });
            item.followUpNo.onValueChanged.AddListener(value => {
                if (value) item.followUpYes.SetIsOnWithoutNotify(false);
                refresh();
            });
            foreach (var error in item.errors)
                error.field.onValueChanged.AddListener(value => refresh());

            foreach (var date in item.dateFields)
                date.SetTextWithoutNotify(DateTime.Now.ToString("yyyy-MM-dd"));
            item.continueButton.interactable = false;
        }
        showOpening();
    }

    private void Start()
    {
        account = cloudAccount.instance;
        if (account != null) account.changed += refresh;
        refresh();
    }

    private void OnDestroy()
    {
        if (account != null) account.changed -= refresh;
    }

    private bool canInteract => account != null && account.signedIn && account.usernameComplete &&
        !account.busy && !accountUi.isBlocking && !transitioning;

    private void refresh()
    {
        bool enabled = account != null && account.signedIn && account.usernameComplete && !account.busy && !transitioning;
        foreach (var control in GetComponentsInChildren<Selectable>(true)) control.interactable = enabled;
        foreach (var item in new[] { parent, adult })
        {
            item.contactField.interactable = enabled && item.followUpYes.isOn;
            item.continueButton.interactable = enabled && formError(item) == "";
            foreach (var error in item.errors) showError(error.label, inputError(item, error.field));
            showError(item.agreementError, item.agreement.isOn ? "" : "Required to consent.");
            showError(item.assentError, item.assentAgreement == null || item.assentAgreement.isOn ? "" : "Required to consent.");
            showError(item.choiceError, item == adult && choice(item) == "notSpecified" ? "Choose Yes or No." : "");
        }
        if (statusText != null && account != null) statusText.text = account.message;
        GetComponent<consentTerminalLayout>()?.invalidate();
    }

    private static void showError(TMP_Text label, string message)
    {
        if (label == null) return;
        label.text = message;
        label.gameObject.SetActive(message != "");
    }

    private string inputError(form item, TMP_InputField field)
    {
        if (Array.IndexOf(item.nameFields, field) >= 0)
            return consentSubmission.validName(field.text.Trim()) ? "" : "Enter a full name.";

        int signature = Array.IndexOf(item.signatureFields, field);
        if (signature >= 0)
            return consentSubmission.validSignature(field.text, item.nameFields[signature + 1].text) ?
                "" : "Type the same full name as the parent/guardian printed above.";

        if (Array.IndexOf(item.dateFields, field) >= 0)
            return consentSubmission.validDate(field.text.Trim()) ? "" : "Enter a valid date: YYYY-MM-DD.";

        if (field == item.contactField && item.followUpYes.isOn)
        {
            bool valid = item == adult ? consentSubmission.validPhone(field.text.Trim()) :
                consentSubmission.validContact(field.text.Trim(), false);
            if (!valid) return item == adult ? "Enter a valid phone number." : "Enter a valid email or phone number.";
        }
        return "";
    }

    private string formError(form item)
    {
        foreach (var error in item.errors)
            if (inputError(item, error.field) != "") return inputError(item, error.field);
        if (item == adult && choice(item) == "notSpecified") return "Choose Yes or No.";
        if (!item.agreement.isOn || (item.assentAgreement != null && !item.assentAgreement.isOn))
            return "Complete the required consent confirmations.";
        return "";
    }

    private void show(GameObject panel)
    {
        if (transitioning || (account != null && account.busy)) return;
        openingPanel.SetActive(panel == openingPanel);
        foreach (var item in new[] { parent, adult })
        {
            item.panel.SetActive(panel == item.panel);
            if (panel == item.panel)
            {
                Canvas.ForceUpdateCanvases();
                item.scroll.verticalNormalizedPosition = 1f;
            }
        }
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        refresh();
    }

    public void showOpening() { show(openingPanel); }
    public void showParent() { show(parent.panel); }
    public void showAdult() { show(adult.panel); }
    public void continueParent()
    {
        if (canInteract && formError(parent) == "") finish("childAndParentAgreed");
    }
    public void continueAdult()
    {
        if (canInteract && formError(adult) == "") finish("adultAgreed");
    }
    public void decline() { if (canInteract) finish("declined"); }

    private static string choice(form value) => value.followUpYes.isOn ? "yes" : value.followUpNo.isOn ? "no" : "notSpecified";
    private static string text(TMP_InputField field) => field.text.Trim();

    private consentSubmission submission(string decision)
    {
        var value = new consentSubmission { decision = decision };
        // Declining never transmits partially typed names, contact details or signatures.
        if (decision == "adultAgreed")
        {
            value.adultAgreement = adult.agreement.isOn;
            value.participantName = text(adult.nameFields[0]);
            value.consentDate = text(adult.dateFields[0]);
            value.futureStudies = adult.futureStudies.isOn;
            value.reminders = choice(adult);
            if (value.reminders == "yes") value.reminderPhone = text(adult.contactField);
        }
        else if (decision == "childAndParentAgreed")
        {
            value.parentAgreement = parent.agreement.isOn;
            value.childAgreement = parent.assentAgreement.isOn;
            value.childName = text(parent.nameFields[0]);
            value.guardianName = text(parent.nameFields[1]);
            value.guardianAssentName = text(parent.nameFields[2]);
            value.guardianSignature = text(parent.signatureFields[0]);
            value.guardianAssentSignature = text(parent.signatureFields[1]);
            value.consentDate = text(parent.dateFields[0]);
            value.assentDate = text(parent.dateFields[1]);
            value.futureStudies = parent.futureStudies.isOn;
            value.followUp = choice(parent);
            if (value.followUp == "yes") value.followUpContact = text(parent.contactField);
        }
        return value;
    }

    private void finish(string status)
    {
        if (!canInteract) return;
        var value = submission(status);
        string error = value.validationError();
        if (error != "") { account.setMessage(error); return; }

        string fingerprint = JsonUtility.ToJson(value);
        if (fingerprint != pendingFingerprint)
        {
            pendingFingerprint = fingerprint;
            pendingRequestId = Guid.NewGuid().ToString();
        }
        value.requestId = pendingRequestId;
        transitioning = true;
        refresh();
        account.saveConsent(value, ok => {
            if (this == null) return;
            transitioning = false;
            if (ok)
            {
                foreach (var field in GetComponentsInChildren<TMP_InputField>(true)) field.SetTextWithoutNotify("");
                pendingFingerprint = pendingRequestId = null;
                Time.timeScale = 1f;
                account.enterPlay();
            }
            else refresh();
        });
    }
}
