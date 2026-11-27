using System.Globalization;

namespace ShiftGuard.Domain.Common;

/// <summary>Culture-independent formatting used in rule messages and audit descriptions.</summary>
public static class DisplayFormat
{
    public static string IsoDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Day(DateOnly date) => date.ToString("ddd yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Hours(decimal hours) => hours.ToString("0.##", CultureInfo.InvariantCulture) + "h";

    public static string Range(DateRange range) => $"{Day(range.Start)} to {Day(range.End)}";
}
