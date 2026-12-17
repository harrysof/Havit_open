using System.Windows;
using System.Windows.Controls;
using HavitOpen.ViewModels;

namespace HavitOpen.Views;

public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.ScanAsync();
        }
    }
}
