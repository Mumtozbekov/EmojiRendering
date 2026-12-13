using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace EmojiRendering.Sample
{
    public partial class MainWindow : Window
    {
        private static readonly string[] Samples = { "🍕", "🦄", "🌈", "🎸", "🧠", "🫶🏼", "🇺🇿", "🧑‍🚀", "3️⃣", "🐙" };
        private readonly Random _random = new();

        public MainWindow()
        {
            InitializeComponent();
            OnRandomClick(this, new RoutedEventArgs());

            RichTarget.InlinesSource = new Inline[]
            {
                new Run("Bold, italic and links keep their formatting: "),
                new Bold(new Run("bold 💪 ")),
                new Italic(new Run("italic 🌀 ")),
                new Run("coloured 🍓") { Foreground = Brushes.Crimson },
            };
        }

        private void OnRandomClick(object sender, RoutedEventArgs e) =>
            CodeTarget.Text = $"Picked: {Samples[_random.Next(Samples.Length)]}";
    }
}
