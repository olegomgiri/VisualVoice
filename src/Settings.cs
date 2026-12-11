using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace VoiceGeometry
{
    internal sealed class VideoFormat
    {
        public readonly string Ratio, Suffix, Destination;
        public readonly int Width, Height;
        private VideoFormat(string ratio, string suffix, string destination, int width, int height)
        { Ratio = ratio; Suffix = suffix; Destination = destination; Width = width; Height = height; }

        public override string ToString() { return Ratio + "   " + Destination; }

        public static readonly VideoFormat Portrait = new VideoFormat("9:16", "9x16", "Reels / Shorts", 1080, 1920);
        public static readonly VideoFormat Landscape = new VideoFormat("16:9", "16x9", "YouTube", 1920, 1080);
        public static readonly VideoFormat Square = new VideoFormat("1:1", "1x1", "Квадрат", 1080, 1080);
        public static readonly VideoFormat[] All = { Portrait, Landscape, Square };
    }

    // Новые режимы добавляются в конец: индексы записаны в пресетах.
    internal enum VisualMode { Mandala, Chladni, Particles, Water, Fractal, Organic, Auto, LivingFractal, LivingCymatics, Voyage, Cinema }
    internal enum LogoPosition { BottomRight, BottomLeft, TopRight, TopLeft, Center }

    [DataContract]
    internal sealed class VisualSettings
    {
        [DataMember] public VisualMode Mode = VisualMode.Mandala;
        [DataMember] public int Palette = 1;
        [DataMember] public bool FollowColor = true;
        [DataMember] public double Sensitivity = .54, Speed = .38, Detail = .72, Brightness = .77, Glow = .58, Particles = .59;
        [DataMember] public int Seed = 17107;
        public VisualSettings Copy() { return (VisualSettings)MemberwiseClone(); }

        [OnDeserializing]
        private void SetDefaults(StreamingContext context)
        {
            var defaults = new VisualSettings();
            Mode = defaults.Mode;
            Palette = defaults.Palette;
            FollowColor = defaults.FollowColor;
            Sensitivity = defaults.Sensitivity;
            Speed = defaults.Speed;
            Detail = defaults.Detail;
            Brightness = defaults.Brightness;
            Glow = defaults.Glow;
            Particles = defaults.Particles;
            Seed = defaults.Seed;
        }

        public void Normalize()
        {
            if (!Enum.IsDefined(typeof(VisualMode), Mode)) Mode = VisualMode.Mandala;
            if (Palette < 0 || Palette >= Colors.All.Length) Palette = 1;
            Sensitivity = Limit(Sensitivity);
            Speed = Limit(Speed);
            Detail = Limit(Detail);
            Brightness = Limit(Brightness);
            Glow = Limit(Glow);
            Particles = Limit(Particles);
        }

        private static double Limit(double x) { return Double.IsNaN(x) ? .5 : Number.Clamp(x, 0, 1); }
    }

    [DataContract]
    internal sealed class Preset
    {
        [DataMember] public string Name;
        [DataMember] public VisualSettings Settings;
        public override string ToString() { return Name; }
    }

    internal sealed class Presets
    {
        private readonly string path;
        private static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(List<Preset>));

        public Presets(string path)
        { this.path = path; }

        public static Presets Local()
        {
            return new Presets(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Voice Geometry", "presets.json"));
        }

        private List<Preset> Custom()
        {
            if (!File.Exists(path)) return new List<Preset>();
            using (var stream = File.OpenRead(path))
            {
                var list = (List<Preset>)Serializer.ReadObject(stream);
                if (list == null) return new List<Preset>();
                list.RemoveAll(p => p == null || String.IsNullOrWhiteSpace(p.Name) || p.Settings == null);
                foreach (Preset item in list) item.Settings.Normalize();
                return list;
            }
        }

        public List<Preset> List()
        {
            var list = BuiltIn();
            list.AddRange(Custom());
            return list;
        }

        public Preset Save(string name, VisualSettings settings)
        {
            string clean = name.Trim();
            if (clean.Length < 1 || clean.Length > 60) throw new InvalidOperationException("Введите имя пресета от 1 до 60 символов.");
            var list = Custom();
            if (BuiltIn().Exists(p => String.Equals(p.Name, clean, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Это имя уже занято готовым пресетом.");
            var item = new Preset { Name = clean, Settings = settings.Copy() };
            int existing = list.FindIndex(p => String.Equals(p.Name, clean, StringComparison.OrdinalIgnoreCase));
            if (existing < 0) list.Add(item); else list[existing] = item;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    Serializer.WriteObject(stream, list);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { AudioTrack.TryDelete(temp); }
            return item;
        }

        // Пресет кнопки «Ролик для Reels»: режим «Кино» со сменой планов.
        public static Preset ReelsPreset()
        {
            return new Preset { Name = "Кино для Reels", Settings = new VisualSettings
                { Mode = VisualMode.Cinema, Palette = 0, Speed = .38, Detail = .75, Brightness = .78, Glow = .62, Particles = .6 } };
        }

        public static List<Preset> BuiltIn()
        {
            return new List<Preset>
            {
                new Preset { Name = "Лунная мандала", Settings = new VisualSettings() },
                new Preset { Name = "Золотой песок", Settings = new VisualSettings
                    { Mode = VisualMode.Chladni, Palette = 0, FollowColor = false, Speed = .28, Glow = .41, Particles = .71, Detail = .83 } },
                new Preset { Name = "Созвездие", Settings = new VisualSettings
                    { Mode = VisualMode.Particles, Palette = 6, Speed = .44, Glow = .62, Detail = .63, Particles = .78, Seed = 417 } },
                new Preset { Name = "Глубокая вода", Settings = new VisualSettings
                    { Mode = VisualMode.Water, Palette = 2, FollowColor = false, Detail = .61, Speed = .34, Glow = .60 } },
                new Preset { Name = "Янтарное цветение", Settings = new VisualSettings
                    { Mode = VisualMode.Organic, Palette = 4, Detail = .58, Speed = .29, Glow = .51 } },
                new Preset { Name = "Золотой артефакт", Settings = new VisualSettings
                    { Mode = VisualMode.LivingFractal, Palette = 0, Speed = .3, Detail = .72, Brightness = .75, Glow = .6, Particles = .6 } },
                new Preset { Name = "Звёздный кристалл", Settings = new VisualSettings
                    { Mode = VisualMode.LivingFractal, Palette = 1, Speed = .3, Detail = .8, Brightness = .78, Glow = .66, Particles = .7 } },
                new Preset { Name = "Поющий песок", Settings = new VisualSettings
                    { Mode = VisualMode.LivingCymatics, Palette = 0, Speed = .34, Detail = .7, Brightness = .76, Glow = .58, Particles = .65 } },
                new Preset { Name = "Золотой собор", Settings = new VisualSettings
                    { Mode = VisualMode.Voyage, Palette = 0, Speed = .38, Detail = .75, Brightness = .78, Glow = .6, Particles = .55 } },
                ReelsPreset()
            };
        }
    }

    internal sealed class Colors
    {
        public readonly string Name;
        public readonly Color Dark, Side, Body, Light, Alternate;
        private Colors(string name, int dark, int side, int body, int light, int alternate)
        {
            Name = name; Dark = Rgb(dark); Side = Rgb(side); Body = Rgb(body); Light = Rgb(light); Alternate = Rgb(alternate);
        }
        public override string ToString() { return Name; }
        public static Color Rgb(int rgb) { return Color.FromArgb(unchecked((int)0xff000000) | rgb); }
        public static Color Alpha(Color color, double alpha)
        { return Color.FromArgb((int)Math.Round(Number.Clamp(alpha, 0, 255)), color); }

        public static Color Blend(Color a, Color b, double mix)
        {
            mix = Number.Clamp(mix, 0, 1);
            return Color.FromArgb((int)Number.Mix(a.R, b.R, mix),
                (int)Number.Mix(a.G, b.G, mix), (int)Number.Mix(a.B, b.B, mix));
        }

        private static readonly Color[] Spectrum =
        {
            Rgb(0x75edcc), Rgb(0x7dbbff), Rgb(0xa58bff), Rgb(0xf18ada),
            Rgb(0xff9a73), Rgb(0xf7dd7b), Rgb(0xa7eb95)
        };

        public static Color Spectral(double sample)
        {
            double index = Number.Clamp(sample, 0, .99999) * (Spectrum.Length - 1);
            int left = (int)index;
            return Blend(Spectrum[left], Spectrum[left + 1], index - left);
        }

        public static readonly Colors[] All =
        {
            new Colors("Золото на чёрном", 0x080705, 0x211409, 0xe9aa46, 0xffe6a3, 0xff763e),
            new Colors("Космическая", 0x080b16, 0x191733, 0x80e5eb, 0xebfaff, 0xaf83fb),
            new Colors("Бирюзовая", 0x040c13, 0x092e3d, 0x4ce4ce, 0xd1fff0, 0x529cfa),
            new Colors("Серебристая", 0x060913, 0x1d2535, 0xa9d0eb, 0xf6faff, 0xbcadf4),
            new Colors("Янтарно-медная", 0x10070a, 0x301516, 0xfd9a68, 0xffe0b0, 0xe4779c),
            new Colors("Изумрудная", 0x040e13, 0x0e2b27, 0x64e4a6, 0xe6ffdb, 0x86c7ed),
            new Colors("Спектральная", 0x0c0916, 0x201c39, 0x79ebe8, 0xffeddb, 0xe88cdf)
        };
    }
}
