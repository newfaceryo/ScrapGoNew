using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private static Color32 Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        private static readonly Color Background = Ink(0x0B111B), Surface = Ink(0x161F2D),
            Raised = Ink(0x233044), Muted = Ink(0x111927), Border = Ink(0x303F54),
            Paper = Ink(0xF1F5FC), Dim = Ink(0x9BACBF), Mint = Ink(0x68EDCB),
            Coral = Ink(0xFF8578), Blue = Ink(0x76B6FF), Gold = Ink(0xFFD27D);
        private bool Button(float x, float y, float w, float h, string text, bool available,
            bool primary = false, bool selected = false, bool modal = false, int size = 18)
        {
            bool enabled = available && ((!help && !lobby) || modal);
            var r = new Rect(x, y, w, h);
            bool hover = enabled && r.Contains(pointer);
            bool click = enabled && Hit(r);
            Color bg = !available ? Muted : primary ? (hover ? Paper : Mint) :
                selected ? Ink(0x16483F) : hover ? Border : Raised;
            Color fg = !available ? Dim : primary ? Background : selected ? Mint : Paper;
            Box(x, y, w, h, bg, 7);
            Label(x + 2, y, w - 4, h, text, size, fg, true, TextAnchor.MiddleCenter);
            return click;
        }

        private static Color Hue(char c) => c == 'R' ? Coral : c == 'G' ? Mint : Blue;
        private static string HueName(char c) => c == 'R' ? "红" : c == 'G' ? "绿" : "蓝";

        private void Mark(float x, float y, char color, Color ink)
        {
            if (color == 'R')
            {
                Slash(x - 14, y - 12, 8, 26, 33, ink);
                Slash(x - 4, y - 19, 8, 38, 33, ink);
                Slash(x + 6, y - 14, 8, 26, 33, ink);
            }
            else if (color == 'B')
            {
                Slash(x - 14, y - 14, 28, 28, 45, ink);
                Slash(x - 7, y - 7, 14, 14, 45, Background);
            }
            else
            {
                for (int i = -1; i <= 1; i++)
                {
                    Slash(x - 16, y - 3 + 10 * i, 18, 6, -28, ink);
                    Slash(x - 2, y - 3 + 10 * i, 18, 6, 28, ink);
                }
            }
        }
    }
}
