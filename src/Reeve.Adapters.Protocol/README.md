# Reeve.Adapters.Protocol

Reeve.Adapters.Protocol is the wire protocol and the crypto primitives shared between a Reeve host and its adapter microservices.

Install it from NuGet:

```
dotnet add package Reeve.Adapters.Protocol
```

Adapter and sidecar plugins use it to talk to the host.

## When the server stops answering

`WorkloadSessionClient` gives one connect attempt up after 5 seconds (`WorkloadSessionOptions.ConnectTimeout`) and drops
a session whose server sends no frame for twice the negotiated heartbeat interval, at least 60 seconds. In both cases it
reconnects with its usual backoff. The first is reported to `IWorkloadSessionObserver.OnConnectFailed` and the second to
`OnSessionFaulted`, each with a `TimeoutException`, so log both.

## Sealed secrets

`AdapterSecretEncryptor` seals a secret, such as a device key, to one adapter process. The adapter creates a key pair at
start with `new AdapterSecretEncryptor()` and publishes `PublicKeyHex`. The plugin seals with `Encrypt(secret,
publicKeyHex)` and sends the result, and the adapter opens it with `Decrypt`. The key pair lives only in the adapter's
memory, so a restarted adapter publishes a new key and a secret sealed to the old one no longer opens.

The key pair is an X-Wing key pair, the hybrid post-quantum KEM that combines ML-KEM-768 with X25519. The public key is
1216 bytes (2432 hex characters). A sealed secret is the hex of the 1120-byte X-Wing ciphertext, a 12-byte nonce and the
ChaCha20-Poly1305 ciphertext of the UTF-8 secret with its 16-byte tag, so a 32-character secret seals to 2360 hex
characters.

An adapter built against Reeve SDK 1.8 or earlier publishes a 32-byte X25519 key. `Encrypt` seals to such a key in the
format that adapter reads, so a plugin keeps reaching it while the host provides a later SDK. The next major version of
the SDK removes that path. In the other direction a sender on SDK 1.8 or earlier refuses the X-Wing key of a newer
adapter with an `ArgumentException` about the key size, and the secret never reaches the adapter. The plugin seals with
the copy the host provides, and the plugin's floor follows only its `Reeve.PluginAbstractions` version, not the SDK its
adapter image is built against. Build the plugin and its adapter against the same SDK, so that a host older than the
adapter refuses the plugin at install; a host configured to warn instead of refuse still loads it, and its bindkeys then
fail to seal. `Encrypt` and the public-key constructor refuse a key of any other size, and `Decrypt` refuses a value
that is not hex or is too short to be an X-Wing sealed secret, each with an `ArgumentException` that says which; a null
value is refused with an `ArgumentNullException`. A key of the right size that is not a valid public key fails in
`Encrypt` with a `CryptographicException`, and so does opening a secret sealed to another key or altered on the way.

Documentation: https://github.com/reeve-iot/reeve/tree/main/docs

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
