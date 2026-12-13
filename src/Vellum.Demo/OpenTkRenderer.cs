using System.Runtime.CompilerServices;
using Vellum.Rendering;
using OpenTK.Graphics.OpenGL;

namespace Vellum.Demo;

internal sealed class OpenTkRenderer : IRenderer, IDisposable
{
    private const string VertexShaderSource = """
        #version 330 core

        layout (location = 0) in vec2 aPosition;
        layout (location = 1) in vec2 aTexCoord;
        layout (location = 2) in vec4 aColor;

        uniform vec2 uViewportSize;

        out vec2 vTexCoord;
        out vec4 vColor;

        void main()
        {
            vec2 clip = vec2(
                (aPosition.x / uViewportSize.x) * 2.0 - 1.0,
                1.0 - (aPosition.y / uViewportSize.y) * 2.0);
            gl_Position = vec4(clip, 0.0, 1.0);
            vTexCoord = aTexCoord;
            vColor = aColor;
        }
        """;

    private const string FragmentShaderSource = """
        #version 330 core

        in vec2 vTexCoord;
        in vec4 vColor;

        uniform sampler2D uTexture;
        uniform int uLcdPass;

        out vec4 fragColor;

        void main()
        {
            vec4 color = vColor;
            if (uLcdPass == 1) color.rgb = vec3(color.a);
            if (uLcdPass == 2) color.rgb *= color.a;
            fragColor = texture(uTexture, vTexCoord) * color;
        }
        """;

    private readonly Dictionary<int, int> _textures = new();
    private readonly int _shader;
    private readonly int _viewportSizeLocation;
    private readonly int _textureLocation;
    private readonly int _lcdPassLocation;
    private readonly int _vao;
    private readonly int _vbo;
    private readonly int _ebo;
    private readonly int _solidTexture;
    private int _nextTextureId = 1;
    private RenderFrameInfo _frame = new(1, 1);
    private bool _disposed;

    public OpenTkRenderer()
    {
        _shader = CreateProgram(VertexShaderSource, FragmentShaderSource);
        _viewportSizeLocation = GL.GetUniformLocation(_shader, "uViewportSize");
        _textureLocation = GL.GetUniformLocation(_shader, "uTexture");
        _lcdPassLocation = GL.GetUniformLocation(_shader, "uLcdPass");

        _vao = GL.GenVertexArray();
        _vbo = GL.GenBuffer();
        _ebo = GL.GenBuffer();

        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _ebo);

        int stride = Unsafe.SizeOf<DrawVertex>();
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 8);
        GL.EnableVertexAttribArray(2);
        GL.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, stride, 16);

        GL.BindVertexArray(0);

        _solidTexture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2d, _solidTexture);
        byte[] white = [255, 255, 255, 255];
        GL.TexImage2D(TextureTarget.Texture2d, 0, InternalFormat.Rgba, 1, 1, 0, PixelFormat.Rgba, PixelType.UnsignedByte, white);
        SetTextureParameters();
        GL.BindTexture(TextureTarget.Texture2d, 0);
    }

    public void BeginFrame(RenderFrameInfo frame)
    {
        _frame = frame.Normalized();

        GL.Viewport(0, 0, Math.Max(1, _frame.FramebufferWidth), Math.Max(1, _frame.FramebufferHeight));
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);
        GL.Enable(EnableCap.Multisample);
        GL.Enable(EnableCap.Blend);
        GL.Disable(EnableCap.ScissorTest);
        SetAlphaBlend();

        GL.ClearColor(0.08f, 0.085f, 0.095f, 1f);
        GL.Clear(ClearBufferMask.ColorBufferBit);
    }

    public void Render(RenderList renderList)
    {
        if (renderList.Commands.IsEmpty || renderList.Vertices.IsEmpty || renderList.Indices.IsEmpty)
            return;

        GL.UseProgram(_shader);
        GL.Uniform2f(_viewportSizeLocation, (float)Math.Max(1, _frame.LogicalWidth), (float)Math.Max(1, _frame.LogicalHeight));
        GL.Uniform1i(_textureLocation, 0);
        GL.Uniform1i(_lcdPassLocation, 0);
        GL.ActiveTexture(TextureUnit.Texture0);

        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, checked(renderList.Vertices.Length * Unsafe.SizeOf<DrawVertex>()),
            renderList.Vertices, BufferUsage.StreamDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _ebo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, checked(renderList.Indices.Length * sizeof(uint)),
            renderList.Indices, BufferUsage.StreamDraw);

        foreach (DrawCommand command in renderList.Commands)
        {
            ApplyClip(command);

            if (command.TextureId == RenderTextureIds.Solid)
            {
                SetAlphaBlend();
                DrawCommand(command, _solidTexture);
            }
            else if (_textures.TryGetValue(command.TextureId, out int texture))
            {
                if (command.Lcd)
                    DrawLcdCommand(command, texture);
                else
                {
                    SetAlphaBlend();
                    DrawCommand(command, texture);
                }
            }
        }

        GL.BindVertexArray(0);
        GL.Disable(EnableCap.ScissorTest);
        GL.BindTexture(TextureTarget.Texture2d, 0);
        GL.UseProgram(0);
    }

    public void EndFrame()
    {
    }

    public int CreateTexture(ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Texture data must be tightly packed RGBA8.", nameof(rgba));

        int texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2d, texture);
        GL.PixelStorei(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage2D(TextureTarget.Texture2d, 0, InternalFormat.Rgba, width, height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, rgba);
        SetTextureParameters();
        GL.BindTexture(TextureTarget.Texture2d, 0);

        int id = _nextTextureId++;
        _textures[id] = texture;
        return id;
    }

    public void DestroyTexture(int textureId)
    {
        if (_textures.Remove(textureId, out int texture))
            GL.DeleteTexture(texture);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        foreach (int texture in _textures.Values)
            GL.DeleteTexture(texture);
        _textures.Clear();

        GL.DeleteTexture(_solidTexture);
        GL.DeleteBuffer(_ebo);
        GL.DeleteBuffer(_vbo);
        GL.DeleteVertexArray(_vao);
        GL.DeleteProgram(_shader);
        _disposed = true;
    }

    private static void SetTextureParameters()
    {
        GL.TexParameteri(TextureTarget.Texture2d, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameteri(TextureTarget.Texture2d, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameteri(TextureTarget.Texture2d, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameteri(TextureTarget.Texture2d, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    private void DrawLcdCommand(DrawCommand command, int texture)
    {
        GL.Uniform1i(_lcdPassLocation, 1);
        GL.BlendEquation(BlendEquationMode.FuncAdd);
        GL.BlendFunc(BlendingFactor.Zero, BlendingFactor.OneMinusSrcColor);
        DrawCommand(command, texture);

        // Scale the added RGB by tint alpha. The texture RGB already carries coverage.
        GL.Uniform1i(_lcdPassLocation, 2);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        DrawCommand(command, texture);
        GL.Uniform1i(_lcdPassLocation, 0);
        SetAlphaBlend();
    }

    private static void SetAlphaBlend()
    {
        GL.BlendEquation(BlendEquationMode.FuncAdd);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
    }

    private void ApplyClip(DrawCommand command)
    {
        if (!command.HasClip)
        {
            GL.Disable(EnableCap.ScissorTest);
            return;
        }

        var clip = _frame.GetFramebufferClip(command.ClipRect);
        GL.Enable(EnableCap.ScissorTest);
        GL.Scissor(clip.X, _frame.FramebufferHeight - clip.Y - clip.Height, clip.Width, clip.Height);
    }

    private static void DrawCommand(DrawCommand command, int texture)
    {
        GL.BindTexture(TextureTarget.Texture2d, texture);
        GL.DrawElements(
            PrimitiveType.Triangles,
            command.IndexCount,
            DrawElementsType.UnsignedInt,
            (IntPtr)(command.IndexOffset * sizeof(uint)));
    }

    private static int CreateProgram(string vertexSource, string fragmentSource)
    {
        int vertexShader = CompileShader(ShaderType.VertexShader, vertexSource);
        int fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentSource);
        int program = GL.CreateProgram();
        GL.AttachShader(program, vertexShader);
        GL.AttachShader(program, fragmentShader);
        GL.LinkProgram(program);
        int linked = GL.GetProgrami(program, ProgramProperty.LinkStatus);
        string log = GetProgramInfoLog(program);
        GL.DetachShader(program, vertexShader);
        GL.DetachShader(program, fragmentShader);
        GL.DeleteShader(vertexShader);
        GL.DeleteShader(fragmentShader);

        if (linked == 0)
            throw new InvalidOperationException($"Failed to link OpenTK GUI shader: {log}");

        return program;
    }

    private static int CompileShader(ShaderType type, string source)
    {
        int shader = GL.CreateShader(type);
        GL.ShaderSource(shader, source);
        GL.CompileShader(shader);
        int compiled = GL.GetShaderi(shader, ShaderParameterName.CompileStatus);
        if (compiled != 0)
            return shader;

        string log = GetShaderInfoLog(shader);
        GL.DeleteShader(shader);
        throw new InvalidOperationException($"Failed to compile {type} shader: {log}");
    }

    private static string GetProgramInfoLog(int program)
    {
        string log = string.Empty;
        GL.GetProgramInfoLog(program, out log);
        return log;
    }

    private static string GetShaderInfoLog(int shader)
    {
        string log = string.Empty;
        GL.GetShaderInfoLog(shader, out log);
        return log;
    }
}
