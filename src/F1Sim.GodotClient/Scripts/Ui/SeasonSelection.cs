using System;
using F1Sim.Core;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SeasonSelection : SelectionPage
{
    protected override int Step => 0;
    protected override string Heading => "Escolha a temporada";

    protected override int Populate()
    {
        // Generate the timeline without loading all 77 JSON files into the mobile cache.
        for (int year = HistoricalSeasonRepository.LastSeasonYear; year >= HistoricalSeasonRepository.FirstSeasonYear; year--)
            AddOption($"{year - HistoricalSeasonRepository.FirstSeasonYear + 1}ª", $"Temporada {year}", Era(year));
        return HistoricalSeasonRepository.LastSeasonYear - App.Year;
    }

    private static string Era(int year) => year switch
    {
        <= 1967 => "Clássicos",
        <= 1982 => "Asas e efeito solo",
        <= 1988 => "Turbo",
        <= 1997 => "Slicks",
        <= 2008 => "Pneus sulcados",
        <= 2013 => "Retorno dos slicks",
        <= 2021 => "Híbridos",
        <= 2025 => "Efeito solo",
        _ => "Aero ativa"
    };

    protected override void ShowChoice(int index)
    {
        int year = HistoricalSeasonRepository.LastSeasonYear - index;
        if (App.Year != year)
        {
            App.Year = year;
            App.RoundIndex = App.TeamIndex = 0;
            App.Weather = WeatherCondition.Dry;
        }
        var season = Season;
        var spec = season.AnnualRegulationSpec;
        var champion = season.WorldDriversChampion;
        var summary = spec.RegulationHighlightPtBr;
        if (summary.StartsWith("Especificação técnica histórica", StringComparison.Ordinal))
        {
            string fuel = spec.HasRefueling ? "Reabastecimento permitido" : "Sem reabastecimento";
            string aero = spec.HasDrs ? " com DRS" : "";
            summary = $"Motor de {spec.EngineCylinders} cilindros e limite de {spec.MaxRpm.ToString("N0", PtBr)} rpm. " +
                $"{fuel} durante a prova. Chassi de {spec.ChassisWidthM.ToString("N2", PtBr)} m de largura{aero}.";
        }
        Kicker($"Mundial de pilotos    /    {season.TotalRounds} etapas    /    {season.TotalConstructors} equipes");
        Info.AddChild(Broadcast.Text(year.ToString(), 78, Broadcast.White, true));
        Kicker("Regulamento técnico");
        Info.AddChild(Wrap(summary));
        Metrics(("Peso mínimo", $"{spec.MinWeightKg:0} kg"),
            ("Potência", $"{spec.CombinedPeakPowerKw:0} kW"), ("Aro", $"{spec.WheelRimInches} pol."));
        Rule();
        Kicker("Campeão de pilotos");
        Info.AddChild(Wrap(champion.FullName, 34, Broadcast.White, true));
        Info.AddChild(Wrap($"{champion.ConstructorName}   /   {champion.Points.ToString("0.##", PtBr)} pontos", 21, Broadcast.Muted));
        Rule();
        bool installed = App.IsSeasonInstalled(year);
        Info.AddChild(Wrap(installed ? "Pacote local disponível" : "Dados e pistas disponíveis   /   Arte modular sob demanda",
            20, installed ? Broadcast.Green : Broadcast.White, true));
    }
}
