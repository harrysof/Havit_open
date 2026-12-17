using System.IO;
using System.Windows;
using System.Windows.Controls;
using HavitOpen.ViewModels;
using Microsoft.Win32;

namespace HavitOpen.Views;

public partial class RestorePage : UserControl
{
    public RestorePage()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.ScanAsync();
        }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.RestoreFactoryAsync();
        }
    }

    private void BackToDevice_Click(object sender, RoutedEventArgs e)
    {
        Vm?.NavigateTo(AppPage.Device);
    }

    private void LocateTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Locate the MS967 factory template",
            Filter = "Factory configuration (*.bin)|*.bin|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        string defaultDir = Path.GetDirectoryName(MainViewModel.DefaultTemplatePath) ?? "";
        if (Directory.Exists(defaultDir))
        {
            dialog.InitialDirectory = defaultDir;
        }

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            if (!Vm.SelectTemplate(dialog.FileName, out string error))
            {
                Vm.NotifyError(error);
            }
        }
    }
}
