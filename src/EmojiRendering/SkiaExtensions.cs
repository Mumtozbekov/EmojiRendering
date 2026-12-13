using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using SkiaSharp;

namespace EmojiRendering
{
    internal static class SkiaExtensions
    {
        /// <summary>
        /// Copies the pixels of a premultiplied BGRA bitmap (the same layout as WPF's Pbgra32) into a frozen
        /// <see cref="WriteableBitmap"/>. No PNG encode + decode: that made the first scroll through a list of
        /// thousands of emoji stutter.
        /// </summary>
        public static BitmapSource ToBitmapSource(this SKBitmap bitmap, double dpi)
        {
            if (bitmap.ColorType != SKColorType.Bgra8888 || bitmap.AlphaType != SKAlphaType.Premul)
                throw new ArgumentException("Expected a premultiplied BGRA bitmap.", nameof(bitmap));

            var image = new WriteableBitmap(bitmap.Width, bitmap.Height, dpi, dpi, PixelFormats.Pbgra32, null);
            image.WritePixels(new Int32Rect(0, 0, bitmap.Width, bitmap.Height), bitmap.GetPixels(), bitmap.ByteCount, bitmap.RowBytes);
            image.Freeze(); // usable from any thread, and WPF does not have to track changes
            return image;
        }
    }
}
