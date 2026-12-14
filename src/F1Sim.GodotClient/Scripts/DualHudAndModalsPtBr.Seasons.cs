using F1SimCore.Physics.Config;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class DualHudAndModalsPtBr
{
    private void AddSeasonSelection(VBoxContainer box)
    {
        var row = new HBoxContainer();
        var year = new OptionButton { FocusMode = FocusModeEnum.None };
        for (int y = 2026; y >= 1950; y--) year.AddItem($"Temporada {y}", y);
        var model = new OptionButton { FocusMode = FocusModeEnum.None };
        model.AddItem("Monoposto");
        model.AddItem("GTI • FWD");
        var team = new OptionButton { FocusMode = FocusModeEnum.None };
        var apply = new Button { Text = "Aplicar e reiniciar", FocusMode = FocusModeEnum.None };
        var progress = new Label();
        void UpdateTeams()
        {
            int count = SeasonProfiles.TeamCount(year.GetSelectedId());
            int preferred = team.Selected;
            team.Clear();
            for (int t = 1; t <= count; t++) team.AddItem($"Equipe {t:D2}", t);
            team.Selected = System.Math.Clamp(preferred, 0, count - 1);
        }
        void UpdateModel()
        {
            team.Disabled = year.Disabled = model.Selected == 1;
        }
        year.ItemSelected += _ => UpdateTeams();
        model.ItemSelected += _ => UpdateModel();
        void Refresh()
        {
            year.Selected = 2026 - _sim.SelectedYear;
            model.Selected = _sim.GolfSelected ? 1 : 0;
            UpdateTeams();
            UpdateModel();
            team.Selected = _sim.SelectedTeam - 1;
            progress.Text = $"P&D  {_sim.PracticeDevelopment:P0}";
        }
        row.VisibilityChanged += () => { if (row.IsVisibleInTree()) Refresh(); };
        apply.Pressed += () =>
        {
            int y = year.GetSelectedId();
            int t = team.GetSelectedId();
            float rd = y == _sim.SelectedYear && t == _sim.SelectedTeam ? _sim.PracticeDevelopment : 0f;
            _sim.SelectSeasonAndRebuild(y, t, rd, model.Selected == 1);
            Refresh();
        };
        row.AddChild(year);
        row.AddChild(model);
        row.AddChild(team);
        row.AddChild(apply);
        row.AddChild(progress);
        box.AddChild(row);
        Refresh();
    }
}
