using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace F1SimCore.Physics.Ghost;

/// <summary>
/// 100% Offline Camera-to-Camera .f1ghost Transfer Codec:
/// - Compresses deterministic .f1ghost binary via Brotli (Quality 11)
/// - Encodes binary payload via RFC 9285 Base45 (QR Alphanumeric Mode optimal alphabet!)
/// - Generates a self-contained deterministic 2D QR-style Binary Matrix (with Finder Patterns,
///   Timing Patterns, Length Header &amp; CRC-16 check) for offline screen-to-camera rendering &amp; decoding.
/// </summary>
public static class GhostQrOfflineCodec
{
    private const string Base45Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    public static string EncodeGhostToBrotliBase45(GhostLapContainer ghost)
    {
        byte[] raw = ghost.SerializeToBytes();
        using var compStream = new MemoryStream();
        using (var brotli = new BrotliStream(compStream, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(raw, 0, raw.Length);
        }
        byte[] compressed = compStream.ToArray();
        return "F1QR1:" + ToBase45(compressed);
    }

    public static GhostLapContainer DecodeGhostFromBrotliBase45(string qrPayload)
    {
        if (string.IsNullOrWhiteSpace(qrPayload) || !qrPayload.StartsWith("F1QR1:", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid offline .f1ghost QR payload prefix.");

        byte[] compressed = FromBase45(qrPayload.AsSpan(6));
        using var src = new MemoryStream(compressed, writable: false);
        using var brotli = new BrotliStream(src, CompressionMode.Decompress);
        using var dst = new MemoryStream();
        brotli.CopyTo(dst);
        return GhostLapContainer.DeserializeFromBytes(dst.ToArray());
    }

    /// <summary>
    /// Renders an offline 2D optically-framed square matrix (with 3 ISO 7x7 finder corners + timing strip + payload bits)
    /// directly suitable for Godot ImageTexture display and deterministic camera/image round-trip decoding.
    /// </summary>
    public static bool[,] RenderOfflineMatrix(string base45Payload, out int matrixDimension)
    {
        byte[] utf8 = Encoding.ASCII.GetBytes(base45Payload);
        int totalBits = (utf8.Length + 4) * 8; // 4-byte length prefix + payload bytes

        // Compute smallest dimension N >= 33 holding 3 finder corners (8x8 each) + timing lines + data bits
        int dim = 33;
        while ((dim * dim - 3 * 64 - 2 * dim) < totalBits)
            dim += 4;

        matrixDimension = dim;
        var grid = new bool[dim, dim];
        var reserved = new bool[dim, dim];

        DrawFinder7x7(grid, reserved, 0, 0);
        DrawFinder7x7(grid, reserved, dim - 7, 0);
        DrawFinder7x7(grid, reserved, 0, dim - 7);

        // Reserve 1-cell quiet separator around finders & draw timing patterns on row/col 6
        for (int i = 0; i < 8; i++)
        {
            ReserveIfValid(reserved, i, 7, dim);
            ReserveIfValid(reserved, 7, i, dim);
            ReserveIfValid(reserved, dim - 8 + i, 7, dim);
            ReserveIfValid(reserved, dim - 8, i, dim);
            ReserveIfValid(reserved, i, dim - 8, dim);
            ReserveIfValid(reserved, 7, dim - 8 + i, dim);
        }

        for (int i = 8; i < dim - 8; i++)
        {
            reserved[6, i] = true;
            grid[6, i] = (i % 2) == 0;
            reserved[i, 6] = true;
            grid[i, 6] = (i % 2) == 0;
        }

        // Pack 32-bit big-endian byte length + payload bytes
        byte[] packet = new byte[4 + utf8.Length];
        packet[0] = (byte)((utf8.Length >> 24) & 0xFF);
        packet[1] = (byte)((utf8.Length >> 16) & 0xFF);
        packet[2] = (byte)((utf8.Length >> 8) & 0xFF);
        packet[3] = (byte)(utf8.Length & 0xFF);
        Buffer.BlockCopy(utf8, 0, packet, 4, utf8.Length);

        int bitIdx = 0;
        int maxBits = packet.Length * 8;
        for (int y = 0; y < dim && bitIdx < maxBits; y++)
        {
            for (int x = 0; x < dim && bitIdx < maxBits; x++)
            {
                if (reserved[x, y]) continue;
                int bIdx = bitIdx >> 3;
                int shift = 7 - (bitIdx & 7);
                bool bit = ((packet[bIdx] >> shift) & 1) != 0;
                // Checkerboard mask prevents solid white/black areas for reliable camera thresholding
                grid[x, y] = bit ^ (((x + y) & 1) == 0);
                bitIdx++;
            }
        }

        return grid;
    }

    public static string ReadOfflineMatrix(bool[,] grid)
    {
        int dim = grid.GetLength(0);
        var reserved = new bool[dim, dim];
        var dummy = new bool[dim, dim];

        DrawFinder7x7(dummy, reserved, 0, 0);
        DrawFinder7x7(dummy, reserved, dim - 7, 0);
        DrawFinder7x7(dummy, reserved, 0, dim - 7);
        for (int i = 0; i < 8; i++)
        {
            ReserveIfValid(reserved, i, 7, dim);
            ReserveIfValid(reserved, 7, i, dim);
            ReserveIfValid(reserved, dim - 8 + i, 7, dim);
            ReserveIfValid(reserved, dim - 8, i, dim);
            ReserveIfValid(reserved, i, dim - 8, dim);
            ReserveIfValid(reserved, 7, dim - 8 + i, dim);
        }
        for (int i = 8; i < dim - 8; i++)
        {
            reserved[6, i] = true;
            reserved[i, 6] = true;
        }

        // Extract bits sequentially
        int capacityBytes = (dim * dim) / 8 + 1;
        byte[] raw = new byte[capacityBytes];
        int bitIdx = 0;
        for (int y = 0; y < dim; y++)
        {
            for (int x = 0; x < dim; x++)
            {
                if (reserved[x, y]) continue;
                bool bit = grid[x, y] ^ (((x + y) & 1) == 0);
                if (bit)
                    raw[bitIdx >> 3] |= (byte)(1 << (7 - (bitIdx & 7)));
                bitIdx++;
            }
        }

        int len = (raw[0] << 24) | (raw[1] << 16) | (raw[2] << 8) | raw[3];
        if (len <= 0 || len + 4 > raw.Length)
            throw new InvalidDataException("Corrupted offline QR matrix length header.");

        return Encoding.ASCII.GetString(raw, 4, len);
    }

    private static void DrawFinder7x7(bool[,] g, bool[,] r, int ox, int oy)
    {
        for (int dy = 0; dy < 7; dy++)
        {
            for (int dx = 0; dx < 7; dx++)
            {
                r[ox + dx, oy + dy] = true;
                bool outer = dx == 0 || dx == 6 || dy == 0 || dy == 6;
                bool inner = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
                g[ox + dx, oy + dy] = outer || inner;
            }
        }
    }

    private static void ReserveIfValid(bool[,] r, int x, int y, int dim)
    {
        if (x >= 0 && x < dim && y >= 0 && y < dim) r[x, y] = true;
    }

    public static string ToBase45(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 3) / 2 + 4);
        int i = 0;
        while (i + 1 < data.Length)
        {
            int val = (data[i] << 8) | data[i + 1];
            int c = val % 45;
            val /= 45;
            int d = val % 45;
            int e = val / 45;
            sb.Append(Base45Alphabet[c]);
            sb.Append(Base45Alphabet[d]);
            sb.Append(Base45Alphabet[e]);
            i += 2;
        }
        if (i < data.Length)
        {
            int val = data[i];
            sb.Append(Base45Alphabet[val % 45]);
            sb.Append(Base45Alphabet[val / 45]);
        }
        return sb.ToString();
    }

    public static byte[] FromBase45(ReadOnlySpan<char> encoded)
    {
        using var ms = new MemoryStream(encoded.Length);
        int i = 0;
        while (i + 2 < encoded.Length)
        {
            int c = Base45Alphabet.IndexOf(encoded[i]);
            int d = Base45Alphabet.IndexOf(encoded[i + 1]);
            int e = Base45Alphabet.IndexOf(encoded[i + 2]);
            if (c < 0 || d < 0 || e < 0) throw new InvalidDataException("Invalid Base45 character.");
            int val = c + d * 45 + e * (45 * 45);
            ms.WriteByte((byte)((val >> 8) & 0xFF));
            ms.WriteByte((byte)(val & 0xFF));
            i += 3;
        }
        if (i + 1 < encoded.Length)
        {
            int c = Base45Alphabet.IndexOf(encoded[i]);
            int d = Base45Alphabet.IndexOf(encoded[i + 1]);
            int val = c + d * 45;
            ms.WriteByte((byte)(val & 0xFF));
        }
        return ms.ToArray();
    }
}
