using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace EmojiRendering
{
    /// <summary>
    /// A TextBlock that draws emoji as images rendered with SkiaSharp from the bundled font.
    /// </summary>
    /// <remarks>
    /// Two ways to give it content:
    /// <list type="bullet">
    /// <item><see cref="Text"/>: plain text; emoji are replaced by images.</item>
    /// <item><see cref="InlinesSource"/>: ready-made inlines (Run, Bold, Hyperlink, Span, LineBreak,
    /// InlineUIContainer, ...). Every Run inside them, at any depth, has its emoji replaced by images;
    /// the rest of the structure is kept, and a split Run's local formatting (font weight, style,
    /// family, size, foreground, background, decorations) is copied to its pieces. Put event handlers
    /// on a parent Span rather than on a Run that may contain emoji, since such a Run is replaced.
    /// When set, it takes precedence over <see cref="Text"/>.</item>
    /// </list>
    /// </remarks>
    public class EmojiTextBlock : TextBlock
    {
        private const string FontUri = "pack://application:,,,/EmojiRendering;component/Fonts/apple.ttf";

        static EmojiTextBlock()
        {
            FontSizeProperty.OverrideMetadata(typeof(EmojiTextBlock), new FrameworkPropertyMetadata(
                (double)FontSizeProperty.GetMetadata(typeof(TextBlock)).DefaultValue,
                (o, e) => (o as EmojiTextBlock)?.OnFontSizeChanged((double)e.NewValue)));
        }

        /// <summary>
        /// The plain text to show, with emoji drawn as images. This hides <see cref="TextBlock.Text"/>:
        /// set and bind this property (XAML and code on an <see cref="EmojiTextBlock"/> variable do so);
        /// setting <see cref="TextBlock.Text"/> through a <see cref="TextBlock"/> reference bypasses emoji rendering.
        /// </summary>
        public new string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        /// <summary>Identifies the <see cref="Text"/> dependency property.</summary>
        public static new readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmojiTextBlock), new PropertyMetadata(string.Empty, OnTextChanged));

        /// <summary>
        /// Inlines to show instead of <see cref="Text"/>. They are moved into this TextBlock, so they must
        /// not belong to another one, and a collection can be shown by only one EmojiTextBlock.
        /// </summary>
        public IEnumerable<Inline>? InlinesSource
        {
            get { return (IEnumerable<Inline>?)GetValue(InlinesSourceProperty); }
            set { SetValue(InlinesSourceProperty, value); }
        }

        /// <summary>Identifies the <see cref="InlinesSource"/> dependency property.</summary>
        public static readonly DependencyProperty InlinesSourceProperty =
            DependencyProperty.Register(nameof(InlinesSource), typeof(IEnumerable<Inline>), typeof(EmojiTextBlock), new PropertyMetadata(null, OnTextChanged));

        /// <summary>
        /// Inherited attached property: when true on an inline (e.g. the Span of a spoiler), the emoji
        /// images inside it are hidden. Their space is kept so the layout does not jump on reveal.
        /// </summary>
        public static readonly DependencyProperty IsEmojiHiddenProperty =
            DependencyProperty.RegisterAttached("IsEmojiHidden", typeof(bool), typeof(EmojiTextBlock),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnIsEmojiHiddenChanged));

        /// <summary>Gets the value of the IsEmojiHidden attached property.</summary>
        /// <param name="element">The element to read it from.</param>
        public static bool GetIsEmojiHidden(DependencyObject element) => (bool)element.GetValue(IsEmojiHiddenProperty);

        /// <summary>Sets the value of the IsEmojiHidden attached property.</summary>
        /// <param name="element">The element to set it on.</param>
        /// <param name="value">True to hide the emoji images inside <paramref name="element"/>.</param>
        public static void SetIsEmojiHidden(DependencyObject element, bool value) => element.SetValue(IsEmojiHiddenProperty, value);

        private static void OnIsEmojiHiddenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Image image && image.Tag is EmojiTag)
                image.Visibility = (bool)e.NewValue ? Visibility.Hidden : Visibility.Visible;
        }

        private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is EmojiTextBlock emojiTextBlock)
                emojiTextBlock.UpdateInlines();
        }

        private void OnFontSizeChanged(double newValue)
        {
            if (_paint != null)
                _paint.TextSize = (float)newValue;

            // Re-render the existing emoji images at the new size (works for both content modes).
            foreach (var image in _emojiImages)
            {
                if (image.Tag is EmojiTag tag)
                {
                    image.Source = RenderEmoji(tag.Emoji);
                    image.Width = image.Height = FontSize + 2;
                }
            }
        }

        static SKTypeface? _typeface;
        // Shapes with HarfBuzz so that multi-code-point emoji become the font's single ligature glyph.
        static SKShaper? _shaper;
        SKPaint _paint;
        // Keyed by emoji and font size: an image rendered for one size looks blurry at another.
        static private Dictionary<string, BitmapSource>? _emojiCache;
        private readonly List<Image> _emojiImages = new();

        /// <summary>Creates an empty EmojiTextBlock.</summary>
        public EmojiTextBlock()
        {
            if (_typeface == null)
            {
                var stream = Application.GetResourceStream(new Uri(FontUri, UriKind.Absolute))?.Stream;
                if (stream != null)
                    _typeface = SKTypeface.FromStream(stream);
            }

            _emojiCache ??= new();

            _paint = new SKPaint
            {
                TextSize = (float)FontSize,
                IsAntialias = true,
                Typeface = _typeface,
                Color = SKColors.Black
            };
        }

        private void UpdateInlines()
        {
            Inlines.Clear();
            _emojiImages.Clear();

            var source = InlinesSource;
            if (source != null)
            {
                foreach (var inline in source.ToList())
                    Inlines.Add(inline);
                // Expand after adding, so the Runs are in this TextBlock and resource references resolve.
                ReplaceEmojiInRuns(Inlines);
                return;
            }

            if (string.IsNullOrEmpty(Text))
                return;

            foreach (var segment in EmojiTextParser.ParseText(Text))
            {
                if (segment.IsEmoji)
                    Inlines.Add(CreateEmojiInline(segment.Content));
                else
                    Inlines.Add(new Run(segment.Content));
            }
        }

        /// <summary>
        /// Replaces emoji in Runs that were added to <see cref="TextBlock.Inlines"/> after the content was set
        /// (e.g. revealed spoiler text). Runs already processed contain no emoji, so this is safe to repeat.
        /// </summary>
        public void RefreshEmoji() => ReplaceEmojiInRuns(Inlines);

        private void ReplaceEmojiInRuns(InlineCollection inlines)
        {
            foreach (var inline in inlines.ToList())
            {
                switch (inline)
                {
                    case Run run:
                        ReplaceEmojiInRun(inlines, run);
                        break;
                    case Span span: // Bold, Italic, Underline, Hyperlink, ...
                        ReplaceEmojiInRuns(span.Inlines);
                        break;
                }
            }
        }

        private void ReplaceEmojiInRun(InlineCollection inlines, Run run)
        {
            if (string.IsNullOrEmpty(run.Text))
                return;

            var segments = EmojiTextParser.ParseText(run.Text);
            if (!segments.Any(s => s.IsEmoji))
                return;

            var text = new System.Text.StringBuilder();
            void FlushText()
            {
                if (text.Length == 0)
                    return;
                var piece = new Run(text.ToString());
                CopyLocalValues(run, piece);
                inlines.InsertBefore(run, piece);
                text.Clear();
            }

            foreach (var segment in segments)
            {
                if (!segment.IsEmoji)
                {
                    text.Append(segment.Content);
                    continue;
                }

                FlushText();
                var emoji = CreateEmojiInline(segment.Content);
                CopyLocalValues(run, emoji);
                if (emoji is InlineUIContainer container)
                    container.BaselineAlignment = BaselineAlignment.Center;
                inlines.InsertBefore(run, emoji);
            }
            FlushText();

            inlines.Remove(run);
        }

        /// <summary>
        /// Copies the locally set properties of a Run to one of its pieces. Bindings and resource
        /// references cannot be shared, so their current value is copied instead.
        /// </summary>
        private static void CopyLocalValues(Run from, Inline to)
        {
            var values = from.GetLocalValueEnumerator();
            while (values.MoveNext())
            {
                var entry = values.Current;
                var property = entry.Property;
                if (property.ReadOnly || property == Run.TextProperty || property == FrameworkContentElement.NameProperty)
                    continue;

                object value = entry.Value is Expression ? from.GetValue(property) : entry.Value;
                to.SetValue(property, value);
            }
        }

        /// <summary>An image for the emoji, or the emoji as text if it cannot be rendered.</summary>
        private Inline CreateEmojiInline(string emoji)
        {
            var source = RenderEmoji(emoji);
            if (source == null)
                return new Run(emoji);

            var image = new Image
            {
                Stretch = Stretch.Uniform,
                Height = FontSize + 2,
                Width = FontSize + 2,
                Source = source,
                Tag = new EmojiTag(emoji),
                // Let clicks reach the surrounding inline, e.g. a Hyperlink containing the emoji.
                IsHitTestVisible = false,
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Unspecified);
            RenderOptions.SetClearTypeHint(image, ClearTypeHint.Auto);
            RenderOptions.SetCachingHint(image, CachingHint.Cache);
            _emojiImages.Add(image);

            return new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center };
        }

        private BitmapSource? RenderEmoji(string emoji)
        {
            if (_typeface == null || _emojiCache == null)
                return null;

            string key = $"{emoji}|{FontSize:0.##}";
            if (_emojiCache.TryGetValue(key, out var cached))
                return cached;

            try
            {
                _paint.TextSize = (int)FontSize;
                _shaper ??= new SKShaper(_typeface);

                // DrawText maps every code point to its own glyph: 👍🏽 became 👍 + a colour swatch, ❤️ a heart
                // + a missing glyph, flags two letters. Shaping applies the font's ligatures first.
                var shaped = _shaper.Shape(emoji, _paint);
                if (shaped.Codepoints.Length == 0 || shaped.Codepoints.Any(glyph => glyph == 0))
                    return null; // the font cannot draw it: the caller shows the text instead

                var glyphs = shaped.Codepoints.Select(glyph => (ushort)glyph).ToArray();
                var glyphBounds = new SKRect[glyphs.Length];
                using (var font = _paint.ToFont())
                    font.GetGlyphWidths(glyphs, new float[glyphs.Length], glyphBounds, _paint);

                var bounds = SKRect.Empty;
                for (int i = 0; i < glyphBounds.Length; i++)
                {
                    var r = glyphBounds[i];
                    r.Offset(shaped.Points[i]);
                    bounds = bounds.IsEmpty ? r : SKRect.Union(bounds, r);
                }

                int width = (int)Math.Ceiling(bounds.Right);
                int height = (int)Math.Ceiling(bounds.Height);
                if (width <= 0 || height <= 0)
                    return null;

                using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
                using var canvas = new SKCanvas(bitmap);
                float baseline = (float)Math.Ceiling(-bounds.Top);
                canvas.DrawShapedText(_shaper, emoji, 0, baseline, _paint);
                canvas.Flush();

                // The pixels as they are (premultiplied BGRA = Pbgra32): no PNG encode + decode per emoji,
                // which made the first scroll through a list of thousands of emoji stutter.
                var imgSource = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null,
                    bitmap.GetPixels(), bitmap.ByteCount, bitmap.RowBytes);
                imgSource.Freeze();
                _emojiCache[key] = imgSource;
                return imgSource;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private sealed record EmojiTag(string Emoji);
    }
}
