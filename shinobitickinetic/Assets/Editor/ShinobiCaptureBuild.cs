using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the standalone player the smoke test runs in.
///
/// Batch mode cannot enter play mode, so the project is verified by building a player and
/// letting <see cref="ShinobiSelfTest"/> run inside it:
///   Unity.exe -batchmode -quit -projectPath &lt;project&gt; -executeMethod ShinobiCaptureBuild.Build
/// </summary>
public static class ShinobiCaptureBuild
{
    [MenuItem("Tools/Shinobi/Build Test Player")]
    public static void Build()
    {
        var scenes = new System.Collections.Generic.List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            if (scene.enabled) scenes.Add(scene.path);

        string output = Path.Combine(Directory.GetCurrentDirectory(), "Build", "ShinobiTest.exe");
        string folder = Path.GetDirectoryName(output);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log($"[CaptureBuild] {summary.result} -> {output} (errors {summary.totalErrors}, size {summary.totalSize} bytes)");

        EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
