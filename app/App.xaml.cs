using System.IO;
using System.Threading;
using System.Windows;

namespace TinyCalc;

public partial class App : System.Windows.Application
{
    private const string MutexName = "TinyCalc.SingleInstance.v1";
    private const string ShowEventName = "TinyCalc.ShowWindow.v1";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showEvent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            // Already running (hidden in the tray, most likely). v0.0.8 and
            // earlier just exited here, so relaunching the exe did nothing and
            // the app looked dead until the process was killed in Task Manager.
            // Now the second instance signals the first one to show its window.
            try
            {
                using var show = EventWaitHandle.OpenExisting(ShowEventName);
                show.Set();
            }
            catch { /* first instance may still be starting up */ }
            Shutdown();
            return;
        }
        try
        {
            var w = new MainWindow();
            MainWindow = w;
            w.Show();

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var waiter = new Thread(() =>
            {
                while (true)
                {
                    try { _showEvent.WaitOne(); }
                    catch { return; } // disposed on exit
                    Dispatcher.BeginInvoke(new Action(() => w.ShowFromTray()));
                }
            })
            {
                IsBackground = true,
                Name = "TinyCalc.ShowWindowWaiter",
            };
            waiter.Start();
        }
        catch (Exception ex)
        {
            // A startup crash (e.g. right after Windows boots) would otherwise
            // look like "it just didn't start". Leave a note next to the settings.
            try
            {
                Directory.CreateDirectory(SettingsService.Dir);
                File.AppendAllText(Path.Combine(SettingsService.Dir, "startup-error.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}\r\n");
            }
            catch { /* nothing else we can do */ }
            throw;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showEvent?.Dispose();
        if (_ownsMutex)
        {
            try { _mutex?.ReleaseMutex(); } catch { /* already released */ }
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
