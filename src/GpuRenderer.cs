using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace VoiceGeometry
{
    // Кинематографичный рендер на видеокарте. Контекст OpenGL живёт в собственном потоке,
    // поэтому предпросмотр (поток интерфейса) и экспорт (фоновый поток) могут вызывать его безопасно.
    internal sealed class GpuRenderer : IDisposable
    {
        private static readonly object Gate = new object();
        private static GpuRenderer shared;
        private static string failure;

        // Возвращает общий рендерер или null, если видеокарта недоступна. Причина в Failure.
        public static GpuRenderer Shared
        {
            get
            {
                lock (Gate)
                {
                    if (shared == null && failure == null)
                    {
                        try { shared = new GpuRenderer(); }
                        catch (Exception error) { failure = error.Message; }
                    }
                    return shared;
                }
            }
        }

        public static string Failure { get { lock (Gate) return failure; } }

        public static bool Handles(VisualMode mode)
        { return mode >= VisualMode.LivingFractal; }

        // Режим «Кино»: планы сменяют друг друга каждые ShotSeconds с плавным переходом.
        private static readonly string[] Shots = { "voyage", "fractal", "voyage", "cymatics" };
        private const double ShotSeconds = 8, FadeSeconds = 1.6;

        private readonly Thread thread;
        private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        private IntPtr window, dc, context;
        private uint vertexArray;
        private readonly Dictionary<string, ShaderProgram> programs = new Dictionary<string, ShaderProgram>();
        private Targets targets;
        public string Renderer { get; private set; }

        private GpuRenderer()
        {
            Exception startup = null;
            using (var ready = new ManualResetEventSlim())
            {
                thread = new Thread(() =>
                {
                    try { Start(); }
                    catch (Exception error) { startup = error; Stop(); }
                    ready.Set();
                    if (startup != null) return;
                    foreach (Action item in work.GetConsumingEnumerable()) item();
                    Stop();
                }) { IsBackground = true, Name = "Voice Geometry GPU" };
                thread.Start();
                ready.Wait();
            }
            if (startup != null) throw new NotSupportedException("Рендер на видеокарте недоступен: " + startup.Message, startup);
        }

        // Рисует кадр и записывает его в bitmap (24 бита, BGR). supersample > 1 сглаживает края при экспорте.
        public void Render(Bitmap bitmap, VisualSettings settings, VoiceFrame voice, double supersample, double frameSeed, bool overlay)
        {
            Exception failed = null;
            int width = bitmap.Width, height = bitmap.Height;
            var pixels = new byte[width * height * 3];
            using (var done = new ManualResetEventSlim())
            {
                work.Add(() =>
                {
                    try { Draw(width, height, settings, voice, Math.Max(1.0, Math.Min(2.0, supersample)), frameSeed, overlay, pixels); }
                    catch (Exception error) { failed = error; }
                    done.Set();
                });
                done.Wait();
            }
            if (failed != null) throw new InvalidOperationException("Ошибка рендера на видеокарте: " + failed.Message, failed);
            CopyFlipped(pixels, bitmap);
        }

        private void Start()
        {
            window = Win32.CreateWindowEx(0, "STATIC", "Voice Geometry GL", 0, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (window == IntPtr.Zero) throw new InvalidOperationException("не удалось создать служебное окно.");
            dc = Win32.GetDC(window);
            var format = new Win32.PixelFormatDescriptor
            {
                nSize = (ushort)Marshal.SizeOf(typeof(Win32.PixelFormatDescriptor)), nVersion = 1,
                dwFlags = Win32.PFD_DRAW_TO_WINDOW | Win32.PFD_SUPPORT_OPENGL | Win32.PFD_DOUBLEBUFFER,
                cColorBits = 32, cAlphaBits = 8, cDepthBits = 0
            };
            int index = Win32.ChoosePixelFormat(dc, ref format);
            if (index == 0 || !Win32.SetPixelFormat(dc, index, ref format)) throw new InvalidOperationException("не найден формат пикселей OpenGL.");
            context = Gl.wglCreateContext(dc);
            if (context == IntPtr.Zero || !Gl.wglMakeCurrent(dc, context)) throw new InvalidOperationException("драйвер не создал контекст OpenGL.");
            string version = Gl.GetString(Gl.VERSION);
            Renderer = Gl.GetString(Gl.RENDERER) + ", OpenGL " + version;
            int major = version.Length > 0 && Char.IsDigit(version[0]) ? version[0] - '0' : 0;
            int minor = version.Length > 2 && Char.IsDigit(version[2]) ? version[2] - '0' : 0;
            if (major < 3 || (major == 3 && minor < 3)) throw new NotSupportedException("нужен OpenGL 3.3, драйвер даёт " + version + ".");
            Gl.Load();
            Gl.GenVertexArrays(1, out vertexArray);
            Gl.BindVertexArray(vertexArray);
            foreach (string name in new[] { "fractal", "cymatics", "voyage", "mix", "rays", "blur", "post" })
                programs[name] = new ShaderProgram(Shader("common") + Shader(name));
        }

        private void Stop()
        {
            if (targets != null) { targets.Dispose(); targets = null; }
            foreach (ShaderProgram item in programs.Values) item.Dispose();
            programs.Clear();
            if (vertexArray != 0) Gl.DeleteVertexArrays(1, ref vertexArray);
            if (context != IntPtr.Zero) { Gl.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); Gl.wglDeleteContext(context); context = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { Win32.ReleaseDC(window, dc); dc = IntPtr.Zero; }
            if (window != IntPtr.Zero) { Win32.DestroyWindow(window); window = IntPtr.Zero; }
        }

        private static string Shader(string name)
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("shaders." + name + ".glsl");
            if (stream == null) throw new FileNotFoundException("В сборке нет шейдера " + name + ".glsl.");
            using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd() + "\n";
        }

        private void Draw(int width, int height, VisualSettings settings, VoiceFrame voice, double supersample, double frameSeed, bool overlay, byte[] pixels)
        {
            if (targets == null || targets.Width != width || targets.Height != height || targets.Supersample != supersample)
            {
                if (targets != null) targets.Dispose();
                targets = new Targets(width, height, supersample);
            }
            ShaderProgram rays = programs["rays"], blur = programs["blur"], post = programs["post"];
            Colors palette = Colors.All[settings.Palette];
            double time = voice.Motion * (.28 + settings.Speed * 1.9) + (settings.Seed % 97) * .083;

            Action<ShaderProgram> common = p =>
            {
                p.Set("uTime", time);
                p.Set("uEnergy", voice.Energy);
                p.Set("uPresence", voice.Presence);
                p.Set("uOvertone", voice.Overtone);
                p.Set("uPitch", voice.PitchScale);
                p.Set("uCentroid", voice.Centroid);
                p.Set("uDynamics", Number.Clamp(voice.Dynamics, 0, 1));
                p.Set("uDetail", settings.Detail);
                p.Set("uGlow", settings.Glow);
                p.Set("uBright", settings.Brightness);
                p.Set("uDensity", settings.Particles);
                p.Set("uSensitivity", settings.Sensitivity);
                p.Set("uSeed", settings.Seed % 1000);
                p.Set("uFollow", settings.FollowColor ? 1 : 0);
                p.Set("uOverlay", overlay ? 1 : 0);
                p.Set("uQuality", supersample > 1 ? 1 : .55);
                p.Set("uDark", palette.Dark); p.Set("uSide", palette.Side); p.Set("uBody", palette.Body);
                p.Set("uLight", palette.Light); p.Set("uAlt", palette.Alternate);
            };

            // 1. Сцена в высоком разрешении (HDR). В режиме «Кино» на переходе рисуются два плана и смешиваются.
            Target picture = targets.Scene;
            if (settings.Mode == VisualMode.Cinema)
            {
                int shot = (int)Math.Floor(voice.Seconds / ShotSeconds);
                double within = voice.Seconds - shot * ShotSeconds;
                DrawScene(programs[Shots[shot % Shots.Length]], common, targets.Scene, Dolly(within));
                double fade = Number.Smooth((within - (ShotSeconds - FadeSeconds)) / FadeSeconds);
                if (fade > 0)
                {
                    DrawScene(programs[Shots[(shot + 1) % Shots.Length]], common, targets.SceneB, Dolly(within - ShotSeconds));
                    ShaderProgram mix = programs["mix"];
                    mix.Use(); common(mix);
                    targets.SceneMix.Bind();
                    mix.Set("uRes", targets.SceneMix.Width, targets.SceneMix.Height);
                    mix.Set("uMix", fade);
                    targets.Scene.Sample(0); mix.SetSampler("uSceneA", 0);
                    targets.SceneB.Sample(1); mix.SetSampler("uSceneB", 1);
                    Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);
                    picture = targets.SceneMix;
                }
            }
            else
            {
                string name = settings.Mode == VisualMode.LivingCymatics ? "cymatics" : settings.Mode == VisualMode.Voyage ? "voyage" : "fractal";
                DrawScene(programs[name], common, targets.Scene, 0);
            }
            // 2. Лучи света из яркой маски.
            rays.Use(); common(rays);
            targets.Rays.Bind();
            rays.Set("uRes", targets.Rays.Width, targets.Rays.Height);
            picture.Sample(0); rays.SetSampler("uSource", 0);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);
            // 3. Свечение: размытие в двух масштабах.
            blur.Use(); common(blur);
            Blur(blur, picture, targets.Bloom1, .35);
            Blur(blur, targets.Bloom1[1], targets.Bloom2, 0);
            // 4. Итоговый кадр: свечение, лучи, тональная кривая, дизеринг.
            post.Use(); common(post);
            targets.Output.Bind();
            post.Set("uRes", width, height);
            post.Set("uFrame", frameSeed);
            picture.Sample(0); post.SetSampler("uScene", 0);
            targets.Bloom1[1].Sample(1); post.SetSampler("uBloom1", 1);
            targets.Bloom2[1].Sample(2); post.SetSampler("uBloom2", 2);
            targets.Rays.Sample(3); post.SetSampler("uRays", 3);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);

            Gl.glPixelStorei(Gl.PACK_ALIGNMENT, 1);
            GCHandle pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { Gl.glReadPixels(0, 0, width, height, Gl.BGR, Gl.UNSIGNED_BYTE, pin.AddrOfPinnedObject()); }
            finally { pin.Free(); }
            int error = Gl.glGetError();
            if (error != 0) throw new InvalidOperationException("OpenGL вернул ошибку 0x" + error.ToString("X"));
        }

        // Камера в плане «Кино» стартует уже близко (0,4) и продолжает наезд до конца плана.
        private static double Dolly(double within) { return .4 + .6 * Number.Clamp(within / ShotSeconds, -1, 1); }

        private static void DrawScene(ShaderProgram scene, Action<ShaderProgram> common, Target target, double dolly)
        {
            scene.Use(); common(scene);
            target.Bind();
            scene.Set("uRes", target.Width, target.Height);
            scene.Set("uDolly", dolly);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);
        }

        private static void Blur(ShaderProgram blur, Target source, Target[] chain, double threshold)
        {
            chain[0].Bind();
            blur.Set("uRes", chain[0].Width, chain[0].Height);
            source.Sample(0); blur.SetSampler("uSource", 0);
            blur.Set("uStep", 1.0 / chain[0].Width, 0);
            blur.Set("uThreshold", threshold);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);
            chain[1].Bind();
            chain[0].Sample(0);
            blur.Set("uStep", 0, 1.0 / chain[1].Height);
            blur.Set("uThreshold", 0);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 3);
        }

        private static void CopyFlipped(byte[] pixels, Bitmap bitmap)
        {
            var bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try
            {
                int row = bitmap.Width * 3;
                for (int y = 0; y < bitmap.Height; y++)
                    Marshal.Copy(pixels, (bitmap.Height - 1 - y) * row, IntPtr.Add(data.Scan0, y * data.Stride), row);
            }
            finally { bitmap.UnlockBits(data); }
        }

        public void Dispose()
        {
            work.CompleteAdding();
            if (Thread.CurrentThread != thread) thread.Join(5000);
        }

        private sealed class ShaderProgram : IDisposable
        {
            private const string Vertex = "#version 330\nvoid main() { vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);" +
                " gl_Position = vec4(p * 2. - 1., 0., 1.); }\n";
            private readonly uint id;
            private readonly Dictionary<string, int> locations = new Dictionary<string, int>();

            public ShaderProgram(string fragment)
            {
                uint vs = Compile(Gl.VERTEX_SHADER, Vertex), fs = Compile(Gl.FRAGMENT_SHADER, "#version 330\n" + fragment);
                id = Gl.CreateProgram();
                Gl.AttachShader(id, vs); Gl.AttachShader(id, fs);
                Gl.LinkProgram(id);
                Gl.DeleteShader(vs); Gl.DeleteShader(fs);
                int status;
                Gl.GetProgramiv(id, Gl.LINK_STATUS, out status);
                if (status == 0) throw new InvalidOperationException("шейдер не собран: " + Log(id, false));
            }

            private static uint Compile(int type, string source)
            {
                uint shader = Gl.CreateShader(type);
                Gl.ShaderSource(shader, 1, new[] { source }, null);
                Gl.CompileShader(shader);
                int status;
                Gl.GetShaderiv(shader, Gl.COMPILE_STATUS, out status);
                if (status == 0) throw new InvalidOperationException("ошибка компиляции шейдера: " + Log(shader, true));
                return shader;
            }

            private static string Log(uint item, bool shader)
            {
                int size;
                if (shader) Gl.GetShaderiv(item, Gl.INFO_LOG_LENGTH, out size); else Gl.GetProgramiv(item, Gl.INFO_LOG_LENGTH, out size);
                var text = new StringBuilder(Math.Max(1, size));
                int length;
                if (shader) Gl.GetShaderInfoLog(item, text.Capacity, out length, text); else Gl.GetProgramInfoLog(item, text.Capacity, out length, text);
                return text.ToString();
            }

            public void Use() { Gl.UseProgram(id); }

            private int Location(string name)
            {
                int location;
                if (!locations.TryGetValue(name, out location)) locations[name] = location = Gl.GetUniformLocation(id, name);
                return location;
            }

            public void Set(string name, double x) { int l = Location(name); if (l >= 0) Gl.Uniform1f(l, (float)x); }
            // Отдельное имя нужно намеренно: glUniform1i для float-переменной даёт GL_INVALID_OPERATION (0x502).
            public void SetSampler(string name, int x) { int l = Location(name); if (l >= 0) Gl.Uniform1i(l, x); }
            public void Set(string name, double x, double y) { int l = Location(name); if (l >= 0) Gl.Uniform2f(l, (float)x, (float)y); }

            // Цвета палитры передаются в линейном пространстве, чтобы свет складывался физически правдоподобно.
            public void Set(string name, Color c)
            {
                int l = Location(name);
                if (l >= 0) Gl.Uniform3f(l, (float)Math.Pow(c.R / 255.0, 2.2), (float)Math.Pow(c.G / 255.0, 2.2), (float)Math.Pow(c.B / 255.0, 2.2));
            }

            public void Dispose() { Gl.DeleteProgram(id); }
        }

        private sealed class Target : IDisposable
        {
            public readonly int Width, Height;
            private uint texture, framebuffer;

            public Target(int width, int height, bool hdr)
            {
                Width = Math.Max(1, width); Height = Math.Max(1, height);
                Gl.glGenTextures(1, out texture);
                Gl.glBindTexture(Gl.TEXTURE_2D, texture);
                Gl.glTexImage2D(Gl.TEXTURE_2D, 0, hdr ? Gl.RGBA16F : Gl.RGBA8, Width, Height, 0, Gl.RGBA, Gl.FLOAT, IntPtr.Zero);
                Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MIN_FILTER, Gl.LINEAR);
                Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MAG_FILTER, Gl.LINEAR);
                Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_S, Gl.CLAMP_TO_EDGE);
                Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_T, Gl.CLAMP_TO_EDGE);
                Gl.GenFramebuffers(1, out framebuffer);
                Gl.BindFramebuffer(Gl.FRAMEBUFFER, framebuffer);
                Gl.FramebufferTexture2D(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.TEXTURE_2D, texture, 0);
                if (Gl.CheckFramebufferStatus(Gl.FRAMEBUFFER) != Gl.FRAMEBUFFER_COMPLETE)
                    throw new InvalidOperationException("видеокарта не создала буфер кадра " + Width + "×" + Height + ".");
            }

            public void Bind() { Gl.BindFramebuffer(Gl.FRAMEBUFFER, framebuffer); Gl.glViewport(0, 0, Width, Height); }
            public void Sample(int unit) { Gl.ActiveTexture(Gl.TEXTURE0 + unit); Gl.glBindTexture(Gl.TEXTURE_2D, texture); }

            public void Dispose()
            {
                if (framebuffer != 0) Gl.DeleteFramebuffers(1, ref framebuffer);
                if (texture != 0) Gl.glDeleteTextures(1, ref texture);
            }
        }

        private sealed class Targets : IDisposable
        {
            public readonly int Width, Height;
            public readonly double Supersample;
            public readonly Target Scene, Rays, Output;
            private Target sceneB, sceneMix;
            public readonly Target[] Bloom1, Bloom2;

            public Targets(int width, int height, double supersample)
            {
                Width = width; Height = height; Supersample = supersample;
                Scene = new Target((int)Math.Round(width * supersample), (int)Math.Round(height * supersample), true);
                Rays = new Target(width / 2, height / 2, true);
                Bloom1 = new[] { new Target(width / 4, height / 4, true), new Target(width / 4, height / 4, true) };
                Bloom2 = new[] { new Target(width / 8, height / 8, true), new Target(width / 8, height / 8, true) };
                Output = new Target(width, height, false);
            }

            // Буферы второго плана создаются только для режима «Кино».
            public Target SceneB { get { return sceneB ?? (sceneB = new Target(Scene.Width, Scene.Height, true)); } }
            public Target SceneMix { get { return sceneMix ?? (sceneMix = new Target(Scene.Width, Scene.Height, true)); } }

            public void Dispose()
            {
                Scene.Dispose(); Rays.Dispose(); Output.Dispose();
                if (sceneB != null) sceneB.Dispose();
                if (sceneMix != null) sceneMix.Dispose();
                foreach (Target t in Bloom1) t.Dispose();
                foreach (Target t in Bloom2) t.Dispose();
            }
        }
    }
}
