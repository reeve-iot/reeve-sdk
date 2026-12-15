using System.Security.Cryptography;
using AwesomeAssertions;

namespace Reeve.Adapters.Protocol.Tests;

public sealed class AdapterSecretEncryptorTests
{
    private const string Bindkey = "00112233445566778899aabbccddeeff";

    [Theory]
    [InlineData(Bindkey)]
    [InlineData("")]
    [InlineData("zażółć gęślą jaźń 🔑")]
    public void An_adapter_opens_what_a_sender_seals_to_its_key(string secret)
    {
        var adapter = new AdapterSecretEncryptor();
        var sender = new AdapterSecretEncryptor(adapter.PublicKeyHex);

        var sealedSecret = sender.Encrypt(secret, adapter.PublicKeyHex);

        adapter.Decrypt(sealedSecret).Should().Be(secret);
    }

    [Fact]
    public void Sealing_the_same_secret_twice_gives_different_sealed_values()
    {
        var adapter = new AdapterSecretEncryptor();

        adapter.Encrypt(Bindkey, adapter.PublicKeyHex).Should().NotBe(adapter.Encrypt(Bindkey, adapter.PublicKeyHex));
    }

    [Fact]
    public void Every_adapter_gets_its_own_key_pair()
    {
        new AdapterSecretEncryptor().PublicKeyHex.Should().NotBe(new AdapterSecretEncryptor().PublicKeyHex);
    }

    [Fact]
    public void Another_adapter_cannot_open_a_secret_sealed_to_a_different_key()
    {
        var intended = new AdapterSecretEncryptor();
        var other = new AdapterSecretEncryptor();

        var sealedSecret = other.Encrypt(Bindkey, intended.PublicKeyHex);

        var open = () => other.Decrypt(sealedSecret);
        open.Should().Throw<CryptographicException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1125)]
    [InlineData(1140)]
    [InlineData(-1)]
    public void A_sealed_secret_altered_anywhere_is_refused(int byteIndex)
    {
        var adapter = new AdapterSecretEncryptor();
        var sealedBytes = Convert.FromHexString(adapter.Encrypt(Bindkey, adapter.PublicKeyHex));
        var index = byteIndex < 0 ? sealedBytes.Length + byteIndex : byteIndex;
        sealedBytes[index] ^= 0x01;

        var open = () => adapter.Decrypt(Convert.ToHexStringLower(sealedBytes));
        open.Should().Throw<CryptographicException>();
    }

    [Theory]
    [InlineData(100)]
    [InlineData(0)]
    public void A_sealed_secret_cut_short_is_refused_with_its_length(int keptBytes)
    {
        var adapter = new AdapterSecretEncryptor();
        var sealedSecret = adapter.Encrypt(Bindkey, adapter.PublicKeyHex);

        var open = () => adapter.Decrypt(sealedSecret[..(keptBytes * 2)]);
        open.Should().Throw<ArgumentException>().WithMessage($"*is {keptBytes} bytes*not sealed to this adapter's key*");
    }

    [Theory]
    [InlineData("not hex at all")]
    [InlineData("abc")]
    public void A_sealed_secret_that_is_not_hex_is_refused(string value)
    {
        var open = () => new AdapterSecretEncryptor().Decrypt(value);
        open.Should().Throw<ArgumentException>().WithMessage("*not hex*");
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(1215)]
    [InlineData(0)]
    public void A_public_key_of_another_size_is_refused(int keyBytes)
    {
        var key = Convert.ToHexStringLower(new byte[keyBytes]);

        var seal = () => new AdapterSecretEncryptor().Encrypt(Bindkey, key);
        var hold = () => new AdapterSecretEncryptor(key);

        seal.Should().Throw<ArgumentException>().WithMessage($"*is {keyBytes} bytes*X-Wing*X25519*");
        hold.Should().Throw<ArgumentException>().WithMessage($"*is {keyBytes} bytes*X-Wing*X25519*");
    }

    [Fact]
    public void A_public_key_that_is_not_hex_is_refused()
    {
        var key = new string('z', new AdapterSecretEncryptor().PublicKeyHex.Length);

        var seal = () => new AdapterSecretEncryptor().Encrypt(Bindkey, key);
        seal.Should().Throw<ArgumentException>().WithMessage("*not hex*");
    }

    [Fact]
    public void A_public_key_of_the_right_size_that_is_not_a_valid_key_fails_to_seal()
    {
        var key = Convert.ToHexStringLower(new byte[Convert.FromHexString(new AdapterSecretEncryptor().PublicKeyHex).Length]);

        var seal = () => new AdapterSecretEncryptor().Encrypt(Bindkey, key);
        seal.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void A_null_key_or_sealed_secret_is_refused()
    {
        var seal = () => new AdapterSecretEncryptor().Encrypt(Bindkey, null!);
        var hold = () => new AdapterSecretEncryptor(null!);
        var open = () => new AdapterSecretEncryptor().Decrypt(null!);

        seal.Should().Throw<ArgumentNullException>().WithParameterName("recipientPublicKeyHex");
        hold.Should().Throw<ArgumentNullException>().WithParameterName("publicKeyHex");
        open.Should().Throw<ArgumentNullException>().WithParameterName("ciphertextWithMetadataHex");
    }

    [Fact]
    public void An_instance_that_holds_only_a_public_key_cannot_open()
    {
        var adapter = new AdapterSecretEncryptor();
        var sender = new AdapterSecretEncryptor(adapter.PublicKeyHex);
        var sealedSecret = sender.Encrypt(Bindkey, adapter.PublicKeyHex);

        var open = () => sender.Decrypt(sealedSecret);
        open.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void An_adapter_built_against_sdk_1_8_opens_what_this_sdk_seals_to_its_key()
    {
        var oldAdapter = Sdk18AdapterSecretEncryptor.WithFreshKeyPair();
        var sender = new AdapterSecretEncryptor(oldAdapter.PublicKeyHex);

        var sealedSecret = sender.Encrypt(Bindkey, oldAdapter.PublicKeyHex);

        oldAdapter.Decrypt(sealedSecret).Should().Be(Bindkey);
    }

    [Fact]
    public void A_sender_on_sdk_1_8_refuses_the_key_of_an_adapter_built_against_this_sdk()
    {
        var adapter = new AdapterSecretEncryptor();
        var oldSender = Sdk18AdapterSecretEncryptor.WithFreshKeyPair();

        var seal = () => oldSender.Encrypt(Bindkey, adapter.PublicKeyHex);
        seal.Should().Throw<ArgumentException>().WithMessage("*public key size*");
    }

    [Fact]
    public void An_adapter_built_against_this_sdk_refuses_a_secret_an_sdk_1_8_sender_sealed_with_x25519()
    {
        var adapter = new AdapterSecretEncryptor();
        var oldAdapter = Sdk18AdapterSecretEncryptor.WithFreshKeyPair();
        var sealedWithX25519 = oldAdapter.Encrypt(Bindkey, oldAdapter.PublicKeyHex);

        var open = () => adapter.Decrypt(sealedWithX25519);
        open.Should().Throw<ArgumentException>().WithMessage("*not sealed to this adapter's key*");
    }
}
