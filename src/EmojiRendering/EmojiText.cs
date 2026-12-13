namespace EmojiRendering
{
    /// <summary>
    /// Emoji detection, for code that builds its own inlines (e.g. a rich text editor) and needs to know
    /// where the emoji are the same way <see cref="EmojiTextBlock"/> does.
    /// </summary>
    public static class EmojiText
    {
        /// <summary>
        /// Splits <paramref name="text"/> into emoji (one segment each) and the plain text between them.
        /// Consecutive plain text is returned as one segment.
        /// </summary>
        /// <param name="text">The text to split; <see langword="null"/> or empty gives no segments.</param>
        public static IReadOnlyList<TextSegment> Split(string? text) => EmojiTextParser.ParseText(text);

        /// <summary>Whether <paramref name="text"/> contains at least one emoji.</summary>
        /// <param name="text">The text to check.</param>
        public static bool ContainsEmoji(string? text) => EmojiTextParser.ContainsEmoji(text);
    }
}
