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

    /// <summary>The note id inside a note identifier ("note-7" → 7). Null for anything else, including an id
    /// that is not a positive whole number: the route it goes into is built from it, so only digits pass.</summary>
    public static int? NoteIdOf(string? identifier)
    {
        if (identifier is null || !identifier.StartsWith(NotePrefix, StringComparison.Ordinal))
            return null;
        var digits = identifier.AsSpan(NotePrefix.Length);
        if (digits.IsEmpty || digits.Length > 9)
            return null;
        foreach (var c in digits)
        {
            if (c is < '0' or > '9')
                return null;
        }
        var id = int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
        return id > 0 ? id : null;
    }
}
