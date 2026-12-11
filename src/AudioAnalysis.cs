using System;
using System.Threading;

namespace VoiceGeometry
{
    internal struct VoiceFrame
    {
        public double Fundamental, PitchScale, Overtone, Order, Centroid, Presence, Energy, Dynamics, Motion, Auto;
        public double Seconds;   // время от начала записи, нужно для смены планов в режиме «Кино»

        public static VoiceFrame Interpolate(VoiceFrame first, VoiceFrame next, double mix)
        {
            VoiceFrame near = mix < .5 ? first : next;
            return new VoiceFrame
            {
                Fundamental = near.Fundamental,
                Order = near.Order,
                PitchScale = Number.Mix(first.PitchScale, next.PitchScale, mix),
                Overtone = Number.Mix(first.Overtone, next.Overtone, mix),
                Centroid = Number.Mix(first.Centroid, next.Centroid, mix),
                Presence = Number.Mix(first.Presence, next.Presence, mix),
                Energy = Number.Mix(first.Energy, next.Energy, mix),
                Dynamics = Number.Mix(first.Dynamics, next.Dynamics, mix),
                Motion = Number.Mix(first.Motion, next.Motion, mix),
                Auto = Number.Mix(first.Auto, next.Auto, mix)
            };
        }

        public static VoiceFrame Demo()
        {
            return new VoiceFrame { PitchScale = .51, Overtone = 8, Centroid = .52, Presence = 1, Energy = .72, Motion = 5.3 };
        }
    }

    internal sealed class MotionTrack
    {
        private readonly VoiceFrame[] frames;
        public MotionTrack(VoiceFrame[] frames) { this.frames = frames; }

        public VoiceFrame At(double seconds)
        {
            double index = Number.Clamp(seconds * AudioAnalysis.FramesPerSecond, 0, frames.Length - 1);
            int current = (int)index;
            VoiceFrame result = current == frames.Length - 1 ? frames[current]
                : VoiceFrame.Interpolate(frames[current], frames[current + 1], index - current);
            result.Seconds = Math.Max(0, seconds);
            return result;
        }

        public float[] Overview(int count)
        {
            var result = new float[count];
            for (int i = 0; i < frames.Length; i++)
            {
                int bucket = Math.Min(count - 1, (int)((long)i * count / frames.Length));
                result[bucket] = Math.Max(result[bucket], (float)frames[i].Energy);
            }
            return result;
        }
    }

    internal sealed class AudioAnalysis
    {
        public const int FramesPerSecond = 50;
        public const int LastHarmonic = 36;
        private const int HarmonicStride = LastHarmonic + 1;
        private const int Hop = Spectrum.Rate / FramesPerSecond;
        private readonly float[] pitches, centroids, levels, harmonics;

        private AudioAnalysis(int count)
        {
            pitches = new float[count];
            centroids = new float[count];
            levels = new float[count];
            harmonics = new float[count * HarmonicStride];
        }

        public static AudioAnalysis Build(byte[] pcm, IProgress<int> progress, CancellationToken token)
        {
            float[] mono = MonoForAnalysis(pcm, token);
            var pitchInput = new float[(mono.Length + 1) / 2];
            for (int i = 1; i < pitchInput.Length - 1; i++)
            {
                int sample = i * 2;
                pitchInput[i] = (mono[sample - 2] + 4 * mono[sample - 1] + 6 * mono[sample] +
                    4 * mono[sample + 1] + (sample + 2 < mono.Length ? mono[sample + 2] : 0)) / 16;
            }
            int count = (mono.Length + Hop - 1) / Hop + 1;
            var result = new AudioAnalysis(count);
            var spectrum = new Spectrum();
            var pitch = new PitchTracker();
            for (int i = 0; i < count; i++)
            {
                if (i % 40 == 0)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report(24 + i * 74 / count);
                }
                int sample = i * Hop;
                spectrum.Read(mono, sample);
                double f0 = pitch.Estimate(pitchInput, sample / 2, spectrum);
                result.pitches[i] = (float)f0;
                result.levels[i] = (float)spectrum.Rms;
                result.centroids[i] = (float)spectrum.Centroid;
                spectrum.Harmonics(f0, result.harmonics, i * HarmonicStride);
            }
            progress.Report(100);
            return result;
        }

        private static float[] MonoForAnalysis(byte[] pcm, CancellationToken token)
        {
            const int factor = AudioTrack.PreviewRate / Spectrum.Rate;
            const int radius = 11;
            const double cutoff = .107;
            var weights = new double[radius * 2 + 1];
            double sum = 0;
            for (int i = -radius; i <= radius; i++)
            {
                double sinc = i == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * i) / (Math.PI * i);
                double weight = sinc * (.5 + .5 * Math.Cos(Math.PI * i / (radius + 1)));
                weights[i + radius] = weight;
                sum += weight;
            }
            for (int i = 0; i < weights.Length; i++) weights[i] /= sum * 32768;

            var output = new float[(pcm.Length / 4 + factor - 1) / factor];
            // Some stereo files cancel when downmixed. Use the stronger channel for those blocks.
            const int block = Spectrum.Rate / 5;
            double previousMix = -1;
            for (int start = 0; start < output.Length; start += block)
            {
                token.ThrowIfCancellationRequested();
                int end = Math.Min(output.Length, start + block);
                double leftEnergy = 0, rightEnergy = 0, sumEnergy = 0;
                for (int i = start; i < end; i += 4)
                {
                    int p = i * factor * 4;
                    double l = ReadSample(pcm, p), r = ReadSample(pcm, p + 2);
                    leftEnergy += l * l;
                    rightEnergy += r * r;
                    sumEnergy += (l + r) * (l + r);
                }
                double mix = sumEnergy < .5 * Math.Max(leftEnergy, rightEnergy)
                    ? (previousMix == 0 || previousMix == 1 ? previousMix : (leftEnergy >= rightEnergy ? 0 : 1)) : .5;
                if (previousMix < 0) previousMix = mix;
                for (int i = start; i < end; i++)
                {
                    int center = i * factor * 4;
                    int p = center - radius * 4;
                    double right = Number.Mix(previousMix, mix, Math.Min((i - start) / 150.0, 1));
                    double value = 0;
                    for (int j = 0; j < weights.Length; j++, p += 4)
                    {
                        if (p < 0 || p + 3 >= pcm.Length) continue;
                        double l = ReadSample(pcm, p), r = ReadSample(pcm, p + 2);
                        value += weights[j] * (l + (r - l) * right);
                    }
                    output[i] = (float)value;
                }
                previousMix = mix;
            }
            return output;
        }

        private static short ReadSample(byte[] pcm, int offset)
        { return unchecked((short)(pcm[offset] | pcm[offset + 1] << 8)); }

        public MotionTrack CreateMotion(double sensitivity)
        {
            var sorted = (float[])levels.Clone();
            Array.Sort(sorted);
            double reference = Math.Max(.004, sorted[(int)((sorted.Length - 1) * .9)]);
            double floor = Number.Clamp(sorted[(int)((sorted.Length - 1) * .15)] * 2.4, .0007, reference * .15);
            var frames = new VoiceFrame[pitches.Length];
            int held = 0, pending = 0, pendingFrames = 0, unvoiced = 0;
            double order = 4, energy = 0, presence = 0, color = .4, scale = .47, motion = 0, dynamics = 0;
            double auto = 0, transition = 1, sinceChange = 0, sectionColor = .45;
            int style = 0;
            var weights = new double[HarmonicStride];
            double exponent = Number.Mix(-.43, .9, sensitivity);
            for (int n = 2; n <= LastHarmonic; n++) weights[n] = Math.Pow(n / 4.0, exponent);
            for (int i = 0; i < frames.Length; i++)
            {
                int offset = i * HarmonicStride;
                double f0 = pitches[i], rms = levels[i];
                int candidate = 0;
                double winning = 0;
                if (f0 > 0 && rms > floor * .6)
                {
                    double threshold = Number.Mix(.13, .065, sensitivity);
                    for (int n = 2; n <= LastHarmonic; n++)
                    {
                        double magnitude = harmonics[offset + n];
                        if (magnitude < threshold) continue;
                        double score = magnitude * weights[n];
                        if (score > winning) { candidate = n; winning = score; }
                    }
                }
                if (candidate == 0)
                {
                    if (++unvoiced > 8) held = 0;
                    pendingFrames = 0;
                }
                else
                {
                    unvoiced = 0;
                    double heldStrength = harmonics[offset + held] * weights[held];
                    if (candidate != held && winning > heldStrength * 1.16)
                    {
                        if (candidate != pending) { pending = candidate; pendingFrames = 0; }
                        if (++pendingFrames >= (held == 0 ? 2 : 4)) { held = candidate; pendingFrames = 0; }
                    }
                    else pendingFrames = 0;
                }

                double rawEnergy = Number.Clamp(Math.Sqrt(Math.Max(0, rms - floor) / reference), 0, 1);
                dynamics += ((Math.Min(1, Math.Abs(rawEnergy - energy) * 2.25)) - dynamics) * .14;
                energy += (rawEnergy - energy) * (rawEnergy > energy ? .19 : .082);
                double gate = Number.Smooth((rms / floor - .7) / 2.7);
                double targetPresence = f0 > 0 ? gate : gate * .38;
                presence += (targetPresence - presence) * (targetPresence > presence ? .115 : .060);
                if (held > 0) order += (held - order) * .135;
                double targetColor = Number.Clamp(Math.Log(1 + centroids[i] / 195) / 3.2, 0, 1);
                if (gate > .1) color += (targetColor - color) * .086;
                if (f0 > 0) scale += (Number.Clamp(Math.Log(f0 / 45, 2) / 3.3, 0, 1) - scale) * .105;
                motion += (.28 + energy * .41 + dynamics * .30) / FramesPerSecond;

                sinceChange += 1.0 / FramesPerSecond;
                if (i == 30) sectionColor = color;
                if (transition >= 1 && presence > .55 && sinceChange > 7 &&
                    (Math.Abs(color - sectionColor) > .14 || dynamics > .25 || sinceChange > 17))
                {
                    style++;
                    sinceChange = 0;
                    transition = 0;
                    sectionColor = color;
                }
                if (transition < 1)
                {
                    transition = Math.Min(1, transition + 1.0 / (2.6 * FramesPerSecond));
                    auto = style - 1 + Number.Smooth(transition);
                }

                frames[i] = new VoiceFrame
                {
                    Fundamental = f0,
                    Order = candidate != 0 ? held : 0,
                    Overtone = order,
                    PitchScale = scale,
                    Centroid = color,
                    Presence = presence,
                    Energy = energy,
                    Dynamics = dynamics,
                    Motion = motion,
                    Auto = auto
                };
            }
            return new MotionTrack(frames);
        }
    }
}
