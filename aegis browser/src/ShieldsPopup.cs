using System;
using System.Drawing;
using System.Windows.Forms;

namespace AegisBrowser
{
    public class ShieldsPopup : Form
    {
        private static readonly Color Bg = Color.FromArgb(24, 27, 38);
        private static readonly Color Card = Color.FromArgb(34, 38, 54);
        private static readonly Color Accent = Color.FromArgb(251, 84, 43);
        private static readonly Color Good = Color.FromArgb(52, 211, 153);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);
        private static readonly Color Muted = Color.FromArgb(154, 163, 184);

        public event Action SettingsChanged;
        public event Action SleepTabsRequested;
        public event Action ClearDataRequested;
        public event Action OpenSettingsRequested;
        public event Action UpdateFiltersRequested;

        public ShieldsPopup(
            string currentHost,
            int tabBlockedCount,
            DataStore store,
            ShieldEngine engine,
            long ramMb)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Bg;
            ForeColor = TextCol;
            Size = new Size(320, 560);
            ShowInTaskbar = false;
            TopMost = true;

            Deactivate += (s, e) => Close();

            Panel border = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(55, 62, 85), Padding = new Padding(1) };
            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(14) };
            border.Controls.Add(body);
            Controls.Add(border);

            int y = 12;
            body.Controls.Add(new Label
            {
                Text = "🛡 Scudi Aegis v2",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Accent,
                Location = new Point(14, y),
                AutoSize = true
            });
            body.Controls.Add(new Label
            {
                Text = ramMb + " MB RAM",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Good,
                Location = new Point(222, y + 5),
                AutoSize = true
            });
            y += 30;

            string displayHost = string.IsNullOrEmpty(currentHost) ? "New Tab / Local" : currentHost;
            body.Controls.Add(new Label
            {
                Text = displayHost,
                Font = new Font("Segoe UI", 9f),
                ForeColor = Muted,
                Location = new Point(14, y),
                Size = new Size(290, 18),
                AutoEllipsis = true
            });
            y += 24;

            Panel statsCard = new Panel
            {
                Location = new Point(14, y),
                Size = new Size(290, 62),
                BackColor = Card
            };
            statsCard.Controls.Add(new Label
            {
                Text = tabBlockedCount.ToString("N0"),
                Font = new Font("Segoe UI", 20f, FontStyle.Bold),
                ForeColor = Accent,
                Location = new Point(12, 8),
                AutoSize = true
            });
            statsCard.Controls.Add(new Label
            {
                Text = "Bloccati qui (" + store.Stats.TotalBlocked.ToString("N0") + " totali)\n" +
                       engine.RuleCount.ToString("N0") + " regole scudo attive",
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = Muted,
                Location = new Point(78, 14),
                Size = new Size(202, 36)
            });
            body.Controls.Add(statsCard);
            y += 74;

            bool isWhitelisted = !string.IsNullOrEmpty(currentHost) && engine.IsHostWhitelisted(currentHost);
            CheckBox chkSite = MakeToggle("Scudi ATTIVI per questo sito", !isWhitelisted, 14, y);
            chkSite.Enabled = !string.IsNullOrEmpty(currentHost);
            chkSite.CheckedChanged += (s, e) =>
            {
                engine.SetHostWhitelisted(currentHost, !chkSite.Checked, store.Settings);
                store.SaveSettings();
                if (SettingsChanged != null) SettingsChanged();
            };
            body.Controls.Add(chkSite);
            y += 26;

            CheckBox chkGlobal = MakeToggle("Blocco globale annunci e tracker", store.Settings.ShieldsEnabled, 14, y);
            chkGlobal.CheckedChanged += (s, e) => { store.Settings.ShieldsEnabled = chkGlobal.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkGlobal);
            y += 25;

            CheckBox chkHttps = MakeToggle("Forza HTTPS automatico", store.Settings.HttpsUpgrade, 14, y);
            chkHttps.CheckedChanged += (s, e) => { store.Settings.HttpsUpgrade = chkHttps.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkHttps);
            y += 25;

            CheckBox chkFp = MakeToggle("Anti-Fingerprint, WebGL Mask e GPC", store.Settings.AntiFingerprint, 14, y);
            chkFp.CheckedChanged += (s, e) => { store.Settings.AntiFingerprint = chkFp.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkFp);
            y += 25;

            CheckBox chkCosmetic = MakeToggle("Nascondi spazi pubblicitari", store.Settings.CosmeticFiltering, 14, y);
            chkCosmetic.CheckedChanged += (s, e) => { store.Settings.CosmeticFiltering = chkCosmetic.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkCosmetic);
            y += 24;

            CheckBox chkCookie = MakeToggle("Nascondi banner cookie", store.Settings.BlockCookieBanners, 14, y);
            chkCookie.CheckedChanged += (s, e) => { store.Settings.BlockCookieBanners = chkCookie.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkCookie);
            y += 24;

            CheckBox chkYt = MakeToggle("Blocco pubblicità YouTube", store.Settings.BlockYouTubeAds, 14, y);
            chkYt.CheckedChanged += (s, e) => { store.Settings.BlockYouTubeAds = chkYt.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkYt);
            y += 24;

            CheckBox chkAggr = MakeToggle("Modalità AdBlock aggressiva", store.Settings.AggressiveAdBlock, 14, y);
            chkAggr.CheckedChanged += (s, e) => { store.Settings.AggressiveAdBlock = chkAggr.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkAggr);
            y += 24;

            CheckBox chkDark = MakeToggle("Modalità scura automatica siti", store.Settings.AutoDarkMode, 14, y);
            chkDark.CheckedChanged += (s, e) => { store.Settings.AutoDarkMode = chkDark.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkDark);
            y += 24;

            CheckBox chkParams = MakeToggle("Rimuovi parametri di tracciamento URL", store.Settings.StripTrackingParams, 14, y);
            chkParams.CheckedChanged += (s, e) => { store.Settings.StripTrackingParams = chkParams.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkParams);
            y += 25;

            CheckBox chkRef = MakeToggle("Proteggi Referer cross-origin", store.Settings.StripCrossOriginReferer, 14, y);
            chkRef.CheckedChanged += (s, e) => { store.Settings.StripCrossOriginReferer = chkRef.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkRef);
            y += 25;

            CheckBox chkSleep = MakeToggle("Sospendi schede inattive (" + store.Settings.AutoSleepMinutes + " min)", store.Settings.AutoSleepTabs, 14, y);
            chkSleep.CheckedChanged += (s, e) => { store.Settings.AutoSleepTabs = chkSleep.Checked; store.SaveSettings(); if (SettingsChanged != null) SettingsChanged(); };
            body.Controls.Add(chkSleep);
            y += 32;

            Button btnUpdate = MakeButton("🔄 Aggiorna liste filtri (Online)", 14, y, 290, 30, Color.FromArgb(30, 64, 175));
            btnUpdate.Click += (s, e) => { Close(); if (UpdateFiltersRequested != null) UpdateFiltersRequested(); };
            body.Controls.Add(btnUpdate);
            y += 36;

            Button btnSleep = MakeButton("💤 Sospendi schede inattive ora", 14, y, 290, 30, Color.FromArgb(46, 53, 76));
            btnSleep.Click += (s, e) => { Close(); if (SleepTabsRequested != null) SleepTabsRequested(); };
            body.Controls.Add(btnSleep);
            y += 36;

            Button btnClear = MakeButton("🧹 Pulisci tutti i dati", 14, y, 141, 30, Color.FromArgb(127, 29, 29));
            btnClear.Click += (s, e) => { Close(); if (ClearDataRequested != null) ClearDataRequested(); };
            body.Controls.Add(btnClear);

            Button btnSettings = MakeButton("⚙ Impostazioni", 163, y, 141, 30, Color.FromArgb(46, 53, 76));
            btnSettings.Click += (s, e) => { Close(); if (OpenSettingsRequested != null) OpenSettingsRequested(); };
            body.Controls.Add(btnSettings);
        }

        private CheckBox MakeToggle(string text, bool isChecked, int x, int y)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                ForeColor = TextCol,
                BackColor = Bg,
                Font = new Font("Segoe UI", 8.6f),
                Location = new Point(x, y),
                Size = new Size(290, 22),
                FlatStyle = FlatStyle.Flat
            };
        }

        private Button MakeButton(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }
    }
}
