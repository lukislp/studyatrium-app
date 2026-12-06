using System.Text;
using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public sealed class BundledTextTablesTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "texttables-" + Guid.NewGuid().ToString("N"));

    private string Folder => Path.Combine(BundledTextTables.WebRootOf(_base), "_content", "i18ntext");

    public void Dispose()
    {
        if (Directory.Exists(_base)) Directory.Delete(_base, recursive: true);
    }

    private static Stream Text(string s) => new MemoryStream(Encoding.UTF8.GetBytes(s));

    [Fact]
    public void Puts_every_table_where_the_library_reads_it()
    {
        var written = BundledTextTables.Sync(_base, "1.0", ["A.de.json", "A.en.json"], n => Text("{\"k\":\"" + n + "\"}"));

        Assert.Equal(2, written);
        Assert.Equal("{\"k\":\"A.de.json\"}", File.ReadAllText(Path.Combine(Folder, "A.de.json")));
        Assert.True(File.Exists(Path.Combine(Folder, "A.en.json")));
    }

    [Fact]
    public void Does_nothing_when_the_folder_is_already_current()
    {
        BundledTextTables.Sync(_base, "1.0", ["A.en.json"], _ => Text("{}"));

        var written = BundledTextTables.Sync(_base, "1.0", ["A.en.json"], _ => throw new InvalidOperationException("must not open"));

        Assert.Equal(0, written);
    }

    [Fact]
    public void A_new_build_rewrites_the_tables_and_drops_those_no_longer_shipped()
    {
        BundledTextTables.Sync(_base, "1.0", ["A.en.json", "Old.en.json"], _ => Text("old"));

        var written = BundledTextTables.Sync(_base, "1.1", ["A.en.json"], _ => Text("new"));

        Assert.Equal(1, written);
        Assert.Equal("new", File.ReadAllText(Path.Combine(Folder, "A.en.json")));
        Assert.False(File.Exists(Path.Combine(Folder, "Old.en.json")));
    }

    [Fact]
    public void A_deleted_table_is_restored_even_with_the_same_stamp()
    {
        BundledTextTables.Sync(_base, "1.0", ["A.en.json"], _ => Text("{}"));
        File.Delete(Path.Combine(Folder, "A.en.json"));

        Assert.Equal(1, BundledTextTables.Sync(_base, "1.0", ["A.en.json"], _ => Text("{}")));
        Assert.True(File.Exists(Path.Combine(Folder, "A.en.json")));
    }

    [Fact]
    public void An_interrupted_copy_has_no_stamp_and_is_done_again()
    {
        BundledTextTables.Sync(_base, "1.0", ["A.en.json"], _ => Text("{}"));

        Assert.Throws<IOException>(() => BundledTextTables.Sync(_base, "2.0", ["A.en.json", "B.en.json"],
            n => n == "B.en.json" ? throw new IOException("disk full") : Text("{}")));
        Assert.False(File.Exists(Path.Combine(Folder, BundledTextTables.StampFileName)));

        Assert.Equal(2, BundledTextTables.Sync(_base, "2.0", ["A.en.json", "B.en.json"], _ => Text("{}")));
    }

    [Fact]
    public void A_package_without_tables_is_an_error_not_an_empty_ui()
    {
        Assert.Throws<InvalidOperationException>(() => BundledTextTables.Sync(_base, "1.0", [], _ => Text("{}")));
    }

    [Fact]
    public void A_name_that_leaves_the_folder_is_refused()
    {
        Assert.Throws<ArgumentException>(() => BundledTextTables.Sync(_base, "1.0", ["../escape.json"], _ => Text("{}")));
    }
}
