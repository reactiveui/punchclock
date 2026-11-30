// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Punchclock.Tests;

/// <summary>Property-based tests for the ordering rules of <see cref="KeyedOperation"/>.</summary>
public partial class KeyedOperationTests
{
    /// <summary>The number of sampled cases for each property.</summary>
    private const int PropertyIterations = 300;

    /// <summary>The smallest generated priority.</summary>
    private const int MinimumPriority = -4;

    /// <summary>The largest generated priority. A narrow range forces frequent priority ties.</summary>
    private const int MaximumPriority = 4;

    /// <summary>The largest generated random order. A narrow range forces frequent random-order ties.</summary>
    private const int MaximumRandomOrder = 3;

    /// <summary>The largest generated operation list size.</summary>
    private const int MaximumOperationCount = 40;

    /// <summary>Gets a generator of operation settings covering null, empty, default and custom keys.</summary>
    private static Gen<(string? Key, int Priority, bool UseRandom, int RandomOrder)> OperationSettings { get; } =
        Gen.Select(
            Gen.OneOf(
                Gen.OneOf(null, string.Empty, OperationQueue.DefaultKey),
                Gen.String.Select(static value => (string?)value)),
            Gen.Int[MinimumPriority, MaximumPriority],
            Gen.Bool,
            Gen.Int[0, MaximumRandomOrder]);

    /// <summary>Verifies that comparing an operation with null always sorts the operation first.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WithNullAndAnySettings_ReturnsPositive(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return OperationSettings.SampleAsync(
            async settings =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Assert.That(Create(settings).CompareTo(null)).IsPositive();
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that an operation compares as equal to itself.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WithSelf_ReturnsZero(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return OperationSettings.SampleAsync(
            async settings =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var operation = Create(settings);
                await Assert.That(operation.CompareTo(operation)).IsEqualTo(0);
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that swapping the operands always flips the sign of the comparison.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WhenOperandsSwap_FlipsSign(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(OperationSettings, OperationSettings).SampleAsync(
            async (left, right) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var forward = Create(left).CompareTo(Create(right));
                var backward = Create(right).CompareTo(Create(left));
                await Assert.That(Math.Sign(forward)).IsEqualTo(-Math.Sign(backward));
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that the comparison matches a simple model of key class, priority and random order.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WithAnyTwoOperations_MatchesOrderingModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Gen.Select(OperationSettings, OperationSettings).SampleAsync(
            async (left, right) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var actual = Math.Sign(Create(left).CompareTo(Create(right)));
                await Assert.That(actual).IsEqualTo(ModelCompare(left, right));
            },
            iter: PropertyIterations);
    }

    /// <summary>Verifies that sorting operations places non-keyed operations first and higher priorities first.</summary>
    /// <param name="cancellationToken">The token used to cancel the test.</param>
    /// <returns>A <see cref="Task" /> representing the asynchronous unit test.</returns>
    [Test]
    public Task CompareTo_WhenSortingOperations_PlacesNonKeyedFirstAndHigherPriorityFirst(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return OperationSettings.Array[0, MaximumOperationCount].SampleAsync(
            async settings =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sorted = settings
                    .Select(static setting => (KeyedOperation)Create(setting))
                    .Order()
                    .ToList();

                for (var i = 1; i < sorted.Count; i++)
                {
                    var previous = sorted[i - 1];
                    var current = sorted[i];
                    await Assert.That(previous.KeyIsDefault || !current.KeyIsDefault).IsTrue();
                    if (previous.KeyIsDefault == current.KeyIsDefault)
                    {
                        await Assert.That(previous.Priority).IsGreaterThanOrEqualTo(current.Priority);
                    }
                }
            },
            iter: PropertyIterations);
    }

    /// <summary>Creates an operation from generated settings.</summary>
    /// <param name="settings">The generated settings.</param>
    /// <returns>The operation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static KeyedOperation<int> Create((string? Key, int Priority, bool UseRandom, int RandomOrder) settings) =>
        CreateOperation(settings.Priority, settings.Key, useRandom: settings.UseRandom, randomOrder: settings.RandomOrder);

    /// <summary>Computes the expected comparison sign from the documented ordering rules.</summary>
    /// <param name="left">The left settings.</param>
    /// <param name="right">The right settings.</param>
    /// <returns>The expected sign of the comparison.</returns>
    private static int ModelCompare(
        (string? Key, int Priority, bool UseRandom, int RandomOrder) left,
        (string? Key, int Priority, bool UseRandom, int RandomOrder) right)
    {
        var leftDefault = string.IsNullOrEmpty(left.Key) || left.Key == OperationQueue.DefaultKey;
        var rightDefault = string.IsNullOrEmpty(right.Key) || right.Key == OperationQueue.DefaultKey;
        if (leftDefault != rightDefault)
        {
            return leftDefault ? -1 : 1;
        }

        if (left.Priority != right.Priority)
        {
            return left.Priority > right.Priority ? -1 : 1;
        }

        return left.UseRandom || right.UseRandom ? Math.Sign(left.RandomOrder.CompareTo(right.RandomOrder)) : 0;
    }
}
