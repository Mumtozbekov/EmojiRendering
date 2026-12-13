using System.Windows.Media.Imaging;

using SkiaSharp;

namespace EmojiRendering
{
    internal static class SkiaExtensions
    {
        public static BitmapSource ToWpfImageSource(this SKImage skImage)
        {
            using var data = skImage.Encode();
            using var stream = data.AsStream();
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze(); // Allow cross-thread access
            return bitmap;
        }
    }
}
