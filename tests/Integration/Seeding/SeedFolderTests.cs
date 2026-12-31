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
            Assert.Contains("symbolic link", (await _folder.WriteTextAsync(name, "Changed", Ct)).Problem);
            Assert.Equal("Secret", File.ReadAllText(Path.Combine(_root, "secret.md")));
        }
    }

    [Theory]
    [InlineData("../secret.md", "outside")]
    [InlineData("docs/../../secret.md", "outside")]
    [InlineData("/secret.md", "is no name")]
    [InlineData("docs", "cannot be written")]
    [InlineData("docs/a.md/b.md", "cannot be written")]
    public async Task Nothing_is_written_that_is_no_file_in_the_folder(string name, string problem)
    {
        var (isWritten, said) = await _folder.WriteTextAsync(name, "Changed", Ct);

        Assert.False(isWritten);
        Assert.Contains(problem, said);
        Assert.Equal("Secret", File.ReadAllText(Path.Combine(_root, "secret.md")));
    }

    [Fact]
    public async Task A_file_is_written_only_when_its_text_is_another_one()
    {
        Assert.Equal((false, null), await _folder.WriteTextAsync("docs/a.md", "One\nTwo\n", Ct));
        Assert.Equal("\uFEFFOne\r\nTwo\r\n"u8, File.ReadAllBytes(Path.Combine(_root, "seed/docs/a.md")));

        Assert.Equal((true, null), await _folder.WriteTextAsync("docs/a.md", "Ä\n", Ct));
        Assert.Equal("Ä\n"u8, File.ReadAllBytes(Path.Combine(_root, "seed/docs/a.md")));
        Assert.Equal((true, null), await _folder.WriteTextAsync("new/deep/b.md", "B\n", Ct));
        Assert.Equal(("B\n", null), await _folder.ReadTextAsync("new/deep/b.md", Ct));
    }

    [Fact]
    public void Hidden_files_do_not_count()
    {
        var path = Path.Combine(_root, "new");
        var folder = new SeedFolder(path);
        Assert.Equal((false, null), folder.Look());

        Directory.CreateDirectory(Path.Combine(path, ".git"));
        Assert.Equal((false, null), folder.Look());
        Assert.False(folder.Has("seed.yaml"));

        File.WriteAllText(Path.Combine(path, "seed.yaml"), "");
        Assert.Equal((true, null), folder.Look());
        Assert.True(folder.Has("seed.yaml"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
