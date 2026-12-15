using System.Reflection;
using System.Runtime.Loader;

namespace Reeve.Adapters.Protocol.Tests;

internal sealed class Sdk18AdapterSecretEncryptor : IAdapterSecretEncryptor
{
    private static readonly Lazy<Type> EncryptorType = new(LoadEncryptorType);

    private readonly object _instance;

    private Sdk18AdapterSecretEncryptor(object instance) => _instance = instance;

    public static Sdk18AdapterSecretEncryptor WithFreshKeyPair() => new(Activator.CreateInstance(EncryptorType.Value)!);

    public string PublicKeyHex => (string)EncryptorType.Value.GetProperty(nameof(PublicKeyHex))!.GetValue(_instance)!;

    public string Encrypt(string plaintext, string recipientPublicKeyHex) => Call(nameof(Encrypt), plaintext, recipientPublicKeyHex);

    public string Decrypt(string ciphertextWithMetadataHex) => Call(nameof(Decrypt), ciphertextWithMetadataHex);

    private string Call(string method, params object[] arguments) =>
        (string)EncryptorType.Value.GetMethod(method)!.Invoke(_instance, BindingFlags.DoNotWrapExceptions, null, arguments, null)!;

    private static Type LoadEncryptorType()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sdk-1.8.0", "Reeve.Adapters.Protocol.dll");
        var assembly = new AssemblyLoadContext("reeve-sdk-1.8.0").LoadFromAssemblyPath(path);
        var type = assembly.GetType("Reeve.Adapters.Protocol.AdapterSecretEncryptor", throwOnError: true)!;
        if (type == typeof(AdapterSecretEncryptor))
            throw new InvalidOperationException("The SDK 1.8.0 encryptor loaded as this build's type.");
        return type;
    }
}
