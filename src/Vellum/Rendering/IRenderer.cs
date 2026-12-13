namespace Vellum.Rendering;

/// <summary>
/// Implemented by host backends that render Vellum draw data.
/// </summary>
/// <remarks>
/// Vellum produces geometry in logical pixels with a top-left origin. Backends use
/// <see cref="RenderFrameInfo"/> to map that data to the physical framebuffer.
/// </remarks>
public interface IRenderer
{
    /// <summary>
    /// Prepares the backend for a new frame with explicit logical and framebuffer dimensions.
    /// </summary>
    void BeginFrame(RenderFrameInfo frame);

    /// <summary>
    /// Renders the frame draw data produced by Vellum.
    /// </summary>
    /// <remarks>
    /// Submit commands in order. Vellum reuses the buffers after this call.
    /// Upload or copy any data that must outlive the call. Vertices and clip
    /// rectangles use logical pixels. See <see cref="RenderFrameInfo.GetFramebufferClip"/>.
    /// </remarks>
    void Render(RenderList renderList);

    /// <summary>
    /// Finishes the frame. This may be empty if presentation is owned by the windowing layer.
    /// </summary>
    void EndFrame();

    /// <summary>
    /// Uploads tightly packed RGBA8 pixels and returns a positive backend texture ID.
    /// </summary>
    /// <remarks>Both dimensions are positive. The span contains exactly width × height × 4
    /// bytes, in top-to-bottom row order. Consume or copy the data before returning.</remarks>
    int CreateTexture(ReadOnlySpan<byte> rgba, int width, int height);

    /// <summary>
    /// Releases a texture ID previously returned by <see cref="CreateTexture"/>.
    /// Defer native resource destruction if a queued draw still references the texture.
    /// </summary>
    void DestroyTexture(int textureId);
}
