using System;
using System.IO;
using System.Security.Cryptography;

namespace F1SimCore.Physics.Streaming;

/// <summary>
/// Reads an immutable asset pack by 64-bit offset on a loading thread. The page budget
/// is independent of pack length. The caller owns output memory and submits decoded
/// assets to the simulation only at the agreed session boundary. Single-threaded.
/// </summary>
public sealed class PagedAssetReader : IDisposable
{
    // Disk quota is decimal GB per physics_contract, page sizes are binary KiB/MiB.
    public const long MobileStorageBytes = 30_000_000_000L;
    public const int PageBytes = 256 * 1024;
    public const int MobileBudgetBytes = 2 * 1024 * 1024;
    public const int DesktopBudgetBytes = 8 * 1024 * 1024;

    private struct Page
    {
        public long Offset;
        public long Used;
    }

    private readonly Stream _source;
    private readonly bool _leaveOpen;
    private readonly Page[] _pages;
    private byte[] _buffer;
    private long _clock;
    private bool _disposed;

    public long Length { get; }
    public int ReservedPageBytes => _buffer.Length;

    public PagedAssetReader(Stream source, int budgetBytes = DesktopBudgetBytes, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The pack must support reading and seeking.", nameof(source));
        ArgumentOutOfRangeException.ThrowIfLessThan(budgetBytes, PageBytes);
        _source = source;
        _leaveOpen = leaveOpen;
        Length = source.Length;
        long pageCount = Length == 0 ? 0 : 1 + (Length - 1) / PageBytes;
        _pages = new Page[System.Math.Min(pageCount, budgetBytes / PageBytes)];
        int capacity = (int)System.Math.Min(Length, _pages.Length * PageBytes);
        _buffer = GC.AllocateUninitializedArray<byte>(capacity);
    }

    public void ReadExactly(long offset, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // Subtract instead of adding to offset to handle long.MaxValue safely.
        if (offset < 0 || offset > Length - destination.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        while (!destination.IsEmpty)
        {
            int start = (int)(offset % PageBytes);
            int count = System.Math.Min(PageBytes - start, destination.Length);
            GetPage(offset - start).Slice(start, count).CopyTo(destination);
            destination = destination[count..];
            offset += count;
        }
    }

    private ReadOnlySpan<byte> GetPage(long offset)
    {
        int count = (int)System.Math.Min(PageBytes, Length - offset);
        int oldest = 0;
        for (int i = 0; i < _pages.Length; i++)
        {
            ref Page page = ref _pages[i];
            if (page.Used != 0 && page.Offset == offset)
            {
                page.Used = ++_clock;
                return _buffer.AsSpan(i * PageBytes, count);
            }
            if (page.Used < _pages[oldest].Used) oldest = i;
        }

        Span<byte> target = _buffer.AsSpan(oldest * PageBytes, count);
        // Invalidate first. A short or interrupted read cannot poison a previous hit.
        _pages[oldest] = default;
        _source.Position = offset;
        _source.ReadExactly(target);
        _pages[oldest] = new Page { Offset = offset, Used = ++_clock };
        return target;
    }

    /// <summary>Use current library occupancy including pending downloads and partial files.</summary>
    public static bool CanStageModule(long occupiedBytes, long additionalBytes, bool mobile)
    {
        long limit = mobile ? MobileStorageBytes : long.MaxValue;
        return occupiedBytes >= 0 && additionalBytes > 0 && occupiedBytes <= limit - additionalBytes;
    }

    /// <summary>Validate a staged download against trusted metadata before opening it as a pack.</summary>
    public static bool VerifyModule(Stream staged, long expectedBytes, ReadOnlySpan<byte> expectedSha256)
    {
        ArgumentNullException.ThrowIfNull(staged);
        if (expectedBytes <= 0 || !staged.CanRead || !staged.CanSeek ||
            staged.Length != expectedBytes || expectedSha256.Length != SHA256.HashSizeInBytes)
            return false;
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        long position = staged.Position;
        try
        {
            staged.Position = 0;
            SHA256.HashData(staged, digest);
            return CryptographicOperations.FixedTimeEquals(digest, expectedSha256);
        }
        finally
        {
            staged.Position = position;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _buffer = Array.Empty<byte>();
        if (!_leaveOpen) _source.Dispose();
    }
}
