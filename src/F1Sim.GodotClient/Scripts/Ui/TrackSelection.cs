using System;
using System.Globalization;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class TrackSelection : SelectionPage
{
    protected override int Step => 1;
    protected override string Heading => $"Escolha o circuito   /   {App.Year}";

    protected override int Populate()
    {
        var rounds = Repository.GetCalendar(App.Year).Rounds;
        foreach (var stop in rounds)
        {
            string date = DateTime.TryParseExact(stop.DateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day) ? day.ToString("dd MMM", PtBr).ToUpper(PtBr) : "";
            AddOption(stop.Round.ToString("00"), stop.Locality, date);
        }
        return Math.Clamp(App.RoundIndex, 0, rounds.Count - 1);
    }

    protected override void ShowChoice(int index)
    {
        App.RoundIndex = index;
        var stop = Round;
        var track = TrackDefinitionDto.LoadFromFile(Repository.ResolveTrackDefinitionPath(stop.CircuitId));
        var climate = Repository.GetCircuitClimate(stop.CircuitId);
        bool dryOnly = stop.RainDisabled || climate.RainDisabled || stop.CircuitId is "losail" or "yas_marina";
        if (dryOnly) App.Weather = WeatherCondition.Dry;

        Kicker($"Etapa {stop.Round:00}    /    {stop.Locality}    /    {track.CountryPtBr}");
        Info.AddChild(Wrap(stop.CircuitName, 35, Broadcast.White, true));
        var preview = new CircuitPreview { CustomMinimumSize = new Vector2(0, 205), MouseFilter = MouseFilterEnum.Ignore };
        preview.SetTrack(track);
        Info.AddChild(preview);
        Metrics(("Distância", $"{(track.OfficialLengthMeters / 1000f).ToString("0.000", PtBr)} km"),
            ("Altitude", $"{climate.AltitudeM:0} m"), ("Ambiente", $"{climate.AmbientC:0} °C"));
        Rule();
        Kicker(dryOnly ? "Clima   /   Pista sempre seca" :
            $"Clima   /   Probabilidade de chuva no mês   {climate.GetRainProbabilityForMonth(stop.Month):0%}");

        var settings = Broadcast.HBox(12);
        Info.AddChild(settings);
        var options = new ButtonGroup();
        string[] labels = ["Seco", "Garoa", "Chuva"];
        foreach (var weather in Enum.GetValues<WeatherCondition>())
        {
            if (dryOnly && weather != WeatherCondition.Dry) continue;
            var choice = Broadcast.Button(labels[(int)weather], () => App.Weather = weather);
            choice.Name = weather.ToString();
            choice.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            choice.ToggleMode = true;
            choice.ButtonGroup = options;
            var pressed = new StyleBoxFlat { BgColor = Broadcast.Red };
            pressed.SetCornerRadiusAll(6);
            choice.AddThemeStyleboxOverride("pressed", pressed);
            choice.AddThemeStyleboxOverride("hover_pressed", pressed);
            settings.AddChild(choice);
            choice.ButtonPressed = App.Weather == weather;
        }
    }
}
