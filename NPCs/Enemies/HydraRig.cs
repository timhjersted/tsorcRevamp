using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace tsorcRevamp.NPCs.Enemies
{
    // Simulation and the offline pose renderer share this evaluator. Distances are in game
    // pixels from NPC.Bottom. The authored direction is left, mirrored once for right.
    internal sealed class HydraRig
    {
        internal const int Stride = 72;
        internal const int TurnLength = 132;
        internal const int Flip = 57;
        internal const int Impact = 86;
        internal const int LiveStart = 80;
        internal const int LiveEnd = 88;
        internal const int ChestImpact = 48;
        internal static readonly int[] HeadImpacts = { 66, 98, 81 };

        public sealed class Definition
        {
            public Part[] Parts { get; set; }
            public string[] Channels { get; set; }
            public float[][] Frames { get; set; }
        }

        public sealed class Part
        {
            public string Name { get; set; }
            public string Image { get; set; }
            public int[] Pivot { get; set; }
            public string Follow { get; set; }
        }

        internal struct Pose
        {
            internal Vector2 Offset;
            internal float Angle;
            internal int Mirror;
            internal int Frame;
            internal int ExtraTiles;

            internal Vector2 Point(float x, float y)
            {
                float cosine = MathF.Cos(Angle);
                float sine = MathF.Sin(Angle);
                return Offset + new Vector2(Mirror * (cosine * x - sine * y), sine * x + cosine * y);
            }
        }

        private static readonly int[] Lengths = { 25, 41, 31 };
        private static readonly float[] ClosedMouths = new float[3];
        private static readonly float[] Frequencies = { 0.038f, 0.048f, 0.042f };
        private static readonly float[] Phases = { 0f, 2.3f, 4.7f };
        private static readonly int[] Dip = { 22, 13, 31 };
        private static readonly int[] Change = { 43, 33, 53 };
        private static readonly int[] Settle = { 79, 69, 88 };
        private static readonly int[] TipStart = { 30, 20, 40 };
        private static readonly int[] TipEnd = { 66, 56, 76 };
        private static readonly float[] Curl = { 0.66f, 0.58f, 0.82f };
        private readonly Definition data;
        private readonly int[] channels;
        private readonly List<(int Layer, int Joint)> followers = new();
        private readonly int[][] links = new int[3][];
        private readonly int[] heads = new int[3];
        private readonly int[] manes = new int[3];
        private readonly int[] jaws = new int[3];
        private readonly int[] feet;
        private readonly int[] tailFans = new int[6];
        private readonly (int Upper, int Lower, int Foot)[] legs = new (int, int, int)[4];
        private Pose[] lastStance;
        private Pose[] standing;
        internal int[] FallenOrder { get; private set; }
        internal readonly Pose[] Layers;
        internal readonly Vector2[] Muzzles = new Vector2[3];
        internal readonly Vector2[] Claws = new Vector2[2];
        // Centre line of each painted head, from the back of the skull to the snout. HeadThickness is its height.
        internal readonly Vector2[] Skulls = new Vector2[3];
        internal readonly Vector2[] Snouts = new Vector2[3];
        internal const float HeadThickness = 48f;

        internal HydraRig(Definition definition)
        {
            data = definition;
            Layers = new Pose[data.Parts.Length];
            Dictionary<string, int> indices = new();
            for (int i = 0; i < data.Parts.Length; i++)
            {
                indices.Add(data.Parts[i].Name, i);
            }

            for (int i = 0; i < data.Parts.Length; i++)
            {
                string source = data.Parts[i].Follow;
                if (source != null)
                {
                    followers.Add((i, indices[source]));
                }
            }

            channels = Array.ConvertAll(data.Channels, name => indices[name]);
            string[] names = { "NearFore", "FarFore", "NearHind", "FarHind" };
            for (int i = 0; i < names.Length; i++)
            {
                string prefix = names[i];
                legs[i] = (indices[prefix + "Upper"], indices[prefix + "Lower"], indices[prefix + "Foot"]);
            }

            feet = new[] { indices["NearForeFoot"], indices["FarForeFoot"] };
            for (int i = 0; i < tailFans.Length; i++)
            {
                tailFans[i] = indices["TailRay" + (i + 1)];
            }
            for (int i = 0; i < 3; i++)
            {
                int number = i + 1;
                heads[i] = indices["Head" + number];
                manes[i] = indices["Mane" + number];
                jaws[i] = indices["Jaw" + number];
                links[i] = new int[Lengths[i]];
                for (int j = 0; j < Lengths[i]; j++)
                {
                    links[i][j] = indices[$"Neck{number}_{j + 1:00}"];
                }
            }
        }

        private static float Ease(float clock, float start, float end)
        {
            float fraction = Math.Clamp((clock - start) / (end - start), 0f, 1f);
            return fraction * fraction * (3f - 2f * fraction);
        }

        // Measure from the fully curled mouth. Keep the jaw outside the chest
        // and clear of the floor while retaining the original 320 px travel cap.
        internal Vector2 BiteOffset(int facing, Vector2 target)
        {
            // Aim 24 px past the target, so the head itself reaches it and not only the snout.
            // The neck can't fold closer than 165 px, and 24 px off the floor keeps the lower jaw above it.
            target.X = facing * MathF.Max(165f, target.X * facing + 24f);
            target.Y = MathF.Min(-24f, target.Y);
            Vector2 offset = target - Muzzles[1];
            if (offset.LengthSquared() > 400f * 400f)
            {
                offset = Vector2.Normalize(offset) * 400f;
            }
            return offset;
        }

        // Keep a snapshot of the interrupted stride, turn or bite. All subsequent poses
        // use absolute ticks so a client can enter partway through the fall.
        internal void Collapse(int facing, int tick, float[] ground)
        {
            if (lastStance == null)
            {
                lastStance = (Pose[])Layers.Clone();

                // Once the necks overlap on the floor, keep the short neck's face
                // visible between the two longer necks and their jaws.
                List<int> order = new List<int>(Layers.Length);
                for (int i = 0; i < Layers.Length; i++)
                {
                    if (i != heads[0] && i != jaws[0] && i != manes[0])
                    {
                        order.Add(i);
                    }
                }
                int foreground = order.IndexOf(manes[2]);
                order.InsertRange(foreground, new[] { manes[0], jaws[0], heads[0] });
                FallenOrder = order.ToArray();

                Evaluate(facing, 0, -1, 0, new Vector2(facing * 560f, -48f), ClosedMouths, 0f, Vector2.Zero, 0f);
                standing = (Pose[])Layers.Clone();
            }
            else
            {
                Array.Copy(standing, Layers, Layers.Length);
            }

            int mirror = -facing;
            float release = Ease(tick, 0, 24);
            float chest = Ease(tick, 12, ChestImpact);
            float hips = Ease(tick, 29, 64);
            float rebound = Ease(tick, ChestImpact, 52) - Ease(tick, 52, 59);
            float pitch = -0.24f * (chest - hips) + 0.035f * rebound;
            float drop = 32f * (chest + hips) - 4f * rebound;
            Pose body = new Pose
            {
                Mirror = mirror,
                Angle = pitch,
                Offset = new Vector2(-mirror * 58f * chest, -110f + drop)
            };

            // Solve the knees in the authored left-facing space. The feet slide under
            // the chest and haunches as they drop, with the elbows folding opposite ways.
            for (int i = 0; i < legs.Length; i++)
            {
                var (upperIndex, lowerIndex, footIndex) = legs[i];
                ref Pose upper = ref Layers[upperIndex];
                ref Pose lower = ref Layers[lowerIndex];
                ref Pose foot = ref Layers[footIndex];
                Vector2 thigh = lower.Offset - upper.Offset;
                Vector2 shin = foot.Offset - lower.Offset;
                thigh.X *= mirror;
                shin.X *= mirror;
                float thighAngle = MathF.Atan2(thigh.Y, thigh.X) - upper.Angle;
                float shinAngle = MathF.Atan2(shin.Y, shin.X) - lower.Angle;

                bool front = i < 2;
                float side = front ? 1f : -1f;
                float fold = front ? chest : hips;
                Vector2 hip = body.Point(mirror * upper.Offset.X, upper.Offset.Y + 110f);
                float floor = front ? -28f : -32f;
                float tuck = i % 2 == 0 ? -2f : 14f;
                float ankle = MathHelper.Lerp(foot.Offset.X, hip.X + mirror * side * tuck, fold);
                Vector2 span = new Vector2(mirror * (ankle - hip.X), floor - hip.Y);
                float distance = MathF.Max(span.Length(), 1f);
                float along = (thigh.LengthSquared() - shin.LengthSquared() + distance * distance) / (2f * distance);
                float across = MathF.Sqrt(MathF.Max(0f, thigh.LengthSquared() - along * along));
                Vector2 normal = new Vector2(span.Y, -span.X);
                Vector2 knee = (span * along + normal * side * across) / distance;
                Vector2 calf = span - knee;
                upper.Angle = MathF.Atan2(knee.Y, knee.X) - thighAngle;
                lower.Angle = MathF.Atan2(calf.Y, calf.X) - shinAngle;
                lower.Offset = hip + new Vector2(mirror * knee.X, knee.Y);
                foot.Offset = new Vector2(ankle, floor);
            }

            foreach (int index in channels)
            {
                string name = data.Parts[index].Name;
                if (name.EndsWith("Foot") || name.EndsWith("Lower"))
                {
                    continue;
                }

                ref Pose part = ref Layers[index];
                part.Offset = body.Point(part.Offset.X * mirror, part.Offset.Y + 110f);
                if (!name.EndsWith("Upper"))
                {
                    part.Angle += pitch;
                }
            }

            // Let the short neck hit first. Unroll each chain from its collar toward
            // the ground, then take each plate's angle from the next joint.
            for (int i = 0; i < heads.Length; i++)
            {
                int impact = HeadImpacts[i];
                float fall = Ease(tick, 18 + (impact - 66) / 2, impact);
                float bounce = Ease(tick, impact, impact + 4) - Ease(tick, impact + 4, impact + 10);
                int count = links[i].Length;
                Vector2 collar = Layers[links[i][0]].Offset;
                float reach = count * 9.6f;
                float restAngle = -0.06f;
                if (i == 0)
                {
                    reach -= 62f;
                    restAngle = -0.19f;
                }
                else if (i == 1)
                {
                    restAngle = 0.025f;
                }

                // Tip each snout differently while keeping the jaw on its sampled tile.
                float jawHeight = 18f - 56f * MathF.Sin(restAngle);
                float headY = ground[i] - jawHeight - bounce * 8f;
                Vector2 joint = collar;
                for (int j = 0; j < count; j++)
                {
                    float fraction = (j + 1f) / count;
                    float arch = MathF.Sin(fraction * MathHelper.Pi);
                    float wave = MathF.Sin(fraction * MathHelper.TwoPi + Phases[i]);
                    float depth = MathHelper.Lerp(collar.Y, headY, fraction);
                    float lift = (8f + wave * 12f + 90f * fall * (1f - fall)) * arch;
                    Vector2 flat = new Vector2(collar.X - mirror * reach * fraction, depth - lift);
                    int next = heads[i];
                    if (j + 1 < count)
                    {
                        next = links[i][j + 1];
                    }
                    Vector2 rest = standing[next].Offset;
                    Vector2 raised = body.Point(rest.X * mirror, rest.Y + 110f);
                    Vector2 end = Vector2.Lerp(raised, flat, fall);
                    Vector2 delta = end - joint;

                    ref Pose plate = ref Layers[links[i][j]];
                    plate.Offset = joint;
                    plate.Angle = MathF.Atan2(delta.Y, mirror * delta.X);
                    joint = end;
                }

                ref Pose head = ref Layers[heads[i]];
                ref Pose fan = ref Layers[manes[i]];
                ref Pose jaw = ref Layers[jaws[i]];
                float spread = fan.Angle - head.Angle;
                head.Angle = MathHelper.Lerp(head.Angle + pitch, restAngle, fall) - 0.36f * MathF.Sin(fall * MathHelper.Pi);
                head.Offset = joint;
                fan.Offset = joint;
                fan.Angle = head.Angle + spread + bounce * 0.18f;
                jaw.Angle = head.Angle;
                jaw.Offset = head.Point(-14f, 4f);
            }

            if (release < 1f)
            {
                for (int i = 0; i < Layers.Length; i++)
                {
                    Pose start = lastStance[i];
                    ref Pose part = ref Layers[i];
                    part.Offset = Vector2.Lerp(start.Offset, part.Offset, release);
                    part.Angle = start.Angle + MathHelper.WrapAngle(part.Angle - start.Angle) * release;
                    if (release < 0.5f)
                    {
                        part.Mirror = start.Mirror;
                    }
                    part.Frame = (int)MathF.Round(start.Frame * (1f - release));
                    part.ExtraTiles = (int)MathF.Round(start.ExtraTiles * (1f - release));
                }
            }

            foreach (var (layer, jointIndex) in followers)
            {
                Layers[layer] = Layers[jointIndex];
                Layers[layer].ExtraTiles = 0;
            }
            for (int i = 0; i < heads.Length; i++)
            {
                Muzzles[i] = Layers[heads[i]].Point(-56f, 10f);
            }
        }

        internal void Evaluate(int facing, int walk, int turn, float clock, Vector2 target,
            float[] mouths, float extension, Vector2 thrust, float biteLock, float idle = 0f, Vector2? breathDirection = null)
        {
            // Each channel stores x, y, degrees and horizontal sign. Blend from the
            // interrupted stride during the brace, before any facing changes.
            int mirror = -facing;
            int frame = walk;
            float weight = 1f;
            if (turn >= 0)
            {
                frame = Stride + turn;
                weight = Ease(turn, 0, 16);
            }

            float[] start = data.Frames[walk];
            float[] end = data.Frames[frame];
            for (int i = 0; i < channels.Length; i++)
            {
                int offset = i * 4;
                ref Pose pose = ref Layers[channels[i]];
                pose.Offset.X = mirror * MathHelper.Lerp(start[offset], end[offset], weight);
                pose.Offset.Y = MathHelper.Lerp(start[offset + 1], end[offset + 1], weight);
                float degrees = MathHelper.Lerp(start[offset + 2], end[offset + 2], weight);
                pose.Angle = MathHelper.ToRadians(degrees);
                pose.Mirror = mirror * (int)end[offset + 3];
            }

            // The soles stay horizontal, even at the apex. The centre of the painted
            // claw pad is 20 pixels forward of the ankle and 14 pixels below it.
            for (int i = 0; i < feet.Length; i++)
            {
                Claws[i] = Layers[feet[i]].Point(-20f, 14f);
            }

            // A planted stride freezes its feather keys. Let the fan breathe at rest
            // without moving a foot or interfering with the authored turn.
            if (idle > 0f)
            {
                for (int i = 0; i < tailFans.Length; i++)
                {
                    Layers[tailFans[i]].Angle += MathF.Sin(clock * 0.052f - i * 0.48f) * idle * 0.075f;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                int count = Lengths[i];
                float bend = i == 1 ? 190f : 175f;
                bend += MathF.Sin(clock * 0.025f + i * 1.5f) * 12f;
                Vector2 displacement = Vector2.Zero;
                if (i == 1 && extension < 0f)
                {
                    bend = MathHelper.Lerp(bend, 150f, -4f * extension);
                }
                else if (i == 1 && extension > 0f)
                {
                    bend = MathHelper.Lerp(bend, 240f, extension);
                    displacement = thrust * extension;
                }

                float tuck = Ease(turn, Dip[i], Change[i] - 3) * (1f - Ease(turn, Change[i] + 2, Settle[i]));
                float baseStep = -MathHelper.ToRadians(bend) / (count + 1);
                float heading = MathF.Sin(clock * Frequencies[i] + Phases[i]) * 0.08f;
                Vector2 joint = Layers[links[i][0]].Offset;
                Vector2 delta = Vector2.Zero;

                for (int j = 0; j < count; j++)
                {
                    float progress = j / (count + 1f);
                    float wave = MathF.Sin(progress * MathHelper.Pi * 2.4f - clock * 0.05f + i * 2.2f);
                    float flex = 0.014f + MathF.Sin(clock * 0.035f + i * 1.8f) * 0.008f;
                    heading += baseStep + wave * 0.024f + MathF.Sin(progress * MathHelper.Pi) * flex;

                    // The head leads the root through a vertical arc. Flip each plate
                    // individually as it passes vertical, keeping the scales outside.
                    float angle = heading;
                    int side = mirror;
                    if (turn >= 0)
                    {
                        float along = j / (count - 1f);
                        float begin = MathHelper.Lerp(43f, TipStart[i], along);
                        float finish = MathHelper.Lerp(80f, TipEnd[i], along);
                        float amount = Ease(turn, begin, finish);
                        angle += (-MathHelper.Pi - 2f * heading) * amount;
                        angle += Curl[i] * MathF.Sin(MathHelper.Pi * amount) * MathF.Cos(MathHelper.Pi * along);
                        angle += 0.12f * tuck * along * along;
                        if (amount >= 0.5f)
                        {
                            side = -mirror;
                        }
                    }

                    delta = new Vector2(mirror * MathF.Cos(angle), MathF.Sin(angle)) * 9.6f;
                    if (displacement != Vector2.Zero)
                    {
                        // Stretch the curve progressively, so the shoulder never detaches.
                        float previous = Ease(j, 0, count);
                        float next = Ease(j + 1, 0, count);
                        delta += displacement * (next - previous);
                    }

                    ref Pose link = ref Layers[links[i][j]];
                    link.Offset = joint;
                    link.Mirror = side;
                    link.Angle = MathF.Atan2(delta.Y, side * delta.X);
                    link.ExtraTiles = 0;
                    if (delta.LengthSquared() > 144f)
                    {
                        // Add an overlapping backing tile on long lunge links.
                        link.ExtraTiles = (int)MathF.Ceiling(delta.Length() / 10f) - 1;
                    }
                    joint += delta;
                }

                int headSide = turn >= Change[i] ? -mirror : mirror;
                float tangent = MathF.Atan2(delta.Y, delta.X * headSide);
                Vector2 aim = target - joint;
                float limit = MathHelper.ToRadians(70f);
                if (i == 0 && breathDirection.HasValue)
                {
                    // The breathing head may turn further, so it stays in line with its flames to the end of the sweep.
                    aim = breathDirection.Value;
                    limit = MathHelper.ToRadians(110f);
                }
                float desired = MathF.Atan2(aim.Y, aim.X * headSide);
                float difference = MathHelper.WrapAngle(desired - tangent);
                float gaze = Math.Clamp(difference, -limit, limit);
                if (i == 1)
                {
                    // 0 watches the target, 1 points straight down the neck. Blended so a slow lunge never snaps the head.
                    gaze *= 1f - biteLock;
                }
                float rotation = tangent + gaze + MathHelper.Pi;

                ref Pose head = ref Layers[heads[i]];
                head.Angle = -MathHelper.PiOver2 + MathHelper.WrapAngle(rotation + MathHelper.PiOver2) * (1f - tuck);
                head.Offset = joint;
                head.Mirror = headSide;
                Muzzles[i] = head.Point(-56f, 10f);
                Skulls[i] = head.Point(14f, 2f);
                Snouts[i] = head.Point(-68f, 2f);

                ref Pose fan = ref Layers[manes[i]];
                fan.Offset = joint;
                fan.Mirror = headSide;
                fan.Angle += head.Angle;
                fan.Angle += MathF.Sin(clock * 0.082f + Phases[i]) * idle * 0.09f;

                ref Pose jaw = ref Layers[jaws[i]];
                jaw.Offset = head.Point(-14f, 4f);
                jaw.Angle = head.Angle;
                jaw.Mirror = headSide;
                jaw.Frame = (int)MathF.Round(mouths[i] * 4f);
            }

            foreach (var (layer, jointIndex) in followers)
            {
                Layers[layer] = Layers[jointIndex];
                Layers[layer].ExtraTiles = 0;
            }
        }
    }
}
