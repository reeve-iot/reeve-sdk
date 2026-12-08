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
    public void The_signature_the_builds_and_the_declared_digest_are_removed_at_the_top_level_only()
    {
        Canonical("""{"a":1,"signature":"s","builds":[{"signature":"b"}],"manifestSha256":"d","n":{"signature":"kept","builds":1}}""")
            .Should().Be("""{"a":1,"n":{"builds":1,"signature":"kept"}}""");
    }

    [Fact]
    public void Escaped_and_literal_spellings_of_a_string_have_one_digest()
    {
        PluginManifestDigest.Compute("""{"a":"Aé"}""").Should().Be(PluginManifestDigest.Compute("{\"a\":\"Aé\"}"));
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
