using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace TinyCalc;

/// <summary>
/// The floating ball (v0.1.5). A small always-on-top circle that lives
/// inside the work area only — it can never be dragged over the taskbar.
/// Hovering it for a short dwell asks the main window to come to the front.
/// </summary>
public partial class BallWindow : Window
{
    public event Action? ShowMainRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;
    public event Action<double, double>? PositionChanged;

    private double _baseOpacity = 0.7;
    private readonly DispatcherTimer _dwell = new() { Interval = TimeSpan.FromMilliseconds(300) };

    public BallWindow()
    {
        InitializeComponent();
        _dwell.Tick += (_, _) =>
        {
            _dwell.Stop();
            if (IsMouseOver) ShowMainRequested?.Invoke();
        };
    }

    public void ApplyAppearance(double size, double opacity)
    {
        Width = size;
        Height = size;
        BallLabel.FontSize = Math.Max(9, size * 0.36);
        _baseOpacity = Math.Min(Math.Max(opacity, 0.1), 1.0);
        if (!IsMouseOver) Opacity = _baseOpacity;
    }

    private void Ball_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Opacity = 1.0;
        _dwell.Stop();
        _dwell.Start();
    }

    private void Ball_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _dwell.Stop();
        Opacity = _baseOpacity;
    }

    private void Ball_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch { /* released mid-drag */ }
        ClampToWorkArea();
        PositionChanged?.Invoke(Left, Top);
    }

    private void ShowMain_Click(object sender, RoutedEventArgs e) => ShowMainRequested?.Invoke();
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Exit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();

    // ----- keep the ball inside the work area of its monitor -----

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    /// <summary>Clamp the ball fully inside the work area (taskbar excluded) of the monitor it is on.</summary>
    public void ClampToWorkArea()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var wr)) return;
        var center = new POINT { X = (wr.Left + wr.Right) / 2, Y = (wr.Top + wr.Bottom) / 2 };
        IntPtr mon = MonitorFromPoint(center, 2 /* MONITOR_DEFAULTTONEAREST */);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref mi)) return;
        var src = PresentationSource.FromVisual(this);
        double fx = src?.CompositionTarget.TransformFromDevice.M11 ?? 1.0;
        double fy = src?.CompositionTarget.TransformFromDevice.M22 ?? 1.0;
        double waL = mi.rcWork.Left * fx, waT = mi.rcWork.Top * fy;
        double waR = mi.rcWork.Right * fx, waB = mi.rcWork.Bottom * fy;
        Left = Math.Min(Math.Max(Left, waL), Math.Max(waL, waR - Width));
        Top = Math.Min(Math.Max(Top, waT), Math.Max(waT, waB - Height));
    }
}
