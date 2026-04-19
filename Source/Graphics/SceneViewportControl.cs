using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using nbod3d.App.Core;

namespace nbod3d.App.Graphics;

public sealed class SceneViewportControl : DrawingSurfaceControlBase
{
    private static readonly SceneGeometry EmptyGeometry = new SceneGeometry(Array.Empty<SceneVertex>(), Array.Empty<SceneVertex>());

    private readonly OrbitCamera _camera = new OrbitCamera();
    private readonly D3D11SceneRenderer _renderer = new D3D11SceneRenderer();
    private readonly Object _sceneBuildGate = new Object();
    private SimulationSnapshot _snapshot = new SimulationSnapshot(0.0, 0.0, 0.0, 0.0, 0.0, 0, 0, 0, 0.0, Array.Empty<BodySnapshot>(), Array.Empty<LightSnapshot>());
    private SceneRenderOptions _options = new SceneRenderOptions();
    private Guid? _selectedBodyId;
    private Guid? _selectedLightId;
    private String _rendererInfo = String.Empty;
    private SceneGeometry _cachedGeometry = EmptyGeometry;
    private Int32 _sceneBuildRequestedVersion;
    private Int32 _sceneBuildCompletedVersion;
    private Boolean _sceneBuildRunning;
    private IReadOnlyDictionary<Guid, List<Vector3Ex>> _cachedPredictedTrajectories = new Dictionary<Guid, List<Vector3Ex>>();
    private IReadOnlyDictionary<Guid, List<List<Vector3Ex>>> _cachedLightRays = new Dictionary<Guid, List<List<Vector3Ex>>>();
    private Int32 _cachedPredictionSignature;
    private Int32 _cachedPredictionStepCount;
    private Double _cachedPredictionTimeSeconds = Double.NaN;
    private Int32 _cachedLightRaySignature;
    private Double _cachedLightRayTimeSeconds = Double.NaN;

    public String RendererInfo
    {
        get
        {
            return _rendererInfo;
        }
        private set
        {
            _rendererInfo = value;
        }
    }

    public void SetScene(SimulationSnapshot snapshot, SceneRenderOptions options, Guid? selectedBodyId, Guid? selectedLightId)
    {
        _snapshot = snapshot;
        _options = options;
        _selectedBodyId = selectedBodyId;
        _selectedLightId = selectedLightId;
        Interlocked.Increment(ref _sceneBuildRequestedVersion);
        QueueSceneBuild();
        RequestRender();
    }

    public void Orbit(Double yawDelta, Double pitchDelta)
    {
        _camera.Orbit(yawDelta, pitchDelta);
        RequestRender();
    }

    public void Pan(Double horizontalDelta, Double verticalDelta)
    {
        _camera.Pan(horizontalDelta, verticalDelta);
        RequestRender();
    }

    public void Zoom(Double delta)
    {
        _camera.Zoom(delta);
        RequestRender();
    }

    public void MoveRelative(Double rightAmount, Double upAmount, Double forwardAmount)
    {
        _camera.MoveRelative(rightAmount, upAmount, forwardAmount);
        RequestRender();
    }

    public void FocusSelectionOrScene(SceneCameraPreset preset)
    {
        if (_selectedBodyId.HasValue)
        {
            for (Int32 index = 0; index < _snapshot.Bodies.Count; index++)
            {
                BodySnapshot body = _snapshot.Bodies[index];
                if (body.Id == _selectedBodyId.Value)
                {
                    _camera.Focus(SceneGeometryBuilder.ToVector3(body.Position), Math.Max(body.Radius * 9.0, 80.0));
                    RequestRender();
                    return;
                }
            }
        }

        if (_selectedLightId.HasValue)
        {
            for (Int32 index = 0; index < _snapshot.Lights.Count; index++)
            {
                LightSnapshot light = _snapshot.Lights[index];
                if (light.Id == _selectedLightId.Value)
                {
                    _camera.Focus(SceneGeometryBuilder.ToVector3(light.Position), Math.Max(light.Radius * 16.0, 90.0));
                    RequestRender();
                    return;
                }
            }
        }

        Vector3Ex sceneCenter = GetSceneCenter();
        Double sceneRadius = GetSceneRadius(sceneCenter);
        Double distance = Math.Max(sceneRadius * preset.DistanceFactor, preset.MinimumDistance);
        _camera.Focus(SceneGeometryBuilder.ToVector3(sceneCenter), distance, preset.Yaw, preset.Pitch);
        RequestRender();
    }

    public ScenePickResult Pick(Point point)
    {
        Double bestScore = Double.MaxValue;
        ScenePickResult bestResult = new ScenePickResult(ScenePickKind.None, null, null, Vector3Ex.Zero);

        for (Int32 index = 0; index < _snapshot.Bodies.Count; index++)
        {
            BodySnapshot body = _snapshot.Bodies[index];
            if (!TryProjectSphere(body.Position, body.Radius, out Vector2 center, out Single radius, out Single depth))
            {
                continue;
            }

            Double distance = Vector2.Distance(center, new Vector2((Single)point.X, (Single)point.Y));
            Double threshold = Math.Max(radius + 10.0f, 14.0f);
            if (distance > threshold)
            {
                continue;
            }

            Double score = distance + (depth * 50.0);
            if (score < bestScore)
            {
                bestScore = score;
                bestResult = new ScenePickResult(ScenePickKind.Body, body.Id, null, body.Position);
            }
        }

        for (Int32 index = 0; index < _snapshot.Lights.Count; index++)
        {
            LightSnapshot light = _snapshot.Lights[index];
            if (!TryProjectSphere(light.Position, Math.Max(light.Radius, 4.0), out Vector2 center, out Single radius, out Single depth))
            {
                continue;
            }

            Double distance = Vector2.Distance(center, new Vector2((Single)point.X, (Single)point.Y));
            Double threshold = Math.Max(radius + 12.0f, 16.0f);
            if (distance > threshold)
            {
                continue;
            }

            Double score = distance + (depth * 50.0);
            if (score < bestScore)
            {
                bestScore = score;
                bestResult = new ScenePickResult(ScenePickKind.Light, null, light.Id, light.Position);
            }
        }

        return bestResult;
    }

    public Boolean TryGetPlaneIntersection(Point point, Double planeZ, out Vector3Ex result)
    {
        result = Vector3Ex.Zero;
        if (Bounds.Width <= 0.0 || Bounds.Height <= 0.0)
        {
            return false;
        }

        Ray3 ray = _camera.CreateRay((Single)Bounds.Width, (Single)Bounds.Height, new Vector2((Single)point.X, (Single)point.Y));
        Vector3Ex origin = SceneGeometryBuilder.ToVector3Ex(ray.Origin);
        Vector3Ex direction = SceneGeometryBuilder.ToVector3Ex(ray.Direction);
        return SimulationPreview.TryIntersectPlane(origin, direction, planeZ, out result);
    }

    protected override void OnGraphicsInitialized(Boolean success, String info)
    {
        RendererInfo = info;
    }

    protected override (Boolean success, String info) InitializeGraphicsResources(Compositor compositor, CompositionDrawingSurface drawingSurface, ICompositionGpuInterop interop)
    {
        return _renderer.Initialize(drawingSurface, interop);
    }

    protected override void FreeGraphicsResources()
    {
        _renderer.Dispose();
    }

    protected override void RenderFrame(PixelSize pixelSize)
    {
        Matrix4x4 view = _camera.CreateViewMatrix();
        Matrix4x4 projection = _camera.CreateProjectionMatrix(pixelSize.Width, pixelSize.Height);
        _renderer.Render(pixelSize, _cachedGeometry, view, projection);
    }

    private void QueueSceneBuild()
    {
        lock (_sceneBuildGate)
        {
            if (_sceneBuildRunning)
            {
                return;
            }

            _sceneBuildRunning = true;
        }

        _ = Task.Run(BuildSceneLoopAsync);
    }

    private Task BuildSceneLoopAsync()
    {
        try
        {
            while (true)
            {
                Int32 targetVersion = Volatile.Read(ref _sceneBuildRequestedVersion);
                if (targetVersion == Volatile.Read(ref _sceneBuildCompletedVersion))
                {
                    lock (_sceneBuildGate)
                    {
                        if (targetVersion == Volatile.Read(ref _sceneBuildRequestedVersion))
                        {
                            _sceneBuildRunning = false;
                            return Task.CompletedTask;
                        }
                    }

                    continue;
                }

                SimulationSnapshot snapshot = _snapshot;
                SceneRenderOptions options = _options;
                Guid? selectedBodyId = _selectedBodyId;
                Guid? selectedLightId = _selectedLightId;

                SceneGeometry geometry = PrepareSceneGeometry(snapshot, options, selectedBodyId, selectedLightId);
                _cachedGeometry = geometry;
                Volatile.Write(ref _sceneBuildCompletedVersion, targetVersion);
                Dispatcher.UIThread.Post(RequestRender, DispatcherPriority.Background);
            }
        }
        finally
        {
            Boolean shouldRestart;
            lock (_sceneBuildGate)
            {
                _sceneBuildRunning = false;
                shouldRestart = Volatile.Read(ref _sceneBuildCompletedVersion) != Volatile.Read(ref _sceneBuildRequestedVersion);
            }

            if (shouldRestart)
            {
                QueueSceneBuild();
            }
        }

        return Task.CompletedTask;
    }

    private SceneGeometry PrepareSceneGeometry(
        SimulationSnapshot snapshot,
        SceneRenderOptions options,
        Guid? selectedBodyId,
        Guid? selectedLightId)
    {
        IReadOnlyDictionary<Guid, List<Vector3Ex>> trajectories = GetPredictedTrajectories(snapshot, options, selectedBodyId);
        IReadOnlyDictionary<Guid, List<List<Vector3Ex>>> lightRays = GetPredictedLightRays(snapshot, options, selectedLightId);
        return SceneGeometryBuilder.Build(snapshot, options, selectedBodyId, selectedLightId, trajectories, lightRays);
    }

    private IReadOnlyDictionary<Guid, List<Vector3Ex>> GetPredictedTrajectories(
        SimulationSnapshot snapshot,
        SceneRenderOptions options,
        Guid? selectedBodyId)
    {
        if (!options.ShowFuture && !options.ShowStraights)
        {
            return new Dictionary<Guid, List<Vector3Ex>>();
        }

        Int32 straightStepCount = options.ShowStraights ? SceneGeometryBuilder.ComputeStraightStepCount(snapshot) : 0;
        Int32 futureStepCount = options.ShowFuture ? SceneGeometryBuilder.ComputeFutureStepCount(snapshot, options) : 0;
        Int32 targetStepCount = Math.Max(straightStepCount, futureStepCount);
        if (targetStepCount <= 0)
        {
            return new Dictionary<Guid, List<Vector3Ex>>();
        }

        IReadOnlyList<Guid> trackedBodyIds = BuildTrackedBodyIds(snapshot.Bodies, options.ShowStraights || futureStepCount > 0);
        Int32 signature = BuildPredictionSignature(snapshot, targetStepCount, trackedBodyIds);
        Double refreshIntervalSeconds = snapshot.Bodies.Count >= 480 ? 0.96 : snapshot.Bodies.Count >= 320 ? 0.84 : snapshot.Bodies.Count >= 160 ? 0.78 : snapshot.Bodies.Count >= 80 ? 0.75 : snapshot.Bodies.Count >= 40 ? 0.52 : snapshot.Bodies.Count >= 24 ? 0.36 : snapshot.Bodies.Count >= 14 ? 0.22 : 0.10;
        Double elapsedTime = Double.IsNaN(_cachedPredictionTimeSeconds) ? Double.MaxValue : Math.Abs(snapshot.TimeSeconds - _cachedPredictionTimeSeconds);
        if (signature != _cachedPredictionSignature || targetStepCount != _cachedPredictionStepCount || elapsedTime >= refreshIntervalSeconds)
        {
            _cachedPredictedTrajectories = SimulationPreview.BuildBodyTrajectories(snapshot, targetStepCount, trackedBodyIds);
            _cachedPredictionSignature = signature;
            _cachedPredictionStepCount = targetStepCount;
            _cachedPredictionTimeSeconds = snapshot.TimeSeconds;
        }

        return _cachedPredictedTrajectories;
    }

    private IReadOnlyDictionary<Guid, List<List<Vector3Ex>>> GetPredictedLightRays(
        SimulationSnapshot snapshot,
        SceneRenderOptions options,
        Guid? selectedLightId)
    {
        if (!options.ShowLights || snapshot.Lights.Count == 0)
        {
            return new Dictionary<Guid, List<List<Vector3Ex>>>();
        }

        IReadOnlyList<LightSnapshot> previewLights = snapshot.Lights;
        Int32 signature = BuildLightRaySignature(snapshot, previewLights);
        Double refreshIntervalSeconds = snapshot.Bodies.Count >= 480 ? 1.45 : snapshot.Bodies.Count >= 320 ? 1.28 : snapshot.Bodies.Count >= 160 ? 1.18 : snapshot.Bodies.Count >= 80 ? 1.10 : snapshot.Bodies.Count >= 40 ? 0.78 : snapshot.Bodies.Count >= 24 ? 0.56 : snapshot.Bodies.Count >= 14 ? 0.38 : 0.20;
        Double elapsedTime = Double.IsNaN(_cachedLightRayTimeSeconds) ? Double.MaxValue : Math.Abs(snapshot.TimeSeconds - _cachedLightRayTimeSeconds);
        if (signature == _cachedLightRaySignature && elapsedTime < refreshIntervalSeconds)
        {
            return _cachedLightRays;
        }

        Dictionary<Guid, List<List<Vector3Ex>>> lightRayMap = new Dictionary<Guid, List<List<Vector3Ex>>>(previewLights.Count);
        Int32 bodyCount = snapshot.Bodies.Count;
        Int32 lightRayCount = bodyCount >= 320 ? 5 : bodyCount >= 160 ? 6 : bodyCount >= 24 ? 8 : bodyCount >= 14 ? 18 : 48;
        Int32 lightRayStepCount = bodyCount >= 320 ? Math.Min(snapshot.LightRayStepCount, 120) : bodyCount >= 160 ? Math.Min(snapshot.LightRayStepCount, 140) : bodyCount >= 24 ? Math.Min(snapshot.LightRayStepCount, 180) : bodyCount >= 14 ? Math.Min(snapshot.LightRayStepCount, 320) : snapshot.LightRayStepCount;
        List<List<Vector3Ex>>[] rayCollections = new List<List<Vector3Ex>>[previewLights.Count];
        Parallel.For(0, previewLights.Count, (Int32 index) =>
        {
            LightSnapshot light = previewLights[index];
            rayCollections[index] = SimulationPreview.BuildLightRays(light, snapshot, Math.Min(light.RayCount, lightRayCount), lightRayStepCount);
        });

        for (Int32 index = 0; index < previewLights.Count; index++)
        {
            lightRayMap[previewLights[index].Id] = rayCollections[index];
        }

        _cachedLightRays = lightRayMap;
        _cachedLightRaySignature = signature;
        _cachedLightRayTimeSeconds = snapshot.TimeSeconds;
        return _cachedLightRays;
    }

    private static IReadOnlyList<Guid> BuildTrackedBodyIds(IReadOnlyList<BodySnapshot> bodies, Boolean includeBodies)
    {
        if (!includeBodies)
        {
            return Array.Empty<Guid>();
        }

        List<Guid> trackedBodyIds = new List<Guid>(bodies.Count);
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            trackedBodyIds.Add(bodies[index].Id);
        }

        return trackedBodyIds;
    }

    private static Int32 BuildPredictionSignature(SimulationSnapshot snapshot, Int32 targetStepCount, IReadOnlyList<Guid> trackedBodyIds)
    {
        HashCode hashCode = new HashCode();
        hashCode.Add(snapshot.Bodies.Count);
        hashCode.Add(targetStepCount);
        hashCode.Add(snapshot.SpaceCurvatureStrength);
        hashCode.Add(snapshot.SpaceSofteningFactor);
        hashCode.Add(snapshot.PredictionTimeStep);
        for (Int32 index = 0; index < trackedBodyIds.Count; index++)
        {
            hashCode.Add(trackedBodyIds[index]);
        }

        for (Int32 index = 0; index < snapshot.Bodies.Count; index++)
        {
            BodySnapshot body = snapshot.Bodies[index];
            hashCode.Add(body.Id);
            hashCode.Add(Math.Round(body.Mass, 6));
            hashCode.Add(Math.Round(body.Radius, 3));
        }

        return hashCode.ToHashCode();
    }

    private static Int32 BuildLightRaySignature(SimulationSnapshot snapshot, IReadOnlyList<LightSnapshot> previewLights)
    {
        HashCode hashCode = new HashCode();
        hashCode.Add(snapshot.Bodies.Count);
        hashCode.Add(snapshot.SpaceCurvatureStrength);
        hashCode.Add(snapshot.SpaceSofteningFactor);
        hashCode.Add(snapshot.LightBendStrength);
        hashCode.Add(snapshot.LightRayStepDistance);
        hashCode.Add(snapshot.LightRayStepCount);
        for (Int32 index = 0; index < snapshot.Bodies.Count; index++)
        {
            BodySnapshot body = snapshot.Bodies[index];
            hashCode.Add(body.Id);
            hashCode.Add(Math.Round(body.Mass, 6));
            hashCode.Add(Math.Round(body.Radius, 3));
        }

        for (Int32 index = 0; index < previewLights.Count; index++)
        {
            LightSnapshot light = previewLights[index];
            hashCode.Add(light.Id);
            hashCode.Add(light.RayCount);
            hashCode.Add(Math.Round(light.Radius, 3));
        }

        return hashCode.ToHashCode();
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

    private Boolean TryProjectSphere(Vector3Ex worldPosition, Double radius, out Vector2 center, out Single projectedRadius, out Single depth)
    {
        center = Vector2.Zero;
        projectedRadius = 0.0f;
        depth = 0.0f;
        if (Bounds.Width <= 0.0 || Bounds.Height <= 0.0)
        {
            return false;
        }

        Matrix4x4 viewProjection = _camera.CreateViewMatrix() * _camera.CreateProjectionMatrix((Single)Bounds.Width, (Single)Bounds.Height);
        if (!TryProject(SceneGeometryBuilder.ToVector3(worldPosition), viewProjection, out Vector2 projectedCenter, out Single projectedDepth))
        {
            return false;
        }

        if (!TryProject(SceneGeometryBuilder.ToVector3(worldPosition) + (_camera.Right * (Single)radius), viewProjection, out Vector2 radiusPoint, out _))
        {
            return false;
        }

        center = projectedCenter;
        projectedRadius = Vector2.Distance(projectedCenter, radiusPoint);
        depth = projectedDepth;
        return true;
    }

    private Boolean TryProject(Vector3 world, Matrix4x4 viewProjection, out Vector2 screen, out Single depth)
    {
        screen = Vector2.Zero;
        depth = 0.0f;
        Vector4 clip = Vector4.Transform(new Vector4(world, 1.0f), viewProjection);
        if (clip.W <= 0.0001f)
        {
            return false;
        }

        Vector3 normalized = new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
        screen = new Vector2(
            ((normalized.X + 1.0f) * 0.5f) * (Single)Bounds.Width,
            ((1.0f - normalized.Y) * 0.5f) * (Single)Bounds.Height);
        depth = normalized.Z;
        return true;
    }

    private Vector3Ex GetSceneCenter()
    {
        if (_snapshot.Bodies.Count == 0 && _snapshot.Lights.Count == 0)
        {
            return Vector3Ex.Zero;
        }

        Double totalWeight = 0.0;
        Vector3Ex accumulator = Vector3Ex.Zero;

        for (Int32 index = 0; index < _snapshot.Bodies.Count; index++)
        {
            BodySnapshot body = _snapshot.Bodies[index];
            Double weight = Math.Max(body.Mass, 1.0);
            accumulator += body.Position * weight;
            totalWeight += weight;
        }

        for (Int32 index = 0; index < _snapshot.Lights.Count; index++)
        {
            LightSnapshot light = _snapshot.Lights[index];
            accumulator += light.Position * 20.0;
            totalWeight += 20.0;
        }

        return totalWeight < 0.0001 ? Vector3Ex.Zero : accumulator / totalWeight;
    }

    private Double GetSceneRadius(Vector3Ex sceneCenter)
    {
        Double radius = 120.0;

        for (Int32 index = 0; index < _snapshot.Bodies.Count; index++)
        {
            BodySnapshot body = _snapshot.Bodies[index];
            radius = Math.Max(radius, (body.Position - sceneCenter).Length + (body.Radius * 2.0));
        }

        for (Int32 index = 0; index < _snapshot.Lights.Count; index++)
        {
            LightSnapshot light = _snapshot.Lights[index];
            radius = Math.Max(radius, (light.Position - sceneCenter).Length + 24.0);
        }

        return radius;
    }
}
