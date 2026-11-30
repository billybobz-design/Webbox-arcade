using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class TrainingVerificationTemp
{
    private const string Scene = "Assets/Scenes/SampleScene.unity";
    private const string Result = "/private/tmp/webbox-smoke-result";

    static TrainingVerificationTemp()
    {
        if (Environment.GetEnvironmentVariable("WEBBOX_RUN_SMOKE") == "1")
            EditorApplication.update += ObserveSmoke;
    }

    public static void StartSmoke()
    {
        if (File.Exists(Result))
            File.Delete(Result);
        EditorSceneManager.OpenScene(Scene);
        EditorApplication.EnterPlaymode();
    }

    private static void ObserveSmoke()
    {
        if (!File.Exists(Result))
            return;
        EditorApplication.Exit(File.ReadAllText(Result) == "PASS" ? 0 : 1);
    }

    public static void BuildWeb()
    {
        var previous = PlayerSettings.WebGL.compressionFormat;
        try
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, "Builds/Web", BuildTarget.WebGL, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Web build {report.summary.result}, {report.summary.totalErrors} error(s).");
            Debug.Log($"WEBBOX_WEB_BUILD_PASS bytes={report.summary.totalSize}");
        }
        finally
        {
            PlayerSettings.WebGL.compressionFormat = previous;
        }
    }
}
