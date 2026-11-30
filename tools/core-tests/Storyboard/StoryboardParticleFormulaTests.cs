using DynamiteUniverse.Shared.Storyboard;

namespace CoreTests;

internal static class StoryboardParticleFormulaTests
{
    private static readonly SourcePoint Point = new(17, 23);
    private const string Id = "formula-field";

    internal static void Run(Action<bool, string> check)
    {
        var variables = Parse("x - y + vx * vy + age / time");
        check(variables.Cost == 11 && variables.Evaluate(4, 1, -3, 7, 9, 6) == -16.5,
            "UVSB particle formula: variables, precedence and exact postfix instruction cost");
        check(Evaluate("20 / 2 / 5 - 3 - 4") == -5 && Evaluate("-(3 + -2)*4 + 8--2") == 6,
            "UVSB particle formula: left associativity, grouping and unary minus");
        check(Evaluate("\t.5 + 1. + 2E-1\r\n + 5e+1") == 51.7,
            "UVSB particle formula: invariant decimal syntax, exponent and ASCII whitespace");
        check(Math.Abs(Evaluate("sin(pi / 2) + cos(tau) + sqrt(9) + abs(-4) + min(7, 2) + max(1, 5) + clamp(9, -1, 3)") - 19) < 1e-12,
            "UVSB particle formula: named constants and all supported functions");
        check(Evaluate("clamp(-12, -4, 3)") == -4 && Evaluate("clamp(1, -4, 3)") == 1 &&
              Evaluate("clamp(7, 2, 2)") == 2,
            "UVSB particle formula: clamp covers lower, interior and equal-bound cases");

        check(Evaluate("1/0") == 0 && Evaluate("0/0") == 0 && Evaluate("sqrt(-1)") == 0 &&
              Evaluate("1e308 * 1e308") == 0 && Evaluate("clamp(1, 2, -2)") == 0 &&
              Evaluate("clamp(1, sqrt(-2), 2)") == 0 && Parse("x").Evaluate(double.PositiveInfinity, 0, 0, 0, 0, 0) == 0,
            "UVSB particle formula: invalid domains, reversed bounds and nonfinite final values fall back to zero");
        check(Evaluate("min(1/0, 5)") == 5 && Evaluate("max(1/-0, -7)") == -7 &&
              Evaluate("clamp(1/0, -5, 5)") == 5,
            "UVSB particle formula: IEEE infinities (including signed-zero division) may be bounded by later operations");

        var maxOps = "-x" + string.Concat(Enumerable.Repeat("+x", 31));
        var maxDepth = new string('(', 16) + "1" + new string(')', 16);
        check(Parse(maxOps).Cost == 64 && Parse(maxDepth).Cost == 1 && Parse("x".PadLeft(256)).Cost == 1,
            "UVSB particle formula: exact operation, nesting and text boundaries are accepted");
        check(Rejects(null!), "UVSB particle formula: absent source reports UVSB090 at the caller point");
        foreach (var source in new[]
        {
            "", "  ", "x".PadLeft(257), maxOps + "+x", "(" + maxDepth + ")", new string('-', 17) + "1",
            "sin(" + maxDepth + ")", "sqrt()", "sin(1, 2)", "clamp(1, 2)", "min(1,,2)", "max(1,)", "(1",
            "1e309", "1e-", "NaN", "Infinity", "x.y", "1,5", "x^2", "+1", "2x", "y x", "x=0", "x\0", "X",
            "x\u00a0+ y", "１２", "pow(2, 4)", "pi(0)", "1/*2*/", "0xFF",
        })
            check(Rejects(source), $"UVSB particle formula: UVSB090 with caller point and id for '{source.Replace("\0", "\\0")}'");

        // Warm up before measuring; the immutable compiled program uses only a stack buffer on the hot path.
        var sum = 0d;
        for (var i = 0; i < 1000; ++i) sum += variables.Evaluate(i, 1, 2, 3, 4, 2);
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; ++i) sum += variables.Evaluate(i, 1, 2, 3, 4, 2);
        check(GC.GetAllocatedBytesForCurrentThread() == start && sum == 1_013_000,
            "UVSB particle formula: repeated evaluation is deterministic and allocation-free");
    }

    private static StoryboardParticleFormula Parse(string source) => StoryboardParticleFormula.Parse(source, Point, Id);

    private static double Evaluate(string source) => Parse(source).Evaluate(0, 0, 0, 0, 0, 0);

    private static bool Rejects(string source)
    {
        try { Parse(source); }
        catch (StoryboardError error)
        {
            return error.Diagnostic("forces.uvsb") is { Code: "UVSB090", Line: 17, Column: 23, ObjectId: Id };
        }
        return false;
    }
}
