namespace Reeve.PluginDev.Preflight;

public sealed record PreflightManifest(
    string PluginTypeId,
    IReadOnlyCollection<string> Capabilities,
    Reeve.PluginPackaging.SemVer? SdkFloor);

public abstract record PreflightValidationResult
{
    private PreflightValidationResult() { }

    public sealed record Success : PreflightValidationResult
    {
        public static readonly Success Instance = new();
    }

    public sealed record Failure(PreflightValidationFailure Reason) : PreflightValidationResult;
}

public sealed record PreflightValidationFailure(string Code, IReadOnlyList<string> Details)
{
    public static class Codes
    {
        public const string FactoryMissing = "preflight_factory_missing";

        public const string FactoryDuplicate = "preflight_factory_duplicate";

        public const string TypeMismatch = "preflight_type_mismatch";

        public const string CapabilityMismatch = "preflight_capability_mismatch";

        public const string DepsUnreadable = "preflight_deps_unreadable";

        public const string SdkVersionInvalid = "preflight_sdk_version_invalid";

        public const string AssemblyUnreadable = "preflight_assembly_unreadable";

        public const string AssemblyMissing = "preflight_assembly_missing";

        public const string HostTypeMissing = "preflight_host_type_missing";

        public const string NativeBuildInvalid = "preflight_native_build_invalid";

        public const string PaddedTypeId = "preflight_padded_plugin_type_id";

        public const string UnroutableTypeId = "preflight_unroutable_plugin_type_id";

        public const string ReservedStorageNamespace = "preflight_reserved_storage_namespace";
    }
}
