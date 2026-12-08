using Reeve.Contracts;
using Reeve.Contracts.Scenes;

namespace Reeve.PluginAbstractions.Automations;

public interface ISceneService
{
    Task<IReadOnlyCollection<SceneSummary>> GetScenesAsync(CancellationToken cancellationToken = default);

    Task ActivateSceneAsync(Guid sceneId, CancellationToken cancellationToken = default);
}
