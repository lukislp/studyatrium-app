namespace StudyLife.App.Core;

/// <summary>Addresses the app points the user to.</summary>
public static class ProjectLinks
{
    /// <summary>
    /// The publisher's support page: help for people without a server yet, the setup guide (install script and
    /// signed release bundle), the public demo server and the contact address.
    /// </summary>
    public const string SupportPageGerman = "https://legal.lktec.org/studyatrium/support/";

    /// <summary>The English support page, for every UI language except German.</summary>
    public const string SupportPageEnglish = "https://legal.lktec.org/en/studyatrium/support/";

    /// <summary>The German support page for a German UI, the English page for every other language.</summary>
    public static string SupportPage(string? language) =>
        language is not null && language.StartsWith("de", StringComparison.OrdinalIgnoreCase)
            ? SupportPageGerman
            : SupportPageEnglish;
}
