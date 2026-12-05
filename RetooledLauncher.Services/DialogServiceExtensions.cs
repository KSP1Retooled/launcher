using System.Collections.ObjectModel;
using System.ComponentModel;
using HanumanInstitute.MvvmDialogs;
using HanumanInstitute.MvvmDialogs.FileSystem;
using HanumanInstitute.MvvmDialogs.FrameworkDialogs;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Launcher.Installs;
using KSP.Retooled.Patch.Patcher;

namespace RetooledLauncher.Services;

[PublicAPI]
public static class DialogServiceExtensions
{
    private static readonly ReadOnlyCollection<string> PlayerFileExtensions =
    [
        ..KspInstall.PlatformsOn(Platform.Current)
                    .Where(p => p is not Platform.MACOS)
                    .Select(p => Path.GetExtension(p.PlayerName))
    ];

    private static readonly ReadOnlyCollection<FileFilter> PlayerFileFilters = [new("KSP Player", PlayerFileExtensions)];

    private static readonly ReadOnlyCollection<FileFilter> PatchFileFilters = [new("KSP Retooled Patch", PatchFile.EXTENSION)];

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
            return await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PlayerFileFilters
            });
        }

        public async Task<IDialogStorageFile?> PickPatchFileAsync(INotifyPropertyChanged? ownerViewModel, string title)
        {
            return await dialogService.ShowOpenFileDialogAsync(ownerViewModel, new OpenFileDialogSettings
            {
                Title = title,
                Filters = PatchFileFilters
            });
        }

        public Task<string?> PromptAsync(string title,
                                               string message,
                                               string accept,
                                               string placeholder)
        {
            return Task.FromResult<string?>(string.Empty);
        }

        public async Task<bool> ConfirmAsync(INotifyPropertyChanged? ownerViewModel, string title, string message, MessageBoxButton button = MessageBoxButton.YesNo)
        {
            bool? result = await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, button);
            return result is true;
        }

        public async Task AlertAsync(INotifyPropertyChanged? ownerViewModel, string title, string message)
        {
            await dialogService.ShowMessageBoxAsync(ownerViewModel, message, title, icon: MessageBoxImage.Exclamation);
        }
    }
}
