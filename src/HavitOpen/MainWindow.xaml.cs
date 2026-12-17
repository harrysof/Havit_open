using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using HavitOpen.ViewModels;

namespace HavitOpen;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
#if DEBUG
    private bool _devPreviewMode;
#endif

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
#if DEBUG
        string[] args = Environment.GetCommandLineArgs();
        int previewIndex = Array.IndexOf(args, "--dev-preview");
        if (previewIndex >= 0 && previewIndex + 1 < args.Length && File.Exists(args[previewIndex + 1]))
        {
            _vm.LoadPreviewReport(DevPreview.Build(args[previewIndex + 1]));
            _devPreviewMode = true;
        }
#endif
        DataContext = _vm;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Keyboard.ClearFocus();
#if DEBUG
        if (_devPreviewMode)
        {
            return;
        }
#endif
        await _vm.ScanAsync();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        if (sender is RadioButton { CommandParameter: string pageName } &&
            Enum.TryParse(pageName, out AppPage page))
        {
            _vm.NavigateTo(page);
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (MaximizeGlyph is not null)
        {
            bool maximized = WindowState == WindowState.Maximized;
            MaximizeGlyph.Text = maximized ? "\uE923" : "\uE922";
            MaximizeButton.ToolTip = maximized ? "Restore down" : "Maximize";
        }

        if (RootGrid is not null)
        {
            // WindowChrome lets a maximized window bleed past the work area by the resize border.
            RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_vm.IsBusy)
        {
            e.Cancel = true;
            MessageBox.Show(this,
                "Havit Open is still working with your mouse. Keep the mouse connected and wait for the operation to finish.",
                "Havit Open", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            int preference = 2; // DWMWCP_ROUND (Windows 11); ignored on older Windows versions.
            _ = DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
        }
        catch
        {
            // Rounded corners are purely cosmetic; square corners remain usable.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
