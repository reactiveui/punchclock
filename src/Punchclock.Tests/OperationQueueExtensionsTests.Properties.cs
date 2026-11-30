// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using CsCheck;

using static Punchclock.Tests.SignalWatcher;
#if REACTIVE_SHIM_TESTS
using QueueScheduler = System.Reactive.Concurrency.ImmediateScheduler;
using RxVoid = System.Reactive.Unit;
#else
using QueueScheduler = ReactiveUI.Primitives.Concurrency.ImmediateSequencer;
using RxVoid = ReactiveUI.Primitives.RxVoid;
#endif

namespace Punchclock.Tests;

/// <summary>Property-based tests for the task based overloads and token conversion of <see cref="OperationQueueExtensions"/>.</summary>
public partial class OperationQueueExtensionsTests
{
    /// <summary>The number of sampled cases for each property.</summary>
    private const int ExtensionIterations = 200;

    /// <summary>The number of Enqueue overloads under test.</summary>
    private const int OverloadCount = 6;

    /// <summary>The overload that takes a priority and a delegate.</summary>
    private const int UnkeyedOverload = 2;

    /// <summary>The non-generic overload that takes a key and a token.</summary>
    private const int NonGenericKeyedTokenOverload = 3;

    /// <summary>The non-generic overload that takes a key.</summary>
    private const int NonGenericKeyedOverload = 4;

    /// <summary>The number of token states under test.</summary>
    private const int TokenStateCount = 5;

    /// <summary>The token state in which no token is supplied.</summary>
    private const int NoTokenState = 0;

    /// <summary>The token state in which a cancellable token is never cancelled.</summary>
    private const int NeverCancelledState = 1;

    /// <summary>The token state in which the token is cancelled before enqueueing.</summary>
    private const int PreCancelledState = 2;

    /// <summary>The token state in which the token is cancelled while the queue is paused.</summary>
    private const int CancelledBeforeStartState = 3;

    /// <summary>The token state in which the token is cancelled while the operation runs.</summary>
    private const int CancelledWhileRunningState = 4;

    /// <summary>The number of exception kinds under test.</summary>
    private const int ExceptionKindCount = 3;

    /// <summary>The most unkeyed operations enqueued by the overload equivalence property.</summary>
    private const int MaximumUnkeyedOperations = 10;

    /// <summary>The most extra cancellations requested after the first.</summary>
    private const int MaximumExtraCancels = 2;

    /// <summary>Gets a generator of keys including null and empty.</summary>
    private static Gen<string?> ExtensionKeyGen =>
        Gen.OneOf(
            Gen.OneOf(null, string.Empty),
            Gen.String.Select(static value => (string?)value));

    /// <summary>Verifies that every overload returns the value its delegate produced.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomOverloadsAndValues_ReturnsDelegateResult(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[0, OverloadCount - 1], Gen.Int, ExtensionKeyGen, ExtensionKeyGen).SampleAsync(
            async (overload, priority, key, value) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var queue = new OperationQueue(Two, QueueScheduler.Instance);
                var invocations = 0;
                var task = Enqueue(
                    queue,
                    overload,
                    priority,
                    key,
                    () =>
                    {
                        invocations++;
                        return Task.FromResult(value);
                    });

                await Assert.That(task.IsCompletedSuccessfully).IsTrue();
                await Assert.That(invocations).IsEqualTo(One);
                if (overload < NonGenericKeyedTokenOverload)
                {
                    await Assert.That(await (Task<string?>)task).IsEqualTo(value);
                }

                await task;
                queue.Dispose();
            },
            iter: ExtensionIterations);
    }

    /// <summary>Verifies that a throwing or faulted delegate faults the task with the same exception and frees the slot.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WhenDelegateFails_FaultsWithSameExceptionAndReleasesSlot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[0, OverloadCount - 1], Gen.Int[0, ExceptionKindCount - 1], Gen.String, Gen.Bool).SampleAsync(
            async (overload, kind, message, throwSynchronously) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var queue = new OperationQueue(One, QueueScheduler.Instance);
                var expected = CreateException(kind, message);
                var task = Enqueue(
                    queue,
                    overload,
                    0,
                    null,
                    () => throwSynchronously ? throw expected : Task.FromException<string?>(expected));
                var followUp = queue.Enqueue(0, static () => Task.FromResult(1));

                await Assert.That(task.IsFaulted).IsTrue();
                await Assert.That(task.Exception!.InnerException).IsSameReferenceAs(expected);
                await Assert.That(followUp.IsCompletedSuccessfully).IsTrue();
                await Task.WhenAny(task, followUp);
                queue.Dispose();
            },
            iter: ExtensionIterations);
    }

    /// <summary>Verifies that the task status and delegate invocation match the model for each token state.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomTokenStates_MatchesStatusModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[0, TokenStateCount - 1], Gen.Bool, Gen.Int, ExtensionKeyGen).SampleAsync(
            async (state, generic, priority, key) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var queue = new OperationQueue(One, QueueScheduler.Instance);
                using var cts = new CancellationTokenSource();
                var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                var invocations = 0;
                var pause = state == CancelledBeforeStartState ? queue.PauseQueue() : null;
                if (state == PreCancelledState)
                {
                    await cts.CancelAsync();
                }

                var completes = state is NoTokenState or NeverCancelledState;
                var task = EnqueueWithToken(
                    queue,
                    generic,
                    priority,
                    key,
                    () =>
                    {
                        invocations++;
                        return completes ? Task.FromResult(1) : source.Task;
                    },
                    state == NoTokenState ? CancellationToken.None : cts.Token);

                if (state is CancelledBeforeStartState or CancelledWhileRunningState)
                {
                    await cts.CancelAsync();
                }

                pause?.Dispose();
                var followUp = queue.Enqueue(0, static () => Task.FromResult(1));
                var shutdown = Watch(queue.ShutdownQueue());

                await Assert.That(task.IsCompletedSuccessfully).IsEqualTo(completes);
                await Assert.That(task.IsCanceled).IsEqualTo(!completes);
                await Assert.That(invocations).IsEqualTo(state is PreCancelledState or CancelledBeforeStartState ? 0 : One);
                await Assert.That(followUp.IsCompletedSuccessfully).IsTrue();
                await Assert.That(shutdown.Completions).IsEqualTo(One);
                _ = source.TrySetResult(0);
                await Task.WhenAny(task, followUp);
                queue.Dispose();
            },
            iter: ExtensionIterations);
    }

    /// <summary>Verifies that unkeyed overloads with a null or empty key run in parallel up to the limit.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithNullOrEmptyKey_BehavesLikeTheUnkeyedOverload(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[One, Four], Gen.Int[0, MaximumUnkeyedOperations], Gen.Bool).SampleAsync(
            async (limit, count, empty) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var keyed = StartedCount(limit, count, keyed: true, empty ? string.Empty : null);
                var unkeyed = StartedCount(limit, count, keyed: false, null);

                await Assert.That(keyed).IsEqualTo(Math.Min(limit, count));
                await Assert.That(unkeyed).IsEqualTo(Math.Min(limit, count));
            },
            iter: ExtensionIterations);
    }

    /// <summary>Verifies that a non-cancellable token never signals.</summary>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public async Task ConvertToObservable_WithNonCancellableToken_NeverSignals()
    {
        var recorder = Watch(CancellationToken.None.ConvertToObservable());
        await Assert.That(recorder.Values.Count + recorder.Completions + recorder.Errors).IsEqualTo(0);
    }

    /// <summary>Verifies that a pre-cancelled token errors with an exception carrying the token.</summary>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public async Task ConvertToObservable_WithCancelledToken_ErrorsWithTheToken()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        Exception? error = null;
        using var subscription = cts.Token.ConvertToObservable().Subscribe(new ErrorCapture(ex => error = ex));

        await Assert.That(error).IsTypeOf<OperationCanceledException>();
        await Assert.That(((OperationCanceledException)error!).CancellationToken).IsEqualTo(cts.Token);
    }

    /// <summary>Verifies that cancelling signals exactly once and disposing first signals nothing, with and without a scheduler.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task ConvertToObservable_WhenCancelledOrDisposed_SignalsOnceOrNotAtAll(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Bool, Gen.Bool, Gen.Int[0, MaximumExtraCancels]).SampleAsync(
            async (disposeFirst, useScheduler, extraCancels) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var cts = new CancellationTokenSource();
                var observable = useScheduler ? cts.Token.ConvertToObservable(QueueScheduler.Instance) : cts.Token.ConvertToObservable();
                var recorder = new SignalRecorder<RxVoid>();
                var subscription = observable.Subscribe(recorder);
                if (disposeFirst)
                {
                    subscription.Dispose();
                }

                for (var i = 0; i <= extraCancels; i++)
                {
                    await cts.CancelAsync();
                }

                subscription.Dispose();
                var expected = disposeFirst ? 0 : 1;
                await Assert.That(recorder.Values.Count).IsEqualTo(expected);
                await Assert.That(recorder.Completions).IsEqualTo(expected);
                await Assert.That(recorder.Errors).IsEqualTo(0);
            },
            iter: ExtensionIterations);
    }

    /// <summary>Calls one of the six Enqueue overloads.</summary>
    /// <param name="queue">The queue.</param>
    /// <param name="overload">The overload index; the first three return a generic task.</param>
    /// <param name="priority">The priority.</param>
    /// <param name="key">The key used by keyed overloads.</param>
    /// <param name="producer">The delegate that produces the value.</param>
    /// <returns>The task the overload returned.</returns>
    private static Task Enqueue(OperationQueue queue, int overload, int priority, string? key, Func<Task<string?>> producer) =>
        overload switch
        {
            0 => queue.Enqueue(priority, key!, producer, CancellationToken.None),
            1 => queue.Enqueue(priority, key!, producer),
            UnkeyedOverload => queue.Enqueue(priority, producer),
            NonGenericKeyedTokenOverload => queue.Enqueue(priority, key!, () => producer(), CancellationToken.None),
            NonGenericKeyedOverload => queue.Enqueue(priority, key!, () => (Task)producer()),
            _ => queue.Enqueue(priority, () => (Task)producer()),
        };

    /// <summary>Calls one of the token overloads.</summary>
    /// <param name="queue">The queue.</param>
    /// <param name="generic">Whether to call the generic overload.</param>
    /// <param name="priority">The priority.</param>
    /// <param name="key">The key.</param>
    /// <param name="producer">The delegate that starts the work.</param>
    /// <param name="token">The token.</param>
    /// <returns>The task the overload returned.</returns>
    private static Task EnqueueWithToken(OperationQueue queue, bool generic, int priority, string? key, Func<Task<int>> producer, CancellationToken token) =>
        generic
            ? queue.Enqueue(priority, key!, producer, token)
            : queue.Enqueue(priority, key!, () => (Task)producer(), token);

    /// <summary>Creates an exception of one of the tested types.</summary>
    /// <param name="kind">The exception kind.</param>
    /// <param name="message">The message.</param>
    /// <returns>The exception.</returns>
    private static Exception CreateException(int kind, string message) =>
        kind switch
        {
            0 => new ArgumentException(message),
            1 => new InvalidOperationException(message),
            _ => new IOException(message),
        };

    /// <summary>Counts how many unkeyed operations start immediately.</summary>
    /// <param name="limit">The concurrency limit.</param>
    /// <param name="count">The number of operations.</param>
    /// <param name="keyed">Whether to use the keyed overload with a null or empty key.</param>
    /// <param name="key">The null or empty key.</param>
    /// <returns>The number of started operations.</returns>
    private static int StartedCount(int limit, int count, bool keyed, string? key)
    {
        using var queue = new OperationQueue(limit, QueueScheduler.Instance);
        var started = 0;
        var sources = new List<TaskCompletionSource<int>>();
        var tasks = new List<Task>();
        for (var i = 0; i < count; i++)
        {
            var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            sources.Add(source);
            Func<Task<int>> work = () =>
            {
                started++;
                return source.Task;
            };

            tasks.Add(keyed ? queue.Enqueue(0, key!, work) : queue.Enqueue(0, work));
        }

        var result = started;
        foreach (var source in sources)
        {
            source.SetResult(0);
        }

        return result;
    }

    /// <summary>Captures an error from an observable.</summary>
    /// <param name="onError">The action that receives the error.</param>
    private sealed class ErrorCapture(Action<Exception> onError) : IObserver<RxVoid>
    {
        /// <inheritdoc />
        public void OnNext(RxVoid value)
        {
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => onError(error);

        /// <inheritdoc />
        public void OnCompleted()
        {
        }
    }
}
