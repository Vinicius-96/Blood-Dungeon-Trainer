using Trainer.Core.GameDetection;
using Trainer.Core.ProcessManagement;

namespace Trainer.Core.Compatibility;

/// <summary>A game build that was analysed. Anything else is treated as unknown.</summary>
public sealed record GameBuild(Version PackageVersion, ImageIdentity Image, DateTime AnalysedOn);

public sealed class CompatibilityCatalog(IEnumerable<GameBuild> builds)
{
    private readonly GameBuild[] _builds = [.. builds];
    public IReadOnlyList<GameBuild> Builds => _builds;

    public bool KnowsVersion(Version version) => _builds.Any(b => b.PackageVersion == version);

    public GameBuild? Match(DetectedGame game, ImageIdentity image) =>
        _builds.FirstOrDefault(b => b.PackageVersion == game.PackageVersion && b.Image == image);
}
