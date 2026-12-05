using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KSP.Retooled.Launcher.App.Mirrors;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Launcher.Utils;

namespace KSP.Retooled.Launcher.App.ViewModels;

/// <summary>
/// The settings window's working copy of <see cref="LauncherSettings"/>: nothing changes until the user saves, when
/// <see cref="ApplyTo"/> copies it back.
/// </summary>
public sealed partial class SettingsViewModel : DialogViewModelBase
{
    /// <inheritdoc />
    public override bool? DialogResult { get; protected set; }

    public void LoadSettings(LauncherSettings settings)
    {
        this.SelectedMirror = Mirrors.First(m => m.Value == settings.PreferredMirror);
        this.LaunchArguments = settings.LaunchArguments ?? string.Empty;
    }

    public static string LaunchArgumentsDescription => "Command line arguments passed to the game when you press Play, separated by spaces. Put double quotes "
                                                     + "around an argument that contains a space.";

    [ObservableProperty]
    public partial string LaunchArguments { get; set; } = string.Empty;

    public static string MirrorDescription => $"Where releases of the {LauncherInfo.DEFAULT_REPOSITORY} channels are downloaded from. If it cannot be "
                                            + "reached, the launcher tries the other.";

    public static IReadOnlyList<MirrorOption> Mirrors { get; } =
    [
        new(ReleaseMirror.GIT_HUB, $"GitHub (github.com/{LauncherInfo.DEFAULT_REPOSITORY})"),
        new(ReleaseMirror.GIT_CODE, $"GitCode (gitcode.com/{LauncherInfo.DEFAULT_MIRROR})")
    ];

    [ObservableProperty]
    public partial MirrorOption SelectedMirror { get; set; } = Mirrors[0];

    /// <summary>
    /// Copies the choices into <paramref name="settings"/>: true if any changed.
    /// </summary>
    public bool ApplyTo(LauncherSettings settings)
    {
        string? arguments = !string.IsNullOrWhiteSpace(this.LaunchArguments)
                                ? this.LaunchArguments.Trim()
                                : null;

        if (settings.PreferredMirror == this.SelectedMirror.Value
         && settings.LaunchArguments == arguments)
        {
            return false;
        }

        settings.PreferredMirror = this.SelectedMirror.Value;
        settings.LaunchArguments = arguments;
        return true;
    }

    [RelayCommand]
    private void Save()
    {
        this.DialogResult = true;
        CloseDialog();
    }

    [RelayCommand]
    private void Cancel()
    {
        this.DialogResult = false;
        CloseDialog();
    }
}
