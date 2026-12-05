using System.ComponentModel;
using HanumanInstitute.MvvmDialogs;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.Settings;

namespace KSP.Retooled.Launcher.App.Dialogs;

public static class DialogServiceExtensions
{
    extension(IDialogService dialogService)
    {
        public async Task<bool> ShowSettingsAsync(INotifyPropertyChanged ownerViewModel, LauncherSettings settings)
        {
            SettingsViewModel viewModel = dialogService.CreateViewModel<SettingsViewModel>();
            viewModel.LoadSettings(settings);
            bool? result = await dialogService.ShowDialogAsync(ownerViewModel, viewModel);
            return result is true && viewModel.ApplyTo(settings);
        }
    }
}
