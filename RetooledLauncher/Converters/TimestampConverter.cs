using System.Globalization;
using Avalonia.Data.Converters;

namespace KSP.Retooled.Launcher.App.Converters;

public class TimestampConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (targetType != typeof(string)) throw new NotSupportedException("Must be converting DateTimeOffset to a string");
        if (value is not DateTimeOffset timestamp) return string.Empty;

        return timestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (targetType != typeof(DateTimeOffset)) throw new NotSupportedException("Must be converting back string to a DateTimeOffset");
        if (value is not string timestamp) return DateTimeOffset.MinValue;

        return DateTimeOffset.TryParseExact(timestamp, "HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset result)
                   ? result
                   : DateTimeOffset.MinValue;
    }
}
