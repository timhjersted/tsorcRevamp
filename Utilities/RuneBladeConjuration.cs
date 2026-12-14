using Microsoft.Xna.Framework;

namespace tsorcRevamp.Utilities
{
    // Shared by the actual staff, summoned blade, and offline SwingPreview; angles are
    // logical world directions for a right-facing caster (not melee's 45-degree sprite space).
    /// <summary>An NPC that conjures IllusionRuneBlades. The blade follows the caster only while the channel is active,
    /// and dissolves harmlessly the moment it ends (stagger, death, a cancelled cut).</summary>
    public interface IRuneBladeCaster
    {
        bool RuneBladeChannelActive { get; }
    }

    public static class RuneBladeConjuration
    {
        public const int TellTicks = 40, RepeatTellTicks = 32, SweepTicks = 40, FadeTicks = 16;
        // The blade forms this long before its cut and hangs frozen in the start pose, inside the staff's own 40t gesture.
        public const int HangTicks = 36, BladeSpawnTick = SweepTicks - HangTicks;
        public const int StepTicks = SweepTicks * 2 + FadeTicks + RepeatTellTicks;
        public const float Carry = -0.3f, High = -1.66f, Low = 2.18f;
        public const float Reach = 128f;

        // The blade does not spin on its own grip. The grip orbits the caster and the blade always points outward, so the
        // whole sword swings round him like a long arm. Angles are the blade's, at each end of that orbit.
        // BladeHigh: upright over his head. BladeLow: lying along the floor in front, tip dug in by about 30px.
        public const float BladeHigh = -1.66f, BladeLow = 0.27f;
        // Orbit measured from the caster's centre, in px: narrow and tall, so the grip clears his head by about 20px
        // and lands 36px in front of him at foot height.
        private const float OrbitWidth = 36f, OrbitHeight = 64f, OrbitCenterY = 20f;
        public const float ApproachSpeed = 5f, CastSpeed = 3.2f, StartDistance = 96f;
        public static readonly WeightedSwing Curve = new WeightedSwing(8, 32, 6f);
        // Overhand cuts accelerate all the way into the floor and stop dead. Underhand cuts whip off it and ease out overhead.
        private static readonly WeightedSwing SlamCurve = new WeightedSwing(14, 26, 40f);
        public static float Start(bool underhand) => underhand ? Low : High;
        public static float End(bool underhand) => underhand ? High : Low;
        public static float Sweep(bool underhand, float tick) => Curve.Apply(Start(underhand), End(underhand), tick);
        public static bool Underhand(bool firstUnderhand, int step) => firstUnderhand ^ (step % 2 != 0);
        public static int ActiveTicks(int count) => count * StepTicks - RepeatTellTicks;
        public static float BladeSweep(bool underhand, float tick)
        {
            if (underhand)
            {
                return Curve.Apply(BladeLow, BladeHigh, tick);
            }

            return SlamCurve.Apply(BladeHigh, BladeLow, tick);
        }

        // Grip position relative to the caster's centre when the blade is at this logical angle.
        public static Vector2 GripOffset(float bladeAngle, int facing)
        {
            float forward = (float)System.Math.Cos(bladeAngle) * OrbitWidth;
            float down = OrbitCenterY + (float)System.Math.Sin(bladeAngle) * OrbitHeight;
            return new Vector2(forward * facing, down);
        }
        public static float WorldAngle(float logical, int facing) => facing == 1 ? logical : MathHelper.Pi - logical;
        public static float Tell(bool underhand, float progress) => MathHelper.Lerp(Carry, Start(underhand), MathHelper.SmoothStep(0f, 1f, progress));
        public static float StaffPose(bool firstUnderhand, int elapsed, int count)
        {
            int step = System.Math.Min(count - 1, elapsed / StepTicks);
            int tick = elapsed - step * StepTicks;
            bool underhand = Underhand(firstUnderhand, step);
            if (tick <= SweepTicks) return Sweep(underhand, tick);
            if (tick < SweepTicks * 2 + FadeTicks)
                return MathHelper.Lerp(End(underhand), Carry,
                    MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((tick - SweepTicks - 12f) / 44f, 0f, 1f)));
            return Tell(!underhand, (tick - SweepTicks * 2 - FadeTicks) / (float)RepeatTellTicks);
        }
        // Include the short acceleration and the frame straddling the 30%-speed cutoff: 14.42t on the staff/underhand
        // curve, 14.78t on the slam. Both round up to the same fifteen live frames.
        public static bool Live(float tick) => tick >= 1f && tick <= System.Math.Ceiling(Curve.LiveTicks);
    }
}
