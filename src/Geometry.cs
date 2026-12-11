using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace VoiceGeometry
{
    internal sealed class Mandala
    {
        private const int Steps = 360;
        private readonly PointF[] points = new PointF[Steps + 1];
        private readonly float[] cosine = new float[Steps + 1], sine = new float[Steps + 1];

        public Mandala()
        {
            for (int i = 0; i <= Steps; i++)
            {
                double angle = 2 * Math.PI * i / Steps;
                cosine[i] = (float)Math.Cos(angle);
                sine[i] = (float)Math.Sin(angle);
            }
        }

        public void Draw(Ink ink, VisualSettings settings)
        {
            double lobes = Number.Clamp(3.2 + ink.Form * .89, 4, 27);
            int order = (int)lobes;
            double fold = Number.Smooth(lobes - order);
            int strands = 8 + (int)(ink.Detail * 13);
            GraphicsState saved = ink.G.Save();
            ink.G.RotateTransform((float)(-11 + ink.Time * 2.45));
            ink.Ring(0, 0, .985f, .00165, ink.Secondary, 61);
            ink.Ring(0, 0, .966f, .00115, ink.Main, 49);
            ink.Ring(0, 0, .857f, .0012, ink.Main, 30);
            for (int line = 0; line < strands; line++)
            {
                double fraction = line / (double)(strands - 1);
                double phase = fraction * 3.8 + ink.Time * .34;
                double depth = .33 + .48 * fraction;
                double width = .126 + .059 * Math.Sin(Math.PI * fraction);
                for (int i = 0; i <= Steps; i++)
                {
                    double angle = 2 * Math.PI * i / Steps;
                    double a = order * angle, b = a + angle;
                    double scallop = Number.Mix(Math.Cos(a + phase) + .28 * Math.Cos(2 * a - phase * .4),
                        Math.Cos(b + phase) + .28 * Math.Cos(2 * b - phase * .4), fold);
                    double beat = Number.Mix(Math.Sin(a - phase * .9), Math.Sin(b - phase * .9), fold);
                    double radius = depth + width * scallop + .022 * beat * Math.Sin(3 * angle - ink.Time * .4);
                    points[i] = new PointF((float)(radius * cosine[i]), (float)(radius * sine[i]));
                }
                Color hue = Colors.Blend(ink.Secondary, ink.Main, Math.Sin(Math.PI * fraction));
                if (line % 4 == 0) hue = Colors.Blend(hue, ink.Light, .47);
                using (var path = new GraphicsPath())
                {
                    path.AddLines(points);
                    ink.Path(path, hue, 102 + 90 * Math.Sin(Math.PI * fraction) + (line % 4 == 0 ? 37 : 0),
                        line % 4 == 0 ? .0032f : .0021f, line % 3 == 0);
                }
            }
            for (int layer = 0; layer < 5; layer++)
            {
                double phase = layer * .59 - ink.Time * .34;
                for (int i = 0; i <= Steps; i++)
                {
                    double a = 2 * Math.PI * i / Steps;
                    double petal = Number.Mix(Math.Cos(order * a + phase), Math.Cos((order + 1) * a + phase), fold);
                    double r = .141 + .027 * layer + (.072 - .006 * layer) * petal;
                    points[i] = new PointF((float)(r * cosine[i]), (float)(r * sine[i]));
                }
                using (var path = new GraphicsPath())
                {
                    path.AddLines(points);
                    ink.Path(path, layer == 0 ? ink.Light : ink.Main, 214 - layer * 19, .00265f, true);
                }
            }
            ink.Ring(0, 0, .059f, .0019, ink.Secondary, 137);
            ink.Ring(0, 0, .038f, .0031, ink.Light, 205);
            DrawPearls(ink, order, fold, settings);
            ink.G.Restore(saved);
        }

        private static void DrawPearls(Ink ink, int order, double fold, VisualSettings settings)
        {
            int count = 48 + (int)(settings.Particles * 120);
            using (var brush = new SolidBrush(ink.Main))
            {
                for (int i = 0; i < count; i++)
                {
                    double angle = 2 * Math.PI * i / count;
                    double wave = Number.Mix(Math.Cos(angle * order + ink.Time * .34), Math.Cos(angle * (order + 1) + ink.Time * .34), fold);
                    float radius = i % 4 == 0 ? .994f : (.905f + (float)(wave * .035));
                    PointF p = Ink.Polar(angle, radius);
                    float size = i % 4 == 0 ? .0081f : .0046f;
                    brush.Color = Colors.Alpha(i % 4 == 0 ? ink.Light : ink.Main, ink.Power * (64 + (wave + 1) * 53));
                    ink.G.FillEllipse(brush, p.X - size * .5f, p.Y - size * .5f, size, size);
                }
            }
        }
    }

    internal sealed class Chladni
    {
        private struct Segment
        {
            public PointF From, To;
            public float Distance;
        }

        private const int Grid = 72;
        private const int ModeCount = 21;
        private static readonly int[,] Modes = { { 1, 3 }, { 2, 3 }, { 2, 4 }, { 3, 4 }, { 2, 5 }, { 3, 5 },
            { 4, 5 }, { 3, 6 }, { 4, 6 }, { 5, 6 }, { 3, 7 }, { 4, 7 }, { 5, 7 }, { 6, 7 }, { 4, 8 },
            { 5, 8 }, { 6, 8 }, { 5, 9 }, { 6, 9 }, { 7, 9 }, { 7, 10 } };
        private readonly Segment[][] patterns = new Segment[ModeCount][];
        private readonly double[] sample = new double[3800], grain = new double[3800], phase = new double[3800];
        private int seed;
        private bool hasSeed;

        public void Draw(Ink ink, VisualSettings settings)
        {
            if (!hasSeed || seed != settings.Seed)
            {
                hasSeed = true; seed = settings.Seed;
                var random = new Random(seed);
                for (int i = 0; i < sample.Length; i++)
                {
                    sample[i] = random.NextDouble();
                    grain[i] = random.NextDouble();
                    phase[i] = random.NextDouble() * 2 * Math.PI;
                }
            }
            double form = Number.Clamp((ink.Form - 2) * .63 + ink.Detail * 2.4, 0, ModeCount - 1);
            int mode = (int)form;
            double blend = Number.Smooth(form - mode);
            int count = 540 + (int)(settings.Particles * 3180);
            GraphicsState save = ink.G.Save();
            ink.G.RotateTransform((float)(8 * Math.Sin(ink.Time * .26)));
            using (var plate = new Pen(Colors.Alpha(ink.Main, ink.Power * 56), .0018f))
                ink.G.DrawRectangle(plate, -.722f, -.722f, 1.444f, 1.444f);
            ink.Ring(0, 0, 1.027f, .0015, ink.Secondary, 37);
            PaintPattern(ink, mode, count, 1 - blend);
            if (blend > .004) PaintPattern(ink, mode + 1, count, blend);
            ink.G.Restore(save);
        }

        private void PaintPattern(Ink ink, int mode, int count, double blend)
        {
            if (patterns[mode] == null) patterns[mode] = Trace(mode);
            Segment[] lines = patterns[mode];
            if (lines.Length == 0 || blend < .005) return;
            using (var path = new GraphicsPath())
            {
                foreach (Segment segment in lines)
                {
                    path.StartFigure();
                    path.AddLine(segment.From, segment.To);
                }
                ink.Path(path, ink.Main, 106 * blend, .00325f, true);
            }
            using (var brush = new SolidBrush(ink.Main))
            {
                double span = lines[lines.Length - 1].Distance;
                for (int i = 0; i < count; i++)
                {
                    double distance = sample[i] * span;
                    int lo = 0, hi = lines.Length - 1;
                    while (lo < hi)
                    {
                        int mid = (lo + hi) / 2;
                        if (lines[mid].Distance < distance) lo = mid + 1; else hi = mid;
                    }
                    Segment s = lines[lo];
                    float start = lo > 0 ? lines[lo - 1].Distance : 0;
                    double fraction = (distance - start) / Math.Max(1e-5, s.Distance - start);
                    float dust = (float)(.019 * Math.Sin(phase[i] + ink.Time * (1.1 + grain[i])) * grain[i]);
                    float x = (float)Number.Mix(s.From.X, s.To.X, fraction) + dust;
                    float y = (float)Number.Mix(s.From.Y, s.To.Y, fraction) + dust * (i % 2 == 0 ? -.7f : .82f);
                    float r = .0028f + .0045f * (float)(grain[i] * grain[i]);
                    brush.Color = Colors.Alpha(i % 4 == 0 ? ink.Light : ink.Main, ink.Power * blend * (66 + 158 * grain[i]));
                    ink.G.FillEllipse(brush, x - r * .5f, y - r * .5f, r, r);
                }
            }
        }

        private static Segment[] Trace(int mode)
        {
            int m = Modes[mode, 0], n = Modes[mode, 1];
            var first = new double[Grid + 1];
            var second = new double[Grid + 1];
            for (int i = 0; i <= Grid; i++)
            {
                double x = Math.PI * i / Grid;
                first[i] = Math.Cos(m * x);
                second[i] = Math.Cos(n * x);
            }
            var lines = new List<Segment>();
            var edges = new PointF[4];
            float distance = 0;
            const float size = 1.41f / Grid;
            for (int row = 0; row < Grid; row++)
            {
                for (int col = 0; col < Grid; col++)
                {
                    double a = first[col] * second[row] - second[col] * first[row] + 1e-10;
                    double b = first[col + 1] * second[row] - second[col + 1] * first[row] + 1e-10;
                    double c = first[col + 1] * second[row + 1] - second[col + 1] * first[row + 1] + 1e-10;
                    double d = first[col] * second[row + 1] - second[col] * first[row + 1] + 1e-10;
                    float x = -.705f + size * col, y = -.705f + size * row;
                    int intersections = 0;
                    if ((a > 0) != (b > 0)) edges[intersections++] = new PointF(x + (float)(size * a / (a - b)), y);
                    if ((b > 0) != (c > 0)) edges[intersections++] = new PointF(x + size, y + (float)(size * b / (b - c)));
                    if ((d > 0) != (c > 0)) edges[intersections++] = new PointF(x + (float)(size * d / (d - c)), y + size);
                    if ((a > 0) != (d > 0)) edges[intersections++] = new PointF(x, y + (float)(size * a / (a - d)));
                    if (intersections == 4 && ((a + b + c + d > 0) != (a > 0)))
                    { PointF swap = edges[1]; edges[1] = edges[3]; edges[3] = swap; }
                    for (int i = 0; i + 1 < intersections; i += 2)
                    {
                        PointF u = edges[i], v = edges[i + 1];
                        float len = (float)Math.Sqrt((u.X - v.X) * (u.X - v.X) + (u.Y - v.Y) * (u.Y - v.Y));
                        if (len < 1e-5f) continue;
                        distance += len;
                        lines.Add(new Segment { From = u, To = v, Distance = distance });
                    }
                }
            }
            return lines.ToArray();
        }
    }

    internal sealed class Particles
    {
        private struct Point
        {
            public double X, Y, Z;
            public Point(double x, double y, double z) { X = x; Y = y; Z = z; }
        }

        private const int Capacity = 4240;
        private readonly Point[,] models = new Point[4, Capacity];
        private readonly double[] size = new double[Capacity];
        private int seed;
        private bool hasSeed;

        public void Draw(Ink ink, VisualSettings settings)
        {
            if (!hasSeed || seed != settings.Seed) Generate(settings.Seed);
            double shape = Math.Max(0, (ink.Form - 2) * .34);
            int from = (int)shape % 4, to = (from + 1) % 4;
            double mix = Number.Smooth(shape - (int)shape);
            double ca = Math.Cos(ink.Time * .47), sa = Math.Sin(ink.Time * .47);
            double cb = Math.Cos(ink.Time * .21 + .27), sb = Math.Sin(ink.Time * .21 + .27);
            int count = 420 + (int)(settings.Particles * (Capacity - 420));
            ink.Ring(0, 0, 1.005f, .0017, ink.Secondary, 35);
            var brushes = new SolidBrush[12];
            try
            {
                for (int j = 0; j < brushes.Length; j++)
                {
                    double depth = j / (double)(brushes.Length - 1);
                    Color color = Colors.Blend(ink.Secondary, ink.Main, depth);
                    color = Colors.Blend(color, ink.Light, Math.Pow(depth, 2) * .73);
                    brushes[j] = new SolidBrush(Colors.Alpha(color, ink.Power * (66 + 216 * depth * depth)));
                }
                using (var bloom = new SolidBrush(Colors.Alpha(ink.Main, ink.Power * ink.Glow * 78)))
                {
                    for (int i = 0; i < count; i++)
                    {
                        Point a = models[from, i], b = models[to, i];
                        double x = Number.Mix(a.X, b.X, mix);
                        double y = Number.Mix(a.Y, b.Y, mix);
                        double z = Number.Mix(a.Z, b.Z, mix);
                        double rot = z * ca - x * sa;
                        double depth = (y * sb + rot * cb) * .5 + .5;
                        double perspective = .92 + depth * .21;
                        float screenX = (float)((x * ca + z * sa) * perspective);
                        float screenY = (float)((y * cb - rot * sb) * perspective);
                        float width = (float)(.00315 + (.00355 + .0055 * size[i]) * depth * depth);
                        if (i % 11 == 0 && depth > .67 && ink.Glow > .04)
                            ink.G.FillEllipse(bloom, screenX - width, screenY - width, width * 2, width * 2);
                        SolidBrush brush = brushes[(int)Number.Clamp(depth * brushes.Length, 0, brushes.Length - 1)];
                        ink.G.FillEllipse(brush, screenX - width * .5f, screenY - width * .5f, width, width);
                    }
                }
            }
            finally { foreach (SolidBrush brush in brushes) if (brush != null) brush.Dispose(); }
        }

        private void Generate(int value)
        {
            seed = value; hasSeed = true;
            var random = new Random(seed);
            for (int i = 0; i < Capacity; i++)
            {
                double u = random.NextDouble() * 2 * Math.PI, v = random.NextDouble() * 2 * Math.PI;
                double z = random.NextDouble() * 2 - 1, radius = Math.Sqrt(1 - z * z);
                double scatter = Math.Pow(random.NextDouble(), 1.6);
                size[i] = scatter;
                double thick = .068 + .107 * scatter;
                models[0, i] = new Point(radius * Math.Cos(u) * .92, radius * Math.Sin(u) * .92, z * .92);
                double ring = .65 + Math.Cos(v) * (.135 + scatter * .075);
                models[1, i] = new Point(ring * Math.Cos(u), ring * Math.Sin(u), (.12 + scatter * .10) * Math.Sin(v));
                double branch = i % 3 * 2 * Math.PI / 3;
                double r = .13 + .75 * u / (2 * Math.PI);
                models[2, i] = new Point(r * Math.Cos(u * 1.45 + branch) + thick * .43 * Math.Cos(v),
                    r * Math.Sin(u * 1.45 + branch) + thick * .43 * Math.Sin(v), z * thick * 1.9);
                double knot = .59 + .24 * Math.Cos(u * 3) + .67 * thick * Math.Cos(v);
                models[3, i] = new Point(knot * Math.Cos(u * 2), knot * Math.Sin(u * 2),
                    .34 * Math.Sin(u * 3) + thick * Math.Sin(v));
            }
        }
    }
}
