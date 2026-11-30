// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

using ReactiveUI.Primitives.Signals;

using static Punchclock.Tests.SignalWatcher;
#if REACTIVE_SHIM_TESTS
using Unit = System.Reactive.Unit;
#else
using Unit = ReactiveUI.Primitives.RxVoid;
#endif

namespace Punchclock.Tests;

/// <summary>Property-based tests for wide priorities, key classification, evaluation and disposal of <see cref="KeyedOperation"/>.</summary>
public partial class KeyedOperationTests
{
    /// <summary>The largest generated source length.</summary>
    private const int MaximumSourceLength = 20;

    /// <summary>The largest number of repeated disposals.</summary>
    private const int MaximumDisposals = 3;

    /// <summary>The smallest generated narrow tie-break priority.</summary>
    private const int TransitivityMinimumPriority = -1;

    /// <summary>The largest generated narrow tie-break priority.</summary>
    private const int TransitivityMaximumPriority = 1;

    /// <summary>Gets a generator of priorities that mixes the integer extremes with values around zero.</summary>
    private static Gen<int> WidePriorityGen =>
        Gen.OneOf(Gen.Int, Gen.OneOf(int.MinValue, int.MaxValue, 0, -1, 1, int.MinValue + 1, int.MaxValue - 1));

    /// <summary>Gets a generator of keys that includes near misses of the default key.</summary>
    private static Gen<string?> DefaultKeyLookalikeGen =>
        Gen.OneOf(
            Gen.OneOf(null, string.Empty, OperationQueue.DefaultKey, "__none__", "__NONE_", "__NONE__ ", " __NONE__", "x__NONE__", "__NONE__x", " "),
            Gen.String.Select(static value => (string?)value));

    /// <summary>Verifies that wide priority ranges still match the ordering model.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WithFullPriorityRange_MatchesOrderingModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = Gen.Select(DefaultKeyLookalikeGen, WidePriorityGen, Gen.Bool, Gen.Int[0, MaximumRandomOrder]);
        return Gen.Select(settings, settings).SampleAsync(
            async (left, right) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var leftOperation = Create(left);
                using var rightOperation = Create(right);
                await Assert.That(Math.Sign(leftOperation.CompareTo(rightOperation))).IsEqualTo(ModelCompare(left, right));
                await Assert.That(Math.Sign(rightOperation.CompareTo(leftOperation))).IsEqualTo(-ModelCompare(left, right));
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that comparison is transitive and equality is an equivalence when every operation shares one tie-break flag.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WithSharedTiebreakFlag_IsTransitive(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = Gen.Select(
            Gen.OneOf(null, string.Empty, "a", "b"),
            Gen.Int[TransitivityMinimumPriority, TransitivityMaximumPriority],
            Gen.Int[0, MaximumRandomOrder]);
        return Gen.Select(Gen.Bool, settings, settings, settings).SampleAsync(
            async (useRandom, first, second, third) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var a = CreateOperation(first.Item2, first.Item1, useRandom: useRandom, randomOrder: first.Item3);
                using var b = CreateOperation(second.Item2, second.Item1, useRandom: useRandom, randomOrder: second.Item3);
                using var c = CreateOperation(third.Item2, third.Item1, useRandom: useRandom, randomOrder: third.Item3);

                var ab = Math.Sign(a.CompareTo(b));
                var bc = Math.Sign(b.CompareTo(c));
                var ac = Math.Sign(a.CompareTo(c));
                if (ab <= 0 && bc <= 0)
                {
                    await Assert.That(ac).IsLessThanOrEqualTo(0);
                }

                if (ab == 0 && bc == 0)
                {
                    await Assert.That(ac).IsEqualTo(0);
                }

                if (ab == 0)
                {
                    await Assert.That(ac).IsEqualTo(bc);
                }
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that only null, empty and the ordinal default key count as the default key.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task KeyIsDefault_WithAnyKey_IsTrueOnlyForNullEmptyAndDefaultKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return DefaultKeyLookalikeGen.SampleAsync(
            async key =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var operation = CreateOperation(0, key);
                var expected = key is null || key.Length == 0 || string.Equals(key, OperationQueue.DefaultKey, StringComparison.Ordinal);
                await Assert.That(operation.KeyIsDefault).IsEqualTo(expected);
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that the result of EvaluateFunc equals the source truncated at the cancel point.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task EvaluateFunc_WithRandomSourceAndCancelPoint_MatchesTakeModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int.List[0, MaximumSourceLength], Gen.Int[0, MaximumSourceLength + 1]).SampleAsync(
            async (values, cancelPoint) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cancelAt = cancelPoint > values.Count ? (int?)null : cancelPoint;
                var source = new ReplaySignal<int>();
                var cancel = new ReplaySignal<Unit>();
                using var operation = CreateOperation(0, "k", func: () => source, cancelSignal: cancel);
                var units = Watch(operation.EvaluateFunc());
                var early = Watch(operation.Result);

                for (var i = 0; i < values.Count; i++)
                {
                    if (cancelAt == i)
                    {
                        cancel.OnNext(Unit.Default);
                    }

                    source.OnNext(values[i]);
                }

                if (cancelAt == values.Count)
                {
                    cancel.OnNext(Unit.Default);
                }

                source.OnCompleted();
                var late = Watch(operation.Result);
                var expected = values.Take(cancelAt ?? values.Count).ToList();

                await Assert.That(early.Values.SequenceEqual(expected)).IsTrue();
                await Assert.That(late.Values.SequenceEqual(expected)).IsTrue();
                await Assert.That(units.Values.Count).IsEqualTo(expected.Count);
                await Assert.That(units.Completions).IsEqualTo(1);
                await Assert.That(early.Completions).IsEqualTo(1);
                await Assert.That(late.Completions).IsEqualTo(1);
                source.Dispose();
                cancel.Dispose();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that an error at a random position surfaces after the values before it, for early and late subscribers.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task EvaluateFunc_WhenSourceErrors_ReplaysValuesThenTheError(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Int.List[0, MaximumSourceLength].SampleAsync(
            async values =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var source = new ReplaySignal<int>();
                using var operation = CreateOperation(0, null, func: () => source);
                var units = Watch(operation.EvaluateFunc());
                var early = Watch(operation.Result);
                foreach (var value in values)
                {
                    source.OnNext(value);
                }

                source.OnError(new InvalidOperationException("source failed"));
                var late = Watch(operation.Result);

                await Assert.That(early.Values.SequenceEqual(values)).IsTrue();
                await Assert.That(late.Values.SequenceEqual(values)).IsTrue();
                await Assert.That(early.Errors).IsEqualTo(1);
                await Assert.That(late.Errors).IsEqualTo(1);
                await Assert.That(units.Errors).IsEqualTo(1);
                source.Dispose();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that an early-cancelled or function-less operation completes empty without calling the factory.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task EvaluateFunc_WhenCancelledEarlyOrWithoutFunction_CompletesEmptyAndSkipsFactory(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Bool, WidePriorityGen, DefaultKeyLookalikeGen).SampleAsync(
            async (withoutFunction, priority, key) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var calls = 0;
                using var operation = new KeyedOperation<int>
                {
                    Priority = priority,
                    Key = key,
                    Func = withoutFunction ? null : () =>
                    {
                        calls++;
                        return Signal.Emit(DefaultValue);
                    },
                    CancelledEarly = !withoutFunction,
                };
                var units = Watch(operation.EvaluateFunc());

                await Assert.That(units.Values).IsEmpty();
                await Assert.That(units.Completions).IsEqualTo(1);
                await Assert.That(calls).IsEqualTo(0);
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that disposing releases the cancel subscription, however many times it is called.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Dispose_WithCancelSubscription_ReleasesItAndNeverThrows(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Bool, Gen.Int[1, MaximumDisposals]).SampleAsync(
            async (hasSubscription, disposals) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var subscription = new CountingDisposable();
                var operation = new KeyedOperation<int> { CancelSubscription = hasSubscription ? subscription : null };
                for (var i = 0; i < disposals; i++)
                {
                    operation.Dispose();
                }

                await Assert.That(subscription.Count).IsEqualTo(hasSubscription ? disposals : 0);
            },
            iter: PropertyIterations);
    }

    /// <summary>Counts how many times it was disposed.</summary>
    private sealed class CountingDisposable : IDisposable
    {
        /// <summary>Gets the number of disposals.</summary>
        public int Count { get; private set; }

        /// <inheritdoc />
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Count++;
    }
}
