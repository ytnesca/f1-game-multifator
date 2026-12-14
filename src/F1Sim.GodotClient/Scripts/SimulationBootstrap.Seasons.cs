using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Weather;

namespace F1Sim.GodotClient.Scripts;

public partial class SimulationBootstrap
{
    private EraPhysicsConfig? _eraBeforeSeason;
    private EraBakedConfig _originalBaked;
    private bool _developmentPending;
    public int SelectedYear { get; private set; } = 2026;
    public int SelectedTeam { get; private set; } = 1;
    public bool GolfSelected { get; private set; }
    public float PracticeDevelopment { get; private set; }

    private void ResetSeasonOverride()
    {
        if (_eraBeforeSeason == null) return;
        ErasCatalog.Eras[CurrentEraIndex] = _eraBeforeSeason;
        _bakedEras[CurrentEraIndex] = _originalBaked;
        _eraBeforeSeason = null;
        GolfSelected = false;
        _developmentPending = false;
        PracticeDevelopment = 0f;
    }

    public void SelectSeasonAndRebuild(int year, int team = 1, float upgrades = 0f, bool golf = false)
    {
        ResetSeasonOverride();
        int index = ErasCatalog.Eras.FindIndex(e => year >= e.YearStart && year <= e.YearEnd);
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(year));
        var basis = ErasCatalog.Eras[index];
        var profile = golf ? SeasonProfiles.GolfGti() : SeasonProfiles.Formula(basis, year, team, upgrades);
        CurrentEraIndex = index;
        SelectedYear = year;
        SelectedTeam = team;
        GolfSelected = golf;
        _eraBeforeSeason = basis;
        _originalBaked = _bakedEras[index];
        PracticeDevelopment = golf ? 0f : upgrades;
        ErasCatalog.Eras[index] = profile;
        _bakedEras[index] = profile.BakeToZeroAllocStruct(isOfficialStock: false);
        if (!golf)
        {
            // Additional indices address immutable team variants, not menu entries.
            int count = SeasonProfiles.TeamCount(year);
            int first = ErasCatalog.Eras.Count;
            Array.Resize(ref _bakedEras, first + count);
            for (int i = 0; i < count; ++i)
                _bakedEras[first + i] = SeasonProfiles.Formula(basis, year, i + 1).BakeToZeroAllocStruct(false);
        }
        RebuildTrackAndGridSession(standingStartLights: CurrentMode != ActiveGameMode.FreePracticeHotlap);
        _hudUi.ShowToast(profile.EraTitlePtBr);
    }

    private void ApplyOpponentTeam(ref VehiclePhysicsState vehicle, int slot)
    {
        if (_eraBeforeSeason == null || GolfSelected) return;
        int team = (SelectedTeam - 1 + slot / 2) % SeasonProfiles.TeamCount(SelectedYear);
        vehicle.EraIndex = ErasCatalog.Eras.Count + team;
    }

    private void OnPracticeCompleted()
    {
        if (_eraBeforeSeason == null || GolfSelected || PracticeDevelopment >= 1f) return;
        PracticeDevelopment = MathF.Min(1f, PracticeDevelopment + 0.05f);
        _developmentPending = true;
    }

    private void RefreshDevelopedProfile()
    {
        if (!_developmentPending || _eraBeforeSeason == null || GolfSelected) return;
        var profile = SeasonProfiles.Formula(_eraBeforeSeason, SelectedYear, SelectedTeam, PracticeDevelopment);
        ErasCatalog.Eras[CurrentEraIndex] = profile;
        _bakedEras[CurrentEraIndex] = profile.BakeToZeroAllocStruct(isOfficialStock: false);
        _developmentPending = false;
    }

    private void ConfigureClimate(ref WeatherTrackLutState weather)
    {
        weather.ApplyCircuitClimate(CurrentTrackDto.TrackId);
    }
}
