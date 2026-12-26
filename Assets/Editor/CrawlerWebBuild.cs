using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class CrawlerWebBuild
{
    const string Pending = "Crawler.WebBuild.Pending";
    const string Output = "Builds/OC-Crawler-Web";

    [MenuItem("Tools/OC Crawler/Build Web %#&b")]
    public static void Build() => BuildWeb(false);

    [MenuItem("Tools/OC Crawler/Build and Run Web %#&r")]
    public static void BuildAndRun() => BuildWeb(true);

    static void BuildWeb(bool preview)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL,BuildTarget.WebGL))
            throw new InvalidOperationException("Install WebGL Build Support first.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
        {
            SessionState.SetBool(Pending,true);
            SessionState.SetBool(Pending+".Preview",preview);
            if (!EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.WebGL,BuildTarget.WebGL))
            {
                SessionState.EraseBool(Pending);
                Debug.LogError("Unable to switch to WebGL.");
            }
            return;
        }
        SessionState.EraseBool(Pending);
        PlayerSettings.WebGL.template = "PROJECT:Crawler";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        AssetDatabase.SaveAssets();
        var scenes = EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray();
        if (scenes.FirstOrDefault()!="Assets/Scenes/MainMenu.unity")
            throw new InvalidOperationException("MainMenu must be first in the build.");
        Directory.CreateDirectory(Output);
        var options=preview ? BuildOptions.AutoRunPlayer : BuildOptions.None;
        var report=BuildPipeline.BuildPlayer(scenes,Output,BuildTarget.WebGL,options);
        Debug.Log($"Crawler Web: {report.summary.result} ({report.summary.totalErrors} errors) {Output}");
    }

    [InitializeOnLoadMethod]
    static void Resume()
    {
        if (SessionState.GetBool(Pending,false) && EditorUserBuildSettings.activeBuildTarget==BuildTarget.WebGL)
            EditorApplication.delayCall+=()=>BuildWeb(SessionState.GetBool(Pending+".Preview",false));
    }
}
