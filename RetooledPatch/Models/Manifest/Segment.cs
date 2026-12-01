using System.Text.Json.Serialization;

namespace KSP.Retooled.Patch.Models.Manifest;

public enum SegmentKind
{
    /// <summary>
    /// A sequence of bytes that is copied verbatim from the source file.
    /// </summary>
    [JsonStringEnumMemberName("Copy")]
    COPY,

    /// <summary>
    /// A bsdiff patch stream.
    /// </summary>
    [JsonStringEnumMemberName("BsDiff")]
    BS_DIFF,

    /// <summary>
    /// Literal data stored in the patch that is then copied to the output.
    /// </summary>
    [JsonStringEnumMemberName("Literal")]
    LITERAL
}

public sealed class Segment
{
    public SegmentKind Kind { get; set; }

    public int? File { get; set; }

    public long? Offset { get; set; }

    public long Length { get; set; }

    public List<Extent>? Refs { get; set; }

    public long? Blob { get; set; }

    /// <summary>
    /// Bytes this segment consumes from its section.
    /// </summary>
    [JsonIgnore]
    public long ArchiveBytes => this.Kind switch
    {
        SegmentKind.BS_DIFF => this.Blob ?? 0,
        SegmentKind.LITERAL => this.Length,
        _                   => 0
    };

    public static Segment Copy(int file, long offset, long length) => new()
    {
        Kind   = SegmentKind.COPY,
        File   = file,
        Offset = offset,
        Length = length
    };

    public static Segment Diff(List<Extent> refs, long length, long blob) => new()
    {
        Kind   = SegmentKind.BS_DIFF,
        Refs   = refs,
        Length = length,
        Blob   = blob
    };

    public static Segment Literal(long length) => new()
    {
        Kind   = SegmentKind.LITERAL,
        Length = length
    };
}
