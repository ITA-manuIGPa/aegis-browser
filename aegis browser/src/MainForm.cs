using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AegisBrowser
{
    public class BrowserTab
    {
        public string Id { get; private set; }
        public string Title { get; set; }
        public string Url { get; set; }
        public bool IsNewTab { get; set; }
        public bool IsSleeping { get; set; }
        public bool IsLoading { get; set; }
        public bool IsInitialized { get; set; }
        public int BlockedCount { get; set; }
        public DateTime LastActiveUtc { get; set; }
        public WebView2 WebView { get; set; }
        public Panel TabHeaderPanel { get; set; }
        public Label TabTitleLabel { get; set; }
        public Label TabCloseLabel { get; set; }
        public Panel AccentBar { get; set; }

        public BrowserTab()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "New Tab";
            Url = "aegis://newtab";
            IsNewTab = true;
            LastActiveUtc = DateTime.UtcNow;
        }
    }

    public class MainForm : Form
    {
        // Dynamic dark theme palette (updated by ThemePreset)
        private static Color ColBgDark = Color.FromArgb(16, 18, 26);
        private static Color ColToolbar = Color.FromArgb(24, 27, 38);
        private static Color ColSurface = Color.FromArgb(35, 39, 54);
        private static Color ColTabActive = Color.FromArgb(28, 32, 46);
        private static Color ColTabInactive = Color.FromArgb(16, 18, 26);
        private static Color ColAccent = Color.FromArgb(251, 84, 43);
        private static readonly Color ColGood = Color.FromArgb(52, 211, 153);
        private static readonly Color ColWarn = Color.FromArgb(251, 191, 36);
        private static readonly Color ColBad = Color.FromArgb(248, 113, 113);
        private static readonly Color ColText = Color.FromArgb(240, 243, 250);
        private static readonly Color ColMuted = Color.FromArgb(150, 160, 182);
        private static Color ColBorder = Color.FromArgb(44, 49, 68);
        private static readonly byte[] EmptyJsonBytes = System.Text.Encoding.UTF8.GetBytes("{}");

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, int minSize, int maxSize);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private const int WM_SETICON = 0x0080;
        private Icon _appIcon;
        private Icon _appIconSmall;

        private readonly bool _incognito;
        private readonly string _initialUrl;
        private readonly string _baseDir;
        private readonly string _blocklistPath;
        private readonly string _newTabTemplatePath;
        private readonly string _userDataDir;

        private readonly DataStore _store;
        private readonly ShieldEngine _shields;
        private readonly List<BrowserTab> _tabs = new List<BrowserTab>();
        private readonly Stack<string> _closedTabUrls = new Stack<string>();
        private readonly List<DownloadEntry> _downloads = new List<DownloadEntry>();
        private BrowserTab _activeTab;
        private CoreWebView2Environment _webEnv;
        private bool _envReady;
        private bool _serviceWorkersCleared;
        private string _privacyScript = "";
        private int _statsDirtyCounter;

        // UI controls
        private Panel _tabBarPanel;
        private FlowLayoutPanel _tabStrip;
        private Button _btnNewTab;
        private Button _btnPrivate;
        private Panel _navBar;
        private Button _btnBack;
        private Button _btnForward;
        private Button _btnReload;
        private Button _btnHome;
        private Panel _urlBoxWrap;
        private Label _lblSecurity;
        private TextBox _txtUrl;
        private Button _btnBookmark;
        private Button _btnDownloads;
        private Button _btnHistory;
        private Button _btnShields;
        private Button _btnCustomize;
        private Button _btnSettings;
        private FlowLayoutPanel _bookmarksBar;
        private Panel _findBar;
        private TextBox _txtFind;
        private Panel _contentHost;
        private Panel _statusBar;
        private Panel _divider;
        private Label _lblStatus;
        private Timer _maintenanceTimer;
        private ToolTip _toolTip;
        private Panel _sp1;
        private Panel _sp2;
        private Panel _spL;
        private Panel _spR;

        // Fullscreen state (true monitor-wide fullscreen for YouTube/video + F11)
        private bool _isFullScreen;
        private bool _exitCleanupDone;
        private bool _exitCleanupRunning;
        private FormWindowState _prevWindowState;
        private FormBorderStyle _prevBorderStyle;
        private Rectangle _prevBounds;
        private bool _prevBookmarksVisible;
        private bool _prevFindVisible;

        public MainForm(bool incognito, string initialUrl)
        {
            _incognito = incognito;
            _initialUrl = initialUrl;
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _blocklistPath = Path.Combine(_baseDir, "data", "blocklist.txt");
            _newTabTemplatePath = Path.Combine(_baseDir, "assets", "newtab.html");

            _store = new DataStore();
            ApplyThemeColors(_store.Settings.ThemePreset, _store.Settings.AccentColorHex);
            _shields = new ShieldEngine(_blocklistPath, _store.RemoteBlocklistPath, _store.Settings);
            RefreshPrivacyScript();

            Directory.CreateDirectory(Path.Combine(_store.DataDirectory, "wallpapers"));

            if (_incognito)
                _userDataDir = Path.Combine(Path.GetTempPath(), "AegisPrivate_" + Guid.NewGuid().ToString("N"));
            else
                _userDataDir = Path.Combine(_store.DataDirectory, "WebView2Data");
            Directory.CreateDirectory(_userDataDir);

            Text = _incognito ? "Aegis Browser v2 — Finestra Privata" : "Aegis Browser v2 — Sicuro e Leggero";
            Size = new Size(1300, 840);
            MinimumSize = new Size(780, 520);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ColBgDark;
            ForeColor = ColText;
            KeyPreview = true;
            LoadAppIcons();
            ApplyAppIconToWindow();

            // Persist custom icon across handle recreation (fullscreen, DWM, etc.)
            HandleCreated += (s, e) => ApplyAppIconToWindow();

            BuildUI();
            KeyDown += OnGlobalKeyDown;

            _maintenanceTimer = new Timer { Interval = 5000 };
            _maintenanceTimer.Tick += OnMaintenanceTick;
            _maintenanceTimer.Start();

            Load += async (s, e) => await InitializeBrowserAsync();
            FormClosing += OnFormClosingCleanup;
        }

        private void BuildUI()
        {
            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = ColBgDark };

            // Find-in-page bar (hidden until Ctrl+F)
            _findBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                BackColor = ColToolbar,
                Padding = new Padding(10, 5, 10, 5),
                Visible = false
            };
            Label lblFind = new Label { Text = "Cerca:", Dock = DockStyle.Left, Width = 46, ForeColor = ColMuted, TextAlign = ContentAlignment.MiddleLeft };
            _txtFind = new TextBox
            {
                Dock = DockStyle.Left,
                Width = 260,
                BackColor = ColSurface,
                ForeColor = ColText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };
            _txtFind.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; RunFindInPage(_txtFind.Text, !e.Shift); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _findBar.Visible = false; }
            };
            Button btnFindNext = MakeFlatAction("Succ", 56, ColSurface);
            btnFindNext.Dock = DockStyle.Left;
            btnFindNext.Click += (s, e) => RunFindInPage(_txtFind.Text, true);
            Button btnFindPrev = MakeFlatAction("Prec", 56, ColSurface);
            btnFindPrev.Dock = DockStyle.Left;
            btnFindPrev.Click += (s, e) => RunFindInPage(_txtFind.Text, false);
            Button btnFindClose = MakeFlatAction("×", 32, ColToolbar);
            btnFindClose.Dock = DockStyle.Right;
            btnFindClose.Click += (s, e) => _findBar.Visible = false;
            _findBar.Controls.Add(btnFindClose);
            _findBar.Controls.Add(btnFindPrev);
            _findBar.Controls.Add(btnFindNext);
            _findBar.Controls.Add(_txtFind);
            _findBar.Controls.Add(lblFind);

            // Status bar
            _statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                BackColor = ColBgDark,
                Padding = new Padding(10, 2, 10, 2),
                Visible = _store.Settings.ShowStatusBar
            };
            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ColMuted,
                Font = new Font("Segoe UI", 8f),
                Text = "Initializing Aegis Shields v2..."
            };
            _statusBar.Controls.Add(_lblStatus);

            // Bookmarks bar
            _bookmarksBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = ColToolbar,
                Padding = new Padding(8, 3, 8, 2),
                WrapContents = false,
                AutoScroll = false,
                Visible = _store.Settings.ShowBookmarksBar
            };
            RebuildBookmarksBar();

            // Navigation bar
            _navBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = ColToolbar,
                Padding = new Padding(8, 7, 8, 7)
            };

            _btnBack = MakeNavButton("←", 30, "Indietro (Alt+Sinistra)");
            _btnBack.Dock = DockStyle.Left;
            _btnBack.Click += (s, e) =>
            {
                if (_activeTab != null && _activeTab.WebView != null && _activeTab.WebView.CoreWebView2 != null && _activeTab.WebView.CanGoBack)
                    _activeTab.WebView.GoBack();
            };

            _btnForward = MakeNavButton("→", 30, "Avanti (Alt+Destra)");
            _btnForward.Dock = DockStyle.Left;
            _btnForward.Click += (s, e) =>
            {
                if (_activeTab != null && _activeTab.WebView != null && _activeTab.WebView.CoreWebView2 != null && _activeTab.WebView.CanGoForward)
                    _activeTab.WebView.GoForward();
            };

            _btnReload = MakeNavButton("↻", 30, "Ricarica (Ctrl+R)");
            _btnReload.Dock = DockStyle.Left;
            _btnReload.Click += (s, e) =>
            {
                if (_activeTab == null) return;
                if (_activeTab.IsNewTab) { ShowNewTabPage(_activeTab); return; }
                if (_activeTab.IsSleeping) { WakeTab(_activeTab); return; }
                if (_activeTab.WebView != null && _activeTab.WebView.CoreWebView2 != null)
                {
                    if (_activeTab.IsLoading) _activeTab.WebView.CoreWebView2.Stop();
                    else _activeTab.WebView.Reload();
                }
            };

            _btnHome = MakeNavButton("⌂", 30, "Home");
            _btnHome.Dock = DockStyle.Left;
            _btnHome.Click += (s, e) =>
            {
                if (_activeTab == null) return;
                string home = string.IsNullOrWhiteSpace(_store.Settings.HomePageUrl) ? "aegis://newtab" : _store.Settings.HomePageUrl.Trim();
                if (home.Equals("aegis://newtab", StringComparison.OrdinalIgnoreCase)) ShowNewTabPage(_activeTab);
                else NavigateTab(_activeTab, home);
            };

            _btnSettings = MakeNavButton("⚙", 32, "Impostazioni");
            _btnSettings.Dock = DockStyle.Right;
            _btnSettings.Click += (s, e) => OpenSettingsDialog();

            _btnCustomize = MakeNavButton("🎨", 32, "Personalizza tema, sfondo e scorciatoie");
            _btnCustomize.Dock = DockStyle.Right;
            _btnCustomize.Click += (s, e) => OpenCustomizeDialog();

            _sp1 = new Panel { Dock = DockStyle.Right, Width = 5, BackColor = ColToolbar };

            _btnShields = new Button
            {
                Text = "🛡 0",
                Dock = DockStyle.Right,
                Width = 66,
                BackColor = Color.FromArgb(52, 27, 25),
                ForeColor = ColAccent,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnShields.FlatAppearance.BorderColor = ColAccent;
            _btnShields.FlatAppearance.BorderSize = 1;
            _btnShields.Click += (s, e) => OpenShieldsPopup();

            _sp2 = new Panel { Dock = DockStyle.Right, Width = 5, BackColor = ColToolbar };

            _btnHistory = MakeNavButton("◷", 30, "Cronologia (Ctrl+H)");
            _btnHistory.Dock = DockStyle.Right;
            _btnHistory.Click += (s, e) => OpenHistoryDialog();

            _btnDownloads = MakeNavButton("↓", 30, "Download (Ctrl+J)");
            _btnDownloads.Dock = DockStyle.Right;
            _btnDownloads.Click += (s, e) => OpenDownloadsDialog();

            _btnBookmark = MakeNavButton("☆", 30, "Aggiungi ai preferiti (Ctrl+D)");
            _btnBookmark.Dock = DockStyle.Right;
            _btnBookmark.Click += (s, e) => AddCurrentPageBookmark();

            _spL = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = ColToolbar };
            _spR = new Panel { Dock = DockStyle.Right, Width = 5, BackColor = ColToolbar };

            _urlBoxWrap = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ColSurface,
                Padding = new Padding(8, 5, 8, 5)
            };

            _lblSecurity = new Label
            {
                Text = "🔒",
                Dock = DockStyle.Left,
                Width = 24,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = ColGood,
                Font = new Font("Segoe UI", 9.5f),
                Cursor = Cursors.Hand
            };
            _lblSecurity.Click += (s, e) => OpenSecurityPopup();

            _txtUrl = new TextBox
            {
                Dock = DockStyle.Fill,
                BackColor = ColSurface,
                ForeColor = ColText,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 10f)
            };
            _txtUrl.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    NavigateFromOmnibox(_txtUrl.Text);
                }
            };
            _txtUrl.Enter += (s, e) => BeginInvoke((Action)(() => _txtUrl.SelectAll()));

            _urlBoxWrap.Controls.Add(_txtUrl);
            _urlBoxWrap.Controls.Add(_lblSecurity);

            _navBar.Controls.Add(_urlBoxWrap);
            _navBar.Controls.Add(_spR);
            _navBar.Controls.Add(_btnBookmark);
            _navBar.Controls.Add(_btnDownloads);
            _navBar.Controls.Add(_btnHistory);
            _navBar.Controls.Add(_sp2);
            _navBar.Controls.Add(_btnShields);
            _navBar.Controls.Add(_sp1);
            _navBar.Controls.Add(_btnCustomize);
            _navBar.Controls.Add(_btnSettings);
            _navBar.Controls.Add(_spL);
            _navBar.Controls.Add(_btnHome);
            _navBar.Controls.Add(_btnReload);
            _navBar.Controls.Add(_btnForward);
            _navBar.Controls.Add(_btnBack);

            // Tab bar
            _tabBarPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                BackColor = _incognito ? Color.FromArgb(30, 18, 44) : ColBgDark,
                Padding = new Padding(6, 4, 6, 0)
            };

            _btnPrivate = new Button
            {
                Text = _incognito ? "PRIVATA" : "🕶 Privata",
                Dock = DockStyle.Right,
                Width = 82,
                BackColor = _incognito ? Color.FromArgb(109, 40, 217) : ColToolbar,
                ForeColor = ColText,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnPrivate.FlatAppearance.BorderSize = 0;
            _btnPrivate.Click += (s, e) => OpenPrivateWindow();

            _btnNewTab = new Button
            {
                Text = "+",
                Dock = DockStyle.Left,
                Width = 34,
                BackColor = ColBgDark,
                ForeColor = ColText,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnNewTab.FlatAppearance.BorderSize = 0;
            _btnNewTab.Click += (s, e) => AddNewTab("aegis://newtab", true);

            _tabStrip = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };

            _tabBarPanel.Controls.Add(_tabStrip);
            _tabBarPanel.Controls.Add(_btnNewTab);
            _tabBarPanel.Controls.Add(_btnPrivate);

            _divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ColBorder };

            Controls.Add(_contentHost);
            Controls.Add(_findBar);
            Controls.Add(_statusBar);
            Controls.Add(_divider);
            Controls.Add(_bookmarksBar);
            Controls.Add(_navBar);
            Controls.Add(_tabBarPanel);
        }

        private Button MakeNavButton(string text, int width, string tooltip)
        {
            Button b = new Button
            {
                Text = text,
                Width = width,
                BackColor = ColToolbar,
                ForeColor = ColText,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10.5f),
                Cursor = Cursors.Hand,
                Margin = new Padding(0)
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ColSurface;
            if (_toolTip == null) _toolTip = new ToolTip();
            _toolTip.SetToolTip(b, tooltip);
            return b;
        }

        private Button MakeFlatAction(string text, int width, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                Width = width,
                BackColor = bg,
                ForeColor = ColText,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private void OnGlobalKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && !e.Shift && e.KeyCode == Keys.T) { e.SuppressKeyPress = true; AddNewTab("aegis://newtab", true); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.W) { e.SuppressKeyPress = true; if (_activeTab != null) CloseTab(_activeTab); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.L) { e.SuppressKeyPress = true; _txtUrl.Focus(); _txtUrl.SelectAll(); }
            else if ((e.Control && e.KeyCode == Keys.R) || e.KeyCode == Keys.F5) { e.SuppressKeyPress = true; _btnReload.PerformClick(); }
            else if (e.Control && e.Shift && e.KeyCode == Keys.T) { e.SuppressKeyPress = true; if (_closedTabUrls.Count > 0) AddNewTab(_closedTabUrls.Pop(), true); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.D) { e.SuppressKeyPress = true; AddCurrentPageBookmark(); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.F) { e.SuppressKeyPress = true; _findBar.Visible = true; _txtFind.Focus(); _txtFind.SelectAll(); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.H) { e.SuppressKeyPress = true; OpenHistoryDialog(); }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.J) { e.SuppressKeyPress = true; OpenDownloadsDialog(); }
            else if (e.Control && e.Shift && e.KeyCode == Keys.B) { e.SuppressKeyPress = true; OpenBookmarksDialog(); }
            else if (e.Control && e.Shift && e.KeyCode == Keys.S) { e.SuppressKeyPress = true; SleepInactiveTabs(true); }
            else if (e.Control && e.Shift && e.KeyCode == Keys.N) { e.SuppressKeyPress = true; OpenPrivateWindow(); }
            else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) { e.SuppressKeyPress = true; AdjustZoom(0.1); }
            else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) { e.SuppressKeyPress = true; AdjustZoom(-0.1); }
            else if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0)) { e.SuppressKeyPress = true; SetZoom(1.0); }
            else if (e.KeyCode == Keys.F12) { e.SuppressKeyPress = true; try { _activeTab.WebView.CoreWebView2.OpenDevToolsWindow(); } catch { } }
            else if (e.KeyCode == Keys.F11) { e.SuppressKeyPress = true; SetFullScreen(!_isFullScreen); }
            else if (e.KeyCode == Keys.Escape && _isFullScreen && !_findBar.Visible) { e.SuppressKeyPress = true; ExitWebOrWindowFullScreen(); }
        }

        private void SetFullScreen(bool enable)
        {
            if (enable == _isFullScreen) return;
            SuspendLayout();
            try
            {
                if (enable)
                {
                    _prevWindowState = WindowState;
                    _prevBorderStyle = FormBorderStyle;
                    _prevBounds = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;
                    _prevBookmarksVisible = _bookmarksBar.Visible;
                    _prevFindVisible = _findBar.Visible;

                    _tabBarPanel.Visible = false;
                    _navBar.Visible = false;
                    _bookmarksBar.Visible = false;
                    _divider.Visible = false;
                    _statusBar.Visible = false;
                    _findBar.Visible = false;

                    _isFullScreen = true;
                    FormBorderStyle = FormBorderStyle.None;
                    WindowState = FormWindowState.Normal;
                    Bounds = Screen.FromControl(this).Bounds;
                }
                else
                {
                    _isFullScreen = false;
                    FormBorderStyle = _prevBorderStyle;
                    WindowState = _prevWindowState;
                    if (_prevWindowState == FormWindowState.Normal && _prevBounds.Width > 0 && _prevBounds.Height > 0)
                        Bounds = _prevBounds;

                    _tabBarPanel.Visible = true;
                    _navBar.Visible = true;
                    _divider.Visible = true;
                    _statusBar.Visible = true;
                    _bookmarksBar.Visible = _prevBookmarksVisible;
                    _findBar.Visible = _prevFindVisible;
                }
            }
            finally
            {
                ResumeLayout(true);
                // Re-apply icon after handle recreation from border style change
                ApplyAppIconToWindow();
            }
        }

        private void LoadAppIcons()
        {
            try
            {
                string icoPath = Path.Combine(_baseDir, "assets", "aegis_tiger.ico");
                if (File.Exists(icoPath))
                {
                    _appIcon = new Icon(icoPath, 256, 256);
                    _appIconSmall = new Icon(icoPath, 16, 16);
                }
                else
                {
                    _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    _appIconSmall = _appIcon;
                }
            }
            catch
            {
                try
                {
                    _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    _appIconSmall = _appIcon;
                }
                catch { }
            }
        }

        private void ApplyAppIconToWindow()
        {
            try
            {
                if (_appIcon != null) Icon = _appIcon;
                if (IsHandleCreated)
                {
                    if (_appIconSmall != null)
                        SendMessage(Handle, WM_SETICON, new IntPtr(0), _appIconSmall.Handle);
                    if (_appIcon != null)
                        SendMessage(Handle, WM_SETICON, new IntPtr(1), _appIcon.Handle);
                }
            }
            catch { }
        }

        private void ExitWebOrWindowFullScreen()
        {
            try
            {
                if (_activeTab != null && _activeTab.WebView != null && _activeTab.WebView.CoreWebView2 != null && _activeTab.WebView.CoreWebView2.ContainsFullScreenElement)
                {
                    Task unused = _activeTab.WebView.CoreWebView2.ExecuteScriptAsync("if (document.fullscreenElement) document.exitFullscreen();");
                }
            }
            catch { }
            SetFullScreen(false);
        }

        private async Task InitializeBrowserAsync()
        {
            try
            {
                string args =
                    "--disable-extensions " +
                    "--disable-background-networking " +
                    "--disable-sync " +
                    "--disable-default-apps " +
                    "--disable-component-update " +
                    "--disable-translate " +
                    "--disable-gpu-shader-disk-cache " +
                    "--no-first-run " +
                    "--disk-cache-size=52428800 " +
                    "--media-cache-size=20971520 " +
                    "--disable-features=msEdgeSidebar,msEdgeShopping,msEdgeWallet,InterestFeedContentSuggestions,Translate " +
                    "--enable-features=HighEfficiencyModeAvailable,MemorySaverModeAvailable ";

                // Site Isolation stays ON by default; only collapse processes if user explicitly opts in
                if (_store.Settings.AggressiveLowRamMode)
                    args += "--process-per-site --enable-low-end-device-mode --renderer-process-limit=3 --js-flags=--max-old-space-size=192";
                else
                    args += "--js-flags=--max-old-space-size=256";

                CoreWebView2EnvironmentOptions options = new CoreWebView2EnvironmentOptions(args);
                _webEnv = await CoreWebView2Environment.CreateAsync(null, _userDataDir, options);
                _envReady = true;

                // Open initial URL, restored session, or New Tab
                if (!string.IsNullOrWhiteSpace(_initialUrl))
                {
                    AddNewTab(_initialUrl, true);
                }
                else if (!_incognito && _store.Settings.RestoreSessionOnStartup && _store.SavedSessionUrls.Count > 0)
                {
                    for (int i = 0; i < _store.SavedSessionUrls.Count; i++)
                    {
                        AddNewTab(_store.SavedSessionUrls[i], i == _store.SavedSessionUrls.Count - 1);
                    }
                }
                else
                {
                    AddNewTab("aegis://newtab", true);
                }

                string isoMode = _store.Settings.AggressiveLowRamMode ? "Aggressive Low-RAM" : "Site Isolation ON";
                _lblStatus.Text = "Aegis v2 ready · " + _shields.RuleCount.ToString("N0") + " rules · " + isoMode;

                // Auto-update community filter lists in background if older than 3 days
                if (_store.Settings.AutoUpdateFilters)
                {
                    DateTime last;
                    bool needUpdate = !DateTime.TryParse(_store.Settings.LastFilterUpdateUtc, out last) ||
                                      (DateTime.UtcNow - last).TotalDays >= 3 ||
                                      !File.Exists(_store.RemoteBlocklistPath);
                    if (needUpdate)
                    {
                        Task unused = UpdateFilterListsAsync(true);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not initialize WebView2 runtime.\n\n" + ex.Message,
                    "Aegis Browser", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task UpdateFilterListsAsync(bool silent)
        {
            if (!silent) _lblStatus.Text = "Updating community ad & malware filter lists...";
            FilterUpdateResult res = await FilterUpdater.UpdateAsync(_store.RemoteBlocklistPath);
            if (res.Success)
            {
                _store.Settings.LastFilterUpdateUtc = DateTime.UtcNow.ToString("o");
                _store.SaveSettings();
                _shields.Reload(_blocklistPath, _store.RemoteBlocklistPath, _store.Settings);
                _lblStatus.Text = res.Message + " Total active rules: " + _shields.RuleCount.ToString("N0");
            }
            else if (!silent)
            {
                _lblStatus.Text = res.Message;
            }
        }

        private void RefreshPrivacyScript()
        {
            _shields.ApplySettings(_store.Settings);
            _privacyScript = ShieldEngine.BuildPrivacyInjectionScript(
                _store.Settings.AntiFingerprint,
                _store.Settings.CosmeticFiltering,
                _store.Settings.BlockCookieBanners,
                _store.Settings.BlockYouTubeAds,
                _store.Settings.AutoDarkMode);
        }

        private BrowserTab AddNewTab(string url, bool activate)
        {
            BrowserTab tab = new BrowserTab
            {
                Url = string.IsNullOrWhiteSpace(url) ? "aegis://newtab" : url,
                IsNewTab = string.IsNullOrWhiteSpace(url) || url == "aegis://newtab",
                Title = "Nuova Scheda"
            };

            BuildTabHeader(tab);
            _tabs.Add(tab);
            _tabStrip.Controls.Add(tab.TabHeaderPanel);
            if (activate) SwitchToTab(tab);
            return tab;
        }

        private void BuildTabHeader(BrowserTab tab)
        {
            Panel p = new Panel
            {
                Width = 190,
                Height = 32,
                BackColor = ColTabInactive,
                Margin = new Padding(0, 0, 3, 0),
                Cursor = Cursors.Hand
            };
            Panel accent = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = Color.Transparent };
            Label closeLbl = new Label
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 22,
                ForeColor = ColMuted,
                Font = new Font("Segoe UI", 11f),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand
            };
            closeLbl.Click += (s, e) => CloseTab(tab);
            closeLbl.MouseEnter += (s, e) => closeLbl.ForeColor = Color.White;
            closeLbl.MouseLeave += (s, e) => closeLbl.ForeColor = ColMuted;

            Label titleLbl = new Label
            {
                Text = tab.Title,
                Dock = DockStyle.Fill,
                ForeColor = ColMuted,
                Font = new Font("Segoe UI", 8.6f),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                AutoEllipsis = true,
                Cursor = Cursors.Hand
            };
            ContextMenuStrip tabMenu = new ContextMenuStrip();
            tabMenu.Items.Add("Nuova scheda", null, (s, e) => AddNewTab("aegis://newtab", true));
            tabMenu.Items.Add("Duplica scheda", null, (s, e) => AddNewTab(tab.IsNewTab ? "aegis://newtab" : tab.Url, true));
            tabMenu.Items.Add("Sospendi scheda", null, (s, e) =>
            {
                if (tab == _activeTab && _tabs.Count > 1)
                {
                    int idx = _tabs.IndexOf(tab);
                    SwitchToTab(_tabs[idx == 0 ? 1 : idx - 1]);
                }
                if (tab != _activeTab) SleepSingleTab(tab);
            });
            tabMenu.Items.Add(new ToolStripSeparator());
            tabMenu.Items.Add("Chiudi scheda", null, (s, e) => CloseTab(tab));
            tabMenu.Items.Add("Chiudi altre schede", null, (s, e) =>
            {
                List<BrowserTab> toClose = new List<BrowserTab>();
                foreach (BrowserTab other in _tabs) if (other != tab) toClose.Add(other);
                foreach (BrowserTab other in toClose) CloseTab(other);
                SwitchToTab(tab);
            });

            Action<MouseEventArgs> onTabMouseDown = me =>
            {
                if (me.Button == MouseButtons.Middle) CloseTab(tab);
                else if (me.Button == MouseButtons.Left) SwitchToTab(tab);
            };
            titleLbl.MouseDown += (s, e) => onTabMouseDown(e);
            p.MouseDown += (s, e) => onTabMouseDown(e);
            p.ContextMenuStrip = tabMenu;
            titleLbl.ContextMenuStrip = tabMenu;

            p.Controls.Add(titleLbl);
            p.Controls.Add(closeLbl);
            p.Controls.Add(accent);
            tab.TabHeaderPanel = p;
            tab.TabTitleLabel = titleLbl;
            tab.TabCloseLabel = closeLbl;
            tab.AccentBar = accent;
        }

        private void SwitchToTab(BrowserTab tab)
        {
            if (tab == null) return;
            _activeTab = tab;
            tab.LastActiveUtc = DateTime.UtcNow;

            foreach (BrowserTab t in _tabs)
            {
                bool active = (t == tab);
                t.TabHeaderPanel.BackColor = active ? ColTabActive : ColTabInactive;
                t.TabTitleLabel.ForeColor = active ? ColText : ColMuted;
                t.AccentBar.BackColor = active ? ColAccent : Color.Transparent;
                if (t.WebView != null)
                {
                    t.WebView.Visible = active;
                    try
                    {
                        if (t.WebView.CoreWebView2 != null)
                        {
                            t.WebView.CoreWebView2.MemoryUsageTargetLevel = active
                                ? CoreWebView2MemoryUsageTargetLevel.Normal
                                : CoreWebView2MemoryUsageTargetLevel.Low;
                        }
                    }
                    catch { }
                }
            }

            if (tab.IsSleeping || tab.WebView == null) WakeTab(tab);
            if (_isFullScreen)
            {
                bool targetFs = tab.WebView != null && tab.WebView.CoreWebView2 != null && tab.WebView.CoreWebView2.ContainsFullScreenElement;
                if (!targetFs) SetFullScreen(false);
            }
            UpdateAddressAndShieldsUI();
        }

        private async void WakeTab(BrowserTab tab)
        {
            if (!_envReady || tab == null) return;
            tab.IsSleeping = false;
            tab.LastActiveUtc = DateTime.UtcNow;

            try
            {
                if (tab.WebView == null)
                {
                    WebView2 wv = new WebView2
                    {
                        Dock = DockStyle.Fill,
                        Visible = (tab == _activeTab),
                        DefaultBackgroundColor = ColBgDark
                    };
                    tab.WebView = wv;
                    _contentHost.Controls.Add(wv);
                    await wv.EnsureCoreWebView2Async(_webEnv);
                    // Guard against tab closed or slept while WebView2 was initializing
                    if (IsDisposed || !_tabs.Contains(tab) || tab.WebView != wv)
                    {
                        try { _contentHost.Controls.Remove(wv); wv.Dispose(); } catch { }
                        return;
                    }
                    await ConfigureWebView(tab, wv);
                }

                if (tab.WebView != null && tab.WebView.CoreWebView2 != null)
                {
                    tab.WebView.CoreWebView2.MemoryUsageTargetLevel = (tab == _activeTab)
                        ? CoreWebView2MemoryUsageTargetLevel.Normal
                        : CoreWebView2MemoryUsageTargetLevel.Low;
                }

                UpdateTabTitle(tab);
                if (tab.IsNewTab || tab.Url == "aegis://newtab") ShowNewTabPage(tab);
                else NavigateTab(tab, tab.Url);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && _lblStatus != null)
                    _lblStatus.Text = "Errore caricamento scheda: " + ex.Message;
            }
        }

        private async Task ConfigureWebView(BrowserTab tab, WebView2 wv)
        {
            if (tab.IsInitialized || wv.CoreWebView2 == null) return;
            tab.IsInitialized = true;

            CoreWebView2 core = wv.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = true;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = true;

            // Clear stale Service Workers once (never touches Cookies, logins or LocalStorage)
            if (!_serviceWorkersCleared)
            {
                _serviceWorkersCleared = true;
                try { await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.ServiceWorkers); } catch { }
            }

            // Map virtual host for local New Tab wallpaper (zero base64 RAM bloat)
            string wallDir = Path.Combine(_store.DataDirectory, "wallpapers");
            Directory.CreateDirectory(wallDir);
            core.SetVirtualHostNameToFolderMapping(
                "aegis.local",
                wallDir,
                CoreWebView2HostResourceAccessKind.Allow);

            // Only HTTP(S) can be network ads/trackers. Excluding data/blob/local
            // resources prevents a managed callback for every internal resource.
            core.AddWebResourceRequestedFilter("http://*", CoreWebView2WebResourceContext.All);
            core.AddWebResourceRequestedFilter("https://*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, e) => OnWebResourceRequested(tab, e);

            if (!string.IsNullOrEmpty(_privacyScript))
            {
                try { await core.AddScriptToExecuteOnDocumentCreatedAsync(_privacyScript); } catch { }
            }

            core.NavigationStarting += (s, e) => OnNavigationStarting(tab, e);
            core.NavigationCompleted += (s, e) => OnNavigationCompleted(tab, e);
            core.DocumentTitleChanged += (s, e) =>
            {
                if (!tab.IsNewTab && core.DocumentTitle != null)
                {
                    tab.Title = core.DocumentTitle;
                    UpdateTabTitle(tab);
                }
            };
            core.SourceChanged += (s, e) =>
            {
                if (!tab.IsNewTab)
                {
                    tab.Url = core.Source;
                    if (tab == _activeTab) UpdateAddressAndShieldsUI();
                }
            };
            core.NewWindowRequested += (s, e) =>
            {
                e.Handled = true;
                if (_store.Settings.BlockPopups && !e.IsUserInitiated)
                {
                    IncrementBlocked(tab);
                    _lblStatus.Text = "Blocked popup from " + ShieldEngine.NormalizeHost(tab.Url);
                    return;
                }
                AddNewTab(e.Uri, true);
            };
            core.PermissionRequested += (s, e) => OnPermissionRequested(e);
            core.DownloadStarting += (s, e) => OnDownloadStarting(e);
            core.ContainsFullScreenElementChanged += (s, e) =>
            {
                if (tab == _activeTab)
                    SetFullScreen(core.ContainsFullScreenElement);
            };
            wv.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F11)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    SetFullScreen(!_isFullScreen);
                }
                else if (e.KeyCode == Keys.Escape && _isFullScreen && !_findBar.Visible)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    ExitWebOrWindowFullScreen();
                }
            };
        }

        private void OnPermissionRequested(CoreWebView2PermissionRequestedEventArgs e)
        {
            string host = ShieldEngine.NormalizeHost(e.Uri);
            string key = host + "|" + e.PermissionKind.ToString();

            // Saved user decision
            string saved;
            if (_store.Settings.SitePermissions.TryGetValue(key, out saved))
            {
                e.State = (saved == "allow") ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                return;
            }

            // Always deny noisy/tracking permissions by default
            if (e.PermissionKind == CoreWebView2PermissionKind.Notifications ||
                e.PermissionKind == CoreWebView2PermissionKind.Geolocation)
            {
                e.State = CoreWebView2PermissionState.Deny;
                _lblStatus.Text = "Blocked " + e.PermissionKind + " request from " + host;
                return;
            }

            // Prompt explicitly for sensitive hardware/clipboard access
            DialogResult dr = MessageBox.Show(
                "The site \"" + host + "\" is requesting permission:\n\n" +
                e.PermissionKind.ToString() + "\n\nAllow this site?",
                "Aegis Permission Guard",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            bool allow = (dr == DialogResult.Yes);
            e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            _store.Settings.SitePermissions[key] = allow ? "allow" : "deny";
            _store.SaveSettings();
        }

        private void OnDownloadStarting(CoreWebView2DownloadStartingEventArgs e)
        {
            string filePath = e.ResultFilePath ?? "";
            string fileName = Path.GetFileName(filePath);
            string url = e.DownloadOperation != null ? e.DownloadOperation.Uri : "";

            DownloadEntry entry = new DownloadEntry
            {
                FileName = fileName,
                FilePath = filePath,
                Url = url,
                Status = "Downloading...",
                TimestampUtc = DateTime.UtcNow.ToString("o")
            };

            if (_store.Settings.BlockDangerousDownloads && ShieldEngine.IsDangerousDownloadFile(fileName))
            {
                DialogResult dr = MessageBox.Show(
                    "⚠ Dangerous File Warning\n\n" +
                    "The file \"" + fileName + "\" can execute code on your PC.\n" +
                    "Only keep files from sources you completely trust.\n\nDownload anyway?",
                    "Aegis Download Guard",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);

                if (dr != DialogResult.Yes)
                {
                    e.Cancel = true;
                    entry.Status = "Blocked (Dangerous)";
                    _downloads.Insert(0, entry);
                    _lblStatus.Text = "Blocked dangerous download: " + fileName;
                    return;
                }
            }

            _downloads.Insert(0, entry);
            _lblStatus.Text = "Downloading: " + fileName;

            if (e.DownloadOperation != null)
            {
                e.DownloadOperation.StateChanged += (s, args) =>
                {
                    entry.Status = e.DownloadOperation.State.ToString();
                    if (e.DownloadOperation.State == CoreWebView2DownloadState.Completed)
                        _lblStatus.Text = "Download complete: " + fileName + " (Ctrl+J to view)";
                };
            }
        }

        private void OnWebResourceRequested(BrowserTab tab, CoreWebView2WebResourceRequestedEventArgs e)
        {
            if (!_store.Settings.ShieldsEnabled) return;
            string reqUrl = e.Request.Uri;
            string pageUrl = tab.WebView != null && tab.WebView.CoreWebView2 != null
                ? tab.WebView.CoreWebView2.Source : (tab.Url ?? "");

            string reason;
            if (_shields.ShouldBlockRequest(reqUrl, pageUrl, out reason))
            {
                if (reason == "yt:adstream")
                {
                    e.Response = _webEnv.CreateWebResourceResponse(null, 204, "No Content", "");
                }
                else if (reason != null && reason.StartsWith("yt:", StringComparison.Ordinal))
                {
                    e.Response = _webEnv.CreateWebResourceResponse(
                        new MemoryStream(EmptyJsonBytes, false), 200, "OK", "Content-Type: application/json; charset=utf-8");
                }
                else
                {
                    e.Response = _webEnv.CreateWebResourceResponse(null, 204, "No Content", "");
                }
                IncrementBlocked(tab);
                if (tab == _activeTab)
                    _lblStatus.Text = "Shield blocked: " + reason;
                return;
            }

            // Send network-level Global Privacy Control & Do Not Track headers
            if (_store.Settings.SendGpcDntHeaders)
            {
                try
                {
                    e.Request.Headers.SetHeader("Sec-GPC", "1");
                    e.Request.Headers.SetHeader("DNT", "1");
                }
                catch { }
            }

            // Harden cross-origin Referer header to prevent leaking full URL paths/queries
            if (_store.Settings.StripCrossOriginReferer)
            {
                try
                {
                    if (e.Request.Headers.Contains("Referer"))
                    {
                        string refHeader = e.Request.Headers.GetHeader("Referer");
                        string refHost = ShieldEngine.NormalizeHost(refHeader);
                        string reqHost = ShieldEngine.NormalizeHost(reqUrl);
                        if (refHost.Length > 0 && reqHost.Length > 0 && refHost != reqHost)
                        {
                            Uri refUri;
                            if (Uri.TryCreate(refHeader, UriKind.Absolute, out refUri))
                            {
                                e.Request.Headers.SetHeader("Referer", refUri.Scheme + "://" + refUri.Host + "/");
                                _store.Stats.TotalReferersHardened++;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private void IncrementBlocked(BrowserTab tab)
        {
            tab.BlockedCount++;
            _store.Stats.TotalBlocked++;
            _statsDirtyCounter++;
            if (_statsDirtyCounter >= 50)
            {
                _statsDirtyCounter = 0;
                _store.SaveStats();
            }
            if (tab == _activeTab && !IsDisposed && IsHandleCreated)
            {
                try { BeginInvoke((Action)(() => { if (!IsDisposed && tab == _activeTab) _btnShields.Text = "🛡 " + tab.BlockedCount; })); }
                catch { }
            }
        }

        private void OnNavigationStarting(BrowserTab tab, CoreWebView2NavigationStartingEventArgs e)
        {
            tab.IsLoading = true;
            if (tab == _activeTab) _btnReload.Text = "✕";

            string uri = e.Uri ?? "";
            if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;

            bool whitelisted = _shields.IsHostWhitelisted(uri);
            if (_store.Settings.ShieldsEnabled && !whitelisted)
            {
                string next = uri;

                if (_store.Settings.HttpsUpgrade)
                {
                    bool upgraded;
                    next = _shields.TryUpgradeToHttps(next, out upgraded);
                    if (upgraded) _store.Stats.TotalHttpsUpgrades++;
                }

                if (_store.Settings.StripTrackingParams)
                {
                    int stripped;
                    next = _shields.StripTrackingParameters(next, out stripped);
                    if (stripped > 0)
                    {
                        _store.Stats.TotalParamsStripped += stripped;
                        tab.BlockedCount += stripped;
                        _store.Stats.TotalBlocked += stripped;
                    }
                }

                if (!string.Equals(next, uri, StringComparison.Ordinal))
                {
                    e.Cancel = true;
                    tab.IsNewTab = false;
                    tab.Url = next;
                    if (tab.WebView != null && tab.WebView.CoreWebView2 != null)
                        tab.WebView.CoreWebView2.Navigate(next);
                    return;
                }
            }

            if (e.IsUserInitiated)
            {
                tab.BlockedCount = 0;
                tab.IsNewTab = false;
                tab.Url = uri;
            }
        }

        private void OnNavigationCompleted(BrowserTab tab, CoreWebView2NavigationCompletedEventArgs e)
        {
            tab.IsLoading = false;
            if (tab == _activeTab)
            {
                _btnReload.Text = "↻";
                UpdateAddressAndShieldsUI();
            }

            if (!e.IsSuccess && !tab.IsNewTab)
            {
                if (tab.Url != null && tab.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    e.WebErrorStatus == CoreWebView2WebErrorStatus.CannotConnect)
                {
                    _lblStatus.Text = "HTTPS unavailable for " + ShieldEngine.NormalizeHost(tab.Url);
                }
            }
            else if (e.IsSuccess && !tab.IsNewTab && !_incognito)
            {
                _store.AddHistory(tab.Title, tab.Url);
            }
        }

        private void ShowNewTabPage(BrowserTab tab)
        {
            tab.IsNewTab = true;
            tab.Url = "aegis://newtab";
            tab.Title = "Nuova Scheda";
            tab.BlockedCount = 0;
            UpdateTabTitle(tab);

            if (tab.WebView != null && tab.WebView.CoreWebView2 != null)
            {
                string html = NewTabRenderer.Render(_newTabTemplatePath, _store, _shields, GetTotalRamMb());
                tab.WebView.CoreWebView2.NavigateToString(html);
            }
            if (tab == _activeTab) UpdateAddressAndShieldsUI();
        }

        private void NavigateFromOmnibox(string input)
        {
            if (_activeTab == null) return;
            string raw = (input ?? "").Trim();
            if (raw.Length == 0) return;

            if (raw.Equals("aegis://newtab", StringComparison.OrdinalIgnoreCase))
            {
                ShowNewTabPage(_activeTab);
                return;
            }

            // Block dangerous schemes from omnibox
            string lower = raw.ToLowerInvariant();
            if (lower.StartsWith("javascript:") || lower.StartsWith("vbscript:"))
            {
                _lblStatus.Text = "Blocked unsafe URL scheme.";
                return;
            }

            string target;
            Uri parsed;
            if (Uri.TryCreate(raw, UriKind.Absolute, out parsed) &&
                (parsed.Scheme == "http" || parsed.Scheme == "https"))
            {
                target = parsed.AbsoluteUri;
            }
            else if (!raw.Contains(" ") && raw.Contains("."))
            {
                target = (_store.Settings.HttpsUpgrade ? "https://" : "http://") + raw;
            }
            else
            {
                target = _store.Settings.GetSearchTemplate().Replace("{q}", Uri.EscapeDataString(raw));
            }

            NavigateTab(_activeTab, target);
        }

        private void NavigateTab(BrowserTab tab, string url)
        {
            if (tab == null || string.IsNullOrWhiteSpace(url)) return;
            string lower = url.Trim().ToLowerInvariant();
            if (lower.StartsWith("javascript:") || lower.StartsWith("vbscript:"))
            {
                _lblStatus.Text = "Blocked unsafe URL scheme.";
                return;
            }
            tab.IsNewTab = false;
            tab.Url = url;
            tab.LastActiveUtc = DateTime.UtcNow;

            if (tab.WebView == null || tab.WebView.CoreWebView2 == null)
            {
                WakeTab(tab);
                return;
            }
            tab.WebView.CoreWebView2.Navigate(url);
            if (tab == _activeTab) UpdateAddressAndShieldsUI();
        }

        private void CloseTab(BrowserTab tab)
        {
            if (tab == null) return;
            if (!tab.IsNewTab && !string.IsNullOrEmpty(tab.Url))
                _closedTabUrls.Push(tab.Url);

            int idx = _tabs.IndexOf(tab);
            _tabs.Remove(tab);
            _tabStrip.Controls.Remove(tab.TabHeaderPanel);
            tab.TabHeaderPanel.Dispose();

            if (tab.WebView != null)
            {
                _contentHost.Controls.Remove(tab.WebView);
                tab.WebView.Dispose();
                tab.WebView = null;
            }

            if (_tabs.Count == 0) AddNewTab("aegis://newtab", true);
            else if (_activeTab == tab) SwitchToTab(_tabs[Math.Max(0, Math.Min(idx, _tabs.Count - 1))]);
            TrimWorkingSet();
        }

        private void UpdateTabTitle(BrowserTab tab)
        {
            string prefix = tab.IsSleeping ? "💤 " : "";
            string t = string.IsNullOrWhiteSpace(tab.Title) ? "New Tab" : tab.Title;
            if (tab.TabTitleLabel != null) tab.TabTitleLabel.Text = prefix + t;
        }

        private void UpdateAddressAndShieldsUI()
        {
            if (_activeTab == null) return;
            if (_activeTab.IsNewTab || _activeTab.Url == "aegis://newtab")
            {
                _txtUrl.Text = "";
                _lblSecurity.Text = "🛡";
                _lblSecurity.ForeColor = ColAccent;
            }
            else
            {
                _txtUrl.Text = _activeTab.Url ?? "";
                UrlRiskReport risk = _store.Settings.PhishingWarning ? _shields.AnalyzeUrlRisk(_activeTab.Url) : null;
                bool isHttps = (_activeTab.Url ?? "").StartsWith("https://", StringComparison.OrdinalIgnoreCase);

                if (risk != null && risk.IsSuspicious)
                {
                    _lblSecurity.Text = "⛔";
                    _lblSecurity.ForeColor = ColBad;
                    _lblStatus.Text = "PHISHING WARNING: " + risk.Reason;
                }
                else
                {
                    _lblSecurity.Text = isHttps ? "🔒" : "⚠";
                    _lblSecurity.ForeColor = isHttps ? ColGood : ColWarn;
                }
            }

            bool isNewTab = _activeTab.IsNewTab || _activeTab.Url == "aegis://newtab";
            bool whitelisted = !isNewTab && _shields.IsHostWhitelisted(_activeTab.Url);
            if (!_store.Settings.ShieldsEnabled || whitelisted)
            {
                _btnShields.Text = "🛡 OFF";
                _btnShields.ForeColor = ColMuted;
                _btnShields.FlatAppearance.BorderColor = ColBorder;
            }
            else
            {
                _btnShields.Text = "🛡 " + _activeTab.BlockedCount;
                _btnShields.ForeColor = ColAccent;
                _btnShields.FlatAppearance.BorderColor = ColAccent;
            }
        }

        private async void RunFindInPage(string query, bool forward)
        {
            if (_activeTab == null || _activeTab.WebView == null || _activeTab.WebView.CoreWebView2 == null) return;
            if (string.IsNullOrEmpty(query)) return;
            string escaped = query.Replace("\\", "\\\\").Replace("'", "\\'");
            string dir = forward ? "false" : "true";
            try
            {
                await _activeTab.WebView.CoreWebView2.ExecuteScriptAsync(
                    "window.find('" + escaped + "', false, " + dir + ", true, false, false, false);");
            }
            catch { }
        }

        private void AdjustZoom(double delta)
        {
            if (_activeTab == null || _activeTab.WebView == null) return;
            SetZoom(_activeTab.WebView.ZoomFactor + delta);
        }

        private void SetZoom(double factor)
        {
            if (_activeTab == null || _activeTab.WebView == null) return;
            double clamped = Math.Max(0.5, Math.Min(3.0, factor));
            _activeTab.WebView.ZoomFactor = clamped;
            _lblStatus.Text = "Zoom: " + Math.Round(clamped * 100) + "%";
        }

        private bool SleepSingleTab(BrowserTab tab)
        {
            if (tab == null || tab == _activeTab || tab.IsSleeping || tab.WebView == null) return false;
            if (tab.IsNewTab && !_store.Settings.SleepNewTabs) return false;

            _contentHost.Controls.Remove(tab.WebView);
            tab.WebView.Dispose();
            tab.WebView = null;
            tab.IsInitialized = false;
            tab.IsSleeping = true;
            UpdateTabTitle(tab);
            _store.Stats.TotalTabsSlept++;
            return true;
        }

        private void SleepInactiveTabs(bool manual)
        {
            int slept = 0;
            TimeSpan threshold = TimeSpan.FromMinutes(Math.Max(1, _store.Settings.AutoSleepMinutes));
            DateTime now = DateTime.UtcNow;

            foreach (BrowserTab tab in _tabs)
            {
                if (tab == _activeTab || tab.IsSleeping || tab.WebView == null) continue;
                if (tab.IsNewTab && !_store.Settings.SleepNewTabs && !manual) continue;
                if (manual || (now - tab.LastActiveUtc) >= threshold)
                {
                    if (SleepSingleTab(tab)) slept++;
                }
            }

            if (slept > 0 || manual) TrimWorkingSet();
            if (manual)
                _lblStatus.Text = slept > 0
                    ? "Memory Saver: " + slept + " schede sospese e RAM ottimizzata."
                    : "Memory Saver: RAM ottimizzata.";
        }

        private void TrimWorkingSet()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
            }
            catch { }
        }

        private long GetTotalRamMb()
        {
            try { return Math.Max(1, Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024)); }
            catch { return 0; }
        }

        private void OnMaintenanceTick(object sender, EventArgs e)
        {
            if (_store.Settings.AutoSleepTabs) SleepInactiveTabs(false);
            if (_statsDirtyCounter > 0)
            {
                _statsDirtyCounter = 0;
                _store.SaveStats();
            }
            _store.FlushHistoryIfDirty();
        }

        private void RebuildBookmarksBar()
        {
            _bookmarksBar.Controls.Clear();
            _bookmarksBar.Visible = _store.Settings.ShowBookmarksBar;
            if (!_store.Settings.ShowBookmarksBar) return;

            foreach (BookmarkItem bm in _store.Bookmarks)
            {
                string targetUrl = bm.Url;
                Button b = new Button
                {
                    Text = bm.Title,
                    AutoSize = true,
                    Height = 22,
                    BackColor = ColToolbar,
                    ForeColor = ColMuted,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.1f),
                    Margin = new Padding(0, 0, 4, 0),
                    Cursor = Cursors.Hand
                };
                BookmarkItem bmRef = bm;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = ColSurface;
                b.Click += (s, e) => { if (_activeTab != null) NavigateTab(_activeTab, targetUrl); };
                ContextMenuStrip bmMenu = new ContextMenuStrip();
                bmMenu.Items.Add("Apri in nuova scheda", null, (s, e) => AddNewTab(targetUrl, true));
                bmMenu.Items.Add("Elimina preferito", null, (s, e) =>
                {
                    _store.Bookmarks.Remove(bmRef);
                    _store.SaveBookmarks();
                    RebuildBookmarksBar();
                });
                b.ContextMenuStrip = bmMenu;
                _bookmarksBar.Controls.Add(b);
            }
        }

        private void AddCurrentPageBookmark()
        {
            if (_activeTab == null || _activeTab.IsNewTab || string.IsNullOrWhiteSpace(_activeTab.Url)) return;
            string url = _activeTab.Url;
            foreach (BookmarkItem existing in _store.Bookmarks)
            {
                if (string.Equals(existing.Url, url, StringComparison.OrdinalIgnoreCase))
                {
                    _lblStatus.Text = "Already bookmarked.";
                    return;
                }
            }
            string title = string.IsNullOrWhiteSpace(_activeTab.Title) ? ShieldEngine.NormalizeHost(url) : _activeTab.Title;
            if (title.Length > 24) title = title.Substring(0, 24) + "…";
            _store.Bookmarks.Add(new BookmarkItem { Title = title, Url = url });
            _store.SaveBookmarks();
            RebuildBookmarksBar();
            _lblStatus.Text = "Bookmarked: " + title;
        }

        private void OpenSecurityPopup()
        {
            string url = _activeTab != null ? _activeTab.Url : "";
            UrlRiskReport risk = _shields.AnalyzeUrlRisk(url);
            SecurityPopup popup = new SecurityPopup(url, risk, !_store.Settings.AggressiveLowRamMode);
            popup.Location = _lblSecurity.PointToScreen(new Point(0, _lblSecurity.Height + 6));
            popup.Show();
        }

        private void OpenShieldsPopup()
        {
            string host = (_activeTab != null && !_activeTab.IsNewTab) ? ShieldEngine.NormalizeHost(_activeTab.Url) : "";
            int tabCount = _activeTab != null ? _activeTab.BlockedCount : 0;

            ShieldsPopup popup = new ShieldsPopup(host, tabCount, _store, _shields, GetTotalRamMb());
            popup.Location = _btnShields.PointToScreen(new Point(_btnShields.Width - popup.Width, _btnShields.Height + 4));
            popup.SettingsChanged += () => { RefreshPrivacyScript(); UpdateAddressAndShieldsUI(); };
            popup.SleepTabsRequested += () => SleepInactiveTabs(true);
            popup.ClearDataRequested += async () => await ClearAllBrowsingDataAsync();
            popup.OpenSettingsRequested += () => OpenSettingsDialog();
            popup.UpdateFiltersRequested += async () => await UpdateFilterListsAsync(false);
            popup.Show();
        }

        private void OpenHistoryDialog()
        {
            using (HistoryDialog dlg = new HistoryDialog(_store))
            {
                dlg.OpenUrlRequested += url => AddNewTab(url, true);
                dlg.ShowDialog(this);
            }
        }

        private void OpenBookmarksDialog()
        {
            using (BookmarksDialog dlg = new BookmarksDialog(_store))
            {
                dlg.OpenUrlRequested += url => AddNewTab(url, true);
                dlg.BookmarksChanged += () => RebuildBookmarksBar();
                dlg.ShowDialog(this);
            }
        }

        private void OpenDownloadsDialog()
        {
            using (DownloadsDialog dlg = new DownloadsDialog(_downloads))
            {
                dlg.ShowDialog(this);
            }
        }

        private CoreWebView2 FindAnyCoreWebView2()
        {
            if (_activeTab != null && _activeTab.WebView != null && _activeTab.WebView.CoreWebView2 != null)
                return _activeTab.WebView.CoreWebView2;
            foreach (BrowserTab t in _tabs)
            {
                if (t.WebView != null && t.WebView.CoreWebView2 != null)
                    return t.WebView.CoreWebView2;
            }
            return null;
        }

        private async Task ClearAllBrowsingDataAsync()
        {
            try
            {
                CoreWebView2 core = FindAnyCoreWebView2();
                if (core != null)
                    await core.Profile.ClearBrowsingDataAsync();
                _store.ClearHistory();
                _store.ClearSession();
                _lblStatus.Text = "Cookie, cache, storage, sessione e cronologia cancellati.";
            }
            catch (Exception ex) { _lblStatus.Text = "Avviso pulizia dati: " + ex.Message; }
        }

        private static void ApplyThemeColors(string preset, string accentHex)
        {
            switch ((preset ?? "Midnight").ToLowerInvariant())
            {
                case "oled":
                case "oled black":
                    ColBgDark = Color.FromArgb(6, 7, 10);
                    ColToolbar = Color.FromArgb(14, 15, 20);
                    ColSurface = Color.FromArgb(24, 26, 34);
                    ColTabActive = Color.FromArgb(18, 20, 28);
                    ColTabInactive = Color.FromArgb(6, 7, 10);
                    ColBorder = Color.FromArgb(34, 38, 50);
                    break;
                case "nord":
                    ColBgDark = Color.FromArgb(36, 41, 51);
                    ColToolbar = Color.FromArgb(46, 52, 64);
                    ColSurface = Color.FromArgb(59, 66, 82);
                    ColTabActive = Color.FromArgb(52, 59, 73);
                    ColTabInactive = Color.FromArgb(36, 41, 51);
                    ColBorder = Color.FromArgb(76, 86, 106);
                    break;
                case "graphite":
                    ColBgDark = Color.FromArgb(24, 24, 27);
                    ColToolbar = Color.FromArgb(34, 34, 38);
                    ColSurface = Color.FromArgb(48, 48, 54);
                    ColTabActive = Color.FromArgb(40, 40, 46);
                    ColTabInactive = Color.FromArgb(24, 24, 27);
                    ColBorder = Color.FromArgb(63, 63, 70);
                    break;
                case "purple haze":
                    ColBgDark = Color.FromArgb(18, 13, 30);
                    ColToolbar = Color.FromArgb(28, 20, 46);
                    ColSurface = Color.FromArgb(42, 31, 68);
                    ColTabActive = Color.FromArgb(34, 25, 56);
                    ColTabInactive = Color.FromArgb(18, 13, 30);
                    ColBorder = Color.FromArgb(62, 46, 98);
                    break;
                default: // Midnight
                    ColBgDark = Color.FromArgb(16, 18, 26);
                    ColToolbar = Color.FromArgb(24, 27, 38);
                    ColSurface = Color.FromArgb(35, 39, 54);
                    ColTabActive = Color.FromArgb(28, 32, 46);
                    ColTabInactive = Color.FromArgb(16, 18, 26);
                    ColBorder = Color.FromArgb(44, 49, 68);
                    break;
            }
            ColAccent = CustomizeDialog.ParseHex(accentHex);
        }

        private void ApplyThemeToUI()
        {
            BackColor = ColBgDark;
            _contentHost.BackColor = ColBgDark;
            _tabBarPanel.BackColor = _incognito ? Color.FromArgb(30, 18, 44) : ColBgDark;
            _btnNewTab.BackColor = ColBgDark;
            _navBar.BackColor = ColToolbar;
            _bookmarksBar.BackColor = ColToolbar;
            _findBar.BackColor = ColToolbar;
            _txtFind.BackColor = ColSurface;
            _statusBar.BackColor = ColBgDark;
            _statusBar.Visible = _store.Settings.ShowStatusBar;
            _divider.BackColor = ColBorder;
            _urlBoxWrap.BackColor = ColSurface;
            _txtUrl.BackColor = ColSurface;
            if (_sp1 != null) _sp1.BackColor = ColToolbar;
            if (_sp2 != null) _sp2.BackColor = ColToolbar;
            if (_spL != null) _spL.BackColor = ColToolbar;
            if (_spR != null) _spR.BackColor = ColToolbar;

            Button[] navBtns = new[] { _btnBack, _btnForward, _btnReload, _btnHome, _btnBookmark, _btnDownloads, _btnHistory, _btnCustomize, _btnSettings };
            foreach (Button b in navBtns)
            {
                if (b == null) continue;
                b.BackColor = ColToolbar;
                b.FlatAppearance.MouseOverBackColor = ColSurface;
            }

            foreach (BrowserTab t in _tabs)
            {
                bool active = (t == _activeTab);
                t.TabHeaderPanel.BackColor = active ? ColTabActive : ColTabInactive;
                t.TabTitleLabel.ForeColor = active ? ColText : ColMuted;
                t.AccentBar.BackColor = active ? ColAccent : Color.Transparent;
                if (t.WebView != null) t.WebView.DefaultBackgroundColor = ColBgDark;
            }

            RebuildBookmarksBar();
            UpdateAddressAndShieldsUI();
        }

        private void OpenCustomizeDialog()
        {
            using (CustomizeDialog dlg = new CustomizeDialog(_store))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ApplyThemeColors(_store.Settings.ThemePreset, _store.Settings.AccentColorHex);
                    RefreshPrivacyScript();
                    ApplyThemeToUI();
                    if (_activeTab != null && _activeTab.IsNewTab)
                        ShowNewTabPage(_activeTab);
                    _lblStatus.Text = "Personalizzazione salvata.";
                }
            }
        }

        private void OpenSettingsDialog()
        {
            using (SettingsDialog dlg = new SettingsDialog(_store, _shields, _blocklistPath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    RefreshPrivacyScript();
                    _statusBar.Visible = _store.Settings.ShowStatusBar;
                    RebuildBookmarksBar();
                    UpdateAddressAndShieldsUI();
                    _lblStatus.Text = "Impostazioni salvate · " + _shields.RuleCount.ToString("N0") + " regole scudo attive.";
                }
            }
        }

        private void OpenPrivateWindow()
        {
            try { Process.Start(Application.ExecutablePath, "--incognito"); } catch { }
        }

        private async void OnFormClosingCleanup(object sender, FormClosingEventArgs e)
        {
            if (!_incognito && _store.Settings.ClearDataOnExit && !_exitCleanupDone)
            {
                CoreWebView2 core = FindAnyCoreWebView2();
                if (core != null)
                {
                    e.Cancel = true;
                    if (_exitCleanupRunning) return;
                    _exitCleanupRunning = true;
                    _maintenanceTimer.Stop();
                    try
                    {
                        Task clearTask = core.Profile.ClearBrowsingDataAsync();
                        await Task.WhenAny(clearTask, Task.Delay(3000));
                    }
                    catch { }
                    _store.ClearHistory();
                    _store.ClearSession();
                    _exitCleanupDone = true;
                    if (!IsDisposed) Close();
                    return;
                }
                _store.ClearHistory();
                _store.ClearSession();
            }

            _maintenanceTimer.Stop();
            _store.SaveStats();
            _store.FlushHistoryIfDirty();

            if (!_incognito && !_store.Settings.ClearDataOnExit)
            {
                if (_store.Settings.RestoreSessionOnStartup)
                {
                    List<string> urls = new List<string>();
                    foreach (BrowserTab t in _tabs)
                    {
                        if (!t.IsNewTab && !string.IsNullOrEmpty(t.Url)) urls.Add(t.Url);
                    }
                    _store.SaveSession(urls);
                }
                else
                {
                    _store.ClearSession();
                }
            }

            if (_toolTip != null) { _toolTip.Dispose(); _toolTip = null; }
            if (_appIconSmall != null && _appIconSmall != _appIcon) { _appIconSmall.Dispose(); _appIconSmall = null; }
            if (_appIcon != null) { _appIcon.Dispose(); _appIcon = null; }

            foreach (BrowserTab tab in _tabs)
            {
                try
                {
                    if (tab.WebView != null) { tab.WebView.Dispose(); tab.WebView = null; }
                }
                catch { }
            }

            if (_incognito && Directory.Exists(_userDataDir))
            {
                try { Directory.Delete(_userDataDir, true); } catch { }
            }
        }
    }
}