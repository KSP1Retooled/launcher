namespace KSP.Retooled.Patch.UnityFS;

/// <summary>
/// How a block of a UnityFS file, or its block and directory info, is
/// compressed.
/// </summary>
internal enum CompressionType
{
    NONE = 0,
    LZMA = 1,
    LZ4 = 2,
    LZ4_HC = 3
}
