using System;
using System.Globalization;
using System.Text.RegularExpressions;

// Identifying consent details stay in the account's consent receipt, never in trials.
[Serializable]
public class consentSubmission
{
    public string requestId;
    public string formVersion = researchConsentState.formVersion;
    public string decision;
    public bool adultAgreement, childAgreement, parentAgreement, futureStudies;
    public string participantName = "", childName = "", guardianName = "", guardianAssentName = "";
    public string guardianSignature = "", guardianAssentSignature = "";
    public string consentDate = "", assentDate = "";
    public string reminders = "notSpecified", reminderPhone = "";
    public string followUp = "notSpecified", followUpContact = "";

    public static bool validName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 254) return false;
        foreach (char character in value)
            if (char.IsControl(character)) return false;
        return true;
    }

    public static bool validPhone(string value)
    {
        return validName(value) && Regex.IsMatch(value, @"^[+() .-]*([0-9][+() .-]*){7,15}$");
    }

    public static bool validContact(string value, bool emailOnly)
    {
        return accountAuthPolicy.validEmail(value) || (!emailOnly && validPhone(value));
    }

    public static bool validDate(string value)
    {
        return DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) && date.Year >= 2000 && date.Year <= 2099;
    }

    public static bool validSignature(string value, string printedName)
    {
        return validName(value) && string.Equals(value.Trim(), printedName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public string validationError()
    {
        if (decision == "declined") return "";
        if (!validDate(consentDate)) return "Enter a valid consent date as YYYY-MM-DD.";

        if (decision == "adultAgreed")
        {
            if (!adultAgreement) return "Select the participation agreement to consent.";
            if (!validName(participantName)) return "Enter your full name before consenting.";
            if (reminders != "yes" && reminders != "no") return "Choose Yes or No for daily reminders.";
            if (reminders == "yes" && !validPhone(reminderPhone))
                return "Enter a valid preferred phone number for reminders, or select No.";
        }
        else if (decision == "childAndParentAgreed")
        {
            if (!parentAgreement || !childAgreement) return "Complete both the parental permission and child assent confirmations.";
            if (!validName(childName) || !validName(guardianName) || !validName(guardianAssentName))
                return "Enter the child's name and the parent/guardian's name in both signature blocks.";
            if (!validSignature(guardianSignature, guardianName) || !validSignature(guardianAssentSignature, guardianAssentName))
                return "Type the parent/guardian's full name as the signature in each signature block.";
            if (!validDate(assentDate)) return "Enter a valid child assent date as YYYY-MM-DD.";
            if (followUp != "yes" && followUp != "no" && followUp != "notSpecified") return "Choose a valid follow-up option.";
            if (followUp == "yes" && !validContact(followUpContact, false))
                return "Enter a valid preferred email or phone number for follow-up, or select No.";
        }
        else return "Choose a consent response before continuing.";
        return "";
    }
}
