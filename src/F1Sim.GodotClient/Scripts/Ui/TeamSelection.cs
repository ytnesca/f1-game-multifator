using System;
using F1Sim.Mods;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class TeamSelection : SelectionPage
{
    protected override int Step => 2;
    protected override string Heading => $"Escolha a equipe   /   {App.Year}";

    private static Color Livery(ResolvedTeamPresentation team) =>
        Color.FromHtml($"{team.PrimaryLiveryHex:X6}");

    protected override int Populate()
    {
        var teams = Season.Constructors;
        foreach (var entry in teams)
        {
            var presentation = App.Mods.ResolveSeasonTeamOverlay(App.Year, entry);
            AddOption(entry.ChampionshipPosition.ToString("00"), presentation.DisplayConstructorName,
                entry.ProportionalPerformanceIndex.ToString("0.0%", PtBr), Livery(presentation));
        }
        return Math.Clamp(App.TeamIndex, 0, teams.Count - 1);
    }

    protected override void ShowChoice(int index)
    {
        App.TeamIndex = index;
        var team = Team;
        var presentation = App.Mods.ResolveSeasonTeamOverlay(App.Year, team);
        var stripe = Broadcast.HBox(4);
        foreach (var color in new[] { presentation.PrimaryLiveryHex, presentation.SecondaryLiveryHex, presentation.AccentLiveryHex })
            stripe.AddChild(new ColorRect
            {
                Color = Color.FromHtml($"{color:X6}"), CustomMinimumSize = new Vector2(0, 8),
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            });
        Info.AddChild(stripe);
        Kicker($"Construtor    /    {presentation.DisplayChassisCode}");
        Info.AddChild(Wrap(presentation.DisplayConstructorName, 44, Broadcast.White, true));
        if (!string.IsNullOrWhiteSpace(presentation.HistoricalSponsorTitle))
            Info.AddChild(Wrap(presentation.HistoricalSponsorTitle, 20, Broadcast.Muted));
        Metrics(("Motor", presentation.DisplayEngineBadge), ("Pneus", team.TireSupplier));
        Rule();
        Kicker("Desempenho em relação ao líder");
        var row = Broadcast.HBox(20);
        var gauge = new ProgressBar
        {
            ShowPercentage = false, MaxValue = 1, Step = 0.00001, Value = team.ProportionalPerformanceIndex,
            CustomMinimumSize = new Vector2(0, 18), SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore
        };
        gauge.AddThemeStyleboxOverride("background", Broadcast.Box(Broadcast.Line, 0, 3));
        gauge.AddThemeStyleboxOverride("fill", Broadcast.Box(Livery(presentation).Lerp(Broadcast.White, 0.25f), 0, 3));
        row.AddChild(gauge);
        row.AddChild(Broadcast.Text(team.ProportionalPerformanceIndex.ToString("0.0%", PtBr), 27, Broadcast.White, true));
        Info.AddChild(row);
        Rule();
        Kicker("Comportamento térmico");
        var bias = team.FrontRearThermalBias;
        string axle = bias > 0 ? "Dianteiro" : bias < 0 ? "Traseiro" : "Neutro";
        Metrics(("Geração de calor", team.TireHeatGenerationScale.ToString("0.0%", PtBr)),
            ("Viés por eixo", $"{axle} {MathF.Abs(bias).ToString("0.0%", PtBr)}"),
            ("Refrigeração", team.TireCoolingDuctEfficiency.ToString("0.0%", PtBr)));
    }
}
