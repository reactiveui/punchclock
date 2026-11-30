// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

using ReactiveUI.Primitives.Signals;

using static Punchclock.Tests.SignalWatcher;

namespace Punchclock.Tests;

/// <summary>Property-based tests for the pause, shutdown, cancel, resize and dispose behaviour of <see cref="OperationQueue"/>.</summary>
public partial class OperationQueueTests
{
    /// <summary>Gets a generator of lifecycle commands.</summary>
    private static Gen<(int Kind, int Priority, string? Key, int Pick)> LifecycleCommandGen =>
        Gen.Select(Gen.Int[0, LifecycleKindCount - 1], Gen.Int[NarrowPriorityMinimum, NarrowPriorityMaximum], KeyGen, Gen.Int[0, 1000]);

    /// <summary>Verifies that random lifecycle commands match a reference model of pause, shutdown, cancel and resize.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task LifecycleCommands_WithRandomSequences_MatchReferenceModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], LifecycleCommandGen.List[0, MaximumCommandCount]).SampleAsync(
            async (maximum, commands) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Assert.That(LifecycleRun.Execute(maximum, commands, disposeAtEnd: false)).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that disposing after any command sequence never throws, is idempotent and releases pending cancel subscriptions.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Dispose_AfterRandomCommands_IsIdempotentAndReleasesPendingOperations(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], LifecycleCommandGen.List[0, MaximumCommandCount]).SampleAsync(
            async (maximum, commands) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Assert.That(LifecycleRun.Execute(maximum, commands, disposeAtEnd: true)).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that every enqueued operation's result terminates exactly once, whatever the cancel timing.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomCancelTiming_TerminatesEveryResultOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], Gen.Bool, Gen.Select(Gen.Int[0, CancelTimingCount - 1], KeyGen).List[0, MaximumCommandCount]).SampleAsync(
            async (maximum, startPaused, plan) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var queue = new OperationQueue(maximum);
                var pause = startPaused ? queue.PauseQueue() : null;
                var ops = new List<Op>();
                foreach (var (timing, key) in plan)
                {
                    var op = new Op { Index = ops.Count, Key = key };
                    ops.Add(op);
                    _ = queue.EnqueueObservableOperation(
                        0,
                        key!,
                        op.Cancel,
                        () =>
                        {
                            op.FactoryCalls++;
                            return op.Source;
                        }).Subscribe(op);
                    if (timing == CancelWhilePending)
                    {
                        op.Cancel.Fire();
                    }
                }

                pause?.Dispose();
                while (ops.Find(static op => op.Started && !op.Finished) is { } active)
                {
                    active.Finished = true;
                    if (plan[active.Index].Item1 == CancelWhileRunning)
                    {
                        active.Cancel.Fire();
                    }
                    else
                    {
                        active.Source.OnCompleted();
                        active.Cancel.Fire();
                    }
                }

                foreach (var op in ops)
                {
                    await Assert.That(op.Completions + op.Errors.Count).IsEqualTo(One);
                    op.Dispose();
                }
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that a non-positive concurrency limit throws and leaves the existing limit in place.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task SetMaximumConcurrent_WithNonPositiveValue_ThrowsAndKeepsLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Int[int.MinValue, 0].SampleAsync(
            async invalid =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var queue = new OperationQueue(1);
                var started = 0;
                var sources = new[] { new ReplaySignal<int>(), new ReplaySignal<int>() };

                var thrown = Capture(() => queue.SetMaximumConcurrent(invalid));
                var constructorThrown = Capture(() => new OperationQueue(invalid).Dispose());

                _ = queue.EnqueueObservableOperation(0, () => Count(ref started, sources[0]));
                _ = queue.EnqueueObservableOperation(0, () => Count(ref started, sources[1]));

                await Assert.That(thrown).IsTypeOf<ArgumentOutOfRangeException>();
                await Assert.That(constructorThrown).IsTypeOf<ArgumentOutOfRangeException>();
                await Assert.That(started).IsEqualTo(One);
                sources[0].OnCompleted();
                sources[1].OnCompleted();
            },
            iter: PropertyIterations);

        static IObservable<int> Count(ref int counter, IObservable<int> source)
        {
            counter++;
            return source;
        }

        static Exception? Capture(Action action)
        {
            try
            {
                action();
                return null;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return ex;
            }
        }
    }

    /// <summary>Verifies that shutdown overrides pause, drains pending work and signals once when the last operation completes.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task ShutdownQueue_WhilePausedWithPendingWork_DrainsThenSignalsOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], Gen.Int[0, MaximumCommandCount], Gen.Int[1, MaximumConcurrentLimit]).SampleAsync(
            async (maximum, count, pauses) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var queue = new OperationQueue(maximum);
                var tokens = Enumerable.Range(0, pauses).Select(_ => queue.PauseQueue()).ToList();
                var sources = Enumerable.Range(0, count).Select(static _ => new ReplaySignal<int>()).ToList();
                var started = 0;
                foreach (var source in sources)
                {
                    var captured = source;
                    _ = queue.EnqueueObservableOperation(0, () => Count(ref started, captured));
                }

                var startedWhilePaused = started;
                var shutdown = Watch(queue.ShutdownQueue());
                var startedAfterShutdown = started;
                foreach (var source in sources)
                {
                    source.OnCompleted();
                }

                foreach (var token in tokens)
                {
                    token.Dispose();
                }

                await Assert.That(startedWhilePaused).IsEqualTo(0);
                await Assert.That(startedAfterShutdown).IsEqualTo(Math.Min(maximum, count));
                await Assert.That(started).IsEqualTo(count);
                await Assert.That(shutdown.Values.Count).IsEqualTo(1);
                await Assert.That(shutdown.Completions).IsEqualTo(1);
            },
            iter: PropertyIterations);

        static IObservable<int> Count(ref int counter, IObservable<int> source)
        {
            counter++;
            return source;
        }
    }
}
