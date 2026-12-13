using System.Diagnostics;
using System.Windows.Media.Imaging;

using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace EmojiRendering
{
    /// <summary>Draws one emoji into a square bitmap with the current <see cref="EmojiFont"/>.</summary>
    internal static class EmojiRenderer
    {
        // Larger requests are a bug or a 4000 pt font; either way, not worth tens of megabytes per image.
        private const int MaxPixelSize = 1024;

        /// <summary>
        /// The emoji as a <paramref name="pixelSize"/> × <paramref name="pixelSize"/> image, from the cache if it
        /// was drawn before; null if the font cannot draw it (the caller then shows it as text).
        /// </summary>
        /// <param name="emoji">One emoji grapheme cluster.</param>
        /// <param name="pixelSize">Width and height of the image in device pixels.</param>
        /// <param name="dpiScale">Only sets the bitmap's DPI metadata, so its natural size is in DIPs.</param>
        public static BitmapSource? GetImage(string emoji, int pixelSize, double dpiScale = 1.0)
        {
            if (string.IsNullOrEmpty(emoji) || pixelSize <= 0 || pixelSize > MaxPixelSize)
                return null;

            var key = new EmojiImageCache.Key(emoji, pixelSize);
            if (EmojiImageCache.TryGet(key, out var cached))
                return cached;

            return EmojiFont.WithFont((typeface, shaper) =>
            {
                // Checked again under the font lock: another thread may have drawn it meanwhile.
                if (EmojiImageCache.TryGet(key, out var image))
                    return image;

                try
                {
                    image = Render(emoji, pixelSize, dpiScale, typeface, shaper);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning($"EmojiRendering: could not render '{emoji}' at {pixelSize}px: {ex}");
                    image = null;
                }
                // Added under the font lock, so an image drawn with a font that is being replaced is never cached.
                EmojiImageCache.Add(key, image);
                return image;
            });
        }

        private static BitmapSource? Render(string emoji, int pixelSize, double dpiScale, SKTypeface typeface, SKShaper shaper)
        {
            // Colour glyphs (sbix/CBDT/COLR) ignore the paint colour; it would only show if the font had a
            // monochrome outline for the emoji, which is acceptable for a fallback.
            using var paint = new SKPaint
            {
                Typeface = typeface,
                TextSize = pixelSize,
                IsAntialias = true,
                Color = SKColors.Black,
                FilterQuality = SKFilterQuality.High, // sbix glyphs are bitmaps that get scaled
            };

            // Drawing the string directly maps every code point to its own glyph: 👍🏽 became 👍 + a colour swatch,
            // ❤️ a heart + a missing glyph, flags two letters. Shaping applies the font's ligatures first.
            var shaped = shaper.Shape(emoji, paint);
            int count = shaped.Codepoints.Length;
            if (count == 0)
                return null;

            var glyphs = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                if (shaped.Codepoints[i] == 0)
                    return null; // .notdef: the font cannot draw it
                glyphs[i] = (ushort)shaped.Codepoints[i];
            }

            using var font = new SKFont(typeface, pixelSize) { Edging = SKFontEdging.Antialias, Subpixel = true };
            var glyphBounds = new SKRect[count];
            font.GetGlyphWidths(glyphs, new float[count], glyphBounds, null);

            var bounds = SKRect.Empty;
            for (int i = 0; i < count; i++)
            {
                var r = glyphBounds[i];
                r.Offset(shaped.Points[i]);
                bounds = bounds.IsEmpty ? r : SKRect.Union(bounds, r);
            }
            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
                return null;

            using var builder = new SKTextBlobBuilder();
            var run = builder.AllocatePositionedRun(font, count);
            glyphs.AsSpan().CopyTo(run.GetGlyphSpan());
            shaped.Points.AsSpan().CopyTo(run.GetPositionSpan());
            using var blob = builder.Build();
            if (blob == null)
                return null;

            using var bitmap = new SKBitmap(new SKImageInfo(pixelSize, pixelSize, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                // Fit the glyph's ink box into the square and centre it. Translating by bounds.Left/Top (not only
                // sizing by bounds.Right) keeps glyphs that start left of the origin from being clipped.
                float scale = Math.Min(pixelSize / bounds.Width, pixelSize / bounds.Height);
                canvas.Translate(pixelSize / 2f, pixelSize / 2f);
                canvas.Scale(scale);
                canvas.Translate(-bounds.MidX, -bounds.MidY);
                canvas.DrawText(blob, 0, 0, paint);
                canvas.Flush();
            }

            return bitmap.ToBitmapSource(96 * dpiScale);
        }
    }
}
