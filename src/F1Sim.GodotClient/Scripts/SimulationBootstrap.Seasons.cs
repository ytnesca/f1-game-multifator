using System;
using F1Sim.Core;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;

namespace F1Sim.GodotClient.Scripts;

public partial class SimulationBootstrap
{
    private CalendarRoundDto? _selectedRound;
    private EraPhysicsConfig[] _teamProfiles = Array.Empty<EraPhysicsConfig>();
    private EraPhysicsConfig? _eraBeforeSeason;
    private EraBakedConfig _originalBaked;
    private bool _developmentPending;
    public int SelectedYear { get; private set; } = 2026;
    public int SelectedTeam { get; private set; } = 1;
    public bool GolfSelected { get; private set; }
    public float PracticeDevelopment { get; private set; }
    public string PlayerDriverName { get; private set; } = "Piloto local";
    public int PlayerDriverNumber { get; private set; } = 1;
    public ref readonly EraBakedConfig PlayerEra => ref _bakedEras[CurrentEraIndex];

    private void ConfigureSelectedRace(GameAppState app)
    {
        _selectedRound = app.Repository.GetCalendar(app.Year).Rounds[app.RoundIndex];
        var track = TrackDefinitionDto.LoadFromFile(app.Repository.ResolveTrackDefinitionPath(_selectedRound.CircuitId));
        int index = _tracksList.FindIndex(item => item.TrackId == track.TrackId);
        if (index < 0)
        {
            index = _tracksList.Count;
            _tracksList.Add(track);
        }
        else _tracksList[index] = track;
        CurrentTrackIndex = index;
        _weatherLut.Condition = app.Weather;
        ConfigureSeason(app.Year, app.TeamIndex + 1,
            app.CareerRace ? app.Career!.CurrentSeasonRdPerformanceBonus : 0f, golf: false);
        if (app.VehicleId != "formula")
        {
            var model = VehicleCatalog.Resolve(app, app.VehicleId);
            ErasCatalog.Eras[CurrentEraIndex] = model;
            _bakedEras[CurrentEraIndex] = model.BakeToZeroAllocStruct(isOfficialStock: false);
            GolfSelected = model.FrontWheelDrive;
        }
        PlayerDriverName = app.DriverName;
        PlayerDriverNumber = app.DriverNumber;
    }

    private void ResetSeasonOverride()
    {
        if (_eraBeforeSeason == null) return;
        ErasCatalog.Eras[CurrentEraIndex] = _eraBeforeSeason;
        _bakedEras[CurrentEraIndex] = _originalBaked;
        _eraBeforeSeason = null;
        _teamProfiles = Array.Empty<EraPhysicsConfig>();
        GolfSelected = false;
        _developmentPending = false;
        PracticeDevelopment = 0f;
    }

    public void SelectSeasonAndRebuild(int year, int team = 1, float upgrades = 0f, bool golf = false)
    {
        ConfigureSeason(year, team, upgrades, golf);
        RebuildTrackAndGridSession(standingStartLights: CurrentMode != ActiveGameMode.FreePracticeHotlap);
        _hudUi.ShowToast(CurrentEraDto.EraTitlePtBr);
    }

    private void ConfigureSeason(int year, int team, float upgrades, bool golf)
    {
        ResetSeasonOverride();
        int index = ErasCatalog.Eras.FindIndex(e => year >= e.YearStart && year <= e.YearEnd);
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(year));

        EraPhysicsConfig profile;
        if (golf) profile = SeasonProfiles.GolfGti();
        else
        {
            // Resolve every constructor against the unchanged era, then install the player's override.
            var repository = GameAppState.Current.Repository;
            var constructors = repository.GetSeason(year).Constructors;
            team = Math.Clamp(team, 1, constructors.Count);
            int first = ErasCatalog.Eras.Count;
            _teamProfiles = new EraPhysicsConfig[constructors.Count];
            Array.Resize(ref _bakedEras, first + constructors.Count);
            for (int i = 0; i < constructors.Count; i++)
            {
                _teamProfiles[i] = repository.BuildAnnualConstructorCarConfig(ErasCatalog, year,
                    constructors[i].ConstructorId, i == team - 1 ? upgrades : 0f);
                var presentation = GameAppState.Current.Mods.ResolveSeasonTeamOverlay(year, constructors[i]);
                _teamProfiles[i].PrimaryLiveryHex = presentation.PrimaryLiveryHex;
                _teamProfiles[i].SecondaryLiveryHex = presentation.SecondaryLiveryHex;
                _bakedEras[first + i] = _teamProfiles[i].BakeToZeroAllocStruct(isOfficialStock: false);
            }
            profile = _teamProfiles[team - 1];
        }

        CurrentEraIndex = index;
        SelectedYear = year;
        SelectedTeam = team;
        GolfSelected = golf;
        _eraBeforeSeason = ErasCatalog.Eras[index];
        _originalBaked = _bakedEras[index];
        PracticeDevelopment = golf ? 0f : upgrades;
        ErasCatalog.Eras[index] = profile;
        _bakedEras[index] = profile.BakeToZeroAllocStruct(isOfficialStock: false);
    }

    private int GridEraIndex(int slot) => slot == 0 || _teamProfiles.Length == 0
        ? CurrentEraIndex
        : ErasCatalog.Eras.Count + (SelectedTeam - 1 + slot / 2) % _teamProfiles.Length;

    private void OnPracticeCompleted()
    {
        if (_eraBeforeSeason == null || GolfSelected || PracticeDevelopment >= 1f) return;
        PracticeDevelopment = MathF.Min(1f, PracticeDevelopment + 0.05f);
        _developmentPending = true;
    }

    private void RefreshDevelopedProfile()
    {
        if (!_developmentPending || _eraBeforeSeason == null || GolfSelected) return;
        var repository = GameAppState.Current.Repository;
        string id = repository.GetSeason(SelectedYear).Constructors[SelectedTeam - 1].ConstructorId;
        var profile = repository.BuildAnnualProportionalCarConfig(SelectedYear, id, PracticeDevelopment);
        _teamProfiles[SelectedTeam - 1] = ErasCatalog.Eras[CurrentEraIndex] = profile;
        _bakedEras[CurrentEraIndex] = profile.BakeToZeroAllocStruct(isOfficialStock: false);
        _bakedEras[ErasCatalog.Eras.Count + SelectedTeam - 1] = _bakedEras[CurrentEraIndex];
        _developmentPending = false;
    }

    private void ConfigureClimate(ref WeatherTrackLutState weather)
    {
        if (_selectedRound == null)
        {
            weather.ApplyCircuitClimate(CurrentTrackDto.TrackId);
            return;
        }
        bool dryOnly = _selectedRound.RainDisabled || _selectedRound.CircuitId is "losail" or "yas_marina";
        weather = GameAppState.Current.Repository.SampleGeographicWeatherForGrandPrix(
            _selectedRound.CircuitId, _selectedRound.Month, 0f, dryOnly ? WeatherCondition.Dry : weather.Condition);
    }

    public bool TryOrderPit(TireCompoundType next, bool repair, float wingScale, float refuelKg, out string reason)
    {
        ref var car = ref _vehiclesBuffer[0];
        if (_bakedTrack.IsFlatProvingGround || _bakedTrack.PitEntryM == _bakedTrack.PitExitM ||
            _bakedTrack.PitSpeedLimitMps <= 0f || car.Damage.IsTerminalFailure || car.IsRetiredDnf)
        {
            reason = "Parada indisponível nesta pista ou para este carro.";
            return false;
        }
        // The UI chooses an absolute front-wing setting. Core validates a change per stop.
        float delta = Math.Clamp(wingScale, 0.70f, 1.35f) - car.Setup.FrontWingScale;
        if (!GameAppState.Current.Repository.TryBuildValidatedPitStopOrder(in PlayerEra,
                next, repair, delta, refuelKg, out var order, out reason)) return false;

        if (InCareer)
        {
            if (_session!.Career!.TryRequestCareerPitStop(ref car, in PlayerEra, in order)) return true;
            reason = "A equipe já recebeu uma ordem de parada.";
            return false;
        }
        uint seed = car.FailureSeed ^ (uint)car.CarId ^ ((uint)car.PitStop.PitStopsCompleted * 0x9e3779b9u);
        if (PitStopExecutionSystem.TryRequestStop(ref car, in PlayerEra, in order, 0.02f, seed)) return true;
        reason = "Já existe uma parada solicitada ou em andamento.";
        return false;
    }

    public void RestartRace()
    {
        _sessionElapsedSec = 0f;
        _completedLaps = 0;
        _resultsShown = _finished = false;
        _replayRing.Count = _replayRing.WriteIndex = 0;
        _activeBestGhost = null;
        _lastPlayerCmd = default;
        RebuildTrackAndGridSession(_standingStartLights, _activeGridCarCount);
    }
}
