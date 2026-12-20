using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using F1Sim.ModularDownload;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SimulationBootstrap
{
    private GameAppState? _session;
    private int _gridPenalty;
    private int _completedLaps;
    private float _skillOffset;
    private bool _finished;
    private bool _resultsShown;
    public bool InCareer => _session?.CareerRace == true;
    public int LapNumber => _session == null ? PlayerVehicle.CurrentLap : Math.Min(_completedLaps + 1, _session.Laps);
    public int TargetLaps => _session?.Laps ?? 0;
    public IReadOnlyList<TireCompoundType> PitChoices
    {
        get
        {
            if (_session == null || _selectedRound == null || _session.VehicleId != "formula")
                return CurrentEraDto.AllowedTireCompounds;
            return _session.Repository.GetWeekendTireAllocation(SelectedYear, _selectedRound.CircuitId).WeekendSelectableCompounds;
        }
    }

    private void BeginSession(GameAppState app)
    {
        _session = app;
        if (!app.CanDrive(app.VehicleId) || (app.VehicleId != "formula" && app.Mode != SessionGameMode.TimeTrial))
            throw new InvalidOperationException("Veículo incompatível com a sessão.");
        ConfigureSelectedRace(app);
        _skillOffset = app.Difficulty switch { "Fácil" => -0.17f, "Difícil" => 0.04f, _ => -0.04f };
        if (InCareer)
        {
            _gridPenalty = app.Resuming ? app.Checkpoint!.Penalty
                : app.Career!.PowertrainPool.PendingNextRaceGridPenaltyPositions;
        }
        StartGameMode(app.Mode switch
        {
            SessionGameMode.GrandPrix => ActiveGameMode.FullGrandPrixWeekend,
            SessionGameMode.Championship => ActiveGameMode.HistoricalChampionship,
            SessionGameMode.TimeTrial => ActiveGameMode.FreePracticeHotlap,
            _ => ActiveGameMode.QuickRace3LapsWarmTires
        });
        if (app.Resuming) RestoreCareerGrid(app.Checkpoint!);
    }

    private int StartSlot(int index)
    {
        int slot = Math.Min(_gridPenalty, _activeGridCarCount - 1);
        return index == 0 ? slot : index <= slot ? index - 1 : index;
    }

    private void ApplySelectedSetup(ref GarageSetupStruct setup)
    {
        if (_session == null) return;
        setup.BrakeTireDuctOpening01 = Math.Clamp(_session.DuctOpening, 0, 1);
        if (_session.SelectedCompound is { } type && PlayerEra.AllowsCompound(type) && PitChoices.Contains(type))
            setup.Compound = type;
        else if (_session.VehicleId == "formula" && _selectedRound != null && SelectedYear >= 2019 &&
            _session.Weather == WeatherCondition.Dry)
        {
            var tires = _session.Repository.GetWeekendTireAllocation(SelectedYear, _selectedRound.CircuitId);
            if (tires.WeekendMediumCompound is { } medium && PlayerEra.AllowsCompound(medium))
                setup.Compound = medium;
        }
    }

    private static byte[] Pack<T>(in T value) where T : unmanaged =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)).ToArray();

    public void SaveToCareerHub()
    {
        if (!InCareer || _finished) return;
        var snapshot = new GameAppState.RaceCheckpoint(SelectedYear, _session!.RoundIndex, _activeGridCarCount,
            _sessionElapsedSec, MemoryMarshal.AsBytes(_vehiclesBuffer.AsSpan(0, _activeGridCarCount)).ToArray(),
            Pack(in _raceRules), Pack(in _weatherLut), _gridPenalty, _completedLaps);
        _session.SaveSession(snapshot, in PlayerVehicle);
        ScreenRouter.Go(this, "CareerHub");
    }

    private void RestoreCareerGrid(GameAppState.RaceCheckpoint saved)
    {
        var cars = MemoryMarshal.Cast<byte, VehiclePhysicsState>(saved.Cars.AsSpan());
        if (saved.Year != SelectedYear || saved.Round != _session!.RoundIndex ||
            cars.Length != saved.Count || cars.Length is < 1 or > 20 ||
            cars[0].EraIndex != CurrentEraIndex || !cars[0].IsPlayerControlled)
            throw new InvalidDataException("A sessão salva não corresponde ao grid atual.");
        int count = Math.Min(_activeGridCarCount, saved.Count);
        for (int i = 0; i < count; i++)
        {
            if ((uint)cars[i].EraIndex >= _bakedEras.Length) throw new InvalidDataException("Perfil de veículo inválido.");
            _vehiclesBuffer[i] = cars[i];
        }
        for (int i = count; i < _activeGridCarCount; i++) _carNodes3D[i].Hide();
        _activeGridCarCount = count;
        _sessionElapsedSec = saved.Seconds;
        _completedLaps = saved.CompletedLaps;
        _raceRules = MemoryMarshal.Read<RaceRulesState>(saved.Rules);
        _weatherLut = MemoryMarshal.Read<WeatherTrackLutState>(saved.Weather);
        _session.Career!.ApplyPersistedComponentsToCar(ref _vehiclesBuffer[0], resumeMidSession: true);
        for (int i = 0; i < count; i++)
            _carNodes3D[i].SyncInterpolatedPose(in _vehiclesBuffer[i], 1f);
    }

    // Results, file I/O and navigation stay on the presentation side of the simulation tick.
    private void ShowResults()
    {
        if (_session == null || _resultsShown) return;
        _resultsShown = true;
        int position = 1;
        for (int i = 1; i < _activeGridCarCount; i++)
        {
            ref readonly var rival = ref _vehiclesBuffer[i];
            if (!rival.IsRetiredDnf && (rival.CurrentLap > PlayerVehicle.CurrentLap ||
                (rival.CurrentLap == PlayerVehicle.CurrentLap && rival.SplineDistanceM > PlayerVehicle.SplineDistanceM)))
                position++;
        }
        _session.FinishRace(in PlayerVehicle, position);
        _hudUi.ShowResults(position);
    }
}
