using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FieldBuild
{
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var probe = new GameObject("Player").AddComponent<FieldPlayer>();
        probe.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PoseLoopback.Prefab);
        if (!AssetDatabase.IsValidFolder("Assets/Fixtures"))
            AssetDatabase.CreateFolder("Assets", "Fixtures");
        const string path = "Assets/Fixtures/FieldPlayer.unity";
        if (!probe.prefab || !EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException(path);
        var report = BuildPipeline.BuildPlayer(new[] { path }, "Logs/FieldPlayer/Probe.exe",
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log($"ANDC Build {report.summary.result} {PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone)}");
        if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Player build failed");
    }
}
