using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VoiceGeometry
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Studio(args.Length > 0 ? args[0] : null));
        }
    }

    internal sealed class Studio : Form
    {
        private readonly FramePreview preview = new FramePreview();
        private readonly WaveDisplay wave = new WaveDisplay();
        private readonly ProgressLine progressLine = new ProgressLine();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly ComboBox preset = Theme.Select(), mode = Theme.Select(), palette = Theme.Select(), fps = Theme.Select();
        private readonly CheckBox follow = Theme.Check("Цвет следует за спектром");
        private readonly Button open = Theme.Button("Открыть аудио…", true), play = Theme.Button("Играть", false),
            export = Theme.Button("Экспортировать", true), output = Theme.Button("Открыть папку", false),
            logoButton = Theme.Button("Логотип PNG…", false), reels = Theme.Button("Ролик для Reels", true);
        private readonly Label filename = Theme.Label("Запись не выбрана", Theme.Normal, Theme.Muted, ContentAlignment.MiddleRight),
            timeLabel = Theme.Label("0:00 / 0:00", Theme.Small, Theme.Text, ContentAlignment.MiddleRight),
            measure = Theme.Label("Загрузите аудиозапись для предпросмотра со звуком", Theme.Small, Theme.Muted, ContentAlignment.MiddleLeft),
            raster = Theme.Label("", Theme.Small, Theme.Muted, ContentAlignment.MiddleRight),
            status = Theme.Label("Выберите запись и форматы для сохранения.", Theme.Small, Theme.Muted, ContentAlignment.MiddleLeft);
        private readonly Button[] aspect = new Button[VideoFormat.All.Length];
        private readonly CheckBox[] exportFormats = new CheckBox[VideoFormat.All.Length];
        private readonly Slider[] sliders = new Slider[6];
        private readonly ToolTip hints = new ToolTip();
        private readonly Random random = new Random();
        private readonly Presets presets = Presets.Local();
        private VisualSettings settings = new VisualSettings();
        private AudioTrack audio;
        private Playback player;
        private MotionTrack motion;
        private Logo logo;
        private CancellationTokenSource operation;
        private bool updatingControls, closeAfterWork;
        private double shownTime = -1;
        private string inputDirectory, lastOutput;

        private static readonly string[] ModeNames = { "Мандала", "Фигуры Хладни", "Звуковое поле",
            "Водная киматика", "Фрактальная геометрия", "Живая геометрия", "Авто",
            "Живой фрактал (видеокарта)", "Живая киматика (видеокарта)",
            "Полёт сквозь фрактал (видеокарта)", "Кино: смена планов (видеокарта)" };
        private static readonly string[] TuningNames =
            { "Чувствительность к обертонам", "Скорость", "Детализация", "Яркость", "Свечение", "Количество частиц" };

        public Studio(string initialFile)
        {
            Text = "Voice Geometry";
            BackColor = Theme.Page;
            ForeColor = Theme.Text;
            Font = Theme.Normal;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1180, screen.Width - 48), Math.Min(850, screen.Height - 36));
            MinimumSize = new Size(Math.Min(914, screen.Width), Math.Min(608, screen.Height));
            AllowDrop = true;
            DragEnter += (s, e) =>
            {
                if (operation == null && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += async (s, e) =>
            {
                var files = e.Data == null ? null : e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) await LoadAudio(files[0]);
            };
            Build();
            LoadPresets("Лунная мандала");
            Apply(settings);
            SetAspect(0);
            UpdateActions();
            timer.Tick += (s, e) => DisplayTime(false);
            timer.Start();
            if (!String.IsNullOrWhiteSpace(initialFile))
                Shown += async (s, e) => await LoadAudio(initialFile);
        }

        private void Build()
        {
            var root = Table(1, 3, Theme.Page);
            root.Padding = new Padding(19, 9, 19, 13);
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 69));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
            Controls.Add(root);
            root.Controls.Add(Header(), 0, 0);

            var work = Table(2, 1, Theme.Page);
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 337));
            work.Controls.Add(Viewer(), 0, 0);
            var sidebar = Sidebar();
            sidebar.Margin = new Padding(12, 0, 0, 0);
            work.Controls.Add(sidebar, 1, 0);
            root.Controls.Add(work, 0, 1);
            root.Controls.Add(ExportBar(), 0, 2);
        }

        private Control Header()
        {
            var head = Table(5, 1, Theme.Page);
            head.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 351));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 159));
            var mark = new Emblem { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 8, 14), BackColor = Theme.Page };
            head.Controls.Add(mark, 0, 0);
            var brand = Table(1, 2, Theme.Page);
            brand.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
            brand.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Add(brand, Theme.Label("Voice Geometry", Theme.Display, Theme.Text, ContentAlignment.MiddleLeft), 0, 0);
            Add(brand, Theme.Label("Геометрия голоса", Theme.Small, Theme.Muted, ContentAlignment.TopLeft), 0, 1);
            head.Controls.Add(brand, 1, 0);
            Add(head, filename, 2, 0, new Padding(5, 0, 17, 7));
            Add(head, reels, 3, 0, new Padding(0, 11, 12, 17));
            Add(head, open, 4, 0, new Padding(0, 11, 0, 17));
            reels.Click += async (s, e) => { if (operation == null) await ExportFiles(true); };
            hints.SetToolTip(reels, "Один щелчок: режим «Кино», вертикальное видео 9:16, файл сохраняется рядом с записью");
            open.Click += async (s, e) => await PickAudio();
            hints.SetToolTip(open, "Выберите или перетащите аудиофайл в окно (Ctrl+O)");
            return head;
        }

        private Control Viewer()
        {
            var card = Table(1, 4, Theme.Card);
            card.Padding = new Padding(13, 9, 13, 6);
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            var top = Table(4, 1, Theme.Card);
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
            Add(top, Theme.Label("Предпросмотр", Theme.Section, Theme.Text, ContentAlignment.MiddleLeft), 0, 0);
            for (int i = 0; i < aspect.Length; i++)
            {
                int index = i;
                Button button = Theme.Button(VideoFormat.All[i].Ratio, false);
                button.AccessibleName = "Предпросмотр " + VideoFormat.All[i].Ratio;
                hints.SetToolTip(button, VideoFormat.All[i].Destination);
                Add(top, button, i + 1, 0, new Padding(4, 1, 0, 7));
                button.Click += (s, e) => SetAspect(index);
                aspect[i] = button;
            }
            card.Controls.Add(top, 0, 0);
            Add(card, preview, 0, 1);
            var transport = Table(3, 1, Theme.Card);
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 91));
            Add(transport, play, 0, 0, new Padding(0, 6, 8, 3));
            Add(transport, wave, 1, 0, new Padding(3, 4, 3, 2));
            Add(transport, timeLabel, 2, 0, new Padding(2, 2, 0, 1));
            card.Controls.Add(transport, 0, 2);
            play.Click += (s, e) => TogglePlay();
            wave.Seek += part =>
            {
                if (player == null) return;
                try { player.Seek(audio.Duration * part); DisplayTime(true); }
                catch (Exception exception) { ShowError(exception); }
            };

            var info = Table(2, 1, Theme.Card);
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 215));
            Add(info, measure, 0, 0);
            Add(info, raster, 1, 0);
            card.Controls.Add(info, 0, 3);
            return card;
        }

        private Control Sidebar()
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            var body = Table(1, 0, Theme.Card);
            body.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
            body.Dock = DockStyle.Top;
            body.AutoSize = true;
            body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            body.Padding = new Padding(13, 7, 13, 9);
            panel.Controls.Add(body);

            Row(body, Theme.Label("Оформление", Theme.Section, Theme.Text, ContentAlignment.MiddleLeft), 34);
            preset.AccessibleName = "Готовый пресет";
            mode.AccessibleName = "Визуальный режим";
            palette.AccessibleName = "Цветовая палитра";
            Row(body, preset, 32);
            var actions = Table(2, 1, Theme.Card);
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            Button shuffle = Theme.Button("Случайный", false);
            Button save = Theme.Button("Сохранить…", false);
            Add(actions, shuffle, 0, 0, new Padding(0, 2, 4, 4));
            Add(actions, save, 1, 0, new Padding(4, 2, 0, 4));
            Row(body, actions, 37);
            shuffle.Click += (s, e) => Shuffle();
            save.Click += (s, e) => SavePreset();
            mode.Items.AddRange(ModeNames);
            palette.Items.AddRange(Colors.All);
            Row(body, Theme.Label("Режим", Theme.Small, Theme.Muted, ContentAlignment.BottomLeft), 19);
            Row(body, mode, 32);
            Row(body, Theme.Label("Палитра", Theme.Small, Theme.Muted, ContentAlignment.BottomLeft), 19);
            Row(body, palette, 32);
            Row(body, follow, 28);
            preset.SelectedIndexChanged += (s, e) =>
            {
                var item = preset.SelectedItem as Preset;
                if (!updatingControls && item != null && item.Settings != null) Apply(item.Settings);
            };
            mode.SelectedIndexChanged += (s, e) => ReadControls();
            palette.SelectedIndexChanged += (s, e) => ReadControls();
            follow.CheckedChanged += (s, e) => ReadControls();

            Row(body, Theme.Label("Реакция на голос", Theme.Section, Theme.Text, ContentAlignment.MiddleLeft), 35);
            for (int i = 0; i < TuningNames.Length; i++)
            {
                var slider = new Slider(TuningNames[i]);
                sliders[i] = slider;
                var block = Table(2, 2, Theme.Card);
                block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                block.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
                block.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
                block.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                var metric = Theme.Label("0%", Theme.Small, Theme.Accent, ContentAlignment.MiddleRight);
                Add(block, Theme.Label(TuningNames[i], Theme.Small, Theme.Text, ContentAlignment.MiddleLeft), 0, 0);
                Add(block, metric, 1, 0);
                Add(block, slider, 0, 1);
                block.SetColumnSpan(slider, 2);
                slider.ValueChanged += (s, e) => { metric.Text = slider.Value + "%"; ReadControls(); };
                Row(body, block, 37);
            }
            Row(body, logoButton, 37, new Padding(0, 5, 0, 0));
            logoButton.Click += (s, e) => EditLogo();
            return panel;
        }

        private Control ExportBar()
        {
            var bar = Table(2, 3, Theme.Card);
            bar.Margin = new Padding(0, 11, 0, 0);
            bar.Padding = new Padding(13, 7, 13, 7);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 167));
            bar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            bar.RowStyles.Add(new RowStyle(SizeType.Absolute, 5));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var options = Table(6, 1, Theme.Card);
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 149));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 59));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 59));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(options, Theme.Label("Экспорт MP4", Theme.Bold, Theme.Text, ContentAlignment.MiddleLeft), 0, 0);
            for (int i = 0; i < exportFormats.Length; i++)
            {
                VideoFormat format = VideoFormat.All[i];
                var check = new CheckBox
                {
                    Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Text = format.Ratio,
                    TextAlign = ContentAlignment.MiddleCenter, Font = Theme.Bold, Checked = i < 2,
                    UseVisualStyleBackColor = false, AccessibleName = "Экспорт " + format.Ratio, Cursor = Cursors.Hand
                };
                CheckColors(check);
                check.CheckedChanged += (s, e) => { CheckColors(check); UpdateActions(); };
                Add(options, check, i + 1, 0, new Padding(0, 3, 6, 6));
                hints.SetToolTip(check, format.Destination + "   " + format.Width + " × " + format.Height);
                exportFormats[i] = check;
            }
            fps.Items.AddRange(new[] { "30 FPS", "60 FPS" });
            fps.SelectedIndex = 0;
            fps.AccessibleName = "Частота кадров";
            Add(options, fps, 4, 0, new Padding(7, 5, 0, 0));
            bar.Controls.Add(options, 0, 0);
            Add(bar, export, 1, 0, new Padding(0, 1, 0, 5));
            Add(bar, progressLine, 0, 1);
            bar.SetColumnSpan(progressLine, 2);
            Add(bar, status, 0, 2, new Padding(0, 1, 3, 0));
            Add(bar, output, 1, 2, new Padding(0, 4, 0, 0));
            output.Visible = false;
            output.Click += (s, e) =>
            {
                if (lastOutput == null) return;
                try { Process.Start(new ProcessStartInfo(lastOutput) { UseShellExecute = true }); }
                catch (Exception exception) { ShowError(exception); }
            };
            export.Click += async (s, e) => { if (operation != null) CancelWork(); else await ExportFiles(); };
            return bar;
        }

        private static void CheckColors(CheckBox check)
        {
            Color selected = Colors.Rgb(0x2c5059);
            check.BackColor = check.Checked ? selected : Theme.Field;
            check.ForeColor = check.Checked ? Theme.Accent : Theme.Muted;
            check.FlatAppearance.BorderColor = check.Checked ? Colors.Rgb(0x4b797e) : Theme.Border;
            check.FlatAppearance.CheckedBackColor = selected;
            check.FlatAppearance.MouseOverBackColor = check.Checked ? Colors.Rgb(0x365e66) : Theme.Border;
        }

        private void SetAspect(int index)
        {
            preview.Format = VideoFormat.All[index];
            for (int i = 0; i < aspect.Length; i++) Theme.ButtonColors(aspect[i], i == index);
            raster.Text = preview.Format.Width + " × " + preview.Format.Height + " · " + preview.Format.Destination;
            preview.RefreshFrame();
        }

        private void Shuffle()
        {
            var next = new VisualSettings
            {
                Mode = (VisualMode)random.Next(6), Palette = random.Next(Colors.All.Length),
                FollowColor = random.Next(3) != 0, Sensitivity = .25 + random.Next(61) / 100.0,
                Speed = .21 + random.Next(44) / 100.0, Detail = .46 + random.Next(50) / 100.0,
                Brightness = .68 + random.Next(26) / 100.0, Glow = .34 + random.Next(44) / 100.0,
                Particles = .46 + random.Next(51) / 100.0, Seed = random.Next()
            };
            updatingControls = true;
            preset.SelectedIndex = 0;
            updatingControls = false;
            Apply(next);
        }

        private void Apply(VisualSettings value)
        {
            settings = value.Copy();
            updatingControls = true;
            mode.SelectedIndex = (int)settings.Mode;
            palette.SelectedIndex = settings.Palette;
            follow.Checked = settings.FollowColor;
            double[] values = { settings.Sensitivity, settings.Speed, settings.Detail,
                settings.Brightness, settings.Glow, settings.Particles };
            for (int i = 0; i < values.Length; i++) sliders[i].Value = (int)Math.Round(values[i] * 100);
            updatingControls = false;
            UpdateMotion();
        }

        private void ReadControls()
        {
            if (updatingControls || sliders[sliders.Length - 1] == null) return;
            updatingControls = true;
            preset.SelectedIndex = 0;
            updatingControls = false;
            double sensitivity = sliders[0].Value / 100.0;
            bool retune = settings.Sensitivity != sensitivity;
            settings.Mode = (VisualMode)Math.Max(0, mode.SelectedIndex);
            settings.Palette = Math.Max(0, palette.SelectedIndex);
            settings.FollowColor = follow.Checked;
            settings.Sensitivity = sensitivity;
            settings.Speed = sliders[1].Value / 100.0;
            settings.Detail = sliders[2].Value / 100.0;
            settings.Brightness = sliders[3].Value / 100.0;
            settings.Glow = sliders[4].Value / 100.0;
            settings.Particles = sliders[5].Value / 100.0;
            if (retune) UpdateMotion(); else preview.RefreshFrame();
        }

        private void UpdateMotion()
        {
            preview.Settings = settings;
            if (audio != null)
            {
                motion = audio.Analysis.CreateMotion(settings.Sensitivity);
                wave.LoadWave(motion.Overview(192));
            }
            DisplayTime(true);
        }

        private void LoadPresets(string selected)
        {
            List<Preset> items;
            try { items = presets.List(); }
            catch (Exception) { items = Presets.BuiltIn(); status.Text = "Не удалось прочитать пользовательские пресеты."; }
            updatingControls = true;
            preset.Items.Clear();
            preset.Items.Add(new Preset { Name = "Текущие настройки" });
            foreach (Preset item in items) preset.Items.Add(item);
            int index = selected == null ? 0 : items.FindIndex(item => item.Name == selected) + 1;
            preset.SelectedIndex = index;
            updatingControls = false;
        }

        private void SavePreset()
        {
            using (var dialog = new PresetDialog())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Preset item = presets.Save(dialog.PresetName, settings);
                    LoadPresets(item.Name);
                    if (operation == null) status.Text = "Пресет «" + item.Name + "» сохранён.";
                }
                catch (Exception exception) { ShowError(exception); }
            }
        }

        private void EditLogo()
        {
            using (var dialog = new LogoDialog(logo))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (logo != null) logo.Dispose();
                logo = dialog.TakeLogo();
                preview.Logo = logo;
                preview.RefreshFrame();
                logoButton.Text = logo == null ? "Логотип PNG…" : "Настроить логотип…";
            }
        }

        private async Task PickAudio()
        {
            if (operation != null) return;
            using (var dialog = new OpenFileDialog
            {
                Title = "Открыть аудиозапись",
                Filter = "Аудио и видео|*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg;*.oga;*.opus;*.aif;*.aiff;*.wma;*.m4b;*.mp4;*.mov;*.m4v;*.mkv;*.webm;*.avi",
                CheckFileExists = true, Multiselect = false, RestoreDirectory = true,
                InitialDirectory = inputDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
            })
                if (dialog.ShowDialog(this) == DialogResult.OK) await LoadAudio(dialog.FileName);
        }

        private async Task LoadAudio(string file)
        {
            if (operation != null) return;
            var active = StartWork("Подготовка аудио…");
            try
            {
                if (player != null && player.Playing) { player.Pause(); DisplayTime(true); }
                var updates = new Progress<int>(p =>
                {
                    if (operation != active || active.IsCancellationRequested) return;
                    progressLine.Percent = p;
                    status.Text = p < 24 ? "Подготовка аудио… " + p + "%" : "Анализ спектра и обертонов… " + p + "%";
                });
                AudioTrack loaded = await Task.Run(() => AudioTrack.Open(file, updates, active.Token));
                if (active.IsCancellationRequested) { loaded.Dispose(); active.Token.ThrowIfCancellationRequested(); }
                if (player != null) player.Dispose();
                if (audio != null) audio.Dispose();
                audio = loaded;
                inputDirectory = Path.GetDirectoryName(Path.GetFullPath(file));
                player = new Playback(audio.Preview);
                filename.Text = audio.Name + "  ·  " + FormatTime(audio.Duration);
                hints.SetToolTip(filename, Path.GetFileName(file));
                UpdateMotion();
                progressLine.Percent = 0;
                status.Text = "Запись готова к предпросмотру и экспорту.";
            }
            catch (OperationCanceledException) { status.Text = "Загрузка отменена."; progressLine.Percent = 0; }
            catch (Exception exception)
            {
                status.Text = "Не удалось открыть запись."; progressLine.Percent = 0;
                if (!closeAfterWork) ShowError(exception);
            }
            finally { EndWork(active); }
        }

        private void TogglePlay()
        {
            if (player == null || !play.Enabled) return;
            try
            {
                if (player.Playing) player.Pause();
                else player.Play();
                DisplayTime(true);
            }
            catch (Exception exception) { ShowError(exception); }
        }

        private void DisplayTime(bool force)
        {
            if (player == null)
            {
                if (force) preview.RefreshFrame();
                return;
            }
            double position = player.Position;
            if (!force && Math.Abs(position - shownTime) < .001) return;
            shownTime = position;
            wave.Position(position / audio.Duration);
            timeLabel.Text = FormatTime(position) + " / " + FormatTime(audio.Duration);
            play.Text = player.Playing ? "Пауза" : "Играть";
            VoiceFrame frame = motion.At(position);
            if (position == 0 && frame.Presence < .12) frame = motion.At(Math.Min(.14, audio.Duration));
            string fundamental = frame.Fundamental > 0 ? Math.Round(frame.Fundamental) + " Гц" : "—";
            string order = frame.Order > 0 ? "№ " + frame.Order.ToString("0", CultureInfo.CurrentCulture) : "—";
            measure.Text = "Основной тон " + fundamental + "   ·   Гармоника " + order;
            preview.Voice = frame;
            preview.RefreshFrame();
        }

        private async Task ExportFiles(bool reelsOnly = false)
        {
            if (audio == null || operation != null) return;
            var formats = new List<VideoFormat>();
            for (int i = 0; i < exportFormats.Length; i++)
                if (exportFormats[i].Checked) formats.Add(VideoFormat.All[i]);
            if (reelsOnly)
            {
                // Кнопка «Ролик для Reels»: готовый режим «Кино», 9:16, сохранение рядом с записью без вопросов.
                VisualSettings cinema = Presets.ReelsPreset().Settings.Copy();
                cinema.Palette = settings.Palette;
                cinema.Seed = settings.Seed;
                Apply(cinema);
                formats = new List<VideoFormat> { VideoFormat.Portrait };
            }
            if (formats.Count == 0) return;
            string folder = reelsOnly ? inputDirectory : null;
            if (folder == null)
            {
                try
                {
                    folder = FolderPicker.Choose(this,
                        lastOutput ?? inputDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
                }
                catch (Exception exception) { ShowError(exception); return; }
            }
            if (folder == null) return;
            var active = StartWork("Подготовка экспорта…");
            var finished = new List<string>();
            int rate = fps.SelectedIndex == 1 ? 60 : 30;
            try
            {
                if (player.Playing) { player.Pause(); DisplayTime(true); }
                var updates = new Progress<ExportProgress>(p =>
                {
                    if (operation != active || active.IsCancellationRequested) return;
                    progressLine.Percent = p.Percent;
                    status.Text = (p.Finalizing ? "Сохранение " : "Рендер ") + p.Format.Ratio + "   ·   " +
                        "Видео " + p.File + " из " + p.Files + "   ·   " + p.Percent + "%";
                });
                VisualSettings snapshot = settings.Copy();
                MotionTrack timeline = motion;
                AudioTrack recording = audio;
                using (Logo overlay = logo == null ? null : logo.Copy())
                    await Task.Run(() => VideoExport.Run(recording, timeline, snapshot, overlay, formats,
                        folder, rate, updates, finished, active.Token));
                progressLine.Percent = 100;
                status.Text = "Готово   ·   " + String.Join("   ·   ", finished.ConvertAll(Path.GetFileName));
            }
            catch (OperationCanceledException)
            {
                progressLine.Percent = 0;
                status.Text = finished.Count == 0 ? "Экспорт отменён." : "Экспорт остановлен. Сохранено видео: " + finished.Count + ".";
            }
            catch (Exception exception)
            {
                progressLine.Percent = 0;
                status.Text = "Ошибка при экспорте." + (finished.Count > 0 ? " Сохранено видео: " + finished.Count + "." : "");
                if (!closeAfterWork) ShowError(exception);
            }
            finally
            {
                if (finished.Count > 0) { lastOutput = folder; output.Visible = true; }
                EndWork(active);
            }
        }

        private CancellationTokenSource StartWork(string message)
        {
            var active = new CancellationTokenSource();
            operation = active;
            progressLine.Percent = 0;
            status.Text = message;
            UpdateActions();
            return active;
        }

        private void EndWork(CancellationTokenSource active)
        {
            operation = null;
            active.Dispose();
            UpdateActions();
            if (closeAfterWork) BeginInvoke(new Action(Close));
        }

        private void CancelWork()
        {
            if (operation == null || operation.IsCancellationRequested) return;
            operation.Cancel();
            status.Text = "Остановка…";
            UpdateActions();
        }

        private void UpdateActions()
        {
            bool busy = operation != null;
            bool any = Array.Exists(exportFormats, box => box != null && box.Checked);
            open.Enabled = !busy;
            reels.Enabled = audio != null && !busy;
            Theme.ButtonColors(reels, reels.Enabled);
            play.Enabled = audio != null && !busy;
            foreach (CheckBox box in exportFormats) if (box != null) box.Enabled = !busy;
            fps.Enabled = !busy;
            export.Text = busy ? "Отменить" : "Экспортировать";
            export.Enabled = busy ? !operation.IsCancellationRequested : audio != null && any;
            Theme.ButtonColors(export, export.Enabled && !busy);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.O) && !IsBusy()) { open.PerformClick(); return true; }
            if (keyData == (Keys.Control | Keys.E) && !IsBusy() && export.Enabled) { export.PerformClick(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool IsBusy() { return operation != null; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (operation != null)
            {
                e.Cancel = true;
                if (!closeAfterWork && MessageBox.Show(this, "Прервать текущую операцию и закрыть приложение?",
                    "Voice Geometry", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    closeAfterWork = true;
                    CancelWork();
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            timer.Dispose();
            hints.Dispose();
            if (player != null) player.Dispose();
            if (audio != null) audio.Dispose();
            if (logo != null) logo.Dispose();
            base.OnFormClosed(e);
        }

        private void ShowError(Exception exception)
        { MessageBox.Show(this, exception.Message, "Voice Geometry", MessageBoxButtons.OK, MessageBoxIcon.Warning); }

        private static string FormatTime(double seconds)
        {
            int full = (int)seconds;
            return (full / 60) + ":" + (full % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        internal static TableLayoutPanel Table(int columns, int rows, Color color)
        { return new TableLayoutPanel { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = color }; }

        internal static void Add(TableLayoutPanel table, Control child, int column, int row, Padding? margin = null)
        { child.Dock = DockStyle.Fill; child.Margin = margin ?? Padding.Empty; table.Controls.Add(child, column, row); }

        private static void Row(TableLayoutPanel table, Control child, int height, Padding? margin = null)
        {
            int index = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            Add(table, child, 0, index, margin);
        }
    }
}
