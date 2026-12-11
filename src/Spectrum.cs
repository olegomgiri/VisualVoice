using System;

namespace VoiceGeometry
{
    internal sealed class Spectrum
    {
        public const int Rate = 12000;
        public const int Size = 2048;
        public const double BinHz = (double)Rate / Size;
        private readonly double[] real = new double[Size];
        private readonly double[] imaginary = new double[Size];
        private readonly double[] window = new double[Size];
        private readonly double[] cosine = new double[Size / 2];
        private readonly double[] sine = new double[Size / 2];
        private readonly int[] reversal = new int[Size];
        private readonly double[] power = new double[Size / 2];
        private readonly double[] peakHz = new double[Size / 2];
        private readonly double[] peakPower = new double[Size / 2];
        private int peakCount;
        private double peakEnergy;
        private double maxPower;
        public double Centroid { get; private set; }
        public double Rms { get; private set; }

        public Spectrum()
        {
            for (int i = 0, j = 0; i < Size; i++)
            {
                reversal[i] = j;
                for (int bit = Size / 2; bit > 0; bit >>= 1)
                {
                    j ^= bit;
                    if ((j & bit) != 0) break;
                }
                window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (Size - 1));
            }
            for (int i = 0; i < cosine.Length; i++)
            {
                double angle = -2 * Math.PI * i / Size;
                cosine[i] = Math.Cos(angle);
                sine[i] = Math.Sin(angle);
            }
        }

        public void Read(float[] samples, int center)
        {
            double mean = 0, energy = 0, weightedEnergy = 0;
            int origin = center - Size / 2;
            for (int i = 0; i < Size; i++)
            {
                int sample = origin + i;
                if (sample >= 0 && sample < samples.Length) mean += samples[sample] * window[i];
                weightedEnergy += window[i];
            }
            mean /= weightedEnergy;
            for (int i = 0; i < Size; i++)
            {
                int sample = origin + i;
                double value = sample >= 0 && sample < samples.Length ? samples[sample] - mean : 0;
                energy += value * value * window[i];
                real[reversal[i]] = value * window[i];
                imaginary[reversal[i]] = 0;
            }
            Rms = Math.Sqrt(energy / weightedEnergy);
            for (int size = 2; size <= Size; size *= 2)
            {
                int half = size / 2, step = Size / size;
                for (int offset = 0; offset < Size; offset += size)
                    for (int i = 0, table = 0; i < half; i++, table += step)
                    {
                        int even = offset + i, odd = even + half;
                        double re = real[odd] * cosine[table] - imaginary[odd] * sine[table];
                        double im = real[odd] * sine[table] + imaginary[odd] * cosine[table];
                        real[odd] = real[even] - re;
                        imaginary[odd] = imaginary[even] - im;
                        real[even] += re;
                        imaginary[even] += im;
                    }
            }
            double sum = 0, weighted = 0;
            maxPower = 0;
            for (int i = 0; i < power.Length; i++)
            {
                double p = real[i] * real[i] + imaginary[i] * imaginary[i];
                power[i] = p;
                if (i < 6 || i > 870) continue;
                sum += p;
                weighted += p * i * BinHz;
                maxPower = Math.Max(maxPower, p);
            }
            Centroid = sum > 1e-12 ? weighted / sum : 0;
            peakCount = 0;
            peakEnergy = 0;
            for (int i = 7; i <= 870; i++)
            {
                double p = power[i];
                if (p < maxPower * .0035 || p <= power[i - 1] || p < power[i + 1]) continue;
                double l = Math.Log(Math.Max(power[i - 1], 1e-20));
                double c = Math.Log(Math.Max(p, 1e-20));
                double r = Math.Log(Math.Max(power[i + 1], 1e-20));
                double offset = .5 * (l - r) / (l - 2 * c + r);
                peakHz[peakCount] = (i + offset) * BinHz;
                double magnitude = Math.Exp(c - .25 * (l - r) * offset);
                peakPower[peakCount++] = magnitude;
                peakEnergy += magnitude;
            }
        }

        public double Coverage(double frequency)
        {
            if (peakEnergy < 1e-10) return 0;
            double matched = 0;
            for (int i = 0; i < peakCount; i++)
            {
                double peak = peakHz[i];
                int order = (int)Math.Round(peak / frequency);
                if (order < 1) continue;
                double distance = Math.Abs(peak - order * frequency);
                double tolerance = Math.Min(frequency * .24, Math.Max(9, peak * .015));
                matched += peakPower[i] * (1 - Number.Smooth(distance / tolerance));
            }
            return matched / peakEnergy;
        }

        public void Harmonics(double frequency, float[] result, int offset)
        {
            if (frequency <= 0 || peakCount == 0 || maxPower < 1e-14) return;
            for (int i = 0; i < peakCount; i++)
            {
                double peak = peakHz[i];
                int n = (int)Math.Round(peak / frequency);
                if (n < 1 || n > AudioAnalysis.LastHarmonic) continue;
                double tolerance = Math.Min(frequency * .25, Math.Max(10, .016 * peak));
                double distance = Math.Abs(peak - n * frequency);
                if (distance >= tolerance) continue;
                float strength = (float)(Math.Sqrt(peakPower[i] / maxPower) * (1 - Number.Smooth(distance / tolerance)));
                result[offset + n] = Math.Max(result[offset + n], strength);
            }
        }
    }

    internal sealed class PitchTracker
    {
        private const int Rate = Spectrum.Rate / 2;
        private const int FirstLag = Rate / 500;
        private const int LastLag = Rate / 45;
        private const int Window = 300;
        private readonly float[] block = new float[Window + LastLag + 2];
        private readonly double[] difference = new double[LastLag + 2];
        private double prior;
        private int missing;

        public double Estimate(float[] samples, int center, Spectrum spectrum)
        {
            if (spectrum.Rms < .00065) return Unvoiced();
            int origin = center - block.Length / 2;
            for (int i = 0; i < block.Length; i++)
            {
                int index = origin + i;
                block[i] = index >= 0 && index < samples.Length ? samples[index] : 0;
            }
            // YIN cumulative mean normalized difference with spectral and temporal evidence.
            double cumulative = 0;
            difference[0] = 1;
            for (int lag = 1; lag <= LastLag + 1; lag++)
            {
                double error = 0;
                for (int j = 0; j < Window; j++)
                {
                    float delta = block[j] - block[j + lag];
                    error += delta * delta;
                }
                cumulative += error;
                difference[lag] = cumulative > 0 ? error * lag / cumulative : 1;
            }
            double pitch = 0, best = Double.MaxValue;
            for (int lag = FirstLag; lag <= LastLag; lag++)
            {
                double d = difference[lag];
                if (d > .32 || d >= difference[lag - 1] || d > difference[lag + 1]) continue;
                double curvature = difference[lag - 1] - 2 * d + difference[lag + 1];
                double correction = curvature > 0 ? .5 * (difference[lag - 1] - difference[lag + 1]) / curvature : 0;
                double frequency = Rate / (lag + correction);
                double coverage = spectrum.Coverage(frequency);
                if (coverage < .50) continue;
                double continuity = prior > 0 ? Math.Min(Math.Abs(Math.Log(frequency / prior, 2)), 1.5) : 0;
                double cost = d + .58 * (1 - coverage) + .0007 * lag + .075 * continuity;
                if (cost < best) { best = cost; pitch = frequency; }
            }
            if (pitch <= 0 || best > .47) return Unvoiced();
            missing = 0;
            prior = pitch;
            return pitch;
        }

        private double Unvoiced()
        {
            if (++missing > 12) prior = 0;
            return 0;
        }
    }
}
