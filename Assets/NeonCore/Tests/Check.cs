using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Thrown by `Check` when an assertion fails.</summary>
    public sealed class CheckFailed : Exception
    {
        public CheckFailed(string message) : base(message) { }
    }

    /// <summary>A tiny assertion helper (stands in for XCTest's XCTAssert*; no NUnit needed).</summary>
    public static class Check
    {
        static string With(string what, string message) => string.IsNullOrEmpty(message) ? what : $"{what} — {message}";

        public static void Fail(string message = null) => throw new CheckFailed(With("failed", message));

        public static void True(bool condition, string message = null)
        {
            if (!condition) throw new CheckFailed(With("expected true", message));
        }

        public static void False(bool condition, string message = null)
        {
            if (condition) throw new CheckFailed(With("expected false", message));
        }

        public static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new CheckFailed(With($"expected {Show(expected)}, got {Show(actual)}", message));
        }

        public static void NotEqual<T>(T a, T b, string message = null)
        {
            if (EqualityComparer<T>.Default.Equals(a, b))
                throw new CheckFailed(With($"expected values to differ, both {Show(a)}", message));
        }

        /// <summary>XCTAssertEqual(a, b, accuracy:).</summary>
        public static void Near(double expected, double actual, double accuracy, string message = null)
        {
            if (!(Math.Abs(expected - actual) <= accuracy))
                throw new CheckFailed(With($"expected {expected} ± {accuracy}, got {actual}", message));
        }

        public static void Less(double a, double b, string message = null)
        {
            if (!(a < b)) throw new CheckFailed(With($"expected {a} < {b}", message));
        }

        public static void LessOrEqual(double a, double b, string message = null)
        {
            if (!(a <= b)) throw new CheckFailed(With($"expected {a} <= {b}", message));
        }

        public static void Greater(double a, double b, string message = null)
        {
            if (!(a > b)) throw new CheckFailed(With($"expected {a} > {b}", message));
        }

        public static void GreaterOrEqual(double a, double b, string message = null)
        {
            if (!(a >= b)) throw new CheckFailed(With($"expected {a} >= {b}", message));
        }

        public static void InRange(double value, double low, double high, string message = null)
        {
            if (!(value >= low && value <= high)) throw new CheckFailed(With($"expected {low}...{high}, got {value}", message));
        }

        public static void Null(object value, string message = null)
        {
            if (value != null) throw new CheckFailed(With($"expected null, got {Show(value)}", message));
        }

        public static void NotNull(object value, string message = null)
        {
            if (value == null) throw new CheckFailed(With("expected a value, got null", message));
        }

        /// <summary>XCTUnwrap for nullable structs.</summary>
        public static T Unwrap<T>(T? value, string message = null) where T : struct
        {
            if (value == null) throw new CheckFailed(With("expected a value, got null", message));
            return value.Value;
        }

        static string Show(object o) => o == null ? "null" : o.ToString();
    }
}
