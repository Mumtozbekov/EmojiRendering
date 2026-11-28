using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using SkiaSharp;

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

        public new string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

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

        public static readonly DependencyProperty InlinesSourceProperty =
            DependencyProperty.Register(nameof(InlinesSource), typeof(IEnumerable<Inline>), typeof(EmojiTextBlock), new PropertyMetadata(null, OnTextChanged));

        /// <summary>
        /// Inherited attached property: when true on an inline (e.g. the Span of a spoiler), the emoji
        /// images inside it are hidden. Their space is kept so the layout does not jump on reveal.
        /// </summary>
        public static readonly DependencyProperty IsEmojiHiddenProperty =
            DependencyProperty.RegisterAttached("IsEmojiHidden", typeof(bool), typeof(EmojiTextBlock),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnIsEmojiHiddenChanged));

        public static bool GetIsEmojiHidden(DependencyObject element) => (bool)element.GetValue(IsEmojiHiddenProperty);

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
        SKPaint _paint;
        // Keyed by emoji and font size: an image rendered for one size looks blurry at another.
        static private Dictionary<string, BitmapSource>? _emojiCache;
        private readonly List<Image> _emojiImages = new();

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
                using var font = new SKFont(_typeface, (float)FontSize);
                var bounds = new SKRect();
                _paint.TextSize = (int)FontSize;
                _paint.MeasureText(emoji, ref bounds);

                int width = (int)Math.Ceiling(bounds.Right);
                int height = (int)Math.Ceiling(bounds.Height);
                if (width <= 0 || height <= 0)
                    return null;

                using var bitmap = new SKBitmap(width, height);
                using var canvas = new SKCanvas(bitmap);
                float baseline = (float)Math.Ceiling(-bounds.Top);
                canvas.DrawText(emoji, 0, baseline, font, _paint);

                using var skImage = SKImage.FromBitmap(bitmap);
                var imgSource = skImage.ToWpfImageSource();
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
