using Aoe4OverlayWinUI3.ViewModels;

using Aoe4OverlayWinUI3.Helpers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Aoe4OverlayWinUI3.Views;

public sealed partial class ProfilePage : Page
{
    public ProfileViewModel ViewModel
    {
        get;
    }

    public ProfilePage()
    {
        ViewModel = App.GetService<ProfileViewModel>();
        InitializeComponent();
    }

    public static string GetModeName(bool isTeam) =>
        (isTeam ? "Profile_Rank_Team" : "Profile_Rank_Solo").GetLocalized();

    public static string GetRankName(bool isTeam, string tier, string division) =>
        $"{GetModeName(isTeam)} · {("Profile_Rank_" + tier).GetLocalized()} {division}".TrimEnd();

    protected async override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.OnNavigatedTo();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.CancelLoad();
        base.OnNavigatedFrom(e);
    }
}
