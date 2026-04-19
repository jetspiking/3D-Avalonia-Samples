using System;

namespace nbod3d.App.Graphics;

public sealed class SceneCameraPreset
{
    public SceneCameraPreset(Double yaw, Double pitch, Double distanceFactor, Double minimumDistance)
    {
        Yaw = yaw;
        Pitch = pitch;
        DistanceFactor = distanceFactor;
        MinimumDistance = minimumDistance;
    }

    public Double Yaw { get; }

    public Double Pitch { get; }

    public Double DistanceFactor { get; }

    public Double MinimumDistance { get; }
}
