using System.Globalization;
using System.Text.Json;

namespace StudyLife.App.Core;

/// <summary>The two sizes of the Android "Today" widget, as the iOS StudyTodayWidget has its systemSmall and
/// systemMedium families.</summary>
public enum TodayWidgetSize
{
    Small,
    Medium,
}

/// <summary>A secondary row of the Today widget, below or beside the big number.</summary>
public enum TodayRow
{
    /// <summary>"5 days" (small) or "5 days in a row" (medium), shown even at zero like on iOS.</summary>
    Streak,
    /// <summary>A planned session is running right now: "title, until 14:30".</summary>
    CurrentSession,
    /// <summary>The next planned session: "Mon 14:30, title".</summary>
    NextSession,
    /// <summary>"2:05 h this week".</summary>
    Week,
}

/// <summary>
/// Which content the Android home screen widgets show per size - the same choices StudyTodayWidget.swift makes
/// for its families, kept free of platform code so they are unit tested. The Android providers only render
/// what this says.
/// </summary>
public static class TodayWidgetPlan
{
    /// <summary>Widgets at least this wide (dp) get the medium layout. A 2-cell widget is about 110 dp wide, a
    /// 4-cell one about 250 dp.</summary>
    public const double MediumMinWidthDp = 200;

    /// <summary>The system font scale from which the secondary rows are dropped, like the accessibility sizes of
    /// Dynamic Type on iOS (isAccessibilitySize): the card keeps its height and the main number stays readable.</summary>
    public const double LargeTextFontScale = 1.5;

    public static TodayWidgetSize SizeFor(double widthDp) =>
        widthDp >= MediumMinWidthDp ? TodayWidgetSize.Medium : TodayWidgetSize.Small;

    public static bool IsLargeText(double fontScale) => fontScale >= LargeTextFontScale;

    /// <summary>The rows below the main number, top to bottom.
    /// Small: the streak only. Medium: this week, the streak, and the running session - which takes precedence
    /// over the next one - or else the next session. With a large font the small card has no row and the medium
    /// card keeps the week.</summary>
    /// <param name="sessionRunning">A planned study session is running right now.</param>
    /// <param name="hasNext">A planned session is still ahead.</param>
    public static IReadOnlyList<TodayRow> Rows(TodayWidgetSize size, bool sessionRunning, bool hasNext, bool largeText)
    {
        if (size == TodayWidgetSize.Small) return largeText ? [] : [TodayRow.Streak];
        var rows = new List<TodayRow> { TodayRow.Week };
        if (largeText) return rows;
        rows.Add(TodayRow.Streak);
        if (sessionRunning) rows.Add(TodayRow.CurrentSession);
        else if (hasNext) rows.Add(TodayRow.NextSession);
        return rows;
    }

    /// <summary>Whether the next session's time is written as the clock only (it is today) rather than with the
    /// weekday (nextTimeLabel in StudyTodayWidget.swift).</summary>
    public static bool NextIsToday(DateTimeOffset start, DateTimeOffset now) =>
        start.ToLocalTime().Date == now.ToLocalTime().Date;
}

/// <summary>The two sizes of the Android course progress widget (iOS CourseProgressWidget: systemMedium and
/// systemLarge).</summary>
public enum CourseWidgetSize
{
    Medium,
    Large,
}

/// <summary>One most-studied course of the snapshot's "courses" list.</summary>
public sealed record CourseHours(string Name, string? Color, double Hours);

/// <summary>What the course progress widget reads from the snapshot: the ECTS earned out of the total and the
/// most-studied active courses (the same list the iOS widget reads), plus the app language.</summary>
public sealed record CourseProgress(double EctsEarned, double EctsTotal, IReadOnlyList<CourseHours> Courses, string? Language);

/// <summary>The rules of the course progress widget (CourseProgressView in StudyTodayWidget.swift) and the reader
/// of its data.</summary>
public static class CourseWidgetPlan
{
    /// <summary>A widget at least this tall (dp) gets the large layout. A 2-cell widget is about 110 dp high, a
    /// 4-cell one about 250 dp.</summary>
    public const double LargeMinHeightDp = 200;

    public static CourseWidgetSize SizeFor(double heightDp) =>
        heightDp >= LargeMinHeightDp ? CourseWidgetSize.Large : CourseWidgetSize.Medium;

    /// <summary>How many course rows fit: 2 on the medium card, 4 on the large one, and 1 with a large system
    /// font (the iOS card does the same at an accessibility size).</summary>
    public static int MaxCourses(CourseWidgetSize size, bool largeText) =>
        largeText ? 1 : size == CourseWidgetSize.Large ? 4 : 2;

    /// <summary>The length of a course's bar relative to the most-studied course, at least 6 percent so a course
    /// with little time still shows a stub.</summary>
    public static double BarFraction(double hours, double maxHours) =>
        Math.Min(1, Math.Max(0.06, hours / Math.Max(maxHours, 1)));

    /// <summary>The progress bar of the ECTS in whole percent, 0 to 100.</summary>
    public static int Percent(double earned, double total) =>
        total <= 0 ? 0 : (int)Math.Clamp(Math.Round(earned / total * 100), 0, 100);

    /// <summary>"42" or "42.5": whole numbers without a decimal (ectsLabel).</summary>
    public static string EctsLabel(double value) =>
        Math.Round(value) == value
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>The course colour "#rrggbb" as an opaque ARGB value for Android; null for anything else (the dot
    /// then keeps its default colour). StudyPalette.courseColor on iOS reads the same hex.</summary>
    public static int? ArgbOf(string? hex)
    {
        var digits = hex?.Trim().TrimStart('#');
        if (digits is not { Length: 6 } || !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            return null;
        return unchecked((int)0xFF000000) | rgb;
    }

    /// <summary>"12.5" with the language's decimal separator (the widget adds the localised " h").</summary>
    public static string HoursLabel(double hours, CultureInfo culture) => hours.ToString("0.0", culture);

    /// <summary>Reads the course data out of the snapshot JSON; null when the snapshot has no ECTS total (the
    /// iOS card then shows "Open StudyAtrium to load data") or cannot be read.</summary>
    public static CourseProgress? Read(ReadOnlySpan<byte> json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("ectsTotal", out var totalElement) || totalElement.ValueKind != JsonValueKind.Number) return null;
            var total = totalElement.GetDouble();
            if (total <= 0) return null;
            var earned = root.TryGetProperty("ectsEarned", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetDouble() : 0;
            var courses = new List<CourseHours>();
            if (root.TryGetProperty("courses", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                    if (string.IsNullOrEmpty(name)) continue;
                    var color = item.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                    var hours = item.TryGetProperty("hours", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetDouble() : 0;
                    courses.Add(new CourseHours(name, color, hours));
                }
            }
            var language = root.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
            return new CourseProgress(earned, total, courses, language);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
