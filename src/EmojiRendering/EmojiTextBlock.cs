using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace EmojiRendering
{
    /// <summary>
    /// A TextBlock that draws emoji as colour images rendered with SkiaSharp from <see cref="EmojiFont"/>.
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
    /// Emoji are drawn at the control's font size times the monitor's DPI scale, and drawn again when
    /// <see cref="TextElement.FontSize"/>, the DPI or <see cref="EmojiFont"/> changes.
    /// </remarks>
    public class EmojiTextBlock : TextBlock
    {
        private readonly List<Image> _emojiImages = new();
        private double _dpiScale = 1.0;
        private int _fontVersion = EmojiFont.Version;

        static EmojiTextBlock()
        {
            FontSizeProperty.OverrideMetadata(typeof(EmojiTextBlock), new FrameworkPropertyMetadata(
                (double)FontSizeProperty.GetMetadata(typeof(TextBlock)).DefaultValue,
                (o, e) => (o as EmojiTextBlock)?.RerenderEmoji()));
        }

        /// <summary>Creates an empty EmojiTextBlock.</summary>
        public EmojiTextBlock()
        {
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// The plain text to show, with emoji drawn as images. Supports OneWay and TwoWay bindings and setting
        /// from code or XAML.
        /// </summary>
        /// <remarks>
        /// This hides <see cref="TextBlock.Text"/> rather than reusing it: TextBlock rewrites its own Text from its
        /// content whenever the inlines change, so it would be overwritten with the emoji-less text as soon as the
        /// images were inserted. Setting <see cref="TextBlock.Text"/> through a <see cref="TextBlock"/> reference
        /// (or a style setter targeting TextBlock.Text) bypasses emoji rendering.
        /// </remarks>
        public new string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        /// <summary>Identifies the <see cref="Text"/> dependency property.</summary>
        public static new readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmojiTextBlock),
                new FrameworkPropertyMetadata(string.Empty, OnContentChanged));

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
            DependencyProperty.Register(nameof(InlinesSource), typeof(IEnumerable<Inline>), typeof(EmojiTextBlock),
                new PropertyMetadata(null, OnContentChanged));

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

        /// <summary>
        /// The most emoji images kept in the cache shared by all EmojiTextBlocks (one per emoji and pixel size).
        /// Least recently used images are dropped beyond it. Default 512.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
        public static int CacheCapacity
        {
            get => EmojiImageCache.Capacity;
            set => EmojiImageCache.Capacity = value;
        }

        /// <summary>
        /// Replaces emoji in Runs that were added to <see cref="TextBlock.Inlines"/> after the content was set
        /// (e.g. revealed spoiler text). Runs already processed contain no emoji, so this is safe to repeat.
        /// </summary>
        public void RefreshEmoji() => ReplaceEmojiInRuns(Inlines);

        /// <inheritdoc/>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            RerenderEmoji();
        }

        private static void OnIsEmojiHiddenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Image image && image.Tag is EmojiTag)
                image.Visibility = (bool)e.NewValue ? Visibility.Hidden : Visibility.Visible;
        }

        private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is EmojiTextBlock emojiTextBlock)
                emojiTextBlock.UpdateInlines();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            EmojiFont.TypefaceChanged += OnTypefaceChanged;
            // Before it is in a window, GetDpi gives the system DPI; the monitor's may differ. The font may also
            // have changed while this control was unloaded and not listening.
            if (_fontVersion != EmojiFont.Version || VisualTreeHelper.GetDpi(this).DpiScaleX != _dpiScale)
                RerenderEmoji();
        }

        // A static event keeps its subscribers alive, so listen only while loaded.
        private void OnUnloaded(object sender, RoutedEventArgs e) => EmojiFont.TypefaceChanged -= OnTypefaceChanged;

        private void OnTypefaceChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.CheckAccess())
                RerenderEmoji();
            else
                Dispatcher.BeginInvoke(new Action(RerenderEmoji));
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

            foreach (var segment in EmojiTextParser.ParseText(Text))
            {
                if (segment.IsEmoji)
                    Inlines.Add(CreateEmojiInline(segment.Content));
                else
                    Inlines.Add(new Run(segment.Content));
            }
        }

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
            var segments = EmojiTextParser.ParseText(run.Text);
            if (!segments.Any(s => s.IsEmoji))
                return;

            var text = new StringBuilder();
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

        /// <summary>The emoji box in DIPs: a little larger than the font size, as the glyphs fill their em square.</summary>
        private double EmojiSize => FontSize + 2;

        private int EmojiPixelSize => (int)Math.Ceiling(EmojiSize * _dpiScale);

        /// <summary>
        /// The image size in DIPs: a whole number of device pixels, so the bitmap is shown 1:1. With
        /// <see cref="EmojiSize"/> itself, e.g. 15 DIPs at 125% = 18.75 px, the 19 px bitmap was resampled and blurry.
        /// </summary>
        private double ImageSize => EmojiPixelSize / _dpiScale;

        private void UpdateRenderState()
        {
            _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            _fontVersion = EmojiFont.Version;
        }

        /// <summary>An image for the emoji, or the emoji as text if it cannot be rendered.</summary>
        private Inline CreateEmojiInline(string emoji)
        {
            if (_emojiImages.Count == 0)
                UpdateRenderState();

            var source = EmojiRenderer.GetImage(emoji, EmojiPixelSize, _dpiScale);
            if (source == null)
                return new Run(emoji);

            var image = new Image
            {
                Stretch = Stretch.Uniform,
                Width = ImageSize,
                Height = ImageSize,
                Source = source,
                Tag = new EmojiTag(emoji),
                // Let clicks reach the surrounding inline, e.g. a Hyperlink containing the emoji.
                IsHitTestVisible = false,
            };
            _emojiImages.Add(image);

            return new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center };
        }

        /// <summary>Draws the existing emoji images again for the current font size, DPI and font.</summary>
        private void RerenderEmoji()
        {
            UpdateRenderState();
            foreach (var image in _emojiImages.ToList())
            {
                if (image.Tag is not EmojiTag tag)
                    continue;

                var source = EmojiRenderer.GetImage(tag.Emoji, EmojiPixelSize, _dpiScale);
                if (source != null)
                {
                    image.Source = source;
                    image.Width = image.Height = ImageSize;
                }
                else if (image.Parent is InlineUIContainer container && container.SiblingInlines is { } siblings)
                {
                    // The new font cannot draw it: show it as text instead.
                    siblings.InsertBefore(container, new Run(tag.Emoji));
                    siblings.Remove(container);
                    _emojiImages.Remove(image);
                }
            }
        }

        private sealed record EmojiTag(string Emoji);
    }
}
