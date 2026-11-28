using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;

public static class consentIntegrationSetup
{
    public static string apply()
    {
        if(Application.isPlaying)throw new System.InvalidOperationException("Stop Play first.");
        var loaded=UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/Scenes/researchConsent.unity");
        if(loaded.IsValid() && loaded.isLoaded)throw new System.InvalidOperationException("Save and close the consent scene before applying setup; open scenes are left untouched.");
        var original=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/researchConsent.unity",OpenSceneMode.Additive);
        try {
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            researchConsentSceneBuilder.apply();
        } finally {EditorSceneManager.CloseScene(scene,true);UnityEngine.SceneManagement.SceneManager.SetActiveScene(original);}
        var scenes=EditorBuildSettings.scenes.ToList();
        var consent=scenes.Find(s=>s.path=="Assets/Scenes/researchConsent.unity");
        if(consent==null)scenes.Add(new EditorBuildSettingsScene("Assets/Scenes/researchConsent.unity",true));else consent.enabled=true;
        EditorBuildSettings.scenes=scenes.ToArray();
        return "Bound existing form fields and enabled consent; gameplay scenes unchanged.";
    }
}
