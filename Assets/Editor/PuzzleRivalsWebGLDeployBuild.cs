using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class PuzzleRivalsWebGLDeployBuild
{
    public static void Build()
    {
        // Use relative path for CI/CD compatibility (Linux runners cannot access Windows paths)
        string output = Path.Combine(Application.dataPath, "..", "WebGL-Deploy-Staging");
        Directory.CreateDirectory(output);
        var scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled && File.Exists(s.path))
            .Select(s => s.path)
            .ToArray();

        if (scenes.Length == 0)
            throw new Exception("No enabled scenes found in EditorBuildSettings.");

        // Set compression to Disabled for GitHub Pages compatibility
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        // Set exception support - use what's saved in Player Settings (explicitly thrown exceptions only)
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        
        Debug.Log("PR_WEBGL_BUILD_START scenes=" + scenes.Length + " output=" + output);
        Debug.Log("PR_WEBGL_BUILD_UNITY=" + Application.unityVersion);
        Debug.Log("PR_WEBGL_BUILD_COMPRESSION=" + PlayerSettings.WebGL.compressionFormat);

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(output, "PuzzleRivals-WebGL"),
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        BuildReport report = UnityEditor.BuildPipeline.BuildPlayer(options);
        Debug.Log("PR_WEBGL_BUILD_RESULT=" + report.summary.result);
        Debug.Log("PR_WEBGL_BUILD_ERRORS=" + report.summary.totalErrors);
        Debug.Log("PR_WEBGL_BUILD_WARNINGS=" + report.summary.totalWarnings);
        Debug.Log("PR_WEBGL_BUILD_SIZE=" + report.summary.totalSize);
        if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors > 0)
            throw new Exception("WebGL build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
    }
}