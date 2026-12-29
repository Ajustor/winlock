using System.Collections.Concurrent;
using WinLock.Application.Ports;

namespace WinLock.Infrastructure.Tests;

internal sealed class MemoryLog : IEventLog
{
    public ConcurrentQueue<string> Messages { get; } = [];

    public void Write(string message) => Messages.Enqueue(message);
}
