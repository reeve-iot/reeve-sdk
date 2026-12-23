using System.Buffers.Binary;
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

    [Theory]
    [InlineData("linux-x64")]
    [InlineData("linux-arm64")]
    public void A_program_that_needs_a_newer_glibc_than_the_host_has_is_refused(string runtimeIdentifier)
    {
        Refusal(NativePrograms.ForGlibc(runtimeIdentifier, "2.99"), runtimeIdentifier)
            .Should().Contain("'acme'").And.Contain("glibc 2.99").And.Contain(NativeBuildCheck.HostGlibc);
        Refusal(NativePrograms.ForGlibc(runtimeIdentifier, NativeBuildCheck.HostGlibc), runtimeIdentifier).Should().BeNull();
        Refusal(NativePrograms.ForGlibc(runtimeIdentifier, "2.2.5"), runtimeIdentifier).Should().BeNull();
    }

    [Theory]
    [InlineData("3.0")]
    [InlineData("2.99999999999")]
    public void A_glibc_version_is_compared_as_a_number(string version) =>
        Refusal(NativePrograms.ForGlibc("linux-x64", version)).Should().Contain($"glibc {version}");

    [Fact]
    public void A_glibc_version_that_the_program_can_do_without_is_accepted()
    {
        const ushort Weak = 2;
        var program = NativePrograms.ForGlibc("linux-x64", "2.99");
        var needed = program.AsSpan().IndexOf(ElfHashOf("GLIBC_2.99"));
        BinaryPrimitives.WriteUInt16LittleEndian(program.AsSpan(needed + sizeof(uint)), Weak);

        Refusal(program).Should().BeNull();
    }

    [Fact]
    public void A_library_in_the_build_that_needs_a_newer_glibc_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(build, "lib"));
        var library = Path.Combine(build, "lib", "libextra.so");

        File.WriteAllBytes(library, NativePrograms.LibraryForGlibc("linux-x64", "2.99"));
        Refusal(NativePrograms.ForPlugin("linux-x64")).Should().Contain("'lib/libextra.so'").And.Contain("glibc 2.99");

        File.WriteAllBytes(library, NativePrograms.LibraryForGlibc("linux-x64", "2.17"));
        Refusal(NativePrograms.ForPlugin("linux-x64")).Should().BeNull();
    }

    [Fact]
    public void A_truncated_library_in_the_build_is_refused()
    {
        File.WriteAllBytes(Path.Combine(build, "libextra.so"), NativePrograms.LibraryForGlibc("linux-x64", "2.17")[..100]);

        Refusal(NativePrograms.ForPlugin("linux-x64")).Should().Contain("'libextra.so'").And.Contain("damaged");
    }

    [Fact]
    public async Task A_library_whose_version_records_overlap_is_refused_at_once()
    {
        File.WriteAllBytes(Path.Combine(build, "libextra.so"), WithOverlappingVersionRecords(8 << 20));

        var refusal = await Task.Run(() => Refusal(NativePrograms.ForPlugin("linux-x64"))).WaitAsync(TimeSpan.FromSeconds(10));

        refusal.Should().Contain("'libextra.so'").And.Contain("damaged");
    }

    private static byte[] WithOverlappingVersionRecords(int length)
    {
        const int Dynamic = 176, Records = 256;
        const ulong StringTable = 5, VersionTable = 0x6ffffffe, VersionTableCount = 0x6fffffff;
        var library = new byte[length];
        "\u007fELF\u0002\u0001"u8.CopyTo(library);
        BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(18), 62);
        BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(32), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(56), 2);
        WriteSegment(64, 1, 0, length);
        WriteSegment(120, 2, Dynamic, 48);
        WriteEntry(Dynamic, StringTable, 0);
        WriteEntry(Dynamic + 16, VersionTable, Records);
        WriteEntry(Dynamic + 32, VersionTableCount, uint.MaxValue);
        for (var at = Records; at + 16 <= length; at += 16)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(at + 2), ushort.MaxValue);
            BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(at + 4), 2);
            BinaryPrimitives.WriteUInt32LittleEndian(library.AsSpan(at + 8), 16);
            BinaryPrimitives.WriteUInt32LittleEndian(library.AsSpan(at + 12), 16);
        }
        return library;

        void WriteSegment(int at, uint type, ulong offset, int size)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(library.AsSpan(at), type);
            BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(at + 8), offset);
            BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(at + 16), offset);
            BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(at + 32), (ulong)size);
        }

        void WriteEntry(int at, ulong tag, ulong value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(at), tag);
            BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(at + 8), value);
        }
    }

    [Fact]
    public void A_library_for_another_architecture_is_refused_when_the_program_needs_it()
    {
        var foreign = NativePrograms.LibraryForGlibc("linux-arm64", "2.17");
        File.WriteAllBytes(Path.Combine(build, "libextra.so"), foreign);
        Refusal(NativePrograms.ForPlugin("linux-x64")).Should().BeNull();

        File.WriteAllBytes(Path.Combine(build, "libc.so.6"), foreign);
        Refusal(NativePrograms.ForGlibc("linux-x64", "2.17")).Should().Contain("'libc.so.6'").And.Contain("another architecture");
    }

    [Fact]
    public void Damaged_bytes_anywhere_in_a_program_never_escape_as_an_exception()
    {
        var program = NativePrograms.ForGlibc("linux-x64", "2.17");
        for (var at = 0; at < program.Length; at++)
        {
            var damaged = program.ToArray();
            damaged[at] ^= 0xff;
            var check = () => Refusal(damaged);
            check.Should().NotThrow($"byte {at} is damaged");
        }
    }

    private static byte[] ElfHashOf(string name)
    {
        var hash = 0u;
        foreach (var letter in name)
        {
            hash = (hash << 4) + letter;
            var high = hash & 0xf0000000;
            hash = (hash ^ (high >> 24)) & ~high;
        }
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, hash);
        return bytes;
    }
}
