using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AegisBrowser
{
    public class SettingsDialog : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 23, 33);
        private static readonly Color Surface = Color.FromArgb(32, 36, 50);
        private static readonly Color Accent = Color.FromArgb(251, 84, 43);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);
        private static readonly Color Muted = Color.FromArgb(154, 163, 184);

        public SettingsDialog(DataStore store, ShieldEngine engine, string builtInBlocklistPath)
        {
            Text = "Impostazioni Aegis Browser v2";
            BackColor = Bg;
            ForeColor = TextCol;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(500, 725);

            int y = 14;
            Controls.Add(new Label
            {
                Text = "Privacy, AdBlock, RAM & Personalizzazione",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Accent,
                Location = new Point(20, y),
                AutoSize = true
            });
            y += 32;

            Controls.Add(new Label { Text = "Motore di ricerca:", Location = new Point(20, y + 4), AutoSize = true, ForeColor = Muted });
            ComboBox cboEngine = new ComboBox
            {
                Location = new Point(200, y),
                Size = new Size(260, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Surface,
                ForeColor = TextCol
            };
            cboEngine.Items.AddRange(new object[] { "Brave", "DuckDuckGo", "Startpage", "Qwant", "Google" });
            int idx = cboEngine.Items.IndexOf(store.Settings.SearchEngine ?? "Brave");
            cboEngine.SelectedIndex = idx >= 0 ? idx : 0;
            Controls.Add(cboEngine);
            y += 32;

            Controls.Add(new Label { Text = "Pagina Home:", Location = new Point(20, y + 4), AutoSize = true, ForeColor = Muted });
            TextBox txtHome = new TextBox
            {
                Location = new Point(200, y),
                Size = new Size(260, 24),
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Text = string.IsNullOrWhiteSpace(store.Settings.HomePageUrl) ? "aegis://newtab" : store.Settings.HomePageUrl
            };
            Controls.Add(txtHome);
            y += 32;

            Controls.Add(new Label { Text = "Sospendi schede dopo (min):", Location = new Point(20, y + 4), AutoSize = true, ForeColor = Muted });
            NumericUpDown numSleep = new NumericUpDown
            {
                Location = new Point(200, y),
                Size = new Size(80, 26),
                Minimum = 1,
                Maximum = 120,
                Value = Math.Max(1, Math.Min(120, store.Settings.AutoSleepMinutes)),
                BackColor = Surface,
                ForeColor = TextCol
            };
            Controls.Add(numSleep);
            y += 32;

            CheckBox chkSleepNew = MakeCheck("Sospendi anche le Nuove Schede inattive (meno RAM)", store.Settings.SleepNewTabs, ref y);
            CheckBox chkAggr = MakeCheck("Ultra-Low RAM (--process-per-site, meno isolamento)", store.Settings.AggressiveLowRamMode, ref y);
            CheckBox chkYtAds = MakeCheck("Blocco pubblicità integrato per YouTube", store.Settings.BlockYouTubeAds, ref y);
            CheckBox chkCookies = MakeCheck("Nascondi banner cookie e consensi", store.Settings.BlockCookieBanners, ref y);
            CheckBox chkHeur = MakeCheck("Euristiche anti-tracker per sottodomini di terze parti", store.Settings.BlockTrackerHeuristics, ref y);
            CheckBox chkAdAggr = MakeCheck("AdBlock aggressivo (blocca più path pubblicitari/RTB)", store.Settings.AggressiveAdBlock, ref y);
            CheckBox chkGpc = MakeCheck("Invia header Sec-GPC: 1 e DNT: 1 alle richieste HTTP", store.Settings.SendGpcDntHeaders, ref y);
            CheckBox chkPopups = MakeCheck("Blocca popup intrusivi e finestre di redirect", store.Settings.BlockPopups, ref y);
            CheckBox chkDlGuard = MakeCheck("Avvisa prima di download pericolosi (.exe/.ps1/.bat)", store.Settings.BlockDangerousDownloads, ref y);
            CheckBox chkPhish = MakeCheck("Avvisi phishing / punycode / sottodomini falsi", store.Settings.PhishingWarning, ref y);
            CheckBox chkRestore = MakeCheck("Ripristina le schede precedenti all'avvio", store.Settings.RestoreSessionOnStartup, ref y);
            CheckBox chkClearExit = MakeCheck("Cancella cookie, cache e cronologia alla chiusura", store.Settings.ClearDataOnExit, ref y);
            CheckBox chkAutoUpd = MakeCheck("Aggiorna automaticamente liste filtri online", store.Settings.AutoUpdateFilters, ref y);
            CheckBox chkBookmarks = MakeCheck("Mostra barra dei preferiti", store.Settings.ShowBookmarksBar, ref y);
            CheckBox chkStatus = MakeCheck("Mostra barra di stato in basso", store.Settings.ShowStatusBar, ref y);

            y += 6;
            Controls.Add(new Label
            {
                Text = "Regole personalizzate (domini, ||dominio^$third-party, ||dominio^/path):",
                Location = new Point(20, y),
                AutoSize = true,
                ForeColor = Muted
            });
            y += 20;

            TextBox txtCustom = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(20, y),
                Size = new Size(440, 88),
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Text = string.Join(Environment.NewLine, store.Settings.CustomBlockedDomains ?? new List<string>())
            };
            Controls.Add(txtCustom);
            y += 96;

            Controls.Add(new Label
            {
                Text = "Regole attive: " + engine.RuleCount.ToString("N0") + " · Cronologia/Sessione: cifratura DPAPI",
                Font = new Font("Segoe UI", 8f),
                ForeColor = Muted,
                Location = new Point(20, y),
                Size = new Size(440, 18),
                AutoEllipsis = true
            });
            y += 26;

            Button btnDefault = new Button
            {
                Text = "App predefinite...",
                Location = new Point(20, y),
                Size = new Size(130, 32),
                BackColor = Surface,
                ForeColor = TextCol,
                FlatStyle = FlatStyle.Flat
            };
            btnDefault.FlatAppearance.BorderSize = 0;
            btnDefault.Click += (s, e) =>
            {
                try { Process.Start("ms-settings:defaultapps"); } catch { }
            };
            Controls.Add(btnDefault);

            Button btnCancel = new Button
            {
                Text = "Annulla",
                Location = new Point(280, y),
                Size = new Size(85, 32),
                BackColor = Surface,
                ForeColor = TextCol,
                FlatStyle = FlatStyle.Flat
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            Button btnSave = new Button
            {
                Text = "Salva",
                Location = new Point(375, y),
                Size = new Size(85, 32),
                BackColor = Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) =>
            {
                store.Settings.SearchEngine = cboEngine.SelectedItem.ToString();
                store.Settings.HomePageUrl = string.IsNullOrWhiteSpace(txtHome.Text) ? "aegis://newtab" : txtHome.Text.Trim();
                store.Settings.AutoSleepMinutes = (int)numSleep.Value;
                store.Settings.SleepNewTabs = chkSleepNew.Checked;
                store.Settings.AggressiveLowRamMode = chkAggr.Checked;
                store.Settings.BlockYouTubeAds = chkYtAds.Checked;
                store.Settings.BlockCookieBanners = chkCookies.Checked;
                store.Settings.BlockTrackerHeuristics = chkHeur.Checked;
                store.Settings.AggressiveAdBlock = chkAdAggr.Checked;
                store.Settings.SendGpcDntHeaders = chkGpc.Checked;
                store.Settings.BlockPopups = chkPopups.Checked;
                store.Settings.BlockDangerousDownloads = chkDlGuard.Checked;
                store.Settings.PhishingWarning = chkPhish.Checked;
                store.Settings.RestoreSessionOnStartup = chkRestore.Checked;
                store.Settings.ClearDataOnExit = chkClearExit.Checked;
                store.Settings.AutoUpdateFilters = chkAutoUpd.Checked;
                store.Settings.ShowBookmarksBar = chkBookmarks.Checked;
                store.Settings.ShowStatusBar = chkStatus.Checked;
                store.Settings.CustomBlockedDomains.Clear();
                foreach (string line in txtCustom.Lines)
                {
                    string raw = (line ?? "").Trim();
                    if (raw.Length == 0 || raw.StartsWith("#") || raw.StartsWith("!")) continue;
                    // Preserve ABP rules (||domain^$third-party or ||domain^/path)
                    if (raw.StartsWith("||"))
                    {
                        store.Settings.CustomBlockedDomains.Add(raw);
                    }
                    else
                    {
                        string clean = ShieldEngine.NormalizeHost(raw);
                        if (clean.Length > 0) store.Settings.CustomBlockedDomains.Add(clean);
                    }
                }
                store.SaveSettings();
                engine.Reload(builtInBlocklistPath, store.RemoteBlocklistPath, store.Settings);
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnSave);
        }

        private CheckBox MakeCheck(string text, bool isChecked, ref int y)
        {
            CheckBox cb = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Location = new Point(20, y),
                Size = new Size(425, 22)
            };
            Controls.Add(cb);
            y += 24;
            return cb;
        }
    }
}
