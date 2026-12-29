using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace TinyCalc;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    public bool ClearHistoryRequested { get; private set; }

    private static readonly double[] SizePresets = { 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48 };

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        var fonts = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(s => s).ToList();
        CmbFont.ItemsSource = fonts;
        CmbFont.SelectedItem = fonts.Contains(settings.FontName)
            ? settings.FontName
            : fonts.FirstOrDefault(f => f.Contains("Consolas")) ?? fonts.FirstOrDefault();

        CmbSize.ItemsSource = SizePresets.Select(s => s.ToString("0")).ToList();
        string cur = settings.FontSize.ToString("0");
        CmbSize.SelectedItem = SizePresets.Select(s => s.ToString("0")).Contains(cur) ? cur : "16";

        ChkStart.IsChecked = settings.StartWithWindows;
        ChkTopmost.IsChecked = settings.AlwaysOnTop;
        ChkHideAfterRun.IsChecked = settings.HideAfterRun;
        ChkDock.IsChecked = settings.DockToTaskbar;
        RdoDockLeft.IsChecked = settings.DockPosition == "Left";
        RdoDockCenter.IsChecked = settings.DockPosition == "Center";
        RdoDockRight.IsChecked = settings.DockPosition == "Right";
        DockPosPanel.IsEnabled = settings.DockToTaskbar;

        ChkBall.IsChecked = settings.UseFloatingBall;
        CmbBallSize.ItemsSource = new[] { "小 (28)", "中 (36)", "大 (44)", "特大 (56)" };
        CmbBallSize.SelectedIndex = settings.BallSize switch { 28 => 0, 44 => 2, 56 => 3, _ => 1 };
        SldBallOpacity.Value = Math.Round(settings.BallOpacity * 100);
        TxtBallOpacity.Text = $"{SldBallOpacity.Value:0}%";
        BallPanel.IsEnabled = settings.UseFloatingBall;
        ChkTopmost.IsEnabled = !settings.UseFloatingBall;

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) => { UpdatePreview(); UpdateStartupStatus(); ChkStart.Focus(); };
    }

    private void Preview_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdatePreview();

    private void Dock_Changed(object sender, RoutedEventArgs e)
    {
        if (DockPosPanel != null) DockPosPanel.IsEnabled = ChkDock.IsChecked == true;
    }

    private void Ball_Changed(object sender, RoutedEventArgs e)
    {
        if (BallPanel != null) BallPanel.IsEnabled = ChkBall.IsChecked == true;
        if (ChkTopmost != null)
        {
            ChkTopmost.IsEnabled = ChkBall.IsChecked != true;
            if (ChkBall.IsChecked == true) ChkTopmost.IsChecked = false;
        }
    }

    private void BallOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtBallOpacity != null) TxtBallOpacity.Text = $"{e.NewValue:0}%";
    }

    private void UpdatePreview()
    {
        if (CmbFont.SelectedItem is not string name) return;
        if (!double.TryParse(CmbSize.SelectedItem as string, out double size)) size = 16;
        try
        {
            PreviewText.FontFamily = new System.Windows.Media.FontFamily(name);
            PreviewText.FontSize = size;
        }
        catch { /* unknown font name: keep default preview */ }
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // When a button has focus, Enter means "press that button" (same rule as Tiny Calendar Widget).
        if (Keyboard.FocusedElement is System.Windows.Controls.Button) return;
        if (e.Key == Key.Escape) { DialogResult = false; Close(); e.Handled = true; }
        else if (e.Key == Key.Enter) { _ = Save(); e.Handled = true; }
    }

    private async Task Save()
    {
        if (CmbFont.SelectedItem is string name) _settings.FontName = name;
        if (double.TryParse(CmbSize.SelectedItem as string, out double size))
            _settings.FontSize = Math.Min(Math.Max(size, 8), 72);
        _settings.StartWithWindows = ChkStart.IsChecked == true;
        _settings.AlwaysOnTop = ChkTopmost.IsChecked == true;
        _settings.HideAfterRun = ChkHideAfterRun.IsChecked == true;
        _settings.DockToTaskbar = ChkDock.IsChecked == true;
        _settings.DockPosition =
            RdoDockCenter.IsChecked == true ? "Center" :
            RdoDockRight.IsChecked == true ? "Right" : "Left";
        _settings.UseFloatingBall = ChkBall.IsChecked == true;
        if (_settings.UseFloatingBall) _settings.AlwaysOnTop = false;
        _settings.BallSize = CmbBallSize.SelectedIndex switch { 0 => 28, 2 => 44, 3 => 56, _ => 36 };
        _settings.BallOpacity = SldBallOpacity.Value / 100.0;
        string? err = await SettingsService.ApplyStartupAsync(_settings.StartWithWindows);
        SettingsService.Save(_settings);
        if (err != null)
        {
            System.Windows.MessageBox.Show(
                $"スタートアップ登録で問題が起きました。\n\n{err}",
                "TinyCalc", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        DialogResult = true;
        Close();
    }

    private async void UpdateStartupStatus()
    {
        string? packaged = await SettingsService.GetPackagedStartupStateAsync();
        if (packaged != null)
        {
            StartupStatus.Text = $"スタートアップ登録: {packaged}";
            return;
        }
        string? command = SettingsService.GetStartupCommand();
        if (command == null)
        {
            StartupStatus.Text = "スタートアップ登録: ありません";
            return;
        }
        string exe = Environment.ProcessPath ?? "";
        StartupStatus.Text = command.Contains(exe, StringComparison.OrdinalIgnoreCase)
            ? $"スタートアップ登録: 済み\n{command}"
            : $"スタートアップ登録: 別の場所が登録されています\n{command}\n※ チェックを入れて保存すると、現在の場所に直ります";
    }

    private async void Ok_Click(object sender, RoutedEventArgs e) => await Save();
    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show("ヒストリーをすべて消去しますか?", "TinyCalc",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
        {
            ClearHistoryRequested = true;
            _settings.History.Clear();
            SettingsService.Save(_settings);
        }
    }
}
