using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends
{
    // Pure pose evaluation also serves the offline harness; graphics are created only by Draw.
    internal sealed class EarthFiendLichRig
    {
        public sealed class Part
        {
            public string Name { get; set; }
            public int Parent { get; set; }
            public float[] Pivot { get; set; }
            public float[] Attach { get; set; }
            public float Rest { get; set; }
            public float Z { get; set; }
            public int[] Crop { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
            public int Frames { get; set; }
        }

        public sealed class Clip
        {
            public int Length { get; set; }
            public bool Loop { get; set; }
            public float[][][] Poses { get; set; }
        }

        public sealed class Definition
        {
            public string Format { get; set; }
            public float[] Ground { get; set; }
            public Part[] Parts { get; set; }
            public Dictionary<string, Clip> Clips { get; set; }
        }

        sealed class Raster
        {
            internal Texture2D Texture;
            internal Vector2 Offset;
        }

        internal sealed class Snapshot
        {
            internal Vector2 Feet;
            internal int Facing;
            internal Vector2[] Positions;
            internal float[] Angles;
            internal int[] Frames;
            internal bool AimingStaff;
            internal float GripSlide;
            internal Color Tint;
            internal int Age;
            internal int MaxAge;
        }

        static Definition definition;
        static readonly Dictionary<string, Raster> rasters = new();
        static readonly Dictionary<int, Color[]> sourcePixels = new();
        readonly Definition data;
        readonly Vector2[] positions;
        readonly float[] angles;
        readonly int[] frames;
        readonly int[] order;
        readonly int[] castOrder;
        bool aimingStaff;
        readonly Dictionary<string, int> indices = new();

        // Staff texture: head tip y=18, butt tip y=174, authored grip (pivot) y=66.
        public const float StaffHeadY = 18f;
        public const float StaffButtY = 174f;
        public const float StaffPivotY = 66f;
        // Casting grip 20% from the head; melee grip 20% from the butt for a long reach.
        public const float CastGripSlide = StaffHeadY + (StaffButtY - StaffHeadY) * 0.2f - StaffPivotY;
        public const float MeleeGripSlide = StaffButtY - (StaffButtY - StaffHeadY) * 0.2f - StaffPivotY;

        // How far the hand sits from the authored pivot along the staff, toward the butt (texture px).
        // Not reset by Evaluate: the owner sets it every tick.
        internal float GripSlide = CastGripSlide;

        internal EarthFiendLichRig(Mod mod, Definition input = null)
        {
            if (input != null)
            {
                definition = input;
            }
            if (definition == null)
            {
                string assetPath = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig));
                string path = assetPath.Substring(mod.Name.Length + 1) + "/Rig.json";
                definition = JsonSerializer.Deserialize<Definition>(mod.GetFileBytes(path));
                if (definition == null || definition.Format != "lich-native-1")
                {
                    throw new InvalidOperationException("Invalid Earth King Lich rig metadata.");
                }
            }

            data = definition;
            positions = new Vector2[data.Parts.Length];
            angles = new float[data.Parts.Length];
            frames = new int[data.Parts.Length];
            order = new int[data.Parts.Length];

            for (int index = 0; index < data.Parts.Length; index++)
            {
                Part part = data.Parts[index];
                if (part.Parent >= index)
                {
                    throw new InvalidOperationException("Lich rig parents must precede their children.");
                }
                indices.Add(part.Name, index);
                order[index] = index;
            }

            Array.Sort(order, (first, second) => data.Parts[first].Z.CompareTo(data.Parts[second].Z));
            castOrder = (int[])order.Clone();
            Array.Sort(castOrder, (first, second) =>
            {
                float firstDepth = data.Parts[first].Z;
                float secondDepth = data.Parts[second].Z;
                if (data.Parts[first].Name == "Staff")
                {
                    firstDepth = 58f;
                }
                else if (data.Parts[first].Name == "FarGripHand")
                {
                    firstDepth = 59f;
                }
                if (data.Parts[second].Name == "Staff")
                {
                    secondDepth = 58f;
                }
                else if (data.Parts[second].Name == "FarGripHand")
                {
                    secondDepth = 59f;
                }
                return firstDepth.CompareTo(secondDepth);
            });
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
            sourcePixels.Clear();
            definition = null;
        }

        internal void Evaluate(string action, float tick, string movement, float stride, float blend)
        {
            aimingStaff = false;
            Clip clip = data.Clips[action];
            Clip motion = data.Clips[movement];
            float actionTime = MathHelper.Clamp(tick, 0f, clip.Length);
            if (clip.Loop)
            {
                actionTime = (tick % clip.Length + clip.Length) % clip.Length;
            }
            float motionTime = (stride % motion.Length + motion.Length) % motion.Length;
            int actionBefore = (int)actionTime;
            int actionAfter = Math.Min(actionBefore + 1, clip.Length);
            int motionBefore = (int)motionTime;
            int motionAfter = Math.Min(motionBefore + 1, motion.Length);

            for (int index = 0; index < data.Parts.Length; index++)
            {
                Part part = data.Parts[index];
                float[] first = clip.Poses[actionBefore][index];
                float[] second = clip.Poses[actionAfter][index];
                float amount = actionTime - actionBefore;
                float localAngle = MathHelper.Lerp(first[0], second[0], amount);
                float offsetX = MathHelper.Lerp(first[1], second[1], amount);
                float offsetY = MathHelper.Lerp(first[2], second[2], amount);
                int frame = (int)first[3];
                bool leg = part.Name.EndsWith("Thigh") || part.Name.EndsWith("Shin") || part.Name.EndsWith("Foot");
                bool cloth = part.Name.StartsWith("Cape") || part.Name.StartsWith("Robe") || part.Name == "CrownRibbon";
                bool useMotion = leg || cloth || action == "idle" || action == "hover";

                if (useMotion)
                {
                    float[] moveFirst = motion.Poses[motionBefore][index];
                    float[] moveSecond = motion.Poses[motionAfter][index];
                    float moveAmount = motionTime - motionBefore;
                    float weight = blend;
                    if (movement == "hover")
                    {
                        weight = 1f;
                    }
                    localAngle = MathHelper.Lerp(localAngle, MathHelper.Lerp(moveFirst[0], moveSecond[0], moveAmount), weight);
                    offsetX = MathHelper.Lerp(offsetX, MathHelper.Lerp(moveFirst[1], moveSecond[1], moveAmount), weight);
                    offsetY = MathHelper.Lerp(offsetY, MathHelper.Lerp(moveFirst[2], moveSecond[2], moveAmount), weight);
                    if (weight >= 0.5f)
                    {
                        frame = (int)moveFirst[3];
                    }
                }

                // Levitation and leap height belong to world physics. Preserve only small local bob.
                if (part.Name == "Torso" && (action == "jump" || movement == "hover"))
                {
                    offsetY = 0f;
                }
                // Stagger hunch: the torso (root, pivot at the hips) leans forward (-X is forward, so a negative angle),
                // the head drops further, and the legs and robe skirt counter-rotate so they keep hanging straight.
                if (Hunch > 0.001f)
                {
                    if (part.Name == "Torso")
                    {
                        localAngle -= Hunch;
                    }
                    else if (part.Name == "Head")
                    {
                        localAngle -= HeadDroop;
                    }
                    else if (part.Parent == 0 && (leg || part.Name.StartsWith("Robe") || part.Name == "InnerRobeLining"))
                    {
                        localAngle += Hunch;
                    }
                }
                Vector2 placed = new(part.Attach[0], part.Attach[1]);
                float angle = part.Rest + localAngle;
                if (part.Parent >= 0)
                {
                    Part parent = data.Parts[part.Parent];
                    Vector2 offset = placed - new Vector2(parent.Pivot[0], parent.Pivot[1]);
                    placed = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                    angle += angles[part.Parent];
                }
                positions[index] = placed + new Vector2(offsetX, offsetY);
                angles[index] = angle;
                frames[index] = Math.Clamp(frame, 0, part.Frames - 1);
            }
        }

        internal Vector2 Point(string name, Vector2 point, Vector2 feet, int facing)
        {
            int index = indices[name];
            Part part = data.Parts[index];
            Vector2 offset = point - new Vector2(part.Pivot[0], part.Pivot[1]);
            if (index == indices["Staff"])
            {
                offset.Y -= GripSlide;
            }
            Vector2 placed = positions[index] + offset.RotatedBy(MathHelper.ToRadians(angles[index]));
            placed -= new Vector2(data.Ground[0], data.Ground[1]);
            if (facing > 0)
            {
                placed.X = -placed.X;
            }
            return feet + placed;
        }

        internal void AimStaff(float desired, float amount)
        {
            aimingStaff = amount > 0.01f;
            int hand = indices["FarGripHand"];
            int staff = indices["Staff"];
            float difference = MathHelper.WrapAngle(MathHelper.ToRadians(desired - angles[hand]));
            angles[hand] += MathHelper.ToDegrees(difference) * amount;
            angles[staff] = angles[hand];
            positions[staff] = positions[hand] + new Vector2(-16f, 0f).RotatedBy(MathHelper.ToRadians(angles[hand]));
        }

        internal void PlantStaff(float amount)
        {
            int upper = indices["FarUpperArm"];
            int lower = indices["FarForearm"];
            int hand = indices["FarGripHand"];
            int staff = indices["Staff"];
            // Keep the butt on the floor whatever the grip: hand height = distance from grip to butt.
            float gripToButt = StaffButtY - (StaffPivotY + GripSlide);
            Vector2 wrist = Vector2.Lerp(positions[hand], new Vector2(data.Ground[0] - 34f, data.Ground[1] - gripToButt), amount);
            Vector2 delta = wrist - positions[upper];
            float distance = MathHelper.Clamp(delta.Length(), 1f, 63f);
            Vector2 tangent = delta.SafeNormalize(Vector2.UnitY);
            wrist = positions[upper] + tangent * distance;
            float perpendicular = MathF.Sqrt(32f * 32f - distance * distance / 4f);
            Vector2 elbow = positions[upper] + tangent * (distance / 2f) + new Vector2(tangent.Y, -tangent.X) * perpendicular;
            angles[upper] = MathHelper.ToDegrees((elbow - positions[upper]).ToRotation()) - 90f;
            angles[lower] = MathHelper.ToDegrees((wrist - elbow).ToRotation()) - 90f;
            positions[lower] = elbow;
            positions[hand] = wrist;
            AimStaff(0f, amount);
            foreach (string name in new[] { "FarSleeve", "FarSleeveLining" })
            {
                int index = indices[name];
                Part part = data.Parts[index];
                Part parent = data.Parts[part.Parent];
                Vector2 offset = new(part.Attach[0] - parent.Pivot[0], part.Attach[1] - parent.Pivot[1]);
                positions[index] = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                angles[index] = angles[upper] + part.Rest;
            }
        }

        internal void PoseDash(float amount, float lift = 0f)
        {
            // Keep the body upright and the feet in their standing pose; only the gripping arm presents the staff.
            int arm = indices["FarUpperArm"];
            int forearm = indices["FarForearm"];
            int hand = indices["FarGripHand"];
            Vector2 desired = positions[arm] + new Vector2(-24f - lift * 28f, 58f - lift * 38f);
            Vector2 wrist = Vector2.Lerp(positions[hand], desired, amount);
            Vector2 reach = wrist - positions[arm];
            float length = MathHelper.Clamp(reach.Length(), 1f, 63f);
            Vector2 tangent = reach.SafeNormalize(-Vector2.UnitX);
            float bend = MathF.Sqrt(32f * 32f - length * length / 4f);
            Vector2 elbow = positions[arm] + tangent * length / 2f + new Vector2(tangent.Y, -tangent.X) * bend;
            positions[forearm] = elbow;
            positions[hand] = positions[arm] + tangent * length;
            angles[arm] = MathHelper.ToDegrees((elbow - positions[arm]).ToRotation()) - 90f;
            angles[forearm] = MathHelper.ToDegrees((positions[hand] - elbow).ToRotation()) - 90f;
            AimStaff(-90f, amount);
            foreach (string name in new[] { "FarSleeve", "FarSleeveLining" })
            {
                int index = indices[name];
                Part part = data.Parts[index];
                Part parent = data.Parts[part.Parent];
                Vector2 offset = new(part.Attach[0] - parent.Pivot[0], part.Attach[1] - parent.Pivot[1]);
                positions[index] = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                angles[index] = angles[arm] + part.Rest;
            }
        }

        /// <summary>Degrees the torso leans forward at the hips, and the extra head drop, applied inside Evaluate.
        /// Set before Evaluate each frame (0 = off).</summary>
        internal float Hunch;
        internal float HeadDroop;

        /// <summary>Stagger: both arms hang heavy, the staff arm sags low and forward and the staff tips down toward the
        /// ground. Call after Evaluate (with Hunch set) so the shoulders already follow the lean.</summary>
        internal void PoseStagger(float amount)
        {
            if (amount <= 0.001f)
            {
                return;
            }
            foreach (string side in new[] { "Near", "Far" })
            {
                int upper = indices[side + "UpperArm"];
                int lower = indices[side + "Forearm"];
                int hand = indices[side == "Far" ? "FarGripHand" : "NearOpenHand"];
                Vector2 shoulder = positions[upper];
                // Far (staff) hand hangs low in front; the near hand dangles just ahead of the body.
                Vector2 wanted = shoulder + (side == "Far" ? new Vector2(-18f, 58f) : new Vector2(-9f, 57f));
                Vector2 wrist = Vector2.Lerp(positions[hand], wanted, amount);
                Vector2 delta = wrist - shoulder;
                float distance = MathHelper.Clamp(delta.Length(), 1f, 63f);
                Vector2 direction = delta.SafeNormalize(Vector2.UnitY);
                float bend = MathF.Sqrt(32f * 32f - distance * distance / 4f);
                Vector2 elbow = shoulder + direction * distance / 2f + new Vector2(direction.Y, -direction.X) * bend;
                positions[lower] = elbow;
                positions[hand] = shoulder + direction * distance;
                angles[upper] = MathHelper.ToDegrees((elbow - shoulder).ToRotation()) - 90f;
                angles[lower] = MathHelper.ToDegrees((positions[hand] - elbow).ToRotation()) - 90f;
                if (side == "Near")
                {
                    angles[hand] = angles[lower];
                }
            }
            // Staff tipped forward and down, head toward the floor in front of him.
            AimStaff(-128f, amount);
            for (int index = 0; index < data.Parts.Length; index++)
            {
                Part part = data.Parts[index];
                if (part.Name.Contains("Sleeve"))
                {
                    Part parent = data.Parts[part.Parent];
                    Vector2 offset = new(part.Attach[0] - parent.Pivot[0], part.Attach[1] - parent.Pivot[1]);
                    positions[index] = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                    angles[index] = angles[part.Parent] + part.Rest;
                }
            }
        }

        internal void PoseSummon(float amount)
        {
            // Raise both hands through the native two-bone arms. Sleeve and lining layers follow the new joints.
            foreach (string side in new[] { "Near", "Far" })
            {
                int upper = indices[side + "UpperArm"];
                int lower = indices[side + "Forearm"];
                string handName = "NearOpenHand";
                float spread = 38f;
                if (side == "Far")
                {
                    handName = "FarGripHand";
                    spread = -38f;
                }
                int hand = indices[handName];
                Vector2 shoulder = positions[upper];
                Vector2 wanted = shoulder + new Vector2(spread, -43f);
                Vector2 wrist = Vector2.Lerp(positions[hand], wanted, amount);
                Vector2 delta = wrist - shoulder;
                float distance = MathHelper.Clamp(delta.Length(), 1f, 63f);
                Vector2 direction = delta.SafeNormalize(-Vector2.UnitY);
                float bend = MathF.Sqrt(32f * 32f - distance * distance / 4f);
                Vector2 elbow = shoulder + direction * distance / 2f + new Vector2(-direction.Y, direction.X) * bend;
                positions[lower] = elbow;
                positions[hand] = shoulder + direction * distance;
                angles[upper] = MathHelper.ToDegrees((elbow - shoulder).ToRotation()) - 90f;
                angles[lower] = MathHelper.ToDegrees((positions[hand] - elbow).ToRotation()) - 90f;
                angles[hand] = angles[lower];
            }
            AimStaff(0f, amount);
            for (int index = 0; index < data.Parts.Length; index++)
            {
                Part part = data.Parts[index];
                if (part.Name.Contains("Sleeve"))
                {
                    Part parent = data.Parts[part.Parent];
                    Vector2 offset = new(part.Attach[0] - parent.Pivot[0], part.Attach[1] - parent.Pivot[1]);
                    positions[index] = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                    angles[index] = angles[part.Parent] + part.Rest;
                }
            }
        }

        internal bool HitsStaff(Rectangle victim, Vector2 previousFeet, Vector2 feet, int facing, float tick)
        {
            // The lower end crosses player height; the entire visible staff is live. Substeps prevent tunneling.
            bool struck = false;
            for (int sample = 0; sample <= 12; sample++)
            {
                float amount = sample / 12f;
                Evaluate("staff_low_sweep", tick - 1f + amount, "idle", 0f, 0f);
                Vector2 anchor = Vector2.Lerp(previousFeet, feet, amount);
                Vector2 butt = Point("Staff", new Vector2(20, 174), anchor, facing);
                Vector2 neck = Point("Staff", new Vector2(20, 36), anchor, facing);
                Vector2 head = Point("Staff", new Vector2(16, 18), anchor, facing);
                Vector2 nearest = Vector2.Clamp(head, victim.TopLeft(), victim.BottomRight());
                float collisionPoint = 0f;
                if (Vector2.DistanceSquared(head, nearest) <= 14f * 14f
                    || Collision.CheckAABBvLineCollision(victim.TopLeft(), victim.Size(), butt, neck, 10f, ref collisionPoint))
                {
                    struck = true;
                    break;
                }
            }
            Evaluate("staff_low_sweep", tick, "idle", 0f, 0f);
            return struck;
        }

        internal Snapshot CaptureSnapshot(Vector2 feet, int facing, Color tint, int maxAge = 12)
        {
            return new Snapshot
            {
                Feet = feet,
                Facing = facing,
                Positions = (Vector2[])positions.Clone(),
                Angles = (float[])angles.Clone(),
                Frames = (int[])frames.Clone(),
                AimingStaff = aimingStaff,
                GripSlide = GripSlide,
                Tint = tint,
                Age = 0,
                MaxAge = maxAge
            };
        }

        internal void DrawAfterimage(SpriteBatch batch, Snapshot snapshot, Color color)
        {
            DrawPose(batch, snapshot.Feet, snapshot.Facing, color, snapshot.Positions, snapshot.Angles, snapshot.Frames, snapshot.AimingStaff, snapshot.GripSlide, 0f, 0f, true);
        }

        internal void Draw(SpriteBatch batch, Vector2 feet, int facing, Color color, float hitFlash = 0f, float phaseGlow = 0f)
        {
            DrawPose(batch, feet, facing, color, positions, angles, frames, aimingStaff, GripSlide, hitFlash, phaseGlow, false);
        }

        void DrawPose(SpriteBatch batch, Vector2 feet, int facing, Color color, Vector2[] posePositions,
            float[] poseAngles, int[] poseFrames, bool poseAimingStaff, float gripSlide, float hitFlash, float phaseGlow, bool ghost)
        {
            if (Main.dedServ)
            {
                return;
            }

            int handIndex = indices["FarGripHand"];
            Vector2 hand = posePositions[handIndex];
            hand.X = MathF.Floor(hand.X / 2f + 0.5f) * 2f;
            hand.Y = MathF.Floor(hand.Y / 2f + 0.5f) * 2f;

            // Aimed casts cross the robe; draw the held staff and its palm over cloth, below the near forearm.
            int[] activeOrder = order;
            if (poseAimingStaff)
            {
                activeOrder = castOrder;
            }

            foreach (int index in activeOrder)
            {
                Part part = data.Parts[index];
                int angle = ((int)MathF.Floor(poseAngles[index] + 0.5f) % 360 + 360) % 360;
                Vector2 anchor = posePositions[index];
                anchor.X = MathF.Floor(anchor.X / 2f + 0.5f) * 2f;
                anchor.Y = MathF.Floor(anchor.Y / 2f + 0.5f) * 2f;
                Vector2 relative = Vector2.Zero;

                if (part.Name == "Staff")
                {
                    angle = ((int)MathF.Floor(poseAngles[handIndex] + 0.5f) % 360 + 360) % 360;
                    relative = new Vector2(-16f, 0f).RotatedBy(MathHelper.ToRadians(angle));
                    // Slide the staff through the hand; the cached raster stays keyed by angle only.
                    anchor = hand + new Vector2(0f, -gripSlide).RotatedBy(MathHelper.ToRadians(angle));
                    anchor.X = MathF.Floor(anchor.X / 2f + 0.5f) * 2f;
                    anchor.Y = MathF.Floor(anchor.Y / 2f + 0.5f) * 2f;
                }

                string key = index + ":" + poseFrames[index] + ":" + angle;
                if (!rasters.TryGetValue(key, out Raster raster))
                {
                    raster = Rasterize(index, poseFrames[index], angle, relative);
                    rasters.Add(key, raster);
                }

                Vector2 placed = anchor - new Vector2(data.Ground[0], data.Ground[1]) + raster.Offset;
                SpriteEffects effects = SpriteEffects.None;
                if (facing > 0)
                {
                    placed.X = -placed.X - raster.Texture.Width * 2f;
                    effects = SpriteEffects.FlipHorizontally;
                }

                Vector2 world = feet + placed;
                world.X = MathF.Floor(world.X / 2f + 0.5f) * 2f;
                world.Y = MathF.Floor(world.Y / 2f + 0.5f) * 2f;

                Color partTint = color;
                if (!ghost)
                {
                    if (phaseGlow > 0.01f)
                    {
                        float glowWeight = phaseGlow * 0.14f;
                        if (part.Name == "Staff" || part.Name == "Head" || part.Name == "CrownRibbon")
                        {
                            glowWeight = phaseGlow * 0.48f;
                        }
                        partTint = Color.Lerp(partTint, new Color(255, 165, 65), glowWeight);
                    }

                    if (hitFlash > 0.01f)
                    {
                        partTint = Color.Lerp(partTint, new Color(255, 244, 218), hitFlash * 0.72f);
                    }
                }

                batch.Draw(raster.Texture, world - Main.screenPosition, null, partTint, 0f, Vector2.Zero, 2f, effects, 0f);
            }
        }

        Raster Rasterize(int index, int frame, int degrees, Vector2 relative)
        {
            Part part = data.Parts[index];
            if (!sourcePixels.TryGetValue(index, out Color[] pixels))
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/" + part.Name;
                // Read the real sprite before caching pixels; AsyncLoad initially exposes a transparent 1x1 texture.
                Texture2D source = ModContent.Request<Texture2D>(path, ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;

                int expectedHeight = part.Height * part.Frames;
                if (source.Width != part.Width || source.Height != expectedHeight)
                {
                    throw new InvalidOperationException($"Lich rig texture '{path}' is {source.Width}x{source.Height}; expected {part.Width}x{expectedHeight}.");
                }

                pixels = new Color[source.Width * source.Height];
                source.GetData(pixels);
                sourcePixels.Add(index, pixels);
            }

            Vector2 pivot = (new Vector2(part.Pivot[0] - part.Crop[0], part.Pivot[1] - part.Crop[1])) / 2f;
            float radians = MathHelper.ToRadians(degrees);
            Vector2 minimum = new(float.MaxValue);
            Vector2 maximum = new(float.MinValue);
            foreach (Vector2 corner in new[] { Vector2.Zero, new Vector2(part.Width / 2f, 0f), new Vector2(0f, part.Height / 2f), new Vector2(part.Width / 2f, part.Height / 2f) })
            {
                Vector2 rotated = (corner - pivot).RotatedBy(radians) + relative / 2f;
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
                    Vector2 target = new Vector2(left + x + 0.5f, top + y + 0.5f) - relative / 2f;
                    Vector2 source = target.RotatedBy(-radians) + pivot;
                    int sourceX = (int)MathF.Floor(source.X) * 2;
                    int sourceY = (int)MathF.Floor(source.Y) * 2;
                    if (sourceX >= 0 && sourceX < part.Width && sourceY >= 0 && sourceY < part.Height)
                    {
                        output[y * width + x] = pixels[(frame * part.Height + sourceY) * part.Width + sourceX];
                    }
                }
            }

            Texture2D texture = new(Main.instance.GraphicsDevice, width, height);
            texture.SetData(output);
            return new Raster { Texture = texture, Offset = new Vector2(left, top) * 2f };
        }
    }
}
