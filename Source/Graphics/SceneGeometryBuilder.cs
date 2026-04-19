using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading.Tasks;
using nbod3d.App.Core;

namespace nbod3d.App.Graphics;

internal static class SceneGeometryBuilder
{
    private static readonly ConcurrentDictionary<Int64, Vector3[]> SphereNormalCache = new ConcurrentDictionary<Int64, Vector3[]>();
    private static readonly Vector3 SurfaceLightDirection = Vector3.Normalize(new Vector3(-0.46f, 0.74f, -0.49f));
    private static readonly Vector3 SurfaceViewDirection = Vector3.Normalize(new Vector3(0.24f, 0.36f, -1.0f));

    public static SceneGeometry Build(
        SimulationSnapshot snapshot,
        SceneRenderOptions options,
        Guid? selectedBodyId,
        Guid? selectedLightId,
        IReadOnlyDictionary<Guid, List<Vector3Ex>>? predictedTrajectories = null,
        IReadOnlyDictionary<Guid, List<List<Vector3Ex>>>? predictedLightRays = null)
    {
        Int32 bodyCount = snapshot.Bodies.Count;
        List<SceneVertex> lineVertices = new List<SceneVertex>(bodyCount >= 320 ? 98304 : 65536);
        List<SceneVertex> triangleVertices = new List<SceneVertex>(bodyCount >= 320 ? 65536 : 32768);
        Vector3Ex sceneCenter = GetSceneCenter(snapshot);
        Double sceneRadius = GetSceneRadius(snapshot, sceneCenter);
        Int32 trailStride = bodyCount >= 220 ? 18 : bodyCount >= 120 ? 14 : bodyCount >= 24 ? 12 : bodyCount >= 14 ? 5 : 1;
        Int32 straightStepCount = ComputeStraightStepCount(snapshot);
        Int32 futureStepCount = ComputeFutureStepCount(snapshot, options);
        Int32 futureDisplayStride = bodyCount >= 220 ? 12 : bodyCount >= 120 ? 10 : bodyCount >= 80 ? 8 : bodyCount >= 40 ? 6 : bodyCount >= 24 ? 4 : bodyCount >= 14 ? 3 : 1;
        Int32 lightRayCount = bodyCount >= 120 ? 6 : bodyCount >= 24 ? 8 : bodyCount >= 14 ? 16 : 40;
        Int32 lightRayStepCount = bodyCount >= 120 ? Math.Min(snapshot.LightRayStepCount, 120) : bodyCount >= 24 ? Math.Min(snapshot.LightRayStepCount, 180) : bodyCount >= 14 ? Math.Min(snapshot.LightRayStepCount, 320) : snapshot.LightRayStepCount;
        IReadOnlyList<BodySnapshot> straightBodies = snapshot.Bodies;
        IReadOnlyList<BodySnapshot> futureBodies = snapshot.Bodies;
        IReadOnlyList<LightSnapshot> primaryLights = snapshot.Lights;
        IReadOnlyDictionary<Guid, List<Vector3Ex>> effectiveTrajectories = predictedTrajectories ?? ((options.ShowStraights || options.ShowFuture)
            ? SimulationPreview.BuildBodyTrajectories(snapshot, Math.Max(straightStepCount, futureStepCount))
            : new Dictionary<Guid, List<Vector3Ex>>());

        if (options.ShowGrid)
        {
            AddGrid(sceneCenter, sceneRadius, lineVertices);
        }

        if (options.ShowField)
        {
            AddField(snapshot, sceneCenter, sceneRadius, lineVertices, bodyCount);
        }

        if (options.ShowTrails)
        {
            foreach (BodySnapshot body in snapshot.Bodies)
            {
                AddFadedTrail(body.Trail, ParseColor(body.ColorHex, 0.64f), lineVertices, trailStride, ComputeTrailVisiblePointCount(body.Trail.Count, bodyCount, options.TrailVisibilityFactor));
            }
        }

        if (options.ShowStraights)
        {
            foreach (BodySnapshot body in straightBodies)
            {
                List<Vector3Ex> straightPoints = GetLimitedTrajectoryPoints(effectiveTrajectories, body.Id, straightStepCount + 1);
                AddPolyline(straightPoints, ParseColor(body.ColorHex, 0.68f), lineVertices, 2);
            }
        }

        if (options.ShowFuture)
        {
            foreach (BodySnapshot body in futureBodies)
            {
                List<Vector3Ex> futurePoints = GetDisplayTrajectoryPoints(effectiveTrajectories, body.Id, futureStepCount + 1, futureDisplayStride);
                AddDashedPolyline(futurePoints, ParseColor(body.ColorHex, 0.55f), lineVertices, 18.0, 8.0);
            }
        }

        if (options.ShowLights)
        {
            for (Int32 lightIndex = 0; lightIndex < primaryLights.Count; lightIndex++)
            {
                LightSnapshot light = primaryLights[lightIndex];
                List<List<Vector3Ex>> rays;
                if (predictedLightRays is not null && predictedLightRays.TryGetValue(light.Id, out List<List<Vector3Ex>>? cachedRays))
                {
                    rays = cachedRays;
                }
                else
                {
                    rays = SimulationPreview.BuildLightRays(light, snapshot, Math.Min(light.RayCount, lightRayCount), lightRayStepCount);
                }

                Vector4 rayColor = GetLightRayColor(light, lightIndex);
                foreach (List<Vector3Ex> ray in rays)
                {
                    AddDashedPolyline(ray, rayColor, lineVertices, 5.8, 7.4);
                }
            }
        }

        AddBodies(snapshot, selectedBodyId, triangleVertices, lineVertices, bodyCount);
        AddLights(snapshot, selectedLightId, triangleVertices, lineVertices);

        return new SceneGeometry(lineVertices.ToArray(), triangleVertices.ToArray());
    }

    public static Int32 ComputeStraightStepCount(SimulationSnapshot snapshot)
    {
        Int32 bodyCount = snapshot.Bodies.Count;
        return bodyCount >= 220 ? Math.Min(snapshot.StraightStepCount, 80) : bodyCount >= 120 ? Math.Min(snapshot.StraightStepCount, 96) : bodyCount >= 24 ? Math.Min(snapshot.StraightStepCount, 120) : bodyCount >= 14 ? Math.Min(snapshot.StraightStepCount, 240) : snapshot.StraightStepCount;
    }

    public static Int32 ComputeFutureStepCount(SimulationSnapshot snapshot, SceneRenderOptions options)
    {
        if (options.FutureLookaheadFactor <= 0.0001)
        {
            return 0;
        }

        Int32 bodyCount = snapshot.Bodies.Count;
        Int32 futureStepBudget = bodyCount >= 220 ? Math.Min(snapshot.FutureStepCount, 120) : bodyCount >= 120 ? Math.Min(snapshot.FutureStepCount, 160) : bodyCount >= 24 ? Math.Min(snapshot.FutureStepCount, 220) : bodyCount >= 14 ? Math.Min(snapshot.FutureStepCount, 520) : snapshot.FutureStepCount;
        return Math.Clamp((Int32)Math.Round(futureStepBudget * options.FutureLookaheadFactor), 24, 9600);
    }

    public static IReadOnlyList<Guid> GetStraightPreviewBodyIds(IReadOnlyList<BodySnapshot> bodies, Guid? selectedBodyId)
    {
        List<Guid> bodyIds = new List<Guid>(bodies.Count);
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            bodyIds.Add(bodies[index].Id);
        }

        return bodyIds;
    }

    public static IReadOnlyList<Guid> GetFuturePreviewBodyIds(IReadOnlyList<BodySnapshot> bodies, Guid? selectedBodyId)
    {
        List<Guid> bodyIds = new List<Guid>(bodies.Count);
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            bodyIds.Add(bodies[index].Id);
        }

        return bodyIds;
    }

    private static void AddGrid(Vector3Ex sceneCenter, Double sceneRadius, List<SceneVertex> lineVertices)
    {
        Double extent = Math.Max(420.0, Math.Ceiling(sceneRadius / 80.0) * 80.0 * 1.45);
        Double step = Math.Max(40.0, Math.Round(extent / 12.0 / 10.0) * 10.0);
        Double planeSpacing = Math.Max(step * 2.0, Math.Round(extent / 4.0 / 10.0) * 10.0);
        Double originX = Math.Round(sceneCenter.X / step) * step;
        Double originY = Math.Round(sceneCenter.Y / step) * step;
        Double originZ = Math.Round(sceneCenter.Z / step) * step;
        Int32 planeLayerCount = 2;

        for (Int32 layer = -planeLayerCount; layer <= planeLayerCount; layer++)
        {
            Single alpha = layer == 0 ? 0.50f : Math.Max(0.16f, 0.34f - (Math.Abs(layer) * 0.07f));
            AddGridPlaneXY(originX, originY, originZ + (layer * planeSpacing), extent, step, alpha, lineVertices);
            AddGridPlaneXZ(originX, originY + (layer * planeSpacing), originZ, extent, step, alpha * 0.92f, lineVertices);
            AddGridPlaneYZ(originX + (layer * planeSpacing), originY, originZ, extent, step, alpha * 0.88f, lineVertices);
        }

        AddAxisLines(originX, originY, originZ, extent * 1.04, lineVertices);
    }

    private static void AddField(SimulationSnapshot snapshot, Vector3Ex sceneCenter, Double sceneRadius, List<SceneVertex> lineVertices, Int32 bodyCount)
    {
        Double extent = Math.Max(180.0, sceneRadius * 0.70);
        Int32 sampleCount = bodyCount >= 220 ? 11 : bodyCount >= 120 ? 13 : bodyCount >= 80 ? 17 : bodyCount >= 40 ? 16 : bodyCount >= 24 ? 15 : bodyCount >= 14 ? 15 : 17;
        Double spacing = (extent * 2.0) / (sampleCount - 1);
        Double glyphLength = Math.Max(10.0, spacing * 0.24);

        for (Int32 xIndex = 0; xIndex < sampleCount; xIndex++)
        {
            Double x = sceneCenter.X - extent + (xIndex * spacing);
            for (Int32 yIndex = 0; yIndex < sampleCount; yIndex++)
            {
                Double y = sceneCenter.Y - extent + (yIndex * spacing);
                for (Int32 zIndex = 0; zIndex < sampleCount; zIndex++)
                {
                    Double z = sceneCenter.Z - extent + (zIndex * spacing);
                    Vector3Ex point = new Vector3Ex(x, y, z);
                    Vector3Ex field = SimulationPreview.SampleField(point, snapshot);
                    Double magnitude = field.Length;
                    if (magnitude < 0.000001)
                    {
                        continue;
                    }

                    Vector3Ex direction = field.Normalized();
                    Double scale = Math.Clamp(Math.Sqrt(magnitude) * 9.5, 0.22, 1.12);
                    Double halfLength = glyphLength * scale * 0.5;
                    Single alpha = (Single)Math.Clamp(0.14 + (scale * 0.24), 0.14, 0.40);
                    Vector4 color = new Vector4(0.38f * alpha, 0.68f * alpha, 0.98f * alpha, 1.0f);
                    AddLine(point - (direction * halfLength), point + (direction * halfLength), color, lineVertices);
                }
            }
        }
    }

    private static void AddGridPlaneXY(
        Double originX,
        Double originY,
        Double z,
        Double extent,
        Double step,
        Single alpha,
        List<SceneVertex> lineVertices)
    {
        Vector4 majorColor = new Vector4(0.20f * alpha, 0.34f * alpha, 0.50f * alpha, 1.0f);
        Vector4 minorColor = new Vector4(0.11f * alpha, 0.19f * alpha, 0.30f * alpha, 1.0f);

        for (Double x = originX - extent; x <= originX + extent; x += step)
        {
            Vector4 color = Math.Abs(x - originX) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(x, originY - extent, z), new Vector3Ex(x, originY + extent, z), color, lineVertices);
        }

        for (Double y = originY - extent; y <= originY + extent; y += step)
        {
            Vector4 color = Math.Abs(y - originY) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(originX - extent, y, z), new Vector3Ex(originX + extent, y, z), color, lineVertices);
        }
    }

    private static void AddGridPlaneXZ(
        Double originX,
        Double y,
        Double originZ,
        Double extent,
        Double step,
        Single alpha,
        List<SceneVertex> lineVertices)
    {
        Vector4 majorColor = new Vector4(0.18f * alpha, 0.31f * alpha, 0.45f * alpha, 1.0f);
        Vector4 minorColor = new Vector4(0.10f * alpha, 0.16f * alpha, 0.26f * alpha, 1.0f);

        for (Double x = originX - extent; x <= originX + extent; x += step)
        {
            Vector4 color = Math.Abs(x - originX) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(x, y, originZ - extent), new Vector3Ex(x, y, originZ + extent), color, lineVertices);
        }

        for (Double z = originZ - extent; z <= originZ + extent; z += step)
        {
            Vector4 color = Math.Abs(z - originZ) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(originX - extent, y, z), new Vector3Ex(originX + extent, y, z), color, lineVertices);
        }
    }

    private static void AddGridPlaneYZ(
        Double x,
        Double originY,
        Double originZ,
        Double extent,
        Double step,
        Single alpha,
        List<SceneVertex> lineVertices)
    {
        Vector4 majorColor = new Vector4(0.17f * alpha, 0.28f * alpha, 0.42f * alpha, 1.0f);
        Vector4 minorColor = new Vector4(0.09f * alpha, 0.15f * alpha, 0.24f * alpha, 1.0f);

        for (Double y = originY - extent; y <= originY + extent; y += step)
        {
            Vector4 color = Math.Abs(y - originY) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(x, y, originZ - extent), new Vector3Ex(x, y, originZ + extent), color, lineVertices);
        }

        for (Double z = originZ - extent; z <= originZ + extent; z += step)
        {
            Vector4 color = Math.Abs(z - originZ) < 0.5 ? majorColor : minorColor;
            AddLine(new Vector3Ex(x, originY - extent, z), new Vector3Ex(x, originY + extent, z), color, lineVertices);
        }
    }

    private static void AddAxisLines(
        Double originX,
        Double originY,
        Double originZ,
        Double extent,
        List<SceneVertex> lineVertices)
    {
        AddLine(
            new Vector3Ex(originX - extent, originY, originZ),
            new Vector3Ex(originX + extent, originY, originZ),
            new Vector4(0.62f, 0.30f, 0.30f, 0.90f),
            lineVertices);
        AddLine(
            new Vector3Ex(originX, originY - extent, originZ),
            new Vector3Ex(originX, originY + extent, originZ),
            new Vector4(0.28f, 0.60f, 0.34f, 0.90f),
            lineVertices);
        AddLine(
            new Vector3Ex(originX, originY, originZ - extent),
            new Vector3Ex(originX, originY, originZ + extent),
            new Vector4(0.32f, 0.46f, 0.74f, 0.90f),
            lineVertices);
    }

    private static void AddBodies(
        SimulationSnapshot snapshot,
        Guid? selectedBodyId,
        List<SceneVertex> triangleVertices,
        List<SceneVertex> lineVertices,
        Int32 bodyCount)
    {
        if (snapshot.Bodies.Count == 0)
        {
            return;
        }

        Int32 workerCount = bodyCount >= 96 ? Math.Min(Environment.ProcessorCount, 8) : 1;
        if (workerCount <= 1)
        {
            for (Int32 bodyIndex = 0; bodyIndex < snapshot.Bodies.Count; bodyIndex++)
            {
                AddBodyGeometry(snapshot.Bodies[bodyIndex], selectedBodyId, triangleVertices, lineVertices, bodyCount);
            }

            return;
        }

        List<SceneVertex>[] triangleBuckets = new List<SceneVertex>[workerCount];
        List<SceneVertex>[] lineBuckets = new List<SceneVertex>[workerCount];
        Parallel.For(0, workerCount, (Int32 workerIndex) =>
        {
            Int32 startIndex = (snapshot.Bodies.Count * workerIndex) / workerCount;
            Int32 endIndex = (snapshot.Bodies.Count * (workerIndex + 1)) / workerCount;
            List<SceneVertex> localTriangles = new List<SceneVertex>(Math.Max((endIndex - startIndex) * 24, 64));
            List<SceneVertex> localLines = new List<SceneVertex>(Math.Max((endIndex - startIndex) * 8, 32));
            for (Int32 bodyIndex = startIndex; bodyIndex < endIndex; bodyIndex++)
            {
                AddBodyGeometry(snapshot.Bodies[bodyIndex], selectedBodyId, localTriangles, localLines, bodyCount);
            }

            triangleBuckets[workerIndex] = localTriangles;
            lineBuckets[workerIndex] = localLines;
        });

        for (Int32 workerIndex = 0; workerIndex < workerCount; workerIndex++)
        {
            triangleVertices.AddRange(triangleBuckets[workerIndex]);
            lineVertices.AddRange(lineBuckets[workerIndex]);
        }
    }

    private static void AddBodyGeometry(
        BodySnapshot body,
        Guid? selectedBodyId,
        List<SceneVertex> triangleVertices,
        List<SceneVertex> lineVertices,
        Int32 bodyCount)
    {
        Vector4 baseColor = ParseColor(body.ColorHex, 1.0f);
        Vector4 outlineColor = ParseColor(body.ColorHex, 0.94f);
        Boolean isSelected = selectedBodyId.HasValue && selectedBodyId.Value == body.Id;
        Boolean renderAsMarker = !isSelected && (bodyCount >= 320 ? body.Radius < 3.2 : bodyCount >= 220 ? body.Radius < 2.7 : bodyCount >= 120 ? body.Radius < 2.1 : false);
        if (renderAsMarker)
        {
            AddShadedOctahedron(body.Position, Math.Max(body.Radius * 0.94, 1.0), new Vector4(baseColor.X * 0.98f, baseColor.Y * 0.98f, baseColor.Z * 0.98f, 1.0f), triangleVertices);
        }
        else
        {
            Int32 latitudeSegments = bodyCount >= 320 ? (body.Radius >= 10.0 ? 4 : 3) : bodyCount >= 220 ? (body.Radius >= 10.0 ? 4 : 3) : bodyCount >= 120 ? (body.Radius >= 10.0 ? 5 : 3) : bodyCount >= 24 ? (body.Radius >= 10.0 ? 5 : 3) : bodyCount >= 14 ? (body.Radius >= 12.0 ? 6 : 4) : body.Radius >= 22.0 ? 10 : body.Radius >= 12.0 ? 8 : body.Radius >= 5.0 ? 6 : 4;
            Int32 longitudeSegments = bodyCount >= 320 ? (body.Radius >= 10.0 ? 6 : 4) : bodyCount >= 220 ? (body.Radius >= 10.0 ? 6 : 4) : bodyCount >= 120 ? (body.Radius >= 10.0 ? 7 : 5) : bodyCount >= 24 ? (body.Radius >= 10.0 ? 8 : 6) : bodyCount >= 14 ? (body.Radius >= 12.0 ? 10 : 8) : body.Radius >= 22.0 ? 14 : body.Radius >= 12.0 ? 12 : body.Radius >= 5.0 ? 10 : 6;
            AddShadedSphere(body.Position, body.Radius, baseColor, triangleVertices, latitudeSegments, longitudeSegments);
        }

        Boolean showOutline = isSelected || body.Radius >= 10.0 || bodyCount < 96;
        if (showOutline)
        {
            AddAxisRings(body.Position, body.Radius * 1.04, new Vector4(outlineColor.X, outlineColor.Y, outlineColor.Z, 0.22f), lineVertices, bodyCount >= 220 ? 14 : bodyCount >= 120 ? 16 : 20);
        }

        if (isSelected)
        {
            AddAxisRings(body.Position, body.Radius * 1.42, new Vector4(0.93f, 0.97f, 1.0f, 0.95f), lineVertices, 28);
        }
    }

    private static void AddLights(
        SimulationSnapshot snapshot,
        Guid? selectedLightId,
        List<SceneVertex> triangleVertices,
        List<SceneVertex> lineVertices)
    {
        foreach (LightSnapshot light in snapshot.Lights)
        {
            Double radius = Math.Max(light.Radius, 3.5);
            Vector4 fillColor = ParseColor(light.ColorHex, 0.90f);
            AddOctahedron(light.Position, radius, fillColor, triangleVertices);
            AddCross(light.Position, radius * 2.8, ParseColor(light.ColorHex, 0.8f), lineVertices);
            if (selectedLightId.HasValue && selectedLightId.Value == light.Id)
            {
                AddAxisRings(light.Position, radius * 2.2, new Vector4(0.95f, 0.97f, 1.0f, 0.95f), lineVertices, 24);
            }
        }
    }

    private static void AddCross(Vector3Ex center, Double radius, Vector4 color, List<SceneVertex> lineVertices)
    {
        AddLine(
            new Vector3Ex(center.X - radius, center.Y, center.Z),
            new Vector3Ex(center.X + radius, center.Y, center.Z),
            color,
            lineVertices);
        AddLine(
            new Vector3Ex(center.X, center.Y - radius, center.Z),
            new Vector3Ex(center.X, center.Y + radius, center.Z),
            color,
            lineVertices);
        AddLine(
            new Vector3Ex(center.X, center.Y, center.Z - radius),
            new Vector3Ex(center.X, center.Y, center.Z + radius),
            color,
            lineVertices);
    }

    private static void AddShadedSphere(
        Vector3Ex center,
        Double radius,
        Vector4 baseColor,
        List<SceneVertex> triangleVertices,
        Int32 latitudeSegments,
        Int32 longitudeSegments)
    {
        Vector3 centerVector = ToVector3(center);
        Vector3[] normals = GetSphereNormals(latitudeSegments, longitudeSegments);
        Single radiusScale = (Single)radius;
        for (Int32 index = 0; index < normals.Length; index++)
        {
            Vector3 normal = normals[index];
            triangleVertices.Add(new SceneVertex(centerVector + (normal * radiusScale), ShadeSurface(baseColor, normal, SurfaceViewDirection, SurfaceLightDirection)));
        }
    }

    private static Vector3 BuildSphereNormal(Double latitude, Double longitude)
    {
        Single cosineLatitude = (Single)Math.Cos(latitude);
        return Vector3.Normalize(new Vector3(
            cosineLatitude * (Single)Math.Cos(longitude),
            (Single)Math.Sin(latitude),
            cosineLatitude * (Single)Math.Sin(longitude)));
    }

    private static Vector3[] GetSphereNormals(Int32 latitudeSegments, Int32 longitudeSegments)
    {
        Int64 key = (((Int64)latitudeSegments) << 32) | (UInt32)longitudeSegments;
        if (SphereNormalCache.TryGetValue(key, out Vector3[]? cachedNormals))
        {
            return cachedNormals;
        }

        Vector3[] generatedNormals = BuildSphereNormals(latitudeSegments, longitudeSegments);
        return SphereNormalCache.GetOrAdd(key, generatedNormals);
    }

    private static Vector3[] BuildSphereNormals(Int32 latitudeSegments, Int32 longitudeSegments)
    {
        List<Vector3> normals = new List<Vector3>(latitudeSegments * longitudeSegments * 6);
        for (Int32 latitudeIndex = 0; latitudeIndex < latitudeSegments; latitudeIndex++)
        {
            Double latitude0 = ((Double)latitudeIndex / latitudeSegments * Math.PI) - (Math.PI * 0.5);
            Double latitude1 = ((Double)(latitudeIndex + 1) / latitudeSegments * Math.PI) - (Math.PI * 0.5);

            for (Int32 longitudeIndex = 0; longitudeIndex < longitudeSegments; longitudeIndex++)
            {
                Double longitude0 = ((Double)longitudeIndex / longitudeSegments) * Math.PI * 2.0;
                Double longitude1 = ((Double)(longitudeIndex + 1) / longitudeSegments) * Math.PI * 2.0;

                Vector3 normal00 = BuildSphereNormal(latitude0, longitude0);
                Vector3 normal10 = BuildSphereNormal(latitude1, longitude0);
                Vector3 normal11 = BuildSphereNormal(latitude1, longitude1);
                Vector3 normal01 = BuildSphereNormal(latitude0, longitude1);

                normals.Add(normal00);
                normals.Add(normal10);
                normals.Add(normal11);
                normals.Add(normal00);
                normals.Add(normal11);
                normals.Add(normal01);
            }
        }

        return normals.ToArray();
    }

    private static Vector4 ShadeSurface(Vector4 baseColor, Vector3 normal, Vector3 viewDirection, Vector3 lightDirection)
    {
        Single diffuse = Math.Max(Vector3.Dot(normal, lightDirection), 0.0f);
        Single rim = MathF.Pow(Math.Max(1.0f - Math.Abs(Vector3.Dot(normal, viewDirection)), 0.0f), 1.8f);
        Single ambient = 0.28f;
        Single intensity = ambient + (diffuse * 0.72f) + (rim * 0.16f);
        return new Vector4(
            Math.Min(baseColor.X * intensity, 1.0f),
            Math.Min(baseColor.Y * intensity, 1.0f),
            Math.Min(baseColor.Z * intensity, 1.0f),
            1.0f);
    }

    private static void AddShadedTriangle(Vector3 pointA, Vector3 pointB, Vector3 pointC, Vector4 baseColor, List<SceneVertex> triangleVertices)
    {
        Vector3 normal = Vector3.Normalize(Vector3.Cross(pointB - pointA, pointC - pointA));
        Vector4 shadedColor = ShadeSurface(baseColor, normal, SurfaceViewDirection, SurfaceLightDirection);
        triangleVertices.Add(new SceneVertex(pointA, shadedColor));
        triangleVertices.Add(new SceneVertex(pointB, shadedColor));
        triangleVertices.Add(new SceneVertex(pointC, shadedColor));
    }

    private static void AddOctahedron(Vector3Ex center, Double radius, Vector4 color, List<SceneVertex> triangleVertices)
    {
        Vector3 centerVector = ToVector3(center);
        Vector3 top = centerVector + new Vector3(0.0f, (Single)radius, 0.0f);
        Vector3 bottom = centerVector + new Vector3(0.0f, (Single)(-radius), 0.0f);
        Vector3 right = centerVector + new Vector3((Single)radius, 0.0f, 0.0f);
        Vector3 left = centerVector + new Vector3((Single)(-radius), 0.0f, 0.0f);
        Vector3 front = centerVector + new Vector3(0.0f, 0.0f, (Single)radius);
        Vector3 back = centerVector + new Vector3(0.0f, 0.0f, (Single)(-radius));

        AddTriangle(top, right, front, color, triangleVertices);
        AddTriangle(top, front, left, color, triangleVertices);
        AddTriangle(top, left, back, color, triangleVertices);
        AddTriangle(top, back, right, color, triangleVertices);
        AddTriangle(bottom, front, right, color, triangleVertices);
        AddTriangle(bottom, left, front, color, triangleVertices);
        AddTriangle(bottom, back, left, color, triangleVertices);
        AddTriangle(bottom, right, back, color, triangleVertices);
    }

    private static void AddShadedOctahedron(Vector3Ex center, Double radius, Vector4 baseColor, List<SceneVertex> triangleVertices)
    {
        Vector3 centerVector = ToVector3(center);
        Vector3 top = centerVector + new Vector3(0.0f, (Single)radius, 0.0f);
        Vector3 bottom = centerVector + new Vector3(0.0f, (Single)(-radius), 0.0f);
        Vector3 right = centerVector + new Vector3((Single)radius, 0.0f, 0.0f);
        Vector3 left = centerVector + new Vector3((Single)(-radius), 0.0f, 0.0f);
        Vector3 front = centerVector + new Vector3(0.0f, 0.0f, (Single)radius);
        Vector3 back = centerVector + new Vector3(0.0f, 0.0f, (Single)(-radius));

        AddShadedTriangle(top, right, front, baseColor, triangleVertices);
        AddShadedTriangle(top, front, left, baseColor, triangleVertices);
        AddShadedTriangle(top, left, back, baseColor, triangleVertices);
        AddShadedTriangle(top, back, right, baseColor, triangleVertices);
        AddShadedTriangle(bottom, front, right, baseColor, triangleVertices);
        AddShadedTriangle(bottom, left, front, baseColor, triangleVertices);
        AddShadedTriangle(bottom, back, left, baseColor, triangleVertices);
        AddShadedTriangle(bottom, right, back, baseColor, triangleVertices);
    }

    private static void AddAxisRings(
        Vector3Ex center,
        Double radius,
        Vector4 color,
        List<SceneVertex> lineVertices,
        Int32 segments)
    {
        AddPlaneRing(center, radius, color, lineVertices, segments, 0);
        AddPlaneRing(center, radius, color, lineVertices, segments, 1);
        AddPlaneRing(center, radius, color, lineVertices, segments, 2);
    }

    private static void AddPlaneRing(
        Vector3Ex center,
        Double radius,
        Vector4 color,
        List<SceneVertex> lineVertices,
        Int32 segments,
        Int32 planeIndex)
    {
        Vector3 centerVector = ToVector3(center);
        Vector3 previous = BuildPlaneRingPoint(centerVector, radius, 0.0, planeIndex);
        for (Int32 index = 1; index <= segments; index++)
        {
            Double angle = Math.PI * 2.0 * index / segments;
            Vector3 current = BuildPlaneRingPoint(centerVector, radius, angle, planeIndex);
            lineVertices.Add(new SceneVertex(previous, color));
            lineVertices.Add(new SceneVertex(current, color));
            previous = current;
        }
    }

    private static Vector3 BuildPlaneRingPoint(Vector3 center, Double radius, Double angle, Int32 planeIndex)
    {
        Single cosine = (Single)Math.Cos(angle);
        Single sine = (Single)Math.Sin(angle);
        if (planeIndex == 0)
        {
            return center + new Vector3((Single)(radius * cosine), (Single)(radius * sine), 0.0f);
        }

        if (planeIndex == 1)
        {
            return center + new Vector3((Single)(radius * cosine), 0.0f, (Single)(radius * sine));
        }

        return center + new Vector3(0.0f, (Single)(radius * cosine), (Single)(radius * sine));
    }

    private static void AddTriangle(Vector3 pointA, Vector3 pointB, Vector3 pointC, Vector4 color, List<SceneVertex> triangleVertices)
    {
        triangleVertices.Add(new SceneVertex(pointA, color));
        triangleVertices.Add(new SceneVertex(pointB, color));
        triangleVertices.Add(new SceneVertex(pointC, color));
    }

    private static void AddDashedPolyline(
        IReadOnlyList<Vector3Ex> points,
        Vector4 color,
        List<SceneVertex> lineVertices,
        Double dashLength,
        Double gapLength)
    {
        if (points.Count < 2)
        {
            return;
        }

        Double cycleLength = dashLength + gapLength;
        Double traveled = 0.0;

        for (Int32 index = 1; index < points.Count; index++)
        {
            Vector3Ex start = points[index - 1];
            Vector3Ex end = points[index];
            Vector3Ex delta = end - start;
            Double segmentLength = delta.Length;
            if (segmentLength < 0.0001)
            {
                continue;
            }

            Vector3Ex direction = delta / segmentLength;
            Double localDistance = 0.0;
            while (localDistance < segmentLength)
            {
                Double phase = (traveled + localDistance) % cycleLength;
                Double remaining = phase < dashLength ? dashLength - phase : cycleLength - phase;
                Double nextDistance = Math.Min(segmentLength, localDistance + remaining);
                if (phase < dashLength)
                {
                    AddLine(start + (direction * localDistance), start + (direction * nextDistance), color, lineVertices);
                }

                localDistance = nextDistance;
            }

            traveled += segmentLength;
        }
    }

    private static void AddFadedTrail(
        IReadOnlyList<Vector3Ex> points,
        Vector4 color,
        List<SceneVertex> lineVertices,
        Int32 step,
        Int32 visiblePointCount)
    {
        if (points.Count < 2 || visiblePointCount < 2)
        {
            return;
        }

        Int32 stride = Math.Max(step, 1);
        Int32 startIndex = Math.Max(points.Count - visiblePointCount, 0);
        Int32 previousIndex = startIndex;
        Int32 lastIndex = points.Count - 1;

        for (Int32 index = startIndex + stride; index < points.Count; index += stride)
        {
            AddFadedTrailSegment(points, previousIndex, index, lastIndex, color, lineVertices);
            previousIndex = index;
        }

        if (previousIndex != lastIndex)
        {
            AddFadedTrailSegment(points, previousIndex, lastIndex, lastIndex, color, lineVertices);
        }
    }

    private static void AddFadedTrailSegment(
        IReadOnlyList<Vector3Ex> points,
        Int32 startIndex,
        Int32 endIndex,
        Int32 lastIndex,
        Vector4 color,
        List<SceneVertex> lineVertices)
    {
        Double normalizedAge = lastIndex <= 0 ? 1.0 : (Double)endIndex / lastIndex;
        Single alpha = (Single)Math.Clamp(Math.Pow(normalizedAge, 1.8) * 0.96, 0.04, 0.96);
        AddLine(points[startIndex], points[endIndex], new Vector4(color.X * alpha, color.Y * alpha, color.Z * alpha, 1.0f), lineVertices);
    }

    private static void AddPolyline(IReadOnlyList<Vector3Ex> points, Vector4 color, List<SceneVertex> lineVertices, Int32 step)
    {
        if (points.Count < 2)
        {
            return;
        }

        Int32 stride = Math.Max(step, 1);
        Int32 previousIndex = 0;
        for (Int32 index = stride; index < points.Count; index += stride)
        {
            AddLine(points[previousIndex], points[index], color, lineVertices);
            previousIndex = index;
        }

        if (previousIndex != points.Count - 1)
        {
            AddLine(points[previousIndex], points[points.Count - 1], color, lineVertices);
        }
    }

    private static List<Vector3Ex> GetLimitedTrajectoryPoints(IReadOnlyDictionary<Guid, List<Vector3Ex>> predictedTrajectories, Guid bodyId, Int32 pointCount)
    {
        if (!predictedTrajectories.TryGetValue(bodyId, out List<Vector3Ex>? sourcePoints))
        {
            return new List<Vector3Ex>();
        }

        if (sourcePoints.Count <= pointCount)
        {
            return sourcePoints;
        }

        return sourcePoints.GetRange(0, pointCount);
    }

    private static List<Vector3Ex> GetDisplayTrajectoryPoints(
        IReadOnlyDictionary<Guid, List<Vector3Ex>> predictedTrajectories,
        Guid bodyId,
        Int32 pointCount,
        Int32 stride)
    {
        List<Vector3Ex> limitedPoints = GetLimitedTrajectoryPoints(predictedTrajectories, bodyId, pointCount);
        if (stride <= 1 || limitedPoints.Count <= 2)
        {
            return limitedPoints;
        }

        List<Vector3Ex> displayPoints = new List<Vector3Ex>((limitedPoints.Count / stride) + 2);
        for (Int32 index = 0; index < limitedPoints.Count; index += stride)
        {
            displayPoints.Add(limitedPoints[index]);
        }

        if (!displayPoints[displayPoints.Count - 1].Equals(limitedPoints[limitedPoints.Count - 1]))
        {
            displayPoints.Add(limitedPoints[limitedPoints.Count - 1]);
        }

        return displayPoints;
    }

    private static Int32 ComputeTrailVisiblePointCount(Int32 totalPointCount, Int32 bodyCount, Double trailVisibilityFactor)
    {
        if (totalPointCount <= 2)
        {
            return totalPointCount;
        }

        Int32 basePointCount = bodyCount >= 80 ? 320 : bodyCount >= 40 ? 520 : bodyCount >= 24 ? 760 : bodyCount >= 14 ? 1400 : 2200;
        Double factor = Math.Clamp(trailVisibilityFactor, 0.2, 24.0);
        Double scaledFactor = factor <= 1.0 ? factor : factor * factor * 1.15;
        Int32 visiblePointCount = (Int32)Math.Round(basePointCount * scaledFactor);
        return Math.Clamp(visiblePointCount, 2, totalPointCount);
    }

    private static Vector4 GetLightRayColor(LightSnapshot light, Int32 lightIndex)
    {
        Vector4 baseColor = ParseColor(light.ColorHex, 0.96f);
        Vector4 accentColor;
        if ((lightIndex % 2) == 0)
        {
            accentColor = new Vector4(1.0f, 0.97f, 0.74f, 1.0f);
        }
        else
        {
            accentColor = new Vector4(0.82f, 0.97f, 1.0f, 1.0f);
        }

        return new Vector4(
            Math.Min((baseColor.X * 0.62f) + (accentColor.X * 0.38f), 1.0f),
            Math.Min((baseColor.Y * 0.62f) + (accentColor.Y * 0.38f), 1.0f),
            Math.Min((baseColor.Z * 0.62f) + (accentColor.Z * 0.38f), 1.0f),
            1.0f);
    }

    private static void AddLine(Vector3Ex start, Vector3Ex end, Vector4 color, List<SceneVertex> lineVertices)
    {
        lineVertices.Add(new SceneVertex(ToVector3(start), color));
        lineVertices.Add(new SceneVertex(ToVector3(end), color));
    }

    private static IReadOnlyList<BodySnapshot> GetPreviewBodies(IReadOnlyList<BodySnapshot> bodies, Guid? selectedBodyId, Int32 maxCount)
    {
        List<BodySnapshot> orderedBodies = new List<BodySnapshot>(bodies);
        orderedBodies.Sort((left, right) =>
        {
            if (selectedBodyId.HasValue)
            {
                Boolean leftSelected = left.Id == selectedBodyId.Value;
                Boolean rightSelected = right.Id == selectedBodyId.Value;
                if (leftSelected && !rightSelected)
                {
                    return -1;
                }

                if (!leftSelected && rightSelected)
                {
                    return 1;
                }
            }

            return right.Mass.CompareTo(left.Mass);
        });

        if (orderedBodies.Count <= maxCount)
        {
            return orderedBodies;
        }

        return orderedBodies.GetRange(0, maxCount);
    }

    private static IReadOnlyList<LightSnapshot> GetPreviewLights(IReadOnlyList<LightSnapshot> lights, Guid? selectedLightId, Int32 maxCount)
    {
        List<LightSnapshot> orderedLights = new List<LightSnapshot>(lights);
        orderedLights.Sort((left, right) =>
        {
            if (selectedLightId.HasValue)
            {
                Boolean leftSelected = left.Id == selectedLightId.Value;
                Boolean rightSelected = right.Id == selectedLightId.Value;
                if (leftSelected && !rightSelected)
                {
                    return -1;
                }

                if (!leftSelected && rightSelected)
                {
                    return 1;
                }
            }

            return right.RayCount.CompareTo(left.RayCount);
        });

        if (orderedLights.Count <= maxCount)
        {
            return orderedLights;
        }

        return orderedLights.GetRange(0, maxCount);
    }

    private static Vector3Ex GetSceneCenter(SimulationSnapshot snapshot)
    {
        if (snapshot.Bodies.Count == 0 && snapshot.Lights.Count == 0)
        {
            return Vector3Ex.Zero;
        }

        Double totalWeight = 0.0;
        Vector3Ex accumulator = Vector3Ex.Zero;

        foreach (BodySnapshot body in snapshot.Bodies)
        {
            Double weight = Math.Max(body.Mass, 1.0);
            accumulator += body.Position * weight;
            totalWeight += weight;
        }

        foreach (LightSnapshot light in snapshot.Lights)
        {
            accumulator += light.Position * 20.0;
            totalWeight += 20.0;
        }

        return totalWeight < 0.0001 ? Vector3Ex.Zero : accumulator / totalWeight;
    }

    private static Double GetSceneRadius(SimulationSnapshot snapshot, Vector3Ex sceneCenter)
    {
        Double radius = 120.0;
        foreach (BodySnapshot body in snapshot.Bodies)
        {
            radius = Math.Max(radius, (body.Position - sceneCenter).Length + (body.Radius * 2.0));
        }

        foreach (LightSnapshot light in snapshot.Lights)
        {
            radius = Math.Max(radius, (light.Position - sceneCenter).Length + 24.0);
        }

        return radius;
    }

    public static Vector3 ToVector3(Vector3Ex value)
    {
        return new Vector3((Single)value.X, (Single)value.Y, (Single)value.Z);
    }

    public static Vector3Ex ToVector3Ex(Vector3 value)
    {
        return new Vector3Ex(value.X, value.Y, value.Z);
    }

    public static Vector4 ParseColor(String colorHex, Single alpha)
    {
        String value = String.IsNullOrWhiteSpace(colorHex) ? "#67D6C3" : colorHex.Trim();
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            value = value.Substring(1);
        }

        if (value.Length == 6 && UInt32.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out UInt32 packed))
        {
            Single red = (((packed >> 16) & 0xFF) / 255.0f) * alpha;
            Single green = (((packed >> 8) & 0xFF) / 255.0f) * alpha;
            Single blue = ((packed & 0xFF) / 255.0f) * alpha;
            return new Vector4(red, green, blue, 1.0f);
        }

        return new Vector4(0.40f * alpha, 0.84f * alpha, 0.76f * alpha, 1.0f);
    }
}

internal sealed class SceneGeometry
{
    public SceneGeometry(SceneVertex[] lineVertices, SceneVertex[] triangleVertices)
    {
        LineVertices = lineVertices;
        TriangleVertices = triangleVertices;
    }

    public SceneVertex[] LineVertices { get; }

    public SceneVertex[] TriangleVertices { get; }
}
