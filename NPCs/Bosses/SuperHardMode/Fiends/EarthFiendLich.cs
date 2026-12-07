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
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede;
using CentipedeNPC = tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede.AncientCentipede;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends
{
    [AutoloadBossHead]
    public class EarthFiendLich : ModNPC, IStaggerable, IDebugAttackLabel
    {
        public enum Move : byte
        {
            Neutral, Lance, Skulls, Wheel, Step, Reaping, Fault, Crag, Tombfall,
            Takeoff, Landing, PhaseCue, Stagger, Rain, Death, SummonCentipede, FlankVolley, StaffDash,
            Underhand, Overhand, FlameCombo, FireWaveSlam
        }

        public const int WheelSkulls = 16;
        public const int WheelTeleportTicks = 30;
        public const int LanceSetCount = 4;
        public const int LanceSetInterval = 42;
        public const int FireWaveSlamTell = 48;
        public const int FireWaveSlamPressureTell = 40;
        public const int FireWaveSlamStrikeTicks = 8;
        public const float SweepPushSpeed = 12.5f;
        public const float ReapingPushSpeed = 10.5f;
        public const int SkullPassTell = 60;
        public const int SkullPassInterval = 20;
        public const int SkullPassCount = 8;
        public const int FlankFirstVolley = 48;
        public const int FlankTravelStart = 84;
        public const int FlankTravelTicks = 120;
        public const int FlankSecondVolley = 252;
        public const int TeleportTell = 60;
        public const int CataclysmMeteorCount = 12;
        public const int DashTell = 60;
        public const int DashTicks = 120;
        public const float DashSpeed = 24f;
        public const float MeleeRushSpeed = 15.5f;
        public const int MeleeRushMaxTicks = 54;
        public const int SweepTicks = 16;
        public bool IsStaffSweep => Action == Move.Underhand || Action == Move.Overhand || Action == Move.FlameCombo;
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

                if (Action != Move.Neutral && surgeAttack)
                {
                    label += " [Pressure]";
                }

                return label;
            }
        }
        public Vector2 StaffHead => rig.Point("Staff", new Vector2(16, 18), NPC.Bottom, facing);
        public Vector2 StaffButt => rig.Point("Staff", new Vector2(20, 174), NPC.Bottom, facing);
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
        EarthFiendLichRig rig;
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
        int meleeRushTicks;
        bool stepAmbush;
        byte wheelStage;
        float hitFlash;
        readonly List<EarthFiendLichRig.Snapshot> afterimages = new();
        Vector2 previousSweepHead;
        int flameClock;
        readonly List<(Vector2 Point, float Rotation, int Birth)> sweepFlames = new();
        readonly LichEncounterTelemetry telemetry = new();
        readonly List<Vector2> flightPath = new();
        Vector2 flightWaypoint;
        Vector2 plannedFlightGoal;
        int flightReplan;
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
        string SummonScene => "EarthKingLichCentipede:" + EncounterSerial;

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
            NPC.damage = 120;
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
            despawn = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.EarthFiendLich.DespawnHandler"), Color.DarkGreen, DustID.GreenFairy);
            rig = new EarthFiendLichRig(Mod);
            // Poise tuning belongs to GlobalNPC.PopulatePoiseProfiles; a break cancels unreleased casts.
        }

        public override void Unload()
        {
            EarthFiendLichRig.Unload();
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
            if (move == Move.Landing && airborne)
            {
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
            if (rig != null)
            {
                previousSweepHead = StaffHead;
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
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            global.AttackTelegraphing = false;
            global.AttackCommitted = false;
            if (authority && !centipedeSummoned && NPC.life <= NPC.lifeMax / 2 && Action == Move.Neutral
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
            if (airborne && Action != Move.Lance && !(Action == Move.Wheel && wheelStage == 1))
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
                    walkingSpeed = 3.3f;
                }
                float desired = direction * walkingSpeed;
                if (Math.Abs(target.Center.X - NPC.Center.X) < 110f)
                {
                    desired = 0f;
                }
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, desired, 0.12f);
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
                if (destination != Vector2.Zero)
                {
                    hoverGoal = destination;
                    flightReplan = 0;
                    return;
                }
                Enter(Move.Neutral, 40);
            }
            // Stay grounded for ~4 ground attacks before willingly taking off (unless no ground attack can reach).
            if (!airborne && !HasMajorHazard() && actionsInMode >= 4 && !IsPressuring)
            {
                if (TryFloor(NPC.Center.X, NPC.Bottom.Y - 16f, 96f, out Vector2 floor)
                    && CanTakeoff())
                {
                    destination = floor - new Vector2(0f, 160f);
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
                if (move == Move.Crag && !FindCrag(target))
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
            if (!airborne && !HasMajorHazard() && TryFloor(NPC.Center.X, NPC.Bottom.Y - 16f, 96f, out Vector2 takeoffFloor) && CanTakeoff())
            {
                destination = takeoffFloor - new Vector2(0f, 160f);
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
            for (float offset = 24f; offset <= distance; offset += 24f)
            {
                Vector2 feet = NPC.Bottom + new Vector2(direction * offset, 0f);
                if (Collision.SolidCollision(feet - new Vector2(44f, 180f), 88, 178)
                    || !TryFloor(feet.X, feet.Y - 16f, 48f, out Vector2 floor) || Math.Abs(floor.Y - feet.Y) > 16f)
                {
                    return false;
                }
            }
            return true;
        }

        bool CanTakeoff()
        {
            // Clear the 224px silhouette plus 120px ascent, including the head above the core hurtbox.
            Vector2 top = NPC.Bottom - new Vector2(NPC.width / 2f, 344f);
            return !Collision.SolidCollision(top, NPC.width, 342);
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
                if (projectile.ModProjectile is LichCeilingCrag crag && crag.BelongsTo(NPC))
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

                        // Stop climbing if solid tiles are within 3 tiles above Lich King's 224px crown.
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
                                    ModContent.ProjectileType<LichIchorFragment>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                    if (authority && (Clock < 24 || (meleeRushing && meleeRushTicks < 18) || (Action == Move.FlameCombo && Event(1, tell + SweepTicks + 8))))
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
                            ModContent.ProjectileType<LichStaffStrike>(), 70, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    // Hold in the weapon-cocked-back pose and rush swiftly toward the player until in swipe range.
                    if (authority && Clock == sweepCockTick)
                    {
                        bool shouldRush = meleeRushTicks < MeleeRushMaxTicks
                            && (target.Center.X - NPC.Center.X) * facing > 155f
                            && DashLane(facing, 28f);
                        if (shouldRush != meleeRushing)
                        {
                            meleeRushing = shouldRush;
                            NPC.netUpdate = true;
                        }
                    }
                    GetSweep(out float sweepAngle, out float sweepExtension, out bool sweepArmed, out int sweepRelease);
                    bool sweepStarting = Clock >= sweepRelease - 4 && Clock < sweepRelease;
                    global.AttackTelegraphing = meleeRushing || Clock < sweepRelease - 3;
                    global.AttackCommitted = !meleeRushing && Clock >= sweepRelease - 20 && Clock < sweepRelease + 10;
                    if (authority)
                    {
                        bool advancing = (sweepStarting || sweepArmed) && (target.Center.X - NPC.Center.X) * facing > 70f && DashLane(facing, 28f);
                        if (advancing != sweepAdvancing)
                        {
                            sweepAdvancing = advancing;
                            NPC.netUpdate = true;
                        }
                    }
                    if (meleeRushing)
                    {
                        meleeRushTicks++;
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * MeleeRushSpeed, 0.35f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else if ((sweepStarting || sweepArmed) && sweepAdvancing)
                    {
                        float pushSpeed = SweepPushSpeed;
                        if (sweepStarting && !sweepArmed)
                        {
                            pushSpeed = SweepPushSpeed * 0.5f;
                        }
                        NPC.velocity.X = facing * pushSpeed;
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else if (Clock < sweepCockTick && (target.Center.X - NPC.Center.X) * facing > 155f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * (MeleeRushSpeed * 0.65f), 0.25f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else
                    {
                        NPC.velocity.X *= 0.65f;
                    }
                    if (phase >= 2 && (Action == Move.Underhand || Action == Move.Overhand) && Event(2, tell + SweepTicks + 16))
                    {
                        // Phase 2+ dodge-behind punish: if the player rolled behind Lich, pivot straight into a follow-up.
                        float behindDelta = (target.Center.X - NPC.Center.X) * facing;
                        if (behindDelta < -24f && Math.Abs(target.Center.X - NPC.Center.X) < 280f
                            && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 96f && Main.rand.NextFloat() < 0.50f)
                        {
                            facing = -facing;
                            if (Math.Abs(target.Center.X - NPC.Center.X) <= 200f)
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
                            ModContent.ProjectileType<LichStaffStrike>(), 75, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                            65,
                            3f,
                            Main.myPlayer,
                            NPC.whoAmI,
                            EncounterSerial);
                        Main.projectile[wave].netUpdate = true;
                    }
                    int slamCockTick = slamTell - 18;
                    if (authority && Clock == slamCockTick)
                    {
                        bool shouldRush = meleeRushTicks < MeleeRushMaxTicks
                            && (target.Center.X - NPC.Center.X) * facing > 220f
                            && DashLane(facing, 28f);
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
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * (MeleeRushSpeed * 0.9f), 0.32f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else if (Clock < slamCockTick && (target.Center.X - NPC.Center.X) * facing > 220f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * (MeleeRushSpeed * 0.55f), 0.25f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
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
                            ModContent.ProjectileType<LichStaffStrike>(), 70, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    if (Clock >= DashTell && Clock < DashTell + DashTicks && !dashStopped)
                    {
                        if (authority)
                        {
                            bool hitWall = NPC.collideX || Collision.SolidCollision(NPC.Bottom + new Vector2(dashDirection * 24f - 44f, -176f), 88, 174);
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
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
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

                            if (horizontalGap <= 220f)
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
                                Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorFragment>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                                68,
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
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, aim * 6f, ModContent.ProjectileType<LichFuneralSkull>(), 50, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, NPC.target);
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
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center + direction * 120f, direction * 8f, ModContent.ProjectileType<LichFuneralSkull>(), 50, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, -1f);
                        }
                    }
                    if (phase >= 2 && Event(1, 42))
                    {
                        for (int index = 0; index < 12; index++)
                        {
                            Vector2 direction = aim.RotatedBy(index * MathHelper.TwoPi / 12f);
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center + direction * 100f, direction * 3f,
                                ModContent.ProjectileType<LichShadowflame>(), 50, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                case Move.Step:
                    int stepTell = TeleportTell;
                    tell = stepTell;
                    if (phase == 3 && !stepAmbush)
                    {
                        for (int index = 0; index < 8; index++)
                        {
                            if (Event(index + 1, 12 + index * 10))
                            {
                                Vector2 velocity = new Vector2(0f, -9f).RotatedBy(MathHelper.ToRadians((index - 3.5f) * 26f / 7f));
                                Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorBolt>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, (float)Move.Rain);
                            }
                        }
                    }
                    if (Event(0, stepTell))
                    {
                        if (!Collision.SolidCollision(destination - new Vector2(44f, 224f), 88, 224))
                        {
                            mark = NPC.Bottom;
                            NPC.Bottom = destination;
                            previousFeet = destination;
                            lastBodyX = NPC.position.X;
                            NPC.velocity = Vector2.Zero;
                            anchor = destination;
                            hoverGoal = destination + new Vector2(-facing * 90f, 0f);
                            hoverClock = 90;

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
                                if (Math.Abs(target.Center.X - NPC.Center.X) <= 230f)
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
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero, ModContent.ProjectileType<LichStaffStrike>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    if (authority && Clock == reapingCockTick)
                    {
                        bool shouldRush = meleeRushTicks < MeleeRushMaxTicks
                            && (target.Center.X - NPC.Center.X) * facing > 145f
                            && DashLane(facing, 28f);
                        if (shouldRush != meleeRushing)
                        {
                            meleeRushing = shouldRush;
                            NPC.netUpdate = true;
                        }
                    }
                    bool reapingActive = !meleeRushing && Clock >= 45 && Clock < 61;
                    if (authority)
                    {
                        bool advancing = reapingActive && (target.Center.X - NPC.Center.X) * facing > 70f && DashLane(facing, 28f);
                        if (advancing != sweepAdvancing)
                        {
                            sweepAdvancing = advancing;
                            NPC.netUpdate = true;
                        }
                    }
                    if (meleeRushing)
                    {
                        meleeRushTicks++;
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * MeleeRushSpeed, 0.35f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else if (reapingActive && sweepAdvancing)
                    {
                        NPC.velocity.X = facing * ReapingPushSpeed;
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else if (Clock < reapingCockTick && (target.Center.X - NPC.Center.X) * facing > 145f && DashLane(facing, 28f))
                    {
                        NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * (MeleeRushSpeed * 0.6f), 0.25f);
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                        Collision.StepDown(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else
                    {
                        NPC.velocity.X *= 0.72f;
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
                                    65,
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
                        float fall = mark.Y - destination.Y - 134f;
                        float duration = Math.Max(24f, MathF.Sqrt(Math.Max(1f, fall) / 0.14f));
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), destination + new Vector2(0f, 67f), Vector2.Zero, ModContent.ProjectileType<LichCeilingCrag>(), 70, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, duration);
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
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), mark, Vector2.Zero, ModContent.ProjectileType<LichLandingPulse>(), 65, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                                        60,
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
                    NPC.velocity.Y = MathHelper.Clamp((destination.Y - NPC.Bottom.Y) * 0.10f, -4f, 0f);
                    if (authority && Clock >= 36)
                    {
                        airborne = true;
                        anchor = NPC.Bottom;
                        actionsInMode = 0;
                        flightTicks = 0;
                        hoverGoal = Vector2.Zero;
                        hoverClock = 0;
                        bag.Clear();
                        Enter(Move.Neutral, 24);
                    }
                    return;
                case Move.Landing:
                case Move.Stagger:
                    if (Action == Move.Stagger && airborne)
                    {
                        if (authority && Clock >= 45)
                        {
                            Enter(Move.Neutral, 30);
                        }
                        return;
                    }
                    if (airborne)
                    {
                        // No supported landing exists: cancel the attack and remain harmless in low hover.
                        if (destination == Vector2.Zero)
                        {
                            NPC.velocity *= 0.8f;
                            if (authority && Clock >= 30)
                            {
                                actionsInMode = 0;
                                bag.Clear();
                                Enter(Move.Neutral, 24);
                            }
                            return;
                        }
                        hoverGoal = destination;
                        if (Vector2.Distance(NPC.Bottom, destination) > 8f)
                        {
                            if (authority && Clock > 600)
                            {
                                actionsInMode = 0;
                                Enter(Move.Neutral, 24);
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
                    if (authority && NPC.collideY && Clock >= 30)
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

        // 220-degree envelope /179.4-degree live arc. Two live windows start44t apart, leaving34t after the first ends.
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
                if (Action == Move.Step)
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
            rig.Evaluate(clip, poseTick, motion, stride, movement);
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
            if (Action == Move.Fault || Action == Move.Tombfall)
            {
                rig.PlantStaff(MathHelper.Clamp(Clock / 40f, 0f, 1f));
            }
        }

        public bool StaffCollides(Rectangle target)
        {
            if (IsStaffSweep)
            {
                if (!StaffDamageActive || !Collision.CanHitLine(StaffHead, 1, 1, target.Center.ToVector2(), 1, 1))
                {
                    return false;
                }
                float collision = 0f;
                return Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), previousSweepHead, StaffHead, 76f, ref collision);
            }
            if (Action == Move.FireWaveSlam)
            {
                if (!StaffDamageActive || !Collision.CanHitLine(StaffHead, 1, 1, target.Center.ToVector2(), 1, 1))
                {
                    return false;
                }
                float collision = 0f;
                return Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), previousSweepHead, StaffHead, 80f, ref collision)
                    || Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), StaffButt, StaffHead, 64f, ref collision);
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
            if (Action != Move.Reaping || Clock < 49 || Clock >= 61)
            {
                return false;
            }
            return rig.HitsStaff(target, previousFeet, NPC.Bottom, facing, Clock);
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
                && (meleeRushing || (StaffDamageActive && Math.Abs(NPC.velocity.X) > 4f)) && flameClock % 2 == 0)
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
            if (Action == Move.Step && Clock < activeStepTell)
            {
                if (previousVisualClock < activeStepTell - 2 && Clock >= activeStepTell - 2)
                {
                    afterimages.Add(rig.CaptureSnapshot(NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, new Color(180, 95, 255), 24));
                }
                LichHazard.TeleportCloud(NPC.Center, false);
                LichHazard.TeleportCloud(destination - new Vector2(0f, 90f), false);
            }
            if (Action == Move.Step && (fired & 1) != 0 && seenTeleportSequence != sequence && Clock <= activeStepTell + 8)
            {
                seenTeleportSequence = sequence;
                LichHazard.TeleportCloud(mark - new Vector2(0f, 90f), true);
                LichHazard.TeleportCloud(NPC.Center, true);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 1f, Pitch = -0.25f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.55f, Pitch = -0.6f }, NPC.Center);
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
            previousVisualClock = Clock;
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
                EarthFiendLichRig.Snapshot ghost = afterimages[index];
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
                string path = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/CeilingCrag";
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
                || move == Move.Stagger || move == Move.Death || move == Move.SummonCentipede)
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
                destination = NPC.Bottom - new Vector2(0f, 96f);
                if (!CanTakeoff())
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
        public override string Description => "Compare Lich versions and test a move at an idle boundary.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (args.Length == 1 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                caller.Reply("Lich moves: " + string.Join(", ", Enum.GetNames<EarthFiendLich.Move>()));
                return;
            }
            if (args.Length == 2 && args[0].Equals("spawn", StringComparison.OrdinalIgnoreCase))
            {
                int type;
                if (args[1].Equals("old", StringComparison.OrdinalIgnoreCase))
                {
                    type = ModContent.NPCType<EarthFiendLichOld>();
                }
                else if (args[1].Equals("new", StringComparison.OrdinalIgnoreCase))
                {
                    type = ModContent.NPCType<EarthFiendLich>();
                }
                else
                {
                    caller.Reply(Usage);
                    return;
                }
                Vector2 location = caller.Player.Bottom + new Vector2(300f, 0f);
                if (EarthFiendLich.TryFloor(location.X, location.Y - 96f, 640f, out Vector2 floor))
                {
                    location = floor;
                }
                int index = NPC.NewNPC(caller.Player.GetSource_Misc("LichComparison"), (int)location.X, (int)location.Y, type);
                if (index < Main.maxNPCs)
                {
                    Main.npc[index].netUpdate = true;
                    caller.Reply("Spawned " + args[1] + " Lich at NPC " + index + ".");
                }
                return;
            }
            if (args.Length == 2 && int.TryParse(args[0], out int selected) && selected >= 0 && selected < Main.maxNPCs
                && Main.npc[selected].active && Main.npc[selected].ModNPC is EarthFiendLich lich)
            {
                caller.Reply(lich.DebugStart(args[1]));
                return;
            }
            foreach (NPC npc in Main.ActiveNPCs)
            {
                if (npc.ModNPC is EarthFiendLich current)
                {
                    caller.Reply(npc.whoAmI + ": " + current.DebugAttackLabel);
                }
            }
            caller.Reply(Usage);
        }
    }
#endif
}
