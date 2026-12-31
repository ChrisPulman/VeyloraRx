// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Calculation;

namespace VeyloraRx.Calculation.Tests;

/// <summary>Calculator behavior tests.</summary>
public class CalculatorTests
{
    /// <summary>Checks arithmetic and functions.</summary>
    /// <param name="expression">Input expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("1 + 2 * 3", 7)]
    [Arguments("(1 + 2) * 3", 9)]
    [Arguments("10 - 6 / 2", 7)]
    [Arguments("-2^2", -4)]
    [Arguments("2^-2", 0.25)]
    [Arguments("2^3^2", 512)]
    [Arguments("+20% + 50%%", 0.205)]
    [Arguments("1.5e+2 + .5E-1", 150.05)]
    [Arguments("1e2", 100)]
    [Arguments("ABS(-2) + sqrt(9)", 5)]
    [Arguments("sin(0) + cos(0) + tan(0)", 1)]
    [Arguments("ln(e) + log(100)", 3)]
    [Arguments("floor(1.9) + ceil(1.1) + round(2.5)", 5)]
    [Arguments("pi / PI", 1)]
    public async Task EvaluatesExpressions(string expression, double expected)
    {
        var success = Calculator.TryEvaluate(expression, out var value);
        await Assert.That(success).IsTrue();
        const double Tolerance = 1e-10;
        await Assert.That(Math.Abs(value - expected) < Tolerance).IsTrue();
    }

    /// <summary>Checks malformed and non-finite results.</summary>
    /// <param name="expression">Input expression.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments("1 +")]
    [Arguments("1 -")]
    [Arguments("1 *")]
    [Arguments("1 /")]
    [Arguments("1 / 0")]
    [Arguments("2^")]
    [Arguments("(")]
    [Arguments("(1")]
    [Arguments("1)")]
    [Arguments("sqrt")]
    [Arguments("sqrt(")]
    [Arguments("sqrt(1")]
    [Arguments("unknown(1)")]
    [Arguments("1.2.3")]
    [Arguments("1e+")]
    [Arguments("1e")]
    [Arguments("1 2")]
    [Arguments("sqrt(-1)")]
    [Arguments("1e999")]
    [Arguments("0^-1")]
    public async Task RejectsInvalidExpressions(string expression)
    {
        var success = Calculator.TryEvaluate(expression, out var value);
        await Assert.That(success).IsFalse();
        await Assert.That(value).IsEqualTo(0);
    }

    /// <summary>Checks the nesting bound.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task LimitsNesting()
    {
        const int Nesting = 129;
        var expression = $"{new string('(', Nesting)}1{new string(')', Nesting)}";
        await Assert.That(Calculator.TryEvaluate(expression, out _)).IsFalse();
    }

    /// <summary>Checks steady-state managed allocation.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DoesNotAllocateAfterWarmup()
    {
        const string Expression = "sqrt(9) + 2^3 * 50%";
        const int Iterations = 100;
        for (var i = 0; i < Iterations; i++)
        {
            _ = Calculator.TryEvaluate(Expression, out _);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            _ = Calculator.TryEvaluate(Expression, out _);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0);
    }
}
