namespace Lumen;

public static class Fonts
{
    // Android and minimal Linux installations may not have CJK fonts. Keep Inter for
    // Latin and Cyrillic, then use an offline typeface for kana and Han characters.
    public static AppBuilder WithLumenFonts(this AppBuilder builder, string source = "avares://Lumen/Assets/Fonts#Noto Sans CJK SC") =>
        builder.WithInterFont().With(new FontManagerOptions
        {
            FontFallbacks = [new FontFallback
            {
                FontFamily = new FontFamily(source),
                UnicodeRange = UnicodeRange.Parse("U+2E80-9FFF,U+F900-FAFF,U+FF00-FFEF")
            }]
        });
}
