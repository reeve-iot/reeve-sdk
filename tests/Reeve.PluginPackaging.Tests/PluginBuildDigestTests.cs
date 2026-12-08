using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginBuildDigestTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reeve-digest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private void Write(string relativePath, string content = "x")
    {
        var path = Path.Combine(_dir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static string Sha(string content) => Hash(Encoding.UTF8.GetBytes(content));

    private static void AssertRefused((string Sha256, string RelativePath)[] files, string named)
    {
        var digest = () => PluginBuildDigest.DigestOf(files);

        digest.Should().Throw<ArgumentException>().WithMessage($"*{named}*").Which.ParamName.Should().Be("files");
    }

    private static readonly string Good = new('a', 64);

    [Fact]
    public void The_listing_is_the_one_sha256sum_prints_ordered_by_path_bytes()
    {
        var dir = _dir;
        Directory.CreateDirectory(Path.Combine(dir, "b"));
        File.WriteAllText(Path.Combine(dir, "a.dll"), "a");
        File.WriteAllText(Path.Combine(dir, "B.dll"), "B");
        File.WriteAllText(Path.Combine(dir, "b", "c.so"), "c");
        string Line(string content, string path) => $"{Hash(Encoding.UTF8.GetBytes(content))}  {path}\n";
        var expected = Hash(Encoding.UTF8.GetBytes(Line("B", "B.dll") + Line("a", "a.dll") + Line("c", "b/c.so")));

        var listing = PluginBuildDigest.Compute(dir, "a.dll");

        listing.Digest.Should().Be(expected);
        listing.FileCount.Should().Be(3);
        listing.EntryOnly.Should().BeFalse();
    }

    [Fact]
    public void Files_lists_the_regular_files_in_utf8_byte_order_and_leaves_the_host_written_ones_out()
    {
        foreach (var name in new[]
        {
            "Entry.dll", "a.dll", "B.dll", "sub/z.txt", ".hidden", "sub/reeve-plugin.json", "runtimes/linux/.artifact-sha256",
            "reeve-plugin.json", ".artifact-sha256", "\U0001F600.txt", "\uFFFD.txt",
        })
            Write(name, name);

        var files = PluginBuildDigest.Files(_dir);

        files.Select(f => f.RelativePath).Should().Equal(
            ".hidden", "B.dll", "Entry.dll", "a.dll", "runtimes/linux/.artifact-sha256", "sub/reeve-plugin.json", "sub/z.txt",
            "\uFFFD.txt", "\U0001F600.txt");
        files.Should().OnlyContain(f => f.FullPath == Path.GetFullPath(Path.Combine(_dir, f.RelativePath)));
        var listing = PluginBuildDigest.Compute(_dir, "Entry.dll");
        files.Count.Should().Be(listing.FileCount);
        PluginBuildDigest.DigestOf(files.Select(f => (Sha(f.RelativePath), f.RelativePath))).Should().Be(listing.Digest);
    }

    [Fact]
    public void Files_refuses_a_file_link_as_Compute_does()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "symbolic links need privileges on Windows");
        Write("a.dll");
        File.CreateSymbolicLink(Path.Combine(_dir, "link.dll"), Path.Combine(_dir, "a.dll"));

        var compute = () => PluginBuildDigest.Compute(_dir, "a.dll");
        var message = compute.Should().Throw<PluginBuildDigestException>().Which.Message;

        message.Should().Contain("link.dll");
        var files = () => PluginBuildDigest.Files(_dir);
        files.Should().Throw<PluginBuildDigestException>().WithMessage(message);
    }

    [Fact]
    public void Files_refuses_a_directory_link_as_Compute_does()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "symbolic links need privileges on Windows");
        Write("real/a.dll");
        Directory.CreateSymbolicLink(Path.Combine(_dir, "linked"), Path.Combine(_dir, "real"));

        var compute = () => PluginBuildDigest.Compute(_dir, "a.dll");
        var message = compute.Should().Throw<PluginBuildDigestException>().Which.Message;

        message.Should().Contain("linked");
        var files = () => PluginBuildDigest.Files(_dir);
        files.Should().Throw<PluginBuildDigestException>().WithMessage(message);
    }

    [Theory]
    [InlineData("back\\slash.dll")]
    [InlineData("line\nfeed.dll")]
    [InlineData("carriage\rreturn.dll")]
    public void Files_refuses_an_ambiguous_path_as_Compute_does(string name)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows file names cannot hold these characters");
        Write(name);

        var compute = () => PluginBuildDigest.Compute(_dir, "a.dll");
        var message = compute.Should().Throw<PluginBuildDigestException>().Which.Message;

        var files = () => PluginBuildDigest.Files(_dir);
        files.Should().Throw<PluginBuildDigestException>().WithMessage(message);
    }

    [Fact]
    public void A_flat_build_holding_its_entry_alone_is_entry_only()
    {
        Write("Entry.dll", "entry");
        Write("reeve-plugin.json");
        Write(".artifact-sha256");

        var files = PluginBuildDigest.Files(_dir);
        var listing = PluginBuildDigest.Compute(_dir, "Entry.dll");

        files.Select(f => f.RelativePath).Should().Equal("Entry.dll");
        PluginBuildDigest.IsEntryOnly(files, "Entry.dll").Should().BeTrue().And.Be(listing.EntryOnly);
        PluginBuildDigest.DigestOf([(Sha("entry"), "Entry.dll")]).Should().Be(listing.Digest);
    }

    [Fact]
    public void A_build_with_a_second_file_is_not_entry_only()
    {
        Write("Entry.dll");
        Write("Other.dll");

        var files = PluginBuildDigest.Files(_dir);

        PluginBuildDigest.IsEntryOnly(files, "Entry.dll").Should().BeFalse().And.Be(PluginBuildDigest.Compute(_dir, "Entry.dll").EntryOnly);
    }

    [Fact]
    public void An_empty_listing_digests_as_an_empty_build()
    {
        Directory.CreateDirectory(_dir);

        PluginBuildDigest.DigestOf([]).Should().Be(PluginBuildDigest.Compute(_dir, "Entry.dll").Digest);
    }

    [Fact]
    public void DigestOf_refuses_an_uppercase_hash() =>
        AssertRefused([(new string('A', 64), "a.dll")], "a.dll");

    [Fact]
    public void DigestOf_refuses_a_hash_of_the_wrong_length() =>
        AssertRefused([(new string('a', 63), "a.dll")], "a.dll");

    [Fact]
    public void DigestOf_refuses_a_path_with_a_line_feed() =>
        AssertRefused([(Good, "line\nfeed.dll")], "feed.dll");

    [Fact]
    public void DigestOf_refuses_the_top_level_manifest() =>
        AssertRefused([(Good, "reeve-plugin.json")], "reeve-plugin.json");

    [Fact]
    public void DigestOf_refuses_an_empty_path() =>
        AssertRefused([(Good, "")], "''");

    [Fact]
    public void DigestOf_refuses_entries_out_of_utf8_order() =>
        AssertRefused([(Good, "\U0001F600.txt"), (Good, "\uFFFD.txt")], "\uFFFD.txt");

    [Fact]
    public void DigestOf_refuses_a_repeated_path() =>
        AssertRefused([(Good, "a.dll"), (Good, "a.dll")], "a.dll");

    [Fact]
    public void DigestOf_refuses_the_top_level_artifact_digest_file() =>
        AssertRefused([(Good, ".artifact-sha256")], ".artifact-sha256");

    [Fact]
    public void DigestOf_refuses_a_path_with_a_backslash() =>
        AssertRefused([(Good, "back\\slash.dll")], "slash.dll");
}
