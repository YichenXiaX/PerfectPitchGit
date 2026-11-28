using System;
using System.Collections;
using Newtonsoft.Json.Linq;

public partial class cloudAccount
{
    [Serializable] public class instructionRecord
    {
        public int schemaVersion;
        public string group, assignedAt, introSeenAt;
    }

    public instructionRecord instructions { get; private set; } = new instructionRecord();
    public bool instructionsReady => instructions.schemaVersion == 1 && studyInstructions.validGroup(instructions.group);
    public bool instructionIntroSeen => instructionsReady && !string.IsNullOrEmpty(instructions.introSeenAt);
    public int activeInstructionReminderInterval { get; private set; } = 1;

    public void prepareInstructions(Action<bool> done) { requestInstructions(false, done); }
    public void acknowledgeInstructions(Action<bool> done) { requestInstructions(true, done); }

    private void requestInstructions(bool acknowledge, Action<bool> done)
    {
        if (!signedIn || !consentComplete || busy) { done(false); return; }
        if (acknowledge ? instructionIntroSeen : instructionsReady) { done(true); return; }
        StartCoroutine(instructionsRoutine(acknowledge, done));
    }

    private IEnumerator instructionsRoutine(bool acknowledge, Action<bool> done)
    {
        busy = true;
        setMessage(acknowledge ? "Saving instruction confirmation..." : "Loading your instructions...");
        response result = null;
        yield return api("instructions", acknowledge ? "PUT" : "GET", null, r => result = r);
        var confirmation = result.ok ? parse<instructionRecord>(result.body) : null;
        bool saved = confirmation != null && confirmation.schemaVersion == 1 && studyInstructions.validGroup(confirmation.group) &&
            (!acknowledge || !string.IsNullOrEmpty(confirmation.introSeenAt));
        if (saved) instructions = confirmation;
        setMessage(saved ? "" : "Your instructions could not be confirmed. Check your connection and retry. If this continues, contact the game administrator.");
        busy = false;
        notify();
        done(saved);
    }

    private IEnumerator firebaseInstructions(bool acknowledge, Action<response> done)
    {
        string path = playerPath + "/study/instructions";
        response result = null;
        yield return readDocument(path, r => result = r);
        if (result.status == 404)
        {
            // Independent of Unity's gameplay random stream. Only the first
            // successful create wins, including simultaneous logins on two devices.
            string group = (Guid.NewGuid().ToByteArray()[0] & 1) == 0 ? "intuitive" : "deliberate";
            var first = new JObject { { "schemaVersion", 1 }, { "group", group }, { "introSeenAt", null } };
            response created = null;
            yield return commitDocuments(new JArray(documentWrite(path, first, true, null, false, "assignedAt")), r => created = r);
            yield return readDocument(path, r => result = r);
            if (!result.ok) { done(created.ok ? result : created); yield break; }
        }
        if (!result.ok) { done(result); yield break; }

        if (acknowledge && string.IsNullOrEmpty((string)documentFields(result)["introSeenAt"]))
        {
            response updated = null;
            yield return commitDocuments(new JArray(documentWrite(path, new JObject { { "group", documentFields(result)["group"] } }, false,
                (string)jsonObject(result.body)["updateTime"], true, "introSeenAt")), r => updated = r);
            // Read back after a retry or conflict: another tab may already have acknowledged it.
            yield return readDocument(path, r => result = r);
            if (!result.ok || string.IsNullOrEmpty((string)documentFields(result)["introSeenAt"]))
            { done(updated.ok ? result : updated); yield break; }
        }
        done(storeSuccess(documentFields(result)));
    }
}
