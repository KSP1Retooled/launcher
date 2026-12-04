using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.DependencyInjection;
using KSP.Retooled.Launcher.App.MarkView;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.App.Views;
using Markdig;
using MarkView.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using RetooledLauncher.Services;

namespace KSP.Retooled.Launcher.App;

public sealed class App : Application
{
    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        MarkdownViewerDefaults.Extensions.Add(new DisableImagesExtension());
        MarkdownViewerDefaults.Pipeline = new MarkdownPipelineBuilder().UseGitHubExtensions()
                                                                       .UseAutoLinks()
                                                                       .Build();

        // TODO: fix the shitty setup that forces us to create this manually
        MainWindow mainWindow = new();

        ServiceCollection services = new();
        services.AddRetooledServices()
                .AddTransient<MainViewModel>()
                .AddTransient<SettingsViewModel>()
                .AddSingleton<IDialogs>(mainWindow);

        Ioc.Default.ConfigureServices(services.BuildServiceProvider());

        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainViewModel viewModel = Ioc.Default.GetRequiredService<MainViewModel>();
            desktop.MainWindow = mainWindow;
            desktop.MainWindow.DataContext = viewModel;
            desktop.MainWindow.Opened += async (_, _) => await viewModel.StartAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Gets the current top level application
    /// </summary>
    /// <returns>Top level app</returns>
    /// <exception cref="InvalidOperationException">If the application lifetime does not allow getting a top level</exception>
    public static TopLevel GetTopLevel() => Current!.ApplicationLifetime switch
    {
        IClassicDesktopStyleApplicationLifetime desktop => desktop.MainWindow!,
        ISingleViewApplicationLifetime viewApp          => TopLevel.GetTopLevel(viewApp.MainView) ?? throw new InvalidOperationException("Unable to correctly get TopLevel from current lifetime"),
        _                                               => throw new InvalidOperationException("Current application lifetime does not support getting TopLevel")
    };
}
