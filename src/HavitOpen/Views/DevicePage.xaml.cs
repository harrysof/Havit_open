using System.Windows;
using System.Windows.Controls;
using HavitOpen.ViewModels;

namespace HavitOpen.Views;

public partial class DevicePage : UserControl
{
    public DevicePage()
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

    private async void HeroAction_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.RunHeroActionAsync();
        }
    }
}
