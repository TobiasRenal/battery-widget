using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace BatteryWidget;

public partial class MainWindow
{
    internal static void StyleDialog(Window dialog, bool light)
    {
        dialog.WindowStyle = WindowStyle.None;
        dialog.AllowsTransparency = true;
        dialog.Background = Brushes.Transparent;
        dialog.ShowInTaskbar = false;
        dialog.UseLayoutRounding = true;
        var resources = dialog.Resources;
        resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/BatteryWidget;component/DialogStyles.xaml", UriKind.Relative) });
        void Brush(string key, string day, string night) =>
            resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? day : night));
        Brush("Ink", "#202128", "#F6F6FA");
        Brush("Muted", "#62646E", "#BCBDC7");
        Brush("SheetFill", "#F3F3F7", "#28292F");
        Brush("CardFill", "#FFFFFF", "#34353D");
        Brush("Chip", "#E4E5EA", "#484952");
        Brush("Line", "#19000000", "#20FFFFFF");
        Brush("Blue", "#0063CA", "#69B5FF");
        Brush("Warning", "#C62431", "#FF7872");
        Brush("Highlight", "#D9EAFE", "#304C70");
        dialog.Foreground = (Brush)resources["Ink"];
        dialog.Template = (ControlTemplate)dialog.FindResource("Sheet");
        dialog.MaxHeight = SystemParameters.WorkArea.Height;
        dialog.Loaded += (_, _) =>
        {
            var header = (Grid)dialog.Template.FindName("Header", dialog);
            header.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) dialog.DragMove(); };
            ((Button)dialog.Template.FindName("CloseSheet", dialog)).Click += (_, _) => dialog.Close();
            FitDialog(dialog);
            if (SystemParameters.ClientAreaAnimation)
                dialog.BeginAnimation(UIElement.OpacityProperty, DeviceTile.Ease(0,1,160));
        };
        dialog.SizeChanged += (_, _) => { if (dialog.IsLoaded) FitDialog(dialog); };
    }

    private static void FitDialog(Window dialog)
    {
        var handle = new WindowInteropHelper(dialog).Handle;
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var r) ||
            !WorkArea(MonitorFromWindow(handle, 2), out var area)) return;
        int x = Clamp(r.Left, area.Left, area.Right - r.Width);
        int y = Clamp(r.Top, area.Top, area.Bottom - r.Height);
        if (x != r.Left || y != r.Top) SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x15);
    }
}
