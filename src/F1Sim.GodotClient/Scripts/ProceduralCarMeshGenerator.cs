using System;
using F1Sim.NetworkReady;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public enum HaloCockpitVisibility : byte
{
    OpaqueAuthentic = 0,
    SemiTransparent22Percent = 1,
    HiddenCenterPillar = 2
}

/// <summary>
/// Procedural Era-Authentic 3D Monoposto Node &amp; Parametric Curved ArrayMesh Generator (1950–2026):
/// - Generates sculpted era geometry: 1950s cigar fuselage, 1968 high strut wings, 1978 Venturi sidepods + sliding skirts,
///   1986 low flat-bottom twin-turbo, 2004 needle nose + bargeboards + 4-groove tires, 2026 Halo + animated X/Z dual flaps!
/// - Automatically overrides procedural mesh if an external `.glb` mod exists in `user://mods/` or `./mods/` following
///   the standard hierarchy (`chassis_root`, `wheel_fl/fr/rl/rr`, `wing_front`, `wing_rear`, `halo`).
/// </summary>
public partial class ProceduralCarNode3D : Node3D
{
    private Node3D _chassisRoot = null!;
    private readonly Node3D[] _wheelPivots = new Node3D[4];
    private readonly Node3D[] _wheelSpinNodes = new Node3D[4];
    private Node3D? _frontWingFlap;
    private Node3D? _rearWingFlap;
    private Node3D? _steeringWheelVisual;
    private MeshInstance3D? _haloCenterPillar;
    private StandardMaterial3D? _haloPillarMaterial;
    private CpuParticles3D? _titaniumSparks;
    private CpuParticles3D? _lockupSmoke;

    private EraPhysicsConfig _eraDto = null!;
    private bool _isGhostVisual;
    private Node3D? _frontWing;
    private Node3D? _rearWing;
    private readonly Vector3[] _mounts = new Vector3[4];
    private Basis _steeringRest, _frontRest, _rearRest;
    private float _remoteSpin;
    private bool _remote;
    private static readonly string[] WheelNames = ["wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr"];

    internal DynamicTires? Tires { get; private set; }
    internal CarDamageAndVfxController? Effects { get; private set; }
    internal VehicleAppearance Appearance { get; private set; } = null!;
    internal string? ImportedPath { get; private set; }
    internal bool Imported => ImportedPath != null;

    public void BuildForEra(EraPhysicsConfig era, bool desktopParticles, bool isGhostVisual = false, uint? customPrimaryHex = null) =>
        BuildVehicle(era, VehicleAppearance.Default(era, customPrimaryHex), desktopParticles, isGhostVisual);

    internal void BuildVehicle(EraPhysicsConfig era, VehicleAppearance skin, bool desktopParticles,
        bool ghost = false, bool showroom = false, GlbAssetVehicleLoader.GridCache? models = null)
    {
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _eraDto = era;
        Appearance = skin;
        _isGhostVisual = ghost;
        _remote = false;
        _remoteSpin = 0;
        _frontWing = _rearWing = _steeringWheelVisual = _rearWingFlap = _frontWingFlap = null;
        _haloCenterPillar = null;
        _haloPillarMaterial = null;
        _titaniumSparks = _lockupSmoke = null;
        Tires = null;
        Effects = null;
        var paint = new VehiclePaint(skin, ghost);
        string? resolved = null;
        var scene = ghost ? null : GlbAssetVehicleLoader.TryLoad(era, skin.AssetPath, out resolved, models);
        ImportedPath = resolved;
        if (scene != null) BindImported(scene, paint);
        else BuildProcedural(era, paint);

        _steeringRest = _steeringWheelVisual?.Basis ?? Basis.Identity;
        _frontRest = _frontWingFlap?.Basis ?? Basis.Identity;
        _rearRest = _rearWingFlap?.Basis ?? Basis.Identity;
        if (ghost) return;
        // Road cars have dedicated tread and 18/20-inch wheels. Racing tires instead
        // use the live compound, wear and lettering, leaving the authored rims in place.
        if (!Imported || era.EraId is not ("vw_golf_gti" or "stuttgart_gt_clubsport" or "hyperion_valkyrie_track_pro"))
        {
            Tires = new DynamicTires(_wheelSpinNodes, era, Imported);
            SetCompound(era.DefaultTireCompound, era.TireSupplier);
        }
        if (showroom) return;
        Effects = new CarDamageAndVfxController(this, _frontWing, _rearWing, _wheelPivots, era, desktopParticles);
        SetupDesktopVfx(era, desktopParticles);
    }

    private void BindImported(Node3D root, VehiclePaint paint)
    {
        AddChild(root);
        Node3D? Part(string name) => GlbAssetVehicleLoader.FindPart(root, name);
        _chassisRoot = Part("chassis_root")!;
        paint.PaintScene(root);
        _frontWing = Part("wing_front");
        _rearWing = Part("wing_rear");
        _frontWingFlap = Part("front_wing_flap") ?? _frontWing;
        _rearWingFlap = Part("rear_wing_flap") ?? _rearWing;
        _steeringWheelVisual = Part("steering_wheel");
        if (_eraDto.YearStart < 1996 && Part("cockpit_protection_1996") is { } sides) sides.Hide();
        if (_eraDto.YearStart < 2011 && Part("drs_actuator") is { } actuator) actuator.Hide();
        if (Part("halo") is { } halo)
        {
            halo.Visible = _eraDto.YearStart >= 2018;
            _haloCenterPillar = Part("halo_center") as MeshInstance3D;
            if (_haloCenterPillar?.GetActiveMaterial(0) is StandardMaterial3D mat)
                _haloCenterPillar.MaterialOverride = _haloPillarMaterial = (StandardMaterial3D)mat.Duplicate();
        }
        if (Part("driver_number_badge") is { } badge)
            paint.AddNumber(badge, new Vector3(0, 0, 0.002f), Vector3.Zero);
        else AddNoseNumber(paint);

        bool fit = ImportedPath!.StartsWith("assets/models_3d/f1/eras/", StringComparison.Ordinal)
            && FitEraBody(root, Part("wheel_fl")!, Part("wheel_rl")!);
        for (int i = 0; i < 4; i++)
        {
            var wheel = Part(WheelNames[i])!;
            var parent = wheel.GetParent();
            _mounts[i] = wheel.Position;
            if (fit)
            {
                // The era bases use identity chassis axes. Keep steering and spin outside
                // the nonuniform body transform so tires stay circular at every angle.
                float radius = i < 2 ? _eraDto.WheelRadiusFrontM : _eraDto.WheelRadiusRearM;
                var center = root.Transform * wheel.Position;
                center.Y = radius - _eraDto.CgHeightM;
                if (DynamicTires.WheelBounds(wheel) is Aabb bounds && bounds.Size.X > 0 && bounds.Size.Y > 0)
                {
                    float radial = radius * 2 / MathF.Max(bounds.Size.Y, bounds.Size.Z);
                    float lateral = root.Scale.X;
                    if (_eraDto.YearStart == 2017)
                    {
                        float width = i < 2 ? 0.305f : 0.405f;
                        center.X += MathF.Sign(center.X) * (lateral * bounds.Size.X - width) / 2;
                        lateral = width / bounds.Size.X;
                    }
                    wheel.Scale *= new Vector3(lateral, radial, radial);
                }
                _mounts[i] = center;
            }
            parent.RemoveChild(wheel);
            var pivot = new Node3D { Name = $"Suspension_{i}", Position = _mounts[i] };
            (fit ? this : parent).AddChild(pivot);
            var spin = new Node3D { Name = "SpinHub" };
            pivot.AddChild(spin);
            wheel.Position = Vector3.Zero; // keep authored basis, scale and wheel geometry
            spin.AddChild(wheel);
            _wheelPivots[i] = pivot;
            _wheelSpinNodes[i] = spin;
        }
    }

    private bool FitEraBody(Node3D root, Node3D front, Node3D rear)
    {
        float axleSpan = rear.Position.Z - front.Position.Z;
        if (axleSpan < 1 || DynamicTires.WheelBounds(front) is not Aabb tire) return false;
        float width = MathF.Abs(front.Position.X) * 2 + tire.Size.X;
        if (width < 1) return false;
        var spec = GameAppState.Current.Repository.GetSeason(_eraDto.YearStart).AnnualRegulationSpec;
        float lengthScale = _eraDto.WheelbaseM / axleSpan;
        root.Scale = new Vector3(spec.ChassisWidthM / width, 1, lengthScale);
        root.Position = new Vector3(0, -tire.Position.Y - front.Position.Y - _eraDto.CgHeightM,
            _eraDto.WheelbaseM * _eraDto.FrontWeightDistribution - lengthScale * rear.Position.Z);
        return true;
    }

    private void AddNoseNumber(VehiclePaint paint)
    {
        float z = -_eraDto.WheelbaseM * (1 - _eraDto.FrontWeightDistribution);
        float y = _eraDto.YearStart < 1968 ? 0.515f : _eraDto.YearStart is >= 1998 and <= 2013 ? 0.435f : 0.362f;
        if (_eraDto.FrontWheelDrive) y = 0.73f;
        paint.AddNumber(_chassisRoot, new Vector3(0, y - _eraDto.CgHeightM, z),
            new Vector3(-Mathf.Pi / 2 - 0.05f, 0, Mathf.Pi));
    }

    private void BuildProcedural(EraPhysicsConfig era, VehiclePaint paint)
    {
        _chassisRoot = new Node3D { Name = "chassis_root" };
        AddChild(_chassisRoot);
        float zFront = (1f - era.FrontWeightDistribution) * era.WheelbaseM;
        float zRear = -era.FrontWeightDistribution * era.WheelbaseM;
        float yUnder = -era.CgHeightM;
        _chassisRoot.AddChild(new Node3D { Name = "driver_seat", Position = new Vector3(0, yUnder + 0.2f, 0) });

        bool closed = Appearance.AssetPath?.StartsWith("assets/models_3d/collection_cars/", StringComparison.Ordinal) == true
            && era.EraId != "milano_tipo_159_oro_edition" && !era.FrontWheelDrive;
        if (closed)
        {
            var shell = new Node3D { Position = new Vector3(0, yUnder, 0) };
            _chassisRoot.AddChild(shell);
            GarageTurntable.Coupe(shell, -(zFront + zRear) * 0.5f, era.EraId == "hyperion_valkyrie_track_pro",
                paint.Primary, paint.Carbon);
        }
        else if (era.FrontWheelDrive)
            BuildTouringBody(yUnder, -(zFront + zRear) * 0.5f, paint.Primary, paint.Secondary, paint.Carbon);
        else
        {
            _frontWing = new Node3D { Name = "wing_front" };
            _rearWing = new Node3D { Name = "wing_rear" };
            _chassisRoot.AddChild(_frontWing);
            _chassisRoot.AddChild(_rearWing);
            BuildSingleSeaterBody(era, zFront, zRear, yUnder, paint.Primary, paint.Secondary, paint.Carbon, paint.Accent);
            AddFormulaDetails(paint, -zFront, -zRear, yUnder);
        }
        if (!closed) AddNoseNumber(paint);
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float radius = front ? era.WheelRadiusFrontM : era.WheelRadiusRearM;
            float width = DynamicTires.Width(era, i);
            float x = (i % 2 == 0 ? -0.5f : 0.5f) * (front ? era.FrontTrackM : era.RearTrackM);
            _mounts[i] = new Vector3(x, yUnder + radius, front ? -zFront : -zRear);
            var pivot = new Node3D { Name = WheelNames[i], Position = _mounts[i] };
            var spin = new Node3D { Name = "SpinHub" };
            float rim = radius * (era.YearStart >= 2022 ? 0.64f : era.YearStart < 1966 ? 0.60f : 0.48f);
            void Cylinder(float r, float w, Material material)
            {
                spin.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = w, RadialSegments = 32 },
                    MaterialOverride = material, Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
                });
            }
            if (_isGhostVisual) Cylinder(radius, width, paint.Carbon);
            Cylinder(rim, width + 0.012f, paint.Secondary);
            Cylinder(rim * 0.82f, width + 0.014f, paint.Carbon);
            Cylinder(rim * 0.27f, width + 0.019f, paint.Secondary);
            Cylinder(rim * 0.15f, width + 0.026f, paint.Accent);
            pivot.AddChild(spin);
            AddChild(pivot);
            _wheelPivots[i] = pivot;
            _wheelSpinNodes[i] = spin;
        }
    }

    internal void SetCompound(TireCompoundType compound, TireSupplierType supplier)
    {
        if ((int)compound >= TireCompoundSpec.CompoundCount) compound = _eraDto.DefaultTireCompound;
        Tires?.Apply(compound, supplier, Appearance.Stripe(compound));
    }

    private void BuildTouringBody(float floor, float center, Material paint, Material trim, Material dark)
    {
        void Panel(float x, float h, float z, float w, float height, float length, Material material, float tilt = 0f)
        {
            _chassisRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(w, height, length) },
                MaterialOverride = material,
                Position = new Vector3(x, floor + h, center + z),
                Rotation = new Vector3(tilt, 0, 0)
            });
        }

        // Compact hatch. The axle midpoint is behind the centre of gravity.
        Panel(0, 0.32f, 0, 1.31f, 0.57f, 4.287f, paint);
        Panel(0, 0.62f, 0, 1.79f, 0.19f, 4.25f, paint);
        Panel(0, 0.89f, 0.56f, 1.61f, 0.48f, 2.32f, dark);
        Panel(0, 0.87f, -0.78f, 1.6f, 0.12f, 0.89f, dark, -0.62f);
        Panel(0, 0.89f, 1.79f, 1.6f, 0.12f, 0.62f, dark, 1.04f);
        Panel(0, 1.15f, 0.62f, 1.62f, 0.075f, 2.36f, paint);
        Panel(0, 0.33f, -2.15f, 1.28f, 0.34f, 0.024f, dark);
        Panel(0, 0.32f, 2.15f, 1.29f, 0.29f, 0.024f, dark);
        Panel(0, 0.36f, 2.17f, 0.47f, 0.105f, 0.035f, trim);
        Panel(0, 1.16f, 1.89f, 1.63f, 0.056f, 0.30f, paint);
        Material rearLight = _isGhostVisual ? trim : new StandardMaterial3D { AlbedoColor = new Color(1, 0.045f, 0.015f), Roughness = 0.2f };
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Panel(sign * 0.76f, 0.28f, 0, 0.245f, 0.56f, 1.88f, paint);
            Panel(sign * 0.76f, 0.28f, -1.90f, 0.245f, 0.50f, 0.47f, paint);
            Panel(sign * 0.76f, 0.28f, 1.90f, 0.245f, 0.50f, 0.47f, paint);
            Panel(sign * 0.81f, 0.90f, 0.47f, 0.06f, 0.47f, 0.095f, paint);
            Panel(sign * 0.81f, 0.90f, 1.62f, 0.08f, 0.47f, 0.21f, paint);
            Panel(sign * 0.91f, 0.77f, -0.73f, 0.22f, 0.105f, 0.158f, paint);
            Panel(sign * 0.63f, 0.57f, -2.14f, 0.43f, 0.11f, 0.055f, trim);
            Panel(sign * 0.58f, 0.59f, 2.14f, 0.57f, 0.12f, 0.055f, rearLight);
        }
    }

    private void BuildSingleSeaterBody(EraPhysicsConfig era, float zFront, float zRear, float yUnder,
        Material bodyMat, Material accentMat, Material carbonMat, Material highlight)
    {
        // 1. Sculpted Tapered Fuselage Profile by Era (1950 Cigar -> 2004 Needle Nose -> 2026 Compact Spec)
        MeshInstance3D fuselage = new()
        {
            Name = "FuselageMesh",
            Mesh = BuildTaperedFuselageArrayMesh(era, zFront, zRear, yUnder),
            MaterialOverride = bodyMat
        };
        _chassisRoot.AddChild(fuselage);
        if (era.YearStart >= 1970)
            _chassisRoot.AddChild(new MeshInstance3D
            {
                Name = "floor", Mesh = new BoxMesh { Size = new Vector3(1.34f, 0.035f, era.WheelbaseM * 0.7f) },
                MaterialOverride = carbonMat, Position = new Vector3(0, yUnder + 0.037f, 0.14f)
            });

        // 2. Sidepods & Sliding Skirts (1970–2026)
        if (era.YearStart >= 1970)
        {
            float podW = era.YearStart >= 2022 ? 0.44f : (era.YearStart <= 1988 ? 0.50f : 0.46f);
            float podH = era.YearStart <= 1982 ? 0.34f : 0.29f;
            float podL = era.WheelbaseM * 0.56f;

            for (int side = -1; side <= 1; side += 2)
            {
                var pod = new MeshInstance3D
                {
                    Mesh = BuildChamferedSidepodMesh(podW, podH, podL, era.YearStart >= 2014),
                    MaterialOverride = bodyMat,
                    Position = new Vector3(side * (0.24f + podW * 0.46f), yUnder + podH * 0.54f, -0.08f)
                };
                _chassisRoot.AddChild(pod);
                _chassisRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.035f, 0.046f, podL * 0.87f) },
                    Position = new Vector3(side * (0.24f + podW * 0.968f), yUnder + 0.105f, -0.10f),
                    Rotation = new Vector3(0, side * (era.YearStart >= 2014 ? -0.037f : 0), 0),
                    MaterialOverride = highlight
                });

                if (era.HasSlidingSkirts)
                {
                    // Era 4 (1977-1982): Ceramic-tipped sliding lateral Venturi skirts!
                    var skirt = new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(0.022f, 0.12f, podL * 0.94f) },
                        MaterialOverride = carbonMat,
                        Position = new Vector3(side * (0.24f + podW * 0.92f), yUnder + 0.02f, -0.08f)
                    };
                    _chassisRoot.AddChild(skirt);
                }
            }
        }

        // 3. Era-Specific Bargeboards (1998–2008 Aero Extremes)
        if (era.YearStart >= 1998 && era.YearEnd <= 2008)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var barge = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.26f, 0.58f) },
                    MaterialOverride = accentMat,
                    Position = new Vector3(side * 0.48f, yUnder + 0.18f, -(zFront - 0.55f)),
                    Rotation = new Vector3(0f, side * -0.24f, 0f)
                };
                _chassisRoot.AddChild(barge);
            }
        }

        // 4. Cockpit Rim, Driver Helmet & Visible Steering Wheel
        var helmet = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.145f, Height = 0.29f, RadialSegments = 16, Rings = 8 },
            MaterialOverride = accentMat,
            Position = new Vector3(0f, yUnder + (era.YearStart < 1968 ? 0.66f : 0.54f), -0.10f)
        };
        _chassisRoot.AddChild(helmet);

        _steeringWheelVisual = new Node3D
        {
            Name = "steering_wheel",
            Position = new Vector3(0f, yUnder + (era.YearStart < 1968 ? 0.54f : 0.43f), -0.38f)
        };
        var rimMesh = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.095f, OuterRadius = 0.125f, Rings = 16, RingSegments = 12 },
            MaterialOverride = carbonMat,
            Rotation = new Vector3(Mathf.DegToRad(72f), 0f, 0f)
        };
        _steeringWheelVisual.AddChild(rimMesh);
        _chassisRoot.AddChild(_steeringWheelVisual);

        // 5. Front & Rear Wings (1968–2026) with Movable DRS & 2026 Active Mode X/Z Dual Flaps!
        if (era.YearStart >= 1968)
        {
            float fwWidth = era.FrontTrackM * (era.YearStart >= 2026 ? 0.92f : 0.98f);
            float rwWidth = era.YearStart >= 2017 ? 0.96f : 0.84f;
            float rwHeight = era.YearStart <= 1970 ? 0.96f : 0.72f; // Iconic 1968 high-strut wing vs modern rear wing

            var fwMain = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(fwWidth, 0.035f, 0.26f) },
                MaterialOverride = carbonMat,
                Position = new Vector3(0f, yUnder + 0.06f, -(zFront + 0.56f))
            };
            _frontWing!.AddChild(fwMain);

            _frontWingFlap = new Node3D
            {
                Name = "front_wing_flap",
                Position = new Vector3(0f, yUnder + 0.10f, -(zFront + 0.44f))
            };
            _frontWingFlap.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(fwWidth * 0.88f, 0.025f, 0.16f) },
                MaterialOverride = bodyMat
            });
            _frontWing.AddChild(_frontWingFlap);

            // Rear wing endplates + movable flap
            for (int side = -1; side <= 1; side += 2)
            {
                _frontWing.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.022f, 0.15f, 0.39f) },
                    MaterialOverride = highlight,
                    Position = new Vector3(side * fwWidth * 0.5f, yUnder + 0.105f, -(zFront + 0.5f))
                });
                _rearWing!.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.025f, rwHeight * 0.55f, 0.36f) },
                    MaterialOverride = carbonMat,
                    Position = new Vector3(side * rwWidth * 0.5f, yUnder + rwHeight * 0.72f, -(zRear - 0.34f))
                });
            }

            _rearWingFlap = new Node3D
            {
                Name = "rear_wing_flap",
                Position = new Vector3(0f, yUnder + rwHeight, -(zRear - 0.34f))
            };
            _rearWingFlap.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(rwWidth, 0.035f, 0.25f) },
                MaterialOverride = accentMat
            });
            _rearWing!.AddChild(_rearWingFlap);
        }

        // 6. Titanium Halo Hoop + Toggleable Semi-Transparent/Hidden Center Pillar (2018–2026)
        if (era.YearStart < 2018) _chassisRoot.AddChild(new Node3D { Name = "halo" });
        else
        {
            var haloHoop = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.25f, OuterRadius = 0.285f, Rings = 18, RingSegments = 10 },
                MaterialOverride = carbonMat,
                Position = new Vector3(0f, yUnder + 0.57f, -0.22f),
                Rotation = new Vector3(Mathf.DegToRad(8f), 0f, 0f)
            };
            _chassisRoot.AddChild(haloHoop);

            _haloPillarMaterial = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.12f, 0.13f, 0.15f, 1.0f),
                Roughness = 0.38f,
                Metallic = 0.45f
            };
            _haloCenterPillar = new MeshInstance3D
            {
                Name = "halo",
                Mesh = new CylinderMesh { TopRadius = 0.020f, BottomRadius = 0.026f, Height = 0.22f, RadialSegments = 10 },
                MaterialOverride = _haloPillarMaterial,
                Position = new Vector3(0f, yUnder + 0.47f, -0.47f),
                Rotation = new Vector3(Mathf.DegToRad(-24f), 0f, 0f)
            };
            _chassisRoot.AddChild(_haloCenterPillar);
        }
    }

    public void SetHaloCockpitVisibility(HaloCockpitVisibility mode, bool isCockpitCameraActive)
    {
        if (_haloCenterPillar == null || _haloPillarMaterial == null) return;

        if (!isCockpitCameraActive || mode == HaloCockpitVisibility.OpaqueAuthentic)
        {
            _haloCenterPillar.Visible = true;
            _haloPillarMaterial.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
            _haloPillarMaterial.AlbedoColor = new Color(0.12f, 0.13f, 0.15f, 1.0f);
        }
        else if (mode == HaloCockpitVisibility.SemiTransparent22Percent)
        {
            _haloCenterPillar.Visible = true;
            _haloPillarMaterial.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            _haloPillarMaterial.AlbedoColor = new Color(0.12f, 0.13f, 0.15f, 0.22f);
        }
        else
        {
            _haloCenterPillar.Visible = false;
        }
    }

    public void SyncInterpolatedPose(in VehiclePhysicsState state, float interpAlpha, float dt = 0f)
    {
        RenderPoseSnapshot pose = RenderPoseSnapshot.Interpolate(in state.PrevPose, in state.CurrPose, interpAlpha);
        Position = ToGodotVec3(in pose.Position);
        Basis = ToGodotBasis(in pose.Orientation);

        ReadOnlySpan<float> spin = pose.WheelSpinRad;
        ReadOnlySpan<float> comp = pose.SuspCompressionM;
        _remote = false;
        ReadOnlySpan<WheelCornerStruct> wheels = state.Wheels;
        SetCompound(state.Setup.Compound, _eraDto.TireSupplier);
        for (int i = 0; i < 4; i++)
        {
            _wheelPivots[i].Position = _mounts[i] + Vector3.Up * comp[i] * 0.55f;
            _wheelPivots[i].Rotation = i < 2 ? new Vector3(0f, -pose.SteerWheelAngleRad, 0f) : Vector3.Zero;
            _wheelSpinNodes[i].Rotation = new Vector3(-spin[i], 0f, 0f);
            Tires?.SetWear(i, wheels[i].Wear01, wheels[i].Graining01, wheels[i].Blistering01);
        }
        Effects?.Apply(in state, dt);
        if (_steeringWheelVisual != null)
            _steeringWheelVisual.Basis = _steeringRest * new Basis(Vector3.Back, -pose.SteerWheelAngleRad * 6.5f);

        // Animate DRS (2011–2025) & 2026 Dual Active Aero Mode X / Mode Z flaps!
        bool openRear = state.LastAero.DrsActive || state.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag;
        bool openFront = state.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag;

        // Authored flaps slope up towards +Z. Positive local X opens them around
        // the exported hinges. The procedural plates use a different neutral pose.
        if (_rearWingFlap != null)
        {
            float angle = Imported ? (openRear ? 0.50f : 0f) : Mathf.DegToRad(openRear ? -19f : 8f);
            _rearWingFlap.Basis = _rearRest * new Basis(Vector3.Right, angle);
        }
        if (_frontWingFlap != null)
        {
            float angle = Imported ? (openFront ? 0.37f : 0f) : Mathf.DegToRad(openFront ? -14f : 4f);
            _frontWingFlap.Basis = _frontRest * new Basis(Vector3.Right, angle);
        }

        if (!_isGhostVisual)
        {
            if (_titaniumSparks != null)
                _titaniumSparks.Emitting = state.LastSuspension.PlankBottoming && state.SpeedKph > 155f;

            if (_lockupSmoke != null)
            {
                ReadOnlySpan<WheelCornerStruct> ws = state.Wheels;
                bool locked = (ws[0].IsLockedUp || ws[1].IsLockedUp || ws[2].IsLockedUp || ws[3].IsLockedUp) && state.SpeedKph > 35f;
                _lockupSmoke.Emitting = locked;
            }
        }
    }

    internal void SyncRemote(in ReplicatedVehiclePose pose, float dt)
    {
        Position = ToGodotVec3(pose.PositionWorld);
        Basis = ToGodotBasis(pose.OrientationWorld.Normalized());
        if (!_remote)
        {
            _remote = true;
            if (_titaniumSparks != null) _titaniumSparks.Emitting = false;
            if (_lockupSmoke != null) _lockupSmoke.Emitting = false;
            if (_steeringWheelVisual != null) _steeringWheelVisual.Basis = _steeringRest;
            if (_rearWingFlap != null) _rearWingFlap.Basis = _rearRest;
            if (_frontWingFlap != null) _frontWingFlap.Basis = _frontRest;
            for (int i = 0; i < 4; i++)
            {
                _wheelPivots[i].Position = _mounts[i];
                _wheelPivots[i].Rotation = Vector3.Zero;
                Tires?.SetWear(i, 0, 0, 0);
            }
        }
        SetCompound((TireCompoundType)pose.ActiveTireCompound, (TireSupplierType)pose.TireSupplier);
        if (pose.IsRetiredDnf == 0 && pose.PitStopPhase != (byte)PitStopPhase.Servicing)
        {
            float speed = -ToGodotVec3(pose.LinearVelocityWorld).Dot(Basis.Z);
            _remoteSpin = (_remoteSpin + speed * dt / _eraDto.WheelRadiusFrontM) % Mathf.Tau;
            foreach (var hub in _wheelSpinNodes) hub.Rotation = new Vector3(-_remoteSpin, 0, 0);
        }
        Effects?.ApplyRemote(in pose, dt);
    }

    private static ArrayMesh BuildTaperedFuselageArrayMesh(EraPhysicsConfig era, float zFront, float zRear, float yUnder)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        bool cigar50s = era.YearStart < 1968;
        bool needle2000s = era.YearStart >= 1998;
        float noseTipZ = -(zFront + (cigar50s ? 0.55f : 0.78f));
        float tailZ = -(zRear - 0.42f);

        // 6 longitudinal cross-section rings from nosecone tip to gearbox diffuser tail
        float[] zSlices =
        {
            noseTipZ,
            -(zFront + 0.10f),
            -0.45f,
            0.05f,
            -(zRear + 0.15f),
            tailZ
        };
        float[] halfWidths = cigar50s
            ? new[] { 0.16f, 0.34f, 0.42f, 0.42f, 0.34f, 0.18f }
            : new[] { 0.08f, 0.19f, 0.31f, 0.34f, 0.28f, 0.15f };
        float[] heights = cigar50s
            ? new[] { 0.22f, 0.44f, 0.54f, 0.52f, 0.44f, 0.26f }
            : new[] { 0.12f, 0.26f, 0.40f, 0.51f, 0.37f, 0.24f };
        float[] yOffsets = needle2000s && era.YearEnd <= 2013
            ? new[] { yUnder + 0.24f, yUnder + 0.16f, yUnder + 0.05f, yUnder + 0.04f, yUnder + 0.05f, yUnder + 0.08f }
            : new[] { yUnder + 0.12f, yUnder + 0.08f, yUnder + 0.04f, yUnder + 0.04f, yUnder + 0.05f, yUnder + 0.08f };

        const int segs = 16;
        var ringVerts = new Vector3[zSlices.Length, segs];
        for (int s = 0; s < zSlices.Length; s++)
        {
            for (int k = 0; k < segs; k++)
            {
                float ang = (Mathf.Tau * k) / segs;
                float cx = Mathf.Cos(ang) * halfWidths[s];
                float cy = (Mathf.Sin(ang) * 0.5f + 0.5f) * heights[s] + yOffsets[s];
                ringVerts[s, k] = new Vector3(cx, cy, zSlices[s]);
            }
        }

        for (int s = 0; s < zSlices.Length - 1; s++)
        {
            for (int k = 0; k < segs; k++)
            {
                int kNext = (k + 1) % segs;
                Vector3 v00 = ringVerts[s, k];
                Vector3 v01 = ringVerts[s, kNext];
                Vector3 v10 = ringVerts[s + 1, k];
                Vector3 v11 = ringVerts[s + 1, kNext];

                float u = (float)k / segs, u1 = (float)(k + 1) / segs;
                float v = (float)s / (zSlices.Length - 1), v1 = (float)(s + 1) / (zSlices.Length - 1);
                st.SetUV(new(u, v)); st.AddVertex(v00);
                st.SetUV(new(u, v1)); st.AddVertex(v10);
                st.SetUV(new(u1, v)); st.AddVertex(v01);
                st.SetUV(new(u1, v)); st.AddVertex(v01);
                st.SetUV(new(u, v1)); st.AddVertex(v10);
                st.SetUV(new(u1, v1)); st.AddVertex(v11);
            }
        }

        st.GenerateNormals();
        return st.Commit();
    }

    private static ArrayMesh BuildChamferedSidepodMesh(float w, float h, float len, bool cokeBottleTaper)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float rearScale = cokeBottleTaper ? 0.58f : 0.88f;

        Vector3[] f =
        {
            new(-w * 0.5f, -h * 0.5f, -len * 0.5f),
            new(+w * 0.5f, -h * 0.5f, -len * 0.5f),
            new(+w * 0.42f, +h * 0.5f, -len * 0.5f),
            new(-w * 0.5f, +h * 0.5f, -len * 0.5f)
        };
        Vector3[] r =
        {
            new(-w * 0.5f, -h * 0.5f, +len * 0.5f),
            new(+w * 0.5f * rearScale, -h * 0.5f, +len * 0.5f),
            new(+w * 0.38f * rearScale, +h * 0.42f, +len * 0.5f),
            new(-w * 0.5f, +h * 0.42f, +len * 0.5f)
        };

        for (int i = 0; i < 4; i++)
        {
            int n = (i + 1) % 4;
            st.SetUV(new(0, 0)); st.AddVertex(f[i]);
            st.SetUV(new(1, 0)); st.AddVertex(r[i]);
            st.SetUV(new(0, 1)); st.AddVertex(f[n]);
            st.SetUV(new(0, 1)); st.AddVertex(f[n]);
            st.SetUV(new(1, 0)); st.AddVertex(r[i]);
            st.SetUV(new(1, 1)); st.AddVertex(r[n]);
        }
        st.AddVertex(f[0]); st.AddVertex(f[1]); st.AddVertex(f[2]);
        st.AddVertex(f[0]); st.AddVertex(f[2]); st.AddVertex(f[3]);
        st.AddVertex(r[0]); st.AddVertex(r[2]); st.AddVertex(r[1]);
        st.AddVertex(r[0]); st.AddVertex(r[3]); st.AddVertex(r[2]);

        st.GenerateNormals();
        return st.Commit();
    }

    private void SetupDesktopVfx(EraPhysicsConfig era, bool desktopParticles)
    {
        if (!desktopParticles) return;

        if (era.HasTitaniumSkidBlocks)
        {
            _titaniumSparks = new CpuParticles3D
            {
                Emitting = false,
                Amount = 32,
                Lifetime = 0.34f,
                Mesh = new BoxMesh { Size = new Vector3(0.025f, 0.025f, 0.09f) },
                Position = new Vector3(0f, -era.CgHeightM + 0.02f, 0.85f),
                Direction = new Vector3(0f, 0.25f, 1f),
                Spread = 22f,
                InitialVelocityMin = 10f,
                InitialVelocityMax = 22f,
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(1.0f, 0.80f, 0.28f),
                    EmissionEnabled = true,
                    Emission = new Color(1.0f, 0.65f, 0.14f),
                    EmissionEnergyMultiplier = 3.6f
                }
            };
            AddChild(_titaniumSparks);
        }

        _lockupSmoke = new CpuParticles3D
        {
            Emitting = false,
            Amount = 22,
            Lifetime = 0.60f,
            Mesh = new SphereMesh { Radius = 0.20f, Height = 0.40f },
            Position = new Vector3(0f, -era.CgHeightM + 0.14f, -0.95f),
            Direction = new Vector3(0f, 0.32f, 1f),
            Spread = 28f,
            InitialVelocityMin = 3f,
            InitialVelocityMax = 7f,
            MaterialOverride = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.86f, 0.88f, 0.90f, 0.38f),
                Roughness = 1.0f
            }
        };
        AddChild(_lockupSmoke);
    }

    public static Color ColorFromRgbHex(uint hex) => new(
        ((hex >> 16) & 0xFF) / 255f,
        ((hex >> 8) & 0xFF) / 255f,
        (hex & 0xFF) / 255f,
        1.0f);

    public static Vector3 ToGodotVec3(in Vec3 v) => new(v.X, v.Y, -v.Z);

    public static Basis ToGodotBasis(in Quat q)
    {
        Vec3 r = q.Rotate(in Vec3.Right);
        Vec3 u = q.Rotate(in Vec3.Up);
        Vec3 f = q.Rotate(in Vec3.Forward);
        return new Basis(
            new Vector3(r.X, r.Y, -r.Z),
            new Vector3(u.X, u.Y, -u.Z),
            new Vector3(-f.X, -f.Y, f.Z));
    }
}
