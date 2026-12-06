using System.ComponentModel;
using HanumanInstitute.MvvmDialogs;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.Settings;

namespace KSP.Retooled.Launcher.App.Extensions;

public static class IDialogServiceExtensions
{
    extension(IDialogService dialogService)
    {
        public async Task<bool> ShowSettingsAsync(INotifyPropertyChanged ownerViewModel, LauncherSettings settings)
        {
            SettingsViewModel settingsViewModel = dialogService.CreateViewModel<SettingsViewModel>();
            settingsViewModel.LoadSettings(settings);
            bool? result = await dialogService.ShowDialogAsync(ownerViewModel, settingsViewModel);
            return result is true && settingsViewModel.ApplyTo(settings);
        }

        public async Task<string?> PromptAsync(INotifyPropertyChanged ownerViewModel, string title, string message, string placeholder)
        {
            PromptViewModel promptViewModel = dialogService.CreateViewModel<PromptViewModel>();
            promptViewModel.SetData(title, message, placeholder);
            bool? result = await dialogService.ShowDialogAsync(ownerViewModel, promptViewModel);
            return result is true ? promptViewModel.TextInput : null;
        }
    }
}
