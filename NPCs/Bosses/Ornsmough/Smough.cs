using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Armor;
using tsorcRevamp.Content.Items.Weapons.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Ornsmough
{
    /// <summary>
    /// Smough: slow great hammer. Overhead Execution, Wide and Back Sweep, Executioner's Bound, Spiked Charge and Rubble Heave,
    /// with Grinding Spin answering repeated roll-throughs. As Super Smough (Ornstein fell first) every hammer impact throws
    /// floor lightning and he adds Thunder Execution, Storm Bound, Charged Sweep and Rubble Eruption. Quake Slam is his anti-air:
    /// a slam that weighs down everyone within 100 tiles. Super Smough also uses it on grounded players.
    /// </summary>
    [AutoloadBossHead]
    public class Smough : WardenPuppet
    {
        protected override string InvaderTitle => "Executioner Smough";
        protected override string DespawnFlavorText => LangUtils.GetTextValue("NPCs.Smough.DespawnHandler");

        // ── Loadout ──────────────────────────────────────────────────────────────
        protected override int HeadArmorItemType => ModContent.ItemType<SmoughHelmet>();
        protected override int BodyArmorItemType => ModContent.ItemType<SmoughArmor>();
        protected override int LegsArmorItemType => ModContent.ItemType<SmoughGreaves>();
        protected override int MeleeWeaponItemType => ModContent.ItemType<SmoughGreatHammer>();

        // ── Damage (Expert, before defense) ──────────────────────────────────────
        public const int LightExpert = 200;
        public const int SuperLightExpert = 230;
        public const int BoundExpert = 240;
        public const int ChargeExpert = 220;
        public const int WaveExpert = 120;
        public const int CrawlerExpert = 130;
        public const int RockExpert = 140;
        public const int StrikeExpert = 160;
        public const int RingExpert = 150;
        public const int CrescentExpert = 150;

        protected override int MeleeDamage
        {
            get
            {
                if (Empowered)
                {
                    return ResolveMeleeDamage(SuperLightExpert);
                }

                return ResolveMeleeDamage(LightExpert);
            }
        }

        // ── Life (Master = authored x 1.275: 120k and 160k removed per kill) ───────
        // Paired with Ornstein's pools so either kill order removes the same ~204k in Expert. Doubled from 47059 / 62745 on 2026-11-30.
        public const int AuthoredLife = 94118;
        public const int SuperAuthoredLife = 125490;
        protected override int PairedAuthoredLife => AuthoredLife;
        public override int EmpoweredAuthoredLife => SuperAuthoredLife;
        protected override int EmpoweredDefense => 60;
        protected override float EmpoweredPoise => 260f;
        protected override float EmpoweredKnockbackResist => 0.03f;

        // ── Hammer geometry: 66x80 item sprite, butt (0,79), head centroid (42,23) ──
        public const float HammerDrawScale = 1.15f;
        private const float ReachPerBodyScale = 121f / PairedScale; // 85px grip to head at 1.35, 94px at 1.5
        private const float HammerGripFromButt = 0.22f;
        private static readonly Vector2 HammerButt = new Vector2(0f, 79f);
        private static readonly Vector2 HammerHead = new Vector2(42f, 23f);
        private static readonly Vector2 HammerSize = new Vector2(66f, 80f);

        protected override WeaponArchetype MeleeArchetype => WeaponArchetype.Hammer;
        protected override Vector2 MeleeHandleNorm => Vector2.Lerp(HammerButt, HammerHead, HammerGripFromButt) / HammerSize;
        protected override float MeleeWeaponDrawScale => HammerDrawScale;
        protected override float ComboReachBase => ReachPerBodyScale * BodyScale;
        protected override float MeleeBladeWidth => 24f;
        protected override float MeleeRange => 90f;
        protected override float StabRange => 160f;
        protected override float MeleeEngageRange => 130f;
        protected override float TwoHandedBackGripOffset => -12f;
        protected override Color MeleeTelegraphFlashColor => new Color(255, 190, 110);

        private float HammerReach => ComboReachBase * 0.7f;

        // ── Movement ─────────────────────────────────────────────────────────────
        protected override float TopSpeed => Empowered ? 1.85f : 1.6f;
        protected override float Acceleration => 0.1f;
        protected override float RunDistance => 99999f;
        protected override float ComboTelegraphAdvanceSpeedMult => 0.8f;
        protected override float ComboTelegraphAdvanceStopDistance => 60f;

        // ── Combos ───────────────────────────────────────────────────────────────
        private const string ExecutionName = "Overhead Execution";
        private const string ThunderExecutionName = "Thunder Execution";
        private const string WideSweepName = "Wide Sweep";
        private const string ChargedSweepName = "Charged Sweep";
        private const string GrindingSpinName = "Grinding Spin";

        protected override MeleeCombo[] MeleeComboPoolOverride => SmoughCombos;

        private static MeleeComboStep SpinStep()
        {
            return new MeleeComboStep
            {
                Motion = ComboMotion.Spin,
                TelegraphTicks = 30,
                AttackTicks = 40,
                DamageMult = 1f,
                ReachMult = 1.65f, // 140px radius at 1.35, 155px at 1.5 with the body scale
                ForwardPushMult = 0.8f,
                EaseOutTicks = 10,
            };
        }

        /*
         * Timing sheet (attack-timing-design §3). On-screen tell = authored (multiplier 1).
         * Every step is live for its whole swing; rolling is judged by how long the moving hammer overlaps the player.
         * Overhead Execution: tell 46 | GroundSlam -1.62 -> 2.0 (207 deg), 12/40 k6, live 52t, impact tick 12 | recovery 55
         * Thunder Execution:  the same strike with marching sky strikes inside a 75t recovery
         * Wide -> Back Sweep: tell 36 | Overhead -1.45 -> 2.2, Underhand 2.2 -> -1.45 (shared joint, 209 deg each), 10/40 k7,
         *                     live 50t, 18t pause -> second swing only on a hit or in range | recovery 30
         * Grinding Spin:      tell 30 | eased spin live 40t, deliberately not rollable in place | recovery 50
         */
        private static readonly MeleeCombo[] SmoughCombos = new[]
        {
            new MeleeCombo
            {
                Name = ExecutionName, BaseWeight = 100, Preferred = ComboRangeBand.Any, InitialFlashColor = Color.OrangeRed,
                RecoveryTicks = 55, HeavyCommit = true, HyperArmor = true, MoveBrake = 0.25f,
                Steps = new[] { WeightedStep(ComboMotion.GroundSlam, 46, 12, 40, 6f, 0, 1.3f, 1f, 70f) }
            },
            new MeleeCombo
            {
                Name = ThunderExecutionName, BaseWeight = 100, Preferred = ComboRangeBand.Any, InitialFlashColor = Color.LightCyan,
                RecoveryTicks = 75, HeavyCommit = true, HyperArmor = true, MoveBrake = 0.25f,
                Steps = new[] { WeightedStep(ComboMotion.GroundSlam, 46, 12, 40, 6f, 0, 1.3f, 1f, 70f) }
            },
            new MeleeCombo
            {
                Name = WideSweepName, BaseWeight = 100, Preferred = ComboRangeBand.Any, InitialFlashColor = Color.Gold,
                RecoveryTicks = 30, MoveBrake = 0.1f,
                Steps = new[]
                {
                    WeightedStep(ComboMotion.OverheadArc, 36, 10, 40, 7f, 18, 1f, 1.05f, 60f),
                    WeightedStep(ComboMotion.UnderhandArc, 0, 10, 40, 7f, 0, 1f, 1.05f, 40f),
                }
            },
            new MeleeCombo
            {
                Name = ChargedSweepName, BaseWeight = 100, Preferred = ComboRangeBand.Any, InitialFlashColor = Color.LightCyan,
                RecoveryTicks = 30, MoveBrake = 0.1f,
                Steps = new[]
                {
                    WeightedStep(ComboMotion.OverheadArc, 36, 10, 40, 7f, 18, 1f, 1.05f, 60f),
                    WeightedStep(ComboMotion.UnderhandArc, 0, 10, 40, 7f, 0, 1f, 1.05f, 40f),
                }
            },
            new MeleeCombo
            {
                Name = GrindingSpinName, BaseWeight = 100, Preferred = ComboRangeBand.Any, InitialFlashColor = Color.White,
                RecoveryTicks = 50, HyperArmor = true, MoveBrake = 0f,
                Steps = new[] { SpinStep() }
            },
        };

        protected override void ModifyMeleeArcEndpoints(ComboMotion motion, ref float a0, ref float a1)
        {
            switch (motion)
            {
                case ComboMotion.GroundSlam:
                    a0 = -1.62f;
                    a1 = 2.0f;
                    break;
                case ComboMotion.OverheadArc:
                    a0 = -1.45f;
                    a1 = 2.2f;
                    break;
                case ComboMotion.UnderhandArc:
                    a0 = 2.2f;
                    a1 = -1.45f;
                    break;
            }
        }

        protected override Color SwingArcBodyColor => new Color(230, 150, 60);
        protected override Color SwingArcCoreColor => new Color(255, 225, 160);
        protected override Color SwingArcDarkColor => new Color(80, 40, 12);

        protected override float MeleeStrikeRange(WardenMove move)
        {
            switch (move)
            {
                case WardenMove.OverheadExecution:
                case WardenMove.ThunderExecution:
                    return 160f;
                case WardenMove.WideSweep:
                    return 200f;
                case WardenMove.ChargedSweep:
                    return 220f;
                case WardenMove.GrindingSpin:
                    return ReactiveRange;
                case WardenMove.QuakeSlam:
                    return WardenLightning.QuakeRadius; // swung where he stands, never walked in
                default:
                    return 0f;
            }
        }

        protected override bool IsFlankerCard(WardenMove move)
        {
            return move == WardenMove.RubbleHeave || move == WardenMove.SpikedCharge;
        }

        protected override string ComboNameFor(WardenMove move)
        {
            switch (move)
            {
                case WardenMove.QuakeSlam:
                    return Empowered ? ThunderExecutionName : ExecutionName;
                case WardenMove.OverheadExecution:
                    return ExecutionName;
                case WardenMove.ThunderExecution:
                    return ThunderExecutionName;
                case WardenMove.WideSweep:
                    return WideSweepName;
                case WardenMove.ChargedSweep:
                    return ChargedSweepName;
                case WardenMove.GrindingSpin:
                    return GrindingSpinName;
                default:
                    return null;
            }
        }

        protected override bool ShouldContinueMeleeCombo(string comboName, int nextStepIndex, Player target, bool previousStepHit)
        {
            float gapInFront = (target.Center.X - NPC.Center.X) * NPC.direction;
            bool inFront = gapInFront >= 0f;
            float distance = NPC.Distance(target.Center);

            if (comboName == WideSweepName)
            {
                return previousStepHit || (inFront && distance <= 220f);
            }

            if (comboName == ChargedSweepName)
            {
                return previousStepHit || (inFront && distance <= 400f);
            }

            return true;
        }

        protected override void OnMeleeComboTelegraphTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            base.OnMeleeComboTelegraphTick(combo, step, elapsed, total);

            if (combo.Name == GrindingSpinName && elapsed == 0)
            {
                SoundEngine.PlaySound(SoundID.Item71 with { Pitch = -0.4f }, NPC.Center);
            }

            if (CurrentMove == WardenMove.QuakeSlam)
            {
                TickQuakeTell(elapsed);
            }

            if (Main.dedServ)
            {
                return;
            }

            if (combo.Name == ThunderExecutionName && elapsed >= 10)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 head = WeaponPoint(HammerReach);
                    Vector2 from = head + Main.rand.NextVector2CircularEdge(36f, 36f);
                    Dust gather = Dust.NewDustPerfect(from, DustID.Electric, (head - from) * 0.13f, 60, default, 1f);
                    gather.noGravity = true;
                }
            }
        }

        protected override void OnMeleeComboAttackTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            base.OnMeleeComboAttackTick(combo, step, elapsed, total);

            if (elapsed != step.EaseInTicks)
            {
                return;
            }

            if (step.Motion == ComboMotion.GroundSlam)
            {
                OnSlamImpact(combo.Name == ThunderExecutionName);
                return;
            }

            if (combo.Name == ChargedSweepName)
            {
                Vector2 chest = NPC.Center + new Vector2(NPC.direction * 30f, -6f);
                SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.45f, Pitch = 0.2f }, chest);
                WardenLightning.Spawn(NPC.GetSource_FromThis(), chest, new Vector2(NPC.direction * 12f, 0f), WardenBoltMode.Crescent, CrescentExpert, 400f);
            }
        }

        // ── Impacts ──────────────────────────────────────────────────────────────
        private const float NormalSlamShake = 8f;
        private const int MarchStepTicks = 18;
        private const int MarchMarkTicks = 30;
        private const int MarchSteps = 3;
        private const int MarchTileSpacing = 4;
        private int _marchTimer = -1;
        private Vector2 _marchOrigin;

        private void OnSlamImpact(bool thunder)
        {
            bool quake = CurrentMove == WardenMove.QuakeSlam;
            Vector2 headPoint = WeaponPoint(HammerReach);

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack, NPC.Bottom);
                if (!quake)
                {
                    UsefulFunctions.ScreenShake(NPC.Bottom, NormalSlamShake, 16, distanceFalloff: 1600f);
                }

                SpawnSlamDust(new Vector2(headPoint.X, NPC.Bottom.Y - 4f));
            }

            if (!IsServerSide)
            {
                return;
            }

            ThrowImpactWaves(headPoint.X);

            if (quake)
            {
                // The floor heaves out to QuakeWaveTiles each way: a harmless wave that shows the slam was not an ordinary one.
                StartAntiAirCooldown();
                WardenLightning.Spawn(NPC.GetSource_FromThis(), NPC.Bottom, Vector2.Zero, WardenBoltMode.QuakePulse, 0, NPC.Bottom.Y, NPC.Center.X);
                WardenLightning.SpawnGroundWavePair(NPC.GetSource_FromThis(), headPoint.X, NPC.Bottom.Y - 8f, QuakeWaveSpeed, QuakeWaveTiles, 0, 0);
            }

            if (thunder)
            {
                _marchOrigin = new Vector2(headPoint.X, NPC.Bottom.Y - 8f);
                _marchTimer = 0;
            }
        }

        // Under the hammer head and under a Bound landing: 38 chunks of brick, 18 fast grit sparks, 12 billows of dust.
        private static void SpawnSlamDust(Vector2 impact)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 38; i++)
            {
                int chunkType = i % 3 == 0 ? DustID.Stone : DustID.Lihzahrd;
                float offsetX = Main.rand.NextFloat(-70f, 70f);
                Vector2 chunkVelocity = new Vector2(offsetX * 0.05f, -Main.rand.NextFloat(1.5f, 6.5f));
                Dust.NewDustPerfect(impact + new Vector2(offsetX, 0f), chunkType, chunkVelocity, 20, default, Main.rand.NextFloat(1f, 1.5f));
            }

            for (int i = 0; i < 18; i++)
            {
                Vector2 gritVelocity = new Vector2(Main.rand.NextFloat(-8f, 8f), -Main.rand.NextFloat(2f, 8f));
                Dust grit = Dust.NewDustPerfect(impact, DustID.GoldFlame, gritVelocity, 10, default, Main.rand.NextFloat(0.6f, 0.95f));
                grit.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 hazeVelocity = new Vector2(Main.rand.NextFloat(-2.4f, 2.4f), -Main.rand.NextFloat(0.3f, 1.4f));
                Dust haze = Dust.NewDustPerfect(impact + new Vector2(Main.rand.NextFloat(-50f, 50f), 0f), DustID.Smoke, hazeVelocity, 120, new Color(122, 92, 64), Main.rand.NextFloat(0.6f, 0.85f));
                haze.fadeIn = Main.rand.NextFloat(1.4f, 1.7f);
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        // Phase one: the floor heaves outward, short and jumpable. Super Smough: lightning runs along a longer, higher heave.
        private void ThrowImpactWaves(float originX)
        {
            IEntitySource source = NPC.GetSource_FromThis();
            if (Empowered)
            {
                WardenLightning.SpawnGroundWavePair(source, originX, NPC.Bottom.Y - 8f, 9f, 24, 12, 0);
                WardenLightning.SpawnCrawlerPair(source, originX, NPC.Bottom.Y - 8f, 9f, 24, 12, CrawlerExpert);
            }
            else
            {
                WardenLightning.SpawnGroundWavePair(source, originX, NPC.Bottom.Y - 8f, 5f, 6, 8, WaveExpert);
            }
        }

        protected override void TickBossServerTimers()
        {
            if (_tandemTimer > 0)
            {
                _tandemTimer--;
            }

            if (_marchTimer < 0)
            {
                return;
            }

            bool markTick = _marchTimer % MarchStepTicks == 0;
            int stepIndex = _marchTimer / MarchStepTicks;
            if (markTick && stepIndex < MarchSteps)
            {
                float offset = (stepIndex + 1) * MarchTileSpacing * 16f;
                IEntitySource source = NPC.GetSource_FromThis();
                WardenLightning.SpawnSkyStrike(source, _marchOrigin.X - offset, _marchOrigin.Y, MarchMarkTicks, 2, StrikeExpert);
                WardenLightning.SpawnSkyStrike(source, _marchOrigin.X + offset, _marchOrigin.Y, MarchMarkTicks, 2, StrikeExpert);
            }

            _marchTimer++;
            if (_marchTimer >= MarchSteps * MarchStepTicks)
            {
                _marchTimer = -1;
            }
        }

        // ── Quake Slam (anti-air) ────────────────────────────────────────────────
        private const float QuakeWaveSpeed = 14f;
        private const int QuakeWaveTiles = 50;

        // A jump of 10 tiles is enough, 7 for Super Smough, and he answers again sooner: 7s, or 5s in phase two.
        protected override float AntiAirRise => Empowered ? 7f * 16f : 10f * 16f;
        protected override int AntiAirCooldownTicks => Empowered ? 300 : 420;

        protected override void StartAntiAir(List<int> highPlayers)
        {
            StartMove(WardenMove.QuakeSlam);
        }

        private void TickQuakeTell(int elapsed)
        {
            if (Main.dedServ)
            {
                return;
            }

            if (elapsed == 0)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.7f, Pitch = -0.4f }, NPC.Center);
            }

            Vector2 head = WeaponPoint(HammerReach);
            Dust glow = Dust.NewDustPerfect(head + Main.rand.NextVector2Circular(14f, 14f), DustID.OrangeTorch, Vector2.Zero, 0, default, 1.4f);
            glow.noGravity = true;

            for (int i = 0; i < 3; i++)
            {
                int dustType = i == 0 ? DustID.GoldFlame : DustID.Stone;
                Vector2 floorPoint = new Vector2(NPC.Center.X + Main.rand.NextFloat(-70f, 70f), NPC.Bottom.Y - 2f);
                Dust rising = Dust.NewDustPerfect(floorPoint, dustType, new Vector2(0f, Main.rand.NextFloat(-4f, -1.5f)), 0, default, 1.1f);
                rising.noGravity = true;
            }

            // The warning reaches everyone the slam will: rubble trickling down from above and shadow sinking onto them.
            Player local = Main.LocalPlayer;
            bool localInReach = local.active && !local.dead && NPC.Distance(local.Center) <= WardenLightning.QuakeRadius;
            if (localInReach)
            {
                Vector2 rubblePoint = local.Center + new Vector2(Main.rand.NextFloat(-120f, 120f), -Main.rand.NextFloat(160f, 280f));
                Dust.NewDustPerfect(rubblePoint, DustID.Stone, new Vector2(0f, Main.rand.NextFloat(3f, 6f)), 0, default, 1.1f);

                for (int i = 0; i < 2; i++)
                {
                    Vector2 shadePoint = local.Top + new Vector2(Main.rand.NextFloat(-22f, 22f), -Main.rand.NextFloat(20f, 60f));
                    Dust shade = Dust.NewDustPerfect(shadePoint, DustID.Shadowflame, new Vector2(0f, Main.rand.NextFloat(2f, 3.5f)), 40, default, Main.rand.NextFloat(0.9f, 1.25f));
                    shade.noGravity = true;
                }
            }
        }

        // ── Selection ────────────────────────────────────────────────────────────
        protected override WardenMove FlankerMove => WardenMove.RubbleHeave;
        protected override WardenMove RegroupMove => WardenMove.ExecutionersBound;
        protected override WardenMove ReactiveMove => WardenMove.GrindingSpin;
        protected override int ReactiveCrossings => 2;
        protected override int ReactiveWindowTicks => 180;
        protected override float ReactiveRange => 160f;

        private int _tandemTimer = 900;

        protected override void FillBag(List<WardenMove> cards)
        {
            if (!Empowered)
            {
                cards.AddRange(new[]
                {
                    WardenMove.OverheadExecution, WardenMove.OverheadExecution, WardenMove.OverheadExecution, WardenMove.OverheadExecution,
                    WardenMove.WideSweep, WardenMove.WideSweep, WardenMove.WideSweep,
                    WardenMove.ExecutionersBound, WardenMove.ExecutionersBound,
                    WardenMove.SpikedCharge,
                    WardenMove.RubbleHeave, WardenMove.RubbleHeave,
                });
                return;
            }

            cards.AddRange(new[]
            {
                WardenMove.OverheadExecution, WardenMove.OverheadExecution, WardenMove.OverheadExecution,
                WardenMove.ThunderExecution, WardenMove.ThunderExecution,
                WardenMove.WideSweep,
                WardenMove.ChargedSweep, WardenMove.ChargedSweep,
                WardenMove.ExecutionersBound,
                WardenMove.StormBound, WardenMove.StormBound,
                WardenMove.SpikedCharge,
                WardenMove.RubbleHeave, WardenMove.RubbleHeave, WardenMove.RubbleHeave,
                WardenMove.RubbleEruption, WardenMove.RubbleEruption,
                WardenMove.QuakeSlam, WardenMove.QuakeSlam,
            });
        }

        protected override bool IsMoveEligible(WardenMove move, float distance, float rise, bool clearLine)
        {
            bool grounded = rise <= 64f;

            switch (move)
            {
                case WardenMove.OverheadExecution:
                case WardenMove.ThunderExecution:
                case WardenMove.WideSweep:
                case WardenMove.ChargedSweep:
                    return grounded && distance <= MeleeStrikeRange(move) + MeleeApproachRange;
                case WardenMove.ExecutionersBound:
                    return clearLine && distance >= 240f && distance <= 720f && BoundPathClear();
                case WardenMove.StormBound:
                    return clearLine && distance >= 260f && distance <= 760f && BoundPathClear();
                case WardenMove.SpikedCharge:
                    return grounded && clearLine && distance >= 300f && distance <= 900f;
                case WardenMove.RubbleHeave:
                    return clearLine && distance >= 280f && distance <= 900f;
                case WardenMove.RubbleEruption:
                    return Empowered && distance <= EruptionMaxRange;
                case WardenMove.QuakeSlam:
                    return Empowered && AntiAirReady && distance <= WardenLightning.QuakeRadius;
                default:
                    return false;
            }
        }

        // Every 900-1,200t the presser opens a tandem; the live-window lock still spaces the two strikes.
        protected override void TryStartTandem(WardenPuppet partner, Player target)
        {
            bool partnerFree = partner.CurrentMove == WardenMove.None;
            if (_tandemTimer > 0 || !partnerFree || !(partner is Ornstein ornstein))
            {
                return;
            }

            float distance = NPC.Distance(target.Center);
            float rise = NPC.Bottom.Y - target.Bottom.Y;
            bool clearLine = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);

            bool slamInReach = distance <= MeleeStrikeRange(WardenMove.OverheadExecution);
            if (slamInReach && IsMoveEligible(WardenMove.OverheadExecution, distance, rise, clearLine))
            {
                // Anvil & Spark: Ornstein's tell starts at slam + 20, so his dash is live 32t after the slam window ends.
                const int SlamTellTicks = 46;
                const int PincerAfterSlamTicks = 20;
                StartMove(WardenMove.OverheadExecution);
                ornstein.QueueTandemPincer(SlamTellTicks + PincerAfterSlamTicks);
                _tandemTimer = Main.rand.Next(900, 1201);
            }
            else if (IsMoveEligible(WardenMove.ExecutionersBound, distance, rise, clearLine))
            {
                // Twin Bound: Ornstein's plunge starts late enough to land about 36t after Smough does.
                const int PlungeStartDelayTicks = 60;
                StartMove(WardenMove.ExecutionersBound);
                ornstein.QueueTandemPlunge(PlungeStartDelayTicks);
                _tandemTimer = Main.rand.Next(900, 1201);
            }
        }

        // ── Custom moves ─────────────────────────────────────────────────────────
        private const byte BoundTell = 0;
        private const byte BoundFlight = 1;
        private const byte BoundRecover = 2;
        private const int BoundTellTicks = 34;
        private const int BoundAirTicks = 52;
        private const int BoundRecoveryTicks = 60;
        private const float BoundApexHeight = 150f;
        private const int BoundSwingTicks = 10;
        private const float BoundDiskRadius = 90f;
        private const int BoundDiskLiveTicks = 8;
        private const float StormRingReach = 1200f;

        private const byte ChargeTell = 0;
        private const byte ChargeRun = 1;
        private const byte ChargeUppercut = 2;
        private const byte ChargeRecover = 3;
        private const int ChargeTellTicks = 40;
        private const int ChargeMaxRunTicks = 150;
        private const float ChargeAcceleration = 0.24f;
        private const float ChargeUppercutRange = 120f;
        private const int ChargeUppercutTicks = 16;
        private const int ChargeRecoveryTicks = 45;
        private const int ChargeBonkRecoveryTicks = 70;
        private const int ChargeHitRefreshTicks = 45;

        private const int HeaveTellTicks = 40;
        private const int HeaveCommitTick = 27;
        private const int HeaveRockSpacing = 6;
        private const int HeaveRecoveryTicks = 30;
        private const float RockGravity = 0.25f;
        private static readonly float[] HeaveOffsets = { -60f, 0f, 60f, 120f, 180f };

        /*
         * Rubble Eruption (phase two): three slams 90t apart, each throwing 8 charged rocks, 4 a side, in tall arcs.
         *   Slams at t40, t130 and t220. After each the hammer stays down 24t, rises over 34t and waits overhead; the gold flash
         *   comes 13t before the next one.
         *   Rocks peak 20 to 32 tiles up (less under a ceiling) and come down about 100 to 130t later on their gold marks, so one
         *   slam's rocks land around the next slam. Each slam rolls its own distances and heights on the server.
         * Counter: step off the marks and jump the floor lightning. Recovery 55t after the last slam.
         */
        private const int EruptionSlams = 3;
        private const int EruptionSlamSpacing = 90;
        private const int EruptionHeldTicks = 24;
        private const int EruptionRaiseTicks = 34;
        private const int EruptionDropTicks = 9;
        private const int EruptionFlashTicks = 13;
        private const int EruptionRecoveryTicks = 55;
        private const int EruptionRocksPerSide = 4;
        private const float EruptionMaxRange = 1000f;
        private const float EruptionImpactReach = 56f;
        private const float EruptionFirstTiles = 7f;
        private const float EruptionSpacingTiles = 8f;
        private const float EruptionJitterTiles = 3f;
        private const float EruptionMinApexTiles = 20f;
        private const float EruptionMaxApexTiles = 32f;

        private float CarryRaised => -1.62f;
        private float SlamImpactRotation => 2.0f;
        private float ChargeTopSpeed => Empowered ? 8f : 7f;

        protected override bool CustomAttackCommitted
        {
            get
            {
                if (base.CustomAttackCommitted)
                {
                    return true;
                }

                switch (CurrentMove)
                {
                    case WardenMove.ExecutionersBound:
                    case WardenMove.StormBound:
                        return MoveStage != BoundRecover;
                    case WardenMove.SpikedCharge:
                        return MoveStage != ChargeRecover;
                    case WardenMove.RubbleHeave:
                        return MoveStage == 0 && MoveTicks >= HeaveCommitTick;
                    case WardenMove.RubbleEruption:
                        return MoveStage == 0 && EruptionTicksToSlam <= EruptionFlashTicks;
                    default:
                        return false;
                }
            }
        }

        protected override void TickBossMove(Player target, bool server)
        {
            switch (CurrentMove)
            {
                case WardenMove.ExecutionersBound:
                case WardenMove.StormBound:
                    TickBound(target, server);
                    break;
                case WardenMove.SpikedCharge:
                    TickCharge(target, server);
                    break;
                case WardenMove.RubbleHeave:
                    TickHeave(target, server);
                    break;
                case WardenMove.RubbleEruption:
                    TickEruption(target, server);
                    break;
                default:
                    if (server)
                    {
                        EndMove();
                    }
                    break;
            }
        }

        private float FloorUnder(float worldX, float aroundY)
        {
            if (PuppetGroundDustWave.TryFindGroundY(worldX, aroundY, out float groundY))
            {
                return groundY;
            }

            return aroundY;
        }

        /// <summary>Samples the parabola TickBound flies (same chord, apex and landing point) and checks the body fits along it,
        /// so a low ceiling or a wall between the two never picks a Bound that would stop short.</summary>
        private bool BoundPathClear()
        {
            Player target = TargetPlayer;
            Vector2 startBottom = NPC.Bottom;
            Vector2 landingBottom = new Vector2(target.Center.X, FloorUnder(target.Center.X, target.Bottom.Y));
            float apexLift = Math.Max(BoundApexHeight, startBottom.Y - landingBottom.Y + 96f);
            Vector2 halfHeight = new Vector2(0f, NPC.height * 0.5f + 2f);

            const int Samples = 8;
            Vector2[] centers = new Vector2[Samples + 1];
            for (int i = 0; i <= Samples; i++)
            {
                float progress = i / (float)Samples;
                Vector2 chord = Vector2.Lerp(startBottom, landingBottom, progress);
                float arc = 4f * apexLift * progress * (1f - progress);
                centers[i] = chord - new Vector2(0f, arc) - halfHeight;
            }

            return BodyPathClear(centers);
        }

        private void TickBound(Player target, bool server)
        {
            switch (MoveStage)
            {
                case BoundTell:
                    NPC.velocity.X *= 0.8f;
                    FaceX(target.Center.X);
                    CustomRotation = CustomRotation.AngleLerp(CarryRaised, 0.15f);
                    SpawnHeadGlow(DustID.GoldFlame);

                    if (MoveTicks == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.7f, Pitch = -0.6f }, NPC.Center);
                    }

                    if (server && MoveTicks >= BoundTellTicks && !HoldCustomTellForLock() && CurrentMove != WardenMove.LockCancel)
                    {
                        MoveStart = NPC.Bottom;
                        MovePoint = new Vector2(target.Center.X, FloorUnder(target.Center.X, target.Bottom.Y));
                        SetStage(BoundFlight);
                    }
                    break;

                case BoundFlight:
                {
                    NPC.noGravity = true;
                    float progress = MathHelper.Clamp(MoveTicks / (float)BoundAirTicks, 0f, 1f);
                    float apexLift = Math.Max(BoundApexHeight, MoveStart.Y - MovePoint.Y + 96f);
                    Vector2 chord = Vector2.Lerp(MoveStart, MovePoint, progress);
                    float arc = 4f * apexLift * progress * (1f - progress);
                    Vector2 desiredBottom = chord - new Vector2(0f, arc);
                    NPC.velocity = desiredBottom - NPC.Bottom;

                    float swingStart = 1f - BoundSwingTicks / (float)BoundAirTicks;
                    float swing = MathHelper.Clamp((progress - swingStart) / (1f - swingStart), 0f, 1f);
                    CustomRotation = MathHelper.Lerp(CarryRaised, SlamImpactRotation, swing * swing);

                    if (server && MoveTicks >= BoundAirTicks)
                    {
                        LandBound();
                    }
                    break;
                }

                case BoundRecover:
                    if (MoveTicks == 1)
                    {
                        SpawnSlamDust(NPC.Bottom - new Vector2(0f, 4f));
                    }

                    NPC.noGravity = false;
                    NPC.velocity.X *= 0.8f;
                    CustomRotation = CustomRotation.AngleLerp(-0.3f, 0.06f);
                    if (server && MoveTicks >= BoundRecoveryTicks)
                    {
                        EndMove();
                    }
                    break;
            }
        }

        private void LandBound()
        {
            NPC.noGravity = false;
            NPC.velocity = Vector2.Zero;
            MarkLive();

            IEntitySource source = NPC.GetSource_FromThis();
            bool storm = CurrentMove == WardenMove.StormBound;
            int diskDamage = BoundExpert;

            WardenBoltMode diskMode = Empowered ? WardenBoltMode.Shock : WardenBoltMode.SlamDisk;
            WardenLightning.Spawn(source, NPC.Bottom - new Vector2(0f, 20f), Vector2.Zero, diskMode, diskDamage, BoundDiskRadius, BoundDiskLiveTicks);
            WardenLightning.Spawn(source, NPC.Bottom, Vector2.Zero, WardenBoltMode.Burst, 0, 0f, NormalSlamShake);

            if (Empowered)
            {
                WardenLightning.SpawnGroundWavePair(source, NPC.Center.X, NPC.Bottom.Y - 8f, 9f, 24, 12, 0);
                WardenLightning.SpawnCrawlerPair(source, NPC.Center.X, NPC.Bottom.Y - 8f, 9f, 24, 12, CrawlerExpert);
            }
            else
            {
                // The jumpable ground ring reaches 220px from the landing: 14 tiles of travel total at 5 px/t.
                WardenLightning.SpawnGroundWavePair(source, NPC.Center.X, NPC.Bottom.Y - 8f, 5f, 14, 8, WaveExpert);
            }

            if (storm)
            {
                float encodedStartAndSpeed = BoundDiskRadius * 100f + 9f;
                WardenLightning.Spawn(source, NPC.Center, Vector2.Zero, WardenBoltMode.Annulus, RingExpert, StormRingReach, encodedStartAndSpeed);
            }

            SetStage(BoundRecover);
        }

        private void SpawnHeadGlow(int dustType)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 head = WeaponPoint(HammerReach);
            Dust glow = Dust.NewDustPerfect(head + Main.rand.NextVector2Circular(14f, 14f), dustType, Vector2.Zero, 60, default, 1f);
            glow.noGravity = true;
        }

        private void TickCharge(Player target, bool server)
        {
            switch (MoveStage)
            {
                case ChargeTell:
                    NPC.velocity.X *= 0.8f;
                    FaceX(target.Center.X);
                    CustomRotation = CustomRotation.AngleLerp(2.0f, 0.12f);
                    SpawnHeadGlow(DustID.Torch);

                    if (MoveTicks == 1)
                    {
                        SoundEngine.PlaySound(SoundID.DD2_OgreRoar with { Volume = 0.45f, Pitch = 0.2f }, NPC.Center);
                    }

                    if (server && MoveTicks >= ChargeTellTicks && !HoldCustomTellForLock() && CurrentMove != WardenMove.LockCancel)
                    {
                        ArmBlade(HammerReach, ChargeExpert);
                        SetStage(ChargeRun);
                    }
                    break;

                case ChargeRun:
                    TickChargeRun(target, server);
                    break;

                case ChargeUppercut:
                {
                    NPC.velocity.X *= 0.9f;
                    float swing = MathHelper.Clamp(MoveTicks / (float)ChargeUppercutTicks, 0f, 1f);
                    CustomRotation = MathHelper.Lerp(2.0f, -1.45f, 1f - (1f - swing) * (1f - swing));
                    MarkLive();
                    TickBladeHit();

                    if (server && MoveTicks >= ChargeUppercutTicks)
                    {
                        StopMeleeHit();
                        MoveFlag = false;
                        SetStage(ChargeRecover);
                    }
                    break;
                }

                case ChargeRecover:
                {
                    NPC.velocity.X *= 0.85f;
                    CustomRotation = CustomRotation.AngleLerp(-0.3f, 0.08f);
                    int recoveryTicks = MoveFlag ? ChargeBonkRecoveryTicks : ChargeRecoveryTicks;
                    if (server && MoveTicks >= recoveryTicks)
                    {
                        EndMove();
                    }
                    break;
                }
            }
        }

        private void TickChargeRun(Player target, bool server)
        {
            float wanted = Math.Sign(target.Center.X - NPC.Center.X) * ChargeTopSpeed;
            NPC.velocity.X = MathHelper.Clamp(NPC.velocity.X + Math.Sign(wanted - NPC.velocity.X) * ChargeAcceleration, -ChargeTopSpeed, ChargeTopSpeed);

            if (NPC.velocity.X != 0f)
            {
                NPC.direction = Math.Sign(NPC.velocity.X);
                NPC.spriteDirection = NPC.direction;
            }

            float stepSpeed = 1f;
            float gfxOffset = NPC.gfxOffY;
            Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref stepSpeed, ref gfxOffset);
            NPC.gfxOffY = gfxOffset;

            CustomRotation = 2.0f;
            MarkLive();
            TickBladeHit();

            if (MoveTicks % 12 == 0 && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.45f, MaxInstances = 3 }, NPC.Bottom);
                UsefulFunctions.ScreenShake(NPC.Bottom, 1.5f, 8, distanceFalloff: 900f);
            }

            if (!server)
            {
                return;
            }

            // The hit list clears periodically, so a long run can catch a player it passed earlier.
            if (MoveTicks % ChargeHitRefreshTicks == 0)
            {
                ArmBlade(HammerReach, ChargeExpert);
            }

            bool bonked = MoveTicks > 20 && NPC.collideX && Math.Abs(NPC.oldVelocity.X) > 3f;
            if (bonked)
            {
                StopMeleeHit();
                MoveFlag = true;
                NPC.velocity.X = -NPC.direction * 3f;
                NPC.velocity.Y = -3f;
                WardenLightning.Spawn(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero, WardenBoltMode.Burst, 0, 0f, NormalSlamShake);
                ThrowImpactWavesIfEmpowered();
                SetStage(ChargeRecover);
                return;
            }

            bool reachedTarget = NPC.Distance(target.Center) <= ChargeUppercutRange && MoveTicks > 20;
            if (reachedTarget)
            {
                ArmBlade(HammerReach, ChargeExpert);
                SoundEngine.PlaySound(SoundID.Item71 with { Pitch = -0.2f }, NPC.Center);
                SetStage(ChargeUppercut);
                return;
            }

            if (MoveTicks >= ChargeMaxRunTicks)
            {
                StopMeleeHit();
                SetStage(ChargeRecover);
            }
        }

        private void ThrowImpactWavesIfEmpowered()
        {
            if (Empowered)
            {
                ThrowImpactWaves(NPC.Center.X);
            }
        }

        private void TickHeave(Player target, bool server)
        {
            NPC.velocity.X *= 0.75f;
            int rockCount = Empowered ? 5 : 4;

            if (MoveStage == 1)
            {
                CustomRotation = CustomRotation.AngleLerp(-0.3f, 0.08f);
                if (server && MoveTicks >= HeaveRecoveryTicks)
                {
                    EndMove();
                }

                return;
            }

            float swingProgress = MathHelper.Clamp((MoveTicks - (HeaveTellTicks - 8f)) / 8f, 0f, 1f);
            float tellPose = MathHelper.Lerp(CarryRaised, SlamImpactRotation, swingProgress * swingProgress);
            CustomRotation = CustomRotation.AngleLerp(tellPose, 0.3f);
            FaceX(MovePoint.X);

            if (MoveTicks < HeaveTellTicks)
            {
                MovePoint = target.Center;
            }

            if (MoveTicks == HeaveCommitTick && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.1f }, NPC.Center);
                for (int i = 0; i < 16; i++)
                {
                    Dust flash = Dust.NewDustPerfect(NPC.Center, DustID.GoldFlame, Main.rand.NextVector2CircularEdge(4f, 4f), 0, default, 1.3f);
                    flash.noGravity = true;
                }
            }

            int ticksPastSlam = MoveTicks - HeaveTellTicks;
            if (ticksPastSlam == 0)
            {
                OnHeaveSlam();
            }

            bool rockTick = ticksPastSlam >= 0 && ticksPastSlam % HeaveRockSpacing == 0;
            int rockIndex = ticksPastSlam / HeaveRockSpacing;
            if (server && rockTick && rockIndex < rockCount)
            {
                ThrowRock(rockIndex);
            }

            if (server && rockIndex >= rockCount)
            {
                SetStage(1);
            }
        }

        private void OnHeaveSlam()
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.8f, Pitch = 0.1f }, NPC.Bottom);
                UsefulFunctions.ScreenShake(NPC.Bottom, 5f, 12, distanceFalloff: 1200f);
            }

            if (IsServerSide)
            {
                ThrowImpactWavesIfEmpowered();
            }
        }

        // Gravity-solved lob onto the mark: flight time from distance, then the launch that lands exactly there.
        private void ThrowRock(int rockIndex)
        {
            int awayFromBoss = Math.Sign(MovePoint.X - NPC.Center.X);
            if (awayFromBoss == 0)
            {
                awayFromBoss = NPC.direction;
            }

            float markX = MovePoint.X + HeaveOffsets[rockIndex] * awayFromBoss;
            float markY = FloorUnder(markX, MovePoint.Y);
            Vector2 start = WeaponPoint(HammerReach) - new Vector2(0f, 12f);
            Vector2 toMark = new Vector2(markX, markY) - start;

            float flightTicks = MathHelper.Clamp(Math.Abs(toMark.X) / 7f, 40f, 80f);
            float velocityX = toMark.X / flightTicks;
            float velocityY = (toMark.Y - 0.5f * RockGravity * flightTicks * flightTicks) / flightTicks;

            WardenBoltMode mode = Empowered ? WardenBoltMode.ChargedRock : WardenBoltMode.Rock;
            WardenLightning.Spawn(NPC.GetSource_FromThis(), start, new Vector2(velocityX, velocityY), mode, RockExpert, markX, markY);
        }

        // Ticks until the next slam, counting down to 0 on the slam itself. Past the last slam it runs negative.
        private int EruptionTicksToSlam
        {
            get
            {
                int slamIndex = Math.Clamp((MoveTicks - HeaveTellTicks + EruptionSlamSpacing - 1) / EruptionSlamSpacing, 0, EruptionSlams - 1);
                return HeaveTellTicks + slamIndex * EruptionSlamSpacing - MoveTicks;
            }
        }

        private void TickEruption(Player target, bool server)
        {
            NPC.velocity.X *= 0.75f;

            if (MoveStage == 1)
            {
                CustomRotation = CustomRotation.AngleLerp(-0.3f, 0.06f);
                if (server && MoveTicks >= EruptionRecoveryTicks)
                {
                    EndMove();
                }

                return;
            }

            int ticksToSlam = EruptionTicksToSlam;
            int ticksSinceSlam = EruptionSlamSpacing - ticksToSlam;
            if (ticksToSlam < 0)
            {
                ticksSinceSlam = -ticksToSlam;
            }

            bool firstSlam = MoveTicks <= HeaveTellTicks;
            bool hammerHeld = !firstSlam && ticksSinceSlam <= EruptionHeldTicks;

            // Plain Lerp between raw angles: an angle lerp from 2.0 to -1.62 would take the short way, down through the floor.
            if (ticksToSlam <= EruptionDropTicks)
            {
                float drop = MathHelper.Clamp(1f - ticksToSlam / (float)EruptionDropTicks, 0f, 1f);
                CustomRotation = MathHelper.Lerp(CarryRaised, SlamImpactRotation, drop * drop);
            }
            else if (firstSlam)
            {
                CustomRotation = MathHelper.Lerp(CustomRotation, CarryRaised, 0.15f);
            }
            else if (hammerHeld)
            {
                CustomRotation = SlamImpactRotation;
            }
            else
            {
                float raise = MathHelper.Clamp((ticksSinceSlam - EruptionHeldTicks) / (float)EruptionRaiseTicks, 0f, 1f);
                CustomRotation = MathHelper.Lerp(SlamImpactRotation, CarryRaised, raise * raise * (3f - 2f * raise));
            }

            if (!hammerHeld && ticksToSlam > EruptionDropTicks)
            {
                FaceX(target.Center.X);
                SpawnHeadGlow(DustID.GoldFlame);
                SpawnHeadGlow(DustID.Electric);
            }

            bool raiseStarts = MoveTicks == 1 || (!firstSlam && ticksSinceSlam == EruptionHeldTicks + 1);
            if (raiseStarts && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.7f, Pitch = -0.6f }, NPC.Center);
            }

            if (ticksToSlam == EruptionFlashTicks && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.1f }, NPC.Center);
                Vector2 head = WeaponPoint(HammerReach);
                for (int i = 0; i < 18; i++)
                {
                    Dust flash = Dust.NewDustPerfect(head, DustID.GoldFlame, Main.rand.NextVector2CircularEdge(4f, 4f), 0, default, 1.3f);
                    flash.noGravity = true;
                }
            }

            // The falling hammer itself hits anyone under it, from the start of the drop until a few ticks after it lands.
            if (server && ticksToSlam == EruptionDropTicks)
            {
                ArmBlade(HammerReach, SuperLightExpert);
            }

            bool dropping = ticksToSlam >= 0 && ticksToSlam < EruptionDropTicks;
            bool hammerLive = dropping || (!firstSlam && ticksSinceSlam <= 4);
            if (hammerLive)
            {
                MarkLive();
                TickBladeHit();
            }

            if (ticksToSlam == 0)
            {
                OnHeaveSlam();

                // The drawn hammer is still a tick behind its landing pose here, so the burst uses the floor it lands on instead.
                Vector2 impact = new Vector2(NPC.Center.X + NPC.direction * EruptionImpactReach, NPC.Bottom.Y - 14f);
                SpawnSlamDust(impact);
                if (server)
                {
                    EruptRocks(target, impact);
                }
            }

            if (server && !firstSlam && ticksSinceSlam == 5)
            {
                StopMeleeHit();
            }

            // EruptionTicksToSlam goes negative only once the last slam is past.
            if (server && ticksToSlam <= -EruptionHeldTicks)
            {
                StopMeleeHit();
                SetStage(1);
            }
        }

        // Server: 4 rocks a side. Each side's marks are evenly spaced slots moved by up to EruptionJitterTiles, each rock with its
        // own arc height, so no two slams match. The rolls travel in the projectiles' velocity and ai, so every client agrees.
        // On the player's side the slot nearest them is put on them, so standing still is never safe.
        private void EruptRocks(Player target, Vector2 start)
        {
            float playerTiles = (target.Center.X - NPC.Center.X) / 16f;
            int playerSlot = (int)Math.Round((Math.Abs(playerTiles) - EruptionFirstTiles) / EruptionSpacingTiles);
            playerSlot = Math.Clamp(playerSlot, 0, EruptionRocksPerSide - 1);

            for (int side = -1; side <= 1; side += 2)
            {
                for (int slot = 0; slot < EruptionRocksPerSide; slot++)
                {
                    float slotTiles = EruptionFirstTiles + slot * EruptionSpacingTiles + Main.rand.NextFloat(-EruptionJitterTiles, EruptionJitterTiles);
                    float markX = NPC.Center.X + side * slotTiles * 16f;
                    bool aimedAtPlayer = side == Math.Sign(playerTiles) && slot == playerSlot;
                    if (aimedAtPlayer)
                    {
                        markX = target.Center.X;
                    }

                    LobHighRock(start, markX, Main.rand.NextFloat(EruptionMinApexTiles, EruptionMaxApexTiles) * 16f);
                }
            }
        }

        // Solves the lob from its height: rise time from the apex, fall time from the apex to the mark, and the sideways speed that
        // covers the gap in that time. The apex stays under the ceiling over both ends.
        private void LobHighRock(Vector2 start, float markX, float apexLift)
        {
            float markY = FloorUnder(markX, NPC.Bottom.Y);
            float ceilingY = Math.Max(FindCeilingCap(start), FindCeilingCap(new Vector2(markX, markY - 32f)));
            float apexY = Math.Min(start.Y - 64f, Math.Max(start.Y - apexLift, ceilingY));

            float riseTicks = (float)Math.Sqrt(2f * (start.Y - apexY) / RockGravity);
            float fallTicks = (float)Math.Sqrt(2f * Math.Max(16f, markY - apexY) / RockGravity);
            Vector2 launch = new Vector2((markX - start.X) / (riseTicks + fallTicks), -RockGravity * riseTicks);

            WardenLightning.Spawn(NPC.GetSource_FromThis(), start, launch, WardenBoltMode.ChargedRock, RockExpert, markX, markY);
        }

        // ── Presentation ─────────────────────────────────────────────────────────
        protected override void TickBossPresentation()
        {
            if (Main.dedServ || !Empowered || Main.GameUpdateCount % 4 != 0)
            {
                return;
            }

            Dust crackle = Dust.NewDustPerfect(WeaponPoint(HammerReach) + Main.rand.NextVector2Circular(12f, 12f), DustID.Electric, Vector2.Zero, 60, default, 0.9f);
            crackle.noGravity = true;
        }

        // ── Stats ────────────────────────────────────────────────────────────────
        public override void SetStaticDefaults()
        {
            ApplySharedStaticDefaults();
        }

        public override void SetDefaults()
        {
            ApplySharedDefaults();
            NPC.lifeMax = AuthoredLife;
            NPC.defense = 55;
        }
    }
}
