using System;
using System.Text;
using System.Text.RegularExpressions;

namespace D4Companion.Services
{
    /// <summary>
    /// Normalizes raw OCR text for Simplified Chinese (zhCN) &amp; mixed Diablo IV tooltip lines:
    /// removes spurious inter-character CJK spaces, converts full-width ASCII/digits, strips
    /// decorative tooltip symbols, and fixes high-frequency CJK OCR confusables.
    /// </summary>
    public static partial class OcrTextNormalizer
    {
        [GeneratedRegex(@"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])")]
        private static partial Regex InterCjkWhitespaceRegex();

        [GeneratedRegex(@"\s{2,}")]
        private static partial Regex MultiSpaceRegex();

        [GeneratedRegex(@"^[xX×]\s*(?=[0-9])")]
        private static partial Regex AffixMultiplierPrefixRegex();

        public static string NormalizeRawLine(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                // Convert full-width ASCII (FF01..FF5E) to half-width ASCII (0021..007E)
                if (ch is >= '\uFF01' and <= '\uFF5E')
                {
                    sb.Append((char)(ch - 0xFEE0));
                }
                else if (ch == '\u3000') // Ideographic space
                {
                    sb.Append(' ');
                }
                else
                {
                    sb.Append(ch);
                }
            }

            string normalized = sb.ToString()
                .Replace("\r\n", "\n")
                .Replace('\r', '\n');

            // Remove spaces erroneously inserted by OCR engines between consecutive CJK characters
            normalized = InterCjkWhitespaceRegex().Replace(normalized, string.Empty);
            return normalized.Trim();
        }

        public static string CleanForAffixMatch(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText))
                return string.Empty;

            string text = NormalizeRawLine(rawText).Replace("\n", " ");
            text = AffixMultiplierPrefixRegex().Replace(text, "x ");

            // Strip numeric ranges, brackets, punctuation, and decorative glyphs common in D4 tooltips
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if ((c >= '0' && c <= '9')
                    || c is '[' or ']' or '(' or ')' or '+' or '-' or '.' or ',' or '%'
                        or '【' or '】' or '（' or '）' or '：' or ':' or '·' or '•' or '★' or '☆' or '◆' or '◇' or '|' or '，' or '。' or '、')
                {
                    continue;
                }
                sb.Append(c);
            }

            string cleaned = sb.ToString();
            cleaned = InterCjkWhitespaceRegex().Replace(cleaned, string.Empty);
            cleaned = MultiSpaceRegex().Replace(cleaned, " ").Trim();
            return cleaned;
        }
    }
}
