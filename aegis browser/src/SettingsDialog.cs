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
            Text = "Aegis Browser v2 Settings";
            BackColor = Bg;
            ForeColor = TextCol;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(480, 560);

            int y = 16;
            Controls.Add(new Label
            {
                Text = "Privacy, Security & Daily-Driver Settings",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Accent,
                Location = new Point(20, y),
                AutoSize = true
            });
            y += 36;

            Controls.Add(new Label { Text = "Search Engine:", Location = new Point(20, y + 4), AutoSize = true, ForeColor = Muted });
            ComboBox cboEngine = new ComboBox
            {
                Location = new Point(190, y),
                Size = new Size(250, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Surface,
                ForeColor = TextCol
            };
            cboEngine.Items.AddRange(new object[] { "Brave", "DuckDuckGo", "Startpage", "Qwant", "Google" });
            int idx = cboEngine.Items.IndexOf(store.Settings.SearchEngine ?? "Brave");
            cboEngine.SelectedIndex = idx >= 0 ? idx : 0;
            Controls.Add(cboEngine);
            y += 34;

            Controls.Add(new Label { Text = "Auto-Sleep After (min):", Location = new Point(20, y + 4), AutoSize = true, ForeColor = Muted });
            NumericUpDown numSleep = new NumericUpDown
            {
                Location = new Point(190, y),
                Size = new Size(80, 26),
                Minimum = 1,
                Maximum = 60,
                Value = Math.Max(1, Math.Min(60, store.Settings.AutoSleepMinutes)),
                BackColor = Surface,
                ForeColor = TextCol
            };
            Controls.Add(numSleep);
            y += 34;

            CheckBox chkPopups = MakeCheck("Block intrusive popups & redirect windows", store.Settings.BlockPopups, ref y);
            CheckBox chkDlGuard = MakeCheck("Warn before dangerous executable downloads (.exe/.ps1/.bat)", store.Settings.BlockDangerousDownloads, ref y);
            CheckBox chkPhish = MakeCheck("Phishing / punycode / subdomain spoof warnings", store.Settings.PhishingWarning, ref y);
            CheckBox chkRestore = MakeCheck("Restore previous session tabs on startup", store.Settings.RestoreSessionOnStartup, ref y);
            CheckBox chkClearExit = MakeCheck("Clear cookies, cache & history on exit", store.Settings.ClearDataOnExit, ref y);
            CheckBox chkAutoUpd = MakeCheck("Auto-update community ad/malware filter lists", store.Settings.AutoUpdateFilters, ref y);
            CheckBox chkAggr = MakeCheck("Aggressive Low-RAM (--process-per-site, lower isolation)", store.Settings.AggressiveLowRamMode, ref y);
            CheckBox chkBookmarks = MakeCheck("Show bookmarks bar", store.Settings.ShowBookmarksBar, ref y);

            y += 6;
            Controls.Add(new Label
            {
                Text = "Custom Blocked Domains (one per line):",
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
                Size = new Size(420, 92),
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Text = string.Join(Environment.NewLine, store.Settings.CustomBlockedDomains ?? new List<string>())
            };
            Controls.Add(txtCustom);
            y += 102;

            Controls.Add(new Label
            {
                Text = "Rules: " + engine.RuleCount.ToString("N0") + " · History/Session: DPAPI encrypted",
                Font = new Font("Segoe UI", 8f),
                ForeColor = Muted,
                Location = new Point(20, y),
                Size = new Size(420, 18),
                AutoEllipsis = true
            });
            y += 28;

            Button btnDefault = new Button
            {
                Text = "Default Apps...",
                Location = new Point(20, y),
                Size = new Size(120, 32),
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
                Text = "Cancel",
                Location = new Point(260, y),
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
                Text = "Save",
                Location = new Point(355, y),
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
                store.Settings.AutoSleepMinutes = (int)numSleep.Value;
                store.Settings.BlockPopups = chkPopups.Checked;
                store.Settings.BlockDangerousDownloads = chkDlGuard.Checked;
                store.Settings.PhishingWarning = chkPhish.Checked;
                store.Settings.RestoreSessionOnStartup = chkRestore.Checked;
                store.Settings.ClearDataOnExit = chkClearExit.Checked;
                store.Settings.AutoUpdateFilters = chkAutoUpd.Checked;
                store.Settings.AggressiveLowRamMode = chkAggr.Checked;
                store.Settings.ShowBookmarksBar = chkBookmarks.Checked;
                store.Settings.CustomBlockedDomains.Clear();
                foreach (string line in txtCustom.Lines)
                {
                    string clean = ShieldEngine.NormalizeHost(line);
                    if (clean.Length > 0) store.Settings.CustomBlockedDomains.Add(clean);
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
