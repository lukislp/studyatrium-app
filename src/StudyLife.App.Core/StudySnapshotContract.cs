using System.Globalization;
using System.Text.Json;

namespace StudyLife.App.Core;

/// <summary>
/// The part of the study snapshot (<c>widget-snapshot.json</c> in the App Group container) that every reader
/// depends on: where it lives and the four counters. The app writes it (Services/HomeWidgetSnapshot.cs); the
/// home screen widgets and the App Intents extension that answers Siri read it with one Swift reader,
/// <c>native/shared/Sources/StudySnapshot/StudySnapshotStore.swift</c>. Both sides are tested against
/// <c>tests/StudyLife.App.Core.Tests/Fixtures/widget-snapshot.json</c>.
/// </summary>
public static class StudySnapshotContract
{
    public const string AppGroupId = "group.app.studylife.mobile";
    public const string FileName = "widget-snapshot.json";

    /// <summary>The local day of the snapshot, which the readers compare with "now" to zero stale
    /// counters. Invariant culture: the Swift reader parses Gregorian yyyy-MM-dd whatever the phone's
    /// calendar setting is.</summary>
    public const string DayFormat = "yyyy-MM-dd";

    /// <summary>The fields a reader cannot do without, in the order they are written.</summary>
    public static readonly IReadOnlyList<string> CounterFields = ["day", "todayMinutes", "weekMinutes", "streakDays"];

    /// <summary>Writes the four counters into the snapshot object that <paramref name="json"/> is inside.</summary>
    public static void WriteCounters(Utf8JsonWriter json, DateTime now, int todayMinutes, int weekMinutes, int streakDays)
    {
        ArgumentNullException.ThrowIfNull(json);
        json.WriteString("day", now.ToString(DayFormat, CultureInfo.InvariantCulture));
        json.WriteNumber("todayMinutes", todayMinutes);
        json.WriteNumber("weekMinutes", weekMinutes);
        json.WriteNumber("streakDays", streakDays);
    }
}
