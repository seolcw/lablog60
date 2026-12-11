using System;
using System.Collections.Generic;
using System.Linq;

namespace ShortsLab
{
    /// <summary>
    /// The demo scene for one short. Each episode adds one subclass under Scenarios/{Topic}/.
    ///
    /// Rules
    /// - Tick is always called at a fixed step (1/60 s). Don't use real time, Time.deltaTime, the physics engine, or UnityEngine.Random.
    ///   That way every recording produces the same video, and the web demo matches the recording.
    /// - If you need randomness, use System.Random with a fixed seed.
    /// - The first entry in Variants is "before"; the rest are "after" (so several values can be compared).
    /// </summary>
    public abstract class Scenario
    {
        protected LabContext Ctx { get; private set; }
        public string Variant { get; private set; }

        /// <summary>Short ASCII id used on the command line and in folder names (e.g. hitstop).</summary>
        public abstract string Id { get; }

        public abstract string[] Variants { get; }

        public virtual float DurationSeconds => 5f;

        /// <summary>Upscale factor. Larger means bigger pixels and less room on screen. Must satisfy LabConst.IsValidScale.</summary>
        public virtual int PixelScale => 12;

        /// <summary>
        /// True for an HD-2D stage: a perspective camera at full resolution with lights, shadows and a post chain
        /// (depth of field, bloom, fog). The scenario places Ctx.Camera itself and tunes Ctx.Look.
        /// </summary>
        public virtual bool Stage3D => false;

        public void Init(LabContext ctx, string variant)
        {
            Ctx = ctx;
            Variant = variant;
            Setup();
        }

        /// <summary>Create objects. Variant and Ctx.Params determine the tuning values.</summary>
        protected abstract void Setup();

        /// <summary>Input script for recording.</summary>
        public virtual void BuildScript(ScriptedInput script) { }

        /// <summary>Advance one fixed frame.</summary>
        public abstract void Tick(float dt);

        /// <summary>Apply logic state to sprite positions and appearance.</summary>
        public virtual void SyncVisuals() { }

        /// <summary>Debug overlays such as hitboxes.</summary>
        public virtual void DrawDebug(DebugDraw d) { }

        /// <summary>Flat shapes drawn over the finished image, in output pixels (origin bottom-left). 3D stages only.</summary>
        public virtual void DrawHud(DebugDraw d) { }
    }

    /// <summary>Finds Scenario subclasses automatically and creates them by id.</summary>
    public static class ScenarioRegistry
    {
        static Dictionary<string, Type> map;

        static Dictionary<string, Type> Map
        {
            get
            {
                if (map != null) return map;
                map = new Dictionary<string, Type>();
                var types = typeof(Scenario).Assembly.GetTypes()
                    .Where(t => !t.IsAbstract && typeof(Scenario).IsAssignableFrom(t));
                foreach (var t in types)
                {
                    var s = (Scenario)Activator.CreateInstance(t);
                    map[s.Id] = t;
                }
                return map;
            }
        }

        public static IEnumerable<string> Ids => Map.Keys.OrderBy(k => k);

        public static Scenario Create(string id)
        {
            if (!Map.TryGetValue(id, out var t))
                throw new ArgumentException($"Scenario '{id}' not found. Available: {string.Join(", ", Ids)}");
            return (Scenario)Activator.CreateInstance(t);
        }
    }
}
