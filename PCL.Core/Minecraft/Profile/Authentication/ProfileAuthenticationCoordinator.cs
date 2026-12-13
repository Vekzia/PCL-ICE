using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PCL.Core.Minecraft.Profile.Authentication;

/// <summary>Shares one authentication operation per stable profile identity.</summary>
public sealed class ProfileAuthenticationCoordinator<T>
{
    private readonly object _sync = new();
    private readonly Dictionary<string, Task<T>> _pending = new(StringComparer.Ordinal);

    public Task<T> RunAsync(string key, Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<T> task;
        lock (_sync)
        {
            if (!_pending.TryGetValue(key, out task!))
            {
                // Publish before starting: synchronous completion must not leave a stale entry.
                var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
                task = completion.Task;
                _pending.Add(key, task);
                _ = CompleteAsync(key, operation, completion);
            }
        }
        return task.WaitAsync(cancellationToken);
    }

    private async Task CompleteAsync(string key, Func<Task<T>> operation, TaskCompletionSource<T> completion)
    {
        T result;
        try { result = await operation().ConfigureAwait(false); }
        catch (OperationCanceledException ex)
        {
            lock (_sync) _pending.Remove(key);
            completion.TrySetCanceled(ex.CancellationToken);
            return;
        }
        catch (Exception ex)
        {
            lock (_sync) _pending.Remove(key);
            completion.TrySetException(ex);
            return;
        }
        lock (_sync) _pending.Remove(key);
        completion.TrySetResult(result);
    }
}
