using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;

namespace Lumen.Droid;

// The APK contains one font asset shared by all processor architectures.
// Load it on demand, even on Android images without any CJK system fonts.
internal sealed class CjkFontCollection : FontCollectionBase
{
    internal const string Source = "fonts:LumenCjk#Noto Sans CJK SC";
    public override Uri Key { get; } = new("fonts:LumenCjk");
    private readonly FontFamily family = new(Source);
    private Lazy<IGlyphTypeface?>? typeface;
    public override int Count => 1;
    public override FontFamily this[int index] => index == 0 ? family : throw new ArgumentOutOfRangeException(nameof(index));
    public override IEnumerator<FontFamily> GetEnumerator() { yield return family; }

    public override void Initialize(IFontManagerImpl manager)
    {
        typeface = new Lazy<IGlyphTypeface?>(() =>
        {
            using var stream = Android.App.Application.Context.Assets!.Open("NotoSansCJKsc-Regular.otf");
            using var buffer = new MemoryStream(16437364);
            stream.CopyTo(buffer);
            buffer.Position = 0;
            return manager.TryCreateGlyphTypeface(buffer, FontSimulations.None, out var glyphs) ? glyphs : null;
        });
    }

    public override bool TryGetGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
        FontStretch stretch, [NotNullWhen(true)] out IGlyphTypeface? glyphTypeface)
    {
        glyphTypeface = typeface?.Value;
        return glyphTypeface != null;
    }
}
