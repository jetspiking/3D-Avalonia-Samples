using System;

namespace nbod3d.App.Core;

public sealed class SimulationSettings
{
    public Double SpaceCurvatureStrength { get; init; } = 180.0;

    public Double SpaceSofteningFactor { get; init; } = 0.22;

    public Int32 MaxTrailPoints { get; init; } = 2400;

    public Double MaxTimeStep { get; init; } = 0.008;

    public Double MinimumOrbitGapFactor { get; init; } = 1.0;

    public Double TracerCollisionMassLimit { get; init; } = 0.05;

    public Double TracerCollisionRadiusLimit { get; init; } = 1.2;

    public Double LightBendStrength { get; init; } = 1.75;

    public Double LightRayStepDistance { get; init; } = 16.0;

    public Int32 LightRayStepCount { get; init; } = 880;

    public Int32 StraightStepCount { get; init; } = 700;

    public Int32 FutureStepCount { get; init; } = 3200;

    public Double PredictionTimeStep { get; init; } = 0.008;
}
