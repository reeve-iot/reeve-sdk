using System.Text.Json;
using Reeve.PluginAbstractions.ObjectStorage;

namespace Reeve.PluginNative;

/// <summary>The configuration of an instance.</summary>
/// <param name="Config">The values by field name.</param>
public sealed record SettingsConfigGetResponse(IReadOnlyDictionary<string, string> Config);

/// <summary>Saves the configuration of an instance.</summary>
/// <param name="InstanceId">The instance.</param>
/// <param name="Config">The values by field name.</param>
/// <param name="SensitiveFieldNames">The fields that are stored encrypted.</param>
/// <param name="UpdatedAtUtc">When it changed; now when left out.</param>
public sealed record SettingsConfigSaveRequest(
    Guid InstanceId,
    IReadOnlyDictionary<string, string> Config,
    IReadOnlyList<string>? SensitiveFieldNames = null,
    DateTimeOffset? UpdatedAtUtc = null);

/// <summary>Names a setting.</summary>
/// <param name="IntegrationKey">Whose settings: the id of the plugin type, or the id of one of its instances as 32 digits without
/// hyphens.</param>
/// <param name="SettingKey">The setting in the group.</param>
public sealed record SettingsValueGetRequest(string IntegrationKey, string SettingKey);

/// <summary>A setting.</summary>
/// <param name="Value">The value; left out when there is none.</param>
public sealed record SettingsValueGetResponse(JsonElement? Value = null);

/// <summary>Saves a setting.</summary>
/// <param name="IntegrationKey">Whose settings: the id of the plugin type, or the id of one of its instances as 32 digits without
/// hyphens.</param>
/// <param name="SettingKey">The setting in the group.</param>
/// <param name="Value">The value.</param>
/// <param name="UpdatedAtUtc">When it changed; now when left out.</param>
public sealed record SettingsValueSaveRequest(
    string IntegrationKey, string SettingKey, JsonElement Value, DateTimeOffset? UpdatedAtUtc = null);

/// <summary>Names an entry of the cache or an object of the storage.</summary>
/// <param name="Key">The key.</param>
public sealed record KeyRequest(string Key);

/// <summary>A cached value.</summary>
/// <param name="Value">The value; left out when there is none.</param>
public sealed record CacheValueResponse(string? Value = null);

/// <summary>Caches a value.</summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
/// <param name="TtlMs">How long to keep it, in milliseconds: 30 days when left out, and never longer.</param>
public sealed record CacheSetRequest(string Key, string Value, long? TtlMs = null);

/// <summary>Whether the value was cached.</summary>
/// <param name="Set">Whether it was; no when the key had a value.</param>
public sealed record CacheTrySetResponse(bool Set);

/// <summary>Whether an object exists.</summary>
/// <param name="Exists">Whether it does.</param>
public sealed record StorageExistsResponse(bool Exists);

/// <summary>Size and times of an object.</summary>
/// <param name="Metadata">What is known; left out when there is no such object.</param>
public sealed record StorageMetadataResponse(ObjectMetadata? Metadata = null);

/// <summary>Whether an object was deleted.</summary>
/// <param name="Deleted">Whether it was; no when there was none.</param>
public sealed record StorageDeleteResponse(bool Deleted);

/// <summary>The limits of the storage.</summary>
/// <param name="MaxObjectSizeBytes">The largest object.</param>
/// <param name="ChunkSizeBytes">The most bytes that <c>storage.put</c> and <c>storage.write.chunk</c> take at once.</param>
public sealed record StorageLimitsResponse(long MaxObjectSizeBytes, int ChunkSizeBytes);

/// <summary>Stores a small object.</summary>
/// <param name="Key">The key.</param>
/// <param name="Data">The bytes.</param>
/// <param name="Sensitive">Whether to store them encrypted.</param>
public sealed record StoragePutRequest(string Key, byte[] Data, bool Sensitive = false);

/// <summary>Names an open read, write or list.</summary>
/// <param name="HandleId">The handle that opening it gave. It closes after two minutes without use. One that a workflow block, a call
/// without an instance or the submit of an action or a repair flow opened closes with the reply to that call, any other with the
/// instance.</param>
public sealed record StorageHandleRequest(Guid HandleId);

/// <summary>The first chunk of an object.</summary>
/// <param name="Found">Whether there is such an object.</param>
/// <param name="Data">The first bytes; empty when there is none.</param>
/// <param name="End">Whether these are all.</param>
/// <param name="HandleId">The handle for the next chunks, unless <paramref name="End"/>.</param>
/// <param name="Length">The size of the object, when known.</param>
public sealed record StorageReadOpenResponse(bool Found, byte[] Data, bool End, Guid? HandleId = null, long? Length = null);

/// <summary>A chunk of an object.</summary>
/// <param name="Data">The bytes.</param>
/// <param name="End">Whether these are the last; the handle is then closed.</param>
public sealed record StorageChunkResponse(byte[] Data, bool End);

/// <summary>Starts writing an object in chunks.</summary>
/// <param name="Key">The key.</param>
/// <param name="SizeHint">The size of the object, when known.</param>
/// <param name="Sensitive">Whether to store it encrypted.</param>
public sealed record StorageWriteOpenRequest(string Key, long? SizeHint = null, bool Sensitive = false);

/// <summary>An open write.</summary>
/// <param name="HandleId">The handle for the chunks.</param>
public sealed record StorageWriteOpenResponse(Guid HandleId);

/// <summary>The next bytes of an object.</summary>
/// <param name="HandleId">The handle of the write.</param>
/// <param name="Data">The bytes.</param>
public sealed record StorageWriteChunkRequest(Guid HandleId, byte[] Data);

/// <summary>Starts listing keys.</summary>
/// <param name="KeyPrefix">What the keys begin with; all keys when left out.</param>
public sealed record StorageListOpenRequest(string? KeyPrefix = null);

/// <summary>A page of keys.</summary>
/// <param name="Keys">The keys.</param>
/// <param name="End">Whether these are the last; the handle is then closed.</param>
/// <param name="HandleId">The handle for the next page, unless <paramref name="End"/>.</param>
public sealed record StorageListResponse(IReadOnlyList<string> Keys, bool End, Guid? HandleId = null);

/// <summary>Bytes to encrypt or decrypt.</summary>
/// <param name="Data">The bytes.</param>
public sealed record DataRequest(byte[] Data);

/// <summary>Bytes that were encrypted or decrypted.</summary>
/// <param name="Data">The bytes.</param>
public sealed record DataResponse(byte[] Data);
