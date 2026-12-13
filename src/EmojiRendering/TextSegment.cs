namespace EmojiRendering
{
    /// <summary>A piece of text: either one emoji (a single grapheme cluster) or a run of plain text.</summary>
    /// <param name="Content">The text of the segment.</param>
    /// <param name="IsEmoji">Whether <paramref name="Content"/> is one emoji.</param>
    public readonly record struct TextSegment(string Content, bool IsEmoji);
}
