using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

internal static class StoryboardParticleMotion
{
    internal static ParticleState At(ParticleType type, ParticleState initial, double birth, double age)
    {
        if (age == 0) return initial;
        var spec = type.Spec;
        if (spec.Fields.Length == 0)
        {
            var (velocityTime, accelerationTime) = MotionFactors(age, spec.Drag);
            var decay = Math.Exp(-spec.Drag * age);
            return new(initial.X + initial.Vx * velocityTime + type.Acceleration.X * accelerationTime,
                initial.Y + initial.Vy * velocityTime + type.Acceleration.Y * accelerationTime,
                initial.Vx * decay + type.Acceleration.X * velocityTime,
                initial.Vy * decay + type.Acceleration.Y * velocityTime);
        }
        // Anchored to each birth, not to the host's frame sequence. Midpoint integration
        // samples the timestep twice; only the final partial step varies with the requested time.
        const double rate = ParticleGraph.ForceStepsPerSecond;
        const double step = 1d / rate;
        var count = (int)Math.Floor(age * rate);
        var current = initial;
        for (var i = 0; i < count; i++) current = Advance(type, current, birth, i * step, step);
        var start = count * step;
        return age > start ? Advance(type, current, birth, start, age - start) : current;
    }

    private static ParticleState Advance(ParticleType type, ParticleState current, double birth, double age, double step)
    {
        var half = step * .5;
        var startAcceleration = AccelerationAt(type, current, birth, age);
        var middle = new ParticleState(current.X + current.Vx * half, current.Y + current.Vy * half,
            current.Vx + startAcceleration.X * half, current.Vy + startAcceleration.Y * half);
        var acceleration = AccelerationAt(type, middle, birth, age + half);
        return new(current.X + middle.Vx * step, current.Y + middle.Vy * step,
            current.Vx + acceleration.X * step, current.Vy + acceleration.Y * step);
    }

    private static (double X, double Y) AccelerationAt(ParticleType type, ParticleState state, double birth, double age)
    {
        const double limit = 32_768;
        var seconds = birth + age;
        var ax = 0d;
        var ay = 0d;
        foreach (var field in type.Spec.Fields)
        {
            if (seconds < field.From || seconds >= field.Until || field.Strength == 0) continue;
            var x = state.X - field.Center.X;
            var y = state.Y - field.Center.Y;
            if (field.Radius is { } radius && x * x + y * y >= (double)radius * radius) continue;
            ax += Math.Clamp(field.Ax.Evaluate(x, y, state.Vx, state.Vy, age, seconds) * field.Strength, -limit, limit);
            ay += Math.Clamp(field.Ay.Evaluate(x, y, state.Vx, state.Vy, age, seconds) * field.Strength, -limit, limit);
        }
        return (type.Acceleration.X + Math.Clamp(ax, -limit, limit) - state.Vx * type.Spec.Drag,
                type.Acceleration.Y + Math.Clamp(ay, -limit, limit) - state.Vy * type.Spec.Drag);
    }

    private static (double Velocity, double Acceleration) MotionFactors(double t, double drag)
    {
        var x = drag * t;
        if (x < .001)
            return (t * (1 + x * (-.5 + x * (1d / 6 - x / 24))),
                t * t * (.5 + x * (-1d / 6 + x * (1d / 24 - x / 120))));
        var velocity = (1 - Math.Exp(-x)) / drag;
        return (velocity, (t - velocity) / drag);
    }
}

internal readonly record struct ParticleState(double X, double Y, double Vx, double Vy);
