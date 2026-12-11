using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShortsLab.Editor
{
    /// <summary>
    /// Command-line recording entry point, invoked by tools/record.ps1.
    ///
    /// Unity.exe -batchmode -projectPath ... -executeMethod ShortsLab.Editor.BatchRecord.Run
    ///   -scenario hitstop -variants before,after -out D:\AI_Auto\recordings\hitstop [-param hitstop=12] [-param debug=0]
    ///
    /// Writes out\{variant}\00000.png ... for each variant. -label overrides the folder name (for recording the same variant several times with different values).
    /// </summary>
    public static class BatchRecord
    {
        public static void Run()
        {
            int code = 0;
            try
            {
                var args = Environment.GetCommandLineArgs();
                string scenario = Arg(args, "-scenario") ?? throw new ArgumentException("-scenario is required");
                string outRoot = Arg(args, "-out") ?? throw new ArgumentException("-out is required");
                string variantsArg = Arg(args, "-variants");
                string label = Arg(args, "-label");
                var parameters = LabParams.Parse(AllArgs(args, "-param"));

                // Record in an empty scene so objects from other scenes don't end up in the frames.
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                string[] variants = string.IsNullOrEmpty(variantsArg)
                    ? ScenarioRegistry.Create(scenario).Variants
                    : variantsArg.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

                foreach (var v in variants)
                {
                    string dir = Path.Combine(outRoot, label != null ? $"{v}_{label}" : v, "frames");
                    var t0 = DateTime.Now;
                    int frames = LabRecorder.Record(scenario, v, parameters, dir);
                    Debug.Log($"[ShortsLab] Recording done: {scenario}/{v} {frames} frames → {dir} ({(DateTime.Now - t0).TotalSeconds:F1}s, params: {parameters})");
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[ShortsLab] Recording failed: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static IEnumerable<string> AllArgs(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) yield return args[i + 1];
        }
    }
}
