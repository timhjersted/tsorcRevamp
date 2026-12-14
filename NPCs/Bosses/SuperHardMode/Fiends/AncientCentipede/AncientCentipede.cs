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
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede
{
    public sealed class AncientCentipede : ModNPC, IStaggerable, IDebugAttackLabel
    {
        // Real Expert damage per hit, before defense; spawns pass these through ExpertDamage.Projectile.
        // The body itself never hurts (NPC.damage = 0): every hit is one of these attack hitboxes.
        public const int DamageStrike = 220;      // bite / lunge / claws / charge
        public const int DamageRearSlam = 300;
        public const int DamageTailWhip = 240;
        public const int DamageTurnSmash = 280;   // rear-up turn smash
        public const int DamageLeapLanding = 220;
        public const int DamageSpike = 180;
        public const int DamageBreath = 120;

        public enum Move : byte
        {
            Idle, Walk, Backstep, Run, Backrun, Turn, Leap, Emerging, Collapse, Stagger,
            Bite, Lunge, FrontClaw, MiddleClaw, RearClaw, Charge, Spikes, Breath, RearSlam, TailWhip
        }

        sealed class AfterimageSnapshot
        {
            public Vector2 Root;
            public int Facing;
            public Vector2[] Positions;
            public float[] Angles;
            public int[] Projections;
            public Color Tint;
            public int Age;
            public int MaxAge;
        }

        public const int Health = 100000;
        public const int EmergenceTicks = 240;
        public const int BoneRestTicks = 600;
        public const int BoneFadeTicks = 90;
        public const int BoneRattleTicks = 60;
        public const int ReassemblyTicks = 90;
        public const float FootDepth = 32f;
        public const float GroundSinkOffset = 16f;
        public const float RequiredHeadroom = 112f;
        private const float CeilingSpineClearance = 36f;
        private const float MinCrouchSpineHeight = 56f;
        public const float LeapGravity = 0.35f;
        // Turn smash live window (turn_right clip time): the low head sweep, the upward flick and the plunge.
        public const float TurnSmashLiveStart = 24f;
        public const float TurnSmashLiveEnd = 90f;
        public const float LeapLeadFactor = 0.9f;   // fraction of the player's projected run the leap aims ahead
        public const float LeapMaxLead = 520f;
        public const float RunSpeed = 64f / 9f;
        public const float TurnPlaybackSpeed = 160f / 130f;
        public Move Action { get; private set; }
        public int Clock { get; private set; }
        public int Identity { get; private set; }
        public int Sequence { get; private set; }
        public int OwnerIndex { get; private set; } = -1;
        public int OwnerEncounter { get; private set; }
        public bool IsCollapsed => Action == Move.Collapse;
        public bool IsPressuring => pressureAttacks > 0 || surgeAttack;
        public bool IsTurnSmashing => Action == Move.Turn && turnSmash;
        public float TurnClipTime => MathHelper.Clamp(Clock * TurnPlaybackSpeed, 0f, Rig.Data.Clips["turn_right"].Length);
        public int AttackTell => TellTicks(Action, surgeAttack);
        int pressureAttacks;
        int pressureWindow;
        int pressureCooldown = 240;
        int pressureSerial;
        int seenPressureSerial;
        bool surgeAttack;
        public bool IsCommitting => Action >= Move.Bite || Action == Move.Leap || IsTurnSmashing;
        public bool LandingActive => Action == Move.Leap && landingClock >= 0 && landingClock <= 10;
        public float DebugLabelRise => 90f;
        public string DebugAttackLabel
        {
            get
            {
                string name = DebugLabels.Humanize(Action.ToString());
                if (IsTurnSmashing)
                {
                    name = "Turn Smash";
                }
                if (IsPressuring)
                {
                    name += " / Pressure";
                }
                return name;
            }
        }
        readonly LichEncounterTelemetry telemetry = new();
        string navigationReason = "spawn";
        internal AncientCentipedeRig Rig;
        static int nextIdentity;
        readonly int[] cooldowns = new int[Enum.GetValues<Move>().Length];
        AttackBag<Move> bag;
        int facing = -1;
        int rest = 30;
        int turnCooldown;
        float turnTravelScale = 1f;
        float turnGroundOffsetY;
        bool turnSmash;
        // RearClaw variant: the player is behind the hind foot, so the leg sweeps backward instead of raking forward.
        bool rearClawBack;
        int seenTurnSmashSequence = -1;
        readonly float[] spineHunch = new float[20];
        int blockedTicks;
        int previousVisualSequence = -1;
        int previousVisualClock = -1;
        int collapseSimulated;
        int landingClock = -1;
        int landingFoot;
        int seenLandingSequence = -1;
        int seenSlamImpactSequence = -1;
        int seenClawImpactSequence = -1;
        bool closingDistance;
        int closingTicks;
        int lastStepBucket = -1;
        Vector2 slamTarget;
        readonly float[] partFlash = new float[43];
        readonly float[] partGlow = new float[43];
        readonly List<AfterimageSnapshot> afterimages = new();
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
                cards.AddRange(new[]
                {
                    Move.Bite, Move.Lunge, Move.FrontClaw, Move.MiddleClaw, Move.RearClaw,
                    Move.Charge, Move.Spikes, Move.Breath, Move.Leap,
                    Move.RearSlam, Move.RearSlam, Move.TailWhip, Move.TailWhip
                });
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

        // Souls for a wild Primordial kill. Set after Expert value scaling, so Expert souls = value x DefaultSoulMult (0.04) = 25,000.
        public const int WildSouls = 25000;

        public override void OnSpawn(IEntitySource source)
        {
            // A natural spawn has no Lich: in the Primordial Age it roams the underworld as an ordinary enemy and pays souls.
            // The Lich's own centipede keeps value 0. Only the spawning machine runs this, which is where souls drop.
            if (source is EntitySource_SpawnNPC && tsorcRevampWorld.PrimordialAge)
            {
                NPC.value = WildSouls / DarkSoulPlayer.DefaultSoulMult;
            }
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
            writer.Write(turnTravelScale);
            writer.Write(turnSmash);
            writer.Write(rearClawBack);
            writer.Write(closingDistance);
            writer.Write(closingTicks);
            writer.WriteVector2(hole);
            writer.WriteVector2(corpseRoot);
            writer.WriteVector2(leapTarget);
            writer.WriteVector2(breathStart);
            writer.WriteVector2(breathEnd);
            writer.WriteVector2(slamTarget);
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
            turnTravelScale = reader.ReadSingle();
            turnSmash = reader.ReadBoolean();
            rearClawBack = reader.ReadBoolean();
            closingDistance = reader.ReadBoolean();
            closingTicks = reader.ReadInt32();
            hole = reader.ReadVector2();
            corpseRoot = reader.ReadVector2();
            leapTarget = reader.ReadVector2();
            breathStart = reader.ReadVector2();
            breathEnd = reader.ReadVector2();
            slamTarget = reader.ReadVector2();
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
                    ticks = 42;
                    break;
                case Move.RearClaw:
                    if (accelerated)
                    {
                        return 40;
                    }
                    return 46;
                case Move.Charge:
                    ticks = 75;
                    break;
                case Move.Spikes:
                    return 90;
                case Move.Leap:
                    return 20;
                case Move.RearSlam:
                    // Slow, readable rear-up: ~0.6 s rise, then a trembling apex hang before the drop.
                    if (accelerated)
                    {
                        return 48;
                    }
                    return 60;
                case Move.TailWhip:
                    if (accelerated)
                    {
                        return 40;
                    }
                    return 46;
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
                    return 190;
                case Move.Spikes:
                    return 1;
                case Move.Breath:
                    return 120;
                case Move.RearSlam:
                    return 11;
                case Move.TailWhip:
                    return 10;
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
            closingDistance = false;
            closingTicks = 0;
            if (move == Move.Turn)
            {
                turnAnchor = NPC.Bottom;
                turnGroundOffsetY = FootDepth;
                NPC.velocity = Vector2.Zero;
            }
            else
            {
                turnSmash = false;
            }
            if (move >= Move.Bite)
            {
                cooldowns[(int)move] = 120;
                if (move == Move.RearSlam)
                {
                    cooldowns[(int)move] = 150;
                }
                if (move == Move.TailWhip)
                {
                    cooldowns[(int)move] = 140;
                }
                if (move == Move.Charge || move == Move.Spikes || move == Move.Breath)
                {
                    cooldowns[(int)move] = 360;
                }
            }
            if (move == Move.Leap)
            {
                cooldowns[(int)move] = 240;
            }
            if (move == Move.Spikes && Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int index = 1; index <= 19; index += 2)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), SpinePoint(index), Vector2.Zero,
                        ModContent.ProjectileType<AncientCentipedeSpike>(), ExpertDamage.Projectile(DamageSpike), 0f, Main.myPlayer, NPC.whoAmI, index, Identity);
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
                    rest = 45;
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
                if (Action == Move.Run || Action == Move.Backrun || Action == Move.Charge || closingDistance)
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
            for (int index = 0; index < partFlash.Length; index++)
            {
                if (partFlash[index] > 0f)
                {
                    partFlash[index] = Math.Max(0f, partFlash[index] - 0.12f);
                }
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
                    rest = 35;
                }
            }
            else if (Action == Move.Turn)
            {
                float clipLength = Rig.Data.Clips["turn_right"].Length;
                float previousTime = MathHelper.Clamp(Math.Max(0, Clock - 1) * TurnPlaybackSpeed, 0f, clipLength);
                float time = MathHelper.Clamp(Clock * TurnPlaybackSpeed, 0f, clipLength);
                float travel = Rig.Travel("turn_right", time) * turnTravelScale;
                NPC.Bottom = turnAnchor + new Vector2(travel * -facing, 0f);
                NPC.velocity = Vector2.Zero;

                if (authority && turnSmash)
                {
                    // Track the player lightly while rearing up, then lock the smash point before the plunge so it is dodgeable.
                    if (time < 56f && NPC.target >= 0 && NPC.target < Main.maxPlayers)
                    {
                        Player smashVictim = Main.player[NPC.target];
                        if (smashVictim.active && !smashVictim.dead)
                        {
                            slamTarget = ResolveSlamTarget(smashVictim);
                        }
                    }

                    if (previousTime < TurnSmashLiveStart && time >= TurnSmashLiveStart)
                    {
                        PreparePose();
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), Mouth, Vector2.Zero,
                            ModContent.ProjectileType<AncientCentipedeContact>(), ExpertDamage.Projectile(DamageTurnSmash), 0f, Main.myPlayer, NPC.whoAmI, Identity, Sequence);
                        NPC.netUpdate = true;
                    }
                }

                if (authority && Clock * TurnPlaybackSpeed >= clipLength)
                {
                    if (TryFloor(NPC.Bottom - new Vector2(0f, 64f), 256f, out Vector2 landedFloor))
                    {
                        NPC.Bottom = landedFloor;
                    }
                    facing *= -1;
                    turnCooldown = 90;
                    Enter(Move.Idle);
                    rest = 12;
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
                    // Re-aim at launch with the player's current run, so sprinting away during the windup doesn't dodge it.
                    if (authority && NPC.target >= 0 && NPC.target < Main.maxPlayers && Main.player[NPC.target].active && !Main.player[NPC.target].dead
                        && PlanLeap(Main.player[NPC.target], out Vector2 relanding, out int restation, out Vector2 relaunch, 0))
                    {
                        leapTarget = relanding;
                        landingFoot = restation;
                        launchVelocity = relaunch;
                        NPC.netUpdate = true;
                    }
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
                        ModContent.ProjectileType<AncientCentipedeContact>(), ExpertDamage.Projectile(DamageLeapLanding), 0f, Main.myPlayer, NPC.whoAmI, Identity, Sequence);
                    NPC.netUpdate = true;
                }
                if (landingClock >= 0)
                {
                    NPC.velocity = Vector2.Zero;
                    landingClock++;
                    if (authority && landingClock >= 45)
                    {
                        Enter(Move.Idle);
                        rest = 20;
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
            if (!closingDistance)
            {
                Clock++;
            }
        }

        void Navigate(Player target, EarthFiendLich owner, bool authority)
        {
            if (!authority)
            {
                return;
            }
            rest = Math.Max(0, rest - 1);
            turnCooldown = Math.Max(0, turnCooldown - 1);
            bool ownerBusy = owner != null && !owner.AllowsServantAttack;
            if (!ownerBusy && !IsPressuring && pressureCooldown == 0 && rest <= 30)
            {
                pressureAttacks = 3;
                pressureWindow = 480;
                pressureCooldown = 420;
                pressureSerial++;
                rest = Math.Min(rest, 10);
                NPC.netUpdate = true;
            }
            float walkingSpeed = 3.8f;
            float runningSpeed = RunSpeed * 1.15f;
            if (IsPressuring)
            {
                walkingSpeed *= 1.45f;
                runningSpeed *= 1.25f;
            }
            Vector2 mouth = Mouth;
            float horizontal = target.Center.X - mouth.X;
            bool inFront = horizontal * facing >= -40f;
            bool above = target.Bottom.Y < SpinePoint(10).Y - 24f;
            bool sight = Collision.CanHitLine(mouth, 1, 1, target.Center, 1, 1);

            // When the player gets far down a clear corridor, aggressively initiate the 4x-range ram Charge.
            if (rest == 0 && !ownerBusy && inFront && !above && Math.Abs(horizontal) >= 480f && Math.Abs(horizontal) < 3280f
                && cooldowns[(int)Move.Charge] == 0
                && CanTraverse(facing * Math.Min(Math.Abs(horizontal) + 180f, 3200f)))
            {
                lockedAim = (target.Center - mouth).SafeNormalize(new Vector2(facing, 0));
                chargeEndX = target.Center.X + facing * 340f;
                Enter(Move.Charge);
                NPC.velocity.X = 0f;
                return;
            }

            if (rest == 0 && !ownerBusy && bag.TryDraw(move =>
            {
                if (cooldowns[(int)move] > 0)
                {
                    return false;
                }
                switch (move)
                {
                    case Move.Bite:
                        return inFront && Math.Abs(horizontal) < 380f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) < 130f;
                    case Move.Lunge:
                        return inFront && sight && Math.Abs(horizontal) >= 150f && Math.Abs(horizontal) <= 680f && Math.Abs(target.Center.Y - mouth.Y) < 260f && CanTraverse(facing * 600f);
                    case Move.FrontClaw:
                    case Move.MiddleClaw:
                    case Move.RearClaw:
                        int station = (int)move - (int)Move.FrontClaw;
                        return Vector2.Distance(target.Center, Foot(station)) < 320f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) < 150f;
                    case Move.Charge:
                        return inFront && !above && Math.Abs(horizontal) > 180f && Math.Abs(horizontal) < 3280f
                            && CanTraverse(facing * Math.Min(Math.Abs(horizontal) + 180f, 3200f));
                    case Move.Spikes:
                        return above && target.Center.X > NPC.Center.X - 680f && target.Center.X < NPC.Center.X + 680f;
                    case Move.Breath:
                        return inFront && sight && Vector2.Distance(target.Center, mouth) < 760f;
                    case Move.Leap:
                        return NPC.collideY && PlanLeap(target, out _, out _, out _);
                    case Move.RearSlam:
                        return NPC.collideY && inFront && Math.Abs(horizontal) < 480f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) < 170f;
                    case Move.TailWhip:
                        return NPC.collideY && !inFront && Math.Abs(target.Center.X - TailTip.X) < 380f && Math.Abs(target.Center.Y - TailTip.Y) < 180f;
                    default:
                        return false;
                }
            }, out Move selected, priority: move =>
            {
                if (move == Move.Charge && Math.Abs(horizontal) >= 420f)
                {
                    return 5;
                }
                if (move == Move.TailWhip)
                {
                    return 3;
                }
                if (move == Move.RearClaw && (target.Center.X - Foot(2).X) * facing < 0f)
                {
                    // Player tucked behind the hind legs: the back kick competes with the tail whip.
                    return 3;
                }
                if (move == Move.Charge)
                {
                    return 2;
                }
                return 0;
            }))
            {
                lockedAim = (target.Center - mouth).SafeNormalize(new Vector2(facing, 0));
                float lungeSpeed = MathHelper.Clamp((Math.Abs(horizontal) + 100f) / 18f, 12f, 30f);
                launchVelocity = new Vector2(facing * lungeSpeed, 0f);
                if (selected == Move.Leap && !PlanLeap(target, out leapTarget, out landingFoot, out launchVelocity))
                {
                    rest = 18;
                    return;
                }
                chargeEndX = target.Center.X + facing * 340f;
                slamTarget = ResolveSlamTarget(target);
                rearClawBack = selected == Move.RearClaw && (target.Center.X - Foot(2).X) * facing < 0f;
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
            if (!inFront && (target.Center.X - NPC.Center.X) * facing < -60f && rest <= 20 && turnCooldown == 0)
            {
                // Fit the curling turn_right clip's travel into the available floor lane so arena walls don't block it.
                turnTravelScale = PlanTurnTravel();
                // Every turn is the attack version: head sweeps low and flicks up, with head and front feet live.
                turnSmash = true;
                slamTarget = ResolveSlamTarget(target);

                Enter(Move.Turn);
                return;
            }
            if (!inFront)
            {
                movement = Move.Backstep;
                desired = -facing * walkingSpeed;
                if (Math.Abs(horizontal) > 480f)
                {
                    movement = Move.Backrun;
                    desired = -facing * runningSpeed;
                }
            }
            else if (Math.Abs(horizontal) > 160f)
            {
                movement = Move.Walk;
                desired = facing * walkingSpeed;
                if (Math.Abs(horizontal) > 340f)
                {
                    movement = Move.Run;
                    desired = facing * runningSpeed;
                }
            }
            if (rest > 24)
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
            // Probe the reduced 7-tile body corridor at the leading edge instead of the upright head crest,
            // so low ceilings let the centipede hunch through while solid walls and tight gaps still block it.
            Vector2 leadingCorridor = new Vector2(leading.Center.X - 32f + NPC.velocity.X, NPC.Bottom.Y - RequiredHeadroom);
            if (Math.Abs(desired) > 0.5f && Collision.SolidCollision(leadingCorridor, 64, (int)(RequiredHeadroom - 24f)))
            {
                NPC.velocity.X = 0f;
                navigationReason = "leading corridor blocked " + leadingPart;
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

        // Leads the player: aims where they will be after the remaining windup plus the flight time, assuming
        // they keep their current horizontal speed (capped so a dash can't send it across the arena).
        bool PlanLeap(Player target, out Vector2 landing, out int station, out Vector2 velocity, int windupTicks = 20)
        {
            landing = Vector2.Zero;
            station = 0;
            velocity = Vector2.Zero;
            for (int index = 0; index < 3; index++)
            {
                int footIndex = Rig.Data.Limbs[index * 2].Upper + 2;
                float offset = (Rig.Data.Clips["idle"].Poses[0][footIndex][0] - 50f) * -facing;
                foreach (int duration in new[] { 42, 50, 58 })
                {
                    float lead = MathHelper.Clamp(target.velocity.X * (windupTicks + duration) * LeapLeadFactor, -LeapMaxLead, LeapMaxLead);
                    Vector2 predicted = target.Bottom + new Vector2(lead, 0f);
                    float horizontal = predicted.X - offset;
                    float travel = (horizontal - NPC.Bottom.X) * facing;
                    if (travel < 100f || travel > 760f || !TryFloor(new Vector2(horizontal, predicted.Y - 128f), 480f, out Vector2 floor))
                    {
                        continue;
                    }
                    float horizontalSpeed = (floor.X - NPC.Bottom.X) / duration;
                    float verticalSpeed = (floor.Y - NPC.Bottom.Y - LeapGravity * duration * (duration - 1f) / 2f) / duration;
                    if (horizontalSpeed * facing < 2f || horizontalSpeed * facing > 16f || verticalSpeed < -13f || verticalSpeed > -5f)
                    {
                        continue;
                    }
                    bool clear = true;
                    for (int tick = 4; tick < duration; tick += 4)
                    {
                        Vector2 point = NPC.Bottom + new Vector2(horizontalSpeed * tick, verticalSpeed * tick + LeapGravity * tick * (tick - 1f) / 2f);
                        foreach (float bodyOffset in new[] { -300f, 0f, 300f })
                        {
                            Vector2 body = point + new Vector2(bodyOffset - 40f, -192f);
                            if (Collision.SolidCollision(body, 80, 160))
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

        float PlanTurnTravel()
        {
            // Scale the curling turn's net ~455px horizontal shift down to fit smaller arenas without clipping walls.
            float fullTravel = Rig.Travel("turn_right", Rig.Data.Clips["turn_right"].Length);
            foreach (float scale in new[] { 1f, 0.75f, 0.5f, 0.25f, 0f })
            {
                float distance = fullTravel * scale * -facing;
                Vector2 candidateRoot = NPC.Bottom + new Vector2(distance, 0f);
                if (!TryFloor(candidateRoot - new Vector2(0f, 96f), 288f, out Vector2 endFloor))
                {
                    continue;
                }
                if (Math.Abs(endFloor.Y - NPC.Bottom.Y) > 128f)
                {
                    continue;
                }
                if (Collision.SolidCollision(endFloor - new Vector2(48f, RequiredHeadroom), 96, (int)(RequiredHeadroom - 24f)))
                {
                    continue;
                }
                return scale;
            }
            return 0f;
        }

        bool CanTraverse(float travel)
        {
            int steps = Math.Clamp((int)MathF.Ceiling(Math.Abs(travel) / 96f), 4, 36);
            for (int step = 0; step <= steps; step++)
            {
                float progress = step / (float)steps;
                Vector2 sample = NPC.Bottom + new Vector2(travel * progress, -64f);
                if (!TryFloor(sample, 192f, out Vector2 floor) || Math.Abs(floor.Y - NPC.Bottom.Y) > 96f
                    || Collision.SolidCollision(floor - new Vector2(36f, RequiredHeadroom), 72, (int)(RequiredHeadroom - 24f)))
                {
                    return false;
                }
            }
            return true;
        }

        bool IsTargetInAttackRange(Move move, Player target)
        {
            Vector2 mouth = Mouth;
            float mouthDeltaX = target.Center.X - mouth.X;
            bool inFront = mouthDeltaX * facing >= -50f;

            switch (move)
            {
                case Move.Bite:
                    return inFront && Math.Abs(mouthDeltaX) <= 195f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 130f;
                case Move.Lunge:
                    return inFront && mouthDeltaX * facing >= 40f && Math.Abs(mouthDeltaX) <= 460f && Math.Abs(target.Center.Y - mouth.Y) <= 240f;
                case Move.FrontClaw:
                case Move.MiddleClaw:
                case Move.RearClaw:
                    int station = (int)move - (int)Move.FrontClaw;
                    return Vector2.Distance(target.Center, Foot(station)) <= 185f;
                case Move.RearSlam:
                    float frontOffset = (target.Center.X - NPC.Bottom.X) * facing;
                    return frontOffset >= 100f && frontOffset <= 410f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 170f;
                case Move.TailWhip:
                    return Math.Abs(target.Center.X - TailTip.X) <= 235f && Math.Abs(target.Center.Y - TailTip.Y) <= 175f;
                case Move.Breath:
                    return inFront && Vector2.Distance(target.Center, mouth) <= 580f;
                case Move.Spikes:
                    return Math.Abs(target.Center.X - NPC.Center.X) <= 520f;
                default:
                    return true;
            }
        }

        float ApproachOffsetX(Move move, Player target)
        {
            switch (move)
            {
                case Move.Bite:
                case Move.Breath:
                    return target.Center.X - Mouth.X;
                case Move.Lunge:
                    return target.Center.X - (Mouth.X + facing * 240f);
                case Move.FrontClaw:
                case Move.MiddleClaw:
                case Move.RearClaw:
                    int station = (int)move - (int)Move.FrontClaw;
                    if (move == Move.RearClaw && rearClawBack)
                    {
                        // The back kick sweeps out behind the hind foot; keep the player in that arc.
                        return target.Center.X - (Foot(station).X - facing * 100f);
                    }
                    return target.Center.X - Foot(station).X;
                case Move.RearSlam:
                    return target.Center.X - (NPC.Bottom.X + facing * 250f);
                case Move.TailWhip:
                    return target.Center.X - TailTip.X;
                case Move.Spikes:
                    return target.Center.X - NPC.Center.X;
                default:
                    return 0f;
            }
        }

        static bool TryCeiling(float worldX, float floorY, float maxSearch, out float ceilingY)
        {
            int tileX = Utils.Clamp((int)(worldX / 16f), 1, Main.maxTilesX - 2);
            int startTileY = Utils.Clamp((int)((floorY - 32f) / 16f), 2, Main.maxTilesY - 2);
            int minTileY = Math.Max(1, (int)((floorY - maxSearch) / 16f));

            for (int tileY = startTileY; tileY >= minTileY; tileY--)
            {
                Tile tile = Framing.GetTileSafely(tileX, tileY);
                if (tile.HasUnactuatedTile && Main.tileSolid[tile.TileType])
                {
                    ceilingY = (tileY + 1) * 16f;
                    return true;
                }
            }

            ceilingY = floorY - maxSearch;
            return false;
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

        Vector2 ResolveSlamTarget(Player target)
        {
            float frontDistance = MathHelper.Clamp((target.Center.X - NPC.Bottom.X) * facing, 140f, 385f);
            float slamX = NPC.Bottom.X + facing * frontDistance;
            Vector2 slamFloor = new Vector2(slamX, NPC.Bottom.Y);
            if (TryFloor(new Vector2(slamX, target.Bottom.Y - 128f), 320f, out Vector2 floor))
            {
                slamFloor = floor;
            }
            return slamFloor;
        }

        void RunAttack(bool authority)
        {
            int tell = AttackTell;
            int strike = StrikeTicks(Action);
            int recovery = 30;
            if (Action == Move.Charge)
            {
                recovery = 46;
            }
            else if (Action == Move.RearSlam)
            {
                recovery = 34;
            }
            else if (Action == Move.Lunge || Action == Move.Breath || Action == Move.Spikes)
            {
                recovery = 42;
            }
            if (surgeAttack)
            {
                recovery = Math.Max(18, (recovery + 1) / 2);
            }
            NPC.velocity.X *= 0.8f;

            // Owl-Father-style range gate: hold cocked back and sprint into real strike range before releasing the damaging blow.
            int holdTick = Math.Max(14, tell - 16);
            if (Action != Move.Charge && Clock == holdTick && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player approachTarget = Main.player[NPC.target];
                if (authority)
                {
                    bool inRange = approachTarget.active && !approachTarget.dead && IsTargetInAttackRange(Action, approachTarget);
                    if (!inRange)
                    {
                        float errorX = ApproachOffsetX(Action, approachTarget);
                        int moveDir = Math.Sign(errorX);
                        bool canAdvance = moveDir != 0 && !NPC.collideX && CanTraverse(moveDir * 56f);
                        if (closingTicks < 75 && canAdvance)
                        {
                            if (!closingDistance)
                            {
                                closingDistance = true;
                                NPC.netUpdate = true;
                            }
                        }
                        else
                        {
                            // Still out of reach and blocked or timed out: abort cleanly instead of whiffing at empty air.
                            cooldowns[(int)Action] /= 2;
                            Enter(Move.Idle);
                            rest = 12;
                            return;
                        }
                    }
                    else if (closingDistance)
                    {
                        // Reached real strike range: lock fresh aim targets and release the damaging strike cleanly.
                        closingDistance = false;
                        lockedAim = (approachTarget.Center - Mouth).SafeNormalize(new Vector2(facing, 0));
                        float lungeSpeed = MathHelper.Clamp((Math.Abs(approachTarget.Center.X - Mouth.X) + 100f) / 18f, 12f, 30f);
                        launchVelocity = new Vector2(facing * lungeSpeed, 0f);
                        slamTarget = ResolveSlamTarget(approachTarget);
                        Vector2 predicted = approachTarget.Center + approachTarget.velocity * 12f;
                        breathStart = predicted + new Vector2(0f, 90f);
                        breathEnd = predicted - new Vector2(0f, 220f);
                        if (Main.rand.NextBool())
                        {
                            (breathStart, breathEnd) = (breathEnd, breathStart);
                        }
                        NPC.netUpdate = true;
                    }
                }

                if (closingDistance)
                {
                    closingTicks++;
                    float errorX = ApproachOffsetX(Action, approachTarget);
                    int moveDir = Math.Sign(errorX);
                    float approachSpeed = RunSpeed * 1.25f;
                    if (IsPressuring)
                    {
                        approachSpeed *= 1.2f;
                    }
                    NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, moveDir * approachSpeed, 0.3f);
                    Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    return;
                }
            }

            // Lock Charge overshoot late in windup so the ram always blasts well past the player's current position.
            if (authority && Action == Move.Charge && Clock == tell - 12 && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player target = Main.player[NPC.target];
                if (target.active && !target.dead)
                {
                    float overshootX = target.Center.X + facing * 340f;
                    if ((overshootX - chargeEndX) * facing > 0f || (target.Center.X - Mouth.X) * facing > -40f)
                    {
                        chargeEndX = overshootX;
                        NPC.netUpdate = true;
                    }
                }
            }

            // Track the player's ground position while rearing up, locking 12 ticks before the drop so rolls can evade.
            if (authority && Action == Move.RearSlam && Clock <= tell - 12 && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player target = Main.player[NPC.target];
                if (target.active && !target.dead)
                {
                    slamTarget = ResolveSlamTarget(target);
                    if (Clock == tell - 12)
                    {
                        NPC.netUpdate = true;
                    }
                }
            }

            if (Clock >= tell && Clock < tell + strike)
            {
                if (Action == Move.Lunge)
                {
                    NPC.velocity.X = launchVelocity.X;
                }
                else if (Action == Move.Charge)
                {
                    float speed = 18.5f;
                    if (surgeAttack)
                    {
                        speed *= 1.18f;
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
                int contactDamage = DamageStrike;
                if (Action == Move.RearSlam)
                {
                    contactDamage = DamageRearSlam;
                }
                else if (Action == Move.TailWhip)
                {
                    contactDamage = DamageTailWhip;
                }
                int projectile = Projectile.NewProjectile(NPC.GetSource_FromAI(), ContactPoint(), Vector2.Zero,
                    ModContent.ProjectileType<AncientCentipedeContact>(), ExpertDamage.Projectile(contactDamage), 0f, Main.myPlayer, NPC.whoAmI, Identity, Sequence);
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
                        ModContent.ProjectileType<CentipedeBlightBreath>(), ExpertDamage.Projectile(DamageBreath), 0f, Main.myPlayer, NPC.whoAmI, Identity);
                }
            }
            if (authority && Clock >= tell + strike + recovery)
            {
                int pause = 30;
                if (Action == Move.TailWhip)
                {
                    // Flow quickly into a smooth Turn if the player is still behind after the tail lash.
                    pause = 12;
                }
                if (surgeAttack)
                {
                    pause = 8;
                    if (pressureAttacks == 0)
                    {
                        pause = 45;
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
            else if (Action == Move.Run || Action == Move.Backrun || (Action == Move.Charge && Clock >= AttackTell)
                || (closingDistance && Math.Abs(NPC.velocity.X) > 0.5f))
            {
                clip = "run_forward";
                if (Action == Move.Backrun || (closingDistance && NPC.velocity.X * facing < 0f))
                {
                    clip = "run_backward";
                }
                time = stride;
            }
            else if (Action == Move.Turn)
            {
                clip = "turn_right";
                time = MathHelper.Clamp(Clock * TurnPlaybackSpeed, 0f, Rig.Data.Clips["turn_right"].Length);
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
            if (Action == Move.Turn)
            {
                // Dynamically ground supporting feet onto real floor tiles throughout the turn so uneven slopes never float.
                GroundTurnPose(Rig);

                if (turnSmash)
                {
                    Vector2 localTurnTarget = Vector2.Zero;
                    if (slamTarget != Vector2.Zero)
                    {
                        localTurnTarget = new Vector2((slamTarget.X - NPC.Bottom.X) * -facing, slamTarget.Y - NPC.Bottom.Y);
                    }
                    Rig.PoseTurnSmash(time, localTurnTarget);
                }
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
                else if (Action == Move.RearSlam)
                {
                    returnTicks = 34;
                    if (surgeAttack)
                    {
                        returnTicks = 20;
                    }
                }
                else if (Action == Move.TailWhip)
                {
                    returnTicks = 30;
                    if (surgeAttack)
                    {
                        returnTicks = 18;
                    }
                }
                Vector2 localSlamTarget = Vector2.Zero;
                if (Action == Move.RearSlam && slamTarget != Vector2.Zero)
                {
                    localSlamTarget = new Vector2((slamTarget.X - NPC.Bottom.X) * -facing, slamTarget.Y - NPC.Bottom.Y);
                }
                Rig.BackKick = Action == Move.RearClaw && rearClawBack;
                Rig.PoseAttack(Action, poseClock, AttackTell, returnTicks, localSlamTarget);
            }
            if (Action == Move.Stagger)
            {
                Rig.PoseStagger(Clock);
            }
        }

        void GroundTurnPose(AncientCentipedeRig posed)
        {
            AncientCentipedeRig.Limb[] limbs = posed.Data.Limbs;
            float[] footBottom = new float[limbs.Length];
            float[] soleY = new float[limbs.Length];
            float lowestSoleY = float.MinValue;

            for (int index = 0; index < limbs.Length; index++)
            {
                int footIndex = limbs[index].Upper + 2;
                AncientCentipedeRig.Part footPart = posed.Data.Parts[footIndex];
                float bottom = 0f;
                foreach (float[] vertex in footPart.Hull)
                {
                    bottom = Math.Max(bottom, vertex[1] - footPart.Pivot[1]);
                }

                footBottom[index] = bottom;
                soleY[index] = posed.Positions[footIndex].Y + bottom;
                if (soleY[index] > lowestSoleY)
                {
                    lowestSoleY = soleY[index];
                }
            }

            float minClearance = Math.Max(0f, -lowestSoleY);
            float weightedShift = 0f;
            float totalWeight = 0f;

            // Sample the real terrain beneath whichever feet are currently supporting the turn (within 44px of lowest sole).
            for (int index = 0; index < limbs.Length; index++)
            {
                float heightAboveLowest = lowestSoleY - soleY[index];
                float supportWeight = MathHelper.Clamp(1f - heightAboveLowest / 44f, 0f, 1f);
                if (supportWeight <= 0.01f)
                {
                    continue;
                }

                int footIndex = limbs[index].Upper + 2;
                float footWorldX = NPC.Bottom.X + posed.Positions[footIndex].X * -facing;
                if (TryFloor(new Vector2(footWorldX, NPC.Bottom.Y - 192f), 576f, out Vector2 floor))
                {
                    float neededShift = (floor.Y - NPC.Bottom.Y) + FootDepth - soleY[index];
                    weightedShift += neededShift * supportWeight;
                    totalWeight += supportWeight;
                }
            }

            float targetShiftY = FootDepth + minClearance;
            if (totalWeight > 0.01f)
            {
                targetShiftY = weightedShift / totalWeight;
            }

            if (Clock <= 1)
            {
                turnGroundOffsetY = targetShiftY;
            }
            else
            {
                turnGroundOffsetY = MathHelper.Lerp(turnGroundOffsetY, targetShiftY, 0.42f);
            }

            for (int index = 0; index < posed.Positions.Length; index++)
            {
                posed.Positions[index].Y += turnGroundOffsetY;
            }

            // Plant individual feet near the ground onto their own local floor tiles via IK so steps/slopes stay grounded.
            for (int index = 0; index < limbs.Length; index++)
            {
                float relativeLift = Math.Max(0f, lowestSoleY - soleY[index]);
                float nearGround = MathHelper.Clamp(1f - relativeLift / 64f, 0f, 1f);
                if (nearGround <= 0.01f)
                {
                    continue;
                }

                AncientCentipedeRig.Limb limb = limbs[index];
                int footIndex = limb.Upper + 2;
                Vector2 ankle = posed.Positions[footIndex];
                float footWorldX = NPC.Bottom.X + ankle.X * -facing;
                if (!TryFloor(new Vector2(footWorldX, NPC.Bottom.Y - 192f), 576f, out Vector2 floor))
                {
                    continue;
                }

                float plantedY = (floor.Y - NPC.Bottom.Y) - footBottom[index] + FootDepth - relativeLift;
                Vector2 targetAnkle = new(ankle.X, MathHelper.Lerp(ankle.Y, plantedY, nearGround));
                Vector2 hip = posed.Point(limb.Parent, new Vector2(limb.Attach[0], limb.Attach[1]));
                float upperLength = new Vector2(limb.UpperVector[0], limb.UpperVector[1]).Length();
                float lowerLength = new Vector2(limb.LowerVector[0], limb.LowerVector[1]).Length();
                float reach = upperLength + lowerLength - 0.2f;
                Vector2 delta = targetAnkle - hip;
                if (delta.Length() > reach)
                {
                    targetAnkle = hip + delta.SafeNormalize(Vector2.UnitY) * reach;
                }

                posed.SetLimb(limb, targetAnkle);
            }
        }

        void ConformToGround(AncientCentipedeRig posed, bool smoothHunch = true)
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
                float floorY = NPC.Bottom.Y;
                if (TryFloor(new Vector2(horizontal, NPC.Bottom.Y - 192f), 576f, out Vector2 floor))
                {
                    floorY = floor.Y;
                    wanted[index].Y += floor.Y - NPC.Bottom.Y;
                }
                // Rest the entire grounded rig 1 tile deeper so feet sit 1 tile deeper without locking the knees straight.
                wanted[index].Y += GroundSinkOffset;
                // Lower the short rear-leg supports 40px along the last seven links, preserving their reach on steps.
                wanted[index].Y += MathHelper.SmoothStep(0f, 40f, MathHelper.Clamp((index - 12f) / 7f, 0f, 1f));

                // Hunch spine segments down smoothly under low ceilings while letting a small upper crest graze tiles.
                float lowestCeilingY = float.MinValue;
                if (TryCeiling(horizontal, floorY, 340f, out float directCeilingY))
                {
                    lowestCeilingY = Math.Max(lowestCeilingY, directCeilingY);
                }
                if (index <= 4 && TryCeiling(horizontal + facing * 48f, floorY, 340f, out float aheadCeilingY))
                {
                    lowestCeilingY = Math.Max(lowestCeilingY, aheadCeilingY);
                }

                float targetHunch = 0f;
                if (lowestCeilingY > float.MinValue)
                {
                    float ceilingSpineLimit = (lowestCeilingY + CeilingSpineClearance) - NPC.Bottom.Y;
                    float floorSpineLimit = (floorY - MinCrouchSpineHeight) - NPC.Bottom.Y;
                    float crouchedY = Math.Min(ceilingSpineLimit, floorSpineLimit);
                    targetHunch = Math.Max(0f, crouchedY - wanted[index].Y);
                }

                if (smoothHunch)
                {
                    spineHunch[index] = MathHelper.Lerp(spineHunch[index], targetHunch, 0.12f);
                    wanted[index].Y += spineHunch[index];
                }
                else
                {
                    wanted[index].Y += targetHunch;
                }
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
        public Vector2 TailTip => WorldPoint(24, new Vector2(20, 0));
        public Vector2 SpinePoint(int part) => WorldPoint(Math.Clamp(part, 1, 20), new Vector2(12, -38));
        Vector2 Foot(int station) => WorldPoint(Rig.Data.Limbs[station * 2].Upper + 2, new Vector2(-50, 20));

        internal void OnBoneHit(int partIndex, Vector2 hitPosition, int hitDirection)
        {
            if (partIndex >= 0 && partIndex < partFlash.Length)
            {
                partFlash[partIndex] = 1f;
                if (partIndex > 0)
                {
                    partFlash[partIndex - 1] = Math.Max(partFlash[partIndex - 1], 0.55f);
                }
                if (partIndex + 1 < partFlash.Length)
                {
                    partFlash[partIndex + 1] = Math.Max(partFlash[partIndex + 1], 0.55f);
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 origin = hitPosition;
            if (partIndex >= 0 && partIndex < Rig.Positions.Length)
            {
                origin = WorldPoint(partIndex, Vector2.Zero);
            }
            float knockSign = 1f;
            if (hitDirection < 0)
            {
                knockSign = -1f;
            }

            for (int index = 0; index < 6; index++)
            {
                Vector2 velocity = new Vector2(knockSign * Main.rand.NextFloat(1.5f, 5.2f) + Main.rand.NextFloat(-1.2f, 1.2f),
                    Main.rand.NextFloat(-4.5f, -0.8f));
                Dust chip = Dust.NewDustPerfect(origin + Main.rand.NextVector2Circular(12f, 12f),
                    DustID.Bone, velocity, 30, default, Main.rand.NextFloat(0.75f, 1.15f));
                chip.noGravity = false;
            }
            for (int index = 0; index < 3; index++)
            {
                Dust spark = Dust.NewDustPerfect(origin + Main.rand.NextVector2Circular(10f, 10f),
                    DustID.AncientLight, Main.rand.NextVector2Circular(4.5f, 4.5f),
                    15, new Color(220, 190, 155), Main.rand.NextFloat(0.5f, 0.78f));
                spark.noGravity = true;
            }
        }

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
            if (Action == Move.TailWhip)
            {
                return TailTip;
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

                // Same reason for souls: a wild Primordial centipede (the only one with a value) pays out through the
                // shared Dark Soul drop by hand. Server only, like Collapse itself.
                bool wildKill = NPC.life <= 0 && OwnerIndex < 0 && NPC.value > 0f;
                if (wildKill)
                {
                    NPC.GetGlobalNPC<DarkSoulNPC>().OnKill(NPC);
                }
            }
            rebuildAfterCollapse = owner != null && !owner.EncounterEnding && owner.Action != EarthFiendLich.Move.Death;
            bonesAlreadySettled = false;
            boneVelocities = null;
            settledBones = null;
            reassemblyRig = null;
            afterimages.Clear();
            Array.Clear(partFlash);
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
                    ConformToGround(reassemblyRig, smoothHunch: false);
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
                // Stream necromantic binding motes from Lich King's staff into the reassembling bone pile.
                EarthFiendLich owner = Owner;
                if (!Main.dedServ && owner != null)
                {
                    Vector2 staffOrigin = owner.StaffHead;
                    Vector2 boneGoal = corpseRoot - new Vector2(0f, 60f);
                    Vector2 archMid = Vector2.Lerp(staffOrigin, boneGoal, 0.5f) - new Vector2(0f, 110f);
                    for (int index = 0; index < 3; index++)
                    {
                        float travel = ((Clock * 0.03f + index / 3f + Main.rand.NextFloat(0.08f)) % 1f);
                        Vector2 first = Vector2.Lerp(staffOrigin, archMid, travel);
                        Vector2 second = Vector2.Lerp(archMid, boneGoal, travel);
                        Vector2 sample = Vector2.Lerp(first, second, travel);
                        int dustType = DustID.ShadowbeamStaff;
                        if (index == 2)
                        {
                            dustType = DustID.PurpleTorch;
                        }
                        Dust strand = Dust.NewDustPerfect(sample + Main.rand.NextVector2Circular(8f, 8f),
                            dustType, (boneGoal - staffOrigin).SafeNormalize(Vector2.UnitY) * 2.2f,
                            35, default, Main.rand.NextFloat(0.95f, 1.35f));
                        strand.noGravity = true;
                    }
                    Dust glint = Dust.NewDustPerfect(boneGoal + Main.rand.NextVector2Circular(36f, 24f),
                        DustID.AncientLight, new Vector2(0f, -1.6f), 20, new Color(215, 165, 255), 0.7f);
                    glint.noGravity = true;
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
            for (int index = afterimages.Count - 1; index >= 0; index--)
            {
                afterimages[index].Age++;
                if (afterimages[index].Age >= afterimages[index].MaxAge)
                {
                    afterimages.RemoveAt(index);
                }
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

            // Ambient necrotic binding motes from the ribcage and skull, tying the creature visually to Lich King.
            if (Action != Move.Emerging && !IsCollapsed)
            {
                int ribPart = 1 + (int)(Main.GameUpdateCount / 3 % 18);
                Vector2 ribPoint = SpinePoint(ribPart) + Main.rand.NextVector2Circular(10f, 10f);
                Dust necrotic = Dust.NewDustPerfect(ribPoint, DustID.ShadowbeamStaff,
                    new Vector2(Main.rand.NextFloat(-0.35f, 0.35f), Main.rand.NextFloat(-1.4f, -0.5f)),
                    65, default, Main.rand.NextFloat(0.75f, 1.08f)); // dust-lint: ok
                necrotic.noGravity = true;
                Lighting.AddLight(Mouth, 0.22f, 0.06f, 0.34f);
            }

            // Heavy footfall audio, dust puff, and micro-shake synced to stride cadence during grounded locomotion.
            bool walkingGait = Action == Move.Walk || Action == Move.Backstep || (Action == Move.Breath && Clock >= tell);
            bool runningGait = Action == Move.Run || Action == Move.Backrun || (Action == Move.Charge && Clock >= tell);
            if ((walkingGait || runningGait) && NPC.collideY && Math.Abs(NPC.velocity.X) > 1.2f)
            {
                float stepStride = 18f;
                if (runningGait)
                {
                    stepStride = 12f;
                }
                int stepBucket = (int)(stride / stepStride);
                if (stepBucket != lastStepBucket)
                {
                    lastStepBucket = stepBucket;
                    int station = Math.Abs(stepBucket) % 3;
                    Vector2 footPos = Foot(station);
                    float stepVolume = 0.45f;
                    float shakeStrength = 1.4f;
                    if (runningGait)
                    {
                        stepVolume = 0.72f;
                        shakeStrength = 2.4f;
                    }
                    SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = stepVolume, Pitch = Main.rand.NextFloat(-0.35f, -0.15f) }, footPos);
                    SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.25f, Pitch = -0.5f }, footPos);
                    for (int index = 0; index < 5; index++)
                    {
                        Dust dirt = Dust.NewDustPerfect(footPos + Main.rand.NextVector2Circular(18f, 4f),
                            DustID.Dirt, new Vector2(-NPC.velocity.X * 0.18f + Main.rand.NextFloat(-1.4f, 1.4f), Main.rand.NextFloat(-2.8f, -0.8f)),
                            45, default, Main.rand.NextFloat(0.95f, 1.35f));
                        dirt.noGravity = false;
                    }
                    for (int index = 0; index < 2; index++)
                    {
                        Dust bone = Dust.NewDustPerfect(footPos + Main.rand.NextVector2Circular(14f, 4f),
                            DustID.Bone, new Vector2(Main.rand.NextFloat(-1.8f, 1.8f), Main.rand.NextFloat(-2.4f, -0.6f)),
                            25, default, Main.rand.NextFloat(0.55f, 0.85f));
                        bone.noGravity = true;
                    }
                    for (int index = 0; index < 2; index++)
                    {
                        Dust haze = Dust.NewDustPerfect(footPos + Main.rand.NextVector2Circular(16f, 4f),
                            DustID.Smoke, new Vector2(-NPC.velocity.X * 0.08f, -0.6f),
                            150, new Color(90, 68, 60), 0.55f);
                        haze.fadeIn = 1.3f;
                        haze.noGravity = true;
                        haze.noLight = true;
                    }
                    UsefulFunctions.ScreenShake(footPos, shakeStrength, 6, 4f, 900f, "AncientCentipedeStep");
                }
            }

            // Capture silhouette speed-trail afterimages on high-velocity strikes.
            bool captureAfterimage = false;
            Color ghostTint = new Color(220, 45, 40);
            if (Action == Move.Charge && Clock >= tell && Clock < tell + StrikeTicks(Action) && Clock % 2 == 0)
            {
                captureAfterimage = true;
                ghostTint = new Color(220, 45, 40);
            }
            else if (Action == Move.Lunge && Clock >= tell && Clock < tell + StrikeTicks(Action) && Clock % 2 == 0)
            {
                captureAfterimage = true;
                ghostTint = new Color(215, 180, 135);
            }
            else if (Action == Move.RearSlam && Clock >= tell && Clock <= tell + StrikeTicks(Action))
            {
                captureAfterimage = true;
                ghostTint = new Color(235, 75, 55);
            }
            else if (Action == Move.TailWhip && Clock >= tell && Clock < tell + StrikeTicks(Action) && Clock % 2 == 0)
            {
                captureAfterimage = true;
                ghostTint = new Color(175, 90, 230);
            }
            else if (Action == Move.Turn && turnSmash && TurnClipTime >= TurnSmashLiveStart && TurnClipTime < TurnSmashLiveEnd && Clock % 2 == 0)
            {
                captureAfterimage = true;
                ghostTint = new Color(235, 75, 55);
            }
            if (captureAfterimage)
            {
                afterimages.Add(new AfterimageSnapshot
                {
                    Root = NPC.Bottom,
                    Facing = facing,
                    Positions = (Vector2[])Rig.Positions.Clone(),
                    Angles = (float[])Rig.Angles.Clone(),
                    Projections = (int[])Rig.Projections.Clone(),
                    Tint = ghostTint,
                    Age = 0,
                    MaxAge = 10
                });
                if (afterimages.Count > 5)
                {
                    afterimages.RemoveAt(0);
                }
            }

            if (Action == Move.Stagger)
            {
                if (previousVisualClock < 1 && Clock >= 1)
                {
                    CentipedeEffects.Burst(Mouth, DustID.Bone, 1.1f);
                    SoundEngine.PlaySound(SoundID.NPCDeath2 with { Volume = 0.85f, Pitch = 0.25f }, Mouth);
                    for (int index = 0; index < 14; index++)
                    {
                        Vector2 bonePos = SpinePoint(1 + index % 16) + Main.rand.NextVector2Circular(18f, 12f);
                        Dust shard = Dust.NewDustPerfect(bonePos, DustID.Bone,
                            new Vector2(Main.rand.NextFloat(-3.5f, 3.5f), Main.rand.NextFloat(-5.5f, -1.2f)),
                            30, default, Main.rand.NextFloat(0.85f, 1.25f));
                        shard.noGravity = false;
                    }
                }
                if (Clock < 50)
                {
                    for (int index = 0; index < 2; index++)
                    {
                        Vector2 dropPos = SpinePoint(1 + Main.rand.Next(12)) + Main.rand.NextVector2Circular(14f, 10f);
                        Dust shed = Dust.NewDustPerfect(dropPos, DustID.Bone,
                            new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-1.5f, 0.5f)),
                            35, default, Main.rand.NextFloat(0.75f, 1.1f));
                        shed.noGravity = false;
                    }
                    Dust leak = Dust.NewDustPerfect(Mouth + Main.rand.NextVector2Circular(18f, 14f),
                        DustID.ShadowbeamStaff, new Vector2(Main.rand.NextFloat(-1f, 1f), Main.rand.NextFloat(-2.5f, -0.8f)),
                        40, default, 0.9f);
                    leak.noGravity = true;
                }
            }
            if (Action == Move.Turn)
            {
                float turnClip = TurnClipTime;
                float previousTurnClip = MathHelper.Clamp(Math.Max(0, previousVisualClock) * TurnPlaybackSpeed, 0f, Rig.Data.Clips["turn_right"].Length);

                if (previousVisualClock < 1 && Clock >= 1)
                {
                    CentipedeEffects.Burst(NPC.Bottom, DustID.Dirt, 0.8f);
                    SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.8f, Pitch = -0.35f }, NPC.Center);
                }
                if (Clock % 18 == 0)
                {
                    CentipedeEffects.Trail(NPC.Bottom + new Vector2(Main.rand.NextFloat(-60f, 60f), -4f), new Vector2(0f, -1.6f), DustID.Dirt, 3);
                }

                if (turnSmash)
                {
                    if (previousTurnClip < 20f && turnClip >= 20f)
                    {
                        SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.95f, Pitch = -0.45f }, Mouth);
                        SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.9f, Pitch = -0.4f }, Mouth);
                    }

                    if (turnClip >= 20f && turnClip < 82f)
                    {
                        CentipedeEffects.Trail(Mouth, new Vector2(0f, -1.2f), DustID.RedTorch, 2);
                        CentipedeEffects.Trail(Mouth, new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), -0.8f), DustID.Bone, 1);
                        Lighting.AddLight(Mouth, 0.55f, 0.16f, 0.12f);
                    }

                    if (turnClip >= 84f && seenTurnSmashSequence != Sequence)
                    {
                        seenTurnSmashSequence = Sequence;
                        Vector2 impactPoint = Mouth;
                        if (TryFloor(Mouth - new Vector2(0f, 48f), 200f, out Vector2 floorHit))
                        {
                            impactPoint = floorHit;
                        }

                        // Three-layer crater burst + lateral ground shockwave jets on the turn-smash touchdown.
                        for (int index = 0; index < 32; index++)
                        {
                            int dustType = DustID.Dirt;
                            if (index % 3 == 0)
                            {
                                dustType = DustID.Stone;
                            }

                            Vector2 velocity = new(Main.rand.NextFloat(-8f, 8f), Main.rand.NextFloat(-9f, -1.8f));
                            Dust debris = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-52f, 52f), -4f),
                                dustType, velocity, 35, default, Main.rand.NextFloat(1.0f, 1.5f));
                            debris.noGravity = index % 2 == 0;
                        }

                        for (int index = 0; index < 18; index++)
                        {
                            int sparkType = DustID.AncientLight;
                            if (index % 2 == 0)
                            {
                                sparkType = DustID.Bone;
                            }

                            Dust spark = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-40f, 40f), -8f),
                                sparkType, new Vector2(Main.rand.NextFloat(-9.5f, 9.5f), Main.rand.NextFloat(-10.5f, -3f)),
                                15, new Color(235, 195, 160), Main.rand.NextFloat(0.6f, 0.95f));
                            spark.noGravity = true;
                        }

                        for (int index = 0; index < 12; index++)
                        {
                            Dust haze = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-48f, 48f), -10f),
                                DustID.Smoke, new Vector2(Main.rand.NextFloat(-3f, 3f), Main.rand.NextFloat(-2f, -0.5f)),
                                145, new Color(95, 72, 62), 0.65f);
                            haze.fadeIn = 1.5f;
                            haze.noGravity = true;
                            haze.noLight = true;
                        }

                        for (int side = -1; side <= 1; side += 2)
                        {
                            for (int jet = 0; jet < 8; jet++)
                            {
                                float offset = side * (16f + jet * 14f);
                                int jetDust = DustID.Dirt;
                                if (jet % 3 == 0)
                                {
                                    jetDust = DustID.Bone;
                                }

                                Dust plume = Dust.NewDustPerfect(impactPoint + new Vector2(offset, -4f),
                                    jetDust,
                                    new Vector2(side * Main.rand.NextFloat(3.5f, 8f), Main.rand.NextFloat(-4.2f, -1.2f)),
                                    40, default, Main.rand.NextFloat(1.0f, 1.4f));
                                plume.noGravity = true;
                            }
                        }

                        CentipedeEffects.GroundEruption(impactPoint, 84f, 1f);
                        UsefulFunctions.ScreenShake(impactPoint, 13f, 22, 6f, 1800f, "AncientCentipedeTurnSmash");
                        SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.95f, Pitch = -0.4f }, impactPoint);
                        SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.9f, Pitch = -0.2f }, impactPoint);
                    }
                }
            }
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
                else if (Action == Move.RearSlam)
                {
                    dust = DustID.RedTorch;
                    if (previousVisualClock < 1 && Clock >= 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.95f, Pitch = -0.45f }, Mouth);
                        SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.85f, Pitch = -0.35f }, Mouth);
                    }
                    CentipedeEffects.Trail(Foot(0), new Vector2(0f, -1.6f), DustID.Bone, 2);
                    // Telegraph: dirt crumbles off the rising chest, the planted middle legs grind into the floor,
                    // and a rumble builds through the apex hang.
                    float rearProgress = Clock / (float)Math.Max(1, tell);
                    if (Main.rand.NextFloat() < 0.35f + rearProgress * 0.5f)
                    {
                        Dust crumble = Dust.NewDustPerfect(WorldPoint(Main.rand.Next(1, 8), Vector2.Zero) + Main.rand.NextVector2Circular(20f, 14f),
                            Main.rand.NextBool(3) ? DustID.Stone : DustID.Dirt, new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), Main.rand.NextFloat(0.5f, 2f)),
                            30, default, Main.rand.NextFloat(1.0f, 1.35f));
                        crumble.noGravity = false;
                    }
                    if (Clock % 3 == 0)
                    {
                        Vector2 planted = Foot(1);
                        Dust grind = Dust.NewDustPerfect(planted + new Vector2(Main.rand.NextFloat(-24f, 24f), -2f), DustID.Dirt,
                            new Vector2(Main.rand.NextFloat(-2.4f, 2.4f), Main.rand.NextFloat(-2.6f, -0.8f)), 40, default, Main.rand.NextFloat(0.95f, 1.25f));
                        grind.noGravity = false;
                    }
                    if (rearProgress > 0.62f && Clock % 10 == 0 && Vector2.Distance(Main.LocalPlayer.Center, NPC.Center) < 1800f)
                    {
                        UsefulFunctions.ScreenShake(NPC.Bottom, 1.5f + 2.5f * rearProgress, 8, 4f, 1600f, "AncientCentipedeRearUp");
                        SoundEngine.PlaySound(SoundID.DD2_ExplosiveTrapExplode with { Volume = 0.22f, Pitch = -0.7f }, NPC.Bottom);
                    }
                }
                else if (Action == Move.TailWhip)
                {
                    dust = DustID.ShadowbeamStaff;
                    if (previousVisualClock < 1 && Clock >= 1)
                    {
                        SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.9f, Pitch = 0.15f }, TailTip);
                    }
                    if (previousVisualClock < tell - 14 && Clock >= tell - 14)
                    {
                        SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.75f, Pitch = 0.3f }, TailTip);
                    }
                    // Strong visual rear-coil telegraph: red/violet sparks along the tail and rising grit underneath.
                    CentipedeEffects.Trail(TailTip, new Vector2(Main.rand.NextFloat(-1.4f, 1.4f), -1.8f), DustID.RedTorch, 2);
                    CentipedeEffects.Trail(SpinePoint(18), new Vector2(0f, -1.4f), DustID.ShadowbeamStaff, 2);
                    if (Clock % 2 == 0)
                    {
                        Dust grit = Dust.NewDustPerfect(
                            new Vector2(TailTip.X + Main.rand.NextFloat(-36f, 36f), NPC.Bottom.Y - 4f),
                            DustID.Dirt,
                            new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-3.4f, -1.2f)),
                            40, default, Main.rand.NextFloat(0.95f, 1.3f));
                        grit.noGravity = false;
                    }
                }
                else if (Action >= Move.FrontClaw && Action <= Move.RearClaw)
                {
                    dust = DustID.RedTorch;
                    if (previousVisualClock < 1 && Clock >= 1)
                    {
                        SoundEngine.PlaySound(SoundID.NPCHit2 with { Volume = 0.85f, Pitch = -0.25f }, source);
                    }
                    if (Action == Move.RearClaw && previousVisualClock < tell - 14 && Clock >= tell - 14)
                    {
                        SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.75f, Pitch = -0.2f }, source);
                    }
                    CentipedeEffects.Trail(source, new Vector2(0f, -1.2f), DustID.Bone, 2);
                }
                else if (Action == Move.Breath)
                {
                    dust = DustID.Wraith;
                    DemonElement.SpawnBreathAccent(DemonTier.Defiled, Mouth, 4, 4, new Vector2(0, -1f), 1.1f);
                }
                CentipedeEffects.Trail(source, new Vector2(0, -0.8f), dust, 2);
                Lighting.AddLight(source, 0.55f, 0.18f, 0.16f);
            }
            if (Action >= Move.Bite && Clock >= tell && Clock < tell + StrikeTicks(Action))
            {
                Lighting.AddLight(ContactPoint(), 0.75f, 0.22f, 0.14f);
            }
            // Heavy upward ground-impact dust burst on FrontClaw, MiddleClaw, and RearClaw leg slams.
            if (Action == Move.RearClaw && rearClawBack && Clock >= tell && Clock < tell + StrikeTicks(Action))
            {
                // Back kick sweep: bone grit and dirt flung off the hind claw along its arc.
                CentipedeEffects.Trail(ContactPoint(), new Vector2(-facing * 2.2f, -1.4f), DustID.Dirt, 3);
            }
            if (Action == Move.RearClaw && rearClawBack && Clock >= tell + StrikeTicks(Action) - 4 && seenClawImpactSequence != Sequence)
            {
                // Back kick ends in the air behind the body: an airborne burst instead of a ground slam.
                seenClawImpactSequence = Sequence;
                Vector2 kickTip = ContactPoint();
                CentipedeEffects.Burst(kickTip, DustID.Bone, 1.2f);
                for (int index = 0; index < 18; index++)
                {
                    Dust clod = Dust.NewDustPerfect(kickTip + Main.rand.NextVector2Circular(18f, 18f), index % 3 == 0 ? DustID.Stone : DustID.Dirt,
                        new Vector2(-facing * Main.rand.NextFloat(2f, 8f), Main.rand.NextFloat(-5f, 1.5f)), 30, default, Main.rand.NextFloat(1.0f, 1.45f));
                    clod.noGravity = false;
                }
                UsefulFunctions.ScreenShake(kickTip, 4f, 10, 5f, 1200f, "AncientCentipedeBackKick");
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.8f, Pitch = -0.35f }, kickTip);
            }
            if (Action >= Move.FrontClaw && Action <= Move.RearClaw && !(Action == Move.RearClaw && rearClawBack) && Clock >= tell + StrikeTicks(Action) - 4 && seenClawImpactSequence != Sequence)
            {
                seenClawImpactSequence = Sequence;
                Vector2 clawImpact = ContactPoint();
                if (TryFloor(clawImpact - new Vector2(0f, 48f), 180f, out Vector2 clawFloor))
                {
                    clawImpact = clawFloor;
                }

                for (int index = 0; index < 20; index++)
                {
                    int dustType = DustID.Dirt;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Stone;
                    }
                    Dust clump = Dust.NewDustPerfect(
                        clawImpact + new Vector2(Main.rand.NextFloat(-44f, 44f), -4f),
                        dustType,
                        new Vector2(Main.rand.NextFloat(-5.5f, 5.5f), Main.rand.NextFloat(-8.8f, -2.2f)),
                        35, default, Main.rand.NextFloat(1.0f, 1.5f));
                    clump.noGravity = index % 2 == 0;
                }

                for (int index = 0; index < 12; index++)
                {
                    int sparkType = DustID.Bone;
                    if (index % 2 == 0)
                    {
                        sparkType = DustID.AncientLight;
                    }
                    Dust spark = Dust.NewDustPerfect(
                        clawImpact + new Vector2(Main.rand.NextFloat(-34f, 34f), -8f),
                        sparkType,
                        new Vector2(Main.rand.NextFloat(-6.5f, 6.5f), Main.rand.NextFloat(-8.5f, -2.5f)),
                        20, new Color(235, 195, 160), Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }

                for (int index = 0; index < 8; index++)
                {
                    Dust haze = Dust.NewDustPerfect(
                        clawImpact + new Vector2(Main.rand.NextFloat(-40f, 40f), -8f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-2.6f, 2.6f), Main.rand.NextFloat(-2.2f, -0.5f)),
                        145, new Color(92, 70, 60), 0.72f);
                    haze.fadeIn = 1.45f;
                    haze.noGravity = true;
                    haze.noLight = true;
                }

                UsefulFunctions.ScreenShake(clawImpact, 6.5f, 12, 5f, 1200f, "AncientCentipedeClawSlam");
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.75f, Pitch = -0.25f }, clawImpact);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.5f, Pitch = -0.5f }, clawImpact);
            }
            if (Action == Move.RearSlam && Clock >= tell + StrikeTicks(Action) - 1 && seenSlamImpactSequence != Sequence)
            {
                seenSlamImpactSequence = Sequence;
                Vector2 impactPoint = slamTarget;
                if (impactPoint == Vector2.Zero)
                {
                    impactPoint = Mouth;
                }
                // Heavy three-layer rubble, bone-spark, and smoke crater burst plus low ground shockwave jets.
                for (int index = 0; index < 36; index++)
                {
                    int dustType = DustID.Dirt;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Stone;
                    }
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-8.5f, 8.5f), Main.rand.NextFloat(-9.5f, -1.8f));
                    Dust debris = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-56f, 56f), -4f),
                        dustType, velocity, 35, default, Main.rand.NextFloat(1.0f, 1.55f));
                    debris.noGravity = index % 2 == 0;
                }
                for (int index = 0; index < 22; index++)
                {
                    int sparkType = DustID.AncientLight;
                    if (index % 2 == 0)
                    {
                        sparkType = DustID.Bone;
                    }
                    Dust spark = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-44f, 44f), -8f),
                        sparkType, new Vector2(Main.rand.NextFloat(-10f, 10f), Main.rand.NextFloat(-11f, -3f)),
                        15, new Color(225, 195, 165), Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }
                for (int index = 0; index < 14; index++)
                {
                    Dust haze = Dust.NewDustPerfect(impactPoint + new Vector2(Main.rand.NextFloat(-52f, 52f), -10f),
                        DustID.Smoke, new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), Main.rand.NextFloat(-2.2f, -0.5f)),
                        145, new Color(95, 72, 62), 0.65f);
                    haze.fadeIn = 1.55f;
                    haze.noGravity = true;
                    haze.noLight = true;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int jet = 0; jet < 10; jet++)
                    {
                        float offset = side * (16f + jet * 14f);
                        Dust plume = Dust.NewDustPerfect(impactPoint + new Vector2(offset, -4f),
                            jet % 3 == 0 ? DustID.Bone : DustID.Dirt,
                            new Vector2(side * Main.rand.NextFloat(3.5f, 8.5f), Main.rand.NextFloat(-4.5f, -1.2f)),
                            40, default, Main.rand.NextFloat(1.0f, 1.45f));
                        plume.noGravity = true;
                    }
                }
                Vector2 eruptionPoint = impactPoint;
                if (TryFloor(impactPoint - new Vector2(0f, 48f), 200f, out Vector2 slamFloor))
                {
                    eruptionPoint = slamFloor;
                }
                CentipedeEffects.GroundEruption(eruptionPoint, 96f, 1.15f);
                UsefulFunctions.ScreenShake(impactPoint, 15f, 26, 6f, 1800f, "AncientCentipedeRearSlam");
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 1f, Pitch = -0.45f }, impactPoint);
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.95f, Pitch = -0.2f }, impactPoint);
            }
            if (release && Action >= Move.Bite)
            {
                CentipedeEffects.Burst(ContactPoint(), DustID.Bone);
                if (Action == Move.TailWhip)
                {
                    SoundEngine.PlaySound(SoundID.Item1 with { Volume = 1f, Pitch = 0.25f }, TailTip);
                    SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.85f, Pitch = -0.15f }, TailTip);
                }
                else
                {
                    SoundEngine.PlaySound(SoundID.Item15 with { Pitch = -0.45f }, ContactPoint());
                }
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
            Array.Clear(partGlow, 0, partGlow.Length);
            float red = 0f;
            int activeTell = AttackTell;
            int activeStrike = StrikeTicks(Action);

            // Glow the exact damaging body parts (head, slamming legs, or tail) during windup AND the full damage window.
            if (Action == Move.Charge && Clock < activeTell + activeStrike)
            {
                red = MathHelper.Clamp(Clock / 40f, 0f, 1f) * (0.82f + 0.18f * MathF.Sin(Clock * 0.2f));
                for (int index = 0; index <= 4; index++)
                {
                    partGlow[index] = red * MathHelper.Lerp(1f, 0.35f, index / 4f);
                }
            }
            else if (Action == Move.Turn && turnSmash && TurnClipTime >= 20f && TurnClipTime < 94f)
            {
                float rampIn = MathHelper.Clamp((TurnClipTime - 20f) / (TurnSmashLiveStart - 20f), 0f, 1f);
                float rampOut = MathHelper.Clamp((94f - TurnClipTime) / 10f, 0f, 1f);
                float intensity = rampIn * rampOut * 0.65f;
                if (TurnClipTime >= TurnSmashLiveStart && TurnClipTime < TurnSmashLiveEnd)
                {
                    // Live: full burn on every damaging part, pulsing like the ramming charge.
                    intensity = (0.85f + 0.15f * MathF.Sin(Clock * 0.3f)) * rampOut;
                }

                // Glow both the head/front neck AND both front legs to telegraph their shared damage window.
                for (int index = 0; index <= 4; index++)
                {
                    partGlow[index] = intensity * MathHelper.Lerp(1f, 0.4f, index / 4f);
                }
                for (int index = 25; index <= 30; index++)
                {
                    partGlow[index] = intensity * 0.95f;
                }
            }
            else if (Action >= Move.Bite && (closingDistance || Clock < activeTell + activeStrike + 4))
            {
                bool liveWindow = !closingDistance && Clock >= activeTell && Clock < activeTell + activeStrike + 4;
                float pulse = MathHelper.Clamp((Clock + 8f) / Math.Max(16f, activeTell * 0.6f), 0f, 1f) * (0.6f + 0.15f * MathF.Sin(Clock * 0.25f));
                if (liveWindow)
                {
                    pulse = 0.95f;
                }

                if (Action == Move.Bite || Action == Move.Lunge || Action == Move.RearSlam || Action == Move.Breath)
                {
                    for (int index = 0; index <= 4; index++)
                    {
                        partGlow[index] = pulse * MathHelper.Lerp(1f, 0.3f, index / 4f);
                    }
                    if (Action == Move.RearSlam)
                    {
                        for (int index = 25; index <= 30; index++)
                        {
                            partGlow[index] = pulse * 0.65f;
                        }
                    }
                }
                else if (Action >= Move.FrontClaw && Action <= Move.RearClaw)
                {
                    int station = (int)Action - (int)Move.FrontClaw;
                    int nearUpper = Rig.Data.Limbs[station * 2].Upper;
                    int farUpper = Rig.Data.Limbs[station * 2 + 1].Upper;
                    for (int offset = 0; offset < 3; offset++)
                    {
                        partGlow[nearUpper + offset] = pulse;
                        partGlow[farUpper + offset] = pulse * 0.35f;
                    }
                }
                else if (Action == Move.TailWhip)
                {
                    for (int index = 21; index <= 24; index++)
                    {
                        partGlow[index] = pulse;
                    }
                    for (int index = 16; index <= 20; index++)
                    {
                        partGlow[index] = pulse * MathHelper.Lerp(0.35f, 0.85f, (index - 16) / 4f);
                    }
                }
                else if (Action == Move.Spikes)
                {
                    for (int index = 1; index <= 19; index++)
                    {
                        partGlow[index] = pulse * 0.65f;
                    }
                }
            }
            else if (Action == Move.Leap && (Clock >= 20 || LandingActive))
            {
                float leapGlow = 0.55f;
                if (LandingActive)
                {
                    leapGlow = 0.92f;
                }
                int nearUpper = Rig.Data.Limbs[landingFoot * 2].Upper;
                int farUpper = Rig.Data.Limbs[landingFoot * 2 + 1].Upper;
                for (int offset = 0; offset < 3; offset++)
                {
                    partGlow[nearUpper + offset] = leapGlow;
                    partGlow[farUpper + offset] = leapGlow * 0.7f;
                }
            }
            float clip = float.MaxValue;
            if (Action == Move.Emerging)
            {
                clip = hole.Y + 4f;
            }
            for (int index = 0; index < afterimages.Count; index++)
            {
                AfterimageSnapshot ghost = afterimages[index];
                float fade = MathHelper.Clamp(1f - ghost.Age / (float)ghost.MaxAge, 0f, 1f);
                Color ghostColor = new Color(ghost.Tint.R, ghost.Tint.G, ghost.Tint.B, 0) * (fade * 0.36f);
                Rig.DrawAfterimage(spriteBatch, ghost.Root, ghost.Facing, ghost.Positions, ghost.Angles, ghost.Projections, ghostColor);
            }
            Rig.Draw(spriteBatch, NPC.Bottom, facing, drawColor, red, alpha, clip, partFlash, partGlow);
            if (IsCollapsed && rebuildAfterCollapse && Clock >= BoneRestTicks)
            {
                EarthFiendLich owner = Owner;
                if (owner != null)
                {
                    float tetherRamp = MathHelper.Clamp((Clock - BoneRestTicks) / 24f, 0f, 1f);
                    float tetherFade = MathHelper.Clamp((BoneRestTicks + BoneRattleTicks + ReassemblyTicks - Clock) / 20f, 0f, 1f);
                    CentipedeEffects.DrawTether(spriteBatch, owner.StaffHead, corpseRoot - new Vector2(0f, 60f), Clock, tetherRamp * tetherFade);
                }
            }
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
            bool requestTurnSmash = name.Equals("TurnSmash", StringComparison.OrdinalIgnoreCase);
            if (requestTurnSmash)
            {
                name = "Turn";
            }
            if (IsCollapsed || Action == Move.Emerging || !Enum.TryParse(name, true, out Move move) || move == Move.Collapse || move == Move.Emerging)
            {
                return "Moves: " + string.Join(", ", Enum.GetNames<Move>()) + ", TurnSmash";
            }
            Player target = Main.player[NPC.target];
            lockedAim = (target.Center - Mouth).SafeNormalize(new Vector2(facing, 0));
            launchVelocity = new Vector2(facing * 20f, 0f);
            chargeEndX = target.Center.X + facing * 340f;
            slamTarget = ResolveSlamTarget(target);
            breathStart = target.Center + new Vector2(0f, 90f);
            breathEnd = target.Center - new Vector2(0f, 220f);
            if (move == Move.Leap)
            {
                if (!PlanLeap(target, out leapTarget, out landingFoot, out launchVelocity))
                {
                    return "No clear forward landing for any foot pair.";
                }
            }
            if (move == Move.Turn)
            {
                turnTravelScale = PlanTurnTravel();
                turnSmash = requestTurnSmash;
            }
            Enter(move);
            rest = 300;
            if (requestTurnSmash)
            {
                return "Started TurnSmash.";
            }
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
            owner.OnBoneHit((int)NPC.ai[1], projectile.Center, hit.HitDirection);
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            AncientCentipede owner = Owner;
            if (owner != null)
            {
                owner.NPC.immune[player.whoAmI] = Math.Max(owner.NPC.immune[player.whoAmI], NPC.immune[player.whoAmI]);
                owner.OnBoneHit((int)NPC.ai[1], player.Center, hit.HitDirection);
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
            Projectile.timeLeft = 240;
        }

        public override bool ShouldUpdatePosition() => false;

        public override void AI()
        {
            AncientCentipede owner = Owner;
            bool ended = owner == null;
            if (owner != null)
            {
                ended = owner.Clock >= owner.AttackTell + AncientCentipede.StrikeTicks(owner.Action);
                if (owner.Action == AncientCentipede.Move.RearSlam)
                {
                    ended = owner.Clock >= owner.AttackTell + AncientCentipede.StrikeTicks(owner.Action) + 4;
                }
                if (owner.Action == AncientCentipede.Move.Turn)
                {
                    ended = !owner.IsTurnSmashing || owner.TurnClipTime >= AncientCentipede.TurnSmashLiveEnd;
                }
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
                if (owner.Action == AncientCentipede.Move.Charge || owner.IsTurnSmashing)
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
            if (owner != null && owner.Action == AncientCentipede.Move.RearSlam)
            {
                return !owner.IsCollapsed && owner.Sequence == (int)Projectile.ai[2]
                    && owner.Clock >= owner.AttackTell + 2
                    && owner.Clock < owner.AttackTell + AncientCentipede.StrikeTicks(owner.Action) + 4;
            }
            if (owner != null && owner.Action == AncientCentipede.Move.Turn)
            {
                return !owner.IsCollapsed && owner.Sequence == (int)Projectile.ai[2]
                    && owner.IsTurnSmashing
                    && owner.TurnClipTime >= AncientCentipede.TurnSmashLiveStart
                    && owner.TurnClipTime < AncientCentipede.TurnSmashLiveEnd;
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
            if (Owner != null && Owner.Action == AncientCentipede.Move.RearSlam)
            {
                float slamCollision = 0f;
                if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), previous, Projectile.Center, 56f, ref slamCollision))
                {
                    return true;
                }
                if (Owner.Clock >= Owner.AttackTell + AncientCentipede.StrikeTicks(Owner.Action) - 1)
                {
                    Vector2 nearest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
                    return Vector2.DistanceSquared(nearest, Projectile.Center) <= 110f * 110f
                        && Collision.CanHitLine(Projectile.Center - new Vector2(0f, 20f), 1, 1, targetHitbox.Center.ToVector2(), 1, 1);
                }
                return false;
            }
            if (Owner != null && Owner.Action == AncientCentipede.Move.Turn && Owner.IsTurnSmashing)
            {
                float turnSmashCollision = 0f;
                if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), previous, Projectile.Center, 56f, ref turnSmashCollision))
                {
                    return true;
                }

                // Both front legs share the Turn-Smash damage window alongside the plunging head.
                Vector2 nearHip = Owner.WorldPoint(28, Vector2.Zero);
                Vector2 nearKnee = Owner.WorldPoint(29, Vector2.Zero);
                Vector2 nearFoot = Owner.WorldPoint(30, new Vector2(-40f, 16f));
                Vector2 farHip = Owner.WorldPoint(25, Vector2.Zero);
                Vector2 farKnee = Owner.WorldPoint(26, Vector2.Zero);
                Vector2 farFoot = Owner.WorldPoint(27, new Vector2(-40f, 16f));
                float legHit = 0f;
                if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), nearHip, nearKnee, 34f, ref legHit)
                    || Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), nearKnee, nearFoot, 38f, ref legHit)
                    || Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), farHip, farKnee, 34f, ref legHit)
                    || Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), farKnee, farFoot, 38f, ref legHit))
                {
                    return true;
                }

                if (Owner.TurnClipTime >= 82f)
                {
                    Vector2 nearest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
                    return Vector2.DistanceSquared(nearest, Projectile.Center) <= 110f * 110f
                        && Collision.CanHitLine(Projectile.Center - new Vector2(0f, 20f), 1, 1, targetHitbox.Center.ToVector2(), 1, 1);
                }
                return false;
            }
            if (Owner != null && Owner.Action == AncientCentipede.Move.TailWhip)
            {
                float tailCollision = 0f;
                return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), previous, Projectile.Center, 54f, ref tailCollision);
            }
            float collision = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), previous, Projectile.Center, ContactWidth, ref collision);
        }

        // Knockback distance in tiles per melee move: light jabs 5, heavy slams 10.
        static float KnockbackTiles(AncientCentipede owner)
        {
            if (owner.IsTurnSmashing)
            {
                return 9f;
            }
            return owner.Action switch
            {
                AncientCentipede.Move.Bite => 5f,
                AncientCentipede.Move.FrontClaw => 5f,
                AncientCentipede.Move.MiddleClaw => 6f,
                AncientCentipede.Move.RearClaw => 6f,
                AncientCentipede.Move.Lunge => 7f,
                AncientCentipede.Move.TailWhip => 8f,
                AncientCentipede.Move.Leap => 8f,
                AncientCentipede.Move.Charge => 9f,
                AncientCentipede.Move.RearSlam => 10f,
                _ => 6f,
            };
        }

        // Runs on the hit player's own client (player velocity is client-owned).
        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            AncientCentipede owner = Owner;
            if (owner == null)
            {
                return;
            }
            int direction = Math.Sign(target.Center.X - Projectile.Center.X);
            if (direction == 0)
            {
                direction = Math.Sign(target.Center.X - owner.NPC.Center.X);
            }
            if (direction == 0)
            {
                direction = 1;
            }
            target.GetModPlayer<CentipedeKnockbackPlayer>().Launch(direction, KnockbackTiles(owner));
        }

        public override void OnKill(int timeLeft)
        {
            CentipedeEffects.Burst(Projectile.Center, DustID.Bone, 0.5f);
        }

        public override bool PreDraw(ref Color lightColor) => false;
    }

    /// <summary>
    /// The Ancient Centipede's melee hits shove the player a fixed number of tiles: horizontal speed is held for
    /// ShoveTicks (overriding input and air drag) with a small hop, and stops early against a wall. It ignores
    /// knockback immunity on purpose: these are heavy boss blows.
    /// </summary>
    public sealed class CentipedeKnockbackPlayer : ModPlayer
    {
        const int ShoveTicks = 14;
        int shoveTicks;
        float shoveSpeed;

        public void Launch(int direction, float tiles)
        {
            shoveTicks = ShoveTicks;
            shoveSpeed = direction * tiles * 16f / ShoveTicks;
            Player.velocity.X = shoveSpeed;
            Player.velocity.Y = Math.Min(Player.velocity.Y, -4.5f);
        }

        public override void PreUpdateMovement()
        {
            if (shoveTicks <= 0)
            {
                return;
            }
            if (Player.dead || !Player.active)
            {
                shoveTicks = 0;
                return;
            }
            shoveTicks--;
            Player.velocity.X = shoveSpeed;
            // Hit a wall: the shove ends there instead of grinding against it.
            if (Collision.SolidCollision(Player.position + new Vector2(Math.Sign(shoveSpeed) * 4f, 0f), Player.width, Player.height - 4))
            {
                shoveTicks = 0;
            }
        }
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
            // Unload runs on a worker thread; dispose on the main thread.
            Texture2D old = light;
            light = null;
            if (old != null)
            {
                Main.QueueMainThreadAction(() => old.Dispose());
            }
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

        /// <summary>
        /// Heavy ground eruption for the stomps: arcing gravity clods of the actual floor material thrown up
        /// and outward, a tall central geyser, ground-skimming shock jets, and a low settling dust skirt.
        /// </summary>
        internal static void GroundEruption(Vector2 floor, float halfWidth, float strength = 1f)
        {
            if (Main.dedServ)
            {
                return;
            }
            // Sample the floor tile so the clods match the ground (dirt, stone, mud, sand...).
            int tileX = (int)(floor.X / 16f);
            int tileY = (int)((floor.Y + 4f) / 16f);
            bool hasTile = WorldGen.InWorld(tileX, tileY, 2) && Main.tile[tileX, tileY].HasTile && Main.tileSolid[Main.tile[tileX, tileY].TileType];

            int clods = (int)(70 * strength);
            for (int index = 0; index < clods; index++)
            {
                float spread = Main.rand.NextFloat(-1f, 1f);
                Vector2 spawn = floor + new Vector2(spread * halfWidth, -2f);
                // Outer clods fly wider and flatter, inner clods higher.
                Vector2 velocity = new Vector2(spread * Main.rand.NextFloat(3f, 9.5f), -Main.rand.NextFloat(4.5f, 13f) * (1.15f - Math.Abs(spread) * 0.45f)) * strength;
                Dust clod;
                if (hasTile && index % 2 == 0)
                {
                    int made = WorldGen.KillTile_MakeTileDust(tileX + Main.rand.Next(-2, 3), tileY, Main.tile[tileX, tileY]);
                    clod = Main.dust[made];
                    clod.position = spawn;
                    clod.velocity = velocity;
                    clod.scale = Main.rand.NextFloat(1.05f, 1.6f);
                }
                else
                {
                    int type = DustID.Dirt;
                    if (index % 5 == 1)
                    {
                        type = DustID.Stone;
                    }
                    else if (index % 7 == 3)
                    {
                        type = DustID.Mud;
                    }
                    clod = Dust.NewDustPerfect(spawn, type, velocity, 20, default, Main.rand.NextFloat(1.1f, 1.7f));
                }
                clod.noGravity = false;
            }

            // Central geyser column.
            for (int index = 0; index < (int)(26 * strength); index++)
            {
                Dust geyser = Dust.NewDustPerfect(floor + new Vector2(Main.rand.NextFloat(-18f, 18f), -2f), DustID.Dirt,
                    new Vector2(Main.rand.NextFloat(-1.6f, 1.6f), -Main.rand.NextFloat(9f, 16f)) * strength, 10, default, Main.rand.NextFloat(1.2f, 1.8f));
                geyser.noGravity = false;
            }

            // Ground-skimming shock jets racing out along the floor.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int jet = 0; jet < (int)(16 * strength); jet++)
                {
                    Dust skim = Dust.NewDustPerfect(floor + new Vector2(side * Main.rand.NextFloat(8f, halfWidth), -3f),
                        jet % 4 == 0 ? DustID.Stone : DustID.Dirt,
                        new Vector2(side * Main.rand.NextFloat(6f, 13f), -Main.rand.NextFloat(0.6f, 2.8f)), 30, default, Main.rand.NextFloat(1.0f, 1.45f));
                    skim.noGravity = true;
                }
            }

            // Low brown dust skirt that hangs and settles.
            for (int index = 0; index < (int)(22 * strength); index++)
            {
                Dust skirt = Dust.NewDustPerfect(floor + new Vector2(Main.rand.NextFloat(-halfWidth * 1.3f, halfWidth * 1.3f), -6f), DustID.Smoke,
                    new Vector2(Main.rand.NextFloat(-3.5f, 3.5f), -Main.rand.NextFloat(0.4f, 2f)), 120, new Color(120, 92, 66), 1.1f);
                skirt.fadeIn = 1.8f;
                skirt.noGravity = true;
                skirt.noLight = true;
            }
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

        internal static void DrawTether(SpriteBatch batch, Vector2 staffOrigin, Vector2 boneGoal, int clock, float strength)
        {
            if (strength <= 0.01f)
            {
                return;
            }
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
            Vector2 archMid = Vector2.Lerp(staffOrigin, boneGoal, 0.5f) - new Vector2(0f, 110f);
            const int beadCount = 12;
            for (int index = 0; index < beadCount; index++)
            {
                float progress = ((index / (float)beadCount) + clock * 0.018f) % 1f;
                Vector2 first = Vector2.Lerp(staffOrigin, archMid, progress);
                Vector2 second = Vector2.Lerp(archMid, boneGoal, progress);
                Vector2 worldPos = Vector2.Lerp(first, second, progress);
                float edgeFade = MathF.Sin(progress * MathHelper.Pi);
                float pulse = 0.75f + 0.25f * MathF.Sin(clock * 0.14f + index * 0.7f);
                Color outer = new Color(150, 40, 240, 0) * (strength * edgeFade * 0.75f);
                Color core = new Color(230, 175, 255, 0) * (strength * edgeFade * 0.65f);
                batch.Draw(light, worldPos - Main.screenPosition, null, outer, 0f, origin, 0.85f * pulse, SpriteEffects.None, 0f);
                batch.Draw(light, worldPos - Main.screenPosition, null, core, 0f, origin, 0.35f * pulse, SpriteEffects.None, 0f);
            }
            batch.Draw(light, boneGoal - Main.screenPosition, null, new Color(165, 50, 245, 0) * (strength * 0.8f), 0f, origin, new Vector2(2.2f, 1.4f), SpriteEffects.None, 0f);
        }
    }
}
