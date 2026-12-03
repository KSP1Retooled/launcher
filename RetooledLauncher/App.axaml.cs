using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KSP.Retooled.Launcher.App.MarkView;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.App.Views;
using KSP.Retooled.Launcher.Settings;
using Markdig;
using MarkView.Avalonia;

namespace KSP.Retooled.Launcher.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow window = new();
            MainViewModel model = new(LauncherSettings.Load(), window);
            window.DataContext =  model;
            desktop.MainWindow =  window;
            window.Opened      += async (_, _) => await model.StartAsync();
        }

        MarkdownViewerDefaults.Extensions.Add(new DisableImagesExtension());
        MarkdownViewerDefaults.Pipeline = new MarkdownPipelineBuilder().UseGitHubExtensions()
                                                                       .UseAutoLinks()
                                                                       .Build();

        base.OnFrameworkInitializationCompleted();
    }
}
