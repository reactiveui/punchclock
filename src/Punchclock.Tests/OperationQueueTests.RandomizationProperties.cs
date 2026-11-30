// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

using ReactiveUI.Primitives.Signals;

namespace Punchclock.Tests;

/// <summary>Property-based tests for seeded equal-priority randomisation in <see cref="OperationQueue"/>.</summary>
public partial class OperationQueueTests
{
    /// <summary>The largest generated batch size.</summary>
    private const int MaximumBatchSize = 30;

    /// <summary>Gets a generator of seeds that always includes the extremes.</summary>
    private static Gen<int> SeedGen =>
        Gen.OneOf(Gen.Const(int.MinValue), Gen.Const(0), Gen.Const(int.MaxValue), Gen.Int);

    /// <summary>Gets a generator of batches of enqueue requests.</summary>
    private static Gen<List<(int Priority, string? Key)>> BatchGen =>
        Gen.Select(Gen.Int[NarrowPriorityMinimum, NarrowPriorityMaximum], KeyGen).List[0, MaximumBatchSize];

    /// <summary>Verifies that the same seed and batch always give the same start order.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithSameSeedAndBatch_StartsInTheSameOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(SeedGen, BatchGen).SampleAsync(
            async (seed, batch) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var first = RunBatch(randomize: true, seed, batch);
                var second = RunBatch(randomize: true, seed, batch);
                await Assert.That(second.SequenceEqual(first)).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that every enqueued operation starts exactly once for any seed.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomisation_StartsEveryOperationOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(SeedGen, BatchGen).SampleAsync(
            async (seed, batch) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var order = RunBatch(randomize: true, seed, batch);
                await Assert.That(order.Order().SequenceEqual(Enumerable.Range(0, batch.Count))).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that unseeded randomisation still starts every operation once and keeps priority and key order.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithUnseededRandomisation_StartsEveryOperationOnceInPriorityOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return BatchGen.SampleAsync(
            async batch =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var order = RunBatch(randomize: true, seed: null, batch);
                await Assert.That(order.Order().SequenceEqual(Enumerable.Range(0, batch.Count))).IsTrue();
                await Assert.That(FindClassOrPriorityViolation(order, batch)).IsNull();
                await Assert.That(FindSameKeyViolation(order, batch)).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that randomisation never lets a lower priority or a keyed operation jump ahead.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomisation_KeepsPriorityAndKeyClassOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(SeedGen, BatchGen).SampleAsync(
            async (seed, batch) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var order = RunBatch(randomize: true, seed, batch);
                var violation = FindClassOrPriorityViolation(order, batch);
                await Assert.That(violation).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that equal-priority operations sharing a key start in enqueue order even when randomised.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithRandomisation_KeepsSameKeyOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(SeedGen, BatchGen).SampleAsync(
            async (seed, batch) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var order = RunBatch(randomize: true, seed, batch);
                var violation = FindSameKeyViolation(order, batch);
                await Assert.That(violation).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that the seed has no effect when randomisation is off.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithoutRandomisation_IgnoresTheSeed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(SeedGen, SeedGen, BatchGen).SampleAsync(
            async (firstSeed, secondSeed, batch) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expected = Enumerable.Range(0, batch.Count)
                    .OrderBy(index => IsUnkeyed(batch[index].Key) ? 0 : 1)
                    .ThenByDescending(index => batch[index].Priority)
                    .ThenBy(static index => index)
                    .ToList();

                await Assert.That(RunBatch(randomize: false, firstSeed, batch).SequenceEqual(expected)).IsTrue();
                await Assert.That(RunBatch(randomize: false, secondSeed, batch).SequenceEqual(expected)).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Enqueues a batch while paused, resumes a single-slot queue and records the start order.</summary>
    /// <param name="randomize">Whether equal priorities are randomised.</param>
    /// <param name="seed">The seed.</param>
    /// <param name="batch">The enqueue requests.</param>
    /// <returns>The enqueue indexes in the order they started.</returns>
    private static List<int> RunBatch(bool randomize, int? seed, List<(int Priority, string? Key)> batch)
    {
        using var queue = new OperationQueue(1, randomize, seed);
        var order = new List<int>();
        var sources = new List<ReplaySignal<int>>();
        var pause = queue.PauseQueue();
        for (var i = 0; i < batch.Count; i++)
        {
            var index = i;
            var source = new ReplaySignal<int>();
            sources.Add(source);
            _ = queue.EnqueueObservableOperation(
                batch[i].Priority,
                batch[i].Key!,
                () =>
                {
                    order.Add(index);
                    return source;
                });
        }

        pause.Dispose();
        for (var done = 0; done < order.Count; done++)
        {
            sources[order[done]].OnCompleted();
        }

        foreach (var source in sources)
        {
            source.Dispose();
        }

        return order;
    }

    /// <summary>Finds an operation that started ahead of one it must follow by key class or priority.</summary>
    /// <param name="order">The start order.</param>
    /// <param name="batch">The enqueue requests.</param>
    /// <returns>A description of the violation, or null.</returns>
    private static string? FindClassOrPriorityViolation(List<int> order, List<(int Priority, string? Key)> batch)
    {
        for (var position = 1; position < order.Count; position++)
        {
            var previous = batch[order[position - 1]];
            var current = batch[order[position]];
            var previousUnkeyed = IsUnkeyed(previous.Key);
            var currentUnkeyed = IsUnkeyed(current.Key);
            if (!previousUnkeyed && currentUnkeyed)
            {
                return $"unkeyed op {order[position]} started after keyed op {order[position - 1]}";
            }

            if (previousUnkeyed == currentUnkeyed && current.Priority > previous.Priority)
            {
                return $"op {order[position]} with priority {current.Priority} started after op {order[position - 1]} with priority {previous.Priority}";
            }
        }

        return null;
    }

    /// <summary>Finds equal-priority operations with the same key that started out of enqueue order.</summary>
    /// <param name="order">The start order.</param>
    /// <param name="batch">The enqueue requests.</param>
    /// <returns>A description of the violation, or null.</returns>
    private static string? FindSameKeyViolation(List<int> order, List<(int Priority, string? Key)> batch)
    {
        var lastIndex = new Dictionary<(string, int), int>();
        foreach (var index in order)
        {
            var (priority, key) = batch[index];
            if (IsUnkeyed(key))
            {
                continue;
            }

            var slot = (key!, priority);
            if (lastIndex.TryGetValue(slot, out var previous) && previous > index)
            {
                return $"op {index} with key '{key}' started after op {previous}";
            }

            lastIndex[slot] = index;
        }

        return null;
    }
}
