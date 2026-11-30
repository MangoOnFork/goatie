using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace HornsModManager
{
    // Plain WinForms on purpose: standard controls, system font, nothing custom.
    public sealed class MainForm : Form
    {
        Modding mod;

        readonly Label pathLabel = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        readonly Button changeBtn = new Button { Text = "Change...", AutoSize = true };

        // Setup screen
        readonly Panel setupPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24) };
        readonly Label setupTitle = new Label { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13f, FontStyle.Bold) };
        readonly Label setupText = new Label { AutoSize = true, MaximumSize = new Size(520, 0) };
        readonly Button setupBtn = new Button { AutoSize = true, Padding = new Padding(10, 4, 10, 4) };

        // Dashboard
        readonly Panel dashPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, AllowDrop = true, MultiSelect = true };
        readonly Button addBtn = new Button { Text = "Add mod...", Width = 150 };
        readonly Button removeBtn = new Button { Text = "Remove", Width = 150 };
        readonly Button toggleBtn = new Button { Text = "Disable", Width = 150 };
        readonly Button folderBtn = new Button { Text = "Open mods folder", Width = 150 };
        readonly Button logBtn = new Button { Text = "Open log", Width = 150 };
        readonly Button refreshBtn = new Button { Text = "Refresh", Width = 150 };
        readonly Button launchBtn = new Button { Text = "Launch game", Width = 150 };
        readonly Button unsetupBtn = new Button { Text = "Turn off modding...", Width = 150 };
        // Spawnables tab
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly ListView spawnList = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, AllowDrop = true, MultiSelect = true };
        readonly Button spawnAddBtn = new Button { Text = "Add spawnable...", Width = 150 };
        readonly Button spawnRemoveBtn = new Button { Text = "Remove", Width = 150 };
        readonly Button spawnMakeBtn = new Button { Text = "Make a spawnable...", Width = 150 };
        readonly Button spawnFolderBtn = new Button { Text = "Open folder", Width = 150 };
        readonly ListView mountList = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, AllowDrop = true, MultiSelect = true };
        readonly Button mountAddBtn = new Button { Text = "Add mountain...", Width = 150 };
        readonly Button mountRemoveBtn = new Button { Text = "Remove", Width = 150, Enabled = false };
        readonly Button mountFolderBtn = new Button { Text = "Open folder", Width = 150 };
        readonly Button mountSdkBtn = new Button { Text = "Make your own...", Width = 150 };
        readonly StatusStrip status = new StatusStrip();
        readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

        readonly string forcedDir; // set only by the --shot dev check

        public MainForm(string forcedGameDir, int tab = 0) : this() { forcedDir = forcedGameDir; Shown += (s, e) => tabs.SelectedIndex = tab; }

        public MainForm()
        {
            Text = "Goatie Mod Manager";
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(720, 440);
            MinimumSize = new Size(560, 360);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Top bar: game folder
            var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 36, ColumnCount = 3, Padding = new Padding(8, 6, 8, 0) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.Controls.Add(new Label { Text = "Game folder:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            top.Controls.Add(pathLabel, 1, 0);
            top.Controls.Add(changeBtn, 2, 0);
            changeBtn.Click += (s, e) => Browse();

            // Setup screen
            var setupFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            setupFlow.Controls.Add(setupTitle);
            setupFlow.Controls.Add(new Label { Height = 8 });
            setupFlow.Controls.Add(setupText);
            setupFlow.Controls.Add(new Label { Height = 12 });
            setupFlow.Controls.Add(setupBtn);
            setupPanel.Controls.Add(setupFlow);
            setupBtn.Click += (s, e) => SetupClicked();

            // Dashboard
            list.Columns.Add("Mod", 240);
            list.Columns.Add("Status", 60);
            list.Columns.Add("Version", 100);
            list.Columns.Add("Size", 70, HorizontalAlignment.Right);
            // The Mod column takes whatever width is left, so there's never a sideways scrollbar.
            list.ClientSizeChanged += (s, e) => FitColumns();
            list.HandleCreated += (s, e) => FitColumns();
            list.SelectedIndexChanged += (s, e) => UpdateButtons();
            list.DoubleClick += (s, e) => ToggleSelected();
            list.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            list.DragDrop += (s, e) => AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

            var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 166, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8, 0, 0, 0), WrapContents = false };
            foreach (var b in new[] { addBtn, removeBtn, toggleBtn })
                side.Controls.Add(b);
            side.Controls.Add(new Label { Height = 10 });
            foreach (var b in new[] { folderBtn, logBtn, refreshBtn, launchBtn })
                side.Controls.Add(b);
            side.Controls.Add(new Label { Height = 10 });
            side.Controls.Add(unsetupBtn);

            var hint = new Label { Dock = DockStyle.Bottom, Height = 22, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText,
                                   Text = "Drag .dll / .zip mods in here. Double-click to turn one on/off." };
            var modsPage = new TabPage("Mods") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            modsPage.Controls.Add(list);
            modsPage.Controls.Add(side);
            modsPage.Controls.Add(hint);

            spawnList.Columns.Add("Spawnable", 200);
            spawnList.Columns.Add("Made by", 110);
            spawnList.Columns.Add("Version", 70);
            spawnList.Columns.Add("Download link", 90);
            spawnList.ClientSizeChanged += (s, e) => FitSpawnColumns();
            spawnList.HandleCreated += (s, e) => FitSpawnColumns();
            spawnList.SelectedIndexChanged += (s, e) => spawnRemoveBtn.Enabled = spawnList.SelectedItems.Cast<ListViewItem>().Any(i => i.Tag != null);
            spawnList.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            spawnList.DragDrop += (s, e) => AddSpawnables((string[])e.Data.GetData(DataFormats.FileDrop));
            spawnList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveSpawnables(); };
            var spawnSide = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 166, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8, 0, 0, 0), WrapContents = false };
            spawnSide.Controls.Add(spawnAddBtn);
            spawnSide.Controls.Add(spawnRemoveBtn);
            spawnSide.Controls.Add(new Label { Height = 10 });
            spawnSide.Controls.Add(spawnMakeBtn);
            spawnSide.Controls.Add(spawnFolderBtn);
            var spawnHint = new Label { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText,
                                        Text = "Spawn them from the MOD tab on your tablet (modded lobbies only). " +
                                               "Other players download them automatically." };
            var spawnPage = new TabPage("Spawnables") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            spawnPage.Controls.Add(spawnList);
            spawnPage.Controls.Add(spawnSide);
            spawnPage.Controls.Add(spawnHint);
            spawnAddBtn.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Title = "Add spawnables", Filter = "Goatie spawnables (*.goatie)|*.goatie", Multiselect = true })
                    if (dlg.ShowDialog(this) == DialogResult.OK) AddSpawnables(dlg.FileNames);
            };
            spawnRemoveBtn.Click += (s, e) => RemoveSpawnables();
            spawnMakeBtn.Click += (s, e) => MakeSpawnable();
            spawnFolderBtn.Click += (s, e) => OpenPath(mod.SpawnablesDir);
            tabs.TabPages.Add(modsPage);
            tabs.TabPages.Add(spawnPage);
            tabs.TabPages.Add(BuildMountainsPage());
            tabs.SelectedIndexChanged += (s, e) => RefreshTab();
            dashPanel.Controls.Add(tabs);

            addBtn.Click += (s, e) => AddClicked();
            removeBtn.Click += (s, e) => RemoveSelected();
            toggleBtn.Click += (s, e) => ToggleSelected();
            folderBtn.Click += (s, e) => OpenPath(mod.PluginsDir);
            logBtn.Click += (s, e) =>
            {
                if (File.Exists(mod.LogFile)) OpenPath(mod.LogFile);
                else Info("No log yet. Launch the game once first.");
            };
            refreshBtn.Click += (s, e) => RefreshAll();
            launchBtn.Click += (s, e) => Launch();
            unsetupBtn.Click += (s, e) => TurnOffModding();

            status.Items.Add(statusText);
            Controls.Add(setupPanel);
            Controls.Add(dashPanel);
            Controls.Add(top);
            Controls.Add(status);

            Load += (s, e) => FindGame();
            Shown += (s, e) => { if (forcedDir == null) CheckForUpdates(); };
            var ver = new ToolStripStatusLabel("v" + Updater.Current.ToString(3)) { IsLink = true, ToolTipText = "Check for updates" };
            ver.Click += (s, e) => CheckForUpdates(manual: true);
            status.Items.Add(ver);
            Activated += (s, e) => { if (mod != null && dashPanel.Visible) RefreshTab(); };
        }

        void FindGame()
        {
            if (forcedDir != null)
            {
                mod = GameLocator.IsGameFolder(forcedDir) ? new Modding(forcedDir) : null;
                pathLabel.Text = mod != null ? forcedDir : "(not found)";
                RefreshAll();
                return;
            }
            string saved = Settings.GameDir;
            string dir = GameLocator.IsGameFolder(saved) ? saved : GameLocator.Find();
            SetGame(dir);
            if (dir != null) SetStatus("Found HIGH HORNS automatically.");
        }

        void SetGame(string dir)
        {
            mod = dir != null ? new Modding(dir) : null;
            if (dir != null) Settings.GameDir = dir;
            pathLabel.Text = dir ?? "(not found)";
            RefreshAll();
        }

        void Browse()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Pick the HIGH HORNS game folder (the one with \"HIGH HORNS.exe\" in it).", ShowNewFolderButton = false })
            {
                if (mod != null) dlg.SelectedPath = mod.GameDir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!GameLocator.IsGameFolder(dlg.SelectedPath))
                {
                    Warn("That folder doesn't have \"HIGH HORNS.exe\" in it. Pick the game's install folder.\n\n" +
                         "Tip: in Steam, right-click HIGH HORNS > Manage > Browse local files.");
                    return;
                }
                SetGame(dlg.SelectedPath);
            }
        }

        void RefreshAll()
        {
            bool ready = mod != null && mod.IsSetUp;
            setupPanel.Visible = !ready;
            dashPanel.Visible = ready;
            changeBtn.Text = mod == null ? "Browse..." : "Change...";

            if (mod == null)
            {
                setupTitle.Text = "Couldn't find HIGH HORNS";
                setupText.Text = "The game wasn't found in any Steam library on this PC. If it's installed, click below and pick the game folder " +
                                 "(the one with \"HIGH HORNS.exe\" in it).\n\nIn Steam: right-click HIGH HORNS > Manage > Browse local files.";
                setupBtn.Text = "Browse for the game folder...";
            }
            else if (!ready)
            {
                setupTitle.Text = "Your game is not set up for modding";
                setupText.Text = (mod.IsPartial ? "Some modding files are there, but parts are missing. " : "") +
                                 "This installs BepInEx and Goatie Core into the game folder. " +
                                 "Your saves aren't touched, and you can turn it off again later.";
                setupBtn.Text = mod.IsPartial ? "Repair modding setup" : "Set up modding";
            }
            else
            {
                // Keep Goatie Core (GGM) installed and current. Silent unless something goes wrong.
                if (mod.CoreNeedsUpdate && !Modding.GameRunning())
                    Try("install Goatie Core", () => mod.InstallCore());
                RefreshList();
            }
        }

        void SetupClicked()
        {
            if (mod == null) { Browse(); return; }
            if (!CheckGameClosed()) return;
            if (Try("set up modding", () => mod.SetUp()))
            {
                RefreshAll();
                SetStatus("Done. There's a GGM tab on the TV in spawn now.");
            }
        }

        void TurnOffModding()
        {
            if (!CheckGameClosed()) return;
            var r = MessageBox.Show(this, "Turn off modding?\n\nThe game will run with no mods. Your mods and their settings stay in the BepInEx folder, " +
                                          "so setting it up again brings everything back.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            if (Try("turn off modding", () => mod.RemoveLoader()))
            {
                RefreshAll();
                SetStatus("Modding is off. The game runs unmodded.");
            }
        }

        void RefreshList()
        {
            var selected = list.SelectedItems.Cast<ListViewItem>().Select(i => ((ModEntry)i.Tag).Name).ToList();
            list.BeginUpdate();
            list.Items.Clear();
            try
            {
                foreach (var m in mod.ListMods())
                {
                    bool core = m.IsFolder && m.Name == Modding.CoreFolder;
                    var it = new ListViewItem(core ? "Goatie Core (GGM, needed by mods)" : m.Name) { Tag = m };
                    it.SubItems.Add(m.Enabled ? "On" : "Off");
                    it.SubItems.Add(m.Version);
                    it.SubItems.Add(SizeText(m.Size));
                    if (!m.Enabled) it.ForeColor = SystemColors.GrayText;
                    it.Selected = selected.Contains(m.Name);
                    list.Items.Add(it);
                }
            }
            catch (Exception e) { SetStatus("Couldn't read the mods folder: " + e.Message); }
            list.EndUpdate();
            UpdateButtons();
            int on = list.Items.Cast<ListViewItem>().Count(i => ((ModEntry)i.Tag).Enabled);
            if (string.IsNullOrEmpty(statusText.Text) || statusText.Text.StartsWith("Mods:"))
                SetStatus($"Mods: {list.Items.Count} installed, {on} on.");
        }

        void FitSpawnColumns()
        {
            int rest = spawnList.Columns[1].Width + spawnList.Columns[2].Width + spawnList.Columns[3].Width;
            spawnList.Columns[0].Width = Math.Max(120 * DeviceDpi / 96, spawnList.ClientSize.Width - rest - 2);
        }

        void RefreshTab()
        {
            if (tabs.SelectedIndex == 1) RefreshSpawnables();
            else if (tabs.SelectedIndex == 2) { if (MountainsReady) RefreshMountains(); }
            else RefreshList();
        }

        // ---- mountains ----

        // Custom mountains are "coming soon" for the first public release. Flip to true to turn the tab on.
        static readonly bool MountainsReady = false;

        TabPage BuildMountainsPage()
        {
            if (!MountainsReady)
            {
                var soon = new TabPage("Mountains") { Padding = new Padding(24), UseVisualStyleBackColor = true };
                var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                flow.Controls.Add(new Label { Text = "Custom mountains are coming soon", AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13f, FontStyle.Bold) });
                flow.Controls.Add(new Label { Height = 8 });
                flow.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(520, 0),
                    Text = "Soon you'll be able to swap one of the game's mountains for one someone made, for everyone in a modded lobby." });
                soon.Controls.Add(flow);
                return soon;
            }
            mountList.Columns.Add("Mountain", 170);
            mountList.Columns.Add("Replaces", 110);
            mountList.Columns.Add("Made by", 90);
            mountList.Columns.Add("Size", 70, HorizontalAlignment.Right);
            mountList.ClientSizeChanged += (s, e) => FitMountColumns();
            mountList.HandleCreated += (s, e) => FitMountColumns();
            mountList.SelectedIndexChanged += (s, e) => mountRemoveBtn.Enabled = mountList.SelectedItems.Count > 0;
            mountList.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            mountList.DragDrop += (s, e) => AddMountains((string[])e.Data.GetData(DataFormats.FileDrop));
            mountList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveMountains(); };
            var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 166, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8, 0, 0, 0), WrapContents = false };
            side.Controls.Add(mountAddBtn);
            side.Controls.Add(mountRemoveBtn);
            side.Controls.Add(new Label { Height = 10 });
            side.Controls.Add(mountFolderBtn);
            side.Controls.Add(mountSdkBtn);
            var hint = new Label { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText,
                                   Text = "Summon them from the GGM tab on the TV (Mountains), in a modded lobby. Everyone in the lobby gets it." };
            var page = new TabPage("Mountains") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            page.Controls.Add(mountList);
            page.Controls.Add(side);
            page.Controls.Add(hint);
            mountAddBtn.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Title = "Add mountains", Filter = "Goatie mountains (*.goatie)|*.goatie", Multiselect = true })
                    if (dlg.ShowDialog(this) == DialogResult.OK) AddMountains(dlg.FileNames);
            };
            mountRemoveBtn.Click += (s, e) => RemoveMountains();
            mountFolderBtn.Click += (s, e) => OpenPath(mod.MountainsDir);
            mountSdkBtn.Click += (s, e) => Info("Mountains are made in Unity 6000.2 with the Goatie Mountain SDK. " +
                "It's in the \"For mod makers\" folder that comes with this app.");
            return page;
        }

        void FitMountColumns()
        {
            int rest = mountList.Columns[1].Width + mountList.Columns[2].Width + mountList.Columns[3].Width;
            mountList.Columns[0].Width = Math.Max(120 * DeviceDpi / 96, mountList.ClientSize.Width - rest - 2);
        }

        void RefreshMountains()
        {
            if (mod == null) return;
            var broken = new System.Collections.Generic.List<string>();
            mountList.BeginUpdate();
            mountList.Items.Clear();
            foreach (var m in mod.ListMountains(broken))
            {
                var it = new ListViewItem(m.Name) { Tag = m, ToolTipText = $"id {m.Info.id}, Unity {m.Info.unity}" };
                it.SubItems.Add(m.SlotName);
                it.SubItems.Add(m.Info.author ?? "");
                it.SubItems.Add(SizeText(m.Size));
                mountList.Items.Add(it);
            }
            mountList.EndUpdate();
            mountRemoveBtn.Enabled = mountList.SelectedItems.Count > 0;
            SetStatus(broken.Count > 0 ? $"{mountList.Items.Count} mountains, {broken.Count} broken: {broken[0]}" : $"Mountains: {mountList.Items.Count} installed.");
        }

        void AddMountains(string[] files)
        {
            if (files == null || files.Length == 0) return;
            var added = files.Select(f => { string r = null; Try("add " + Path.GetFileName(f), () => r = mod.AddMountain(f)); return r; })
                             .Where(r => r != null).ToList();
            RefreshMountains();
            if (added.Count > 0) SetStatus("Added " + string.Join(", ", added) + ".");
        }

        void RemoveMountains()
        {
            var sel = mountList.SelectedItems.Cast<ListViewItem>().Select(i => (MountainEntry)i.Tag).ToArray();
            if (sel.Length == 0) return;
            var r = MessageBox.Show(this, $"Remove {string.Join(", ", sel.Select(m => m.Name))}?\n\n(goes to the Recycle Bin)", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            int n = sel.Count(m => Try("remove " + m.Name, () => mod.RemoveMountain(m)));
            RefreshMountains();
            SetStatus($"Removed {n} mountain{(n == 1 ? "" : "s")}.");
        }

        void RefreshSpawnables()
        {
            if (mod == null) return;
            var broken = new System.Collections.Generic.List<string>();
            spawnList.BeginUpdate();
            spawnList.Items.Clear();
            var builtIn = new ListViewItem("Cone Buddy (built in)") { ForeColor = SystemColors.GrayText, ToolTipText = "Comes with Goatie Core, everyone has it" };
            builtIn.SubItems.Add("Goatie Core");
            builtIn.SubItems.Add("");
            builtIn.SubItems.Add("not needed");
            spawnList.Items.Add(builtIn);
            foreach (var p in mod.ListSpawnables(broken))
            {
                var it = new ListViewItem(p.Name) { Tag = p, ToolTipText = $"id {p.Info.id}, {p.Triangles} triangles, hash {p.Hash}" };
                it.SubItems.Add(p.Info.author ?? "");
                it.SubItems.Add(p.Info.version ?? "");
                it.SubItems.Add(string.IsNullOrEmpty(p.Info.url) ? "none" : "yes");
                spawnList.Items.Add(it);
            }
            spawnList.EndUpdate();
            spawnRemoveBtn.Enabled = spawnList.SelectedItems.Cast<ListViewItem>().Any(i => i.Tag != null);
            SetStatus(broken.Count > 0 ? $"{spawnList.Items.Count} spawnables, {broken.Count} broken: {broken[0]}" : $"Spawnables: {spawnList.Items.Count} installed.");
        }

        void AddSpawnables(string[] files)
        {
            if (files == null || files.Length == 0) return;
            var added = files.Select(f => { string r = null; Try("add " + Path.GetFileName(f), () => r = mod.AddSpawnable(f)); return r; })
                             .Where(r => r != null).ToList();
            RefreshSpawnables();
            if (added.Count > 0) SetStatus("Added " + string.Join(", ", added) + ". In game: Trinkets > Reload Spawnables.");
        }

        void RemoveSpawnables()
        {
            var sel = spawnList.SelectedItems.Cast<ListViewItem>().Where(i => i.Tag != null).Select(i => (PackEntry)i.Tag).ToArray();
            if (sel.Length == 0) return;
            var r = MessageBox.Show(this, $"Remove {string.Join(", ", sel.Select(p => p.Name))}?\n\nThey go to the Recycle Bin.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            int n = sel.Count(p => Try("remove " + p.Name, () => mod.RemoveSpawnable(p)));
            RefreshSpawnables();
            SetStatus($"Removed {n} spawnable{(n == 1 ? "" : "s")} (in the Recycle Bin).");
        }

        void MakeSpawnable()
        {
            using (var f = new MakeSpawnableForm())
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.BuiltPath == null) return;
                if (f.Install) AddSpawnables(new[] { f.BuiltPath });
            }
        }

        void FitColumns()
        {
            int scale = DeviceDpi;
            int rest = list.Columns[1].Width + list.Columns[2].Width + list.Columns[3].Width;
            list.Columns[0].Width = Math.Max(120 * scale / 96, list.ClientSize.Width - rest - 2);
        }

        void UpdateButtons()
        {
            var sel = Selected();
            removeBtn.Enabled = sel.Length > 0;
            toggleBtn.Enabled = sel.Length > 0;
            toggleBtn.Text = sel.Length > 0 && sel.All(m => !m.Enabled) ? "Enable" : "Disable";
        }

        ModEntry[] Selected() => list.SelectedItems.Cast<ListViewItem>().Select(i => (ModEntry)i.Tag).ToArray();

        void AddClicked()
        {
            using (var dlg = new OpenFileDialog { Title = "Add mods", Filter = "BepInEx mods (*.dll;*.zip)|*.dll;*.zip|All files (*.*)|*.*", Multiselect = true })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) AddFiles(dlg.FileNames);
            }
        }

        void AddFiles(string[] files)
        {
            if (files == null || files.Length == 0 || !CheckGameClosed()) return;
            var added = files.Select(f => { string r = null; Try("add " + Path.GetFileName(f), () => r = mod.AddMod(f)); return r; })
                             .Where(r => r != null).ToList();
            RefreshList();
            if (added.Count > 0) SetStatus("Added " + string.Join(", ", added) + ".");
        }

        void RemoveSelected()
        {
            var sel = Selected();
            if (sel.Length == 0 || !CheckGameClosed()) return;
            string names = string.Join("\n", sel.Select(m => "  " + m.Name));
            var r = MessageBox.Show(this, $"Remove {(sel.Length == 1 ? "this mod" : sel.Length + " mods")}?\n\n{names}\n\n(goes to the Recycle Bin)",
                                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            if (sel.Any(m => m.IsFolder && m.Name == Modding.CoreFolder))
            {
                Warn("Goatie Core is needed by other mods, so it can't be removed. You can disable it, " +
                     "or use Turn off modding to remove everything.");
                return;
            }
            int n = sel.Count(m => Try("remove " + m.Name, () => mod.Remove(m)));
            RefreshList();
            SetStatus($"Removed {n} mod{(n == 1 ? "" : "s")} (in the Recycle Bin).");
        }

        void ToggleSelected()
        {
            var sel = Selected();
            if (sel.Length == 0 || !CheckGameClosed()) return;
            bool enable = sel.All(m => !m.Enabled);
            int n = sel.Count(m => Try((enable ? "enable " : "disable ") + m.Name, () => mod.SetEnabled(m, enable)));
            RefreshList();
            SetStatus($"{(enable ? "Turned on" : "Turned off")} {n} mod{(n == 1 ? "" : "s")}.");
        }

        void Launch()
        {
            try { Process.Start(new ProcessStartInfo("steam://rungameid/" + GameLocator.AppId) { UseShellExecute = true }); }
            catch
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(mod.GameDir, GameLocator.ExeName)) { UseShellExecute = true, WorkingDirectory = mod.GameDir }); }
                catch (Exception e) { Warn("Couldn't start the game: " + e.Message); }
            }
        }

        bool CheckGameClosed()
        {
            if (!Modding.GameRunning()) return true;
            Warn("HIGH HORNS is running. Close the game first, then try again.");
            return false;
        }

        bool Try(string what, Action a)
        {
            try
            {
                a();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                Warn($"Windows wouldn't let this app {what}.\n\nClose the app, right-click it, choose \"Run as administrator\", and try again.");
            }
            catch (IOException e)
            {
                Warn($"Couldn't {what}: {e.Message}\n\nIf the game is open, close it and try again.");
            }
            catch (Exception e)
            {
                Warn($"Couldn't {what}: {e.Message}");
            }
            return false;
        }

        static string SizeText(long b) => b >= 1 << 20 ? $"{b / (double)(1 << 20):0.0} MB" : $"{Math.Max(1, b / 1024)} KB";

        void OpenPath(string p)
        {
            try
            {
                if (!File.Exists(p)) Directory.CreateDirectory(p);
                Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            }
            catch (Exception e) { Warn("Couldn't open it: " + e.Message); }
        }

        async void CheckForUpdates(bool manual = false)
        {
            var r = await Updater.CheckAsync();
            if (!Updater.IsNewer(r))
            {
                if (manual) Info(r == null ? "Couldn't check for updates. You can look at " + Updater.ReleasesPage : "You're on the latest version.");
                return;
            }
            var answer = MessageBox.Show(this, $"Goatie Mod Manager {r.Tag} is out (you have v{Updater.Current.ToString(3)}).\n\nUpdate now? It restarts the app.",
                                         Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes) { SetStatus($"Update {r.Tag} available. Click the version number to get it."); return; }
            SetStatus("Downloading " + r.Tag + "...");
            UseWaitCursor = true;
            try { Updater.Install(r); }
            catch (Exception e) { UseWaitCursor = false; Warn("Couldn't update: " + e.Message); SetStatus(""); }
        }

        void SetStatus(string s) => statusText.Text = s;
        void Warn(string s) => MessageBox.Show(this, s, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        void Info(string s) => MessageBox.Show(this, s, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // Remembers the game folder in %APPDATA%\Goatie Mod Manager\gamedir.txt.
    static class Settings
    {
        static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Goatie Mod Manager", "gamedir.txt");

        public static string GameDir
        {
            get { try { return File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : null; } catch { return null; } }
            set
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.WriteAllText(FilePath, value ?? "");
                }
                catch { }
            }
        }
    }
}
