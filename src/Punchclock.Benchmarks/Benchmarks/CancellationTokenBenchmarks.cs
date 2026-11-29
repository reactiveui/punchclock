// Copyright (c) 2019-2026 ReactiveUI Association Incorporated. All rights reserved.
// ReactiveUI Association Incorporated licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;

namespace Punchclock.Benchmarks;

/// <summary>
/// Benchmarks for CancellationToken fast path optimizations.
/// Compares old vs new behavior when enqueueing with various token types.
/// </summary>[MemoryDiagnoser]
[SimpleJob(RuntimeMoniker.Net462, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.Net80, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.Net10_0, warmupCount: 3, iterationCount: 10)]
[SimpleJob(RuntimeMoniker.NativeAot10_0, id: nameof(RuntimeMoniker.NativeAot10_0), warmupCount: 3, iterationCount: 10)]
[MarkdownExporterAttribute.GitHub]
public class CancellationTokenBenchmarks : IDisposable
{
    /// <summary>The key used by the keyed benchmarks.</summary>
    private const string BenchmarkKey = "bench";

    /// <summary>The value every benchmark operation returns.</summary>
    private const int BenchmarkResult = 42;

    /// <summary>The number of operations in the batch benchmark.</summary>
    private const int BatchOperationCount = 100;

    /// <summary>The queue under test.</summary>
    private OperationQueue? _queue;

    /// <summary>Setup method called before each benchmark.</summary>
    [GlobalSetup]
    public void Setup() => _queue = new(maximumConcurrent: 4);

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Benchmark: Enqueue with CancellationToken.None (fast path).</summary>
    /// <returns>Task for async operation.</returns>
    [Benchmark(Description = "Enqueue with CancellationToken.None")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task EnqueueWithTokenNoneAsync() =>
        _queue!.Enqueue(
            priority: 1,
            key: BenchmarkKey,
            asyncOperation: static () => Task.FromResult(BenchmarkResult),
            token: CancellationToken.None);

    /// <summary>Benchmark: Enqueue with a cancellable token (slow path - unavoidable).</summary>
    /// <returns>Task for async operation.</returns>
    [Benchmark(Description = "Enqueue with cancellable token")]
    public async Task EnqueueWithCancellableTokenAsync()
    {
        using var cts = new CancellationTokenSource();
        await _queue!.Enqueue(
            priority: 1,
            key: BenchmarkKey,
            asyncOperation: static () => Task.FromResult(BenchmarkResult),
            token: cts.Token);
    }

    /// <summary>Benchmark: Enqueue without any token (no cancellation support). Baseline for comparison.</summary>
    /// <returns>Task for async operation.</returns>
    [Benchmark(Baseline = true, Description = "Enqueue without token (baseline)")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task EnqueueWithoutTokenAsync() =>
        _queue!.Enqueue(
            priority: 1,
            key: BenchmarkKey,
            asyncOperation: static () => Task.FromResult(BenchmarkResult));

    /// <summary>Benchmark: Batch enqueue 100 operations with CancellationToken.None. Tests fast path scaling.</summary>
    /// <returns>Task for async operation.</returns>
    [Benchmark(Description = "Batch 100 operations with CancellationToken.None")]
    public async Task BatchEnqueueWithTokenNoneAsync()
    {
        var tasks = new Task<int>[BatchOperationCount];
        for (var i = 0; i < BatchOperationCount; i++)
        {
            var capturedI = i;
            tasks[i] = _queue!.Enqueue(
                priority: 1,
                key: $"bench{capturedI}",
                asyncOperation: () => Task.FromResult(capturedI),
                token: CancellationToken.None);
        }

        await Task.WhenAll(tasks);
    }

    /// <summary>Releases the queue.</summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _queue?.Dispose();
        }
    }
}
