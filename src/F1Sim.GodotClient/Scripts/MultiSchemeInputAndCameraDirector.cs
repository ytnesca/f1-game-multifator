using System;
using System.IO;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.InputMobile;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public enum CameraViewMode : byte
{
    Cockpit = 0,
    TCamOfficial = 1,
    HoodNose = 2,
    ChaseDynamic = 3,
    TvSpectatorBroadcast = 4,
    PhotoModeFreeOrbit = 5
}

/// <summary>
/// Multi-Scheme PC &amp; Mobile Input Layer (Zero Physics Alteration) + Full Camera Suite &amp; Photo Mode:
/// - 4 Mobile Schemes: (1) 2 Left/Right Buttons, (2) Virtual Wheel,
///   (3) Low-Pass Filtered Gyroscope, and (4) Customizable Progressive Pedals + Bluetooth Gamepad (w/ Brake Bias &amp; Diff shortcuts).
/// - PC Schemes: Speed-Sensitive Keyboard, XInput/DirectInput Gamepad, and Force Feedback Wheel (`Mz` + Kerb Texture + `FFBProfile`).
/// - Cameras: Cockpit (with Translucent/Hidden Halo toggle), T-Cam, Hood, Chase, TV Spectator (free car selector), and Photo Mode w/ native OS Share!
/// </summary>
public sealed class MultiSchemeInputAndCameraDirector
{
    public ControlInputTag ActiveControlScheme { get; set; }
    public CameraViewMode CurrentCamera { get; set; } = CameraViewMode.TCamOfficial;
    public HaloCockpitVisibility HaloMode { get; set; } = HaloCockpitVisibility.SemiTransparent22Percent;
    public int SpectatorTargetCarIndex { get; set; }

    internal const string TouchConfig = "user://touch.cfg";
    private readonly bool _mobile = OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile");
    private bool _analog;
    public TrackTouchInput Touch { get; } = new();
    public bool AnalogSideThrottle
    {
        get => _analog;
        set
        {
            if (!_mobile || value == _analog) return;
            _analog = value;
            Touch.Reset();
            using var prefs = new ConfigFile();
            prefs.Load(TouchConfig);
            prefs.SetValue("mobile", "analog_side_throttle", value);
            if (prefs.Save(TouchConfig) != Error.Ok)
                GD.PushWarning("Não foi possível salvar a configuração do acelerador lateral.");
        }
    }

    // Used by the existing scripted performance probe.
    public float TouchThrottleInput { get; set; }
    public bool TouchAeroLowDragToggle { get; set; }
    public bool TouchPitLimiterToggle { get; set; }

    // Customizable Mobile Pedal Size & Horizontal Margin
    public float MobilePedalScale { get; set; } = 1.0f;
    public float MobilePedalHorizontalInsetPx { get; set; } = 28f;
    public float GyroLowPassAlpha { get; set; } = 0.18f;
    public float GyroSensitivity { get; set; } = 1.75f;

    private readonly float _steeringResponse;
    private readonly float _gamepadDeadzone;
    private float _smoothedSteer;
    private float _filteredGyroTilt;
    private bool _prevShiftUpKey;
    private bool _prevShiftDownKey;
    private bool _prevDrsKey;
    private bool _prevPitKey;
    private float _photoOrbitYawRad = 0.45f;
    private float _photoOrbitPitchRad = 0.20f;

    public MultiSchemeInputAndCameraDirector()
    {
        ActiveControlScheme = _mobile ? ControlInputTag.MobileCasual2Buttons : ControlInputTag.PcKeyboard;
        using var prefs = new ConfigFile();
        prefs.Load(TouchConfig);
        _steeringResponse = ReadSetting(prefs, "pc", "steering_response", 1f, 0.5f, 1.5f);
        _gamepadDeadzone = ReadSetting(prefs, "pc", "gamepad_deadzone", 0.07f, 0f, 0.30f);
        if (!_mobile) return;
        _analog = prefs.GetValue("mobile", "analog_side_throttle", false).AsBool();
        MobilePedalScale = ReadSetting(prefs, "mobile", "pedal_scale", 1f, 0.85f, 1.25f);
        GyroSensitivity = ReadSetting(prefs, "mobile", "gyro_sensitivity", 1.75f, 0.5f, 3f);
    }

    internal static float ReadSetting(ConfigFile prefs, string section, string key, float fallback, float min, float max)
    {
        float value = prefs.GetValue(section, key, fallback).AsSingle();
        return float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
    }

    public DriverCommandStruct SampleDriverCommand(
        ref VehiclePhysicsState playerCar,
        float currentSpeedKph,
        float dt)
    {
        float rawSteer = 0f;
        var touch = Touch.Sample();
        float throttle = MathF.Max(touch.Throttle01, TouchThrottleInput);
        float brake = touch.Brake01;
        float clutchDisengage = touch.ManualClutchDisengage01;

        // 1. Keyboard inputs (PC)
        float kbLeft = (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) ? 1f : 0f;
        float kbRight = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) ? 1f : 0f;
        if (kbLeft > 0f || kbRight > 0f)
        {
            ActiveControlScheme = ControlInputTag.PcKeyboard;
            rawSteer = kbRight - kbLeft;
        }
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) throttle = 1f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) brake = 1f;
        // 'C' holds optimal 50% manual clutch bite-point for standing starts; Shift+C fully depresses clutch!
        if (Input.IsKeyPressed(Key.C))
            clutchDisengage = Input.IsKeyPressed(Key.Shift) ? 1.0f : 0.50f;

        // 2. Bluetooth / USB Gamepad & FFB Wheel Axes (Gamesir / Xbox / PlayStation / DirectInput)
        var connectedPads = Input.GetConnectedJoypads();
        if (connectedPads.Count > 0)
        {
            int dev = connectedPads[0];
            float padSteer = Input.GetJoyAxis(dev, JoyAxis.LeftX);
            if (MathF.Abs(padSteer) > _gamepadDeadzone)
            {
                rawSteer = padSteer;
                if (ActiveControlScheme is ControlInputTag.PcKeyboard or ControlInputTag.MobileCasual2Buttons)
                    ActiveControlScheme = ControlInputTag.GamepadBluetoothOrUsb;
            }

            float rt = Input.GetJoyAxis(dev, JoyAxis.TriggerRight);
            float lt = Input.GetJoyAxis(dev, JoyAxis.TriggerLeft);
            if (rt > 0.04f) throttle = MathF.Max(throttle, rt);
            if (lt > 0.04f) brake = MathF.Max(brake, lt);

            // Quick On-Track Differential & Brake Bias D-Pad Adjustments on Bluetooth/USB Gamepad
            if (Input.IsJoyButtonPressed(dev, JoyButton.DpadUp))
                playerCar.Setup.BrakeBiasFront = System.Math.Clamp(playerCar.Setup.BrakeBiasFront + 0.02f * dt, 0.48f, 0.68f);
            if (Input.IsJoyButtonPressed(dev, JoyButton.DpadDown))
                playerCar.Setup.BrakeBiasFront = System.Math.Clamp(playerCar.Setup.BrakeBiasFront - 0.02f * dt, 0.48f, 0.68f);
            if (Input.IsJoyButtonPressed(dev, JoyButton.DpadRight))
                playerCar.Setup.DiffPowerLock = System.Math.Clamp(playerCar.Setup.DiffPowerLock + 0.08f * dt, 0.10f, 0.90f);
            if (Input.IsJoyButtonPressed(dev, JoyButton.DpadLeft))
                playerCar.Setup.DiffPowerLock = System.Math.Clamp(playerCar.Setup.DiffPowerLock - 0.08f * dt, 0.10f, 0.90f);
        }

        // 3. Mobile Low-Pass Gyroscope Scheme
        if (ActiveControlScheme == ControlInputTag.MobileGyroscope)
        {
            Vector3 accel = Input.GetAccelerometer();
            float rawTilt = System.Math.Clamp(-accel.X / 5.8f, -1f, 1f);
            _filteredGyroTilt += (rawTilt - _filteredGyroTilt) * System.Math.Clamp(GyroLowPassAlpha, 0.04f, 0.65f);
            rawSteer = System.Math.Clamp(_filteredGyroTilt * GyroSensitivity, -1f, 1f);
        }
        else if (MathF.Abs(touch.SteerMinus1To1) > 0.01f)
        {
            // Coasting with the throttle at 0% must remain possible while turning.
            rawSteer = touch.SteerMinus1To1;
        }

        // Speed-dependent progressive steering filter for digital inputs (Keyboard & 2-Button Casual Touch)
        bool isDigitalSteer = ActiveControlScheme is ControlInputTag.PcKeyboard or ControlInputTag.MobileCasual2Buttons;
        if (isDigitalSteer)
        {
            float highSpeedClamp = System.Math.Clamp(1.0f - (currentSpeedKph / 380f) * 0.56f, 0.36f, 1.0f);
            float target = rawSteer * highSpeedClamp;
            float rate = MathF.Abs(target) > MathF.Abs(_smoothedSteer) ? 7.2f : 11.5f;
            if (ActiveControlScheme == ControlInputTag.PcKeyboard) rate *= _steeringResponse;
            _smoothedSteer = Mathf.MoveToward(_smoothedSteer, target, rate * dt);
        }
        else
        {
            _smoothedSteer = Mathf.Lerp(_smoothedSteer, rawSteer, System.Math.Min(1f, 24f * dt));
        }

        // Edge-triggered manual gear shifts & active aero toggles
        bool shiftUpNow = Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Pageup) ||
                          (connectedPads.Count > 0 && Input.IsJoyButtonPressed(connectedPads[0], JoyButton.RightShoulder));
        bool shiftDownNow = Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.Pagedown) ||
                            (connectedPads.Count > 0 && Input.IsJoyButtonPressed(connectedPads[0], JoyButton.LeftShoulder));

        bool upEdge = touch.UpshiftEdge || (shiftUpNow && !_prevShiftUpKey);
        bool downEdge = touch.DownshiftEdge || (shiftDownNow && !_prevShiftDownKey);
        _prevShiftUpKey = shiftUpNow;
        _prevShiftDownKey = shiftDownNow;

        bool drsKey = Input.IsKeyPressed(Key.R);
        if (drsKey && !_prevDrsKey) TouchAeroLowDragToggle = !TouchAeroLowDragToggle;
        _prevDrsKey = drsKey;

        bool pitKey = Input.IsKeyPressed(Key.L);
        if (pitKey && !_prevPitKey) TouchPitLimiterToggle = !TouchPitLimiterToggle;
        _prevPitKey = pitKey;

        bool momHeld = Input.IsKeyPressed(Key.Space) || touch.OvertakeOrKersHeld ||
                       (connectedPads.Count > 0 && Input.IsJoyButtonPressed(connectedPads[0], JoyButton.A));

        // Output Force Feedback / Haptic Rumble from Mz + Kerb + FlatSpot
        ApplyHapticAndWheelFfb(in playerCar.LastFfb, connectedPads.Count > 0 ? connectedPads[0] : -1);

        return new DriverCommandStruct
        {
            SteerMinus1To1 = System.Math.Clamp(_smoothedSteer, -1f, 1f),
            Throttle01 = System.Math.Clamp(throttle, 0f, 1f),
            Brake01 = System.Math.Clamp(brake, 0f, 1f),
            ManualClutchDisengage01 = System.Math.Clamp(clutchDisengage, 0f, 1f),
            UpshiftEdge = upEdge,
            DownshiftEdge = downEdge,
            AeroLowDragRequested = touch.AeroLowDragRequested || TouchAeroLowDragToggle || playerCar.Assists.AutoErsAndActiveAero,
            OvertakeOrKersHeld = momHeld,
            PitLimiterActive = TouchPitLimiterToggle
        };
    }

    public void UpdateCamera3D(
        Camera3D camera,
        ProceduralCarNode3D targetCarNode,
        in VehiclePhysicsState targetCarState,
        float eraCgHeightM,
        float dt)
    {
        targetCarNode.SetHaloCockpitVisibility(HaloMode, CurrentCamera == CameraViewMode.Cockpit);

        Vector3 carPos = targetCarNode.GlobalPosition;
        Basis carBasis = targetCarNode.GlobalTransform.Basis;
        Vector3 fwd = -carBasis.Z; // Godot -Z forward
        Vector3 up = carBasis.Y;
        Vector3 right = carBasis.X;

        switch (CurrentCamera)
        {
            case CameraViewMode.Cockpit:
                camera.Fov = 73f;
                Vector3 eye = carPos + up * (0.48f - eraCgHeightM * 0.25f) + fwd * 0.06f;
                camera.GlobalTransform = new Transform3D(Basis.LookingAt(fwd, up), eye);
                break;

            case CameraViewMode.TCamOfficial:
                camera.Fov = 76f;
                Vector3 tcam = carPos + up * 0.88f - fwd * 0.14f;
                camera.GlobalTransform = new Transform3D(Basis.LookingAt((fwd - up * 0.08f).Normalized(), up), tcam);
                break;

            case CameraViewMode.HoodNose:
                camera.Fov = 74f;
                Vector3 hood = carPos + up * 0.34f + fwd * 0.85f;
                camera.GlobalTransform = new Transform3D(Basis.LookingAt(fwd, up), hood);
                break;

            case CameraViewMode.ChaseDynamic:
                camera.Fov = Mathf.Clamp(72f + targetCarState.SpeedKph * 0.032f, 72f, 85f);
                Vector3 desired = carPos - fwd * 5.6f + up * 1.95f;
                Vector3 smoothed = camera.GlobalPosition.DistanceTo(desired) > 35f
                    ? desired
                    : camera.GlobalPosition.Lerp(desired, System.Math.Min(1f, 14f * dt));
                camera.LookAtFromPosition(smoothed, carPos + fwd * 3.8f + up * 0.45f, Vector3.Up);
                break;

            case CameraViewMode.TvSpectatorBroadcast:
                // Trackside elevated broadcast camera every 240 meters along circuit!
                float sectorCenter = MathF.Floor(targetCarState.SplineDistanceM / 240f) * 240f + 120f;
                float rel = targetCarState.SplineDistanceM - sectorCenter;
                Vector3 tvRigPos = carPos - fwd * rel + right * 14f + Vector3.Up * 6.8f;
                camera.Fov = Mathf.Clamp(52f - MathF.Abs(rel) * 0.16f, 26f, 54f);
                camera.LookAtFromPosition(tvRigPos, carPos + Vector3.Up * 0.55f, Vector3.Up);
                break;

            case CameraViewMode.PhotoModeFreeOrbit:
                if (Input.IsKeyPressed(Key.Left)) _photoOrbitYawRad -= 1.2f * dt;
                if (Input.IsKeyPressed(Key.Right)) _photoOrbitYawRad += 1.2f * dt;
                if (Input.IsKeyPressed(Key.Up)) _photoOrbitPitchRad = Mathf.Clamp(_photoOrbitPitchRad + 0.8f * dt, 0.05f, 1.15f);
                if (Input.IsKeyPressed(Key.Down)) _photoOrbitPitchRad = Mathf.Clamp(_photoOrbitPitchRad - 0.8f * dt, 0.05f, 1.15f);

                const float radius = 4.6f;
                Vector3 offset = new(
                    MathF.Cos(_photoOrbitPitchRad) * MathF.Sin(_photoOrbitYawRad) * radius,
                    MathF.Sin(_photoOrbitPitchRad) * radius + 0.5f,
                    MathF.Cos(_photoOrbitPitchRad) * MathF.Cos(_photoOrbitYawRad) * radius);
                camera.Fov = 54f;
                camera.LookAtFromPosition(carPos + offset, carPos + Vector3.Up * 0.35f, Vector3.Up);
                break;
        }
    }

    public static string CaptureAndSharePhotoScreenshot(Viewport viewport3D, bool openNativeShare)
    {
        string dir = ProjectSettings.GlobalizePath("user://photos");
        Directory.CreateDirectory(dir);
        string filePath = Path.Combine(dir, $"F1Sim_Photo_{DateTime.UtcNow:yyyyMMdd_HHmmss}.png");

        Image? img = viewport3D.GetTexture()?.GetImage();
        if (img != null)
        {
            img.SavePng(filePath);
            if (openNativeShare && !DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase))
            {
                OS.ShellOpen(filePath);
            }
        }
        return filePath;
    }

    private static void ApplyHapticAndWheelFfb(in FfbSignalStruct ffb, int joyDeviceId)
    {
        float weak = System.Math.Clamp(ffb.KerbRumble01 * 0.85f + ffb.FlatSpotVibration01 * 0.65f, 0f, 1f);
        float strong = System.Math.Clamp(MathF.Abs(ffb.ColumnTorqueMinus1To1) * 0.55f + ffb.UndersteerDrop01 * 0.35f, 0f, 1f);
        if (joyDeviceId >= 0 && (weak > 0.08f || strong > 0.14f))
        {
            Input.StartJoyVibration(joyDeviceId, weak, strong, 0.04f);
        }
    }
}
