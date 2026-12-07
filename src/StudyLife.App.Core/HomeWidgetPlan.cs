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
    /// <summary>The box the small layout is designed for (iOS systemSmall, 2 × 2 cells); the text grows up to
    /// <see cref="SmallMaxScale"/> times in larger boxes.</summary>
    public static readonly WidgetBox SmallBase = new(110, 110);

    /// <summary>The box the medium layout is designed for (iOS systemMedium, 4 × 2 cells).</summary>
    public static readonly WidgetBox MediumBase = new(250, 110);

    public const double SmallMaxScale = 3;
    public const double MediumMaxScale = 2;

    /// <summary>The base text sizes (sp) of the layouts: the big number and every other text. The layout files
    /// carry the same values; the provider multiplies them by the layout's scale.</summary>
    public const double ValueTextSp = 30, CaptionTextSp = 12;

    /// <summary>The system font scale from which the secondary rows are dropped, like the accessibility sizes of
    /// Dynamic Type on iOS (isAccessibilitySize): the card keeps its height and the main number stays readable.</summary>
    public const double LargeTextFontScale = 1.5;

    /// <summary>The layout for a box the launcher gives the widget. The shape picks the family, as the iOS families
    /// are shaped: a wide box (at least 250 dp and one and a half times as wide as high, a 4 × 2 card) gets the
    /// medium layout with the "Start focus" button and the rows beside the number; any other box - a 2 × 2 card,
    /// also on a tablet's large cells, or a square 4 × 4 - the small one. The text then grows with the box.</summary>
    public static TodayWidgetLayout LayoutFor(WidgetBox box, double fontScale)
    {
        var grid = ResponsiveWidget.Floor(box);
        var medium = grid.WidthDp >= MediumBase.WidthDp && grid.WidthDp >= 1.5 * grid.HeightDp;
        return medium
            ? new(TodayWidgetSize.Medium, ResponsiveWidget.Scale(grid, MediumBase, MediumMaxScale, fontScale))
            : new(TodayWidgetSize.Small, ResponsiveWidget.Scale(grid, SmallBase, SmallMaxScale, fontScale));
    }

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
    /// <summary>The box the medium layout is designed for (iOS systemMedium, 4 × 2 cells, two courses).</summary>
    public static readonly WidgetBox MediumBase = new(250, 110);

    /// <summary>The box the large layout is designed for (iOS systemLarge, 4 × 4 cells, four courses).</summary>
    public static readonly WidgetBox LargeBase = new(250, 250);

    public const double MaxScale = 2;

    /// <summary>The base text size (sp) of every text of the card and the base sizes (dp) of its bars and dots, as
    /// in the layout files; the provider multiplies them by the layout's scale.</summary>
    public const double TextSp = 12, CourseBarWidthDp = 60, CourseBarHeightDp = 6, DotDp = 8, EctsBarHeightDp = 8;

    /// <summary>The layout for a box: from 250 dp high (4 cells) the large one with four courses, below that the
    /// medium one with two, as the iOS families. The text grows with the box.</summary>
    public static CourseWidgetLayout LayoutFor(WidgetBox box, double fontScale)
    {
        var grid = ResponsiveWidget.Floor(box);
        return grid.HeightDp >= LargeBase.HeightDp
            ? new(CourseWidgetSize.Large, ResponsiveWidget.Scale(grid, LargeBase, MaxScale, fontScale))
            : new(CourseWidgetSize.Medium, ResponsiveWidget.Scale(grid, MediumBase, MaxScale, fontScale));
    }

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
