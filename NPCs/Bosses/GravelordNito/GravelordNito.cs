using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Projectiles.Enemy.GravelordNito;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.GravelordNito
{
    [AutoloadBossHead]
    public class GravelordNito : ModNPC, IStaggerable, NPCs.IDebugAttackLabel
    {
        public override string Texture => "tsorcRevamp/NPCs/Bosses/GravelordNito/GravelordNitoAttacking";
        // [AutoloadBossHead] is what registers the head icon, and with it the boss health bar (the common
        // bar needs a boss head). It loads BossHeadTexture, so this override points it at the real icon
        // instead of the default Texture + "_Head_Boss" (GravelordNitoAttacking_Head_Boss, which doesn't exist).
        public override string BossHeadTexture => "tsorcRevamp/NPCs/Bosses/GravelordNito/GravelordNito_Head_Boss";

        enum AttackState : byte
        {
            None = 0,
            SideSweep,
            BackhandSweep,
            OverheadCleave,
            ImpalingThrust,
            TripleReaperCombo,
            DraggingAdvance,
            LeapingCleave,
            SwordRain,
            BoneVolley,
            GravelordSpikes,
            GravelordDance,
            DeathNova,
            MiasmaBreath,
            BonePillarCage,
            GraveHands,
            QuietusCombo,
            CemeteryMarch,
            HollowCommand,
            GravelordJudgment,
            FollowUpSlash,
            PhaseTransition,
            ComboRecovery,
            // Appended (not inserted) so the byte values of everything above stay stable.
            ReaperWeave,       // chained underhand/overhand swings in a random pole-to-pole order
            ReapersPendulum,   // fast strict back-and-forth chain: side / backhand / side ...
            SwordLineDance,    // rows of sky spikes walking in from the outside edge toward Nito
            Dying,             // killing blow landed: 90-tick charge, then a visual-only body explosion
        }

        enum AttackFamily : byte
        {
            None,
            SwordSingle,
            SwordSequence,
            GapCloser,
            OverheadRain,
            TargetedGround,
            ProjectileVolley,
            AreaBurst,
            Miasma,
        }

        const int FrameCount = 23;
        const int FrameHeight = 300;
        const int BodyWidth = 400;
        // The character art is NOT centered in the 400px frame — its opaque body is centered at
        // ~x=283 (measured). SpriteEffects.FlipHorizontally mirrors texture SAMPLING within the fixed
        // draw quad, it does NOT mirror around the origin — so a single origin.X can only align ONE
        // facing. Draw uses BodyDrawCenterX when unflipped and (BodyWidth - BodyDrawCenterX) when
        // flipped (see PreDraw's bodyOriginX) so the body sits exactly on drawBottom.X either way,
        // instead of popping by up to (BodyWidth - 2*BodyDrawCenterX) = 166px on one facing.
        const float BodyDrawCenterX = 283f;
        const int HeavyTelegraph = 48;
        const int LongChannelTicks = 90;
        const int LongChannelStaggerTicks = 60;
        const float ImpalingThrustMinRange = 410f; // old 110 + requested 300px separation
        const float ImpalingThrustMaxRange = 810f; // was 650: +160px (10 tiles); RunImpalingThrust now really closes that gap

        // The dash's tell: a 34-tick coil, and the sword flashes white ThrustFlashLeadTicks before the
        // launch for ThrustFlashTicks (sharp rise, fast fade), so the cue lands well before the commit.
        const int ThrustTelegraphTicks = 34;
        const int ThrustFlashLeadTicks = 30;
        const int ThrustFlashTicks = 15;

        // Fixed arena boundaries: sample the floor once, 30 tiles left and 60 tiles right of the spawn point.
        // Individual puffs still drift, but boss movement never drags the hazard away from that floor.
        const float MiasmaHemLeftOffsetPixels = 30f * 16f;
        const float MiasmaHemRightOffsetPixels = 60f * 16f;
        const int MiasmaHemFadeInTicks = 60; // the one-time "don't pop in" fade right as the fight starts
        const float MiasmaHemWidthPixels = 144f;  // 9 tiles — unchanged
        const float MiasmaHemHeightPixels = 96f;  // 6 tiles — was 3; doubled puffs need the extra room
        const int MiasmaHemPuffCount = 20;        // was 25
        const int MiasmaHemGridColumns = 5;
        const int MiasmaHemGridRows = 4;          // GridColumns * GridRows must equal MiasmaHemPuffCount
        const int MiasmaHemBuildupPerTick = 1;            // 100 ticks in the fog (~1.7s) fills the Miasma meter
        const int MiasmaHemBuildupReportIntervalTicks = 10;

        const float DeathNovaRadius = 600f;         // was 300: twice the ring. Duration follows: radius / ExpandSpeed
        const int DeathNovaSecondPulseDelay = 42;   // Phase 2 second shockwave ring (outside 30t roll cd & 40t post-hit i-frames)
        const float BoneVolleyMaxRange = 800f;      // 50 tiles: the furthest the shard ballistics are asked to reach
        const float RangedRainMinDistance = 400f;   // horizontal gap that counts as "at range" for the independent SwordRain trigger
        const int RangedRainChargeTicks = 480;      // 8s spent at range (in any state) earns a guaranteed SwordRain
        const float PhaseOneApproachScale = 1.85f;  // phase-1 melee gap-closing speed multiplier (see AdvanceTowardPlayer)
        const float PhaseTwoApproachScale = 2.25f;  // phase 2 closes harder still
        const float PhaseOneSwipePushScale = 1.95f; // heavy greatsword forward step on release (~75px P1 / ~95px P2)
        const float PhaseTwoSwipePushScale = 2.25f;
        const int MaxComboSteps = 6;                // ComboKinds packs 3 bits per step into an int
        const float ComboContinueRange = 500f;      // a chain stops early once the player is further than this
        const float ComboContinueHeight = 190f;

        // Timing variants for the single swipes (SideSweep / BackhandSweep / OverheadCleave): the same
        // three moves at different rhythms, rolled per attack so the player can't metronome them.
        const int VariantStandard = 0;
        const int VariantQuick = 1;    // short tell, fast slash
        const int VariantDelayed = 2;  // heavy tell + held beat tuned to catch early rolls in the 22-30t post-roll gap

        float ApproachScale => PhaseTwo ? PhaseTwoApproachScale : PhaseOneApproachScale;
        float SwipePushScale => PhaseTwo ? PhaseTwoSwipePushScale : PhaseOneSwipePushScale;

        // AttackTimer tick the dash's white flash starts on: ThrustFlashLeadTicks before the launch tick
        // (telegraph + 1), never before tick 1 (a halved telegraph gets a shorter lead, not a negative one).
        int ThrustFlashStartTick => Math.Max(1, Telegraph(ThrustTelegraphTicks) + 1 - ThrustFlashLeadTicks);

        // White copy of the sword sprite for the dash flash; built on first use, disposed in Unload.
        static Texture2D swordSilhouette;

        public override void Unload()
        {
            Texture2D textureToDispose = swordSilhouette;
            swordSilhouette = null;

            // Mod content unloads on a worker thread, but FNA GPU resources may only be disposed on the
            // main thread (same pattern as the hurt-vignette texture in tsorcRevampSystems).
            if (textureToDispose != null && !textureToDispose.IsDisposed)
            {
                Main.QueueMainThreadAction(textureToDispose.Dispose);
            }
        }

        AttackState State = AttackState.None;

        /// <summary>DebugMode above-head readout (see IDebugAttackLabel).</summary>
        public string DebugAttackLabel => NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0
            ? "Staggered"
            : State == AttackState.None ? "Idle" : NPCs.DebugLabels.Humanize(State.ToString());

        public bool IsPhaseTwo => PhaseTwo;

        AttackState LastAttack = AttackState.None;
        AttackState PreviousAttack = AttackState.None;
        // Server-only rotation memory: how many attacks have started since each state last started. The
        // picker multiplies an attack's weight by 1 + StalenessBoostPerPick per pick it has sat out (capped),
        // so every eligible move comes up eventually instead of melee crowding out the breath and bones.
        readonly int[] PicksSinceUsed = new int[byte.MaxValue + 1];
        const float StalenessBoostPerPick = 0.25f;
        const int StalenessPickCap = 12; // up to 4x after 12 picks unused
        int AttackTimer;
        int AttackCooldown = 90;
        int lockedDir = 1;
        int lockedKind = 0; // vertical-read slash kind for the current single-hit attack; see ChooseVerticalKind
        // Deterministic overhead/rising alternation — kind 1 (top-to-bottom) and kind 4 (bottom-to-top)
        // are already exact reverses of the same arc (see SlashPhi), so each OverheadCleave just flips
        // which end it starts from. Mirrors the player's own FlipAttackEachSwing/AttackId%2 toggle
        // (QuickSlashMeleeAnimation.cs) — guaranteed back-and-forth, never the same direction twice in
        // a row, instead of leaving kind 4 to only ever appear as a reactive vertical-read substitute.
        bool NextOverheadIsRising;
        // A full Miasma meter from Ossric's fog or breath drains for 1 minute (the standard proc is 2).
        internal const int MiasmaProcTicks = 30 * 60;
        bool DeathSequenceDone; // set the tick the death explosion fires, so CheckDead lets him die
        float ArenaFloorY; // world Y of his feet when last grounded; falling spikes start hitting tiles there
        bool DragRunLeapLaunched; // one-shot: has DraggingAdvance's rising-uppercut leap fired yet this attack?
        // How many ticks ImpalingThrust dashes before the release, solved from the gap at dash start.
        // Synced: it decides WHEN the slash releases, so every machine must agree on it.
        int ThrustDashTicks;
        // Ticks spent at range; only the server reads it (idle-branch attack pick), so it isn't synced.
        int RangedRainCharge;
        // CemeteryMarch's procession line, locked once at cast so the player can't drag it around.
        float MarchOriginX;
        float MarchGroundY;
        int FootstepTimer;
        int ComboRecoveryTicks;
        bool PhaseTwo;
        bool HalfTelegraph;
        AttackState QueuedAttack = AttackState.None;
        int QueuedSlashKind = -1;
        Vector2 MiasmaAimDirection = Vector2.UnitX;
        // Server-sampled floor anchors are synced so the rendered fog and buildup share one position,
        // including for clients joining after Nito has moved away from his spawn point.
        Vector2 MiasmaHemLeftCenter;
        Vector2 MiasmaHemRightCenter;
        int MiasmaHemAge;
        NPCDespawnHandler despawnHandler;
        bool IsDespawning;

        // Miasma buildup earned in the fog (1 per tick inside), per player index, held until the next
        // report. Batched so the meter's hit-burst dust and SyncState packet fire 6x/s instead of 60x/s.
        // Server/singleplayer only — that's the only copy that runs the overlap check.
        readonly int[] MiasmaHemPendingBuildup = new int[Main.maxPlayers];

        // ── Loose-sword swing animation ─────────────────────────────────────────
        // The body sheet is ALWAYS the no-sword art (GravelordNitoAttacking.png — despite the name,
        // it has no blade painted in; GravelordNito.png is the one with the sword baked in and is no
        // longer used for the body). A single loose sword layer (GravelordNitoSword.png) is drawn
        // BEHIND the body every frame. It rests in a horizontal idle pose, winds up toward a slash's
        // start pose, plays the full swing arc itself (the NitoSwordSlash projectile is an invisible
        // hitbox that mirrors this same arc), then eases back to idle. All poses come from the shared
        // SlashPhi/SlashReach helpers so the visible blade and the hitbox always agree.
        int SlashWindupKind;
        int SlashWindupStartTick;
        int SlashWindupEndTick;
        bool SlashWindupActive;
        int SlashActiveKind = -1; // kind of the most recently released slash this state; -1 = none fired yet
        // 0..1 strength of the "another cut is coming" sword glow. Rebuilt every tick by RunSwordChain from
        // AttackTimer and the synced combo script, so every machine draws the same glow with no extra sync.
        float ComboContinueGlow;
        int SlashActiveStartTick; // AttackTimer at that release
        int SlashActiveDirection = 1; // facing locked at release; shared by sword, body, hitbox and shader
        int SlashActiveStyle;     // timing style (Style* below) of that slash; sword, hitbox and shader all read it
        // True when the armed windup starts from the PREVIOUS swing's end pose instead of the idle rest.
        // That is what lets a chained combo hold and re-cock the blade in place instead of dropping it.
        bool SlashWindupChained;
        // Where the blade actually was when the attack stopped, and the tick it has to be home by.
        // Some states EndAttack the instant their swing's active window closes (LeapingCleave and
        // DraggingAdvance both end on the landing frame) and a stagger can cut one off mid-pose;
        // without this snapshot the sword teleported to the idle rest in a single frame — a 115 degree
        // jump after a rising cut. Draw-only and derived from Main.GameUpdateCount, so nothing syncs it.
        float SettleFromPhi;
        float SettleFromReach;
        long SettleEndGameTick;
        int TimingVariant;        // Variant* of the current single swipe; rolled server-side, synced
        int ComboLength;          // steps PLANNED for the current chain (decides which step is the heavy finisher)
        int ComboEndStep;         // index of the last step actually performed; the server cuts it short if the player leaves
        int ComboKinds;           // slash kind per step, 3 bits each (step 0 in the low bits)

        // Legacy = the original linear 18-tick swing (thrust, leaps and Quietus still use it).
        // The eased styles are SwingEase.ApplyWeighted curves (same maths as Gwyn / Owl Father): a cubic
        // ease-in, then an exponential decay tail. The blade is only a hitbox while its speed is >= 30%
        // of peak (WeightedSwing.LiveTicks); the rest of the tail is the recovery, not dead time.
        public const int StyleLegacy = 0;
        public const int StyleFast = 1;   // in 7 / out 24 / k7: light flick, ~11 live ticks
        public const int StyleFlow = 2;   // in 9 / out 24 / k6.5: the combo cut, ~13 live ticks
        public const int StyleHeavy = 3;  // in 12 / out 32 / k6.5: finisher, ~18 live ticks
        const int SlashActiveTicks = 18;  // Legacy total; the projectile's timeLeft uses SlashStyleTicks
        // After a swing the blade does NOT cut straight back to the idle rest. It first coasts on past
        // its end pose, shedding whatever speed the swing left it with (SlashFollowThroughTicks, an
        // exponential drift), then eases home on a smoothstep that starts AND ends at zero angular
        // speed (SlashSettleTicks). SlashReturnTicks is their total; every sword state's endTick
        // budgets for it, so this whole tail is the attack's recovery/punish window, not dead time.
        const int SlashFollowThroughTicks = 5;
        const int SlashSettleTicks = 14;
        const int SlashReturnTicks = SlashFollowThroughTicks + SlashSettleTicks;
        // Time constant of the coast, in ticks. The blade leaves the swing at EXACTLY the speed the
        // swing's own last tick had (measured, not authored — see ResolveSwordPose) and decays as
        // e^-t/3, so the hand-off is velocity-continuous whatever the style. That self-scales: a
        // Legacy swing is linear and arrives at full speed (3 rad over 18 ticks = 0.167 rad/tick) so it
        // coasts a real 23 degrees, while an eased swing has decayed to ~0.09 deg/tick by its end pose
        // and so coasts essentially nowhere — its ease-out already WAS the follow-through.
        const float FollowThroughDecayTicks = 3f;
        // Eased styles end past the nominal end pose (progress 1.12 = ~20 degrees further) so the ~85% of
        // the arc that is still live after the ease-out is still a full-size sweep. Follow-through ends low.
        const float EasedOvershoot = 1.12f;
        static readonly WeightedSwing[] SlashStyles =
        {
            default,
            new WeightedSwing(7, 24, 7f),
            new WeightedSwing(9, 24, 6.5f),
            new WeightedSwing(12, 32, 6.5f),
        };

        int SlashActiveLength => SlashStyleTicks(SlashActiveStyle);
        // Sword rig around NPC.Center: the HAND the blade pivots from, its idle reach, and the shared
        // vertical correction used by the body, loose sword, slash shader and collision arc.
        //
        // These were MEASURED off GravelordNito.png (the sheet with the sword painted in) by diffing it
        // against GravelordNitoAttacking.png (same body, no sword) — the difference is exactly the
        // baked sword, which sits at frame x[24..197] y[208..253], essentially horizontal (principal
        // axis -2 deg) and near-identical across walk frames 0/6/12. Fitting the loose sword sprite to
        // that (tip texX=2 lands on frame x=24) puts the grip at frame (227, 230) => 56px FORWARD of
        // and 24px BELOW NPC.Center. The old (18, -96) put it 96px ABOVE center — i.e. up at the
        // shoulder, 120px off — which is exactly the "fixed to the shoulder, not the hand" complaint.
        // Re-measure with the same diff if the art is ever re-exported.
        const float SwordPivotX = 56f;
        const float SwordPivotY = 24f;
        const float SwordIdleReach = 78f;
        // +9 combines with PreDraw's historical 7px frame-anchor allowance to place the complete rig
        // 16px below NPC.Bottom. The body, sword, slash shader and collision all consume this shared
        // correction, so lowering the art never detaches its attack geometry.
        internal const float GroundSinkPixels = 9f;
        // GravelordNitoSword.png is 250x58, tip at the left edge, hilt/pommel at the right — this is
        // the handle-grip column (measured), i.e. where the (hidden) hand actually holds the blade.
        // The sword is drawn with ITS OWN origin pinned there instead of the texture's geometric
        // center, so it ROTATES about the hand instead of orbiting its own middle around a "shoulder"
        // at radius `reach` (the old approach — that's what visibly detached the blade from the body).
        const float SwordHandleTexX = 205f;
        const float SwordHandleTexY = 29f;
        // Resting pose = blade held FORWARD and level, which is how the baked-in art draws it (the
        // measured blade runs dead horizontal from the grip out to the tip). The old -Pi ("straight
        // back") pointed it behind him, where his own silhouette hid it almost completely.
        const float IdlePhi = 0f;
        // How far the hand pivot itself is allowed to travel while swinging (see PreDraw's liftFactor)
        // — kept small because the grip must stay hidden behind the torso silhouette at all times.
        const float HandLiftMax = 55f;
        const float HandDriftMax = 8f;

        const float AttackDamageScale = 1.0f;
        static int ScaledAttackDamage(int baseDamage) => Math.Max(1,
            (int)Math.Round(baseDamage * AttackDamageScale, MidpointRounding.AwayFromZero));
        int SlashDamage => ScaledAttackDamage(23);       // 23
        int HeavySlashDamage => ScaledAttackDamage(29);  // 29
        int BoneDamage => ScaledAttackDamage(20);        // 20
        int DeathDamage => ScaledAttackDamage(24);       // 24

        bool IsMeleeState => State == AttackState.SideSweep || State == AttackState.BackhandSweep
            || State == AttackState.OverheadCleave || State == AttackState.ImpalingThrust
            || State == AttackState.TripleReaperCombo || State == AttackState.DraggingAdvance
            || State == AttackState.LeapingCleave || State == AttackState.QuietusCombo
            || State == AttackState.GravelordJudgment || State == AttackState.FollowUpSlash
            || State == AttackState.ReaperWeave || State == AttackState.ReapersPendulum;

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = FrameCount;
            NPCID.Sets.TrailCacheLength[Type] = 6;
            NPCID.Sets.TrailingMode[Type] = 0;
        }

        public override void SetDefaults()
        {
            NPC.width = 118;
            NPC.height = 174;
            NPC.damage = 0;
            NPC.defense = 12;
            NPC.lifeMax = 4000;
            NPC.HitSound = SoundID.NPCHit2;
            NPC.DeathSound = SoundID.NPCDeath6;
            NPC.value = 91480f;
            NPC.npcSlots = 100f;
            NPC.boss = true;
            NPC.noGravity = false;
            NPC.noTileCollide = false;
            NPC.knockBackResist = 0.15f;
            NPC.aiStyle = -1;
            Music = MusicID.Boss1; // optional tsorcMusic override: Skeletron's Sandstorm track

            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.NavSearchRadius = 70;
            // With 0.3 gravity, 6 power reaches a ~60px apex. 8.7 reaches ~126px: approximately four
            // additional tiles of potential height. The horizontal boost remains unchanged so this
            // expands vertical navigation without turning his heavy hop into a long-distance pounce.
            globalNPC.MaxJumpPower = 8.7f;
            globalNPC.MaxJumpBoost = 3f;
            // Support core: the center 4 tiles must be on solid ground (matches his ~7.4-tile width).
            // The wider sprite edges — and up to half his ~11-tile height on a downslope — are allowed
            // to sink into terrain instead of floating in the air over uneven ground.
            globalNPC.BeastSinkMaxTiles = 5;
            globalNPC.KiteRangeMin = 0f;
            globalNPC.KiteRangeMax = 24f;
            globalNPC.KiteLooseness = 0.45f;
            globalNPC.PatrolMode = NPCs.PatrolMode.Wander; // "tsorcRevamp.NPCs" would resolve to the Mod class, not the namespace
            EvasiveProfile.HeavyBeast(globalNPC);
            despawnHandler = new NPCDespawnHandler(DustID.BoneTorch);
        }

        public override float SpawnChance(NPCSpawnInfo spawnInfo) => 0f;

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.HealingPotion;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)State);
            writer.Write((byte)LastAttack);
            writer.Write((byte)PreviousAttack);
            writer.Write(AttackTimer);
            writer.Write(AttackCooldown);
            writer.Write((sbyte)lockedDir);
            // lockedKind was previously never synced — StartAttack (and the ChooseVerticalKind read of
            // it) only runs where Main.netMode != MultiplayerClient, so remote clients were rendering
            // every swing at its stale default (kind 0) regardless of what the server actually chose.
            writer.Write((byte)lockedKind);
            writer.Write(NextOverheadIsRising);
            writer.Write(MarchOriginX);
            writer.Write(MarchGroundY);
            writer.Write(PhaseTwo);
            writer.Write(HalfTelegraph);
            writer.Write((short)ComboRecoveryTicks);
            writer.Write((byte)QueuedAttack);
            writer.Write((sbyte)QueuedSlashKind);
            writer.Write(MiasmaAimDirection.X);
            writer.Write(MiasmaAimDirection.Y);
            writer.Write((sbyte)SlashWindupKind);
            writer.Write(SlashWindupStartTick);
            writer.Write(SlashWindupEndTick);
            writer.Write(SlashWindupActive);
            writer.Write((sbyte)SlashActiveKind);
            writer.Write(SlashActiveStartTick);
            writer.Write((sbyte)SlashActiveDirection);
            writer.Write((short)ThrustDashTicks);
            writer.Write((byte)SlashActiveStyle);
            writer.Write(SlashWindupChained);
            writer.Write((byte)TimingVariant);
            writer.Write((byte)ComboLength);
            writer.Write((byte)ComboEndStep);
            writer.Write(ComboKinds);
            writer.Write(MiasmaHemLeftCenter.X);
            writer.Write(MiasmaHemLeftCenter.Y);
            writer.Write(MiasmaHemRightCenter.X);
            writer.Write(MiasmaHemRightCenter.Y);
            writer.Write(MiasmaHemAge);
            writer.Write(IsDespawning);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            State = (AttackState)reader.ReadByte();
            LastAttack = (AttackState)reader.ReadByte();
            PreviousAttack = (AttackState)reader.ReadByte();
            AttackTimer = reader.ReadInt32();
            AttackCooldown = reader.ReadInt32();
            lockedDir = reader.ReadSByte();
            lockedKind = reader.ReadByte();
            NextOverheadIsRising = reader.ReadBoolean();
            MarchOriginX = reader.ReadSingle();
            MarchGroundY = reader.ReadSingle();
            PhaseTwo = reader.ReadBoolean();
            HalfTelegraph = reader.ReadBoolean();
            ComboRecoveryTicks = reader.ReadInt16();
            QueuedAttack = (AttackState)reader.ReadByte();
            QueuedSlashKind = reader.ReadSByte();
            MiasmaAimDirection = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            SlashWindupKind = reader.ReadSByte();
            SlashWindupStartTick = reader.ReadInt32();
            SlashWindupEndTick = reader.ReadInt32();
            SlashWindupActive = reader.ReadBoolean();
            SlashActiveKind = reader.ReadSByte();
            SlashActiveStartTick = reader.ReadInt32();
            SlashActiveDirection = reader.ReadSByte();
            ThrustDashTicks = reader.ReadInt16();
            SlashActiveStyle = reader.ReadByte();
            SlashWindupChained = reader.ReadBoolean();
            TimingVariant = reader.ReadByte();
            ComboLength = reader.ReadByte();
            ComboEndStep = reader.ReadByte();
            ComboKinds = reader.ReadInt32();
            MiasmaHemLeftCenter = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            MiasmaHemRightCenter = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            MiasmaHemAge = reader.ReadInt32();
            IsDespawning = reader.ReadBoolean();
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            Vector2 leftFloorOrigin = NPC.Bottom - new Vector2(MiasmaHemLeftOffsetPixels, 0f);
            Vector2 rightFloorOrigin = NPC.Bottom + new Vector2(MiasmaHemRightOffsetPixels, 0f);
            FindGroundSurface(leftFloorOrigin, out Vector2 leftFloor, 120);
            FindGroundSurface(rightFloorOrigin, out Vector2 rightFloor, 120);
            MiasmaHemLeftCenter = leftFloor - new Vector2(0f, MiasmaHemHeightPixels * 0.5f);
            MiasmaHemRightCenter = rightFloor - new Vector2(0f, MiasmaHemHeightPixels * 0.5f);
            NPC.netUpdate = true;
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            if (State == AttackState.None)
            {
                tsorcRevampAIs.EvasiveOnHit(NPC, true);
            }
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            if (State == AttackState.None)
            {
                tsorcRevampAIs.EvasiveOnHit(NPC, projectile.DamageType == DamageClass.Melee);
            }
        }

        public void OnStagger(NPC npc)
        {
            if (Main.netMode != NetmodeID.Server)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.85f, Pitch = -0.45f }, NPC.Center);

                // 3-layer bone/ash shatter on poise break: midground bone+shadow, fast glints, billowing dark smoke.
                for (int i = 0; i < 24; i++)
                {
                    int dustType = i % 3 == 0 ? DustID.Shadowflame : DustID.BoneTorch;
                    Dust body = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(70f, 110f), dustType,
                        Main.rand.NextVector2Circular(4.6f, 4.6f), Main.rand.Next(35, 60), default,
                        Main.rand.NextFloat(1.0f, 1.45f));
                    body.noGravity = true;
                }

                for (int i = 0; i < 14; i++)
                {
                    Dust spark = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(56f, 90f),
                        DustID.AncientLight, Main.rand.NextVector2Circular(7.5f, 7.5f), Main.rand.Next(0, 26),
                        new Color(230, 220, 240), Main.rand.NextFloat(0.55f, 0.9f));
                    spark.noGravity = true;
                }

                for (int i = 0; i < 10; i++)
                {
                    Dust smoke = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(72f, 100f),
                        DustID.Smoke, Main.rand.NextVector2Circular(2.0f, 2.0f), 155,
                        new Color(52, 44, 58), Main.rand.NextFloat(0.55f, 0.8f));
                    smoke.noGravity = true;
                    smoke.noLight = true;
                    smoke.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                }
            }

            // A stagger can interrupt any pose, including mid-swing, so let the blade drop from
            // wherever it was rather than snapping to the rest pose as he reels.
            BeginSwordSettle();
            State = AttackState.None;
            AttackTimer = 0;
            HalfTelegraph = false;
            SlashWindupActive = false;
            SlashActiveKind = -1;
            KillOwnedSwordSlashes();
            ComboRecoveryTicks = 0;
            AttackCooldown = Math.Max(AttackCooldown, 120);
            NPC.damage = 0;
            NPC.netUpdate = true;
        }

        public override void AI()
        {
            NPC.damage = 0;
            if (!ArrivalBurstPlayed)
            {
                ArrivalBurstPlayed = true;
                PlayArrivalBurst();
            }
            // Second smoke wave: one puff per tick (a few skipped) through the trailing window, so fresh puffs
            // keep emerging as the first wave finishes its animation. Visual only, so each client runs its own.
            if (ArrivalSmokeTick >= 0 && !Main.dedServ)
            {
                ArrivalSmokeTick++;
                bool inTrailingWindow = ArrivalSmokeTick >= ArrivalTrailStartTick && ArrivalSmokeTick < ArrivalTrailEndTick;
                if (inTrailingWindow && ArrivalSmokeTick % 12 != 0)
                {
                    SpawnArrivalSmoke(Main.rand.NextFloat(MathHelper.TwoPi));
                }
                if (ArrivalSmokeTick >= ArrivalTrailEndTick)
                {
                    ArrivalSmokeTick = -1;
                }
            }
            // Once dying, the death sequence owns him: the despawn handler would otherwise delete him
            // mid-explosion if the player died in the same moment.
            if (Main.netMode != NetmodeID.MultiplayerClient && State != AttackState.Dying)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
                if (!IsDespawning && despawnHandler.IsDespawning)
                {
                    IsDespawning = true;
                    KillOwnedSwordSlashes();
                    NPC.netUpdate = true;
                }
            }

            if (!NPC.active)
            {
                return;
            }

            if (IsDespawning)
            {
                NPC.dontTakeDamage = true;
                NPC.velocity.X *= 0.85f;
                MiasmaHemAge = Math.Max(0, MiasmaHemAge - 1);
                tsorcRevampGlobalNPC despawningGlobalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
                despawningGlobalNPC.AttackTelegraphing = false;
                despawningGlobalNPC.AttackCommitted = false;
                return;
            }

            if (State == AttackState.Dying)
            {
                RunDying();
                return;
            }

            // Always on, regardless of State — including staggers and phase transitions — so there is
            // never a gap in the fight where the fog isn't present.
            UpdateMiasmaHem();

            // Arena floor = his feet the last time he stood on ground, so a leap does not raise it.
            // Only the server reads it (to aim falling spikes), so it is not synced.
            if (NPC.velocity.Y == 0f || ArenaFloorY <= 0f)
            {
                ArenaFloorY = NPC.Bottom.Y;
            }

            if (!NPC.HasValidTarget)
            {
                return;
            }

            Player player = Main.player[NPC.target];
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.AttackTelegraphing = false;
            globalNPC.AttackCommitted = false;

            // Independent SwordRain pressure: time spent at range banks up in EVERY state (a long channel
            // still counts) and drains slowly once the player closes in. It is only consumed by the
            // idle pick below, which bypasses the weighted pool and its no-immediate-repeat rule.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                float horizontalGap = Math.Abs(player.Center.X - NPC.Center.X);
                if (horizontalGap >= RangedRainMinDistance)
                {
                    RangedRainCharge++;
                }
                else
                {
                    RangedRainCharge = Math.Max(0, RangedRainCharge - 2);
                }
            }

            // Half HP starts the transition: a Death Nova channel. PhaseTwo itself (red aura, phase-two kit)
            // only flips when that nova fires, inside RunDeathNova.
            if (!PhaseTwo && State != AttackState.PhaseTransition && Main.netMode != NetmodeID.MultiplayerClient
                && NPC.life <= NPC.lifeMax / 2)
            {
                StartAttack(AttackState.PhaseTransition, player);
            }

            if (globalNPC.StaggerTimer > 0)
            {
                NPC.rotation = MathHelper.Lerp(NPC.rotation, -NPC.direction * 0.12f, 0.08f);
                if (Main.rand.NextBool(3))
                {
                    Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.BoneTorch, 0f, 1.2f, 100, default, 0.9f);
                }
                UpdateAura();
                return;
            }

            NPC.rotation *= 0.9f;

            if (State == AttackState.None)
            {
                // canWalkBackwards:false — he turns to FACE his walking direction. Platforms are valid
                // footing near the player's level, but CanFallThroughPlatforms drops him through one
                // whenever it has left him meaningfully above the fight.
                float idleStalkSpeed = PhaseTwo ? 1.45f : 1.15f;
                int facingBeforeWalk = NPC.spriteDirection;
                tsorcRevampAIs.FighterAI(NPC, topSpeed: idleStalkSpeed, acceleration: 0.45f, canTeleport: false, lavaJumping: true, canDodgeroll: false, canPounce: false, minSurfaceWidth: 4, canWalkBackwards: false);
                StayGroundedRelativeTo(player);
                MaintainRecoveryPursuit(player);

                // FighterAI re-faces toward the target every tick with no deadzone. Undo its turn
                // while the player stands on his centre line, or he flips back and forth each frame.
                bool playerOnCentreLine = Math.Abs(player.Center.X - NPC.Center.X) <= FacingDeadzone;
                if (playerOnCentreLine && facingBeforeWalk != 0)
                {
                    NPC.direction = facingBeforeWalk;
                    NPC.spriteDirection = facingBeforeWalk;
                }
                FootstepEffects();

                if (AttackCooldown > 0)
                {
                    AttackCooldown--;
                }

                if (Main.netMode != NetmodeID.MultiplayerClient && AttackCooldown <= 0 && NPC.velocity.Y == 0f && player.active && !player.dead && NPC.Distance(player.Center) < 1050f)
                {
                    if (!TryStartQueuedAttack(player))
                    {
                        if (RangedRainCharge >= RangedRainChargeTicks)
                        {
                            // Alternate the two sky attacks so the range pressure isn't one repeating move.
                            // StartAttack zeroes the charge for either, however it was chosen.
                            AttackState skyAttack = LastAttack == AttackState.SwordRain
                                ? AttackState.SwordLineDance
                                : AttackState.SwordRain;
                            StartAttack(skyAttack, player);
                        }
                        else
                        {
                            PickAttack(player);
                        }
                    }
                }
            }
            else
            {
                RunAttack(globalNPC, player);
            }

            UpdateAura();
        }

        void PickAttack(Player player)
        {
            float dist = NPC.Distance(player.Center);
            float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
            float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
            bool sameLevel = vertical < 125f;

            // Anti-air: a player hanging on a grapple or hovering above his head is out of every sword's
            // reach, so answer with an attack that aims anywhere (Miasma Breath, Bone Volley). A player
            // standing on a ledge (feet still, no hook) gets the normal pool's leaps and sword rain.
            bool playerAboveHead = player.Bottom.Y < NPC.Top.Y - 32f;
            bool playerStanding = player.velocity.Y == 0f && player.grapCount == 0;
            bool playerFloatingAbove = playerAboveHead && !playerStanding;
            if (playerFloatingAbove && dist <= BoneVolleyMaxRange)
            {
                AttackState antiAir = AttackState.MiasmaBreath;
                if (Main.rand.NextBool())
                {
                    antiAir = AttackState.BoneVolley;
                }
                if (antiAir == LastAttack)
                {
                    antiAir = antiAir == AttackState.MiasmaBreath ? AttackState.BoneVolley : AttackState.MiasmaBreath;
                }
                StartAttack(antiAir, player);
                return;
            }

            List<(AttackState state, float weight)> pool = new();

            // Invalid attacks are excluded rather than left in the bag at a token weight. This is the
            // important difference between a proximity-aware selector and the old "mostly weighted"
            // bag: a stationary swipe can no longer win a far-range roll and attack empty air.
            AddAttackOption(pool, AttackState.SideSweep, horizontal <= 285f && sameLevel,
                ProximityWeight(dist, 165f, 220f, 9f));
            AddAttackOption(pool, AttackState.BackhandSweep, horizontal <= 255f && sameLevel,
                ProximityWeight(dist, 145f, 190f, 7f));
            AddAttackOption(pool, AttackState.OverheadCleave, horizontal <= 310f && vertical < 190f,
                ProximityWeight(dist, 210f, 250f, 6f));
            AddAttackOption(pool, AttackState.ImpalingThrust,
                horizontal >= ImpalingThrustMinRange && horizontal <= ImpalingThrustMaxRange && sameLevel,
                ProximityWeight(dist, 610f, 340f, 8f)); // the gap-closer: peak across its whole 410-810 band
            AddAttackOption(pool, AttackState.TripleReaperCombo, PhaseTwo && horizontal <= 370f && sameLevel,
                ProximityWeight(dist, 220f, 240f, 11f));
            // The chained combos exist in both phases (short in phase 1) and weigh more in phase 2.
            AddAttackOption(pool, AttackState.ReaperWeave, horizontal <= 330f && sameLevel,
                ProximityWeight(dist, 200f, 260f, PhaseTwo ? 11f : 8f));
            AddAttackOption(pool, AttackState.ReapersPendulum, horizontal <= 300f && sameLevel,
                ProximityWeight(dist, 170f, 230f, PhaseTwo ? 10f : 7f));
            AddAttackOption(pool, AttackState.DraggingAdvance, horizontal >= 180f && horizontal <= 700f && sameLevel,
                ProximityWeight(dist, 390f, 330f, 8f));
            AddAttackOption(pool, AttackState.LeapingCleave, vertical > 80f || horizontal >= 380f,
                ProximityWeight(dist, 520f, 480f, 7f));
            AddAttackOption(pool, AttackState.SwordRain, vertical > 90f || horizontal >= 260f,
                ProximityWeight(dist, 520f, 460f, 7f));
            AddAttackOption(pool, AttackState.SwordLineDance, horizontal >= 320f && horizontal <= 900f,
                ProximityWeight(dist, 560f, 400f, PhaseTwo ? 9f : 7f));
            AddAttackOption(pool, AttackState.BoneVolley, horizontal >= 220f && dist <= BoneVolleyMaxRange,
                ProximityWeight(dist, 480f, 420f, 6f));
            AddAttackOption(pool, AttackState.GravelordSpikes, horizontal >= 100f,
                ProximityWeight(dist, 310f, 420f, 7f));
            AddAttackOption(pool, AttackState.GravelordDance, true, PhaseTwo ? 8f : 7f);
            float deathNovaPeakWeight = PhaseTwo ? 6f : 3f;
            if (horizontal < 220f)
            {
                deathNovaPeakWeight *= 0.55f;
            }
            AddAttackOption(pool, AttackState.DeathNova, horizontal <= 480f,
                ProximityWeight(dist, 225f, 360f, deathNovaPeakWeight));
            AddAttackOption(pool, AttackState.MiasmaBreath,
                horizontal >= 110f && horizontal <= 620f && vertical < 240f,
                ProximityWeight(dist, 335f, 320f, 9f));
            AddAttackOption(pool, AttackState.BonePillarCage,
                PhaseTwo && horizontal >= 140f && horizontal <= 620f,
                ProximityWeight(dist, 340f, 360f, 9f));
            // Grave Hands temporarily pulled from the pool (eligibility forced false); restore by deleting "false &&".
            AddAttackOption(pool, AttackState.GraveHands, false && horizontal >= 120f && horizontal <= 700f,
                ProximityWeight(dist, 360f, 420f, 6f));
            AddAttackOption(pool, AttackState.QuietusCombo, PhaseTwo && horizontal <= 390f && sameLevel,
                ProximityWeight(dist, 235f, 250f, 10f));
            AddAttackOption(pool, AttackState.CemeteryMarch,
                horizontal >= 160f && horizontal <= 760f && sameLevel,
                ProximityWeight(dist, 430f, 410f, PhaseTwo ? 6f : 4f));
            // Hollow Command (it raises grave hands) temporarily pulled from the pool; restore by deleting "false &&".
            AddAttackOption(pool, AttackState.HollowCommand, false && horizontal >= 200f && horizontal <= 560f,
                ProximityWeight(dist, 300f, 330f, 5f));
            AddAttackOption(pool, AttackState.GravelordJudgment,
                PhaseTwo && (vertical > 110f || horizontal >= 300f),
                ProximityWeight(dist, 560f, 470f, 10f));

            float total = 0f;
            foreach ((AttackState state, float weight) in pool)
            {
                total += AdjustedSelectionWeight(state, weight);
            }
            if (total > 0.001f)
            {
                float roll = Main.rand.NextFloat(total);
                foreach ((AttackState state, float weight) in pool)
                {
                    float adjusted = AdjustedSelectionWeight(state, weight);
                    if (adjusted <= 0f)
                    {
                        continue;
                    }
                    roll -= adjusted;
                    if (roll <= 0f)
                    {
                        StartAttack(state, player);
                        return;
                    }
                }
            }

            // Geometry/terrain can occasionally leave only a suppressed exact repeat. Choose a valid
            // answer for the current band instead of reviving an invalid option from the random bag.
            StartAttack(FallbackAttack(horizontal, vertical, sameLevel), player);
        }

        static void AddAttackOption(List<(AttackState state, float weight)> pool, AttackState state,
            bool eligible, float weight)
        {
            if (eligible && weight > 0f)
            {
                pool.Add((state, weight));
            }
        }

        static float ProximityWeight(float distance, float idealDistance, float falloffDistance, float peakWeight)
        {
            float closeness = 1f - Math.Abs(distance - idealDistance) / Math.Max(1f, falloffDistance);
            return peakWeight * MathHelper.Lerp(0.42f, 1f, MathHelper.Clamp(closeness, 0f, 1f));
        }

        float AdjustedSelectionWeight(AttackState state, float weight)
        {
            if (state == LastAttack)
            {
                return 0f;
            }

            AttackFamily family = FamilyOf(state);
            if (family == AttackFamily.SwordSingle || family == AttackFamily.SwordSequence
                || family == AttackFamily.GapCloser)
            {
                // Melee is Nito's primary pressure language. Ranged casts now hand off into it while
                // their projectile-owned hazards continue, breaking up the old cast/cast cadence.
                weight *= PhaseTwo ? 2.55f : 2.25f;
            }
            if (family == AttackFamily.SwordSequence && PhaseTwo)
            {
                weight *= 1.5f; // phase 2 throws combos noticeably more often
            }
            if (family != AttackFamily.None && family == FamilyOf(LastAttack))
            {
                weight *= 0.32f;
            }
            if (family != AttackFamily.None && family == FamilyOf(PreviousAttack))
            {
                weight *= 0.68f;
            }

            // Rotation: the longer an eligible attack has gone unused, the likelier it gets.
            int picksUnused = Math.Min(PicksSinceUsed[(int)state], StalenessPickCap);
            float stalenessBoost = 1f + StalenessBoostPerPick * picksUnused;
            weight *= stalenessBoost;
            return weight;
        }

        static AttackFamily FamilyOf(AttackState state) => state switch
        {
            AttackState.SideSweep or AttackState.BackhandSweep or AttackState.OverheadCleave
                or AttackState.ImpalingThrust => AttackFamily.SwordSingle,
            AttackState.TripleReaperCombo or AttackState.QuietusCombo or AttackState.FollowUpSlash
                or AttackState.ReaperWeave or AttackState.ReapersPendulum => AttackFamily.SwordSequence,
            AttackState.DraggingAdvance or AttackState.LeapingCleave => AttackFamily.GapCloser,
            AttackState.SwordRain or AttackState.GravelordJudgment or AttackState.SwordLineDance
                => AttackFamily.OverheadRain,
            AttackState.GravelordSpikes or AttackState.GravelordDance or AttackState.BonePillarCage
                or AttackState.GraveHands or AttackState.CemeteryMarch => AttackFamily.TargetedGround,
            AttackState.BoneVolley or AttackState.HollowCommand => AttackFamily.ProjectileVolley,
            AttackState.DeathNova => AttackFamily.AreaBurst,
            AttackState.MiasmaBreath => AttackFamily.Miasma,
            _ => AttackFamily.None,
        };

        static AttackState FallbackAttack(float horizontal, float vertical, bool sameLevel)
        {
            if (vertical > 80f)
            {
                return AttackState.LeapingCleave;
            }
            if (horizontal > 700f)
            {
                return AttackState.SwordRain;
            }
            if (horizontal >= ImpalingThrustMinRange && horizontal <= ImpalingThrustMaxRange && sameLevel)
            {
                return AttackState.ImpalingThrust;
            }
            if (horizontal > 360f && sameLevel)
            {
                return AttackState.DraggingAdvance;
            }
            return AttackState.SideSweep;
        }

        bool TryStartQueuedAttack(Player player)
        {
            if (QueuedAttack == AttackState.None)
            {
                return false;
            }

            AttackState queued = QueuedAttack;
            int queuedSlashKind = QueuedSlashKind;
            QueuedAttack = AttackState.None;
            QueuedSlashKind = -1;
            if (!IsQueuedAttackEligible(queued, player))
            {
                NPC.netUpdate = true;
                return false;
            }

            StartAttack(queued, player);
            if (queued == AttackState.FollowUpSlash)
            {
                lockedKind = Math.Clamp(queuedSlashKind, 0, 4);
                NPC.netUpdate = true;
            }
            return true;
        }

        void QueueFollowUp(AttackState followUp, Player player)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !IsQueuedAttackEligible(followUp, player))
            {
                return;
            }
            QueuedAttack = followUp;
            QueuedSlashKind = -1;
            NPC.netUpdate = true;
        }

        void TryQueueMeleeFollowUp(Player player, int priorKind)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !PhaseTwo
                || QueuedAttack != AttackState.None || Main.rand.NextFloat() >= 0.85f)
            {
                return;
            }

            float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
            float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
            if (vertical >= 190f || horizontal > ImpalingThrustMaxRange + 30f)
            {
                return;
            }

            int alternateKind = priorKind switch
            {
                0 => 3,
                1 => 4,
                3 => 0,
                4 => 1,
                _ => NextOverheadIsRising ? 4 : 1,
            };

            bool lungeEligible = priorKind != 2 && horizontal >= ImpalingThrustMinRange
                && horizontal <= ImpalingThrustMaxRange + 30f;
            int followUpKind;
            if (horizontal > 330f)
            {
                if (!lungeEligible)
                {
                    return;
                }
                followUpKind = 2;
            }
            else if (lungeEligible && Main.rand.NextBool(3))
            {
                followUpKind = 2;
            }
            else
            {
                followUpKind = alternateKind;
            }

            QueuedAttack = AttackState.FollowUpSlash;
            QueuedSlashKind = followUpKind;
            NPC.netUpdate = true;
        }

        bool IsQueuedAttackEligible(AttackState state, Player player)
        {
            float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
            float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
            bool sameLevel = vertical < 135f;
            return state switch
            {
                AttackState.ImpalingThrust => horizontal >= ImpalingThrustMinRange - 20f
                    && horizontal <= ImpalingThrustMaxRange + 30f && sameLevel,
                AttackState.DraggingAdvance => horizontal >= 160f && horizontal <= 740f && sameLevel,
                AttackState.OverheadCleave => horizontal <= 330f && vertical < 190f,
                AttackState.ReaperWeave or AttackState.ReapersPendulum => horizontal <= 340f && sameLevel,
                AttackState.QuietusCombo => PhaseTwo && horizontal <= 410f && sameLevel,
                AttackState.BonePillarCage => PhaseTwo && horizontal >= 120f && horizontal <= 650f,
                AttackState.GravelordJudgment => PhaseTwo && (vertical > 90f || horizontal >= 260f),
                AttackState.FollowUpSlash => PhaseTwo
                    && horizontal <= ImpalingThrustMaxRange + 30f && vertical < 190f,
                _ => true,
            };
        }

        void RunAttack(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            AttackTimer++;
            switch (State)
            {
                case AttackState.SideSweep:
                    RunSwordAttack(globalNPC, player, lockedKind, 30, 44, StyleFlow, SlashDamage);
                    break;

                case AttackState.BackhandSweep:
                    RunSwordAttack(globalNPC, player, lockedKind, 26, 38, StyleFlow, SlashDamage);
                    break;

                case AttackState.OverheadCleave:
                    RunSwordAttack(globalNPC, player, lockedKind, HeavyTelegraph, 64, StyleHeavy, HeavySlashDamage);
                    break;

                case AttackState.ImpalingThrust:
                    RunImpalingThrust(globalNPC, player, ThrustTelegraphTicks, true);
                    break;

                case AttackState.TripleReaperCombo:
                case AttackState.ReaperWeave:
                case AttackState.ReapersPendulum:
                    RunSwordChain(globalNPC, player);
                    break;

                case AttackState.SwordLineDance:
                    RunSwordLineDance(globalNPC, player);
                    break;

                case AttackState.DraggingAdvance:
                    RunDraggingAdvance(globalNPC, player);
                    break;

                case AttackState.LeapingCleave:
                    RunLeapingCleave(globalNPC, player);
                    break;

                case AttackState.SwordRain:
                    RunSwordRain(globalNPC, player);
                    break;

                case AttackState.BoneVolley:
                    RunBoneVolley(globalNPC, player);
                    break;

                case AttackState.GravelordSpikes:
                    RunGravelordSpikes(globalNPC, player);
                    break;

                case AttackState.GravelordDance:
                    RunGravelordDance(globalNPC, player);
                    break;

                case AttackState.DeathNova:
                    RunDeathNova(globalNPC, player);
                    break;

                case AttackState.MiasmaBreath:
                    RunMiasmaBreath(globalNPC, player);
                    break;

                case AttackState.BonePillarCage:
                    RunBonePillarCage(globalNPC, player);
                    break;

                case AttackState.GraveHands:
                    RunGraveHands(globalNPC, player);
                    break;

                case AttackState.QuietusCombo:
                    RunQuietusCombo(globalNPC, player);
                    break;

                case AttackState.CemeteryMarch:
                    RunCemeteryMarch(globalNPC, player);
                    break;

                case AttackState.HollowCommand:
                    RunHollowCommand(globalNPC, player);
                    break;

                case AttackState.GravelordJudgment:
                    RunGravelordJudgment(globalNPC, player);
                    break;

                case AttackState.FollowUpSlash:
                    if (lockedKind == 2)
                    {
                        // A follow-up thrust is the same lunge as ImpalingThrust (it can start 400+ px
                        // away), so it uses the same distance-solved dash AND the same 34-tick tell with
                        // the white flash (it was 26, too short for the flash's 30-tick lead).
                        RunImpalingThrust(globalNPC, player, ThrustTelegraphTicks, false);
                        break;
                    }
                    RunSwordAttack(globalNPC, player, lockedKind, 22, 30, StyleFlow, SlashDamage, canQueueFollowUp: false);
                    break;

                case AttackState.PhaseTransition:
                    RunDeathNova(globalNPC, player);
                    break;

                case AttackState.ComboRecovery:
                    RunComboRecovery();
                    break;

            }
        }

        // Approach speed while cocking a swing, and the forward step a swing releases with (before the
        // phase/SwipePush multipliers). Shared by the single swipes and the chain engine.
        static float SwipeApproachSpeed(int kind)
        {
            if (kind == 1)
            {
                return 1.9f;
            }
            if (kind == 3)
            {
                return 2.15f;
            }
            return 2.4f;
        }

        static float SwipePush(int kind)
        {
            if (kind == 1)
            {
                return 2.8f;
            }
            if (kind == 3)
            {
                return 3.25f;
            }
            return 3.8f;
        }

        ///<summary>One committed swipe (side / backhand / overhead / follow-up) with a rolled timing
        ///variant so the same three moves don't have one rhythm. Timeline (ticks from AttackTimer 1):
        ///  Standard: the authored heavy greatsword telegraph, release gap and style (overhead is Heavy, the rest Flow).
        ///  Quick:    20t tell, released 8t later, Fast style: a snappy flick.
        ///  Delayed:  standard tell + 8t, plus +14t held beat (+22t net past Standard release) before a Fast slash:
        ///            lands right inside an early roller's 22-30t post-roll gap instead of letting them re-roll.
        ///Facing stays live deeper into the heavy windup (locking 9t before release) and SwipePushScale steps hard
        ///forward so backward walking cannot freely out-space the greatsword.</summary>
        void RunSwordAttack(tsorcRevampGlobalNPC globalNPC, Player player, int slashKind, int standardTelegraph,
            int standardRelease, int standardStyle, int damage, bool canQueueFollowUp = true)
        {
            int releaseGap = standardRelease - standardTelegraph;
            int telegraphTicks = Telegraph(standardTelegraph);
            int style = standardStyle;

            if (TimingVariant == VariantQuick)
            {
                telegraphTicks = Telegraph(20);
                releaseGap = 8;
                style = StyleFast;
            }
            else if (TimingVariant == VariantDelayed)
            {
                telegraphTicks = Telegraph(standardTelegraph + 8);
                releaseGap = (standardRelease - standardTelegraph) + 14;
                style = StyleFast;
            }

            int releaseTick = telegraphTicks + releaseGap;
            int faceLockTick = Math.Max(1, releaseTick - 9);
            int endTick = releaseTick + SlashStyleTicks(style) + SlashReturnTicks;

            if (AttackTimer <= releaseTick)
            {
                globalNPC.AttackCommitted = true;
            }
            if (AttackTimer == 1)
            {
                TelegraphCue(Color.LightGray);
                ArmSlashWindup(slashKind, 1, releaseTick);
            }
            if (AttackTimer < releaseTick)
            {
                // Heavy windup stalks forward with live facing until 9 ticks before release, then locks so a
                // well-timed roll-through cleanly evades rather than spinning the hitbox mid-swing.
                bool canTurn = AttackTimer <= faceLockTick;
                AdvanceTowardPlayer(player, SwipeApproachSpeed(slashKind), 0.18f, updateFacing: canTurn);
                SwordTelegraphDust(slashKind);
            }
            if (AttackTimer == releaseTick)
            {
                // Strong forward step on release so walking backward during the heavy windup gets caught.
                NPC.velocity.X = lockedDir * SwipePush(slashKind) * SwipePushScale;
                SpawnSlash(slashKind, damage, style);
                NPC.netUpdate = true;
            }
            else if (AttackTimer > releaseTick)
            {
                NPC.velocity.X *= 0.9f;
            }

            // Downward Overhead Cleave slams the floor near the end of its fast drop (progress ~0.85),
            // throwing up a short-range dirt-clod & dark-gray smoke-gore cloud that inflicts Stagger + Slow.
            if (State == AttackState.OverheadCleave && slashKind == 1)
            {
                int slamOffset = style == StyleHeavy ? 16 : 10;
                if (AttackTimer == releaseTick + slamOffset && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Vector2 slamProbe = NPC.Bottom + new Vector2(lockedDir * 145f, 0f);
                    if (FindGroundSurface(slamProbe, out Vector2 slamFloor, 6))
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), slamFloor, Vector2.Zero,
                            ModContent.ProjectileType<NitoSlamCloud>(), BoneDamage, 3f, Main.myPlayer,
                            lockedDir, PhaseTwo ? 1f : 0f);
                    }
                }
            }

            if (AttackTimer >= endTick)
            {
                if (canQueueFollowUp)
                {
                    TryQueueMeleeFollowUp(player, slashKind);
                }
                EndAttack(34);
            }
        }

        ///<summary>The combo engine: a chain of 1-6 swipes with ONE telegraph up front, a short held beat
        ///between cuts, and no separate recovery per cut: the ease-out tail of each swing IS its
        ///recovery. Used by ReaperWeave (random pole-to-pole chain), ReapersPendulum (strict back and
        ///forth) and TripleReaperCombo (fixed 0-3-1).
        ///
        ///WHY THEY CHAIN: every swipe is an arc between two poles. Kinds 0 and 1 start at the UP-BACK
        ///pole (phi about -2.2) and end DOWN-FORWARD (about +0.65); kinds 3 and 4 do the reverse. So
        ///any cut that ends at one pole can be followed by ANY cut that starts there: the blade never
        ///snaps between cuts, it just rests a beat at the pole (the held windup) and swings back.
        ///
        ///TIMELINE (ticks): tell = Telegraph(base); cut n releases at cursor; its tail ends
        ///cursor + style ticks; the next cut releases `hold` ticks later (chained windup from the
        ///end pose). Flow cut 33t + hold 14 = 47t period; Fast cut 31t + hold 12 = 43t; the finisher is
        ///Heavy (44t tail). Fairness (attack-timing-design 2): live windows are ~11-18t (< the 22t
        ///roll); the next cut's blade doesn't reach the player until 6-12t after its release, i.e.
        ///more than 30t after the previous live window closed, so a late roller has their next roll.
        ///The hold re-faces the player, so rolling through him costs exactly the current cut.
        ///
        ///The server may cut the chain short (ComboEndStep) when the player leaves ComboContinueRange;
        ///clients follow the synced value. ComboLength stays the planned length so the cut-short last cut
        ///keeps the style it was thrown with.</summary>
        void RunSwordChain(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int baseTelegraph = 28;
            // RecockExtraHoldTicks lengthens every held beat so the exaggerated re-cock (ResolveSwordPose)
            // has time to read; it also pushes the next live window further from the last one.
            int hold = 8 + RecockExtraHoldTicks;

            if (State == AttackState.ReaperWeave)
            {
                baseTelegraph = 30;
            }
            else if (State == AttackState.ReapersPendulum)
            {
                baseTelegraph = 26;
                hold = 6 + RecockExtraHoldTicks;
            }

            int telegraphTicks = Telegraph(baseTelegraph);
            int plannedLength = Math.Clamp(ComboLength, 1, MaxComboSteps);
            int stepCount = Math.Clamp(ComboEndStep + 1, 1, plannedLength);
            bool fastChain = State == AttackState.ReapersPendulum;
            int firstKind = ComboKinds & 7;

            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(180, 180, 210));
                ArmSlashWindup(firstKind, 1, telegraphTicks);
            }
            if (AttackTimer <= telegraphTicks)
            {
                // Same readable advancing tell as a single swipe. Facing stays live until 8 ticks before
                // the release, then locks so a last-moment roll-through can't spin the first cut around.
                AdvanceTowardPlayer(player, SwipeApproachSpeed(firstKind), 0.16f,
                    updateFacing: AttackTimer <= telegraphTicks - 8);
                SwordTelegraphDust(firstKind);
            }

            // Walk the timeline. Every value is derived from AttackTimer + the synced script, so a
            // client needs no extra state to follow it.
            int cursor = telegraphTicks;
            int lastTailEnd = 0;
            ComboContinueGlow = 0f;
            for (int step = 0; step < stepCount; step++)
            {
                // lastStep = the last cut actually thrown (the server may cut the chain short);
                // plannedFinisher = the cut the script made the heavy one. They only differ after a cut-short.
                bool lastStep = step == stepCount - 1;
                bool plannedFinisher = step == plannedLength - 1;
                int kind = (ComboKinds >> (3 * step)) & 7;
                int style = StyleFlow;

                if (fastChain && !plannedFinisher)
                {
                    style = StyleFast;
                }
                else if (plannedFinisher && !fastChain)
                {
                    style = StyleHeavy;
                }

                int tailEnd = cursor + SlashStyleTicks(style);
                int nextRelease = tailEnd + hold;

                // Combo-continues glow: only on cuts that have another cut after them. It builds over this
                // cut's follow-through, holds full through the held beat, and drops off over the first 6
                // ticks of the next cut. A server cut-short makes this step the last, so the glow stops.
                if (!lastStep && AttackTimer >= cursor && AttackTimer < nextRelease + 6)
                {
                    float buildUp = MathHelper.Clamp((AttackTimer - cursor) / (float)Math.Max(1, tailEnd - cursor), 0f, 1f);
                    float dropOff = MathHelper.Clamp((nextRelease + 6 - AttackTimer) / 6f, 0f, 1f);
                    float stepGlow = Math.Min(buildUp, dropOff);
                    ComboContinueGlow = Math.Max(ComboContinueGlow, stepGlow);
                }

                if (AttackTimer == cursor)
                {
                    int damage = lastStep ? HeavySlashDamage : SlashDamage;
                    NPC.velocity.X = lockedDir * SwipePush(kind) * SwipePushScale;
                    // Reaper Weave throws up to 5 cuts; only its last one leaves phase-2 fire, or the
                    // chain paves the arena in it.
                    bool leavesFire = State != AttackState.ReaperWeave || lastStep;
                    SpawnSlash(kind, damage, style, leavesFire);
                    NPC.netUpdate = true;
                }
                else if (AttackTimer > cursor && AttackTimer < tailEnd)
                {
                    NPC.velocity.X *= 0.9f; // the release step bleeds off through the follow-through
                }

                if (!lastStep && AttackTimer == tailEnd)
                {
                    // Between cuts. Only the server decides to stop early (clients follow ComboLength).
                    float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
                    float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
                    bool inRange = horizontal <= ComboContinueRange && vertical < ComboContinueHeight;

                    if (!inRange && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        ComboEndStep = step;
                        NPC.netUpdate = true;
                    }
                    else
                    {
                        int nextKind = (ComboKinds >> (3 * (step + 1))) & 7;
                        FacePlayer(player);
                        ArmSlashWindup(nextKind, tailEnd, nextRelease, chained: true);
                    }
                }
                else if (!lastStep && AttackTimer > tailEnd && AttackTimer < nextRelease)
                {
                    // The held beat: keep closing (this is where phase 2's harder approach scale
                    // matters), with dust on the blade so the next cut is telegraphed. He re-faces
                    // during the first half of the hold only, then the aim is locked for the release.
                    int nextKind = (ComboKinds >> (3 * (step + 1))) & 7;
                    AdvanceTowardPlayer(player, SwipeApproachSpeed(nextKind), 0.16f,
                        updateFacing: AttackTimer <= tailEnd + hold / 2);
                    SwordTelegraphDust(nextKind);
                }

                lastTailEnd = tailEnd;
                cursor = nextRelease;
            }

            globalNPC.AttackCommitted = AttackTimer <= lastTailEnd - 8;

            int endTick = lastTailEnd + SlashReturnTicks;
            if (AttackTimer >= endTick)
            {
                EndAttack(34);
            }
        }

        ///<summary>A committed forward LUNGE rather than the old stationary poke — sells the thrust the
        ///way a real gap-closer reads (and a whiffed one leaves him overextended, a fair punish window)
        ///instead of a blade that merely stretches in place. NitoSwordSlash's hitbox already re-reads
        ///owner.Center every frame, so physically dashing Nito carries the whole thrust arc with him;
        ///no hitbox-side change needed. Kept as its own method (not RunSwordAttack) because it needs to
        ///drive velocity itself instead of just braking.</summary>
        void RunImpalingThrust(tsorcRevampGlobalNPC globalNPC, Player player, int baseTelegraph, bool canQueueFollowUp)
        {
            // The lunge used to be a fixed 7.8 px/tick spring that bled off at 0.94/tick: ~120px of
            // travel, on an attack that starts 410-810px away. It now solves its own distance: cruise
            // at DashSpeed until the blade is in reach, release the slash there, then let the same
            // 0.94 decay carry him the last stretch into the player.
            //
            // Reach: the hitbox line runs 60px behind to 170px ahead of the blade centre, which sits
            // SlashReach (60 -> 180) past the hand, 56px in front of NPC.Center. So the tip is 286px out
            // at release and 406px out 18 ticks later; stopping the dash 210px short puts a player who
            // stayed put inside the blade's length from the first live tick.
            // Counter: live window is 18 ticks (< the 22-tick roll), so rolling through him is clean.
            // Backing away is NOT a counter at 11 px/tick. (The blade line sits ~54px above the floor, a
            // 34px band, so a jump only clears it at the very top of the arc: the roll is the answer.)
            float dashSpeed = PhaseTwo ? 15f : 13.5f; // px/tick cruise; decisively faster than a player's 8 px/t roll
            const float DashAccel = 0.35f;            // lerp toward dashSpeed; reads as a spring, not a teleport
            const int DashRampTicks = 2;              // the lerp ramp costs ~20px of travel = ~2 cruise ticks
            const int MaxDashTicks = 64;              // 64 * 13.5 = 864px: covers ImpalingThrustMaxRange from standing
            const int FollowThroughTicks = 36;        // release -> end
            const float ThrustStandOff = 150f;        // reduced from 210: overshoots a retreating player so roll-through is required
            const float CleaveStandOff = 120f;        // vertical read can turn this into a cleave (kind 1/4): shorter reach
            const float TargetLeadTicks = 18f;        // lead the player's velocity, same as LeapingCleave

            int telegraphTicks = Telegraph(baseTelegraph);
            int aimLockTick = Math.Max(18, telegraphTicks - 7);
            int dashStartTick = telegraphTicks + 1;

            if (AttackTimer == dashStartTick)
            {
                // Solved once, on every machine (the server's value wins on the next sync). Distance is
                // measured forward along the locked facing, so a player who slipped behind him during
                // the locked telegraph gives a negative gap -> 0 travel -> he swings at once, in place.
                float standOff = lockedKind == 2 ? ThrustStandOff : CleaveStandOff;
                float targetX = player.Center.X + player.velocity.X * TargetLeadTicks;
                float forwardGap = (targetX - NPC.Center.X) * lockedDir;
                float travel = Math.Max(0f, forwardGap - standOff);
                int cruiseTicks = (int)Math.Ceiling(travel / dashSpeed);

                ThrustDashTicks = Math.Clamp(cruiseTicks + DashRampTicks, DashRampTicks, MaxDashTicks);
                NPC.netUpdate = true;
            }

            int releaseTick = dashStartTick + ThrustDashTicks;
            int endTick = releaseTick + FollowThroughTicks;

            if (AttackTimer <= releaseTick)
            {
                globalNPC.AttackCommitted = true;
            }
            if (AttackTimer == 1)
            {
                TelegraphCue(Color.LightGray);
                ArmSlashWindup(lockedKind, 1, telegraphTicks + 10);
            }
            if (AttackTimer == ThrustFlashStartTick && !Main.dedServ)
            {
                // The sword flashes white (drawn in PreDraw from the same tick math). Add a sharp cue and a
                // crisp burst of bright sparks along the blade so the flash is heard as well as seen.
                SoundEngine.PlaySound(SoundID.Item60 with { Volume = 0.7f, Pitch = 0.25f }, NPC.Center);

                Vector2 flashHilt = NPC.Center + new Vector2(lockedDir * SwordPivotX, SwordPivotY + GroundSinkPixels);
                for (int i = 0; i < 18; i++)
                {
                    Vector2 sparkPosition = flashHilt + new Vector2(lockedDir * Main.rand.NextFloat(20f, 200f), Main.rand.NextFloat(-6f, 6f));
                    int sparkType = i % 3 == 0 ? DustID.AncientLight : DustID.WhiteTorch;
                    Dust spark = Dust.NewDustPerfect(sparkPosition, sparkType,
                        new Vector2(lockedDir * Main.rand.NextFloat(1.2f, 3.8f), Main.rand.NextFloat(-1.8f, 0.4f)),
                        Main.rand.Next(0, 26), default, Main.rand.NextFloat(0.75f, 1.35f));
                    spark.noGravity = true;
                }
            }

            if (AttackTimer <= aimLockTick)
            {
                // Walk the coil into useful thrust range. The final 7 ticks are locked and still,
                // preserving a clear heavy-greatsword read before the lunge begins.
                AdvanceTowardPlayer(player, 2.55f, 0.18f, updateFacing: true);
                SwordTelegraphDust(lockedKind);
            }
            else if (AttackTimer <= telegraphTicks)
            {
                NPC.velocity.X *= 0.8f;
                SwordTelegraphDust(lockedKind);
            }
            else if (AttackTimer <= releaseTick)
            {
                // The dash: cruise toward the locked side with a velocity-interpolated wake (<= 4px gap)
                // and kicked-up flashes at his feet every 4 ticks so the charge reads as one committed move.
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, lockedDir * dashSpeed, DashAccel);
                SwordTelegraphDust(lockedKind);
                FootstepEffects();

                if (!Main.dedServ)
                {
                    const int WakeCount = 4;
                    for (int i = 0; i < WakeCount; i++)
                    {
                        float fraction = (i + Main.rand.NextFloat()) / WakeCount;
                        Vector2 wakePos = NPC.Bottom - new Vector2(NPC.velocity.X * fraction, Main.rand.NextFloat(10f, 110f))
                            + new Vector2(Main.rand.NextFloat(-24f, 24f), 0f);
                        int wakeType = PhaseTwo && i % 2 == 0 ? DustID.RedTorch : DustID.Shadowflame;
                        if (!PhaseTwo && i % 2 == 1)
                        {
                            wakeType = DustID.BoneTorch;
                        }
                        Dust wake = Dust.NewDustPerfect(wakePos, wakeType,
                            new Vector2(-lockedDir * Main.rand.NextFloat(1.4f, 3.6f), Main.rand.NextFloat(-1.2f, 0.6f)),
                            Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.95f, 1.4f));
                        wake.noGravity = true;
                    }

                    if (AttackTimer % 2 == 0)
                    {
                        Dust trailSmoke = Dust.NewDustPerfect(NPC.Bottom + new Vector2(-lockedDir * 24f, Main.rand.NextFloat(-40f, -8f)),
                            DustID.Smoke, new Vector2(-lockedDir * Main.rand.NextFloat(0.8f, 2.2f), Main.rand.NextFloat(-1.2f, -0.2f)),
                            155, new Color(46, 40, 54), Main.rand.NextFloat(0.55f, 0.78f));
                        trailSmoke.noGravity = true;
                        trailSmoke.noLight = true;
                        trailSmoke.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    }
                }

                if (AttackTimer % 4 == 0)
                {
                    tsorcRevampAIs.SpawnLeapTelegraph(NPC, new Color(18, 2, 7));
                }
            }
            else
            {
                // Momentum carries him through the strike, bleeding off gradually instead of snapping
                // to a stop: he finishes the lunge next to the target, not a screen away from it.
                NPC.velocity.X *= 0.94f;
            }

            if (AttackTimer == releaseTick)
            {
                SpawnSlash(lockedKind, SlashDamage);
            }
            if (AttackTimer >= endTick)
            {
                // The dash only exists to close distance; the chained swipes are the payoff, thrown once
                // he is in range. Phase 2 always follows up, phase 1 usually does. The chain itself checks
                // range (IsQueuedAttackEligible), so a dodged dash that ends far away queues nothing.
                if (canQueueFollowUp && Main.netMode != NetmodeID.MultiplayerClient
                    && (PhaseTwo || Main.rand.NextFloat() < 0.7f))
                {
                    QueueFollowUp(AttackState.ReaperWeave, player);
                }
                EndAttack(52);
            }
        }

        ///<summary>Ported (conceptually — Nito isn't on the Invader/PuppetNPC rig) from
        ///StuddedLeatherWarrior's LowAxeRun -> RisingUppercutLeap combo: drag the blade in at a capped
        ///chase speed, then launch a ballistically-timed rising leap-uppercut so it lands ON the player
        ///instead of falling short or overshooting. The correct read for the player is to dodge INTO
        ///him (roll through/toward), not retreat — he's closing ground, not swinging in place.
        ///
        ///Kind 4 ("rising cut") does double duty for both halves: its own START pose (progress=0) is
        ///already a held-low, angled-down-and-forward stance — which matters because the sword is a
        ///background layer drawn behind the body. The old repeated side-sweep's REST pose pointed
        ///straight back (idlePhi = -Pi), which would sit almost entirely hidden behind his own
        ///silhouette for the whole run-in — an unreadable telegraph. Holding kind 4's start pose keeps
        ///the blade visibly out front the entire chase, and its full arc (down-forward -> up-back) IS
        ///the rising uppercut, so releasing it at the leap is a seamless continuation of the held pose
        ///rather than a snap to a different angle.</summary>
        void RunDraggingAdvance(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            const float RunSpeed = 4.2f;          // capped chase speed while dragging the blade in (outpaces backward walk)
            const float RunAccel = 0.32f;
            const int RunWindupTicks = 20;        // blade eases from idle into the held drag pose
            const int RunMaxTicks = 100;          // safety: force the leap even if never quite in range
            const float UppercutRange = 185f;     // distance the run gives way to the leap-uppercut at
            const float UppercutUpSpeed = 8.5f;
            const float UppercutForwardMin = 4.2f;  // never a half-hearted lunge
            const float UppercutForwardMax = 11.0f; // catches fleeing/jumping players without teleporting
            const float UppercutLeadTicks = 14f;

            globalNPC.AttackCommitted = true; // fully committed the whole way through — chasing or mid-air, not swinging in place

            if (!DragRunLeapLaunched)
            {
                if (AttackTimer == 1)
                {
                    TelegraphCue(new Color(170, 170, 190));
                    ArmSlashWindup(4, 1, RunWindupTicks); // eases to kind 4's down-forward start pose, then holds
                }
                FacePlayer(player); // re-face every tick — he's actively chasing, not committed to a fixed line
                float runSpeed = RunSpeed * ApproachScale; // same per-phase boost as AdvanceTowardPlayer
                NPC.velocity.X = MathHelper.Clamp(MathHelper.Lerp(NPC.velocity.X, lockedDir * runSpeed, RunAccel), -runSpeed, runSpeed);
                DragDust();

                bool inRange = NPC.Distance(player.Center) <= UppercutRange;
                if ((inRange && AttackTimer >= RunWindupTicks) || AttackTimer >= RunMaxTicks)
                {
                    // Ballistically timed with velocity lead so the rising uppercut intercepts moving targets.
                    float predictedX = player.Center.X + player.velocity.X * UppercutLeadTicks;
                    lockedDir = predictedX >= NPC.Center.X ? 1 : -1;
                    NPC.direction = lockedDir;
                    NPC.spriteDirection = lockedDir;
                    float dx = Math.Abs(predictedX - NPC.Center.X);
                    float airtime = 2f * UppercutUpSpeed / Math.Max(NPC.gravity, 0.1f);
                    float forwardSpeed = MathHelper.Clamp(dx / airtime, UppercutForwardMin, UppercutForwardMax);
                    NPC.velocity = new Vector2(lockedDir * forwardSpeed, -UppercutUpSpeed);
                    DragRunLeapLaunched = true;
                    SpawnSlash(4, HeavySlashDamage, StyleHeavy);
                    NPC.netUpdate = true;
                }
            }
            // Wait until the armed hit window (~18t) has finished and Nito touches down; BeginSwordSettle
            // smoothly eases the blade home from wherever the follow-through tail is on landing.
            else if (AttackTimer > SlashActiveStartTick + 18 && NPC.collideY)
            {
                UsefulFunctions.ScreenShake(NPC.Bottom, 3.5f, 8, 5f, 350f);
                TryQueueMeleeFollowUp(player, 4);
                EndAttack(58);
            }

            if (AttackTimer >= 220)
            {
                EndAttack(58);  // absolute safety valve if he somehow never lands
            }
        }

        void RunLeapingCleave(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            const int LeapLaunchTick = 28;
            const int DescentSlashTick = 70; // peak speed at tick 82 during descent, armed through landing (~tick 87)
            globalNPC.AttackCommitted = AttackTimer <= 92;

            if (AttackTimer == 1)
            {
                TelegraphCue(Color.White);
                ArmSlashWindup(1, 1, DescentSlashTick);
            }
            if (AttackTimer < LeapLaunchTick)
            {
                FacePlayer(player);
                NPC.velocity.X *= 0.75f;
                SwordTelegraphDust(1);
            }
            if (AttackTimer == LeapLaunchTick)
            {
                // Solve the leap against the player's near-future horizontal position; aim locks here so a
                // clean dodge still creates a real punish window.
                float upSpeed = 8.8f;
                float airtime = 2f * upSpeed / Math.Max(NPC.gravity, 0.1f);
                float targetX = player.Center.X + player.velocity.X * 18f;
                lockedDir = targetX >= NPC.Center.X ? 1 : -1;
                NPC.direction = lockedDir;
                NPC.spriteDirection = lockedDir;
                float forwardSpeed = MathHelper.Clamp(Math.Abs(targetX - NPC.Center.X) / airtime, 4.8f, 10.5f);
                NPC.velocity = new Vector2(lockedDir * forwardSpeed, -upSpeed);
                NPC.netUpdate = true;
            }

            // Release the heavy downward cleave on descent (tick 70), or immediately if an elevated platform
            // catches him earlier, so the active blade always sweeps through player height into landing.
            bool earlyPlatformTouchdown = AttackTimer >= LeapLaunchTick + 14 && NPC.collideY && SlashActiveKind < 0
                && Main.netMode != NetmodeID.MultiplayerClient;
            if ((AttackTimer == DescentSlashTick && SlashActiveKind < 0) || earlyPlatformTouchdown)
            {
                SpawnSlash(1, HeavySlashDamage, StyleHeavy);
            }

            if (SlashActiveKind >= 0 && AttackTimer > SlashActiveStartTick + 18 && NPC.collideY)
            {
                UsefulFunctions.ScreenShake(NPC.Bottom, 5.5f, 12, 6f, 500f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 72f, 0f), 8, 1.25f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 132f, 0f), 13, 1.15f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 192f, 0f), 18, 1.0f);
                TryQueueMeleeFollowUp(player, 1);
                EndAttack(68);
            }
            if (AttackTimer >= 165)
            {
                EndAttack(68);
            }
        }

        void RunSwordRain(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(28);
            const int RainTicks = 54;
            int rainInterval = PhaseTwo ? 4 : 5;
            globalNPC.AttackCommitted = AttackTimer <= cast + RainTicks;

            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(160, 160, 210));
            }
            if (AttackTimer < cast)
            {
                NPC.velocity.X *= 0.8f;
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        int skyType = i == 0 ? DustID.Shadowflame : DustID.BoneTorch;
                        Vector2 skyPos = player.Center + new Vector2(Main.rand.NextFloat(-175f, 175f), Main.rand.NextFloat(-340f, -260f));
                        Dust forecast = Dust.NewDustPerfect(skyPos, skyType,
                            new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), Main.rand.NextFloat(1.0f, 2.4f)),
                            Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.95f, 1.35f));
                        forecast.noGravity = true;
                    }
                }
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer >= cast
                && AttackTimer <= cast + RainTicks && (AttackTimer - cast) % rainInterval == 0)
            {
                float predictedCenterX = player.Center.X + player.velocity.X * 20f;
                Vector2 pos = new Vector2(predictedCenterX + Main.rand.NextFloat(-175f, 175f), player.Center.Y - 330f);
                Vector2 aimTarget = new Vector2(predictedCenterX + Main.rand.NextFloat(-36f, 36f), player.Center.Y);
                Vector2 velocity = UsefulFunctions.Aim(pos, aimTarget, 11f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, velocity, ModContent.ProjectileType<NitoCeilingSpike>(), BoneDamage, 1f, Main.myPlayer, 14f, ArenaFloorY);
            }
            if (AttackTimer >= cast + RainTicks + 8)
            {
                QueueMeleePressure(player);
                EndAttack(58);
            }
        }

        ///<summary>SWORD LINE DANCE: Sword Rain's sky spikes, laid out as a wall that WALKS IN from the far
        ///side of the player toward Nito. Purpose: punish standing off at range by herding the target
        ///toward him (the follow-up is always melee pressure).
        ///
        ///Spec card: rows 2 (phase 1) / 3 (phase 2), 42t apart. Each row = 6 columns, 102px apart, first
        ///column 300px BEHIND the player (the outside edge), marching inward toward Nito, so the row
        ///covers +300 -> -210px around the player's position at the row's spawn (510px wide). Each column
        ///= 3 spikes 34px apart (even spacing across columns too: 20px gaps, too tight for a 20px player),
        ///and only the middle spike draws a portal, so the voids sit a clean 102px apart. Column n lands 18 + 7n ticks after its
        ///row spawns, so the wave front travels 102/7 = ~14.6 px/tick. Every spike
        ///owns its portal telegraph (NitoCeilingSpike delay, 24t minimum) directly above where it falls,
        ///so the tell is exactly the danger column. Each row is re-anchored on the player's NEW position
        ///and away-from-Nito side, so row 2 pushes again from wherever they retreated to. Per-player: the
        ///whole layout repeats for every living player within 1600px. Spikes start straight above the
        ///landing point (330px up, less under a low ceiling; a column under a wall is skipped).</summary>
        void RunSwordLineDance(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            const int ColumnsPerRow = 6;
            const float ColumnSpacing = 102f; // was 72: +30px per gap widens the row from 360 to 510px
            const float OutsideMargin = 300f;
            const float SpikeSpread = 34f; // ColumnSpacing / 3, so spikes are evenly spaced across columns
            const int ColumnStagger = 7;
            const int ColumnPortalTicks = 18;
            const int RowGap = 42;
            const float SpawnHeight = 330f;
            const float MinSpawnHeight = 60f;

            int cast = Telegraph(26);
            int rows = PhaseTwo ? 3 : 2;
            int lastRowTick = cast + RowGap * (rows - 1);
            globalNPC.AttackCommitted = AttackTimer <= lastRowTick;

            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(160, 160, 210));
            }
            if (AttackTimer < cast)
            {
                FacePlayer(player);
                NPC.velocity.X *= 0.8f;

                // Forecast the first row: bone/shadow dust in the sky along the line the columns will fill.
                if (!Main.dedServ)
                {
                    float forecastAway = player.Center.X >= NPC.Center.X ? 1f : -1f;
                    for (int i = 0; i < 3; i++)
                    {
                        float forecastX = player.Center.X + forecastAway * OutsideMargin
                            - forecastAway * ColumnSpacing * Main.rand.Next(ColumnsPerRow);
                        int forecastType = i == 0 ? DustID.Shadowflame : DustID.BoneTorch;
                        Dust dust = Dust.NewDustPerfect(new Vector2(forecastX, player.Center.Y - SpawnHeight + Main.rand.NextFloat(-14f, 14f)),
                            forecastType, new Vector2(0f, Main.rand.NextFloat(0.8f, 2.2f)), Main.rand.Next(35, 60),
                            default, Main.rand.NextFloat(0.95f, 1.3f));
                        dust.noGravity = true;
                    }
                }
            }

            int ticksSinceCast = AttackTimer - cast;
            if (Main.netMode != NetmodeID.MultiplayerClient && ticksSinceCast >= 0
                && AttackTimer <= lastRowTick && ticksSinceCast % RowGap == 0)
            {
                for (int playerIndex = 0; playerIndex < Main.maxPlayers; playerIndex++)
                {
                    Player target = Main.player[playerIndex];
                    if (!target.active || target.dead || NPC.Distance(target.Center) > 1600f)
                    {
                        continue;
                    }

                    float awayFromBoss = target.Center.X >= NPC.Center.X ? 1f : -1f;
                    float anchorX = target.Center.X + awayFromBoss * OutsideMargin;

                    for (int column = 0; column < ColumnsPerRow; column++)
                    {
                        float columnX = anchorX - awayFromBoss * ColumnSpacing * column;
                        int delay = ColumnPortalTicks + column * ColumnStagger;

                        // Stop 32px short of any ceiling so a spike never starts inside stone. A column
                        // under a wall or a very low ceiling would start buried, so it is skipped.
                        float spawnHeight = SpawnHeight;
                        for (float probeHeight = 48f; probeHeight <= SpawnHeight; probeHeight += 16f)
                        {
                            Vector2 probe = new Vector2(columnX - 7f, target.Center.Y - probeHeight);
                            if (Collision.SolidCollision(probe, 14, 14))
                            {
                                spawnHeight = probeHeight - 32f;
                                break;
                            }
                        }
                        if (spawnHeight < MinSpawnHeight)
                        {
                            continue;
                        }

                        // side 0 is the middle spike and owns the column's portal; ai[2] = 1 hides the outer two's.
                        for (int side = -1; side <= 1; side++)
                        {
                            Vector2 spawnPosition = new Vector2(columnX + side * SpikeSpread, target.Center.Y - spawnHeight);
                            float hidePortal = 1f;
                            if (side == 0)
                            {
                                hidePortal = 0f;
                            }
                            Projectile.NewProjectile(NPC.GetSource_FromThis(), spawnPosition, new Vector2(0f, 8.5f),
                                ModContent.ProjectileType<NitoCeilingSpike>(), BoneDamage, 1f, Main.myPlayer, delay, ArenaFloorY, hidePortal);
                        }
                    }
                }
            }

            // The spikes own their portal, fall and death; once the last row is out he can start a melee
            // answer while it resolves (the point of the attack is to leave the player near him).
            if (AttackTimer >= lastRowTick + 10)
            {
                QueueMeleePressure(player);
                EndAttack(58);
            }
        }

        ///<summary>Each wave's shards materialise in mid-air and spin before launching with a partial
        ///ballistic velocity lead so steady sideways walking is clipped rather than freely dodging all
        ///three waves. Phase 2 tightens charge/wave cadence and widens the fan to 7 shards.</summary>
        void RunBoneVolley(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int shardCharge = PhaseTwo ? 30 : 38;
            int waveGap = PhaseTwo ? 28 : 34;
            float shardSpeed = PhaseTwo ? 10.8f : 9.5f;
            int halfFan = PhaseTwo ? 3 : 2;
            float fanStep = PhaseTwo ? 0.11f : 0.13f;

            int cast = Telegraph(26);
            globalNPC.AttackCommitted = AttackTimer <= cast + shardCharge + waveGap * 2;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(180, 180, 180));
            }
            if (AttackTimer < cast)
            {
                FacePlayer(player);
                NPC.velocity.X *= 0.85f;
            }
            if (Main.netMode != NetmodeID.MultiplayerClient
                && (AttackTimer == cast || AttackTimer == cast + waveGap || AttackTimer == cast + waveGap * 2))
            {
                for (int i = -halfFan; i <= halfFan; i++)
                {
                    // Spawned motionless — the shard holds position for shardCharge ticks, then aims
                    // itself at Nito's target with partial velocity lead and launches along this fan offset.
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center + new Vector2(lockedDir * 70f, -88f),
                        new Vector2(lockedDir * shardSpeed, 0f), ModContent.ProjectileType<NitoBoneShard>(), BoneDamage, 1f,
                        Main.myPlayer, shardCharge, NPC.whoAmI, i * fanStep);
                }
            }
            // The shards own their full charge/re-aim/launch sequence. Once the last wave has been
            // placed, Nito can begin a proper melee state while that wave is still charging.
            if (AttackTimer >= cast + waveGap * 2 + 8)
            {
                QueueMeleePressure(player);
                EndAttack(64);
            }
        }

        void RunGravelordSpikes(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(26);
            globalNPC.AttackCommitted = AttackTimer <= cast + 24;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(140, 140, 160));
            }
            if (AttackTimer < cast)
            {
                NPC.velocity.X *= 0.8f;
                GraveDust(player.Bottom);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer == cast)
            {
                // 2-stage pincer: inner 3 spikes erupt first (14t delay), then outer 4 spikes (24t delay)
                // catch players who only take one short step away from the center.
                SpawnGroundSpike(player.Bottom + new Vector2(-56f, 0f), 14, 1.15f);
                SpawnGroundSpike(player.Bottom, 14, 1.25f);
                SpawnGroundSpike(player.Bottom + new Vector2(56f, 0f), 14, 1.15f);

                SpawnGroundSpike(player.Bottom + new Vector2(-168f, 0f), 24, 1.05f);
                SpawnGroundSpike(player.Bottom + new Vector2(-112f, 0f), 24, 1.1f);
                SpawnGroundSpike(player.Bottom + new Vector2(112f, 0f), 24, 1.1f);
                SpawnGroundSpike(player.Bottom + new Vector2(168f, 0f), 24, 1.05f);
            }
            // The spike projectile owns its telegraph, eruption and long hold. Hand control back to
            // melee as soon as the field is planted instead of watching the entire hazard resolve.
            if (AttackTimer >= cast + 8)
            {
                QueueMeleePressure(player);
                EndAttack(56);
            }
        }

        ///<summary>Four telegraphed volleys in phase one and five in phase two, each planting a tight
        ///2-spike pair (current feet + velocity-predicted lead) under EVERY player so steady sideways
        ///walking walks into the lead spike instead of freely avoiding every eruption.</summary>
        void RunGravelordDance(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int volleys = PhaseTwo ? 5 : 4;
            int danceTelegraph = PhaseTwo ? 26 : 30;
            int longGap = PhaseTwo ? 12 : 16;
            int shortGap = PhaseTwo ? 8 : 10;

            globalNPC.AttackCommitted = true;
            NPC.velocity.X *= 0.85f;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(150, 140, 175));
            }

            // Volley n fires at the accumulated start of its own (telegraph + gap) cycle. Computed
            // rather than stored so it needs no extra synced state.
            int cycleStart = 0;
            int lastVolleyStart = 0;
            for (int volley = 0; volley < volleys; volley++)
            {
                lastVolleyStart = cycleStart;
                if (AttackTimer == cycleStart + 1)
                {
                    float spikeScale = PhaseTwo ? 1.25f : 1.15f;
                    for (int i = 0; i < Main.maxPlayers; i++)
                    {
                        Player target = Main.player[i];
                        if (target.active && !target.dead && NPC.Distance(target.Center) < 1600f)
                        {
                            SpawnGroundSpike(target.Bottom, danceTelegraph, spikeScale);

                            // Second lead spike catches players casually holding A/D through the telegraph.
                            float leadX = target.velocity.X * 16f;
                            if (Math.Abs(leadX) < 48f)
                            {
                                float leadDir = 1f;
                                if (target.velocity.X != 0f)
                                {
                                    leadDir = Math.Sign(target.velocity.X);
                                }
                                else if (target.Center.X >= NPC.Center.X)
                                {
                                    leadDir = -1f;
                                }
                                leadX = leadDir * 56f;
                            }
                            else
                            {
                                leadX = MathHelper.Clamp(leadX, -140f, 140f);
                            }

                            SpawnGroundSpike(target.Bottom + new Vector2(leadX, 0f), danceTelegraph + 4, spikeScale * 0.95f);
                        }
                    }
                    GraveDust(NPC.Bottom);
                }
                cycleStart += danceTelegraph + (volley < volleys - 2 ? longGap : shortGap);
            }

            // Each spawned spike owns its telegraph, eruption, hold and withdrawal. The boss only
            // owns the casting cadence, then starts melee before the final marked ground erupts.
            if (AttackTimer >= lastVolleyStart + 9)
            {
                QueueMeleePressure(player);
                EndAttack(72);
            }
        }

        // Also runs the phase-two transition (State == PhaseTransition): same channel and nova, but it
        // roars, can't be staggered, flips PhaseTwo the tick the first nova fires (so the red aura and the
        // red second pulse arrive with it), raises the pyres, and opens phase two with a queued attack.
        void RunDeathNova(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            bool transition = State == AttackState.PhaseTransition;
            int secondPulseTick = LongChannelTicks + DeathNovaSecondPulseDelay;
            int secondCueTick = secondPulseTick - 14;
            int endTick = LongChannelTicks + (PhaseTwo ? DeathNovaSecondPulseDelay + 36 : 42);

            if (transition)
            {
                globalNPC.AttackCommitted = AttackTimer <= secondPulseTick;
            }
            else if (AttackTimer <= LongChannelStaggerTicks)
            {
                globalNPC.AttackTelegraphing = true;
            }
            else if (AttackTimer <= (PhaseTwo ? secondPulseTick : LongChannelTicks))
            {
                globalNPC.AttackCommitted = true;
            }

            NPC.velocity.X *= 0.75f;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(120, 90, 160));
                if (transition && !Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Roar with { Volume = 0.7f, Pitch = -0.45f }, NPC.Center);
                    UsefulFunctions.ScreenShake(NPC.Center, 6f, 18);
                }
            }
            if (AttackTimer == LongChannelStaggerTicks + 1)
            {
                TelegraphCue(Color.Purple);
            }

            if (AttackTimer <= LongChannelTicks && !Main.dedServ)
            {
                // Ramping inward suction (2 -> 6 body motes/t + core glints + billowing dark smoke)
                // so the 600px nova charge reads dramatically instead of 1 faint mote/tick.
                float progress = AttackTimer / (float)LongChannelTicks;
                float radius = MathHelper.Lerp(240f, 34f, progress);
                int suctionCount = 2 + (int)(progress * 4f);

                for (int i = 0; i < suctionCount; i++)
                {
                    Vector2 pos = NPC.Center + Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2() * radius;
                    int dustType = i % 2 == 0 ? DustID.Shadowflame : DustID.ShadowbeamStaff;
                    Dust dust = Dust.NewDustPerfect(pos, dustType, UsefulFunctions.Aim(pos, NPC.Center, 3.2f + progress * 3.5f),
                        Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.9f, 1.45f));
                    dust.noGravity = true;
                }

                for (int i = 0; i < 2; i++)
                {
                    Vector2 sparkPos = NPC.Center + Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2() * (radius * 0.75f);
                    Dust spark = Dust.NewDustPerfect(sparkPos, DustID.AncientLight,
                        UsefulFunctions.Aim(sparkPos, NPC.Center, 5.2f + progress * 4f), Main.rand.Next(0, 26),
                        new Color(220, 185, 250), Main.rand.NextFloat(0.55f, 0.88f));
                    spark.noGravity = true;
                }

                if (AttackTimer % 2 == 0)
                {
                    Vector2 smokePos = NPC.Center + Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2() * (radius * 0.9f);
                    Dust smoke = Dust.NewDustPerfect(smokePos, DustID.Smoke, UsefulFunctions.Aim(smokePos, NPC.Center, 1.4f),
                        155, new Color(36, 16, 48), Main.rand.NextFloat(0.55f, 0.8f));
                    smoke.noGravity = true;
                    smoke.noLight = true;
                    smoke.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                }
            }

            if (AttackTimer == LongChannelTicks)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<NitoDeathNova>(), DeathDamage, 5f, Main.myPlayer, DeathNovaRadius);
                }
                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(NPC.Center, 8f, 18);
                }

                // Transition: phase two begins with the nova. Every machine flips it here from the synced
                // timeline, so the aura turns red the same tick everywhere; the pyres are server spawns.
                if (transition)
                {
                    PhaseTwo = true;
                    NPC.netUpdate = true;
                    if (!Main.dedServ)
                    {
                        NitoVFX.PyreBurst(NPC.Bottom, 54, 5.2f, 1.3f, 170f, 28f);
                    }
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        SpawnPhaseTwoPyre(NPC.Bottom + new Vector2(-180f, 0f), DeathDamage / 2);
                        SpawnPhaseTwoPyre(NPC.Bottom + new Vector2(-90f, 0f), DeathDamage / 2);
                        SpawnPhaseTwoPyre(NPC.Bottom + new Vector2(90f, 0f), DeathDamage / 2);
                        SpawnPhaseTwoPyre(NPC.Bottom + new Vector2(180f, 0f), DeathDamage / 2);
                    }
                }
            }

            // Phase 2 second shockwave ring 42 ticks later (cleanly rollable past 30t roll cd and 40t post-hit i-frames).
            if (PhaseTwo)
            {
                if (AttackTimer == secondCueTick)
                {
                    TelegraphCue(new Color(205, 54, 62));
                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.85f, Pitch = -0.4f }, NPC.Center);
                    }
                }

                if (AttackTimer > LongChannelTicks + 8 && AttackTimer < secondPulseTick && !Main.dedServ)
                {
                    float secondProgress = (AttackTimer - (LongChannelTicks + 8)) / (float)(DeathNovaSecondPulseDelay - 8);
                    float radius = MathHelper.Lerp(180f, 30f, secondProgress);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 pos = NPC.Center + Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2() * radius;
                        int dustType = i % 2 == 0 ? DustID.RedTorch : DustID.Shadowflame;
                        Dust dust = Dust.NewDustPerfect(pos, dustType, UsefulFunctions.Aim(pos, NPC.Center, 4.5f),
                            Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.95f, 1.4f));
                        dust.noGravity = true;
                    }
                }

                if (AttackTimer == secondPulseTick)
                {
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                            ModContent.ProjectileType<NitoDeathNova>(), DeathDamage, 5f, Main.myPlayer, DeathNovaRadius);
                    }
                    if (!Main.dedServ)
                    {
                        UsefulFunctions.ScreenShake(NPC.Center, 9f, 20);
                        NitoVFX.PyreBurst(NPC.Center, 36, 6.2f, 1.2f, 48f, 48f);
                    }
                }
            }

            if (AttackTimer >= endTick)
            {
                if (transition)
                {
                    // Open phase two: Quietus up close and level, Bone Pillar Cage at mid range, else Judgment.
                    float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
                    float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
                    AttackState opener = AttackState.GravelordJudgment;
                    if (horizontal <= 410f && vertical < 135f)
                    {
                        opener = AttackState.QuietusCombo;
                    }
                    else if (horizontal >= 120f && horizontal <= 650f)
                    {
                        opener = AttackState.BonePillarCage;
                    }
                    QueueFollowUp(opener, player);
                    EndAttack(75);
                    return;
                }
                EndAttack(90);
            }
        }

        void RunMiasmaBreath(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(30);
            const int BreathTicks = 64;
            int emissionInterval = PhaseTwo ? 3 : 4;
            globalNPC.AttackCommitted = AttackTimer <= cast + BreathTicks;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(105, 140, 95));
            }
            if (AttackTimer < cast - 8)
            {
                FacePlayer(player);
                NPC.velocity.X *= 0.82f;
            }
            if (AttackTimer == cast - 8)
            {
                Vector2 mouth = NPC.Center + new Vector2(lockedDir * 38f, -105f);
                Vector2 predictedTarget = player.Center + player.velocity * 18f;
                MiasmaAimDirection = (predictedTarget - mouth).SafeNormalize(new Vector2(lockedDir, 0f));
                lockedDir = MiasmaAimDirection.X >= 0f ? 1 : -1;
                NPC.direction = lockedDir;
                NPC.spriteDirection = lockedDir;
                NPC.netUpdate = true;
            }
            if (AttackTimer >= cast - 8 && AttackTimer < cast)
            {
                NPC.velocity.X *= 0.78f;
                if (!Main.dedServ)
                {
                    Vector2 mouth = NPC.Center + new Vector2(lockedDir * 38f, -105f);
                    Vector2 sideways = new Vector2(-MiasmaAimDirection.Y, MiasmaAimDirection.X);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 pos = mouth + MiasmaAimDirection * Main.rand.NextFloat(16f, 64f)
                            + sideways * Main.rand.NextFloat(-16f, 16f);
                        Color breathColor = MiasmaPlayer.MiasmaColor;
                        if (i % 2 == 0)
                        {
                            breathColor = MiasmaPlayer.MiasmaPinkColor;
                        }
                        Dust dust = Dust.NewDustPerfect(pos, DustID.RainbowMk2,
                            MiasmaAimDirection * Main.rand.NextFloat(1.6f, 3.8f) + sideways * Main.rand.NextFloat(-0.6f, 0.6f),
                            Main.rand.Next(35, 60), breathColor, Main.rand.NextFloat(0.9f, 1.35f));
                        dust.noGravity = true;
                    }
                }
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer >= cast
                && AttackTimer <= cast + BreathTicks && (AttackTimer - cast) % emissionInterval == 0)
            {
                // Deterministic high-to-low angular sweep across the locked aim axis so a single early jump
                // cannot ignore all 64 ticks of the breath; players must cross behind Nito or time a dodge.
                float sweepProgress = (AttackTimer - cast) / (float)BreathTicks;
                float sweepOffset = MathHelper.Lerp(-0.24f, 0.16f, sweepProgress) * lockedDir;
                Vector2 sweepDirection = MiasmaAimDirection.RotatedBy(sweepOffset);
                Vector2 pos = NPC.Center + new Vector2(lockedDir * 38f, -105f);
                Vector2 perpendicular = new Vector2(-sweepDirection.Y, sweepDirection.X);

                for (int lane = -1; lane <= 1; lane += 2)
                {
                    float coneOffset = lane * Main.rand.NextFloat(0.055f, 0.16f) + Main.rand.NextFloat(-0.025f, 0.025f);
                    Vector2 velocity = sweepDirection.RotatedBy(coneOffset) * Main.rand.NextFloat(7.5f, 10.5f);
                    Vector2 spawn = pos + perpendicular * lane * Main.rand.NextFloat(4f, 12f);
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, velocity,
                        ModContent.ProjectileType<NitoMiasmaCloud>(), DeathDamage / 2, 0.2f, Main.myPlayer);
                }
            }
            // The cloud front remains active after emission stops, so begin the melee windup while
            // it is still crossing the arena instead of adding a separate post-breath idle beat.
            if (AttackTimer >= cast + BreathTicks + 8)
            {
                QueueMeleePressure(player);
                EndAttack(54);
            }
        }

        // Keep the floor-anchored boundary active through attacks and staggers. Server-owned buildup
        // bypasses Player.Hurt, so standing in the fog grants neither knockback nor free hit immunity.
        void UpdateMiasmaHem()
        {
            MiasmaHemAge = Math.Min(MiasmaHemAge + 1, MiasmaHemFadeInTicks);

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            int crippledType = ModContent.BuffType<Buffs.Debuffs.Crippled>();

            bool reportTick = Main.GameUpdateCount % MiasmaHemBuildupReportIntervalTicks == 0;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player target = Main.player[i];
                if (!target.active || target.dead)
                {
                    MiasmaHemPendingBuildup[i] = 0;
                    continue;
                }

                if (MiasmaHemOverlaps(target.Center, MiasmaHemLeftCenter) || MiasmaHemOverlaps(target.Center, MiasmaHemRightCenter))
                {
                    // Buildup accrues every tick inside (reported in batches below). Darkness is vision-only,
                    // Crippled is movement-only; both refresh every tick in the fog and neither knocks back.
                    MiasmaHemPendingBuildup[i] += MiasmaHemBuildupPerTick;
                    target.AddBuff(BuffID.Darkness, 3 * 60);
                    target.AddBuff(crippledType, 3 * 60);
                }

                // Flush on the shared interval even after the player has stepped out, so brief grazes still count.
                if (reportTick && MiasmaHemPendingBuildup[i] > 0)
                {
                    Buffs.Debuffs.MiasmaBuildup.Apply(target, MiasmaHemPendingBuildup[i], MiasmaProcTicks);
                    MiasmaHemPendingBuildup[i] = 0;
                }
            }
        }

        static bool MiasmaHemOverlaps(Vector2 playerCenter, Vector2 cloudCenter) =>
            Math.Abs(playerCenter.X - cloudCenter.X) < MiasmaHemWidthPixels * 0.5f
            && Math.Abs(playerCenter.Y - cloudCenter.Y) < MiasmaHemHeightPixels * 0.5f;

        ///<summary>Draws one Miasma Hem cloud as MiasmaHemPuffCount overlapping copies of the same
        ///shader NitoMiasmaCloud/NitoVFX.DrawMiasma uses, all in this one call. Each puff's grid slot,
        ///jitter, drift and fade phase are derived purely from its own index via a cheap sine hash — no
        ///per-puff state to store. indexOffset keeps the left and right clouds' hashes from lining up.</summary>
        static void DrawMiasmaHemCloud(Vector2 cloudCenter, float envelope, int indexOffset)
        {
            float time = Main.GlobalTimeWrappedHourly;

            for (int i = 0; i < MiasmaHemPuffCount; i++)
            {
                int puffIndex = i + indexOffset;
                int column = i % MiasmaHemGridColumns;
                int row = i / MiasmaHemGridColumns;
                float hash = HashToUnit(puffIndex);

                // A loose grid spanning the cloud, each puff nudged off-grid so it doesn't read as a
                // rigid lattice, with enough overscan (0.42/0.4 not 0.5) that edge puffs still overlap
                // their neighbours instead of clipping the cloud's own boundary.
                float baseX = MathHelper.Lerp(-MiasmaHemWidthPixels * 0.42f, MiasmaHemWidthPixels * 0.42f,
                    column / (float)(MiasmaHemGridColumns - 1)) + (hash - 0.5f) * 22f;
                float baseY = MathHelper.Lerp(-MiasmaHemHeightPixels * 0.4f, MiasmaHemHeightPixels * 0.4f,
                    row / (float)(MiasmaHemGridRows - 1)) + (HashToUnit(puffIndex + 97) - 0.5f) * 14f;

                // Three low puffs close the walking-height gap. Their existing +/-8px bob keeps
                // their centers 16–32px (one to two tiles) above the sampled floor at every phase.
                if (i >= MiasmaHemPuffCount - 3)
                {
                    int lowPuff = i - (MiasmaHemPuffCount - 3);
                    baseX = (lowPuff - 1) * 48f;
                    baseY = MiasmaHemHeightPixels * 0.5f - 24f;
                }

                // Drift: each puff wanders left/right over roughly 1.5-4 tiles on its own period, so the
                // cloud never pulses as one rigid block. Vertical bob is smaller — a hem, not a storm.
                float driftPeriod = 4.5f + hash * 3f;       // 4.5-7.5s per puff
                float driftAmplitude = 24f + hash * 40f;    // 1.5-4 tiles
                float drift = (float)Math.Sin(time / driftPeriod * MathHelper.TwoPi + puffIndex) * driftAmplitude;
                float bob = (float)Math.Sin(time / (driftPeriod * 0.6f) + puffIndex * 1.7f) * 8f;

                // Each puff fades in and out on its own cycle instead of all breathing in unison.
                float fadePeriod = 2.2f + hash * 2.2f;
                float puffFade = 0.35f + 0.55f * (0.5f + 0.5f * (float)Math.Sin(time / fadePeriod * MathHelper.TwoPi + puffIndex * 2.3f));

                float shaderProgress = (time * 0.12f + hash) % 1f;
                float puffScale = 0.55f + hash * 0.25f;
                Vector2 puffCenter = cloudCenter + new Vector2(baseX + drift, baseY + bob);
                float puffRotation = (float)Math.Sin(time * 0.3f + puffIndex) * 0.15f;

                // 100x92 base size — twice the original 50x46 puffs.
                NitoVFX.DrawMiasma(puffCenter, new Vector2(100f, 92f) * puffScale, puffRotation,
                    shaderProgress, puffFade * envelope, puffIndex * 0.41f, miasmaPalette: true);
            }
        }

        // Cheap deterministic 0..1 hash (GLSL-style sine hash) so every puff gets its own stable
        // period/amplitude/scale from nothing but its index — no arrays to allocate or sync.
        internal static float HashToUnit(int index)
        {
            float value = (float)(Math.Sin(index * 12.9898) * 43758.5453);
            return value - (float)Math.Floor(value);
        }

        void RunBonePillarCage(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(34);
            globalNPC.AttackCommitted = AttackTimer <= cast + 20;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(190, 190, 210));
            }
            if (AttackTimer < cast)
            {
                GraveDust(player.Bottom);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer == cast)
            {
                for (int i = -3; i <= 3; i++)
                {
                    if (i != 0)
                    {
                        SpawnGroundSpike(player.Bottom + new Vector2(i * 46f, 0f), 16 + Math.Abs(i) * 3, 1.35f);
                    }
                }
            }
            if (AttackTimer >= cast + 8)
            {
                // Prefer the phase-two signature sword string when its geometry is valid; otherwise
                // choose the normal proximity-aware melee answer. Either starts while the cage rises.
                if (IsQueuedAttackEligible(AttackState.QuietusCombo, player))
                {
                    QueueFollowUp(AttackState.QuietusCombo, player);
                }
                else
                {
                    QueueMeleePressure(player);
                }
                EndAttack(62);
            }
        }

        void RunGraveHands(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(22);
            globalNPC.AttackCommitted = AttackTimer <= cast + 16;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(125, 125, 145));
            }
            if (AttackTimer < cast)
            {
                GraveDust(player.Bottom);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer == cast)
            {
                SpawnGraveHandPair(player, 28f);
            }
            // The hands own their emergence, held beat, inward sweep and possible retreating novas.
            // Nito is therefore free to threaten a sword attack behind their telegraph.
            if (AttackTimer >= cast + 10)
            {
                QueueMeleePressure(player);
                EndAttack(54);
            }
        }

        void RunQuietusCombo(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            globalNPC.AttackCommitted = AttackTimer <= 96;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(120, 95, 160));
                ArmSlashWindup(2, 1, 28);
            }
            if (AttackTimer <= 21)
            {
                AdvanceTowardPlayer(player, 2.6f, 0.18f, updateFacing: true);
                SwordTelegraphDust(2);
            }
            else if (AttackTimer < 28)
            {
                NPC.velocity.X *= 0.82f;
            }
            if (AttackTimer == 28)
            {
                NPC.velocity.X = lockedDir * 7.8f;
                SpawnSlash(2, SlashDamage);
            }
            if (AttackTimer == 36)
            {
                FacePlayer(player);
                ArmSlashWindup(1, 36, 60);
                NPC.netUpdate = true;
            }
            if (AttackTimer >= 36 && AttackTimer <= 51)
            {
                AdvanceTowardPlayer(player, 2.35f, 0.17f, updateFacing: true);
                SwordTelegraphDust(1);
            }
            else if (AttackTimer > 51 && AttackTimer < 60)
            {
                NPC.velocity.X *= 0.88f;
            }
            if (AttackTimer == 60)
            {
                NPC.velocity.X = lockedDir * 3.2f * SwipePushScale;
                SpawnSlash(1, HeavySlashDamage);
            }
            if (AttackTimer > 60)
            {
                NPC.velocity.X *= 0.91f;
            }

            // Body explosion: a 90-tick charge after the overhead lands. The charge is not committed,
            // so a stagger during it cancels the blast. A shrinking dust ring collapses from the 840px
            // boundary ring to his centre so the player can read both the timing and the doubled reach.
            const int NovaChargeStart = 60;
            const int NovaChargeTicks = 90;
            const float QuietusNovaRadius = 840f; // doubled from 420: the ring now takes ~80 ticks to expand at 10.5 px/tick
            int novaTick = NovaChargeStart + NovaChargeTicks;
            if (AttackTimer == NovaChargeStart + 1)
            {
                TelegraphCue(new Color(205, 54, 62));
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.8f, Pitch = -0.5f }, NPC.Center);
            }
            if (AttackTimer > NovaChargeStart && AttackTimer < novaTick)
            {
                NovaChargeDust(AttackTimer - NovaChargeStart, NovaChargeTicks, QuietusNovaRadius);
            }
            if (AttackTimer == novaTick)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<NitoDeathNova>(), DeathDamage, 5f, Main.myPlayer, QuietusNovaRadius, -1f); // ai[1] = -1: accelerating ring
                }
                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(NPC.Center, 7f, 16);
                }
            }
            if (AttackTimer >= novaTick + 48)
            {
                EndAttack(72);
            }
        }

        ///<summary>A procession of blades that rolls ACROSS the player at ~4.5-5.5 px/t (faster than
        ///casual walking, forcing a jump over, roll through, or full sprint). Anchored once at cast
        ///two spacings back on Nito's side so the wave steps into and past where they stood.</summary>
        void RunCemeteryMarch(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int marchSwords = PhaseTwo ? 9 : 7;
            const float MarchSpacing = 72f;   // 4.5 tiles between blades
            int marchInterval = PhaseTwo ? 13 : 16; // 72/16 = 4.5 px/t P1, 72/13 = 5.5 px/t P2
            const int LeadSwords = 2;         // how many land short of the player before the line reaches them
            int cast = Telegraph(24);
            globalNPC.AttackCommitted = AttackTimer <= cast;

            if (AttackTimer == 1)
            {
                TelegraphCue(Color.Gray);
            }
            if (AttackTimer < cast)
            {
                FacePlayer(player);
                NPC.velocity.X *= 0.85f;
                GraveDust(player.Bottom);
            }
            else if (AttackTimer == cast)
            {
                // Lock the whole procession's geometry once, at cast: marching toward wherever the
                // player was standing. Every spike is planted immediately with its own staggered
                // eruption delay, so the march continues while Nito is already winding up melee.
                MarchOriginX = player.Bottom.X - lockedDir * MarchSpacing * LeadSwords;
                MarchGroundY = player.Bottom.Y;
                for (int step = 0; step < marchSwords; step++)
                {
                    SpawnGroundSpike(new Vector2(MarchOriginX + lockedDir * MarchSpacing * step, MarchGroundY),
                        14 + step * marchInterval, 1.15f);
                }
                NPC.netUpdate = true;
            }
            if (AttackTimer >= cast + 8)
            {
                QueueMeleePressure(player);
                EndAttack(64);
            }
        }

        void RunHollowCommand(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(28);
            globalNPC.AttackCommitted = AttackTimer <= cast + 24;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(150, 150, 170));
            }
            if (AttackTimer < cast)
            {
                NPC.velocity.X *= 0.8f;
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer == cast)
            {
                int shardCount = PhaseTwo ? 12 : 10;
                float baseAngle = (player.Center - NPC.Center).ToRotation();
                for (int i = 0; i < shardCount; i++)
                {
                    float angle = baseAngle + MathHelper.TwoPi * i / shardCount;
                    Vector2 velocity = angle.ToRotationVector2() * 8.2f;
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center + velocity.SafeNormalize(Vector2.UnitY) * 80f,
                        velocity, ModContent.ProjectileType<NitoBoneShard>(), BoneDamage, 1f, Main.myPlayer);
                }
                SpawnGraveHandPair(player, 32f);
            }
            if (AttackTimer >= cast + 24)
            {
                QueueMeleePressure(player);
                EndAttack(66);
            }
        }

        void RunGravelordJudgment(tsorcRevampGlobalNPC globalNPC, Player player)
        {
            int cast = Telegraph(32);
            const int RainTicks = 60;
            const int LeapOffset = 46;
            const int CleaveOffset = 86; // 40t into the leap: peaks during descent straight into landing
            int leapTick = cast + LeapOffset;
            int cleaveTick = cast + CleaveOffset;

            globalNPC.AttackTelegraphing = AttackTimer < cast;
            globalNPC.AttackCommitted = AttackTimer >= cast && AttackTimer <= cleaveTick + 18;
            if (AttackTimer == 1)
            {
                TelegraphCue(new Color(205, 54, 62));
            }
            if (AttackTimer < cast)
            {
                AdvanceTowardPlayer(player, 1.65f, 0.11f, updateFacing: true);
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        int skyType = i % 2 == 0 ? DustID.RedTorch : DustID.BoneTorch;
                        Vector2 skyPos = player.Center + new Vector2(Main.rand.NextFloat(-220f, 220f), Main.rand.NextFloat(-350f, -240f));
                        Dust forecast = Dust.NewDustPerfect(skyPos, skyType,
                            new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), Main.rand.NextFloat(1.2f, 2.6f)),
                            Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.95f, 1.35f));
                        forecast.noGravity = true;
                    }
                }
            }
            else if (AttackTimer < leapTick)
            {
                AdvanceTowardPlayer(player, 1.85f, 0.12f, updateFacing: true);
            }

            if (Main.netMode != NetmodeID.MultiplayerClient && AttackTimer >= cast && AttackTimer <= cast + RainTicks && (AttackTimer - cast) % 5 == 0)
            {
                float predictedCenterX = player.Center.X + player.velocity.X * 16f;
                Vector2 pos = new Vector2(predictedCenterX + Main.rand.NextFloat(-220f, 220f), player.Center.Y - 360f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), 11.5f),
                    ModContent.ProjectileType<NitoCeilingSpike>(), BoneDamage, 1f, Main.myPlayer, 12f, ArenaFloorY);
            }

            if (AttackTimer == leapTick)
            {
                // Ballistic leaping cleave out of the rain so the P2 signature closes the arena instead
                // of slowly walking into a stationary slash.
                float upSpeed = 8.8f;
                float airtime = 2f * upSpeed / Math.Max(NPC.gravity, 0.1f);
                float targetX = player.Center.X + player.velocity.X * 18f;
                lockedDir = targetX >= NPC.Center.X ? 1 : -1;
                NPC.direction = lockedDir;
                NPC.spriteDirection = lockedDir;
                float forwardSpeed = MathHelper.Clamp(Math.Abs(targetX - NPC.Center.X) / airtime, 5.0f, 11.0f);
                NPC.velocity = new Vector2(lockedDir * forwardSpeed, -upSpeed);
                ArmSlashWindup(1, leapTick, cleaveTick);
                NPC.netUpdate = true;
            }

            bool earlyPlatformTouchdown = AttackTimer >= leapTick + 14 && NPC.collideY && SlashActiveKind < 0
                && Main.netMode != NetmodeID.MultiplayerClient;
            if ((AttackTimer == cleaveTick && SlashActiveKind < 0) || earlyPlatformTouchdown)
            {
                SpawnSlash(1, HeavySlashDamage, StyleHeavy);
            }

            if (SlashActiveKind >= 0 && AttackTimer > SlashActiveStartTick + 18 && NPC.collideY)
            {
                UsefulFunctions.ScreenShake(NPC.Bottom, 6.5f, 14, 6f, 520f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 72f, 0f), 8, 1.25f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 132f, 0f), 13, 1.15f);
                SpawnGroundSpike(NPC.Bottom + new Vector2(lockedDir * 192f, 0f), 18, 1.0f);
                EndAttack(74);
            }

            if (AttackTimer >= cast + 150)
            {
                EndAttack(74);
            }
        }

        void RunComboRecovery()
        {
            NPC.velocity.X *= 0.75f;
            ComboRecoveryTicks--;
            if (!Main.dedServ && Main.rand.NextBool(3))
            {
                Dust ash = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.Smoke,
                    Main.rand.NextFloat(-0.4f, 0.4f), Main.rand.NextFloat(-1.2f, -0.3f), 155,
                    new Color(52, 44, 58), Main.rand.NextFloat(0.55f, 0.75f));
                ash.noGravity = true;
                ash.noLight = true;
                ash.fadeIn = Main.rand.NextFloat(1.3f, 1.55f);
            }
            if (ComboRecoveryTicks <= 0)
            {
                EndAttack(52);
            }
        }

        int Telegraph(int baseTicks) => HalfTelegraph ? Math.Max(12, baseTicks / 2) : baseTicks;

        void StartAttack(AttackState state, Player player)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int i = 0; i < PicksSinceUsed.Length; i++)
                {
                    PicksSinceUsed[i]++;
                }
                PicksSinceUsed[(int)state] = 0;
            }

            State = state;
            AttackTimer = 0;
            lockedDir = player.Center.X >= NPC.Center.X ? 1 : -1;
            if (Math.Abs(player.Center.X - NPC.Center.X) <= FacingDeadzone && NPC.spriteDirection != 0)
            {
                // Player is standing on his centre line: keep the way he already faces.
                lockedDir = NPC.spriteDirection;
            }
            NPC.direction = lockedDir;
            NPC.spriteDirection = lockedDir;
            // Vertical read, locked once at attack-start (mirrors lockedDir) so the windup pose,
            // telegraph dust, and the eventual SpawnSlash all agree on the same kind.
            lockedKind = state switch
            {
                AttackState.SideSweep => ChooseVerticalKind(0, player),
                AttackState.BackhandSweep => ChooseVerticalKind(3, player),
                AttackState.OverheadCleave => ChooseVerticalKind(NextOverheadIsRising ? 4 : 1, player),
                AttackState.ImpalingThrust => ChooseVerticalKind(2, player),
                _ => 0,
            };
            if (state == AttackState.OverheadCleave)
            {
                NextOverheadIsRising = !NextOverheadIsRising;
            }
            // Fresh state: no windup armed, no slash released yet — the loose sword rests at idle.
            SlashWindupActive = false;
            SlashActiveKind = -1;
            DragRunLeapLaunched = false;
            ThrustDashTicks = 0;
            if (state == AttackState.SwordRain || state == AttackState.SwordLineDance)
            {
                RangedRainCharge = 0;
            }

            // Everything below rolls Main.rand, so it is server-only; clients receive the results in the
            // netUpdate this method sets. (Only ComboRecovery ever reaches here on a client.)
            TimingVariant = VariantStandard;
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                NPC.netUpdate = true;
                return;
            }

            if (state == AttackState.SideSweep || state == AttackState.BackhandSweep
                || state == AttackState.OverheadCleave)
            {
                // Phase 2 leans on the odd rhythms: 25/40/35 Standard/Quick/Delayed vs 45/35/20 in phase 1.
                float variantRoll = Main.rand.NextFloat();
                float quickShare = PhaseTwo ? 0.40f : 0.35f;
                float delayedShare = PhaseTwo ? 0.35f : 0.20f;

                if (variantRoll < quickShare)
                {
                    TimingVariant = VariantQuick;
                }
                else if (variantRoll < quickShare + delayedShare)
                {
                    TimingVariant = VariantDelayed;
                }
            }

            if (state == AttackState.TripleReaperCombo)
            {
                ComboLength = 3;
                ComboEndStep = 2;
                ComboKinds = 0 | (3 << 3) | (1 << 6); // side, backhand, overhead: the original triple
            }
            else if (state == AttackState.ReapersPendulum)
            {
                // Strict alternation of the two poles' side cuts: 0,3,0,3... or 3,0,3,0... Phase 2 runs
                // 4-6 cuts, phase 1 runs 3.
                ComboLength = PhaseTwo ? Main.rand.Next(4, MaxComboSteps + 1) : 3;
                ComboEndStep = ComboLength - 1;
                int firstPendulumKind = Main.rand.NextBool() ? 0 : 3;
                ComboKinds = 0;

                for (int step = 0; step < ComboLength; step++)
                {
                    int pendulumKind = step % 2 == 0 ? firstPendulumKind : 3 - firstPendulumKind;
                    ComboKinds |= pendulumKind << (3 * step);
                }
            }
            else if (state == AttackState.ReaperWeave)
            {
                // A random chain that alternates poles. From the UP-BACK pole the next cut may be a side
                // sweep (0) or an overhead cleave (1); from the DOWN-FORWARD pole it may be a backhand (3)
                // or a rising cut (4). Any of those starts exactly where the last one ended, so the blade
                // never snaps. Always 4 cuts in both phases, so players can learn the count (the finisher is
                // always the heavy).
                ComboLength = 4;
                ComboEndStep = ComboLength - 1;
                bool atUpBackPole = Main.rand.NextBool();
                ComboKinds = 0;

                for (int step = 0; step < ComboLength; step++)
                {
                    bool finisher = step == ComboLength - 1;
                    bool pickHeavierCut = finisher || Main.rand.NextBool(); // overhead / rising vs side / backhand
                    int weaveKind;

                    if (atUpBackPole)
                    {
                        weaveKind = 0;

                        if (pickHeavierCut)
                        {
                            weaveKind = 1;
                        }
                    }
                    else
                    {
                        weaveKind = 3;

                        if (pickHeavierCut)
                        {
                            weaveKind = 4;
                        }
                    }

                    ComboKinds |= weaveKind << (3 * step);
                    atUpBackPole = !atUpBackPole;
                }
            }

            NPC.netUpdate = true;
        }

        void EndAttack(int cooldown)
        {
            if (State != AttackState.ComboRecovery && State != AttackState.PhaseTransition)
            {
                RecordCompletedAttack(State);
            }
            // Snapshot the blade BEFORE the state clears: LeapingCleave and DraggingAdvance both end
            // on the frame their swing's active window closes, so without this the sword would be mid
            // follow-through one tick and at the idle rest the next. Retiring the slash marker as well
            // matters because AttackTimer restarts at 0: a stale kind whose old activeEnd happens to
            // fall inside the NEXT state's timeline would otherwise replay that swing's follow-through
            // partway through an unrelated attack.
            BeginSwordSettle();
            SlashActiveKind = -1;
            State = AttackState.None;
            AttackTimer = 0;
            HalfTelegraph = false;
            SlashWindupActive = false;
            // Phase two increases tempo through recovery, not by cutting heavy greatsword tells.
            // Trimmed base cooldowns keep pressure continuous while preserving punish windows on heavies.
            float phaseRecoveryScale = PhaseTwo ? 0.72f : 1f;
            int variance = PhaseTwo ? 10 : 14;
            AttackCooldown = Math.Max(24, (int)(cooldown * phaseRecoveryScale));

            // Only the server rolls the variance — it is the only machine that picks the next attack, and the
            // result rides this transition's snapshot. A client rolling its own would idle for a different
            // length than the boss it is watching until that packet lands.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                AttackCooldown += Main.rand.Next(variance);
            }

            if (QueuedAttack != AttackState.None)
            {
                // Authored continuations (rain -> thrust, smog -> advance, etc.) keep only a brief beat so
                // lingering hazards actively overlap with the follow-up's heavy telegraph.
                AttackCooldown = Math.Min(AttackCooldown, PhaseTwo ? 4 : 8);
            }
            NPC.damage = 0;
            NPC.netUpdate = true;
        }

        void RecordCompletedAttack(AttackState completedAttack)
        {
            if (completedAttack == AttackState.None || completedAttack == AttackState.ComboRecovery
                || completedAttack == AttackState.PhaseTransition)
            {
                return;
            }
            PreviousAttack = LastAttack;
            LastAttack = completedAttack;
        }

        const float PlatformHeightTolerance = 56f; // 3.5 tiles of foot-height separation

        // Keep the current facing while the player stands within this many pixels of Nito's centre
        // line. Without it a player inside his 118px-wide body flips him every frame.
        const float FacingDeadzone = 36f;

        // Platforms are useful arena footing, so Nito stands on them while his feet are roughly level
        // with the player's. If a jump or a moving target strands him above the fight, he deliberately
        // drops through instead of pacing on the upper platform indefinitely.
        public override bool? CanFallThroughPlatforms()
        {
            if (NPC.target < 0 || NPC.target >= Main.maxPlayers)
            {
                return false;
            }
            Player player = Main.player[NPC.target];
            if (!player.active || player.dead)
            {
                return false;
            }
            return player.Bottom.Y - NPC.Bottom.Y > PlatformHeightTolerance;
        }

        ///<summary>Keeps recovery visually and physically pressuring the target. Shared navigation
        ///still handles walls, gaps and vertical routes first; on a clear, grounded lane this removes
        ///leftover strike momentum away from the player and restores Nito's deliberate slow advance.</summary>
        void MaintainRecoveryPursuit(Player player)
        {
            int towardPlayer = Math.Sign(player.Center.X - NPC.Center.X);
            if (towardPlayer == 0 || Math.Abs(player.Center.X - NPC.Center.X) <= FacingDeadzone)
            {
                towardPlayer = NPC.spriteDirection == 0 ? 1 : NPC.spriteDirection;
            }

            // Recovery never presents Nito's back to his target, even when pathfinding briefly needs
            // a different physical route. FacePlayer also synchronizes a changed facing from server.
            FacePlayer(player);

            float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
            // Compare foot height (not Center.Y, which differs by 66px on flat ground due to Ossric's
            // 174px height) and yield whenever A* is actively steering a route or he is pressing a step.
            bool directGroundLane = NPC.velocity.Y == 0f
                && !NPC.collideX
                && !SmartFighter4AI.HasActiveMovementPlan(NPC)
                && Math.Abs(player.Bottom.Y - NPC.Bottom.Y) <= 24f
                && Collision.CanHitLine(NPC.Center, 1, 1, player.Center, 1, 1);
            if (!directGroundLane)
            {
                return;
            }

            if (horizontal <= 80f)
            {
                NPC.velocity.X *= 0.72f;
                if (Math.Abs(NPC.velocity.X) < 0.08f)
                {
                    NPC.velocity.X = 0f;
                }
                return;
            }

            if (NPC.velocity.X * towardPlayer < 0f)
            {
                // Do not let the release step from the previous swing become a visible retreat.
                NPC.velocity.X = 0f;
            }
            float recoveryWalkSpeed = PhaseTwo ? 1.45f : 1.15f;
            NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, towardPlayer * recoveryWalkSpeed, 0.2f);
            NPC.direction = towardPlayer;
            NPC.spriteDirection = towardPlayer;
        }

        ///<summary>Chooses a real melee answer for the geometry at the end of a ranged cast. The
        ///queued state still performs its complete windup, active frames, follow-through and recovery;
        ///only the ranged state's redundant post-cast waiting is removed.</summary>
        void QueueMeleePressure(Player player)
        {
            float horizontal = Math.Abs(player.Center.X - NPC.Center.X);
            float vertical = Math.Abs(player.Center.Y - NPC.Center.Y);
            AttackState followUp;
            if (vertical > 135f || horizontal > ImpalingThrustMaxRange)
            {
                followUp = AttackState.LeapingCleave;
            }
            else if (horizontal >= ImpalingThrustMinRange && horizontal <= ImpalingThrustMaxRange)
            {
                followUp = AttackState.ImpalingThrust;
            }
            else if (horizontal > 200f)
            {
                followUp = AttackState.DraggingAdvance; // just under the dash's 410px floor: run in, then leap
            }
            else
            {
                followUp = AttackState.ReaperWeave; // already in range: straight into a chained combo
            }
            QueueFollowUp(followUp, player);
        }

        ///<summary>Nito is a heavy, grounded fighter. If FighterAI starts a navigation hop while the
        ///player's FEET are on the same floor and he isn't blocked by a step, kill the upward impulse.
        ///Using foot height (1.5-tile tolerance) lets him jump up stairs/ledges whenever the player
        ///climbs above him or a 2+ tile step blocks his stride.</summary>
        void StayGroundedRelativeTo(Player player)
        {
            // Don't suppress a lava/liquid escape hop — only genuine climbing toward higher ground.
            if (NPC.lavaWet || NPC.wet)
            {
                return;
            }

            bool playerAbove = player.Bottom.Y < NPC.Bottom.Y - 24f;
            if (!playerAbove && !NPC.collideX && NPC.velocity.Y < -1f)
            {
                NPC.velocity.Y = 0f;
            }
        }

        void FacePlayer(Player player)
        {
            float horizontalGap = Math.Abs(player.Center.X - NPC.Center.X);
            if (horizontalGap > FacingDeadzone)
            {
                int oldLockedDirection = lockedDir;
                int oldDirection = NPC.direction;
                int oldSpriteDirection = NPC.spriteDirection;
                lockedDir = player.Center.X > NPC.Center.X ? 1 : -1;
                NPC.direction = lockedDir;
                NPC.spriteDirection = lockedDir;
                if ((oldLockedDirection != lockedDir || oldDirection != NPC.direction
                    || oldSpriteDirection != NPC.spriteDirection)
                    && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.netUpdate = true;
                }
            }
        }

        ///<summary>Grounded, whole-body attack movement for Nito's fixed sprite rig. This is deliberately
        ///faster than his 0.62 idle walk but remains a heavy advance rather than a player-speed chase.
        ///Call with updateFacing only during the readable approach portion; callers stop re-facing at
        ///their decision-lock tick so the final strike cannot rotate through a successful dodge.
        ///Both the speed and the acceleration are multiplied by ApproachScale (1.5x in phase one, 1.9x in
        ///phase two) so his melee actually closes the gap. This is attack movement only: the idle walk
        ///(FighterAI 0.62) is not scaled.</summary>
        void AdvanceTowardPlayer(Player player, float topSpeed, float acceleration, bool updateFacing)
        {
            if (updateFacing)
            {
                FacePlayer(player);
            }
            float approachScale = ApproachScale;
            float scaledTopSpeed = topSpeed * approachScale;
            float scaledAcceleration = Math.Min(1f, acceleration * approachScale);

            float desiredVelocity = lockedDir * scaledTopSpeed;
            NPC.velocity.X = MathHelper.Clamp(
                MathHelper.Lerp(NPC.velocity.X, desiredVelocity, scaledAcceleration), -scaledTopSpeed, scaledTopSpeed);
            FootstepEffects();
        }

        void SpawnSlash(int kind, int damage, int style = StyleLegacy, bool leavesFire = true)
        {
            SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.9f, Pitch = kind == 1 ? -0.25f : 0.05f }, NPC.Center);
            // The loose sword layer now plays the visible swing itself (see PreDraw's active-window);
            // the projectile is just a matching invisible hitbox. Record the release so both agree.
            SlashWindupActive = false;
            SlashActiveKind = kind;
            SlashActiveStartTick = AttackTimer;
            SlashActiveDirection = lockedDir;
            SlashActiveStyle = style;
            int finalDamage = damage;
            if (!Main.dedServ)
            {
                // Crisp 12-mote release snap burst along the blade start angle so every swing pops at release.
                Vector2 bladeDirection = SlashWorldAngle(kind, lockedDir, 0f).ToRotationVector2();
                Vector2 hiltPosition = NPC.Center + new Vector2(lockedDir * SwordPivotX, SwordPivotY + GroundSinkPixels);
                for (int i = 0; i < 12; i++)
                {
                    Vector2 snapPos = hiltPosition + bladeDirection * Main.rand.NextFloat(36f, 185f)
                        + Main.rand.NextVector2Circular(8f, 8f);
                    int snapType = PhaseTwo ? DustID.RedTorch : DustID.BoneTorch;
                    if (i < 4)
                    {
                        snapType = DustID.AncientLight;
                    }
                    int snapAlpha = i < 4 ? Main.rand.Next(0, 22) : Main.rand.Next(30, 52);
                    float snapScale = i < 4 ? Main.rand.NextFloat(0.55f, 0.85f) : Main.rand.NextFloat(0.95f, 1.35f);
                    Dust snap = Dust.NewDustPerfect(snapPos, snapType,
                        bladeDirection.RotatedBy(Main.rand.NextFloat(-0.45f, 0.45f)) * Main.rand.NextFloat(2.4f, 6.2f),
                        snapAlpha, default, snapScale);
                    snap.noGravity = true;
                }
            }
            if (PhaseTwo)
            {
                Vector2 impact = NPC.Bottom + new Vector2(lockedDir * (kind == 2 ? 150f : 105f), -18f);
                NitoVFX.PyreBurst(impact, kind == 1 || kind == 4 ? 18 : 11, 3.8f, 1.05f, 44f, 24f);
                if ((kind == 1 || kind == 4) && leavesFire)
                {
                    SpawnPhaseTwoPyre(NPC.Bottom + new Vector2(lockedDir * 105f, 0f), finalDamage / 2);
                }
            }
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            NPC.netUpdate = true;
            // ai[1] packs the swing kind (0-4) with its timing style (kind + style * 8) so the hitbox
            // can rebuild the exact same eased arc.
            Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                ModContent.ProjectileType<NitoSwordSlash>(), finalDamage, 5f, Main.myPlayer,
                NPC.whoAmI, kind + style * 8, SlashActiveDirection);
        }

        void KillOwnedSwordSlashes()
        {
            int slashType = ModContent.ProjectileType<NitoSwordSlash>();
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile slash = Main.projectile[i];
                if (slash.active && slash.type == slashType && (int)slash.ai[0] == NPC.whoAmI)
                {
                    slash.Kill();
                }
            }
        }

        ///<summary>Arms the loose sword's windup: it lerps from the idle pose toward this kind's
        ///swing-start pose over [windupStartTick, releaseTick]. Call once per slash, at (or just
        ///before) the tick the windup should visibly begin.</summary>
        // Exaggerated re-cock between chained cuts: the blade is pulled RecockOvershootRadians past the next
        // cut's start pose (further back, away from where it just ended), held there, then dropped onto the
        // start pose right at the release, so "another cut is loading" reads from the pose alone.
        const float RecockOvershootRadians = 0.4f;
        const int RecockExtraHoldTicks = 6;
        const float RecockPullFraction = 0.6f;  // share of the hold spent pulling back to the overshoot
        const float RecockDropFraction = 0.25f; // final share spent dropping onto the start pose

        void ArmSlashWindup(int kind, int windupStartTick, int releaseTick, bool chained = false)
        {
            SlashWindupKind = kind;
            SlashWindupStartTick = windupStartTick;
            SlashWindupEndTick = Math.Max(windupStartTick + 1, releaseTick);
            SlashWindupActive = true;
            SlashWindupChained = chained;
        }

        ///<summary>The loose sword's forward-relative pose (phi) and reach for the current tick: the
        ///windup toward a cocked pose, the swing itself, its follow-through and settle, or the idle
        ///rest. PreDraw draws from this and EndAttack snapshots it, so an attack that stops mid-pose
        ///resumes easing from exactly where the blade was rather than jumping.</summary>
        void ResolveSwordPose(out float phi, out float reach)
        {
            int activeEnd = SlashActiveStartTick + SlashActiveLength;
            float endProgress = SlashEndProgress(SlashActiveStyle);
            bool swordState = State != AttackState.None;

            if (swordState && SlashActiveKind >= 0 && AttackTimer >= SlashActiveStartTick && AttackTimer <= activeEnd)
            {
                // The visible swing itself (mirrors the invisible NitoSwordSlash hitbox arc). Both read
                // the same eased progress, so the blade and the hit line stay together through the tail.
                float progress = SlashEasedProgress(SlashActiveStyle, AttackTimer - SlashActiveStartTick);
                phi = SlashPhi(SlashActiveKind, progress);
                reach = SlashReach(SlashActiveKind, progress);
                return;
            }

            if (swordState && SlashActiveKind >= 0 && !SlashWindupActive
                && AttackTimer > activeEnd && AttackTimer <= activeEnd + SlashReturnTicks)
            {
                float endPhi = SlashPhi(SlashActiveKind, endProgress);
                float endReach = SlashReach(SlashActiveKind, endProgress);
                int elapsed = AttackTimer - activeEnd;

                // Beat one: coast. The blade keeps turning the way it was swung and decays to a stop
                // instead of arriving at the end pose and being yanked the other way on the next tick.
                // Its exit speed is measured as the swing's own final tick of travel, so the hand-off
                // is velocity-continuous for every style; an exponential from that speed drifts
                // speed * FollowThroughDecayTicks radians in total. The thrust (kind 2) never rotates,
                // so it coasts nowhere and simply holds the lunge extended for these ticks — which is
                // the overextension its punish window already advertises.
                float lastSwingTickProgress = SlashEasedProgress(SlashActiveStyle, SlashActiveLength - 1);
                float exitSpeed = endPhi - SlashPhi(SlashActiveKind, lastSwingTickProgress);
                float coastTicks = Math.Min(elapsed, SlashFollowThroughTicks);
                float coastedPhi = endPhi + exitSpeed * FollowThroughDecayTicks
                    * (1f - (float)Math.Exp(-coastTicks / FollowThroughDecayTicks));

                phi = coastedPhi;
                reach = endReach;

                // Beat two: settle. Smoothstep has zero slope at both ends, so it picks the blade up
                // from the (near-stopped) coast and sets it down on the idle rest without a corner at
                // either join. The old 1-(1-t)^2 started at ~16% of the travel in its first tick — that
                // front-loaded kick right after a decayed swing tail is what read as the abrupt stop.
                if (elapsed > SlashFollowThroughTicks)
                {
                    float progress = (elapsed - SlashFollowThroughTicks) / (float)SlashSettleTicks;
                    float settle = progress * progress * (3f - 2f * progress);
                    phi = MathHelper.Lerp(coastedPhi, IdlePhi, settle);
                    reach = MathHelper.Lerp(endReach, SwordIdleReach, settle);
                }
                return;
            }

            if (swordState && SlashWindupActive)
            {
                // Wind up toward the swing's start pose. A chained windup starts from the previous
                // swing's end pose (the hold between two cuts) rather than from the idle rest.
                float windupProgress = SlashWindupEndTick > SlashWindupStartTick
                    ? MathHelper.Clamp((AttackTimer - SlashWindupStartTick) / (float)(SlashWindupEndTick - SlashWindupStartTick), 0f, 1f)
                    : 1f;

                // Smoothstep first so the blade leaves the rest pose from a standstill — the bare
                // 1-(1-t)^2.6 covered ~8.5% of the re-cock on its first tick, which on a combo's
                // 190 degree re-cock is a 16 degree jump out of a blade that was sitting still. The
                // 2.6 power then still puts it most of the way into the cocked pose early and lets it
                // creep the last stretch, so the tell keeps its long settle and loses only the kick.
                float smoothed = windupProgress * windupProgress * (3f - 2f * windupProgress);
                float windupEase = 1f - (float)Math.Pow(1f - smoothed, 2.6f);
                float fromPhi = IdlePhi;
                float fromReach = SwordIdleReach;

                if (SlashWindupChained && SlashActiveKind >= 0)
                {
                    fromPhi = SlashPhi(SlashActiveKind, endProgress);
                    fromReach = SlashReach(SlashActiveKind, endProgress);
                }

                float startPhi = SlashPhi(SlashWindupKind, 0f);
                float startReach = SlashReach(SlashWindupKind, 0f);

                if (!SlashWindupChained)
                {
                    phi = MathHelper.Lerp(fromPhi, startPhi, windupEase);
                    reach = MathHelper.Lerp(fromReach, startReach, windupEase);
                    return;
                }

                // Chained re-cock in three beats: pull back past the start pose, hold, drop onto it.
                // The overshoot continues the way the blade is travelling (from the last end pose toward
                // the next start), so it always reads as "further back", never as a reversal.
                float recockDirection = Math.Sign(startPhi - fromPhi);
                float overshootPhi = startPhi + recockDirection * RecockOvershootRadians;
                float dropStart = 1f - RecockDropFraction;

                if (windupProgress < RecockPullFraction)
                {
                    float pull = windupProgress / RecockPullFraction;
                    float pullSmoothed = pull * pull * (3f - 2f * pull);
                    float pullEase = 1f - (float)Math.Pow(1f - pullSmoothed, 2.6f);
                    phi = MathHelper.Lerp(fromPhi, overshootPhi, pullEase);
                    reach = MathHelper.Lerp(fromReach, startReach, pullEase);
                }
                else if (windupProgress < dropStart)
                {
                    phi = overshootPhi;
                    reach = startReach;
                }
                else
                {
                    float drop = (windupProgress - dropStart) / RecockDropFraction;
                    float dropSmoothed = drop * drop * (3f - 2f * drop);
                    phi = MathHelper.Lerp(overshootPhi, startPhi, dropSmoothed);
                    reach = startReach;
                }
                return;
            }

            // Nothing is posing the blade: a non-sword cast (bones/nova/etc.), or the attack is over.
            // Either way, finish any settle BeginSwordSettle snapshotted before resting at idle.
            phi = IdlePhi;
            reach = SwordIdleReach;
            long ticksLeft = SettleEndGameTick - (long)Main.GameUpdateCount;

            if (ticksLeft > 0 && ticksLeft <= SlashSettleTicks)
            {
                float progress = 1f - ticksLeft / (float)SlashSettleTicks;
                float settle = progress * progress * (3f - 2f * progress);
                phi = MathHelper.Lerp(SettleFromPhi, IdlePhi, settle);
                reach = MathHelper.Lerp(SettleFromReach, SwordIdleReach, settle);
            }
        }

        ///<summary>Freezes wherever the blade currently is and gives it SlashSettleTicks to reach the
        ///idle rest. Called before an attack clears its state, so ending one mid-pose (a landing cleave,
        ///a stagger) lowers the sword instead of teleporting it. Cosmetic and derived from
        ///Main.GameUpdateCount, so no machine needs to sync it.</summary>
        void BeginSwordSettle()
        {
            ResolveSwordPose(out SettleFromPhi, out SettleFromReach);
            SettleEndGameTick = (long)Main.GameUpdateCount + SlashSettleTicks;
        }

        // ── Shared swing geometry (used by BOTH the boss draw and the NitoSwordSlash hitbox) ─────
        // A swing is described in FORWARD-RELATIVE angle phi: phi = 0 points the blade straight at the
        // player, negative tilts it up/overhead, +/-pi points it straight back. Each kind is one arc
        // (progress 0->1); overhead (1) and rising (4) are the same shape reversed, likewise side (0)
        // and backhand (3). Arcs are deliberately wide (~150-180 deg) so the sweep reads big.
        public static float SlashPhi(int kind, float progress) => kind switch
        {
            1 => MathHelper.Lerp(-2.0f, 0.7f, progress),   // overhead cleave: cocked up-back -> down-forward
            2 => 0f,                                        // thrust: held forward, reach extends instead
            3 => MathHelper.Lerp(0.6f, -2.4f, progress),    // backhand: forward -> up-back (reverse of side sweep)
            4 => MathHelper.Lerp(0.7f, -2.0f, progress),    // rising cut: down-forward -> up-back (reverse of overhead)
            _ => MathHelper.Lerp(-2.4f, 0.6f, progress),    // side sweep: up-back over the top -> down-forward
        };

        public static float SlashReach(int kind, float progress) => kind == 2 ? 60f + progress * 120f : 82f;

        ///<summary>Total ticks the visible swing (and its hitbox projectile) lasts for a style.</summary>
        public static int SlashStyleTicks(int style) =>
            style == StyleLegacy ? SlashActiveTicks : SlashStyles[style].TotalTicks;

        ///<summary>Ticks from release the blade is still a hitbox (speed >= 30% of peak). Legacy is live throughout.</summary>
        public static float SlashArmedTicks(int style) =>
            style == StyleLegacy ? SlashActiveTicks : SlashStyles[style].LiveTicks;

        ///<summary>Swing progress the blade finishes at: 1 for Legacy, EasedOvershoot for the eased styles.</summary>
        public static float SlashEndProgress(int style) => style == StyleLegacy ? 1f : EasedOvershoot;

        ///<summary>Swing progress (0 to SlashEndProgress) after the given ticks since release. The boss
        ///draw and the NitoSwordSlash hitbox BOTH read this, so the visible blade and the hit line can't
        ///drift apart. Feed the result to SlashPhi / SlashReach / SlashOffset.</summary>
        public static float SlashEasedProgress(int style, float elapsedTicks)
        {
            if (style == StyleLegacy)
            {
                return MathHelper.Clamp(elapsedTicks / SlashActiveTicks, 0f, 1f);
            }

            WeightedSwing curve = SlashStyles[style];
            return SwingEase.ApplyWeighted(0f, EasedOvershoot, elapsedTicks, curve.TotalTicks,
                curve.EaseInTicks, curve.EaseOutTicks, curve.EaseOutDecay);
        }

        ///<summary>World-space angle the blade points at, for a given facing (dir) and swing progress.</summary>
        public static float SlashWorldAngle(int kind, int dir, float progress)
        {
            float phi = SlashPhi(kind, progress);
            return dir >= 0 ? phi : MathHelper.Pi - phi;
        }

        ///<summary>Offset of the blade's CENTER from the wielder's Center for a given facing/progress.</summary>
        public static Vector2 SlashOffset(int kind, int dir, float progress)
        {
            float theta = SlashWorldAngle(kind, dir, progress);
            return new Vector2(dir * SwordPivotX, SwordPivotY) + theta.ToRotationVector2() * SlashReach(kind, progress);
        }

        ///<summary>Reads the player's vertical offset at attack-start and swaps in a better-fitting
        ///slash: a rising cut (kind 4) when the player is well above Nito, the downward/overhead
        ///cleave (kind 1) when they're clearly below — otherwise keeps the attack's own signature
        ///kind, since that already reads fine at roughly the same height ("in front").</summary>
        int ChooseVerticalKind(int defaultKind, Player player)
        {
            float verticalOffset = player.Center.Y - NPC.Center.Y; // negative = player above Nito
            if (verticalOffset < -140f)
            {
                return 4;
            }
            if (verticalOffset > 90f && defaultKind != 1)
            {
                return 1;
            }
            return defaultKind;
        }

        ///<summary>Spawns the flanking grave-hand pair that erupts wide, holds, then CLAPS together on
        ///the spot the player occupied at spawn (see NitoGraveHand). Both hands share a convergence
        ///centre and side role; a pre-clap roll-through can turn that normal single blast into two
        ///outward, 300-pixel retreat detonations.</summary>
        void SpawnGraveHandPair(Player player, float telegraphTicks)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            // Resolve the player's floor before placing either hand; jumping cannot lift the pair
            // into mid-air. A missing flank floor cancels the pair instead of leaving half a clap.
            if (!FindGroundSurface(player.Bottom, out Vector2 playerFloor, 120))
            {
                return;
            }

            const float HandSpread = NitoGraveHand.InitialHandOffset; // shared with the exact 300px retreat target
            if (!FindGroundSurface(playerFloor - new Vector2(HandSpread, 0f), out Vector2 leftFloor)
                || !FindGroundSurface(playerFloor + new Vector2(HandSpread, 0f), out Vector2 rightFloor))
            {
                return;
            }

            float centerX = playerFloor.X;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector2 handFloor = leftFloor;
                if (i > 0)
                {
                    handFloor = rightFloor;
                }

                Vector2 handCenter = handFloor - new Vector2(0f, NitoGraveHand.HandHeight * 0.5f);
                float handFlags = (i > 0 ? 1f : 0f) + (PhaseTwo ? 4f : 0f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), handCenter,
                    Vector2.Zero, ModContent.ProjectileType<NitoGraveHand>(), HeavySlashDamage, 2f, Main.myPlayer,
                    telegraphTicks, centerX, handFlags);
            }
        }

        void SpawnGroundSpike(Vector2 roughBottom, int delay, float heightScale)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            // Reject distant lower floors so a sword cannot spend its whole reach below the player.
            // A solid starting tile is searched upward, allowing for Nito's deliberate terrain sink.
            if (!FindGroundSurface(roughBottom, out Vector2 bottom))
            {
                return;
            }
            // Spawn with the default 54px hitbox bottom on the floor. OnSpawn preserves that bottom
            // when it applies heightScale, rather than burying the taller variants in the terrain.
            Projectile.NewProjectile(NPC.GetSource_FromThis(), bottom - new Vector2(0f, 27f), Vector2.Zero, ModContent.ProjectileType<NitoGraveSpike>(), DeathDamage, 3f, Main.myPlayer, delay, heightScale);
        }

        void SpawnPhaseTwoPyre(Vector2 roughBottom, int damage)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !FindGroundSurface(roughBottom, out Vector2 bottom))
            {
                return;
            }
            Projectile.NewProjectile(NPC.GetSource_FromThis(), bottom, Vector2.Zero,
                ModContent.ProjectileType<NitoPyreFire>(), Math.Max(1, damage), 0f, Main.myPlayer);
        }

        // Start at foot height, climbing out of solid terrain or descending through air to a floor.
        // The normal two-tile drop limit keeps eruptions on the target tier; hands can search below jumps.
        internal static bool FindGroundSurface(Vector2 origin, out Vector2 surface, int maxDropTiles = 2)
        {
            int tileX = Math.Clamp((int)(origin.X / 16f), 5, Main.maxTilesX - 5);
            int startY = Math.Clamp((int)(origin.Y / 16f), 5, Main.maxTilesY - 6);
            Tile startTile = Main.tile[tileX, startY];
            bool startsSolid = startTile.HasTile && !startTile.IsActuated
                && Main.tileSolid[startTile.TileType] && !Main.tileSolidTop[startTile.TileType];
            int searchDirection = 1;
            int searchTiles = maxDropTiles;
            if (startsSolid)
            {
                searchDirection = -1;
                searchTiles = 12;
            }

            for (int step = 0; step <= searchTiles; step++)
            {
                int y = startY + step * searchDirection;
                if (y < 5 || y >= Main.maxTilesY - 5)
                {
                    break;
                }

                Tile tile = Main.tile[tileX, y];
                bool solid = tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType];
                if (!solid)
                {
                    continue;
                }
                Tile above = Main.tile[tileX, y - 1];
                bool openAbove = !above.HasTile || above.IsActuated || !Main.tileSolid[above.TileType] || Main.tileSolidTop[above.TileType];
                if (openAbove)
                {
                    float surfaceY = y * 16f;
                    if (tile.IsHalfBlock)
                    {
                        surfaceY += 8f;
                    }

                    surface = new Vector2(origin.X, surfaceY);
                    return true;
                }
            }
            surface = origin;
            return false;
        }

        void TelegraphCue(Color color)
        {
            SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.75f, Pitch = -0.35f }, NPC.Center);
            // No netMode guard here: SpawnTelegraphFlash spawns a NETWORKED projectile and gates itself to
            // server/singleplayer. The old "!= Server" wrapper meant the server skipped it and the client was
            // refused inside — so every attack's tell was invisible in multiplayer.
            tsorcRevampAIs.SpawnTelegraphFlash(NPC, color, NPC.Center + new Vector2(0f, -85f));
        }

        void SwordTelegraphDust(int kind)
        {
            if (Main.dedServ)
            {
                return;
            }

            float windupProgress = SlashWindupEndTick > SlashWindupStartTick
                ? MathHelper.Clamp((AttackTimer - SlashWindupStartTick)
                    / (float)(SlashWindupEndTick - SlashWindupStartTick), 0f, 1f)
                : 1f;
            int bodyCount = 2 + (int)(windupProgress * 2f); // ramps 2 -> 4 motes/tick across the windup

            if (kind == 2)
            {
                // The thrust tell lives on the actual loose sword, not at the old head-height proxy.
                // Thrust phi is horizontal, so this is the same hilt-to-tip axis PreDraw renders.
                Vector2 bladeDirection = new Vector2(lockedDir, 0f);
                Vector2 hilt = NPC.Center + new Vector2(
                    lockedDir * SwordPivotX, SwordPivotY + GroundSinkPixels);
                float reach = MathHelper.Lerp(SwordIdleReach, SlashReach(kind, 0f), windupProgress);
                float lengthScale = 1f + MathHelper.Clamp((reach - SwordIdleReach) / 100f, -0.15f, 0.45f);
                Vector2 tip = hilt + bladeDirection * 195f * lengthScale;
                Vector2 perpendicular = new Vector2(0f, 1f);

                for (int i = 0; i < bodyCount; i++)
                {
                    Vector2 pos = Vector2.Lerp(hilt, tip, Main.rand.NextFloat(0.12f, 0.96f))
                        + perpendicular * Main.rand.NextFloat(-5f, 5f);
                    int dustType = PhaseTwo ? DustID.RedTorch : DustID.BoneTorch;
                    if (i % 2 == 1)
                    {
                        dustType = DustID.Shadowflame;
                    }
                    Dust dust = Dust.NewDustPerfect(pos, dustType,
                        bladeDirection * Main.rand.NextFloat(0.5f, 1.8f)
                            + perpendicular * Main.rand.NextFloat(-0.55f, 0.55f),
                        Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.85f, 1.2f));
                    dust.noGravity = true;
                }

                Dust tipGlint = Dust.NewDustPerfect(tip + Main.rand.NextVector2Circular(6f, 6f),
                    DustID.AncientLight, bladeDirection * Main.rand.NextFloat(1.0f, 2.4f),
                    Main.rand.Next(0, 26), PhaseTwo ? new Color(255, 175, 185) : new Color(225, 215, 245),
                    Main.rand.NextFloat(0.55f, 0.85f));
                tipGlint.noGravity = true;
                return;
            }

            // Rising slash gathers low near the hip (where the cut starts) rather than at shoulder height.
            Vector2 origin = NPC.Center + (kind == 4 ? new Vector2(lockedDir * 30f, -30f) : new Vector2(lockedDir * 40f, -92f));
            // Swing arc start angle by attack kind: 1 = straight overhead, 4 = wide sweep scaled by facing,
            // everything else = a shallow horizontal slash mirrored to the side we're facing.
            float arc;

            if (kind == 1)
            {
                arc = -MathHelper.PiOver2;
            }
            else if (kind == 4)
            {
                arc = lockedDir * 0.9f;
            }
            else if (lockedDir > 0)
            {
                arc = -0.1f;
            }
            else
            {
                arc = MathHelper.Pi + 0.1f;
            }

            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 pos = origin + (arc + Main.rand.NextFloat(-0.8f, 0.8f)).ToRotationVector2() * Main.rand.NextFloat(50f, 145f);
                int dustType = PhaseTwo ? DustID.RedTorch : DustID.BoneTorch;
                if (i % 2 == 1)
                {
                    dustType = DustID.Shadowflame;
                }
                Dust dust = Dust.NewDustPerfect(pos, dustType, Main.rand.NextVector2Circular(1.4f, 1.4f),
                    Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.9f, 1.28f));
                dust.noGravity = true;
            }

            Vector2 glintPos = origin + (arc + Main.rand.NextFloat(-0.4f, 0.4f)).ToRotationVector2() * Main.rand.NextFloat(95f, 150f);
            Dust glint = Dust.NewDustPerfect(glintPos, DustID.AncientLight, Main.rand.NextVector2Circular(1.8f, 1.8f),
                Main.rand.Next(0, 26), PhaseTwo ? new Color(255, 175, 185) : new Color(225, 215, 245),
                Main.rand.NextFloat(0.55f, 0.85f));
            glint.noGravity = true;
        }

        void DragDust()
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 3; i++)
            {
                int dragType = PhaseTwo && i == 0 ? DustID.RedTorch : DustID.BoneTorch;
                Dust dust = Dust.NewDustPerfect(NPC.Bottom + new Vector2(lockedDir * Main.rand.NextFloat(30f, 120f), -Main.rand.NextFloat(8f, 28f)),
                    dragType, new Vector2(-lockedDir * Main.rand.NextFloat(1.4f, 3.0f), Main.rand.NextFloat(-3.0f, -0.8f)),
                    Main.rand.Next(35, 60), default, Main.rand.NextFloat(0.95f, 1.3f));
                dust.noGravity = true;
            }

            Dust spark = Dust.NewDustPerfect(NPC.Bottom + new Vector2(lockedDir * Main.rand.NextFloat(65f, 120f), -Main.rand.NextFloat(4f, 14f)),
                DustID.AncientLight, new Vector2(-lockedDir * Main.rand.NextFloat(2.5f, 4.8f), Main.rand.NextFloat(-3.8f, -1.4f)),
                Main.rand.Next(0, 25), default, Main.rand.NextFloat(0.55f, 0.85f));
            spark.noGravity = true;

            if (AttackTimer % 2 == 0)
            {
                Dust smoke = Dust.NewDustPerfect(NPC.Bottom + new Vector2(lockedDir * Main.rand.NextFloat(40f, 110f), -10f),
                    DustID.Smoke, new Vector2(-lockedDir * 1.1f, Main.rand.NextFloat(-1.4f, -0.4f)),
                    155, new Color(48, 42, 46), Main.rand.NextFloat(0.55f, 0.78f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.58f);
            }
        }

        void GraveDust(Vector2 center)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 3; i++)
            {
                int graveType = i == 0 ? DustID.RedTorch : DustID.BoneTorch;
                Dust dust = Dust.NewDustPerfect(center + new Vector2(Main.rand.NextFloat(-120f, 120f), -Main.rand.NextFloat(4f, 18f)),
                    graveType, new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), Main.rand.NextFloat(-2.4f, -0.6f)),
                    Main.rand.Next(40, 65), default, Main.rand.NextFloat(0.9f, 1.25f));
                dust.noGravity = true;
            }

            if (AttackTimer % 2 == 0)
            {
                Dust mist = Dust.NewDustPerfect(center + new Vector2(Main.rand.NextFloat(-110f, 110f), -8f),
                    DustID.Smoke, new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), Main.rand.NextFloat(-1.2f, -0.4f)),
                    155, new Color(42, 36, 46), Main.rand.NextFloat(0.55f, 0.78f));
                mist.noGravity = true;
                mist.noLight = true;
                mist.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
            }
        }

        void FootstepEffects()
        {
            if (Math.Abs(NPC.velocity.X) < 0.35f || NPC.velocity.Y != 0f)
            {
                FootstepTimer = 0;
                return;
            }
            FootstepTimer++;
            if (FootstepTimer >= 28)
            {
                FootstepTimer = 0;
                if (Main.dedServ)
                {
                    return;
                }

                SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.45f, Pitch = -0.25f }, NPC.Bottom);
                UsefulFunctions.ScreenShake(NPC.Bottom, 1.3f, 7, 6f, 350f);

                // Tinted dark-earth smoke billows + gravity stone chips give Nito's footsteps real weight.
                for (int i = 0; i < 6; i++)
                {
                    Dust stepSmoke = Dust.NewDustDirect(NPC.Bottom - new Vector2(NPC.width / 2f, 12f), NPC.width, 12,
                        DustID.Smoke, Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-1.4f, -0.4f),
                        150, new Color(48, 42, 46), Main.rand.NextFloat(0.55f, 0.78f));
                    stepSmoke.noGravity = true;
                    stepSmoke.noLight = true;
                    stepSmoke.fadeIn = Main.rand.NextFloat(1.3f, 1.55f);
                }

                for (int i = 0; i < 4; i++)
                {
                    Dust.NewDustDirect(NPC.Bottom - new Vector2(NPC.width / 2f, 8f), NPC.width, 8,
                        DustID.Stone, Main.rand.NextFloat(-2.2f, 2.2f), Main.rand.NextFloat(-3.6f, -1.2f),
                        20, default, Main.rand.NextFloat(0.85f, 1.2f));
                }
            }
        }

        void UpdateAura()
        {
            float pulse = State == AttackState.None ? 0f : (float)Math.Sin(Main.GlobalTimeWrappedHourly * 9f) * 0.08f;
            Lighting.AddLight(NPC.Center, 0.2f + pulse, 0.2f + pulse, 0.28f + pulse);
            if (Main.dedServ)
            {
                return;
            }

            if (Main.rand.NextBool(State == AttackState.None ? 8 : 5))
            {
                // dust-lint: ok — quiet ambient mantle motes around Nito's body
                Dust dust = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(55f, 105f),
                    PhaseTwo ? DustID.Shadowflame : DustID.BoneTorch, new Vector2(0f, Main.rand.NextFloat(-1.4f, -0.3f)),
                    80, default, 0.85f);
                dust.noGravity = true;
            }
            if (PhaseTwo && Main.rand.NextBool(State == AttackState.None ? 2 : 4))
            {
                int direction = NPC.spriteDirection == 0 ? lockedDir : NPC.spriteDirection;
                Vector2 hilt = NPC.Center + new Vector2(direction * SwordPivotX, SwordPivotY + GroundSinkPixels);
                Vector2 position = hilt + Vector2.UnitX * direction * Main.rand.NextFloat(24f, 168f)
                    + Main.rand.NextVector2Circular(5f, 5f);
                // RedTorch alongside Wraith keeps the phase-two sword glow readable even with Blood & Gore off.
                bool wraith = Main.rand.NextBool(3);
                int dustType = wraith ? DustID.Wraith : DustID.RedTorch;
                Dust swordDust = Dust.NewDustPerfect(position, dustType,
                    new Vector2(Main.rand.NextFloat(-0.35f, 0.35f), Main.rand.NextFloat(-2.5f, -0.8f)),
                    wraith ? 110 : 50, wraith ? new Color(24, 4, 20) : default, wraith ? 0.9f : 1.05f);
                swordDust.noGravity = true;
                if (wraith)
                {
                    swordDust.noLight = true;
                }
            }
        }

        public override void FindFrame(int frameHeight)
        {
            bool moving = Math.Abs(NPC.velocity.X) > 0.25f || State != AttackState.None;
            if (!moving)
            {
                NPC.frame.Y = 0;
                NPC.frameCounter = 0;
                return;
            }
            NPC.frameCounter++;
            if (NPC.frameCounter >= 5)
            {
                NPC.frameCounter = 0;
                int frame = NPC.frame.Y / FrameHeight;
                NPC.frame.Y = ((frame + 1) % FrameCount) * FrameHeight;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            float auraOpacity = PhaseTwo ? 0.34f : 0.22f;
            if (State == AttackState.PhaseTransition)
            {
                auraOpacity = 0.72f;
            }
            else if (State == AttackState.DeathNova || State == AttackState.HollowCommand
                || State == AttackState.GravelordJudgment)
            {
                auraOpacity = 0.52f;
            }
            else if (State == AttackState.Dying)
            {
                // The aura goes with the body: full through the charge, gone by the kill.
                float auraDeathFade = MathHelper.Clamp((AttackTimer - DeathChargeTicks) / (float)DeathStreamTicks, 0f, 1f);
                auraOpacity *= 1f - auraDeathFade;
            }
            float auraPulse = State == AttackState.None
                ? 0f
                : 0.5f + 0.5f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 4.5f);
            float soulFlowDirection = State == AttackState.PhaseTransition || State == AttackState.DeathNova ? -1f : 1f;
            NitoVFX.DrawAura(NPC.Center + new Vector2(0f, -30f), new Vector2(250f, 320f),
                auraOpacity, PhaseTwo, auraPulse, soulFlowDirection);

            if (MiasmaHemAge > 0)
            {
                float miasmaHemFadeIn = MiasmaHemAge / (float)MiasmaHemFadeInTicks;
                // indexOffset keeps the left/right clouds' per-puff hashes from lining up identically.
                DrawMiasmaHemCloud(MiasmaHemLeftCenter, miasmaHemFadeIn, 0);
                DrawMiasmaHemCloud(MiasmaHemRightCenter, miasmaHemFadeIn, 1000);
            }

            if ((State == AttackState.SwordRain || State == AttackState.GravelordJudgment)
                && NPC.target >= 0 && NPC.target < Main.maxPlayers && Main.player[NPC.target].active)
            {
                Player target = Main.player[NPC.target];
                bool judgment = State == AttackState.GravelordJudgment;
                float veilProgress = MathHelper.Clamp(AttackTimer / (judgment ? 50f : 42f), 0f, 1f);
                NitoVFX.DrawRainPortal(target.Center + new Vector2(0f, judgment ? -350f : -320f),
                    new Vector2(judgment ? 600f : 480f, judgment ? 112f : 96f), veilProgress,
                    judgment ? 0.24f : 0.18f);
            }

            bool novaCharging = State == AttackState.DeathNova || State == AttackState.PhaseTransition;
            if (novaCharging && AttackTimer > 0 && AttackTimer <= LongChannelTicks)
            {
                float chargeProgress = MathHelper.Clamp(AttackTimer / (float)LongChannelTicks, 0f, 1f);
                float chargeRadius = MathHelper.Lerp(220f, 38f, chargeProgress);
                NitoVFX.DrawDeathRing(NPC.Center, chargeRadius, 10f,
                    MathHelper.Lerp(0.28f, 0.72f, chargeProgress));
            }

            // Body is ALWAYS the no-sword sheet (TextureAssets.Npc[Type] = GravelordNitoAttacking.png,
            // which has no blade painted in). The single loose sword layer below is the ONLY sword —
            // this is what removes the old "two swords" (a baked-in blade + the loose one).
            Texture2D body = TextureAssets.Npc[Type].Value;
            Texture2D sword = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/GravelordNito/GravelordNitoSword").Value;
            Rectangle frame = NPC.frame.Height > 0 ? NPC.frame : new Rectangle(0, 0, BodyWidth, FrameHeight);
            // BOTH sheets are drawn facing LEFT (verified: the skull/ribcage detail's horizontal
            // centroid sits ~30px LEFT of the body's own centroid, and the baked sword extends off the
            // left edge). So facing RIGHT is the flipped case. The old condition flipped on
            // spriteDirection < 0 — the exact opposite — while the sword layer below correctly flipped
            // on >= 0, so body and blade mirrored OPPOSITELY: Nito's body always turned AWAY from the
            // player while his sword pointed at them. That is the "still facing wrong direction" bug.
            int activeEndTick = SlashActiveStartTick + SlashActiveLength;
            bool activeSlashPose = State != AttackState.None && SlashActiveKind >= 0
                && AttackTimer >= SlashActiveStartTick && AttackTimer <= activeEndTick;
            // The active projectile stores the same release direction in ai[2]. Even if a combo has
            // already acquired the player for its next swing, body, loose sword and shader finish the
            // current swipe together instead of mirroring independently.
            int renderDirection = activeSlashPose ? SlashActiveDirection : NPC.spriteDirection;
            bool faceRight = renderDirection >= 0;
            SpriteEffects effects = faceRight ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            // The shared correction places the visible base 16px below the collision feet, matching
            // the requested ground contact while keeping the loose sword and slash geometry attached.
            Vector2 drawBottom = NPC.Bottom + new Vector2(0f, 7f + NPC.gfxOffY + GroundSinkPixels);
            Vector2 swordAnchor = NPC.Center + new Vector2(0f, NPC.gfxOffY + GroundSinkPixels);

            // The loose sword's forward-relative pose (phi) + reach for this frame: windup, swing,
            // follow-through, settle or idle rest. Shared with EndAttack's snapshot (ResolveSwordPose).
            int dir = renderDirection;
            ResolveSwordPose(out float phi, out float reach);

            if (State == AttackState.FollowUpSlash && lockedKind == 2 && SlashWindupActive)
            {
                // The thrust tell keeps the blade leveled at the player, but a restrained tremor makes
                // the stored forward burst visible before the shared black leap flash fires below him.
                phi += (float)Math.Sin(AttackTimer * 2.7f) * 0.025f;
                reach += (float)Math.Sin(AttackTimer * 3.9f) * 3.5f;
            }

            // The blade ROTATES about its hilt (a fixed-ish point near NPC.Center, hidden behind the
            // torso) instead of orbiting its own texture-center around a "shoulder" at radius `reach`
            // — the old translate-by-reach approach is what visibly detached the sword from Nito's
            // hand. `liftFactor` peaks when phi points straight up (a real swordsman's shoulder rises
            // for an overhead swing) and is 0 at both the forward pose and the horizontal idle rest
            // (IdlePhi = 0), so the hand only ever drifts a little — it has to stay concealed behind
            // the body silhouette at every frame, per the reference screenshot markup.
            float theta = dir >= 0 ? phi : MathHelper.Pi - phi;
            float liftFactor = MathHelper.Clamp((float)Math.Sin(-phi), 0f, 1f);
            Vector2 handPivot = swordAnchor + new Vector2(
                dir * (SwordPivotX + liftFactor * HandDriftMax),
                SwordPivotY - liftFactor * HandLiftMax);

            // The sword sprite points LEFT (tip at texX=2, pommel at texX=246), same as the body art,
            // so it flips on exactly the same condition the body now does.
            bool flip = faceRight;
            float swordRotation = flip ? theta : theta - MathHelper.Pi;
            SpriteEffects swordEffects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            // Origin = the handle pixel in the (unflipped) source art, mirrored to the other side of
            // the texture when flipped — SpriteEffects mirrors sampling within the fixed draw quad
            // rather than around the origin, so a single origin.X would keep the pivot correct for
            // only one facing (the same bug fixed below for the body's BodyDrawCenterX).
            float swordOriginX = flip ? sword.Width - SwordHandleTexX : SwordHandleTexX;
            Vector2 swordOrigin = new Vector2(swordOriginX, SwordHandleTexY);
            // Thrust (kind 2) never rotates — SlashPhi holds it at 0 and sells the lunge purely via
            // `reach` ramping 60->180 — so stretch the blade along its own length instead of
            // translating the (hidden) hand forward, which would drag the grip out from behind the
            // torso. Reach-driven rather than kind-gated, so it needs no extra state and naturally
            // settles back to ~1x at idle and during every other (near-constant-reach) swing kind.
            float lengthScale = 1f + MathHelper.Clamp((reach - SwordIdleReach) / 100f, -0.15f, 0.45f);

            // Death fade: from the burst until the kill, he swells, warps and fades out. 0 = whole, 1 = gone.
            // Derived from the synced Dying timer, so every client draws the same fade.
            float deathFadeProgress = 0f;
            if (State == AttackState.Dying)
            {
                deathFadeProgress = MathHelper.Clamp((AttackTimer - DeathChargeTicks) / (float)DeathStreamTicks, 0f, 1f);
            }
            float deathFadeOpacity = (float)Math.Pow(1f - deathFadeProgress, 1.5f);
            drawColor *= deathFadeOpacity;

            // Sword drawn BEFORE the body so it sits BEHIND Nito's silhouette. Phase two adds a
            // restrained crimson cached glow around the same anchored sword sprite; it cannot drift
            // away from the grip or imply a larger damage shape because every copy shares the pose.
            Vector2 swordDrawPosition = handPivot - screenPos;
            Vector2 swordScale = new Vector2(lengthScale, 1f) * NPC.scale;

            // A drawn sprite is tinted by its own pixels, so a dark blade can't be lit up by colour alone.
            // Build a premultiplied-white copy of the sword (same alpha) once; the combo glow and the dash
            // flash both tint it.
            if (swordSilhouette == null || swordSilhouette.IsDisposed)
            {
                Color[] silhouettePixels = new Color[sword.Width * sword.Height];
                sword.GetData(silhouettePixels);

                for (int i = 0; i < silhouettePixels.Length; i++)
                {
                    int alpha = silhouettePixels[i].A;
                    silhouettePixels[i] = new Color(alpha, alpha, alpha, alpha);
                }

                swordSilhouette = new Texture2D(Main.graphics.GraphicsDevice, sword.Width, sword.Height);
                swordSilhouette.SetData(silhouettePixels);
            }

            // Combo-continues tell: a strong glow wraps the blade only while another cut is coming (bone
            // white in phase 1, burning crimson in phase 2), so a finished chain reads as finished. Behind
            // the sword: a wide soft halo, then 8 copies 4px out for a hard rim. Alpha 0 = additive.
            bool chainState = State == AttackState.ReaperWeave || State == AttackState.ReapersPendulum
                || State == AttackState.TripleReaperCombo;
            if (chainState && ComboContinueGlow > 0f)
            {
                Color continueColor = new Color(225, 220, 255, 0);
                if (PhaseTwo)
                {
                    continueColor = new Color(255, 70, 45, 0);
                }
                float continuePulse = 0.85f + 0.15f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 14f);
                float continueStrength = ComboContinueGlow * continuePulse * deathFadeOpacity;

                Vector2 continueHaloScale = new Vector2(swordScale.X * 1.06f, swordScale.Y * 2.1f);
                spriteBatch.Draw(swordSilhouette, swordDrawPosition, null, continueColor * (continueStrength * 0.45f),
                    swordRotation, swordOrigin, continueHaloScale, swordEffects, 0f);
                for (int i = 0; i < 8; i++)
                {
                    Vector2 rimOffset = (MathHelper.PiOver4 * i).ToRotationVector2() * 4f;
                    spriteBatch.Draw(swordSilhouette, swordDrawPosition + rimOffset, null, continueColor * (continueStrength * 0.5f),
                        swordRotation, swordOrigin, swordScale, swordEffects, 0f);
                }
            }
            if (PhaseTwo)
            {
                float glowPulse = 0.4f + 0.08f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 8f);
                Color swordGlow = new Color(190, 20, 34, 0) * (glowPulse * deathFadeOpacity);
                for (int i = 0; i < 4; i++)
                {
                    Vector2 glowOffset = (MathHelper.PiOver2 * i).ToRotationVector2() * 3f;
                    spriteBatch.Draw(sword, swordDrawPosition + glowOffset, null, swordGlow,
                        swordRotation, swordOrigin, swordScale, swordEffects, 0f);
                }
            }
            spriteBatch.Draw(sword, swordDrawPosition, null, drawColor, swordRotation, swordOrigin, swordScale, swordEffects, 0f);

            // Dash tell: the sword flashes pure white for ThrustFlashTicks starting ThrustFlashLeadTicks
            // before the launch. Snaps on over 2 ticks, then fades as (1-t)^2 so it reads as a flash, not
            // a glow. Derived from AttackTimer, so clients draw the same flash with no extra sync.
            bool dashTell = State == AttackState.ImpalingThrust || (State == AttackState.FollowUpSlash && lockedKind == 2);
            int flashTick = AttackTimer - ThrustFlashStartTick;
            if (dashTell && flashTick >= 0 && flashTick < ThrustFlashTicks)
            {
                float flashFade = 1f - flashTick / (float)ThrustFlashTicks;
                float flashRamp = Math.Min(1f, (flashTick + 1) / 2f);
                float flashIntensity = flashRamp * flashFade * flashFade;

                // Alpha 0 = additive under Terraria's premultiplied blend (the phase-2 glow above uses
                // the same trick). Second, wider pass at lower strength is the halo around the blade.
                Color flashColor = new Color(255, 255, 255, 0) * flashIntensity;
                Color haloColor = new Color(255, 255, 255, 0) * (flashIntensity * 0.4f);
                Vector2 haloScale = new Vector2(swordScale.X * 1.04f, swordScale.Y * 1.7f);
                spriteBatch.Draw(swordSilhouette, swordDrawPosition, null, haloColor, swordRotation, swordOrigin, haloScale, swordEffects, 0f);
                spriteBatch.Draw(swordSilhouette, swordDrawPosition, null, flashColor, swordRotation, swordOrigin, swordScale, swordEffects, 0f);
            }

            float bodyOriginX = faceRight ? BodyWidth - BodyDrawCenterX : BodyDrawCenterX;
            if (deathFadeProgress <= 0f)
            {
                spriteBatch.Draw(body, drawBottom - screenPos, frame, drawColor, NPC.rotation, new Vector2(bodyOriginX, FrameHeight), NPC.scale, effects, 0f);
            }
            else
            {
                // Distorted death fade: the body is drawn as 6px horizontal strips, each pushed sideways by a
                // travelling sine wave, all scaled up about his body centre (30px above NPC.Center).
                // A strip's origin is the pivot's position measured from that strip's own top edge
                // (origins may sit outside the source rect), so with no wave the strips line up exactly.
                const int StripHeight = 6;
                float expandScale = NPC.scale * (1f + 0.45f * (float)Math.Sqrt(deathFadeProgress));
                float waveAmplitude = 22f * deathFadeProgress;
                Vector2 pivot = NPC.Center + new Vector2(0f, -30f + NPC.gfxOffY + GroundSinkPixels);
                float pivotHeightAboveBottom = (drawBottom.Y - pivot.Y) / NPC.scale;
                float pivotSourceY = FrameHeight - pivotHeightAboveBottom;
                for (int stripTop = 0; stripTop < FrameHeight; stripTop += StripHeight)
                {
                    Rectangle stripSource = new Rectangle(frame.X, frame.Y + stripTop, frame.Width, StripHeight);
                    float wavePhase = stripTop * 0.07f + AttackTimer * 0.45f;
                    float stripShift = (float)Math.Sin(wavePhase) * waveAmplitude;
                    Vector2 stripOrigin = new Vector2(bodyOriginX, pivotSourceY - stripTop);
                    Vector2 stripPosition = pivot - screenPos + new Vector2(stripShift, 0f);
                    spriteBatch.Draw(body, stripPosition, stripSource, drawColor, NPC.rotation, stripOrigin, expandScale, effects, 0f);
                }
            }

            // Death telegraph: black splash splotches bloom all over his body during the 90-tick charge,
            // then vanish as the body bursts. Hash-seeded per splotch (birth tick, spot, size, spin), so
            // nothing is stored and every client draws the same set.
            if (State == AttackState.Dying && AttackTimer < DeathChargeTicks)
            {
                const int SplotchCount = 28;
                const float SplotchGrowTicks = 26f;
                Texture2D splash = TextureAssets.Gore[ModContent.GoreType<Gores.NitoDeathSmoke>()].Value;
                Vector2 splashOrigin = new Vector2(Gores.NitoDeathSmoke.FrameWidth, Gores.NitoDeathSmoke.FrameHeight) * 0.5f;
                for (int i = 0; i < SplotchCount; i++)
                {
                    int seedIndex = 7700 + i * 13;
                    // Births spread over the first 70 ticks so the body keeps filling in up to the burst.
                    float birthTick = HashToUnit(seedIndex) * 70f;
                    float splotchAge = AttackTimer - birthTick;
                    if (splotchAge <= 0f)
                    {
                        continue;
                    }

                    // Spots across the hitbox-sized body: +-60px wide, from his feet up to 170px.
                    float offsetX = (HashToUnit(seedIndex + 1) * 2f - 1f) * 60f;
                    float offsetY = -10f - HashToUnit(seedIndex + 2) * 160f;
                    Vector2 splotchCenter = NPC.Bottom + new Vector2(offsetX, offsetY + NPC.gfxOffY + GroundSinkPixels);

                    // Grows in quickly (ease-out over SplotchGrowTicks) then keeps swelling slowly until the burst.
                    float growProgress = MathHelper.Clamp(splotchAge / SplotchGrowTicks, 0f, 1f);
                    float easedGrow = 1f - (1f - growProgress) * (1f - growProgress);
                    float maxScale = (0.16f + 0.12f * HashToUnit(seedIndex + 3)) * Gores.NitoDeathSmoke.SizeScale; // 31-54px across at full grow
                    float splotchScale = maxScale * (easedGrow + splotchAge * 0.004f);

                    // Never rotated: the smoke is pixel art and only reads as smoke upright. A hashed
                    // horizontal mirror gives the splotches variety instead.
                    SpriteEffects splotchFlip = SpriteEffects.None;
                    if (HashToUnit(seedIndex + 4) < 0.5f)
                    {
                        splotchFlip = SpriteEffects.FlipHorizontally;
                    }

                    // Frames 0-3 are the solid smoke shapes; 4-5 are the broken-up wisps at the end.
                    int splotchFrame = (int)(HashToUnit(seedIndex + 6) * 4f);
                    if (splotchFrame > 3)
                    {
                        splotchFrame = 3;
                    }
                    Rectangle splotchSource = new Rectangle(0, splotchFrame * Gores.NitoDeathSmoke.FrameHeight,
                        Gores.NitoDeathSmoke.FrameWidth, Gores.NitoDeathSmoke.FrameHeight);
                    // Full brightness: the sprite's own pixels are black/dark violet and must read in a dark arena.
                    Color splotchColor = Color.White * easedGrow;
                    spriteBatch.Draw(splash, splotchCenter - screenPos, splotchSource, splotchColor, 0f,
                        splashOrigin, splotchScale, splotchFlip, 0f);
                }
            }
            return false;
        }

        ///<summary>Shared 90-tick blast tell for Quietus and the death sequence: a static outer dust ring
        ///marks the blast's full reach while a second contracting ring of red/shadowflame motes and bright
        ///glints collapses from reachRadius to centre so the detonation timing reads clearly.
        ///ticksIntoCharge runs 1..chargeTicks-1.</summary>
        void NovaChargeDust(int ticksIntoCharge, int chargeTicks, float reachRadius)
        {
            if (Main.dedServ)
            {
                return;
            }

            const float ShrinkingEndRadius = 24f;
            float chargeProgress = MathHelper.Clamp(ticksIntoCharge / (float)chargeTicks, 0f, 1f);
            float shrinkingRadius = MathHelper.Lerp(reachRadius, ShrinkingEndRadius, chargeProgress);
            float shrinkSpeed = (reachRadius - ShrinkingEndRadius) / Math.Max(1f, chargeTicks);

            // Contracting timing ring: evenly spaced around shrinkingRadius with inward velocity matching
            // the collapse rate so successive ticks ride inward together as one readable countdown circle.
            int shrinkingRingCount = Math.Clamp((int)(shrinkingRadius * 0.035f), 6, 16);
            float shrinkingAngleStep = MathHelper.TwoPi / shrinkingRingCount;
            float shrinkingBaseAngle = ticksIntoCharge * 0.37f;
            for (int i = 0; i < shrinkingRingCount; i++)
            {
                float angle = shrinkingBaseAngle + i * shrinkingAngleStep + Main.rand.NextFloat(-0.08f, 0.08f);
                Vector2 radial = angle.ToRotationVector2();
                Vector2 ringPos = NPC.Center + radial * shrinkingRadius;
                int dustType = i % 2 == 0 ? DustID.RedTorch : DustID.Shadowflame;
                Vector2 inwardVelocity = -radial * (shrinkSpeed * Main.rand.NextFloat(0.95f, 1.25f));
                Dust suction = Dust.NewDustPerfect(ringPos, dustType, inwardVelocity,
                    Main.rand.Next(35, 56), default, Main.rand.NextFloat(0.95f, 1.35f));
                suction.noGravity = true;
            }

            // Foreground leading-edge glints on the contracting ring give the timing wave crisp contrast.
            int glintCount = Math.Clamp((int)(shrinkingRadius * 0.012f), 2, 5);
            for (int i = 0; i < glintCount; i++)
            {
                Vector2 radial = Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2();
                Vector2 glintPos = NPC.Center + radial * shrinkingRadius;
                Vector2 glintVelocity = -radial * (shrinkSpeed * Main.rand.NextFloat(1.1f, 1.45f));
                Dust glint = Dust.NewDustPerfect(glintPos, DustID.AncientLight, glintVelocity,
                    Main.rand.Next(0, 26), new Color(255, 165, 175), Main.rand.NextFloat(0.55f, 0.85f));
                glint.noGravity = true;
            }

            // Background billowing dark smoke trails behind the contracting ring so it doesn't cut flat.
            if (ticksIntoCharge % 2 == 0)
            {
                Vector2 radial = Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2();
                Vector2 smokePos = NPC.Center + radial * shrinkingRadius;
                Vector2 smokeVelocity = -radial * (shrinkSpeed * 0.45f);
                Dust smoke = Dust.NewDustPerfect(smokePos, DustID.Smoke, smokeVelocity,
                    155, new Color(38, 14, 24), Main.rand.NextFloat(0.55f, 0.78f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
            }

            // Outer boundary ring at reachRadius: scales density with radius so a 420px blast stays
            // clearly outlined, and thickens in the final third right before detonation.
            int baseOuterCount = Math.Clamp((int)(reachRadius * 0.024f), 4, 12);
            int outerRingCount = chargeProgress > 0.66f ? (int)(baseOuterCount * 1.5f) : baseOuterCount;
            for (int i = 0; i < outerRingCount; i++)
            {
                Vector2 ringPos = NPC.Center + Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2() * reachRadius;
                int outerType = i % 4 == 0 ? DustID.Shadowflame : DustID.RedTorch;
                Dust ring = Dust.NewDustPerfect(ringPos, outerType, Vector2.Zero,
                    Main.rand.Next(40, 60), default, Main.rand.NextFloat(1.0f, 1.35f));
                ring.noGravity = true;
            }
        }

        const int DeathChargeTicks = 90;
        const int DeathStreamTicks = 60; // smoke keeps pouring out this long after the blast
        const float DeathBlastRadius = 260f;

        // One black splash cloud thrown out along angle, starting just off his body. Gores are positioned by
        // their top-left corner, so subtracting half the splash frame (unscaled) puts the cloud's centre there.
        // Scale 0.4-0.6 x SizeScale keeps the 96px smoke frame at roughly 80-115px across. Speed is spread
        // 0.35-1x of the 20-tile speed so puffs fill the whole area instead of forming one ring.
        void SpawnDeathSmoke(Vector2 bodyCenter, float angle, int smokeType)
        {
            Vector2 direction = angle.ToRotationVector2();
            Vector2 halfFrame = new Vector2(Gores.NitoDeathSmoke.FrameWidth, Gores.NitoDeathSmoke.FrameHeight) * 0.5f;
            Vector2 spawnPosition = bodyCenter + direction * Main.rand.NextFloat(10f, 60f) - halfFrame;
            Vector2 smokeVelocity = direction * Gores.NitoDeathSmoke.SpeedFor20Tiles * Main.rand.NextFloat(0.35f, 1f);
            float smokeScale = Main.rand.NextFloat(0.4f, 0.6f) * Gores.NitoDeathSmoke.SizeScale;
            Gore.NewGorePerfect(NPC.GetSource_Death(), spawnPosition, smokeVelocity, smokeType, smokeScale);
        }

        // One black mote from somewhere across his whole body, flung outward. Scale 2.2-3.4.
        void SpawnDeathBlackDust(Vector2 bodyCenter)
        {
            Vector2 offset = new Vector2(Main.rand.NextFloat(-100f, 100f), Main.rand.NextFloat(-130f, 130f));
            Vector2 blackVelocity = offset.SafeNormalize(Vector2.UnitY) * Main.rand.NextFloat(2f, 9f);
            Dust black = Dust.NewDustPerfect(bodyCenter + offset, DustID.Wraith, blackVelocity,
                110, new Color(10, 2, 14), Main.rand.NextFloat(2.2f, 3.4f));
            black.noGravity = true;
            black.noLight = true;
        }

        // Visual-only and per machine on purpose: each client plays the arrival burst on the first tick it sees him.
        bool ArrivalBurstPlayed;
        // Counts up from 0 after the arrival burst while the trailing smoke wave plays; -1 when idle.
        int ArrivalSmokeTick = -1;
        // The trailing wave starts as the first wave's puffs reach their last two frames and runs one more
        // puff lifetime, so the smoke keeps rolling for about two lifetimes in total (~44 + ~44 puffs).
        const int ArrivalTrailStartTick = 32;
        const int ArrivalTrailEndTick = ArrivalTrailStartTick + 48;

        // His idle art is about 214x250px, centred 22px above NPC.Center (measured off the sheet). The arrival
        // burst packs that silhouette with dark dust, then blows it out to twice that size.
        const float ArrivalHalfWidth = 107f;
        const float ArrivalHalfHeight = 125f;
        const float ArrivalReachMultiplier = 2f;

        ///<summary>Arrival spectacle, on top of the scripted event's generic materialization burst (which is sized
        ///to his small hitbox). Dark smoke, black motes, red and shadowflame dust fill his body, then everything
        ///blasts out to about twice his sprite size. Dust reach: noGravity dust keeps ~0.92 of its speed per tick,
        ///so it travels about 12.5x its starting speed; each mote's speed is picked to land on its target distance.</summary>
        void PlayArrivalBurst()
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 spriteCenter = NPC.Center + new Vector2(0f, -22f);
            float reachHalfWidth = ArrivalHalfWidth * ArrivalReachMultiplier;
            float reachHalfHeight = ArrivalHalfHeight * ArrivalReachMultiplier;

            SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.8f, Pitch = -0.6f }, spriteCenter);
            SoundEngine.PlaySound(SoundID.NPCDeath6 with { Volume = 0.6f, Pitch = -0.7f }, spriteCenter);
            UsefulFunctions.ScreenShake(spriteCenter, 6f, 20);
            Lighting.AddLight(spriteCenter, 0.9f, 0.25f, 0.6f);

            // Body fill: 180 dark and ember motes scattered through his silhouette, drifting slowly outward,
            // so he reads as condensing out of a thick black cloud.
            for (int i = 0; i < 180; i++)
            {
                Vector2 fillOffset = new Vector2(Main.rand.NextFloat(-ArrivalHalfWidth, ArrivalHalfWidth),
                    Main.rand.NextFloat(-ArrivalHalfHeight, ArrivalHalfHeight));
                Vector2 fillVelocity = fillOffset.SafeNormalize(Vector2.UnitY) * Main.rand.NextFloat(0.5f, 2.2f);
                int fillType = DustID.Wraith;
                Color fillColor = new Color(10, 2, 14);
                if (i % 3 == 1)
                {
                    fillType = DustID.Shadowflame;
                    fillColor = default;
                }
                else if (i % 3 == 2)
                {
                    fillType = DustID.RedTorch;
                    fillColor = default;
                }
                Dust fill = Dust.NewDustPerfect(spriteCenter + fillOffset, fillType, fillVelocity, 90, fillColor,
                    Main.rand.NextFloat(1.6f, 2.6f));
                fill.noGravity = true;
            }

            // Main blast: 260 motes thrown from inside the body to land between 1.6x and 2.1x his half-size,
            // elliptical like his silhouette (taller than wide).
            for (int i = 0; i < 260; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                Vector2 ellipse = new Vector2(direction.X * ArrivalHalfWidth, direction.Y * ArrivalHalfHeight);
                Vector2 startOffset = ellipse * Main.rand.NextFloat(0.2f, 0.9f);
                Vector2 targetOffset = ellipse * Main.rand.NextFloat(1.6f, 2.1f);
                Vector2 blastVelocity = (targetOffset - startOffset) / 12.5f;
                int blastType = DustID.Wraith;
                Color blastColor = new Color(10, 2, 14);
                float blastScale = Main.rand.NextFloat(2.0f, 3.0f);
                if (i % 2 == 1)
                {
                    blastType = DustID.Shadowflame;
                    blastColor = default;
                    blastScale = Main.rand.NextFloat(1.4f, 2.1f);
                }
                Dust blast = Dust.NewDustPerfect(spriteCenter + startOffset, blastType, blastVelocity, 60, blastColor, blastScale);
                blast.noGravity = true;
                blast.noLight = blastType == DustID.Wraith;
            }

            // Shockwave ring: 72 red embers evenly spaced, racing out to exactly the 2x outline.
            for (int i = 0; i < 72; i++)
            {
                float ringAngle = MathHelper.TwoPi * i / 72f;
                Vector2 ringDirection = ringAngle.ToRotationVector2();
                Vector2 ringStart = new Vector2(ringDirection.X * ArrivalHalfWidth, ringDirection.Y * ArrivalHalfHeight) * 0.5f;
                Vector2 ringTarget = new Vector2(ringDirection.X * reachHalfWidth, ringDirection.Y * reachHalfHeight);
                Vector2 ringVelocity = (ringTarget - ringStart) / 12.5f;
                Dust ring = Dust.NewDustPerfect(spriteCenter + ringStart, DustID.RedTorch, ringVelocity, 0, default, 1.9f);
                ring.noGravity = true;
            }

            // Smoke, first wave: 44 black puffs evenly round him. A second wave follows from AI() as these
            // finish their animation (ArrivalSmokeTick).
            const int ArrivalSmokeCount = 44;
            for (int i = 0; i < ArrivalSmokeCount; i++)
            {
                float smokeAngle = MathHelper.TwoPi * i / ArrivalSmokeCount + Main.rand.NextFloat(-0.15f, 0.15f);
                SpawnArrivalSmoke(smokeAngle);
            }
            ArrivalSmokeTick = 0;
        }

        // One arrival smoke puff (the death-smoke gore) thrown out along angle from inside his body, landing at
        // 0.45-0.9x of the 2x outline so the puffs fill it. Speed = distance / the gore's travel factor.
        void SpawnArrivalSmoke(float angle)
        {
            Vector2 spriteCenter = NPC.Center + new Vector2(0f, -22f);
            float reachHalfWidth = ArrivalHalfWidth * ArrivalReachMultiplier;
            float reachHalfHeight = ArrivalHalfHeight * ArrivalReachMultiplier;
            Vector2 halfFrame = new Vector2(Gores.NitoDeathSmoke.FrameWidth, Gores.NitoDeathSmoke.FrameHeight) * 0.5f;

            Vector2 smokeDirection = angle.ToRotationVector2();
            Vector2 smokeStart = new Vector2(smokeDirection.X * ArrivalHalfWidth, smokeDirection.Y * ArrivalHalfHeight) * 0.4f;
            float reachFraction = Main.rand.NextFloat(0.45f, 0.9f);
            Vector2 smokeTarget = new Vector2(smokeDirection.X * reachHalfWidth, smokeDirection.Y * reachHalfHeight) * reachFraction;
            Vector2 smokeVelocity = (smokeTarget - smokeStart) / Gores.NitoDeathSmoke.TravelPerStartSpeed;
            float smokeScale = Main.rand.NextFloat(0.45f, 0.65f) * Gores.NitoDeathSmoke.SizeScale;
            Gore.NewGorePerfect(NPC.GetSource_FromThis(), spriteCenter + smokeStart - halfFrame, smokeVelocity,
                ModContent.GoreType<Gores.NitoDeathSmoke>(), smokeScale);
        }

        ///<summary>The killing blow does not kill him outright: CheckDead parks him at 1 HP in the Dying
        ///state, untouchable, for this 90-tick charge. Then his body bursts (smoke gores, black dust, the
        ///five-ring Destined Death blast as a harmless visual) and the server lands the real kill.</summary>
        void RunDying()
        {
            AttackTimer++;
            NPC.velocity.X *= 0.85f;
            NPC.dontTakeDamage = true;
            tsorcRevampGlobalNPC dyingGlobalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            dyingGlobalNPC.AttackTelegraphing = false;
            dyingGlobalNPC.AttackCommitted = false;

            if (AttackTimer == 1)
            {
                SoundEngine.PlaySound(SoundID.NPCDeath6 with { Volume = 1f, Pitch = -0.5f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.8f, Pitch = -0.5f }, NPC.Center);
            }
            if (AttackTimer < DeathChargeTicks)
            {
                NovaChargeDust(AttackTimer, DeathChargeTicks, DeathBlastRadius);
                return;
            }

            // Body burst: the blast tick throws the big ring of 20 smoke clouds and 300 black motes,
            // then a 60-tick stream keeps pouring smoke (50 more clouds) and dust out of him while the
            // visual blast plays. He only dies once the stream ends.
            int burstTick = DeathChargeTicks;
            int streamEndTick = burstTick + DeathStreamTicks;
            Vector2 bodyCenter = NPC.Center + new Vector2(0f, -30f);
            int smokeType = ModContent.GoreType<Gores.NitoDeathSmoke>();
            if (AttackTimer == burstTick && !Main.dedServ)
            {
                UsefulFunctions.ScreenShake(NPC.Center, 12f, 30);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 1f, Pitch = -0.45f }, NPC.Center);

                // 96 black smoke puffs evenly round him, 7-20 tiles out over one 48-tick puff life
                // (NitoDeathSmoke handles drag, rise, swell, fade and tile pass-through).
                const int BurstSmokeCount = 96;
                for (int i = 0; i < BurstSmokeCount; i++)
                {
                    float angle = MathHelper.TwoPi * i / BurstSmokeCount + Main.rand.NextFloat(-0.12f, 0.12f);
                    SpawnDeathSmoke(bodyCenter, angle, smokeType);
                }

                // 300 black motes from across the whole body, at double the old 1.1-1.7 scale.
                for (int i = 0; i < 300; i++)
                {
                    SpawnDeathBlackDust(bodyCenter);
                }
            }
            if (AttackTimer > burstTick && AttackTimer <= streamEndTick && !Main.dedServ)
            {
                // 220 puffs over the 60 ticks: four on 11 of every 12 ticks, random directions.
                int streamTick = AttackTimer - burstTick;
                if (streamTick % 12 != 0)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        SpawnDeathSmoke(bodyCenter, Main.rand.NextFloat(MathHelper.TwoPi), smokeType);
                    }
                }
                for (int i = 0; i < 5; i++)
                {
                    SpawnDeathBlackDust(bodyCenter);
                }
            }
            if (AttackTimer < streamEndTick)
            {
                if (AttackTimer == burstTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    // ai[1] = 2: the big five-ring Destined Death blast as a visual only, no damage.
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<NitoDeathNova>(), 0, 0f, Main.myPlayer, DeathBlastRadius, 2f);
                }
                return;
            }

            // The real kill is server-authoritative. Leave life at 1: StrikeInstantKill takes it and reaches
            // CheckDead, which now returns true (setting life to 0 by hand deletes the NPC with no loot).
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                DeathSequenceDone = true;
                NPC.dontTakeDamage = false;
                NPC.StrikeInstantKill();
            }
        }

        public override bool CheckDead()
        {
            if (DeathSequenceDone)
            {
                return true;
            }
            if (State != AttackState.Dying)
            {
                State = AttackState.Dying;
                AttackTimer = 0;
                SlashWindupActive = false;
                SlashActiveKind = -1;
                KillOwnedSwordSlashes();
                NPC.dontTakeDamage = true;
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.netUpdate = true;
                }
            }
            NPC.life = 1;
            return false;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            // Expert/Master: everything is in the treasure bag. Otherwise the sword and Miakoda (freed
            // when he falls) drop directly.
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<Content.Items.BossBags.GravelordNitoBag>()));
            IItemDropRule notExpert = new LeadingConditionRule(new Conditions.NotExpert());
            notExpert.OnSuccess(ItemDropRule.Common(ModContent.ItemType<OssricsGreatsword>()));
            notExpert.OnSuccess(ItemDropRule.Common(ModContent.ItemType<Content.Items.Pets.MiakodaFull>()));
            npcLoot.Add(notExpert);
        }

        ///<summary>Nito stands in Skeletron's progression slot while Skeletron remains an optional,
        ///separately tracked boss. downedBoss3 is Terraria's required dungeon-unlock compatibility bit.
        ///Skeletron's own NewSlain entry is never touched, preserving its real first-kill rewards.</summary>
        public override void OnKill()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            NPC.downedBoss3 = true;

            // Outside Expert there is no bag, so the first kill drops Sublime Bone Dust directly in
            // Souls Mode (the bag's FirstBagCursedRule covers Expert). Must run before DarkSoulNPC
            // records him in NewSlain, which it does after this hook.
            Player killer = Main.player[NPC.target];
            bool firstKill = !tsorcRevampWorld.NewSlain.ContainsKey(new Terraria.ModLoader.Config.NPCDefinition(NPC.type));
            if (!Main.expertMode && firstKill && killer.GetModPlayer<tsorcRevampPlayer>().SoulsMode)
            {
                Item.NewItem(NPC.GetSource_Loot(), NPC.getRect(), ModContent.ItemType<Content.Items.SublimeBoneDust>());
            }

            // NewSlain is NOT written here. ModNPC.OnKill runs before DarkSoulNPC.OnKill, which pays a
            // boss's Dark Souls only if he is not yet in NewSlain and then records him itself. Writing
            // it here first made every kill, even the first, count as a repeat and pay 0 souls.

            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.WorldData);
            }
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            for (int i = 0; i < 8; i++)
            {
                Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.BoneTorch, hit.HitDirection, -1f, 120, default, 0.9f);
            }
            if (NPC.life <= 0)
            {
                SoundEngine.PlaySound(SoundID.NPCDeath6 with { Volume = 1f, Pitch = -0.25f }, NPC.Center);
                UsefulFunctions.ScreenShake(NPC.Center, 8f, 20);
                for (int i = 0; i < 70; i++)
                {
                    Dust dust = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(80f, 120f), Main.rand.NextBool() ? DustID.BoneTorch : DustID.Shadowflame, Main.rand.NextVector2Circular(5f, 5f), 80, default, Main.rand.NextFloat(1f, 1.6f));
                    dust.noGravity = true;
                }
            }
        }
    }
}
