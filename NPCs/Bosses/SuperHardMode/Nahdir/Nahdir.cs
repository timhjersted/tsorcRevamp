using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Projectiles.Enemy.Lich;
using tsorcRevamp.Utilities;
using tsorcRevamp.Systems;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir.AncientCentipede;
using CentipedeNPC = tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir.AncientCentipede.AncientCentipede;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir
{
    [AutoloadBossHead]
    [LegacyName("EarthFiendLich")]
    public class Nahdir : ModNPC, IStaggerable, IDebugAttackLabel
    {
        public enum Move : byte
        {
            Neutral, Lance, Skulls, Wheel, Step, Reaping, Fault, Crag, Tombfall,
            Takeoff, Landing, PhaseCue, Stagger, Rain, Death, SummonCentipede, FlankVolley, StaffDash,
            Underhand, Overhand, FlameCombo, FireWaveSlam, LandingStep
        }

        public const int WheelSkulls = 16;
        public const int WheelTeleportTicks = 30;
        public const int LanceSetCount = 4;
        public const int LanceSetInterval = 42;
        public const int FireWaveSlamTell = 48;
        public const int FireWaveSlamPressureTell = 40;
        public const int FireWaveSlamStrikeTicks = 8;
        public const float SweepPushSpeed = 12.5f;
        // Ground covered by a staff sweep's push-in (the old 12.5 px/tick over ~12 push ticks).
        public const float SweepPushDistance = SweepPushSpeed * 12f;
        public const float UnderhandExtraPush = 6f * 16f;          // Underhand: +6 tiles
        public const float OverhandPushScale = 3f;                 // Overhand: 3x push-in
        public const float FlameComboOpenerPushScale = 4f;         // Flame Combo opening swing: 4x push-in
        // Reaping Low Sweep push-in: 16 live ticks at 19 px/tick, ~19 tiles, so the low sweep carries him past the player.
        public const float ReapingPushSpeed = 19f;
        // Low flame trail the reaping sweep leaves along the floor: short enough to jump over.
        public const float ReapingTrailHeight = 34f;
        public const int ReapingTrailOvershoot = 4;   // extra flame columns laid past where the sweep ends
        public const float SlamLurchSpeed = 11f;
        public const int SkullPassTell = 60;
        public const int SkullPassInterval = 20;
        public const int SkullPassCount = 8;
        public const int FlankFirstVolley = 48;
        public const int FlankTravelStart = 84;
        public const int FlankTravelTicks = 120;
        public const int FlankSecondVolley = 252;
        public const int TeleportTell = 60;
        private const float TakeoffRise = 160f;
        private const int LandingStallTicks = 30;
        public const int CataclysmMeteorCount = 12;
        public const int DashTell = 60;
        public const int DashTicks = 120;
        public const float DashSpeed = 24f;
        // No sprinting to close the gap: when a melee move starts out of reach he walks in calmly with the staff
        // thrust at the player while a gale drags them toward him (TickWindPull), until a swing plus its push-in reaches.
        public const float PullWalkSpeed = 2.2f;
        public const int PullMaxTicks = 150;        // give up after 2.5s and only swing if it can connect
        // Every RestEveryAttacks attacks he takes a breather: lands if flying, then walks toward the player for RestTicks.
        public const int RestEveryAttacks = 3;
        public const int RestTicks = 90;
        const float PullRadius = 1000f;
        const float PullDeadzone = 70f;
        const float PullAccel = 0.3f;
        const float PullMaxSpeed = 5.5f;
        // A swing released out of the wind pull homes its push-in on the player's live position, so walking or
        // dashing away during the tell doesn't escape it: only a roll (or a jump) does. See PullSwingVelocity.
        public const int PullSwingLead = 20;          // ticks before the staff goes live that the push-in starts
        const float PullSwingStandoff = 80f;          // px between centers he drives to, well inside MeleeSwingReach
        const float PullSwingMaxSpeed = 60f;          // px/tick; only a long gap plus a fast runner gets near it
        const float PullSwingMaxPush = 700f;          // px he can cover; gates the swing when the pull times out
        public const int SweepTicks = 16;
        public const int FaultTell = 52;
        // Horizontal staff reach from the shoulder, used to skip swings at air.
        // He keeps the idle (head-end) grip for melee too, so reach is ~94px shorter than the old butt-end grip.
        public const float MeleeSwingReach = 125f;
        public const float FlameBladeLength = 120f;
        private const int FlameBladeSprites = 16;
        // Fraction of max life at which he stops to summon the Ancient Centipede.
        public const float CentipedeSummonHealth = 0.65f;
        public bool IsStaffSweep => Action == Move.Underhand || Action == Move.Overhand || Action == Move.FlameCombo;
        bool IsMeleeGrip => IsStaffSweep || Action == Move.StaffDash || Action == Move.Reaping || Action == Move.FireWaveSlam;
        public bool IsPressuring => pressureAttacks > 0 || surgeAttack;

        public Move Action { get; private set; }
        public int Clock { get; private set; }
        public int EncounterSerial { get; private set; }
        public bool EncounterEnding { get; private set; }
        public float DebugLabelRise => 80f;
        public string DebugAttackLabel
        {
            get
            {
                string label = Action switch
                {
                    Move.Neutral => airborne ? "Hover (Idle)" : "Ground (Idle)",
                    Move.Lance => "Fire Lance Barrage",
                    Move.Skulls => "Skull Pass",
                    Move.Wheel => "Skull Wheel",
                    Move.Step => "Teleport Step",
                    Move.Reaping => "Reaping Low Sweep",
                    Move.Fault => "Seismic Fissure",
                    Move.Crag => "Ceiling Crag",
                    Move.Tombfall => "Tombfall Pulse",
                    Move.Takeoff => "Takeoff",
                    Move.Landing => "Landing",
                    Move.LandingStep => "Landing (Teleport)",
                    Move.PhaseCue => "Phase Transition",
                    Move.Stagger => "Staggered",
                    Move.Rain => "Cinder Cataclysm",
                    Move.Death => "Death",
                    Move.SummonCentipede => "Summon Ancient Centipede",
                    Move.FlankVolley => "Flank Fire Volley",
                    Move.StaffDash => "Flaming Staff Dash",
                    Move.Underhand => "Underhand Staff Sweep",
                    Move.Overhand => "Overhand Staff Sweep",
                    Move.FlameCombo => "Flame Sweep Combo",
                    Move.FireWaveSlam => "Fire Wave Slam",
                    _ => DebugLabels.Humanize(Action.ToString())
                };

                if (Action == Move.Wheel)
                {
                    if (wheelStage == 1)
                    {
                        label = "Skull Wheel (Flank Teleport)";
                    }
                    else if (wheelStage == 2)
                    {
                        label = "Skull Wheel (Follow-Up)";
                    }
                }

                if (Action == Move.Step && stepAmbush)
                {
                    label = "Teleport Ambush";
                }
                else if (Action == Move.Step)
                {
                    label = "Teleport Step + Cinder Comet Cast";
                }

                if (Action != Move.Neutral && surgeAttack)
                {
                    label += " [Pressure]";
                }

                // Hazards that outlive the move that cast them, so the readout doesn't fall back to "Idle" while they're live.
                int comets = ActiveVesselCount();
                if (comets > 0)
                {
                    label += comets > 1 ? $" + Cinder Comet x{comets}" : " + Cinder Comet";
                }
                if (cragChainLeft > 0)
                {
                    label += $" + Crag Chain ({cragChainLeft} left)";
                }

                return label;
            }
        }
        public Vector2 StaffHead => rig.Point("Staff", new Vector2(16, 18), NPC.Bottom, facing);
        public Vector2 StaffButt => rig.Point("Staff", new Vector2(20, 174), NPC.Bottom, facing);
        private Vector2 FlameBladeTip => rig.Point("Staff", new Vector2(16f, NahdirRig.StaffHeadY - FlameBladeLength), NPC.Bottom, facing);
        public Vector2 Mark => mark;
        public bool StaffDamageActive
        {
            get
            {
                if (IsStaffSweep)
                {
                    GetSweep(out float angle, out float extension, out bool armed, out int release);
                    return armed;
                }
                if (Action == Move.StaffDash)
                {
                    return Clock >= DashTell && Clock < DashTell + DashTicks && !dashStopped;
                }
                if (Action == Move.FireWaveSlam)
                {
                    int slamTell = FireWaveSlamTell;
                    if (surgeAttack)
                    {
                        slamTell = FireWaveSlamPressureTell;
                    }
                    return Clock >= slamTell && Clock < slamTell + FireWaveSlamStrikeTicks;
                }
                return Action == Move.Reaping && Clock >= 49 && Clock < 61;
            }
        }
        public bool AllowsServantAttack => Action != Move.SummonCentipede && Action != Move.Death && Action != Move.PhaseCue
            && Action != Move.Stagger && !IsStaffSweep && Action != Move.StaffDash && Action != Move.FireWaveSlam;
        static int nextSerial;
        NahdirRig rig;
        NPCDespawnHandler despawn;
        readonly List<Move> bag = new();
        readonly int[] cooldowns = new int[Enum.GetValues<Move>().Length];
        int pressureAttacks;
        int pressureWindow;
        int pressureCooldown = 420;
        int pressureSerial;
        int seenPressureSerial;
        bool surgeAttack;
        bool sweepAdvancing;
        bool meleeRushing;
        float reapTrailX = float.NaN;
        int meleeRushTicks;
        bool stepAmbush;
        byte wheelStage;
        // Ceiling Crag chain: extra slabs keep dropping on the player while Lich carries on attacking.
        public const int CragChainInterval = 90;
        public const int CragChainTell = 72;

        // Real Expert damage per hit, before defense. Spawn with ExpertDamage.Projectile(...); contact via ExpertDamage.Contact.
        // Children that pass Projectile.damage on (fire-wave columns, spike chunks) inherit the scaling automatically.
        public const int DamageContact = 0;          // the body never hurts; only attacks do
        public const int DamageCrag = 190;
        public const int DamageSweepStrike = 210;
        public const int DamageSlamStrike = 240;
        public const int DamageDashStrike = 210;
        public const int DamageReapingStrike = 180;
        public const int DamageReapingTrail = 120;
        public const int DamageFireWave = 160;
        public const int DamageFissureSpike = 180;
        public const int DamageFlankSpike = 160;
        public const int DamageTombfallPulse = 260;
        public const int DamageMeteor = 180;
        public const int DamageFireLance = 160;
        public const int DamageFlankVolley = 160;
        public const int DamageIchorRain = 160;
        public const int DamageCometContact = 150;
        public const int DamageCometShard = 150;
        public const int DamageSkull = 200;
        public const int DamageShadowflame = 200;
        int cragChainLeft;
        int cragChainTimer;
        float gripSlide = NahdirRig.CastGripSlide;
        float pullPose; // 0-1 blend of the staff-thrust pose while wind-pulling (client-side visual)
        int attacksSinceRest; // server: attacks since the last forced breather
        bool restPending;     // server: the next grounded Neutral gets the RestTicks breather
        float hitFlash;
        readonly List<NahdirRig.Snapshot> afterimages = new();
        Vector2 previousSweepHead;
        Vector2 previousBladeTip;
        int flameClock;
        readonly List<(Vector2 Point, float Rotation, int Birth)> sweepFlames = new();
        readonly LichEncounterTelemetry telemetry = new();
        readonly List<Vector2> flightPath = new();
        Vector2 flightWaypoint;
        Vector2 plannedFlightGoal;
        int flightReplan;
        // Only the authority chooses another route. Clients follow the synced destination and waypoint.
        Vector2 landingCheckpoint;
        int landingProgressTick;
        bool landingRetried;
        int groundBlocked;
        int dashDirection;
        bool dashStopped;
        string navigationReason = "spawn";
        Vector2 aim;
        Vector2 mark;
        Vector2 destination;
        Vector2 previousFeet;
        Vector2 anchor;
        Vector2 hoverGoal;
        Vector2 passStart;
        Vector2 passControl;
        Vector2 passEnd;
        int hoverSide = -1;
        int hoverClock;
        bool passReady;
        bool airborne;
        int phase = 1;
        int facing = -1;
        int actionsInMode;
        int flightTicks;
        int wait = 90;
        int fired;
        int sequence;
        int seenSequence = -1;
        int previousVisualClock;
        int seenTeleportSequence = -1;
        Move seenAction;
        int jumpClock = -1;
        float stride;
        float lastBodyX;
        bool initialized;
        bool centipedeSummoned;
        int centipedeSlot = -1;
        Vector2 summonGround;
        string SummonScene => "NahdirCentipede:" + EncounterSerial;

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = 8;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.MustAlwaysDraw[Type] = true;
        }

        public override void SetDefaults()
        {
            NPC.width = 88;
            NPC.height = 180;
            NPC.lifeMax = 350000;
            ExpertDamage.Contact(NPC, DamageContact);
            NPC.defense = 82;
            NPC.value = 600000;
            NPC.npcSlots = 10;
            NPC.rarity = 35;
            NPC.boss = true;
            NPC.aiStyle = -1;
            NPC.scale = 1f;
            NPC.knockBackResist = 0.15f;
            NPC.lavaImmune = true;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath6;
            despawn = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.Nahdir.DespawnHandler"), Color.DarkGreen, DustID.GreenFairy);
            rig = new NahdirRig(Mod);
            // Poise tuning belongs to GlobalNPC.PopulatePoiseProfiles; a break cancels unreleased casts.
            // He stays staggered a second longer than the 3s boss default.
            tsorcRevampGlobalNPC poise = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            poise.StaggerDurationTicks = tsorcRevampGlobalNPC.BossStaggerDurationTicks + 60;
            poise.PoiseBreakCooldownTicks = poise.StaggerDurationTicks + 240;
        }

        public override void Unload()
        {
            NahdirRig.Unload();
            nextSerial = 0;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)Action);
            writer.Write(Clock);
            writer.Write(EncounterSerial);
            writer.Write(EncounterEnding);
            writer.Write(sequence);
            writer.Write(fired);
            writer.Write((byte)phase);
            writer.Write((sbyte)facing);
            writer.Write(airborne);
            writer.Write(actionsInMode);
            writer.Write(flightTicks);
            writer.Write(wait);
            writer.Write(stride);
            writer.Write(jumpClock);
            writer.WriteVector2(aim);
            writer.WriteVector2(mark);
            writer.WriteVector2(destination);
            writer.WriteVector2(anchor);
            writer.Write(centipedeSummoned);
            writer.Write(centipedeSlot);
            writer.WriteVector2(summonGround);
            writer.WriteVector2(hoverGoal);
            writer.WriteVector2(passStart);
            writer.WriteVector2(passControl);
            writer.WriteVector2(passEnd);
            writer.Write(hoverSide);
            writer.Write(hoverClock);
            writer.Write(passReady);
            writer.WriteVector2(flightWaypoint);
            writer.Write(dashDirection);
            writer.Write(dashStopped);
            writer.Write(pressureAttacks);
            writer.Write(pressureWindow);
            writer.Write(pressureCooldown);
            writer.Write(pressureSerial);
            writer.Write(surgeAttack);
            writer.Write(sweepAdvancing);
            writer.Write(meleeRushing);
            writer.Write(meleeRushTicks);
            writer.Write(stepAmbush);
            writer.Write(wheelStage);
            writer.Write(cragChainLeft);
            writer.Write(cragChainTimer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Action = (Move)reader.ReadByte();
            Clock = reader.ReadInt32();
            EncounterSerial = reader.ReadInt32();
            EncounterEnding = reader.ReadBoolean();
            sequence = reader.ReadInt32();
            fired = reader.ReadInt32();
            phase = reader.ReadByte();
            facing = reader.ReadSByte();
            airborne = reader.ReadBoolean();
            actionsInMode = reader.ReadInt32();
            flightTicks = reader.ReadInt32();
            wait = reader.ReadInt32();
            stride = reader.ReadSingle();
            jumpClock = reader.ReadInt32();
            aim = reader.ReadVector2();
            mark = reader.ReadVector2();
            destination = reader.ReadVector2();
            anchor = reader.ReadVector2();
            centipedeSummoned = reader.ReadBoolean();
            centipedeSlot = reader.ReadInt32();
            summonGround = reader.ReadVector2();
            hoverGoal = reader.ReadVector2();
            passStart = reader.ReadVector2();
            passControl = reader.ReadVector2();
            passEnd = reader.ReadVector2();
            hoverSide = reader.ReadInt32();
            hoverClock = reader.ReadInt32();
            passReady = reader.ReadBoolean();
            flightWaypoint = reader.ReadVector2();
            dashDirection = reader.ReadInt32();
            dashStopped = reader.ReadBoolean();
            pressureAttacks = reader.ReadInt32();
            pressureWindow = reader.ReadInt32();
            pressureCooldown = reader.ReadInt32();
            pressureSerial = reader.ReadInt32();
            surgeAttack = reader.ReadBoolean();
            sweepAdvancing = reader.ReadBoolean();
            meleeRushing = reader.ReadBoolean();
            meleeRushTicks = reader.ReadInt32();
            stepAmbush = reader.ReadBoolean();
            wheelStage = reader.ReadByte();
            cragChainLeft = reader.ReadInt32();
            cragChainTimer = reader.ReadInt32();
            previousFeet = NPC.Bottom;
            lastBodyX = NPC.position.X;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return false;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override void FindFrame(int frameHeight)
        {
            NPC.spriteDirection = facing;
            NPC.rotation = 0f;
            NPC.frame.Y = 0;
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (Main.dedServ)
            {
                return;
            }

            hitFlash = 1f;
            for (int index = 0; index < 5; index++)
            {
                int dustType = DustID.Bone;
                if (phase >= 2 && index % 2 == 0)
                {
                    dustType = DustID.Torch;
                }

                Vector2 velocity = new(hit.HitDirection * Main.rand.NextFloat(1.8f, 5.2f), Main.rand.NextFloat(-4.2f, -0.8f));
                Dust spark = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(26f, 44f), dustType, velocity, 35, default, Main.rand.NextFloat(0.95f, 1.35f));
                spark.noGravity = dustType == DustID.Torch;
            }
        }

        public void OnStagger(NPC npc)
        {
            if (Action == Move.SummonCentipede || Action == Move.Death)
            {
                return;
            }
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Enter(Move.Stagger, 0);
            }
        }

        void Enter(Move move, int delay)
        {
            if (move == Move.Neutral && pressureAttacks > 0)
            {
                delay = Math.Min(delay, 10);
            }
            else if (move == Move.Neutral && surgeAttack)
            {
                delay = Math.Max(delay, 62);
            }
            if (move == Move.Neutral && pressureAttacks == 0 && centipedeSlot >= 0 && centipedeSlot < Main.maxNPCs
                && Main.npc[centipedeSlot].active && Main.npc[centipedeSlot].ModNPC is CentipedeNPC companion && !companion.IsCollapsed)
            {
                // Leave a brief beat for the companion without stalling Lich's pressure cadence.
                delay = Math.Max(delay, 46);
            }
            if (move == Move.Neutral && restPending && !airborne)
            {
                // The every-third-attack breather: overrides the pressure/surge cadence clamps above.
                restPending = false;
                delay = Math.Max(delay, RestTicks);
            }
            if (move == Move.Landing && airborne)
            {
                landingCheckpoint = NPC.Bottom;
                landingProgressTick = 0;
                landingRetried = false;
                destination = Vector2.Zero;
                // Prefer landing within melee engagement range of the player so hover-chase flows straight into close combat.
                if (NPC.target >= 0 && NPC.target < Main.maxPlayers && Main.player[NPC.target].active)
                {
                    Player landingTarget = Main.player[NPC.target];
                    int preferSide = -1;
                    if (NPC.Center.X >= landingTarget.Center.X)
                    {
                        preferSide = 1;
                    }

                    foreach (int side in new[] { preferSide, -preferSide })
                    {
                        foreach (float dist in new[] { 200f, 260f, 150f, 320f })
                        {
                            float horizontal = landingTarget.Center.X + side * dist;
                            if (TryFloor(horizontal, landingTarget.Bottom.Y - 96f, 400f, out Vector2 floor)
                                && Collision.CanHitLine(NPC.Center, 1, 1, floor - new Vector2(0f, 96f), 1, 1))
                            {
                                destination = floor;
                                break;
                            }
                        }
                        if (destination != Vector2.Zero)
                        {
                            break;
                        }
                    }
                }

                for (int offset = 0; offset <= 320 && destination == Vector2.Zero; offset += 32)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        float horizontal = NPC.Bottom.X + side * offset;
                        if (TryFloor(horizontal, NPC.Bottom.Y - 16f, 640f, out Vector2 floor)
                            && Collision.CanHitLine(NPC.Center, 1, 1, floor - new Vector2(0f, 96f), 1, 1))
                        {
                            destination = floor;
                            break;
                        }
                    }
                }

                hoverGoal = destination == Vector2.Zero ? NPC.Bottom : destination;
                flightReplan = 0;
            }
            Action = move;
            surgeAttack = false;
            meleeRushing = false;
            meleeRushTicks = 0;
            wheelStage = 0;
            if (move != Move.Step)
            {
                stepAmbush = false;
            }
            Clock = 0;
            fired = 0;
            wait = delay;
            sequence++;
            anchor = NPC.Bottom;
            passReady = false;
            if ((move == Move.Skulls || move == Move.FlankVolley) && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player target = Main.player[NPC.target];
                hoverSide = -1;
                if (NPC.Center.X > target.Center.X)
                {
                    hoverSide = 1;
                }
                hoverGoal = new Vector2(target.Center.X + hoverSide * 480f, target.Bottom.Y - 180f);
                hoverClock = 240;
            }
            if ((move != Move.Neutral && move < Move.Takeoff) || move == Move.Rain || move == Move.FlankVolley
                || move == Move.StaffDash || move == Move.FireWaveSlam || IsStaffSweep)
            {
                if (pressureAttacks > 0)
                {
                    surgeAttack = true;
                    pressureAttacks--;
                }
                actionsInMode++;
                attacksSinceRest++;
                cooldowns[(int)move] = 180;
                if (move == Move.Step || move == Move.Tombfall)
                {
                    cooldowns[(int)move] = 600;
                }
                if (move == Move.Crag)
                {
                    cooldowns[(int)move] = 520;
                }
                if (move == Move.Fault)
                {
                    cooldowns[(int)move] = 280;
                }
                if (move == Move.Rain)
                {
                    cooldowns[(int)move] = 660;
                }
                if (move == Move.Wheel)
                {
                    cooldowns[(int)move] = 480;
                }
                if (move == Move.FlankVolley || move == Move.Lance)
                {
                    cooldowns[(int)move] = 360;
                }
                if (move == Move.FireWaveSlam)
                {
                    cooldowns[(int)move] = 300;
                }
            }
            if (move == Move.StaffDash)
            {
                dashDirection = Math.Sign(Main.player[NPC.target].Center.X - NPC.Center.X);
                if (dashDirection == 0)
                {
                    dashDirection = facing;
                }
                dashStopped = false;
                cooldowns[(int)move] = 480;
            }
            if (IsStaffSweep)
            {
                cooldowns[(int)move] = 300;
            }
            if (move == Move.Stagger || move == Move.Death)
            {
                pressureAttacks = 0;
                pressureWindow = 0;
            }
            if (move == Move.Death)
            {
                cragChainLeft = 0;
            }
            NPC.netUpdate = true;
        }

        bool Event(int bit, int tick)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || Clock < tick || (fired & (1 << bit)) != 0)
            {
                return false;
            }
            fired |= 1 << bit;
            NPC.netUpdate = true;
            return true;
        }

        public override void AI()
        {
            if (rig != null && initialized)
            {
                // The engine moved the body after last tick's pose. Undo that displacement
                // for the sweep so a fast push-in leaves no gap between consecutive blades.
                Vector2 displacement = NPC.Bottom - previousFeet;
                previousSweepHead = StaffHead - displacement;
                previousBladeTip = FlameBladeTip - displacement;
            }
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            telemetry.Sample(NPC, Action.ToString(), Clock,
                $"mode={airborne} actions={actionsInMode} flight={flightTicks} pressure={pressureAttacks}/{pressureWindow} fast={surgeAttack} waypoint={flightWaypoint} goal={hoverGoal} nav={navigationReason}");
            if (!initialized)
            {
                initialized = true;
                previousFeet = NPC.Bottom;
                lastBodyX = NPC.position.X;
                if (authority)
                {
                    EncounterSerial = ++nextSerial;
                    NPC.netUpdate = true;
                }
            }
            if (authority)
            {
                despawn.TargetAndDespawn(NPC.whoAmI);
                if (EncounterEnding != despawn.IsDespawning)
                {
                    EncounterEnding = despawn.IsDespawning;
                    NPC.netUpdate = true;
                }
            }
            if (!NPC.active)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            if (EncounterEnding || ((!target.active || target.dead) && Action != Move.Death))
            {
                if (authority)
                {
                    CutsceneSystem.Stop(SummonScene);
                }
                NPC.velocity *= 0.9f;
                return;
            }
            // One grip for everything: the idle hold near the head. Melee ranges (MeleeSwingReach and the rush stop
            // distances) are tuned to this shorter reach; there is no slide to the butt end for swings any more.
            float wantedGrip = NahdirRig.CastGripSlide;
            gripSlide = MathHelper.Lerp(gripSlide, wantedGrip, 0.3f);
            if (Math.Abs(gripSlide - wantedGrip) < 0.5f)
            {
                gripSlide = wantedGrip;
            }
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            global.AttackTelegraphing = false;
            global.AttackCommitted = false;
            if (authority && !centipedeSummoned && NPC.life <= NPC.lifeMax * CentipedeSummonHealth && Action == Move.Neutral
                && !CutsceneSystem.IsActive)
            {
                int side = -1;
                if (target.Center.X > NPC.Center.X)
                {
                    side = 1;
                }
                bool found = false;
                for (int distance = 300; distance <= 780 && !found; distance += 80)
                {
                    foreach (int candidate in new[] { side, -side })
                    {
                        if (TryFloor(NPC.Center.X + candidate * distance, target.Bottom.Y - 160f, 1200f, out summonGround))
                        {
                            found = true;
                            facing = candidate;
                            break;
                        }
                    }
                }
                if (found)
                {
                    centipedeSummoned = true;
                    CutsceneCast cast = new() { LeadPlayer = NPC.target, AllowSkip = false, CameraInTicks = 60, ShowBossBars = true };
                    for (int index = 0; index < Main.maxPlayers; index++)
                    {
                        Player participant = Main.player[index];
                        if (participant.active && !participant.dead && Vector2.Distance(participant.Center, NPC.Center) < 3000f)
                        {
                            cast.Players.Add(index);
                        }
                    }
                    CutsceneSystem.Start(SummonScene, 450, CutsceneFocus.OnNpc(NPC.whoAmI), NPC.whoAmI, cast);
                    for (int index = 0; index < Main.maxNPCs; index++)
                    {
                        NPC vessel = Main.npc[index];
                        if (vessel.active && vessel.ModNPC is LichIchorVessel && (int)vessel.ai[0] == NPC.whoAmI && (int)vessel.ai[1] == EncounterSerial)
                        {
                            vessel.ai[2] = -1f;
                            vessel.ai[3] = LichIchorVessel.DetonateTick + 1f;
                            vessel.damage = 0;
                            vessel.netUpdate = true;
                        }
                    }
                    CutsceneSystem.SetZoom(1.3f, 60);
                    Enter(Move.SummonCentipede, 0);
                }
            }
            if (Action == Move.SummonCentipede)
            {
                RunCentipedeSummon(authority);
                PreparePose();
                previousFeet = NPC.Bottom;
                lastBodyX = NPC.position.X;
                return;
            }
            if (authority && cragChainLeft > 0 && Action != Move.Death)
            {
                cragChainTimer--;
                if (cragChainTimer <= CragChainTell)
                {
                    // Each chained slab telegraphs in place for CragChainTell ticks, so drops land 90 ticks apart.
                    if (FindCragSpot(target, out Vector2 cragFloor, out Vector2 cragCeiling))
                    {
                        SpawnCrag(cragCeiling, cragFloor, CragChainTell, true);
                    }
                    cragChainLeft--;
                    cragChainTimer = CragChainInterval + CragChainTell;
                    NPC.netUpdate = true;
                }
            }
            if (authority)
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
            float travelled = Math.Abs(NPC.position.X - lastBodyX);
            if (travelled < 16f)
            {
                stride += travelled / (56f / 48f);
            }
            lastBodyX = NPC.position.X;
            for (int index = 0; index < cooldowns.Length; index++)
            {
                cooldowns[index] = Math.Max(0, cooldowns[index] - 1);
            }

            NPC.noGravity = airborne || Action == Move.Lance;
            NPC.noTileCollide = false;
            NPC.spriteDirection = facing;
            if (!airborne && Action != Move.Takeoff && Action != Move.Death && Action != Move.Lance)
            {
                if (jumpClock < 0 && NPC.velocity.Y < -0.5f)
                {
                    jumpClock = 0;
                }
                if (jumpClock >= 0)
                {
                    jumpClock++;
                    if (NPC.collideY && NPC.velocity.Y >= 0f)
                    {
                        jumpClock = -1;
                    }
                }
            }
            else
            {
                jumpClock = -1;
            }
            if (airborne && Action != Move.Lance && Action != Move.LandingStep && !(Action == Move.Wheel && wheelStage == 1))
            {
                flightTicks++;
                if (authority)
                {
                    hoverClock--;
                    bool holdingFlank = (Action == Move.FlankVolley && (Clock < FlankTravelStart || Clock > FlankTravelStart + FlankTravelTicks))
                        || (Action == Move.Skulls && Clock < SkullPassTell) || Action == Move.Landing;
                    if (!holdingFlank && (hoverGoal == Vector2.Zero || hoverClock <= 0 || Vector2.DistanceSquared(NPC.Bottom, hoverGoal) < 90f * 90f))
                    {
                        hoverSide *= -1;
                        for (int attempt = 0; attempt < 6; attempt++)
                        {
                            float horizontal = target.Center.X + hoverSide * (420f - attempt * 32f);
                            float altitude = 160f + (attempt % 3) * 32f;
                            Vector2 candidate = new(horizontal, target.Bottom.Y - altitude);
                            Vector2 bodyTop = candidate - new Vector2(44f, 224f);
                            if (!Collision.SolidCollision(bodyTop, 88, 224)
                                && Collision.CanHitLine(NPC.Center, 1, 1, candidate - new Vector2(0f, 90f), 1, 1))
                            {
                                hoverGoal = candidate;
                                hoverClock = 180;
                                NPC.netUpdate = true;
                                break;
                            }
                        }
                    }
                }
                if (authority)
                {
                    flightReplan--;
                    if (plannedFlightGoal != hoverGoal || flightReplan <= 0 || NPC.collideX || NPC.collideY)
                    {
                        PlanFlight(hoverGoal);
                    }
                    while (flightPath.Count > 1 && FlightClear(NPC.Bottom, flightPath[1]))
                    {
                        flightPath.RemoveAt(0);
                    }
                    while (flightPath.Count > 0 && Vector2.DistanceSquared(NPC.Bottom, flightPath[0]) < 6f * 6f)
                    {
                        flightPath.RemoveAt(0);
                    }
                    Vector2 next = NPC.Bottom;
                    if (flightPath.Count > 0)
                    {
                        next = flightPath[0];
                    }
                    else if (FlightClear(NPC.Bottom, hoverGoal))
                    {
                        next = hoverGoal;
                    }
                    if (next != flightWaypoint)
                    {
                        flightWaypoint = next;
                        NPC.netUpdate = true;
                    }
                }
                Vector2 desired = (flightWaypoint - NPC.Bottom) * 0.13f;
                float maxHoverX = 8.4f;
                float maxHoverY = 5.6f;
                if (Action == Move.Landing)
                {
                    maxHoverX = 10.5f;
                    maxHoverY = 7.5f;
                }
                desired.X = MathHelper.Clamp(desired.X, -maxHoverX, maxHoverX);
                desired.Y = MathHelper.Clamp(desired.Y, -maxHoverY, maxHoverY);
                NPC.velocity = Vector2.Lerp(NPC.velocity, desired, 0.22f);
                if (!FlightClear(NPC.Bottom, NPC.Bottom + NPC.velocity))
                {
                    Vector2 vertical = new(0f, NPC.velocity.Y);
                    Vector2 horizontal = new(NPC.velocity.X, 0f);
                    NPC.velocity = Vector2.Zero;
                    if (Math.Abs(vertical.Y) > 0.01f && FlightClear(NPC.Bottom, NPC.Bottom + vertical))
                    {
                        NPC.velocity = vertical;
                    }
                    else if (Math.Abs(horizontal.X) > 0.01f && FlightClear(NPC.Bottom, NPC.Bottom + horizontal))
                    {
                        NPC.velocity = horizontal;
                    }
                    else
                    {
                        flightReplan = 0;
                    }
                }
            }
            else if (Action == Move.Neutral && authority)
            {
                // The wide collider bridges narrow lava gaps. Only a genuine wall can request a navigation jump.
                int direction = Math.Sign(target.Center.X - NPC.Center.X);
                float walkingSpeed = 1.8f;
                if (IsPressuring)
                {
                    walkingSpeed = 2.2f; // even under pressure he walks; he never jogs to catch up
                }
                float desired = direction * walkingSpeed;
                if (Math.Abs(target.Center.X - NPC.Center.X) < 110f)
                {
                    desired = 0f;
                }
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, desired, 0.12f);
                StepOver();
                Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                if (NPC.velocity.Y >= 0f)
                {
                    Vector2 stepped = NPC.position;
                    Vector2 stepVelocity = NPC.velocity;
                    Collision.StepDown(ref stepped, ref stepVelocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    if (stepped.Y - NPC.position.Y <= 16.1f)
                    {
                        NPC.position = stepped;
                        NPC.velocity = stepVelocity;
                    }
                }
                bool wall = Collision.SolidCollision(NPC.position + new Vector2(direction * 8f, -2f), NPC.width, NPC.height - 4);
                if (wall && NPC.collideY)
                {
                    groundBlocked++;
                    navigationReason = "wall";
                }
                else
                {
                    groundBlocked = 0;
                    navigationReason = "walk narrow supports";
                }
                if (groundBlocked >= 30 && !Collision.SolidCollision(NPC.position - new Vector2(0f, 64f), NPC.width, NPC.height)
                    && TryFloor(NPC.Center.X + direction * 96f, NPC.Bottom.Y - 48f, 112f, out Vector2 obstacleFloor))
                {
                    NPC.velocity.Y = -6f;
                    groundBlocked = 0;
                    navigationReason = "navigation wall jump";
                }
                if (Main.GameUpdateCount % 15 == 0)
                {
                    NPC.netUpdate = true;
                }
            }
            else if (Action != Move.Lance)
            {
                NPC.velocity.X *= 0.82f;
            }
            if (Action == Move.Neutral || (Clock < 30 && Action != Move.Death && !IsStaffSweep && Action != Move.FireWaveSlam))
            {
                facing = -1;
                if (target.Center.X >= NPC.Center.X)
                {
                    facing = 1;
                }
            }
            if (authority && airborne && Action != Move.Death && Action != Move.Landing)
            {
                facing = -1;
                if (target.Center.X >= NPC.Center.X)
                {
                    facing = 1;
                }
                if (Action == Move.Skulls && passReady)
                {
                    facing = Math.Sign(passEnd.X - passStart.X);
                }
            }

            int wantedPhase = 1;
            if (NPC.life <= NPC.lifeMax * 0.6f)
            {
                wantedPhase = 2;
            }
            if (NPC.life <= NPC.lifeMax * 0.3f)
            {
                wantedPhase = 3;
            }
            if (Action == Move.Neutral)
            {
                if (authority && wantedPhase > phase && !HasMajorHazard())
                {
                    phase = wantedPhase;
                    bag.Clear();
                    Enter(Move.PhaseCue, 0);
                }
                else if (wait > 0)
                {
                    wait--;
                }
                else if (authority)
                {
                    Choose(target);
                }
            }
            else
            {
                if (!meleeRushing)
                {
                    Clock++;
                }
                if (authority && Clock == 30 && !meleeRushing)
                {
                    NPC.netUpdate = true;
                }
                RunAttack(target, authority, global);
            }

            // A low ceiling can overlap the 44 px of crown above the physical body. Back straight
            // down only through clear space below the collider, even when normal flight rejects the start.
            if (airborne && Action != Move.LandingStep && Action != Move.Death && !passReady)
            {
                Vector2 crown = NPC.Bottom - new Vector2(44f, 224f);
                if (Collision.SolidCollision(crown, NPC.width, 224 - NPC.height)
                    && !Collision.SolidCollision(NPC.position, NPC.width, NPC.height))
                {
                    NPC.velocity = Vector2.Zero;
                    for (int drop = 4; drop >= 1; drop--)
                    {
                        if (!Collision.SolidCollision(NPC.position, NPC.width, NPC.height + drop))
                        {
                            NPC.velocity.Y = drop;
                            flightReplan = 0;
                            navigationReason = "descending clear of ceiling";
                            break;
                        }
                    }
                }
            }

            PreparePose();
            Decorate();
            previousFeet = NPC.Bottom;
            if (authority && airborne && Main.GameUpdateCount % 15 == 0)
            {
                NPC.netUpdate = true;
            }
        }

        void RunCentipedeSummon(bool authority)
        {
            NPC.velocity = Vector2.Zero;
            NPC.noGravity = true;
            NPC.dontTakeDamage = true;
            if (!Main.dedServ)
            {
                float power = MathHelper.Clamp(Clock / 90f, 0f, 1f) * MathHelper.Clamp((440f - Clock) / 50f, 0f, 1f);
                CentipedeEffects.SummonMotes(NPC.Top - new Vector2(0, 100), power);
                CentipedeEffects.SummonMotes(summonGround - new Vector2(0, 130), power);
                if (Clock == 60 || Clock == 180)
                {
                    SoundEngine.PlaySound(SoundID.Item119 with { Volume = 0.85f, Pitch = -0.5f }, NPC.Center);
                    CentipedeEffects.Burst(summonGround, DustID.ShadowbeamStaff);
                }
            }
            if (authority && Clock >= 180 && centipedeSlot < 0)
            {
                int slot = NPC.NewNPC(NPC.GetSource_FromAI(), (int)summonGround.X, (int)summonGround.Y, ModContent.NPCType<CentipedeNPC>());
                if (slot < Main.maxNPCs && Main.npc[slot].ModNPC is CentipedeNPC centipede)
                {
                    centipedeSlot = slot;
                    centipede.Bind(this, summonGround, facing);
                    CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(Vector2.Lerp(NPC.Center, centipede.NPC.Center, 0.58f) - new Vector2(0, 50)), 75);
                    CutsceneSystem.SetZoom(0.75f, 90);
                    NPC.netUpdate = true;
                }
            }
            bool emerged = Clock >= 420 && centipedeSlot >= 0 && centipedeSlot < Main.maxNPCs
                && Main.npc[centipedeSlot].active && Main.npc[centipedeSlot].ModNPC is CentipedeNPC servant
                && servant.Action != CentipedeNPC.Move.Emerging;
            if (authority && Clock >= 420 && !emerged && centipedeSlot >= 0 && Clock % 30 == 0)
            {
                CutsceneSystem.FinishIn(90);
            }
            if (authority && (emerged || (Clock >= 445 && centipedeSlot < 0)))
            {
                CutsceneSystem.Stop(SummonScene);
                NPC.dontTakeDamage = false;
                if (centipedeSlot < 0)
                {
                    centipedeSummoned = false;
                }
                Enter(Move.Neutral, 120);
            }
            Clock++;
        }

        void Choose(Player target)
        {
            if (centipedeSlot >= 0 && centipedeSlot < Main.maxNPCs && Main.npc[centipedeSlot].active
                && Main.npc[centipedeSlot].ModNPC is CentipedeNPC centipede && centipede.OwnerEncounter == EncounterSerial
                && centipede.IsCommitting)
            {
                wait = 10;
                return;
            }
            // Breather every RestEveryAttacks attacks: land if flying, then walk calmly toward the player for RestTicks.
            if (attacksSinceRest >= RestEveryAttacks)
            {
                attacksSinceRest = 0;
                restPending = true;
                if (airborne)
                {
                    Enter(Move.Landing, 0);
                    return;
                }
                Enter(Move.Neutral, 0);
                return;
            }
            if (pressureCooldown == 0 && !IsPressuring && !HasMajorHazard() && (!airborne || actionsInMode >= 2))
            {
                pressureAttacks = 3;
                if (phase >= 2)
                {
                    pressureAttacks = 4;
                }
                pressureWindow = 600;
                pressureCooldown = 540;
                pressureSerial++;
                bag.Clear();
                NPC.netUpdate = true;
            }
            if (!airborne && (Math.Abs(NPC.velocity.Y) > 0.4f || !NPC.collideY))
            {
                // Finish a navigation jump before choosing a cast; attacks never supply a jump impulse.
                wait = 8;
                return;
            }
            // Stay airborne for ~4 hover attacks before descending, so Lich does not flip modes every 1-2 moves.
            if (airborne && !HasMajorHazard() && (actionsInMode >= 4 || flightTicks >= 1500))
            {
                Enter(Move.Landing, 0);
                return;
            }
            // Stay grounded for ~4 ground attacks before willingly taking off (unless no ground attack can reach).
            if (!airborne && !HasMajorHazard() && actionsInMode >= 4 && !IsPressuring)
            {
                if (TryFloor(NPC.Center.X, NPC.Bottom.Y - 16f, 96f, out Vector2 floor)
                    && CanTakeoff(floor))
                {
                    destination = floor - new Vector2(0f, TakeoffRise);
                    Enter(Move.Takeoff, 0);
                    return;
                }
                actionsInMode = 0;
            }
            if (!airborne && IsPressuring && !HasMajorHazard())
            {
                float horizontal = Math.Abs(target.Center.X - NPC.Center.X);
                if (horizontal <= 880f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 100f
                    && Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1))
                {
                    Move selected = Move.FlameCombo;
                    if (pressureAttacks == 3)
                    {
                        selected = Move.Underhand;
                    }
                    else if (pressureAttacks == 1)
                    {
                        selected = Move.Overhand;
                    }
                    if (cooldowns[(int)selected] == 0)
                    {
                        Enter(selected, 0);
                        return;
                    }
                }
                else if (horizontal <= 900f && cooldowns[(int)Move.FireWaveSlam] == 0
                    && IsTargetOnGroundLevel(target)
                    && TryFloor(NPC.Bottom.X + Math.Sign(target.Center.X - NPC.Center.X) * 64f, NPC.Bottom.Y - 32f, 96f, out _))
                {
                    Enter(Move.FireWaveSlam, 0);
                    return;
                }
                else if (horizontal >= 160f && horizontal <= 2400f && cooldowns[(int)Move.StaffDash] == 0
                    && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 100f && DashLane(Math.Sign(target.Center.X - NPC.Center.X), 240f))
                {
                    Enter(Move.StaffDash, 0);
                    return;
                }
            }

            if (bag.Count == 0)
            {
                bag.Add(Move.Step);
                if (airborne)
                {
                    bag.Add(Move.FlankVolley);
                    bag.Add(Move.Lance);
                    bag.Add(Move.Lance);
                    bag.Add(Move.Skulls);
                    bag.Add(Move.Wheel);
                    bag.Add(Move.Crag);
                    if (phase >= 2)
                    {
                        bag.Add(Move.Crag);
                        bag.Add(Move.Tombfall);
                        bag.Add(Move.Step);
                    }
                    if (phase == 3)
                    {
                        bag.Add(Move.Rain);
                        bag.Add(Move.Rain);
                    }
                }
                else
                {
                    bag.Add(Move.StaffDash);
                    bag.Add(Move.Underhand);
                    bag.Add(Move.Overhand);
                    bag.Add(Move.FlameCombo);
                    bag.Add(Move.FireWaveSlam);
                    bag.Add(Move.FireWaveSlam);
                    bag.Add(Move.Reaping);
                    bag.Add(Move.Fault);
                    bag.Add(Move.Fault);
                    if (phase >= 2)
                    {
                        bag.Add(Move.Crag);
                        bag.Add(Move.Step);
                    }
                }
                for (int index = bag.Count - 1; index > 0; index--)
                {
                    int other = Main.rand.Next(index + 1);
                    (bag[index], bag[other]) = (bag[other], bag[index]);
                }
            }

            float distance = Vector2.Distance(NPC.Center, target.Center);
            for (int index = 0; index < bag.Count; index++)
            {
                Move move = bag[index];
                if (cooldowns[(int)move] > 0 || HasMajorHazard())
                {
                    continue;
                }
                if ((move == Move.Underhand || move == Move.Overhand || move == Move.FlameCombo)
                    && (airborne || Math.Abs(target.Center.X - NPC.Center.X) > 880f || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 100f
                    || !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)))
                {
                    continue;
                }
                if (move == Move.FireWaveSlam)
                {
                    int slamDirection = Math.Sign(target.Center.X - NPC.Center.X);
                    if (slamDirection == 0)
                    {
                        slamDirection = facing;
                    }
                    if (airborne || Math.Abs(target.Center.X - NPC.Center.X) > 900f
                        || !IsTargetOnGroundLevel(target)
                        || !TryFloor(NPC.Bottom.X + slamDirection * 64f, NPC.Bottom.Y - 32f, 96f, out _))
                    {
                        continue;
                    }
                }
                if (move == Move.StaffDash && (airborne || Math.Abs(target.Center.X - NPC.Center.X) < 160f
                    || Math.Abs(target.Center.X - NPC.Center.X) > 2400f || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 100f
                    || !DashLane(Math.Sign(target.Center.X - NPC.Center.X), 240f)))
                {
                    continue;
                }
                if (move == Move.Reaping && (airborne || Math.Abs(target.Center.X - NPC.Center.X) > 800f || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 100f))
                {
                    continue;
                }
                if (move == Move.Lance && (distance < 120f || distance > 1050f))
                {
                    continue;
                }
                if ((move == Move.Skulls || move == Move.FlankVolley)
                    && (distance < 240f || distance > 1000f || !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)))
                {
                    continue;
                }
                if (move == Move.Rain && (!airborne || distance > 1050f))
                {
                    continue;
                }
                if (move == Move.Fault && (airborne || distance < 120f || distance > 1850f))
                {
                    continue;
                }
                if (move == Move.Wheel && (!airborne || distance < 260f || distance > 1000f))
                {
                    continue;
                }
                if ((move == Move.Skulls || move == Move.FlankVolley) && (!airborne || Math.Abs(target.Center.X - NPC.Center.X) < 250f))
                {
                    continue;
                }
                if (move == Move.Crag && (cragChainLeft > 0 || !FindCrag(target)))
                {
                    continue;
                }
                if (move == Move.Step && (ActiveVesselCount() >= 2 || !FindStep(target)))
                {
                    continue;
                }
                if (move == Move.Tombfall && !TryFloor(target.Center.X, target.Bottom.Y - 32f, 320f, out mark))
                {
                    continue;
                }
                aim = (target.Center - NPC.Center).SafeNormalize(new Vector2(facing, 0f));
                bag.RemoveAt(index);
                Enter(move, 0);
                return;
            }

            // If no grounded attack can reach the player (e.g. player stays high in the air), switch to hover mode.
            if (!airborne && !HasMajorHazard() && TryFloor(NPC.Center.X, NPC.Bottom.Y - 16f, 96f, out Vector2 takeoffFloor) && CanTakeoff(takeoffFloor))
            {
                destination = takeoffFloor - new Vector2(0f, TakeoffRise);
                Enter(Move.Takeoff, 0);
                return;
            }
            wait = 20;
        }

        bool IsTargetOnGroundLevel(Player target)
        {
            if (Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 64f)
            {
                return false;
            }

            if (!TryFloor(target.Center.X, target.Bottom.Y - 8f, 36f, out Vector2 playerFloor))
            {
                return false;
            }

            return Math.Abs(playerFloor.Y - NPC.Bottom.Y) <= 64f
                && Math.Abs(target.Bottom.Y - playerFloor.Y) <= 24f;
        }

        bool FindWheelFlank(Player target, out Vector2 flankDestination)
        {
            flankDestination = Vector2.Zero;
            int preferredSide = 1;
            if (NPC.Center.X > target.Center.X)
            {
                preferredSide = -1;
            }

            foreach (int side in new[] { preferredSide, -preferredSide })
            {
                foreach (float horizontalOffset in new[] { 340f, 400f, 280f, 440f })
                {
                    foreach (float altitude in new[] { 150f, 190f, 110f })
                    {
                        Vector2 candidate = new(target.Center.X + side * horizontalOffset, target.Bottom.Y - altitude);
                        if (!Collision.SolidCollision(candidate - new Vector2(44f, 224f), 88, 224)
                            && Collision.CanHitLine(candidate - new Vector2(0f, 90f), 1, 1, target.Center, 1, 1))
                        {
                            flankDestination = candidate;
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        bool DashLane(int direction, float distance)
        {
            // Follow the floor so single-tile rises and drops (what StepOver climbs) never block a lunge;
            // only a real wall, a ledge or a two-tile step ends the lane.
            float feetY = NPC.Bottom.Y;
            for (float offset = 24f; offset <= distance; offset += 24f)
            {
                float x = NPC.Bottom.X + direction * offset;
                if (!TryFloor(x, feetY - 24f, 56f, out Vector2 floor) || Math.Abs(floor.Y - feetY) > 18f)
                {
                    return false;
                }
                feetY = floor.Y;
            }
            return true;
        }

        // Lifts Lich onto a rise of up to one tile in his path, before tile collision can stop him.
        void StepOver()
        {
            int direction = Math.Sign(NPC.velocity.X);
            if (direction == 0 || NPC.velocity.Y < -0.5f || NPC.noGravity)
            {
                return;
            }
            Vector2 ahead = NPC.position + new Vector2(NPC.velocity.X + direction, 0f);
            if (!Collision.SolidCollision(ahead, NPC.width, NPC.height))
            {
                return;
            }
            // Above a tile per tick the probe can land two stairs up, which no single lift clears. Climb the nearest one.
            if (Math.Abs(NPC.velocity.X) > 16f && Collision.SolidCollision(ahead - new Vector2(0f, 18f), NPC.width, NPC.height))
            {
                ahead = NPC.position + new Vector2(direction * 16f, 0f);
            }
            for (float rise = 1f; rise <= 18f; rise += 1f)
            {
                Vector2 lift = new(0f, rise);
                if (!Collision.SolidCollision(ahead - lift, NPC.width, NPC.height)
                    && !Collision.SolidCollision(NPC.position - lift, NPC.width, NPC.height))
                {
                    NPC.position.Y -= rise;
                    NPC.gfxOffY += rise;
                    NPC.stepSpeed = Math.Max(NPC.stepSpeed, 4f);
                    if (NPC.velocity.Y > 0f)
                    {
                        NPC.velocity.Y = 0f;
                    }
                    return;
                }
            }
        }

        void GroundMove()
        {
            StepOver();
            Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
            Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
        }

        // Horizontal gap the staff still has to cover after the swing's forward push-in carries him in.
        float GapAfterPush(Player target, float pushDistance)
        {
            float ahead = (target.Center.X - NPC.Center.X) * facing;
            float push = 0f;
            if (pushDistance > 0f && DashLane(facing, 56f))
            {
                push = Math.Min(pushDistance, Math.Max(0f, ahead - 70f));
            }
            return Math.Max(0f, Math.Abs(target.Center.X - NPC.Center.X) - target.width * 0.5f - push);
        }

        // Keep walking in and wind-pulling while the swing (with its push-in) still falls short, for up to PullMaxTicks.
        bool ShouldWindPull(Player target, float pushDistance)
        {
            return meleeRushTicks < PullMaxTicks
                && (target.Center.X - NPC.Center.X) * facing > 0f
                && GapAfterPush(target, pushDistance) > MeleeSwingReach
                && Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
        }

        // Push-in velocity for a swing that came out of the wind pull. Re-solved every tick: close the remaining gap by
        // contactTick while matching the player's own speed, then stay on them until the live window ends.
        float PullSwingVelocity(Player target, int contactTick, float minSpeed)
        {
            float gap = (target.Center.X - NPC.Center.X) * facing - PullSwingStandoff;
            int ticksLeft = Math.Max(1, contactTick - Clock);
            float wantedSpeed = gap / ticksLeft + target.velocity.X * facing;
            wantedSpeed = MathHelper.Clamp(wantedSpeed, minSpeed, PullSwingMaxSpeed);

            float currentSpeed = NPC.velocity.X * facing;
            if (wantedSpeed < currentSpeed)
            {
                // Brake at once, or the leftover speed carries the staff head past a player standing still.
                return facing * wantedSpeed;
            }

            // 0.4 blend: about 3 ticks of acceleration instead of a one-frame jump to full speed.
            return facing * MathHelper.Lerp(currentSpeed, wantedSpeed, 0.4f);
        }

        // One tick of the wind pull, on every machine: he walks in calmly while each client drags its own player
        // toward him (player velocity is client-owned) and white wind streams from the player into the staff head.
        void TickWindPull(Player target)
        {
            NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * PullWalkSpeed, 0.2f);
            if (Main.dedServ)
            {
                return;
            }

            float ramp = MathHelper.Clamp(meleeRushTicks / 20f, 0f, 1f);
            Player local = Main.LocalPlayer;
            if (local != null && local.active && !local.dead)
            {
                Vector2 toLich = NPC.Center - local.Center;
                float distance = toLich.Length();
                if (distance < PullRadius && distance > PullDeadzone)
                {
                    // Mostly horizontal: it drags you along the ground rather than plucking you into the air.
                    Vector2 pullDirection = new Vector2(toLich.X, toLich.Y * 0.35f).SafeNormalize(Vector2.Zero);
                    if (Vector2.Dot(local.velocity, pullDirection) < PullMaxSpeed)
                    {
                        local.velocity += pullDirection * PullAccel * ramp;
                    }
                }
            }

            Vector2 staff = StaffHead;
            if (meleeRushTicks == 1)
            {
                SoundEngine.PlaySound(SoundID.DD2_BookStaffCast with { Volume = 0.7f, Pitch = -0.2f }, staff);
            }
            if (meleeRushTicks % 28 == 1)
            {
                SoundEngine.PlaySound(SoundID.Item66 with { Volume = 0.5f, Pitch = -0.35f }, staff);
            }
            EmitWindPullDust(target, staff, ramp);
        }

        void EmitWindPullDust(Player target, Vector2 staff, float ramp)
        {
            Vector2 toTarget = target.Center - staff;
            float length = Math.Max(60f, toTarget.Length());
            Vector2 lane = toTarget / length;
            Vector2 across = new(-lane.Y, lane.X);

            // Streams: motes born all along the lane (densest around the player) racing into the staff head.
            int streamCount = 3 + (int)(4 * ramp);
            for (int index = 0; index < streamCount; index++)
            {
                float along = Main.rand.NextFloat(0.15f, 1.1f);
                along = MathF.Sqrt(along) * length;
                Vector2 spot = staff + lane * along + across * Main.rand.NextFloat(-46f, 46f) * (along / length);
                Vector2 velocity = (staff - spot).SafeNormalize(-lane) * Main.rand.NextFloat(7f, 12f);
                Dust gust = Dust.NewDustPerfect(spot, DustID.Cloud, velocity, 110, new Color(238, 246, 255), Main.rand.NextFloat(0.95f, 1.45f));
                gust.noGravity = true;
            }

            // Wind streaks: thin fast white lines whipping past the player toward him.
            if (Main.rand.NextBool(2))
            {
                Vector2 streakSpot = target.Center + Main.rand.NextVector2Circular(60f, 40f);
                Dust streak = Dust.NewDustPerfect(streakSpot, DustID.SnowflakeIce, -lane * Main.rand.NextFloat(9f, 14f), 40, Color.White, Main.rand.NextFloat(0.85f, 1.2f));
                streak.noGravity = true;
            }

            // Dust kicked off the ground under the player, dragged the same way.
            if (Main.rand.NextBool(3))
            {
                Dust kick = Dust.NewDustPerfect(target.Bottom + new Vector2(Main.rand.NextFloat(-18f, 18f), -4f), DustID.Smoke,
                    new Vector2(-lane.X * Main.rand.NextFloat(3f, 6f), -Main.rand.NextFloat(0.4f, 1.4f)), 140, new Color(228, 236, 245), Main.rand.NextFloat(0.75f, 1f));
                kick.fadeIn = 1.4f;
                kick.noGravity = true;
            }

            // Vortex: a tight white swirl spinning at the staff head where the wind is drawn in.
            for (int index = 0; index < 2; index++)
            {
                float angle = meleeRushTicks * 0.32f + index * MathHelper.Pi;
                Vector2 rim = staff + angle.ToRotationVector2() * 22f;
                Vector2 tangent = new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * 3f + (staff - rim) * 0.12f;
                Dust swirl = Dust.NewDustPerfect(rim, DustID.Cloud, tangent, 100, new Color(245, 250, 255), Main.rand.NextFloat(1f, 1.4f));
                swirl.noGravity = true;
            }
        }

        // One low flame column on the floor under x (server/singleplayer). Leans back the way he swept from.
        void SpawnReapingFlame(float x)
        {
            if (!TryFloor(x, NPC.Bottom.Y - 48f, 160f, out Vector2 floor))
            {
                return;
            }
            Projectile.NewProjectile(NPC.GetSource_FromAI(), floor, Vector2.Zero, ModContent.ProjectileType<LichFireWaveColumn>(),
                ExpertDamage.Projectile(DamageReapingTrail), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, -facing * ReapingTrailHeight);
        }

        // Owl-Father-style connect check: the swing's reach plus the ground its forward push covers must
        // actually reach the player, or Lich does not swing at empty air.
        bool SwingCanConnect(Player target, float pushDistance, float rise, float drop)
        {
            float ahead = (target.Center.X - NPC.Center.X) * facing;
            if (ahead < -70f)
            {
                return false;
            }
            if (GapAfterPush(target, pushDistance) > MeleeSwingReach)
            {
                return false;
            }
            // Vertical envelope of the arc relative to the feet; a player high in the air is out of reach.
            if (target.Bottom.Y < NPC.Bottom.Y - rise || target.Top.Y > NPC.Bottom.Y + drop)
            {
                return false;
            }
            return Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
        }

        bool CanTakeoff(Vector2 floor)
        {
            // Check the whole ascent from the actual feet to the planned crown, including uneven floors.
            Vector2 top = floor - new Vector2(NPC.width / 2f, 224f + TakeoffRise);
            int height = (int)MathF.Ceiling(NPC.Bottom.Y - top.Y);
            return !Collision.SolidCollision(top, NPC.width, height);
        }

        internal static bool TryFloor(float horizontal, float start, float depth, out Vector2 floor)
        {
            floor = Vector2.Zero;
            int column = (int)(horizontal / 16f);
            int beginning = Math.Max(12, (int)(start / 16f));
            int ending = Math.Min(Main.maxTilesY - 12, beginning + (int)(depth / 16f));
            if (column < 15 || column >= Main.maxTilesX - 15)
            {
                return false;
            }
            for (int row = beginning; row <= ending; row++)
            {
                int supports = 0;
                float height = row * 16f + 8f;
                for (int offset = -2; offset <= 2; offset++)
                {
                    Tile tile = Main.tile[column + offset, row];
                    if (tile.HasUnactuatedTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                    {
                        supports++;
                        if (!tile.IsHalfBlock)
                        {
                            height = row * 16f;
                        }
                    }
                }
                // Any solid support under the wide body suffices, matching tile collision on one-tile islands.
                if (supports >= 1 && !Collision.SolidCollision(new Vector2(horizontal - 44f, height - 224f), 88, 222))
                {
                    floor = new Vector2(horizontal, height);
                    return true;
                }
            }
            return false;
        }

        bool FlightClear(Vector2 beginning, Vector2 ending)
        {
            int samples = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(beginning, ending) / 12f));
            for (int index = 1; index <= samples; index++)
            {
                Vector2 feet = Vector2.Lerp(beginning, ending, index / (float)samples);
                if (Collision.SolidCollision(feet - new Vector2(44f, 224f), 88, 222))
                {
                    return false;
                }
            }
            return true;
        }

        void PlanFlight(Vector2 goal)
        {
            plannedFlightGoal = goal;
            flightReplan = 90;
            flightPath.Clear();
            if (FlightClear(NPC.Bottom, goal))
            {
                flightPath.Add(goal);
                navigationReason = "direct flight";
                return;
            }
            // A 16px lattice can use narrow cave passages; every edge still sweeps the complete 88x224 silhouette.
            const int pitch = 16;
            Vector2 origin = NPC.Bottom - new Vector2(640f, 640f);
            int columns = Math.Min(160, (int)(Math.Max(1280f, goal.X - origin.X + 320f) / pitch) + 1);
            int rows = Math.Min(120, (int)(Math.Max(960f, goal.Y - origin.Y + 256f) / pitch) + 1);
            if (goal.X < origin.X + 160f)
            {
                origin.X = goal.X - 320f;
                columns = Math.Min(160, (int)((NPC.Bottom.X - origin.X + 640f) / pitch) + 1);
            }
            int startX = (int)MathF.Round((NPC.Bottom.X - origin.X) / pitch);
            int startY = (int)MathF.Round((NPC.Bottom.Y - origin.Y) / pitch);
            int start = startX + startY * columns;
            int count = columns * rows;
            if (start < 0 || start >= count)
            {
                navigationReason = "flight bounds";
                return;
            }
            float[] costs = new float[count];
            int[] parents = new int[count];
            sbyte[] clearance = new sbyte[count];
            Array.Fill(costs, float.MaxValue);
            Array.Fill(parents, -1);
            PriorityQueue<int, float> frontier = new();
            costs[start] = 0f;
            frontier.Enqueue(start, 0f);
            int found = -1;
            int examined = 0;
            while (frontier.Count > 0 && examined < 12000)
            {
                int current = frontier.Dequeue();
                examined++;
                Vector2 position = origin + new Vector2(current % columns, current / columns) * pitch;
                if (Vector2.DistanceSquared(position, goal) <= 48f * 48f && FlightClear(position, goal))
                {
                    found = current;
                    break;
                }
                for (int x = -1; x <= 1; x++)
                {
                    for (int y = -1; y <= 1; y++)
                    {
                        if (x == 0 && y == 0)
                        {
                            continue;
                        }
                        int nextX = current % columns + x;
                        int nextY = current / columns + y;
                        if (nextX < 0 || nextX >= columns || nextY < 0 || nextY >= rows)
                        {
                            continue;
                        }
                        int next = nextX + nextY * columns;
                        Vector2 point = origin + new Vector2(nextX, nextY) * pitch;
                        if (clearance[next] == 0)
                        {
                            clearance[next] = 1;
                            if (Collision.SolidCollision(point - new Vector2(44f, 224f), 88, 222))
                            {
                                clearance[next] = -1;
                            }
                        }
                        if (clearance[next] < 0 || !FlightClear(position, point))
                        {
                            continue;
                        }
                        float cost = costs[current] + Vector2.Distance(position, point);
                        if (cost >= costs[next])
                        {
                            continue;
                        }
                        costs[next] = cost;
                        parents[next] = current;
                        frontier.Enqueue(next, cost + Vector2.Distance(point, goal));
                    }
                }
            }
            if (found < 0)
            {
                navigationReason = "flight route blocked";
                hoverClock = 0;
                flightReplan = 30;
                return;
            }
            flightPath.Add(goal);
            for (int current = found; current != start && current >= 0; current = parents[current])
            {
                flightPath.Add(origin + new Vector2(current % columns, current / columns) * pitch);
            }
            flightPath.Reverse();
            navigationReason = "routed flight " + flightPath.Count;
        }

        void RecoverLanding(Player target)
        {
            // First retry directly below him, then fan out. Require room along the entire descent,
            // not just line of sight to the floor. Keep a supported spot for a blink if the route fails.
            Vector2 blinkFloor = Vector2.Zero;
            if (destination != Vector2.Zero)
            {
                TryFloor(destination.X, destination.Y - 8f, 32f, out blinkFloor);
            }

            for (int index = 0; index <= 24; index++)
            {
                int side = index % 2 == 0 ? 1 : -1;
                int offset = (index + 1) / 2 * 32;
                float horizontal = NPC.Bottom.X + side * offset;
                if (!TryFloor(horizontal, NPC.Bottom.Y - 16f, 640f, out Vector2 floor))
                {
                    continue;
                }
                if (blinkFloor == Vector2.Zero)
                {
                    blinkFloor = floor;
                }
                if (landingRetried || Vector2.DistanceSquared(floor, destination) < 16f * 16f || !FlightClear(NPC.Bottom, floor))
                {
                    continue;
                }

                landingRetried = true;
                landingCheckpoint = NPC.Bottom;
                landingProgressTick = Clock;
                destination = floor;
                hoverGoal = floor;
                flightWaypoint = floor;
                flightReplan = 0;
                NPC.velocity = Vector2.Zero;
                navigationReason = "retrying landing";
                NPC.netUpdate = true;
                return;
            }

            // A sealed pocket may have no floor locally. A teleport can cross the obstruction,
            // but still needs a clear, supported destination away from the player's center.
            for (int index = 0; index < 12 && blinkFloor == Vector2.Zero; index++)
            {
                int side = index % 2 == 0 ? 1 : -1;
                float horizontal = target.Center.X + side * (200f + index / 2 * 64f);
                TryFloor(horizontal, target.Bottom.Y - 160f, 560f, out blinkFloor);
            }

            NPC.velocity = Vector2.Zero;
            actionsInMode = 0;
            bag.Clear();
            if (blinkFloor != Vector2.Zero)
            {
                destination = blinkFloor;
                navigationReason = "landing teleport";
                Enter(Move.LandingStep, 0);
                return;
            }

            // No safe endpoint even for a blink. Resume hovering without immediately requesting another landing.
            flightTicks = 0;
            hoverClock = 0;
            navigationReason = "no supported landing";
            int delay = restPending ? RestTicks : 40;
            restPending = false;
            Enter(Move.Neutral, delay);
        }

        bool FindStep(Player target)
        {
            stepAmbush = false;
            float distance = Vector2.Distance(NPC.Center, target.Center);
            float ambushChance = 0.45f;
            if (IsPressuring)
            {
                ambushChance = 0.65f;
            }

            // Phase 2+: blink onto a grounded flank right beside a kiting player to ambush into melee.
            if (phase >= 2 && distance > 320f && Main.rand.NextFloat() < ambushChance)
            {
                int preferredSide = 1;
                if (NPC.Center.X > target.Center.X)
                {
                    preferredSide = -1;
                }

                foreach (int side in new[] { preferredSide, -preferredSide })
                {
                    foreach (float offset in new[] { 190f, 220f, 160f })
                    {
                        float horizontal = target.Center.X + side * offset;
                        if (TryFloor(horizontal, target.Bottom.Y - 120f, 320f, out Vector2 floor)
                            && Math.Abs(floor.Y - target.Bottom.Y) <= 80f
                            && !Collision.SolidCollision(floor - new Vector2(44f, 224f), 88, 224))
                        {
                            destination = floor;
                            stepAmbush = true;
                            return true;
                        }
                    }
                }
            }

            for (int attempt = 0; attempt < 12; attempt++)
            {
                float side = -1f;
                if (Main.rand.NextBool())
                {
                    side = 1f;
                }
                float horizontal = target.Center.X + side * Main.rand.NextFloat(360f, 520f);
                if (TryFloor(horizontal, target.Bottom.Y - 160f, 560f, out destination))
                {
                    if (airborne)
                    {
                        destination.Y -= 160f;
                    }
                    if (!Collision.SolidCollision(destination - new Vector2(44f, 224f), 88, 224))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        bool PlanHoverPass(Player target)
        {
            int direction = 1;
            if (NPC.Center.X > target.Center.X)
            {
                direction = -1;
            }
            foreach (float altitude in new[] { 180f, 140f, 100f })
            {
                Vector2 beginning = NPC.Bottom;
                Vector2 ending = new(target.Center.X + direction * 440f, target.Bottom.Y - altitude);
                Vector2 control = new(target.Center.X, Math.Min(beginning.Y, ending.Y) - 80f);
                bool clear = true;
                for (int sample = 0; sample <= 24; sample++)
                {
                    float progress = sample / 24f;
                    Vector2 first = Vector2.Lerp(beginning, control, progress);
                    Vector2 second = Vector2.Lerp(control, ending, progress);
                    Vector2 position = Vector2.Lerp(first, second, progress);
                    if (Collision.SolidCollision(position - new Vector2(44f, 224f), 88, 224))
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear)
                {
                    continue;
                }
                passStart = beginning;
                passControl = control;
                passEnd = ending;
                passReady = true;
                hoverSide = direction;
                hoverGoal = ending + new Vector2(direction * 90f, 0f);
                hoverClock = 240;
                NPC.netUpdate = true;
                return true;
            }
            return false;
        }

        bool FindCrag(Player target)
        {
            if (!FindCragSpot(target, out Vector2 floor, out Vector2 ceiling))
            {
                return false;
            }
            mark = floor;
            destination = ceiling;
            return true;
        }

        void SpawnCrag(Vector2 ceiling, Vector2 floor, int hold, bool chained)
        {
            // ai[2] carries the landing height (negative marks a chained slab that does not gate attack choice);
            // velocity.X carries the in-place telegraph hold, read once on the first tick.
            float landing = floor.Y;
            if (chained)
            {
                landing = -floor.Y;
            }
            int slab = Projectile.NewProjectile(NPC.GetSource_FromAI(), ceiling + new Vector2(0f, 67f), new Vector2(hold, 0f),
                ModContent.ProjectileType<LichCeilingCrag>(), ExpertDamage.Projectile(DamageCrag), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, landing);
            if (slab < Main.maxProjectiles)
            {
                Main.projectile[slab].netUpdate = true;
            }
        }

        bool FindCragSpot(Player target, out Vector2 mark, out Vector2 destination)
        {
            destination = Vector2.Zero;
            if (!TryFloor(target.Center.X, target.Bottom.Y - 32f, 260f, out mark))
            {
                return false;
            }
            bool escape = false;
            foreach (int side in new[] { -1, 1 })
            {
                bool clear = true;
                for (int offset = 16; offset <= 144; offset += 16)
                {
                    if (!TryFloor(mark.X + side * offset, mark.Y - 40f, 88f, out Vector2 floor) || Math.Abs(floor.Y - mark.Y) > 32f)
                    {
                        clear = false;
                        break;
                    }
                }
                escape |= clear;
            }
            if (!escape)
            {
                return false;
            }

            // Search for a real ceiling 14..56 tiles above the player; if open sky, conjure the slab from an overhead rift.
            int column = (int)(mark.X / 16f);
            bool foundCeiling = false;
            for (int row = (int)(mark.Y / 16f) - 14; row > (int)(mark.Y / 16f) - 56; row--)
            {
                if (!WorldGen.InWorld(column, row, 12))
                {
                    break;
                }
                Tile tile = Main.tile[column, row];
                if (tile.HasTile && Main.tileSolid[tile.TileType] && !tile.IsActuated)
                {
                    destination = new Vector2(mark.X, (row + 1) * 16f);
                    foundCeiling = true;
                    break;
                }
            }

            if (!foundCeiling)
            {
                destination = new Vector2(mark.X, mark.Y - 460f);
            }

            for (float height = destination.Y + 32f; height < mark.Y - 134f; height += 24f)
            {
                if (Collision.SolidCollision(new Vector2(mark.X - 80f, height), 160, 48))
                {
                    return false;
                }
            }
            return true;
        }

        int ActiveVesselCount()
        {
            int count = 0;
            for (int index = 0; index < Main.maxNPCs; index++)
            {
                NPC other = Main.npc[index];
                if (other.active && other.ModNPC is LichIchorVessel && (int)other.ai[0] == NPC.whoAmI && (int)other.ai[1] == EncounterSerial)
                {
                    count++;
                }
            }
            return count;
        }

        bool HasMajorHazard()
        {
            // Only gate overlapping set-piece hazards (Crag, FireWave, Cataclysm, active StaffStrike); let Lich keep fighting alongside homing comets.
            for (int index = 0; index < Main.maxProjectiles; index++)
            {
                Projectile projectile = Main.projectile[index];
                if (!projectile.active)
                {
                    continue;
                }
                if (projectile.ModProjectile is LichCeilingCrag crag && crag.BelongsTo(NPC) && !crag.Chained)
                {
                    return true;
                }
                if (projectile.ModProjectile is LichFireWave wave && wave.BelongsTo(NPC))
                {
                    return true;
                }
                if (projectile.ModProjectile is LichStaffStrike strike && strike.BelongsTo(NPC))
                {
                    return true;
                }
            }
            return false;
        }

        void RunAttack(Player target, bool authority, tsorcRevampGlobalNPC global)
        {
            PreparePose();
            if (passReady)
            {
                int start = SkullPassTell;
                int duration = (SkullPassCount - 1) * SkullPassInterval;
                if (Action == Move.FlankVolley)
                {
                    start = FlankTravelStart;
                    duration = FlankTravelTicks;
                }
                if (Clock >= start && Clock <= start + duration)
                {
                    float progress = MathHelper.Clamp((Clock - start + 1f) / duration, 0f, 1f);
                    Vector2 first = Vector2.Lerp(passStart, passControl, progress);
                    Vector2 second = Vector2.Lerp(passControl, passEnd, progress);
                    Vector2 wanted = Vector2.Lerp(first, second, progress);
                    Vector2 velocity = wanted - NPC.Bottom;
                    NPC.velocity = velocity;
                    if (velocity.Length() > 10f)
                    {
                        NPC.velocity = velocity.SafeNormalize(Vector2.UnitX) * 10f;
                    }
                }
            }
            int end = 0;
            int tell = 38;
            switch (Action)
            {
                case Move.Lance:
                    // Fast overhead pursuit hover while firing 4 sets of 3 fire/ichor bolts aimed at current player position.
                    NPC.noGravity = true;
                    if (Clock >= 6 && Clock <= 38 + (LanceSetCount - 1) * LanceSetInterval + 24)
                    {
                        Vector2 aboveTarget = new(target.Center.X, target.Bottom.Y - 210f);
                        Vector2 desired = (aboveTarget - NPC.Bottom) * 0.14f;
                        desired.X = MathHelper.Clamp(desired.X, -9.5f, 9.5f);
                        desired.Y = MathHelper.Clamp(desired.Y, -7.5f, 5.5f);

                        // Stop climbing if solid tiles are within 3 tiles above Nahdir's 224px crown.
                        bool ceilingNear = Collision.SolidCollision(NPC.Bottom - new Vector2(44f, 224f + 48f), 88, 48);
                        if (ceilingNear && desired.Y < 0f)
                        {
                            desired.Y = 0f;
                        }

                        NPC.velocity = Vector2.Lerp(NPC.velocity, desired, 0.18f);
                        if (ceilingNear && NPC.velocity.Y < 0f)
                        {
                            NPC.velocity.Y = 0f;
                        }

                        if (!FlightClear(NPC.Bottom, NPC.Bottom + NPC.velocity))
                        {
                            Vector2 vertical = new(0f, NPC.velocity.Y);
                            Vector2 horizontal = new(NPC.velocity.X, 0f);
                            NPC.velocity = Vector2.Zero;
                            if (Math.Abs(horizontal.X) > 0.01f && FlightClear(NPC.Bottom, NPC.Bottom + horizontal))
                            {
                                NPC.velocity = horizontal;
                            }
                            else if (Math.Abs(vertical.Y) > 0.01f && FlightClear(NPC.Bottom, NPC.Bottom + vertical))
                            {
                                NPC.velocity = vertical;
                            }
                        }
                    }
                    else
                    {
                        NPC.velocity *= 0.85f;
                    }

                    for (int setIndex = 0; setIndex < LanceSetCount; setIndex++)
                    {
                        int setStart = 38 + setIndex * LanceSetInterval;
                        if (Event(12 + setIndex, setStart - 6))
                        {
                            facing = -1;
                            if (target.Center.X >= NPC.Center.X)
                            {
                                facing = 1;
                            }
                            aim = (target.Center - StaffHead).SafeNormalize(new Vector2(facing, 0f));
                        }

                        for (int shotIndex = 0; shotIndex < 3; shotIndex++)
                        {
                            if (Event(setIndex * 3 + shotIndex, setStart + shotIndex * 8))
                            {
                                facing = -1;
                                if (target.Center.X >= NPC.Center.X)
                                {
                                    facing = 1;
                                }
                                aim = (target.Center - StaffHead).SafeNormalize(new Vector2(facing, 0f));
                                PreparePose();
                                Vector2 velocity = aim.RotatedBy(MathHelper.ToRadians((shotIndex - 1) * 10f)) * 11f;
                                int projectile = Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity,
                                    ModContent.ProjectileType<LichIchorFragment>(), ExpertDamage.Projectile(DamageFireLance), 0f,
                                    Main.myPlayer, NPC.whoAmI, EncounterSerial, LichIchorFragment.HeavensRupture);
                                Main.projectile[projectile].netUpdate = true;
                            }
                        }
                    }

                    end = 38 + (LanceSetCount - 1) * LanceSetInterval + 52;
                    if (authority && Clock >= end && !airborne && NPC.Bottom.Y < anchor.Y - 24f)
                    {
                        airborne = true;
                        actionsInMode = 1;
                        flightTicks = 0;
                        hoverGoal = Vector2.Zero;
                        hoverClock = 0;
                        bag.Clear();
                    }
                    break;
                case Move.Underhand:
                case Move.Overhand:
                case Move.FlameCombo:
                    tell = 54;
                    int sweepRecovery = 60;
                    int sweepCockTick = 32;
                    if (surgeAttack)
                    {
                        tell = 44;
                        sweepRecovery = 44;
                        sweepCockTick = 26;
                    }
                    if (authority && (Clock < 24 || meleeRushing || (Action == Move.FlameCombo && Event(1, tell + SweepTicks + 8))))
                    {
                        int direction = Math.Sign(target.Center.X - NPC.Center.X);
                        if (direction == 0)
                        {
                            direction = -1;
                        }
                        if (facing != direction)
                        {
                            facing = direction;
                            NPC.netUpdate = true;
                        }
                    }
                    if (Event(0, 1))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero,
                            ModContent.ProjectileType<LichStaffStrike>(), ExpertDamage.Projectile(DamageSweepStrike), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    // Hold the cocked pose; if the swing cannot reach yet, walk in and wind-pull the player until it can.
                    // Push-in per swing: the body drives forward over the last pushLead ticks of the tell (half speed)
                    // plus the 10 armed ticks, covering pushDistance. Longer pushes start earlier instead of only going faster.
                    bool comboFollowUp = Action == Move.FlameCombo && Clock >= tell + SweepTicks + 8;
                    float pushDistance = SweepPushDistance;
                    int pushLead = 4;
                    if (Action == Move.Underhand)
                    {
                        pushDistance = SweepPushDistance + UnderhandExtraPush;
                    }
                    else if (Action == Move.Overhand)
                    {
                        pushDistance = SweepPushDistance * OverhandPushScale;
                        pushLead = 12;
                    }
                    else if (Action == Move.FlameCombo && !comboFollowUp)
                    {
                        pushDistance = SweepPushDistance * FlameComboOpenerPushScale;
                        pushLead = 12;
                    }
                    float sweepPush = pushDistance / (pushLead * 0.5f + 10f);
                    // Out of a wind pull the first swing homes in on the player instead of covering a fixed distance.
                    bool pullSwing = meleeRushTicks > 0 && !comboFollowUp;
                    if (pullSwing)
                    {
                        pushLead = PullSwingLead;
                    }
                    if (authority && Clock == sweepCockTick)
                    {
                        bool shouldRush = ShouldWindPull(target, pushDistance);
                        if (shouldRush != meleeRushing)
                        {
                            meleeRushing = shouldRush;
                            NPC.netUpdate = true;
                        }
                        // The rush is over (or never needed): only swing if the staff can actually reach.
                        float connectDistance = pushDistance;
                        if (pullSwing)
                        {
                            connectDistance = PullSwingMaxPush;
                        }
                        if (!meleeRushing && !SwingCanConnect(target, connectDistance, 300f, 48f))
                        {
                            Enter(Move.Neutral, 14);
                            return;
                        }
                    }
                    if (authority && Action == Move.FlameCombo && Clock == tell + SweepTicks + 9
                        && !SwingCanConnect(target, SweepPushDistance, 300f, 48f))
                    {
                        // The overhand follow-up only plays when it can land.
                        Enter(Move.Neutral, 14);
                        return;
                    }
                    GetSweep(out float sweepAngle, out float sweepExtension, out bool sweepArmed, out int sweepRelease);
                    bool sweepStarting = Clock >= sweepRelease - pushLead && Clock < sweepRelease;
                    global.AttackTelegraphing = meleeRushing || Clock < sweepRelease - 3;
                    global.AttackCommitted = !meleeRushing && Clock >= sweepRelease - 20 && Clock < sweepRelease + 10;
                    if (authority)
                    {
                        // Every swing drives the body forward through it; it only holds back at walls and ledges.
                        bool advancing = (sweepStarting || sweepArmed) && (target.Center.X - NPC.Center.X) * facing > -40f && DashLane(facing, 28f);
                        if (advancing != sweepAdvancing)
                        {
                            sweepAdvancing = advancing;
                            NPC.netUpdate = true;
                        }
                    }
                    if (meleeRushing)
                    {
                        meleeRushTicks++;
                        TickWindPull(target);
                        GroundMove();
                    }
                    else if (pullSwing && (sweepStarting || sweepArmed) && sweepAdvancing)
                    {
                        // Arrive 2 ticks into the live window, before the staff crosses level (3-5 ticks in).
                        NPC.velocity.X = PullSwingVelocity(target, sweepRelease + 2, SweepPushSpeed * 0.5f);
                        GroundMove();
                    }
                    else if ((sweepStarting || sweepArmed) && sweepAdvancing)
                    {
                        float pushSpeed = sweepPush;
                        if ((target.Center.X - NPC.Center.X) * facing < 70f)
                        {
                            // Already on top of the player: a shorter, heavier step-in instead of none.
                            pushSpeed = SweepPushSpeed * 0.5f;
                        }
                        if (sweepStarting && !sweepArmed)
                        {
                            pushSpeed *= 0.5f;
                        }
                        NPC.velocity.X = facing * pushSpeed;
                        GroundMove();
                    }
                    else if (Clock < sweepCockTick && (target.Center.X - NPC.Center.X) * facing > 80f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * PullWalkSpeed, 0.2f);
                        GroundMove();
                    }
                    else
                    {
                        NPC.velocity.X *= 0.65f;
                    }
                    if (phase >= 2 && (Action == Move.Underhand || Action == Move.Overhand) && Event(2, tell + SweepTicks + 16))
                    {
                        // Phase 2+ dodge-behind punish: if the player rolled behind Lich, pivot straight into a follow-up.
                        float behindDelta = (target.Center.X - NPC.Center.X) * facing;
                        if (behindDelta < -24f && Math.Abs(target.Center.X - NPC.Center.X) < 200f
                            && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 96f && Main.rand.NextFloat() < 0.50f)
                        {
                            facing = -facing;
                            if (Math.Abs(target.Center.X - NPC.Center.X) <= 120f)
                            {
                                Enter(Move.Reaping, 0);
                                return;
                            }
                            if (IsTargetOnGroundLevel(target))
                            {
                                Enter(Move.FireWaveSlam, 0);
                                return;
                            }
                        }
                    }
                    end = tell + SweepTicks + sweepRecovery;
                    if (Action == Move.FlameCombo)
                    {
                        end += 8 + 20 + SweepTicks;
                    }
                    break;
                case Move.FireWaveSlam:
                    int slamTell = FireWaveSlamTell;
                    int slamRecovery = 52;
                    if (surgeAttack)
                    {
                        slamTell = FireWaveSlamPressureTell;
                        slamRecovery = 38;
                    }
                    tell = slamTell;
                    if (authority && Clock < slamTell - 18)
                    {
                        int slamDirection = Math.Sign(target.Center.X - NPC.Center.X);
                        if (slamDirection == 0)
                        {
                            slamDirection = facing;
                        }
                        if (facing != slamDirection)
                        {
                            facing = slamDirection;
                            NPC.netUpdate = true;
                        }
                    }
                    if (Event(0, 1))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero,
                            ModContent.ProjectileType<LichStaffStrike>(), ExpertDamage.Projectile(DamageSlamStrike), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    if (Event(1, slamTell + 6))
                    {
                        float slamX = NPC.Bottom.X + facing * 48f;
                        Vector2 slamFloor = new(slamX, NPC.Bottom.Y);
                        if (TryFloor(slamX, NPC.Bottom.Y - 32f, 96f, out Vector2 foundFloor))
                        {
                            slamFloor = foundFloor;
                        }
                        mark = slamFloor;
                        Vector2 waveOrigin = new(slamFloor.X, slamFloor.Y - 26f);
                        int wave = Projectile.NewProjectile(
                            NPC.GetSource_FromAI(),
                            waveOrigin,
                            new Vector2(facing * LichFireWave.WaveSpeed, 0f),
                            ModContent.ProjectileType<LichFireWave>(),
                            ExpertDamage.Projectile(DamageFireWave),
                            3f,
                            Main.myPlayer,
                            NPC.whoAmI,
                            EncounterSerial);
                        Main.projectile[wave].netUpdate = true;
                    }
                    int slamCockTick = slamTell - 18;
                    if (authority && Clock == slamCockTick)
                    {
                        bool shouldRush = ShouldWindPull(target, SlamLurchSpeed * 8f);
                        if (shouldRush != meleeRushing)
                        {
                            meleeRushing = shouldRush;
                            NPC.netUpdate = true;
                        }
                    }
                    global.AttackTelegraphing = meleeRushing || Clock < slamTell - 10;
                    global.AttackCommitted = !meleeRushing && Clock >= slamTell - 10 && Clock < slamTell + FireWaveSlamStrikeTicks;
                    if (meleeRushing)
                    {
                        meleeRushTicks++;
                        TickWindPull(target);
                        GroundMove();
                    }
                    else if (meleeRushTicks > 0 && Clock >= slamTell - 16 && Clock < slamTell + FireWaveSlamStrikeTicks
                        && (target.Center.X - NPC.Center.X) * facing > -40f && DashLane(facing, 28f))
                    {
                        // Out of a wind pull: home in, arriving 3 ticks into the strike as the staff comes down in front.
                        NPC.velocity.X = PullSwingVelocity(target, slamTell + 3, 3f);
                        GroundMove();
                    }
                    else if (Clock < slamCockTick && (target.Center.X - NPC.Center.X) * facing > 130f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * PullWalkSpeed, 0.2f);
                        GroundMove();
                    }
                    else if (Clock >= slamTell - 3 && Clock < slamTell + FireWaveSlamStrikeTicks + 4 && DashLane(facing, 28f))
                    {
                        // Body lurches through the slam so the strike and the wave it throws have weight behind them.
                        float lurch = 1f - MathHelper.Clamp((Clock - (slamTell - 3f)) / (FireWaveSlamStrikeTicks + 7f), 0f, 1f);
                        NPC.velocity.X = facing * MathHelper.Lerp(3f, SlamLurchSpeed, lurch);
                        GroundMove();
                    }
                    else
                    {
                        NPC.velocity.X *= 0.72f;
                    }
                    end = slamTell + FireWaveSlamStrikeTicks + slamRecovery;
                    break;
                case Move.StaffDash:
                    tell = DashTell;
                    if (Clock < DashTell - 20)
                    {
                        facing = Math.Sign(target.Center.X - NPC.Center.X);
                        if (facing == 0)
                        {
                            facing = dashDirection;
                        }
                    }
                    if (Event(1, DashTell - 20))
                    {
                        dashDirection = facing;
                    }
                    if (Event(0, DashTell))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, Vector2.Zero,
                            ModContent.ProjectileType<LichStaffStrike>(), ExpertDamage.Projectile(DamageDashStrike), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    if (Clock >= DashTell && Clock < DashTell + DashTicks && !dashStopped)
                    {
                        if (authority)
                        {
                            // The probe starts 18px above the feet: single-tile rises are climbed by StepOver, not walls.
                            bool hitWall = NPC.collideX || Collision.SolidCollision(NPC.Bottom + new Vector2(dashDirection * 24f - 44f, -194f), 88, 176);
                            bool noGround = !TryFloor(NPC.Bottom.X + dashDirection * 32f, NPC.Bottom.Y - 32f, 160f, out _);
                            bool overshotTarget = Clock >= DashTell + 22 && (NPC.Center.X - target.Center.X) * dashDirection > 320f;
                            if (hitWall || noGround || overshotTarget)
                            {
                                dashStopped = true;
                                Clock = Math.Max(Clock, DashTell + DashTicks);
                                NPC.netUpdate = true;
                            }
                        }
                        NPC.velocity.X = dashDirection * DashSpeed;
                        if (dashStopped)
                        {
                            NPC.velocity.X = 0f;
                        }
                        GroundMove();
                    }
                    else
                    {
                        NPC.velocity.X *= 0.75f;
                    }
                    facing = dashDirection;
                    global.AttackCommitted = Clock >= DashTell - 20 && Clock < DashTell + DashTicks && !dashStopped;
                    if (phase >= 2 && Event(2, DashTell + DashTicks + 14))
                    {
                        // Phase 2+ back-turn finisher: pivot after rushing past to cleave or send a fire wave.
                        float horizontalGap = Math.Abs(target.Center.X - NPC.Center.X);
                        if (horizontalGap <= 360f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 100f && Main.rand.NextFloat() < 0.55f)
                        {
                            int pivotFacing = Math.Sign(target.Center.X - NPC.Center.X);
                            if (pivotFacing != 0)
                            {
                                facing = pivotFacing;
                            }

                            if (horizontalGap <= 140f)
                            {
                                Enter(Move.Overhand, 0);
                                return;
                            }

                            if (IsTargetOnGroundLevel(target))
                            {
                                Enter(Move.FireWaveSlam, 0);
                                return;
                            }
                        }
                    }
                    int dashRecovery = 60;
                    if (surgeAttack)
                    {
                        dashRecovery = 40;
                    }
                    end = DashTell + DashTicks + dashRecovery;
                    break;
                case Move.FlankVolley:
                    tell = FlankFirstVolley;
                    if (Event(7, FlankFirstVolley - 12) || Event(8, FlankSecondVolley - 12))
                    {
                        aim = (target.Center - StaffHead).SafeNormalize(new Vector2(facing, 0f));
                    }
                    if (Event(9, FlankTravelStart))
                    {
                        if (!PlanHoverPass(target))
                        {
                            Enter(Move.Neutral, 45);
                            return;
                        }
                    }
                    for (int volley = 0; volley < 2; volley++)
                    {
                        int firstTick = FlankFirstVolley;
                        if (volley == 1)
                        {
                            firstTick = FlankSecondVolley;
                        }
                        for (int index = 0; index < 3; index++)
                        {
                            if (Event(volley * 3 + index, firstTick + index * 8))
                            {
                                Vector2 velocity = aim.RotatedBy(MathHelper.ToRadians((index - 1) * 10f)) * 10f;
                                Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorFragment>(), ExpertDamage.Projectile(DamageFlankVolley), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                            }
                        }
                    }
                    end = FlankSecondVolley + 68;
                    break;
                case Move.Rain:
                    // Phase 3 Cinder Cataclysm: hover high, channel an overhead vortex, and rain 12 telegraphed fiery meteors.
                    tell = 44;
                    NPC.noGravity = true;
                    if (Clock < 164)
                    {
                        Vector2 zenith = new(target.Center.X + hoverSide * 220f, target.Bottom.Y - 260f);
                        Vector2 climb = (zenith - NPC.Bottom) * 0.08f;
                        climb.X = MathHelper.Clamp(climb.X, -4.2f, 4.2f);
                        climb.Y = MathHelper.Clamp(climb.Y, -4.5f, 3.0f);
                        bool ceilingClose = Collision.SolidCollision(NPC.Bottom - new Vector2(44f, 224f + 48f), 88, 48);
                        if (ceilingClose && climb.Y < 0f)
                        {
                            climb.Y = 0f;
                        }
                        if (FlightClear(NPC.Bottom, NPC.Bottom + climb))
                        {
                            NPC.velocity = Vector2.Lerp(NPC.velocity, climb, 0.18f);
                        }
                        else
                        {
                            NPC.velocity *= 0.85f;
                        }
                    }
                    else
                    {
                        NPC.velocity *= 0.88f;
                    }

                    for (int index = 0; index < CataclysmMeteorCount; index++)
                    {
                        if (Event(index, 44 + index * 10))
                        {
                            float spreadOffset = (index - (CataclysmMeteorCount - 1) * 0.5f) * 86f + Main.rand.NextFloat(-40f, 40f);
                            float landingX = target.Center.X + spreadOffset;
                            if (index % 3 == 0)
                            {
                                landingX = target.Center.X + Main.rand.NextFloat(-120f, 120f);
                            }

                            float floorY = target.Bottom.Y;
                            if (TryFloor(landingX, target.Bottom.Y - 220f, 480f, out Vector2 meteorFloor))
                            {
                                floorY = meteorFloor.Y;
                            }

                            Vector2 meteorVelocity = new(facing * 5.2f, 17.5f);
                            float dropTicks = 28f;
                            Vector2 spawnPoint = new(landingX - meteorVelocity.X * dropTicks, floorY - meteorVelocity.Y * dropTicks);
                            int meteor = Projectile.NewProjectile(
                                NPC.GetSource_FromAI(),
                                spawnPoint,
                                meteorVelocity,
                                ModContent.ProjectileType<LichCataclysmMeteor>(),
                                ExpertDamage.Projectile(DamageMeteor),
                                2f,
                                Main.myPlayer,
                                NPC.whoAmI,
                                EncounterSerial,
                                floorY);
                            Main.projectile[meteor].netUpdate = true;
                        }
                    }
                    end = 44 + (CataclysmMeteorCount - 1) * 10 + 58;
                    break;
                case Move.Skulls:
                    tell = SkullPassTell;
                    if (Event(8, SkullPassTell - 1))
                    {
                        if (!PlanHoverPass(target))
                        {
                            Enter(Move.Neutral, 45);
                            return;
                        }
                    }
                    for (int index = 0; index < SkullPassCount; index++)
                    {
                        if (Event(index, SkullPassTell + index * SkullPassInterval))
                        {
                            aim = (target.Center - StaffHead).SafeNormalize(Vector2.UnitY);
                            PreparePose();
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, aim * 6f, ModContent.ProjectileType<LichFuneralSkull>(), ExpertDamage.Projectile(DamageSkull), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, NPC.target);
                        }
                    }
                    end = SkullPassTell + (SkullPassCount - 1) * SkullPassInterval + 44;
                    break;
                case Move.Wheel:
                    if (wheelStage == 1)
                    {
                        tell = WheelTeleportTicks;
                        NPC.velocity *= 0.8f;
                        global.AttackCommitted = true;
                        if (Event(0, WheelTeleportTicks))
                        {
                            if (!Collision.SolidCollision(destination - new Vector2(44f, 224f), 88, 224))
                            {
                                mark = NPC.Bottom;
                                NPC.Bottom = destination;
                                previousFeet = destination;
                                lastBodyX = NPC.position.X;
                                NPC.velocity = Vector2.Zero;
                                anchor = destination;
                                hoverGoal = destination;
                                hoverClock = 120;
                                facing = -1;
                                if (target.Center.X >= NPC.Center.X)
                                {
                                    facing = 1;
                                }
                            }
                            wheelStage = 2;
                            Clock = 0;
                            fired = 0;
                            sequence++;
                            NPC.netUpdate = true;
                            return;
                        }
                        break;
                    }

                    tell = 72;
                    if (Event(7, 36))
                    {
                        aim = (target.Center - NPC.Center).SafeNormalize(new Vector2(facing, 0f));
                    }
                    if (Event(0, 72))
                    {
                        for (int index = 0; index < WheelSkulls; index++)
                        {
                            Vector2 direction = aim.RotatedBy((index + 0.5f) * MathHelper.TwoPi / WheelSkulls);
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center + direction * 120f, direction * 8f, ModContent.ProjectileType<LichFuneralSkull>(), ExpertDamage.Projectile(DamageSkull), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, -1f);
                        }
                    }
                    if (phase >= 2 && Event(1, 42))
                    {
                        for (int index = 0; index < 12; index++)
                        {
                            Vector2 direction = aim.RotatedBy(index * MathHelper.TwoPi / 12f);
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center + direction * 100f, direction * 3f,
                                ModContent.ProjectileType<LichShadowflame>(), ExpertDamage.Projectile(DamageShadowflame), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                        }
                    }
                    if (wheelStage == 0 && Event(2, 84))
                    {
                        // 50% chance to spend 30 ticks teleporting to the player's flank for a second Skull Wheel.
                        if (Main.rand.NextBool() && FindWheelFlank(target, out Vector2 flankDestination))
                        {
                            destination = flankDestination;
                            wheelStage = 1;
                            Clock = 0;
                            fired = 0;
                            sequence++;
                            NPC.netUpdate = true;
                            return;
                        }
                    }
                    end = 114;
                    break;
                case Move.LandingStep:
                case Move.Step:
                    int stepTell = TeleportTell;
                    tell = stepTell;
                    bool landingStep = Action == Move.LandingStep;
                    if (landingStep && airborne)
                    {
                        NPC.velocity = Vector2.Zero;
                    }
                    if (!landingStep && phase == 3 && !stepAmbush)
                    {
                        for (int index = 0; index < 8; index++)
                        {
                            if (Event(index + 1, 12 + index * 10))
                            {
                                Vector2 velocity = new Vector2(0f, -9f).RotatedBy(MathHelper.ToRadians((index - 3.5f) * 26f / 7f));
                                Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorBolt>(), ExpertDamage.Projectile(DamageIchorRain), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, (float)Move.Rain);
                            }
                        }
                    }
                    if (Event(0, stepTell))
                    {
                        // Recheck support at release. Never blink into a tile placed during the tell.
                        bool clear = !Collision.SolidCollision(destination - new Vector2(44f, 224f), 88, 224);
                        if (landingStep && (!clear || !TryFloor(destination.X, destination.Y - 8f, 32f, out Vector2 support) || support != destination))
                        {
                            Enter(Move.Landing, 0);
                            return;
                        }
                        if (clear)
                        {
                            mark = NPC.Bottom;
                            NPC.Bottom = destination;
                            previousFeet = destination;
                            lastBodyX = NPC.position.X;
                            NPC.velocity = Vector2.Zero;
                            anchor = destination;
                            hoverGoal = destination + new Vector2(-facing * 90f, 0f);
                            hoverClock = 90;

                            if (landingStep)
                            {
                                airborne = false;
                                NPC.noGravity = false;
                                NPC.netUpdate = true;
                                return;
                            }

                            if (stepAmbush)
                            {
                                // Teleport Ambush lands grounded beside the player and chains directly into a melee opener.
                                airborne = false;
                                NPC.noGravity = false;
                                actionsInMode = 0;
                                facing = -1;
                                if (target.Center.X >= NPC.Center.X)
                                {
                                    facing = 1;
                                }
                                if (Math.Abs(target.Center.X - NPC.Center.X) <= 140f)
                                {
                                    Enter(Move.Underhand, 0);
                                    return;
                                }
                                if (IsTargetOnGroundLevel(target))
                                {
                                    Enter(Move.FireWaveSlam, 0);
                                    return;
                                }
                                Enter(Move.Overhand, 0);
                                return;
                            }

                            int vessel = NPC.NewNPC(NPC.GetSource_FromAI(), (int)StaffHead.X, (int)StaffHead.Y, ModContent.NPCType<LichIchorVessel>(), 0, NPC.whoAmI, EncounterSerial, phase);
                            if (vessel < Main.maxNPCs)
                            {
                                Main.npc[vessel].Center = StaffHead;
                                Main.npc[vessel].velocity = new Vector2(-facing * 2.5f, -5.5f);
                                Main.npc[vessel].netUpdate = true;
                            }
                        }
                    }
                    if (landingStep)
                    {
                        // Keep the arrival visible for the normal teleport effect, with no attack follow-up.
                        if (authority && Clock >= stepTell + 9)
                        {
                            Enter(Move.Neutral, 24);
                        }
                        return;
                    }
                    if (!stepAmbush && phase >= 2 && Event(9, stepTell + 18))
                    {
                        // Phase 2+ releases a second staggered Cinder-Soul Comet on the opposite shoulder for a twin-arc pincer.
                        int secondVessel = NPC.NewNPC(NPC.GetSource_FromAI(), (int)StaffHead.X, (int)StaffHead.Y, ModContent.NPCType<LichIchorVessel>(), 0, NPC.whoAmI, EncounterSerial, phase);
                        if (secondVessel < Main.maxNPCs)
                        {
                            Main.npc[secondVessel].Center = StaffHead + new Vector2(facing * 18f, -10f);
                            Main.npc[secondVessel].velocity = new Vector2(facing * 3.5f, -4.5f);
                            Main.npc[secondVessel].netUpdate = true;
                        }
                    }
                    end = stepTell + 56;
                    break;
                case Move.Reaping:
                    tell = 44;
                    int reapingCockTick = 24;
                    if (Event(0, 1))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero, ModContent.ProjectileType<LichStaffStrike>(), ExpertDamage.Projectile(DamageReapingStrike), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    if (authority && Clock == reapingCockTick)
                    {
                        bool shouldRush = ShouldWindPull(target, ReapingPushSpeed * 16f);
                        if (shouldRush != meleeRushing)
                        {
                            meleeRushing = shouldRush;
                            NPC.netUpdate = true;
                        }
                        // A low sweep: skip it when the player is out of reach or up in the air above it.
                        float reapingConnect = ReapingPushSpeed * 16f;
                        if (meleeRushTicks > 0)
                        {
                            reapingConnect = PullSwingMaxPush;
                        }
                        if (!meleeRushing && !SwingCanConnect(target, reapingConnect, 150f, 48f))
                        {
                            Enter(Move.Neutral, 14);
                            return;
                        }
                    }
                    // Out of a wind pull the push-in starts early and homes in; the staff itself goes live at tick 49.
                    int reapingDriveStart = 45;
                    if (meleeRushTicks > 0)
                    {
                        reapingDriveStart = 49 - PullSwingLead;
                    }
                    bool reapingActive = !meleeRushing && Clock >= reapingDriveStart && Clock < 61;
                    if (authority)
                    {
                        bool advancing = reapingActive && (target.Center.X - NPC.Center.X) * facing > -40f && DashLane(facing, 28f);
                        if (advancing != sweepAdvancing)
                        {
                            sweepAdvancing = advancing;
                            NPC.netUpdate = true;
                        }
                    }
                    if (meleeRushing)
                    {
                        meleeRushTicks++;
                        TickWindPull(target);
                        GroundMove();
                    }
                    else if (meleeRushTicks > 0 && reapingActive && sweepAdvancing)
                    {
                        NPC.velocity.X = PullSwingVelocity(target, 51, ReapingPushSpeed * 0.5f);
                        GroundMove();
                    }
                    else if (reapingActive && sweepAdvancing)
                    {
                        float reapPush = ReapingPushSpeed;
                        if ((target.Center.X - NPC.Center.X) * facing < 70f)
                        {
                            reapPush *= 0.5f;
                        }
                        NPC.velocity.X = facing * reapPush;
                        GroundMove();
                    }
                    else if (Clock < reapingCockTick && (target.Center.X - NPC.Center.X) * facing > 75f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * PullWalkSpeed, 0.2f);
                        GroundMove();
                    }
                    else
                    {
                        NPC.velocity.X *= 0.72f;
                    }
                    if (authority && !meleeRushing)
                    {
                        // The burning staff head drags low along the floor, leaving a short jumpable flame trail
                        // that carries on a few columns past where the sweep ends.
                        if (Clock == 45)
                        {
                            reapTrailX = float.NaN;
                        }
                        if (Clock >= 45 && Clock < 61)
                        {
                            float headX = StaffHead.X;
                            if (float.IsNaN(reapTrailX) || Math.Abs(headX - reapTrailX) >= 28f)
                            {
                                reapTrailX = headX;
                                SpawnReapingFlame(headX);
                            }
                        }
                        if (Clock == 61 && !float.IsNaN(reapTrailX))
                        {
                            for (int index = 1; index <= ReapingTrailOvershoot; index++)
                            {
                                SpawnReapingFlame(reapTrailX + facing * 28f * index);
                            }
                        }
                    }
                    end = 132;
                    break;
                case Move.Fault:
                    tell = 52;
                    if (Event(0, 52))
                    {
                        // 4x-range Seismic Fissure Cascade: 16/18/20 staggered jagged stone spikes (~1664..2080px reach).
                        int spikeCount = 16;
                        if (phase == 2)
                        {
                            spikeCount = 18;
                        }
                        else if (phase >= 3)
                        {
                            spikeCount = 20;
                        }

                        float startX = StaffButt.X + facing * 42f;
                        for (int index = 0; index < spikeCount; index++)
                        {
                            float sampleX = startX + facing * (index * 104f);
                            if (TryFloor(sampleX, NPC.Bottom.Y - 128f, 320f, out Vector2 floor))
                            {
                                int spike = Projectile.NewProjectile(
                                    NPC.GetSource_FromAI(),
                                    floor - new Vector2(0f, 64f),
                                    Vector2.Zero,
                                    ModContent.ProjectileType<LichStoneSpike>(),
                                    ExpertDamage.Projectile(DamageFissureSpike),
                                    3f,
                                    Main.myPlayer,
                                    NPC.whoAmI,
                                    EncounterSerial,
                                    index * 4f);
                                Main.projectile[spike].Bottom = floor;
                                Main.projectile[spike].netUpdate = true;
                            }
                        }
                    }
                    end = 104;
                    break;
                case Move.Crag:
                    tell = 88;
                    if (Event(0, 88))
                    {
                        SpawnCrag(destination, mark, 0, false);
                        // Below 70% HP the slab chains (2 total); below 30% it chains to 6, every 90 ticks,
                        // while Lich keeps choosing other attacks.
                        cragChainLeft = 0;
                        if (NPC.life <= NPC.lifeMax * 0.3f)
                        {
                            cragChainLeft = 5;
                        }
                        else if (NPC.life <= NPC.lifeMax * 0.7f)
                        {
                            cragChainLeft = 1;
                        }
                        cragChainTimer = CragChainInterval;
                    }
                    end = 152;
                    break;
                case Move.Tombfall:
                    tell = 72;
                    if (Event(7, 24))
                    {
                        if (!TryFloor(target.Center.X, target.Bottom.Y - 32f, 320f, out mark))
                        {
                            Enter(Move.Neutral, 30);
                            return;
                        }
                    }
                    if (Event(0, 72))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), mark, Vector2.Zero, ModContent.ProjectileType<LichLandingPulse>(), ExpertDamage.Projectile(DamageTombfallPulse), 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                        if (phase >= 2)
                        {
                            // Phase 2+ ruptures two flanking jagged stone spikes out of the earth around the Tombfall impact.
                            foreach (int side in new[] { -1, 1 })
                            {
                                float flankX = mark.X + side * 96f;
                                if (TryFloor(flankX, mark.Y - 64f, 160f, out Vector2 flankFloor))
                                {
                                    int spike = Projectile.NewProjectile(
                                        NPC.GetSource_FromAI(),
                                        flankFloor - new Vector2(0f, 64f),
                                        Vector2.Zero,
                                        ModContent.ProjectileType<LichStoneSpike>(),
                                        ExpertDamage.Projectile(DamageFlankSpike),
                                        2f,
                                        Main.myPlayer,
                                        NPC.whoAmI,
                                        EncounterSerial,
                                        4f);
                                    Main.projectile[spike].Bottom = flankFloor;
                                    Main.projectile[spike].netUpdate = true;
                                }
                            }
                        }
                    }
                    end = 124;
                    break;
                case Move.Takeoff:
                    global.AttackCommitted = true;
                    NPC.noGravity = true;
                    NPC.velocity.X = 0f;
                    NPC.velocity.Y = MathHelper.Clamp((destination.Y - NPC.Bottom.Y) * 0.10f, -4f, 0f);
                    bool ceilingBlocked = !FlightClear(NPC.Bottom, NPC.Bottom + NPC.velocity);
                    if (ceilingBlocked)
                    {
                        NPC.velocity.Y = 0f;
                    }
                    if (authority && (Clock >= 36 || ceilingBlocked))
                    {
                        airborne = true;
                        anchor = NPC.Bottom;
                        actionsInMode = 0;
                        flightTicks = 0;
                        hoverGoal = Vector2.Zero;
                        hoverClock = 0;
                        flightReplan = 0;
                        bag.Clear();
                        Enter(Move.Neutral, 24);
                    }
                    return;
                case Move.Landing:
                case Move.Stagger:
                    if (Action == Move.Stagger && airborne)
                    {
                        // Airborne stagger: his lift falters and he sinks while the generic stagger holds his slide.
                        NPC.velocity.Y = Math.Min(NPC.velocity.Y + 0.08f, 2f);
                        if (authority && Clock >= 45 && NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer <= 0)
                        {
                            Enter(Move.Neutral, 30);
                        }
                        return;
                    }
                    if (airborne && Action == Move.Landing)
                    {
                        if (!authority)
                        {
                            return;
                        }

                        if (destination == Vector2.Zero || Vector2.DistanceSquared(NPC.Bottom, destination) > 8f * 8f)
                        {
                            // Ignore sub-pixel jitter. A real detour can move away from the goal, so
                            // track movement from a checkpoint and cap looping routes separately.
                            if (destination != Vector2.Zero && Vector2.DistanceSquared(NPC.Bottom, landingCheckpoint) >= 4f * 4f)
                            {
                                landingCheckpoint = NPC.Bottom;
                                landingProgressTick = Clock;
                            }
                            if (Clock - landingProgressTick >= LandingStallTicks || Clock >= 300)
                            {
                                RecoverLanding(target);
                            }
                            return;
                        }
                    }
                    if (!authority && airborne)
                    {
                        return;
                    }
                    if (airborne)
                    {
                        NPC.netUpdate = true;
                    }
                    airborne = false;
                    NPC.noGravity = false;
                    NPC.velocity.X *= 0.8f;
                    if (authority && NPC.collideY && Clock >= 30 && (Action != Move.Stagger || NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer <= 0))
                    {
                        actionsInMode = 0;
                        bag.Clear();
                        Enter(Move.Neutral, 24);
                    }
                    return;
                case Move.PhaseCue:
                    tell = 42;
                    end = 64;
                    NPC.velocity *= 0.85f;
                    break;
                case Move.Death:
                    airborne = false;
                    NPC.noGravity = false;
                    NPC.velocity.X *= 0.85f;
                    NPC.dontTakeDamage = true;
                    NPC.Opacity = MathHelper.Clamp((60f - Clock) / 20f, 0f, 1f);
                    if (authority && Clock >= 60)
                    {
                        NPC.dontTakeDamage = false;
                        NPC.life = 0;
                        NPC.checkDead();
                    }
                    return;
            }

            if (Clock < tell * 0.66f && Action != Move.Reaping)
            {
                global.AttackTelegraphing = true;
            }
            else if (Clock <= tell || (Action == Move.Reaping && Clock < 61))
            {
                global.AttackCommitted = true;
            }
            if (authority && end > 0 && Clock >= end)
            {
                int restTicks = 18;
                if (phase >= 2)
                {
                    restTicks = 13;
                }
                Enter(Move.Neutral, restTicks);
            }
        }

        // Underhand -180° to 40°, overhand reversed. Tell 54t (44t in surge), then 16t SmoothStep, peak 20.5°/t.
        // Live ticks 4–13 only. Combo releases are 44t apart. The final 2t and 60t recovery (44t in surge) are safe.
        internal void GetSweep(out float angle, out float extension, out bool armed, out int releaseTick)
        {
            int tell = 54;
            int recovery = 60;
            if (surgeAttack)
            {
                tell = 44;
                recovery = 44;
            }
            int localClock = Clock;
            int offset = 0;
            bool overhand = Action == Move.Overhand;
            if (Action == Move.FlameCombo && Clock >= tell + SweepTicks + 8)
            {
                offset = tell + SweepTicks + 8;
                localClock -= offset;
                tell = 20;
                overhand = true;
            }
            float beginning = -180f;
            float ending = 40f;
            if (overhand)
            {
                beginning = 40f;
                ending = -180f;
            }
            angle = beginning;
            if (localClock < tell)
            {
                if (offset == 0)
                {
                    float windup = MathHelper.Clamp(localClock / (float)Math.Min(32, tell), 0f, 1f);
                    angle = MathHelper.SmoothStep(0f, beginning, windup);
                }
            }
            else if (localClock <= tell + SweepTicks)
            {
                float strike = (localClock - tell) / (float)SweepTicks;
                angle = MathHelper.SmoothStep(beginning, ending, strike);
            }
            else
            {
                angle = ending;
                if (Action != Move.FlameCombo || overhand)
                {
                    float after = localClock - tell - SweepTicks;
                    if (after < 18f)
                    {
                        angle += Math.Sign(ending - beginning) * 6f * MathF.Sin(after * MathHelper.Pi / 18f);
                    }
                    else
                    {
                        angle = MathHelper.SmoothStep(ending, 0f, MathHelper.Clamp((after - 18f) / (recovery - 18f), 0f, 1f));
                    }
                }
            }
            extension = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 24f, 0f, 1f));
            if ((Action != Move.FlameCombo || overhand) && localClock > tell + SweepTicks + 18)
            {
                float returning = (localClock - tell - SweepTicks - 18f) / (recovery - 18f);
                extension *= MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp(returning, 0f, 1f));
            }
            armed = localClock >= tell + 4 && localClock < tell + 14;
            releaseTick = offset + tell + 4;
        }

        internal void PreparePose()
        {
            string motion = "idle";
            float movement = MathHelper.Clamp(Math.Abs(NPC.velocity.X) / 1.8f, 0f, 1f);
            if (airborne || Action == Move.Takeoff || (Action == Move.Lance && Clock >= 6))
            {
                motion = "hover";
            }
            else if (movement > 0.05f)
            {
                motion = "walk";
            }
            string clip = "idle";
            float poseTick = 0f;
            if (Action == Move.Neutral && jumpClock >= 0)
            {
                clip = "jump";
                poseTick = Math.Min(100f, 20f + jumpClock * 2f);
                movement = 0f;
            }
            if (Action == Move.StaffDash || Action == Move.FireWaveSlam || IsStaffSweep)
            {
                clip = "idle";
                // Keep leg stride active during short pre-melee run-in bursts so he visibly runs into his swing.
                bool runningIntoSwing = (Action == Move.FireWaveSlam || IsStaffSweep) && Math.Abs(NPC.velocity.X) > 0.6f && !StaffDamageActive;
                if (!runningIntoSwing)
                {
                    motion = "idle";
                    movement = 0f;
                }
            }
            else if (Action == Move.Reaping)
            {
                clip = "staff_low_sweep";
                poseTick = Clock;
                if (Math.Abs(NPC.velocity.X) <= 0.6f || StaffDamageActive)
                {
                    movement = 0f;
                }
            }
            else if (Action != Move.Neutral && Action != Move.Landing && Action != Move.Stagger && Action != Move.Death)
            {
                clip = "magic_telegraph";
                int tell = 38;
                if (Action == Move.Skulls)
                {
                    tell = SkullPassTell;
                }
                if (Action == Move.Wheel)
                {
                    tell = 72;
                    if (wheelStage == 1)
                    {
                        tell = WheelTeleportTicks;
                    }
                }
                if (Action == Move.Crag)
                {
                    tell = 88;
                }
                if (Action == Move.Step || Action == Move.LandingStep)
                {
                    tell = TeleportTell;
                }
                if (Action == Move.Rain)
                {
                    tell = 44;
                }
                if (Action == Move.FlankVolley)
                {
                    tell = FlankFirstVolley;
                }
                if (Action == Move.Tombfall)
                {
                    tell = 72;
                }
                poseTick = Math.Min(64f, Clock * 64f / tell);
                int holdUntil = tell + 16;
                if (Action == Move.Lance)
                {
                    holdUntil = 38 + (LanceSetCount - 1) * LanceSetInterval + 16;
                }
                else if (Action == Move.Skulls)
                {
                    holdUntil = SkullPassTell + (SkullPassCount - 1) * SkullPassInterval;
                }
                else if (Action == Move.FlankVolley)
                {
                    holdUntil = FlankSecondVolley + 16;
                }
                else if (Action == Move.Rain)
                {
                    holdUntil = 128;
                }
                if (Clock > holdUntil)
                {
                    poseTick = Math.Min(112f, 64f + Clock - holdUntil);
                }
            }
            float staggerPose = StaggerPoseAmount();
            rig.Hunch = staggerPose * (16f + MathF.Sin(Clock * 0.13f) * 2.5f); // heaving, winded lean
            rig.HeadDroop = staggerPose * 14f;
            rig.Evaluate(clip, poseTick, motion, stride, movement);
            rig.GripSlide = gripSlide;
            if (IsStaffSweep)
            {
                GetSweep(out float angle, out float extension, out bool armed, out int release);
                float lift = MathHelper.Clamp((angle + 180f) / 220f, 0f, 1f);
                rig.PoseDash(extension, lift);
                rig.AimStaff(angle, extension);
            }
            if (Action == Move.FireWaveSlam)
            {
                int slamTell = FireWaveSlamTell;
                int slamRecovery = 52;
                if (surgeAttack)
                {
                    slamTell = FireWaveSlamPressureTell;
                    slamRecovery = 38;
                }
                if (Clock < slamTell)
                {
                    float windup = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / (float)Math.Max(1, slamTell - 10), 0f, 1f));
                    rig.PoseDash(windup, windup);
                    rig.AimStaff(MathHelper.Lerp(0f, 58f, windup), windup);
                }
                else if (Clock <= slamTell + FireWaveSlamStrikeTicks)
                {
                    float strike = MathHelper.SmoothStep(0f, 1f, (Clock - slamTell) / (float)FireWaveSlamStrikeTicks);
                    rig.PoseDash(1f, 1f - strike);
                    rig.AimStaff(MathHelper.Lerp(58f, -155f, strike), 1f);
                }
                else
                {
                    float after = Clock - slamTell - FireWaveSlamStrikeTicks;
                    float hold = 1f;
                    if (after > 20f)
                    {
                        hold = MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp((after - 20f) / Math.Max(1f, slamRecovery - 20f), 0f, 1f));
                    }
                    rig.PlantStaff(hold);
                }
            }
            if (Action == Move.StaffDash)
            {
                float amount = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 36f, 0f, 1f));
                if (Clock > DashTell + DashTicks)
                {
                    amount *= MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp((Clock - DashTell - DashTicks) / 50f, 0f, 1f));
                }
                rig.PoseDash(amount);
            }
            if (Action == Move.SummonCentipede)
            {
                rig.PoseSummon(MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 70f, 0f, 1f)));
            }
            if (Action == Move.PhaseCue)
            {
                float cueLift = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 32f, 0f, 1f));
                cueLift *= MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp((Clock - 46f) / 18f, 0f, 1f));
                rig.PoseSummon(cueLift);
            }
            if (Action == Move.Rain)
            {
                float stormLift = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 30f, 0f, 1f));
                stormLift *= MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp((Clock - 164f) / 30f, 0f, 1f));
                rig.PoseSummon(stormLift);
            }
            if (Action == Move.Lance || Action == Move.Skulls || Action == Move.FlankVolley)
            {
                Vector2 direction = aim;
                if (facing > 0)
                {
                    direction.X = -direction.X;
                }
                float angle = MathHelper.ToDegrees(direction.ToRotation()) + 90f;
                rig.AimStaff(angle, MathHelper.Clamp(Clock / 30f, 0f, 1f));
            }
            if (Action == Move.Fault)
            {
                // Both hands rise overhead through the tell, then drive the staff down into the ground on release.
                float raise = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 22f, 0f, 1f));
                float slam = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((Clock - (FaultTell - 6f)) / 6f, 0f, 1f));
                float settle = MathHelper.SmoothStep(1f, 0f, MathHelper.Clamp((Clock - (FaultTell + 30f)) / 20f, 0f, 1f));
                rig.PlantStaff(slam * settle);
                rig.PoseSummon(raise * (1f - slam));
            }
            if (Action == Move.Tombfall)
            {
                rig.PlantStaff(MathHelper.Clamp(Clock / 40f, 0f, 1f));
            }
            // Wind pull: staff arm thrust out, staff head aimed straight at the player he is dragging in.
            pullPose = MathHelper.Lerp(pullPose, meleeRushing ? 1f : 0f, 0.18f);
            if (pullPose > 0.01f && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Vector2 pullDirection = (Main.player[NPC.target].Center - (NPC.Center - new Vector2(0f, 40f))).SafeNormalize(new Vector2(facing, 0f));
                if (facing > 0)
                {
                    pullDirection.X = -pullDirection.X;
                }
                float pullAngle = MathHelper.ToDegrees(pullDirection.ToRotation()) + 90f;
                rig.PoseDash(pullPose, 0.45f);
                rig.AimStaff(pullAngle, pullPose);
            }
            // Staggered: hunched over (rig.Hunch above), arms heavy, staff drooping toward the ground.
            rig.PoseStagger(staggerPose);
        }

        /// <summary>0-1 weight of the stagger slump: snaps in over 8 ticks, and eases back upright over the last 24 ticks
        /// of the poise system's stagger timer.</summary>
        float StaggerPoseAmount()
        {
            if (Action != Move.Stagger)
            {
                return 0f;
            }
            float into = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(Clock / 8f, 0f, 1f));
            int remaining = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer;
            float outOf = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(remaining / 24f, 0f, 1f));
            return into * outOf;
        }

        public bool StaffCollides(Rectangle target)
        {
            if (IsStaffSweep || Action == Move.FireWaveSlam || Action == Move.Reaping)
            {
                if (!StaffDamageActive)
                {
                    return false;
                }

                Vector2 head = StaffHead;
                Vector2 targetPosition = target.TopLeft();
                Vector2 targetSize = target.Size();
                bool clearPath = Collision.CanHitLine(head, 1, 1, target.Center.ToVector2(), 1, 1);
                if (Action != Move.Reaping && !clearPath)
                {
                    return false;
                }

                float collision = 0f;
                if (clearPath)
                {
                    // Sweep the blade between poses so a fast tip cannot skip a player. Sample at most
                    // 8 px apart, inside the narrowest 12 px strip, and taper the hit along the flame.
                    Vector2 tip = FlameBladeTip;
                    float tipTravel = Vector2.Distance(previousBladeTip, tip);
                    float headTravel = Vector2.Distance(previousSweepHead, head);
                    float travel = Math.Max(tipTravel, headTravel);
                    int steps = Math.Clamp((int)MathF.Ceiling(travel / 8f), 1, 32);
                    for (int i = 0; i <= steps; i++)
                    {
                        float progress = i / (float)steps;
                        Vector2 start = Vector2.Lerp(previousSweepHead, head, progress);
                        Vector2 end = Vector2.Lerp(previousBladeTip, tip, progress);
                        Vector2 middle = Vector2.Lerp(start, end, 0.55f);
                        Vector2 taper = Vector2.Lerp(start, end, 0.82f);
                        if (Collision.CheckAABBvLineCollision(targetPosition, targetSize, start, middle, 32f, ref collision)
                            || Collision.CheckAABBvLineCollision(targetPosition, targetSize, middle, taper, 22f, ref collision)
                            || Collision.CheckAABBvLineCollision(targetPosition, targetSize, taper, end, 12f, ref collision))
                        {
                            return true;
                        }
                    }
                }

                if (Action == Move.Reaping)
                {
                    return rig.HitsStaff(target, previousFeet, NPC.Bottom, facing, Clock);
                }

                float headWidth = IsStaffSweep ? 76f : 80f;
                if (Collision.CheckAABBvLineCollision(targetPosition, targetSize, previousSweepHead, head, headWidth, ref collision))
                {
                    return true;
                }

                return Action == Move.FireWaveSlam && Collision.CheckAABBvLineCollision(targetPosition, targetSize, StaffButt, head, 64f, ref collision);
            }
            if (Action == Move.StaffDash)
            {
                if (Clock < DashTell || Clock >= DashTell + DashTicks || dashStopped)
                {
                    return false;
                }
                float collision = 0f;
                Vector2 previousHead = rig.Point("Staff", new Vector2(16, 18), previousFeet, facing);
                Vector2 burningStaff = Vector2.Lerp(StaffButt, StaffHead, 0.35f);
                return Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), burningStaff, StaffHead, 84f, ref collision)
                    || Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), previousHead, StaffHead, 84f, ref collision);
            }
            return false;
        }

        void Decorate()
        {
            if (Main.dedServ)
            {
                return;
            }
            flameClock++;
            hitFlash = Math.Max(0f, hitFlash - 0.11f);
            for (int index = afterimages.Count - 1; index >= 0; index--)
            {
                afterimages[index].Age++;
                if (afterimages[index].Age >= afterimages[index].MaxAge)
                {
                    afterimages.RemoveAt(index);
                }
            }
            sweepFlames.RemoveAll(flame => flameClock - flame.Birth >= 14);

            // Persistent Phase 2/3 escalation aura: smoldering embers, ash, and staff flames as HP drops.
            if (phase >= 2 && Action != Move.Death)
            {
                float lightScale = 0.55f;
                if (phase >= 3)
                {
                    lightScale = 0.95f;
                }
                Lighting.AddLight(StaffHead, 0.95f * lightScale, 0.42f * lightScale, 0.12f * lightScale);

                if (flameClock % 3 == 0)
                {
                    int auraType = DustID.Torch;
                    if (phase >= 3 && flameClock % 6 == 0)
                    {
                        auraType = DustID.Shadowflame;
                    }

                    Dust robeEmber = Dust.NewDustPerfect(
                        NPC.Center + Main.rand.NextVector2Circular(34f, 68f),
                        auraType,
                        new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(-2.6f, -0.9f)),
                        45, default, Main.rand.NextFloat(0.95f, 1.35f));
                    robeEmber.noGravity = true;
                }

                if (phase >= 3 && flameClock % 2 == 0)
                {
                    Dust crownSpark = Dust.NewDustPerfect(
                        StaffHead + Main.rand.NextVector2Circular(16f, 16f),
                        DustID.AncientLight,
                        new Vector2(Main.rand.NextFloat(-1.1f, 1.1f), Main.rand.NextFloat(-3.2f, -1.2f)),
                        20, new Color(255, 220, 115), Main.rand.NextFloat(0.6f, 0.9f));
                    crownSpark.noGravity = true;
                }
            }

            // Capture spectral afterimages during high-speed lunges, overhead strafes, and teleport departures.
            bool captureGhost = false;
            Color ghostTint = new(245, 110, 35);
            int ghostLife = 12;
            if (Action == Move.StaffDash && Clock >= DashTell && Clock < DashTell + DashTicks && !dashStopped && Clock % 2 == 0)
            {
                captureGhost = true;
                ghostTint = new Color(255, 130, 45);
            }
            else if ((IsStaffSweep || Action == Move.Reaping || Action == Move.FireWaveSlam)
                && StaffDamageActive && Math.Abs(NPC.velocity.X) > 4f && flameClock % 2 == 0)
            {
                captureGhost = true;
                ghostTint = new Color(245, 105, 35);
            }
            else if ((Action == Move.Lance || Action == Move.Skulls || Action == Move.FlankVolley) && NPC.velocity.LengthSquared() > 28f && Clock % 3 == 0)
            {
                captureGhost = true;
                ghostTint = new Color(215, 125, 60);
            }

            if (captureGhost)
            {
                afterimages.Add(rig.CaptureSnapshot(NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, ghostTint, ghostLife));
                if (afterimages.Count > 6)
                {
                    afterimages.RemoveAt(0);
                }
            }
            if (seenPressureSerial != pressureSerial)
            {
                seenPressureSerial = pressureSerial;
                LichHazard.Burst(StaffHead, DustID.Torch);
                SoundEngine.PlaySound(SoundID.Item74 with { Pitch = -0.3f, Volume = 0.8f }, StaffHead);
            }
            if (seenSequence != sequence)
            {
                if (seenAction == Move.StaffDash && previousVisualClock < DashTell + DashTicks + 20)
                {
                    LichHazard.Burst(StaffHead, DustID.OrangeTorch);
                }
                seenAction = Action;
                seenSequence = sequence;
                previousVisualClock = 0;
                if (Action != Move.Neutral)
                {
                    SoundEngine.PlaySound(SoundID.Item20 with { Pitch = -0.6f, Volume = 0.55f }, NPC.Center);
                }
            }
            int[] releases = Array.Empty<int>();
            int bodyDust = DustID.IchorTorch;
            switch (Action)
            {
                case Move.Lance:
                    releases = new int[LanceSetCount * 3];
                    for (int setIndex = 0; setIndex < LanceSetCount; setIndex++)
                    {
                        for (int shotIndex = 0; shotIndex < 3; shotIndex++)
                        {
                            releases[setIndex * 3 + shotIndex] = 38 + setIndex * LanceSetInterval + shotIndex * 8;
                        }
                    }
                    break;
                case Move.FlankVolley:
                    releases = new[] { FlankFirstVolley, FlankFirstVolley + 8, FlankFirstVolley + 16, FlankSecondVolley, FlankSecondVolley + 8, FlankSecondVolley + 16 };
                    break;
                case Move.Rain:
                    releases = new int[CataclysmMeteorCount];
                    for (int index = 0; index < releases.Length; index++)
                    {
                        releases[index] = 44 + index * 10;
                    }
                    bodyDust = DustID.Torch;
                    break;
                case Move.Skulls:
                    releases = new int[SkullPassCount];
                    for (int index = 0; index < releases.Length; index++)
                    {
                        releases[index] = SkullPassTell + index * SkullPassInterval;
                    }
                    bodyDust = DustID.Shadowflame;
                    break;
                case Move.Wheel:
                    if (wheelStage != 1)
                    {
                        releases = new[] { 72 };
                        if (phase >= 2)
                        {
                            releases = new[] { 42, 72 };
                        }
                        bodyDust = DustID.Shadowflame;
                    }
                    break;
                case Move.Step:
                    if (phase == 3)
                    {
                        releases = new int[8];
                        for (int index = 0; index < releases.Length; index++)
                        {
                            releases[index] = 12 + index * 10;
                        }
                    }
                    break;
                case Move.Tombfall:
                    releases = new[] { 72 };
                    bodyDust = DustID.Stone;
                    break;
                case Move.Fault:
                    releases = new[] { 52 };
                    bodyDust = DustID.Stone;
                    break;
                case Move.Crag:
                    releases = new[] { 88 };
                    bodyDust = DustID.Stone;
                    break;
            }
            foreach (int release in releases)
            {
                if (previousVisualClock < release && Clock >= release && Clock <= release + 3)
                {
                    Vector2 position = StaffHead;
                    if (Action == Move.Wheel)
                    {
                        position = NPC.Center;
                    }
                    if (Action == Move.Tombfall)
                    {
                        position = mark;
                    }
                    if (Action == Move.Fault)
                    {
                        position = StaffButt;
                    }
                    if (Action == Move.Crag)
                    {
                        position = destination + new Vector2(0f, 67f);
                    }
                    LichHazard.Burst(position, bodyDust);
                    SoundEngine.PlaySound(SoundID.Item17 with { Pitch = -0.35f, Volume = 0.65f }, position);
                }
            }
            if (releases.Length > 0 && Clock < releases[releases.Length - 1])
            {
                for (int index = 0; index < 3; index++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(24f, 24f);
                    Dust mote = Dust.NewDustPerfect(StaffHead + offset, bodyDust, -offset * 0.10f, 45, default, 1.1f);
                    mote.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(StaffHead, DustID.AncientLight, Main.rand.NextVector2Circular(1f, 1f), 15, default, 0.65f);
                glint.noGravity = true;
            }
            if ((Action == Move.Crag && Clock >= 16 && Clock < 88) || (Action == Move.Tombfall && Clock >= 24 && (fired & 1) == 0))
            {
                float radius = 84f;
                if (Action == Move.Crag)
                {
                    radius = 148f;
                    if (previousVisualClock < 16 && Clock >= 16)
                    {
                        SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.7f, Pitch = -0.45f }, destination);
                    }

                    // Falling pebble shower down the drop column and cracking ceiling seam dust.
                    for (int index = 0; index < 3; index++)
                    {
                        Vector2 ceilingPoint = destination + new Vector2(Main.rand.NextFloat(-128f, 128f), Main.rand.NextFloat(8f, 48f));
                        Dust pebble = Dust.NewDustPerfect(ceilingPoint, DustID.Stone, new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(3.5f, 7.5f)), 35, default, Main.rand.NextFloat(0.95f, 1.35f));
                        pebble.noGravity = false;
                    }

                    if (Clock % 2 == 0)
                    {
                        Dust fissure = Dust.NewDustPerfect(destination + new Vector2(Main.rand.NextFloat(-120f, 120f), 4f), DustID.Torch, new Vector2(0f, 1.6f), 35, default, 1.15f);
                        fissure.noGravity = true;
                    }
                }
                else
                {
                    // Rising molten/stone fissure sparks at the Tombfall landing mark.
                    if (Clock % 2 == 0)
                    {
                        Dust warn = Dust.NewDustPerfect(mark + new Vector2(Main.rand.NextFloat(-radius, radius), -2f), DustID.Torch, new Vector2(0f, Main.rand.NextFloat(-3.6f, -1.4f)), 35, default, 1.1f);
                        warn.noGravity = true;
                    }
                }

                for (int index = 0; index < 4; index++)
                {
                    Vector2 offset = new(Main.rand.NextFloat(-radius, radius), -2f);
                    Dust grit = Dust.NewDustPerfect(mark + offset, DustID.Stone, new Vector2(0f, -1.8f), 30, default, 1.15f);
                    grit.noGravity = true;
                }
            }
            if (Action == Move.Fault && previousVisualClock < 52 && Clock >= 52)
            {
                UsefulFunctions.ScreenShake(StaffButt, 8.5f, 16, 5f, 1500f, "LichSeismicFissure");
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.95f, Pitch = -0.35f }, StaffButt);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.7f, Pitch = -0.5f }, StaffButt);
            }
            if (Action == Move.PhaseCue)
            {
                if (Clock < 42)
                {
                    float pull = MathHelper.Lerp(110f, 22f, Clock / 42f);
                    for (int index = 0; index < 4; index++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(pull, pull);
                        int dustType = DustID.Torch;
                        if (index % 2 == 1)
                        {
                            dustType = DustID.ShadowbeamStaff;
                        }
                        Dust gather = Dust.NewDustPerfect(NPC.Center + offset, dustType, -offset * 0.14f, 30, default, Main.rand.NextFloat(1.1f, 1.55f));
                        gather.noGravity = true;
                    }
                }
                if (previousVisualClock < 42 && Clock >= 42)
                {
                    // Dramatic Phase Transition Shockwave burst.
                    UsefulFunctions.ScreenShake(NPC.Center, 14f, 28, 6f, 1800f, "LichPhaseTransition");
                    SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.95f, Pitch = -0.35f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 1.0f, Pitch = -0.3f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = -0.45f }, NPC.Center);
                    for (int index = 0; index < 32; index++)
                    {
                        Vector2 dir = (index * MathHelper.TwoPi / 32f).ToRotationVector2();
                        int dustType = DustID.Torch;
                        if (index % 3 == 0)
                        {
                            dustType = DustID.Shadowflame;
                        }
                        Dust wave = Dust.NewDustPerfect(NPC.Center, dustType, dir * Main.rand.NextFloat(5.5f, 11.5f), 30, default, Main.rand.NextFloat(1.25f, 1.85f));
                        wave.noGravity = true;
                    }
                    for (int index = 0; index < 14; index++)
                    {
                        Vector2 dir = Main.rand.NextVector2CircularEdge(1f, 1f);
                        Dust smoke = Dust.NewDustPerfect(NPC.Center, DustID.Smoke, dir * Main.rand.NextFloat(2.0f, 5.0f), 145, new Color(68, 42, 52), 0.95f);
                        smoke.fadeIn = 1.65f;
                        smoke.noGravity = true;
                        smoke.noLight = true;
                    }
                }
            }
            if (Action == Move.Rain)
            {
                if (previousVisualClock < 12 && Clock >= 12)
                {
                    SoundEngine.PlaySound(SoundID.DD2_BetsyFlameBreath with { Volume = 0.9f, Pitch = -0.35f }, StaffHead);
                }
                if (Clock >= 12 && Clock < 176)
                {
                    Vector2 vortexCenter = StaffHead + new Vector2(0f, -64f);
                    Lighting.AddLight(vortexCenter, 1.35f, 0.58f, 0.16f);
                    for (int index = 0; index < 3; index++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(96f, 96f);
                        Vector2 swirl = (-offset * 0.10f) + new Vector2(-offset.Y, offset.X) * 0.04f;
                        int dustType = DustID.Torch;
                        if (index == 2)
                        {
                            dustType = DustID.AncientLight;
                        }
                        Dust feed = Dust.NewDustPerfect(vortexCenter + offset, dustType, swirl, 25, new Color(255, 224, 130), Main.rand.NextFloat(0.85f, 1.35f));
                        feed.noGravity = true;
                    }
                }
            }
            if (Action == Move.Wheel && wheelStage == 1 && Clock < WheelTeleportTicks)
            {
                if (previousVisualClock < 1 && Clock >= 1)
                {
                    SoundEngine.PlaySound(SoundID.Item79 with { Volume = 0.85f, Pitch = -0.25f }, NPC.Center);
                    afterimages.Add(rig.CaptureSnapshot(NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, new Color(180, 95, 255), 24));
                }
                LichHazard.TeleportCloud(NPC.Center, false);
                LichHazard.TeleportCloud(destination - new Vector2(0f, 90f), false);
            }
            if (Action == Move.Wheel && wheelStage == 2 && seenTeleportSequence != sequence && Clock <= 6)
            {
                seenTeleportSequence = sequence;
                LichHazard.TeleportCloud(mark - new Vector2(0f, 90f), true);
                LichHazard.TeleportCloud(NPC.Center, true);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 1f, Pitch = -0.25f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.55f, Pitch = -0.6f }, NPC.Center);
            }
            if (Action == Move.FireWaveSlam)
            {
                int slamTell = FireWaveSlamTell;
                if (surgeAttack)
                {
                    slamTell = FireWaveSlamPressureTell;
                }
                if (Clock < slamTell + FireWaveSlamStrikeTicks + 16)
                {
                    float strength = MathHelper.Clamp(Clock / (float)Math.Max(1, slamTell), 0f, 1f);
                    if (Clock > slamTell + FireWaveSlamStrikeTicks)
                    {
                        strength *= MathHelper.Clamp((slamTell + FireWaveSlamStrikeTicks + 16f - Clock) / 16f, 0f, 1f);
                    }
                    LichHazard.StaffFire(StaffButt, StaffHead, NPC.velocity, strength);
                    if (Clock < slamTell)
                    {
                        for (int index = 0; index < 3; index++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(26f, 26f);
                            int dustType = DustID.Torch;
                            if (index == 1)
                            {
                                dustType = DustID.OrangeTorch;
                            }
                            Dust mote = Dust.NewDustPerfect(StaffHead + offset, dustType, -offset * 0.11f, 35, default, 1.15f);
                            mote.noGravity = true;
                        }
                    }
                }
                if (previousVisualClock < slamTell && Clock >= slamTell)
                {
                    SoundEngine.PlaySound(SoundID.Item1 with { Pitch = -0.45f, Volume = 1f }, StaffHead);
                }
                if (previousVisualClock < slamTell + 6 && Clock >= slamTell + 6)
                {
                    Vector2 impactPoint = mark;
                    if (impactPoint == Vector2.Zero)
                    {
                        impactPoint = NPC.Bottom + new Vector2(facing * 48f, 0f);
                    }
                    LichHazard.Burst(impactPoint, DustID.Torch, 36f);
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 1f, Pitch = -0.45f }, impactPoint);
                    SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.8f, Pitch = -0.5f }, impactPoint);
                    UsefulFunctions.ScreenShake(impactPoint, 9f, 18, 5f, 1400f, "LichFireWaveSlam");
                }
            }
            int activeStepTell = TeleportTell;
            bool teleporting = Action == Move.Step || Action == Move.LandingStep;
            if (teleporting && Clock < activeStepTell)
            {
                if (previousVisualClock < activeStepTell - 2 && Clock >= activeStepTell - 2)
                {
                    afterimages.Add(rig.CaptureSnapshot(NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, new Color(180, 95, 255), 24));
                }
                LichHazard.TeleportCloud(NPC.Center, false);
                LichHazard.TeleportCloud(destination - new Vector2(0f, 90f), false);
            }
            if (teleporting && (fired & 1) != 0 && seenTeleportSequence != sequence && Clock <= activeStepTell + 8)
            {
                seenTeleportSequence = sequence;
                LichHazard.TeleportCloud(mark - new Vector2(0f, 90f), true);
                LichHazard.TeleportCloud(NPC.Center, true);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 1f, Pitch = -0.25f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.55f, Pitch = -0.6f }, NPC.Center);
            }
            if (Action == Move.Reaping && Clock >= 20 && Clock < 72)
            {
                // The staff ignites through the cock and burns hot along the low sweep, then gutters out.
                float burn = MathHelper.Clamp((Clock - 20f) / 24f, 0f, 1f) * MathHelper.Clamp((72f - Clock) / 11f, 0f, 1f);
                LichHazard.StaffFire(StaffButt, StaffHead, NPC.velocity, burn);
                Lighting.AddLight(StaffHead, 1.0f * burn, 0.45f * burn, 0.1f * burn);
                if (previousVisualClock < 45 && Clock >= 45)
                {
                    LichHazard.Burst(StaffHead, DustID.Torch);
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.8f, Pitch = -0.35f }, StaffHead);
                }
                if (Clock >= 45 && Clock < 61)
                {
                    // Flame sprites along the head's path, plus embers skimming the floor behind it.
                    Vector2 travel = StaffHead - previousSweepHead;
                    float rotation = travel.ToRotation() + MathHelper.PiOver2;
                    for (int index = 0; index < 4; index++)
                    {
                        sweepFlames.Add((Vector2.Lerp(previousSweepHead, StaffHead, (index + 1f) / 4f), rotation, flameClock));
                    }
                    int dustCount = Math.Max(4, (int)MathF.Ceiling(travel.Length() / 6f));
                    for (int index = 0; index < dustCount; index++)
                    {
                        Vector2 point = Vector2.Lerp(previousSweepHead, StaffHead, (index + Main.rand.NextFloat()) / dustCount);
                        int type = DustID.Torch;
                        if (index % 2 == 0)
                        {
                            type = DustID.OrangeTorch;
                        }
                        Dust ember = Dust.NewDustPerfect(point, type, -travel * 0.05f + new Vector2(0f, -1.6f), 40, default, 1.25f);
                        ember.noGravity = true;
                    }
                }
            }
            if (Action == Move.Reaping && Clock >= 49 && Clock < 61)
            {
                if (previousVisualClock < 49)
                {
                    SoundEngine.PlaySound(SoundID.Item1 with { Pitch = -0.5f }, StaffHead);
                }
            }
            if (IsStaffSweep)
            {
                GetSweep(out float angle, out float extension, out bool armed, out int release);
                LichHazard.StaffFire(StaffButt, StaffHead, NPC.velocity, extension);
                if (armed)
                {
                    Vector2 travel = StaffHead - previousSweepHead;
                    float rotation = travel.ToRotation() + MathHelper.PiOver2;
                    for (int index = 0; index < 4; index++)
                    {
                        Vector2 point = Vector2.Lerp(previousSweepHead, StaffHead, (index + 1f) / 4f);
                        sweepFlames.Add((point, rotation, flameClock));
                    }
                    int dustCount = Math.Max(4, (int)MathF.Ceiling(travel.Length() / 5f));
                    for (int index = 0; index < dustCount; index++)
                    {
                        Vector2 point = Vector2.Lerp(previousSweepHead, StaffHead, (index + Main.rand.NextFloat()) / dustCount);
                        int type = DustID.Torch;
                        if (index % 2 == 0)
                        {
                            type = DustID.OrangeTorch;
                        }
                        Dust body = Dust.NewDustPerfect(point, type, -travel * 0.04f + new Vector2(0f, -1.3f), 40, default, 1.1f);
                        body.noGravity = true;
                    }
                }
                if (previousVisualClock < release && Clock >= release)
                {
                    LichHazard.Burst(StaffHead, DustID.Torch);
                    SoundEngine.PlaySound(SoundID.Item1 with { Pitch = -0.35f, Volume = 1f }, StaffHead);
                }
                if (previousVisualClock < release + 12 && Clock >= release + 12)
                {
                    LichHazard.Burst(StaffHead, DustID.OrangeTorch);
                }
            }
            if (Action == Move.StaffDash && Clock < DashTell + DashTicks + 20)
            {
                float strength = MathHelper.Clamp(Clock / (float)DashTell, 0f, 1f);
                if (Clock > DashTell + DashTicks)
                {
                    strength *= MathHelper.Clamp((DashTell + DashTicks + 20f - Clock) / 20f, 0f, 1f);
                }
                LichHazard.StaffFire(StaffButt, StaffHead, NPC.velocity, strength);
                if (previousVisualClock < DashTell && Clock >= DashTell)
                {
                    LichHazard.Burst(StaffHead, DustID.Torch);
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.9f, Pitch = -0.4f }, StaffHead);
                }
                if (previousVisualClock < DashTell + DashTicks && Clock >= DashTell + DashTicks)
                {
                    LichHazard.Burst(StaffHead, DustID.OrangeTorch);
                }
            }
            DecorateFissureTell();
            DecorateMeleePush();
            DecorateCometCast();
            previousVisualClock = Clock;
        }

        void DecorateFissureTell()
        {
            if (Action != Move.Fault)
            {
                return;
            }
            Vector2 feet = NPC.Bottom;
            if (Clock < FaultTell)
            {
                // Arms raised: the earth answers with a curtain of dirt and stone rising up to 4 tiles around him.
                float power = MathHelper.Clamp(Clock / (float)(FaultTell - 12), 0f, 1f);
                int count = 6 + (int)(power * 10f);
                for (int index = 0; index < count; index++)
                {
                    float x = Main.rand.NextFloat(-104f, 104f);
                    float height = Main.rand.NextFloat(0f, 64f * (0.35f + power * 0.65f));
                    int dustType = DustID.Dirt;
                    int roll = index % 4;
                    if (roll == 1)
                    {
                        dustType = DustID.Stone;
                    }
                    else if (roll == 3)
                    {
                        dustType = DustID.Mud;
                    }
                    Dust soil = Dust.NewDustPerfect(feet + new Vector2(x, -2f - height), dustType,
                        new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), Main.rand.NextFloat(-2.6f, -0.9f) * (0.6f + power * 0.6f)),
                        30, default, Main.rand.NextFloat(1.0f, 1.5f));
                    soil.noGravity = true;
                }
                // Grit kicked up off the ground line itself.
                for (int index = 0; index < 4; index++)
                {
                    Dust grit = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-120f, 120f), -2f), DustID.Dirt,
                        new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-4.5f, -2f)), 40, default, Main.rand.NextFloat(1.1f, 1.45f));
                    grit.noGravity = false;
                }
                if (Clock % 3 == 0)
                {
                    Dust haze = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-96f, 96f), -Main.rand.NextFloat(4f, 40f)), DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), -1.1f), 150, new Color(96, 74, 56), 0.95f);
                    haze.fadeIn = 1.5f;
                    haze.noGravity = true;
                    haze.noLight = true;
                }
                if (previousVisualClock < 1 && Clock >= 1)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.55f, Pitch = -0.6f }, feet);
                }
            }
            if (previousVisualClock < FaultTell && Clock >= FaultTell)
            {
                // The curtain collapses outward as the staff drives into the ground.
                for (int index = 0; index < 60; index++)
                {
                    int dustType = DustID.Dirt;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Stone;
                    }
                    float side = Main.rand.NextBool() ? 1f : -1f;
                    Dust blast = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-40f, 40f), -Main.rand.NextFloat(0f, 48f)), dustType,
                        new Vector2(side * Main.rand.NextFloat(2.5f, 9f), Main.rand.NextFloat(-6f, -1f)), 30, default, Main.rand.NextFloat(1.15f, 1.7f));
                    blast.noGravity = index % 2 == 0;
                }
                for (int index = 0; index < 18; index++)
                {
                    Dust smoke = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-80f, 80f), -8f), DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-3.5f, 3.5f), Main.rand.NextFloat(-2.2f, -0.5f)), 145, new Color(96, 74, 56), 1f);
                    smoke.fadeIn = 1.6f;
                    smoke.noGravity = true;
                    smoke.noLight = true;
                }
            }
        }

        void DecorateMeleePush()
        {
            // Skid dirt and embers off the feet whenever a swing, slam or lunge is driving him forward.
            bool driving = StaffDamageActive || meleeRushing || sweepAdvancing || Action == Move.FireWaveSlam;
            if (!IsMeleeGrip || airborne || Math.Abs(NPC.velocity.X) < 5f || !driving)
            {
                return;
            }
            Vector2 feet = NPC.Bottom;
            int back = -Math.Sign(NPC.velocity.X);
            for (int index = 0; index < 5; index++)
            {
                int dustType = DustID.Dirt;
                if (index % 3 == 1)
                {
                    dustType = DustID.Stone;
                }
                Dust skid = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-36f, 36f), -2f), dustType,
                    new Vector2(back * Main.rand.NextFloat(1.5f, 4.5f), Main.rand.NextFloat(-3.8f, -1f)), 35, default, Main.rand.NextFloat(1.0f, 1.4f));
                skid.noGravity = false;
            }
            for (int index = 0; index < 2; index++)
            {
                Dust ember = Dust.NewDustPerfect(feet + new Vector2(Main.rand.NextFloat(-30f, 30f), -4f), DustID.Torch,
                    new Vector2(back * Main.rand.NextFloat(1f, 3f), Main.rand.NextFloat(-3f, -1f)), 40, default, Main.rand.NextFloat(1.1f, 1.5f));
                ember.noGravity = true;
            }
            if (flameClock % 2 == 0)
            {
                Dust smoke = Dust.NewDustPerfect(feet + new Vector2(back * 30f, -10f), DustID.Smoke,
                    new Vector2(back * 1.2f, -0.8f), 150, new Color(96, 74, 56), 0.9f);
                smoke.fadeIn = 1.4f;
                smoke.noGravity = true;
                smoke.noLight = true;
            }
        }

        void DecorateCometCast()
        {
            // Teleport Step conjures the homing cinder comet(s); telegraph the conjuring at the staff head.
            if (Action != Move.Step || stepAmbush)
            {
                return;
            }
            int stepTell = TeleportTell;
            if (Clock < stepTell)
            {
                float power = MathHelper.Clamp(Clock / (float)stepTell, 0f, 1f);
                float radius = MathHelper.Lerp(84f, 20f, power);
                Lighting.AddLight(StaffHead, 1.1f * power, 0.5f * power, 0.12f * power);
                for (int index = 0; index < 4 + (int)(power * 4f); index++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
                    Vector2 swirl = -offset * 0.12f + new Vector2(-offset.Y, offset.X) * 0.05f;
                    int dustType = DustID.Torch;
                    if (index % 3 == 1)
                    {
                        dustType = DustID.OrangeTorch;
                    }
                    else if (index % 3 == 2)
                    {
                        dustType = DustID.AncientLight;
                    }
                    Dust feed = Dust.NewDustPerfect(StaffHead + offset, dustType, swirl, 30, new Color(255, 220, 120), Main.rand.NextFloat(1.0f, 1.5f));
                    feed.noGravity = true;
                }
            }
            bool firstComet = previousVisualClock < stepTell && Clock >= stepTell;
            bool secondComet = phase >= 2 && previousVisualClock < stepTell + 18 && Clock >= stepTell + 18;
            if (firstComet || secondComet)
            {
                // Release flash: a ring of fire plus a cinder burst where the comet is born.
                Vector2 birth = StaffHead;
                LichIchorVessel.SpawnDetonationBurst(birth, 1.2f);
                for (int index = 0; index < 28; index++)
                {
                    Vector2 direction = (index * MathHelper.TwoPi / 28f).ToRotationVector2();
                    int dustType = DustID.Torch;
                    if (index % 2 == 0)
                    {
                        dustType = DustID.OrangeTorch;
                    }
                    Dust ring = Dust.NewDustPerfect(birth + direction * 10f, dustType, direction * Main.rand.NextFloat(4.5f, 6.5f), 30, default, Main.rand.NextFloat(1.3f, 1.8f));
                    ring.noGravity = true;
                }
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.7f, Pitch = 0.1f }, birth);
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            PreparePose();
            if (sweepFlames.Count > 0)
            {
                Texture2D flame = Terraria.GameContent.TextureAssets.Projectile[ModContent.ProjectileType<Content.Projectiles.Enemy.EnemySpellBlaze>()].Value;
                int height = flame.Height / 5;
                for (int index = 0; index < sweepFlames.Count; index++)
                {
                    var sample = sweepFlames[index];
                    int age = flameClock - sample.Birth;
                    float fade = MathHelper.Clamp(1f - age / 14f, 0f, 1f);
                    int frame = 3 + (age / 3 + index) % 2;
                    Rectangle source = new(0, frame * height, flame.Width, height);
                    spriteBatch.Draw(flame, sample.Point - screenPos, source, Color.White * fade * 0.8f,
                        sample.Rotation, new Vector2(flame.Width / 2f, height / 2f), 1.25f * (0.6f + fade * 0.4f), SpriteEffects.None, 0f);
                }
            }
            if (Action == Move.StaffDash && Clock >= 20 && Clock < DashTell + DashTicks + 20)
            {
                // Permanent reuse: five 86x82 blaze frames, layered along the actual held staff without new damage.
                Texture2D flames = Terraria.GameContent.TextureAssets.Projectile[ModContent.ProjectileType<Content.Projectiles.Enemy.EnemySpellBlaze>()].Value;
                int frameHeight = flames.Height / 5;
                float strength = MathHelper.Clamp((Clock - 20f) / 40f, 0f, 1f);
                strength *= MathHelper.Clamp((DashTell + DashTicks + 20f - Clock) / 20f, 0f, 1f);
                for (int index = 0; index < 3; index++)
                {
                    int frameIndex = Math.Clamp((int)(strength * 4f), 0, 4);
                    if (Clock >= DashTell && Clock < DashTell + DashTicks)
                    {
                        frameIndex = 3 + (Clock / 4 + index) % 2;
                    }
                    Rectangle source = new(0, frameIndex * frameHeight, flames.Width, frameHeight);
                    Vector2 position = Vector2.Lerp(StaffButt, StaffHead, 0.35f + index * 0.3f);
                    float angle = (StaffHead - StaffButt).ToRotation() + MathHelper.PiOver2;
                    spriteBatch.Draw(flames, position - screenPos, source, Color.White * strength, angle,
                        new Vector2(flames.Width / 2f, frameHeight / 2f), 2f, SpriteEffects.None, 0f);
                }
            }
            // Draw lingering spectral afterimages behind Lich during fast lunges, hover passes, and teleports.
            for (int index = 0; index < afterimages.Count; index++)
            {
                NahdirRig.Snapshot ghost = afterimages[index];
                float fade = MathHelper.Clamp(1f - ghost.Age / (float)ghost.MaxAge, 0f, 1f);
                Color ghostColor = new Color(ghost.Tint.R, ghost.Tint.G, ghost.Tint.B, 0) * (fade * 0.42f);
                rig.DrawAfterimage(spriteBatch, ghost, ghostColor);
            }

            float phaseGlow = 0f;
            if (phase == 2)
            {
                phaseGlow = 0.28f + 0.10f * MathF.Sin(flameClock * 0.08f);
            }
            else if (phase >= 3)
            {
                phaseGlow = 0.62f + 0.20f * MathF.Sin(flameClock * 0.14f);
            }
            if (Action == Move.PhaseCue)
            {
                phaseGlow = Math.Max(phaseGlow, MathHelper.Clamp(Clock / 42f, 0f, 1f));
            }

            // Keep the actual staff, hands and upright silhouette readable over the surrounding fire.
            rig.Draw(spriteBatch, NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, NPC.GetAlpha(drawColor), hitFlash, phaseGlow);

            if (IsStaffSweep || Action == Move.Reaping || Action == Move.FireWaveSlam)
            {
                // Kindle during the tell and hold through both halves of the combo. The slam plants
                // the staff upright after impact, so extinguish its blade before that pose change.
                int lastLiveTick = 60;
                int fadeTicks = 10;
                if (IsStaffSweep)
                {
                    int tell = surgeAttack ? 44 : 54;
                    lastLiveTick = tell + 13;
                    if (Action == Move.FlameCombo)
                    {
                        lastLiveTick += SweepTicks + 8 + 20;
                    }
                }
                else if (Action == Move.FireWaveSlam)
                {
                    int tell = surgeAttack ? FireWaveSlamPressureTell : FireWaveSlamTell;
                    lastLiveTick = tell + FireWaveSlamStrikeTicks - 1;
                    fadeTicks = 2;
                }

                float ignition = MathHelper.SmoothStep(0f, 1f, (Clock - 5f) / 18f);
                float remaining = MathHelper.SmoothStep(1f, 0f, (Clock - lastLiveTick) / (float)fadeTicks);
                float strength = ignition * remaining;
                if (strength > 0f)
                {
                    Texture2D blaze = Terraria.GameContent.TextureAssets.Projectile[ModContent.ProjectileType<Content.Projectiles.Enemy.EnemySpellBlaze>()].Value;
                    int frameHeight = blaze.Height / 5;
                    Vector2 origin = new(blaze.Width * 0.5f, frameHeight * 0.5f);
                    Vector2 head = StaffHead;
                    Vector2 blade = FlameBladeTip - head;
                    Vector2 sideways = new(-blade.Y / FlameBladeLength, blade.X / FlameBladeLength);
                    float rotation = blade.ToRotation() + MathHelper.PiOver2;
                    Vector2 hilt = head - screenPos + new Vector2(0f, NPC.gfxOffY);

                    // Overlap the same blaze frames as the sweep trail. Stagger their flicker and
                    // narrow the final licks so the bright edge ends at the collision tip.
                    for (int i = FlameBladeSprites - 1; i >= 0; i--)
                    {
                        float along = i / (FlameBladeSprites - 1f);
                        float wave = MathF.Sin(flameClock * 0.38f - along * 8f);
                        float flicker = MathF.Sin(i * 2.4f + flameClock * 0.23f);
                        float width = MathHelper.Lerp(0.65f, 0.22f, along * along);
                        float scale = width * (1f + flicker * 0.15f) * strength;
                        Vector2 position = hilt + blade * (along * 0.95f * strength);
                        position += sideways * ((wave * 3f + flicker * 5f) * width);
                        int frame = 3 + (flameClock / 3 + i / 2) % 2;
                        Rectangle source = new(0, frame * frameHeight, blaze.Width, frameHeight);
                        SpriteEffects flip = i % 2 == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
                        float tilt = flicker * 0.62f;
                        spriteBatch.Draw(blaze, position, source, Color.White * strength, rotation + tilt, origin, scale, flip, 0f);
                    }

                    // A narrow, additive core ties the moving flame edges together.
                    Rectangle coreFrame = new(0, 4 * frameHeight, blaze.Width, frameHeight);
                    Color heat = new Color(255, 224, 145, 0) * strength;
                    for (int i = 0; i < FlameBladeSprites; i++)
                    {
                        float along = i / (FlameBladeSprites - 1f);
                        Vector2 position = hilt + blade * (along * 0.95f * strength);
                        float width = MathHelper.Lerp(0.23f, 0.09f, along);
                        Vector2 scale = new Vector2(width, 0.36f - along * 0.14f) * strength;
                        spriteBatch.Draw(blaze, position, coreFrame, heat, rotation, origin, scale, SpriteEffects.None, 0f);
                    }
                }
            }

            if (Action == Move.Rain && Clock >= 12 && Clock < 180)
            {
                // Phase 3 Cinder Cataclysm overhead swirling sun vortex using the GPU-verified LichCinderOrb shader.
                float vortexIn = MathHelper.Clamp((Clock - 12f) / 28f, 0f, 1f);
                float vortexOut = MathHelper.Clamp((180f - Clock) / 24f, 0f, 1f);
                float vortexOpacity = vortexIn * vortexOut;
                float vortexScale = MathHelper.Lerp(0.75f, 2.25f, vortexIn) * (0.94f + 0.06f * MathF.Sin(Clock * 0.2f));
                Vector2 vortexPos = StaffHead + new Vector2(0f, -64f) - screenPos;
                LichIchorVessel.DrawCinderShader(spriteBatch, vortexPos, 0f, vortexScale, 0.72f, vortexOpacity, 0f, 1.73f);
            }
            if (Action == Move.SummonCentipede)
            {
                float power = MathHelper.Clamp(Clock / 90f, 0f, 1f) * MathHelper.Clamp((440f - Clock) / 50f, 0f, 1f);
                CentipedeEffects.DrawSummon(spriteBatch, NPC.Top - new Vector2(0, 100), Clock, power);
                CentipedeEffects.DrawSummon(spriteBatch, summonGround - new Vector2(0, 130), Clock + 34, power);
            }
            if (Action == Move.Wheel && wheelStage != 1 && Clock >= 30 && Clock < 72)
            {
                Texture2D skull = Terraria.GameContent.TextureAssets.Projectile[ProjectileID.Skull].Value;
                Rectangle frame = new(0, 0, skull.Width, skull.Height / 3);
                float opacity = MathHelper.Clamp((Clock - 30f) / 20f, 0f, 0.65f);
                for (int index = 0; index < WheelSkulls; index++)
                {
                    Vector2 direction = aim.RotatedBy((index + 0.5f) * MathHelper.TwoPi / WheelSkulls);
                    Vector2 position = NPC.Center + direction * 120f;
                    float rotation = MathF.Atan2(direction.Y, Math.Abs(direction.X));
                    SpriteEffects effects = SpriteEffects.None;
                    if (direction.X < 0f)
                    {
                        rotation = -rotation;
                        effects = SpriteEffects.FlipHorizontally;
                    }
                    spriteBatch.Draw(skull, position - screenPos, frame, Color.MediumPurple * opacity, rotation, frame.Size() / 2f, 1f, effects, 0f);
                }
            }
            if (Action == Move.Crag && Clock >= 16 && Clock < 88)
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/CeilingCrag";
                Texture2D slab = ModContent.Request<Texture2D>(path).Value;
                float progress = (Clock - 16f) / 72f;
                float opacity = MathHelper.Lerp(0.35f, 0.92f, progress);
                float shake = progress * 3.5f;
                Vector2 jitter = new(Main.rand.NextFloat(-shake, shake), Main.rand.NextFloat(-shake * 0.5f, shake * 0.5f));
                spriteBatch.Draw(slab, destination + jitter - screenPos, null, drawColor * opacity, 0f, new Vector2(144f, 0f), 1f, SpriteEffects.None, 0f);
            }
            return false;
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.SuperHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<LichBag>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<GuardianSoul>()));
            IItemDropRule notExpert = new LeadingConditionRule(new Conditions.NotExpert());
            notExpert.OnSuccess(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
            notExpert.OnSuccess(ItemDropRule.Common(ModContent.ItemType<LichBone>(), 1, 2, 4));
            notExpert.OnSuccess(ItemDropRule.Common(ModContent.ItemType<ForgottenGaiaSword>()));
            npcLoot.Add(notExpert);
        }

        public override bool CheckDead()
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                CutsceneSystem.Stop(SummonScene);
            }
            if (Action == Move.Death && Clock >= 60)
            {
                return true;
            }
            NPC.life = 1;
            NPC.dontTakeDamage = true;
            if (Main.netMode != NetmodeID.MultiplayerClient && Action != Move.Death)
            {
                Enter(Move.Death, 0);
                airborne = false;
                NPC.velocity *= 0.2f;
            }
            return false;
        }

#if DEBUG
        public string DebugStart(string name)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return "Run the world command through the server.";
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
            if (!Enum.TryParse(name, true, out Move move) || move == Move.Neutral || move == Move.PhaseCue
                || move == Move.Stagger || move == Move.Death || move == Move.SummonCentipede || move == Move.LandingStep)
            {
                return "Moves: " + string.Join(", ", Enum.GetNames<Move>());
            }
            if (Action != Move.Neutral || HasMajorHazard())
            {
                return "Wait for Neutral and the previous hazards to finish.";
            }
            Player target = Main.player[NPC.target];
            if ((move == Move.Reaping || move == Move.Fault || move == Move.Takeoff || move == Move.StaffDash
                || move == Move.Underhand || move == Move.Overhand || move == Move.FlameCombo || move == Move.FireWaveSlam) && airborne)
            {
                return "Use Landing first.";
            }
            if ((move == Move.Wheel || move == Move.Tombfall || move == Move.Rain || move == Move.Skulls || move == Move.FlankVolley) && !airborne)
            {
                return "Use Takeoff first.";
            }
            if (move == Move.Takeoff)
            {
                destination = NPC.Bottom - new Vector2(0f, TakeoffRise);
                if (!CanTakeoff(NPC.Bottom))
                {
                    return "Blocked overhead.";
                }
            }
            if ((move == Move.Step && !FindStep(target)) || (move == Move.Crag && !FindCrag(target)))
            {
                return "No valid terrain for that move.";
            }
            if (move == Move.Tombfall && !TryFloor(target.Center.X, target.Bottom.Y - 32f, 320f, out mark))
            {
                return "No supported landing near the target.";
            }
            aim = (target.Center - NPC.Center).SafeNormalize(new Vector2(facing, 0f));
            Enter(move, 0);
            return "Started " + move + ".";
        }
#endif

        public override void OnKill()
        {
            LichHazard.Burst(NPC.Center, DustID.BoneTorch);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Shatter with { Volume = 1.1f }, NPC.Center);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectileDirect(NPC.GetSource_Death(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<Content.Projectiles.VFX.BossDeath>(), 0, 0f, Main.myPlayer,
                    1f, UsefulFunctions.ColorToFloat(Color.DarkGoldenrod));
            }
        }
    }

#if DEBUG
    public class LichMoveCommand : ModCommand
    {
        public override CommandType Type => CommandType.World;
        public override string Command => "lichmove";
        public override string Usage => "/lichmove list | spawn old|new | <npcIndex> <move>|status";
        public override string Description => "Compare Nahdir versions and test a move at an idle boundary.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (args.Length == 1 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                caller.Reply("Nahdir moves: " + string.Join(", ", Enum.GetNames<Nahdir.Move>()));
                return;
            }
            if (args.Length == 2 && args[0].Equals("spawn", StringComparison.OrdinalIgnoreCase))
            {
                int type;
                if (args[1].Equals("old", StringComparison.OrdinalIgnoreCase))
                {
                    type = ModContent.NPCType<NahdirOld>();
                }
                else if (args[1].Equals("new", StringComparison.OrdinalIgnoreCase))
                {
                    type = ModContent.NPCType<Nahdir>();
                }
                else
                {
                    caller.Reply(Usage);
                    return;
                }
                Vector2 location = caller.Player.Bottom + new Vector2(300f, 0f);
                if (Nahdir.TryFloor(location.X, location.Y - 96f, 640f, out Vector2 floor))
                {
                    location = floor;
                }
                int index = NPC.NewNPC(caller.Player.GetSource_Misc("LichComparison"), (int)location.X, (int)location.Y, type);
                if (index < Main.maxNPCs)
                {
                    Main.npc[index].netUpdate = true;
                    caller.Reply("Spawned " + args[1] + " Nahdir at NPC " + index + ".");
                }
                return;
            }
            if (args.Length == 2 && int.TryParse(args[0], out int selected) && selected >= 0 && selected < Main.maxNPCs
                && Main.npc[selected].active && Main.npc[selected].ModNPC is Nahdir lich)
            {
                caller.Reply(lich.DebugStart(args[1]));
                return;
            }
            foreach (NPC npc in Main.ActiveNPCs)
            {
                if (npc.ModNPC is Nahdir current)
                {
                    caller.Reply(npc.whoAmI + ": " + current.DebugAttackLabel);
                }
            }
            caller.Reply(Usage);
        }
    }
#endif
}
