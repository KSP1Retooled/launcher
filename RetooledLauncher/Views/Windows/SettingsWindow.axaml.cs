using Avalonia.Controls;
using KSP.Retooled.Launcher.App.ViewModels.Windows;

namespace KSP.Retooled.Launcher.App.Views.Windows;

/// <summary>
/// Edits a <see cref="SettingsViewModel"/>; closes with true when the user saves.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();
}
