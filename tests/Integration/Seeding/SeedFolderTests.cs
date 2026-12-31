using Wreq.Infrastructure.Seeding;

namespace Wreq.Integration.Tests.Seeding;

/// <summary>A seed file can come from somebody else. What it names must not get other files of the computer into wreq.</summary>
public sealed class SeedFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("wreq-test-").FullName;
    private readonly SeedFolder _folder;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SeedFolderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "seed/docs"));
        Directory.CreateDirectory(Path.Combine(_root, "seed-other"));
        File.WriteAllText(Path.Combine(_root, "secret.md"), "Secret");
        File.WriteAllText(Path.Combine(_root, "seed-other/secret.md"), "Secret");
        File.WriteAllText(Path.Combine(_root, "seed/docs/a.md"), "\uFEFFOne\r\nTwo\r\n");
        File.WriteAllText(Path.Combine(_root, "seed/..a.md"), "Dots");
        File.WriteAllBytes(Path.Combine(_root, "seed/binary"), [0xFF, 0x00, 0x80]);
        _folder = new SeedFolder(Path.Combine(_root, "seed"));
    }

    // AC-75
    [Theory]
    [InlineData("docs/a.md", "One\nTwo\n")]
    [InlineData("./docs/../docs/a.md", "One\nTwo\n")]
    [InlineData("..a.md", "Dots")]
    public async Task A_file_in_the_folder_is_read(string name, string text) =>
        Assert.Equal((text, null), await _folder.ReadTextAsync(name, Ct));

    // AC-76
    [Theory]
    [InlineData("../secret.md", "outside")]
    [InlineData("docs/../../secret.md", "outside")]
    [InlineData("../seed-other/secret.md", "outside")]
    [InlineData("..", "outside")]
    [InlineData("/etc/hostname", "is no name")]
    [InlineData("..\\secret.md", "is no name")]
    [InlineData("", "is no name")]
    [InlineData("docs", "There is no file")]
    [InlineData("none.md", "There is no file")]
    [InlineData("binary", "UTF-8")]
    public async Task Anything_else_is_not(string name, string problem)
    {
        var (text, said) = await _folder.ReadTextAsync(name, Ct);

        Assert.Null(text);
        Assert.Contains(problem, said);
    }

    [Fact]
    public async Task A_symbolic_link_is_not_followed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows, making a symbolic link needs special rights.");
        File.CreateSymbolicLink(Path.Combine(_root, "seed/link.md"), Path.Combine(_root, "secret.md"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "seed/out"), _root);

        foreach (var name in new[] { "link.md", "out/secret.md" })
        {
            var (text, problem) = await _folder.ReadTextAsync(name, Ct);
            Assert.Null(text);
            Assert.Contains("symbolic link", problem);
        }
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
