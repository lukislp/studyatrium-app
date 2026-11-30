using System.Text;
using System.Text.Json;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>
/// The pinned copy of the push relay's contract vectors (Relay/Vectors, see SOURCE.json there). The files
/// are ordinary JSON and are read with the ordinary reader; the strict one is what the tests examine.
/// </summary>
internal static class Vectors
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Relay", "Vectors");

    public static JsonElement Load(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, file)));
        return document.RootElement.Clone();
    }

    public static IEnumerable<JsonElement> Cases(string file, string list) => Load(file).GetProperty(list).EnumerateArray();

    public static JsonElement Case(string file, string list, string name) =>
        Cases(file, list).Single(c => c.Text("name") == name);

    public static string[] Names(string file, string list) => [.. Cases(file, list).Select(c => c.Text("name"))];

    public static string Text(this JsonElement element, string member) => element.GetProperty(member).GetString()!;

    public static string? TextOrNull(this JsonElement element, string member) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static byte[] Utf8(this string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>A lenient decoder, independent of the one under test.</summary>
    public static byte[] LenientBase64Url(string text)
    {
        var standard = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(standard.PadRight(standard.Length + (4 - standard.Length % 4) % 4, '='));
    }
}
