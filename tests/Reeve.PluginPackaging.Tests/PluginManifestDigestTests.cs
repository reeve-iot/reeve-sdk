using System.Text;
using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class PluginManifestDigestTests
{
    private static string Canonical(string json) => Encoding.UTF8.GetString(PluginManifestDigest.Canonicalize(json));

    [Fact]
    public void Members_are_ordered_by_UTF16_code_units_and_whitespace_is_dropped()
    {
        Canonical("""{ "b": 1, "a": [ true, null, "x" ], "￿": 2, "😀": 3 }""")
            .Should().Be("{\"a\":[true,null,\"x\"],\"b\":1,\"😀\":3,\"￿\":2}");
    }

    [Fact]
    public void Strings_are_escaped_as_RFC_8785_requires()
    {
        var input = "{\"s\":\"\\\"\\\\\\/\\b\\f\\n\\r\\t\\u0001\\u001f\\u007f\\u2028\\u00e9\"}";
        var expected = "{\"s\":\"\\\"\\\\/\\b\\f\\n\\r\\t\\u0001\\u001f" + "\u007f\u2028\u00e9" + "\"}";

        Canonical(input).Should().Be(expected);
    }

    [Fact]
    public void A_single_file_digest_drops_the_top_level_signature_and_declared_digest_only()
    {
        Canonical("""{"a":1,"signature":"s","manifestSha256":"d","n":{"signature":"kept","manifestSha256":"kept"}}""")
            .Should().Be("""{"a":1,"n":{"manifestSha256":"kept","signature":"kept"}}""");
    }

    [Fact]
    public void A_build_digest_keeps_the_top_level_and_only_its_own_build_entry_without_signature_and_declared_digest()
    {
        var text = Encoding.UTF8.GetString(PluginManifestDigest.Canonicalize(
            """{"v":1,"signature":"s","manifestSha256":"d","builds":[{"targetFramework":"net10.0","sha256":"x"},{"targetFramework":"net11.0","sha256":"y","minSdkVersion":"1.4.0","signature":"b","manifestSha256":"e"}]}""",
            "net11.0"));

        text.Should().Be("""{"builds":[{"minSdkVersion":"1.4.0","sha256":"y","targetFramework":"net11.0"}],"v":1}""");
    }

    [Fact]
    public void The_digest_of_a_build_ignores_the_other_builds_and_follows_its_own_entry()
    {
        const string One = """{"v":1,"builds":[{"targetFramework":"net11.0","sha256":"y","minSdkVersion":"1.4.0"}]}""";
        const string Two = """{"v":1,"builds":[{"targetFramework":"net11.0","sha256":"y","minSdkVersion":"1.4.0"},{"targetFramework":"net12.0","sha256":"z"}]}""";
        const string Lowered = """{"v":1,"builds":[{"targetFramework":"net11.0","sha256":"y","minSdkVersion":"1.0.0"}]}""";

        PluginManifestDigest.Compute(Two, "net11.0").Should().Be(PluginManifestDigest.Compute(One, "net11.0"));
        PluginManifestDigest.Compute(Lowered, "net11.0").Should().NotBe(PluginManifestDigest.Compute(One, "net11.0"));
    }

    [Fact]
    public void The_digest_of_a_build_covers_the_Python_the_plugin_needs()
    {
        static string Digest(string python) => PluginManifestDigest.Compute(
            $$"""{"python":{{python}},"builds":[{"runtimeIdentifier":"linux-x64","sha256":"y"}]}""", "linux-x64");

        Digest("""{"versions":["3.14","3.15"]}""").Should().NotBe(Digest("""{"versions":["3.14"]}"""));
        Digest("""{"minimum":"3.14"}""").Should().NotBe(Digest("""{"minimum":"3.15"}"""));
    }

    [Theory]
    [InlineData("""{"v":1}""", "net11.0")]
    [InlineData("""{"builds":[{"targetFramework":"net10.0"}]}""", "net11.0")]
    [InlineData("""{"builds":[{"targetFramework":"net11.0"},{"targetFramework":"net11.0"}]}""", "net11.0")]
    [InlineData("""{"builds":"x"}""", "net11.0")]
    public void A_build_digest_needs_exactly_one_build_with_that_target_framework(string text, string framework)
    {
        var act = () => PluginManifestDigest.Compute(text, framework);

        act.Should().Throw<PluginManifestDigestException>();
    }

    [Fact]
    public void A_duplicate_member_name_inside_a_removed_member_is_refused()
    {
        var act = () => PluginManifestDigest.Compute("""{"builds":[{"targetFramework":"net11.0","minSdkVersion":"1","minSdkVersion":"2"}]}""", "net11.0");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*'minSdkVersion'*twice*");
    }

    [Fact]
    public void A_duplicate_member_name_in_another_build_is_refused_when_digesting_one_build()
    {
        var act = () => PluginManifestDigest.Compute("""{"builds":[{"targetFramework":"net11.0"},{"targetFramework":"net12.0","a":1,"a":2}]}""", "net11.0");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*'a'*twice*");
    }

    [Fact]
    public void A_non_integer_number_is_refused_in_a_removed_member_too()
    {
        var act = () => PluginManifestDigest.Compute("""{"signature":1.5}""");

        act.Should().Throw<PluginManifestDigestException>();
    }

    [Fact]
    public void A_text_with_a_byte_order_mark_is_refused()
    {
        var act = () => PluginManifestDigest.Compute("\ufeff{}");

        act.Should().Throw<PluginManifestDigestException>();
    }

    [Fact]
    public void Escaped_and_literal_spellings_of_a_string_have_one_digest()
    {
        PluginManifestDigest.Compute("""{"a":"A\u00e9"}""").Should().Be(PluginManifestDigest.Compute("{\"a\":\"Aé\"}"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-7")]
    [InlineData("9007199254740991")]
    [InlineData("-9007199254740991")]
    public void An_integer_within_the_safe_range_is_kept(string number)
    {
        Canonical($$"""{"n":{{number}}}""").Should().Be($$"""{"n":{{number}}}""");
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1.0")]
    [InlineData("1e3")]
    [InlineData("-0")]
    [InlineData("9007199254740992")]
    [InlineData("-9007199254740992")]
    [InlineData("123456789012345678901234567890")]
    public void A_number_that_is_not_a_safe_integer_is_refused_with_what_to_change(string number)
    {
        var act = () => PluginManifestDigest.Compute($$"""{"timeout":{{number}}}""");

        act.Should().Throw<PluginManifestDigestException>().WithMessage($"*{number}*$.timeout*integer*string*");
    }

    [Fact]
    public void A_duplicate_member_name_is_refused_also_when_spelled_with_an_escape()
    {
        var act = () => PluginManifestDigest.Compute("""{"a":1,"\u0061":2}""");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*'a'*twice*");
    }

    [Fact]
    public void A_duplicate_member_name_is_refused()
    {
        var act = () => PluginManifestDigest.Compute("""{"a":1,"a":2}""");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*'a'*twice*");
    }

    [Fact]
    public void A_duplicate_member_name_in_a_nested_object_is_refused()
    {
        var act = () => PluginManifestDigest.Compute("""{"o":[{"a":1,"a":1}]}""");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*'a'*twice*$.o[0]*");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("{")]
    [InlineData("")]
    public void A_text_that_is_not_a_JSON_object_is_refused(string text)
    {
        var act = () => PluginManifestDigest.Compute(text);

        act.Should().Throw<PluginManifestDigestException>();
    }

    [Fact]
    public void An_unpaired_surrogate_is_refused()
    {
        var act = () => PluginManifestDigest.Compute("""{"a":"\ud800"}""");

        act.Should().Throw<PluginManifestDigestException>().WithMessage("*surrogate*");
    }

    [Fact]
    public void The_digest_is_64_lowercase_hex_characters()
    {
        PluginManifestDigest.Compute("{}").Should().MatchRegex("^[0-9a-f]{64}$");
    }
}
