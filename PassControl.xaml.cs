using System.Windows;

namespace BatteryWidget;

public partial class PassControl : Window
{
    public PassControl()
    {
        InitializeComponent();
        Restore.Click += (_, _) => Close();
        MouseRightButtonUp += (_, _) => Close();
    }
}
