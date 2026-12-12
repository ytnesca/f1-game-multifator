using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using F1SimCore.Physics.Physics;

namespace F1SimCore.Physics.Telemetry;

/// <summary>
/// Non-Blocking SimHub-Compatible Binary UDP Telemetry Publisher (Sprint 4 Contract &amp; Functional Exporter).
/// Reuses a single fixed 96-byte packet buffer so streaming telemetry allocates 0 bytes per frame!
/// </summary>
public sealed class SimHubUdpTelemetryPublisher : IDisposable
{
    private readonly UdpClient _udp;
    private readonly IPEndPoint _targetEndpoint;
    private readonly byte[] _packetBuffer = new byte[96];

    public SimHubUdpTelemetryPublisher(string host = "127.0.0.1", int port = 20777)
    {
        _udp = new UdpClient();
        _udp.Client.Blocking = false;
        _targetEndpoint = new IPEndPoint(IPAddress.Parse(host), port);
    }

    public void PublishFrame(in VehiclePhysicsState car, float sessionTimeSec)
    {
        Span<byte> buf = _packetBuffer;
        BinaryPrimitives.WriteUInt32LittleEndian(buf[0..4], 0x36323146); // "F126" Header
        BinaryPrimitives.WriteSingleLittleEndian(buf[4..8], sessionTimeSec);
        BinaryPrimitives.WriteSingleLittleEndian(buf[8..12], car.SpeedKph);
        BinaryPrimitives.WriteSingleLittleEndian(buf[12..16], car.Powertrain.EngineRpm);
        BinaryPrimitives.WriteInt32LittleEndian(buf[16..20], car.Powertrain.CurrentGear);
        BinaryPrimitives.WriteSingleLittleEndian(buf[20..24], car.LongitudinalG);
        BinaryPrimitives.WriteSingleLittleEndian(buf[24..28], car.LateralG);
        BinaryPrimitives.WriteSingleLittleEndian(buf[28..32], car.LastSuspension.FrontRideHeightM * 1000f);
        BinaryPrimitives.WriteSingleLittleEndian(buf[32..36], car.LastSuspension.RearRideHeightM * 1000f);
        BinaryPrimitives.WriteSingleLittleEndian(buf[36..40], car.LastAero.TotalDownforceN);
        BinaryPrimitives.WriteSingleLittleEndian(buf[40..44], car.LastAero.DragForceN);
        BinaryPrimitives.WriteSingleLittleEndian(buf[44..48], car.Powertrain.BatteryEnergyKj);
        BinaryPrimitives.WriteSingleLittleEndian(buf[48..52], car.Powertrain.ElectricPowerKw);

        ReadOnlySpan<WheelCornerStruct> ws = car.Wheels;
        for (int i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(buf.Slice(52 + i * 4, 4), ws[i].SurfaceTempC);
            BinaryPrimitives.WriteSingleLittleEndian(buf.Slice(68 + i * 4, 4), ws[i].BrakeTempC);
        }
        BinaryPrimitives.WriteSingleLittleEndian(buf[84..88], car.LastFfb.ColumnTorqueMinus1To1);
        BinaryPrimitives.WriteSingleLittleEndian(buf[88..92], car.CurrentLapTimeSec);
        BinaryPrimitives.WriteInt32LittleEndian(buf[92..96], car.Porpoising.IsPorpoisingActive ? 1 : 0);

        try
        {
            _udp.Send(_packetBuffer, _packetBuffer.Length, _targetEndpoint);
        }
        catch (SocketException)
        {
            // Non-blocking UDP drop if local SimHub listener is closed
        }
    }

    public void Dispose() => _udp.Dispose();
}

/// <summary>
/// Exports recorded deterministic RingBuffer or live lap telemetry to standard engineering CSV.
/// </summary>
public static class CsvTelemetryExporter
{
    public static void ExportRingBufferToCsv(in Ghost.StaticReplayRingBuffer ring, string filePath)
    {
        using var sw = new StreamWriter(filePath);
        sw.WriteLine("Tick120Hz,TimeSec,SplineDistM,SpeedKph,SteerNorm,Throttle01,Brake01,Gear,AeroLowDrag,BoostOrMom,Porpoising");
        int count = ring.Count;
        for (int i = 0; i < count; i++)
        {
            var s = ring.ReadChronological(i);
            float t = i / 120.0f;
            float spd = s.SpeedDeciKph * 0.1f;
            float steer = s.SteerQuantized / 32767.0f;
            float thr = s.ThrottleQuantized / 255.0f;
            float brk = s.BrakeQuantized / 255.0f;
            int gear = (s.ClutchAndGearPacked & 0x0F) - 2;
            int aero = (s.FlagsPacked & 1) != 0 ? 1 : 0;
            int mom = (s.FlagsPacked & 2) != 0 ? 1 : 0;
            int porp = (s.FlagsPacked & 8) != 0 ? 1 : 0;

            sw.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{i},{t:F4},{s.SplineDistanceM:F2},{spd:F1},{steer:F4},{thr:F3},{brk:F3},{gear},{aero},{mom},{porp}"));
        }
    }
}
