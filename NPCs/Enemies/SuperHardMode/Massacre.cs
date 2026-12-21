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
    public class Massacre : ModNPC, IStaggerable, IDebugAttackLabel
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

        // The idle strip stays available to vanilla. Each additional row has 12 baked poses.
        // Socket columns are forward and vertical offsets from the feet, mouth first, then claw.
        private const int Columns = 12;
        private const int BreathPose = 14 * Columns;
        private const int RainPose = BreathPose + 3 * Columns;
        private const int CellWidth = 288;
        private const int CellHeight = 208;
        private static readonly Vector2 FootAnchor = new Vector2(146f, 168f);
        private static Asset<Texture2D> motion;
        private static int[][] sockets;

        public string DebugAttackLabel => DebugLabels.Humanize(move.ToString());
        public float DebugLabelRise => 48f;

        public override void Load()
        {
            string path = UsefulFunctions.RefactorableFilepath(typeof(Massacre));
            string relative = path.Substring(Mod.Name.Length + 1);
            sockets = JsonSerializer.Deserialize<int[][]>(Mod.GetFileBytes(relative + "_Sockets.json"));
            if (sockets.Length != RainPose + 3 * Columns)
            {
                throw new InvalidDataException("Juggernaut pose and socket counts disagree.");
            }

            if (!Main.dedServ)
            {
                motion = ModContent.Request<Texture2D>(path + "_Motion");
            }
        }

        public override void Unload()
        {
            motion = null;
            sockets = null;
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
            fighter.NavSearchRadius = 24;
            fighter.MaxJumpPower = 10f;
            fighter.MaxJumpBoost = 6f;
            fighter.KiteRangeMin = 14f;
            fighter.KiteRangeMax = 32f;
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
                    if (NPC.life < NPC.lifeMax * 0.2f)
                    {
                        speed = EnragedWalkSpeed;
                        acceleration = 2.1f;
                    }

                    int oldFacing = facing;
                    tsorcRevampAIs.FighterAI(NPC, topSpeed: speed, acceleration: acceleration, canPounce: false,
                        canDodgeroll: false, canTeleport: true, minSurfaceWidth: 4, canWalkBackwards: true);
                    if (!NPC.HasValidTarget)
                    {
                        return;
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

                    if (move == Move.Pursuit && pause == 0 && NPC.velocity.Y == 0f && !fighter.Fleeing
                        && !fighter.InEvasion && fighter.TeleportCountdown == 0 && fighter.TeleportAppearanceTimer == 0)
                    {
                        SelectMove(target);
                    }
                }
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
                landing = 6;
            }
            else if (landing > 0)
            {
                landing--;
            }

            float strideLength = 96f;
            if (move == Move.PursuitCharge)
            {
                strideLength = 144f;
            }
            stride += Math.Abs(NPC.velocity.X) / (strideLength * NPC.scale);
            stride %= 1f;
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
                && !Collision.SolidCollision(NPC.position - new Vector2(0f, 90f), NPC.width, NPC.height))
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
                // toward the Juggernaut or let it pivot after crossing a player.
                float lead = MathHelper.Clamp(target.velocity.X * facing * 12f, 0f, 96f);
                float distance = Math.Min(ahead + lead + ChargeOverrun, 960f);
                chargeTicks = (int)Math.Ceiling(distance / ChargeSpeed);
                NPC.netUpdate = true;
            }

            // Clients wait for the launch packet. The server can cut the pass short on terrain.
            bool stopped = elapsed >= ChargeTell + chargeTicks;
            if (authority && !stopped)
            {
                Vector2 probe = NPC.Bottom + new Vector2(facing * 54f - 4f, -2f);
                bool groundAhead = Collision.SolidCollision(probe, 8, 24, true);
                stopped = NPC.collideX || NPC.velocity.Y != 0f || !groundAhead;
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
                        Vector2 floor = Collision.TileCollision(NPC.position, new Vector2(0f, drop), NPC.width, NPC.height);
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
            if (move == Move.ChargeRecovery && NPC.velocity.Y == 0f)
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
            if (NPC.velocity.Y != 0f)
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
            Vector2 offset = new Vector2(facing * points[index], points[index + 1]);
            return NPC.Bottom + Vector2.UnitY * NPC.gfxOffY + offset * NPC.scale;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            int pose = PoseIndex();
            Texture2D texture = TextureAssets.Npc[Type].Value;
            Rectangle source = new Rectangle(0, pose * CellHeight, CellWidth, CellHeight);
            if (pose >= Columns)
            {
                texture = motion.Value;
                source.X = pose % Columns * CellWidth;
                source.Y = (pose / Columns - 1) * CellHeight;
            }

            SpriteEffects effects = SpriteEffects.None;
            Vector2 origin = FootAnchor;
            if (facing == 1)
            {
                effects = SpriteEffects.FlipHorizontally;
                origin.X = CellWidth - origin.X;
            }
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
                    spriteBatch.Draw(texture, position + offset, source, glow, NPC.rotation, origin, NPC.scale, effects, 0f);
                }
            }
            Color color = NPC.GetAlpha(drawColor);
            spriteBatch.Draw(texture, position, source, color, NPC.rotation, origin, NPC.scale, effects, 0f);
            return false;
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
