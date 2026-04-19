using System;

namespace nbod3d.App.Graphics;

public sealed class SceneRenderOptions
{
    public Boolean ShowGrid { get; init; }

    public Boolean ShowField { get; init; }

    public Boolean ShowTrails { get; init; }

    public Boolean ShowStraights { get; init; }

    public Boolean ShowFuture { get; init; }

    public Boolean ShowLights { get; init; }

    public Double FutureLookaheadFactor { get; init; } = 1.0;

    public Double TrailVisibilityFactor { get; init; } = 1.0;
}
