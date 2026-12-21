using KSP.Retooled.Launcher.Releases;
using KSP.Retooled.Launcher.Utils;
using Xunit;

namespace KSP.Retooled.Launcher.Tests;

public sealed class ReleaseChannelTests
{
    [Theory]
    [InlineData("owner/repo", "owner", "repo", ChannelFlags.NONE)]
    [InlineData("other/thing", "other", "thing", ChannelFlags.NONE)]
    [InlineData("owner/repo#debug", "owner", "repo", ChannelFlags.DEBUG)]
    [InlineData("owner/repo#DEBUG", "owner", "repo", ChannelFlags.DEBUG)]
    [InlineData("owner/repo-name", "owner", "repo-name", ChannelFlags.NONE)]
    [InlineData("owner/repo_name", "owner", "repo_name", ChannelFlags.NONE)]
    [InlineData("owner/repo.name", "owner", "repo.name", ChannelFlags.NONE)]
    [InlineData("owner-name/repo", "owner-name", "repo", ChannelFlags.NONE)]
    [InlineData("owner_name/repo", "owner_name", "repo", ChannelFlags.NONE)]
    [InlineData("owner.name/repo", "owner.name", "repo", ChannelFlags.NONE)]
    public void ParsesValidRepository(string toParse, string owner, string repo, ChannelFlags flags)
    {
        Assert.True(ReleaseChannel.TryParse(toParse, out ReleaseChannel? channel));
        Assert.NotNull(channel);
        Assert.Equal(owner, channel.Owner);
        Assert.Equal(repo, channel.Name);
        Assert.Equal(flags, channel.Flags);
    }

    [Theory]
    [InlineData("local")]
    [InlineData("LOCAL")]
    [InlineData("LocaL")]
    public void ParsesCaseInsensitiveLocal(string name)
    {
        Assert.True(ReleaseChannel.TryParse(name, out ReleaseChannel? channel));
        Assert.Same(LauncherInfo.LocalChannel, channel);
    }

    public static readonly (string, ReleaseChannel)[] ParsesKnownBuiltinChannelsData =
    [
        // Normal
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO}", LauncherInfo.DefaultChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO}{ReleaseChannel.DEBUG_SUFFIX}", LauncherInfo.DebugChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.EXPERIMENTAL_REPO}", LauncherInfo.ExperimentalChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.EXPERIMENTAL_REPO}{ReleaseChannel.DEBUG_SUFFIX}", LauncherInfo.ExperimentalDebugChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.LAUNCHER_REPO}", LauncherInfo.LauncherChannel),
        ($"{LauncherInfo.GITCODE_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO}", LauncherInfo.DefaultChannelMirror),
        ($"{LauncherInfo.GITCODE_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO}{ReleaseChannel.DEBUG_SUFFIX}", LauncherInfo.DebugChannelMirror),

        // Uppercase
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO.ToUpperOrdinal()}", LauncherInfo.DefaultChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO.ToUpperOrdinal()}{ReleaseChannel.DEBUG_SUFFIX.ToUpperOrdinal()}", LauncherInfo.DebugChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.EXPERIMENTAL_REPO.ToUpperOrdinal()}", LauncherInfo.ExperimentalChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.EXPERIMENTAL_REPO.ToUpperOrdinal()}{ReleaseChannel.DEBUG_SUFFIX.ToUpperOrdinal()}", LauncherInfo.ExperimentalDebugChannel),
        ($"{LauncherInfo.GITHUB_ORGANIZATION}/{LauncherInfo.LAUNCHER_REPO.ToUpperOrdinal()}", LauncherInfo.LauncherChannel),
        ($"{LauncherInfo.GITCODE_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO.ToUpperOrdinal()}", LauncherInfo.DefaultChannelMirror),
        ($"{LauncherInfo.GITCODE_ORGANIZATION}/{LauncherInfo.DEFAULT_REPO.ToUpperOrdinal()}{ReleaseChannel.DEBUG_SUFFIX.ToUpperOrdinal()}", LauncherInfo.DebugChannelMirror),
    ];

    [Theory]
    [MemberData(nameof(ParsesKnownBuiltinChannelsData))]
    public void ParsesKnownBuiltinChannels(string toParse, ReleaseChannel expected)
    {
        Assert.True(ReleaseChannel.TryParse(toParse, out ReleaseChannel? channel));
        Assert.Same(expected, channel);
    }

    [Theory]
    [InlineData("owner", "owner", "", ChannelFlags.NONE)]
    [InlineData("repo", "", "repo", ChannelFlags.NONE)]
    [InlineData("", "", "", ChannelFlags.NONE)]
    [InlineData("a/b/c", "a/b", "c", ChannelFlags.NONE)]
    [InlineData("a/b/c", "a", "b/c", ChannelFlags.NONE)]
    [InlineData("owner//repo", "owner/", "repo", ChannelFlags.NONE)]
    [InlineData("owner///repo", "owner", "/repo", ChannelFlags.NONE)]
    [InlineData("/repo", "", "repo", ChannelFlags.NONE)]
    [InlineData("owner/", "owner", "", ChannelFlags.NONE)]
    [InlineData("owner@org/repo", "owner@org", "repo", ChannelFlags.NONE)]
    [InlineData("owner/repo!", "owner", "repo!", ChannelFlags.NONE)]
    [InlineData("owner/repo;", "owner", "repo;", ChannelFlags.NONE)]
    [InlineData("owner/repo?", "owner", "repo?", ChannelFlags.NONE)]
    [InlineData("owner/#debug", "owner", "", ChannelFlags.DEBUG)]
    [InlineData("owner/re@po#debug", "owner", "re@po", ChannelFlags.DEBUG)]
    [InlineData(null, null, null, ChannelFlags.NONE)]
    public void RejectsInvalidInput(string? input, string? owner, string? repo, ChannelFlags flags)
    {
        Assert.False(ReleaseChannel.TryParse(input, out ReleaseChannel? channel));
        channel = new ReleaseChannel(owner!, repo!, Flags: flags);
        Assert.False(channel.IsValidRepository);
        Assert.Equal(channel.ToString(), string.Empty);

    }

    public static readonly (ReleaseChannel, ReleaseChannel, bool)[] RepoEqualityData =
    [
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo"), true),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("Owner", "Repo"), true),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("OWNER", "REPO"), true),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "other"), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("other", "repo"), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", Flags: ChannelFlags.DEBUG), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", Flags: ChannelFlags.BUILTIN), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", Flags: ChannelFlags.NOT_VERSIONED), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", Flags: ChannelFlags.LOCAL), false),
        (new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), true),
        (new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), new ReleaseChannel(string.Empty, "REPO", Flags: ChannelFlags.LOCAL), true),
        (new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), new ReleaseChannel(string.Empty, "other", Flags: ChannelFlags.LOCAL), false),
        (new ReleaseChannel("owner", "repo", Flags: ChannelFlags.LOCAL), new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), true),
        (new ReleaseChannel(string.Empty, "repo", Flags: ChannelFlags.LOCAL), new ReleaseChannel("owner", "repo", Flags: ChannelFlags.LOCAL), true),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", ID: 100L), false),
        (new ReleaseChannel("owner", "repo"), new ReleaseChannel("owner", "repo", Mirror: new ReleaseChannel("other", "mirror")), true)
    ];

    [Theory]
    [MemberData(nameof(RepoEqualityData))]
    public void EqualsMatchForEquivalentChannels(ReleaseChannel first, ReleaseChannel second, bool isEqual)
    {
        Assert.Equal(isEqual, first.Equals(second));
    }

    [Theory]
    [MemberData(nameof(RepoEqualityData))]
    public void HashCodesMatchForEquivalentChannels(ReleaseChannel first, ReleaseChannel second, bool isEqual)
    {
        Assert.Equal(isEqual, first.GetHashCode() == second.GetHashCode());
    }

    [Theory]
    [InlineData(ChannelFlags.BUILTIN, true)]
    [InlineData(ChannelFlags.DEBUG, false)]
    [InlineData(ChannelFlags.NOT_VERSIONED, false)]
    [InlineData(ChannelFlags.LOCAL, false)]
    [InlineData(ChannelFlags.BUILTIN | ChannelFlags.DEBUG, true)]
    public void BuiltinFlagPropagatesToIsBuiltin(ChannelFlags flags, bool expected)
    {
        ReleaseChannel channel = new("owner", "repo", Flags: flags);
        Assert.Equal(expected, channel.IsBuiltin);
    }

    [Theory]
    [InlineData(ChannelFlags.BUILTIN, true)]
    [InlineData(ChannelFlags.DEBUG, true)]
    [InlineData(ChannelFlags.NOT_VERSIONED, false)]
    [InlineData(ChannelFlags.LOCAL, true)]
    [InlineData(ChannelFlags.NOT_VERSIONED | ChannelFlags.DEBUG, false)]
    public void NotVersionedFlagPropagatesToIsVersioned(ChannelFlags flags, bool expected)
    {
        ReleaseChannel channel = new("owner", "repo", Flags: flags);
        Assert.Equal(expected, channel.IsVersioned);
    }

    [Theory]
    [InlineData(ChannelFlags.BUILTIN, false)]
    [InlineData(ChannelFlags.DEBUG, false)]
    [InlineData(ChannelFlags.NOT_VERSIONED, false)]
    [InlineData(ChannelFlags.LOCAL, true)]
    [InlineData(ChannelFlags.BUILTIN | ChannelFlags.LOCAL, true)]
    public void LocalFlagPropagatesToIsLocal(ChannelFlags flags, bool expected)
    {
        ReleaseChannel channel = new("owner", "repo", Flags: flags);
        Assert.Equal(expected, channel.IsLocal);
    }

    [Theory]
    [InlineData(ChannelFlags.BUILTIN, false)]
    [InlineData(ChannelFlags.DEBUG, true)]
    [InlineData(ChannelFlags.NOT_VERSIONED, false)]
    [InlineData(ChannelFlags.LOCAL, false)]
    [InlineData(ChannelFlags.BUILTIN | ChannelFlags.DEBUG, true)]
    public void DebugFlagPropagatesToIsDebug(ChannelFlags flags, bool expected)
    {
        ReleaseChannel channel = new("owner", "repo", Flags: flags);
        Assert.Equal(expected, channel.IsDebug);
    }

    public static readonly (ReleaseChannel, string)[] ToStringPrintsExpectedSerializedNameData =
    [
        (new ReleaseChannel("owner", "repo"), "owner/repo"),
        (new ReleaseChannel("owner", "REPO"), "owner/REPO"),
        (new ReleaseChannel("OWNER", "repo"), "OWNER/repo"),
        (new ReleaseChannel("OWNER", "REPO"), "OWNER/REPO"),
        (new ReleaseChannel("owner", "repo-name"), "owner/repo-name"),
        (new ReleaseChannel("owner", "repo", Flags: ChannelFlags.DEBUG), $"owner/repo{ReleaseChannel.DEBUG_SUFFIX}"),
        (new ReleaseChannel("owner", "repo", Flags: ChannelFlags.LOCAL), "repo"),
        (new ReleaseChannel("owner", "repo", Flags: ChannelFlags.NOT_VERSIONED), "owner/repo"),
        (new ReleaseChannel("owner", "repo", Flags: ChannelFlags.BUILTIN), "owner/repo"),
        (new ReleaseChannel("owner", "repo", ID: 200L), "owner/repo"),
    ];

    [Theory]
    [MemberData(nameof(ToStringPrintsExpectedSerializedNameData))]
    public void ToStringPrintsExpectedSerializedName(ReleaseChannel channel, string expected)
    {
        Assert.Equal(expected, channel.ToString());
    }

    [Theory]
    [InlineData("owner/repo", "owner", "repo", ChannelFlags.NONE)]
    [InlineData("other/thing", "other", "thing", ChannelFlags.NONE)]
    [InlineData("owner/repo", "owner", "repo", ChannelFlags.DEBUG)]
    [InlineData("other/thing", "other", "thing", ChannelFlags.DEBUG)]
    [InlineData("owner/repo-name", "owner", "repo-name", ChannelFlags.NONE)]
    [InlineData("owner/repo_name", "owner", "repo_name", ChannelFlags.NONE)]
    [InlineData("owner/repo.name", "owner", "repo.name", ChannelFlags.NONE)]
    [InlineData("owner-name/repo", "owner-name", "repo", ChannelFlags.NONE)]
    [InlineData("owner_name/repo", "owner_name", "repo", ChannelFlags.NONE)]
    [InlineData("owner.name/repo", "owner.name", "repo", ChannelFlags.NONE)]
    public void RepositoryPropertyCombinesOwnerAndName(string expected, string owner, string name, ChannelFlags flags)
    {
        ReleaseChannel channel = new(owner, name, Flags: flags);
        Assert.Equal(expected, channel.Repository);
    }

    public static readonly (ReleaseChannel, bool)[] ValidatesRepositoryNamesData =
    [
        (new ReleaseChannel("KSP1Retooled", "retooled"), true),
        (new ReleaseChannel("a", "b.c-d_e"), true),
        (new ReleaseChannel("noslash", string.Empty), false),
        (new ReleaseChannel(string.Empty, "noslash"), false),
        (new ReleaseChannel("a/b", "c"), false),
        (new ReleaseChannel("a/..", "c"), false),
    ];

    [Theory, MemberData(nameof(ValidatesRepositoryNamesData))]
    public void ValidatesRepositoryNames(ReleaseChannel channel, bool valid) => Assert.Equal(valid, channel.IsValidRepository);
}
