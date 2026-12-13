using System.Buffers;
using System.Globalization;
using System.Text;

namespace EmojiRendering
{
    /// <summary>
    /// Finds emoji in text. Text is walked grapheme cluster by grapheme cluster (UAX #29, as implemented by
    /// <see cref="StringInfo"/> on .NET 5+), which already keeps ZWJ sequences, skin tones, flag pairs, keycaps
    /// and tag sequences together; each cluster is then classified by its code points.
    /// </summary>
    internal static class EmojiTextParser
    {
        private const int ZeroWidthJoiner = 0x200D;
        private const int TextPresentationSelector = 0xFE0E;   // VS15
        private const int EmojiPresentationSelector = 0xFE0F;  // VS16
        private const int CombiningEnclosingKeycap = 0x20E3;

        public static bool ContainsEmoji(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            var rest = text.AsSpan();
            while (!rest.IsEmpty)
            {
                int length = StringInfo.GetNextTextElementLength(rest);
                if (IsEmoji(rest.Slice(0, length)))
                    return true;
                rest = rest.Slice(length);
            }
            return false;
        }

        /// <summary>
        /// Splits text into emoji (one segment each) and the plain text between them. Consecutive plain text is
        /// merged into one segment: a segment per character made a Run per character, and a long text with
        /// thousands of Runs was very slow to lay out. Plain text is only copied out of <paramref name="text"/>
        /// once per segment, and text without emoji is returned as is.
        /// </summary>
        public static List<TextSegment> ParseText(string? text)
        {
            var segments = new List<TextSegment>();
            if (string.IsNullOrEmpty(text))
                return segments;

            var span = text.AsSpan();
            int plainStart = 0;
            int index = 0;
            while (index < span.Length)
            {
                int length = StringInfo.GetNextTextElementLength(span.Slice(index));
                if (IsEmoji(span.Slice(index, length)))
                {
                    if (index > plainStart)
                        segments.Add(new TextSegment(text.Substring(plainStart, index - plainStart), false));
                    segments.Add(new TextSegment(text.Substring(index, length), true));
                    plainStart = index + length;
                }
                index += length;
            }

            if (plainStart < text.Length)
                segments.Add(new TextSegment(plainStart == 0 ? text : text.Substring(plainStart), false));
            return segments;
        }

        /// <summary>Whether one grapheme cluster is an emoji.</summary>
        internal static bool IsEmoji(ReadOnlySpan<char> cluster)
        {
            if (Rune.DecodeFromUtf16(cluster, out var first, out int consumed) != OperationStatus.Done)
                return false;

            bool emojiPresentation = false, textPresentation = false, keycap = false;
            var rest = cluster.Slice(consumed);
            while (!rest.IsEmpty && Rune.DecodeFromUtf16(rest, out var rune, out consumed) == OperationStatus.Done)
            {
                switch (rune.Value)
                {
                    case EmojiPresentationSelector: emojiPresentation = true; break;
                    case TextPresentationSelector: textPresentation = true; break;
                    case CombiningEnclosingKeycap: keycap = true; break;
                }
                rest = rest.Slice(consumed);
            }

            // 1️⃣ #️⃣ *️⃣ (with or without FE0F).
            if (keycap)
                return first.Value is (>= '0' and <= '9') or '#' or '*';

            // ☺︎: the text explicitly asks for a monochrome glyph.
            if (textPresentation && !emojiPresentation)
                return false;

            // ☺️ ❤️ ©️ ®️ ...: an explicit request for the colour glyph, even for a base that defaults to text.
            if (emojiPresentation)
                return true;

            // Regional indicator pairs (flags), skin-tone modifiers (👍🏽), ZWJ sequences (👨‍👩‍👧) and tag
            // sequences (🏴 + tags) all start with an emoji, so the first code point decides. Checking it,
            // rather than "contains a ZWJ", keeps scripts that use ZWJ (e.g. Devanagari, Arabic) as text.
            return IsEmojiBase(first.Value);
        }

        /// <summary>Code points shown as emoji without a variation selector, plus the bases of sequences.</summary>
        private static bool IsEmojiBase(int cp) => cp switch
        {
            >= 0x231A and <= 0x231B => true,     // ⌚ ⌛
            >= 0x23E9 and <= 0x23F3 => true,     // ⏩ … ⏳
            >= 0x23F8 and <= 0x23FA => true,     // ⏸ ⏹ ⏺
            // Only the emoji in 25AA–25FE: the rest of Geometric Shapes (● ■ ▲ ...) is ordinary text.
            0x25AA or 0x25AB or 0x25B6 or 0x25C0 => true,
            >= 0x25FB and <= 0x25FE => true,     // ◻ ◼ ◽ ◾
            >= 0x2600 and <= 0x26FF => true,     // Miscellaneous Symbols
            >= 0x2700 and <= 0x27BF => true,     // Dingbats
            0x2934 or 0x2935 => true,            // ⤴ ⤵
            >= 0x2B05 and <= 0x2B07 => true,     // ⬅ ⬆ ⬇
            0x2B1B or 0x2B1C => true,            // ⬛ ⬜
            0x2B50 or 0x2B55 => true,            // ⭐ ⭕
            0x3030 or 0x303D => true,            // 〰 〽
            0x3297 or 0x3299 => true,            // ㊗ ㊙
            0x1F004 or 0x1F0CF => true,          // 🀄 🃏
            >= 0x1F170 and <= 0x1F251 => true,   // Enclosed Alphanumeric/Ideographic Supplement, incl. regional indicators 1F1E6–1F1FF
            >= 0x1F300 and <= 0x1F64F => true,   // Misc Symbols and Pictographs (incl. skin tones 1F3FB–1F3FF, 🏴), Emoticons
            >= 0x1F680 and <= 0x1F6FF => true,   // Transport and Map Symbols
            >= 0x1F7E0 and <= 0x1F7EB => true,   // 🟠 … 🟫
            >= 0x1F900 and <= 0x1F9FF => true,   // Supplemental Symbols and Pictographs
            >= 0x1FA00 and <= 0x1FAFF => true,   // Chess Symbols, Symbols and Pictographs Extended-A
            _ => false,
        };
    }
}
