// Copyright (c) 2019-2026 ReactiveUI Association Incorporated. All rights reserved.
// ReactiveUI Association Incorporated licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ReactiveUI.Primitives.Internal;

/// <summary>Polyfill for modern <see cref="ArgumentOutOfRangeException"/> guard helpers on target frameworks that predate them.</summary>
[ExcludeFromCodeCoverage]
internal static class ArgumentOutOfRangeExceptionHelper
{
    /// <summary>Throws when <paramref name="value"/> is negative.</summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    internal static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value >= 0)
        {
            return;
        }

        throw new ArgumentOutOfRangeException(paramName, value, null);
    }

    /// <summary>Throws when <paramref name="value"/> is negative or zero.</summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative or zero.</exception>
    internal static void ThrowIfNegativeOrZero(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value > 0)
        {
            return;
        }

        throw new ArgumentOutOfRangeException(paramName, value, null);
    }

    /// <summary>Throws when <paramref name="value"/> is less than <paramref name="other"/>.</summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="other">The lower bound.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than <paramref name="other"/>.</exception>
    internal static void ThrowIfLessThan(int value, int other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value >= other)
        {
            return;
        }

        throw new ArgumentOutOfRangeException(paramName, value, null);
    }

    /// <summary>Throws when <paramref name="value"/> is less than <paramref name="other"/>.</summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="other">The lower bound.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than <paramref name="other"/>.</exception>
    internal static void ThrowIfLessThan(TimeSpan value, TimeSpan other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value.CompareTo(other) >= 0)
        {
            return;
        }

        throw new ArgumentOutOfRangeException(paramName, value, null);
    }

    /// <summary>Throws when <paramref name="value"/> is less than or equal to <paramref name="other"/>.</summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="other">The lower bound.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than or equal to <paramref name="other"/>.</exception>
    internal static void ThrowIfLessThanOrEqual(TimeSpan value, TimeSpan other, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value > other)
        {
            return;
        }

        throw new ArgumentOutOfRangeException(paramName, value, null);
    }
}
