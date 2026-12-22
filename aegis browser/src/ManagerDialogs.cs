using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AegisBrowser
{
    public class HistoryDialog : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 23, 33);
        private static readonly Color Surface = Color.FromArgb(32, 36, 50);
        private static readonly Color Accent = Color.FromArgb(251, 84, 43);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);
        private static readonly Color Muted = Color.FromArgb(154, 163, 184);

        public event Action<string> OpenUrlRequested;

        public HistoryDialog(DataStore store)
        {
            Text = "History (Encrypted with DPAPI) — Aegis Browser";
            BackColor = Bg;
            ForeColor = TextCol;
            Size = new Size(640, 480);
            StartPosition = FormStartPosition.CenterParent;

            Panel top = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Bg, Padding = new Padding(12, 8, 12, 6) };
            TextBox txtSearch = new TextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };
            Button btnClear = new Button
            {
                Text = "Clear History",
                Dock = DockStyle.Right,
                Width = 105,
                BackColor = Color.FromArgb(127, 29, 29),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnClear.FlatAppearance.BorderSize = 0;
            top.Controls.Add(txtSearch);
            top.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Bg });
            top.Controls.Add(btnClear);

            ListView lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.None
            };
            lv.Columns.Add("Title", 250);
            lv.Columns.Add("URL", 260);
            lv.Columns.Add("Time", 100);

            Action<string> populate = filter =>
            {
                lv.Items.Clear();
                string f = (filter ?? "").Trim().ToLowerInvariant();
                foreach (HistoryItem h in store.History)
                {
                    if (f.Length > 0 &&
                        !(h.Title ?? "").ToLowerInvariant().Contains(f) &&
                        !(h.Url ?? "").ToLowerInvariant().Contains(f))
                        continue;

                    string timeStr = "";
                    DateTime dt;
                    if (DateTime.TryParse(h.TimestampUtc, out dt))
                        timeStr = dt.ToLocalTime().ToString("MM/dd HH:mm");

                    ListViewItem item = new ListViewItem(h.Title ?? "");
                    item.SubItems.Add(h.Url ?? "");
                    item.SubItems.Add(timeStr);
                    item.Tag = h.Url;
                    lv.Items.Add(item);
                }
            };

            txtSearch.TextChanged += (s, e) => populate(txtSearch.Text);
            btnClear.Click += (s, e) =>
            {
                if (MessageBox.Show("Clear all encrypted browsing history?", "Aegis History",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    store.ClearHistory();
                    populate(txtSearch.Text);
                }
            };
            lv.DoubleClick += (s, e) =>
            {
                if (lv.SelectedItems.Count > 0 && OpenUrlRequested != null)
                {
                    string url = lv.SelectedItems[0].Tag as string;
                    if (!string.IsNullOrEmpty(url))
                    {
                        OpenUrlRequested(url);
                        Close();
                    }
                }
            };

            Label tip = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                Text = "  Double-click an entry to open in a new tab · Stored locally with Windows DPAPI encryption",
                ForeColor = Muted,
                Font = new Font("Segoe UI", 8f),
                TextAlign = ContentAlignment.MiddleLeft
            };

            Controls.Add(lv);
            Controls.Add(top);
            Controls.Add(tip);
            populate("");
        }
    }

    public class BookmarksDialog : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 23, 33);
        private static readonly Color Surface = Color.FromArgb(32, 36, 50);
        private static readonly Color Accent = Color.FromArgb(251, 84, 43);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);

        public event Action<string> OpenUrlRequested;
        public event Action BookmarksChanged;

        public BookmarksDialog(DataStore store)
        {
            Text = "Bookmarks Manager — Aegis Browser";
            BackColor = Bg;
            ForeColor = TextCol;
            Size = new Size(560, 420);
            StartPosition = FormStartPosition.CenterParent;

            ListView lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.None
            };
            lv.Columns.Add("Title", 190);
            lv.Columns.Add("URL", 330);

            Action populate = () =>
            {
                lv.Items.Clear();
                foreach (BookmarkItem bm in store.Bookmarks)
                {
                    ListViewItem item = new ListViewItem(bm.Title ?? "");
                    item.SubItems.Add(bm.Url ?? "");
                    item.Tag = bm;
                    lv.Items.Add(item);
                }
            };

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Bg, Padding = new Padding(10, 8, 10, 8) };
            Button btnOpen = MakeBtn("Open", Accent, 90);
            btnOpen.Dock = DockStyle.Left;
            btnOpen.Click += (s, e) =>
            {
                if (lv.SelectedItems.Count > 0 && OpenUrlRequested != null)
                {
                    BookmarkItem bm = lv.SelectedItems[0].Tag as BookmarkItem;
                    if (bm != null) { OpenUrlRequested(bm.Url); Close(); }
                }
            };

            Button btnDel = MakeBtn("Delete", Color.FromArgb(127, 29, 29), 90);
            btnDel.Dock = DockStyle.Right;
            btnDel.Click += (s, e) =>
            {
                if (lv.SelectedItems.Count > 0)
                {
                    BookmarkItem bm = lv.SelectedItems[0].Tag as BookmarkItem;
                    if (bm != null)
                    {
                        store.Bookmarks.Remove(bm);
                        store.SaveBookmarks();
                        populate();
                        if (BookmarksChanged != null) BookmarksChanged();
                    }
                }
            };

            lv.DoubleClick += (s, e) => btnOpen.PerformClick();

            bottom.Controls.Add(btnOpen);
            bottom.Controls.Add(btnDel);

            Controls.Add(lv);
            Controls.Add(bottom);
            populate();
        }

        private Button MakeBtn(string text, Color bg, int w)
        {
            Button b = new Button
            {
                Text = text,
                Width = w,
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }
    }

    public class DownloadsDialog : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 23, 33);
        private static readonly Color Surface = Color.FromArgb(32, 36, 50);
        private static readonly Color Accent = Color.FromArgb(251, 84, 43);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);

        public DownloadsDialog(List<DownloadEntry> downloads)
        {
            Text = "Downloads — Aegis Browser";
            BackColor = Bg;
            ForeColor = TextCol;
            Size = new Size(620, 380);
            StartPosition = FormStartPosition.CenterParent;

            ListView lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BackColor = Surface,
                ForeColor = TextCol,
                BorderStyle = BorderStyle.None
            };
            lv.Columns.Add("File", 210);
            lv.Columns.Add("Status", 130);
            lv.Columns.Add("URL", 250);

            foreach (DownloadEntry d in downloads)
            {
                ListViewItem item = new ListViewItem(d.FileName ?? "");
                item.SubItems.Add(d.Status ?? "");
                item.SubItems.Add(d.Url ?? "");
                item.Tag = d;
                lv.Items.Add(item);
            }

            Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = Bg, Padding = new Padding(10, 7, 10, 7) };
            Button btnFolder = new Button
            {
                Text = "Open Downloads Folder",
                Width = 175,
                Dock = DockStyle.Left,
                BackColor = Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnFolder.FlatAppearance.BorderSize = 0;
            btnFolder.Click += (s, e) =>
            {
                string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (Directory.Exists(dl)) Process.Start("explorer.exe", dl);
            };
            bottom.Controls.Add(btnFolder);

            Controls.Add(lv);
            Controls.Add(bottom);
        }
    }

    public class SecurityPopup : Form
    {
        private static readonly Color Bg = Color.FromArgb(24, 27, 38);
        private static readonly Color Good = Color.FromArgb(52, 211, 153);
        private static readonly Color Warn = Color.FromArgb(251, 191, 36);
        private static readonly Color Bad = Color.FromArgb(248, 113, 113);
        private static readonly Color TextCol = Color.FromArgb(240, 243, 250);
        private static readonly Color Muted = Color.FromArgb(154, 163, 184);

        public SecurityPopup(string url, UrlRiskReport risk, bool siteIsolationOn)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Bg;
            ForeColor = TextCol;
            Size = new Size(300, 190);
            ShowInTaskbar = false;
            TopMost = true;
            Deactivate += (s, e) => Close();

            Panel border = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(55, 62, 85), Padding = new Padding(1) };
            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(14) };
            border.Controls.Add(body);
            Controls.Add(border);

            bool isHttps = (url ?? "").StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            bool isLocal = string.IsNullOrEmpty(url) || url == "aegis://newtab";
            string host = isLocal ? "Aegis Internal Page" : ShieldEngine.NormalizeHost(url);

            Color statusCol = isLocal ? Good : (risk != null && risk.IsSuspicious ? Bad : (isHttps ? Good : Warn));
            string statusTxt = isLocal ? "🛡 Local Aegis Page" :
                               (risk != null && risk.IsSuspicious ? "⚠ Suspicious / Phishing Risk" :
                               (isHttps ? "🔒 Secure HTTPS Connection" : "⚠ Insecure HTTP Connection"));

            body.Controls.Add(new Label
            {
                Text = statusTxt,
                Font = new Font("Segoe UI", 10.2f, FontStyle.Bold),
                ForeColor = statusCol,
                Location = new Point(12, 12),
                Size = new Size(274, 22)
            });
            body.Controls.Add(new Label
            {
                Text = host,
                Font = new Font("Segoe UI", 9f),
                ForeColor = TextCol,
                Location = new Point(12, 38),
                Size = new Size(274, 20),
                AutoEllipsis = true
            });
            string detail = (risk != null && risk.IsSuspicious)
                ? risk.Reason
                : (isHttps ? "Traffic to this site is encrypted via TLS (WebView2)." : "Connection is not encrypted. Avoid entering passwords.");
            body.Controls.Add(new Label
            {
                Text = detail,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = Muted,
                Location = new Point(12, 64),
                Size = new Size(274, 48)
            });
            body.Controls.Add(new Label
            {
                Text = "Site Isolation: " + (siteIsolationOn ? "ON (Strong)" : "OFF (Aggressive Low-RAM)") +
                       "\nLocal History/Session: DPAPI Encrypted",
                Font = new Font("Segoe UI", 8f),
                ForeColor = siteIsolationOn ? Good : Warn,
                Location = new Point(12, 122),
                Size = new Size(274, 36)
            });
        }
    }
}
