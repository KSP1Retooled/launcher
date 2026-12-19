using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using KSP.Retooled.Launcher.Common.Extensions;

namespace KSP.Retooled.Launcher.Utils;

[Flags]
public enum ChannelFlags : byte
{
    NONE          = 0b0000,
    BUILTIN       = 0b0001,
    DEBUG         = 0b0010,
    NOT_VERSIONED = 0b0100,
    LOCAL         = 0b1000
}

[JsonConverter(typeof(ReleaseChannelJsonConverter))]
public sealed record ReleaseChannel(string Owner, string Name, ChannelFlags Flags = ChannelFlags.NONE, long? ID = null, ReleaseChannel? Mirror = null)
{
    private const string DEBUG_SUFFIX = "#debug";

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

    public static bool TryParse(string value, [NotNullWhen(true)] out ReleaseChannel? channel)
    {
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
        if (nameSpan.EndsWith(DEBUG_SUFFIX))
        {
            isDebug = true;
            nameSpan = nameSpan[..^DEBUG_SUFFIX.Length];
        }

        string name = nameSpan.ToString();
        if (!IsValidRepoElement(name))
        {
            channel = null;
            return false;
        }

        if (owner.Equals(LauncherInfo.ORGANIZATION, StringComparison.OrdinalIgnoreCase))
        {
            foreach (ReleaseChannel builtin in LauncherInfo.BuiltinChannels)
            {
                if (builtin.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && builtin.IsDebug == isDebug)
                {
                    channel = builtin;
                    return true;
                }
            }
        }


        channel = new ReleaseChannel(owner, name, Flags: isDebug ? ChannelFlags.DEBUG : ChannelFlags.NONE);
        return true;
    }

    /// <inheritdoc />
    public bool Equals(ReleaseChannel? other) => other is not null
                                              && this.Owner.Equals(other.Owner, StringComparison.OrdinalIgnoreCase)
                                              && this.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase)
                                              && this.Flags == other.Flags;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(this.Owner.ToLowerOrdinal(), this.Name.ToLowerOrdinal(), (int)this.Flags);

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
