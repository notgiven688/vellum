using System.Numerics;
using System.Runtime.InteropServices;
using Vellum;

namespace Vellum.Rendering;

/// <summary>
/// Tessellates high-level shapes into a shared vertex/index list plus
/// draw commands grouped by texture and clip rect.
/// </summary>
internal sealed class Painter
{
    public const int SolidTextureId = RenderTextureIds.Solid;
    private const int MaxCachedCornerSegments = 12;

    private static readonly Vector2[][] s_cornerArcPoints = BuildCornerArcPoints();

    private readonly RenderList _renderList;
    private readonly List<ClipRect> _clipStack = new();
    private readonly List<Vector2> _outerPoints = new();
    private readonly List<Vector2> _innerPoints = new();
    private readonly List<Vector2> _trianglePoints = new();

    public Painter()
        : this(new RenderList())
    {
    }

    public Painter(RenderList renderList)
    {
        _renderList = renderList;
    }

    public RenderList RenderList => _renderList;

    public void Clear()
    {
        _renderList.Clear();
        _clipStack.Clear();
    }

    public void Append(RenderList other)
    {
        var vertices = other.Vertices;
        var indices = other.Indices;
        var commands = other.Commands;
        if (vertices.IsEmpty || indices.IsEmpty || commands.IsEmpty)
            return;

        uint vertexBase = (uint)_renderList.VertexBuffer.Count;
        int indexBase = _renderList.IndexBuffer.Count;
        _renderList.VertexBuffer.AddRange(vertices);
        _renderList.IndexBuffer.AddRange(indices);
        if (vertexBase != 0)
        {
            var appended = CollectionsMarshal.AsSpan(_renderList.IndexBuffer)[indexBase..];
            for (int i = 0; i < appended.Length; i++)
                appended[i] += vertexBase;
        }

        _renderList.CommandBuffer.EnsureCapacity(_renderList.CommandBuffer.Count + commands.Length);
        int pending = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            var command = commands[i];
            GlyphAtlas? atlas = null;
            if (pending < other.PendingGlyphs.Count && other.PendingGlyphs[pending].CommandIndex == i)
                atlas = other.PendingGlyphs[pending++].Atlas;
            AppendExistingCommand(command with { IndexOffset = command.IndexOffset + indexBase }, atlas);
        }
    }

    public void CopyClipStackTo(Painter other)
    {
        other._clipStack.Clear();
        other._clipStack.AddRange(_clipStack);
    }

    public void PushClip(float x, float y, float width, float height)
    {
        var next = new ClipRect(x, y, MathF.Max(0, width), MathF.Max(0, height));
        if (_clipStack.Count > 0)
            next = _clipStack[^1].Intersect(next);

        _clipStack.Add(next);
    }

    public void PopClip()
    {
        if (_clipStack.Count == 0)
            throw new InvalidOperationException("Painter.PopClip called with an empty clip stack.");

        _clipStack.RemoveAt(_clipStack.Count - 1);
    }

    public bool IntersectsCurrentClip(float x, float y, float width, float height)
    {
        if (width <= 0 || height <= 0)
            return false;

        if (_clipStack.Count == 0)
            return true;

        return Intersects(_clipStack[^1], x, y, width, height);
    }

    public void DrawRect(
        float x,
        float y,
        float width,
        float height,
        Color fill,
        Color stroke = default,
        float strokeWidth = 0f,
        float radius = 0f)
    {
        if (fill.A > 0)
            FillRect(x, y, width, height, fill, radius);

        if (stroke.A > 0 && strokeWidth > 0)
            StrokeRect(x, y, width, height, stroke, strokeWidth, radius);
    }

    public void FillRect(float x, float y, float width, float height, Color color, float radius = 0f)
    {
        if (width <= 0 || height <= 0 || color.A == 0)
            return;
        if (!IntersectsCurrentClip(x, y, width, height))
            return;

        if (radius <= 0.01f)
        {
            AddQuad(
                new Vector2(x, y),
                new Vector2(x + width, y),
                new Vector2(x + width, y + height),
                new Vector2(x, y + height),
                color,
                SolidTextureId,
                lcd: false);
            return;
        }

        BuildRoundedRectPoints(_outerPoints, x, y, width, height, radius);
        AddConvexPolygon(_outerPoints, color, SolidTextureId, lcd: false);
    }

    public void FillGradientRect(
        float x,
        float y,
        float width,
        float height,
        Color topLeft,
        Color topRight,
        Color bottomRight,
        Color bottomLeft)
    {
        if (width <= 0 || height <= 0 ||
            (topLeft.A == 0 && topRight.A == 0 && bottomRight.A == 0 && bottomLeft.A == 0))
        {
            return;
        }
        if (!IntersectsCurrentClip(x, y, width, height))
            return;

        AddQuad(
            new Vector2(x, y),
            new Vector2(x + width, y),
            new Vector2(x + width, y + height),
            new Vector2(x, y + height),
            topLeft,
            topRight,
            bottomRight,
            bottomLeft,
            SolidTextureId,
            lcd: false);
    }

    public void StrokeRect(float x, float y, float width, float height, Color color, float strokeWidth, float radius = 0f)
    {
        if (width <= 0 || height <= 0 || color.A == 0 || strokeWidth <= 0)
            return;
        if (!IntersectsCurrentClip(x, y, width, height))
            return;

        strokeWidth = MathF.Max(0, strokeWidth);
        if (strokeWidth * 2 >= width || strokeWidth * 2 >= height)
        {
            FillRect(x, y, width, height, color, radius);
            return;
        }

        BuildRoundedRectPoints(_outerPoints, x, y, width, height, radius);
        int segments = _outerPoints.Count / 4;
        BuildRoundedRectPoints(
            _innerPoints,
            x + strokeWidth,
            y + strokeWidth,
            width - strokeWidth * 2,
            height - strokeWidth * 2,
            MathF.Max(0, radius - strokeWidth),
            segments);
        AddRing(_outerPoints, _innerPoints, color, SolidTextureId, lcd: false);
    }

    public void AddTexturedQuad(
        float x,
        float y,
        float width,
        float height,
        int textureId,
        float u0,
        float v0,
        float u1,
        float v1,
        Color tint,
        bool lcd = false)
    {
        if (width <= 0 || height <= 0 || tint.A == 0)
            return;
        if (!IntersectsCurrentClip(x, y, width, height))
            return;

        AddQuad(
            new Vector2(x, y),
            new Vector2(x + width, y),
            new Vector2(x + width, y + height),
            new Vector2(x, y + height),
            tint,
            textureId,
            lcd,
            new Vector2(u0, v0),
            new Vector2(u1, v0),
            new Vector2(u1, v1),
            new Vector2(u0, v1));
    }

    public void AddTexturedGlyphRun(
        ReadOnlySpan<TextGlyphPlacement> glyphs,
        float x,
        float y,
        GlyphAtlas atlas,
        Color tint,
        float snapScale)
    {
        if (glyphs.Length == 0 || tint.A == 0)
            return;

        bool hasClip = _clipStack.Count > 0;
        ClipRect clip = hasClip ? _clipStack[^1] : default;
        if (hasClip && (clip.Width <= 0 || clip.Height <= 0))
            return;

        snapScale = MathF.Max(1f, snapScale);
        int indexOffset = _renderList.IndexBuffer.Count;
        int indexCount = 0;
        // A dirty atlas can grow again before submission. Leave those UVs in
        // texels until the final texture dimensions are known.
        bool pending = atlas.NeedsUpload;
        float u = pending ? 1f : 1f / atlas.AtlasWidth;
        float v = pending ? 1f : 1f / atlas.AtlasHeight;

        for (int i = 0; i < glyphs.Length; i++)
        {
            var placement = glyphs[i];
            var glyph = placement.Glyph;
            if (glyph.Width <= 0 || glyph.Height <= 0)
                continue;

            float glyphX = SnapToDevicePixel(x + placement.X, snapScale);
            float glyphY = SnapToDevicePixel(y + placement.Y, snapScale);
            if (hasClip && !Intersects(clip, glyphX, glyphY, glyph.Width, glyph.Height))
                continue;

            AddTexturedQuadGeometry(
                glyphX,
                glyphY,
                glyph.Width,
                glyph.Height,
                glyph.Left * u,
                glyph.Top * v,
                glyph.Right * u,
                glyph.Bottom * v,
                tint);
            indexCount += 6;
        }

        if (indexCount > 0)
            AppendExistingCommand(new DrawCommand(pending ? -1 : atlas.TextureId, indexOffset,
                indexCount, clip, hasClip, atlas.IsLcd), pending ? atlas : null);
    }

    public void ResolveGlyphTextures()
    {
        if (_renderList.PendingGlyphs.Count == 0) return;
        var vertices = CollectionsMarshal.AsSpan(_renderList.VertexBuffer);
        foreach (var (index, atlas) in _renderList.PendingGlyphs)
        {
            var command = _renderList.CommandBuffer[index];
            _renderList.CommandBuffer[index] = command with { TextureId = atlas.TextureId };
            var scale = new Vector2(1f / atlas.AtlasWidth, 1f / atlas.AtlasHeight);
            // Each glyph contributes four contiguous vertices and six indices.
            int first = (int)_renderList.IndexBuffer[command.IndexOffset];
            foreach (ref var vertex in vertices.Slice(first, command.IndexCount / 6 * 4))
                vertex = vertex with { Uv = vertex.Uv * scale };
        }
        _renderList.PendingGlyphs.Clear();
    }

    public void FillTriangle(Vector2 a, Vector2 b, Vector2 c, Color color, int textureId = SolidTextureId, bool lcd = false)
    {
        if (color.A == 0)
            return;

        _trianglePoints.Clear();
        _trianglePoints.Add(a);
        _trianglePoints.Add(b);
        _trianglePoints.Add(c);
        AddConvexPolygon(_trianglePoints, color, textureId, lcd);
    }

    private void AddQuad(
        Vector2 topLeft,
        Vector2 topRight,
        Vector2 bottomRight,
        Vector2 bottomLeft,
        Color color,
        int textureId,
        bool lcd,
        Vector2? uvTopLeft = null,
        Vector2? uvTopRight = null,
        Vector2? uvBottomRight = null,
        Vector2? uvBottomLeft = null)
    {
        int indexOffset = _renderList.IndexBuffer.Count;
        uint vertexBase = (uint)_renderList.VertexBuffer.Count;

        var vertices = AddUninitialized(_renderList.VertexBuffer, 4);
        vertices[0] = new DrawVertex(topLeft, uvTopLeft ?? Vector2.Zero, color);
        vertices[1] = new DrawVertex(topRight, uvTopRight ?? Vector2.Zero, color);
        vertices[2] = new DrawVertex(bottomRight, uvBottomRight ?? Vector2.Zero, color);
        vertices[3] = new DrawVertex(bottomLeft, uvBottomLeft ?? Vector2.Zero, color);

        var indices = AddUninitialized(_renderList.IndexBuffer, 6);
        indices[0] = vertexBase;
        indices[1] = vertexBase + 3;
        indices[2] = vertexBase + 2;
        indices[3] = vertexBase;
        indices[4] = vertexBase + 2;
        indices[5] = vertexBase + 1;

        AppendCommand(textureId, lcd, indexOffset, 6);
    }

    private void AddTexturedQuadGeometry(
        float x,
        float y,
        float width,
        float height,
        float u0,
        float v0,
        float u1,
        float v1,
        Color tint)
    {
        uint vertexBase = (uint)_renderList.VertexBuffer.Count;

        var vertices = AddUninitialized(_renderList.VertexBuffer, 4);
        vertices[0] = new DrawVertex(new Vector2(x, y), new Vector2(u0, v0), tint);
        vertices[1] = new DrawVertex(new Vector2(x + width, y), new Vector2(u1, v0), tint);
        vertices[2] = new DrawVertex(new Vector2(x + width, y + height), new Vector2(u1, v1), tint);
        vertices[3] = new DrawVertex(new Vector2(x, y + height), new Vector2(u0, v1), tint);

        var indices = AddUninitialized(_renderList.IndexBuffer, 6);
        indices[0] = vertexBase;
        indices[1] = vertexBase + 3;
        indices[2] = vertexBase + 2;
        indices[3] = vertexBase;
        indices[4] = vertexBase + 2;
        indices[5] = vertexBase + 1;
    }

    private void AddQuad(
        Vector2 topLeft,
        Vector2 topRight,
        Vector2 bottomRight,
        Vector2 bottomLeft,
        Color topLeftColor,
        Color topRightColor,
        Color bottomRightColor,
        Color bottomLeftColor,
        int textureId,
        bool lcd,
        Vector2? uvTopLeft = null,
        Vector2? uvTopRight = null,
        Vector2? uvBottomRight = null,
        Vector2? uvBottomLeft = null)
    {
        int indexOffset = _renderList.IndexBuffer.Count;
        uint vertexBase = (uint)_renderList.VertexBuffer.Count;

        var vertices = AddUninitialized(_renderList.VertexBuffer, 4);
        vertices[0] = new DrawVertex(topLeft, uvTopLeft ?? Vector2.Zero, topLeftColor);
        vertices[1] = new DrawVertex(topRight, uvTopRight ?? Vector2.Zero, topRightColor);
        vertices[2] = new DrawVertex(bottomRight, uvBottomRight ?? Vector2.Zero, bottomRightColor);
        vertices[3] = new DrawVertex(bottomLeft, uvBottomLeft ?? Vector2.Zero, bottomLeftColor);

        var indices = AddUninitialized(_renderList.IndexBuffer, 6);
        indices[0] = vertexBase;
        indices[1] = vertexBase + 3;
        indices[2] = vertexBase + 2;
        indices[3] = vertexBase;
        indices[4] = vertexBase + 2;
        indices[5] = vertexBase + 1;

        AppendCommand(textureId, lcd, indexOffset, 6);
    }

    private void AddConvexPolygon(List<Vector2> points, Color color, int textureId, bool lcd)
    {
        if (points.Count < 3 || color.A == 0)
            return;

        int indexOffset = _renderList.IndexBuffer.Count;
        uint vertexBase = (uint)_renderList.VertexBuffer.Count;
        Vector2 center = Vector2.Zero;
        for (int i = 0; i < points.Count; i++)
            center += points[i];
        center /= points.Count;

        var vertices = AddUninitialized(_renderList.VertexBuffer, points.Count + 1);
        vertices[0] = new DrawVertex(center, Vector2.Zero, color);
        for (int i = 0; i < points.Count; i++)
            vertices[i + 1] = new DrawVertex(points[i], Vector2.Zero, color);

        var indices = AddUninitialized(_renderList.IndexBuffer, points.Count * 3);
        int index = 0;
        for (int i = 0; i < points.Count; i++)
        {
            uint current = vertexBase + 1u + (uint)i;
            uint next = vertexBase + 1u + (uint)((i + 1) % points.Count);
            indices[index++] = vertexBase;
            indices[index++] = next;
            indices[index++] = current;
        }

        AppendCommand(textureId, lcd, indexOffset, points.Count * 3);
    }

    private void AddRing(List<Vector2> outer, List<Vector2> inner, Color color, int textureId, bool lcd)
    {
        if (outer.Count < 3 || inner.Count != outer.Count || color.A == 0)
            return;

        int indexOffset = _renderList.IndexBuffer.Count;
        uint vertexBase = (uint)_renderList.VertexBuffer.Count;

        var vertices = AddUninitialized(_renderList.VertexBuffer, outer.Count * 2);
        for (int i = 0; i < outer.Count; i++)
            vertices[i] = new DrawVertex(outer[i], Vector2.Zero, color);
        for (int i = 0; i < inner.Count; i++)
            vertices[outer.Count + i] = new DrawVertex(inner[i], Vector2.Zero, color);

        var indices = AddUninitialized(_renderList.IndexBuffer, outer.Count * 6);
        int index = 0;
        for (int i = 0; i < outer.Count; i++)
        {
            uint outer0 = vertexBase + (uint)i;
            uint outer1 = vertexBase + (uint)((i + 1) % outer.Count);
            uint inner0 = vertexBase + (uint)outer.Count + (uint)i;
            uint inner1 = vertexBase + (uint)outer.Count + (uint)((i + 1) % inner.Count);

            indices[index++] = outer0;
            indices[index++] = inner1;
            indices[index++] = outer1;
            indices[index++] = outer0;
            indices[index++] = inner0;
            indices[index++] = inner1;
        }

        AppendCommand(textureId, lcd, indexOffset, outer.Count * 6);
    }

    private void AppendCommand(int textureId, bool lcd, int indexOffset, int indexCount)
    {
        bool hasClip = _clipStack.Count > 0;
        ClipRect clip = hasClip ? _clipStack[^1] : default;
        AppendExistingCommand(new DrawCommand(textureId, indexOffset, indexCount, clip, hasClip, lcd));
    }

    private void AppendExistingCommand(DrawCommand command, GlyphAtlas? pendingAtlas = null)
    {
        var pending = _renderList.PendingGlyphs;
        if (_renderList.CommandBuffer.Count > 0)
        {
            var last = _renderList.CommandBuffer[^1];
            // Pending batches all carry -1 until upload. Only merge runs that
            // will sample the same atlas when their texture IDs are resolved.
            bool sameTexture = pendingAtlas == null
                ? command.TextureId >= 0 && last.TextureId == command.TextureId
                : pending.Count > 0 && pending[^1].CommandIndex == _renderList.CommandBuffer.Count - 1 &&
                  pending[^1].Atlas == pendingAtlas;
            if (sameTexture &&
                last.Lcd == command.Lcd &&
                last.HasClip == command.HasClip &&
                (!command.HasClip || last.ClipRect.Equals(command.ClipRect)) &&
                last.IndexOffset + last.IndexCount == command.IndexOffset)
            {
                _renderList.CommandBuffer[^1] = last with { IndexCount = last.IndexCount + command.IndexCount };
                return;
            }
        }

        if (pendingAtlas != null)
            pending.Add((_renderList.CommandBuffer.Count, pendingAtlas));
        _renderList.CommandBuffer.Add(command);
    }

    private static void BuildRoundedRectPoints(List<Vector2> dst, float x, float y, float width, float height, float radius, int? forcedSegments = null)
    {
        dst.Clear();
        if (width <= 0 || height <= 0)
            return;

        float clampedRadius = Math.Clamp(radius, 0, MathF.Min(width, height) * 0.5f);
        if (clampedRadius <= 0.01f)
        {
            if (forcedSegments.HasValue)
            {
                AppendSubdividedRect(dst, x, y, width, height, Math.Max(1, forcedSegments.Value));
                return;
            }

            dst.Add(new Vector2(x, y));
            dst.Add(new Vector2(x + width, y));
            dst.Add(new Vector2(x + width, y + height));
            dst.Add(new Vector2(x, y + height));
            return;
        }

        int segments = Math.Max(1, forcedSegments ?? GetCornerSegments(clampedRadius));
        AppendCornerArc(dst, new Vector2(x + width - clampedRadius, y + clampedRadius), clampedRadius, 0, segments);
        AppendCornerArc(dst, new Vector2(x + width - clampedRadius, y + height - clampedRadius), clampedRadius, 1, segments);
        AppendCornerArc(dst, new Vector2(x + clampedRadius, y + height - clampedRadius), clampedRadius, 2, segments);
        AppendCornerArc(dst, new Vector2(x + clampedRadius, y + clampedRadius), clampedRadius, 3, segments);
    }

    private static void AppendSubdividedRect(List<Vector2> dst, float x, float y, float width, float height, int segments)
    {
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            dst.Add(new Vector2(x + width, y + height * t));
        }

        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            dst.Add(new Vector2(x + width * (1 - t), y + height));
        }

        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            dst.Add(new Vector2(x, y + height * (1 - t)));
        }

        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            dst.Add(new Vector2(x + width * t, y));
        }
    }

    private static void AppendCornerArc(List<Vector2> dst, Vector2 center, float radius, int corner, int segments)
    {
        Vector2[]? points = segments <= MaxCachedCornerSegments
            ? s_cornerArcPoints[corner * (MaxCachedCornerSegments + 1) + segments]
            : null;

        if (points is not null)
        {
            int start = dst.Count > 0 ? 1 : 0;
            for (int i = start; i < points.Length; i++)
                dst.Add(center + points[i] * radius);

            return;
        }

        float startAngle = corner switch
        {
            0 => -MathF.PI * 0.5f,
            1 => 0f,
            2 => MathF.PI * 0.5f,
            _ => MathF.PI
        };
        float endAngle = startAngle + MathF.PI * 0.5f;
        for (int i = 0; i <= segments; i++)
        {
            if (dst.Count > 0 && i == 0)
                continue;

            float t = (float)i / segments;
            float angle = startAngle + (endAngle - startAngle) * t;
            dst.Add(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius);
        }
    }

    private static Vector2[][] BuildCornerArcPoints()
    {
        var arcs = new Vector2[(MaxCachedCornerSegments + 1) * 4][];
        for (int corner = 0; corner < 4; corner++)
        {
            float startAngle = corner switch
            {
                0 => -MathF.PI * 0.5f,
                1 => 0f,
                2 => MathF.PI * 0.5f,
                _ => MathF.PI
            };
            float endAngle = startAngle + MathF.PI * 0.5f;

            for (int segments = 1; segments <= MaxCachedCornerSegments; segments++)
            {
                var points = new Vector2[segments + 1];
                for (int i = 0; i <= segments; i++)
                {
                    float t = (float)i / segments;
                    float angle = startAngle + (endAngle - startAngle) * t;
                    points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                }

                arcs[corner * (MaxCachedCornerSegments + 1) + segments] = points;
            }
        }

        return arcs;
    }

    private static int GetCornerSegments(float radius)
        => Math.Clamp((int)MathF.Ceiling(radius), 4, 12);

    private static bool Intersects(ClipRect clip, float x, float y, float width, float height)
        => clip.Width > 0 &&
           clip.Height > 0 &&
           x < clip.X + clip.Width &&
           x + width > clip.X &&
           y < clip.Y + clip.Height &&
           y + height > clip.Y;

    private static float SnapToDevicePixel(float value, float scale)
        => MathF.Floor(value * scale + 0.5f) / scale;

    private static Span<T> AddUninitialized<T>(List<T> list, int count)
    {
        int start = list.Count;
        list.EnsureCapacity(start + count);
        CollectionsMarshal.SetCount(list, start + count);
        return CollectionsMarshal.AsSpan(list).Slice(start, count);
    }
}
