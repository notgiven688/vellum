using System.Reflection;

namespace Vellum;

/// <summary>
/// Bundled fonts shipped with Vellum.
/// </summary>
public static class UiFonts
{
    private static readonly Lazy<TrueTypeFont> s_defaultSans = new(() => LoadFont("OpenSans-Regular.ttf"));
    private static readonly Lazy<TrueTypeFont> s_defaultSansBold = new(() => LoadFont("OpenSans-Bold.ttf"));
    private static readonly Lazy<TrueTypeFont> s_materialSymbols = new(() => LoadFont("MaterialSymbolsOutlined.ttf"));

    /// <summary>
    /// Open Sans Regular, used when both <see cref="Ui.Font"/> and <see cref="Ui.FontStack"/> are unset.
    /// </summary>
    public static TrueTypeFont DefaultSans => s_defaultSans.Value;

    /// <summary>
    /// Open Sans Bold. Assign it to <see cref="Ui.Font"/> or use it as the primary source in a font stack.
    /// </summary>
    public static TrueTypeFont DefaultSansBold => s_defaultSansBold.Value;

    /// <summary>
    /// Embedded Google Material Symbols Outlined font for monochrome icon glyphs.
    /// Use Material Symbols codepoints, typically through <see cref="UiFont.Merge(UiFontSource[])"/>; ligature names require OpenType shaping support.
    /// </summary>
    public static TrueTypeFont MaterialSymbols => s_materialSymbols.Value;

    private static TrueTypeFont LoadFont(string fileName)
    {
        string resourceName = $"Vellum.Assets.Fonts.{fileName}";
        Assembly assembly = typeof(UiFonts).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded font resource '{resourceName}' was not found.");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return new TrueTypeFont(data);
    }
}
