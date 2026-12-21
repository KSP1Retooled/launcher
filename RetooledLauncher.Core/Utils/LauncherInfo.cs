using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Reflection;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Releases;

namespace KSP.Retooled.Launcher.Utils;

[PublicAPI]
public static class LauncherInfo
{
    /// <summary>
    /// Launcher UserAgent header value
    /// </summary>
    public const string USER_AGENT = "KSPRetooledLauncher";
    /// <summary>
    /// Retooled GitHub organization name
    /// </summary>
    public const string GITHUB_ORGANIZATION = "KSP1Retooled";
    /// <summary>
    /// Retooled GitCode organization name
    /// </summary>
    public const string GITCODE_ORGANIZATION = "ksp1retooled";
    /// <summary>
    /// Default repository name
    /// </summary>
    public const string DEFAULT_REPO = "retooled";
    /// <summary>
    /// Experimental repository name
    /// </summary>
    public const string EXPERIMENTAL_REPO = "experimental";
    /// <summary>
    /// Launcher repository name
    /// </summary>
    public const string LAUNCHER_REPO = "launcher";

    /// <summary>
    /// The GitCode (gitcode.com) copy of <see cref="DefaultChannel"/>, for when GitHub cannot be reached.
    /// </summary>
    public static ReleaseChannel DefaultChannelMirror { get; } = new(GITCODE_ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN, ID: 8414095L);

    /// <summary>
    /// Where releases come from until the release repository is settled; overridable in settings.
    /// </summary>
    public static ReleaseChannel DefaultChannel { get; } = new(GITHUB_ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN, ID: 1422958612L, Mirror: DefaultChannelMirror);

    /// <summary>
    /// The mirror default repository's releases with their debug patches; always offered.
    /// </summary>
    public static ReleaseChannel DebugChannelMirror { get; } = new(GITCODE_ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.DEBUG, ID: 8414095L);

    /// <summary>
    /// The default repository's releases with their debug patches; always offered.
    /// </summary>
    public static ReleaseChannel DebugChannel { get; } = new(GITHUB_ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.DEBUG, ID: 1422958612L, Mirror: DebugChannelMirror);

    /// <summary>
    /// Builds of pull requests for players to try, one release per pull request (<c>pr-&lt;number&gt;</c>); always
    /// offered.
    /// A release's patches are replaced in place when its pull request is built again.
    /// </summary>
    public static ReleaseChannel ExperimentalChannel { get; } = new(GITHUB_ORGANIZATION, EXPERIMENTAL_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.NOT_VERSIONED, ID: 1464911844L);

    /// <summary>
    /// Builds of pull requests for players to try, one release per pull request (<c>pr-&lt;number&gt;</c>), always offered.
    /// A release's patches are replaced in place when its pull request is built again. Debug version of this channel.
    /// </summary>
    public static ReleaseChannel ExperimentalDebugChannel { get; } = new(GITHUB_ORGANIZATION, EXPERIMENTAL_REPO,
                                                                         Flags: ChannelFlags.BUILTIN | ChannelFlags.DEBUG | ChannelFlags.NOT_VERSIONED,
                                                                         ID: 1464911844L);

    /// <summary>
    /// The channel of a patch installed from a local file; never a repository, which holds a '/'.
    /// </summary>
    public static ReleaseChannel LocalChannel { get; } = new(string.Empty, "local", Flags: ChannelFlags.BUILTIN | ChannelFlags.LOCAL);

    /// <summary>
    /// Builds of pull requests for players to try, one release per pull request (<c>pr-&lt;number&gt;</c>); always
    /// offered.
    /// A release's patches are replaced in place when its pull request is built again.
    /// </summary>
    public static ReleaseChannel LauncherChannel { get; } = new(GITHUB_ORGANIZATION, LAUNCHER_REPO, ChannelFlags.BUILTIN, ID: 1446174886L);

    /// <summary>
    /// Retooled builtin channels
    /// </summary>
    public static FrozenDictionary<string, ImmutableArray<ReleaseChannel>> BuiltinChannels { get; } = new Dictionary<string, ImmutableArray<ReleaseChannel>>
    {
        [GITHUB_ORGANIZATION]  = [DefaultChannel, DebugChannel, ExperimentalChannel, ExperimentalDebugChannel, LauncherChannel],
        [GITCODE_ORGANIZATION] = [DefaultChannelMirror, DebugChannelMirror],
    }.ToFrozenDictionary();

    /// <summary>
    /// Current assembly version
    /// </summary>
    public static string Version { get; } = (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                                                                                                           ?.InformationalVersion.Split('+')[0] ?? "0.1.0";

    /// <summary>
    /// Per-user data: <c>%LOCALAPPDATA%</c>, <c>~/Library/Application Support</c> or <c>~/.local/share</c>.
    /// </summary>
    public static string DataDirectory { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                                                               "KSPRetooled", "Launcher");
}
