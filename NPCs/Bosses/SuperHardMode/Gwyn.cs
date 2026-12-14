using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.Armor;
using tsorcRevamp.Content.Items.Weapons.Enemy;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.Gigas;
using tsorcRevamp.Content.Projectiles.Enemy.Gwyn;
using tsorcRevamp.Content.Projectiles.Melee.Broadswords;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Systems.EstusFlask;
using tsorcRevamp.Utilities;

// NOTE: the folder is Gwyn/, but the namespace stays flat (…SuperHardMode) — a namespace segment
// named "Gwyn" would collide with the old Gwyn class still living in this same parent namespace.
namespace tsorcRevamp.NPCs.Bosses.SuperHardMode
{
    ///<summary>
    ///Gwyn, Lord of Cinder — the final boss, rebuilt from near-scratch on the Puppet system (the
    ///Artorias-revamp pattern: a puppet Player wearing the LordGwyn armor set, swinging the Great
    ///Lord Greatsword through the melee combo system).
    ///
    ///PHASE 1 (this file): the foundation. Core stats carried over from the old Gwyn, plus the three
    ///kept systems at their original distances —
    ///  • DEFENSE RING (1000px): beyond it his defense locks to 9999 ("protected by the First Flame");
    ///    inside it he is fightable. The old SwordOfLordGwyn guardian-NPC mechanic is GONE — base
    ///    defense sits at the old post-sword value permanently.
    ///  • COWARD'S RING (2000px): the flame-wall dust boundary; flight is torn down inside it, and
    ///    fleeing beyond it applies Coward's Affliction after a 90-tick grace.
    ///  • RAIN OF DEATH (&gt;600px): running keeps you under a random rain of death orbs.
    ///The old kit lives on in Soul of Cinder; everything else here is built new. The full 12-attack
    ///state machine lands in Phase 2.
    ///</summary>
    [AutoloadBossHead]
    class Gwyn : PuppetNPC, IHumanoidMeleeHitEffects
    {
        // PuppetNPC overrides Texture to the shared puppet placeholder, so point the boss-head
        // icon at the existing Gwyn head texture explicitly (same workaround as Artorias).
        public override string BossHeadTexture => "tsorcRevamp/NPCs/Bosses/SuperHardMode/Gwyn_Head_Boss";

        protected override string InvaderTitle => "Gwyn, Lord of Cinder";

        // ── Loadout: the Lord of Cinder's own regalia ────────────────────────────
        protected override int HeadArmorItemType => ModContent.ItemType<LordGwynHelm>();
        protected override int BodyArmorItemType => ModContent.ItemType<LordGwynArmor>();
        protected override int LegsArmorItemType => ModContent.ItemType<LordGwynLeggings>();
        protected override float PuppetDrawScale => 1.1f;
        // The composite body sheet supplies the gray sleeve, gold wrist, and brown hand. Its
        // transparent joins still use the synthetic player's skin substrate, so match that to
        // Gwyn's dark-brown authored palette instead of PuppetNPC's bright orange invader default.
        protected override Color PuppetSkinColor => new Color(130, 90, 60);

        protected override int MeleeWeaponItemType => ModContent.ItemType<EnemySwordOfGwyn>();
        protected override int RangedWeaponItemType => -1; // melee + bespoke fire/lightning magic
        protected override Vector2 MeleeHandleNorm => new Vector2(0.14f, 0.86f);
        protected override float MeleeWeaponDrawScale => 0.75f;
        protected override float ComboReachBase => 125f;
        protected override float MeleeBladeWidth => 30f;

        protected override WeaponArchetype MeleeArchetype => WeaponArchetype.Greatsword;

        // Regular Gwyn, Expert hits before defense. Prime Gwyn and the out-of-order penalty
        // still use the variant multipliers in the shared combo definitions.
        private const float CrescentDamageMult = 0.6f;
        private const int CleaveExpertDamage = 248;
        private const int UnderOverFirstExpertDamage = 248;
        private const int UnderOverSecondExpertDamage = 292;
        private const int CinderingLeapExpertDamage = 320;
        private const int SlidingThrustExpertDamage = 268;
        private const int SunspinExpertDamage = 260;
        private const int CinderfallExpertDamage = 336;
        private const int GuillotineExpertDamage = 352;
        private const int BackhandStepExpertDamage = 224;
        private const int TripleFirstExpertDamage = 224;
        private const int TripleSecondExpertDamage = 224;
        private const int TripleFinisherExpertDamage = 292;
        private const int RollCatchLeapExpertDamage = 272;
        private const int RollCatchSlamExpertDamage = 320;
        private const int FlurrySwipeExpertDamage = 196;
        private const int FlurryFinisherExpertDamage = 292;
        private const int SunlightPursuitExpertDamage = 300;
        private const int JudgmentGuillotineExpertDamage = 352;
        private const int RiposteCounterExpertDamage = 332;
        private const int SkywardUppercutExpertDamage = 260;
        private const int HangingOverheadExpertDamage = 300;
        private const int SkyLungeExpertDamage = 268;
        private const int VerdictBladeExpertDamage = 292;
        private const int VerdictGiantExpertDamage = 380;
        private const int HitConfirmExpertDamage = 248;
        private const int PlungeArcExpertDamage = 216;
        private const int PlungeColumnExpertDamage = 268;
        private const int PlungeWaveExpertDamage = 208;

        // Spells and projectiles
        const int RainOfDeathExpertDamage = 308;
        const int BoomerangExpertDamage = 260;
        const int StormNodeExpertDamage = 160;
        const int FirestormExpertDamage = 180;
        const int DescentExpertDamage = 320;
        const int LightningSpearExpertDamage = 200;
        protected const int NovaExpertDamage = 240;
        const int SunlightSpearExpertDamage = 160;
        const int GraspExpertDamage = 280;

        // Standalone sword and body contact
        protected virtual int MeleeExpertDamage => 380;
        protected virtual int AdvanceContactExpertDamage => 95;

        protected override int MeleeDamage
        {
            get
            {
                if (TooEarly)
                {
                    return TooEarlyDamage;
                }

                return ExpertDamage.Projectile(MeleeExpertDamage);
            }
        }

        protected override int RangedDamage => 0;

        // DS1 Gwyn is shockingly fast for his size — relentless pressure, heavier than Artorias' grace.
        // Wrath of Gwyn (below 30% HP) turns the dial up: faster, more aggressive.
        protected override float TopSpeed => _wrathActive ? 3.2f : 2.6f;
        protected override float Acceleration => _wrathActive ? 0.19f : 0.14f;
        protected override int MeleeComboChance => _wrathActive ? 82 : 75;

        // ── Wings (storm-only flight; hidden whenever Gwyn is grounded) ─────────
        // Angel wings for the god of sunlight — traded for flame wings once the Wrath ignites.
        // Autonomous flight is fully disabled: the flight controller only lifts off when the
        // Sunlight Spear Storm commands it (Flight.RequestTakeoff in TickSpearStorm).
        protected override bool HasWings => true;
        protected override int WingsAccessoryItemType => _wrathActive ? ItemID.FlameWings : ItemID.AngelWings;
        protected override bool ShowWingsWhenGrounded => false;
        protected override int RandomTakeoffChance => 0;
        protected override float FlightHeightTrigger => 99999f;
        protected override float FlightHpEscalationFrac => 0f;

        // ── Greatsword reach (bigger than a normal blade) + combat feel ──────────
        protected override float MeleeRange => 110f;
        protected override float StabRange => 180f;
        //480 rather than 340 so the RangedStartOnly approach pool is reachable from the spacing a
        //player actually kites at. MeleeEngageRange is deliberately NOT raised: it is inherited as
        //MeleeRange + 24 = 134, and his real blade reach is ComboReachBase * 0.7 * 1.1 = 96px, so
        //starting standing swings any further out would whiff.
        protected override float ComboMaxStartRange => 480f;

        // ── Aggression ───────────────────────────────────────────────────────────
        // Gwyn is a melee-first boss whose ranged kit exists to punctuate the pressure, not to
        // replace it. Everything here was inherited at a value tuned for ordinary puppets and read
        // as passivity on him. In particular the first two were doing real damage to the fight:
        // ApplyComboTelegraphPressure is a NO-OP at 0, so he never chased a player backing out of a
        // windup; and CasualStroll only triggers beyond StabRange + 40 = 220px, which is exactly the
        // band where he should be closing — and the melee-combo intercept does not run during that
        // phase while his bespoke ranged attacks do, making it a ranged-only window at 0.35x speed.
        protected override float ComboTelegraphAdvanceSpeedMult => 0.85f;
        protected override int   CasualStrollChance             => 0;
        protected override int   ClosingDistanceMaxTicks        => 150;
        // The half-health moveset is Gwyn's pressure phase, even before the final 30% Wrath ignition.
        // At 2.1x he runs at 5.46 px/t from 50-30% HP and 6.72 px/t once Wrath raises TopSpeed.
        protected override float ClosingDistanceSpeedMult       => HalfHealthMovesUnlocked ? 2.1f : 1.75f;

        ///<summary>Melee gets most ticks when he is already on top of the player, but no longer
        ///starves the bespoke set-pieces during Wrath. Gwyn's ranged attacks
        ///(Firestorm, Descent, Spear Storm, Gravity of the Sun, ...) only roll while the
        ///phase is Idle, and entering ClosingDistance locks the phase for up to 150 ticks — so
        ///inheriting the in-range chance out here would hand melee most of the out-of-range ticks
        ///and reduce a boss with thirteen ranged set-pieces to a chaser. 50 leaves a real share of
        ///ticks for them while still meaning most gaps end in him arriving. The Estus punisher forces
        ///100 for its short window, so a drink at range is always answered by an approach combo.</summary>
        protected override int   RangedStartMeleeComboChance    => _estusPunishTimer > 0 ? 100 : 50;
        // Restores the authored 12-44 telegraph spread. At the inherited Max(30, tel * 1.35) every
        // windup below 23 ticks was flattened to the same 30, so his quick swings, pressure strings
        // and heavy punishes all opened identically and there was no rhythm to read.
        protected override int   MinComboTelegraphTicks         => 20;
        protected override float ComboTelegraphMultiplier       => 1.15f;

        ///<summary>SF4's attackRange is its aggro radius, not a preferred fighting distance. The
        ///inherited default is RangedRange (520), which lets a kiting player drift out of the
        ///pursuit FSM's engagement band. 800 keeps a melee-first boss coming.</summary>
        protected override void RunMovementAI(float speedMult)
        {
            // The authored pursuit solver owns the airborne line. Letting SF4 run here could replace
            // its horizontal commitment with a path-step arc before TickFlurryPursuit restores it.
            if (_flurryPursuitActive && _flurryPursuitAirborne)
            {
                NPC.velocity.X = _flurryPursuitVelocityX;
                return;
            }

            var globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.RemembersLastKnownPos = true;

            bool aggressiveClosing = HalfHealthMovesUnlocked && Phase == AttackPhase.ClosingDistance;
            float movementAcceleration = Acceleration * (aggressiveClosing ? 1.3f : 1f);

            // A missed Wrath Flurry swipe owns a short, visibly committed run-up before its
            // repositioning jump. It is faster than neutral ClosingDistance, but still uses SF4's
            // terrain navigation until the trajectory solver commits the airborne line.
            if (_flurryPursuitActive && !_flurryPursuitAirborne)
            {
                speedMult = Math.Max(speedMult, FlurryPursuitRunSpeedMult);
                movementAcceleration *= FlurryPursuitAccelerationMult;
            }

            // The unarmed walk after Wrath Flurry is a slow, spent advance, not a chase.
            if (FlurryRecoveryWalking)
            {
                speedMult *= FlurryRecoveryWalkSpeedMult;
            }

            SmartFighter4AI.Run(NPC,
                topSpeed: TopSpeed * speedMult,
                acceleration: movementAcceleration,
                doorBreakingDamage: 4,
                attackRange: 800f);
        }
        // The sword's authored arc now drives the arm, weapon, swept collision, and slash VFX.
        // Alternating the arc would muddy the explicit Backhand and Guillotine telegraphs.
        protected override bool UseSwingEasing => true;
        protected override bool UseAlternateFlip => false;
        protected override bool UseAimAdaptiveArc => true;
        protected override bool UseLogicalMeleeTelegraphs => true;

        // Required for the per-step Ease values in GwynCombos to be read at all: the swing angle
        // falls back to a plain lerp unless this is on. It costs nothing else here — the swing clock
        // it also selects resolves to step.AttackTicks either way, because GetMeleeSwingTicks
        // returns its argument unchanged for any positive tick count and GS() sets no SwingSpeedMult.
        protected override bool UseAuthoredComboSwingClock => true;
        // Sliding Thrust is a Weighted JoustDash: without this its thrust sweeps over the sword's 32-tick
        // useAnimation instead of the step's own clock, and is cut off when the step is shorter.
        protected override bool AuthoredClockCoversJoustDash => true;

        // Riposte's Custom phase is a true raised-blade guard, not an idle recovery with a label.
        // The pose is held locally by the puppet rig for all 60 synchronized guard ticks.
        protected override float? CustomWeaponRotation => _riposteTimer > 0 ? RefinedRaisedPose : null;

        // Holds the finished swing pose for 14 ticks before the arm eases back to the carry angle, so
        // a strike reads as a follow-through instead of drifting home on recovery frame one. Combo
        // recoveries keep the blade drawn throughout (MeleeComboRecovery is always a visible phase);
        // only the bespoke recoveries (JumpSlash, Stab, Tendril...) stop drawing it after the hold.
        // V2 clips ignore this entirely.
        // Artorias runs 30 with a comparable greatsword; the shorter beat suits Gwyn's faster kit.
        protected override int MeleeRecoveryLingerTicks => 14;

        // Wrath Flurry's swipes share endpoints, so the pause between them must HOLD the landed pose
        // rather than drift back toward the outgoing arc (the base behaviour at 0 linger, which
        // re-raises the blade and then snaps it to the next start). After 3 held ticks the pause
        // "eases" toward the next start - which, with shared endpoints and the leaps landing in the
        // lowered pose, is always the pose it is already in, so every flurry pause is a pure hold.
        protected override int MeleeComboInterStepLingerTicks
        {
            get
            {
                // Cinderfall only pauses before its half-health hit-confirm follow-up, which shares its end pose.
                // Roll-Catch's pause holds the landed slam, then re-raises over the rest as the slam's tell.
                if (WrathFlurrySwinging || UnderOverSwinging || ThreeHitSwinging || CinderfallSwinging || RollCatchSwinging)
                {
                    return 3;
                }
                return 0;
            }
        }

        // The combo phases only. ActiveMeleeComboName is never cleared when a combo ends, so these
        // checks stop stale names from leaking per-combo arcs into later one-shot melee attacks.
        protected bool ComboSwinging(string name) =>
            ActiveMeleeComboName == name
            && (Phase == AttackPhase.MeleeComboTelegraph
                || Phase == AttackPhase.MeleeComboAttack
                || Phase == AttackPhase.MeleeComboPause);
        bool WrathFlurrySwinging => ComboSwinging(WrathFlurryName);
        bool CinderingLeapSwinging => ComboSwinging(CinderingLeapName);
        bool CinderfallSwinging => ComboSwinging(CinderfallName);
        bool UnderOverSwinging => ComboSwinging(UnderOverName);
        bool ThreeHitSwinging => ComboSwinging(ThreeHitName);
        bool CleaveSwinging => ComboSwinging(CleaveName);
        bool GuillotineSwinging => ComboSwinging(GuillotineName);
        bool RollCatchSwinging => ComboSwinging(RollCatchName);
        // Prime Gwyn's Solar Chain is a Backhand Step copy, so it adds its name here for the same arc.
        protected virtual bool BackhandArcSwinging => ComboSwinging(BackhandStepName);
        bool AerialComboSwinging =>
            ComboSwinging(SkywardUppercutName)
            || ComboSwinging(HangingOverheadName)
            || ComboSwinging(SkyLungeName);

        static bool IsAerialComboName(string name) =>
            name == SkywardUppercutName || name == HangingOverheadName || name == SkyLungeName;

        // Below half health his melee tells can't be staggered either. Combo strikes are already
        // committed in the base, CustomizeMeleeCombo extends that through the inter-step pauses, and
        // AI() covers Winged Plunge's aim + dive. Ranged and magic tells stay interruptible.
        protected override bool HyperArmorDuringTelegraph =>
            HalfHealthMovesUnlocked
            && (Phase == AttackPhase.MeleeComboTelegraph
                || Phase == AttackPhase.MeleeTelegraph
                || Phase == AttackPhase.StabTelegraph);

        // Wrath Flurry's recovery once the landing beat (MeleeRecoveryLingerTicks) is over: the
        // sword is put away and he walks. PhaseTimer counts DOWN from FlurryFinalRecoveryTicks.
        bool FlurryRecoveryWalking =>
            Phase == AttackPhase.MeleeComboRecovery
            && ActiveMeleeComboName == WrathFlurryName
            && PhaseTimer <= FlurryRecoveryTotalTicks - MeleeRecoveryLingerTicks;

        protected override bool WeaponSheathed => FlurryRecoveryWalking;

        // The flurry's opening raise: FlurryWindupRaiseTicks of the telegraph ease up into the raised
        // pose before the drop to the first swipe's start. The tick count is the same formula as
        // PuppetNPC.GetComboTelegraphTicks, which is private.
        protected override float LogicalWindupSettleFraction
        {
            get
            {
                if (!WrathFlurrySwinging)
                {
                    if (CinderingLeapSwinging)
                    {
                        // Finish the tell in the raised carry pose, then keep that exact frame in air.
                        return 0.35f;
                    }
                    if (UnderOverSwinging)
                    {
                        // Settle raised early, then spend most of the tell lowering into the rising cut.
                        return 0.35f;
                    }
                    if (LordsVerdictSwinging)
                    {
                        // Raise over the first 25 ticks; GetLogicalWindupOppositeEnd turns the rest into a hold.
                        int verdictTelegraphTicks = Math.Max(MinComboTelegraphTicks, (int)(LordsVerdictTelegraphTicks * ComboTelegraphMultiplier));
                        return LordsVerdictRaiseTicks / (float)verdictTelegraphTicks;
                    }
                    if (GuillotineSwinging || BackhandArcSwinging)
                    {
                        // Guillotine raises over 26 ticks, Backhand Step lowers over 12; the rest of the tell holds
                        // that start pose. Tell length read from the live step: Prime Gwyn changes it per phase.
                        int settleTicks = GuillotineSwinging ? GuillotineRaiseTicks : BackhandLowerTicks;
                        int authoredTelegraphTicks = ActiveMeleeComboStepAt(0).TelegraphTicks;
                        int onScreenTelegraphTicks = Math.Max(MinComboTelegraphTicks, (int)(authoredTelegraphTicks * ComboTelegraphMultiplier));
                        return settleTicks / (float)onScreenTelegraphTicks;
                    }
                    return base.LogicalWindupSettleFraction;
                }

                int telegraphTicks = Math.Max(MinComboTelegraphTicks, (int)(FlurryTelegraphTicks * ComboTelegraphMultiplier));
                return FlurryWindupRaiseTicks / (float)telegraphTicks;
            }
        }

        // Lord's Verdict holds the raised pose once it is reached, mirroring the giant sword forming above him.
        // Guillotine holds its cocked apex the same way: the held apex is what marks it as the heavy punish.
        // Backhand Step drops the blade low-forward and holds it there: its 20t tell has no room for the
        // raise-then-lower that Under-Over's 40t tell uses, which ran nearly as fast as the cut itself.
        protected override float GetLogicalWindupOppositeEnd(ComboMotion motion, float attackStart, float oppositeEnd)
        {
            if (LordsVerdictSwinging || GuillotineSwinging || BackhandArcSwinging)
            {
                return attackStart;
            }
            return base.GetLogicalWindupOppositeEnd(motion, attackStart, oppositeEnd);
        }

        // The flurry's leaps carry the sword overhead through the air and swing when the player is
        // in reach or on the projected landing (Artorias's leap pose). Without this the chop sweeps
        // over the sword's 32-tick useAnimation from takeoff and finishes mid-ascent. Cindering Leap and
        // Roll-Catch use the same landing-timed path, so their steps end on landing, not mid-air.
        protected override bool UseLandingTimedLeapSlam => WrathFlurrySwinging || CinderingLeapSwinging || RollCatchSwinging;

        // Carry the leaps in the raised swipe pose (the cocked frame the underhands finish in), so
        // takeoff continues straight from the previous swipe, and slam down the full 185° swipe arc.
        protected override float LeapSlamCarryRotation
        {
            get
            {
                if (WrathFlurrySwinging || CinderingLeapSwinging || RollCatchSwinging)
                {
                    return FlurryRaisedPose;
                }
                return base.LeapSlamCarryRotation;
            }
        }

        // Every Gwyn leap slam lands 24px short of the target, inside the blade's reach, rather than on
        // top of them. Unscoped so ReliableJumpStartRange's selection-time gate sees the same value.
        protected override float LeapLandingStandoff => GwynLeapLandingStandoff;

        // The flurry's finale leap has to actually arrive. The base 1.7x forward cap tops out near
        // 280px, 0 lead aims at where the player WAS, and 0 tracking locks that at takeoff.
        // Scoped to the flurry: Cindering Leap / Roll-Catch have reach gates tuned to the base cap.
        protected override float LeapAttackForwardSpeed
        {
            get
            {
                if (WrathFlurrySwinging)
                {
                    return TopSpeed * FlurryLeapForwardSpeedMult;
                }
                return base.LeapAttackForwardSpeed;
            }
        }

        protected override float LeapAttackTargetLeadTicks
        {
            get
            {
                if (WrathFlurrySwinging)
                {
                    return FlurryPursuitTargetLeadTicks;
                }
                if (CinderingLeapSwinging)
                {
                    return CinderingLeapLeadTicks;
                }
                return base.LeapAttackTargetLeadTicks;
            }
        }

        protected override float LeapAttackAscentTrackingStrength
        {
            get
            {
                if (WrathFlurrySwinging)
                {
                    return FlurryLeapTrackingStrength;
                }
                return base.LeapAttackAscentTrackingStrength;
            }
        }

        protected override float LeapSlamImpactRotation
        {
            get
            {
                if (WrathFlurrySwinging)
                {
                    return FlurryLoweredPose;
                }
                if (CinderingLeapSwinging || RollCatchSwinging)
                {
                    return CinderingLeapImpactPose;
                }
                return base.LeapSlamImpactRotation;
            }
        }

        // The pose a release feint holds: the start of the cut it replaced, which is where that cut's tell
        // finished, so the cancelled swing freezes instead of snapping. Under-Over opens with a rising cut
        // from the lowered pose; Prime Gwyn's Solar Chain is a Backhand Step and shares its pose.
        float ReleaseFeintPose
        {
            get
            {
                if (UnderOverSwinging)
                {
                    return RefinedLoweredPose;
                }
                if (BackhandArcSwinging)
                {
                    return BackhandStartPose;
                }
                if (GuillotineSwinging)
                {
                    return GuillotineRaisedPose;
                }
                return RefinedRaisedPose;
            }
        }

        // Wrath Flurry's 185° swipes. The base arcs are 149° overhead (-1.30 - 17° overshoot -> 1.0)
        // and 115° underhand (1.0 -> -1.0). Both now run between the same two poses: blade past
        // vertical behind the head (-1.62), and low-forward, 47° below level (1.61). The extra reach
        // is all at the bottom. 1.61 is past the 1.40 that V2 aim correction clamps to, but the
        // legacy slams already go further (GroundSlam 1.5, the landing-timed impact ~2.1).
        protected override void ModifyMeleeArcEndpoints(ComboMotion motion, ref float startRotation, ref float endRotation)
        {
            // A release feint (see ModifyOpeningMeleeComboStep) holds the pose its tell finished in.
            if (motion == ComboMotion.Feint)
            {
                startRotation = ReleaseFeintPose;
                endRotation = ReleaseFeintPose;
                return;
            }

            if (WrathFlurrySwinging)
            {
                if (motion == ComboMotion.OverheadArc)
                {
                    startRotation = FlurryRaisedPose;
                    endRotation = FlurryLoweredPose;
                }
                else if (motion == ComboMotion.UnderhandArc)
                {
                    startRotation = FlurryLoweredPose;
                    endRotation = FlurryRaisedPose;
                }
                return;
            }

            if ((CinderfallSwinging || LordsVerdictSwinging) && motion == ComboMotion.GroundSlam)
            {
                startRotation = RefinedRaisedPose;
                endRotation = CinderfallLoweredPose;
                return;
            }

            // Cinderfall's half-health hit-confirm follow-up rises from exactly where the slam ended.
            if (CinderfallSwinging && motion == ComboMotion.UnderhandArc)
            {
                startRotation = CinderfallLoweredPose;
                endRotation = RefinedRaisedPose;
                return;
            }

            // Guillotine cocks higher than the other cuts (its old clip's start) and ends straight down.
            if (GuillotineSwinging && motion == ComboMotion.OverheadArc)
            {
                startRotation = GuillotineRaisedPose;
                endRotation = RefinedLoweredPose;
                return;
            }

            // Backhand Step rises from low-forward to the raised pose: a compact cut by design (see its sheet).
            if (BackhandArcSwinging && motion == ComboMotion.UnderhandArc)
            {
                startRotation = BackhandStartPose;
                endRotation = RefinedRaisedPose;
                return;
            }

            // The aerial moves use the same ~224° refined cut; Sky Lunge's and Cleave's HorizontalSweep map to
            // the falling one.
            if ((UnderOverSwinging || ThreeHitSwinging || AerialComboSwinging || CleaveSwinging)
                && (motion == ComboMotion.HorizontalSweep
                    || motion == ComboMotion.OverheadArc
                    || motion == ComboMotion.UnderhandArc))
            {
                bool rising = motion == ComboMotion.UnderhandArc;
                startRotation = rising ? RefinedLoweredPose : RefinedRaisedPose;
                endRotation = rising ? RefinedRaisedPose : RefinedLoweredPose;
            }
        }

        // The repaired armor sheet now supplies complete front and back composite-arm frames,
        // allowing the greatsword pose to retain smooth rotation without exposing player skin.
        protected override bool UseCompositeArmSwing => true;
        protected override bool UseTwoHandedCompositeSwing => !IsDashGrabSequence;
        protected override bool UseCompositeArmForAdditionalPhase => IsDashGrabSequence;
        protected override bool HasUnblockableBodyAura =>
            Phase == AttackPhase.TendrilTelegraph || Phase == AttackPhase.PierceDash;
        protected override float UnblockableBodyAuraScale => 1.1f;
        protected override float UnblockableBodyAuraOpacity => 0.3f;
        // Gwyn never disengages to drink Estus; pressure and authored recoveries remain his only
        // neutral breaks. Zero charges keeps the shared flee/heal intercept permanently disabled.
        protected override int EstusChargesMax => 0;
        protected override bool MirrorMeleeSwingRotationByFacing => true;
        protected override bool HasSlashVFX => false; // Gwyn spawns the tracked four-frame VanillaSwordArc directly.
        protected override float WalkAnimationSpeedMultiplier => 0.35f;
        protected override float OverheadWindupOvershoot => MathHelper.ToRadians(17f);
        protected override bool SlowDownBeforeMelee => false; // pursue through the windup — no walking out of the telegraph

        // ── The greatsword moveset (bespoke, reactive) ───────────────────────────
        // Fully reactive: ReactiveComboIndex reads the player's live dodge/launch/flank state each
        // time a combo starts and picks the counter, falling back to the weighted roll otherwise.
        // Flash colors are the Lord of Cinder's fire — orange bread & butter, red heavy commits.
        protected const int CB_CLEAVE = 0, CB_UNDEROVER = 1, CB_LEAP = 2, CB_SLIDE = 3, CB_SPIN = 4,
                  CB_CINDERFALL = 5, CB_GUILLOTINE = 6, CB_BACKHAND = 7, CB_THREEHIT = 8,
                  CB_ROLLCATCH = 9, CB_FLURRY = 10, CB_PURSUIT = 11, CB_JUDGMENT = 12,
                  CB_RIPOSTE = 13,
                  CB_JUDGMENT_HALF = 14, CB_RIPOSTE_HALF = 15;

        // `ease` shapes the arc's velocity curve. It defaults to Smooth to match the shared S()
        // helper in MeleeComboSystem: leaving it off produced SwingEaseStyle.Linear (enum value 0),
        // i.e. constant angular velocity with no ease-in or ease-out, which is what made every one
        // of Gwyn's swings start and stop dead rather than wind up and settle.
        // The shared pool retains the original multipliers for Prime Gwyn and the early challenge.
        // A normal encounter uses the named Expert hit on each step.
        protected static MeleeComboStep GS(ComboMotion motion, int telegraph, int attack, int pause,
            float variantDamageMult, float reach = 1f, float push = 0f,
            SwingEaseStyle ease = SwingEaseStyle.Smooth, int expertDamage = 0)
        {
            return new MeleeComboStep
            {
                Motion = motion,
                TelegraphTicks = telegraph,
                AttackTicks = attack,
                PostStepPause = pause,
                ExpertDamageOverride = expertDamage,
                DamageMult = variantDamageMult,
                ReachMult = reach,
                ForwardPushMult = push,
                Ease = ease
            };
        }

        protected const string UnderOverName = "Under-Over";
        const string CinderingLeapName = "Cindering Leap";
        protected const string CinderfallName = "Cinderfall";
        protected const string ThreeHitName = "3-Hit";
        protected const string CleaveName = "Cleave";
        protected const string GuillotineName = "Guillotine";
        protected const string BackhandStepName = "Backhand Step";
        const string SlidingThrustName = "Sliding Thrust";
        const string RollCatchName = "Roll-Catch";
        const string JudgmentGuillotineName = "Judgment Guillotine";
        const string RiposteCounterName = "Riposte Counter";
        const string SkywardUppercutName = "Skyward Uppercut";
        const string HangingOverheadName = "Hanging Overhead";
        const string SkyLungeName = "Sky Lunge";

        // ── Half-health pressure (NPC.life <= 50%) ──────────────────────────────
        // Strikes 25% faster, recoveries and pauses 25% shorter. Tells are untouched: they are the
        // player's read. Applied per activation in CustomizeMeleeCombo, and baked into the two V2 clips'
        // half-health pool twins because a client resolves a V2 clip by pool index.
        protected const float HalfHealthStrikeSpeedMult = 1.25f;
        protected const float HalfHealthRecoveryMult = 0.75f;
        // A shortened pause never brings the next live window within 30 ticks of the last one ending:
        // a late roll's 8-tick no-roll gap sits 22-30 ticks after it (attack-timing-design §2 rule 3).
        protected const int MinTicksBetweenLiveWindows = 30;
        // Hit-confirm follow-up: one more rising cut after a string ender, only if the ender connected,
        // 40% of the time. The 18t pause keeps a hit on the ender's last live tick 40+ ticks before
        // the follow-up goes live (worst case, 3-Hit's half-health ender: 24t left + 18 = 42), so the
        // player's post-hit immunity can't swallow it.
        const float HitConfirmFollowUpChance = 0.4f;
        const int HitConfirmPauseTicks = 18;
        const int HitConfirmEaseIn = 8;
        const int HitConfirmEaseOut = 36;
        const float HitConfirmDecay = 7f;
        const float HitConfirmDamage = 1.0f;
        const float HitConfirmReach = 1.45f;
        const float HitConfirmStepIn = 48f;
        // Delayed swing: 1 in 3 heavy tells (authored >= 25t, a legacy swing or leap) hold the cocked end
        // for 8-14 ticks behind a blade glint. That catches rolls started ~9-21 ticks before the normal
        // release (unless the player re-rolls); a roll AT the normal release is still safe.
        const int DelayedSwingChanceDenominator = 3;
        const int DelayedSwingMinTelegraph = 25;
        const int DelayedSwingMinHold = 8;
        const int DelayedSwingMaxHold = 14;
        const int DelayedSwingGlintDust = 16;
        // Estus punisher: drinking this close opens a window in which the next pick is a gap-closer.
        const float EstusPunishRange = 450f;
        const int EstusPunishWindowTicks = 120;

        // Default sword-language poses: a safe raised start and an end close to the player's own
        // straight-down broadsword finish. Their 3.91-rad (224-degree) envelope leaves about 180
        // degrees live once a Weighted swing is disarmed below 30% of peak speed.
        protected const float RefinedRaisedPose = -1.62f;
        protected const float RefinedLoweredPose = 2.29f;
        // Cinderfall is the signature heavy: 233 degrees of envelope / about 187 degrees live.
        const float CinderfallLoweredPose = 2.45f;
        // A landing-timed LeapSlam is armed across its whole ten-tick downswing, so this endpoint is
        // 185 degrees from the carried pose instead of using the wider Weighted-swing envelope.
        const float CinderingLeapImpactPose = 1.61f;
        protected const float RefinedArmedSpeedShare = 0.30f;
        // Guillotine cocks higher than the refined start: -1.75 -> 2.29 is a 231° envelope, ~185° live.
        const float GuillotineRaisedPose = -1.75f;
        // Backhand Step rises from low-forward: 1.95 -> -1.62 is a 205° envelope, ~164° live.
        protected const float BackhandStartPose = 1.95f;
        // Guillotine's tell: 39 authored = 44t on screen, raised over the first 26, the rest a held apex.
        const int GuillotineTelegraphTicks = 39;
        const int GuillotineRaiseTicks = 26;
        // Backhand Step's tell lowers the blade over 12 ticks, then holds it low for the rest (8t, 12t in Solar Chain).
        const int BackhandLowerTicks = 12;

        // ── Step-in, release range check and whiff gates ────────────────────────
        // A grounded cut moves him forward on the blade's own speed curve (StepInDistance). The authored
        // value is the most it may cover; at release it is solved to the gap, so the cut lands with the
        // target StepInCloseTo px from his centre, inside every blade reach (96px at ReachMult 1.1).
        // 72px on a 10/45 k7 cut peaks at ~7.4px/t; ~80% of it is covered before the blade goes harmless.
        const float StepInCloseTo = 56f;
        const float StepInMin = 24f;
        const float UnderOverStepIn = 72f;
        const float ThreeHitFirstStepIn = 56f;
        const float ThreeHitSecondStepIn = 64f;
        const float ThreeHitThirdStepIn = 72f;
        const float CinderfallStepIn = 48f;
        const float CleaveStepIn = 64f;
        const float GuillotineStepIn = 48f;
        const float BackhandStepIn = 80f;
        // If even the full step-in can't reach when the tell ends, the cut becomes a 12-tick feint (the
        // held tell pose, no hitbox) and a 14-tick recovery, and the next pick starts from where he is.
        // A cut sweeps the front half-circle around his sword hand, so "reach" is that circle, widened by
        // half the blade's width, tested against the nearest point of the target's hitbox.
        const int ReleaseFeintTicks = 12;
        const int ReleaseFeintRecoveryTicks = 14;

        // ── Leaps ────────────────────────────────────────────────────────────────
        const float GwynLeapLandingStandoff = 24f;
        // Cindering Leap aims 10 ticks ahead of the target at launch, re-aims at the apex onto where the
        // target is then, and falls at 2x gravity so the descent (22t) is the short, committed part.
        const float CinderingLeapLeadTicks = 10f;
        const float CinderingLeapDescentGravity = 2f;
        // Roll-Catch's leap: the same apex re-aim and fast fall, then the slam only if the target is in reach.
        const float RollCatchDescentGravity = 2f;
        const float LeapApexRetargetFull = 1f;
        // Sliding Thrust timing sheet
        // Pose pi/2 -> pi/4 (the couched thrust). Tell 20 authored = 23t on screen. Strike 10t cubic
        // acceleration + 40t k4 decay; the dash rides the same curve: solved at release to end 120px past
        // the target (gap + 120, 120-380px), so standing still is hit and rolling through it is the answer.
        // 380px peaks at ~29px/t. Live while the body still travels (>= 10% of peak): 33t. 17t tail + 22t
        // recovery. Below half health the strike runs 25% faster over the same distance.
        const float SlidingThrustOvershoot = 120f;
        const float SlidingThrustMaxStepIn = 380f;
        const float SlidingThrustMaxStartRange = 260f;
        const float SlidingThrustLiveSpeedShare = 0.10f;

        /// <summary>Authored sword swing with cubic acceleration, an exponential harmless settle,
        /// and a hit window that closes once blade speed drops below 30% of peak. stepIn is the most
        /// ground (px) the cut may cover on that same curve; it is solved against the gap at release.</summary>
        protected static MeleeComboStep WeightedSwordSwing(
            ComboMotion motion, int telegraph, int easeInTicks, int easeOutTicks, float decay,
            int pause, float variantDamageMult, float reach, float stepIn, int expertDamage = 0)
        {
            int attackTicks = easeInTicks + easeOutTicks;
            MeleeComboStep step = GS(motion, telegraph, attackTicks, pause, variantDamageMult, reach, 0f,
                SwingEaseStyle.Weighted, expertDamage);
            step.EaseInTicks = easeInTicks;
            step.EaseOutTicks = easeOutTicks;
            step.EaseOutDecay = decay;
            step.StepInDistance = stepIn;
            float armedSettleTicks = easeOutTicks
                * (float)Math.Log(1f / RefinedArmedSpeedShare) / decay;
            step.HitWindowEnd = (easeInTicks + armedSettleTicks) / attackTicks;
            return step;
        }

        static MeleeComboStep CinderingLeapStep()
        {
            // Ninety ticks is only the airborne safety timeout. The landing or in-range trigger
            // starts a ten-tick, fully armed 185-degree downswing from the held raised pose.
            MeleeComboStep step = GS(ComboMotion.LeapSlam, 25, 90, 0, 1.5f, 1.45f, expertDamage: CinderingLeapExpertDamage);
            step.LeapStrikeRange = FlurryLeapStrikeRange;
            step.LeapApexRetargetStrength = LeapApexRetargetFull;
            step.LeapDescentGravityMult = CinderingLeapDescentGravity;
            return step;
        }

        // ── Wrath Flurry tuning ─────────────────────────────────────────────────
        protected const string WrathFlurryName = "Wrath Flurry";
        // The two poses every swipe runs between (185° apart): blade past vertical behind the head,
        // and low-forward 47° below level. Also the leaps' carry and impact. See ModifyMeleeArcEndpoints.
        const float FlurryRaisedPose = -1.62f;
        const float FlurryLoweredPose = 1.61f;
        // Authored telegraph; x1.15 ComboTelegraphMultiplier = 44 ticks on screen. The first 25 are a
        // slow ease up into the raised pose (LogicalWindupSettleFraction), the rest drop to the start.
        protected const int FlurryTelegraphTicks = 39;
        const int FlurryWindupRaiseTicks = 25;
        // Each swipe: speed builds for 10 ticks, peaks, then decays exponentially for 45 onto the
        // next swipe's start. Decay 7 puts the 185° arc's peak near 19°/tick; the settle is down to
        // 21% of that 10 ticks later and near-still for its last half.
        const int FlurrySwipeEaseIn = 10;
        const int FlurrySwipeEaseOut = 45;
        const float FlurrySwipeDecay = 7f;
        const int FlurrySwipePause = 10;    // held pose; re-faces the player between swipes
        // The blade is live while it moves at >= this share of its top speed; slower is follow-through.
        const float FlurryArmedSpeedShare = 0.3f;
        // Both leaps swing in the air once past the apex with the player this close (centre to
        // centre): MeleeRange 110 plus the ~40px he still travels during the 10-tick downswing.
        const float FlurryLeapStrikeRange = 150f;

        // Miss-pursuit spec — the reposition is movement, not an extra hit. A normal Flurry swipe
        // remains the next threat after Gwyn lands, so a successful dodge does not immediately arm
        // another damaging leap. The harmless tail of the missed swipe plus this visible run/flight
        // provides far more than the 20t light-attack reaction floor.
        //
        // Trigger:       every completed normal Flurry swipe that hit nobody, while the next step is
        //                not the authored final leap and the target is >112px away.
        // Run tell:      4t kick-off, then jumps as soon as any ballistic line exists. The run only
        //                lasts up to 36t when the target is too high to reach at all.
        // Jump:          5.5-11.5px/t upward, <=11px/t horizontal. The arc is raised until 11px/t
        //                covers the gap (flat ground: airtime 2u/g), so ~840px is reachable in one hop.
        //                Lands 40px short of an 18t-led target, inside the ~88px visible blade.
        // Tracking:      30% correction every tick of the flight (not only rising) until the last 6t.
        //                Never reverses through the player. Up to 2 extra hops if still out of reach.
        // Damage/VFX:    no hitbox/projectile; sword holds the shared endpoint, feet shed fire dust.
        //                The damage is the next swipe, which surges forward if he is still out of reach.
        // Multiplayer:   server decides from authoritative hit state and syncs the pursuit snapshot.
        const int FlurryPursuitFirstFinaleStepIndex = 7;
        const float FlurryPursuitTriggerRange = 112f;
        const int FlurryPursuitMinRunTicks = 4;
        const int FlurryPursuitMaxRunTicks = 36;
        const float FlurryPursuitRunSpeedMult = 2.4f;
        const float FlurryPursuitAccelerationMult = 2.5f;
        const float FlurryPursuitLandingStandoff = 40f;
        const float FlurryPursuitTargetLeadTicks = 18f;
        const float FlurryPursuitTargetLeadMax = 160f;
        const float FlurryPursuitMinUpSpeed = 5.5f;
        const float FlurryPursuitMaxUpSpeed = 11.5f;
        const float FlurryPursuitMaxLeapSpeed = 11f;
        const float FlurryPursuitTrackingStrength = 0.3f;
        const int FlurryPursuitMaxExtraHops = 2;
        // Swipe step-in on the swipe's own speed curve, solved at each pause's end to leave the target
        // 56px away: 24-60px, up to 100px when the target is out of blade reach (a pursuit that landed
        // short, or none because the swipe hit). 100px peaks near 10px/t and covers ~80px while live, so
        // the 18t live window still loses to a roll away (~110px), by design.
        protected const float FlurrySwipeStepIn = 60f;
        const float FlurrySwipeSurgeStepIn = 100f;
        // The finale leap: TopSpeed x 3.4 forward cap (8.8px/t, 10.9 in Wrath) over ~55t aloft (32 up,
        // 24 down at 1.8x gravity) reaches ~490-600px (the base 1.7 capped it near 280), led 18t, 20%
        // ascent tracking, and re-aimed at the apex onto where the target is then.
        const float FlurryLeapForwardSpeedMult = 3.4f;
        const float FlurryLeapTrackingStrength = 0.2f;
        const float FlurryLeapDescentGravity = 1.8f;
        // The finale's punish window: three seconds with no attack. The first MeleeRecoveryLingerTicks
        // are the planted landing beat, then the sword is put away and he walks forward at this
        // fraction of TopSpeed.
        const int FlurryFinalRecoveryTicks = 180;
        // The recovery this fight's Flurry actually plays; the landing beat and sheathed walk key off it.
        protected virtual int FlurryRecoveryTotalTicks => FlurryFinalRecoveryTicks;
        // First step that is the finale leap, so the miss-pursuit never runs in front of it.
        protected virtual int FlurryFinaleStepIndex => FlurryPursuitFirstFinaleStepIndex;
        const float FlurryRecoveryWalkSpeedMult = 0.35f;

        /// <summary>One Wrath Flurry swipe on the Weighted ease. Armed through the ease-in and the
        /// part of the exponential settle still above FlurryArmedSpeedShare of top speed - the
        /// speed is v*e^(-decay*p), so that lasts ln(1/share)/decay of the ease-out.</summary>
        protected static MeleeComboStep FlurrySwipe(ComboMotion motion, int telegraph, float variantDamageMult, float reach, float stepIn, int expertDamage = 0)
        {
            int attackTicks = FlurrySwipeEaseIn + FlurrySwipeEaseOut;
            MeleeComboStep step = GS(motion, telegraph, attackTicks, FlurrySwipePause, variantDamageMult, reach, 0f, SwingEaseStyle.Weighted, expertDamage);
            step.EaseInTicks = FlurrySwipeEaseIn;
            step.EaseOutTicks = FlurrySwipeEaseOut;
            step.EaseOutDecay = FlurrySwipeDecay;
            step.StepInDistance = stepIn;

            float armedSettleTicks = FlurrySwipeEaseOut * (float)Math.Log(1f / FlurryArmedSpeedShare) / FlurrySwipeDecay;
            step.HitWindowEnd = (FlurrySwipeEaseIn + armedSettleTicks) / attackTicks;
            return step;
        }

        /// <summary>A Wrath Flurry leap slam: carried in the raised swipe pose (LeapSlamCarryRotation),
        /// swung in the air when the player is in reach, else on the landing. 90 ticks is only the
        /// timeout, as for every authored LeapSlam; the step really ends on landing.</summary>
        protected static MeleeComboStep FlurryLeap(int pause, float variantDamageMult, int expertDamage = 0)
        {
            MeleeComboStep step = GS(ComboMotion.LeapSlam, 0, 90, pause, variantDamageMult, 1.2f, expertDamage: expertDamage);
            step.LeapStrikeRange = FlurryLeapStrikeRange;
            step.LeapApexRetargetStrength = LeapApexRetargetFull;
            step.LeapDescentGravityMult = FlurryLeapDescentGravity;
            return step;
        }

        // ── Lord's Verdict tuning (below half health) ───────────────────────────
        // His overhead slam into the floor, mirrored by a giant gold copy of his sword above him
        // (GwynLordsVerdictBlade) that lands flat in front of him. Both strike together; the timing
        // sheet is on the pool entry.
        protected const string LordsVerdictName = "Lord's Verdict";
        const int LordsVerdictTelegraphTicks = 39;    // x1.15 = 44 on screen
        const int LordsVerdictRaiseTicks = 25;        // of the 44: ease up into the cocked pose, then hold
        const int LordsVerdictSlamTicks = 18;         // must match GwynLordsVerdictBlade.SlamTicks
        const int LordsVerdictStopTicks = 2;          // the blade stops dead in the floor
        const float LordsVerdictStopDecay = 8f;
        const int LordsVerdictRecoveryTicks = 62;
        const int LordsVerdictCooldown = 600;
        const float LordsVerdictBladeDamage = 1.3f;
        const float LordsVerdictBladeReach = 1.14f;   // under 1.15, so no fire crescent: the giant sword is the reach
        const float LordsVerdictGiantDamage = 2f;
        // Both swords land on Gwyn's floor height, so a target above or below it can't be hit; don't start it then.
        const float LordsVerdictMaxHeightGap = 64f;

        bool LordsVerdictSwinging => ComboSwinging(LordsVerdictName);
        bool _lordsVerdictConjured;   // server only: the giant sword was spawned for this combo

        /// <summary>Read by GwynLordsVerdictBlade: hold over him while this is true.</summary>
        internal bool LordsVerdictTelegraphing =>
            ActiveMeleeComboName == LordsVerdictName && Phase == AttackPhase.MeleeComboTelegraph;

        /// <summary>Read by GwynLordsVerdictBlade: the first tick this is true starts its slam, in step with his.</summary>
        internal bool LordsVerdictStriking =>
            ActiveMeleeComboName == LordsVerdictName && Phase == AttackPhase.MeleeComboAttack;

        /// <summary>Prime Gwyn Phase II+: the impact also sends a ground wave outward from the giant sword's tip.</summary>
        protected virtual bool LordsVerdictTipWave => false;

        // Only the two internal punishes still use the single-clock V2 runtime: Judgment Guillotine's
        // held windup and Riposte Counter's guard-to-cut are whole-clip choreography, and neither is
        // range-checked at release (Judgment plants him at the player's back; the counter answers a
        // strike that just landed on his guard). Every ordinary cut is a Weighted MeleeCombo, because
        // the V2 runtime has no Weighted curve, no step-in and no release hook.

        // Judgment Guillotine timing sheet
        // Poses -1.62 -> 2.29 rad: 224° envelope; the 0.22-0.82 armed interval covers about
        // 180° of the Whip-shaped cut. Tell 60t on screen: 40t of eased sword movement, then a
        // literal 20t hold at the attack-start pose. The active swing re-accelerates from rest and
        // remains damaging for 19t, inside the player's 22t base roll. Its final ~6t are harmless
        // follow-through, then the 48t recovery is the punish window. This dedicated clip is only
        // eligible after Judgment's marked teleport; ordinary Guillotine keeps its shorter tell.
        static readonly PuppetAttackClip JudgmentGuillotineV2 = new PuppetAttackClip(
            name: JudgmentGuillotineName,
            pose: PuppetPosePreset.TwoHandedSwing,
            windupTicks: 60,
            activeTicks: 32,
            recoveryTicks: 48,
            oppositeWindupRotation: 0.45f,
            attackStartRotation: RefinedRaisedPose,
            attackEndRotation: RefinedLoweredPose,
            hitWindowStart: 0.22f,
            hitWindowEnd: 0.82f,
            swingEase: SwingEaseStyle.Whip,
            maxAimCorrection: 0f,
            aimLockTicksBeforeActive: 20,
            windupHoldTicks: 20);

        // Riposte Counter timing sheet
        // The 90t guard has already raised the sword. On a successful melee bait, the counter holds
        // that pose for 18t while the clang lands, then cuts from -1.62 to 2.29 rad. Its 0.15-0.78
        // live interval is 15 of the 24 swing ticks, comfortably inside the player's 22t roll.
        // The 40t recovery is the reward for baiting or rolling the counter instead of trading.
        static readonly PuppetAttackClip RiposteCounterV2 = new PuppetAttackClip(
            name: RiposteCounterName,
            pose: PuppetPosePreset.TwoHandedSwing,
            windupTicks: 18,
            activeTicks: 24,
            recoveryTicks: 40,
            oppositeWindupRotation: RefinedRaisedPose,
            attackStartRotation: RefinedRaisedPose,
            attackEndRotation: RefinedLoweredPose,
            hitWindowStart: 0.15f,
            hitWindowEnd: 0.78f,
            swingEase: SwingEaseStyle.Whip,
            maxAimCorrection: 0f,
            aimLockTicksBeforeActive: 18,
            windupStartRotation: RefinedRaisedPose);

        /// <summary>A V2 clip's half-health twin: same tell and poses, active stage 25% faster, recovery
        /// 25% shorter. Hit windows are fractions of the active stage, so they scale with it.</summary>
        static PuppetAttackClip HalfHealthClip(PuppetAttackClip clip)
        {
            int activeTicks = (int)Math.Round(clip.ActiveTicks / HalfHealthStrikeSpeedMult);
            int recoveryTicks = (int)Math.Round(clip.RecoveryTicks * HalfHealthRecoveryMult);
            return RetimedClip(clip, clip.Name, clip.WindupTicks, activeTicks, recoveryTicks);
        }

        /// <summary>A copy of a V2 clip with new stage lengths. Poses, aim rules and fractional hit
        /// windows carry over, so the live window scales with activeTicks.</summary>
        protected static PuppetAttackClip RetimedClip(
            PuppetAttackClip clip, string name, int windupTicks, int activeTicks, int recoveryTicks)
        {
            return new PuppetAttackClip(
                name: name,
                pose: clip.Pose,
                windupTicks: windupTicks,
                activeTicks: activeTicks,
                recoveryTicks: recoveryTicks,
                oppositeWindupRotation: clip.OppositeWindupRotation,
                attackStartRotation: clip.AttackStartRotation,
                attackEndRotation: clip.AttackEndRotation,
                recoveryEndRotation: clip.RecoveryEndRotation,
                hitWindowStart: clip.HitWindowStart,
                hitWindowEnd: clip.HitWindowEnd,
                swingEase: clip.SwingEase,
                maxAimCorrection: clip.MaxAimCorrection,
                aimTurnRate: clip.AimTurnRate,
                aimLockTicksBeforeActive: clip.AimLockTicksBeforeActive,
                windupHoldTicks: clip.WindupHoldTicks,
                windupStartRotation: clip.WindupStartRotation);
        }

        static readonly PuppetAttackClip JudgmentGuillotineHalfV2 = HalfHealthClip(JudgmentGuillotineV2);
        static readonly PuppetAttackClip RiposteCounterHalfV2 = HalfHealthClip(RiposteCounterV2);

        // TWO POOLS, split by RangedStartOnly. This is the single most important thing about this
        // table. A combo's Preferred band is only a x2.0 / x0.4 weight, and a combo can only START
        // within MeleeEngageRange (MeleeRange + 24 = 134) — which is below closeMax (MeleeRange + 30
        // = 140). So for a puppet with everything in one pool the band is ALWAYS Close, and every
        // Mid-preferred gap-closer eats the 0.4x penalty on every roll forever. Cindering Leap,
        // Sliding Thrust, Cinderfall and Roll-Catch shared 8.3% of picks between them; Gwyn was
        // effectively six standing swings.
        //
        // RangedStartOnly combos are drawn from a SEPARATE call made only when he is out of reach,
        // so approach attacks are picked in the situation they were designed for and the in-your-
        // face pool is all Close-preferred. Cinderfall moved to Close because it never travelled —
        // it is a stationary ground slam and its Mid tag was simply wrong.
        static readonly MeleeCombo[] GwynCombos = new[]
        {
            // 0 — Cleave timing sheet: the bread-and-butter wide swing
            // Poses -1.62 -> 2.29 rad (HorizontalSweep mapped to the refined falling cut): 224° envelope /
            // about 180° live. Tell 23 authored = 26t on screen. Strike 8t cubic acceleration + 36t k6
            // decay: peak ~26°/t, live 15t. Steps in up to 64px. 29t harmless tail + 16t recovery.
            new MeleeCombo { Name = CleaveName, BaseWeight = 100, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Orange, CooldownAfterUse = 40, RecoveryTicks = 16,
                Steps = new[] { WeightedSwordSwing(ComboMotion.HorizontalSweep, 23, 8, 36, 6f, 0, 1.0f, 1.1f, CleaveStepIn, expertDamage: CleaveExpertDamage) } },
            // 1 — Under-Over timing sheet
            // Poses 2.29 -> -1.62 -> 2.29 rad: 224° envelope / about 180° live per cut.
            // Tell 40t on screen. Strike 10t cubic acceleration + 45t k7 decay: peak ~23°/t,
            // live 18t. The harmless 37t tail + 10t held/re-facing pause leaves 47t between
            // live windows, so both hits are independently rollable. Each cut steps in up to 72px.
            // The overhead plays only if the underhand hit or can still reach. Recovery adds a 30t opening.
            new MeleeCombo { Name = UnderOverName, BaseWeight = 70, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 130, RecoveryTicks = 30,
                Steps = new[] {
                    WeightedSwordSwing(ComboMotion.UnderhandArc, 35, 10, 45, 7f, 10, 1.0f, 1.45f, UnderOverStepIn, expertDamage: UnderOverFirstExpertDamage),
                    WeightedSwordSwing(ComboMotion.OverheadArc,   0, 10, 45, 7f,  0, 1.3f, 1.50f, UnderOverStepIn, expertDamage: UnderOverSecondExpertDamage),
                } },
            // 2 — Cindering Leap timing sheet
            // Pose -1.62 -> 1.61 rad: 185° fully armed downswing. The 28t opening tell finishes
            // raised; that exact frame is carried through flight. Launched at a spot 10t ahead of the
            // target, re-aimed at the apex onto where the target is then, and the 22t fall runs at 2x
            // gravity. The blade only moves after the apex inside 150px or during the projected last 10t
            // before ground contact. Lands 24px short. Recovery 30t.
            new MeleeCombo { Name = CinderingLeapName, BaseWeight = 55, Preferred = ComboRangeBand.Mid,
                InitialFlashColor = Color.OrangeRed, CooldownAfterUse = 150, RecoveryTicks = 30,
                HeavyCommit = true, RangedStartOnly = true,
                Steps = new[] { CinderingLeapStep() } },
            // 3 — Sliding Thrust: low dash pierce, gap-closer (timing sheet with its constants)
            new MeleeCombo { Name = SlidingThrustName, BaseWeight = 55, Preferred = ComboRangeBand.Mid,
                InitialFlashColor = Color.Yellow, CooldownAfterUse = 130, RecoveryTicks = 22,
                RangedStartOnly = true,
                Steps = new[] { WeightedSwordSwing(ComboMotion.JoustDash, 20, 10, 40, 4f, 0, 1.2f, 1.4f, SlidingThrustMaxStepIn, expertDamage: SlidingThrustExpertDamage) } },
            // 4 — Sunspin: 360° sweep, anti-flank
            new MeleeCombo { Name = "Sunspin", BaseWeight = 45, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Yellow, CooldownAfterUse = 170, RecoveryTicks = 34,
                HeavyCommit = true,
                Steps = new[] { GS(ComboMotion.Spin, 20, 26, 0, 1.1f, 1.15f, 0.6f, expertDamage: SunspinExpertDamage) } },
            // 5 — Cinderfall timing sheet
            // Poses -1.62 -> 2.45 rad: 233° envelope / about 187° live. The raised-sword tell is
            // 44t on screen with a converging ember charge. Strike 8t cubic acceleration + 45t k8
            // decay: peak ~28°/t, live 15t. Its 38t harmless tail + 48t recovery is the punish window.
            // Legacy MeleeCombo is deliberate: V2 clips cannot run the Weighted curve. Steps in up to 48px.
            new MeleeCombo { Name = CinderfallName, BaseWeight = 40, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Red, CooldownAfterUse = 200, RecoveryTicks = 48, HeavyCommit = true,
                Steps = new[] {
                    WeightedSwordSwing(ComboMotion.GroundSlam, 39, 8, 45, 8f, 0, 1.6f, 1.50f, CinderfallStepIn, expertDamage: CinderfallExpertDamage),
                } },
            // 6 — Guillotine timing sheet: heavy standing overhead, the "respect me" punish
            // Poses -1.75 -> 2.29 rad: 231° envelope / about 185° live. Tell 39 authored = 44t on screen:
            // 26t raise, then the cocked apex is held for the rest (below half health, 1 in 3 also hold
            // 8-14t more behind a glint). Strike 8t cubic acceleration + 48t k8 decay: peak ~27°/t, live
            // 15t. Steps in up to 48px. 41t harmless tail + 20t recovery: a 61t punish window.
            new MeleeCombo { Name = GuillotineName, BaseWeight = 45, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Red, CooldownAfterUse = 200, RecoveryTicks = 20, HeavyCommit = true,
                Steps = new[] { WeightedSwordSwing(ComboMotion.OverheadArc, GuillotineTelegraphTicks, 8, 48, 8f, 0, 1.8f, 1.15f, GuillotineStepIn, expertDamage: GuillotineExpertDamage) } },
            // 7 — Backhand Step timing sheet: quick re-engaging rising cut, denies a roll-back
            // Poses 1.95 -> -1.62 rad: 205° envelope / about 164° live, compact on purpose so the re-engage is
            // out and back fast. Tell 18 authored = 20t on screen: 12t lowering the blade, 8t held low. Strike 7t cubic acceleration + 30t k7
            // decay: peak ~31°/t, live 12t. Steps in up to 80px, the most of his cuts: it chases a short
            // roll back. 25t harmless tail + 12t recovery.
            new MeleeCombo { Name = BackhandStepName, BaseWeight = 60, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Orange, CooldownAfterUse = 70, RecoveryTicks = 12,
                Steps = new[] { WeightedSwordSwing(ComboMotion.UnderhandArc, 18, 7, 30, 7f, 0, 0.9f, 1.1f, BackhandStepIn, expertDamage: BackhandStepExpertDamage) } },
            // 8 — 3-Hit timing sheet
            // Three alternating 224° envelopes share endpoints, yielding about 180° live each with
            // no re-raise snap. Tell 32t; each strike is 9t cubic acceleration + 36t k6.5 decay,
            // peak ~26°/t and live 16t. Tail 29t + pause 10t = 39t between live windows. Each pause
            // re-faces; the step-in grows per cut (56, 64, 72px max), and cuts 2-3 play only if the
            // last cut hit or the next can still reach.
            new MeleeCombo { Name = ThreeHitName, BaseWeight = 55, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.OrangeRed, CooldownAfterUse = 180, RecoveryTicks = 34,
                Steps = new[] {
                    WeightedSwordSwing(ComboMotion.HorizontalSweep, 28, 9, 36, 6.5f, 10, 0.9f, 1.45f, ThreeHitFirstStepIn, expertDamage: TripleFirstExpertDamage),
                    WeightedSwordSwing(ComboMotion.UnderhandArc,     0, 9, 36, 6.5f, 10, 0.9f, 1.45f, ThreeHitSecondStepIn, expertDamage: TripleSecondExpertDamage),
                    WeightedSwordSwing(ComboMotion.OverheadArc,      0, 9, 36, 6.5f,  0, 1.3f, 1.50f, ThreeHitThirdStepIn, expertDamage: TripleFinisherExpertDamage),
                } },
            // 9 — Roll-Catch: leap in, then the slam lands where a panicked roll ends
            // The leap is landing-timed like Cindering Leap: carried raised, swung in the air within 150px
            // or on the landing, re-aimed at the apex, 2x gravity on the fall; 90t is only its timeout.
            // The 14t pause holds the landing, then re-raises as the slam's tell. The slam plays only if
            // the leap hit or the target is still in its reach (~114px + 22px of push), so it is the
            // position check that catches a roll ending close, not a free follow-up.
            new MeleeCombo { Name = RollCatchName, BaseWeight = 30, Preferred = ComboRangeBand.Mid,
                InitialFlashColor = Color.Red, CooldownAfterUse = 240, RecoveryTicks = 40,
                HeavyCommit = true, RangedStartOnly = true,
                Steps = new[] {
                    new MeleeComboStep
                    {
                        Motion = ComboMotion.LeapSlam,
                        TelegraphTicks = 25,
                        AttackTicks = 90,
                        PostStepPause = 14,
                        ExpertDamageOverride = RollCatchLeapExpertDamage,
                        DamageMult = 1.3f,
                        ReachMult = 1.2f,
                        Ease = SwingEaseStyle.Smooth,
                        LeapStrikeRange = FlurryLeapStrikeRange,
                        LeapApexRetargetStrength = LeapApexRetargetFull,
                        LeapDescentGravityMult = RollCatchDescentGravity,
                    },
                    GS(ComboMotion.GroundSlam,  0, 24,  0, 1.5f, 1.3f, 0.35f, ease: SwingEaseStyle.Whip, expertDamage: RollCatchSlamExpertDamage),
                } },
            // 10 — Wrath Flurry: the full-commit chain unlocked at half health. Seven player-style
            //      swipes, rising and falling in turn, each its own hit. The arcs are widened to 185°
            //      and share endpoints (see ModifyMeleeArcEndpoints), so every swipe begins exactly
            //      where the last one ended: no re-raise between hits. Facing is locked only while a
            //      swipe is live; the 10-tick pause re-faces the player, so a roll through him costs
            //      the current swipe and then the next one comes from the other side. Every missed
            //      normal swipe rechecks reach; if the player escaped, Gwyn runs and jumps to land
            //      in sword range before resuming the intended next cut. It ends on a leap slam from
            //      the cocked pose the last underhand finishes in, then a long planted recovery -
            //      the punish window.
            new MeleeCombo { Name = WrathFlurryName, BaseWeight = 50, Preferred = ComboRangeBand.Any,
                InitialFlashColor = Color.Red, CooldownAfterUse = 240, RecoveryTicks = FlurryFinalRecoveryTicks,
                HeavyCommit = true, HyperArmor = true,
                Steps = new[] {
                    // 55 ticks each (10 building speed, 45 decaying onto the next start) + a 10-tick
                    // hold. Reach stays under 1.15 so only the leaps throw a crescent.
                    FlurrySwipe(ComboMotion.UnderhandArc, FlurryTelegraphTicks, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.OverheadArc,  0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.UnderhandArc, 0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.OverheadArc,  0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.UnderhandArc, 0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.OverheadArc,  0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    FlurrySwipe(ComboMotion.UnderhandArc, 0, 0.8f, 1.1f, FlurrySwipeStepIn, expertDamage: FlurrySwipeExpertDamage),
                    // Finale: the underhand above ends cocked behind his head, which is exactly the
                    // leap's carry pose, so he launches straight out of the 10-tick hold.
                    FlurryLeap(0, 1.3f, expertDamage: FlurryFinisherExpertDamage),
                } },
            // 11 — Sunlight Pursuit: the long-range answer, and the only attack that crosses a
            //      whole arena. He drops the greatsword low and BEHIND him and sprints — the run
            //      itself is the telegraph, held for as long as the chase takes — then tears it up
            //      through the player on arrival. LowAxeRun ends the moment he is inside
            //      MeleeRange * 1.05, so the run is exactly as long as the gap requires.
            //      Ported from StuddedLeatherWarrior's "Rising Pursuit"; both motions were already
            //      weapon-agnostic, so this is a data entry plus the VFX guards in the tick hooks.
            new MeleeCombo { Name = "Sunlight Pursuit", BaseWeight = 55, Preferred = ComboRangeBand.Any,
                InitialFlashColor = Color.Orange, CooldownAfterUse = 300, RecoveryTicks = 34,
                HeavyCommit = true, HyperArmor = true, RangedStartOnly = true,
                Steps = new[] {
                    // The run is a carried pose, not a swing, so it stays Linear — easing a 140-tick
                    // sprint would make the blade drift instead of holding low and steady.
                    GS(ComboMotion.LowAxeRun,          32, 140, 1, 0f, ease: SwingEaseStyle.Linear),
                    // Safety timeout only; the step normally ends 30 ticks after the leap apex.
                    GS(ComboMotion.RisingUppercutLeap,  0, 150, 0, 1.35f, 1.20f, ease: SwingEaseStyle.Whip, expertDamage: SunlightPursuitExpertDamage),
                } },
            // 12 — Judgment Guillotine: internal-only follow-up for Judgment from Behind. Its
            // CanSelect gate is closed unless the marked teleport has completed, so it never enters
            // Gwyn's ordinary weighted bag. A real positive weight lets ReactiveComboIndex select it.
            new MeleeCombo { Name = JudgmentGuillotineName, BaseWeight = 1, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 48,
                HeavyCommit = true, HyperArmor = true, RuntimeV2Clip = JudgmentGuillotineV2,
                Steps = new[] { GS(ComboMotion.OverheadArc, 60, 32, 0, 1.8f, 1.50f, 0.35f,
                    ease: SwingEaseStyle.Whip, expertDamage: JudgmentGuillotineExpertDamage) } },
            // 13 — Riposte Counter: opened only after a melee strike commits into the active guard.
            // Reach stays at 1.1 so this is a sword punish, not the old disconnected fire crescent.
            new MeleeCombo { Name = RiposteCounterName, BaseWeight = 1, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 40,
                HeavyCommit = true, HyperArmor = true, RuntimeV2Clip = RiposteCounterV2,
                Steps = new[] { GS(ComboMotion.OverheadArc, 18, 24, 0, 1.55f, 1.10f, 0.30f,
                    ease: SwingEaseStyle.Whip, expertDamage: RiposteCounterExpertDamage) } },
            // 14-15 — half-health twins of the V2 clips above (see HalfHealthClip): identical data with
            // a faster clip. CanSelectMeleeCombo makes exactly one of each pair eligible. They are pool
            // entries rather than a runtime swap because a client resolves a V2 clip by pool index.
            new MeleeCombo { Name = JudgmentGuillotineName, BaseWeight = 1, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 36,
                HeavyCommit = true, HyperArmor = true, RuntimeV2Clip = JudgmentGuillotineHalfV2,
                Steps = new[] { GS(ComboMotion.OverheadArc, 60, 32, 0, 1.8f, 1.50f, 0.35f,
                    ease: SwingEaseStyle.Whip, expertDamage: JudgmentGuillotineExpertDamage) } },
            new MeleeCombo { Name = RiposteCounterName, BaseWeight = 1, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 30,
                HeavyCommit = true, HyperArmor = true, RuntimeV2Clip = RiposteCounterHalfV2,
                Steps = new[] { GS(ComboMotion.OverheadArc, 18, 24, 0, 1.55f, 1.10f, 0.30f,
                    ease: SwingEaseStyle.Whip, expertDamage: RiposteCounterExpertDamage) } },
            // 16 — Skyward Uppercut timing sheet (Aerial Engagement only)
            // Poses 2.29 -> -1.62 rad: 224° envelope / about 180° live. Tell 36 authored = 41t on screen,
            // hanging below-side of the player. Strike 10t cubic acceleration + 45t k7 decay: peak ~23°/t,
            // live 18t (rollable). He climbs 8px/t, decaying with the cut. 37t harmless tail + 26t
            // hovering recovery before he re-stages for the next move (well over 30t between live windows).
            new MeleeCombo { Name = SkywardUppercutName, BaseWeight = 50, Preferred = ComboRangeBand.Any,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 26,
                Steps = new[] { WeightedSwordSwing(ComboMotion.UnderhandArc, 36, 10, 45, 7f, 0, 1.1f, 1.45f, 0f, expertDamage: SkywardUppercutExpertDamage) } },
            // 17 — Hanging Overhead timing sheet
            // Poses -1.62 -> 2.29 rad: 224° envelope / about 180° live. Tell 40 authored = 46t on screen,
            // hanging above the player. Strike 8t + 45t k8 decay: peak ~27°/t, live 15t; he drops 6px/t,
            // decaying through the cut. 38t tail + 30t recovery.
            new MeleeCombo { Name = HangingOverheadName, BaseWeight = 50, Preferred = ComboRangeBand.Any,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 30,
                Steps = new[] { WeightedSwordSwing(ComboMotion.OverheadArc, 40, 8, 45, 8f, 0, 1.35f, 1.50f, 0f, expertDamage: HangingOverheadExpertDamage) } },
            // 18 — Sky Lunge timing sheet
            // Poses -1.62 -> 2.29 rad (HorizontalSweep mapped to the refined falling cut). Tell 32 authored
            // = 36t on screen, level with the player ~170px out. Strike 10t + 40t k7: peak ~25°/t, live 17t.
            // The dash is solved at release (TickAerialEngagement) to pass 150px beyond the led player, so
            // standing still gets hit and rolling through the dash is the answer. 33t tail + 28t recovery.
            new MeleeCombo { Name = SkyLungeName, BaseWeight = 50, Preferred = ComboRangeBand.Any,
                InitialFlashColor = Color.Gold, CooldownAfterUse = 0, RecoveryTicks = 28,
                Steps = new[] { WeightedSwordSwing(ComboMotion.HorizontalSweep, 32, 10, 40, 7f, 0, 1.2f, 1.45f, 0f, expertDamage: SkyLungeExpertDamage) } },
            // 19 — Lord's Verdict timing sheet (half health only; the giant sword is GwynLordsVerdictBlade)
            // Poses -1.62 -> 2.45 rad (Cinderfall's floor end): 233° slam into the floor. Tell 39 authored =
            // 44t on screen: 25t raise, then a hold while the giant sword forms above him (glint at 34).
            // Strike: 18t cubic ease-in to the floor + 2t stop, armed the whole step (HitWindowEnd 0), in step
            // with the giant sword's 18t quarter-circle slam. The giant stays live 16t on the floor, so no spot
            // is covered for more than ~20t. Recovery 62t: landed-pose hold, then a 48t punish window after the
            // floor band goes dead. The giant blade hits harder than his own. No follow-up.
            new MeleeCombo { Name = LordsVerdictName, BaseWeight = 40, Preferred = ComboRangeBand.Close,
                InitialFlashColor = Color.Gold, CooldownAfterUse = LordsVerdictCooldown, RecoveryTicks = LordsVerdictRecoveryTicks,
                HeavyCommit = true, HyperArmor = true,
                Steps = new[] {
                    new MeleeComboStep
                    {
                        Motion = ComboMotion.GroundSlam,
                        TelegraphTicks = LordsVerdictTelegraphTicks,
                        AttackTicks = LordsVerdictSlamTicks + LordsVerdictStopTicks,
                        PostStepPause = 0,
                        ExpertDamageOverride = VerdictBladeExpertDamage,
                        DamageMult = LordsVerdictBladeDamage,
                        ReachMult = LordsVerdictBladeReach,
                        ForwardPushMult = 0f,
                        Ease = SwingEaseStyle.Weighted,
                        EaseInTicks = LordsVerdictSlamTicks,
                        EaseOutTicks = LordsVerdictStopTicks,
                        EaseOutDecay = LordsVerdictStopDecay,
                        HitWindowEnd = 0f,
                    },
                } },
        };

        protected override MeleeCombo[] MeleeComboPoolOverride => GwynCombos;
        protected static MeleeCombo[] BaseComboPool => GwynCombos;

        ///<summary>Fully reactive combo pick: read the player's live state and answer it. Falls
        ///through to the weighted roll (returns -1) when no specific read applies, or when the
        ///counter it wants is on cooldown.</summary>
        protected override int ReactiveComboIndex(float dist, ComboRangeBand band, int[] ready)
        {
            Player player = Main.player[NPC.target];
            if (player == null || !player.active || player.dead)
            {
                return -1;
            }
            // The two V2 entries resolve to their half-health twins below 50%. CanSelectMeleeCombo has
            // already zeroed whichever of each pair is ineligible, so naming the other would fall through.
            int riposteIndex = HealthVariant(CB_RIPOSTE);
            int judgmentIndex = HealthVariant(CB_JUDGMENT);
            int guillotineIndex = CB_GUILLOTINE;
            int cleaveIndex = CB_CLEAVE;
            int backhandIndex = CB_BACKHAND;

            // A live guard has just caught a melee strike. Consume its internal-only counter before
            // reading the ordinary movement reactions, so a roll-state cannot replace the promised punish.
            if (_riposteCounterPending)
            {
                if (Ready(ready, riposteIndex))
                {
                    _riposteCounterPending = false;
                    return riposteIndex;
                }
                if (Ready(ready, guillotineIndex))
                {
                    _riposteCounterPending = false;
                    return guillotineIndex;
                }
            }
            //Judgment from Behind: the teleport just planted him at the player's back — the queued
            //punish is the dedicated 60-tick heavy overhead the moment a combo can start.
            if (_judgmentPending > 0)
            {
                if (Ready(ready, judgmentIndex))
                {
                    _judgmentPending = 0;
                    return judgmentIndex;
                }
                // Defensive fallback if a future pool edit makes the internal entry unavailable.
                if (Ready(ready, guillotineIndex))
                {
                    _judgmentPending = 0;
                    return guillotineIndex;
                }
                if (Ready(ready, CB_UNDEROVER))
                {
                    _judgmentPending = 0;
                    return CB_UNDEROVER;
                }
            }
            //Gravity of the Sun just reeled them in — greet them with the pressure string
            if (_pullComboNudge > 0)
            {
                if (Ready(ready, CB_THREEHIT))
                {
                    _pullComboNudge = 0;
                    return CB_THREEHIT;
                }
                if (Ready(ready, cleaveIndex))
                {
                    _pullComboNudge = 0;
                    return cleaveIndex;
                }
            }
            // Estus punisher (below half health, armed in AI): a drink near him is answered at once. From
            // range the approach pool offers the gap-closers; up close the fastest re-engages. One answer
            // per drink: AI only re-arms once the player has stopped drinking.
            if (_estusPunishTimer > 0)
            {
                int[] punishers = { CB_PURSUIT, CB_SLIDE, CB_LEAP, backhandIndex, CB_THREEHIT };
                for (int i = 0; i < punishers.Length; i++)
                {
                    if (Ready(ready, punishers[i]))
                    {
                        _estusPunishTimer = 0;
                        _estusPunishConsumed = true;
                        return punishers[i];
                    }
                }
            }
            bool rolling = player.GetModPlayer<tsorcRevampPlayer>().isDodging;
            bool launched = player.velocity.Y < -3f && player.Center.Y < NPC.Center.Y - 24f;
            float awaySign = Math.Sign(player.Center.X - NPC.Center.X);      // side the player is on
            bool rollingAway = rolling && Math.Sign(player.velocity.X) == awaySign && Math.Abs(player.velocity.X) > 2f;
            bool rollingThrough = rolling && dist < MeleeRange + 20f;         // dodging through him at point-blank

            // Every branch below has to offer an answer from BOTH pools, because this runs for the
            // approach pool as well as the close one and `ready` is already filtered to whichever is
            // live. Naming a combo from the other pool just falls through to the weighted roll, so a
            // read with only one answer silently stops being reactive at half its distances — which
            // is what the old `dist > StabRange` roll-catch branch did: it could never fire, since
            // combos only ever started at 134px back when nothing was RangedStartOnly.
            if (launched)
            {
                // Popped into the air: catch them with the tracking leap, or juggle if already close.
                if (Ready(ready, CB_LEAP))
                {
                    return CB_LEAP;
                }
                if (Ready(ready, CB_UNDEROVER))
                {
                    return CB_UNDEROVER;
                }
            }
            // Player rolled through/behind at close range → spin covers every side
            if (rollingThrough && Ready(ready, CB_SPIN))
            {
                return CB_SPIN;
            }
            // Player rolling away → chase. Answer scales with the gap they just opened: the
            // full-arena run from far, the roll-catch leap at mid, a slide or the re-engaging
            // backhand when they only bought themselves a few pixels.
            if (rollingAway)
            {
                if (dist > StabRange + 90f && Ready(ready, CB_PURSUIT))
                {
                    return CB_PURSUIT;
                }
                if (dist > StabRange && Ready(ready, CB_ROLLCATCH))
                {
                    return CB_ROLLCATCH;
                }
                if (Ready(ready, CB_SLIDE))
                {
                    return CB_SLIDE;
                }
                if (Ready(ready, backhandIndex))
                {
                    return backhandIndex;
                }
            }
            return -1; // no live read — let the weighted roll pick a standard swing
        }

        static bool Ready(int[] ready, int idx) => idx >= 0 && idx < ready.Length && ready[idx] > 0;

        /// <summary>The pool index of a V2 combo at the current health: its half-health twin below 50%.</summary>
        protected virtual int HealthVariant(int comboIndex)
        {
            if (!HalfHealthMovesUnlocked)
            {
                return comboIndex;
            }

            switch (comboIndex)
            {
                case CB_JUDGMENT:
                    return CB_JUDGMENT_HALF;
                case CB_RIPOSTE:
                    return CB_RIPOSTE_HALF;
                default:
                    return comboIndex;
            }
        }

        ///<summary>Hard reach gate for the approach pool. Preferred bands are only a x2.0 / x0.4
        ///weight, so a gap-closer stays selectable well past the distance it can physically cross —
        ///and raising ComboMaxStartRange to 480 put every one of them in that position:
        ///
        ///  Cindering Leap / Roll-Catch  ReliableJumpStartRange: airtime (32t up + 22t down at 2x
        ///                               gravity) x the TopSpeed * 1.7 forward cap, plus the 24px
        ///                               standoff and blade reach: about 320px (370px in Wrath).
        ///  Sliding Thrust               its step-in is solved to end 120px past the target but
        ///                               capped at 380px, so 260px start range keeps the overshoot.
        ///
        ///Past those numbers the move lands short and the "gap closer" becomes a whiff in front of
        ///the player. Sunlight Pursuit is deliberately ungated: its run step ends the moment he is
        ///inside MeleeRange * 1.05, so it crosses whatever the gap actually is.
        ///Standing cuts also need the target near his height (see the end of this method).</summary>
        protected override bool CanSelectMeleeCombo(MeleeCombo combo, float distance, float healthFraction)
        {
            // Exactly one of each V2 pair is eligible: the half-health twin below 50%, the original above.
            if (combo.RuntimeV2Clip != null && !IsV2ClipEligible(combo.RuntimeV2Clip))
            {
                return false;
            }
            // The aerial moves start only from TickAerialEngagement, and only the staged one. No other
            // combo may start while the engagement is running.
            if (IsAerialComboName(combo.Name))
            {
                string stagedName = SkyLungeName;
                if (_aerialMove == AerialMove.Uppercut)
                {
                    stagedName = SkywardUppercutName;
                }
                else if (_aerialMove == AerialMove.Overhead)
                {
                    stagedName = HangingOverheadName;
                }
                return _aerialStartRequested && combo.Name == stagedName;
            }
            if (_aerialPhase != AerialPhase.None)
            {
                return false;
            }
            // This entry exists so the V2 network snapshot can resolve a dedicated clip by pool
            // index. It is never part of normal selection; Judgment's teleport opens the gate.
            if (combo.Name == JudgmentGuillotineName)
            {
                return _judgmentPending > 0;
            }
            if (combo.Name == RiposteCounterName)
            {
                return _riposteCounterPending;
            }
            //This was described as the enrage chain, but it was selectable for the entire fight.
            //Keep one unmistakable melee reveal for the second half of the fight.
            if (combo.Name == WrathFlurryName)
            {
                return HalfHealthMovesUnlocked;
            }
            // Lord's Verdict: both swords land on his floor height, so only start it grounded, with the
            // target on roughly that level.
            if (combo.Name == LordsVerdictName)
            {
                Player verdictTarget = Main.player[NPC.target];
                bool grounded = NPC.velocity.Y == 0f;
                float heightGap = Math.Abs(verdictTarget.Bottom.Y - NPC.Bottom.Y);
                return HalfHealthMovesUnlocked && grounded && heightGap <= LordsVerdictMaxHeightGap;
            }
            if (combo.Name == CinderingLeapName || combo.Name == RollCatchName)
            {
                float leapRange = ReliableJumpStartRange(combo.Steps[0]);
                return distance <= leapRange;
            }
            if (combo.Name == SlidingThrustName)
            {
                return distance <= SlidingThrustMaxStartRange;
            }

            // A standing cut sweeps the circle of its reach around his sword hand. If the target is
            // above or below that circle (on a platform, mid-jump) no step-in can connect, so pick
            // something else; the release check would only turn it into a feint.
            if (combo.Steps != null && combo.Steps.Length > 0 && IsStandingCutMotion(combo.Steps[0].Motion))
            {
                Player heightTarget = Main.player[NPC.target];
                float nearestTargetY = MathHelper.Clamp(NPC.Center.Y, heightTarget.Hitbox.Top, heightTarget.Hitbox.Bottom);
                float verticalGap = Math.Abs(nearestTargetY - NPC.Center.Y);
                float cutReach = ComboReachBase * 0.7f * combo.Steps[0].ReachMult + MeleeBladeWidth * 0.5f;
                if (verticalGap > cutReach)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Which timing twin of a V2 clip may be picked right now.</summary>
        protected virtual bool IsV2ClipEligible(PuppetAttackClip clip)
        {
            bool halfHealthTwin = clip == JudgmentGuillotineHalfV2
                || clip == RiposteCounterHalfV2;
            return halfHealthTwin == HalfHealthMovesUnlocked;
        }

        /// <summary>Grounded sword cuts that swing around his hand where he stands: the moves the release
        /// range check, the step-in solve and the height gate apply to. Leaps, dashes and runs are not.</summary>
        static bool IsStandingCutMotion(ComboMotion motion)
        {
            switch (motion)
            {
                case ComboMotion.OverheadArc:
                case ComboMotion.UnderhandArc:
                case ComboMotion.HorizontalSweep:
                case ComboMotion.VerticalChop:
                case ComboMotion.GroundSlam:
                case ComboMotion.Spin:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Would this step's blade reach the target from here? Release range check and whiff
        /// gate. The cut sweeps a circle of its reach (plus half the blade's width) around his hand; the
        /// hand advances by the step-in covered while the blade is live (about 80% of a Weighted step-in)
        /// or the constant push over the live ticks. Tested against the nearest point of the target's
        /// hitbox, so it also fails for a target above or below the circle. Server-side decisions only.</summary>
        bool WouldStepConnect(MeleeComboStep step, Player target)
        {
            if (target == null || !target.active || target.dead)
            {
                return false;
            }

            float horizontalGap = target.Center.X - NPC.Center.X;
            float gapDistance = Math.Abs(horizontalGap);
            int towardTarget = horizontalGap >= 0f ? 1 : -1;

            // Ground covered before the blade goes harmless. Weighted step-in: the live share of the
            // curve's area, in/3 + the decay's integral up to the 30%-of-peak cut, over the whole curve.
            float liveTravel = 0f;
            if (step.StepInDistance > 0f && step.Ease == SwingEaseStyle.Weighted && step.EaseOutDecay > 0f)
            {
                float decay = step.EaseOutDecay;
                float easeInArea = step.EaseInTicks / 3f;
                float liveDecayArea = step.EaseOutTicks * (1f - RefinedArmedSpeedShare) / decay;
                float wholeDecayArea = step.EaseOutTicks * (1f - (float)Math.Exp(-decay)) / decay;
                float liveShare = (easeInArea + liveDecayArea) / (easeInArea + wholeDecayArea);
                liveTravel = step.StepInDistance * liveShare;
            }
            else if (step.ForwardPushMult > 0f)
            {
                float liveTicks = step.AttackTicks;
                if (step.HitWindowEnd > 0f)
                {
                    liveTicks = step.AttackTicks * step.HitWindowEnd;
                }
                liveTravel = ComboForwardPushTopSpeed * step.ForwardPushMult * liveTicks;
            }

            // He never steps past the target's centre; the cut sweeps around wherever the hand ends up.
            float handTravel = Math.Min(liveTravel, gapDistance);
            Vector2 handPosition = new Vector2(NPC.Center.X + towardTarget * handTravel, NPC.Center.Y);

            Rectangle targetBox = target.Hitbox;
            float nearestX = MathHelper.Clamp(handPosition.X, targetBox.Left, targetBox.Right);
            float nearestY = MathHelper.Clamp(handPosition.Y, targetBox.Top, targetBox.Bottom);
            float offsetX = nearestX - handPosition.X;
            float offsetY = nearestY - handPosition.Y;

            float reach = ComboReachBase * 0.7f * step.ReachMult + MeleeBladeWidth * 0.5f;
            bool connects = offsetX * offsetX + offsetY * offsetY <= reach * reach;
            return connects;
        }

        /// <summary>Solves a Weighted cut's step-in at release against the live gap, so the cut ends with
        /// the target StepInCloseTo px from his centre: never less than StepInMin (the cut still steps),
        /// never more than the authored maximum. Server only; the step reaches clients in the snapshot.</summary>
        void SolveStepIn(ref MeleeComboStep step, Player target, float maxStepIn)
        {
            float gapDistance = Math.Abs(target.Center.X - NPC.Center.X);
            float wantedStepIn = gapDistance - StepInCloseTo;
            step.StepInDistance = MathHelper.Clamp(wantedStepIn, StepInMin, maxStepIn);
        }

        // Server-authoritative, movement-only pursuit inserted into the normal inter-step pause.
        // It does not consume or replace the upcoming authored swipe, which preserves the alternating
        // shared endpoints and prevents a whiff from creating an extra damaging attack.
        bool _flurryPursuitPending;
        bool _flurryPursuitActive;
        bool _flurryPursuitAirborne;
        int _flurryPursuitRunTicks;
        int _flurryPursuitAirTicks;
        float _flurryPursuitVelocityX;
        int _flurryPursuitLockedDirection = 1;
        // Chained hops taken in this pause. Server-only decision, so it is not synced.
        int _flurryPursuitHops;

        ///<summary>After every ordinary Wrath Flurry swipe, decide whether its inter-step pause needs
        ///a run-and-jump pursuit. The final authored leap already closes distance and is left alone.
        ///PuppetNPC calls this on the server only: clients predict the continuation, adopt a declined
        ///hit-confirm as a recovery, and hold the pause through the synced pursuit flags.</summary>
        protected override bool ShouldContinueMeleeCombo(
            string comboName, int nextStepIndex, Player target, bool previousStepHit)
        {
            // A release feint (ModifyOpeningMeleeComboStep) ends the whole combo: the rest of the string
            // was authored to follow a real cut.
            if (ActiveMeleeComboMotion == ComboMotion.Feint)
            {
                return false;
            }

            // Half-health hit-confirm follow-up (appended in CustomizeMeleeCombo): it plays only if the
            // string ender connected, and then only HitConfirmFollowUpChance of the time.
            if (nextStepIndex == _hitConfirmStepIndex)
            {
                bool followUp = previousStepHit && Main.rand.NextFloat() < HitConfirmFollowUpChance;
                return followUp;
            }

            // Whiff gate: after a miss, the next cut of a string (and Roll-Catch's slam after its leap) plays
            // only if it can still reach from here with its full step-in. Checked before the pause re-faces,
            // so a player who rolled through or away ends the string instead of eating a free follow-up.
            bool whiffGated = comboName == UnderOverName || comboName == ThreeHitName || comboName == RollCatchName;
            if (whiffGated && !previousStepHit)
            {
                MeleeComboStep nextStep = ActiveMeleeComboStepAt(nextStepIndex);
                bool nextCanConnect = WouldStepConnect(nextStep, target);
                if (!nextCanConnect)
                {
                    return false;
                }
            }

            if (comboName == WrathFlurryName
                && nextStepIndex < FlurryFinaleStepIndex
                && (ActiveMeleeComboMotion == ComboMotion.UnderhandArc
                    || ActiveMeleeComboMotion == ComboMotion.OverheadArc))
            {
                _flurryPursuitPending = !previousStepHit
                    && target != null && target.active && !target.dead
                    && NPC.Distance(target.Center) > FlurryPursuitTriggerRange;
                if (Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }
            }
            return base.ShouldContinueMeleeCombo(comboName, nextStepIndex, target, previousStepHit);
        }

        /// <summary>Solves the next cut's step-in against the gap after the pause re-faced him. The step
        /// still holds its authored maximum here (each activation runs on a fresh copy of the pool).</summary>
        protected override void ModifyNextMeleeComboStep(
            string comboName, int nextStepIndex, Player target, ref MeleeComboStep nextStep)
        {
            bool shapedStepIn = nextStep.StepInDistance > 0f && nextStep.Ease == SwingEaseStyle.Weighted;
            if (!shapedStepIn)
            {
                return;
            }

            float maxStepIn = nextStep.StepInDistance;

            // Wrath Flurry swipes may surge further at a target still out of blade reach when the pause
            // ends (a pursuit that landed short, or no pursuit because the swipe hit).
            bool flurrySwipe = comboName == WrathFlurryName
                && (nextStep.Motion == ComboMotion.UnderhandArc || nextStep.Motion == ComboMotion.OverheadArc);
            if (flurrySwipe)
            {
                float nextReach = ComboReachBase * 0.7f * nextStep.ReachMult;
                bool outOfReach = NPC.Distance(target.Center) > nextReach;
                if (outOfReach)
                {
                    maxStepIn = FlurrySwipeSurgeStepIn;
                }
            }

            SolveStepIn(ref nextStep, target, maxStepIn);
            NPC.netUpdate = true;
        }

        /// <summary>Release range check, run on the server as the tell ends. A standing cut that cannot
        /// reach even with its full step-in becomes a feint: the tell pose held for ReleaseFeintTicks with no
        /// hitbox, then a short recovery, so he never swings at air in front of a player who backed off.
        /// Otherwise the cut's step-in is solved against the gap, and Sliding Thrust's dash is solved to end
        /// past the target. Exempt: Flurry (its swipes chase), Verdict and the aerial moves (their own staging),
        /// and the two V2 punishes, which place him themselves.</summary>
        protected override void ModifyOpeningMeleeComboStep(string comboName, Player target, ref MeleeComboStep openingStep)
        {
            bool exempt = comboName == WrathFlurryName
                || comboName == LordsVerdictName
                || comboName == JudgmentGuillotineName
                || comboName == RiposteCounterName
                || IsAerialComboName(comboName);
            if (exempt || target == null || !target.active || target.dead)
            {
                return;
            }

            bool standingCut = IsStandingCutMotion(openingStep.Motion);
            if (standingCut && !WouldStepConnect(openingStep, target))
            {
                openingStep.Motion = ComboMotion.Feint;
                openingStep.AttackTicks = ReleaseFeintTicks;
                openingStep.StepInDistance = 0f;
                openingStep.ForwardPushMult = 0f;
                openingStep.PostStepPause = 0;
                NPC.netUpdate = true;
                return;
            }

            bool shapedStepIn = openingStep.StepInDistance > 0f && openingStep.Ease == SwingEaseStyle.Weighted;
            if (!shapedStepIn)
            {
                return;
            }

            if (openingStep.Motion == ComboMotion.JoustDash)
            {
                // Aim the dash to finish SlidingThrustOvershoot px beyond the target: standing still gets
                // hit, and the counter is rolling through it, not stepping back.
                float gapDistance = Math.Abs(target.Center.X - NPC.Center.X);
                float dashDistance = gapDistance + SlidingThrustOvershoot;
                openingStep.StepInDistance = MathHelper.Clamp(dashDistance, SlidingThrustOvershoot, openingStep.StepInDistance);

                // A dash stays live while the body still travels, not just while the arm is fast: down to
                // SlidingThrustLiveSpeedShare of peak speed, ln(1/share)/k of the decay. Set here, after
                // the half-health rescale, because that rescale recomputes the window at 30%.
                float liveDecayTicks = openingStep.EaseOutTicks * (float)Math.Log(1f / SlidingThrustLiveSpeedShare) / openingStep.EaseOutDecay;
                openingStep.HitWindowEnd = (openingStep.EaseInTicks + liveDecayTicks) / openingStep.AttackTicks;
            }
            else
            {
                SolveStepIn(ref openingStep, target, openingStep.StepInDistance);
            }
            NPC.netUpdate = true;
        }

        int _hitConfirmStepIndex = -1;  // index of the appended follow-up in the active combo, or -1 (server only)
        protected int HitConfirmStepIndex => _hitConfirmStepIndex;
        int _delayedSwingHoldTicks;     // synced; rolled in OnMeleeComboStarted, spent in AI
        bool _delayedSwingGlinted;
        int _estusPunishTimer;          // server only
        bool _estusPunishConsumed;

        ///<summary>Half-health pressure, applied to the per-activation copy TryStartMeleeCombo cloned (so
        ///nothing leaks into the static GwynCombos table): strikes 25% faster, pauses and recovery 25%
        ///shorter, hyper-armor through the pauses, and the hit-confirm follow-up on the string enders.
        ///Skipped: Wrath Flurry (it only exists below 50%, and FlurryRecoveryWalking's landing beat is
        ///keyed to its authored 180t recovery), V2 clips (their pool twins carry the timing), and
        ///motions whose AttackTicks is a physics timeout (leaps, uppercut, run) or a fixed spin rate.</summary>
        protected override void CustomizeMeleeCombo(ref MeleeCombo combo, float healthFraction)
        {
            base.CustomizeMeleeCombo(ref combo, healthFraction);
            _hitConfirmStepIndex = -1;

            // Each activation owns a cloned step array. Keep the shared pool unchanged for rematches.
            bool regularFight = GetType() == typeof(Gwyn) && !TooEarly;
            if (!regularFight && combo.Steps != null)
            {
                for (int i = 0; i < combo.Steps.Length; i++)
                {
                    combo.Steps[i].ExpertDamageOverride = 0;
                }
            }

            if (!HalfHealthMovesUnlocked)
            {
                return;
            }

            combo.HyperArmor = true;
            // Lord's Verdict is half-health only and its strike is timed to the giant sword's slam, so it keeps its own timing.
            if (combo.RuntimeV2Clip != null || combo.Name == WrathFlurryName || combo.Name == LordsVerdictName || combo.Steps == null)
            {
                return;
            }

            for (int i = 0; i < combo.Steps.Length; i++)
            {
                MeleeComboStep step = combo.Steps[i];

                if (step.Ease == SwingEaseStyle.Weighted && step.EaseOutDecay > 0f)
                {
                    RescaleWeightedStep(ref step, HalfHealthStrikeSpeedMult, HalfHealthRecoveryMult);
                }
                else if (step.Motion == ComboMotion.GroundSlam)
                {
                    // Roll-Catch's Whip slam: a plain arc over AttackTicks.
                    step.AttackTicks = Math.Max(6, (int)Math.Round(step.AttackTicks / HalfHealthStrikeSpeedMult));
                }

                combo.Steps[i] = step;
            }

            int authoredRecovery = combo.RecoveryTicks;
            if (authoredRecovery <= 0)
            {
                authoredRecovery = MeleeRecoveryTicks;
            }

            combo.RecoveryTicks = Math.Max(1, (int)Math.Round(authoredRecovery * HalfHealthRecoveryMult));

            bool stringEnder = combo.Name == UnderOverName
                || combo.Name == ThreeHitName
                || combo.Name == CinderfallName;
            if (!stringEnder)
            {
                return;
            }

            // Hit-confirm follow-up: a rising cut from the ender's lowered end pose (shared endpoints, no
            // re-raise). ShouldContinueMeleeCombo plays it only if the ender connected.
            int enderIndex = combo.Steps.Length - 1;
            MeleeComboStep[] extendedSteps = new MeleeComboStep[combo.Steps.Length + 1];
            Array.Copy(combo.Steps, extendedSteps, combo.Steps.Length);
            extendedSteps[enderIndex].PostStepPause = HitConfirmPauseTicks;
            extendedSteps[enderIndex + 1] = WeightedSwordSwing(ComboMotion.UnderhandArc, 0,
                HitConfirmEaseIn, HitConfirmEaseOut, HitConfirmDecay, 0,
                HitConfirmDamage, HitConfirmReach, HitConfirmStepIn);
            if (regularFight)
            {
                extendedSteps[enderIndex + 1].ExpertDamageOverride = HitConfirmExpertDamage;
            }
            combo.Steps = extendedSteps;
            _hitConfirmStepIndex = enderIndex + 1;
        }

        /// <summary>Speeds a Weighted swing up by strikeMult: both ramps shrink, so peak speed rises by
        /// that factor and the hit window keeps its share. The pause shrinks by pauseMult but never
        /// brings the next live window inside MinTicksBetweenLiveWindows of this one ending.</summary>
        protected static void RescaleWeightedStep(ref MeleeComboStep step, float strikeMult, float pauseMult)
        {
            step.EaseInTicks = Math.Max(3, (int)Math.Round(step.EaseInTicks / strikeMult));
            step.EaseOutTicks = Math.Max(6, (int)Math.Round(step.EaseOutTicks / strikeMult));
            step.AttackTicks = step.EaseInTicks + step.EaseOutTicks;

            float armedSettleTicks = step.EaseOutTicks * (float)Math.Log(1f / RefinedArmedSpeedShare) / step.EaseOutDecay;
            step.HitWindowEnd = (step.EaseInTicks + armedSettleTicks) / step.AttackTicks;

            if (step.PostStepPause > 0)
            {
                int liveTicks = (int)Math.Ceiling(step.HitWindowEnd * step.AttackTicks);
                int tailTicks = step.AttackTicks - liveTicks;
                int scaledPause = (int)Math.Round(step.PostStepPause * pauseMult);
                int minimumPause = Math.Max(1, MinTicksBetweenLiveWindows - tailTicks);
                step.PostStepPause = Math.Max(scaledPause, minimumPause);
            }
        }

        void TickFlurryPursuit()
        {
            bool inFlurryPause = Phase == AttackPhase.MeleeComboPause
                && ActiveMeleeComboName == WrathFlurryName;
            if (!inFlurryPause)
            {
                if (_flurryPursuitPending || _flurryPursuitActive)
                {
                    ResetFlurryPursuit(releasePause: false);
                }
                return;
            }

            // Clients mirror the synced run/flight. The pursuit decision is the server's: it rests on the
            // server-only blade result, and PuppetNPC only calls ShouldContinueMeleeCombo there.
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                if (_flurryPursuitActive)
                {
                    if (_flurryPursuitAirborne)
                    {
                        _flurryPursuitAirTicks++;
                        NPC.velocity.X = _flurryPursuitVelocityX;
                        NPC.direction = _flurryPursuitLockedDirection;
                        NPC.spriteDirection = _flurryPursuitLockedDirection;
                    }
                    else
                    {
                        _flurryPursuitRunTicks++;
                    }
                    EmitFlurryPursuitTravelDust();
                }
                return;
            }

            if (_flurryPursuitPending)
            {
                _flurryPursuitPending = false;
                _flurryPursuitActive = true;
                _flurryPursuitAirborne = false;
                _flurryPursuitRunTicks = 0;
                _flurryPursuitAirTicks = 0;
                _flurryPursuitVelocityX = 0f;
                SetAttackLabel("Wrath Flurry — Pursuit", 90);
                NPC.netUpdate = true;
            }

            if (!_flurryPursuitActive)
            {
                return;
            }

            Player target = Main.player[NPC.target];
            if (target == null || !target.active || target.dead)
            {
                ResetFlurryPursuit(releasePause: true);
                return;
            }

            if (!_flurryPursuitAirborne)
            {
                _flurryPursuitRunTicks++;
                int towardTarget = target.Center.X < NPC.Center.X ? -1 : 1;
                NPC.direction = towardTarget;
                NPC.spriteDirection = towardTarget;

                bool grounded = NPC.velocity.Y == 0f;
                bool heightAccessible = NPC.Center.Y - target.Center.Y < 48f;
                bool backInReach = NPC.Distance(target.Center) <= FlurryPursuitTriggerRange;
                if (_flurryPursuitRunTicks >= FlurryPursuitMinRunTicks
                    && grounded && heightAccessible && backInReach)
                {
                    ResetFlurryPursuit(releasePause: true);
                    return;
                }

                bool canLaunch = TrySolveFlurryPursuitLaunch(target,
                    out float launchVelocityX,
                    out float launchUpSpeed);
                // Jump as soon as a ballistic line exists. An out-of-range gap still launches at the
                // 11px/t cap and keeps tracking; waiting to run into range is what made him slow.
                if (grounded && _flurryPursuitRunTicks >= FlurryPursuitMinRunTicks
                    && canLaunch)
                {
                    BeginFlurryPursuitJump(launchVelocityX, launchUpSpeed, towardTarget);
                }
                else if (grounded && _flurryPursuitRunTicks >= FlurryPursuitMaxRunTicks
                    && !canLaunch)
                {
                    // A target more than the maximum jump height above Gwyn has no real ballistic
                    // solution. Do not deadlock the combo pause; SF4 got its full run window, then
                    // the next authored swipe is allowed to proceed normally.
                    ResetFlurryPursuit(releasePause: true);
                    return;
                }
            }
            else
            {
                _flurryPursuitAirTicks++;
                NPC.direction = _flurryPursuitLockedDirection;
                NPC.spriteDirection = _flurryPursuitLockedDirection;

                // Track the whole flight: this hop carries no hitbox, so homing is pressure, not an
                // undodgeable hit. The solver stops correcting inside the last 6 ticks of airtime.
                if (TrySolveRemainingFlurryPursuitVelocity(target, out float desiredVelocityX))
                {
                    _flurryPursuitVelocityX = MathHelper.Lerp(
                        _flurryPursuitVelocityX,
                        desiredVelocityX,
                        FlurryPursuitTrackingStrength);
                }
                NPC.velocity.X = _flurryPursuitVelocityX;

                bool landed = _flurryPursuitAirTicks > 4
                    && NPC.velocity.Y == 0f
                    && Collision.TileCollision(NPC.position, Vector2.UnitY,
                        NPC.width, NPC.height).Y < 1f;
                if (landed)
                {
                    SpawnFlurryPursuitDust(14, 1.45f);

                    // Still out of reach (the player kept running): kick off again instead of
                    // swiping at air. FlurryPursuitMaxExtraHops bounds it so the flurry resumes.
                    bool stillOutOfReach = NPC.Distance(target.Center) > FlurryPursuitTriggerRange;
                    if (stillOutOfReach && _flurryPursuitHops < FlurryPursuitMaxExtraHops)
                    {
                        _flurryPursuitHops++;
                        _flurryPursuitAirborne = false;
                        _flurryPursuitRunTicks = 0;
                        _flurryPursuitAirTicks = 0;
                        NPC.netUpdate = true;
                        return;
                    }

                    ResetFlurryPursuit(releasePause: true);
                    return;
                }
            }

            EmitFlurryPursuitTravelDust();
        }

        bool TrySolveFlurryPursuitLaunch(
            Player target,
            out float velocityX,
            out float upSpeed)
        {
            float gravity = NPC.gravity > 0f ? NPC.gravity : 0.3f;
            int direction = target.Center.X < NPC.Center.X ? -1 : 1;
            float targetLead = MathHelper.Clamp(
                target.velocity.X * FlurryPursuitTargetLeadTicks,
                -FlurryPursuitTargetLeadMax,
                FlurryPursuitTargetLeadMax);
            float landingX = target.Center.X + targetLead
                - direction * FlurryPursuitLandingStandoff;
            float horizontalGap = Math.Abs(landingX - NPC.Center.X);

            // Launch hard enough for BOTH the height and the distance. Height: v = sqrt(2g*rise).
            // Distance: flat-ground airtime is 2u/g, so covering the gap at the 11px/t cap needs
            // u = g*gap / (2*cap). Short gaps clamp to the 5.5 minimum, a fast ~37-tick hop.
            float rise = Math.Max(0f, NPC.Bottom.Y - target.Bottom.Y);
            float riseSpeed = (float)Math.Sqrt(2f * gravity * (rise + 16f)) + 0.5f;
            float distanceSpeed = gravity * horizontalGap / (2f * FlurryPursuitMaxLeapSpeed);
            float neededUpSpeed = Math.Max(riseSpeed, distanceSpeed);
            upSpeed = MathHelper.Clamp(neededUpSpeed,
                FlurryPursuitMinUpSpeed,
                FlurryPursuitMaxUpSpeed);

            float landingDeltaY = target.Bottom.Y - NPC.Bottom.Y;
            float discriminant = upSpeed * upSpeed + 2f * gravity * landingDeltaY;
            if (discriminant < 0f)
            {
                velocityX = 0f;
                return false;
            }

            float airtime = (upSpeed + (float)Math.Sqrt(discriminant)) / gravity;
            float rawVelocityX = (landingX - NPC.Center.X) / Math.Max(1f, airtime);
            float maxVelocityX = FlurryPursuitMaxLeapSpeed;
            velocityX = MathHelper.Clamp(rawVelocityX, -maxVelocityX, maxVelocityX);
            return true;
        }

        bool TrySolveRemainingFlurryPursuitVelocity(Player target, out float velocityX)
        {
            float gravity = NPC.gravity > 0f ? NPC.gravity : 0.3f;
            float landingDeltaY = target.Bottom.Y - NPC.Bottom.Y;
            float discriminant = NPC.velocity.Y * NPC.velocity.Y + 2f * gravity * landingDeltaY;
            if (discriminant < 0f)
            {
                velocityX = _flurryPursuitVelocityX;
                return false;
            }

            float remainingTicks = (-NPC.velocity.Y + (float)Math.Sqrt(discriminant)) / gravity;
            if (remainingTicks < 6f)
            {
                velocityX = _flurryPursuitVelocityX;
                return false;
            }

            float targetLead = MathHelper.Clamp(
                target.velocity.X * FlurryPursuitTargetLeadTicks,
                -FlurryPursuitTargetLeadMax,
                FlurryPursuitTargetLeadMax);
            float landingX = target.Center.X + targetLead
                - _flurryPursuitLockedDirection * FlurryPursuitLandingStandoff;
            float rawVelocityX = (landingX - NPC.Center.X) / remainingTicks;
            float maxVelocityX = FlurryPursuitMaxLeapSpeed;
            velocityX = MathHelper.Clamp(rawVelocityX, -maxVelocityX, maxVelocityX);

            // Never reverse through the player during correction. A side-switch is answered by the
            // normal re-face on landing before the next authored swipe starts.
            if (Math.Abs(velocityX) > 0.05f
                && Math.Sign(velocityX) != _flurryPursuitLockedDirection)
            {
                velocityX = 0f;
            }
            return true;
        }

        void BeginFlurryPursuitJump(float velocityX, float upSpeed, int direction)
        {
            _flurryPursuitAirborne = true;
            _flurryPursuitAirTicks = 0;
            _flurryPursuitVelocityX = velocityX;
            _flurryPursuitLockedDirection = direction < 0 ? -1 : 1;
            NPC.direction = _flurryPursuitLockedDirection;
            NPC.spriteDirection = _flurryPursuitLockedDirection;
            NPC.noGravity = false;
            NPC.velocity = new Vector2(velocityX, -upSpeed);
            SpawnFlurryPursuitDust(12, 1.65f);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.55f, Pitch = -0.25f }, NPC.Center);
            }
            NPC.netUpdate = true;
        }

        void ResetFlurryPursuit(bool releasePause)
        {
            _flurryPursuitPending = false;
            _flurryPursuitActive = false;
            _flurryPursuitAirborne = false;
            _flurryPursuitRunTicks = 0;
            _flurryPursuitAirTicks = 0;
            _flurryPursuitVelocityX = 0f;
            _flurryPursuitHops = 0;
            if (releasePause && Phase == AttackPhase.MeleeComboPause)
            {
                PhaseTimer = 1;
                NPC.velocity.X *= 0.35f;
            }
            if (Main.netMode == NetmodeID.Server)
            {
                NPC.netUpdate = true;
            }
        }

        void EmitFlurryPursuitTravelDust()
        {
            if (Main.dedServ)
            {
                return;
            }
            int interval = _flurryPursuitAirborne ? 3 : 2;
            int timer = _flurryPursuitAirborne ? _flurryPursuitAirTicks : _flurryPursuitRunTicks;
            if (timer % interval == 0)
            {
                SpawnFlurryPursuitDust(_flurryPursuitAirborne ? 1 : 2,
                    _flurryPursuitAirborne ? 1.05f : 1.2f);
            }
        }

        void SpawnFlurryPursuitDust(int count, float scale)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int i = 0; i < count; i++)
            {
                Vector2 position = NPC.Bottom + new Vector2(
                    Main.rand.NextFloat(-NPC.width * 0.35f, NPC.width * 0.35f),
                    Main.rand.NextFloat(-5f, 1f));
                Vector2 velocity = new Vector2(
                    -NPC.velocity.X * Main.rand.NextFloat(0.08f, 0.2f),
                    Main.rand.NextFloat(-2.2f, -0.5f));
                int dustType = Main.rand.NextBool(3) ? DustID.GoldFlame : DustID.Torch;
                Dust dust = Dust.NewDustPerfect(position, dustType, velocity, 70, default,
                    scale * Main.rand.NextFloat(0.8f, 1.2f));
                dust.noGravity = true;
            }
        }

        // ── Kept systems (original distances) ────────────────────────────────────
        const float DefenseRingRadius = 1000f; // beyond this: defense 9999
        const int FightableDefense = 130;      // the old post-sword value; the sword mechanic is removed
        const float CowardRingRadius = 2000f;  // beyond this: Coward's Affliction (after grace)
        const float CompressedCowardRingRadius = CowardRingRadius * 0.5f;
        const int CowardRingShrinkTicks = 180;
        const int CowardRingHoldTicks = 16 * 60;
        const int CowardRingExpandTicks = 180;
        const int CowardRingCompressionTotalTicks = CowardRingShrinkTicks
            + CowardRingHoldTicks + CowardRingExpandTicks;
        // ── Rain of Death: anchored to the ARENA, not to Gwyn ────────────────────
        // The trigger used to be NPC.Distance(player), which meant the hazard switched on and off
        // as Gwyn's own pathing drifted toward or away from a stationary player — the player could
        // not learn where it was safe to stand, because "safe" moved with the boss. Capturing the
        // spawn point once and measuring from there gives a fixed, learnable arena boundary, the
        // same contract Artorias uses for its ring (see Artorias.OnSpawn / _ringCenter).
        const float RainOfDeathRange = 600f;   // distance from the ARENA CENTRE, not from Gwyn
        protected virtual float RainOfDeathStartRange => RainOfDeathRange;
        //One orb every 12 ticks = 10 per 2 seconds; every 8 ticks (15 per 2s) once Wrath ignites.
        const int RainIntervalTicks = 12;
        const int RainIntervalTicksWrath = 8;
        //Half-width of the band the orbs fall through, so the full spread is 1000px.
        const float RainHalfWidth = 500f;
        const float RainSpawnHeight = -650f;

        Vector2 _arenaCenter;
        bool _arenaCenterSet;
        int _cowardRingCompressionTimer;
        int _rainTimer;
        bool _rainAnnounced;

        ///<summary>Centre of the horizontal band the orbs fall through. Anchored to the PLAYER, not
        ///to the arena centre, because the two cannot both be arena-anchored: the rain only starts
        ///once the player is more than RainOfDeathRange (600px) from the centre, so a band of
        ///+-RainHalfWidth (500px) around that same centre would never contain the person it is
        ///meant to punish. Trigger stays arena-anchored so "where is it safe to stand" is fixed and
        ///learnable; coverage tracks the player so the hazard actually reaches them.</summary>
        float RainBandCenterX => Main.player[NPC.target].Center.X;

        ///<summary>The fixed arena centre, captured the first tick Gwyn exists. Falls back to his
        ///live position until then so nothing can read a zero vector.</summary>
        Vector2 ArenaCenter => _arenaCenterSet ? _arenaCenter : NPC.Center;

        /// <summary>The outer coward ring smoothly compresses once per Unbroken Advance: 3 seconds
        ///from 2,000px to 1,000px, 16 seconds held, then a 3-second restoration. The timer itself
        ///is synchronized so both its collision rule and its dust wall agree in multiplayer.</summary>
        float CurrentCowardRingRadius
        {
            get
            {
                if (_cowardRingCompressionTimer <= 0)
                {
                    return CowardRingRadius;
                }

                int elapsed = CowardRingCompressionTotalTicks - _cowardRingCompressionTimer;
                if (elapsed < CowardRingShrinkTicks)
                {
                    float progress = elapsed / (float)CowardRingShrinkTicks;
                    return MathHelper.Lerp(CowardRingRadius, CompressedCowardRingRadius,
                        MathHelper.SmoothStep(0f, 1f, progress));
                }

                elapsed -= CowardRingShrinkTicks;
                if (elapsed < CowardRingHoldTicks)
                {
                    return CompressedCowardRingRadius;
                }

                elapsed -= CowardRingHoldTicks;
                float restoreProgress = MathHelper.Clamp(elapsed / (float)CowardRingExpandTicks, 0f, 1f);
                return MathHelper.Lerp(CompressedCowardRingRadius, CowardRingRadius,
                    MathHelper.SmoothStep(0f, 1f, restoreProgress));
            }
        }
        // An instant kill for fighting him out of order: a sentinel, not a balance number, so it stays raw.
        const int TooEarlyDamage = 10000;
        const float ProximityDebuffRange = 700f;

        int RainOfDeathDamage
        {
            get
            {
                if (TooEarly)
                {
                    return TooEarlyDamage;
                }

                int rainExpertDamage = ScaleAttackDamage(RainOfDeathExpertDamage);
                return ExpertDamage.Projectile(rainExpertDamage);
            }
        }

        protected virtual bool TooEarly =>
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Artorias>())) ||
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Seath.SeathTheScalelessHead>())) ||
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<EarthFiendLich>())) ||
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<FireFiendMarilith>())) ||
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<WaterFiendKraken>())) ||
            !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<GhostWyvernMage.WyvernMageShadow>()));

        int protectedHoldTimer;   // keeps the 9999 penalty (and the broadcast) from re-triggering every tick
        float cowardGraceTimer = 90;
        bool announcedCoward;

        protected virtual bool HalfHealthMovesUnlocked => NPC.life <= NPC.lifeMax * 0.50f;

        // Tuning seams for variants of this fight. Each default leaves Gwyn's own numbers unchanged.
        protected virtual int ScaleCooldown(int ticks) => ticks;
        // Scales an Expert hit; callers convert the result with ExpertDamage.Projectile.
        protected virtual int ScaleAttackDamage(int baseDamage) => baseDamage;
        // Summoned casts ask before starting and report when they do, so a variant can space them out.
        protected virtual bool SummonedCastAllowed => true;
        protected virtual void OnSummonedCastStarted(int busyTicks) { }
        protected virtual void OnFlashStepFinished(Player target) { }
        protected virtual void OnFinalDeath()
        {
            tsorcRevampWorld.InitiateTheEnd();
            Systems.CreditsRoll.StartAfterGwyn();
        }

        /// <summary>True while any bespoke set-piece owns the boss.</summary>
        protected bool SetPieceRunning => _stormTimer > 0 || _plungeTimer > 0 || _riposteTimer > 0
            || _advanceTimer > 0 || _gravityTimer > 0 || _judgmentTeleportTimer > 0
            || _spearJumpActive || _flurryPursuitActive;

        /// <summary>Drops every bespoke set-piece so a scripted phase change can take over at once.
        /// Pair with OnStagger, which clears the shared combo machine.</summary>
        protected void ClearSetPieces()
        {
            _stormTimer = 0;
            _gravityTimer = 0;
            _advanceTimer = 0;
            _riposteTimer = 0;
            _riposteCounterPending = false;
            _judgmentTeleportTimer = 0;
            _judgmentPending = 0;
            _spearJumpActive = false;
            _spearFollowupsRemaining = 0;
            _plungeTimer = 0;
            _plungePhase = 0;
            _aerialPhase = AerialPhase.None;
            _aerialTimer = 0;
            ResetFlurryPursuit(releasePause: false);
            Flight?.RequestLand();
            NPC.noGravity = false;
        }

        NPCDespawnHandler despawnHandler;

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 1;
            // Lord's Embrace gets three times its former cached body trail: 72 positions sampled
            // every other tick produce 36 echoes. Other moves retain their original first 24 slots.
            NPCID.Sets.TrailCacheLength[NPC.type] = 72;
            NPCID.Sets.TrailingMode[NPC.type] = 0;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire3] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.CursedInferno] = true;
        }

        public override void SetDefaults()
        {
            NPC.aiStyle = -1;
            NPC.knockBackResist = 0;
            ExpertDamage.Contact(NPC, 0); // all damage via weapon hitboxes
            NPC.defense = FightableDefense;
            NPC.height = 40;
            NPC.width = 30;
            NPC.lifeMax = 750000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath1;
            NPC.value = 2000000;
            NPC.rarity = 44;
            NPC.boss = true;
            NPC.lavaImmune = true;
            Music = 12;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.Gwyn.DespawnHandler"), Color.OrangeRed, DustID.Torch);

            tsorcRevampGlobalNPC gwynGlobalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            gwynGlobalNPC.Agility = 0.35f; // proactive dodges (see EvadesProjectiles)
            gwynGlobalNPC.NavSearchRadius = 80;

            // On-hit dodgeroll bundle, same family as Artorias — the Lord does not stand in combos
            EvasiveProfile.RedKnight(gwynGlobalNPC);
        }

        protected override bool EvadesProjectiles => true;

        // Sword-hit debuffs, delivered by PuppetMeleeHitbox on the hit player's machine. Every sword hit
        // fractures armor for a minute and sets the player on fire; an aerial hit also Cripples (no extra
        // jumps or rocket boots, which stops the aerial engagement re-triggering on the same hops), a
        // ground hit breaks spirit (knockback resistance) instead. Body contact applies nothing: it only
        // deals damage during Unbroken Advance. AerialStrikeActive reads the synced aerial/plunge state.
        const int MeleeHitDebuffTicks = 7 * 60;
        const int MeleeHitFracturingArmorTicks = 60 * 60;

        public void OnHumanoidMeleeHit(Player target)
        {
            target.AddBuff(ModContent.BuffType<FracturingArmor>(), MeleeHitFracturingArmorTicks, false);
            target.AddBuff(BuffID.OnFire, MeleeHitDebuffTicks, false);

            if (AerialStrikeActive)
            {
                target.AddBuff(ModContent.BuffType<Crippled>(), MeleeHitDebuffTicks, false);
            }
            else
            {
                target.AddBuff(ModContent.BuffType<BrokenSpirit>(), MeleeHitDebuffTicks, false);
            }
        }

        public override void OnSpawn(IEntitySource source)
        {
            //Captured here rather than in SetDefaults: SetDefaults runs before the NPC is placed,
            //so NPC.Center is not yet the arena position.
            _arenaCenter = NPC.Center;
            _arenaCenterSet = true;
            NPC.netUpdate = true;
            base.OnSpawn(source);
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(_arenaCenterSet);
            writer.WriteVector2(_arenaCenter);
            writer.Write((short)_cowardRingCompressionTimer);
            writer.Write(_spearJumpActive);
            writer.Write((byte)_spearThrowsThisJump);
            writer.Write((byte)_spearFollowupsRemaining);
            writer.Write(_spearAirTargetSpeed);
            writer.Write(_wrathActive);
            writer.Write((short)_stormTimer);
            writer.Write((short)_gravityTimer);
            writer.Write((short)_pullComboNudge);
            writer.Write(_dashGrabEndX);
            writer.Write((short)_plungeTimer);
            writer.Write((byte)_plungePhase);
            writer.WriteVector2(_plungeTarget);
            writer.Write(_plungeApexY);
            writer.Write((byte)_judgmentTeleportTimer);
            writer.WriteVector2(_judgmentOriginCenter);
            writer.WriteVector2(_judgmentDestinationBottom);
            writer.Write((short)_riposteTimer);
            writer.Write((short)_riposteCd);
            writer.Write(_riposteCounterPending);
            writer.Write(_flurryPursuitPending);
            writer.Write(_flurryPursuitActive);
            writer.Write(_flurryPursuitAirborne);
            writer.Write((byte)Math.Clamp(_flurryPursuitRunTicks, 0, byte.MaxValue));
            writer.Write((short)Math.Clamp(_flurryPursuitAirTicks, 0, short.MaxValue));
            writer.Write(_flurryPursuitVelocityX);
            writer.Write((sbyte)_flurryPursuitLockedDirection);
            writer.Write((byte)_aerialPhase);
            writer.Write((byte)_aerialMove);
            writer.Write((short)Math.Clamp(_aerialTimer, 0, short.MaxValue));
            writer.Write((byte)Math.Clamp(_aerialMovesDone, 0, byte.MaxValue));
            writer.WriteVector2(_aerialDashVelocity);
            writer.Write((byte)Math.Clamp(_delayedSwingHoldTicks, 0, byte.MaxValue));
            writer.Write(_flashStepCount);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            _arenaCenterSet = reader.ReadBoolean();
            _arenaCenter = reader.ReadVector2();
            _cowardRingCompressionTimer = reader.ReadInt16();
            _spearJumpActive = reader.ReadBoolean();
            _spearThrowsThisJump = reader.ReadByte();
            _spearFollowupsRemaining = reader.ReadByte();
            _spearAirTargetSpeed = reader.ReadSingle();
            _wrathActive = reader.ReadBoolean();
            _stormTimer = reader.ReadInt16();
            _gravityTimer = reader.ReadInt16();
            _pullComboNudge = reader.ReadInt16();
            _dashGrabEndX = reader.ReadSingle();
            _plungeTimer = reader.ReadInt16();
            _plungePhase = reader.ReadByte();
            _plungeTarget = reader.ReadVector2();
            _plungeApexY = reader.ReadSingle();
            _judgmentTeleportTimer = reader.ReadByte();
            _judgmentOriginCenter = reader.ReadVector2();
            _judgmentDestinationBottom = reader.ReadVector2();
            _riposteTimer = reader.ReadInt16();
            _riposteCd = reader.ReadInt16();
            _riposteCounterPending = reader.ReadBoolean();
            bool wasPursuitAirborne = _flurryPursuitAirborne;
            _flurryPursuitPending = reader.ReadBoolean();
            _flurryPursuitActive = reader.ReadBoolean();
            _flurryPursuitAirborne = reader.ReadBoolean();
            _flurryPursuitRunTicks = reader.ReadByte();
            _flurryPursuitAirTicks = reader.ReadInt16();
            _flurryPursuitVelocityX = reader.ReadSingle();
            _flurryPursuitLockedDirection = reader.ReadSByte() < 0 ? -1 : 1;
            _aerialPhase = (AerialPhase)reader.ReadByte();
            _aerialMove = (AerialMove)reader.ReadByte();
            _aerialTimer = reader.ReadInt16();
            _aerialMovesDone = reader.ReadByte();
            _aerialDashVelocity = reader.ReadVector2();
            _delayedSwingHoldTicks = reader.ReadByte();

            // The teleport is decided on the server, so a changed count is the client's cue for its burst.
            byte receivedFlashStepCount = reader.ReadByte();
            if (receivedFlashStepCount != _flashStepCount)
            {
                _flashStepCount = receivedFlashStepCount;
                FlashBurst(NPC.Center);
            }

            if (!wasPursuitAirborne && _flurryPursuitAirborne && !Main.dedServ)
            {
                SpawnFlurryPursuitDust(12, 1.65f);
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.55f, Pitch = -0.25f }, NPC.Center);
            }
        }

        public override void AI()
        {
            // Gwyn owns this check instead of letting the puppet base start a second party-wipe
            // sequence. Despawning must suspend the combat machine before it can move, attack, or
            // continue drawing a committed attack over the dissolve effect.
            despawnHandler.TargetAndDespawn(NPC.whoAmI);
            if (!NPC.active)
            {
                return;
            }
            if (despawnHandler.IsDespawning)
            {
                ResetEncounterAfterWipe();
                return;
            }

            //Contact only hurts during the Unbroken Advance march (all other damage is weapon hitboxes)
            int contactExpertDamage = 0;
            if (TooEarly)
            {
                contactExpertDamage = TooEarlyDamage;
            }
            else if (_advanceTimer > 0)
            {
                contactExpertDamage = AdvanceContactExpertDamage;
            }
            ExpertDamage.Contact(NPC, contactExpertDamage);

            // Keep the base inter-step pause from advancing while the miss-pursuit owns movement.
            // Setting it to two is enough: PuppetNPC decrements once. After the three-tick linger it
            // eases toward the next start, but the Flurry's shared endpoints make that the same pose.
            bool holdingFlurryPursuit = Phase == AttackPhase.MeleeComboPause
                && ActiveMeleeComboName == WrathFlurryName
                && (_flurryPursuitPending || _flurryPursuitActive);
            if (holdingFlurryPursuit)
            {
                PhaseTimer = 2;
            }

            // Delayed swing (rolled in OnMeleeComboStarted): pin the tell one tick short of release with
            // the same PhaseTimer trick, so the cocked pose holds. The glint on the first held tick is the bait.
            bool holdingDelayedSwing = _delayedSwingHoldTicks > 0
                && Phase == AttackPhase.MeleeComboTelegraph
                && PhaseTimer <= 2;
            if (holdingDelayedSwing)
            {
                if (!_delayedSwingGlinted && !Main.dedServ)
                {
                    Vector2 glintTip = PuppetWeaponTipPosition(ComboReachBase * 0.7f);
                    SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.8f, Pitch = 0.35f }, glintTip);
                    for (int i = 0; i < DelayedSwingGlintDust; i++)
                    {
                        Vector2 glintVelocity = Main.rand.NextVector2CircularEdge(3.5f, 3.5f);
                        Dust glint = Dust.NewDustPerfect(glintTip, DustID.GoldFlame, glintVelocity,
                            20, new Color(255, 240, 170), 1.3f);
                        glint.noGravity = true;
                    }
                }
                _delayedSwingGlinted = true;
                PhaseTimer = 2;
                _delayedSwingHoldTicks--;
            }

            // A release feint skips most of the combo's authored recovery: nothing was swung, so there is
            // nothing to recover from beyond a short reset. Runs on every machine from the synced motion.
            bool feintRecovery = Phase == AttackPhase.MeleeComboRecovery
                && ActiveMeleeComboMotion == ComboMotion.Feint
                && PhaseTimer > ReleaseFeintRecoveryTicks;
            if (feintRecovery)
            {
                PhaseTimer = ReleaseFeintRecoveryTicks;
            }

            base.AI();

            TickFlurryPursuit();
            TickAerialEngagement();

            // Below half health Winged Plunge's aim beat and dive can't be staggered either. Written after
            // base.AI (which recomputes the flags every tick), so it holds through this tick's hits.
            bool plungeCommitted = HalfHealthMovesUnlocked
                && _plungeTimer > 0
                && (_plungePhase == 1 || _plungePhase == 2);
            if (plungeCommitted)
            {
                tsorcRevampGlobalNPC plungeGlobalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
                plungeGlobalNPC.AttackCommitted = true;
                plungeGlobalNPC.AttackTelegraphing = false;
            }

            // Wrath Flurry's 180-tick recovery (the punish window). The landing beat is planted -
            // the navigator runs every tick, recovery included, so zero its step. After that he has
            // sheathed the sword (WeaponSheathed) and walks toward the player at the reduced
            // speed RunMovementAI applies. Recovery keeps facing locked to the combo direction, so
            // face the way he is actually walking or a player behind him gets a moonwalk. Runs after
            // base.AI so it has the last word this tick; Terraria moves and draws the NPC after AI.
            bool inFlurryRecovery = Phase == AttackPhase.MeleeComboRecovery && ActiveMeleeComboName == WrathFlurryName;
            if (inFlurryRecovery && !FlurryRecoveryWalking)
            {
                NPC.velocity.X = 0f;
            }
            else if (FlurryRecoveryWalking && Math.Abs(NPC.velocity.X) > 0.1f)
            {
                int walkDirection = Math.Sign(NPC.velocity.X);
                NPC.direction = walkDirection;
                NPC.spriteDirection = walkDirection;
            }

            TickLordEmbraceRecovery();
            TickSpearJumpChoreography();

            // A restrained neutral-white fill keeps Gwyn readable in unlit arena sections without
            // competing with the hotter attack lights on his blade and projectiles.
            if (!Main.dedServ)
            {
                Lighting.AddLight(NPC.Center, 0.42f, 0.42f, 0.42f);
            }

            TickDefenseRing();
            TickCowardRing();
            TickRainOfDeath();
            TickProximityDebuffs();
            TickWrath();
            TickFirestorm();
            TickDescent();
            TickFlashStep();
            TickJudgment();
            TickRiposte();
            TickSpearStorm();
            TickGravity();
            TickAdvance();
            TickWingedPlunge();
            if (_judgmentPending > 0)
            {
                _judgmentPending--;
            }
            if (_pullComboNudge > 0)
            {
                _pullComboNudge--;
            }

            // Estus punisher (below half health): a drink within EstusPunishRange opens a window in which
            // ReactiveComboIndex answers with a gap-closer and an approach combo always rolls. One answer
            // per drink: the consumed flag only clears once the player stops drinking.
            if (_estusPunishTimer > 0)
            {
                _estusPunishTimer--;
            }
            if (HalfHealthMovesUnlocked && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Player drinker = Main.player[NPC.target];
                bool drinking = drinker.active && !drinker.dead
                    && drinker.GetModPlayer<EstusFlaskPlayer>().IsDrinking;
                bool inPunishRange = NPC.Distance(drinker.Center) <= EstusPunishRange;
                if (!drinking)
                {
                    _estusPunishConsumed = false;
                }
                else if (inPunishRange && !_estusPunishConsumed && _estusPunishTimer == 0)
                {
                    _estusPunishTimer = EstusPunishWindowTicks;
                }
            }

            //Debug HUD attack label (DebugMode overlay reads DebugAttackLabel)
            if (_attackLabelTimer > 0 && --_attackLabelTimer == 0)
            {
                DebugAttackLabel = null;
            }
        }

        private void ResetEncounterAfterWipe()
        {
            // The shared handler normally runs a four-second dissolve. That left Gwyn and any
            // already-launched attacks alive across the player's death/respawn boundary. Remove
            // every projectile attributed to this exact NPC instance before releasing the slot.
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (!projectile.active)
                {
                    continue;
                }

                var source = projectile.GetGlobalProjectile<tsorcGlobalProjectile>();
                if (source.SourceNPCIndex == NPC.whoAmI && source.SourceNPCType == NPC.type)
                {
                    // Quiet removal is intentional: Kill() can run a projectile's impact burst or
                    // spawn children, which would recreate the exact post-wipe effects being cleared.
                    projectile.active = false;
                    projectile.timeLeft = 0;
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.KillProjectile, -1, -1, null,
                            projectile.identity, projectile.owner);
                    }
                }
            }

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                if (Main.player[i].active)
                {
                    Main.player[i].GetModPlayer<tsorcRevampPlayer>().ImpaleFreezeTimer = 0;
                }
            }

            NPC.damage = 0;
            NPC.velocity = Vector2.Zero;
            NPC.active = false;
            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
            }
        }

        int _attackLabelTimer;
        ///<summary>Announce the named attack to the DebugMode HUD for the given duration.</summary>
        protected void SetAttackLabel(string name, int ticks = 90)
        {
            DebugAttackLabel = name;
            _attackLabelTimer = ticks;
        }

        // ── Wrath of Gwyn (the <30% HP enrage phase change) ──────────────────────
        // One-time ignition: he wreathes himself in white-hot flame for the rest of the fight, moving
        // faster and attacking more (TopSpeed/Acceleration/MeleeComboChance above key off _wrathActive;
        // the summon cooldowns shrink), and the base combo core already weights the Wrath Flurry chain
        // up as HP drops. The First Flame, given fully.
        protected bool _wrathActive;

        void TickWrath()
        {
            if (!_wrathActive && NPC.life < NPC.lifeMax * 0.30f)
            {
                _wrathActive = true;
                SetAttackLabel("Wrath of Gwyn", 120);
                _firestormCd = System.Math.Min(_firestormCd, 120);
                _descentCd = System.Math.Min(_descentCd, 240);
                if (Main.netMode != NetmodeID.Server)
                {
                    UsefulFunctions.ScreenShake(NPC.Center, 10f, 24);
                    for (int i = 0; i < 60; i++)
                    {
                        Vector2 vel = Main.rand.NextVector2Circular(6f, 6f);
                        int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                        Dust d = Dust.NewDustPerfect(NPC.Center, type, vel, 40, default, 2f);
                        d.noGravity = true;
                    }
                }
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Gwyn.Fury"), 255, 120, 40);
                NPC.netUpdate = true;
            }

            //Permanent white-hot aura once ignited
            if (_wrathActive)
            {
                if (Main.rand.NextBool(2))
                {
                    Vector2 pos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                    int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                    Dust d = Dust.NewDustPerfect(pos, type, new Vector2(0f, -1.5f), 60, default, 1.4f);
                    d.noGravity = true;
                }
                Lighting.AddLight(NPC.Center, 1f, 0.7f, 0.25f);
            }
        }

        // ── Lord's Embrace (half-health full-arena dash grab) ────────────────────
        // Reuses the proven Artorias pierce/impale state machine, but the weapon is suppressed and
        // the hand itself is the threat. The target position stays live during the readable windup,
        // then locks 100px beyond the player when the dash commits. A hit stops Gwyn immediately;
        // a miss ends at that cached overshoot instead of carrying him blindly across the arena.
        // Attack spec: 45t hand-gather tell; 32px/t dash with 100px overshoot, 36 cached echoes, and
        // the same red body silhouette as Lord's Grasp. On contact the player is held 120t at the
        // aimed hand, 50px higher and 50px farther out. Gold motes collapse into that hand while a
        // presentation-only flame orb draws over the player. The explosion starts the 40t flick;
        // release waits 20t, then launches at 12px/t through normal tile-stopped player movement.
        // Damage is 60% max life, server-authoritative; the orb is harmless and network-synced.
        protected override bool  CanPierce                 => HalfHealthMovesUnlocked;
        protected override float PierceRange               => 2400f;
        protected override float MinPierceRange            => 280f;
        protected override int   PierceChance               => 5;
        protected override int   PierceTelegraphTicks       => 45;
        protected override int   PierceDashTicks            => 90;
        protected override float PierceDashSpeed            => 32f;
        protected override int   PierceRecoveryTicks        => 180;
        protected override int   PierceStabChance            => 100;
        protected override int   PierceStabRaiseTicks       => 120;
        protected override int   PierceStabRaiseAnimTicks   => 18;
        protected override int   PierceStabFlickTicks       => 40;
        protected override int   PierceStabFlickDelayTicks  => 20;
        protected override int   PierceCooldownAfterUse     => 900;

        const float LordEmbraceMaxHealthDamageFraction = 0.60f;
        const float DashGrabOvershoot = 100f;
        const float LordEmbraceHoldRaise = 50f;
        const float LordEmbraceHoldOutward = 50f;
        const float LordEmbraceFlickSpeed = 12f;
        float _dashGrabEndX;

        // The aerial engagement keeps a short trail: 10 cached positions at the base sample step of 2 = 5 echoes.
        protected override int AfterimageSampleLimit
        {
            get
            {
                if (IsDashGrabSequence)
                {
                    return 72;
                }
                if (_aerialPhase != AerialPhase.None)
                {
                    return AerialAfterimageSamples;
                }
                return 24;
            }
        }

        bool IsDashGrabSequence =>
            Phase == AttackPhase.PierceTelegraph || Phase == AttackPhase.PierceDash ||
            Phase == AttackPhase.PierceStabHold || Phase == AttackPhase.PierceStabFlick;

        internal bool LordEmbraceOrbActive =>
            Phase == AttackPhase.PierceStabHold || Phase == AttackPhase.PierceStabFlick;

        internal void GetLordEmbraceOrbDraw(out float scale, out float opacity)
        {
            opacity = 1f;
            if (Phase == AttackPhase.PierceStabHold)
            {
                float growth = 1f - PhaseTimer / (float)Math.Max(1, PierceStabRaiseTicks);
                scale = MathHelper.Lerp(1.18f, 2.05f,
                    MathHelper.SmoothStep(0f, 1f, growth));
                return;
            }

            int elapsed = PierceStabFlickTicks - PhaseTimer;
            float release = MathHelper.Clamp(
                (elapsed - PierceStabFlickDelayTicks) /
                (float)Math.Max(1, PierceStabFlickTicks - PierceStabFlickDelayTicks), 0f, 1f);
            scale = MathHelper.Lerp(2.05f, 1.25f, MathHelper.SmoothStep(0f, 1f, release));
            opacity = 1f - release;
        }

        Vector2 LordEmbraceHoldPosition => PuppetHandPosition
            + new Vector2(NPC.direction * (4f + LordEmbraceHoldOutward),
                -4f - LordEmbraceHoldRaise);

        protected override void ModifyAdditionalPhaseWeaponRotation(ref float weaponRotation)
        {
            if (!IsDashGrabSequence)
                return;

            int flickElapsed = PierceStabFlickTicks - PhaseTimer;
            if (Phase == AttackPhase.PierceStabFlick && flickElapsed >= PierceStabFlickDelayTicks)
                return;

            Player target = Main.player[NPC.target];
            if (target == null || !target.active || target.dead)
                return;

            Vector2 aim = (target.Center - NPC.Center)
                .SafeNormalize(new Vector2(NPC.direction, 0f));
            float worldAngle = aim.ToRotation();
            float directionNeutralAngle = NPC.direction == 1
                ? worldAngle
                : MathHelper.Pi - worldAngle;
            float time = (float)Main.GameUpdateCount + NPC.whoAmI * 13f;
            float vibration = (float)Math.Sin(time * 0.9f) * 0.018f
                + (float)Math.Sin(time * 1.7f) * 0.009f;
            weaponRotation = directionNeutralAngle + vibration;
        }

        protected override void DoPierceWindup(int elapsed)
        {
            Player target = Main.player[NPC.target];
            int direction = target.Center.X < NPC.Center.X ? -1 : 1;
            _dashGrabEndX = target.Center.X + direction * DashGrabOvershoot;

            if (elapsed == 0)
            {
                SetAttackLabel("Lord's Embrace", PierceTelegraphTicks + PierceDashTicks
                    + PierceStabRaiseTicks + PierceStabFlickTicks);
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.8f, Pitch = -0.55f }, NPC.Center);
                }
            }

            if (!Main.dedServ)
            {
                float progress = MathHelper.Clamp(elapsed / (float)PierceTelegraphTicks, 0f, 1f);
                Vector2 hand = PuppetHandPosition;
                int count = 1 + (int)(progress * 3f);
                for (int i = 0; i < count; i++)
                {
                    Vector2 position = hand + Main.rand.NextVector2Circular(10f + progress * 18f, 10f + progress * 18f);
                    Dust ember = Dust.NewDustPerfect(position,
                        Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame,
                        (hand - position) * 0.08f, 45, default, Main.rand.NextFloat(0.9f, 1.35f));
                    ember.noGravity = true;
                }
            }

            if (elapsed >= PierceTelegraphTicks - 1 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC.netUpdate = true;
            }
        }

        protected override void DoPierceDashTick()
        {
            AfterimageTicks = Math.Max(AfterimageTicks, 3);

            if (!Main.dedServ)
            {
                Vector2 wake = NPC.Center - new Vector2(NPC.direction * 18f, 0f);
                Dust ember = Dust.NewDustPerfect(wake,
                    Main.rand.NextBool(3) ? DustID.RedTorch : DustID.Torch,
                    -NPC.velocity * Main.rand.NextFloat(0.10f, 0.20f)
                        + Main.rand.NextVector2Circular(0.8f, 0.8f),
                    70, default, Main.rand.NextFloat(1f, 1.45f));
                ember.noGravity = true;
            }

            bool reachedOvershoot = NPC.direction > 0
                ? NPC.Center.X >= _dashGrabEndX
                : NPC.Center.X <= _dashGrabEndX;
            if (reachedOvershoot)
            {
                NPC.Center = new Vector2(_dashGrabEndX, NPC.Center.Y);
                NPC.velocity.X = 0f;
                EnterPhase(AttackPhase.PierceRecovery, PierceRecoveryTicks);
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.netUpdate = true;
                }
            }
        }

        protected override void OnPierceContact(Player target, bool isStab)
        {
            var modPlayer = target.GetModPlayer<tsorcRevampPlayer>();
            modPlayer.ImpaleFreezeTimer = 10;
            modPlayer.ImpaleWorldPosition = PuppetHandPosition;
            ReportAttackHit();

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.NPCHit13 with { Volume = 0.75f, Pitch = -0.35f }, target.Center);
                UsefulFunctions.ScreenShake(target.Center, 8f, 14);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectile(NPC.GetSource_FromThis(), target.Center, Vector2.Zero,
                    ModContent.ProjectileType<GwynEmbraceOrb>(), 0, 0f,
                    Main.myPlayer, NPC.whoAmI, target.whoAmI);
                NPC.netUpdate = true;
            }
        }

        protected override void DoPierceStabHoldTick(Player target, float raiseProgress01)
        {
            if (target.dead)
            {
                target.GetModPlayer<tsorcRevampPlayer>().ImpaleFreezeTimer = 0;
                return;
            }

            Vector2 holdPosition = LordEmbraceHoldPosition;
            var modPlayer = target.GetModPlayer<tsorcRevampPlayer>();
            modPlayer.ImpaleFreezeTimer = 10;
            modPlayer.ImpaleWorldPosition = holdPosition;

            EmitLordEmbraceHandCollapse(raiseProgress01);
        }

        void EmitLordEmbraceHandCollapse(float progress01)
        {
            if (Main.dedServ)
                return;

            float growth = MathHelper.SmoothStep(0f, 1f,
                MathHelper.Clamp(progress01, 0f, 1f));
            Vector2 hand = PuppetHandPosition;
            int count = 2 + (int)(growth * 5f);
            float radius = MathHelper.Lerp(18f, 48f, growth);
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius)
                    * Main.rand.NextFloat(0.72f, 1f);
                Vector2 inward = (-offset).SafeNormalize(Vector2.Zero);
                Dust ember = Dust.NewDustPerfect(hand + offset,
                    Main.rand.NextBool(3) ? DustID.GoldFlame : DustID.Torch,
                    inward * Main.rand.NextFloat(1.4f, 3.2f), 55,
                    new Color(255, 182, 52), Main.rand.NextFloat(0.65f, 1.25f));
                ember.noGravity = true;
            }
            Lighting.AddLight(hand, 1.1f + growth * 0.7f,
                0.42f + growth * 0.35f, 0.08f);
        }

        protected override void OnPierceFlickStarted(Player target)
        {
            if (!target.active || target.dead)
            {
                return;
            }

            Vector2 explosionCenter = target.Center;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 1f, Pitch = -0.6f }, explosionCenter);
                UsefulFunctions.ScreenShake(explosionCenter, 20f, 30);
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int damage = Math.Max(1,
                    (int)Math.Ceiling(target.statLifeMax2 * LordEmbraceMaxHealthDamageFraction));
                target.Hurt(PlayerDeathReason.ByNPC(NPC.whoAmI), damage,
                    NPC.direction, dodgeable: false, scalingArmorPenetration: 1f);
                target.AddBuff(BuffID.OnFire, 10 * 60);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), explosionCenter + new Vector2(0f, 48f),
                    Vector2.Zero, ModContent.ProjectileType<GwynDescentColumn>(),
                    0, 0f, Main.myPlayer, GwynDescentColumn.ExplosionOnlyMode);
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC.netUpdate = true;
            }
        }

        protected override void DoPierceStabFlickDelayTick(Player target, int elapsed)
        {
            if (!target.active || target.dead)
                return;

            var modPlayer = target.GetModPlayer<tsorcRevampPlayer>();
            modPlayer.ImpaleFreezeTimer = 10;
            modPlayer.ImpaleWorldPosition = LordEmbraceHoldPosition;
            EmitLordEmbraceHandCollapse(1f);
        }

        protected override void OnPierceFlick(Player target)
        {
            var modPlayer = target.GetModPlayer<tsorcRevampPlayer>();
            modPlayer.ImpaleFreezeTimer = 0;
            if (!target.active || target.dead)
                return;

            // Velocity is resolved by Terraria's ordinary player movement, so every normal solid
            // tile stops the throw. Never move Center directly here: the old 800px displacement
            // skipped tile collision and could place the player through entire walls.
            Vector2 away = new Vector2(NPC.direction, -0.12f)
                .SafeNormalize(new Vector2(NPC.direction, 0f));
            target.velocity = away * LordEmbraceFlickSpeed;
        }

        void TickLordEmbraceRecovery()
        {
            if (Phase != AttackPhase.PierceRecovery)
                return;

            Player target = Main.player[NPC.target];
            if (target == null || !target.active || target.dead)
                return;

            int direction = target.Center.X < NPC.Center.X ? -1 : 1;
            NPC.direction = direction;
            NPC.spriteDirection = direction;
            NPC.velocity.X = direction * TopSpeed * 0.35f;
        }

        // ── Flash Step (sunlight teleport — connective pressure) ─────────────────
        // Only from a free (non-attacking) phase: a burst of sunlight, and he reappears just behind
        // the player so back-turning is punished. Flows straight into the base combo AI from there.
        int _flashStepCd = 420;

        void TickFlashStep()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_flashStepCd > 0)
            {
                _flashStepCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return; // never mid-attack
            }
            Player player = Main.player[NPC.target];
            float dist = NPC.Distance(player.Center);
            if (!player.dead && player.active && dist > 300f && dist < 1000f && Main.rand.NextBool(90))
            {
                _flashStepCd = ScaleCooldown(420 + Main.rand.Next(240));
                SetAttackLabel("Flash Step", 40);
                float destX = player.Center.X - player.direction * 70f; // reappear just behind the player
                FlashStepTo(new Vector2(destX, player.Bottom.Y), player);
                OnFlashStepFinished(player);
            }
        }

        byte _flashStepCount; // synced; each change plays the arrival burst on clients

        /// <summary>Server only: teleports him to a standing point and turns him to face the target.</summary>
        protected void FlashStepTo(Vector2 bottom, Player target)
        {
            FlashBurst(NPC.Center);
            NPC.Bottom = bottom;
            NPC.direction = target.Center.X > NPC.Center.X ? 1 : -1;
            NPC.spriteDirection = NPC.direction;
            FlashBurst(NPC.Center);
            _flashStepCount++;
            NPC.netUpdate = true;
        }

        void FlashBurst(Vector2 pos)
        {
            if (Main.netMode == NetmodeID.Server)
            {
                return;
            }
            SoundEngine.PlaySound(SoundID.Item8 with { Pitch = 0.3f }, pos);
            for (int i = 0; i < 24; i++)
            {
                Vector2 vel = Main.rand.NextVector2Circular(7f, 7f);
                int type = Main.rand.NextBool() ? DustID.GoldFlame : DustID.Electric;
                Dust d = Dust.NewDustPerfect(pos, type, vel, 40, default, 1.6f);
                d.noGravity = true;
            }
        }

        // ── Greatsword Boomerang (full-lane reach — the edge-camper punish) ──────
        // Attack spec — Greatsword Boomerang / PuppetNPC Boomerang phases + GwynGreatswordBoomerang.
        // Weapon: EnemySwordOfGwyn, raised for 26t then thrown halfway through a 28t overhead chop.
        // Birth/life/death: leaves the forward hand nearly stationary and eases up to 15px/t over 40t
        // (spin revs up from 15% on the same curve; damaging throughout, as the release tell), with a gold/fire dust
        // wake, passes through terrain deliberately, then homes to Gwyn and ends with the catch sound.
        // Reach: selectable from 200-2850px (3x the old 950px maximum); aim locks on release and the
        // outbound leg ends 300px beyond that player position before the return begins.
        // VFX: pixel-filtered cinder copies behind the crisp sword; additive, behind the projectile.
        // Selection: 7% eligible idle roll, 420t cooldown; 60t recovery leaves Gwyn punishable.
        // Fairness: 26t raise + 14t of visible chop before release, then a 40t spin-up before the blade
        // reaches full speed; rollable, terrain-piercing.
        // Multiplayer: the server locks and sends outbound distance; projectile damage remains hostile.
        protected override bool  CanBoomerang               => true;
        protected override float BoomerangMinRange          => 200f;
        protected override float BoomerangMaxRange          => 2850f;
        protected override int   BoomerangChance            => 7;
        protected override int   BoomerangCooldownAfterUse  => 420;
        protected override int   BoomerangSwingTelegraphTicks => 26;
        protected override int   BoomerangSwingTicks        => 28;
        protected override float BoomerangFireProgress      => 0.5f;
        protected override int   BoomerangRecoveryTicks     => 60;


        protected override void DoBoomerangSwingTick(int elapsed, int total)
        {
            if (Main.dedServ)
            {
                return;
            }
            float swingT = total > 0 ? elapsed / (float)total : 1f;
            float angle = MathHelper.Lerp(MathHelper.ToRadians(-100f), MathHelper.ToRadians(70f), swingT);
            Vector2 bladePos = NPC.Center + new Vector2(NPC.direction, 0f).RotatedBy(angle) * 48f;
            int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
            Dust d = Dust.NewDustPerfect(bladePos + Main.rand.NextVector2Circular(6f, 6f), type, Vector2.Zero, 70, default, Main.rand.NextFloat(1.1f, 1.6f));
            d.noGravity = true;
        }

        protected override void DoBoomerangFire()
        {
            SetAttackLabel("Greatsword Boomerang", 130);
            SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.9f, Pitch = -0.5f }, NPC.Center);
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            Vector2 origin = NPC.Center + new Vector2(NPC.direction * 26f, -14f);
            Vector2 vel = (target.Center - origin).SafeNormalize(new Vector2(NPC.direction, 0f))
                * GwynGreatswordBoomerang.LaunchSpeed;
            float outboundDistance = Vector2.Distance(origin, target.Center)
                + GwynGreatswordBoomerang.TargetOvershoot;
            Projectile.NewProjectile(NPC.GetSource_FromThis(), origin, vel,
                ModContent.ProjectileType<GwynGreatswordBoomerang>(), ExpertDamage.Projectile(ScaleAttackDamage(BoomerangExpertDamage)),
                6f, Main.myPlayer, NPC.whoAmI, outboundDistance);
        }

        // ── Judgment from Behind (the back-turn punish) ──────────────────────────
        // Attack spec — Judgment from Behind / bespoke teleport -> Judgment Guillotine.
        // Weapon: EnemySwordOfGwyn is drawn throughout the post-teleport 60t tell; it moves for 40t
        // then holds fully settled for 20t before the Whip-shaped swing re-accelerates.
        // Tell: 45t, locked origin and destination. Exactly 250 gold motes are attempted at EACH
        // point over the tell, beginning outside Gwyn's silhouette and collapsing into its centre.
        // Teleport: the marked destination erupts outward in a separate 250-mote three-layer burst.
        // Reach: destination is locked 90px behind the target; the follow-up has a 131px swept reach
        // against Gwyn's ~88px visible blade, deliberately generous for the blind-side execution.
        // Fairness: both endpoints are visible for 45t, then the sword gives a separate 60t tell;
        // its 19t live interval is fully covered by the base 22t roll. Recovery is 48t.
        // Multiplayer: the server locks and executes the warp; timer and endpoints are synchronized,
        // while every client emits its own cosmetic dust from those shared coordinates.
        int _judgmentCd = 600;
        int _judgmentPending;
        int _judgmentTeleportTimer;
        Vector2 _judgmentOriginCenter;
        Vector2 _judgmentDestinationBottom;

        const int JudgmentTeleportTelegraphTicks = 45;
        const int JudgmentEndpointDustCount = 250;
        const int JudgmentExitBurstDustCount = 250;

        void TickJudgment()
        {
            if (_judgmentTeleportTimer > 0)
            {
                RunJudgmentTeleport();
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_judgmentCd > 0)
            {
                _judgmentCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return;
            }
            Player player = Main.player[NPC.target];
            float dist = NPC.Distance(player.Center);
            bool facingAway = System.Math.Sign(NPC.Center.X - player.Center.X) != player.direction;
            if (!player.dead && player.active && facingAway && dist > 380f && dist < 1100f && Main.rand.NextBool(100))
            {
                _judgmentCd = ScaleCooldown(700 + Main.rand.Next(300));
                SetAttackLabel("Judgment from Behind", 200);
                _judgmentOriginCenter = NPC.Center;
                float destX = player.Center.X - player.direction * 90f; //their blind side
                _judgmentDestinationBottom = new Vector2(destX, player.Bottom.Y);
                _judgmentTeleportTimer = 1;
                NPC.velocity = Vector2.Zero;
                EnterPhase(AttackPhase.NovaRecovery, JudgmentTeleportTelegraphTicks + 2);
                NPC.netUpdate = true;
            }
        }

        void RunJudgmentTeleport()
        {
            NPC.velocity = Vector2.Zero;
            Vector2 destinationCenter = _judgmentDestinationBottom - Vector2.UnitY * NPC.height * 0.5f;

            if (!Main.dedServ)
            {
                SpawnJudgmentCollapse(_judgmentOriginCenter, _judgmentTeleportTimer);
                SpawnJudgmentCollapse(destinationCenter, _judgmentTeleportTimer);
                float progress = _judgmentTeleportTimer / (float)JudgmentTeleportTelegraphTicks;
                Lighting.AddLight(_judgmentOriginCenter, 0.65f * progress, 0.5f * progress, 0.12f);
                Lighting.AddLight(destinationCenter, 0.9f * progress, 0.72f * progress, 0.18f);

                if (_judgmentTeleportTimer == 1)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.4f }, NPC.Center);
                }
            }

            if (_judgmentTeleportTimer < JudgmentTeleportTelegraphTicks)
            {
                _judgmentTeleportTimer++;
                return;
            }

            // The collapse lands first; the new silhouette then punches the same gold back outward.
            if (!Main.dedServ)
            {
                SpawnJudgmentExitBurst(destinationCenter);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 1f, Pitch = 0.2f }, destinationCenter);
            }

            // Clients predict the already server-authored endpoint so Gwyn appears inside the burst
            // immediately; the server's net update confirms the same coordinates.
            NPC.Bottom = _judgmentDestinationBottom;
            Player player = Main.player[NPC.target];
            NPC.direction = player.Center.X > NPC.Center.X ? 1 : -1;
            NPC.spriteDirection = NPC.direction;
            EnterPhase(AttackPhase.Idle, 0);

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                _judgmentPending = 120;
                NPC.netUpdate = true;
            }

            _judgmentTeleportTimer = 0;
        }

        void SpawnJudgmentCollapse(Vector2 center, int elapsed)
        {
            // Integer cumulative emission makes the attempted total exactly 250 across all 45 ticks
            // without a lopsided final-frame dump (the global Terraria dust budget may still thin it).
            int throughThisTick = JudgmentEndpointDustCount * elapsed / JudgmentTeleportTelegraphTicks;
            int throughPreviousTick = JudgmentEndpointDustCount * (elapsed - 1) / JudgmentTeleportTelegraphTicks;
            int count = throughThisTick - throughPreviousTick;
            float progress = elapsed / (float)JudgmentTeleportTelegraphTicks;
            float eased = progress * progress * (3f - 2f * progress);
            float radiusX = MathHelper.Lerp(Math.Max(86f, NPC.width * 1.15f), 8f, eased);
            float radiusY = MathHelper.Lerp(Math.Max(72f, NPC.height * 0.8f), 10f, eased);
            int remaining = Math.Max(1, JudgmentTeleportTelegraphTicks - elapsed + 1);

            for (int i = 0; i < count; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 offset = new Vector2((float)Math.Cos(angle) * radiusX,
                    (float)Math.Sin(angle) * radiusY);
                Vector2 position = center + offset;
                Vector2 inward = (center - position) / remaining * 1.35f;
                if (inward.LengthSquared() > 13f * 13f)
                {
                    inward = inward.SafeNormalize(Vector2.Zero) * 13f;
                }

                int type = Main.rand.NextBool(5) ? DustID.GoldCoin : DustID.GoldFlame;
                Dust dust = Dust.NewDustPerfect(position, type, inward, 45, default,
                    Main.rand.NextFloat(0.55f, 1.25f));
                dust.noGravity = true;
            }
        }

        void SpawnJudgmentExitBurst(Vector2 center)
        {
            for (int i = 0; i < JudgmentExitBurstDustCount; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                float spawnRadius;
                float speed;
                float scale;
                int alpha;
                int type;

                if (i < 160) // midground body: the mass of the sunlight eruption
                {
                    spawnRadius = Main.rand.NextFloat(3f, 28f);
                    speed = Main.rand.NextFloat(2.5f, 8f);
                    scale = Main.rand.NextFloat(0.75f, 1.45f);
                    alpha = 55;
                    type = DustID.GoldFlame;
                }
                else if (i < 220) // foreground sparks: smaller, faster leading edge
                {
                    spawnRadius = Main.rand.NextFloat(8f, 38f);
                    speed = Main.rand.NextFloat(8f, 13f);
                    scale = Main.rand.NextFloat(0.45f, 0.85f);
                    alpha = 30;
                    type = DustID.GoldCoin;
                }
                else // background glow: slow motes billow after the sharp burst has passed
                {
                    spawnRadius = Main.rand.NextFloat(4f, 24f);
                    speed = Main.rand.NextFloat(0.6f, 2.2f);
                    scale = Main.rand.NextFloat(0.5f, 0.75f);
                    alpha = 100;
                    type = DustID.GoldFlame;
                }

                Dust dust = Dust.NewDustPerfect(center + direction * spawnRadius, type,
                    direction * speed, alpha, default, scale);
                dust.noGravity = true;
                if (i >= 220)
                {
                    dust.fadeIn = Main.rand.NextFloat(1.25f, 1.6f);
                }
            }
        }

        // ── Riposte Stance (reactive guard -> melee punish OR projectile return) ──
        // Attack spec
        // Weapon / pose: EnemySwordOfGwyn remains visibly raised at -1.62 rad for the full 90t guard
        // (was 60t, which read as gone before the player noticed it).
        // Entry: a far player's shot on a collision course starts it deterministically; a close melee hit
        // has a 1-in-3 chance to provoke it, while neutral bait is only a 1-in-180 roll. Every entry opens
        // the same 480t (8 second) cooldown.
        // Melee response: the first hit during guard is halved, clangs, then starts the 18t -> 24t
        // Riposte Counter clip. Its live 15t Whip cut is covered by a normal 22t dodge; 40t recovery is
        // the reward for respecting it. It uses the real tracked blade hitbox, never a recovery-only swing.
        // Projectile response: non-melee, non-minion shots are swallowed at the guard, held in the existing
        // Gigas Holy Shield vortex, then released 400px behind the target after that vortex's 60t tell as a
        // hostile shot aimed back at its owner. One guard reflects at most one projectile.
        // Multiplayer: guard/cooldown/counter state is extra-AI synchronized; spawn, capture, damage and
        // melee selection are server-authoritative. Each client generates only its local dust and lighting.
        const int RiposteGuardTicks = 90;
        const int RiposteCooldownTicks = 8 * 60;
        const float RiposteMeleeTriggerRange = 180f;
        const float RiposteReflectMinimumRange = 340f;
        const float RiposteProjectileThreatRange = 920f;
        const int RipostePreemptiveChance = 180;
        // Raw: the reflected shot is the player's own projectile turned hostile, which vanilla does not
        // scale by difficulty, so ExpertDamage.Projectile's /4 would not hold for it.
        const int RiposteReflectedDamage = 50;
        // Guard tell colors, RGB 0-1 for the UnblockableGlow shader: violet outline, pale lavender core.
        static readonly Vector3 RiposteAuraGlow = new Vector3(0.62f, 0.1f, 1f);
        static readonly Vector3 RiposteAuraCore = new Vector3(0.9f, 0.78f, 1f);
        int _riposteCd = RiposteCooldownTicks;
        int _riposteTimer;
        bool _riposteCounterPending;

        bool RiposteGuardActive => _riposteTimer > 0 && Phase == AttackPhase.Custom;

        void TickRiposte()
        {
            if (Main.netMode != NetmodeID.MultiplayerClient && _riposteCd > 0)
            {
                _riposteCd--;
            }

            if (_riposteTimer > 0)
            {
                // A different bespoke state interrupted the guard. Do not leave an invisible 50%
                // reduction or a stale timer behind it.
                if (Phase != AttackPhase.Custom)
                {
                    _riposteTimer = 0;
                    return;
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && NPC.target >= 0 && NPC.target < Main.maxPlayers)
                {
                    Player player = Main.player[NPC.target];
                    if (player.active && !player.dead)
                    {
                        AbsorbRiposteProjectiles(player);
                    }
                }

                _riposteTimer--;
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient || _riposteCd > 0
                || (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
                || NPC.target < 0 || NPC.target >= Main.maxPlayers)
            {
                return;
            }

            Player target = Main.player[NPC.target];
            if (!target.active || target.dead)
            {
                return;
            }

            float distance = NPC.Distance(target.Center);
            // Long-range pressure is the reliable reactive entry: commit to a visibly incoming shot,
            // then make the player decide whether to stop firing or watch their own projectile return.
            if (distance >= RiposteReflectMinimumRange && HasIncomingRiposteThreat(target))
            {
                StartRiposteGuard(target, "Projectile Guard");
            }
            // At close range it is only a rare bait. The response-to-a-real-melee-hit path below is
            // deliberately more likely, so it feels reactive rather than a random invulnerability roll.
            else if (distance <= RiposteMeleeTriggerRange && Main.rand.NextBool(RipostePreemptiveChance))
            {
                StartRiposteGuard(target, "Riposte Stance");
            }
        }

        void StartRiposteGuard(Player player, string label)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || _riposteTimer > 0 || _riposteCd > 0
                || (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll) || !player.active || player.dead)
            {
                return;
            }

            NPC.target = player.whoAmI;
            NPC.direction = NPC.spriteDirection = player.Center.X >= NPC.Center.X ? 1 : -1;
            _riposteTimer = RiposteGuardTicks;
            _riposteCd = RiposteCooldownTicks;
            SetAttackLabel(label, RiposteGuardTicks + 20);
            StartCustomAttack(RiposteGuardTicks, MeleeWeaponItemType, swingPose: true);
            NPC.netUpdate = true;
        }

        protected override void DoCustomAttack()
        {
            if (!RiposteGuardActive)
            {
                return;
            }

            // StartCustomAttack is called on the authority; multiplayer clients instead receive the
            // Custom state and play this cue on their first synchronized Custom tick below.
            if (Main.netMode != NetmodeID.Server)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.58f, Pitch = 0.48f }, NPC.Center);
            }
        }

        protected override void DoCustomTick(int ticksRemaining)
        {
            if (!RiposteGuardActive)
            {
                return;
            }

            float progress = MathHelper.Clamp(1f - ticksRemaining / (float)RiposteGuardTicks, 0f, 1f);
            float bladeReach = ComboReachBase * 0.7f;
            Vector2 bladeTip = PuppetWeaponTipPosition(bladeReach);
            Lighting.AddLight(bladeTip, 0.5f + 0.3f * progress, 0.12f + 0.1f * progress, 0.85f + 0.15f * progress);

            if (Main.netMode == NetmodeID.MultiplayerClient && ticksRemaining == RiposteGuardTicks)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.58f, Pitch = 0.48f }, NPC.Center);
            }

            if (Main.netMode != NetmodeID.Server && Main.rand.NextBool(2))
            {
                Vector2 offset = Main.rand.NextVector2Circular(7f, 24f);
                int dustType = Main.rand.NextBool() ? DustID.PurpleTorch : DustID.Shadowflame;
                Dust dust = Dust.NewDustPerfect(bladeTip + offset, dustType,
                    -offset.SafeNormalize(Vector2.Zero) * Main.rand.NextFloat(0.3f, 1.3f), 50, default,
                    MathHelper.Lerp(0.72f, 1.18f, progress));
                dust.noGravity = true;
            }
        }

        bool HasIncomingRiposteThreat(Player player)
        {
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile incoming = Main.projectile[i];
                if (!IsRiposteReflectable(incoming, player))
                {
                    continue;
                }

                float speed = incoming.velocity.Length();
                if (speed < 2f)
                {
                    continue;
                }

                Vector2 toGwyn = NPC.Center - incoming.Center;
                float forwardDistance = Vector2.Dot(toGwyn, incoming.velocity / speed);
                if (forwardDistance < 0f || forwardDistance > RiposteProjectileThreatRange)
                {
                    continue;
                }

                float collisionRadius = Math.Max(NPC.width, NPC.height) * 0.65f
                    + Math.Max(incoming.width, incoming.height) * 0.5f;
                float lateralDistanceSquared = Math.Max(0f, toGwyn.LengthSquared() - forwardDistance * forwardDistance);
                if (lateralDistanceSquared > collisionRadius * collisionRadius)
                {
                    continue;
                }

                float impactTicks = forwardDistance / speed;
                if (impactTicks >= 16f && impactTicks <= 55f)
                {
                    return true;
                }
            }
            return false;
        }

        static bool IsRiposteReflectable(Projectile projectile, Player target)
        {
            return projectile.active && projectile.friendly && !projectile.hostile && projectile.damage > 0
                && projectile.owner == target.whoAmI && !projectile.IsMinionOrSentryRelated
                && !projectile.DamageType.CountsAsClass(DamageClass.Melee);
        }

        void AbsorbRiposteProjectiles(Player player)
        {
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile incoming = Main.projectile[i];
                if (!IsRiposteReflectable(incoming, player))
                {
                    continue;
                }

                Vector2 toGwyn = NPC.Center - incoming.Center;
                float catchRadius = Math.Max(NPC.width, NPC.height) * 0.65f
                    + Math.Max(incoming.width, incoming.height) * 0.5f;
                if (!incoming.Hitbox.Intersects(NPC.Hitbox)
                    && toGwyn.LengthSquared() > catchRadius * catchRadius)
                {
                    continue;
                }

                // A passing shot that has already moved away is no longer a guard interaction.
                if (Vector2.Dot(toGwyn, incoming.velocity) < -8f)
                {
                    continue;
                }

                ReflectRiposteProjectile(player, incoming);
                return; // One clearly readable return per guard.
            }
        }

        void ReflectRiposteProjectile(Player player, Projectile incoming)
        {
            Vector2 impact = incoming.Center;
            Projectile.NewProjectile(NPC.GetSource_FromAI(), impact, Vector2.Zero,
                ModContent.ProjectileType<GigasHolyShieldVortex>(), 0, 0f, Main.myPlayer, -1f, 0f);

            if (TryFindRiposteVortexPosition(player, impact, out Vector2 output))
            {
                int damage = ScaleAttackDamage(RiposteReflectedDamage);
                float returnSpeed = Math.Max(incoming.velocity.Length(), 14f);
                // Preserve the player's original projectile and visuals, but make its later release
                // hostile, wall-piercing, and owned by its obvious 60-tick output telegraph.
                incoming.friendly = false;
                incoming.hostile = false;
                incoming.hide = true;
                incoming.tileCollide = false;
                incoming.ignoreWater = true;
                incoming.velocity = Vector2.Zero;
                incoming.damage = damage;
                incoming.penetrate = 1;
                incoming.maxPenetrate = 1;
                var global = incoming.GetGlobalProjectile<tsorcGlobalProjectile>();
                global.IsReflectedRiposte = true;
                global.ReflectedDamage = damage;
                incoming.timeLeft = Math.Max(incoming.timeLeft, 180);
                incoming.netUpdate = true;

                Projectile outputVortex = Projectile.NewProjectileDirect(NPC.GetSource_FromAI(), output, Vector2.Zero,
                    ModContent.ProjectileType<GigasHolyShieldVortex>(), 0, 0f, player.whoAmI,
                    incoming.whoAmI, GigasHolyShieldVortex.OutputMode);
                outputVortex.localAI[1] = returnSpeed;
                outputVortex.netUpdate = true;
            }
            else
            {
                // The intake vortex still plays for 20 ticks, making this rare slot-pressure fallback
                // a visible absorption rather than a silent projectile deletion.
                incoming.Kill();
            }

            _riposteTimer = 0;
            SetAttackLabel("PROJECTILE RETURN", 70);
            EnterPhase(AttackPhase.Idle, 0);
            NPC.netUpdate = true;
        }

        bool TryFindRiposteVortexPosition(Player player, Vector2 impact, out Vector2 position)
        {
            int facing = player.direction == 0 ? NPC.direction : player.direction;
            Vector2 behindPlayer = player.Center - new Vector2(facing * 400f, 0f);
            float heightT = MathHelper.Clamp((impact.Y - NPC.Top.Y) / NPC.height, 0f, 1f);
            float desiredY = behindPlayer.Y + MathHelper.Lerp(-90f, 90f, heightT);
            float bestScore = float.MaxValue;
            position = Vector2.Zero;

            float[] verticalSlots = { -90f, -30f, 30f, 90f };
            float[] lateralSlots = { -30f, 30f };
            int vortexType = ModContent.ProjectileType<GigasHolyShieldVortex>();
            foreach (float yOffset in verticalSlots)
            {
                foreach (float xOffset in lateralSlots)
                {
                    Vector2 candidate = behindPlayer + new Vector2(xOffset, yOffset);
                    bool occupied = false;
                    for (int i = 0; i < Main.maxProjectiles; i++)
                    {
                        Projectile portal = Main.projectile[i];
                        if (portal.active && portal.type == vortexType && portal.owner == player.whoAmI
                            && portal.ai[1] == GigasHolyShieldVortex.OutputMode
                            && Vector2.DistanceSquared(portal.Center, candidate) < 54f * 54f)
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (!occupied)
                    {
                        float score = Math.Abs(candidate.Y - desiredY) + Math.Abs(xOffset) * 0.1f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            position = candidate;
                        }
                    }
                }
            }
            return bestScore < float.MaxValue;
        }

        void TryStartRiposteFromMeleeHit(Player player)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || _riposteTimer > 0 || _riposteCd > 0
                || (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
                || !player.active || player.dead || NPC.Distance(player.Center) > RiposteMeleeTriggerRange)
            {
                return;
            }

            if (Main.rand.NextBool(3))
            {
                StartRiposteGuard(player, "Riposte Stance");
            }
        }

        void TriggerMeleeRiposte(Player player)
        {
            if (!RiposteGuardActive)
            {
                return;
            }

            if (Main.netMode != NetmodeID.Server)
            {
                SoundEngine.PlaySound(SoundID.NPCHit4 with { Volume = 0.9f, Pitch = 0.5f }, NPC.Center);
                for (int i = 0; i < 26; i++)
                {
                    Vector2 velocity = Main.rand.NextVector2Circular(6f, 6f);
                    int dustType = Main.rand.NextBool() ? DustID.GoldCoin : DustID.GoldFlame;
                    Dust dust = Dust.NewDustPerfect(NPC.Center, dustType, velocity, 40, default, 1.5f);
                    dust.noGravity = true;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            NPC.target = player.whoAmI;
            NPC.direction = NPC.spriteDirection = player.Center.X >= NPC.Center.X ? 1 : -1;
            _riposteTimer = 0;
            _riposteCounterPending = true;
            SetAttackLabel("RIPOSTE!", 70);
            EnterPhase(AttackPhase.Idle, 0);
            SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.9f, Pitch = -0.4f }, NPC.Center);

            // The protected base picker keeps all V2 timing, swept-blade collision and net snapshots
            // intact, while ReactiveComboIndex forces the internal Riposte Counter entry this instant.
            if (!TryStartMeleeCombo(NPC.Distance(player.Center)))
            {
                _riposteCounterPending = false;
                EnterPhase(AttackPhase.NovaRecovery, 40);
            }
            NPC.netUpdate = true;
        }

        ///<summary>The guard only halves the deliberate melee trade. Eligible ranged shots are instead
        ///blocked in <see cref="CanBeHitByProjectile"/> and converted into a visible return vortex.</summary>
        public override void ModifyIncomingHit(ref NPC.HitModifiers modifiers)
        {
            if (RiposteGuardActive)
            {
                modifiers.FinalDamage *= 0.5f;
            }
        }

        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            if (RiposteGuardActive && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player target = Main.player[NPC.target];
                if (target.active && !target.dead && IsRiposteReflectable(projectile, target))
                {
                    return false;
                }
            }
            return base.CanBeHitByProjectile(projectile);
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            base.OnHitByItem(player, item, hit, damageDone);
            if (RiposteGuardActive)
            {
                TriggerMeleeRiposte(player);
            }
            else
            {
                TryStartRiposteFromMeleeHit(player);
            }
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            base.OnHitByProjectile(projectile, hit, damageDone);
            if (!projectile.DamageType.CountsAsClass(DamageClass.Melee)
                || projectile.owner < 0 || projectile.owner >= Main.maxPlayers)
            {
                return;
            }

            Player player = Main.player[projectile.owner];
            if (RiposteGuardActive)
            {
                TriggerMeleeRiposte(player);
            }
            else
            {
                TryStartRiposteFromMeleeHit(player);
            }
        }

        // ── Sunlight Spear Storm (the airborne bullet-hell escalation of the volley) ──
        // He ascends on his wings (angel wings; flame wings once the Wrath ignites) and hangs aloft
        // while a dozen spear-nodes ring the player in three sequenced waves — each node telegraphs,
        // fires its spear, and dissipates. Landing exhausts him: the recovery is the reward.
        int _stormCd = 420;
        int _stormTimer;
        const int StormFirstWaveTick = 60;
        const float StormNodeRadius = 340f;
        protected virtual int StormWaveCount => 3;
        protected virtual int StormWaveIntervalTicks => 45;
        protected virtual int StormNodesPerWave => 4;
        protected virtual float StormSpearSpeed => 12f;

        void TickSpearStorm()
        {
            if (_stormTimer > 0)
            {
                _stormTimer++;
                Player player = Main.player[NPC.target];

                //Sequenced waves of nodes ringing the player, offset per wave
                int stormWaveClock = _stormTimer - StormFirstWaveTick;
                int stormWave = stormWaveClock / StormWaveIntervalTicks;
                bool stormWaveDue = stormWaveClock >= 0
                    && stormWaveClock % StormWaveIntervalTicks == 0
                    && stormWave < StormWaveCount;
                if (Main.netMode != NetmodeID.MultiplayerClient && !player.dead && stormWaveDue)
                {
                    SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.6f, Pitch = 0.3f }, player.Center);
                    for (int i = 0; i < StormNodesPerWave; i++)
                    {
                        float ang = MathHelper.ToRadians(stormWave * 30f) + MathHelper.TwoPi / StormNodesPerWave * i;
                        Vector2 pos = player.Center + ang.ToRotationVector2() * StormNodeRadius;
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, Vector2.Zero,
                            ModContent.ProjectileType<GwynSolarSpearNode>(), ExpertDamage.Projectile(ScaleAttackDamage(StormNodeExpertDamage)), 2f, Main.myPlayer,
                            22f, 1f, StormSpearSpeed); // ai[1]: Storm spears rebound once after a 90t terrain charge
                    }
                }
                //Radiance while he hangs aloft
                if (Main.rand.NextBool(2) && Main.netMode != NetmodeID.Server)
                {
                    int type = Main.rand.NextBool() ? DustID.GoldFlame : DustID.Electric;
                    Dust d = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(30f, 30f), type, new Vector2(0f, -1f), 60, default, 1.2f);
                    d.noGravity = true;
                }
                Lighting.AddLight(NPC.Center, 0.9f, 0.8f, 0.35f);

                if (_stormTimer == 200)
                {
                    Flight?.RequestLand();
                }
                if (_stormTimer >= 240 || player.dead)
                {
                    Flight?.RequestLand();
                    _stormTimer = 0;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        int stormCooldown = 900 + Main.rand.Next(300);
                        if (_wrathActive)
                        {
                            stormCooldown = 660 + Main.rand.Next(240);
                        }
                        _stormCd = ScaleCooldown(stormCooldown);
                        NPC.netUpdate = true;
                    }
                }
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_stormCd > 0)
            {
                _stormCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            float dist = NPC.Distance(target.Center);
            int stormRoll = _wrathActive ? 65 : 90;
            if (SummonedCastAllowed && !target.dead && target.active && dist > 250f && dist < 1000f && Main.rand.NextBool(stormRoll))
            {
                OnSummonedCastStarted(240);
                _stormTimer = 1;
                SetAttackLabel("Sunlight Spear Storm", 240);
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.9f, Pitch = -0.3f }, NPC.Center);
                EnterPhase(AttackPhase.NovaRecovery, 250); //park the ground machine for the whole storm
                Flight?.RequestTakeoff();
                NPC.netUpdate = true;
            }
        }

        // ── Gravity of the Sun (#13 — the keystone anti-kite) ────────────────────
        // He plants and a golden singularity forms at his chest: 40t of light spiralling inward (the
        // read), then a GwynGravityWell drags every player radially toward him for ~4s. The cast
        // releases Gwyn as soon as the well opens, so the field can feed directly into his next
        // attack. Resistible by holding away or rolling — but a stationary caster gets reeled into
        // his melee, where the reactive hook answers with the pressure string (_pullComboNudge).
        int _gravityCd = 500;
        int _gravityTimer;
        int _pullComboNudge;
        const int GravityChargeTicks = 40;
        const int GravityWellTicks = 240;
        const int GravitySequenceTicks = GravityChargeTicks + GravityWellTicks;

        void TickGravity()
        {
            if (_gravityTimer > 0)
            {
                _gravityTimer++;

                if (_gravityTimer <= GravityChargeTicks)
                {
                    NPC.velocity.X *= 0.75f; //planted only while the singularity forms
                    //The singularity forming: gold spiralling tightly inward to his chest
                    float progress = _gravityTimer / (float)GravityChargeTicks;
                    int count = 1 + (int)(progress * 3f);
                    for (int i = 0; i < count; i++)
                    {
                        float ang = Main.rand.NextFloat(MathHelper.TwoPi);
                        float radius = MathHelper.Lerp(120f, 15f, progress) + Main.rand.NextFloat(15f);
                        Vector2 pos = NPC.Center + ang.ToRotationVector2() * radius;
                        int type = Main.rand.NextBool() ? DustID.GoldFlame : DustID.GoldCoin;
                        Dust d = Dust.NewDustPerfect(pos, type, (NPC.Center - pos) * 0.1f, 60, default, 1.2f);
                        d.noGravity = true;
                    }
                    if (_gravityTimer == GravityChargeTicks)
                    {
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.7f, Pitch = -0.6f }, NPC.Center);
                            Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                                ModContent.ProjectileType<GwynGravityWell>(), 0, 0f, Main.myPlayer,
                                NPC.whoAmI, GravityWellTicks);
                            _pullComboNudge = GravityWellTicks;
                        }

                        //The field is now autonomous. Free the combat machine for the next tick and
                        //stop this helper from damping movement during whatever attack follows.
                        if (Phase == AttackPhase.NovaRecovery)
                        {
                            EnterPhase(AttackPhase.Idle, 0);
                        }
                        NPC.netUpdate = true;
                    }
                }
                Lighting.AddLight(NPC.Center, 1f, 0.85f, 0.35f);

                if (_gravityTimer >= GravitySequenceTicks)
                {
                    _gravityTimer = 0;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        _gravityCd = ScaleCooldown(800 + Main.rand.Next(300));
                        NPC.netUpdate = true;
                    }
                }
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_gravityCd > 0)
            {
                _gravityCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return;
            }
            Player gPlayer = Main.player[NPC.target];
            float gDist = NPC.Distance(gPlayer.Center);
            if (!gPlayer.dead && gPlayer.active && gDist > 200f && gDist < 1100f && Main.rand.NextBool(130))
            {
                _gravityTimer = 1;
                //The named cast ends when the autonomous well opens; subsequent attacks should get
                //their own telemetry identity even though the field remains active behind them.
                SetAttackLabel("Gravity of the Sun", GravityChargeTicks + 10);
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.7f }, NPC.Center);
                EnterPhase(AttackPhase.NovaRecovery, GravityChargeTicks + 5); //only park him for the cast
                NPC.netUpdate = true;
            }
        }

        // ── Unbroken Advance (#15 — anti-knockback / anti-stunlock) ──────────────
        // Not a dash: a slow, relentless, ARMORED march (999 defense — see TickDefenseRing) straight
        // at the player for 3 seconds, fire boiling off him, contact damage live (see the NPC.damage
        // line in AI). No winded recovery: the moment the march ends the combat machine is free, so
        // it flows straight into whatever attack the player's position deserves.
        int _advanceCd = 600;
        int _advanceTimer;
        int _advanceWallTicks;

        void TickAdvance()
        {
            if (_advanceTimer > 0)
            {
                _advanceTimer--;
                Player player = Main.player[NPC.target];
                int dir = player.Center.X > NPC.Center.X ? 1 : -1;
                NPC.direction = dir;
                NPC.spriteDirection = dir;
                NPC.velocity.X = dir * 2.2f;

                //Fire boiling off him + the scorch line his blade drags
                if (Main.netMode != NetmodeID.Server)
                {
                    if (Main.rand.NextBool(2))
                    {
                        Vector2 pos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                        int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                        Dust d = Dust.NewDustPerfect(pos, type, new Vector2(0f, -1.8f), 60, default, 1.4f);
                        d.noGravity = true;
                    }
                    Vector2 scorch = NPC.Bottom + new Vector2(-dir * 20f, -4f);
                    Dust s = Dust.NewDustPerfect(scorch, DustID.Torch, new Vector2(0f, -0.6f), 100, default, 1f);
                    s.noGravity = true;
                }
                if (_advanceTimer % 20 == 0)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.35f, Pitch = 0.3f }, NPC.Bottom);
                }
                Lighting.AddLight(NPC.Center, 0.9f, 0.5f, 0.15f);

                //Walked into the arena wall long enough — the march ends early
                if (NPC.collideX)
                {
                    if (++_advanceWallTicks > 30)
                    {
                        _advanceTimer = 0;
                    }
                }
                else
                {
                    _advanceWallTicks = 0;
                }

                if (_advanceTimer == 0 || player.dead)
                {
                    _advanceTimer = 0;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        _advanceCd = ScaleCooldown(900 + Main.rand.Next(300));
                        NPC.netUpdate = true;
                    }
                }
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_advanceCd > 0)
            {
                _advanceCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return;
            }
            Player aPlayer = Main.player[NPC.target];
            float aDist = NPC.Distance(aPlayer.Center);
            if (!aPlayer.dead && aPlayer.active && aDist > 250f && aDist < 900f && Main.rand.NextBool(140))
            {
                _advanceTimer = 180; //3 seconds of relentless
                _advanceWallTicks = 0;
                _cowardRingCompressionTimer = CowardRingCompressionTotalTicks;
                SetAttackLabel("Unbroken Advance", 190);
                if (Main.netMode != NetmodeID.Server)
                {
                    for (int i = 0; i < 24; i++)
                    {
                        Vector2 vel = Main.rand.NextVector2Circular(4f, 4f);
                        Dust d = Dust.NewDustPerfect(NPC.Center, DustID.Torch, vel, 40, default, 1.7f);
                        d.noGravity = true;
                    }
                }
                //The march + a beat: expiring lands him in Idle right as the march ends, so he can
                //combo into ANY attack immediately — no winded window.
                EnterPhase(AttackPhase.NovaRecovery, 182);
                NPC.netUpdate = true;
            }
        }

        // ── Winged Plunge (the wings' second act) ────────────────────────────────
        // He spreads his wings and rises (dome-aware: the ascent caps itself below any ceiling it
        // finds), hangs a beat to aim, then DIVES at the player's marked position trailing golden
        // echoes — ending in a flaming greatsword slash where they stood. The wings only ever show
        // while airborne (ShowWingsWhenGrounded is false — his cape keeps the grounded silhouette).
        int _plungeCd = 360;
        int _plungeTimer;
        int _plungePhase;
        Vector2 _plungeTarget;
        float _plungeApexY;

        const float PlungeRiseHeight = 380f;  //default ascent — clears the dome's center, not its edges
        const float PlungeCeilingPad = 70f;   //stay this far under whatever ceiling the check finds
        const int PlungeGroundWaveReachTiles = 60;
        const float PlungeExplosionDamageMult = 0.75f;

        // Attack spec — Winged Plunge / bespoke _plungePhase sequence.
        // Weapon: EnemySwordOfGwyn, held by the existing two-handed puppet rig throughout the move.
        // Tell: dome-aware rise (<=70t), then a 20t hover/aim lock with gold dust and a release sound.
        // Dive: 17px/t toward the locked point for <=55t; twelve cached body echoes plus dense
        // GoldFlame body dust stream backward along the committed path.
        // Impact: instant sword hit, an 8t rollable 240px circular blast,
        // and two 7px/t ground waves travelling 60 tiles (960px) per side. The blast's bright core
        // is 300px wide, exactly 25% larger than its hitbox; smoke and rays are decorative residue.
        // Selection: Idle/CasualStroll, 150-900px, own 480-719t cooldown after use.
        // Multiplayer: selection, damage, and projectile spawning are server-authoritative; plunge
        // phase/target are synchronized so client-only afterimages and dust follow the same dive.

        void TickWingedPlunge()
        {
            if (_plungeTimer > 0)
            {
                RunWingedPlunge();
                return;
            }
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_plungeCd > 0)
            {
                _plungeCd--;
                return;
            }
            if (Phase != AttackPhase.Idle && Phase != AttackPhase.CasualStroll)
            {
                return;
            }
            Player player = Main.player[NPC.target];
            float dist = NPC.Distance(player.Center);
            if (!player.dead && player.active && dist > 150f && dist < 900f && Main.rand.NextBool(75))
            {
                _plungeTimer = 1;
                _plungePhase = 0;
                //Dome-aware apex: rise the default height, but never within the pad of a ceiling
                float ceiling = FindCeilingY(NPC.Center, 30);
                _plungeApexY = NPC.Center.Y - PlungeRiseHeight;
                if (ceiling > 0f)
                {
                    _plungeApexY = System.Math.Max(_plungeApexY, ceiling + PlungeCeilingPad);
                }
                SetAttackLabel("Winged Plunge", 200);
                SoundEngine.PlaySound(SoundID.Item32 with { Volume = 0.6f, Pitch = 0.2f }, NPC.Center); //wingbeat whoosh
                EnterPhase(AttackPhase.NovaRecovery, 210); //park the ground machine for the flight
                Flight?.RequestTakeoff();
                NPC.netUpdate = true;
            }
        }

        void RunWingedPlunge()
        {
            _plungeTimer++;
            Player player = Main.player[NPC.target];
            if (player.dead || !player.active)
            {
                EndPlunge();
                return;
            }

            switch (_plungePhase)
            {
                case 0: //Rise on the wings (overriding the flight controller's own intent)
                    NPC.velocity = new Vector2(NPC.velocity.X * 0.8f, -6.5f);
                    if (Main.rand.NextBool(2) && Main.netMode != NetmodeID.Server)
                    {
                        Dust d = Dust.NewDustPerfect(NPC.Bottom + Main.rand.NextVector2Circular(14f, 6f), DustID.GoldFlame, new Vector2(0f, 2f), 80, default, 1.2f);
                        d.noGravity = true;
                    }
                    if (NPC.Center.Y <= _plungeApexY || _plungeTimer > 70)
                    {
                        _plungePhase = 1;
                        _plungeTimer = 1;
                        NPC.netUpdate = true;
                    }
                    break;

                case 1: //Hang and aim — the read
                    NPC.velocity *= 0.85f;
                    NPC.direction = player.Center.X > NPC.Center.X ? 1 : -1;
                    NPC.spriteDirection = NPC.direction;
                    if (_plungeTimer >= 20)
                    {
                        _plungeTarget = player.Center; //locked — reposition NOW
                        _plungePhase = 2;
                        _plungeTimer = 1;
                        SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.6f, Pitch = 0.4f }, NPC.Center);
                        NPC.netUpdate = true;
                    }
                    break;

                case 2: //The dive, trailing golden echoes
                {
                    Vector2 dir = (_plungeTarget - NPC.Center).SafeNormalize(Vector2.UnitY);
                    NPC.velocity = dir * 17f;
                    AfterimageTicks = Math.Max(AfterimageTicks, 3);
                    if (Main.netMode != NetmodeID.Server)
                    {
                        // Dense, mostly-gold motes cover the body while their low reverse velocity
                        // leaves a readable wake between the twelve cached puppet silhouettes.
                        for (int i = 0; i < 6; i++)
                        {
                            Vector2 pos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                            int type = Main.rand.NextBool(5) ? DustID.Torch : DustID.GoldFlame;
                            Dust d = Dust.NewDustPerfect(pos, type,
                                -dir * Main.rand.NextFloat(0.5f, 1.8f) + Main.rand.NextVector2Circular(0.45f, 0.45f),
                                70, new Color(255, 205, 86), Main.rand.NextFloat(0.75f, 1.3f));
                            d.noGravity = true;
                        }
                    }
                    Lighting.AddLight(NPC.Center, 1f, 0.8f, 0.3f);

                    bool arrived = Vector2.Distance(NPC.Center, _plungeTarget) < 48f;
                    if (arrived || NPC.collideX || NPC.collideY || _plungeTimer > 55)
                    {
                        //The flaming slash at the marked position
                        SetAttackLabel("Winged Plunge — Slash", 60);
                        SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.9f, Pitch = -0.4f }, NPC.Center);
                        SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.6f, Pitch = 0.1f }, NPC.Center);
                        Vector2 impactPosition = NPC.Bottom - new Vector2(0f, 20f);
                        UsefulFunctions.ScreenShake(impactPosition, 7f, 14);
                        if (Main.netMode != NetmodeID.Server)
                        {
                            for (int i = 0; i < 22; i++)
                            {
                                Vector2 vel = Main.rand.NextVector2Circular(5f, 5f);
                                int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                                Dust d = Dust.NewDustPerfect(impactPosition, type, vel, 40, default, 1.6f);
                                d.noGravity = true;
                            }
                        }
                        TryMeleeHit(reach: 140f);
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Vector2 spawn = NPC.Center + new Vector2(NPC.direction * 24f, -8f);
                            int waveDamage = (int)(MeleeDamage * 0.55f);
                            int arcDamage = (int)(MeleeDamage * 0.7f);
                            int columnDamage = Math.Max(1, (int)(MeleeDamage * PlungeExplosionDamageMult));
                            if (GetType() == typeof(Gwyn) && !TooEarly)
                            {
                                arcDamage = ExpertDamage.Projectile(PlungeArcExpertDamage);
                                columnDamage = ExpertDamage.Projectile(PlungeColumnExpertDamage);
                                waveDamage = ExpertDamage.Projectile(PlungeWaveExpertDamage);
                            }

                            Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, Vector2.Zero,
                                ModContent.ProjectileType<GwynFireArc>(), arcDamage, 4f, Main.myPlayer, NPC.direction, 2f);
                            Projectile.NewProjectile(NPC.GetSource_FromThis(), impactPosition, Vector2.Zero,
                                ModContent.ProjectileType<GwynDescentColumn>(),
                                columnDamage, 6f, Main.myPlayer,
                                GwynDescentColumn.WingedPlungeExplosionMode);
                            for (int direction = -1; direction <= 1; direction += 2)
                            {
                                Projectile.NewProjectile(NPC.GetSource_FromThis(), impactPosition, Vector2.Zero,
                                    ModContent.ProjectileType<GwynGroundFireWave>(), waveDamage, 5f,
                                    Main.myPlayer, direction, PlungeGroundWaveReachTiles);
                            }
                        }
                        Flight?.RequestLand();
                        _plungePhase = 3;
                        _plungeTimer = 1;
                        NPC.netUpdate = true;
                    }
                    break;
                }

                case 3: //Landing recovery
                    NPC.velocity.X *= 0.8f;
                    if (_plungeTimer >= 40)
                    {
                        EndPlunge();
                    }
                    break;
            }
        }

        void EndPlunge()
        {
            Flight?.RequestLand();
            _plungeTimer = 0;
            _plungePhase = 0;
            NPC.noGravity = false;
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                _plungeCd = ScaleCooldown(480 + Main.rand.Next(240));
                NPC.netUpdate = true;
            }
        }

        // ── Aerial Engagement (the answer to a player above him) ─────────────────
        // Attack spec — Aerial Engagement / _aerialPhase sequence.
        // Trigger:     the player's feet >= 48px above his (mid-jump, or on a platform/ledge his ground
        //              combos can't reach: those only start with the target within 48px vertically). A
        //              meter fills 1/tick while that holds and drains 1/tick otherwise; 40 fires it, so a
        //              single hop rarely does but repeated hops or standing up there will. Also needs
        //              Idle/Stroll/Closing, grounded, the flight cooldown, no other set-piece, and its own
        //              540-720t cooldown (360-480t below half health).
        // Flow:        takeoff -> fly to the move's staging point (<=70t) -> one aerial combo -> re-stage
        //              (2 moves, 3 below half health) -> exit. The exit is Winged Plunge's aim + dive slash
        //              when the player is on the ground below him, otherwise a plain landing and a 40t
        //              planted recovery (30t below half health) - the punish window.
        // Moves:       Skyward Uppercut (below-side, rising cut + climb), Hanging Overhead (above, falling
        //              cut + drop), Sky Lunge (level, dash solved to pass 150px beyond the player). Timing
        //              sheets on the GwynCombos entries: tells 36-46t on screen, live 15-18t (rollable).
        // Visuals:     gold spark spray on each swing's peak-speed tick plus a stream off the live blade
        //              (OnMeleeComboAttackTick); 5 cached body echoes for the whole engagement.
        // Hits:        Crippled 7s + On Fire 7s + Fracturing Armor 60s (OnHumanoidMeleeHit).
        // Multiplayer: the server decides trigger, moves and exit; phase, move, timer and dash are synced,
        //              and every machine runs the movement and starts the staged combo locally.
        enum AerialPhase : byte
        {
            None,
            Approach,
            Striking,
            Landing,
        }

        enum AerialMove : byte
        {
            Uppercut,
            Overhead,
            Lunge,
        }

        const float AerialTriggerHeight = 48f;
        const float AerialTriggerMaxHorizontal = 520f;
        const int AerialTriggerTicks = 40;
        const int AerialCooldownTicks = 540;
        const int AerialCooldownRandomTicks = 180;
        const int AerialCooldownTicksHalfHealth = 360;
        const int AerialCooldownRandomTicksHalfHealth = 120;
        const int AerialMovesPerEngagement = 2;
        const int AerialMovesPerEngagementHalfHealth = 3;
        const int AerialParkTicks = 30;              // NovaRecovery park, refreshed whenever it lapses
        const int AerialApproachMaxTicks = 70;
        const int AerialMaxEngagementTicks = 600;    // the flight controller force-lands at 720
        const int AerialLandingTimeoutTicks = 150;
        const int AerialLandingRecoveryTicks = 40;
        const int AerialDiveParkTicks = 140;
        const int AerialAfterimageSamples = 10;
        const int AerialPeakSparkCount = 16;
        const float AerialArriveRadius = 28f;
        const float AerialFlySpeed = 9f;
        const float AerialFlySteer = 0.2f;
        // Approach speed is capped at this fraction of the remaining distance, so he eases into the stage.
        const float AerialFlyBrakeRatio = 0.15f;
        const float AerialTellTracking = 0.08f;
        const float AerialHoverDamping = 0.88f;
        const float AerialAbandonDistance = 480f;
        const float AerialDiveMinDrop = 40f;         // player's centre this far below his for the dive exit
        const float AerialStrikeDecay = 3f;
        // Staging offsets from the player's centre: +X is toward Gwyn's side, +Y is down.
        static readonly Vector2 UppercutStageOffset = new Vector2(70f, 90f);
        static readonly Vector2 OverheadStageOffset = new Vector2(60f, -140f);
        static readonly Vector2 LungeStageOffset = new Vector2(170f, 0f);
        const float UppercutClimbSpeed = 8f;
        const float UppercutDriftSpeed = 2.5f;
        const float OverheadDropSpeed = 6f;
        const float OverheadDriftSpeed = 2f;
        // Sky Lunge: speed v0*e^(-k*p) over the step covers the gap plus the overshoot. From the 170px
        // stage v0 comes out near the 26px/t cap, so he reaches the player around the cut's 10-tick peak.
        const float LungeOvershoot = 150f;
        const float LungeLeadTicks = 12f;
        const float LungeDecay = 4f;
        const float LungeMaxSpeed = 26f;

        AerialPhase _aerialPhase;
        AerialMove _aerialMove;
        int _aerialTimer;
        int _aerialTotalTicks;         // only read on the server
        int _aerialMovesDone;
        int _aerialCd = 300;           // server only
        int _aerialTriggerMeter;       // server only
        bool _aerialComboStarted;
        bool _aerialStartRequested;
        int _aerialStrikeElapsed = -1; // written by OnMeleeComboAttackTick for the aerial combos
        int _aerialStrikeTotal;
        Vector2 _aerialDashVelocity;
        Vector2 _aerialPreviousTip;    // spark direction sample, visual only

        // Aerial debuffs apply for the whole engagement and for Winged Plunge (standalone or the aerial exit).
        bool AerialStrikeActive => _aerialPhase != AerialPhase.None || _plungeTimer > 0;

        void TickAerialEngagement()
        {
            Player player = Main.player[NPC.target];

            if (_aerialPhase == AerialPhase.None)
            {
                if (Main.netMode == NetmodeID.MultiplayerClient)
                {
                    return;
                }
                if (_aerialCd > 0)
                {
                    _aerialCd--;
                }

                bool playerAbove = player.active && !player.dead
                    && NPC.Bottom.Y - player.Bottom.Y >= AerialTriggerHeight
                    && Math.Abs(player.Center.X - NPC.Center.X) <= AerialTriggerMaxHorizontal;
                if (playerAbove)
                {
                    _aerialTriggerMeter++;
                }
                else
                {
                    _aerialTriggerMeter = Math.Max(0, _aerialTriggerMeter - 1);
                }

                bool freePhase = Phase == AttackPhase.Idle
                    || Phase == AttackPhase.CasualStroll
                    || Phase == AttackPhase.ClosingDistance;
                bool canTakeOff = Flight != null
                    && !Flight.IsAirborne
                    && Flight.CooldownRemaining <= 0
                    && NPC.velocity.Y == 0f;
                bool triggered = _aerialTriggerMeter >= AerialTriggerTicks && _aerialCd <= 0;
                if (!triggered || !freePhase || SetPieceRunning || !canTakeOff)
                {
                    return;
                }

                // The player is above him, so the opener is always the rising cut.
                _aerialTriggerMeter = 0;
                _aerialPhase = AerialPhase.Approach;
                _aerialMove = AerialMove.Uppercut;
                _aerialTimer = 0;
                _aerialTotalTicks = 0;
                _aerialMovesDone = 0;
                EnterPhase(AttackPhase.NovaRecovery, AerialParkTicks);
                Flight.RequestTakeoff();
                SetAttackLabel("Aerial Engagement", 90);
                SoundEngine.PlaySound(SoundID.Item32 with { Volume = 0.7f, Pitch = 0.1f }, NPC.Center);
                NPC.netUpdate = true;
                return;
            }

            _aerialTimer++;
            _aerialTotalTicks++;
            AfterimageTicks = Math.Max(AfterimageTicks, 3);

            // Keep the ground machine parked in NovaRecovery between moves, so no set-piece or ground
            // combo starts mid-flight. The aerial combo's own phases replace the park while a move plays.
            bool comboRunning = Phase == AttackPhase.MeleeComboTelegraph
                || Phase == AttackPhase.MeleeComboAttack
                || Phase == AttackPhase.MeleeComboPause
                || Phase == AttackPhase.MeleeComboRecovery;
            if (!comboRunning && Phase != AttackPhase.NovaRecovery)
            {
                EnterPhase(AttackPhase.NovaRecovery, AerialParkTicks);
            }

            bool staggered = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0;
            bool lostTarget = !player.active || player.dead;
            bool overtime = _aerialTotalTicks > AerialMaxEngagementTicks;
            bool mustAbort = _aerialPhase != AerialPhase.Landing && (staggered || lostTarget || overtime);
            if (mustAbort && Main.netMode != NetmodeID.MultiplayerClient)
            {
                BeginAerialLanding();
                return;
            }

            switch (_aerialPhase)
            {
                case AerialPhase.Approach:
                {
                    // Clients never ran the server's takeoff request; RequestTakeoff ignores repeats.
                    if (Flight != null && !Flight.IsAirborne)
                    {
                        Flight.RequestTakeoff();
                    }
                    NPC.noGravity = true;

                    Vector2 stage = AerialStagePoint(player);
                    Vector2 toStage = stage - NPC.Center;
                    float stageDistance = toStage.Length();
                    float flySpeed = Math.Min(AerialFlySpeed, stageDistance * AerialFlyBrakeRatio);
                    Vector2 desiredVelocity = toStage.SafeNormalize(Vector2.Zero) * flySpeed;
                    NPC.velocity = Vector2.Lerp(NPC.velocity, desiredVelocity, AerialFlySteer);

                    int faceDirection = 1;
                    if (player.Center.X < NPC.Center.X)
                    {
                        faceDirection = -1;
                    }
                    NPC.direction = faceDirection;
                    NPC.spriteDirection = faceDirection;

                    if (Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        break;
                    }

                    bool arrived = stageDistance <= AerialArriveRadius;
                    if (!arrived && _aerialTimer < AerialApproachMaxTicks)
                    {
                        break;
                    }
                    if (NPC.Distance(player.Center) > AerialAbandonDistance)
                    {
                        BeginAerialLanding();
                        break;
                    }

                    _aerialPhase = AerialPhase.Striking;
                    _aerialTimer = 0;
                    _aerialComboStarted = false;
                    NPC.netUpdate = true;
                    break;
                }

                case AerialPhase.Striking:
                {
                    NPC.noGravity = true;

                    // Start the staged move on the server; PuppetNPC's phase snapshot carries it to clients.
                    // CanSelectMeleeCombo admits only that combo while _aerialStartRequested is set.
                    if (!_aerialComboStarted && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        _aerialComboStarted = true;
                        _aerialStartRequested = true;
                        bool started = TryStartMeleeCombo(NPC.Distance(player.Center));
                        _aerialStartRequested = false;
                        if (!started)
                        {
                            BeginAerialLanding();
                        }
                        break;
                    }

                    if (Phase == AttackPhase.MeleeComboTelegraph)
                    {
                        // Hang at the stage through the tell, drifting with the player.
                        Vector2 tellStage = AerialStagePoint(player);
                        Vector2 tellVelocity = (tellStage - NPC.Center) * 0.1f;
                        if (tellVelocity.Length() > AerialFlySpeed)
                        {
                            tellVelocity = tellVelocity.SafeNormalize(Vector2.Zero) * AerialFlySpeed;
                        }
                        NPC.velocity = Vector2.Lerp(NPC.velocity, tellVelocity, AerialTellTracking);
                        break;
                    }

                    if (Phase == AttackPhase.MeleeComboAttack && _aerialStrikeElapsed >= 0)
                    {
                        float progress = _aerialStrikeElapsed / (float)Math.Max(1, _aerialStrikeTotal);
                        float strikeFalloff = (float)Math.Exp(-AerialStrikeDecay * progress);

                        if (_aerialMove == AerialMove.Uppercut)
                        {
                            NPC.velocity = new Vector2(NPC.direction * UppercutDriftSpeed * strikeFalloff,
                                -UppercutClimbSpeed * strikeFalloff);
                        }
                        else if (_aerialMove == AerialMove.Overhead)
                        {
                            NPC.velocity = new Vector2(NPC.direction * OverheadDriftSpeed * strikeFalloff,
                                OverheadDropSpeed * strikeFalloff);
                        }
                        else
                        {
                            if (_aerialStrikeElapsed == 0)
                            {
                                // Solve the dash at release: v0*e^(-k*p) over the step covers v0*T*(1-e^-k)/k,
                                // set equal to the gap to the led player plus the overshoot.
                                Vector2 aimPoint = player.Center + player.velocity * LungeLeadTicks;
                                Vector2 toAim = aimPoint - NPC.Center;
                                float travel = toAim.Length() + LungeOvershoot;
                                float coverage = _aerialStrikeTotal * (1f - (float)Math.Exp(-LungeDecay)) / LungeDecay;
                                float launchSpeed = Math.Min(LungeMaxSpeed, travel / Math.Max(1f, coverage));
                                _aerialDashVelocity = toAim.SafeNormalize(new Vector2(NPC.direction, 0f)) * launchSpeed;
                                if (Main.netMode == NetmodeID.Server)
                                {
                                    NPC.netUpdate = true;
                                }
                            }
                            float dashFalloff = (float)Math.Exp(-LungeDecay * progress);
                            NPC.velocity = _aerialDashVelocity * dashFalloff;
                        }

                        _aerialStrikeElapsed = -1;
                        break;
                    }

                    if (comboRunning || Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        // Tail, pause and recovery: hang nearly still. This is the aerial punish window.
                        NPC.velocity *= AerialHoverDamping;
                        break;
                    }

                    _aerialMovesDone++;
                    int movesAllowed = AerialMovesPerEngagement;
                    if (HalfHealthMovesUnlocked)
                    {
                        movesAllowed = AerialMovesPerEngagementHalfHealth;
                    }

                    // The player is back on the ground below him: finish with Winged Plunge's dive slash,
                    // entering at its hang-and-aim beat because he is already airborne.
                    bool playerGroundedBelow = player.velocity.Y == 0f
                        && player.Center.Y > NPC.Center.Y + AerialDiveMinDrop;
                    if (playerGroundedBelow)
                    {
                        _aerialPhase = AerialPhase.None;
                        _aerialCd = RollAerialCooldown();
                        _plungeTimer = 1;
                        _plungePhase = 1;
                        EnterPhase(AttackPhase.NovaRecovery, AerialDiveParkTicks);
                        SetAttackLabel("Aerial Engagement: Dive Slash", 90);
                        NPC.netUpdate = true;
                        break;
                    }

                    if (_aerialMovesDone >= movesAllowed)
                    {
                        BeginAerialLanding();
                        break;
                    }

                    // Next move: the rising cut again only if the player is still above him, never the same
                    // move twice in a row.
                    bool stillAbove = player.Center.Y < NPC.Center.Y - AerialTriggerHeight;
                    AerialMove nextMove = AerialMove.Lunge;
                    if (stillAbove && _aerialMove != AerialMove.Uppercut)
                    {
                        nextMove = AerialMove.Uppercut;
                    }
                    else if (_aerialMove == AerialMove.Lunge)
                    {
                        nextMove = AerialMove.Overhead;
                    }
                    _aerialMove = nextMove;
                    _aerialPhase = AerialPhase.Approach;
                    _aerialTimer = 0;
                    NPC.netUpdate = true;
                    break;
                }

                case AerialPhase.Landing:
                {
                    // The flight controller's Land mode owns the descent; only the server ends the engagement.
                    Flight?.RequestLand();
                    if (Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        break;
                    }

                    bool landed = Flight == null || !Flight.IsAirborne;
                    if (!landed && _aerialTimer <= AerialLandingTimeoutTicks)
                    {
                        break;
                    }

                    _aerialPhase = AerialPhase.None;
                    _aerialCd = RollAerialCooldown();
                    NPC.noGravity = false;
                    int landingRecovery = AerialLandingRecoveryTicks;
                    if (HalfHealthMovesUnlocked)
                    {
                        landingRecovery = (int)Math.Round(AerialLandingRecoveryTicks * HalfHealthRecoveryMult);
                    }
                    EnterPhase(AttackPhase.NovaRecovery, landingRecovery);
                    NPC.netUpdate = true;
                    break;
                }
            }
        }

        ///<summary>Where Gwyn hangs before the staged move, relative to the player on his own side. A point
        ///inside terrain (a player standing on a ledge) falls back to the player's height, and the dome
        ///ceiling caps it from above.</summary>
        Vector2 AerialStagePoint(Player player)
        {
            Vector2 offset = LungeStageOffset;
            if (_aerialMove == AerialMove.Uppercut)
            {
                offset = UppercutStageOffset;
            }
            else if (_aerialMove == AerialMove.Overhead)
            {
                offset = OverheadStageOffset;
            }

            int side = 1;
            if (NPC.Center.X < player.Center.X)
            {
                side = -1;
            }

            Vector2 stage = player.Center + new Vector2(side * offset.X, offset.Y);
            Vector2 stageTopLeft = stage - NPC.Size * 0.5f;
            if (Collision.SolidCollision(stageTopLeft, NPC.width, NPC.height))
            {
                stage.Y = player.Center.Y;
            }

            float ceiling = FindCeilingY(stage, 20);
            if (ceiling > 0f)
            {
                float highestAllowedCenter = ceiling + NPC.height * 0.5f + 8f;
                stage.Y = Math.Max(stage.Y, highestAllowedCenter);
            }
            return stage;
        }

        void BeginAerialLanding()
        {
            Flight?.RequestLand();
            // Also fall while a stagger has paused the flight controller's Land mode.
            NPC.noGravity = false;
            _aerialPhase = AerialPhase.Landing;
            _aerialTimer = 0;
            NPC.netUpdate = true;
        }

        int RollAerialCooldown()
        {
            int cooldown = AerialCooldownTicks + Main.rand.Next(AerialCooldownRandomTicks);
            if (HalfHealthMovesUnlocked)
            {
                cooldown = AerialCooldownTicksHalfHealth + Main.rand.Next(AerialCooldownRandomTicksHalfHealth);
            }
            return ScaleCooldown(cooldown);
        }

        ///<summary>World Y of the first solid tile BOTTOM above the point (scanning up), or -1 if none
        ///in range — the dome-clearance check for the Winged Plunge's ascent.</summary>
        static float FindCeilingY(Vector2 worldPos, int maxTilesUp)
        {
            int tx = (int)(worldPos.X / 16f);
            int ty = (int)(worldPos.Y / 16f);
            if (tx < 5 || tx > Main.maxTilesX - 5)
            {
                return -1f;
            }
            for (int d = 2; d <= maxTilesUp; d++)
            {
                int y = ty - d;
                if (y <= 5)
                {
                    break;
                }
                Tile tile = Main.tile[tx, y];
                if (tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType])
                {
                    return (y + 1) * 16f;
                }
            }
            return -1f;
        }

        // ── Firestorm (summoned rain — the anti-heal / anti-camp pressure) ───────
        // Not a swing: it's channeled magic that rains fireballs over the player's area for a couple
        // seconds while Gwyn keeps pursuing, so standing still to heal is answered. Own cooldown.
        int _firestormCd = 480;

        void TickFirestorm()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_firestormCd > 0)
            {
                _firestormCd--;
                return;
            }
            Player player = Main.player[NPC.target];
            if (SummonedCastAllowed && !player.dead && player.active && NPC.Distance(player.Center) > 400f && Main.rand.NextBool(160))
            {
                OnSummonedCastStarted(150);
                _firestormCd = ScaleCooldown(900 + Main.rand.Next(300));
                SetAttackLabel("Firestorm", 190);
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Gwyn.RainsDeath"), 235, 130, 40);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<GwynFirestorm>(), 0, 0f, Main.myPlayer, ExpertDamage.Projectile(ScaleAttackDamage(FirestormExpertDamage)), 150f);
            }
        }

        // ── Descent of the Sun (the epic set-piece) ──────────────────────────────
        // Summoned magic: a meteor of sunlight hangs high over the player, marks its impact, then
        // crashes with a huge explosion + crater fireballs. Long cooldown — it's the "oh no" moment.
        int _descentCd = 900;

        void TickDescent()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (_descentCd > 0)
            {
                _descentCd--;
                return;
            }
            Player player = Main.player[NPC.target];
            if (SummonedCastAllowed && !player.dead && player.active && Main.rand.NextBool(220))
            {
                OnSummonedCastStarted(120);
                _descentCd = ScaleCooldown(1500 + Main.rand.Next(600));
                SetAttackLabel("Descent of the Sun", 130);
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Gwyn.Fury"), 255, 200, 60);
                Vector2 spawn = new Vector2(player.Center.X, player.Center.Y - 640f);
                int descentDamage = ExpertDamage.Projectile(ScaleAttackDamage(DescentExpertDamage));
                Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, Vector2.Zero,
                    ModContent.ProjectileType<GwynDescentMeteor>(), descentDamage, 0f,
                    Main.myPlayer, descentDamage, player.Center.X, ArenaCenter.Y);
            }
        }

        // ── Weapon-swing hooks. Phase 2 drives the bespoke reactive greatsword moveset above; the
        //    magic set-pieces (lightning spear etc.) layer on in Phase 3. ──────────────────────────
        protected override void DoMeleeAttack()
        {
            SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.7f, PitchVariance = 0.2f }, NPC.Center);
            TryMeleeHit();
            SpawnGwynSwordArc(ComboMotion.HorizontalSweep,
                Math.Max(1, GetMeleeSwingTicks(MeleeAttackTicks)));
        }

        // Gwyn's sword art reaches about 88px from the authored 14%/86% grip after its 0.75 draw
        // scale. VanillaSwordArc's 94px reference radius and 1.1 internal scale put its outer edge
        // at this same distance, so the crescent overlaps the blade rather than reading half-sized.
        const float GwynSwordArcRadius = 88f;
        const int LandingSwordArcTicks = 10;
        bool _swordArcSpawnedForStep;

        protected override void OnMeleeComboStarted(MeleeCombo combo)
        {
            base.OnMeleeComboStarted(combo);
            _swordArcSpawnedForStep = false;
            _lordsVerdictConjured = false;
            ResetFlurryPursuit(releasePause: false);
            _aerialStrikeElapsed = -1;

            // Delayed swing (below half health): roll whether this heavy tell holds its cocked end.
            _delayedSwingHoldTicks = 0;
            _delayedSwingGlinted = false;
            bool heavySwingTell = HalfHealthMovesUnlocked
                && combo.HeavyCommit
                && combo.RuntimeV2Clip == null
                && combo.Name != WrathFlurryName
                && combo.Name != LordsVerdictName   // the giant sword's glint is its own tell
                && combo.Steps != null
                && combo.Steps.Length > 0
                && combo.Steps[0].TelegraphTicks >= DelayedSwingMinTelegraph
                && combo.Steps[0].Motion != ComboMotion.LowAxeRun;
            bool rollsDelay = heavySwingTell
                && Main.netMode != NetmodeID.MultiplayerClient
                && Main.rand.NextBool(DelayedSwingChanceDenominator);
            if (rollsDelay)
            {
                _delayedSwingHoldTicks = Main.rand.Next(DelayedSwingMinHold, DelayedSwingMaxHold + 1);
                if (Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }
            }
        }

        static bool IsGwynSwordSlashMotion(ComboMotion motion)
            => motion == ComboMotion.OverheadArc || motion == ComboMotion.UnderhandArc
            || motion == ComboMotion.HorizontalSweep || motion == ComboMotion.VerticalChop
            || motion == ComboMotion.GroundSlam || motion == ComboMotion.IaidoDraw
            || motion == ComboMotion.DoubleSpinSlam || motion == ComboMotion.Spin
            || motion == ComboMotion.LeapSlam || motion == ComboMotion.RisingUppercutLeap
            || motion == ComboMotion.ApexDiveCleave;

        void SpawnGwynSwordArc(ComboMotion motion, int duration, bool forceReverse = false)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            duration = Math.Max(1, duration);
            bool reverse = forceReverse || motion == ComboMotion.UnderhandArc
                || motion == ComboMotion.RisingUppercutLeap;
            int sweepDirection = (reverse ? -1 : 1) * NPC.direction;
            VanillaSwordArcSettings settings = new VanillaSwordArcSettings
            {
                Texture = VanillaSwordArcTexture.NightsEdge,
                Easing = VanillaSwordArcEasing.Linear,
                Duration = duration,
                StartAngle = PuppetWeaponDirection.ToRotation(),
                SweepAngle = sweepDirection * MathHelper.Pi,
                Radius = GwynSwordArcRadius,
                Opacity = 0.62f,
                FadeInFraction = Math.Min(0.12f, 2f / duration),
                FadeOutFraction = Math.Min(0.35f, 5f / duration),
                AfterimageLag = MathHelper.PiOver4,
                AfterimageOpacity = 0.58f,
                BodyOpacity = 0.82f,
                CoreOpacity = 0.18f,
                DrawTipSparkle = false,
                TintWithWorldLighting = true,
                DarkColor = new Color(72, 8, 3),
                BodyColor = new Color(225, 61, 8),
                CoreColor = new Color(255, 178, 68),
                DrawCinderOverlay = true,
                CinderOverlayOpacity = 0.62f,
                CinderOverlayDarkColor = new Color(64, 8, 2),
                CinderOverlayFlameColor = new Color(255, 116, 14),
                CinderOverlayCoreColor = new Color(255, 236, 172),
                DustType = -1,
                DustCount = 0,
                TrackPuppetBlade = true,
                EnableCollision = false,
            };

            VanillaSwordArc.SpawnForNPC(NPC.GetSource_FromAI(), NPC, 0, 0f, Main.myPlayer,
                settings, Vector2.Zero, hostile: false);
        }

        protected override void OnMeleeComboTelegraphTick(
            MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            base.OnMeleeComboTelegraphTick(combo, step, elapsed, total);

            // Lord's Verdict: the server conjures the giant sword on the tell's first tick; it forms above him
            // and follows his combo from there.
            bool verdictStart = combo.Name == LordsVerdictName && !_lordsVerdictConjured && Main.netMode != NetmodeID.MultiplayerClient;
            if (verdictStart)
            {
                _lordsVerdictConjured = true;
                int giantDamage = (int)(MeleeDamage * LordsVerdictGiantDamage);
                if (GetType() == typeof(Gwyn) && !TooEarly)
                {
                    giantDamage = ExpertDamage.Projectile(VerdictGiantExpertDamage);
                }

                float tipWaveFlag = 0f;
                if (LordsVerdictTipWave)
                {
                    tipWaveFlag = 1f;
                }

                Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<Content.Projectiles.Enemy.Gwyn.GwynLordsVerdictBlade>(), giantDamage, 6f,
                    Main.myPlayer, NPC.whoAmI, tipWaveFlag);
            }

            if (combo.Name != CinderfallName || Main.dedServ)
            {
                return;
            }

            float progress = MathHelper.Clamp(elapsed / (float)Math.Max(1, total - 1), 0f, 1f);
            float bladeReach = ComboReachBase * 0.7f * step.ReachMult;
            Vector2 bladeTip = PuppetWeaponTipPosition(bladeReach);
            Lighting.AddLight(bladeTip, 1.15f * progress, 0.35f * progress, 0.06f);

            // Ember charge converges onto the raised sword tip throughout the 44-tick tell. The
            // tighter, brighter final frames make the release readable without extending the timer.
            if (elapsed % 2 == 0)
            {
                float radius = MathHelper.Lerp(30f, 8f, progress);
                for (int i = 0; i < 2; i++)
                {
                    Vector2 offset = Main.rand.NextVector2Circular(radius, radius);
                    int dustType = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                    Dust dust = Dust.NewDustPerfect(bladeTip + offset, dustType,
                        -offset * MathHelper.Lerp(0.06f, 0.16f, progress), 70, default,
                        MathHelper.Lerp(0.85f, 1.45f, progress));
                    dust.noGravity = true;
                }
            }

            if (elapsed == 0)
            {
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.65f, Pitch = -0.35f }, bladeTip);
            }
            else if (elapsed == total - 10)
            {
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.8f, Pitch = 0.15f }, bladeTip);
            }
        }

        ///<summary>Each swing trails cinder-fire; the heavier ones (reach ≥ 1.15) fling a fire
        ///crescent forward so melee reaches a tile or two past the blade.</summary>
        protected override void OnMeleeComboAttackTick(
            MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            float progress = elapsed / (float)Math.Max(1, total - 1);
            float bladeReach = ComboReachBase * 0.7f * step.ReachMult;

            // The pursuit run is a CARRY, not a swing: the blade is held low and trailing and deals
            // no damage. Drawing the slash crescent across it would advertise a hit that does not
            // exist. It still shows embers, which is the whole point of dragging a burning
            // greatsword — they just stream off the tip instead of leading it.
            if (step.Motion == ComboMotion.LowAxeRun)
            {
                EmitPursuitDragEmbers(bladeReach, elapsed);
                return;
            }

            // A release feint (out of reach when the tell ended) is a held pose with no hitbox: no fire,
            // no crescent. Labelled here because every machine sees the synced Feint motion.
            if (step.Motion == ComboMotion.Feint)
            {
                string feintLabel = combo.Name + " (feint: out of reach)";
                if (DebugAttackLabel != feintLabel)
                {
                    SetAttackLabel(feintLabel, ReleaseFeintTicks + ReleaseFeintRecoveryTicks + 30);
                }
                return;
            }

            bool landingTimedSlash = step.Motion == ComboMotion.LeapSlam && UseLandingTimedLeapSlam;
            if (!_swordArcSpawnedForStep && !landingTimedSlash && elapsed == 0
                && step.DealsDamage && IsGwynSwordSlashMotion(step.Motion))
            {
                int duration = total;
                if (step.Motion == ComboMotion.RisingUppercutLeap)
                {
                    duration = Math.Min(total, Math.Max(1, GetMeleeSwingTicks(0)));
                }
                SpawnGwynSwordArc(step.Motion, duration);
                _swordArcSpawnedForStep = true;
            }

            // Past the step's hit window the blade is harmless. The tracked sprite and its cinder
            // material still finish the real visual swing, but damaging-looking ember spray stops.
            bool followingThrough = step.HitWindowEnd > 0f && progress > step.HitWindowEnd;
            if (!followingThrough)
            {
                EmitSwingFireDust(bladeReach, elapsed);
            }

            bool aerialSwing = IsAerialComboName(combo.Name);
            if (aerialSwing)
            {
                // TickAerialEngagement drives his flight from the swing's own clock.
                _aerialStrikeElapsed = elapsed;
                _aerialStrikeTotal = total;
            }

            // Aerial swings shed gold sparks along the tip's own motion: a spray on the peak-speed tick
            // (EaseInTicks, the fastest frame of a Weighted cut) and a thin stream while the blade is live.
            if (aerialSwing && !Main.dedServ)
            {
                Vector2 tip = PuppetWeaponTipPosition(bladeReach);
                Vector2 tipMotion = Vector2.Zero;
                if (elapsed > 0)
                {
                    tipMotion = tip - _aerialPreviousTip;
                }
                _aerialPreviousTip = tip;
                Vector2 sparkDirection = tipMotion.SafeNormalize(new Vector2(NPC.direction, 0f));

                if (elapsed == step.EaseInTicks)
                {
                    for (int i = 0; i < AerialPeakSparkCount; i++)
                    {
                        float spread = Main.rand.NextFloat(-0.5f, 0.5f);
                        Vector2 sparkVelocity = sparkDirection.RotatedBy(spread) * Main.rand.NextFloat(4f, 10f);
                        Dust spark = Dust.NewDustPerfect(tip, DustID.GoldFlame, sparkVelocity,
                            20, new Color(255, 225, 100), Main.rand.NextFloat(0.9f, 1.4f));
                        // Half keep gravity and fall away like embers.
                        spark.noGravity = i % 2 == 0;
                    }
                }

                if (!followingThrough && elapsed % 2 == 0)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 sparkPosition = tip + Main.rand.NextVector2Circular(8f, 8f);
                        Vector2 sparkVelocity = sparkDirection * Main.rand.NextFloat(2f, 5f)
                            + Main.rand.NextVector2Circular(1f, 1f);
                        Dust spark = Dust.NewDustPerfect(sparkPosition, DustID.GoldFlame, sparkVelocity,
                            30, new Color(255, 225, 100), Main.rand.NextFloat(0.7f, 1.1f));
                        spark.noGravity = true;
                    }
                }
            }

            // Leap hits resolve on landing; emitting their fire at takeoff would contradict the
            // telegraph. The rising uppercut is the opposite case: its blade sweep is over within a
            // single weapon animation and the rest of its 150-tick step is the ascent and the
            // falling hold, so the mid-phase default would throw the crescent from mid-air long
            // after the hit had already resolved.
            if (step.Motion == ComboMotion.RisingUppercutLeap)
            {
                if (elapsed == 4)
                {
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.9f, Pitch = -0.1f }, NPC.Center);
                    EmitComboCinders(step);
                }
            }
            else if (step.Motion != ComboMotion.LeapSlam)
            {
                // Weighted cuts throw their crescent on the peak-speed tick; other eases at mid-step.
                int cinderTick = total / 2;
                if (step.Ease == SwingEaseStyle.Weighted)
                {
                    cinderTick = step.EaseInTicks;
                }
                if (elapsed == cinderTick)
                {
                    EmitComboCinders(step);
                }
            }
        }

        protected override void OnLandingTimedLeapSlamSwingTick(MeleeComboStep step, float progress)
        {
            if (_swordArcSpawnedForStep || !step.DealsDamage)
            {
                return;
            }

            int remainingSwingTicks = Math.Max(5,
                (int)Math.Ceiling((1f - MathHelper.Clamp(progress, 0f, 1f)) * LandingSwordArcTicks));
            SpawnGwynSwordArc(step.Motion, remainingSwingTicks);
            _swordArcSpawnedForStep = true;
        }

        void EmitSwingFireDust(float bladeReach, int elapsed)
        {
            if (Main.netMode == NetmodeID.Server || elapsed % 2 != 0)
                return;

            Vector2 hand = PuppetHandPosition;
            Vector2 tip = PuppetWeaponTipPosition(bladeReach);
            Vector2 direction = (tip - hand).SafeNormalize(new Vector2(NPC.direction, 0f));
            for (int i = 0; i < 3; i++)
            {
                Vector2 position = Vector2.Lerp(hand, tip, Main.rand.NextFloat(0.38f, 1f))
                    + Main.rand.NextVector2Circular(6f, 6f);
                int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                Dust dust = Dust.NewDustPerfect(position, type,
                    direction * Main.rand.NextFloat(1.2f, 2.8f) + Main.rand.NextVector2Circular(0.8f, 0.8f),
                    60, default, Main.rand.NextFloat(1.05f, 1.55f));
                dust.noGravity = true;
            }
        }

        ///<summary>Embers shed by the greatsword dragged low and behind during Sunlight Pursuit.
        ///They fall off the blade and drift BACKWARD out of his run, so the trail marks where he has
        ///been — the opposite read from a swing's dust, which leads the edge toward where it will
        ///hit. Emitted every 3rd tick so a run of arbitrary length stays cheap.</summary>
        void EmitPursuitDragEmbers(float bladeReach, int elapsed)
        {
            if (Main.netMode == NetmodeID.Server || elapsed % 3 != 0)
                return;

            Vector2 hand = PuppetHandPosition;
            Vector2 tip = PuppetWeaponTipPosition(bladeReach);
            for (int i = 0; i < 2; i++)
            {
                Vector2 position = Vector2.Lerp(hand, tip, Main.rand.NextFloat(0.55f, 1f))
                    + Main.rand.NextVector2Circular(5f, 5f);
                int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                Vector2 velocity = new Vector2(-NPC.direction * Main.rand.NextFloat(0.8f, 2.2f),
                    Main.rand.NextFloat(-1.1f, -0.2f));
                Dust dust = Dust.NewDustPerfect(position, type, velocity,
                    60, default, Main.rand.NextFloat(0.9f, 1.45f));
                dust.noGravity = true;
            }

            Lighting.AddLight(tip, 0.9f, 0.45f, 0.12f);
        }

        protected override void OnComboStepCompleted(MeleeComboStep step)
        {
            base.OnComboStepCompleted(step);
            // Only a real landing gets the leap's impact crescent. A timed-out airborne leap keeps
            // its normal recovery without producing a disconnected ground effect.
            if (step.Motion == ComboMotion.LeapSlam && NPC.velocity.Y == 0f)
            {
                EmitComboCinders(step);
            }
            _swordArcSpawnedForStep = false;
        }

        void EmitComboCinders(MeleeComboStep step)
        {

            // Fire dust follows the same authored hand-to-tip line as collision and slash VFX.
            if (Main.netMode != NetmodeID.Server)
            {
                float bladeReach = ComboReachBase * 0.7f * step.ReachMult;
                Vector2 bladeTip = PuppetWeaponTipPosition(bladeReach);
                for (int i = 0; i < 5; i++)
                {
                    int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                    int dust = Dust.NewDust(bladeTip - new Vector2(8f, 20f), 16, 40, type, NPC.direction * 1.5f, 0f, 60, default, 1.4f);
                    Main.dust[dust].noGravity = true;
                }
            }

            // Heavy swings throw a reach crescent (vertical bias tilts it for overhead/rising arcs).
            if (step.ReachMult >= 1.15f && Main.netMode != NetmodeID.MultiplayerClient)
            {
                float vBias = step.Motion switch
                {
                    ComboMotion.OverheadArc => 3f,
                    ComboMotion.GroundSlam => 3f,
                    ComboMotion.UnderhandArc => -3f,
                    //The pursuit finisher tears upward through the target, so its crescent rises too.
                    ComboMotion.RisingUppercutLeap => -3f,
                    _ => 0f,
                };
                float bladeReach = ComboReachBase * 0.7f * step.ReachMult;
                Vector2 bladeTip = PuppetWeaponTipPosition(bladeReach);

                // Crescents share 60% of their parent strike. Legacy variants truncate only after
                // the fraction is applied, so keep their fractional swing damage until then.
                float swordRawDamage = MeleeDamage * step.DamageMult;
                if (step.ExpertDamageOverride > 0)
                {
                    swordRawDamage = ExpertDamage.Projectile(step.ExpertDamageOverride);
                }

                int crescentRawDamage = (int)(swordRawDamage * CrescentDamageMult);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), bladeTip, Vector2.Zero,
                    ModContent.ProjectileType<GwynFireArc>(), crescentRawDamage, 2f, Main.myPlayer, NPC.direction, vBias);
            }
        }

        protected override void DoRangedAttack()
        {
            // No ranged weapon; the fire/lightning magic will be its own state-machine attacks.
        }

        // ── Spear of the First Sun (the marquee lightning attack) ────────────────
        // Mapped onto the base HomingVolley template. Gwyn launches into a distance-scaled forward
        // jump during the raised telegraph and releases at its end, near the apex. The two-stage
        // payload (contact explosion → delayed ground bolt → floor electricity) lives entirely in
        // the GwynLightningSpear → GwynLightningStrike → GwynFloorSpark projectile chain.
        protected override bool  CanHomingVolley             => true;
        protected override float HomingVolleyMinRange         => 200f;
        protected override float HomingVolleyMaxRange         => 1400f;   // works at nearly any range — it's a signature
        protected override int   HomingVolleyChance           => 8;
        protected override int   HomingVolleyCooldownAfterUse => 420;
        protected override int   HomingVolleyDodgebackTicks   => 1;       // state handoff only; the telegraph owns the jump
        protected override float HomingVolleyDodgebackSpeed   => 0f;
        protected override int   HomingVolleySwingTelegraphTicks => 32;
        protected override int   HomingVolleySwingTicks       => 8;
        protected override float HomingVolleyFireProgress     => 0f;      // release exactly as the telegraph ends
        protected override int   HomingVolleyRecoveryTicks    => 45;
        protected override bool  UseRaisedHomingVolleyHoldoutPose => true;

        const int SpearFollowupTelegraphTicks = 14;
        const float SpearMinimumStandoff = 340f;
        bool _spearJumpActive;
        int _spearThrowsThisJump;
        int _spearFollowupsRemaining;
        float _spearAirTargetSpeed;

        void TickSpearJumpChoreography()
        {
            if (Phase == AttackPhase.HomingVolleyDodgeback)
            {
                _spearJumpActive = false;
                _spearThrowsThisJump = 0;
                _spearFollowupsRemaining = 0;
                _spearAirTargetSpeed = 0f;
                return;
            }

            bool telegraphing = Phase == AttackPhase.HomingVolleySwingTelegraph;
            bool throwing = Phase == AttackPhase.HomingVolleySwing;
            if (!telegraphing && !throwing)
            {
                // The base state enters recovery at the end of the throw. Redirect immediately to
                // the shorter second telegraph so there is no recovery frame between releases.
                if (Phase == AttackPhase.HomingVolleyRecovery && _spearJumpActive
                    && _spearFollowupsRemaining > 0 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    _spearFollowupsRemaining--;
                    EnterPhase(AttackPhase.HomingVolleySwingTelegraph, SpearFollowupTelegraphTicks);
                    NPC.netUpdate = true;
                }
                else if (Phase == AttackPhase.HomingVolleyRecovery)
                {
                    _spearJumpActive = false;
                }
                return;
            }

            Player target = Main.player[NPC.target];
            if (target == null || !target.active || target.dead)
                return;

            if (!_spearJumpActive && Main.netMode != NetmodeID.MultiplayerClient)
            {
                float distance = Math.Abs(target.Center.X - NPC.Center.X);
                float distanceFactor = MathHelper.Clamp((distance - 240f) / 760f, 0f, 1f);
                float launchSpeedY = MathHelper.Lerp(8.8f, 10.4f, distanceFactor);
                float approachFactor = MathHelper.Clamp((distance - SpearMinimumStandoff) / 520f, 0f, 1f);
                int direction = target.Center.X < NPC.Center.X ? -1 : 1;

                _spearAirTargetSpeed = direction * MathHelper.Lerp(0f, 4.2f, approachFactor);
                NPC.noGravity = false;
                NPC.velocity = new Vector2(_spearAirTargetSpeed * 0.55f, -launchSpeedY);
                _spearJumpActive = true;
                NPC.netUpdate = true;
            }

            if (_spearJumpActive && NPC.velocity.Y != 0f)
            {
                float horizontalGap = Math.Abs(target.Center.X - NPC.Center.X);
                float desiredSpeed = horizontalGap > SpearMinimumStandoff ? _spearAirTargetSpeed : 0f;
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, desiredSpeed, 0.12f);
            }

            // Aim remains live through each telegraph and locks only when DoHomingVolleyFire runs.
            if (telegraphing)
            {
                int direction = target.Center.X < NPC.Center.X ? -1 : 1;
                NPC.direction = direction;
                NPC.spriteDirection = direction;
                EmitSpearTelegraphVFX(target);
            }
        }

        void EmitSpearTelegraphVFX(Player target)
        {
            if (Main.dedServ)
                return;

            Vector2 hand = PuppetHandPosition;
            Vector2 aim = (target.Center - hand).SafeNormalize(new Vector2(NPC.direction, 0f));
            Vector2 bladePos = hand + aim * 42f;
            if (Main.GameUpdateCount % 2UL == 0UL)
            {
                int type = Main.rand.NextBool() ? DustID.GoldFlame : DustID.Electric;
                Dust dust = Dust.NewDustPerfect(bladePos + Main.rand.NextVector2Circular(8f, 8f),
                    type, Vector2.Zero, 60, default, Main.rand.NextFloat(1.2f, 1.8f));
                dust.noGravity = true;
            }
            Lighting.AddLight(bladePos, 0.7f, 0.6f, 0.25f);
        }

        protected override bool DrawSpecialHeldWeapon(ref PlayerDrawSet drawInfo)
        {
            // Lord's Embrace is deliberately bare-handed. Returning true tells PuppetNPC that this
            // phase supplied its own held-weapon presentation, so the greatsword is not drawn over
            // the outstretched grabbing arm.
            if (IsDashGrabSequence)
                return true;

            bool bareHandGrasp = Phase == AttackPhase.TendrilTelegraph
                || Phase == AttackPhase.TendrilReach;
            if (bareHandGrasp)
                return true;

            bool spearPhase = Phase == AttackPhase.HomingVolleyDodgeback
                || Phase == AttackPhase.HomingVolleySwingTelegraph
                || Phase == AttackPhase.HomingVolleySwing;
            if (!spearPhase)
                return false;

            if (Phase == AttackPhase.HomingVolleySwing)
            {
                float release = HomingVolleySwingTicks > 0
                    ? 1f - PhaseTimer / (float)HomingVolleySwingTicks
                    : 1f;
                if (release >= HomingVolleyFireProgress)
                    return true;
            }

            Player target = Main.player[NPC.target];
            Vector2 hand = PuppetHandPosition;
            Vector2 aim = target != null && target.active && !target.dead
                ? (target.Center - hand).SafeNormalize(new Vector2(NPC.direction, 0f))
                : new Vector2(NPC.direction, 0f);

            Texture2D texture = ModContent.Request<Texture2D>(
                UsefulFunctions.RefactorableFilepath(typeof(GwynLightningSpear))).Value;
            int frameHeight = texture.Height / GwynLightningSpearFrames.FrameCount;
            int frameIndex = (int)(Main.GameUpdateCount / 5UL) % GwynLightningSpearFrames.FrameCount;
            Rectangle frame = new Rectangle(0, frameIndex * frameHeight, texture.Width, frameHeight);
            Vector2 origin = GwynLightningSpearFrames.GetVisualOrigin(frameIndex);
            //Rotation already points the authored spear toward either aim direction. Mirroring it
            //on right-facing holds reverses the spearhead, so the held version never needs a flip.
            SpriteEffects effects = SpriteEffects.None;

            drawInfo.DrawDataCache.Add(new DrawData(
                texture, hand - Main.screenPosition, frame, Color.White, aim.ToRotation(), origin,
                NPC.scale * 0.6f, effects, 0));
            return true;
        }

        public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            base.PostDraw(spriteBatch, screenPos, drawColor);

            // Riposte guard tell: the same silhouette aura as the unblockable dash, but purple, so "this blade is a
            // counter" reads differently from "this attack can't be blocked". Redrawn from the held-weapon snapshot
            // the puppet draw stores (hand, origin, rotation), the way Artorias does for his pierce.
            bool guardAuraVisible = RiposteGuardActive
                && !Main.dedServ
                && DebugHeldItemType > 0
                && DebugHeldItemType < TextureAssets.Item.Length;

            if (guardAuraVisible)
            {
                Texture2D guardWeapon = TextureAssets.Item[DebugHeldItemType].Value;
                SpriteEffects guardEffects = SpriteEffects.None;

                if (DebugDirection == -1)
                {
                    guardEffects = SpriteEffects.FlipHorizontally;
                }

                AttackTelegraphDraw.DrawUnblockableWeaponAura(
                    spriteBatch, guardWeapon, DebugHandPos - Main.screenPosition, null,
                    MathHelper.ToRadians(DebugDrawRotationDeg), DebugOrigin,
                    NPC.scale * MeleeWeaponDrawScale, guardEffects, RiposteAuraGlow, RiposteAuraCore);
            }

            if (!IsDashGrabSequence || LordEmbraceOrbActive || Main.dedServ)
                return;

            float scale;
            if (Phase == AttackPhase.PierceTelegraph)
            {
                float progress = 1f - PhaseTimer / (float)Math.Max(1, PierceTelegraphTicks);
                scale = MathHelper.Lerp(0.86f, 1.18f, MathHelper.SmoothStep(0f, 1f, progress));
            }
            else
            {
                scale = 1.22f;
            }

            Vector2 handPosition = PuppetHandPosition + new Vector2(NPC.direction * 4f, -2f);
            float rotation = NPC.direction > 0 ? 0f : MathHelper.Pi;
            GwynFlameGrasp.DrawHandAura(handPosition, rotation,
                scale * NPC.scale, 1f, drawUnblockableOutline: true);
            Lighting.AddLight(handPosition, 1.15f, 0.24f, 0.06f);
        }

        ///<summary>Lightning gathers on the raised blade through the windup — the telegraph read.</summary>
        protected override void DoHomingVolleySwingTick(int elapsed, int total)
        {
            if (Main.dedServ)
            {
                return;
            }
            if (total > 0 && elapsed > total * HomingVolleyFireProgress)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            Vector2 hand = PuppetHandPosition;
            Vector2 aim = target != null && target.active && !target.dead
                ? (target.Center - hand).SafeNormalize(new Vector2(NPC.direction, 0f))
                : new Vector2(NPC.direction, 0f);
            Vector2 bladePos = hand + aim * 42f;
            for (int i = 0; i < 2; i++)
            {
                int type = Main.rand.NextBool() ? DustID.GoldFlame : DustID.Electric;
                Dust d = Dust.NewDustPerfect(bladePos + Main.rand.NextVector2Circular(8f, 8f), type, Vector2.Zero, 60, default, Main.rand.NextFloat(1.2f, 1.8f));
                d.noGravity = true;
            }
            Lighting.AddLight(bladePos, 0.7f, 0.6f, 0.25f);
        }

        ///<summary>Hurl the lightning spear at the player's locked position.</summary>
        protected override void DoHomingVolleyFire()
        {
            SetAttackLabel("Spear of the First Sun", 120);
            SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.8f, Pitch = 0.1f }, NPC.Center); // lightning cast
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            Vector2 origin = PuppetHandPosition;
            Vector2 vel = (target.Center - origin).SafeNormalize(new Vector2(NPC.direction, 0f)) * 15f;
            Projectile.NewProjectile(NPC.GetSource_FromThis(), origin, vel,
                ModContent.ProjectileType<GwynLightningSpear>(), ExpertDamage.Projectile(ScaleAttackDamage(LightningSpearExpertDamage)), 4f, Main.myPlayer);

            _spearThrowsThisJump++;
            if (_spearThrowsThisJump == 1)
            {
                //Below half health, the signature cast is a guaranteed 3-4 throw sequence. Before
                //that breakpoint it retains the lighter 1-2 throw pattern.
                _spearFollowupsRemaining = HalfHealthMovesUnlocked
                    ? Main.rand.Next(2, 4)
                    : (Main.rand.NextBool(2) ? 1 : 0);
            }
            NPC.netUpdate = true;
        }

        // ── Cinder Nova (point-blank space-maker + greed punish) ─────────────────
        // Base Nova template: root, gather fire inward over the charge, then detonate the expanding
        // ring. Triggers at three HP thresholds (one-shot each) and, otherwise, occasionally when the
        // player is point-blank so hugging him during a slow moment is answered.
        protected override bool CanNova           => true;
        protected override int  NovaChargeTicks    => 60;   // shorter than Artorias' — a snappier boss beat
        protected override int  NovaBlastHoldTicks => 20;
        protected override int  NovaRecoveryTicks  => 45;

        static readonly float[] GwynNovaHealthThresholds = { 0.75f, 0.45f, 0.20f };
        // Health fractions, highest first; each fires one Cinder Nova the first time it is crossed.
        protected virtual float[] NovaHealthThresholds => GwynNovaHealthThresholds;
        int _novaThresholdsFired;
        int _novaPointBlankCd;

        protected override bool ShouldTriggerNova()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return false;
            }
            float frac = (float)NPC.life / NPC.lifeMax;
            float[] thresholds = NovaHealthThresholds;
            if (_novaThresholdsFired < thresholds.Length && frac <= thresholds[_novaThresholdsFired])
            {
                _novaThresholdsFired++;
                return true;
            }
            //Point-blank greed punish, on its own cooldown
            if (_novaPointBlankCd > 0) { _novaPointBlankCd--; return false; }
            if (NPC.Distance(Main.player[NPC.target].Center) < 140f && Main.rand.NextBool(240))
            {
                _novaPointBlankCd = ScaleCooldown(600);
                return true;
            }
            return false;
        }

        protected override void DoNovaChargeTick(int elapsed, int total)
        {
            if (elapsed == 0 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<GwynCinderNovaTelegraph>(), 0, 0f,
                    Main.myPlayer, NPC.whoAmI, total);
            }
            if (Main.dedServ)
            {
                return;
            }
            //Fire spiralling INWARD to his blade — the classic "get away" read
            float progress = total > 0 ? elapsed / (float)total : 1f;
            int count = 2 + (int)(progress * 4f);
            for (int i = 0; i < count; i++)
            {
                float ang = Main.rand.NextFloat(MathHelper.TwoPi);
                float radius = MathHelper.Lerp(170f, 20f, progress) + Main.rand.NextFloat(20f);
                Vector2 pos = NPC.Center + ang.ToRotationVector2() * radius;
                int type = Main.rand.NextBool() ? DustID.Torch : DustID.GoldFlame;
                Dust d = Dust.NewDustPerfect(pos, type, Vector2.Zero, 60, default, 1.3f);
                d.noGravity = true;
                d.velocity = (NPC.Center - pos) * 0.07f;
            }
            Lighting.AddLight(NPC.Center, progress * 1.2f, progress * 0.6f, progress * 0.2f);
        }

        protected override void DoNovaBlast()
        {
            SetAttackLabel("Cinder Nova", 90);
            SoundEngine.PlaySound(SoundID.Item14 with { Volume = 1f, Pitch = -0.3f }, NPC.Center);
            UsefulFunctions.ScreenShake(NPC.Center, 12f, 22);
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                ModContent.ProjectileType<GwynCinderNova>(), ExpertDamage.Projectile(ScaleAttackDamage(NovaExpertDamage)), 10f, Main.myPlayer, 840f);
        }


        // ── Sunlight Spears Volley (mid-range answer) ────────────────────────────
        // Base AbyssShard template: a short raise, then a sequence of "fire events". Each event drops
        // a couple of GwynSolarSpearNode orbs in an arc above the player — each orb telegraphs, then
        // fires a spear at the player. The staggered events + per-orb telegraph make a readable,
        // rolling rhythm of spears rather than a wall.
        protected override bool  CanAbyssShard              => true;
        protected override float AbyssShardMinRange         => 220f;
        protected override float AbyssShardMaxRange         => 1200f;
        protected override int   AbyssShardChance           => 8;
        protected override int   AbyssShardCooldownAfterUse => 360;
        protected override int   AbyssShardTelegraphTicks   => 25;

        const float SpearVolleyNodeSpacing = 110f;
        protected virtual int SpearVolleyEvents => 3;
        protected virtual int SpearVolleyNodesPerEvent => 2;

        protected override int NextAbyssShardDelay(int completedFireIndex)
            => completedFireIndex < SpearVolleyEvents - 1 ? 14 : -1;

        protected override void DoAbyssShardFire(int fireIndex)
        {
            SetAttackLabel("Sunlight Spears Volley", 80);
            SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.5f, Pitch = 0.2f }, NPC.Center);
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            //Orbs arced above the player, centred on the event and spread horizontally by event index
            int nodeCount = SpearVolleyNodesPerEvent;
            for (int i = 0; i < nodeCount; i++)
            {
                float nodeOffset = (i - (nodeCount - 1) * 0.5f) * SpearVolleyNodeSpacing;
                float spreadX = (fireIndex - 1) * 90f + nodeOffset;
                Vector2 pos = target.Center + new Vector2(spreadX, -220f - Main.rand.NextFloat(40f));
                Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, Vector2.Zero,
                    ModContent.ProjectileType<GwynSolarSpearNode>(), ExpertDamage.Projectile(ScaleAttackDamage(SunlightSpearExpertDamage)), 2f, Main.myPlayer, 20f);
            }
        }

        // ── Lord's Grasp (grab — the shield-turtle / spacing punish) ─────────────
        // Attack spec — Lord's Grasp / TendrilTelegraph / GwynFlameGrasp.
        // Tell: bare hand and gathering gold flame for 60t; true line of sight is required both to
        // select and release. Reach: 0-1,200px; launch speed scales 13->26px/t with distance, so a
        // maximum-range target is reached in 47 ticks. Solid tiles intercept the hand and send it
        // back empty. The 180t reach phase covers a max-range flight, 44t grasp, and full retraction.
        // Player effect: on-hit fire plus the existing 44t pull into 72px finisher range; tile impact
        // only retracts, never damages through the wall. Multiplayer: authoritative launch/collision.
        protected override bool CanTendrilGrab
        {
            get
            {
                if (!NPC.HasValidTarget)
                {
                    return false;
                }

                Player target = Main.player[NPC.target];
                return target.active && !target.dead && Collision.CanHitLine(
                    GraspHandPosition, 1, 1, target.Center, 1, 1);
            }
        }
        protected override float TendrilMinRange         => 0f;
        protected override float TendrilMaxRange         => 1200f;
        protected override int   TendrilChance            => 5;
        protected override int   TendrilCooldownAfterUse  => 480;
        protected override int   TendrilTelegraphTicks    => 60;
        protected override int   TendrilReachTicks        => 180;
        protected override int   TendrilSwingArcTicks     => 22;
        protected override int   TendrilSwingHoldTicks    => 6;
        protected override int   TendrilSwingTicks        => 20;
        protected override int   TendrilRecoveryTicks     => 38;

        internal Vector2 GraspHandPosition => PuppetHandPosition;

        protected override void DoTendrilTelegraphTick(int elapsed)
        {
            if (elapsed == 0)
            {
                SetAttackLabel("Lord's Grasp", TendrilTelegraphTicks + TendrilReachTicks
                    + TendrilSwingArcTicks + TendrilSwingHoldTicks + TendrilSwingTicks);
            }
            if (Main.dedServ)
            {
                return;
            }
            Vector2 handPos = GraspHandPosition;
            float progress = MathHelper.Clamp(elapsed / (float)Math.Max(1, TendrilTelegraphTicks - 1), 0f, 1f);
            float collapse = MathHelper.SmoothStep(0f, 1f, progress);
            float radius = MathHelper.Lerp(46f, 2f, collapse);
            int count = 2 + (int)(progress * 3f);
            for (int i = 0; i < count; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 position = handPos + angle.ToRotationVector2() * radius
                    + Main.rand.NextVector2Circular(2f, 2f);
                int type = Main.rand.NextBool(4) ? DustID.GoldCoin : DustID.GoldFlame;
                Dust d = Dust.NewDustPerfect(position, type, (handPos - position) * 0.12f,
                    45, new Color(255, 214, 92), Main.rand.NextFloat(0.85f, 1.25f));
                d.noGravity = true;
            }
            Lighting.AddLight(handPos, 0.8f, 0.4f, 0.1f);
        }

        protected override void DoTendrilLaunch()
        {
            SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.7f, Pitch = -0.3f }, NPC.Center);
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            Player target = Main.player[NPC.target];
            Vector2 origin = GraspHandPosition;
            if (!target.active || target.dead || !Collision.CanHitLine(origin, 1, 1, target.Center, 1, 1))
            {
                return;
            }

            const float graspMaxRange = 1200f;
            const float baseGraspSpeed = 13f;
            float distanceFactor = MathHelper.Clamp(Vector2.Distance(origin, target.Center) / graspMaxRange, 0f, 1f);
            float speed = MathHelper.Lerp(baseGraspSpeed, baseGraspSpeed * 2f, distanceFactor);
            Vector2 vel = UsefulFunctions.Aim(origin, target.Center, speed);
            int graspIndex = Projectile.NewProjectile(NPC.GetSource_FromThis(), origin, vel,
                ModContent.ProjectileType<GwynFlameGrasp>(), ExpertDamage.Projectile(ScaleAttackDamage(GraspExpertDamage)), 8f, Main.myPlayer, NPC.whoAmI);
            tsorcGlobalProjectile.SetDefenseTraits(
                graspIndex, AttackDefenseTraits.BypassesActiveShield);
        }

        protected override void DoTendrilSwing()
        {
            SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.7f, PitchVariance = 0.15f }, NPC.Center);
            TryMeleeHit(reach: 110f);
            SpawnGwynSwordArc(ComboMotion.UnderhandArc, TendrilSwingTicks, forceReverse: true);
        }

        ///<summary>KEPT (1000px): the First Flame shields him from cowards — full defense lock beyond
        ///the blue ring, the old fightable value inside it.</summary>
        void TickDefenseRing()
        {
            UsefulFunctions.DustRing(NPC.Center, (int)DefenseRingRadius, DustID.BlueTorch, 20, 1f);

            if (protectedHoldTimer > 0)
            {
                protectedHoldTimer--;
            }
            if (Vector2.Distance(NPC.Center, Main.player[NPC.target].Center) > DefenseRingRadius)
            {
                NPC.defense = 9999;
                if (protectedHoldTimer <= 0)
                {
                    UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Gwyn.Protected"), 175, 75, 255);
                    protectedHoldTimer = 200;
                }
            }
            else if (protectedHoldTimer <= 0) // preserve the 9999 penalty until the hold expires
            {
                //Unbroken Advance: the march itself is armored — 999 defense until the 3s ends
                NPC.defense = _advanceTimer > 0 ? 999 : FightableDefense;
            }
        }

        ///<summary>KEPT (2000px): the spawn-anchored outer flame wall. Flight is torn down anywhere
        ///inside it; fleeing beyond it brings the Coward's Affliction after a 90-tick grace. Unbroken
        ///Advance temporarily compresses the radius, but never moves the safe-zone centre.</summary>
        void TickCowardRing()
        {
            Player player = Main.player[NPC.target];
            float ringRadius = CurrentCowardRingRadius;
            float playerDistance = Vector2.Distance(player.Center, ArenaCenter);

            if (playerDistance < ringRadius)
            {
                player.AddBuff(ModContent.BuffType<TornWings>(), 60, false);
            }

            UsefulFunctions.DustRing(ArenaCenter, (int)ringRadius, DustID.RedsWingsRun, 1, 1f);
            UsefulFunctions.DustRing(ArenaCenter, (int)ringRadius, DustID.Torch, 10, 1f);
            UsefulFunctions.DustRing(ArenaCenter, (int)ringRadius, DustID.RedTorch, 5, 2f);
            UsefulFunctions.DustRing(ArenaCenter, (int)ringRadius, DustID.Firefly, 100, -3f);

            if (playerDistance > ringRadius)
            {
                cowardGraceTimer--;
                if (cowardGraceTimer <= 0)
                {
                    player.AddBuff(ModContent.BuffType<CowardsAffliction>(), 1 * 30, false);
                    if (!announcedCoward)
                    {
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Gwyn.Coward"), 235, 199, 23); //deep yellow
                        announcedCoward = true;
                    }
                }
            }
            else
            {
                cowardGraceTimer = 90;
                announcedCoward = false;
            }

            if (_cowardRingCompressionTimer > 0)
            {
                _cowardRingCompressionTimer--;
            }
        }

        ///<summary>Leave the arena and it starts raining. A steady, even drip of death orbs across a
        ///1000px band — ranged builds don't get a free fight, but every individual orb is dodgeable.
        ///
        ///This replaced three overlapping random-chance tiers that each dumped a burst of 3, 6 or 8
        ///orbs at once (1-in-400, 1-in-180 and 1-in-120 per tick). Rolling a burst gave the hazard a
        ///lumpy rhythm — long empty stretches, then an undodgeable wall arriving in a single frame —
        ///and because the tiers overlapped, two could fire on the same tick for 14 orbs at once. A
        ///fixed interval produces the same average pressure with none of the spikes.</summary>
        void TickRainOfDeath()
        {
            Player player = Main.player[NPC.target];
            if (player.dead || !player.active)
            {
                return;
            }

            if (Vector2.Distance(player.Center, ArenaCenter) <= RainOfDeathStartRange)
            {
                //Reset rather than freeze, so re-crossing the boundary always gets a full interval
                //of grace instead of an orb the instant a player clips the edge.
                _rainTimer = 0;
                _rainAnnounced = false;
                return;
            }

            if (!_rainAnnounced)
            {
                _rainAnnounced = true;
                string key = _wrathActive ? "NPCs.Gwyn.TidalWave" : "NPCs.Gwyn.RainsDeath";
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue(key), 175, 75, 255);
            }

            int interval = _wrathActive ? RainIntervalTicksWrath : RainIntervalTicks;
            if (++_rainTimer < interval)
            {
                return;
            }

            _rainTimer = 0;
            SpawnDeathRainOrb(player);
        }

        ///<summary>One orb, at a random point across the full band. The old helper took an offset
        ///plus a range and every caller but the first passed a negative offset equal to the range
        ///(-600/600, -800/800), which put the entire spread on the player's LEFT — the rain only
        ///ever fell to one side and running right was strictly safer. The band here is symmetric by
        ///construction.</summary>
        void SpawnDeathRainOrb(Player player)
        {
            Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.Vortex, NPC.velocity.X, NPC.velocity.Y);

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                float spawnX = RainBandCenterX + Main.rand.NextFloat(-RainHalfWidth, RainHalfWidth);
                float spawnY = player.position.Y + RainSpawnHeight;
                //Slight horizontal drift so the column is not a perfectly vertical line of pixels.
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-2.2f, 2.2f), 0.5f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(spawnX, spawnY), velocity,
                    ModContent.ProjectileType<EnemySpellSuddenDeathBall>(),
                    RainOfDeathDamage, 1f, Main.myPlayer);
            }

            Lighting.AddLight(NPC.Center, Color.White.ToVector3());
            SoundEngine.PlaySound(SoundID.Zombie53 with { Volume = 0.3f, Pitch = 0.1f }, NPC.Center);
        }

        ///<summary>KEPT (700px): standing in the Lord's presence — no wings, no grapple.</summary>
        void TickProximityDebuffs()
        {
            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player player = Main.player[i];
                if (!player.active || player.dead)
                {
                    continue;
                }
                if (NPC.Distance(player.Center) < ProximityDebuffRange)
                {
                    player.AddBuff(ModContent.BuffType<TornWings>(), 1 * 60, false);
                    player.AddBuff(ModContent.BuffType<GrappleMalfunction>(), 1 * 60, false);
                }
            }
        }

        //Phase 2: the 12-attack state machine, boss bag + SwordOfGwyn drop, BossChecklist entry,
        //and the spawn gating land once the attack proposal is approved.

#region Gore
        public override void OnKill()
        {
            Vector2 vector8 = new Vector2(NPC.position.X + (NPC.width * 0.5f), NPC.position.Y + (NPC.height / 2));

            if (!Main.dedServ)
            {
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Gwyn Gore 1").Type, 1.5f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Gwyn Gore 2").Type, 1.5f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Gwyn Gore 3").Type, 1.5f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Gwyn Gore 2").Type, 1.5f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Gwyn Gore 3").Type, 1.5f);
                Projectile.NewProjectileDirect(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero, ModContent.ProjectileType<BossDeath>(), 0, 0, Main.myPlayer, 3, UsefulFunctions.ColorToFloat(Color.Orange));

            }
            OnFinalDeath();
        }
        #endregion
    }
}
