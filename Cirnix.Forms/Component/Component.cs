using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

using static Cirnix.Global.NativeMethods;

namespace Cirnix.Forms
{
    public static class Component
    {
        private const int WM_SETREDRAW = 0x000B;

        private readonly struct ColorSpan
        {
            public readonly int Start;
            public readonly int Length;
            public readonly Color Color;

            public ColorSpan(int start, int length, Color color)
            {
                Start = start;
                Length = length;
                Color = color;
            }
        }

        public static void SetRTBText(ref RichTextBox RTB, string Text, bool IsNew = false, bool IsNegative = false, bool IsMiddleSort = false)
        {
            if (RTB == null)
                return;

            string input = Text ?? string.Empty;
            if (IsNew)
            {
                SetRTBTextDirectRtf(RTB, input, IsNegative, IsMiddleSort);
            }
            else
            {
                AppendRTBTextBatched(RTB, input, IsNegative, IsMiddleSort);
            }
        }

        private static void SetRTBTextDirectRtf(RichTextBox rtb, string text, bool isNegative, bool isMiddleSort)
        {
            if (text.Length == 0)
            {
                rtb.Clear();
                if (isMiddleSort)
                {
                    rtb.SelectAll();
                    rtb.SelectionAlignment = HorizontalAlignment.Center;
                    rtb.DeselectAll();
                }
                rtb.SelectionColor = isNegative ? Color.Black : Color.White;
                return;
            }

            Color defaultColor = isNegative ? Color.Black : Color.White;
            int defaultRgb = defaultColor.ToArgb() & 0x00FFFFFF;

            Dictionary<int, int> colorIndexMap = new Dictionary<int, int>(8);
            colorIndexMap[defaultRgb] = 1;
            StringBuilder colorTable = new StringBuilder(128);
            colorTable.Append(@"{\colortbl;");
            AppendRtfColorEntry(colorTable, defaultColor);

            StringBuilder body = new StringBuilder(text.Length * 2 + 64);
            int currentColorIndex = 1;
            bool endsWithPar = false;

            int len = text.Length;
            for (int i = 0; i < len;)
            {
                char ch = text[i];
                if (ch == '|' && i + 1 < len)
                {
                    char code = text[i + 1];
                    if ((code == 'C' || code == 'c') && i + 10 <= len && TryParseHexArgb(text, i + 2, out int argb))
                    {
                        int rgb = argb & 0x00FFFFFF;
                        if (!colorIndexMap.TryGetValue(rgb, out int colorIdx))
                        {
                            colorIdx = colorIndexMap.Count + 1;
                            colorIndexMap[rgb] = colorIdx;
                            AppendRtfColorEntry(colorTable, Color.FromArgb(argb));
                        }
                        if (colorIdx != currentColorIndex)
                        {
                            body.Append(@"\cf").Append(colorIdx.ToString(CultureInfo.InvariantCulture)).Append(' ');
                            currentColorIndex = colorIdx;
                        }
                        i += 10;
                        continue;
                    }
                    if (code == 'R' || code == 'r')
                    {
                        if (currentColorIndex != 1)
                        {
                            body.Append(@"\cf1 ");
                            currentColorIndex = 1;
                        }
                        i += 2;
                        continue;
                    }
                    if (code == 'n')
                    {
                        body.Append(@"\par ");
                        endsWithPar = true;
                        i += 2;
                        continue;
                    }
                }

                if (ch == '\r')
                {
                    body.Append(@"\par ");
                    endsWithPar = true;
                    i += (i + 1 < len && text[i + 1] == '\n') ? 2 : 1;
                    continue;
                }
                if (ch == '\n')
                {
                    body.Append(@"\par ");
                    endsWithPar = true;
                    i++;
                    continue;
                }

                AppendRtfChar(body, ch);
                endsWithPar = false;
                i++;
            }

            if (endsWithPar)
            {
                // RichEdit omits the final \par immediately preceding the closing '}'.
                body.Append(@"\par ");
            }

            colorTable.Append('}');

            Font font = rtb.Font;
            string safeFontName = GetSafeRtfFontName(font);
            int fontSizeHalfPoints = font != null ? Math.Max(2, (int)Math.Round(font.SizeInPoints * 2.0f)) : 18;

            StringBuilder rtf = new StringBuilder(colorTable.Length + body.Length + 160);
            rtf.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil");
            if (safeFontName.Length > 0)
            {
                rtf.Append(' ');
                AppendRtfEscapedAscii(rtf, safeFontName);
            }
            rtf.Append(@";}}");
            rtf.Append(colorTable);
            rtf.Append(@"\viewkind4\uc1\pard");
            if (isMiddleSort)
                rtf.Append(@"\qc");
            rtf.Append(@"\f0\fs");
            rtf.Append(fontSizeHalfPoints.ToString(CultureInfo.InvariantCulture));
            if (font != null)
            {
                if (font.Bold) rtf.Append(@"\b");
                if (font.Italic) rtf.Append(@"\i");
                if (font.Underline) rtf.Append(@"\ul");
                if (font.Strikeout) rtf.Append(@"\strike");
            }
            rtf.Append(@"\cf1 ");
            rtf.Append(body);
            rtf.Append('}');

            rtb.Rtf = rtf.ToString();
            rtb.SelectionColor = defaultColor;
            rtb.ScrollToCaret();
        }

        private static void AppendRTBTextBatched(RichTextBox rtb, string text, bool isNegative, bool isMiddleSort)
        {
            Color defaultColor = isNegative ? Color.Black : Color.White;
            StringBuilder plain = new StringBuilder(text.Length);
            List<ColorSpan> spans = new List<ColorSpan>();

            bool hasActiveColor = false;
            Color activeColor = defaultColor;
            int activeStart = 0;

            int len = text.Length;
            for (int i = 0; i < len;)
            {
                char ch = text[i];
                if (ch == '|' && i + 1 < len)
                {
                    char code = text[i + 1];
                    if ((code == 'C' || code == 'c') && i + 10 <= len && TryParseHexArgb(text, i + 2, out int argb))
                    {
                        if (hasActiveColor && plain.Length > activeStart)
                            spans.Add(new ColorSpan(activeStart, plain.Length - activeStart, activeColor));

                        activeColor = Color.FromArgb(argb);
                        activeStart = plain.Length;
                        hasActiveColor = true;
                        i += 10;
                        continue;
                    }
                    if (code == 'R' || code == 'r')
                    {
                        if (hasActiveColor && plain.Length > activeStart)
                            spans.Add(new ColorSpan(activeStart, plain.Length - activeStart, activeColor));

                        activeColor = defaultColor;
                        activeStart = plain.Length;
                        hasActiveColor = false;
                        i += 2;
                        continue;
                    }
                    if (code == 'n')
                    {
                        plain.Append('\n');
                        i += 2;
                        continue;
                    }
                }

                if (ch == '\r')
                {
                    plain.Append('\n');
                    i += (i + 1 < len && text[i + 1] == '\n') ? 2 : 1;
                    continue;
                }

                plain.Append(ch);
                i++;
            }

            if (hasActiveColor && plain.Length > activeStart)
                spans.Add(new ColorSpan(activeStart, plain.Length - activeStart, activeColor));

            string plainStr = plain.ToString();
            bool hasHandle = rtb.IsHandleCreated;
            if (hasHandle)
                SendMessage(rtb.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);

            rtb.SuspendLayout();
            try
            {
                int baseOffset = rtb.TextLength;
                rtb.Select(baseOffset, 0);
                if (isMiddleSort)
                    rtb.SelectionAlignment = HorizontalAlignment.Center;
                rtb.SelectionColor = defaultColor;
                rtb.AppendText(plainStr);

                for (int s = 0; s < spans.Count; s++)
                {
                    ColorSpan span = spans[s];
                    if (span.Length <= 0)
                        continue;
                    rtb.Select(baseOffset + span.Start, span.Length);
                    rtb.SelectionColor = span.Color;
                }

                rtb.Select(rtb.TextLength, 0);
                rtb.SelectionColor = defaultColor;
            }
            finally
            {
                rtb.ResumeLayout(false);
                if (hasHandle)
                {
                    SendMessage(rtb.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    rtb.Invalidate();
                }
            }

            rtb.ScrollToCaret();
        }

        private static bool TryParseHexArgb(string text, int offset, out int value)
        {
            value = 0;
            for (int i = 0; i < 8; i++)
            {
                char c = text[offset + i];
                int digit;
                if (c >= '0' && c <= '9')
                    digit = c - '0';
                else if (c >= 'a' && c <= 'f')
                    digit = c - 'a' + 10;
                else if (c >= 'A' && c <= 'F')
                    digit = c - 'A' + 10;
                else
                    return false;
                value = (value << 4) | digit;
            }
            return true;
        }

        private static void AppendRtfColorEntry(StringBuilder sb, Color color)
        {
            sb.Append(@"\red").Append(color.R.ToString(CultureInfo.InvariantCulture))
              .Append(@"\green").Append(color.G.ToString(CultureInfo.InvariantCulture))
              .Append(@"\blue").Append(color.B.ToString(CultureInfo.InvariantCulture))
              .Append(';');
        }

        private static string GetSafeRtfFontName(Font font)
        {
            if (font == null || string.IsNullOrEmpty(font.Name))
                return "Microsoft Sans Serif";

            string name = font.Name;
            for (int i = 0; i < name.Length; i++)
            {
                if (name[i] > 0x7F)
                {
                    switch (name)
                    {
                        case "\u65B0\u7D30\u660E\u9AD4": return "PMingLiU";
                        case "\u7D30\u660E\u9AD4": return "MingLiU";
                        case "\u5FAE\u8EDF\u6B63\u9ED1\u9AD4": return "Microsoft JhengHei";
                        case "\u5B8B\u4F53": return "SimSun";
                        case "\u5FAE\u8F6F\u96C5\u9ED1": return "Microsoft YaHei";
                        case "\uB9D1\uC740 \uACE0\uB515": return "Malgun Gothic";
                        case "\uAD74\uB9BC": return "Gulim";
                        case "\uB3CB\uC6C0": return "Dotum";
                        default: return string.Empty;
                    }
                }
            }
            return name;
        }

        private static void AppendRtfEscapedAscii(StringBuilder sb, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\\' || ch == '{' || ch == '}')
                    sb.Append('\\').Append(ch);
                else if (ch <= 0x7F)
                    sb.Append(ch);
            }
        }

        private static void AppendRtfChar(StringBuilder sb, char ch)
        {
            if (ch == '\\' || ch == '{' || ch == '}')
            {
                sb.Append('\\').Append(ch);
            }
            else if (ch <= 0x7F)
            {
                sb.Append(ch);
            }
            else
            {
                short signedCodeUnit = unchecked((short)ch);
                sb.Append(@"\u").Append(signedCodeUnit.ToString(CultureInfo.InvariantCulture)).Append('?');
            }
        }
    }
}
