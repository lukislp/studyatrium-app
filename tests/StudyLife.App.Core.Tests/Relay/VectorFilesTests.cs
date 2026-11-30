using System.Security.Cryptography;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The copied vector files are exactly the ones SOURCE.json names: nobody edits a vector here.</summary>
public class VectorFilesTests
{
    private static Dictionary<string, string> Recorded() =>
        Vectors.Load("SOURCE.json").GetProperty("files").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetString()!);

    [Fact]
    public void EveryCopiedFile_HasTheRecordedSha256()
    {
        foreach (var (file, expected) in Recorded())
        {
            var actual = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Vectors.Folder, file))));
            Assert.True(expected == actual, $"{file} differs from the copy recorded in SOURCE.json (expected {expected}, found {actual}).");
        }
    }

    [Fact]
    public void TheFolder_HoldsTheRecordedFilesAndNoOther()
    {
        var present = Directory.GetFiles(Vectors.Folder, "*.json").Select(Path.GetFileName).Where(f => f != "SOURCE.json").Order();

        Assert.Equal(Recorded().Keys.Order(), present);
    }

    [Fact]
    public void TheSource_NamesOneCommitOfTheRelayRepository()
    {
        var source = Vectors.Load("SOURCE.json");

        Assert.Equal("https://github.com/lukislp/push-relay", source.Text("repository"));
        Assert.Matches("^[0-9a-f]{40}$", source.Text("commit"));
    }
}
