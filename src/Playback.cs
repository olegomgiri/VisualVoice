using System;
using System.Runtime.InteropServices;

namespace VoiceGeometry
{
    // The device sample counter is the clock for both the player and the preview.
    internal sealed class Playback : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Format, Channels;
            public uint Rate, BytesPerSecond;
            public ushort Alignment, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint Length, Recorded;
            public UIntPtr User;
            public uint Flags, Loops;
            public IntPtr Next;
            public UIntPtr Reserved;
        }

        [StructLayout(LayoutKind.Explicit, Size = 12)]
        private struct WaveTime
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(4)] public uint Value;
        }

        private const uint Samples = 2, Bytes = 4, Milliseconds = 1, Done = 1;
        private const ushort StereoFrame = AudioTrack.BytesPerSampleFrame;
        private const int Rate = AudioTrack.PreviewRate;
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(WaveHeader));
        private readonly byte[] pcm;
        private readonly double duration;
        private IntPtr device, header;
        private GCHandle pinned;
        private bool prepared;
        private int baseFrame;
        private double lastTime;
        public bool Playing { get; private set; }

        public Playback(byte[] pcm) { this.pcm = pcm; duration = (double)(pcm.Length / StereoFrame) / Rate; }

        public double Position
        {
            get
            {
                if (device == IntPtr.Zero || !Playing) return lastTime;
                var time = new WaveTime { Type = Samples };
                if (waveOutGetPosition(device, ref time, 12) == 0)
                {
                    double elapsed = 0;
                    if (time.Type == Samples) elapsed = time.Value / (double)Rate;
                    if (time.Type == Bytes) elapsed = time.Value / (double)(Rate * StereoFrame);
                    if (time.Type == Milliseconds) elapsed = time.Value / 1000.0;
                    lastTime = Math.Min(duration, Math.Max(lastTime, baseFrame / (double)Rate + elapsed));
                }
                // Reading the flags directly observes the driver's end-of-buffer notification.
                int flagsAt = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");
                if ((Marshal.ReadInt32(header, flagsAt) & Done) != 0) { lastTime = duration; StopDevice(); }
                return lastTime;
            }
        }

        public void Seek(double seconds)
        {
            bool resume = Playing;
            StopDevice();
            lastTime = Number.Clamp(seconds, 0, duration);
            if (resume && lastTime < duration) Play();
        }

        public void Play()
        {
            if (Playing) return;
            if (device != IntPtr.Zero)
            {
                Check(waveOutRestart(device)); Playing = true; return;
            }
            if (lastTime >= duration - 1.0 / Rate) lastTime = 0;
            baseFrame = (int)(lastTime * Rate);
            var format = new WaveFormat { Format = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * StereoFrame,
                Alignment = StereoFrame, Bits = 16 };
            IntPtr opened;
            Check(waveOutOpen(out opened, UInt32.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            device = opened;
            try
            {
                pinned = GCHandle.Alloc(pcm, GCHandleType.Pinned);
                header = Marshal.AllocHGlobal((int)HeaderSize);
                int offset = baseFrame * StereoFrame;
                Marshal.StructureToPtr(new WaveHeader
                {
                    Data = IntPtr.Add(pinned.AddrOfPinnedObject(), offset),
                    Length = (uint)(pcm.Length - offset)
                }, header, false);
                Check(waveOutPrepareHeader(device, header, HeaderSize));
                prepared = true;
                Check(waveOutWrite(device, header, HeaderSize));
                Playing = true;
            }
            catch { StopDevice(); throw; }
        }

        public void Pause()
        {
            if (!Playing) return;
            Check(waveOutPause(device));
            double position = Position;
            lastTime = position;
            Playing = false;
        }

        private void StopDevice()
        {
            if (device != IntPtr.Zero)
            {
                waveOutReset(device);
                if (prepared) waveOutUnprepareHeader(device, header, HeaderSize);
                waveOutClose(device);
                device = IntPtr.Zero;
                prepared = false;
            }
            if (header != IntPtr.Zero) { Marshal.FreeHGlobal(header); header = IntPtr.Zero; }
            if (pinned.IsAllocated) pinned.Free();
            Playing = false;
        }

        public void Dispose() { StopDevice(); }

        private static void Check(uint result)
        {
            if (result != 0) throw new InvalidOperationException("Не удалось воспроизвести звук. Проверьте устройство вывода Windows (код " + result + ").");
        }

        [DllImport("winmm.dll")] private static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveOutPause(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveOutRestart(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveOutReset(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveOutClose(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveOutGetPosition(IntPtr device, ref WaveTime time, uint size);
    }
}
