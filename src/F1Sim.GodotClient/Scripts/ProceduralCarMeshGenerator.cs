using System;
using System.IO;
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

    public void BuildForEra(EraPhysicsConfig era, bool desktopParticles, bool isGhostVisual = false, uint? customPrimaryHex = null)
    {
        _eraDto = era;
        _isGhostVisual = isGhostVisual;

        foreach (Node child in GetChildren())
            child.QueueFree();

        uint priHex = customPrimaryHex ?? era.PrimaryLiveryHex;
        Color primaryCol = ColorFromRgbHex(priHex);
        Color accentCol = ColorFromRgbHex(era.SecondaryLiveryHex);

        if (isGhostVisual)
        {
            primaryCol = new Color(0.25f, 0.88f, 1.0f, 0.38f);
            accentCol = new Color(0.85f, 0.96f, 1.0f, 0.38f);
        }

        // Check external .glb mod override first (`user://mods/<eraId>.glb` or `./mods/<eraId>.glb`)
        if (!isGhostVisual && TryLoadExternalGlbMod(era.EraId))
        {
            SetupDesktopVfx(era, desktopParticles);
            return;
        }

        var bodyMat = CreateBodyMaterial(primaryCol, isGhostVisual, roughness: era.YearStart < 1970 ? 0.36f : 0.22f);
        var accentMat = CreateBodyMaterial(accentCol, isGhostVisual, roughness: 0.28f);
        var carbonMat = CreateBodyMaterial(new Color(0.11f, 0.12f, 0.14f, primaryCol.A), isGhostVisual, roughness: 0.48f);
        var tireMat = CreateBodyMaterial(new Color(0.09f, 0.09f, 0.10f, primaryCol.A), isGhostVisual, roughness: 0.86f);

        _chassisRoot = new Node3D { Name = "chassis_root" };
        AddChild(_chassisRoot);

        float wb = era.WheelbaseM;
        float zFront = (1f - era.FrontWeightDistribution) * wb;
        float zRear = -era.FrontWeightDistribution * wb;
        float yUnder = -era.CgHeightM;

        if (era.FrontWheelDrive)
            BuildTouringBody(yUnder, -(zFront + zRear) * 0.5f, bodyMat, accentMat, carbonMat);
        else
            BuildSingleSeaterBody(era, zFront, zRear, yUnder, bodyMat, accentMat, carbonMat);

        // 7. Four Independent Wheels (Bias-Ply Narrow / Wide Slick / 4-Groove 1998-2008 / 18" Rim Covers 2022-2026)
        string[] wheelNames = { "wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr" };
        float xF = 0.5f * era.FrontTrackM;
        float xR = 0.5f * era.RearTrackM;
        Vector3[] mounts =
        {
            new(-xF, yUnder + era.WheelRadiusFrontM, -zFront),
            new(+xF, yUnder + era.WheelRadiusFrontM, -zFront),
            new(-xR, yUnder + era.WheelRadiusRearM, -zRear),
            new(+xR, yUnder + era.WheelRadiusRearM, -zRear)
        };

        bool grooved98 = era.DefaultTireCompound == TireCompoundType.Grooved1998_2008;
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float rad = front ? era.WheelRadiusFrontM : era.WheelRadiusRearM;
            float width = era.FrontWheelDrive ? 0.225f : era.YearStart < 1966 ? 0.17f : (front ? 0.31f : (era.YearStart <= 1992 ? 0.43f : 0.39f));

            var pivot = new Node3D { Name = wheelNames[i], Position = mounts[i] };
            var spin = new Node3D { Name = "SpinHub" };

            var tireCyl = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = rad, BottomRadius = rad, Height = width, RadialSegments = 22 },
                MaterialOverride = tireMat,
                Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
            };
            spin.AddChild(tireCyl);

            float rimRad = era.YearStart >= 2022 ? rad * 0.64f : (era.YearStart < 1966 ? rad * 0.60f : rad * 0.48f);
            var rimCyl = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = rimRad, BottomRadius = rimRad, Height = width + 0.012f, RadialSegments = 16 },
                MaterialOverride = era.YearStart >= 2022 ? carbonMat : accentMat,
                Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
            };
            spin.AddChild(rimCyl);

            if (grooved98)
            {
                // 4 longitudinal FIA grooves (1998–2008)
                for (int g = -2; g <= 1; g++)
                {
                    float xOff = (g + 0.5f) * (width * 0.18f);
                    spin.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = rad + 0.002f, BottomRadius = rad + 0.002f, Height = 0.012f, RadialSegments = 18 },
                        MaterialOverride = carbonMat,
                        Position = new Vector3(xOff, 0f, 0f),
                        Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f)
                    });
                }
            }

            pivot.AddChild(spin);
            AddChild(pivot);
            _wheelPivots[i] = pivot;
            _wheelSpinNodes[i] = spin;
        }

        if (!isGhostVisual)
            SetupDesktopVfx(era, desktopParticles);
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
        var rearLight = CreateBodyMaterial(new Color(1, 0.045f, 0.015f), _isGhostVisual, 0.2f);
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
        Material bodyMat, Material accentMat, Material carbonMat)
    {
        // 1. Sculpted Tapered Fuselage Profile by Era (1950 Cigar -> 2004 Needle Nose -> 2026 Compact Spec)
        MeshInstance3D fuselage = new()
        {
            Name = "FuselageMesh",
            Mesh = BuildTaperedFuselageArrayMesh(era, zFront, zRear, yUnder),
            MaterialOverride = bodyMat
        };
        _chassisRoot.AddChild(fuselage);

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
        if (era.BaseClFront > 0.05f || era.YearStart >= 1968)
        {
            float fwWidth = era.FrontTrackM * (era.YearStart >= 2026 ? 0.92f : 0.98f);
            float rwWidth = era.YearStart >= 2017 ? 0.96f : 0.84f;
            float rwHeight = era.YearStart <= 1970 ? 0.96f : 0.72f; // Iconic 1968 high-strut wing vs modern rear wing

            var fwMain = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(fwWidth, 0.035f, 0.26f) },
                MaterialOverride = accentMat,
                Position = new Vector3(0f, yUnder + 0.06f, -(zFront + 0.56f))
            };
            _chassisRoot.AddChild(fwMain);

            _frontWingFlap = new Node3D
            {
                Name = "wing_front",
                Position = new Vector3(0f, yUnder + 0.10f, -(zFront + 0.44f))
            };
            _frontWingFlap.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(fwWidth * 0.88f, 0.025f, 0.16f) },
                MaterialOverride = bodyMat
            });
            _chassisRoot.AddChild(_frontWingFlap);

            // Rear wing endplates + movable flap
            for (int side = -1; side <= 1; side += 2)
            {
                _chassisRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.025f, rwHeight * 0.55f, 0.36f) },
                    MaterialOverride = carbonMat,
                    Position = new Vector3(side * rwWidth * 0.5f, yUnder + rwHeight * 0.72f, -(zRear - 0.34f))
                });
            }

            _rearWingFlap = new Node3D
            {
                Name = "wing_rear",
                Position = new Vector3(0f, yUnder + rwHeight, -(zRear - 0.34f))
            };
            _rearWingFlap.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(rwWidth, 0.035f, 0.25f) },
                MaterialOverride = accentMat
            });
            _chassisRoot.AddChild(_rearWingFlap);
        }

        // 6. Titanium Halo Hoop + Toggleable Semi-Transparent/Hidden Center Pillar (2018–2026)
        if (era.YearStart >= 2018)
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

    public void SyncInterpolatedPose(in VehiclePhysicsState state, float interpAlpha)
    {
        RenderPoseSnapshot pose = RenderPoseSnapshot.Interpolate(in state.PrevPose, in state.CurrPose, interpAlpha);
        Position = ToGodotVec3(in pose.Position);
        Basis = ToGodotBasis(in pose.Orientation);

        ReadOnlySpan<float> spin = pose.WheelSpinRad;
        ReadOnlySpan<float> comp = pose.SuspCompressionM;
        float zF = (1f - _eraDto.FrontWeightDistribution) * _eraDto.WheelbaseM;
        float zR = -_eraDto.FrontWeightDistribution * _eraDto.WheelbaseM;
        float yUnder = -_eraDto.CgHeightM;

        for (int i = 0; i < 4; i++)
        {
            if (_wheelPivots[i] == null) continue;
            bool front = i < 2;
            float x = (i % 2 == 0 ? -0.5f : 0.5f) * (front ? _eraDto.FrontTrackM : _eraDto.RearTrackM);
            float rad = front ? _eraDto.WheelRadiusFrontM : _eraDto.WheelRadiusRearM;
            float z = front ? -zF : -zR;

            _wheelPivots[i].Position = new Vector3(x, yUnder + rad + comp[i] * 0.55f, z);
            _wheelPivots[i].Rotation = front ? new Vector3(0f, -pose.SteerWheelAngleRad, 0f) : Vector3.Zero;
            if (_wheelSpinNodes[i] != null)
                _wheelSpinNodes[i].Rotation = new Vector3(-spin[i], 0f, 0f);
        }

        if (_steeringWheelVisual != null)
            _steeringWheelVisual.Rotation = new Vector3(0f, 0f, -pose.SteerWheelAngleRad * 6.5f);

        // Animate DRS (2011–2025) & 2026 Dual Active Aero Mode X / Mode Z flaps!
        bool openRear = state.LastAero.DrsActive || state.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag;
        bool openFront = state.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag;

        if (_rearWingFlap != null)
            _rearWingFlap.Rotation = new Vector3(openRear ? Mathf.DegToRad(-19f) : Mathf.DegToRad(8f), 0f, 0f);
        if (_frontWingFlap != null)
            _frontWingFlap.Rotation = new Vector3(openFront ? Mathf.DegToRad(-14f) : Mathf.DegToRad(4f), 0f, 0f);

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

    private static ArrayMesh BuildTaperedFuselageArrayMesh(EraPhysicsConfig era, float zFront, float zRear, float yUnder)
    {
        var st = new SurfaceTool();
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
            : new[] { 0.12f, 0.26f, 0.40f, 0.58f, 0.46f, 0.24f };
        float[] yOffsets = needle2000s && era.YearEnd <= 2013
            ? new[] { yUnder + 0.24f, yUnder + 0.16f, yUnder + 0.05f, yUnder + 0.04f, yUnder + 0.05f, yUnder + 0.08f }
            : new[] { yUnder + 0.12f, yUnder + 0.08f, yUnder + 0.04f, yUnder + 0.04f, yUnder + 0.05f, yUnder + 0.08f };

        const int segs = 10;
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

                st.AddVertex(v00); st.AddVertex(v10); st.AddVertex(v01);
                st.AddVertex(v01); st.AddVertex(v10); st.AddVertex(v11);
            }
        }

        st.GenerateNormals();
        return st.Commit();
    }

    private static ArrayMesh BuildChamferedSidepodMesh(float w, float h, float len, bool cokeBottleTaper)
    {
        var st = new SurfaceTool();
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
            st.AddVertex(f[i]); st.AddVertex(r[i]); st.AddVertex(f[n]);
            st.AddVertex(f[n]); st.AddVertex(r[i]); st.AddVertex(r[n]);
        }
        st.AddVertex(f[0]); st.AddVertex(f[1]); st.AddVertex(f[2]);
        st.AddVertex(f[0]); st.AddVertex(f[2]); st.AddVertex(f[3]);
        st.AddVertex(r[0]); st.AddVertex(r[2]); st.AddVertex(r[1]);
        st.AddVertex(r[0]); st.AddVertex(r[3]); st.AddVertex(r[2]);

        st.GenerateNormals();
        return st.Commit();
    }

    private bool TryLoadExternalGlbMod(string eraId)
    {
        string[] candidates =
        {
            ProjectSettings.GlobalizePath($"user://mods/{eraId}.glb"),
            Path.Combine(OS.GetExecutablePath(), "..", "mods", $"{eraId}.glb"),
            Path.Combine(System.Environment.CurrentDirectory, "mods", $"{eraId}.glb")
        };

        foreach (string path in candidates)
        {
            if (!File.Exists(path)) continue;
            var doc = new GltfDocument();
            var state = new GltfState();
            if (doc.AppendFromFile(path, state) == Error.Ok)
            {
                Node root = doc.GenerateScene(state);
                AddChild(root);
                _chassisRoot = root.GetNodeOrNull<Node3D>("chassis_root") ?? (root as Node3D) ?? new Node3D();
                _wheelPivots[0] = root.GetNodeOrNull<Node3D>("wheel_fl")!;
                _wheelPivots[1] = root.GetNodeOrNull<Node3D>("wheel_fr")!;
                _wheelPivots[2] = root.GetNodeOrNull<Node3D>("wheel_rl")!;
                _wheelPivots[3] = root.GetNodeOrNull<Node3D>("wheel_rr")!;
                _frontWingFlap = root.GetNodeOrNull<Node3D>("wing_front");
                _rearWingFlap = root.GetNodeOrNull<Node3D>("wing_rear");
                _haloCenterPillar = root.GetNodeOrNull<MeshInstance3D>("halo");
                return true;
            }
        }
        return false;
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

    private static StandardMaterial3D CreateBodyMaterial(Color col, bool transparent, float roughness) => new()
    {
        AlbedoColor = col,
        Roughness = roughness,
        Metallic = transparent ? 0.1f : 0.28f,
        Transparency = transparent ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled
    };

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
