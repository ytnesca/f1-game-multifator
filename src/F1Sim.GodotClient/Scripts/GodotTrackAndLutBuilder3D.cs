using System;
using System.Collections.Generic;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>
/// 1:1 Metric Circuit Builder (1 unit = 1 meter) with Separated High-Density Collision Mesh,
/// Unified Single-Pass Vulkan 1.1 / GLES 3.2 Weather &amp; Rubber 256x1 LUT Shader (0 Extra Draw Calls),
/// GPU-Instanced MultiMesh Detachable Braking Boards (300m–50m), Decade-Styled Billboards,
/// 5-Red-Light FIA Starting Gantry, Electronic Flag Panels, DRS / 2026 Mode X Zones, and 3D Dynamic Racing Line.
/// </summary>
public partial class GodotTrackAndLutBuilder3D : Node3D
{
    private Image _lutImage256 = null!;
    private ImageTexture _lutTexture256 = null!;
    private readonly byte[] _lutRgbBytes = new byte[256 * 3];

    private MultiMeshInstance3D? _brakeBoardsMultiMesh;
    private readonly MeshInstance3D[] _gantryRedLights = new MeshInstance3D[5];
    private readonly StandardMaterial3D[] _gantryLightMats = new StandardMaterial3D[5];
    private StandardMaterial3D? _flagPanelMaterial;
    private MeshInstance3D? _dynamicRacingLineMesh;
    private MeshInstance3D? _cornerRacingLineMesh;

    public bool ShaderCompiledCleanly { get; private set; }

    public void BuildCircuit1To1(
        TrackDefinitionDto dto,
        in TrackBakedLookup baked,
        in WeatherTrackLutState weather,
        int eraYearStart,
        bool isMobileLod)
    {
        foreach (Node child in GetChildren())
            child.QueueFree();

        // 1. Initialize 256x1 RGB8 LUT Texture for 0-extra-draw-call Rubber & Rain Dry-Trail Shader
        UploadWeatherLutTexture(in weather);

        int visualStride = isMobileLod ? 3 : 1;
        SeparatedTrackMeshes separated = TrackSplineCompiler.BuildSeparatedCollisionAndVisualMeshes(in baked, visualStride);

        // 2. Separated High-Density Physics Collision StaticBody3D (1.25m metric precision!)
        BuildSeparatedCollisionStaticBody(separated);

        // 3. Visual LOD Track Mesh with Unified Vulkan 1.1 & OpenGL ES 3.2 LUT Shader
        Shader? lutShader = GD.Load<Shader>("res://Shaders/TrackWeatherLutUnified.gdshader");
        ShaderCompiledCleanly = lutShader != null;
        var asphaltTint = new Color(0.18f, 0.19f, 0.21f);
        var kerbTint = eraYearStart < 1975 ? new Color(0.65f, 0.60f, 0.52f) : new Color(0.86f, 0.17f, 0.16f);
        float kerbCycles = MathF.Round(baked.TotalLengthMeters / 4f);
        Material RoadMaterial(bool kerb, Color tint)
        {
            if (lutShader == null)
                return new StandardMaterial3D { AlbedoColor = tint, Roughness = kerb ? 0.70f : 0.82f };
            var material = new ShaderMaterial { Shader = lutShader };
            material.SetShaderParameter("weather_rubber_lut", _lutTexture256);
            material.SetShaderParameter("surface_color", tint);
            material.SetShaderParameter("is_kerb", kerb);
            material.SetShaderParameter("kerb_cycles", kerbCycles);
            return material;
        }
        var runoffMat = new StandardMaterial3D
        {
            AlbedoColor = dto.TrackId.Contains("monte_carlo", StringComparison.OrdinalIgnoreCase)
                ? new Color(0.26f, 0.28f, 0.31f)
                : new Color(0.24f, 0.42f, 0.20f),
            Roughness = 0.94f
        };

        var trackMesh = new ArrayMesh();
        Vector3[] gVerts = ConvertVec3List(separated.VisualVertices);
        Vector3[] gNorms = ConvertVec3List(separated.VisualNormals);
        Vector2[] gUvs = ConvertUvList(separated.VisualUvs);

        // TrackSplineCompiler emits seven vertices per cross-section. The closing ring must
        // reach UV.y = 1, even when the mobile stride leaves a partial step before the line.
        const int columns = 7;
        var distances = new Vector2[gUvs.Length];
        for (int row = 0; row < gUvs.Length / columns; row++)
        {
            bool closing = row == gUvs.Length / columns - 1;
            ref readonly var pt = ref baked.Samples[closing ? 0 : row * visualStride];
            for (int col = 0; col < columns; col++)
            {
                int i = row * columns + col;
                if (closing)
                {
                    gVerts[i] = gVerts[col];
                    gNorms[i] = gNorms[col];
                    gUvs[i] = new Vector2(gUvs[col].X, 1f);
                }
                // UV2 stores signed metres from the ideal line and metres to the asphalt edge.
                float halfWidth = pt.TrackWidthM * 0.5f;
                float lateral = (col - 3) * halfWidth;
                distances[i] = new Vector2(lateral - pt.RacingLineLateralM, halfWidth - MathF.Abs(lateral));
            }
        }

        AddIndexedSurface(trackMesh, gVerts, gNorms, gUvs, separated.AsphaltIndices, RoadMaterial(false, asphaltTint), distances);
        AddIndexedSurface(trackMesh, gVerts, gNorms, gUvs, separated.KerbIndices, RoadMaterial(true, kerbTint));
        AddIndexedSurface(trackMesh, gVerts, gNorms, gUvs, separated.RunoffIndices, runoffMat);

        AddChild(new MeshInstance3D { Name = "TrackVisualLod1To1", Mesh = trackMesh });

        // 4. GPU-Instanced MultiMesh Detachable Braking Boards (300m, 200m, 150m, 100m, 50m -> 1 single draw call!)
        BuildDetachableBrakingBoardsMultiMesh(in baked);

        // 5. GPU-Instanced MultiMesh Decade-Styled Trackside Billboards & Guard-Rails (1 draw call each!)
        BuildDecadeBillboardsAndBarriersMultiMesh(in baked, eraYearStart, isMobileLod);

        // 6. Painted DRS (2011–2025) & 2026 Active Mode X Asphalt Activation Lines + 80 km/h Pit-Lane Entry/Exit
        BuildAeroZoneAndPitLines(dto, in baked);

        // 7. FIA 5-Red-Light Start Gantry & Electronic Flag Panels
        BuildStartGantryAndFlagPanels(in baked);

        // 8. 3D Dynamic Racing Line Ribbon (Toggleable Accessibility Assist)
        _dynamicRacingLineMesh = BuildDynamicRacingLine3D(in baked, false);
        _cornerRacingLineMesh = BuildDynamicRacingLine3D(in baked, true);
    }

    public void UploadWeatherLutTexture(in WeatherTrackLutState weather)
    {
        bool changed = EncodeWeatherLut(in weather, _lutRgbBytes);
        if (_lutImage256 == null)
        {
            _lutImage256 = Image.CreateFromData(256, 1, false, Image.Format.Rgb8, _lutRgbBytes);
            _lutTexture256 = ImageTexture.CreateFromImage(_lutImage256);
        }
        else if (changed)
        {
            _lutImage256.SetData(256, 1, false, Image.Format.Rgb8, _lutRgbBytes);
            _lutTexture256.Update(_lutImage256);
        }
    }

    // Sample the physics model on both sides of the groove. Compress millimetres to
    // optical coverage to retain drizzle detail while allowing deeper puddles to saturate.
    internal static bool EncodeWeatherLut(in WeatherTrackLutState weather, Span<byte> rgb)
    {
        static byte Coverage(float mm) => (byte)MathF.Round(255f * mm / (mm + 0.60f));

        bool changed = false;
        for (int i = 0; i < 256; i++)
        {
            float u = (i + 0.5f) / 256f;
            weather.SampleSectorLut(u, true, out float rubber, out float onLineMm);
            weather.SampleSectorLut(u, false, out _, out float offLineMm);
            int o = i * 3;
            byte r = (byte)MathF.Round(255f * System.Math.Clamp(rubber, 0f, 1f));
            byte g = Coverage(onLineMm);
            byte b = Coverage(offLineMm);
            if (rgb[o] == r && rgb[o + 1] == g && rgb[o + 2] == b) continue;
            rgb[o] = r;
            rgb[o + 1] = g;
            rgb[o + 2] = b;
            changed = true;
        }
        return changed;
    }

    public void SyncDynamicTrackSignage(in TrackBakedLookup baked, in RaceRulesState rules, LineHelp lineMode)
    {
        if (_dynamicRacingLineMesh != null)
            _dynamicRacingLineMesh.Visible = lineMode == LineHelp.Full;
        if (_cornerRacingLineMesh != null)
            _cornerRacingLineMesh.Visible = lineMode == LineHelp.Corners;

        // Sync detachable braking boards (including flying knocked-down boards!)
        if (_brakeBoardsMultiMesh?.Multimesh != null)
        {
            MultiMesh mm = _brakeBoardsMultiMesh.Multimesh;
            int count = System.Math.Min(mm.InstanceCount, baked.BrakeBoards.Length);
            for (int i = 0; i < count; i++)
            {
                ref readonly DetachableBoardStruct b = ref baked.BrakeBoards[i];
                Vector3 pos = ProceduralCarNode3D.ToGodotVec3(in b.CurrentPos) + new Vector3(0f, b.IsDetached ? 0.25f : 0.75f, 0f);
                Vector3 fwd = ProceduralCarNode3D.ToGodotVec3(in b.ForwardFacing).Normalized();
                if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;

                Basis basis = Basis.LookingAt(fwd, Vector3.Up);
                if (b.IsDetached)
                    basis = basis.Rotated(Vector3.Right, 1.25f);
                mm.SetInstanceTransform(i, new Transform3D(basis, pos));
            }
        }

        // Sync FIA 5-Red-Light Gantry
        bool lightsOut = rules.StartPhase == StartSequencePhase.LightsOutRacing;
        for (int i = 0; i < 5; i++)
        {
            if (_gantryLightMats[i] == null) continue;
            bool lit = !lightsOut && rules.RedLightsCount > i;
            Color col = lit ? new Color(1.0f, 0.10f, 0.08f) : new Color(0.14f, 0.05f, 0.05f);
            _gantryLightMats[i].AlbedoColor = col;
            _gantryLightMats[i].Emission = lit ? col : Colors.Black;
            _gantryLightMats[i].EmissionEnergyMultiplier = lit ? 3.5f : 0f;
        }

        // Sync Electronic Flag LED Panels
        if (_flagPanelMaterial != null)
        {
            Color fCol = rules.ActiveFlag switch
            {
                FlagSignal.YellowLocalized => new Color(1.0f, 0.84f, 0.08f),
                FlagSignal.SafetyCar => new Color(1.0f, 0.56f, 0.05f),
                FlagSignal.BlueLapped => new Color(0.15f, 0.55f, 1.0f),
                FlagSignal.RedSessionStopped => new Color(1.0f, 0.12f, 0.12f),
                _ => new Color(0.12f, 0.92f, 0.36f)
            };
            _flagPanelMaterial.AlbedoColor = fCol;
            _flagPanelMaterial.Emission = fCol;
        }
    }

    private void BuildSeparatedCollisionStaticBody(SeparatedTrackMeshes separated)
    {
        int triIndices = separated.CollisionIndices.Count;
        if (triIndices < 3) return;

        var faces = new Vector3[triIndices];
        // Use the same winding as the road surface so top-down ray tests hit its front side.
        for (int i = 0; i < triIndices; i++)
            faces[i] = ProceduralCarNode3D.ToGodotVec3(separated.CollisionVertices[separated.CollisionIndices[i]]);

        var shape = new ConcavePolygonShape3D { Data = faces };
        var body = new StaticBody3D { Name = "HighDensityCollision1To1" };
        body.AddChild(new CollisionShape3D { Shape = shape });
        AddChild(body);
    }

    private void BuildDetachableBrakingBoardsMultiMesh(in TrackBakedLookup baked)
    {
        int n = baked.BrakeBoards.Length;
        if (n == 0) return;

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = n,
            Mesh = new BoxMesh { Size = new Vector3(1.15f, 1.35f, 0.08f) }
        };

        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.45f
        };
        mm.Mesh.SurfaceSetMaterial(0, mat);

        for (int i = 0; i < n; i++)
        {
            ref readonly DetachableBoardStruct b = ref baked.BrakeBoards[i];
            Color boardCol = b.DistanceLabelM switch
            {
                300 => new Color(0.12f, 0.12f, 0.14f),
                200 => new Color(0.15f, 0.36f, 0.82f),
                150 => new Color(0.92f, 0.78f, 0.12f),
                100 => new Color(0.94f, 0.94f, 0.96f),
                _ => new Color(0.90f, 0.18f, 0.16f) // 50m urgent red marker
            };
            mm.SetInstanceColor(i, boardCol);
        }

        _brakeBoardsMultiMesh = new MultiMeshInstance3D { Name = "DetachableBrakingBoardsMM", Multimesh = mm };
        AddChild(_brakeBoardsMultiMesh);
    }

    private void BuildDecadeBillboardsAndBarriersMultiMesh(in TrackBakedLookup baked, int eraYearStart, bool isMobileLod)
    {
        int stride = isMobileLod ? 18 : 10;
        int samples = baked.Samples.Length;
        int count = System.Math.Max(1, samples / stride);

        Color eraBoardTint = eraYearStart < 1989
            ? new Color(0.92f, 0.88f, 0.76f) // Vintage 1950–1988 painted timber/ivory boards
            : (eraYearStart <= 2008 ? new Color(0.86f, 0.20f, 0.18f) : new Color(0.10f, 0.62f, 0.78f));

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = count * 2,
            Mesh = new BoxMesh { Size = new Vector3(0.22f, 1.15f, 6.2f) }
        };
        mm.Mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = eraBoardTint, Roughness = 0.65f });

        int idx = 0;
        for (int s = 0; s < count; s++)
        {
            ref readonly SplineBakedPoint pt = ref baked.Samples[(s * stride) % samples];
            Vector3 fwd = ProceduralCarNode3D.ToGodotVec3(in pt.ForwardTangent).Normalized();
            if (fwd.LengthSquared() < 0.01f) fwd = Vector3.Forward;
            Basis b = Basis.LookingAt(fwd, Vector3.Up);

            for (int side = -1; side <= 1; side += 2)
            {
                Vec3 wPos = pt.CenterPos + pt.RightVec * (side * (0.5f * pt.TrackWidthM + 6.4f));
                Vector3 gPos = ProceduralCarNode3D.ToGodotVec3(in wPos) + new Vector3(0f, 0.58f, 0f);
                mm.SetInstanceTransform(idx++, new Transform3D(b, gPos));
            }
        }

        AddChild(new MultiMeshInstance3D { Name = "DecadeTracksideBarriersMM", Multimesh = mm });
    }

    private void BuildAeroZoneAndPitLines(TrackDefinitionDto dto, in TrackBakedLookup baked)
    {
        var aeroMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.15f, 0.95f, 0.55f),
            EmissionEnabled = true,
            Emission = new Color(0.10f, 0.75f, 0.40f),
            EmissionEnergyMultiplier = 1.4f
        };

        foreach (var zone in dto.ActiveAeroZones)
        {
            baked.EvaluateAtDistance(zone.ActivationStartM, out SplineBakedPoint pt);
            Vector3 pos = ProceduralCarNode3D.ToGodotVec3(in pt.CenterPos) + new Vector3(0f, 0.03f, 0f);
            Vector3 fwd = ProceduralCarNode3D.ToGodotVec3(in pt.ForwardTangent).Normalized();
            var line = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(pt.TrackWidthM, 0.02f, 0.65f) },
                MaterialOverride = aeroMat,
                Transform = new Transform3D(Basis.LookingAt(fwd, Vector3.Up), pos)
            };
            AddChild(line);
        }

        // Pit-lane 80 km/h speed limit entry line
        baked.EvaluateAtDistance(dto.PitLane.EntryDistanceM, out SplineBakedPoint pitPt);
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(4.5f, 0.03f, 0.55f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.65f, 0.10f) },
            Position = ProceduralCarNode3D.ToGodotVec3(in pitPt.CenterPos) + new Vector3(0f, 0.04f, 0f)
        });
    }

    private void BuildStartGantryAndFlagPanels(in TrackBakedLookup baked)
    {
        baked.EvaluateAtDistance(6f, out SplineBakedPoint startPt);
        Vector3 center = ProceduralCarNode3D.ToGodotVec3(in startPt.CenterPos);
        Vector3 fwd = ProceduralCarNode3D.ToGodotVec3(in startPt.ForwardTangent).Normalized();
        Basis gantryBasis = Basis.LookingAt(fwd, Vector3.Up);

        var gantryRoot = new Node3D { Name = "FiaStartGantry5Lights", Transform = new Transform3D(gantryBasis, center) };
        var frameMat = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.18f), Metallic = 0.6f, Roughness = 0.4f };

        gantryRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(startPt.TrackWidthM + 3.5f, 0.45f, 0.45f) },
            MaterialOverride = frameMat,
            Position = new Vector3(0f, 5.4f, 0f)
        });

        for (int i = 0; i < 5; i++)
        {
            var lMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.2f, 0.04f, 0.04f),
                EmissionEnabled = true,
                Emission = Colors.Black
            };
            _gantryLightMats[i] = lMat;
            var pod = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f },
                MaterialOverride = lMat,
                Position = new Vector3((i - 2) * 0.85f, 4.9f, 0.25f)
            };
            _gantryRedLights[i] = pod;
            gantryRoot.AddChild(pod);
        }
        AddChild(gantryRoot);

        // Trackside Electronic Flag LED Panels (8 panels around circuit)
        _flagPanelMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.92f, 0.36f),
            EmissionEnabled = true,
            Emission = new Color(0.12f, 0.92f, 0.36f),
            EmissionEnergyMultiplier = 2.0f
        };
        for (int p = 0; p < 8; p++)
        {
            baked.EvaluateAtDistance((baked.TotalLengthMeters * p) / 8f + 45f, out SplineBakedPoint fp);
            Vec3 w = fp.CenterPos - fp.RightVec * (0.5f * fp.TrackWidthM + 2.2f);
            AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.1f, 0.8f, 0.12f) },
                MaterialOverride = _flagPanelMaterial,
                Position = ProceduralCarNode3D.ToGodotVec3(in w) + new Vector3(0f, 2.4f, 0f)
            });
        }
    }

    private MeshInstance3D? BuildDynamicRacingLine3D(in TrackBakedLookup baked, bool cornersOnly)
    {
        using var st = new SurfaceTool();
        bool any = false;
        st.Begin(Mesh.PrimitiveType.Triangles);

        int n = baked.Samples.Length;
        const int step = 3;
        for (int i = 0; i < n; i += step)
        {
            ref readonly SplineBakedPoint a = ref baked.Samples[i];
            ref readonly SplineBakedPoint b = ref baked.Samples[(i + step) % n];

            if (cornersOnly && MathF.Abs(a.SignedCurvatureInvM) < 0.003f) continue;
            any = true;
            Vec3 ca = a.CenterPos + a.RightVec * a.RacingLineLateralM + Vec3.Up * 0.045f;
            Vec3 cb = b.CenterPos + b.RightVec * b.RacingLineLateralM + Vec3.Up * 0.045f;

            Vector3 aL = ProceduralCarNode3D.ToGodotVec3(ca - a.RightVec * 0.28f);
            Vector3 aR = ProceduralCarNode3D.ToGodotVec3(ca + a.RightVec * 0.28f);
            Vector3 bL = ProceduralCarNode3D.ToGodotVec3(cb - b.RightVec * 0.28f);
            Vector3 bR = ProceduralCarNode3D.ToGodotVec3(cb + b.RightVec * 0.28f);

            Color lineCol = MathF.Abs(a.SignedCurvatureInvM) > 0.008f
                ? LocalizationAndGlossaryPtBr.AccentWarning
                : LocalizationAndGlossaryPtBr.AccentPositive;

            st.SetColor(lineCol); st.AddVertex(aL);
            st.SetColor(lineCol); st.AddVertex(bL);
            st.SetColor(lineCol); st.AddVertex(aR);

            st.SetColor(lineCol); st.AddVertex(aR);
            st.SetColor(lineCol); st.AddVertex(bL);
            st.SetColor(lineCol); st.AddVertex(bR);
        }

        if (!any) return null;
        st.GenerateNormals();
        var ribbon = new MeshInstance3D
        {
            Name = cornersOnly ? "CornerRacingLine3D" : "DynamicRacingLine3D",
            Visible = false,
            Mesh = st.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
        AddChild(ribbon);
        return ribbon;
    }

    private static Vector3[] ConvertVec3List(List<Vec3> src)
    {
        var arr = new Vector3[src.Count];
        for (int i = 0; i < src.Count; i++)
            arr[i] = ProceduralCarNode3D.ToGodotVec3(src[i]);
        return arr;
    }

    private static Vector2[] ConvertUvList(List<(float U, float V)> src)
    {
        var arr = new Vector2[src.Count];
        for (int i = 0; i < src.Count; i++)
            arr[i] = new Vector2(src[i].U, src[i].V);
        return arr;
    }

    private static void AddIndexedSurface(ArrayMesh mesh, Vector3[] verts, Vector3[] norms, Vector2[] uvs, List<int> indices, Material mat, Vector2[]? distances = null)
    {
        if (indices.Count < 3) return;
        // ToGodotVec3 already reflects Z. The resulting top faces are clockwise in Godot.
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        if (distances != null) arrays[(int)Mesh.ArrayType.TexUV2] = distances;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();

        int sIdx = mesh.GetSurfaceCount();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(sIdx, mat);
    }
}
