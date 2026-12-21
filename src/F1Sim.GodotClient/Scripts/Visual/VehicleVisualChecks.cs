using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading.Tasks;
using F1Sim.Core;
using F1Sim.Mods;
using F1Sim.NetworkReady;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

// Exercises the same rendering bridge as the race. No writes to the player's save, mods or grid.
public partial class SimulationBootstrap
{
    private static void Verify(bool valid, string subject)
    {
        if (!valid) throw new InvalidOperationException(subject);
    }

    private async void RunVisualChecks()
    {
        SetPhysicsProcess(false);
        SetProcess(false);
        try
        {
            SelectSeasonAndRebuild(2026);
            CheckWetFilm();
            CheckTiresAndService();
            CheckDamageAndPools();
            CheckReplicatedVisuals();
            CheckAssetLoading();
            if (ScreenRouter.HasArg("--capture") && DisplayServer.GetName() != "headless")
                await CaptureVisuals();
            // Leave the render callback and flush the temporary GLB scenes before shutting down.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print("[VISUAL-TEST-OK] Pneus, boxes, danos, replicação, GLB, pintura e pista.");
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PushError($"[VISUAL-TEST-FAIL] {e}");
            GetTree().Quit(1);
        }
    }

    private static void CheckWetFilm()
    {
        Span<byte> rgb = stackalloc byte[768];
        rgb.Clear();
        var dry = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var wet = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        Verify(GodotTrackAndLutBuilder3D.EncodeWeatherLut(in dry, rgb) && rgb[1] == 0 && rgb[2] == 0, "Pista seca");
        Verify(GodotTrackAndLutBuilder3D.EncodeWeatherLut(in wet, rgb) && rgb[2] > rgb[1] && rgb[1] > 0, "Filme de água");
        Verify(!GodotTrackAndLutBuilder3D.EncodeWeatherLut(in wet, rgb), "LUT inalterada");
        wet.SectorDryGroove01[1] = 1f;
        Verify(GodotTrackAndLutBuilder3D.EncodeWeatherLut(in wet, rgb) && rgb[4] < rgb[1] && rgb[5] == rgb[2],
            "Secagem localizada na linha");
        GD.Print("[Visual] LUT de 256 setores, piso seco, chuva e secagem da linha OK");
    }

    private void CheckTiresAndService()
    {
        var node = _carNodes3D[0];
        var tires = node.Tires!;
        for (int i = 1; i < TireSupplierSpec.SupplierCount; i++)
        {
            node.SetCompound(TireCompoundType.GroovedHard, (TireSupplierType)i);
            Verify(tires.HasDecal && tires.GrooveCount == 4 &&
                tires.BrandRgb == TireSupplierSpec.Get((TireSupplierType)i).BrandAccentHex, $"Fornecedor {i}");
        }
        foreach (float abrasion in new[] { 0.1f, 0.5f, 0.9f })
        {
            var roles = HistoricalSeasonRepository.GetSeasonTireAllocation(2026, abrasion);
            var skin = node.Appearance with { Weekend = roles };
            Verify(skin.Stripe(roles.WeekendHardCompound!.Value) == 0xFFFFFF &&
                   skin.Stripe(roles.WeekendMediumCompound!.Value) == 0xFFFF00 &&
                   skin.Stripe(roles.WeekendSoftCompound!.Value) == 0xFF0000, "Trio de fim de semana");
        }

        var car = PlayerVehicle;
        car.Setup.Compound = TireCompoundType.Medium;
        car.Wheels[0].Wear01 = 0.82f;
        car.Wheels[0].Graining01 = 0.3f;
        car.Wheels[0].Blistering01 = 0.4f;
        car.PitStop.Phase = PitStopPhase.Servicing;
        car.PitStop.Order.NextCompound = TireCompoundType.ExtremeWet;
        car.PitStop.LastResult.TotalStationaryTimeSec = 0.001f;
        node.SyncInterpolatedPose(in car, 1);
        Verify(tires.GrooveCount == 0 && !tires.IsWetWeather && tires.Wear(0).X > 0.8f && tires.Wear(1) == Vector3.Zero, "Desgaste independente");
        ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in PlayerEra, default,
            ref _bakedTrack, ref _weatherLut, in _raceRules, 99, 0, ZeroAllocPhysicsWorld.SubStep240Dt);
        node.SyncInterpolatedPose(in car, 1);
        Verify(car.PitStop.PitStopsCompleted == 1 && tires.Compound == TireCompoundType.ExtremeWet &&
               tires.IsWetWeather && tires.GrooveCount == 0 && tires.Wear(0) == Vector3.Zero &&
               tires.Supplier == CurrentEraDto.TireSupplier, "Troca de pneus no primeiro quadro");
        GD.Print("[Visual] 9 marcas, trios C1–C5, 4 sulcos, slick e troca para chuva no primeiro quadro OK");
    }

    private void CheckDamageAndPools()
    {
        var node = _carNodes3D[0];
        var fx = node.Effects!;
        var car = PlayerVehicle;
        car.Damage.FrontWingDetached = car.Damage.RearWingDetached = true;
        car.Damage.LastImpactLocalDir = new Vec3(1, 0, 1);
        car.Damage.LastImpactImpulseNs = 8500;
        car.Damage.DebrisBurstCounter++;
        car.Damage.WheelDetachedMask = 5;
        node.SyncInterpolatedPose(in car, 1, 1f / 60);
        bool Visible(string name) => GlbAssetVehicleLoader.FindPart(node, name)!.IsVisibleInTree();
        Verify(!Visible("wing_front") && !Visible("wing_rear") && !Visible("wheel_fl") &&
            Visible("wheel_fr") && !Visible("wheel_rl") && Visible("wheel_rr"), "Peças destacadas");
        Verify(fx.ActiveFragments > 0 && fx.ActiveSparks > 0 && fx.EmittedBursts == 1, "Jato de carbono");
        foreach (var fault in new[] { MechanicalFailureFlags.IceBlownTerminal, MechanicalFailureFlags.RadiatorLeak,
            MechanicalFailureFlags.TurboLagOrWasteGateFault, MechanicalFailureFlags.HydraulicSteeringHeavy })
        {
            car.Components.ActiveFailureFlags = fault;
            fx.Apply(in car, 1f / 60);
            Verify(fx.EngineSmoking && fx.ActiveSmoke > 0 && fx.EmittedBursts == 1, "Fumaça e deduplicação");
        }
        car.Damage = default;
        car.Components.ActiveFailureFlags = MechanicalFailureFlags.BrakeFailure | MechanicalFailureFlags.RadiatorLeak;
        car.Components.BrakeFailureMask = 8;
        fx.Apply(in car, 0.02f);
        Verify(Visible("wing_front") && Visible("wheel_fl") && fx.SmokingBrakeMask == 8, "Reparo e freio RR");
        // Warm JIT and interop paths before measuring the hot loop with repeated particle recycling.
        for (int i = 0; i < 64; i++) { car.Damage.DebrisBurstCounter++; fx.Apply(in car, 1f / 60); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 480; i++)
        {
            car.Damage.DebrisBurstCounter++;
            fx.Apply(in car, 1f / 60);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Verify(allocated == 0, $"Pool de detritos alocou {allocated} bytes");
        Verify(fx.ActiveFragments <= 28 && fx.ActiveSparks <= 56 && fx.ActiveSmoke <= 48, "Capacidade dos efeitos");
        car.IsRetiredDnf = true;
        fx.Apply(in car, 0.02f);
        Verify(fx.IsRetiredDnf, "Abandono");
        node.SyncInterpolatedPose(in PlayerVehicle, 1);
        GD.Print($"[Visual] Danos, falhas, freios, abandono e 480 quadros com detritos = {allocated} bytes .NET");
    }

    private void CheckReplicatedVisuals()
    {
        var node = _carNodes3D[1];
        var fx = node.Effects!;
        var snapshot = RaceStateSnapshot.CaptureDeterministic(31, SelectedYear, CurrentTrackDto.TrackId,
            _vehiclesBuffer.AsSpan(0, 2), new[] { TireSupplierType.Pirelli, TireSupplierType.Michelin });
        Verify(ApplyRemoteSnapshot(snapshot), "Chegada de snapshot");
        SyncGridVisuals(1, 0.01f);
        var update = new RaceStateSnapshot
        {
            AuthoritativeTick120Hz = 32, CircuitId = snapshot.CircuitId, SeasonYear = SelectedYear,
            Vehicles = [new ReplicatedVehiclePose
            {
                PlayerSlot = 1, PositionWorld = new Vec3(1, 2, 3), OrientationWorld = Quat.Identity,
                BrokenPartsFlags = 1 | (8 << 2), ActiveFailureFlags = (uint)MechanicalFailureFlags.IceCylinderMisfire,
                DebrisBurstCounter = 1, PitStopPhase = (byte)PitStopPhase.Servicing,
                ActiveTireCompound = (byte)TireCompoundType.GroovedSoft, TireSupplier = (byte)TireSupplierType.Bridgestone
            }]
        };
        Verify(ApplyRemoteSnapshot(update) && !ApplyRemoteSnapshot(snapshot), "Rejeição de pacote atrasado");
        SyncGridVisuals(1, 0.01f);
        SyncGridVisuals(1, 0.01f);
        Verify(node.Position == new Vector3(1, 2, -3) && fx.BrokenPartsFlags == 33 && fx.EngineSmoking &&
            fx.PitPhase == PitStopPhase.Servicing && fx.EmittedBursts == 1 &&
            node.Tires is { Compound: TireCompoundType.GroovedSoft, Supplier: TireSupplierType.Bridgestone },
            "Partes, falha, emissão, boxes, composto e fornecedor remotos");
        ClearRemoteVisuals();
        SyncGridVisuals(1, 0.01f);
        Verify(fx.BrokenPartsFlags == 0 && !fx.EngineSmoking && fx.PitPhase == PitStopPhase.None, "Desconexão");
        GD.Print("[Visual] Replicação, pacote atrasado e retorno ao estado local OK");
    }

    private void CheckBundledModels(GameAppState app, ProceduralCarNode3D probe)
    {
        bool mobile = GlbAssetVehicleLoader.Mobile;
        string suffix = mobile ? "_mobile.glb" : ".glb";
        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (int year = 1950; year <= 2026; year++)
            foreach (string path in GlbAssetVehicleLoader.ModelPaths(year, null, false, mobile))
                paths.Add(path);
        Verify(paths.Count == 16, "Cobertura das 12 eras e dos 4 portões anuais");
        foreach (var (id, _) in VehicleCatalog.List(app))
            if (VehicleAppearance.CatalogPath(id) is { } catalog) paths.Add(catalog[..^4] + suffix);
        Verify(paths.Count == 30, "Catálogo de carros-prêmio e de coleção");
        foreach (string path in paths)
        {
            // A loose checkout must never hide an incomplete export.
            var model = GlbAssetVehicleLoader.ImportBundled(path);
            Verify(model != null, $"GLB ausente ou inválido no pacote: {path}");
            // Defer disposal until the render server has processed this batch of GLB imports.
            model!.QueueFree();
        }

        string active = $"assets/models_3d/f1/2026/f1_2026_active_aero_xz{suffix}";
        foreach (var car in _carNodes3D)
            Verify(car.ImportedPath == active &&
                   GlbAssetVehicleLoader.FindPart(car, "front_wing_flap") != null &&
                   GlbAssetVehicleLoader.FindPart(car, "rear_wing_flap") != null, "Grid com aero ativa 2026");

        foreach (var id in new[] { "ferrari_f2004_2004", "vw_golf_gti" })
        {
            var vehicle = VehicleCatalog.Resolve(app, id);
            var skin = VehicleAppearance.ForGrid(app, vehicle, id, 0, 0, 12, "monza", false);
            probe.BuildVehicle(vehicle, skin, false, showroom: true);
            Verify(probe.ImportedPath == skin.AssetPath![..^4] + suffix, $"Modelo específico de {id}");
            Verify((probe.Tires == null) == vehicle.FrontWheelDrive, $"Banda de rodagem de {id}");
        }

        for (int year = 2014; year <= 2017; year++)
        {
            var season = app.Repository.GetSeason(year);
            var spec = app.Repository.BuildAnnualProportionalCarConfig(year, season.Constructors[0].ConstructorId);
            probe.BuildVehicle(spec, VehicleAppearance.ForGrid(app, spec, "formula", 0, 0, 12, "monza", false),
                false, showroom: true);
            Verify(probe.ImportedPath == $"assets/models_3d/f1/eras/era_09_2014_2017{suffix}", $"Base híbrida de {year}");
            var left = GlbAssetVehicleLoader.FindPart(probe, "wheel_fl")!;
            var rear = GlbAssetVehicleLoader.FindPart(probe, "wheel_rl")!;
            var bounds = DynamicTires.WheelBounds(left)!.Value;
            float width = 2 * MathF.Abs(left.GlobalPosition.X) + bounds.Size.X * left.Scale.X;
            Verify(MathF.Abs(width - (year == 2017 ? 2f : 1.8f)) < 0.005f &&
                MathF.Abs(rear.GlobalPosition.Z - left.GlobalPosition.Z - spec.WheelbaseM) < 0.005f,
                $"Largura e entre-eixos de {year}");
            if (year == 2017)
                Verify(MathF.Abs(bounds.Size.X * left.Scale.X - 0.305f) < 0.001f &&
                       MathF.Abs(DynamicTires.WheelBounds(rear)!.Value.Size.X * rear.Scale.X - 0.405f) < 0.001f,
                       "Pneus largos de 2017");
        }
        GD.Print($"[Visual] 30 GLBs embutidos ({(mobile ? "Mobile" : "LOD0")}), grid, prêmio, coleção e proporções de 2014–2017 OK");
    }

    private void CheckAssetLoading()
    {
        var app = GameAppState.Current;
        var team = app.Repository.GetSeason(2026).Constructors[0];
        string uid = "qa_" + Guid.NewGuid().ToString("N");
        // An isolated namespace excludes all F1 gates and era bases from this fixture.
        string path = $"assets/models_3d/qa/{uid}.glb";
        string file = ProjectSettings.GlobalizePath("user://" + path);
        string zip = ProjectSettings.GlobalizePath($"user://{uid}.zip");
        var probe = new ProceduralCarNode3D();
        _world3DRoot.AddChild(probe);
        try
        {
            CheckBundledModels(app, probe);
            var stock = VehicleAppearance.ForGrid(app, CurrentEraDto, "formula", 0, 0, 12, "monza", false);
            Verify(stock.AssetPath!.Contains(team.ConstructorId + "_" + team.ChassisCode + "_"), "Caminho do chassi");
            var skin = stock with { AssetPath = path };
            probe.BuildVehicle(CurrentEraDto, skin, false);
            Verify(!probe.Imported && probe.Tires != null, "Fallback quando ausente");
            GlbTestFixture.Write(file, missingWheel: true);
            probe.BuildVehicle(CurrentEraDto, skin, false);
            Verify(!probe.Imported, "Fallback de GLB incompleto");
            GlbTestFixture.Write(file);
            using (var archive = new ZipArchive(System.IO.File.Create(zip), ZipArchiveMode.Create))
            {
                using (var stream = archive.CreateEntry("albedo.png").Open())
                using (var image = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8))
                {
                    image.Fill(Colors.DarkRed);
                    stream.Write(image.SavePngToBuffer());
                }
                using var manifest = archive.CreateEntry(ModManagerService.ManifestFileName).Open();
                JsonSerializer.Serialize(manifest, new OneClickModManifestDto
                {
                    ModId = uid, ModName = "Visual QA", SeasonScope = [2026],
                    TeamOverrides = [new ModTeamIdentityOverrideDto
                    {
                        SeasonYear = 2026, TargetConstructorId = team.ConstructorId, AlbedoLiveryRelPath = "albedo.png",
                        PrimaryHex = 0xA03010, SecondaryHex = 0x2255BB, AccentHex = 0xEEA022
                    }],
                    DriverOverrides = [new ModDriverIdentityOverrideDto
                    {
                        SeasonYear = 2026, TargetDriverId = team.Drivers[0].DriverId, DriverNumber = 72
                    }]
                });
            }
            LocalModLibrary.Import(app.Mods, zip);
            var mod = VehicleAppearance.ForGrid(app, CurrentEraDto, "formula", 0, 0, team.Drivers[0].CarNumber, "monza", false);
            Verify(mod.Number == 72 && mod.Primary == 0xA03010 && mod.Secondary == 0x2255BB && mod.Accent == 0xEEA022, "Override ZIP");
            probe.BuildVehicle(CurrentEraDto, mod with { AssetPath = path }, false);
            Verify(probe.Imported && probe.Tires!.HasDecal, "Carregamento do GLB");
            StandardMaterial3D Paint(string name) =>
                (StandardMaterial3D)((MeshInstance3D)GlbAssetVehicleLoader.FindPart(probe, name)!).GetActiveMaterial(0);
            Verify(Paint("body").ClearcoatEnabled && Paint("body").AlbedoTexture != null &&
                Paint("wing_front").AlbedoTexture == Paint("body").AlbedoTexture &&
                Paint("wing_rear").AlbedoTexture == Paint("body").AlbedoTexture &&
                GlbAssetVehicleLoader.FindPart(probe, "DriverNumber") is Label3D { Text: "72" }, "Pintura, verniz e número do piloto");
            probe.BuildVehicle(CurrentEraDto, mod with { AssetPath = path, AlbedoPath = null }, false);
            Verify(Paint("body").AlbedoColor.IsEqualApprox(ProceduralCarNode3D.ColorFromRgbHex(mod.Primary)) &&
                Paint("wing_front").AlbedoColor.IsEqualApprox(ProceduralCarNode3D.ColorFromRgbHex(mod.Secondary)) &&
                Paint("wing_rear").AlbedoColor.IsEqualApprox(ProceduralCarNode3D.ColorFromRgbHex(mod.Accent)),
                "Três cores sem sobreposição UV");
            var hit = PlayerVehicle;
            hit.Damage.WheelDetachedMask = 2;
            probe.SyncInterpolatedPose(in hit, 1);
            Verify(!GlbAssetVehicleLoader.FindPart(probe, "wheel_fr")!.IsVisibleInTree() &&
                GlbAssetVehicleLoader.FindPart(probe, "wheel_rr")!.IsVisibleInTree(), "Danos em GLB");
            LocalModLibrary.SetEnabled(app.Mods, uid, false);
            Verify(app.Mods.ResolveSeasonTeamOverlay(2026, team).PrimaryLiveryHex == stock.Primary, "Restauração da pintura");
            GD.Print("[Visual] GLB paginado válido, ausente e incompleto, rodas aninhadas, mod ZIP, albedo, 3 cores e número OK");
        }
        finally
        {
            probe.QueueFree();
            LocalModLibrary.Remove(app.Mods, uid);
            System.IO.File.Delete(file);
            System.IO.File.Delete(zip);
        }
    }

    private async Task CaptureVisuals()
    {
        var player = _carNodes3D[0];
        for (int i = 1; i < _carNodes3D.Count; i++) _carNodes3D[i].Hide();
        _camera3D.Current = true;
        _camera3D.Fov = 35;
        async Task Capture(string name, Vector3 from, Vector3 target)
        {
            _camera3D.GlobalPosition = player.ToGlobal(from);
            _camera3D.LookAt(player.ToGlobal(target));
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = WorldSubViewport3D.GetTexture().GetImage();
            Verify(image.SavePng($"user://{name}.png") == Error.Ok, name);
        }
        var car = PlayerVehicle;
        float z = -(1 - CurrentEraDto.FrontWeightDistribution) * CurrentEraDto.WheelbaseM;
        var axle = new Vector3(-CurrentEraDto.FrontTrackM * 0.5f, 0.06f, z);
        var eye = axle + new Vector3(-1.27f, 0.48f, -0.92f);
        player.SetCompound(TireCompoundType.Medium, TireSupplierType.Pirelli);
        await Capture("01-slick", eye, axle);
        player.SetCompound(TireCompoundType.GroovedHard, TireSupplierType.Bridgestone);
        await Capture("02-sulcos", eye, axle);
        player.SetCompound(TireCompoundType.ExtremeWet, TireSupplierType.Michelin);
        await Capture("03-chuva", eye, axle);
        var from = new Vector3(-4.9f, 1.85f, -3.6f);
        player.SetCompound(TireCompoundType.Medium, TireSupplierType.Pirelli);
        await Capture("04-seca", from, Vector3.Zero);
        var rain = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        _trackBuilder3D.UploadWeatherLutTexture(in rain);
        car.Setup.Compound = TireCompoundType.ExtremeWet;
        player.SyncInterpolatedPose(in car, 1);
        await Capture("05-molhada", from, Vector3.Zero);
        car.Damage.FrontWingDetached = true;
        car.Damage.WheelDetachedMask = 2;
        car.Damage.LastImpactLocalDir = new Vec3(-0.35f, 0.1f, 1);
        car.Damage.LastImpactImpulseNs = 12600;
        car.Components.ActiveFailureFlags = MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.BrakeFailure;
        car.Components.BrakeFailureMask = 1;
        for (int i = 0; i < 50; i++)
        {
            if (i == 44) car.Damage.DebrisBurstCounter++;
            player.SyncInterpolatedPose(in car, 1, 1f / 60);
        }
        await Capture("06-impacto", from, Vector3.Zero);
    }
}
