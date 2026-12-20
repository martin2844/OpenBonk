// Experimental build entry point. Copy into Assets/Editor of an assembled,
// isolated OpenBonk workspace. This is not a complete WebGL port.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class OpenBonkWebBuild
{
    public static void Build()
    {
        BuildProfile(false);
    }

    public static void BuildProfile(bool release)
    {
        var project = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
        if (!File.Exists(Path.Combine(project, ".openbonk-workspace.json")))
            throw new BuildFailedException("Use an isolated workspace assembled with OpenBonk's workspace tool.");
        if (UnityEngine.Application.unityVersion != "2023.2.22f1")
            throw new BuildFailedException("This experiment targets Unity 2023.2.22f1.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            throw new BuildFailedException("Launch Unity with -buildTarget WebGL first.");
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            throw new BuildFailedException("Install WebGL Build Support for this editor.");
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0 || scenes.Any(s => !File.Exists(s)))
            throw new BuildFailedException("Reconstructed game scenes and their build order must be configured first.");
        var requestedOutput = Environment.GetEnvironmentVariable("OPENBONK_WEB_OUTPUT");
        if (string.IsNullOrWhiteSpace(requestedOutput) || !Path.IsPathRooted(requestedOutput))
            throw new BuildFailedException("Set OPENBONK_WEB_OUTPUT to a new absolute directory outside the project.");
        var output = Path.GetFullPath(requestedOutput);
        var comparison = Environment.OSVersion.Platform == PlatformID.Win32NT
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (Directory.Exists(output) || File.Exists(output) ||
            output.StartsWith(project + Path.DirectorySeparatorChar, comparison) ||
            project.StartsWith(output.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, comparison) ||
            string.Equals(output, project, comparison))
            throw new BuildFailedException("Output must be new and separate from the source project.");
        var previousCompression = PlayerSettings.WebGL.compressionFormat;
        var previousExceptions = PlayerSettings.WebGL.exceptionSupport;
        var previousScriptsOnly = EditorUserBuildSettings.buildScriptsOnly;
        try
        {
            // Initial localhost tests do not require special compressed-response headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.exceptionSupport = release
                ? WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly
                : WebGLExceptionSupport.FullWithStacktrace;
            EditorUserBuildSettings.buildScriptsOnly = false;
            OpenBonkWebSceneRepair.PreparedGenerators = 0;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = scenes, locationPathName = output,
                target = BuildTarget.WebGL, options = BuildOptions.CleanBuildCache |
                    (release ? BuildOptions.None : BuildOptions.Development)
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Web build failed; inspect the local Unity log.");
            if (OpenBonkWebSceneRepair.PreparedGenerators == 0)
                throw new BuildFailedException("Terrain scene preparation was skipped; this build is not validated.");
            UnityEngine.Debug.Log("Local WebGL build created: " + (release ? "Release" : "Development") +
                ". Verify gameplay and save persistence in the target browser.");
        }
        finally
        {
            PlayerSettings.WebGL.compressionFormat = previousCompression;
            PlayerSettings.WebGL.exceptionSupport = previousExceptions;
            EditorUserBuildSettings.buildScriptsOnly = previousScriptsOnly;
        }
    }
}
