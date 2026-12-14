using System;
using System.IO;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// A single run of one scenario. Creates the objects, camera, and renderer; Dispose cleans all of them up.
    /// Used by both the web demo (LabRunner) and recording (LabRecorder).
    /// </summary>
    public sealed class LabSession : IDisposable
    {
        public readonly Scenario Scenario;
        public readonly LabContext Ctx;
        public readonly LabRenderer Renderer;
        public readonly ScriptedInput Script = new ScriptedInput();
        public readonly string Variant;
        public bool ShowDebug;

        readonly GameObject root;
        readonly GameObject cameraObject;
        readonly DebugDraw overlay = new DebugDraw();

        public LabSession(string scenarioId, string variant, LabParams parameters)
        {
            Scenario = ScenarioRegistry.Create(scenarioId);
            Variant = string.IsNullOrEmpty(variant) ? Scenario.Variants[0] : variant;
            if (Array.IndexOf(Scenario.Variants, Variant) < 0)
                throw new ArgumentException($"'{scenarioId}' has no variant '{Variant}'. Available: {string.Join(", ", Scenario.Variants)}");

            parameters = parameters ?? new LabParams();
            int scale = parameters.GetInt("scale", Scenario.PixelScale);
            if (!LabConst.IsValidScale(scale))
                throw new ArgumentException($"Scale {scale} does not divide 1080 and 1920 evenly");

            root = new GameObject($"Lab_{scenarioId}_{Variant}");
            cameraObject = new GameObject("LabCamera");
            cameraObject.transform.SetParent(root.transform, false);
            var cam = cameraObject.AddComponent<Camera>();
            Renderer = new LabRenderer(cam, scale, Scenario.Stage3D);

            Ctx = new LabContext(root.transform, parameters, scale) { Camera = cam, Look = Renderer.Look };
            ShowDebug = parameters.GetBool("debug", true);

            Scenario.Init(Ctx, Variant);
            Scenario.BuildScript(Script);
        }

        public int Frame => Ctx.Frame;
        public int TotalFrames => Mathf.CeilToInt(Scenario.DurationSeconds * LabConst.Fps);
        public bool Finished => Ctx.Frame >= TotalFrames;

        public void Step(Func<LabButton, bool> inputSource)
        {
            Ctx.Input.BeginFrame(inputSource);
            Scenario.Tick(LabConst.Dt);
            Ctx.Frame++;
        }

        public void StepScripted()
        {
            int f = Ctx.Frame;
            Step(b => Script.IsHeld(f, b));
        }

        public void Render()
        {
            Ctx.ShowDebug = ShowDebug;
            Scenario.SyncVisuals();
            overlay.Clear();
            if (Scenario.Stage3D) Scenario.DrawHud(overlay);
            else if (ShowDebug) Scenario.DrawDebug(overlay);
            Renderer.Render(Ctx.CameraCenter + Ctx.CameraOffset, Ctx.Background, overlay);
        }

        public void Dispose()
        {
            Renderer.Dispose();
            Ctx.DisposeOwned();
            LabUtil.Destroy(root);
        }
    }

    /// <summary>
    /// Runs the scenario to the end with scripted input, saving a PNG per frame.
    /// Time advances 1/60 s per frame regardless of wall-clock time, so a slow PC still produces the same video.
    /// </summary>
    public static class LabRecorder
    {
        public static int Record(string scenarioId, string variant, LabParams parameters, string outDir)
        {
            Directory.CreateDirectory(outDir);
            foreach (var old in Directory.GetFiles(outDir, "*.png")) File.Delete(old);

            using (var session = new LabSession(scenarioId, variant, parameters))
            {
                var tex = new Texture2D(LabConst.OutWidth, LabConst.OutHeight, TextureFormat.RGB24, false);
                try
                {
                    int total = session.TotalFrames;
                    for (int f = 0; f < total; f++)
                    {
                        session.StepScripted();
                        session.Render();

                        var prev = RenderTexture.active;
                        RenderTexture.active = session.Renderer.High;
                        tex.ReadPixels(new Rect(0, 0, LabConst.OutWidth, LabConst.OutHeight), 0, 0, false);
                        RenderTexture.active = prev;

                        File.WriteAllBytes(Path.Combine(outDir, $"{f:D5}.png"), tex.EncodeToPNG());
                    }
                    return total;
                }
                finally
                {
                    LabUtil.Destroy(tex);
                }
            }
        }
    }
}
