using System.Text.Json;
using Reeve.Contracts;
using Reeve.Contracts.Devices;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginAbstractions.Devices;

public interface IDeviceService
{
    Task<IReadOnlyCollection<DeviceSummary>> GetTypedDevicesAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<DeviceDetail> GetTypedDeviceAsync(Guid userId, Guid deviceId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<DeviceDetail>> GetTypedDevicesBulkAsync(Guid userId, IReadOnlyCollection<Guid> deviceIds, CancellationToken cancellationToken = default);

    Task<DeviceHistory> GetDeviceHistoryAsync(Guid userId, Guid deviceId, DeviceHistoryFilter query, CancellationToken cancellationToken = default);

    /// <summary>Validates a canonical command against the device's per-instance capability descriptor and
    /// the generated catalog, then dispatches to the active source's plugin via its typed overload. The plugin performs all vendor translation internally.</summary>
    Task<DeviceCommandResult> SendCanonicalCommandAsync(Guid userId, Guid deviceId, CanonicalDeviceCommandRequest request, CancellationToken cancellationToken = default, string? idempotencyKey = null);

    /// <summary>Widget/catalog-inferred command path: infers each value's kind from the generated catalog
    /// and dispatches through the same validated path as SendCanonicalCommandAsync. The only device-command surface a custom widget may reach — the raw-property escape hatch is off-limits to widgets.</summary>
    Task<DeviceCommandResult> SendCanonicalCommandFromValuesAsync(Guid userId, Guid deviceId, IReadOnlyDictionary<string, JsonElement> values, CancellationToken cancellationToken = default, string? idempotencyKey = null);

    /// <summary>The raw-property write path: forwards keys straight to the plugin with no canonical
    /// translation or coercion — the sanctioned escape hatch for unmapped vendor properties. Still enforces access and key validation, so arbitrary keys are rejected. Prefer SendCanonicalCommandAsync when catalog-mappable.</summary>
    Task<DeviceCommandResult> SetRawPropertiesAsync(Guid userId, Guid deviceId, IReadOnlyDictionary<string, JsonElement> properties, CancellationToken cancellationToken = default, string? idempotencyKey = null);
}
