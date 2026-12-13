using Xunit;

namespace EmojiRendering.Tests
{
    public class EmojiTextParserTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void NullOrEmpty_GivesNoSegments(string? text)
        {
            Assert.Empty(EmojiTextParser.ParseText(text));
            Assert.Empty(EmojiText.Split(text));
            Assert.False(EmojiText.ContainsEmoji(text));
        }

        [Fact]
        public void PlainText_IsOneSegment()
        {
            const string text = "Hello, world! Привет, мир. ● ■ ▲ © ® ™";
            var segments = EmojiTextParser.ParseText(text);

            var segment = Assert.Single(segments);
            Assert.Equal(new TextSegment(text, false), segment);
            Assert.Same(text, segment.Content); // no copy when there is no emoji
        }

        [Fact]
        public void MixedText_SplitsAroundEmoji_AndMergesConsecutiveText()
        {
            var segments = EmojiTextParser.ParseText("Hi 😀 there 👍👍 end");

            Assert.Equal(new[]
            {
                new TextSegment("Hi ", false),
                new TextSegment("😀", true),
                new TextSegment(" there ", false),
                new TextSegment("👍", true),
                new TextSegment("👍", true),
                new TextSegment(" end", false),
            }, segments);
        }

        [Theory]
        [InlineData("🇺🇿")]
        [InlineData("🇺🇸")]
        [InlineData("🇯🇵")]
        public void FlagPair_IsOneEmoji(string flag) => AssertSingleEmoji(flag);

        [Fact]
        public void ConsecutiveFlags_AreSeparateEmoji()
        {
            var segments = EmojiTextParser.ParseText("🇺🇿🇯🇵");
            Assert.Equal(new[] { new TextSegment("🇺🇿", true), new TextSegment("🇯🇵", true) }, segments);
        }

        [Theory]
        [InlineData("1️⃣")] // 1️⃣
        [InlineData("#️⃣")] // #️⃣
        [InlineData("*️⃣")] // *️⃣
        [InlineData("0⃣")]       // keycap without the selector
        public void Keycap_IsOneEmoji(string keycap) => AssertSingleEmoji(keycap);

        [Fact]
        public void Keycap_SplitsFromSurroundingDigits()
        {
            var segments = EmojiTextParser.ParseText("12️⃣");
            Assert.Equal(new[] { new TextSegment("1", false), new TextSegment("2️⃣", true) }, segments);
        }

        [Theory]
        [InlineData("👨‍👩‍👧‍👦")] // family, ZWJ
        [InlineData("👩‍💻")]
        [InlineData("🏳️‍🌈")]     // flag + VS16 + ZWJ
        [InlineData("❤️‍🔥")]
        public void ZwjSequence_IsOneEmoji(string emoji) => AssertSingleEmoji(emoji);

        [Theory]
        [InlineData("👍🏻")]
        [InlineData("👍🏽")]
        [InlineData("👋🏿")]
        [InlineData("🧑🏾‍💻")] // skin tone inside a ZWJ sequence
        public void SkinTone_IsOneEmoji(string emoji) => AssertSingleEmoji(emoji);

        [Theory]
        [InlineData("❤️")] // U+2764 U+FE0F
        [InlineData("☺️")]
        [InlineData("©️")]
        [InlineData("®️")]
        public void PresentationSelector_MakesEmoji(string emoji) => AssertSingleEmoji(emoji);

        [Fact]
        public void TextPresentationSelector_StaysText()
        {
            Assert.False(EmojiText.ContainsEmoji("❤︎"));
            Assert.False(EmojiText.ContainsEmoji("☺︎"));
        }

        [Fact]
        public void TagSequence_IsOneEmoji() =>
            AssertSingleEmoji("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F"); // 🏴󠁧󠁢󠁥󠁮󠁧󠁿

        [Theory]
        [InlineData("⌚")]      // ⌚
        [InlineData("⏳")]      // ⏳
        [InlineData("⏸")]      // ⏸
        [InlineData("▶")]      // ▶
        [InlineData("◾")]      // ◾
        [InlineData("⬅")]      // ⬅
        [InlineData("⬛")]      // ⬛
        [InlineData("⭐")]      // ⭐
        [InlineData("⭕")]      // ⭕
        [InlineData("⤴")]      // ⤴
        [InlineData("〰")]      // 〰
        [InlineData("〽")]      // 〽
        [InlineData("㊗")]      // ㊗
        [InlineData("㊙")]      // ㊙
        [InlineData("\U0001F004")]  // 🀄
        [InlineData("\U0001F0CF")]  // 🃏
        [InlineData("\U0001F170")]  // 🅰
        [InlineData("\U0001F251")]  // 🉑
        [InlineData("\U0001F7E0")]  // 🟠
        [InlineData("\U0001F7EB")]  // 🟫
        [InlineData("\U0001FA80")]  // 🪀
        [InlineData("\U0001FAF6")]  // 🫶
        [InlineData("😀")]
        [InlineData("🚀")]
        [InlineData("🤯")]
        public void SingleCodePointEmoji_IsDetected(string emoji) => AssertSingleEmoji(emoji);

        [Theory]
        [InlineData("©")] // © without FE0F
        [InlineData("®")] // ®
        [InlineData("●")] // ● geometric shape, not emoji
        [InlineData("1")]
        [InlineData("#")]
        public void TextDefaultSymbols_StayText(string text) => Assert.False(EmojiText.ContainsEmoji(text));

        [Fact]
        public void ZwjInNonEmojiScript_StaysText()
        {
            const string devanagari = "क्‍ष"; // half-form via ZWJ
            Assert.False(EmojiText.ContainsEmoji(devanagari));
            Assert.Single(EmojiTextParser.ParseText(devanagari));
        }

        [Fact]
        public void LongText_DoesNotCreateSegmentPerCharacter()
        {
            string text = string.Concat(Enumerable.Repeat("lorem ipsum ", 1000)) + "😀" + string.Concat(Enumerable.Repeat("dolor ", 1000));
            Assert.Equal(3, EmojiTextParser.ParseText(text).Count);
        }

        private static void AssertSingleEmoji(string emoji)
        {
            var segment = Assert.Single(EmojiTextParser.ParseText(emoji));
            Assert.Equal(new TextSegment(emoji, true), segment);
            Assert.True(EmojiText.ContainsEmoji($"a {emoji} b"));
        }
    }
}
