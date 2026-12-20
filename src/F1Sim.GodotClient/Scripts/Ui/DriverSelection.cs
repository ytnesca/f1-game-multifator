using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class DriverSelection : SelectionPage
{
    protected override int Step => 3;
    protected override string Heading => "Escolha o piloto";

    private const string ProfilePath = "user://player.cfg";
    private readonly List<HistoricalDriverEntryDto> _drivers = new();
    private readonly ConfigFile _profile = new();
    private int[] _available = [];
    private string _profileName = "";
    private int _numberIndex;
    private bool _custom;

    protected override int Populate()
    {
        // Cosmetic mods can rename a driver without changing the official grid or its numbers.
        foreach (var driver in Team.Drivers.DistinctBy(d => d.CarNumber))
        {
            string? display = LocalModLibrary.Entries.Where(e => e.Enabled).SelectMany(e => e.Manifest.DriverOverrides)
                .LastOrDefault(d => d.SeasonYear == App.Year && d.TargetDriverId == driver.DriverId)?.DisplayDriverName;
            _drivers.Add(string.IsNullOrWhiteSpace(display) ? driver : new HistoricalDriverEntryDto
            {
                DriverId = driver.DriverId, FullName = display, CarNumber = driver.CarNumber, DriverPoints = driver.DriverPoints
            });
        }
        foreach (var driver in _drivers)
            AddOption($"#{driver.CarNumber}", driver.FullName, "Titular");

        var reserved = Season.Constructors.SelectMany(c => c.Drivers).Select(d => d.CarNumber).ToHashSet();
        _available = Enumerable.Range(2, 98).Where(n => !reserved.Contains(n)).ToArray();
        _profile.Load(ProfilePath);
        _profileName = (string)_profile.GetValue("player", "name", "Jogador");
        int savedNumber = (int)_profile.GetValue("player", "number", 99);
        _numberIndex = Math.Max(0, Array.IndexOf(_available, savedNumber));
        AddOption("+", "Perfil do jogador", "Personalizar");

        int current = _drivers.FindIndex(d => d.FullName == App.DriverName && d.CarNumber == App.DriverNumber);
        if (current >= 0) return current;
        return App.DriverName == _profileName && App.DriverNumber == savedNumber ? _drivers.Count : 0;
    }

    protected override void ShowChoice(int index)
    {
        _custom = index == _drivers.Count;
        var team = App.Mods.ResolveSeasonTeamOverlay(App.Year, Team);
        Kicker($"{App.Year}   /   {team.DisplayConstructorName}   /   {team.DisplayChassisCode}");
        if (_custom)
        {
            Kicker("Nome do jogador");
            var name = new LineEdit
            {
                Name = "PlayerName", Text = _profileName, MaxLength = 30,
                PlaceholderText = "Digite seu nome", CustomMinimumSize = new Vector2(0, 65),
                SelectAllOnFocus = true, VirtualKeyboardEnabled = true
            };
            name.AddThemeFontSizeOverride("font_size", 28);
            name.AddThemeStyleboxOverride("normal", Broadcast.Box(Broadcast.Ink, 12, 6, Broadcast.Line));
            name.AddThemeStyleboxOverride("focus", Broadcast.Box(Colors.Transparent, 12, 6, Broadcast.Red));
            name.TextChanged += value =>
            {
                _profileName = value;
                Next.Disabled = string.IsNullOrWhiteSpace(value);
            };
            Next.Disabled = string.IsNullOrWhiteSpace(_profileName);
            Info.AddChild(name);
            Kicker("Número do carro");
            var number = Broadcast.Text("", 51, Broadcast.White, true);
            number.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            void Shift(int delta)
            {
                _numberIndex = (_numberIndex + delta + _available.Length) % _available.Length;
                number.Text = $"#{_available[_numberIndex]}";
            }
            var row = Broadcast.HBox(12);
            row.AddChild(Broadcast.Button("Anterior", () => Shift(-1)));
            row.AddChild(number);
            row.AddChild(Broadcast.Button("Próximo", () => Shift(1)));
            Info.AddChild(row);
            Shift(0);
            Info.AddChild(Wrap("Só ficam disponíveis os números livres nesta temporada.", 20, Broadcast.Muted));
        }
        else
        {
            var driver = _drivers[index];
            App.DriverName = driver.FullName;
            App.DriverNumber = driver.CarNumber;
            var number = Broadcast.Text($"#{driver.CarNumber}", 102, Broadcast.Red, true);
            number.AddThemeFontOverride("font", Broadcast.Display);
            Info.AddChild(number);
            Info.AddChild(Wrap(driver.FullName, 42, Broadcast.White, true));
            Metrics(("Posição na equipe", "Titular"), ("Pontos no ano", driver.DriverPoints.ToString("0.##", PtBr)));
        }

        Rule();
        Kicker($"Etapa {Round.Round:00}   /   {Round.Locality}");
        Info.AddChild(Wrap(Round.CircuitName, 28, Broadcast.White, true));
    }

    protected override void Continue()
    {
        if (_custom)
        {
            App.DriverName = _profileName.Trim();
            App.DriverNumber = _available[_numberIndex];
            _profile.SetValue("player", "name", App.DriverName);
            _profile.SetValue("player", "number", App.DriverNumber);
            if (_profile.Save(ProfilePath) != Error.Ok)
                GD.PushWarning("Perfil disponível apenas nesta sessão. Falha ao salvar o arquivo local do jogador.");
        }
        ScreenRouter.Go(this, "SessionStepWizard");
    }
}
