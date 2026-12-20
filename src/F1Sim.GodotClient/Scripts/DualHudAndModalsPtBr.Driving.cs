using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class DualHudAndModalsPtBr
{
    private RaceHud _race = null!;
    private PauseMenu _pause = null!;

    public bool IsMenuOpen => _pause.Visible || _garageModal.Visible || _ghostModsStorageModal.Visible;

    private void RefreshTouchOverlay()
    {
        if (_pause == null) return;
        _touchOverlayRoot.Visible = ShowMobileTouchControls && !IsMenuOpen && !HideHudForPhotoMode;
        if (!_touchOverlayRoot.Visible) _sim.InputAndCamera.Touch.Reset();
        _race.Visible = !IsMenuOpen && !HideHudForPhotoMode;
        _statusToastLabel.Visible = !_pause.Visible && !HideHudForPhotoMode;
    }

    private void BuildRaceHud()
    {
        var area = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1 };
        AddChild(area);
        Broadcast.ApplySafeArea(area);
        _race = GD.Load<PackedScene>("res://ui/hud/RaceHud.tscn").Instantiate<RaceHud>();
        area.AddChild(_race);
        _race.Bind(_sim, this, () => _pause.Open(), () => _pause.Open(true));
        _touchOverlayRoot = new TrackTouchOverlay
        {
            Director = _sim.InputAndCamera,
            Visible = ShowMobileTouchControls
        };
        area.AddChild(_touchOverlayRoot);
        _statusToastLabel = Broadcast.Text("", 20, Broadcast.White, true);
        _statusToastLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _statusToastLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _statusToastLabel.MouseFilter = MouseFilterEnum.Ignore;
        _statusToastLabel.AddThemeColorOverride("font_outline_color", Broadcast.Ink);
        _statusToastLabel.AddThemeConstantOverride("outline_size", 6);
        _statusToastLabel.AnchorLeft = 0.30f;
        _statusToastLabel.AnchorRight = 0.70f;
        _statusToastLabel.OffsetTop = 150;
        AddChild(_statusToastLabel);
    }

    private void BuildPauseMenu()
    {
        _sim.SetDrivingAssists(AssistPanel.Load(_sim.PlayerAids));
        _pause = GD.Load<PackedScene>("res://ui/screens/PauseMenu.tscn").Instantiate<PauseMenu>();
        _pause.Hide();
        AddChild(_pause);
        _pause.Bind(_sim, this);
        _pause.VisibilityChanged += RefreshTouchOverlay;
        RefreshTouchOverlay();
    }

    public void ShowResults(int position) => _pause.Results(position);

    private void NavigateBack()
    {
        if (_garageModal.Visible) ToggleGarageModal();
        else if (_ghostModsStorageModal.Visible) ToggleGhostModsStorageModal();
        else if (_pause.Visible) _pause.Back();
        else _pause.Open();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest && _pause != null && IsInsideTree()) NavigateBack();
    }

    public override void _Input(InputEvent input)
    {
        if (!HideHudForPhotoMode || IsMenuOpen || input is not InputEventScreenTouch { Pressed: true }) return;
        _sim.CycleCameraView();
        GetViewport().SetInputAsHandled();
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
        if (IsMenuOpen || !_race.Visible || RaceHud.Speed(-0.49f) != 0) return false;
        var before = _sim.PlayerAids;
        NavigateBack();
        if (!_pause.Visible || !IsMenuOpen || _touchOverlayRoot.Visible) return false;
        _pause.Options();
        _pause.Assists();
        if (!_pause.HasAssistButtons()) return false;
        _sim.SetDrivingAssists(DrivingAssists.All);
        if (!_sim.PlayerVehicle.Assists.AntiLockBrakes) return false;
        _sim.SetDrivingAssists(default);
        if (_sim.PlayerVehicle.Assists.AutoGearbox || _sim.PlayerAids.Launch) return false;
        _sim.SetDrivingAssists(before);
        NavigateBack(); // Assistências → Opções
        NavigateBack(); // Opções → Pausa
        if (!_pause.Visible) return false;
        NavigateBack(); // Pausa → Pista
        return !IsMenuOpen && _touchOverlayRoot.Visible == ShowMobileTouchControls && TrackTouchOverlay.VerifyTouchOverlay(this);
    }
}
