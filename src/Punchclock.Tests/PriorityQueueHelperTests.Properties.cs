// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Punchclock.Tests;

/// <summary>Property-based tests for <see cref="PriorityQueueHelper"/> using randomly generated heaps.</summary>
public partial class PriorityQueueHelperTests
{
    /// <summary>The smallest generated item value.</summary>
    private const int MinimumItem = -1000;

    /// <summary>The largest generated item value.</summary>
    private const int MaximumItem = 1000;

    /// <summary>The largest generated heap size.</summary>
    private const int MaximumHeapSize = 120;

    /// <summary>The number of sampled cases for each property.</summary>
    private const int PropertyIterations = 200;

    /// <summary>
    /// Gets a generator of arrays of distinct items, including empty and single-item arrays.
    /// The helper requires a total ordering, so equal items are not generated.
    /// </summary>
    private static Gen<int[]> ItemArrays { get; } = Gen.Int[MinimumItem, MaximumItem].Array[0, MaximumHeapSize]
        .Select(static items => items.Distinct().ToArray());

    /// <summary>Verifies that building a heap by repeated percolation always yields a valid heap.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Percolate_AfterEachInsert_KeepsHeapProperty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ItemArrays.SampleAsync(
            async source =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var heap = new int[source.Length];
                for (var count = 1; count <= source.Length; count++)
                {
                    heap[count - 1] = source[count - 1];
                    PriorityQueueHelper.Percolate(heap, count - 1, count);
                    await Assert.That(PriorityQueueHelper.VerifyHeapProperty(heap, count)).IsTrue();
                }
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that draining a heap returns every item in ascending order, matching a sort.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Heapify_DrainingRoot_ReturnsItemsInSortedOrder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ItemArrays.SampleAsync(
            async source =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var heap = BuildHeap(source);
                var count = heap.Length;
                var drained = new List<int>(count);

                while (count > 0)
                {
                    drained.Add(heap[0]);
                    count--;
                    heap[0] = heap[count];
                    PriorityQueueHelper.Heapify(heap, 0, count);
                    await Assert.That(PriorityQueueHelper.VerifyHeapProperty(heap, count)).IsTrue();
                }

                await Assert.That(drained.SequenceEqual(source.Order())).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that removing an arbitrary item keeps the heap valid and drops exactly that item.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Percolate_ThenHeapify_AfterRemovingArbitraryItem_KeepsHeapProperty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(ItemArrays.Where(static items => items.Length > 0), Gen.Int[0, MaximumHeapSize]).SampleAsync(
            async (source, indexSeed) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var heap = BuildHeap(source);
                var count = heap.Length;
                var index = indexSeed % count;
                var removed = heap[index];

                count--;
                heap[index] = heap[count];
                PriorityQueueHelper.Percolate(heap, index, count);
                PriorityQueueHelper.Heapify(heap, index, count);

                var expected = source.ToList();
                _ = expected.Remove(removed);

                await Assert.That(PriorityQueueHelper.VerifyHeapProperty(heap, count)).IsTrue();
                await Assert.That(heap.Take(count).Order().SequenceEqual(expected.Order())).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that percolate and heapify leave the array untouched when the index is out of range.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task PercolateAndHeapify_WithOutOfRangeIndex_LeaveItemsUnchanged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(ItemArrays, Gen.Int[0, MaximumHeapSize], Gen.Bool).SampleAsync(
            async (source, offset, negative) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var heap = (int[])source.Clone();
                var index = negative ? -1 - offset : heap.Length + offset;

                PriorityQueueHelper.Percolate(heap, index, heap.Length);
                PriorityQueueHelper.Heapify(heap, index, heap.Length);

                await Assert.That(heap.SequenceEqual(source)).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that a strictly descending array of two or more items is rejected as a heap.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task VerifyHeapProperty_WithDescendingItems_ReturnsFalse(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Int[MinimumItem, MaximumItem].Array[2, MaximumHeapSize]
            .Select(static items => items.Distinct().OrderDescending().ToArray())
            .Where(static items => items.Length >= 2)
            .SampleAsync(
                async descending =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Assert.That(PriorityQueueHelper.VerifyHeapProperty(descending, descending.Length)).IsFalse();
                },
                iter: PropertyIterations);
    }

    /// <summary>Verifies that heaps of zero or one item are always valid, whatever the array holds.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task VerifyHeapProperty_WithAtMostOneItem_ReturnsTrue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(ItemArrays, Gen.Int[0, 1]).SampleAsync(
            async (items, count) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Assert.That(PriorityQueueHelper.VerifyHeapProperty(items, Math.Min(count, items.Length))).IsTrue();
            },
            iter: PropertyIterations);
    }

    /// <summary>Builds a valid heap from the supplied items using repeated percolation.</summary>
    /// <param name="source">The items to insert.</param>
    /// <returns>A heap array containing every source item.</returns>
    private static int[] BuildHeap(int[] source)
    {
        var heap = new int[source.Length];
        for (var count = 1; count <= source.Length; count++)
        {
            heap[count - 1] = source[count - 1];
            PriorityQueueHelper.Percolate(heap, count - 1, count);
        }

        return heap;
    }
}
