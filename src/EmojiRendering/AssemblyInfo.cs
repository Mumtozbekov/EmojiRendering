using System.Runtime.CompilerServices;
using System.Windows.Markup;

// Lets consumers write xmlns:emoji="https://github.com/Mumtozbekov/EmojiRendering" instead of a clr-namespace.
[assembly: XmlnsDefinition("https://github.com/Mumtozbekov/EmojiRendering", "EmojiRendering")]
[assembly: XmlnsPrefix("https://github.com/Mumtozbekov/EmojiRendering", "emoji")]

[assembly: InternalsVisibleTo("EmojiRendering.Tests")]
