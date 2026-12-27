using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace TinyCalc;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = v != null ? $"バージョン {v.Major}.{v.Minor}.{v.Build}" : "バージョン -";
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape) { Close(); e.Handled = true; }
        };
        Loaded += (_, _) => Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
