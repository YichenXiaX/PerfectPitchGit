using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor-only wiring. Never replaces a dirty scene or restyles a UI component.
public static class chargingBeamSetup
{
    public static string run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before wiring assets.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save the open scene before wiring the beam.");
        }

        const string prefabPath = "Assets/Prefabs/chargingBeam.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<chargingBeam>(prefabPath);
        if (prefab == null)
        {
            const string materialPath = "Assets/Prefabs/chargingBeam.mat";
            var material = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(material, materialPath);
            var root = new GameObject("chargingBeam");
            try
            {
                var beam = root.AddComponent<chargingBeam>();
                beam.glow = line(root.transform, material, "glow", new Color(.1f, .65f, 1f, .3f), 9);
                beam.core = line(root.transform, material, "core", new Color(.7f, .95f, 1f, .95f), 10);
                prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath).GetComponent<chargingBeam>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        foreach (string path in new[] { "Assets/Scenes/SampleScene.unity", "Assets/Scenes/flightTraining.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool alreadyOpen = scene.IsValid() && scene.isLoaded;
            if (!alreadyOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    string source = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
                    bool oldMissingBullet = PrefabUtility.GetPrefabInstanceStatus(root) == PrefabInstanceStatus.MissingAsset &&
                        root.name.Contains("4f7c07791b7b3ce438d7332db95b55db");
                    if (oldMissingBullet || source == "Assets/Prefabs/Bullet.prefab" || source == "Assets/Prefabs/FailedPredictionBullet.prefab")
                        UnityEngine.Object.DestroyImmediate(root);
                }
                var player = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<playerController>(true)).Single();
                player.chargingBeamPrefab = prefab;
                EditorUtility.SetDirty(player);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // The old moving projectiles are no longer referenced by either controller.
        AssetDatabase.DeleteAsset("Assets/Prefabs/Bullet.prefab");
        AssetDatabase.DeleteAsset("Assets/Prefabs/FailedPredictionBullet.prefab");
        AssetDatabase.SaveAssets();
        return "Charging beam wired in SampleScene and flightTraining.";
    }

    private static LineRenderer line(Transform root, Material material, string name, Color color, int order)
    {
        var child = new GameObject(name);
        child.transform.SetParent(root, false);
        var renderer = child.AddComponent<LineRenderer>();
        renderer.sharedMaterial = material;
        renderer.useWorldSpace = true;
        renderer.positionCount = 2;
        renderer.startColor = color;
        renderer.endColor = color;
        renderer.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, .65f);
        renderer.numCapVertices = 4;
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }
}
