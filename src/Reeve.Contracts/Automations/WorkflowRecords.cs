using ReeveWorkflow.Abstractions;

namespace Reeve.Contracts.Automations;

/// <summary>A workflow to create.</summary>
public sealed record NewWorkflow
{
    /// <summary>The name of the workflow.</summary>
    public required string Name { get; init; }

    /// <summary>What the workflow does, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The workflow definition as JSON.</summary>
    public required string DefinitionJson { get; init; }

    /// <summary>The input parameter list as JSON, or null for none.</summary>
    public required string? InputParametersJson { get; init; }

    /// <summary>The output parameter list as JSON, or null for none.</summary>
    public required string? OutputParametersJson { get; init; }

    /// <summary>Metadata the host keeps with the workflow, or null.</summary>
    public IReadOnlyDictionary<string, string>? HostMetadata { get; init; }

    /// <summary>The execution timeout in seconds, or null for the default.</summary>
    public int? ExecutionTimeoutSeconds { get; init; }

    /// <summary>The retry policy as JSON, or null.</summary>
    public string? RetryPolicyJson { get; init; }

    /// <summary>The run mode name, or null for the default.</summary>
    public string? Mode { get; init; }

    /// <summary>The most runs that may be in flight, or null for the default.</summary>
    public int? MaxConcurrentRuns { get; init; }

    /// <summary>The most runs that may be queued, or null for the default.</summary>
    public int? MaxQueuedRuns { get; init; }

    /// <summary>What happens when the queue is full, or null for the default.</summary>
    public string? OverflowBehavior { get; init; }

    /// <summary>The checkpoint policy as JSON, or null.</summary>
    public string? CheckpointPolicyJson { get; init; }
}

/// <summary>A change to an existing workflow.</summary>
public sealed record WorkflowUpdate
{
    /// <summary>The name of the workflow.</summary>
    public required string Name { get; init; }

    /// <summary>What the workflow does, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The workflow definition as JSON.</summary>
    public required string DefinitionJson { get; init; }

    /// <summary>The input parameter list as JSON, or null for none.</summary>
    public required string? InputParametersJson { get; init; }

    /// <summary>The output parameter list as JSON, or null for none.</summary>
    public required string? OutputParametersJson { get; init; }

    /// <summary>Metadata the host keeps with the workflow, or null.</summary>
    public IReadOnlyDictionary<string, string>? HostMetadata { get; init; }

    /// <summary>The execution timeout in seconds, or null for the default.</summary>
    public int? ExecutionTimeoutSeconds { get; init; }

    /// <summary>The retry policy as JSON, or null.</summary>
    public string? RetryPolicyJson { get; init; }

    /// <summary>The message stored with the new version, or null.</summary>
    public string? ChangeMessage { get; init; }

    /// <summary>Whether the new version is published when it compiles.</summary>
    public bool AutoPublish { get; init; } = true;

    /// <summary>The run mode name, or null for the default.</summary>
    public string? Mode { get; init; }

    /// <summary>The most runs that may be in flight, or null for the default.</summary>
    public int? MaxConcurrentRuns { get; init; }

    /// <summary>The most runs that may be queued, or null for the default.</summary>
    public int? MaxQueuedRuns { get; init; }

    /// <summary>What happens when the queue is full, or null for the default.</summary>
    public string? OverflowBehavior { get; init; }

    /// <summary>The checkpoint policy as JSON, or null.</summary>
    public string? CheckpointPolicyJson { get; init; }

    /// <summary>The revision the caller read, or null to skip the concurrency check.</summary>
    public int? ExpectedRevision { get; init; }
}

/// <summary>The members every door that saves a workflow text answers with; <see cref="WorkflowSaveStatus"/> says which
/// of them mean something. <see cref="VersionId"/> is null exactly when no text was written.</summary>
public interface IWorkflowSaveResult
{
    /// <summary>What the write did.</summary>
    WorkflowSaveStatus Outcome { get; }

    /// <summary>The written version, or null when no text was written.</summary>
    Guid? VersionId { get; }

    /// <summary>The number of the written version, or null when no text was written.</summary>
    int? VersionNumber { get; }

    /// <summary>The compiler's findings; empty unless the draft does not compile.</summary>
    IReadOnlyList<WorkflowCompilationDiagnostic> Diagnostics { get; }

    /// <summary>True when the written version is the current one.</summary>
    bool VersionPublished { get; }

    /// <summary>True when a publish was asked and is still owed.</summary>
    bool PublishDeferred { get; }
}

/// <summary>What an update did. <see cref="Cascade"/> is null unless the update published: only a publish changes what
/// the automations run.</summary>
public sealed record WorkflowUpdateResult : IWorkflowSaveResult
{
    /// <summary>The workflow after the update.</summary>
    public required WorkflowResponse Workflow { get; init; }

    /// <summary>The automations the publish disabled, or null when the update did not publish.</summary>
    public required CascadeValidation? Cascade { get; init; }

    /// <inheritdoc />
    public required WorkflowSaveStatus Outcome { get; init; }

    /// <inheritdoc />
    public required Guid? VersionId { get; init; }

    /// <inheritdoc />
    public required int? VersionNumber { get; init; }

    /// <inheritdoc />
    public required IReadOnlyList<WorkflowCompilationDiagnostic> Diagnostics { get; init; }

    /// <inheritdoc />
    public bool VersionPublished => Outcome == WorkflowSaveStatus.Published;

    /// <inheritdoc />
    public bool PublishDeferred => Outcome == WorkflowSaveStatus.PublishDeferred;
}

/// <summary>What a create or an import did. Both ask to publish, so the outcome is Published, DraftDoesNotCompile, or
/// PublishDeferred inside a transaction the caller commits, which then publishes the draft.</summary>
public sealed record WorkflowCreateResult : IWorkflowSaveResult
{
    /// <summary>The workflow after the write.</summary>
    public required WorkflowResponse Workflow { get; init; }

    /// <inheritdoc />
    public required WorkflowSaveStatus Outcome { get; init; }

    /// <inheritdoc />
    public required Guid? VersionId { get; init; }

    /// <inheritdoc />
    public required int? VersionNumber { get; init; }

    /// <inheritdoc />
    public required IReadOnlyList<WorkflowCompilationDiagnostic> Diagnostics { get; init; }

    /// <summary>The secret entries an import left out of the stored version; empty for a create.</summary>
    public required IReadOnlyList<DroppedWorkflowSecret> DroppedSecrets { get; init; }

    /// <inheritdoc />
    public bool VersionPublished => Outcome == WorkflowSaveStatus.Published;

    /// <inheritdoc />
    public bool PublishDeferred => Outcome == WorkflowSaveStatus.PublishDeferred;
}

/// <summary>A secret entry an import left out instead of storing: the site and the reason, never the value.</summary>
public sealed record DroppedWorkflowSecret
{
    /// <summary>The canvas the entry was on; opaque, empty at the root.</summary>
    public required string CanvasPath { get; init; }

    /// <summary>The node the entry was on.</summary>
    public required string NodeId { get; init; }

    /// <summary>The input the entry was for.</summary>
    public required string Input { get; init; }

    /// <summary>The key of the entry.</summary>
    public required string Key { get; init; }

    /// <summary>The edge the entry was on, or null.</summary>
    public required string? EdgeId { get; init; }

    /// <summary>Why it was left out: <c>masked</c>, <c>foreign-protected</c>, <c>codec-missing</c>, or
    /// <c>protect-refused: ...</c> or <c>reference-refused: ...</c> with the cause.</summary>
    public required string Reason { get; init; }
}

/// <summary>One reason a workflow version does not compile. <see cref="CanvasPath"/> is empty on the root canvas and
/// names each sub-canvas below it as the node that owns it and the branch that names it there.</summary>
public sealed record WorkflowCompilationDiagnostic
{
    /// <summary>The id of the rule that was broken.</summary>
    public required string RuleId { get; init; }

    /// <summary>What is wrong.</summary>
    public required string Message { get; init; }

    /// <summary>The node it concerns, or null.</summary>
    public required string? NodeId { get; init; }

    /// <summary>The port it concerns, or null.</summary>
    public required string? PortName { get; init; }

    /// <summary>The sub-canvases between the root and the node.</summary>
    public required IReadOnlyList<WorkflowCanvasPathSegment> CanvasPath { get; init; }

    /// <summary>The block source it concerns, or null.</summary>
    public required string? BlockSource { get; init; }
}

/// <summary>One step of a canvas path: the node that owns a sub-canvas and the branch that names it there.</summary>
public sealed record WorkflowCanvasPathSegment
{
    /// <summary>The node that owns the sub-canvas.</summary>
    public required string NodeId { get; init; }

    /// <summary>The branch that names the sub-canvas.</summary>
    public required string BranchName { get; init; }
}

/// <summary>What a publish did to the automations that use the workflow.</summary>
public sealed record CascadeValidation
{
    /// <summary>Whether any automation failed validation.</summary>
    public required bool HasErrors { get; init; }

    /// <summary>The automations the publish disabled.</summary>
    public required IReadOnlyCollection<DisabledAutomation> DisabledAutomations { get; init; }
}

/// <summary>An automation a workflow publish disabled.</summary>
public sealed record DisabledAutomation
{
    /// <summary>The automation id.</summary>
    public required Guid AutomationId { get; init; }

    /// <summary>The name of the automation.</summary>
    public required string AutomationName { get; init; }

    /// <summary>Why it was disabled.</summary>
    public required string Reason { get; init; }
}

/// <summary>A workflow export to import, with the mappings from its references to this home.</summary>
public sealed record WorkflowImport
{
    /// <summary>The exported workflow.</summary>
    public required WorkflowExportDto Definition { get; init; }

    /// <summary>The name to import it under, or null to keep its own.</summary>
    public string? OverrideName { get; init; }

    /// <summary>The folder to import it into, or null.</summary>
    public Guid? FolderId { get; init; }

    /// <summary>Exported device ids to the ids of devices in this home, or null.</summary>
    public IReadOnlyDictionary<string, string>? DeviceIdMapping { get; init; }

    /// <summary>Exported room ids to the ids of rooms in this home, or null.</summary>
    public IReadOnlyDictionary<string, string>? RoomIdMapping { get; init; }
}

/// <summary>What an import would need before it runs.</summary>
public sealed record WorkflowImportRequirements
{
    /// <summary>Block types the import uses that this host lacks.</summary>
    public required IReadOnlyCollection<string> MissingBlockTypeIds { get; init; }

    /// <summary>Device ids the import references.</summary>
    public required IReadOnlyCollection<string> DeviceReferenceIds { get; init; }

    /// <summary>Room ids the import references.</summary>
    public required IReadOnlyCollection<string> RoomReferenceIds { get; init; }

    /// <summary>Workflow ids the import calls that this host lacks.</summary>
    public required IReadOnlyCollection<string> MissingWorkflowIds { get; init; }
}

/// <summary>A kind of trigger a workflow can be bound to.</summary>
public sealed record TriggerType
{
    /// <summary>The id of the trigger type.</summary>
    public required string TriggerTypeId { get; init; }

    /// <summary>The name of the trigger type.</summary>
    public required string DisplayName { get; init; }

    /// <summary>What the trigger type is.</summary>
    public required string Description { get; init; }

    /// <summary>The fields a trigger of this type is configured with.</summary>
    public required IReadOnlyCollection<TriggerConfigField> ConfigurationSchema { get; init; }
}

/// <summary>A field a trigger is configured with.</summary>
public sealed record TriggerConfigField
{
    /// <summary>The name of the field.</summary>
    public required string Name { get; init; }

    /// <summary>The label of the field.</summary>
    public required string Label { get; init; }

    /// <summary>The type of the field.</summary>
    public required string Type { get; init; }

    /// <summary>Whether the field must be set.</summary>
    public required bool Required { get; init; }

    /// <summary>Whether the field holds a secret.</summary>
    public required bool Sensitive { get; init; }

    /// <summary>The default value, or null.</summary>
    public required string? DefaultValue { get; init; }

    /// <summary>What the field is for, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The choices of a <c>Select</c> field; null for every other type.</summary>
    public required IReadOnlyCollection<TriggerConfigFieldOption>? Options { get; init; }
}

/// <summary>One choice of a select field.</summary>
public sealed record TriggerConfigFieldOption
{
    /// <summary>The value stored when the choice is picked.</summary>
    public required string Value { get; init; }

    /// <summary>The label of the choice.</summary>
    public required string Label { get; init; }
}

/// <summary>A node of the tree of names an expression can reach. <see cref="Children"/> is null or empty for a
/// leaf.</summary>
public sealed record ExpressionSchemaNode
{
    /// <summary>The name of the node.</summary>
    public required string Name { get; init; }

    /// <summary>The type of the value.</summary>
    public required string Type { get; init; }

    /// <summary>The names below this one, or null.</summary>
    public required IReadOnlyList<ExpressionSchemaNode>? Children { get; init; }

    /// <summary>A note about the node, or null.</summary>
    public required string? Description { get; init; }
}
