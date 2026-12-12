using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace F1SimCore.Physics.Ghost;

public enum ControlInputTag : byte
{
    MobileCasual2Buttons = 0,
    MobileVirtualWheel = 1,
    MobileGyroscope = 2,
    GamepadBluetoothOrUsb = 3,
    PcKeyboard = 4,
    PcForceFeedbackWheel = 5
}

[Flags]
public enum ActiveAssistFlags : byte
{
    None = 0,
    TractionControlLow = 1 << 0,
    TractionControlHigh = 1 << 1,
    AntiLockBrakes = 1 << 2,
    AutoGearbox = 1 << 3,
    AutoErsAndActiveAero = 1 << 4,
    PredictiveTouchCounterSteer = 1 << 5
}

/// <summary>
/// Exact 12-Byte Zero-Allocation Telemetry &amp; Replay Sample.
/// 648,000 ticks (90 minutes @ 120 Hz = 100% Grand Prix distance) = 7,776,000 bytes (7.78 MB fixed)!
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ReplayTickSample12B
{
    public short SteerQuantized;       // 2B: [-32767..32767] -> [-1..+1]
    public byte ThrottleQuantized;     // 1B: [0..255] -> [0..1]
    public byte BrakeQuantized;        // 1B: [0..255] -> [0..1]
    public byte ClutchAndGearPacked;   // 1B: hi4 = clutch(0..15), lo4 = (gear + 2)
    public byte FlagsPacked;           // 1B: DRS/ModeX, KERS/MOM, PitLim, Porpoising
    public ushort SpeedDeciKph;        // 2B: speed * 10 (0.1 km/h resolution)
    public float SplineDistanceM;      // 4B: metric spline position
}

/// <summary>
/// Pre-allocated Static Ring Buffer sized for 100% F1 Race Distance (90 min @ 120 Hz = 648,000 ticks = 7.78 MB).
/// Records every tick in O(1) with 0 bytes allocated on the managed Heap!
/// </summary>
public struct StaticReplayRingBuffer
{
    public const int FullRace90MinTicks120Hz = 648_000; // 90 * 60 * 120 = 648,000 ticks (~7.78 MB)

    private ReplayTickSample12B[] _ring;
    public int Capacity;
    public int WriteIndex;
    public int Count;

    public static StaticReplayRingBuffer AllocateFullRace() => Allocate(FullRace90MinTicks120Hz);

    public static StaticReplayRingBuffer Allocate(int capacityTicks)
    {
        int cap = System.Math.Max(120, capacityTicks);
        return new StaticReplayRingBuffer
        {
            _ring = new ReplayTickSample12B[cap],
            Capacity = cap,
            WriteIndex = 0,
            Count = 0
        };
    }

    public readonly long AllocatedFixedBytes => (long)Capacity * 12L;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PushZeroAlloc(in ReplayTickSample12B sample)
    {
        if (_ring == null || Capacity <= 0) return;
        _ring[WriteIndex] = sample;
        WriteIndex++;
        if (WriteIndex >= Capacity) WriteIndex = 0;
        if (Count < Capacity) Count++;
    }

    public readonly ReplayTickSample12B ReadChronological(int indexFromOldest)
    {
        if (Count == 0 || _ring == null) return default;
        int start = Count < Capacity ? 0 : WriteIndex;
        int idx = (start + indexFromOldest) % Capacity;
        return _ring[idx];
    }
}

/// <summary>
/// Compact 6-Byte Quantized Deterministic Input Frame for .f1ghost sharing (&lt; 70 KB per 90s lap!).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct GhostQuantizedInput6B
{
    public short SteerQ;     // [-32767..32767]
    public byte ThrottleQ;   // [0..255]
    public byte BrakeQ;      // [0..255]
    public byte ClutchQ;     // [0..255]
    public byte ActionBits;  // bit0=UpShift, bit1=DownShift, bit2=AeroOpen, bit3=OvertakeMom, bit4=PitLimiter
}

/// <summary>
/// Deterministic Cross-Platform (x64 &lt;-&gt; ARM64) .f1ghost Serializer with SHA-256 Anti-Cheat Header.
/// </summary>
public sealed class GhostLapContainer
{
    public const uint MagicHeader = 0x48473146; // "F1GH"
    public const ushort FormatVersion = 2;

    public string EraId { get; init; } = string.Empty;
    public string TrackId { get; init; } = string.Empty;
    public string DriverTag { get; init; } = "Piloto";
    public uint LapTimeMilliseconds { get; init; }
    public bool IsOfficialStockPhysics { get; init; } = true;
    public ControlInputTag ControlScheme { get; init; }
    public ActiveAssistFlags AssistFlags { get; init; }
    public byte[] EraPhysicsSha256 { get; init; } = new byte[32];
    public GhostQuantizedInput6B[] TickInputs120Hz { get; init; } = Array.Empty<GhostQuantizedInput6B>();

    public byte[] SerializeToBytes()
    {
        using var ms = new MemoryStream(128 + TickInputs120Hz.Length * 6);
        using var bw = new BinaryWriter(ms);
        bw.Write(MagicHeader);
        bw.Write(FormatVersion);
        bw.Write(EraId);
        bw.Write(TrackId);
        bw.Write(DriverTag);
        bw.Write(LapTimeMilliseconds);
        bw.Write(IsOfficialStockPhysics);
        bw.Write((byte)ControlScheme);
        bw.Write((byte)AssistFlags);

        byte[] hash = EraPhysicsSha256.Length == 32 ? EraPhysicsSha256 : new byte[32];
        bw.Write(hash);

        bw.Write(TickInputs120Hz.Length);
        for (int i = 0; i < TickInputs120Hz.Length; i++)
        {
            ref readonly GhostQuantizedInput6B f = ref TickInputs120Hz[i];
            bw.Write(f.SteerQ);
            bw.Write(f.ThrottleQ);
            bw.Write(f.BrakeQ);
            bw.Write(f.ClutchQ);
            bw.Write(f.ActionBits);
        }
        return ms.ToArray();
    }

    public static GhostLapContainer DeserializeFromBytes(byte[] data)
    {
        using var ms = new MemoryStream(data, writable: false);
        using var br = new BinaryReader(ms);
        uint magic = br.ReadUInt32();
        if (magic != MagicHeader)
            throw new InvalidDataException("Invalid .f1ghost magic header.");

        ushort ver = br.ReadUInt16();
        if (ver != FormatVersion)
            throw new InvalidDataException($"Unsupported .f1ghost format version {ver}.");

        string eraId = br.ReadString();
        string trackId = br.ReadString();
        string driver = br.ReadString();
        uint lapMs = br.ReadUInt32();
        bool isStock = br.ReadBoolean();
        var ctrl = (ControlInputTag)br.ReadByte();
        var assists = (ActiveAssistFlags)br.ReadByte();
        byte[] sha = br.ReadBytes(32);
        int count = br.ReadInt32();
        if (count < 0 || count > 200_000)
            throw new InvalidDataException("Invalid tick count in .f1ghost.");

        var frames = new GhostQuantizedInput6B[count];
        for (int i = 0; i < count; i++)
        {
            frames[i] = new GhostQuantizedInput6B
            {
                SteerQ = br.ReadInt16(),
                ThrottleQ = br.ReadByte(),
                BrakeQ = br.ReadByte(),
                ClutchQ = br.ReadByte(),
                ActionBits = br.ReadByte()
            };
        }

        return new GhostLapContainer
        {
            EraId = eraId,
            TrackId = trackId,
            DriverTag = driver,
            LapTimeMilliseconds = lapMs,
            IsOfficialStockPhysics = isStock,
            ControlScheme = ctrl,
            AssistFlags = assists,
            EraPhysicsSha256 = sha,
            TickInputs120Hz = frames
        };
    }

    /// <summary>
    /// Verifies anti-cheat integrity against the active EraPhysicsConfig SHA-256 hash.
    /// </summary>
    public bool VerifyStockIntegrity(ReadOnlySpan<byte> expectedEraSha256)
    {
        if (!IsOfficialStockPhysics || EraPhysicsSha256.Length != 32 || expectedEraSha256.Length != 32)
            return false;
        return expectedEraSha256.SequenceEqual(EraPhysicsSha256);
    }
}
