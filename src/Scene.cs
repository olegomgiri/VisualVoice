using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace VoiceGeometry
{
    internal sealed class Logo : IDisposable
    {
        public readonly Bitmap Image;
        public LogoPosition Position = LogoPosition.BottomRight;
        public double Size = .18, Opacity = .85;
        private Logo(Bitmap image) { Image = image; }

        public static Logo Open(string path)
        {
            using (var source = System.Drawing.Image.FromFile(path))
            {
                if (source.RawFormat.Guid != ImageFormat.Png.Guid)
                    throw new InvalidDataException("Выберите логотип в формате PNG.");
                double scale = Math.Min(1, 1500.0 / Math.Max(source.Width, source.Height));
                var bitmap = new Bitmap(Math.Max(1, (int)Math.Round(scale * source.Width)),
                    Math.Max(1, (int)Math.Round(scale * source.Height)), PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                }
                return new Logo(bitmap);
            }
        }

        public Logo Copy() { return new Logo((Bitmap)Image.Clone()) { Position = Position, Size = Size, Opacity = Opacity }; }

        public void Draw(Graphics g, int width, int height)
        {
            float span = Math.Min(width, height);
            float margin = span * .062f;
            float scale = (float)(span * Size / Math.Max(Image.Width, Image.Height));
            float w = Image.Width * scale, h = Image.Height * scale;
            bool vertical = height > width;
            bool left = Position == LogoPosition.TopLeft || Position == LogoPosition.BottomLeft;
            bool top = Position == LogoPosition.TopRight || Position == LogoPosition.TopLeft;
            float x = left ? margin : width - (vertical ? width * .15f : margin) - w;
            float y = top ? (vertical ? height * .11f : margin) : height - (vertical ? height * .17f : margin) - h;
            if (Position == LogoPosition.Center) { x = (width - w) / 2; y = (height - h) / 2; }
            var target = Rectangle.Round(new RectangleF(x, y, w, h));
            if (target.Width <= 0 || target.Height <= 0) return;
            using (var attributes = new ImageAttributes())
            {
                var alpha = new ColorMatrix { Matrix33 = (float)Opacity };
                attributes.SetColorMatrix(alpha);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Image, target, 0, 0, Image.Width, Image.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        public void Dispose() { Image.Dispose(); }
    }

    internal sealed class Ink
    {
        public readonly Graphics G;
        public readonly Color Main, Light, Secondary;
        public readonly double Power, Glow, Time, Form, Detail;

        public Ink(Graphics graphics, VisualSettings settings, VoiceFrame voice, double opacity)
        {
            this.G = graphics;
            Colors palette = Colors.All[settings.Palette];
            double hue = settings.FollowColor ? .13 + .66 * voice.Centroid + .09 * Math.Sin(voice.Overtone * .58) : .0;
            Main = settings.Palette == 6 && settings.FollowColor
                ? Colors.Spectral(voice.Centroid * .83 + .17 * (.5 + .5 * Math.Sin(voice.Overtone * .39)))
                : Colors.Blend(palette.Body, palette.Alternate, hue);
            Light = Colors.Blend(palette.Light, Main, .15 + hue * .14);
            Secondary = Colors.Blend(palette.Alternate, palette.Body, hue * .58);
            Power = opacity * voice.Presence * (.3 + .7 * voice.Energy) * (.28 + 1.05 * settings.Brightness);
            Glow = settings.Glow;
            Time = voice.Motion * (.28 + settings.Speed * 1.9) + (settings.Seed % 97) * .083;
            Form = 2 + (voice.Overtone - 2) * (.69 + settings.Sensitivity * .51);
            Detail = Number.Clamp(settings.Detail + (voice.Centroid - .5) * .24, 0, 1);
        }

        public void Path(GraphicsPath path, Color color, double alpha, float width, bool glow)
        {
            if (path.PointCount < 2) return;
            if (glow && Glow > .015)
            {
                using (var outer = new Pen(Colors.Alpha(color, Power * alpha * Glow * .17), width + .011f))
                    G.DrawPath(outer, path);
                using (var inner = new Pen(Colors.Alpha(color, Power * alpha * Glow * .27), width + .0048f))
                    G.DrawPath(inner, path);
            }
            using (var line = new Pen(Colors.Alpha(color, Power * alpha), width))
                G.DrawPath(line, path);
        }

        public void Ring(float x, float y, float radius, double width, Color color, double alpha)
        {
            using (var pen = new Pen(Colors.Alpha(color, Power * alpha), (float)width))
                G.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
        }

        public static PointF Polar(double angle, double radius)
        { return new PointF((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius)); }
    }

    internal sealed class Scene : IDisposable
    {
        private readonly Mandala mandala = new Mandala();
        private readonly Chladni chladni = new Chladni();
        private readonly Particles particles = new Particles();
        private readonly Atmosphere atmosphere = new Atmosphere();
        private readonly ExtendedModes extended = new ExtendedModes();
        private Bitmap backdrop, gpuFrame;
        private int lastPalette = -1, gpuFrames;
        // 2 = рендер сцены в двойном разрешении и сглаживание при уменьшении (для экспорта).
        public double Supersample = 1;
        // true: кадр будет наложен поверх видео, фон делается чёрным.
        public bool Overlay;
        private static readonly VisualMode[] Sequence = { VisualMode.Mandala, VisualMode.Chladni,
            VisualMode.Water, VisualMode.Particles, VisualMode.Organic, VisualMode.Fractal };

        public void Draw(Graphics g, int width, int height, VisualSettings settings, VoiceFrame voice, Logo logo)
        {
            if (width <= 0 || height <= 0) return;
            if (GpuRenderer.Handles(settings.Mode))
            {
                GpuRenderer gpu = GpuRenderer.Shared;
                if (gpu != null)
                {
                    if (gpuFrame == null || gpuFrame.Width != width || gpuFrame.Height != height)
                    {
                        if (gpuFrame != null) gpuFrame.Dispose();
                        gpuFrame = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                    }
                    gpu.Render(gpuFrame, settings, voice, Supersample, ++gpuFrames % 4096, Overlay);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(gpuFrame, 0, 0);
                    g.CompositingMode = CompositingMode.SourceOver;
                    if (logo != null) logo.Draw(g, width, height);
                    return;
                }
                // Без видеокарты показываем ближайший режим, нарисованный процессором.
                settings = settings.Copy();
                settings.Mode = settings.Mode == VisualMode.LivingCymatics ? VisualMode.Chladni
                    : settings.Mode == VisualMode.Cinema ? VisualMode.Auto : VisualMode.Fractal;
            }
            EnsureBackdrop(width, height, settings.Palette);
            g.DrawImageUnscaled(backdrop, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            float shortSide = Math.Min(width, height);
            float baseSize = shortSide * .408f;
            float centerY = height * (height > width ? .49f : .50f);
            GraphicsState environment = g.Save();
            g.TranslateTransform(width * .5f, centerY);
            g.ScaleTransform(baseSize, baseSize);
            var aura = new Ink(g, settings, voice, 1);
            atmosphere.Draw(aura, (float)width / (2 * baseSize), (float)height / (2 * baseSize), settings.Seed, settings.Particles);
            GraphicsState figure = g.Save();
            float zoom = (float)(.86 + .21 * voice.PitchScale + (voice.Energy - .5) * .055 + voice.Dynamics * .015);
            g.ScaleTransform(zoom, zoom);
            if (voice.Presence > .015)
            {
                if (settings.Mode == VisualMode.Auto)
                {
                    int slot = (int)voice.Auto;
                    double next = voice.Auto - slot;
                    DrawMode(Sequence[slot % Sequence.Length], new Ink(g, settings, voice, 1 - next), settings);
                    if (next > .004) DrawMode(Sequence[(slot + 1) % Sequence.Length], new Ink(g, settings, voice, next), settings);
                }
                else DrawMode(settings.Mode, aura, settings);
            }
            g.Restore(figure);
            g.Restore(environment);
            if (logo != null) logo.Draw(g, width, height);
        }

        private void DrawMode(VisualMode mode, Ink ink, VisualSettings settings)
        {
            switch (mode)
            {
                case VisualMode.Mandala: mandala.Draw(ink, settings); break;
                case VisualMode.Chladni: chladni.Draw(ink, settings); break;
                case VisualMode.Particles: particles.Draw(ink, settings); break;
                default: extended.Draw(mode, ink, settings); break;
            }
        }

        private void EnsureBackdrop(int width, int height, int index)
        {
            if (backdrop != null && backdrop.Width == width && backdrop.Height == height && lastPalette == index) return;
            if (backdrop != null) backdrop.Dispose();
            lastPalette = index;
            Colors palette = Colors.All[index];
            backdrop = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(backdrop))
            using (var gradient = new LinearGradientBrush(new Rectangle(0, 0, width, height),
                Colors.Blend(palette.Dark, palette.Side, .24), palette.Dark, 61f))
            {
                g.FillRectangle(gradient, 0, 0, width, height);
                float small = Math.Min(width, height);
                Halo(g, width * .51f, height * .48f, Math.Max(width * .46f, small * .82f),
                    Math.Max(height * .53f, small * .82f), palette.Side, 196);
                Halo(g, width * .18f, height * .32f, width * .67f, height * .69f, palette.Body, 19);
                Halo(g, width * .83f, height * .65f, width * .62f, height * .71f, palette.Alternate, 16);
            }
        }

        private static void Halo(Graphics g, float x, float y, float rx, float ry, Color hue, double alpha)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x - rx, y - ry, rx * 2, ry * 2);
                using (var fill = new PathGradientBrush(path))
                {
                    fill.CenterPoint = new PointF(x, y);
                    fill.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Colors.Alpha(hue, 0), Colors.Alpha(hue, alpha * .38), Colors.Alpha(hue, alpha) },
                        Positions = new[] { 0f, .52f, 1f }
                    };
                    g.FillPath(fill, path);
                }
            }
        }

        public void Dispose() { if (backdrop != null) backdrop.Dispose(); if (gpuFrame != null) gpuFrame.Dispose(); }
    }

    internal sealed class Atmosphere
    {
        private int seed;
        private readonly float[] x = new float[132], y = new float[132], shine = new float[132];
        private bool hasSeed;

        public void Draw(Ink ink, float halfWidth, float halfHeight, int seedValue, double density)
        {
            if (!hasSeed || seed != seedValue)
            {
                seed = seedValue;
                hasSeed = true;
                var random = new Random(seed);
                for (int i = 0; i < x.Length; i++)
                {
                    x[i] = (float)(random.NextDouble() * 2 - 1);
                    y[i] = (float)(random.NextDouble() * 2 - 1);
                    shine[i] = (float)random.NextDouble();
                }
            }
            using (var dust = new SolidBrush(Color.White))
            {
                int count = 42 + (int)(density * (x.Length - 42));
                for (int i = 0; i < count; i++)
                {
                    float px = x[i] * halfWidth * .99f, py = y[i] * halfHeight * .99f;
                    if (px * px + py * py < .79) continue;
                    float size = .00135f + .0031f * shine[i];
                    float drift = (float)(.014 * Math.Sin(i * 2.63 + ink.Time * .26));
                    dust.Color = Colors.Alpha(ink.Main, (6 + ink.Power * (18 + 72 * shine[i] * shine[i])));
                    ink.G.FillEllipse(dust, px + drift, py + drift * .52f, size, size);
                }
            }
            if (ink.Power < .025) return;
            // Contour lines extend into the available landscape or portrait space.
            float reach = Math.Max(halfWidth, halfHeight);
            float angle = halfWidth > halfHeight ? -12 : 78;
            GraphicsState saved = ink.G.Save();
            ink.G.RotateTransform(angle);
            for (int i = 0; i < 5; i++)
            {
                float r = .97f + i * .12f + (float)(.009 * Math.Sin(ink.Time * .57 + i * .8));
                float longRadius = r * (1 + (reach - 1.15f) * .48f);
                using (var pen = new Pen(Colors.Alpha(ink.Secondary, ink.Power * (32 - i * 4)), .0018f))
                {
                    RectangleF ellipse = new RectangleF(-longRadius, -r, longRadius * 2, r * 2);
                    ink.G.DrawArc(pen, ellipse, 155 + i * 3, 59);
                    ink.G.DrawArc(pen, ellipse, -25 + i * 3, 59);
                }
            }
            ink.G.Restore(saved);
        }
    }
}
