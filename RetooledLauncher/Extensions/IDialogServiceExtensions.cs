using System.Collections.ObjectModel;
using HanumanInstitute.MvvmDialogs;
using HanumanInstitute.MvvmDialogs.FileSystem;
using HanumanInstitute.MvvmDialogs.FrameworkDialogs;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.App.ViewModels.Dialogs;
using KSP.Retooled.Launcher.App.ViewModels.Windows;
using KSP.Retooled.Launcher.Installs;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Patch.Patcher;

namespace KSP.Retooled.Launcher.App.Extensions;

public enum DialogResult
{
    CONFIRM,
    REFUSE,
    CANCEL
}

public static class IDialogServiceExtensions
{
    private static readonly ReadOnlyCollection<FileFilter> PlayerFileFilters = [new("KSP Player", KspInstall.PlayerFileExtensions)];
    private static readonly ReadOnlyCollection<FileFilter> PatchFileFilters  = [new("KSP Retooled Patch", PatchFile.EXTENSION)];

    extension(IDialogService dialogService)
    {
        public async Task<IDialogStorageFolder?> PickFolderAsync(ViewModelBase? ownerViewModel, string title)
        {
            return await dialogService.ShowOpenFolderDialogAsync(ownerViewModel, new OpenFolderDialogSettings
            {
                Title = title
            });
        }

        public async Task<IDialogStorageFile?> PickPlayerAsync(ViewModelBase? ownerViewModel, string title)
        {
            IDialogStorageFile? playerFile = await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PlayerFileFilters
            });

            if (playerFile is null) return null;
            if (KspInstall.PlayerFileNames.Contains(playerFile.Name)) return playerFile;

            await dialogService.AlertAsync(ownerViewModel, "Invalid KSP Player Selected", $"The file {playerFile.Name} is not a valid KSP executable, please select a valid file.");
            return null;
        }

        public async Task<IDialogStorageFile?> PickPatchFileAsync(ViewModelBase? ownerViewModel, string title)
        {
            return await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PatchFileFilters
            });
        }

        public async Task<DialogResult> ConfirmAsync(ViewModelBase? ownerViewModel, string title, string message, MessageBoxButton button = MessageBoxButton.YesNo)
        {
            return await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, button) switch
            {
                true  => DialogResult.CONFIRM,
                false => DialogResult.REFUSE,
                null  => DialogResult.CANCEL
            };
        }

        public async Task AlertAsync(ViewModelBase? ownerViewModel, string title, string message)
        {
            await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, icon: MessageBoxImage.Exclamation);
        }

        public async Task<bool> ShowSettingsAsync(ViewModelBase ownerViewModel, LauncherSettings settings)
        {
            SettingsViewModel settingsViewModel = dialogService.CreateViewModel<SettingsViewModel>();
            settingsViewModel.LoadSettings(settings);
            bool? result = await dialogService.ShowDialogAsync(ownerViewModel, settingsViewModel);
            return result is true && settingsViewModel.ApplyTo(settings);
        }

        public async Task<string> PromptAsync(ViewModelBase ownerViewModel, string title, string message, string placeholder)
        {
            PromptViewModel promptViewModel = dialogService.CreateViewModel<PromptViewModel>();
            promptViewModel.SetData(title, message, placeholder);
            bool? result = await dialogService.ShowDialogAsync(ownerViewModel, promptViewModel);
            return result is true ? promptViewModel.TextInput : string.Empty;
        }
    }
}
