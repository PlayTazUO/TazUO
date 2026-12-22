#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Game.Managers;

/// <summary>
///     Shared FIFO queue for work that does not need to run on the main thread.
///     A single dedicated background thread executes queued actions in order, so actions must not
///     assume they can touch main-thread-only state without marshaling through <see cref="MainThreadQueue" />.
/// </summary>
public static class BackgroundWorkerQueue
{
    private static readonly ConcurrentQueue<QueuedAction> QueuedActions = new();
    private static readonly SemaphoreSlim QueueSignal = new(0);
    private static int _workerStarted;
    private static int _shutdownRequested;
    private static int _count;

    /// <summary>
    ///     Number of actions waiting to be executed; excludes any action currently running.
    /// </summary>
    public static int Count => Volatile.Read(ref _count);

    /// <summary>
    ///     Clears pending actions and signals the worker thread to exit.
    ///     Idempotent; actions enqueued after this are ignored. Any currently running action is allowed to finish.
    /// </summary>
    public static void Shutdown()
    {
        if (Interlocked.Exchange(ref _shutdownRequested, 1) != 0) return;

        DrainQueuedActions();
        QueueSignal.Release();
    }

    /// <summary>
    ///     Queues an action for execution on the background worker thread without waiting for it.
    ///     Null actions are skipped, and a token cancelled before execution skips the action.
    ///     Exceptions thrown by the action are logged and do not stop the worker.
    /// </summary>
    /// <param name="action">The action to run on the background thread.</param>
    /// <param name="cancellationToken">Optional token checked before the action runs.</param>
    public static void EnqueueAction(Action? action, CancellationToken? cancellationToken = null)
    {
        if (action is null || cancellationToken?.IsCancellationRequested == true) return;

        Enqueue(new QueuedAction(action, cancellationToken));
    }

    /// <summary>
    ///     Queues an asynchronous action for execution on the background worker thread, waiting for its task
    ///     to complete before starting the next queued action.
    ///     Null actions are skipped, and a token cancelled before execution skips the action.
    ///     Exceptions thrown by the action are logged and do not stop the worker.
    /// </summary>
    /// <param name="action">The asynchronous action to run on the background thread.</param>
    /// <param name="cancellationToken">Optional token checked before the action runs.</param>
    public static void EnqueueAction(Func<Task>? action, CancellationToken? cancellationToken = null)
    {
        if (action is null || cancellationToken?.IsCancellationRequested == true) return;

        Enqueue(
            new QueuedAction(
                () => action().GetAwaiter().GetResult(),
                cancellationToken
            )
        );
    }

    private static void Enqueue(QueuedAction item)
    {
        if (Volatile.Read(ref _shutdownRequested) != 0) return;

        QueuedActions.Enqueue(item);
        Interlocked.Increment(ref _count);

        // Covers a shutdown racing the enqueue: drain the item instead of leaving it stranded.
        if (Volatile.Read(ref _shutdownRequested) != 0)
        {
            DrainQueuedActions();
            return;
        }

        EnsureWorkerStarted();
        QueueSignal.Release();
    }

    private static void DrainQueuedActions()
    {
        while (QueuedActions.TryDequeue(out _))
            Interlocked.Decrement(ref _count);
    }

    private static void EnsureWorkerStarted()
    {
        if (Interlocked.CompareExchange(ref _workerStarted, 1, 0) != 0) return;

        new Thread(RunWorker)
        {
            Name = "BackgroundWorkerQueue",
            IsBackground = true
        }.Start();
    }

    private static void RunWorker()
    {
        while (Volatile.Read(ref _shutdownRequested) == 0)
        {
            QueueSignal.Wait();

            while (
                Volatile.Read(ref _shutdownRequested) == 0
                && QueuedActions.TryDequeue(out QueuedAction item)
            )
            {
                Interlocked.Decrement(ref _count);
                if (item.Token?.IsCancellationRequested == true) continue;

                try
                {
                    item.Action();
                }
                catch (Exception e)
                {
                    Log.Error($"BackgroundWorkerQueue action failed: {e}");
                }
            }
        }
    }

    private readonly record struct QueuedAction(Action Action, CancellationToken? Token);
}
