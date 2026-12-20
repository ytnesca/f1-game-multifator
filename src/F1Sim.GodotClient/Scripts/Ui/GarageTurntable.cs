using System;
using F1SimCore.Physics.Config;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Independent showroom world. Pointer movement changes the view, never the physics car.</summary>
public partial class GarageTurntable : Control
{
    private readonly Node3D _stage = new();
    private readonly Camera3D _camera = new() { Current = true };
    private readonly StandardMaterial3D _stripe = Finish(new Color("FFFFFF"), 0.42f);
    private float _pitch = 0.25f;
    private float _width = 6f;
    private float _targetHeight = 0.45f;
    private bool _dragging;

    public override void _Ready()
    {
        MouseDefaultCursorShape = CursorShape.Drag;
        var frame = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var viewport = new SubViewport { OwnWorld3D = true, HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible, Msaa3D = Viewport.Msaa.Msaa2X };
        frame.AddChild(viewport);
        viewport.AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("10192B"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("D8E7FF"), AmbientLightEnergy = 0.42f
        }});
        viewport.AddChild(_camera);
        viewport.AddChild(_stage);
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-53, -34, 0),
            LightColor = new Color("FFF3E7"), LightEnergy = 1.12f, ShadowEnabled = true, DirectionalShadowMaxDistance = 16 });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-22, 155, 0),
            LightColor = new Color("8BB9FF"), LightEnergy = 0.86f });
        var floor = new Node3D();
        viewport.AddChild(floor);
        Piece(floor, Disc(9f, 0.2f), Finish(new Color("0D1525"), 0.95f), new(0, -0.13f, 0));
        Piece(floor, Disc(3.35f, 0.05f), Finish(new Color("263349"), 0.85f), new(0, -0.025f, 0));
        foreach (float radius in new[] { 3.12f, 3.22f })
            Piece(floor, Ring(radius, 0.013f), Finish(new Color("5B749C"), 0.9f), new(0, 0.001f, 0));
        Resized += Frame;
        ResetView();
    }

    public void ResetView()
    {
        _pitch = 0.25f;
        _stage.Rotation = new Vector3(0, 2.16f, 0);
        Frame();
    }

    private void Frame()
    {
        if (!IsInsideTree() || Size.X < 2 || Size.Y < 2 || !_camera.IsInsideTree()) return;
        var target = new Vector3(0, _targetHeight, 0);
        const float distance = 10f;
        _camera.Position = target + new Vector3(0, Mathf.Sin(_pitch), Mathf.Cos(_pitch)) * distance;
        _camera.LookAt(target);
        float height = Mathf.Max(_width * Size.Y / Size.X, 2 * _targetHeight + 0.4f + _width * Mathf.Sin(_pitch));
        _camera.Fov = Mathf.RadToDeg(2 * Mathf.Atan(height / (2 * distance)));
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
            _dragging = click.Pressed;
        else if (ev is InputEventMouseMotion motion && _dragging)
            RotateView(motion.Relative);
        else if (ev is InputEventScreenDrag drag) RotateView(drag.Relative);
        else return;
        AcceptEvent();
    }

    public void RotateView(Vector2 relative)
    {
        _stage.RotateY(relative.X * 0.009f);
        _pitch = Mathf.Clamp(_pitch + relative.Y * 0.004f, 0.08f, 1.13f);
        Frame();
    }

    public void SetStripe(Color color) => _stripe.AlbedoColor = color;

    public void Display(EraPhysicsConfig spec, string id)
    {
        foreach (var child in _stage.GetChildren())
        {
            _stage.RemoveChild(child);
            child.QueueFree();
        }
        bool closed = id is "stuttgart_gt_clubsport" or "hyperion_valkyrie_track_pro";
        _width = closed || spec.FrontWheelDrive ? 5.85f : spec.WheelbaseM + 2.7f;
        _targetHeight = spec.FrontWheelDrive ? 0.69f : 0.47f;
        float center = (spec.FrontWeightDistribution - 0.5f) * spec.WheelbaseM;
        var root = new Node3D { Position = new Vector3(0, 0, -center) };
        _stage.AddChild(root);
        var carbon = Finish(new Color("15191F"), 0.48f);
        var paint = Finish(Color.FromHtml($"{spec.PrimaryLiveryHex:X6}"), 0.21f, 0.28f);
        var accent = Finish(Color.FromHtml($"{spec.SecondaryLiveryHex:X6}"), 0.31f);
        if (!closed)
        {
            var car = new ProceduralCarNode3D { Position = new(0, spec.CgHeightM, 0) };
            root.AddChild(car);
            car.BuildForEra(spec, desktopParticles: false);
            // External GLBs already contain their own suspension and trim.
            var body = car.GetNodeOrNull<Node3D>("chassis_root");
            if (body == null) { Frame(); return; }
            if (spec.FrontWheelDrive)
            {
                body.Hide();
                Hatch(root, center, spec, paint, carbon);
            }
        }
        else Coupe(root, center, id == "hyperion_valkyrie_track_pro", paint, carbon);

        float frontZ = center - spec.WheelbaseM / 2;
        float rearZ = center + spec.WheelbaseM / 2;
        bool open = !closed && !spec.FrontWheelDrive;
        if (open)
        {
            if (spec.YearStart >= 1970)
            {
                Box(root, new(1.32f, 0.045f, spec.WheelbaseM * 0.7f), carbon, new(0, 0.045f, center + 0.17f));
                Box(root, new(0.15f, 0.34f, 0.14f), carbon, new(0, 0.53f, rearZ + 0.35f));
                var rearFlap = Finish(new Color("2E3744"), 0.34f, 0.23f);
                Box(root, new(0.92f, 0.03f, 0.24f), rearFlap, new(0, 0.79f, rearZ + 0.29f), -0.24f);
                Box(root, new(0.91f, 0.018f, 0.036f), paint, new(0, 0.82f, rearZ + 0.4f));
                Box(root, new(0.06f, 0.13f, 0.046f), Finish(new Color("E02B34"), 0.3f), new(0, 0.225f, rearZ + 0.48f));
                // Inclined engine cover and intake behind the driver.
                Box(root, new(0.27f, 0.28f, 1.35f), paint, new(0, 0.49f, 0.93f), 0.26f);
                Box(root, new(0.18f, 0.13f, 0.035f), carbon, new(0, 0.66f, 0.23f));
                foreach (int side in new[] { -1, 1 })
                {
                    Box(root, new(0.055f, 0.30f, 0.38f), paint, new(side * 0.476f, 0.69f, rearZ + 0.29f));
                    Box(root, new(0.49f, 0.025f, 0.14f), rearFlap, new(side * 0.48f, 0.145f, frontZ - 0.37f), 0.32f);
                    Box(root, new(0.68f, 0.018f, 0.038f), paint, new(side * 0.41f, 0.084f, frontZ - 0.69f));
                    Box(root, new(0.355f, 0.134f, 0.06f), carbon, new(side * 0.45f, 0.245f, -spec.WheelbaseM * 0.28f - 0.085f));
                    for (int fin = 0; fin < 6; fin++)
                        Box(root, new(0.22f, 0.035f, 0.037f), rearFlap, new(side * 0.45f, 0.297f, 0.13f + fin * 0.072f), 0.28f);
                    float wingX = side * spec.FrontTrackM * (spec.YearStart >= 2026 ? 0.46f : 0.49f);
                    Box(root, new(0.023f, 0.16f, 0.42f), paint, new(wingX, 0.12f, frontZ - 0.48f));
                    Box(root, new(0.033f, 0.065f, 1.4f), accent, new(side * 0.652f, 0.12f, 0.025f));
                    Box(root, new(0.035f, 0.17f, 0.06f), carbon, new(side * 0.11f, 0.17f, frontZ - 0.46f));
                    Box(root, new(0.14f, 0.075f, 0.08f), accent, new(side * 0.35f, 0.445f, -0.45f));
                }
            }
            else if (spec.YearStart < 1968)
            {
                Box(root, new(0.28f, 0.17f, 0.045f), carbon, new(0, 0.23f, frontZ - 0.55f));
                for (int i = -3; i <= 3; i++)
                    Box(root, new(0.006f, 0.145f, 0.009f), accent, new(i * 0.036f, 0.23f, frontZ - 0.577f));
            }
        }

        var rim = Finish(new Color("B2BBCB"), 0.24f, 0.54f);
        var supplier = TireSupplierSpec.Get(spec.TireSupplier);
        var brand = Finish(Color.FromHtml($"{supplier.BrandAccentHex:X6}"), 0.5f);
        foreach (int side in new[] { -1, 1 })
        foreach (bool front in new[] { true, false })
        {
            float x = (front ? spec.FrontTrackM : spec.RearTrackM) * side * 0.5f;
            float z = front ? frontZ : rearZ;
            float r = front ? spec.WheelRadiusFrontM : spec.WheelRadiusRearM;
            float width = !open ? 0.225f : spec.YearStart < 1966 ? 0.17f : front ? 0.31f : spec.YearStart <= 1992 ? 0.43f : 0.39f;
            if (open)
            {
                foreach (float offset in new[] { -0.18f, 0.18f })
                {
                    var arm = Box(root, new(Mathf.Abs(x) * 0.92f, 0.037f, 0.04f), carbon,
                        new(x * 0.53f, r, z + offset));
                    arm.Rotation = new Vector3(0, side * offset * 3f, side * 0.14f);
                }
            }
            if (closed) Piece(root, Disc(r, width), carbon, new(x, r, z)).RotateZ(Mathf.Pi / 2);
            var hub = new Node3D { Position = new Vector3(x + side * (width / 2 + 0.011f), r, z),
                Rotation = new Vector3(0, 0, -side * Mathf.Pi / 2) };
            root.AddChild(hub);
            Piece(hub, Disc(r * 0.62f, 0.012f), carbon, Vector3.Zero);
            Piece(hub, Ring(r * 0.48f, 0.012f), Finish(new Color("535B69"), 0.45f), new(0, 0.008f, 0));
            Piece(hub, Ring(r * 0.58f, 0.009f), rim, Vector3.Zero);
            Piece(hub, Ring(r * 0.88f, open ? 0.009f : 0.004f), _stripe, Vector3.Zero);
            Piece(hub, Disc(0.052f, 0.04f), brand, Vector3.Zero);
            for (int spoke = 0; spoke < 5; spoke++)
                Box(hub, new(0.016f, 0.009f, r * 1.11f), rim, new(0, 0.01f, 0)).RotateY(spoke * Mathf.Pi / 5);
        }
        Frame();
    }

    // Loft a rounded section along the longitudinal axis. Widths are half widths in metres.
    private readonly record struct Station(float Z, float Bottom, float Top, float Sill, float Shoulder, float Crown);

    private static void Shell(Node3D root, Material finish, params Station[] stations)
    {
        static Vector3[] Profile(Station row)
        {
            float z = row.Z, y = row.Bottom, h = row.Top - y;
            float a = row.Sill, b = row.Shoulder, c = row.Crown;
            return
            [
                new(a, y, z), new(b, y + 0.21f * h, z), new(b, y + 0.68f * h, z),
                new((b + c) * 0.5f, y + 0.94f * h, z), new(c, y + 0.985f * h, z),
                new(0, row.Top, z), new(-c, y + 0.985f * h, z), new(-(b + c) * 0.5f, y + 0.94f * h, z),
                new(-b, y + 0.68f * h, z), new(-b, y + 0.21f * h, z), new(-a, y, z)
            ];
        }
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }

        Vector3[] previous = Profile(stations[0]);
        for (int k = 1; k < stations.Length; k++)
        {
            Vector3[] next = Profile(stations[k]);
            for (int j = 0; j < next.Length; j++)
            {
                int n = (j + 1) % next.Length;
                Face(previous[j], next[j], previous[n]);
                Face(previous[n], next[j], next[n]);
            }
            previous = next;
        }
        surface.SetSmoothGroup(uint.MaxValue);
        var front = Profile(stations[0]);
        for (int j = 1; j < front.Length - 1; j++)
        {
            Face(front[0], front[j], front[j + 1]);
            Face(previous[0], previous[j + 1], previous[j]);
        }
        surface.GenerateNormals();
        Piece(root, surface.Commit(), finish, Vector3.Zero);
    }

    private static void Hatch(Node3D root, float center, EraPhysicsConfig spec, Material paint, Material dark)
    {
        var body = new Node3D { Position = new Vector3(0, 0, center) };
        root.AddChild(body);
        var glass = Finish(new Color("1E3346"), 0.24f, 0.17f);
        var alloy = Finish(new Color("A0BACB"), 0.31f, 0.5f);
        var runningLight = Finish(new Color("ECFBFF"), 0.28f);
        var rearLight = Finish(new Color("C00B20"), 0.22f);
        float axle = spec.WheelbaseM * 0.5f;
        // The lower contour follows the two tire arches. Keep a separate inset undertray
        // behind them so the rubber and wheel faces stay visible from all camera angles.
        var bodyRows = new System.Collections.Generic.List<Station>
        {
            new(-2.15f, 0.18f, 0.635f, 0.70f, 0.755f, 0.68f),
            new(-2.09f, 0.135f, 0.70f, 0.79f, 0.84f, 0.70f),
            new(-1.79f, 0.13f, 0.755f, 0.845f, 0.888f, 0.72f)
        };
        foreach (int end in new[] { -1, 1 })
        {
            float z = end * axle;
            if (end == 1) bodyRows.Add(new(0.18f, 0.135f, 0.89f, 0.845f, 0.889f, 0.745f));
            float radius = end < 0 ? spec.WheelRadiusFrontM : spec.WheelRadiusRearM;
            float arch = radius + 0.046f;
            float top = end < 0 ? 0.797f : 0.94f;
            bodyRows.Add(new(z - arch - 0.035f, 0.13f, top - 0.023f, 0.857f, 0.894f, 0.734f));
            for (int j = 0; j <= 18; j++)
            {
                float t = j * Mathf.Pi / 18;
                float forward = -Mathf.Cos(t);
                bodyRows.Add(new(z + forward * arch, radius + Mathf.Sin(t) * arch, top + forward * 0.021f,
                    0.898f, 0.905f, 0.745f));
            }
            bodyRows.Add(new(z + arch + 0.035f, 0.13f, top + 0.024f, 0.857f, 0.894f, 0.734f));
        }
        bodyRows.Add(new(2.01f, 0.15f, 0.96f, 0.84f, 0.88f, 0.736f));
        bodyRows.Add(new(2.14f, 0.205f, 0.858f, 0.748f, 0.797f, 0.713f));
        Shell(body, paint, bodyRows.ToArray());
        Box(body, new(1.28f, 0.35f, 4.09f), dark, new(0, 0.31f, 0));

        Shell(body, glass,
            new(-1.125f, 0.799f, 0.837f, 0.757f, 0.76f, 0.72f),
            new(-0.30f, 0.82f, 1.328f, 0.832f, 0.78f, 0.65f),
            new(0.45f, 0.833f, 1.386f, 0.844f, 0.784f, 0.67f),
            new(1.59f, 0.866f, 1.357f, 0.815f, 0.768f, 0.649f),
            new(1.99f, 0.876f, 0.968f, 0.783f, 0.757f, 0.67f));
        Shell(body, paint,
            new(-0.336f, 1.27f, 1.329f, 0.674f, 0.69f, 0.58f),
            new(0.15f, 1.305f, 1.39f, 0.699f, 0.713f, 0.60f),
            new(0.81f, 1.326f, 1.401f, 0.696f, 0.71f, 0.61f),
            new(1.67f, 1.28f, 1.365f, 0.683f, 0.697f, 0.60f));
        Box(body, new(1.39f, 0.046f, 0.22f), dark, new(0, 1.31f, 1.758f), 0.06f);
        Box(body, new(0.65f, 0.026f, 0.03f), rearLight, new(0, 1.29f, 1.858f));
        Box(body, new(1.51f, 0.04f, 0.32f), dark, new(0, 0.149f, -2.021f));
        Box(body, new(1.45f, 0.112f, 0.096f), dark, new(0, 0.596f, -2.12f));
        Box(body, new(1.316f, 0.28f, 0.055f), dark, new(0, 0.332f, -2.142f));
        for (int line = 0; line < 4; line++)
            Box(body, new(1.17f, 0.014f, 0.02f), glass, new(0, 0.229f + 0.051f * line, -2.176f));
        Box(body, new(1.41f, 0.018f, 0.017f), runningLight, new(0, 0.604f, -2.178f));
        Box(body, new(0.32f, 0.128f, 0.02f), dark, new(0, 0.63f, -2.178f));
        Box(body, new(0.455f, 0.114f, 0.025f), alloy, new(0, 0.359f, 2.164f));
        Box(body, new(1.47f, 0.128f, 0.088f), dark, new(0, 0.244f, 2.128f));

        foreach (int side in new[] { -1, 1 })
        {
            Box(body, new(0.082f, 0.093f, 1.83f), dark, new(side * 0.842f, 0.148f, 0));
            Box(body, new(0.029f, 0.023f, 1.78f), alloy, new(side * 0.88f, 0.196f, 0));
            Box(body, new(0.019f, 0.52f, 0.015f), dark, new(side * 0.89f, 0.53f, 0.188f));
            Box(body, new(0.075f, 0.482f, 0.085f), dark, new(side * 0.766f, 1.107f, 0.19f))
                .RotateZ(side * 0.19f);
            Box(body, new(0.061f, 0.114f, 0.99f), paint, new(side * 0.754f, 1.068f, -0.708f), -0.552f);
            Box(body, new(0.112f, 0.444f, 0.209f), paint, new(side * 0.768f, 1.115f, 1.536f), -0.47f)
                .RotateZ(side * 0.21f);
            Box(body, new(0.03f, 0.033f, 0.17f), dark, new(side * 0.879f, 0.745f, 0.013f));
            Box(body, new(0.036f, 0.034f, 0.173f), dark, new(side * 0.88f, 0.781f, 0.867f));
            Box(body, new(0.215f, 0.05f, 0.08f), dark, new(side * 0.851f, 0.899f, -0.73f));
            Box(body, new(0.171f, 0.083f, 0.117f), paint, new(side * 0.956f, 0.947f, -0.726f));
            Box(body, new(0.137f, 0.059f, 0.015f), alloy, new(side * 0.962f, 0.944f, -0.663f));
            Box(body, new(0.395f, 0.077f, 0.036f), runningLight, new(side * 0.528f, 0.603f, -2.165f));
            Box(body, new(0.123f, 0.085f, 0.049f), dark, new(side * 0.698f, 0.344f, -2.139f));
            Box(body, new(0.497f, 0.109f, 0.041f), rearLight, new(side * 0.527f, 0.736f, 2.14f));
            Piece(body, Disc(0.051f, 0.127f), alloy, new(side * 0.604f, 0.201f, 2.131f)).RotateX(Mathf.Pi / 2);
        }
    }

    private static void Coupe(Node3D root, float center, bool prototype, Material paint, Material dark)
    {
        var body = new Node3D { Position = new Vector3(0, 0, center) };
        root.AddChild(body);
        var glass = Finish(new Color("284965"), 0.11f, 0.36f);
        var lamp = Finish(new Color("E2F8FF"), 0.28f);
        float top = prototype ? 0.87f : 1.1f;
        Box(body, new(1.44f, 0.43f, 4.38f), paint, new(0, 0.36f, 0));
        Box(body, new(1.8f, 0.17f, 4.24f), paint, new(0, 0.63f, 0));
        Box(body, new(1.81f, 0.05f, 4.47f), dark, new(0, 0.12f, 0));
        Box(body, new(1.42f, 0.15f, 1.18f), glass, new(0, top - 0.17f, -0.56f), -0.39f);
        Box(body, new(1.42f, 0.16f, 1.34f), glass, new(0, top - 0.15f, 1.04f), 0.31f);
        Box(body, new(1.38f, 0.065f, 0.63f), paint, new(0, top + 0.075f, 0.22f));
        Box(body, new(1.65f, 0.045f, 0.28f), dark, new(0, 0.94f, 1.96f));
        Box(body, new(1.27f, 0.19f, 0.04f), dark, new(0, 0.3f, -2.2f));
        foreach (int sign in new[] { -1, 1 })
        {
            Box(body, new(0.2f, 0.42f, 1.88f), paint, new(0.79f * sign, 0.36f, 0));
            Box(body, new(0.07f, 0.29f, 0.13f), dark, new(sign * 0.55f, 0.8f, 1.95f));
            Box(body, new(0.39f, 0.075f, 0.04f), lamp, new(sign * 0.66f, 0.61f, -2.13f));
        }
    }

    private static StandardMaterial3D Finish(Color color, float rough, float metal = 0.08f) =>
        new() { AlbedoColor = color, Metallic = metal, Roughness = rough };

    private static CylinderMesh Disc(float radius, float thickness) =>
        new() { Height = thickness, TopRadius = radius, BottomRadius = radius, RadialSegments = 48, Rings = 1 };

    private static TorusMesh Ring(float radius, float thickness) =>
        new() { InnerRadius = radius - thickness, OuterRadius = radius + thickness, Rings = 48, RingSegments = 6 };

    private static MeshInstance3D Piece(Node3D parent, Mesh mesh, Material material, Vector3 at)
    {
        var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at };
        parent.AddChild(part);
        return part;
    }

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Material material, Vector3 at, float tilt = 0)
    {
        var part = Piece(parent, new BoxMesh { Size = size }, material, at);
        part.Rotation = new Vector3(tilt, 0, 0);
        return part;
    }
}
