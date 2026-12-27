using System.Reflection;
using AwesomeAssertions;
using Reeve.Contracts;

namespace Reeve.Contracts.Tests;

public sealed class DeviceEventTypeTokensTests
{
    [Fact]
    public void All_lists_every_token_exactly_once()
    {
        var declared = typeof(DeviceEventTypeTokens)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!);

        DeviceEventTypeTokens.All.Should().BeEquivalentTo(declared).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void The_known_types_are_all_tokens_but_raw() =>
        DeviceEventTypeTokens.KnownTypes.Should().BeEquivalentTo(
            DeviceEventTypeTokens.All.Where(token => token != DeviceEventTypeTokens.Raw));
}
