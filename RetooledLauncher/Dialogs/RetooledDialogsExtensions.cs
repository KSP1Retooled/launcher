using System.ComponentModel;
using HanumanInstitute.MvvmDialogs;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.Settings;

namespace KSP.Retooled.Launcher.App.Dialogs;

public static class RetooledDialogsExtensions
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
    }
}
