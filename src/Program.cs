using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("DeskChat")]
[assembly: AssemblyDescription("DeskChat - Cliente leve de mensageria")]
[assembly: AssemblyProduct("DeskChat")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]

namespace DeskChat
{
    internal static class NativeMethods
    {
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int HWND_BROADCAST = 0xFFFF;
        public static readonly int WM_SHOW_DESKCHAT = RegisterWindowMessage("DeskChat_ShowExistingInstance_v1");

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("psapi.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static void EnableDarkTitleBar(IntPtr handle)
        {
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
            }
            catch
            {
            }
        }

        public static void TrimHostMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                EmptyWorkingSet(Process.GetCurrentProcess().Handle);
            }
            catch
            {
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private const string AppName = "DeskChat";
        private const string TargetUrl = "https://web.whatsapp.com/";

        private readonly string _dataRoot;
        private readonly string _webViewDataDir;
        private readonly string _stateFile;
        private readonly string _prefsFile;

        private WebView2 _webView;
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _privacyMenuItem;
        private ToolStripMenuItem _updateMenuItem;
        private Icon _appIcon;
        private bool _reallyExiting = false;
        private bool _privacyNotifications = false;
        private bool _isLoaded = false;
        private bool _checkingUpdate = false;
        private bool _balloonForUpdate = false;
        private UpdateInfo _pendingUpdate = null;
        private DateTime _lastNotificationUtc = DateTime.MinValue;

        public MainForm()
        {
            _dataRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppName
            );
            _webViewDataDir = Path.Combine(_dataRoot, "WebView2Data");
            _stateFile = Path.Combine(_dataRoot, "window-state.txt");
            _prefsFile = Path.Combine(_dataRoot, "prefs.txt");

            Directory.CreateDirectory(_dataRoot);
            LoadPrefs();

            _appIcon = LoadEmbeddedIcon();

            this.Text = AppName;
            this.Icon = _appIcon;
            this.BackColor = Color.FromArgb(17, 27, 33);
            this.MinimumSize = new Size(760, 520);
            this.StartPosition = FormStartPosition.Manual;

            RestoreWindowState();
            SetupTrayIcon();
            SetupWebView();

            this.HandleCreated += OnFormHandleCreated;
            this.Load += OnFormLoad;
            this.FormClosing += OnFormClosing;
            this.ResizeEnd += OnWindowBoundsChanged;
        }

        private Icon LoadEmbeddedIcon()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                Stream stream = asm.GetManifestResourceStream("deskchat.ico");
                if (stream != null)
                {
                    return new Icon(stream);
                }
            }
            catch
            {
            }

            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        private void OnFormHandleCreated(object sender, EventArgs e)
        {
            NativeMethods.EnableDarkTitleBar(this.Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SHOW_DESKCHAT)
            {
                ShowAndFocus();
                return;
            }
            base.WndProc(ref m);
        }

        private void SetupTrayIcon()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem openItem = new ToolStripMenuItem("Abrir " + AppName);
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowAndFocus(); };

            ToolStripMenuItem reloadItem = new ToolStripMenuItem("Recarregar");
            reloadItem.Click += delegate
            {
                if (_webView != null && _webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.Reload();
                }
            };

            ToolStripMenuItem optimizeItem = new ToolStripMenuItem("Otimizar memória");
            optimizeItem.Click += delegate { OptimizeMemoryNow(); };

            _privacyMenuItem = new ToolStripMenuItem("Ocultar prévia nas notificações");
            _privacyMenuItem.CheckOnClick = true;
            _privacyMenuItem.Checked = _privacyNotifications;
            _privacyMenuItem.CheckedChanged += delegate
            {
                _privacyNotifications = _privacyMenuItem.Checked;
                SavePrefs();
            };

            _updateMenuItem = new ToolStripMenuItem("Verificar atualizações (v" + Updater.CurrentVersionText + ")");
            _updateMenuItem.Click += delegate { CheckUpdatesAsync(true); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Sair");
            exitItem.Click += delegate
            {
                ExitApplication();
            };

            menu.Items.Add(openItem);
            menu.Items.Add(reloadItem);
            menu.Items.Add(optimizeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_privacyMenuItem);
            menu.Items.Add(_updateMenuItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _appIcon;
            _trayIcon.Text = AppName;
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;

            _trayIcon.MouseClick += delegate(object s, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left)
                {
                    if (this.Visible && this.WindowState != FormWindowState.Minimized && this.ContainsFocus)
                    {
                        HideToTray();
                    }
                    else
                    {
                        ShowAndFocus();
                    }
                }
            };

            _trayIcon.BalloonTipClicked += delegate
            {
                if (_balloonForUpdate && _pendingUpdate != null)
                {
                    _balloonForUpdate = false;
                    PromptAndInstallUpdate(_pendingUpdate);
                }
                else
                {
                    ShowAndFocus();
                }
            };
        }

        private void SetupWebView()
        {
            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = Color.FromArgb(17, 27, 33);
            this.Controls.Add(_webView);
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            _isLoaded = true;
            NativeMethods.EnableDarkTitleBar(this.Handle);

            try
            {
                string browserArgs =
                    "--auto-accept-camera-and-microphone-capture " +
                    "--autoplay-policy=no-user-gesture-required " +
                    "--js-flags=--optimize-for-size " +
                    "--disable-background-networking " +
                    "--disable-component-update " +
                    "--disable-domain-reliability " +
                    "--disable-sync " +
                    "--metrics-recording-only";

                CoreWebView2EnvironmentOptions options = new CoreWebView2EnvironmentOptions(browserArgs);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, _webViewDataDir, options);
                await _webView.EnsureCoreWebView2Async(env);

                CoreWebView2 core = _webView.CoreWebView2;

                string ua = core.Settings.UserAgent;
                if (!string.IsNullOrEmpty(ua) && ua.IndexOf("WebView", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ua = ua.Replace("WebView", "").Trim();
                    core.Settings.UserAgent = ua;
                }

                core.IsMuted = false;
                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.AreBrowserAcceleratorKeysEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = true;
                core.Settings.AreDevToolsEnabled = false;

                // Pre-concede permissoes de midia e comunicacao no perfil antes de carregar o WhatsApp Web
                await GrantProfilePermissionsAsync(core.Profile, "https://web.whatsapp.com");

                core.PermissionRequested += OnPermissionRequested;
                core.FrameCreated += OnFrameCreated;
                core.NewWindowRequested += OnNewWindowRequested;
                core.NavigationStarting += OnNavigationStarting;
                core.DocumentTitleChanged += OnDocumentTitleChanged;
                core.WebMessageReceived += OnWebMessageReceived;

                // Ponte leve e compativel para notificacoes nativas no Windows
                string notifyBridgeScript =
                    "(function() {\n" +
                    "  try {\n" +
                    "    var NativeNotif = function(title, options) {\n" +
                    "      options = options || {};\n" +
                    "      this.title = title || '';\n" +
                    "      this.body = options.body || '';\n" +
                    "      this.tag = options.tag || '';\n" +
                    "      this.silent = !!options.silent;\n" +
                    "      this.onclick = null;\n" +
                    "      this.onclose = null;\n" +
                    "      this.onerror = null;\n" +
                    "      this.onshow = null;\n" +
                    "      this.close = function() {};\n" +
                    "      this.addEventListener = function() {};\n" +
                    "      this.removeEventListener = function() {};\n" +
                    "      if (!this.silent && window.chrome && window.chrome.webview) {\n" +
                    "        window.chrome.webview.postMessage('NOTIFY||' + this.title + '||' + this.body);\n" +
                    "      }\n" +
                    "    };\n" +
                    "    NativeNotif.permission = 'granted';\n" +
                    "    NativeNotif.maxActions = 0;\n" +
                    "    NativeNotif.requestPermission = function(cb) {\n" +
                    "      if (typeof cb === 'function') { try { cb('granted'); } catch (e) {} }\n" +
                    "      return Promise.resolve('granted');\n" +
                    "    };\n" +
                    "    Object.defineProperty(window, 'Notification', {\n" +
                    "      value: NativeNotif,\n" +
                    "      writable: true,\n" +
                    "      configurable: true\n" +
                    "    });\n" +
                    "  } catch (e) {}\n" +
                    "})();";

                await core.AddScriptToExecuteOnDocumentCreatedAsync(notifyBridgeScript);

                core.Navigate(TargetUrl);

                // Verificacao silenciosa de atualizacao 15s apos iniciar
                ScheduleSilentUpdateCheck();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Não foi possível inicializar o WebView2:\n\n" + ex.Message,
                    AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }

        private async void ScheduleSilentUpdateCheck()
        {
            try
            {
                await Task.Delay(15000);
                if (!this.IsDisposed && !_reallyExiting)
                {
                    CheckUpdatesAsync(false);
                }
            }
            catch
            {
            }
        }

        private async void CheckUpdatesAsync(bool interactive)
        {
            if (_checkingUpdate)
            {
                return;
            }

            if (interactive && _pendingUpdate != null)
            {
                PromptAndInstallUpdate(_pendingUpdate);
                return;
            }

            _checkingUpdate = true;
            try
            {
                UpdateInfo update = await Updater.CheckForUpdateAsync();
                if (update != null)
                {
                    _pendingUpdate = update;
                    _updateMenuItem.Text = "Atualizar para " + update.TagName + " disponível!";
                    _updateMenuItem.Font = new Font(_updateMenuItem.Font, FontStyle.Bold);

                    if (interactive)
                    {
                        PromptAndInstallUpdate(update);
                    }
                    else
                    {
                        _balloonForUpdate = true;
                        _trayIcon.ShowBalloonTip(
                            6000,
                            AppName + " — Atualização disponível",
                            "A versão " + update.TagName + " está disponível. Clique aqui para atualizar.",
                            ToolTipIcon.Info
                        );
                    }
                }
                else if (interactive)
                {
                    MessageBox.Show(
                        "Você já está usando a versão mais recente do " + AppName + " (v" + Updater.CurrentVersionText + ").",
                        AppName,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                }
            }
            catch (Exception ex)
            {
                if (interactive)
                {
                    MessageBox.Show(
                        "Não foi possível verificar atualizações agora:\n\n" + ex.Message,
                        AppName,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                }
            }
            finally
            {
                _checkingUpdate = false;
            }
        }

        private async void PromptAndInstallUpdate(UpdateInfo update)
        {
            DialogResult res = MessageBox.Show(
                "Nova versão disponível: " + update.TagName + " (atual: v" + Updater.CurrentVersionText + ").\n\n" +
                "Deseja baixar e instalar a atualização agora? O " + AppName + " será reiniciado automaticamente sem perder seu login.",
                AppName + " — Atualização",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            );

            if (res != DialogResult.Yes)
            {
                return;
            }

            _updateMenuItem.Enabled = false;
            _updateMenuItem.Text = "Baixando " + update.TagName + "...";

            try
            {
                await Updater.DownloadAndLaunchUpdaterAsync(update);
                ExitApplication();
            }
            catch (Exception ex)
            {
                _updateMenuItem.Enabled = true;
                _updateMenuItem.Text = "Atualizar para " + update.TagName + " disponível!";
                MessageBox.Show(
                    "Falha ao baixar/aplicar a atualização:\n\n" + ex.Message,
                    AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }

        private async void OptimizeMemoryNow()
        {
            try
            {
                SetLowMemoryMode(true);
                NativeMethods.TrimHostMemory();
                if (this.Visible && this.WindowState != FormWindowState.Minimized)
                {
                    await Task.Delay(1500);
                    if (this.Visible && !this.IsDisposed)
                    {
                        SetLowMemoryMode(false);
                    }
                }
            }
            catch
            {
            }
        }

        private static async Task GrantProfilePermissionsAsync(CoreWebView2Profile profile, string origin)
        {
            if (profile == null) return;

            CoreWebView2PermissionKind[] kinds = new CoreWebView2PermissionKind[]
            {
                CoreWebView2PermissionKind.Microphone,
                CoreWebView2PermissionKind.Camera,
                CoreWebView2PermissionKind.Notifications,
                CoreWebView2PermissionKind.ClipboardRead,
                CoreWebView2PermissionKind.Autoplay,
                CoreWebView2PermissionKind.MultipleAutomaticDownloads,
                CoreWebView2PermissionKind.PersistentStorage,
                CoreWebView2PermissionKind.WindowManagement
            };

            foreach (CoreWebView2PermissionKind kind in kinds)
            {
                try
                {
                    await profile.SetPermissionStateAsync(kind, origin, CoreWebView2PermissionState.Allow);
                }
                catch
                {
                }
            }
        }

        private void OnFrameCreated(object sender, CoreWebView2FrameCreatedEventArgs e)
        {
            try
            {
                if (e.Frame != null)
                {
                    e.Frame.PermissionRequested += OnPermissionRequested;
                    e.Frame.FrameCreated += OnFrameCreated;
                }
            }
            catch
            {
            }
        }

        private void OnPermissionRequested(object sender, CoreWebView2PermissionRequestedEventArgs e)
        {
            try
            {
                bool allowedOrigin = false;
                if (string.IsNullOrEmpty(e.Uri) || e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                {
                    allowedOrigin = true;
                }
                else
                {
                    Uri uri;
                    if (Uri.TryCreate(e.Uri, UriKind.Absolute, out uri) && IsAllowedHost(uri.Host))
                    {
                        allowedOrigin = true;
                    }
                }

                if (allowedOrigin)
                {
                    if (e.PermissionKind == CoreWebView2PermissionKind.Notifications ||
                        e.PermissionKind == CoreWebView2PermissionKind.Microphone ||
                        e.PermissionKind == CoreWebView2PermissionKind.Camera ||
                        e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead ||
                        e.PermissionKind == CoreWebView2PermissionKind.Autoplay ||
                        e.PermissionKind == CoreWebView2PermissionKind.MultipleAutomaticDownloads ||
                        e.PermissionKind == CoreWebView2PermissionKind.PersistentStorage ||
                        e.PermissionKind == CoreWebView2PermissionKind.WindowManagement)
                    {
                        e.State = CoreWebView2PermissionState.Allow;
                        e.SavesInProfile = true;
                        e.Handled = true;
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Uri))
            {
                return;
            }

            Uri uri;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out uri))
            {
                if (!IsAllowedHost(uri.Host) && (uri.Scheme == "http" || uri.Scheme == "https"))
                {
                    e.Handled = true;
                    OpenExternalUrl(e.Uri);
                }
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Uri))
            {
                return;
            }

            if (e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
                e.Uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) ||
                e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Uri uri;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out uri))
            {
                if (!IsAllowedHost(uri.Host) && (uri.Scheme == "http" || uri.Scheme == "https"))
                {
                    e.Cancel = true;
                    OpenExternalUrl(e.Uri);
                }
            }
        }

        private void OnDocumentTitleChanged(object sender, object e)
        {
            if (_webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            string rawTitle = _webView.CoreWebView2.DocumentTitle ?? "";
            // Mantem titulo discreto: extrai apenas contagem de nao lidas ex: "(3)"
            Match m = Regex.Match(rawTitle, @"\((\d+)\)");
            if (m.Success)
            {
                string badge = "(" + m.Groups[1].Value + ")";
                this.Text = AppName + " " + badge;
                _trayIcon.Text = AppName + " " + badge;
            }
            else
            {
                this.Text = AppName;
                _trayIcon.Text = AppName;
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string msg = e.TryGetWebMessageAsString();
                if (string.IsNullOrEmpty(msg) || !msg.StartsWith("NOTIFY||"))
                {
                    return;
                }

                // Se a janela ja estiver visivel e em foco, nao precisa disparar toast
                if (this.Visible && this.WindowState != FormWindowState.Minimized && Form.ActiveForm == this)
                {
                    return;
                }

                // Throttle de 1.2s para evitar travamento em rajadas de notificacoes ao reconectar
                DateTime now = DateTime.UtcNow;
                if ((now - _lastNotificationUtc).TotalMilliseconds < 1200)
                {
                    return;
                }
                _lastNotificationUtc = now;

                string[] parts = msg.Split(new string[] { "||" }, 3, StringSplitOptions.None);
                string title = parts.Length > 1 ? parts[1] : AppName;
                string body = parts.Length > 2 ? parts[2] : "Nova mensagem";

                if (_privacyNotifications)
                {
                    title = AppName;
                    body = "Você recebeu uma nova mensagem.";
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(title)) title = AppName;
                    if (string.IsNullOrWhiteSpace(body)) body = "Nova mensagem";
                }

                _balloonForUpdate = false;
                _trayIcon.ShowBalloonTip(4000, title, body, ToolTipIcon.None);
            }
            catch
            {
            }
        }

        private static bool IsAllowedHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string h = host.ToLowerInvariant();
            return h == "web.whatsapp.com" ||
                   h.EndsWith(".whatsapp.com") ||
                   h.EndsWith(".whatsapp.net");
        }

        private static void OpenExternalUrl(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        public void ShowAndFocus()
        {
            SetLowMemoryMode(false);
            if (!this.Visible)
            {
                this.Show();
            }
            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            this.Activate();
            NativeMethods.SetForegroundWindow(this.Handle);
        }

        private void HideToTray()
        {
            SaveWindowState();
            this.Hide();
            SetLowMemoryMode(true);
            NativeMethods.TrimHostMemory();
        }

        private void SetLowMemoryMode(bool low)
        {
            try
            {
                if (_webView != null && _webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.MemoryUsageTargetLevel = low
                        ? CoreWebView2MemoryUsageTargetLevel.Low
                        : CoreWebView2MemoryUsageTargetLevel.Normal;
                }
            }
            catch
            {
            }
        }

        private void ExitApplication()
        {
            _reallyExiting = true;
            SaveWindowState();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
            }
            Application.Exit();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_reallyExiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            SaveWindowState();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
        }

        private void OnWindowBoundsChanged(object sender, EventArgs e)
        {
            if (_isLoaded && this.Visible)
            {
                SaveWindowState();
            }
        }

        private void RestoreWindowState()
        {
            Rectangle defaultBounds = GetCenteredBounds(1220, 820);
            try
            {
                if (File.Exists(_stateFile))
                {
                    string[] parts = File.ReadAllText(_stateFile).Trim().Split(';');
                    if (parts.Length >= 5)
                    {
                        int x = int.Parse(parts[0]);
                        int y = int.Parse(parts[1]);
                        int w = int.Parse(parts[2]);
                        int h = int.Parse(parts[3]);
                        bool maximized = parts[4] == "1";

                        Rectangle saved = new Rectangle(x, y, Math.Max(w, 760), Math.Max(h, 520));
                        if (IsVisibleOnAnyScreen(saved))
                        {
                            this.Bounds = saved;
                            if (maximized)
                            {
                                this.WindowState = FormWindowState.Maximized;
                            }
                            return;
                        }
                    }
                }
            }
            catch
            {
            }

            this.Bounds = defaultBounds;
        }

        private void SaveWindowState()
        {
            try
            {
                Rectangle bounds = (this.WindowState == FormWindowState.Normal) ? this.Bounds : this.RestoreBounds;
                string state = string.Format(
                    "{0};{1};{2};{3};{4}",
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height,
                    this.WindowState == FormWindowState.Maximized ? "1" : "0"
                );
                File.WriteAllText(_stateFile, state);
            }
            catch
            {
            }
        }

        private void LoadPrefs()
        {
            try
            {
                if (File.Exists(_prefsFile))
                {
                    string content = File.ReadAllText(_prefsFile).Trim();
                    _privacyNotifications = (content == "privacy=1");
                }
            }
            catch
            {
            }
        }

        private void SavePrefs()
        {
            try
            {
                File.WriteAllText(_prefsFile, _privacyNotifications ? "privacy=1" : "privacy=0");
            }
            catch
            {
            }
        }

        private static Rectangle GetCenteredBounds(int width, int height)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(width, wa.Width - 40);
            int h = Math.Min(height, wa.Height - 40);
            int x = wa.Left + (wa.Width - w) / 2;
            int y = wa.Top + (wa.Height - h) / 2;
            return new Rectangle(x, y, w, h);
        }

        private static bool IsVisibleOnAnyScreen(Rectangle rect)
        {
            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle inter = Rectangle.Intersect(screen.WorkingArea, rect);
                if (inter.Width >= 120 && inter.Height >= 80)
                {
                    return true;
                }
            }
            return false;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\DeskChat_SingleInstance_Mutex_v1", out createdNew))
            {
                if (!createdNew)
                {
                    NativeMethods.PostMessage(
                        (IntPtr)NativeMethods.HWND_BROADCAST,
                        NativeMethods.WM_SHOW_DESKCHAT,
                        IntPtr.Zero,
                        IntPtr.Zero
                    );
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
