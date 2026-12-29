namespace WinLock.Application.Tests.Fakes;

/// <summary>Returns one byte per read, as a slow link would.</summary>
internal sealed class OneByteStream(byte[] content) : MemoryStream(content)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        base.ReadAsync(buffer.Length > 1 ? buffer[..1] : buffer, cancellationToken);
}
