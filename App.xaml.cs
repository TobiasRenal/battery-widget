using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace BatteryWidget;

public partial class App : Application
{
    private Mutex? instance;

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(false, @"Local\BatteryWidget.795CA175-003B-4580-AAF2-CEFFEF067D77", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        // The widget is small. Avoid a second GPU rendering context alongside the
        // Windows compositor, which still renders the rounded backdrop blur.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
        if (System.Array.IndexOf(e.Args, "--add-calendar") >= 0)
            Dispatcher.InvokeAsync(() => ((MainWindow)MainWindow).SetCalendar(true));
    }
}

