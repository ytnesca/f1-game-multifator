using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>
/// Reads indexed F1PK binary asset packs stored under res://bundles/ on demand,
/// keeping mobile .glb and catalog JSON payloads outside F1Sim.GodotClient.dll.
/// </summary>
internal static class F1AssetPackReader
{
    internal const string MobileVehiclesPack = "res://bundles/vehicles_mobile.f1pak";
    internal const string CatalogPack = "res://bundles/catalog.f1pak";

    private sealed record Entry(ulong Offset, uint Length);

    private static readonly object Sync = new();
    private static readonly Dictionary<string, Dictionary<string, Entry>?> Indices = new(StringComparer.Ordinal);

    private static Dictionary<string, Entry>? GetIndex(string packResPath)
    {
        lock (Sync)
        {
            if (Indices.TryGetValue(packResPath, out var cached)) return cached;
            var loaded = LoadIndex(packResPath);
            Indices[packResPath] = loaded;
            return loaded;
        }
    }

    private static Dictionary<string, Entry>? LoadIndex(string packResPath)
    {
        if (!FileAccess.FileExists(packResPath)) return null;
        using var file = FileAccess.Open(packResPath, FileAccess.ModeFlags.Read);
        if (file == null) return null;
        byte[] header = file.GetBuffer(8);
        if (header.Length < 8 || !header.AsSpan(0, 4).SequenceEqual("F1PK"u8)) return null;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4));
        var map = new Dictionary<string, Entry>((int)Math.Min(count, 4096), StringComparer.Ordinal);
        for (uint i = 0; i < count; i++)
        {
            byte[] lenBuf = file.GetBuffer(2);
            if (lenBuf.Length < 2) return null;
            ushort nameLen = BinaryPrimitives.ReadUInt16LittleEndian(lenBuf);
            byte[] nameBytes = file.GetBuffer(nameLen);
            if (nameBytes.Length < nameLen) return null;
            byte[] meta = file.GetBuffer(12);
            if (meta.Length < 12) return null;
            string name = Encoding.UTF8.GetString(nameBytes).Replace('\\', '/');
            ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(meta.AsSpan(0, 8));
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(meta.AsSpan(8, 4));
            map[name] = new Entry(offset, length);
        }
        return map;
    }

    internal static bool Contains(string packResPath, string logicalPath)
    {
        var index = GetIndex(packResPath);
        return index != null && index.ContainsKey(logicalPath.Replace('\\', '/'));
    }

    internal static byte[]? TryReadEntry(string packResPath, string logicalPath)
    {
        var index = GetIndex(packResPath);
        if (index == null || !index.TryGetValue(logicalPath.Replace('\\', '/'), out var entry)) return null;
        using var file = FileAccess.Open(packResPath, FileAccess.ModeFlags.Read);
        if (file == null) return null;
        file.Seek(entry.Offset);
        byte[] data = file.GetBuffer(entry.Length);
        return data.Length == entry.Length ? data : null;
    }

    internal static byte[]? TryReadWholePack(string packResPath)
    {
        if (!FileAccess.FileExists(packResPath)) return null;
        byte[] bytes = FileAccess.GetFileAsBytes(packResPath);
        return bytes.Length >= 8 && bytes.AsSpan(0, 4).SequenceEqual("F1PK"u8) ? bytes : null;
    }

    internal static IEnumerable<(string RelativePath, int Offset, int Length)> EnumerateFromBytes(byte[] packBytes)
    {
        if (packBytes.Length < 8 || !packBytes.AsSpan(0, 4).SequenceEqual("F1PK"u8)) yield break;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(packBytes.AsSpan(4, 4));
        int cursor = 8;
        for (uint i = 0; i < count; i++)
        {
            if (cursor + 2 > packBytes.Length) yield break;
            ushort nameLen = BinaryPrimitives.ReadUInt16LittleEndian(packBytes.AsSpan(cursor, 2));
            cursor += 2;
            if (cursor + nameLen + 12 > packBytes.Length) yield break;
            string name = Encoding.UTF8.GetString(packBytes, cursor, nameLen).Replace('\\', '/');
            cursor += nameLen;
            ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(packBytes.AsSpan(cursor, 8));
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(packBytes.AsSpan(cursor + 8, 4));
            cursor += 12;
            if (offset > (ulong)packBytes.Length || length > (ulong)packBytes.Length - offset) yield break;
            yield return (name, (int)offset, (int)length);
        }
    }
}
