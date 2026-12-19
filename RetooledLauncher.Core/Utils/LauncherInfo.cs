using System.Collections.Immutable;
using System.Reflection;

namespace KSP.Retooled.Launcher.Utils;

public static class LauncherInfo
{
    /// <summary>
    /// Retooled git organization name
    /// </summary>
    public const string ORGANIZATION = "KSP1Retooled";
    /// <summary>
    /// Default repository name
    /// </summary>
    private const string DEFAULT_REPO = "retooled";
    /// <summary>
    /// Experimental repository name
    /// </summary>
    private const string EXPERIMENTAL_REPO = "experimental";
    /// <summary>
    /// Launcher repository name
    /// </summary>
    private const string LAUNCHER_REPO = "launcher";

    /// <summary>
    /// Where releases come from until the release repository is settled; overridable in settings.
    /// </summary>
    public static ReleaseChannel DefaultChannel { get; } = new(ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN, ID: 1422958612L);

    /// <summary>
    /// The GitCode (gitcode.com) copy of <see cref="DefaultChannel"/>, for when GitHub cannot be reached.
    /// </summary>
    public static ReleaseChannel DefaultChannelMirror { get; } = new(ORGANIZATION.ToLowerOrdinal(), DEFAULT_REPO, Flags: ChannelFlags.BUILTIN, ID: 8414095L);

    /// <summary>
    /// The default repository's releases with their debug patches; always offered.
    /// </summary>
    public static ReleaseChannel DebugChannel { get; } = new(ORGANIZATION, DEFAULT_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.DEBUG, ID: 1422958612L);

    /// <summary>
    /// The mirror default repository's releases with their debug patches; always offered.
    /// </summary>
    public static ReleaseChannel DebugChannelMirror { get; } = new(ORGANIZATION.ToLowerOrdinal(), DEFAULT_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.DEBUG, ID: 8414095L);

    /// <summary>
    /// Builds of pull requests for players to try, one release per pull request (<c>pr-&lt;number&gt;</c>); always
    /// offered.
    /// A release's patches are replaced in place when its pull request is built again.
    /// </summary>
    public static ReleaseChannel ExperimentalChannel { get; } = new(ORGANIZATION, EXPERIMENTAL_REPO, Flags: ChannelFlags.BUILTIN | ChannelFlags.NOT_VERSIONED, ID: 1464911844L);

    /// <summary>
    /// The channel of a patch installed from a local file; never a repository, which holds a '/'.
    /// </summary>
    public static ReleaseChannel LocalChannel { get; } = new(string.Empty, "local", Flags: ChannelFlags.BUILTIN | ChannelFlags.LOCAL);

    /// <summary>
    /// Builds of pull requests for players to try, one release per pull request (<c>pr-&lt;number&gt;</c>); always
    /// offered.
    /// A release's patches are replaced in place when its pull request is built again.
    /// </summary>
    public static ReleaseChannel LauncherChannel { get; } = new(ORGANIZATION, LAUNCHER_REPO, ChannelFlags.BUILTIN, ID: 1446174886L);

    /// <summary>
    /// Retooled builtin channels
    /// </summary>
    public static ImmutableArray<ReleaseChannel> BuiltinChannels { get; } = [DefaultChannel, DebugChannel, ExperimentalChannel, LauncherChannel];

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

    /// <summary>
    /// The GitCode repository that mirrors a GitHub one, if any.
    /// </summary>
    public static ReleaseChannel? MirrorOf(ReleaseChannel channel)
    {
        if (channel == DefaultChannel) return DefaultChannelMirror;
        if (channel == DebugChannel) return DebugChannelMirror;
        return null;
    }
}
