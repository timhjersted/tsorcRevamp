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
            foreach (Raster raster in rasters.Values)
            {
                raster.Texture.Dispose();
            }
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
                Angles[index] = MathHelper.Lerp(first[2], second[2], blend);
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

        internal void PoseAttack(AncientCentipede.Move move, int clock, int tellOverride = -1, int returnTicks = 32)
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

        internal void Draw(SpriteBatch batch, Vector2 root, int facing, Color color, float red, float alpha, float groundClip = float.MaxValue)
        {
            foreach (int index in drawOrder)
            {
                Part part = Data.Parts[index];
                int angle = ((int)MathF.Round(Angles[index]) % 360 + 360) % 360;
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
                int mirror = Projections[index];
                if (facing > 0)
                {
                    mirror *= -1;
                }
                Vector2 local = Positions[index];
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
                float partGlow = red * 0.12f;
                if (index == 0)
                {
                    partGlow = red;
                }
                Color tint = Color.Lerp(color, new Color(255, 55, 50), partGlow * 0.65f) * alpha;
                if (partGlow > 0f)
                {
                    Color aura = new Color(160, 12, 20, 0) * (partGlow * alpha * 0.42f);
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
