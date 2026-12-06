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
            Underhand, Overhand, FlameCombo
        }

        public const int WheelSkulls = 16;
        public const int SkullPassTell = 60;
        public const int SkullPassInterval = 20;
        public const int SkullPassCount = 8;
        public const int FlankFirstVolley = 48;
        public const int FlankTravelStart = 84;
        public const int FlankTravelTicks = 120;
        public const int FlankSecondVolley = 252;
        public const int TeleportTell = 60;
        public const int DashTell = 60;
        public const int DashTicks = 30;
        public const float DashSpeed = 16f;
        public const int SweepTicks = 16;
        public bool IsStaffSweep => Action == Move.Underhand || Action == Move.Overhand || Action == Move.FlameCombo;
        public bool IsPressuring => pressureAttacks > 0 || surgeAttack;

        public Move Action { get; private set; }
        public int Clock { get; private set; }
        public int EncounterSerial { get; private set; }
        public bool EncounterEnding { get; private set; }
        public string DebugAttackLabel => DebugLabels.Humanize(Action.ToString()) + " / " + (airborne ? "Hover" : "Ground") + (IsPressuring ? " / Pressure" : "");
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
                return Action == Move.Reaping && Clock >= 49 && Clock < 61;
            }
        }
        public bool AllowsServantAttack => Action == Move.Neutral && !HasMajorHazard() && !IsPressuring;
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
                delay = Math.Min(delay, 12);
            }
            else if (move == Move.Neutral && surgeAttack)
            {
                delay = Math.Max(delay, 90);
            }
            if (move == Move.Neutral && pressureAttacks == 0 && centipedeSlot >= 0 && centipedeSlot < Main.maxNPCs
                && Main.npc[centipedeSlot].active && Main.npc[centipedeSlot].ModNPC is CentipedeNPC companion && !companion.IsCollapsed)
            {
                // Leave time for existing spells to expire, then give the companion a genuine turn to attack.
                delay = Math.Max(delay, 180);
            }
            if (move == Move.Landing && airborne)
            {
                destination = Vector2.Zero;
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
            if ((move != Move.Neutral && move < Move.Takeoff) || move == Move.Rain || move == Move.FlankVolley || move == Move.StaffDash || IsStaffSweep)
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
                    cooldowns[(int)move] = 900;
                }
                if (move == Move.Wheel)
                {
                    cooldowns[(int)move] = 480;
                }
                if (move == Move.FlankVolley)
                {
                    cooldowns[(int)move] = 360;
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
                            vessel.ai[3] = 181;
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

            NPC.noGravity = airborne;
            NPC.noTileCollide = false;
            NPC.spriteDirection = facing;
            if (!airborne && Action != Move.Takeoff && Action != Move.Death)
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
            if (airborne)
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
                Vector2 desired = (flightWaypoint - NPC.Bottom) * 0.10f;
                desired.X = MathHelper.Clamp(desired.X, -5.5f, 5.5f);
                desired.Y = MathHelper.Clamp(desired.Y, -4f, 4f);
                NPC.velocity = Vector2.Lerp(NPC.velocity, desired, 0.2f);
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
            else
            {
                NPC.velocity.X *= 0.82f;
            }
            if (Action == Move.Neutral || (Clock < 30 && Action != Move.Death && !IsStaffSweep))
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
                Clock++;
                if (authority && Clock == 30)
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
                && (centipede.IsCommitting || centipede.IsPressuring))
            {
                wait = 15;
                return;
            }
            if (pressureCooldown == 0 && !IsPressuring && !HasMajorHazard() && (!airborne || actionsInMode >= 3))
            {
                pressureAttacks = 3;
                pressureWindow = 600;
                pressureCooldown = 1020;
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
            if (airborne && !HasMajorHazard() && (IsPressuring || actionsInMode >= 4 || flightTicks >= 1500))
            {
                Enter(Move.Landing, 0);
                if (destination != Vector2.Zero)
                {
                    hoverGoal = destination;
                    flightReplan = 0;
                    return;
                }
                Enter(Move.Neutral, 60);
            }
            if (!airborne && !IsPressuring && !HasMajorHazard() && actionsInMode >= 3)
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
                if (horizontal <= 120f && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 100f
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
                else if (horizontal >= 160f && horizontal <= 560f && cooldowns[(int)Move.StaffDash] == 0
                    && Math.Abs(target.Bottom.Y - NPC.Bottom.Y) <= 100f && DashLane(Math.Sign(target.Center.X - NPC.Center.X), 480f))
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
                    bag.Add(Move.Skulls);
                    bag.Add(Move.Wheel);
                    if (phase >= 2)
                    {
                        bag.Add(Move.Crag);
                        bag.Add(Move.Tombfall);
                    }
                    if (phase == 3)
                    {
                        bag.Add(Move.Rain);
                    }
                }
                else
                {
                    bag.Add(Move.StaffDash);
                    bag.Add(Move.Underhand);
                    bag.Add(Move.Overhand);
                    bag.Add(Move.FlameCombo);
                    bag.Add(Move.Lance);
                    bag.Add(Move.Reaping);
                    bag.Add(Move.Reaping);
                    bag.Add(Move.Fault);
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
                    && (airborne || Math.Abs(target.Center.X - NPC.Center.X) > 120f || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 100f
                    || !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)))
                {
                    continue;
                }
                if (move == Move.StaffDash && (airborne || Math.Abs(target.Center.X - NPC.Center.X) < 160f
                    || Math.Abs(target.Center.X - NPC.Center.X) > 560f || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 100f
                    || !DashLane(Math.Sign(target.Center.X - NPC.Center.X), 480f)))
                {
                    continue;
                }
                if (move == Move.Reaping && (airborne || Math.Abs(target.Center.X - NPC.Center.X) > 120f))
                {
                    continue;
                }
                if ((move == Move.Lance || move == Move.Skulls || move == Move.Rain || move == Move.FlankVolley)
                    && (distance < 240f || distance > 1000f || !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)))
                {
                    continue;
                }
                if (move == Move.Fault && (airborne || distance < 180f || distance > 600f))
                {
                    continue;
                }
                if (move == Move.Wheel && (!airborne || distance < 300f || distance > 1000f))
                {
                    continue;
                }
                if ((move == Move.Skulls || move == Move.FlankVolley) && (!airborne || Math.Abs(target.Center.X - NPC.Center.X) < 250f))
                {
                    continue;
                }
                if (move == Move.Crag && (!airborne || !FindCrag(target)))
                {
                    continue;
                }
                if (move == Move.Step && !FindStep(target))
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
            wait = 20;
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
            if (!TryFloor(target.Center.X, target.Bottom.Y - 32f, 240f, out mark))
            {
                return false;
            }
            bool escape = false;
            foreach (int side in new[] { -1, 1 })
            {
                bool clear = true;
                for (int offset = 16; offset <= 192; offset += 16)
                {
                    if (!TryFloor(mark.X + side * offset, mark.Y - 32f, 64f, out Vector2 floor) || Math.Abs(floor.Y - mark.Y) > 16f)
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
            int column = (int)(mark.X / 16f);
            for (int row = (int)(mark.Y / 16f) - 20; row > (int)(mark.Y / 16f) - 44; row--)
            {
                if (!WorldGen.InWorld(column, row, 12))
                {
                    return false;
                }
                Tile tile = Main.tile[column, row];
                if (tile.HasTile && Main.tileSolid[tile.TileType] && !tile.IsActuated)
                {
                    destination = new Vector2(mark.X, (row + 1) * 16f);
                    for (float height = destination.Y; height < mark.Y - 134f; height += 16f)
                    {
                        if (Collision.SolidCollision(new Vector2(mark.X - 144f, height + 2f), 288, 132))
                        {
                            return false;
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        bool HasMajorHazard()
        {
            for (int index = 0; index < Main.maxProjectiles; index++)
            {
                Projectile projectile = Main.projectile[index];
                if (projectile.active && projectile.ModProjectile is LichHazard hazard && hazard.BelongsTo(NPC))
                {
                    return true;
                }
                if (projectile.active && projectile.timeLeft > 60 && projectile.ModProjectile is LichIchorFragment fragment && fragment.BelongsTo(NPC))
                {
                    return true;
                }
            }
            for (int index = 0; index < Main.maxNPCs; index++)
            {
                NPC other = Main.npc[index];
                if (other.active && other.ModNPC is LichIchorVessel && (int)other.ai[0] == NPC.whoAmI && (int)other.ai[1] == EncounterSerial)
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
                    if (Event(7, 30))
                    {
                        aim = (target.Center - StaffHead).SafeNormalize(new Vector2(facing, 0f));
                    }
                    for (int index = 0; index < 3; index++)
                    {
                        if (Event(index, 38 + index * 8))
                        {
                            Vector2 velocity = aim.RotatedBy(MathHelper.ToRadians((index - 1) * 10f)) * 10f;
                            int projectile = Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorFragment>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                            Main.projectile[projectile].netUpdate = true;
                        }
                    }
                    end = 84;
                    break;
                case Move.Underhand:
                case Move.Overhand:
                case Move.FlameCombo:
                    tell = 54;
                    int sweepRecovery = 60;
                    if (surgeAttack)
                    {
                        tell = 44;
                        sweepRecovery = 44;
                    }
                    if (authority && (Clock < 24 || Action == Move.FlameCombo && Event(1, tell + SweepTicks + 8)))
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
                    GetSweep(out float sweepAngle, out float sweepExtension, out bool sweepArmed, out int sweepRelease);
                    global.AttackTelegraphing = Clock < sweepRelease - 3;
                    global.AttackCommitted = Clock >= sweepRelease - 20 && Clock < sweepRelease + 10;
                    if (authority)
                    {
                        bool advancing = sweepArmed && (target.Center.X - NPC.Center.X) * facing > 70f && DashLane(facing, 24f);
                        if (advancing != sweepAdvancing)
                        {
                            sweepAdvancing = advancing;
                            NPC.netUpdate = true;
                        }
                    }
                    if (sweepArmed && sweepAdvancing)
                    {
                        NPC.velocity.X = facing * 3.5f;
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                    else
                    {
                        NPC.velocity.X *= 0.65f;
                    }
                    end = tell + SweepTicks + sweepRecovery;
                    if (Action == Move.FlameCombo)
                    {
                        end += 8 + 20 + SweepTicks;
                    }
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
                        if (authority && (!DashLane(dashDirection, 24f) || NPC.collideX))
                        {
                            dashStopped = true;
                            NPC.netUpdate = true;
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
                    tell = 48;
                    if (Event(10, 36))
                    {
                        mark = target.Bottom;
                    }
                    for (int index = 0; index < 9; index++)
                    {
                        if (Event(index, 48 + index * 10))
                        {
                            float fall = Math.Max(16f, mark.Y - StaffHead.Y);
                            float duration = (9f + MathF.Sqrt(81f + 0.4f * fall)) / 0.2f;
                            Vector2 landing = mark + new Vector2((index - 4) * 55f, 0f);
                            Vector2 velocity = new((landing.X - StaffHead.X) / duration, -9f);
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), StaffHead, velocity, ModContent.ProjectileType<LichIchorBolt>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, (float)Move.Rain);
                        }
                    }
                    end = 180;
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
                    end = 114;
                    break;
                case Move.Step:
                    tell = TeleportTell;
                    if (phase == 3)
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
                    if (Event(0, TeleportTell))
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
                            int vessel = NPC.NewNPC(NPC.GetSource_FromAI(), (int)StaffHead.X, (int)StaffHead.Y, ModContent.NPCType<LichIchorVessel>(), 0, NPC.whoAmI, EncounterSerial, phase);
                            if (vessel < Main.maxNPCs)
                            {
                                Main.npc[vessel].Center = StaffHead;
                                Main.npc[vessel].velocity = new Vector2(0f, -5f);
                                Main.npc[vessel].netUpdate = true;
                            }
                        }
                    }
                    end = TeleportTell + 56;
                    break;
                case Move.Reaping:
                    tell = 44;
                    if (Event(0, 1))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero, ModContent.ProjectileType<LichStaffStrike>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                    }
                    end = 132;
                    break;
                case Move.Fault:
                    tell = 52;
                    if (Event(0, 52))
                    {
                        if (TryFloor(StaffButt.X, NPC.Bottom.Y - 24f, 96f, out Vector2 floor))
                        {
                            Projectile.NewProjectile(NPC.GetSource_FromAI(), floor - new Vector2(0f, 16f), new Vector2(facing * 10f, 0f), ModContent.ProjectileType<LichStoneCrest>(), 50, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
                        }
                    }
                    end = 94;
                    break;
                case Move.Crag:
                    tell = 88;
                    if (Event(0, 88))
                    {
                        float fall = mark.Y - destination.Y - 134f;
                        float duration = Math.Max(24f, MathF.Sqrt(Math.Max(1f, fall) / 0.14f));
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), destination + new Vector2(0f, 67f), Vector2.Zero, ModContent.ProjectileType<LichCeilingCrag>(), 65, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial, duration);
                    }
                    end = 160;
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
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), mark, Vector2.Zero, ModContent.ProjectileType<LichLandingPulse>(), 60, 0f, Main.myPlayer, NPC.whoAmI, EncounterSerial);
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
                    tell = 45;
                    end = 45;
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
                Enter(Move.Neutral, 24);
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
            if (airborne || Action == Move.Takeoff)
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
            if (Action == Move.StaffDash || IsStaffSweep)
            {
                clip = "idle";
                motion = "idle";
                movement = 0f;
            }
            else if (Action == Move.Reaping)
            {
                clip = "staff_low_sweep";
                poseTick = Clock;
                movement = 0f;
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
                }
                if (Action == Move.Crag)
                {
                    tell = 88;
                }
                if (Action == Move.Step)
                {
                    tell = TeleportTell;
                }
                if (Action == Move.Rain || Action == Move.FlankVolley)
                {
                    tell = 48;
                }
                if (Action == Move.Tombfall)
                {
                    tell = 72;
                }
                poseTick = Math.Min(64f, Clock * 64f / tell);
                int holdUntil = tell + 16;
                if (Action == Move.Skulls)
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
            if (Action == Move.Lance || Action == Move.Skulls || Action == Move.FlankVolley || Action == Move.Rain)
            {
                Vector2 direction = aim;
                if (Action == Move.Rain)
                {
                    direction = -Vector2.UnitY;
                }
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
            sweepFlames.RemoveAll(flame => flameClock - flame.Birth >= 14);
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
                    releases = new[] { 38, 46, 54 };
                    break;
                case Move.FlankVolley:
                    releases = new[] { FlankFirstVolley, FlankFirstVolley + 8, FlankFirstVolley + 16, FlankSecondVolley, FlankSecondVolley + 8, FlankSecondVolley + 16 };
                    break;
                case Move.Rain:
                    releases = new int[9];
                    for (int index = 0; index < releases.Length; index++)
                    {
                        releases[index] = 48 + index * 10;
                    }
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
                    releases = new[] { 72 };
                    if (phase >= 2)
                    {
                        releases = new[] { 42, 72 };
                    }
                    bodyDust = DustID.Shadowflame;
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
                float radius = 72f;
                if (Action == Move.Crag)
                {
                    radius = 152f;
                }
                for (int index = 0; index < 4; index++)
                {
                    Vector2 offset = new(Main.rand.NextFloat(-radius, radius), -2f);
                    Dust grit = Dust.NewDustPerfect(mark + offset, DustID.Stone, new Vector2(0f, -1.5f), 30, default, 1.1f);
                    grit.noGravity = true;
                }
            }
            if (Action == Move.Step && Clock < TeleportTell)
            {
                LichHazard.TeleportCloud(NPC.Center, false);
                LichHazard.TeleportCloud(destination - new Vector2(0f, 90f), false);
            }
            if (Action == Move.Step && (fired & 1) != 0 && seenTeleportSequence != sequence && Clock <= TeleportTell + 8)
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
            // Keep the actual staff, hands and upright silhouette readable over the surrounding fire.
            rig.Draw(spriteBatch, NPC.Bottom + new Vector2(0f, NPC.gfxOffY), facing, NPC.GetAlpha(drawColor));
            if (Action == Move.SummonCentipede)
            {
                float power = MathHelper.Clamp(Clock / 90f, 0f, 1f) * MathHelper.Clamp((440f - Clock) / 50f, 0f, 1f);
                CentipedeEffects.DrawSummon(spriteBatch, NPC.Top - new Vector2(0, 100), Clock, power);
                CentipedeEffects.DrawSummon(spriteBatch, summonGround - new Vector2(0, 130), Clock + 34, power);
            }
            if (Action == Move.Wheel && Clock >= 30 && Clock < 72)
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
                float opacity = MathHelper.Lerp(0.2f, 0.75f, (Clock - 16f) / 72f);
                spriteBatch.Draw(slab, destination - screenPos, null, drawColor * opacity, 0f, new Vector2(144f, 0f), 1f, SpriteEffects.None, 0f);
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
                || move == Move.Underhand || move == Move.Overhand || move == Move.FlameCombo) && airborne)
            {
                return "Use Landing first.";
            }
            if ((move == Move.Wheel || move == Move.Crag || move == Move.Tombfall || move == Move.Rain || move == Move.Skulls || move == Move.FlankVolley) && !airborne)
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
