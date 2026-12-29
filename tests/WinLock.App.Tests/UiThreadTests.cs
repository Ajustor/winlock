using System.Collections.Concurrent;
using Xunit;

namespace WinLock.App.Tests;

public sealed class UiThreadTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly QueueContext _context = new();

    public void Dispose() => _context.Dispose();

    [Fact]
    public void WaitsForTheAction()
    {
        var done = false;

        new UiThread(_context).Invoke(() => done = true, Timeout);

        Assert.True(done);
    }

    [Fact]
    public void RethrowsTheOriginalException()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new UiThread(_context).Invoke(() => throw new InvalidOperationException("window"), Timeout));

        Assert.Equal("window", error.Message);
    }

    [Fact]
    public void AStuckThreadDoesNotBlockTheCaller()
    {
        using var release = new ManualResetEventSlim();
        var ui = new UiThread(_context);
        var order = new ConcurrentQueue<string>();
        ui.Post(() => release.Wait(Timeout));

        Assert.Throws<TimeoutException>(() => ui.Invoke(() => order.Enqueue("show"), TimeSpan.FromMilliseconds(50)));

        // The abandoned call still runs before the next one: a late Show never follows a Hide.
        release.Set();
        ui.Invoke(() => order.Enqueue("hide"), Timeout);
        Assert.Equal(["show", "hide"], order);
    }

    /// <summary>One thread that runs the posted callbacks in order, as a message loop does.</summary>
    private sealed class QueueContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _queue = [];
        private readonly Thread _thread;

        public QueueContext()
        {
            _thread = new Thread(() =>
            {
                foreach (var action in _queue.GetConsumingEnumerable())
                {
                    action();
                }
            });
            _thread.Start();
        }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add(() => d(state));

        public void Dispose()
        {
            _queue.CompleteAdding();
            _thread.Join();
            _queue.Dispose();
        }
    }
}
