using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShortsLab.Editor
{
    /// <summary>
    /// Builds the WebGL demo for the blog.
    /// -executeMethod ShortsLab.Editor.WebGLBuild.Run -out [output folder]
    /// Compression is off because GitHub Pages doesn't send a Content-Encoding header for .br/.gz files.
    /// </summary>
    public static class WebGLBuild
    {
        public static void Run()
        {
            int code = 0;
            try
            {
                string outDir = Arg("-out") ?? "../../blog/public/demos/shortslab";

                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
                PlayerSettings.WebGL.nameFilesAsHashes = false;
                PlayerSettings.WebGL.dataCaching = false;
                PlayerSettings.WebGL.template = "PROJECT:Lab";
                PlayerSettings.stripEngineCode = true;
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.High);
                PlayerSettings.SplashScreen.show = false;

                var options = new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                var sum = report.summary;
                Debug.Log($"[ShortsLab] WebGL build {sum.result}: {sum.totalSize / 1024} KB, {sum.totalTime.TotalSeconds:F0}s → {outDir}");
                if (sum.result != BuildResult.Succeeded) code = 1;
            }
            catch (Exception e) { Debug.LogError(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
