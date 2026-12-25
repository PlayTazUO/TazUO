#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using ClassicUO.Game.Managers;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers;

public class BackgroundWorkerQueueTests
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void EnqueueAction_RunsOffCallerThread()
    {
        int callerThreadId = Environment.CurrentManagedThreadId;
        var completed = new ManualResetEventSlim();
        int workerThreadId = 0;

        BackgroundWorkerQueue.EnqueueAction(() =>
        {
            workerThreadId = Environment.CurrentManagedThreadId;
            completed.Set();
        });

        completed.Wait(WaitTimeout).Should().BeTrue();
        workerThreadId.Should().NotBe(callerThreadId);
    }

    [Fact]
    public void EnqueueAction_NullActionIsSkipped()
    {
        using var marker = new ManualResetEventSlim();

        BackgroundWorkerQueue.EnqueueAction((Action?)null);
        BackgroundWorkerQueue.EnqueueAction((Func<Task>?)null);
        BackgroundWorkerQueue.EnqueueAction(marker.Set);

        marker.Wait(WaitTimeout).Should().BeTrue();
    }

    [Fact]
    public void EnqueueAction_ActionThrowingDoesNotStopSubsequentActions()
    {
        var completed = new ManualResetEventSlim();
        bool nextRan = false;

        BackgroundWorkerQueue.EnqueueAction(() => throw new InvalidOperationException("test"));
        BackgroundWorkerQueue.EnqueueAction(() =>
        {
            nextRan = true;
            completed.Set();
        });

        completed.Wait(WaitTimeout).Should().BeTrue();
        nextRan.Should().BeTrue();
    }

    [Fact]
    public void EnqueueAction_SkipsActionCancelledBeforeExecution()
    {
        using var blockerStarted = new ManualResetEventSlim();
        using var blockerRelease = new ManualResetEventSlim();
        using var marker = new ManualResetEventSlim();
        using var cts = new CancellationTokenSource();

        BackgroundWorkerQueue.EnqueueAction(() =>
        {
            blockerStarted.Set();
            blockerRelease.Wait(WaitTimeout);
        });
        blockerStarted.Wait(WaitTimeout).Should().BeTrue();

        bool ran = false;
        BackgroundWorkerQueue.EnqueueAction(() => ran = true, cts.Token);
        cts.Cancel();

        blockerRelease.Set();
        BackgroundWorkerQueue.EnqueueAction(marker.Set);

        marker.Wait(WaitTimeout).Should().BeTrue();
        ran.Should().BeFalse();
    }

    [Fact]
    public void EnqueueAction_AsyncActionCompletesBeforeNextAction()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var completed = new ManualResetEventSlim();
        bool asyncCompleted = false;
        bool nextRanAfterAsyncCompleted = false;

        BackgroundWorkerQueue.EnqueueAction(async () =>
        {
            await gate.Task;
            asyncCompleted = true;
        });
        BackgroundWorkerQueue.EnqueueAction(() =>
        {
            nextRanAfterAsyncCompleted = asyncCompleted;
            completed.Set();
        });

        gate.SetResult();
        completed.Wait(WaitTimeout).Should().BeTrue();
        nextRanAfterAsyncCompleted.Should().BeTrue();
    }
}
