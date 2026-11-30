// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#if REACTIVE_SHIM

namespace Punchclock.Reactive;
#else

namespace Punchclock;
#endif

/// <summary>Typed operation that can be enqueued in an <see cref="OperationQueue"/>. Wraps a user-provided function that returns an observable of <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The type of value produced by this operation.</typeparam>
internal sealed class KeyedOperation<T> : KeyedOperation
{
    /// <summary>Gets the function that produces the observable result for this operation.</summary>
    /// <value>
    /// A function that returns an <see cref="IObservable{T}"/> when invoked, or null if not set.
    /// </value>
    internal Func<IObservable<T>>? Func { get; init; }

    /// <summary>
    /// Gets the replay subject that multicasts the operation result to all subscribers.
    /// Results are cached so late subscribers receive the same values.
    /// </summary>
    /// <value>
    /// A <see cref="ReplaySignal{T}"/> that replays all emitted values to new subscribers.
    /// </value>
    internal ReplaySignal<T> Result { get; } = new();

    /// <inheritdoc />
    internal override void CompleteResult() => Result.OnCompleted();

    /// <summary>
    /// Evaluates the operation function and multicasts the result through <see cref="Result"/>.
    /// Respects early cancellation and the cancellation signal.
    /// </summary>
    /// <returns>
    /// An observable of <see cref="Unit"/> that completes when the operation finishes.
    /// Returns an empty observable if the function is null or the operation was cancelled early.
    /// </returns>
    internal override IObservable<Unit> EvaluateFunc()
    {
        Started = true;
        if (Func is null)
        {
            return Signal.None<Unit>();
        }

        if (CancelledEarly)
        {
            // Same outcome as cancelling a running operation: the result completes without further values.
            Result.OnCompleted();
            return Signal.None<Unit>();
        }

        var signal = CancelSignal ?? Signal.None<Unit>();
        IObservable<T> source;
        try
        {
            source = Func();
        }
        catch (Exception ex)
        {
            // Subscribers of Result would otherwise wait forever; the queue still releases the slot via the rethrow.
            Result.OnError(ex);
            throw;
        }

        var ret = source.TakeUntil(signal).Multicast(Result);
        _ = ret.Connect();

        return ret.Map(static _ => Unit.Default);
    }
}
