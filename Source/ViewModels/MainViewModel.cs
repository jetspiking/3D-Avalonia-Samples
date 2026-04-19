using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using nbod3d.App.Commands;
using nbod3d.App.Core;
using nbod3d.App.Graphics;
using nbod3d.App.Models;

namespace nbod3d.App.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private enum PlacementMode
    {
        None,
        Body,
        Light
    }

    private sealed class RosetteGroupPlan
    {
        public RosetteGroupPlan(
            String prefix,
            String colorHex,
            Int32 count,
            Double bodyMass,
            Double bodyRadius,
            Double orbitRadius,
            Vector3Ex planeNormal,
            Double directionSign,
            Double phaseOffset,
            Double speedScale)
        {
            Prefix = prefix;
            ColorHex = colorHex;
            Count = count;
            BodyMass = bodyMass;
            BodyRadius = bodyRadius;
            OrbitRadius = orbitRadius;
            PlaneNormal = planeNormal;
            DirectionSign = directionSign;
            PhaseOffset = phaseOffset;
            SpeedScale = speedScale;
        }

        public String Prefix { get; }

        public String ColorHex { get; }

        public Int32 Count { get; }

        public Double BodyMass { get; }

        public Double BodyRadius { get; }

        public Double OrbitRadius { get; }

        public Vector3Ex PlaneNormal { get; }

        public Double DirectionSign { get; }

        public Double PhaseOffset { get; }

        public Double SpeedScale { get; }

        public Int32 StartIndex { get; set; }
    }

    private sealed class RosettePetalPlan
    {
        public RosettePetalPlan(
            String name,
            String colorHex,
            Double bodyMass,
            Double bodyRadius,
            Double startRadius,
            Double heightOffset,
            Double eccentricity,
            Vector3Ex radialDirection,
            Vector3Ex planeNormal,
            Double directionSign,
            Double speedScale)
        {
            Name = name;
            ColorHex = colorHex;
            BodyMass = bodyMass;
            BodyRadius = bodyRadius;
            StartRadius = startRadius;
            HeightOffset = heightOffset;
            Eccentricity = eccentricity;
            RadialDirection = radialDirection;
            PlaneNormal = planeNormal;
            DirectionSign = directionSign;
            SpeedScale = speedScale;
        }

        public String Name { get; }

        public String ColorHex { get; }

        public Double BodyMass { get; }

        public Double BodyRadius { get; }

        public Double StartRadius { get; }

        public Double HeightOffset { get; }

        public Double Eccentricity { get; }

        public Vector3Ex RadialDirection { get; }

        public Vector3Ex PlaneNormal { get; }

        public Double DirectionSign { get; }

        public Double SpeedScale { get; }

        public Int32 BodyIndex { get; set; }
    }

    private readonly SimulationEngine _engine = new SimulationEngine();
    private readonly Object _engineGate = new Object();
    private readonly DispatcherTimer _publishTimer;
    private SimulationSnapshot _snapshot = new SimulationSnapshot(0.0, 0.0, 0.0, 0.0, 0.0, 0, 0, 0, 0.0, Array.Empty<BodySnapshot>(), Array.Empty<LightSnapshot>());
    private BodyEditorModel _bodyEditor = BodyEditorModel.CreateDefault();
    private LightEditorModel _lightEditor = LightEditorModel.CreateDefault();
    private BodyListItemModel? _selectedBodyItem;
    private LightListItemModel? _selectedLightItem;
    private Boolean _isRunning;
    private Int32 _liveRefreshCounter;
    private Double _simulationSpeed = 1.0;
    private Double _futurePlotScale = 0.0;
    private Double _trailVisibilityScale = 1.0;
    private Boolean _showGrid;
    private Boolean _showField;
    private Boolean _showTrails;
    private Boolean _showStraights;
    private Boolean _showFuture;
    private Boolean _showLights;
    private String _statusText = "Ready";
    private PlacementMode _placementMode;
    private SceneCameraPreset _sceneCameraPreset = new SceneCameraPreset(0.0, -1.52, 2.45, 2600.0);
    private CancellationTokenSource? _simulationCancellationSource;
    private Task? _simulationTask;

    public MainViewModel()
    {
        Bodies = new ObservableCollection<BodyListItemModel>();
        Lights = new ObservableCollection<LightListItemModel>();
        TogglePlayCommand = new RelayCommand(TogglePlay);
        StepCommand = new RelayCommand(StepOnce);
        LoadBaseScenarioCommand = new RelayCommand(LoadBaseScenario);
        LoadHecticScenarioCommand = new RelayCommand(LoadHecticScenario);
        LoadRosetteScenarioCommand = new RelayCommand(LoadRosetteScenario);
        FocusCommand = new RelayCommand(RequestFocus);
        NewBodyCommand = new RelayCommand(NewBodyDraft);
        AddBodyCommand = new RelayCommand(AddBodyFromEditor);
        SaveBodyCommand = new RelayCommand(SaveSelectedBody, () => SelectedBodyId.HasValue);
        DeleteBodyCommand = new RelayCommand(DeleteSelectedBody, () => SelectedBodyId.HasValue);
        PlaceBodyCommand = new RelayCommand(BeginPlaceBody);
        NewLightCommand = new RelayCommand(NewLightDraft);
        AddLightCommand = new RelayCommand(AddLightFromEditor);
        SaveLightCommand = new RelayCommand(SaveSelectedLight, () => SelectedLightId.HasValue);
        DeleteLightCommand = new RelayCommand(DeleteSelectedLight, () => SelectedLightId.HasValue);
        PlaceLightCommand = new RelayCommand(BeginPlaceLight);
        DeleteSelectionCommand = new RelayCommand(DeleteSelection, () => SelectedBodyId.HasValue || SelectedLightId.HasValue);

        _publishTimer = new DispatcherTimer();
        _publishTimer.Interval = TimeSpan.FromMilliseconds(16.0);
        _publishTimer.Tick += OnPublishTick;

        LoadRosetteScenario();
    }

    public event EventHandler? FocusRequested;

    public ObservableCollection<BodyListItemModel> Bodies { get; }

    public ObservableCollection<LightListItemModel> Lights { get; }

    public RelayCommand TogglePlayCommand { get; }

    public RelayCommand StepCommand { get; }

    public RelayCommand LoadBaseScenarioCommand { get; }

    public RelayCommand LoadHecticScenarioCommand { get; }

    public RelayCommand LoadRosetteScenarioCommand { get; }

    public RelayCommand FocusCommand { get; }

    public RelayCommand NewBodyCommand { get; }

    public RelayCommand AddBodyCommand { get; }

    public RelayCommand SaveBodyCommand { get; }

    public RelayCommand DeleteBodyCommand { get; }

    public RelayCommand PlaceBodyCommand { get; }

    public RelayCommand NewLightCommand { get; }

    public RelayCommand AddLightCommand { get; }

    public RelayCommand SaveLightCommand { get; }

    public RelayCommand DeleteLightCommand { get; }

    public RelayCommand PlaceLightCommand { get; }

    public RelayCommand DeleteSelectionCommand { get; }

    public SimulationSnapshot Snapshot
    {
        get
        {
            return _snapshot;
        }
    }

    public BodyEditorModel BodyEditor
    {
        get
        {
            return _bodyEditor;
        }
        set
        {
            SetProperty(ref _bodyEditor, value);
        }
    }

    public LightEditorModel LightEditor
    {
        get
        {
            return _lightEditor;
        }
        set
        {
            SetProperty(ref _lightEditor, value);
        }
    }

    public BodyListItemModel? SelectedBodyItem
    {
        get
        {
            return _selectedBodyItem;
        }
        set
        {
            if (!SetProperty(ref _selectedBodyItem, value))
            {
                return;
            }

            if (value is not null)
            {
                SelectBody(value.Id);
            }
            else
            {
                OnPropertyChanged(nameof(SelectedBodyId));
                RaiseSelectionCommands();
            }
        }
    }

    public LightListItemModel? SelectedLightItem
    {
        get
        {
            return _selectedLightItem;
        }
        set
        {
            if (!SetProperty(ref _selectedLightItem, value))
            {
                return;
            }

            if (value is not null)
            {
                SelectLight(value.Id);
            }
            else
            {
                OnPropertyChanged(nameof(SelectedLightId));
                RaiseSelectionCommands();
            }
        }
    }

    public Guid? SelectedBodyId
    {
        get
        {
            return _selectedBodyItem?.Id;
        }
    }

    public Guid? SelectedLightId
    {
        get
        {
            return _selectedLightItem?.Id;
        }
    }

    public Boolean IsRunning
    {
        get
        {
            return _isRunning;
        }
        set
        {
            if (SetProperty(ref _isRunning, value))
            {
                if (_isRunning)
                {
                    StartSimulationLoop();
                    _publishTimer.Start();
                }
                else
                {
                    _publishTimer.Stop();
                    StopSimulationLoop();
                    PublishSnapshot(true);
                }

                OnPropertyChanged(nameof(PlayPauseText));
                UpdateStatus();
            }
        }
    }

    public Double SimulationSpeed
    {
        get
        {
            return _simulationSpeed;
        }
        set
        {
            if (SetProperty(ref _simulationSpeed, Math.Clamp(value, 0.1, 240.0)))
            {
                UpdateStatus();
            }
        }
    }

    public Double FuturePlotScale
    {
        get
        {
            return _futurePlotScale;
        }
        set
        {
            if (SetProperty(ref _futurePlotScale, Math.Clamp(value, 0.0, 12.0)))
            {
                OnPropertyChanged(nameof(RenderOptions));
                UpdateStatus();
            }
        }
    }

    public Double TrailVisibilityScale
    {
        get
        {
            return _trailVisibilityScale;
        }
        set
        {
            if (SetProperty(ref _trailVisibilityScale, Math.Clamp(value, 0.2, 24.0)))
            {
                OnPropertyChanged(nameof(RenderOptions));
                UpdateStatus();
            }
        }
    }

    public Boolean ShowGrid
    {
        get
        {
            return _showGrid;
        }
        set
        {
            if (SetProperty(ref _showGrid, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public Boolean ShowField
    {
        get
        {
            return _showField;
        }
        set
        {
            if (SetProperty(ref _showField, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public Boolean ShowTrails
    {
        get
        {
            return _showTrails;
        }
        set
        {
            if (SetProperty(ref _showTrails, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public Boolean ShowStraights
    {
        get
        {
            return _showStraights;
        }
        set
        {
            if (SetProperty(ref _showStraights, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public Boolean ShowFuture
    {
        get
        {
            return _showFuture;
        }
        set
        {
            if (SetProperty(ref _showFuture, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public Boolean ShowLights
    {
        get
        {
            return _showLights;
        }
        set
        {
            if (SetProperty(ref _showLights, value))
            {
                OnPropertyChanged(nameof(RenderOptions));
            }
        }
    }

    public String StatusText
    {
        get
        {
            return _statusText;
        }
        private set
        {
            SetProperty(ref _statusText, value);
        }
    }

    public String PlayPauseText
    {
        get
        {
            return IsRunning ? "Pause" : "Play";
        }
    }

    public SceneCameraPreset SceneCameraPreset
    {
        get
        {
            return _sceneCameraPreset;
        }
    }

    public Boolean IsPlacingBody
    {
        get
        {
            return _placementMode == PlacementMode.Body;
        }
    }

    public Boolean IsPlacingLight
    {
        get
        {
            return _placementMode == PlacementMode.Light;
        }
    }

    public String PlacementText
    {
        get
        {
            if (_placementMode == PlacementMode.Body)
            {
                return "Place body";
            }

            if (_placementMode == PlacementMode.Light)
            {
                return "Place light";
            }

            return "Inspect";
        }
    }

    public SceneRenderOptions RenderOptions
    {
        get
        {
            return new SceneRenderOptions
            {
                ShowGrid = ShowGrid,
                ShowField = ShowField,
                ShowTrails = ShowTrails,
                ShowStraights = false,
                ShowFuture = ShowFuture,
                ShowLights = ShowLights,
                FutureLookaheadFactor = FuturePlotScale,
                TrailVisibilityFactor = TrailVisibilityScale
            };
        }
    }

    public void ClearSelection()
    {
        _selectedBodyItem = null;
        _selectedLightItem = null;
        _placementMode = PlacementMode.None;
        OnPropertyChanged(nameof(SelectedBodyItem));
        OnPropertyChanged(nameof(SelectedLightItem));
        OnPropertyChanged(nameof(SelectedBodyId));
        OnPropertyChanged(nameof(SelectedLightId));
        OnPropertyChanged(nameof(IsPlacingBody));
        OnPropertyChanged(nameof(IsPlacingLight));
        OnPropertyChanged(nameof(PlacementText));
        RaiseSelectionCommands();
        UpdateStatus();
    }

    public void PlaceCurrentEditor(Vector3Ex position)
    {
        if (_placementMode == PlacementMode.Body)
        {
            BodyDefinition definition = BodyEditor.ToDefinition();
            definition.Id = Guid.NewGuid();
            definition.Position = position;
            Guid id;
            lock (_engineGate)
            {
                id = _engine.AddBody(definition);
            }

            PublishSnapshot(true);
            _placementMode = PlacementMode.None;
            SelectBody(id);
            UpdatePlacementState();
            return;
        }

        if (_placementMode == PlacementMode.Light)
        {
            LightDefinition definition = LightEditor.ToDefinition();
            definition.Id = Guid.NewGuid();
            definition.Position = position;
            Guid id;
            lock (_engineGate)
            {
                id = _engine.AddLight(definition);
            }

            PublishSnapshot(true);
            _placementMode = PlacementMode.None;
            SelectLight(id);
            UpdatePlacementState();
        }
    }

    public Double GetPlacementPlaneZ()
    {
        if (_placementMode == PlacementMode.Body)
        {
            return BodyEditor.ToDefinition().Position.Z;
        }

        if (_placementMode == PlacementMode.Light)
        {
            return LightEditor.ToDefinition().Position.Z;
        }

        if (SelectedBodyId.HasValue)
        {
            return BodyEditor.ToDefinition().Position.Z;
        }

        if (SelectedLightId.HasValue)
        {
            return LightEditor.ToDefinition().Position.Z;
        }

        return 0.0;
    }

    public void MoveSelectionTo(Vector3Ex position)
    {
        if (SelectedBodyId.HasValue)
        {
            BodyDefinition definition = BodyEditor.ToDefinition();
            definition.Id = SelectedBodyId.Value;
            definition.Position = position;
            lock (_engineGate)
            {
                _engine.UpdateBody(definition);
            }

            PublishSnapshot(true);
            SelectBody(definition.Id);
            return;
        }

        if (SelectedLightId.HasValue)
        {
            LightDefinition definition = LightEditor.ToDefinition();
            definition.Id = SelectedLightId.Value;
            definition.Position = position;
            lock (_engineGate)
            {
                _engine.UpdateLight(definition);
            }

            PublishSnapshot(true);
            SelectLight(definition.Id);
        }
    }

    public void SelectBody(Guid id)
    {
        BodySnapshot? snapshot = FindBody(id);
        if (snapshot is null)
        {
            return;
        }

        _placementMode = PlacementMode.None;
        _selectedLightItem = null;
        _selectedBodyItem = FindBodyListItem(id);
        BodyEditor = BodyEditorModel.FromSnapshot(snapshot);
        OnPropertyChanged(nameof(SelectedBodyItem));
        OnPropertyChanged(nameof(SelectedLightItem));
        OnPropertyChanged(nameof(SelectedBodyId));
        OnPropertyChanged(nameof(SelectedLightId));
        UpdatePlacementState();
        RaiseSelectionCommands();
        UpdateStatus();
    }

    public void SelectLight(Guid id)
    {
        LightSnapshot? snapshot = FindLight(id);
        if (snapshot is null)
        {
            return;
        }

        _placementMode = PlacementMode.None;
        _selectedBodyItem = null;
        _selectedLightItem = FindLightListItem(id);
        LightEditor = LightEditorModel.FromSnapshot(snapshot);
        OnPropertyChanged(nameof(SelectedBodyItem));
        OnPropertyChanged(nameof(SelectedLightItem));
        OnPropertyChanged(nameof(SelectedBodyId));
        OnPropertyChanged(nameof(SelectedLightId));
        UpdatePlacementState();
        RaiseSelectionCommands();
        UpdateStatus();
    }

    private void OnPublishTick(Object? sender, EventArgs e)
    {
        if (!IsRunning)
        {
            return;
        }

        _liveRefreshCounter++;
        Int32 viewportStride = Snapshot.Bodies.Count >= 24 ? 2 : 1;
        if ((_liveRefreshCounter % viewportStride) == 0)
        {
            PublishSnapshot((_liveRefreshCounter % 10) == 0);
        }
    }

    private void TogglePlay()
    {
        IsRunning = !IsRunning;
    }

    private void StepOnce()
    {
        lock (_engineGate)
        {
            _engine.Step((1.0 / 60.0) * SimulationSpeed);
        }

        PublishSnapshot(true);
    }

    private void RequestFocus()
    {
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void NewBodyDraft()
    {
        BodyEditor = BodyEditorModel.CreateDefault();
        _placementMode = PlacementMode.None;
        UpdatePlacementState();
    }

    private void AddBodyFromEditor()
    {
        BodyDefinition definition = BodyEditor.ToDefinition();
        definition.Id = Guid.NewGuid();
        Guid id;
        lock (_engineGate)
        {
            id = _engine.AddBody(definition);
        }

        PublishSnapshot(true);
        SelectBody(id);
    }

    private void SaveSelectedBody()
    {
        if (!SelectedBodyId.HasValue)
        {
            return;
        }

        BodyDefinition definition = BodyEditor.ToDefinition();
        definition.Id = SelectedBodyId.Value;
        Boolean updated;
        lock (_engineGate)
        {
            updated = _engine.UpdateBody(definition);
        }

        if (updated)
        {
            PublishSnapshot(true);
            SelectBody(definition.Id);
        }
    }

    private void DeleteSelectedBody()
    {
        if (!SelectedBodyId.HasValue)
        {
            return;
        }

        lock (_engineGate)
        {
            _engine.RemoveBody(SelectedBodyId.Value);
        }

        PublishSnapshot(true);
        ClearSelection();
    }

    private void BeginPlaceBody()
    {
        _placementMode = PlacementMode.Body;
        UpdatePlacementState();
    }

    private void NewLightDraft()
    {
        LightEditor = LightEditorModel.CreateDefault();
        _placementMode = PlacementMode.None;
        UpdatePlacementState();
    }

    private void AddLightFromEditor()
    {
        LightDefinition definition = LightEditor.ToDefinition();
        definition.Id = Guid.NewGuid();
        Guid id;
        lock (_engineGate)
        {
            id = _engine.AddLight(definition);
        }

        PublishSnapshot(true);
        SelectLight(id);
    }

    private void SaveSelectedLight()
    {
        if (!SelectedLightId.HasValue)
        {
            return;
        }

        LightDefinition definition = LightEditor.ToDefinition();
        definition.Id = SelectedLightId.Value;
        Boolean updated;
        lock (_engineGate)
        {
            updated = _engine.UpdateLight(definition);
        }

        if (updated)
        {
            PublishSnapshot(true);
            SelectLight(definition.Id);
        }
    }

    private void DeleteSelectedLight()
    {
        if (!SelectedLightId.HasValue)
        {
            return;
        }

        lock (_engineGate)
        {
            _engine.RemoveLight(SelectedLightId.Value);
        }

        PublishSnapshot(true);
        ClearSelection();
    }

    private void BeginPlaceLight()
    {
        _placementMode = PlacementMode.Light;
        UpdatePlacementState();
    }

    private void DeleteSelection()
    {
        if (SelectedBodyId.HasValue)
        {
            DeleteSelectedBody();
            return;
        }

        if (SelectedLightId.HasValue)
        {
            DeleteSelectedLight();
        }
    }

    private void RefreshCollections()
    {
        Guid? selectedBodyId = SelectedBodyId;
        Guid? selectedLightId = SelectedLightId;
        Bodies.Clear();
        foreach (BodySnapshot body in Snapshot.Bodies)
        {
            Bodies.Add(new BodyListItemModel(body));
        }

        Lights.Clear();
        foreach (LightSnapshot light in Snapshot.Lights)
        {
            Lights.Add(new LightListItemModel(light));
        }

        _selectedBodyItem = selectedBodyId.HasValue ? FindBodyListItem(selectedBodyId.Value) : null;
        _selectedLightItem = selectedLightId.HasValue ? FindLightListItem(selectedLightId.Value) : null;
        if (selectedBodyId.HasValue)
        {
            BodySnapshot? body = FindBody(selectedBodyId.Value);
            if (body is not null)
            {
                BodyEditor = BodyEditorModel.FromSnapshot(body);
            }
        }

        if (selectedLightId.HasValue)
        {
            LightSnapshot? light = FindLight(selectedLightId.Value);
            if (light is not null)
            {
                LightEditor = LightEditorModel.FromSnapshot(light);
            }
        }

        OnPropertyChanged(nameof(SelectedBodyItem));
        OnPropertyChanged(nameof(SelectedLightItem));
        OnPropertyChanged(nameof(SelectedBodyId));
        OnPropertyChanged(nameof(SelectedLightId));
        OnPropertyChanged(nameof(RenderOptions));
        RaiseSelectionCommands();
        UpdateStatus();
    }

    private void ApplySnapshot(SimulationSnapshot snapshot, Boolean refreshCollections)
    {
        SetProperty(ref _snapshot, snapshot, nameof(Snapshot));
        if (refreshCollections)
        {
            RefreshCollections();
        }
    }

    private void UpdatePlacementState()
    {
        OnPropertyChanged(nameof(IsPlacingBody));
        OnPropertyChanged(nameof(IsPlacingLight));
        OnPropertyChanged(nameof(PlacementText));
        UpdateStatus();
    }

    private void RaiseSelectionCommands()
    {
        SaveBodyCommand.RaiseCanExecuteChanged();
        DeleteBodyCommand.RaiseCanExecuteChanged();
        SaveLightCommand.RaiseCanExecuteChanged();
        DeleteLightCommand.RaiseCanExecuteChanged();
        DeleteSelectionCommand.RaiseCanExecuteChanged();
    }

    private void UpdateStatus()
    {
        String mode = IsRunning ? "Running" : "Paused";
        StatusText = mode
            + "  •  Rose"
            + "  •  Bodies " + Snapshot.Bodies.Count.ToString(CultureInfo.InvariantCulture)
            + "  •  Speed " + SimulationSpeed.ToString("0.0", CultureInfo.InvariantCulture)
            + "  •  Trail " + TrailVisibilityScale.ToString("0.0", CultureInfo.InvariantCulture)
            + "  •  Future " + FuturePlotScale.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private BodySnapshot? FindBody(Guid id)
    {
        foreach (BodySnapshot body in Snapshot.Bodies)
        {
            if (body.Id == id)
            {
                return body;
            }
        }

        return null;
    }

    private LightSnapshot? FindLight(Guid id)
    {
        foreach (LightSnapshot light in Snapshot.Lights)
        {
            if (light.Id == id)
            {
                return light;
            }
        }

        return null;
    }

    private BodyListItemModel? FindBodyListItem(Guid id)
    {
        foreach (BodyListItemModel item in Bodies)
        {
            if (item.Id == id)
            {
                return item;
            }
        }

        return null;
    }

    private LightListItemModel? FindLightListItem(Guid id)
    {
        foreach (LightListItemModel item in Lights)
        {
            if (item.Id == id)
            {
                return item;
            }
        }

        return null;
    }

    private void LoadBaseScenario()
    {
        _sceneCameraPreset = new SceneCameraPreset(0.70, -0.40, 1.20, 320.0);
        Collection<BodyDefinition> bodies = new Collection<BodyDefinition>();
        Vector3Ex corePosition = Vector3Ex.Zero;
        Vector3Ex coreVelocity = Vector3Ex.Zero;
        Double coreMass = 2400.0;
        Double coreRadius = 24.0;
        bodies.Add(SimulationEngine.CreateBody("Helios", "#FFB547", coreMass, coreRadius, corePosition, coreVelocity));
        bodies.Add(CreateOrbitalBody("Aster", "#67D6C3", 52.0, 5.5, corePosition, coreVelocity, coreMass, new Vector3Ex(210.0, 24.0, 46.0), new Vector3Ex(0.0, 1.0, 0.0), 1.0, coreRadius, 0.12));
        bodies.Add(CreateOrbitalBody("Nyx", "#95A7FF", 28.0, 4.2, corePosition, coreVelocity, coreMass, new Vector3Ex(-360.0, 80.0, -110.0), new Vector3Ex(0.24, 0.92, 0.20), 1.0, coreRadius, 0.28));

        Collection<LightDefinition> lights = new Collection<LightDefinition>();
        lights.Add(SimulationEngine.CreateLight("Lens", "#FFF0A6", 5.0, new Vector3Ex(-180.0, -260.0, 180.0), 40));
        InitializeScenario(bodies, lights);
    }

    private void LoadHecticScenario()
    {
        _sceneCameraPreset = new SceneCameraPreset(0.86, -0.46, 1.18, 520.0);
        Collection<BodyDefinition> bodies = new Collection<BodyDefinition>();
        Vector3Ex atlasPosition = new Vector3Ex(-40.0, -8.0, -18.0);
        Vector3Ex atlasVelocity = Vector3Ex.Zero;
        Double atlasMass = 3400.0;
        bodies.Add(SimulationEngine.CreateBody("Atlas", "#FFB547", atlasMass, 30.0, atlasPosition, atlasVelocity));

        BodyDefinition selene = CreateOrbitalBody(
            "Selene",
            "#95A7FF",
            920.0,
            18.0,
            atlasPosition,
            atlasVelocity,
            atlasMass,
            new Vector3Ex(560.0, 110.0, 140.0),
            new Vector3Ex(0.16, 1.0, 0.34),
            0.97);
        bodies.Add(selene);

        Vector3Ex selenePosition = selene.Position;
        Vector3Ex seleneVelocity = selene.Velocity;

        bodies.Add(CreateOrbitalBody("Merc", "#67D6C3", 78.0, 7.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(112.0, 12.0, 24.0), new Vector3Ex(0.12, 1.0, 0.08), 1.02));
        bodies.Add(CreateOrbitalBody("Cyan", "#8EE6FF", 62.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-156.0, 28.0, -56.0), new Vector3Ex(0.22, 0.96, 0.28), 0.99));
        bodies.Add(CreateOrbitalBody("Rook", "#FF7B72", 94.0, 8.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(64.0, 192.0, -44.0), new Vector3Ex(0.92, 0.24, 0.18), 0.96));
        bodies.Add(CreateOrbitalBody("Luma", "#D7F171", 44.0, 5.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-218.0, -82.0, 88.0), new Vector3Ex(0.38, 0.88, -0.16), 0.98));
        bodies.Add(CreateOrbitalBody("Vesta", "#FFD7A3", 115.0, 8.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(240.0, -70.0, -128.0), new Vector3Ex(-0.22, 0.95, 0.24), 0.99));
        bodies.Add(CreateOrbitalBody("Halo", "#F8A7D8", 58.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-302.0, 118.0, 42.0), new Vector3Ex(0.12, 0.78, 0.62), 0.97));
        bodies.Add(CreateOrbitalBody("Keel", "#7CE4A6", 76.0, 7.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(348.0, 94.0, 92.0), new Vector3Ex(-0.26, 0.84, 0.46), 0.98));
        bodies.Add(CreateOrbitalBody("Nix", "#C6B2FF", 36.0, 5.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-388.0, -122.0, -104.0), new Vector3Ex(0.18, 0.92, -0.34), 0.96));
        bodies.Add(CreateOrbitalBody("Oris", "#FFA96B", 52.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(462.0, -152.0, 138.0), new Vector3Ex(-0.10, 0.98, 0.22), 0.95));
        bodies.Add(CreateOrbitalBody("Prax", "#9AE9FF", 28.0, 4.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-524.0, 146.0, 178.0), new Vector3Ex(0.32, 0.84, 0.42), 0.94));

        Double seleneMass = selene.Mass;
        bodies.Add(CreateOrbitalBody("Iris", "#9AE9FF", 40.0, 5.0, selenePosition, seleneVelocity, seleneMass, new Vector3Ex(84.0, 18.0, -18.0), new Vector3Ex(0.14, 1.0, -0.18), 1.01));
        bodies.Add(CreateOrbitalBody("Tala", "#FFD2F2", 28.0, 4.0, selenePosition, seleneVelocity, seleneMass, new Vector3Ex(-110.0, 38.0, 28.0), new Vector3Ex(-0.08, 0.94, 0.34), 0.99));
        bodies.Add(CreateOrbitalBody("Rune", "#C5FF8D", 34.0, 4.5, selenePosition, seleneVelocity, seleneMass, new Vector3Ex(42.0, -132.0, 36.0), new Vector3Ex(0.88, 0.18, 0.24), 0.97));
        bodies.Add(CreateOrbitalBody("Mira", "#FFCAA0", 24.0, 4.0, selenePosition, seleneVelocity, seleneMass, new Vector3Ex(-148.0, -64.0, -52.0), new Vector3Ex(-0.18, 0.86, -0.46), 0.95));

        bodies.Add(CreateOrbitalBody("DriftA", "#67D6C3", 72.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(760.0, 240.0, -110.0), new Vector3Ex(0.12, 0.98, 0.24), 0.92));
        bodies.Add(CreateOrbitalBody("DriftB", "#FF7B72", 68.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-840.0, -180.0, 260.0), new Vector3Ex(-0.14, 0.94, 0.30), 0.91));
        bodies.Add(CreateOrbitalBody("DriftC", "#8EE6FF", 64.0, 6.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(920.0, -340.0, 140.0), new Vector3Ex(0.26, 0.90, -0.18), 0.89));
        bodies.Add(CreateOrbitalBody("DriftD", "#FFD7A3", 58.0, 5.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-980.0, 310.0, -260.0), new Vector3Ex(-0.18, 0.92, 0.24), 0.90));
        bodies.Add(CreateOrbitalBody("CometA", "#F8A7D8", 20.0, 4.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(1180.0, 420.0, 360.0), new Vector3Ex(0.18, 0.94, 0.28), 0.86));
        bodies.Add(CreateOrbitalBody("CometB", "#D7F171", 18.0, 4.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-1260.0, -460.0, -340.0), new Vector3Ex(-0.22, 0.90, 0.32), 0.85));
        bodies.Add(CreateOrbitalBody("CometC", "#B8D8FF", 16.0, 4.0, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(1320.0, -520.0, -420.0), new Vector3Ex(0.30, 0.88, -0.16), 0.84));
        bodies.Add(CreateOrbitalBody("CometD", "#FFC98B", 14.0, 3.5, atlasPosition, atlasVelocity, atlasMass, new Vector3Ex(-1380.0, 540.0, 440.0), new Vector3Ex(-0.28, 0.90, 0.20), 0.83));

        Collection<LightDefinition> lights = new Collection<LightDefinition>();
        lights.Add(SimulationEngine.CreateLight("North", "#FFF0A6", 5.0, new Vector3Ex(-260.0, -420.0, 260.0), 28));
        lights.Add(SimulationEngine.CreateLight("South", "#FFF0A6", 5.0, new Vector3Ex(340.0, 440.0, -220.0), 28));

        NormalizeSystemBodies(bodies);
        lock (_engineGate)
        {
            _engine.LoadBodies(bodies);
            _engine.LoadLights(lights);
        }

        _placementMode = PlacementMode.None;
        IsRunning = false;
        _liveRefreshCounter = 0;
        PublishSnapshot(true);
        BodyEditor = BodyEditorModel.CreateDefault();
        LightEditor = LightEditorModel.CreateDefault();
        ClearSelection();
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void LoadRosetteScenario()
    {
        _sceneCameraPreset = new SceneCameraPreset(0.0, -1.54, 1.38, 1280.0);
        Collection<BodyDefinition> bodies = new Collection<BodyDefinition>();
        Collection<RosettePetalPlan> petalPlans = new Collection<RosettePetalPlan>();
        Vector3Ex corePosition = Vector3Ex.Zero;
        Vector3Ex coreVelocity = Vector3Ex.Zero;
        Double coreMass = 7200.0;
        Double coreRadius = 32.0;
        bodies.Add(SimulationEngine.CreateBody("Core", "#FFF1DA", coreMass, coreRadius, corePosition, coreVelocity));
        String[] spiralColors = new String[] { "#F8DFEA", "#F6D5E4", "#F4CCDE", "#F2C2D7", "#F0B8D1", "#EFB1CB", "#ECA8C6", "#EAA0C0", "#E797BB", "#E490B6", "#E189B1", "#DE82AC", "#DB7BA7", "#D974A2", "#D66E9E", "#D26899", "#CF6195", "#CC5B91", "#C9558D", "#C54F89", "#C14985", "#BE4481" };
        String[] innerPetalColors = new String[] { "#EFA5C2", "#F1ABC6", "#EEA1BF", "#F2B3CC", "#EB99B8", "#F0A8C4", "#EC9FBC", "#F3B9CF", "#EFA3C0", "#F2AEC8", "#EDA0BD", "#F4BDD2", "#E99AB7", "#F1B1CA", "#EC9DBB", "#F4C0D4" };
        String[] midPetalColors = new String[] { "#F7C5D7", "#F5BDD2", "#F3B6CD", "#F8CBDC", "#F1AEC8", "#F6C1D4", "#F2B3CB", "#F9D2E0", "#F4BBD0", "#F7C7D8", "#F0AFC7", "#F8CFDE", "#F3B7CD", "#F7C5D8", "#F1B0C7", "#F9D3E1" };
        String[] outerPetalColors = new String[] { "#F9D5E3", "#F8D0E0", "#F7CBDB", "#FADBE7", "#F6C4D7", "#F8D2E1", "#F5C2D5", "#FBE1EA", "#F7C9DA", "#F9D6E4", "#F4BED1", "#FBE4EC", "#F6C6D8", "#F9D8E5", "#F4C1D3", "#FBE3EB" };
        String[] leafColors = new String[] { "#97C94A", "#93C544", "#9FD156", "#8ABD39", "#A4D75E", "#88BA38", "#9DCE52", "#86B734", "#A8DB63", "#8FC13F", "#A1D159", "#84B433", "#AADF67", "#8DC040", "#A5D65C", "#87B936" };
        Double[] sliceOffsets = new Double[] { -0.165, -0.125, -0.085, -0.045, 0.0, 0.045, 0.085, 0.125, 0.165 };
        Double[] spiralRadii = new Double[] { 68.0, 80.0, 94.0, 110.0, 128.0, 148.0, 170.0, 194.0, 220.0, 248.0, 278.0, 310.0, 344.0, 380.0, 418.0, 458.0, 500.0, 544.0, 590.0, 638.0, 688.0, 740.0, 794.0, 850.0, 908.0, 968.0 };

        for (Int32 spiralIndex = 0; spiralIndex < spiralRadii.Length; spiralIndex++)
        {
            Double azimuth = (spiralIndex * 0.44) + 0.28;
            Vector3Ex radialDirection = BuildPlanarDirection(azimuth);
            Vector3Ex planeNormal = BuildPetalPlaneNormal(radialDirection, 0.10 + (spiralIndex * 0.012));
            petalPlans.Add(new RosettePetalPlan(
                "Spiral" + (spiralIndex + 1).ToString(CultureInfo.InvariantCulture),
                spiralColors[spiralIndex % spiralColors.Length],
                2.7,
                1.04,
                spiralRadii[spiralIndex],
                26.0 + (spiralIndex * 7.5),
                0.16 + (spiralIndex * 0.012),
                radialDirection,
                planeNormal,
                1.0,
                1.006));
        }

        for (Int32 petalIndex = 0; petalIndex < 18; petalIndex++)
        {
            Double petalAzimuth = ((Math.PI * 2.0) * petalIndex) / 18.0;
            Double directionSign = (petalIndex % 2 == 0) ? 1.0 : -1.0;

            for (Int32 sliceIndex = 0; sliceIndex < sliceOffsets.Length; sliceIndex++)
            {
                Double sliceAzimuth = petalAzimuth + sliceOffsets[sliceIndex];
                Vector3Ex sliceDirection = BuildPlanarDirection(sliceAzimuth);
                Double lateralWeight = Math.Max(0.0, 1.0 - (Math.Abs(sliceOffsets[sliceIndex]) / 0.165));
                Double innerHeight = 52.0 + (lateralWeight * 42.0);
                Double midHeight = 132.0 + (lateralWeight * 70.0);
                Double outerHeight = 228.0 + (lateralWeight * 98.0);

                petalPlans.Add(new RosettePetalPlan(
                    "InnerPetal" + (petalIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + (sliceIndex + 1).ToString(CultureInfo.InvariantCulture),
                    innerPetalColors[(petalIndex + sliceIndex) % innerPetalColors.Length],
                    2.8,
                    1.14,
                    214.0 + (sliceIndex * 11.0),
                    innerHeight,
                    0.34,
                    sliceDirection,
                    BuildPetalPlaneNormal(sliceDirection, 0.28 + (lateralWeight * 0.10)),
                    -directionSign,
                    0.996));

                petalPlans.Add(new RosettePetalPlan(
                    "MidPetal" + (petalIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + (sliceIndex + 1).ToString(CultureInfo.InvariantCulture),
                    midPetalColors[(petalIndex + sliceIndex) % midPetalColors.Length],
                    2.5,
                    1.20,
                    360.0 + (sliceIndex * 15.0),
                    midHeight,
                    0.46,
                    sliceDirection,
                    BuildPetalPlaneNormal(sliceDirection, 0.42 + (lateralWeight * 0.16)),
                    directionSign,
                    0.991));

                petalPlans.Add(new RosettePetalPlan(
                    "OuterPetal" + (petalIndex + 1).ToString(CultureInfo.InvariantCulture) + "_" + (sliceIndex + 1).ToString(CultureInfo.InvariantCulture),
                    outerPetalColors[(petalIndex + sliceIndex) % outerPetalColors.Length],
                    2.2,
                    1.26,
                    534.0 + (sliceIndex * 18.0),
                    outerHeight,
                    0.54,
                    sliceDirection,
                    BuildPetalPlaneNormal(sliceDirection, 0.58 + (lateralWeight * 0.18)),
                    -directionSign,
                    0.986));
            }

            Double leafAzimuth = petalAzimuth + (Math.PI / 16.0);
            Vector3Ex leafDirection = BuildPlanarDirection(leafAzimuth);
            petalPlans.Add(new RosettePetalPlan(
                "LeafFront" + (petalIndex + 1).ToString(CultureInfo.InvariantCulture),
                leafColors[petalIndex % leafColors.Length],
                2.9,
                1.34,
                756.0,
                -124.0,
                0.26,
                leafDirection,
                BuildPetalPlaneNormal(leafDirection, -0.36),
                directionSign,
                0.984));

            petalPlans.Add(new RosettePetalPlan(
                "LeafBack" + (petalIndex + 1).ToString(CultureInfo.InvariantCulture),
                leafColors[(petalIndex + 3) % leafColors.Length],
                2.9,
                1.34,
                896.0,
                -232.0,
                0.30,
                leafDirection,
                BuildPetalPlaneNormal(leafDirection, -0.52),
                -directionSign,
                0.980));
        }

        for (Int32 planIndex = 0; planIndex < petalPlans.Count; planIndex++)
        {
            AppendRosettePetalBody(bodies, petalPlans[planIndex], corePosition, coreVelocity);
        }

        TuneRosettePetalVelocities(bodies, petalPlans, corePosition, coreVelocity);

        Collection<LightDefinition> lights = new Collection<LightDefinition>();
        lights.Add(SimulationEngine.CreateLight("Amber", "#F4D35E", 4.5, new Vector3Ex(-1860.0, 520.0, -1260.0), 24));
        lights.Add(SimulationEngine.CreateLight("Cyan", "#7FDBFF", 4.5, new Vector3Ex(1860.0, -520.0, 1260.0), 24));
        InitializeScenario(bodies, lights);
    }

    private void InitializeScenario(Collection<BodyDefinition> bodies, Collection<LightDefinition> lights)
    {
        NormalizeSystemBodies(bodies);
        lock (_engineGate)
        {
            _engine.LoadBodies(bodies);
            _engine.LoadLights(lights);
        }

        _placementMode = PlacementMode.None;
        IsRunning = false;
        _liveRefreshCounter = 0;
        PublishSnapshot(true);
        BodyEditor = BodyEditorModel.CreateDefault();
        LightEditor = LightEditorModel.CreateDefault();
        ClearSelection();
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void StartSimulationLoop()
    {
        StopSimulationLoop();
        CancellationTokenSource cancellationSource = new CancellationTokenSource();
        _simulationCancellationSource = cancellationSource;
        _simulationTask = Task.Run(() => RunSimulationLoopAsync(cancellationSource.Token), cancellationSource.Token);
    }

    private void StopSimulationLoop()
    {
        CancellationTokenSource? cancellationSource = _simulationCancellationSource;
        _simulationCancellationSource = null;
        if (cancellationSource is not null)
        {
            cancellationSource.Cancel();
        }
    }

    private async Task RunSimulationLoopAsync(CancellationToken cancellationToken)
    {
        DateTime lastStepTimeUtc = DateTime.UtcNow;
        Double accumulator = 0.0;
        const Double simulationStepSeconds = 1.0 / 120.0;
        while (!cancellationToken.IsCancellationRequested)
        {
            DateTime currentTimeUtc = DateTime.UtcNow;
            Double elapsedSeconds = (currentTimeUtc - lastStepTimeUtc).TotalSeconds;
            lastStepTimeUtc = currentTimeUtc;
            if (elapsedSeconds > 0.0)
            {
                accumulator = Math.Min(accumulator + (elapsedSeconds * SimulationSpeed), 2.0);
            }

            while (accumulator >= simulationStepSeconds && !cancellationToken.IsCancellationRequested)
            {
                lock (_engineGate)
                {
                    _engine.Step(simulationStepSeconds);
                }

                accumulator -= simulationStepSeconds;
            }

            try
            {
                await Task.Delay(1, cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private void PublishSnapshot(Boolean refreshCollections)
    {
        SimulationSnapshot snapshot;
        lock (_engineGate)
        {
            snapshot = _engine.GetSnapshot();
        }

        ApplySnapshot(snapshot, refreshCollections);
        UpdateStatus();
    }

    private static BodyDefinition CreateOrbitalBody(
        String name,
        String colorHex,
        Double mass,
        Double radius,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity,
        Double anchorMass,
        Vector3Ex offset,
        Vector3Ex planeNormal,
        Double speedFactor,
        Double anchorRadius = 0.0,
        Double eccentricity = 0.0)
    {
        Vector3Ex radial = offset.Normalized();
        Vector3Ex normal = planeNormal.Normalized();
        Vector3Ex tangent = Vector3Ex.Cross(normal, radial).Normalized();
        if (tangent.Length < 0.0001)
        {
            tangent = Vector3Ex.Cross(new Vector3Ex(0.0, 1.0, 0.0), radial).Normalized();
        }

        if (tangent.Length < 0.0001)
        {
            tangent = Vector3Ex.Cross(new Vector3Ex(1.0, 0.0, 0.0), radial).Normalized();
        }

        Double orbitRadius = Math.Max(offset.Length, 1.0);
        Double orbitSpeed = CalculateOrbitSpeed(anchorMass, anchorRadius, orbitRadius, eccentricity) * speedFactor;
        return SimulationEngine.CreateBody(
            name,
            colorHex,
            mass,
            radius,
            anchorPosition + offset,
            anchorVelocity + (tangent * orbitSpeed));
    }

    private static void AddRosetteGroup(
        Collection<BodyDefinition> bodies,
        String prefix,
        String colorHex,
        Int32 count,
        Double bodyMass,
        Double bodyRadius,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity,
        Double anchorMass,
        Double orbitRadius,
        Vector3Ex planeNormal,
        Double speedFactor,
        Double phaseOffset,
        Double eccentricity = 0.0,
        Double anchorRadius = 0.0)
    {
        CreatePlaneBasis(planeNormal, out Vector3Ex basisX, out Vector3Ex basisY);
        Double orbitSpeed = CalculateOrbitSpeed(anchorMass, anchorRadius, Math.Max(orbitRadius, 1.0), eccentricity) * speedFactor;

        for (Int32 index = 0; index < count; index++)
        {
            Double angle = phaseOffset + (((Math.PI * 2.0) * index) / count);
            Vector3Ex offset = (basisX * (Math.Cos(angle) * orbitRadius)) + (basisY * (Math.Sin(angle) * orbitRadius));
            Vector3Ex tangent = ((basisY * Math.Cos(angle)) - (basisX * Math.Sin(angle))).Normalized();
            bodies.Add(SimulationEngine.CreateBody(
                prefix + (index + 1).ToString(CultureInfo.InvariantCulture),
                colorHex,
                bodyMass,
                bodyRadius,
                anchorPosition + offset,
                anchorVelocity + (tangent * orbitSpeed)));
        }
    }

    private static Double CalculateOrbitSpeed(Double anchorMass, Double anchorRadius, Double orbitRadius, Double eccentricity)
    {
        Double clampedRadius = Math.Max(orbitRadius, 1.0);
        Double clampedEccentricity = Math.Clamp(eccentricity, 0.0, 0.94);
        Double softeningDistance = Math.Max(anchorRadius * 0.22, 0.6);
        Double softenedDistanceSquared = (clampedRadius * clampedRadius) + (softeningDistance * softeningDistance);
        Double circularAcceleration = (180.0 * anchorMass * clampedRadius) / Math.Pow(softenedDistanceSquared, 1.5);
        Double circularSpeed = Math.Sqrt(Math.Max(circularAcceleration * clampedRadius, 0.0001));
        return circularSpeed * Math.Sqrt(Math.Max(1.0 - clampedEccentricity, 0.05));
    }

    private void AppendRosetteGroupBodies(
        Collection<BodyDefinition> bodies,
        RosetteGroupPlan plan,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity)
    {
        plan.StartIndex = bodies.Count;
        CreatePlaneBasis(plan.PlaneNormal, out Vector3Ex basisX, out Vector3Ex basisY);

        for (Int32 index = 0; index < plan.Count; index++)
        {
            Double angle = plan.PhaseOffset + (((Math.PI * 2.0) * index) / plan.Count);
            Vector3Ex offset = (basisX * (Math.Cos(angle) * plan.OrbitRadius)) + (basisY * (Math.Sin(angle) * plan.OrbitRadius));
            bodies.Add(SimulationEngine.CreateBody(
                plan.Prefix + (index + 1).ToString(CultureInfo.InvariantCulture),
                plan.ColorHex,
                plan.BodyMass,
                plan.BodyRadius,
                anchorPosition + offset,
                anchorVelocity));
        }
    }

    private void AppendRosettePetalBody(
        Collection<BodyDefinition> bodies,
        RosettePetalPlan plan,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity)
    {
        Vector3Ex radialDirection = plan.RadialDirection.Normalized();
        plan.BodyIndex = bodies.Count;
        bodies.Add(SimulationEngine.CreateBody(
            plan.Name,
            plan.ColorHex,
            plan.BodyMass,
            plan.BodyRadius,
            anchorPosition + (radialDirection * plan.StartRadius) + new Vector3Ex(0.0, plan.HeightOffset, 0.0),
            anchorVelocity));
    }

    private void TuneRosetteVelocities(
        Collection<BodyDefinition> bodies,
        Collection<RosetteGroupPlan> plans,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity)
    {
        for (Int32 planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            RosetteGroupPlan plan = plans[planIndex];
            Vector3Ex normal = plan.PlaneNormal.Normalized();

            for (Int32 bodyOffsetIndex = 0; bodyOffsetIndex < plan.Count; bodyOffsetIndex++)
            {
                BodyDefinition body = bodies[plan.StartIndex + bodyOffsetIndex];
                Vector3Ex relativePosition = body.Position - anchorPosition;
                Double orbitRadius = Math.Max(relativePosition.Length, 1.0);
                Vector3Ex radial = relativePosition.Normalized();
                Vector3Ex tangent = Vector3Ex.Cross(normal, radial).Normalized();
                if (tangent.Length < 0.0001)
                {
                    tangent = Vector3Ex.Cross(new Vector3Ex(0.0, 1.0, 0.0), radial).Normalized();
                }

                if (tangent.Length < 0.0001)
                {
                    tangent = Vector3Ex.Cross(new Vector3Ex(1.0, 0.0, 0.0), radial).Normalized();
                }

                Vector3Ex field = CalculateConfigurationField(bodies, body.Id, body.Position);
                Double inwardAcceleration = Math.Max(-Vector3Ex.Dot(field, radial), 0.0001);
                Double speed = Math.Sqrt(inwardAcceleration * orbitRadius) * plan.SpeedScale;
                body.Velocity = anchorVelocity + (tangent * (speed * plan.DirectionSign));
            }
        }
    }

    private void TuneRosettePetalVelocities(
        Collection<BodyDefinition> bodies,
        Collection<RosettePetalPlan> plans,
        Vector3Ex anchorPosition,
        Vector3Ex anchorVelocity)
    {
        for (Int32 planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            RosettePetalPlan plan = plans[planIndex];
            BodyDefinition body = bodies[plan.BodyIndex];
            Vector3Ex radial = (body.Position - anchorPosition).Normalized();
            Vector3Ex normal = plan.PlaneNormal.Normalized();
            Vector3Ex tangent = Vector3Ex.Cross(normal, radial).Normalized();
            if (tangent.Length < 0.0001)
            {
                tangent = Vector3Ex.Cross(new Vector3Ex(0.0, 1.0, 0.0), radial).Normalized();
            }

            if (tangent.Length < 0.0001)
            {
                tangent = Vector3Ex.Cross(new Vector3Ex(1.0, 0.0, 0.0), radial).Normalized();
            }

            Vector3Ex field = CalculateConfigurationField(bodies, body.Id, body.Position);
            Double orbitRadius = Math.Max((body.Position - anchorPosition).Length, 1.0);
            Double inwardAcceleration = Math.Max(-Vector3Ex.Dot(field, radial), 0.0001);
            Double circularSpeed = Math.Sqrt(inwardAcceleration * orbitRadius);
            Double ellipseSpeedFactor = Math.Sqrt(Math.Max(1.0 - plan.Eccentricity, 0.05));
            Double speed = circularSpeed * ellipseSpeedFactor * plan.SpeedScale;
            body.Velocity = anchorVelocity + (tangent * (speed * plan.DirectionSign));
        }
    }

    private Vector3Ex CalculateConfigurationField(Collection<BodyDefinition> bodies, Guid sourceBodyId, Vector3Ex samplePosition)
    {
        Vector3Ex field = Vector3Ex.Zero;
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            BodyDefinition body = bodies[index];
            if (body.Id == sourceBodyId)
            {
                continue;
            }

            field += CalculateConfigurationFieldContribution(body.Mass, body.Radius, body.Position - samplePosition);
        }

        return field;
    }

    private Vector3Ex CalculateConfigurationFieldContribution(Double mass, Double radius, Vector3Ex delta)
    {
        Double softeningDistance = Math.Max(radius * _engine.Settings.SpaceSofteningFactor, 0.6);
        Double softenedDistanceSquared = delta.LengthSquared + (softeningDistance * softeningDistance);
        Double softenedDistanceCubed = softenedDistanceSquared * Math.Sqrt(softenedDistanceSquared);
        if (softenedDistanceCubed < 1e-12)
        {
            return Vector3Ex.Zero;
        }

        Double strength = (_engine.Settings.SpaceCurvatureStrength * mass) / softenedDistanceCubed;
        return delta * strength;
    }

    private static void NormalizeSystemBodies(Collection<BodyDefinition> bodies)
    {
        if (bodies.Count == 0)
        {
            return;
        }

        Double totalMass = 0.0;
        Vector3Ex centerOfMass = Vector3Ex.Zero;
        Vector3Ex meanVelocity = Vector3Ex.Zero;
        foreach (BodyDefinition body in bodies)
        {
            Double bodyMass = Math.Max(body.Mass, 0.000001);
            totalMass += bodyMass;
            centerOfMass += body.Position * bodyMass;
            meanVelocity += body.Velocity * bodyMass;
        }

        if (totalMass <= 0.0)
        {
            return;
        }

        centerOfMass /= totalMass;
        meanVelocity /= totalMass;
        for (Int32 index = 0; index < bodies.Count; index++)
        {
            BodyDefinition body = bodies[index];
            body.Position -= centerOfMass;
            body.Velocity -= meanVelocity;
        }
    }

    private static void CreatePlaneBasis(Vector3Ex planeNormal, out Vector3Ex basisX, out Vector3Ex basisY)
    {
        Vector3Ex normal = planeNormal.Normalized();
        if (normal.Length < 0.0001)
        {
            normal = new Vector3Ex(0.0, 1.0, 0.0);
        }

        Vector3Ex reference = Math.Abs(normal.Y) < 0.94 ? new Vector3Ex(0.0, 1.0, 0.0) : new Vector3Ex(1.0, 0.0, 0.0);
        basisX = Vector3Ex.Cross(reference, normal).Normalized();
        if (basisX.Length < 0.0001)
        {
            basisX = new Vector3Ex(1.0, 0.0, 0.0);
        }

        basisY = Vector3Ex.Cross(normal, basisX).Normalized();
        if (basisY.Length < 0.0001)
        {
            basisY = new Vector3Ex(0.0, 0.0, 1.0);
        }
    }

    private static Vector3Ex BuildPlanarDirection(Double azimuth)
    {
        return new Vector3Ex(Math.Cos(azimuth), 0.0, Math.Sin(azimuth)).Normalized();
    }

    private static Vector3Ex BuildPetalPlaneNormal(Vector3Ex radialDirection, Double tilt)
    {
        Vector3Ex up = new Vector3Ex(0.0, 1.0, 0.0);
        Vector3Ex radial = radialDirection.Normalized();
        Double cosineTilt = Math.Cos(tilt);
        Double sineTilt = Math.Sin(tilt);
        return ((up * cosineTilt) + (radial * sineTilt)).Normalized();
    }

    private static Vector3Ex BuildAzimuthTiltedNormal(Double azimuth, Double tiltFromVertical)
    {
        Double sineTilt = Math.Sin(tiltFromVertical);
        Double cosineTilt = Math.Cos(tiltFromVertical);
        return new Vector3Ex(
            Math.Cos(azimuth) * sineTilt,
            cosineTilt,
            Math.Sin(azimuth) * sineTilt).Normalized();
    }
}
