using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;

namespace tsorcRevamp.NPCs.Bosses.Demons
{
    // One pose evaluator for drawing and server-side spell sockets. Data is exported from the approved v3 rig.
    internal sealed class DemonBodyRig
    {
        public sealed class Part
        {
            public string Name { get; set; }
            public int Parent { get; set; }
            public float[] Pivot { get; set; }
            public float[] Attach { get; set; }
            public float Rest { get; set; }
            public float Z { get; set; }
            public int Frames { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
            public string Image { get; set; }
            public bool[] Empty { get; set; }
            public int[][] Bounds { get; set; }
            public float Opacity { get; set; } = 1f;
        }

        public sealed class Clip
        {
            public int Length { get; set; }
            public bool Loop { get; set; }
            public float[][][] Poses { get; set; }
            public Dictionary<int, float[]> Opacity { get; set; }
            public Dictionary<int, bool[]> OpacityHold { get; set; }
            public string DamageShape { get; set; }
            public bool[] Live { get; set; }
            public float[] Travel { get; set; }
            public int FirstLive { get; set; }
            public int LastLive { get; set; }
            public int JumpStart { get; set; } = -1;
            public int Landing { get; set; } = -1;
            public int ApproachStart { get; set; } = -1;
            public int ApproachEnd { get; set; } = -1;
            public float ApproachDistance { get; set; }
            public float ApproachStandoff { get; set; }

            // Authored by AuthorCombatPolish.py. Ticks are clip ticks; -1 / null = the clip has no such moment.
            public int[][] Cuts { get; set; }            // per swing: first tick, last tick, -1 downward / +1 upward
            public int[] Impacts { get; set; }           // the blade meets the ground
            public int RefaceStart { get; set; } = -1;   // harmless stretch between two cuts in which it may turn round
            public int RefaceEnd { get; set; } = -1;
            public int Release { get; set; } = -1;       // the weapon leaves the hand
            public int Grab { get; set; } = -1;          // the hand closes on a planted weapon
            public int PlantEnd { get; set; } = -1;      // the server's choice: another ground stab / Chain Cross' second cut, or stand down
            public int HeadFree { get; set; } = -1;      // the chain's own physics take the mace back from here
            public int[] Whooshes { get; set; }          // the spinning mace passes in front
            public int PoseHold { get; set; } = -1;      // a falling thrust holds this pose until touchdown
            public bool StrikeAtApex { get; set; }       // a leap strikes from the top of its arc, not 10t before landing
        }

        public sealed class HitShape
        {
            public int Part { get; set; }
            public float[][] Rectangles { get; set; }
            public float Radius { get; set; }
        }

        public sealed class Socket
        {
            public int Part { get; set; }
            public float[] Point { get; set; }
        }

        // One frame of the weapon picture as a rigid body, in picture pixels. Gyration is the squared radius of gyration.
        public sealed class WeaponBody
        {
            public float[] Center { get; set; }
            public float Gyration { get; set; }
            public float[][] Outline { get; set; }
        }

        public sealed class Definition
        {
            public string Format { get; set; }
            public string Skin { get; set; }
            public float[] Ground { get; set; }
            public Part[] Parts { get; set; }
            public Dictionary<string, Clip> Clips { get; set; }
            public Dictionary<string, Socket> Sockets { get; set; }
            public Dictionary<string, HitShape> HitShapes { get; set; }
            public WeaponBody[] WeaponBodies { get; set; }
        }

        static readonly Dictionary<DemonTier, Definition> definitions = new Dictionary<DemonTier, Definition>();
        readonly Asset<Texture2D>[] textures; // per part, loaded on the first draw
        readonly Definition data;
        readonly Vector4[] local;
        readonly Vector4[] motion;
        readonly Vector2[] positions;
        readonly float[] angles;
        readonly int[] frames;
        readonly float[] opacities;
        readonly float[] motionOpacities;
        readonly int[] drawOrder;
        readonly int[] axeGripOrder;
        readonly int rearHand;
        readonly Dictionary<string, int> indices = new Dictionary<string, int>();
        readonly Dictionary<int, int> frontSurfaces = new Dictionary<int, int>();
        readonly int torso;
        readonly int head;
        readonly int weapon;
        readonly int[] chainParts; // Registered by name; extra links are appended without changing old pose indices.
        readonly int mace = -1;
        readonly Vector2 ground;

        // Cross-fade between clips: the pose on screen when it changed, and how much of it is still showing (1 -> 0).
        readonly Vector4[] fadePose;
        readonly Vector4[] shownPose;
        float fadeAmount;

        public DemonBodyRig(Mod mod, DemonTier tier) : this(ReadDefinition(mod, tier))
        {
        }

        // Also consumed by the headless runtime harness, without creating a graphics device or a world.
        internal DemonBodyRig(Definition definition)
        {
            data = definition;
            int count = data.Parts.Length;
            local = new Vector4[count];
            motion = new Vector4[count];
            positions = new Vector2[count];
            angles = new float[count];
            frames = new int[count];
            opacities = new float[count];
            motionOpacities = new float[count];
            fadePose = new Vector4[count];
            shownPose = new Vector4[count];
            textures = new Asset<Texture2D>[count];
            drawOrder = new int[count];
            ground = new Vector2(data.Ground[0], data.Ground[1]);

            for (int index = 0; index < count; index++)
            {
                Part part = data.Parts[index];
                if (part.Parent >= index || part.Parent < -1)
                {
                    throw new InvalidDataException("Demon rig parents must precede their children: " + part.Name);
                }

                indices.Add(part.Name, index);
                drawOrder[index] = index;
            }

            Array.Sort(drawOrder, (first, second) =>
            {
                int order = data.Parts[first].Z.CompareTo(data.Parts[second].Z);
                if (order == 0)
                {
                    order = first.CompareTo(second);
                }

                return order;
            });
            torso = indices["Torso"];
            head = indices["Head"];
            weapon = indices["Weapon"];

            if (data.Skin == nameof(DemonTier.Oolacile))
            {
                // Keep the axe over the torso and legs, just behind the near forearm and both near-hand layers.
                int nearForearm = indices["NearForearm"];
                List<int> layers = new List<int>(drawOrder);
                layers.Remove(weapon);
                int axeLayer = layers.IndexOf(nearForearm);
                layers.Insert(axeLayer, weapon);
                drawOrder = layers.ToArray();

                // Only the closed rear grip covers the shaft. The free hand and casting arm stay behind the body.
                rearHand = indices["FarHand"];
                layers.Remove(rearHand);
                int gripLayer = layers.IndexOf(nearForearm);
                layers.Insert(gripLayer, rearHand);
                axeGripOrder = layers.ToArray();
            }

            if (indices.TryGetValue("FlailHead", out int maceIndex))
            {
                mace = maceIndex;
                chainParts = new int[DemonChain.MaxLinks];
                for (int index = 0; index < chainParts.Length; index++)
                {
                    chainParts[index] = indices["Chain" + index];
                }
            }

            foreach (string name in new[] { "NearForearm", "NearHand", "FarForearm", "FarHand" })
            {
                string front = name + "Front";
                if (name.StartsWith("Far", StringComparison.Ordinal))
                {
                    front = "FarCast" + name.Substring(3);
                }

                frontSurfaces.Add(indices[name], indices[front]);
            }
        }

        static Definition ReadDefinition(Mod mod, DemonTier tier)
        {
            if (!definitions.TryGetValue(tier, out Definition definition))
            {
                string skin = tier.ToString();
                string assetRoot = UsefulFunctions.RefactorableFilepath(typeof(DemonBodyRig));
                string relative = assetRoot.Substring(mod.Name.Length + 1) + "/" + skin + "/Rig.json";
                byte[] bytes = mod.GetFileBytes(relative);
                definition = JsonSerializer.Deserialize<Definition>(bytes, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (definition == null || definition.Format != "demon-body-runtime-1" || definition.Skin != skin)
                {
                    throw new InvalidDataException("Invalid demon body metadata: " + relative);
                }

                definitions.Add(tier, definition);
            }

            return definition;
        }

        internal static void Unload()
        {
            definitions.Clear();
        }

        string AssetRoot => UsefulFunctions.RefactorableFilepath(typeof(DemonBodyRig)) + "/" + data.Skin + "/";

        internal Clip GetClip(string name)
        {
            return data.Clips[name];
        }

        internal enum SpearAimMode : byte
        {
            None,
            Thrust,
            Plunge,
            Drag,
        }

        internal static bool IsLive(Clip clip, int tick)
        {
            return clip.Live != null && tick >= 0 && tick < clip.Live.Length && clip.Live[tick];
        }

        // Opaque 2px rows follow the same weapon bone as drawing. Temporal samples prevent the fast head tunnelling.
        // This evaluator is NPC-owned collision scratch; no GPU data or rectangular head-bounds approximation is used.
        internal bool HitsWeapon(string name, int tick, int previousTick, Vector2 feet, Vector2 previousFeet,
            int facing, float scale, float rotation, Rectangle victim, SpearAimMode spearMode = SpearAimMode.None, float spearAimDegrees = 0f, bool forceLive = false)
        {
            Clip clip = data.Clips[name];
            if (!forceLive && !IsLive(clip, tick))
            {
                return false;
            }

            // Sweep from the last tick's pose and feet. The same tick twice is a held pose (a falling thrust): only the feet moved.
            bool continuous = previousTick == tick - 1 || previousTick == tick;
            if ((!forceLive && !IsLive(clip, previousTick)) || !continuous)
            {
                previousTick = tick;
                previousFeet = feet;
            }

            string shapeName = clip.DamageShape;
            if (string.IsNullOrEmpty(shapeName))
            {
                shapeName = "spear_sweep";
            }

            HitShape shape = data.HitShapes[shapeName];
            Part part = data.Parts[shape.Part];
            Evaluate(name, previousTick, "walk_armed", 0f, 0f, false, null, spearMode, spearAimDegrees);
            Vector2 before = WorldPoint(positions[shape.Part], previousFeet, facing, scale, rotation);
            float beforeAngle = angles[shape.Part];
            Evaluate(name, tick, "walk_armed", 0f, 0f, false, null, spearMode, spearAimDegrees);
            Vector2 after = WorldPoint(positions[shape.Part], feet, facing, scale, rotation);
            float angularTravel = Math.Abs(MathHelper.ToRadians(angles[shape.Part] - beforeAngle));
            float travelBound = Vector2.Distance(before, after) + shape.Radius * scale * angularTravel;
            int samples = Math.Max(1, (int)Math.Ceiling(travelBound * 2f));
            Vector2 targetCenter = victim.TopLeft() + victim.Size() * 0.5f;
            Vector2 targetHalf = victim.Size() * 0.5f;

            for (int sample = 0; sample <= samples; sample++)
            {
                float amount = sample / (float)samples;
                float poseTick = MathHelper.Lerp(previousTick, tick, amount);
                Evaluate(name, poseTick, "walk_armed", 0f, 0f, false, null, spearMode, spearAimDegrees);
                Vector2 sampleFeet = Vector2.Lerp(previousFeet, feet, amount);
                float angle = MathHelper.ToRadians(angles[shape.Part]);
                float worldAngle = angle;
                if (facing > 0)
                {
                    worldAngle = -angle;
                }

                worldAngle += rotation;
                float cosine = (float)Math.Cos(worldAngle);
                float sine = (float)Math.Sin(worldAngle);
                Vector2 weaponCenter = WorldPoint(positions[shape.Part], sampleFeet, facing, scale, rotation);
                float broadRadius = shape.Radius * scale + targetHalf.Length();
                if (Vector2.DistanceSquared(weaponCenter, targetCenter) > broadRadius * broadRadius)
                {
                    continue;
                }

                foreach (float[] run in shape.Rectangles)
                {
                    Vector2 center = new Vector2(run[0] + run[2] * 0.5f - part.Pivot[0], run[1] + run[3] * 0.5f - part.Pivot[1]);
                    Vector2 placed = positions[shape.Part] + center.RotatedBy(angle);
                    Vector2 world = WorldPoint(placed, sampleFeet, facing, scale, rotation);
                    Vector2 delta = targetCenter - world;
                    float halfWidth = run[2] * scale * 0.5f;
                    float halfHeight = run[3] * scale * 0.5f;
                    float absoluteCosine = Math.Abs(cosine);
                    float absoluteSine = Math.Abs(sine);

                    // Separating axes of the target and painted run: transparent corners stay harmless.
                    bool separatedX = Math.Abs(delta.X) > targetHalf.X + halfWidth * absoluteCosine + halfHeight * absoluteSine;
                    bool separatedY = Math.Abs(delta.Y) > targetHalf.Y + halfWidth * absoluteSine + halfHeight * absoluteCosine;
                    bool separatedRunX = Math.Abs(delta.X * cosine + delta.Y * sine) > halfWidth + targetHalf.X * absoluteCosine + targetHalf.Y * absoluteSine;
                    bool separatedRunY = Math.Abs(-delta.X * sine + delta.Y * cosine) > halfHeight + targetHalf.X * absoluteSine + targetHalf.Y * absoluteCosine;
                    if (!separatedX && !separatedY && !separatedRunX && !separatedRunY)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        void Sample(string name, float tick, Vector4[] output, float[] opacityOutput)
        {
            Clip clip = data.Clips[name];
            float sampleTick = MathHelper.Clamp(tick, 0f, clip.Length);
            if (clip.Loop && clip.Length > 0)
            {
                sampleTick = tick % clip.Length;
                if (sampleTick < 0f)
                {
                    sampleTick += clip.Length;
                }
            }

            int before = (int)sampleTick;
            int after = Math.Min(before + 1, clip.Length);
            float amount = sampleTick - before;

            for (int index = 0; index < output.Length; index++)
            {
                float[] first = clip.Poses[before][index];
                float[] second = clip.Poses[after][index];
                output[index] = new Vector4(MathHelper.Lerp(first[0], second[0], amount),
                    MathHelper.Lerp(first[1], second[1], amount), MathHelper.Lerp(first[2], second[2], amount), first[3]);

                float opacity = data.Parts[index].Opacity;
                if (clip.Opacity != null && clip.Opacity.TryGetValue(index, out float[] opacityKeys))
                {
                    opacity = MathHelper.Lerp(opacityKeys[before], opacityKeys[after], amount);

                    if (clip.OpacityHold != null && clip.OpacityHold.TryGetValue(index, out bool[] held) && held[before])
                    {
                        opacity = opacityKeys[before];
                    }
                }

                opacityOutput[index] = MathHelper.Clamp(opacity, 0f, 1f);
            }
        }

        // Motion supplies the legs while a spell owns the arms/head. Air poses have no baked world displacement.
        internal void Evaluate(string action, float actionTick, string movement, float movementTick, float movementBlend, bool freeBody, float? headAim, SpearAimMode spearMode = SpearAimMode.None, float spearAimDegrees = 0f)
        {
            Sample(action, actionTick, local, opacities);
            Sample(movement, movementTick, motion, motionOpacities);
            bool walking = movement.StartsWith("walk_armed", StringComparison.Ordinal) || movement.StartsWith("run_", StringComparison.Ordinal);

            for (int index = 0; index < local.Length; index++)
            {
                Part part = data.Parts[index];
                bool leg = part.Name.EndsWith("Thigh", StringComparison.Ordinal) || part.Name.EndsWith("Shin", StringComparison.Ordinal) || part.Name.EndsWith("Foot", StringComparison.Ordinal);
                bool tail = part.Name.StartsWith("Tail", StringComparison.Ordinal);

                if (freeBody)
                {
                    float amount = walking ? movementBlend : 1f;
                    float difference = MathHelper.WrapAngle(MathHelper.ToRadians(motion[index].X - local[index].X));
                    local[index].X += MathHelper.ToDegrees(difference) * amount;
                    local[index].Y = MathHelper.Lerp(local[index].Y, motion[index].Y, amount);
                    local[index].Z = MathHelper.Lerp(local[index].Z, motion[index].Z, amount);
                    opacities[index] = MathHelper.Lerp(opacities[index], motionOpacities[index], amount);

                    if (amount >= 0.5f)
                    {
                        local[index].W = motion[index].W;
                    }
                }
                else if (leg || tail)
                {
                    float amount = walking ? movementBlend : 1f;
                    Vector4 blended = Vector4.Lerp(local[index], motion[index], amount);
                    blended.W = local[index].W;
                    local[index] = blended;
                }
            }

            if (!freeBody)
            {
                float amount = walking ? movementBlend : 1f;
                local[torso].Z += motion[torso].Z * amount;
            }

            if (headAim.HasValue)
            {
                local[head].X = headAim.Value;
            }

            if (fadeAmount > 0f)
            {
                for (int index = 0; index < local.Length; index++)
                {
                    float turn = MathHelper.WrapAngle(MathHelper.ToRadians(fadePose[index].X - local[index].X));
                    local[index].X += MathHelper.ToDegrees(turn) * fadeAmount;
                    local[index].Y = MathHelper.Lerp(local[index].Y, fadePose[index].Y, fadeAmount);
                    local[index].Z = MathHelper.Lerp(local[index].Z, fadePose[index].Z, fadeAmount);
                }
            }

            RebuildPose();

            Clip active = data.Clips[action];
            if (spearMode != SpearAimMode.None && indices.ContainsKey("WeaponFront"))
            {
                if (spearMode == SpearAimMode.Thrust)
                {
                    ApplySpearThrustAim(active, actionTick, spearAimDegrees);
                }
                else if (spearMode == SpearAimMode.Plunge)
                {
                    ApplySpearPlungeAim(spearAimDegrees);
                }
                else if (spearMode == SpearAimMode.Drag)
                {
                    ApplySpearDragPose(spearAimDegrees);
                }
            }

            if (mace >= 0 && active.DamageShape == "mace")
            {
                // Pay out twice the authored eye-to-head path during the visible pre-spin. The same evaluator supplies hits.
                Socket eye = data.Sockets["chainEye"];
                Part eyePart = data.Parts[eye.Part];
                Vector2 offset = new Vector2(eye.Point[0] - eyePart.Pivot[0], eye.Point[1] - eyePart.Pivot[1]);
                Vector2 origin = positions[eye.Part] + offset.RotatedBy(MathHelper.ToRadians(angles[eye.Part]));
                float charge = MathHelper.Clamp(actionTick / Math.Max(1f, active.FirstLive), 0f, 1f);
                float reach = MathHelper.SmoothStep(1f, 2f, charge);
                positions[mace] = origin + (positions[mace] - origin) * reach;
            }
        }

        // Hides both standard and front-layered weapon pieces when the weapon is thrown in the world.
        internal void HideWeapon()
        {
            opacities[weapon] = 0f;
            if (indices.TryGetValue("WeaponFront", out int frontWeapon))
            {
                opacities[frontWeapon] = 0f;
            }
        }

        // Aims the spear downward toward the player during VaultPlunge's apex hang and missile dive.
        void ApplySpearPlungeAim(float diveDegrees)
        {
            local[torso].X = -16f;
            local[head].X = -6f;
            local[head].W = 2f;
            RebuildPose();

            Vector2 shoulder = positions[indices["NearUpperArm"]];
            float diveRadians = MathHelper.ToRadians(diveDegrees);
            Vector2 diveDirection = new Vector2(-(float)Math.Cos(diveRadians), -(float)Math.Sin(diveRadians));
            Vector2 divePerp = new Vector2(-(float)Math.Sin(diveRadians), (float)Math.Cos(diveRadians));
            Vector2 palm = shoulder + diveDirection * 56f + divePerp * 14f;

            float handDegrees = diveDegrees - data.Parts[weapon].Rest;
            ReachArm("Near", palm, handDegrees, true);
            local[weapon].X = 0f;
            local[indices["NearForearmFront"]].W = 0f;
            local[indices["NearHandFront"]].W = 1f;
            int weaponFrontIndex = indices["WeaponFront"];
            opacities[weapon] = 0f;
            opacities[weaponFrontIndex] = 1f;
            local[weaponFrontIndex].W = 0f;
            RebuildPose();
        }

        // Holds the barbed spear tip low against the floor while sprinting in SpearDrag (intensity 0..1).
        void ApplySpearDragPose(float intensity)
        {
            float amount = MathHelper.Clamp(intensity, 0f, 1f);
            local[torso].X = MathHelper.Lerp(local[torso].X, -10f, amount);
            local[torso].Z += 12f * amount;
            local[head].X = MathHelper.Lerp(local[head].X, -5f, amount);
            if (amount > 0.6f)
            {
                local[head].W = 2f;
            }

            RebuildPose();

            Vector2 shoulder = positions[indices["NearUpperArm"]];
            Vector2 dragPalm = shoulder + new Vector2(16f, 64f);
            Vector2 currentPalm = positions[weapon];
            Vector2 palm = Vector2.Lerp(currentPalm, dragPalm, amount);
            float weaponDegrees = MathHelper.Lerp(angles[weapon], -30f, amount);
            float handDegrees = weaponDegrees - data.Parts[weapon].Rest;

            ReachArm("Near", palm, handDegrees, true);
            local[weapon].X = 0f;
            local[indices["NearForearmFront"]].W = 1f;
            local[indices["NearHandFront"]].W = 2f;
            opacities[weapon] = 1f;
            opacities[indices["WeaponFront"]] = 0f;
            RebuildPose();
        }

        // Aims a spear thrust's arm hold position and weapon angle along aimDegrees (0 = level forward, + = upward)
        // inside the shared evaluator so rendering and HitsWeapon collision stay pixel-aligned.
        void ApplySpearThrustAim(Clip clip, float actionTick, float aimDegrees)
        {
            float windupDuration = Math.Max(1f, clip.FirstLive * 0.55f);
            float windupBlend = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(actionTick / windupDuration, 0f, 1f));
            float recoveryStart = clip.LastLive + 12f;
            float recoveryDuration = Math.Max(1f, clip.Length - recoveryStart);
            float recoveryBlend = 1f - MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((actionTick - recoveryStart) / recoveryDuration, 0f, 1f));
            float aimBlend = Math.Min(windupBlend, recoveryBlend);
            if (aimBlend <= 0.001f)
            {
                return;
            }

            int upperArmIndex = indices["NearUpperArm"];
            float baseWeaponDegrees = angles[weapon];
            float targetWeaponDegrees = MathHelper.Lerp(baseWeaponDegrees, aimDegrees, aimBlend);
            Vector2 baseShoulder = positions[upperArmIndex];
            Vector2 basePalm = positions[weapon];

            // Decompose the authored thrust stroke into along-spear drive and perpendicular hip drop.
            float baseRadians = MathHelper.ToRadians(baseWeaponDegrees);
            Vector2 baseDirection = new Vector2(-(float)Math.Cos(baseRadians), -(float)Math.Sin(baseRadians));
            Vector2 basePerp = new Vector2(-(float)Math.Sin(baseRadians), (float)Math.Cos(baseRadians));
            Vector2 baseOffset = basePalm - baseShoulder;
            float along = Vector2.Dot(baseOffset, baseDirection);
            float perp = Vector2.Dot(baseOffset, basePerp);
            float stroke = MathHelper.Clamp((along - 18f) / 85f, 0f, 1f);

            // Pitch torso and head slightly up for high air thrusts while keeping both feet planted.
            float lift = MathHelper.Clamp((targetWeaponDegrees - (-15f)) / 85f, 0f, 1f);
            if (lift > 0.001f)
            {
                int nearFootIndex = indices["NearFoot"];
                int farFootIndex = indices["FarFoot"];
                Vector2 nearFoot = positions[nearFootIndex];
                Vector2 farFoot = positions[farFootIndex];
                float nearFootAngle = angles[nearFootIndex];
                float farFootAngle = angles[farFootIndex];
                local[torso].X += 10f * lift * aimBlend;
                local[head].X += 7f * lift * aimBlend;
                RebuildPose();
                SolveLimb("NearThigh", "NearShin", "NearFoot", nearFoot, nearFootAngle, -1f);
                SolveLimb("FarThigh", "FarShin", "FarFoot", farFoot, farFootAngle, -1f);
            }

            Vector2 shoulder = positions[upperArmIndex];
            float aimRadians = MathHelper.ToRadians(targetWeaponDegrees);
            Vector2 aimDirection = new Vector2(-(float)Math.Cos(aimRadians), -(float)Math.Sin(aimRadians));
            Vector2 aimPerp = new Vector2(-(float)Math.Sin(aimRadians), (float)Math.Cos(aimRadians));

            // Higher aims draw the cocked grip back under the ribs and bring the arm closer to the shoulder thrust line.
            float aimedAlong = along - 34f * lift * (1f - stroke) * aimBlend;
            float aimedPerp = perp * (1f - 0.65f * lift * aimBlend);
            Vector2 aimedPalm = shoulder + aimDirection * aimedAlong + aimPerp * aimedPerp;
            Vector2 finalPalm = Vector2.Lerp(basePalm, aimedPalm, aimBlend);

            float handDegrees = targetWeaponDegrees - data.Parts[weapon].Rest;
            ReachArm("Near", finalPalm, handDegrees, true);
            local[weapon].X = 0f;

            // Put arm and spear in front of the head/horns once aiming upward past level.
            bool useFront = targetWeaponDegrees > 8f;
            int weaponFrontIndex = indices["WeaponFront"];
            if (useFront)
            {
                local[indices["NearForearmFront"]].W = 0f;
                local[indices["NearHandFront"]].W = 1f;
                opacities[weapon] = 0f;
                opacities[weaponFrontIndex] = 1f;
                local[weaponFrontIndex].W = 0f;
            }
            else
            {
                local[indices["NearForearmFront"]].W = 1f;
                local[indices["NearHandFront"]].W = 2f;
                opacities[weapon] = 1f;
                opacities[weaponFrontIndex] = 0f;
            }

            RebuildPose();
        }

        // Shared by the sampled body and the procedural grab arms: parents always precede children.
        void RebuildPose()
        {
            for (int index = 0; index < local.Length; index++)
            {
                Part part = data.Parts[index];
                float angle = part.Rest + local[index].X;
                Vector2 position = new Vector2(part.Attach[0], part.Attach[1]);

                if (part.Parent >= 0)
                {
                    Part parent = data.Parts[part.Parent];
                    Vector2 offset = position - new Vector2(parent.Pivot[0], parent.Pivot[1]);
                    position = positions[part.Parent] + offset.RotatedBy(MathHelper.ToRadians(angles[part.Parent]));
                    angle += angles[part.Parent];
                }

                positions[index] = position + new Vector2(local[index].Y, local[index].Z);
                angles[index] = angle;
                frames[index] = Math.Clamp((int)local[index].W, 0, part.Frames - 1);
            }
        }

        /// <summary>Remember the pose last evaluated, so a clip change this tick can dissolve out of what was on screen.</summary>
        internal void CapturePose()
        {
            Array.Copy(local, shownPose, local.Length);
        }

        internal void StartFade()
        {
            Array.Copy(shownPose, fadePose, shownPose.Length);
        }

        /// <summary>How much of the pose StartFade kept is still mixed into Evaluate: 1 = all of it, 0 = none.</summary>
        internal void SetFade(float fade)
        {
            fadeAmount = fade;
        }

        /// <summary>
        /// A point on the last evaluated weapon: the middle of a damage shape (the axe's head), or its end farthest from the
        /// grip (the spear's point). World position, plus the weapon's world angle in degrees (0 = level, forward; the art's
        /// own clockwise-positive angle before mirroring).
        /// </summary>
        internal Vector2 GetWeaponPoint(string shapeName, bool farEnd, Vector2 feet, int facing, float scale, float rotation)
        {
            HitShape shape = data.HitShapes[shapeName];
            Vector2 offset = GetShapeOffset(shapeName, farEnd);
            Vector2 placed = positions[shape.Part] + offset.RotatedBy(MathHelper.ToRadians(angles[shape.Part]));
            return WorldPoint(placed, feet, facing, scale, rotation);
        }

        /// <summary>The same point in the weapon picture, measured from its grip pivot.</summary>
        internal Vector2 GetShapeOffset(string shapeName, bool farEnd)
        {
            HitShape shape = data.HitShapes[shapeName];
            Part part = data.Parts[shape.Part];
            Vector2 sum = Vector2.Zero;
            float area = 0f;
            Vector2 farthest = Vector2.Zero;

            foreach (float[] run in shape.Rectangles)
            {
                Vector2 center = new Vector2(run[0] + run[2] * 0.5f - part.Pivot[0], run[1] + run[3] * 0.5f - part.Pivot[1]);
                float runArea = run[2] * run[3];
                sum += center * runArea;
                area += runArea;

                if (center.LengthSquared() > farthest.LengthSquared())
                {
                    farthest = center;
                }
            }

            if (farEnd)
            {
                return farthest;
            }

            return sum / area;
        }

        /// <summary>Where the last evaluated pose holds its weapon: the grip in the world, and the weapon's angle in degrees.</summary>
        internal Vector2 GetWeaponGrip(Vector2 feet, int facing, float scale, float rotation, out float degrees)
        {
            degrees = angles[weapon];
            return WorldPoint(positions[weapon], feet, facing, scale, rotation);
        }

        /// <summary>The middle of the mace in the last evaluated pose (its picture's pivot). Ancient only.</summary>
        internal Vector2 GetMace(Vector2 feet, int facing, float scale)
        {
            return WorldPoint(positions[mace], feet, facing, scale, 0f);
        }

        /// <summary>
        /// Draw the flail where its physics have it instead of where the clip does: call after Evaluate. The rope was simulated
        /// against last tick's hand, so the difference is taken out here: all of it while a clip holds the mace, else fading
        /// along the chain so a mace on the floor does not twitch with the hand.
        /// </summary>
        internal void PlaceChain(DemonChain chain, Vector2 eye, Vector2 feet, int facing, float scale)
        {
            for (int slot = 0; slot < DemonChain.MaxLinks; slot++)
            {
                frames[chainParts[slot]] = 1;
            }

            Vector2 drift = eye - chain.Node(0);
            int last = chain.Count;
            Vector2[] canvas = new Vector2[last + 1];

            for (int index = 0; index <= last; index++)
            {
                float share = 1f;
                if (!chain.Held)
                {
                    share = 1f - index / (float)last;
                }

                Vector2 offset = (chain.Node(index) + drift * share - feet) / scale;
                if (facing > 0)
                {
                    offset.X = -offset.X;
                }

                canvas[index] = ground + offset;
            }

            // Pictures are handed out from the mace's end, so a link keeps its picture while others leave or enter the hand.
            for (int index = 0; index < last; index++)
            {
                int part = chainParts[DemonChain.MaxLinks - (last - index)];
                Vector2 along = canvas[index + 1] - canvas[Math.Max(0, index - 1)];
                float linkAngle = (float)Math.Atan2(-along.X, along.Y);
                positions[part] = canvas[index] + new Vector2(0f, -9f).RotatedBy(linkAngle);
                angles[part] = MathHelper.ToDegrees(linkAngle);
                frames[part] = 0;
                opacities[part] = 1f;
            }

            Vector2 towardHand = canvas[last - 1] - canvas[last];
            positions[mace] = canvas[last];
            angles[mace] = MathHelper.ToDegrees((float)Math.Atan2(towardHand.X, -towardHand.Y));
            frames[mace] = 0;
            opacities[mace] = 1f;
        }

        /// <summary>The weapon as a loose rigid body, starting exactly as the last evaluated pose holds it. Frame 1 is the flail's handle.</summary>
        internal DemonDroppedWeapon DropWeapon(int frame, Vector2 feet, int facing, float scale)
        {
            WeaponBody body = data.WeaponBodies[frame];
            Vector2 pivot = WeaponPivot;
            Vector2[] outline = new Vector2[body.Outline.Length];
            Vector2 center = new Vector2(body.Center[0], body.Center[1]);

            for (int index = 0; index < outline.Length; index++)
            {
                outline[index] = (new Vector2(body.Outline[index][0], body.Outline[index][1]) - center) * scale;
                if (facing > 0)
                {
                    outline[index].X = -outline[index].X;
                }
            }

            float radians = MathHelper.ToRadians(angles[weapon]);
            Vector2 placed = positions[weapon] + (center - pivot).RotatedBy(radians);
            if (facing > 0)
            {
                radians = -radians;
            }

            return new DemonDroppedWeapon(outline, center, body.Gyration * scale * scale, WorldPoint(placed, feet, facing, scale, 0f), radians, facing, frame);
        }

        internal void DrawDropped(SpriteBatch spriteBatch, NPC npc, DemonDroppedWeapon dropped, Vector2 screenPosition)
        {
            Part part = data.Parts[weapon];
            textures[weapon] ??= ModContent.Request<Texture2D>(AssetRoot + part.Image, AssetRequestMode.ImmediateLoad);
            Vector2 origin = dropped.PictureCenter;
            SpriteEffects effects = SpriteEffects.None;

            if (dropped.Facing > 0)
            {
                effects = SpriteEffects.FlipHorizontally;
                origin.X = part.Width - origin.X;
            }

            Color lighting = Lighting.GetColor((int)(dropped.Center.X / 16f), (int)(dropped.Center.Y / 16f));
            Rectangle source = new Rectangle(0, dropped.Frame * part.Height, part.Width, part.Height);
            spriteBatch.Draw(textures[weapon].Value, dropped.Center - screenPosition, source, npc.GetAlpha(lighting), dropped.Angle, origin, npc.scale, effects, 0f);
        }

        /// <summary>The chain's ring on a dropped handle. Same point as the chainEye socket, turned with the loose body.</summary>
        internal Vector2 GetDroppedEye(DemonDroppedWeapon dropped, float scale)
        {
            Socket socket = data.Sockets["chainEye"];
            Vector2 offset = (new Vector2(socket.Point[0], socket.Point[1]) - dropped.PictureCenter) * scale;
            if (dropped.Facing > 0)
            {
                offset.X = -offset.X;
            }

            return dropped.Center + offset.RotatedBy(dropped.Angle);
        }

        internal Vector2 WeaponPivot => new Vector2(data.Parts[weapon].Pivot[0], data.Parts[weapon].Pivot[1]);

        internal Vector2 WorldPoint(Vector2 point, Vector2 feet, int facing, float scale, float rotation)
        {
            Vector2 offset = (point - ground) * scale;
            if (facing > 0)
            {
                offset.X = -offset.X;
            }

            return feet + offset.RotatedBy(rotation);
        }

        internal Vector2 GetSocket(string name, Vector2 feet, int facing, float scale, float rotation)
        {
            Socket socket = data.Sockets[name];
            Part part = data.Parts[socket.Part];
            Vector2 offset = new Vector2(socket.Point[0] - part.Pivot[0], socket.Point[1] - part.Pivot[1]);
            Vector2 point = positions[socket.Part] + offset.RotatedBy(MathHelper.ToRadians(angles[socket.Part]));
            return WorldPoint(point, feet, facing, scale, rotation);
        }

        // Fixed-length two-bone solve in the same canvas used by the authored clips. The selected palm socket stays on the target.
        internal void ReachArm(string side, Vector2 palm, float handDegrees, bool closed)
        {
            int upper = indices[side + "UpperArm"];
            int lower = indices[side + "Forearm"];
            int hand = indices[side + "Hand"];
            Part handPart = data.Parts[hand];
            string socketName = "nearGrip";
            if (side == "Far")
            {
                socketName = "farGrip";
                if (!closed)
                {
                    socketName = "castHand";
                }
            }

            Socket socket = data.Sockets[socketName];
            Vector2 grip = new Vector2(socket.Point[0] - handPart.Pivot[0], socket.Point[1] - handPart.Pivot[1]);
            Vector2 wrist = palm - grip.RotatedBy(MathHelper.ToRadians(handDegrees));
            SolveLimb(side + "UpperArm", side + "Forearm", side + "Hand", wrist, handDegrees, 1f);
            local[upper].W = 0f;
            local[lower].W = 0f;
            local[hand].W = closed ? 1f : 0f;
            if (side == "Far")
            {
                local[indices["FarCastForearm"]].W = 0f;
                local[indices["FarCastHand"]].W = 0f;
            }
            else
            {
                local[indices["NearForearmFront"]].W = 0f;
                local[indices["NearHandFront"]].W = local[hand].W;
            }

            RebuildPose();
        }

        // Arms and planted crouch legs share the same fixed-length solve. bend=-1 puts crouching knees in front of the left-facing art.
        void SolveLimb(string upperName, string lowerName, string endName, Vector2 wrist, float endDegrees, float bend)
        {
            int upper = indices[upperName];
            int lower = indices[lowerName];
            int hand = indices[endName];
            Part upperPart = data.Parts[upper];
            Part lowerPart = data.Parts[lower];
            Part handPart = data.Parts[hand];
            Vector2 shoulder = positions[upper];
            Vector2 upperVector = new Vector2(lowerPart.Attach[0] - upperPart.Pivot[0], lowerPart.Attach[1] - upperPart.Pivot[1]);
            Vector2 lowerVector = new Vector2(handPart.Attach[0] - lowerPart.Pivot[0], handPart.Attach[1] - lowerPart.Pivot[1]);
            float upperLength = upperVector.Length();
            float lowerLength = lowerVector.Length();
            Vector2 delta = wrist - shoulder;
            float distance = MathHelper.Clamp(delta.Length(), Math.Abs(upperLength - lowerLength) + 0.5f, upperLength + lowerLength - 0.5f);
            Vector2 axis = delta.SafeNormalize(-Vector2.UnitX);
            wrist = shoulder + axis * distance;
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float height = (float)Math.Sqrt(Math.Max(0f, upperLength * upperLength - along * along));
            Vector2 elbow = shoulder + axis * along + new Vector2(axis.Y, -axis.X) * height * bend;
            float upperAngle = MathHelper.ToDegrees((elbow - shoulder).ToRotation() - upperVector.ToRotation());
            float lowerAngle = MathHelper.ToDegrees((wrist - elbow).ToRotation() - lowerVector.ToRotation());
            float parentAngle = angles[upperPart.Parent];
            local[upper].X = upperAngle - parentAngle - upperPart.Rest;
            local[lower].X = lowerAngle - upperAngle - lowerPart.Rest;
            local[hand].X = endDegrees - lowerAngle - handPart.Rest;
            RebuildPose();
        }

        // One continuous grab pose: sampled legs/body below, native arm IK above. Original frame art and depth order are retained.
        internal void PoseGrab(DemonTier tier, float reach, float lift, float slam, float pull, bool holding, int mouthFrame)
        {
            bool spear = tier == DemonTier.Defiled;
            bool nearHand = tier == DemonTier.Oolacile;
            if (!spear)
            {
                Vector2 nearFoot = positions[indices["NearFoot"]];
                Vector2 farFoot = positions[indices["FarFoot"]];
                float nearAngle = angles[indices["NearFoot"]];
                float farAngle = angles[indices["FarFoot"]];
                local[torso].Z += 40f * reach * (1f - lift);
                RebuildPose();
                SolveLimb("NearThigh", "NearShin", "NearFoot", nearFoot, nearAngle, -1f);
                SolveLimb("FarThigh", "FarShin", "FarFoot", farFoot, farAngle, -1f);
            }

            Vector2 drift = positions[torso] - new Vector2(data.Parts[torso].Pivot[0], data.Parts[torso].Pivot[1]);
            if (spear)
            {
                float weaponDegrees = MathHelper.Lerp(-32f, -22f, reach);
                weaponDegrees = MathHelper.Lerp(weaponDegrees, 90f, lift);
                weaponDegrees = MathHelper.Lerp(weaponDegrees, -60f, slam);
                weaponDegrees = MathHelper.Lerp(weaponDegrees, -20f, pull);
                Vector2 palm = Vector2.Lerp(new Vector2(94f, 156f), new Vector2(76f, 148f), reach);
                palm = Vector2.Lerp(palm, new Vector2(110f, 112f), lift);
                palm = Vector2.Lerp(palm, new Vector2(124f, 60f), slam);
                palm = Vector2.Lerp(palm, new Vector2(110f, 106f), pull);
                float handDegrees = weaponDegrees - data.Parts[weapon].Rest;
                ReachArm("Near", palm + drift, handDegrees, true);
                local[weapon].X = 0f;
                opacities[weapon] = 0f;
                int front = indices["WeaponFront"];
                opacities[front] = 1f;
                local[front].W = 0f;
            }
            else if (nearHand)
            {
                Vector2 palm = Vector2.Lerp(new Vector2(142f, 170f), new Vector2(72f, 164f), reach);
                palm = Vector2.Lerp(palm, new Vector2(56f, 112f), lift);
                float handDegrees = MathHelper.Lerp(90f, 0f, lift);
                ReachArm("Near", palm + drift, handDegrees, holding);
                opacities[weapon] = 0f;
                if (indices.TryGetValue("WeaponFront", out int frontWeapon))
                {
                    opacities[frontWeapon] = 0f;
                }

                opacities[indices["NearForearmFront"]] = 1f;
                opacities[indices["NearHandFront"]] = 1f;
            }
            else
            {
                Vector2 palm = Vector2.Lerp(new Vector2(142f, 170f), new Vector2(80f, 164f), reach);
                palm = Vector2.Lerp(palm, new Vector2(76f, 108f), lift);
                palm = Vector2.Lerp(palm, new Vector2(108f, 158f), pull);
                float handDegrees = 90f;
                if (holding)
                {
                    handDegrees = MathHelper.Lerp(90f, 0f, lift);
                }

                ReachArm("Far", palm + drift, handDegrees, holding);
            }

            local[head].W = mouthFrame;
            RebuildPose();
        }

        // Opaque frame bounds, exported from the PNG, keep the 256px registration canvas out of incoming collision.
        internal Rectangle GetPartBounds(string name, Vector2 feet, int facing, float scale, float rotation)
        {
            int index = indices[name];
            Part part = data.Parts[index];
            if (part.Bounds == null || part.Empty[frames[index]])
            {
                return Rectangle.Empty;
            }

            int[] bounds = part.Bounds[frames[index]];
            float minimumX = float.MaxValue;
            float minimumY = float.MaxValue;
            float maximumX = float.MinValue;
            float maximumY = float.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                float x = bounds[0];
                float y = bounds[1];
                if (corner % 2 == 1)
                {
                    x += bounds[2];
                }

                if (corner >= 2)
                {
                    y += bounds[3];
                }

                Vector2 offset = new Vector2(x - part.Pivot[0], y - part.Pivot[1]);
                Vector2 point = positions[index] + offset.RotatedBy(MathHelper.ToRadians(angles[index]));
                Vector2 world = WorldPoint(point, feet, facing, scale, rotation);
                minimumX = Math.Min(minimumX, world.X);
                minimumY = Math.Min(minimumY, world.Y);
                maximumX = Math.Max(maximumX, world.X);
                maximumY = Math.Max(maximumY, world.Y);
            }

            int left = (int)Math.Floor(minimumX);
            int top = (int)Math.Floor(minimumY);
            return new Rectangle(left, top, (int)Math.Ceiling(maximumX) - left, (int)Math.Ceiling(maximumY) - top);
        }

        internal void Draw(SpriteBatch spriteBatch, NPC npc, Vector2 feet, Vector2 screenPosition, Color tint, bool lit, string glowPart = null, bool weaponLive = false)
        {
            if (Main.dedServ)
            {
                return;
            }

            int[] layers = drawOrder;
            if (axeGripOrder != null && frames[rearHand] == 1 && opacities[weapon] > 0f)
            {
                layers = axeGripOrder;
            }

            foreach (int index in layers)
            {
                Part part = data.Parts[index];
                int frame = frames[index];

                if (part.Empty[frame] || opacities[index] <= 0f)
                {
                    continue;
                }

                if (frontSurfaces.TryGetValue(index, out int front) && !data.Parts[front].Empty[frames[front]])
                {
                    continue;
                }

                textures[index] ??= ModContent.Request<Texture2D>(AssetRoot + part.Image, AssetRequestMode.ImmediateLoad);
                Asset<Texture2D> asset = textures[index];

                Vector2 world = WorldPoint(positions[index], feet, npc.spriteDirection, npc.scale, npc.rotation);
                Vector2 origin = new Vector2(part.Pivot[0], part.Pivot[1]);
                float angle = MathHelper.ToRadians(angles[index]);
                SpriteEffects effects = SpriteEffects.None;

                if (npc.spriteDirection > 0)
                {
                    effects = SpriteEffects.FlipHorizontally;
                    origin.X = part.Width - origin.X;
                    angle = -angle;
                }

                Color color = tint * npc.Opacity;
                if (lit)
                {
                    Color lighting = Lighting.GetColor((int)(world.X / 16f), (int)(world.Y / 16f));
                    color = npc.GetAlpha(lighting);
                }

                // Fade intact debris through draw tint, preserving every painted pixel.
                float partAlpha = npc.Opacity * opacities[index];
                color *= opacities[index];
                bool isWeaponPart = index == weapon || index == mace || part.Name == "WeaponFront";
                if (lit && weaponLive && isWeaponPart)
                {
                    color = Color.Lerp(color, Color.White * partAlpha, 0.30f);
                }

                Rectangle source = new Rectangle(0, frame * part.Height, part.Width, part.Height);
                bool glowing = part.Name == glowPart;
                if (glowPart == "NearArm")
                {
                    // Front aliases replace the original surface; the earlier skip keeps each arm segment drawn once.
                    glowing = part.Name is "NearUpperArm" or "NearForearm" or "NearHand" or "NearForearmFront" or "NearHandFront";
                }

                if (lit && glowing)
                {
                    // Reuse Artorias's red/white sprite-mask tell at this piece's real pivot, frame and depth.
                    AttackTelegraphDraw.DrawUnblockableWeaponAura(spriteBatch, asset.Value, world - screenPosition, source,
                        angle + npc.rotation, origin, npc.scale, effects);
                }

                spriteBatch.Draw(asset.Value, world - screenPosition, source, color, angle + npc.rotation, origin, npc.scale, effects, 0f);

                if (lit && weaponLive && isWeaponPart)
                {
                    // Faint additive white gleam during the exact damage frames so all 4 demon weapons read cleanly in dark arenas.
                    Color liveHighlight = new Color(255, 255, 255, 0) * (0.22f * partAlpha);
                    spriteBatch.Draw(asset.Value, world - screenPosition, source, liveHighlight, angle + npc.rotation, origin, npc.scale, effects, 0f);
                }
            }
        }
    }

    // The Ancient demon's chain and mace as a rope in the world: it hangs off the handle, drags along the floor behind the body, and
    // is swung by the clips. Verlet points: 0 = the handle's ring, then one per link, the last = the middle of the mace.
    // Presentation only. Every client simulates its own; damage always uses the clip's mace, which is where this one is while Held.
    internal sealed class DemonChain
    {
        internal const int MaxLinks = 36;  // link pictures in the rig
        const float LinkLength = 16f;
        const float MaceLength = 46f;      // the mace's own ring to its middle
        const float MaceRadius = 38f;      // its spikes bite ~8px into the floor
        const float LinkRadius = 5f;
        const float TrailLinks = 14f;      // drops ~80px to the floor and leaves the mace up to 15 tiles behind the hand
        const float ShortLinks = 3f;       // gathered up while the mace lies in front, so the demon is past it in a step or two
        const float Gravity = 0.5f;
        const float MaxClimb = 40f;        // px of step it rides up instead of snagging on
        const int GrabTicks = 12;

        readonly Vector2[] nodes = new Vector2[MaxLinks + 1];
        readonly Vector2[] previous = new Vector2[MaxLinks + 1];
        float links = 1f;                  // links out of the hand; the fraction is how far the next one has come
        float grip;                        // 0 = loose, 1 = the clip has the mace

        internal int Count { get; private set; } = 1;

        internal bool Held => grip >= 1f;

        internal bool MaceGrounded { get; private set; }

        internal Vector2 Mace => nodes[Count];

        internal Vector2 MaceStep => nodes[Count] - previous[Count];

        internal Vector2 Node(int index)
        {
            return nodes[index];
        }

        internal DemonChain(Vector2 eye, Vector2 mace)
        {
            Lay(eye, mace);
        }

        /// <summary>Straight from the hand to the mace, at rest. The start, and after anything that moved the demon across the map.</summary>
        void Lay(Vector2 eye, Vector2 mace)
        {
            grip = 0f;
            links = MathHelper.Clamp((Vector2.Distance(eye, mace) - MaceLength) / LinkLength + 1f, 1f, MaxLinks);
            Count = (int)Math.Ceiling(links);

            for (int index = 0; index <= Count; index++)
            {
                nodes[index] = Vector2.Lerp(eye, mace, index / (float)Count);
                previous[index] = nodes[index];
            }
        }

        /// <summary>The clip's mace jumped to the other side (the demon turned round in a tell): catch up with it instead of snapping.</summary>
        internal void LoosenGrip()
        {
            grip = Math.Min(grip, 0.3f);
        }

        /// <summary>One tick. clipMace is null while the mace is loose; then it wants to trail behind a hand that faces `facing` (0 = dropped).</summary>
        internal void Step(Vector2 eye, Vector2? clipMace, int facing)
        {
            if (Vector2.DistanceSquared(eye, nodes[0]) > 200f * 200f)
            {
                Lay(eye, eye + new Vector2(0f, MaceLength + LinkLength * 4f));
            }

            float wanted = TrailLinks;
            if (facing != 0 && (Mace.X - eye.X) * facing > -20f)
            {
                wanted = ShortLinks;
            }

            if (clipMace.HasValue)
            {
                grip = Math.Min(1f, grip + 1f / GrabTicks);
                wanted = MathHelper.Clamp((Vector2.Distance(eye, clipMace.Value) - MaceLength) / LinkLength + 1.3f, 1f, MaxLinks);
            }
            else
            {
                grip = 0f;
            }

            // A swing pays out as fast as its throw needs and hauls in 1.2 links a tick. A resting hand does both four ticks a link, and a
            // dropped handle neither.
            if (clipMace.HasValue)
            {
                PayOut(Math.Max(wanted, links - 1.2f));
            }
            else if (facing != 0)
            {
                PayOut(links + MathHelper.Clamp(wanted - links, -0.25f, 0.25f));
            }

            int last = Count;
            for (int index = 1; index <= last; index++)
            {
                Vector2 velocity = (nodes[index] - previous[index]) * 0.985f;
                velocity.Y += Gravity;
                previous[index] = nodes[index];
                nodes[index] += velocity;
            }

            nodes[0] = eye;
            previous[0] = eye;
            if (clipMace.HasValue)
            {
                nodes[last] = Vector2.Lerp(previous[last], clipMace.Value, grip * grip);
            }

            for (int pass = 0; pass < 3; pass++)
            {
                for (int iteration = 0; iteration < 6; iteration++)
                {
                    for (int index = 0; index < last; index++)
                    {
                        Pull(index, last, clipMace.HasValue);
                    }
                }

                MaceGrounded = !clipMace.HasValue && RestOnGround(last, MaceRadius, 20f, 0.55f);

                for (int index = 1; index < last; index++)
                {
                    RestOnGround(index, LinkRadius, 0f, 0.5f);
                }
            }

            // Iterating leaves stretch when either end moves fast, which would show as a hole in the chain. Pull every gap shut from the hand
            // outwards and, while a clip holds the mace, back again from the mace; a few rounds meet in the middle.
            int rounds = 1;
            if (clipMace.HasValue)
            {
                rounds = 8;
            }

            for (int round = 0; round < rounds; round++)
            {
                for (int index = 1; index <= last; index++)
                {
                    if (index < last || !clipMace.HasValue)
                    {
                        CloseGap(index - 1, index, Segment(index - 1));
                    }
                }

                for (int index = last - 1; index >= 1 && clipMace.HasValue; index--)
                {
                    CloseGap(index + 1, index, Segment(index));
                }
            }
        }

        void CloseGap(int anchor, int moved, float length)
        {
            Vector2 span = nodes[moved] - nodes[anchor];
            float distance = span.Length();
            if (distance > length)
            {
                nodes[moved] = nodes[anchor] + span * (length / distance);
            }
        }

        // Links leave and enter at the hand, so everything already out keeps its place.
        void PayOut(float target)
        {
            links = MathHelper.Clamp(target, 1f, MaxLinks);
            int count = (int)Math.Ceiling(links);

            while (Count < count)
            {
                for (int index = Count + 1; index >= 1; index--)
                {
                    nodes[index] = nodes[index - 1];
                    previous[index] = previous[index - 1];
                }

                Count++;
            }

            while (Count > count)
            {
                for (int index = 1; index < Count; index++)
                {
                    nodes[index] = nodes[index + 1];
                    previous[index] = previous[index + 1];
                }

                Count--;
            }
        }

        // Length of the piece after node `index`: the one at the hand is only as long as has been let out of it.
        float Segment(int index)
        {
            if (index == Count - 1)
            {
                return MaceLength;
            }

            if (index == 0)
            {
                return LinkLength * Math.Max(0.05f, links - (Count - 1));
            }

            return LinkLength;
        }

        // Move two neighbours back to their distance. The hand never gives, a held mace never gives, and a loose one is 14 links heavy.
        void Pull(int index, int last, bool held)
        {
            Vector2 span = nodes[index + 1] - nodes[index];
            float distance = span.Length();
            if (distance < 0.01f)
            {
                return;
            }

            float firstGive = 1f;
            float secondGive = 1f;
            if (index == 0)
            {
                firstGive = 0f;
            }

            if (index + 1 == last)
            {
                secondGive = 0.07f;
                if (held)
                {
                    secondGive = 0f;
                }
            }

            if (firstGive + secondGive <= 0f)
            {
                return;
            }

            Vector2 correction = span * ((distance - Segment(index)) / distance / (firstGive + secondGive));
            nodes[index] += correction * firstGive;
            nodes[index + 1] -= correction * secondGive;
        }

        // Keep one node out of the ground. Its column (a mace: three, with a round underside) is scanned from MaxClimb above it, so a
        // drag rides up steps and slopes; rises are eased over a few ticks. Friction is the share of its slide the floor takes.
        bool RestOnGround(int index, float radius, float halfWidth, float friction)
        {
            bool touching = false;

            for (int side = -1; side <= 1; side++)
            {
                if (halfWidth <= 0f && side != 0)
                {
                    continue;
                }

                float columnX = nodes[index].X + side * halfWidth;
                float underside = radius;
                if (side != 0)
                {
                    underside = (float)Math.Sqrt(radius * radius - halfWidth * halfWidth);
                }

                if (!DemonLooseBodies.TryGround(columnX, nodes[index].Y - MaxClimb, MaxClimb + underside, previous[index].Y + underside, out float groundY))
                {
                    continue;
                }

                float rest = groundY - underside;
                if (nodes[index].Y >= rest)
                {
                    nodes[index].Y = Math.Max(rest, Math.Min(nodes[index].Y, previous[index].Y) - 6f);
                    touching = true;
                }
            }

            if (touching)
            {
                previous[index].X = MathHelper.Lerp(previous[index].X, nodes[index].X, friction / 3f);
                previous[index].Y = nodes[index].Y;
            }

            return touching;
        }
    }

    // A weapon the dying demon lets go of: one rigid body that drops, bounces on its real outline and comes to lie still.
    // Presentation only, on each client by itself.
    internal sealed class DemonDroppedWeapon
    {
        const float Gravity = 0.35f;
        const int Substeps = 4;

        readonly Vector2[] outline; // from the centre of mass, unturned
        readonly float gyration;
        int stillTicks;

        internal Vector2 PictureCenter { get; }

        internal int Facing { get; }

        internal int Frame { get; }

        internal Vector2 Center { get; private set; }

        internal float Angle { get; private set; }

        internal Vector2 Velocity { get; set; }

        internal float Spin { get; set; } // radians per tick

        internal Vector2 HitPoint { get; private set; }

        internal DemonDroppedWeapon(Vector2[] outline, Vector2 pictureCenter, float gyration, Vector2 center, float angle, int facing, int frame)
        {
            this.outline = outline;
            this.gyration = gyration;
            PictureCenter = pictureCenter;
            Center = center;
            Angle = angle;
            Facing = facing;
            Frame = frame;
        }

        /// <summary>One tick. Returns how hard it struck the floor (px/t into it; 0 = it did not), at HitPoint.</summary>
        internal float Step()
        {
            if (stillTicks > 20)
            {
                return 0f;
            }

            float hardest = 0f;

            for (int substep = 0; substep < Substeps; substep++)
            {
                Velocity = new Vector2(Velocity.X, Math.Min(14f, Velocity.Y + Gravity / Substeps));
                Center += Velocity / Substeps;
                Angle += Spin / Substeps;

                // The deepest corner takes the whole hit; the next substep finds the next one, which is what makes it clatter.
                float deepest = 0f;
                Vector2 arm = Vector2.Zero;

                foreach (Vector2 corner in outline)
                {
                    Vector2 turned = corner.RotatedBy(Angle);
                    Vector2 point = Center + turned;
                    if (DemonLooseBodies.TryGround(point.X, point.Y - 32f, 32f, point.Y, out float groundY) && point.Y - groundY > deepest)
                    {
                        deepest = point.Y - groundY;
                        arm = turned;
                    }
                }

                if (deepest <= 0f)
                {
                    continue;
                }

                Center -= new Vector2(0f, deepest * 0.8f);
                Vector2 pointVelocity = Velocity + new Vector2(-arm.Y, arm.X) * Spin;
                if (pointVelocity.Y <= 0f)
                {
                    continue;
                }

                if (pointVelocity.Y > hardest)
                {
                    hardest = pointVelocity.Y;
                    HitPoint = Center + arm;
                }

                // Rigid impulse at the contact, unit mass: a quarter bounces back, and the floor drags at the corner.
                float bounce = 0f;
                if (pointVelocity.Y > 1.2f)
                {
                    bounce = 0.25f;
                }

                float push = (1f + bounce) * pointVelocity.Y / (1f + arm.X * arm.X / gyration);
                float drag = MathHelper.Clamp(-pointVelocity.X / (1f + arm.Y * arm.Y / gyration), -0.5f * push, 0.5f * push);
                Velocity += new Vector2(drag, -push);
                Spin += (-arm.X * push - arm.Y * drag) / gyration;
            }

            Spin *= 0.99f;
            if (hardest > 0f && Velocity.LengthSquared() < 0.35f && Math.Abs(Spin) < 0.01f)
            {
                stillTicks++;
            }
            else
            {
                stillTicks = 0;
            }

            return hardest;
        }
    }

    internal static class DemonLooseBodies
    {
        /// <summary>
        /// The first floor in one column between startY and startY + depth, slopes and half blocks at their real height. Platforms
        /// count only for something that was above them (lowestBefore = its underside last tick). A start inside solid ground is a
        /// wall or a ceiling, not a floor.
        /// </summary>
        internal static bool TryGround(float worldX, float startY, float depth, float lowestBefore, out float groundY)
        {
            groundY = 0f;
            int tileX = (int)(worldX / 16f);
            int firstTileY = (int)(startY / 16f);
            int lastTileY = (int)((startY + depth) / 16f);

            for (int tileY = firstTileY; tileY <= lastTileY; tileY++)
            {
                if (!WorldGen.InWorld(tileX, tileY, 5))
                {
                    return false;
                }

                Tile tile = Main.tile[tileX, tileY];
                if (!tile.HasTile || tile.IsActuated || (!Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType]))
                {
                    continue;
                }

                float surface = tileY * 16f;
                if (Main.tileSolidTop[tile.TileType])
                {
                    if (lowestBefore > surface + 6f)
                    {
                        continue;
                    }
                }
                else if (tileY == firstTileY)
                {
                    return false;
                }

                if (tile.IsHalfBlock)
                {
                    surface += 8f;
                }
                else if (tile.Slope == SlopeType.SlopeDownLeft)
                {
                    surface += worldX - tileX * 16f;
                }
                else if (tile.Slope == SlopeType.SlopeDownRight)
                {
                    surface += 16f - (worldX - tileX * 16f);
                }

                groundY = surface;
                return true;
            }

            return false;
        }
    }
}
