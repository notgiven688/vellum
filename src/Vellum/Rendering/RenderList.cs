using System.Runtime.InteropServices;

namespace Vellum.Rendering;

/// <summary>
/// Backend-facing draw data produced by Vellum for a single frame.
/// </summary>
/// <remarks>
/// Vellum owns the buffers. The spans are valid for the duration of
/// <see cref="IRenderer.Render(RenderList)"/>. Copy the data to retain a frame.
/// </remarks>
public sealed class RenderList
{
    internal readonly List<DrawVertex> VertexBuffer = new();
    internal readonly List<uint> IndexBuffer = new();
    internal readonly List<DrawCommand> CommandBuffer = new();

    // Only glyph batches produced while their atlas is growing need a fixup.
    internal readonly List<(int CommandIndex, GlyphAtlas Atlas)> PendingGlyphs = new();

    internal RenderList() { }

    /// <summary>
    /// Vertex buffer for all draw commands in the frame.
    /// </summary>
    public ReadOnlySpan<DrawVertex> Vertices => CollectionsMarshal.AsSpan(VertexBuffer);

    /// <summary>
    /// Triangle index buffer for all draw commands in the frame.
    /// </summary>
    public ReadOnlySpan<uint> Indices => CollectionsMarshal.AsSpan(IndexBuffer);

    /// <summary>
    /// Ordered draw commands describing texture, clip, and index ranges.
    /// </summary>
    public ReadOnlySpan<DrawCommand> Commands => CollectionsMarshal.AsSpan(CommandBuffer);

    internal void Clear()
    {
        VertexBuffer.Clear();
        IndexBuffer.Clear();
        CommandBuffer.Clear();
        PendingGlyphs.Clear();
    }
}
