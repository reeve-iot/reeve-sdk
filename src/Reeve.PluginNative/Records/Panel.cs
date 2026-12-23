using System.Text.Json;
using Reeve.PluginAbstractions;
using Reeve.PluginAbstractions.Diagnostics;
using Reeve.PluginAbstractions.Discovery;
using Reeve.PluginAbstractions.Navigation;
using Reeve.PluginAbstractions.Onboarding;
using Reeve.PluginAbstractions.Views;

namespace Reeve.PluginNative;

/// <summary>What the panel shows of an instance.</summary>
public sealed record MenuGetResponse
{
    /// <summary>The views that <c>view.build</c> builds.</summary>
    public IReadOnlyList<PluginViewDescriptor>? Views { get; init; }

    /// <summary>The entries in the navigation.</summary>
    public IReadOnlyList<PluginNavEntryDescriptor>? Navigation { get; init; }

    /// <summary>The actions that <c>action_flow.start</c> starts.</summary>
    public IReadOnlyList<MenuAction>? Actions { get; init; }
}

/// <summary>An action of an instance.</summary>
/// <param name="ActionId">Its id.</param>
/// <param name="Label">What people read.</param>
/// <param name="RequiredClientCapability">What the app must be able to do to offer it.</param>
public sealed record MenuAction(string ActionId, string Label, string? RequiredClientCapability = null);

/// <summary>Asks for the content of a view.</summary>
/// <param name="ViewId">Which view, as <c>menu.get</c> named it.</param>
public sealed record ViewBuildRequest(string ViewId);

/// <summary>The content of a view.</summary>
/// <param name="Content">The content; left out when there is no such view.</param>
public sealed record ViewBuildResponse(PluginViewContent? Content = null);

/// <summary>Values for a diagnostics download.</summary>
/// <param name="Values">The values by name; leave secrets out.</param>
public sealed record DiagnosticsCollectResponse(IReadOnlyDictionary<string, JsonElement> Values);

/// <summary>The diagnostics view.</summary>
/// <param name="View">The view; left out when there is nothing to show.</param>
public sealed record DiagnosticsViewResponse(DiagnosticsViewDescriptor? View = null);

/// <summary>A notification.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Message">Its text.</param>
/// <param name="Level">How urgent it is.</param>
/// <param name="UserId">Whom it is for. When left out no user is named: a channel that needs one, such as a push to a phone,
/// does not apply, and <c>script.notify</c> takes the owner of the workflow.</param>
public sealed record NotificationRequest(string Title, string Message, string? Level = null, Guid? UserId = null);

/// <summary>How each channel did.</summary>
/// <param name="Channels">The channels.</param>
public sealed record NotificationTestResponse(IReadOnlyList<NotificationChannelResult> Channels);

/// <summary>Devices that could be added.</summary>
/// <param name="Candidates">What was found.</param>
public sealed record DiscoveryScanResponse(IReadOnlyList<DiscoveredCandidate> Candidates);

/// <summary>A device that an app brought into the network.</summary>
/// <param name="Result">What the app knows about it.</param>
/// <param name="Context">What <c>onboarding.context</c> gave the app.</param>
public sealed record OnboardingCompleteRequest(OnboardingResult Result, OnboardingContext Context);
