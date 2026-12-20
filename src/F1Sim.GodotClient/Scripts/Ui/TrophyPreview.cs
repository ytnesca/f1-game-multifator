using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>A self-contained trophy display. An unearned cup is a preview, never an inventory record.</summary>
internal partial class TrophyPreview : SubViewportContainer
{
    public int Place { get; init; }
    private readonly Node3D _cup = new();
    private double _time;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(320, 270);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
        Stretch = true;
        var view = new SubViewport
        {
            OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa2X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
        };
        AddChild(view);
        view.AddChild(_cup);
        var camera = new Camera3D { Position = new Vector3(0, 1.12f, 6.5f), Fov = 33, Current = true };
        view.AddChild(camera);
        camera.LookAt(Vector3.Zero);
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("A2AED4"),
                AmbientLightEnergy = 0.65f
            }
        });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new(-35, -32, 0), LightEnergy = 1.6f });
        view.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(23, 135, 0), LightColor = new Color("DBEFFD"), LightEnergy = 1.8f
        });
        var metal = new StandardMaterial3D
        {
            AlbedoColor = Place switch { 2 => new Color("B6D1E7"), 3 => new Color("DA804B"), _ => new Color("FFCC60") },
            Metallic = 0.52f, Roughness = 0.25f
        };
        var marble = new StandardMaterial3D { AlbedoColor = new Color("25334C"), Roughness = 0.55f };
        void Section(float y, float height, float bottom, float top, StandardMaterial3D surface, int sides = 48)
        {
            _cup.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh
                {
                    Height = height, BottomRadius = bottom, TopRadius = top, RadialSegments = sides
                },
                Position = new(0, y, 0), MaterialOverride = surface
            });
        }

        Section(-1.49f, .1f, .87f, .84f, metal);
        Section(-1.27f, .36f, .83f, .76f, marble);
        Section(-1.06f, .08f, .78f, .78f, metal);
        Section(-.91f, .24f, .65f, .17f, metal);
        Section(-.58f, .44f, .13f, .095f, metal);
        Section(-.37f, .11f, .22f, .22f, metal);
        Section(-.17f, .32f, .12f, .55f, metal);
        Section(.11f, .24f, .55f, .76f, metal);
        Section(.66f, .86f, .76f, .91f, metal);
        Section(1.10f, .08f, .96f, .96f, metal);
        Section(1.145f, .01f, .83f, .83f, marble);
        foreach (int side in new[] { -1, 1 })
        {
            _cup.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = .35f, OuterRadius = .45f },
                MaterialOverride = metal, RotationDegrees = new(90, 0, -24 * side),
                Position = new(.915f * side, .55f, 0), Scale = new(.84f, 1, 1.48f)
            });
        }
        _cup.AddChild(new Label3D
        {
            Text = Place > 0 ? $"P{Place}" : "F1SIM", Font = Broadcast.Display, FontSize = 64,
            Position = new(0, .62f, .866f), PixelSize = .007f, OutlineSize = 0, Modulate = Broadcast.Ink
        });
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _cup.Rotation = new Vector3(0, Mathf.Sin((float)_time * .68f) * .39f, 0);
    }
}
