using System.Globalization;

using ErgApp.Web.Resources;

namespace ErgApp.Web.Services;

/// <summary>Times as the box writes them: m:ss (h:mm:ss past the hour), and paces with tenths, m:ss.t.</summary>
public static class Format
{
    public static string Time(int milliseconds)
    {
        TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    public static string Pace(int milliseconds)
    {
        TimeSpan pace = TimeSpan.FromMilliseconds(milliseconds);
        return $"{(int)pace.TotalMinutes}:{pace.Seconds:00}.{pace.Milliseconds / 100}";
    }

    /// <summary>Reads m:ss, mm:ss, h:mm:ss or plain seconds; m:ss.t keeps the tenths.</summary>
    public static bool TryReadTime(string? text, out int milliseconds)
    {
        milliseconds = 0;
        string value = (text ?? string.Empty).Trim().Replace(',', '.');
        if (value.Length == 0)
        {
            return false;
        }

        string[] parts = value.Split(':');
        if (parts.Length > 3 || parts.Any(part => part.Length == 0))
        {
            return false;
        }

        double total = 0;
        for (int index = 0; index < parts.Length; index++)
        {
            bool last = index == parts.Length - 1;
            if (!double.TryParse(parts[index], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) || number < 0
                || (!last && parts[index].Contains('.', StringComparison.Ordinal)) || (index > 0 && number >= 60))
            {
                return false;
            }

            total = (total * 60) + number;
        }

        milliseconds = (int)Math.Round(total * 1000);
        return milliseconds > 0;
    }

    /// <summary>A day as the panel's language writes it: «jueves 4 de diciembre», «Thursday, 4 December».</summary>
    public static string Day(DateOnly day) => day.ToString(WebTexts.FormatDayPattern, CultureInfo.CurrentCulture);

    /// <summary>The name of a day of the week, 1 Monday … 7 Sunday, as a plan numbers them.</summary>
    public static string WeekDay(int day) => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)(day % 7));

    public static string ShortWeekDay(int day) => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(day % 7));

    /// <summary>A moment in this computer's time, short: «jue 4 dic, 18:30».</summary>
    public static string Moment(DateTimeOffset moment) => moment.ToLocalTime().ToString(WebTexts.FormatMomentPattern, CultureInfo.CurrentCulture);
}
