// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

using ReactiveUI.Primitives.Signals;

namespace Punchclock.Tests;

/// <summary>Property-based tests for the dispatch model of <see cref="OperationQueue"/>.</summary>
public partial class OperationQueueTests
{
    /// <summary>The number of sampled cases for each property.</summary>
    private const int PropertyIterations = 200;

    /// <summary>The largest generated command list size.</summary>
    private const int MaximumCommandCount = 40;

    /// <summary>The largest generated concurrency limit.</summary>
    private const int MaximumConcurrentLimit = 4;

    /// <summary>The smallest narrow priority. A narrow range forces frequent priority ties.</summary>
    private const int NarrowPriorityMinimum = -2;

    /// <summary>The largest narrow priority.</summary>
    private const int NarrowPriorityMaximum = 2;

    /// <summary>The length of the very long hostile key.</summary>
    private const int VeryLongKeyLength = 4000;

    /// <summary>Gets the keys used by generated commands. Repeats weight the small keys so conflicts are common.</summary>
    private static string?[] GeneratedKeys { get; } =
    [
        null,
        string.Empty,
        OperationQueue.DefaultKey,
        "a",
        "a",
        "b",
        "c",
        " ",
        "\t\r\n",
        new string('k', VeryLongKeyLength),
        "ключ✓😀",
    ];

    /// <summary>Gets a generator of priorities that mixes narrow ties with the full integer range.</summary>
    private static Gen<int> PriorityGen { get; } =
        Gen.OneOf(
            Gen.Int[NarrowPriorityMinimum, NarrowPriorityMaximum],
            Gen.OneOf(int.MinValue, int.MaxValue, int.MinValue + 1, int.MaxValue - 1));

    /// <summary>Gets a generator of keys, including null, empty, default and hostile strings.</summary>
    private static Gen<string?> KeyGen { get; } =
        Gen.Int[0, GeneratedKeys.Length - 1].Select(static index => GeneratedKeys[index]);

    /// <summary>Gets a generator of queue commands.</summary>
    private static Gen<(int Kind, int Priority, string? Key, int Pick)> CommandGen { get; } =
        Gen.Select(Gen.Int[0, 9], PriorityGen, KeyGen, Gen.Int[0, 1000]);

    /// <summary>Verifies that a queue run matches a reference model for start order, slots and keys.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task EnqueueAndComplete_WithRandomCommands_MatchesReferenceModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], CommandGen.List[0, MaximumCommandCount]).SampleAsync(
            async (maximum, commands) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var failure = QueueRun.Execute(maximum, commands, allowFactoryThrows: false, compareWithModel: true);
                await Assert.That(failure).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that slots, keys, work conservation and per-key order hold when factories throw and sources error.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task EnqueueAndComplete_WithThrowingFactoriesAndErrors_KeepsQueueInvariants(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(Gen.Int[1, MaximumConcurrentLimit], CommandGen.List[0, MaximumCommandCount]).SampleAsync(
            async (maximum, commands) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var failure = QueueRun.Execute(maximum, commands, allowFactoryThrows: true, compareWithModel: false);
                await Assert.That(failure).IsNull();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that two operations with the same key overlap only when the key is unkeyed.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task Enqueue_WithHostileKeys_SerialisesOnlyKeyedOperations(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(KeyGen, PriorityGen, PriorityGen).SampleAsync(
            async (key, firstPriority, secondPriority) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var started = 0;
                using var queue = new OperationQueue(MaximumConcurrentLimit);
                var first = new ReplaySignal<int>();
                var second = new ReplaySignal<int>();

                _ = queue.EnqueueObservableOperation(firstPriority, key!, () => CountStart(ref started, first));
                _ = queue.EnqueueObservableOperation(secondPriority, key!, () => CountStart(ref started, second));

                var unkeyed = string.IsNullOrEmpty(key) || key == OperationQueue.DefaultKey;
                var startedBeforeCompletion = started;
                first.OnCompleted();
                var startedAfterCompletion = started;
                second.OnCompleted();

                await Assert.That(startedBeforeCompletion).IsEqualTo(unkeyed ? Two : One);
                await Assert.That(startedAfterCompletion).IsEqualTo(Two);
            },
            iter: PropertyIterations);

        static IObservable<int> CountStart(ref int counter, IObservable<int> source)
        {
            counter++;
            return source;
        }
    }
}
