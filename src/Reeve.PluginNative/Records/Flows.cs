using System.Text.Json;
using Reeve.PluginAbstractions.Configuration;

namespace Reeve.PluginNative;

/// <summary>The answers to a step of the config flow.</summary>
/// <param name="FlowId">The flow; its steps share it.</param>
/// <param name="UserId">Who goes through it.</param>
/// <param name="StepId">The step that was answered.</param>
/// <param name="Answers">The answers by field name.</param>
/// <param name="PriorStepAnswers">The answers to the steps before, by step and field name. When an existing instance is
/// configured again, its configuration is there under the step <c>__options_flow_prior__</c>, with <c>***REDACTED***</c> for each
/// secret; a field that the flow finishes with that text keeps its value.</param>
public sealed record ConfigFlowSubmitRequest(
    string FlowId,
    Guid UserId,
    string StepId,
    IReadOnlyDictionary<string, JsonElement> Answers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, JsonElement>> PriorStepAnswers)
{
    /// <summary>The tokens, after a step of the mode <see cref="ConfigFlowStepMode.OAuth2"/>.</summary>
    public OAuthCallbackResult? OAuth { get; init; }

    /// <summary>The id the new instance will have, when it is known already.</summary>
    public Guid? PendingPluginInstanceId { get; init; }
}

/// <summary>A config flow ended without a result.</summary>
/// <param name="FlowId">The flow.</param>
/// <param name="Reason">Why it ended.</param>
public sealed record ConfigFlowEndedRequest(string FlowId, ConfigFlowEndReason Reason);

/// <summary>What follows the answers to a step.</summary>
public enum FlowResultKind
{
    /// <summary>Another step, in <see cref="FlowSubmitResponse.Step"/>.</summary>
    Next,

    /// <summary>The flow is done; a config flow gives the configuration in <see cref="FlowSubmitResponse.FinalConfig"/>.</summary>
    Finish,

    /// <summary>The answers are wrong and the same step comes again; <see cref="FlowSubmitResponse.Message"/> says why.</summary>
    Retry,

    /// <summary>The flow failed; <see cref="FlowSubmitResponse.Message"/> says why.</summary>
    Error,

    /// <summary>Nothing yet; the step <see cref="FlowSubmitResponse.StepId"/> is asked again after
    /// <see cref="FlowSubmitResponse.IntervalMs"/>.</summary>
    Poll,
}

/// <summary>What follows the answers to a step.</summary>
/// <param name="Kind">Which of the members count.</param>
public sealed record FlowSubmitResponse(FlowResultKind Kind)
{
    /// <summary>The next step, for <see cref="FlowResultKind.Next"/>.</summary>
    public ConfigFlowStep? Step { get; init; }

    /// <summary>The configuration, for <see cref="FlowResultKind.Finish"/>.</summary>
    public IReadOnlyDictionary<string, JsonElement>? FinalConfig { get; init; }

    /// <summary>What people read, for <see cref="FlowResultKind.Retry"/> and <see cref="FlowResultKind.Error"/>.</summary>
    public string? Message { get; init; }

    /// <summary>The step to ask again, for <see cref="FlowResultKind.Poll"/>.</summary>
    public string? StepId { get; init; }

    /// <summary>When to ask it, in milliseconds, for <see cref="FlowResultKind.Poll"/>.</summary>
    public int? IntervalMs { get; init; }
}

/// <summary>Starts a repair flow.</summary>
/// <param name="RepairFlowId">Which repair flow of the plugin.</param>
public sealed record RepairFlowStartRequest(string RepairFlowId);

/// <summary>The answers to a step of a repair flow.</summary>
/// <param name="RepairFlowId">Which repair flow of the plugin.</param>
/// <param name="FlowId">The flow; its steps share it.</param>
/// <param name="UserId">Who goes through it.</param>
/// <param name="PluginInstanceId">The instance that is repaired.</param>
/// <param name="IssueId">The problem that is repaired.</param>
/// <param name="StepId">The step that was answered.</param>
/// <param name="Answers">The answers by field name.</param>
/// <param name="PriorStepAnswers">The answers to the steps before, by step and field name.</param>
public sealed record RepairFlowSubmitRequest(
    string RepairFlowId,
    string FlowId,
    Guid UserId,
    Guid PluginInstanceId,
    Guid IssueId,
    string StepId,
    IReadOnlyDictionary<string, JsonElement> Answers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, JsonElement>> PriorStepAnswers);

/// <summary>Starts an action of the instance.</summary>
/// <param name="ActionId">Which action, as <c>menu.get</c> named it.</param>
public sealed record ActionFlowStartRequest(string ActionId);

/// <summary>The answers to a step of an action.</summary>
/// <param name="ActionId">Which action, as <c>menu.get</c> named it.</param>
/// <param name="FlowId">The flow; its steps share it.</param>
/// <param name="UserId">Who goes through it.</param>
/// <param name="StepId">The step that was answered.</param>
/// <param name="Answers">The answers by field name.</param>
/// <param name="PriorStepAnswers">The answers to the steps before, by step and field name.</param>
public sealed record ActionFlowSubmitRequest(
    string ActionId,
    string FlowId,
    Guid UserId,
    string StepId,
    IReadOnlyDictionary<string, JsonElement> Answers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, JsonElement>> PriorStepAnswers);

/// <summary>An action ended without a result.</summary>
/// <param name="ActionId">Which action, as <c>menu.get</c> named it.</param>
/// <param name="FlowId">The flow.</param>
/// <param name="Reason">Why it ended.</param>
public sealed record ActionFlowEndedRequest(string ActionId, string FlowId, ConfigFlowEndReason Reason);
