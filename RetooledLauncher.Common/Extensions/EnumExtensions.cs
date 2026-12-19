using System.Numerics;
using System.Runtime.CompilerServices;
using JetBrains.Annotations;

namespace KSP.Retooled.Launcher.Common.Extensions;

/// <summary>
/// <see cref="Enum"/> extensions
/// </summary>
[PublicAPI]
public static class EnumExtensions
{
    /// <param name="value">Enum value</param>
    /// <typeparam name="T">Enum type</typeparam>
    extension<T>(T value) where T : unmanaged, Enum
    {
        /// <summary>
        /// Checks if the enum value has the given flags set
        /// </summary>
        /// <param name="flags">Flags to check for</param>
        /// <typeparam name="TInteger">Check integer type</typeparam>
        /// <returns><see langword="true"/> if the flags are set in the value, otherwise <see langword="false"/></returns>
        public bool HasFlags<TInteger>(T flags) where TInteger : unmanaged, IBinaryInteger<TInteger>
        {
            return (Unsafe.As<T, TInteger>(ref value) & Unsafe.As<T, TInteger>(ref flags)) != TInteger.Zero;
        }

        /// <summary>
        /// Checks if the enum value has the given flags set using <see cref="int"/> for checks
        /// </summary>
        /// <param name="flags">Flags to check for</param>
        /// <returns><see langword="true"/> if the flags are set in the value, otherwise <see langword="false"/></returns>
        public bool HasFlags(T flags)
        {
            return (Unsafe.As<T, int>(ref value) & Unsafe.As<T, int>(ref flags)) != 0;
        }
    }
}
