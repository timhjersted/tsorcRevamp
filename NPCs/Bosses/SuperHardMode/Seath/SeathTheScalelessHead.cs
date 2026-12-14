using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.ItemDropRules;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.Accessories.Ranged.BlueTearstoneRing;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy.Seath;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath
{
    [AutoloadBossHead]
    public class SeathTheScalelessHead : ModNPC, IStaggerable, IDebugAttackLabel
    {
        public enum SeathState : byte
        {
            Intro = 0,
            Recovery,
            Breath,
            SawStrafe,
            Hail,
            Crossfire,
            RamDive,
            TailCrescent,
            PrismBeam,
            CrystalNova,
            CurseSigil,
            Requiem
        }

        // Frost meter gain (FrostBuildup, meter caps at 100) per hit from ANY Seath damage source: contact from every segment
        // and the Primordial Crystals, plus every projectile he fires except the breath (tsorcGlobalProjectile.OnHitPlayer, by SourceNPCType).
        public const int FrostBuildupPerHit = 25;
        private const int ExpertContactDamage = 300;
        public static readonly int BreathDamage = ExpertDamage.Projectile(192);
        public static readonly int SmallShardDamage = ExpertDamage.Projectile(188);
        public static readonly int IceStormDamage = ExpertDamage.Projectile(200);
        public static readonly int LargeShardDamage = ExpertDamage.Projectile(284);
        public static readonly int RamDiveDamage = ExpertDamage.Projectile(ExpertContactDamage);

        public static int seathPieceSeperation = -5;

        // Measured on SeathTheScalelessHead.png (136x156, center y=78, jaw opening y=22..36): ~52px forward along head rotation.
        private const float MouthForwardOffset = 52f;
        private const float CrystalFlingSpeed = 18f;
        private const float FinalCrystalFlingSpeed = 28f;
        private const int FracturingArmorDurationTicks = 60 * 60;
        private const int StaggerMaxFallTicks = 120; // give up falling after 2s (no floor below) and go limp in place
        private const int StaggerLimpTicks = 180;    // 3s lying limp on the ground
        private const int StaggerRiseImmunityTicks = 240; // no re-stagger for 4s after he gets back up
        private const int StaggerDroopTicks = StaggerMaxFallTicks + StaggerLimpTicks + 30; // upper bound; TickStaggerCrash ends it
        private const int StaggerRecoveryTicks = 60;
        // Stagger tuning: body, leg and tail hits feed the head's poise bar at this share (head hits count in full),
        // and hits during committed attacks build this fraction of normal poise (Requiem always stays at 0).
        private const float SegmentPoiseShare = 0.5f;
        private const float CommittedPoiseFactor = 1f;
        private const int PrismThreadIntervalTicks = 360; // 6 seconds between final-crystal Prism Thread pulses
        private const int PrismThreadFirstDelayTicks = 90;
        private const int HorizontalShardCooldownTicks = 12 * 60; // 12-second overlapping horizontal ice shard volley above 50% HP
        private const int HorizontalShardLowHealthCooldownTicks = 24 * 60; // 24-second cooldown under 50% HP
        private const int HorizontalShardFirstDelayTicks = 4 * 60;
        private const string MoonlightFilterKey = "tsorcRevamp:SeathMoonlightRequiem";

        // Flip to false to revert to the legacy LivingOceanDye invulnerability pass kept side-by-side below.
        public const bool UseCrystalShellShader = true;

        // Shared pacing and movement tuning. Each attack keeps its own recovery constant so overlap and tempo can be tuned independently.
        private const int IntroDurationTicks = 120;
        private const float ScalelessRecoveryMultiplier = 0.75f;
        private const float RecoveryOrbitRadiusX = 450f;
        private const float RecoveryOrbitRadiusY = 240f;
        private const float RecoveryOrbitOffsetY = -120f;
        private const float RecoveryOrbitSpeed = 7.5f;
        // Wide graceful dragon glide orbit used during ranged/cast states so the head and neck never spin in tight circles.
        private const float GlideOrbitRadiusX = 460f;
        private const float GlideOrbitRadiusY = 210f;
        private const float GlideOrbitOffsetY = -170f;
        private const float GlideOrbitAngularSpeed = 0.020f;
        private const float GlideOrbitSpeed = 9.5f;

        // A1 Crystalline Breath
        private const int BreathTellTicks = 40;
        private const int BreathHalfTellTicks = 20;
        private const int BreathActiveTicks = SeathCrystalBreath.EmitDurationTicks;
        private const int BreathWindDownTicks = 15;
        private const int BreathRecoveryTicks = 70;
        private const float BreathMaxTurnRadiansPerTick = 0.020943951f; // 1.2 degrees/tick
        private const float BreathHoverOffsetX = 300f;
        private const float BreathHoverOffsetY = -120f;

        // A2 Saw Strafe
        private const byte SawPhaseApproach = 0;
        private const byte SawPhaseTell = 1;
        private const byte SawPhasePass = 2;
        private const int SawApproachMaxTicks = 85;
        private const int SawTellTicks = 28;
        private const int SawCount = 14;
        private const int SawDropIntervalTicks = 8;
        private const int SawPassTicks = SawCount * SawDropIntervalTicks + 10;
        private const int SawRecoveryTicks = 60;
        private const float SawLineupOffsetX = 950f;
        private const float SawLineupOffsetY = -330f;
        private const float SawApproachSpeed = 22f;
        private const float SawTellCruiseSpeed = 7f;
        private const float SawPassSpeed = 16f;

        // A3 Crystal Hail
        private const int HailTellTicks = 45;
        private const int HailShardCount = 11;
        private const int HailDropIntervalTicks = 7;
        private const int HailActiveTicks = HailTellTicks + (HailShardCount - 1) * HailDropIntervalTicks + 25;
        private const int HailRecoveryTicks = 80;
        private const float HailShardSpacingX = 145f;
        private const float HailSpawnHeightAbove = 380f;

        // A4 Crossfire Lanes
        private const int CrossfireTellTicks = SeathCrossfireIcicle.DefaultTellTicks;
        private const int CrossfirePostLaunchTicks = 30;
        private const int CrossfireTotalTicks = CrossfireTellTicks + CrossfirePostLaunchTicks;
        private const int CrossfireRecoveryTicks = 70;
        private const float CrossfireSpawnOffsetX = 700f;
        private const float CrossfireRowSpacingY = 96f;

        // A5 Ram Dive
        private const byte RamPhaseTell = 0;
        private const byte RamPhaseDive = 1;
        private const byte RamPhaseComboTurn = 2;
        private const int RamTellTicks = 35;
        private const int RamAimLockTick = RamTellTicks - 12; // aim locks for the final 12 ticks of the tell
        private const int RamComboTurnTicks = 16;
        private const int RamRecoveryTicks = 50;
        private const float RamPullbackDistance = 600f;
        private const float RamOvershootDistance = 400f;
        private const float RamDiveSpeed = 24f;
        private const float RamDoubleDiveChance = 0.65f;
        private const float RamSecondPullbackDistance = 440f;
        private const float RamBreathComboChance = 0.50f;
        private const float RamScalelessBreathComboChance = 0.65f;

        // A6 Moonlight Tail Crescent: 90t 5-segment tail curl telegraph -> 180-deg whip firing 13 crescents (3 + 10 more) -> 24t uncurl.
        private const int TailCrescentTellTicks = 90;
        private const int TailCrescentShotCount = 13;
        private const int TailCrescentShotInterval = 3;
        private const int TailCrescentWhipTicks = (TailCrescentShotCount - 1) * TailCrescentShotInterval;
        private const int TailCrescentUncurlTicks = 24;
        private const int TailCrescentTotalTicks = TailCrescentTellTicks + TailCrescentWhipTicks + TailCrescentUncurlTicks;
        private const int TailCrescentRecoveryTicks = 60;
        private const int TailWhipSegmentCount = 5;
        private const int TailWhipPivotSlot = 6;
        private const float TailWhipMaxBendPerJoint = 0.17453292f; // 10 degrees max bend between adjacent tail links
        private const float TailWhipMaxBendTipJoint = 0.2617994f; // 15 degrees for the last few, more flexible tip links
        private const int TailWhipTipJointCount = 2;
        private const float TailCrescentTriggerMaxRange = 1150f;
        private const float TailCrescentRearHalfArcRad = 1.4835298f; // 85 degrees off rear tail axis = rear 170-deg hemisphere
        private const float TailCrescentOrbitRadiusX = 440f;
        private const float TailCrescentOrbitRadiusY = 220f;
        private const float TailCrescentOrbitSpeed = 7.5f;

        // A7 Prism Beam
        private const byte PrismSubSweep = 0;
        private const byte PrismSubRefract = 1;
        private const byte PrismSubGroundSweep = 2;
        private const int PrismBeamTellTicks = 60;
        private const int PrismBeamTelegraphSpawnTick = PrismBeamTellTicks - SeathPrismBeam.BeamTelegraphTicks; // 30t beam preview
        private const int PrismBeamAimLockTick = PrismBeamTellTicks - 15; // locks and flares white for final 15 ticks
        private const int PrismBeamFireTicks = SeathPrismBeam.SweepActiveTicks;
        private const int PrismBeamTotalTicks = PrismBeamTellTicks + PrismBeamFireTicks + 10;
        private const int PrismBeamRecoveryTicks = 90;
        private const float PrismBeamSweepRadiansPerTick = 0.020943951f; // 90 degrees over 75 ticks (1.2 deg/t)
        private const float PrismBeamHalfSweepRadians = PrismBeamSweepRadiansPerTick * PrismBeamFireTicks * 0.5f; // 45 degrees

        // A8 Crystal Nova + follow-up 600px Blue Fire Explosion
        private const int CrystalNovaTellTicks = 50;
        private const int CrystalNovaTotalTicks = CrystalNovaTellTicks + SeathBlueNovaExplosion.TelegraphTicks + 15;
        private const int CrystalNovaRecoveryTicks = 80;

        // A9 Curse Sigil (Option B: two staggered waves of 3 sigils, 40t between waves and +60t per rune within each wave)
        private const int CurseSigilWaveIntervalTicks = 40;
        private const int CurseSigilRuneStaggerTicks = 60;
        private const int CurseSigilLastSpawnTick = CurseSigilWaveIntervalTicks + 2 * CurseSigilRuneStaggerTicks; // tick 160
        private const int CurseSigilTotalTicks = CurseSigilLastSpawnTick + 30;
        private const int CurseSigilRecoveryTicks = 60;
        private const float CurseSigilFlankOffsetX = 360f;
        private const float CurseSigilFlankOffsetY = 100f;
        private const float CampingRadiusPixels = 160f; // 10 tiles
        private const int CampingDurationTicks = 360;   // 6 seconds

        // A10 Moonlight Requiem
        private const byte RequiemPhaseTell = 0;
        private const byte RequiemPhaseSweep = 1;
        private const byte RequiemPhaseNovaTell = 2;
        private const byte RequiemPhaseExhausted = 3;
        private const int RequiemTellTicks = 45;
        private const int RequiemBeamTelegraphSpawnTick = RequiemTellTicks - SeathPrismBeam.BeamTelegraphTicks; // 30t beam preview
        private const int RequiemSweepTicks = SeathPrismBeam.RequiemSweepTicks; // 240t at 1.5 deg/t = full 360 degrees
        private const int RequiemNovaTellTicks = 35;                            // >30t roll cooldown gap after sweep
        private const int RequiemExhaustedTicks = 120;
        private const float RequiemSweepRadiansPerTick = 0.026179939f;          // 1.5 degrees/tick
        private const float RequiemOrbitRadius = 560f;

        private NPCDespawnHandler despawnHandler;
        private SeathState State = SeathState.Intro;
        private SeathState NextAttack = SeathState.Breath;
        private SeathState LastAttack = SeathState.Intro;
        private byte healthPhase = 1;
        private int stateTimer;
        private int recoveryLength = BreathRecoveryTicks;
        private short diveDurationTicks = 42;
        private short prismThreadTimer = PrismThreadIntervalTicks - PrismThreadFirstDelayTicks;
        private short horizontalShardTimer = HorizontalShardCooldownTicks - HorizontalShardFirstDelayTicks;
        private bool firstCrystalSpawned;
        private bool secondCrystalSpawned;
        private bool finalCrystalsSpawned;
        private bool halfHealthSkeletonsSpawned;
        private bool sawHalfHealthSkeletonsSpawned;
        private bool breathHalfTell;
        private bool requiemDone;
        private bool ramSecondDiveDone;
        private bool ramAuraDrawn;
        private Vector2 lockedAim = Vector2.UnitX;
        private Vector2 attackAnchor;
        private sbyte moveSign = 1;
        private float orbitAngle;
        private byte subPhase;
        private int flapWings;
        private bool stateJustChanged;

        // Server-only anti-camping tracker for weighting Curse Sigil in Phase 3+.
        private Vector2 campAnchorPos;
        private int campTicks;

        // Server-only attack bag. Clients follow synced State and NextAttack instead of rolling locally.
        private readonly AttackBag<SeathState> attackBag;

        public SeathTheScalelessHead()
        {
            attackBag = new AttackBag<SeathState>(RefillAttackBag);
        }

        private int ActiveBreathTellTicks => breathHalfTell ? BreathHalfTellTicks : BreathTellTicks;

        public bool IsBreathing
        {
            get
            {
                int tellTicks = ActiveBreathTellTicks;
                return State == SeathState.Breath && stateTimer >= tellTicks && stateTimer < tellTicks + BreathActiveTicks;
            }
        }

        public float BreathSweepAngle => lockedAim.ToRotation();

        public bool IsTelegraphingBeam
        {
            get
            {
                if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
                {
                    return false;
                }

                return State == SeathState.PrismBeam || (State == SeathState.Requiem && subPhase == RequiemPhaseTell);
            }
        }

        public bool IsUnblockableRamDive
        {
            get
            {
                if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
                {
                    return false;
                }

                return State == SeathState.RamDive && (subPhase == RamPhaseTell || subPhase == RamPhaseDive);
            }
        }

        public Vector2 GetMouthPosition()
        {
            Vector2 forward = (NPC.rotation - MathHelper.PiOver2).ToRotationVector2();
            return NPC.Center + forward * MouthForwardOffset;
        }

        public string DebugAttackLabel
        {
            get
            {
                string prefix = "P" + healthPhase + " ";

                if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
                {
                    return prefix + "Staggered";
                }

                if (State == SeathState.Intro)
                {
                    return prefix + "Intro";
                }

                if (State == SeathState.Recovery)
                {
                    return prefix + "Recovery -> " + DebugLabels.Humanize(NextAttack.ToString());
                }

                if (State == SeathState.Breath && breathHalfTell)
                {
                    return prefix + "Breath (Chain)";
                }

                if (State == SeathState.SawStrafe)
                {
                    string phaseTag = "Approach";
                    if (subPhase == SawPhaseTell)
                    {
                        phaseTag = "Tell";
                    }
                    else if (subPhase == SawPhasePass)
                    {
                        phaseTag = "Pass";
                    }

                    return prefix + "Saw Strafe (" + phaseTag + ")";
                }

                if (State == SeathState.RamDive)
                {
                    string phaseTag = "Tell";
                    if (subPhase == RamPhaseDive)
                    {
                        phaseTag = "Dive";
                    }
                    else if (subPhase == RamPhaseComboTurn)
                    {
                        phaseTag = "Turn";
                    }

                    string diveNumber = ramSecondDiveDone ? " 2" : string.Empty;
                    return prefix + "Ram Dive" + diveNumber + " (" + phaseTag + ")";
                }

                if (State == SeathState.PrismBeam)
                {
                    string beamTag = "Sweep";
                    if (subPhase == PrismSubRefract)
                    {
                        beamTag = "Refract";
                    }
                    else if (subPhase == PrismSubGroundSweep)
                    {
                        beamTag = "Ground Sweep";
                    }

                    return prefix + "Prism Beam (" + beamTag + ")";
                }

                if (State == SeathState.Requiem)
                {
                    string reqTag = "Tell";
                    if (subPhase == RequiemPhaseSweep)
                    {
                        reqTag = "Sweep";
                    }
                    else if (subPhase == RequiemPhaseNovaTell)
                    {
                        reqTag = "Nova";
                    }
                    else if (subPhase == RequiemPhaseExhausted)
                    {
                        reqTag = "Exhausted";
                    }

                    return prefix + "Moonlight Requiem (" + reqTag + ")";
                }

                return prefix + DebugLabels.Humanize(State.ToString());
            }
        }

        public override void SetStaticDefaults()
        {
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Frostburn] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Frostburn2] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][ModContent.BuffType<MorgulPoisoning>()] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][ModContent.BuffType<AbyssInferno>()] = true;
        }

        public override void SetDefaults()
        {
            NPC.width = 44;
            NPC.height = 44;
            DrawOffsetY = 49;
            NPC.aiStyle = NPCAIStyleID.Worm;
            NPC.knockBackResist = 0;
            NPC.timeLeft = 22500;
            ExpertDamage.Contact(NPC, ExpertContactDamage);
            NPC.defense = 0;
            NPC.HitSound = SoundID.NPCHit6;
            NPC.DeathSound = SoundID.Item119;
            NPC.lifeMax = 475000;
            Music = 12;
            NPC.boss = true;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.behindTiles = true;
            NPC.value = 670000;
            NPC.rarity = 40;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.SeathTheScalelessHead.DespawnHandler"), Color.Cyan, DustID.BlueFairy);

            // Stagger = crash to the ground and lie limp (see TickStaggerCrash); this is only the upper bound.
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.StaggerDurationTicks = StaggerDroopTicks;
            // Every segment builds stagger: head hits count in full, body/leg/tail hits at this share.
            globalNPC.SegmentPoiseShare = SegmentPoiseShare;
            globalNPC.StaggerOwnsMovement = true; // TickStaggerCrash drives the fall, skid and lift-off
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            byte flags = 0;
            if (firstCrystalSpawned)
            {
                flags |= 1;
            }
            if (secondCrystalSpawned)
            {
                flags |= 2;
            }
            if (finalCrystalsSpawned)
            {
                flags |= 4;
            }
            if (breathHalfTell)
            {
                flags |= 8;
            }
            if (requiemDone)
            {
                flags |= 16;
            }
            if (halfHealthSkeletonsSpawned)
            {
                flags |= 32;
            }
            if (ramSecondDiveDone)
            {
                flags |= 64;
            }

            writer.Write((byte)State);
            writer.Write((byte)NextAttack);
            writer.Write((byte)LastAttack);
            writer.Write(healthPhase);
            writer.Write((short)stateTimer);
            writer.Write((short)recoveryLength);
            writer.Write(diveDurationTicks);
            writer.Write(prismThreadTimer);
            writer.Write(flags);
            writer.Write(lockedAim.X);
            writer.Write(lockedAim.Y);
            writer.Write(attackAnchor.X);
            writer.Write(attackAnchor.Y);
            writer.Write(moveSign);
            writer.Write(orbitAngle);
            writer.Write(subPhase);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            State = (SeathState)reader.ReadByte();
            NextAttack = (SeathState)reader.ReadByte();
            LastAttack = (SeathState)reader.ReadByte();
            healthPhase = reader.ReadByte();
            stateTimer = reader.ReadInt16();
            recoveryLength = reader.ReadInt16();
            diveDurationTicks = reader.ReadInt16();
            prismThreadTimer = reader.ReadInt16();

            byte flags = reader.ReadByte();
            firstCrystalSpawned = (flags & 1) != 0;
            secondCrystalSpawned = (flags & 2) != 0;
            finalCrystalsSpawned = (flags & 4) != 0;
            breathHalfTell = (flags & 8) != 0;
            requiemDone = (flags & 16) != 0;
            halfHealthSkeletonsSpawned = (flags & 32) != 0;
            ramSecondDiveDone = (flags & 64) != 0;

            lockedAim = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            attackAnchor = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            moveSign = reader.ReadSByte();
            orbitAngle = reader.ReadSingle();
            subPhase = reader.ReadByte();
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            // Crashed and limp after a stagger: a free punish window, not a hazard.
            if (IsStaggerSlumping)
            {
                return false;
            }

            // During the unblockable Ram Dive, SeathRamDiveHitbox delivers the shield-bypassing hit so raw contact cannot be blocked instead.
            if (IsUnblockableRamDive)
            {
                return false;
            }

            return true;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {
            target.AddBuff(ModContent.BuffType<Frostbite>(), 1 * 60, false);
            target.AddBuff(ModContent.BuffType<FracturingArmor>(), FracturingArmorDurationTicks, false);
            FrostBuildup.Apply(target, FrostBuildupPerHit);
        }

        public void OnStagger(NPC npc)
        {
            breathHalfTell = false;
            ramSecondDiveDone = false;
            UpdateMoonlightOverlay(false, 0f);

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.85f, Pitch = -0.35f }, NPC.Center);
                UsefulFunctions.ScreenShake(NPC.Center, 5f, 12, 550f);

                // Loose crystal shards and frost scatter outward from the staggered head.
                for (int i = 0; i < 32; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                    Dust body = Dust.NewDustPerfect(NPC.Center + dir * Main.rand.NextFloat(6f, 28f), bodyType, dir * Main.rand.NextFloat(2.5f, 7.5f), 40, default, Main.rand.NextFloat(1.0f, 1.55f));
                    body.noGravity = true;
                }

                for (int i = 0; i < 18; i++)
                {
                    Vector2 shardVel = new Vector2(Main.rand.NextFloat(-6.5f, 6.5f), Main.rand.NextFloat(-6f, 1.5f));
                    int shardType = i % 3 == 0 ? DustID.AncientLight : DustID.BlueCrystalShard;
                    Dust shard = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(24f, 24f), shardType, shardVel, 20, default, Main.rand.NextFloat(0.85f, 1.35f));
                    shard.noGravity = shardType == DustID.AncientLight;
                }

                for (int i = 0; i < 10; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Dust haze = Dust.NewDustPerfect(NPC.Center + dir * Main.rand.NextFloat(4f, 18f), DustID.Cloud, dir * Main.rand.NextFloat(0.8f, 2.2f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.6f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    haze.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                EnterRecovery(StaggerRecoveryTicks);
            }
        }

        private void RefillAttackBag(List<SeathState> cards)
        {
            bool belowHalfHealth = NPC.life <= NPC.lifeMax / 2;

            cards.Add(SeathState.Breath);
            if (healthPhase == 1)
            {
                cards.Add(SeathState.Breath);
            }

            if (!belowHalfHealth)
            {
                cards.Add(SeathState.SawStrafe);
                cards.Add(SeathState.Hail);
            }

            cards.Add(SeathState.RamDive);
            cards.Add(SeathState.TailCrescent);

            if (healthPhase >= 2)
            {
                cards.Add(SeathState.PrismBeam);
                cards.Add(SeathState.CrystalNova);
            }

            if (healthPhase >= 3)
            {
                cards.Add(SeathState.CurseSigil);
            }
        }

        public override void AI()
        {
            NPC.noGravity = true;
            NPC.noTileCollide = true;

            flapWings++;
            if (!Main.dedServ)
            {
                if (flapWings == 30 || flapWings == 60)
                {
                    SoundEngine.PlaySound(SoundID.Item32 with { Volume = 0.4f, Pitch = 0.0f }, NPC.position);
                }
                else if (flapWings >= 90)
                {
                    SoundEngine.PlaySound(SoundID.Item32 with { Volume = 0.4f, Pitch = 0.1f }, NPC.position);
                    flapWings = 0;
                }
            }
            else if (flapWings >= 90)
            {
                flapWings = 0;
            }

            // Keep AIWorm running every tick so all 12 follower segments stay spawned and linked;
            // each state overwrites head velocity and rotation below before position integrates.
            int[] bodyTypes = new int[]
            {
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessLegs>(),
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessLegs>(),
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessBody>(),
                ModContent.NPCType<SeathTheScalelessBody2>(),
                ModContent.NPCType<SeathTheScalelessBody3>(),
                ModContent.NPCType<SeathTheScalelessBody3>()
            };

            float wormMaxSpeed = State == SeathState.Recovery ? 7f : 10f;
            tsorcRevampGlobalNPC.AIWorm(
                NPC,
                ModContent.NPCType<SeathTheScalelessHead>(),
                bodyTypes,
                ModContent.NPCType<SeathTheScalelessTail>(),
                13,
                seathPieceSeperation,
                wormMaxSpeed,
                0.17f,
                true,
                false,
                true,
                false,
                false);

            if (despawnHandler.TargetAndDespawn(NPC.whoAmI))
            {
                UpdateMoonlightOverlay(false, 0f);
                int crystalType = ModContent.NPCType<PrimordialCrystal>();

                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    if (!Main.npc[i].active || Main.npc[i].type != crystalType)
                    {
                        continue;
                    }

                    if (!Main.dedServ)
                    {
                        for (int j = 0; j < 28; j++)
                        {
                            Vector2 burstVel = Main.rand.NextVector2Circular(12f, 12f);
                            Dust bodyDust = Dust.NewDustPerfect(Main.npc[i].Center, DustID.IceTorch, burstVel, 45, default, Main.rand.NextFloat(1.0f, 1.55f));
                            bodyDust.noGravity = true;
                            Dust sparkDust = Dust.NewDustPerfect(Main.npc[i].Center, DustID.Electric, burstVel * 1.35f, 20, default, Main.rand.NextFloat(0.6f, 0.95f));
                            sparkDust.noGravity = true;
                        }
                    }

                    Main.npc[i].active = false;
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                    }
                }

                return;
            }

            if (State != SeathState.Requiem)
            {
                UpdateMoonlightOverlay(false, 0f);
            }

            Player target = Main.player[NPC.target];
            if (!target.active || target.dead)
            {
                return;
            }

            // Track whether the target is camping inside a 10-tile radius for 6 seconds to weight Curse Sigil.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (campAnchorPos == Vector2.Zero || Vector2.DistanceSquared(target.Center, campAnchorPos) > CampingRadiusPixels * CampingRadiusPixels)
                {
                    campAnchorPos = target.Center;
                    campTicks = 0;
                }
                else
                {
                    campTicks++;
                }
            }

            int primordialCrystalType = ModContent.NPCType<PrimordialCrystal>();
            bool anyCrystalStanding = NPC.AnyNPCs(primordialCrystalType);
            NPC.dontTakeDamage = anyCrystalStanding;

            // Poise contract: the head owns the bar; body segments feed it at SegmentPoiseShare. The attack flags stay as
            // they were (other systems read them), but Seath takes no knockback anyway, so his "hyper-armor" is softened:
            // committed hits still build full poise (CommittedPoiseFactor 1). Only Moonlight Requiem keeps true
            // hyper-armor until its exhausted droop. Crystal immunity (dontTakeDamage) still blocks everything.
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.AttackTelegraphing = false;
            globalNPC.AttackCommitted = true;

            bool inBreathCharge = State == SeathState.Breath && stateTimer < ActiveBreathTellTicks;
            bool inPrismCharge = State == SeathState.PrismBeam && stateTimer < PrismBeamAimLockTick;
            bool inRequiemExhausted = State == SeathState.Requiem && subPhase == RequiemPhaseExhausted;
            globalNPC.CommittedPoiseFactor = State == SeathState.Requiem ? 0f : CommittedPoiseFactor;

            if ((inBreathCharge || inPrismCharge) && !anyCrystalStanding)
            {
                globalNPC.AttackTelegraphing = true;
                globalNPC.AttackCommitted = false;
            }
            else if (inRequiemExhausted && !anyCrystalStanding)
            {
                globalNPC.AttackCommitted = false;
            }

            // Mirror unblockable state on GlobalNPC for both telegraph and active dive phases of Ram Dive.
            AttackDefenseTraits activeDefenseTraits = AttackDefenseTraits.None;
            if (IsUnblockableRamDive)
            {
                activeDefenseTraits = AttackDefenseTraits.BypassesActiveShield;
            }

            globalNPC.SetActiveAttackDefenseTraits(NPC, activeDefenseTraits);

            // Stagger: the wings give out, he drops out of the sky, crashes into the ground and lies limp for
            // LimpTicks (the body slumps onto the floor behind him via TryApplyStaggerSlump), then lifts off again.
            if (globalNPC.StaggerTimer > 0)
            {
                TickStaggerCrash(globalNPC);
                wasStaggered = true;
                return;
            }
            if (wasStaggered)
            {
                wasStaggered = false;
                staggerFallTicks = 0;
                staggerLimpTicks = 0;
                staggerLanded = false;
                if (!Main.dedServ)
                {
                    // Lift-off: a heavy wingbeat blasts frost off the ground.
                    SoundEngine.PlaySound(SoundID.Item32 with { Volume = 0.9f, Pitch = -0.4f }, NPC.Center);
                    for (int i = 0; i < 36; i++)
                    {
                        Vector2 velocity = new Vector2(Main.rand.NextFloat(-7f, 7f), Main.rand.NextFloat(-2.5f, 0.5f));
                        int dustType = i % 3 == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust gust = Dust.NewDustPerfect(NPC.Center + new Vector2(Main.rand.NextFloat(-40f, 40f), 10f), dustType, velocity, 40, default, Main.rand.NextFloat(1.1f, 1.6f));
                        gust.noGravity = true;
                    }
                }
            }

            // Update health phase and spawn crystal gates on the server only.
            // Each gate has its own flag; if two gates are due at once, the later gate waits until the standing crystal breaks.
            if (Main.netMode != NetmodeID.MultiplayerClient && NPC.active)
            {
                byte computedPhase = 1;
                if (NPC.life <= NPC.lifeMax / 6)
                {
                    computedPhase = 4;
                }
                else if (NPC.life <= NPC.lifeMax / 3)
                {
                    computedPhase = 3;
                }
                else if (NPC.life <= (2 * NPC.lifeMax) / 3)
                {
                    computedPhase = 2;
                }

                if (computedPhase > healthPhase)
                {
                    healthPhase = computedPhase;
                    attackBag.Clear();
                    NPC.netUpdate = true;
                }

                // Queue Moonlight Requiem as the very next attack the moment the final three crystals are broken.
                if (finalCrystalsSpawned && !anyCrystalStanding && !requiemDone && State == SeathState.Recovery && NextAttack != SeathState.Requiem)
                {
                    NextAttack = SeathState.Requiem;
                    NPC.netUpdate = true;
                }

                bool hasLineOfSight = Collision.CanHit(NPC.Center, 1, 1, target.Center, 1, 1)
                    || Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);

                // At 50% HP in open arena air, summon 2 Ice Skeletons on opposite sides of the player (~30 tiles apart,
                // 15 tiles left and 15 tiles right), with one randomly granted +50% movement speed.
                if (!halfHealthSkeletonsSpawned && NPC.life <= NPC.lifeMax / 2 && hasLineOfSight)
                {
                    int skeletonType = ModContent.NPCType<Enemies.SuperHardMode.IceSkeleton>();
                    int fastSkeletonSlot = Main.rand.Next(2);
                    const float SideOffsetPixels = 15f * 16f; // 15 tiles each side => 30 tiles apart

                    for (int i = 0; i < 2; i++)
                    {
                        float spreadSide = i == 0 ? -1f : 1f;
                        Vector2 spawnPos = target.Center + new Vector2(spreadSide * 64f, -32f);
                        bool placed = false;

                        // Try 15 tiles out first and step inward toward the player if a side wall occupies that column.
                        for (float offsetDist = SideOffsetPixels; offsetDist >= 64f && !placed; offsetDist -= 16f)
                        {
                            float candidateX = target.Center.X + spreadSide * offsetDist;
                            int tileX = (int)(candidateX / 16f);
                            if (tileX < 6 || tileX >= Main.maxTilesX - 6)
                            {
                                continue;
                            }

                            int startTileY = Math.Clamp((int)((target.Center.Y - 128f) / 16f), 6, Main.maxTilesY - 10);
                            int endTileY = Math.Clamp((int)((target.Center.Y + 320f) / 16f), 6, Main.maxTilesY - 8);

                            for (int tileY = startTileY; tileY <= endTileY; tileY++)
                            {
                                Tile floorTile = Framing.GetTileSafely(tileX, tileY);
                                bool isFloor = floorTile.HasUnactuatedTile && Main.tileSolid[floorTile.TileType];
                                if (!isFloor)
                                {
                                    continue;
                                }

                                Vector2 standTopLeft = new Vector2(candidateX - 14f, tileY * 16f - 52f);
                                if (!Collision.SolidCollision(standTopLeft, 28, 48))
                                {
                                    spawnPos = new Vector2(candidateX, tileY * 16f - 28f);
                                    placed = true;
                                    break;
                                }
                            }

                            if (!placed)
                            {
                                Vector2 airTopLeft = new Vector2(candidateX - 14f, target.Center.Y - 48f);
                                if (!Collision.SolidCollision(airTopLeft, 28, 48))
                                {
                                    spawnPos = new Vector2(candidateX, target.Center.Y - 24f);
                                    placed = true;
                                }
                            }
                        }

                        int skeletonIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)spawnPos.X, (int)spawnPos.Y, skeletonType);

                        if (skeletonIndex >= 0 && skeletonIndex < Main.maxNPCs)
                        {
                            NPC spawnedNPC = Main.npc[skeletonIndex];
                            spawnedNPC.Center = spawnPos;
                            spawnedNPC.velocity = new Vector2(0f, -2.5f);

                            if (i == fastSkeletonSlot && spawnedNPC.ModNPC is Enemies.SuperHardMode.IceSkeleton iceSkeleton)
                            {
                                iceSkeleton.MoveSpeedMultiplier = 1.5f;
                            }

                            spawnedNPC.netUpdate = true;
                        }
                    }

                    halfHealthSkeletonsSpawned = true;
                    attackBag.Clear();
                    NPC.netUpdate = true;
                }

                if (!anyCrystalStanding && hasLineOfSight)
                {
                    if (!firstCrystalSpawned && NPC.life <= (2 * NPC.lifeMax) / 3)
                    {
                        int crystalIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y, primordialCrystalType, 0, NPC.whoAmI);
                        Main.npc[crystalIndex].velocity = Main.rand.NextVector2CircularEdge(CrystalFlingSpeed, CrystalFlingSpeed);
                        Main.npc[crystalIndex].netUpdate = true;

                        firstCrystalSpawned = true;
                        prismThreadTimer = PrismThreadIntervalTicks - PrismThreadFirstDelayTicks;
                        NPC.netUpdate = true;
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.SeathTheScalelessHead.Crystal"), Color.Cyan);
                    }
                    else if (!secondCrystalSpawned && NPC.life <= NPC.lifeMax / 3)
                    {
                        int crystalIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y, primordialCrystalType, 0, NPC.whoAmI);
                        Main.npc[crystalIndex].velocity = Main.rand.NextVector2CircularEdge(CrystalFlingSpeed, CrystalFlingSpeed);
                        Main.npc[crystalIndex].netUpdate = true;

                        secondCrystalSpawned = true;
                        prismThreadTimer = PrismThreadIntervalTicks - PrismThreadFirstDelayTicks;
                        NPC.netUpdate = true;
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.SeathTheScalelessHead.Crystal"), Color.Cyan);
                    }
                    else if (!finalCrystalsSpawned && NPC.life <= NPC.lifeMax / 6)
                    {
                        // Fling the 3 final crystals at evenly spaced 120-degree headings with high launch speed so they spread across the arena.
                        float baseAngle = Main.rand.NextFloat(MathHelper.TwoPi);
                        float triadStep = MathHelper.TwoPi / 3f;

                        for (int i = 0; i < 3; i++)
                        {
                            float flingAngle = baseAngle + i * triadStep + Main.rand.NextFloat(-0.18f, 0.18f);
                            int crystalIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y, primordialCrystalType, 0, NPC.whoAmI);
                            Main.npc[crystalIndex].velocity = flingAngle.ToRotationVector2() * FinalCrystalFlingSpeed;
                            Main.npc[crystalIndex].netUpdate = true;
                        }

                        finalCrystalsSpawned = true;
                        prismThreadTimer = PrismThreadIntervalTicks - PrismThreadFirstDelayTicks;
                        attackBag.Clear();
                        NPC.netUpdate = true;
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.SeathTheScalelessHead.FinalCrystal"), Color.Cyan);
                    }
                }

                // Overlapping horizontal ice shards: independent cooldown (12s above 50% HP, 24s under 50% HP) across
                // varied sizes (variants 0..3) and staggered timings, paused during Intro, Requiem, and stagger.
                if (State != SeathState.Intro && State != SeathState.Requiem)
                {
                    horizontalShardTimer++;
                    int activeHorizontalCooldown = HorizontalShardCooldownTicks;
                    if (NPC.life <= NPC.lifeMax / 2)
                    {
                        activeHorizontalCooldown = HorizontalShardLowHealthCooldownTicks;
                    }

                    if (horizontalShardTimer >= activeHorizontalCooldown)
                    {
                        horizontalShardTimer = 0;
                        int icicleType = ModContent.ProjectileType<SeathCrossfireIcicle>();
                        float[] bandOffsetsY = new float[] { -195f, -65f, 65f, 195f };

                        for (int playerIndex = 0; playerIndex < Main.maxPlayers; playerIndex++)
                        {
                            Player volleyTarget = Main.player[playerIndex];
                            if (!volleyTarget.active || volleyTarget.dead)
                            {
                                continue;
                            }

                            if (Vector2.Distance(volleyTarget.Center, NPC.Center) > 2200f)
                            {
                                continue;
                            }

                            // Skip co-op players standing close to the primary target so they share one clean cross-volley.
                            if (playerIndex != NPC.target && Vector2.Distance(volleyTarget.Center, target.Center) < 400f)
                            {
                                continue;
                            }

                            for (int slot = 0; slot < 4; slot++)
                            {
                                float leftY = volleyTarget.Center.Y + bandOffsetsY[slot] + Main.rand.NextFloat(-36f, 36f);
                                float leftX = volleyTarget.Center.X - Main.rand.NextFloat(680f, 840f);
                                int leftTell = 30 + slot * 9 + Main.rand.Next(-6, 7);
                                int leftVariant = (slot + Main.rand.Next(4)) % 4;

                                Projectile.NewProjectile(
                                    NPC.GetSource_FromThis(),
                                    new Vector2(leftX, leftY),
                                    Vector2.Zero,
                                    icicleType,
                                    IceStormDamage,
                                    3f,
                                    Main.myPlayer,
                                    1f,
                                    leftTell,
                                    leftVariant);

                                float rightY = volleyTarget.Center.Y + bandOffsetsY[3 - slot] + Main.rand.NextFloat(-36f, 36f);
                                float rightX = volleyTarget.Center.X + Main.rand.NextFloat(680f, 840f);
                                int rightTell = 34 + slot * 9 + Main.rand.Next(-6, 7);
                                int rightVariant = (slot + 2 + Main.rand.Next(4)) % 4;

                                Projectile.NewProjectile(
                                    NPC.GetSource_FromThis(),
                                    new Vector2(rightX, rightY),
                                    Vector2.Zero,
                                    icicleType,
                                    IceStormDamage,
                                    3f,
                                    Main.myPlayer,
                                    -1f,
                                    rightTell,
                                    rightVariant);
                            }
                        }
                    }
                }

                // Prism Threads: independent 6s timer active for ALL crystal phases (1st, 2nd, and final 3 crystals).
                // Single crystal fires a wall-bounce beam aimed toward the player; 2-3 crystals link up, bend into a wall, and bounce once more.
                if (anyCrystalStanding)
                {
                    Span<int> settledCrystals = stackalloc int[4];
                    int settledCount = 0;

                    for (int i = 0; i < Main.maxNPCs && settledCount < settledCrystals.Length; i++)
                    {
                        NPC crystal = Main.npc[i];
                        if (!crystal.active || crystal.type != primordialCrystalType)
                        {
                            continue;
                        }

                        if (crystal.velocity.LengthSquared() < 1f)
                        {
                            settledCrystals[settledCount] = i;
                            settledCount++;
                        }
                    }

                    if (settledCount >= 1)
                    {
                        prismThreadTimer++;

                        if (prismThreadTimer >= PrismThreadIntervalTicks)
                        {
                            prismThreadTimer = 0;
                            int beamType = ModContent.ProjectileType<SeathPrismBeam>();

                            if (settledCount == 1)
                            {
                                // Single-crystal gate (1st/2nd phase, or last surviving final crystal): ai[2] = -1 signals wall-bounce aimed at player.
                                Projectile.NewProjectile(
                                    NPC.GetSource_FromThis(),
                                    Main.npc[settledCrystals[0]].Center,
                                    Vector2.UnitX,
                                    beamType,
                                    IceStormDamage,
                                    2f,
                                    Main.myPlayer,
                                    settledCrystals[0],
                                    SeathPrismBeam.ModePrismThread,
                                    -1f);
                            }
                            else if (settledCount == 2)
                            {
                                Projectile.NewProjectile(
                                    NPC.GetSource_FromThis(),
                                    Main.npc[settledCrystals[0]].Center,
                                    Vector2.UnitX,
                                    beamType,
                                    IceStormDamage,
                                    2f,
                                    Main.myPlayer,
                                    settledCrystals[0],
                                    SeathPrismBeam.ModePrismThread,
                                    settledCrystals[1]);
                            }
                            else
                            {
                                // Cyclic triad (0->1, 1->2, 2->0) so each crystal refracts one beam into a wall and bounces again.
                                // First beam aims its wall bounce toward the player (velocity.X > 0); the others frame the flanks optically.
                                for (int i = 0; i < settledCount; i++)
                                {
                                    int nextCrystal = settledCrystals[(i + 1) % settledCount];
                                    Vector2 aimModeFlag = i == 0 ? Vector2.UnitX : new Vector2(-1f, 0f);

                                    Projectile.NewProjectile(
                                        NPC.GetSource_FromThis(),
                                        Main.npc[settledCrystals[i]].Center,
                                        aimModeFlag,
                                        beamType,
                                        IceStormDamage,
                                        2f,
                                        Main.myPlayer,
                                        settledCrystals[i],
                                        SeathPrismBeam.ModePrismThread,
                                        nextCrystal);
                                }
                            }

                            NPC.netUpdate = true;
                        }
                    }
                }
                else
                {
                    prismThreadTimer = PrismThreadIntervalTicks - PrismThreadFirstDelayTicks;
                }
            }

            // Play summon cue and frost burst once on all clients when the 50% HP Ice Skeletons appear.
            if (halfHealthSkeletonsSpawned && !sawHalfHealthSkeletonsSpawned)
            {
                sawHalfHealthSkeletonsSpawned = true;

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.25f }, NPC.Center);

                    for (int i = 0; i < 20; i++)
                    {
                        Vector2 dir = Main.rand.NextVector2Unit();
                        int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust body = Dust.NewDustPerfect(NPC.Center, bodyType, dir * Main.rand.NextFloat(2.5f, 7f), 35, default, Main.rand.NextFloat(0.95f, 1.45f));
                        body.noGravity = true;
                    }

                    for (int i = 0; i < 10; i++)
                    {
                        Vector2 dir = Main.rand.NextVector2Unit();
                        Dust spark = Dust.NewDustPerfect(NPC.Center, DustID.AncientLight, dir * Main.rand.NextFloat(5.5f, 9.5f), 15, new Color(220, 250, 255), Main.rand.NextFloat(0.55f, 0.9f));
                        spark.noGravity = true;
                    }

                    // Frost materialization burst at each flanking Ice Skeleton that just appeared around the player.
                    int skeletonType = ModContent.NPCType<Enemies.SuperHardMode.IceSkeleton>();
                    for (int npcIndex = 0; npcIndex < Main.maxNPCs; npcIndex++)
                    {
                        NPC skeleton = Main.npc[npcIndex];
                        if (!skeleton.active || skeleton.type != skeletonType || Vector2.Distance(skeleton.Center, target.Center) > 900f)
                        {
                            continue;
                        }

                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.65f, Pitch = 0.25f }, skeleton.Center);

                        for (int i = 0; i < 18; i++)
                        {
                            Vector2 dir = Main.rand.NextVector2Unit();
                            int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                            Dust body = Dust.NewDustPerfect(skeleton.Center, bodyType, dir * Main.rand.NextFloat(2f, 6.5f), 30, default, Main.rand.NextFloat(0.95f, 1.4f));
                            body.noGravity = true;
                        }

                        for (int i = 0; i < 8; i++)
                        {
                            Vector2 dir = Main.rand.NextVector2Unit();
                            Dust spark = Dust.NewDustPerfect(skeleton.Center, DustID.AncientLight, dir * Main.rand.NextFloat(4.5f, 8.5f), 15, new Color(220, 250, 255), Main.rand.NextFloat(0.55f, 0.9f));
                            spark.noGravity = true;
                        }
                    }
                }
            }

            stateJustChanged = false;

            switch (State)
            {
                case SeathState.Intro:
                    RunIntro(target, anyCrystalStanding);
                    break;
                case SeathState.Recovery:
                    RunRecovery(target);
                    break;
                case SeathState.Breath:
                    RunBreath(target);
                    break;
                case SeathState.SawStrafe:
                    RunSawStrafe(target);
                    break;
                case SeathState.Hail:
                    RunHail(target);
                    break;
                case SeathState.Crossfire:
                    RunCrossfire(target);
                    break;
                case SeathState.RamDive:
                    RunRamDive(target);
                    break;
                case SeathState.TailCrescent:
                    RunTailCrescent(target);
                    break;
                case SeathState.PrismBeam:
                    RunPrismBeam(target);
                    break;
                case SeathState.CrystalNova:
                    RunCrystalNova(target);
                    break;
                case SeathState.CurseSigil:
                    RunCurseSigil(target);
                    break;
                case SeathState.Requiem:
                    RunRequiem(target);
                    break;
            }

            if (!stateJustChanged)
            {
                stateTimer++;
            }

            // Subtle ambient crystal sparkles around the head.
            if (!Main.dedServ && Main.rand.NextBool(2))
            {
                // dust-lint: ok — deliberate quiet ambient motes outside of attacks
                Dust ambient = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.BlueFairy, NPC.velocity.X * 0.25f, NPC.velocity.Y * 0.25f, 100, default, 1f);
                ambient.noGravity = true;
            }
        }

        private void RunIntro(Player target, bool anyCrystalStanding)
        {
            if (stateTimer == 0)
            {
                orbitAngle = (NPC.Center - target.Center).ToRotation();
                moveSign = NPC.Center.X < target.Center.X ? (sbyte)1 : (sbyte)-1;

                if (!Main.dedServ)
                {
                    Vector2 mouth = GetMouthPosition();
                    SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.85f, Pitch = -0.15f }, NPC.Center);
                    SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/breath1") with { Volume = 0.7f }, NPC.Center);
                    UsefulFunctions.ScreenShake(NPC.Center, 3.5f, 12, 700f);

                    // 48-dust three-layer intro roar burst from Seath's jaws.
                    for (int i = 0; i < 24; i++)
                    {
                        Vector2 bodyVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 7.5f);
                        int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust roarBody = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(16f, 16f), bodyType, bodyVel, 35, default, Main.rand.NextFloat(0.95f, 1.5f));
                        roarBody.noGravity = true;
                    }

                    for (int i = 0; i < 14; i++)
                    {
                        Vector2 sparkVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(6f, 11f);
                        Dust roarSpark = Dust.NewDustPerfect(mouth, DustID.AncientLight, sparkVel, 15, new Color(220, 250, 255), Main.rand.NextFloat(0.55f, 0.95f));
                        roarSpark.noGravity = true;
                    }

                    for (int i = 0; i < 10; i++)
                    {
                        Vector2 hazeVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(1.0f, 3.0f);
                        Dust roarHaze = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(14f, 14f), DustID.Cloud, hazeVel, 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                        roarHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        roarHaze.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    DrawNextAttack(anyCrystalStanding);
                    NPC.netUpdate = true;
                }
            }

            // Circle high above the player for 2 full seconds without firing any attacks.
            orbitAngle += moveSign * 0.025f;
            Vector2 introPoint = target.Center + new Vector2(MathF.Cos(orbitAngle) * 440f, MathF.Sin(orbitAngle) * 160f - 240f);
            SteerTowardPoint(introPoint, 11f, 14f, 6f);

            if (!Main.dedServ && stateTimer < 45)
            {
                Vector2 mouth = GetMouthPosition();
                Dust shimmer = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(18f, 18f), DustID.IceTorch, Main.rand.NextVector2Circular(2.5f, 2.5f), 45, default, Main.rand.NextFloat(0.9f, 1.35f));
                shimmer.noGravity = true;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= IntroDurationTicks)
            {
                StartAttack(NextAttack, target);
            }
        }

        private void RunRecovery(Player target)
        {
            orbitAngle += moveSign * 0.022f;
            Vector2 orbitPoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * RecoveryOrbitRadiusX,
                MathF.Sin(orbitAngle) * RecoveryOrbitRadiusY + RecoveryOrbitOffsetY);

            SteerTowardPoint(orbitPoint, RecoveryOrbitSpeed, 18f, 4.5f);

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= recoveryLength)
            {
                if (NextAttack == SeathState.TailCrescent && !IsPlayerInTailWhipArc(target, out _, out _))
                {
                    bool anyCrystalStanding = NPC.AnyNPCs(ModContent.NPCType<PrimordialCrystal>());
                    DrawNextAttack(anyCrystalStanding);
                }

                StartAttack(NextAttack, target);
            }
        }

        private void RunBreath(Player target)
        {
            int tellTicks = ActiveBreathTellTicks;
            int activeEndTicks = tellTicks + BreathActiveTicks;
            int totalTicks = activeEndTicks + BreathWindDownTicks;

            // Sweep along a broad flanking ellipse around the player so the body flows naturally without small-circle coiling.
            orbitAngle += moveSign * 0.016f;
            Vector2 breathGlidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * 380f,
                MathF.Sin(orbitAngle) * 160f - 130f);
            SteerTowardPoint(breathGlidePoint, 8.0f, 20f, 4.5f);

            Vector2 mouthPosition = GetMouthPosition();
            Vector2 toPlayer = target.Center - mouthPosition;
            float currentAngle = lockedAim.ToRotation();
            float targetAngle = currentAngle;

            if (toPlayer.LengthSquared() > 1f)
            {
                targetAngle = toPlayer.ToRotation();
            }

            if (stateTimer < tellTicks)
            {
                // Rear head toward the player during the tell while frost dust converges on the jaw.
                float nextAngle = RotateAngleToward(currentAngle, targetAngle, 0.07f);
                lockedAim = nextAngle.ToRotationVector2();
                NPC.rotation = nextAngle + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (!Main.dedServ)
                {
                    float progress = (stateTimer + 1) / (float)tellTicks;
                    Lighting.AddLight(mouthPosition, 0.25f * progress, 0.65f * progress, 1.15f * progress);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.7f, Pitch = -0.35f }, mouthPosition);
                    }
                    else if (stateTimer == tellTicks - 10)
                    {
                        SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/breath1") with { Volume = 0.8f }, mouthPosition);
                    }

                    int bodyCount = 1 + (int)(progress * 3f);
                    for (int i = 0; i < bodyCount; i++)
                    {
                        Vector2 suctionOffset = Main.rand.NextVector2CircularEdge(56f * (1.25f - progress * 0.6f), 56f * (1.25f - progress * 0.6f));
                        int dustType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust gather = Dust.NewDustPerfect(mouthPosition + suctionOffset, dustType, -suctionOffset * 0.13f, 40, default, Main.rand.NextFloat(0.9f, 1.35f));
                        gather.noGravity = true;
                    }

                    Dust glint = Dust.NewDustPerfect(mouthPosition + Main.rand.NextVector2Circular(12f, 12f), DustID.AncientLight, Vector2.Zero, 15, new Color(210, 248, 255), Main.rand.NextFloat(0.6f, 0.95f));
                    glint.noGravity = true;
                }

                return;
            }

            if (stateTimer == tellTicks)
            {
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 16; i++)
                    {
                        Vector2 burstVel = lockedAim.RotatedByRandom(0.45f) * Main.rand.NextFloat(4f, 9f);
                        int burstType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust snap = Dust.NewDustPerfect(mouthPosition, burstType, burstVel, 20, default, Main.rand.NextFloat(0.75f, 1.3f));
                        snap.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectile(
                        NPC.GetSource_FromThis(),
                        mouthPosition,
                        Vector2.Zero,
                        ModContent.ProjectileType<SeathCrystalBreath>(),
                        BreathDamage,
                        1.2f,
                        Main.myPlayer,
                        NPC.whoAmI,
                        lockedAim.ToRotation());
                    NPC.netUpdate = true;
                }
            }

            if (stateTimer < activeEndTicks)
            {
                // Sweep smoothly toward the player at a capped 1.2 degrees/tick so a sideways dash can outrun it.
                float sweptAngle = RotateAngleToward(currentAngle, targetAngle, BreathMaxTurnRadiansPerTick);
                lockedAim = sweptAngle.ToRotationVector2();
                NPC.rotation = sweptAngle + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer % 15 == 0)
                {
                    NPC.netUpdate = true;
                }

                return;
            }

            // Final 15 ticks: breath ends and heavy cold mist sinks off the head before recovery.
            if (!Main.dedServ)
            {
                for (int i = 0; i < 2; i++)
                {
                    Dust sink = Dust.NewDustPerfect(
                        mouthPosition + Main.rand.NextVector2Circular(20f, 12f),
                        i == 0 ? DustID.Frost : DustID.Cloud,
                        new Vector2(Main.rand.NextFloat(-0.7f, 0.7f), Main.rand.NextFloat(1.4f, 3f)),
                        i == 0 ? 55 : 150,
                        i == 0 ? default : new Color(175, 228, 255),
                        Main.rand.NextFloat(0.6f, 0.85f));
                    if (i == 1)
                    {
                        sink.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                    }
                    sink.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= totalTicks)
            {
                breathHalfTell = false;
                EnterRecovery(BreathRecoveryTicks);
            }
        }

        private void RunSawStrafe(Player target)
        {
            if (subPhase == SawPhaseApproach)
            {
                Vector2 entryPoint = new Vector2(target.Center.X - moveSign * SawLineupOffsetX, target.Center.Y + SawLineupOffsetY);
                SteerTowardPoint(entryPoint, SawApproachSpeed, 10f, 8f);

                bool reachedLineup = Vector2.Distance(NPC.Center, entryPoint) <= 130f;
                if (Main.netMode != NetmodeID.MultiplayerClient && (reachedLineup || stateTimer >= SawApproachMaxTicks))
                {
                    // Re-lock sweep direction toward the player so Seath always flies directly overhead during the saw pass.
                    moveSign = NPC.Center.X <= target.Center.X ? (sbyte)1 : (sbyte)-1;
                    subPhase = SawPhaseTell;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            Span<int> segmentIndices = stackalloc int[12];
            int segmentCount = CollectBodySegments(segmentIndices);

            if (subPhase == SawPhaseTell)
            {
                // Level out horizontally 320px above the player while a shimmer ripples tail-to-head across the body.
                float verticalCorrection = MathHelper.Clamp((target.Center.Y + SawLineupOffsetY - NPC.Center.Y) * 0.08f, -3f, 3f);
                Vector2 tellVelocity = new Vector2(moveSign * SawTellCruiseSpeed, verticalCorrection);
                NPC.velocity = Vector2.Lerp(NPC.velocity, tellVelocity, 0.18f);
                NPC.rotation = NPC.velocity.ToRotation() + MathHelper.PiOver2;
                NPC.spriteDirection = moveSign < 0 ? 1 : -1;

                if (!Main.dedServ)
                {
                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.65f, Pitch = 0.2f }, NPC.Center);
                    }

                    if (segmentCount > 0)
                    {
                        // Ripple shimmer across 3 adjacent segments so the tail-to-head tell has a visible wake.
                        int activeWaveStep = Math.Min(segmentCount - 1, (stateTimer * segmentCount) / SawTellTicks);

                        for (int trailOffset = 0; trailOffset < 3; trailOffset++)
                        {
                            int waveStep = activeWaveStep - trailOffset;
                            if (waveStep < 0)
                            {
                                break;
                            }

                            int shimmerSegment = segmentIndices[segmentCount - 1 - waveStep];
                            Vector2 shimmerCenter = Main.npc[shimmerSegment].Center + new Vector2(0f, 20f);
                            int moteCount = trailOffset == 0 ? 3 : 2;

                            if (trailOffset == 0)
                            {
                                Lighting.AddLight(shimmerCenter, 0.25f, 0.65f, 1.05f);
                            }

                            for (int i = 0; i < moteCount; i++)
                            {
                                int shimmerType = DustID.IceTorch;
                                if (trailOffset == 0 && i == 0)
                                {
                                    shimmerType = DustID.AncientLight;
                                }
                                else if (trailOffset > 0 && i == 1)
                                {
                                    shimmerType = DustID.Frost;
                                }

                                Dust shimmer = Dust.NewDustPerfect(
                                    shimmerCenter + Main.rand.NextVector2Circular(18f, 14f),
                                    shimmerType,
                                    new Vector2(0f, Main.rand.NextFloat(0.5f, 2.2f)),
                                    25,
                                    default,
                                    Main.rand.NextFloat(0.75f, 1.3f));
                                shimmer.noGravity = true;
                            }
                        }
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= SawTellTicks)
                {
                    subPhase = SawPhasePass;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            // SubPhasePass: wide high-speed flyover directly across the player, dropping 14 well-spaced saws (~128px apart).
            if (stateTimer == 0 && !Main.dedServ)
            {
                Vector2 mouth = GetMouthPosition();
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.55f, Pitch = 0.25f }, mouth);

                for (int i = 0; i < 16; i++)
                {
                    int snapType = DustID.IceTorch;
                    int snapAlpha = 25;

                    if (i % 3 == 0)
                    {
                        snapType = DustID.AncientLight;
                        snapAlpha = 15;
                    }
                    else if (i % 3 == 1)
                    {
                        snapType = DustID.Frost;
                        snapAlpha = 35;
                    }

                    Vector2 snapVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(3f, 8f);
                    Dust snap = Dust.NewDustPerfect(mouth, snapType, snapVel, snapAlpha, default, Main.rand.NextFloat(0.75f, 1.3f));
                    snap.noGravity = true;
                }
            }
            float passCorrectionY = MathHelper.Clamp((target.Center.Y + SawLineupOffsetY - NPC.Center.Y) * 0.05f, -2.5f, 2.5f);
            Vector2 passVelocity = new Vector2(moveSign * SawPassSpeed, passCorrectionY);
            NPC.velocity = Vector2.Lerp(NPC.velocity, passVelocity, 0.25f);
            NPC.rotation = NPC.velocity.ToRotation() + MathHelper.PiOver2;
            NPC.spriteDirection = moveSign < 0 ? 1 : -1;

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer % SawDropIntervalTicks == 0)
            {
                int shotIndex = stateTimer / SawDropIntervalTicks;
                if (shotIndex >= 0 && shotIndex < SawCount)
                {
                    // Anchor saws to Seath's front chest segment so forward flight spaces them cleanly (~128px apart) instead of bunching down the spine.
                    int ownerSegmentIndex = NPC.whoAmI;
                    if (segmentCount > 1)
                    {
                        ownerSegmentIndex = segmentIndices[1];
                    }
                    else if (segmentCount > 0)
                    {
                        ownerSegmentIndex = segmentIndices[0];
                    }

                    Vector2 spawnPos = Main.npc[ownerSegmentIndex].Center + new Vector2(0f, 26f);
                    Projectile.NewProjectile(
                        NPC.GetSource_FromThis(),
                        spawnPos,
                        Vector2.Zero,
                        ModContent.ProjectileType<SeathCrystalSaw>(),
                        SmallShardDamage,
                        2.5f,
                        Main.myPlayer,
                        ownerSegmentIndex,
                        SeathCrystalSaw.DefaultManifestTicks);
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= SawPassTicks)
            {
                EnterRecovery(SawRecoveryTicks);
            }
        }

        private void RunHail(Player target)
        {
            orbitAngle += moveSign * GlideOrbitAngularSpeed;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * GlideOrbitRadiusX,
                MathF.Sin(orbitAngle) * GlideOrbitRadiusY + GlideOrbitOffsetY);
            SteerTowardPoint(glidePoint, GlideOrbitSpeed, 18f, 5.5f);

            if (stateTimer == 0)
            {
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.65f, Pitch = 0.1f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.55f, Pitch = -0.7f }, NPC.Center);
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    int hailType = ModContent.ProjectileType<SeathCrystalHail>();
                    float centerSlot = (HailShardCount - 1) * 0.5f;

                    for (int slot = 0; slot < HailShardCount; slot++)
                    {
                        float offsetX = (slot - centerSlot) * HailShardSpacingX;
                        Vector2 spawnPos = new Vector2(target.Center.X + offsetX, target.Center.Y - HailSpawnHeightAbove);
                        int order = moveSign > 0 ? slot : (HailShardCount - 1 - slot);
                        int dropDelay = HailTellTicks + order * HailDropIntervalTicks;

                        Projectile.NewProjectile(
                            NPC.GetSource_FromThis(),
                            spawnPos,
                            Vector2.Zero,
                            hailType,
                            LargeShardDamage,
                            0f,
                            Main.myPlayer,
                            dropDelay,
                            0f);
                    }
                }
            }

            if (!Main.dedServ && stateTimer < HailTellTicks)
            {
                Vector2 mouth = GetMouthPosition();
                Lighting.AddLight(mouth, 0.25f, 0.6f, 1.0f);

                for (int i = 0; i < 2; i++)
                {
                    Dust castDust = Dust.NewDustPerfect(
                        mouth + Main.rand.NextVector2Circular(24f, 24f),
                        i == 0 ? DustID.IceTorch : DustID.AncientLight,
                        new Vector2(0f, -2.5f),
                        30,
                        default,
                        Main.rand.NextFloat(0.75f, 1.25f));
                    castDust.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= HailActiveTicks)
            {
                EnterRecovery(HailRecoveryTicks);
            }
        }

        private void RunCrossfire(Player target)
        {
            orbitAngle += moveSign * GlideOrbitAngularSpeed;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * GlideOrbitRadiusX,
                MathF.Sin(orbitAngle) * GlideOrbitRadiusY + GlideOrbitOffsetY);
            SteerTowardPoint(glidePoint, GlideOrbitSpeed, 18f, 5.5f);

            if (stateTimer == 0)
            {
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.7f, Pitch = -0.5f }, NPC.Center);
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    int icicleType = ModContent.ProjectileType<SeathCrossfireIcicle>();

                    // Primary target gets 5 evenly spaced rows (center, +/-96px, +/-192px) from both sides,
                    // leaving wide 80px safe lanes between every pair of rows.
                    for (int row = -2; row <= 2; row++)
                    {
                        float laneY = target.Center.Y + row * CrossfireRowSpacingY;
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(target.Center.X - CrossfireSpawnOffsetX, laneY), Vector2.Zero, icicleType, IceStormDamage, 3f, Main.myPlayer, 1f, CrossfireTellTicks);
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(target.Center.X + CrossfireSpawnOffsetX, laneY), Vector2.Zero, icicleType, IceStormDamage, 3f, Main.myPlayer, -1f, CrossfireTellTicks);
                    }

                    // Multiplayer: repeat the core 3 rows for any distant active players in the arena.
                    for (int i = 0; i < Main.maxPlayers; i++)
                    {
                        if (i == NPC.target)
                        {
                            continue;
                        }

                        Player otherPlayer = Main.player[i];
                        if (!otherPlayer.active || otherPlayer.dead)
                        {
                            continue;
                        }

                        float distanceToTarget = Vector2.Distance(otherPlayer.Center, target.Center);
                        float distanceToBoss = Vector2.Distance(otherPlayer.Center, NPC.Center);
                        if (distanceToTarget < 360f || distanceToBoss > 2200f)
                        {
                            continue;
                        }

                        for (int row = -1; row <= 1; row++)
                        {
                            float laneY = otherPlayer.Center.Y + row * CrossfireRowSpacingY;
                            Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(otherPlayer.Center.X - CrossfireSpawnOffsetX, laneY), Vector2.Zero, icicleType, IceStormDamage, 3f, Main.myPlayer, 1f, CrossfireTellTicks);
                            Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(otherPlayer.Center.X + CrossfireSpawnOffsetX, laneY), Vector2.Zero, icicleType, IceStormDamage, 3f, Main.myPlayer, -1f, CrossfireTellTicks);
                        }
                    }
                }
            }

            if (!Main.dedServ && stateTimer < CrossfireTellTicks)
            {
                Vector2 mouth = GetMouthPosition();
                Lighting.AddLight(mouth, 0.2f, 0.55f, 1.0f);

                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    Dust castDust = Dust.NewDustPerfect(
                        mouth + new Vector2(side * 20f, Main.rand.NextFloat(-12f, 12f)),
                        i == 0 ? DustID.Frost : DustID.IceTorch,
                        new Vector2(side * 2.8f, 0f),
                        35,
                        default,
                        Main.rand.NextFloat(0.85f, 1.3f));
                    castDust.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= CrossfireTotalTicks)
            {
                EnterRecovery(CrossfireRecoveryTicks);
            }
        }

        private void RunRamDive(Player target)
        {
            if (subPhase == RamPhaseTell)
            {
                // Glide smoothly back toward the pullback anchor (~600px away) instead of spinning in a tight circle.
                if (Vector2.Distance(NPC.Center, attackAnchor) > 100f)
                {
                    SteerTowardPoint(attackAnchor, 13f, 16f, 4f);
                }
                else
                {
                    NPC.velocity = Vector2.Lerp(NPC.velocity, -lockedAim * 3.5f, 0.12f);
                }

                if (stateTimer < RamAimLockTick)
                {
                    Vector2 toPlayer = target.Center - NPC.Center;
                    if (toPlayer.LengthSquared() > 1f)
                    {
                        float nextAngle = RotateAngleToward(lockedAim.ToRotation(), toPlayer.ToRotation(), 0.12f);
                        lockedAim = nextAngle.ToRotationVector2();
                    }
                }
                else if (stateTimer == RamAimLockTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    // Lock the dive vector and solve exact flight ticks so the dive overshoots 400px past the target.
                    Vector2 toTarget = target.Center - NPC.Center;
                    float distanceToTarget = MathHelper.Clamp(toTarget.Length(), 180f, 1100f);
                    lockedAim = toTarget.SafeNormalize(Vector2.UnitX);
                    diveDurationTicks = (short)MathF.Ceiling((distanceToTarget + RamOvershootDistance) / RamDiveSpeed);
                    NPC.netUpdate = true;
                }

                // Point Seath's head straight at the player (then along the locked vector) throughout the tell.
                NPC.rotation = lockedAim.ToRotation() + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (!Main.dedServ)
                {
                    Vector2 mouth = GetMouthPosition();
                    float progress = (stateTimer + 1) / (float)RamTellTicks;
                    Lighting.AddLight(mouth, 0.22f * progress, 0.68f * progress, 1.25f * progress);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.85f, Pitch = -0.25f }, NPC.Center);
                    }
                    else if (stateTimer == RamAimLockTick)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.7f, Pitch = 0.4f }, mouth);
                    }

                    // Frost streams backward off the head along -lockedAim so the dive heading reads without any aim line.
                    Vector2 sideways = new Vector2(-lockedAim.Y, lockedAim.X);
                    int streamCount = stateTimer >= RamAimLockTick ? 4 : 2;

                    for (int i = 0; i < streamCount; i++)
                    {
                        Vector2 spawnPos = mouth + sideways * Main.rand.NextFloat(-22f, 22f);
                        Vector2 streamVel = -lockedAim * Main.rand.NextFloat(4.5f, 9f) + sideways * Main.rand.NextFloat(-0.8f, 0.8f);
                        int dustType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust stream = Dust.NewDustPerfect(spawnPos, dustType, streamVel, 35, default, Main.rand.NextFloat(0.95f, 1.4f));
                        stream.noGravity = true;
                    }

                    Dust glint = Dust.NewDustPerfect(
                        mouth + Main.rand.NextVector2Circular(16f, 16f),
                        DustID.AncientLight,
                        -lockedAim * 3f,
                        10,
                        new Color(220, 250, 255),
                        Main.rand.NextFloat(0.6f, 0.95f));
                    glint.noGravity = true;
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RamTellTicks)
                {
                    subPhase = RamPhaseDive;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (subPhase == RamPhaseDive)
            {
                NPC.velocity = lockedAim * RamDiveSpeed;
                NPC.rotation = lockedAim.ToRotation() + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (!Main.dedServ)
                {
                    Vector2 mouth = GetMouthPosition();
                    Vector2 sideways = new Vector2(-lockedAim.Y, lockedAim.X);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.8f, Pitch = -0.35f }, NPC.Center);
                        UsefulFunctions.ScreenShake(NPC.Center, 4f, 10, 600f);

                        for (int i = 0; i < 18; i++)
                        {
                            Vector2 burstVel = (-lockedAim).RotatedByRandom(0.75f) * Main.rand.NextFloat(4f, 10f);
                            int burstType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                            Dust snap = Dust.NewDustPerfect(mouth, burstType, burstVel, 20, default, Main.rand.NextFloat(0.8f, 1.35f));
                            snap.noGravity = true;
                        }
                    }

                    Lighting.AddLight(mouth, 0.24f, 0.75f, 1.30f);

                    // Dash wake: 24 px/t across 4 interpolated body motes/t = 6px gap.
                    for (int i = 0; i < 4; i++)
                    {
                        float stepFraction = (i + Main.rand.NextFloat()) / 4f;
                        Vector2 wakePos = NPC.Center - NPC.velocity * stepFraction + sideways * Main.rand.NextFloat(-24f, 24f);
                        int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust wake = Dust.NewDustPerfect(wakePos, bodyType, -lockedAim * Main.rand.NextFloat(2f, 5f), 40, default, Main.rand.NextFloat(1.0f, 1.45f));
                        wake.noGravity = true;
                    }

                    Dust tipSpark = Dust.NewDustPerfect(
                        mouth + sideways * Main.rand.NextFloat(-14f, 14f),
                        DustID.AncientLight,
                        -lockedAim * 2.5f,
                        10,
                        new Color(220, 250, 255),
                        Main.rand.NextFloat(0.65f, 1.0f));
                    tipSpark.noGravity = true;

                    if (stateTimer % 2 == 0)
                    {
                        Dust haze = Dust.NewDustPerfect(
                            NPC.Center,
                            DustID.Cloud,
                            -lockedAim * 1.5f + sideways * Main.rand.NextFloat(-1.5f, 1.5f),
                            150,
                            new Color(175, 228, 255),
                            Main.rand.NextFloat(0.6f, 0.8f));
                        haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        haze.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= diveDurationTicks)
                {
                    bool canDoubleDive = NPC.life <= NPC.lifeMax / 2 && !ramSecondDiveDone;
                    if (canDoubleDive && Main.rand.NextFloat() < RamDoubleDiveChance)
                    {
                        // Under 50% HP, immediately bank into a synced back-to-back second Ram Dive while keeping the blue aura/hitbox live.
                        ramSecondDiveDone = true;
                        subPhase = RamPhaseTell;
                        stateTimer = 0;
                        stateJustChanged = true;

                        float pullbackSide = NPC.Center.X < target.Center.X ? -1f : 1f;
                        Vector2 awayFromPlayer = (NPC.Center - target.Center).SafeNormalize(new Vector2(pullbackSide, -0.25f));
                        attackAnchor = target.Center + awayFromPlayer * RamSecondPullbackDistance + new Vector2(0f, -110f);
                        lockedAim = (target.Center - NPC.Center).SafeNormalize(Vector2.UnitX);
                        NPC.netUpdate = true;
                        return;
                    }

                    float comboChance = healthPhase >= 3 ? RamScalelessBreathComboChance : RamBreathComboChance;

                    if (Main.rand.NextFloat() < comboChance)
                    {
                        // Short banking turn before chaining straight into half-telegraph Crystalline Breath.
                        subPhase = RamPhaseComboTurn;
                        stateTimer = 0;
                        stateJustChanged = true;
                        NPC.netUpdate = true;
                    }
                    else
                    {
                        EnterRecovery(RamRecoveryTicks);
                    }
                }

                return;
            }

            // SubPhaseComboTurn: curve smoothly out of the dive before snapping into the half-telegraph Breath chain.
            Vector2 turnTarget = target.Center + new Vector2((NPC.Center.X < target.Center.X ? -1f : 1f) * BreathHoverOffsetX, BreathHoverOffsetY);
            SteerTowardPoint(turnTarget, 12f, 10f, 7f);

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RamComboTurnTicks)
            {
                breathHalfTell = true;
                StartAttack(SeathState.Breath, target);
            }
        }

        private void RunTailCrescent(Player target)
        {
            // Keep Seath's front half gliding smoothly along a broad arc while the last 5 tail segments curl and whip.
            orbitAngle += moveSign * 0.018f;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * TailCrescentOrbitRadiusX,
                MathF.Sin(orbitAngle) * TailCrescentOrbitRadiusY - 100f);
            SteerTowardPoint(glidePoint, TailCrescentOrbitSpeed, 18f, 5.0f);

            Span<int> segmentIndices = stackalloc int[12];
            int segmentCount = CollectBodySegments(segmentIndices);
            Span<Vector2> whipCenters = stackalloc Vector2[TailWhipSegmentCount];
            Span<float> whipRotations = stackalloc float[TailWhipSegmentCount];
            Span<int> whipDirs = stackalloc int[TailWhipSegmentCount];
            int whipCount = ComputeTailWhipChain(stateTimer, segmentIndices, segmentCount, whipCenters, whipRotations, whipDirs);

            Vector2 tailCenter = NPC.Center;
            if (whipCount > 0)
            {
                tailCenter = whipCenters[whipCount - 1];
            }
            else if (segmentCount > 0)
            {
                tailCenter = Main.npc[segmentIndices[segmentCount - 1]].Center;
            }

            int lastShotTick = TailCrescentTellTicks + TailCrescentWhipTicks;

            // 90-tick 5-segment curl telegraph + sustained moonlight aura throughout the 180-degree whip volley.
            if (!Main.dedServ && stateTimer <= lastShotTick)
            {
                if (stateTimer == 0)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = 0.35f }, tailCenter);

                    // Opening 20-mote moonlight flare off the tail tip so the player immediately reads the curling tail.
                    for (int i = 0; i < 20; i++)
                    {
                        Vector2 dir = Main.rand.NextVector2Unit();
                        int openType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust openFlare = Dust.NewDustPerfect(tailCenter, openType, dir * Main.rand.NextFloat(3f, 7.5f), 15, default, Main.rand.NextFloat(0.85f, 1.35f));
                        openFlare.noGravity = true;
                    }
                }
                else if (stateTimer == TailCrescentTellTicks - 15)
                {
                    // High crystal chime 15 ticks before the coiled tail cracks across the 180-degree arc.
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.75f, Pitch = 0.55f }, tailCenter);

                    for (int i = 0; i < 16; i++)
                    {
                        Vector2 dir = Main.rand.NextVector2Unit();
                        int readyType = i % 2 == 0 ? DustID.WhiteTorch : DustID.AncientLight;
                        Dust readyFlash = Dust.NewDustPerfect(tailCenter, readyType, dir * Main.rand.NextFloat(2.5f, 6.5f), 5, Color.White, Main.rand.NextFloat(0.75f, 1.25f));
                        readyFlash.noGravity = true;
                    }
                }
                else if (stateTimer == TailCrescentTellTicks)
                {
                    SoundEngine.PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 0.9f, Pitch = -0.15f }, tailCenter);
                }

                float tellProgress = MathHelper.Clamp((stateTimer + 1) / (float)TailCrescentTellTicks, 0.2f, 1f);
                Lighting.AddLight(tailCenter, 0.35f * tellProgress, 0.85f * tellProgress, 1.25f * tellProgress);

                if (stateTimer < TailCrescentTellTicks)
                {
                    // Converging moonlight suction ring shrinking 96px -> 24px around the coiling tail tip.
                    float ringRadius = MathHelper.Lerp(96f, 24f, tellProgress);
                    int gatherCount = 4 + (int)(tellProgress * 4f);

                    for (int i = 0; i < gatherCount; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(ringRadius, ringRadius);
                        int dustType = DustID.IceTorch;
                        int dustAlpha = 30;

                        if (i % 3 == 0)
                        {
                            dustType = DustID.WhiteTorch;
                            dustAlpha = 5;
                        }
                        else if (i % 3 == 1)
                        {
                            dustType = DustID.Frost;
                            dustAlpha = 35;
                        }

                        Dust flare = Dust.NewDustPerfect(tailCenter + offset, dustType, -offset * 0.13f, dustAlpha, default, Main.rand.NextFloat(0.9f, 1.4f));
                        flare.noGravity = true;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        Dust tailHaze = Dust.NewDustPerfect(
                            tailCenter + Main.rand.NextVector2Circular(24f, 24f),
                            DustID.Cloud,
                            Main.rand.NextVector2Circular(1.4f, 1.4f),
                            150,
                            new Color(185, 238, 255),
                            Main.rand.NextFloat(0.55f, 0.78f));
                        tailHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        tailHaze.noGravity = true;
                    }
                }
                else
                {
                    // Bright sweeping moonlight ribbon off the whipping tail tip.
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(38f, 38f);
                        int dustType = DustID.Frost;

                        if (i % 3 == 0)
                        {
                            dustType = DustID.WhiteTorch;
                        }
                        else if (i % 2 == 0)
                        {
                            dustType = DustID.IceTorch;
                        }

                        Dust sustain = Dust.NewDustPerfect(tailCenter + offset, dustType, -offset * 0.10f + Main.rand.NextVector2Circular(1.5f, 1.5f), 20, default, Main.rand.NextFloat(0.85f, 1.35f));
                        sustain.noGravity = true;
                    }
                }

                // Light up all 5 curling tail segments so the 90-tick coil and 180-degree whip read clearly against the body.
                int litSegments = Math.Min(TailWhipSegmentCount, segmentCount);
                if (whipCount > 0)
                {
                    litSegments = whipCount;
                }
                for (int step = 0; step < litSegments; step++)
                {
                    Vector2 spineCenter;
                    if (whipCount > 0)
                    {
                        spineCenter = whipCenters[step];
                    }
                    else
                    {
                        spineCenter = Main.npc[segmentIndices[segmentCount - 1 - step]].Center;
                    }

                    int spineMotes = stateTimer < TailCrescentTellTicks ? 2 : 1;

                    for (int i = 0; i < spineMotes; i++)
                    {
                        int spineType = i == 0 ? DustID.IceTorch : DustID.AncientLight;
                        Dust spineDust = Dust.NewDustPerfect(
                            spineCenter + Main.rand.NextVector2Circular(18f, 18f),
                            spineType,
                            Main.rand.NextVector2Circular(1.6f, 1.6f),
                            20,
                            default,
                            Main.rand.NextFloat(0.75f, 1.2f));
                        spineDust.noGravity = true;
                    }
                }
            }

            // 180-degree whip volley: fires 13 moonlight crescents evenly spaced across -90..+90 degrees around lockedAim.
            if (stateTimer >= TailCrescentTellTicks && stateTimer <= lastShotTick)
            {
                int ticksSinceFirst = stateTimer - TailCrescentTellTicks;
                if (ticksSinceFirst % TailCrescentShotInterval == 0)
                {
                    int shotIndex = ticksSinceFirst / TailCrescentShotInterval;
                    float shotFraction = shotIndex / (float)(TailCrescentShotCount - 1);
                    float whipSign = subPhase == 0 ? 1f : -1f;
                    float whipCenterAngle = lockedAim.ToRotation();
                    float shotAngle = MathHelper.WrapAngle(whipCenterAngle + whipSign * MathHelper.Lerp(-MathHelper.PiOver2, MathHelper.PiOver2, shotFraction));
                    Vector2 aimDir = shotAngle.ToRotationVector2();

                    if (!Main.dedServ)
                    {
                        // 15-mote directional moonlight whip-snap burst per crescent across the 13-shot 180-degree fan.
                        for (int i = 0; i < 8; i++)
                        {
                            Vector2 snapVel = aimDir.RotatedByRandom(0.55f) * Main.rand.NextFloat(3.5f, 9f);
                            int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                            Dust snapBody = Dust.NewDustPerfect(tailCenter, bodyType, snapVel, 25, default, Main.rand.NextFloat(0.95f, 1.45f));
                            snapBody.noGravity = true;
                        }

                        for (int i = 0; i < 5; i++)
                        {
                            Vector2 sparkVel = aimDir.RotatedByRandom(0.45f) * Main.rand.NextFloat(6f, 11.5f);
                            int sparkType = i % 2 == 0 ? DustID.WhiteTorch : DustID.AncientLight;
                            Dust snapSpark = Dust.NewDustPerfect(tailCenter, sparkType, sparkVel, 5, Color.White, Main.rand.NextFloat(0.65f, 1.0f));
                            snapSpark.noGravity = true;
                        }

                        for (int i = 0; i < 2; i++)
                        {
                            Vector2 hazeVel = aimDir.RotatedByRandom(0.5f) * Main.rand.NextFloat(1.2f, 3.2f);
                            Dust snapHaze = Dust.NewDustPerfect(tailCenter, DustID.Cloud, hazeVel, 150, new Color(185, 238, 255), Main.rand.NextFloat(0.55f, 0.78f));
                            snapHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                            snapHaze.noGravity = true;
                        }
                    }

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(
                            NPC.GetSource_FromThis(),
                            tailCenter,
                            aimDir * SeathMoonlightCrescent.LaunchSpeed,
                            ModContent.ProjectileType<SeathMoonlightCrescent>(),
                            IceStormDamage,
                            2f,
                            Main.myPlayer);
                    }
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= TailCrescentTotalTicks)
            {
                EnterRecovery(TailCrescentRecoveryTicks);
            }
        }

        private void RunPrismBeam(Player target)
        {
            orbitAngle += moveSign * GlideOrbitAngularSpeed;
            float orbitOffsetY = subPhase == PrismSubGroundSweep ? GlideOrbitOffsetY - 90f : GlideOrbitOffsetY;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * GlideOrbitRadiusX,
                MathF.Sin(orbitAngle) * GlideOrbitRadiusY + orbitOffsetY);
            SteerTowardPoint(glidePoint, GlideOrbitSpeed, 18f, 5.5f);

            Vector2 mouthPosition = GetMouthPosition();
            bool isSweepSubPhase = subPhase == PrismSubSweep || subPhase == PrismSubGroundSweep;

            // At tick 30 (30t before firing), decide sweep vs ground sweep (under 50% HP) vs crystal refraction, then spawn the 30t telegraph.
            if (stateTimer == PrismBeamTelegraphSpawnTick && Main.netMode != NetmodeID.MultiplayerClient)
            {
                int crystalType = ModContent.NPCType<PrimordialCrystal>();
                int standingCount = NPC.CountNPCS(crystalType);

                if (finalCrystalsSpawned && standingCount >= 2)
                {
                    subPhase = PrismSubRefract;
                    int bestCrystal = -1;
                    float bestDistSq = float.MaxValue;

                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        if (!Main.npc[i].active || Main.npc[i].type != crystalType)
                        {
                            continue;
                        }

                        float distSq = Vector2.DistanceSquared(Main.npc[i].Center, target.Center);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestCrystal = i;
                        }
                    }

                    if (bestCrystal >= 0)
                    {
                        lockedAim = (Main.npc[bestCrystal].Center - mouthPosition).SafeNormalize(Vector2.UnitX);
                    }
                }
                else if (NPC.life <= NPC.lifeMax / 2)
                {
                    // Under 50% HP: center the 90-degree beam sweep directly on the ground underneath the player to ignite floor eruptions.
                    subPhase = PrismSubGroundSweep;
                    Vector2 groundPoint = FindGroundUnderPoint(target.Center);
                    float groundAngle = (groundPoint - mouthPosition).ToRotation();
                    float startAngle = MathHelper.WrapAngle(groundAngle - moveSign * PrismBeamHalfSweepRadians);
                    lockedAim = startAngle.ToRotationVector2();
                }
                else
                {
                    subPhase = PrismSubSweep;
                    float targetAngle = (target.Center - mouthPosition).ToRotation();
                    float startAngle = MathHelper.WrapAngle(targetAngle - moveSign * PrismBeamHalfSweepRadians);
                    lockedAim = startAngle.ToRotationVector2();
                }

                float beamMode = subPhase == PrismSubRefract ? SeathPrismBeam.ModeRefractPrimary : SeathPrismBeam.ModeSweep;
                float angularSpeed = subPhase == PrismSubRefract ? 0f : moveSign * PrismBeamSweepRadiansPerTick;

                Projectile.NewProjectile(
                    NPC.GetSource_FromThis(),
                    mouthPosition,
                    lockedAim,
                    ModContent.ProjectileType<SeathPrismBeam>(),
                    LargeShardDamage,
                    2f,
                    Main.myPlayer,
                    NPC.whoAmI,
                    beamMode,
                    angularSpeed);

                NPC.netUpdate = true;
            }
            else if (stateTimer < PrismBeamAimLockTick)
            {
                Vector2 aimTargetPos = target.Center;
                if (subPhase == PrismSubGroundSweep)
                {
                    aimTargetPos = FindGroundUnderPoint(target.Center);
                }

                Vector2 toTarget = aimTargetPos - mouthPosition;
                if (toTarget.LengthSquared() > 1f)
                {
                    float desiredAngle = toTarget.ToRotation();
                    if (stateTimer > PrismBeamTelegraphSpawnTick && isSweepSubPhase)
                    {
                        // During the first 15t of the 30t beam telegraph, track the opening sweep angle before locking.
                        desiredAngle = MathHelper.WrapAngle(desiredAngle - moveSign * PrismBeamHalfSweepRadians);
                    }

                    if (stateTimer <= PrismBeamTelegraphSpawnTick || isSweepSubPhase)
                    {
                        float nextAngle = RotateAngleToward(lockedAim.ToRotation(), desiredAngle, 0.065f);
                        lockedAim = nextAngle.ToRotationVector2();
                    }
                }
            }
            else if (stateTimer == PrismBeamAimLockTick && Main.netMode != NetmodeID.MultiplayerClient)
            {
                // Sync the final locked aim angle for the last 15 ticks of the 30-tick beam telegraph.
                NPC.netUpdate = true;
            }

            if (stateTimer >= PrismBeamTellTicks && stateTimer < PrismBeamTellTicks + PrismBeamFireTicks && isSweepSubPhase)
            {
                float swept = MathHelper.WrapAngle(lockedAim.ToRotation() + moveSign * PrismBeamSweepRadiansPerTick);
                lockedAim = swept.ToRotationVector2();
            }

            NPC.rotation = lockedAim.ToRotation() + MathHelper.PiOver2;
            NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

            if (stateTimer < PrismBeamTellTicks)
            {
                if (!Main.dedServ)
                {
                    float progress = (stateTimer + 1) / (float)PrismBeamTellTicks;
                    Lighting.AddLight(mouthPosition, 0.35f * progress, 0.75f * progress, 1.3f * progress);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.2f }, mouthPosition);
                    }
                    else if (stateTimer == PrismBeamAimLockTick)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.75f, Pitch = 0.55f }, mouthPosition);

                        for (int i = 0; i < 14; i++)
                        {
                            Vector2 flareVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 6.5f);
                            Dust commitFlash = Dust.NewDustPerfect(mouthPosition, DustID.AncientLight, flareVel, 5, new Color(240, 252, 255), Main.rand.NextFloat(0.75f, 1.25f));
                            commitFlash.noGravity = true;
                        }
                    }

                    int bodyCount = stateTimer >= PrismBeamAimLockTick ? 4 : 2;
                    for (int i = 0; i < bodyCount; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(62f * (1.25f - progress * 0.65f), 62f * (1.25f - progress * 0.65f));
                        int dustType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust gather = Dust.NewDustPerfect(mouthPosition + offset, dustType, -offset * 0.14f, 30, default, Main.rand.NextFloat(0.9f, 1.4f));
                        gather.noGravity = true;
                    }

                    Dust glint = Dust.NewDustPerfect(mouthPosition + Main.rand.NextVector2Circular(12f, 12f), DustID.AncientLight, Vector2.Zero, 5, new Color(235, 250, 255), Main.rand.NextFloat(0.7f, 1.1f));
                    glint.noGravity = true;
                }

                return;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= PrismBeamTotalTicks)
            {
                EnterRecovery(PrismBeamRecoveryTicks);
            }
        }

        private void RunCrystalNova(Player target)
        {
            // Broad smooth sweeping glide around the player instead of tight small-circle coiling.
            orbitAngle += moveSign * 0.018f;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * 350f,
                MathF.Sin(orbitAngle) * 180f - 110f);
            SteerTowardPoint(glidePoint, 8.0f, 20f, 4.5f);

            if (stateTimer < CrystalNovaTellTicks)
            {
                if (!Main.dedServ)
                {
                    float progress = (stateTimer + 1) / (float)CrystalNovaTellTicks;
                    Lighting.AddLight(NPC.Center, 0.35f * progress, 0.72f * progress, 1.25f * progress);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.45f }, NPC.Center);
                    }
                    else if (stateTimer == CrystalNovaTellTicks - 14)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.7f, Pitch = 0.3f }, NPC.Center);
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 ringOffset = Main.rand.NextVector2CircularEdge(200f * (1.15f - progress * 0.65f), 200f * (1.15f - progress * 0.65f));
                        int dustType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust suction = Dust.NewDustPerfect(NPC.Center + ringOffset, dustType, -ringOffset * 0.08f, 35, default, Main.rand.NextFloat(0.95f, 1.4f));
                        suction.noGravity = true;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        Dust spark = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(45f, 45f), DustID.AncientLight, Vector2.Zero, 10, new Color(225, 250, 255), Main.rand.NextFloat(0.65f, 1.0f));
                        spark.noGravity = true;
                    }
                }

                return;
            }

            if (stateTimer == CrystalNovaTellTicks && Main.netMode != NetmodeID.MultiplayerClient)
            {
                // Spawn the expanding crystal ring together with the follow-up 600px blue fire AOE explosion (60t telegraph -> blast).
                Projectile.NewProjectile(
                    NPC.GetSource_FromThis(),
                    NPC.Center,
                    Vector2.Zero,
                    ModContent.ProjectileType<SeathCrystalNova>(),
                    LargeShardDamage,
                    3f,
                    Main.myPlayer);

                Projectile.NewProjectile(
                    NPC.GetSource_FromThis(),
                    NPC.Center,
                    Vector2.Zero,
                    ModContent.ProjectileType<SeathBlueNovaExplosion>(),
                    LargeShardDamage,
                    4f,
                    Main.myPlayer);
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= CrystalNovaTotalTicks)
            {
                EnterRecovery(CrystalNovaRecoveryTicks);
            }
        }

        private void RunCurseSigil(Player target)
        {
            orbitAngle += moveSign * GlideOrbitAngularSpeed;
            Vector2 glidePoint = target.Center + new Vector2(
                MathF.Cos(orbitAngle) * GlideOrbitRadiusX,
                MathF.Sin(orbitAngle) * GlideOrbitRadiusY + GlideOrbitOffsetY);
            SteerTowardPoint(glidePoint, GlideOrbitSpeed, 18f, 5.5f);

            // Wave 1 spawns its 3 runes at ticks 0, 60, 120; Wave 2 spawns its 3 runes at ticks 40, 100, 160.
            int waveNumber = 0;
            int runeSlot = -1;

            if (stateTimer == 0 || stateTimer == CurseSigilRuneStaggerTicks || stateTimer == 2 * CurseSigilRuneStaggerTicks)
            {
                waveNumber = 1;
                runeSlot = stateTimer / CurseSigilRuneStaggerTicks;
            }
            else if (stateTimer == CurseSigilWaveIntervalTicks
                || stateTimer == CurseSigilWaveIntervalTicks + CurseSigilRuneStaggerTicks
                || stateTimer == CurseSigilWaveIntervalTicks + 2 * CurseSigilRuneStaggerTicks)
            {
                waveNumber = 2;
                runeSlot = (stateTimer - CurseSigilWaveIntervalTicks) / CurseSigilRuneStaggerTicks;
            }

            if (stateTimer == 0 && !Main.dedServ)
            {
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/cursed-sigil-summon") with { Volume = 0.85f }, NPC.Center);
            }

            if (runeSlot >= 0)
            {
                bool isWave1 = waveNumber == 1;

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    int sigilType = ModContent.ProjectileType<SeathCurseSigil>();
                    // Alternate diamond orientations (+ cardinal vs x diagonal) between center/flanks and Wave 1/Wave 2.
                    float centerAngle = isWave1 ? 0f : MathHelper.PiOver4;
                    float flankAngle = isWave1 ? MathHelper.PiOver4 : 0f;
                    float flankSign = isWave1 ? 1f : -1f;

                    for (int i = 0; i < Main.maxPlayers; i++)
                    {
                        Player player = Main.player[i];
                        if (!player.active || player.dead)
                        {
                            continue;
                        }

                        if (Vector2.Distance(player.Center, NPC.Center) > 2200f)
                        {
                            continue;
                        }

                        if (runeSlot == 0)
                        {
                            // Slot 0: primary sigil directly under each living player.
                            Projectile.NewProjectile(
                                NPC.GetSource_FromThis(),
                                player.Center,
                                Vector2.Zero,
                                sigilType,
                                LargeShardDamage,
                                2f,
                                Main.myPlayer,
                                centerAngle);
                        }
                        else
                        {
                            // Slots 1 & 2: flanking sigils for the primary target or distant co-op players so overlapping
                            // players do not double-stack beams on top of each other.
                            bool spawnFlank = i == NPC.target || Vector2.Distance(player.Center, target.Center) >= 480f;
                            if (spawnFlank)
                            {
                                Vector2 flankOffset;
                                if (runeSlot == 1)
                                {
                                    flankOffset = new Vector2(-CurseSigilFlankOffsetX, flankSign * CurseSigilFlankOffsetY);
                                }
                                else
                                {
                                    flankOffset = new Vector2(CurseSigilFlankOffsetX, -flankSign * CurseSigilFlankOffsetY);
                                }

                                Projectile.NewProjectile(
                                    NPC.GetSource_FromThis(),
                                    player.Center + flankOffset,
                                    Vector2.Zero,
                                    sigilType,
                                    LargeShardDamage,
                                    2f,
                                    Main.myPlayer,
                                    flankAngle);
                            }
                        }
                    }
                }
            }

            if (!Main.dedServ && stateTimer <= CurseSigilLastSpawnTick)
            {
                Vector2 mouth = GetMouthPosition();
                Lighting.AddLight(mouth, 0.30f, 0.42f, 1.05f);

                for (int i = 0; i < 2; i++)
                {
                    int castType = i == 0 ? DustID.PurpleTorch : DustID.AncientLight;
                    Dust channel = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(24f, 24f), castType, new Vector2(0f, -2f), 30, default, Main.rand.NextFloat(0.8f, 1.25f));
                    channel.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= CurseSigilTotalTicks)
            {
                EnterRecovery(CurseSigilRecoveryTicks);
            }
        }

        private void RunRequiem(Player target)
        {
            if (subPhase == RequiemPhaseTell)
            {
                float overlayFade = MathHelper.Clamp((stateTimer + 1) / (float)RequiemTellTicks, 0f, 1f);
                UpdateMoonlightOverlay(true, overlayFade * 0.85f);

                orbitAngle += moveSign * 0.024f;
                Vector2 perimeterPoint = attackAnchor + orbitAngle.ToRotationVector2() * RequiemOrbitRadius;
                SteerTowardPoint(perimeterPoint, 15f, 12f, 7f);

                Vector2 mouth = GetMouthPosition();

                if (stateTimer == 0 && !Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.9f, Pitch = -0.3f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.8f, Pitch = 0.25f }, mouth);
                }

                // Start the 360-degree sweep aimed 45 degrees behind the player so the opening pass is always reactable.
                if (stateTimer < RequiemTellTicks - 12)
                {
                    float toPlayer = (target.Center - mouth).ToRotation();
                    float startAim = toPlayer - moveSign * MathHelper.ToRadians(45f);
                    lockedAim = startAim.ToRotationVector2();
                }

                NPC.rotation = lockedAim.ToRotation() + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (!Main.dedServ)
                {
                    Lighting.AddLight(mouth, 0.45f * overlayFade, 0.85f * overlayFade, 1.35f * overlayFade);

                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(72f * (1.2f - overlayFade * 0.6f), 72f * (1.2f - overlayFade * 0.6f));
                        int dustType = i % 2 == 0 ? DustID.IceTorch : DustID.AncientLight;
                        Dust gather = Dust.NewDustPerfect(mouth + offset, dustType, -offset * 0.14f, 20, default, Main.rand.NextFloat(0.9f, 1.4f));
                        gather.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer == RequiemBeamTelegraphSpawnTick)
                {
                    // Spawn the 30-tick subdued mouth beam telegraph 30 ticks before the 360-degree Requiem beam ignites.
                    Projectile.NewProjectile(
                        NPC.GetSource_FromThis(),
                        mouth,
                        lockedAim,
                        ModContent.ProjectileType<SeathPrismBeam>(),
                        LargeShardDamage,
                        2f,
                        Main.myPlayer,
                        NPC.whoAmI,
                        SeathPrismBeam.ModeRequiem,
                        moveSign * RequiemSweepRadiansPerTick);

                    NPC.netUpdate = true;
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RequiemTellTicks)
                {
                    subPhase = RequiemPhaseSweep;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (subPhase == RequiemPhaseSweep)
            {
                UpdateMoonlightOverlay(true, 0.85f);

                orbitAngle += moveSign * 0.018f;
                Vector2 perimeterPoint = attackAnchor + orbitAngle.ToRotationVector2() * RequiemOrbitRadius;
                SteerTowardPoint(perimeterPoint, 10.5f, 14f, 6.5f);

                float sweptAngle = MathHelper.WrapAngle(lockedAim.ToRotation() + moveSign * RequiemSweepRadiansPerTick);
                lockedAim = sweptAngle.ToRotationVector2();
                NPC.rotation = sweptAngle + MathHelper.PiOver2;
                NPC.spriteDirection = lockedAim.X < 0f ? 1 : -1;

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RequiemSweepTicks)
                {
                    subPhase = RequiemPhaseNovaTell;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (subPhase == RequiemPhaseNovaTell)
            {
                UpdateMoonlightOverlay(true, 0.85f);

                // Keep sweeping cleanly along the wide Requiem orbit (>30t roll cooldown) before the Crystal Nova climax.
                orbitAngle += moveSign * 0.018f;
                Vector2 perimeterPoint = attackAnchor + orbitAngle.ToRotationVector2() * RequiemOrbitRadius;
                SteerTowardPoint(perimeterPoint, 9.5f, 18f, 5.5f);

                if (!Main.dedServ)
                {
                    float progress = (stateTimer + 1) / (float)RequiemNovaTellTicks;
                    Lighting.AddLight(NPC.Center, 0.4f * progress, 0.8f * progress, 1.3f * progress);

                    if (stateTimer == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.35f }, NPC.Center);
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(180f * (1.1f - progress * 0.6f), 180f * (1.1f - progress * 0.6f));
                        Dust suction = Dust.NewDustPerfect(NPC.Center + offset, i % 2 == 0 ? DustID.IceTorch : DustID.Frost, -offset * 0.09f, 30, default, Main.rand.NextFloat(0.95f, 1.4f));
                        suction.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RequiemNovaTellTicks)
                {
                    Projectile.NewProjectile(
                        NPC.GetSource_FromThis(),
                        NPC.Center,
                        Vector2.Zero,
                        ModContent.ProjectileType<SeathCrystalNova>(),
                        LargeShardDamage,
                        3f,
                        Main.myPlayer);

                    subPhase = RequiemPhaseExhausted;
                    stateTimer = 0;
                    stateJustChanged = true;
                    NPC.netUpdate = true;
                }

                return;
            }

            // SubPhaseExhausted (120t): Moonlight overlay fades out and Seath droops slowly for the big punish window.
            float fadeRemaining = 1f - MathHelper.Clamp(stateTimer / 25f, 0f, 1f);
            UpdateMoonlightOverlay(fadeRemaining > 0.01f, fadeRemaining * 0.85f);

            float driftX = NPC.spriteDirection < 0 ? 3.2f : -3.2f;
            Vector2 droopVelocity = new Vector2(driftX, 1.4f);
            NPC.velocity = Vector2.Lerp(NPC.velocity, droopVelocity, 0.12f);
            NPC.rotation = NPC.velocity.ToRotation() + MathHelper.PiOver2;

            if (!Main.dedServ)
            {
                Vector2 mouth = GetMouthPosition();

                for (int i = 0; i < 2; i++)
                {
                    Dust sink = Dust.NewDustPerfect(
                        mouth + Main.rand.NextVector2Circular(24f, 16f),
                        i == 0 ? DustID.Frost : DustID.Cloud,
                        new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(1.4f, 3.0f)),
                        i == 0 ? 50 : 150,
                        i == 0 ? default : new Color(175, 228, 255),
                        Main.rand.NextFloat(0.6f, 0.85f));
                    if (i == 1)
                    {
                        sink.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    }
                    sink.noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && stateTimer >= RequiemExhaustedTicks)
            {
                EnterRecovery(BreathRecoveryTicks);
            }
        }

        private void StartAttack(SeathState nextState, Player target)
        {
            State = nextState;
            LastAttack = nextState;
            stateTimer = 0;
            subPhase = 0;
            stateJustChanged = true;

            if (nextState != SeathState.Breath)
            {
                breathHalfTell = false;
            }

            float side = NPC.Center.X < target.Center.X ? -1f : 1f;
            // Match current orbital angular direction around the player so Seath flows into the next glide without a sharp U-turn.
            Vector2 radial = NPC.Center - target.Center;
            float angularCross = radial.X * NPC.velocity.Y - radial.Y * NPC.velocity.X;
            if (MathF.Abs(angularCross) > 10f)
            {
                moveSign = angularCross >= 0f ? (sbyte)1 : (sbyte)-1;
            }
            else if (Main.rand.NextBool())
            {
                moveSign = -1;
            }
            else
            {
                moveSign = 1;
            }

            if (nextState == SeathState.Breath)
            {
                attackAnchor = target.Center;
                orbitAngle = radial.ToRotation();
                Vector2 aim = target.Center - GetMouthPosition();
                lockedAim = aim.SafeNormalize(Vector2.UnitX);
            }
            else if (nextState == SeathState.SawStrafe)
            {
                moveSign = NPC.Center.X <= target.Center.X ? (sbyte)1 : (sbyte)-1;
                attackAnchor = new Vector2(target.Center.X - moveSign * SawLineupOffsetX, target.Center.Y + SawLineupOffsetY);
                subPhase = SawPhaseApproach;
            }
            else if (nextState == SeathState.Hail || nextState == SeathState.Crossfire || nextState == SeathState.CurseSigil)
            {
                attackAnchor = target.Center;
                orbitAngle = radial.ToRotation();
            }
            else if (nextState == SeathState.RamDive)
            {
                ramSecondDiveDone = false;
                Vector2 awayFromPlayer = radial.SafeNormalize(new Vector2(side, -0.25f));
                attackAnchor = target.Center + awayFromPlayer * RamPullbackDistance + new Vector2(0f, -120f);
                orbitAngle = radial.ToRotation();
                lockedAim = (target.Center - NPC.Center).SafeNormalize(Vector2.UnitX);
                subPhase = RamPhaseTell;

                // Spawn the shield-bypassing head hitbox for the duration of the unblockable Ram Dive tell + rush.
                int hitboxIndex = Projectile.NewProjectile(
                    NPC.GetSource_FromThis(),
                    NPC.Center,
                    Vector2.Zero,
                    ModContent.ProjectileType<SeathRamDiveHitbox>(),
                    RamDiveDamage,
                    4f,
                    Main.myPlayer,
                    NPC.whoAmI);
                tsorcGlobalProjectile.SetDefenseTraits(hitboxIndex, AttackDefenseTraits.BypassesActiveShield);
            }
            else if (nextState == SeathState.TailCrescent)
            {
                orbitAngle = radial.ToRotation();
                IsPlayerInTailWhipArc(target, out Vector2 pivotCenter, out float rearBaseAngle);
                float playerAngle = (target.Center - pivotCenter).ToRotation();
                float playerOffset = MathHelper.WrapAngle(playerAngle - rearBaseAngle);
                float clampedOffset = MathHelper.Clamp(playerOffset, -MathHelper.ToRadians(35f), MathHelper.ToRadians(35f));
                float whipCenterAngle = MathHelper.WrapAngle(rearBaseAngle + clampedOffset);
                lockedAim = whipCenterAngle.ToRotationVector2();
                // Curl away from the player's side and crack 180 degrees across them (subPhase 0 => whipSign +1, 1 => -1).
                subPhase = playerOffset >= 0f ? (byte)0 : (byte)1;
            }
            else if (nextState == SeathState.PrismBeam)
            {
                attackAnchor = target.Center;
                orbitAngle = radial.ToRotation();
                lockedAim = (target.Center - GetMouthPosition()).SafeNormalize(Vector2.UnitX);
                subPhase = PrismSubSweep;
            }
            else if (nextState == SeathState.CrystalNova)
            {
                attackAnchor = target.Center;
                orbitAngle = radial.ToRotation();
            }
            else if (nextState == SeathState.Requiem)
            {
                requiemDone = true;
                attackAnchor = target.Center;
                orbitAngle = radial.ToRotation();
                lockedAim = (target.Center - GetMouthPosition()).SafeNormalize(Vector2.UnitX);
                subPhase = RequiemPhaseTell;
            }

            NPC.netUpdate = true;
        }

        private void EnterRecovery(int baseRecoveryTicks)
        {
            State = SeathState.Recovery;
            stateTimer = 0;
            subPhase = 0;
            breathHalfTell = false;
            ramSecondDiveDone = false;
            stateJustChanged = true;

            float recoveryMult = healthPhase >= 3 ? ScalelessRecoveryMultiplier : 1f;
            recoveryLength = (int)MathF.Round(baseRecoveryTicks * recoveryMult);

            Player target = Main.player[NPC.target];
            if (target.active && !target.dead)
            {
                orbitAngle = (NPC.Center - target.Center).ToRotation();
            }

            bool anyCrystalStanding = NPC.AnyNPCs(ModContent.NPCType<PrimordialCrystal>());
            DrawNextAttack(anyCrystalStanding);
            NPC.netUpdate = true;
        }

        private void DrawNextAttack(bool anyCrystalStanding)
        {
            if (finalCrystalsSpawned && !anyCrystalStanding && !requiemDone)
            {
                NextAttack = SeathState.Requiem;
                return;
            }

            bool finalCrystalsActive = finalCrystalsSpawned && anyCrystalStanding;
            bool belowHalfHealth = NPC.life <= NPC.lifeMax / 2;
            bool playerCamping = campTicks >= CampingDurationTicks;
            Player target = Main.player[NPC.target];
            bool tailCanHitPlayer = IsPlayerInTailWhipArc(target, out _, out _);

            bool isEligible(SeathState candidate)
            {
                if (belowHalfHealth && (candidate == SeathState.SawStrafe || candidate == SeathState.Hail))
                {
                    return false;
                }

                if (finalCrystalsActive)
                {
                    return candidate == SeathState.Breath
                        || candidate == SeathState.RamDive
                        || candidate == SeathState.PrismBeam;
                }

                if (candidate == SeathState.TailCrescent)
                {
                    return tailCanHitPlayer;
                }

                return true;
            }

            int priority(SeathState candidate)
            {
                if (playerCamping && healthPhase >= 3 && candidate == SeathState.CurseSigil)
                {
                    return 1;
                }

                return 0;
            }

            if (attackBag.TryDraw(isEligible, out SeathState picked, priority))
            {
                NextAttack = picked;
            }
            else
            {
                NextAttack = SeathState.Breath;
            }
        }

        // Scans straight downward up to 45 tiles from worldPos to locate the solid floor underneath the player
        // so Seath's under-50% Prism Beam sweep aims directly across the ground to ignite floor eruptions.
        private static Vector2 FindGroundUnderPoint(Vector2 worldPos)
        {
            int tileX = Math.Clamp((int)(worldPos.X / 16f), 6, Main.maxTilesX - 6);
            int startY = Math.Clamp((int)(worldPos.Y / 16f), 6, Main.maxTilesY - 8);
            int maxY = Math.Min(startY + 45, Main.maxTilesY - 6);

            for (int tileY = startY; tileY <= maxY; tileY++)
            {
                Tile tile = Framing.GetTileSafely(tileX, tileY);
                if (tile.HasUnactuatedTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType])
                {
                    return new Vector2(worldPos.X, tileY * 16f);
                }
            }

            return worldPos + new Vector2(0f, 180f);
        }

        private static void UpdateMoonlightOverlay(bool active, float opacity)
        {
            if (Main.dedServ)
            {
                return;
            }

            if (!active)
            {
                if (Filters.Scene[MoonlightFilterKey] != null && Filters.Scene[MoonlightFilterKey].IsActive())
                {
                    Filters.Scene[MoonlightFilterKey].Deactivate();
                }

                return;
            }

            if (Filters.Scene[MoonlightFilterKey] == null)
            {
                Asset<Effect> overlayEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/SeathMoonlightOverlay", AssetRequestMode.ImmediateLoad);
                Filters.Scene[MoonlightFilterKey] = new Filter(
                    new ScreenShaderData(overlayEffect, "SeathMoonlightOverlayPass"),
                    EffectPriority.High);
            }

            if (!Filters.Scene[MoonlightFilterKey].IsActive())
            {
                Filters.Scene.Activate(MoonlightFilterKey);
            }

            Filters.Scene[MoonlightFilterKey].GetShader()
                .UseColor(new Vector3(0.42f, 0.56f, 0.88f))
                .UseOpacity(opacity);
        }

        private void SteerTowardPoint(Vector2 destination, float maxSpeed, float turnInertia, float minCruiseSpeed)
        {
            Vector2 offset = destination - NPC.Center;
            float distance = offset.Length();
            float desiredSpeed = maxSpeed;

            if (distance < 120f)
            {
                desiredSpeed = MathHelper.Lerp(minCruiseSpeed, maxSpeed, distance / 120f);
            }

            Vector2 desiredDirection;

            // Keep gliding smoothly forward once within 80px of a waypoint so the worm head never whips in small circles.
            if (distance > 80f)
            {
                desiredDirection = offset / distance;
            }
            else
            {
                desiredDirection = NPC.velocity.SafeNormalize(Vector2.UnitX);
            }

            Vector2 desiredVelocity = desiredDirection * desiredSpeed;

            NPC.velocity = (NPC.velocity * (turnInertia - 1f) + desiredVelocity) / turnInertia;

            float speed = NPC.velocity.Length();
            if (speed < minCruiseSpeed && speed > 0.001f)
            {
                NPC.velocity = (NPC.velocity / speed) * minCruiseSpeed;
            }

            if (NPC.velocity.LengthSquared() > 0.01f)
            {
                NPC.rotation = NPC.velocity.ToRotation() + MathHelper.PiOver2;
                NPC.spriteDirection = NPC.velocity.X < 0f ? 1 : -1;
            }
        }

        private static float RotateAngleToward(float currentAngle, float targetAngle, float maxDelta)
        {
            float delta = MathHelper.WrapAngle(targetAngle - currentAngle);
            float clampedDelta = MathHelper.Clamp(delta, -maxDelta, maxDelta);
            return MathHelper.WrapAngle(currentAngle + clampedDelta);
        }

        // Checks whether the player stands within Seath's rear tail hemisphere (85 deg either side of rear tail axis, within projectile range)
        // so Moonlight Tail Crescent only triggers when the 180-degree tail whip can actually hit the player.
        private bool IsPlayerInTailWhipArc(Player target, out Vector2 pivotCenter, out float rearBaseAngle)
        {
            pivotCenter = NPC.Center;
            rearBaseAngle = MathHelper.WrapAngle(NPC.rotation + MathHelper.PiOver2);

            if (target == null || !target.active || target.dead)
            {
                return false;
            }

            Span<int> segmentIndices = stackalloc int[12];
            int segmentCount = CollectBodySegments(segmentIndices);
            if (segmentCount <= TailWhipPivotSlot)
            {
                return false;
            }

            NPC pivot = Main.npc[segmentIndices[TailWhipPivotSlot]];
            pivotCenter = pivot.Center;
            rearBaseAngle = MathHelper.WrapAngle(pivot.rotation + MathHelper.PiOver2);

            Vector2 toPlayer = target.Center - pivotCenter;
            if (toPlayer.Length() > TailCrescentTriggerMaxRange)
            {
                return false;
            }

            float angleDiff = MathF.Abs(MathHelper.WrapAngle(toPlayer.ToRotation() - rearBaseAngle));
            return angleDiff <= TailCrescentRearHalfArcRad;
        }

        // Overrides AIWorm on the final 5 tail segments (Body, Body2, Body3, Body3, Tail) during TailCrescent so the tail
        // physically coils for 90 ticks, cracks 180 degrees across the rear arc, and uncurls cleanly back into trailing flight.
        // ---- Stagger crash -------------------------------------------------------------------------------------
        // Runs on every machine from the head's AI while StaggerTimer > 0. Fall -> crash -> limp -> the timer is ended
        // here (StaggerDurationTicks is only an upper bound), and the normal state machine resumes in Recovery.
        bool wasStaggered;
        bool staggerLanded;
        int staggerFallTicks;
        int staggerLimpTicks;

        /// <summary>True while the head is down on the ground: segments slump and nothing deals contact damage.</summary>
        internal bool IsStaggerSlumping => wasStaggered && NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0;

        void TickStaggerCrash(tsorcRevampGlobalNPC globalNPC)
        {
            if (!wasStaggered)
            {
                staggerFallTicks = 0;
                staggerLimpTicks = 0;
                // Staggered while buried in terrain: collapse right where he is.
                staggerLanded = Collision.SolidCollision(NPC.position, NPC.width, NPC.height, true);
            }

            int facing = NPC.spriteDirection < 0 ? 1 : -1;
            if (!staggerLanded)
            {
                // Falling: wings out, gravity takes him, a little forward drift so the body drapes rather than stacks.
                staggerFallTicks++;
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * 2.4f, 0.06f);
                NPC.velocity.Y = Math.Min(NPC.velocity.Y + 0.55f, 15f);
                NPC.rotation = NPC.velocity.ToRotation() + MathHelper.PiOver2;

                float probeDepth = Math.Max(6f, NPC.velocity.Y + 2f);
                bool hitFloor = NPC.velocity.Y > 0f
                    && Collision.SolidCollision(new Vector2(NPC.position.X, NPC.Bottom.Y), NPC.width, (int)probeDepth, true);
                if (!Main.dedServ)
                {
                    Dust shard = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(24f, 20f), DustID.BlueCrystalShard,
                        new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-3f, -1f)), 35, default, Main.rand.NextFloat(0.85f, 1.25f));
                    shard.noGravity = false;
                    Dust frost = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(22f, 18f), DustID.Frost,
                        -NPC.velocity * 0.15f, 45, default, Main.rand.NextFloat(0.95f, 1.35f));
                    frost.noGravity = true;
                }
                if (hitFloor || staggerFallTicks >= StaggerMaxFallTicks)
                {
                    staggerLanded = true;
                    if (hitFloor)
                    {
                        CrashImpact();
                    }
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NPC.netUpdate = true;
                    }
                }
                return;
            }

            // Down: a short skid along the floor, then completely still. The head rolls onto its side.
            staggerLimpTicks++;
            NPC.velocity.X *= 0.86f;
            NPC.velocity.Y = 0f;
            if (Math.Abs(NPC.velocity.X) < 0.05f)
            {
                NPC.velocity.X = 0f;
            }
            float lyingRotation = facing * MathHelper.PiOver2 + facing * 0.18f;
            NPC.rotation = NPC.rotation.AngleLerp(lyingRotation, 0.12f);

            if (!Main.dedServ)
            {
                // Laboured frost breaths from the mouth, and the odd shard sloughing off.
                if (staggerLimpTicks % 40 == 20)
                {
                    Vector2 mouth = NPC.Center + new Vector2(facing * 26f, 4f);
                    for (int i = 0; i < 10; i++)
                    {
                        Dust breath = Dust.NewDustPerfect(mouth, DustID.Frost, new Vector2(facing * Main.rand.NextFloat(0.8f, 2.6f), Main.rand.NextFloat(-1.1f, 0.2f)),
                            60, default, Main.rand.NextFloat(0.9f, 1.3f));
                        breath.noGravity = true;
                    }
                    Dust puff = Dust.NewDustPerfect(mouth, DustID.Smoke, new Vector2(facing * 0.8f, -0.4f), 150, new Color(185, 222, 255), 0.7f);
                    puff.fadeIn = 1.4f;
                    puff.noGravity = true;
                }
                if (Main.rand.NextBool(6))
                {
                    Dust shard = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(22f, 14f), DustID.BlueCrystalShard,
                        new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), -0.4f), 35, default, Main.rand.NextFloat(0.8f, 1.1f));
                    shard.noGravity = false;
                }
                // Stirring: the last half-second before he rises, frost gathers under the wings.
                if (staggerLimpTicks > StaggerLimpTicks - 30)
                {
                    Dust stir = Dust.NewDustPerfect(NPC.Center + new Vector2(Main.rand.NextFloat(-50f, 50f), 14f), DustID.IceTorch,
                        new Vector2(0f, -Main.rand.NextFloat(1f, 3f)), 40, default, Main.rand.NextFloat(1.1f, 1.5f));
                    stir.noGravity = true;
                }
            }

            if (staggerLimpTicks >= StaggerLimpTicks)
            {
                // Back up: end the stagger now and grant a short window before he can be broken again.
                globalNPC.StaggerTimer = 0;
                globalNPC.PoiseBreakCooldown = Math.Max(globalNPC.PoiseBreakCooldown, StaggerRiseImmunityTicks);
                NPC.velocity = new Vector2(facing * 2f, -6f);
                if (Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }
            }
        }

        void CrashImpact()
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.DD2_OgreGroundPound with { Volume = 1f, Pitch = -0.2f }, NPC.Center);
            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.8f, Pitch = -0.6f }, NPC.Center);
            UsefulFunctions.ScreenShake(NPC.Center, 9f, 20, 900f);

            Vector2 ground = NPC.Bottom;
            // Ground ring: snow and stone thrown out low along the floor both ways.
            for (int i = 0; i < 46; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Vector2 velocity = new Vector2(side * Main.rand.NextFloat(2.5f, 9f), -Main.rand.NextFloat(0.5f, 3.5f));
                int dustType = i % 3 == 0 ? DustID.Stone : DustID.Snow;
                Dust debris = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-20f, 20f), -4f), dustType, velocity, 0, default, Main.rand.NextFloat(1.1f, 1.6f));
                debris.noGravity = false;
            }
            // Crystal shards bursting off his hide.
            for (int i = 0; i < 30; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-6f, 6f), -Main.rand.NextFloat(2f, 8f));
                int dustType = i % 3 == 0 ? DustID.AncientLight : DustID.BlueCrystalShard;
                Dust shard = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(24f, 16f), dustType, velocity, 20, default, Main.rand.NextFloat(0.95f, 1.4f));
                shard.noGravity = dustType == DustID.AncientLight;
            }
            // Frost cloud rolling out from the impact.
            for (int i = 0; i < 18; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), -Main.rand.NextFloat(0.3f, 1.6f));
                Dust haze = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-30f, 30f), -10f), DustID.Cloud, velocity, 150, new Color(185, 225, 255), Main.rand.NextFloat(0.7f, 0.95f));
                haze.fadeIn = Main.rand.NextFloat(1.4f, 1.8f);
                haze.noGravity = true;
            }
        }

        /// <summary>Called by every follower segment after AIWorm: while Seath is down, the segment sags under gravity onto
        /// the floor below it. AIWorm re-links it to its leader next tick, so the chain drapes down behind the head.</summary>
        public static void TryApplyStaggerSlump(NPC segment)
        {
            int headIndex = segment.realLife;
            if (headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                return;
            }
            NPC headNPC = Main.npc[headIndex];
            if (!headNPC.active || headNPC.ModNPC is not SeathTheScalelessHead seath || !seath.IsStaggerSlumping)
            {
                return;
            }

            int downTicks = seath.staggerFallTicks + seath.staggerLimpTicks;
            float sag = MathHelper.Clamp(2f + downTicks * 0.3f, 2f, 12f);
            float restY = FindFloorY(segment.Center, 50) - segment.height * 0.45f;
            if (segment.Center.Y < restY)
            {
                segment.Center = new Vector2(segment.Center.X, Math.Min(segment.Center.Y + sag, restY));
            }
            segment.velocity = Vector2.Zero;

            int leaderIndex = (int)segment.ai[1];
            if (leaderIndex >= 0 && leaderIndex < Main.maxNPCs && Main.npc[leaderIndex].active)
            {
                Vector2 toLeader = Main.npc[leaderIndex].Center - segment.Center;
                if (toLeader.LengthSquared() > 1f)
                {
                    segment.rotation = toLeader.ToRotation() + MathHelper.PiOver2;
                }
            }
        }

        /// <summary>No contact damage from any part of Seath while he lies stunned.</summary>
        public static bool SegmentIsSlumping(NPC segment)
        {
            int headIndex = segment.realLife;
            return headIndex >= 0 && headIndex < Main.maxNPCs && Main.npc[headIndex].active
                && Main.npc[headIndex].ModNPC is SeathTheScalelessHead seath && seath.IsStaggerSlumping;
        }

        /// <summary>World Y of the first floor (solid or platform top) below a point, scanning up to maxTiles down.</summary>
        static float FindFloorY(Vector2 from, int maxTiles)
        {
            int x = (int)(from.X / 16f);
            int startY = (int)(from.Y / 16f);
            if (x < 0 || x >= Main.maxTilesX)
            {
                return from.Y + maxTiles * 16f;
            }
            for (int y = Math.Max(0, startY); y < Math.Min(Main.maxTilesY, startY + maxTiles); y++)
            {
                Tile tile = Main.tile[x, y];
                if (tile.HasTile && !tile.IsActuated && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                {
                    return y * 16f;
                }
            }
            return from.Y + maxTiles * 16f;
        }

        public static void TryApplyTailWhipPose(NPC segment)
        {
            int headIndex = segment.realLife;
            if (headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                return;
            }

            NPC headNPC = Main.npc[headIndex];
            if (!headNPC.active || headNPC.ModNPC is not SeathTheScalelessHead seath)
            {
                return;
            }

            if (seath.State != SeathState.TailCrescent || headNPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
            {
                return;
            }

            Span<int> segmentIndices = stackalloc int[12];
            int segmentCount = seath.CollectBodySegments(segmentIndices);
            if (segmentCount < TailWhipPivotSlot + 2)
            {
                return;
            }

            int tailStart = Math.Max(1, segmentCount - TailWhipSegmentCount);
            int slotOffset = -1;
            for (int i = tailStart; i < segmentCount; i++)
            {
                if (segmentIndices[i] == segment.whoAmI)
                {
                    slotOffset = i - tailStart;
                    break;
                }
            }

            if (slotOffset < 0)
            {
                return;
            }

            // Head.AI() runs before follower AI and increments stateTimer at the end of its tick (unless stateJustChanged).
            int effectiveTimer = seath.stateTimer;
            if (!seath.stateJustChanged && effectiveTimer > 0)
            {
                effectiveTimer--;
            }
            Span<Vector2> whipCenters = stackalloc Vector2[TailWhipSegmentCount];
            Span<float> whipRotations = stackalloc float[TailWhipSegmentCount];
            Span<int> whipDirs = stackalloc int[TailWhipSegmentCount];
            int whipCount = seath.ComputeTailWhipChain(effectiveTimer, segmentIndices, segmentCount, whipCenters, whipRotations, whipDirs);

            if (slotOffset < whipCount)
            {
                segment.Center = whipCenters[slotOffset];
                segment.rotation = whipRotations[slotOffset];
                segment.spriteDirection = whipDirs[slotOffset];
                segment.velocity = Vector2.Zero;
            }
        }

        // Forward-kinematics solver for the last 5 tail segments (90t curl -> 36t 180-deg whip -> 24t smooth uncurl).
        // Shared by RunTailCrescent (exact tip projectile origin) and TryApplyTailWhipPose (segment transforms).
        private int ComputeTailWhipChain(
            int effectiveTimer,
            Span<int> segmentIndices,
            int segmentCount,
            Span<Vector2> outCenters,
            Span<float> outRotations,
            Span<int> outSpriteDirs)
        {
            if (segmentCount < TailWhipPivotSlot + 2)
            {
                return 0;
            }

            int tailStart = Math.Max(1, segmentCount - TailWhipSegmentCount);
            int activeTailCount = Math.Min(outCenters.Length, segmentCount - tailStart);
            NPC pivot = Main.npc[segmentIndices[tailStart - 1]];

            float rearBaseAngle = MathHelper.WrapAngle(pivot.rotation + MathHelper.PiOver2);
            float whipCenterAngle = lockedAim.ToRotation();
            float whipSign = subPhase == 0 ? 1f : -1f;
            float startSideAngle = MathHelper.WrapAngle(whipCenterAngle - whipSign * MathHelper.PiOver2);
            float endSideAngle = MathHelper.WrapAngle(whipCenterAngle + whipSign * MathHelper.PiOver2);

            float rootAngle;
            float curlPerLink;

            if (effectiveTimer < TailCrescentTellTicks)
            {
                float progress = effectiveTimer / (float)TailCrescentTellTicks;
                float curlEase = 1f - (1f - progress) * (1f - progress);
                float deltaToStart = MathHelper.WrapAngle(startSideAngle - rearBaseAngle);
                rootAngle = MathHelper.WrapAngle(rearBaseAngle + deltaToStart * curlEase);
                curlPerLink = whipSign * 0.34f * curlEase;
            }
            else if (effectiveTimer <= TailCrescentTellTicks + TailCrescentWhipTicks)
            {
                float whipProgress = (effectiveTimer - TailCrescentTellTicks) / (float)TailCrescentWhipTicks;
                float whipEase;
                if (whipProgress < 0.5f)
                {
                    whipEase = 2f * whipProgress * whipProgress;
                }
                else
                {
                    float inverse = 1f - whipProgress;
                    whipEase = 1f - 2f * inverse * inverse;
                }

                rootAngle = MathHelper.WrapAngle(startSideAngle + whipSign * MathHelper.Pi * whipEase);

                float uncoilFromStart = (1f - whipProgress) * (1f - whipProgress);
                float trailingLag = MathF.Sin(whipProgress * MathHelper.Pi);
                curlPerLink = whipSign * (0.34f * uncoilFromStart - 0.24f * trailingLag - 0.10f * whipProgress);
            }
            else
            {
                float settleProgress = MathHelper.Clamp(
                    (effectiveTimer - TailCrescentTellTicks - TailCrescentWhipTicks) / (float)TailCrescentUncurlTicks,
                    0f,
                    1f);
                float settleEase = settleProgress * settleProgress * (3f - 2f * settleProgress);
                float deltaBack = MathHelper.WrapAngle(rearBaseAngle - endSideAngle);
                rootAngle = MathHelper.WrapAngle(endSideAngle + deltaBack * settleEase);
                curlPerLink = whipSign * (-0.10f * (1f - settleEase));
            }

            int body3Type = ModContent.NPCType<SeathTheScalelessBody3>();
            int tailType = ModContent.NPCType<SeathTheScalelessTail>();
            Vector2 prevCenter = pivot.Center;
            // Each joint (pivot->first link, then link->link) may only bend TailWhipMaxBendPerJoint off the previous link.
            float prevLinkAngle = rearBaseAngle;

            for (int k = 0; k < activeTailCount; k++)
            {
                NPC seg = Main.npc[segmentIndices[tailStart + k]];
                float linkDistance = 50f;
                if (seg.type == body3Type || seg.type == tailType)
                {
                    linkDistance = 40f;
                }

                float desiredAngle = rootAngle + curlPerLink * k;
                float maxBend = k >= activeTailCount - TailWhipTipJointCount ? TailWhipMaxBendTipJoint : TailWhipMaxBendPerJoint;
                float jointBend = MathHelper.Clamp(MathHelper.WrapAngle(desiredAngle - prevLinkAngle), -maxBend, maxBend);
                float linkAngle = MathHelper.WrapAngle(prevLinkAngle + jointBend);
                prevLinkAngle = linkAngle;
                Vector2 linkDir = linkAngle.ToRotationVector2();
                Vector2 nextCenter = prevCenter + linkDir * linkDistance;

                outCenters[k] = nextCenter;
                outRotations[k] = (-linkDir).ToRotation() + MathHelper.PiOver2;
                outSpriteDirs[k] = nextCenter.X >= prevCenter.X ? 1 : -1;
                prevCenter = nextCenter;
            }

            return activeTailCount;
        }

        // Walks AIWorm's ai[0] follower chain in head-to-tail order; shared by SawStrafe, TailCrescent, and SeathRamDiveHitbox.
        internal int CollectBodySegments(Span<int> destination)
        {
            int count = 0;
            int nextSegment = (int)NPC.ai[0];
            int guardSteps = 0;

            while (nextSegment > 0 && nextSegment < Main.maxNPCs && count < destination.Length && guardSteps < 24)
            {
                guardSteps++;
                NPC segment = Main.npc[nextSegment];

                if (!segment.active || segment.realLife != NPC.whoAmI)
                {
                    break;
                }

                destination[count] = nextSegment;
                count++;
                nextSegment = (int)segment.ai[0];
            }

            return count;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.SuperHealingPotion;
        }

        // Make Seath take damage as if his whole body were one entity: hitting any segment briefly sets immunity on all others.
        public static void SetImmune(Projectile projectile, NPC hitNPC)
        {
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC currentNPC = Main.npc[i];
                if (currentNPC.type == ModContent.NPCType<SeathTheScalelessHead>()
                    || currentNPC.type == ModContent.NPCType<SeathTheScalelessBody>()
                    || currentNPC.type == ModContent.NPCType<SeathTheScalelessBody2>()
                    || currentNPC.type == ModContent.NPCType<SeathTheScalelessBody3>()
                    || currentNPC.type == ModContent.NPCType<SeathTheScalelessLegs>()
                    || currentNPC.type == ModContent.NPCType<SeathTheScalelessTail>())
                {
                    currentNPC.immune[projectile.owner] = 1;
                }
            }
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            SetImmune(projectile, NPC);
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<SeathBag>()));
            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<DragonEssence>(), 1, 10, 15));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<BequeathedSoul>(), 1, 1, 2));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<BlueTearstoneRing>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<PurgingStone>()));
            npcLoot.Add(notExpertCondition);
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life > 0)
            {
                return;
            }

            // Run death VFX and overlay cleanup in HitEffect so every multiplayer client sees them too.
            UpdateMoonlightOverlay(false, 0f);

            if (Main.dedServ)
            {
                return;
            }

            UsefulFunctions.ScreenShake(NPC.Center, 8f, 20, 900f);

            // 78-dust three-layer crystal dragon death burst: 40 body + 24 sparks/shards + 14 billowing haze.
            for (int i = 0; i < 40; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust deathBody = Dust.NewDustPerfect(
                    NPC.Center + dir * Main.rand.NextFloat(6f, 34f),
                    bodyType,
                    dir * Main.rand.NextFloat(3f, 10.5f),
                    35,
                    default,
                    Main.rand.NextFloat(1.0f, 1.65f));
                deathBody.noGravity = true;
            }

            for (int i = 0; i < 24; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int sparkType = i % 2 == 0 ? DustID.AncientLight : DustID.BlueCrystalShard;
                Dust deathSpark = Dust.NewDustPerfect(
                    NPC.Center + dir * Main.rand.NextFloat(4f, 22f),
                    sparkType,
                    dir * Main.rand.NextFloat(6.5f, 13.5f),
                    15,
                    new Color(220, 250, 255),
                    Main.rand.NextFloat(0.6f, 1.0f));
                deathSpark.noGravity = sparkType == DustID.AncientLight;
            }

            for (int i = 0; i < 14; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust deathHaze = Dust.NewDustPerfect(
                    NPC.Center + dir * Main.rand.NextFloat(8f, 28f),
                    DustID.Cloud,
                    dir * Main.rand.NextFloat(1.2f, 3.8f),
                    150,
                    new Color(175, 228, 255),
                    Main.rand.NextFloat(0.6f, 0.82f));
                deathHaze.fadeIn = Main.rand.NextFloat(1.4f, 1.75f);
                deathHaze.noGravity = true;
            }
        }

        public override void OnKill()
        {
            UpdateMoonlightOverlay(false, 0f);

            if (!Main.dedServ)
            {
                Gore.NewGore(NPC.GetSource_Death(), NPC.Center, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Seath the Scaleless Head Gore").Type, 1f);
            }
        }

        public static Texture2D texture;
        private static Asset<Effect> crystalShellEffect;
        private static Asset<Texture2D> crystalShellNoise;

        public static void SeathInvulnerableEffect(NPC npc, SpriteBatch spriteBatch, ref Texture2D segmentTexture, float scale = 1.5f)
        {
            if (Main.dedServ || !npc.dontTakeDamage)
            {
                return;
            }

            if (segmentTexture == null || segmentTexture.IsDisposed)
            {
                segmentTexture = (Texture2D)ModContent.Request<Texture2D>(npc.ModNPC.Texture);
            }

            SpriteEffects effects = npc.spriteDirection < 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            Rectangle sourceRectangle = new Rectangle(0, 0, segmentTexture.Width, segmentTexture.Height);
            Vector2 origin = sourceRectangle.Size() / 2f;

#pragma warning disable CS0162
            if (UseCrystalShellShader)
            {
                // New faceted crystal barrier shell (Effects/SeathCrystalShell.fx).
                crystalShellEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathCrystalShell", AssetRequestMode.ImmediateLoad);
                crystalShellNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/VoronoiNoise", AssetRequestMode.ImmediateLoad);

                float time = Main.GlobalTimeWrappedHourly;
                float sweepPhase = (time * 0.28f) % 1f;
                Vector2 texSize = segmentTexture.Size();
                Vector2 blocks = texSize * npc.scale * 0.5f;

                Effect effect = crystalShellEffect.Value;
                effect.CurrentTechnique = effect.Techniques["SeathCrystalShell"];
                GraphicsDevice device = Main.instance.GraphicsDevice;
                Texture oldTexture = device.Textures[1];
                SamplerState oldSampler = device.SamplerStates[1];

                spriteBatch.End();
                spriteBatch.Begin(
                    SpriteSortMode.Immediate,
                    BlendState.AlphaBlend,
                    SamplerState.PointClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    Main.GameViewMatrix.TransformationMatrix);

                try
                {
                    device.Textures[1] = crystalShellNoise.Value;
                    device.SamplerStates[1] = SamplerState.LinearWrap;

                    effect.Parameters["DarkColor"].SetValue(new Color(34, 68, 138).ToVector3());
                    effect.Parameters["MidColor"].SetValue(new Color(108, 218, 250).ToVector3());
                    effect.Parameters["CoreColor"].SetValue(new Color(238, 252, 255).ToVector3());
                    effect.Parameters["Opacity"].SetValue(0.86f);
                    effect.Parameters["TexelStep"].SetValue(new Vector2(2f / texSize.X, 2f / texSize.Y));
                    effect.Parameters["ScrollUV"].SetValue(new Vector4(time * 0.04f, -time * 0.03f, -time * 0.06f, time * 0.05f));
                    effect.Parameters["SweepPhase"].SetValue(sweepPhase);
                    effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
                    effect.CurrentTechnique.Passes[0].Apply();

                    spriteBatch.Draw(segmentTexture, npc.Center - Main.screenPosition, sourceRectangle, Color.White, npc.rotation, origin, npc.scale, effects, 0f);
                }
                finally
                {
                    device.Textures[1] = oldTexture;
                    device.SamplerStates[1] = oldSampler;
                    spriteBatch.End();
                    spriteBatch.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        Main.DefaultSamplerState,
                        DepthStencilState.None,
                        Main.Rasterizer,
                        null,
                        Main.GameViewMatrix.TransformationMatrix);
                }

                return;
            }

            // Legacy LivingOceanDye additive overlay (inactive while UseCrystalShellShader is true; kept side-by-side for easy revert).
            spriteBatch.End();
            spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.Additive,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            ArmorShaderData data = GameShaders.Armor.GetSecondaryShader((byte)GameShaders.Armor.GetShaderIdFromItemId(ItemID.LivingOceanDye), Main.LocalPlayer);
            data.Apply(null);

            spriteBatch.Draw(segmentTexture, npc.Center - Main.screenPosition, sourceRectangle, Color.White, npc.rotation, origin, scale, effects, 0f);

            // Restore the game's default sampler and rasterizer so subsequent sprites stay crisp pixel art.
            spriteBatch.End();
            spriteBatch.Begin(
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                Main.DefaultSamplerState,
                DepthStencilState.None,
                Main.Rasterizer,
                null,
                Main.GameViewMatrix.TransformationMatrix);
#pragma warning restore CS0162
        }

        // Draws any Seath segment using true tile lighting (with a cool pale-crystal ambient floor) instead of vanilla's
        // drawColor, which Hunter Potion / Watchful shields clamp to solid crimson red (255, 50, 50) in dark cave tiles.
        public override void DrawBehind(int index)
        {
            // Terraria rebuilds the NPC draw lists each render, even when simulation ticks are paused.
            ramAuraDrawn = false;
        }

        public static bool DrawSeathSegment(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, float drawOffsetY)
        {
            NPC head = npc;
            if (npc.realLife >= 0 && npc.realLife < Main.maxNPCs)
            {
                head = Main.npc[npc.realLife];
            }

            // The first visible piece paints all outlines behind the artwork, even if the head is offscreen.
            // Normal sprite draws then cover the blue at every overlap without changing wing or shell layering.
            if (head.active && head.ModNPC is SeathTheScalelessHead seath && !seath.ramAuraDrawn && seath.IsUnblockableRamDive)
            {
                seath.ramAuraDrawn = true;
                DrawSegmentLayer(head, spriteBatch, screenPos, seath.DrawOffsetY, auraOnly: true);

                Span<int> segmentIndices = stackalloc int[12];
                int segmentCount = seath.CollectBodySegments(segmentIndices);
                for (int i = 0; i < segmentCount; i++)
                {
                    NPC segment = Main.npc[segmentIndices[i]];
                    DrawSegmentLayer(segment, spriteBatch, screenPos, segment.ModNPC.DrawOffsetY, auraOnly: true);
                }
            }

            DrawSegmentLayer(npc, spriteBatch, screenPos, drawOffsetY, auraOnly: false);
            return false;
        }

        private static void DrawSegmentLayer(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, float drawOffsetY, bool auraOnly)
        {
            Main.instance.LoadNPC(npc.type);
            Texture2D segmentTexture = Terraria.GameContent.TextureAssets.Npc[npc.type].Value;
            Rectangle sourceRectangle = npc.frame;
            if (sourceRectangle.Width <= 0 || sourceRectangle.Height <= 0)
            {
                sourceRectangle = new Rectangle(0, 0, segmentTexture.Width, segmentTexture.Height);
            }

            Vector2 origin = sourceRectangle.Size() * 0.5f;
            Vector2 drawPos = new Vector2(
                npc.Center.X - screenPos.X,
                npc.position.Y - screenPos.Y + npc.height - sourceRectangle.Height * npc.scale + 4f + origin.Y * npc.scale + drawOffsetY + npc.gfxOffY);

            SpriteEffects effects = npc.spriteDirection < 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;

            if (auraOnly)
            {
                AttackTelegraphDraw.DrawUnblockableWeaponAura(
                    spriteBatch,
                    segmentTexture,
                    drawPos,
                    sourceRectangle,
                    npc.rotation,
                    origin,
                    npc.scale,
                    effects,
                    glowColor: new Vector3(0.08f, 0.52f, 1.0f),
                    coreColor: new Vector3(0.76f, 0.95f, 1.0f));
                return;
            }

            Color tileLight = Lighting.GetColor(npc.Center.ToTileCoordinates());
            Color finalColor = new Color(
                Math.Max(tileLight.R, (byte)115),
                Math.Max(tileLight.G, (byte)130),
                Math.Max(tileLight.B, (byte)150),
                255) * npc.Opacity;

            spriteBatch.Draw(segmentTexture, drawPos, sourceRectangle, finalColor, npc.rotation, origin, npc.scale, effects, 0f);
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            return DrawSeathSegment(NPC, spriteBatch, screenPos, DrawOffsetY);
        }

        public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            SeathInvulnerableEffect(NPC, spriteBatch, ref texture, 1.1f);
        }
    }
}
