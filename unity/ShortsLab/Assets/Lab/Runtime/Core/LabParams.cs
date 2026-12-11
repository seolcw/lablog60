using System.Collections.Generic;
using System.Globalization;

namespace ShortsLab
{
    /// <summary>
    /// Tuning values passed on the command line when recording (e.g. hitstop=12). Scenarios read them with a default.
    /// </summary>
    public sealed class LabParams
    {
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public static LabParams Parse(IEnumerable<string> pairs)
        {
            var p = new LabParams();
            if (pairs == null) return p;
            foreach (var pair in pairs)
            {
                if (string.IsNullOrWhiteSpace(pair)) continue;
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                p.values[pair.Substring(0, eq).Trim()] = pair.Substring(eq + 1).Trim();
            }
            return p;
        }

        public void Set(string key, string value) => values[key] = value;

        public int GetInt(string key, int fallback) =>
            values.TryGetValue(key, out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

        public float GetFloat(string key, float fallback) =>
            values.TryGetValue(key, out var s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

        public bool GetBool(string key, bool fallback)
        {
            if (!values.TryGetValue(key, out var s)) return fallback;
            return s == "1" || s.ToLowerInvariant() == "true";
        }

        public override string ToString()
        {
            var parts = new List<string>();
            foreach (var kv in values) parts.Add(kv.Key + "=" + kv.Value);
            return string.Join(",", parts);
        }
    }
}
