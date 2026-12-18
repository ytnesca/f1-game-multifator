using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Streaming;

namespace F1Sim.NetworkReady;

public enum OnlineLobbyVehicleClass : byte
{
    HistoricalOrModernF1Grid = 0,
    CareerCollectionVehicles = 1
}

/// <summary>
/// Deterministic 12-byte wire packet for 20-player cross-platform (Mobile + PC) 120 Hz simulation input.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct NetworkInputPacket
{
    public const int WireSizeBytes = 12;

    public uint Tick120Hz { get; init; }
    public byte PlayerSlot { get; init; }
    public short SteerNormalizedQ15 { get; init; }
    public byte ThrottleQ8 { get; init; }
    public byte BrakeQ8 { get; init; }
    public byte ClutchQ8 { get; init; }
    public sbyte RequestedGear { get; init; }
    public byte SystemsFlags { get; init; } // bit0=DRS/ModeX, bit1=ERS/KERS Override, bit2=PitLimiter

    public static NetworkInputPacket FromDriverCommand(uint tick120Hz, byte slot, in DriverCommandStruct cmd, sbyte requestedGear = 0)
    {
        if (slot >= SessionLobbyService.MaxSimultaneousPlayers)
            throw new ArgumentOutOfRangeException(nameof(slot));

        byte flags = 0;
        if (cmd.AeroLowDragRequested) flags |= 1 << 0;
        if (cmd.OvertakeOrKersHeld) flags |= 1 << 1;
        if (cmd.PitLimiterActive) flags |= 1 << 2;
        if (cmd.UpshiftEdge) flags |= 1 << 3;
        if (cmd.DownshiftEdge) flags |= 1 << 4;

        return new NetworkInputPacket
        {
            Tick120Hz = tick120Hz,
            PlayerSlot = slot,
            SteerNormalizedQ15 = (short)Math.Clamp((int)MathF.Round(cmd.SteerMinus1To1 * 32767f), -32767, 32767),
            ThrottleQ8 = (byte)Math.Clamp((int)MathF.Round(cmd.Throttle01 * 255f), 0, 255),
            BrakeQ8 = (byte)Math.Clamp((int)MathF.Round(cmd.Brake01 * 255f), 0, 255),
            ClutchQ8 = (byte)Math.Clamp((int)MathF.Round(cmd.ManualClutchDisengage01 * 255f), 0, 255),
            RequestedGear = requestedGear,
            SystemsFlags = flags
        };
    }

    public void WriteToWire(Span<byte> destination)
    {
        if (destination.Length < WireSizeBytes)
            throw new ArgumentException("Buffer insuficiente para NetworkInputPacket (12 bytes).", nameof(destination));

        BinaryPrimitives.WriteUInt32LittleEndian(destination[0..4], Tick120Hz);
        destination[4] = PlayerSlot;
        BinaryPrimitives.WriteInt16LittleEndian(destination[5..7], SteerNormalizedQ15);
        destination[7] = ThrottleQ8;
        destination[8] = BrakeQ8;
        destination[9] = ClutchQ8;
        destination[10] = unchecked((byte)RequestedGear);
        destination[11] = SystemsFlags;
    }

    public static NetworkInputPacket ReadFromWire(ReadOnlySpan<byte> source)
    {
        if (source.Length < WireSizeBytes)
            throw new ArgumentException("Buffer insuficiente para leitura de NetworkInputPacket.", nameof(source));

        return new NetworkInputPacket
        {
            Tick120Hz = BinaryPrimitives.ReadUInt32LittleEndian(source[0..4]),
            PlayerSlot = source[4],
            SteerNormalizedQ15 = BinaryPrimitives.ReadInt16LittleEndian(source[5..7]),
            ThrottleQ8 = source[7],
            BrakeQ8 = source[8],
            ClutchQ8 = source[9],
            RequestedGear = unchecked((sbyte)source[10]),
            SystemsFlags = source[11]
        };
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct ReplicatedVehiclePose
{
    public byte PlayerSlot { get; init; }
    public Vec3 PositionWorld { get; init; }
    public Quat OrientationWorld { get; init; }
    public Vec3 LinearVelocityWorld { get; init; }
    public float SplineDistanceMeters { get; init; }
    public float EngineRpm { get; init; }
    public sbyte Gear { get; init; }
    public float CollisionDamage01 { get; init; }
    /// <summary>bit 0 = FrontWingDetached, bit 1 = RearWingDetached, bits 2..5 = WheelDetachedMask (FL, FR, RL, RR).</summary>
    public byte BrokenPartsFlags { get; init; }
    public uint ActiveFailureFlags { get; init; }
    /// <summary>0 = active, 1 = retired DNF.</summary>
    public byte IsRetiredDnf { get; init; }
    public int DebrisBurstCounter { get; init; }
    /// <summary>Cast from <see cref="PitStopPhase"/>.</summary>
    public byte PitStopPhase { get; init; }
    /// <summary>Cast from <see cref="TireCompoundType"/>.</summary>
    public byte ActiveTireCompound { get; init; }
    /// <summary>Saturated completed pit stop count in 0..255.</summary>
    public byte PitStopsCompleted { get; init; }
    /// <summary>Cast from <see cref="TireSupplierType"/> (0=Generic, 1=Pirelli..9=Avon) so remote clients render each opponent's authentic sidewall brand.</summary>
    public byte TireSupplier { get; init; }
}

/// <summary>
/// Deterministic authoritative snapshot of up to 20 simultaneous players for rollback/reconciliation netcode.
/// </summary>
public sealed class RaceStateSnapshot
{
    public required uint AuthoritativeTick120Hz { get; init; }
    public required int SeasonYear { get; init; }
    public required string CircuitId { get; init; }
    public required ReplicatedVehiclePose[] Vehicles { get; init; }

    public static RaceStateSnapshot CaptureDeterministic(
        uint tick120Hz,
        int seasonYear,
        string circuitId,
        ReadOnlySpan<VehiclePhysicsState> grid) =>
        CaptureDeterministic(tick120Hz, seasonYear, circuitId, grid, ReadOnlySpan<TireSupplierType>.Empty);

    /// <summary>
    /// Captures a deterministic snapshot while stamping each car's <see cref="ReplicatedVehiclePose.TireSupplier"/>
    /// directly from its corresponding baked <see cref="EraBakedConfig.TireSupplier"/> (per-slot array, single shared era,
    /// or indexed via <see cref="VehiclePhysicsState.EraIndex"/>).
    /// </summary>
    public static RaceStateSnapshot CaptureDeterministic(
        uint tick120Hz,
        int seasonYear,
        string circuitId,
        ReadOnlySpan<VehiclePhysicsState> grid,
        ReadOnlySpan<EraBakedConfig> vehicleEras)
    {
        int count = Math.Min(grid.Length, SessionLobbyService.MaxSimultaneousPlayers);
        Span<TireSupplierType> suppliers = stackalloc TireSupplierType[count];
        for (int i = 0; i < count; i++)
        {
            if (i < vehicleEras.Length)
                suppliers[i] = vehicleEras[i].TireSupplier;
            else if (vehicleEras.Length == 1)
                suppliers[i] = vehicleEras[0].TireSupplier;
            else if (grid[i].EraIndex >= 0 && grid[i].EraIndex < vehicleEras.Length)
                suppliers[i] = vehicleEras[grid[i].EraIndex].TireSupplier;
            else
                suppliers[i] = TireSupplierType.Generic;
        }

        return CaptureDeterministic(tick120Hz, seasonYear, circuitId, grid, (ReadOnlySpan<TireSupplierType>)suppliers);
    }

    /// <summary>
    /// Captures a deterministic snapshot while stamping each car's <see cref="ReplicatedVehiclePose.TireSupplier"/>
    /// from the session or lobby supplier selection array.
    /// </summary>
    public static RaceStateSnapshot CaptureDeterministic(
        uint tick120Hz,
        int seasonYear,
        string circuitId,
        ReadOnlySpan<VehiclePhysicsState> grid,
        ReadOnlySpan<TireSupplierType> sessionTireSuppliers)
    {
        int count = Math.Min(grid.Length, SessionLobbyService.MaxSimultaneousPlayers);
        var poses = new ReplicatedVehiclePose[count];
        for (int i = 0; i < count; i++)
        {
            ref readonly VehiclePhysicsState v = ref grid[i];
            byte brokenPartsFlags = (byte)(
                (v.Damage.FrontWingDetached ? 1 : 0) |
                (v.Damage.RearWingDetached ? (1 << 1) : 0) |
                ((v.Damage.WheelDetachedMask & 0x0F) << 2));

            TireSupplierType supplier = i < sessionTireSuppliers.Length
                ? sessionTireSuppliers[i]
                : (sessionTireSuppliers.Length == 1 ? sessionTireSuppliers[0] : TireSupplierType.Generic);

            poses[i] = new ReplicatedVehiclePose
            {
                PlayerSlot = (byte)i,
                PositionWorld = v.Position,
                OrientationWorld = v.Orientation,
                LinearVelocityWorld = v.LinearVelocityWorld,
                SplineDistanceMeters = v.SplineDistanceM,
                EngineRpm = v.Powertrain.EngineRpm,
                Gear = (sbyte)v.Powertrain.CurrentGear,
                CollisionDamage01 = v.CollisionDamage01,
                BrokenPartsFlags = brokenPartsFlags,
                ActiveFailureFlags = (uint)v.Components.ActiveFailureFlags,
                IsRetiredDnf = v.IsRetiredDnf ? (byte)1 : (byte)0,
                DebrisBurstCounter = v.Damage.DebrisBurstCounter,
                PitStopPhase = (byte)v.PitStop.Phase,
                ActiveTireCompound = (byte)v.Setup.Compound,
                PitStopsCompleted = (byte)Math.Clamp(v.PitStop.PitStopsCompleted, 0, byte.MaxValue),
                TireSupplier = (byte)TireSupplierSpec.Get(supplier).Id
            };
        }

        return new RaceStateSnapshot
        {
            AuthoritativeTick120Hz = tick120Hz,
            SeasonYear = seasonYear,
            CircuitId = circuitId,
            Vehicles = poses
        };
    }
}

public sealed record OnlineLobbyPlayerEntry(
    byte SlotIndex,
    string PlayerId,
    string DisplayName,
    bool IsMobileClient,
    string SelectedVehicleId,
    VehicleOrigin VerifiedVehicleOrigin,
    TireSupplierType SelectedTireSupplier = TireSupplierType.Generic);

/// <summary>
/// Multiplayer-Ready 20-Player Cross-Platform Lobby Coordinator (Mobile + PC Priority):
/// Enforces <see cref="CompetitionPolicy.CanEnterOnline"/> so <c>PremiumCurrency</c> vehicles are strictly
/// rejected at the host boundary while <c>CareerMoney</c> vehicles (e.g., Volkswagen Golf GTI) and official
/// F1 cars are admitted cleanly.
/// </summary>
public sealed class SessionLobbyService
{
    public const int MaxSimultaneousPlayers = 20;

    private readonly List<OnlineLobbyPlayerEntry> _players = new(MaxSimultaneousPlayers);

    public string LobbyId { get; }
    public int SeasonYear { get; }
    public string CircuitId { get; }
    public OnlineLobbyVehicleClass VehicleClass { get; }
    public IReadOnlyList<OnlineLobbyPlayerEntry> ConnectedPlayers => _players;

    public SessionLobbyService(
        string lobbyId,
        int seasonYear,
        string circuitId,
        OnlineLobbyVehicleClass vehicleClass)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lobbyId);
        ArgumentException.ThrowIfNullOrWhiteSpace(circuitId);
        LobbyId = lobbyId;
        SeasonYear = seasonYear;
        CircuitId = circuitId.Trim().ToLowerInvariant();
        VehicleClass = vehicleClass;
    }

    public bool TryAdmitPlayer(
        string playerId,
        string displayName,
        bool isMobileClient,
        string selectedVehicleId,
        VehicleOrigin hostVerifiedOrigin,
        bool isOfficialSeasonF1Car,
        out string rejectionReasonPtBr,
        TireSupplierType selectedTireSupplier = TireSupplierType.Generic)
    {
        if (_players.Count >= MaxSimultaneousPlayers)
        {
            rejectionReasonPtBr = $"Capacidade máxima de {MaxSimultaneousPlayers} jogadores simultâneos atingida.";
            return false;
        }

        // Strict Economy Isolation & Competitive Policy check (Codex CompetitionPolicy + economy_isolation_contract.json)
        if (hostVerifiedOrigin == VehicleOrigin.PremiumCurrency)
        {
            rejectionReasonPtBr = "BLOQUEADO: Veículos exclusivos de Moeda Premium são estritamente proibidos no Multiplayer Online.";
            return false;
        }

        if (VehicleClass == OnlineLobbyVehicleClass.CareerCollectionVehicles)
        {
            if (!CompetitionPolicy.CanEnterOnline(hostVerifiedOrigin))
            {
                rejectionReasonPtBr = "Veículo de coleção não elegível: apenas veículos adquiridos com CareerMoney (ex.: VW Golf GTI) entram no Multiplayer Online.";
                return false;
            }
        }
        else
        {
            if (!isOfficialSeasonF1Car)
            {
                rejectionReasonPtBr = "Este lobby é exclusivo para monopostos oficiais da temporada selecionada.";
                return false;
            }
        }

        var entry = new OnlineLobbyPlayerEntry(
            (byte)_players.Count,
            playerId,
            displayName,
            isMobileClient,
            selectedVehicleId,
            hostVerifiedOrigin,
            TireSupplierSpec.Get(selectedTireSupplier).Id);

        _players.Add(entry);
        rejectionReasonPtBr = string.Empty;
        return true;
    }

    /// <summary>
    /// Returns each admitted slot's verified <see cref="TireSupplierType"/> in slot order for snapshot replication.
    /// </summary>
    public TireSupplierType[] GetLobbyTireSuppliers()
    {
        var suppliers = new TireSupplierType[_players.Count];
        for (int i = 0; i < _players.Count; i++)
            suppliers[i] = _players[i].SelectedTireSupplier;
        return suppliers;
    }
}
