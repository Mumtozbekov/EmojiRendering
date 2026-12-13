using System.Globalization;
using System.Text;

namespace EmojiRendering
{
    internal static class EmojiTextParser
    {
        static bool IsEmoji(string textElement)
        {
            int codepoint = char.ConvertToUtf32(textElement, 0);

            return (codepoint >= 0x1F600 && codepoint <= 0x1F64F) || // Emoticons
                   (codepoint >= 0x1F300 && codepoint <= 0x1F5FF) || // Misc Symbols and Pictographs
                   (codepoint >= 0x1F680 && codepoint <= 0x1F6FF) || // Transport and Map Symbols
                   (codepoint >= 0x2600 && codepoint <= 0x26FF) ||   // Misc Symbols
                   (codepoint >= 0x2700 && codepoint <= 0x27BF) ||   // Dingbats
                   (codepoint >= 0x1F900 && codepoint <= 0x1F9FF) || // Supplemental Symbols and Pictographs
                   (codepoint >= 0x1FA70 && codepoint <= 0x1FAFF) || // Symbols and Pictographs Extended-A
                   textElement.Contains('‍');                   // ZWJ Sequences
        }

        public static bool ContainsEmoji(string? text) => ParseText(text).Any(s => s.IsEmoji);

        /// <summary>
        /// Splits text into emoji (one segment each) and the plain text between them. Consecutive plain
        /// text elements are merged into one segment: a segment per character made a Run per character,
        /// and a long text with thousands of Runs was very slow to lay out.
        /// </summary>
        public static List<TextSegment> ParseText(string? text)
        {
            var segments = new List<TextSegment>();
            if (string.IsNullOrEmpty(text))
                return segments;

            var plain = new StringBuilder();
            var enumerator = StringInfo.GetTextElementEnumerator(text);

            void FlushPlain()
            {
                if (plain.Length == 0)
                    return;
                segments.Add(new TextSegment(plain.ToString(), false));
                plain.Clear();
            }

            while (enumerator.MoveNext())
            {
                string element = enumerator.GetTextElement();
                if (IsEmoji(element))
                {
                    FlushPlain();
                    segments.Add(new TextSegment(element, true));
                }
                else
                {
                    plain.Append(element);
                }
            }
            FlushPlain();
            return segments;
        }
    }
}
