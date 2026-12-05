using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.DependencyInjection;
using HanumanInstitute.MvvmDialogs;
using HanumanInstitute.MvvmDialogs.Avalonia;
using KSP.Retooled.Launcher.App.MarkView;
using KSP.Retooled.Launcher.App.Resolvers;
using KSP.Retooled.Launcher.App.Services;
using KSP.Retooled.Launcher.App.ViewModels;
using KSP.Retooled.Launcher.Services;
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

        if (Design.IsDesignMode)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        ServiceCollection services = new();
        services.AddRetooledServices()
                .AddTransient<MainViewModel>()
                .AddTransient<SettingsViewModel>()
                .AddSingleton<IWebLauncherService, AvaloniaWebLauncherService>()
                .AddSingleton<IDialogService>(provider =>
                 {
                     IViewLocator viewLocator = new RetooledViewLocator();
                     IDialogFactory dialogFactory = new DialogFactory().AddMessageBox();
                     DialogManager dialogManager = new(viewLocator, dialogFactory);
                     return new DialogService(dialogManager, provider.GetService);
                 });

        Ioc.Default.ConfigureServices(services.BuildServiceProvider());

        IDialogService dialogService = Ioc.Default.GetRequiredService<IDialogService>();
        dialogService.Show(null, dialogService.CreateViewModel<MainViewModel>());

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Gets the current application TopLevel
    /// </summary>
    /// <returns>Top level app</returns>
    /// <exception cref="InvalidOperationException">If the application lifetime does not allow getting a top level</exception>
    internal static TopLevel? GetTopLevel()
    {
        return Current?.ApplicationLifetime switch
        {
            IClassicDesktopStyleApplicationLifetime desktop => desktop.MainWindow,
            ISingleViewApplicationLifetime viewApp          => TopLevel.GetTopLevel(viewApp.MainView),
            _                                               => throw new InvalidOperationException("Current application lifetime does not support getting the TopLevel")
        };
    }
}
