using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Enemies.SuperHardMode
{
    // Original Juggernaut and gore by Omnir, from Omnir's Nostalgia Pack.
    public class FeralBeast : ModNPC, IStaggerable, IDebugAttackLabel
    {
        private const int ContactExpertDamage = 220;
        private const int ClawExpertDamage = 192;
        private const int BiteExpertDamage = 220;
        private const int LeapExpertDamage = 248;
        private const int ChargeExpertDamage = 220;
        private const int FireBreathExpertDamage = 144;
        private const int RainExpertDamage = 132;

        private const int ClawTell = 44;
        private const int BiteTell = 33;
        private const int LeapLaunch = 44;
        private const int LeapTell = 84;
        private const int StrikeTicks = 12;
        private const int RecoveryTicks = 36;
        private const int FlightTicks = 44;
        private const int ChargeTell = 60;
        private const int ChargeCooldown = 480;
        private const float ChargeSpeed = 12f;
        private const float ChargeOverrun = 144f;
        private const float ChargeHeight = 24f;
        private const float WalkSpeed = 2.65f;
        private const float EnragedWalkSpeed = 3.55f;
        private const float RunSpeed = 5.5f;
        private const float EnragedRunSpeed = 6.5f;
        private const float RunStartGap = 560f; // Horizontal px to the target. The lower stop gap keeps the gait from flickering
        private const float RunStopGap = 320f;
        private const float RunPoseSpeed = 4f; // Above both walking speeds, below both running speeds

        // The body is 140px wide for hits, but its planted feet span about 80px. Terrain and
        // navigation use this narrow box, so a flank cannot catch on a ledge and hold it in the air.
        private const int FootWidth = 56;
        private const float MaxBodySink = 48f;
        private const float MaxPitch = 0.5f; // Radians, about 29 degrees
        private const float ClimbPitch = 0.16f; // The forearms are fully down on the ground from this tilt on
        private const int FallPoseDelay = 12; // Ticks. A one-tile step takes about 10 to fall
        private const int RouteTicks = 240; // How long the pathfinder drives after the direct chase gets blocked
        private const int RouteRadius = 80; // Tiles
        private const int MaxHopTiles = 9;
        private const float HoldGap = 64f;
        private const float BackOffGap = 36f;
        private const int BreathTell = 150;
        private const int BreathDuration = 70;
        private const int RainTell = 120;
        private const int RainShots = 20;
        private const int RainSpacing = 25;
        private const float RainRange = 900f;

        private enum Move : byte
        {
            Pursuit,
            ClawRake,
            Bite,
            LeapingRake,
            PursuitCharge,
            ChargeRecovery,
            FireBreath,
            RainOfFire,
            Feint
        }

        private Move move;
        private Move previous;
        private int elapsed;
        private int facing = -1;
        private float stepSpeed;
        private float stride;
        private int landing;
        private bool landingPlayed;
        private int airTime;
        private int fallTicks;
        private bool running;
        private int routeTimer;
        private int stuckTicks;
        private float stuckCheckX;
        private float hopSpeed;
        // Stance on uneven ground, worked out from tiles and the synced pose on every machine.
        // Legs are ordered far hind, far fore, near hind, near fore, the same as the joint table.
        private readonly float[] pawFloor = new float[4]; // World Y of the ground under each paw
        private readonly float[] pawTilt = new float[4];
        private float stanceBase; // Last tick's sole height
        private float footSink;
        private float pitch; // Positive raises the head

        // Going downhill the ground ahead falls out of arm's reach, so plant the fore paws up to 26px further back.
        private float ForePullBack => Math.Max(0f, -pitch) * 52f;
        private bool corrected;
        private bool landed;
        private int feintPose;
        private int pause = 12;
        private int breathCooldown;
        private int rainCooldown;
        private int leapCooldown;
        private int chargeCooldown = 90;
        private int chargeTicks;
        private readonly HashSet<int> chargeHits = new HashSet<int>();

        // The idle strip stays available to vanilla. The motion sheet has 12 poses per row with the legs left out.
        // Socket columns are forward and vertical offsets from the feet, mouth first, then claw.
        // Joint rows hold x, y and degrees for the hip, knee and ankle of each leg, from the feet, facing left.
        private const int Columns = 12;
        private const int BreathPose = 14 * Columns;
        private const int RainPose = BreathPose + 3 * Columns;
        private const int CellWidth = 288;
        private const int CellHeight = 200;
        private static readonly Vector2 FootAnchor = new Vector2(146f, 168f);
        private static readonly Vector2 PitchPivot = new Vector2(0f, -52f); // Hip height, relative to the feet
        private static readonly Vector2 HindSole = new Vector2(-14f, 16f); // Middle of the sole, relative to the ankle
        private static readonly Vector2 ForeSole = new Vector2(-6f, 34f);

        // Each leg piece is pre-rotated every 3 degrees so its pixels stay on the sprite grid.
        private const int LegColumns = 45;
        private const int LegCell = 76;
        private const int LegAngles = 120;
        private static Asset<Texture2D> motion;
        private static Asset<Texture2D> legPieces;
        private static int[][] joints;
        private static int[][] sockets;

        public string DebugAttackLabel => DebugLabels.Humanize(move.ToString());
        public float DebugLabelRise => 48f;

        // Rising is always a jump. A short fall is only a step down and keeps the walking pose.
        private bool Airborne => NPC.velocity.Y < -1f || fallTicks > FallPoseDelay;

        public override void Load()
        {
            On_NPC.UpdateCollision += CollideWithFeet;

            string path = UsefulFunctions.RefactorableFilepath(typeof(FeralBeast));
            string relative = path.Substring(Mod.Name.Length + 1);
            sockets = JsonSerializer.Deserialize<int[][]>(Mod.GetFileBytes(relative + "_Sockets.json"));
            if (sockets.Length != RainPose + 3 * Columns)
            {
                throw new InvalidDataException("Feral Beast pose and socket counts disagree.");
            }
            joints = JsonSerializer.Deserialize<int[][]>(Mod.GetFileBytes(relative + "_Joints.json"));
            if (joints.Length != sockets.Length)
            {
                throw new InvalidDataException("Feral Beast pose and joint counts disagree.");
            }

            if (!Main.dedServ)
            {
                motion = ModContent.Request<Texture2D>(path + "_Motion");
                legPieces = ModContent.Request<Texture2D>(path + "_Legs");
            }
        }

        public override void Unload()
        {
            motion = null;
            legPieces = null;
            sockets = null;
            joints = null;
        }

        // Swap to the foot box for vanilla's whole terrain pass (slopes, tiles, liquids), then restore the hurtbox.
        private static void CollideWithFeet(On_NPC.orig_UpdateCollision orig, NPC npc)
        {
            if (npc.ModNPC is not FeralBeast)
            {
                orig(npc);
                return;
            }

            int bodyWidth = npc.width;
            ResizeAroundCenter(npc, FootWidth);
            orig(npc);
            ResizeAroundCenter(npc, bodyWidth);
        }

        // oldPosition moves too, because melee sweeps read position - oldPosition as real travel.
        private static void ResizeAroundCenter(NPC npc, int width)
        {
            float shift = (npc.width - width) * 0.5f;
            npc.position.X += shift;
            npc.oldPosition.X += shift;
            npc.width = width;
        }

        // Glide over one-tile bumps and keep the feet on one-tile steps down instead of dropping off each one.
        private void FollowGround()
        {
            if (NPC.noTileCollide || NPC.noGravity || NPC.velocity.Y < 0f)
            {
                return;
            }

            int bodyWidth = NPC.width;
            ResizeAroundCenter(NPC, FootWidth);

            Vector2 startPosition = NPC.position;
            float startOffset = NPC.gfxOffY;
            Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);

            // Vanilla checks only a few rows of headroom. Cancel the step if it buried this tall body's upper part.
            bool steppedUp = NPC.position.Y < startPosition.Y;
            if (steppedUp && Collision.SolidCollision(NPC.position, NPC.width, NPC.height - 48))
            {
                NPC.position = startPosition;
                NPC.gfxOffY = startOffset;
            }

            if (!steppedUp && NPC.velocity.Y == 0f)
            {
                Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
            }

            ResizeAroundCenter(NPC, bodyWidth);
        }

        // First solid or platform row at or below startRow, or -1 if there is none within depth rows.
        private static int FindFloor(int column, int startRow, int depth)
        {
            for (int row = startRow; row <= startRow + depth; row++)
            {
                if (!WorldGen.InWorld(column, row, 5))
                {
                    return -1;
                }

                Tile tile = Main.tile[column, row];
                if (tile.HasUnactuatedTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                {
                    return row;
                }
            }
            return -1;
        }

        // Server only. Charge straight at the target: walk stairs, hop walls, leap gaps and drop off ledges.
        // Sets routeTimer when the way is blocked, which hands movement to the shared pathfinder for a while.
        private void PursueOnFoot(Player target, float speed, float acceleration)
        {
            float offset = target.Center.X - NPC.Center.X;
            float gap = Math.Abs(offset);
            int direction = 1;
            if (offset < 0f)
            {
                direction = -1;
            }
            NPC.direction = direction;

            if (NPC.velocity.Y != 0f)
            {
                // Vanilla zeroes X against a wall. Reapply it so the hop carries over the top.
                if (hopSpeed != 0f)
                {
                    NPC.velocity.X = hopSpeed;
                }
                return;
            }
            hopSpeed = 0f;

            // Directly below or above the target there is nothing to chase horizontally.
            float rise = NPC.Bottom.Y - target.Bottom.Y;
            if (gap < 96f && Math.Abs(rise) > 80f && target.velocity.Y == 0f)
            {
                routeTimer = RouteTicks;
                return;
            }

            // 45 ticks without a tile of travel while still out of reach means the chase is blocked.
            if (Math.Abs(NPC.Center.X - stuckCheckX) > 16f || gap < 160f)
            {
                stuckCheckX = NPC.Center.X;
                stuckTicks = 0;
            }
            else
            {
                stuckTicks++;
                if (stuckTicks > 45)
                {
                    stuckTicks = 0;
                    routeTimer = RouteTicks;
                    return;
                }
            }

            // Hold at claw range. Step back when the target is under the body, where no attack can start.
            int travel = direction;
            if (gap < BackOffGap)
            {
                travel = -direction;
                speed = WalkSpeed * 0.6f;
            }
            else if (gap < HoldGap)
            {
                NPC.velocity.X *= 0.8f;
                return;
            }

            Vector2 footBox = NPC.Center - new Vector2(FootWidth * 0.5f, NPC.height * 0.5f);
            float gravity = NPC.gravity;
            int bodyAboveStep = NPC.height - 18; // One-tile steps are FollowGround's job
            Vector2 ahead = footBox + new Vector2(travel * 14f, 0f);

            // SolidCollision sees a sloped tile as a full block, so a walkable ramp would look like a wall.
            // Allow one more tile of rise when the leading foot is on or just before a slope.
            int leadColumn = (int)((NPC.Center.X + travel * (FootWidth * 0.5f + 13f)) / 16f);
            int soleRow = (int)((NPC.Bottom.Y - 1f) / 16f);
            for (int row = soleRow - 1; row <= soleRow; row++)
            {
                Tile lead = Main.tile[leadColumn, row];
                if (lead.HasUnactuatedTile && lead.TopSlope)
                {
                    bodyAboveStep = NPC.height - 34;
                }
            }
            if (Collision.SolidCollision(ahead, FootWidth, bodyAboveStep))
            {
                if (travel != direction)
                {
                    NPC.velocity.X = 0f;
                    return;
                }

                // Raise the body a tile at a time. Stop at a low ceiling, or at the first height that clears the wall.
                for (int tiles = 2; tiles <= MaxHopTiles; tiles++)
                {
                    Vector2 raised = new Vector2(0f, -tiles * 16f);
                    if (Collision.SolidCollision(footBox + raised, FootWidth, bodyAboveStep))
                    {
                        break;
                    }
                    if (!Collision.SolidCollision(ahead + raised, FootWidth, bodyAboveStep))
                    {
                        float hopHeight = tiles * 16f + 14f;
                        NPC.velocity.Y = -(float)Math.Sqrt(2f * gravity * hopHeight);
                        hopSpeed = travel * Math.Max(speed, 3.5f);
                        NPC.velocity.X = hopSpeed;
                        NPC.netUpdate = true;
                        return;
                    }
                }
                NPC.velocity.X = 0f;
                routeTimer = RouteTicks;
                return;
            }

            int edgeColumn = (int)((NPC.Center.X + travel * (FootWidth * 0.5f + 8f)) / 16f);
            int edgeFloor = FindFloor(edgeColumn, soleRow, 40);
            bool ledge = edgeFloor < 0 || edgeFloor - soleRow > 4;
            bool deadly = edgeFloor < 0 || Main.tile[edgeColumn, edgeFloor - 1].LiquidAmount > 0;
            if (ledge && travel != direction)
            {
                NPC.velocity.X = 0f;
                return;
            }
            if (ledge && rise > -24f)
            {
                // The target is level or higher, so look for a landing within 14 tiles before dropping in.
                for (int tiles = 2; tiles <= 14; tiles++)
                {
                    int column = edgeColumn + travel * tiles;
                    int landingRow = FindFloor(column, soleRow - 3, 6);
                    if (landingRow < 0)
                    {
                        continue;
                    }

                    // Land two tiles past the lip so the whole foot box is supported.
                    Vector2 landing = new Vector2((column + travel * 2) * 16f + 8f, landingRow * 16f);
                    Vector2 landingBox = landing - new Vector2(FootWidth * 0.5f, NPC.height);
                    if (Collision.SolidCollision(landingBox, FootWidth, bodyAboveStep))
                    {
                        continue;
                    }

                    float distance = Math.Abs(landing.X - NPC.Center.X);
                    float flight = MathHelper.Clamp(distance / 7f, 30f, 60f);
                    NPC.velocity.Y = (landing.Y - NPC.Bottom.Y) / flight - gravity * flight * 0.5f;
                    hopSpeed = travel * distance / flight;
                    NPC.velocity.X = hopSpeed;
                    NPC.netUpdate = true;
                    return;
                }
            }
            if (ledge && deadly)
            {
                NPC.velocity.X = 0f;
                routeTimer = RouteTicks;
                return;
            }

            float wanted = travel * speed;
            NPC.velocity.X += MathHelper.Clamp(wanted - NPC.velocity.X, -acceleration, acceleration);
        }

        // Find the ground under each paw, then lean and lower the body so all four legs can reach it.
        // Paw heights are kept in world space, so a planted paw stays put while the body moves over it.
        private void UpdateStance()
        {
            float soleY = NPC.Bottom.Y + NPC.gfxOffY;
            bool supported = !Airborne && !NPC.noTileCollide;
            int[] pose = joints[PoseIndex()];
            int firstRow = (int)((NPC.Bottom.Y - 1f) / 16f) - 3;
            Span<float> pawX = stackalloc float[4];

            for (int leg = 0; leg < 4; leg++)
            {
                Vector2 sole = HindSole;
                if (leg % 2 == 1)
                {
                    sole = ForeSole;
                }
                float ankleAngle = MathHelper.ToRadians(pose[leg * 9 + 8]);
                pawX[leg] = pose[leg * 9 + 6] + sole.RotatedBy(ankleAngle).X;
                if (leg % 2 == 1)
                {
                    pawX[leg] += ForePullBack;
                }

                // In the air the legs ease back to their drawn pose, relative to the moving body.
                float targetFloor = soleY + (pawFloor[leg] - stanceBase) * 0.8f;
                float targetTilt = 0f;
                if (supported)
                {
                    // Probe 10px either side of the paw. Index 0 is the toe side.
                    Span<float> surface = stackalloc float[2];
                    for (int side = 0; side < 2; side++)
                    {
                        float probeX = NPC.Center.X - facing * (pawX[leg] - 10f + side * 20f) * NPC.scale;
                        probeX += NPC.velocity.X; // The body still moves this far before it is drawn
                        int column = (int)(probeX / 16f);
                        int row = FindFloor(column, firstRow, 10); // Going down, the fore paws are 5 rows below the box

                        // A wall above knee height or an open drop gives no footing. Keep that side level.
                        surface[side] = NPC.Bottom.Y;
                        if (row <= firstRow)
                        {
                            continue;
                        }

                        surface[side] = row * 16f;
                        Tile tile = Main.tile[column, row];
                        float across = probeX - column * 16f;
                        if (tile.IsHalfBlock)
                        {
                            surface[side] += 8f;
                        }
                        else if (tile.Slope == SlopeType.SlopeDownLeft)
                        {
                            surface[side] += across;
                        }
                        else if (tile.Slope == SlopeType.SlopeDownRight)
                        {
                            surface[side] += 16f - across;
                        }
                    }

                    // Favour the higher side, so a paw across a stair edge rests on it instead of sinking in.
                    float highest = Math.Min(surface[0], surface[1]);
                    targetFloor = (surface[0] + surface[1] + highest * 2f) * 0.25f;
                    targetTilt = MathHelper.Clamp((float)Math.Atan2(surface[1] - surface[0], 20f), -0.65f, 0.65f);
                }

                // Rise faster than it falls, so a stepping paw does not cut through a stair.
                float follow = 0.35f;
                if (targetFloor < pawFloor[leg])
                {
                    follow = 0.6f;
                }
                if (!supported || Math.Abs(targetFloor - pawFloor[leg]) > 72f)
                {
                    follow = 1f; // Airborne easing is already in the target. A bigger jump is a spawn or teleport
                }
                pawFloor[leg] = MathHelper.Lerp(pawFloor[leg], targetFloor, follow);
                pawTilt[leg] = MathHelper.Lerp(pawTilt[leg], targetTilt, 0.35f);
            }
            stanceBase = soleY;

            float hindFloor = (pawFloor[0] + pawFloor[2]) * 0.5f;
            float foreFloor = (pawFloor[1] + pawFloor[3]) * 0.5f;
            float targetPitch = 0f;
            float targetSink = 0f;
            if (supported)
            {
                float hindX = (pawX[0] + pawX[2]) * 0.5f;
                float foreX = (pawX[1] + pawX[3]) * 0.5f;
                float legSpan = Math.Max(40f, hindX - foreX) * NPC.scale;
                float slope = (float)Math.Atan2(hindFloor - foreFloor, legSpan);
                targetPitch = MathHelper.Clamp(slope * 0.75f, -MaxPitch, MaxPitch);

                // The hind legs are almost straight in the art. Crouch toward the lower one so it can reach.
                float lowest = Math.Max(pawFloor[0], pawFloor[2]);
                targetSink = MathHelper.Lerp(hindFloor, lowest, 0.9f) - soleY;
                targetSink = MathHelper.Clamp(targetSink, -12f, MaxBodySink);
            }
            pitch = MathHelper.Lerp(pitch, targetPitch, 0.15f);
            footSink = MathHelper.Lerp(footSink, targetSink, 0.2f);
        }

        // Carry a point of the drawn body through the current lean and crouch. Unscaled, from the feet, facing left.
        private Vector2 OnBody(Vector2 point)
        {
            Vector2 offset = (point - PitchPivot).RotatedBy(pitch);
            return PitchPivot + offset + new Vector2(0f, footSink / NPC.scale);
        }

        // Bend one leg to put its paw on the ground found by UpdateStance. Fills hip, knee and ankle points and
        // the angles of the three pieces. On flat ground this returns the authored pose unchanged.
        private void PoseLeg(int leg, int pose, Span<Vector2> points, Span<float> angles)
        {
            int[] authored = joints[pose];
            Span<Vector2> drawn = stackalloc Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                int start = leg * 9 + i * 3;
                drawn[i] = new Vector2(authored[start], authored[start + 1]);
                angles[i] = MathHelper.ToRadians(authored[start + 2]);
            }

            bool fore = leg % 2 == 1;
            Vector2 sole = HindSole;
            if (fore)
            {
                sole = ForeSole;
            }
            Vector2 contact = drawn[2] + sole.RotatedBy(angles[2]);
            float lift = -contact.Y;
            float groundAngle = angles[2];

            // The forearms hang clear of the ground while standing and walking. On a slope they come down and climb:
            // each paw pulls back on the ground for half the stride, then arcs forward 14px high.
            if (fore && pose < 2 * Columns)
            {
                float climb = MathHelper.Clamp(Math.Abs(pitch) / ClimbPitch, 0f, 1f);
                float climbLift = 0f;
                if (pose >= Columns)
                {
                    int pullStart = 1;
                    if (leg == 3)
                    {
                        pullStart = 7;
                    }
                    int phase = (pose + Columns - pullStart) % Columns;
                    if (phase > 6)
                    {
                        climbLift = 14f * (float)Math.Sin(MathHelper.Pi * (phase - 6) / 6f);
                    }
                }
                lift = MathHelper.Lerp(lift, climbLift, climb);
                groundAngle *= 1f - climb;
            }

            // A paw raised over 44px, such as a cocked claw, moves with the body. Under 16px it follows the ground.
            float grounded = MathHelper.Clamp((44f - lift) / 28f, 0f, 1f);
            float floor = (pawFloor[leg] - NPC.Bottom.Y - NPC.gfxOffY) / NPC.scale;
            groundAngle += pawTilt[leg];
            Vector2 groundAnkle = new Vector2(contact.X, floor - lift) - sole.RotatedBy(groundAngle);
            if (fore)
            {
                groundAnkle.X += ForePullBack;
            }

            Vector2 ankle = Vector2.Lerp(OnBody(drawn[2]), groundAnkle, grounded);
            points[0] = OnBody(drawn[0]);
            angles[2] = MathHelper.Lerp(angles[2] + pitch, groundAngle, grounded);

            // Two-bone solve with the authored bone lengths. Knees bend forward and elbows bend back.
            Vector2 drawnUpper = drawn[1] - drawn[0];
            Vector2 drawnLower = drawn[2] - drawn[1];
            float upper = drawnUpper.Length();
            float lower = drawnLower.Length();
            Vector2 reach = ankle - points[0];
            float distance = MathHelper.Clamp(reach.Length(), Math.Abs(upper - lower) + 4f, upper + lower);
            Vector2 toAnkle = reach.SafeNormalize(Vector2.UnitY);
            float cosine = (upper * upper + distance * distance - lower * lower) / (2f * upper * distance);
            float bend = (float)Math.Acos(MathHelper.Clamp(cosine, -1f, 1f));
            if (fore)
            {
                bend = -bend;
            }
            points[1] = points[0] + toAnkle.RotatedBy(bend) * upper;
            points[2] = points[0] + toAnkle * distance;
            angles[0] += (points[1] - points[0]).ToRotation() - drawnUpper.ToRotation();
            angles[1] += (points[2] - points[1]).ToRotation() - drawnLower.ToRotation();
        }

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = Columns;
        }

        public override void SetDefaults()
        {
            NPC.width = 140;
            NPC.height = 130;
            NPC.aiStyle = -1;
            ExpertDamage.Contact(NPC, ContactExpertDamage);
            NPC.defense = 65;
            NPC.lifeMax = 20000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.value = 80000;
            NPC.npcSlots = 7;
            NPC.knockBackResist = 0f;
            NPC.lavaImmune = true;
            NPC.buffImmune[BuffID.Venom] = true;
            NPC.buffImmune[BuffID.OnFire] = true;
            NPC.buffImmune[BuffID.CursedInferno] = true;
            NPC.buffImmune[BuffID.Confused] = true;

            var fighter = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            fighter.NavSearchRadius = RouteRadius;
            fighter.MaxJumpPower = 10f;
            fighter.MaxJumpBoost = 6f;
            // Only used while no route exists. Stay close enough to resume the chase.
            fighter.KiteRangeMin = 6f;
            fighter.KiteRangeMax = 14f;
            fighter.BeastStaleWanderTicks = int.MaxValue; // Never lose interest in a target it can still see
            fighter.BeastSinkMaxTiles = 0; // UpdateStance replaces the shared sink
            fighter.PatrolMode = PatrolMode.Wander;
            fighter.BeastRetreatSpeedCalm = 2f;
            fighter.BeastRetreatSpeedHit = WalkSpeed;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)move);
            writer.Write((short)elapsed);
            writer.Write((sbyte)facing);
            writer.Write(stepSpeed);
            writer.Write(stride);
            writer.Write((byte)chargeTicks);
            writer.Write((byte)landing);
            writer.Write((byte)airTime);
            writer.Write(corrected);
            writer.Write(landed);
            writer.Write((byte)feintPose);
            writer.Write(NPC.scale);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Move incoming = (Move)reader.ReadByte();
            if (incoming != move)
            {
                landingPlayed = false;
                chargeHits.Clear();
            }
            move = incoming;
            elapsed = reader.ReadInt16();
            facing = reader.ReadSByte();
            stepSpeed = reader.ReadSingle();
            stride = reader.ReadSingle();
            chargeTicks = reader.ReadByte();
            landing = reader.ReadByte();
            airTime = reader.ReadByte();
            corrected = reader.ReadBoolean();
            landed = reader.ReadBoolean();
            feintPose = reader.ReadByte();
            NPC.scale = reader.ReadSingle();
            NPC.spriteDirection = facing;
        }

        private void Begin(Move next)
        {
            if (next == Move.Feint)
            {
                feintPose = PoseIndex();
            }

            if (move == Move.PursuitCharge)
            {
                chargeCooldown = ChargeCooldown;
            }
            chargeTicks = 0;
            chargeHits.Clear();

            move = next;
            elapsed = 0;
            airTime = 0;
            corrected = false;
            landed = false;
            landingPlayed = false;
            stepSpeed = 0f;
            NPC.netUpdate = true;
        }

        public void OnStagger(NPC npc)
        {
            var fighter = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();
            fighter.AttackTelegraphing = false;
            fighter.AttackCommitted = false;
            NPC.noTileCollide = false; // Navigation may have been pushing through a thin wall
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Begin(Move.Pursuit);
                pause = 18;
            }
        }

        public override void AI()
        {
            var fighter = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            fighter.AttackTelegraphing = false;
            fighter.AttackCommitted = false;
            if (fighter.StaggerTimer > 0)
            {
                return;
            }

            if (authority)
            {
                pause = Math.Max(0, pause - 1);
                breathCooldown = Math.Max(0, breathCooldown - 1);
                rainCooldown = Math.Max(0, rainCooldown - 1);
                leapCooldown = Math.Max(0, leapCooldown - 1);
                chargeCooldown = Math.Max(0, chargeCooldown - 1);
                if (!NPC.HasValidTarget)
                {
                    if (move != Move.Pursuit)
                    {
                        Begin(Move.Pursuit);
                    }
                    NPC.TargetClosest();
                }
            }

            if (!NPC.HasValidTarget)
            {
                NPC.EncourageDespawn(60);
                return;
            }

            Player target = Main.player[NPC.target];
            elapsed++;
            if (move == Move.Pursuit && elapsed >= 120)
            {
                elapsed = 0;
            }

            if (move == Move.Pursuit || (move == Move.RainOfFire && elapsed > RainTell))
            {
                // Only the server runs the fighter's random decisions, navigation and target selection.
                if (authority)
                {
                    float speed = WalkSpeed;
                    float acceleration = 1.5f;
                    bool enraged = NPC.life < NPC.lifeMax * 0.2f;
                    if (enraged)
                    {
                        speed = EnragedWalkSpeed;
                        acceleration = 2.1f;
                    }

                    // Break into a run when the target is far away, and settle back to a walk near attack range.
                    float targetGap = Math.Abs(target.Center.X - NPC.Center.X);
                    if (targetGap > RunStartGap)
                    {
                        running = true;
                    }
                    else if (targetGap < RunStopGap)
                    {
                        running = false;
                    }
                    if (running && move == Move.Pursuit)
                    {
                        speed = RunSpeed;
                        acceleration = 0.35f;
                        if (enraged)
                        {
                            speed = EnragedRunSpeed;
                        }
                    }

                    int oldFacing = facing;
                    int bodyWidth = NPC.width;
                    Vector2 oldVelocity = NPC.velocity;
                    routeTimer = Math.Max(0, routeTimer - 1);

                    // A zero radius turns the pathfinder off while the direct chase is working.
                    // FighterAI still owns targeting, give-up, teleports and evasion.
                    bool onFoot = routeTimer == 0 && !NPC.noTileCollide;
                    fighter.NavSearchRadius = RouteRadius;
                    if (onFoot)
                    {
                        fighter.NavSearchRadius = 0;
                    }
                    ResizeAroundCenter(NPC, FootWidth);
                    tsorcRevampAIs.FighterAI(NPC, topSpeed: speed, acceleration: acceleration, canPounce: false,
                        canDodgeroll: false, canTeleport: true, minSurfaceWidth: 4, canWalkBackwards: true);
                    ResizeAroundCenter(NPC, bodyWidth);
                    if (!NPC.HasValidTarget)
                    {
                        return;
                    }

                    if (onFoot && fighter.PursuitState == PursuitState.Pursue && !fighter.Fleeing && !fighter.InEvasion
                        && fighter.TeleportCountdown == 0 && fighter.TeleportAppearanceTimer == 0)
                    {
                        NPC.velocity = oldVelocity;
                        NPC.noTileCollide = false;
                        PursueOnFoot(Main.player[NPC.target], speed, acceleration);
                    }

                    // Fighter speed includes personality and world scaling. Cap grounded travel
                    // after navigation so those bonuses cannot turn walking into a sprint.
                    if (NPC.velocity.Y == 0f)
                    {
                        NPC.velocity.X = MathHelper.Clamp(NPC.velocity.X, -speed, speed);
                    }

                    target = Main.player[NPC.target];
                    facing = NPC.direction;
                    if (facing != oldFacing || elapsed % 10 == 0)
                    {
                        NPC.netUpdate = true;
                    }

                    if (move == Move.Pursuit && pause == 0 && NPC.velocity.Y == 0f && !NPC.noTileCollide && !fighter.Fleeing
                        && !fighter.InEvasion && fighter.TeleportCountdown == 0 && fighter.TeleportAppearanceTimer == 0)
                    {
                        SelectMove(target);
                    }
                }

                // Clients run this too, so stairs do not stop them between position updates.
                FollowGround();
            }

            NPC.spriteDirection = facing;
            if (move != Move.Pursuit)
            {
                NPC.direction = facing;
            }

            if (NPC.lavaWet && move != Move.LeapingRake)
            {
                NPC.velocity.Y -= 2f;
            }

            switch (move)
            {
                case Move.ClawRake:
                case Move.Bite:
                case Move.LeapingRake:
                    TickMelee(target, fighter, authority);
                    break;

                case Move.PursuitCharge:
                case Move.ChargeRecovery:
                    TickCharge(target, fighter, authority);
                    break;

                case Move.Feint:
                    NPC.velocity.X *= 0.65f;
                    fighter.AttackTelegraphing = true;
                    if (authority && elapsed >= 22)
                    {
                        Begin(Move.Pursuit);
                    }
                    break;

                case Move.FireBreath:
                case Move.RainOfFire:
                    TickFire(target, fighter, authority);
                    break;
            }

            // Match the original fighter's per-spawn strength roll on both peers. Never compound it.
            int contact = ContactExpertDamage;
            if (move == Move.ClawRake)
            {
                contact = ClawExpertDamage;
            }
            else if (move == Move.Bite)
            {
                contact = BiteExpertDamage;
            }
            else if (move == Move.LeapingRake)
            {
                contact = LeapExpertDamage;
            }
            else if (move == Move.PursuitCharge)
            {
                contact = ChargeExpertDamage;
            }
            NPC.damage = (int)(ExpertDamage.ScaleContact(contact) * fighter.Strength);

            if (NPC.velocity.Y != 0f)
            {
                fallTicks++;
            }
            else
            {
                fallTicks = 0;
            }

            if (Airborne)
            {
                landing = 6;
            }
            else if (landing > 0)
            {
                landing--;
            }

            float strideLength = 96f;
            if (move == Move.PursuitCharge || Math.Abs(NPC.velocity.X) > RunPoseSpeed)
            {
                strideLength = 144f;
            }
            stride += Math.Abs(NPC.velocity.X) / (strideLength * NPC.scale);
            stride %= 1f;
            UpdateStance();
        }

        private void SelectMove(Player target)
        {
            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            float height = Math.Abs(target.Bottom.Y - NPC.Bottom.Y);
            float distance = NPC.Distance(target.Center);
            bool clear = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
            Span<Move> options = stackalloc Move[6];
            int count = 0;
            if (clear && height <= 28f)
            {
                if (gap >= 28f * NPC.scale && gap <= 128f)
                {
                    options[count] = Move.ClawRake;
                    count++;
                }
                if (gap >= 74f && gap <= 150f)
                {
                    options[count] = Move.Bite;
                    count++;
                }
            }

            if (clear && height <= 64f && gap >= 150f && gap <= 410f && leapCooldown == 0 && !NPC.wet
                && !Collision.SolidCollision(NPC.Center - new Vector2(FootWidth * 0.5f, NPC.height * 0.5f + 90f), FootWidth, NPC.height))
            {
                options[count] = Move.LeapingRake;
                count++;
            }
            if (clear && height <= ChargeHeight && gap >= 220f && gap <= 720f && chargeCooldown == 0 && !NPC.wet)
            {
                options[count] = Move.PursuitCharge;
                count++;
            }
            if (clear && breathCooldown == 0 && distance < 620f && gap > 130f && Main.rand.NextBool(12))
            {
                options[count] = Move.FireBreath;
                count++;
            }
            if (rainCooldown == 0 && distance < RainRange && Main.rand.NextBool(120))
            {
                options[count] = Move.RainOfFire;
                count++;
            }
            if (count == 0)
            {
                return;
            }

            int choice = Main.rand.Next(count);
            if (count > 1 && options[choice] == previous)
            {
                choice = (choice + 1) % count;
            }

            previous = options[choice];
            Begin(previous);
            if (target.Center.X < NPC.Center.X)
            {
                facing = -1;
            }
            else
            {
                facing = 1;
            }
            NPC.velocity.X = 0f;
            if (move == Move.RainOfFire)
            {
                rainCooldown = 720;
            }
            else if (move == Move.PursuitCharge)
            {
                stride = 0f;
            }
            else if (move == Move.LeapingRake)
            {
                leapCooldown = 240;
            }
        }

        // Lower the head for one second, then commit to a straight pass. Only the moving
        // head and shoulder are live. The 36-tick stop leaves the back open to punishment.
        private void TickCharge(Player target, tsorcRevampGlobalNPC fighter, bool authority)
        {
            if (move == Move.ChargeRecovery)
            {
                NPC.velocity.X = 0f;
                if (!Main.dedServ && elapsed == 1 && NPC.velocity.Y == 0f)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsStep, NPC.Bottom);
                    EmitDust(NPC.Bottom, Vector2.Zero, DustID.Dirt, 24);
                }

                if (authority && elapsed >= RecoveryTicks)
                {
                    Begin(Move.Pursuit);
                    pause = 24;
                }
                return;
            }

            fighter.AttackTelegraphing = elapsed < ChargeTell - 20;
            fighter.AttackCommitted = !fighter.AttackTelegraphing;
            Vector2 feet = NPC.Bottom - new Vector2(facing * 18f, 3f);
            if (elapsed < ChargeTell)
            {
                NPC.velocity.X = 0f;
                if (!Main.dedServ)
                {
                    if (elapsed == 1)
                    {
                        SoundEngine.PlaySound(SoundID.DeerclopsStep, feet);
                    }
                    if (elapsed == ChargeTell - 20)
                    {
                        SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.6f, Pitch = -0.5f }, NPC.Center);
                        EmitDust(feet, Vector2.Zero, DustID.Dirt, 12);
                    }
                    EmitDust(feet, Vector2.Zero, DustID.Dirt, 1 + elapsed / 20);
                }
                return;
            }

            if (authority && elapsed == ChargeTell)
            {
                float ahead = (target.Center.X - NPC.Center.X) * facing;
                float height = Math.Abs(target.Bottom.Y - NPC.Bottom.Y);
                bool clear = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                if (!clear || ahead < 130f || ahead > 800f || height > ChargeHeight)
                {
                    Begin(Move.ChargeRecovery);
                    return;
                }

                // Lead a retreating player by up to six tiles. Never shorten the pass for a roll
                // toward the Feral Beast or let it pivot after crossing a player.
                float lead = MathHelper.Clamp(target.velocity.X * facing * 12f, 0f, 96f);
                float distance = Math.Min(ahead + lead + ChargeOverrun, 960f);
                chargeTicks = (int)Math.Ceiling(distance / ChargeSpeed);
                NPC.netUpdate = true;
            }

            // Clients wait for the launch packet. The server can cut the pass short on terrain.
            bool stopped = elapsed >= ChargeTell + chargeTicks;
            if (authority && !stopped)
            {
                // Look just past the leading foot and two tiles down, so steps are fine but a ledge stops the pass.
                // Under 4px per tick of fall is a step down, not a drop.
                Vector2 probe = NPC.Bottom + new Vector2(facing * 40f - 4f, -2f);
                bool groundAhead = Collision.SolidCollision(probe, 8, 36, true);
                stopped = NPC.collideX || Math.Abs(NPC.velocity.Y) > 4f || !groundAhead;
            }
            if (stopped)
            {
                NPC.velocity.X = 0f;
                if (authority)
                {
                    Begin(Move.ChargeRecovery);
                }
                return;
            }

            NPC.velocity.X = facing * ChargeSpeed;
            FollowGround();
            if (!Main.dedServ)
            {
                int running = elapsed - ChargeTell;
                if (running == 0)
                {
                    EmitDust(feet, Vector2.Zero, DustID.Dirt, 16);
                }
                if (running % 12 == 0)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.55f }, feet);
                }
                EmitDust(feet, NPC.velocity, DustID.Dirt, 3);
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return move != Move.PursuitCharge || !chargeHits.Contains(target.whoAmI);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {
            // The victim's normal NPC contact hook records only that player's hit. Running
            // alongside the head cannot give a second hit when post-hit immunity expires.
            if (move == Move.PursuitCharge)
            {
                chargeHits.Add(target.whoAmI);
            }
        }

        // Claw loads for 44 ticks, bite for 33. The leap spends another 40 pose ticks airborne.
        // All three use 12 single-tick strike frames (2–11 live), then 36 harmless ticks.
        private void TickMelee(Player target, tsorcRevampGlobalNPC fighter, bool authority)
        {
            bool leap = move == Move.LeapingRake;
            bool bite = move == Move.Bite;
            int tell = ClawTell;
            if (bite)
            {
                tell = BiteTell;
            }
            else if (leap)
            {
                tell = LeapTell;
            }

            float forward = (target.Center.X - NPC.Center.X) * facing;
            float vertical = target.Bottom.Y - NPC.Bottom.Y;
            int release = tell;
            if (leap)
            {
                release = LeapLaunch;
            }

            if (elapsed < release)
            {
                NPC.velocity.X *= 0.5f;
            }
            else if (elapsed == release && authority)
            {
                float reach = 128f;
                float standOff = 64f * NPC.scale;
                float maxStep = 64f;
                float height = 28f;
                float minimum = 28f * NPC.scale;
                if (bite)
                {
                    reach = 150f;
                    standOff = 90f * NPC.scale;
                    maxStep = 60f;
                    minimum = 66f * NPC.scale;
                }
                else if (leap)
                {
                    reach = 442f;
                    height = 64f;
                    minimum = 105f;
                }

                bool clear = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                if (forward < minimum || forward > reach || Math.Abs(vertical) > height || !clear || NPC.velocity.Y != 0f)
                {
                    Begin(Move.Feint);
                    return;
                }

                if (leap)
                {
                    // Gravity applies once after each AI update, including launch. Leave room for the claw.
                    float lead = MathHelper.Clamp(target.velocity.X * facing * 10f, -48f, 48f);
                    float travel = forward + lead - 72f * NPC.scale;
                    NPC.velocity.X = facing * MathHelper.Clamp(travel / FlightTicks, 0f, 10f);
                    NPC.velocity.Y = vertical / FlightTicks - NPC.gravity * (FlightTicks + 1) * 0.5f;
                }
                else
                {
                    float step = MathHelper.Clamp(forward - standOff, 0f, maxStep);
                    stepSpeed = facing * step / 8f;
                }
                NPC.netUpdate = true;
            }

            if (leap && elapsed > LeapLaunch && !landed)
            {
                airTime++;
                if (elapsed <= LeapTell)
                {
                    // Hold the cocked arm until the server sees a floor within four falling ticks.
                    elapsed = Math.Min(elapsed, LeapTell - 1);
                }
                if (authority)
                {
                    if (NPC.collideX || airTime > 90 || (NPC.collideY && NPC.oldVelocity.Y < 0f))
                    {
                        Begin(Move.Feint);
                        return;
                    }

                    if (!corrected && NPC.velocity.Y >= 0f)
                    {
                        corrected = true;
                        float remaining = Math.Max(8, FlightTicks - airTime);
                        float lead = MathHelper.Clamp(target.velocity.X * facing * 6f, -30f, 30f);
                        float travel = forward + lead - 72f * NPC.scale;
                        float desired = MathHelper.Clamp(travel / remaining, 0f, 10f);
                        float change = MathHelper.Clamp(desired - NPC.velocity.X * facing, -3f, 3f);
                        NPC.velocity.X += facing * change;
                        NPC.netUpdate = true;
                    }

                    if (NPC.velocity.Y >= 0f && elapsed < LeapTell)
                    {
                        float drop = NPC.velocity.Y * 4f + NPC.gravity * 10f + 1f;
                        Vector2 floor = Collision.TileCollision(
                            NPC.position + new Vector2((NPC.width - FootWidth) * 0.5f, 0f), new Vector2(0f, drop), FootWidth, NPC.height);
                        if (floor.Y < drop || NPC.collideY)
                        {
                            elapsed = LeapTell;
                            NPC.netUpdate = true;
                        }
                    }

                    if (NPC.collideY && NPC.velocity.Y == 0f)
                    {
                        landed = true;
                        NPC.velocity.X = 0f;
                        NPC.netUpdate = true;
                    }
                }
            }

            if (!leap && elapsed >= tell)
            {
                NPC.velocity.X = 0f;
                if (elapsed < tell + 8)
                {
                    NPC.velocity.X = stepSpeed;
                }
            }

            int swing = elapsed - tell;
            fighter.AttackCommitted = elapsed >= release - 20 && swing <= StrikeTicks;
            fighter.AttackTelegraphing = !fighter.AttackCommitted;
            if (authority && swing >= StrikeTicks + RecoveryTicks)
            {
                Begin(Move.Pursuit);
                pause = 12;
                return;
            }
            if (Main.dedServ)
            {
                return;
            }

            int pose = PoseIndex();
            Vector2 focus = Socket(pose, bite);
            int dustType = DustID.OrangeTorch;
            if (bite)
            {
                dustType = DustID.RedTorch;
            }
            if (elapsed == release - 20)
            {
                SoundEngine.PlaySound(SoundID.NPCDeath10 with { Volume = 0.5f, Pitch = -0.45f }, NPC.Center);
                EmitDust(focus, Vector2.Zero, dustType, 12);
            }
            if (elapsed < tell)
            {
                int count = 1 + Math.Min(2, elapsed * 3 / release);
                EmitDust(focus, Vector2.Zero, dustType, count);
            }
            if (leap && elapsed == LeapLaunch)
            {
                EmitDust(NPC.Bottom, Vector2.Zero, DustID.Dirt, 16);
            }
            if (leap && landed && !landingPlayed)
            {
                landingPlayed = true;
                SoundEngine.PlaySound(SoundID.DeerclopsStep, NPC.Bottom);
                EmitDust(NPC.Bottom, Vector2.Zero, DustID.Dirt, 24);
            }
            if (swing == 1)
            {
                SoundStyle sound = SoundID.Item1;
                if (bite)
                {
                    sound = SoundID.NPCHit9;
                }
                SoundEngine.PlaySound(sound with { Pitch = -0.45f }, focus);
                EmitDust(focus, Vector2.Zero, dustType, 14);
            }
            if (swing >= 1 && swing <= StrikeTicks)
            {
                Vector2 sweep = focus - Socket(pose - 1, bite) + NPC.velocity;
                int count = Math.Max(3, (int)Math.Ceiling(sweep.Length() / 5f));
                EmitDust(focus, sweep, dustType, count);
            }
        }

        public override bool ModifyCollisionData(Rectangle victimHitbox, ref int immunityCooldownSlot,
            ref MultipliableFloat damageMultiplier, ref Rectangle npcHitbox)
        {
            if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
            {
                npcHitbox = Rectangle.Empty;
                return false;
            }
            if (move == Move.Pursuit || move == Move.FireBreath || move == Move.RainOfFire)
            {
                return true;
            }

            npcHitbox = Rectangle.Empty;
            if (move == Move.PursuitCharge)
            {
                if (elapsed >= ChargeTell && elapsed < ChargeTell + chargeTicks && NPC.velocity.X * facing > 0f
                    && Collision.CanHitLine(NPC.Center, 1, 1, victimHitbox.Center.ToVector2(), 1, 1))
                {
                    Vector2 shoulder = Socket(PoseIndex(), true) - Vector2.UnitX * (16f * facing * NPC.scale);
                    Vector2 size = new Vector2(60f, 58f) * NPC.scale;
                    npcHitbox = Utils.CenteredRectangle(shoulder, size);
                }
                return false;
            }

            // Only the leading teeth or talons are live. Keep the ordinary contact immunity slot.
            int start = ClawTell;
            bool bite = move == Move.Bite;
            if (bite)
            {
                start = BiteTell;
            }
            else if (move == Move.LeapingRake)
            {
                start = LeapTell;
            }
            else if (move != Move.ClawRake)
            {
                return false;
            }

            int swing = elapsed - start;
            if (swing < 2 || swing > 11)
            {
                return false;
            }

            int pose = PoseIndex();
            Vector2 end = Socket(pose, bite);
            Vector2 startPoint = Socket(pose - 1, bite);
            Vector2 travel = NPC.position - NPC.oldPosition;
            if (travel.LengthSquared() < 32f * 32f)
            {
                startPoint -= travel;
            }
            float radius = 16f * NPC.scale;
            if (bite)
            {
                radius = 19f * NPC.scale;
            }
            Rectangle expanded = victimHitbox;
            expanded.Inflate((int)radius, (int)radius);
            if (Collision.CheckAABBvLineCollision(expanded.TopLeft(), expanded.Size(), startPoint, end)
                && Collision.CanHitLine(NPC.Center, 1, 1, victimHitbox.Center.ToVector2(), 1, 1))
            {
                npcHitbox = victimHitbox;
            }
            return false;
        }

        private void TickFire(Player target, tsorcRevampGlobalNPC fighter, bool authority)
        {
            if (move == Move.FireBreath)
            {
                NPC.velocity.X *= 0.7f;
                fighter.AttackTelegraphing = elapsed < BreathTell - 20;
                fighter.AttackCommitted = !fighter.AttackTelegraphing;
                if (authority && (target.Center.X - NPC.Center.X) * facing < -24f)
                {
                    facing = -facing;
                    NPC.spriteDirection = facing;
                    NPC.netUpdate = true;
                }

                Vector2 mouth = Socket(PoseIndex(), true);
                int shot = elapsed - BreathTell;
                if (!Main.dedServ)
                {
                    if (elapsed == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item119 with { Volume = 0.7f }, mouth);
                    }
                    // Draw embers toward the opening between the fangs, then reverse the flow.
                    float inhale = MathHelper.Clamp(elapsed / (float)BreathTell, 0f, 1f);
                    Lighting.AddLight(mouth, new Vector3(1f, 0.28f, 0.06f) * inhale);
                    if (shot < 0)
                    {
                        int count = 1 + elapsed / 50;
                        Vector2 forward = new Vector2(facing, 0f);
                        for (int i = 0; i < count; i++)
                        {
                            Vector2 arc = forward.RotatedByRandom(1.25f);
                            Vector2 offset = arc * Main.rand.NextFloat(12f, 32f);
                            Dust ember = Dust.NewDustPerfect(mouth + offset, DustID.RedTorch, -offset * 0.12f, 40, default, 1.15f);
                            ember.noGravity = true;
                        }
                        EmitDust(mouth, Vector2.Zero, DustID.OrangeTorch, 1);
                    }
                    else
                    {
                        if (shot == 0)
                        {
                            SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.55f, Pitch = -0.35f }, mouth);
                            EmitDust(mouth, Vector2.Zero, DustID.Torch, 16);
                        }

                        // Shared FireBreath waits eight ticks before its trail starts. Fill the muzzle end
                        // with a short jet that grows with the first flame instead of flashing to full length.
                        Vector2 direction = target.Center - mouth;
                        direction = direction.SafeNormalize(new Vector2(facing, 0f));
                        float length = Math.Min(8, shot) * 9f;
                        Vector2 jet = direction * length;
                        int count = Math.Max(4, (int)Math.Ceiling(length / 6f));
                        EmitDust(mouth + jet, jet, DustID.OrangeTorch, count);
                    }
                }

                // The original countdown fired at 68, 64, ... 4 remaining, starting three ticks in.
                if (authority && shot >= 3 && shot <= BreathDuration && (shot - 3) % 4 == 0)
                {
                    Vector2 velocity = UsefulFunctions.Aim(mouth, target.Center, 9f);
                    velocity += Main.rand.NextVector2Circular(1.5f, 1.5f);
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), mouth, velocity,
                        ModContent.ProjectileType<FireBreath>(), ExpertDamage.Projectile(FireBreathExpertDamage), 0f, Main.myPlayer);
                }
                if (authority && shot >= BreathDuration)
                {
                    breathCooldown = 300;
                    Begin(Move.Pursuit);
                    pause = 36;
                }
                return;
            }

            int rainTick = elapsed - RainTell - 1;
            bool firing = rainTick >= 0 && rainTick % RainSpacing == 0;
            if (elapsed <= RainTell)
            {
                NPC.velocity.X *= 0.6f;
                fighter.AttackTelegraphing = true;
                if (!Main.dedServ)
                {
                    int pose = PoseIndex();
                    Vector2 jaw = Socket(pose, true);
                    if (elapsed == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item170 with { Volume = 0.7f }, NPC.Center);
                    }
                    if (elapsed == 75)
                    {
                        SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.65f, Pitch = -0.6f }, jaw);
                    }

                    EmitDust(jaw, Vector2.Zero, DustID.Shadowflame, 1 + elapsed / 45);
                    if (elapsed >= 60)
                    {
                        Vector2 claw = Socket(pose, false);
                        EmitDust(claw, Vector2.Zero, DustID.Shadowflame, 2);
                        Lighting.AddLight(claw, 0.45f, 0.08f, 0.7f);
                    }
                    if (elapsed == RainTell)
                    {
                        EmitDust(jaw, Vector2.Zero, DustID.Shadowflame, 16);
                    }
                }
            }
            else if (firing && !Main.dedServ)
            {
                // Keep the recurring cue visible during pursuit without interrupting the gait.
                Vector2 crest = NPC.Top + Vector2.UnitY * 24f;
                EmitDust(crest, -Vector2.UnitY * 14f, DustID.Shadowflame, 4);
            }
            if (!authority)
            {
                return;
            }

            // Reservoir sampling gives each nearby living player an equal chance per meteor.
            Player victim = null;
            int nearby = 0;
            foreach (Player player in Main.ActivePlayers)
            {
                if (player.dead || NPC.Distance(player.Center) >= RainRange + 300f)
                {
                    continue;
                }

                player.AddBuff(BuffID.Darkness, 40);
                if (firing)
                {
                    nearby++;
                    if (Main.rand.Next(nearby) == 0)
                    {
                        victim = player;
                    }
                }
            }
            if (firing && victim != null)
            {
                Vector2 spawn = NPC.Center + new Vector2(Main.rand.NextFloat(-240f, 240f), -Main.rand.NextFloat(240f, 320f));
                float flight = Vector2.Distance(spawn, victim.Center) / 9.5f;
                Vector2 limit = new Vector2(350f, 200f);
                Vector2 lead = Vector2.Clamp(victim.velocity * flight, -limit, limit);
                Vector2 velocity = UsefulFunctions.Aim(spawn, victim.Center + lead, 9.5f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, velocity,
                    ModContent.ProjectileType<DragonMeteor>(), ExpertDamage.Projectile(RainExpertDamage), 2f, Main.myPlayer);
            }
            if (rainTick >= (RainShots - 1) * RainSpacing)
            {
                Begin(Move.Pursuit);
                pause = 24;
            }
        }

        private static void EmitDust(Vector2 center, Vector2 travel, int type, int count)
        {
            bool ground = type == DustID.Dirt;
            bool burst = count >= 12;
            float speed = 0.8f;
            int sparks = 1;
            int haze = 0;
            if (burst)
            {
                speed = 5f;
                sparks = count / 2 + 2;
                haze = count / 3 + 1;
            }
            else if (travel != Vector2.Zero)
            {
                haze = 1;
            }

            for (int i = 0; i < count; i++)
            {
                float fraction = (i + Main.rand.NextFloat()) / count;
                Vector2 position = center - travel * fraction + Main.rand.NextVector2Circular(6f, 5f);
                Vector2 velocity = Main.rand.NextVector2Circular(speed, speed);
                if (ground)
                {
                    velocity.Y = -Math.Abs(velocity.Y) - 1f;
                }
                Dust mote = Dust.NewDustPerfect(position, type, velocity, 45, default, Main.rand.NextFloat(1f, 1.4f));
                mote.noGravity = !ground;
            }

            for (int i = 0; i < sparks; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Circular(speed * 1.7f, speed * 1.7f);
                Dust spark = Dust.NewDustPerfect(center, DustID.AncientLight, velocity, 20, Color.LightGoldenrodYellow, 0.7f);
                spark.noGravity = true;
            }
            for (int i = 0; i < haze; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Circular(1.6f, 1.6f) - Vector2.UnitY;
                Dust smoke = Dust.NewDustPerfect(center, DustID.Smoke, velocity, 150, new Color(113, 78, 52), 0.65f);
                smoke.fadeIn = 1.35f;
                smoke.noLight = true;
            }
        }

        private int PoseIndex()
        {
            if (move == Move.Feint)
            {
                // Unwind the raised arm or open jaw without ever entering the strike row.
                int start = feintPose / Columns * Columns;
                int column = feintPose % Columns;
                return start + Math.Max(0, column - elapsed / 2);
            }
            if (move == Move.ClawRake || move == Move.Bite || move == Move.LeapingRake)
            {
                int row = 4;
                int tell = ClawTell;
                if (move == Move.Bite)
                {
                    row = 7;
                    tell = BiteTell;
                }
                if (move == Move.LeapingRake)
                {
                    row = 10;
                    tell = LeapTell;
                    if (elapsed <= LeapLaunch)
                    {
                        return row * Columns + elapsed / 4;
                    }
                    row++;
                    if (elapsed <= tell)
                    {
                        return row * Columns + (elapsed - LeapLaunch) * 11 / 40;
                    }
                }
                if (elapsed <= tell)
                {
                    return row * Columns + elapsed * 11 / tell;
                }
                int swing = elapsed - tell;
                if (swing <= StrikeTicks)
                {
                    return (row + 1) * Columns + swing - 1;
                }
                int recovery = Math.Min(11, (swing - StrikeTicks - 1) / 3);
                return (row + 2) * Columns + recovery;
            }
            if (move == Move.FireBreath)
            {
                // Slow inhale, then six closely spaced poses to drive the head forward before ignition.
                int shot = elapsed - BreathTell;
                if (shot < -12)
                {
                    return BreathPose + elapsed / 8;
                }
                if (shot < 0)
                {
                    return BreathPose + 18 + (shot + 12) / 2;
                }
                if (shot < BreathDuration - 10)
                {
                    return BreathPose + 24 + shot / 4 % 6;
                }

                int closing = shot - (BreathDuration - 10);
                return BreathPose + 30 + Math.Min(5, closing / 2);
            }
            if (move == Move.RainOfFire)
            {
                // The claws reach overhead, then snap down on the first meteor. Let movement
                // take over immediately if pursuit resumes during the standing recovery.
                if (elapsed < RainTell - 12)
                {
                    return RainPose + elapsed / 5;
                }
                if (elapsed <= RainTell)
                {
                    return RainPose + 22 + (elapsed - RainTell + 12) / 2;
                }
                if (elapsed < RainTell + 22 && NPC.velocity.Y == 0f && Math.Abs(NPC.velocity.X) < 0.1f)
                {
                    if (elapsed < RainTell + 4)
                    {
                        return RainPose + 28 + (elapsed - RainTell) / 2;
                    }
                    return RainPose + 30 + (elapsed - RainTell - 4) / 3;
                }
            }
            if (move == Move.PursuitCharge)
            {
                if (elapsed < 12)
                {
                    return 0;
                }
                if (elapsed < 30)
                {
                    return 24;
                }
                if (elapsed < ChargeTell || chargeTicks == 0)
                {
                    return 25;
                }
                if (elapsed < ChargeTell + chargeTicks)
                {
                    return 36 + (int)(stride * Columns);
                }
                return 34;
            }
            if (move == Move.ChargeRecovery && !Airborne)
            {
                if (elapsed < 12)
                {
                    return 34;
                }
                if (elapsed < 24)
                {
                    return 35;
                }
                return 0;
            }
            if (Airborne)
            {
                if (NPC.velocity.Y < -5f)
                {
                    return 27;
                }
                if (NPC.velocity.Y < -1f)
                {
                    return 28;
                }
                if (NPC.velocity.Y < 1f)
                {
                    return 30;
                }
                if (NPC.velocity.Y < 5f)
                {
                    return 31;
                }
                return 32;
            }
            if (landing > 0)
            {
                return 35 - (landing - 1) / 2;
            }
            int frame = (int)(stride * Columns);
            if (Math.Abs(NPC.velocity.X) > RunPoseSpeed)
            {
                return 36 + frame;
            }
            if (Math.Abs(NPC.velocity.X) > 0.1f)
            {
                return 12 + frame;
            }
            return elapsed / 10 % Columns;
        }

        private Vector2 Socket(int pose, bool mouth)
        {
            int[] points = sockets[pose];
            int index = 2;
            if (mouth)
            {
                index = 0;
            }
            Vector2 point = new Vector2(-points[index], points[index + 1]);
            if (mouth)
            {
                point = OnBody(point);
            }
            else
            {
                // The talons turn with the near fore paw.
                Span<Vector2> legPoints = stackalloc Vector2[3];
                Span<float> legAngles = stackalloc float[3];
                PoseLeg(3, pose, legPoints, legAngles);
                Vector2 drawnAnkle = new Vector2(joints[pose][33], joints[pose][34]);
                float turn = legAngles[2] - MathHelper.ToRadians(joints[pose][35]);
                point = legPoints[2] + (point - drawnAnkle).RotatedBy(turn);
            }
            point.X *= -facing;
            return NPC.Bottom + Vector2.UnitY * NPC.gfxOffY + point * NPC.scale;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Vector2 position = NPC.Bottom - screenPos + Vector2.UnitY * NPC.gfxOffY;
            if (move == Move.RainOfFire)
            {
                float intensity;
                if (elapsed <= RainTell)
                {
                    float charge = elapsed / (float)RainTell;
                    float pulse = 0.75f + 0.25f * (float)Math.Sin(elapsed * 0.18f);
                    intensity = MathHelper.Lerp(0.12f, 0.55f, charge) * pulse;
                }
                else
                {
                    int sinceMeteor = (elapsed - RainTell - 1) % RainSpacing;
                    intensity = 0.38f * MathHelper.Clamp(1f - sinceMeteor / 9f, 0f, 1f);
                }
                Color glow = new Color(150, 40, 210) * intensity;
                for (int i = 0; i < 6 && intensity > 0f; i++)
                {
                    Vector2 offset = new Vector2(6f, 0f).RotatedBy(MathHelper.TwoPi * i / 6f);
                    DrawAnimal(spriteBatch, position + offset, glow);
                }
            }
            DrawAnimal(spriteBatch, position, NPC.GetAlpha(drawColor));
            return false;
        }

        // Far legs, then the body, then near legs. Leg joints snap to the 2px sprite grid, as the art was authored.
        private void DrawAnimal(SpriteBatch spriteBatch, Vector2 feet, Color color)
        {
            int pose = PoseIndex();
            Vector2 mirror = new Vector2(-facing, 1f) * NPC.scale;
            SpriteEffects effects = SpriteEffects.None;
            Vector2 bodyOrigin = FootAnchor + PitchPivot;
            if (facing == 1)
            {
                effects = SpriteEffects.FlipHorizontally;
                bodyOrigin.X = CellWidth - bodyOrigin.X;
            }

            Texture2D legTexture = legPieces.Value;
            Vector2 legOrigin = new Vector2(LegCell * 0.5f);
            Span<Vector2> points = stackalloc Vector2[3];
            Span<float> angles = stackalloc float[3];
            for (int leg = 0; leg < 4; leg++)
            {
                if (leg == 2)
                {
                    Rectangle bodySource = new Rectangle(pose % Columns * CellWidth, pose / Columns * CellHeight, CellWidth, CellHeight);
                    Vector2 bodyPoint = PitchPivot + new Vector2(0f, (float)Math.Floor(footSink / 2f + 0.5f) * 2f / NPC.scale);
                    spriteBatch.Draw(motion.Value, feet + bodyPoint * mirror, bodySource, color, -facing * pitch,
                        bodyOrigin, NPC.scale, effects, 0f);
                }

                PoseLeg(leg, pose, points, angles);
                for (int layer = 0; layer < 3; layer++)
                {
                    // Paw at the back. The hind thigh covers the shin, while the forearm covers the shoulder.
                    int piece = 2 - layer;
                    if (leg % 2 == 1 && layer > 0)
                    {
                        piece = layer - 1;
                    }

                    int angleIndex = (int)Math.Floor(MathHelper.ToDegrees(angles[piece]) * LegAngles / 360f + 0.5f);
                    angleIndex = (angleIndex % LegAngles + LegAngles) % LegAngles;
                    int cell = (leg * 3 + piece) * LegAngles + angleIndex;
                    Rectangle source = new Rectangle(cell % LegColumns * LegCell, cell / LegColumns * LegCell, LegCell, LegCell);
                    Vector2 joint = points[piece];
                    joint.X = (float)Math.Floor(joint.X / 2f + 0.5f) * 2f;
                    joint.Y = (float)Math.Floor(joint.Y / 2f + 0.5f) * 2f;
                    spriteBatch.Draw(legTexture, feet + joint * mirror, source, color, 0f, legOrigin, NPC.scale, effects, 0f);
                }
            }
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life > 0 || Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 7; i++)
            {
                int piece = 3;
                if (i == 0)
                {
                    piece = 1;
                }
                else if (i < 3)
                {
                    piece = 2;
                }
                int gore = Mod.Find<ModGore>("TibianJuggernautGore" + piece).Type;
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, gore);
            }
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<BlueTitanite>(), 1, 2, 3));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<RedTitanite>(), 1, 2, 3));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<WhiteTitanite>(), 1, 2, 3));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<CursedSoul>(), 1, 4, 6));
        }
    }
}
