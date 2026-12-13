using System.Numerics;
using System.Runtime.InteropServices;

namespace Vellum.Rendering;

/// <summary>
/// One 20-byte vertex. Position and UV are float pairs at offsets 0 and 8.
/// Color is a normalized RGBA8 attribute at offset 16.
/// </summary>
/// <param name="Pos">Top-left based position in Vellum logical pixels.</param>
/// <param name="Uv">Normalized texture coordinate.</param>
/// <param name="Color">Straight RGBA vertex tint.</param>
[StructLayout(LayoutKind.Explicit, Size = 20)]
public readonly record struct DrawVertex(
    [field: FieldOffset(0)] Vector2 Pos,
    [field: FieldOffset(8)] Vector2 Uv,
    [field: FieldOffset(16)] Color Color) : IEqualityComparer<DrawVertex>
{
    /// <inheritdoc />
    public bool Equals(DrawVertex x, DrawVertex y)
    {
        return x.Pos.Equals(y.Pos) && x.Uv.Equals(y.Uv) && x.Color.Equals(y.Color);
    }

    /// <inheritdoc />
    public int GetHashCode(DrawVertex obj)
    {
        return HashCode.Combine(obj.Pos, obj.Uv, obj.Color);
    }
}
