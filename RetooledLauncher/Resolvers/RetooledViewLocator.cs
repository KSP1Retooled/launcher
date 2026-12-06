using HanumanInstitute.MvvmDialogs.Avalonia;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.App.Views;

namespace KSP.Retooled.Launcher.App.Resolvers;

/// <summary>
/// Retooled strongly typed view locator
/// </summary>
/// TODO: Switch to GeneratedViewLocator once it's out of beta (https://www.nuget.org/packages/HanumanInstitute.MvvmDialogs.Generators)
public sealed class RetooledViewLocator : StrongViewLocator
{
    public RetooledViewLocator()
    {
        Register<MainViewModel, MainWindow>();
        Register<SettingsViewModel, SettingsWindow>();
        Register<PromptViewModel, PromptDialog>();
    }
}
