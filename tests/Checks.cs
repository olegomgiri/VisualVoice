using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace VoiceGeometry
{
    internal static class Checks
    {
        private sealed class Reporter<T> : IProgress<T>
        {
            public Action<T> Action;
            public void Report(T value) { if (Action != null) Action(value); }
        }

        public static int Main(string[] args)
        {
            try
            {
                string folder = Path.GetFullPath(args[0]);
                string command = args.Length > 1 ? args[1] : "signal";
                Directory.CreateDirectory(folder);
                string wav = Path.Combine(folder, "Harmonic changes.wav");
                if (command == "signal") WriteReference(wav);
                string input = command == "real" || command == "preset" ? args[2] : wav;
                var clock = Stopwatch.StartNew();
                using (AudioTrack audio = AudioTrack.Open(input, new Reporter<int>(), CancellationToken.None))
                {
                    var settings = new VisualSettings();
                    MotionTrack motion = audio.Analysis.CreateMotion(settings.Sensitivity);
                    Console.WriteLine("Analysis: {0:0.00}s ({1:0.00}s audio)", clock.Elapsed.TotalSeconds, audio.Duration);
                    if (command == "signal" || command == "export") CheckSignal(motion);
                    if (command == "signal") ReportGpu();
                    if (command == "signal") SaveFrames(folder, motion, settings);
                    if (command == "preset")
                    {
                        // preset <аудио> <режим>: готовый пресет этого режима, только 9:16.
                        var wanted = (VisualMode)Enum.Parse(typeof(VisualMode), args[3]);
                        foreach (Preset preset in Presets.BuiltIn())
                            if (preset.Settings.Mode == wanted) { settings = preset.Settings; Console.WriteLine("Preset: " + preset.Name); break; }
                        Require(settings.Mode == wanted, "No built-in preset uses this mode.");
                        motion = audio.Analysis.CreateMotion(settings.Sensitivity);
                        ReportGpu();
                        Render(folder, audio, motion, settings, command);
                    }
                    if (command == "export" || command == "real" || command == "cancel" || command == "square")
                    {
                        if (command == "real") SummarizeVoice(audio.Duration, motion);
                        Render(folder, audio, motion, settings, command);
                    }
                }
                return 0;
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
        }

        private static void ReportGpu()
        {
            GpuRenderer gpu = GpuRenderer.Shared;
            Console.WriteLine(gpu != null ? "GPU: " + gpu.Renderer : "GPU unavailable: " + GpuRenderer.Failure);
        }

        private static void CheckSignal(MotionTrack motion)
        {
            double[] times = { 2, 7, 12 };
            double[] orders = { 5, 9, 13 };
            double[] levels = new double[times.Length];
            for (int i = 0; i < times.Length; i++)
            {
                VoiceFrame frame = motion.At(times[i]);
                Console.WriteLine("{0}s: F0={1:0.00}Hz, harmonic={2}, geometry={3:0.00}, energy={4:0.000}", times[i],
                    frame.Fundamental, frame.Order, frame.Overtone, frame.Energy);
                Require(Math.Abs(frame.Fundamental - 121) < 1.3, "The pitch tracker chose an upper harmonic.");
                Require(frame.Order == orders[i] && Math.Abs(frame.Overtone - orders[i]) < .2, "Overtone change was missed.");
                levels[i] = frame.Energy;
            }
            Require(Math.Abs(levels[0] - levels[1]) < .04 && Math.Abs(levels[1] - levels[2]) < .04,
                "The signal comparison did not keep its level.");
            Require(motion.At(14.98).Fundamental == 0 && motion.At(14.98).Presence < .22, "Silence did not fade.");
        }

        private static void SummarizeVoice(double duration, MotionTrack motion)
        {
            var harmonics = new SortedSet<int>();
            int voiced = 0, measured = 0;
            for (double t = .25; t < duration; t += .05)
            {
                VoiceFrame frame = motion.At(t);
                if (frame.Fundamental > 0) voiced++;
                if (frame.Order > 0) harmonics.Add((int)frame.Order);
                measured++;
            }
            Console.WriteLine("Real recording: {0}/{1} frames voiced, harmonic orders: {2}", voiced, measured, String.Join(", ", harmonics));
            Require(voiced > measured / 3 && harmonics.Count >= 3, "The real recording did not yield enough tracked overtones.");
        }

        private static void SaveFrames(string folder, MotionTrack motion, VisualSettings settings)
        {
            using (var scene = new Scene())
                foreach (VisualMode mode in Enum.GetValues(typeof(VisualMode)))
                {
                    settings.Mode = mode;
                    foreach (VideoFormat format in new[] { VideoFormat.Portrait, VideoFormat.Landscape })
                    {
                        using (var image = new Bitmap(format.Width / 2, format.Height / 2, PixelFormat.Format24bppRgb))
                        using (var graphics = Graphics.FromImage(image))
                        {
                            scene.Draw(graphics, image.Width, image.Height, settings, motion.At(7), null);
                            image.Save(Path.Combine(folder, mode + "_" + format.Suffix + ".png"));
                        }
                    }
                }
        }

        private static void Render(string folder, AudioTrack track, MotionTrack motion, VisualSettings settings, string command)
        {
            using (var cancel = new CancellationTokenSource())
            {
                int prior = -1;
                var progress = new Reporter<ExportProgress>();
                progress.Action = p =>
                {
                    int step = p.Percent / 20;
                    if (step != prior || p.Finalizing)
                    { Console.WriteLine("{0} {1}% (file {2}/{3})", p.Format.Ratio, p.Percent, p.File, p.Files); prior = step; }
                    if (command == "cancel" && p.Percent >= 3) cancel.Cancel();
                };
                var files = new List<string>();
                var timer = Stopwatch.StartNew();
                try
                {
                    VideoFormat[] formats = command == "square" ? new[] { VideoFormat.Square }
                        : command == "preset" ? new[] { VideoFormat.Portrait }
                        : new[] { VideoFormat.Portrait, VideoFormat.Landscape };
                    VideoExport.Run(track, motion, settings, null, formats, folder, command == "square" ? 60 : 30,
                        progress, files, cancel.Token);
                    Require(command != "cancel", "Cancel did not interrupt export.");
                    foreach (string file in files) Console.WriteLine(file);
                    Console.WriteLine("Export elapsed: {0:0.0}s", timer.Elapsed.TotalSeconds);
                }
                catch (OperationCanceledException)
                {
                    if (command != "cancel") throw;
                    Require(files.Count == 0 && Directory.GetFiles(folder, ".voicegeometry-*.part").Length == 0,
                        "A canceled render left temporary output.");
                    Console.WriteLine("Canceled without partial output.");
                }
            }
        }

        private static void WriteReference(string path)
        {
            const int rate = 48000, samples = 748512;
            using (var stream = File.Create(path))
            using (var output = new BinaryWriter(stream))
            {
                output.Write(new[] { 'R', 'I', 'F', 'F' }); output.Write(36 + samples * 2);
                output.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                output.Write(16); output.Write((short)1); output.Write((short)1); output.Write(rate); output.Write(rate * 2);
                output.Write((short)2); output.Write((short)16);
                output.Write(new[] { 'd', 'a', 't', 'a' }); output.Write(samples * 2);
                for (int i = 0; i < samples; i++)
                {
                    double time = i / (double)rate, angle = 2 * Math.PI * 121 * time;
                    double rampA = Number.Smooth((time - 4.66) / .70) * Math.PI / 2;
                    double rampB = Number.Smooth((time - 9.66) / .70) * Math.PI / 2;
                    double envelope = Number.Smooth(time / .13) * (1 - Number.Smooth((time - 14.15) / .20));
                    double tone = .18 * Math.Sin(angle) + .065 * Math.Sin(2 * angle) + .032 * Math.Sin(3 * angle);
                    tone += .27 * (Math.Cos(rampA) * Math.Sin(5 * angle + .2) + Math.Sin(rampA) *
                        (Math.Cos(rampB) * Math.Sin(9 * angle + .41) + Math.Sin(rampB) * Math.Sin(13 * angle + .62)));
                    output.Write((short)(32760 * envelope * tone));
                }
            }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
