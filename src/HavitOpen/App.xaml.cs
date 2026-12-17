using System.Windows;
using System.Windows.Threading;

namespace HavitOpen;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "Havit Open hit an unexpected problem.\n\n" + e.Exception.Message +
            "\n\nIf the mouse is still connected, restart Havit Open and scan again.",
            "Havit Open", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
