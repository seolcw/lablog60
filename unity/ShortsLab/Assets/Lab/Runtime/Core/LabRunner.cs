using UnityEngine;

namespace ShortsLab
{
    /// <summary>
    /// Runner for editor play mode and the WebGL demo.
    /// By default it auto-plays the same input script as the recording; press M to take manual control.
    /// Tab: toggle before/after, R: restart, F1: show hitboxes.
    /// On the web page, ?scenario=hitstop&amp;variant=after in the URL selects the starting scene.
    /// </summary>
    public sealed class LabRunner : MonoBehaviour
    {
        [SerializeField] string scenarioId = "hitstop";
        [SerializeField] bool showDebug = true;

        LabSession session;
        int variantIndex;
        bool manual;
        float accumulator;
        string[] variants;

        bool showHud = true;

        void Start()
        {
            // On the web the page's buttons replace the control hints, so hide the text
            showHud = Application.platform != RuntimePlatform.WebGLPlayer;
            ReadUrlOptions();
            variants = ScenarioRegistry.Create(scenarioId).Variants;
            Restart();
        }

        // ---- Called from the web page via SendMessage("LabRunner", name, string) ----

        public void SetScenario(string id)
        {
            if (!System.Linq.Enumerable.Contains(ScenarioRegistry.Ids, id)) return;
            scenarioId = id;
            variants = ScenarioRegistry.Create(scenarioId).Variants;
            variantIndex = 0;
            Restart();
        }

        public void SetVariant(string variant)
        {
            int i = System.Array.IndexOf(variants, variant);
            if (i < 0) return;
            variantIndex = i;
            Restart();
        }

        public void SetManual(string on)
        {
            manual = on == "1";
            Restart();
        }

        public void SetDebug(string on)
        {
            showDebug = on == "1";
            session.ShowDebug = showDebug;
        }

        public void RestartDemo(string unused) => Restart();

        void ReadUrlOptions()
        {
            string url = Application.absoluteURL;
            int q = string.IsNullOrEmpty(url) ? -1 : url.IndexOf('?');
            if (q < 0) return;
            foreach (var pair in url.Substring(q + 1).Split('&'))
            {
                var kv = pair.Split('=');
                if (kv.Length != 2) continue;
                if (kv[0] == "scenario") scenarioId = kv[1];
                if (kv[0] == "variant") pendingVariant = kv[1];
                if (kv[0] == "debug") showDebug = kv[1] != "0";
                if (kv[0] == "hud") showHud = kv[1] != "0";
            }
        }

        string pendingVariant;

        void Restart()
        {
            session?.Dispose();
            if (pendingVariant != null)
            {
                int i = System.Array.IndexOf(variants, pendingVariant);
                if (i >= 0) variantIndex = i;
                pendingVariant = null;
            }
            session = new LabSession(scenarioId, variants[variantIndex], new LabParams());
            session.ShowDebug = showDebug;
            accumulator = 0f;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                variantIndex = (variantIndex + 1) % variants.Length;
                Restart();
            }
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Input.GetKeyDown(KeyCode.M)) { manual = !manual; Restart(); }
            if (Input.GetKeyDown(KeyCode.F1)) { showDebug = !showDebug; session.ShowDebug = showDebug; }

            accumulator += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            while (accumulator >= LabConst.Dt)
            {
                accumulator -= LabConst.Dt;
                if (manual) session.Step(LabKeyboard.Get);
                else
                {
                    if (session.Finished) Restart();
                    session.StepScripted();
                }
            }
            session.Render();
        }

        void OnGUI()
        {
            if (session == null) return;
            float scale = Mathf.Min(Screen.width / (float)LabConst.OutWidth, Screen.height / (float)LabConst.OutHeight);
            float w = LabConst.OutWidth * scale;
            float h = LabConst.OutHeight * scale;
            GUI.DrawTexture(new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h), session.Renderer.High);

            if (!showHud) return;
            string mode = manual ? "MANUAL (arrows/Z/X)" : "AUTO";
            GUI.Label(new Rect(10, 10, 600, 24), $"{scenarioId} / {session.Variant} / {mode}");
            GUI.Label(new Rect(10, 30, 600, 24), "[Tab] before/after  [R] restart  [M] manual  [F1] hitbox");
        }

        void OnDestroy() => session?.Dispose();
    }
}
