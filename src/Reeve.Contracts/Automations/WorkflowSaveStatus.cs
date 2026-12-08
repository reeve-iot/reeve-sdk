using System.Text.Json.Serialization;

namespace Reeve.Contracts.Automations;

/// <summary>What a write did with the workflow text it was given, the same values on every door that saves one. Only
/// <see cref="DraftDoesNotCompile"/> carries diagnostics, and only it and <see cref="DraftCompiles"/> say a verdict was
/// reached.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkflowSaveStatus>))]
public enum WorkflowSaveStatus
{
    /// <summary>No text was written and no draft stands: the current version is the text sent. Nothing to publish.</summary>
    Unchanged,

    /// <summary>No text was written; the draft that stands was not compiled by this write.</summary>
    DraftUnchanged,

    /// <summary>The written version is the current one.</summary>
    Published,

    /// <summary>The written version is the draft and does not compile; the diagnostics say why.</summary>
    DraftDoesNotCompile,

    /// <summary>The written version is the draft, nobody asked to publish it, and it compiles.</summary>
    DraftCompiles,

    /// <summary>The written version is the draft, nobody asked to publish it, and this write reached no verdict on it:
    /// compiling it faulted, another write changed it first, or it was written inside a transaction the host commits.</summary>
    DraftNotJudged,

    /// <summary>The written version is the draft, a publish was asked, and it is still owed: the host commits first, or
    /// compiling or promoting it faulted. Nothing is known to be wrong with it; publish the draft later.</summary>
    PublishDeferred,
}
