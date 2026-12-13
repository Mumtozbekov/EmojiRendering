using System.Diagnostics;
using System.IO;
using System.Reflection;

using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace EmojiRendering
{
    /// <summary>
    /// The colour emoji font that <see cref="EmojiTextBlock"/> draws with. By default this is the font
    /// bundled in the assembly, loaded on first use; call <see cref="SetTypeface(Stream)"/> or
    /// <see cref="SetTypeface(string)"/> to use another one (e.g. Noto Color Emoji, Twemoji or Fluent).
    /// </summary>
    /// <remarks>
    /// The font must contain colour glyphs (CBDT/CBLC, sbix, or COLR) and its ligatures for multi-code-point
    /// emoji. Changing the font clears the image cache and re-renders every loaded <see cref="EmojiTextBlock"/>.
    /// All members are thread-safe.
    /// </remarks>
    public static class EmojiFont
    {
        private const string BundledFontResource = "EmojiRendering.Fonts.apple.ttf";

        private static readonly object Gate = new();
        private static readonly Lazy<LoadedFont?> Bundled = new(LoadBundled, LazyThreadSafetyMode.ExecutionAndPublication);
        private static LoadedFont? _custom;
        private static int _version;

        /// <summary>
        /// Raised after the font was changed with <see cref="SetTypeface(Stream)"/>, <see cref="SetTypeface(string)"/>
        /// or <see cref="ResetToBundled"/>. It is raised on the thread that changed the font.
        /// </summary>
        public static event EventHandler? TypefaceChanged;

        /// <summary>Uses the font read from <paramref name="stream"/>. The stream is read to the end and not kept.</summary>
        /// <param name="stream">A TrueType/OpenType font file or collection.</param>
        /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
        /// <exception cref="ArgumentException">The data is not a font SkiaSharp can read.</exception>
        public static void SetTypeface(Stream stream)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            var font = LoadedFont.FromStream(stream)
                ?? throw new ArgumentException("The stream does not contain a font SkiaSharp can read.", nameof(stream));
            Replace(font);
        }

        /// <summary>Uses the font in the file at <paramref name="filePath"/>.</summary>
        /// <param name="filePath">Path to a TrueType/OpenType font file.</param>
        /// <exception cref="ArgumentException">The file is not a font SkiaSharp can read.</exception>
        public static void SetTypeface(string filePath)
        {
            if (filePath == null)
                throw new ArgumentNullException(nameof(filePath));

            using var stream = File.OpenRead(filePath);
            SetTypeface(stream);
        }

        /// <summary>Goes back to the font bundled in this assembly.</summary>
        public static void ResetToBundled() => Replace(null);

        /// <summary>Increases every time the font changes; lets controls notice a change made while they were unloaded.</summary>
        internal static int Version => Volatile.Read(ref _version);

        /// <summary>
        /// Runs <paramref name="action"/> with the current font while holding the font lock, so the font cannot
        /// be disposed while it draws. SKShaper is not thread-safe either, so drawing is serialised; it only
        /// happens on a cache miss.
        /// </summary>
        internal static T? WithFont<T>(Func<SKTypeface, SKShaper, T?> action)
        {
            lock (Gate)
            {
                var font = _custom ?? Bundled.Value;
                return font == null ? default : action(font.Typeface, font.Shaper);
            }
        }

        private static void Replace(LoadedFont? font)
        {
            lock (Gate)
            {
                _custom?.Dispose();
                _custom = font;
                Interlocked.Increment(ref _version);
                EmojiImageCache.Clear();
            }
            TypefaceChanged?.Invoke(null, EventArgs.Empty);
        }

        private static LoadedFont? LoadBundled()
        {
            // A manifest resource, not a WPF pack:// resource: pack://application:,,,/Fonts/... resolves against the
            // host application's assembly, and this way the font also loads without a WPF Application.
            using var stream = typeof(EmojiFont).Assembly.GetManifestResourceStream(BundledFontResource);
            if (stream == null)
            {
                Trace.TraceError($"EmojiRendering: embedded font resource '{BundledFontResource}' not found.");
                return null;
            }
            var font = LoadedFont.FromStream(stream);
            if (font == null)
                Trace.TraceError("EmojiRendering: the embedded font could not be loaded.");
            return font;
        }

        private sealed class LoadedFont : IDisposable
        {
            private LoadedFont(SKTypeface typeface)
            {
                Typeface = typeface;
                Shaper = new SKShaper(typeface);
            }

            public SKTypeface Typeface { get; }

            // Shapes with HarfBuzz so that multi-code-point emoji become the font's single ligature glyph.
            public SKShaper Shaper { get; }

            public static LoadedFont? FromStream(Stream stream)
            {
                // Copied, so the caller may close its stream and a non-seekable stream works too.
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                using var data = SKData.CreateCopy(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
                var typeface = SKTypeface.FromData(data);
                return typeface == null ? null : new LoadedFont(typeface);
            }

            public void Dispose()
            {
                Shaper.Dispose();
                Typeface.Dispose();
            }
        }
    }
}
