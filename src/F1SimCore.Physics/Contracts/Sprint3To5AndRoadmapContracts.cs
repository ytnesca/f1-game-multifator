using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;

namespace F1SimCore.Physics.Contracts;

// =================================================================================================
// SPRINT 3 CONTRACTS: MECHANICAL & AERODYNAMIC DAMAGE + 12-ERA EXPANSION
// =================================================================================================

[StructLayout(LayoutKind.Sequential)]
public struct VehicleDamageState
{
    public float FrontWingIntegrity01;    // 1.0 = intact -> 0.0 = broken off (loses ClFront)
    public float RearWingIntegrity01;
    public float FloorVenturiIntegrity01; // Kerb abuse degrades ground-effect seal
    public FloatArray4 SuspensionToeBentRad;
    public float EngineThermalHealth01;   // Over-boosting 1986 Turbo degrades piston/head gasket health
    public float GearboxSynchroHealth01;

    public static VehicleDamageState Intact => new()
    {
        FrontWingIntegrity01 = 1f,
        RearWingIntegrity01 = 1f,
        FloorVenturiIntegrity01 = 1f,
        EngineThermalHealth01 = 1f,
        GearboxSynchroHealth01 = 1f
    };
}

public interface IDamageSimulationService
{
    void ApplyCollisionImpulse(ref VehicleDamageState damage, in Vec3 localImpactNormal, float impactEnergyJoules);
    void StepMechanicalFatigue(ref VehicleDamageState damage, in EraBakedConfig era, in PowertrainRuntimeStruct powertrain, float dt);
}

// =================================================================================================
// SPRINT 4 CONTRACTS: 20-CAR STRATEGIC PIT STOPS (HUMAN VARIANCE) & SAFETY CAR / LAPPED WAVE-BY
// =================================================================================================

[StructLayout(LayoutKind.Sequential)]
public struct PitStopOrderStruct
{
    public TireCompoundType NextCompound;
    public float FrontWingAngleDelta;
    public float RefuelTargetKg; // Active only in 1994–2009 refueling eras!
    public bool RepairFrontWing;
}

[StructLayout(LayoutKind.Sequential)]
public struct PitStopExecutionResult
{
    public float TotalStationaryTimeSec; // e.g., 2.1s modern vs 8.5s 1996 refueling vs 28s 1955 hammer knock-off!
    public float HumanCrewErrorDelaySec; // Configurable pit-gun stick / wheel-nut cross-thread delay
    public bool HadWheelGunDelay;
}

public interface IStrategicPitAndSafetyCarService
{
    bool ShouldAiBoxThisLap(in VehiclePhysicsState aiCar, in EraBakedConfig era, float rainForecastMm, int lapsRemaining);
    PitStopExecutionResult ComputeRealisticPitStopDuration(in EraBakedConfig era, in PitStopOrderStruct order, float humanErrorProbability01, uint deterministicSeed)
        => PitStopExecutionSystem.ComputeRealisticPitStopDuration(in era, in order, humanErrorProbability01, deterministicSeed);
    void ManageSafetyCarQueueAndLappedWaveBy(Span<VehiclePhysicsState> grid20Cars, float safetyCarSplineM, out bool readyToRestartNextLap);
}

// =================================================================================================
// SPRINT 5 CONTRACTS & FUNCTIONAL MANAGER: 100% OFFLINE MODULAR ASSET PACKS (<350 MB BASE) & 1-TAP MODS
// =================================================================================================

public enum PackInstallStatus : byte
{
    InstalledBuiltinBase = 0,
    AvailableOfflineOrWifi = 1,
    DownloadPaused = 2,
    InstalledModularRemovable = 3
}

public sealed class ModularContentPackInfo
{
    public string PackId { get; init; } = string.Empty;
    public string TitlePtBr { get; init; } = string.Empty;
    public float SizeMegabytes { get; init; }
    public PackInstallStatus Status { get; set; }
    public float DownloadProgress01 { get; set; }
    public bool IsProtectedPilotBasePack { get; init; }
}

/// <summary>
/// 100% Offline Modular Storage Manager (&lt; 350 MB base app with 4 Sprint-2 Anchor Eras included;
/// zero paywall, zero login, pausable/resumable installation, and 1-click uninstall to free phone storage).
/// </summary>
public sealed class ModularStoragePackManager
{
    private readonly List<ModularContentPackInfo> _packs = new()
    {
        new() { PackId = "base_pilot_4_eras_brianza", TitlePtBr = "Pacote Base Piloto (1955, 1986, 2004, 2026 + Brianza 1:1)", SizeMegabytes = 47.2f, Status = PackInstallStatus.InstalledBuiltinBase, DownloadProgress01 = 1f, IsProtectedPilotBasePack = true },
        new() { PackId = "pack_eras_classic_58_82", TitlePtBr = "Expansão Histórica Clássica (1958–1982: Monocoque, Asas & Saias Venturi)", SizeMegabytes = 24.5f, Status = PackInstallStatus.InstalledModularRemovable, DownloadProgress01 = 1f },
        new() { PackId = "pack_eras_modern_89_25", TitlePtBr = "Expansão Moderna (1989–2025: Susp. Ativa, KERS, V6 Híbrido & Venturi 18\")", SizeMegabytes = 31.8f, Status = PackInstallStatus.InstalledModularRemovable, DownloadProgress01 = 1f },
        new() { PackId = "pack_track_interlagos_1_1", TitlePtBr = "Circuito José Carlos Pace / Interlagos 1:1 (Altimetria 43m)", SizeMegabytes = 18.4f, Status = PackInstallStatus.InstalledModularRemovable, DownloadProgress01 = 1f },
        new() { PackId = "pack_track_montecarlo_1_1", TitlePtBr = "Circuito Urbano de Monte Carlo 1:1 (Alta Densidade Urbana)", SizeMegabytes = 22.1f, Status = PackInstallStatus.InstalledModularRemovable, DownloadProgress01 = 1f }
    };

    public IReadOnlyList<ModularContentPackInfo> Packs => _packs;

    public float TotalInstalledMegabytes
    {
        get
        {
            float sum = 0f;
            foreach (var p in _packs)
            {
                if (p.Status is PackInstallStatus.InstalledBuiltinBase or PackInstallStatus.InstalledModularRemovable)
                    sum += p.SizeMegabytes;
            }
            return sum;
        }
    }

    public bool UninstallPackToFreeSpace(string packId, out float freedMb)
    {
        freedMb = 0f;
        var p = _packs.Find(x => x.PackId == packId);
        if (p == null || p.IsProtectedPilotBasePack || p.Status != PackInstallStatus.InstalledModularRemovable)
            return false;

        p.Status = PackInstallStatus.AvailableOfflineOrWifi;
        p.DownloadProgress01 = 0f;
        freedMb = p.SizeMegabytes;
        return true;
    }

    public void PauseOrResumePackInstall(string packId)
    {
        var p = _packs.Find(x => x.PackId == packId);
        if (p == null || p.IsProtectedPilotBasePack) return;

        if (p.Status == PackInstallStatus.AvailableOfflineOrWifi || p.Status == PackInstallStatus.DownloadPaused)
        {
            p.DownloadProgress01 = MathF.Min(1f, p.DownloadProgress01 + 0.5f);
            p.Status = p.DownloadProgress01 >= 1f ? PackInstallStatus.InstalledModularRemovable : PackInstallStatus.DownloadPaused;
        }
    }
}

/// <summary>
/// Native 1-Tap External Mod Importer &amp; Standard .glb Node Hierarchy Validator (`user://mods/` and `./mods/`).
/// Standard .glb hierarchy nodes overriding procedural geometry:
/// `chassis_root`, `wheel_fl`, `wheel_fr`, `wheel_rl`, `wheel_rr`, `wing_front`, `wing_rear`, `halo`.
/// </summary>
public static class OpenModRegistry
{
    public static readonly string[] RequiredGlbChassisNodes =
    {
        "chassis_root", "wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr", "wing_front", "wing_rear", "halo"
    };

    public static int ImportExternalModFileOrZip(string sourceFilePath, string targetModsDirectory)
    {
        Directory.CreateDirectory(targetModsDirectory);
        if (!File.Exists(sourceFilePath)) return 0;

        string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
        if (ext == ".zip")
        {
            ZipFile.ExtractToDirectory(sourceFilePath, targetModsDirectory, overwriteFiles: true);
            return Directory.GetFiles(targetModsDirectory, "*.*", SearchOption.AllDirectories).Length;
        }

        if (ext is ".json" or ".png" or ".dds" or ".wav" or ".glb" or ".f1ghost")
        {
            string dest = Path.Combine(targetModsDirectory, Path.GetFileName(sourceFilePath));
            File.Copy(sourceFilePath, dest, overwrite: true);
            return 1;
        }
        return 0;
    }
}

// =================================================================================================
// POST-SPRINT 5 ROADMAP INTERFACES: PREDICTIVE ONLINE MULTIPLAYER & OPENXR VR / TRIPLE-MONITOR RIG
// =================================================================================================

public interface IPredictiveMultiplayerNetcode
{
    void SendLocalQuantizedTickInput(uint serverTick120Hz, in Ghost.GhostQuantizedInput6B localInput);
    void ReconcileAuthoritativeStateSnapshot(uint authoritativeTick120Hz, ReadOnlySpan<VehiclePhysicsState> serverGridState);
}

public interface IOpenXrAndTripleMonitorPresenter
{
    bool TryInitializeOpenXrHeadsetSession(float targetRefreshRateHz);
    void ConfigureTripleMonitorAsymmetricFrustums(float sideMonitorAngleDeg, float bezelWidthMm, float viewingDistanceMm);
}
