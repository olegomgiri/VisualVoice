using System;
using System.Runtime.InteropServices;
using System.Text;

namespace VoiceGeometry
{
    // Минимальная привязка к OpenGL через opengl32.dll, которая есть в любой Windows.
    // Функции новее OpenGL 1.1 загружаются через wglGetProcAddress после создания контекста.
    internal static class Gl
    {
        public const int TEXTURE_2D = 0x0DE1, TEXTURE0 = 0x84C0, RGBA = 0x1908, BGR = 0x80E0, RGBA8 = 0x8058, RGBA16F = 0x881A;
        public const int FLOAT = 0x1406, UNSIGNED_BYTE = 0x1401, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800;
        public const int TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803, LINEAR = 0x2601, CLAMP_TO_EDGE = 0x812F;
        public const int FRAMEBUFFER = 0x8D40, COLOR_ATTACHMENT0 = 0x8CE0, FRAMEBUFFER_COMPLETE = 0x8CD5;
        public const int FRAGMENT_SHADER = 0x8B30, VERTEX_SHADER = 0x8B31, COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82;
        public const int INFO_LOG_LENGTH = 0x8B84, TRIANGLES = 0x0004, PACK_ALIGNMENT = 0x0D05, VERSION = 0x1F02, RENDERER = 0x1F01;

        [DllImport("opengl32.dll")] public static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll")] public static extern void glGenTextures(int n, out uint textures);
        [DllImport("opengl32.dll")] public static extern void glDeleteTextures(int n, ref uint textures);
        [DllImport("opengl32.dll")] public static extern void glBindTexture(int target, uint texture);
        [DllImport("opengl32.dll")] public static extern void glTexParameteri(int target, int name, int value);
        [DllImport("opengl32.dll")] public static extern void glTexImage2D(int target, int level, int internalFormat, int width, int height,
            int border, int format, int type, IntPtr data);
        [DllImport("opengl32.dll")] public static extern void glDrawArrays(int mode, int first, int count);
        [DllImport("opengl32.dll")] public static extern void glPixelStorei(int name, int value);
        [DllImport("opengl32.dll")] public static extern void glReadPixels(int x, int y, int width, int height, int format, int type, IntPtr data);
        [DllImport("opengl32.dll")] public static extern void glFinish();
        [DllImport("opengl32.dll")] public static extern int glGetError();
        [DllImport("opengl32.dll")] private static extern IntPtr glGetString(int name);
        [DllImport("opengl32.dll")] public static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] public static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
        [DllImport("opengl32.dll")] public static extern bool wglDeleteContext(IntPtr context);
        [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr wglGetProcAddress(string name);

        public static string GetString(int name)
        {
            IntPtr text = glGetString(name);
            return text == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(text);
        }

        public delegate uint CreateShaderFn(int type);
        public delegate void ShaderSourceFn(uint shader, int count, string[] source, int[] length);
        public delegate void CompileShaderFn(uint shader);
        public delegate void GetivFn(uint item, int name, out int value);
        public delegate void GetInfoLogFn(uint item, int size, out int length, StringBuilder log);
        public delegate uint CreateProgramFn();
        public delegate void AttachShaderFn(uint program, uint shader);
        public delegate void UintFn(uint item);
        public delegate int GetUniformLocationFn(uint program, string name);
        public delegate void Uniform1fFn(int location, float x);
        public delegate void Uniform2fFn(int location, float x, float y);
        public delegate void Uniform3fFn(int location, float x, float y, float z);
        public delegate void Uniform1iFn(int location, int x);
        public delegate void GenFn(int n, out uint item);
        public delegate void DeleteFn(int n, ref uint item);
        public delegate void BindFn(int target, uint item);
        public delegate void FramebufferTexture2DFn(int target, int attachment, int textarget, uint texture, int level);
        public delegate int CheckFramebufferStatusFn(int target);
        public delegate void ActiveTextureFn(int texture);

        public static CreateShaderFn CreateShader;
        public static ShaderSourceFn ShaderSource;
        public static CompileShaderFn CompileShader;
        public static GetivFn GetShaderiv, GetProgramiv;
        public static GetInfoLogFn GetShaderInfoLog, GetProgramInfoLog;
        public static CreateProgramFn CreateProgram;
        public static AttachShaderFn AttachShader;
        public static UintFn LinkProgram, UseProgram, DeleteShader, DeleteProgram, BindVertexArray;
        public static GetUniformLocationFn GetUniformLocation;
        public static Uniform1fFn Uniform1f;
        public static Uniform2fFn Uniform2f;
        public static Uniform3fFn Uniform3f;
        public static Uniform1iFn Uniform1i;
        public static GenFn GenFramebuffers, GenVertexArrays;
        public static DeleteFn DeleteFramebuffers, DeleteVertexArrays;
        public static BindFn BindFramebuffer;
        public static FramebufferTexture2DFn FramebufferTexture2D;
        public static CheckFramebufferStatusFn CheckFramebufferStatus;
        public static ActiveTextureFn ActiveTexture;

        // Загружает функции OpenGL 3.x. Вызывать после wglMakeCurrent.
        public static void Load()
        {
            CreateShader = Get<CreateShaderFn>("glCreateShader");
            ShaderSource = Get<ShaderSourceFn>("glShaderSource");
            CompileShader = Get<CompileShaderFn>("glCompileShader");
            GetShaderiv = Get<GetivFn>("glGetShaderiv");
            GetProgramiv = Get<GetivFn>("glGetProgramiv");
            GetShaderInfoLog = Get<GetInfoLogFn>("glGetShaderInfoLog");
            GetProgramInfoLog = Get<GetInfoLogFn>("glGetProgramInfoLog");
            CreateProgram = Get<CreateProgramFn>("glCreateProgram");
            AttachShader = Get<AttachShaderFn>("glAttachShader");
            LinkProgram = Get<UintFn>("glLinkProgram");
            UseProgram = Get<UintFn>("glUseProgram");
            DeleteShader = Get<UintFn>("glDeleteShader");
            DeleteProgram = Get<UintFn>("glDeleteProgram");
            BindVertexArray = Get<UintFn>("glBindVertexArray");
            GetUniformLocation = Get<GetUniformLocationFn>("glGetUniformLocation");
            Uniform1f = Get<Uniform1fFn>("glUniform1f");
            Uniform2f = Get<Uniform2fFn>("glUniform2f");
            Uniform3f = Get<Uniform3fFn>("glUniform3f");
            Uniform1i = Get<Uniform1iFn>("glUniform1i");
            GenFramebuffers = Get<GenFn>("glGenFramebuffers");
            GenVertexArrays = Get<GenFn>("glGenVertexArrays");
            DeleteFramebuffers = Get<DeleteFn>("glDeleteFramebuffers");
            DeleteVertexArrays = Get<DeleteFn>("glDeleteVertexArrays");
            BindFramebuffer = Get<BindFn>("glBindFramebuffer");
            FramebufferTexture2D = Get<FramebufferTexture2DFn>("glFramebufferTexture2D");
            CheckFramebufferStatus = Get<CheckFramebufferStatusFn>("glCheckFramebufferStatus");
            ActiveTexture = Get<ActiveTextureFn>("glActiveTexture");
        }

        private static T Get<T>(string name) where T : class
        {
            IntPtr address = wglGetProcAddress(name);
            long value = address.ToInt64();
            if (value >= -1 && value <= 3)
                throw new NotSupportedException("Видеокарта или драйвер не поддерживает " + name + ". Нужен OpenGL 3.3.");
            return Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }
    }

    // Скрытое окно, которое нужно Windows для создания контекста OpenGL.
    internal static class Win32
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct PixelFormatDescriptor
        {
            public ushort nSize, nVersion;
            public uint dwFlags;
            public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift,
                cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits,
                cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }

        public const uint PFD_DRAW_TO_WINDOW = 4, PFD_SUPPORT_OPENGL = 32, PFD_DOUBLEBUFFER = 1;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormatDescriptor descriptor);
        [DllImport("gdi32.dll")] public static extern bool SetPixelFormat(IntPtr dc, int format, ref PixelFormatDescriptor descriptor);
    }
}
