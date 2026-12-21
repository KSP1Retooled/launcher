using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using JetBrains.Annotations;
using KSP.Retooled.Launcher.Common.Extensions;
using KSP.Retooled.Launcher.Converters;
using KSP.Retooled.Launcher.Utils;

namespace KSP.Retooled.Launcher.Releases;

/// <summary>
/// Release channel flags
/// </summary>
[Flags]
public enum ChannelFlags : byte
{
    /// <summary>No channel flag</summary>
    NONE          = 0b0000,
    /// <summary>This is a channel builtin to the launcher</summary>
    BUILTIN       = 0b0001,
    /// <summary>This channel provides debug patches</summary>
    DEBUG         = 0b0010,
    /// <summary>This channel does not provide versioned patches</summary>
    NOT_VERSIONED = 0b0100,
    /// <summary>This channel provides patches from a local source</summary>
    LOCAL         = 0b1000
}

/// <summary>
/// Release channel object
/// </summary>
/// <param name="Owner">Repository owner, unused for local channels</param>
/// <param name="Name">Channel name</param>
/// <param name="Flags">Channel flags</param>
/// <param name="ID">Repository ID, either the GitHub or GitCode repo ID, optional</param>
/// <param name="Mirror">The mirroring channel, optional</param>
[PublicAPI, JsonConverter(typeof(ReleaseChannelJsonConverter))]
public sealed record ReleaseChannel(string Owner, string Name, ChannelFlags Flags = ChannelFlags.NONE, long? ID = null, ReleaseChannel? Mirror = null)
{
    /// <summary>
    /// Debug channel name suffix
    /// </summary>
    internal const string DEBUG_SUFFIX = "#debug";

    /// <summary>
    /// Empty, default release channel
    /// </summary>
    public static ReleaseChannel Empty { get; } = new(string.Empty, string.Empty);

    /// <summary>
    /// If this release channel is builtin to the Launcher
    /// </summary>
    public bool IsBuiltin => this.Flags.HasFlags<ChannelFlags, byte>(ChannelFlags.BUILTIN);

    /// <summary>
    /// Marks a channel that offers its repository's debug patches instead of the regular ones.
    /// </summary>
    public bool IsDebug => this.Flags.HasFlags<ChannelFlags, byte>(ChannelFlags.DEBUG);

    /// <summary>
    /// Whether the channel's releases are versions, each replacing the ones before it, rather than separate builds.
    /// </summary>
    public bool IsVersioned => !this.Flags.HasFlags<ChannelFlags, byte>(ChannelFlags.NOT_VERSIONED);

    /// <summary>
    /// If this channel is a local source instead of a repository
    /// </summary>
    public bool IsLocal => this.Flags.HasFlags<ChannelFlags, byte>(ChannelFlags.LOCAL);

    /// <summary>
    /// If this is a valid repository channel
    /// </summary>
    public bool IsValidRepository => IsValidRepoElement(this.Owner) && IsValidRepoElement(this.Name);

    /// <summary>
    /// The GitHub repository behind a channel.
    /// </summary>
    public string Repository => $"{this.Owner}/{this.Name}";

    private static bool IsValidRepoElement(string element) => !string.IsNullOrEmpty(element)
                                                           && element.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    /// <summary>
    /// Tries to parse a ReleaseChannel<br/>
    /// If the name matches a builtin channel, it's known reference will be used
    /// </summary>
    /// <param name="value">Channel value to parse</param>
    /// <param name="channel">The parsed channel, if any</param>
    /// <returns><see langword="true"/> if the channel was parsed, otherwise <see langword="false"/></returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out ReleaseChannel? channel)
    {
        if (string.IsNullOrEmpty(value))
        {
            channel = null;
            return false;
        }

        if (value.Equals(LauncherInfo.LocalChannel.Name, StringComparison.OrdinalIgnoreCase))
        {
            channel = LauncherInfo.LocalChannel;
            return true;
        }

        int slashCount = value.Count('/');
        if (slashCount is not 1)
        {
            channel = null;
            return false;
        }

        Span<Range> splits = stackalloc Range[2];
        int splitCount = value.Split(splits, '/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (splitCount is not 2)
        {
            channel = null;
            return false;
        }

        string owner = value[splits[0]];
        if (!IsValidRepoElement(owner))
        {
            channel = null;
            return false;
        }

        bool isDebug = false;
        ReadOnlySpan<char> nameSpan = value.AsSpan(splits[1]);
        if (nameSpan.EndsWith(DEBUG_SUFFIX, StringComparison.OrdinalIgnoreCase))
        {
            isDebug  = true;
            nameSpan = nameSpan[..^DEBUG_SUFFIX.Length];
        }

        string name = nameSpan.ToString();
        if (!IsValidRepoElement(name))
        {
            channel = null;
            return false;
        }

        if (LauncherInfo.BuiltinChannels.TryGetValue(owner, out ImmutableArray<ReleaseChannel> builtinChannels))
        {
            foreach (ReleaseChannel builtin in builtinChannels)
            {
                if (builtin.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && builtin.IsDebug == isDebug)
                {
                    channel = builtin;
                    return true;
                }
            }
        }

        ChannelFlags flags = isDebug ? ChannelFlags.DEBUG : ChannelFlags.NONE;
        channel = new ReleaseChannel(owner, name, Flags: flags);
        return true;
    }

    /// <inheritdoc />
    public bool Equals(ReleaseChannel? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (this.IsLocal) return other.IsLocal && this.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase);
        return this.Owner.Equals(other.Owner, StringComparison.OrdinalIgnoreCase)
            && this.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase)
            && this.Flags == other.Flags
            && this.ID == other.ID;
    }

    /// <inheritdoc />
    public override int GetHashCode() => !this.IsLocal
                                             ? HashCode.Combine(this.Owner.ToLowerOrdinal(), this.Name.ToLowerOrdinal(), this.Flags, this.ID)
                                             : this.Name.ToLowerOrdinal().GetHashCode();

    /// <summary>
    /// The string representation of this channel
    /// </summary>
    public override string ToString()
    {
        if (this.IsLocal) return this.Name;
        if (!this.IsValidRepository) return string.Empty;

        return this.IsDebug ? this.Repository + DEBUG_SUFFIX : this.Repository;
    }
}
