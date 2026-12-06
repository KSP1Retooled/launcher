using System.Collections.ObjectModel;
using System.ComponentModel;
using HanumanInstitute.MvvmDialogs;
using HanumanInstitute.MvvmDialogs.FileSystem;
using HanumanInstitute.MvvmDialogs.FrameworkDialogs;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Installs;
using KSP.Retooled.Patch.Patcher;

namespace RetooledLauncher.Services;

public enum DialogResult
{
    CONFIRM,
    REFUSE,
    CANCEL
}

[PublicAPI]
public static class IDialogueServiceExtensions
{
    private static readonly ReadOnlyCollection<FileFilter> PlayerFileFilters = [new("KSP Player", KspInstall.PlayerFileExtensions)];
    private static readonly ReadOnlyCollection<FileFilter> PatchFileFilters  = [new("KSP Retooled Patch", PatchFile.EXTENSION)];

    extension(IDialogService dialogService)
    {
        public async Task<IDialogStorageFolder?> PickFolderAsync(INotifyPropertyChanged? ownerViewModel, string title)
        {
            return await dialogService.ShowOpenFolderDialogAsync(ownerViewModel, new OpenFolderDialogSettings
            {
                Title = title
            });
        }

        public async Task<IDialogStorageFile?> PickPlayerAsync(INotifyPropertyChanged? ownerViewModel, string title)
        {
            IDialogStorageFile? playerFile = await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PlayerFileFilters
            });

            return KspInstall.PlayerFileNames.Contains(playerFile?.Name!) ? playerFile : null;
        }

        public async Task<IDialogStorageFile?> PickPatchFileAsync(INotifyPropertyChanged? ownerViewModel, string title)
        {
            return await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PatchFileFilters
            });
        }

        public async Task<DialogResult> ConfirmAsync(INotifyPropertyChanged? ownerViewModel, string title, string message, MessageBoxButton button = MessageBoxButton.YesNo)
        {
            return await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, button) switch
            {
                true  => DialogResult.CONFIRM,
                false => DialogResult.REFUSE,
                null  => DialogResult.CANCEL
            };
        }

        public async Task AlertAsync(INotifyPropertyChanged? ownerViewModel, string title, string message)
        {
            await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, icon: MessageBoxImage.Exclamation);
        }
    }
}
