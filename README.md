# EmojiRendering

A WPF `TextBlock` that renders colour emoji. WPF's text stack draws emoji in monochrome; `EmojiTextBlock`
instead draws each emoji as a crisp, DPI-aware image with
[SkiaSharp](https://github.com/mono/SkiaSharp) and HarfBuzz, so ZWJ sequences (👨‍👩‍👧‍👦), skin tones (👍🏽), flags (🇺🇿)
and keycaps (1️⃣) come out as single glyphs.

![EmojiTextBlock in action](https://raw.githubusercontent.com/Mumtozbekov/EmojiRendering/master/docs/screen.png)

## Install

```powershell
dotnet add package EmojiRendering.Wpf --prerelease
```

Targets `net8.0-windows` and `net6.0-windows`.

## Usage

```xml
<Window xmlns:emoji="https://github.com/Mumtozbekov/EmojiRendering" ...>
    <StackPanel>
        <emoji:EmojiTextBlock FontSize="20" TextWrapping="Wrap"
                              Text="Shipping on Friday 🚀 tests are green ✅" />

        <!-- Bindings work as usual -->
        <emoji:EmojiTextBlock Text="{Binding Message}" />
    </StackPanel>
</Window>
```

`EmojiTextBlock` derives from `TextBlock`, so `FontSize`, `Foreground`, `TextWrapping`, `TextTrimming` and the rest
apply to the text. Emoji are drawn at `FontSize` × the monitor's DPI scale and are drawn again when the font size,
the DPI (e.g. moving the window to another monitor) or the emoji font changes.

### Rich content

Set `InlinesSource` instead of `Text` to show ready-made inlines (`Run`, `Bold`, `Hyperlink`, `Span`, ...). Emoji
inside every `Run` are replaced by images and the `Run`'s formatting is kept:

```csharp
block.InlinesSource = new Inline[]
{
    new Run("Hello "),
    new Bold(new Run("world 🌍")),
};
```

The attached property `EmojiTextBlock.IsEmojiHidden` hides the emoji images inside an inline (e.g. a spoiler)
while keeping their space, and `RefreshEmoji()` processes Runs added to `Inlines` later.

### Detecting emoji yourself

```csharp
bool any = EmojiText.ContainsEmoji(text);
foreach (var segment in EmojiText.Split(text))
    Console.WriteLine($"{segment.IsEmoji}: {segment.Content}");
```

### Using another emoji font

The package bundles a colour emoji font that is loaded on first use. To use a different one (Noto Color Emoji,
Twemoji, Fluent, ...), set it once at startup:

```csharp
EmojiFont.SetTypeface(@"C:\Fonts\NotoColorEmoji.ttf");
// or
EmojiFont.SetTypeface(stream);
// back to the bundled font
EmojiFont.ResetToBundled();
```

Changing the font clears the image cache and re-renders every loaded `EmojiTextBlock`. The font must have colour
glyphs (sbix, CBDT/CBLC or COLR) and ligatures for multi-code-point emoji; an emoji it cannot draw is shown as
plain text.

### Cache

Rendered images are shared by all controls in a least-recently-used cache, keyed by emoji and pixel size.
The default capacity is 512 images:

```csharp
EmojiTextBlock.CacheCapacity = 2048;
```

## Known limitations

- **`Text` hides `TextBlock.Text`.** `TextBlock` rewrites its own `Text` from its inlines, so `EmojiTextBlock` has
  its own `Text` property. Setting `Text` through a `TextBlock` reference, or a style setter targeting
  `TextBlock.Text`, bypasses emoji rendering.
- **Emoji are images.** They are laid out as `InlineUIContainer`s sized `FontSize + 2` and centred on the line;
  they do not take part in text trimming as characters, and `TextBlock.Text` no longer contains them.
- **`InlinesSource` moves the inlines** into the control, so a collection can be shown by one control at a time,
  and a `Run` containing emoji is replaced by pieces (put event handlers on a parent `Span`).
- **SkiaSharp 2.88.** The package uses SkiaSharp 2.88.9; an app can load only one SkiaSharp version, so it cannot
  be combined with packages that require SkiaSharp 3.x.
- **Package size.** The bundled font (~14 MB) is embedded in the DLL, once per target framework.
- Windows only (WPF).

## Font licensing

> **TODO:** The bundled font and its license are still being decided. Before using this package in a
> product, check the terms of the font you ship, or supply your own font with `EmojiFont.SetTypeface`.

## Building

```powershell
dotnet build -c Release
dotnet test -c Release
dotnet pack src/EmojiRendering -c Release -o artifacts
```

The sample app is in `samples/EmojiRendering.Sample`.

## Credits

- The bundled emoji font (Apple font) is by [FrayxRulez](https://github.com/FrayxRulez).
- Rendering by [SkiaSharp](https://github.com/mono/SkiaSharp) and [HarfBuzzSharp](https://github.com/mono/SkiaSharp).

⭐️ If you like this project, star the repository and contribute!
