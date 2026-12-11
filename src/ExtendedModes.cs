using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace VoiceGeometry
{
    internal sealed class ExtendedModes
    {
        private readonly PointF[] points = new PointF[241];
        public void Draw(VisualMode mode, Ink ink, VisualSettings settings)
        {
            if (mode == VisualMode.Water) Water(ink);
            if (mode == VisualMode.Fractal) Fractal(ink);
            if (mode == VisualMode.Organic) Organic(ink, settings.Particles);
        }

        private void Water(Ink ink)
        {
            double cycle = ink.Time * 2.2;
            double harmonic = Number.Clamp(2.2 + ink.Form * .47, 3, 17);
            int lobes = (int)harmonic;
            double morph = Number.Smooth(harmonic - lobes);
            int rings = 13 + (int)(12 * ink.Detail);
            for (int ring = 1; ring <= rings; ring++)
            {
                double f = ring / (double)rings;
                double outward = 2 * Math.PI * f * (2.1 + .19 * harmonic) - cycle;
                double slow = Math.Sin(outward);
                for (int i = 0; i < points.Length; i++)
                {
                    double angle = 2 * Math.PI * i / (points.Length - 1);
                    double interference = Number.Mix(Math.Sin(lobes * angle + outward),
                        Math.Sin((lobes + 1) * angle + outward), morph);
                    double wave = Math.Sin(outward - 3 * angle) * Math.Cos(2 * angle + cycle * .54);
                    double radius = .034 + f * .94 + (.012 * wave + .018 * interference) * (.36 + .64 * f) + .007 * slow;
                    double shift = .075 * Math.Sin(f * 6.1 - cycle * .33);
                    points[i] = new PointF((float)(Math.Cos(angle) * radius + shift),
                        (float)(Math.Sin(angle) * radius * (.79 + f * .16) + shift * .44));
                }
                double reflection = (.5 + .5 * slow) * (.5 + .5 * slow);
                using (var path = new GraphicsPath())
                {
                    path.AddLines(points);
                    Color sheen = Colors.Blend(ink.Secondary, ink.Main, .54 + reflection * .35);
                    sheen = Colors.Blend(sheen, ink.Light, reflection * .63);
                    ink.Path(path, sheen, (49 + 158 * reflection) * (1.1 - .34 * f),
                        (float)(.0019 + .0021 * reflection), ring % 2 == 0);
                }
            }
        }

        private void Fractal(Ink ink)
        {
            double form = Number.Clamp(3.1 + ink.Form * .22, 4, 9);
            int spokes = (int)form;
            double morph = Number.Smooth(form - spokes);
            double angle = ink.Time * .061;
            PaintBranches(ink, spokes, angle, 1 - morph);
            if (morph > .004) PaintBranches(ink, spokes + 1, angle, morph);
            ink.Ring(0, 0, .955f, .0018, ink.Secondary, 66);
            ink.Ring(0, 0, .067f, .0023, ink.Light, 155);
        }

        private static void PaintBranches(Ink ink, int spokes, double angle, double opacity)
        {
            var traces = new[] { new GraphicsPath(), new GraphicsPath(), new GraphicsPath(), new GraphicsPath() };
            double bend = .58 + .17 * Math.Sin(ink.Form * .49 + ink.Time * .21);
            try
            {
                int depth = 4;
                double ratio = .59 + .075 * ink.Detail;
                for (int i = 0; i < spokes; i++)
                {
                    double direction = angle + i * 2 * Math.PI / spokes;
                    PointF start = Ink.Polar(direction, .071);
                    Branch(traces, start, direction, .337, bend, ratio, 0, depth);
                }
                for (int i = 0; i < traces.Length; i++)
                {
                    Color light = Colors.Blend(ink.Light, ink.Secondary, i * .235);
                    ink.Path(traces[i], light, opacity * (207 - 37 * i), .0038f - i * .00055f, i <= 2);
                }
            }
            finally { foreach (GraphicsPath path in traces) path.Dispose(); }
        }

        private static void Branch(GraphicsPath[] traces, PointF start, double direction, double length,
            double bend, double ratio, int level, int depth)
        {
            PointF unit = Ink.Polar(direction, length);
            PointF end = new PointF(start.X + unit.X, start.Y + unit.Y);
            PointF normal = Ink.Polar(direction + Math.PI / 2, length * .18);
            var startHandle = new PointF(start.X + unit.X * .33f + normal.X, start.Y + unit.Y * .33f + normal.Y);
            var endHandle = new PointF(start.X + unit.X * .66f + normal.X, start.Y + unit.Y * .66f + normal.Y);
            traces[level].StartFigure();
            traces[level].AddBezier(start, startHandle, endHandle, end);
            if (level + 1 >= depth) return;
            Branch(traces, end, direction - bend, length * ratio, bend * .94, ratio, level + 1, depth);
            Branch(traces, end, direction + bend, length * ratio, bend * .94, ratio, level + 1, depth);
            Branch(traces, new PointF(start.X + unit.X * .55f + normal.X * .7f, start.Y + unit.Y * .55f + normal.Y * .7f),
                direction + bend * 1.65, length * ratio * .79, bend, ratio, level + 1, depth);
        }

        private void Organic(Ink ink, double density)
        {
            double form = Number.Clamp(3.5 + ink.Form * .53, 4, 19);
            int lobes = (int)form;
            double morph = Number.Smooth(form - lobes);
            int membranes = 9 + (int)(ink.Detail * 9);
            double turn = ink.Time * .32;
            for (int layer = membranes; layer >= 0; layer--)
            {
                double p = layer / (double)membranes;
                double radius = .116 + p * .61;
                double breathing = .025 * Math.Sin(turn * 2.1 - p * 4.1);
                double offset = turn + p * 2.64;
                for (int i = 0; i < points.Length; i++)
                {
                    double a = 2 * Math.PI * i / (points.Length - 1);
                    double fold = Number.Mix(Math.Cos(a * lobes + offset), Math.Cos(a * (lobes + 1) + offset), morph);
                    double cell = radius * (1 + (.21 - .082 * p) * fold + .11 * Math.Sin(a * 3 - offset) + .052 * Math.Cos(a * 2 + offset)) + breathing;
                    double shift = .048 * Math.Sin(p * 4 + turn);
                    points[i] = new PointF((float)(cell * Math.Cos(a) + shift), (float)(cell * Math.Sin(a) - shift * .53));
                }
                using (var path = new GraphicsPath())
                {
                    path.AddLines(points);
                    path.CloseFigure();
                    Color tone = Colors.Blend(ink.Secondary, ink.Main, .53 + .44 * Math.Cos(p * 3.25 + .22));
                    if (layer % 5 == 0)
                    {
                        using (var fill = new SolidBrush(Colors.Alpha(tone, ink.Power * (18 + 10 * (1 - p))))) ink.G.FillPath(fill, path);
                        tone = Colors.Blend(tone, ink.Light, .43);
                    }
                    ink.Path(path, tone, layer % 5 == 0 ? 205 : 98 + 44 * Math.Sin(p * 3), .0027f, layer % 3 == 0);
                }
            }
            using (var dust = new SolidBrush(Colors.Alpha(ink.Main, ink.Power * 137)))
            {
                int count = 18 + (int)(density * 64);
                for (int i = 0; i < count; i++)
                {
                    double a = i * 2.399963, r = .11 + Math.Sqrt(i / (double)count) * .79;
                    PointF dot = Ink.Polar(a + turn * .59, r + .02 * Math.Sin(a * 2 - turn));
                    float size = i % 5 == 0 ? .008f : .0048f;
                    ink.G.FillEllipse(dust, dot.X, dot.Y, size, size);
                }
            }
        }
    }
}
