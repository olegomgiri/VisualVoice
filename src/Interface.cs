using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace VoiceGeometry
{
    internal static class Theme
    {
        public static readonly Color Page = Colors.Rgb(0x10131e), Card = Colors.Rgb(0x1a1f2e),
            Field = Colors.Rgb(0x232a3d), Border = Colors.Rgb(0x353e54), Text = Colors.Rgb(0xf0f0fb),
            Muted = Colors.Rgb(0xb0b9cf), Accent = Colors.Rgb(0x9fe5e0), AccentText = Colors.Rgb(0x112b34),
            Dark = Colors.Rgb(0x10121b);
        public static readonly Font Normal = new Font("Segoe UI", 9.5f),
            Small = new Font("Segoe UI", 8.6f), Bold = new Font("Segoe UI Semibold", 10.1f),
            Section = new Font("Segoe UI Semibold", 12.1f), Display = new Font("Segoe UI Semilight", 21f);

        public static Label Label(string value, Font font, Color color, ContentAlignment align)
        {
            return new Label { Text = value, Font = font, ForeColor = color, TextAlign = align,
                AutoEllipsis = true, Margin = Padding.Empty };
        }

        public static Button Button(string value, bool emphasis)
        {
            var button = new Button { Text = value, Font = Theme.Bold, FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false, Margin = Padding.Empty };
            ButtonColors(button, emphasis);
            return button;
        }

        public static void ButtonColors(Button button, bool active)
        {
            button.BackColor = active ? Accent : Field;
            button.ForeColor = active ? AccentText : Text;
            button.FlatAppearance.BorderColor = active ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = active ? Colors.Rgb(0xb6f2e9) : Colors.Rgb(0x303a51);
            button.FlatAppearance.MouseDownBackColor = active ? Colors.Rgb(0x82c9c5) : Border;
        }

        public static ComboBox Select()
        {
            var select = new ComboBox
            {
                Font = Normal, ForeColor = Text, BackColor = Field, FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false, DropDownHeight = 245, ItemHeight = 25, Margin = Padding.Empty
            };
            select.DrawItem += (sender, e) =>
            {
                bool selected = (e.State & DrawItemState.Selected) != 0;
                bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
                Color background = selected && !edit ? Colors.Rgb(0x363f5c) : Field;
                using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
                if (e.Index < 0) return;
                object item = select.Items[e.Index];
                Rectangle rect = e.Bounds;
                rect.X += 9;
                rect.Width -= 10;
                Colors palette = item as Colors;
                if (palette != null)
                {
                    using (var swatch = new SolidBrush(palette.Body)) e.Graphics.FillEllipse(swatch, rect.X + 1, rect.Y + (rect.Height - 10) / 2, 10, 10);
                    rect.X += 18;
                    rect.Width -= 18;
                }
                TextRenderer.DrawText(e.Graphics, item.ToString(), select.Font, rect, Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                if (selected && !edit) e.DrawFocusRectangle();
            };
            return select;
        }

        public static CheckBox Check(string text)
        {
            return new CheckBox { Text = text, AutoSize = true, Font = Normal,
                ForeColor = Text, BackColor = Color.Transparent, Margin = Padding.Empty, Cursor = Cursors.Hand };
        }
    }

    internal sealed class Emblem : Control
    {
        public Emblem()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float radius = Math.Min(Width, Height) * .43f;
            float x = Width / 2f, y = Height / 2f;
            using (var pen = new Pen(Colors.Alpha(Theme.Accent, 82), 1f))
                e.Graphics.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
            using (var pen = new Pen(Theme.Accent, 1.12f))
            {
                for (int i = 0; i < 6; i++)
                {
                    GraphicsState state = e.Graphics.Save();
                    e.Graphics.TranslateTransform(x, y);
                    e.Graphics.RotateTransform(i * 30 + 15);
                    e.Graphics.DrawEllipse(pen, -radius * .82f, -radius * .24f, radius * 1.64f, radius * .48f);
                    e.Graphics.Restore(state);
                }
            }
        }
    }

    internal sealed class FramePreview : Control
    {
        private readonly Scene scene = new Scene();
        private Bitmap frame;
        private bool dirty = true;
        // Доля разрешения для режимов на видеокарте: подстраивается, чтобы предпросмотр шёл плавно на слабой видеокарте.
        private double gpuScale = .7;
        public VideoFormat Format = VideoFormat.Portrait;
        public VisualSettings Settings = new VisualSettings();
        public VoiceFrame Voice = VoiceFrame.Demo();
        public Logo Logo;

        public FramePreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dark;
            AccessibleName = "Предпросмотр видео";
            TabStop = false;
        }

        public void RefreshFrame() { dirty = true; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            int availableWidth = Math.Max(0, Width - 26), availableHeight = Math.Max(0, Height - 22);
            double fit = Math.Min(availableWidth / (double)Format.Width, availableHeight / (double)Format.Height);
            if (fit <= .012) return;
            int w = (int)Math.Round(fit * Format.Width), h = (int)Math.Round(fit * Format.Height);
            int x = (Width - w) / 2, y = (Height - h) / 2;
            double render = Math.Min(fit, 768.0 / Math.Max(Format.Width, Format.Height));
            bool gpu = GpuRenderer.Handles(Settings.Mode);
            if (gpu) render *= gpuScale;
            int rw = Math.Max(1, (int)Math.Round(render * Format.Width));
            int rh = Math.Max(1, (int)Math.Round(render * Format.Height));
            if (frame == null || frame.Width != rw || frame.Height != rh)
            {
                if (frame != null) frame.Dispose();
                frame = new Bitmap(rw, rh, PixelFormat.Format24bppRgb);
                dirty = true;
            }
            if (dirty)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                using (Graphics canvas = Graphics.FromImage(frame))
                    scene.Draw(canvas, rw, rh, Settings, Voice, Logo);
                dirty = false;
                if (gpu)
                {
                    // Цель около 25 кадров в секунду: медленный кадр уменьшает разрешение, быстрый увеличивает.
                    double ms = clock.Elapsed.TotalMilliseconds;
                    if (ms > 40) gpuScale = Math.Max(.3, gpuScale * .85);
                    else if (ms < 18) gpuScale = Math.Min(1, gpuScale * 1.05);
                }
            }
            if (w == rw && h == rh) e.Graphics.DrawImageUnscaled(frame, x, y);
            else
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(frame, new Rectangle(x, y, w, h));
            }
            using (var edge = new Pen(Theme.Border)) e.Graphics.DrawRectangle(edge, x - 1, y - 1, w + 1, h + 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { scene.Dispose(); if (frame != null) frame.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class Slider : Control
    {
        private int value;
        public event EventHandler ValueChanged;
        public Slider(string name)
        {
            AccessibleName = name;
            AccessibleRole = AccessibleRole.Slider;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Value
        {
            get { return value; }
            set
            {
                int next = (int)Number.Clamp(value, 0, 100);
                if (this.value == next) return;
                this.value = next;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int center = Height / 2;
            float x = 7 + Math.Max(1, Width - 14) * Value / 100f;
            using (var pen = new Pen(Theme.Border, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                e.Graphics.DrawLine(pen, 7, center, Width - 7, center);
            using (var pen = new Pen(Colors.Blend(Theme.Accent, Theme.Field, .27), 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                e.Graphics.DrawLine(pen, 7, center, x, center);
            using (var dot = new SolidBrush(Theme.Accent)) e.Graphics.FillEllipse(dot, x - 4.5f, center - 4.5f, 9, 9);
            if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(1, 0, Width - 2, Height - 1), Theme.Muted, Theme.Card);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Focus(); Capture = true; SetAt(e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture) SetAt(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (Capture) { SetAt(e.X); Capture = false; } }
        private void SetAt(int x) { Value = (int)Math.Round((x - 7) * 100.0 / Math.Max(1, Width - 14)); }
        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Home || keyData == Keys.End || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: Value -= 2; break;
                case Keys.Right: Value += 2; break;
                case Keys.Home: Value = 0; break;
                case Keys.End: Value = 100; break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled = true;
        }
    }

    internal sealed class WaveDisplay : Control
    {
        private float[] peaks;
        private double fraction;
        public event Action<double> Seek;

        public WaveDisplay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            AccessibleName = "Позиция звука";
            AccessibleRole = AccessibleRole.Slider;
            BackColor = Theme.Card;
            TabStop = false;
        }

        public void LoadWave(float[] waveform)
        {
            peaks = waveform; fraction = 0; TabStop = peaks != null; Cursor = TabStop ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        public void Position(double time) { fraction = Number.Clamp(time, 0, 1); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            int mid = Height / 2;
            using (var bar = new SolidBrush(Theme.Border)) e.Graphics.FillRectangle(bar, 0, mid, Width, 1);
            if (peaks == null) return;
            int count = Math.Min(peaks.Length, Math.Max(1, Width / 3));
            using (var current = new SolidBrush(Theme.Accent))
            using (var remaining = new SolidBrush(Colors.Rgb(0x535f7e)))
            {
                for (int i = 0; i < count; i++)
                {
                    int x = i * Width / count, barHeight = Math.Max(2, (int)((Height - 8) * peaks[i * peaks.Length / count]));
                    e.Graphics.FillRectangle(i / (double)count <= fraction ? current : remaining, x, mid - barHeight / 2,
                        Math.Max(1, Width / count - 1), barHeight);
                }
                e.Graphics.FillRectangle(current, (int)((Width - 1) * fraction), 1, 1, Math.Max(1, Height - 2));
            }
            if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (peaks == null || e.Button != MouseButtons.Left) return;
            Focus();
            MoveTo(e.X / (double)Math.Max(1, Width - 1));
        }
        protected override bool IsInputKey(Keys keyData)
        { return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Home || keyData == Keys.End || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: MoveTo(fraction - .015); break;
                case Keys.Right: MoveTo(fraction + .015); break;
                case Keys.Home: MoveTo(0); break;
                case Keys.End: MoveTo(1); break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled = true;
        }
        private void MoveTo(double value) { if (Seek != null && peaks != null) Seek(Number.Clamp(value, 0, 1)); }
    }

    internal sealed class ProgressLine : Control
    {
        private int percent;
        public int Percent
        {
            get { return percent; }
            set { percent = (int)Number.Clamp(value, 0, 100); Invalidate(); }
        }
        public ProgressLine()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "Прогресс";
            TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var full = new SolidBrush(Theme.Border)) e.Graphics.FillRectangle(full, ClientRectangle);
            using (var complete = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(complete, 0, 0, Width * percent / 100, Height);
        }
    }
}
