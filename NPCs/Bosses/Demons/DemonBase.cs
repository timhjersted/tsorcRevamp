using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Demons
{
    // Shared AI for the demon family — three walking casters using the approved articulated v3 body:
    //   Oolacile Demon (Bosses/OolacileDemon, early PHM boss) · Defiled Demon (Bosses/DefiledDemon, late PHM boss)
    //   · Ancient Demon of the Abyss (Demons/AncientDemon, SHM boss).
    // A tier supplies stats, its DemonTier (palette + on-hit debuff, Content/Projectiles/Enemy/DemonFamily), its signature
    // card(s) and loot; everything else lives here.
    //
    // Neutral: FighterAI walks straight at the player; only live weapon geometry and spells deal damage.
    // Every NeutralPause the server deals a card from an AttackBag:
    //   Demon Breath  walking mouth-ember tell (staggerable for 2/3, then a commit flash), with normal gravity throughout.
    //                 T1/T3 sweep across the player (T3 phase 2: a second, reversed sweep). T2 starts on the player and turns
    //                 slowly after them, twice in phase 2. The facing is locked while it burns.
    //   Cinder Lob    horn gather (T3: mouth), one pulse per shell → 3/5/7 fireballs solved to land on and past the player.
    //   Demon Leap    a tracked ballistic leap (on a cooldown, and as a gap-closer past LeapBagMaxRange): T1 lands an overhead
    //                 axe cut, T2 falls spear first, T3 brings down its hammer, then (phase 2) its chained mace.
    //   Weapon moves  Pick the move first, run into its range (RunIn), then swing; see MeleeBand.
    //   Chain         T3 phase 2: the mace is wheeled round 2.5-3.5 times, faster and wider, before every throw. Between attacks it
    //                 hangs from the hand and drags along the floor behind it (DemonChain, presentation only).
    //   Throws        T1 phase 2: Axe Cast → near-hand grab rush → quick pickup/rethrow → leap to the axe → rising cut. T2 phase 1: Spear Cast → run in and breathe → fetch it.
    //   + the tier's signature card(s).
    // Outside the bag: Punisher (one heavy shot when the player is past 40 tiles or 90t out of sight), Lost-Sight Blink (2s without sight,
    // 1s warning, checked every neutral tick), and the one-time phase-2 Roar at 50% life (it refills the bag).
    // The rig follows the spell clocks and owns the axe, spear, hammer and connected chain-head paths.
    // Death (Dying): drops its weapon, staggers at the player clutching its chest, falls, burns away; then the ordinary kill.
    // Poise: only the breath tell can be broken (AttackTelegraphing); other tells and actives are hyper-armored
    // (AttackCommitted); every recovery has no armor — those are the punish windows.
    // MP: the server deals cards and locks every aim (sweep angle/side, leap velocity, landing tick); those + state/timers
    // are synced in SendExtraAI and every machine runs the same timeline. Projectiles spawn on the server; dust/sound on clients.
    abstract class DemonBase : ModNPC, IStaggerable, IDebugAttackLabel, IHitReactor, ISwordArcSource
    {
        protected enum DemonAttack : byte
        {
            None,
            Breath,
            CinderLob,
            Punisher,
            Leap,
            Roar,
            SpiritRing,   // T1 signature
            FireFountain, // T2 signature
            DoomOrb,      // T3 signature
            DeathsGrasp,  // T3 phase-2 signature
            SpearImpale,  // T2 phase-2 grab
            AxeAdvance,
            AxeRise,
            AxeCombo,
            AxeJumpSlam,
            SpearThrust,
            SpearSweep,
            RuinBreaker,
            BasaltPursuit,
            HammerShatter,
            ObsidianChainfall,
            ObsidianChainrise,
            LowCageLash,
            AxePursuit,
            SpearLance,
            HammerReentry,
            ChainCross,
            RunIn,        // sprint into range, then start pendingAttack
            AxeGrab,      // T1 phase 2: chase and near-hand grab after its first axe throw
            AxeCast,      // T1 phase 2: throw the axe at the player's feet
            AxeReclaim,   // leap to it, tear it out of the ground, rising cut
            SpearRise,    // T2: thrust that arcs up into a jumping player
            TripleStab,   // T2: overhead stabs into the ground, up to three, re-aimed each time
            SpearCast,    // T2: throw the spear, then run in and breathe (P2 recalls it back through the air)
            FetchWeapon,  // walk back to a planted weapon and take it
            SpearCross,   // T2: RitualSweep chained straight into re-faced overhead cleave + 20-stack Blight burst
            SpearDrag,    // T2: scraping-spear sprint leaving 60t black-and-gold Blight clouds, ending in rip-up uppercut
            SpearBarrage, // T2: 3-4 aimed thrusts 90t apart, white flash 30t before each, no roar, piercing wave finisher
            VaultPlunge,  // T2: pole-vault high into air, aim spear straight down, missile dive + cursed shockwaves
            SpearRecall,  // T2 phase 2: yank planted spear horizontally back to grip and chain into SpearSweep
            SpearConsecrate, // T2 phase 2: plant spear into floor, summon 5 staggered Curse flame pillars
            DesperationEnrage, // T2 <28% HP: one-time savage enrage straight into SpearImpale or SpearDrag
            Dying,        // 1 life, untouchable and harmless until the death scene has played
        }

        enum DemonGrabStage : byte
        {
            None,
            Tell,
            Lunge,
            Hold,
            Recovery,
            Chase,
        }

        enum AxeThrowSequence : byte
        {
            None,
            Grab,
            Retrieve,
            Rethrow,
        }

        // First throw -> unarmed chase/grab -> pickup -> one repeat throw, then the ordinary reclaim.
        const int AxeGrabChaseMinimumTicks = 18;
        const int AxeGrabChaseMaximumTicks = 120;
        const int AxeGrabTellTicks = 30;
        const int AxeGrabDashTicks = 18;
        const int AxeGrabHoldTicks = 120;
        const int AxeGrabDamageTick = 60;
        const int AxeGrabDamage = 100;
        const float AxeGrabRunSpeed = 7.2f;
        AxeThrowSequence axeThrowSequence;
        int axeRepeatTarget = -1;

        const int GrabTellTicks = 54;
        const int AncientGrabLungeTicks = 30;
        const int SpearGrabLungeTicks = 26;
        const int GrabRecoveryTicks = 60;
        const int GrabCooldownTicks = 480;
        const int DefiledGrabCooldownTicks = 210;
        const int DefiledPhaseThreeGrabCooldownTicks = 135;
        const int AncientGrabDamage = 150; // Real Expert damage before defense, each of two bites.
        const int DefiledGrabDamage = 125; // Initial skewer and pull-out; no additional slam hit.
        DemonGrabStage grabStage;
        int grabStageTick;
        int grabVictim = -1;
        int grabSequence;
        int grabFacing = -1;
        int grabCooldown;
        int grabBlockedTicks;
        bool grabReleased;
        Vector2 grabLaunchVelocity;
        Vector2 grabThrowVelocity;
        Vector2 grabPreviousContact;
        Rectangle grabContactSweep;
        bool grabRequested; // Victim-client handshake, never an authority decision.
        bool grabReleaseSeen;

        // Per-tier tables, indexed by (int)Tier = { Oolacile, Defiled, Ancient }. Ticks unless noted.
        // Walk time between attacks (+0..NeutralPauseRandom). Oolacile's legacy AI fired a volley every ~3s while walking,
        // so its gap stays short enough that the next tell starts ~1.2-1.8s after a recovery (~0.8-1.5s after the roar).
        static readonly int[] NeutralPauseTicks = { 70, 120, 80 };
        static readonly int[] NeutralPausePhaseTwoTicks = { 50, 120, 60 };
        const int NeutralPauseRandom = 40;

        // Defiled Demon chains 2-3 attacks (3-4 in Phase 3) with short recovery pauses before a NeutralPause breather.
        const int DefiledBurstPauseTicks = 28;
        const int DefiledBurstPausePhaseTwoTicks = 20;
        const int DefiledBurstPauseDesperationTicks = 12;
        const int DefiledPhaseThreeNeutralPauseTicks = 32;
        const int DefiledBurstPauseRandom = 16;
        const int DefiledBurstWeaponCooldownTicks = 24;
        const int DefiledPhaseThreeWeaponCooldownTicks = 16;
        const int DefiledPhaseTwoLobNextPauseTicks = 16;

        // New Defiled Demon attack timings.
        const int SpearCrossTransitionTick = 72;
        const int SpearDragTellTicks = 38;
        const int SpearDragMinSprintTicks = 16;
        const int SpearDragMaxSprintTicks = 65;
        const float SpearDragSprintSpeed = 9.8f;
        const float SpearDragDesperationSpeed = 12.2f;
        const int SpearBarrageCycleTicks = 90;        // full cycle: tell (38) + live (15) + brief easing recovery (37)
        const int SpearBarrageWhiteFlashTick = 8;     // 30 ticks before RitualThrust.FirstLive (38)
        const int VaultTellTicks = 28;
        const int VaultHangTicks = 22;
        const float VaultLaunchSpeedY = -12.6f;
        const float VaultDiveSpeed = 19f;
        const int SpearRecallTellTicks = 26;
        const int SpearConsecrateHoldTick = 50;       // harmless planted pose in RitualStab (lastLive=48, plantEnd=60)
        const int SpearConsecrateHoldEndTick = 64;
        const int SpearConsecratePillarCount = 11;
        const float SpearConsecrateArenaHalfSpan = 780f; // ~100 tiles total spread across the arena
        const int DesperationEnrageTicks = 36;
        const float DesperationHealthFraction = 0.30f;

        static readonly int[] BreathTellTicks = { 70, 60, 50 };
        static readonly int[] BreathSweepTicks = { 45, 120, 75 };            // T2: how long the first stream burns
        static readonly float[] BreathDegreesPerTick = { 1.2f, 1.4f, 1.8f }; // T2: fastest turn rate after the player

        // Aim limits in degrees below level, in front of the body. The mouth is 88px ahead and 152px up, so anything steeper points
        // back under the chin and used to spin the whole demon round mid-breath.
        const float BreathHighestAim = -50f;
        const float BreathLowestAim = 78f;

        // T2, phase 2: after the first stream it re-aims for BreathReaimTicks (mouth still lit, free to turn) and burns again.
        const int BreathReaimTicks = 24;
        const int BreathSecondTicks = 80;
        static readonly int[] BreathRecoveryTicks = { 45, 40, 35 };
        const int BreathShotInterval = 3;
        const float BreathMaxRange = 420f;   // DemonBreath reach is 9 px/t x 50t = 450px

        static readonly int[] LobCounts = { 3, 5, 7 };
        const int LobTellTicks = 35;
        const int LobInterval = 8;
        const int LobRecoveryTicks = 30;
        const int DefiledPhaseTwoLobInterval = 5;
        const int DefiledPhaseTwoLobRecoveryTicks = 14;
        const float LobMinRange = 120f;
        const float LobMaxRange = 640f;
        // px along the demon→player line; positive = past the player. Shell i uses offset i.
        static readonly float[] LobLandingOffsets = { 0f, 60f, 110f, -40f, 160f, 20f, 200f };
        static readonly float[] DefiledPhaseTwoLobOffsets = { 0f, 70f, -40f, 130f, 35f, 180f, -60f, 100f, 20f, 150f };

        const int PunisherTellTicks = 40;
        const int PunisherRecoveryTicks = 30;
        const float PunisherMinRange = 640f;  // 40 tiles
        const int PunisherNoSightTicks = 90;  // 1.5s unseen; fires before the 2s blink

        const int LeapCooldownTicks = 480;
        const int DefiledLeapCooldownTicks = 220;
        const int DefiledLeapCooldownPhaseTwoTicks = 150;
        const int DefiledLeapCooldownPhaseThreeTicks = 90;
        const float WeaponLeapMinRange = 140f;
        const float LeapBagMaxRange = 400f;   // 25 tiles; past this the leap is a gap-closer
        const float DefiledLeapBagMaxRange = 540f;
        const float LeapGapCloserMaxRange = 640f;
        const float DefiledPhaseThreeLeapGapMaxRange = 780f;
        const float NpcGravity = 0.3f;            // vanilla NPC gravity, added after AI() each tick

        // Aggressive blink: 2s without sight → 1s warning (FighterAI's teleport mist) → appears near the player.
        const int BlinkNoSightTicks = 120;
        const int BlinkTellTicks = 60;
        const int BlinkRangeTiles = 25;

        const int RoarTicks = 60;
        const int FloorScanTiles = 25;

        // Weapon times/poses come from the approved native clips, not PuppetNPC's player-armor swing clock.
        static readonly int[] WeaponGroundCooldownTicks = { 110, 110, 110 };
        const int WeaponJumpCooldownTicks = 360;
        const int WeaponFlightBailTicks = 180;
        const float WeaponTargetHeightTolerance = 32f; // Axe Pursuit: flat ground only
        const float MeleeFloorStep = 56f;              // everything else: the player's FLOOR may be this far off its own
        const float TellStepSpeed = 1.9f;              // px/t it may shuffle in or out during a tell to fit the swing to the gap
        const float BackstepMaxSpeed = 8f;             // too close for the swing: it skids back up to ~57px first (decays 0.86/t)
        const float ReentryBackstepMaxSpeed = 14f;     // Hammer Re-entry is all backstep: up to ~100px on top of its own spring, from nose to nose
        const float TurnMargin = 30f;                  // the player must be this far past its centre before a tell turns round

        // Run-in on FighterAI, so steps, slopes and doors work, until the pending move is in range. px/t, per tier.
        static readonly float[] RunSpeeds = { 4.5f, 5.6f, 5.4f };
        static readonly float[] RunSpeedsPhaseTwo = { 5.2f, 6.8f, 6.2f };
        const float DefiledPhaseThreeRunSpeed = 8.8f;
        const float PursuitStartGap = 15f * 16f;
        const float PursuitStopGap = 10f * 16f;
        const float RunInMaxGap = 900f;
        const float DefiledRunInMaxGap = 1600f;       // 100 tiles: Defiled sprints across wide arenas rather than giving up
        const int RunInMaxTicks = 150;
        const int DefiledPhaseThreeRunInMaxTicks = 210;
        const int RunInBlindTicks = 30;
        const float RunStrideDistance = 160f; // px per 64-tick run cycle; AuthorCombatPolish.RUN_STRIDE

        // Tracked leaps, after Owl Father's High Leaping Slam: steer a little while rising, aim once more at the top, then fall
        // fast on a locked line. Lead is how many ticks of the player's own movement the aim runs ahead.
        const float LeapLeadTicks = 10f;
        const float LeapApexLead = 0.75f; // fraction of the remaining fall
        const float LeapMaxLead = 140f;
        const float LeapAscentSteering = 0.10f;
        const int LeapStrikeLeadTicks = 10; // a downswing starts this long before touchdown
        const float MaceLeapMaxBackstep = 400f; // T3's chained leap lands its mace 330px out, so up close it springs back off the player

        // Chain Cross goes on to its second cut only with the player this far in front (measured from where the first one ended).
        const float ChainCrossNear = 70f;
        const float ChainCrossFar = 700f;

        // Thrown weapon. Defiled's hurled spear travels faster on a flatter arc and reaches up to 100 tiles (1600px).
        const float ThrowSpeed = 13f;
        const int ThrowMinTicks = 20;
        const int ThrowMaxTicks = 42;
        const float SpearThrowSpeed = 24f;
        const int SpearThrowMinTicks = 14;
        const int SpearThrowMaxTicks = 64;
        const float ThrowMinGap = 250f;
        const float ThrowMaxGap = 620f;
        const float DefiledThrowMaxGap = 1600f;
        const int ReclaimReadTicks = 12;    // the planted axe is left standing this long before the crouch
        const int ReclaimCrouchTicks = 16;
        const int FetchMaxTicks = 220;
        const int SpearRiseCooldownTicks = 240;
        const int StabCount = 3;
        const float SpearThrustMinAimDegrees = -22f;
        const float SpearThrustMaxAimDegrees = 75f;
        const float SpearThrustAirReach = 335f;

        // Death scene. Ticks; the poses are the DeathStagger, DeathWalk and DeathFall clips.
        const int DeathStaggerTicks = 44;
        const int DeathAirHoldTick = 12;        // killed in the air: it hangs on this pose until it lands
        const int DeathWalkMinTicks = 70;
        const int DeathWalkMaxTicks = 170;
        const int DeathReachedTicks = 24;       // walks at least this long when the player is already at arm's length
        const float DeathWalkSpeed = 1.25f;
        const float DeathStopGap = 78f;         // its reaching hand is about there
        const float DeathStrideDistance = 58f;  // px per 64-tick cycle; AuthorCombatPolish.DEATH_STRIDE
        const int DeathKneesTick = 24;
        const int DeathLieTick = 96;
        const int DeathDissolveTick = 122;
        const int DeathDissolveTicks = 56;

        // Dirt plume off a heavy ground hit: its top climbs to plumeHeight over PlumeTicks, then the clods rain back.
        const int PlumeTicks = 14;

        DemonBodyRig weaponRig;
        int weaponPoseTick;
        int weaponFacing = -1;
        Vector2 weaponLaunchVelocity;
        bool weaponLaunched;
        bool weaponLanded;
        bool weaponStrikeStarted;
        int weaponPreviousTick;
        Vector2 weaponPreviousFeet;
        bool weaponSweepReady;
        bool weaponLandingCuePlayed;
        // Recovery links keep their full tells. A chain spends at most 2 moves, or 3 strictly below half life.
        const int MeleeChainMinimumTailTicks = 18;
        const float MeleeChainFootworkAllowance = 48f;
        static readonly DemonAttack[] SpearFollowups = { DemonAttack.SpearCross, DemonAttack.SpearSweep, DemonAttack.SpearThrust, DemonAttack.SpearLance };
        static readonly DemonAttack[] HammerFollowups = { DemonAttack.RuinBreaker, DemonAttack.HammerReentry, DemonAttack.BasaltPursuit };
        static readonly DemonAttack[] ChainFollowups = { DemonAttack.ObsidianChainrise, DemonAttack.LowCageLash, DemonAttack.ObsidianChainfall, DemonAttack.ChainCross };
        int meleeChainMoves;
        int weaponGroundCooldown;
        int weaponJumpCooldown;
        int spearRiseCooldown;                 // server only
        DemonAttack pendingAttack;             // what RunIn is running towards
        bool weaponAway;                       // thrown: no melee until it is back in the hand
        bool weaponPickup;                     // FetchWeapon has arrived and is playing the pick-up clip
        float weaponSlide;                     // px/t of run-up momentum still carrying it into a tell
        float weaponFootwork;                  // px/t of tell shuffle this tick; derived, not synced
        float weaponLegBlend;                  // how far the walk cycle shows through a tell's legs; derived
        int deathFallTick;                     // AttackTimer when it fell; 0 = still on its feet

        // Local presentation on each client, never synced.
        DemonChain chain;                      // T3 phase 2
        int chainFacing;
        DemonDroppedWeapon droppedWeapon;
        bool deathBegun;
        int deathAirTicks;
        int deathBlockedTicks;
        Vector2 plumePoint;
        float plumeHeight;
        float plumeHalfWidth;
        int plumeTick = PlumeTicks;

        int leapTakeoffTick;
        int leapAirTicks;                      // predicted airtime, used to stretch the authored rise over the real flight
        bool leapRetargeted;
        int stabsDone;
        int sweepFacing = -1;                  // facing locked while a breath burns
        const int AxePursuitCooldownTicks = 300;
        const int PursuitFlightTicks = 52;
        int axePursuitCooldown;
        float weaponApproachDistance;
        bool weaponFollowupCancelled;
        bool weaponFollowupDecided;
        float spearThrustAimDegrees;           // synced: elevation angle for aimed SpearThrust / SpearLance / SpearBarrage / VaultPlunge
        bool desperationTriggered;             // synced: permanent once triggered below 28% HP
        byte specialStage;                     // synced: stage counter for SpearCross, SpearDrag, VaultPlunge
        int specialStageTick;                  // synced: ticks spent in current specialStage
        byte barrageThrustsDone;               // synced: completed thrusts in SpearBarrage
        Vector2 vaultDiveVelocity;             // synced: locked missile dive velocity for VaultPlunge
#if DEBUG
        DemonAttack debugQueuedAttack;
#endif

        // Native stride is 64 ticks at the approved 1.1 px/t walk. Actual horizontal travel advances its phase.
        const float BodyStrideDistance = 70.4f;
        const float BodyHeadAimLimitDegrees = 8f;
        DemonBodyRig bodyRig;
        float bodyStrideTick;
        float bodyMovementBlend;
        bool bodyAirborne;
        int bodyAirTicks;
        float bodyLaunchVelocityY;
        int bodyLandingTicks = 16;
        int bodyTurnTicks = 18;
        int bodyLastFacing = -1;
        Vector2 bodyPreviousPosition;
        bool bodyMotionInitialized;

        // Clip changes dissolve over PoseFadeTicks (the death scene's: DeathFadeTicks) instead of snapping. Local presentation, identical on every machine.
        const int PoseFadeTicks = 7;
        const int DeathFadeTicks = 14;
        int poseFadeTicks;
        string resolvedAction = "idle";
        string resolvedMovement = "walk_armed";
        string shownAction = "idle";
        string shownMovement = "walk_armed";

        protected DemonAttack State = DemonAttack.None;
        protected int AttackTimer;
        protected int AttackCooldown = 90;
        protected bool phaseTwo;
        bool pursuitRunning;
        float sweepCenterAngle;
        int sweepSide = 1;

        // Local only, derived from the synced timeline each tick (no sync needed).
        protected float bodyFlash; // 0..1 additive tint re-draw, set by tells each tick
        protected Color bodyFlashTint; // reset to the tier tint each tick; a tell may recolour it
        bool statsInitialized;

        // Server-only selection state (never synced; clients follow State).
        AttackBag<DemonAttack> attackBag;
        bool bagIsPhaseTwo;
        int leapCooldown = LeapCooldownTicks / 2;
        int noSightTicks;
        bool punishedLast;        // the last far-away choice was a punisher, so the next one closes in
        bool punisherFiredUnseen; // the 90t lost-sight shot already went this unseen stretch; cleared on regaining sight
        int hitReactLockout;
        int defiledBurstCount;    // server only: moves spent since the last long neutral breather
        int defiledBurstLimit = 2;

        protected NPCDespawnHandler despawnHandler;

        // Raw spawn damage per projectile family; a tier sets these in InitializeStats (world-flag dependent).
        // Real Expert damage per hit, before defense; every spawn passes it through ExpertDamage.Projectile.
        protected int breathDamage;
        protected int lobDamage;
        protected int punisherDamage;
        protected int thrownWeaponDamage;

        protected abstract DemonTier Tier { get; }

        /// <summary>World-flag stats (NPC.downedBoss1 etc.) — unreliable in SetDefaults, so this runs on the first AI tick.</summary>
        protected abstract void InitializeStats();

        /// <summary>Add the tier's signature card(s) to a bag refill. phaseTwo = below 50% life (after the Roar).</summary>
        protected abstract void AddSignatureCards(List<DemonAttack> cards, bool isPhaseTwo);

        /// <summary>Server-only gate for a signature card. A closed card waits in the bag.</summary>
        protected abstract bool IsSignatureOpen(DemonAttack attack, float distance, bool lineOfSight);

        /// <summary>Run one tick of a signature attack. Must set the poise flags and call EndAttack when done.</summary>
        protected abstract void TickSignature(Player target);

        protected virtual float WalkSpeed => 1f;

        protected int TierIndex => (int)Tier;

        // Phase 3 (<30% HP) for Defiled Demon: relentless gap-closing, faster movement, and shorter pauses.
        protected bool InDefiledPhaseThree => Tier == DemonTier.Defiled
            && (desperationTriggered || (NPC.lifeMax > 0 && NPC.life <= NPC.lifeMax * DesperationHealthFraction));

        protected tsorcRevampGlobalNPC Poise => NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();

        protected Vector2 Mouth => GetBodySocket("mouth");

        protected Vector2 Horns => GetBodySocket("horns");

        protected Vector2 CastHand => GetBodySocket("castHand");

        // Leaps that come down on the weapon; the clip owns the pose and the landing.
        bool WeaponLeap => State is DemonAttack.AxeJumpSlam or DemonAttack.BasaltPursuit or DemonAttack.Leap;

        bool Leaping => (WeaponLeap || State == DemonAttack.AxeReclaim) && weaponLaunched && !weaponLanded
            || (State == DemonAttack.VaultPlunge && specialStage is 1 or 2 or 3);

        // A weapon clip owns the whole body (pose, hits, turning). The two retrieval states only do once their clip is playing.
        bool WeaponAttacking => WeaponLeap || State is DemonAttack.AxeAdvance or DemonAttack.AxeRise
            or DemonAttack.AxeCombo or DemonAttack.SpearThrust or DemonAttack.SpearSweep
            or DemonAttack.SpearCross or DemonAttack.SpearBarrage or DemonAttack.SpearConsecrate
            or DemonAttack.RuinBreaker or DemonAttack.HammerShatter
            or DemonAttack.ObsidianChainfall or DemonAttack.ObsidianChainrise or DemonAttack.LowCageLash
            or DemonAttack.AxePursuit or DemonAttack.SpearLance or DemonAttack.HammerReentry or DemonAttack.ChainCross
            or DemonAttack.AxeCast or DemonAttack.SpearCast or DemonAttack.SpearRise or DemonAttack.TripleStab
            || (State == DemonAttack.SpearDrag && specialStage == 2)
            || (State == DemonAttack.AxeReclaim && !weaponAway) || (State == DemonAttack.FetchWeapon && weaponPickup);

        bool AimedSpearThrust => Tier == DemonTier.Defiled && State is DemonAttack.SpearThrust or DemonAttack.SpearLance or DemonAttack.SpearBarrage;

        bool AncientSecondBreath => State == DemonAttack.Breath && Tier == DemonTier.Ancient && phaseTwo
            && AttackTimer > BreathTellTicks[TierIndex] + BreathSweepTicks[TierIndex] && AttackTimer <= BreathEndTick;

        bool Running => (State == DemonAttack.None && pursuitRunning)
            || State == DemonAttack.RunIn || (State == DemonAttack.FetchWeapon && !weaponPickup)
            || (State == DemonAttack.SpearDrag && specialStage == 1)
            || (AncientSecondBreath && Math.Abs(NPC.velocity.X) > 2f) || (GrabActive && grabStage is DemonGrabStage.Chase or DemonGrabStage.Lunge);

        // Read by the thrown weapon, which dissolves once its owner no longer counts it as thrown.
        internal bool WeaponAway => weaponAway;

        internal bool IsDying => State == DemonAttack.Dying;
        internal int HeadHurtboxIndex = -1;

        internal Rectangle HeadHurtbox
        {
            get
            {
                ResolveBodyPose();
                Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
                return bodyRig.GetPartBounds("Head", feet, NPC.spriteDirection, NPC.scale, NPC.rotation);
            }
        }

        void EnsureHeadHurtbox()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !NPC.active || IsDying)
            {
                return;
            }

            int type = ModContent.NPCType<DemonHeadHurtbox>();
            if (HeadHurtboxIndex >= 0 && HeadHurtboxIndex < Main.maxNPCs)
            {
                NPC current = Main.npc[HeadHurtboxIndex];
                if (current.active && current.type == type && (int)current.ai[0] == NPC.whoAmI && (int)current.ai[1] == NPC.type)
                {
                    return;
                }
            }

            foreach (NPC candidate in Main.ActiveNPCs)
            {
                if (candidate.type == type && (int)candidate.ai[0] == NPC.whoAmI && (int)candidate.ai[1] == NPC.type)
                {
                    HeadHurtboxIndex = candidate.whoAmI;
                    return;
                }
            }

            Rectangle bounds = HeadHurtbox;
            int index = NPC.NewNPC(NPC.GetSource_FromAI(), bounds.Center.X, bounds.Bottom, type, ai0: NPC.whoAmI, ai1: NPC.type);
            if (index >= 0 && index < Main.maxNPCs)
            {
                HeadHurtboxIndex = index;
                NPC proxy = Main.npc[index];
                proxy.realLife = NPC.whoAmI;
                proxy.position = bounds.TopLeft();
                proxy.width = Math.Max(1, bounds.Width);
                proxy.height = Math.Max(1, bounds.Height);
                proxy.lifeMax = NPC.lifeMax;
                proxy.life = NPC.life;
                proxy.defense = NPC.defense;
                proxy.netUpdate = true;
            }
        }


        string WeaponClip
        {
            get
            {
                return State switch
                {
                    DemonAttack.AxeAdvance => "AxeAdvancingOverhand",
                    DemonAttack.AxeRise => "AxeUnderhandTwoHands",
                    DemonAttack.AxeCombo => "AxeDownUp",
                    DemonAttack.AxeJumpSlam => "AxeJumpSlam",
                    DemonAttack.Leap when Tier == DemonTier.Oolacile => "AxeLeapOverhand",
                    DemonAttack.Leap when Tier == DemonTier.Defiled => "RitualLeap",
                    DemonAttack.Leap when phaseTwo => "ObsidianLeap",
                    DemonAttack.Leap => "BasaltLeap",
                    DemonAttack.AxeCast when axeThrowSequence == AxeThrowSequence.Rethrow => "AxeRecast",
                    DemonAttack.AxeCast => "AxeThrow",
                    DemonAttack.AxeReclaim => "AxeReclaim",
                    DemonAttack.SpearThrust => "RitualThrust",
                    DemonAttack.SpearBarrage => "RitualThrust",
                    DemonAttack.SpearSweep => "RitualSweep",
                    DemonAttack.SpearCross when specialStage == 1 => "RitualCross",
                    DemonAttack.SpearCross => "RitualSweep",
                    DemonAttack.SpearDrag when specialStage == 2 => "RitualDragRip",
                    DemonAttack.SpearDrag => "RitualSweep",
                    DemonAttack.VaultPlunge => "RitualLeap",
                    DemonAttack.SpearConsecrate => "RitualStab",
                    DemonAttack.SpearLance => "RitualLance",
                    DemonAttack.SpearRise => "RitualRise",
                    DemonAttack.TripleStab when stabsDone > 0 => "RitualStabAgain",
                    DemonAttack.TripleStab => "RitualStab",
                    DemonAttack.SpearCast => "SpearThrow",
                    DemonAttack.FetchWeapon when axeThrowSequence == AxeThrowSequence.Retrieve => "AxeQuickPickup",
                    DemonAttack.FetchWeapon => "SpearPickup",
                    DemonAttack.RuinBreaker => "RuinBreaker",
                    DemonAttack.BasaltPursuit => "BasaltPursuit",
                    DemonAttack.HammerShatter => "HammerShatter",
                    DemonAttack.ObsidianChainfall => "ObsidianChainfall",
                    DemonAttack.ObsidianChainrise => "ObsidianChainrise",
                    DemonAttack.LowCageLash => "LowCageLash",
                    DemonAttack.AxePursuit => "AxeRisingPursuit",
                    DemonAttack.HammerReentry => "BasaltReentry",
                    DemonAttack.ChainCross when weaponFollowupCancelled => "ObsidianChainCrossCancel",
                    DemonAttack.ChainCross => "ObsidianChainCross",
                    _ => "idle"
                };
            }
        }

        public string DebugAttackLabel
        {
            get
            {
                if (State == DemonAttack.None)
                {
                    return "Walk";
                }

                return DebugLabels.Humanize(State.ToString());
            }
        }

#if DEBUG
        // The World command queues on the server; it never replaces a live action or bypasses terrain/phase safety.
        internal string QueueDebugMove(string requested)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return "Demon move requests must run on the server.";
            }

            if (requested == "status")
            {
                return $"Demon {NPC.whoAmI}: {State}, action {AttackTimer}t, pose {weaponPoseTick}t, phase2={phaseTwo}, "
                    + $"facing={weaponFacing}, approach={weaponApproachDistance:F1}, airborne={weaponLaunched && !weaponLanded}, "
                    + $"secondCancelled={weaponFollowupCancelled}, queued={debugQueuedAttack}.";
            }

            if (requested == "cancel")
            {
                debugQueuedAttack = DemonAttack.None;
                if (WeaponAttacking || GrabActive)
                {
                    EndAttack();
                }

                return "Demon action and queued request cleared.";
            }

            DemonAttack attack = requested switch
            {
                "pursuit" => DemonAttack.AxePursuit,
                "lance" => DemonAttack.SpearLance,
                "reentry" => DemonAttack.HammerReentry,
                "cross" => DemonAttack.ChainCross,
                "grasp" => DemonAttack.DeathsGrasp,
                "impale" => DemonAttack.SpearImpale,
                _ => DemonAttack.None
            };

            // Any other move by its enum name: axecombo, axecast, triplestab... (see DemonMoveCommand's usage line).
            if (attack == DemonAttack.None && !Enum.TryParse(requested, true, out attack))
            {
                return "Unknown move. " + DebugMoveList();
            }

            List<DemonAttack> allowed = DebugMoves();
            if (!allowed.Contains(attack))
            {
                return "This demon cannot use that move in this phase. " + DebugMoveList();
            }

            debugQueuedAttack = attack;
            AttackCooldown = Math.Min(AttackCooldown, 10);
            NPC.netUpdate = true;
            return $"Queued {attack} for demon {NPC.whoAmI}; waiting for neutral, support, range, sight and a clear route.";
        }

        // The current phase's bag plus the moves that are never dealt from it.
        List<DemonAttack> DebugMoves()
        {
            List<DemonAttack> moves = new List<DemonAttack>();
            bool savedPhase = bagIsPhaseTwo;
            bagIsPhaseTwo = phaseTwo;
            FillAttackBag(moves);
            bagIsPhaseTwo = savedPhase;
            moves.Add(DemonAttack.Punisher);
            if (Tier == DemonTier.Defiled)
            {
                moves.Add(DemonAttack.SpearRise);
            }

            return moves;
        }

        string DebugMoveList()
        {
            return "Moves here: " + string.Join(", ", new HashSet<DemonAttack>(DebugMoves())).ToLowerInvariant();
        }
#endif

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 16;
            NPCID.Sets.TrailCacheLength[Type] = 8;
            NPCID.Sets.TrailingMode[Type] = 0;
            NPCID.Sets.MustAlwaysDraw[Type] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Poisoned] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
        }

        /// <summary>Levers every tier shares. Tier SetDefaults sets stats first, then calls this.</summary>
        protected void SetSharedDefaults()
        {
            AnimationType = -1;
            NPC.knockBackResist = 0f;
            NPC.lavaImmune = true;
            bodyRig = new DemonBodyRig(Mod, Tier);
            weaponRig = new DemonBodyRig(Mod, Tier);
        }

        // Souls for a wild kill: a boss pays souls once per world, a wild one on every kill. Set after Expert value scaling,
        // so Expert souls = value x DarkSoulPlayer.DefaultSoulMult (0.04).
        const int WildSouls = 20000;
        const float WildSoulValue = WildSouls / DarkSoulPlayer.DefaultSoulMult;

        /// <summary>
        /// Spawned naturally in the Primordial Age: the same fight, but an ordinary enemy. It despawns when left behind, does not count
        /// as a living boss (which would stop every other spawn), drops no boss loot, and its death is not a boss kill. Server-decided, synced.
        /// </summary>
        public bool Wild;

        public override void OnSpawn(IEntitySource source)
        {
            if (source is EntitySource_SpawnNPC && tsorcRevampWorld.PrimordialAge)
            {
                Wild = true;
                ApplyWildState();
                NPC.netUpdate = true;
            }
        }

        // Runs after SetDefaults/ScaleStats, so Primordial health already applied while NPC.boss was still true is kept.
        void ApplyWildState()
        {
            NPC.boss = false;
            NPC.value = WildSoulValue;
        }

        /// <summary>Boss loot for Defiled/Oolacile goes behind this: a wild demon drops none of it.</summary>
        protected sealed class NotWildDemonCondition : IItemDropRuleCondition
        {
            public bool CanDrop(DropAttemptInfo info)
            {
                bool wild = info.npc != null && info.npc.ModNPC is DemonBase demon && demon.Wild;
                return !wild;
            }

            public bool CanShowItemDropInUI()
            {
                return true;
            }

            public string GetConditionDescription()
            {
                return null;
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Wild);
            writer.Write((byte)State);
            writer.Write(AttackTimer);
            writer.Write(AttackCooldown);
            writer.Write(phaseTwo);
            writer.Write(pursuitRunning);
            writer.Write(sweepCenterAngle);
            writer.Write((sbyte)sweepSide);
            writer.Write(bodyStrideTick);
            writer.Write(bodyMovementBlend);
            writer.Write(bodyAirborne);
            writer.Write(bodyAirTicks);
            writer.Write(bodyLaunchVelocityY);
            writer.Write(bodyLandingTicks);
            writer.Write(bodyTurnTicks);
            writer.Write((sbyte)bodyLastFacing);
            writer.Write(weaponPoseTick);
            writer.Write((sbyte)weaponFacing);
            writer.WriteVector2(weaponLaunchVelocity);
            writer.Write(weaponLaunched);
            writer.Write(weaponLanded);
            writer.Write(weaponStrikeStarted);
            writer.Write(weaponApproachDistance);
            writer.Write(weaponFollowupCancelled);
            writer.Write(weaponFollowupDecided);
            writer.Write((byte)pendingAttack);
            writer.Write(weaponAway);
            writer.Write(weaponPickup);
            writer.Write(weaponSlide);
            writer.Write(leapTakeoffTick);
            writer.Write(leapAirTicks);
            writer.Write(leapRetargeted);
            writer.Write((byte)stabsDone);
            writer.Write((sbyte)sweepFacing);
            writer.Write(deathFallTick);
            writer.Write((byte)meleeChainMoves);
            writer.Write((byte)grabStage);
            writer.Write(grabStageTick);
            writer.Write((short)grabVictim);
            writer.Write(grabSequence);
            writer.Write((sbyte)grabFacing);
            writer.Write(grabBlockedTicks);
            writer.Write(grabReleased);
            writer.WriteVector2(grabLaunchVelocity);
            writer.WriteVector2(grabThrowVelocity);
            writer.WriteVector2(grabPreviousContact);
            writer.Write(grabContactSweep.X);
            writer.Write(grabContactSweep.Y);
            writer.Write(grabContactSweep.Width);
            writer.Write(grabContactSweep.Height);
            writer.Write((byte)axeThrowSequence);
            writer.Write((short)axeRepeatTarget);
            writer.Write(spearThrustAimDegrees);
            writer.Write(desperationTriggered);
            writer.Write(specialStage);
            writer.Write(specialStageTick);
            writer.Write(barrageThrustsDone);
            writer.WriteVector2(vaultDiveVelocity);
            SendSignatureState(writer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            DemonAttack previousState = State;
            int previousTimer = AttackTimer;
            int previousGrabSequence = grabSequence;
            int previousGrabVictim = grabVictim;
            Wild = reader.ReadBoolean();
            if (Wild)
            {
                ApplyWildState();
            }

            State = (DemonAttack)reader.ReadByte();
            AttackTimer = reader.ReadInt32();
            AttackCooldown = reader.ReadInt32();
            phaseTwo = reader.ReadBoolean();
            pursuitRunning = reader.ReadBoolean();
            sweepCenterAngle = reader.ReadSingle();
            sweepSide = reader.ReadSByte();
            bodyStrideTick = reader.ReadSingle();
            bodyMovementBlend = reader.ReadSingle();
            bodyAirborne = reader.ReadBoolean();
            bodyAirTicks = reader.ReadInt32();
            bodyLaunchVelocityY = reader.ReadSingle();
            bodyLandingTicks = reader.ReadInt32();
            bodyTurnTicks = reader.ReadInt32();
            bodyLastFacing = reader.ReadSByte();
            bodyPreviousPosition = NPC.position;
            bodyMotionInitialized = true;
            weaponPoseTick = reader.ReadInt32();
            weaponFacing = reader.ReadSByte();
            weaponLaunchVelocity = reader.ReadVector2();
            weaponLaunched = reader.ReadBoolean();
            weaponLanded = reader.ReadBoolean();
            weaponStrikeStarted = reader.ReadBoolean();
            weaponApproachDistance = reader.ReadSingle();
            weaponFollowupCancelled = reader.ReadBoolean();
            weaponFollowupDecided = reader.ReadBoolean();
            pendingAttack = (DemonAttack)reader.ReadByte();
            weaponAway = reader.ReadBoolean();
            weaponPickup = reader.ReadBoolean();
            weaponSlide = reader.ReadSingle();
            leapTakeoffTick = reader.ReadInt32();
            leapAirTicks = reader.ReadInt32();
            leapRetargeted = reader.ReadBoolean();
            stabsDone = reader.ReadByte();
            sweepFacing = reader.ReadSByte();
            deathFallTick = reader.ReadInt32();
            meleeChainMoves = reader.ReadByte();
            grabStage = (DemonGrabStage)reader.ReadByte();
            grabStageTick = reader.ReadInt32();
            grabVictim = reader.ReadInt16();
            grabSequence = reader.ReadInt32();
            grabFacing = reader.ReadSByte();
            grabBlockedTicks = reader.ReadInt32();
            grabReleased = reader.ReadBoolean();
            grabLaunchVelocity = reader.ReadVector2();
            grabThrowVelocity = reader.ReadVector2();
            grabPreviousContact = reader.ReadVector2();
            int grabX = reader.ReadInt32();
            int grabY = reader.ReadInt32();
            int grabWidth = reader.ReadInt32();
            int grabHeight = reader.ReadInt32();
            grabContactSweep = new Rectangle(grabX, grabY, grabWidth, grabHeight);
            axeThrowSequence = (AxeThrowSequence)reader.ReadByte();
            axeRepeatTarget = reader.ReadInt16();
            spearThrustAimDegrees = reader.ReadSingle();
            desperationTriggered = reader.ReadBoolean();
            specialStage = reader.ReadByte();
            specialStageTick = reader.ReadInt32();
            barrageThrustsDone = reader.ReadByte();
            vaultDiveVelocity = reader.ReadVector2();
            if (grabSequence != previousGrabSequence)
            {
                grabRequested = false;
                grabReleaseSeen = false;
            }

            if (previousGrabVictim >= 0 && previousGrabVictim < Main.maxPlayers
                && (!GrabActive || grabVictim != previousGrabVictim))
            {
                tsorcRevampPlayer previousVictim = Main.player[previousGrabVictim].GetModPlayer<tsorcRevampPlayer>();
                previousVictim.ImpaleFreezeTimer = 0;
                previousVictim.ImpaleDrawRotation = 0f;
            }

            if (grabReleased && !grabReleaseSeen)
            {
                ReleaseGrab(true);
            }
            weaponSweepReady = false;
            if (State != previousState || AttackTimer < previousTimer)
            {
                // Late joins reconstruct the current pose instead of replaying an old landing burst.
                weaponLandingCuePlayed = weaponLanded;
            }

            ReceiveSignatureState(reader);
        }

        /// <summary>A tier's own synced signature state (locked aims etc.). Read in the same order it is written.</summary>
        protected virtual void SendSignatureState(BinaryWriter writer)
        {
        }

        protected virtual void ReceiveSignatureState(BinaryReader reader)
        {
        }

        ///<summary>Poise break: whatever it was winding up or releasing is cancelled. Already-launched projectiles keep flying.</summary>
        public void OnStagger(NPC npc)
        {
            // The killing blow can break poise too, and must not call the death scene off.
            if (State == DemonAttack.Dying)
            {
                return;
            }

            if (WeaponAttacking || State is DemonAttack.SpearDrag or DemonAttack.VaultPlunge)
            {
                weaponGroundCooldown = WeaponGroundCooldownTicks[TierIndex];
                weaponJumpCooldown = WeaponJumpCooldownTicks;
                if (State == DemonAttack.AxePursuit)
                {
                    axePursuitCooldown = AxePursuitCooldownTicks;
                }

                ClearWeaponMotion();
            }

            if (GrabActive)
            {
                ReleaseGrab(false);
                grabCooldown = GrabCooldownForTier();
                grabStage = DemonGrabStage.None;
                grabVictim = -1;
            }

            axeThrowSequence = AxeThrowSequence.None;
            axeRepeatTarget = -1;
            meleeChainMoves = 0;
            defiledBurstCount = 0;
            State = DemonAttack.None;
            AttackTimer = 0;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                SetPursuitRunning(false);
                AttackCooldown = 60;
                NPC.netUpdate = true;
            }
        }

        // Only the authority changes pursuit. Shed sprint momentum before a walk or tell,
        // but keep it when the next move continues straight into a committed run-in.
        void SetPursuitRunning(bool running, bool continueRun = false)
        {
            if (pursuitRunning == running || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            pursuitRunning = running;
            if (!running && !continueRun)
            {
                float limit = WalkSpeed;
                NPC.velocity.X = MathHelper.Clamp(NPC.velocity.X, -limit, limit);
            }

            NPC.netUpdate = true;
        }

        public override void AI()
        {
            if (!statsInitialized)
            {
                InitializeStats();
                statsInitialized = true;
            }

            if (State == DemonAttack.Dying)
            {
                ResolveBodyPose();
                bodyRig.CapturePose();
                bodyFlash = 0f;
                TickDying();
                return;
            }

            despawnHandler.TargetAndDespawn(NPC.whoAmI);

            if (!NPC.active)
            {
                ReleaseGrab(false);
                axeThrowSequence = AxeThrowSequence.None;
                axeRepeatTarget = -1;
                State = DemonAttack.None;
                ClearWeaponMotion();
                return;
            }

            // What was on screen last tick, kept in case this tick changes clips (see PostAI's fade).
            ResolveBodyPose();
            bodyRig.CapturePose();

            tsorcRevampGlobalNPC globalNPC = Poise;
            globalNPC.AttackTelegraphing = false;
            globalNPC.AttackCommitted = false;
            bodyFlash = 0f;
            bodyFlashTint = DemonElement.TintColor(Tier);
            AttackDefenseTraits traits = AttackDefenseTraits.None;
            if (GrabActive && grabStage != DemonGrabStage.Recovery)
            {
                traits = AttackDefenseTraits.BypassesActiveShield;
            }

            Poise.SetActiveAttackDefenseTraits(NPC, traits);

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                weaponGroundCooldown = Math.Max(0, weaponGroundCooldown - 1);
                weaponJumpCooldown = Math.Max(0, weaponJumpCooldown - 1);
                axePursuitCooldown = Math.Max(0, axePursuitCooldown - 1);
                spearRiseCooldown = Math.Max(0, spearRiseCooldown - 1);
                grabCooldown = Math.Max(0, grabCooldown - 1);
            }

            if (hitReactLockout > 0)
            {
                hitReactLockout--;
            }

            // Staggered: it reels, smoke pouring off its shoulders. No attacks; the global stagger handles the freeze.
            if (globalNPC.StaggerTimer > 0)
            {
                SetPursuitRunning(false);
                NPC.velocity.X *= 0.9f;
                EmitExhaust(1);
                return;
            }

            Player target = Main.player[NPC.target];
            bool targetValid = NPC.HasValidTarget && target.active && !target.dead;

            if (!targetValid)
            {
                SetPursuitRunning(false);
                if (WeaponAttacking || GrabActive)
                {
                    EndAttack();
                }

                State = DemonAttack.None;
#if DEBUG
                debugQueuedAttack = DemonAttack.None;
#endif
                return;
            }

            bool lineOfSight = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (lineOfSight)
                {
                    noSightTicks = 0;
                    punisherFiredUnseen = false;
                }
                else
                {
                    noSightTicks++;
                }
            }

            // Idle element read: an ember curls off the mouth every 6 ticks (every 3 after the phase-2 roar).
            int smoulderRate = 6;
            if (phaseTwo)
            {
                smoulderRate = 3;
            }

            if (!Main.dedServ && Main.rand.NextBool(smoulderRate))
            {
                Vector2 smoulderSpot = Mouth + Main.rand.NextVector2Circular(4f, 4f);
                Dust smoulder = Dust.NewDustPerfect(smoulderSpot, DemonElement.FlameDust(Tier), new Vector2(0f, -0.8f), 80, default, 0.9f);
                smoulder.noGravity = true;
            }

            if (State == DemonAttack.None)
            {
                tsorcRevampGlobalNPC neutralGlobal = Poise;
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    // Measure horizontal separation so jumping over the demon cannot start a sprint.
                    // Keep the current gait between 10 and 15 tiles to avoid rapid switching.
                    float gap = Math.Abs(target.Center.X - NPC.Center.X);
                    bool lowHealth = NPC.life < NPC.lifeMax * DesperationHealthFraction;
                    bool blinking = neutralGlobal.TeleportCountdown > 0 || neutralGlobal.TeleportAppearanceTimer > 0;
                    if (!lowHealth || weaponAway || blinking || gap <= PursuitStopGap)
                    {
                        SetPursuitRunning(false);
                    }
                    else if (gap > PursuitStartGap)
                    {
                        SetPursuitRunning(true);
                    }
                }

                float speed = WalkSpeed;
                float acceleration = 0.1f;
                if (pursuitRunning)
                {
                    speed = RunSpeedsPhaseTwo[TierIndex];
                    if (Tier == DemonTier.Defiled)
                    {
                        speed = DefiledPhaseThreeRunSpeed;
                    }

                    acceleration = 0.2f;
                }

                tsorcRevampAIs.FighterAI(NPC, speed, acceleration, canTeleport: false, lavaJumping: true, canDodgeroll: false, canPounce: false);

                bool blinkBusy = neutralGlobal.TeleportCountdown > 0 || neutralGlobal.TeleportAppearanceTimer > 0;

                // Lost-sight punisher: 90t unseen → one shot at the player's position, once per unseen stretch, even
                // mid-pause. It overrides the neutral cooldown; the blink then follows once the shot's recovery ends.
                bool unseenForPunisher = noSightTicks >= PunisherNoSightTicks && !punisherFiredUnseen;
                bool grounded = StandingOnFloor() && NPC.velocity.Y >= 0f;

                // Unarmed comes first: whatever interrupted the cast (breath finished, stagger, lost run-in), it goes back for its weapon.
                // Defiled Demon yanks its planted spear back magically in Phase 2+ or whenever it is far enough to skewer through the arena.
                if (Main.netMode != NetmodeID.MultiplayerClient && weaponAway && grounded && !blinkBusy)
                {
                    if (Tier == DemonTier.Defiled)
                    {
                        DemonThrownWeapon planted = FindThrownWeapon();
                        bool recallByMagic = phaseTwo || planted == null
                            || Vector2.Distance(NPC.Center, planted.Projectile.Center) > 260f;
                        if (recallByMagic)
                        {
                            StartAttack(DemonAttack.SpearRecall);
                        }
                        else
                        {
                            StartAttack(DemonAttack.FetchWeapon);
                        }
                    }
                    else
                    {
                        StartAttack(DemonAttack.FetchWeapon);
                    }

                    return;
                }

                // Anti-jump: an airborne player in reach is answered as soon as the pause is nearly over, not on the next deal.
                if (Main.netMode != NetmodeID.MultiplayerClient && AttackCooldown <= 40 && grounded && !blinkBusy && IsSpearRiseOpen(target, lineOfSight))
                {
                    StartAttack(DemonAttack.SpearRise);
                    return;
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && unseenForPunisher && grounded && !blinkBusy)
                {
                    punisherFiredUnseen = true;
                    StartAttack(DemonAttack.Punisher);
                    return;
                }

                // Lost-Sight Blink, checked every neutral tick (not just when a card is due) so 2s unseen means 2s.
                if (Main.netMode != NetmodeID.MultiplayerClient && noSightTicks >= BlinkNoSightTicks && !blinkBusy)
                {
                    noSightTicks = 0;
                    SetPursuitRunning(false);
                    tsorcRevampAIs.QueueTeleport(NPC, BlinkRangeTiles, true, BlinkTellTicks);
                    AttackCooldown = Math.Max(AttackCooldown, BlinkTellTicks + 30);
                    NPC.netUpdate = true;
                }

                if (leapCooldown > 0)
                {
                    leapCooldown--;
                }

                if (AttackCooldown > 0)
                {
                    AttackCooldown--;
                }
                else if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    ChooseAttack(target, lineOfSight);
                }

                return;
            }

            AttackTimer++;

            switch (State)
            {
                case DemonAttack.Breath:
                    TickBreath(target);
                    break;
                case DemonAttack.CinderLob:
                    TickCinderLob(target);
                    break;
                case DemonAttack.Punisher:
                    TickPunisher(target);
                    break;
                case DemonAttack.Roar:
                    TickRoar();
                    break;
                case DemonAttack.RunIn:
                    TickRunIn(target);
                    break;
                case DemonAttack.AxeGrab:
                    TickDemonGrab(target);
                    break;
                case DemonAttack.AxeReclaim:
                    TickAxeReclaim(target);
                    break;
                case DemonAttack.FetchWeapon:
                    TickFetchWeapon(target);
                    break;
                case DemonAttack.SpearDrag:
                    TickSpearDrag(target);
                    break;
                case DemonAttack.VaultPlunge:
                    TickVaultPlunge(target);
                    break;
                case DemonAttack.SpearRecall:
                    TickSpearRecall(target);
                    break;
                case DemonAttack.DesperationEnrage:
                    TickDesperationEnrage(target, lineOfSight);
                    break;
                case DemonAttack.Leap:
                case DemonAttack.AxeAdvance:
                case DemonAttack.AxeRise:
                case DemonAttack.AxeCombo:
                case DemonAttack.AxeJumpSlam:
                case DemonAttack.AxeCast:
                case DemonAttack.SpearThrust:
                case DemonAttack.SpearSweep:
                case DemonAttack.SpearCross:
                case DemonAttack.SpearBarrage:
                case DemonAttack.SpearConsecrate:
                case DemonAttack.SpearRise:
                case DemonAttack.TripleStab:
                case DemonAttack.SpearCast:
                case DemonAttack.RuinBreaker:
                case DemonAttack.BasaltPursuit:
                case DemonAttack.HammerShatter:
                case DemonAttack.ObsidianChainfall:
                case DemonAttack.ObsidianChainrise:
                case DemonAttack.LowCageLash:
                case DemonAttack.AxePursuit:
                case DemonAttack.SpearLance:
                case DemonAttack.HammerReentry:
                case DemonAttack.ChainCross:
                    TickWeaponAttack(target);
                    break;
                default:
                    TickSignature(target);
                    break;
            }
        }

        // Server-only. Priority: the one-time Roar → punisher (far) → gap-closer leap → a card from the bag.
        // Nothing open → keep walking and look again in 20 ticks. (The blink is checked every neutral tick in AI.)
        void ChooseAttack(Player target, bool lineOfSight)
        {
            tsorcRevampGlobalNPC globalNPC = Poise;
            bool teleportBusy = globalNPC.TeleportCountdown > 0 || globalNPC.TeleportAppearanceTimer > 0;
            bool grounded = StandingOnFloor() && NPC.velocity.Y >= 0f;

            if (teleportBusy || !grounded)
            {
                AttackCooldown = 10;
                return;
            }

            if (TryEnterSecondPhase())
            {
                return;
            }

            // Defiled Demon one-time desperation enrage below 28% HP: immediately rushes into SpearImpale or SpearDrag.
            if (Tier == DemonTier.Defiled && phaseTwo && !desperationTriggered && !weaponAway && NPC.life <= NPC.lifeMax * DesperationHealthFraction)
            {
                desperationTriggered = true;
                StartAttack(DemonAttack.DesperationEnrage);
                return;
            }

            bool weaponHazard = HasWeaponHazard(false);

#if DEBUG
            if (debugQueuedAttack != DemonAttack.None)
            {
                DemonAttack requested = debugQueuedAttack;
                if (!DebugMoves().Contains(requested))
                {
                    debugQueuedAttack = DemonAttack.None;
                }
                else
                {
                    weaponGroundCooldown = 0;
                    weaponJumpCooldown = 0;
                    axePursuitCooldown = 0;
                    spearRiseCooldown = 0;
                    leapCooldown = 0;
                    bool spell = !IsWeaponCard(requested) && requested != DemonAttack.SpearRise;
                    bool rise = requested == DemonAttack.SpearRise && IsSpearRiseOpen(target, lineOfSight);
                    if (spell || rise || IsWeaponOpen(requested, target, lineOfSight, false))
                    {
                        debugQueuedAttack = DemonAttack.None;
                        StartMelee(requested, target);
                    }
                    else
                    {
                        AttackCooldown = 10;
                    }

                    return;
                }
            }
#endif

            float distance = NPC.Distance(target.Center);
            bool farAway = distance > PunisherMinRange;
            bool defiledPhaseThree = InDefiledPhaseThree;

            // Defiled Demon at range (up to 100 tiles): throw the spear aggressively instead of only firing Punisher.
            if (Tier == DemonTier.Defiled && distance >= 420f && distance <= DefiledThrowMaxGap
                && IsWeaponOpen(DemonAttack.SpearCast, target, lineOfSight, weaponHazard))
            {
                float throwChance = 0.36f;
                if (distance > PunisherMinRange)
                {
                    throwChance = 0.58f;
                }
                else if (defiledPhaseThree)
                {
                    throwChance = 0.44f;
                }

                if (Main.rand.NextFloat() < throwChance)
                {
                    StartAttack(DemonAttack.SpearCast);
                    return;
                }
            }

            // Defiled Demon checks SpearImpale before Leap can preempt its range band so the impale grab appears often.
            if (Tier == DemonTier.Defiled && CanStartDemonGrab(target, lineOfSight))
            {
                float impaleChance = 0.34f;
                if (defiledPhaseThree)
                {
                    impaleChance = 0.52f;
                }
                else if (phaseTwo)
                {
                    impaleChance = 0.42f;
                }

                if (Main.rand.NextFloat() < impaleChance)
                {
                    StartAttack(DemonAttack.SpearImpale);
                    return;
                }
            }

            // Out past 40 tiles it alternates: a punisher, then something that closes the distance.
            // In Defiled Phase 3, skip Punisher half the time so it sprints/leaps in relentlessly instead of zoning.
            bool skipPunisherToRush = defiledPhaseThree && !weaponAway && lineOfSight && distance <= DefiledRunInMaxGap && Main.rand.NextBool(2);
            if (farAway && !punishedLast && !skipPunisherToRush)
            {
                punishedLast = true;
                StartAttack(DemonAttack.Punisher);
                return;
            }

            punishedLast = false;

            float gapCloserStart = LeapBagMaxRange;
            float maxGapLeap = LeapGapCloserMaxRange;
            if (Tier == DemonTier.Defiled)
            {
                gapCloserStart = defiledPhaseThree ? 260f : 340f;
                if (defiledPhaseThree)
                {
                    maxGapLeap = DefiledPhaseThreeLeapGapMaxRange;
                }
            }

            bool gapToClose = distance > gapCloserStart && distance <= maxGapLeap;
            bool leapReady = leapCooldown == 0 && lineOfSight && CanLeap(DemonAttack.Leap, target);
            if (gapToClose && leapReady)
            {
                StartAttack(DemonAttack.Leap);
                return;
            }

            if (attackBag == null)
            {
                attackBag = new AttackBag<DemonAttack>(FillAttackBag);
            }

            if (phaseTwo != bagIsPhaseTwo)
            {
                bagIsPhaseTwo = phaseTwo;
                attackBag.Clear();
            }

            bool targetHasFloor = TryFindFloor(target.Center.X, target.Bottom.Y - 32f, out _);
            bool IsOpen(DemonAttack attack)
            {
                if (IsWeaponCard(attack))
                {
                    return IsWeaponOpen(attack, target, lineOfSight, weaponHazard);
                }

                if (attack == DemonAttack.Breath)
                {
                    return lineOfSight && distance <= BreathMaxRange;
                }

                if (attack == DemonAttack.CinderLob)
                {
                    bool inBand = distance >= LobMinRange && distance <= LobMaxRange;
                    return lineOfSight && inBand && targetHasFloor;
                }

                if (attack == DemonAttack.Leap)
                {
                    // Every leap lands its weapon on the player, so it needs room for it in front of the body.
                    float maxLeapRange = LeapBagMaxRange;
                    if (Tier == DemonTier.Defiled)
                    {
                        maxLeapRange = DefiledLeapBagMaxRange;
                    }

                    bool inBand = distance >= WeaponLeapMinRange && distance <= maxLeapRange;
                    return leapReady && inBand;
                }

                return IsSignatureOpen(attack, distance, lineOfSight);
            }

            // Defiled aggressively pulls a distance-closing card to the front of the bag when the player backs off.
            // Under 30% HP (Phase 3), almost every mid/long-range pick is a relentless gap-closer across up to 100 tiles.
            float rushTriggerGap = defiledPhaseThree ? 210f : 300f;
            float rushTriggerChance = defiledPhaseThree ? 0.85f : 0.55f;
            if (Tier == DemonTier.Defiled && distance > rushTriggerGap && distance <= DefiledRunInMaxGap && !weaponAway
                && lineOfSight && !weaponHazard && Main.rand.NextFloat() < rushTriggerChance)
            {
                bool IsAggressiveGapCloser(DemonAttack attack)
                {
                    bool closesDistance = attack is DemonAttack.Leap or DemonAttack.SpearLance or DemonAttack.SpearSweep
                        or DemonAttack.SpearCross or DemonAttack.SpearDrag or DemonAttack.VaultPlunge
                        or DemonAttack.TripleStab or DemonAttack.SpearImpale;
                    return closesDistance && IsOpen(attack);
                }

                if (attackBag.TryDraw(IsAggressiveGapCloser, out DemonAttack aggressivePick))
                {
                    StartMelee(aggressivePick, target);
                    return;
                }
            }

            if (!attackBag.TryDraw(IsOpen, out DemonAttack picked))
            {
                if (farAway)
                {
                    StartAttack(DemonAttack.Punisher);
                    return;
                }

                AttackCooldown = 20;
                return;
            }

            StartMelee(picked, target);
        }

        // Server-only. Start the move now, or run at the player first when the swing would fall short from here.
        void StartMelee(DemonAttack attack, Player target)
        {
            if (MeleeBand(attack, out _, out float far) && Math.Abs(target.Center.X - NPC.Center.X) > far)
            {
                pendingAttack = attack;
                StartAttack(DemonAttack.RunIn);
                return;
            }

            StartAttack(attack);
        }

        static bool IsWeaponCard(DemonAttack attack)
        {
            return attack is DemonAttack.AxeAdvance or DemonAttack.AxeRise or DemonAttack.AxeCombo
                or DemonAttack.AxeJumpSlam or DemonAttack.AxeCast or DemonAttack.SpearThrust or DemonAttack.SpearSweep
                or DemonAttack.SpearCross or DemonAttack.SpearDrag or DemonAttack.SpearBarrage
                or DemonAttack.VaultPlunge or DemonAttack.SpearConsecrate
                or DemonAttack.TripleStab or DemonAttack.SpearCast
                or DemonAttack.RuinBreaker or DemonAttack.BasaltPursuit or DemonAttack.ObsidianChainfall
                or DemonAttack.ObsidianChainrise or DemonAttack.LowCageLash or DemonAttack.AxePursuit
                or DemonAttack.SpearLance or DemonAttack.HammerReentry or DemonAttack.ChainCross;
        }

        // Centre-to-centre gaps at which a ground swing, including its own step, hits a player who stands still. Measured from the
        // painted masks; re-measure after re-authoring a clip. False = not a ground swing, so it never runs in.
        static bool MeleeBand(DemonAttack attack, out float near, out float far)
        {
            near = 0f;
            far = 0f;

            switch (attack)
            {
                case DemonAttack.AxeRise:
                    near = 95f;
                    far = 225f;
                    return true;
                case DemonAttack.AxeCombo:
                    near = 185f;
                    far = 325f;
                    return true;
                case DemonAttack.AxeAdvance:
                    near = 235f;
                    far = 370f;
                    return true;
                case DemonAttack.SpearSweep:
                case DemonAttack.SpearCross:
                    near = 40f;
                    far = 295f;
                    return true;
                case DemonAttack.SpearThrust:
                case DemonAttack.SpearBarrage:
                    near = 50f;
                    far = 335f;
                    return true;
                case DemonAttack.SpearLance:
                    near = 110f;
                    far = 300f;
                    return true;
                case DemonAttack.TripleStab:
                    near = 150f;
                    far = 255f;
                    return true;
                case DemonAttack.RuinBreaker:
                    near = 260f;
                    far = 365f;
                    return true;
                case DemonAttack.HammerReentry:
                    near = 100f;
                    far = 210f;
                    return true;
                case DemonAttack.ObsidianChainfall:
                    near = 650f;
                    far = 740f;
                    return true;
                case DemonAttack.ObsidianChainrise:
                    near = 440f;
                    far = 600f;
                    return true;
                case DemonAttack.LowCageLash:
                    near = 60f;
                    far = 740f;
                    return true;
                case DemonAttack.ChainCross:
                    near = 510f;
                    far = 710f;
                    return true;
            }

            return false;
        }

        // The height that matters for a ground swing is the floor the player is over, so jumping does not switch melee off.
        bool SharesFloor(Player target, float tolerance)
        {
            float targetFloor = target.Bottom.Y;
            if (TryFindFloor(target.Center.X, target.Bottom.Y - 16f, out float floorY))
            {
                targetFloor = floorY;
            }

            return Math.Abs(targetFloor - NPC.Bottom.Y) <= tolerance;
        }

        // Straight up must be clear for the rise (launch speed squared over twice gravity) at takeoff.
        bool CanLeap(DemonAttack attack, Player target)
        {
            LeapTuning(attack, Math.Abs(target.Center.X - NPC.Center.X), out float upSpeed, out _, out _);
            float rise = upSpeed * upSpeed / (2f * NpcGravity);
            bool overFloor = TryFindFloor(target.Center.X, target.Bottom.Y - 16f, out _);
            return overFloor && StandingOnFloor() && HasHeadroom((int)(rise / 16f) + 1);
        }

        // T2's answer to jumping: the player is in the air (or standing well above its feet) inside the spear's rising arc.
        bool IsSpearRiseOpen(Player target, bool lineOfSight)
        {
            if (Tier != DemonTier.Defiled || spearRiseCooldown > 0 || weaponAway || !lineOfSight)
            {
                return false;
            }

            bool airborne = target.velocity.Y != 0f || target.Bottom.Y < NPC.Bottom.Y - 48f;
            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            float height = NPC.Bottom.Y - target.Center.Y;
            return airborne && gap >= 40f && gap <= 260f && height >= 70f && height <= 330f;
        }

        // Elevation degrees (0 = level forward, + = upward) from the chest/hand anchor toward the player.
        float ComputeSpearThrustAim(Player target)
        {
            Vector2 aimOrigin = NPC.Bottom + new Vector2(0f, -110f * NPC.scale);
            Vector2 toTarget = target.Center - aimOrigin;
            float forward = Math.Max(16f, toTarget.X * weaponFacing);
            float aimDegrees = MathHelper.ToDegrees((float)Math.Atan2(-toTarget.Y, forward));
            return MathHelper.Clamp(aimDegrees, SpearThrustMinAimDegrees, SpearThrustMaxAimDegrees);
        }

        // Aimed SpearThrust can hit grounded players in its horizontal band OR airborne/elevated players above and in front.
        bool IsSpearThrustInReach(Player target, float gap, float far)
        {
            if (gap <= far && SharesFloor(target, MeleeFloorStep))
            {
                return true;
            }

            Vector2 aimOrigin = NPC.Bottom + new Vector2(0f, -110f * NPC.scale);
            bool aboveFloor = target.Center.Y <= NPC.Bottom.Y && target.Center.Y >= NPC.Bottom.Y - 400f;
            return aboveFloor && Vector2.Distance(aimOrigin, target.Center) <= SpearThrustAirReach;
        }

        // Called at a supported neutral boundary. Ancient waits out owned hazards before its single weapon change.
        // The break clock flips phaseTwo after impact; cancellation before that leaves the transition pending.
        bool TryEnterSecondPhase()
        {
            if (phaseTwo || State != DemonAttack.None)
            {
                return false;
            }

            bool belowHalf = NPC.life <= NPC.lifeMax / 2;
            if (Tier == DemonTier.Ancient)
            {
                belowHalf = NPC.life < NPC.lifeMax * 0.5f;
            }

            if (!belowHalf)
            {
                return false;
            }

            if (Tier == DemonTier.Ancient)
            {
                if (HasWeaponHazard(true))
                {
                    AttackCooldown = 20;
                    return true;
                }

                StartAttack(DemonAttack.HammerShatter);
                return true;
            }

            phaseTwo = true;
            StartAttack(DemonAttack.Roar);
            return true;
        }

        // Server-only: is one of this demon's own spells still so live that a melee move on top would be unfair?
        // T1: a Spirit Ring in its first half. T2: fountain shells still hanging. T3: Death's Grasp, plus ordinary fireballs at
        // its weapon change. The independent Doom sentry and its bolts never lock the demon's attacks or phase transition.
        bool HasWeaponHazard(bool phaseChange)
        {
            int skullType = ModContent.ProjectileType<DemonSpiritSkull>();
            int fireballType = ModContent.ProjectileType<DemonFireball>();
            int waveType = ModContent.ProjectileType<DemonGraspWave>();

            foreach (Projectile projectile in Main.ActiveProjectiles)
            {
                bool relevant = false;
                if (Tier == DemonTier.Oolacile)
                {
                    relevant = projectile.type == skullType && projectile.timeLeft > DemonSpiritSkull.RingLifetimeTicks / 2;
                }
                else if (Tier == DemonTier.Defiled)
                {
                    relevant = projectile.type == fireballType && projectile.ai[1] == DemonFireball.ModeFountain;
                }
                else
                {
                    bool ordinaryFireball = projectile.type == fireballType && projectile.ai[1] != DemonFireball.ModeBolt;
                    relevant = projectile.type == waveType || (phaseChange && ordinaryFireball);
                }

                if (relevant && projectile.GetGlobalProjectile<tsorcGlobalProjectile>().TryGetSourceNPC(out NPC owner)
                    && owner.whoAmI == NPC.whoAmI)
                {
                    return true;
                }
            }

            return false;
        }

        // Server-only gate for a weapon card. Ground swings open at any gap they can hit from or run into; leaps and throws have
        // their own bands. A closed card waits in the bag.
        bool IsWeaponOpen(DemonAttack attack, Player target, bool lineOfSight, bool weaponHazard)
        {
            if (weaponHazard || weaponAway || !lineOfSight || !StandingOnFloor())
            {
                return false;
            }

            float gap = Math.Abs(target.Center.X - NPC.Center.X);

            if (MeleeBand(attack, out float near, out float far))
            {
                if (attack is DemonAttack.SpearThrust or DemonAttack.SpearBarrage)
                {
                    return weaponGroundCooldown == 0 && IsSpearThrustInReach(target, gap, far);
                }

                // Hammer Re-entry opens by springing backwards; SpearLance runs in aggressively from mid-long range.
                if ((attack == DemonAttack.HammerReentry && gap > far) || (attack == DemonAttack.SpearLance && gap <= 240f))
                {
                    return false;
                }

                // The backstep and the tell's shuffle make ~110px of room between them, so point-blank is a fair place to start. Hammer
                // Re-entry has its own spring back inside its band and opens even nose to nose.
                bool room = gap >= near - 100f || attack == DemonAttack.HammerReentry;
                float maxRunGap = Tier == DemonTier.Defiled ? DefiledRunInMaxGap : RunInMaxGap;
                return weaponGroundCooldown == 0 && room && gap <= maxRunGap && SharesFloor(target, MeleeFloorStep);
            }

            if (attack == DemonAttack.SpearDrag)
            {
                float maxDragGap = InDefiledPhaseThree ? 840f : 680f;
                return weaponGroundCooldown == 0 && gap >= 150f && gap <= maxDragGap && SharesFloor(target, MeleeFloorStep);
            }

            if (attack == DemonAttack.VaultPlunge)
            {
                float maxVaultGap = InDefiledPhaseThree ? 720f : 560f;
                return leapCooldown == 0 && gap >= 160f && gap <= maxVaultGap && HasHeadroom(16) && TryFindFloor(target.Center.X, target.Bottom.Y - 16f, out _);
            }

            if (attack == DemonAttack.SpearConsecrate)
            {
                return phaseTwo && weaponGroundCooldown == 0 && gap >= 100f && gap <= 1200f && SharesFloor(target, 160f);
            }

            if (attack is DemonAttack.AxeJumpSlam or DemonAttack.BasaltPursuit)
            {
                return weaponJumpCooldown == 0 && gap >= 150f && gap <= 430f && CanLeap(attack, target);
            }

            if (attack is DemonAttack.AxeCast or DemonAttack.SpearCast)
            {
                bool isSpear = attack == DemonAttack.SpearCast;
                bool hasFloor = TryFindFloor(target.Center.X, target.Bottom.Y - 16f, out float floorY);
                float levelTolerance = isSpear ? 280f : 96f;
                float maxThrowGap = isSpear ? DefiledThrowMaxGap : ThrowMaxGap;
                bool level = hasFloor && Math.Abs(floorY - NPC.Bottom.Y) <= levelTolerance;
                return weaponGroundCooldown == 0 && level && gap >= ThrowMinGap && gap <= maxThrowGap
                    && (isSpear || HasHeadroom(6));
            }

            if (attack != DemonAttack.AxePursuit || Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > WeaponTargetHeightTolerance)
            {
                return false;
            }

            return axePursuitCooldown == 0 && weaponGroundCooldown == 0 && weaponJumpCooldown == 0 && gap >= 280f && gap <= 400f
                && TryAxePursuitPath(target, out _, out _);
        }

        // Breath and Lob x2 are the bread and butter; one Leap; then the tier's signature card(s).
        void FillAttackBag(List<DemonAttack> cards)
        {
            cards.Add(DemonAttack.Breath);
            cards.Add(DemonAttack.Breath);
            cards.Add(DemonAttack.CinderLob);
            cards.Add(DemonAttack.CinderLob);
            cards.Add(DemonAttack.Leap);
            AddSignatureCards(cards, bagIsPhaseTwo);

            if (Tier == DemonTier.Oolacile)
            {
                cards.Add(DemonAttack.AxeAdvance);
                cards.Add(DemonAttack.AxeRise);
                cards.Add(DemonAttack.AxeJumpSlam);
                cards.Add(DemonAttack.AxePursuit);
                if (bagIsPhaseTwo)
                {
                    cards.Add(DemonAttack.AxeCombo);
                    cards.Add(DemonAttack.AxeCombo);
                    cards.Add(DemonAttack.AxeCast);
                }
            }
            else if (Tier == DemonTier.Defiled)
            {
                // Aggressive spear, ranged throw/recall & distance-closing kit across both phases; Phase 2 adds Consecration.
                cards.Add(DemonAttack.SpearThrust);
                cards.Add(DemonAttack.SpearSweep);
                cards.Add(DemonAttack.SpearCross);
                cards.Add(DemonAttack.SpearLance);
                cards.Add(DemonAttack.SpearDrag);
                cards.Add(DemonAttack.SpearBarrage);
                cards.Add(DemonAttack.VaultPlunge);
                cards.Add(DemonAttack.TripleStab);
                cards.Add(DemonAttack.SpearCast);
                cards.Add(DemonAttack.SpearCast);
                if (bagIsPhaseTwo)
                {
                    cards.Add(DemonAttack.SpearDrag);
                    cards.Add(DemonAttack.SpearCast);
                    cards.Add(DemonAttack.SpearConsecrate);
                    cards.Add(DemonAttack.SpearConsecrate);
                }
                else
                {
                    cards.Add(DemonAttack.SpearLance);
                }
            }
            else if (bagIsPhaseTwo)
            {
                cards.Add(DemonAttack.ObsidianChainfall);
                cards.Add(DemonAttack.ObsidianChainrise);
                cards.Add(DemonAttack.LowCageLash);
                cards.Add(DemonAttack.ChainCross);
            }
            else
            {
                cards.Add(DemonAttack.RuinBreaker);
                cards.Add(DemonAttack.RuinBreaker);
                cards.Add(DemonAttack.BasaltPursuit);
                cards.Add(DemonAttack.HammerReentry);
            }
        }

        static bool IsMeleeChainMove(DemonAttack attack)
        {
            return attack is DemonAttack.Leap or DemonAttack.SpearThrust or DemonAttack.SpearSweep or DemonAttack.SpearCross
                or DemonAttack.SpearLance or DemonAttack.SpearDrag or DemonAttack.SpearBarrage or DemonAttack.VaultPlunge
                or DemonAttack.SpearRise or DemonAttack.TripleStab or DemonAttack.RuinBreaker or DemonAttack.HammerReentry
                or DemonAttack.BasaltPursuit or DemonAttack.ObsidianChainfall or DemonAttack.ObsidianChainrise
                or DemonAttack.LowCageLash or DemonAttack.ChainCross;
        }

        // Full tells and painted live windows are unchanged. Half of the harmless tail (minimum 18t) links into a new tell;
        // the shortest follow-up adds 22t, leaving at least 40t after the last live frame for a separate roll. Last links recover fully.
        bool TryMeleeFollowup(Player target, DemonBodyRig.Clip clip)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || Tier == DemonTier.Oolacile || !IsMeleeChainMove(State))
            {
                return false;
            }

            int maximumMoves = 2;
            if (NPC.life < NPC.lifeMax * 0.5f)
            {
                maximumMoves = 3;
            }

            int tailTicks = Math.Max(MeleeChainMinimumTailTicks, (clip.Length - clip.LastLive) / 2);
            bool sharesFloor = SharesFloor(target, MeleeFloorStep);
            bool airThrustEligible = Tier == DemonTier.Defiled && !sharesFloor && IsSpearThrustInReach(target, Math.Abs(target.Center.X - NPC.Center.X), 335f);
            if (meleeChainMoves >= maximumMoves || weaponPoseTick < clip.LastLive + tailTicks
                || weaponAway || !target.active || target.dead || !StandingOnFloor() || NPC.velocity.Y < 0f
                || (!sharesFloor && !airThrustEligible) || !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)
                || HasWeaponHazard(false) || Poise.StaggerTimer > 0)
            {
                return false;
            }

            // Let the one-time hammer break own the health transition; a recovery chain cannot delay it.
            if (Tier == DemonTier.Ancient && !phaseTwo && NPC.life < NPC.lifeMax * 0.5f)
            {
                return false;
            }

            DemonAttack[] candidates = SpearFollowups;
            if (Tier == DemonTier.Ancient)
            {
                candidates = HammerFollowups;
                if (phaseTwo)
                {
                    candidates = ChainFollowups;
                }
            }

            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            foreach (DemonAttack candidate in candidates)
            {
                if (candidate == State)
                {
                    continue;
                }

                bool inRange = false;
                if (candidate == DemonAttack.SpearThrust)
                {
                    inRange = IsSpearThrustInReach(target, gap, 335f);
                }
                else if (sharesFloor && MeleeBand(candidate, out float near, out float far))
                {
                    inRange = gap >= Math.Max(0f, near - MeleeChainFootworkAllowance) && gap <= far;
                }
                else if (sharesFloor && candidate == DemonAttack.BasaltPursuit)
                {
                    // A close hammer backstep may end inside the breaker's minimum reach. Use its existing tracked slam only
                    // when the ordinary leap range, cooldown and full-height clearance all allow it.
                    inRange = weaponJumpCooldown == 0 && gap >= 150f && gap <= 430f && CanLeap(candidate, target);
                }

                if (!inRange)
                {
                    continue;
                }

                meleeChainMoves++;
                if (Tier == DemonTier.Defiled)
                {
                    defiledBurstCount++;
                }

                if (WeaponLeap)
                {
                    weaponJumpCooldown = WeaponJumpCooldownTicks;
                }

                DemonAttack previousState = State;
                StartAttack(candidate);
                if (previousState == DemonAttack.SpearSweep && candidate == DemonAttack.SpearCross)
                {
                    // Seamless link from SpearSweep's +162 deg follow-through straight into RitualCross' overhead cleave.
                    specialStage = 1;
                    weaponPoseTick = 0;
                    NPC.netUpdate = true;
                }

                return true;
            }

            return false;
        }

        // Server-only.
        void StartAttack(DemonAttack attack)
        {
            SetPursuitRunning(false, continueRun: attack == DemonAttack.RunIn);
            float runUp = NPC.velocity.X;
            bool wasRunning = Running;
            if (IsMeleeChainMove(attack))
            {
                meleeChainMoves = Math.Max(1, meleeChainMoves);
            }
            else
            {
                meleeChainMoves = 0;
            }

            State = attack;
            AttackTimer = 0;
            if (GrabActive)
            {
                grabStage = DemonGrabStage.Tell;
                if (attack == DemonAttack.AxeGrab)
                {
                    grabStage = DemonGrabStage.Chase;
                }

                grabStageTick = 0;
                grabVictim = -1;
                grabSequence++;
                grabFacing = NPC.direction;
                grabReleased = false;
                grabReleaseSeen = false;
                grabRequested = false;
                grabBlockedTicks = 0;
                grabCooldown = GrabCooldownForTier();
                NPC.velocity.X = 0f;
            }
            leapTakeoffTick = 0;
            leapRetargeted = false;
            weaponPickup = false;
            stabsDone = 0;
            weaponLaunched = false;
            weaponLanded = false;
            weaponStrikeStarted = false;
            weaponFollowupDecided = false;
            weaponSlide = 0f;
            specialStage = 0;
            specialStageTick = 0;
            barrageThrustsDone = 0;
            vaultDiveVelocity = Vector2.Zero;

            if (WeaponAttacking || attack is DemonAttack.SpearDrag or DemonAttack.VaultPlunge or DemonAttack.SpearRecall or DemonAttack.DesperationEnrage)
            {
                FaceTowards(Main.player[NPC.target].Center.X);
                weaponFacing = NPC.direction;
                weaponPoseTick = 0;
                weaponSweepReady = false;
                weaponLandingCuePlayed = false;
                weaponFollowupCancelled = false;
                weaponApproachDistance = 0f;
                NPC.velocity.X = 0f;

                // A run-in carries ~32px of momentum into the tell instead of stopping dead.
                if (wasRunning && Math.Sign(runUp) == weaponFacing)
                {
                    weaponSlide = runUp;
                }
                else if (MeleeBand(attack, out float near, out float far))
                {
                    float missing = MathHelper.Lerp(near, far, 0.35f) - Math.Abs(Main.player[NPC.target].Center.X - NPC.Center.X);
                    float fastest = BackstepMaxSpeed;
                    if (attack == DemonAttack.HammerReentry)
                    {
                        fastest = ReentryBackstepMaxSpeed;
                    }

                    weaponSlide = -weaponFacing * MathHelper.Clamp(missing * 0.14f, 0f, fastest);
                }

                if (AimedSpearThrust)
                {
                    spearThrustAimDegrees = ComputeSpearThrustAim(Main.player[NPC.target]);
                }

                if (State == DemonAttack.AxePursuit && !TryAxePursuitPath(Main.player[NPC.target], out weaponApproachDistance, out weaponLaunchVelocity))
                {
                    EndAttack();
                    return;
                }
            }

            if (attack is DemonAttack.Leap or DemonAttack.VaultPlunge)
            {
                if (Tier == DemonTier.Defiled)
                {
                    leapCooldown = DefiledLeapCooldownTicks;
                    if (InDefiledPhaseThree)
                    {
                        leapCooldown = DefiledLeapCooldownPhaseThreeTicks;
                    }
                    else if (phaseTwo)
                    {
                        leapCooldown = DefiledLeapCooldownPhaseTwoTicks;
                    }
                }
                else
                {
                    leapCooldown = LeapCooldownTicks;
                }
            }

            if (attack == DemonAttack.SpearRise)
            {
                spearRiseCooldown = SpearRiseCooldownTicks;
            }

            NPC.netUpdate = true;
        }

        protected void EndAttack()
        {
            DemonAttack endedState = State;
            axeThrowSequence = AxeThrowSequence.None;
            axeRepeatTarget = -1;
            if (GrabActive)
            {
                ReleaseGrab(false);
                grabCooldown = GrabCooldownForTier();
                grabStage = DemonGrabStage.None;
                grabVictim = -1;
            }
            if (WeaponAttacking || endedState is DemonAttack.SpearDrag or DemonAttack.VaultPlunge)
            {
                weaponGroundCooldown = WeaponGroundCooldownTicks[TierIndex];
                if (State == DemonAttack.AxePursuit)
                {
                    axePursuitCooldown = AxePursuitCooldownTicks;
                }

                if (State is DemonAttack.AxeJumpSlam or DemonAttack.BasaltPursuit or DemonAttack.AxePursuit)
                {
                    weaponJumpCooldown = WeaponJumpCooldownTicks;
                }

                ClearWeaponMotion();
            }

            State = DemonAttack.None;
            AttackTimer = 0;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int pauseTicks = NeutralPauseTicks[TierIndex];
                if (phaseTwo)
                {
                    pauseTicks = NeutralPausePhaseTwoTicks[TierIndex];
                }

                int randomTicks = NeutralPauseRandom;
                bool isRealAttack = endedState is not (DemonAttack.None or DemonAttack.Roar or DemonAttack.RunIn or DemonAttack.FetchWeapon or DemonAttack.DesperationEnrage);

                // Defiled Demon performs 2-3 moves with short recovery pauses before taking its long NeutralPause breather.
                // Under 50% HP, Cinder Lob also allows the demon to follow up sooner while the doubled homing cinders are in flight.
                if (Tier == DemonTier.Defiled && isRealAttack)
                {
                    defiledBurstCount++;
                    bool quickPhaseTwoLob = phaseTwo && endedState == DemonAttack.CinderLob && defiledBurstCount <= defiledBurstLimit;

                    if (quickPhaseTwoLob)
                    {
                        pauseTicks = DefiledPhaseTwoLobNextPauseTicks;
                        randomTicks = 10;
                        weaponGroundCooldown = Math.Min(weaponGroundCooldown, DefiledBurstWeaponCooldownTicks);
                    }
                    else if (defiledBurstCount < defiledBurstLimit)
                    {
                        pauseTicks = DefiledBurstPauseTicks;
                        if (InDefiledPhaseThree)
                        {
                            pauseTicks = DefiledBurstPauseDesperationTicks;
                            randomTicks = 8;
                            weaponGroundCooldown = Math.Min(weaponGroundCooldown, DefiledPhaseThreeWeaponCooldownTicks);
                        }
                        else if (phaseTwo)
                        {
                            pauseTicks = DefiledBurstPausePhaseTwoTicks;
                            randomTicks = DefiledBurstPauseRandom;
                            weaponGroundCooldown = Math.Min(weaponGroundCooldown, DefiledBurstWeaponCooldownTicks);
                        }
                        else
                        {
                            randomTicks = DefiledBurstPauseRandom;
                            weaponGroundCooldown = Math.Min(weaponGroundCooldown, DefiledBurstWeaponCooldownTicks);
                        }
                    }
                    else
                    {
                        defiledBurstCount = 0;
                        if (InDefiledPhaseThree)
                        {
                            pauseTicks = DefiledPhaseThreeNeutralPauseTicks;
                            randomTicks = 14;
                            defiledBurstLimit = Main.rand.Next(3, 5);
                            weaponGroundCooldown = Math.Min(weaponGroundCooldown, DefiledPhaseThreeWeaponCooldownTicks);
                        }
                        else if (phaseTwo)
                        {
                            defiledBurstLimit = Main.rand.NextBool(3) ? 2 : 3;
                        }
                        else
                        {
                            defiledBurstLimit = Main.rand.Next(2, 4);
                        }
                    }
                }

                AttackCooldown = pauseTicks + Main.rand.Next(randomTicks + 1);
                NPC.netUpdate = true;
            }
        }

        // Clear only action-owned state; phaseTwo is permanent even when retrieval is interrupted.
        // No weapon projectile exists, so disabling the sweep also removes every possible extra weapon hit.
        void ClearWeaponMotion()
        {
            meleeChainMoves = 0;
            weaponSweepReady = false;
            weaponLaunched = false;
            weaponLanded = false;
            weaponStrikeStarted = false;
            weaponFollowupCancelled = false;
            weaponFollowupDecided = false;
            weaponPickup = false;
            weaponSlide = 0f;
            weaponFootwork = 0f;
            weaponApproachDistance = 0f;
            weaponLaunchVelocity = Vector2.Zero;
            specialStage = 0;
            specialStageTick = 0;
            barrageThrustsDone = 0;
            vaultDiveVelocity = Vector2.Zero;
            NPC.velocity.X = 0f;
        }

        // Keep the authored strike step while scaling only the harmless approach to its locked entry distance.
        internal static float WeaponTravel(DemonBodyRig.Clip clip, int tick, float approachDistance)
        {
            tick = Math.Clamp(tick, 0, clip.Length);
            float travel = clip.Travel[tick];
            if (clip.ApproachStart >= 0 && clip.ApproachEnd > clip.ApproachStart)
            {
                float amount = (tick - clip.ApproachStart) / (float)(clip.ApproachEnd - clip.ApproachStart);
                amount = MathHelper.Clamp(amount, 0f, 1f);
                amount = amount * amount * (3f - 2f * amount);
                travel += (approachDistance - clip.ApproachDistance) * amount;
            }

            return travel;
        }

        // One tick of a ground swing's motion: the clip's own step, the run-up's dying momentum and the tell's shuffle. Walls stop it
        // and a drop of over 3 tiles holds it, but the swing always finishes: a bump in the floor must not delete an attack.
        void MoveWeaponOnGround(DemonBodyRig.Clip clip)
        {
            float current = WeaponTravel(clip, weaponPoseTick, weaponApproachDistance);
            float previous = WeaponTravel(clip, weaponPreviousTick, weaponApproachDistance);
            float step = weaponFacing * (current - previous) * NPC.scale + weaponSlide + weaponFootwork;
            weaponSlide *= 0.86f;

            if (Math.Abs(weaponSlide) < 0.1f)
            {
                weaponSlide = 0f;
            }

            if (step != 0f)
            {
                float leadingX = NPC.Center.X + Math.Sign(step) * NPC.width * 0.5f + step;
                bool hasFloor = TryFindFloor(leadingX, NPC.Bottom.Y - 24f, out float floorY);
                if (!hasFloor || floorY - NPC.Bottom.Y > 48f)
                {
                    step = 0f;
                    weaponSlide = 0f;
                }
            }

            NPC.velocity.X = step;
            Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
        }

        // Axe Pursuit's rising strike owns its clock; landing never starts or extends the uppercut. False = the attack ended.
        bool TickAxePursuit(DemonBodyRig.Clip clip, Player target)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (authority && (!NPC.active || !target.active || target.dead))
            {
                EndAttack();
                return false;
            }

            if (weaponPoseTick <= clip.JumpStart)
            {
                return true;
            }

            if (authority && !weaponLaunched)
            {
                weaponRig.Evaluate("AxeRisingPursuit", clip.JumpStart, "walk_armed", 0f, 0f, false, null);
                Vector2 horns = weaponRig.GetSocket("horns", NPC.Bottom, weaponFacing, NPC.scale, NPC.rotation);
                int clearance = Math.Max(NPC.height, (int)Math.Ceiling(NPC.Bottom.Y - horns.Y + 16f));
                if (!StandingOnFloor() || !IsWeaponFlightClear(NPC.position, weaponLaunchVelocity, PursuitFlightTicks, clearance))
                {
                    EndAttack();
                    return false;
                }

                weaponLaunched = true;
                NPC.velocity = weaponLaunchVelocity;
                NPC.netUpdate = true;
            }

            if (weaponLaunched && !weaponLanded)
            {
                if (authority && AttackTimer > clip.JumpStart + 1 && !StandingOnFloor())
                {
                    float expectedY = weaponLaunchVelocity.Y + NpcGravity * (AttackTimer - clip.JumpStart - 1);
                    expectedY = Math.Min(10f, expectedY);
                    bool wall = NPC.collideX;
                    bool deflected = Math.Abs(NPC.velocity.Y - expectedY) > 0.5f;
                    if (wall || deflected)
                    {
                        EndAttack();
                        return false;
                    }
                }

                NPC.velocity.X = weaponLaunchVelocity.X;
                if (AttackTimer - clip.JumpStart > PursuitFlightTicks)
                {
                    // Wait vertically if tile rounding or a missing floor delays the landing acknowledgement.
                    NPC.velocity.X = 0f;
                }

                if (authority && AttackTimer > clip.JumpStart + 3 && StandingOnFloor())
                {
                    weaponLanded = true;
                    weaponPoseTick = Math.Max(weaponPoseTick, clip.Landing);
                    weaponSweepReady = false;
                    NPC.velocity.X = 0f;
                    NPC.netUpdate = true;
                }
                else if (!weaponLanded && weaponPoseTick >= clip.Landing)
                {
                    // A removed floor cannot stretch the live cut. Hold the finished air pose until landing or bail.
                    weaponPoseTick = clip.Landing - 1;
                }

                if (authority && AttackTimer > clip.JumpStart + WeaponFlightBailTicks)
                {
                    EndAttack();
                    return false;
                }
            }

            if (authority && !weaponStrikeStarted && !weaponLanded && weaponPoseTick >= clip.FirstLive)
            {
                weaponStrikeStarted = true;
                NPC.netUpdate = true;
            }

            return true;
        }

        // Validate the exact ground route and the uppercut's 40px flight before committing.
        // Approach distance is in native pixels; all collision probes use the real scaled world displacement.
        bool TryAxePursuitPath(Player target, out float approachDistance, out Vector2 launch)
        {
            approachDistance = 0f;
            launch = Vector2.Zero;

            if (NPC.scale <= 0f || !StandingOnFloor())
            {
                return false;
            }

            int facing = Math.Sign(target.Center.X - NPC.Center.X);
            if (State == DemonAttack.AxePursuit)
            {
                facing = weaponFacing;
            }

            if (facing == 0)
            {
                return false;
            }

            DemonBodyRig.Clip clip = bodyRig.GetClip("AxeRisingPursuit");
            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            approachDistance = Math.Max(0f, gap / NPC.scale - clip.ApproachStandoff);
            weaponRig.Evaluate("AxeRisingPursuit", 0f, "walk_armed", 0f, 0f, false, null);
            Vector2 horns = weaponRig.GetSocket("horns", NPC.Bottom, facing, NPC.scale, NPC.rotation);
            int height = Math.Max(NPC.height, (int)Math.Ceiling(NPC.Bottom.Y - horns.Y + 16f));
            Vector2 position = NPC.position;

            for (int tick = 1; tick <= clip.JumpStart; tick++)
            {
                float current = WeaponTravel(clip, tick, approachDistance);
                float previous = WeaponTravel(clip, tick - 1, approachDistance);
                Vector2 requested = new Vector2(facing * (current - previous) * NPC.scale, 0f);
                Vector2 permitted = Collision.TileCollision(position, requested, NPC.width, NPC.height);
                position += permitted;
                Vector2 support = Collision.TileCollision(position, new Vector2(0f, 2f), NPC.width, NPC.height);
                Vector2 core = position + new Vector2(NPC.width * 0.5f - 8f, 0f);
                Vector2 coreSupport = Collision.TileCollision(core, new Vector2(0f, 2f), 16, NPC.height);
                Vector2 clearance = position - new Vector2(0f, height - NPC.height);
                if (Math.Abs(permitted.X - requested.X) > 0.1f || support.Y >= 1.9f || coreSupport.Y >= 1.9f
                    || Collision.SolidCollision(clearance, NPC.width, height))
                {
                    return false;
                }
            }

            float landingX = position.X + NPC.width * 0.5f + facing * 40f * NPC.scale;
            if (!TryFindFloor(landingX, target.Bottom.Y - 16f, out float floorY))
            {
                return false;
            }

            float deltaY = floorY - position.Y - NPC.height;
            if (Math.Abs(deltaY) > WeaponTargetHeightTolerance)
            {
                return false;
            }

            launch.X = facing * 40f * NPC.scale / PursuitFlightTicks;
            launch.Y = (deltaY - NpcGravity * PursuitFlightTicks * (PursuitFlightTicks + 1f) * 0.5f) / PursuitFlightTicks;
            return IsWeaponFlightClear(position, launch, PursuitFlightTicks, height);
        }

        bool IsWeaponFlightClear(Vector2 position, Vector2 launch, int duration, int clearanceHeight)
        {
            Vector2 velocity = launch;
            for (int tick = 1; tick <= duration; tick++)
            {
                velocity.Y = Math.Min(10f, velocity.Y + NpcGravity);
                Vector2 permitted = Collision.TileCollision(position, velocity, NPC.width, NPC.height);
                bool wall = Math.Abs(permitted.X - velocity.X) > 0.1f;
                bool floor = permitted.Y < velocity.Y - 0.1f;
                bool ceiling = permitted.Y > velocity.Y + 0.1f;
                if (wall || ceiling || (floor && tick != duration))
                {
                    return false;
                }

                position += permitted;
                Vector2 clearance = position - new Vector2(0f, clearanceHeight - NPC.height);
                if (Collision.SolidCollision(clearance, NPC.width, clearanceHeight))
                {
                    return false;
                }
            }

            Vector2 support = Collision.TileCollision(position, new Vector2(0f, 2f), NPC.width, NPC.height);
            Vector2 core = position + new Vector2(NPC.width * 0.5f - 8f, 0f);
            Vector2 coreSupport = Collision.TileCollision(core, new Vector2(0f, 2f), 16, NPC.height);
            return support.Y < 1.9f && coreSupport.Y < 1.9f;
        }

        // Server picks, clients follow: one tick of any weapon clip. Order: advance the pose → move (leap, pursuit or ground) →
        // poise → cues → end. Timings live in the clips (AuthorCombatPolish.py). Axe: advance 52t tell / 14t live, rise 40 / 14,
        // combo 46 / 14 + 14 with 36 harmless ticks between. Spear: thrust 38 / 15, lance 22 / 15 after its run-in, rise 34 / 15,
        // stabs 36 (30 when chained) / 12. Hammer: breaker 60 / 14, re-entry 49 / 14, leaps 26-44 crouch / 12. Chain: 3 turns then a
        // throw, 72-78 / 14-15. Every live window is under the player's 22t roll.
        void TickWeaponAttack(Player target)
        {
            // Throw back at the captured player even if ordinary aggro changed during retrieval.
            // A dead/disconnected victim falls back to the controller's valid current target.
            if (axeThrowSequence == AxeThrowSequence.Rethrow && axeRepeatTarget >= 0 && axeRepeatTarget < Main.maxPlayers)
            {
                Player repeatTarget = Main.player[axeRepeatTarget];
                if (repeatTarget.active && !repeatTarget.dead)
                {
                    target = repeatTarget;
                }
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            DemonBodyRig.Clip clip = bodyRig.GetClip(WeaponClip);
            weaponPreviousTick = weaponPoseTick;
            weaponPreviousFeet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            weaponSweepReady = true;

            // SpearConsecrate holds the planted spear harmlessly (tick 50, past lastLive=48) while channeling flame pillars.
            bool holdingConsecrate = State == DemonAttack.SpearConsecrate
                && AttackTimer >= SpearConsecrateHoldTick && AttackTimer <= SpearConsecrateHoldEndTick;
            if (holdingConsecrate)
            {
                weaponPoseTick = SpearConsecrateHoldTick;
            }
            else
            {
                weaponPoseTick = Math.Min(weaponPoseTick + 1, clip.Length);
            }

            NPC.velocity.X = 0f;

            // SpearBarrage deliberately skips the roar; each thrust is telegraphed by a crisp white flash 30t before strike.
            bool skipGrowl = State == DemonAttack.SpearBarrage || (State == DemonAttack.SpearDrag && specialStage == 2);
            if (AttackTimer == 1 && !skipGrowl)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.45f });
            }

            // Breakable until two thirds of the tell (a leap: of the crouch), hyper-armored to the last live tick, open after it.
            int commit = clip.FirstLive * 2 / 3;
            if (clip.JumpStart >= 0)
            {
                commit = clip.JumpStart * 2 / 3;
            }
            else if (clip.Release >= 0)
            {
                commit = clip.Release * 2 / 3;
            }

            if (!WeaponLeap && State != DemonAttack.AxePursuit)
            {
                TurnAndShuffle(clip, target, commit, authority);
            }

            // Aimed SpearThrust / SpearLance tracks the player's direction until commit, then locks for fair dodge timing.
            if (AimedSpearThrust && authority && weaponPoseTick <= commit)
            {
                float wantedAim = ComputeSpearThrustAim(target);
                spearThrustAimDegrees = MathHelper.Lerp(spearThrustAimDegrees, wantedAim, 0.28f);
                if (weaponPoseTick % 6 == 0 || weaponPoseTick == commit)
                {
                    NPC.netUpdate = true;
                }
            }

            NPC.direction = weaponFacing;
            NPC.spriteDirection = weaponFacing;

            if (State == DemonAttack.AxePursuit)
            {
                if (!TickAxePursuit(clip, target))
                {
                    return;
                }

                if (weaponPoseTick <= clip.JumpStart)
                {
                    MoveWeaponOnGround(clip);
                }
            }
            else if (WeaponLeap)
            {
                float reach = LeapReach(clip);
                float side = Math.Sign(target.Center.X - NPC.Center.X);
                if (side == 0f)
                {
                    side = weaponFacing;
                }

                float aimFloor = target.Bottom.Y;
                if (TryFindFloor(target.Center.X, target.Bottom.Y - 16f, out float floorY))
                {
                    aimFloor = floorY;
                }

                // The one re-aim at the top leads by most of the fall, so simply running on in a straight line does not beat it.
                // Standing still is unaffected; stopping, turning or rolling under the fall is the answer.
                float leadTicks = LeapLeadTicks;
                if (weaponLaunched && !weaponLanded && !leapRetargeted && NPC.velocity.Y >= 0f)
                {
                    LeapTuning(State, 0f, out _, out float descentGravity, out _);
                    leadTicks = LeapApexLead * LeapTicksRemaining(NPC.velocity.Y, aimFloor - NPC.Bottom.Y, descentGravity);
                }

                float lead = MathHelper.Clamp(target.velocity.X * leadTicks, -LeapMaxLead, LeapMaxLead);
                float aimX = target.Center.X + lead - side * reach;

                // Already inside the weapon's reach: leap on the spot rather than backwards. The chained mace lands so far out that
                // it springs back off the player instead.
                float backLimit = 0f;
                if (clip.DamageShape == "mace")
                {
                    backLimit = MaceLeapMaxBackstep;
                }

                if ((aimX - NPC.Center.X) * side < -backLimit)
                {
                    aimX = NPC.Center.X - side * backLimit;
                }

                if (!TickWeaponLeap(clip, aimX, aimFloor, (int)side, authority))
                {
                    return;
                }
            }
            else
            {
                MoveWeaponOnGround(clip);

                // SpearBarrage adds a sharp forward dash boost during each live thrust window.
                if (State == DemonAttack.SpearBarrage && DemonBodyRig.IsLive(clip, weaponPoseTick))
                {
                    int totalThrusts = phaseTwo ? 4 : 3;
                    float dashBoost = barrageThrustsDone + 1 >= totalThrusts ? 3.8f : 2.4f;
                    float dashStep = weaponFacing * dashBoost;
                    float leadingX = NPC.Center.X + Math.Sign(dashStep) * NPC.width * 0.5f + dashStep;
                    if (TryFindFloor(leadingX, NPC.Bottom.Y - 24f, out float dashFloorY) && dashFloorY - NPC.Bottom.Y <= 48f)
                    {
                        NPC.velocity.X += dashStep;
                        Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                    }
                }
            }

            // SpearCross: transition seamlessly from RitualSweep's +162 deg hold into RitualCross' overhead cleave.
            if (State == DemonAttack.SpearCross && specialStage == 0 && weaponPoseTick >= SpearCrossTransitionTick)
            {
                if (authority)
                {
                    specialStage = 1;
                    weaponPoseTick = 0;
                    weaponPreviousTick = 0;
                    weaponSweepReady = false;
                    NPC.netUpdate = true;
                }

                return;
            }

            // SpearConsecrate: channel black fire down the planted spear, summon 11 Curse pillars spread across ~100 tiles,
            // then immediately rush the player while the ground pillars are boiling and erupting.
            if (State == DemonAttack.SpearConsecrate && AttackTimer >= 42 && AttackTimer <= SpearConsecrateHoldEndTick)
            {
                Poise.AttackCommitted = true;
                Vector2 plantedTip = GetWeaponContact(clip);
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2 spot = plantedTip + new Vector2(Main.rand.NextFloat(-34f, 34f), -Main.rand.NextFloat(2f, 28f));
                        Dust ember = Dust.NewDustPerfect(spot, DustID.Wraith, new Vector2(Main.rand.NextFloat(-1.6f, 1.6f), -Main.rand.NextFloat(2f, 5.5f)), 40, default, Main.rand.NextFloat(1.1f, 1.65f));
                        ember.noGravity = true;
                        ember.noLight = true;
                    }

                    DemonElement.SpawnAccent(DemonTier.Defiled, plantedTip - new Vector2(30f, 14f), 60, 16, new Vector2(0f, -3.5f), 1.3f);
                    DemonElement.SpawnSpark(DemonTier.Defiled, plantedTip, Main.rand.NextVector2Circular(4f, 4f), 1.15f);
                }

                if (AttackTimer == 44 && authority)
                {
                    float arenaCenterX = MathHelper.Lerp(NPC.Center.X, target.Center.X, 0.55f);
                    float stepWidth = (SpearConsecrateArenaHalfSpan * 2f) / (SpearConsecratePillarCount - 1);
                    for (int index = 0; index < SpearConsecratePillarCount; index++)
                    {
                        float jitter = Main.rand.NextFloat(-26f, 26f);
                        float pillarX = arenaCenterX - SpearConsecrateArenaHalfSpan + index * stepWidth + jitter;
                        if (!TryFindFloor(pillarX, target.Bottom.Y - 96f, out float pillarFloorY))
                        {
                            if (!TryFindFloor(pillarX, NPC.Bottom.Y - 96f, out pillarFloorY))
                            {
                                pillarFloorY = Math.Max(NPC.Bottom.Y, target.Bottom.Y);
                            }
                        }

                        Vector2 pillarSpawn = new Vector2(pillarX, pillarFloorY - 12f);
                        float distFromDemon = Math.Abs(pillarX - NPC.Center.X);
                        float delayTicks = MathHelper.Clamp(46f + distFromDemon * 0.045f, 46f, 102f);
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), pillarSpawn, Vector2.Zero,
                            ModContent.ProjectileType<DemonFlamePillar>(), ExpertDamage.Projectile(lobDamage), 0f, Main.myPlayer, delayTicks);
                    }
                }

                if (AttackTimer == SpearConsecrateHoldEndTick && authority)
                {
                    float targetGap = Math.Abs(target.Center.X - NPC.Center.X);
                    bool lineOfSight = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                    if (CanStartDemonGrab(target, lineOfSight) && Main.rand.NextBool(2))
                    {
                        StartAttack(DemonAttack.SpearImpale);
                    }
                    else if (targetGap >= 150f && targetGap <= 840f && SharesFloor(target, MeleeFloorStep))
                    {
                        StartAttack(DemonAttack.SpearDrag);
                    }
                    else if (targetGap <= 320f && SharesFloor(target, MeleeFloorStep))
                    {
                        StartAttack(DemonAttack.SpearSweep);
                    }
                    else
                    {
                        pendingAttack = DemonAttack.SpearLance;
                        StartAttack(DemonAttack.RunIn);
                    }

                    return;
                }
            }

            if (State == DemonAttack.TripleStab && !TickStabChain(ref clip, target, authority))
            {
                return;
            }

            // Chain Cross: with the mace hauled back overhead, the server decides whether the rising cut still has someone in front of it.
            // If not, the cancel clip (the same one up to here) lets the chain drop. Clients wait on the tick before for the answer.
            if (State == DemonAttack.ChainCross && weaponPoseTick >= clip.PlantEnd && !weaponFollowupDecided)
            {
                weaponSweepReady = false;
                if (authority)
                {
                    float forward = (target.Center.X - NPC.Center.X) * weaponFacing;
                    bool inFront = forward >= ChainCrossNear && forward <= ChainCrossFar && SharesFloor(target, MeleeFloorStep);
                    weaponFollowupDecided = true;
                    weaponFollowupCancelled = !inFront;
                    clip = bodyRig.GetClip(WeaponClip);
                    NPC.netUpdate = true;
                }
                else
                {
                    weaponPoseTick = clip.PlantEnd - 1;
                }
            }

            if (weaponPoseTick <= commit && !weaponLaunched)
            {
                Poise.AttackTelegraphing = true;
            }
            else if (weaponPoseTick <= clip.LastLive || weaponPoseTick <= clip.Release)
            {
                Poise.AttackCommitted = true;
            }

            // Between its two cuts Chain Cross is open again.
            if (State == DemonAttack.ChainCross && weaponPoseTick > clip.FirstLive && weaponPoseTick < clip.PlantEnd
                && !DemonBodyRig.IsLive(clip, weaponPoseTick))
            {
                Poise.AttackCommitted = false;
            }

            if (State == DemonAttack.HammerShatter && weaponPoseTick > clip.LastLive)
            {
                if (authority && !phaseTwo)
                {
                    phaseTwo = true;
                    NPC.netUpdate = true;
                }

                int roarTick = weaponPoseTick - clip.LastLive;
                if (roarTick <= RoarTicks)
                {
                    PhaseEntryEffects(roarTick);
                }
            }

            bool newTick = weaponPreviousTick != weaponPoseTick;
            if (State == DemonAttack.SpearBarrage && weaponPoseTick == SpearBarrageWhiteFlashTick && newTick)
            {
                // White flash 30 ticks before RitualThrust's firstLive (38), with a metallic glint (no magic chime, no roar).
                PlaySound(SoundID.NPCHit4 with { Volume = 0.4f, Pitch = 0.65f, PitchVariance = 0.08f });
                if (authority)
                {
                    Vector2 flashSpot = GetWeaponContact(clip);
                    float whiteColor = UsefulFunctions.ColorToFloat(Color.White);
                    Projectile.NewProjectileDirect(NPC.GetSource_FromThis(), flashSpot, Vector2.Zero,
                        ModContent.ProjectileType<TelegraphFlash>(), 0, 0f, Main.myPlayer, whiteColor);
                }
            }
            else if (State != DemonAttack.SpearBarrage && weaponPoseTick == commit && newTick && clip.Grab < 0)
            {
                CommitCue(GetBodySocket("nearGrip"), playMagicChime: false);
            }

            // SpearBarrage final thrust shoots a short piercing wave of black flame off the aimed spear tip.
            if (State == DemonAttack.SpearBarrage && weaponPoseTick == clip.FirstLive + 3 && newTick)
            {
                int totalThrusts = phaseTwo ? 4 : 3;
                if (barrageThrustsDone + 1 >= totalThrusts)
                {
                    Vector2 tipSpot = GetWeaponContact(clip);
                    DemonElement.SpawnBurst(DemonTier.Defiled, tipSpot, 18, 4.5f);
                    PlaySound(SoundID.Item73 with { Volume = 0.75f, Pitch = -0.25f });
                    if (authority)
                    {
                        float aimRadians = MathHelper.ToRadians(spearThrustAimDegrees);
                        Vector2 waveVelocity = new Vector2((float)Math.Cos(aimRadians) * weaponFacing, -(float)Math.Sin(aimRadians)) * 15f;
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), tipSpot, waveVelocity,
                            ModContent.ProjectileType<DemonSpearWave>(), ExpertDamage.Projectile(lobDamage), 0f, Main.myPlayer, DemonSpearWave.ModeLanceWave);
                    }
                }
            }

            // SpearDrag rip-up uppercut throws a fan of black-and-gold blight dust and dirt at strike peak.
            if (State == DemonAttack.SpearDrag && specialStage == 2 && weaponPoseTick == clip.FirstLive + 3 && newTick && !Main.dedServ)
            {
                Vector2 ripSpot = GetWeaponContact(clip);
                SpawnDirtBurst(new Vector2(ripSpot.X, NPC.Bottom.Y), 0.9f);
                for (int i = 0; i < 24; i++)
                {
                    Vector2 velocity = new Vector2(weaponFacing * Main.rand.NextFloat(3f, 8.5f), -Main.rand.NextFloat(2.5f, 8f));
                    Dust flame = Dust.NewDustPerfect(ripSpot, DustID.Wraith, velocity, 45, default, Main.rand.NextFloat(1.05f, 1.55f));
                    flame.noGravity = true;
                    flame.noLight = true;
                }

                for (int i = 0; i < 14; i++)
                {
                    Vector2 velocity = new Vector2(weaponFacing * Main.rand.NextFloat(4f, 10f), -Main.rand.NextFloat(3f, 9f));
                    Dust spark = Dust.NewDustPerfect(ripSpot, DustID.YellowTorch, velocity, 10, Color.White, Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }
            }

            bool live = DemonBodyRig.IsLive(clip, weaponPoseTick);
            bool wasLive = DemonBodyRig.IsLive(clip, weaponPreviousTick);
            if (live && !wasLive)
            {
                PlayWeaponSwipeSound(0.85f);
                if (clip.DamageShape == "mace")
                {
                    PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 1f, Pitch = -0.1f });
                }
            }

            // One swish each time the wheeling mace comes round the front. They close up and climb: the last one is the warning.
            if (clip.Whooshes != null && newTick)
            {
                int turn = Array.IndexOf(clip.Whooshes, weaponPoseTick);
                if (turn >= 0)
                {
                    PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 0.55f + 0.15f * turn, Pitch = -0.6f + 0.18f * turn, MaxInstances = 4 });
                }
            }

            if (clip.Cuts != null && newTick && authority)
            {
                foreach (int[] cut in clip.Cuts)
                {
                    if (weaponPoseTick == cut[0])
                    {
                        SpawnWhiteArc(cut[1] - cut[0] + 1, cut[2]);
                    }
                }
            }

            if (clip.Impacts != null && newTick && Array.IndexOf(clip.Impacts, weaponPoseTick) >= 0)
            {
                WeaponImpact(clip);
            }

            if (weaponLanded && !weaponLandingCuePlayed)
            {
                // A slam lands on its weapon; the rising pursuit only lands on its feet.
                weaponLandingCuePlayed = true;
                if (WeaponLeap)
                {
                    WeaponImpact(clip);
                }
                else
                {
                    SpawnDirtBurst(NPC.Bottom, 0.5f);
                    PlaySound(SoundID.DeerclopsStep with { Volume = 0.8f });
                }
            }

            if (State == DemonAttack.AxeReclaim && weaponPoseTick == 1)
            {
                SpawnDirtBurst(NPC.Bottom, 0.6f);
                PlaySlamSound(NPC.Bottom);
            }

            if (weaponPoseTick == clip.Release && newTick)
            {
                PlayWeaponSwipeSound(0.95f, 0.08f);
                if (authority)
                {
                    ThrowWeapon(clip, target);
                }
            }

            if (weaponPoseTick == clip.Grab && newTick)
            {
                PlaySound(SoundID.Item7 with { Pitch = -0.2f, Volume = 0.8f });
                SpawnDirtBurst(new Vector2(GetWeaponContact(clip).X, NPC.Bottom.Y), 0.4f);
                if (authority)
                {
                    TakeWeaponBack();
                }
            }

            // SpearBarrage: each thrust runs on an exact 90-tick cadence (tell + dash-thrust + brief easing recovery).
            if (State == DemonAttack.SpearBarrage && weaponPoseTick >= SpearBarrageCycleTicks)
            {
                int totalThrusts = phaseTwo ? 4 : 3;
                if (barrageThrustsDone + 1 < totalThrusts)
                {
                    if (authority)
                    {
                        barrageThrustsDone++;
                        weaponPoseTick = 0;
                        weaponPreviousTick = 0;
                        weaponSweepReady = false;
                        FaceTowards(target.Center.X);
                        weaponFacing = NPC.direction;
                        spearThrustAimDegrees = ComputeSpearThrustAim(target);
                        NPC.netUpdate = true;
                    }

                    return;
                }
            }

            bool blockMidChain = (State == DemonAttack.SpearCross && specialStage == 0)
                || State is DemonAttack.SpearBarrage or DemonAttack.SpearConsecrate;
            if (authority && !blockMidChain && TryMeleeFollowup(target, clip))
            {
                return;
            }

            if (!authority || weaponPoseTick < clip.Length)
            {
                return;
            }

            // What a throw leads into. Everything else goes back to neutral.
            if (State == DemonAttack.FetchWeapon && axeThrowSequence == AxeThrowSequence.Retrieve && !weaponAway)
            {
                axeThrowSequence = AxeThrowSequence.Rethrow;
                StartAttack(DemonAttack.AxeCast);
                return;
            }

            if (State == DemonAttack.AxeCast && weaponAway)
            {
                if (phaseTwo && Tier == DemonTier.Oolacile && axeThrowSequence == AxeThrowSequence.None)
                {
                    axeThrowSequence = AxeThrowSequence.Grab;
                    axeRepeatTarget = NPC.target;
                    StartAttack(DemonAttack.AxeGrab);
                }
                else
                {
                    axeThrowSequence = AxeThrowSequence.None;
                    axeRepeatTarget = -1;
                    StartAttack(DemonAttack.AxeReclaim);
                }

                return;
            }

            if (State == DemonAttack.SpearCast && weaponAway)
            {
                float targetGap = Math.Abs(target.Center.X - NPC.Center.X);
                bool recallImmediately = targetGap > 440f || (phaseTwo && !Main.rand.NextBool(3));
                if (recallImmediately)
                {
                    StartAttack(DemonAttack.SpearRecall);
                }
                else
                {
                    pendingAttack = DemonAttack.Breath;
                    StartAttack(DemonAttack.RunIn);
                }

                return;
            }

            EndAttack();
        }

        // During a tell it keeps turning to the player until the commit flash, and takes small steps so the swing's reach fits the
        // gap. Between a combo's cuts it may turn again. A clip that starts with the blade in the ground turns only once it is out.
        void TurnAndShuffle(DemonBodyRig.Clip clip, Player target, int commit, bool authority)
        {
            bool bladePlanted = (State == DemonAttack.TripleStab && stabsDone > 0) || State == DemonAttack.AxeReclaim;
            bool inTell = weaponPoseTick <= commit && clip.Grab < 0;
            if (bladePlanted && weaponPoseTick < 14)
            {
                inTell = false;
            }

            bool betweenCuts = weaponPoseTick >= clip.RefaceStart && weaponPoseTick <= clip.RefaceEnd && clip.RefaceStart >= 0;
            float toTarget = target.Center.X - NPC.Center.X;

            if (authority && (inTell || betweenCuts) && toTarget * weaponFacing < -TurnMargin)
            {
                weaponFacing = -weaponFacing;
                weaponSlide = 0f;
                NPC.netUpdate = true;
            }

            float wantedStep = 0f;
            if (inTell && State != DemonAttack.HammerReentry && MeleeBand(State, out float near, out float far))
            {
                float offset = toTarget * weaponFacing - MathHelper.Lerp(near, far, 0.5f);
                if (Math.Abs(offset) > 20f)
                {
                    wantedStep = MathHelper.Clamp(offset * 0.05f, -TellStepSpeed, TellStepSpeed);
                }
            }

            // Ease in and out, and let the walk cycle show through the legs by as much as it is really moving.
            float forwardStep = MathHelper.Lerp(weaponFootwork * weaponFacing, wantedStep, 0.2f);
            if (Math.Abs(forwardStep) < 0.05f)
            {
                forwardStep = 0f;
            }

            if (weaponSlide * weaponFacing < -1.5f)
            {
                EmitKickDust();
            }

            weaponFootwork = forwardStep * weaponFacing;
            float legSpeed = Math.Abs(forwardStep) + Math.Abs(weaponSlide);
            weaponLegBlend = MathHelper.Lerp(weaponLegBlend, MathHelper.Clamp(legSpeed / 1.2f, 0f, 1f), 0.25f);

            if (weaponPoseTick > commit + 4 && !betweenCuts)
            {
                weaponLegBlend = 0f;
            }
        }

        // Triple Stab: with the spear in the ground, the server decides whether there is another one in it. In reach and in front →
        // the chained clip, which starts with the blade planted. Otherwise the same clip plays on: pull out, stand down.
        // Clients wait on PlantEnd for the answer. False = this tick's clip has been replaced.
        bool TickStabChain(ref DemonBodyRig.Clip clip, Player target, bool authority)
        {
            if (weaponPoseTick < clip.PlantEnd || weaponFollowupDecided)
            {
                return true;
            }

            if (!authority)
            {
                weaponPoseTick = clip.PlantEnd;
                return true;
            }

            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            bool inReach = gap <= 330f && SharesFloor(target, MeleeFloorStep);
            NPC.netUpdate = true;

            if (stabsDone + 1 < StabCount && inReach)
            {
                stabsDone++;
                weaponPoseTick = 0;
                weaponPreviousTick = 0;
                weaponSweepReady = false;
                return false;
            }

            weaponFollowupDecided = true;
            return true;
        }

        // ------------------------------------------------------------------------------------------------ tracked leaps

        // How each leap flies: launch speed up, gravity multiplier on the way down, and the cap on horizontal speed.
        // The high slams hang and then drop (2.2x gravity); the ordinary leap is low and quick; a reclaim only has to arrive.
        void LeapTuning(DemonAttack attack, float gap, out float upSpeed, out float descentGravity, out float maxSpeed)
        {
            upSpeed = 8.6f;
            descentGravity = 2.2f;
            maxSpeed = 11.5f;

            if (attack == DemonAttack.Leap)
            {
                upSpeed = MathHelper.Lerp(6f, 7.4f, MathHelper.Clamp((gap - 150f) / 350f, 0f, 1f));
                descentGravity = 1.5f;
                maxSpeed = 11f;

                // The spear comes down 70px nearer the body than the axe does, so T2 has to cover that ground itself.
                if (Tier == DemonTier.Defiled)
                {
                    maxSpeed = 13.5f;
                }
                else if (Tier == DemonTier.Ancient)
                {
                    upSpeed = Math.Max(upSpeed, 6.8f);
                    maxSpeed = 13f;
                }
            }
            else if (attack == DemonAttack.BasaltPursuit)
            {
                // The big one: ten tiles up, a long hang, then it drops like a rock.
                upSpeed = 9.6f;
                descentGravity = 2.5f;
                maxSpeed = 12.5f;
            }
            else if (attack == DemonAttack.AxeReclaim)
            {
                upSpeed = MathHelper.Lerp(6.6f, 9.4f, MathHelper.Clamp((gap - 120f) / 480f, 0f, 1f));
                descentGravity = 1.6f;
                maxSpeed = 14f;
            }
        }

        // Ticks until a fall from here reaches deltaY px below (negative = above) the current feet. Same order as the engine: AI adds
        // the extra pull once it is falling, gravity is added after AI, then it moves. Fall speed caps at 10.
        static int LeapTicksRemaining(float velocityY, float deltaY, float descentGravity)
        {
            float height = 0f;
            int ticks = 1;

            for (; ticks < WeaponFlightBailTicks; ticks++)
            {
                if (velocityY >= 0f)
                {
                    velocityY += NpcGravity * (descentGravity - 1f);
                }

                velocityY = Math.Min(10f, velocityY + NpcGravity);
                height += velocityY;

                if (velocityY > 0f && height >= deltaY)
                {
                    break;
                }
            }

            return ticks;
        }

        // Server-only. Solve a ballistic launch whose airtime ends on the aim's floor. A higher floor gets a higher jump.
        void LaunchLeap(float aimX, float aimFloor)
        {
            LeapTuning(State, Math.Abs(aimX - NPC.Center.X), out float upSpeed, out float descentGravity, out float maxSpeed);
            float climb = NPC.Bottom.Y - aimFloor + 32f;
            float neededSpeed = (float)Math.Sqrt(Math.Max(0f, 2f * NpcGravity * climb));
            upSpeed = MathHelper.Clamp(neededSpeed, upSpeed, 12f);

            leapTakeoffTick = AttackTimer;
            leapAirTicks = LeapTicksRemaining(-upSpeed, aimFloor - NPC.Bottom.Y, descentGravity);
            leapRetargeted = false;
            weaponLaunchVelocity.X = MathHelper.Clamp((aimX - NPC.Center.X) / leapAirTicks, -maxSpeed, maxSpeed);
            weaponLaunchVelocity.Y = -upSpeed;
            weaponLaunched = true;
            NPC.velocity = weaponLaunchVelocity;
            NPC.netUpdate = true;
        }

        // Every airborne tick, on every machine. The server steers; clients fly the synced horizontal speed.
        void SteerLeap(float aimX, float aimFloor, int side, bool authority)
        {
            LeapTuning(State, 0f, out _, out float descentGravity, out float maxSpeed);

            if (NPC.velocity.Y < 0f)
            {
                if (authority)
                {
                    int remaining = Math.Max(6, leapAirTicks - (AttackTimer - leapTakeoffTick));
                    float wanted = MathHelper.Clamp((aimX - NPC.Center.X) / remaining, -maxSpeed, maxSpeed);
                    weaponLaunchVelocity.X = MathHelper.Lerp(weaponLaunchVelocity.X, wanted, LeapAscentSteering);

                    if ((AttackTimer - leapTakeoffTick) % 6 == 0)
                    {
                        NPC.netUpdate = true;
                    }
                }
            }
            else
            {
                // Top of the arc: one full re-aim (and turn), then the line is locked all the way down.
                if (authority && !leapRetargeted)
                {
                    leapRetargeted = true;
                    int remaining = LeapTicksRemaining(NPC.velocity.Y, aimFloor - NPC.Bottom.Y, descentGravity);
                    leapAirTicks = AttackTimer - leapTakeoffTick + remaining;
                    weaponLaunchVelocity.X = MathHelper.Clamp((aimX - NPC.Center.X) / remaining, -maxSpeed, maxSpeed);
                    weaponFacing = side;
                    NPC.netUpdate = true;
                }

                NPC.velocity.Y += NpcGravity * (descentGravity - 1f);
            }

            NPC.velocity.X = weaponLaunchVelocity.X;
        }

        // The damage shape whose middle is the part that meets the ground: a head without its haft, or whatever the clip swings.
        static string ContactShape(DemonBodyRig.Clip clip)
        {
            return clip.DamageShape switch
            {
                "axe_haft" => "axe",
                "hammer_haft" => "hammer",
                _ => clip.DamageShape
            };
        }

        // px from the feet to where this leap's weapon comes down: the axe/hammer/mace head's middle, or 40px up the shaft from the spear's
        // point, so the point itself lands past a player who is backing off.
        float LeapReach(DemonBodyRig.Clip clip)
        {
            weaponRig.Evaluate(WeaponClip, clip.Landing, "walk_armed", 0f, 0f, false, null);
            Vector2 contact = weaponRig.GetWeaponPoint(ContactShape(clip), false, Vector2.Zero, -1, NPC.scale, 0f);
            float reach = Math.Abs(contact.X);
            if (Tier == DemonTier.Defiled)
            {
                reach -= 40f;
            }

            return reach;
        }

        // A clip with a jump in it: crouch → launch → the authored rise stretched over the real airtime → strike → recovery on the floor.
        // Downward cuts start LeapStrikeLeadTicks before touchdown; a falling thrust starts at the apex and holds until it lands.
        // False = the attack ended.
        bool TickWeaponLeap(DemonBodyRig.Clip clip, float aimX, float aimFloor, int side, bool authority)
        {
            if (!weaponLaunched)
            {
                if (weaponPoseTick <= clip.JumpStart)
                {
                    return true;
                }

                if (!authority)
                {
                    weaponPoseTick = clip.JumpStart;
                    return true;
                }

                weaponFacing = side;
                LaunchLeap(aimX, aimFloor);
            }

            if (weaponLanded)
            {
                return true;
            }

            // Read the footing before steering: SteerLeap's extra fall speed would make a standing demon look like a falling one.
            int flightTicks = AttackTimer - leapTakeoffTick;
            bool landed = flightTicks > 4 && NPC.velocity.Y >= 0f && StandingOnFloor();
            if (flightTicks > 0 && !landed)
            {
                SteerLeap(aimX, aimFloor, side, authority);
            }

            if (flightTicks == 1)
            {
                PlaySound(SoundID.Item32 with { Volume = 0.8f, Pitch = -0.5f });
                SpawnDirtBurst(NPC.Bottom, 0.4f);
            }

            if (authority && landed)
            {
                weaponLanded = true;
                NPC.velocity.X = 0f;
                NPC.netUpdate = true;

                if (weaponStrikeStarted)
                {
                    weaponPoseTick = Math.Max(weaponPoseTick, clip.Landing);
                }
                else
                {
                    // Caught early by a ledge: the cut still comes, from the floor, with all of its wind-up showing.
                    weaponStrikeStarted = true;
                    weaponPoseTick = clip.FirstLive;
                }

                return true;
            }

            if (authority && !weaponStrikeStarted && NPC.velocity.Y >= 0f && (clip.StrikeAtApex || LandsWithin(LeapStrikeLeadTicks)))
            {
                weaponStrikeStarted = true;
                weaponPoseTick = clip.FirstLive;
                NPC.netUpdate = true;
            }

            if (!weaponStrikeStarted)
            {
                int strikeLead = LeapStrikeLeadTicks;
                if (clip.StrikeAtApex)
                {
                    strikeLead = leapAirTicks / 2;
                }

                float risen = flightTicks / (float)Math.Max(1, leapAirTicks - strikeLead);
                int riseLength = clip.FirstLive - 1 - clip.JumpStart;
                weaponPoseTick = clip.JumpStart + (int)(MathHelper.Clamp(risen, 0f, 1f) * riseLength);
            }
            else if (clip.PoseHold >= 0)
            {
                weaponPoseTick = Math.Min(weaponPoseTick, clip.PoseHold);
            }
            else
            {
                // The floor went away under it: hold the finished, harmless cut instead of a live one.
                weaponPoseTick = Math.Min(weaponPoseTick, clip.LastLive + 1);
            }

            if (authority && flightTicks > WeaponFlightBailTicks)
            {
                EndAttack();
                return false;
            }

            return true;
        }

        // Will this fall touch down in the next few ticks? Walks the real collider along the real fall; sloped tiles, which
        // TileCollision lets through, are caught by the floor scan.
        bool LandsWithin(int ticks)
        {
            LeapTuning(State, 0f, out _, out float descentGravity, out _);
            Vector2 position = NPC.position;
            Vector2 velocity = NPC.velocity;

            for (int ahead = 1; ahead <= ticks; ahead++)
            {
                velocity.Y = Math.Min(10f, velocity.Y + NpcGravity * descentGravity);
                Vector2 permitted = Collision.TileCollision(position, velocity, NPC.width, NPC.height);
                if (permitted.Y < velocity.Y - 0.05f)
                {
                    return true;
                }

                position += permitted;
                float centerX = position.X + NPC.width * 0.5f;
                if (TryFindFloor(centerX, position.Y + NPC.height - 24f, out float floorY) && position.Y + NPC.height >= floorY)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------------------------------------ run-in

        // Sprint at the player until the pending move can reach them. Breakable the whole way. Gives up after RunInMaxTicks, or half
        // a second without sight, and then only pauses briefly before choosing again.
        void TickRunIn(Player target)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Poise.AttackTelegraphing = true;

            float speed = RunSpeeds[TierIndex];
            if (InDefiledPhaseThree)
            {
                speed = DefiledPhaseThreeRunSpeed;
            }
            else if (phaseTwo)
            {
                speed = RunSpeedsPhaseTwo[TierIndex];
            }

            int maxRunTicks = InDefiledPhaseThree ? DefiledPhaseThreeRunInMaxTicks : RunInMaxTicks;

            if (AttackTimer == 1)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.55f, Pitch = 0.15f });
            }

            tsorcRevampAIs.FighterAI(NPC, speed, 0.2f, canTeleport: false, lavaJumping: true, canDodgeroll: false, canPounce: false);

            if (!authority || !StandingOnFloor() || NPC.velocity.Y < 0f)
            {
                if (authority && AttackTimer > maxRunTicks * 2)
                {
                    GiveUpRunIn();
                }

                return;
            }

            float startGap = 230f; // breath range for the unarmed follow-up to Spear Cast
            if (pendingAttack == DemonAttack.SpearLance)
            {
                startGap = 285f;
            }
            else if (MeleeBand(pendingAttack, out float near, out float far))
            {
                startGap = MathHelper.Lerp(near, far, 0.75f);
            }

            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            if (gap <= startGap && SharesFloor(target, MeleeFloorStep) && noSightTicks == 0)
            {
                StartAttack(pendingAttack);
                return;
            }

            if (AttackTimer > maxRunTicks || noSightTicks > RunInBlindTicks)
            {
                // A breath still reaches from where it got to; a swing would not.
                if (pendingAttack == DemonAttack.Breath && noSightTicks == 0 && NPC.Distance(target.Center) <= BreathMaxRange)
                {
                    StartAttack(DemonAttack.Breath);
                    return;
                }

                GiveUpRunIn();
            }
        }

        void GiveUpRunIn()
        {
            EndAttack();
            AttackCooldown = 20;
        }

        // ------------------------------------------------------------------------------------------------ thrown weapon

        // Server-only, on the release tick. The throw starts exactly where the hand last held the weapon and ends in the pose its owner
        // will take it back from, with the blade on the spot where the player is standing now.
        void ThrowWeapon(DemonBodyRig.Clip clip, Player target)
        {
            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            string shape = ThrownShape;
            weaponRig.Evaluate(WeaponClip, clip.Release - 1, "walk_armed", 0f, 0f, false, null);
            Vector2 start = weaponRig.GetWeaponPoint(shape, false, feet, weaponFacing, NPC.scale, 0f);
            weaponRig.GetWeaponGrip(feet, weaponFacing, NPC.scale, 0f, out float startDegrees);

            GetPlantedPose(out Vector2 center, out Vector2 tip, out float plantDegrees);
            float bladeX = target.Center.X;
            float reach = ThrowMinGap * 0.8f;
            if ((bladeX - NPC.Center.X) * weaponFacing < reach)
            {
                bladeX = NPC.Center.X + weaponFacing * reach;
            }

            if (!TryFindFloor(bladeX, target.Bottom.Y - 16f, out float floorY))
            {
                floorY = NPC.Bottom.Y;
            }

            // Both offsets are (forward, down) from the owner's feet; only the part of the weapon that bites lands on bladeX.
            Vector2 plant = new Vector2(bladeX - weaponFacing * (tip.X - center.X), floorY + center.Y);
            float throwSpeed = ThrowSpeed;
            int minFlightTicks = ThrowMinTicks;
            int maxFlightTicks = ThrowMaxTicks;
            if (Tier == DemonTier.Defiled)
            {
                throwSpeed = SpearThrowSpeed;
                minFlightTicks = SpearThrowMinTicks;
                maxFlightTicks = SpearThrowMaxTicks;
            }

            float flightTicks = MathHelper.Clamp((int)(Vector2.Distance(start, plant) / throwSpeed), minFlightTicks, maxFlightTicks);

            int index = Projectile.NewProjectile(NPC.GetSource_FromAI(), start, Vector2.Zero, ModContent.ProjectileType<DemonThrownWeapon>(),
                ExpertDamage.Projectile(thrownWeaponDamage), 5f, Main.myPlayer, NPC.whoAmI, (float)Tier, flightTicks);
            if (index < 0 || index >= Main.maxProjectiles)
            {
                return;
            }

            ((DemonThrownWeapon)Main.projectile[index].ModProjectile).Launch(start, startDegrees, plant, plantDegrees, floorY, weaponFacing);
            weaponAway = true;
            NPC.netUpdate = true;
        }

        string ThrownShape
        {
            get
            {
                if (Tier == DemonTier.Defiled)
                {
                    return "spear_sweep";
                }

                return "axe";
            }
        }

        // Texture-space centre the thrown weapon turns about (the middle of its damage shape).
        internal Vector2 ThrownWeaponOrigin(string shape)
        {
            return weaponRig.WeaponPivot + weaponRig.GetShapeOffset(shape, false);
        }

        // How the weapon sits in the ground, taken from the first held frame of the clip that pulls it out: the middle and the biting
        // end of the blade as (px in front of the feet, px below them), and its angle.
        void GetPlantedPose(out Vector2 center, out Vector2 tip, out float degrees)
        {
            string clipName = "AxeReclaim";
            float tick = 0f;
            if (Tier == DemonTier.Defiled)
            {
                clipName = "SpearPickup";
                tick = bodyRig.GetClip(clipName).Grab;
            }

            weaponRig.Evaluate(clipName, tick, "walk_armed", 0f, 0f, false, null);
            center = weaponRig.GetWeaponPoint(ThrownShape, false, Vector2.Zero, -1, NPC.scale, 0f);
            tip = center;
            if (Tier == DemonTier.Defiled)
            {
                tip = weaponRig.GetWeaponPoint(ThrownShape, true, Vector2.Zero, -1, NPC.scale, 0f);
            }

            // The art faces left, so forward is -X.
            center.X = -center.X;
            tip.X = -tip.X;
            weaponRig.GetWeaponGrip(Vector2.Zero, -1, NPC.scale, 0f, out degrees);
        }

        DemonThrownWeapon FindThrownWeapon()
        {
            int thrownType = ModContent.ProjectileType<DemonThrownWeapon>();

            foreach (Projectile projectile in Main.ActiveProjectiles)
            {
                if (projectile.type == thrownType && (int)projectile.ai[0] == NPC.whoAmI)
                {
                    return (DemonThrownWeapon)projectile.ModProjectile;
                }
            }

            return null;
        }

        // Where its feet must be, facing the way it threw, for the pick-up pose's hand to meet the planted handle.
        float PickupStandX(DemonThrownWeapon weapon)
        {
            GetPlantedPose(out Vector2 center, out _, out _);
            return weapon.Projectile.Center.X - weapon.Facing * center.X;
        }

        // Server-only: the projectile goes, and from this tick the rig draws the weapon again.
        void TakeWeaponBack()
        {
            DemonThrownWeapon weapon = FindThrownWeapon();
            if (weapon != null)
            {
                weapon.Projectile.Kill();
            }

            weaponAway = false;
            NPC.netUpdate = true;
        }

        // Phase 2, T1. Reads the planted axe for a beat, crouches, leaps so its hand comes down on the haft, and the AxeReclaim clip
        // tears it out of the ground into the rising cut. Landing too far off falls back to walking over.
        void TickAxeReclaim(Player target)
        {
            if (!weaponAway)
            {
                TickWeaponAttack(target);
                return;
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            DemonThrownWeapon weapon = FindThrownWeapon();
            Poise.AttackTelegraphing = true;

            if (weapon == null)
            {
                NPC.velocity.X *= 0.85f;
                if (authority && AttackTimer > 30)
                {
                    TakeWeaponBack();
                    EndAttack();
                }

                return;
            }

            float standX = PickupStandX(weapon);

            if (!weaponLaunched)
            {
                NPC.velocity.X *= 0.85f;
                FaceTowards(weapon.Projectile.Center.X);
                weaponFacing = NPC.direction;

                // AttackTimer restarts once, when the axe has stood long enough to be noticed; from there it is the crouch.
                if (!weaponFollowupDecided)
                {
                    if (authority && weapon.PlantedTicks >= ReclaimReadTicks && StandingOnFloor())
                    {
                        weaponFollowupDecided = true;
                        AttackTimer = 0;
                        NPC.netUpdate = true;
                    }

                    return;
                }

                EmitKickDust();
                if (authority && AttackTimer >= ReclaimCrouchTicks)
                {
                    LaunchLeap(standX, weapon.FloorY);
                }

                return;
            }

            Poise.AttackCommitted = true;
            NPC.direction = weaponFacing;
            NPC.spriteDirection = weaponFacing;
            int flightTicks = AttackTimer - leapTakeoffTick;
            if (flightTicks == 1)
            {
                PlaySound(SoundID.Item32 with { Volume = 0.8f, Pitch = -0.5f });
                SpawnDirtBurst(NPC.Bottom, 0.4f);
            }

            bool landed = flightTicks > 4 && NPC.velocity.Y >= 0f && StandingOnFloor();
            if (!landed)
            {
                SteerLeap(standX, weapon.FloorY, weapon.Facing, authority);
            }

            if (!authority)
            {
                return;
            }

            if (!landed && flightTicks <= WeaponFlightBailTicks)
            {
                return;
            }

            float miss = standX - NPC.Center.X;
            if (!landed || Math.Abs(miss) > 48f)
            {
                StartAttack(DemonAttack.FetchWeapon);
                return;
            }

            BeginReclaimCut(weapon, miss);
        }

        // Server-only. Hand on the haft: swap to the clip with the axe in it. The last few px are slid off over the pull.
        void BeginReclaimCut(DemonThrownWeapon weapon, float miss)
        {
            int facing = weapon.Facing;
            StartAttack(DemonAttack.AxeReclaim);
            weaponFacing = facing;
            weaponPoseTick = 0;
            weaponSweepReady = false;
            weaponLandingCuePlayed = true;
            weaponSlide = miss * 0.14f; // a 0.86 decay sums to 1 / 0.14
            TakeWeaponBack();
        }

        // Walk back to a planted weapon. T2 picks it up and stops there; T1 goes straight into the reclaim cut. If it cannot get there
        // in FetchMaxTicks the weapon burns away and re-forms in the hand, so no terrain can leave it unarmed.
        void TickFetchWeapon(Player target)
        {
            if (weaponPickup)
            {
                TickWeaponAttack(target);
                return;
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Poise.AttackTelegraphing = true;
            DemonThrownWeapon weapon = FindThrownWeapon();
            bool lost = weapon == null && AttackTimer > 20;
            int maximumTicks = FetchMaxTicks;
            if (axeThrowSequence == AxeThrowSequence.Retrieve)
            {
                maximumTicks = 180;
            }

            if (lost || AttackTimer > maximumTicks)
            {
                NPC.velocity.X *= 0.85f;
                EmitBurst(CastHand, 24, 4f);
                PlaySound(SoundID.Item20 with { Volume = 0.7f, Pitch = -0.4f });
                if (authority)
                {
                    TakeWeaponBack();
                    EndAttack();
                }

                return;
            }

            if (weapon == null || !weapon.Planted)
            {
                NPC.velocity.X *= 0.85f;
                return;
            }

            // FighterAI only knows how to walk at players, so this is its own short ground run: accelerate, step up, hop a wall.
            float delta = PickupStandX(weapon) - NPC.Center.X;
            float runSpeed = RunSpeeds[TierIndex];
            if (axeThrowSequence == AxeThrowSequence.Retrieve)
            {
                runSpeed = AxeGrabRunSpeed;
            }

            float wantedSpeed = Math.Sign(delta) * Math.Min(runSpeed, Math.Abs(delta) * 0.12f + 0.6f);
            NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, wantedSpeed, 0.15f);
            NPC.direction = Math.Sign(delta);
            if (NPC.direction == 0)
            {
                NPC.direction = weapon.Facing;
            }

            NPC.spriteDirection = NPC.direction;
            Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);

            bool grounded = StandingOnFloor();
            if (NPC.collideX && grounded && authority)
            {
                NPC.velocity.Y = -7f;
                NPC.netUpdate = true;
            }

            // The blade's floor and the one it stands on can differ by a hillside; the clip hides that better than never arriving.
            bool level = Math.Abs(weapon.FloorY - NPC.Bottom.Y) <= 80f;
            if (!authority || !grounded || !level || Math.Abs(delta) > 10f)
            {
                return;
            }

            if (Tier == DemonTier.Oolacile && axeThrowSequence != AxeThrowSequence.Retrieve)
            {
                BeginReclaimCut(weapon, delta);
                return;
            }

            weaponPickup = true;
            weaponFacing = weapon.Facing;
            weaponPoseTick = 0;
            weaponSlide = delta * 0.14f;
            NPC.netUpdate = true;
        }

        // ------------------------------------------------------------------------------------------------ new Defiled attacks

        // #2 Scraping Spear Charge ("Flaying Rush"): drop spear into dirt -> sprint leaving 60t black-and-gold Blight clouds -> rip-up uppercut.
        void TickSpearDrag(Player target)
        {
            if (specialStage == 2)
            {
                TickWeaponAttack(target);
                return;
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            specialStageTick++;

            if (specialStage == 0)
            {
                int commitTick = SpearDragTellTicks * 2 / 3;
                Poise.AttackTelegraphing = specialStageTick <= commitTick;
                Poise.AttackCommitted = !Poise.AttackTelegraphing;
                NPC.velocity.X *= 0.84f;

                if (authority && specialStageTick <= commitTick)
                {
                    int before = weaponFacing;
                    FaceTowards(target.Center.X);
                    weaponFacing = NPC.direction;
                    if (before != weaponFacing)
                    {
                        NPC.netUpdate = true;
                    }
                }

                NPC.direction = weaponFacing;
                NPC.spriteDirection = weaponFacing;

                if (specialStageTick == 1)
                {
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.65f, Pitch = -0.2f });
                }

                if (specialStageTick == commitTick)
                {
                    CommitCue(GetBodySocket("nearGrip"), playMagicChime: false);
                }

                if (!Main.dedServ)
                {
                    EmitKickDust();
                    Vector2 tipSpot = new Vector2(NPC.Center.X - weaponFacing * 48f, NPC.Bottom.Y - 6f);
                    for (int i = 0; i < 2; i++)
                    {
                        Dust boil = Dust.NewDustPerfect(tipSpot + Main.rand.NextVector2Circular(12f, 6f), DustID.Wraith,
                            new Vector2(-weaponFacing * Main.rand.NextFloat(0.5f, 2f), -Main.rand.NextFloat(1f, 3f)), 50, default, Main.rand.NextFloat(1f, 1.45f));
                        boil.noGravity = true;
                        boil.noLight = true;
                    }

                    DemonElement.SpawnBreathAccent(DemonTier.Defiled, tipSpot - new Vector2(10f, 10f), 20, 12, new Vector2(0f, -2f), 1.15f);
                }

                if (authority && specialStageTick >= SpearDragTellTicks)
                {
                    specialStage = 1;
                    specialStageTick = 0;
                    NPC.netUpdate = true;
                }

                return;
            }

            // Stage 1: full-speed scraping sprint leaving 60-tick black-and-gold Blight clouds along the floor.
            Poise.AttackCommitted = true;
            NPC.direction = weaponFacing;
            NPC.spriteDirection = weaponFacing;
            float speed = SpearDragSprintSpeed;
            if (phaseTwo || desperationTriggered)
            {
                speed = SpearDragDesperationSpeed;
            }

            float step = weaponFacing * speed;
            float leadingX = NPC.Center.X + weaponFacing * (NPC.width * 0.5f + 12f) + step;
            bool hasFloorAhead = TryFindFloor(leadingX, NPC.Bottom.Y - 24f, out float aheadFloorY) && aheadFloorY - NPC.Bottom.Y <= 48f;

            if (hasFloorAhead)
            {
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, step, 0.35f);
                Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
            }
            else
            {
                NPC.velocity.X = 0f;
            }

            // Scrape tip world position: trailing slightly beside/ahead of feet on the ground.
            Vector2 scrapeFloor = new Vector2(NPC.Center.X - weaponFacing * 28f, NPC.Bottom.Y - 14f);
            if (specialStageTick % 4 == 1 && authority)
            {
                Projectile.NewProjectile(NPC.GetSource_FromAI(), scrapeFloor, Vector2.Zero,
                    ModContent.ProjectileType<DemonBlightCloud>(), 0, 0f, Main.myPlayer);
            }

            if (specialStageTick % 8 == 0)
            {
                PlaySound(SoundID.Item34 with { Volume = 0.45f, Pitch = -0.35f, MaxInstances = 4 });
            }

            if (!Main.dedServ)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector2 sparkVel = new Vector2(-weaponFacing * Main.rand.NextFloat(2f, 5.5f), -Main.rand.NextFloat(1.5f, 4.5f));
                    Dust flame = Dust.NewDustPerfect(scrapeFloor + Main.rand.NextVector2Circular(12f, 6f), DustID.Wraith, sparkVel, 50, default, Main.rand.NextFloat(1.05f, 1.55f));
                    flame.noGravity = true;
                    flame.noLight = true;
                }

                DemonElement.SpawnBreathAccent(DemonTier.Defiled, scrapeFloor - new Vector2(12f, 8f), 24, 14, new Vector2(-weaponFacing * 2f, -2.5f), 1.3f);
            }

            float forwardGap = (target.Center.X - NPC.Center.X) * weaponFacing;
            bool closeEnough = specialStageTick >= SpearDragMinSprintTicks && forwardGap <= 215f && forwardGap >= -60f;
            bool blocked = !hasFloorAhead || NPC.collideX;
            if (authority && (closeEnough || blocked || specialStageTick >= SpearDragMaxSprintTicks))
            {
                specialStage = 2;
                specialStageTick = 0;
                weaponPoseTick = 0;
                weaponPreviousTick = 0;
                weaponSweepReady = false;
                NPC.velocity.X = 0f;
                NPC.netUpdate = true;
            }
        }

        // #5 Pole-Vault Plunge: plant spear -> high vault -> 22t mid-air aim hang -> 19 px/t missile dive -> cursed floor shockwaves.
        void TickVaultPlunge(Player target)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            specialStageTick++;
            NPC.direction = weaponFacing;
            NPC.spriteDirection = weaponFacing;

            if (specialStage == 0)
            {
                int commitTick = VaultTellTicks * 2 / 3;
                Poise.AttackTelegraphing = specialStageTick <= commitTick;
                Poise.AttackCommitted = !Poise.AttackTelegraphing;
                NPC.velocity.X *= 0.8f;

                if (authority && specialStageTick <= commitTick)
                {
                    FaceTowards(target.Center.X);
                    weaponFacing = NPC.direction;
                }

                if (specialStageTick == 1)
                {
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.55f, Pitch = 0.1f });
                }

                if (specialStageTick == commitTick)
                {
                    CommitCue(GetBodySocket("nearGrip"), playMagicChime: false);
                }

                EmitKickDust();

                if (authority && specialStageTick >= VaultTellTicks)
                {
                    float horizontalSpeed = MathHelper.Clamp((target.Center.X - NPC.Center.X) / 42f, -8.5f, 8.5f);
                    weaponLaunchVelocity = new Vector2(horizontalSpeed, VaultLaunchSpeedY);
                    NPC.velocity = weaponLaunchVelocity;
                    specialStage = 1;
                    specialStageTick = 0;
                    PlaySound(SoundID.Item32 with { Volume = 0.9f, Pitch = -0.3f });
                    SpawnDirtBurst(NPC.Bottom, 0.7f);
                    NPC.netUpdate = true;
                }

                return;
            }

            if (specialStage == 1)
            {
                Poise.AttackCommitted = true;
                if (authority)
                {
                    float wantedX = MathHelper.Clamp((target.Center.X - NPC.Center.X) / 34f, -9f, 9f);
                    weaponLaunchVelocity.X = MathHelper.Lerp(weaponLaunchVelocity.X, wantedX, 0.08f);
                }

                NPC.velocity.X = weaponLaunchVelocity.X;
                if (authority && (NPC.velocity.Y >= -0.4f || specialStageTick >= 44))
                {
                    FaceTowards(target.Center.X);
                    weaponFacing = NPC.direction;
                    Vector2 toTarget = target.Center - NPC.Center;
                    float forward = Math.Max(20f, toTarget.X * weaponFacing);
                    spearThrustAimDegrees = MathHelper.Clamp(MathHelper.ToDegrees((float)Math.Atan2(-toTarget.Y, forward)), -82f, -25f);
                    specialStage = 2;
                    specialStageTick = 0;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (specialStage == 2)
            {
                // Mid-air apex hang: counteracts gravity directly without leaving noGravity stuck on interrupts.
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.82f;
                NPC.velocity.Y = -NpcGravity;

                if (authority && specialStageTick <= 14)
                {
                    FaceTowards(target.Center.X);
                    weaponFacing = NPC.direction;
                    Vector2 toTarget = target.Center - NPC.Center;
                    float forward = Math.Max(20f, toTarget.X * weaponFacing);
                    float wantedAim = MathHelper.Clamp(MathHelper.ToDegrees((float)Math.Atan2(-toTarget.Y, forward)), -82f, -25f);
                    spearThrustAimDegrees = MathHelper.Lerp(spearThrustAimDegrees, wantedAim, 0.35f);
                    if (specialStageTick % 4 == 0)
                    {
                        NPC.netUpdate = true;
                    }
                }

                if (specialStageTick == 12)
                {
                    CommitCue(GetBodySocket("nearGrip"), playMagicChime: false);
                }

                if (!Main.dedServ)
                {
                    Vector2 grip = GetBodySocket("nearGrip");
                    float aimRad = MathHelper.ToRadians(spearThrustAimDegrees);
                    Vector2 dir = new Vector2((float)Math.Cos(aimRad) * weaponFacing, -(float)Math.Sin(aimRad));
                    Vector2 tip = grip + dir * 180f;
                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 spot = Vector2.Lerp(grip, tip, Main.rand.NextFloat());
                        Dust flame = Dust.NewDustPerfect(spot + Main.rand.NextVector2Circular(8f, 8f), DustID.Wraith, dir * 3f, 45, default, Main.rand.NextFloat(1.05f, 1.55f));
                        flame.noGravity = true;
                        flame.noLight = true;
                    }

                    DemonElement.SpawnSpark(DemonTier.Defiled, tip, Main.rand.NextVector2Circular(2.6f, 2.6f), 1.1f);
                }

                if (authority && specialStageTick >= VaultHangTicks)
                {
                    float aimRad = MathHelper.ToRadians(spearThrustAimDegrees);
                    Vector2 diveDirection = new Vector2((float)Math.Cos(aimRad) * weaponFacing, -(float)Math.Sin(aimRad));
                    vaultDiveVelocity = diveDirection * VaultDiveSpeed;
                    NPC.velocity = vaultDiveVelocity;
                    specialStage = 3;
                    specialStageTick = 0;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (specialStage == 3)
            {
                if (specialStageTick == 1)
                {
                    PlayWeaponSwipeSound(0.95f, -0.08f);
                }

                Poise.AttackCommitted = true;
                NPC.velocity = vaultDiveVelocity;

                if (!Main.dedServ)
                {
                    Vector2 grip = GetBodySocket("nearGrip");
                    Vector2 dir = vaultDiveVelocity.SafeNormalize(Vector2.UnitY);
                    DemonElement.SpawnTrail(DemonTier.Defiled, grip + dir * 165f, vaultDiveVelocity, 10f, 5, 1f);
                }

                bool landed = specialStageTick > 3 && (StandingOnFloor() || NPC.collideY || NPC.collideX);
                if (authority && (landed || specialStageTick >= 60))
                {
                    NPC.velocity = Vector2.Zero;
                    specialStage = 4;
                    specialStageTick = 0;
                    weaponPoseTick = 58;
                    NPC.netUpdate = true;

                    Vector2 slamFloor = NPC.Bottom;
                    PlaySlamSound(slamFloor);
                    SpawnDirtBurst(slamFloor, 1.4f);
                    DemonElement.SpawnBurst(DemonTier.Defiled, slamFloor - new Vector2(0f, 18f), 34, 6.5f);
                    if (!Main.dedServ)
                    {
                        UsefulFunctions.ScreenShake(slamFloor, 8f, 18, 5f, 950f);
                    }

                    // Dual low floor-hugging cursed shockwaves rolling left and right from the crater.
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), slamFloor - new Vector2(20f, 18f), Vector2.Zero,
                        ModContent.ProjectileType<DemonSpearWave>(), ExpertDamage.Projectile(lobDamage), 0f, Main.myPlayer, DemonSpearWave.ModeGroundWave, -1f);
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), slamFloor + new Vector2(20f, -18f), Vector2.Zero,
                        ModContent.ProjectileType<DemonSpearWave>(), ExpertDamage.Projectile(lobDamage), 0f, Main.myPlayer, DemonSpearWave.ModeGroundWave, 1f);
                }

                return;
            }

            // Stage 4: open recovery wrenching the spear out of the impact crater.
            NPC.velocity.X *= 0.85f;
            weaponPoseTick = Math.Min(107, 58 + specialStageTick);
            if (authority && specialStageTick >= 46)
            {
                EndAttack();
            }
        }

        // #6 Phase-2 Cursed Spear Recall: raises CastHand, yanks the planted spear horizontally back through the air, then chains into SpearSweep.
        void TickSpearRecall(Player target)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            DemonThrownWeapon weapon = FindThrownWeapon();
            NPC.velocity.X *= 0.84f;

            if (weapon == null)
            {
                if (authority && AttackTimer > 12)
                {
                    TakeWeaponBack();
                    EndAttack();
                }

                return;
            }

            if (AttackTimer <= SpearRecallTellTicks)
            {
                Poise.AttackTelegraphing = AttackTimer <= SpearRecallTellTicks * 2 / 3;
                Poise.AttackCommitted = !Poise.AttackTelegraphing;
                FaceTowards(weapon.Projectile.Center.X);
                weaponFacing = NPC.direction;

                if (AttackTimer == 1)
                {
                    PlaySound(SoundID.Item103 with { Volume = 0.65f, Pitch = -0.35f });
                }

                if (AttackTimer == 18)
                {
                    CommitCue(CastHand);
                }

                if (!Main.dedServ)
                {
                    Vector2 toHand = (CastHand - weapon.Projectile.Center).SafeNormalize(Vector2.Zero);
                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 spot = Vector2.Lerp(weapon.Projectile.Center, CastHand, Main.rand.NextFloat(0f, 0.7f));
                        Dust pull = Dust.NewDustPerfect(spot + Main.rand.NextVector2Circular(12f, 12f), DustID.Wraith, toHand * Main.rand.NextFloat(4f, 8f), 45, default, Main.rand.NextFloat(1f, 1.45f));
                        pull.noGravity = true;
                        pull.noLight = true;
                    }

                    DemonElement.SpawnSpark(DemonTier.Defiled, weapon.Projectile.Center, toHand * 7f, 1.1f);
                }

                return;
            }

            Poise.AttackCommitted = true;
            if (AttackTimer == SpearRecallTellTicks + 1 && authority)
            {
                weapon.BeginRecall(NPC.Center);
            }

            int recallTimeout = SpearRecallTellTicks + Math.Max(48, weapon.RecallTicks + 14);
            if (authority && (weapon.RecallArrived || AttackTimer >= recallTimeout))
            {
                TakeWeaponBack();
                PlaySound(SoundID.Item7 with { Volume = 0.9f, Pitch = -0.25f });
                DemonElement.SpawnBurst(DemonTier.Defiled, GetBodySocket("nearGrip"), 22, 4.5f);
                FaceTowards(target.Center.X);

                float gap = Math.Abs(target.Center.X - NPC.Center.X);
                bool canChainSweep = gap <= 360f && SharesFloor(target, MeleeFloorStep)
                    && Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                if (canChainSweep)
                {
                    StartAttack(DemonAttack.SpearSweep);
                }
                else
                {
                    EndAttack();
                }
            }
        }

        // #8 One-time Desperation Enrage (<28% HP): uses non-generic ominous-creature2 sound and launches straight into SpearImpale or SpearDrag.
        void TickDesperationEnrage(Player target, bool lineOfSight)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Poise.AttackCommitted = true;
            NPC.velocity.X *= 0.8f;
            FaceTowards(target.Center.X);
            weaponFacing = NPC.direction;

            if (AttackTimer == 1)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/ominous-creature2") with { Volume = 0.85f, Pitch = -0.15f });
                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(NPC.Center, 7f, 24, 6f, 1100f);
                }
            }

            if (!Main.dedServ)
            {
                float progress = AttackTimer / (float)DesperationEnrageTicks;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(26f + progress * 90f, 26f + progress * 90f);
                    Dust flame = Dust.NewDustPerfect(NPC.Center + offset, DustID.Wraith, offset.SafeNormalize(Vector2.UnitY) * 3.5f, 45, default, Main.rand.NextFloat(1.1f, 1.6f));
                    flame.noGravity = true;
                    flame.noLight = true;
                }

                DemonElement.SpawnBreathAccent(DemonTier.Defiled, CastHand - new Vector2(30f, 10f), 60, 24, new Vector2(0f, -3.5f), 1.35f);
                DemonElement.SpawnSpark(DemonTier.Defiled, CastHand + Main.rand.NextVector2Circular(24f, 18f), Main.rand.NextVector2Circular(4f, 4f), 1.1f);
                Lighting.AddLight(NPC.Center, DemonElement.BreathLightColor(DemonTier.Defiled) * (0.5f + progress));
            }

            if (authority && AttackTimer >= DesperationEnrageTicks)
            {
                grabCooldown = 0;
                if (CanStartDemonGrab(target, lineOfSight))
                {
                    StartAttack(DemonAttack.SpearImpale);
                }
                else
                {
                    StartAttack(DemonAttack.SpearDrag);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ swing presentation

        // Server-only. The white crescent is the damage window: it starts and ends with it and rides the drawn blade.
        void SpawnWhiteArc(int liveTicks, int cutDirection)
        {
            float radius = 196f; // grip to the axe's far edge, measured from the art
            Color darkColor = new Color(120, 124, 134);
            Color bodyColor = new Color(214, 218, 226);
            if (Tier == DemonTier.Defiled)
            {
                radius = 205f;   // grip to the ritual spear's tip
                darkColor = new Color(70, 26, 58);
                bodyColor = new Color(224, 178, 214);
            }
            else if (Tier == DemonTier.Ancient)
            {
                radius = 167f;   // and to the hammer's
            }

            VanillaSwordArcSettings settings = new VanillaSwordArcSettings
            {
                Texture = VanillaSwordArcTexture.NightsEdge,
                Easing = VanillaSwordArcEasing.Linear,
                Duration = liveTicks,
                SweepAngle = -cutDirection * weaponFacing * MathHelper.Pi,
                Radius = radius * NPC.scale,
                Opacity = 0.62f,
                FadeInFraction = 0.12f,
                FadeOutFraction = 0.25f,
                AfterimageLag = MathHelper.PiOver4,
                AfterimageOpacity = 0.35f,
                BodyOpacity = 0.6f,
                CoreOpacity = 0.4f,
                DrawTipSparkle = false,
                TintWithWorldLighting = true,
                DarkColor = darkColor,
                BodyColor = bodyColor,
                CoreColor = Color.White,
                DustType = -1,
                DustCount = 0,
                TrackPuppetBlade = true,
                EnableCollision = false,
            };

            VanillaSwordArc.SpawnForNPC(NPC.GetSource_FromAI(), NPC, 0, 0f, Main.myPlayer, settings, Vector2.Zero, hostile: false);
        }

        public bool TryGetSwordArcBlade(out Vector2 pivot, out Vector2 direction, out float progress)
        {
            pivot = NPC.Center;
            direction = Vector2.UnitX * NPC.spriteDirection;
            progress = 0f;

            if (!WeaponAttacking)
            {
                return false;
            }

            DemonBodyRig.Clip clip = bodyRig.GetClip(WeaponClip);
            if (clip.Cuts == null)
            {
                return false;
            }

            foreach (int[] cut in clip.Cuts)
            {
                if (weaponPoseTick < cut[0] || weaponPoseTick > cut[1])
                {
                    continue;
                }

                ResolveBodyPose();
                pivot = bodyRig.GetWeaponGrip(NPC.Bottom + new Vector2(0f, NPC.gfxOffY), NPC.spriteDirection, NPC.scale, NPC.rotation, out float degrees);

                // 0 degrees points forward and positive lifts the blade, before mirroring.
                float radians = MathHelper.ToRadians(degrees);
                direction = new Vector2((float)Math.Cos(radians) * NPC.spriteDirection, -(float)Math.Sin(radians));
                progress = (weaponPoseTick - cut[0]) / (float)Math.Max(1, cut[1] - cut[0]);
                return true;
            }

            return false;
        }

        DemonBodyRig.SpearAimMode CurrentSpearAimMode
        {
            get
            {
                if (AimedSpearThrust)
                {
                    return DemonBodyRig.SpearAimMode.Thrust;
                }

                if (State == DemonAttack.VaultPlunge && specialStage is 2 or 3)
                {
                    return DemonBodyRig.SpearAimMode.Plunge;
                }

                if (State == DemonAttack.SpearDrag && specialStage is 0 or 1)
                {
                    return DemonBodyRig.SpearAimMode.Drag;
                }

                return DemonBodyRig.SpearAimMode.None;
            }
        }

        float CurrentSpearAimValue
        {
            get
            {
                if (State == DemonAttack.SpearDrag && specialStage == 0)
                {
                    return MathHelper.Clamp(specialStageTick / (float)SpearDragTellTicks, 0f, 1f);
                }

                if (State == DemonAttack.SpearDrag && specialStage == 1)
                {
                    return 1f;
                }

                return spearThrustAimDegrees;
            }
        }

        // World position of the part of the weapon that meets the ground in the current pose.
        Vector2 GetWeaponContact(DemonBodyRig.Clip clip)
        {
            bool farEnd = Tier == DemonTier.Defiled;
            weaponRig.Evaluate(WeaponClip, weaponPoseTick, "walk_armed", 0f, 0f, false, null, CurrentSpearAimMode, CurrentSpearAimValue);
            return weaponRig.GetWeaponPoint(ContactShape(clip), farEnd, NPC.Bottom + new Vector2(0f, NPC.gfxOffY), weaponFacing, NPC.scale, NPC.rotation);
        }

        // Blade into the floor: dirt thrown up from the blade itself, Owl Father's slam and a short shake. The stone hammer also throws a
        // plume: 12 tiles high from a swing, 20 from Basalt Pursuit and the blow that breaks it. The mace's is a small one.
        void WeaponImpact(DemonBodyRig.Clip clip)
        {
            float contactX = GetWeaponContact(clip).X;
            float floorY = NPC.Bottom.Y;
            if (TryFindFloor(contactX, NPC.Bottom.Y - 40f, out float foundY) && Math.Abs(foundY - NPC.Bottom.Y) < 64f)
            {
                floorY = foundY;
            }

            Vector2 contact = new Vector2(contactX, floorY);

            // SpearCross overhead cleave impact: spawn server-authoritative black-flame ground burst doing 20 Blight stacks.
            if (State == DemonAttack.SpearCross && specialStage == 1 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectile(NPC.GetSource_FromAI(), contact - new Vector2(0f, 38f), Vector2.Zero,
                    ModContent.ProjectileType<DemonBlightBurst>(), ExpertDamage.Projectile(lobDamage), 0f, Main.myPlayer);
            }

            if (Main.dedServ)
            {
                return;
            }
            float strength = 1f;
            float shake = 4f;
            if (Tier == DemonTier.Defiled && !WeaponLeap)
            {
                strength = 0.6f;
                shake = 2.5f;
            }

            if (Tier == DemonTier.Ancient)
            {
                bool heaviest = State is DemonAttack.BasaltPursuit or DemonAttack.HammerShatter;
                plumePoint = contact;
                plumeTick = 0;
                plumeHeight = 190f;
                plumeHalfWidth = 115f;
                shake = 7f;
                strength = 1.3f;

                if (heaviest)
                {
                    plumeHeight = 320f;
                    plumeHalfWidth = 175f;
                    shake = 12f;
                    strength = 2f;
                }
                else if (clip.DamageShape == "mace")
                {
                    plumeHeight = 110f;
                    plumeHalfWidth = 75f;
                    shake = 5f;
                    strength = 1f;
                }
            }

            SpawnDirtBurst(contact, strength);
            PlaySlamSound(contact);
            UsefulFunctions.ScreenShake(contact, shake, 14, 5f, 900f);
        }

        // One tick of a dirt plume, on clients: a fountain of earth, narrow at the foot and spreading at the top, whose head climbs fast and
        // slows. It is laid along its whole height, so it stands there at once and then rains back. Per tick: one mote of earth for every
        // 9px of height (35 / 21 / 12), a quarter as many stones racing out of it, 3 puffs left hanging. Max scale 1.7 x 1.2 spawn jitter.
        void TickPlume()
        {
            float progress = (plumeTick + 1) / (float)PlumeTicks;
            float top = plumeHeight * (float)Math.Sin(progress * MathHelper.PiOver2);
            float lift = MathHelper.Lerp(5f, 1.2f, progress);
            int earthCount = (int)(plumeHeight / 9f);
            plumeTick++;

            for (int i = 0; i < earthCount; i++)
            {
                // Two rolls averaged: most of it goes up the middle.
                float side = (Main.rand.NextFloat(-1f, 1f) + Main.rand.NextFloat(-1f, 1f)) * 0.5f;
                float height = Main.rand.NextFloat(0.02f, 1f);
                float reach = plumeHalfWidth * MathHelper.Lerp(0.25f, 1f, height);
                Vector2 spot = plumePoint + new Vector2(side * reach, -top * height * (1f - 0.4f * side * side) - 2f);
                if (Collision.SolidCollision(spot - Vector2.One, 2, 2))
                {
                    continue;
                }

                int dustType = DustID.Dirt;
                if (i % 4 == 0)
                {
                    dustType = DustID.Stone;
                }

                Vector2 velocity = new Vector2(side * MathHelper.Lerp(0.8f, 4f, height), -lift * Main.rand.NextFloat(0.6f, 1.1f));
                Dust earth = Dust.NewDustPerfect(spot, dustType, velocity, 10, default, Main.rand.NextFloat(1.15f, 1.7f));
                earth.noGravity = false;
            }

            for (int i = 0; i < earthCount / 4; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-4.5f, 4.5f), -Main.rand.NextFloat(4f, 8.5f) * (1.1f - 0.5f * progress));
                Dust stone = Dust.NewDustPerfect(plumePoint + new Vector2(Main.rand.NextFloat(-0.25f, 0.25f) * plumeHalfWidth, -4f), DustID.Stone, velocity, 0, default, Main.rand.NextFloat(0.65f, 1f));
                stone.noGravity = false;
            }

            for (int i = 0; i < 3; i++)
            {
                float height = Main.rand.NextFloat(0.1f, 0.9f);
                Vector2 spot = plumePoint + new Vector2(Main.rand.NextFloat(-0.8f, 0.8f) * plumeHalfWidth * height, -top * height);
                Dust hanging = Dust.NewDustPerfect(spot, DustID.Smoke, new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), -Main.rand.NextFloat(0.2f, 1.2f)), 120, new Color(112, 92, 70), Main.rand.NextFloat(0.65f, 0.9f));
                hanging.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                hanging.noGravity = true;
                hanging.noLight = true;
            }
        }

        internal static void PlaySlamSound(Vector2 position)
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/HollowKnight/false_knight_land_1st_time") with { Volume = 0.42f, Pitch = 0.18f }, position);
            }
        }

        // Earth thrown up from a floor point: clods that arc over and fall back, fast grit, and low dust rolling out to both sides.
        // strength 1 = 36 + 20 + 14 motes. Max scale 1.6 x 1.2 spawn jitter. Client only.
        internal static void SpawnDirtBurst(Vector2 floorPoint, float strength)
        {
            if (Main.dedServ)
            {
                return;
            }

            int clods = (int)(36 * strength);
            for (int i = 0; i < clods; i++)
            {
                int dustType = DustID.Dirt;
                if (i % 3 == 0)
                {
                    dustType = DustID.Stone;
                }

                Vector2 spot = floorPoint + new Vector2(Main.rand.NextFloat(-34f, 34f), -Main.rand.NextFloat(0f, 6f));
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3.6f, 3.6f), -Main.rand.NextFloat(1.8f, 6f));
                Dust clod = Dust.NewDustPerfect(spot, dustType, velocity, 20, default, Main.rand.NextFloat(1.05f, 1.6f));
                clod.noGravity = false;
            }

            int grit = (int)(20 * strength);
            for (int i = 0; i < grit; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-5.5f, 5.5f), -Main.rand.NextFloat(3f, 7.5f));
                Dust chip = Dust.NewDustPerfect(floorPoint + new Vector2(Main.rand.NextFloat(-18f, 18f), -3f), DustID.Stone, velocity, 0, default, Main.rand.NextFloat(0.6f, 0.95f));
                chip.noGravity = false;
            }

            int haze = (int)(14 * strength);
            for (int i = 0; i < haze; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3.4f, 3.4f), -Main.rand.NextFloat(0.2f, 1.4f));
                Dust cloud = Dust.NewDustPerfect(floorPoint + new Vector2(Main.rand.NextFloat(-30f, 30f), -6f), DustID.Smoke, velocity, 140, new Color(112, 92, 70), Main.rand.NextFloat(0.6f, 0.85f));
                cloud.fadeIn = Main.rand.NextFloat(1.35f, 1.7f);
                cloud.noGravity = true;
                cloud.noLight = true;
            }
        }

        // Dirt scraped forward off the feet as it digs in before a leap.
        void EmitKickDust()
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 spot = NPC.BottomLeft + new Vector2(Main.rand.NextFloat(NPC.width), -4f);
                Vector2 velocity = new Vector2(NPC.direction * Main.rand.NextFloat(1f, 3.4f), -Main.rand.NextFloat(0.6f, 2.4f));
                Dust kick = Dust.NewDustPerfect(spot, DustID.Dirt, velocity, 30, default, Main.rand.NextFloat(1f, 1.4f));
                kick.noGravity = false;
            }
        }

        public override bool ModifyCollisionData(Rectangle victimHitbox, ref int immunityCooldownSlot,
            ref MultipliableFloat damageMultiplier, ref Rectangle npcHitbox)
        {
            // The body is harmless even during a swing. Only the painted, live weapon can restore a collision rectangle.
            npcHitbox = Rectangle.Empty;
            bool dragLive = State == DemonAttack.SpearDrag && specialStage == 1;
            bool plungeLive = State == DemonAttack.VaultPlunge && specialStage == 3;
            bool liveWeaponState = WeaponAttacking || dragLive || plungeLive;
            if (!liveWeaponState || Poise.StaggerTimer > 0)
            {
                return false;
            }

            DemonBodyRig.Clip clip = bodyRig.GetClip(WeaponClip);
            bool forceLive = dragLive || plungeLive;
            if ((!forceLive && !DemonBodyRig.IsLive(clip, weaponPoseTick))
                || !Collision.CanHitLine(NPC.Center, 1, 1, victimHitbox.Center.ToVector2(), 1, 1))
            {
                return false;
            }

            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            int evalTick = weaponPoseTick;
            if (dragLive)
            {
                evalTick = 34;
            }
            else if (plungeLive)
            {
                evalTick = 52;
            }

            int previousTick = evalTick;
            Vector2 previousFeet = feet;
            if (!forceLive && weaponSweepReady && Vector2.DistanceSquared(feet, weaponPreviousFeet) < 32f * 32f)
            {
                previousTick = weaponPreviousTick;
                previousFeet = weaponPreviousFeet;
            }

            if (weaponRig.HitsWeapon(WeaponClip, evalTick, previousTick, feet, previousFeet,
                weaponFacing, NPC.scale, NPC.rotation, victimHitbox, CurrentSpearAimMode, CurrentSpearAimValue, forceLive))
            {
                // Keep the ordinary NPC hurt event for blade hits, so roll immunity and tier status still run once.
                npcHitbox = victimHitbox;
            }

            return false;
        }

        int GrabCooldownForTier()
        {
            if (InDefiledPhaseThree)
            {
                return DefiledPhaseThreeGrabCooldownTicks;
            }

            if (Tier == DemonTier.Defiled)
            {
                return DefiledGrabCooldownTicks;
            }

            return GrabCooldownTicks;
        }

        // Both signatures use an existing weapon/hand. A locked low leap crosses the target in <22t; recovery is always 60t.
        protected bool CanStartDemonGrab(Player target, bool lineOfSight)
        {
            float gap = Math.Abs(target.Center.X - NPC.Center.X);
            float minimum = 110f;
            float maximum = 430f;
            bool phaseOk = phaseTwo;
            if (Tier == DemonTier.Defiled)
            {
                minimum = 130f;
                maximum = 560f;
                phaseOk = true;
            }

            return phaseOk && grabCooldown == 0 && !weaponAway && lineOfSight && StandingOnFloor()
                && gap >= minimum && gap <= maximum && SharesFloor(target, MeleeFloorStep) && !HasWeaponHazard(false);
        }

        void SetGrabStage(DemonGrabStage stage)
        {
            grabStage = stage;
            grabStageTick = 0;
            NPC.netUpdate = true;
        }

        internal string GrabGlowPart
        {
            get
            {
                if (!GrabActive || grabStage == DemonGrabStage.Recovery)
                {
                    return null;
                }

                if (State == DemonAttack.AxeGrab)
                {
                    return "NearArm";
                }

                return State == DemonAttack.SpearImpale ? "WeaponFront" : "FarHand";
            }
        }

        internal bool GrabActive => State is DemonAttack.DeathsGrasp or DemonAttack.SpearImpale or DemonAttack.AxeGrab;
        internal bool HasGrabVictim => GrabActive && grabStage == DemonGrabStage.Hold && grabVictim >= 0;
        internal int GrabVictimIndex => grabVictim;

        Vector2 GetGrabContact()
        {
            ResolveBodyPose();
            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            if (State == DemonAttack.SpearImpale)
            {
                Vector2 grip = bodyRig.GetSocket("nearGrip", feet, grabFacing, NPC.scale, NPC.rotation);
                Vector2 tip = bodyRig.GetWeaponPoint("spear_sweep", true, feet, grabFacing, NPC.scale, NPC.rotation);
                return Vector2.Lerp(grip, tip, 0.82f);
            }

            if (State == DemonAttack.AxeGrab)
            {
                return bodyRig.GetSocket("nearGrip", feet, grabFacing, NPC.scale, NPC.rotation);
            }

            string socket = "castHand";
            if (grabStage == DemonGrabStage.Hold)
            {
                socket = "farGrip";
            }

            return bodyRig.GetSocket(socket, feet, grabFacing, NPC.scale, NPC.rotation);
        }

        internal void HandleDemonGrabRequest(int playerIndex, int sequence)
        {
            bool live = grabStage == DemonGrabStage.Lunge
                || (grabStage == DemonGrabStage.Recovery && grabStageTick <= 8 && !grabReleased);
            if (Main.netMode == NetmodeID.MultiplayerClient || !GrabActive || !live || sequence != grabSequence
                || grabVictim >= 0 || playerIndex < 0 || playerIndex >= Main.maxPlayers)
            {
                return;
            }

            Player victim = Main.player[playerIndex];
            Rectangle allowed = grabContactSweep;
            allowed.Inflate(32, 24);
            if (!victim.active || victim.dead || !allowed.Intersects(victim.Hitbox)
                || !Collision.CanHitLine(GetGrabContact(), 1, 1, victim.Center, 1, 1)
                || !Collision.CanHitLine(NPC.Center, 1, 1, victim.Center, 1, 1))
            {
                return;
            }

            tsorcRevampPlayer heldPlayer = victim.GetModPlayer<tsorcRevampPlayer>();
            if (heldPlayer.ImpaleFreezeTimer > 0 || heldPlayer.isDodging)
            {
                return;
            }

            // The owning client checked the unsynced immune flag before requesting this. Singleplayer checks it here too.
            if (Main.netMode == NetmodeID.SinglePlayer && victim.immune)
            {
                return;
            }

            grabVictim = playerIndex;
            if (State == DemonAttack.AxeGrab)
            {
                axeRepeatTarget = playerIndex;
            }

            NPC.velocity.X = 0f;
            grabBlockedTicks = 0;
            SetGrabStage(DemonGrabStage.Hold);
            if (State == DemonAttack.SpearImpale)
            {
                SpawnGrabDamage(victim, DefiledGrabDamage);
            }
        }

        void SpawnGrabDamage(Player victim, int expertDamage)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            int projectile = Projectile.NewProjectile(NPC.GetSource_FromAI(), victim.Center, Vector2.Zero,
                ModContent.ProjectileType<DemonGrabDamage>(), ExpertDamage.Projectile(expertDamage), 0f, Main.myPlayer,
                NPC.whoAmI, victim.whoAmI, expertDamage);
            tsorcGlobalProjectile.SetDefenseTraits(projectile, AttackDefenseTraits.BypassesActiveShield);
        }

        void ReleaseGrab(bool thrown)
        {
            if (grabVictim >= 0 && grabVictim < Main.maxPlayers)
            {
                Player victim = Main.player[grabVictim];
                tsorcRevampPlayer heldPlayer = victim.GetModPlayer<tsorcRevampPlayer>();
                heldPlayer.ImpaleFreezeTimer = 0;
                heldPlayer.ImpaleDrawRotation = 0f;
                if (thrown && victim.active && !victim.dead)
                {
                    // Apply a bounded velocity; the normal player collider stops the throw against floors and walls.
                    victim.velocity = grabThrowVelocity;
                    if (State == DemonAttack.AxeGrab)
                    {
                        victim.velocity = Collision.TileCollision(victim.position, grabThrowVelocity, victim.width, victim.height);
                    }

                    victim.fallStart = (int)(victim.position.Y / 16f);
                    victim.fallStart2 = victim.fallStart;
                }
            }

            grabReleaseSeen = true;
        }

        // Grab timeline shared across the family. The server owns every stage and damage spawn; each victim owns roll detection.
        protected void TickDemonGrab(Player target)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            bool spear = State == DemonAttack.SpearImpale;
            bool axe = State == DemonAttack.AxeGrab;
            int tellTicks = GrabTellTicks;
            int lungeTicks = AncientGrabLungeTicks;
            if (spear)
            {
                lungeTicks = SpearGrabLungeTicks;
            }
            else if (axe)
            {
                tellTicks = AxeGrabTellTicks;
                lungeTicks = AxeGrabDashTicks;
            }

            grabStageTick++;
            NPC.direction = grabFacing;
            NPC.spriteDirection = grabFacing;

            if (grabReleased && !grabReleaseSeen)
            {
                ReleaseGrab(true);
            }

            if (grabStage == DemonGrabStage.Chase)
            {
                Poise.AttackTelegraphing = true;
                float delta = target.Center.X - NPC.Center.X;
                if (authority && Math.Abs(delta) > TurnMargin)
                {
                    int previous = grabFacing;
                    FaceTowards(target.Center.X);
                    grabFacing = NPC.direction;
                    if (previous != grabFacing)
                    {
                        NPC.netUpdate = true;
                    }
                }

                float gap = Math.Abs(delta);
                float wantedSpeed = grabFacing * AxeGrabRunSpeed;
                if (gap < 110f)
                {
                    // Keep the visible palm in front of the player at launch, rather than grabbing from inside its torso.
                    wantedSpeed = -grabFacing * 3f;
                }

                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, wantedSpeed, 0.2f);
                Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
                if (NPC.collideX && StandingOnFloor() && authority)
                {
                    NPC.velocity.Y = -7f;
                    NPC.netUpdate = true;
                }

                EmitGrabCharge(GetGrabContact(), 0.65f);
                bool ready = grabStageTick >= AxeGrabChaseMinimumTicks && gap >= 110f && gap <= 220f
                    && StandingOnFloor() && SharesFloor(target, MeleeFloorStep)
                    && Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                if (authority && ready)
                {
                    SetGrabStage(DemonGrabStage.Tell);
                }
                else if (authority && (grabStageTick >= AxeGrabChaseMaximumTicks || !weaponAway))
                {
                    SetGrabStage(DemonGrabStage.Recovery);
                }

                return;
            }

            if (grabStage == DemonGrabStage.Tell)
            {
                NPC.velocity.X *= 0.8f;
                Poise.AttackTelegraphing = grabStageTick <= tellTicks * 2 / 3;
                Poise.AttackCommitted = !Poise.AttackTelegraphing;
                if (authority && grabStageTick <= tellTicks * 2 / 3)
                {
                    int before = grabFacing;
                    FaceTowards(target.Center.X);
                    grabFacing = NPC.direction;
                    if (before != grabFacing)
                    {
                        NPC.netUpdate = true;
                    }
                }

                EmitGrabCharge(GetGrabContact(), grabStageTick / (float)tellTicks);
                if (grabStageTick == 1)
                {
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.8f, Pitch = -0.35f });
                }

                if (grabStageTick == tellTicks * 2 / 3)
                {
                    CommitCue(GetGrabContact(), playMagicChime: false);
                }

                if (authority && grabStageTick >= tellTicks)
                {
                    // Lock the floor lane once. The low hop clears ground, then the crouched hand crosses at player height.
                    int duration = lungeTicks;
                    float overshoot = spear ? 100f : 140f;
                    if (axe)
                    {
                        overshoot = 120f;
                    }
                    float distance = (target.Center.X - NPC.Center.X) * grabFacing + overshoot;
                    float maxSpeed = spear ? 25f : 22f;
                    float speed = MathHelper.Clamp(distance / duration, 7f, maxSpeed);
                    grabLaunchVelocity = new Vector2(grabFacing * speed, 0f);
                    if (!spear && !axe)
                    {
                        grabLaunchVelocity.Y = -2.5f;
                    }

                    NPC.velocity = grabLaunchVelocity;
                    grabPreviousContact = GetGrabContact();
                    grabContactSweep = new Rectangle((int)grabPreviousContact.X - 18, (int)grabPreviousContact.Y - 18, 36, 36);
                    SetGrabStage(DemonGrabStage.Lunge);
                    if (axe && !Main.dedServ)
                    {
                        DemonElement.SpawnBurst(DemonTier.Ancient, grabPreviousContact, 18, 3f);
                    }
                }

                return;
            }

            if (grabStage == DemonGrabStage.Lunge)
            {
                Poise.AttackCommitted = true;
                int duration = lungeTicks;
                if (grabStageTick <= duration)
                {
                    NPC.velocity.X = grabLaunchVelocity.X;
                    Vector2 permitted = Collision.TileCollision(NPC.position, NPC.velocity, NPC.width, NPC.height);
                    if (Math.Abs(permitted.X - NPC.velocity.X) > 0.1f && authority)
                    {
                        NPC.velocity.X = 0f;
                        SetGrabStage(DemonGrabStage.Recovery);
                        return;
                    }

                    NPC.velocity.X = permitted.X;
                    Vector2 contact = GetGrabContact();
                    Vector2 expected = contact + new Vector2(NPC.velocity.X, NPC.velocity.Y);
                    int left = (int)Math.Floor(Math.Min(grabPreviousContact.X, expected.X)) - 20;
                    int top = (int)Math.Floor(Math.Min(grabPreviousContact.Y, expected.Y)) - 20;
                    int right = (int)Math.Ceiling(Math.Max(grabPreviousContact.X, expected.X)) + 20;
                    int bottom = (int)Math.Ceiling(Math.Max(grabPreviousContact.Y, expected.Y)) + 20;
                    Rectangle sweep = new Rectangle(left, top, right - left, bottom - top);
                    grabContactSweep = Rectangle.Union(grabContactSweep, sweep);
                    grabPreviousContact = contact;
                    EmitGrabCharge(contact, 1f);

                    // A local non-immune overlap is the same handshake as Artorias's impale. Other clients cannot volunteer a victim.
                    for (int index = 0; index < Main.maxPlayers; index++)
                    {
                        Player victim = Main.player[index];
                        if (!victim.active || victim.dead || victim.immune || !sweep.Intersects(victim.Hitbox))
                        {
                            continue;
                        }

                        tsorcRevampPlayer heldPlayer = victim.GetModPlayer<tsorcRevampPlayer>();
                        if (heldPlayer.isDodging || heldPlayer.ImpaleFreezeTimer > 0)
                        {
                            continue;
                        }

                        if (Main.netMode == NetmodeID.SinglePlayer)
                        {
                            HandleDemonGrabRequest(index, grabSequence);
                            break;
                        }

                        if (Main.netMode == NetmodeID.MultiplayerClient && index == Main.myPlayer && !grabRequested)
                        {
                            grabRequested = true;
                            ModPacket packet = Mod.GetPacket();
                            packet.Write(tsorcPacketID.RequestPierceGrab);
                            packet.Write((short)NPC.whoAmI);
                            packet.Write(NPC.type);
                            packet.Write(grabSequence);
                            packet.Send();
                        }
                    }
                }
                else
                {
                    NPC.velocity.X *= 0.8f;
                }

                if (authority && grabStage == DemonGrabStage.Lunge && grabStageTick >= duration)
                {
                    SetGrabStage(DemonGrabStage.Recovery);
                }

                return;
            }

            if (grabStage == DemonGrabStage.Hold)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.5f;
                if (grabVictim < 0 || grabVictim >= Main.maxPlayers || !Main.player[grabVictim].active || Main.player[grabVictim].dead)
                {
                    if (authority)
                    {
                        ReleaseGrab(false);
                        SetGrabStage(DemonGrabStage.Recovery);
                    }

                    return;
                }

                Player victim = Main.player[grabVictim];
                Vector2 anchor = GetGrabContact();
                if (!spear)
                {
                    float raised = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(grabStageTick / 24f, 0f, 1f));
                    Vector2 holdOffset = new Vector2(grabFacing * 16f, -18f);
                    if (axe)
                    {
                        holdOffset = new Vector2(grabFacing * 14f, 12f);
                    }

                    anchor += holdOffset * raised;
                }

                Vector2 desired = Vector2.Clamp(anchor - victim.Center, new Vector2(-26f), new Vector2(26f));
                Vector2 safe = Collision.TileCollision(victim.position, desired, victim.width, victim.height, true, true, (int)victim.gravDir);
                tsorcRevampPlayer heldPlayer = victim.GetModPlayer<tsorcRevampPlayer>();
                heldPlayer.ImpaleWorldPosition = victim.Center + safe;
                heldPlayer.ImpaleDrawRotation = spear ? -grabFacing * 0.35f : -grabFacing * 0.9f;
                if (axe)
                {
                    heldPlayer.ImpaleDrawRotation = -grabFacing * 0.2f;
                    EmitGrabCharge(anchor, 0.65f);
                }
                heldPlayer.ImpaleFreezeTimer = 2;

                if (authority)
                {
                    if ((safe - desired).LengthSquared() > 9f)
                    {
                        grabBlockedTicks++;
                    }
                    else
                    {
                        grabBlockedTicks = 0;
                    }

                    if (grabBlockedTicks > 18 || Vector2.DistanceSquared(victim.Center, anchor) > 240f * 240f)
                    {
                        ReleaseGrab(false);
                        SetGrabStage(DemonGrabStage.Recovery);
                        return;
                    }

                    if (!spear && !axe && (grabStageTick == 36 || grabStageTick == 120))
                    {
                        SpawnGrabDamage(victim, AncientGrabDamage);
                    }

                    if (axe && grabStageTick == AxeGrabDamageTick)
                    {
                        SpawnGrabDamage(victim, AxeGrabDamage);
                    }

                    if (spear && grabStageTick == 114)
                    {
                        SpawnGrabDamage(victim, DefiledGrabDamage);
                    }
                }

                if (spear && grabStageTick == 72)
                {
                    SpawnDirtBurst(new Vector2(anchor.X, NPC.Bottom.Y), 1f);
                    PlaySlamSound(anchor);
                }

                int release = spear ? 116 : 150;
                if (axe)
                {
                    release = AxeGrabHoldTicks;
                }
                if (authority && grabStageTick >= release)
                {
                    grabThrowVelocity = new Vector2(grabFacing * 5f, 12f);
                    if (axe)
                    {
                        grabThrowVelocity = new Vector2(grabFacing * 12f, -5f);
                    }
                    grabReleased = true;
                    ReleaseGrab(true);
                    SetGrabStage(DemonGrabStage.Recovery);
                }

                return;
            }

            NPC.velocity.X *= 0.8f;
            int recovery = GrabRecoveryTicks;
            if (axe)
            {
                recovery = grabReleased ? 18 : 42;
            }

            if (authority && grabStageTick >= recovery)
            {
                if (axe && weaponAway)
                {
                    ReleaseGrab(false);
                    grabVictim = -1;
                    grabStage = DemonGrabStage.None;
                    axeThrowSequence = AxeThrowSequence.Retrieve;
                    StartAttack(DemonAttack.FetchWeapon);
                }
                else
                {
                    EndAttack();
                }
            }
        }

        void EmitGrabCharge(Vector2 point, float progress)
        {
            if (Main.dedServ)
            {
                return;
            }

            int count = 1 + (int)(progress * 3f);
            for (int index = 0; index < count; index++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(18f, 14f);
                if (State == DemonAttack.AxeGrab && grabStage == DemonGrabStage.Lunge)
                {
                    offset -= NPC.velocity * ((index + Main.rand.NextFloat()) / count);
                }

                Dust ember = Dust.NewDustPerfect(point + offset, DustID.RedTorch, -offset * 0.12f + NPC.velocity * 0.2f,
                    35, default, Main.rand.NextFloat(0.95f, 1.4f));
                ember.noGravity = true;
            }

            Dust smoke = Dust.NewDustPerfect(point + Main.rand.NextVector2Circular(16f, 12f), DustID.Wraith,
                Main.rand.NextVector2Circular(0.6f, 0.6f), 75, default, 1.2f);
            smoke.noGravity = true;
            smoke.noLight = true;
            DemonTier sparkTier = Tier;
            if (State == DemonAttack.AxeGrab)
            {
                sparkTier = DemonTier.Ancient;
            }

            DemonElement.SpawnSpark(sparkTier, point, Main.rand.NextVector2Circular(2f, 2f), 1f);
            Lighting.AddLight(point, new Vector3(0.85f, 0.025f, 0.02f));
        }

        internal static void SpawnGrabBlood(Vector2 position, int facing)
        {
            if (Main.dedServ)
            {
                return;
            }

            // Huge spray by count: 64 fleshy droplets, 32 fast fine streaks, 14 billowing red-black wisps; scale never exceeds 1.8.
            for (int index = 0; index < 64; index++)
            {
                Vector2 spray = new Vector2(facing, -0.25f).RotatedByRandom(0.65f) * Main.rand.NextFloat(3f, 9f);
                Dust blood = Dust.NewDustPerfect(position + Main.rand.NextVector2Circular(10f, 14f), DustID.Blood, spray,
                    10, new Color(170, 18, 30), Main.rand.NextFloat(0.85f, 1.5f));
                blood.noGravity = false;
            }

            for (int index = 0; index < 32; index++)
            {
                Vector2 spray = new Vector2(facing, -0.15f).RotatedByRandom(0.4f) * Main.rand.NextFloat(8f, 14f);
                Dust blood = Dust.NewDustPerfect(position, DustID.Blood, spray, 0, new Color(210, 30, 38), Main.rand.NextFloat(0.45f, 0.85f));
                blood.noGravity = false;
            }

            for (int index = 0; index < 14; index++)
            {
                Dust mist = Dust.NewDustPerfect(position + Main.rand.NextVector2Circular(12f, 12f), DustID.Smoke,
                    new Vector2(facing * Main.rand.NextFloat(0.5f, 2f), -Main.rand.NextFloat(0.3f, 1.5f)), 130,
                    new Color(70, 8, 12), Main.rand.NextFloat(0.55f, 0.8f));
                mist.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                mist.noGravity = true;
                mist.noLight = true;
            }

            SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/flesh-stab") with { Volume = 0.9f, Pitch = -0.25f }, position);
            UsefulFunctions.ScreenShake(position, 5f, 10, 4f, 800f);
        }

        // The tick the last flame leaves the mouth.
        int BreathEndTick
        {
            get
            {
                int tell = BreathTellTicks[TierIndex];
                int sweep = BreathSweepTicks[TierIndex];
                if (!phaseTwo || Tier == DemonTier.Oolacile)
                {
                    return tell + sweep;
                }

                if (Tier == DemonTier.Defiled)
                {
                    return tell + sweep + BreathReaimTicks + BreathSecondTicks;
                }

                return tell + sweep * 2;
            }
        }

        // T2's pause between its two phase-2 streams.
        bool BreathReaiming
        {
            get
            {
                int firstEnd = BreathTellTicks[TierIndex] + BreathSweepTicks[TierIndex];
                return Tier == DemonTier.Defiled && phaseTwo && AttackTimer > firstEnd && AttackTimer <= firstEnd + BreathReaimTicks;
            }
        }

        // Degrees below level from the mouth to the player, in front of the locked facing. A player under or behind the mouth reads as
        // straight down rather than backwards.
        float BreathAngleTo(Player target)
        {
            Vector2 toTarget = target.Center - Mouth;
            float forward = Math.Max(8f, toTarget.X * sweepFacing);
            float degrees = MathHelper.ToDegrees((float)Math.Atan2(toTarget.Y, forward));
            return MathHelper.Clamp(degrees, BreathHighestAim, BreathLowestAim);
        }

        // This tick's stream, in degrees below level. sweepCenterAngle is T2's live aim, or the locked middle of T1/T3's sweep.
        float BreathStreamDegrees
        {
            get
            {
                if (Tier == DemonTier.Defiled)
                {
                    return sweepCenterAngle;
                }

                int sweep = BreathSweepTicks[TierIndex];
                if (AncientSecondBreath)
                {
                    int secondTick = AttackTimer - BreathTellTicks[TierIndex] - sweep - 1;
                    float progress = secondTick / (float)Math.Max(1, sweep - 1);
                    return MathHelper.Lerp(BreathHighestAim, BreathLowestAim, progress);
                }

                int sweepTick = Math.Max(0, Math.Min(AttackTimer, BreathEndTick) - BreathTellTicks[TierIndex] - 1);
                float offset = BreathDegreesPerTick[TierIndex] * (sweepTick % sweep - sweep * 0.5f);
                if (sweepTick / sweep == 1)
                {
                    offset = -offset;
                }

                return sweepCenterAngle + offset * sweepSide;
            }
        }

        void TickBreath(Player target)
        {
            int tier = TierIndex;
            int tellTicks = BreathTellTicks[tier];
            int commitTick = tellTicks * 2 / 3;
            int burnEnd = BreathEndTick;
            int recoveryEnd = burnEnd + BreathRecoveryTicks[tier];
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            bool burning = AttackTimer > tellTicks && AttackTimer <= burnEnd && !BreathReaiming;

            // Re-face once for Ancient's existing second wave, then commit its downward sweep. The first wave is unchanged.
            if (AncientSecondBreath && AttackTimer == tellTicks + BreathSweepTicks[tier] + 1 && authority)
            {
                FaceTowards(target.Center.X);
                sweepFacing = NPC.direction;
                NPC.netUpdate = true;
            }

            // All tiers keep normal terrain movement and gravity through the breath. A burning demon never walks backwards: with the
            // player behind it, it stands and burns the way it was facing.
            bool playerBehind = (target.Center.X - NPC.Center.X) * sweepFacing < 0f;
            if (burning && playerBehind)
            {
                NPC.velocity.X *= 0.85f;
            }
            else
            {
                float breathSpeed = WalkSpeed;
                float acceleration = 0.1f;
                if (AncientSecondBreath)
                {
                    breathSpeed *= 2f;
                    if (Math.Abs(target.Center.X - NPC.Center.X) > BreathMaxRange)
                    {
                        breathSpeed = RunSpeedsPhaseTwo[tier];
                        acceleration = 0.2f;
                    }
                }

                tsorcRevampAIs.FighterAI(NPC, breathSpeed, acceleration, canTeleport: false, lavaJumping: true, canDodgeroll: false, canPounce: false);
            }

            // Tell: smoulder at the mouth, tracking the player. Breakable until the commit flash at 2/3. The aim locks on the last tick.
            if (AttackTimer <= tellTicks)
            {
                if (AttackTimer <= commitTick)
                {
                    Poise.AttackTelegraphing = true;
                }
                else
                {
                    Poise.AttackCommitted = true;
                }

                FaceTowards(target.Center.X);
                sweepFacing = NPC.direction;

                if (AttackTimer == 1)
                {
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.5f });
                }

                float progress = AttackTimer / (float)tellTicks;
                EmitMouthEmber(progress);
                bodyFlash = progress * 0.35f;

                if (AttackTimer == commitTick)
                {
                    CommitCue(Mouth);
                }

                if (AttackTimer == tellTicks && authority)
                {
                    sweepCenterAngle = BreathAngleTo(target);
                    sweepSide = 1;
                    if (Main.rand.NextBool())
                    {
                        sweepSide = -1;
                    }

                    // A sweep's whole arc has to stay in front, so its middle gives way near the limits.
                    if (Tier != DemonTier.Defiled)
                    {
                        float halfArc = BreathDegreesPerTick[tier] * BreathSweepTicks[tier] * 0.5f;
                        sweepCenterAngle = MathHelper.Clamp(sweepCenterAngle, BreathHighestAim + halfArc, BreathLowestAim - halfArc);
                    }

                    NPC.netUpdate = true;
                }

                return;
            }

            if (BreathReaiming)
            {
                Poise.AttackCommitted = true;
                FaceTowards(target.Center.X);
                sweepFacing = NPC.direction;
                EmitMouthEmber(0.9f);
                sweepCenterAngle = BreathAngleTo(target);

                if (AttackTimer == tellTicks + BreathSweepTicks[tier] + 1)
                {
                    CommitCue(Mouth);
                }

                return;
            }

            if (burning)
            {
                Poise.AttackCommitted = true;
                NPC.direction = sweepFacing;
                NPC.spriteDirection = sweepFacing;
                int burnTick = AttackTimer - tellTicks - 1;

                // T2 turns after the player, never faster than its limit. Every machine runs the same chase; the server's copy wins.
                if (Tier == DemonTier.Defiled)
                {
                    float turn = BreathAngleTo(target) - sweepCenterAngle;
                    sweepCenterAngle += MathHelper.Clamp(turn, -BreathDegreesPerTick[tier], BreathDegreesPerTick[tier]);

                    if (burnTick % 10 == 0)
                    {
                        NPC.netUpdate = true;
                    }
                }

                float radians = MathHelper.ToRadians(BreathStreamDegrees);
                Vector2 aim = new Vector2((float)Math.Cos(radians) * sweepFacing, (float)Math.Sin(radians));

                if (burnTick % 12 == 0)
                {
                    PlaySound(SoundID.Item34 with { Volume = 0.6f });
                }

                Lighting.AddLight(Mouth, DemonElement.BreathLightColor(Tier));

                if (burnTick % BreathShotInterval == 0 && authority)
                {
                    Vector2 velocity = aim * DemonBreath.Speed + Main.rand.NextVector2Circular(0.6f, 0.6f);
                    int projectileType = ModContent.ProjectileType<DemonBreath>();
                    if (Tier == DemonTier.Defiled)
                    {
                        projectileType = ModContent.ProjectileType<BlightBreath>();
                    }

                    float breathMode = 0f;
                    if (AncientSecondBreath)
                    {
                        breathMode = DemonBreath.LongSweepMode;
                    }

                    Projectile.NewProjectile(NPC.GetSource_FromAI(), Mouth, velocity, projectileType, ExpertDamage.Projectile(breathDamage), 0f, Main.myPlayer, (float)Tier, breathMode);
                }

                return;
            }

            // Recovery: keeps walking and pants smoke. No armor — the punish window.
            EmitExhaust(2);

            if (AttackTimer == burnEnd + 1)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/breath1") with { Volume = 0.5f });
            }

            if (AttackTimer >= recoveryEnd)
            {
                EndAttack();
            }
        }

        void GetCinderLobTiming(out int lobCount, out int lobInterval, out int recoveryTicks)
        {
            lobCount = LobCounts[TierIndex];
            lobInterval = LobInterval;
            recoveryTicks = LobRecoveryTicks;

            if (Tier == DemonTier.Defiled && phaseTwo)
            {
                lobCount = LobCounts[TierIndex] * 2;
                lobInterval = DefiledPhaseTwoLobInterval;
                recoveryTicks = DefiledPhaseTwoLobRecoveryTicks;
            }
        }

        void TickCinderLob(Player target)
        {
            GetCinderLobTiming(out int lobCount, out int lobInterval, out int recoveryTicks);
            int lastLobTick = LobTellTicks + 1 + (lobCount - 1) * lobInterval;

            if (AttackTimer <= lastLobTick)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.85f;
                FaceTowards(target.Center.X);
            }

            // Ancient spits its lobs: the tell, release burst and ballistic solve share the mouth anchor.
            Vector2 origin = CastHand;
            if (Tier == DemonTier.Ancient)
            {
                origin = Mouth;
            }

            // Tell: fire gathers at the release point, one bright pulse per shell queued.
            if (AttackTimer <= LobTellTicks)
            {
                if (AttackTimer == 1)
                {
                    PlaySound(SoundID.Item20 with { Volume = 0.5f, Pitch = -0.5f });
                }

                float progress = AttackTimer / (float)LobTellTicks;
                EmitGather(origin, MathHelper.Lerp(36f, 6f, progress), progress);

                int pulseInterval = Math.Max(4, LobTellTicks / Math.Min(lobCount, 6));
                if (AttackTimer % pulseInterval == 0)
                {
                    EmitBurst(origin, 8, 2.5f);
                }

                return;
            }

            // Release: one shell every lobInterval, each re-aimed at the player's current/led spot plus its landing offset.
            if (AttackTimer <= lastLobTick)
            {
                int ticksIntoLobs = AttackTimer - LobTellTicks - 1;
                if (ticksIntoLobs % lobInterval == 0)
                {
                    int lobIndex = ticksIntoLobs / lobInterval;
                    PlaySound(SoundID.Item20 with { Volume = 0.6f, Pitch = -0.3f });
                    EmitBurst(origin, 10, 3f);

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        float landingOffset = LobLandingOffsets[lobIndex % LobLandingOffsets.Length];
                        float mode = DemonFireball.ModeLob;
                        float ai2 = 0f;
                        float leadX = 0f;

                        if (Tier == DemonTier.Defiled)
                        {
                            mode = DemonFireball.ModeHomingLob;
                            ai2 = target.whoAmI;
                            leadX = MathHelper.Clamp(target.velocity.X * 14f, -120f, 120f);
                            if (phaseTwo)
                            {
                                landingOffset = DefiledPhaseTwoLobOffsets[lobIndex % DefiledPhaseTwoLobOffsets.Length];
                            }
                        }

                        LaunchFireball(target, origin, landingOffset, mode, lobDamage, ai2, leadX);
                    }
                }

                return;
            }

            NPC.velocity.X *= 0.9f;

            if (AttackTimer >= lastLobTick + recoveryTicks)
            {
                EndAttack();
            }
        }

        void TickPunisher(Player target)
        {
            if (AttackTimer <= PunisherTellTicks)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.85f;
                FaceTowards(target.Center.X);

                if (AttackTimer == 1)
                {
                    PlaySound(SoundID.Item24 with { Volume = 0.6f, Pitch = -0.5f });
                }

                float progress = AttackTimer / (float)PunisherTellTicks;
                EmitGather(CastHand, MathHelper.Lerp(70f, 8f, progress), progress);
                bodyFlash = progress * 0.25f;

                if (AttackTimer == PunisherTellTicks)
                {
                    PlaySound(SoundID.Item73 with { Volume = 0.7f, Pitch = -0.4f });
                    EmitBurst(CastHand, 20, 4f);

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        FirePunisher(target);
                    }
                }

                return;
            }

            NPC.velocity.X *= 0.9f;

            if (AttackTimer >= PunisherTellTicks + PunisherRecoveryTicks)
            {
                EndAttack();
            }
        }

        /// <summary>Server-only. The punisher's one shot, from the posed casting palm.</summary>
        protected virtual void FirePunisher(Player target)
        {
            LaunchFireball(target, CastHand, 0f, DemonFireball.ModeHeavy, punisherDamage);
        }

        // Phase 2 begins: a one-time 60t hyper-armored roar. A fire shockwave rolls outward from the body; the palette
        // brightens from here on (EmitIdleSmoulder reads phaseTwo). The bag was flagged for refill when this was chosen.
        void TickRoar()
        {
            Poise.AttackCommitted = true;
            NPC.velocity.X *= 0.8f;
            PhaseEntryEffects(AttackTimer);

            if (AttackTimer >= RoarTicks)
            {
                EndAttack();
            }
        }

        // Both the original roar and Ancient's post-impact retrieval use the same harmless 60t phase cue.
        // The explicit local clock prevents replaying the effect each tick or starting a second combat action.
        void PhaseEntryEffects(int tick)
        {
            bodyFlash = 0.6f * (1f - tick / (float)RoarTicks);

            if (tick == 1)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.9f, Pitch = -0.2f });
                PlaySound(SoundID.Roar with { Volume = 0.8f });

                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(NPC.Center, 8f, 30, 6f, 1200f);
                }
            }

            // Expanding fire ring for the first 24 ticks, 12px/tick (a shockwave, not a tell — it deals no damage).
            if (tick <= 24 && !Main.dedServ)
            {
                float radius = tick * 12f;
                int flameDust = DemonElement.FlameDust(Tier);

                for (int i = 0; i < 10; i++)
                {
                    Vector2 direction = Main.rand.NextVector2Unit();
                    Dust ring = Dust.NewDustPerfect(NPC.Center + direction * radius, flameDust, direction * 3f, 60, default, 2f);
                    ring.noGravity = true;
                }
            }

        }

        // Server-only. One fireball from origin onto the floor under (player + leadX + offset along the demon→player line).
        // Discrete solve for velocity-then-position with gravity g after T ticks: dy = T·vy + g·T(T+1)/2. Airtime grows with distance.
        protected void LaunchFireball(Player target, Vector2 origin, float landingOffset, float mode, int damage, float ai2 = 0f, float leadX = 0f)
        {
            float awayDirection = Math.Sign(target.Center.X - NPC.Center.X);
            if (awayDirection == 0f)
            {
                awayDirection = 1f;
            }

            float landingX = target.Center.X + leadX + landingOffset * awayDirection;
            float scanStartY = target.Bottom.Y - 32f;

            if (!TryFindFloor(landingX, scanStartY, out float floorY))
            {
                // No floor under that offset (a ledge edge): land on the player's own floor instead.
                landingX = target.Center.X;
                if (!TryFindFloor(landingX, scanStartY, out floorY))
                {
                    floorY = target.Bottom.Y;
                }
            }

            Vector2 landing = new Vector2(landingX, floorY - 8f);
            float flightTicks = MathHelper.Clamp(Math.Abs(landing.X - origin.X) / 6f, 28f, 60f);
            float gravityDrop = DemonFireball.Gravity * flightTicks * (flightTicks + 1f) * 0.5f;

            Vector2 velocity;
            velocity.X = (landing.X - origin.X) / flightTicks;
            velocity.Y = (landing.Y - origin.Y - gravityDrop) / flightTicks;

            Projectile.NewProjectile(NPC.GetSource_FromAI(), origin, velocity, ModContent.ProjectileType<DemonFireball>(), ExpertDamage.Projectile(damage), 0f, Main.myPlayer, (float)Tier, mode, ai2);
        }

        // The commit cue: a tier-coloured flash at the spot the attack comes from. Only spell commits play the magic chime.
        protected void CommitCue(Vector2 position, bool playMagicChime = true)
        {
            if (playMagicChime)
            {
                PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.5f });
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                float flashColor = UsefulFunctions.ColorToFloat(DemonElement.TintColor(Tier));
                Projectile.NewProjectileDirect(NPC.GetSource_FromThis(), position, Vector2.Zero, ModContent.ProjectileType<TelegraphFlash>(), 0, 0f, Main.myPlayer, flashColor);
            }
        }

        // Resting on something that holds it up, including sloped tiles. A zero vertical speed alone also happens at a jump's apex and
        // against a ceiling, so there has to be ground under the feet too.
        bool StandingOnFloor()
        {
            if (Math.Abs(NPC.velocity.Y) > 0.05f || NPC.noTileCollide)
            {
                return false;
            }

            Vector2 allowed = Collision.TileCollision(NPC.position, new Vector2(0f, 2f), NPC.width, NPC.height);
            if (allowed.Y < 1.9f)
            {
                return true;
            }

            // TileCollision never counts a slope as support, and on one the feet sit inside the tile's own row.
            int leftTile = (int)(NPC.position.X / 16f);
            int rightTile = (int)((NPC.position.X + NPC.width - 1f) / 16f);
            int feetRow = (int)((NPC.Bottom.Y - 1f) / 16f);

            for (int tileX = leftTile; tileX <= rightTile; tileX++)
            {
                for (int tileY = feetRow; tileY <= feetRow + 1; tileY++)
                {
                    if (!WorldGen.InWorld(tileX, tileY, 5))
                    {
                        continue;
                    }

                    Tile tile = Main.tile[tileX, tileY];
                    bool floorSlope = tile.Slope == SlopeType.SlopeDownLeft || tile.Slope == SlopeType.SlopeDownRight;
                    if (tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType] && floorSlope)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public override void PostAI()
        {
            EnsureHeadHurtbox();
            // Vanilla's GoblinWarrior frame handler previously copied this; the native renderer owns framing now.
            NPC.spriteDirection = NPC.direction;

            if (!bodyMotionInitialized)
            {
                bodyPreviousPosition = NPC.position;
                bodyLastFacing = NPC.spriteDirection;
                bodyMotionInitialized = true;
            }

            Vector2 travel = NPC.position - bodyPreviousPosition;
            bodyPreviousPosition = NPC.position;
            bool displaced = travel.LengthSquared() > 32f * 32f;
            bool airborne = !StandingOnFloor() || NPC.velocity.Y < -0.05f;
            bool transition = airborne != bodyAirborne;

            if (airborne)
            {
                if (!bodyAirborne || displaced)
                {
                    bodyAirTicks = 0;
                    bodyLaunchVelocityY = NPC.velocity.Y;
                }
                else
                {
                    bodyAirTicks++;
                }

                bodyLandingTicks = 16;
            }
            else
            {
                if (bodyAirborne && !displaced)
                {
                    bodyLandingTicks = 0;
                }
                else
                {
                    bodyLandingTicks = Math.Min(16, bodyLandingTicks + 1);
                }
            }

            bodyAirborne = airborne;
            float distance = 0f;
            float strideDistance = BodyStrideDistance;
            if (Running)
            {
                strideDistance = RunStrideDistance;
            }
            else if (State == DemonAttack.Dying)
            {
                strideDistance = DeathStrideDistance;
            }

            if (!displaced)
            {
                distance = Math.Abs(travel.X);
            }

            if (!airborne && distance > 0f)
            {
                // Backing up during a tell plays the stride in reverse.
                float strideStep = distance * 64f / strideDistance * Math.Sign(travel.X * NPC.spriteDirection);
                float previousStride = bodyStrideTick;
                bodyStrideTick = (bodyStrideTick + strideStep + 64f) % 64f;

                // The near foot comes down at the start of the cycle and the far one half way round, in the walk and the run alike.
                bool nearFootDown = Math.Abs(bodyStrideTick - previousStride) > 32f;
                bool farFootDown = !nearFootDown && (previousStride < 32f) != (bodyStrideTick < 32f);
                if ((nearFootDown || farFootDown) && (distance > 0.4f || State == DemonAttack.Dying))
                {
                    Footstep();
                }
            }

            float moving = 0f;
            if (!airborne && !displaced && Poise.StaggerTimer <= 0)
            {
                moving = MathHelper.Clamp(distance / Math.Max(0.1f, WalkSpeed), 0f, 1f);
            }

            int fadeLength = PoseFadeTicks;
            if (State == DemonAttack.Dying)
            {
                fadeLength = DeathFadeTicks;
            }

            ResolveBodyPose();
            if (resolvedAction != shownAction || resolvedMovement != shownMovement)
            {
                bodyRig.StartFade();
                poseFadeTicks = fadeLength;
                shownAction = resolvedAction;
                shownMovement = resolvedMovement;
            }
            else if (poseFadeTicks > 0)
            {
                poseFadeTicks--;
            }

            float fade = poseFadeTicks / (float)(fadeLength + 1);
            bodyRig.SetFade(fade * fade * (3f - 2f * fade));

            bodyMovementBlend = MathHelper.Lerp(bodyMovementBlend, moving, 0.15f);
            bodyTurnTicks = Math.Min(18, bodyTurnTicks + 1);

            if (NPC.spriteDirection != bodyLastFacing)
            {
                if (!airborne && State == DemonAttack.None)
                {
                    bodyTurnTicks = 0;
                }

                bodyLastFacing = NPC.spriteDirection;
                transition = true;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && (transition || displaced || Main.GameUpdateCount % 45 == (ulong)(NPC.whoAmI % 45)))
            {
                NPC.netUpdate = true;
            }

            if (Main.dedServ)
            {
                return;
            }

            if (plumeTick < PlumeTicks)
            {
                TickPlume();
            }

            if (droppedWeapon != null)
            {
                float blow = droppedWeapon.Step();
                if (blow > 2.5f)
                {
                    SpawnDirtBurst(droppedWeapon.HitPoint, MathHelper.Clamp(blow * 0.08f, 0.2f, 0.7f));
                    SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = MathHelper.Clamp(blow * 0.1f, 0.25f, 0.8f), Pitch = -0.3f, MaxInstances = 2 }, droppedWeapon.HitPoint);
                    SoundEngine.PlaySound(SoundID.NPCHit4 with { Volume = MathHelper.Clamp(blow * 0.09f, 0.2f, 0.7f), Pitch = -0.6f, MaxInstances = 2 }, droppedWeapon.HitPoint);
                }
            }

            if (Tier == DemonTier.Ancient)
            {
                TickChain();
            }
        }

        // The flail's rope, on clients. From the last tick of the clip that unrolls it, it hangs from the hand and drags behind; weapon clips
        // take the mace until their headFree tick; on death it stays on the dropped handle.
        void TickChain()
        {
            bool handleDropped = State == DemonAttack.Dying;
            bool unrolling = State == DemonAttack.HammerShatter && weaponPoseTick < bodyRig.GetClip("HammerShatter").Length - 1;
            if (!phaseTwo || unrolling || (handleDropped && droppedWeapon == null))
            {
                chain = null;
                return;
            }

            // Where the hand will be drawn: the engine still moves the body by its velocity after this.
            ResolveBodyPose();
            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY) + NPC.velocity;
            Vector2 eye;
            if (handleDropped)
            {
                eye = bodyRig.GetDroppedEye(droppedWeapon, NPC.scale);
            }
            else
            {
                eye = bodyRig.GetSocket("chainEye", feet, NPC.spriteDirection, NPC.scale, 0f);
            }

            Vector2? clipMace = null;
            bool burning = false;
            float windUp = 0f;
            if (WeaponAttacking && !handleDropped)
            {
                DemonBodyRig.Clip clip = bodyRig.GetClip(WeaponClip);
                if (clip.DamageShape == "mace" && (clip.HeadFree < 0 || weaponPoseTick < clip.HeadFree))
                {
                    clipMace = bodyRig.GetMace(feet, NPC.spriteDirection, NPC.scale);
                    windUp = MathHelper.Clamp(weaponPoseTick / (float)clip.FirstLive, 0f, 1f);

                    // It burns while it is winding up or can hurt. Hauled back in between Chain Cross' cuts it is neither.
                    burning = weaponPoseTick <= clip.FirstLive || weaponPoseTick >= clip.PlantEnd || DemonBodyRig.IsLive(clip, weaponPoseTick);
                }
            }

            chain ??= new DemonChain(eye, bodyRig.GetMace(feet, NPC.spriteDirection, NPC.scale));
            if (chainFacing != NPC.spriteDirection)
            {
                chainFacing = NPC.spriteDirection;
                chain.LoosenGrip();
            }

            int trailFacing = NPC.spriteDirection;
            if (handleDropped)
            {
                trailFacing = 0;
            }

            chain.Step(eye, clipMace, trailFacing);
            Vector2 step = chain.MaceStep;
            float speed = step.Length();

            // Swung: fire strips off the spikes, laid along this tick's step in pieces of up to 18px with 3-5 motes each.
            if (burning && speed > 3f)
            {
                int pieces = (int)MathHelper.Clamp((float)Math.Ceiling(speed / 18f), 1f, 6f);
                for (int piece = 0; piece < pieces; piece++)
                {
                    DemonElement.SpawnTrail(Tier, chain.Mace - step * (piece / (float)pieces), step / pieces, 20f, 3 + (int)(2f * windUp), MathHelper.Lerp(0.8f, 1.1f, windUp));
                }

                Lighting.AddLight(chain.Mace, DemonElement.LightColor(Tier) * (0.3f + 0.6f * windUp));
                return;
            }

            // Dragged: it ploughs earth and strikes a spark now and then.
            if (chain.MaceGrounded && Math.Abs(step.X) > 0.8f)
            {
                Vector2 under = chain.Mace + new Vector2(Main.rand.NextFloat(-22f, 22f), 34f);
                Dust earth = Dust.NewDustPerfect(under, DustID.Dirt, new Vector2(-step.X * 0.3f, -Main.rand.NextFloat(0.6f, 2f)), 30, default, Main.rand.NextFloat(0.9f, 1.3f));
                earth.noGravity = false;

                if (Main.rand.NextBool(4))
                {
                    DemonElement.SpawnSpark(Tier, under, new Vector2(-step.X * 0.6f, -Main.rand.NextFloat(1f, 2.6f)), 1f);
                }
            }
        }

        // Ice Gigas' footfall (sound, small shake) on this rig's real foot plants, with dirt off the sole.
        void Footstep()
        {
            if (Main.dedServ)
            {
                return;
            }

            float shake = 1.5f;
            int scuffs = 5;
            if (Running)
            {
                // Twice the steps a second, so each one shakes less and throws more.
                shake = 1f;
                scuffs = 9;
            }

            SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.5f, Pitch = -0.1f, MaxInstances = 3 }, NPC.Bottom);
            UsefulFunctions.ScreenShake(NPC.Bottom, shake, 8, 6f, 350f);

            for (int i = 0; i < scuffs; i++)
            {
                Vector2 spot = NPC.Bottom + new Vector2(Main.rand.NextFloat(-22f, 22f), -3f);
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-1.4f, 1.4f) - NPC.velocity.X * 0.25f, -Main.rand.NextFloat(0.6f, 2.2f));
                Dust scuff = Dust.NewDustPerfect(spot, DustID.Dirt, velocity, 40, default, Main.rand.NextFloat(0.85f, 1.25f));
                scuff.noGravity = false;
            }
        }

        public override void FindFrame(int frameHeight)
        {
            // Keep a valid legacy resource rectangle for engine bookkeeping; PreDraw owns the articulated body.
            NPC.frame = new Rectangle(0, 0, 204, 138);
        }

        Vector2 GetBodySocket(string name)
        {
            ResolveBodyPose();
            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            return bodyRig.GetSocket(name, feet, NPC.spriteDirection, NPC.scale, NPC.rotation);
        }

        void ResolveBodyPose()
        {
            if (State == DemonAttack.Dying)
            {
                // The blow can land between two AI ticks. Keep the pose on screen until TickDying has taken the weapon out of it.
                if (!deathBegun)
                {
                    return;
                }

                resolvedAction = "DeathWalk";
                float deathTick = bodyStrideTick;
                if (deathFallTick > 0)
                {
                    resolvedAction = "DeathFall";
                    deathTick = Math.Min(DeathLieTick, AttackTimer - deathFallTick);
                }
                else if (AttackTimer <= DeathStaggerTicks)
                {
                    resolvedAction = "DeathStagger";
                    deathTick = AttackTimer;
                }

                resolvedMovement = "";
                bodyRig.Evaluate(resolvedAction, deathTick, "walk_armed", 0f, 0f, false, null);
                return;
            }

            if (WeaponAttacking)
            {
                // Weapon clips own the full body. Their world travel was removed by the exporter, then tile-moved by AI. Only the
                // steps a tell takes show the walk cycle through the legs.
                resolvedAction = WeaponClip;
                resolvedMovement = "";
                bodyRig.Evaluate(resolvedAction, weaponPoseTick, "walk_armed", bodyStrideTick, weaponLegBlend, false, null, CurrentSpearAimMode, CurrentSpearAimValue);
                return;
            }

            if (State == DemonAttack.SpearDrag && specialStage is 0 or 1)
            {
                resolvedAction = "idle";
                resolvedMovement = specialStage == 1 ? "run_armed" : "walk_armed";
                float blend = specialStage == 1 ? 1f : bodyMovementBlend;
                bodyRig.Evaluate(resolvedAction, 0f, resolvedMovement, bodyStrideTick, blend, false, null, DemonBodyRig.SpearAimMode.Drag, CurrentSpearAimValue);
                return;
            }

            if (State == DemonAttack.VaultPlunge)
            {
                resolvedAction = "RitualLeap";
                resolvedMovement = "";
                float vaultTick = 0f;
                if (specialStage == 0)
                {
                    vaultTick = MathHelper.Clamp(specialStageTick / (float)VaultTellTicks, 0f, 1f) * 24f;
                }
                else if (specialStage == 1)
                {
                    vaultTick = MathHelper.Lerp(24f, 43f, MathHelper.Clamp(specialStageTick / 30f, 0f, 1f));
                }
                else if (specialStage is 2 or 3)
                {
                    vaultTick = 52f;
                }
                else
                {
                    vaultTick = weaponPoseTick;
                }

                bodyRig.Evaluate(resolvedAction, vaultTick, "walk_armed", 0f, 0f, false, null, CurrentSpearAimMode, CurrentSpearAimValue);
                return;
            }

            string action = "idle";
            float actionTick = 0f;
            string movement = "walk_armed";
            float movementTick = bodyStrideTick;
            bool freeBody = State == DemonAttack.None;
            float? headAim = null;
            float movingBlend = bodyMovementBlend;

            if (bodyAirborne)
            {
                movement = "jump";
                float airProgress = 1f;
                if (bodyLaunchVelocityY < -0.1f)
                {
                    float airDuration = Math.Max(2f, -2f * bodyLaunchVelocityY / NpcGravity);
                    airProgress = MathHelper.Clamp(bodyAirTicks / airDuration, 0f, 1f);
                }

                movementTick = 16f + 55f * airProgress;
            }
            else if (bodyLandingTicks < 16)
            {
                movement = "jump";
                movementTick = 72f + bodyLandingTicks;
            }
            else if (State == DemonAttack.AxeReclaim && weaponFollowupDecided)
            {
                movement = "jump";
                movementTick = Math.Min(AttackTimer, ReclaimCrouchTicks) * 15f / ReclaimCrouchTicks;
            }
            else if (Running)
            {
                // Full run above ~2 px/t; the blend eases it in from the walk's own first steps.
                movement = "run_armed";
                freeBody = true;
            }
            else if (State == DemonAttack.None && bodyTurnTicks < 18)
            {
                movement = "turn_plant";
                movementTick = bodyTurnTicks * 2f;
            }
            else if (State == DemonAttack.None && Poise.TeleportCountdown > 0)
            {
                movement = "crouch";
                movementTick = MathHelper.Clamp(1f - Poise.TeleportCountdown / (float)BlinkTellTicks, 0f, 1f) * 16f;
            }
            else if (State == DemonAttack.None && Poise.TeleportAppearanceTimer > 0)
            {
                movement = "crouch";
                float remaining = Poise.TeleportAppearanceTimer / (float)Math.Max(1, Poise.TeleportAppearanceDelay);
                movementTick = 16f + 16f * (1f - MathHelper.Clamp(remaining, 0f, 1f));
            }

            switch (State)
            {
                case DemonAttack.Breath:
                    action = "breath";
                    int tell = BreathTellTicks[TierIndex];
                    int sweep = BreathSweepTicks[TierIndex];
                    int sweepEnd = BreathEndTick;

                    // The clip holds one tell, one burn and one recovery; a second pass replays the burn.
                    actionTick = AttackTimer;
                    float streamDegrees = 0f;
                    if (AttackTimer <= tell)
                    {
                        if (NPC.HasValidTarget)
                        {
                            Vector2 toTarget = Main.player[NPC.target].Center - NPC.Center;
                            streamDegrees = MathHelper.ToDegrees((float)Math.Atan2(toTarget.Y, Math.Max(8f, Math.Abs(toTarget.X))));
                        }
                    }
                    else if (AttackTimer <= sweepEnd)
                    {
                        actionTick = tell + (AttackTimer - tell - 1) % sweep + 1;
                        streamDegrees = BreathStreamDegrees;
                    }
                    else
                    {
                        actionTick = tell + sweep + AttackTimer - sweepEnd;
                        streamDegrees = BreathStreamDegrees;
                    }

                    // The art faces left, where looking down is a counter-clockwise (negative) turn of the head.
                    float rawHeadAngle = -MathHelper.ToRadians(streamDegrees);

                    float headAmount = MathHelper.Clamp(AttackTimer / 24f, 0f, 1f);
                    if (AttackTimer > sweepEnd)
                    {
                        headAmount *= MathHelper.Clamp(1f - (AttackTimer - sweepEnd) / (float)BreathRecoveryTicks[TierIndex], 0f, 1f);
                        rawHeadAngle = MathHelper.Clamp(rawHeadAngle, -MathHelper.PiOver2, MathHelper.PiOver2);
                    }

                    // Limit this rigid profile to a small neck tilt so it stays joined to the mane.
                    // The projectile sweep keeps its existing aim; only the visible head is clamped.
                    float headDegrees = MathHelper.ToDegrees(rawHeadAngle);
                    headDegrees = MathHelper.Clamp(headDegrees, -BodyHeadAimLimitDegrees, BodyHeadAimLimitDegrees);
                    headAim = headDegrees * headAmount;
                    break;
                case DemonAttack.CinderLob:
                    action = "CinderLob";
                    GetCinderLobTiming(out int lobCount, out int lobInterval, out int lobRecoveryTicks);
                    int lobEndTick = LobTellTicks + 1 + (lobCount - 1) * lobInterval;
                    if (AttackTimer <= LobTellTicks)
                    {
                        actionTick = Math.Max(0, AttackTimer - 1);
                    }
                    else if (AttackTimer <= lobEndTick)
                    {
                        // Hold the raised cast pose steadily across the entire volley (including Defiled phase 2's 10 shells).
                        actionTick = 50f;
                    }
                    else
                    {
                        float recoveryProgress = MathHelper.Clamp((AttackTimer - lobEndTick) / (float)Math.Max(1, lobRecoveryTicks), 0f, 1f);
                        actionTick = MathHelper.Lerp(68f, 97f, recoveryProgress);
                    }

                    break;
                case DemonAttack.Punisher:
                    action = "cast";
                    actionTick = 36f * AttackTimer / PunisherTellTicks;
                    if (AttackTimer > PunisherTellTicks)
                    {
                        actionTick = 64f + 36f * (AttackTimer - PunisherTellTicks) / PunisherRecoveryTicks;
                    }

                    break;
                case DemonAttack.Roar:
                    action = "roar";
                    actionTick = AttackTimer * 90f / RoarTicks;
                    break;
                case DemonAttack.DesperationEnrage:
                    action = "roar";
                    actionTick = AttackTimer * 90f / DesperationEnrageTicks;
                    break;
                case DemonAttack.SpearRecall:
                    action = "CinderLob";
                    actionTick = MathHelper.Clamp(AttackTimer, 0, 50);
                    break;
                case DemonAttack.SpiritRing:
                    action = phaseTwo ? "SpiritRingPhase2" : "SpiritRing";
                    actionTick = AttackTimer;
                    break;
                case DemonAttack.FireFountain:
                    action = "Fountain";
                    actionTick = AttackTimer;
                    break;
                case DemonAttack.DoomOrb:
                    action = "DoomOrb";
                    actionTick = AttackTimer;
                    break;
                case DemonAttack.DeathsGrasp:
                case DemonAttack.SpearImpale:
                case DemonAttack.AxeGrab:
                    action = "idle";
                    actionTick = 0f;
                    break;
            }

            if (Tier == DemonTier.Ancient && phaseTwo)
            {
                action += "_flail";
                movement += "_flail";
            }

            // The weapon is out in the world: empty hands, and the run or the legs underneath them.
            if (weaponAway)
            {
                if (action == "idle" || action == "breath")
                {
                    action += "_empty";
                }

                if (movement == "run_armed")
                {
                    movement = "run_empty";
                }
                else
                {
                    freeBody = false;
                }
            }

            resolvedAction = action;
            resolvedMovement = movement;
            bodyRig.Evaluate(action, actionTick, movement, movementTick, movingBlend, freeBody, headAim);
            if (weaponAway)
            {
                bodyRig.HideWeapon();
            }
            if (GrabActive)
            {
                bool spear = State == DemonAttack.SpearImpale;
                bool axe = State == DemonAttack.AxeGrab;
                bool holding = grabStage == DemonGrabStage.Hold;
                float reach = 1f;
                float lift = 0f;
                float slam = 0f;
                float pull = 0f;
                int mouth = 0;
                if (grabStage == DemonGrabStage.Tell)
                {
                    int tellTicks = axe ? AxeGrabTellTicks : GrabTellTicks;
                    reach = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(grabStageTick / (float)tellTicks, 0f, 1f));
                    if (axe)
                    {
                        reach = MathHelper.Lerp(0.35f, 1f, reach);
                    }
                }
                else if (grabStage == DemonGrabStage.Chase)
                {
                    reach = 0.35f;
                }
                else if (holding)
                {
                    float raiseTicks = spear ? 30f : 24f;
                    lift = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(grabStageTick / raiseTicks, 0f, 1f));
                    if (spear)
                    {
                        slam = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((grabStageTick - 54f) / 18f, 0f, 1f));
                        pull = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((grabStageTick - 90f) / 24f, 0f, 1f));
                    }
                    else if (!axe)
                    {
                        pull = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((grabStageTick - 130f) / 20f, 0f, 1f));
                        if ((grabStageTick >= 30 && grabStageTick <= 42) || (grabStageTick >= 114 && grabStageTick <= 126))
                        {
                            mouth = 2;
                        }
                    }
                }
                else if (grabStage == DemonGrabStage.Recovery)
                {
                    float settle = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(grabStageTick / 24f, 0f, 1f));
                    reach = 1f - settle;
                    if (grabReleased)
                    {
                        pull = 1f - settle;
                        if (axe)
                        {
                            lift = 1f - settle;
                            pull = 0f;
                        }
                    }
                }

                bodyRig.PoseGrab(Tier, reach, lift, slam, pull, holding, mouth);
            }
        }

        // Face a world X. Art faces left and vanilla flips the sprite when spriteDirection == 1, so spriteDirection = facing.
        protected void FaceTowards(float worldX)
        {
            if (worldX > NPC.Center.X)
            {
                NPC.direction = 1;
            }
            else
            {
                NPC.direction = -1;
            }

            NPC.spriteDirection = NPC.direction;
        }

        // True if no solid tile sits within `tiles` above the head (across the hitbox width).
        protected bool HasHeadroom(int tiles)
        {
            int leftTile = (int)(NPC.position.X / 16f);
            int rightTile = (int)((NPC.position.X + NPC.width) / 16f);
            int headTile = (int)(Math.Min(NPC.position.Y, Horns.Y) / 16f);

            for (int tileX = leftTile; tileX <= rightTile; tileX++)
            {
                for (int tileY = headTile - tiles; tileY < headTile; tileY++)
                {
                    if (UsefulFunctions.IsTileReallySolid(tileX, tileY))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // First solid (or platform) tile at or below startY, scanning FloorScanTiles down. floorY = that tile's top edge.
        protected static bool TryFindFloor(float worldX, float startY, out float floorY)
        {
            int tileX = (int)(worldX / 16f);
            int startTileY = (int)(startY / 16f);

            for (int tileY = startTileY; tileY < startTileY + FloorScanTiles; tileY++)
            {
                if (!WorldGen.InWorld(tileX, tileY, 5))
                {
                    break;
                }

                Tile tile = Main.tile[tileX, tileY];
                bool solidFloor = tile.HasTile && !tile.IsActuated && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]);

                if (solidFloor)
                {
                    floorY = tileY * 16f;
                    return true;
                }
            }

            floorY = 0f;
            return false;
        }

        protected void PlaySound(SoundStyle sound)
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(sound, NPC.Center);
            }
        }

        // Physical melee weapon swipe for all three demons: crisp spear swipe for Defiled, pitched lower for Oolacile's axe and Ancient's hammer.
        void PlayWeaponSwipeSound(float volume = 0.85f, float pitchOffset = 0f)
        {
            float basePitch = 0f;
            if (Tier == DemonTier.Oolacile)
            {
                basePitch = -0.22f;
            }
            else if (Tier == DemonTier.Ancient)
            {
                basePitch = -0.34f;
            }

            PlaySound(new SoundStyle("tsorcRevamp/Sounds/HollowKnight/weapon_swipe") with
            {
                Volume = volume,
                Pitch = basePitch + pitchOffset,
                PitchVariance = 0.12f,
                MaxInstances = 4
            });
        }

        // Breath tell, FeralBeast's mouth ember in the tier palette: a small steady smoulder for the first 40%, then it swells
        // 0.6x → 1.9x and doubles in density until the breath releases. Accent motes once it swells.
        void EmitMouthEmber(float progress)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 mouth = Mouth;
            float scale = 0.45f;
            int count = 1;

            if (progress >= 0.4f)
            {
                float swell = (progress - 0.4f) / 0.6f;
                scale = MathHelper.Lerp(0.6f, 1.9f, swell);
                count = 2;
            }

            int flameDust = DemonElement.FlameDust(Tier);
            for (int i = 0; i < count; i++)
            {
                Vector2 spot = mouth + Main.rand.NextVector2Circular(3f, 3f);
                Dust ember = Dust.NewDustPerfect(spot, flameDust, Main.rand.NextVector2Circular(0.6f, 0.6f), 0, default, scale);
                ember.noGravity = true;
            }

            if (progress >= 0.4f && Main.rand.NextBool(4))
            {
                DemonElement.SpawnBreathAccent(Tier, mouth - new Vector2(4f), 8, 8, Vector2.Zero, scale);
            }

            Lighting.AddLight(mouth, DemonElement.BreathLightColor(Tier) * (0.3f + scale * 0.4f));
        }

        /// <summary>Tier-coloured motes drawn inward from `radius` px onto `center` (horn gather, body converge).</summary>
        protected void EmitGather(Vector2 center, float radius, float progress)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = DemonElement.FlameDust(Tier);
            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
                Dust mote = Dust.NewDustPerfect(center + offset, flameDust, -offset * 0.08f, 40, default, MathHelper.Lerp(0.8f, 1.6f, progress));
                mote.noGravity = true;
            }

            Lighting.AddLight(center, DemonElement.LightColor(Tier) * (0.2f + progress * 0.6f));
        }

        /// <summary>A small tier-coloured burst (cast pulses, shell release, leap take-off and landing).</summary>
        protected void EmitBurst(Vector2 center, int count, float speed)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = DemonElement.FlameDust(Tier);
            for (int i = 0; i < count; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Circular(speed, speed);
                Dust flame = Dust.NewDustPerfect(center, flameDust, velocity, 60, default, Main.rand.NextFloat(1.1f, 1.8f));
                flame.noGravity = true;
            }
        }

        // Recovery / stagger read: dark smoke rolling off the mouth and shoulders and sinking (gravity on).
        void EmitExhaust(int count)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Vector2 spot = Mouth + Main.rand.NextVector2Circular(14f, 10f);
                Dust smoke = Dust.NewDustPerfect(spot, DustID.Smoke, new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), 0.6f), 120, Color.DimGray, 1.3f);
                smoke.noGravity = false;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {
            // Painted weapon hits only. T1 On Fire 3s; T2 Curse +25; T3 Destined Death +1 + Abyss. Bleeding on all,
            // Fracturing Armor on the later two.
            DemonElement.ApplyHitDebuff(target, Tier, 3 * 60, 25);
            target.AddBuff(BuffID.Bleeding, 150);

            if (Tier != DemonTier.Oolacile)
            {
                target.AddBuff(ModContent.BuffType<FracturingArmor>(), 60 * 60);
            }
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            Poise.RequestHitReaction(NPC, true);
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            Poise.RequestHitReaction(NPC, false);
        }

        /// <summary>
        /// The legacy demons' hit reaction, kept but only in neutral so it can never bail it out of a recovery:
        /// melee point-blank → 1/12 blink away; melee within 300px → 1/5 hop back; ranged → 1/24 blink, 1/3 hop forward
        /// when > 200px off. hitReactLockout (40t) stops hop chains. Server/singleplayer only (see IHitReactor).
        /// </summary>
        void IHitReactor.OnServerHit(NPC npc, bool melee)
        {
            if (State != DemonAttack.None || hitReactLockout > 0)
            {
                return;
            }

            tsorcRevampGlobalNPC globalNPC = Poise;
            bool canBlink = globalNPC.TeleportCountdown == 0 && globalNPC.TeleportAppearanceTimer == 0;
            float distance = npc.Distance(Main.player[npc.target].Center);

            if (melee)
            {
                if (distance < 100f && canBlink && Main.rand.NextBool(12))
                {
                    tsorcRevampAIs.QueueTeleport(npc, BlinkRangeTiles, true, BlinkTellTicks);
                    hitReactLockout = 40;
                    return;
                }

                if (distance < 300f && Main.rand.NextBool(5))
                {
                    npc.velocity.Y = Main.rand.NextFloat(-5f, -3f);
                    npc.velocity.X += npc.direction * Main.rand.NextFloat(-10f, -7f);
                    hitReactLockout = 40;
                    npc.netUpdate = true;
                }

                return;
            }

            if (canBlink && Main.rand.NextBool(24))
            {
                tsorcRevampAIs.QueueTeleport(npc, BlinkRangeTiles, true, BlinkTellTicks);
                hitReactLockout = 40;
                return;
            }

            bool grounded = StandingOnFloor() && npc.velocity.Y >= 0f;
            if (distance > 200f && grounded && Main.rand.NextBool(3))
            {
                npc.velocity.Y = Main.rand.NextFloat(-9f, -3f);
                npc.velocity.X += npc.direction * Main.rand.NextFloat(8f, 11f);
                hitReactLockout = 40;
                npc.netUpdate = true;
            }
        }

        // The killing blow starts the death scene instead of the kill; TickDying finishes it through here again. A client only holds the
        // body at 1 life and waits for the server's Dying: its own copy of the life total can be a hit ahead.
        public override bool CheckDead()
        {
            if (State == DemonAttack.Dying && deathFallTick > 0 && AttackTimer - deathFallTick >= DeathDissolveTick + DeathDissolveTicks)
            {
                return true;
            }

            if (State != DemonAttack.Dying && Main.netMode != NetmodeID.MultiplayerClient)
            {
                ReleaseGrab(false);
                axeThrowSequence = AxeThrowSequence.None;
                axeRepeatTarget = -1;
                grabStage = DemonGrabStage.None;
                grabVictim = -1;
                ClearWeaponMotion();
                weaponFacing = NPC.direction;
                SetPursuitRunning(false);
                State = DemonAttack.Dying;
                AttackTimer = 0;
                deathFallTick = 0;
                NPC.dontTakeDamage = true;
                NPC.netUpdate = true;

                // Nothing it cast goes on hurting people round its body. A punisher in flight is left alone, since killing it would burst it
                // into embers; a planted weapon stays where it stands.
                int thrownType = ModContent.ProjectileType<DemonThrownWeapon>();
                int fireballType = ModContent.ProjectileType<DemonFireball>();
                int orbType = ModContent.ProjectileType<DemonDoomOrb>();

                foreach (Projectile projectile in Main.ActiveProjectiles)
                {
                    bool punisher = projectile.type == fireballType && projectile.ai[1] == DemonFireball.ModeHeavy;
                    if ((!projectile.hostile && projectile.type != orbType) || projectile.type == thrownType || punisher)
                    {
                        continue;
                    }

                    if (projectile.GetGlobalProjectile<tsorcGlobalProjectile>().TryGetSourceNPC(out NPC owner) && owner.whoAmI == NPC.whoAmI)
                    {
                        projectile.Kill();
                    }
                }
            }

            NPC.life = 1;
            return false;
        }

        bool WeaponDamageLive
        {
            get
            {
                if (Poise.StaggerTimer > 0)
                {
                    return false;
                }

                if ((State == DemonAttack.SpearDrag && specialStage == 1)
                    || (State == DemonAttack.VaultPlunge && specialStage == 3))
                {
                    return true;
                }

                if (!WeaponAttacking)
                {
                    return false;
                }

                DemonBodyRig.Clip clip = bodyRig.GetClip(WeaponClip);
                return DemonBodyRig.IsLive(clip, weaponPoseTick);
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return WeaponDamageLive;
        }

        // The death scene, on every machine: knocked back, weapon dropped (44t) → staggers at the player with one hand on its chest and the
        // other reaching for them (up to 170t, or until it is within reach) → knees, face, stillness → burns away → the ordinary kill.
        void TickDying()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            AttackTimer++;
            NPC.timeLeft = 750;
            NPC.dontTakeDamage = true;
            NPC.DeathSound = null; // the roar at the blow was it
            Poise.StaggerTimer = 0;
            NPC.direction = weaponFacing;
            NPC.spriteDirection = weaponFacing;

            if (!deathBegun)
            {
                deathBegun = true;
                if (AttackTimer < DeathStaggerTicks)
                {
                    BeginDeath();
                }
            }

            bool grounded = StandingOnFloor();
            int fallen = AttackTimer - deathFallTick;

            if (deathFallTick == 0 && AttackTimer <= DeathStaggerTicks)
            {
                if (AttackTimer == 1 && grounded)
                {
                    NPC.velocity.X = -weaponFacing * 3.2f;
                }

                NPC.velocity.X *= 0.93f;
                if (!grounded && AttackTimer == DeathAirHoldTick && deathAirTicks < 240)
                {
                    deathAirTicks++;
                    AttackTimer--;
                }

                if (AttackTimer == DeathStaggerTicks)
                {
                    bodyStrideTick = 0f;
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.6f, Pitch = -0.35f });

                    if (authority)
                    {
                        NPC.TargetClosest(false);
                        FaceTowards(Main.player[NPC.target].Center.X);
                        weaponFacing = NPC.direction;
                        NPC.netUpdate = true;
                    }
                }

                EmitChestWound(2);
                return;
            }

            if (deathFallTick == 0)
            {
                TickDeathWalk(grounded, authority);
                if (AttackTimer % 2 == 0)
                {
                    EmitChestWound(1);
                }

                return;
            }

            NPC.velocity.X *= 0.8f;

            if (fallen == 1)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.7f, Pitch = -0.6f });
            }

            if (fallen == DeathKneesTick)
            {
                PlaySound(SoundID.DeerclopsStep with { Volume = 0.8f, Pitch = -0.3f });
                SpawnDirtBurst(NPC.Bottom, 0.4f);
            }

            if (fallen == bodyRig.GetClip("DeathFall").Impacts[0])
            {
                // Face down, 70px out in front of where it knelt.
                Vector2 chest = NPC.Bottom + new Vector2(weaponFacing * 70f, 0f);
                PlaySlamSound(chest);
                SpawnDirtBurst(chest, 1.2f);
                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(chest, 6f, 18, 5f, 900f);
                }
            }

            if (fallen >= DeathDissolveTick)
            {
                TickDissolve(fallen - DeathDissolveTick);
            }
            else if (fallen < DeathLieTick && fallen % 2 == 0)
            {
                EmitChestWound(1);
            }

            if (authority && fallen >= DeathDissolveTick + DeathDissolveTicks)
            {
                NPC.life = 0;
                NPC.checkDead();
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
                }
            }
        }

        // The blow itself: the roar, a burst out of the chest, and the weapon leaves the hand. One already thrown stays in the ground.
        void BeginDeath()
        {
            PlaySound(SoundID.NPCDeath10 with { Volume = 0.8f, Pitch = -0.3f });
            if (Main.dedServ)
            {
                return;
            }

            DemonElement.SpawnBurst(Tier, NPC.Center, 50, 7f);
            UsefulFunctions.ScreenShake(NPC.Center, 10f, 30, 6f, 1200f);

            if (weaponAway)
            {
                return;
            }

            int frame = 0;
            if (Tier == DemonTier.Ancient && phaseTwo)
            {
                frame = 1;
            }

            // The rig still holds the pose it was hit in: ResolveBodyPose leaves it alone until deathBegun.
            droppedWeapon = bodyRig.DropWeapon(frame, NPC.Bottom + new Vector2(0f, NPC.gfxOffY), NPC.spriteDirection, NPC.scale);
            droppedWeapon.Velocity = new Vector2(NPC.velocity.X * 0.5f + weaponFacing * 1.6f, -2.2f);
            droppedWeapon.Spin = -weaponFacing * 0.035f;
        }

        // Server-led walk: it lurches with its own steps and stops at a wall, a drop, or the player.
        void TickDeathWalk(bool grounded, bool authority)
        {
            Player target = Main.player[NPC.target];
            bool hasTarget = target.active && !target.dead;
            float ahead = (target.Center.X - NPC.Center.X) * weaponFacing;
            int walked = AttackTimer - DeathStaggerTicks;

            // Pushes off just after each footfall (stride 0 and 32), nearly stalls before the next.
            float lurch = 0.75f + 0.55f * (float)Math.Sin(bodyStrideTick / 32f * MathHelper.TwoPi);
            float wanted = weaponFacing * DeathWalkSpeed * lurch;
            float leadingX = NPC.Center.X + weaponFacing * (NPC.width * 0.5f + 6f);
            bool floorAhead = TryFindFloor(leadingX, NPC.Bottom.Y - 24f, out float floorY) && floorY - NPC.Bottom.Y <= 40f;
            bool reached = hasTarget && ahead < DeathStopGap;

            if (!floorAhead || reached)
            {
                wanted = 0f;
            }

            if (grounded)
            {
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, wanted, 0.25f);
                Collision.StepUp(ref NPC.position, ref NPC.velocity, NPC.width, NPC.height, ref NPC.stepSpeed, ref NPC.gfxOffY);
            }

            if (NPC.collideX || !floorAhead)
            {
                deathBlockedTicks++;
            }

            if (AttackTimer % 50 == 0)
            {
                PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/breath1") with { Volume = 0.45f, Pitch = -0.3f });
            }

            bool done = walked >= DeathWalkMaxTicks || (walked >= DeathReachedTicks && reached)
                || (walked >= DeathWalkMinTicks && (!hasTarget || deathBlockedTicks > 20));
            if (authority && done && grounded)
            {
                deathFallTick = AttackTimer;
                NPC.netUpdate = true;
            }
        }

        // Its own fire running out between the fingers on its chest: embers that fall, and smoke that climbs.
        void EmitChestWound(int count)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 wound = GetBodySocket("nearGrip");
            for (int i = 0; i < count; i++)
            {
                Dust ember = Dust.NewDustPerfect(wound + Main.rand.NextVector2Circular(9f, 9f), DemonElement.FlameDust(Tier),
                    new Vector2(weaponFacing * Main.rand.NextFloat(-0.4f, 1.6f), Main.rand.NextFloat(-0.6f, 1f)), 40, default, Main.rand.NextFloat(0.95f, 1.4f));
                ember.noGravity = false;
            }

            DemonElement.SpawnSpark(Tier, wound, Main.rand.NextVector2Circular(1.8f, 1.8f), 1f);
            if (Main.rand.NextBool(2))
            {
                DemonElement.SpawnHaze(Tier, wound, new Vector2(0f, -1.3f));
            }

            Lighting.AddLight(wound, DemonElement.LightColor(Tier) * 0.5f);
        }

        // The body burns away from the feet to the head: a front of embers crosses it while the whole figure fades.
        void TickDissolve(int tick)
        {
            float progress = MathHelper.Clamp(tick / (float)DeathDissolveTicks, 0f, 1f);
            NPC.alpha = (int)(255f * progress * progress);

            if (tick == 0)
            {
                PlaySound(SoundID.Item34 with { Volume = 0.7f, Pitch = -0.4f });
            }

            if (Main.dedServ)
            {
                return;
            }

            // It lies from ~115px behind the feet to ~150px in front of them, 85px high at the back and head.
            for (int i = 0; i < 7; i++)
            {
                float front = MathHelper.Lerp(-115f, 150f, MathHelper.Clamp(progress * 1.15f + Main.rand.NextFloat(-0.22f, 0.12f), 0f, 1f));
                Vector2 spot = NPC.Bottom + new Vector2(weaponFacing * front, -Main.rand.NextFloat(2f, 78f));
                Dust ember = Dust.NewDustPerfect(spot, DemonElement.FlameDust(Tier), new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), -Main.rand.NextFloat(1f, 3.4f)), 40, default, Main.rand.NextFloat(1.05f, 1.55f));
                ember.noGravity = true;

                if (i % 3 == 0)
                {
                    DemonElement.SpawnSpark(Tier, spot, new Vector2(Main.rand.NextFloat(-1f, 1f), -Main.rand.NextFloat(2.5f, 5f)), 1f);
                    DemonElement.SpawnHaze(Tier, spot, new Vector2(0f, -1.6f));
                }
            }

            Lighting.AddLight(NPC.Bottom - new Vector2(0f, 30f), DemonElement.LightColor(Tier) * (1f - progress));
        }

        // The pose, with the flail where its own physics have it.
        void PoseForDrawing()
        {
            ResolveBodyPose();
            if (chain == null)
            {
                return;
            }

            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            Vector2 eye;
            if (droppedWeapon != null)
            {
                eye = bodyRig.GetDroppedEye(droppedWeapon, NPC.scale);
            }
            else
            {
                eye = bodyRig.GetSocket("chainEye", feet, NPC.spriteDirection, NPC.scale, 0f);
            }

            bodyRig.PlaceChain(chain, eye, feet, NPC.spriteDirection, NPC.scale);
        }

        // Leap afterimages, tier-tinted, behind the body.
        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            PoseForDrawing();
            if (droppedWeapon != null)
            {
                bodyRig.DrawDropped(spriteBatch, NPC, droppedWeapon, screenPos);
            }

            if (Leaping)
            {
                Color tint = DemonElement.TintColor(Tier);
                int trailLength = NPCID.Sets.TrailCacheLength[Type];

                for (int index = 1; index < trailLength; index++)
                {
                    if (NPC.oldPos[index] == Vector2.Zero)
                    {
                        continue;
                    }

                    Vector2 oldFeet = NPC.oldPos[index] + new Vector2(NPC.width * 0.5f, NPC.height + NPC.gfxOffY);
                    float alpha = 0.45f * (1f - index / (float)trailLength);
                    Color afterimageColor = tint * alpha;
                    afterimageColor.A = 0;
                    bodyRig.Draw(spriteBatch, NPC, oldFeet, screenPos, afterimageColor, false);
                }
            }

            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            bool weaponLiveTint = WeaponDamageLive || (State == DemonAttack.SpearImpale && grabStage == DemonGrabStage.Lunge);
            bodyRig.Draw(spriteBatch, NPC, feet, screenPos, drawColor, true, GrabGlowPart, weaponLiveTint);
            return false;
        }

        // Body flash: the same frame re-drawn on top with A = 0 (additive) in the tier tint, strength bodyFlash.
        public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (bodyFlash <= 0f || Tier == DemonTier.Defiled)
            {
                return;
            }

            PoseForDrawing();
            Color flashColor = bodyFlashTint * bodyFlash;
            flashColor.A = 0;
            Vector2 feet = NPC.Bottom + new Vector2(0f, NPC.gfxOffY);
            bodyRig.Draw(spriteBatch, NPC, feet, screenPos, flashColor, false);
        }

        public override void Unload()
        {
            DemonBodyRig.Unload();
        }
    }
}
