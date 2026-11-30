// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using ReactiveUI.Primitives.Signals;

namespace Punchclock.Tests;

/// <summary>Shared harness for the property-based tests of <see cref="OperationQueue"/>.</summary>
public partial class OperationQueueTests
{
    /// <summary>Command kind that enqueues an operation whose factory throws when it is started.</summary>
    private const int ThrowingEnqueueFirstKind = 5;

    /// <summary>Last command kind that enqueues an operation whose factory throws.</summary>
    private const int ThrowingEnqueueLastKind = 6;

    /// <summary>First command kind that completes an active operation.</summary>
    private const int CompleteFirstKind = 7;

    /// <summary>Command kind that fails an active operation.</summary>
    private const int ErrorKind = 9;

    /// <summary>Multiplier that turns an operation index into the first value its source emits.</summary>
    private const int ValueStride = 10;

    /// <summary>Determines whether a key is treated as unkeyed by the queue.</summary>
    /// <param name="key">The key to inspect.</param>
    /// <returns>True when the key never serialises operations.</returns>
    private static bool IsUnkeyed(string? key) => string.IsNullOrEmpty(key) || key == OperationQueue.DefaultKey;

    /// <summary>Records everything one operation produced.</summary>
    private sealed class Op : IObserver<int>, IDisposable
    {
        /// <summary>Gets the values received by the result subscriber.</summary>
        public List<int> Values { get; } = [];

        /// <summary>Gets the errors received by the result subscriber.</summary>
        public List<Exception> Errors { get; } = [];

        /// <summary>Gets the values the harness pushed into the source while the operation was running.</summary>
        public List<int> Sent { get; } = [];

        /// <summary>Gets the cancellation source handed to the queue.</summary>
        public CancelSource Cancel { get; } = new();

        /// <summary>Gets the source the operation returns to the queue.</summary>
        public ReplaySignal<int> Source { get; } = new();

        /// <summary>Gets or sets the enqueue index.</summary>
        public int Index { get; set; }

        /// <summary>Gets or sets the priority.</summary>
        public int Priority { get; set; }

        /// <summary>Gets or sets the key.</summary>
        public string? Key { get; set; }

        /// <summary>Gets or sets a value indicating whether the factory throws.</summary>
        public bool ThrowsOnStart { get; set; }

        /// <summary>Gets or sets the number of factory invocations.</summary>
        public int FactoryCalls { get; set; }

        /// <summary>Gets or sets a value indicating whether the operation was cancelled.</summary>
        public bool Cancelled { get; set; }

        /// <summary>Gets or sets a value indicating whether the operation reached a terminal state.</summary>
        public bool Finished { get; set; }

        /// <summary>Gets or sets the number of completions received by the result subscriber.</summary>
        public int Completions { get; set; }

        /// <summary>Gets or sets the exception the operation raised, if any.</summary>
        public Exception? Raised { get; set; }

        /// <summary>Gets the first value the source emits.</summary>
        public int FirstValue => Index * ValueStride;

        /// <summary>Gets a value indicating whether the queue started the operation.</summary>
        public bool Started => FactoryCalls > 0;

        /// <summary>Gets the values the result stream must carry once the operation finished.</summary>
        /// <returns>The expected values.</returns>
        public List<int> ExpectedValues()
        {
            if (ThrowsOnStart)
            {
                return [];
            }

            return Raised is not null ? [FirstValue] : [FirstValue, FirstValue + 1];
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(int value) => Values.Add(value);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => Errors.Add(error);

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => Completions++;

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Source.Dispose();
    }

    /// <summary>Drives a queue with commands while checking invariants and a reference model.</summary>
    private sealed class QueueRun : IDisposable
    {
        /// <summary>The operations in enqueue order.</summary>
        private readonly List<Op> _ops = [];

        /// <summary>The queue under test.</summary>
        private readonly OperationQueue _queue;

        /// <summary>The concurrency limit.</summary>
        private readonly int _maximum;

        /// <summary>The indexes of operations the model considers started and unfinished.</summary>
        private readonly List<int> _modelActive = [];

        /// <summary>The indexes of operations the model considers pending.</summary>
        private readonly List<int> _modelPending = [];

        /// <summary>The indexes the real queue started since the last check, in start order.</summary>
        private readonly List<int> _startOrder = [];

        /// <summary>Initializes a new instance of the <see cref="QueueRun"/> class.</summary>
        /// <param name="maximum">The concurrency limit.</param>
        private QueueRun(int maximum)
        {
            _maximum = maximum;
            _queue = new(maximum);
        }

        /// <summary>Runs the commands and then completes all work.</summary>
        /// <param name="maximum">The concurrency limit.</param>
        /// <param name="commands">The commands to run.</param>
        /// <param name="allowFactoryThrows">Whether throwing factories are generated.</param>
        /// <param name="compareWithModel">Whether the start order is compared with the reference model.</param>
        /// <returns>A description of the first violation, or null when all invariants held.</returns>
        public static string? Execute(
            int maximum,
            List<(int Kind, int Priority, string? Key, int Pick)> commands,
            bool allowFactoryThrows,
            bool compareWithModel)
        {
            using var run = new QueueRun(maximum);
            foreach (var (kind, priority, key, pick) in commands)
            {
                run.Apply(kind, priority, key, pick, allowFactoryThrows);
                var failure = run.Verify(compareWithModel);
                if (failure is not null)
                {
                    return failure;
                }
            }

            return run.DrainAll(compareWithModel);
        }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose()
        {
            _queue.Dispose();
            foreach (var op in _ops)
            {
                op.Dispose();
            }
        }

        /// <summary>Determines whether the left operation starts before the right one.</summary>
        /// <param name="left">The left operation.</param>
        /// <param name="right">The right operation.</param>
        /// <returns>True when left ranks first.</returns>
        private static bool Ranks(Op left, Op right)
        {
            if (IsUnkeyed(left.Key) != IsUnkeyed(right.Key))
            {
                return IsUnkeyed(left.Key);
            }

            return left.Priority != right.Priority ? left.Priority > right.Priority : left.Index < right.Index;
        }

        /// <summary>Checks one result stream.</summary>
        /// <param name="op">The operation.</param>
        /// <returns>A description of the violation, or null.</returns>
        private static string? VerifyResult(Op op)
        {
            if (op.FactoryCalls > 1)
            {
                return $"op {op.Index} factory ran {op.FactoryCalls} times";
            }

            var terminals = op.Completions + op.Errors.Count;
            if (terminals != (op.Finished ? 1 : 0))
            {
                return $"op {op.Index} produced {terminals} terminal notifications (finished: {op.Finished})";
            }

            if (op.Errors.Count == 1 && !ReferenceEquals(op.Errors[0], op.Raised))
            {
                return $"op {op.Index} surfaced a different exception than the one raised";
            }

            return op.Finished && !op.Values.SequenceEqual(op.ExpectedValues())
                ? $"op {op.Index} values [{string.Join(",", op.Values)}] differ from the source"
                : null;
        }

        /// <summary>Applies one command.</summary>
        /// <param name="kind">The command kind.</param>
        /// <param name="priority">The priority used when enqueueing.</param>
        /// <param name="key">The key used when enqueueing.</param>
        /// <param name="pick">The value used to choose an active operation.</param>
        /// <param name="allowFactoryThrows">Whether throwing factories are generated.</param>
        private void Apply(int kind, int priority, string? key, int pick, bool allowFactoryThrows)
        {
            if (kind < CompleteFirstKind)
            {
                var throws = allowFactoryThrows && kind is >= ThrowingEnqueueFirstKind and <= ThrowingEnqueueLastKind;
                Enqueue(priority, key, throws);
                return;
            }

            var active = _ops.Where(static op => op.Started && !op.Finished).ToList();
            if (active.Count == 0)
            {
                return;
            }

            var target = active[pick % active.Count];
            if (kind == ErrorKind)
            {
                Fail(target);
            }
            else
            {
                Complete(target);
            }
        }

        /// <summary>Enqueues one operation.</summary>
        /// <param name="priority">The priority.</param>
        /// <param name="key">The key.</param>
        /// <param name="throws">Whether the factory throws.</param>
        private void Enqueue(int priority, string? key, bool throws)
        {
            var op = new Op { Index = _ops.Count, Priority = priority, Key = key, ThrowsOnStart = throws };
            _ops.Add(op);
            _modelPending.Add(op.Index);
            var result = _queue.EnqueueObservableOperation(priority, key!, () => Start(op));
            _ = result.Subscribe(op);
        }

        /// <summary>The factory handed to the queue.</summary>
        /// <param name="op">The operation being started.</param>
        /// <returns>The source of the operation.</returns>
        private ReplaySignal<int> Start(Op op)
        {
            op.FactoryCalls++;
            _startOrder.Add(op.Index);
            if (!op.ThrowsOnStart)
            {
                return op.Source;
            }

            var raised = new InvalidOperationException($"factory {op.Index}");
            op.Finished = true;
            op.Raised = raised;
            throw raised;
        }

        /// <summary>Completes an active operation with two values.</summary>
        /// <param name="op">The operation.</param>
        private void Complete(Op op)
        {
            op.Finished = true;
            _ = _modelActive.Remove(op.Index);
            op.Source.OnNext(op.FirstValue);
            op.Source.OnNext(op.FirstValue + 1);
            op.Source.OnCompleted();
        }

        /// <summary>Fails an active operation after one value.</summary>
        /// <param name="op">The operation.</param>
        private void Fail(Op op)
        {
            var raised = new InvalidOperationException($"source {op.Index}");
            op.Finished = true;
            op.Raised = raised;
            _ = _modelActive.Remove(op.Index);
            op.Source.OnNext(op.FirstValue);
            op.Source.OnError(raised);
        }

        /// <summary>Completes every remaining operation and checks nothing was lost.</summary>
        /// <param name="compareWithModel">Whether the model is compared.</param>
        /// <returns>A description of the first violation, or null.</returns>
        private string? DrainAll(bool compareWithModel)
        {
            while (_ops.Find(static op => op.Started && !op.Finished) is { } next)
            {
                Complete(next);
                var failure = Verify(compareWithModel);
                if (failure is not null)
                {
                    return failure;
                }
            }

            foreach (var op in _ops)
            {
                if (!op.Finished)
                {
                    return $"op {op.Index} never ran after everything completed";
                }
            }

            return null;
        }

        /// <summary>Runs the model drain for the current command.</summary>
        /// <returns>The indexes the model starts, in order.</returns>
        private List<int> ModelDrain()
        {
            var started = new List<int>();
            while (_modelActive.Count < _maximum)
            {
                var best = -1;
                foreach (var index in _modelPending)
                {
                    if (IsModelBlocked(_ops[index]))
                    {
                        continue;
                    }

                    if (best < 0 || Ranks(_ops[index], _ops[best]))
                    {
                        best = index;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                _ = _modelPending.Remove(best);
                _modelActive.Add(best);
                started.Add(best);
            }

            return started;
        }

        /// <summary>Determines whether an active operation with the same key blocks the operation.</summary>
        /// <param name="op">The operation.</param>
        /// <returns>True when blocked.</returns>
        private bool IsModelBlocked(Op op) =>
            !IsUnkeyed(op.Key) && _modelActive.Exists(index => _ops[index].Key == op.Key);

        /// <summary>Checks the queue state against the invariants.</summary>
        /// <param name="compareWithModel">Whether the model is compared.</param>
        /// <returns>A description of the first violation, or null.</returns>
        private string? Verify(bool compareWithModel)
        {
            var realStarted = _startOrder.ToList();
            _startOrder.Clear();
            if (compareWithModel)
            {
                // The model drains once per command; the queue drains on enqueue and on completion.
                var modelStarted = ModelDrain();
                if (!modelStarted.SequenceEqual(realStarted))
                {
                    return $"start order [{string.Join(",", realStarted)}] differs from model [{string.Join(",", modelStarted)}]";
                }
            }

            return VerifySlots() ?? VerifyKeys() ?? VerifyConservation() ?? VerifyResults();
        }

        /// <summary>Checks that started operations never exceed the limit.</summary>
        /// <returns>A description of the violation, or null.</returns>
        private string? VerifySlots()
        {
            var active = _ops.Count(static op => op.Started && !op.Finished);
            return active > _maximum ? $"{active} active operations exceed the limit {_maximum}" : null;
        }

        /// <summary>Checks key exclusivity and per-key start order among equal priorities.</summary>
        /// <returns>A description of the violation, or null.</returns>
        private string? VerifyKeys()
        {
            var activeKeys = new HashSet<string>();
            foreach (var op in _ops.Where(static op => op.Started && !op.Finished && !IsUnkeyed(op.Key)))
            {
                if (!activeKeys.Add(op.Key!))
                {
                    return $"two operations with key '{op.Key}' are active";
                }
            }

            foreach (var group in _ops.Where(static op => !IsUnkeyed(op.Key)).GroupBy(static op => (op.Key, op.Priority)))
            {
                var gap = false;
                foreach (var op in group)
                {
                    if (!op.Started)
                    {
                        gap = true;
                    }
                    else if (gap)
                    {
                        return $"op {op.Index} with key '{group.Key.Key}' started ahead of an earlier operation with the same key";
                    }
                }
            }

            return null;
        }

        /// <summary>Checks that free slots are not left idle while runnable work waits.</summary>
        /// <returns>A description of the violation, or null.</returns>
        private string? VerifyConservation()
        {
            var active = _ops.Where(static op => op.Started && !op.Finished).ToList();
            if (active.Count >= _maximum)
            {
                return null;
            }

            foreach (var op in _ops.Where(static op => !op.Started))
            {
                if (IsUnkeyed(op.Key) || !active.Exists(running => running.Key == op.Key))
                {
                    return $"op {op.Index} is runnable but the queue has {_maximum - active.Count} free slots";
                }
            }

            return null;
        }

        /// <summary>Checks each result stream against what its source produced.</summary>
        /// <returns>A description of the violation, or null.</returns>
        private string? VerifyResults()
        {
            foreach (var op in _ops)
            {
                var failure = VerifyResult(op);
                if (failure is not null)
                {
                    return failure;
                }
            }

            return null;
        }
    }
}
