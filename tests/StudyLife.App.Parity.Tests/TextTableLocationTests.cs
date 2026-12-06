using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using StudyLife.App.Core;

namespace StudyLife.App.Parity.Tests;

/// <summary>
/// Toolbelt.Blazor.I18nText reads its text tables outside a browser as plain files below
/// AppContext.BaseDirectory/wwwroot/_content/i18ntext. On Android the tables are assets inside the APK, so the app
/// copies them to such a folder and moves the base directory there (AndroidTextTables, BundledTextTables). Android
/// showed every text as its key until that existed (release 1.19.5). This pins the library's side of the
/// arrangement: the folder BundledTextTables writes is the one the library's reader opens, and a pinned client
/// whose library reads somewhere else fails here instead of on a device.
/// </summary>
[Collection(nameof(BaseDirectoryCollection))]
public class TextTableLocationTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "i18n-parity-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
    private readonly object? _originalBase = AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY");

    public void Dispose()
    {
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", _originalBase);
        if (Directory.Exists(_base)) Directory.Delete(_base, recursive: true);
    }

    [Fact]
    public async Task The_library_reads_the_tables_from_the_folder_the_app_copies_them_to()
    {
        const string table = "StudyLife.Client.I18nText.IndexText.de.json";
        BundledTextTables.Sync(_base, "test", [table], _ => new MemoryStream("""{"Quote5":"Ein Satz"}"""u8.ToArray()));
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", _base);

        var libraryAssembly = typeof(Toolbelt.Blazor.I18nText.I18nText).Assembly;
        var readerType = libraryAssembly.GetType("Toolbelt.Blazor.I18nText.Internals.TextMapReaderForServer", throwOnError: true)!;
        var reader = Activator.CreateInstance(readerType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [new ServiceCollection().BuildServiceProvider()], null)!;
        var read = readerType.GetMethod("ReadAsync")!;

        var result = await (ValueTask<Dictionary<string, string>?>)read.Invoke(reader, [BundledTextTables.RelativeFolder + "/" + table, ""])!;

        Assert.NotNull(result);
        Assert.Equal("Ein Satz", result!["Quote5"]);
    }

    [Fact]
    public void The_library_requests_the_tables_under_the_folder_the_app_copies_them_to()
    {
        // FetchTextTableAsync builds "_content/i18ntext/<type full name>.<lang>.json"; the literal is in the library.
        var dll = File.ReadAllBytes(typeof(Toolbelt.Blazor.I18nText.I18nText).Assembly.Location);
        var literal = System.Text.Encoding.Unicode.GetBytes(BundledTextTables.RelativeFolder + "/");

        Assert.True(dll.AsSpan().IndexOf(literal) >= 0);
    }
}

[CollectionDefinition(nameof(BaseDirectoryCollection), DisableParallelization = true)]
public class BaseDirectoryCollection;
