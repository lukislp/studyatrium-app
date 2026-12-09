using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public sealed class BundleTextTableLocatorTests : IDisposable
{
    private readonly string _resources = Path.Combine(Path.GetTempPath(), "bundleres-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_resources)) Directory.Delete(_resources, recursive: true);
    }

    private string TablesFolder => Path.Combine(_resources, "wwwroot", "_content", "i18ntext");

    [Fact]
    public void Points_the_base_directory_at_the_resources_folder_that_holds_the_tables()
    {
        Directory.CreateDirectory(TablesFolder);
        File.WriteAllText(Path.Combine(TablesFolder, "A.en.json"), "{}");

        var baseDirectory = BundleTextTableLocator.BaseDirectoryFor(_resources);

        Assert.Equal(_resources + Path.DirectorySeparatorChar, baseDirectory);
        // The library combines <base>/wwwroot with _content/i18ntext/<table>: that is the file in the bundle.
        Assert.True(File.Exists(Path.Combine(baseDirectory!, "wwwroot", "_content", "i18ntext", "A.en.json")));
    }

    [Fact]
    public void Keeps_a_single_trailing_separator()
    {
        Directory.CreateDirectory(TablesFolder);
        File.WriteAllText(Path.Combine(TablesFolder, "A.en.json"), "{}");

        var baseDirectory = BundleTextTableLocator.BaseDirectoryFor(_resources + Path.DirectorySeparatorChar);

        Assert.Equal(_resources + Path.DirectorySeparatorChar, baseDirectory);
    }

    [Fact]
    public void Returns_null_when_the_bundle_has_no_tables_folder()
    {
        Directory.CreateDirectory(_resources);

        Assert.Null(BundleTextTableLocator.BaseDirectoryFor(_resources));
    }

    [Fact]
    public void Returns_null_when_the_tables_folder_is_empty()
    {
        Directory.CreateDirectory(TablesFolder);

        Assert.Null(BundleTextTableLocator.BaseDirectoryFor(_resources));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Returns_null_without_a_resources_path(string? resourcesPath)
    {
        Assert.Null(BundleTextTableLocator.BaseDirectoryFor(resourcesPath));
    }
}
