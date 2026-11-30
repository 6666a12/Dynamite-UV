using System.Globalization;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>A bounded scalar expression compiled once to a straight-line postfix program.</summary>
internal sealed class StoryboardParticleFormula
{
    private const int MaxLength = 256;
    private const int MaxOps = 64;
    private const int MaxDepth = 16;
    private readonly Instruction[] _program;

    private StoryboardParticleFormula(Instruction[] program) => _program = program;

    // Every literal, variable, constant, arithmetic operator and function call is one instruction.
    internal int Cost => _program.Length;

    internal static StoryboardParticleFormula Parse(string source, SourcePoint point, string id)
    {
        if (string.IsNullOrEmpty(source))
            throw new StoryboardError("UVSB090", point, id, "Particle formula is empty.");
        if (source.Length > MaxLength)
            throw new StoryboardError("UVSB090", point, id, $"Particle formula exceeds {MaxLength} characters.");
        Span<Instruction> program = stackalloc Instruction[MaxOps];
        var parser = new Parser(source, point, id, program);
        return new(parser.Parse());
    }

    // x/y: pixels relative to the field origin; vx/vy: pixels/s; age/time: seconds
    // since birth / on the media clock, respectively. The integrator applies acceleration limits.
    internal double Evaluate(double x, double y, double vx, double vy, double age, double time)
    {
        Span<double> stack = stackalloc double[MaxOps];
        var count = 0;
        foreach (var instruction in _program)
        {
            switch (instruction.Code)
            {
                case OpCode.Constant: stack[count++] = instruction.Value; break;
                case OpCode.X: stack[count++] = x; break;
                case OpCode.Y: stack[count++] = y; break;
                case OpCode.Vx: stack[count++] = vx; break;
                case OpCode.Vy: stack[count++] = vy; break;
                case OpCode.Age: stack[count++] = age; break;
                case OpCode.Time: stack[count++] = time; break;
                case OpCode.Negate: stack[count - 1] = -stack[count - 1]; break;
                case OpCode.Sin: stack[count - 1] = Math.Sin(stack[count - 1]); break;
                case OpCode.Cos: stack[count - 1] = Math.Cos(stack[count - 1]); break;
                case OpCode.Sqrt: stack[count - 1] = Math.Sqrt(stack[count - 1]); break;
                case OpCode.Abs: stack[count - 1] = Math.Abs(stack[count - 1]); break;
                case OpCode.Clamp:
                {
                    var high = stack[--count];
                    var low = stack[--count];
                    // Reversed or NaN bounds yield NaN without throwing.
                    stack[count - 1] = low <= high ? Math.Clamp(stack[count - 1], low, high) : double.NaN;
                    break;
                }
                default:
                {
                    var right = stack[--count];
                    var left = stack[count - 1];
                    stack[count - 1] = instruction.Code switch
                    {
                        OpCode.Add => left + right,
                        OpCode.Subtract => left - right,
                        OpCode.Multiply => left * right,
                        OpCode.Divide => left / right,
                        OpCode.Min => Math.Min(left, right),
                        OpCode.Max => Math.Max(left, right),
                        _ => throw new InvalidOperationException("Unknown particle formula opcode."),
                    };
                    break;
                }
            }
        }
        // IEEE intermediates are retained: a division by zero yields infinity or NaN, so
        // e.g. min(1/0, 5) is 5, while 1/0 and 0/0 alone both yield the final fallback 0.
        return double.IsFinite(stack[0]) ? stack[0] : 0;
    }

    private enum OpCode : byte
    {
        Constant, X, Y, Vx, Vy, Age, Time, Add, Subtract, Multiply, Divide, Negate,
        Sin, Cos, Sqrt, Abs, Min, Max, Clamp,
    }

    private readonly record struct Instruction(OpCode Code, double Value = 0);

    private ref struct Parser(string source, SourcePoint point, string id, Span<Instruction> program)
    {
        private readonly Span<Instruction> _program = program;
        private int _position;
        private int _count;

        internal Instruction[] Parse()
        {
            ParseSum(0);
            SkipSpace();
            if (_position != source.Length)
                throw Error("Unexpected trailing input.");
            return _program[.._count].ToArray();
        }

        // Sum and product chains loop; only parentheses, call arguments and unary minus nest.
        private void ParseSum(int depth)
        {
            ParseProduct(depth);
            while (true)
            {
                var code = TryTake('+') ? OpCode.Add : TryTake('-') ? OpCode.Subtract : (OpCode?)null;
                if (code is not { } op) return;
                ParseProduct(depth);
                Emit(op);
            }
        }

        private void ParseProduct(int depth)
        {
            ParseUnary(depth);
            while (true)
            {
                var code = TryTake('*') ? OpCode.Multiply : TryTake('/') ? OpCode.Divide : (OpCode?)null;
                if (code is not { } op) return;
                ParseUnary(depth);
                Emit(op);
            }
        }

        private void ParseUnary(int depth)
        {
            if (depth > MaxDepth) throw Error($"Nesting exceeds {MaxDepth} levels.");
            if (TryTake('-'))
            {
                ParseUnary(depth + 1);
                Emit(OpCode.Negate);
            }
            else if (TryTake('('))
            {
                ParseSum(depth + 1);
                Expect(')');
            }
            else if (IsDigit(Peek) || Peek == '.') ParseNumber();
            else if (IsLetter(Peek)) ParseName(depth);
            else throw Error("Expected a number, variable, constant, function call or parenthesized expression.");
        }

        // Invariant decimal syntax: (digits '.' digits? | '.' digits | digits) ([eE] [+-]? digits)?
        private void ParseNumber()
        {
            var start = _position;
            var hasDigits = ReadDigits();
            if (Peek == '.')
            {
                ++_position;
                if (!ReadDigits() && !hasDigits) throw Error("Expected decimal digits.");
            }
            if (Peek is 'e' or 'E')
            {
                ++_position;
                if (Peek is '+' or '-') ++_position;
                if (!ReadDigits()) throw Error("Expected exponent digits.");
            }
            if (!double.TryParse(source.AsSpan(start, _position - start), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
                throw Error("Decimal literal must be finite.");
            Emit(OpCode.Constant, value);
        }

        private void ParseName(int depth)
        {
            var start = _position++;
            while (IsLetter(Peek) || IsDigit(Peek) || Peek == '_') ++_position;
            var name = source.AsSpan(start, _position - start);
            if (TryTake('('))
            {
                var (op, arity) = name switch
                {
                    "sin" => (OpCode.Sin, 1),
                    "cos" => (OpCode.Cos, 1),
                    "sqrt" => (OpCode.Sqrt, 1),
                    "abs" => (OpCode.Abs, 1),
                    "min" => (OpCode.Min, 2),
                    "max" => (OpCode.Max, 2),
                    "clamp" => (OpCode.Clamp, 3),
                    _ => throw Error("Unknown function."),
                };
                ParseSum(depth + 1);
                for (var i = 1; i < arity; ++i)
                {
                    Expect(',');
                    ParseSum(depth + 1);
                }
                Expect(')');
                Emit(op);
                return;
            }
            switch (name)
            {
                case "x": Emit(OpCode.X); break;
                case "y": Emit(OpCode.Y); break;
                case "vx": Emit(OpCode.Vx); break;
                case "vy": Emit(OpCode.Vy); break;
                case "age": Emit(OpCode.Age); break;
                case "time": Emit(OpCode.Time); break;
                case "pi": Emit(OpCode.Constant, Math.PI); break;
                case "tau": Emit(OpCode.Constant, Math.Tau); break;
                default: throw Error("Unknown variable or constant.");
            }
        }

        private void Emit(OpCode code, double value = 0)
        {
            if (_count == MaxOps) throw Error($"Operation count exceeds {MaxOps}.");
            _program[_count++] = new(code, value);
        }

        private bool ReadDigits()
        {
            var start = _position;
            while (IsDigit(Peek)) ++_position;
            return _position != start;
        }

        private bool TryTake(char token)
        {
            SkipSpace();
            if (Peek != token) return false;
            ++_position;
            return true;
        }

        private void Expect(char token)
        {
            if (!TryTake(token)) throw Error($"Expected '{token}'.");
        }

        private char Peek => _position < source.Length ? source[_position] : '\0';
        private void SkipSpace()
        {
            while (Peek is ' ' or '\t' or '\r' or '\n') ++_position;
        }

        private static bool IsDigit(char c) => c is >= '0' and <= '9';
        private static bool IsLetter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
        private StoryboardError Error(string message) => new("UVSB090", point, id,
            $"Particle formula: {message} (character {_position + 1}).");
    }
}
