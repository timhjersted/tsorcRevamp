using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede
{
    public sealed class AncientCentipede : ModNPC, IStaggerable, IDebugAttackLabel
    {
        public enum Move : byte
        {
            Idle, Walk, Backstep, Run, Backrun, Turn, Leap, Emerging, Collapse, Stagger,
            Bite, Lunge, FrontClaw, MiddleClaw, RearClaw, Charge, Spikes, Breath
        }

        public const int Health = 250000;
        public const int EmergenceTicks = 240;
        public const int BoneRestTicks = 600;
        public const int BoneFadeTicks = 90;
        public const int BoneRattleTicks = 60;
        public const int ReassemblyTicks = 90;
        public const float FootDepth = 16f;
        public const float LeapGravity = 0.35f;
        public const float RunSpeed = 64f / 9f;
        public Move Action { get; private set; }
        public int Clock { get; private set; }
        public int Identity { get; private set; }
        public int Sequence { get; private set; }
        public int OwnerIndex { get; private set; } = -1;
        public int OwnerEncounter { get; private set; }
        public bool IsCollapsed => Action == Move.Collapse;
        public bool IsPressuring => pressureAttacks > 0 || surgeAttack;
        public int AttackTell => TellTicks(Action, surgeAttack);
        int pressureAttacks;
        int pressureWindow;
        int pressureCooldown = 420;
        int pressureSerial;
        int seenPressureSerial;
        bool surgeAttack;
        public bool IsCommitting => Action >= Move.Bite || Action == Move.Leap;
        public bool LandingActive => Action == Move.Leap && landingClock >= 0 && landingClock <= 10;
        public string DebugAttackLabel => DebugLabels.Humanize(Action.ToString()) + (IsPressuring ? " / Pressure" : "");
        readonly LichEncounterTelemetry telemetry = new();
        string navigationReason = "spawn";
        internal AncientCentipedeRig Rig;
        static int nextIdentity;
        readonly int[] cooldowns = new int[18];
        AttackBag<Move> bag;
        int facing = -1;
        int rest = 100;
        int blockedTicks;
        int previousVisualSequence = -1;
        int previousVisualClock = -1;
        int collapseSimulated;
        int landingClock = -1;
        int landingFoot;
        int seenLandingSequence = -1;
        bool rebuildAfterCollapse;
        bool bonesAlreadySettled;
        float stride;
        float lastHorizontal;
        Vector2 lockedAim;
        Vector2 launchVelocity;
        Vector2 turnAnchor;
        Vector2 hole;
        Vector2 corpseRoot;
        Vector2 leapTarget;
        Vector2 breathStart;
        Vector2 breathEnd;
        float chargeEndX;
        Vector2[] boneVelocities;
        Vector2[] settledBones;
        float[] settledAngles;
        AncientCentipedeRig reassemblyRig;
        float[][] collapseStart;
        bool initialized;
        bool surfacesSpawned;

        public override void SetStaticDefaults()
        {
            NPCID.Sets.MustAlwaysDraw[Type] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Poisoned] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
            // Use the existing head portrait; a Bestiary dummy does not run the assembled creature's pose AI.
            NPCID.Sets.NPCBestiaryDrawModifiers modifiers = new()
            {
                CustomTexturePath = UsefulFunctions.RefactorableFilepath(typeof(AncientCentipede)),
                Scale = 0.35f,
                PortraitScale = 0.5f
            };
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, modifiers);
        }

        public override void SetDefaults()
        {
            NPC.width = 96;
            NPC.height = 72;
            NPC.lifeMax = Health;
            NPC.damage = 0;
            NPC.defense = 72;
            NPC.value = 0f;
            NPC.aiStyle = -1;
            NPC.chaseable = false;
            NPC.npcSlots = 10f;
            NPC.knockBackResist = 0f;
            NPC.lavaImmune = true;
            NPC.netAlways = true;
            NPC.HitSound = SoundID.NPCHit2;
            NPC.DeathSound = SoundID.NPCDeath2;
            Rig = new AncientCentipedeRig(Mod);
            bag = new AttackBag<Move>(cards =>
            {
                cards.AddRange(new[] { Move.Bite, Move.Lunge, Move.FrontClaw, Move.MiddleClaw, Move.RearClaw, Move.Charge, Move.Spikes, Move.Breath, Move.Leap });
            });
        }

        public override void Unload()
        {
            AncientCentipedeRig.Unload();
            CentipedeEffects.Unload();
            nextIdentity = 0;
        }

        public override void ApplyDifficultyAndPlayerScaling(int numPlayers, float balance, float bossAdjustment)
        {
            // This is a companion with an explicit health budget, independent of the Lich's boss scaling.
            NPC.lifeMax = Health;
        }

        public void Bind(EarthFiendLich lich, Vector2 groundHole, int direction)
        {
            OwnerIndex = lich.NPC.whoAmI;
            OwnerEncounter = lich.EncounterSerial;
            hole = groundHole;
            facing = direction;
            Identity = ++nextIdentity;
            NPC.Bottom = groundHole - new Vector2(420f * -facing, 0f);
            Enter(Move.Emerging);
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)Action);
            writer.Write(Clock);
            writer.Write(Identity);
            writer.Write(Sequence);
            writer.Write(OwnerIndex);
            writer.Write(OwnerEncounter);
            writer.Write((sbyte)facing);
            writer.Write(rest);
            writer.Write(stride);
            writer.WriteVector2(lockedAim);
            writer.WriteVector2(launchVelocity);
            writer.WriteVector2(turnAnchor);
            writer.WriteVector2(hole);
            writer.WriteVector2(corpseRoot);
            writer.WriteVector2(leapTarget);
            writer.WriteVector2(breathStart);
            writer.WriteVector2(breathEnd);
            writer.Write(chargeEndX);
            writer.Write(pressureAttacks);
            writer.Write(pressureWindow);
            writer.Write(pressureCooldown);
            writer.Write(pressureSerial);
            writer.Write(surgeAttack);
            writer.Write(landingClock);
            writer.Write(landingFoot);
            writer.Write(rebuildAfterCollapse);
            writer.Write(bonesAlreadySettled);
            if (IsCollapsed)
            {
                foreach (float[] part in collapseStart)
                {
                    foreach (float value in part)
                    {
                        writer.Write(value);
                    }
                }
            }
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Move previous = Action;
            bool previousRebuild = rebuildAfterCollapse;
            bool previousSettled = bonesAlreadySettled;
            Action = (Move)reader.ReadByte();
            Clock = reader.ReadInt32();
            Identity = reader.ReadInt32();
            Sequence = reader.ReadInt32();
            OwnerIndex = reader.ReadInt32();
            OwnerEncounter = reader.ReadInt32();
            facing = reader.ReadSByte();
            rest = reader.ReadInt32();
            stride = reader.ReadSingle();
            lockedAim = reader.ReadVector2();
            launchVelocity = reader.ReadVector2();
            turnAnchor = reader.ReadVector2();
            hole = reader.ReadVector2();
            corpseRoot = reader.ReadVector2();
            leapTarget = reader.ReadVector2();
            breathStart = reader.ReadVector2();
            breathEnd = reader.ReadVector2();
            chargeEndX = reader.ReadSingle();
            pressureAttacks = reader.ReadInt32();
            pressureWindow = reader.ReadInt32();
            pressureCooldown = reader.ReadInt32();
            pressureSerial = reader.ReadInt32();
            surgeAttack = reader.ReadBoolean();
            landingClock = reader.ReadInt32();
            landingFoot = reader.ReadInt32();
            rebuildAfterCollapse = reader.ReadBoolean();
            bonesAlreadySettled = reader.ReadBoolean();
            if (IsCollapsed)
            {
                collapseStart = new float[Rig.Positions.Length][];
                for (int index = 0; index < collapseStart.Length; index++)
                {
                    collapseStart[index] = new[] { reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() };
                }
            }
            lastHorizontal = NPC.position.X;
            if (Action == Move.Collapse && (previous != Move.Collapse || previousRebuild != rebuildAfterCollapse || previousSettled != bonesAlreadySettled))
            {
                boneVelocities = null;
                settledBones = null;
                reassemblyRig = null;
            }
        }

        public static int TellTicks(Move move, bool accelerated = false)
        {
            int ticks = 0;
            switch (move)
            {
                case Move.Bite:
                case Move.Breath:
                    ticks = 60;
                    break;
                case Move.Lunge:
                    ticks = 48;
                    break;
                case Move.FrontClaw:
                case Move.MiddleClaw:
                case Move.RearClaw:
                    ticks = 42;
                    break;
                case Move.Charge:
                    ticks = 75;
                    break;
                case Move.Spikes:
                    return 90;
                case Move.Leap:
                    return 20;
            }
            if (accelerated && ticks > 0)
            {
                ticks = Math.Max(40, (int)MathF.Ceiling(ticks * 0.8f));
            }
            return ticks;
        }

        public static int StrikeTicks(Move move)
        {
            switch (move)
            {
                case Move.Bite:
                    return 10;
                case Move.Lunge:
                    return 18;
                case Move.FrontClaw:
                case Move.MiddleClaw:
                case Move.RearClaw:
                    return 12;
                case Move.Charge:
                    return 48;
                case Move.Spikes:
                    return 1;
                case Move.Breath:
                    return 120;
                default:
                    return 0;
            }
        }

        public EarthFiendLich Owner
        {
            get
            {
                if (OwnerIndex < 0 || OwnerIndex >= Main.maxNPCs)
                {
                    return null;
                }
                NPC parent = Main.npc[OwnerIndex];
                if (parent.active && parent.ModNPC is EarthFiendLich lich && lich.EncounterSerial == OwnerEncounter)
                {
                    return lich;
                }
                return null;
            }
        }

        void Enter(Move move)
        {
            surgeAttack = false;
            if ((move >= Move.Bite || move == Move.Leap) && pressureAttacks > 0)
            {
                surgeAttack = true;
                pressureAttacks--;
            }
            if (move == Move.Stagger || move == Move.Collapse)
            {
                pressureAttacks = 0;
                pressureWindow = 0;
            }
            Action = move;
            Clock = 0;
            Sequence++;
            landingClock = -1;
            if (move == Move.Turn)
            {
                turnAnchor = NPC.Bottom;
                NPC.velocity = Vector2.Zero;
            }
            if (move >= Move.Bite)
            {
                cooldowns[(int)move] = 300;
                if (move == Move.Charge || move == Move.Spikes || move == Move.Breath)
                {
                    cooldowns[(int)move] = 720;
                }
            }
            if (move == Move.Leap)
            {
                cooldowns[(int)move] = 600;
            }
            if (move == Move.Spikes && Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int index = 1; index <= 19; index += 2)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), SpinePoint(index), Vector2.Zero,
                        ModContent.ProjectileType<AncientCentipedeSpike>(), 100, 0f, Main.myPlayer, NPC.whoAmI, index, Identity);
                }
            }
            NPC.netUpdate = true;
        }

        public override void AI()
        {
            telemetry.Sample(NPC, Action.ToString(), Clock, $"rest={rest} blocked={blockedTicks} facing={facing} pressure={pressureAttacks}/{pressureWindow} fast={surgeAttack} owner={OwnerIndex} nav={navigationReason}");
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (!initialized)
            {
                initialized = true;
                lastHorizontal = NPC.position.X;
                if (authority && Identity == 0)
                {
                    Identity = ++nextIdentity;
                    NPC.netUpdate = true;
                }
            }
            EarthFiendLich owner = Owner;
            if (authority && !IsCollapsed && OwnerIndex >= 0
                && (owner == null || owner.EncounterEnding || owner.Action == EarthFiendLich.Move.Death))
            {
                Collapse();
            }
            if (IsCollapsed)
            {
                bool ownerAlive = owner != null && !owner.EncounterEnding && owner.Action != EarthFiendLich.Move.Death;
                if (authority && rebuildAfterCollapse && !ownerAlive)
                {
                    rebuildAfterCollapse = false;
                    if (settledBones != null)
                    {
                        Clock = 0;
                        Array.Copy(settledBones, Rig.Positions, settledBones.Length);
                        Array.Copy(settledAngles, Rig.Angles, settledAngles.Length);
                        collapseStart = CaptureBones();
                        bonesAlreadySettled = true;
                        collapseSimulated = BoneRestTicks;
                    }
                    NPC.netUpdate = true;
                }
                SimulateCollapse();
                Clock++;
                if (authority && rebuildAfterCollapse && ownerAlive && Clock >= BoneRestTicks + BoneRattleTicks + ReassemblyTicks)
                {
                    NPC.life = NPC.lifeMax;
                    NPC.dontTakeDamage = false;
                    NPC.noGravity = false;
                    NPC.noTileCollide = false;
                    boneVelocities = null;
                    settledBones = null;
                    reassemblyRig = null;
                    surfacesSpawned = false;
                    Array.Clear(cooldowns);
                    bag.Clear();
                    Enter(Move.Idle);
                    rest = 120;
                    PreparePose();
                }
                else if (authority && !rebuildAfterCollapse && Clock >= BoneRestTicks + BoneFadeTicks)
                {
                    NPC.active = false;
                    NPC.netUpdate = true;
                }
                return;
            }
            if (authority)
            {
                NPC.TargetClosest(false);
            }
            Player target = Main.player[NPC.target];
            if (authority && (!target.active || target.dead))
            {
                Collapse();
                return;
            }
            if (authority && Action != Move.Emerging)
            {
                pressureCooldown = Math.Max(0, pressureCooldown - 1);
                if (pressureWindow > 0)
                {
                    pressureWindow--;
                    if (pressureWindow == 0)
                    {
                        pressureAttacks = 0;
                        NPC.netUpdate = true;
                    }
                }
            }
            NPC.timeLeft = 750;
            NPC.noGravity = Action == Move.Emerging || Action == Move.Turn;
            NPC.noTileCollide = Action == Move.Emerging || Action == Move.Turn;
            NPC.dontTakeDamage = Action == Move.Emerging;
            NPC.spriteDirection = facing;
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            global.AttackTelegraphing = Action >= Move.Bite && Clock < AttackTell;
            global.AttackCommitted = Action >= Move.Bite && Clock >= AttackTell && Clock < AttackTell + StrikeTicks(Action);
            float distanceTravelled = Math.Abs(NPC.position.X - lastHorizontal);
            if (distanceTravelled < 40f)
            {
                float pixelsPerTick = 8f / 9f;
                if (Action == Move.Run || Action == Move.Backrun || Action == Move.Charge)
                {
                    pixelsPerTick = 16f / 9f;
                }
                stride += distanceTravelled / pixelsPerTick;
            }
            lastHorizontal = NPC.position.X;
            for (int index = 0; index < cooldowns.Length; index++)
            {
                cooldowns[index] = Math.Max(0, cooldowns[index] - 1);
            }
            PreparePose();
            if (authority && !surfacesSpawned && Action != Move.Emerging)
            {
                surfacesSpawned = true;
                // Each native bone is an incoming-hit surface; immunity forwarding prevents multi-segment damage spam.
                for (int part = 0; part < Rig.Positions.Length; part++)
                {
                    bool exists = false;
                    for (int index = 0; index < Main.maxNPCs; index++)
                    {
                        NPC candidate = Main.npc[index];
                        if (candidate.active && candidate.ModNPC is AncientCentipedeHurtbox
                            && (int)candidate.ai[0] == NPC.whoAmI && (int)candidate.ai[1] == part && (int)candidate.ai[2] == Identity)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (exists)
                    {
                        continue;
                    }
                    int slot = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y,
                        ModContent.NPCType<AncientCentipedeHurtbox>(), ai0: NPC.whoAmI, ai1: part, ai2: Identity);
                    if (slot < Main.maxNPCs)
                    {
                        Main.npc[slot].realLife = NPC.whoAmI;
                        Main.npc[slot].netUpdate = true;
                    }
                    else
                    {
                        surfacesSpawned = false;
                        break;
                    }
                }
            }
            if (Action == Move.Emerging)
            {
                NPC.velocity = Vector2.Zero;
                if (authority && Clock >= EmergenceTicks)
                {
                    Enter(Move.Idle);
                    rest = 120;
                }
            }
            else if (Action == Move.Turn)
            {
                float time = MathHelper.Clamp(Clock, 0, Rig.Data.Clips["turn_right"].Length);
                float travel = Rig.Travel("turn_right", time);
                NPC.Bottom = turnAnchor + new Vector2(travel * -facing, 0f);
                NPC.velocity = Vector2.Zero;
                if (authority && Clock >= Rig.Data.Clips["turn_right"].Length)
                {
                    facing *= -1;
                    Enter(Move.Idle);
                    rest = 45;
                }
            }
            else if (Action == Move.Leap)
            {
                NPC.noGravity = true;
                if (Clock < 20)
                {
                    NPC.velocity.X *= 0.8f;
                }
                else if (Clock == 20)
                {
                    NPC.velocity = launchVelocity;
                }
                else if (landingClock < 0)
                {
                    NPC.velocity.Y = Math.Min(14f, NPC.velocity.Y + LeapGravity);
                }
                if (authority && landingClock < 0 && Clock > 26 && NPC.collideY && NPC.oldVelocity.Y >= 0f)
                {
                    landingClock = 0;
                    NPC.velocity = Vector2.Zero;
                    PreparePose();
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), Foot(landingFoot), Vector2.Zero,
                        ModContent.ProjectileType<AncientCentipedeContact>(), 110, 0f, Main.myPlayer, NPC.whoAmI, Identity, Sequence);
                    NPC.netUpdate = true;
                }
                if (landingClock >= 0)
                {
                    NPC.velocity = Vector2.Zero;
                    landingClock++;
                    if (authority && landingClock >= 45)
                    {
                        Enter(Move.Idle);
                        rest = 45;
                    }
                }
            }
            else if (Action >= Move.Bite)
            {
                RunAttack(authority);
            }
            else if (Action == Move.Stagger)
            {
                NPC.velocity.X *= 0.8f;
                if (authority && Clock >= 65)
                {
                    Enter(Move.Idle);
                    rest = 40;
                }
            }
            else
            {
                Navigate(target, owner, authority);
            }
            if (authority && Main.GameUpdateCount % 30 == 0)
            {
                NPC.netUpdate = true;
            }
            PreparePose();
            Decorate();
            Clock++;
        }

        void Navigate(Player target, EarthFiendLich owner, bool authority)
        {
            if (!authority)
            {
                return;
            }
            rest = Math.Max(0, rest - 1);
            bool ownerBusy = owner != null && !owner.AllowsServantAttack;
            if (!ownerBusy && !IsPressuring && pressureCooldown == 0 && rest <= 65)
            {
                pressureAttacks = 2;
                pressureWindow = 420;
                pressureCooldown = 840;
                pressureSerial++;
                rest = Math.Min(rest, 18);
                NPC.netUpdate = true;
            }
            float walkingSpeed = 2.2f;
            float runningSpeed = RunSpeed;
            if (IsPressuring)
            {
                walkingSpeed *= 1.6f;
                runningSpeed *= 1.3f;
            }
            Vector2 mouth = Mouth;
            float horizontal = target.Center.X - mouth.X;
            bool inFront = horizontal * facing >= -40f;
            bool above = target.Bottom.Y < SpinePoint(10).Y - 24f;
            bool sight = Collision.CanHitLine(mouth, 1, 1, target.Center, 1, 1);
            if (rest == 0 && !ownerBusy && bag.TryDraw(move =>
            {
                if (cooldowns[(int)move] > 0)
                {
                    return false;
                }
                switch (move)
                {
                    case Move.Bite:
                        return inFront && Math.Abs(horizontal) < 190f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) < 120f;
                    case Move.Lunge:
                        return inFront && sight && Math.Abs(horizontal) >= 180f && Math.Abs(horizontal) <= 440f && Math.Abs(target.Center.Y - mouth.Y) < 260f && CanTraverse(facing * 600f);
                    case Move.FrontClaw:
                    case Move.MiddleClaw:
                    case Move.RearClaw:
                        int station = (int)move - (int)Move.FrontClaw;
                        return Vector2.Distance(target.Center, Foot(station)) < 180f;
                    case Move.Charge:
                        return inFront && !above && Math.Abs(horizontal) > 220f && Math.Abs(horizontal) < 700f && CanTraverse(facing * (Math.Abs(horizontal) + 160f));
                    case Move.Spikes:
                        return above && target.Center.X > NPC.Center.X - 560f && target.Center.X < NPC.Center.X + 560f;
                    case Move.Breath:
                        return inFront && sight && Vector2.Distance(target.Center, mouth) < 500f;
                    case Move.Leap:
                        return NPC.collideY && PlanLeap(target, out _, out _, out _);
                    default:
                        return false;
                }
            }, out Move selected, priority: move => move == Move.Charge ? 2 : 0))
            {
                lockedAim = (target.Center - mouth).SafeNormalize(new Vector2(facing, 0));
                float lungeSpeed = MathHelper.Clamp((Math.Abs(horizontal) + 100f) / 18f, 12f, 30f);
                launchVelocity = new Vector2(facing * lungeSpeed, 0f);
                if (selected == Move.Leap && !PlanLeap(target, out leapTarget, out landingFoot, out launchVelocity))
                {
                    rest = 30;
                    return;
                }
                chargeEndX = target.Center.X + facing * 140f;
                Vector2 predicted = target.Center + target.velocity * 12f;
                breathStart = predicted + new Vector2(0f, 90f);
                breathEnd = predicted - new Vector2(0f, 220f);
                if (Main.rand.NextBool())
                {
                    (breathStart, breathEnd) = (breathEnd, breathStart);
                }
                Enter(selected);
                NPC.velocity.X = 0f;
                return;
            }
            float desired = 0f;
            Move movement = Move.Idle;
            if (!inFront && Math.Abs(target.Center.X - NPC.Center.X) > 420f && rest == 0)
            {
                // The approved curling turn occupies a broad ground lane. Backpedal if terrain cannot support it.
                if (CanTraverse(-facing * 850f) && !Collision.SolidCollision(NPC.Bottom + new Vector2(-600f, -380f), 1200, 300))
                {
                    Enter(Move.Turn);
                    return;
                }
                movement = Move.Backstep;
                desired = -facing * walkingSpeed;
                if (Math.Abs(horizontal) > 900f)
                {
                    movement = Move.Backrun;
                    desired = -facing * runningSpeed;
                }
            }
            else if (Math.Abs(horizontal) > 220f)
            {
                movement = Move.Walk;
                desired = facing * walkingSpeed;
                if (Math.Abs(horizontal) > 600f)
                {
                    movement = Move.Run;
                    desired = facing * runningSpeed;
                }
                if (!inFront)
                {
                    movement = Move.Backstep;
                    desired = -facing * walkingSpeed;
                }
            }
            if (rest > 65)
            {
                desired = 0f;
                movement = Move.Idle;
            }
            // Hold locomotion long enough to read; moving mouth offsets must not flip the gait every frame.
            if (Action != movement && Clock >= 24)
            {
                Enter(movement);
            }
            if (Action != movement)
            {
                desired = NPC.velocity.X;
            }
            navigationReason = "pursue " + movement;
            NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, desired, 0.13f);
            int leadingPart = 0;
            if (desired * facing < 0f)
            {
                leadingPart = 24;
            }
            Rectangle leading = Surface(leadingPart);
            Vector2 predictedLeading = leading.TopLeft() + new Vector2(NPC.velocity.X, 0f);
            if (Math.Abs(desired) > 0.5f && Collision.SolidCollision(predictedLeading, leading.Width, leading.Height))
            {
                NPC.velocity.X = 0f;
                navigationReason = "leading bone blocked " + leadingPart;
            }
            if (NPC.collideX || (Math.Abs(desired) > 1f && Math.Abs(NPC.velocity.X) < 0.2f))
            {
                blockedTicks++;
            }
            else
            {
                blockedTicks = Math.Max(0, blockedTicks - 1);
            }
            // The root collider steps small ledges; six foot IK probes settle the long body across uneven floors.
            if (NPC.velocity.Y >= 0f)
            {
                Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
            }
            if ((blockedTicks > 24 || !CanTraverse(Math.Sign(desired) * 160f)) && NPC.collideY && rest == 0 && desired * facing > 0.5f)
            {
                if (PlanLeap(target, out leapTarget, out landingFoot, out launchVelocity))
                {
                    blockedTicks = 0;
                    Enter(Move.Leap);
                }
                else
                {
                    NPC.velocity.X *= 0.6f;
                }
            }
        }

        bool PlanLeap(Player target, out Vector2 landing, out int station, out Vector2 velocity)
        {
            landing = Vector2.Zero;
            station = 0;
            velocity = Vector2.Zero;
            Vector2 predicted = target.Bottom + new Vector2(target.velocity.X * 18f, 0f);
            for (int index = 0; index < 3; index++)
            {
                int footIndex = Rig.Data.Limbs[index * 2].Upper + 2;
                float offset = (Rig.Data.Clips["idle"].Poses[0][footIndex][0] - 50f) * -facing;
                float horizontal = predicted.X - offset;
                float travel = (horizontal - NPC.Bottom.X) * facing;
                if (travel < 100f || travel > 650f || !TryFloor(new Vector2(horizontal, predicted.Y - 128f), 480f, out Vector2 floor))
                {
                    continue;
                }
                foreach (int duration in new[] { 42, 50, 58 })
                {
                    float horizontalSpeed = (floor.X - NPC.Bottom.X) / duration;
                    float verticalSpeed = (floor.Y - NPC.Bottom.Y - LeapGravity * duration * (duration - 1f) / 2f) / duration;
                    if (horizontalSpeed * facing < 2f || horizontalSpeed * facing > 13f || verticalSpeed < -13f || verticalSpeed > -5f)
                    {
                        continue;
                    }
                    bool clear = true;
                    for (int tick = 4; tick < duration; tick += 4)
                    {
                        Vector2 point = NPC.Bottom + new Vector2(horizontalSpeed * tick, verticalSpeed * tick + LeapGravity * tick * (tick - 1f) / 2f);
                        foreach (float bodyOffset in new[] { -300f, 0f, 300f })
                        {
                            Vector2 body = point + new Vector2(bodyOffset - 40f, -280f);
                            if (Collision.SolidCollision(body, 80, 250))
                            {
                                clear = false;
                                break;
                            }
                        }
                        if (!clear)
                        {
                            break;
                        }
                    }
                    if (clear)
                    {
                        landing = floor;
                        station = index;
                        velocity = new Vector2(horizontalSpeed, verticalSpeed);
                        return true;
                    }
                }
            }
            return false;
        }

        bool CanTraverse(float travel)
        {
            for (float progress = 0f; progress <= 1f; progress += 0.125f)
            {
                Vector2 sample = NPC.Bottom + new Vector2(travel * progress, -64f);
                if (!TryFloor(sample, 192f, out Vector2 floor) || Math.Abs(floor.Y - NPC.Bottom.Y) > 96f
                    || Collision.SolidCollision(floor - new Vector2(36f, 180f), 72, 150))
                {
                    return false;
                }
            }
            return true;
        }

        internal static bool TryFloor(Vector2 start, float depth, out Vector2 ground)
        {
            int tileX = (int)(start.X / 16f);
            int first = Math.Max(1, (int)(start.Y / 16f));
            int last = Math.Min(Main.maxTilesY - 2, (int)((start.Y + depth) / 16f));
            if (tileX < 2 || tileX >= Main.maxTilesX - 2)
            {
                ground = start;
                return false;
            }
            for (int tileY = first; tileY <= last; tileY++)
            {
                // Probe nearby columns at the same height before looking deeper into a lava gap.
                for (int distance = 0; distance <= 3; distance++)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int column = tileX + side * distance;
                        if (column < 1 || column >= Main.maxTilesX - 1)
                        {
                            continue;
                        }
                        Tile tile = Framing.GetTileSafely(column, tileY);
                        if (tile.HasUnactuatedTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                        {
                            float height = tileY * 16f;
                            if (tile.IsHalfBlock)
                            {
                                height += 8f;
                            }
                            float horizontal = start.X;
                            if (distance > 0)
                            {
                                horizontal = column * 16f + 8f;
                            }
                            ground = new Vector2(horizontal, height);
                            return true;
                        }
                    }
                }
            }
            ground = start;
            return false;
        }

        void RunAttack(bool authority)
        {
            int tell = AttackTell;
            int strike = StrikeTicks(Action);
            int recovery = 44;
            if (Action == Move.Charge)
            {
                recovery = 64;
            }
            else if (Action == Move.Lunge || Action == Move.Breath || Action == Move.Spikes)
            {
                recovery = 60;
            }
            if (surgeAttack)
            {
                recovery = Math.Max(22, (recovery + 1) / 2);
            }
            NPC.velocity.X *= 0.8f;
            if (Clock >= tell && Clock < tell + strike)
            {
                if (Action == Move.Lunge)
                {
                    NPC.velocity.X = launchVelocity.X;
                }
                else if (Action == Move.Charge)
                {
                    float speed = 17f;
                    if (surgeAttack)
                    {
                        speed *= 1.2f;
                    }
                    NPC.velocity.X = facing * speed;
                    if (authority && ((Mouth.X - chargeEndX) * facing >= 0f || NPC.collideX || !CanTraverse(facing * 64f)))
                    {
                        Clock = tell + strike;
                        NPC.velocity.X *= 0.35f;
                        NPC.netUpdate = true;
                    }
                }
                else if (Action == Move.Breath && CanTraverse(facing * 96f))
                {
                    float speed = 4.5f;
                    if (surgeAttack)
                    {
                        speed *= 1.2f;
                    }
                    NPC.velocity.X = facing * speed;
                }
            }
            if (authority && Clock == tell && Action != Move.Spikes && Action != Move.Breath)
            {
                int projectile = Projectile.NewProjectile(NPC.GetSource_FromAI(), Mouth, Vector2.Zero,
                    ModContent.ProjectileType<AncientCentipedeContact>(), 110, 0f, Main.myPlayer, NPC.whoAmI, Identity, Sequence);
                if (Action == Move.Charge)
                {
                    tsorcGlobalProjectile.SetDefenseTraits(projectile, AttackDefenseTraits.BypassesActiveShield);
                }
            }
            if (authority && Action == Move.Breath && Clock >= tell && Clock < tell + strike && (Clock - tell) % 3 == 0)
            {
                Vector2 aimPoint = Vector2.Lerp(breathStart, breathEnd, (Clock - tell) / (float)strike);
                Vector2 toAim = aimPoint - Mouth;
                toAim.X = facing * Math.Max(30f, toAim.X * facing);
                Vector2 axis = toAim.SafeNormalize(new Vector2(facing, 0));
                for (int index = 0; index < 5; index++)
                {
                    float spread = MathHelper.ToRadians((index - 2) * 14f) + Main.rand.NextFloat(-0.025f, 0.025f);
                    Vector2 velocity = axis.RotatedBy(spread) * DemonBreath.Speed;
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), Mouth, velocity,
                        ModContent.ProjectileType<CentipedeBlightBreath>(), 85, 0f, Main.myPlayer, NPC.whoAmI, Identity);
                }
            }
            if (authority && Clock >= tell + strike + recovery)
            {
                int pause = 80;
                if (surgeAttack)
                {
                    pause = 12;
                    if (pressureAttacks == 0)
                    {
                        pause = 120;
                    }
                }
                Enter(Move.Idle);
                rest = pause;
            }
        }

        internal void PreparePose()
        {
            if (IsCollapsed && boneVelocities != null)
            {
                return;
            }
            string clip = "idle";
            float time = 0f;
            if (Action == Move.Walk || Action == Move.Backstep || (Action == Move.Breath && Clock >= AttackTell))
            {
                clip = "walk_forward";
                if (NPC.velocity.X * facing < 0f)
                {
                    clip = "walk_backward";
                }
                time = stride;
            }
            else if (Action == Move.Run || Action == Move.Backrun || (Action == Move.Charge && Clock >= AttackTell))
            {
                clip = "run_forward";
                if (Action == Move.Backrun)
                {
                    clip = "run_backward";
                }
                time = stride;
            }
            else if (Action == Move.Turn)
            {
                clip = "turn_right";
                time = Clock;
            }
            else if (Action == Move.Leap)
            {
                if (landingClock < 0)
                {
                    clip = "leap";
                    time = Math.Min(Clock, 72);
                }
            }
            else if (Action == Move.Emerging)
            {
                clip = "emerge";
                time = Clock;
            }
            Rig.Evaluate(clip, time);
            if (Action == Move.Emerging)
            {
                Rig.PoseEmergence(Clock);
            }
            if (Action != Move.Emerging && Action != Move.Turn && Action != Move.Collapse
                && (Action != Move.Leap || Clock < 20 || landingClock >= 0))
            {
                ConformToGround(Rig);
            }
            if (Action >= Move.Bite || Action == Move.Leap)
            {
                int poseClock = Clock;
                if (Action == Move.Leap && landingClock >= 0)
                {
                    poseClock = Math.Max(0, 20 - landingClock);
                }
                int returnTicks = 32;
                if (surgeAttack && (Action == Move.Bite || Action >= Move.FrontClaw && Action <= Move.RearClaw))
                {
                    returnTicks = 22;
                }
                else if (surgeAttack && (Action == Move.Lunge || Action == Move.Breath || Action == Move.Spikes))
                {
                    returnTicks = 30;
                }
                Rig.PoseAttack(Action, poseClock, AttackTell, returnTicks);
            }
        }

        void ConformToGround(AncientCentipedeRig posed)
        {
            Vector2[] original = new Vector2[20];
            Vector2[] wanted = new Vector2[20];
            Vector2[] nodes = new Vector2[20];
            for (int index = 0; index < original.Length; index++)
            {
                original[index] = posed.Positions[index + 1];
                wanted[index] = original[index];
                float horizontal = NPC.Bottom.X + original[index].X * -facing;
                if (index == 0)
                {
                    horizontal += facing * 96f;
                }
                if (TryFloor(new Vector2(horizontal, NPC.Bottom.Y - 192f), 576f, out Vector2 floor))
                {
                    wanted[index].Y += floor.Y - NPC.Bottom.Y;
                }
                // Lower the short rear-leg supports 40px along the last seven links, preserving their reach on steps.
                wanted[index].Y += MathHelper.SmoothStep(0f, 40f, MathHelper.Clamp((index - 12f) / 7f, 0f, 1f));
            }
            nodes[10] = wanted[10];
            for (int index = 9; index >= 0; index--)
            {
                nodes[index] = nodes[index + 1] + (wanted[index] - nodes[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
            }
            for (int index = 11; index < nodes.Length; index++)
            {
                nodes[index] = nodes[index - 1] + (wanted[index] - nodes[index - 1]).SafeNormalize(Vector2.UnitX) * 42f;
            }
            // Keep the rear pelvis low enough for its short legs; solve between the middle support and tail floor.
            Vector2 middle = nodes[10];
            Vector2 tailGoal = wanted[^1];
            float chainReach = (nodes.Length - 11) * 42f - 0.1f;
            float tailHeight = MathHelper.Clamp(tailGoal.Y - middle.Y, -chainReach + 1f, chainReach - 1f);
            float tailHorizontal = MathF.Sqrt(Math.Max(0f, chainReach * chainReach - tailHeight * tailHeight));
            tailGoal.X = MathHelper.Clamp(tailGoal.X, middle.X - tailHorizontal, middle.X + tailHorizontal);
            tailGoal.Y = middle.Y + tailHeight;
            for (int iteration = 0; iteration < 12; iteration++)
            {
                nodes[^1] = tailGoal;
                for (int index = nodes.Length - 2; index >= 10; index--)
                {
                    nodes[index] = nodes[index + 1] + (nodes[index] - nodes[index + 1]).SafeNormalize(-Vector2.UnitX) * 42f;
                }
                nodes[10] = middle;
                for (int index = 11; index < nodes.Length; index++)
                {
                    nodes[index] = nodes[index - 1] + (nodes[index] - nodes[index - 1]).SafeNormalize(Vector2.UnitX) * 42f;
                }
            }
            float originalHeadAngle = posed.Angles[1];
            float originalTailAngle = posed.Angles[20];
            for (int index = 0; index < nodes.Length; index++)
            {
                posed.Positions[index + 1] = nodes[index];
                Vector2 tangent = nodes[^1] - nodes[^2];
                if (index < nodes.Length - 1)
                {
                    tangent = nodes[index + 1] - nodes[index];
                }
                posed.Angles[index + 1] = MathHelper.ToDegrees(MathF.Atan2(tangent.Y, Math.Abs(tangent.X)));
            }
            posed.Positions[0] += nodes[0] - original[0];
            posed.Angles[0] += posed.Angles[1] - originalHeadAngle;
            float tailTurn = MathHelper.ToRadians(posed.Angles[20] - originalTailAngle);
            for (int index = 21; index < 25; index++)
            {
                posed.Positions[index] = nodes[^1] + (posed.Positions[index] - original[^1]).RotatedBy(tailTurn);
                posed.Angles[index] += MathHelper.ToDegrees(tailTurn);
            }
            foreach (AncientCentipedeRig.Limb limb in posed.Data.Limbs)
            {
                int footIndex = limb.Upper + 2;
                AncientCentipedeRig.Part part = posed.Data.Parts[footIndex];
                float bottom = 0f;
                foreach (float[] vertex in part.Hull)
                {
                    bottom = Math.Max(bottom, vertex[1] - part.Pivot[1]);
                }
                Vector2 ankle = posed.Positions[footIndex];
                float lift = Math.Max(0f, -ankle.Y - bottom);
                Vector2 hip = posed.Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
                float upperLength = new Vector2(limb.UpperVector[0], limb.UpperVector[1]).Length();
                float lowerLength = new Vector2(limb.LowerVector[0], limb.LowerVector[1]).Length();
                float reach = upperLength + lowerLength - 0.2f;
                bool supported = false;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    float horizontal = NPC.Bottom.X + ankle.X * -facing;
                    if (!TryFloor(new Vector2(horizontal, NPC.Bottom.Y - 192f), 576f, out Vector2 floor))
                    {
                        break;
                    }
                    supported = true;
                    ankle.X = (floor.X - NPC.Bottom.X) * -facing;
                    ankle.Y = floor.Y - NPC.Bottom.Y - bottom + FootDepth - lift;
                    float vertical = ankle.Y - hip.Y;
                    float permitted = MathF.Sqrt(Math.Max(0f, reach * reach - vertical * vertical));
                    float horizontalReach = ankle.X - hip.X;
                    if (Math.Abs(horizontalReach) <= permitted)
                    {
                        break;
                    }
                    ankle.X = hip.X + Math.Sign(horizontalReach) * permitted;
                }
                if (supported)
                {
                    posed.SetLimb(limb, ankle);
                }
            }
        }

        internal Vector2 WorldPoint(int part, Vector2 offset)
        {
            Vector2 point = Rig.Point(part, offset);
            if (facing > 0)
            {
                point.X *= -1f;
            }
            return NPC.Bottom + point;
        }

        public Vector2 Mouth => WorldPoint(0, new Vector2(-108, 38));
        public Vector2 SpinePoint(int part) => WorldPoint(Math.Clamp(part, 1, 20), new Vector2(12, -38));
        Vector2 Foot(int station) => WorldPoint(Rig.Data.Limbs[station * 2].Upper + 2, new Vector2(-50, 20));

        public Rectangle Surface(int part)
        {
            AncientCentipedeRig.Part metadata = Rig.Data.Parts[part];
            Vector2 pivot = new(metadata.Pivot[0], metadata.Pivot[1]);
            Vector2 minimum = new(float.MaxValue);
            Vector2 maximum = new(float.MinValue);
            foreach (float[] vertex in metadata.Hull)
            {
                Vector2 corner = new(vertex[0], vertex[1]);
                Vector2 point = WorldPoint(part, corner - pivot);
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
            return new Rectangle((int)MathF.Floor(minimum.X), (int)MathF.Floor(minimum.Y),
                Math.Max(4, (int)MathF.Ceiling(maximum.X - minimum.X)), Math.Max(4, (int)MathF.Ceiling(maximum.Y - minimum.Y)));
        }

        internal Vector2 ContactPoint()
        {
            if (Action == Move.Leap)
            {
                return Foot(landingFoot);
            }
            if (Action >= Move.FrontClaw && Action <= Move.RearClaw)
            {
                return Foot((int)Action - (int)Move.FrontClaw);
            }
            return Mouth;
        }

        public void Collapse()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || IsCollapsed)
            {
                return;
            }
            PreparePose();
            corpseRoot = NPC.Bottom;
            foreach (AncientCentipedeRig.Limb limb in Rig.Data.Limbs)
            {
                Rig.Positions[limb.Upper + 2].Y -= FootDepth;
            }
            collapseStart = CaptureBones();
            EarthFiendLich owner = Owner;
            if (NPC.life <= 0 || owner != null && owner.Action == EarthFiendLich.Move.Death)
            {
                // Scripted collapse bypasses the normal death hooks. Register once here; the tracker syncs server credit.
                Main.BestiaryTracker.Kills.RegisterKill(NPC);
            }
            rebuildAfterCollapse = owner != null && !owner.EncounterEnding && owner.Action != EarthFiendLich.Move.Death;
            bonesAlreadySettled = false;
            boneVelocities = null;
            settledBones = null;
            reassemblyRig = null;
            Enter(Move.Collapse);
            NPC.life = 1;
            NPC.dontTakeDamage = true;
            NPC.velocity = Vector2.Zero;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            // Freeze the current anatomical arrangement; deterministic per-bone impulses replay on clients.
            InitializeBones();
        }

        float[][] CaptureBones()
        {
            float[][] snapshot = new float[Rig.Positions.Length][];
            for (int index = 0; index < snapshot.Length; index++)
            {
                snapshot[index] = new[] { Rig.Positions[index].X, Rig.Positions[index].Y, Rig.Angles[index], (float)Rig.Projections[index] };
            }
            return snapshot;
        }

        void InitializeBones()
        {
            if (boneVelocities != null)
            {
                return;
            }
            if (collapseStart != null)
            {
                for (int index = 0; index < collapseStart.Length; index++)
                {
                    float[] part = collapseStart[index];
                    Rig.Positions[index] = new Vector2(part[0], part[1]);
                    Rig.Angles[index] = part[2];
                    Rig.Projections[index] = (int)part[3];
                }
            }
            boneVelocities = new Vector2[Rig.Positions.Length];
            for (int index = 0; index < boneVelocities.Length; index++)
            {
                uint hash = unchecked((uint)(Identity * 7919 + index * 104729));
                hash ^= hash >> 13;
                float horizontal = (hash % 101) / 100f * 5f - 2.5f;
                float vertical = -1.5f - ((hash >> 8) % 71) / 20f;
                boneVelocities[index] = new Vector2(horizontal, vertical);
            }
            collapseSimulated = 0;
            if (bonesAlreadySettled)
            {
                Array.Clear(boneVelocities);
                collapseSimulated = BoneRestTicks;
            }
        }

        void SimulateCollapse()
        {
            NPC.velocity = Vector2.Zero;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.dontTakeDamage = true;
            InitializeBones();
            // Late joiners replay the deterministic fall to the synced corpse age, without replaying particles.
            int through = Math.Min(Clock + 1, BoneRestTicks);
            while (collapseSimulated < through)
            {
                for (int index = 0; index < boneVelocities.Length; index++)
                {
                    Vector2 local = Rig.Positions[index];
                    Vector2 world = corpseRoot + new Vector2(local.X * -facing, local.Y);
                    Vector2 velocity = boneVelocities[index];
                    velocity.Y = Math.Min(velocity.Y + 0.3f, 12f);
                    AncientCentipedeRig.Part part = Rig.Data.Parts[index];
                    Vector2 pivot = new(part.Pivot[0], part.Pivot[1]);
                    Vector2 minimum = new(float.MaxValue);
                    Vector2 maximum = new(float.MinValue);
                    foreach (float[] vertex in part.Hull)
                    {
                        Vector2 corner = new(vertex[0], vertex[1]);
                        Vector2 rotated = (corner - pivot).RotatedBy(MathHelper.ToRadians(Rig.Angles[index]));
                        rotated.X *= Rig.Projections[index] * -facing;
                        minimum = Vector2.Min(minimum, rotated);
                        maximum = Vector2.Max(maximum, rotated);
                    }
                    int width = Math.Max(2, (int)MathF.Ceiling(maximum.X - minimum.X));
                    int height = Math.Max(2, (int)MathF.Ceiling(maximum.Y - minimum.Y));
                    Vector2 allowed = Collision.TileCollision(world + minimum, velocity, width, height);
                    if (Math.Abs(allowed.Y - velocity.Y) > 0.01f)
                    {
                        velocity.Y = 0f;
                        velocity.X *= 0.72f;
                    }
                    if (Math.Abs(allowed.X - velocity.X) > 0.01f)
                    {
                        velocity.X *= -0.2f;
                    }
                    Rig.Positions[index] += new Vector2(allowed.X * -facing, allowed.Y);
                    if (Math.Abs(velocity.Y) > 0.1f)
                    {
                        Rig.Angles[index] += velocity.X * 0.9f;
                    }
                    boneVelocities[index] = velocity;
                }
                collapseSimulated++;
            }
            if (rebuildAfterCollapse && Clock >= BoneRestTicks)
            {
                if (settledBones == null)
                {
                    settledBones = (Vector2[])Rig.Positions.Clone();
                    settledAngles = (float[])Rig.Angles.Clone();
                    reassemblyRig = new AncientCentipedeRig(Mod);
                    reassemblyRig.Evaluate("idle", 0f);
                    ConformToGround(reassemblyRig);
                }
                float amount = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((Clock - BoneRestTicks - BoneRattleTicks) / (float)ReassemblyTicks, 0f, 1f));
                for (int index = 0; index < Rig.Positions.Length; index++)
                {
                    if (Clock < BoneRestTicks + BoneRattleTicks)
                    {
                        uint noise = unchecked((uint)(Identity * 7919 + index * 104729 + Clock / 3 * 65537));
                        float shake = ((int)(noise % 3) - 1) * 2f;
                        Rig.Positions[index] = settledBones[index] + new Vector2(shake, 0f);
                    }
                    else
                    {
                        Rig.Positions[index] = Vector2.Lerp(settledBones[index], reassemblyRig.Positions[index], amount);
                        float rotation = MathHelper.WrapAngle(MathHelper.ToRadians(reassemblyRig.Angles[index] - settledAngles[index]));
                        Rig.Angles[index] = settledAngles[index] + MathHelper.ToDegrees(rotation) * amount;
                        if (amount >= 0.5f)
                        {
                            Rig.Projections[index] = reassemblyRig.Projections[index];
                        }
                        if (!Main.dedServ && index % 6 == 0)
                        {
                            Vector2 position = corpseRoot + new Vector2(Rig.Positions[index].X * -facing, Rig.Positions[index].Y);
                            CentipedeEffects.Trail(position, new Vector2(0f, -0.6f), DustID.Bone, 2);
                        }
                    }
                }
                if (!Main.dedServ && Clock < BoneRestTicks + BoneRattleTicks && Clock % 12 == 0)
                {
                    SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.65f, Pitch = 0.2f }, NPC.Center);
                }
            }
            if (!Main.dedServ && Clock == 1)
            {
                foreach (Vector2 point in Rig.Positions)
                {
                    CentipedeEffects.Burst(corpseRoot + new Vector2(point.X * -facing, point.Y), DustID.Bone, 0.45f);
                }
                SoundEngine.PlaySound(SoundID.NPCDeath2 with { Volume = 1.1f }, NPC.Center);
            }
        }

        void Decorate()
        {
            if (Main.dedServ)
            {
                return;
            }
            if (seenPressureSerial != pressureSerial)
            {
                seenPressureSerial = pressureSerial;
                CentipedeEffects.Burst(Mouth, DustID.ShadowbeamStaff);
                SoundEngine.PlaySound(SoundID.Item15 with { Pitch = -0.35f }, Mouth);
            }
            if (previousVisualSequence != Sequence)
            {
                previousVisualSequence = Sequence;
                previousVisualClock = -1;
            }
            int tell = AttackTell;
            bool release = previousVisualClock < tell && Clock >= tell;
            if (Action == Move.Emerging)
            {
                float progress = Clock / (float)EmergenceTicks;
                CentipedeEffects.Trail(hole + new Vector2(Main.rand.NextFloat(-90, 90), -4), new Vector2(0, -2.5f), DustID.Dirt, 3);
                if (Clock % 24 == 0)
                {
                    CentipedeEffects.Burst(hole, DustID.Dirt, 0.85f);
                    SoundEngine.PlaySound(SoundID.DD2_ExplosiveTrapExplode with { Volume = 0.28f, Pitch = -0.6f }, hole);
                }
                if (Vector2.Distance(Main.LocalPlayer.Center, hole) < 1800f)
                {
                    UsefulFunctions.ScreenShake(hole, 2f + 3f * MathF.Sin(progress * MathHelper.Pi), 2, 5f, 1800f, "AncientCentipedeEmergence");
                }
            }
            if (Action >= Move.Bite && Clock < tell)
            {
                Vector2 source = ContactPoint();
                int dust = DustID.Bone;
                if (Action == Move.Charge)
                {
                    dust = DustID.RedTorch;
                }
                else if (Action == Move.Breath)
                {
                    dust = DustID.Wraith;
                    DemonElement.SpawnBreathAccent(DemonTier.Defiled, Mouth, 4, 4, new Vector2(0, -1f), 1.1f);
                }
                CentipedeEffects.Trail(source, new Vector2(0, -0.8f), dust, 2);
                Lighting.AddLight(source, new Vector3(0.25f, 0.13f, 0.2f));
            }
            if (release && Action >= Move.Bite)
            {
                CentipedeEffects.Burst(ContactPoint(), DustID.Bone);
                SoundEngine.PlaySound(SoundID.Item15 with { Pitch = -0.45f }, ContactPoint());
            }
            if ((Action == Move.Charge || Action == Move.Lunge || Action == Move.Run || Action == Move.Backrun) && Math.Abs(NPC.velocity.X) > 3f)
            {
                CentipedeEffects.Trail(NPC.Bottom, new Vector2(-NPC.velocity.X * 0.15f, -1), DustID.Dirt, 3);
            }
            if (Action == Move.Leap && Clock == 20)
            {
                CentipedeEffects.Burst(NPC.Bottom, DustID.Dirt);
            }
            if (Action == Move.Leap && landingClock >= 0 && seenLandingSequence != Sequence)
            {
                seenLandingSequence = Sequence;
                for (int station = 0; station < 3; station++)
                {
                    CentipedeEffects.Burst(Foot(station) - new Vector2(0f, 24f), DustID.Dirt, 1.4f);
                }
                UsefulFunctions.ScreenShake(Foot(landingFoot), 12f, 30, 6f, 1800f, "AncientCentipedeLanding");
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 1f, Pitch = -0.5f }, Foot(landingFoot));
            }
            if (Action >= Move.Bite && previousVisualClock < tell + StrikeTicks(Action) && Clock >= tell + StrikeTicks(Action))
            {
                CentipedeEffects.Burst(ContactPoint(), DustID.Dirt, 0.65f);
            }
            previousVisualClock = Clock;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPosition, Color drawColor)
        {
            float alpha = 1f;
            if (IsCollapsed && !rebuildAfterCollapse)
            {
                alpha = MathHelper.Clamp((BoneRestTicks + BoneFadeTicks - Clock) / (float)BoneFadeTicks, 0f, 1f);
            }
            float red = 0f;
            if (Action == Move.Charge && Clock < AttackTell + StrikeTicks(Action))
            {
                red = MathHelper.Clamp(Clock / 45f, 0f, 1f) * (0.8f + 0.2f * MathF.Sin(Clock * 0.2f));
            }
            float clip = float.MaxValue;
            if (Action == Move.Emerging)
            {
                clip = hole.Y + 4f;
            }
            Rig.Draw(spriteBatch, NPC.Bottom, facing, drawColor, red, alpha, clip);
            return false;
        }

        public override bool CheckDead()
        {
            Collapse();
            NPC.life = 1;
            return false;
        }

        public void OnStagger(NPC npc)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient && !IsCollapsed && Action != Move.Emerging && Action != Move.Turn)
            {
                Enter(Move.Stagger);
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => false;
        public override bool? CanBeHitByProjectile(Projectile projectile) => false;
        public override bool? CanBeHitByItem(Player player, Item item) => false;
        public override bool CheckActive() => false;
        public override bool? DrawHealthBar(byte position, ref float scale, ref Vector2 center)
        {
            if (IsCollapsed || Action == Move.Emerging)
            {
                return false;
            }
            center = NPC.Bottom - new Vector2(0, 110);
            return null;
        }

#if DEBUG
        public string DebugStart(string name)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return "Use the server world command.";
            }
            if (name.Equals("pressure", StringComparison.OrdinalIgnoreCase))
            {
                pressureCooldown = 0;
                NPC.netUpdate = true;
                return "Pressure queued for the next clear attack turn.";
            }
            if (name.Equals("status", StringComparison.OrdinalIgnoreCase))
            {
                return NPC.whoAmI + ": " + DebugAttackLabel + "; HP " + NPC.life + "/" + NPC.lifeMax;
            }
            if (IsCollapsed || Action == Move.Emerging || !Enum.TryParse(name, true, out Move move) || move == Move.Collapse || move == Move.Emerging)
            {
                return "Moves: " + string.Join(", ", Enum.GetNames<Move>());
            }
            Player target = Main.player[NPC.target];
            lockedAim = (target.Center - Mouth).SafeNormalize(new Vector2(facing, 0));
            launchVelocity = new Vector2(facing * 20f, 0f);
            chargeEndX = target.Center.X + facing * 140f;
            breathStart = target.Center + new Vector2(0f, 90f);
            breathEnd = target.Center - new Vector2(0f, 220f);
            if (move == Move.Leap)
            {
                if (!PlanLeap(target, out leapTarget, out landingFoot, out launchVelocity))
                {
                    return "No clear forward landing for any foot pair.";
                }
            }
            Enter(move);
            rest = 300;
            return "Started " + move + ".";
        }
#endif
    }

#if DEBUG
    public sealed class AncientCentipedeCommand : ModCommand
    {
        public override CommandType Type => CommandType.World;
        public override string Command => "centipede";
        public override string Usage => "/centipede list | spawn | summon | <npcIndex> <move>|status";
        public override string Description => "Test Ancient Centipede or trigger the nearest Lich's half-health summon.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (args.Length == 1 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                caller.Reply("Centipede moves: " + string.Join(", ", Enum.GetNames<AncientCentipede.Move>()));
                return;
            }
            if (args.Length == 1 && args[0].Equals("spawn", StringComparison.OrdinalIgnoreCase))
            {
                Vector2 ground = caller.Player.Bottom + new Vector2(600, -100);
                if (!AncientCentipede.TryFloor(ground, 800f, out ground))
                {
                    caller.Reply("No ground found beside the player.");
                    return;
                }
                int slot = NPC.NewNPC(caller.Player.GetSource_Misc("CentipedeDebug"), (int)ground.X, (int)ground.Y, ModContent.NPCType<AncientCentipede>());
                if (slot < Main.maxNPCs)
                {
                    Main.npc[slot].Bottom = ground;
                    Main.npc[slot].netUpdate = true;
                    caller.Reply("Ancient Centipede " + slot + " (standalone test).");
                }
                return;
            }
            if (args.Length == 1 && args[0].Equals("summon", StringComparison.OrdinalIgnoreCase))
            {
                NPC closest = null;
                for (int index = 0; index < Main.maxNPCs; index++)
                {
                    NPC candidate = Main.npc[index];
                    if (candidate.active && candidate.ModNPC is EarthFiendLich
                        && (closest == null || Vector2.DistanceSquared(candidate.Center, caller.Player.Center) < Vector2.DistanceSquared(closest.Center, caller.Player.Center)))
                    {
                        closest = candidate;
                    }
                }
                if (closest != null)
                {
                    closest.life = Math.Min(closest.life, closest.lifeMax / 2);
                    closest.netUpdate = true;
                    caller.Reply("Lich at half health; summon begins at the next clear Neutral boundary.");
                }
                else
                {
                    caller.Reply("Spawn the new Lich first with /lichmove spawn new.");
                }
                return;
            }
            if (args.Length == 2 && int.TryParse(args[0], out int npcIndex) && npcIndex >= 0 && npcIndex < Main.maxNPCs
                && Main.npc[npcIndex].active && Main.npc[npcIndex].ModNPC is AncientCentipede centipede)
            {
                caller.Reply(centipede.DebugStart(args[1]));
                return;
            }
            caller.Reply(Usage);
        }
    }
#endif

    // Incoming damage only. Terraria's realLife path credits all these bones to the one health pool.
    public sealed class AncientCentipedeHurtbox : ModNPC
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(AncientCentipede)) + "_Body";
        public AncientCentipede Owner
        {
            get
            {
                int slot = (int)NPC.ai[0];
                if (slot >= 0 && slot < Main.maxNPCs && Main.npc[slot].active
                    && Main.npc[slot].ModNPC is AncientCentipede owner && owner.Identity == (int)NPC.ai[2])
                {
                    return owner;
                }
                return null;
            }
        }

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.width = 80;
            NPC.height = 80;
            NPC.lifeMax = AncientCentipede.Health;
            NPC.damage = 0;
            NPC.defense = 72;
            NPC.aiStyle = -1;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.lavaImmune = true;
            NPC.dontCountMe = true;
            NPC.chaseable = true;
            NPC.npcSlots = 0f;
            NPC.netAlways = true;
        }

        public override void AI()
        {
            AncientCentipede owner = Owner;
            if (owner == null || owner.IsCollapsed)
            {
                NPC.dontTakeDamage = true;
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.active = false;
                    NPC.netUpdate = true;
                }
                return;
            }
            Rectangle bounds = owner.Surface((int)NPC.ai[1]);
            NPC.position = bounds.TopLeft();
            NPC.width = bounds.Width;
            NPC.height = bounds.Height;
            NPC.velocity = Vector2.Zero;
            NPC.realLife = owner.NPC.whoAmI;
            NPC.lifeMax = owner.NPC.lifeMax;
            NPC.life = Math.Max(1, owner.NPC.life);
            NPC.defense = owner.NPC.defense;
            NPC.dontTakeDamage = owner.NPC.dontTakeDamage;
            NPC.HitSound = owner.NPC.HitSound;
            NPC.timeLeft = 750;
            for (int index = 0; index < NPC.buffType.Length; index++)
            {
                if (NPC.buffType[index] > 0 && NPC.buffTime[index] > 0)
                {
                    owner.NPC.AddBuff(NPC.buffType[index], NPC.buffTime[index]);
                    NPC.buffType[index] = 0;
                    NPC.buffTime[index] = 0;
                }
            }
            Array.Copy(owner.NPC.buffImmune, NPC.buffImmune, NPC.buffImmune.Length);
        }

        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            AncientCentipede owner = Owner;
            if (owner == null || owner.IsCollapsed || owner.NPC.dontTakeDamage)
            {
                return false;
            }
            int root = owner.NPC.whoAmI;
            if ((projectile.usesLocalNPCImmunity && projectile.localNPCImmunity[root] != 0)
                || (projectile.usesIDStaticNPCImmunity && Projectile.perIDStaticNPCImmunity[projectile.type][root] > Main.GameUpdateCount)
                || (!projectile.usesLocalNPCImmunity && !projectile.usesIDStaticNPCImmunity
                    && projectile.owner >= 0 && projectile.owner < Main.maxPlayers && owner.NPC.immune[projectile.owner] > 0))
            {
                return false;
            }
            return null;
        }

        public override bool? CanBeHitByItem(Player player, Item item)
        {
            AncientCentipede owner = Owner;
            if (owner == null || owner.IsCollapsed || owner.NPC.dontTakeDamage || owner.NPC.immune[player.whoAmI] > 0)
            {
                return false;
            }
            return null;
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            AncientCentipede owner = Owner;
            if (owner == null)
            {
                return;
            }
            int root = owner.NPC.whoAmI;
            if (projectile.usesLocalNPCImmunity)
            {
                projectile.localNPCImmunity[root] = projectile.localNPCImmunity[NPC.whoAmI];
            }
            if (projectile.usesIDStaticNPCImmunity)
            {
                Projectile.perIDStaticNPCImmunity[projectile.type][root] = Projectile.perIDStaticNPCImmunity[projectile.type][NPC.whoAmI];
            }
            if (projectile.owner >= 0 && projectile.owner < Main.maxPlayers)
            {
                owner.NPC.immune[projectile.owner] = Math.Max(owner.NPC.immune[projectile.owner], NPC.immune[projectile.owner]);
            }
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            AncientCentipede owner = Owner;
            if (owner != null)
            {
                owner.NPC.immune[player.whoAmI] = Math.Max(owner.NPC.immune[player.whoAmI], NPC.immune[player.whoAmI]);
            }
        }

        public override bool CheckDead()
        {
            NPC.life = 1;
            return false;
        }

        public override bool CheckActive() => false;
        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => false;
        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPosition, Color drawColor) => false;
        public override bool? DrawHealthBar(byte position, ref float scale, ref Vector2 center) => false;
    }

    // Short-lived animated damage carrier. Every hit follows the same rig point the renderer uses.
    public sealed class AncientCentipedeContact : ModProjectile
    {
        public const float ContactWidth = 40f;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(AncientCentipede)) + "_Body";
        Vector2 previous;
        bool initialized;
        AncientCentipede Owner => CentipedeEffects.Resolve((int)Projectile.ai[0], (int)Projectile.ai[1]);

        public override void SetDefaults()
        {
            Projectile.width = 24;
            Projectile.height = 24;
            Projectile.hostile = true;
            Projectile.hide = true;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 70;
        }

        public override bool ShouldUpdatePosition() => false;

        public override void AI()
        {
            AncientCentipede owner = Owner;
            bool ended = owner == null;
            if (owner != null)
            {
                ended = owner.Clock >= owner.AttackTell + AncientCentipede.StrikeTicks(owner.Action);
                if (owner.Action == AncientCentipede.Move.Leap)
                {
                    ended = !owner.LandingActive;
                }
            }
            if (owner == null || owner.IsCollapsed || owner.Sequence != (int)Projectile.ai[2]
                || ended)
            {
                Projectile.Kill();
                return;
            }
            if (!initialized)
            {
                initialized = true;
                previous = owner.ContactPoint();
            }
            else
            {
                previous = Projectile.Center;
            }
            Projectile.Center = owner.ContactPoint();
            if (!Main.dedServ)
            {
                int dust = DustID.Bone;
                if (owner.Action == AncientCentipede.Move.Charge)
                {
                    dust = DustID.RedTorch;
                }
                Vector2 delta = Projectile.Center - previous;
                int steps = Math.Max(1, (int)MathF.Ceiling(delta.Length() / 6f));
                for (int index = 0; index < steps; index++)
                {
                    CentipedeEffects.Trail(Vector2.Lerp(previous, Projectile.Center, index / (float)steps), delta * 0.05f, dust, 1);
                }
            }
        }

        public override bool? CanDamage()
        {
            AncientCentipede owner = Owner;
            if (owner != null && owner.Action == AncientCentipede.Move.Leap)
            {
                return !owner.IsCollapsed && owner.Sequence == (int)Projectile.ai[2] && owner.LandingActive;
            }
            return owner != null && !owner.IsCollapsed && owner.Sequence == (int)Projectile.ai[2]
                && owner.Clock >= owner.AttackTell
                && owner.Clock < owner.AttackTell + AncientCentipede.StrikeTicks(owner.Action);
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (Owner != null && Owner.Action == AncientCentipede.Move.Leap)
            {
                Vector2 nearest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
                return Vector2.DistanceSquared(nearest, Projectile.Center) <= 45f * 45f
                    && Collision.CanHitLine(Projectile.Center - new Vector2(0f, 20f), 1, 1, targetHitbox.Center.ToVector2(), 1, 1);
            }
            float collision = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), previous, Projectile.Center, ContactWidth, ref collision);
        }

        public override void OnKill(int timeLeft)
        {
            CentipedeEffects.Burst(Projectile.Center, DustID.Bone, 0.5f);
        }

        public override bool PreDraw(ref Color lightColor) => false;
    }

    public sealed class AncientCentipedeSpike : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(AncientCentipedeSpike));
        bool released;
        bool initialized;
        int age;
        public override void SetDefaults()
        {
            Projectile.width = 14;
            Projectile.height = 48;
            Projectile.hostile = true;
            Projectile.tileCollide = false;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 250;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(released);
            writer.Write(age);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            released = reader.ReadBoolean();
            age = reader.ReadInt32();
        }

        public override bool ShouldUpdatePosition() => released;

        public override void AI()
        {
            AncientCentipede owner = CentipedeEffects.Resolve((int)Projectile.ai[0], (int)Projectile.ai[2]);
            if (owner == null || owner.IsCollapsed)
            {
                Projectile.Kill();
                return;
            }
            age++;
            if (!released)
            {
                if (owner.Action != AncientCentipede.Move.Spikes)
                {
                    Projectile.Kill();
                    return;
                }
                Projectile.Center = owner.SpinePoint((int)Projectile.ai[1]) - new Vector2(0, 12f * MathHelper.Clamp(owner.Clock / 90f, 0f, 1f));
                if (!Main.dedServ)
                {
                    CentipedeEffects.Trail(Projectile.Bottom, new Vector2(0, -0.5f), DustID.ShadowbeamStaff, 2);
                }
                if (Main.netMode != NetmodeID.MultiplayerClient && owner.Clock >= 90)
                {
                    released = true;
                    Projectile.velocity = new Vector2(0, -14f);
                    Projectile.tileCollide = true;
                    Projectile.netUpdate = true;
                }
            }
            else
            {
                Projectile.rotation = 0f;
                if (!initialized)
                {
                    initialized = true;
                    CentipedeEffects.Burst(Projectile.Center, DustID.Bone);
                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item17 with { Volume = 0.45f }, Projectile.Center);
                    }
                }
                CentipedeEffects.Trail(Projectile.Center, -Projectile.velocity * 0.08f, DustID.Bone, 3);
            }
        }

        public override bool? CanDamage() => released && CentipedeEffects.Resolve((int)Projectile.ai[0], (int)Projectile.ai[2]) != null;

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            float growth = 1f;
            if (!released)
            {
                AncientCentipede owner = CentipedeEffects.Resolve((int)Projectile.ai[0], (int)Projectile.ai[2]);
                if (owner != null)
                {
                    growth = MathHelper.Clamp(owner.Clock / 90f, 0f, 1f);
                }
            }
            int height = Math.Max(2, (int)(texture.Height * growth / 2f) * 2);
            Rectangle source = new(0, 0, texture.Width, height);
            Vector2 position = Projectile.Bottom;
            position.X = MathF.Round(position.X / 2f) * 2f;
            position.Y = MathF.Round(position.Y / 2f) * 2f;
            Main.EntitySpriteDraw(texture, position - Main.screenPosition, source, lightColor, 0f, new Vector2(texture.Width / 2f, height), 1f, SpriteEffects.None);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            CentipedeEffects.Burst(Projectile.Center, DustID.Bone);
        }
    }

    // Preserve Defiled's real exposure accounting and flame renderer, while binding every puff to this encounter.
    public sealed class CentipedeBlightBreath : BlightBreath
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(BlightBreath));
        public override bool PreAI()
        {
            AncientCentipede owner = CentipedeEffects.Resolve((int)Projectile.ai[0], (int)Projectile.ai[1]);
            if (owner == null || owner.IsCollapsed)
            {
                Projectile.Kill();
                return false;
            }
            return true;
        }
    }

    internal static class CentipedeEffects
    {
        static Texture2D light;

        internal static AncientCentipede Resolve(int slot, int identity)
        {
            if (slot >= 0 && slot < Main.maxNPCs && Main.npc[slot].active
                && Main.npc[slot].ModNPC is AncientCentipede owner && owner.Identity == identity)
            {
                return owner;
            }
            return null;
        }

        internal static void Unload()
        {
            light?.Dispose();
            light = null;
        }

        internal static void Trail(Vector2 point, Vector2 velocity, int bodyType, int count)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int index = 0; index < count; index++)
            {
                Dust body = Dust.NewDustPerfect(point + Main.rand.NextVector2Circular(8, 5), bodyType,
                    velocity + Main.rand.NextVector2Circular(0.7f, 0.7f), 45, default, Main.rand.NextFloat(0.95f, 1.3f));
                body.noGravity = true;
            }
            Dust spark = Dust.NewDustPerfect(point, DustID.AncientLight, velocity * 1.5f + Main.rand.NextVector2Circular(1, 1), 20, new Color(195, 160, 125), 0.7f);
            spark.noGravity = true;
            Dust haze = Dust.NewDustPerfect(point + Main.rand.NextVector2Circular(12, 8), DustID.Smoke, velocity * 0.4f, 150, new Color(90, 65, 62), 0.65f);
            haze.fadeIn = 1.4f;
            haze.noGravity = true;
        }

        internal static void Burst(Vector2 point, int bodyType, float strength = 1f)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int index = 0; index < (int)(28 * strength); index++)
            {
                Dust body = Dust.NewDustPerfect(point, bodyType, Main.rand.NextVector2Circular(5, 4), 45, default, Main.rand.NextFloat(1.05f, 1.4f));
                body.noGravity = true;
            }
            for (int index = 0; index < (int)(16 * strength); index++)
            {
                Dust spark = Dust.NewDustPerfect(point, DustID.AncientLight, Main.rand.NextVector2Circular(7, 6), 15, new Color(205, 165, 135), 0.8f);
                spark.noGravity = true;
            }
            for (int index = 0; index < (int)(10 * strength); index++)
            {
                Dust haze = Dust.NewDustPerfect(point, DustID.Smoke, Main.rand.NextVector2Circular(2, 2), 145, new Color(90, 65, 62), 0.65f);
                haze.fadeIn = 1.4f;
                haze.noGravity = true;
            }
        }

        internal static void SummonMotes(Vector2 point, float power)
        {
            if (Main.dedServ)
            {
                return;
            }
            float radius = 110f * Math.Max(0.25f, power);
            for (int index = 0; index < 4; index++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius * 0.6f);
                Vector2 velocity = -offset * 0.035f + new Vector2(0, -0.5f);
                Dust body = Dust.NewDustPerfect(point + offset, DustID.ShadowbeamStaff, velocity, 40, default, Main.rand.NextFloat(1f, 1.35f));
                body.noGravity = true;
            }
            Dust spark = Dust.NewDustPerfect(point + Main.rand.NextVector2Circular(radius, radius), DustID.PurpleTorch, new Vector2(0, -2f), 10, default, 0.8f);
            spark.noGravity = true;
            Dust haze = Dust.NewDustPerfect(point + Main.rand.NextVector2Circular(radius * 0.65f, radius * 0.5f), DustID.Smoke, new Vector2(0, -0.3f), 150, new Color(95, 35, 145), 0.65f);
            haze.fadeIn = 1.4f;
            haze.noGravity = true;
            Lighting.AddLight(point, new Vector3(0.85f, 0.12f, 1.2f) * power);
        }

        internal static void DrawSummon(SpriteBatch batch, Vector2 point, int clock, float strength)
        {
            if (light == null)
            {
                const int size = 128;
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float radius = Vector2.Distance(new Vector2(x, y), new Vector2(size / 2f)) / (size / 2f);
                        float fade = MathF.Pow(Math.Max(0f, 1f - radius), 3f);
                        pixels[y * size + x] = new Color(fade, fade, fade, 0f);
                    }
                }
                light = new Texture2D(Main.instance.GraphicsDevice, size, size);
                light.SetData(pixels);
            }
            Vector2 origin = light.Size() / 2f;
            float pulse = 1f + MathF.Sin(clock * 0.05f) * 0.08f;
            Vector2 position = point - Main.screenPosition;
            batch.Draw(light, position, null, new Color(105, 12, 185, 0) * strength, 0f, origin, new Vector2(4f, 5.5f) * pulse, SpriteEffects.None, 0f);
            batch.Draw(light, position, null, new Color(180, 65, 255, 0) * strength, 0f, origin, new Vector2(1.6f, 4.5f) * pulse, SpriteEffects.None, 0f);
            batch.Draw(light, position, null, new Color(230, 165, 255, 0) * strength, 0f, origin, new Vector2(0.55f, 3.5f), SpriteEffects.None, 0f);
            // Distinct orbiting wisps give the light motion without deforming any sprite or introducing depth.
            for (int index = 0; index < 7; index++)
            {
                float phase = clock * 0.035f + index * MathHelper.TwoPi / 7f;
                Vector2 offset = new Vector2(MathF.Cos(phase) * 80f, MathF.Sin(phase) * 44f);
                batch.Draw(light, position + offset, null, new Color(145, 35, 235, 0) * (strength * 0.65f), 0f, origin, new Vector2(0.75f, 1.3f), SpriteEffects.None, 0f);
            }
        }
    }
}
