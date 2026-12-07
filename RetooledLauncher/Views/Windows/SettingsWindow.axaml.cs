using Avalonia.Controls;

namespace KSP.Retooled.Launcher.App.Views.Windows;

/// <summary>
/// Edits a <see cref="ViewModels.SettingsViewModel"/>; closes with true when the user saves.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();
}
