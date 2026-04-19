using System;
using System.Collections.Generic;

namespace nbod3d.App.Core;

public sealed record BodySnapshot(
    Guid Id,
    String Name,
    String ColorHex,
    Double Mass,
    Double Radius,
    Vector3Ex Position,
    Vector3Ex Velocity,
    IReadOnlyList<Vector3Ex> Trail);

public sealed record LightSnapshot(
    Guid Id,
    String Name,
    String ColorHex,
    Double Radius,
    Vector3Ex Position,
    Int32 RayCount);

public sealed record SimulationSnapshot(
    Double TimeSeconds,
    Double SpaceCurvatureStrength,
    Double SpaceSofteningFactor,
    Double LightBendStrength,
    Double LightRayStepDistance,
    Int32 LightRayStepCount,
    Int32 StraightStepCount,
    Int32 FutureStepCount,
    Double PredictionTimeStep,
    IReadOnlyList<BodySnapshot> Bodies,
    IReadOnlyList<LightSnapshot> Lights);
