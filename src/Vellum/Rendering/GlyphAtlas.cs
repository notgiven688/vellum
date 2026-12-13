using System.Text;
using Vellum;

namespace Vellum.Rendering;

internal readonly struct GlyphInfo
{
    // Texel edges stay fixed when the backing texture grows.
    public readonly float Left, Top, Right, Bottom;
    // Size of the glyph bitmap in logical UI units
    public readonly float Width, Height;
    // Offset from pen position to top-left of bitmap in logical UI units
    public readonly float OffsetX, OffsetY;
    // How far to advance the pen after this glyph
    public readonly float AdvanceWidth;

    public GlyphInfo(float left, float top, float right, float bottom,
                     float width, float height, float offsetX, float offsetY,
                     float advanceWidth)
    {
        Left = left; Top = top; Right = right; Bottom = bottom;
        Width = width; Height = height;
        OffsetX = offsetX; OffsetY = offsetY;
        AdvanceWidth = advanceWidth;
    }
}

/// <summary>
/// Packs glyphs for a given font + size into a single RGBA texture atlas.
/// Rasterize new glyphs as needed and upload the assembled texture once before rendering.
/// </summary>
internal sealed class GlyphAtlas
{
    private readonly Dictionary<int, GlyphInfo> _glyphs = new();
    private readonly Dictionary<int, ResolvedGlyph> _glyphIndices = new();
    private readonly Dictionary<long, float> _kernAdvances = new();
    private readonly FontSource[] _sources;
    private readonly float _rasterScale;
    private readonly FontVMetrics _scaledVMetrics;
    private GlyphInfo? _missingGlyph;
    private byte[] _pixels = [];
    private const int Padding = 1;
    private int _nextX = Padding, _nextY = Padding, _rowHeight;


    public int TextureId { get; private set; } = -1;
    public int AtlasWidth { get; private set; }
    public int AtlasHeight { get; private set; }
    public bool IsLcd { get; }
    public bool NeedsUpload { get; private set; }
    public int LastUsedFrame { get; set; }

    public GlyphAtlas(TrueTypeFont font, float pixelHeight, float rasterScale = 1f, bool lcd = true)
        : this(UiFont.From(font), pixelHeight, rasterScale, lcd)
    {
    }

    public GlyphAtlas(UiFont font, float pixelHeight, float rasterScale = 1f, bool lcd = true)
    {
        ArgumentNullException.ThrowIfNull(font);
        _rasterScale = MathF.Max(1f, rasterScale);
        _sources = new FontSource[font.Sources.Length];
        for (int i = 0; i < _sources.Length; i++)
        {
            UiFontSource source = font.Sources[i];
            float fontScale = source.Font.ScaleForPixelHeight(pixelHeight * _rasterScale * source.Scale);
            _sources[i] = new FontSource(source.Font, fontScale, fontScale / _rasterScale, source.OffsetX, source.OffsetY);
        }

        var vm = _sources[0].Font.GetFontVMetrics();
        _scaledVMetrics = new FontVMetrics(
            vm.Ascent * _sources[0].LogicalScale,
            vm.Descent * _sources[0].LogicalScale,
            vm.LineGap * _sources[0].LogicalScale);
        IsLcd = lcd;
    }

    public void EnsureGlyphs(IEnumerable<int> codepoints)
    {
        foreach (int codepoint in codepoints)
            EnsureGlyph(codepoint);
    }

    public void EnsureGlyphsForText(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
            if (rune.Value is not ('\r' or '\n'))
                EnsureGlyph(rune.Value);
    }

    private void EnsureGlyph(int codepoint)
    {
        if (_glyphs.ContainsKey(codepoint)) return;

        var glyph = GetGlyphIndex(codepoint);
        // All unsupported codepoints share the first font's missing-glyph image.
        if (glyph.GlyphIndex == 0 && _missingGlyph is { } missing)
        {
            _glyphs.Add(codepoint, missing);
            return;
        }

        var source = _sources[glyph.SourceIndex];
        byte[]? bitmap = IsLcd
            ? source.Font.RasterizeGlyphLcd(glyph.GlyphIndex, source.FontScale, out int w, out int h, out int ox, out int oy)
            : source.Font.RasterizeGlyph(glyph.GlyphIndex, source.FontScale, out w, out h, out ox, out oy);
        var metrics = source.Font.GetScaledGlyphMetrics(glyph.GlyphIndex, source.FontScale);
        int x = 0, y = 0;
        if (bitmap != null && w > 0 && h > 0)
        {
            (x, y) = Pack(bitmap, w, h);
            NeedsUpload = true;
        }
        else
        {
            w = h = 0;
        }

        var info = new GlyphInfo(x, y, x + w, y + h,
            w / _rasterScale, h / _rasterScale,
            ox / _rasterScale + source.OffsetX, oy / _rasterScale + source.OffsetY,
            metrics.AdvanceWidth / _rasterScale);
        _glyphs.Add(codepoint, info);
        if (glyph.GlyphIndex == 0) _missingGlyph = info;
    }

    // Existing commands can still reference the old texture until EndFrame.
    public void Upload(IRenderer renderer, List<int>? retiredTextures = null)
    {
        if (!NeedsUpload) return;
        int previous = TextureId;
        TextureId = renderer.CreateTexture(_pixels, AtlasWidth, AtlasHeight);
        NeedsUpload = false;
        if (previous > 0)
        {
            if (retiredTextures != null) retiredTextures.Add(previous);
            else renderer.DestroyTexture(previous);
        }
    }

    public void Destroy(IRenderer renderer)
    {
        if (TextureId > 0) renderer.DestroyTexture(TextureId);
        TextureId = -1;
        AtlasWidth = AtlasHeight = _rowHeight = 0;
        _nextX = _nextY = Padding;
        NeedsUpload = false;
        _pixels = [];
        _missingGlyph = null;
        _glyphs.Clear();
        _glyphIndices.Clear();
        _kernAdvances.Clear();
    }

    public bool TryGetGlyph(int codepoint, out GlyphInfo info) =>
        _glyphs.TryGetValue(codepoint, out info);

    public float GetKernAdvance(int cp1, int cp2)
    {
        long key = ((long)cp1 << 32) | (uint)cp2;
        if (_kernAdvances.TryGetValue(key, out float advance))
            return advance;

        ResolvedGlyph g1 = GetGlyphIndex(cp1);
        ResolvedGlyph g2 = GetGlyphIndex(cp2);
        advance = g1.GlyphIndex == 0 || g2.GlyphIndex == 0 || g1.SourceIndex != g2.SourceIndex
            ? 0f
            : _sources[g1.SourceIndex].Font.GetKernAdvance(g1.GlyphIndex, g2.GlyphIndex) * _sources[g1.SourceIndex].LogicalScale;
        _kernAdvances[key] = advance;
        return advance;
    }

    public FontVMetrics GetScaledVMetrics() => _scaledVMetrics;

    private ResolvedGlyph GetGlyphIndex(int codepoint)
    {
        if (_glyphIndices.TryGetValue(codepoint, out ResolvedGlyph glyph))
            return glyph;

        for (int i = 0; i < _sources.Length; i++)
        {
            int glyphIndex = _sources[i].Font.FindGlyphIndex(codepoint);
            if (glyphIndex != 0)
            {
                glyph = new ResolvedGlyph(i, glyphIndex);
                _glyphIndices[codepoint] = glyph;
                return glyph;
            }
        }

        glyph = new ResolvedGlyph(0, 0);
        _glyphIndices[codepoint] = glyph;
        return glyph;
    }

    private readonly struct FontSource
    {
        public readonly TrueTypeFont Font;
        public readonly float FontScale;
        public readonly float LogicalScale;
        public readonly float OffsetX;
        public readonly float OffsetY;

        public FontSource(TrueTypeFont font, float fontScale, float logicalScale, float offsetX, float offsetY)
        {
            Font = font;
            FontScale = fontScale;
            LogicalScale = logicalScale;
            OffsetX = offsetX;
            OffsetY = offsetY;
        }
    }

    private readonly struct ResolvedGlyph
    {
        public readonly int SourceIndex;
        public readonly int GlyphIndex;

        public ResolvedGlyph(int sourceIndex, int glyphIndex)
        {
            SourceIndex = sourceIndex;
            GlyphIndex = glyphIndex;
        }
    }

    // Append to shelves without moving old glyphs. Cached layouts can therefore
    // keep their texel coordinates even after a resize.
    private (int X, int Y) Pack(byte[] bitmap, int w, int h)
    {
        int width = Math.Max(512, AtlasWidth);
        while (width < w + 2 * Padding) width = checked(width * 2);
        if (_nextX + w + Padding > width)
        {
            _nextX = Padding;
            _nextY += _rowHeight + Padding;
            _rowHeight = 0;
        }

        int height = Math.Max(32, AtlasHeight);
        while (height < _nextY + h + Padding) height = checked(height * 2);
        while (height > width * 4) width = checked(width * 2);
        if (width != AtlasWidth || height != AtlasHeight)
        {
            var pixels = new byte[checked(width * height * 4)];
            for (int row = 0; row < AtlasHeight; row++)
                _pixels.AsSpan(row * AtlasWidth * 4, AtlasWidth * 4).CopyTo(pixels.AsSpan(row * width * 4));
            _pixels = pixels;
            AtlasWidth = width;
            AtlasHeight = height;
        }

        int x = _nextX, y = _nextY;
        _nextX += w + Padding;
        _rowHeight = Math.Max(_rowHeight, h);
        for (int row = 0; row < h; row++)
        {
            var dst = _pixels.AsSpan(((y + row) * width + x) * 4, w * 4);
            if (IsLcd)
            {
                bitmap.AsSpan(row * w * 4, w * 4).CopyTo(dst);
                continue;
            }

            dst.Fill(255);
            for (int col = 0; col < w; col++)
                dst[col * 4 + 3] = AdjustGrayscaleCoverage(bitmap[row * w + col]);
        }
        return (x, y);
    }

    private static byte AdjustGrayscaleCoverage(byte coverage)
    {
        if (coverage is 0 or 255) return coverage;

        float normalized = coverage / 255f;
        return (byte)(MathF.Pow(normalized, 1f / 1.45f) * 255f + 0.5f);
    }
}
