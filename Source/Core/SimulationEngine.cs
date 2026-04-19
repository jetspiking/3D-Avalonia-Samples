using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace nbod3d.App.Core;

public sealed class SimulationEngine
{
    private readonly List<SimulatedBody> _bodies = new List<SimulatedBody>();
    private readonly List<SimulatedLight> _lights = new List<SimulatedLight>();
    private Vector3Ex[] _currentPositions = Array.Empty<Vector3Ex>();
    private Vector3Ex[] _currentVelocities = Array.Empty<Vector3Ex>();
    private Vector3Ex[] _currentAccelerations = Array.Empty<Vector3Ex>();
    private Vector3Ex[] _nextPositions = Array.Empty<Vector3Ex>();
    private Vector3Ex[] _nextAccelerations = Array.Empty<Vector3Ex>();

    public SimulationEngine(SimulationSettings? settings = null)
    {
        Settings = settings ?? new SimulationSettings();
    }

    public SimulationSettings Settings { get; }

    public Double TimeSeconds { get; private set; }

    public void LoadBodies(IEnumerable<BodyDefinition> bodies)
    {
        _bodies.Clear();
        TimeSeconds = 0.0;
        foreach (BodyDefinition definition in bodies)
        {
            _bodies.Add(new SimulatedBody(definition.Clone()));
        }
    }

    public void LoadLights(IEnumerable<LightDefinition> lights)
    {
        _lights.Clear();
        foreach (LightDefinition definition in lights)
        {
            _lights.Add(new SimulatedLight(definition.Clone()));
        }
    }

    public Guid AddBody(BodyDefinition definition)
    {
        BodyDefinition clone = definition.Clone();
        clone.Id = clone.Id == Guid.Empty ? Guid.NewGuid() : clone.Id;
        _bodies.Add(new SimulatedBody(clone));
        return clone.Id;
    }

    public Guid AddLight(LightDefinition definition)
    {
        LightDefinition clone = definition.Clone();
        clone.Id = clone.Id == Guid.Empty ? Guid.NewGuid() : clone.Id;
        _lights.Add(new SimulatedLight(clone));
        return clone.Id;
    }

    public Boolean UpdateBody(BodyDefinition definition)
    {
        for (Int32 index = 0; index < _bodies.Count; index++)
        {
            if (_bodies[index].Id != definition.Id)
            {
                continue;
            }

            _bodies[index].ApplyDefinition(definition.Clone(), false);
            return true;
        }

        return false;
    }

    public Boolean UpdateLight(LightDefinition definition)
    {
        for (Int32 index = 0; index < _lights.Count; index++)
        {
            if (_lights[index].Id != definition.Id)
            {
                continue;
            }

            _lights[index].ApplyDefinition(definition.Clone());
            return true;
        }

        return false;
    }

    public Boolean RemoveBody(Guid id)
    {
        return _bodies.RemoveAll(body => body.Id == id) > 0;
    }

    public Boolean RemoveLight(Guid id)
    {
        return _lights.RemoveAll(light => light.Id == id) > 0;
    }

    public void Clear()
    {
        _bodies.Clear();
        _lights.Clear();
        TimeSeconds = 0.0;
    }

    public void Step(Double deltaTime)
    {
        if (_bodies.Count == 0)
        {
            return;
        }

        Double remainingTime = Math.Max(deltaTime, 0.0);
        Int32 stepCount = 0;
        while (remainingTime > 0.0000001 && stepCount < 4096)
        {
            Double dt = Math.Min(Math.Max(remainingTime, 0.0005), Settings.MaxTimeStep);
            StepSlice(dt);
            remainingTime -= dt;
            stepCount++;
        }
    }

    public SimulationSnapshot GetSnapshot()
    {
        BodySnapshot[] bodies = new BodySnapshot[_bodies.Count];
        for (Int32 index = 0; index < _bodies.Count; index++)
        {
            SimulatedBody body = _bodies[index];
            bodies[index] = new BodySnapshot(
                body.Id,
                body.Name,
                body.ColorHex,
                body.Mass,
                body.Radius,
                body.Position,
                body.Velocity,
                body.SnapshotTrail());
        }

        LightSnapshot[] lights = new LightSnapshot[_lights.Count];
        for (Int32 index = 0; index < _lights.Count; index++)
        {
            SimulatedLight light = _lights[index];
            lights[index] = new LightSnapshot(
                light.Id,
                light.Name,
                light.ColorHex,
                light.Radius,
                light.Position,
                light.RayCount);
        }

        return new SimulationSnapshot(
            TimeSeconds,
            Settings.SpaceCurvatureStrength,
            Settings.SpaceSofteningFactor,
            Settings.LightBendStrength,
            Settings.LightRayStepDistance,
            Settings.LightRayStepCount,
            Settings.StraightStepCount,
            Settings.FutureStepCount,
            Settings.PredictionTimeStep,
            bodies,
            lights);
    }

    public static BodyDefinition CreateBody(String name, String colorHex, Double mass, Double radius, Vector3Ex position, Vector3Ex velocity)
    {
        BodyDefinition definition = new BodyDefinition();
        definition.Name = name;
        definition.ColorHex = colorHex;
        definition.Mass = mass;
        definition.Radius = radius;
        definition.Position = position;
        definition.Velocity = velocity;
        return definition;
    }

    public static LightDefinition CreateLight(String name, String colorHex, Double radius, Vector3Ex position, Int32 rayCount)
    {
        LightDefinition definition = new LightDefinition();
        definition.Name = name;
        definition.ColorHex = colorHex;
        definition.Radius = radius;
        definition.Position = position;
        definition.RayCount = rayCount;
        return definition;
    }

    private void CalculateAccelerations(IReadOnlyList<Vector3Ex> positions, Vector3Ex[] accelerations)
    {
        Parallel.For(0, _bodies.Count, (Int32 index) =>
        {
            accelerations[index] = CalculateAccelerationAt(index, positions[index], positions);
        });
    }

    private Vector3Ex CalculateAccelerationAt(Int32 bodyIndex, Vector3Ex samplePosition, IReadOnlyList<Vector3Ex> positions)
    {
        Vector3Ex acceleration = Vector3Ex.Zero;
        for (Int32 otherIndex = 0; otherIndex < _bodies.Count; otherIndex++)
        {
            if (otherIndex == bodyIndex)
            {
                continue;
            }

            SimulatedBody otherBody = _bodies[otherIndex];
            Vector3Ex delta = positions[otherIndex] - samplePosition;
            acceleration += CalculateSpaceGradientContribution(otherBody.Mass, otherBody.Radius, delta);
        }

        return acceleration;
    }

    private Vector3Ex CalculateSpaceGradientContribution(Double mass, Double radius, Vector3Ex delta)
    {
        Double softenedDistanceSquared = CalculateSoftenedDistanceSquared(radius, delta.LengthSquared);
        Double softenedDistanceCubed = softenedDistanceSquared * Math.Sqrt(softenedDistanceSquared);
        if (softenedDistanceCubed < 1e-12)
        {
            return Vector3Ex.Zero;
        }

        Double strength = (Settings.SpaceCurvatureStrength * mass) / softenedDistanceCubed;
        return delta * strength;
    }

    private Double CalculateSoftenedDistanceSquared(Double radius, Double distanceSquared)
    {
        Double softeningDistance = Math.Max(radius * Settings.SpaceSofteningFactor, 0.6);
        return distanceSquared + (softeningDistance * softeningDistance);
    }

    private void StepSlice(Double dt)
    {
        ResolveCollisions();
        EnsureBodyBuffers(_bodies.Count);
        for (Int32 index = 0; index < _bodies.Count; index++)
        {
            _currentPositions[index] = _bodies[index].Position;
            _currentVelocities[index] = _bodies[index].Velocity;
        }

        CalculateAccelerations(_currentPositions, _currentAccelerations);

        for (Int32 index = 0; index < _bodies.Count; index++)
        {
            _nextPositions[index] = _currentPositions[index] + (_currentVelocities[index] * dt) + (_currentAccelerations[index] * (0.5 * dt * dt));
        }

        CalculateAccelerations(_nextPositions, _nextAccelerations);

        for (Int32 index = 0; index < _bodies.Count; index++)
        {
            SimulatedBody body = _bodies[index];
            body.Position = _nextPositions[index];
            body.Velocity = _currentVelocities[index] + ((_currentAccelerations[index] + _nextAccelerations[index]) * (0.5 * dt));
            body.AppendTrail(Settings.MaxTrailPoints);
        }

        ResolveCollisions();
        TimeSeconds += dt;
    }

    private void ResolveCollisions()
    {
        Boolean merged = true;
        while (merged)
        {
            merged = false;
            for (Int32 leftIndex = 0; leftIndex < _bodies.Count - 1; leftIndex++)
            {
                for (Int32 rightIndex = leftIndex + 1; rightIndex < _bodies.Count; rightIndex++)
                {
                    SimulatedBody left = _bodies[leftIndex];
                    SimulatedBody right = _bodies[rightIndex];
                    Double collisionDistance = (left.Radius + right.Radius) * Settings.MinimumOrbitGapFactor;
                    if ((right.Position - left.Position).Length > collisionDistance)
                    {
                        continue;
                    }

                    MergeBodies(leftIndex, rightIndex);
                    merged = true;
                    break;
                }

                if (merged)
                {
                    break;
                }
            }
        }
    }

    private void EnsureBodyBuffers(Int32 count)
    {
        if (_currentPositions.Length >= count)
        {
            return;
        }

        _currentPositions = new Vector3Ex[count];
        _currentVelocities = new Vector3Ex[count];
        _currentAccelerations = new Vector3Ex[count];
        _nextPositions = new Vector3Ex[count];
        _nextAccelerations = new Vector3Ex[count];
    }

    private void MergeBodies(Int32 leftIndex, Int32 rightIndex)
    {
        SimulatedBody left = _bodies[leftIndex];
        SimulatedBody right = _bodies[rightIndex];
        Int32 primaryIndex = left.Mass >= right.Mass ? leftIndex : rightIndex;
        Int32 secondaryIndex = primaryIndex == leftIndex ? rightIndex : leftIndex;
        SimulatedBody primary = _bodies[primaryIndex];
        SimulatedBody secondary = _bodies[secondaryIndex];

        Double totalMass = primary.Mass + secondary.Mass;
        primary.Position = ((primary.Position * primary.Mass) + (secondary.Position * secondary.Mass)) / totalMass;
        primary.Velocity = ((primary.Velocity * primary.Mass) + (secondary.Velocity * secondary.Mass)) / totalMass;
        primary.Mass = totalMass;
        primary.Radius = Math.Cbrt(Math.Pow(primary.Radius, 3.0) + Math.Pow(secondary.Radius, 3.0));
        primary.MergeTrail(secondary.Trail, Settings.MaxTrailPoints);

        _bodies.RemoveAt(secondaryIndex);
    }
}
