# Backend Guide

Vellum produces indexed triangles and a sequence of draw commands. A host implements `Vellum.Rendering.IRenderer` to upload textures and draw those triangles.

Use `src/Vellum.Demo/OpenTkRenderer.cs` as the OpenGL reference. The Raylib desktop and browser demos share `other/Vellum.Web/RaylibRenderer.cs`. For a CPU implementation, see `other/Vellum.SoftwareRendering/SoftwareRenderer.cs`.

## Renderer contract

```csharp
public interface IRenderer
{
    void BeginFrame(RenderFrameInfo frame);
    void Render(RenderList renderList);
    void EndFrame();

    int CreateTexture(ReadOnlySpan<byte> rgba, int width, int height);
    void DestroyTexture(int textureId);
}
```

`BeginFrame` should prepare the target for a Vellum frame. A typical backend sets the physical framebuffer viewport, disables depth/culling, enables blending, clears or prepares the target, and resets clipping state.

`RenderFrameInfo` carries both coordinate spaces:

- `LogicalWidth` and `LogicalHeight`: the Vellum layout, input, vertex, and clip coordinate space.
- `FramebufferWidth` and `FramebufferHeight`: the physical render target size.
- `ScaleX` and `ScaleY`: physical pixels per logical pixel.

For non-HiDPI rendering these values are usually identical and the scale is `1`. On HiDPI targets, pass the window/client size as logical size and the actual framebuffer size as framebuffer size.

`Render` receives all geometry for the frame. Upload the render list vertices and indices, then draw each `DrawCommand` in order.

`EndFrame` is the place for backend-specific presentation cleanup. It can be empty if the windowing layer owns buffer swapping.

`CreateTexture` receives tightly packed RGBA8 rows from top to bottom. Width and height are positive, and `rgba.Length` is exactly `width * height * 4`. Upload or copy the pixels before returning a positive texture ID. A caller can reuse the memory as soon as the method returns.

## Draw data and ownership

Vellum owns the `RenderList` and reuses its storage. Each span covers the active elements of this frame and is valid during `Render`. Use `Length`, `IsEmpty`, indexing, and `foreach`. To keep frame data for later, copy the required spans into your own storage before returning.

```csharp
ReadOnlySpan<DrawVertex> vertices = renderList.Vertices;
ReadOnlySpan<uint> indices = renderList.Indices;
ReadOnlySpan<DrawCommand> commands = renderList.Commands;
```

`DrawVertex` has a fixed stride of 20 bytes. A backend with a matching vertex layout can upload `vertices` directly. Use `System.Runtime.InteropServices.MemoryMarshal.AsBytes(vertices)` if the graphics API accepts bytes.

| Attribute | Byte offset | GPU input | Meaning |
| --- | ---: | --- | --- |
| `Pos` | 0 | Two 32-bit floats | Logical pixels, origin at the top left |
| `Uv` | 8 | Two 32-bit floats | Normalized texture coordinates |
| `Color` | 16 | Four normalized unsigned bytes | Straight RGBA tint |

Triangle indices are 32-bit unsigned integers. Use `command.IndexOffset * sizeof(uint)` for APIs that take a byte offset into the index buffer.

`RenderList.Commands` contains draw ranges:

- `TextureId`: backend texture handle, or `RenderTextureIds.Solid`.
- `IndexOffset`: first index in `RenderList.Indices`.
- `IndexCount`: number of indices to draw.
- `HasClip` and `ClipRect`: scissor rectangle in Vellum's top-left logical coordinate system.
- `Lcd`: true for LCD text atlas draws.

Draw commands are already batched by compatible texture, clip, and LCD state. The backend should preserve command order.

## Solid Geometry

`RenderTextureIds.Solid` is `0`. This is reserved for untextured geometry such as panels, borders, strokes, and custom canvas fills.

Backends usually handle this by creating or binding a private 1x1 white texture and using the same textured shader path for everything. Vertex color then supplies the final solid color.

Do not return `0` from `CreateTexture`; reserve it for solid geometry.

## Clipping

Use `RenderFrameInfo.GetFramebufferClip` to convert a logical clip into a top-left rectangle in physical pixels. It rounds the minimum edges down and the maximum edges up, then clamps them to the target. For example, at 125% scale a logical range from 1 to 5 spans framebuffer pixels 1 through 6. Rounding just the width would miss one pixel.

For OpenGL and other APIs with bottom-left scissor coordinates, flip the Y coordinate after conversion.

```csharp
if (command.HasClip)
{
    var clip = frame.GetFramebufferClip(command.ClipRect);
    int bottom = frame.FramebufferHeight - clip.Y - clip.Height;
    GL.Enable(EnableCap.ScissorTest);
    GL.Scissor(clip.X, bottom, clip.Width, clip.Height);
}
else
{
    GL.Disable(EnableCap.ScissorTest);
}
```

A zero-area clip draws nothing. Keep the scissor enabled for that rectangle or skip the command.

## DPI And Text Scale

`Ui.Frame(width, height, ...)` is a convenience path for scale-1 rendering. Hosts with separate logical and framebuffer sizes should use `RenderFrameInfo`:

```csharp
var frame = new RenderFrameInfo(
    logicalWidth,
    logicalHeight,
    framebufferWidth,
    framebufferHeight);

ui.Frame(frame, mousePositionInLogicalPixels, input, root => DrawUi(root));
```

By default `Ui.AutoTextRasterScale` updates `Ui.TextRasterScale` from the largest frame scale before layout. This makes glyph atlases rasterize at the framebuffer density while layout remains in logical pixels. Set `AutoTextRasterScale = false` if the host needs to manage text raster scale manually.

## Blending

For normal draws, multiply the texture sample by the straight vertex tint and use source-over blending. The RGB factors are `SrcAlpha` and `OneMinusSrcAlpha`.

For `command.Lcd`, the atlas stores red, green, and blue coverage separately. Multiply each channel by the tint alpha once. With all inputs normalized to 0–1, the target RGB is

```text
coverage = texture.rgb * tint.a
result   = destination.rgb * (1 - coverage) + tint.rgb * coverage
```

The OpenTK and Raylib demos use two passes.

| Pass | Output RGB | Source factor | Destination factor |
| --- | --- | --- | --- |
| Mask | `coverage` | `Zero` | `OneMinusSrcColor` |
| Tint | `tint.rgb * coverage` | `One` | `One` |

Apply tint alpha in both passes. Omitting it from the additive pass makes translucent text too bright. Restore normal alpha blending before the next ordinary draw. To use grayscale text throughout, set `ui.Lcd = false` or `ui.Theme.UseLcdText = false`.

A software rasterizer should assign each shared triangle edge to one triangle. Otherwise the two halves of a translucent quad can blend twice along their common diagonal.

## Texture Lifetime

Vellum rasterizes new glyphs as widgets request them. Just before `Render`, it calls `CreateTexture` at most once per changed atlas with the complete RGBA8 image. Existing glyphs keep their positions in texels when the image grows. Vellum converts these positions to normalized UVs before handing off the draw data.

Earlier commands in the same frame can reference the previous texture. Bind the texture specified by each draw command.

Vellum calls `DestroyTexture` for superseded textures after the renderer's `EndFrame` and releases the remaining textures when you dispose the `Ui`. Keep the renderer alive until then. Backends that queue work asynchronously should defer freeing GPU resources until the queued draws finish.

Keep a mapping from texture IDs to backend resources. Use unpack alignment 1 where required by the graphics API. Dispose `Ui` before releasing the renderer or graphics context.

## Performance

The OpenTK backend passes the vertex and index spans directly to `GL.BufferData`. This avoids allocating, repacking vertices, or copying indices into intermediate managed arrays. A software backend that samples a texture across frames must retain its own copy of the pixels.

## Minimal Backend Checklist

- Create a shader that transforms Vellum logical pixel coordinates to clip space.
- Use `RenderFrameInfo.LogicalWidth/Height` for vertex projection.
- Use `RenderFrameInfo.FramebufferWidth/Height` for the physical viewport.
- Use vertex attributes for position, UV, and normalized RGBA color.
- Create a private white texture for `RenderTextureIds.Solid`.
- Implement RGBA8 texture creation and destruction.
- Upload `RenderList.Vertices` and `RenderList.Indices`.
- Draw every `DrawCommand` in order.
- Apply scissor rectangles for clipped commands, converting logical clip rectangles to framebuffer pixels.
- Use source-over alpha blending for normal commands.
- Either implement LCD text blending or disable LCD text.
