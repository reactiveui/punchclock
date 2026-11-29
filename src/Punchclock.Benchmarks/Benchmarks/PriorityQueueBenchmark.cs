// Copyright (c) 2019-2026 ReactiveUI Association Incorporated. All rights reserved.
// ReactiveUI Association Incorporated licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using ReactiveUI.Primitives.Core;

namespace Punchclock.Benchmarks;

/// <summary>
/// Benchmarks for PriorityQueue performance across different workload sizes.
/// Tests small (16), medium (100), and large (1000) workloads to measure
/// quaternary heap (4-ary) performance characteristics.
/// </summary>
[MemoryDiagnoser]
[SimpleJob(RuntimeMoniker.Net462, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.Net80, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.Net10_0, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.NativeAot10_0, id: nameof(RuntimeMoniker.NativeAot10_0), warmupCount: 3, iterationCount: 10)]
[MarkdownExporterAttribute.GitHub]
public class PriorityQueueBenchmark
{
    /// <summary>The item count of the small workload.</summary>
    private const int SmallItemCount = 16;

    /// <summary>The item count of the medium workload.</summary>
    private const int MediumItemCount = 100;

    /// <summary>The item count of the large workload.</summary>
    private const int LargeItemCount = 1000;

    /// <summary>The multiplier that spreads generated priorities.</summary>
    private const int PriorityMultiplier = 31;

    /// <summary>The offset added to generated priorities.</summary>
    private const int PriorityOffset = 42;

    /// <summary>The exclusive upper bound of generated priorities.</summary>
    private const int PriorityRange = 100;

    /// <summary>How often the small mixed workload dequeues.</summary>
    private const int SmallDequeueInterval = 4;

    /// <summary>How often the medium mixed workload dequeues.</summary>
    private const int MediumDequeueInterval = 10;

    /// <summary>How often the large mixed workload dequeues.</summary>
    private const int LargeDequeueInterval = 100;

    /// <summary>The small workload data.</summary>
    private TestItem[] _smallData = null!;

    /// <summary>The medium workload data.</summary>
    private TestItem[] _mediumData = null!;

    /// <summary>The large workload data.</summary>
    private TestItem[] _largeData = null!;

    /// <summary>Setup method to generate test data before benchmarks run.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _smallData = CreateData(SmallItemCount);
        _mediumData = CreateData(MediumItemCount);
        _largeData = CreateData(LargeItemCount);
    }

    // === Small Queue (typical Punchclock workload: 4-16 items) ===
    /// <summary>Enqueue 16 items.</summary>
    [Benchmark(Description = "Enqueue 16 items")]
    public void Enqueue_Small()
    {
        var queue = new PriorityQueue<TestItem>();
        foreach (var item in _smallData)
        {
            queue.Enqueue(item);
        }
    }

    /// <summary>Mixed operations (enqueue + dequeue) with 16 items.</summary>
    [Benchmark(Description = "Mixed ops 16 items")]
    public void Mixed_Small()
    {
        var queue = new PriorityQueue<TestItem>();
        for (var i = 0; i < SmallItemCount; i++)
        {
            queue.Enqueue(_smallData[i]);
            if (i % SmallDequeueInterval == 0 && queue.Count > 0)
            {
                _ = queue.Dequeue();
            }
        }
    }

    // === Medium Queue (100 items) ===
    /// <summary>Enqueue 100 items.</summary>
    [Benchmark(Description = "Enqueue 100 items")]
    public void Enqueue_Medium()
    {
        var queue = new PriorityQueue<TestItem>();
        foreach (var item in _mediumData)
        {
            queue.Enqueue(item);
        }
    }

    /// <summary>Mixed operations with 100 items.</summary>
    [Benchmark(Description = "Mixed ops 100 items")]
    public void Mixed_Medium()
    {
        var queue = new PriorityQueue<TestItem>();
        for (var i = 0; i < MediumItemCount; i++)
        {
            queue.Enqueue(_mediumData[i]);
            if (i % MediumDequeueInterval == 0 && queue.Count > 0)
            {
                _ = queue.Dequeue();
            }
        }
    }

    // === Large Queue (1000 items) ===
    /// <summary>Enqueue 1000 items.</summary>
    [Benchmark(Description = "Enqueue 1000 items")]
    public void Enqueue_Large()
    {
        var queue = new PriorityQueue<TestItem>();
        foreach (var item in _largeData)
        {
            queue.Enqueue(item);
        }
    }

    /// <summary>Mixed operations with 1000 items.</summary>
    [Benchmark(Description = "Mixed ops 1000 items")]
    public void Mixed_Large()
    {
        var queue = new PriorityQueue<TestItem>();
        for (var i = 0; i < LargeItemCount; i++)
        {
            queue.Enqueue(_largeData[i]);
            if (i % LargeDequeueInterval == 0 && queue.Count > 0)
            {
                _ = queue.Dequeue();
            }
        }
    }

    /// <summary>Creates a workload of items with spread priorities.</summary>
    /// <param name="count">The number of items to create.</param>
    /// <returns>The generated items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TestItem[] CreateData(int count)
    {
        var items = new TestItem[count];
        for (var index = 0; index < count; index++)
        {
            items[index] = new(((index * PriorityMultiplier) + PriorityOffset) % PriorityRange);
        }

        return items;
    }

    /// <summary>Test item for benchmarking.</summary>
    /// <param name="Priority">The priority value.</param>
    private sealed record TestItem(int Priority) : IComparable<TestItem>
    {
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CompareTo(TestItem? other) => Priority.CompareTo(other?.Priority ?? int.MaxValue);
    }
}
