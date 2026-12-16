using System.Collections.Generic;
using UnityEngine;

namespace ShortsLab
{
    /// <summary>3x5 block letters for HUD labels and counters drawn with DebugDraw (capitals, digits, a few signs).</summary>
    public static class HudFont
    {
        static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            { 'A', "010101111101101" }, { 'B', "110101110101110" }, { 'C', "011100100100011" },
            { 'D', "110101101101110" }, { 'E', "111100110100111" }, { 'F', "111100110100100" },
            { 'G', "011100101101011" }, { 'H', "101101111101101" }, { 'I', "111010010010111" },
            { 'J', "001001001101111" }, { 'K', "101101110101101" }, { 'L', "100100100100111" },
            { 'M', "101111111101101" }, { 'N', "110101101101101" }, { 'O', "111101101101111" },
            { 'P', "111101111100100" }, { 'Q', "111101101111001" }, { 'R', "110101110101101" },
            { 'S', "011100010001110" }, { 'T', "111010010010010" }, { 'U', "101101101101111" },
            { 'V', "101101101101010" }, { 'W', "101101111111101" }, { 'X', "101101010101101" },
            { 'Y', "101101010010010" }, { 'Z', "111001010100111" },
            { '0', "111101101101111" }, { '1', "010110010010111" }, { '2', "111001111100111" },
            { '3', "111001111001111" }, { '4', "101101111001001" }, { '5', "111100111001111" },
            { '6', "111100111101111" }, { '7', "111001001001001" }, { '8', "111101111101111" },
            { '9', "111101111001111" }, { ',', "000000000010100" }, { '/', "001001010100100" },
            { '*', "000101010101000" }, { '-', "000000111000000" }, { '+', "000010111010000" }, { '=', "000111000111000" },
            { '?', "111001011000010" }, { '%', "101001010100101" }, { ':', "000010000010000" }, { '.', "000000000000010" },
        };

        /// <summary>Width of a string in output pixels at `px` pixels per block.</summary>
        public static float Width(string text, float px)
        {
            float w = -px;
            foreach (char ch in text) w += ch == ',' ? px * 3f : px * 4f;
            return w;
        }

        /// <summary>Draws text with its bottom-left corner at (x, y).</summary>
        public static void Draw(DebugDraw d, string text, float x, float y, float px, Color color)
        {
            foreach (char ch in text)
            {
                if (Glyphs.TryGetValue(ch, out var bits))
                    for (int r = 0; r < 5; r++)
                        for (int c = 0; c < 3; c++)
                            if (bits[r * 3 + c] == '1')
                                d.Fill(new Rect(x + c * px, y + (4 - r) * px, px, px), color);
                x += ch == ',' ? px * 3f : px * 4f; // a comma sits closer to its digits
            }
        }
    }
}
