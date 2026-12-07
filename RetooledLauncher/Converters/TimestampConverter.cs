using System.Globalization;
using Avalonia.Data.Converters;

namespace KSP.Retooled.Launcher.App.Converters;

public class TimestampConverter : IValueConverter
{
    private const string TIMESTAMP_FORMAT = "HH:mm:ss.fff";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (targetType != typeof(string)) throw new NotSupportedException("Must be converting DateTimeOffset to a string");
        if (value is not DateTimeOffset timestamp) return string.Empty;

        return timestamp.ToLocalTime().ToString(TIMESTAMP_FORMAT, CultureInfo.InvariantCulture);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (targetType != typeof(DateTimeOffset)) throw new NotSupportedException("Must be converting back string to a DateTimeOffset");
        if (value is not string timestamp) return DateTimeOffset.MinValue;

        return DateTimeOffset.TryParseExact(timestamp, TIMESTAMP_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset result)
                   ? result
                   : DateTimeOffset.MinValue;
    }
}
