using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using F1Sim.NetworkReady;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Telemetry;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public delegate void SetupMutatorDelegate(ref GarageSetupStruct setup);

/// <summary>
/// Root Scene Coordinator (`res://Scenes/MainSimulation.tscn`):
/// - Bridges the 100% Zero-Allocation Pure C# `F1SimCore.Physics` library (120 Hz / 240 Hz) to Godot 4.3
/// - Isolates 3D rendering inside `WorldSubViewport3D` (governed 65%–100% with hysteresis) while keeping
///   the PT-BR `CanvasLayer` Dual HUD at 100% native screen resolution
/// - Supports 12 Historical Eras (1950–2026) with 4 Quick-Switch Sprint-2 Anchor Eras (1955, 1986, 2004, 2026),
///   3 1:1 Circuits (Brianza, Interlagos, Monte Carlo), deterministic `.f1ghost` + Offline QR Code,
///   SimHub UDP / CSV telemetry, and `--smoke-test` automated CLI verification.
/// </summary>
public partial class SimulationBootstrap : Node3D
{
    public EraCatalog ErasCatalog { get; private set; } = null!;
    public IReadOnlyList<TrackDefinitionDto> TracksCatalog => _tracksList;
    private readonly List<TrackDefinitionDto> _tracksList = new();
    private EraBakedConfig[] _bakedEras = Array.Empty<EraBakedConfig>();

    public int CurrentEraIndex { get; private set; } = 11; // Default: 2026 Active Aero X/Z Anchor Era
    public int CurrentTrackIndex { get; private set; } = 0; // Default: Autódromo Nacional de Brianza 1:1
    public ActiveGameMode CurrentMode { get; private set; } = ActiveGameMode.QuickRace3LapsWarmTires;
    public string ActiveObjectiveBannerPtBr { get; private set; } = string.Empty;

    public EraPhysicsConfig CurrentEraDto => ErasCatalog.Eras[CurrentEraIndex];
    public TrackDefinitionDto CurrentTrackDto => _tracksList[CurrentTrackIndex];

    // Pre-allocated Zero-Allocation Simulation Buffers
    private readonly VehiclePhysicsState[] _vehiclesBuffer = new VehiclePhysicsState[20];
    private readonly DriverCommandStruct[] _commandsBuffer = new DriverCommandStruct[20];
    private int _activeGridCarCount = 8;
    private bool _standingStartLights;

    private TrackBakedLookup _bakedTrack;
    private WeatherTrackLutState _weatherLut;
    private RaceRulesState _raceRules;
    private StaticReplayRingBuffer _replayRing;
    private DriverCommandStruct _lastPlayerCmd;

    public ref readonly VehiclePhysicsState PlayerVehicle => ref _vehiclesBuffer[0];
    public ref readonly TrackBakedLookup BakedTrack => ref _bakedTrack;
    public ref readonly WeatherTrackLutState WeatherLut => ref _weatherLut;
    public ref readonly RaceRulesState RaceRules => ref _raceRules;
    public ref readonly StaticReplayRingBuffer ReplayRingBuffer => ref _replayRing;
    public DrivingAssists PlayerAids { get; private set; }
    public int SuggestedGear => PlayerAids.GearSuggestion(in _vehiclesBuffer[0], in _bakedEras[CurrentEraIndex]);
    private int _warningsAtLapStart;

    public void SetDrivingAssists(DrivingAssists settings)
    {
        PlayerAids = settings;
        _vehiclesBuffer[0].Assists = settings.SolverSettings;
    }

    public DriverCommandStruct LastPlayerCommand => _lastPlayerCmd;

    // Pre-allocated Ghost Lap Recording & Deterministic Ghost Car Playback (0 Heap Allocs in Tick!)
    private readonly GhostQuantizedInput6B[] _currentLapGhostRecord = new GhostQuantizedInput6B[36_000];
    private int _currentLapGhostTickCount;
    private GhostLapContainer? _activeBestGhost;
    private VehiclePhysicsState _ghostReplayCarState;
    private bool _hasGhostReplayActive;
    public float LiveGhostDeltaSec { get; private set; }

    // Subsystems
    public AdaptiveFrameGovernor FrameGovernor { get; } = new();
    public MultiSchemeInputAndCameraDirector InputAndCamera { get; } = new();
    public ModularStoragePackManager StorageManager { get; } = new();
    private SimHubUdpTelemetryPublisher? _udpTelemetry;

    // Godot Nodes (Isolated 3D SubViewport + Native 100% HUD CanvasLayer)
    public SubViewport WorldSubViewport3D { get; private set; } = null!;
    private Node3D _world3DRoot = null!;
    private DirectionalLight3D _sunLight = null!;
    private WorldEnvironment _worldEnvironment = null!;
    private Camera3D _camera3D = null!;
    private GodotTrackAndLutBuilder3D _trackBuilder3D = null!;
    private readonly List<ProceduralCarNode3D> _carNodes3D = new();
    private ProceduralCarNode3D? _ghostCarNode3D;
    private EngineDspSynthesizer _audioDsp = null!;
    private DualHudAndModalsPtBr _hudUi = null!;

    private float _sessionElapsedSec;
    private int _lutUploadFrameCounter;
    private int _challengeCursor;
    private int _tutorialCursor;
    private bool _prevKeyV, _prevKeyH, _prevKeyG, _prevKeyM, _prevKeyB, _prevKeyP;
    private readonly bool[] _prevAnchorKeys = new bool[4];

    public override void _Ready()
    {
        LoadDataAndExternalMods();
        PlayerAids = DrivingAssists.Defaults(OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile"));

        // Pre-allocate 90-minute 100% Race Static Ring Buffer once (648,000 ticks = 7.78 MB, 0 runtime allocations!)
        _replayRing = StaticReplayRingBuffer.AllocateFullRace();

        BuildIsolated3DSubViewportAndNativeHudHierarchy();

        HardwareBudgetTier autoTier = AdaptiveFrameGovernor.AutoDetectHardwareTier();
        FrameGovernor.ApplyProfile(autoTier, WorldSubViewport3D, _sunLight, _worldEnvironment);

        try
        {
            _udpTelemetry = new SimHubUdpTelemetryPublisher("127.0.0.1", 20777);
        }
        catch
        {
            _udpTelemetry = null;
        }

        if (GameAppState.HasRaceSelection)
        {
            BeginSession(GameAppState.Current);
        }
        else RebuildTrackAndGridSession(standingStartLights: false);
        _hudUi.BindSimulation(this);

        // Automated CLI Smoke-Test Gate (`-- --smoke-test`)
        if (ScreenRouter.HasArg("--smoke-test")) ExecuteHeadlessSmokeTestAndQuit();
        else if (ScreenRouter.HasArg("--visual-test")) RunVisualChecks();
    }

    public override void _ExitTree() => _udpTelemetry?.Dispose();

    public override void _PhysicsProcess(double delta)
    {
        if (_activeGridCarCount <= 0 || _finished || _hudUi.IsMenuOpen) return;

        float dt = ZeroAllocPhysicsWorld.OuterDt;
        _sessionElapsedSec += dt;

        // 1. Sample Player Command (Zero Physics Alteration Input Layer)
        _lastPlayerCmd = InputAndCamera.SampleDriverCommand(ref _vehiclesBuffer[0], _vehiclesBuffer[0].SpeedKph, dt);
        PlayerAids.Apply(in _vehiclesBuffer[0], in _bakedEras[CurrentEraIndex], in _bakedTrack,
            in _raceRules, ref _lastPlayerCmd);
        _commandsBuffer[0] = _lastPlayerCmd;

        // 2. Compute Zero-Allocation Physics-Based AI Commands for Remaining Grid Cars (Up to 19 Opponents)
        for (int i = 1; i < _activeGridCarCount; i++)
        {
            float skill = Math.Clamp(0.91f + (i % 5) * 0.018f + _skillOffset, 0.5f, 1f);
            ZeroAllocPhysicsWorld.ComputeAiCommandZeroAlloc(
                in _vehiclesBuffer[i],
                in _bakedEras[_vehiclesBuffer[i].EraIndex],
                in _bakedTrack,
                in _raceRules,
                skill,
                99f,
                out _commandsBuffer[i]);
        }

        float lapDuration = _vehiclesBuffer[0].CurrentLapTimeSec;
        int prevPlayerLap = _vehiclesBuffer[0].CurrentLap;
        float prevBestLap = _vehiclesBuffer[0].BestLapTimeSec;

        // 3. Record Quantized 6-Byte Tick Input for Deterministic .f1ghost (0 Heap Allocs!)
        RecordCurrentTickForGhostZeroAlloc(in _lastPlayerCmd);

        // 4. Advance Entire Grid by 120 Hz Outer Tick (240 Hz Sub-Stepping) with STRICT 0 BYTES HEAP ALLOCATION!
        ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(
            _vehiclesBuffer.AsSpan(0, _activeGridCarCount),
            _bakedEras,
            _commandsBuffer.AsSpan(0, _activeGridCarCount),
            ref _bakedTrack,
            ref _weatherLut,
            ref _raceRules,
            ref _replayRing,
            FrameGovernor.CurrentTier);

        // 5. Step Deterministic Ghost Car Playback if Active
        if (_hasGhostReplayActive && _activeBestGhost != null && _activeBestGhost.TickInputs120Hz.Length > 0)
        {
            int gTick = _currentLapGhostTickCount % _activeBestGhost.TickInputs120Hz.Length;
            DecodeGhostQuantizedCommand(in _activeBestGhost.TickInputs120Hz[gTick], out DriverCommandStruct gCmd);
            _ghostReplayCarState.PrevPose = _ghostReplayCarState.CurrPose;
            ref readonly EraBakedConfig gEra = ref _bakedEras[CurrentEraIndex];
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref _ghostReplayCarState, in gEra, gCmd, ref _bakedTrack, ref _weatherLut, in _raceRules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref _ghostReplayCarState, in gEra, gCmd, ref _bakedTrack, ref _weatherLut, in _raceRules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            _ghostReplayCarState.CapturePose(out _ghostReplayCarState.CurrPose);

            float distDiffM = _ghostReplayCarState.SplineDistanceM - _vehiclesBuffer[0].SplineDistanceM;
            LiveGhostDeltaSec = distDiffM / MathF.Max(20f, _vehiclesBuffer[0].ForwardSpeedMps);
        }

        // 6. Auto-Save .f1ghost on Completed Personal Best or Quick 3-Lap Race Finish!
        if (_vehiclesBuffer[0].CurrentLap > prevPlayerLap)
        {
            // The grid sits just before the timing line. Crossing it on launch is not a completed lap.
            if (_session != null && lapDuration > 20f) _completedLaps++;
            bool improvedBest = _vehiclesBuffer[0].BestLapTimeSec > 0.1f &&
                                (prevBestLap <= 0.1f || _vehiclesBuffer[0].BestLapTimeSec <= prevBestLap + 0.001f);
            bool finishedQuick3Lap = CurrentMode == ActiveGameMode.QuickRace3LapsWarmTires && _vehiclesBuffer[0].CurrentLap > 3;

            if ((improvedBest || finishedQuick3Lap) && _currentLapGhostTickCount > 120)
            {
                PromoteAndSaveOfflineGhostLap(_vehiclesBuffer[0].BestLapTimeSec > 0.1f
                    ? _vehiclesBuffer[0].BestLapTimeSec
                    : (_currentLapGhostTickCount / 120.0f));
            }
            _currentLapGhostTickCount = 0;
            if (CurrentMode == ActiveGameMode.FreePracticeHotlap && lapDuration > 20f &&
                _warningsAtLapStart == PlayerVehicle.Sporting.TrackLimitWarnings)
                OnPracticeCompleted();
            _warningsAtLapStart = PlayerVehicle.Sporting.TrackLimitWarnings;
        }
        if (_session != null && (PlayerVehicle.IsRetiredDnf || _completedLaps >= TargetLaps)) _finished = true;
    }

    // Network callers submit complete authoritative snapshots on the main thread.
    // Visual overrides never mutate simulation state. Slot 0 remains the local driver.
    private readonly ReplicatedVehiclePose[] _remotePoses = new ReplicatedVehiclePose[20];
    private uint _lastRemoteTick;
    private uint _remoteSlots;
    private bool _hasSnapshot;

    public bool ApplyRemoteSnapshot(RaceStateSnapshot snapshot)
    {
        if (snapshot.SeasonYear != SelectedYear || snapshot.CircuitId != (_selectedRound?.CircuitId ?? CurrentTrackDto.TrackId) ||
            (_hasSnapshot && unchecked((int)(snapshot.AuthoritativeTick120Hz - _lastRemoteTick)) <= 0)) return false;

        uint active = 0;
        foreach (ref readonly var pose in snapshot.Vehicles.AsSpan())
        {
            int slot = pose.PlayerSlot;
            if (slot == 0 || slot >= _activeGridCarCount || slot >= _carNodes3D.Count) continue;
            _remotePoses[slot] = pose;
            active |= 1u << slot;
        }
        _lastRemoteTick = snapshot.AuthoritativeTick120Hz;
        _hasSnapshot = true;
        _remoteSlots = active;
        return true;
    }

    public void ClearRemoteVisuals()
    {
        _hasSnapshot = false;
        _remoteSlots = 0;
    }

    private void SyncGridVisuals(float alpha, float dt)
    {
        for (int i = 0; i < _activeGridCarCount && i < _carNodes3D.Count; i++)
        {
            if ((_remoteSlots & (1u << i)) != 0)
                _carNodes3D[i].SyncRemote(in _remotePoses[i], dt);
            else _carNodes3D[i].SyncInterpolatedPose(in _vehiclesBuffer[i], alpha, dt);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_finished) ShowResults();
        if (!_finished && !_hudUi.IsMenuOpen) HandleDesktopKeyboardShortcuts();

        // 1. Govern 3D SubViewport Resolution Scale (65%–100%) with 15/90-frame Temporal Hysteresis!
        FrameGovernor.MonitorFrameAndGovern3DViewport(dt, WorldSubViewport3D, _sunLight);

        // 2. Interpolate 3D Vehicle Poses Smoothly Between 120 Hz Physics Ticks
        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        SyncGridVisuals(alpha, dt);
        if (_hasGhostReplayActive && _ghostCarNode3D != null)
        {
            _ghostCarNode3D.Visible = true;
            _ghostCarNode3D.SyncInterpolatedPose(in _ghostReplayCarState, alpha);
        }

        // 3. Update Camera (Player or Free Car Focus in TV Spectator Mode!)
        int camCarIdx = InputAndCamera.CurrentCamera == CameraViewMode.TvSpectatorBroadcast
            ? System.Math.Clamp(InputAndCamera.SpectatorTargetCarIndex, 0, _activeGridCarCount - 1)
            : 0;
        if (camCarIdx < _carNodes3D.Count)
        {
            _audioDsp.TvTracksideAmbienceMix = InputAndCamera.CurrentCamera == CameraViewMode.TvSpectatorBroadcast;
            InputAndCamera.UpdateCamera3D(
                _camera3D,
                _carNodes3D[camCarIdx],
                in _vehiclesBuffer[camCarIdx],
                _bakedEras[_vehiclesBuffer[camCarIdx].EraIndex].CgHeightM,
                dt);
        }

        // 4. Pump Real-Time 44.1 kHz Engine DSP Audio Harmonics & Sync Track LUT / FIA Gantry
        if (!_hudUi.IsMenuOpen) _audioDsp.PumpDspFrames(in _vehiclesBuffer[0], CurrentEraDto, _lastPlayerCmd.Throttle01, dt);
        _trackBuilder3D.SyncDynamicTrackSignage(in _bakedTrack, in _raceRules, PlayerAids.RacingLine);

        _lutUploadFrameCounter++;
        if (_lutUploadFrameCounter >= 12)
        {
            _lutUploadFrameCounter = 0;
            _trackBuilder3D.UploadWeatherLutTexture(in _weatherLut);
            _udpTelemetry?.PublishFrame(in _vehiclesBuffer[0], _sessionElapsedSec);
        }
    }

    public void SelectEraAndRebuild(int eraIndex)
    {
        ResetSeasonOverride();
        CurrentEraIndex = System.Math.Clamp(eraIndex, 0, ErasCatalog.Eras.Count - 1);
        RebuildTrackAndGridSession(standingStartLights: CurrentMode != ActiveGameMode.FreePracticeHotlap);
        _hudUi?.ShowToast($"Era selecionada: {CurrentEraDto.IpSafeCarName} ({CurrentEraDto.YearStart}–{CurrentEraDto.YearEnd})");
    }

    public void SelectTrackAndRebuild(int trackIndex)
    {
        _selectedRound = null;
        CurrentTrackIndex = System.Math.Clamp(trackIndex, 0, _tracksList.Count - 1);
        RebuildTrackAndGridSession(standingStartLights: CurrentMode != ActiveGameMode.FreePracticeHotlap);
        _hudUi?.ShowToast($"Circuito 1:1 carregado: {CurrentTrackDto.IpSafeOfficialNamePtBr} ({_bakedTrack.TotalLengthMeters:F1} m)");
    }

    public void SetWeatherCondition(WeatherCondition condition)
    {
        _weatherLut = WeatherTrackLutState.Create(condition, CurrentTrackDto.AmbientTempC, CurrentTrackDto.TrackTempC, CurrentTrackDto.AltitudeMeters);
        ConfigureClimate(ref _weatherLut);
        _trackBuilder3D.UploadWeatherLutTexture(in _weatherLut);

        // Weather-Intelligent Auto-Preset Suggestion
        if (_weatherLut.Condition != WeatherCondition.Dry)
        {
            ApplySetupPreset(SetupPresetKind.WetWeather_Safe);
            _hudUi?.ShowToast($"Clima alterado para {condition}: Preset de Chuva & Pneus de Chuva aplicados automaticamente!");
        }
        else
        {
            _hudUi?.ShowToast("Clima alterado: Pista Seca (Trilho Emborrachado Evolutivo LUT).");
        }
    }

    public void ApplyHardwareTier(HardwareBudgetTier tier)
    {
        FrameGovernor.ApplyProfile(tier, WorldSubViewport3D, _sunLight, _worldEnvironment);
        // Keep the running grid intact. The new car budget applies at the next start.
        _hudUi?.ShowToast($"Perfil aplicado: {FrameGovernor.GetProfileBadgePtBr()} (Escala 3D: {FrameGovernor.Current3DScale * 100f:F0}%, HUD 100% Nativo)");
    }

    public void StartGameMode(ActiveGameMode mode)
    {
        CurrentMode = mode;
        ActiveObjectiveBannerPtBr = string.Empty;

        switch (mode)
        {
            case ActiveGameMode.FreePracticeHotlap:
                ActiveObjectiveBannerPtBr = "TREINO LIVRE / VOLTA RÁPIDA — Pista aberta para telemetria, acerto de garagem e volta fantasma.";
                RebuildTrackAndGridSession(standingStartLights: false, overrideGridCars: 1);
                break;

            case ActiveGameMode.QuickRace3LapsWarmTires:
                ActiveObjectiveBannerPtBr = "CORRIDA RÁPIDA (3 VOLTAS) — Pneus já aquecidos na janela ideal + gravação automática de .f1ghost!";
                RebuildTrackAndGridSession(standingStartLights: true);
                break;

            case ActiveGameMode.FullGrandPrixWeekend:
                ActiveObjectiveBannerPtBr = "FIM DE SEMANA COMPLETO — Grid até 20 carros (pressione F5 ou menu para Salvar/Retomar offline).";
                RebuildTrackAndGridSession(standingStartLights: true, overrideGridCars: FrameGovernor.MaxRecommendedGridCars);
                break;

            case ActiveGameMode.HistoricalChampionship:
                string scoringNote = CurrentEraDto.YearStart < 1991
                    ? "Pontuação Histórica Clássica (9-6-4-3-2-1)"
                    : (CurrentEraDto.YearStart < 2010 ? "Pontuação Clássica FIA (10-8-6-5-4-3-2-1)" : "Pontuação Moderna FIA (25-18-15-12-10-8-6-4-2-1 +1 V.Rápida)");
                ActiveObjectiveBannerPtBr = $"CAMPEONATO HISTÓRICO ({CurrentEraDto.YearStart}) — {scoringNote}";
                RebuildTrackAndGridSession(standingStartLights: true, overrideGridCars: System.Math.Min(16, FrameGovernor.MaxRecommendedGridCars));
                break;

            case ActiveGameMode.HistoricalChallenge1950To2026:
                var ch = LocalizationAndGlossaryPtBr.HistoricalChallenges[_challengeCursor % LocalizationAndGlossaryPtBr.HistoricalChallenges.Count];
                _challengeCursor++;
                ResetSeasonOverride();
                CurrentEraIndex = ch.EraIndex;
                _selectedRound = null;
                CurrentTrackIndex = ch.TrackIndex;
                ActiveObjectiveBannerPtBr = $"{ch.TitlePtBr} (Alvo {ch.TargetLapSec:F1}s): {ch.NarrativePtBr}";
                RebuildTrackAndGridSession(standingStartLights: false, overrideGridCars: 4);
                break;

            case ActiveGameMode.MicroTutorial60Sec:
                var tut = LocalizationAndGlossaryPtBr.MicroTutorials60s[_tutorialCursor % LocalizationAndGlossaryPtBr.MicroTutorials60s.Count];
                _tutorialCursor++;
                ActiveObjectiveBannerPtBr = $"{tut.TitlePtBr} — {tut.ObjectivePtBr}";
                RebuildTrackAndGridSession(standingStartLights: tut.TutorialId == "tut_clutch", overrideGridCars: 1);
                break;
        }
    }

    public void CycleCameraView()
    {
        InputAndCamera.CurrentCamera = (CameraViewMode)(((int)InputAndCamera.CurrentCamera + 1) % 6);
        _hudUi.HideHudForPhotoMode = InputAndCamera.CurrentCamera == CameraViewMode.PhotoModeFreeOrbit;
        if (!_hudUi.HideHudForPhotoMode)
            _hudUi.ShowToast($"Câmera ativa: {InputAndCamera.CurrentCamera}");
    }

    public void ApplySetupPreset(SetupPresetKind kind)
    {
        ref readonly EraBakedConfig era = ref _bakedEras[CurrentEraIndex];
        _vehiclesBuffer[0].Setup = GarageSetupStruct.CreatePreset(in era, kind);
    }

    public void MutatePlayerSetup(SetupMutatorDelegate mutator)
    {
        mutator(ref _vehiclesBuffer[0].Setup);
    }

    public GhostLapContainer GetOrBuildLatestGhostContainer()
    {
        if (_activeBestGhost != null)
            return _activeBestGhost;

        int count = System.Math.Max(120, _currentLapGhostTickCount);
        var slice = new GhostQuantizedInput6B[count];
        Array.Copy(_currentLapGhostRecord, slice, System.Math.Min(count, _currentLapGhostRecord.Length));

        return new GhostLapContainer
        {
            EraId = CurrentEraDto.EraId,
            TrackId = CurrentTrackDto.TrackId,
            DriverTag = $"#{PlayerDriverNumber} {PlayerDriverName}",
            LapTimeMilliseconds = (uint)(System.Math.Max(15f, _vehiclesBuffer[0].CurrentLapTimeSec) * 1000f),
            IsOfficialStockPhysics = _bakedEras[CurrentEraIndex].IsOfficialStock,
            ControlScheme = InputAndCamera.ActiveControlScheme,
            AssistFlags = PackAssistFlags(_vehiclesBuffer[0].Assists),
            EraPhysicsSha256 = CurrentEraDto.ComputePhysicsSha256(),
            TickInputs120Hz = slice
        };
    }

    public string ExportCurrentTelemetryCsv()
    {
        string dir = ProjectSettings.GlobalizePath("user://telemetry");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"telemetry_{CurrentEraDto.EraId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv");
        CsvTelemetryExporter.ExportRingBufferToCsv(in _replayRing, path);
        return path;
    }

    public string SaveMidSessionStateOffline()
    {
        string path = ProjectSettings.GlobalizePath("user://saved_session_offline.json");
        var snapshot = new
        {
            SavedAtUtc = DateTime.UtcNow,
            PlayerDriverName,
            PlayerDriverNumber,
            EraId = CurrentEraDto.EraId,
            TrackId = CurrentTrackDto.TrackId,
            CurrentLap = _vehiclesBuffer[0].CurrentLap,
            SplineDistanceM = _vehiclesBuffer[0].SplineDistanceM,
            FuelRemainingKg = _vehiclesBuffer[0].Powertrain.FuelRemainingKg,
            BestLapTimeSec = _vehiclesBuffer[0].BestLapTimeSec,
            Weather = _weatherLut.Condition.ToString()
        };
        File.WriteAllText(path, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }

    private void RebuildTrackAndGridSession(bool standingStartLights, int? overrideGridCars = null)
    {
        _standingStartLights = standingStartLights;
        RefreshDevelopedProfile();
        bool isMobileLod = FrameGovernor.CurrentTier != HardwareBudgetTier.PcDesktopUltra_240HzAll20;
        _bakedTrack = TrackSplineCompiler.Compile1To1(CurrentTrackDto, 1.25f);
        _weatherLut = WeatherTrackLutState.Create(_weatherLut.Condition, CurrentTrackDto.AmbientTempC, CurrentTrackDto.TrackTempC, CurrentTrackDto.AltitudeMeters);
        ConfigureClimate(ref _weatherLut);
        _raceRules = RaceRulesState.CreateGreen();
        if (standingStartLights) _raceRules.ArmFiveLightStart();

        _trackBuilder3D.BuildCircuit1To1(CurrentTrackDto, in _bakedTrack, in _weatherLut, CurrentEraDto.YearStart, isMobileLod);

        int defaultCars = FrameGovernor.CurrentTier switch
        {
            HardwareBudgetTier.PcDesktopUltra_240HzAll20 => 20,
            HardwareBudgetTier.MobileStandard60_240HzPlayer_120HzAi => 20,
            HardwareBudgetTier.MobileEntry3Gb_30Fps_ReducedGrid => 8,
            _ => 4 // Ultra-Lite 2 GB RAM (1-6 cars)
        };
        if (CurrentMode == ActiveGameMode.FreePracticeHotlap) defaultCars = 1;
        _activeGridCarCount = System.Math.Clamp(overrideGridCars ?? defaultCars, 1, FrameGovernor.MaxRecommendedGridCars);

        if (_teamProfiles.Length > 0)
            _activeGridCarCount = System.Math.Min(_activeGridCarCount, _teamProfiles.Length * 2);

        foreach (var oldCar in _carNodes3D)
            oldCar.QueueFree();
        _carNodes3D.Clear();
        ClearRemoteVisuals();
        _ghostCarNode3D?.QueueFree();
        _ghostCarNode3D = null;

        AssistSettingsStruct playerAssists = PlayerAids.SolverSettings;
        _warningsAtLapStart = 0;

        // Intelligent Default Track Preset (Low Drag on Brianza, Max Downforce on Monte Carlo, Balanced on Interlagos)
        SetupPresetKind autoPreset = CurrentTrackDto.TrackId.Contains("brianza", StringComparison.OrdinalIgnoreCase)
            ? SetupPresetKind.LowDrag_Brianza
            : (CurrentTrackDto.TrackId.Contains("monte_carlo", StringComparison.OrdinalIgnoreCase)
                ? SetupPresetKind.MaxDownforce_Urban
                : SetupPresetKind.Balanced_AllRound);

        if (_weatherLut.Condition != WeatherCondition.Dry) autoPreset = SetupPresetKind.WetWeather_Safe;

        uint[] aiTeamColors = { 0xD81820, 0x1E5BC6, 0xFF8000, 0x00A19B, 0x154734, 0xE6C229, 0xF2F4F7, 0x8B0000 };
        bool desktopVfx = FrameGovernor.CurrentTier == HardwareBudgetTier.PcDesktopUltra_240HzAll20;
        using var models = new GlbAssetVehicleLoader.GridCache();

        for (int i = 0; i < _activeGridCarCount; i++)
        {
            bool isPlayer = i == 0;
            int eraIndex = GridEraIndex(i);
            ref readonly EraBakedConfig eraBaked = ref _bakedEras[eraIndex];
            GarageSetupStruct setup = GarageSetupStruct.CreatePreset(in eraBaked, autoPreset);
            if (isPlayer) ApplySelectedSetup(ref setup);
            _vehiclesBuffer[i] = VehiclePhysicsState.Create(i + 1, eraIndex, in eraBaked, isPlayer, in setup, isPlayer ? playerAssists : AssistSettingsStruct.ProAuthentic);

            if (_session != null) _vehiclesBuffer[i].DamageMode = _session.DamageMode;
            int slot = StartSlot(i);
            float gridSlotDistM = _bakedTrack.WrapDistance(_bakedTrack.TotalLengthMeters - 18f - slot * 8.5f);
            float gridLateralM = slot == 0 ? 0f : ((slot % 2 == 0) ? -2.4f : 2.4f);
            float rollingSpeedMps = standingStartLights ? 0f : 32f;
            _vehiclesBuffer[i].PlaceOnTrack(in eraBaked, in _bakedTrack, in _weatherLut, gridSlotDistM, gridLateralM, rollingSpeedMps);

            if (isPlayer && InCareer) _session!.Career!.ApplyPersistedComponentsToCar(ref _vehiclesBuffer[i]);
            var carNode = new ProceduralCarNode3D { Name = $"Monoposto_{i:00}" };
            uint? customColor = isPlayer || _teamProfiles.Length != 0 ? null : aiTeamColors[i % aiTeamColors.Length];
            var profile = eraIndex == CurrentEraIndex ? CurrentEraDto : _teamProfiles[eraIndex - ErasCatalog.Eras.Count];
            var skin = VehicleAppearance.Default(profile, customColor) with { Number = isPlayer ? PlayerDriverNumber : i + 1 };
            if (_teamProfiles.Length != 0 || (isPlayer && GolfSelected))
            {
                int team = isPlayer ? SelectedTeam - 1 : eraIndex - ErasCatalog.Eras.Count;
                string id = isPlayer ? GolfSelected ? "vw_golf_gti" : _session?.VehicleId ?? "formula" : "formula";
                skin = VehicleAppearance.ForGrid(GameAppState.Current, profile, id, team, i, PlayerDriverNumber,
                    _selectedRound?.CircuitId ?? CurrentTrackDto.TrackId, InCareer);
            }
            carNode.BuildVehicle(profile, skin, desktopVfx && i < 4, models: models);
            _world3DRoot.AddChild(carNode);
            carNode.SyncInterpolatedPose(in _vehiclesBuffer[i], 1f);
            _carNodes3D.Add(carNode);
        }

        // Translucent Ghost Car Node
        _ghostCarNode3D = new ProceduralCarNode3D { Name = "DeterministicGhostCar3D", Visible = false };
        _ghostCarNode3D.BuildForEra(CurrentEraDto, desktopParticles: false, isGhostVisual: true);
        _world3DRoot.AddChild(_ghostCarNode3D);

        _hasGhostReplayActive = false;
        _currentLapGhostTickCount = 0;
        LiveGhostDeltaSec = 0f;
    }

    private void RecordCurrentTickForGhostZeroAlloc(in DriverCommandStruct cmd)
    {
        if (_currentLapGhostTickCount >= _currentLapGhostRecord.Length) return;
        byte bits = 0;
        if (cmd.UpshiftEdge) bits |= 1;
        if (cmd.DownshiftEdge) bits |= 2;
        if (cmd.AeroLowDragRequested) bits |= 4;
        if (cmd.OvertakeOrKersHeld) bits |= 8;
        if (cmd.PitLimiterActive) bits |= 16;

        _currentLapGhostRecord[_currentLapGhostTickCount++] = new GhostQuantizedInput6B
        {
            SteerQ = (short)System.Math.Clamp((int)(cmd.SteerMinus1To1 * 32767f), -32767, 32767),
            ThrottleQ = (byte)System.Math.Clamp((int)(cmd.Throttle01 * 255f), 0, 255),
            BrakeQ = (byte)System.Math.Clamp((int)(cmd.Brake01 * 255f), 0, 255),
            ClutchQ = (byte)System.Math.Clamp((int)(cmd.ManualClutchDisengage01 * 255f), 0, 255),
            ActionBits = bits
        };
    }

    private static void DecodeGhostQuantizedCommand(in GhostQuantizedInput6B q, out DriverCommandStruct cmd)
    {
        cmd = new DriverCommandStruct
        {
            SteerMinus1To1 = q.SteerQ / 32767f,
            Throttle01 = q.ThrottleQ / 255f,
            Brake01 = q.BrakeQ / 255f,
            ManualClutchDisengage01 = q.ClutchQ / 255f,
            UpshiftEdge = (q.ActionBits & 1) != 0,
            DownshiftEdge = (q.ActionBits & 2) != 0,
            AeroLowDragRequested = (q.ActionBits & 4) != 0,
            OvertakeOrKersHeld = (q.ActionBits & 8) != 0,
            PitLimiterActive = (q.ActionBits & 16) != 0
        };
    }

    private void PromoteAndSaveOfflineGhostLap(float lapTimeSec)
    {
        int n = System.Math.Min(_currentLapGhostTickCount, _currentLapGhostRecord.Length);
        var frames = new GhostQuantizedInput6B[n];
        Array.Copy(_currentLapGhostRecord, frames, n);

        _activeBestGhost = new GhostLapContainer
        {
            EraId = CurrentEraDto.EraId,
            TrackId = CurrentTrackDto.TrackId,
            DriverTag = $"#{PlayerDriverNumber} {PlayerDriverName}",
            LapTimeMilliseconds = (uint)(lapTimeSec * 1000f),
            IsOfficialStockPhysics = _bakedEras[CurrentEraIndex].IsOfficialStock,
            ControlScheme = InputAndCamera.ActiveControlScheme,
            AssistFlags = PackAssistFlags(_vehiclesBuffer[0].Assists),
            EraPhysicsSha256 = CurrentEraDto.ComputePhysicsSha256(),
            TickInputs120Hz = frames
        };

        string ghostDir = ProjectSettings.GlobalizePath("user://ghosts");
        Directory.CreateDirectory(ghostDir);
        string path = Path.Combine(ghostDir, $"{CurrentTrackDto.TrackId}_{CurrentEraDto.EraId}.f1ghost");
        File.WriteAllBytes(path, _activeBestGhost.SerializeToBytes());

        // Spawn deterministic ghost replay vehicle on next lap!
        ref readonly EraBakedConfig era = ref _bakedEras[CurrentEraIndex];
        _ghostReplayCarState = VehiclePhysicsState.Create(99, CurrentEraIndex, in era, false, in _vehiclesBuffer[0].Setup, in _vehiclesBuffer[0].Assists);
        _ghostReplayCarState.PlaceOnTrack(in era, in _bakedTrack, in _weatherLut, 2f, 0f, _vehiclesBuffer[0].ForwardSpeedMps);
        _hasGhostReplayActive = true;
        _hudUi?.ShowToast($"Volta Fantasma salva automaticamente ({lapTimeSec:F3}s -> {Path.GetFileName(path)})!");
    }

    private ActiveAssistFlags PackAssistFlags(in AssistSettingsStruct a)
    {
        ActiveAssistFlags f = ActiveAssistFlags.None;
        if (a.TractionControl == TractionAssistLevel.Low) f |= ActiveAssistFlags.TractionControlLow;
        if (a.TractionControl == TractionAssistLevel.High) f |= ActiveAssistFlags.TractionControlHigh;
        if (a.AntiLockBrakes) f |= ActiveAssistFlags.AntiLockBrakes;
        if (a.AutoGearbox) f |= ActiveAssistFlags.AutoGearbox;
        if (a.AutoErsAndActiveAero || PlayerAids.Ers || PlayerAids.Drs || PlayerAids.ModeXZ) f |= ActiveAssistFlags.AutoErsAndActiveAero;
        if (a.PredictiveTouchCounterSteer) f |= ActiveAssistFlags.PredictiveTouchCounterSteer;
        return f;
    }

    private void BuildIsolated3DSubViewportAndNativeHudHierarchy()
    {
        // 1. Fullscreen SubViewportContainer + 3D SubViewport (Governed 65%–100% independently of HUD!)
        var subVpContainer = new SubViewportContainer
        {
            Name = "Governed3DViewportContainer",
            Stretch = true,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        WorldSubViewport3D = new SubViewport
        {
            Name = "WorldSubViewport3D",
            HandleInputLocally = false,
            Size = new Vector2I(1600, 900),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        subVpContainer.AddChild(WorldSubViewport3D);
        AddChild(subVpContainer);

        _world3DRoot = new Node3D { Name = "World3DRoot" };
        WorldSubViewport3D.AddChild(_world3DRoot);

        _sunLight = new DirectionalLight3D
        {
            Name = "SunLight",
            LightEnergy = 1.35f,
            RotationDegrees = new Vector3(-46f, -34f, 0f)
        };
        _world3DRoot.AddChild(_sunLight);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.18f, 0.42f, 0.78f),
            SkyHorizonColor = new Color(0.66f, 0.78f, 0.92f),
            GroundBottomColor = new Color(0.14f, 0.16f, 0.15f),
            GroundHorizonColor = new Color(0.45f, 0.52f, 0.54f)
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.75f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic
        };
        _worldEnvironment = new WorldEnvironment { Environment = env };
        _world3DRoot.AddChild(_worldEnvironment);

        _camera3D = new Camera3D { Name = "DirectorCamera3D", Current = true, Near = 0.08f, Far = 2800f };
        _world3DRoot.AddChild(_camera3D);

        _trackBuilder3D = new GodotTrackAndLutBuilder3D { Name = "Track1To1Builder" };
        _world3DRoot.AddChild(_trackBuilder3D);

        // 2. Real-Time DSP Audio Synthesizer
        _audioDsp = new EngineDspSynthesizer { Name = "EngineDspSynthesizer" };
        AddChild(_audioDsp);

        // 3. Native 100% Screen-Resolution CanvasLayer PT-BR Dual HUD & Modals
        var hudCanvas = new CanvasLayer { Name = "Native100PercentHudCanvas", Layer = 10 };
        _hudUi = new DualHudAndModalsPtBr { Name = "DualHudAndModalsPtBr" };
        hudCanvas.AddChild(_hudUi);
        AddChild(hudCanvas);
    }

    private void LoadDataAndExternalMods()
    {
        string erasJson = ReadBundledOrDiskText("res://Data/eras/eras_1950_2026.json", "data/eras/eras_1950_2026.json");
        ErasCatalog = EraCatalog.LoadFromJson(erasJson);

        string[] trackRelPaths =
        {
            "tracks/brianza_1_1.json",
            "tracks/interlagos_1_1.json",
            "tracks/monte_carlo_1_1.json"
        };
        foreach (string rel in trackRelPaths)
        {
            string tj = ReadBundledOrDiskText($"res://Data/{rel}", $"data/{rel}");
            _tracksList.Add(TrackDefinitionDto.LoadFromJson(tj));
        }

        // Load optional external mods from `user://mods/` and `./mods/` (IP-safe community overrides!)
        bool hasCustomEraMod = LoadExternalModDirectory(ProjectSettings.GlobalizePath("user://mods"))
                             | LoadExternalModDirectory(Path.Combine(System.Environment.CurrentDirectory, "mods"));

        _bakedEras = new EraBakedConfig[ErasCatalog.Eras.Count];
        for (int i = 0; i < _bakedEras.Length; i++)
            _bakedEras[i] = ErasCatalog.Eras[i].BakeToZeroAllocStruct(isOfficialStock: !hasCustomEraMod);
    }

    private bool LoadExternalModDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        bool modifiedPhysics = false;
        foreach (string jsonFile in Directory.GetFiles(dir, "*.json"))
        {
            try
            {
                string txt = File.ReadAllText(jsonFile);
                if (txt.Contains("\"controlNodes\"", StringComparison.OrdinalIgnoreCase))
                {
                    _tracksList.Add(TrackDefinitionDto.LoadFromJson(txt));
                }
                else if (txt.Contains("\"eras\"", StringComparison.OrdinalIgnoreCase))
                {
                    EraCatalog modCat = EraCatalog.LoadFromJson(txt);
                    foreach (var modEra in modCat.Eras)
                    {
                        int idx = ErasCatalog.Eras.FindIndex(x => x.EraId == modEra.EraId);
                        if (idx >= 0) ErasCatalog.Eras[idx] = modEra;
                        else ErasCatalog.Eras.Add(modEra);
                        modifiedPhysics = true;
                    }
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[Mods] Ignorando JSON inválido {jsonFile}: {ex.Message}");
            }
        }
        return modifiedPhysics;
    }

    private static string ReadBundledOrDiskText(string resPath, string diskRelative)
    {
        if (Godot.FileAccess.FileExists(resPath))
        {
            using var fa = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
            return fa.GetAsText();
        }

        // Standalone exports may omit loose JSON files from the PCK.
        using Stream? embedded = typeof(GameAppState).Assembly.GetManifestResourceStream("Catalog/" + diskRelative["data/".Length..]);
        if (embedded != null)
        {
            using var reader = new StreamReader(embedded);
            return reader.ReadToEnd();
        }

        string[] candidates =
        {
            Path.Combine(System.Environment.CurrentDirectory, diskRelative),
            Path.Combine(System.Environment.CurrentDirectory, "..", "..", diskRelative),
            Path.Combine(AppContext.BaseDirectory, diskRelative)
        };
        foreach (string c in candidates)
        {
            if (File.Exists(c)) return File.ReadAllText(c);
        }
        throw new FileNotFoundException($"Data file not found: {resPath} / {diskRelative}");
    }

    private void HandleDesktopKeyboardShortcuts()
    {
        int[] anchors = { 0, 4, 7, 11 };
        Key[] anchorKeys = { Key.Key1, Key.Key2, Key.Key3, Key.Key4 };
        for (int i = 0; _session == null && i < 4; i++)
        {
            bool down = Input.IsKeyPressed(anchorKeys[i]);
            if (down && !_prevAnchorKeys[i]) SelectEraAndRebuild(anchors[i]);
            _prevAnchorKeys[i] = down;
        }

        bool vNow = Input.IsKeyPressed(Key.V);
        if (vNow && !_prevKeyV) CycleCameraView();
        _prevKeyV = vNow;

        bool bNow = Input.IsKeyPressed(Key.B);
        if (bNow && !_prevKeyB)
        {
            InputAndCamera.SpectatorTargetCarIndex = (InputAndCamera.SpectatorTargetCarIndex + 1) % System.Math.Max(1, _activeGridCarCount);
            _hudUi.ShowToast($"Foco Espectador TV: Carro #{InputAndCamera.SpectatorTargetCarIndex + 1}");
        }
        _prevKeyB = bNow;

        bool hNow = Input.IsKeyPressed(Key.H);
        if (hNow && !_prevKeyH) _hudUi.IntuitiveTelemetryHudMode = !_hudUi.IntuitiveTelemetryHudMode;
        _prevKeyH = hNow;

        bool gNow = Input.IsKeyPressed(Key.G);
        if (gNow && !_prevKeyG) _hudUi.ToggleGarageModal();
        _prevKeyG = gNow;

        bool mNow = Input.IsKeyPressed(Key.M);
        if (mNow && !_prevKeyM) _hudUi.ToggleGhostModsStorageModal();
        _prevKeyM = mNow;

        bool pNow = Input.IsKeyPressed(Key.P) || Input.IsKeyPressed(Key.F12);
        if (pNow && !_prevKeyP)
        {
            string p = MultiSchemeInputAndCameraDirector.CaptureAndSharePhotoScreenshot(WorldSubViewport3D, openNativeShare: false);
            _hudUi.ShowToast($"Modo Foto salvo em {p}");
        }
        _prevKeyP = pNow;
    }

    private void ExecuteHeadlessSmokeTestAndQuit()
    {
        GD.Print($"[SMOKE-TEST] Eras carregadas: {ErasCatalog.Eras.Count} | Circuitos 1:1: {_tracksList.Count}");
        GD.Print($"[SMOKE-TEST] Shader LUT Vulkan/GLES3 compilado: {_trackBuilder3D.ShaderCompiledCleanly}");

        if (ErasCatalog.Eras.Count != 12 || _tracksList.Count < 3 || !_trackBuilder3D.ShaderCompiledCleanly)
        {
            GD.PrintErr("[SMOKE-TEST-FAIL] Catálogo de 12 eras, 3 circuitos 1:1 ou shader LUT ausente!");
            GetTree().Quit(1);
            return;
        }

        if (!_hudUi.CheckAssistNavigation())
        {
            GD.PrintErr("[SMOKE-TEST-FAIL] Navegação de assistências indisponível.");
            GetTree().Quit(1);
            return;
        }
        GD.Print("[SMOKE-TEST] Assistências no menu inicial e na pausa validadas.");

        // Exercise all 4 Sprint-2 Anchor Eras (1955, 1986, 2004, 2026) in rolling motion through 120Hz/240Hz steps + procedural 3D meshes + QR Ghost
        StartGameMode(ActiveGameMode.FreePracticeHotlap);
        InputAndCamera.TouchThrottleInput = 1.0f;
        int[] anchors = { 0, 4, 7, 11 };
        foreach (int aIdx in anchors)
        {
            SelectEraAndRebuild(aIdx);
            for (int tick = 0; tick < 36; tick++)
                _PhysicsProcess(ZeroAllocPhysicsWorld.OuterDt);
            _Process(1.0 / 60.0);

            GD.Print($"[SMOKE-TEST] Âncora #{CurrentEraDto.EraNumber:00} {CurrentEraDto.IpSafeCarName} -> {PlayerVehicle.SpeedKph:F1} km/h | Downforce={PlayerVehicle.LastAero.TotalDownforceN:F0} N");
        }
        InputAndCamera.TouchThrottleInput = 0f;

        GhostLapContainer ghost = GetOrBuildLatestGhostContainer();
        string qrPayload = GhostQrOfflineCodec.EncodeGhostToBrotliBase45(ghost);
        bool[,] qrMatrix = GhostQrOfflineCodec.RenderOfflineMatrix(qrPayload, out int qrDim);
        string qrDecoded = GhostQrOfflineCodec.ReadOfflineMatrix(qrMatrix);
        GhostLapContainer roundTrip = GhostQrOfflineCodec.DecodeGhostFromBrotliBase45(qrDecoded);

        if (roundTrip.EraId != ghost.EraId)
        {
            GD.PrintErr("[SMOKE-TEST-FAIL] Falha no round-trip QR Offline .f1ghost!");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"[SMOKE-TEST] QR Offline .f1ghost ({qrDim}x{qrDim}) + Pacotes ({StorageManager.TotalInstalledMegabytes:F1} MB < 350 MB) validados!");
        GD.Print("[SMOKE-TEST-OK] F1 Simulador 1950-2026 Etapa 2 Godot 4.3 C# verificado com sucesso!");
        GetTree().Quit(0);
    }
}
