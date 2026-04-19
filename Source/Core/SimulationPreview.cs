using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace nbod3d.App.Core;

public static class SimulationPreview
{
    public static Vector3Ex SampleField(in Vector3Ex point, SimulationSnapshot snapshot)
    {
        Vector3Ex field = Vector3Ex.Zero;
        foreach (BodySnapshot body in snapshot.Bodies)
        {
            Vector3Ex delta = body.Position - point;
            field += CalculateFieldContribution(snapshot.SpaceCurvatureStrength, snapshot.SpaceSofteningFactor, body.Mass, body.Radius, delta);
        }

        return field;
    }

    public static List<Vector3Ex> BuildStraightPoints(BodySnapshot body, SimulationSnapshot snapshot)
    {
        Dictionary<Guid, List<Vector3Ex>> trajectories = BuildBodyTrajectories(snapshot, snapshot.StraightStepCount);
        return GetTrajectoryPoints(body.Id, trajectories);
    }

    public static List<Vector3Ex> BuildStraightPoints(BodySnapshot body, SimulationSnapshot snapshot, Int32 stepCount)
    {
        Dictionary<Guid, List<Vector3Ex>> trajectories = BuildBodyTrajectories(snapshot, Math.Max(8, stepCount));
        return GetTrajectoryPoints(body.Id, trajectories);
    }

    public static List<Vector3Ex> BuildFuturePoints(BodySnapshot body, SimulationSnapshot snapshot)
    {
        Dictionary<Guid, List<Vector3Ex>> trajectories = BuildBodyTrajectories(snapshot, snapshot.FutureStepCount);
        return GetTrajectoryPoints(body.Id, trajectories);
    }

    public static List<Vector3Ex> BuildFuturePoints(BodySnapshot body, SimulationSnapshot snapshot, Int32 stepCount)
    {
        Dictionary<Guid, List<Vector3Ex>> trajectories = BuildBodyTrajectories(snapshot, Math.Max(12, stepCount));
        return GetTrajectoryPoints(body.Id, trajectories);
    }

    public static Dictionary<Guid, List<Vector3Ex>> BuildBodyTrajectories(SimulationSnapshot snapshot, Int32 stepCount)
    {
        return BuildBodyTrajectories(snapshot, stepCount, null);
    }

    public static Dictionary<Guid, List<Vector3Ex>> BuildBodyTrajectories(SimulationSnapshot snapshot, Int32 stepCount, IReadOnlyList<Guid>? trackedBodyIds)
    {
        Dictionary<Guid, List<Vector3Ex>> trajectories = new Dictionary<Guid, List<Vector3Ex>>();
        Int32 bodyCount = snapshot.Bodies.Count;
        if (bodyCount == 0)
        {
            return trajectories;
        }

        Int32 effectiveStepCount = Math.Max(1, stepCount);
        Guid[] bodyIds = new Guid[bodyCount];
        Double[] bodyMasses = new Double[bodyCount];
        Double[] bodyRadii = new Double[bodyCount];
        Vector3Ex[] positions = new Vector3Ex[bodyCount];
        Vector3Ex[] velocities = new Vector3Ex[bodyCount];
        Vector3Ex[] currentAccelerations = new Vector3Ex[bodyCount];
        Vector3Ex[] nextAccelerations = new Vector3Ex[bodyCount];
        Vector3Ex[] nextPositions = new Vector3Ex[bodyCount];
        Boolean[] storeTrajectory = new Boolean[bodyCount];
        HashSet<Guid>? trackedBodySet = trackedBodyIds is null ? null : new HashSet<Guid>(trackedBodyIds);

        for (Int32 index = 0; index < bodyCount; index++)
        {
            BodySnapshot body = snapshot.Bodies[index];
            bodyIds[index] = body.Id;
            bodyMasses[index] = body.Mass;
            bodyRadii[index] = body.Radius;
            positions[index] = body.Position;
            velocities[index] = body.Velocity;
            Boolean shouldStore = trackedBodySet is null || trackedBodySet.Contains(body.Id);
            storeTrajectory[index] = shouldStore;
            if (shouldStore)
            {
                List<Vector3Ex> points = new List<Vector3Ex>(effectiveStepCount + 1);
                points.Add(body.Position);
                trajectories[body.Id] = points;
            }
        }

        Double totalStepTime = Math.Max(snapshot.PredictionTimeStep, 0.0005);
        Int32 substepCount = Math.Max(1, (Int32)Math.Ceiling(totalStepTime / 0.004));
        Double substepTime = totalStepTime / substepCount;

        for (Int32 stepIndex = 0; stepIndex < effectiveStepCount; stepIndex++)
        {
            for (Int32 substepIndex = 0; substepIndex < substepCount; substepIndex++)
            {
                StepPredictedBodies(snapshot, bodyMasses, bodyRadii, positions, velocities, currentAccelerations, nextAccelerations, nextPositions, substepTime);
            }

            for (Int32 bodyIndex = 0; bodyIndex < bodyCount; bodyIndex++)
            {
                if (storeTrajectory[bodyIndex])
                {
                    trajectories[bodyIds[bodyIndex]].Add(positions[bodyIndex]);
                }
            }
        }

        return trajectories;
    }

    public static List<List<Vector3Ex>> BuildLightRays(LightSnapshot light, SimulationSnapshot snapshot)
    {
        List<Vector3Ex> directions = BuildFibonacciDirections(light.RayCount);
        List<Vector3Ex>[] rayArray = new List<Vector3Ex>[directions.Count];
        Parallel.For(0, directions.Count, (Int32 index) =>
        {
            rayArray[index] = BuildLightRay(light, directions[index], snapshot);
        });

        List<List<Vector3Ex>> rays = new List<List<Vector3Ex>>(directions.Count);
        for (Int32 index = 0; index < rayArray.Length; index++)
        {
            rays.Add(rayArray[index]);
        }

        return rays;
    }

    public static List<List<Vector3Ex>> BuildLightRays(LightSnapshot light, SimulationSnapshot snapshot, Int32 rayCount, Int32 stepCount)
    {
        Int32 effectiveRayCount = Math.Max(12, rayCount);
        Int32 effectiveStepCount = Math.Max(24, stepCount);
        List<Vector3Ex> directions = BuildFibonacciDirections(effectiveRayCount);
        List<Vector3Ex>[] rayArray = new List<Vector3Ex>[directions.Count];
        Parallel.For(0, directions.Count, (Int32 index) =>
        {
            rayArray[index] = BuildLightRay(light, directions[index], snapshot, effectiveStepCount);
        });

        List<List<Vector3Ex>> rays = new List<List<Vector3Ex>>(directions.Count);
        for (Int32 index = 0; index < rayArray.Length; index++)
        {
            rays.Add(rayArray[index]);
        }

        return rays;
    }

    public static Boolean TryIntersectPlane(Vector3Ex rayOrigin, Vector3Ex rayDirection, Double planeZ, out Vector3Ex point)
    {
        point = Vector3Ex.Zero;
        if (Math.Abs(rayDirection.Z) < 1e-7)
        {
            return false;
        }

        Double distance = (planeZ - rayOrigin.Z) / rayDirection.Z;
        if (distance < 0.0)
        {
            return false;
        }

        point = rayOrigin + (rayDirection * distance);
        return true;
    }

    private static List<Vector3Ex> GetTrajectoryPoints(Guid bodyId, IReadOnlyDictionary<Guid, List<Vector3Ex>> trajectories)
    {
        if (trajectories.TryGetValue(bodyId, out List<Vector3Ex>? points))
        {
            return points;
        }

        return new List<Vector3Ex>();
    }

    private static List<Vector3Ex> BuildLightRay(LightSnapshot light, Vector3Ex initialDirection, SimulationSnapshot snapshot)
    {
        return BuildLightRay(light, initialDirection, snapshot, snapshot.LightRayStepCount);
    }

    private static List<Vector3Ex> BuildLightRay(LightSnapshot light, Vector3Ex initialDirection, SimulationSnapshot snapshot, Int32 stepCount)
    {
        List<Vector3Ex> points = new List<Vector3Ex>();
        Vector3Ex position = light.Position;
        Vector3Ex direction = initialDirection.Normalized();
        Double stepDistance = snapshot.LightRayStepDistance;
        points.Add(position);

        for (Int32 index = 0; index < stepCount; index++)
        {
            Vector3Ex field = SampleField(position, snapshot);
            Double parallelStrength = Vector3Ex.Dot(field, direction);
            Vector3Ex transverseField = field - (direction * parallelStrength);
            direction = (direction + (transverseField * snapshot.LightBendStrength * stepDistance * 0.00006)).Normalized();
            position += direction * stepDistance;

            if (IntersectsAnyBody(position, snapshot.Bodies))
            {
                break;
            }

            points.Add(position);
        }

        return points;
    }

    private static List<Vector3Ex> BuildFibonacciDirections(Int32 count)
    {
        List<Vector3Ex> directions = new List<Vector3Ex>();
        Int32 directionCount = Math.Max(count, 12);
        Double phi = Math.PI * (3.0 - Math.Sqrt(5.0));

        for (Int32 index = 0; index < directionCount; index++)
        {
            Double y = 1.0 - (((Double)index / (directionCount - 1)) * 2.0);
            Double radius = Math.Sqrt(Math.Max(0.0, 1.0 - (y * y)));
            Double theta = phi * index;
            Double x = Math.Cos(theta) * radius;
            Double z = Math.Sin(theta) * radius;
            directions.Add(new Vector3Ex(x, y, z));
        }

        return directions;
    }

    private static void StepPredictedBodies(
        SimulationSnapshot snapshot,
        IReadOnlyList<Double> bodyMasses,
        IReadOnlyList<Double> bodyRadii,
        Vector3Ex[] positions,
        Vector3Ex[] velocities,
        Vector3Ex[] currentAccelerations,
        Vector3Ex[] nextAccelerations,
        Vector3Ex[] nextPositions,
        Double dt)
    {
        CalculatePredictedAccelerations(snapshot, bodyMasses, bodyRadii, positions, currentAccelerations);

        for (Int32 index = 0; index < positions.Length; index++)
        {
            nextPositions[index] = positions[index] + (velocities[index] * dt) + (currentAccelerations[index] * (0.5 * dt * dt));
        }

        CalculatePredictedAccelerations(snapshot, bodyMasses, bodyRadii, nextPositions, nextAccelerations);
        for (Int32 index = 0; index < positions.Length; index++)
        {
            velocities[index] = velocities[index] + ((currentAccelerations[index] + nextAccelerations[index]) * (0.5 * dt));
            positions[index] = nextPositions[index];
        }
    }

    private static void CalculatePredictedAccelerations(
        SimulationSnapshot snapshot,
        IReadOnlyList<Double> bodyMasses,
        IReadOnlyList<Double> bodyRadii,
        IReadOnlyList<Vector3Ex> positions,
        Vector3Ex[] accelerations)
    {
        if (positions.Count >= 24)
        {
            Parallel.For(0, positions.Count, (Int32 bodyIndex) =>
            {
                accelerations[bodyIndex] = CalculatePredictedAcceleration(snapshot, bodyMasses, bodyRadii, positions, bodyIndex, positions[bodyIndex]);
            });
            return;
        }

        for (Int32 bodyIndex = 0; bodyIndex < positions.Count; bodyIndex++)
        {
            accelerations[bodyIndex] = CalculatePredictedAcceleration(snapshot, bodyMasses, bodyRadii, positions, bodyIndex, positions[bodyIndex]);
        }
    }

    private static Vector3Ex CalculatePredictedAcceleration(
        SimulationSnapshot snapshot,
        IReadOnlyList<Double> bodyMasses,
        IReadOnlyList<Double> bodyRadii,
        IReadOnlyList<Vector3Ex> positions,
        Int32 sourceBodyIndex,
        Vector3Ex samplePosition)
    {
        Vector3Ex acceleration = Vector3Ex.Zero;
        for (Int32 bodyIndex = 0; bodyIndex < positions.Count; bodyIndex++)
        {
            if (bodyIndex == sourceBodyIndex)
            {
                continue;
            }

            acceleration += CalculateFieldContribution(
                snapshot.SpaceCurvatureStrength,
                snapshot.SpaceSofteningFactor,
                bodyMasses[bodyIndex],
                bodyRadii[bodyIndex],
                positions[bodyIndex] - samplePosition);
        }

        return acceleration;
    }

    private static Vector3Ex CalculateFieldContribution(
        Double curvatureStrength,
        Double softeningFactor,
        Double bodyMass,
        Double bodyRadius,
        Vector3Ex delta)
    {
        Double softeningDistance = Math.Max(bodyRadius * softeningFactor, 0.6);
        Double softenedDistanceSquared = delta.LengthSquared + (softeningDistance * softeningDistance);
        Double softenedDistanceCubed = softenedDistanceSquared * Math.Sqrt(softenedDistanceSquared);
        if (softenedDistanceCubed < 1e-12)
        {
            return Vector3Ex.Zero;
        }

        Double strength = (curvatureStrength * bodyMass) / softenedDistanceCubed;
        return delta * strength;
    }

    private static Boolean IntersectsAnyBody(Vector3Ex position, IReadOnlyList<BodySnapshot> bodies)
    {
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            BodySnapshot body = bodies[index];
            if ((body.Position - position).Length <= body.Radius)
            {
                return true;
            }
        }

        return false;
    }
}
