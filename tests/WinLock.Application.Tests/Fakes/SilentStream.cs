namespace WinLock.Application.Tests.Fakes;

/// <summary>Serves its content, then waits forever, as a peer that stops sending would.</summary>
internal sealed class SilentStream(byte[] content) : MemoryStream(content)
{
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await base.ReadAsync(buffer, cancellationToken);
        if (read == 0)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return read;
    }
}
