namespace StudyLife.App.Core;

/// <summary>The two home screen widget kinds of the iOS extension (StudyTodayWidget.swift): "StudyLifeToday" and
/// "StudyLifeCourses".</summary>
public enum HomeWidgetKind
{
    StudyToday,
    CourseProgress,
}

/// <summary>The home screen families of WidgetKit an Android widget mirrors (systemSmall, systemMedium,
/// systemLarge).</summary>
public enum HomeWidgetFamily
{
    Small,
    Medium,
    Large,
}

/// <summary>One entry of the Android widget picker: a widget kind of the iOS extension at one of its home screen
/// families, with the cells it takes when it is added (android:targetCellWidth/Height). The size a user can resize
/// it to afterwards is free; the layout then follows the box (<see cref="TodayWidgetPlan.LayoutFor"/>,
/// <see cref="CourseWidgetPlan.LayoutFor"/>).</summary>
public sealed record HomeWidgetEntry(HomeWidgetKind Kind, HomeWidgetFamily Family, string IosKind, int CellWidth, int CellHeight)
{
    /// <summary>android:minWidth/minHeight in dp for a cell count: the classic 70 × n − 30 of the launcher
    /// grid, which every launcher fits into n cells. Android 12+ takes the target cells instead.</summary>
    public static int MinDp(int cells) => 70 * cells - 30;

    public int MinWidthDp => MinDp(CellWidth);

    public int MinHeightDp => MinDp(CellHeight);
}

/// <summary>
/// The Android widget picker offers what the iOS widget gallery offers: one entry per home screen family of each
/// widget kind, so the Android user picks "Study progress" small or medium and "Course progress" medium or large,
/// as on iOS (an Android launcher shows one size per provider). The lock screen families of the iOS Today widget
/// (accessoryCircular, accessoryRectangular, accessoryInline) have no home screen counterpart and are not listed.
/// </summary>
public static class HomeWidgetCatalog
{
    public static readonly IReadOnlyList<HomeWidgetEntry> All =
    [
        new(HomeWidgetKind.StudyToday, HomeWidgetFamily.Small, "StudyLifeToday", 2, 2),
        new(HomeWidgetKind.StudyToday, HomeWidgetFamily.Medium, "StudyLifeToday", 4, 2),
        new(HomeWidgetKind.CourseProgress, HomeWidgetFamily.Medium, "StudyLifeCourses", 4, 2),
        new(HomeWidgetKind.CourseProgress, HomeWidgetFamily.Large, "StudyLifeCourses", 4, 4),
    ];

    /// <summary>The smallest box (dp) a widget of the kind can be resized to (android:minResizeWidth/Height): the
    /// Today card down to its small 2 × 2 layout, the course card down to its medium 4 × 2 one.</summary>
    public static (int WidthDp, int HeightDp) MinResize(HomeWidgetKind kind) => kind == HomeWidgetKind.StudyToday
        ? (HomeWidgetEntry.MinDp(2), HomeWidgetEntry.MinDp(2))
        : (HomeWidgetEntry.MinDp(4), HomeWidgetEntry.MinDp(2));
}

/// <summary>A widget box in dp.</summary>
public readonly record struct WidgetBox(double WidthDp, double HeightDp);

/// <summary>
/// How a home screen widget fills the box the launcher gives it. The box is first floored onto a fixed grid of
/// widths and heights (<see cref="GridWidthsDp"/> × <see cref="GridHeightsDp"/>); every grid point is one layout.
/// From Android 12 the provider hands the launcher one RemoteViews per grid point and the launcher applies the
/// closest one that fits - on a full grid that is exactly the floored box, so the launcher's choice and
/// <see cref="Floor"/> (used before Android 12, from the size the launcher reports) are the same. 16 points is the
/// most a RemoteViews size map takes.
/// The text then grows with the box: <see cref="Scale"/> says how much larger than the base layout it may be, so
/// a widget on a tablet's large cells is not a small card in a big empty box, and never larger than fits.
/// </summary>
public static class ResponsiveWidget
{
    public static readonly IReadOnlyList<double> GridWidthsDp = [110, 150, 250, 500];

    public static readonly IReadOnlyList<double> GridHeightsDp = [110, 150, 250, 400];

    /// <summary>The steps the text grows in, so a resize by a few dp does not change it.</summary>
    public const double ScaleStep = 0.25;

    /// <summary>All grid boxes, the size map of Android 12+.</summary>
    public static IReadOnlyList<WidgetBox> Grid { get; } =
        [.. GridWidthsDp.SelectMany(w => GridHeightsDp.Select(h => new WidgetBox(w, h)))];

    /// <summary>The largest grid box that fits into <paramref name="box"/>; the smallest one when nothing fits (the
    /// launcher does the same).</summary>
    public static WidgetBox Floor(WidgetBox box)
    {
        var width = FloorOnto(GridWidthsDp, box.WidthDp);
        var height = FloorOnto(GridHeightsDp, box.HeightDp);
        // One side below the grid: no box fits, and the launcher falls back to the smallest one as a whole.
        return width is null || height is null ? Grid[0] : new WidgetBox(width.Value, height.Value);
    }

    /// <summary>Within half a dp, so a box measured a fraction below a grid point (dp from pixels) still gets it.</summary>
    private static double? FloorOnto(IReadOnlyList<double> steps, double value) =>
        steps.Where(step => step <= value + 0.5).Select(step => (double?)step).LastOrDefault();

    /// <summary>How much larger than its base layout (designed for <paramref name="baseBox"/>) a layout's text may be
    /// in <paramref name="box"/>: the smaller of the two ratios, floored to <see cref="ScaleStep"/>, between 1 and
    /// <paramref name="max"/>. Divided by the system font scale above 1, because the sp sizes grow with it already -
    /// a large system font is kept, it just does not push a grown layout out of its box.</summary>
    public static double Scale(WidgetBox box, WidgetBox baseBox, double max, double fontScale)
    {
        var ratio = Math.Min(box.WidthDp / baseBox.WidthDp, box.HeightDp / baseBox.HeightDp);
        var stepped = Math.Floor(ratio / ScaleStep) * ScaleStep;
        var grown = Math.Clamp(stepped, 1, max);
        return Math.Max(1, grown / Math.Max(1, fontScale));
    }
}

/// <summary>A layout of the Today widget for one box: the iOS family it mirrors and how much larger its text is.</summary>
public sealed record TodayWidgetLayout(TodayWidgetSize Size, double Scale);

/// <summary>A layout of the course progress widget for one box.</summary>
public sealed record CourseWidgetLayout(CourseWidgetSize Size, double Scale);
