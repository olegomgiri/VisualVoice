using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace VoiceGeometry
{
    internal sealed class ExportProgress
    {
        public readonly int Percent, File, Files;
        public readonly VideoFormat Format;
        public readonly bool Finalizing;
        public ExportProgress(int percent, int file, int files, VideoFormat format, bool finalizing)
        { Percent = percent; File = file; Files = files; Format = format; Finalizing = finalizing; }
    }

    internal static class VideoExport
    {
        public static void Run(AudioTrack track, MotionTrack motion, VisualSettings settings, Logo logo,
            IList<VideoFormat> formats, string folder, int fps, IProgress<ExportProgress> progress,
            ICollection<string> finished, CancellationToken token)
        {
            if (fps != 30 && fps != 60) throw new ArgumentOutOfRangeException("fps");
            if (formats.Count == 0) throw new InvalidOperationException("Выберите формат для экспорта.");
            string executable = Ffmpeg.Find();
            int frameCount = (int)Math.Ceiling((track.Preview.Length / (long)AudioTrack.BytesPerSampleFrame) * fps /
                (double)AudioTrack.PreviewRate);
            int total = frameCount * formats.Count;
            using (var scene = new Scene { Supersample = 1.5, Overlay = track.VideoPath != null })
            {
                for (int i = 0; i < formats.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    VideoFormat format = formats[i];
                    string partial = Path.Combine(folder, ".voicegeometry-" + Guid.NewGuid().ToString("N") + ".part");
                    string stem = SafeStem(track.Name) + "_" + format.Suffix;
                    int completedBefore = i * frameCount;
                    int file = i + 1;
                    try
                    {
                        progress.Report(new ExportProgress(completedBefore * 100 / total, file, formats.Count, format, false));
                        Encode(executable, partial, track, motion, scene, settings, logo, format, fps, frameCount, token, frame =>
                        {
                            bool finalizing = frame == frameCount;
                            int overall = (completedBefore + frame) * 100 / total;
                            progress.Report(new ExportProgress(Math.Min(99, overall), file, formats.Count, format, finalizing));
                        });
                        token.ThrowIfCancellationRequested();
                        finished.Add(Publish(partial, folder, stem));
                    }
                    finally { AudioTrack.TryDelete(partial); }
                }
            }
        }

        private static string Publish(string partial, string path, string name)
        {
            for (int suffix = 1; ; suffix++)
            {
                string destination = Path.Combine(path, name + (suffix == 1 ? "" : "_" + suffix) + ".mp4");
                if (File.Exists(destination) || Directory.Exists(destination)) continue;
                try { File.Move(partial, destination); return destination; }
                catch (IOException)
                {
                    if (!File.Exists(destination) && !Directory.Exists(destination)) throw;
                }
            }
        }

        private static string SafeStem(string source)
        {
            string name = String.Join("_", source.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > 90) name = name.Substring(0, 90);
            name = name.Trim(' ', '.');
            return name.Length == 0 ? "Voice Geometry" : name;
        }

        private static void Encode(string executable, string partial, AudioTrack track, MotionTrack motion, Scene scene,
            VisualSettings settings, Logo logo, VideoFormat format, int fps, int frameCount, CancellationToken token, Action<int> progress)
        {
            string dimensions = format.Width + "x" + format.Height;
            // Видео в исходнике бывает длиннее звука: без ограничения ролик продолжился бы с застывшей графикой и тишиной.
            string limit = track.VideoPath == null ? "" : " -t " +
                (frameCount / (double)fps).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            string arguments = "-n -filter_threads 1 -thread_queue_size 4 -f rawvideo -pixel_format bgr24 -video_size " +
                dimensions + " -framerate " + fps + " -i pipe:0 -protocol_whitelist file,pipe -i " + Ffmpeg.Quote(track.MasterPath) +
                Picture(track, format, fps) + limit + " -pix_fmt yuv420p -colorspace bt709" +
                " -color_primaries bt709 -color_trc bt709 -c:v libx264 -preset slow -crf 18 -tune film" +
                " -maxrate 16M -bufsize 32M" +
                " -x264-params aq-mode=3:aq-strength=0.9 -profile:v high -level:v 4.2" +
                " -c:a aac -b:a 320k -movflags +faststart -f mp4 " + Ffmpeg.Quote(partial);
            using (var bitmap = new Bitmap(format.Width, format.Height, PixelFormat.Format24bppRgb))
            using (var drawing = Graphics.FromImage(bitmap))
            using (Process process = Ffmpeg.Start(executable, arguments, true))
            using (token.Register(() => Ffmpeg.Kill(process)))
            {
                var errors = process.StandardError.ReadToEndAsync();
                var buffer = new byte[bitmap.Width * bitmap.Height * 3];
                try
                {
                    using (Stream pipe = process.StandardInput.BaseStream)
                    {
                        for (int frame = 0; frame < frameCount; frame++)
                        {
                            token.ThrowIfCancellationRequested();
                            scene.Draw(drawing, bitmap.Width, bitmap.Height, settings, motion.At((double)frame / fps), logo);
                            drawing.Flush();
                            CopyFrame(bitmap, buffer);
                            pipe.Write(buffer, 0, buffer.Length);
                            if (frame % (fps / 4) == 0) progress(frame + 1);
                        }
                    }
                    progress(frameCount);
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    string error = errors.GetAwaiter().GetResult();
                    if (process.ExitCode != 0 || !File.Exists(partial) || new FileInfo(partial).Length == 0)
                        throw new IOException("FFmpeg не смог создать видео " + format.Ratio + "." + Environment.NewLine + error.Trim());
                }
                catch (IOException error)
                {
                    Ffmpeg.Kill(process);
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    string diagnostic = errors.GetAwaiter().GetResult().Trim();
                    if (diagnostic.Length != 0 && !error.Message.Contains(diagnostic))
                        throw new IOException("Не удалось записать видео " + format.Ratio + "." + Environment.NewLine + diagnostic, error);
                    throw;
                }
                catch
                {
                    Ffmpeg.Kill(process);
                    process.WaitForExit();
                    throw;
                }
            }
        }

        // Без видео в исходнике графика идёт как есть. С видео графика смешивается с ним режимом «экран»:
        // тёмные места остаются прозрачными, светящиеся фракталы ложатся поверх людей.
        private static string Picture(AudioTrack track, VideoFormat format, int fps)
        {
            if (track.VideoPath == null) return " -map 0:v:0 -map 1:a:0 -vf scale=out_color_matrix=bt709";
            string size = format.Width + ":" + format.Height;
            return " -i " + Ffmpeg.Quote(track.VideoPath) + " -filter_complex \"[2:v:0]scale=" + size +
                ":force_original_aspect_ratio=increase,crop=" + size + ",setsar=1,fps=" + fps + ",format=gbrp[bg];" +
                "[0:v]format=gbrp[fx];[bg][fx]blend=all_mode=screen,scale=out_color_matrix=bt709[v]\" -map \"[v]\" -map 1:a:0";
        }

        private static void CopyFrame(Bitmap bitmap, byte[] buffer)
        {
            Rectangle bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int rowSize = bitmap.Width * 3;
                if (rowSize == data.Stride) Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                else for (int y = 0; y < bitmap.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, y * rowSize, rowSize);
            }
            finally { bitmap.UnlockBits(data); }
        }
    }
}
