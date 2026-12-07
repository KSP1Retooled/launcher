using HanumanInstitute.MvvmDialogs.Avalonia;
using KSP.Retooled.Launcher.App.ViewModels.Controls;
using KSP.Retooled.Launcher.App.ViewModels.Dialogs;
using KSP.Retooled.Launcher.App.ViewModels.Windows;
using KSP.Retooled.Launcher.App.Views.Controls;
using KSP.Retooled.Launcher.App.Views.Dialogs;
using KSP.Retooled.Launcher.App.Views.Windows;

namespace KSP.Retooled.Launcher.App.Templates;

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
        Register<LogEntryViewModel, LogEntryControl>();
    }
}
