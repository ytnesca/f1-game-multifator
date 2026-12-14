using System;
using System.Collections.Generic;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class DualHudAndModalsPtBr
{
    private enum MenuPage { Track, Main, Pause, Options, Assists }
    private const string AssistFile = "user://driving.cfg";
    private ColorRect _menuBackdrop = null!;
    private VBoxContainer _mainBox = null!, _optionsBox = null!, _assistsBox = null!;
    private Label _driveTitle = null!;
    private Button _resume = null!;
    private bool _atStart = true;
    private MenuPage _drivePage;
    private DrivingAssists _aids;
    private readonly List<Action> _refreshAidLabels = new();
    private readonly ConfigFile _preferences = new();

    public bool IsMenuOpen => _drivePage != MenuPage.Track || _garageModal.Visible || _ghostModsStorageModal.Visible;

    private void RefreshTouchOverlay() => _touchOverlayRoot.Visible = ShowMobileTouchControls && !IsMenuOpen;

    private static Button MenuAction(Node parent, string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 59),
            SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", 22);
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    private void BuildDrivingMenus()
    {
        _menuBackdrop = new ColorRect
        {
            Name = "DrivingMenus", AnchorRight = 1, AnchorBottom = 1,
            Color = new Color(0.012f, 0.024f, 0.047f, 0.93f), MouseFilter = MouseFilterEnum.Stop
        };
        AddChild(_menuBackdrop);
        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        _menuBackdrop.AddChild(center);
        var stack = new VBoxContainer { CustomMinimumSize = new Vector2(1040, 0) };
        stack.AddThemeConstantOverride("separation", 18);
        center.AddChild(stack);
        var caption = new Label { Text = "F1   /   SIMULADOR HISTÓRICO E MODERNO     1950 – 2026",
            Modulate = new Color(0.34f, 0.87f, 0.98f) };
        caption.AddThemeFontSizeOverride("font_size", 18);
        stack.AddChild(caption);
        _driveTitle = new Label();
        _driveTitle.AddThemeFontSizeOverride("font_size", 44);
        stack.AddChild(_driveTitle);

        _mainBox = new VBoxContainer();
        _mainBox.AddThemeConstantOverride("separation", 12);
        stack.AddChild(_mainBox);
        AddSeasonSelection(_mainBox);
        _resume = MenuAction(_mainBox, "Ir para a pista", () => ShowDriveMenu(MenuPage.Track));
        MenuAction(_mainBox, "Opções", () => ShowDriveMenu(MenuPage.Options));
        MenuAction(_mainBox, "Sair do jogo", () => GetTree().Quit());

        _optionsBox = new VBoxContainer();
        stack.AddChild(_optionsBox);
        MenuAction(_optionsBox, "Assistências de pilotagem", () => ShowDriveMenu(MenuPage.Assists));
        if (OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile"))
        {
            var analog = new CheckButton { Text = "Acelerador analógico lateral",
                ButtonPressed = _sim.InputAndCamera.AnalogSideThrottle, FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 60) };
            analog.Toggled += value => _sim.InputAndCamera.AnalogSideThrottle = value;
            _optionsBox.AddChild(analog);
        }
        MenuAction(_optionsBox, "Voltar", NavigateBack);

        _assistsBox = new VBoxContainer();
        _assistsBox.AddThemeConstantOverride("separation", 10);
        stack.AddChild(_assistsBox);
        var bulk = new HBoxContainer();
        _assistsBox.AddChild(bulk);
        MenuAction(bulk, "Ativar Todas", () => SetAids(DrivingAssists.All));
        MenuAction(bulk, "Desativar Todas", () => SetAids(default));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 18);
        _assistsBox.AddChild(grid);
        _aids = _sim.PlayerAids;
        _preferences.Load(AssistFile);
        void Choice(string key, string title, string[] values, Func<int> get, Action<int> set)
        {
            int stored = _preferences.GetValue("assists", key, get()).AsInt32();
            if ((uint)stored < values.Length) set(stored);
            var button = MenuAction(grid, "", () =>
            {
                set((get() + 1) % values.Length);
                SetAids(_aids);
            });
            button.Alignment = HorizontalAlignment.Left;
            _refreshAidLabels.Add(() =>
            {
                button.Text = $"  {title}    ›    {values[get()]}";
                _preferences.SetValue("assists", key, get());
            });
        }
        void Toggle(string key, string title, Func<bool> get, Action<bool> set) =>
            Choice(key, title, new[] { "Off", "On" }, () => get() ? 1 : 0, i => set(i == 1));

        Choice("brake", "Assistência de frenagem", new[] { "Off", "Baixa", "Média", "Alta" },
            () => (int)_aids.Braking, i => _aids.Braking = (BrakeHelp)i);
        Toggle("auto_brake", "Frenagem automática", () => _aids.AutomaticBraking, v => _aids.AutomaticBraking = v);
        Choice("tc", "Controle de tração", new[] { "Off", "Médio", "Completo" },
            () => (int)_aids.Traction, i => _aids.Traction = (TractionAssistLevel)i);
        Toggle("abs", "ABS", () => _aids.Abs, v => _aids.Abs = v);
        Toggle("steer", "Assistência de direção", () => _aids.Steering, v => _aids.Steering = v);
        Toggle("spin", "Recuperação de rodada", () => _aids.SpinRecovery, v => _aids.SpinRecovery = v);
        Toggle("stability", "Controle de estabilidade", () => _aids.Stability, v => _aids.Stability = v);
        Choice("gear", "Câmbio", new[] { "Manual", "Manual com sugestão", "Automático" },
            () => (int)_aids.Gearbox, i => _aids.Gearbox = (GearHelp)i);
        Choice("line", "Traçado ideal 3D", new[] { "Off", "Curvas", "Completo" },
            () => (int)_aids.RacingLine, i => _aids.RacingLine = (LineHelp)i);
        Toggle("pit", "Limitador de boxes", () => _aids.PitLimiter, v => _aids.PitLimiter = v);
        Toggle("launch", "Largada assistida", () => _aids.Launch, v => _aids.Launch = v);
        Toggle("ers", "ERS automático", () => _aids.Ers, v => _aids.Ers = v);
        Toggle("drs", "DRS automático", () => _aids.Drs, v => _aids.Drs = v);
        Toggle("xz", "Modo X/Z automático", () => _aids.ModeXZ, v => _aids.ModeXZ = v);
        MenuAction(_assistsBox, "Voltar", NavigateBack);
        SetAids(_aids, false);
        ShowDriveMenu(MenuPage.Main);
    }

    private void SetAids(DrivingAssists settings, bool save = true)
    {
        _aids = settings;
        _sim.SetDrivingAssists(settings);
        foreach (var refresh in _refreshAidLabels) refresh();
        if (save && _preferences.Save(AssistFile) != Error.Ok)
            ShowToast("As assistências só serão mantidas nesta sessão.");
    }

    private void ShowDriveMenu(MenuPage page)
    {
        _drivePage = page;
        _menuBackdrop.Visible = page != MenuPage.Track;
        _mainBox.Visible = page is MenuPage.Main or MenuPage.Pause;
        _optionsBox.Visible = page == MenuPage.Options;
        _assistsBox.Visible = page == MenuPage.Assists;
        _driveTitle.Text = page switch
        {
            MenuPage.Main => "Menu principal",
            MenuPage.Pause => "Pausa",
            MenuPage.Options => "Opções",
            MenuPage.Assists => "Assistências de pilotagem",
            _ => ""
        };
        if (page == MenuPage.Track) _atStart = false;
        _resume.Text = _atStart ? "Ir para a pista" : "Continuar";
        RefreshTouchOverlay();
    }

    private void NavigateBack()
    {
        if (_garageModal.Visible) { ToggleGarageModal(); return; }
        if (_ghostModsStorageModal.Visible) { ToggleGhostModsStorageModal(); return; }
        ShowDriveMenu(_drivePage switch
        {
            MenuPage.Track => MenuPage.Pause,
            MenuPage.Assists => MenuPage.Options,
            MenuPage.Options => _atStart ? MenuPage.Main : MenuPage.Pause,
            _ => MenuPage.Track
        });
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
            or InputEventJoypadButton { ButtonIndex: JoyButton.Start, Pressed: true })
        {
            NavigateBack();
            GetViewport().SetInputAsHandled();
        }
    }

    public bool CheckAssistNavigation()
    {
        if (_drivePage != MenuPage.Main || !IsMenuOpen || _touchOverlayRoot.Visible) return false;
        var before = _aids;
        ShowDriveMenu(MenuPage.Options);
        ShowDriveMenu(MenuPage.Assists);
        SetAids(DrivingAssists.All, false);
        if (!_sim.PlayerVehicle.Assists.AntiLockBrakes || !_assistsBox.Visible) return false;
        NavigateBack();
        NavigateBack();
        if (_drivePage != MenuPage.Main) return false;
        ShowDriveMenu(MenuPage.Track);
        NavigateBack();
        if (_drivePage != MenuPage.Pause) return false;
        ShowDriveMenu(MenuPage.Options);
        ShowDriveMenu(MenuPage.Assists);
        SetAids(default, false);
        if (_sim.PlayerVehicle.Assists.AutoGearbox || _sim.PlayerAids.Launch) return false;
        SetAids(before, false);
        NavigateBack();
        NavigateBack();
        NavigateBack();
        return !IsMenuOpen && _touchOverlayRoot.Visible == ShowMobileTouchControls && TrackTouchOverlay.VerifyTouchOverlay(this);
    }
}
