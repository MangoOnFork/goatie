using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace HornsModManager
{
    // The Goatie spawnable SDK, as a form: pick a model and texture, fill in a few fields, get a .goatie pack.
    public sealed class MakeSpawnableForm : Form
    {
        readonly TextBox nameBox = new TextBox { Width = 260 };
        readonly TextBox authorBox = new TextBox { Width = 260 };
        readonly TextBox versionBox = new TextBox { Width = 100, Text = "1.0.0" };
        readonly TextBox objBox = new TextBox { Width = 260, ReadOnly = true };
        readonly TextBox pngBox = new TextBox { Width = 260, ReadOnly = true };
        readonly NumericUpDown massBox = new NumericUpDown { Width = 100, DecimalPlaces = 2, Minimum = 0.05m, Maximum = 50, Increment = 0.25m, Value = 1 };
        readonly NumericUpDown scaleBox = new NumericUpDown { Width = 100, DecimalPlaces = 2, Minimum = 0.01m, Maximum = 20, Increment = 0.1m, Value = 1 };
        readonly ComboBox colliderBox = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox urlBox = new TextBox { Width = 360 };
        readonly CheckBox installBox = new CheckBox { Text = "Also install it in my game", Checked = true, AutoSize = true };

        public string BuiltPath { get; private set; }
        public bool Install => installBox.Checked;

        public MakeSpawnableForm()
        {
            Text = "Make a spawnable";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            colliderBox.Items.AddRange(SpawnablePacks.Colliders);
            colliderBox.SelectedIndex = 0;

            var grid = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
            int row = 0;
            void Row(string label, Control c, Control extra = null)
            {
                grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 0) }, 0, row);
                grid.Controls.Add(c, 1, row);
                if (extra != null) grid.Controls.Add(extra, 2, row);
                row++;
            }

            var objBtn = new Button { Text = "Browse...", AutoSize = true };
            objBtn.Click += (s, e) => Pick(objBox, "3D model (*.obj)|*.obj", "Export from Blender: File > Export > Wavefront (.obj)");
            var pngBtn = new Button { Text = "Browse...", AutoSize = true };
            pngBtn.Click += (s, e) => Pick(pngBox, "Texture (*.png)|*.png", null);

            Row("Name", nameBox);
            Row("Made by", authorBox);
            Row("Version", versionBox);
            Row("Model (.obj)", objBox, objBtn);
            Row("Texture (.png)", pngBox, pngBtn);
            Row("Weight (kg)", massBox);
            Row("Scale", scaleBox);
            Row("Collider", colliderBox);
            Row("Download link", urlBox);
            grid.SetColumnSpan(urlBox, 2);

            var help = new Label
            {
                AutoSize = true, MaximumSize = new Size(470, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(0, 8, 0, 8),
                Text = "Download link (optional): where you'll upload the .goatie. Other players download it from there " +
                       "when you spawn it. GitHub, Thunderstore or catbox.moe only. " +
                       "No link = only people who installed it can see it.\n\n" +
                       "Max " + SpawnablePacks.MaxTris +
                       " triangles, texture up to 2048 px, pack up to 8 MB.",
            };

            var make = new Button { Text = "Make .goatie...", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            make.Click += (s, e) => MakeClicked();
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(make);
            buttons.Controls.Add(installBox);

            var outer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            outer.Controls.Add(grid);
            outer.Controls.Add(help);
            outer.Controls.Add(buttons);
            Controls.Add(outer);
            AcceptButton = make;
            CancelButton = cancel;
        }

        void Pick(TextBox box, string filter, string title)
        {
            using (var dlg = new OpenFileDialog { Filter = filter, Title = title ?? "Pick a file" })
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    box.Text = dlg.FileName;
                    if (box == objBox)
                    {
                        if (nameBox.Text.Length == 0) nameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
                        if (pngBox.Text.Length == 0)
                        {
                            string png = Path.ChangeExtension(dlg.FileName, ".png");
                            if (File.Exists(png)) pngBox.Text = png;
                        }
                    }
                }
        }

        void MakeClicked()
        {
            var info = new SpawnableInfo
            {
                name = nameBox.Text.Trim(),
                id = SpawnablePacks.MakeId(nameBox.Text),
                author = authorBox.Text.Trim(),
                version = versionBox.Text.Trim().Length > 0 ? versionBox.Text.Trim() : "1.0.0",
                url = urlBox.Text.Trim(),
                mass = (float)massBox.Value,
                scale = (float)scaleBox.Value,
                collider = (string)colliderBox.SelectedItem,
            };
            string problem = info.name.Length == 0 ? "Give it a name." : objBox.Text.Length == 0 ? "Pick a .obj model." : SpawnablePacks.CheckUrl(info.url);
            if (problem != null) { MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            using (var dlg = new SaveFileDialog { Filter = "Goatie spawnable (*.goatie)|*.goatie", FileName = info.id + ".goatie", Title = "Save the spawnable pack" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string hash = SpawnablePacks.Build(info, objBox.Text, pngBox.Text.Length > 0 ? pngBox.Text : null, dlg.FileName);
                    BuiltPath = dlg.FileName;
                    string upload = info.url.Length > 0
                        ? $"\n\nUpload it to:\n{info.url}"
                        : "";
                    MessageBox.Show(this, $"Saved {Path.GetFileName(dlg.FileName)}.{upload}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "Couldn't make the pack: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
