using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AegisBrowser
{
    public class CustomizeDialog : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 23, 33);
        private static readonly Color Surface = Color.FromArgb(32, 36, 50);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);
        private static readonly Color Muted = Color.FromArgb(154, 163, 184);

        private string _selectedAccentHex;
        private string _selectedWallpaperFile;
        private readonly DataStore _store;
        private readonly List<BookmarkItem> _shortcutsDraft;
        private Label _lblWallpaperStatus;
        private Panel _accentPreview;
        private ListView _lvShortcuts;

        public CustomizeDialog(DataStore store)
        {
            _store = store;
            _selectedAccentHex = string.IsNullOrWhiteSpace(store.Settings.AccentColorHex) ? "#FB542B" : store.Settings.AccentColorHex;
            _selectedWallpaperFile = store.Settings.WallpaperFileName ?? "";

            _shortcutsDraft = new List<BookmarkItem>();
            foreach (BookmarkItem item in store.Settings.NewTabShortcuts)
            {
                _shortcutsDraft.Add(new BookmarkItem { Title = item.Title, Url = item.Url });
            }

            Text = "Personalizza Aegis Browser";
            BackColor = Bg;
            ForeColor = TextCol;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(520, 720);

            int y = 14;
            Label title = new Label
            {
                Text = "🎨 Personalizza Tema, Sfondo e Nuova Scheda",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = ParseHex(_selectedAccentHex),
                Location = new Point(20, y),
                AutoSize = true
            };
            Controls.Add(title);
            y += 32;

            // --- Preset tema scuro ---
            Controls.Add(new Label
            {
                Text = "Tema interfaccia:",
                Location = new Point(20, y + 4),
                AutoSize = true,
                ForeColor = Muted
            });
            ComboBox cboTheme = new ComboBox
            {
                Location = new Point(150, y),
                Size = new Size(200, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Surface,
                ForeColor = TextCol
            };
            cboTheme.Items.AddRange(new object[] { "Midnight", "OLED Black", "Nord", "Graphite", "Purple Haze" });
            int tIdx = cboTheme.Items.IndexOf(store.Settings.ThemePreset ?? "Midnight");
            cboTheme.SelectedIndex = tIdx >= 0 ? tIdx : 0;
            Controls.Add(cboTheme);
            y += 34;

            // --- Colore accento ---
            Controls.Add(new Label
            {
                Text = "Colore accento interfaccia:",
                Location = new Point(20, y),
                AutoSize = true,
                ForeColor = Muted
            });
            y += 22;

            string[] presetHex = new[] { "#FB542B", "#8B5CF6", "#3B82F6", "#10B981", "#EF4444", "#06B6D4", "#EC4899", "#F59E0B" };
            int x = 20;
            for (int i = 0; i < presetHex.Length; i++)
            {
                string hex = presetHex[i];
                Button swatch = new Button
                {
                    Location = new Point(x, y),
                    Size = new Size(34, 28),
                    BackColor = ParseHex(hex),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Text = ""
                };
                swatch.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 102);
                swatch.FlatAppearance.BorderSize = 1;
                swatch.Click += (s, e) =>
                {
                    _selectedAccentHex = hex;
                    _accentPreview.BackColor = ParseHex(hex);
                    title.ForeColor = ParseHex(hex);
                };
                Controls.Add(swatch);
                x += 40;
            }

            Button btnCustomCol = MakeBtn("Altro...", x, y, 76, 28, Surface);
            btnCustomCol.Click += (s, e) =>
            {
                using (ColorDialog cd = new ColorDialog { Color = ParseHex(_selectedAccentHex) })
                {
                    if (cd.ShowDialog(this) == DialogResult.OK)
                    {
                        _selectedAccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", cd.Color.R, cd.Color.G, cd.Color.B);
                        _accentPreview.BackColor = cd.Color;
                        title.ForeColor = cd.Color;
                    }
                }
            };
            Controls.Add(btnCustomCol);

            _accentPreview = new Panel
            {
                Location = new Point(x + 84, y),
                Size = new Size(56, 28),
                BackColor = ParseHex(_selectedAccentHex)
            };
            Controls.Add(_accentPreview);
            y += 40;

            // --- Sfondo Nuova Scheda ---
            Controls.Add(new Label
            {
                Text = "Sfondo Nuova Scheda (JPG / PNG / WEBP):",
                Location = new Point(20, y),
                AutoSize = true,
                ForeColor = Muted
            });
            y += 22;

            Button btnChooseBg = MakeBtn("📁 Scegli immagine...", 20, y, 160, 30, Surface);
            btnChooseBg.Click += OnChooseWallpaper;
            Controls.Add(btnChooseBg);

            Button btnRemoveBg = MakeBtn("🗑 Rimuovi sfondo", 190, y, 140, 30, Color.FromArgb(88, 28, 28));
            btnRemoveBg.Click += (s, e) =>
            {
                _selectedWallpaperFile = "";
                UpdateWallpaperLabel();
            };
            Controls.Add(btnRemoveBg);
            y += 36;

            _lblWallpaperStatus = new Label
            {
                Location = new Point(20, y),
                Size = new Size(460, 18),
                ForeColor = Muted,
                Font = new Font("Segoe UI", 8.2f),
                AutoEllipsis = true
            };
            UpdateWallpaperLabel();
            Controls.Add(_lblWallpaperStatus);
            y += 22;

            Label lblDim = new Label
            {
                Text = "Oscuramento sfondo: " + store.Settings.WallpaperDimPercent + "%",
                Location = new Point(20, y + 4),
                AutoSize = true,
                ForeColor = Muted
            };
            Controls.Add(lblDim);
            TrackBar tbDim = new TrackBar
            {
                Location = new Point(190, y - 2),
                Size = new Size(280, 30),
                Minimum = 0,
                Maximum = 85,
                TickFrequency = 15,
                Value = Math.Max(0, Math.Min(85, store.Settings.WallpaperDimPercent)),
                BackColor = Bg
            };
            tbDim.Scroll += (s, e) => lblDim.Text = "Oscuramento sfondo: " + tbDim.Value + "%";
            Controls.Add(tbDim);
            y += 34;

            // --- Visibilità elementi ---
            Controls.Add(new Label
            {
                Text = "Elementi visibili:",
                Location = new Point(20, y),
                AutoSize = true,
                ForeColor = Muted
            });
            y += 22;

            CheckBox chkClock = MakeCheck("Mostra orologio e data nella Nuova Scheda", store.Settings.ShowNewTabClock, 20, y); y += 24;
            CheckBox chkStats = MakeCheck("Mostra statistiche AdBlock e RAM nella Nuova Scheda", store.Settings.ShowNewTabStats, 20, y); y += 24;
            CheckBox chkShortcuts = MakeCheck("Mostra scorciatoie siti nella Nuova Scheda", store.Settings.ShowNewTabShortcuts, 20, y); y += 24;
            CheckBox chkBmBar = MakeCheck("Mostra barra dei preferiti", store.Settings.ShowBookmarksBar, 20, y); y += 24;
            CheckBox chkStatus = MakeCheck("Mostra barra di stato in basso", store.Settings.ShowStatusBar, 20, y); y += 24;
            CheckBox chkAutoDark = MakeCheck("Modalità scura automatica sui siti chiari (sperimentale)", store.Settings.AutoDarkMode, 20, y); y += 28;

            // --- Gestione scorciatoie ---
            Controls.Add(new Label
            {
                Text = "Scorciatoie Nuova Scheda (siti preferiti):",
                Location = new Point(20, y),
                AutoSize = true,
                ForeColor = Muted
            });
            y += 22;

            _lvShortcuts = new ListView
            {
                Location = new Point(20, y),
                Size = new Size(460, 150),
                View = View.Details,
                FullRowSelect = true,
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lvShortcuts.Columns.Add("Nome", 150);
            _lvShortcuts.Columns.Add("URL", 285);
            Controls.Add(_lvShortcuts);
            RefreshShortcutsList();
            y += 158;

            Button btnAddSc = MakeBtn("+ Aggiungi", 20, y, 95, 28, Surface);
            btnAddSc.Click += (s, e) => EditOrAddShortcut(null);
            Controls.Add(btnAddSc);

            Button btnEditSc = MakeBtn("✎ Modifica", 122, y, 95, 28, Surface);
            btnEditSc.Click += (s, e) =>
            {
                if (_lvShortcuts.SelectedItems.Count > 0)
                    EditOrAddShortcut(_lvShortcuts.SelectedItems[0].Tag as BookmarkItem);
            };
            Controls.Add(btnEditSc);

            Button btnDelSc = MakeBtn("− Rimuovi", 224, y, 95, 28, Color.FromArgb(88, 28, 28));
            btnDelSc.Click += (s, e) =>
            {
                if (_lvShortcuts.SelectedItems.Count > 0)
                {
                    BookmarkItem target = _lvShortcuts.SelectedItems[0].Tag as BookmarkItem;
                    if (target != null)
                    {
                        _shortcutsDraft.Remove(target);
                        RefreshShortcutsList();
                    }
                }
            };
            Controls.Add(btnDelSc);
            y += 42;

            Button btnCancel = MakeBtn("Annulla", 296, y, 88, 34, Surface);
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            Button btnSave = MakeBtn("Salva", 392, y, 88, 34, ParseHex(_selectedAccentHex));
            btnSave.Font = new Font("Segoe UI", 9.2f, FontStyle.Bold);
            btnSave.Click += (s, e) =>
            {
                store.Settings.ThemePreset = cboTheme.SelectedItem != null ? cboTheme.SelectedItem.ToString() : "Midnight";
                store.Settings.AccentColorHex = _selectedAccentHex;
                store.Settings.WallpaperFileName = _selectedWallpaperFile;
                store.Settings.WallpaperDimPercent = tbDim.Value;
                store.Settings.ShowNewTabClock = chkClock.Checked;
                store.Settings.ShowNewTabStats = chkStats.Checked;
                store.Settings.ShowNewTabShortcuts = chkShortcuts.Checked;
                store.Settings.ShowBookmarksBar = chkBmBar.Checked;
                store.Settings.ShowStatusBar = chkStatus.Checked;
                store.Settings.AutoDarkMode = chkAutoDark.Checked;
                store.Settings.NewTabShortcuts = _shortcutsDraft;
                store.SaveSettings();
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnSave);
        }

        private void OnChooseWallpaper(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Seleziona immagine di sfondo";
                ofd.Filter = "Immagini (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp|Tutti i file (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    string wallDir = Path.Combine(_store.DataDirectory, "wallpapers");
                    Directory.CreateDirectory(wallDir);
                    string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
                    if (string.IsNullOrEmpty(ext)) ext = ".jpg";
                    string destName = "wallpaper_" + DateTime.UtcNow.Ticks + ext;
                    string destPath = Path.Combine(wallDir, destName);
                    File.Copy(ofd.FileName, destPath, true);
                    _selectedWallpaperFile = destName;
                    UpdateWallpaperLabel();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Impossibile caricare l'immagine: " + ex.Message, "Errore", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void UpdateWallpaperLabel()
        {
            if (string.IsNullOrEmpty(_selectedWallpaperFile))
                _lblWallpaperStatus.Text = "Sfondo attuale: gradiente scuro predefinito";
            else
                _lblWallpaperStatus.Text = "Sfondo selezionato: " + _selectedWallpaperFile;
        }

        private void RefreshShortcutsList()
        {
            _lvShortcuts.Items.Clear();
            foreach (BookmarkItem item in _shortcutsDraft)
            {
                ListViewItem lvi = new ListViewItem(item.Title ?? "");
                lvi.SubItems.Add(item.Url ?? "");
                lvi.Tag = item;
                _lvShortcuts.Items.Add(lvi);
            }
        }

        private void EditOrAddShortcut(BookmarkItem existing)
        {
            Form dlg = new Form
            {
                Text = existing == null ? "Aggiungi scorciatoia" : "Modifica scorciatoia",
                BackColor = Bg,
                ForeColor = TextCol,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                Size = new Size(380, 200)
            };

            dlg.Controls.Add(new Label { Text = "Nome:", Location = new Point(16, 20), AutoSize = true, ForeColor = Muted });
            TextBox txtName = new TextBox
            {
                Location = new Point(80, 17),
                Size = new Size(268, 24),
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Text = existing != null ? (existing.Title ?? "") : ""
            };
            dlg.Controls.Add(txtName);

            dlg.Controls.Add(new Label { Text = "URL:", Location = new Point(16, 60), AutoSize = true, ForeColor = Muted });
            TextBox txtUrl = new TextBox
            {
                Location = new Point(80, 57),
                Size = new Size(268, 24),
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Text = existing != null ? (existing.Url ?? "") : "https://"
            };
            dlg.Controls.Add(txtUrl);

            Button btnOk = MakeBtn("OK", 180, 108, 80, 30, ParseHex(_selectedAccentHex));
            btnOk.Click += (s, e) =>
            {
                string n = txtName.Text.Trim();
                string u = txtUrl.Text.Trim();
                if (n.Length == 0 || u.Length == 0) return;
                if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    u = "https://" + u;

                if (existing == null)
                    _shortcutsDraft.Add(new BookmarkItem { Title = n, Url = u });
                else
                {
                    existing.Title = n;
                    existing.Url = u;
                }
                RefreshShortcutsList();
                dlg.Close();
            };
            dlg.Controls.Add(btnOk);

            Button btnNo = MakeBtn("Annulla", 268, 108, 80, 30, Surface);
            btnNo.Click += (s, e) => dlg.Close();
            dlg.Controls.Add(btnNo);

            dlg.ShowDialog(this);
        }

        private CheckBox MakeCheck(string text, bool isChecked, int x, int y)
        {
            CheckBox cb = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Location = new Point(x, y),
                Size = new Size(460, 22),
                ForeColor = TextCol
            };
            Controls.Add(cb);
            return cb;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.6f),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        public static Color ParseHex(string hex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                    return ColorTranslator.FromHtml(hex.Trim());
            }
            catch { }
            return Color.FromArgb(251, 84, 43);
        }
    }
}
