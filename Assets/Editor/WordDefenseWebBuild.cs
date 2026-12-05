using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class WordDefenseWebBuild : IProcessSceneWithReport, IPostprocessBuildWithReport
{
    const string ScenePath = "Assets/Scenes/TemplateB2.unity";
    public int callbackOrder => 100;

    [MenuItem("Tools/Word Defense/Build Web Game")]
    public static void Build()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            throw new BuildFailedException("Install Web Build Support for the current Unity Editor.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            throw new BuildFailedException("Switch the active build profile to Web first, or launch Unity with -buildTarget WebGL.");
        string previousTemplate = PlayerSettings.WebGL.template;
        bool previousFallback = PlayerSettings.WebGL.decompressionFallback;
        try
        {
            PlayerSettings.WebGL.template = "PROJECT:WordDefense";
            PlayerSettings.WebGL.decompressionFallback = true;
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                target = BuildTarget.WebGL, scenes = new[] {ScenePath},
                locationPathName = Path.GetFullPath("Builds/WordDefense-Web")
            });
            if (result.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Web build failed. See the first error in the Unity Console.");
            Debug.Log("Word Defense browser build: " + result.summary.outputPath);
        }
        finally
        {
            PlayerSettings.WebGL.template = previousTemplate;
            PlayerSettings.WebGL.decompressionFallback = previousFallback;
        }
    }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WebGL || scene.path != ScenePath) return;
        // The browser owns capture. Strip the native capture and annotation components from the build copy.
        foreach (var root in scene.GetRootGameObjects())
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!component) continue;
            string ns = component.GetType().Namespace;
            if (ns != null && ns.StartsWith("Mediapipe.", StringComparison.Ordinal))
                UnityEngine.Object.DestroyImmediate(component);
        }
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL ||
            PlayerSettings.WebGL.template != "PROJECT:WordDefense") return;
        string build = report.summary.outputPath;
        string vendor = Path.GetFullPath("WebSupport/vision");
        foreach (string source in Directory.GetFiles(vendor, "*", SearchOption.AllDirectories))
        {
            string relative = source.Substring(vendor.Length + 1);
            string dest = Path.Combine(build, "vision", relative);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(source, dest, true);
        }
        // Only the hand model is used by this scene. Remove other sample-model files from the export.
        string assets = Path.Combine(build, "StreamingAssets");
        if (!File.Exists(Path.Combine(assets, "hand_landmarker.bytes")))
            throw new BuildFailedException("Missing StreamingAssets/hand_landmarker.bytes");
        foreach (string source in Directory.GetFiles(Application.streamingAssetsPath, "*.bytes"))
        {
            string name = Path.GetFileName(source);
            if (name != "hand_landmarker.bytes") File.Delete(Path.Combine(assets, name));
        }
    }
}
