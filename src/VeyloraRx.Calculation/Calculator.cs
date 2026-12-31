// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace VeyloraRx.Calculation;

/// <summary>Evaluates invariant-culture arithmetic expressions without allocating.</summary>
public static class Calculator
{
    /// <summary>Evaluates an expression containing numbers, arithmetic, percentages and functions.</summary>
    /// <param name="expression">The expression to evaluate.</param>
    /// <param name="value">The finite result, or zero on failure.</param>
    /// <returns>Whether the complete expression evaluated successfully.</returns>
    /// <remarks>
    /// Operators are +, -, *, /, ^ and postfix %. Power is right-associative and
    /// binds more tightly than a leading sign. Percent divides its operand by 100.
    /// Constants pi and e and unary functions abs, sqrt, sin, cos, tan, ln, log,
    /// floor, ceil and round are case-insensitive. Trigonometric arguments are radians.
    /// Nested expressions are limited to 128 levels. Non-finite results are rejected.
    /// </remarks>
    public static bool TryEvaluate(ReadOnlySpan<char> expression, out double value)
    {
        var parser = new Parser(expression);
        if (parser.TryExpression(0, out var result) && parser.AtEnd && double.IsFinite(result))
        {
            value = result;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Tracks a bounded recursive descent over the input span.</summary>
    /// <param name="text">The input expression.</param>
    private ref struct Parser(ReadOnlySpan<char> text)
    {
        /// <summary>Maximum nesting level.</summary>
        private const int MaxDepth = 128;

        /// <summary>Percent denominator.</summary>
        private const double PercentDivisor = 100;

        /// <summary>The input expression.</summary>
        private readonly ReadOnlySpan<char> _text = text;

        /// <summary>The next input position.</summary>
        private int _position;

        /// <summary>Gets whether only whitespace remains.</summary>
        public bool AtEnd
        {
            get
            {
                SkipWhitespace();
                return _position == _text.Length;
            }
        }

        /// <summary>Parses addition and subtraction.</summary>
        /// <param name="depth">Nesting depth.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        public bool TryExpression(int depth, out double value)
        {
            if (!TryTerm(depth, out value))
            {
                return false;
            }

            while (true)
            {
                if (Take('+'))
                {
                    if (!TryTerm(depth, out var right))
                    {
                        return false;
                    }

                    value += right;
                }
                else if (Take('-'))
                {
                    if (!TryTerm(depth, out var right))
                    {
                        return false;
                    }

                    value -= right;
                }
                else
                {
                    return true;
                }
            }
        }

        /// <summary>Applies a known unary function.</summary>
        /// <param name="name">Function name.</param>
        /// <param name="argument">Function argument.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether the function is known.</returns>
        private static bool TryFunction(ReadOnlySpan<char> name, double argument, out double value)
        {
            if (name.Equals("abs", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Abs(argument);
                return true;
            }

            if (name.Equals("sqrt", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Sqrt(argument);
                return true;
            }

            if (name.Equals("sin", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Sin(argument);
                return true;
            }

            if (name.Equals("cos", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Cos(argument);
                return true;
            }

            if (name.Equals("tan", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Tan(argument);
                return true;
            }

            return TryOtherFunction(name, argument, out value);
        }

        /// <summary>Applies the remaining unary functions.</summary>
        /// <param name="name">Function name.</param>
        /// <param name="argument">Function argument.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether the function is known.</returns>
        private static bool TryOtherFunction(ReadOnlySpan<char> name, double argument, out double value)
        {
            if (name.Equals("ln", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Log(argument);
                return true;
            }

            if (name.Equals("log", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Log10(argument);
                return true;
            }

            if (name.Equals("floor", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Floor(argument);
                return true;
            }

            if (name.Equals("ceil", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Ceiling(argument);
                return true;
            }

            if (name.Equals("round", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.Round(argument);
                return true;
            }

            value = 0;
            return false;
        }

        /// <summary>Parses multiplication and division.</summary>
        /// <param name="depth">Nesting depth.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        private bool TryTerm(int depth, out double value)
        {
            if (!TryUnary(depth, out value))
            {
                return false;
            }

            while (true)
            {
                if (Take('*'))
                {
                    if (!TryUnary(depth, out var right))
                    {
                        return false;
                    }

                    value *= right;
                }
                else if (Take('/'))
                {
                    if (!TryUnary(depth, out var right) || right == 0)
                    {
                        return false;
                    }

                    value /= right;
                }
                else
                {
                    return true;
                }
            }
        }

        /// <summary>Parses signs, powers and percentages.</summary>
        /// <param name="depth">Nesting depth.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        private bool TryUnary(int depth, out double value)
        {
            value = 0;
            if (depth >= MaxDepth)
            {
                return false;
            }

            if (Take('+'))
            {
                return TryUnary(depth + 1, out value);
            }

            if (Take('-'))
            {
                var success = TryUnary(depth + 1, out value);
                value = -value;
                return success;
            }

            if (!TryPrimary(depth, out value))
            {
                return false;
            }

            while (Take('%'))
            {
                value /= PercentDivisor;
            }

            if (Take('^'))
            {
                if (!TryUnary(depth + 1, out var exponent))
                {
                    return false;
                }

                value = Math.Pow(value, exponent);
            }

            return true;
        }

        /// <summary>Parses a number, identifier or parenthesized expression.</summary>
        /// <param name="depth">Nesting depth.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        private bool TryPrimary(int depth, out double value)
        {
            value = 0;
            if (Take('('))
            {
                return TryExpression(depth + 1, out value) && Take(')');
            }

            SkipWhitespace();
            var start = _position;
            while (_position < _text.Length && char.IsAsciiLetter(_text[_position]))
            {
                _position++;
            }

            return _position != start ? TryIdentifier(_text[start.._position], depth, out value) : TryNumber(start, out value);
        }

        /// <summary>Parses a constant or function call.</summary>
        /// <param name="name">Identifier.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        private bool TryIdentifier(ReadOnlySpan<char> name, int depth, out double value)
        {
            value = 0;
            if (name.Equals("pi", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.PI;
                return true;
            }

            if (name.Equals("e", StringComparison.OrdinalIgnoreCase))
            {
                value = Math.E;
                return true;
            }

            return Take('(') && TryExpression(depth + 1, out var argument) && Take(')') && TryFunction(name, argument, out value);
        }

        /// <summary>Parses an invariant decimal number and optional exponent.</summary>
        /// <param name="start">Start position.</param>
        /// <param name="value">Result.</param>
        /// <returns>Whether parsing succeeded.</returns>
        private bool TryNumber(int start, out double value)
        {
            while (_position < _text.Length && (char.IsAsciiDigit(_text[_position]) || _text[_position] == '.'))
            {
                _position++;
            }

            ScanExponent();
            return double.TryParse(_text[start.._position], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>Consumes an optional decimal exponent.</summary>
        private void ScanExponent()
        {
            if (_position >= _text.Length || (_text[_position] != 'e' && _text[_position] != 'E'))
            {
                return;
            }

            _position++;
            if (_position < _text.Length && (_text[_position] == '+' || _text[_position] == '-'))
            {
                _position++;
            }

            while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
            {
                _position++;
            }
        }

        /// <summary>Consumes a character after optional whitespace.</summary>
        /// <param name="character">Character to consume.</param>
        /// <returns>Whether the character was found.</returns>
        private bool Take(char character)
        {
            SkipWhitespace();
            if (_position >= _text.Length || _text[_position] != character)
            {
                return false;
            }

            _position++;
            return true;
        }

        /// <summary>Advances past whitespace.</summary>
        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
        }
    }
}
