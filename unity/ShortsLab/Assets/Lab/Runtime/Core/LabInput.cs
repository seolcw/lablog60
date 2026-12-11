using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    public enum LabButton { Left, Right, Up, Down, Jump, Attack }

    /// <summary>
    /// Per-frame input state. Scenarios read only this, never the real keyboard,
    /// so recording (scripted input) and the web demo (keyboard input) run the same code.
    /// </summary>
    public sealed class LabInput
    {
        static readonly int Count = Enum.GetValues(typeof(LabButton)).Length;
        readonly bool[] held = new bool[Count];
        readonly bool[] prev = new bool[Count];

        public bool Held(LabButton b) => held[(int)b];
        public bool Pressed(LabButton b) => held[(int)b] && !prev[(int)b];
        public bool Released(LabButton b) => !held[(int)b] && prev[(int)b];

        public void BeginFrame(Func<LabButton, bool> source)
        {
            for (int i = 0; i < Count; i++)
            {
                prev[i] = held[i];
                held[i] = source((LabButton)i);
            }
        }
    }

    /// <summary>
    /// Input script for recording, written as "hold right from t0 to t1", "attack at t".
    /// </summary>
    public sealed class ScriptedInput
    {
        struct Span
        {
            public LabButton Button;
            public int From; // inclusive
            public int To;   // exclusive
        }

        readonly List<Span> spans = new List<Span>();

        public ScriptedInput Hold(LabButton b, float fromSec, float toSec)
        {
            spans.Add(new Span { Button = b, From = ToFrame(fromSec), To = ToFrame(toSec) });
            return this;
        }

        public ScriptedInput Tap(LabButton b, float atSec, int frames = 3)
        {
            int f = ToFrame(atSec);
            spans.Add(new Span { Button = b, From = f, To = f + frames });
            return this;
        }

        public bool IsHeld(int frame, LabButton b)
        {
            foreach (var s in spans)
            {
                if (s.Button == b && frame >= s.From && frame < s.To) return true;
            }
            return false;
        }

        static int ToFrame(float sec) => Mathf.RoundToInt(sec * LabConst.Fps);
    }

    /// <summary>Keyboard mapping for the web demo and editor play mode (legacy Input Manager).</summary>
    public static class LabKeyboard
    {
        public static bool Get(LabButton b)
        {
            switch (b)
            {
                case LabButton.Left: return Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
                case LabButton.Right: return Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
                case LabButton.Up: return Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
                case LabButton.Down: return Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
                case LabButton.Jump: return Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.X) || Input.GetKey(KeyCode.K);
                case LabButton.Attack: return Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.J);
                default: return false;
            }
        }
    }
}
