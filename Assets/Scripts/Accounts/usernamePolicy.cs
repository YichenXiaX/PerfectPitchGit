using System.Text.RegularExpressions;

// Keep this rule in step with the username rule in firestore.rules.
public static class usernamePolicy
{
    public const string requirements = "3–20 characters. Start with a letter; use letters, numbers or underscores. Names are not case-sensitive.";

    public static string key(string value) => (value ?? "").Trim().ToLowerInvariant();

    public static string error(string value)
    {
        value = (value ?? "").Trim();
        if (value.Length == 0) return "Enter a username.";
        return Regex.IsMatch(value, "^[A-Za-z][A-Za-z0-9_]{2,19}$") ? "" :
            "Use 3–20 letters, numbers or underscores, starting with a letter.";
    }
}
