using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.DataStructures;
using System.IO;
using tsorcRevamp.Content.Items.Armor.Enemy.SlograSet;
using tsorcRevamp.NPCs.Invaders;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Accessories.Defensive.Rings;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Items.Potions.Lifegem;
using tsorcRevamp.Content.Items.Weapons.Mixed;
using tsorcRevamp.Content.Items.Weapons.Mixed.DarkTrident;
using tsorcRevamp.Content.Items.Weapons.Ranged.Specialist;
using tsorcRevamp.Content.Items.Weapons.Summon;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses
{
    // Both encounters own their movement and attacks. Use the puppet for the player rig,
    // hand anchor and weapon layer without starting the invader combat loop.
    abstract class SlograPuppet : PuppetNPC
    {
        protected override int HeadArmorItemType => ModContent.ItemType<SlograHeadpiece>();
        protected override int BodyArmorItemType => ModContent.ItemType<SlograRibcage>();
        protected override int LegsArmorItemType => ModContent.ItemType<SlograLegs>();
        protected override int PuppetVisualWidth => 20;
        protected override int PuppetVisualHeight => 42;
        protected override bool AnnounceInvasion => false;
        public override bool UsesPuppetDifficultyScaling => false;
        protected override int MeleeWeaponItemType => -1;
        protected override int RangedWeaponItemType => -1;
        protected override int RangedDamage => 0;

        protected override void DoMeleeAttack()
        {
        }

        protected override void DoRangedAttack()
        {
        }

        protected enum TridentMove : byte
        {
            None,
            Lob,
            LeapRain,
            SoulVolley,
            SoulRain,
            Dive,
            Thrust,
            Reap
        }

        // Facing-space angles in radians. Zero points ahead, negative angles lift through the front.
        // SwingPreview samples this same pose, including every release, re-grip and harmless tail.
        protected readonly struct TridentPose
        {
            public readonly float Front;
            public readonly float Back;
            public readonly float Angle;
            public readonly float Grip;
            public readonly bool Held;
            public readonly bool Release;
            public readonly bool Live;
            public readonly int Tell;
            public readonly int End;
            public readonly float Step;
            public const float Width = 14f;

            public TridentPose(TridentMove move, int tick, float pitch, bool feint)
            {
                Front = 1.48f;
                Back = 1.55f;
                Grip = 68f;
                Angle = -1.25f;
                if (move == TridentMove.None)
                {
                    return;
                }

                if (move == TridentMove.Dive)
                {
                    Tell = 45;
                    End = 75;
                    float extend = MathHelper.SmoothStep(0f, 1f, tick / 45f);
                    float reach = MathHelper.SmoothStep(extend, 0f, (tick - 65) / 10f);
                    Front = MathHelper.Lerp(Front, 0.35f, reach);
                    Back = MathHelper.Lerp(Back, 2.7f, reach);
                    return;
                }

                if (move == TridentMove.Thrust || move == TridentMove.Reap)
                {
                    bool sweep = move == TridentMove.Reap;
                    Tell = sweep ? 46 : 36;
                    int strike = tick - Tell;
                    int drive = sweep ? 16 : 12;
                    End = Tell + drive + 52;
                    Held = tick < End - 12;
                    float ready = MathHelper.SmoothStep(0f, 1f, tick / (Tell - 10f));
                    float cock = sweep ? -1.96f : 1.93f;
                    float guard = pitch - 0.13f;
                    if (sweep)
                    {
                        // Wind the fork behind the raised wrist so the arc finishes at the floor.
                        guard = -3.12f;
                    }
                    Front = MathHelper.Lerp(Front, cock, ready);
                    Back = MathHelper.Lerp(Back, 0.28f, ready);
                    Angle = MathHelper.Lerp(Angle, guard, ready);
                    if (!sweep)
                    {
                        Grip = MathHelper.Lerp(Grip, 46f, ready);
                    }

                    // Finish a measured step before committing. An escaped target gets a readable let-down.
                    Step = MathHelper.SmoothStep(0f, 1f, (tick - Tell + 15) / 12f);
                    if (feint)
                    {
                        End = Tell + 30;
                        Held = strike < 18;
                        Front = MathHelper.SmoothStep(Front, 1.48f, strike / 18f);
                        Back = MathHelper.SmoothStep(Back, 1.55f, strike / 18f);
                        Angle = MathHelper.SmoothStep(Angle, -1.25f, strike / 18f);
                        return;
                    }

                    float speed = MathHelper.SmoothStep(0f, 1f, strike / (float)drive);
                    Live = strike >= 3 && strike <= drive - 2;
                    if (sweep)
                    {
                        Front = MathHelper.Lerp(Front, 0.48f, speed);
                        Angle = MathHelper.Lerp(Angle, 0.29f, speed);
                    }
                    else
                    {
                        Front = MathHelper.Lerp(Front, pitch, speed);
                        Angle = MathHelper.Lerp(Angle, pitch, speed);
                        Grip = MathHelper.Lerp(Grip, 84f, speed);
                    }

                    Back = MathHelper.Lerp(Back, 2.52f, speed);
                    float settle = MathHelper.SmoothStep(0f, 1f, (strike - drive) / 24f);
                    Front = MathHelper.Lerp(Front, 1.48f, settle);
                    Back = MathHelper.Lerp(Back, 1.55f, settle);
                    Angle = MathHelper.Lerp(Angle, -1.25f, settle);
                    Grip = MathHelper.Lerp(Grip, 68f, settle);
                    return;
                }

                Tell = move switch
                {
                    TridentMove.Lob => 30,
                    TridentMove.LeapRain => 15,
                    _ => 55
                };
                int repeats = move switch
                {
                    TridentMove.LeapRain => 5,
                    TridentMove.SoulRain => 4,
                    _ => 0
                };
                int interval = move == TridentMove.LeapRain ? 15 : 20;
                int last = Tell + repeats * interval;
                End = last + 12;
                int shot = Math.Clamp((tick - Tell + interval - 1) / interval, 0, repeats);
                int release = Tell + shot * interval;
                int start = shot == 0 ? 0 : release - interval;
                int elapsed = tick - start;
                Release = tick == release;
                Held = tick < release && (shot == 0 || elapsed >= 4);

                // A fresh cast raises in front of the face. Consecutive casts recoil from the
                // preceding release instead of snapping down to idle for one frame.
                float raised = -1.95f;
                int snap = 9;
                if (shot > 0)
                {
                    Front = pitch;
                    Back = 2.38f;
                    raised = -1.30f;
                    snap = interval == 15 ? 7 : 8;
                }
                else if (move == TridentMove.LeapRain)
                {
                    raised = -1.45f;
                    snap = 7;
                }

                int pull = release - start - snap;
                float lift = MathHelper.SmoothStep(0f, 1f, elapsed / (float)pull);
                float cast = MathHelper.SmoothStep(0f, 1f, (tick - release + snap) / (float)snap);
                float recovery = MathHelper.SmoothStep(0f, 1f, (tick - last) / 12f);
                Front = MathHelper.Lerp(Front, raised, lift);
                Front = MathHelper.Lerp(Front, pitch, cast);
                Front = MathHelper.Lerp(Front, 1.48f, recovery);
                Back = MathHelper.Lerp(Back, 0.32f, lift);
                Back = MathHelper.Lerp(Back, 2.38f, cast);
                Back = MathHelper.Lerp(Back, 1.55f, recovery);
                float drawBack = MathHelper.Clamp(pitch - 0.78f, -1.91f, -0.42f);
                Angle = MathHelper.Lerp(Angle, drawBack, lift);
                Angle = MathHelper.Lerp(Angle, pitch, cast);
            }

            public Vector2 HandOffset(int facing)
            {
                float x = -4f + 10f * MathF.Cos(Front) - 3f * MathF.Sin(Front);
                float y = -23f + 10f * MathF.Sin(Front) + 3f * MathF.Cos(Front);
                return new Vector2(x * facing, y);
            }

            public Vector2 TipOffset(int facing)
            {
                return new Vector2(facing * MathF.Cos(Angle), MathF.Sin(Angle)) * Grip;
            }
        }

        protected TridentPose pose;
        private bool posed;
        private TridentMove melee;
        private int meleeTick;
        private int meleeCooldown;
        private int lockedFacing;
        private float stepDistance;
        private float meleePitch;
        private bool escaped;
        private bool sweepNext;
        private float throwPitch;
        internal bool InTridentMelee => melee != TridentMove.None;
        protected override float? FreeFrontArmFacingAngle => posed ? pose.Front : null;
        protected override float? FreeBackArmFacingAngle => posed ? pose.Back : null;
        protected override float MeleeBladeWidth => TridentPose.Width;

        // Real Expert damage before defense. The captured soul keeps the SHM damage tier.
        protected override int MeleeDamage
        {
            get
            {
                int hit = melee == TridentMove.Reap ? 116 : 100;
                if (this is CapturedSlogra)
                {
                    hit = melee == TridentMove.Reap ? 220 : 196;
                }

                return EnemyDamage.Projectile(hit);
            }
        }

        protected override void ModifyFrontBladeCapsule(ref Vector2 origin, ref Vector2 tip)
        {
            origin = NPC.Bottom + pose.HandOffset(NPC.direction);
            origin.Y += NPC.gfxOffY;
            tip = origin + pose.TipOffset(NPC.direction);
        }

        protected void PoseTrident(TridentMove move, int tick, float pitch = 0f)
        {
            posed = true;
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (Math.Abs(pitch - throwPitch) > 0.06f || tick <= 1)
                {
                    throwPitch = pitch;
                    NPC.netUpdate = true;
                }
            }

            pose = new TridentPose(move, tick, throwPitch, false);
        }

        protected void RelaxArms()
        {
            posed = false;
            pose = default;
        }

        public override void OnStagger(NPC npc)
        {
            base.OnStagger(npc);
            StopMeleeHit();
            melee = TridentMove.None;
            meleeCooldown = 60;
            RelaxArms();
            DebugAttackLabel = null;
            NPC.netUpdate = true;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write((byte)melee);
            writer.Write((short)meleeTick);
            writer.Write((sbyte)lockedFacing);
            writer.Write(stepDistance);
            writer.Write(meleePitch);
            writer.Write(escaped);
            writer.Write(throwPitch);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            melee = (TridentMove)reader.ReadByte();
            meleeTick = reader.ReadInt16();
            lockedFacing = reader.ReadSByte();
            stepDistance = reader.ReadSingle();
            meleePitch = reader.ReadSingle();
            escaped = reader.ReadBoolean();
            throwPitch = reader.ReadSingle();
        }

        // Occupy a gap in the existing rotation, preserving the next throw or dive. One approach,
        // a fixed facing and a final range check let a player roll through or back out of the strike.
        protected bool TickTridentMelee(Player target, bool canStart)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (meleeCooldown > 0)
            {
                meleeCooldown--;
            }

            Vector2 gap = target.Center - (NPC.Bottom - new Vector2(0f, 21f));
            float distance = Math.Abs(gap.X);
            if (!InTridentMelee)
            {
                if (!authority || !canStart || meleeCooldown > 0 || NPC.velocity.Y != 0f)
                {
                    return false;
                }

                if (distance > 112f || Math.Abs(gap.Y) > 24f || !target.CanHit(NPC))
                {
                    return false;
                }

                bool sweep = distance <= 88f && sweepNext;
                melee = sweep ? TridentMove.Reap : TridentMove.Thrust;
                sweepNext = !sweep;
                meleeTick = 0;
                lockedFacing = gap.X >= 0f ? 1 : -1;
                float stop = sweep ? 56f : 68f;
                stepDistance = Math.Max(0f, distance - stop);
                meleePitch = MathHelper.Clamp(MathF.Atan2(gap.Y, Math.Max(40f, distance - stepDistance)), -0.36f, 0.36f);
                escaped = false;
                NPC.netUpdate = true;
            }

            bool reaping = melee == TridentMove.Reap;
            DebugAttackLabel = reaping ? "Cinder Reap" : "Forked Thrust";
            NPC.direction = lockedFacing;
            NPC.spriteDirection = lockedFacing;
            posed = true;
            pose = new TridentPose(melee, meleeTick, meleePitch, escaped);
            int strike = meleeTick - pose.Tell;
            if (authority && strike == 0)
            {
                float reach = reaping ? 72f : 86f;
                bool behind = gap.X * lockedFacing < -8f;
                escaped = behind || distance > reach || Math.Abs(gap.Y) > 28f || !target.CanHit(NPC);
                NPC.netUpdate = true;
            }

            NPC.velocity.X = 0f;
            if (strike >= -15 && strike < -3)
            {
                TridentPose next = new TridentPose(melee, meleeTick + 1, meleePitch, false);
                float stride = (next.Step - pose.Step) * stepDistance * lockedFacing;
                Vector2 ahead = NPC.position + new Vector2(stride, 0f);
                Vector2 feet = ahead + new Vector2(0f, NPC.height);
                if (!Collision.SolidCollision(ahead, NPC.width, NPC.height) && Collision.SolidCollision(feet, NPC.width, 8, true))
                {
                    NPC.velocity.X = stride;
                }
            }

            if (pose.Live)
            {
                if (strike == 3)
                {
                    TryMeleeHit(84f);
                    if (!Main.dedServ)
                    {
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item1, NPC.Center);
                    }
                }
                TickBladeHit(backLive: false);
            }
            else if (strike == (reaping ? 15 : 11))
            {
                StopMeleeHit();
            }

            if (!Main.dedServ && !escaped && strike >= -16 && strike <= 0)
            {
                Vector2 tip = NPC.Bottom + pose.HandOffset(lockedFacing) + pose.TipOffset(lockedFacing);
                float glow = 1f + strike / 16f;
                Lighting.AddLight(tip, 0.95f * glow, 0.48f * glow, 0.12f * glow);
            }

            meleeTick++;
            if (meleeTick >= pose.End)
            {
                melee = TridentMove.None;
                meleeCooldown = 95;
                DebugAttackLabel = null;
                RelaxArms();
                if (authority)
                {
                    NPC.netUpdate = true;
                }
            }
            return true;
        }

        protected override bool DrawSpecialHeldWeapon(ref PlayerDrawSet drawInfo)
        {
            if (!pose.Held)
            {
                return true;
            }

            string path = UsefulFunctions.RefactorableFilepath(typeof(EarthTrident));
            Texture2D trident = ModContent.Request<Texture2D>(path).Value;
            Vector2 palm = PuppetHandPosition + CompositeBodyBob - Main.screenPosition;
            float rotation = (pose.Angle + MathHelper.PiOver2) * NPC.direction;
            Vector2 grip = new Vector2(8f, pose.Grip);
            drawInfo.DrawDataCache.Add(new DrawData(trident, palm, null, _layerDrawColor,
                rotation, grip, 1f, SpriteEffects.None, 0));
            return true;
        }
    }

    [AutoloadBossHead]
    class Slogra : SlograPuppet
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Slogra));
        protected override int HeadArmorDyeItemType => gaibonDead ? ItemID.SolarDye : 0;
        protected override int BodyArmorDyeItemType => HeadArmorDyeItemType;
        protected override int LegsArmorDyeItemType => HeadArmorDyeItemType;

        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => !InTridentMelee;

        // Real Expert damage per hit, before defense.
        const int DamageContact = 90;
        const int DamageTrident = 80;
        const int DamageBurningSphere = 120;   // burning spheres are NPCs spawned after stat scaling: they get the scaled value directly

        public override void OnStagger(NPC npc)
        {
            base.OnStagger(npc);
            // A stagger breaks the dash or leap (windup included) and restarts the attack cooldown.
            if (moveTimer >= baseCooldown - 60)
            {
                moveTimer = 0;
                pickedTrajectory = Vector2.Zero;
            }
            RelaxArms();
            NPC.netUpdate = true;
        }

        public override bool PreAI()
        {
            if (!BossStagger.IsStaggered(NPC))
            {
                return true;
            }
            // Staggered: the AI holds while the poise system roots him.
            if (!Main.dedServ)
            {
                BossStagger.DazeDust(NPC, DustID.Demonite);
            }
            return false;
        }
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 16;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
        }
        public override void SetDefaults()
        {
            NPC.npcSlots = 5;
            NPC.width = 38;
            NPC.height = 32;
            NPC.aiStyle = -1;
            NPC.timeLeft = 22750;
            EnemyDamage.SetContact(NPC, DamageContact);
            NPC.defense = 20;
            NPC.boss = true;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = new Terraria.Audio.SoundStyle("tsorcRevamp/Sounds/NPCKilled/Gaibon_Roar");
            NPC.lifeMax = 4000;
            NPC.scale = 1.1f;
            NPC.knockBackResist = 0.4f;
            NPC.value = 130000;
            NPC.rarity = 9;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.Slogra.DespawnHandler"), Color.DarkGreen, DustID.Demonite);

        }


        NPCDespawnHandler despawnHandler;
        bool gaibonDead = false;
        int moveTimer = 0;
        bool dashAttack = false;
        Vector2 pickedTrajectory = Vector2.Zero;
        int baseCooldown = 240;
        int lineOfSightTimer = 0;
        public override void AI()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (authority)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
                if (!gaibonDead && !NPC.AnyNPCs(ModContent.NPCType<Gaibon>()))
                {
                    gaibonDead = true;
                    NPC.netUpdate = true;
                }
            }

            if (!NPC.HasValidTarget)
            {
                return;
            }

            if (gaibonDead)
            {
                NPC.defense = 0; //Speed things up a bit
                baseCooldown = 90;
            }

            RelaxArms();
            int delay = gaibonDead ? 90 : 120;
            int cycle = moveTimer % delay;
            bool opening = moveTimer < baseCooldown && (cycle == 0 || cycle >= 42);
            if (TickTridentMelee(Main.player[NPC.target], opening))
            {
                return;
            }

            moveTimer++;
            int sinceThrow = moveTimer % delay - 30;
            int flightTick = moveTimer - baseCooldown;
            DebugAttackLabel = null;
            if (flightTick < 0 && sinceThrow <= 12)
            {
                DebugAttackLabel = "Earth Trident";
                float pitch = -1.25f;
                if (authority)
                {
                    Player target = Main.player[NPC.target];
                    float speed = gaibonDead ? 12f : 8f;
                    Vector2 aim = UsefulFunctions.BallisticTrajectory(NPC.Center, target.Center, speed, 0.1f, true, true);
                    if (!gaibonDead)
                    {
                        aim += target.velocity / 1.5f;
                    }

                    if (aim.Y < 0f)
                    {
                        pitch = MathF.Atan2(aim.Y, Math.Abs(aim.X));
                    }
                }
                PoseTrident(TridentMove.Lob, sinceThrow + 30, pitch);
            }
            else if (flightTick >= 0 && dashAttack)
            {
                DebugAttackLabel = "Diving Impale";
                PoseTrident(TridentMove.Dive, flightTick);
            }
            else if (flightTick >= 0)
            {
                DebugAttackLabel = "Trident Rain";
                if (flightTick >= 60 && flightTick < 160)
                {
                    Vector2 aim = Main.player[NPC.target].Center - NPC.Center;
                    float pitch = MathF.Atan2(aim.Y, Math.Abs(aim.X));
                    if (authority && Math.Abs(aim.X) > 12f)
                    {
                        int facing = aim.X >= 0f ? 1 : -1;
                        if (facing != NPC.direction)
                        {
                            NPC.direction = facing;
                            NPC.netUpdate = true;
                        }
                    }
                    PoseTrident(TridentMove.LeapRain, flightTick - 60, pitch);
                }
            }

            // Reproduce the release and wake locally from the synchronized clock on every client.
            int launch = dashAttack ? 45 : 70;
            bool wake = flightTick > launch && (dashAttack || flightTick < 115);
            if (!Main.dedServ && (flightTick == launch || wake))
            {
                Vector2 backward = -NPC.velocity.SafeNormalize(Vector2.UnitY);
                int count = flightTick == launch ? 40 : 9;
                for (int i = 0; i < count; i++)
                {
                    Vector2 offset = Main.rand.NextVector2Circular(24f, 20f);
                    Vector2 position = NPC.Center + offset - NPC.velocity * (i / (float)count);
                    Dust fire = Dust.NewDustPerfect(position, DustID.InfernoFork, backward * 6f, 40, default, 1.4f);
                    fire.noGravity = true;
                }
            }

            bool dashSphere = dashAttack && flightTick >= 45 && flightTick < 160 && moveTimer % 10 == 0;
            bool leapSphere = !dashAttack && flightTick > 70 && flightTick < 160 && moveTimer % 15 == 7;
            if (gaibonDead && (dashSphere || leapSphere))
            {
                if (!Main.dedServ)
                {
                    var sound = new Terraria.Audio.SoundStyle("tsorcRevamp/Sounds/Custom/GaibonSpit2");
                    Terraria.Audio.SoundEngine.PlaySound(sound with { Volume = 0.4f }, NPC.Center);
                }

                if (authority)
                {
                    int spawned = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y, NPCID.BurningSphere);
                    if (spawned < Main.maxNPCs)
                    {
                        NPC sphere = Main.npc[spawned];
                        EnemyDamage.SetContact(sphere, DamageBurningSphere);
                        sphere.velocity += Main.player[NPC.target].velocity;
                        sphere.netUpdate = true;
                    }
                }
            }

            if (!Main.dedServ && moveTimer < baseCooldown + 70)
            {
                float radius = baseCooldown - moveTimer;
                if (radius < 0)
                {
                    radius = 0;
                }

                for (int j = 0; j < 10 * ((float)moveTimer / (float)baseCooldown); j++)
                {
                    Vector2 dir = Main.rand.NextVector2CircularEdge(40 + radius, 40 + radius);
                    Vector2 dustPos = NPC.Center + dir;
                    Vector2 dustVel = dir.RotatedBy(MathHelper.Pi);

                    if (moveTimer > baseCooldown)
                    {
                        dustVel = pickedTrajectory;
                    }

                    dustVel = dustVel.SafeNormalize(Vector2.UnitY);
                    dustVel *= 6;
                    Dust.NewDustPerfect(dustPos, DustID.InfernoFork, dustVel, 45, default, 1.1f).noGravity = true;
                }
            }

            // Clients advance only the pose clock. The server chooses movement, throw trajectories and warps.
            if (!authority)
            {
                return;
            }

            if (moveTimer % 30 == 0 || flightTick == 70 || flightTick == 45 || pose.Release)
            {
                NPC.netUpdate = true;
            }

            // Perform attacks
            if (moveTimer >= baseCooldown)
            {
                if (dashAttack)
                {
                    DashAttack();
                }
                else
                {
                    JumpAttack();
                }
            }

            //Do basic movement
            if (moveTimer < baseCooldown)
            {
                NPC.ai[3] = 0; //Never get bored
                tsorcRevampAIs.FighterAI(NPC, 4, 0.12f, 0.12f, true);
            }


            if (pose.Release && moveTimer < baseCooldown)
            {
                Vector2 hand = PuppetHandPosition;
                Player target = Main.player[NPC.target];
                int count = gaibonDead ? 9 : 1;
                float speed = gaibonDead ? 12f : 8f;
                for (int i = 0; i < count; i++)
                {
                    float offset = (i - count / 2) * 120f;
                    Vector2 aim = target.Center + new Vector2(offset, 0f);
                    Vector2 velocity = UsefulFunctions.BallisticTrajectory(hand, aim, speed, 0.1f, true, true);
                    if (velocity == Vector2.Zero || Math.Abs(velocity.X) >= -velocity.Y)
                    {
                        continue;
                    }

                    if (!gaibonDead)
                    {
                        velocity += target.velocity / 1.5f;
                    }

                    Projectile.NewProjectile(NPC.GetSource_FromAI(), hand, velocity,
                        ModContent.ProjectileType<EarthTrident>(), EnemyDamage.Projectile(DamageTrident), 0.5f, Main.myPlayer);
                }
            }

            //Check if it has line of sight, and if not increase the timer
            if (Collision.CanHitLine(Main.player[NPC.target].Center, 1, 1, NPC.Center, 1, 1))
            {
                lineOfSightTimer = 0;
            }
            else
            {
                lineOfSightTimer++;
            }

            //Jump occasionally if no line of sight
            if (moveTimer < baseCooldown && NPC.velocity.Y == 0 && lineOfSightTimer % 140 == 139)
            {
                NPC.velocity.Y -= 8f;
            }

            //If super far away from the player or no line of sight for too long, warp to them
            if (Vector2.Distance(NPC.Center, Main.player[NPC.target].Center) > 5000 || lineOfSightTimer > 300)
            {
                Vector2 warpPoint = Main.rand.NextVector2CircularEdge(500, 500);
                for (int i = 0; i < 100; i++)
                {
                    warpPoint = Main.rand.NextVector2CircularEdge(500, 500);
                    if (Collision.CanHitLine(Main.player[NPC.target].Center, 1, 1, Main.player[NPC.target].Center + warpPoint, 1, 1))
                    {
                        break;
                    }
                }

                NPC.Center = Main.player[NPC.target].Center + warpPoint;
                moveTimer = 0;
                NPC.netUpdate = true;
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(moveTimer);
            writer.Write(gaibonDead);
            writer.Write(dashAttack);
            writer.WriteVector2(pickedTrajectory);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            moveTimer = reader.ReadInt32();
            gaibonDead = reader.ReadBoolean();
            dashAttack = reader.ReadBoolean();
            pickedTrajectory = reader.ReadVector2();
        }

        void DashAttack()
        {
            Player target = Main.player[NPC.target];
            int elapsed = moveTimer - baseCooldown;
            if (elapsed < 45 && !target.CanHit(NPC))
            {
                if (elapsed == 0)
                {
                    tsorcRevampAIs.FighterAI(NPC, 7, 0.2f, 0.2f, true, canPounce: false);
                    moveTimer--;
                }
                return;
            }

            if (elapsed == 0)
            {
                NPC.velocity.Y = -22f;
            }

            if (elapsed <= 45)
            {
                pickedTrajectory = UsefulFunctions.Aim(NPC.Center, target.Center, 18);
                NPC.velocity.Y = Math.Min(0f, NPC.velocity.Y);
                NPC.velocity *= 0.9f;
                return;
            }

            Vector2 ahead = NPC.Center + pickedTrajectory * 4f;
            if (Collision.CanHitLine(NPC.Center, 2, 2, ahead, 2, 2))
            {
                NPC.velocity = pickedTrajectory;
            }
            else
            {
                pickedTrajectory = Vector2.Zero;
            }

            if (elapsed > 71 && pickedTrajectory == Vector2.Zero)
            {
                moveTimer = 0;
                dashAttack = false;
                NPC.netUpdate = true;
            }
        }

        void JumpAttack()
        {
            Player target = Main.player[NPC.target];
            int elapsed = moveTimer - baseCooldown;
            if (elapsed <= 70)
            {
                pickedTrajectory = UsefulFunctions.BallisticTrajectory(NPC.Center, target.Center, 12, 0.035f, false, false);
                pickedTrajectory.Y -= 12;
            }

            if (elapsed == 65)
            {
                NPC.velocity.Y = -5;
            }

            if (elapsed < 70)
            {
                NPC.velocity *= 0.9f;
            }
            else if (elapsed == 70)
            {
                NPC.velocity = pickedTrajectory;
                if (NPC.velocity == Vector2.Zero)
                {
                    NPC.velocity.X = 12 * NPC.direction;
                    NPC.velocity.Y = 12;
                }
            }
            else if (elapsed < 160)
            {
                if (pose.Release)
                {
                    Vector2 hand = PuppetHandPosition;
                    Vector2 velocity = UsefulFunctions.Aim(hand, target.Center, 7);
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), hand, velocity,
                        ModContent.ProjectileType<EarthTrident>(), EnemyDamage.Projectile(DamageTrident), 0.5f, Main.myPlayer);
                }
            }
            else
            {
                moveTimer = 0;
                dashAttack = true;
                NPC.netUpdate = true;
            }
        }

        public override void ModifyHitByItem(Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            if (gaibonDead)
            {
                modifiers.FinalDamage *= 1.5f;
            }
        }

        public override void ModifyHitByProjectile(Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            if (gaibonDead)
            {
                modifiers.FinalDamage *= 1.5f;
            }

            if (projectile.minion)
            {
                modifiers.Knockback *= 0;
            }
        }

        public override bool CheckActive()
        {
            return false;
        }
        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.GreaterHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBagByCondition(new SlograDropCondition(), ModContent.ItemType<SlograBag>()));
            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.ByCondition(new SlograDropCondition(), ModContent.ItemType<BloodbaneRing>()));
            notExpertCondition.OnSuccess(ItemDropRule.ByCondition(new SlograDropCondition(), ModContent.ItemType<DarkTridentItem>()));
            notExpertCondition.OnSuccess(ItemDropRule.ByCondition(new SlograDropCondition(), ModContent.ItemType<SunsetQuasar>()));
            npcLoot.Add(notExpertCondition);
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<LifegemItem>(), 1, 3, 6));
        }
        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life <= 0 && !Main.dedServ)
            {
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Slogra Gore 1").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Slogra Gore 2").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Slogra Gore 3").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Slogra Gore 2").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Slogra Gore 3").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Blood Splat").Type, 0.9f);
            }
        }
    }

    public class SlograDropCondition : IItemDropRuleCondition
    {
        public bool CanDrop(DropAttemptInfo info)
        {
            return !NPC.AnyNPCs(ModContent.NPCType<Gaibon>());
        }

        public bool CanShowItemDropInUI()
        {
            return false;
        }

        public string GetConditionDescription()
        {
            return LangUtils.GetTextValue("NPCs.Slogra.Condition");
        }
    }
}
