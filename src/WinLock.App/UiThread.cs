namespace WinLock.App;

/// <summary>Runs code on the thread that owns the windows.</summary>
internal sealed class UiThread(SynchronizationContext context)
{
    /// <summary>
    /// Waits for the action and rethrows its exception. If the thread does not answer in time, throws
    /// <see cref="TimeoutException"/>, but the action may still run later, in the order of the calls.
    /// </summary>
    public void Invoke(Action action, TimeSpan timeout)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(
            _ =>
            {
                try
                {
                    action();
                    completion.SetResult();
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            },
            null);
        completion.Task.WaitAsync(timeout).GetAwaiter().GetResult();
    }

    public void Post(Action action) => context.Post(_ => action(), null);
}
