using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace TinyCalc;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private Forms.NotifyIcon? _tray;
    private bool _reallyExit;
    private bool _justCalculated;
    private double _lastResult;
    private int _historyIndex = -1;   // -1 = editing current draft
    private string _draft = "";
    private bool _navHistory;          // setting text from history navigation

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Load();
        ApplyTheme();
        SourceInitialized += (_, _) =>
        {
            ApplyDwmColors();
            // Primary theme-change signal: WM_SETTINGCHANGE arrives on the
            // UI thread, unlike SystemEvents which can fire elsewhere.
            var src = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            src?.AddHook(WndProcHook);
        };
        // Follow Windows theme changes while running.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) =>
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        };

        RestoreWindowBounds();
        ApplyDisplaySettings(adjustHeight: false);

        InputBox.PreviewKeyDown += InputBox_PreviewKeyDown;
        InputBox.TextChanged += (_, _) =>
        {
            if (!_navHistory) { _historyIndex = -1; }
            if (!_justCalculated) { /* plain edit */ }
        };
        LocationChanged += (_, _) => SaveBounds();
        SizeChanged += (_, _) => { SaveBounds(); ApplyDock(); };
        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        Activated += (_, _) => { _isActive = true; _coveredStreak = 0; };
        Deactivated += (_, _) => { _isActive = false; _lastDeactivatedUtc = DateTime.UtcNow; _coveredStreak = 0; };

        Loaded += (_, _) =>
        {
            // Fit the height exactly (also heals any drift saved by older versions).
            NormalizeHeightToField();
            ApplyDock();
            ApplyBallSettings();
            InputBox.Focus();
            InputBox.SelectAll();
            // Everything that is not needed to show the window waits until
            // after the first render: loading WinForms for the tray icon and
            // the registry self-heal were part of the time-to-window.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_tray == null) SetupTray();
                // Self-heal the startup entry: if the user enabled it, (re)write
                // the Run value with the CURRENT exe path. This covers a missing
                // Run key, a path left stale by moving the app to another folder,
                // and a Task Manager "disabled" flag.
                if (_settings.StartWithWindows) _ = SettingsService.ApplyStartupAsync(true);
            }), System.Windows.Threading.DispatcherPriority.Background);
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // ---------- Windows theme ----------

    private bool _isDarkTheme = true;

    /// <summary>True when Windows apps are set to dark mode.</summary>
    private static bool WindowsUsesDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            // 0 = dark, 1 = light; missing value means the Windows default (light).
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // SystemEvents can be raised on a non-UI thread; touching the theme
        // brushes there throws and takes the process down (v0.1.0 bug:
        // first theme switch did nothing, then the app died). Only post
        // the work to the UI thread, and never throw in a callback.
        try
        {
            if (e.Category != UserPreferenceCategory.General) return;
            // A taskbar move also arrives here; re-dock with the re-theme.
            Dispatcher.BeginInvoke(new Action(() => { ApplyTheme(); ApplyDock(); }));
        }
        catch { /* a callback must not throw */ }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        try { Dispatcher.BeginInvoke(new Action(ApplyDock)); }
        catch { /* a callback must not throw */ }
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // NEVER do work (or let an exception escape) inside a window-proc
        // callback: an unhandled exception here is a fatal user-callback
        // exception (0xc000041d) and kills the process - that is what
        // v0.1.1 did when the theme changed. Only note the change and
        // post the actual work to the dispatcher queue.
        try
        {
            const int WM_SETTINGCHANGE = 0x001A;
            if (msg == WM_SETTINGCHANGE && lParam != IntPtr.Zero &&
                Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
            {
                Dispatcher.BeginInvoke(new Action(ApplyTheme));
            }
        }
        catch { /* a hook must not throw */ }
        return IntPtr.Zero;
    }

    private void SetBrush(string key, string hex)
    {
        if (Resources[key] is SolidColorBrush brush)
            brush.Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
    }

    /// <summary>Colour the window after the Windows app theme.</summary>
    private void ApplyTheme()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ApplyTheme));
            return;
        }
        try
        {
            ApplyThemeCore();
        }
        catch (Exception ex)
        {
            // A cosmetic feature must never take the app down. Log instead.
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TinyCalc");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "theme-error.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}\n");
            }
            catch { /* logging is best-effort */ }
        }
    }

    private void ApplyThemeCore()
    {
        _isDarkTheme = WindowsUsesDarkTheme();
        if (_isDarkTheme)
        {
            SetBrush("BgBrush", "#1F2A44");
            SetBrush("TitleTextBrush", "#9FB3D9");
            SetBrush("CloseBrush", "#FFFFFF");
            SetBrush("CloseHoverBrush", "#33456B");
            SetBrush("ClosePressedBrush", "#16203A");
        }
        else
        {
            SetBrush("BgBrush", "#EDF2F9");
            SetBrush("TitleTextBrush", "#3D5A80");
            SetBrush("CloseBrush", "#1F2A44");
            SetBrush("CloseHoverBrush", "#D9E4F5");
            SetBrush("ClosePressedBrush", "#C2D2EC");
        }
        ApplyDwmColors();
    }

    /// <summary>
    /// Windows 11 still draws a 1px border around borderless windows; colour
    /// it the same as the window background so no white line shows, and match
    /// the immersive dark mode flag to the theme. Ignored on older Windows
    /// (the calls simply fail).
    /// </summary>
    private void ApplyDwmColors()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = _isDarkTheme ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
            // Background colour as COLORREF (0x00BBGGRR).
            int bg = _isDarkTheme ? 0x00442A1F /* #1F2A44 */ : 0x00F9F2ED /* #EDF2F9 */;
            DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref bg, sizeof(int));
        }
        catch { /* cosmetic only */ }
    }

    // ---------- window / tray ----------

    private void SetupTray()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? ""),
            Text = "TinyCalc",
            Visible = true,
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("開く", null, (_, _) => ShowFromTray());
        menu.Items.Add("設定...", null, (_, _) => { ShowFromTray(); OpenSettings(); });
        menu.Items.Add("バージョン情報...", null, (_, _) => { ShowFromTray(); OpenAbout(); });
        menu.Items.Add("-");
        menu.Items.Add("終了", null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                if (IsVisible) Hide();
                else ShowFromTray();
            }
        };
    }

    /// <summary>
    /// Bring the window back: used by the tray menu, tray click, and by a
    /// second launch of the exe (signalled via App). Also rescues a window
    /// that ended up off-screen.
    /// </summary>
    public void ShowFromTray()
    {
        _inTray = false;
        _hiddenByBall = false;
        Show();
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        EnsureOnScreen();
        Activate();
        if (!Topmost)
        {
            // Nudge to the foreground even when Windows denies plain activation.
            Topmost = true;
            Topmost = false;
        }
        Dispatcher.BeginInvoke(new Action(() => { NormalizeHeightToField(); ApplyDock(); }),
            System.Windows.Threading.DispatcherPriority.Render);
        InputBox.Focus();
        InputBox.SelectAll();
    }

    private void EnsureOnScreen()
    {
        Left = Math.Min(Math.Max(Left, SystemParameters.VirtualScreenLeft),
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80);
        Top = Math.Min(Math.Max(Top, SystemParameters.VirtualScreenTop),
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_reallyExit)
        {
            // Close button = hide to tray (resident app).
            e.Cancel = true;
            _inTray = true;
            SaveBounds();
            Hide();
            UpdateBallVisibility();
            return;
        }
        SaveBounds();
        base.OnClosing(e);
    }

    private void ExitApp()
    {
        _reallyExit = true;
        _watchTimer?.Stop();
        _ball?.Close();
        _tray?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    // ---------- display settings (font / custom title bar) ----------

    private double FieldHeight => Math.Ceiling(_settings.FontSize * 1.5) + 14;

    /// <summary>
    /// Client height the window should have: field + its margins only.
    /// Since v0.1.4 there is no full-width title strip; the "TinyCalc"
    /// label sits in the button column, inside the field's height.
    /// </summary>
    private double ClientTargetHeight => FieldHeight + 12;

    private void ApplyDisplaySettings(bool adjustHeight)
    {
        // Ball mode and always-on-top are mutually exclusive by design.
        Topmost = _settings.AlwaysOnTop && !_settings.UseFloatingBall;
        try { InputBox.FontFamily = new System.Windows.Media.FontFamily(_settings.FontName); }
        catch { /* unknown font: keep default */ }
        InputBox.FontSize = _settings.FontSize;
        CloseBtn.FontSize = Math.Max(14, _settings.FontSize);
        if (adjustHeight) NormalizeHeightToField();
        else UpdateMinHeight();
    }

    // ----- actual window geometry (measured, not estimated) -----
    // The window is borderless (WindowStyle=None) with its own 16px title
    // strip, so the only OS-dependent part left is the resize border. It is
    // measured via Win32 when the height is normalized (startup, font change,
    // tray restore) — there is no runtime show/hide switching anymore.

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);

    /// <summary>Physical pixel -> DIP factor for Y.</summary>
    private double DipFactorY =>
        PresentationSource.FromVisual(this)?.CompositionTarget.TransformFromDevice.M22 ?? 1.0;

    /// <summary>Measured (client height, caption-top height) in DIPs. (0,0) when not measurable.</summary>
    private (double clientHeight, double chromeTop) MeasureClient()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !IsVisible) return (0, 0);
        if (!GetClientRect(hwnd, out var cr)) return (0, 0);
        var pt = new POINT { X = 0, Y = 0 };
        if (!ClientToScreen(hwnd, ref pt)) return (0, 0);
        if (!GetWindowRect(hwnd, out var wr)) return (0, 0);
        double f = DipFactorY;
        return ((cr.Bottom - cr.Top) * f, (pt.Y - wr.Top) * f);
    }

    private void UpdateMinHeight()
    {
        var (client, _) = MeasureClient();
        double chromeTotal = client > 0 ? Math.Max(0, Height - client) : 8;
        MinHeight = ClientTargetHeight + chromeTotal;
    }

    /// <summary>Set the window height so the client area is exactly field + margins.</summary>
    private void NormalizeHeightToField()
    {
        var (client, _) = MeasureClient();
        if (client > 0)
        {
            Height += ClientTargetHeight - client;
        }
        else
        {
            Height = ClientTargetHeight + 8;
        }
        UpdateMinHeight();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        // The field's own X: hide to tray (same as a normal close button).
        _inTray = true;
        SaveBounds();
        Hide();
        UpdateBallVisibility();
    }

    private void TitleStrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.DockToTaskbar) return; // docked: position is owned by the dock
        if (e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1)
        {
            try { DragMove(); } catch { /* released mid-drag */ }
        }
    }

    // "Move" from the right-click menu: the next drag anywhere moves the window.
    private bool _pendingMove;

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        _pendingMove = true;
        Cursor = System.Windows.Input.Cursors.SizeAll;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.DockToTaskbar) { _pendingMove = false; Cursor = System.Windows.Input.Cursors.Arrow; return; }
        if (!_pendingMove) return;
        _pendingMove = false;
        Cursor = System.Windows.Input.Cursors.Arrow;
        try { DragMove(); } catch { /* released mid-drag */ }
        e.Handled = true;
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitApp();
    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void About_Click(object sender, RoutedEventArgs e) => OpenAbout();

    private void OpenAbout()
    {
        _modalOpen = true;
        var w = new AboutWindow { Owner = this };
        w.ShowDialog();
        _modalOpen = false;
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _settings.History.Clear();
        _historyIndex = -1;
        SettingsService.Save(_settings);
    }

    private void OpenSettings()
    {
        _modalOpen = true;
        var w = new SettingsWindow(_settings) { Owner = this };
        bool ok = w.ShowDialog() == true;
        _modalOpen = false;
        if (ok)
        {
            ApplyDisplaySettings(adjustHeight: true);
            if (_settings.DockToTaskbar)
            {
                ApplyDock();
            }
            else if (_settings.Left is double fl && _settings.Top is double ft)
            {
                // Undocked: go back to the last free position (SaveBounds
                // never overwrote it while docked).
                Left = fl;
                Top = ft;
            }
            ApplyBallSettings();
            if (w.ClearHistoryRequested) _historyIndex = -1;
        }
    }

    // ---------- bounds ----------

    private void RestoreWindowBounds()
    {
        if (_settings.Width is > 0) Width = _settings.Width.Value;
        if (_settings.Height is > 0) Height = _settings.Height.Value;
        if (_settings.DockToTaskbar)
        {
            ApplyDock();
            return;
        }
        double left = _settings.Left ?? (SystemParameters.WorkArea.Width - Width) / 2;
        double top = _settings.Top ?? (SystemParameters.WorkArea.Height - Height) / 2;
        // Pull back on-screen if the saved position is outside the work area.
        left = Math.Min(Math.Max(left, SystemParameters.VirtualScreenLeft), SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80);
        top = Math.Min(Math.Max(top, SystemParameters.VirtualScreenTop), SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40);
        Left = left;
        Top = top;
    }

    /// <summary>
    /// Dock mode: sit on the bottom edge of the work area (i.e. directly
    /// above the taskbar when it is at the bottom) at the chosen side.
    /// The work area already excludes the taskbar, whatever side it is on.
    /// </summary>
    private void ApplyDock()
    {
        if (!_settings.DockToTaskbar) return;
        try
        {
            var wa = SystemParameters.WorkArea;
            double h = ActualHeight > 0 ? ActualHeight : Height;
            double newTop = wa.Bottom - h;
            double newLeft = _settings.DockPosition switch
            {
                "Right" => wa.Right - Width,
                "Center" => wa.Left + (wa.Width - Width) / 2,
                _ => wa.Left,
            };
            if (Math.Abs(Top - newTop) > 0.5) Top = newTop;
            if (Math.Abs(Left - newLeft) > 0.5) Left = newLeft;
        }
        catch { /* docking is cosmetic; never take the app down */ }
    }

    private void SaveBounds()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        if (_settings.DockToTaskbar)
        {
            // While docked, keep the last free Left/Top untouched so
            // undocking returns there; only the size follows the window.
            _settings.Width = Width;
            _settings.Height = Height;
            SettingsService.Save(_settings);
            return;
        }
        _settings.Left = Left;
        _settings.Top = Top;
        _settings.Width = Width;
        _settings.Height = Height;
        SettingsService.Save(_settings);
    }

    // ---------- floating ball (v0.1.5) ----------
    // While ball mode is on, the main window is a normal (non-topmost)
    // window. A watcher checks every 600ms whether other windows cover
    // >= 40% of it (twice in a row, and only while it is inactive, no
    // dialog is open and it was not just shown); then it hides and only
    // the ball remains. The ball is always visible in this mode (except
    // while a fullscreen app is in front, or the app is hidden to tray).

    private BallWindow? _ball;
    private System.Windows.Threading.DispatcherTimer? _watchTimer;
    private bool _isActive;
    private bool _modalOpen;
    private bool _inTray;
    private bool _hiddenByBall;
    private int _coveredStreak;
    private DateTime _lastDeactivatedUtc = DateTime.MinValue;
    private DateTime _shownUtc = DateTime.MinValue;

    private void ApplyBallSettings()
    {
        if (!_settings.UseFloatingBall)
        {
            _watchTimer?.Stop();
            _ball?.Close();
            _ball = null;
            return;
        }
        if (_ball == null)
        {
            _ball = new BallWindow();
            _ball.ShowMainRequested += ShowFromBall;
            _ball.SettingsRequested += () => { ShowFromBall(); OpenSettings(); };
            _ball.ExitRequested += ExitApp;
            _ball.PositionChanged += (l, t) =>
            {
                _settings.BallLeft = l;
                _settings.BallTop = t;
                SettingsService.Save(_settings);
            };
            var wa = SystemParameters.WorkArea;
            _ball.Left = _settings.BallLeft ?? (wa.Right - _settings.BallSize - 16);
            _ball.Top = _settings.BallTop ?? (wa.Bottom - _settings.BallSize - 16);
        }
        _ball.ApplyAppearance(_settings.BallSize, _settings.BallOpacity);
        _ball.ClampToWorkArea();
        UpdateBallVisibility();
        if (_watchTimer == null)
        {
            _watchTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(600)
            };
            _watchTimer.Tick += (_, _) => WatchTick();
        }
        _watchTimer.Start();
    }

    private void UpdateBallVisibility()
    {
        if (_ball == null) return;
        if (!_settings.UseFloatingBall || _inTray || ForegroundIsFullscreen())
        {
            if (_ball.IsVisible) _ball.Hide();
        }
        else if (!_ball.IsVisible)
        {
            _ball.Show();
        }
    }

    private void WatchTick()
    {
        try
        {
            UpdateBallVisibility();
            if (!IsVisible || _isActive || _modalOpen || _pendingMove) { _coveredStreak = 0; return; }
            if ((DateTime.UtcNow - _lastDeactivatedUtc).TotalMilliseconds < 700) return;
            if ((DateTime.UtcNow - _shownUtc).TotalMilliseconds < 1000) return;
            if (CoveredRatio() >= 0.4)
            {
                if (++_coveredStreak >= 2)
                {
                    _coveredStreak = 0;
                    _hiddenByBall = true;
                    Hide();
                    UpdateBallVisibility();
                }
            }
            else
            {
                _coveredStreak = 0;
            }
        }
        catch { /* the watcher must never take the app down */ }
    }

    /// <summary>Bring the main window to the front from the ball (hover or menu).</summary>
    private void ShowFromBall()
    {
        _inTray = false;
        _hiddenByBall = false;
        _coveredStreak = 0;
        if (!IsVisible) Show();
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, 0x0001 | 0x0002 /* NOSIZE|NOMOVE */);
        Activate();
        _shownUtc = DateTime.UtcNow;
        Dispatcher.BeginInvoke(new Action(() => { NormalizeHeightToField(); ApplyDock(); }),
            System.Windows.Threading.DispatcherPriority.Render);
        InputBox.Focus();
        InputBox.SelectAll();
    }

    // ----- occlusion measurement -----

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int val, int size);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    /// <summary>Fraction (0..1) of the main window covered by other apps' windows above it.</summary>
    private double CoveredRatio()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !IsVisible) return 0;
        if (!GetWindowRect(hwnd, out var mr)) return 0;
        long area = (long)(mr.Right - mr.Left) * (mr.Bottom - mr.Top);
        if (area <= 0) return 0;
        var rects = new List<RECT>();
        uint myPid = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (h == hwnd) return false; // everything below us does not cover us
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == myPid) return true;
            int ex = GetWindowLong(h, -20 /* GWL_EXSTYLE */);
            if ((ex & 0x20) != 0 || (ex & 0x80) != 0) return true; // transparent / tool window
            if (DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (!GetWindowRect(h, out var r)) return true;
            int x1 = Math.Max(r.Left, mr.Left), y1 = Math.Max(r.Top, mr.Top);
            int x2 = Math.Min(r.Right, mr.Right), y2 = Math.Min(r.Bottom, mr.Bottom);
            if (x2 > x1 && y2 > y1)
                rects.Add(new RECT { Left = x1, Top = y1, Right = x2, Bottom = y2 });
            return true;
        }, IntPtr.Zero);
        if (rects.Count == 0) return 0;
        // Union area by coordinate compression (exact, no double counting).
        var xs = rects.SelectMany(r => new[] { r.Left, r.Right }).Distinct().OrderBy(v => v).ToList();
        var ys = rects.SelectMany(r => new[] { r.Top, r.Bottom }).Distinct().OrderBy(v => v).ToList();
        long covered = 0;
        for (int i = 0; i + 1 < xs.Count; i++)
        {
            for (int j = 0; j + 1 < ys.Count; j++)
            {
                int cx = (xs[i] + xs[i + 1]) / 2, cy = (ys[j] + ys[j + 1]) / 2;
                if (rects.Any(r => cx >= r.Left && cx < r.Right && cy >= r.Top && cy < r.Bottom))
                    covered += (long)(xs[i + 1] - xs[i]) * (ys[j + 1] - ys[j]);
            }
        }
        return (double)covered / area;
    }

    private bool ForegroundIsFullscreen()
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            if (!GetWindowRect(fg, out var r)) return false;
            IntPtr mon = MonitorFromWindow(fg, 2 /* MONITOR_DEFAULTTONEAREST */);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;
            bool full = r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top
                     && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            if (!full) return false;
            var sb = new System.Text.StringBuilder(256);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            return cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd";
        }
        catch { return false; }
    }

    // ---------- input handling ----------

    private void InputBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Execute(InputBox.Text);
                e.Handled = true;
                break;
            case Key.Up:
                HistoryMove(-1);
                e.Handled = true;
                break;
            case Key.Down:
                if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
                {
                    ShowHistoryMenu();
                }
                else
                {
                    HistoryMove(+1);
                }
                e.Handled = true;
                break;
            case Key.F4:
                ShowHistoryMenu();
                e.Handled = true;
                break;
            case Key.Escape:
                if (_pendingMove) { _pendingMove = false; Cursor = System.Windows.Input.Cursors.Arrow; }
                else { InputBox.Clear(); _justCalculated = false; }
                e.Handled = true;
                break;
            default:
                // Continue calculating from the last result: an operator right
                // after a result keeps "result + operator" instead of replacing.
                if (_justCalculated && IsOperatorKey(e.Key))
                {
                    string op = OperatorText(e.Key, Keyboard.Modifiers);
                    if (op.Length > 0)
                    {
                        _justCalculated = false;
                        InputBox.Text = Calculator.Format(_lastResult) + op;
                        InputBox.CaretIndex = InputBox.Text.Length;
                        e.Handled = true;
                    }
                }
                else if (_justCalculated)
                {
                    _justCalculated = false; // digits etc. replace via SelectAll state
                }
                break;
        }
    }

    private static bool IsOperatorKey(Key k) =>
        k is Key.Add or Key.Subtract or Key.Multiply or Key.Divide
            or Key.OemPlus or Key.OemMinus or Key.D0 or Key.D5;

    private static string OperatorText(Key k, ModifierKeys mods)
    {
        bool shift = (mods & ModifierKeys.Shift) != 0;
        return k switch
        {
            Key.Add => "+",
            Key.Subtract or Key.OemMinus => "-",
            Key.Multiply => "*",
            Key.Divide => "/",
            Key.OemPlus => shift ? "+" : "",   // Shift+';' (JP) / Shift+'=' (US) is '+'
            Key.D5 when shift => "%",
            Key.D0 when shift => "",           // ')' — not an operator continuation
            _ => "",
        };
    }

    private void Execute(string raw)
    {
        string input = raw.Trim();
        if (input.Length == 0) return;
        AddHistory(input);

        string normalized = Calculator.Normalize(input);
        if (Calculator.LooksLikeMath(normalized))
        {
            if (Calculator.TryEvaluate(normalized, out double v, out _))
            {
                _lastResult = v;
                _justCalculated = true;
                SetText(Calculator.Format(v), selectAll: true);
            }
            else
            {
                FlashError();
            }
            return;
        }

        // Not math -> run like Win+R.
        string? err = Launcher.Run(input);
        if (err == null)
        {
            _justCalculated = false;
            SetText("", selectAll: false);
            if (_settings.HideAfterRun) Hide();
            else InputBox.Focus();
        }
        else
        {
            System.Windows.MessageBox.Show($"「{input}」が見つかりません。名前を確認してから、再実行してください。\n\n{err}",
                "TinyCalc", MessageBoxButton.OK, MessageBoxImage.Warning);
            InputBox.SelectAll();
        }
    }

    private void SetText(string text, bool selectAll)
    {
        _navHistory = true;
        InputBox.Text = text;
        _navHistory = false;
        if (selectAll) InputBox.SelectAll();
        else InputBox.CaretIndex = InputBox.Text.Length;
    }

    private async void FlashError()
    {
        System.Media.SystemSounds.Beep.Play();
        var old = InputBox.BorderBrush;
        InputBox.BorderBrush = System.Windows.Media.Brushes.Red;
        InputBox.SelectAll();
        await Task.Delay(450);
        InputBox.BorderBrush = old;
    }

    // ---------- history ----------

    private void AddHistory(string item)
    {
        if (_settings.History.LastOrDefault() != item)
        {
            _settings.History.Add(item);
            while (_settings.History.Count > 100) _settings.History.RemoveAt(0);
            SettingsService.Save(_settings);
        }
        _historyIndex = -1;
        _draft = "";
    }

    private void HistoryBtn_Click(object sender, RoutedEventArgs e) => ShowHistoryMenu();

    /// <summary>Drop-down list of past inputs, newest first.</summary>
    private void ShowHistoryMenu()
    {
        var h = _settings.History;
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = HistoryBtn,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        if (h.Count == 0)
        {
            menu.Items.Add(new System.Windows.Controls.MenuItem
            {
                Header = "(ヒストリーはありません)",
                IsEnabled = false,
            });
        }
        else
        {
            int shown = 0;
            for (int i = h.Count - 1; i >= 0 && shown < 50; i--, shown++)
            {
                int index = i;
                string text = h[i];
                var item = new System.Windows.Controls.MenuItem
                {
                    // "_" in a header is an access-key marker; double it.
                    Header = text.Replace("_", "__"),
                };
                item.Click += (_, _) =>
                {
                    _historyIndex = index;
                    SetText(text, selectAll: false);
                    InputBox.Focus();
                };
                menu.Items.Add(item);
            }
        }
        menu.IsOpen = true;
    }

    private void HistoryMove(int dir)
    {
        var h = _settings.History;
        if (h.Count == 0) return;
        if (dir < 0)
        {
            if (_historyIndex == -1) { _draft = InputBox.Text; _historyIndex = h.Count - 1; }
            else if (_historyIndex > 0) _historyIndex--;
            else return;
            SetText(h[_historyIndex], selectAll: false);
        }
        else
        {
            if (_historyIndex == -1) return;
            if (_historyIndex < h.Count - 1)
            {
                _historyIndex++;
                SetText(h[_historyIndex], selectAll: false);
            }
            else
            {
                _historyIndex = -1;
                SetText(_draft, selectAll: false);
            }
        }
    }
}
