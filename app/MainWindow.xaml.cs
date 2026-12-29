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
        Loaded += (_, _) =>
        {
            // Fit the height exactly (also heals any drift saved by older versions).
            NormalizeHeightToField();
            ApplyDock();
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
                if (_settings.StartWithWindows) SettingsService.ApplyStartup(true);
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
            SaveBounds();
            Hide();
            return;
        }
        SaveBounds();
        base.OnClosing(e);
    }

    private void ExitApp()
    {
        _reallyExit = true;
        _tray?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    // ---------- display settings (font / custom title bar) ----------

    /// <summary>Height of the app-specific thin title bar (about half the standard caption).</summary>
    private const double TitleStripHeight = 16;

    private double FieldHeight => Math.Ceiling(_settings.FontSize * 1.5) + 14;

    /// <summary>Client height the window should have: title strip + field + its margins.</summary>
    private double ClientTargetHeight => TitleStripHeight + FieldHeight + 12;

    private void ApplyDisplaySettings(bool adjustHeight)
    {
        Topmost = _settings.AlwaysOnTop;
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

    /// <summary>Set the window height so the client area is exactly title strip + field + margins.</summary>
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
        SaveBounds();
        Hide();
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
        var w = new AboutWindow { Owner = this };
        w.ShowDialog();
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _settings.History.Clear();
        _historyIndex = -1;
        SettingsService.Save(_settings);
    }

    private void OpenSettings()
    {
        var w = new SettingsWindow(_settings) { Owner = this };
        if (w.ShowDialog() == true)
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
