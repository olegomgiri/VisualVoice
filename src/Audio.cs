using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace VoiceGeometry
{
    internal static class Ffmpeg
    {
        public static string Find()
        {
            string here = AppDomain.CurrentDomain.BaseDirectory;
            string configured = Environment.GetEnvironmentVariable("VOICE_GEOMETRY_FFMPEG");
            string[] preferred = { configured, Path.Combine(here, "ffmpeg.exe"),
                Path.Combine(here, "ffmpeg", "bin", "ffmpeg.exe") };
            foreach (string path in preferred)
                if (!String.IsNullOrWhiteSpace(path) && File.Exists(path)) return Path.GetFullPath(path);
            foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                string directory = entry.Trim().Trim('"');
                if (directory.Length == 0) continue;
                string path = Path.Combine(directory, "ffmpeg.exe");
                if (File.Exists(path)) return path;
            }
            const string machinePath = @"C:\ffmpeg\bin\ffmpeg.exe";
            if (File.Exists(machinePath)) return machinePath;
            throw new InvalidOperationException("FFmpeg не найден. Укажите путь к ffmpeg.exe в VOICE_GEOMETRY_FFMPEG или положите ffmpeg.exe рядом с приложением.");
        }

        public static string Quote(string value)
        {
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char character in value)
            {
                if (character == '\\') { slashes++; continue; }
                quoted.Append('\\', character == '"' ? slashes * 2 + 1 : slashes);
                quoted.Append(character);
                slashes = 0;
            }
            quoted.Append('\\', slashes * 2).Append('"');
            return quoted.ToString();
        }

        public static Process Start(string executable, string arguments, bool pipe)
        {
            return Process.Start(new ProcessStartInfo(executable, "-hide_banner -loglevel error -nostdin " + arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardInput = pipe,
                StandardErrorEncoding = Encoding.UTF8
            });
        }

        // Есть ли в файле настоящая видеодорожка (обложка MP3 не считается).
        public static bool HasVideo(string executable, string path)
        {
            var info = new ProcessStartInfo(executable, "-hide_banner -nostdin -i " + Quote(path))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
            };
            using (Process process = Process.Start(info))
            {
                string text = process.StandardError.ReadToEnd();
                process.WaitForExit();
                foreach (string line in text.Split('\n'))
                    if (line.Contains("Stream #") && line.Contains("Video:") && !line.Contains("attached pic")) return true;
                return false;
            }
        }

        public static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public static void Run(string executable, string arguments, CancellationToken token, string message)
        {
            token.ThrowIfCancellationRequested();
            using (Process process = Start(executable, arguments, false))
            using (token.Register(() => Kill(process)))
            {
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                token.ThrowIfCancellationRequested();
                if (process.ExitCode != 0) throw new IOException(message + Environment.NewLine + error.Trim());
            }
        }
    }

    internal sealed class AudioTrack : IDisposable
    {
        public const int PreviewRate = 48000;
        public const int BytesPerSampleFrame = 4;
        public const int MaximumSeconds = 300;
        public readonly string Name;
        public readonly string MasterPath;
        // Исходный файл, если в нём есть видео: тогда экспорт накладывает графику поверх этого видео.
        public readonly string VideoPath;
        public readonly byte[] Preview;
        public readonly AudioAnalysis Analysis;
        private readonly string scratch;
        public double Duration { get { return (double)(Preview.Length / BytesPerSampleFrame) / PreviewRate; } }

        private AudioTrack(string name, string scratch, string masterPath, byte[] pcm, AudioAnalysis analysis, string videoPath)
        {
            VideoPath = videoPath;
            Name = name;
            this.scratch = scratch;
            MasterPath = masterPath;
            Preview = pcm;
            Analysis = analysis;
        }

        public static AudioTrack Open(string path, IProgress<int> progress, CancellationToken token)
        {
            string executable = Ffmpeg.Find();
            string scratch = Path.Combine(Path.GetTempPath(), "VoiceGeometry", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            string master = Path.Combine(scratch, "master.wav");
            string preview = Path.Combine(scratch, "preview.pcm");
            try
            {
                progress.Report(3);
                // Float PCM retains the decoded recording at its original sample rate and channel layout.
                Ffmpeg.Run(executable, "-n -protocol_whitelist file,pipe -i " + Ffmpeg.Quote(Path.GetFullPath(path)) +
                    " -map 0:a:0 -vn -sn -dn -t 300.1 -c:a pcm_f32le -rf64 auto " + Ffmpeg.Quote(master),
                    token, "Не удалось прочитать аудиозапись.");
                progress.Report(15);
                Ffmpeg.Run(executable, "-n -protocol_whitelist file,pipe -i " + Ffmpeg.Quote(master) +
                    " -c:a pcm_s16le -ac 2 -ar 48000 -f s16le " + Ffmpeg.Quote(preview),
                    token, "Не удалось подготовить звук для предпросмотра.");
                long length = new FileInfo(preview).Length;
                if (length > (long)MaximumSeconds * PreviewRate * BytesPerSampleFrame)
                    throw new InvalidDataException("Запись длиннее 5 минут. Выберите более короткий фрагмент.");
                if (length < PreviewRate * BytesPerSampleFrame / 4)
                    throw new InvalidDataException("В файле меньше ¼ секунды звука.");
                byte[] pcm = File.ReadAllBytes(preview);
                TryDelete(preview);
                AudioAnalysis analysis = AudioAnalysis.Build(pcm, progress, token);
                string video = Ffmpeg.HasVideo(executable, Path.GetFullPath(path)) ? Path.GetFullPath(path) : null;
                return new AudioTrack(Path.GetFileNameWithoutExtension(path), scratch, master, pcm, analysis, video);
            }
            catch
            {
                TryDelete(preview);
                TryDelete(master);
                TryDeleteDirectory(scratch);
                throw;
            }
        }

        public void Dispose()
        {
            TryDelete(MasterPath);
            TryDeleteDirectory(scratch);
        }

        internal static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void TryDeleteDirectory(string path)
        {
            try { Directory.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static class Number
    {
        public static double Clamp(double x, double lower, double upper)
        { return Math.Min(Math.Max(x, lower), upper); }

        public static double Mix(double a, double b, double x) { return a + (b - a) * x; }

        public static double Smooth(double x)
        {
            x = Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }

    }
}
