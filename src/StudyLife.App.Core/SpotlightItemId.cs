namespace StudyLife.App.Core;

/// <summary>
/// The identifiers of the app's Spotlight items (Services/SpotlightIndexer.cs writes them) and the page a
/// tapped item opens (<see cref="AppEntryRouter.FromSpotlightItem"/>). One place, so the writer and the reader
/// cannot drift apart.
/// </summary>
public static class SpotlightItemId
{
    public const string NotePrefix = "note-";
    public const string CoursePrefix = "course-";

    public static string ForNote(object id) => $"{NotePrefix}{id}";

    public static string ForCourse(object id) => $"{CoursePrefix}{id}";
}
