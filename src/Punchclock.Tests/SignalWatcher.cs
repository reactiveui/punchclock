// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Punchclock.Tests;

/// <summary>Creates <see cref="SignalRecorder{T}"/> instances for property tests.</summary>
internal static class SignalWatcher
{
    /// <summary>Subscribes a new recorder to a source.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The observable to watch.</param>
    /// <returns>The recorder.</returns>
    internal static SignalRecorder<T> Watch<T>(IObservable<T> source)
    {
        var recorder = new SignalRecorder<T>();
        recorder.Subscription = source.Subscribe(recorder);
        return recorder;
    }
}
