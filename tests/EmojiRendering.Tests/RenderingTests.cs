using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Xunit;

namespace EmojiRendering.Tests
{
    // These tests share EmojiFont and the image cache, which are global.
    [CollectionDefinition(nameof(GlobalState), DisableParallelization = true)]
    public class GlobalState { }

    [Collection(nameof(GlobalState))]
    public class RenderingTests
    {
        [Theory]
        [InlineData("😀")]
        [InlineData("👍🏽")]
        [InlineData("🇺🇿")]
        [InlineData("1️⃣")]
        [InlineData("❤️")]
        [InlineData("👨‍👩‍👧‍👦")]
        [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F")]
        public void BundledFont_RendersEmoji(string emoji)
        {
            var image = EmojiRenderer.GetImage(emoji, 40);

            Assert.NotNull(image);
            Assert.Equal(40, image!.PixelWidth);
            Assert.Equal(40, image.PixelHeight);
            Assert.True(image.IsFrozen);
            Assert.True(HasVisiblePixels(image));
        }

        [Fact]
        public void ZwjFamily_IsOneLigature_NotFourPeople()
        {
            // As one ligature the family fills the square; drawn as four glyphs side by side and scaled to fit,
            // it would be a short strip with empty rows at the top and bottom.
            var image = EmojiRenderer.GetImage("👨‍👩‍👧‍👦", 64)!;
            Assert.True(OpaqueRowFraction(image) > 0.6);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(100_000)]
        public void InvalidSize_GivesNull(int size) => Assert.Null(EmojiRenderer.GetImage("😀", size));

        [Fact]
        public void Images_AreCachedPerPixelSize()
        {
            var a = EmojiRenderer.GetImage("🚀", 30);
            var b = EmojiRenderer.GetImage("🚀", 30);
            var c = EmojiRenderer.GetImage("🚀", 45);

            Assert.Same(a, b);
            Assert.NotSame(a, c);
            Assert.Equal(45, c!.PixelWidth);
        }

        [Fact]
        public void Cache_IsBoundedLru()
        {
            int old = EmojiTextBlock.CacheCapacity;
            try
            {
                EmojiImageCache.Clear();
                EmojiTextBlock.CacheCapacity = 2;
                var first = EmojiRenderer.GetImage("🍎", 20);
                EmojiRenderer.GetImage("🍐", 20);
                EmojiRenderer.GetImage("🍎", 20); // 🍎 is now the most recently used
                EmojiRenderer.GetImage("🍊", 20); // evicts 🍐

                Assert.Equal(2, EmojiImageCache.Count);
                Assert.True(EmojiImageCache.TryGet(new("🍎", 20), out var kept));
                Assert.Same(first, kept);
                Assert.False(EmojiImageCache.TryGet(new("🍐", 20), out _));
            }
            finally
            {
                EmojiTextBlock.CacheCapacity = old;
            }
        }

        [Fact]
        public void CacheCapacity_RejectsZero() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => EmojiTextBlock.CacheCapacity = 0);

        [Fact]
        public void SetTypeface_RejectsNonFont()
        {
            Assert.Throws<ArgumentException>(() => EmojiFont.SetTypeface(new MemoryStream(new byte[] { 1, 2, 3, 4 })));
            Assert.NotNull(EmojiRenderer.GetImage("😀", 24)); // the bundled font is still in use
        }

        [Fact]
        public void SetTypeface_ReplacesFont_ClearsCache_AndRaisesEvent()
        {
            // Arial has no colour emoji: after switching, emoji cannot be drawn and fall back to text.
            string arial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
            Assert.NotNull(EmojiRenderer.GetImage("😀", 28));
            int raised = 0;
            EventHandler handler = (_, _) => raised++;
            EmojiFont.TypefaceChanged += handler;
            try
            {
                EmojiFont.SetTypeface(arial);
                Assert.Equal(1, raised);
                Assert.Equal(0, EmojiImageCache.Count);
                Assert.Null(EmojiRenderer.GetImage("😀", 28));
            }
            finally
            {
                EmojiFont.ResetToBundled();
                EmojiFont.TypefaceChanged -= handler;
            }
            Assert.Equal(2, raised);
            Assert.NotNull(EmojiRenderer.GetImage("😀", 28));
        }

        [Fact]
        public void EmojiTextBlock_ReplacesEmojiWithImages() => Sta.Run(() =>
        {
            var block = new EmojiTextBlock { FontSize = 20, Text = "Hi 😀 there 🇺🇿!" };

            var inlines = block.Inlines.ToList();
            Assert.Equal(5, inlines.Count);
            Assert.Equal("Hi ", Assert.IsType<Run>(inlines[0]).Text);
            Assert.IsType<InlineUIContainer>(inlines[1]);
            Assert.Equal(" there ", Assert.IsType<Run>(inlines[2]).Text);
            Assert.IsType<InlineUIContainer>(inlines[3]);
            Assert.Equal("!", Assert.IsType<Run>(inlines[4]).Text);
        });

        [Fact]
        public void EmojiTextBlock_RendersAtFontSizeTimesDpi_AndRerendersOnFontSizeChange() => Sta.Run(() =>
        {
            var block = new EmojiTextBlock { FontSize = 20, Text = "😀" };
            double dpi = VisualTreeHelper.GetDpi(block).DpiScaleX;
            var image = (Image)((InlineUIContainer)block.Inlines.Single()).Child;

            Assert.Equal((int)Math.Ceiling(22 * dpi), ((BitmapSource)image.Source).PixelWidth);
            Assert.Equal(((BitmapSource)image.Source).PixelWidth / dpi, image.Width, 6); // shown 1:1

            block.FontSize = 40;
            Assert.Equal((int)Math.Ceiling(42 * dpi), ((BitmapSource)image.Source).PixelWidth);
            Assert.Equal(((BitmapSource)image.Source).PixelWidth / dpi, image.Width, 6);
        });

        [Fact]
        public void EmojiTextBlock_Text_SupportsOneWayAndTwoWayBinding() => Sta.Run(() =>
        {
            var model = new Model { Value = "a 😀" };
            var block = new EmojiTextBlock();
            block.SetBinding(EmojiTextBlock.TextProperty, new Binding(nameof(Model.Value)) { Source = model, Mode = BindingMode.TwoWay });

            Assert.Equal("a 😀", block.Text);
            Assert.Equal(2, block.Inlines.Count);

            model.Value = "b 🚀 c";
            Assert.Equal("b 🚀 c", block.Text);
            Assert.Equal(3, block.Inlines.Count);

            block.Text = "from code 👍";
            Assert.Equal("from code 👍", model.Value);

            var oneWay = new EmojiTextBlock();
            oneWay.SetBinding(EmojiTextBlock.TextProperty, new Binding(nameof(Model.Value)) { Source = model });
            model.Value = "x 🍎";
            Assert.Equal("x 🍎", oneWay.Text);
            Assert.IsType<InlineUIContainer>(oneWay.Inlines.Last());
        });

        [Fact]
        public void TextBlockText_IsRewrittenFromInlines_WhichIsWhyTextIsANewProperty() => Sta.Run(() =>
        {
            // Documents the reason EmojiTextBlock.Text hides TextBlock.Text instead of reusing it.
            var block = new EmojiTextBlock { Text = "a 😀" };
            Assert.Equal("a 😀", block.Text);
            Assert.NotEqual("a 😀", ((TextBlock)block).Text);
        });

        [Fact]
        public void EmojiTextBlock_InlinesSource_SplitsRunsAndKeepsFormatting() => Sta.Run(() =>
        {
            var bold = new Bold(new Run("bold 😀"));
            var block = new EmojiTextBlock { InlinesSource = new Inline[] { new Run("x "), bold } };

            var boldChildren = ((Bold)block.Inlines.Last()).Inlines.ToList();
            Assert.Equal("bold ", Assert.IsType<Run>(boldChildren[0]).Text);
            Assert.IsType<InlineUIContainer>(boldChildren[1]);
        });

        private static bool HasVisiblePixels(BitmapSource image) => AlphaRows(image).Any(r => r > 0);

        private static double OpaqueRowFraction(BitmapSource image) =>
            AlphaRows(image).Count(r => r > 0) / (double)image.PixelHeight;

        /// <summary>Number of non-transparent pixels in each row.</summary>
        private static int[] AlphaRows(BitmapSource image)
        {
            int stride = image.PixelWidth * 4;
            var pixels = new byte[stride * image.PixelHeight];
            image.CopyPixels(pixels, stride, 0);
            var rows = new int[image.PixelHeight];
            for (int y = 0; y < image.PixelHeight; y++)
                for (int x = 0; x < image.PixelWidth; x++)
                    if (pixels[y * stride + x * 4 + 3] > 16)
                        rows[y]++;
            return rows;
        }

        private sealed class Model : INotifyPropertyChanged
        {
            private string _value = "";

            public string Value
            {
                get => _value;
                set { _value = value; OnPropertyChanged(); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string? name = null) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
