// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace Punchclock.Tests;

/// <summary>Records the notifications of an observable for property tests.</summary>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class SignalRecorder<T> : IObserver<T>
{
    /// <summary>Gets the values received.</summary>
    public List<T> Values { get; } = [];

    /// <summary>Gets the number of completions received.</summary>
    public int Completions { get; private set; }

    /// <summary>Gets the number of errors received.</summary>
    public int Errors { get; private set; }

    /// <summary>Gets or sets the subscription to the watched observable.</summary>
    public IDisposable? Subscription { get; set; }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(T value) => Values.Add(value);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => Errors++;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => Completions++;
}
