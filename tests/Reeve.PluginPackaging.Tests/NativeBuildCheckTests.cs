using AwesomeAssertions;
using Reeve.Tests.Shared;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class NativeBuildCheckTests
{
    private readonly string build = Directory.CreateTempSubdirectory("native-build-").FullName;

    private string? Refusal(byte[] program, string runtimeIdentifier = "linux-x64")
    {
        File.WriteAllBytes(Path.Combine(build, "acme"), program);
        return NativeBuildCheck.Refusal(PluginBuildDigest.Files(build), "acme", runtimeIdentifier);
    }

    [Theory]
    [InlineData("linux-x64")]
    [InlineData("linux-arm64")]
    public void A_program_for_the_platform_that_links_the_host_library_is_accepted(string runtimeIdentifier)
    {
        Refusal(NativePrograms.ForPlugin(runtimeIdentifier), runtimeIdentifier).Should().BeNull();
        Refusal(NativePrograms.AtFixedAddress(runtimeIdentifier), runtimeIdentifier).Should().BeNull();
    }

    [Theory]
    [InlineData("linux-x64", "linux-arm64")]
    [InlineData("linux-arm64", "linux-x64")]
    public void A_program_for_the_other_platform_is_refused(string built, string declared) =>
        Refusal(NativePrograms.ForPlugin(built), declared).Should().Contain("another architecture").And.Contain(declared);

    [Fact]
    public void A_program_that_does_not_link_the_host_library_is_refused() =>
        Refusal(NativePrograms.WithoutHostLibrary("linux-x64")).Should().Contain("does not need libreeve.so.1");

    [Fact]
    public void A_program_for_another_c_library_is_refused() =>
        Refusal(NativePrograms.ForMusl("linux-x64")).Should().Contain("ld-musl").And.Contain("glibc");

    [Fact]
    public void A_static_program_and_a_library_are_refused()
    {
        Refusal(NativePrograms.Static("linux-x64")).Should().Contain("not a dynamically linked program");
        Refusal(NativePrograms.HostLibrary("linux-x64")).Should().Contain("not a dynamically linked program");
    }

    [Fact]
    public void A_script_is_refused() =>
        Refusal("#!/bin/sh\n"u8.ToArray()).Should().Contain("not an ELF program");

    [Theory]
    [InlineData(40)]
    [InlineData(100)]
    [InlineData(700)]
    public void A_truncated_program_is_refused(int length) =>
        Refusal(NativePrograms.ForPlugin("linux-x64")[..length]).Should().NotBeNull();

    [Fact]
    public void A_build_without_its_executable_is_refused() =>
        NativeBuildCheck.Refusal(PluginBuildDigest.Files(build), "acme", "linux-x64").Should().Contain("has no file 'acme'");

    [Theory]
    [InlineData("libreeve.so")]
    [InlineData("libreeve.so.1")]
    [InlineData("lib/libreeve.so.1.14.0")]
    public void A_copy_of_the_host_library_in_the_build_is_refused(string path)
    {
        Directory.CreateDirectory(Path.Combine(build, Path.GetDirectoryName(path)!));
        File.WriteAllBytes(Path.Combine(build, path), []);

        Refusal(NativePrograms.ForPlugin("linux-x64")).Should().Contain(path);
    }
}
