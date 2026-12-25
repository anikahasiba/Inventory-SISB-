using System.Globalization;

namespace SISB.Framework.Time;

/// <summary>
/// Centralized Bangladesh Standard Time conversion helpers.
/// Database timestamps should remain UTC; convert only when interpreting
/// business-day boundaries or displaying timestamps to users.
/// </summary>
public static class BangladeshTime
{
    public const string TimeZoneId = "Asia/Dhaka";
    public const string DisplayName = "Bangladesh Standard Time";

    private static readonly TimeZoneInfo Zone = ResolveTimeZone();

    public static DateTime UtcNow => DateTime.UtcNow;

    /// <summary>The current Bangladesh wall-clock time (DateTimeKind.Unspecified).</summary>
    public static DateTime Now => ToBangladesh(DateTime.UtcNow);

    /// <summary>The current calendar date in Bangladesh.</summary>
    public static DateTime Today => Now.Date;

    public static TimeZoneInfo TimeZone => Zone;

    /// <summary>
    /// Converts a UTC timestamp to Bangladesh time.
    /// Unspecified DateTime values read from SQL Server are treated as UTC.
    /// </summary>
    public static DateTime ToBangladesh(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        return TimeZoneInfo.ConvertTimeFromUtc(utc, Zone);
    }

    /// <summary>
    /// Converts a Bangladesh local date/time to UTC for database comparisons.
    /// DateTimeKind.Unspecified is intentional: the input is a Bangladesh wall time.
    /// </summary>
    public static DateTime ToUtc(DateTime bangladeshLocal)
    {
        var local = DateTime.SpecifyKind(bangladeshLocal, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }

    /// <summary>
    /// Gets the UTC interval that represents one Bangladesh calendar day.
    /// The end is exclusive and should be used with a less-than comparison.
    /// </summary>
    public static (DateTime StartUtc, DateTime EndUtc) GetUtcDayRange(DateTime bangladeshDate)
    {
        var startLocal = DateTime.SpecifyKind(bangladeshDate.Date, DateTimeKind.Unspecified);
        var endLocal = startLocal.AddDays(1);

        return (ToUtc(startLocal), ToUtc(endLocal));
    }

    public static string Format(DateTime utcValue, string format = "dd MMM yyyy, hh:mm tt")
    {
        return ToBangladesh(utcValue).ToString(format, CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone(
                    TimeZoneId,
                    TimeSpan.FromHours(6),
                    DisplayName,
                    DisplayName);
            }
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone(
                TimeZoneId,
                TimeSpan.FromHours(6),
                DisplayName,
                DisplayName);
        }
    }
}
