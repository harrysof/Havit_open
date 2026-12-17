using System.IO;
using System.Windows;
using System.Windows.Controls;
using HavitOpen.ViewModels;
using Microsoft.Win32;

namespace HavitOpen.Views;

public partial class HelpPage : UserControl
{
    public HelpPage()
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

    private void SaveBackup_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save Havit MS967 settings backup",
            Filter = "Settings backup (*.bin)|*.bin",
            DefaultExt = ".bin",
            FileName = $"havit-ms967-backup-{DateTime.Now:yyyyMMdd-HHmmss}.bin",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true &&
            !Vm.SaveBackupTo(dialog.FileName, out string error))
        {
            Vm.NotifyError(error);
        }
    }

    private void SaveReport_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save Havit Open scan report",
            Filter = "Scan report (*.json)|*.json",
            DefaultExt = ".json",
            FileName = $"havit-ms967-report-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true &&
            !Vm.SaveReportTo(dialog.FileName, out string error))
        {
            Vm.NotifyError(error);
        }
    }

    private void CopySummary_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        try
        {
            Clipboard.SetText(Vm.BuildCopySummary());
            Vm.Notify("Summary copied to the clipboard.");
        }
        catch (Exception ex)
        {
            Vm.NotifyError("The summary couldn't be copied: " + ex.Message);
        }
    }
}
