using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede
{
    // The same native pose evaluator is consumed by the enemy and the offline attack renderer.
    internal sealed class AncientCentipedeRig
    {
        public sealed class Part
        {
            public string Name { get; set; }
            public string Image { get; set; }
            public float[] Pivot { get; set; }
            public int[] Size { get; set; }
            public float[][] Hull { get; set; }
            public int Z { get; set; }
        }

        public sealed class Limb
        {
            public string Name { get; set; }
            public int Upper { get; set; }
            public int Parent { get; set; }
            public float[] Attach { get; set; }
            public float[] UpperVector { get; set; }
            public float[] LowerVector { get; set; }
        }

        public sealed class Clip
        {
            public int Length { get; set; }
            public bool Loop { get; set; }
            public float[][][] Poses { get; set; }
            public float[] Travel { get; set; }
        }

        public sealed class Definition
        {
            public string Format { get; set; }
            public Part[] Parts { get; set; }
            public Limb[] Limbs { get; set; }
            public Dictionary<string, Clip> Clips { get; set; }
        }

        sealed class Raster
        {
            public Texture2D Texture;
            public Vector2 Offset;
        }

        static Definition shared;
        static readonly Dictionary<string, Raster> rasters = new();
        static readonly Dictionary<string, Color[]> sources = new();
        static readonly Queue<string> rasterOrder = new();
        internal readonly Definition Data;
        internal readonly Vector2[] Positions;
        /// <summary>Set by the centipede before PoseAttack: RearClaw sweeps backward (player behind) instead of raking forward.</summary>
        internal bool BackKick;
        internal readonly float[] Angles;
        internal readonly int[] Projections;
        readonly int[] drawOrder;

        internal AncientCentipedeRig(Mod mod, Definition input = null)
        {
            if (input != null)
            {
                shared = input;
            }
            if (shared == null)
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(AncientCentipede)) + "_Rig.json";
                shared = JsonSerializer.Deserialize<Definition>(mod.GetFileBytes(path.Substring(mod.Name.Length + 1)));
                if (shared == null || shared.Format != "centipede-native-1")
                {
                    throw new InvalidOperationException("Invalid Ancient Centipede rig.");
                }
            }
            Data = shared;
            Positions = new Vector2[Data.Parts.Length];
            Angles = new float[Positions.Length];
            Projections = new int[Positions.Length];
            drawOrder = new int[Positions.Length];
            for (int index = 0; index < drawOrder.Length; index++)
            {
                drawOrder[index] = index;
            }
            Array.Sort(drawOrder, (first, second) => Data.Parts[first].Z.CompareTo(Data.Parts[second].Z));
        }

        internal static void Unload()
        {
            // Unload runs on a worker thread; FNA only allows texture disposal on the main thread.
            var textures = new List<Texture2D>();
            foreach (Raster raster in rasters.Values)
            {
                textures.Add(raster.Texture);
            }
            Main.QueueMainThreadAction(() =>
            {
                foreach (Texture2D texture in textures)
                {
                    texture?.Dispose();
                }
            });
            rasters.Clear();
            rasterOrder.Clear();
            sources.Clear();
            shared = null;
        }

        internal void Evaluate(string clipName, float clock)
        {
            Clip clip = Data.Clips[clipName];
            float time = MathHelper.Clamp(clock, 0f, clip.Length);
            if (clip.Loop)
            {
                time = (clock % clip.Length + clip.Length) % clip.Length;
            }
            int before = (int)time;
            int after = Math.Min(before + 1, clip.Length);
            float blend = time - before;
            for (int index = 0; index < Positions.Length; index++)
            {
                float[] first = clip.Poses[before][index];
                float[] second = clip.Poses[after][index];
                Positions[index] = Vector2.Lerp(new Vector2(first[0], first[1]), new Vector2(second[0], second[1]), blend);
                float angleDelta = MathHelper.ToDegrees(MathHelper.WrapAngle(MathHelper.ToRadians(second[2] - first[2])));
                Angles[index] = first[2] + angleDelta * blend;
                Projections[index] = (int)first[3];
            }
            if (clipName == "turn_right")
            {
                foreach (Limb limb in Data.Limbs)
                {
                    SetLimb(limb, Positions[limb.Upper + 2]);
                }
            }
            if (clipName == "leap")
            {
                float height = 0f;
                float restHeight = 0f;
                for (int index = 1; index <= 20; index++)
                {
                    height += Positions[index].Y;
                    restHeight += Data.Clips["idle"].Poses[0][index][1];
                }
                float localFlight = (height - restHeight) / 20f;
                for (int index = 0; index < Positions.Length; index++)
                {
                    // Ballistic height comes from the NPC. Keep limb tucking without adding the preview's flight twice.
                    Positions[index].Y -= localFlight;
                }
            }
        }

        internal void PoseEmergence(int clock)
        {
            for (int index = 0; index < Data.Limbs.Length; index++)
            {
                Limb limb = Data.Limbs[index];
                Vector2 hip = Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
                Vector2 target = Positions[limb.Upper + 2];
                Part footPart = Data.Parts[limb.Upper + 2];
                float drop = footPart.Size[1] - footPart.Pivot[1];
                float settle = MathHelper.Clamp((AncientCentipede.EmergenceTicks - clock) / 30f, 0f, 1f);
                float step = Math.Max(0f, MathF.Sin(clock * 0.14f + index * MathHelper.Pi)) * 16f * settle;
                if (hip.Y < -24f)
                {
                    target.Y = -drop - step;
                }
                else
                {
                    target = hip + new Vector2(-20f * Projections[limb.Upper], 35f);
                }
                SetLimb(limb, target);
            }
        }

        internal float Travel(string clipName, float clock)
        {
            Clip clip = Data.Clips[clipName];
            float time = MathHelper.Clamp(clock, 0f, clip.Length);
            int before = (int)time;
            int after = Math.Min(before + 1, clip.Length);
            return MathHelper.Lerp(clip.Travel[before], clip.Travel[after], time - before);
        }

        internal Vector2 Point(int index, Vector2 offset)
        {
            Vector2 rotated = offset.RotatedBy(MathHelper.ToRadians(Angles[index]));
            rotated.X *= Projections[index];
            return Positions[index] + rotated;
        }

        internal void PoseAttack(AncientCentipede.Move move, int clock, int tellOverride = -1, int returnTicks = 32, Vector2 localSlamTarget = default)
        {
            int tell = AncientCentipede.TellTicks(move);
            if (tellOverride >= 0)
            {
                tell = tellOverride;
            }
            int strike = AncientCentipede.StrikeTicks(move);
            float preload = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(clock / (float)Math.Max(1, tell), 0f, 1f));
            float release = MathHelper.Clamp((clock - tell) / (float)Math.Max(1, strike), 0f, 1f);
            float returnAmount = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((clock - tell - strike) / (float)Math.Max(1, returnTicks), 0f, 1f));
            float weight = 1f - returnAmount;
            if (move == AncientCentipede.Move.RearSlam)
            {
                PoseRearSlam(clock, tell, strike, returnTicks, localSlamTarget);
                return;
            }
            if (move == AncientCentipede.Move.TailWhip)
            {
                PoseTailWhip(clock, tell, strike, returnTicks);
                return;
            }
            if (move == AncientCentipede.Move.Bite || move == AncientCentipede.Move.Lunge || move == AncientCentipede.Move.Charge)
            {
                Vector2 extension = new Vector2(36f * preload - 116f * MathF.Sin(release * MathHelper.PiOver2), 100f * preload + 60f * MathF.Sin(release * MathHelper.PiOver2)) * weight;
                if (move == AncientCentipede.Move.Charge)
                {
                    extension = new Vector2(0f, 120f * preload) * weight;
                }
                Vector2[] nodes = new Vector2[20];
                Array.Copy(Positions, 1, nodes, 0, nodes.Length);
                Vector2 target = nodes[0] + extension;
                Vector2 anchor = nodes[^1];
                // FABRIK bends the existing twenty bones toward the bite; every spine link remains 42px.
                for (int iteration = 0; iteration < 12; iteration++)
                {
                    nodes[0] = target;
                    for (int index = 1; index < nodes.Length; index++)
                    {
                        nodes[index] = nodes[index - 1] + (nodes[index] - nodes[index - 1]).SafeNormalize(Vector2.UnitX) * 42f;
                    }
                    nodes[^1] = anchor;
                    for (int index = nodes.Length - 2; index >= 0; index--)
                    {
                        nodes[index] = nodes[index + 1] + (nodes[index] - nodes[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
                    }
                }
                for (int index = 0; index < nodes.Length; index++)
                {
                    Positions[index + 1] = nodes[index];
                    if (index < nodes.Length - 1)
                    {
                        Vector2 tangent = nodes[index + 1] - nodes[index];
                        Angles[index + 1] = MathHelper.ToDegrees(MathF.Atan2(tangent.Y, Math.Abs(tangent.X)));
                        Projections[index + 1] = Math.Sign(tangent.X);
                    }
                }
                Positions[0] = nodes[0];
                float headAngle = (-12f * preload + 19f * release) * weight;
                if (move == AncientCentipede.Move.Charge)
                {
                    headAngle = -12f * preload * weight;
                }
                Angles[0] += headAngle;
                foreach (Limb limb in Data.Limbs)
                {
                    SetLimb(limb, Positions[limb.Upper + 2]);
                }
            }
            else if (move == AncientCentipede.Move.Breath)
            {
                Angles[0] -= 8f * preload * weight;
            }
            if (move >= AncientCentipede.Move.FrontClaw && move <= AncientCentipede.Move.RearClaw)
            {
                int limbIndex = ((int)move - (int)AncientCentipede.Move.FrontClaw) * 2;
                Limb limb = Data.Limbs[limbIndex];
                Vector2 neutral = Positions[limb.Upper + 2];
                if (move == AncientCentipede.Move.RearClaw && BackKick)
                {
                    // Back-angled hind kick: tuck the foot forward under the belly, then sweep it 160 degrees
                    // around the hip, down through vertical and out behind/above the body. Rig space: -X is forward,
                    // +Y is down, so 90 degrees is straight down and 0 degrees points straight back.
                    Vector2 hip = Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
                    float reach = new Vector2(limb.UpperVector[0], limb.UpperVector[1]).Length() + new Vector2(limb.LowerVector[0], limb.LowerVector[1]).Length();
                    Vector2 neutralOffset = neutral - hip;
                    float neutralAngle = MathF.Atan2(neutralOffset.Y, neutralOffset.X);
                    float neutralRadius = neutralOffset.Length();
                    float tuckAngle = MathHelper.ToRadians(130f);
                    float kickAngle = tuckAngle - MathHelper.ToRadians(160f);
                    float tuckRadius = reach * 0.62f;
                    float kickRadius = reach * 0.97f;

                    float angle = MathHelper.Lerp(neutralAngle, tuckAngle, preload);
                    float radius = MathHelper.Lerp(neutralRadius, tuckRadius, preload);
                    if (clock >= tell)
                    {
                        // Ease-out so the sweep snaps hard off the tuck and decelerates at full extension.
                        float sweep = 1f - MathF.Pow(1f - release, 2.6f);
                        angle = MathHelper.Lerp(tuckAngle, kickAngle, sweep);
                        radius = MathHelper.Lerp(tuckRadius, kickRadius, MathF.Sin(sweep * MathHelper.PiOver2));
                    }
                    if (returnAmount > 0f)
                    {
                        angle = MathHelper.Lerp(kickAngle, neutralAngle, returnAmount);
                        radius = MathHelper.Lerp(kickRadius, neutralRadius, returnAmount);
                    }
                    SetLimb(limb, hip + angle.ToRotationVector2() * radius);
                    return;
                }
                Vector2 raised = neutral + new Vector2(70f, -90f) * preload;
                Vector2 rake = raised + new Vector2(-180f, 56f) * MathHelper.SmoothStep(0f, 1f, release);
                SetLimb(limb, Vector2.Lerp(rake, neutral, returnAmount));
            }
            if (move == AncientCentipede.Move.Leap)
            {
                float crouch = 18f * preload * (1f - release) * weight;
                for (int index = 0; index < 25; index++)
                {
                    Positions[index].Y += crouch;
                }
                foreach (Limb limb in Data.Limbs)
                {
                    SetLimb(limb, Positions[limb.Upper + 2]);
                }
            }
        }

        void PoseRearSlam(int clock, int tell, int strike, int returnTicks, Vector2 localSlamTarget)
        {
            // Pivot the front half (links 0..10) up around the planted middle-leg fulcrum (Positions[10]).
            // Middle and rear legs stay planted; front legs near the head lift high in the air, then slam onto localSlamTarget.
            Vector2 fulcrum = Positions[10];
            Vector2[] baseFront = new Vector2[10];
            for (int index = 0; index < 10; index++)
            {
                baseFront[index] = Positions[index + 1];
            }

            // Build the high-reared target chain by rotating the front spine ~76 degrees upward around the middle legs.
            Vector2[] reared = new Vector2[10];
            reared[9] = fulcrum;
            for (int index = 8; index >= 0; index--)
            {
                float segmentProgress = (9 - index) / 9f;
                float liftRadians = MathHelper.ToRadians(76f * MathHelper.SmoothStep(0.35f, 1f, segmentProgress));
                Vector2 rel = baseFront[index] - fulcrum;
                Vector2 rotated = rel.RotatedBy(liftRadians);
                // Curl the head/upper neck slightly forward at the apex so it looms down over the player.
                rotated.X -= 48f * segmentProgress * segmentProgress;
                rotated.Y -= 26f * segmentProgress;
                reared[index] = fulcrum + rotated;
            }
            SolveRigidFrontChain(reared, fulcrum);

            // Build the slammed-down chain reaching toward localSlamTarget while keeping head/claws right on the floor.
            Vector2 slamHeadGoal = new Vector2(baseFront[0].X - 45f, -92f);
            if (localSlamTarget != Vector2.Zero)
            {
                float minReachX = fulcrum.X - 385f;
                float maxReachX = fulcrum.X - 160f;
                float clampedX = MathHelper.Clamp(localSlamTarget.X, minReachX, maxReachX);
                float clampedY = MathHelper.Clamp(localSlamTarget.Y - 92f, -155f, -84f);
                slamHeadGoal = new Vector2(clampedX, clampedY);
            }
            Vector2[] slammed = new Vector2[10];
            Array.Copy(baseFront, slammed, 10);
            for (int iteration = 0; iteration < 12; iteration++)
            {
                slammed[0] = slamHeadGoal;
                for (int index = 1; index < 10; index++)
                {
                    slammed[index] = slammed[index - 1] + (slammed[index] - slammed[index - 1]).SafeNormalize(Vector2.UnitX) * 42f;
                }
                slammed[9] = fulcrum;
                for (int index = 8; index >= 0; index--)
                {
                    slammed[index] = slammed[index + 1] + (slammed[index] - slammed[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
                }
            }

            Vector2[] active = new Vector2[10];
            float frontLiftBlend = 0f;
            float headPitch = 0f;
            float slamImpactHold = 12f;

            if (clock < tell)
            {
                float raw = MathHelper.Clamp(clock / (float)Math.Max(1, tell), 0f, 1f);
                // Heavy, deliberate rise over the first 62% of the tell, then a trembling apex hang that keeps
                // creeping higher (a final "cock back") so the drop is clearly telegraphed.
                const float riseShare = 0.62f;
                float raise;
                float tremble = 0f;
                if (raw < riseShare)
                {
                    raise = 0.9f * MathHelper.SmoothStep(0f, 1f, raw / riseShare);
                }
                else
                {
                    float hang = (raw - riseShare) / (1f - riseShare);
                    raise = 0.9f + 0.1f * MathHelper.SmoothStep(0f, 1f, hang);
                    tremble = MathF.Sin(clock * 1.9f) * 2.2f * hang;
                }
                frontLiftBlend = Math.Min(1f, raise);
                headPitch = -24f * raise;
                for (int index = 0; index < 10; index++)
                {
                    active[index] = Vector2.Lerp(baseFront[index], reared[index], raise);
                    active[index].X += tremble * (10 - index) / 10f;
                }
            }
            else if (clock <= tell + strike)
            {
                float raw = MathHelper.Clamp((clock - tell) / (float)Math.Max(1, strike), 0f, 1f);
                // Cubic ease-in accelerates sharply into the floor smash.
                float drop = raw * raw * raw;
                frontLiftBlend = 1f - drop;
                headPitch = MathHelper.Lerp(-24f, 14f, drop);
                for (int index = 0; index < 10; index++)
                {
                    active[index] = Vector2.Lerp(reared[index], slammed[index], drop);
                }
            }
            else
            {
                float after = clock - tell - strike;
                float recover = 0f;
                if (after > slamImpactHold)
                {
                    recover = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((after - slamImpactHold) / Math.Max(1f, returnTicks - slamImpactHold), 0f, 1f));
                }
                frontLiftBlend = 0f;
                headPitch = MathHelper.Lerp(14f, 0f, recover);
                for (int index = 0; index < 10; index++)
                {
                    active[index] = Vector2.Lerp(slammed[index], baseFront[index], recover);
                }
            }

            SolveRigidFrontChain(active, fulcrum);
            for (int index = 0; index < 10; index++)
            {
                Positions[index + 1] = active[index];
                if (index < 9)
                {
                    Vector2 tangent = active[index + 1] - active[index];
                    Angles[index + 1] = MathHelper.ToDegrees(MathF.Atan2(tangent.Y, Math.Abs(tangent.X)));
                    Projections[index + 1] = 1;
                }
            }
            Positions[0] = active[0];
            Angles[0] = Angles[1] + headPitch;

            // Front legs (Limbs[0], Limbs[1]) lift high with the raised chest, splaying outward, then crash onto the slam zone.
            for (int limbIndex = 0; limbIndex < Data.Limbs.Length; limbIndex++)
            {
                Limb limb = Data.Limbs[limbIndex];
                if (limbIndex <= 1)
                {
                    Vector2 hip = Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
                    Vector2 groundFoot = Positions[limb.Upper + 2];
                    float spreadX = limbIndex == 0 ? -96f : -124f;
                    float spreadY = limbIndex == 0 ? 78f : 56f;
                    Vector2 airFoot = hip + new Vector2(spreadX, spreadY);
                    float slamFootY = groundFoot.Y;
                    if (localSlamTarget != Vector2.Zero)
                    {
                        slamFootY = Math.Min(groundFoot.Y, localSlamTarget.Y - 32f);
                    }
                    Vector2 slamFoot = new Vector2(active[0].X + (limbIndex == 0 ? 52f : -8f), slamFootY);
                    Vector2 targetFoot = Vector2.Lerp(groundFoot, airFoot, frontLiftBlend);
                    if (clock >= tell)
                    {
                        float afterDrop = MathHelper.Clamp((clock - tell) / (float)Math.Max(1, strike), 0f, 1f);
                        float slamBlend = afterDrop * afterDrop;
                        if (clock > tell + strike + slamImpactHold)
                        {
                            float recover = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((clock - tell - strike - slamImpactHold) / Math.Max(1f, returnTicks - slamImpactHold), 0f, 1f));
                            targetFoot = Vector2.Lerp(slamFoot, groundFoot, recover);
                        }
                        else
                        {
                            targetFoot = Vector2.Lerp(airFoot, slamFoot, slamBlend);
                        }
                    }
                    SetLimb(limb, targetFoot);
                }
                else
                {
                    // Middle and rear legs remain planted firmly on the ground as the pivot support.
                    SetLimb(limb, Positions[limb.Upper + 2]);
                }
            }
        }

        static void SolveRigidFrontChain(Vector2[] chain, Vector2 fulcrum)
        {
            chain[9] = fulcrum;
            for (int index = 8; index >= 0; index--)
            {
                chain[index] = chain[index + 1] + (chain[index] - chain[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
            }
        }

        void PoseTailWhip(int clock, int tell, int strike, int returnTicks)
        {
            // Pivot the rear half (links 12..19 + tail 21..24) around Body12 (Positions[13]), behind the middle legs.
            // Windup coils the tail low and tight; strike whips it violently backward and upward.
            Vector2 fulcrum = Positions[13];
            Vector2[] baseRear = new Vector2[8];
            for (int index = 0; index < 8; index++)
            {
                baseRear[index] = Positions[13 + index];
            }

            Vector2[] coiled = new Vector2[8];
            coiled[0] = fulcrum;
            for (int index = 1; index < 8; index++)
            {
                float progress = index / 7f;
                Vector2 rel = baseRear[index] - fulcrum;
                Vector2 rotated = rel.RotatedBy(MathHelper.ToRadians(12f * progress));
                rotated.X *= 0.85f;
                rotated.Y += 14f * progress;
                coiled[index] = fulcrum + rotated;
            }
            SolveRigidRearChain(coiled, fulcrum);

            Vector2[] lashed = new Vector2[8];
            lashed[0] = fulcrum;
            for (int index = 1; index < 8; index++)
            {
                float progress = index / 7f;
                Vector2 rel = baseRear[index] - fulcrum;
                Vector2 rotated = rel.RotatedBy(MathHelper.ToRadians(-62f * MathHelper.SmoothStep(0.35f, 1f, progress)));
                rotated.X += 42f * progress;
                rotated.Y -= 38f * progress;
                lashed[index] = fulcrum + rotated;
            }
            SolveRigidRearChain(lashed, fulcrum);

            Vector2[] active = new Vector2[8];
            float lashHold = 8f;
            if (clock < tell)
            {
                float raw = MathHelper.Clamp(clock / (float)Math.Max(1, tell), 0f, 1f);
                float coil = 1f - MathF.Pow(1f - raw, 2.2f);
                for (int index = 0; index < 8; index++)
                {
                    active[index] = Vector2.Lerp(baseRear[index], coiled[index], coil);
                }
            }
            else if (clock <= tell + strike)
            {
                float raw = MathHelper.Clamp((clock - tell) / (float)Math.Max(1, strike), 0f, 1f);
                float snap = MathHelper.SmoothStep(0f, 1f, MathF.Pow(raw, 0.72f));
                for (int index = 0; index < 8; index++)
                {
                    active[index] = Vector2.Lerp(coiled[index], lashed[index], snap);
                }
            }
            else
            {
                float after = clock - tell - strike;
                float recover = 0f;
                if (after > lashHold)
                {
                    recover = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((after - lashHold) / Math.Max(1f, returnTicks - lashHold), 0f, 1f));
                }
                for (int index = 0; index < 8; index++)
                {
                    active[index] = Vector2.Lerp(lashed[index], baseRear[index], recover);
                }
            }

            SolveRigidRearChain(active, fulcrum);
            Vector2 originalTailAnchor = Positions[20];
            float originalTailAngle = Angles[20];

            for (int index = 0; index < 8; index++)
            {
                Positions[13 + index] = active[index];
                if (index > 0)
                {
                    Vector2 tangent = active[index] - active[index - 1];
                    Angles[13 + index] = MathHelper.ToDegrees(MathF.Atan2(tangent.Y, Math.Abs(tangent.X)));
                    Projections[13 + index] = 1;
                }
            }

            float extraWhipTilt = 0f;
            if (clock >= tell && clock <= tell + strike + lashHold)
            {
                float lashPower = MathHelper.Clamp((clock - tell) / (float)Math.Max(1, strike), 0f, 1f);
                extraWhipTilt = -18f * lashPower;
            }
            float tailTurn = MathHelper.ToRadians(Angles[20] - originalTailAngle + extraWhipTilt);
            for (int index = 21; index < 25; index++)
            {
                Positions[index] = active[7] + (Positions[index] - originalTailAnchor).RotatedBy(tailTurn);
                Angles[index] += MathHelper.ToDegrees(tailTurn);
            }

            // Keep all 6 feet planted while the rear spine and tail coil and lash.
            foreach (Limb limb in Data.Limbs)
            {
                SetLimb(limb, Positions[limb.Upper + 2]);
            }
        }

        static void SolveRigidRearChain(Vector2[] chain, Vector2 fulcrum)
        {
            chain[0] = fulcrum;
            for (int index = 1; index < chain.Length; index++)
            {
                chain[index] = chain[index - 1] + (chain[index] - chain[index - 1]).SafeNormalize(Vector2.UnitX) * 42f;
            }
        }

        internal void PoseStagger(int clock)
        {
            // Slump the front half and skull heavily downward with a subtle rattle so poise breaks read instantly.
            float slumpIn = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(clock / 12f, 0f, 1f));
            float slumpOut = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((clock - 46f) / 19f, 0f, 1f));
            float slump = slumpIn * (1f - slumpOut);
            float rattle = MathF.Sin(clock * 0.65f) * 3f * slump;

            Vector2 fulcrum = Positions[12];
            Vector2[] front = new Vector2[12];
            for (int index = 0; index < 12; index++)
            {
                float weight = (11 - index) / 11f;
                Vector2 point = Positions[index + 1];
                point.Y += 48f * slump * weight + rattle * weight;
                point.X += 14f * slump * weight;
                front[index] = point;
            }

            front[11] = fulcrum;
            for (int index = 10; index >= 0; index--)
            {
                front[index] = front[index + 1] + (front[index] - front[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
            }

            for (int index = 0; index < 12; index++)
            {
                Positions[index + 1] = front[index];
                if (index < 11)
                {
                    Vector2 tangent = front[index + 1] - front[index];
                    Angles[index + 1] = MathHelper.ToDegrees(MathF.Atan2(tangent.Y, Math.Abs(tangent.X)));
                }
            }
            Positions[0] = front[0];
            Angles[0] = Angles[1] - 22f * slump + rattle * 0.8f;

            foreach (Limb limb in Data.Limbs)
            {
                SetLimb(limb, Positions[limb.Upper + 2]);
            }
        }

        internal void PoseTurnSmash(float clipTime, Vector2 localTarget)
        {
            // During the overhead flip (clipTime 50..112), drive the curled head down to floor level toward the player.
            if (clipTime < 50f || clipTime > 112f)
            {
                return;
            }

            float blend = 1f;
            if (clipTime < 82f)
            {
                float progress = (clipTime - 50f) / 32f;
                blend = progress * progress * (3f - 2f * progress);
            }
            else if (clipTime > 90f)
            {
                float recover = (clipTime - 90f) / 22f;
                blend = 1f - recover * recover * (3f - 2f * recover);
            }

            if (blend <= 0.001f)
            {
                return;
            }

            // Record pre-smash positions so attached front limbs follow their parent segments cleanly.
            Vector2[] originalPositions = new Vector2[12];
            for (int index = 0; index < 12; index++)
            {
                originalPositions[index] = Positions[index];
            }

            // Compute desired head smash offset: drop down to the real floor level (-22px) and reach subtly toward localTarget.X.
            Vector2 naturalHead = Positions[0];
            float desiredShiftX = 0f;
            float targetFloorY = 0f;
            if (localTarget != Vector2.Zero)
            {
                desiredShiftX = MathHelper.Clamp(localTarget.X - naturalHead.X, -135f, 135f);
                targetFloorY = localTarget.Y;
            }
            float desiredShiftY = Math.Max(0f, (targetFloorY - 22f) - naturalHead.Y);
            Vector2 headOffset = new Vector2(desiredShiftX, desiredShiftY) * blend;

            Vector2 fulcrum = Positions[11];
            Vector2[] front = new Vector2[11];
            for (int index = 0; index < 11; index++)
            {
                float weight = (10 - index) / 10f;
                float curve = weight * weight;
                front[index] = Positions[index + 1] + headOffset * curve;
            }

            // Enforce exact 42px rigid segment spacing backward from the fulcrum so segments never tear or stretch.
            front[10] = fulcrum;
            for (int index = 9; index >= 0; index--)
            {
                Vector2 direction = (front[index] - front[index + 1]).SafeNormalize(Vector2.UnitY);
                front[index] = front[index + 1] + direction * 42f;
            }

            for (int index = 0; index < 10; index++)
            {
                Vector2 oldTangent = originalPositions[index + 2] - originalPositions[index + 1];
                Vector2 newTangent = front[index + 1] - front[index];
                float angleDelta = MathHelper.WrapAngle(MathF.Atan2(newTangent.Y, newTangent.X) - MathF.Atan2(oldTangent.Y, oldTangent.X));
                Positions[index + 1] = front[index];
                Angles[index + 1] += MathHelper.ToDegrees(angleDelta) * Projections[index + 1];
            }

            Vector2 oldHeadTangent = originalPositions[2] - originalPositions[1];
            Vector2 newHeadTangent = front[1] - front[0];
            float headDelta = MathHelper.WrapAngle(MathF.Atan2(newHeadTangent.Y, newHeadTangent.X) - MathF.Atan2(oldHeadTangent.Y, oldHeadTangent.X));
            Positions[0] = front[0];
            Angles[0] += (MathHelper.ToDegrees(headDelta) + 18f * blend) * Projections[0];

            // Carry any front legs mounted on the bent spine segments along with their parent sockets.
            foreach (Limb limb in Data.Limbs)
            {
                if (limb.Parent >= 1 && limb.Parent <= 10)
                {
                    Vector2 socketDelta = Positions[limb.Parent] - originalPositions[limb.Parent];
                    Positions[limb.Upper] += socketDelta;
                    Positions[limb.Upper + 1] += socketDelta;
                    Positions[limb.Upper + 2] += socketDelta;
                }
            }
        }

        internal void SetLimb(Limb limb, Vector2 target)
        {
            int index = limb.Upper;
            Vector2 hip = Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
            Vector2 upper = new(limb.UpperVector[0], limb.UpperVector[1]);
            Vector2 lower = new(limb.LowerVector[0], limb.LowerVector[1]);
            float upperLength = upper.Length();
            float lowerLength = lower.Length();
            Vector2 delta = target - hip;
            float distance = MathHelper.Clamp(delta.Length(), Math.Abs(upperLength - lowerLength) + 0.1f, upperLength + lowerLength - 0.1f);
            Vector2 direction = delta.SafeNormalize(Vector2.UnitY);
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float height = MathF.Sqrt(Math.Max(0f, upperLength * upperLength - along * along));
            float side = -1f;
            if (upper.X * lower.Y - upper.Y * lower.X < 0f)
            {
                side = 1f;
            }
            int projection = Projections[index];
            Vector2 knee = hip + direction * along + new Vector2(-direction.Y, direction.X) * height * side * projection;
            Vector2 ankle = hip + direction * distance;
            Positions[index] = hip;
            Positions[index + 1] = knee;
            Positions[index + 2] = ankle;
            Vector2 first = knee - hip;
            Vector2 second = ankle - knee;
            Angles[index] = MathHelper.ToDegrees(MathF.Atan2(first.Y, first.X * projection) - upper.ToRotation());
            Angles[index + 1] = MathHelper.ToDegrees(MathF.Atan2(second.Y, second.X * projection) - lower.ToRotation());
        }

        internal void Draw(SpriteBatch batch, Vector2 root, int facing, Color color, float red, float alpha, float groundClip = float.MaxValue, float[] partFlashes = null, float[] partGlows = null)
        {
            DrawPose(batch, root, facing, Positions, Angles, Projections, color, red, alpha, groundClip, partFlashes, partGlows, additiveGhost: false);
        }

        internal void DrawAfterimage(SpriteBatch batch, Vector2 root, int facing, Vector2[] ghostPositions, float[] ghostAngles, int[] ghostProjections, Color tint)
        {
            DrawPose(batch, root, facing, ghostPositions, ghostAngles, ghostProjections, tint, 0f, 1f, float.MaxValue, null, null, additiveGhost: true);
        }

        void DrawPose(SpriteBatch batch, Vector2 root, int facing, Vector2[] posePositions, float[] poseAngles, int[] poseProjections,
            Color color, float red, float alpha, float groundClip, float[] partFlashes, float[] partGlows, bool additiveGhost)
        {
            foreach (int index in drawOrder)
            {
                Part part = Data.Parts[index];
                int angle = ((int)MathF.Round(poseAngles[index]) % 360 + 360) % 360;
                string key = part.Image + ":" + angle;
                if (!rasters.TryGetValue(key, out Raster raster))
                {
                    // Bound rotations across long fights; every body instance shares the same texture cache.
                    if (rasters.Count >= 2048)
                    {
                        string oldest = rasterOrder.Dequeue();
                        rasters[oldest].Texture.Dispose();
                        rasters.Remove(oldest);
                    }
                    raster = Rasterize(part, angle);
                    rasters.Add(key, raster);
                    rasterOrder.Enqueue(key);
                }
                int mirror = poseProjections[index];
                if (facing > 0)
                {
                    mirror *= -1;
                }
                Vector2 local = posePositions[index];
                if (facing > 0)
                {
                    local.X *= -1f;
                }
                Vector2 offset = raster.Offset;
                SpriteEffects effects = SpriteEffects.None;
                if (mirror < 0)
                {
                    offset.X = -offset.X - raster.Texture.Width * 2f;
                    effects = SpriteEffects.FlipHorizontally;
                }
                Vector2 world = root + local + offset;
                world.X = MathF.Round(world.X / 2f) * 2f;
                world.Y = MathF.Round(world.Y / 2f) * 2f;
                int rows = Math.Min(raster.Texture.Height, (int)MathF.Max(0f, (groundClip - world.Y) / 2f));
                if (groundClip == float.MaxValue)
                {
                    rows = raster.Texture.Height;
                }
                if (rows <= 0)
                {
                    continue;
                }
                Rectangle source = new(0, 0, raster.Texture.Width, rows);
                if (additiveGhost)
                {
                    batch.Draw(raster.Texture, world - Main.screenPosition, source, color, 0f, Vector2.Zero, 2f, effects, 0f);
                    continue;
                }
                float partGlow = red * 0.12f;
                if (index == 0)
                {
                    partGlow = red;
                }
                if (partGlows != null && index < partGlows.Length && partGlows[index] > partGlow)
                {
                    partGlow = partGlows[index];
                }
                Color tint = Color.Lerp(color, new Color(255, 55, 50), partGlow * 0.72f);
                if (partFlashes != null && index < partFlashes.Length && partFlashes[index] > 0.01f)
                {
                    tint = Color.Lerp(tint, new Color(255, 245, 225), partFlashes[index] * 0.78f);
                }
                tint *= alpha;
                if (partGlow > 0.01f)
                {
                    Color aura = new Color(185, 22, 24, 0) * (partGlow * alpha * 0.48f);
                    foreach (Vector2 border in new[] { new Vector2(-4, 0), new Vector2(4, 0), new Vector2(0, -4), new Vector2(0, 4) })
                    {
                        batch.Draw(raster.Texture, world + border - Main.screenPosition, source, aura, 0f, Vector2.Zero, 2f, effects, 0f);
                    }
                }
                batch.Draw(raster.Texture, world - Main.screenPosition, source, tint, 0f, Vector2.Zero, 2f, effects, 0f);
            }
        }

        static Raster Rasterize(Part part, int degrees)
        {
            if (!sources.TryGetValue(part.Image, out Color[] pixels))
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(AncientCentipede)) + "_" + part.Image;
                // CPU sampling cannot use AsyncLoad's temporary 1x1 texture; cache only the completed native image.
                Texture2D texture = ModContent.Request<Texture2D>(path, ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;

                if (texture.Width != part.Size[0] || texture.Height != part.Size[1])
                {
                    throw new InvalidOperationException($"Centipede rig texture '{path}' is {texture.Width}x{texture.Height}; expected {part.Size[0]}x{part.Size[1]}.");
                }

                pixels = new Color[texture.Width * texture.Height];
                texture.GetData(pixels);
                sources.Add(part.Image, pixels);
            }
            Vector2 pivot = new Vector2(part.Pivot[0], part.Pivot[1]) / 2f;
            float radians = MathHelper.ToRadians(degrees);
            Vector2 minimum = new(float.MaxValue);
            Vector2 maximum = new(float.MinValue);
            foreach (Vector2 corner in new[] { Vector2.Zero, new Vector2(part.Size[0] / 2f, 0), new Vector2(0, part.Size[1] / 2f), new Vector2(part.Size[0] / 2f, part.Size[1] / 2f) })
            {
                Vector2 rotated = (corner - pivot).RotatedBy(radians);
                minimum = Vector2.Min(minimum, rotated);
                maximum = Vector2.Max(maximum, rotated);
            }
            int left = (int)MathF.Floor(minimum.X) - 1;
            int top = (int)MathF.Floor(minimum.Y) - 1;
            int width = Math.Max(1, (int)MathF.Ceiling(maximum.X) - left + 1);
            int height = Math.Max(1, (int)MathF.Ceiling(maximum.Y) - top + 1);
            Color[] output = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 sample = new Vector2(left + x + 0.5f, top + y + 0.5f).RotatedBy(-radians) + pivot;
                    int sourceX = (int)MathF.Floor(sample.X) * 2;
                    int sourceY = (int)MathF.Floor(sample.Y) * 2;
                    if (sourceX >= 0 && sourceX < part.Size[0] && sourceY >= 0 && sourceY < part.Size[1])
                    {
                        output[y * width + x] = pixels[sourceY * part.Size[0] + sourceX];
                    }
                }
            }
            Texture2D result = new(Main.instance.GraphicsDevice, width, height);
            result.SetData(output);
            return new Raster { Texture = result, Offset = new Vector2(left, top) * 2f };
        }
    }
}
