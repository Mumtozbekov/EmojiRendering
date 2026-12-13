using System.Windows.Media.Imaging;

namespace EmojiRendering
{
    /// <summary>
    /// Rendered emoji images, keyed by emoji and size in device pixels (an image for one size looks blurry at
    /// another, and the same font size needs more pixels on a high-DPI monitor). Bounded least-recently-used:
    /// a chat history can contain thousands of distinct emoji/size pairs. Failures are cached too (as null),
    /// so text the font cannot draw is not shaped again on every layout.
    /// </summary>
    internal static class EmojiImageCache
    {
        internal readonly record struct Key(string Emoji, int PixelSize);

        private sealed record Entry(Key Key, BitmapSource? Image);

        private static readonly object Gate = new();
        private static readonly Dictionary<Key, LinkedListNode<Entry>> Map = new();
        private static readonly LinkedList<Entry> Order = new(); // most recently used first
        private static int _capacity = 512;

        public static int Capacity
        {
            get => Volatile.Read(ref _capacity);
            set
            {
                if (value < 1)
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The cache must hold at least one image.");
                lock (Gate)
                {
                    _capacity = value;
                    Trim();
                }
            }
        }

        public static int Count
        {
            get { lock (Gate) return Map.Count; }
        }

        public static bool TryGet(Key key, out BitmapSource? image)
        {
            lock (Gate)
            {
                if (Map.TryGetValue(key, out var node))
                {
                    Order.Remove(node);
                    Order.AddFirst(node);
                    image = node.Value.Image;
                    return true;
                }
            }
            image = null;
            return false;
        }

        public static void Add(Key key, BitmapSource? image)
        {
            lock (Gate)
            {
                if (Map.TryGetValue(key, out var existing))
                    Order.Remove(existing);
                var node = Order.AddFirst(new Entry(key, image));
                Map[key] = node;
                Trim();
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                Map.Clear();
                Order.Clear();
            }
        }

        private static void Trim()
        {
            while (Map.Count > _capacity && Order.Last is { } last)
            {
                Order.RemoveLast();
                Map.Remove(last.Value.Key);
            }
        }
    }
}
