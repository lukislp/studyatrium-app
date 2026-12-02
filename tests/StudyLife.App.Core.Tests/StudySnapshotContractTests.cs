using System.Globalization;
using System.Text.Json;
using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

/// <summary>The writer side of the study snapshot against the fixture the Swift reader is tested with
/// (native/shared/Tests/StudySnapshotTests), so the app, the widgets and the Siri extension agree on one file.</summary>
public class StudySnapshotContractTests
{
    private static readonly string FixturePath =
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "widget-snapshot.json");

    private static JsonElement Fixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixturePath));
        return document.RootElement.Clone();
    }

    private static JsonElement Written(DateTime now, int today, int week, int streak)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            StudySnapshotContract.WriteCounters(json, now, today, week, streak);
            json.WriteEndObject();
        }
        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    [Fact]
    public void TheWriter_ProducesTheFixturesCounters()
    {
        var fixture = Fixture();
        var day = DateTime.ParseExact(fixture.GetProperty("day").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        var written = Written(day.AddHours(14), fixture.GetProperty("todayMinutes").GetInt32(),
            fixture.GetProperty("weekMinutes").GetInt32(), fixture.GetProperty("streakDays").GetInt32());

        foreach (var field in StudySnapshotContract.CounterFields)
            Assert.Equal(fixture.GetProperty(field).ToString(), written.GetProperty(field).ToString());
    }

    [Fact]
    public void TheWriter_WritesExactlyTheCounterFields()
    {
        var written = Written(new DateTime(2026, 12, 2, 9, 0, 0), 1, 2, 3);

        Assert.Equal(StudySnapshotContract.CounterFields, written.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void TheFixture_HasEveryCounterWithItsJsonType()
    {
        var fixture = Fixture();

        Assert.Equal(JsonValueKind.String, fixture.GetProperty("day").ValueKind);
        foreach (var field in StudySnapshotContract.CounterFields.Skip(1))
            Assert.True(fixture.GetProperty(field).TryGetInt32(out _), $"{field} is no integer");
    }

    [Fact]
    public void TheDay_IsGregorianWhateverTheCurrentCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // Thai uses the Buddhist calendar (year 2569 for 2026): the snapshot must not.
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            var written = Written(new DateTime(2026, 12, 2, 9, 0, 0), 0, 0, 0);

            Assert.Equal("2026-12-02", written.GetProperty("day").GetString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void TheLocation_IsTheOneTheSwiftReaderOpens()
    {
        Assert.Equal("group.app.studylife.mobile", StudySnapshotContract.AppGroupId);
        Assert.Equal("widget-snapshot.json", StudySnapshotContract.FileName);
    }
}
