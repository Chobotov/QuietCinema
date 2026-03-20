using CommunityToolkit.Mvvm.ComponentModel;

namespace Videoplayer.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty] private string _greeting = "Welcome to Avalonia!";
}