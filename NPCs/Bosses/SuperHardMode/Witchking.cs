using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.Accessories.Defensive;
using tsorcRevamp.Content.Items.Armor.Summon.WitchkingSet;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;
using tsorcRevamp.Content.Projectiles.Enemy.Witchking;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.NPCs.Enemies.SuperHardMode;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode
{
    /// <summary>
    /// The Witchking as a PuppetNPC: the Witchking
    /// armour set, the Witchking's Sword in BOTH hands — fire blade in front, void blade behind.
    ///   Phase 1 (100–50%): alternating fire/void strings, the simultaneous two-sword moves (ComboBackArc: Witch's Cross,
    ///     Scissor Cut, Echo Cut), Fell Leap, Backstep Re-entry; ranged: Void Flame and Hellfire Plunge (fire walls).
    ///   50%: "The Black Captain's Mace" — a shriek, the fire blade gutters out, the mace whip is drawn, a Barrow Wight
    ///     Phantom rises.
    ///   Phase 2 (50–0%): mace whip (front) + void sword (back) in one-then-the-other cadence, Morgul Lash, Void Flame
    ///     ×3, Hellfire Plunge ×3 walls (the fire sword re-forms for it), Grond's Toll, more phantoms.
    ///   Death: "The Unmaking" — arms spread, 3s of black dust, fifty skulls.
    /// Kept from the legacy boss: the DispelShadow damage gate + 10% last stand, the HP-gated scream + pull (rebuilt as
    /// the telegraphed Nazgûl Shriek), the Abyss curse (a 1s refresh while he lives) and the anti-flight debuffs.
    /// Set-pieces run on AttackPhase.Custom, started only by the server and pushed with a phase snapshot.
    /// </summary>
    [AutoloadBossHead]
    class Witchking : PuppetNPC, IHumanoidMeleeHitEffects, IEnemyWhipOwner, IFlailAnchor
    {
        // PuppetNPC points Texture at the shared puppet placeholder, so [AutoloadBossHead]'s
        // Texture + "_Head_Boss" convention would look for "PuppetPlaceholder_Head_Boss" and crash at load.
        public override string BossHeadTexture => UsefulFunctions.RefactorableFilepath(typeof(Witchking)) + "_Head_Boss";

        NPCDespawnHandler despawnHandler;

        #region Tuning constants
        // Declared Expert Mode damage before player defense (ExpertDamage.Projectile). ESTIMATES pending the bands doc.
        public const int WitchCutDamage = 190;
        public const int VoidFlameDamage = 150;
        public const int HellfireWallDamage = 220;
        public const int MaceLashDamage = 200;
        public const int GrondHeadDamage = 250;
        public const int GrondWaveDamage = 170;
        public const int DeathSkullDamage = 250;
        public const int HellfireVolleyDamage = 160;

        // On-hit debuffs. Fire: pink burst + Miasma buildup + On Fire. Void: Weight of Shadow +
        // Withered Armor + Withered Weapon. Abyss is NOT on hit: the fight-long curse already covers it.
        public const int FireOnFireTicks = 6 * 60;
        public const int VoidDebuffTicks = 8 * 60;

        // Witchking's Sword is 100x100: pommel at the bottom-left corner, grip texels ~4-10 along the diagonal, guard
        // ~12-22, tip at (99,0). Grip (7,92); at 0.8 the grip-to-tip reach is (99-7)·√2·0.8 ≈ 104px. Hitbox =
        // ComboReachBase 140 × 0.7 = 98px, inside 10% of the visible blade.
        private const float SwordDrawScale = 0.8f;
        private static readonly Vector2 SwordHandleNorm = new Vector2(0.07f, 0.92f);
        private const float SwordBladeWidth = 30f;
        private const float SwordReachBase = 140f;
        private const float SwordTipReach = 100f;
        // Hellfire Plunge holds the fire sword in a reverse grip: the blade leaves the bottom of the fist, 90° clockwise
        // from the forearm, so with the arm out level the blade points straight down into the floor.
        private const float ReverseGripOffset = MathHelper.PiOver2;
        // WitchkingMace.png (48x54, the coiled whip icon) held at its handle. Its icon is never drawn (see CreateMace),
        // but the grip still places the hand for the arm pose.
        private static readonly Vector2 MaceHandleNorm = new Vector2(0.2f, 0.8f);
        // The resting mace (phase 2, whenever the whip and Grond are not out): a short chain from the hand to the head,
        // which lies on the floor and drags. The hand sits ~16-21px above the floor, so a 48px chain lays the head
        // ~2.5 tiles behind his feet. The head ball is ~24px across (rows 94-117 of the sheet's head frame), its centre
        // 29px below the frame top, so it rests 12px above the floor surface.
        private const float RestingChainLength = 48f;
        private const float RestingHeadRadius = 12f;
        private const float RestingHeadCentreFromFrameTop = 29f;
        private const float RestingHeadGravity = 0.35f;
        private const float RestingHeadFloorFriction = 0.82f;
        private const float RestingDragSparkSpeed = 0.8f;

        // Arc poses (attack-timing-design §3): 224° envelope ≈ 180° live. Overhead and underhand share endpoints so
        // alternating chains never snap. Witch's Cross is the signature heavy at a wider 235° envelope.
        private const float CutHighPose = -1.55f;
        private const float CutLowPose = 2.36f;
        private const float CrossHighPose = -1.62f;
        private const float CrossLowPose = 2.45f;

        // Witch Cut clock: in 8 / out 32 / k 5 → peak 224/(8/3 + 32·(1-e^-5)/5) = 24.8°/t, live 8 + 32·1.204/5 = 15.7t
        // of 40 (< 22: rollable). k 5 (was 6) gives the follow-through a longer visible deceleration.
        // String chaining: the other sword starts its own windup OffHandWindupLead (20t) before this cut ends (after the
        // live window, at tick 20 of 40) and runs through the 12t pause: 32t of visible tell before the next cut. The next
        // step goes live 24.3 + 12 = 36t after this one's live window ends (≥ 30), peak-to-peak 52t (≥ 40, both can land
        // → ×0.85).
        private const int CutEaseIn = 8;
        private const int CutEaseOut = 32;
        private const float CutDecay = 5f;
        private const int StringPause = 12;
        private const float StringDamageMult = 0.85f;
        private const int OffHandWindupLead = 20;
        // Step-in per cut: px he drives forward across the step, shaped like the blade (peaks on the strike). Cut: 48px →
        // peak 48/(8/3 + 32·(1-e^-5)/5) = 5.3 px/t. All stay well under the ~110px a roll away covers.
        private const float CutStepIn = 48f;
        private const float CrossStepIn = 64f;
        private const float TwinCutStepIn = 52f;

        // Opening tell of the light cuts. The logical windup dips to the arc's far end then raises the full arc back to
        // its start, so it must stay slower than the strike: at 30t with 40% spent settling, the tell peaks under
        // ~19°/t against the strike's ~26°/t (SwingPreview --profile). 24t made the tell the fastest beat (37°/t).
        private const int LightTellTicks = 30;
        private const float WindupSettleFraction = 0.4f;

        // Witch's Cross clock: in 10 / out 45 / k 7 → peak 24.1°/t, live 17.7t of 55.
        private const int CrossEaseIn = 10;
        private const int CrossEaseOut = 45;
        private const float CrossDecay = 7f;

        // Echo Cut: the void blade trails the fire blade by this many ticks on the same arc. Union live window
        // 4.4-21.7 = 17.3t, still < 22, so one roll beats both images.
        private const int EchoDelayTicks = 6;

        // Fell Leap: 6–14 tile gap-closer. Low arc (0.55 height) for the cramped cave ceiling; aims 24px past the
        // player so an on-time leap lands through them, not short. Swings in the air once past the apex within 120px.
        // Owl Father-style tracking: 12t lead at launch, 0.12 steering on the way up, a full re-aim at the apex and a
        // 1.4× faster fall. Reach: launch 9.5·0.55 = 5.2 px/t up → 17.4t rise + 14.7t fall. The old cap (TopSpeed·1.7 =
        // 3.4 px/t) covered only ~118px, so an 8-tile leap stopped short. Needed horizontal speed now: 96px (close)
        // 3.4 px/t, 152px (8 tiles typical) 4.4, 254px (max + overshoot) 7.3 at launch / ~8.6 after the apex re-aim,
        // all under the 9.5 cap.
        private const float FellLeapMinRange = 96f;
        private const float FellLeapMaxRange = 230f;
        private const float FellLeapStrikeRange = 120f;
        private const float FellLeapHeightMult = 0.55f;
        private const float FellLeapOvershoot = 24f;
        private const float FellLeapMaxForwardSpeed = 9.5f;
        private const float FellLeapDescentGravityMult = 1.4f;
        // Backstep Re-entry unlocks once the player has hugged him (inside 3 tiles) for 1.5s.
        private const float HugDistance = 48f;
        private const int HugTicksToUnlock = 90;

        // Void Flame: 11–40 tiles, line of sight. One blast in phase 1, a 40° fan of three in phase 2.
        private const float VoidFlameMinRange = 176f;
        private const float VoidFlameMaxRange = 640f;
        private const float VoidFlameFanDegrees = 40f;
        private const int VoidFlameTellDustPerTick = 3;

        // Hellfire Volley (phase 1, 15–25 tiles + LOS). Two fire-sword steps:
        //   Rise: 54t tell, then a slow 60t underhand cut (in 20 / out 40, k 3: peak 11.6°/t, still moving at the last
        //     release) that throws three flames 20t apart at the ceiling (ticks 10/30/50; 62°/80°/98° elevation toward
        //     the player). Each bounces off the ceiling at the player, offset -20/0/+20px, then dies on the next tile.
        //   Hold: the cut ends at the cocked overhead pose (CutHighPose) and holds there 60t, flame building at the tip.
        //   Strike: an overhead Witch Cut; on its peak tick three flames leave the tip straight at the player 5° apart.
        //     They bounce once off a tile toward the nearest player, then die on the next tile or player.
        // Fairness: 10 px/t over 240–400px is 24–40t to arrive; the cluster is ~35px wide at 25 tiles, so one 22t roll
        // beats it. The ceiling flames arrive staggered ~20t apart: one roll covers two, the next roll (30t) the third,
        // or walking out from under them (aimed at the bounce-time position, no homing) dodges all three. Blades are
        // harmless on the rise; the overhead stays armed for a player who closed in during the hold.
        private const float HellfireVolleyMinRange = 15f * 16f;
        private const float HellfireVolleyMaxRange = 25f * 16f;
        // 54t tell (not the 30t light tell): the logical windup sweeps ~150°, which at 30t peaked 18.6°/t, faster than
        // the 11.2°/t rise it announces (SwingPreview --profile).
        private const int VolleyTellTicks = 54;
        private const int VolleyRiseEaseIn = 20;
        private const int VolleyRiseEaseOut = 40;
        private const float VolleyRiseDecay = 3f;
        private const int VolleyHoldTicks = 60;
        private static readonly int[] VolleyRiseReleaseTicks = { 10, 30, 50 };
        private static readonly float[] VolleyRiseElevationDegrees = { 62f, 80f, 98f };
        private const float VolleyClusterSpreadDegrees = 5f;
        // Hellfire rain, after the cluster: 10 more flames, one every 30t (5s of rain in all), each forming 30t in the air
        // above the player (its own spawn telegraph) then falling 30° off vertical, slanting in from his side. Each aims
        // at where the player stood when it appeared, ±2 tiles, so a player who keeps moving walks out from under it;
        // fall height 4–12 tiles under the ceiling → 10–32t of fall after the 30t forming window.
        private const int VolleyRainCount = 10;
        private const int VolleyRainIntervalTicks = 30;
        private const float VolleyRainSlantDegrees = 30f;
        private const float VolleyRainMaxHeight = 12f * 16f;
        private const float VolleyRainMinHeight = 4f * 16f;
        private const float VolleyRainJitter = 2f * 16f;

        // Whip timing (the shared enemy whip): opening tell 40t, a mid-combo tell is the preceding pause (20t). The
        // lash is live on lash ticks 8–19 (12t, rollable).
        //   Sword → lash: the cut's live window ends at 14.4; 25.6 tail + 20 pause + 8 = 54t to the lash going live.
        //   Lash → sword: the lash ends live at 19; 11 rest + 10 pause + 4.4 = 25t < 30, so that cut is CONDITIONAL
        //     (player still in front and in reach, checked before the pause re-faces).
        //   Morgul Lash: the cut follows only a latch, after a 26t pause, going live ≥ 41t after the latch hit so post-hit
        //     immunity (40t) can't eat it; the 30t tether drags the player in during that pause.
        private const int MidComboLashTell = 20; // 14 made the shared clock sweep 170° at 37°/t, faster than a cut
        private const int LashAttackTicks = 30;
        private const int MorgulPause = 26;
        // Lash → cut pause: long enough that the arm swings from the lash finish to the low cut start (78°) slower
        // than the cut itself.
        private const int LashToCutPause = 10;
        // The lash arm: raised (-0.6) flung through to low-forward (1.0); the whip projectile owns the real
        // motion, this only has to read as a throw and sit near the neighbouring cuts' poses.
        private const float LashStartPose = -0.6f; // < π from the cut poses (2.36 / -1.55), so hand-offs never wrap
        private const float LashEndPose = 1.0f;

        // Mace flail moves (phase 2): the shared authored flail patterns on WitchkingMaceFlail, every reach x1.25.
        //   Morgul Reaper (Ankle Reaper): 40t low loop → 16t level lash 10px under the hand (live 3-16 = 14t), JUMPED or
        //     rolled; 18t retract; 60t recovery. Crown of Iron (Reverse Halo): the same clock 24px above the hand, head
        //     height, ROLLED (a jump rises into it). Both only with the target within ±48px vertically and 64-260px
        //     away, and never within 90t of each other (the high/low read must be a read, not a stack).
        //   Black Captain's Cross (Chain Cross): two 14t-live lashes 46t start to start (the second only if the player
        //     is still in front), then, after a 20t pause, a void underhand cut — only with the player still in front
        //     and in reach. Its live window opens ~39t after lash 2's ends (18t retract + 20t pause + 1), outside a
        //     late roller's 30t gap; the condition is there so he doesn't cut at empty air behind a cross-through.
        //   Backlash (Backlash Reversal): reactive only — a mace move ending with the target behind his committed
        //     facing unlocks a 240px rear whip for 120t: 40t load + 6t reversal → live 15t; 60t recovery.
        //   Grond's March (Advancing Chainstorm, ≤ 25% HP): four 36t revolutions at 300px walking forward at
        //     TopSpeed × 0.6; crossings 36t apart (≤ 4 rolls standing), spacing out of 300px escapes.
        private const float LevelLashMinRange = 64f;
        private const int LevelLashExclusionTicks = 90;
        private const float CrossMinRange = 96f;
        private const float GrondsMarchHealthGate = 0.25f;
        private const float GrondsMarchPush = 0.6f;
        private const int BacklashWindowTicks = 120;
        // 20t, not 12: at 12 the void sword winding in through the pause peaked 23.5°/t, faster than the cut it
        // announces (23.0°/t, SwingPreview --profile).
        private const int MaceFlailCrossCutPause = 20;

        // Hellfire Plunge. Raise 30 → plunge 10 → 90t of flame building from the buried blade → the first pair of walls
        // erupts → each further wave 45t after the last → hold 20 → pull out 20. Wave count is a server roll: 1–3 above
        // 50% HP, 2–4 at or below. 45t apart is wider than a roll (22t i-frames, next roll 30t after the last started),
        // so each wave is its own roll; a wave crossing at 8 px/t overlaps a player for ~7t.
        private const int PlungeRaiseTicks = 30;
        private const int PlungeStrikeTicks = 10;
        private const int PlungeImpactTick = PlungeRaiseTicks + PlungeStrikeTicks;
        private const int PlungeBuildTicks = 90;
        private const int PlungeWallIntervalTicks = 45;
        private const int PlungeWavesMinHigh = 1;
        private const int PlungeWavesMaxHigh = 3;
        private const int PlungeWavesMinLow = 2;
        private const int PlungeWavesMaxLow = 4;
        private const float PlungeLowHealthFraction = 0.5f;
        private const int PlungeHoldTicks = 20;
        private const int PlungePullTicks = 20;
        private const float PlungeMinRange = 96f;
        private const int PlungeCooldownTicks = 12 * 60;
        private const float ArmLevelForward = MathHelper.PiOver4; // swing space: world angle = rotation − 45°
        private const float ArmLevelBackward = MathHelper.PiOver4 - MathHelper.Pi;

        // Grond's Toll (phase 2 signature, HP ≤ 40%): the whirl and slam live in WitchkingGrondMace; these are the
        // owner's pose beats, which must match it.
        private const float GrondHealthGate = 0.40f;
        private const int GrondCooldownTicks = 20 * 60;

        // Barrow Summons: back sword raised 60t over a void-smoke column, the phantom rises at t60. One alive, two
        // below 25%; the next summons waits 30s after the last phantom dies.
        private const int SummonRaiseTicks = 60;
        private const int SummonTotalTicks = 90;
        private const int SummonCooldownTicks = 30 * 60;
        private const float SummonMinPlayerDistance = 8f * 16f;
        private const float SecondPhantomHealthGate = 0.25f;

        // The Black Captain's Mace (50%): shriek release at 40, fire gutters 40–90, mace drawn at 90, phantom at 120.
        private const int TransitionMaceTick = 90;
        private const int TransitionSummonTick = 120;
        private const int TransitionTotalTicks = 150;

        // The Unmaking: 180t of black dust, then fifty skulls and death on the same tick.
        private const int UnmakingBuildTicks = 180;
        private const int UnmakingSlackTicks = 60;
        private const int DeathSkullCount = 50;

        // Nazgûl Shriek. HP fractions, in order; index 1 (50%) is the phase transition, the last one is
        // the 10% last stand.
        private static readonly float[] ShriekThresholds = { 0.75f, 0.50f, 0.25f, 0.10f };
        private const int TransitionShriekIndex = 1;
        private const float LastStandFraction = 0.10f;
        private const int ShriekTellTicks = 40;
        private const int ShriekHoldTicks = 30;
        private const int PullTicks = 8 * 60;
        private const float PullRadius = 60f * 16f;
        private const float WeaponsRaisedStraightUp = -MathHelper.PiOver4;

        // Abyss fight curse: refreshed every tick for each client's own player within this range.
        private const float AbyssCurseRadius = 150f * 16f;
        private const int AbyssRefreshTicks = 60;
        // Anti-flight near him, GRK's pattern on the targeted player's own machine.
        private const float AntiFlightRadius = 700f;

        private const int ImmuneTextIntervalTicks = 30;

        private static readonly Color FireColor = new Color(255, 120, 40);
        private static readonly Color VoidColor = new Color(150, 70, 220);

        private const string WitchCutName = "Witch Cut";
        private const string EmberAndAshName = "Ember and Ash";
        private const string AshAndEmberName = "Ash and Ember";
        private const string TwoFiresOneAshName = "Two Fires, One Ash";
        private const string TwoAshesOneFireName = "Two Ashes, One Fire";
        private const string FigureEightName = "Advancing Figure Eight";
        private const string WitchsCrossName = "Witch's Cross";
        private const string ScissorCutName = "Scissor Cut";
        private const string EchoCutName = "Echo Cut";
        private const string EmberAshScissorName = "Ember, Ash, Scissor";
        private const string FellLeapName = "Fell Leap";
        private const string BackstepReentryName = "Backstep Re-entry";
        private const string VoidFlameName = "Void Flame";
        private const string MaceLashName = "Mace Lash";
        private const string CleaveAndLashName = "Cleave and Lash";
        private const string LashAndCleaveName = "Lash and Cleave";
        private const string AshAshMaceName = "Ash, Ash, Mace";
        private const string MorgulLashName = "Morgul Lash";
        private const string VoidCutName = "Void Cut";
        private const string VoidFellLeapName = "Fell Leap (Void)";
        private const string HellfireVolleyName = "Hellfire Volley";
        private const string MorgulReaperName = "Morgul Reaper";
        private const string CrownOfIronName = "Crown of Iron";
        private const string BlackCaptainsCrossName = "Black Captain's Cross";
        private const string BacklashName = "Backlash";
        private const string GrondsMarchName = "Grond's March";
        #endregion

        private enum CustomKind : byte { None, Shriek, Transition, BarrowSummons, HellfirePlunge, GrondsToll, Unmaking }

        // Shield (DispelShadow gate). Both synced both ways — the legacy boss only ever sent `true`, so MP clients kept
        // the shield down through the last stand and dealt full damage.
        private bool _defenseBroken;
        private bool _lastStand;
        private bool _phaseTwo;

        // Set-pieces. Kind, total length and the wall count are synced; elapsed is derived from the phase timer.
        private CustomKind _customKind = CustomKind.None;
        private int _customTotalTicks;
        private int _customElapsed;
        private int _plungeWallCount;
        private Vector2 _summonPoint;
        private bool _unmakingStarted;
        private bool _unmakingComplete;

        // Shriek: _shrieksQueued counts thresholds crossed, _shrieksStarted how many have played. Server decides.
        private int _shrieksQueued;
        private int _shrieksStarted;
        private int _pullTicksRemaining;
        private bool _pullPermanent;

        // Server-only scheduling.
        private int _plungeCooldown = PlungeCooldownTicks / 2;
        private int _grondCooldown = GrondCooldownTicks / 2;
        private int _summonCooldown = SummonCooldownTicks;
        private int _huggedTicks;
        private bool _nextWitchCutUsesBackHand;
        private int _volleyRainShotsLeft;
        private int _volleyRainTimer;
        // Backlash branch memory and the Reaper/Crown exclusion clock. The pick and its facing reach clients in the
        // normal combo snapshot.
        private ulong _backlashReadyUntil;
        private int _backlashFollowupFacing;
        private string _lastLevelLashName;
        private ulong _lastLevelLashTick;

        // Whip: the aim each peer tracks (DBK pattern: tracks through the tell, locks for its last 10 ticks; the
        // projectile syncs its velocity at the lock). _whipComboActive: the running combo contains a lash.
        private Vector2 _lockedWhipAim = Vector2.UnitX;
        private bool _whipComboActive;
        private MeleeCombo _runningCombo;
        private int _comboStepsCompleted;
        private bool _leapImpactSpawned;
        // Local per machine (slash dust is decor): each blade's angle on the previous attack tick, so SpawnSlashDust
        // can fill the arc swept since then.
        private float _lastFireBladeRotation;
        private float _lastVoidBladeRotation;

        // Local per machine (decor): the resting mace head's position and velocity; invalid while it isn't shown.
        private Vector2 _restingMaceHead;
        private Vector2 _restingMaceVelocity;
        private bool _restingMaceValid;

        // Local per machine: throttles the "Immune" combat text; a set-piece just ended and left its pose item in hand.
        private int _immuneTextCooldown;
        private bool _displayResetPending;

        #region Puppet loadout
        // An invader boss, like Gwyn and Artorias: "Invaded by Witchking" on spawn (the PuppetNPC default). His defeat
        // banner comes from his registered boss encounter.
        protected override string InvaderTitle => "Witchking";
        public override bool UsesPuppetDifficultyScaling => false;
        protected override int EstusChargesMax => 0;
        protected override int CasualStrollChance => 0;
        protected override Color PuppetSkinColor => Color.Black;

        protected override int HeadArmorItemType => ModContent.ItemType<WitchkingHelmet>();
        protected override int BodyArmorItemType => ModContent.ItemType<WitchkingRobe>();
        protected override int LegsArmorItemType => ModContent.ItemType<WitchkingPants>();

        // The shield tell (replaces the old LivingOceanDye redraw): a shimmering dark dye while the DispelShadow shield
        // holds, undyed once it's broken. PuppetNPC re-applies dyes when these change.
        private int ShieldDye => _defenseBroken ? 0 : ItemID.ShadowflameHadesDye;
        protected override int HeadArmorDyeItemType => ShieldDye;
        protected override int BodyArmorDyeItemType => ShieldDye;
        protected override int LegsArmorDyeItemType => ShieldDye;

        protected override int MeleeWeaponItemType => _phaseTwo ? ModContent.ItemType<WitchkingMace>() : ModContent.ItemType<WitchkingsSword>();
        protected override int RangedWeaponItemType => -1;
        protected override int MeleeDamage => ExpertDamage.Projectile(WitchCutDamage);
        protected override int RangedDamage => 0;
        protected override WeaponArchetype MeleeArchetype => WeaponArchetype.Broadsword;
        protected override Vector2 MeleeHandleNorm => SwordHandleNorm;
        protected override float MeleeWeaponDrawScale => SwordDrawScale;
        protected override float MeleeBladeWidth => SwordBladeWidth;

        protected override float TopSpeed => _phaseTwo ? 2.3f : 2.0f;
        protected override float Acceleration => 0.06f;
        // A void-smoke blink to re-acquire after losing sight of the player: 30t in all. 30t of telegraph (base 90), and
        // SetDefaults turns off the hidden reveal hold and the arrival mist (the Black Ninja's speed teleport).
        protected override int TeleportTelegraphTicks => 30;

        // Weapon descriptors (immutable; PuppetWeapon is shared by reference, so these are compared to the equipped one).
        private PuppetWeapon _fireSword;
        private PuppetWeapon _voidSword;
        private PuppetWeapon _reverseFireSword;
        private PuppetWeapon _mace;

        private PuppetWeapon FireSword => _fireSword ??= CreateSword(0f);
        private PuppetWeapon VoidSword => _voidSword ??= CreateSword(0f);
        private PuppetWeapon ReverseFireSword => _reverseFireSword ??= CreateSword(ReverseGripOffset);
        private PuppetWeapon Mace => _mace ??= CreateMace();

        private static PuppetWeapon CreateSword(float rotationOffset)
        {
            return new PuppetWeapon(
                ModContent.ItemType<WitchkingsSword>(),
                handleNorm: SwordHandleNorm,
                drawScale: SwordDrawScale,
                bladeWidth: SwordBladeWidth,
                archetype: WeaponArchetype.Broadsword,
                rotationOffset: rotationOffset);
        }

        // The held item icon never draws: while lashing the whip projectile is the mace, otherwise the resting chain
        // (DrawRestingMace) hangs from the hand with the head on the floor.
        private static PuppetWeapon CreateMace()
        {
            return new PuppetWeapon(
                ModContent.ItemType<WitchkingMace>(),
                handleNorm: MaceHandleNorm,
                drawScale: 1f,
                archetype: WeaponArchetype.Whip,
                hideHeldSprite: true);
        }
        #endregion

        #region Melee combos
        // No legacy slash path: the combo pool is the only melee.
        protected override float MeleeRange => 0f;
        protected override float ComboReachBase => SwordReachBase;
        protected override float MeleeEngageRange => 110f;
        protected override float ComboMaxStartRange => 200f;
        protected override float RangedStartComboMaxRange => VoidFlameMaxRange;
        protected override int MeleeComboChance => 100;
        protected override int RangedStartMeleeComboChance => 100;
        protected override float ComboTelegraphMultiplier => 1f;
        protected override int MinComboTelegraphTicks => 20;
        protected override int MeleeComboInterStepLingerTicks => 3;
        // Hand switches: the incoming sword winds up on its own (carry → cocked → arc start) starting 20t before the
        // outgoing cut ends, so the follow-up is telegraphed while the first blade is still finishing. The outgoing
        // hand eases (smoothstep) back to its carry over 14t, so it decelerates instead of being yanked.
        protected override int DualWieldHandBlendTicks => 14;
        protected override int OffHandWindupLeadTicks => OffHandWindupLead;
        protected override bool SlowDownBeforeMelee => false;
        protected override bool UseSwingEasing => true;
        protected override bool UseAuthoredComboSwingClock => true;
        protected override bool UseLogicalMeleeTelegraphs => true;
        protected override float LogicalWindupSettleFraction => WindupSettleFraction;
        protected override bool UseCompositeArmSwing => true;
        protected override bool MirrorMeleeSwingRotationByFacing => true;
        // Slashes are fire/void dust swept by the blades (SpawnSlashDust), not the legacy Slash.png sprite.
        protected override bool HasSlashVFX => false;

        // The Custom set-pieces pose the composite arms (raised, plunged, spread wide).
        protected override bool UseCompositeArmForAdditionalPhase => Phase == AttackPhase.Custom;
        // A twin-blade knight is never seen unarmed: both weapons stay drawn while he walks.
        protected override bool ShowWeaponDuringNeutral => true;
        // Hellfire Plunge buries the fire blade in the floor: it must stay behind the solid tiles, Hunter vision included.
        internal override bool StaysBehindSolidTiles => _customKind == CustomKind.HellfirePlunge && Phase == AttackPhase.Custom;

        private bool InComboPose =>
            Phase == AttackPhase.MeleeComboTelegraph
            || Phase == AttackPhase.MeleeComboAttack
            || Phase == AttackPhase.MeleeComboPause
            || Phase == AttackPhase.MeleeComboRecovery;

        // Fell Leap's landing-timed leap and its poses, scoped to the leap (ActiveMeleeComboName is never cleared).
        private bool FellLeapActive =>
            (ActiveMeleeComboName == FellLeapName || ActiveMeleeComboName == VoidFellLeapName)
            && (Phase == AttackPhase.MeleeComboTelegraph
                || Phase == AttackPhase.MeleeComboAttack
                || Phase == AttackPhase.MeleeComboPause);

        protected override bool UseLandingTimedLeapSlam => FellLeapActive;
        // Only Fell Leap reads this (Backstep Re-entry's hop has its own speed).
        protected override float LeapAttackForwardSpeed => FellLeapMaxForwardSpeed;
        protected override float LeapAttackTargetLeadTicks => 12f;
        protected override float LeapAttackAscentTrackingStrength => 0.12f;
        protected override float LeapSlamCarryRotation => FellLeapActive ? CutHighPose : base.LeapSlamCarryRotation;
        protected override float LeapSlamImpactRotation => FellLeapActive ? CutLowPose : base.LeapSlamImpactRotation;
        // Negative standoff = aim past the player, so an on-time leap lands through them instead of short.
        protected override float LeapLandingStandoff => FellLeapActive ? -FellLeapOvershoot : 0f;

        // One Weighted step. Armed while angular speed >= 30% of peak: ease-in + out·ln(1/0.3)/k ticks.
        private static MeleeComboStep WitchStep(
            ComboMotion motion,
            ComboHand hand,
            int telegraphTicks,
            int easeInTicks,
            int easeOutTicks,
            float easeOutDecay,
            int pauseAfter = 0,
            float damageMult = 1f,
            ComboBackArc backArc = ComboBackArc.Mirror,
            int backDelayTicks = 0,
            float forwardPushMult = 0f,
            float stepInDistance = 0f)
        {
            int attackTicks = easeInTicks + easeOutTicks;
            float liveTailTicks = easeOutTicks * MathF.Log(1f / 0.3f) / easeOutDecay;
            float hitWindowEnd = MathHelper.Clamp((easeInTicks + liveTailTicks) / attackTicks, 0f, 1f);

            return new MeleeComboStep
            {
                Motion = motion,
                Hand = hand,
                BackArc = backArc,
                BackDelayTicks = backDelayTicks,
                TelegraphTicks = telegraphTicks,
                AttackTicks = attackTicks,
                PostStepPause = pauseAfter,
                DamageMult = damageMult,
                ReachMult = 1f,
                ForwardPushMult = forwardPushMult,
                StepInDistance = stepInDistance,
                SwingSpeedMult = 1f,
                Ease = SwingEaseStyle.Weighted,
                EaseInTicks = easeInTicks,
                EaseOutTicks = easeOutTicks,
                EaseOutDecay = easeOutDecay,
                HitWindowEnd = hitWindowEnd,
                LeapHeightMult = 1f,
                LeapForwardSpeedMult = 1f,
            };
        }

        // The light cut used by every string: Witch Cut clock, string spacing, a 48px step-in.
        private static MeleeComboStep Cut(ComboMotion motion, ComboHand hand, int telegraphTicks, int pauseAfter = 0, float damageMult = 1f,
            float stepInDistance = CutStepIn)
        {
            return WitchStep(motion, hand, telegraphTicks, CutEaseIn, CutEaseOut, CutDecay, pauseAfter, damageMult,
                stepInDistance: stepInDistance);
        }

        // A mace lash: the front arm sweeps flat on the Whip ease while the whip projectile owns the hit (DamageMult 0
        // never arms the blade). Its tell is the projectile's: the step's telegraph, or the preceding pause.
        private static MeleeComboStep Lash(int telegraphTicks, int pauseAfter = 0)
        {
            return new MeleeComboStep
            {
                Motion = ComboMotion.HorizontalSweep,
                Hand = ComboHand.Front,
                TelegraphTicks = telegraphTicks,
                AttackTicks = LashAttackTicks,
                PostStepPause = pauseAfter,
                DamageMult = 0f,
                ReachMult = 1f,
                ForwardPushMult = 0f,
                SwingSpeedMult = 1f,
                Ease = SwingEaseStyle.Whip,
                HitWindowEnd = 0f,
                LeapHeightMult = 1f,
                LeapForwardSpeedMult = 1f,
            };
        }

        private static bool IsLashStep(MeleeComboStep step) => step.Motion == ComboMotion.HorizontalSweep && step.Ease == SwingEaseStyle.Whip;

        // A mace flail step: FlailBrace holds the hand still while WitchkingMaceFlail owns every visible beat. The 40t tell
        // is the head's harmless orbit; attackTicks must cover the pattern so the head is home when the step ends.
        private static MeleeComboStep MaceFlailStep(int attackTicks, float damageMult, int pauseAfter = 0, float forwardPushMult = 0f)
        {
            return new MeleeComboStep
            {
                Motion = ComboMotion.FlailBrace,
                Hand = ComboHand.Front,
                TelegraphTicks = EnemyFlailAttackPatterns.TelegraphTicks,
                AttackTicks = attackTicks,
                PostStepPause = pauseAfter,
                DamageMult = damageMult,
                ReachMult = 1f,
                ForwardPushMult = forwardPushMult,
                SwingSpeedMult = 1f,
                Ease = SwingEaseStyle.Smooth,
                LeapHeightMult = 1f,
                LeapForwardSpeedMult = 1f,
            };
        }

        // Which shared flail pattern a Witchking combo plays (its own names, so TryResolve's names don't apply).
        private static EnemyFlailAttackPattern MaceFlailPatternFor(string comboName)
        {
            switch (comboName)
            {
                case MorgulReaperName:
                    return EnemyFlailAttackPattern.AnkleReaper;
                case CrownOfIronName:
                    return EnemyFlailAttackPattern.ReverseHalo;
                case BlackCaptainsCrossName:
                    return EnemyFlailAttackPattern.ChainCross;
                case BacklashName:
                    return EnemyFlailAttackPattern.BacklashReversal;
                case GrondsMarchName:
                    return EnemyFlailAttackPattern.AdvancingCyclone;
            }
            return EnemyFlailAttackPattern.None;
        }

        private static MeleeComboStep LeapStep(ComboHand hand)
        {
            return new MeleeComboStep
            {
                Motion = ComboMotion.LeapSlam,
                Hand = hand,
                TelegraphTicks = LightTellTicks,
                AttackTicks = 90, // safety net; the landing-timed leap ends on touchdown
                PostStepPause = 0,
                DamageMult = 1.15f,
                ReachMult = 1f,
                ForwardPushMult = 0f,
                SwingSpeedMult = 1f,
                Ease = SwingEaseStyle.Smooth,
                HitWindowEnd = 1f,
                LeapStrikeRange = FellLeapStrikeRange,
                LeapHeightMult = FellLeapHeightMult,
                LeapForwardSpeedMult = 1f,
                LeapApexRetargetStrength = 1f,
                LeapDescentGravityMult = FellLeapDescentGravityMult,
            };
        }

        // Phase-1 pool. Timing sheet (60t = 1s; player: 22t roll i-frames, next roll 30t after the last
        // STARTED, 40t post-hit immunity):
        //
        // Move                 Tell  Strike (in/out, k)   Live         Notes
        // Witch Cut             30   8 / 32, k5           15.7t        alternates fire/void each use; 48px step-in
        // Ember and Ash et al.  30   8 / 32, k5, pause 12 15.7t each   the other sword winds up from 20t before this cut
        //                                                              ends (32t tell); next live 36t after this live
        //                                                              ends (≥30 ✓); peak-to-peak 52t (≥40) → ×0.85
        // 3-step strings        30   same                 15.7t each   step 3 only after a hit or with the player still
        //                                                              in front and in reach (stops whiff chains)
        // Figure Eight          30   same ×4              15.7t each   steps 3–4 conditional the same way; ≤4 rolls
        // Witch's Cross         44   10 / 45, k7, Both    17.7t        HyperArmor; 37t tail + 60t recovery; 64px step-in
        // Scissor Cut           36   8 / 32, k5, Reverse  15.7t        fire falls while void rises; blades cross at
        //                                                              the peak; one hit max (shared hit list)
        // Echo Cut              30   8 / 32, k5, Delay 6  4.4–21.7t    one rapid double image; one roll beats it
        // Fell Leap             30   landing-timed leap   swing        6–14 tiles, aimed 24px past, apex re-aim
        // Backstep Re-entry     30   hop back + Both cut  15.7t        only after 1.5s of hugging; HyperArmor
        // Void Flame            30   back rising cut      flame        11–40 tiles + LOS; flame forms at the void tip
        // Hellfire Volley       54   20 / 40, k3 rise     flames       15–25 tiles + LOS; 3 ceiling flames, 60t hold,
        //                            + 8 / 32 overhead                 overhead cluster of 3 (see its constants)
        private static readonly MeleeCombo[] PhaseOneCombos =
        {
            new MeleeCombo
            {
                Name = WitchCutName,
                BaseWeight = 100,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = FireColor,
                CooldownAfterUse = 60,
                RecoveryTicks = 25,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, LightTellTicks),
                },
            },
            new MeleeCombo
            {
                Name = EmberAndAshName,
                BaseWeight = 90,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = FireColor,
                CooldownAfterUse = 120,
                RecoveryTicks = 30,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = AshAndEmberName,
                BaseWeight = 90,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 120,
                RecoveryTicks = 30,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Back, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Front, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = TwoFiresOneAshName,
                BaseWeight = 60,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = FireColor,
                CooldownAfterUse = 180,
                RecoveryTicks = 36,
                MoveBrake = 0.25f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Front, 0, StringPause, StringDamageMult),
                    Cut(ComboMotion.OverheadArc, ComboHand.Back, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = TwoAshesOneFireName,
                BaseWeight = 60,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 180,
                RecoveryTicks = 36,
                MoveBrake = 0.25f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Back, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, StringPause, StringDamageMult),
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = FigureEightName,
                BaseWeight = 45,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(255, 70, 30),
                CooldownAfterUse = 300,
                RecoveryTicks = 45,
                HeavyCommit = true,
                MoveBrake = 0f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, StringPause, StringDamageMult),
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, 0, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = WitchsCrossName,
                BaseWeight = 50,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(255, 40, 40),
                CooldownAfterUse = 300,
                RecoveryTicks = 60,
                HeavyCommit = true,
                HyperArmor = true,
                MoveBrake = 0.4f,
                Steps = new[]
                {
                    WitchStep(ComboMotion.OverheadArc, ComboHand.Both, 44, CrossEaseIn, CrossEaseOut, CrossDecay, damageMult: 1.25f,
                        stepInDistance: CrossStepIn),
                },
            },
            new MeleeCombo
            {
                Name = ScissorCutName,
                BaseWeight = 55,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(200, 80, 160),
                CooldownAfterUse = 240,
                RecoveryTicks = 40,
                HyperArmor = true,
                MoveBrake = 0.35f,
                Steps = new[]
                {
                    WitchStep(ComboMotion.OverheadArc, ComboHand.Both, 36, CutEaseIn, CutEaseOut, CutDecay,
                        damageMult: 1.15f, backArc: ComboBackArc.Reverse, stepInDistance: TwinCutStepIn),
                },
            },
            new MeleeCombo
            {
                Name = EchoCutName,
                BaseWeight = 60,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(220, 100, 120),
                CooldownAfterUse = 200,
                RecoveryTicks = 34,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    WitchStep(ComboMotion.OverheadArc, ComboHand.Both, LightTellTicks, CutEaseIn, CutEaseOut, CutDecay,
                        damageMult: 1.05f, backArc: ComboBackArc.Delayed, backDelayTicks: EchoDelayTicks, stepInDistance: TwinCutStepIn),
                },
            },
            new MeleeCombo
            {
                Name = EmberAshScissorName,
                BaseWeight = 40,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(230, 60, 120),
                CooldownAfterUse = 300,
                RecoveryTicks = 45,
                HeavyCommit = true,
                MoveBrake = 0.25f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, StringPause, StringDamageMult),
                    WitchStep(ComboMotion.OverheadArc, ComboHand.Both, 0, CutEaseIn, CutEaseOut, CutDecay,
                        damageMult: StringDamageMult, backArc: ComboBackArc.Reverse, stepInDistance: CutStepIn),
                },
            },
            new MeleeCombo
            {
                Name = FellLeapName,
                BaseWeight = 55,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(255, 90, 60),
                CooldownAfterUse = 260,
                RecoveryTicks = 40,
                RangedStartOnly = true,
                HyperArmor = true,
                MoveBrake = 0.35f,
                Steps = new[] { LeapStep(ComboHand.Both) },
            },
            new MeleeCombo
            {
                Name = BackstepReentryName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = new Color(255, 60, 60),
                CooldownAfterUse = 300,
                RecoveryTicks = 40,
                HeavyCommit = true,
                HyperArmor = true,
                MoveBrake = 0f,
                Steps = new[]
                {
                    // Owl Father's backstep, adapted: hop away with both blades rising overhead, then re-enter.
                    new MeleeComboStep
                    {
                        Motion = ComboMotion.BackstepRaise,
                        Hand = ComboHand.Both,
                        TelegraphTicks = LightTellTicks,
                        AttackTicks = 40,
                        PostStepPause = 7,
                        DamageMult = 0f,
                        ReachMult = 1f,
                        SwingSpeedMult = 1f,
                        Ease = SwingEaseStyle.Smooth,
                        LeapHeightMult = 1f,
                        LeapForwardSpeedMult = 1f,
                    },
                    WitchStep(ComboMotion.OverheadArc, ComboHand.Both, 0, CutEaseIn, CutEaseOut, CutDecay,
                        damageMult: 1.2f, forwardPushMult: 1.05f),
                },
            },
            new MeleeCombo
            {
                Name = VoidFlameName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Far,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 300,
                RecoveryTicks = 30,
                RangedStartOnly = true,
                MoveBrake = 0.5f,
                Steps = new[]
                {
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, LightTellTicks, 0, 0.8f, stepInDistance: 0f),
                },
            },
            new MeleeCombo
            {
                Name = HellfireVolleyName,
                BaseWeight = 60,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(220, 30, 40),
                CooldownAfterUse = 420,
                RecoveryTicks = 40,
                RangedStartOnly = true,
                HeavyCommit = true,
                MoveBrake = 0.5f,
                Steps = new[]
                {
                    WitchStep(ComboMotion.UnderhandArc, ComboHand.Front, VolleyTellTicks, VolleyRiseEaseIn, VolleyRiseEaseOut, VolleyRiseDecay,
                        pauseAfter: VolleyHoldTicks, damageMult: 0f),
                    Cut(ComboMotion.OverheadArc, ComboHand.Front, 0, 0, 0.9f, stepInDistance: 0f),
                },
            },
        };

        // Phase-2 pool: the mace whip in front, the void sword behind, one-then-the-other.
        //
        // Move              Tell        Notes
        // Mace Lash          40         5–12 tiles; 12t live lash, rollable
        // Cleave and Lash    30 → 20    void over, then the lash 54t after the cut's live window ends
        // Lash and Cleave    40 → 10    the cut only if the player is still in front and in reach (25t gap)
        // Ash, Ash, Mace     30, 6, 20  two void cuts, the lash as finisher
        // Morgul Lash        40 → 26    a latching lash; the rising cut follows ONLY a latch, ≥41t after the hit
        // Void Cut           30         filler single cut
        // Fell Leap (Void)   30         the leap with the void blade only
        // Morgul Reaper      40         floor-level flail lash, 14t live, jumped; ±48px level gate
        // Crown of Iron      40         head-height flail lash, 14t live, rolled; same gate, 90t apart from Reaper
        // Black Captain's    40 → 12    two flail lashes (14t live, 46t apart) + conditional void underhand cut
        //   Cross
        // Backlash           40         reactive rear whip after a mace move leaves the target behind him
        // Grond's March      40         ≤ 25% HP: four 300px flail revolutions while walking forward
        private static readonly MeleeCombo[] PhaseTwoCombos =
        {
            new MeleeCombo
            {
                Name = MaceLashName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(120, 60, 160),
                CooldownAfterUse = 120,
                RecoveryTicks = 30,
                MoveBrake = 0.4f,
                Steps = new[] { Lash(WitchkingMaceWhip.OpeningTelegraphTicks) },
            },
            new MeleeCombo
            {
                Name = CleaveAndLashName,
                BaseWeight = 80,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 150,
                RecoveryTicks = 34,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Back, LightTellTicks, MidComboLashTell, StringDamageMult),
                    Lash(0),
                },
            },
            new MeleeCombo
            {
                Name = LashAndCleaveName,
                BaseWeight = 80,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(120, 60, 160),
                CooldownAfterUse = 150,
                RecoveryTicks = 34,
                MoveBrake = 0.3f,
                Steps = new[]
                {
                    Lash(WitchkingMaceWhip.OpeningTelegraphTicks, LashToCutPause),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, 0, StringDamageMult),
                },
            },
            new MeleeCombo
            {
                Name = AshAshMaceName,
                BaseWeight = 60,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 220,
                RecoveryTicks = 40,
                HeavyCommit = true,
                MoveBrake = 0.25f,
                Steps = new[]
                {
                    Cut(ComboMotion.OverheadArc, ComboHand.Back, LightTellTicks, StringPause, StringDamageMult),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, MidComboLashTell, StringDamageMult),
                    Lash(0),
                },
            },
            new MeleeCombo
            {
                Name = MorgulLashName,
                BaseWeight = 55,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(90, 30, 140),
                CooldownAfterUse = 360,
                RecoveryTicks = 40,
                HyperArmor = true,
                MoveBrake = 0.5f,
                Steps = new[]
                {
                    Lash(WitchkingMaceWhip.OpeningTelegraphTicks, MorgulPause),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, 0, 1.1f),
                },
            },
            new MeleeCombo
            {
                Name = VoidCutName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Close,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 60,
                RecoveryTicks = 25,
                MoveBrake = 0.3f,
                Steps = new[] { Cut(ComboMotion.OverheadArc, ComboHand.Back, LightTellTicks) },
            },
            new MeleeCombo
            {
                Name = VoidFellLeapName,
                BaseWeight = 50,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = VoidColor,
                CooldownAfterUse = 260,
                RecoveryTicks = 40,
                RangedStartOnly = true,
                HyperArmor = true,
                MoveBrake = 0.35f,
                Steps = new[] { LeapStep(ComboHand.Back) },
            },
            new MeleeCombo
            {
                Name = MorgulReaperName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(255, 200, 120),
                CooldownAfterUse = 190,
                RecoveryTicks = 60,
                MoveBrake = 0.05f,
                Steps = new[] { MaceFlailStep(EnemyFlailAttackPatterns.LevelLashAttackTicks, 1f) },
            },
            new MeleeCombo
            {
                Name = CrownOfIronName,
                BaseWeight = 70,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(170, 110, 255),
                CooldownAfterUse = 190,
                RecoveryTicks = 60,
                MoveBrake = 0.05f,
                Steps = new[] { MaceFlailStep(EnemyFlailAttackPatterns.LevelLashAttackTicks, 1f) },
            },
            new MeleeCombo
            {
                Name = BlackCaptainsCrossName,
                BaseWeight = 55,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(120, 60, 200),
                CooldownAfterUse = 300,
                RecoveryTicks = 40,
                HeavyCommit = true,
                MoveBrake = 0.1f,
                Steps = new[]
                {
                    MaceFlailStep(EnemyFlailAttackPatterns.ChainCrossAttackTicks, StringDamageMult, MaceFlailCrossCutPause),
                    Cut(ComboMotion.UnderhandArc, ComboHand.Back, 0, 0, StringDamageMult, stepInDistance: 0f),
                },
            },
            new MeleeCombo
            {
                Name = BacklashName,
                BaseWeight = 1,
                Preferred = ComboRangeBand.Any,
                InitialFlashColor = new Color(255, 90, 160),
                CooldownAfterUse = 300,
                RecoveryTicks = 60,
                MoveBrake = 0.1f,
                Steps = new[] { MaceFlailStep(EnemyFlailAttackPatterns.BacklashAttackTicks, 1.1f) },
            },
            new MeleeCombo
            {
                Name = GrondsMarchName,
                BaseWeight = 40,
                Preferred = ComboRangeBand.Mid,
                InitialFlashColor = new Color(255, 40, 40),
                CooldownAfterUse = 600,
                RecoveryTicks = 120,
                HeavyCommit = true,
                HyperArmor = true,
                MoveBrake = 0f,
                Steps = new[] { MaceFlailStep(EnemyFlailAttackPatterns.CycloneAttackTicks, 0.75f, forwardPushMult: GrondsMarchPush) },
            },
        };

        // One cached pool (PuppetNPC builds it once); CanSelectMeleeCombo gates each phase's half. Void Flame is shared.
        private static readonly MeleeCombo[] AllCombos = PhaseOneCombos.Concat(PhaseTwoCombos).ToArray();
        private static readonly HashSet<string> PhaseOneComboNames = new HashSet<string>(PhaseOneCombos.Select(combo => combo.Name));
        private static readonly HashSet<string> PhaseTwoComboNames =
            new HashSet<string>(PhaseTwoCombos.Select(combo => combo.Name)) { VoidFlameName };

        protected override MeleeCombo[] MeleeComboPoolOverride => AllCombos;

        protected override bool CanSelectMeleeCombo(MeleeCombo combo, float distance, float healthFraction)
        {
            HashSet<string> phaseNames = PhaseOneComboNames;
            if (_phaseTwo)
            {
                phaseNames = PhaseTwoComboNames;
            }
            if (!phaseNames.Contains(combo.Name))
            {
                return false;
            }

            // One mace head at a time: no new mace move while the whip, Grond or the flail is still out.
            bool maceMove = MaceFlailPatternFor(combo.Name) != EnemyFlailAttackPattern.None;
            if (maceMove && MaceWhipOut())
            {
                return false;
            }

            switch (combo.Name)
            {
                case MorgulReaperName:
                case CrownOfIronName:
                {
                    Player target = Main.player[NPC.target];
                    bool level = Math.Abs(target.Center.Y - NPC.Center.Y) <= EnemyFlailAttackPatterns.LevelTargetVerticalTolerance;
                    float maxRange = EnemyFlailAttackPatterns.LevelLashReach * WitchkingMaceFlail.ReachScale;
                    bool inBand = distance >= LevelLashMinRange && distance <= maxRange;
                    bool otherLevelLashRecent = _lastLevelLashName != null
                        && _lastLevelLashName != combo.Name
                        && Main.GameUpdateCount < _lastLevelLashTick + (ulong)LevelLashExclusionTicks;
                    return level && inBand && !otherLevelLashRecent;
                }
                case BlackCaptainsCrossName:
                {
                    int facing = NPC.direction;
                    if (facing == 0)
                    {
                        facing = 1;
                    }
                    bool frontLane = EnemyFlailAttackPatterns.IsChainCrossTargetValid(NPC, Main.player[NPC.target], facing, WitchkingMaceFlail.ReachScale);
                    return distance >= CrossMinRange && frontLane;
                }
                case BacklashName:
                    return BacklashFollowupStillValid();
                case GrondsMarchName:
                    return healthFraction <= GrondsMarchHealthGate;
                case WitchsCrossName:
                    return healthFraction < 0.8f;
                case EmberAshScissorName:
                    return healthFraction < 0.7f;
                case FellLeapName:
                case VoidFellLeapName:
                    return distance >= FellLeapMinRange && distance <= FellLeapMaxRange;
                case BackstepReentryName:
                    return _huggedTicks >= HugTicksToUnlock;
                case MaceLashName:
                case MorgulLashName:
                    return distance >= 80f && distance <= WitchkingMaceWhip.ReachPixels * 0.9f;
                case HellfireVolleyName:
                {
                    bool inBand = distance >= HellfireVolleyMinRange && distance <= HellfireVolleyMaxRange;
                    Player target = Main.player[NPC.target];
                    bool lineOfSight = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                    return inBand && lineOfSight;
                }
                case VoidFlameName:
                {
                    bool inBand = distance >= VoidFlameMinRange && distance <= VoidFlameMaxRange;
                    Player target = Main.player[NPC.target];
                    bool lineOfSight = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                    return inBand && lineOfSight;
                }
            }
            return true;
        }

        // Server-only: Witch Cut alternates fire and void. The customized combo copy reaches clients in the snapshot.
        protected override void CustomizeMeleeCombo(ref MeleeCombo combo, float healthFraction)
        {
            if (combo.Name != WitchCutName)
            {
                return;
            }

            if (_nextWitchCutUsesBackHand)
            {
                combo.Steps[0].Hand = ComboHand.Back;
                combo.InitialFlashColor = VoidColor;
            }
            _nextWitchCutUsesBackHand = !_nextWitchCutUsesBackHand;
        }

        protected override void OnMeleeComboStarted(MeleeCombo combo)
        {
            base.OnMeleeComboStarted(combo);
            _runningCombo = combo;
            _comboStepsCompleted = 0;
            _leapImpactSpawned = false;
            _whipComboActive = combo.Steps != null && combo.Steps.Any(IsLashStep);
            if (_whipComboActive && NPC.HasValidTarget)
            {
                _lockedWhipAim = CalculateWhipAim(Main.player[NPC.target]);
            }

            EnemyFlailAttackPattern pattern = MaceFlailPatternFor(combo.Name);
            if (pattern != EnemyFlailAttackPattern.None && Main.netMode != NetmodeID.MultiplayerClient)
            {
                SpawnMaceFlail(combo, pattern);
            }
        }

        // Server: the head is created as the combo starts so its harmless orbit IS the 40t tell; DoComboMeleeHit
        // releases this same head. Facing: toward the target, except Backlash, which keeps the facing the previous
        // mace move committed to (the whip goes out behind him). Reach rides ai[2], scaled x1.25.
        private void SpawnMaceFlail(MeleeCombo combo, EnemyFlailAttackPattern pattern)
        {
            int facing = NPC.direction;
            if (facing == 0)
            {
                facing = 1;
            }

            if (pattern == EnemyFlailAttackPattern.BacklashReversal)
            {
                if (_backlashFollowupFacing != 0)
                {
                    facing = _backlashFollowupFacing;
                }
                _backlashReadyUntil = 0;
            }
            else
            {
                _backlashReadyUntil = 0;
                if (NPC.HasValidTarget && Main.player[NPC.target].Center.X < NPC.Center.X)
                {
                    facing = -1;
                }
                else if (NPC.HasValidTarget)
                {
                    facing = 1;
                }
            }

            bool levelLash = pattern == EnemyFlailAttackPattern.AnkleReaper || pattern == EnemyFlailAttackPattern.ReverseHalo;
            if (levelLash)
            {
                _lastLevelLashName = combo.Name;
                _lastLevelLashTick = Main.GameUpdateCount;
            }

            float reach = EnemyFlailAttackPatterns.ReachFor(pattern) * WitchkingMaceFlail.ReachScale;
            int damage = (int)(ExpertDamage.Projectile(MaceLashDamage) * combo.Steps[0].DamageMult);
            Projectile flail = Projectile.NewProjectileDirect(NPC.GetSource_FromThis(), PuppetHandPosition, new Vector2(facing, 0f),
                ModContent.ProjectileType<WitchkingMaceFlail>(), damage, 3.5f, Main.myPlayer, NPC.whoAmI, (float)pattern, reach);
            flail.timeLeft = EnemyFlailAttackPatterns.MaximumLifetime;
            flail.netUpdate = true;
        }

        private bool TryGetMaceFlail(out Projectile flail)
        {
            int flailType = ModContent.ProjectileType<WitchkingMaceFlail>();
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (projectile.active && projectile.type == flailType && (int)projectile.ai[0] == NPC.whoAmI)
                {
                    flail = projectile;
                    return true;
                }
            }
            flail = null;
            return false;
        }

        // IFlailAnchor: the flail's chain draws to, and its head orbits and launches from, the front (mace) hand.
        public Vector2 GetFlailAnchor() => PuppetHandPosition;

        // Level lashes and the Cross lock their facing for the tell (the head's orbit already says where it goes);
        // Grond's March keeps turning toward the target until it starts walking.
        protected override bool TrackMeleeComboFacingDuringTelegraph(MeleeCombo combo)
        {
            EnemyFlailAttackPattern pattern = MaceFlailPatternFor(combo.Name);
            bool locks = pattern == EnemyFlailAttackPattern.AnkleReaper
                || pattern == EnemyFlailAttackPattern.ReverseHalo
                || pattern == EnemyFlailAttackPattern.ChainCross
                || pattern == EnemyFlailAttackPattern.BacklashReversal;
            return !locks;
        }

        protected override int GetMeleeComboStartFacing(MeleeCombo combo, Player target)
        {
            if (combo.Name == BacklashName && _backlashFollowupFacing != 0)
            {
                return _backlashFollowupFacing;
            }
            return base.GetMeleeComboStartFacing(combo, target);
        }

        // Backlash jumps the queue whenever its branch is open (it is weight 1 in the bag otherwise).
        protected override int ReactiveComboIndex(float dist, ComboRangeBand band, int[] ready)
        {
            if (!BacklashFollowupStillValid())
            {
                return base.ReactiveComboIndex(dist, band, ready);
            }

            for (int i = 0; i < AllCombos.Length && i < ready.Length; i++)
            {
                if (ready[i] > 0 && AllCombos[i].Name == BacklashName)
                {
                    return i;
                }
            }
            return base.ReactiveComboIndex(dist, band, ready);
        }

        // Server: is the Backlash branch still open (inside its 120t window, target still behind that facing)?
        private bool BacklashFollowupStillValid()
        {
            bool windowOpen = _backlashReadyUntil != 0 && Main.GameUpdateCount <= _backlashReadyUntil;
            if (!windowOpen || !NPC.HasValidTarget)
            {
                return false;
            }
            return TargetQualifiesForBacklash(Main.player[NPC.target], _backlashFollowupFacing);
        }

        // Behind the facing by more than 24px, within 64px vertically and inside the 240px rear whip (+48 slack).
        private bool TargetQualifiesForBacklash(Player target, int facing)
        {
            if (!target.active || target.dead || facing == 0)
            {
                return false;
            }

            float horizontalBehind = (target.Center.X - NPC.Center.X) * facing;
            bool behind = horizontalBehind < -24f;
            bool level = Math.Abs(target.Center.Y - NPC.Center.Y) <= EnemyFlailAttackPatterns.BacklashTargetVerticalTolerance;
            float rearReach = EnemyFlailAttackPatterns.BacklashReach * WitchkingMaceFlail.ReachScale + 48f;
            bool inReach = Vector2.Distance(target.Center, NPC.Center) <= rearReach;
            return behind && level && inReach;
        }

        protected override bool ShouldContinueMeleeCombo(string comboName, int nextStepIndex, Player target, bool previousStepHit)
        {
            bool stillInFront = Math.Sign(target.Center.X - NPC.Center.X) == NPC.direction;
            float followUpReach = ComboReachBase * 0.7f * 1.18f + 36f;
            bool insideReach = NPC.Distance(target.Center) <= followUpReach;

            // Morgul Lash's cut only follows a latch: without one there is no one to cut.
            if (comboName == MorgulLashName)
            {
                return previousStepHit;
            }

            // Black Captain's Cross: the void cut follows only with the player still in front and in reach, so a
            // player who crossed behind during the carry isn't chased by a cut at empty air. Flail hits land on the hit
            // player's machine, so the server can't use previousStepHit here; position is the whole condition.
            if (comboName == BlackCaptainsCrossName)
            {
                return stillInFront && insideReach;
            }

            // Lash → cut goes live 25t after the lash, inside a late roller's gap, so it needs the player still in
            // front and in reach (a player who rolled through or away isn't followed).
            if (comboName == LashAndCleaveName)
            {
                return previousStepHit || (stillInFront && insideReach);
            }

            // The third and later cuts of a string: only after a hit, or with the player still in front and in reach,
            // so a player who rolled through or backed off isn't chased by whiffs. (The spacing itself is fair.)
            bool longString = comboName == TwoFiresOneAshName
                || comboName == TwoAshesOneFireName
                || comboName == FigureEightName
                || comboName == EmberAshScissorName;
            if (longString && nextStepIndex >= 2)
            {
                return previousStepHit || (stillInFront && insideReach);
            }
            return base.ShouldContinueMeleeCombo(comboName, nextStepIndex, target, previousStepHit);
        }

        protected override void ModifyMeleeArcEndpoints(ComboMotion motion, ref float startRotation, ref float endRotation)
        {
            if (!InComboPose)
            {
                return;
            }

            float highPose = CutHighPose;
            float lowPose = CutLowPose;
            if (ActiveMeleeComboName == WitchsCrossName)
            {
                highPose = CrossHighPose;
                lowPose = CrossLowPose;
            }

            if (motion == ComboMotion.OverheadArc)
            {
                startRotation = highPose;
                endRotation = lowPose;
            }
            else if (motion == ComboMotion.UnderhandArc)
            {
                startRotation = lowPose;
                endRotation = highPose;
            }
            else if (motion == ComboMotion.HorizontalSweep)
            {
                // Only the mace lashes use HorizontalSweep.
                startRotation = LashStartPose;
                endRotation = LashEndPose;
            }
        }

        // Tells: the opening lash spawns its whip (its own 40t telegraph); Void Flame forms at the void tip.
        protected override void OnMeleeComboTelegraphTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            if (IsLashStep(step))
            {
                if (elapsed < total - 10 && NPC.HasValidTarget)
                {
                    _lockedWhipAim = CalculateWhipAim(Main.player[NPC.target]);
                }
                if (elapsed == 0 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    SpawnMaceWhip(total, combo.Name == MorgulLashName);
                }

                // Blight smoke curling off the mace hand through the tell (1 → 3 a tick) with yellow Blight flecks, so the
                // lash is called even when the whip's own wind-up is behind his body.
                if (!Main.dedServ)
                {
                    float lashProgress = elapsed / (float)Math.Max(1, total);
                    int smokeCount = 1 + (int)(lashProgress * 2.5f);
                    for (int i = 0; i < smokeCount; i++)
                    {
                        Vector2 position = PuppetHandPosition + Main.rand.NextVector2Circular(10f, 10f);
                        Dust smoke = Dust.NewDustPerfect(position, DustID.Wraith, new Vector2(0f, -Main.rand.NextFloat(0.6f, 1.6f)), 70, default, Main.rand.NextFloat(1.0f, 1.35f));
                        smoke.noGravity = true;
                    }
                    if (Main.rand.NextBool(2))
                    {
                        Dust fleck = Dust.NewDustPerfect(PuppetHandPosition, DustID.YellowTorch, Main.rand.NextVector2Circular(1.5f, 1.5f), 20, default, Main.rand.NextFloat(0.6f, 0.9f));
                        fleck.noGravity = true;
                    }
                }
                return;
            }

            if (Main.dedServ)
            {
                return;
            }

            float progress = elapsed / (float)Math.Max(1, total);

            if (step.Motion == ComboMotion.FlailBrace)
            {
                SpawnMaceFlailTellDust(combo.Name, progress);
                return;
            }

            if (combo.Name == VoidFlameName)
            {
                // The cast must read from 40 tiles away. Four layers on the void tip, all ramping with the tell:
                //   suction: 3 → 7 violet motes/t pulled in from a ring that shrinks 90 → 30px;
                //   core: 2 motes/t of growing purple flame sitting on the tip (0.6 → 1.6 scale);
                //   glint: 1 near-white spark/t on the tip, the brightest point on screen;
                //   blade: void dust along the whole blade, doubled, so the low-held sword itself glows.
                Vector2 voidTip = PuppetBackHandPosition + PuppetBackWeaponDirection * SwordTipReach;
                int suctionCount = VoidFlameTellDustPerTick + (int)(progress * 4f);
                float ringRadius = MathHelper.Lerp(90f, 30f, progress);
                for (int i = 0; i < suctionCount; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(ringRadius, ringRadius);
                    Vector2 inward = -offset * 0.1f + offset.RotatedBy(MathHelper.PiOver2) * 0.03f;
                    int moteType = DustID.Shadowflame;
                    if (i % 3 == 0)
                    {
                        moteType = DustID.PurpleTorch;
                    }
                    Dust mote = Dust.NewDustPerfect(voidTip + offset, moteType, inward, 40, default, Main.rand.NextFloat(0.95f, 1.3f));
                    mote.noGravity = true;
                }
                for (int i = 0; i < 2; i++)
                {
                    Dust core = Dust.NewDustPerfect(voidTip + Main.rand.NextVector2Circular(6f, 6f), DustID.PurpleTorch,
                        Main.rand.NextVector2Circular(0.5f, 0.5f), 30, default, 0.6f + progress * 1.0f);
                    core.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(voidTip, DustID.PurpleTorch, Main.rand.NextVector2Circular(1f, 1f), 0, new Color(240, 220, 255), 0.5f + progress * 0.5f);
                glint.noGravity = true;
                SpawnBladeLengthDust(PuppetBackHandPosition, PuppetBackWeaponDirection, DustID.Shadowflame, 1.2f);
                SpawnBladeLengthDust(PuppetBackHandPosition, PuppetBackWeaponDirection, DustID.PurpleTorch, 1f);
                Lighting.AddLight(voidTip, 0.35f * progress, 0.1f * progress, 0.55f * progress);
                return;
            }

            if (combo.Name == HellfireVolleyName)
            {
                // Crimson embers pulled into the fire tip (2 → 5 a tick), a white-hot glint and fire along the blade.
                Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;
                int emberCount = 2 + (int)(progress * 3f);
                for (int i = 0; i < emberCount; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(64f, 64f) * (1f - progress * 0.6f);
                    int emberType = DustID.RedTorch;
                    if (i % 3 == 2)
                    {
                        emberType = DustID.Shadowflame;
                    }
                    Dust ember = Dust.NewDustPerfect(fireTip + offset, emberType, -offset * 0.09f, 40, default, Main.rand.NextFloat(1.0f, 1.35f));
                    ember.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(fireTip, DustID.Torch, Main.rand.NextVector2Circular(0.8f, 0.8f), 0, new Color(255, 225, 190), 0.5f + progress * 0.5f);
                glint.noGravity = true;
                SpawnBladeLengthDust(PuppetHandPosition, PuppetWeaponDirection, DustID.RedTorch, 1.1f);
                Lighting.AddLight(fireTip, 0.8f * progress, 0.15f * progress, 0.05f * progress);
                return;
            }

            // Every sword tell (light cuts, strings, the twin-blade moves, the leap): the blade(s) about to swing gather
            // their element at the tip, ramping 1 → 3 motes/t, with a bright glint on the last third so the release reads.
            // Heavy commits (Witch's Cross, Scissor, Backstep) gather from a wider ring.
            float gatherRadius = 40f;
            if (combo.HeavyCommit || combo.HyperArmor)
            {
                gatherRadius = 64f;
            }
            bool fireGathers = step.Hand != ComboHand.Back && !_phaseTwo;
            bool voidGathers = step.Hand != ComboHand.Front;
            if (fireGathers)
            {
                Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;
                SpawnTellGatherDust(fireTip, progress, gatherRadius, DustID.Torch, DustID.InfernoFork, new Color(255, 225, 190));
            }
            if (voidGathers)
            {
                Vector2 voidTip = PuppetBackHandPosition + PuppetBackWeaponDirection * SwordTipReach;
                SpawnTellGatherDust(voidTip, progress, gatherRadius, DustID.Shadowflame, DustID.PurpleTorch, new Color(240, 220, 255));
            }
        }

        // The five flail moves' tells, on the orbiting head (every machine, decor). Each reads differently so the
        // high/low pair is a read: Morgul Reaper grinds sparks off the floor under a low head; Crown of Iron trails a
        // Blight smoke ring and a violet glint up high; the Cross flashes violet at its lock; Backlash flares pink-violet
        // as it loads; Grond's March sheds smoke and sparks. All ramp with the tell.
        private void SpawnMaceFlailTellDust(string comboName, float progress)
        {
            if (!TryGetMaceFlail(out Projectile flail))
            {
                return;
            }

            Vector2 head = flail.Center;
            int smokeCount = 2 + (int)(progress * 2f);
            for (int i = 0; i < smokeCount; i++)
            {
                Dust smoke = Dust.NewDustPerfect(head + Main.rand.NextVector2Circular(9f, 9f), DustID.Wraith,
                    Main.rand.NextVector2Circular(0.8f, 0.8f), 50, default, Main.rand.NextFloat(1.0f, 1.35f));
                smoke.noGravity = true;
            }

            if (comboName == MorgulReaperName || comboName == GrondsMarchName)
            {
                // Floor grind: sparks wherever the head passes within a tile of the ground.
                Point below = (head + new Vector2(0f, 18f)).ToTileCoordinates();
                if (WorldGen.SolidTile(below.X, below.Y))
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 contact = new Vector2(head.X + Main.rand.NextFloat(-6f, 6f), below.Y * 16f);
                        Vector2 sparkVelocity = new Vector2(Main.rand.NextFloat(-2.5f, 2.5f), -Main.rand.NextFloat(2f, 4.5f));
                        Dust spark = Dust.NewDustPerfect(contact, DustID.Torch, sparkVelocity, 0, new Color(255, 220, 170), Main.rand.NextFloat(0.55f, 0.85f));
                        spark.noGravity = false;
                    }
                }
                return;
            }

            if (comboName == CrownOfIronName)
            {
                Dust ring = Dust.NewDustPerfect(head, DustID.Shadowflame, Vector2.Zero, 30, default, Main.rand.NextFloat(1.1f, 1.4f));
                ring.noGravity = true;
                Dust glint = Dust.NewDustPerfect(head, DustID.PurpleTorch, Main.rand.NextVector2Circular(1f, 1f), 0, new Color(235, 210, 255), 0.5f + progress * 0.4f);
                glint.noGravity = true;
                return;
            }

            // The Cross and Backlash: a bright flash building on the head over the last third, the "it goes now" beat.
            if (progress > 0.66f)
            {
                Color flashTint = new Color(235, 210, 255);
                if (comboName == BacklashName)
                {
                    flashTint = new Color(255, 190, 230);
                }
                for (int i = 0; i < 2; i++)
                {
                    Dust flash = Dust.NewDustPerfect(head, DustID.PurpleTorch, Main.rand.NextVector2Circular(2.5f, 2.5f), 0, flashTint, Main.rand.NextFloat(0.6f, 0.95f));
                    flash.noGravity = true;
                }
            }
        }

        // A sword tell's gather at one blade tip: 1 → 3 motes/t drawn in from a ring that shrinks to a third of its size,
        // plus a near-white glint on the tip for the last third of the tell (the "about to swing" beat).
        private static void SpawnTellGatherDust(Vector2 tip, float progress, float radius, int bodyDust, int accentDust, Color glintTint)
        {
            int count = 1 + (int)(progress * 2.5f);
            float ringRadius = radius * (1f - progress * 0.66f);
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(ringRadius, ringRadius);
                int dustType = bodyDust;
                if (Main.rand.NextBool(4))
                {
                    dustType = accentDust;
                }
                Dust gather = Dust.NewDustPerfect(tip + offset, dustType, -offset * 0.1f, 40, default, Main.rand.NextFloat(0.95f, 1.3f));
                gather.noGravity = true;
            }

            if (progress > 0.66f)
            {
                Dust glint = Dust.NewDustPerfect(tip, bodyDust, Main.rand.NextVector2Circular(0.7f, 0.7f), 0, glintTint, Main.rand.NextFloat(0.55f, 0.85f));
                glint.noGravity = true;
            }
        }

        // A mid-combo lash's whip spawns at the start of the preceding pause; that pause is its tell.
        protected override void OnComboStepCompleted(MeleeComboStep step)
        {
            _comboStepsCompleted++;
            UpdateBacklashMemory();

            bool nextExists = _runningCombo.Steps != null && _comboStepsCompleted < _runningCombo.Steps.Length;
            if (!nextExists || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            MeleeComboStep nextStep = _runningCombo.Steps[_comboStepsCompleted];
            if (IsLashStep(nextStep))
            {
                if (NPC.HasValidTarget)
                {
                    _lockedWhipAim = CalculateWhipAim(Main.player[NPC.target]);
                }
                SpawnMaceWhip(step.PostStepPause, latch: false);
            }
        }

        // Server: after any mace move (the flail moves, Mace Lash, Morgul Lash) a target left behind his committed
        // facing opens Backlash for 120t; anything else closes it. Backlash itself never re-opens it.
        private void UpdateBacklashMemory()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !NPC.HasValidTarget)
            {
                return;
            }

            string completed = ActiveMeleeComboName;
            bool maceMove = completed == MaceLashName
                || completed == MorgulLashName
                || (MaceFlailPatternFor(completed) != EnemyFlailAttackPattern.None && completed != BacklashName);
            if (!maceMove)
            {
                return;
            }

            int facing = NPC.direction;
            if (facing == 0)
            {
                facing = 1;
            }
            if (TargetQualifiesForBacklash(Main.player[NPC.target], facing))
            {
                _backlashFollowupFacing = facing;
                _backlashReadyUntil = Main.GameUpdateCount + (ulong)BacklashWindowTicks;
            }
            else
            {
                _backlashReadyUntil = 0;
            }
        }

        private void SpawnMaceWhip(int telegraphTicks, bool latch)
        {
            float latchFlag = 0f;
            if (latch)
            {
                latchFlag = 1f;
            }
            Projectile.NewProjectile(NPC.GetSource_FromThis(), PuppetHandPosition, _lockedWhipAim,
                ModContent.ProjectileType<WitchkingMaceWhip>(), ExpertDamage.Projectile(MaceLashDamage), 4f,
                Main.myPlayer, NPC.whoAmI, latchFlag, telegraphTicks);
        }

        // The Dark Blood Knight's aim: lead the target 6 ticks, clamp the pitch to ±36° so the rope reads as a lash.
        private Vector2 CalculateWhipAim(Player target)
        {
            Vector2 delta = target.Center + target.velocity * 6f - PuppetHandPosition;
            float x = NPC.direction * Math.Max(1f, Math.Abs(delta.X));
            float yLimit = Math.Abs(x) * 0.72f;
            Vector2 aim = new Vector2(x, MathHelper.Clamp(delta.Y, -yLimit, yLimit));
            return aim.SafeNormalize(new Vector2(NPC.direction, 0f));
        }

        // IEnemyWhipOwner (the mace whip reads these every tick on every machine).
        public Vector2 WhipAnchor => PuppetHandPosition;
        public Vector2 WhipAim => _lockedWhipAim;
        // Not in recovery: a lash step's own 30 ticks cover the lash, and a combo cut short must not leave a whip
        // lashing with no arm behind it.
        public bool IsWhipActive => _phaseTwo && _whipComboActive
            && (Phase == AttackPhase.MeleeComboTelegraph
                || Phase == AttackPhase.MeleeComboAttack
                || Phase == AttackPhase.MeleeComboPause);

        // Slashes are dust trails swept by the real blades (SpawnSlashDust). Void Flame fires on the peak.
        protected override void OnMeleeComboAttackTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            SpawnSlashDust(step, elapsed, total);

            // A flail release: a Blight burst off the head as it leaves the orbit (body smoke, violet sparks).
            bool flailRelease = step.Motion == ComboMotion.FlailBrace && elapsed == 0;
            if (flailRelease && !Main.dedServ && TryGetMaceFlail(out Projectile releasedFlail))
            {
                for (int i = 0; i < 16; i++)
                {
                    Dust body = Dust.NewDustPerfect(releasedFlail.Center, DustID.Wraith, Main.rand.NextVector2Circular(3.5f, 3.5f), 40, default, Main.rand.NextFloat(1.0f, 1.4f));
                    body.noGravity = true;
                }
                for (int i = 0; i < 8; i++)
                {
                    Dust spark = Dust.NewDustPerfect(releasedFlail.Center, DustID.PurpleTorch, Main.rand.NextVector2Circular(6f, 6f), 0, new Color(235, 210, 255), Main.rand.NextFloat(0.55f, 0.85f));
                    spark.noGravity = true;
                }
            }

            int peakTick = (int)Math.Round(step.EaseInTicks * total / (float)Math.Max(1, step.AttackTicks));
            bool voidFlameRelease = combo.Name == VoidFlameName && elapsed == peakTick;

            // Void Flame's rising cut, every machine: until the release the flame keeps burning on the tip as the blade
            // climbs (3 motes/t + glint); on the release a 3-layer burst throws the crescent off the tip; after it, a
            // denser slash (SpawnSlashDust, 7 motes per sub-step instead of 3) leaves a heavy violet wake through the arc.
            if (combo.Name == VoidFlameName && !Main.dedServ)
            {
                Vector2 voidTip = PuppetBackHandPosition + PuppetBackWeaponDirection * SwordTipReach;
                if (elapsed < peakTick)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Dust carried = Dust.NewDustPerfect(voidTip + Main.rand.NextVector2Circular(8f, 8f), DustID.Shadowflame,
                            Main.rand.NextVector2Circular(0.8f, 0.8f), 30, default, Main.rand.NextFloat(1.1f, 1.5f));
                        carried.noGravity = true;
                    }
                    Dust tipGlint = Dust.NewDustPerfect(voidTip, DustID.PurpleTorch, Vector2.Zero, 0, new Color(240, 220, 255), 0.9f);
                    tipGlint.noGravity = true;
                }

                if (voidFlameRelease)
                {
                    SoundEngine.PlaySound(SoundID.Item73 with { Volume = 0.8f, Pitch = -0.2f }, voidTip);
                    Vector2 throwDirection = PuppetBackWeaponDirection;
                    for (int i = 0; i < 30; i++)
                    {
                        int bodyType = DustID.Shadowflame;
                        if (i % 3 == 0)
                        {
                            bodyType = DustID.PurpleTorch;
                        }
                        Dust body = Dust.NewDustPerfect(voidTip, bodyType, Main.rand.NextVector2Circular(4.5f, 4.5f), 40, default, Main.rand.NextFloat(1.0f, 1.5f));
                        body.noGravity = true;
                    }
                    for (int i = 0; i < 16; i++)
                    {
                        Vector2 sparkVelocity = Main.rand.NextVector2Circular(8f, 8f) + throwDirection * 2f;
                        Dust spark = Dust.NewDustPerfect(voidTip, DustID.PurpleTorch, sparkVelocity, 0, new Color(240, 220, 255), Main.rand.NextFloat(0.55f, 0.9f));
                        spark.noGravity = true;
                    }
                    for (int i = 0; i < 10; i++)
                    {
                        Dust mist = Dust.NewDustPerfect(voidTip, DustID.Smoke, Main.rand.NextVector2Circular(1.8f, 1.8f), 150, new Color(45, 20, 70), Main.rand.NextFloat(0.55f, 0.8f));
                        mist.noGravity = true;
                        mist.noLight = true;
                        mist.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
                    }
                }
            }

            // Hellfire Volley: the rising cut throws one ceiling flame on each of its release ticks (scaled to the step's
            // real length); the overhead throws the aimed cluster on its peak.
            if (combo.Name == HellfireVolleyName)
            {
                int riseShot = -1;
                bool rising = step.Motion == ComboMotion.UnderhandArc;
                for (int i = 0; i < VolleyRiseReleaseTicks.Length && rising; i++)
                {
                    int releaseTick = (int)Math.Round(VolleyRiseReleaseTicks[i] * total / (float)Math.Max(1, step.AttackTicks));
                    if (elapsed == releaseTick)
                    {
                        riseShot = i;
                    }
                }
                bool clusterRelease = step.Motion == ComboMotion.OverheadArc && elapsed == peakTick;

                if (riseShot >= 0 || clusterRelease)
                {
                    ReleaseHellfireFlames(riseShot);
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient || step.DamageMult <= 0f)
            {
                return;
            }

            if (voidFlameRelease)
            {
                ReleaseVoidFlames();
            }
        }

        // Hellfire Volley release, every machine: a crimson burst and a roar at the fire tip; the server spawns.
        // riseShot 0-2 = one ceiling flame at that fan elevation (toward the player, offset slot -1/0/+1);
        // riseShot -1 = the aimed cluster, three flames 5° apart straight at the target.
        private void ReleaseHellfireFlames(int riseShot)
        {
            Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.6f, Pitch = 0.1f }, fireTip);
                // Release burst at the tip: crimson/shadow body, fast white-hot sparks, a puff of billowing dark smoke.
                for (int i = 0; i < 22; i++)
                {
                    int bodyType = DustID.RedTorch;
                    if (i % 4 == 0)
                    {
                        bodyType = DustID.Shadowflame;
                    }
                    Dust burst = Dust.NewDustPerfect(fireTip, bodyType, Main.rand.NextVector2Circular(3.5f, 3.5f), 40, default, Main.rand.NextFloat(1.0f, 1.45f));
                    burst.noGravity = true;
                }
                for (int i = 0; i < 10; i++)
                {
                    Dust spark = Dust.NewDustPerfect(fireTip, DustID.Torch, Main.rand.NextVector2Circular(7f, 7f), 0, new Color(255, 225, 190), Main.rand.NextFloat(0.55f, 0.85f));
                    spark.noGravity = true;
                }
                for (int i = 0; i < 6; i++)
                {
                    Dust smoke = Dust.NewDustPerfect(fireTip, DustID.Smoke, Main.rand.NextVector2Circular(1.5f, 1.5f), 150, new Color(40, 18, 22), 0.6f);
                    smoke.noGravity = true;
                    smoke.noLight = true;
                    smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            int flameType = ModContent.ProjectileType<WitchkingHellfireFlame>();
            int flameDamage = ExpertDamage.Projectile(HellfireVolleyDamage);
            Player target = Main.player[NPC.target];
            float towardTarget = Math.Sign(target.Center.X - NPC.Center.X);
            if (towardTarget == 0f)
            {
                towardTarget = NPC.direction;
            }

            if (riseShot >= 0)
            {
                // Elevation above the horizon on the player's side: 62° leans toward them, 98° just past straight up.
                float elevation = MathHelper.ToRadians(VolleyRiseElevationDegrees[riseShot]);
                Vector2 launch = new Vector2(towardTarget * (float)Math.Cos(elevation), -(float)Math.Sin(elevation));
                float offsetSlot = riseShot - 1;
                Projectile.NewProjectile(NPC.GetSource_FromThis(), fireTip, launch * WitchkingHellfireFlame.RiseSpeed, flameType,
                    flameDamage, 0f, Main.myPlayer, 0f, 0f, offsetSlot);
                return;
            }

            Vector2 aim = (target.Center - fireTip).SafeNormalize(new Vector2(towardTarget, 0f));
            float spread = MathHelper.ToRadians(VolleyClusterSpreadDegrees);
            for (int i = -1; i <= 1; i++)
            {
                Vector2 velocity = aim.RotatedBy(spread * i) * WitchkingHellfireFlame.AimedSpeed;
                Projectile.NewProjectile(NPC.GetSource_FromThis(), fireTip, velocity, flameType,
                    flameDamage, 0f, Main.myPlayer, 1f, 0f, 0f);
            }

            // The cluster starts the rain: the first drop appears one interval later.
            _volleyRainShotsLeft = VolleyRainCount;
            _volleyRainTimer = VolleyRainIntervalTicks;
        }

        // Server: one rain drop over the target. Height = the open air above the player, 4–12 tiles; the drop sits up
        // the slant from the aim point so a 30° fall lands on it. If the slant start is in rock or has no clear line to
        // the aim point, try 1 tile lower, down to the minimum; skip the drop if nothing fits.
        private void SpawnHellfireRainDrop(Player target)
        {
            float windSide = Math.Sign(target.Center.X - NPC.Center.X);
            if (windSide == 0f)
            {
                windSide = NPC.direction;
            }

            Vector2 aimPoint = target.Center + new Vector2(Main.rand.NextFloat(-VolleyRainJitter, VolleyRainJitter), 0f);
            float slant = MathHelper.ToRadians(VolleyRainSlantDegrees);
            Vector2 fallDirection = new Vector2(windSide * MathF.Sin(slant), MathF.Cos(slant));

            for (float height = VolleyRainMaxHeight; height >= VolleyRainMinHeight; height -= 16f)
            {
                float pathLength = height / fallDirection.Y;
                Vector2 spawn = aimPoint - fallDirection * pathLength;
                Point spawnTile = spawn.ToTileCoordinates();
                bool inRock = WorldGen.SolidTile(spawnTile.X, spawnTile.Y);
                bool clearPath = Collision.CanHitLine(spawn, 1, 1, aimPoint, 1, 1);
                if (inRock || !clearPath)
                {
                    continue;
                }

                Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, fallDirection * WitchkingHellfireFlame.RainSpeed,
                    ModContent.ProjectileType<WitchkingHellfireFlame>(), ExpertDamage.Projectile(HellfireVolleyDamage), 0f,
                    Main.myPlayer, 2f, 1f, 0f);
                return;
            }
        }

        // Server: the flame(s) leave the void tip toward the nearest valid player (1, or a 40° fan of 3 in phase 2).
        private void ReleaseVoidFlames()
        {
            Vector2 voidTip = PuppetBackHandPosition + PuppetBackWeaponDirection * SwordTipReach;
            int targetIndex = NPC.target;
            float nearest = float.MaxValue;
            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player candidate = Main.player[i];
                if (!candidate.active || candidate.dead)
                {
                    continue;
                }
                float candidateDistance = candidate.Distance(voidTip);
                if (candidateDistance < nearest)
                {
                    nearest = candidateDistance;
                    targetIndex = i;
                }
            }

            Vector2 aim = (Main.player[targetIndex].Center - voidTip).SafeNormalize(new Vector2(NPC.direction, 0f));
            int count = 1;
            if (_phaseTwo)
            {
                count = 3;
            }
            float spread = MathHelper.ToRadians(VoidFlameFanDegrees);
            for (int i = 0; i < count; i++)
            {
                float offset = 0f;
                if (count > 1)
                {
                    offset = MathHelper.Lerp(-spread / 2f, spread / 2f, i / (float)(count - 1));
                }
                Vector2 velocity = aim.RotatedBy(offset) * WitchkingVoidFlame.LaunchSpeed;
                Projectile.NewProjectile(NPC.GetSource_FromThis(), voidTip, velocity, ModContent.ProjectileType<WitchkingVoidFlame>(),
                    ExpertDamage.Projectile(VoidFlameDamage), 0f, Main.myPlayer);
            }
        }

        // Fell Leap impact: both (or the void) blades come down in a 150° dust slash, with a dust burst under the feet.
        // Once per combo on each machine (pure decor): the base can report the landing on more than one tick.
        protected override void OnLeapSlamLanded(MeleeComboStep step)
        {
            if (Main.dedServ || _leapImpactSpawned)
            {
                return;
            }

            _leapImpactSpawned = true;
            SoundEngine.PlaySound(SoundID.Item70 with { Volume = 0.8f, Pitch = -0.3f }, NPC.Bottom);

            // Landing burst, three layers: fire/void body thrown out along the floor, fast white sparks, and a low
            // billowing dust cloud kicked up by the boots that outlives the flame.
            for (int i = 0; i < 34; i++)
            {
                int dustType = DustID.Torch;
                if (i % 2 == 0 || _phaseTwo)
                {
                    dustType = DustID.Shadowflame;
                }
                Dust burst = Dust.NewDustDirect(NPC.BottomLeft - new Vector2(16f, 8f), NPC.width + 32, 12, dustType, 0f, -2f, 40, default, Main.rand.NextFloat(1.0f, 1.45f));
                burst.velocity.X *= 3f;
                burst.noGravity = true;
            }
            for (int i = 0; i < 14; i++)
            {
                Vector2 sparkVelocity = new Vector2(Main.rand.NextFloat(-8f, 8f), Main.rand.NextFloat(-5f, -1f));
                Dust spark = Dust.NewDustPerfect(NPC.Bottom, DustID.Torch, sparkVelocity, 0, new Color(255, 230, 210), Main.rand.NextFloat(0.55f, 0.85f));
                spark.noGravity = true;
            }
            for (int i = 0; i < 10; i++)
            {
                Vector2 cloudPosition = NPC.Bottom + new Vector2(Main.rand.NextFloat(-24f, 24f), -4f);
                Vector2 cloudVelocity = new Vector2(Main.rand.NextFloat(-2.2f, 2.2f), Main.rand.NextFloat(-1f, -0.2f));
                Dust cloud = Dust.NewDustPerfect(cloudPosition, DustID.Smoke, cloudVelocity, 150, new Color(50, 40, 50), Main.rand.NextFloat(0.55f, 0.8f));
                cloud.noGravity = true;
                cloud.noLight = true;
                cloud.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
            }

            float sweep = MathHelper.ToRadians(150f) * NPC.direction;
            bool fireSwings = step.Hand != ComboHand.Back && !_phaseTwo;
            bool voidSwings = step.Hand != ComboHand.Front;
            if (fireSwings)
            {
                float fireRotation = PuppetWeaponDirection.ToRotation();
                SpawnSlashArcDust(PuppetHandPosition, fireRotation, sweep, fireBlade: true);
            }
            if (voidSwings)
            {
                float voidRotation = PuppetBackWeaponDirection.ToRotation();
                SpawnSlashArcDust(PuppetBackHandPosition, voidRotation, sweep, fireBlade: false);
            }
        }

        // The slash: every tick, fill the arc each swinging blade swept since the last tick with dust. Fire on the front
        // blade, void on the back. Only through the hit window, so emission ends where the damage does (the dust itself
        // lingers and fades); a Delayed back blade starts its slash when its own strike starts. Every machine, decor only.
        private void SpawnSlashDust(MeleeComboStep step, int elapsed, int total)
        {
            bool drawsSlash = (step.DamageMult > 0f || ActiveMeleeComboName == HellfireVolleyName) && step.Motion != ComboMotion.FlailBrace;
            if (Main.dedServ || !drawsSlash)
            {
                return;
            }

            float hitWindowEnd = step.HitWindowEnd > 0f ? step.HitWindowEnd : 0.5f;

            int backStartTick = 0;
            if (step.Hand == ComboHand.Both && step.BackArc == ComboBackArc.Delayed)
            {
                backStartTick = (int)Math.Round(step.BackDelayTicks * total / (float)Math.Max(1, step.AttackTicks));
            }

            bool fireSwings = step.Hand != ComboHand.Back && !_phaseTwo;
            bool voidSwings = step.Hand != ComboHand.Front && elapsed >= backStartTick;

            // Void Flame's cut is the cast itself: a far denser wake than an ordinary slash so it reads at range.
            int motesPerSubStep = 3;
            if (ActiveMeleeComboName == VoidFlameName)
            {
                motesPerSubStep = 7;
            }

            if (fireSwings)
            {
                float fireRotation = PuppetWeaponDirection.ToRotation();
                bool fireLive = elapsed > 0 && elapsed <= total * hitWindowEnd;
                if (fireLive)
                {
                    float swept = MathHelper.WrapAngle(fireRotation - _lastFireBladeRotation);
                    SpawnSlashArcDust(PuppetHandPosition, _lastFireBladeRotation, swept, fireBlade: true, motesPerSubStep);
                }
                _lastFireBladeRotation = fireRotation;
            }

            if (voidSwings)
            {
                float voidRotation = PuppetBackWeaponDirection.ToRotation();
                int voidElapsed = elapsed - backStartTick;
                bool voidLive = voidElapsed > 0 && voidElapsed <= (total - backStartTick) * hitWindowEnd;
                if (voidLive)
                {
                    float swept = MathHelper.WrapAngle(voidRotation - _lastVoidBladeRotation);
                    SpawnSlashArcDust(PuppetBackHandPosition, _lastVoidBladeRotation, swept, fireBlade: false, motesPerSubStep);
                }
                _lastVoidBladeRotation = voidRotation;
            }
        }

        // Fills the sector a blade swept (signed sweptAngle radians from fromRotation) with dust, biased to the tip where
        // the slash is widest, drifting along the swing. One sub-step per ~12px of tip travel so a fast swing leaves no
        // gaps. Under 0.01 rad (a held blade) nothing is drawn. Points inside solid tiles are skipped.
        // motesPerSubStep: body motes per sub-step (3 for an ordinary cut). Each sub-step also drops one near-white glint
        // at the very tip, so the leading edge of the arc is the brightest part of it.
        private void SpawnSlashArcDust(Vector2 hand, float fromRotation, float sweptAngle, bool fireBlade, int motesPerSubStep = 3)
        {
            if (Math.Abs(sweptAngle) < 0.01f)
            {
                return;
            }

            int mainDust = DustID.Shadowflame;
            int accentDust = DustID.PurpleTorch;
            Color glintTint = new Color(240, 220, 255);
            if (fireBlade)
            {
                mainDust = DustID.Torch;
                accentDust = DustID.InfernoFork;
                glintTint = new Color(255, 225, 190);
            }

            float tipTravel = Math.Abs(sweptAngle) * SwordTipReach;
            int subSteps = Math.Clamp((int)(tipTravel / 12f), 1, 12);
            float swingSign = Math.Sign(sweptAngle);

            for (int step = 1; step <= subSteps; step++)
            {
                float angle = fromRotation + sweptAngle * step / subSteps;
                Vector2 bladeDirection = angle.ToRotationVector2();
                Vector2 swingTangent = bladeDirection.RotatedBy(MathHelper.PiOver2 * swingSign);

                Vector2 tipPoint = hand + bladeDirection * SwordTipReach;
                Point tipTile = tipPoint.ToTileCoordinates();
                if (!WorldGen.SolidTile(tipTile.X, tipTile.Y))
                {
                    Dust glint = Dust.NewDustPerfect(tipPoint, accentDust, swingTangent * 2f, 0, glintTint, Main.rand.NextFloat(0.55f, 0.85f));
                    glint.noGravity = true;
                }

                for (int i = 0; i < motesPerSubStep; i++)
                {
                    // sqrt of a uniform roll: more of the dust lands toward the tip.
                    float alongFraction = (float)Math.Sqrt(Main.rand.NextFloat(0.1f, 1f));
                    Vector2 position = hand + bladeDirection * (alongFraction * SwordTipReach);
                    Point tile = position.ToTileCoordinates();
                    if (WorldGen.SolidTile(tile.X, tile.Y))
                    {
                        continue;
                    }

                    int dustType = mainDust;
                    if (Main.rand.NextBool(5))
                    {
                        dustType = accentDust;
                    }
                    Vector2 velocity = swingTangent * (1.5f * alongFraction) + Main.rand.NextVector2Circular(0.6f, 0.6f);
                    // 1.0 at the guard → 1.6 at the tip (≤ 1.92 after Terraria's ±20% jitter: no blocks).
                    float scale = MathHelper.Lerp(1f, 1.6f, alongFraction);
                    Dust slash = Dust.NewDustPerfect(position, dustType, velocity, 40, default, scale);
                    slash.noGravity = true;
                }
            }
        }

        protected override void DoComboMeleeHit(MeleeComboStep step)
        {
            // A flail step: release the head that has been orbiting as the tell (server; the release syncs). No blade
            // is armed: the flail projectile is the only hitbox.
            if (step.Motion == ComboMotion.FlailBrace)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient && TryGetMaceFlail(out Projectile flail)
                    && flail.ModProjectile is EnemyFlailProjectileBase flailHead)
                {
                    flailHead.ReleaseAuthoredPattern();
                }
                return;
            }

            if (step.DamageMult > 0f && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.65f, Pitch = -0.25f, PitchVariance = 0.15f }, NPC.Center);
            }
            base.DoComboMeleeHit(step);
        }

        protected override void DoMeleeAttack() { } // all melee is the combo pool
        protected override void DoRangedAttack() { }
        #endregion

        #region On-hit effects
        // Runs on the hit player's machine (PuppetMeleeHitbox.OnHitPlayer). The hand says which blade connected.
        public void OnHumanoidMeleeHit(Player target, PuppetHandSlot hand)
        {
            if (hand == PuppetHandSlot.Back)
            {
                ApplyVoidHit(target);
                return;
            }
            ApplyFireHit(target);
        }

        public void OnHumanoidMeleeHit(Player target)
        {
            ApplyFireHit(target);
        }

        // Fire: a pink burst in the Miasma colour, Miasma buildup, On Fire.
        public static void ApplyFireHit(Player target)
        {
            target.AddBuff(BuffID.OnFire, FireOnFireTicks);
            MiasmaBuildup.Apply(target);

            if (!Main.dedServ)
            {
                for (int i = 0; i < 20; i++)
                {
                    Dust pink = Dust.NewDustDirect(target.position, target.width, target.height, DustID.PinkTorch,
                        0f, 0f, 60, default, 1.4f);
                    pink.velocity = Main.rand.NextVector2Circular(3f, 3f);
                    pink.noGravity = true;
                }
            }
        }

        // Void: Weight of Shadow, Withered Armor, Withered Weapon. Shared with Void Flame and the phantom's blade.
        public static void ApplyVoidHit(Player target)
        {
            target.AddBuff(ModContent.BuffType<WeightOfShadow>(), VoidDebuffTicks);
            target.AddBuff(BuffID.WitheredArmor, VoidDebuffTicks);
            target.AddBuff(BuffID.WitheredWeapon, VoidDebuffTicks);
        }
        #endregion

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = 1;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Poisoned] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
        }

        public override void SetDefaults()
        {
            NPC.npcSlots = 5;
            NPC.aiStyle = -1;
            NPC.width = 20;
            NPC.height = 46;
            NPC.damage = 0; // puppet convention: only the blades, the whip and the spells hurt
            NPC.defense = 65;
            NPC.lifeMax = 170000; // pending BossDpsBands (the legacy boss died in 28s to the top weapon)
            NPC.HitSound = SoundID.NPCHit4;
            NPC.DeathSound = new SoundStyle("tsorcRevamp/Sounds/Lotr/WitchkingScream");
            NPC.value = 350000;
            NPC.knockBackResist = 0.15f; // poise dial; the PoiseProfiles entry (0.15 / 120) is authoritative
            NPC.rarity = 32;
            NPC.boss = true;
            // Allows the witchking to properly spawn in the arena
            NPC.lavaImmune = true;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.Witchking.DespawnHandler"), Color.Purple, DustID.PurpleTorch);

            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.Agility = 0.4f;
            globalNPC.DirectionalDodgeRolls = true;
            globalNPC.PreserveJumpFacingUntilLanding = true;
            // The legacy random knockback/teleport-on-hit (rolled client-side) is replaced by the Red Knight trims:
            // an occasional dodge roll is the only on-hit reaction (1 in 6, 120t apart).
            EvasiveProfile.RedKnight(globalNPC);
            globalNPC.EvasiveRetreatJump = false;
            globalNPC.EvasiveRetreatDash = false;
            globalNPC.EvasiveDodgeRoll = true;
            globalNPC.EvasiveTeleportAway = false;
            globalNPC.EvasiveOnHitChanceDenominator = 6;
            globalNPC.EvasiveOnHitCooldownTicks = 120;
            globalNPC.PoiseStaggerResetsAI = true;

            // Losing line of sight brings a void-smoke blink, so the cramped cave can't be used to kite him forever.
            globalNPC.CanTeleport = true;
            globalNPC.TeleportStyle = TeleportStyle.Aggressive;
            globalNPC.TeleportVisualStyle = TeleportVisualStyle.GreySmoke;
            // 30t total: no hidden hold after the telegraph, no second mist pair at the reveal.
            globalNPC.TeleportAppearanceDelay = 0;
            globalNPC.TeleportArrivalMistTime = 0;
            globalNPC.NavSearchRadius = 80;
            globalNPC.CanUseRopes = true;
        }

        //Never despawn except by timing out
        public override bool CheckActive()
        {
            return false;
        }

        public override void AI()
        {
            despawnHandler.TargetAndDespawn(NPC.whoAmI);
            if (!NPC.active || despawnHandler.IsDespawning)
            {
                return;
            }

            // A set-piece that was cut short (a stagger reset, a despawn reset) must not leave its kind behind.
            bool customEnded = _customKind != CustomKind.None && Phase != AttackPhase.Custom;
            if (customEnded && _customKind != CustomKind.Unmaking)
            {
                _customKind = CustomKind.None;
                _displayResetPending = true;
            }

            EquipHands();
            UpdateShield();
            TickSchedulers();
            TryStartSetPiece();

            base.AI();

            // The Unmaking is immune throughout; re-assert after the base tick in case anything cleared it.
            if (_unmakingStarted)
            {
                NPC.dontTakeDamage = true;
            }

            // Hellfire Plunge buries the blade in the floor: drawn in the behind-tiles pass so the tiles cover it.
            NPC.behindTiles = StaysBehindSolidTiles;

            // After a set-piece the held item is still its pose item (the base only re-picks it when a new attack
            // starts). The weapons stay drawn in neutral, so put the current melee weapon back in hand.
            bool neutral = Phase == AttackPhase.Idle || Phase == AttackPhase.CasualStroll || Phase == AttackPhase.ClosingDistance;
            if (_displayResetPending && neutral)
            {
                SetDisplayWeapon(MeleeWeaponItemType, swing: false);
                _displayResetPending = false;
            }

            TickPull();
            ApplyFightCurses();
            SpawnAmbientBladeDust();
            UpdateRestingMace();

            // Hellfire Volley's 60t hold: the cocked fire blade gathers a crimson flame at its tip, growing to the strike.
            bool volleyHold = Phase == AttackPhase.MeleeComboPause && ActiveMeleeComboName == HellfireVolleyName;
            if (volleyHold && !Main.dedServ)
            {
                float holdProgress = 1f - PhaseTimer / (float)VolleyHoldTicks;
                Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;
                Vector2 offset = Main.rand.NextVector2CircularEdge(40f, 40f) * (1f - holdProgress);
                Dust gather = Dust.NewDustPerfect(fireTip + offset, DustID.RedTorch, -offset * 0.1f, 60, default, 1.2f);
                gather.noGravity = true;
                Dust core = Dust.NewDustPerfect(fireTip, DustID.Shadowflame, Main.rand.NextVector2Circular(0.4f, 0.4f), 60, default, 0.8f + holdProgress * 1.2f);
                core.noGravity = true;
                Lighting.AddLight(fireTip, 0.8f * holdProgress, 0.1f * holdProgress, 0.05f * holdProgress);
            }

            if (_immuneTextCooldown > 0)
            {
                _immuneTextCooldown--;
            }

            DebugAttackLabel = SetPieceDebugLabel();
            Lighting.AddLight(NPC.Center, new Color(120, 60, 170).ToVector3() * 0.3f);
        }

        // Every peer equips the same hands from synced state: the void sword behind always; in front the fire sword
        // (phase 1), the mace (phase 2: never drawn as an icon), or the reverse-grip fire sword for Hellfire Plunge.
        private void EquipHands()
        {
            PuppetWeapon desiredFront = FireSword;
            if (_phaseTwo)
            {
                desiredFront = Mace;
            }
            if (_customKind == CustomKind.HellfirePlunge && Phase == AttackPhase.Custom)
            {
                desiredFront = ReverseFireSword;
            }

            if (FrontHandWeapon != desiredFront)
            {
                EquipWeapon(PuppetHandSlot.Front, desiredFront);
            }
            if (BackHandWeapon != VoidSword)
            {
                EquipWeapon(PuppetHandSlot.Back, VoidSword);
            }
        }

        private bool MaceWhipOut()
        {
            int whipType = ModContent.ProjectileType<WitchkingMaceWhip>();
            int grondType = ModContent.ProjectileType<WitchkingGrondMace>();
            int flailType = ModContent.ProjectileType<WitchkingMaceFlail>();
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                bool ours = projectile.active && (int)projectile.ai[0] == NPC.whoAmI;
                bool maceProjectile = projectile.type == whipType || projectile.type == grondType || projectile.type == flailType;
                if (ours && maceProjectile)
                {
                    return true;
                }
            }
            return false;
        }

        // Re-track the mid-combo lash aim through the readable part of its pause tell; lock for the last 10 ticks.
        public override void PostAI()
        {
            base.PostAI();

            bool trackingPauseTell = IsWhipActive
                && Phase == AttackPhase.MeleeComboPause
                && PhaseTimer > 10
                && NPC.HasValidTarget;
            if (trackingPauseTell)
            {
                _lockedWhipAim = CalculateWhipAim(Main.player[NPC.target]);
            }
        }

        #region Shield (DispelShadow gate + last stand)
        private void UpdateShield()
        {
            // A Barrow Blade / Forgotten Gaia Sword hit applies DispelShadow (an NPC buff, synced by vanilla). Once
            // broken the shield stays down until the last stand.
            if (NPC.HasBuff(ModContent.BuffType<Buffs.DispelShadow>()))
            {
                _defenseBroken = true;
            }

            // Below 10% the shield comes back once and must be dispelled again. Server decides and syncs both flags.
            bool lastStandReached = NPC.life > 0 && NPC.life < NPC.lifeMax * LastStandFraction;
            if (lastStandReached && !_lastStand && _defenseBroken && Main.netMode != NetmodeID.MultiplayerClient)
            {
                _lastStand = true;
                _defenseBroken = false;
                int dispelIndex = NPC.FindBuffIndex(ModContent.BuffType<Buffs.DispelShadow>());
                if (dispelIndex >= 0)
                {
                    NPC.DelBuff(dispelIndex);
                }
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.Witchking.Restore"), Color.Purple);
                NPC.netUpdate = true;
            }
        }

        public override void ModifyHitByItem(Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            ApplyShieldCap(ref modifiers);
        }

        public override void ModifyHitByProjectile(Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            ApplyShieldCap(ref modifiers);
        }

        private void ApplyShieldCap(ref NPC.HitModifiers modifiers)
        {
            if (_defenseBroken)
            {
                return;
            }

            modifiers.SetMaxDamage(1);

            // One "Immune" text per 30 ticks instead of one per hit (the legacy boss spammed dozens a second).
            if (_immuneTextCooldown <= 0)
            {
                _immuneTextCooldown = ImmuneTextIntervalTicks;
                Rectangle textArea = new Rectangle((int)NPC.Center.X, (int)NPC.Bottom.Y, 10, 10);
                CombatText.NewText(textArea, Color.Crimson, LangUtils.GetTextValue("NPCs.Witchking.Immune"), true, false);
            }
        }
        #endregion

        #region Set-piece scheduling
        // Server-only: queue shrieks as HP crosses each threshold, count down the set-piece cooldowns, and track how long
        // the player has hugged him (Backstep Re-entry's unlock).
        private void TickSchedulers()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            float lifeFraction = NPC.life / (float)NPC.lifeMax;
            while (_shrieksQueued < ShriekThresholds.Length && lifeFraction < ShriekThresholds[_shrieksQueued])
            {
                _shrieksQueued++;
                NPC.netUpdate = true;
            }

            if (_plungeCooldown > 0)
            {
                _plungeCooldown--;
            }
            if (_grondCooldown > 0)
            {
                _grondCooldown--;
            }

            // Hellfire rain keeps falling after the volley ends, whatever he does next; it stops with the Unmaking.
            if (_volleyRainShotsLeft > 0 && !_unmakingStarted && NPC.HasValidTarget)
            {
                _volleyRainTimer--;
                if (_volleyRainTimer <= 0)
                {
                    SpawnHellfireRainDrop(Main.player[NPC.target]);
                    _volleyRainShotsLeft--;
                    _volleyRainTimer = VolleyRainIntervalTicks;
                }
            }
            if (_phaseTwo && CountPhantoms() < PhantomCap && _summonCooldown > 0)
            {
                _summonCooldown--;
            }

            bool hugged = NPC.HasValidTarget && NPC.Distance(Main.player[NPC.target].Center) < HugDistance;
            if (hugged)
            {
                _huggedTicks = Math.Min(_huggedTicks + 1, HugTicksToUnlock * 2);
            }
            else
            {
                _huggedTicks = 0;
            }
        }

        private int PhantomCap => NPC.life < NPC.lifeMax * SecondPhantomHealthGate ? 2 : 1;

        private int CountPhantoms()
        {
            int phantomType = ModContent.NPCType<BarrowWightPhantom>();
            int count = 0;
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC other = Main.npc[i];
                if (other.active && other.type == phantomType && (int)other.ai[0] == NPC.whoAmI)
                {
                    count++;
                }
            }
            return count;
        }

        // Server-only. Priority: a queued shriek (the 50% one is the phase transition) > Barrow Summons > Grond's Toll >
        // Hellfire Plunge. Only from a free moment, so no set-piece ever cuts a swing short.
        private void TryStartSetPiece()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || _unmakingStarted || !NPC.HasValidTarget)
            {
                return;
            }

            bool free = Phase == AttackPhase.Idle || Phase == AttackPhase.CasualStroll || Phase == AttackPhase.ClosingDistance;
            if (!free)
            {
                return;
            }

            Player target = Main.player[NPC.target];
            float distance = NPC.Distance(target.Center);
            bool grounded = NPC.velocity.Y == 0f;

            if (_shrieksStarted < _shrieksQueued)
            {
                bool transition = _shrieksStarted == TransitionShriekIndex;
                _shrieksStarted++;
                if (transition)
                {
                    _summonPoint = PickSummonPoint(target);
                    BeginSetPiece(CustomKind.Transition, TransitionTotalTicks, ModContent.ItemType<WitchkingsSword>());
                    return;
                }
                BeginSetPiece(CustomKind.Shriek, ShriekTellTicks + ShriekHoldTicks, MeleeWeaponItemType);
                return;
            }

            bool summonReady = _phaseTwo && _summonCooldown <= 0 && CountPhantoms() < PhantomCap;
            if (summonReady)
            {
                _summonPoint = PickSummonPoint(target);
                _summonCooldown = SummonCooldownTicks;
                BeginSetPiece(CustomKind.BarrowSummons, SummonTotalTicks, MeleeWeaponItemType);
                return;
            }

            bool grondReady = _phaseTwo && _grondCooldown <= 0 && grounded && NPC.life < NPC.lifeMax * GrondHealthGate;
            if (grondReady)
            {
                _grondCooldown = GrondCooldownTicks;
                BeginSetPiece(CustomKind.GrondsToll, WitchkingGrondMace.TotalTicks, MeleeWeaponItemType);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), PuppetHandPosition, Vector2.Zero,
                    ModContent.ProjectileType<WitchkingGrondMace>(), ExpertDamage.Projectile(GrondHeadDamage), 6f,
                    Main.myPlayer, NPC.whoAmI, NPC.target);
                return;
            }

            bool plungeReady = _plungeCooldown <= 0 && grounded && distance >= PlungeMinRange;
            if (plungeReady)
            {
                _plungeCooldown = PlungeCooldownTicks;

                // Wave count: the server rolls it here and it reaches clients in SendExtraAI (_plungeWallCount).
                bool lowHealth = NPC.life <= NPC.lifeMax * PlungeLowHealthFraction;
                if (lowHealth)
                {
                    _plungeWallCount = Main.rand.Next(PlungeWavesMinLow, PlungeWavesMaxLow + 1);
                }
                else
                {
                    _plungeWallCount = Main.rand.Next(PlungeWavesMinHigh, PlungeWavesMaxHigh + 1);
                }

                int lastEruption = PlungeEruptionTick(_plungeWallCount - 1);
                BeginSetPiece(CustomKind.HellfirePlunge, lastEruption + PlungeHoldTicks + PlungePullTicks, ModContent.ItemType<WitchkingsSword>());
            }
        }

        private void BeginSetPiece(CustomKind kind, int totalTicks, int poseItemType)
        {
            _customKind = kind;
            _customTotalTicks = totalTicks;
            _customElapsed = 0;
            StartCustomAttack(totalTicks, poseItemType, swingPose: true);
            NPC.netUpdate = true;
            RequestNetworkSnapshot();
        }

        // ≥ 8 tiles from every player, about 10 tiles to the side of him away from his target (the other side if that is
        // too close to someone); the phantom passes through walls, so a point inside rock is still valid.
        private Vector2 PickSummonPoint(Player target)
        {
            float awaySide = Math.Sign(NPC.Center.X - target.Center.X);
            if (awaySide == 0f)
            {
                awaySide = 1f;
            }

            Vector2[] candidates =
            {
                NPC.Center + new Vector2(awaySide * 160f, -40f),
                NPC.Center + new Vector2(-awaySide * 160f, -40f),
                NPC.Center + new Vector2(0f, -120f),
            };
            foreach (Vector2 candidate in candidates)
            {
                bool clearOfPlayers = true;
                for (int i = 0; i < Main.maxPlayers; i++)
                {
                    Player player = Main.player[i];
                    if (player.active && !player.dead && player.Distance(candidate) < SummonMinPlayerDistance)
                    {
                        clearOfPlayers = false;
                        break;
                    }
                }
                if (clearOfPlayers)
                {
                    return candidate;
                }
            }
            return candidates[0];
        }

        private string SetPieceDebugLabel()
        {
            if (Phase != AttackPhase.Custom)
            {
                return null;
            }

            switch (_customKind)
            {
                case CustomKind.Shriek:
                    return "Nazgûl Shriek";
                case CustomKind.Transition:
                    return "The Black Captain's Mace";
                case CustomKind.BarrowSummons:
                    return "Barrow Summons";
                case CustomKind.HellfirePlunge:
                    return $"Hellfire Plunge ({_plungeWallCount} wave{(_plungeWallCount > 1 ? "s" : "")})";
                case CustomKind.GrondsToll:
                    return "Grond's Toll";
                case CustomKind.Unmaking:
                    return $"The Unmaking ({_customElapsed}/{UnmakingBuildTicks})";
            }
            return null;
        }
        #endregion

        #region Set-pieces
        protected override bool CustomAttackCommitted
        {
            get
            {
                switch (_customKind)
                {
                    case CustomKind.Shriek:
                    case CustomKind.Transition:
                    case CustomKind.BarrowSummons:
                    case CustomKind.Unmaking:
                        return true;
                    // Armoured through the raise and the plunge; the 90t with the blade in the floor is the window to
                    // break his poise — a stagger cancels the walls.
                    case CustomKind.HellfirePlunge:
                        return _customElapsed < PlungeImpactTick;
                    case CustomKind.GrondsToll:
                        return _customElapsed < WitchkingGrondMace.ImpactTick;
                }
                return false;
            }
        }

        protected override float? CustomWeaponRotation
        {
            get
            {
                int elapsed = _customElapsed;
                switch (_customKind)
                {
                    case CustomKind.Shriek:
                        return WeaponsRaisedStraightUp;
                    case CustomKind.Transition:
                        if (elapsed < TransitionMaceTick)
                        {
                            return WeaponsRaisedStraightUp;
                        }
                        return null;
                    case CustomKind.HellfirePlunge:
                        return PlungeArmRotation(elapsed);
                    case CustomKind.GrondsToll:
                        if (elapsed < WitchkingGrondMace.SlamStartTick)
                        {
                            return WeaponsRaisedStraightUp;
                        }
                        if (elapsed < WitchkingGrondMace.ImpactTick + 20)
                        {
                            float slam = (elapsed - WitchkingGrondMace.SlamStartTick) / (float)(WitchkingGrondMace.ImpactTick - WitchkingGrondMace.SlamStartTick);
                            return MathHelper.Lerp(WeaponsRaisedStraightUp, CutLowPose, MathHelper.Clamp(slam, 0f, 1f));
                        }
                        return null;
                    case CustomKind.Unmaking:
                        return ArmLevelForward;
                }
                return null;
            }
        }

        protected override float? CustomBackWeaponRotation
        {
            get
            {
                int elapsed = _customElapsed;
                switch (_customKind)
                {
                    case CustomKind.Shriek:
                        return WeaponsRaisedStraightUp;
                    case CustomKind.Transition:
                        if (elapsed < TransitionMaceTick)
                        {
                            return WeaponsRaisedStraightUp;
                        }
                        return null;
                    case CustomKind.BarrowSummons:
                        if (elapsed < SummonRaiseTicks)
                        {
                            return WeaponsRaisedStraightUp;
                        }
                        return null;
                    case CustomKind.Unmaking:
                        return ArmLevelBackward;
                }
                return null;
            }
        }

        // Hellfire Plunge arm: raise overhead → strike down to level-forward (the reverse-grip blade then points
        // straight down into the floor) → hold → pull back to the carry.
        private float PlungeArmRotation(int elapsed)
        {
            int pullStart = _customTotalTicks - PlungePullTicks;
            if (elapsed < PlungeRaiseTicks)
            {
                float raise = MathHelper.SmoothStep(0f, 1f, elapsed / (float)PlungeRaiseTicks);
                return MathHelper.Lerp(MeleeCarryRotation, CutHighPose, raise);
            }
            if (elapsed < PlungeImpactTick)
            {
                float strike = (elapsed - PlungeRaiseTicks) / (float)PlungeStrikeTicks;
                float eased = strike * strike; // accelerates into the floor
                return MathHelper.Lerp(CutHighPose, ArmLevelForward, eased);
            }
            if (elapsed < pullStart)
            {
                return ArmLevelForward;
            }
            float pull = MathHelper.SmoothStep(0f, 1f, (elapsed - pullStart) / (float)PlungePullTicks);
            return MathHelper.Lerp(ArmLevelForward, MeleeCarryRotation, pull);
        }

        protected override void DoCustomTick(int ticksRemaining)
        {
            _customElapsed = _customTotalTicks - ticksRemaining;
            int elapsed = _customElapsed;

            switch (_customKind)
            {
                case CustomKind.Shriek:
                    TickShriekTell(elapsed);
                    if (elapsed == ShriekTellTicks)
                    {
                        ReleaseShriek();
                    }
                    break;
                case CustomKind.Transition:
                    TickTransition(elapsed);
                    break;
                case CustomKind.BarrowSummons:
                    TickSummonColumn(elapsed, SummonRaiseTicks);
                    if (elapsed == SummonRaiseTicks)
                    {
                        SpawnPhantom();
                    }
                    break;
                case CustomKind.HellfirePlunge:
                    TickHellfirePlunge(elapsed);
                    break;
                case CustomKind.Unmaking:
                    TickUnmaking(elapsed);
                    break;
            }

            if (ticksRemaining == 1 && _customKind != CustomKind.Unmaking)
            {
                _customKind = CustomKind.None;
                _displayResetPending = true;
            }
        }

        // Violet motes converge on him from a shrinking ring, so the release reads as power gathering.
        private void TickShriekTell(int elapsed)
        {
            if (elapsed >= ShriekTellTicks || Main.dedServ)
            {
                return;
            }

            // 2 -> 6 motes/t from a 200px ring collapsing onto him, with a pale glint on his raised blades' tips once the
            // ring is half closed, so the scream (and its pull) is called from across the arena.
            float tellProgress = elapsed / (float)ShriekTellTicks;
            float collapse = 1f - tellProgress;
            int moteCount = 2 + (int)(tellProgress * 4f);
            for (int i = 0; i < moteCount; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(200f, 200f) * collapse;
                Dust mote = Dust.NewDustPerfect(NPC.Center + offset, DustID.ShadowbeamStaff, -offset * 0.05f, 40, default, Main.rand.NextFloat(1.0f, 1.35f));
                mote.noGravity = true;
            }
            if (tellProgress > 0.5f)
            {
                Vector2 raisedTip = PuppetBackHandPosition + PuppetBackWeaponDirection * SwordTipReach;
                Dust glint = Dust.NewDustPerfect(raisedTip, DustID.PurpleTorch, new Vector2(0f, -1f), 0, new Color(240, 220, 255), 0.8f);
                glint.noGravity = true;
            }
        }

        // The legacy scream's own sound, dust, flash and shockwave; the effect projectiles are spawned once, by the
        // server (the legacy AI() spawned one copy per machine). Starts the 8s pull — permanent at the last stand.
        private void ReleaseShriek()
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/Lotr/WitchkingScream"), NPC.Center);
                // The legacy scream's two radial bursts (dust 114 CrimsonSpray and 130 Firework_Red), unchanged.
                for (int i = 0; i < 20; i++)
                {
                    Vector2 firstSpeed = Main.rand.NextVector2Circular(30f, 30f);
                    Dust.NewDustDirect(NPC.Center, 0, 0, DustID.CrimsonSpray, firstSpeed.X, firstSpeed.Y, 0, default, 2f).noGravity = true;
                    Vector2 secondSpeed = Main.rand.NextVector2Circular(30f, 30f);
                    Dust.NewDustDirect(NPC.Center, 0, 0, DustID.Firework_Red, secondSpeed.X, secondSpeed.Y, 0, default, 2f).noGravity = true;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<ExplosionFlash>(), 0, 0, Main.myPlayer, 550, 20);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                    ModContent.ProjectileType<ShockwaveEffect>(), 0, 0, Main.myPlayer, 520, 60);
            }

            _pullTicksRemaining = PullTicks;
            _pullPermanent = _lastStand;
        }

        // The Black Captain's Mace: shriek (0–40 tell, release at 40), the fire blade gutters and its embers implode
        // into the hand (40–90), the mace drops out of void smoke at 90 (phase 2 begins on every peer on this tick),
        // the void-smoke column builds over the summon point (90–120) and the first phantom rises at 120.
        private void TickTransition(int elapsed)
        {
            TickShriekTell(elapsed);
            if (elapsed == ShriekTellTicks)
            {
                ReleaseShriek();
            }

            bool guttering = elapsed > ShriekTellTicks && elapsed < TransitionMaceTick;
            if (guttering && !Main.dedServ)
            {
                Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;
                float flare = 1f - (elapsed - ShriekTellTicks) / (float)(TransitionMaceTick - ShriekTellTicks);
                Vector2 offset = Main.rand.NextVector2Circular(40f, 40f) * flare;
                Dust ember = Dust.NewDustPerfect(fireTip + offset, DustID.Torch, (PuppetHandPosition - (fireTip + offset)) * 0.06f, 40, default, 1.6f * flare + 0.4f);
                ember.noGravity = true;
            }

            if (elapsed == TransitionMaceTick)
            {
                // The held item must follow the hand: the base re-applies the Custom pose item every tick, and the back
                // void sword only draws while the held item matches the front weapon. So restart the rest of the
                // set-piece posed with the mace (PhaseTimer becomes 59 after this tick's decrement → elapsed 91 next).
                _phaseTwo = true;
                StartCustomAttack(TransitionTotalTicks - TransitionMaceTick, ModContent.ItemType<WitchkingMace>(), swingPose: true);
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.netUpdate = true;
                }
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item153 with { Volume = 0.9f, Pitch = -0.5f }, PuppetHandPosition);
                    for (int i = 0; i < 30; i++)
                    {
                        Dust smoke = Dust.NewDustDirect(PuppetHandPosition - new Vector2(12f), 24, 24, DustID.Wraith, 0f, 0f, 100, default, 1.6f);
                        smoke.velocity = Main.rand.NextVector2Circular(3f, 3f);
                        smoke.noGravity = true;
                    }
                }
            }

            if (elapsed >= TransitionMaceTick)
            {
                TickSummonColumn(elapsed - TransitionMaceTick, TransitionSummonTick - TransitionMaceTick);
            }
            if (elapsed == TransitionSummonTick)
            {
                _summonCooldown = SummonCooldownTicks;
                SpawnPhantom();
            }
        }

        // A column of void smoke rising at the summon point, thickening until the phantom appears.
        private void TickSummonColumn(int elapsed, int buildTicks)
        {
            if (elapsed > buildTicks || Main.dedServ)
            {
                return;
            }

            float build = elapsed / (float)Math.Max(1, buildTicks);
            int count = 1 + (int)(4f * build);
            for (int i = 0; i < count; i++)
            {
                Vector2 position = _summonPoint + new Vector2(Main.rand.NextFloat(-14f, 14f), Main.rand.NextFloat(-40f, 40f));
                Dust smoke = Dust.NewDustPerfect(position, DustID.Wraith, new Vector2(0f, -1.6f), 100, default, 1.4f);
                smoke.noGravity = true;
                if (Main.rand.NextBool(3))
                {
                    Dust wisp = Dust.NewDustPerfect(position, DustID.Shadowflame, new Vector2(0f, -1.2f), 80, default, 1.1f);
                    wisp.noGravity = true;
                }
            }
            Lighting.AddLight(_summonPoint, 0.3f * build, 0.1f * build, 0.45f * build);
        }

        private void SpawnPhantom()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            NPC.NewNPC(NPC.GetSource_FromAI(), (int)_summonPoint.X, (int)_summonPoint.Y + 23,
                ModContent.NPCType<BarrowWightPhantom>(), 0, NPC.whoAmI);
        }

        // Elapsed tick on which wave waveIndex (0-based) erupts: the first after the 90t build, then every 45t.
        private static int PlungeEruptionTick(int waveIndex)
        {
            return PlungeImpactTick + PlungeBuildTicks + PlungeWallIntervalTicks * waveIndex;
        }

        // Hellfire Plunge: at the impact the blade is in the floor; flame builds up out of the ground around it for
        // 90t, then the walls erupt both ways, again every 45t until the rolled wave count is spent.
        private void TickHellfirePlunge(int elapsed)
        {
            float floorY = (int)(NPC.Bottom.Y / 16f) * 16f;
            Vector2 bladePoint = new Vector2(PuppetHandPosition.X, floorY);

            // Raise: crimson embers gather on the fire tip as the reverse-gripped blade goes up, so the plunge is called
            // before it falls. Ramps 1 → 3 motes/t with a white-hot glint at the tip.
            bool raising = elapsed < PlungeImpactTick;
            if (raising && !Main.dedServ)
            {
                float raiseProgress = elapsed / (float)PlungeImpactTick;
                Vector2 fireTip = PuppetHandPosition + PuppetWeaponDirection * SwordTipReach;
                int gatherCount = 1 + (int)(raiseProgress * 2.5f);
                for (int i = 0; i < gatherCount; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(48f, 48f) * (1f - raiseProgress * 0.7f);
                    Dust gather = Dust.NewDustPerfect(fireTip + offset, DustID.RedTorch, -offset * 0.09f, 40, default, Main.rand.NextFloat(1.0f, 1.4f));
                    gather.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(fireTip, DustID.Torch, Main.rand.NextVector2Circular(0.6f, 0.6f), 0, new Color(255, 230, 200), 0.5f + raiseProgress * 0.6f);
                glint.noGravity = true;
            }

            if (elapsed == PlungeImpactTick && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item70 with { Volume = 0.9f, Pitch = -0.5f }, bladePoint);

                // Three layers: a body of crimson/shadow flame thrown up off the floor, fast white-hot sparks, and slow
                // black smoke that billows (fadeIn above spawn scale) and outlives the flame.
                for (int i = 0; i < 34; i++)
                {
                    int bodyDust = DustID.RedTorch;
                    if (i % 4 == 0)
                    {
                        bodyDust = DustID.Shadowflame;
                    }
                    Vector2 bodyVelocity = new Vector2(Main.rand.NextFloat(-4.5f, 4.5f), Main.rand.NextFloat(-5f, -1f));
                    Dust body = Dust.NewDustPerfect(bladePoint, bodyDust, bodyVelocity, 40, default, Main.rand.NextFloat(1.0f, 1.5f));
                    body.noGravity = true;
                }
                for (int i = 0; i < 18; i++)
                {
                    Vector2 sparkVelocity = new Vector2(Main.rand.NextFloat(-7f, 7f), Main.rand.NextFloat(-8f, -2f));
                    Dust spark = Dust.NewDustPerfect(bladePoint, DustID.Torch, sparkVelocity, 0, new Color(255, 225, 190), Main.rand.NextFloat(0.55f, 0.9f));
                    spark.noGravity = true;
                }
                for (int i = 0; i < 12; i++)
                {
                    Vector2 smokeVelocity = new Vector2(Main.rand.NextFloat(-1.6f, 1.6f), Main.rand.NextFloat(-1.8f, -0.4f));
                    Dust smoke = Dust.NewDustPerfect(bladePoint, DustID.Smoke, smokeVelocity, 150, new Color(40, 20, 24), Main.rand.NextFloat(0.55f, 0.8f));
                    smoke.noGravity = true;
                    smoke.noLight = true;
                    smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
                }
            }

            int lastEruption = PlungeEruptionTick(_plungeWallCount - 1);
            bool building = elapsed > PlungeImpactTick && elapsed <= lastEruption;
            if (building && !Main.dedServ)
            {
                // 0..1 toward the next eruption: across the 90t build for the first wave, across 45t for each after.
                float wallBuild;
                int firstEruption = PlungeEruptionTick(0);
                if (elapsed <= firstEruption)
                {
                    wallBuild = (elapsed - PlungeImpactTick) / (float)PlungeBuildTicks;
                }
                else
                {
                    int sinceFirst = elapsed - firstEruption;
                    wallBuild = (sinceFirst % PlungeWallIntervalTicks) / (float)PlungeWallIntervalTicks;
                }

                // Flame climbing out of the floor round the blade, 2 → 6 motes/t, widening as the wave nears, plus sparks
                // that leap higher than the flame tips and a smoke wisp every other tick.
                int flameCount = 2 + (int)(4f * wallBuild);
                for (int i = 0; i < flameCount; i++)
                {
                    Vector2 position = bladePoint + new Vector2(Main.rand.NextFloat(-24f, 24f) * (0.4f + wallBuild), 0f);
                    // Crimson and shadow, matching the Destined Death walls this builds into.
                    int flameDust = DustID.RedTorch;
                    if (Main.rand.NextBool(3))
                    {
                        flameDust = DustID.Shadowflame;
                    }
                    Vector2 flameVelocity = new Vector2(0f, -Main.rand.NextFloat(1f, 3f + 4f * wallBuild));
                    Dust flame = Dust.NewDustPerfect(position, flameDust, flameVelocity, 40, default, 1.05f + wallBuild * 0.55f);
                    flame.noGravity = true;
                }

                int sparkCount = 1 + (int)(wallBuild * 1.5f);
                for (int i = 0; i < sparkCount; i++)
                {
                    Vector2 sparkPosition = bladePoint + new Vector2(Main.rand.NextFloat(-16f, 16f), -2f);
                    Vector2 sparkVelocity = new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), -Main.rand.NextFloat(4f, 7f + 3f * wallBuild));
                    Dust spark = Dust.NewDustPerfect(sparkPosition, DustID.Torch, sparkVelocity, 15, new Color(255, 225, 190), Main.rand.NextFloat(0.55f, 0.85f));
                    spark.noGravity = true;
                }

                if (elapsed % 2 == 0)
                {
                    Vector2 smokePosition = bladePoint + new Vector2(Main.rand.NextFloat(-20f, 20f), -8f);
                    Dust smoke = Dust.NewDustPerfect(smokePosition, DustID.Smoke, new Vector2(0f, -1.4f), 150, new Color(40, 20, 24), 0.6f);
                    smoke.noGravity = true;
                    smoke.noLight = true;
                    smoke.fadeIn = Main.rand.NextFloat(1.35f, 1.7f);
                }

                Lighting.AddLight(bladePoint, 0.9f * wallBuild, 0.4f * wallBuild, 0.1f * wallBuild);
            }

            bool eruption = false;
            for (int wave = 0; wave < _plungeWallCount; wave++)
            {
                if (elapsed == PlungeEruptionTick(wave))
                {
                    eruption = true;
                }
            }
            if (eruption && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Vector2 wallCenter = new Vector2(bladePoint.X, floorY - WitchkingFireWall.WallHeight / 2f);
                int wallType = ModContent.ProjectileType<WitchkingFireWall>();
                int wallDamage = ExpertDamage.Projectile(HellfireWallDamage);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), wallCenter, Vector2.Zero, wallType, wallDamage, 0f, Main.myPlayer, 1f, floorY);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), wallCenter, Vector2.Zero, wallType, wallDamage, 0f, Main.myPlayer, -1f, floorY);
            }
        }
        #endregion

        #region The Unmaking (death)
        // GRK's CheckDead pattern: lethal damage pins him at 1 HP, immune, and starts the set-piece; on the burst tick
        // the server lets him die, so OnKill, loot and the boss-down flags land with the skulls.
        public override bool CheckDead()
        {
            if (_unmakingComplete)
            {
                return base.CheckDead();
            }

            if (!_unmakingStarted)
            {
                _unmakingStarted = true;
                NPC.dontTakeDamage = true;
                NPC.velocity = Vector2.Zero;
                _pullTicksRemaining = 0;
                _pullPermanent = false;
                BeginSetPiece(CustomKind.Unmaking, UnmakingBuildTicks + UnmakingSlackTicks, MeleeWeaponItemType);
            }

            NPC.life = 1;
            return false;
        }

        // Arms spread to both sides, black dust spiralling in from a shrinking ring for 3s, light failing; then fifty
        // skulls 7.2° apart, the scream, and death on the same tick.
        private void TickUnmaking(int elapsed)
        {
            NPC.velocity.X = 0f;
            float build = MathHelper.Clamp(elapsed / (float)UnmakingBuildTicks, 0f, 1f);

            if (!Main.dedServ && elapsed < UnmakingBuildTicks)
            {
                if (elapsed == 0 || elapsed == 120)
                {
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.7f, Pitch = -0.8f }, NPC.Center);
                }

                int count = 1 + (int)(5f * build);
                float radius = MathHelper.Lerp(240f, 30f, build);
                for (int i = 0; i < count; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
                    Vector2 inward = -offset * 0.04f + offset.RotatedBy(MathHelper.PiOver2) * 0.02f;
                    Dust darkness = Dust.NewDustPerfect(NPC.Center + offset, DustID.Wraith, inward, 100, Color.Black, 1.4f);
                    darkness.noGravity = true;
                }
                Lighting.AddLight(NPC.Center, new Color(120, 60, 170).ToVector3() * (0.6f * (1f - build)));
            }

            if (elapsed != UnmakingBuildTicks)
            {
                return;
            }

            if (!Main.dedServ)
            {
                for (int i = 0; i < 60; i++)
                {
                    Dust burst = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.Wraith, 0f, 0f, 60, Color.Black, 2f);
                    burst.velocity = Main.rand.NextVector2Circular(9f, 9f);
                    burst.noGravity = true;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                ModContent.ProjectileType<ExplosionFlash>(), 0, 0, Main.myPlayer, 450, 20);
            int skullDamage = ExpertDamage.Projectile(DeathSkullDamage);
            float step = MathHelper.TwoPi / DeathSkullCount;
            for (int i = 0; i < DeathSkullCount; i++)
            {
                float angle = i * step + Main.rand.NextFloat(-0.026f, 0.026f); // ±1.5° jitter
                Vector2 velocity = angle.ToRotationVector2() * WitchkingDeathSkull.Speed;
                Projectile.NewProjectile(NPC.GetSource_Death(), NPC.Center, velocity,
                    ModContent.ProjectileType<WitchkingDeathSkull>(), skullDamage, 0f, Main.myPlayer);
            }

            _unmakingComplete = true;
            NPC.dontTakeDamage = false;
            NPC.life = 0;
            NPC.checkDead();
        }
        #endregion

        // The pull runs on each client for its OWN player (the owner of that velocity), only within 60 tiles. Same
        // formula as the legacy Pull(): stronger as he weakens and the further away you are; vertical pull only while
        // airborne (avoids the no-jump bug with Torn Wings).
        private void TickPull()
        {
            if (_pullTicksRemaining <= 0 && !_pullPermanent)
            {
                return;
            }

            if (_pullTicksRemaining > 0)
            {
                _pullTicksRemaining--;
            }

            if (Main.dedServ)
            {
                return;
            }

            Player player = Main.LocalPlayer;
            if (!player.active || player.dead || NPC.Distance(player.Center) > PullRadius)
            {
                return;
            }

            float xDiff = player.Center.X - NPC.Center.X;
            float yDiff = player.Center.Y - NPC.Center.Y;
            float xSign = Math.Sign(xDiff);
            float ySign = Math.Sign(yDiff);

            // 1.25 per shriek played (the legacy 1-5 range).
            float strength = 1.25f * _shrieksStarted;

            player.velocity.X -= (xDiff / 4000f + strength * 0.050f * xSign) * (1f + strength * 0.115f);
            if (player.velocity.Y != 0f)
            {
                player.velocity.Y -= yDiff / 800f + strength * 0.03f * ySign;
            }

            player.AddBuff(ModContent.BuffType<WitchkingsGrasp>(), 5, false);
            player.GetModPlayer<tsorcRevampPlayer>().PullStrength = (int)strength;

            // Dust streaming off the player toward him, denser as the pull strengthens.
            Rectangle playerRect = new Rectangle(0, 0, 20, 45);
            for (int x = 0; x < (int)strength; x++)
            {
                Vector2 dustPosition = player.position + Main.rand.NextVector2FromRectangle(playerRect);
                Vector2 velocity = new Vector2(10f, 0).RotatedBy(dustPosition.AngleTo(NPC.Center)) * Main.rand.NextFloat(1f, Math.Abs(xDiff) / 45f);
                dustPosition += velocity;
                Dust.NewDustPerfect(dustPosition, DustID.ShadowbeamStaff, velocity, Scale: Main.rand.NextFloat(0.8f, 1.5f)).noGravity = true;
            }
        }

        // Abyss: every client re-applies a short Abyss to its own player while he's alive and near, so it ends by
        // itself ~1s after he dies or despawns, clears on death and catches late joiners. Anti-flight on the
        // targeted player's own machine, GRK's pattern. The Covenant of Artorias still cures Abyss.
        private void ApplyFightCurses()
        {
            if (Main.dedServ)
            {
                return;
            }

            Player player = Main.LocalPlayer;
            if (!player.active || player.dead)
            {
                return;
            }

            float distance = NPC.Distance(player.Center);
            if (distance < AbyssCurseRadius)
            {
                player.AddBuff(ModContent.BuffType<Abyss>(), AbyssRefreshTicks);
            }

            if (NPC.target == Main.myPlayer && distance < AntiFlightRadius)
            {
                player.AddBuff(ModContent.BuffType<TornWings>(), 60, false);
                player.AddBuff(ModContent.BuffType<GrappleMalfunction>(), 60, false);
            }
        }

        // Identity at a glance: fire along the whole fire blade (phase 1, and the re-formed blade of a plunge) and void
        // along the whole void blade, every tick they're drawn.
        private void SpawnAmbientBladeDust()
        {
            if (Main.dedServ)
            {
                return;
            }

            bool fireBladeOut = !_phaseTwo || _customKind == CustomKind.HellfirePlunge;
            if (fireBladeOut)
            {
                SpawnBladeLengthDust(PuppetHandPosition, PuppetWeaponDirection, DustID.Torch, 1.1f);
            }

            SpawnBladeLengthDust(PuppetBackHandPosition, PuppetBackWeaponDirection, DustID.Shadowflame, 1f);
        }

        // Two dusts a tick at random points from just past the guard (25% of reach) to the tip, drifting up. Points
        // inside solid tiles (the buried half of a plunged blade) are skipped so nothing burns through the floor.
        private static void SpawnBladeLengthDust(Vector2 hand, Vector2 bladeDirection, int dustType, float scale)
        {
            for (int i = 0; i < 2; i++)
            {
                float along = Main.rand.NextFloat(0.25f, 1f) * SwordTipReach;
                Vector2 position = hand + bladeDirection * along + Main.rand.NextVector2Circular(3f, 3f);
                Point tile = position.ToTileCoordinates();
                if (WorldGen.SolidTile(tile.X, tile.Y))
                {
                    continue;
                }

                Vector2 velocity = new Vector2(Main.rand.NextFloat(-0.3f, 0.3f), Main.rand.NextFloat(-1f, -0.4f));
                Dust blade = Dust.NewDustPerfect(position, dustType, velocity, 60, default, scale * Main.rand.NextFloat(0.8f, 1.2f));
                blade.noGravity = true;
            }
        }

        // The flail draws its first ticks sliding out of the resting head (client decor). Null when none is shown.
        internal Vector2? RestingMaceHeadForDraw
        {
            get
            {
                if (!_restingMaceValid)
                {
                    return null;
                }
                return _restingMaceHead;
            }
        }

        // The resting chain shows in phase 2 whenever the mace is in his hand and not out as the whip or Grond, and he
        // isn't hidden inside a teleport.
        private bool RestingMaceShown =>
            _phaseTwo
            && FrontHandWeapon == Mace
            && NPC.alpha < 255
            && !MaceWhipOut();

        // Client-only rope sim for the resting mace head: gravity, rests on solid floor with friction, held within
        // RestingChainLength of the hand. Re-seeded behind him whenever it reappears or the hand jumps (a teleport).
        // Dragging along the floor throws sparks; the head smoulders Blight like the whip's.
        private void UpdateRestingMace()
        {
            if (Main.dedServ || !RestingMaceShown)
            {
                _restingMaceValid = false;
                return;
            }

            Vector2 hand = PuppetHandPosition;
            bool handJumped = _restingMaceValid && Vector2.Distance(hand, _restingMaceHead) > RestingChainLength * 3f;
            if (!_restingMaceValid || handJumped)
            {
                _restingMaceHead = hand + new Vector2(-NPC.direction * RestingChainLength * 0.7f, 12f);
                _restingMaceVelocity = Vector2.Zero;
                _restingMaceValid = true;
                for (int i = 0; i < 12; i++)
                {
                    Dust puff = Dust.NewDustPerfect(_restingMaceHead + Main.rand.NextVector2Circular(10f, 10f), DustID.Wraith,
                        Main.rand.NextVector2Circular(1.5f, 1.5f), 60, default, Main.rand.NextFloat(1.0f, 1.3f));
                    puff.noGravity = true;
                }
            }

            Vector2 previous = _restingMaceHead;
            _restingMaceVelocity.Y = Math.Min(_restingMaceVelocity.Y + RestingHeadGravity, 10f);
            Vector2 next = previous + _restingMaceVelocity;

            // Floor: the ball's bottom on a solid tile (or a platform top) stops the fall and drags with friction.
            Point floorTile = (next + new Vector2(0f, RestingHeadRadius)).ToTileCoordinates();
            Tile tile = Framing.GetTileSafely(floorTile.X, floorTile.Y);
            bool floorSolid = tile.HasTile && !tile.IsActuated && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]);
            bool onFloor = false;
            if (floorSolid && _restingMaceVelocity.Y >= 0f)
            {
                next.Y = floorTile.Y * 16f - RestingHeadRadius;
                onFloor = true;
            }

            // Chain: never further than RestingChainLength from the hand; the hand drags it along.
            Vector2 fromHand = next - hand;
            float chainDistance = fromHand.Length();
            if (chainDistance > RestingChainLength)
            {
                next = hand + fromHand / chainDistance * RestingChainLength;
            }

            _restingMaceVelocity = next - previous;
            if (onFloor)
            {
                _restingMaceVelocity.Y = 0f;
                _restingMaceVelocity.X *= RestingHeadFloorFriction;
            }
            _restingMaceHead = next;

            // Scrape sparks off the floor behind the dragged head, thrown up and back.
            bool dragging = onFloor && Math.Abs(_restingMaceVelocity.X) > RestingDragSparkSpeed;
            if (dragging)
            {
                Vector2 contact = _restingMaceHead + new Vector2(0f, RestingHeadRadius - 2f);
                Vector2 sparkVelocity = new Vector2(-_restingMaceVelocity.X * 0.8f + Main.rand.NextFloat(-0.6f, 0.6f), -Main.rand.NextFloat(1.5f, 3.5f));
                Dust spark = Dust.NewDustPerfect(contact, DustID.Torch, sparkVelocity, 0, new Color(255, 220, 170), Main.rand.NextFloat(0.5f, 0.8f));
                spark.noGravity = false;
            }

            if (Main.rand.NextBool(3))
            {
                Dust blight = Dust.NewDustPerfect(_restingMaceHead + Main.rand.NextVector2Circular(8f, 8f), DustID.Wraith,
                    new Vector2(0f, -0.6f), 100, default, 1.1f);
                blight.noGravity = true;
            }
        }

        // The resting mace over the finished puppet (like the flails): handle at the hand, links while the chain is long
        // enough to need them, then the head frame hung from its top with the ball centred on the simulated head.
        // Sheet faces DOWN, so rotation = chain angle - 90°. Skipped when the puppet went out in the early behind-tiles
        // pass (only during Hellfire Plunge, when the mace isn't in hand anyway).
        public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            bool earlyPass = DrawnBeforeSolidTiles;
            base.PostDraw(spriteBatch, screenPos, drawColor);
            if (earlyPass || !_restingMaceValid || !RestingMaceShown)
            {
                return;
            }

            Texture2D texture = TextureAssets.Projectile[ModContent.ProjectileType<WitchkingMaceWhip>()].Value;
            Vector2 hand = PuppetHandPosition;
            Vector2 head = _restingMaceHead;
            Vector2 line = head - hand;
            float length = line.Length();
            Vector2 direction = line.SafeNormalize(Vector2.UnitY);
            float rotation = direction.ToRotation() - MathHelper.PiOver2;
            float opacity = 1f - NPC.alpha / 255f;

            Rectangle handleFrame = WitchkingMaceWhip.HandleFrame;
            Rectangle linkFrame = WitchkingMaceWhip.LinkFrame;
            Rectangle headFrame = WitchkingMaceWhip.HeadFrame;

            Color handleColor = Lighting.GetColor(hand.ToTileCoordinates()) * opacity;
            Main.EntitySpriteDraw(texture, hand - Main.screenPosition, handleFrame, handleColor, rotation,
                new Vector2(handleFrame.Width / 2f, 16f), 1f, SpriteEffects.None, 0);

            float headFrameTop = length - RestingHeadCentreFromFrameTop;
            for (float along = 18f; along + linkFrame.Height <= headFrameTop; along += linkFrame.Height)
            {
                Vector2 linkPosition = hand + direction * along;
                Color linkColor = Lighting.GetColor(linkPosition.ToTileCoordinates()) * opacity;
                Main.EntitySpriteDraw(texture, linkPosition - Main.screenPosition, linkFrame, linkColor, rotation,
                    new Vector2(linkFrame.Width / 2f, 0f), 1f, SpriteEffects.None, 0);
            }

            Color headColor = Lighting.GetColor(head.ToTileCoordinates()) * opacity;
            Main.EntitySpriteDraw(texture, head - Main.screenPosition, headFrame, headColor, rotation,
                new Vector2(headFrame.Width / 2f, RestingHeadCentreFromFrameTop), 1f, SpriteEffects.None, 0);
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(_defenseBroken);
            writer.Write(_lastStand);
            writer.Write(_phaseTwo);
            writer.Write((byte)_shrieksQueued);
            writer.Write((byte)_shrieksStarted);
            writer.Write((byte)_customKind);
            writer.Write((short)_customTotalTicks);
            writer.Write((byte)_plungeWallCount);
            writer.WriteVector2(_summonPoint);
            writer.Write((short)_pullTicksRemaining);
            writer.Write(_pullPermanent);
            writer.Write(_unmakingStarted);
            writer.WriteVector2(_lockedWhipAim);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            _defenseBroken = reader.ReadBoolean();
            _lastStand = reader.ReadBoolean();
            _phaseTwo = reader.ReadBoolean();
            _shrieksQueued = reader.ReadByte();
            _shrieksStarted = reader.ReadByte();
            _customKind = (CustomKind)reader.ReadByte();
            _customTotalTicks = reader.ReadInt16();
            _plungeWallCount = reader.ReadByte();
            _summonPoint = reader.ReadVector2();
            _pullTicksRemaining = reader.ReadInt16();
            _pullPermanent = reader.ReadBoolean();
            _unmakingStarted = reader.ReadBoolean();
            _lockedWhipAim = reader.ReadVector2();
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.SuperHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<WitchkingBag>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.AdventureModeRule, ItemID.LargeSapphire));
            // One GuardianSoul rule (the legacy table added it twice, so a first non-expert kill dropped two).
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<GuardianSoul>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonAdventureModeRule, ModContent.ItemType<BrokenDarkMagicRing>()));
            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<WitchkingsSword>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<WitchkingMace>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<BewitchedTitanite>(), 1, 15, 20));
            npcLoot.Add(notExpertCondition);
        }
    }
}
