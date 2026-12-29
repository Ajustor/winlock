using System.Buffers.Binary;

namespace WinLock.Application.Protocol;

public enum FrameStatus
{
    /// <summary>The length is zero or too large. The stream cannot be read any further.</summary>
    InvalidLength,

    /// <summary>The stream ended in the middle of a frame.</summary>
    Truncated,

    /// <summary>The stream ended cleanly, between two frames.</summary>
    EndOfStream,

    Complete,
}

/// <param name="Status">Outcome of the read.</param>
/// <param name="Body">Empty unless the frame is complete.</param>
public readonly record struct FrameReadResult(FrameStatus Status, ReadOnlyMemory<byte> Body = default);

/// <summary>Frames: 4-byte big-endian unsigned length, then that many bytes.</summary>
public static class MessageFraming
{
    public const int MaxBodyLength = 4096;

    private const int HeaderLength = sizeof(uint);

    /// <summary>
    /// Reads one frame. Malformed input is reported by the status; only a transport failure
    /// (<see cref="IOException"/>) or the cancellation throws.
    /// </summary>
    public static async Task<FrameReadResult> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var header = new byte[HeaderLength];
        var read = await ReadFullyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (read < HeaderLength)
        {
            return new FrameReadResult(read == 0 ? FrameStatus.EndOfStream : FrameStatus.Truncated);
        }

        // Checked before allocating: the length comes from the other side.
        var length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length is 0 or > MaxBodyLength)
        {
            return new FrameReadResult(FrameStatus.InvalidLength);
        }

        var body = new byte[length];
        read = await ReadFullyAsync(stream, body, cancellationToken).ConfigureAwait(false);
        return read < body.Length
            ? new FrameReadResult(FrameStatus.Truncated)
            : new FrameReadResult(FrameStatus.Complete, body);
    }

    public static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfZero(body.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(body.Length, MaxBodyLength);

        var frame = new byte[HeaderLength + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length);
        body.CopyTo(frame.AsMemory(HeaderLength));
        await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static ValueTask<int> ReadFullyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken) =>
        stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
}
