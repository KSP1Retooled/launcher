using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HanumanInstitute.MvvmDialogs;
using HanumanInstitute.MvvmDialogs.FileSystem;
using KSP.Retooled.Launcher.App.Extensions;
using KSP.Retooled.Launcher.App.Services;
using KSP.Retooled.Launcher.App.Updater;
using KSP.Retooled.Launcher.App.ViewModels.Data;
using KSP.Retooled.Launcher.Common;
using KSP.Retooled.Launcher.Common.Exceptions;
using KSP.Retooled.Launcher.Installs;
using KSP.Retooled.Launcher.Patches;
using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Releases.GitCode;
using KSP.Retooled.Launcher.Releases.GitHub;
using KSP.Retooled.Launcher.Settings;
using KSP.Retooled.Launcher.Utils;
using KSP.Retooled.Patch.Exceptions;
using Microsoft.Extensions.Logging;
using ObservableCollections;
using Octokit;
using Serilog.Events;
using Release = KSP.Retooled.Launcher.Releases.Release;

namespace KSP.Retooled.Launcher.App.ViewModels.Windows;

public sealed partial class MainViewModel : ViewModelBase
{
    private static readonly string ExecutableNames = string.Join(" or ", KspInstall.PlayerFileNames);

    private readonly ILauncherService launcherService;
    private readonly IDialogService dialogService;
    private readonly ILoggerFactory loggerFactory;
    private readonly IGitHubClient githubClient;
    private readonly IGitHubDownloadClient downloadClient;
    private readonly IGitCodeClient gitcodeClient;

    // a short connect timeout, so an unreachable GitHub turns to the mirror quickly
    private readonly HttpClient http;

    private readonly LauncherSettings settings;
    private readonly LauncherUpdater updater;
    private CancellationTokenSource? cancel;
    private ReleaseCatalog catalog = ReleaseCatalog.Empty;
    private CancellationTokenSource? releaseRefresh;

    public MainViewModel(LauncherSettings settings, ILoggerFactory loggerFactory, IDialogService dialogService, ILauncherService launcherService,
                         IGitHubClient githubClient, IGitHubDownloadClient downloadClient, IGitCodeClient gitcodeClient, ILogBuffer logBuffer, HttpClient http)
    {
        this.settings = settings;
        this.loggerFactory = loggerFactory;
        this.Logger = loggerFactory.CreateLogger<MainViewModel>();
        this.dialogService = dialogService;
        this.launcherService = launcherService;
        this.githubClient = githubClient;
        this.downloadClient = downloadClient;
        this.gitcodeClient = gitcodeClient;
        this.LogBuffer = logBuffer.LogBuffer;
        this.http = http;

        this.updater = new LauncherUpdater();
        this.Logger.LogInformation("Running KSP Retooled Launcher {Version:l}", LauncherInfo.Version);
        this.InstallPath = settings.InstallPath is { } saved ? KspInstall.Inspect(saved).Path : string.Empty;
        this.IncludePrereleases = settings.IncludePrereleases;
        foreach (ReleaseChannel channel in settings.AllChannels)
        {
            this.Channels.Add(channel);
        }

        this.Channel = settings.Repository ?? LauncherInfo.DefaultChannel;
        Inspect();

        this.StartCommand.Execute(null);
    }

    public static string Title => $"KSP Retooled Launcher {LauncherInfo.Version}";

    public ObservableCollection<ReleaseItemViewModel> Releases { get; } = [];

    public ObservableCollection<string> DetectedInstalls { get; } = [];

    /// <summary>
    /// The built-in channels first, then the ones the user added.
    /// </summary>
    public ObservableCollection<ReleaseChannel> Channels { get; } = [];

    private ILogger Logger { get; }

    [ObservableProperty]
    public partial string InstallPath { get; set; }

    [ObservableProperty]
    private partial bool IncludePrereleases { get; set; }

    /// <summary>
    /// What the pre-release box shows: ticked, without changing the saved choice, while the channel has nothing but
    /// pre-releases and so offers them anyway.
    /// </summary>
    public bool ShowsPrereleases
    {
        get => this.IncludePrereleases || this.catalog.OnlyPrereleases;
        set => this.IncludePrereleases = value;
    }

    public bool CanChoosePrereleases => !this.catalog.OnlyPrereleases;

    [ObservableProperty]
    public partial ReleaseChannel Channel { get; set; }

    [ObservableProperty]
    // ReSharper disable once MemberCanBeMadeStatic.Local
    private partial InstallInfo? Install { get; set; }

    [ObservableProperty]
    public partial ReleaseItemViewModel? SelectedRelease { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string Activity { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    [ObservableProperty]
    public partial bool ProgressIndeterminate { get; private set; }

    [ObservableProperty]
    public partial string ReleaseError { get; private set; } = string.Empty;

    public required INotifyCollectionChangedSynchronizedViewList<LogEvent> LogBuffer { get; init; }

    /// <summary>
    /// A newer launcher than this one, for the user to fetch because this one cannot update itself.
    /// </summary>
    [ObservableProperty]
    private partial Release? LauncherUpdate { get; set; }

    /// <summary>
    /// The version of a newer launcher that has been downloaded and is waiting for a restart.
    /// </summary>
    [ObservableProperty]
    private partial string? DownloadedLauncher { get; set; }

    public bool HasLauncherUpdate => this.LauncherUpdate is not null;
    public bool HasDownloadedLauncher => this.DownloadedLauncher is not null;

    public string? LauncherUpdateNotice => this.DownloadedLauncher is { } version
                                               ? $"Launcher {version} is ready to install."
                                               : this.LauncherUpdate is { } r
                                                   ? $"Launcher {r.Tag} is available."
                                                   : null;

    public string InstallState => this.Install?.Status switch
    {
        null or InstallStatus.MISSING
            when string.IsNullOrWhiteSpace(this.InstallPath) => "Choose your KSP 1.12.5 folder.",
        null or InstallStatus.MISSING => "That folder does not exist.",
        InstallStatus.NOT_KSP         => "That folder is not a KSP install (it needs GameData/Squad and the game).",
        InstallStatus.STOCK           => $"Stock KSP{this.Build}. KSP Retooled is not installed.",
        InstallStatus.RETOOLED        => $"KSP Retooled {this.InstalledName} is installed{this.Build}.",
        _                             => "An earlier install or uninstall did not finish. Uninstall to restore the stock game."
    };

    /// <summary>
    /// The platform of the patch that the launcher applies to the install, which is the install's own platform.
    /// </summary>
    private Platform PatchPlatform => KspInstall.PatchPlatform(this.Install, Platform.Current);

    /// <summary>
    /// True if the launcher can start the game itself. False when the install is for another platform, such as the
    /// Windows version of KSP on Linux, which the user starts with Proton.
    /// </summary>
    private bool RunsHere => this.PatchPlatform == Platform.Current;

    private string Build => this.Install?.BuildId is { } id ? $" (build {id})" : string.Empty;

    /// <summary>
    /// The tooltip on the Play button. It explains why Play is turned off for an install from another platform.
    /// </summary>
    public string? PlayTip => !this.RunsHere
                                  ? $"This is the {this.PatchPlatform.DisplayName} version of KSP, so the launcher can't start it."
                                  : null;

    private string InstalledName => this.Install?.Release switch
    {
        null                                            => "(unknown version)",
        var r when r.Channel == LauncherInfo.LocalChannel => $"{r.Tag} (local patch file)",
        var r when this.InstalledTag == string.Empty    => $"{r.Tag} (from {r.Channel})",
        var r                                           => r.Tag
    };

    /// <summary>
    /// What is installed, as the selected channel's <see cref="catalog"/> wants it.
    /// </summary>
    private string? InstalledTag => this.Install?.InstalledTagIn(this.Channel);

    private string? InstalledSha256 => this.Install?.Release?.Sha256;

    private Release? Upgrade => this.catalog.UpgradeFor(this.InstalledTag, this.PatchPlatform, this.IncludePrereleases, this.InstalledSha256);

    public string? UpdateNotice => this.Install?.Status is InstallStatus.RETOOLED && this.Upgrade is { } r
                                       ? r.Tag == this.InstalledTag
                                             ? $"{r.Tag} has a new build."
                                             : $"{r.Tag} is available."
                                       : null;

    public string ActionLabel => this.SelectedRelease is null
                                     ? "Install"
                                     : this.catalog.ActionFor(this.SelectedRelease.Release, this.InstalledTag, this.InstalledSha256) switch
                                     {
                                         InstallAction.UPGRADE   => $"Upgrade to {this.SelectedRelease.Release.Tag}",
                                         InstallAction.DOWNGRADE => $"Downgrade to {this.SelectedRelease.Release.Tag}",
                                         InstallAction.REINSTALL => $"Reinstall {this.SelectedRelease.Release.Tag}",
                                         InstallAction.REPLACE   => $"Switch to {this.SelectedRelease.Release.Tag}",
                                         InstallAction.UPDATE    => $"Update {this.SelectedRelease.Release.Tag}",
                                         _                       => $"Install {this.SelectedRelease.Release.Tag}"
                                     };

    public bool HasDetectedInstalls => this.DetectedInstalls.Count > 1;

    public bool HasReleaseError => this.ReleaseError.Length > 0;

    public bool HasReleases => this.Releases.Count > 0;

    public string Notes => this.SelectedRelease?.Release.Notes is { Length: > 0 } notes ? notes : string.Empty;

    private bool CanInstall => !this.IsBusy
                            && this.SelectedRelease is { HasBuild: true }
                            && this.Install?.Status is InstallStatus.STOCK or InstallStatus.RETOOLED;

    private bool CanInstallFile => !this.IsBusy && this.Install?.Status is InstallStatus.STOCK
                                                                        or InstallStatus.RETOOLED;

    private bool CanRemoveChannel => !this.IsBusy && !this.Channel.IsBuiltin;

    private bool CanUninstall => !this.IsBusy && this.Install?.Status is InstallStatus.RETOOLED
                                                                      or InstallStatus.INTERRUPTED;

    private bool CanPlay => !this.IsBusy && this.Install?.Status == InstallStatus.RETOOLED && this.RunsHere;

    private bool Idle => !this.IsBusy;

    [RelayCommand]
    private async Task StartAsync()
    {
        Task update = CheckForLauncherUpdateAsync();
        if (string.IsNullOrWhiteSpace(this.InstallPath))
        {
            await DetectAsync();
        }

        await RefreshAsync();
        await update;
    }

    /// <summary>
    /// Failing is not worth interrupting anyone for: the log gets it, and the next start checks again.
    /// </summary>
    private async Task CheckForLauncherUpdateAsync()
    {
        if (this.updater.CanUpdate)
        {
            await DownloadLauncherUpdateAsync();
            return;
        }

        if (LauncherUpdater.OnReadOnlyVolume)
        {
            this.Logger.LogInformation("The launcher can update itself once it is moved to Applications");
        }

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        try
        {
            IReadOnlyList<Release> releases = await new GitHubReleaseSource(this.githubClient, this.downloadClient, LauncherInfo.LauncherChannel).GetReleasesAsync(timeout.Token);

            this.LauncherUpdate = new ReleaseCatalog(releases).NewerThan(LauncherInfo.Version);
        }
        catch (Exception e)
            when (e is LauncherException
                    or HttpRequestException
                    or OperationCanceledException
                    or JsonException)
        {
            this.Logger.LogError(e, "Could not check for a new launcher");
        }
    }

    private async Task DownloadLauncherUpdateAsync()
    {
        try
        {
            this.DownloadedLauncher = await this.updater.DownloadAsync();
        }
        // anything at all: Velopack does not say what it throws, and the launcher works fine without the update
        catch (Exception e)
        {
            this.Logger.LogError(e, "Could not update the launcher");
        }
    }

    partial void OnInstallPathChanged(string value)
    {
        this.settings.InstallPath = string.IsNullOrWhiteSpace(value) ? null : value;
        Save();
        Inspect();
    }

    partial void OnIncludePrereleasesChanged(bool value)
    {
        this.settings.IncludePrereleases = value;
        Save();
        ShowReleases();
    }

    partial void OnChannelChanged(ReleaseChannel value)
    {
        ReleaseChannel? saved = value == LauncherInfo.DefaultChannel ? null : value;
        if (saved == this.settings.Repository)
        {
            return;
        }

        this.settings.Repository = saved;
        SaveChannels();
        this.catalog = ReleaseCatalog.Empty;
        ShowReleases();
        // not the command: it would refuse to start while the previous channel's listing is running
        _ = RefreshAsync();
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnReleaseErrorChanged(string value) => OnPropertyChanged(nameof(this.HasReleaseError));

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnLauncherUpdateChanged(Release? value)
    {
        OnPropertyChanged(nameof(this.HasLauncherUpdate));
        OnPropertyChanged(nameof(this.LauncherUpdateNotice));
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnDownloadedLauncherChanged(string? value)
    {
        OnPropertyChanged(nameof(this.HasDownloadedLauncher));
        OnPropertyChanged(nameof(this.LauncherUpdateNotice));
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnSelectedReleaseChanged(ReleaseItemViewModel? value) => Changed();

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnIsBusyChanged(bool value) => Changed();

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task BrowseAsync()
    {
        string? folderPath = await BrowseInstallFolder();
        if (folderPath is not null)
        {
            this.InstallPath = folderPath;
        }
    }

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task DetectAsync()
    {
        IReadOnlyList<InstallInfo> found = await Task.Run(InstallLocator.Find);
        this.DetectedInstalls.Clear();
        foreach (InstallInfo info in found)
        {
            this.DetectedInstalls.Add(info.Path);
        }

        OnPropertyChanged(nameof(this.HasDetectedInstalls));
        if (found.Count is 0)
        {
            this.Logger.LogWarning("No KSP install found in the usual Steam and GOG folders, choose it with Browse");
        }
        else if (string.IsNullOrWhiteSpace(this.InstallPath) || KspInstall.Inspect(this.InstallPath).Status is InstallStatus.MISSING or InstallStatus.NOT_KSP)
        {
            this.InstallPath = found[0].Path;
        }
    }

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task RefreshAsync()
    {
        CancellationTokenSource? previous = this.releaseRefresh;
        using CancellationTokenSource refresh = new();
        this.releaseRefresh = refresh;
        if (previous is not null)
        {
            await previous.CancelAsync();
        }

        ReleaseChannel channel = this.Channel;
        this.ReleaseError = string.Empty;
        ReleaseCatalog found = ReleaseCatalog.Empty;
        string error = string.Empty;
        try
        {
            found = new ReleaseCatalog(await Source().GetReleasesAsync(refresh.Token), channel.IsVersioned);

            if (found.All.Count is 0)
            {
                error = $"{channel} has no releases yet.";
            }
        }
        catch (OperationCanceledException) when (refresh.IsCancellationRequested)
        {
            return;
        }
        catch (Exception e) when (e is LauncherException
                                    or HttpRequestException
                                    or TaskCanceledException
                                    or JsonException)
        {
            error = $"Could not list releases: {e.Message}";
        }
        finally
        {
            if (ReferenceEquals(this.releaseRefresh, refresh))
            {
                this.releaseRefresh = null;
            }
        }

        if (channel != this.Channel || refresh.IsCancellationRequested)
        {
            return; // the user has moved on, and the listing of the channel they chose is on its way
        }

        this.catalog      = found;
        this.ReleaseError = error;
        ShowReleases();
    }

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task OpenSettingsAsync()
    {
        ReleaseMirror mirror = this.settings.PreferredMirror;
        if (!await this.dialogService.ShowSettingsAsync(this, this.settings))
        {
            return;
        }

        Save();
        if (this.settings.PreferredMirror != mirror && this.Channel.Mirror is not null)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task AddChannelAsync()
    {
        string channelName = await this.dialogService.PromptAsync(this, "Add a release channel",
                                                                  "The GitHub repository whose releases to offer.",
                                                                  "owner/name");

        if (string.IsNullOrWhiteSpace(channelName)) return;

        channelName = channelName.Trim();
        if (!ReleaseChannel.TryParse(channelName, out ReleaseChannel? channel) || !channel.IsValidRepository)
        {
            await this.dialogService.AlertAsync(this, "Add a release channel", $"'{channelName}' is not a valid GitHub repository (owner/name).");
            return;
        }

        if (channel.IsBuiltin)
        {
            await this.dialogService.AlertAsync(this, "Add a release channel", $"'{channelName}' is a builtin Retooled channel and cannot be added manually.");
            return;
        }

        ReleaseChannel? known = this.Channels.FirstOrDefault(c => c == channel);
        if (known is null)
        {
            this.Channels.Add(channel);
            SaveChannels();
        }

        this.Channel = known ?? channel;
    }

    [RelayCommand(CanExecute = nameof(CanRemoveChannel))]
    private void RemoveChannel()
    {
        ReleaseChannel removed = this.Channel;
        this.Channel = LauncherInfo.DefaultChannel;
        this.Channels.Remove(removed);
        SaveChannels();
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallSelectedAsync()
    {
        if (this.SelectedRelease is null) return;

        Release release = this.SelectedRelease.Release;
        InstallAction action = this.catalog.ActionFor(release, this.InstalledTag, this.InstalledSha256);
        if (release.Prerelease)
        {
            DialogResult result = await this.dialogService.ConfirmAsync(this, "Pre-release",
                                                                        $"""
                                                                         {release.Tag} is a pre-release and may be unstable. Your saves folder is copied to saves-backup before it is installed.
                                                                         Do you wish to install it anyway?
                                                                         """);
            if (result is not DialogResult.CONFIRM) return;
        }

        if (action is InstallAction.DOWNGRADE)
        {
            DialogResult result = await this.dialogService.ConfirmAsync(this, "Downgrade",
                                                                        $"""
                                                                         Saves made with {this.Install?.Release?.Tag} may not load in {release.Tag}. Your saves folder is copied to saves-backup first.
                                                                         Would you like to downgrade?
                                                                         """);
            if (result is not DialogResult.CONFIRM) return;
        }

        await RunAsync(this.ActionLabel, (service, progress, cancellationToken) =>
                           service.InstallAsync(this.InstallPath, release, this.catalog, progress, cancellationToken));
    }

    [RelayCommand(CanExecute = nameof(CanInstallFile))]
    private async Task InstallFileAsync()
    {
        IDialogStorageFile? file = await this.dialogService.PickPatchFileAsync(this, "Choose a KSP Retooled patch file");
        if (file is null)
        {
            return;
        }

        await RunAsync($"Installing {file.Name}", (service, progress, cancellationToken) =>
                           service.InstallFileAsync(this.InstallPath, file.LocalPath, this.catalog, progress, cancellationToken));
    }

    [RelayCommand(CanExecute = nameof(CanUninstall))]
    private async Task UninstallAsync()
    {
        DialogResult result = await this.dialogService.ConfirmAsync(this, "Uninstall KSP Retooled",
                                                                    """
                                                                    This restores the stock KSP files. Your saves will be kept and will be compatible with the stock version of the game.
                                                                    Proceed with the uninstallation?
                                                                    """);
        if (result is not DialogResult.CONFIRM) return;

        await RunAsync("Uninstalling", (service, progress, _) => service.UninstallAsync(this.InstallPath, progress));
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private void Play()
    {
        try
        {
            GameStarter.Start(this.Install!.Path, this.PatchPlatform, this.settings.LaunchArguments);
        }
        catch (Exception e) when (e is LauncherException or Win32Exception or IOException)
        {
            this.Logger.LogError(e, "Failed to start the game");
        }
    }

    [RelayCommand]
    private void Cancel() => this.cancel?.Cancel();

    [RelayCommand]
    private async Task OpenLauncherUpdateAsync()
    {
        if (this.LauncherUpdate is not { } release)
        {
            return;
        }

        if (!await this.launcherService.OpenUrlAsync(release.PageUrl))
        {
            await this.dialogService.AlertAsync(this, "New launcher", $"No browser could be opened. Launcher {release.Tag} is at {release.PageUrl}");
        }
    }

    /// <summary>
    /// Not while busy: restarting would stop an install half way.
    /// </summary>
    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task RestartLauncherAsync()
    {
        try
        {
            this.updater.Restart();
        }
        catch (Exception e)
        {
            this.Logger.LogError(e, "Could not update the launcher");
            await this.dialogService.AlertAsync(this, "New launcher", "The new launcher could not be installed. It will be tried again the next time the launcher starts.");
        }
    }

    /// <summary>
    /// A downloaded update is kept: the next start installs it on Windows and offers it again elsewhere.
    /// </summary>
    [RelayCommand]
    private void DismissLauncherUpdate()
    {
        this.LauncherUpdate     = null;
        this.DownloadedLauncher = null;
    }

    [RelayCommand]
    private async Task OpenDiscord()
    {
        await this.launcherService.OpenUrlAsync("https://discord.gg/U9nbBsAnv6");
    }

    [RelayCommand]
    private async Task OpenIssuesTracker()
    {
        await this.launcherService.OpenUrlAsync("https://github.com/KSP1Retooled/retooled/issues");
    }

    [RelayCommand]
    private async Task OpenLogFolder()
    {
        await this.launcherService.OpenDirectoryAsync(Program.LogsDirectory);
    }

    private async Task RunAsync(string what, Func<LauncherService, IProgress<LauncherProgress>, CancellationToken, Task<InstallInfo>> work)
    {
        this.IsBusy                = true;
        this.cancel                = new CancellationTokenSource();
        this.Activity              = what;
        this.ProgressIndeterminate = true;
        Progress<LauncherProgress> progress = new(p =>
        {
            this.Activity              = p.Stage;
            this.ProgressIndeterminate = p.Fraction is null;
            this.ProgressValue         = (p.Fraction ?? 0) * 100;
        });

        LauncherService service = new(new PatchCache(this.http, Source(), Path.Combine(LauncherInfo.DataDirectory, "cache")), this.PatchPlatform,
                                      this.loggerFactory.CreateLogger<LauncherService>());

        try
        {
            await work(service, progress, this.cancel.Token);
            this.Logger.LogInformation("{What:l}: done", what);
        }
        catch (OperationCanceledException)
        {
            this.Logger.LogWarning("{What:l}: cancelled", what);
        }
        catch (Exception e) when (e is LauncherException
                                    or PatchException
                                    or HttpRequestException
                                    or IOException
                                    or UnauthorizedAccessException)
        {
            this.Logger.LogError(e, "{What:l} failed", what);
            if (e is UnauthorizedAccessException || e.InnerException is UnauthorizedAccessException)
            {
                this.Logger.LogError("The KSP folder is not writable by this user, move the game somewhere writable or run the launcher with more rights");
            }

            await this.dialogService.AlertAsync(this, $"{what} failed", e.Message);
        }
        finally
        {
            this.cancel.Dispose();
            this.cancel                = null;
            this.IsBusy                = false;
            this.Activity              = string.Empty;
            this.ProgressIndeterminate = false;
            this.ProgressValue         = 0;
            Inspect();
            ShowReleases();
        }
    }

    private IReleaseSource Source() => MirroredReleaseSource.For(this.githubClient, this.downloadClient, this.gitcodeClient, this.Channel, this.settings.PreferredMirror, this.Logger);

    private void Inspect()
    {
        this.Install = string.IsNullOrWhiteSpace(this.InstallPath) ? null : KspInstall.Inspect(this.InstallPath);
        ShowReleases();
    }

    private void ShowReleases()
    {
        string? installed = this.InstalledTag;
        string? previous = this.SelectedRelease?.Release.Tag;
        Release? latest = this.catalog.Latest(this.PatchPlatform, this.IncludePrereleases);
        this.Releases.Clear();
        foreach (Release r in this.catalog.Visible(this.IncludePrereleases, installed))
        {
            this.Releases.Add(new ReleaseItemViewModel(r, r.Tag == installed, r == latest, r.PatchFor(this.PatchPlatform) is not null));
        }

        // keep the user's pick; otherwise offer the upgrade, else the installed release, else the newest
        this.SelectedRelease = this.Releases.FirstOrDefault(r => r.Release.Tag == previous)
                            ?? this.Releases.FirstOrDefault(r => r.Release == this.Upgrade)
                            ?? this.Releases.FirstOrDefault(r => r.IsInstalled)
                            ?? this.Releases.FirstOrDefault(r => r.HasBuild);

        OnPropertyChanged(nameof(this.HasReleases));
        OnPropertyChanged(nameof(this.ShowsPrereleases));
        OnPropertyChanged(nameof(this.CanChoosePrereleases));
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(this.InstallState));
        OnPropertyChanged(nameof(this.PlayTip));
        OnPropertyChanged(nameof(this.UpdateNotice));
        OnPropertyChanged(nameof(this.ActionLabel));
        OnPropertyChanged(nameof(this.Notes));
        this.BrowseCommand.NotifyCanExecuteChanged();
        this.DetectCommand.NotifyCanExecuteChanged();
        this.RefreshCommand.NotifyCanExecuteChanged();
        this.AddChannelCommand.NotifyCanExecuteChanged();
        this.OpenSettingsCommand.NotifyCanExecuteChanged();
        this.RemoveChannelCommand.NotifyCanExecuteChanged();
        this.InstallSelectedCommand.NotifyCanExecuteChanged();
        this.InstallFileCommand.NotifyCanExecuteChanged();
        this.UninstallCommand.NotifyCanExecuteChanged();
        this.PlayCommand.NotifyCanExecuteChanged();
        this.RestartLauncherCommand.NotifyCanExecuteChanged();
    }

    private void SaveChannels()
    {
        this.settings.Channels = [..this.Channels.Where(c => !c.IsBuiltin)];
        Save();
    }

    private void Save()
    {
        try
        {
            this.settings.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            this.Logger.LogError(e, "Could not save settings");
        }
    }

    private async Task<string?> BrowseInstallFolder()
    {
        // KSP.app is a folder, which Avalonia's file picker leaves out of what it returns
        if (Platform.Current is Platform.MACOS)
        {
            IDialogStorageFolder? folder = await this.dialogService.PickFolderAsync(this, "Choose your KSP 1.12.5 folder");
            return folder?.LocalPath;
        }

        IDialogStorageFile? file = await this.dialogService.PickPlayerAsync(this, $"Select {ExecutableNames} in your KSP 1.12.5 folder");
        return Path.GetDirectoryName(file?.LocalPath);
    }
}
