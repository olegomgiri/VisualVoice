using System;
using System.Drawing;
using System.Windows.Forms;

namespace VoiceGeometry
{
    internal sealed class PresetDialog : Form
    {
        private readonly TextBox name = new TextBox { MaxLength = 60, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.Field, ForeColor = Theme.Text, Font = Theme.Normal, AccessibleName = "Название пресета" };
        public string PresetName { get { return name.Text; } }

        public PresetDialog()
        {
            Style(this, "Сохранить пресет", new Size(380, 133));
            var body = Studio.Table(1, 3, Theme.Card);
            body.Padding = new Padding(14, 10, 14, 12);
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Studio.Add(body, Theme.Label("Название пресета", Theme.Bold, Theme.Text, ContentAlignment.MiddleLeft), 0, 0);
            Studio.Add(body, name, 0, 1, new Padding(0, 4, 0, 2));
            AddButtons(this, body, 2, "Сохранить");
            name.TextChanged += (s, e) => ((Button)AcceptButton).Enabled = !String.IsNullOrWhiteSpace(name.Text);
            ((Button)AcceptButton).Enabled = false;
            Shown += (s, e) => name.Focus();
            Controls.Add(body);
        }

        internal static void Style(Form form, string title, Size size)
        {
            form.Text = title;
            form.ClientSize = size;
            form.StartPosition = FormStartPosition.CenterParent;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MinimizeBox = false;
            form.MaximizeBox = false;
            form.ShowInTaskbar = false;
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.BackColor = Theme.Card;
            form.Font = Theme.Normal;
            form.ForeColor = Theme.Text;
        }

        internal static void AddButtons(Form form, TableLayoutPanel body, int row, string action)
        {
            var commands = Studio.Table(3, 1, Theme.Card);
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            var cancel = Theme.Button("Отмена", false);
            cancel.DialogResult = DialogResult.Cancel;
            var apply = Theme.Button(action, true);
            apply.DialogResult = DialogResult.OK;
            Studio.Add(commands, cancel, 1, 0, new Padding(0, 3, 7, 0));
            Studio.Add(commands, apply, 2, 0, new Padding(0, 3, 0, 0));
            form.CancelButton = cancel;
            form.AcceptButton = apply;
            body.Controls.Add(commands, 0, row);
        }
    }

    internal sealed class LogoDialog : Form
    {
        private Logo working;
        private readonly ComboBox position = Theme.Select();
        private readonly Slider size = new Slider("Размер логотипа"), opacity = new Slider("Прозрачность логотипа");
        private readonly Button remove = Theme.Button("Убрать", false);
        private readonly Label info = Theme.Label("", Theme.Small, Theme.Muted, ContentAlignment.MiddleLeft);

        public LogoDialog(Logo existing)
        {
            PresetDialog.Style(this, "Логотип", new Size(399, 285));
            working = existing == null ? null : existing.Copy();
            var body = Studio.Table(1, 9, Theme.Card);
            body.Padding = new Padding(14, 10, 14, 12);
            foreach (int height in new[] { 38, 29, 21, 33, 22, 23, 22, 23 })
                body.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var files = Studio.Table(3, 1, Theme.Card);
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 143));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var load = Theme.Button("Открыть PNG…", false);
            Studio.Add(files, load, 0, 0, new Padding(0, 2, 7, 3));
            Studio.Add(files, remove, 1, 0, new Padding(0, 2, 7, 3));
            body.Controls.Add(files, 0, 0);
            Studio.Add(body, info, 0, 1);
            Studio.Add(body, Theme.Label("Расположение", Theme.Small, Theme.Text, ContentAlignment.MiddleLeft), 0, 2);
            position.Items.AddRange(new[] { "Внизу справа", "Внизу слева", "Вверху справа", "Вверху слева", "По центру" });
            position.AccessibleName = "Расположение логотипа";
            Studio.Add(body, position, 0, 3);
            var sizeValue = Theme.Label("", Theme.Small, Theme.Text, ContentAlignment.MiddleLeft);
            var opacityValue = Theme.Label("", Theme.Small, Theme.Text, ContentAlignment.MiddleLeft);
            Studio.Add(body, sizeValue, 0, 4);
            Studio.Add(body, size, 0, 5);
            Studio.Add(body, opacityValue, 0, 6);
            Studio.Add(body, opacity, 0, 7);
            PresetDialog.AddButtons(this, body, 8, "Применить");
            Controls.Add(body);

            position.SelectedIndex = existing == null ? 0 : (int)existing.Position;
            size.Value = existing == null ? 36 : (int)Math.Round((existing.Size - .06) / .34 * 100);
            opacity.Value = existing == null ? 85 : (int)Math.Round(existing.Opacity * 100);
            Action update = () =>
            {
                double share = .06 + .34 * size.Value / 100;
                sizeValue.Text = "Размер   ·   " + Math.Round(share * 100) + "% короткой стороны";
                opacityValue.Text = "Непрозрачность   ·   " + opacity.Value + "%";
                if (working == null) return;
                working.Position = (LogoPosition)Math.Max(0, position.SelectedIndex);
                working.Size = share;
                working.Opacity = opacity.Value / 100.0;
            };
            position.SelectedIndexChanged += (s, e) => update();
            size.ValueChanged += (s, e) => update();
            opacity.ValueChanged += (s, e) => update();
            load.Click += (s, e) =>
            {
                using (var dialog = new OpenFileDialog { Filter = "Логотип PNG|*.png", CheckFileExists = true, RestoreDirectory = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        Logo newLogo = Logo.Open(dialog.FileName);
                        if (working != null) working.Dispose();
                        working = newLogo;
                        update();
                        ShowLogoState();
                    }
                    catch (Exception exception)
                    { MessageBox.Show(this, exception.Message, "Логотип", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            };
            remove.Click += (s, e) =>
            {
                if (working != null) working.Dispose();
                working = null;
                ShowLogoState();
            };
            update();
            ShowLogoState();
        }

        private void ShowLogoState()
        {
            bool present = working != null;
            info.Text = present ? "PNG добавлен в композицию" : "Выберите PNG с прозрачным фоном";
            remove.Enabled = present;
            position.Enabled = present;
            size.Enabled = present;
            opacity.Enabled = present;
        }

        public Logo TakeLogo() { Logo result = working; working = null; return result; }
        protected override void Dispose(bool disposing)
        {
            if (disposing && working != null) working.Dispose();
            base.Dispose(disposing);
        }
    }
}
