using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Drawing;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using tsorcRevamp.Buffs;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Buffs.Weapons;
using tsorcRevamp.Buffs.Weapons.Summon;
using tsorcRevamp.Buffs.Weapons.Summon.WhipDebuffs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;
using tsorcRevamp;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.Accessories.Damage;
using tsorcRevamp.Content.Items.Accessories.Defensive;
using tsorcRevamp.Content.Items.Accessories.Runeterra.LiandrysTorment;
using tsorcRevamp.Content.Items.Armor.Melee;
using tsorcRevamp.Content.Items.Armor.Melee.MagmaSet;
using tsorcRevamp.Content.Items.ConsumableSoul;
using tsorcRevamp.Content.Items.ItemCrates;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Items.Potions.Lifegem;
using tsorcRevamp.Content.Items.Potions.RadiantLifegem;
using tsorcRevamp.Content.Items.Potions.StarlightShard;
using tsorcRevamp.Content.Items.VanillaItems;
using tsorcRevamp.Content.Items.VanillaItems.Summoner;
using tsorcRevamp.Content.Items.Weapons.Classless;
using tsorcRevamp.Content.Items.Weapons.Generic.LionheartGunblade;
using tsorcRevamp.Content.Items.Weapons.Magic.Runeterra;
using tsorcRevamp.Content.Items.Weapons.Magic.Runeterra.Ahri;
using tsorcRevamp.Content.Items.Weapons.Ranged.Runeterra;
using tsorcRevamp.Content.Items.Weapons.Ranged.Runeterra.Bases;
using tsorcRevamp.Content.Items.Weapons.Ranged.Specialist;
using tsorcRevamp.Content.Items.Weapons.Summon;
using tsorcRevamp.Content.Items.Weapons.Summon.BeetleIdol;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Bases;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Buffs;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips.ModdedWhip;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Ranged;
using tsorcRevamp.Content.Projectiles.Summon;
using tsorcRevamp.Content.Projectiles.Summon.Whips;
using tsorcRevamp.Content.Projectiles.Summon.Whips.Dominatrix;
using tsorcRevamp.Content.Projectiles.Summon.Whips.EnchantedWhip;
using tsorcRevamp.Content.Projectiles.Summon.Whips.PolarisLeash;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.Systems;
using tsorcRevamp.Systems.OverCrit;

namespace tsorcRevamp.NPCs
{
    // === Patrol/Pursue FSM enums (namespace-scoped so the matching fields on tsorcRevampGlobalNPC
    // can share the type name via C#'s "Color Color" rule). See
    // tsorcDocs/PatrolPursue_and_NavTier_Removal.md. ===
    public enum PursuitState
    {
        Pursue, // has LOS, or a valid target + making progress
        Search, // lost LOS: move to LastKnownPlayerPos and look around (gated by RemembersLastKnownPos)
        Patrol, // gave up: calm patrol around an anchor, no pursuit jumps
        Flee    // hit by a player it has no A* path to (and can't blink to): run to a safe distance, then Patrol
    }

    public enum PatrolMode
    {
        Idle,          // mostly stand; occasional short walk routine
        Pace,          // walk back and forth within a leg around the anchor
        Wander,        // commit to a direction for many tiles before reconsidering
        ReturnToSpawn  // walk back to the spawn anchor, then idle there
    }

    public enum PatrolAnchorSource
    {
        SpawnPoint,    // patrol around where the NPC spawned (recorded on first tick)
        GiveUpLocation // patrol around where pursuit was abandoned
    }

    // When the disengage resolver decides to blink to re-acquire the player (see 4b in the doc).
    public enum TeleportStyle
    {
        Relaxed,    // gives up, wanders into Patrol a few seconds, THEN blinks. Long cooldown.
        Normal,     // blinks at the disengage point instead of patrolling (≈ legacy canTeleport). Medium cooldown.
        Aggressive, // blinks the moment LOS is lost (short debounce), bypassing Search/Patrol. Short cooldown.
        RecoveryOnly // blinks only for a nearby, confirmed navigation failure; ordinary escape may despawn it.
    }

    public enum TeleportVisualStyle
    {
        Default,    // one burst of white smoke + shockwave flash (current behavior)
        GreySmoke,  // heavy grey smoke cloud lingering ~1s at both exit and entry
        Fire,       // fire + dark smoke cloud lingering ~1s at both exit and entry
        Plague,     // black/purple lingering cloud; origin cloud applies controlled curse buildup
        Blight,     // black wraith and firefly clouds; both ends apply gradual blight buildup
        MagicIllusion, // leaves a translucent, invulnerable combat duplicate at the exit for four seconds
    }

    public enum InvisibilityStyle
    {
        Random,    // ambient per-frame flicker between visible/invisible; any hit snaps fully visible
        Predator,  // invisible while moving (and not attack-telling); a hit reveals for ~1.5s
        Evasive,   // threat-reactive cloak: a hit or a nearby threat rolls the cloak; lingers, then fades
        Stalker    // life-threshold cloak: every StalkerLifeStep of max life lost it vanishes almost completely, relocates to the
                   // player's far side, glints only in its first and last StalkerGlintTicks, then reappears (StalkerCooldownTicks)
    }

    public enum PounceStyle
    {
        HighArcPounce,
        DirectPounce,
        /// <summary>
        /// DirectPounce's approach and leap, but the LANDING is the attack: a ground slam that emits a
        /// dodgeable shockwave and staggers whoever it catches. For heavy enemies whose threat is
        /// commitment rather than speed — the leap is slow and honest, the payoff is the impact.
        /// </summary>
        HeavyPounce,
        None
    }

    public enum PreAttackJumpBehavior
    {
        VerticalPop,
        MainAttackHop,
        ShortForwardHop,
        HighForwardHop,
        OffensiveLeap,
        AttackDashHop,
        DesperateHighHop,
        DesperateSprayHop,
        ErraticFinalHover
    }

    public partial class tsorcRevampGlobalNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        private static readonly SoundStyle DefeatBannerSound = new SoundStyle("tsorcRevamp/Sounds/DarkSouls/boss-defeated") with { Volume = 0.7f };
        private const int GhostWallTeleportSmokeTicks = 30;
        private const int GhostWallTeleportSnapTicks = 15;
        private const int GhostWallMaxThicknessTiles = 4;
        private const float GhostWallTeleportMistRadiusScale = 1.25f;
        private const float GhostMagicKnockbackResist = 0.5f;
        private const float GhostMagicPoiseKnockbackFloor = 0.5f;
        private const float GhostMagicPoiseMax = 12f;
        // Magic weapons usually have a 0 knockback STAT, and no HitModifier can inject knockback into a 0-knockback hit
        // (the multiply yields 0). So the ghost's magic flinch is applied as a direct velocity impulse instead. Tune here.
        private const float GhostMagicFlinchVelocity = 2.5f;

        /// <summary>Opt-out for staged encounter actors whose intermediate death must produce no global drops.</summary>
        public bool SuppressGlobalOnKillDrops;
        /// <summary>Boss ancestry for stamina drops and damage scaling. Sync the spawn decision for contact hits on clients.</summary>
        public bool SpawnedByBoss;
        /// <summary>Chance per eligible kill of the first stamina droplet (OnKill). A second, independent 1-in-12 roll follows.</summary>
        public const float StaminaDropletChance = 0.4f;
        /// <summary>True for a temporary combat duplicate left behind by a MagicIllusion teleport.</summary>
        public bool IsTeleportIllusion;
        public int TeleportIllusionTimeLeft;

        public float SummonTagFlatDamage;
        public float SummonTagCriticalStrikeChance;
        public float FinalSummonCriticalStrikeChance;
        public float SummonTagScalingDamage;
        public float SummonTagArmorPenetration;
        public bool markedByCrystalNunchaku;
        public bool markedByDetonationSignal;
        public bool markedByDominatrix;
        public bool markedBySerpentsTailLash;
        public byte serpentsTailLashReinforcementLevel;
        public bool markedByUhlansSiegebow;
        public int uhlansSiegebowPopCooldown;
        public byte uhlansSiegebowReinforcementLevel;
        public bool markedByDragoonLash;
        public bool markedBySupremeDragoonLash;
        public bool markedByEnchantedWhip;
        public bool markedByNightsCracker;
        public bool markedByPolarisLeash;
        public bool markedByPyrosulfate;
        public bool markedByPyromethane;
        public bool markedBySearingLash;
        public bool markedByTerraFall;
        public bool markedByTerraFallShard;
        public bool markedByUrumi;
        public bool markedByRustedChain;
        public bool markedByLeatherWhip;
        public bool markedByWitchkingMace;
        public bool markedBySnapthorn;
        public bool markedBySpinalTap;
        public bool markedByFirecracker;
        public bool markedByCoolWhip;
        public bool markedByDurendal;
        public bool markedByMorningStar;
        public bool markedByDarkHarvest;
        public bool markedByKaleidoscope;
        public bool Insane;

        public float CrystalNunchakuStacks = 10;
        public bool CrystalNunchakuProc = false;
        public int CrystalNunchakuUpdateTick = 0;
        public Player CrystalNunchakuWielder;

        public int NightsCrackerStacks = 0;
        public int TerraFallStacks = 0;


        //Stores the event this NPC belongs to
        public ScriptedEvent ScriptedEventOwner;

        // DynamicEvents.json EventID for NPCs spawned by a dynamic event. Synced in SendExtraAI
        // only when that event has a custom track in TsorcMusicRegistry so multiplayer clients hear it too.
        public string DynamicEventID;

        // Opt specific pursuit bosses into natural distance/timeLeft despawning.
        public bool AllowDynamicEventNaturalDespawn;

        // Scripted enemies may start just beyond the trigger's screen. Protect that initial spawn briefly,
        // then let ordinary enemies use vanilla distance and timeLeft despawning.
        public const int ScriptedEventEnemySpawnGraceTicks = 3 * 60;
        public int ScriptedEventEnemySpawnGrace;

        // Set by NPCDespawnHandler on the tick it deliberately removes a boss (everyone died, or out of range).
        // PostAI's anti-despawn revive must not undo that: it exists for ACCIDENTAL self-despawns, and reviving a
        // handler despawn makes the handler re-run its burst + flash every tick, forever.
        public bool DespawnedByHandler;

        // Set by a non-boss event NPC that runs its own NPCDespawnHandler (e.g. Ice Gigas). When its event fails
        // because everyone died, ScriptedEvent.EndEvent leaves it alive so the handler can play the boss-style fade
        // (text, dust, flash) instead of deleting it on the spot. Bosses never need it: EndEvent already skips them.
        public bool UsesOwnDespawnHandler;

        //Stores which NPC in that event this is
        public int ScriptedEventIndex;

        //Whatever custom expert scaling we want goes here. For reference 1 eliminates all expert mode doubling, and 2 is normal expert mode scaling.
        public static double expertScale = 2;

        public bool DarkInferno;
        public bool AbyssInferno;
        public bool MorgulPoisoning;
        public bool WitchkingCurse;
        public bool AbyssalSinking;
        public bool CrimsonBurn;
        public bool ToxicCatDrain;
        public bool ResetToxicCatBlobs;
        public bool ViruCatDrain;
        public bool ResetViruCatBlobs;
        public bool BiohazardDrain;
        public bool ResetBiohazardBlobs;
        public bool ElectrocutedEffect;
        public bool ElectrocutedEffect2;
        public bool ElectrocutedEffect3;
        public bool PolarisElectrocutedEffect;
        public bool CrescentMoonlight;
        public bool PhazonCorruption;
        public bool PlaguesmithBuff;
        // Set true each tick by SorrowfulCurseBuff (the Cleric of Sorrow's Last Rites dying curse). While active,
        // the afflicted enemy's attacks inflict Cursed Inferno on the player it hits. Mirrors PlaguesmithBuff.
        public bool SorrowfulCurse;



        public bool Venomized;
        public bool Electrified;
        private int crushingBlowHits;
        public bool Irradiated;
        public bool IrradiatedByShroom;

        public int CritColorTier = 0;


        //Custom AI personality paramaters

        /// <summary>
        /// How likely it is to dash at the player if it is far away.
        /// Range: 0.00001 - 2.5
        /// </summary>
        public float Aggression = -1;

        /// <summary>
        /// Controls how quickly it gets bored (and thus how long it waits before teleporting, if it has that ability).
        /// Range: 0.5 - 2
        /// </summary>
        public float Patience = -1;

        /// <summary>
        /// How likely it is to try and run if it is low on health.
        /// Range: 0 - 0.3
        /// </summary>
        public float Cowardice = -1;

        /// <summary>
        /// Improves the likelihood of performing low-weighted attacks.
        /// Range: 0 - 0.3
        /// </summary>
        public float Adeptness = -1;

        /// <summary>
        /// Modifies movement speed and acceleration.
        /// Range: 0.7 - 1.3
        /// </summary>
        public float Swiftness = -1;

        /// <summary>
        /// Modifies how often it fires projectiles.
        /// Range: 0.6 - 1.4
        /// </summary>
        public float CastingSpeed = -1;

        /// <summary>
        /// Modifies base health, size, and contact damage.
        /// Range: 0.7 - 1.3
        /// </summary>
        public float Strength = -1;

        /// <summary>
        /// Controls how often it tries to roll through or jumps over projectiles.
        /// Range: 0.2 - 0.6
        /// </summary>
        public float Agility = -1;


        //Custom AI execution values
        public int DoorBreakProgress;
        public bool Fleeing;
        public bool Initialized;
        public int PounceTimer;
        public int PounceCooldown;
        public PounceStyle PounceStyle = PounceStyle.HighArcPounce;
        /// <summary>Color used by the shared high-arc pounce telegraph. Defaults to the legacy white flash.</summary>
        public Color PounceTelegraphColor = Color.White;
        // HeavyPounce only: set on launch, consumed when the slam lands so the impact fires exactly once.
        // Not synced — the slam is spawned server-side and its projectile carries itself to clients.
        public bool HeavyPounceAirborne = false;
        public int HeavyPounceSlamDamage = 0;
        public Vector2 PounceTarget;
        public int DirectPounceAfterimageTimer;
        public int DirectPounceRecoveryTimer;
        public bool DirectPounceAfterimages = true;
        public int DodgeTimer;
        // True while DodgeTimer belongs to an attack rather than a reactive dodge (a puppet's jump/flip slash
        // arms its own i-frames). PreDraw then skips the every-5-frames blink, which otherwise hid the whole
        // boss mid-swing and read as a translucent ghost. Rewritten every tick by the owner (PuppetNPC.AI).
        public bool SuppressDodgeBlink;
        public int DodgeCooldown;
        // Planned rotating dodge-roll state. The server solves a safe direction, distance and
        // integer duration once; clients receive these values and reproduce the same roll/recovery.
        public int DodgeRecoveryTimer;
        public int DodgeDirection;
        public float DodgeSpeed;
        public int DodgeTotalTicks;
        public bool LastDodgeWasForward;
        // Client-side visual throttle for EnemyImpactVFX. Gameplay hits still occur at full rate;
        // only the small decorative dust spray is capped to protect Terraria's shared dust budget.
        internal int LastEnemyImpactVFXTick = -10;
        // Splatter fatigue 0-1: grows with each hit burst and drains over time, shrinking rapid repeat bursts (EnemyImpactVFX).
        internal float EnemyImpactFatigue;
        // Direction of the latest item/projectile blow and the tick it landed. Recorded on the attacker's machine in
        // ModifyHitByItem/Projectile; EnemyImpactVFX only trusts it on that same tick.
        internal Vector2 LastImpactHitVector;
        internal int LastImpactHitVectorTick = -10;
        // Opt-in for the forward/backward terrain-aware roll planner used by RK/GRK.
        public bool DirectionalDodgeRolls;
        public int FighterPostAttackPauseTimer;
        public int FighterAttacksSincePause;
        public bool FighterRangedHitInterruptedPause;
        public int FighterRangedStandShotsRemaining;  // >0 = standing-fire mode; decrement each shot, exit when zero
        /// <summary>Whether THIS attack is taken planted. Decided once, on the server, at the first tick of the
        /// telegraph window and held for the whole window — see the stop-to-fire block in SimpleProjectile.</summary>
        public bool StandingFireThisAttack;
        public int FighterNoLosPursuitBoostTimer;

        // Single source of truth for "this enemy is committed to an attack and cannot be interrupted/knocked back".
        // Each enemy sets this every AI tick from its own flash-telegraph→fire windows (windup ≈25t before the flash
        // through the fire frame). EvasiveOnHit reads it (via InAttack) to gate the on-hit reaction. The poise system below
        // treats AttackCommitted as hyper-armor. See memory: project_poise_stagger_system.
        public bool AttackCommitted;

        // Windup phase: from when an attack begins through the flash telegraph (pre-AttackCommitted). Poise CAN build
        // here (a stagger interrupts a windup), but ordinary hits do NOT — the evasive on-hit reaction is suppressed
        // during any attack. Each enemy sets this each AI tick alongside AttackCommitted.
        public bool AttackTelegraphing;

        /// <summary>True during a windup, committed attack, or shared melee follow-through. Evasive reactions only fire when this is
        /// false (pure neutral); attack interruption is handled solely by the poise stagger.</summary>
        public bool InAttack => AttackTelegraphing || AttackCommitted || CombatMeleeActive;

        // === Guard pressure (Combat Balance B0/B1) ===
        // Block attribution/state lives here; the independent cadence snapshot and recovery live in
        // GlobalNPC.GuardPressure.cs. CombatTempo never requires this state to run.
        public const int GuardPressureMaxBlocks = 4;
        // Banked blocks that turn the next attack into the unblockable finisher. The old-AI knights keep the 4-block
        // climax; PuppetNPC pushes its own (3) every tick. Stacks still cap at GuardPressureMaxBlocks.
        public int GuardPressureFinisherBlocks = GuardPressureMaxBlocks;
        public const int GuardPressureFirstDecayTicks = 480;
        public const int GuardPressureStackDecayTicks = 240;
        public int BlockedRecently;
        public int BlockedDamageRecently;
        public int BlockedRecentlyByPlayer = -1;
        public int BlockedRecentlyDecayTimer;

        public void RegisterBlockedAttack(NPC npc, int playerIndex, int blockedDamage, bool perfectParry)
        {
            // A perfect parry is the player's successful counterplay, so it must not feed the anti-turtle ramp.
            if (Main.netMode == NetmodeID.MultiplayerClient || perfectParry
                || playerIndex < 0 || playerIndex >= Main.maxPlayers || !Main.player[playerIndex].active)
            {
                return;
            }

            // Keep one pressure target per enemy. A different player's block starts their own sequence instead of
            // inheriting a nearly-complete ramp built against somebody else.
            if (BlockedRecentlyByPlayer != playerIndex)
            {
                BlockedRecently = 0;
                BlockedDamageRecently = 0;
                BlockedRecentlyByPlayer = playerIndex;
            }

            BlockedRecently = Math.Min(GuardPressureMaxBlocks, BlockedRecently + 1);
            BlockedDamageRecently = (int)Math.Min(1000000L, (long)BlockedDamageRecently + Math.Max(0, blockedDamage));
            // Every new block restores the full grace period. If the defender disengages from blocking after that,
            // pressure bleeds away one stack at a time rather than forgetting the entire exchange at once.
            BlockedRecentlyDecayTimer = GuardPressureFirstDecayTicks;
            npc.netUpdate = true;
        }

        private void DecayGuardPressureStack(NPC npc)
        {
            if (BlockedRecently <= 1)
            {
                ClearGuardPressure(npc);
                return;
            }

            int previousStacks = BlockedRecently;
            BlockedRecently--;
            // Individual blocked-damage samples are not stored, so decay the aggregate proportionally with the
            // stack count. This keeps the dormant telemetry representative if it is used for tuning later.
            BlockedDamageRecently = (int)((long)BlockedDamageRecently * BlockedRecently / previousStacks);
            BlockedRecentlyDecayTimer = GuardPressureStackDecayTicks;
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                npc.netUpdate = true;
            }
        }

        private void ClearGuardPressure(NPC npc)
        {
            bool hadPressure = BlockedRecently != 0 || BlockedDamageRecently != 0 || BlockedRecentlyByPlayer != -1;
            BlockedRecently = 0;
            BlockedDamageRecently = 0;
            BlockedRecentlyByPlayer = -1;
            BlockedRecentlyDecayTimer = 0;
            if (hadPressure && Main.netMode != NetmodeID.MultiplayerClient)
            {
                npc.netUpdate = true;
            }
        }

        // === Pre-attack jump (global attack variation) ===
        // When an attack COMMITS (hyperarmor begins), optionally launch the enemy upward so the shot — fired later in
        // the committed window — goes off mid-air. Requires attack-phase tagging (it keys off AttackCommitted). The
        // SERVER rolls + applies the launch and netUpdates, so MP stays consistent (clients just receive the velocity).
        // Chance 1f = deterministic (every attack); <1f = a random variation. NOTE: incompatible with CanStopToFire
        // (its stop-to-fire zeroes velocity.Y each tick and cancels the jump) — use on enemies that don't stand to fire.
        public bool CanJumpBeforeAttack = false;
        public float JumpBeforeAttackChance = 0.5f;
        public float JumpBeforeAttackPower = 8f;   // upward launch velocity
        public int JumpBeforeAttackDelay = 10;     // frames after commit before the launch (so it's rising at the shot)
        public bool JumpBeforeAttackRequiresGrounded = true;
        public float JumpBeforeAttackDesperateLifeFraction = 0.5f;
        public bool JumpBeforeAttackVerticalPop = false;
        public bool JumpBeforeAttackMainAttackHop = false;
        public bool JumpBeforeAttackShortForwardHop = false;
        public bool JumpBeforeAttackHighForwardHop = false;
        public bool JumpBeforeAttackOffensiveLeap = false;
        public bool JumpBeforeAttackDashHop = false;
        public bool JumpBeforeAttackDesperateHighHop = false;
        public bool JumpBeforeAttackDesperateSprayHop = false;
        public bool JumpBeforeAttackErraticFinalHover = false;
        // Per-tick veto: an enemy sets this true (in its AI) during attacks that should NOT pre-jump (e.g. a stationary
        // channel like the basilisk magic-ring breath). Checked at the commit edge below. Defaults false each tick.
        public bool SuppressPreAttackJump = false;
        private bool wasAttackCommitted = false;   // rising-edge detector for AttackCommitted
        private int preAttackJumpTimer = -1;        // >0 counting down to the launch; <=0 inactive
        private PreAttackJumpBehavior queuedPreAttackJump = PreAttackJumpBehavior.VerticalPop;
        private static readonly List<PreAttackJumpBehavior> PreAttackJumpPool = new List<PreAttackJumpBehavior>(8);

        // Shared cooldown for the on-hit evasive reaction + wall-pin escape, so an enemy doesn't react every frame of a combo.
        public int FighterEvasionCooldown;
        /// <summary>Client only: a ModNPC hit hook asked for EvasiveOnHit this hit; the hit report sends it to the server.</summary>
        public bool EvasiveOnHitRequested;
        /// <summary>Client only: a shield enemy's hit hook asked to raise its guard this hit, and the hold length it
        /// asked for. The hit report carries both to the server, which does the roll (tsorcRevampAIs.TryOnHitBlock).</summary>
        public bool OnHitBlockRequested;
        public int OnHitBlockRequestTicks;
        /// <summary>Client only: a ModNPC hit hook asked for the legacy FighterOnHit reaction this hit; the hit report
        /// sends it to the server, which runs the rolls and the resulting hop/dash/teleport.</summary>
        public bool FighterOnHitRequested;
        /// <summary>Client only: a ModNPC asked for its own IHitReactor reaction this hit (see RequestHitReaction).</summary>
        public bool HitReactionRequested;

        // === Evasive on-hit capability flags (see EvasiveProfile + tsorcRevampAIs.EvasiveOnHit) ===
        // Opt-in per enemy in SetDefaults (directly, or via an EvasiveProfile.* bundle). The shared EvasiveOnHit
        // selector builds a weighted pool from whichever of these are set and samples one when the enemy is hit in
        // neutral. Each behavior carries its own melee/ranged/both affinity inside the selector, not here.
        public bool EvasiveRetreatJump;     // hop / leap / high-arc drift away (instant)
        public bool EvasiveRetreatDash;     // low fast dash away (instant)
        public bool EvasiveTeleportAway;    // blink away if CanTeleport, else leap (instant)
        public bool EvasiveLeapForward;     // lunge toward the player to close the gap (instant, ranged-hit counter)
        public bool EvasiveRunningDash;     // flash telegraph → grounded top-speed burst toward the player (sustained)
        public bool EvasiveRetreatAndShoot; // forced-flee back-off, then resume firing (sustained, melee-hit counter)
        public bool EvasiveQuickStep;       // i-frame quick step that passes through the player (sustained)
        public bool EvasiveDodgeRoll;       // rotating i-frame roll with a planned safe landing
        public int EvasiveOnHitChanceDenominator = 4;
        public int EvasiveOnHitCooldownTicks = 45;
        public bool EvasiveBasiliskWalkerCloseBackhop;
        public bool EvasiveBasiliskWalkerFarScrambleHop;
        public bool EvasiveBasiliskShifterCloseBackhop;
        public bool EvasiveBasiliskShifterFarForwardHop;

        // === Sustained evasion state (driven each AI tick by UpdateEvasion; armed by EvasiveOnHit) ===
        // Only RunningDash / RetreatAndShoot live here; QuickStep has its own standing-dash timer, and
        // the instant behaviors don't need state. CurrentEvasion is only meaningful while InSustainedEvasion.
        public bool InSustainedEvasion;
        public EvasiveBehavior CurrentEvasion;
        public int EvasiveTimer;            // ticks left in the current phase
        public bool EvasiveTelegraphing;    // true during a windup/telegraph phase (RunningDash's flash)
        public float EvasiveDashSpeedMult = 2.2f;   // RunningDash: multiplier on top speed during the burst
        public int EvasiveDashTelegraphTicks = 20;  // RunningDash: flash/windup length before the burst
        public int EvasiveDashTicks = 110;          // RunningDash: burst length (~1.8s)
        public int EvasiveRetreatTicks = 80;        // RetreatAndShoot: back-off length (~1.3s)
        public float EvasiveRetreatSpeed = 3.5f;    // RetreatAndShoot: grounded back-off speed (away from player)
        public int QuickStepTimer;          // >0 = mid quick-step: i-frames + passes through player (standing dash, no roll)
        public int QuickStepRecoveryTimer;  // short post-step pause before pursuit resumes
        public int QuickStepDir;            // horizontal direction of the active quick step
        public float QuickStepSpeed = 5f;   // horizontal speed of the quick step
        public int QuickStepTicks = 16;     // quick-step duration
        public int QuickStepRecoveryTicks = 30;   // post-step recovery before attacks/pursuit resume (tunable)
        public float QuickStepForwardRoom = 16f;  // extra px past the player when stepping THROUGH them
        public float QuickStepForwardChance = 0.5f; // chance to cross instead of backstep when a forward landing is reachable
        public int QuickStepMaxForwardTicks = 30;   // longer than the ordinary backstep so a configured flank can start farther away
        // True while a behavior should draw the ghost afterimage trail (quick step, or the running-dash burst).
        public bool EvasiveAfterimagesActive => QuickStepTimer > 0 || (InSustainedEvasion && CurrentEvasion == EvasiveBehavior.RunningDash && !EvasiveTelegraphing);
        // Visual-only, never synced: counts down from EvasiveAfterimageFadeOutTicks once the evasive trail ends,
        // so the trail fades out instead of vanishing the tick the dash or step finishes. Held at the max while active.
        public int EvasiveAfterimageFadeTicks;
        public const int EvasiveAfterimageFadeOutTicks = 24;
        /// <summary>True during any multi-tick evasive action — a parallel to <see cref="InAttack"/> for deference.</summary>
        public bool InEvasion => InSustainedEvasion || QuickStepTimer > 0 || QuickStepRecoveryTimer > 0
            || DodgeTimer > 0 || DodgeRecoveryTimer > 0;
        /// <summary>True during a RetreatAndShoot back-off — seizes the body so the driver can drive the retreat velocity.</summary>
        public bool EvasiveRetreating => InSustainedEvasion && CurrentEvasion == EvasiveBehavior.RetreatAndShoot;

        // AI-tick (NOT on-hit) capability: jump straight up to dodge an incoming aimed projectile. Split out of the
        // dodgeroll scan (RunFighterCombatTriggers) so a non-rolling enemy can still pre-jump. canDodgeroll already
        // grants the jump option on its own, so Red/Black Knights keep today's roll-or-jump without setting this.
        public bool CanJumpToEvade = false;

        // The enemy's SetDefaults knockBackResist, captured once by BasicAI before any AI tick mutates it. Enemies whose
        // AI zeroes knockBackResist during attacks restore to THIS each tick, so the SetDefaults value (the per-enemy
        // "weight") stays the source of truth that shapes the poise flinch. -1 = not yet captured.
        public float BaseKnockBackResist = -1f;

        #region Poise / Stagger (Dark-Souls-style)
        // Deterministic stagger system (see project_poise_stagger_system).
        //  • Ordinary hits apply a LIGHT flinch knockback (PoiseFlinchFactor) so weapons feel like they connect, and
        //    accumulate poise damage = weapon knockback × PoiseDamageMultiplier (global stagger-rate knob).
        //  • AttackCommitted (post-flash) = hyper-armor: zero knockback, no poise. Windup is NOT committed, so a stagger
        //    there cancels the attack.
        //  • When poise fills → STAGGER: launch + ~2s freeze (movement + attack timer) + cancel windup.
        //  • Anti-stunlock: the break cooldown OUTLASTS the stun, giving a recovery window where the enemy can't be
        //    re-staggered and takes REDUCED (but non-zero) flinch knockback. Escalation stacks on top — each stagger
        //    within a long (~120s) window raises EffectivePoiseMax by 60%, so chained re-staggers get progressively harder.
        // Set PoiseMax > 0 in an enemy's SetDefaults to opt in; PoiseMax <= 0 keeps vanilla knockback behaviour.
        public float PoiseMax = 0f;               // per-enemy lever; <=0 disables the whole system for that NPC
        public float Poise = 0f;                  // current accumulated poise damage (0 → EffectivePoiseMax)
        public int StaggerTimer = 0;              // >0 = currently staggered (frozen; bar shows full + flashes)
        public int PoiseBreakCooldown = 0;        // >0 = i-frames after a break: zero knockback + immune to poise damage
        public int PoiseRegenDelay = 0;           // ticks remaining before accumulated poise starts decaying
        public float StaggerKnockback = 6f;       // horizontal launch magnitude applied on a poise break
        public float PoiseFlinchFactor = 0.4f;    // fraction of normal knockback applied on ordinary (non-breaking) hits
        public float PoiseCooldownFlinchFactor = 0.5f; // extra multiplier on flinch during the post-stagger recovery window (still registers, just sturdier)
        // GLOBAL stagger-rate knob: poise damage per hit = weapon knockback × this. Lower = more hits to stagger across
        // ALL enemies (doesn't touch flinch). Tune this rather than re-editing every PoiseMax.
        public static float PoiseDamageMultiplier = 0.5f;
        public bool PoiseStaggerResetsAI = false; // opt-in: a stagger sets ai[1]=60/ai[2]=-100 (cancels a windup attack)
        // Set true per-tick by an enemy holding a directional block (shield up). A FRONT hit then builds reduced poise
        // (ShieldGuardPoiseMult); backstabs are unaffected. The matching damage reduction lives in the enemy's own
        // front-facing ModifyHitBy block. The enemy re-sets this each frame, so it self-clears when not guarding.
        public bool ShieldGuarding = false;
        public const float ShieldGuardPoiseMult = 0.5f; // front hits build half poise while guarding

        // Set true per-tick by a puppet actively drinking Estus (AttackPhase.Healing). While active, poise
        // bypasses PoiseBreakCooldown and escalation stacks, doubles knockback poise, and adds a rate-limited
        // percentage of base PoiseMax so 0-knockback magic weapons can reliably interrupt the heal.
        public bool EstusDrinking = false;
        public const float EstusDrinkPoiseMult = 2f;
        public const float EstusDrinkFlatPoiseFraction = 0.25f;
        public const int EstusDrinkFlatPoiseCooldownTicks = 15;
        private int estusFlatPoiseCooldown = 0;

        // Reactive shield capability (shared by the shield enemies — HollowSoldier/Spearman + the Lothric knights —
        // configured via ShieldProfile). Layers on TOP of each enemy's own autonomous shield-timer rhythm:
        //  • PreemptiveBlockChance: per-tick roll, when a threat is detected (incoming projectile, or the player within
        //    ShieldThreatRange), to raise the guard BEFORE the hit lands.
        //  • OnHitBlockChance: roll when actually hit to snap the guard up and catch the rest of a combo.
        //  • ShieldedWalkSpeed: > 0 → advance toward the player at this speed while guarding instead of planting.
        // A successful reactive block sets ReactiveBlockTimer; while it is > 0 the enemy holds its guard regardless of
        // its autonomous timer / level gate (decremented centrally in PostAI), so it works against ranged too.
        public float PreemptiveBlockChance = 0f;
        public float OnHitBlockChance = 0f;
        public int ShieldThreatRange = 0;       // px; player within this range counts as a melee threat to guard against
        public float ShieldedWalkSpeed = 0f;    // 0 = plant in place (legacy); > 0 = slow shielded advance
        public int ReactiveBlockTimer = 0;      // > 0 = forced guard from a reactive block; ticks down in PostAI
        // Tunable durations (ticks). Defaults: ~2s stagger, then the cooldown OUTLASTS it (6s total from trigger → ~4s
        // reduced-flinch + no-re-stagger recovery after the stun).
        public const int DefaultStaggerDurationTicks = 120;
        public const int BossStaggerDurationTicks = 180;   // applied to bosses in SetDefaults unless they set their own
        public int StaggerDurationTicks = DefaultStaggerDurationTicks;
        public int PoiseBreakCooldownTicks = 360;
        // Ticks for a FULL base bar (PoiseMax) to drain once the grace window ends. Drain per tick = PoiseMax / this,
        // capped at PoiseMaxFastDrain.
        // Set per enemy through the PoiseProfiles table; high-poise bosses drain much slower (see HighPoise* below).
        public int PoiseDecayTicks = 240;
        // Share of a hit's poise that a linked worm segment (realLife = this head, no poise bar of its own) passes to this
        // head's bar. 0 = segment hits build no stagger (the default). Set on the head.
        public float SegmentPoiseShare = 0f;
        // Fraction of normal poise a hit still builds while AttackCommitted (hyper-armor). 0 = true hyper-armor, the
        // default. Raise it for a boss whose committed flag exists for its other systems but who should still be
        // staggerable mid-attack (Seath: 0 knockback anyway). Committed hits still take no knockback.
        public float CommittedPoiseFactor = 0f;
        // Opt-in: no flinch knockback at any point of an attack (InAttack: telegraph, committed swing, melee
        // follow-through), while telegraph hits still build full poise. Splits "hyper-armor" into its two halves:
        // the knockback half covers the whole attack, the poise half only CommittedPoiseFactor. Neutral keeps the flinch.
        public bool NoFlinchDuringAttacks = false;
        // True when the enemy drives its own body during a stagger (Seath's crash and limp); skips the generic
        // stagger slide/root in ApplyStaggerMovement.
        public bool StaggerOwnsMovement = false;
        // Escalation ("the enemy learns"): each recent stagger adds a stack (raising the threshold by 60%) and refreshes
        // the window. Stacks reset only after the full window elapses with NO new stagger — so chaining staggers makes
        // each one progressively much harder over a long fight.
        public int PoiseEscalationStacks = 0;
        public int PoiseEscalationTimer = 0;       // ticks until stacks reset
        public const int PoiseEscalationMaxStacks = 8;        // up to +480% threshold (×5.8) for a much-staggered enemy
        public const float PoiseEscalationPerStack = 0.6f;    // +60% EffectivePoiseMax per stack
        public const int PoiseEscalationDurationTicks = 7200; // ~120s window (refreshed by each stagger)
        // Set in ModifyHitBy*, consumed in OnHitBy*: did the pre-strike calc decide this hit breaks poise?
        internal bool PoiseWillBreakThisHit = false;
        private float staggerSlideVelocity = 0f;  // horizontal knockback slide held across the stun
        private Vector2 staggerDriftVelocity;      // floating bosses: momentum carried (and bled off) across the stun
        private bool ghostKnockbackRestorePending = false;
        private float ghostKnockbackRestoreValue = 0f;

        /// <summary>PoiseMax scaled up by current escalation stacks — the actual threshold a hit must cross.</summary>
        public float EffectivePoiseMax => PoiseMax * (1f + PoiseEscalationPerStack * PoiseEscalationStacks);

        /// <summary>True when the poise bar should be drawn (and the stamina bar suppressed).</summary>
        public bool PoiseBarVisible => PoiseMax > 0f && (Poise > 0f || StaggerTimer > 0 || PoiseBreakCooldown > 0);

        private bool IsMagicKnockbackGhost(NPC npc)
            => HasGhostAfterimages && (npc.knockBackResist <= 0f || ghostKnockbackRestorePending);

        private bool IsPhysicalGhost(NPC npc)
            => HasGhostAfterimages && npc.knockBackResist <= 0f;

        // Shared with SkeletonPuppet's magic killing blow, so the two rules stay one rule.
        internal static bool HasMagicWeaponBuff(Player player)
            => player.HasBuff(ModContent.BuffType<Buffs.MagicWeapon>())
            || player.HasBuff(ModContent.BuffType<Buffs.GreatMagicWeapon>())
            || player.HasBuff(ModContent.BuffType<Buffs.CrystalMagicWeapon>());

        private bool ShouldMagicKnockbackGhost(NPC npc, Player player, Item item)
            => IsMagicKnockbackGhost(npc)
            && (item.CountsAsClass(DamageClass.Magic)
                || (item.CountsAsClass(DamageClass.Melee) && HasMagicWeaponBuff(player)));

        // Melee projectiles (flails, thrown or shot blades) count while their owner has a Magic Weapon buff, the same
        // rule as a melee swing. Owner 255 is the server/world, which never carries the buff.
        private bool ShouldMagicKnockbackGhost(NPC npc, Projectile projectile)
        {
            if (!IsMagicKnockbackGhost(npc))
            {
                return false;
            }

            if (projectile.DamageType == DamageClass.Magic)
            {
                return true;
            }

            bool ownedByPlayer = projectile.friendly && projectile.owner >= 0 && projectile.owner < Main.maxPlayers;
            if (!ownedByPlayer || !projectile.CountsAsClass(DamageClass.Melee))
            {
                return false;
            }

            Player owner = Main.player[projectile.owner];
            return owner.active && HasMagicWeaponBuff(owner);
        }

        private void EnableMagicGhostPoise(NPC npc)
        {
            if (PoiseMax <= 0f && !PoiseExcluded.Contains(npc.type))
            {
                PoiseMax = GhostMagicPoiseMax;
            }

            if (!ghostKnockbackRestorePending)
            {
                ghostKnockbackRestoreValue = npc.knockBackResist;
                ghostKnockbackRestorePending = true;
            }

            npc.knockBackResist = GhostMagicKnockbackResist;
        }

        private void RestoreMagicGhostKnockback(NPC npc)
        {
            if (!ghostKnockbackRestorePending)
            {
                return;
            }

            npc.knockBackResist = ghostKnockbackRestoreValue;
            ghostKnockbackRestorePending = false;
        }

        /// <summary>Magic flinch for the pass-through-walls ghosts: a manual horizontal nudge away from the attacker,
        /// since their magic weapons usually have 0 knockback stat (so the normal multiplicative flinch can't move them).
        /// Skipped if this hit already staggered (that launch wins); reduced during the post-stagger recovery window.</summary>
        private void ApplyGhostMagicFlinch(NPC npc, Vector2 sourceCenter)
        {
            // No flinch while staggered (the launch wins) OR during the post-stagger recovery i-frames (white bar = 0
            // knockback, matching ApplyPoiseToKnockback).
            if (StaggerTimer > 0 || PoiseBreakCooldown > 0)
            {
                return;
            }
            float speed = GhostMagicFlinchVelocity;
            int dir = npc.Center.X >= sourceCenter.X ? 1 : -1;
            npc.velocity.X = dir * speed;
            npc.netUpdate = true;
        }

        /// <summary>Central poise tuning table (NPC type → knockback-resist flinch dial + PoiseMax), applied in
        /// SetDefaults. Single source of truth for the rollout — retune here. The Red Knight family configure themselves
        /// in-file; the lore ghosts and anything not listed are left out of the system. See project_poise_stagger_system.</summary>
        public static readonly Dictionary<int, (float knockBackResist, float poiseMax, int decayTicks)> PoiseProfiles = new();
        /// <summary>NPC types kept out of the poise system entirely (no bar, no magic-ghost fallback).</summary>
        public static readonly HashSet<int> PoiseExcluded = new();

        // Drain after a hit, for every enemy: 1s with no drain, 4s at the slow rate, then the fast rate. Each hit that builds
        // stagger restarts it, so built-up stagger survives a slow weapon or a stamina break.
        public const int PoiseGraceTicks = 300;          // 5s after the last poise hit before the fast drain: hold + slow drain
        public const int PoiseHoldTicks = 60;            // the first 1s of that window: no drain at all
        public const float PoiseSlowDrain = 2f / 60f;    // poise per tick for the other 4s (2 per second)

        // The fast drain depends on bar size: ticks for a FULL bar to empty. A big bar takes dozens of hits, so it drains
        // over a longer time. Pass decayTicks to Add<T> to tune one enemy on its own.
        public const float HighPoiseThreshold = 120f;    // PoiseMax at or above this uses the high-poise fast drain
        public const int HighPoiseDecayTicks = 900;      // 15s for a full bar, so bars under 120 drain slower than the cap
        public const int NormalPoiseDecayTicks = 240;    // 4s for a full bar; bars over 32 hit the cap instead
        public const float PoiseMaxFastDrain = 8f / 60f; // cap on the fast drain for every enemy (8 per second)

        public static void PopulatePoiseProfiles()
        {
            PoiseProfiles.Clear();
            PoiseExcluded.Clear();
            // Never staggerable: Serris X is a shielded puzzle phase (9999 defense, life in 1000-chunks), not a poise fight.
            PoiseExcluded.Add(ModContent.NPCType<Bosses.Serris.SerrisX>());
            // Nor its worm form: each hit already takes a 1000-life chunk and triggers an invulnerable speed boost.
            PoiseExcluded.Add(ModContent.NPCType<Bosses.Serris.SerrisHead>());
            static void Add<T>(float kbResist, float poiseMax, int decayTicks = 0) where T : ModNPC
            {
                if (decayTicks <= 0)
                {
                    decayTicks = NormalPoiseDecayTicks;
                    if (poiseMax >= HighPoiseThreshold)
                    {
                        decayTicks = HighPoiseDecayTicks;
                    }
                }
                PoiseProfiles[ModContent.NPCType<T>()] = (kbResist, poiseMax, decayTicks);
            }

            // Bosses
            Add<Bosses.SuperHardMode.Gwyn>(0.15f, 150f); // the final boss — sturdiest poise in the game
            Add<Bosses.Primordial.PrimeGwyn>(0.15f, 150f);
            Add<Bosses.SuperHardMode.Artorias>(0.25f, 120f); // flinch only in neutral (NoFlinchDuringAttacks, set in Artorias.SetDefaults)
            Add<Bosses.SuperHardMode.Witchking>(0.15f, 120f);
            Add<Bosses.SuperHardMode.GrandOccultist.GrandOccultist>(0.15f, 120f); // the one stagger window is Dark Bead Barrage's first 55t
            Add<Bosses.SuperHardMode.Chaos>(0.15f, 120f); // the one stagger window is the Fireball Storm channel's first 66t
            Add<Bosses.SuperHardMode.Seath.SeathTheScalelessHead>(0.15f, 120f); // head owns the bar; body segments feed it at half (SegmentPoiseShare); staggerable mid-attack except Requiem
            Add<Bosses.GreatSerpent.GreatSerpentHead>(0.15f, 150f); // sturdier than the other bosses -- a lot of boss to stagger
            Add<Bosses.SuperHardMode.HellkiteDrake.HellkiteDrake>(0f, 150f); // OnStagger was already written (lands him / forces Recover) but he had no bar
            Add<Bosses.JungleWyvern.JungleWyvernHead>(0f, 90f, HighPoiseDecayTicks); // slow drain: segment hits build it gradually; head owns the bar; segments feed it at half; stagger crashes it to the ground (Seath-style)
            // The Destroyer is vanilla (driven by Bosses.TheDestroyer.TheDestroyer): head owns the bar, hull hits feed it.
            PoiseProfiles[NPCID.TheDestroyer] = (0f, 150f, HighPoiseDecayTicks);
            Add<Bosses.Slogra>(0.4f, 90f);   // kept at its already-tuned 0.4; stagger cancels a dash/leap windup
            Add<Bosses.Gaibon>(0.9f, 60f);   // flyer: reels and sags; a stagger restarts the current volley's charge
            Add<Bosses.SuperHardMode.Blight>(0f, 150f); // flyer: a stagger drops his current spell; no poise once the Cataclysm starts
            Add<Bosses.SuperHardMode.Fiends.FireFiendMarilith>(0f, 150f); // flyer: a stagger ends her current spell; arena heat keeps running
            Add<Bosses.SuperHardMode.DarkCloud>(0f, 150f); // stagger pauses the attack clock; none during the phase change
            Add<Special.LeonhardPhase1>(0.3f, 40f); // early-game duelist: a stagger breaks a dash or firebomb windup
            Add<Runeterra.RuneMage>(0f, 60f); // unfinished fight; no poise before the fight starts
            // Flyers: each reels and sags (BossStagger.FlyerReel); a stagger breaks the attack it was winding up.
            Add<Bosses.Birds.TheHunter>(0f, 120f);  // chokes the breath; no poise while enraged
            Add<Bosses.Birds.TheRage>(0f, 120f);    // smothers a winding breath; no poise while enraged
            Add<Bosses.Birds.TheSorrow>(0f, 120f);  // smothers a gathering breath; no poise while enraged
            Add<Bosses.Triad.Cataluminance>(0f, 120f); // each eye owns its bar; a stagger winds the current move down. None through transform / final stands
            Add<Bosses.Triad.RetinazerV2>(0f, 120f);
            Add<Bosses.Triad.SpazmatismV2>(0f, 120f);
            Add<Bosses.SuperHardMode.Kraken.Kraken>(0f, 150f); // sinks; breaks a charge and a volley mid-spray
            Add<Bosses.WyvernMage.WyvernMage>(0f, 90f); // the spell fizzles and he blinks away soon after recovering
            Add<Bosses.SuperHardMode.GhostWyvernMage.WyvernMageShadow>(0f, 120f);
            Add<Bosses.Pinwheel.Pinwheel>(0f, 60f); // clones share the type (and the bar); a stagger snuffs the current attack
            Add<Bosses.PrimeV2.TheMachine>(0f, 150f); // one meter for the whole machine: hits on any arm feed the core's bar
            // Each Attraidies form owns one boss meter. The linked copies pass their hits through realLife.
            Add<Bosses.Attraidies.DarkShogunMask>(0f, 120f);
            Add<Bosses.Attraidies.DarkDragonMask>(0f, 120f);
            Add<Bosses.Attraidies.Okiku>(0f, 120f);
            Add<Bosses.Attraidies.BrokenOkiku>(0f, 120f);
            Add<Bosses.Attraidies.Attraidies>(0f, 120f);
            Add<Bosses.Attraidies.AttraidiesDuelCopy>(0f, 0f);
            Add<Bosses.Attraidies.AttraidiesFragment>(0f, 0f);

            // Worm dragons: head owns the bar, segments feed it at half; the stagger is a WormStaggerCrash.
            Add<Bosses.WyvernMage.WyvernMageDiscipleHead>(0f, 120f);
            Add<Bosses.SuperHardMode.GhostWyvernMage.GhostDragonHead>(0f, 150f);
            Add<Bosses.Attraidies.ShadowDragonHead>(0f, 120f);
            Add<Invaders.HeroofLumelia>(0.15f, 120f);
            // Heavy giants / demons
            Add<Bosses.Demons.DefiledDemon>(0.15f, 80f);
            Add<Bosses.Demons.OolacileDemon>(0.15f, 80f);
            Add<Bosses.Demons.AncientDemon>(0.15f, 80f);
            Add<Bosses.Gigas.Gigas>(0.15f, 120f); // caster-giant mini-boss: boss-tier poise; its long Wrath of Gold telegraph is the stagger window
            Add<Bosses.Gigas.IceGigas>(0.15f, 120f); // frost terrain-controller mini-boss: boss-tier poise; Absolute Zero's channel is the stagger window
            Add<Bosses.GravelordNito.GravelordNito>(0.15f, 120f); // Skeletron-tier boss: harmless contact body, sword/projectile damage, Death Nova channel is the stagger window
            Add<Bosses.SuperHardMode.Nahdir.Nahdir>(0.15f, 120f); // Native staff caster: poise breaks cancel unreleased rituals.
            Add<Bosses.SuperHardMode.Nahdir.AncientCentipede.AncientCentipede>(0f, 120f); // Large shared skeleton; stagger cancels unreleased attacks. High-poise drain tier.
            Add<Bosses.VesselOfSouls.VesselOfSouls>(0.15f, 120f); // EoC-slot flying eye boss: boss-tier poise; its gravity-well channel (phase 2) will be the stagger window
            Add<Enemies.DemonLordApocalypse>(0.15f, 80f);
            // Big bruisers
            Add<Enemies.Hydra>(0.2f, 60f);
            Add<Enemies.SuperHardMode.FeralBeast>(0.2f, 60f);
            // Elite / heavy knight
            Add<Bosses.Ornsmough.Ornstein>(0.15f, 120f); // phase two swaps to (0.08, 180) in BecomeEmpowered
            Add<Bosses.Ornsmough.Smough>(0.05f, 200f);   // phase two swaps to (0.03, 260)
            Add<Enemies.SuperHardMode.RoyalKnight>(0.15f, 120f); // puppet halberd elite: boss-tier poise; tells are the stagger windows, heavies, leaps and dashes are hyper-armored
            Add<Invaders.Caliche>(0.25f, 80f, HighPoiseDecayTicks); // Artorias model: flinch only in neutral, full poise on tells, a quarter on swings/rush/breath (NoFlinchDuringAttacks + CommittedPoiseFactor, Caliche.SetDefaults); slow high-poise drain
            Add<Enemies.SuperHardMode.CrystalKnight>(0.25f, 45f);
            Add<Invaders.GreatBlackKnight>(0.2f, 80f); // puppet flail mini-boss: the Death Seal channel and the hurl's orbit are the stagger windows
            // Standard fighters
            Add<Enemies.GhostFighter.GhostOfTheForgottenWarrior>(0.3f, 30f);
            Add<Enemies.SkeletonWarrior>(0.3f, 30f); // shield advance halves frontal poise; a stagger strips the shield for good
            Add<Enemies.GhostFighter.GhostOfTheForgottenKnight>(0.3f, 35f);
            Add<Enemies.GhostFighter.GhostOfTheDarkmoonKnight>(0.3f, 55f);
            Add<AttraidiesIllusion>(0.3f, 30f);
            Add<Enemies.BarrowWight>(0.35f, 40f); // ghost swordsman: tells and recovery stay interruptible
            Add<Enemies.SuperHardMode.BarrowWightNemesis>(0.3f, 50f);
            Add<Enemies.Archdeacon>(0.2f, 40f); // Wyvern Fortress caster, 3000 HP in Hardmode: tougher than the Illusion; its tells and Blink are the stagger windows
            Add<Enemies.SuperHardMode.OolacileAcolyte>(0.2f, 40f); // SHM Madness caster: the Archdeacon's poise; tells and the Babbling Spiral channel are the stagger windows
            Add<Enemies.MinotaurMage>(0.3f, 20f); // beefy caster; its Ring of Cinders cast is the stagger window
            Add<Enemies.SuperHardMode.DarkBloodKnight>(0.3f, 35f);
            Add<Enemies.SuperHardMode.DarkrootSentry>(0.3f, 50f);
            Add<Enemies.Basilisk.BasiliskHunter>(0.3f, 35f);
            Add<Enemies.Dworc.DworcAbysswalker>(0.3f, 35f);
            Add<Enemies.SuperHardMode.Elemental>(0.3f, 35f);
            Add<Enemies.SuperHardMode.CorruptedElemental>(0.3f, 35f);
            // Standard+
            Add<Enemies.SuperHardMode.DarkKnight>(0.35f, 30f);
            Add<Enemies.Warlock>(0.35f, 30f);
            Add<Enemies.FireLurker>(0.35f, 30f);
            Add<Enemies.Tonberry>(0.35f, 30f);
            Add<Enemies.QuaraHydromancer>(0.35f, 30f);
            Add<Enemies.QuaraPincher>(0.3f, 60f); // brood-leader bruiser: Brood Call is the interruptible window
            Add<Enemies.QuaraClutchCrab>(0.5f, 18f); // summoned support kiter: fragile, easily staggered
            Add<Enemies.SuperHardMode.CorruptedHornet>(0.5f, 15f); // small SHM flyer: a few hits break the volley tell or the dive rear
            Add<Enemies.SuperHardMode.Mantassin>(0.3f, 20f); // finger sorcerer: 3-4 hits break any cast; every tell is interruptible
            Add<Enemies.SuperHardMode.DarkrootImp>(0.25f, 40f); // flying curse-caster: breaking a windup (ember / orb charge / swoop rear) cancels it
            // Human / skilled
            Add<Enemies.BoneChaplain>(0.4f, 26f);
            Add<Enemies.Necromancer>(0.4f, 26f);
            Add<Enemies.SuperHardMode.ElementalNecromancer>(0.4f, 26f);
            Add<Enemies.SuperHardMode.IceSkeleton>(0.4f, 26f);
            Add<Enemies.Hollow.FirebombHollow>(0.4f, 26f);
            Add<Enemies.Basilisk.BasiliskShifter>(0.4f, 26f);
            // Light / agile
            Add<Enemies.ClericOfSorrow>(0.4f, 26f); // amphibious frost ritual-caster: Necromancer tier; its Communion/Undertow channels are the stagger windows
            Add<Enemies.OolacileCultist>(0.45f, 15f); // pre-HM pyromancer → claw frenzy: the first 40t of every cast and the Recoil Flare tell are the stagger windows
            Add<Enemies.Archer.Assassin>(0.45f, 20f);
            Add<Enemies.TibianAmazon>(0.45f, 20f);
            Add<Enemies.TibianValkyrie>(0.45f, 20f);
            // Lighter / hunters
            Add<Enemies.Basilisk.BasiliskWalker>(0.5f, 18f);
            Add<Enemies.Archer.ManHunter>(0.5f, 18f);
            Add<Enemies.ObsidianGuard>(0.45f, 18f); // Stage-specific poise/knockback is applied by the Guard's synchronized AI.
            Add<Enemies.Archer.RedCloudHunter>(0.5f, 18f);
            // Small
            Add<Enemies.Sandsprog>(0.55f, 15f);
            Add<Enemies.SandsprogMage>(0.55f, 15f);
            // Lightest
            Add<Enemies.Dworc.DworcFleshhunter>(0.6f, 13f);
            Add<Enemies.Dworc.DworcVenomsniper>(0.6f, 13f);
            Add<Enemies.Dunlending>(0.6f, 13f);   // small
            // Light to knock, but higher HP → sturdier to actually stagger
            Add<Enemies.Dworc.DworcAlchemist>(0.6f, 25f);
            Add<Enemies.Dworc.DworcVoodooShaman>(0.6f, 25f);
        }

        /// <summary>Pre-strike: hyper-armor and active stagger take zero vanilla knockback; everything else gets a light
        /// flinch (including the post-stagger cooldown). Also decides (deterministically) whether this hit breaks poise,
        /// so OnHit and the knockback agree.</summary>
        private void ApplyPoiseToKnockback(NPC npc, float poiseDamage, ref NPC.HitModifiers modifiers, Vector2 sourceCenter)
        {
            if (PoiseMax <= 0f)
            {
                return;
            }

            poiseDamage *= PoiseDamageMultiplier; // global stagger-rate knob (affects meter only, not the flinch below)

            // Shield guard: a FRONT block soaks stagger buildup (backstabs unaffected). Keep in sync with HandlePoiseOnHit.
            if (ShieldGuarding && Math.Sign(sourceCenter.X - npc.Center.X) == npc.direction)
            {
                poiseDamage *= ShieldGuardPoiseMult;
            }

            // Drinking Estus overrides the post-stagger immunity window so an active heal is never uninterruptible.
            bool poiseImmune = PoiseBreakCooldown > 0 && !EstusDrinking;

            // ZERO knockback whenever the enemy can't take stagger damage = the white-bar states: hyper-armor
            // (AttackCommitted), already-staggered (manual slide drives it), OR the post-stagger recovery i-frames
            // (PoiseBreakCooldown, unless drinking Estus).
            if (AttackCommitted || StaggerTimer > 0 || poiseImmune)
            {
                modifiers.DisableKnockback();
                PoiseWillBreakThisHit = false;
                return;
            }

            float poiseThreshold = EffectivePoiseMax;
            if (EstusDrinking)
            {
                poiseThreshold = PoiseMax;
                poiseDamage *= EstusDrinkPoiseMult;

                if (estusFlatPoiseCooldown <= 0)
                {
                    poiseDamage += PoiseMax * EstusDrinkFlatPoiseFraction;
                }
            }

            // Neutral / windup / drinking: light flinch so the hit always reads (unless this enemy holds its ground
            // through every attack state; the hit still builds poise either way).
            if (NoFlinchDuringAttacks && InAttack)
            {
                modifiers.DisableKnockback();
            }
            else
            {
                modifiers.Knockback *= PoiseFlinchFactor;
            }
            PoiseWillBreakThisHit = (Poise + poiseDamage) >= poiseThreshold;
        }

        /// <summary>Post-strike: accumulate poise and trigger the stagger if it broke. Source is the attacker's center,
        /// used to pick the knockback direction.</summary>
        private void HandlePoiseOnHit(NPC npc, float poiseDamage, Vector2 sourceCenter)
        {
            if (PoiseMax <= 0f || (AttackCommitted && CommittedPoiseFactor <= 0f))
            {
                PoiseWillBreakThisHit = false;
                return; // hyper-armor: no poise, no knockback
            }

            poiseDamage *= PoiseDamageMultiplier; // global stagger-rate knob — keep in sync with ApplyPoiseToKnockback
            if (AttackCommitted)
            {
                poiseDamage *= CommittedPoiseFactor; // softened hyper-armor (0 returned above)
            }

            // Shield guard: a FRONT block soaks stagger buildup (backstabs unaffected). Mirrors ApplyPoiseToKnockback.
            if (ShieldGuarding && Math.Sign(sourceCenter.X - npc.Center.X) == npc.direction)
            {
                poiseDamage *= ShieldGuardPoiseMult;
            }

            if (StaggerTimer > 0)
            {
                ApplyStaggerImpulse(npc, sourceCenter, 0.5f); // already broken — a lighter follow-up shove
                PoiseWillBreakThisHit = false;
                return;
            }

            bool poiseImmune = PoiseBreakCooldown > 0 && !EstusDrinking;
            if (poiseImmune)
            {
                PoiseWillBreakThisHit = false;
                return; // post-stagger i-frames: immune to further poise damage (anti-stunlock)
            }

            float poiseThreshold = EffectivePoiseMax;
            if (EstusDrinking)
            {
                poiseThreshold = PoiseMax;
                poiseDamage *= EstusDrinkPoiseMult;

                if (estusFlatPoiseCooldown <= 0)
                {
                    poiseDamage += PoiseMax * EstusDrinkFlatPoiseFraction;
                    estusFlatPoiseCooldown = EstusDrinkFlatPoiseCooldownTicks;
                    npc.netUpdate = true;
                }
            }

            Poise += poiseDamage;
            PoiseRegenDelay = PoiseGraceTicks;

            if (PoiseWillBreakThisHit || Poise >= poiseThreshold)
            {
                TriggerStagger(npc, sourceCenter);
            }

            PoiseWillBreakThisHit = false;
        }

        /// <summary>
        /// Riposte: poise damage dealt by a player's perfect parry, as a fraction of the enemy's current poise bar.
        ///
        /// Deliberately IGNORES AttackCommitted (hyper-armor), unlike every other poise source. A parry is by
        /// definition timed against an incoming attack, so the enemy is nearly always mid-commit when it lands —
        /// respecting hyper-armor here would mean parries essentially never staggered anything, which is the exact
        /// opposite of the intent. Anti-stunlock (PoiseBreakCooldown) and the already-staggered case are still
        /// honoured, so a parry can't chain-lock an enemy that's already down.
        /// </summary>
        public void ApplyParryPoise(NPC npc, float poiseFraction, Vector2 sourceCenter)
        {
            if (PoiseMax <= 0f || poiseFraction <= 0f)
            {
                return;
            }
            // A parry resolves on the blocking player's client; poise is server state. tsorcRevamp.HandlePacket calls this
            // again on the server.
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                packet.Write(tsorcPacketID.ReportParryPoise);
                packet.Write((short)npc.whoAmI);
                packet.Write(npc.type);
                packet.Write(poiseFraction);
                packet.WriteVector2(sourceCenter);
                packet.Send();
                return;
            }
            if (PoiseBreakCooldown > 0)
            {
                return; // post-stagger i-frames — same anti-stunlock rule as ordinary hits
            }
            if (StaggerTimer > 0)
            {
                ApplyStaggerImpulse(npc, sourceCenter, 0.5f); // already down: just a shove, no re-break
                return;
            }

            Poise += EffectivePoiseMax * poiseFraction;
            PoiseRegenDelay = PoiseGraceTicks;
            if (Poise >= EffectivePoiseMax)
            {
                TriggerStagger(npc, sourceCenter);
            }
            npc.netUpdate = true;
        }

        /// <summary>One hit's effect on an NPC's AI. Built in OnHitBy* — which run only on the client that dealt the hit, never
        /// on a multiplayer server — and applied by ApplyHitReport: directly in singleplayer, on the server via
        /// tsorcPacketID.ReportNPCHit.</summary>
        public struct NPCHitReport
        {
            public int NPCIndex;
            public int NPCType;
            public int AttackerPlayer;          // not serialized: the server takes it from the sending client
            public bool AppliesPoise;           // false for a physical ghost's non-magic hit
            public float PoiseDamage;           // before PoiseDamageMultiplier / shield guard (HandlePoiseOnHit applies those)
            public Vector2 SourceCenter;
            public int DamageDone;
            public bool MeleeHit;
            public bool FromProjectile;
            public bool FriendlyProjectile;
            public bool CrossedFleeThreshold;   // this hit took it below 1/5 life, judged from the hitter's pre-hit life
            public bool EvasiveOnHitRequested;  // a ModNPC hook called tsorcRevampAIs.EvasiveOnHit for this hit
            public bool OnHitBlockRequested;    // a shield enemy's hook called tsorcRevampAIs.TryOnHitBlock for this hit
            public int OnHitBlockTicks;         // the guard hold that hook asked for (clamped server-side)
            public bool FighterOnHitRequested;  // a ModNPC hook called tsorcRevampAIs.FighterOnHit for this hit
            public bool HitReactionRequested;   // a ModNPC hook asked for its own IHitReactor reaction for this hit

            public void Write(BinaryWriter writer)
            {
                writer.Write((short)NPCIndex);
                writer.Write(NPCType);
                writer.Write(AppliesPoise);
                writer.Write(PoiseDamage);
                writer.WriteVector2(SourceCenter);
                writer.Write(DamageDone);
                writer.Write(MeleeHit);
                writer.Write(FromProjectile);
                writer.Write(FriendlyProjectile);
                writer.Write(CrossedFleeThreshold);
                writer.Write(EvasiveOnHitRequested);
                writer.Write(OnHitBlockRequested);
                writer.Write((short)Math.Clamp(OnHitBlockTicks, 0, short.MaxValue));
                writer.Write(FighterOnHitRequested);
                writer.Write(HitReactionRequested);
            }

            public static NPCHitReport Read(BinaryReader reader)
            {
                NPCHitReport report = new NPCHitReport();
                report.NPCIndex = reader.ReadInt16();
                report.NPCType = reader.ReadInt32();
                report.AppliesPoise = reader.ReadBoolean();
                report.PoiseDamage = reader.ReadSingle();
                report.SourceCenter = reader.ReadVector2();
                report.DamageDone = reader.ReadInt32();
                report.MeleeHit = reader.ReadBoolean();
                report.FromProjectile = reader.ReadBoolean();
                report.FriendlyProjectile = reader.ReadBoolean();
                report.CrossedFleeThreshold = reader.ReadBoolean();
                report.EvasiveOnHitRequested = reader.ReadBoolean();
                report.OnHitBlockRequested = reader.ReadBoolean();
                report.OnHitBlockTicks = reader.ReadInt16();
                report.FighterOnHitRequested = reader.ReadBoolean();
                report.HitReactionRequested = reader.ReadBoolean();
                report.AttackerPlayer = -1;
                return report;
            }
        }

        /// <summary>Run this enemy's own <see cref="IHitReactor"/> reaction where hits are authoritative. Call it from a
        /// ModNPC.OnHitBy* hook in place of reacting there directly: that hook runs only on the attacking client, so on a
        /// client this just flags the request and the hit's report carries it to the server.</summary>
        public void RequestHitReaction(NPC npc, bool melee)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                HitReactionRequested = true;
                return;
            }

            if (npc.ModNPC is IHitReactor reactor)
            {
                reactor.OnServerHit(npc, melee);
            }
        }

        /// <summary>Applies the report where hits are authoritative, or sends it there: locally in singleplayer, to the server
        /// from a multiplayer client. Consumes this hit's EvasiveOnHitRequested flag (set by the ModNPC hook, which tModLoader
        /// runs just before this GlobalNPC hook).</summary>
        private void SubmitHitReport(NPC npc, NPCHitReport report)
        {
            if (npc.ModNPC is Bosses.SuperHardMode.Nahdir.AncientCentipede.AncientCentipedeHurtbox bone
                && bone.Owner is Bosses.SuperHardMode.Nahdir.AncientCentipede.AncientCentipede centipede)
            {
                report.NPCIndex = centipede.NPC.whoAmI;
                report.NPCType = centipede.NPC.type;
                centipede.NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().SubmitHitReport(centipede.NPC, report);
                return;
            }
            // A linked worm segment (realLife -> head) with no poise bar of its own feeds the head's bar at the head's
            // SegmentPoiseShare, so body hits count toward the stagger but less than head hits (Seath).
            if (PoiseMax <= 0f && npc.realLife >= 0 && npc.realLife < Main.maxNPCs && npc.realLife != npc.whoAmI)
            {
                NPC wormHead = Main.npc[npc.realLife];
                tsorcRevampGlobalNPC headGlobal = wormHead.GetGlobalNPC<tsorcRevampGlobalNPC>();
                if (wormHead.active && headGlobal.PoiseMax > 0f && headGlobal.SegmentPoiseShare > 0f)
                {
                    report.NPCIndex = wormHead.whoAmI;
                    report.NPCType = wormHead.type;
                    report.PoiseDamage *= headGlobal.SegmentPoiseShare;
                    headGlobal.SubmitHitReport(wormHead, report);
                    return;
                }
            }
            // The Machine's arms have no bar of their own: a hit on any arm feeds the core's single meter, and breaking it
            // freezes every part at once (TheMachine.PreAI / MachineArmStagger).
            if (PoiseMax <= 0f && Bosses.PrimeV2.TheMachine.ArmHost(npc) is NPC machine)
            {
                report.NPCIndex = machine.whoAmI;
                report.NPCType = machine.type;
                machine.GetGlobalNPC<tsorcRevampGlobalNPC>().SubmitHitReport(machine, report);
                return;
            }
            // A demon's incoming head surface shares the body's poise and hit reaction as well as its health.
            // Route this single report to the owner before consuming the flags set by its ModNPC hit hook.
            if (npc.ModNPC is Bosses.Demons.DemonHeadHurtbox head && head.Owner is Bosses.Demons.DemonBase owner)
            {
                report.NPCIndex = owner.NPC.whoAmI;
                report.NPCType = owner.NPC.type;
                owner.NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().SubmitHitReport(owner.NPC, report);
                return;
            }

            report.EvasiveOnHitRequested = EvasiveOnHitRequested;
            EvasiveOnHitRequested = false;
            report.OnHitBlockRequested = OnHitBlockRequested;
            report.OnHitBlockTicks = OnHitBlockRequestTicks;
            OnHitBlockRequested = false;
            OnHitBlockRequestTicks = 0;
            report.FighterOnHitRequested = FighterOnHitRequested;
            FighterOnHitRequested = false;
            report.HitReactionRequested = HitReactionRequested;
            HitReactionRequested = false;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                ApplyHitReport(npc, report);
                return;
            }

            // The pre-strike break decision is only meaningful to the local HandlePoiseOnHit, which doesn't run here.
            PoiseWillBreakThisHit = false;

            // Town NPCs and critters have no hit reaction on the server.
            if (npc.friendly || npc.townNPC)
            {
                return;
            }

            ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
            packet.Write(tsorcPacketID.ReportNPCHit);
            report.Write(packet);
            packet.Send();
        }

        /// <summary>A hit's effect on the NPC's AI: poise/stagger, puppet hit memory (heal + reactive shield), no-LOS pursuit
        /// boost, beast re-engage, combat-tempo damage, the kite window or ranged-pause interrupt, the cowardice flee roll and
        /// a requested evasion. Returns true when the hit started a stagger or an evasion — short states clients should get
        /// now, not after the netSpam throttle.</summary>
        public bool ApplyHitReport(NPC npc, NPCHitReport report)
        {
            int staggerBefore = StaggerTimer;
            int evasionCooldownBefore = FighterEvasionCooldown;
            bool fleeingBefore = Fleeing;

            if (report.AppliesPoise)
            {
                HandlePoiseOnHit(npc, report.PoiseDamage, report.SourceCenter);
            }
            if (npc.ModNPC is Invaders.PuppetNPC puppet)
            {
                puppet.RegisterHit(report.SourceCenter, report.DamageDone, report.MeleeHit);
            }

            Player attacker = null;
            if (report.AttackerPlayer >= 0 && report.AttackerPlayer < Main.maxPlayers)
            {
                attacker = Main.player[report.AttackerPlayer];
            }
            TriggerNoLosPursuitBoost(npc, attacker);
            RegisterHitForBeast(npc);
            RegisterCombatTempoDamage(npc, report.DamageDone);

            if (report.FromProjectile)
            {
                bool distantProjectileThreat = RegisterKiteThreatFromProjectile(npc, attacker, report.FriendlyProjectile);
                bool breaksRangedPause = report.FriendlyProjectile && (!report.MeleeHit || distantProjectileThreat);
                if (breaksRangedPause)
                {
                    // Preserve the legacy ranged-evasion hand-off flag for non-melee DamageClass hits. A distant
                    // melee-class projectile still breaks the pause so pursuit can begin, but remains a melee hit for
                    // the enemy's separately-authored EvasiveOnHit response.
                    if (!report.MeleeHit)
                    {
                        FighterRangedHitInterruptedPause = FighterPostAttackPauseTimer > 0
                                                         || FighterRangedStandShotsRemaining > 0;
                    }
                    FighterPostAttackPauseTimer = 0;
                    FighterRangedStandShotsRemaining = 0;
                }
            }
            else
            {
                RegisterKiteThreatFromItem(npc, attacker);
            }

            // If this hit took it below 1/5th health, roll a chance to flee based on its Cowardice trait.
            if (report.CrossedFleeThreshold && !npc.boss && Main.rand.NextFloat() < Cowardice)
            {
                Fleeing = true;
            }

            // Legacy fighter reaction (hop back, dash away, blink). Its hook runs on the attacker's machine only, and
            // its teleport helpers are server-gated internally, so before this routing it never ran at all in MP.
            if (report.FighterOnHitRequested)
            {
                tsorcRevampAIs.FighterOnHit(npc, report.MeleeHit);
            }

            // The enemy's own bespoke reaction, in the same order its hit hook used: FighterOnHit first, then its own.
            if (report.HitReactionRequested && npc.ModNPC is IHitReactor reactor)
            {
                reactor.OnServerHit(npc, report.MeleeHit);
            }

            // Shield enemies roll the guard first and only evade if it failed — that order lives in their hit hooks
            // ("if (!TryOnHitBlock(...)) EvasiveOnHit(...)", see LothricKnight.OnHitByItem). On a client both requests
            // ride the same report, so the precedence has to be reproduced here instead.
            bool blockedThisHit = false;
            if (report.OnHitBlockRequested)
            {
                blockedThisHit = tsorcRevampAIs.TryOnHitBlock(npc, this, report.MeleeHit, report.OnHitBlockTicks);
            }

            if (report.EvasiveOnHitRequested && !blockedThisHit)
            {
                tsorcRevampAIs.EvasiveOnHit(npc, report.MeleeHit);
            }

            bool staggerStarted = staggerBefore <= 0 && StaggerTimer > 0;
            bool evasionStarted = FighterEvasionCooldown > evasionCooldownBefore;
            bool fleeStarted = !fleeingBefore && Fleeing; // turning tail changes the whole AI; clients need it at once
            // FighterOnHit and a bespoke reaction both move the body on several branches; flush rather than track each.
            return staggerStarted || evasionStarted || blockedThisHit || fleeStarted
                || report.FighterOnHitRequested || report.HitReactionRequested;
        }

        /// <summary>The stagger handler for an NPC: its ModNPC, or for a vanilla boss driven by a GlobalNPC, that global.</summary>
        internal static IStaggerable StaggerableOf(NPC npc)
        {
            if (npc.ModNPC is IStaggerable staggerable)
            {
                return staggerable;
            }
            if (npc.type == NPCID.TheDestroyer)
            {
                return npc.GetGlobalNPC<Bosses.TheDestroyer.TheDestroyer>();
            }
            return null;
        }

        /// <summary>Enter the staggered state: launch, freeze, cancel a windup attack, and escalate.</summary>
        private void TriggerStagger(NPC npc, Vector2 sourceCenter)
        {
            bool interruptedEstus = EstusDrinking;

            Poise = 0f;
            StaggerTimer = StaggerDurationTicks;
            estusFlatPoiseCooldown = 0;
            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.6f, PitchVariance = 0.15f }, npc.Center); // stagger cue

            // Escalation: add a stack and refresh the (long) window. The rising EffectivePoiseMax is what makes re-staggers
            // progressively harder — the recovery cooldown stays a flat ~recovery window (not stack-scaled, or it'd balloon).
            // Interrupting an Estus drink skips escalation so punishing a heal never bloats normal combat poise.
            if (!interruptedEstus)
            {
                PoiseEscalationStacks = Math.Min(PoiseEscalationStacks + 1, PoiseEscalationMaxStacks);
                PoiseEscalationTimer = PoiseEscalationDurationTicks;
            }

            PoiseBreakCooldown = PoiseBreakCooldownTicks;
            Vector2 movingBefore = npc.velocity;
            ApplyStaggerImpulse(npc, sourceCenter, 1f);
            // Floating bosses keep part of the way they were moving, plus the knock away from the hit.
            staggerDriftVelocity = new Vector2(movingBefore.X * 0.6f + staggerSlideVelocity, movingBefore.Y * 0.6f);
            // Cancel a windup attack. Enemies with bespoke attack STATE (C# flags / custom timer slots) implement
            // IStaggerable to clear exactly their own state; simple ai[1]/ai[2]-timer enemies use PoiseStaggerResetsAI.
            // The interface wins when both are present — it's strictly more capable.
            if (StaggerableOf(npc) is IStaggerable staggerable)
            {
                staggerable.OnStagger(npc); // bespoke-state enemies clear exactly their own attack state
            }
            else
            {
                if (PoiseStaggerResetsAI)
                {
                    npc.ai[1] = 60f;   // simple ai[1]-timer enemies (Red Knight family): cancel a windup attack → neutral
                    npc.ai[2] = -100f;
                }
                // Universal AddAttack reset: the shared projectile system (Dworcs, casters, archers) drives its windup
                // off ProjectileTimer, not ai[1]. Resetting it cancels a telegraphing shot and restarts the cooldown.
                if (AttackList.Count > 0)
                {
                    ProjectileTimer = 0f;
                    AttackTelegraphing = false;
                    AttackCommitted = false;
                    FighterRangedStandShotsRemaining = 0;
                }
            }

            EstusDrinking = false;
            ResetCombatTempoSequence(clearRecovery: true);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit4 with { Pitch = -0.3f, Volume = 0.8f }, npc.Center);
            npc.netUpdate = true;
        }

        // Pre-attack jump driver: on the rising edge of AttackCommitted, roll the jump and schedule the launch a few
        // frames later, so the shot (fired later in the committed window) goes off while the enemy is airborne. Server-
        // only; the launch netUpdates so MP clients receive the velocity. See CanJumpBeforeAttack.
        private void UpdatePreAttackJump(NPC npc)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                wasAttackCommitted = AttackCommitted;
                return;
            }

            if (CanJumpBeforeAttack && AttackCommitted && !wasAttackCommitted && !SuppressPreAttackJump
                && (!JumpBeforeAttackRequiresGrounded || npc.velocity.Y == 0f) && Main.rand.NextFloat() < JumpBeforeAttackChance)
            {
                queuedPreAttackJump = ChoosePreAttackJump(npc);
                preAttackJumpTimer = Math.Max(1, JumpBeforeAttackDelay);
            }
            wasAttackCommitted = AttackCommitted;

            if (preAttackJumpTimer > 0)
            {
                preAttackJumpTimer--;
                if (preAttackJumpTimer == 0)
                {
                    preAttackJumpTimer = -1;
                    // Headroom check: don't launch into a ceiling. Scan up to the full-power apex; if a solid tile is
                    // closer, cap the launch so the apex tucks ~1 tile under it (or skip entirely if there's < 2 tiles —
                    // the attack then just fires grounded). apex(tiles) = power² / (2·gravity·16).
                    ApplyPreAttackJump(npc, queuedPreAttackJump);
                }
            }
        }

        private PreAttackJumpBehavior ChoosePreAttackJump(NPC npc)
        {
            PreAttackJumpPool.Clear();
            bool desperate = npc.life <= npc.lifeMax * JumpBeforeAttackDesperateLifeFraction;

            if (desperate)
            {
                AddPreAttackJump(JumpBeforeAttackDesperateHighHop, PreAttackJumpBehavior.DesperateHighHop);
                AddPreAttackJump(JumpBeforeAttackDesperateSprayHop, PreAttackJumpBehavior.DesperateSprayHop);
                AddPreAttackJump(JumpBeforeAttackErraticFinalHover, PreAttackJumpBehavior.ErraticFinalHover);
            }

            if (PreAttackJumpPool.Count == 0)
            {
                AddPreAttackJump(JumpBeforeAttackVerticalPop, PreAttackJumpBehavior.VerticalPop);
                AddPreAttackJump(JumpBeforeAttackMainAttackHop, PreAttackJumpBehavior.MainAttackHop);
                AddPreAttackJump(JumpBeforeAttackShortForwardHop, PreAttackJumpBehavior.ShortForwardHop);
                AddPreAttackJump(JumpBeforeAttackHighForwardHop, PreAttackJumpBehavior.HighForwardHop);
                AddPreAttackJump(JumpBeforeAttackOffensiveLeap, PreAttackJumpBehavior.OffensiveLeap);
                AddPreAttackJump(JumpBeforeAttackDashHop, PreAttackJumpBehavior.AttackDashHop);
            }

            return PreAttackJumpPool.Count == 0 ? PreAttackJumpBehavior.VerticalPop : PreAttackJumpPool[Main.rand.Next(PreAttackJumpPool.Count)];
        }

        private static void AddPreAttackJump(bool enabled, PreAttackJumpBehavior behavior)
        {
            if (enabled)
            {
                PreAttackJumpPool.Add(behavior);
            }
        }

        private void ApplyPreAttackJump(NPC npc, PreAttackJumpBehavior behavior)
        {
            float velocityY;
            float velocityX = 0f;

            switch (behavior)
            {
                case PreAttackJumpBehavior.ShortForwardHop:
                    velocityY = Main.rand.NextFloat(-4f, -2f);
                    velocityX = npc.direction * Main.rand.NextFloat(1f, 2f);
                    break;
                case PreAttackJumpBehavior.MainAttackHop:
                    velocityY = Main.rand.NextFloat(-10f, -4f);
                    break;
                case PreAttackJumpBehavior.HighForwardHop:
                    velocityY = Main.rand.NextFloat(-10f, -3f);
                    velocityX = npc.direction * Main.rand.NextFloat(1f, 3f);
                    break;
                case PreAttackJumpBehavior.OffensiveLeap:
                    Lighting.AddLight(npc.Center, Color.OrangeRed.ToVector3());
                    if (Main.rand.NextBool(2))
                    {
                        Dust.NewDust(npc.position, npc.width, npc.height, DustID.Torch, npc.velocity.X, npc.velocity.Y);
                    }
                    velocityY = -8f;
                    velocityX = npc.direction * Main.rand.NextFloat(1f, 5f);
                    break;
                case PreAttackJumpBehavior.AttackDashHop:
                    velocityY = Main.rand.NextFloat(-10f, -2f);
                    velocityX = npc.direction * Main.rand.NextFloat(2f, 5f);
                    break;
                case PreAttackJumpBehavior.DesperateHighHop:
                    velocityY = Main.rand.NextFloat(-11f, -4f);
                    velocityX = npc.direction * Main.rand.NextFloat(0f, 1f);
                    break;
                case PreAttackJumpBehavior.DesperateSprayHop:
                    Lighting.AddLight(npc.Center, Color.OrangeRed.ToVector3() * 2f);
                    if (Main.rand.NextBool(2))
                    {
                        int dust = Dust.NewDust(npc.position, npc.width, npc.height, 6, npc.velocity.X - 6f, npc.velocity.Y, 150, Color.OrangeRed);
                        Main.dust[dust].noGravity = true;
                    }
                    velocityY = Main.rand.NextFloat(-7f, -3f);
                    break;
                case PreAttackJumpBehavior.ErraticFinalHover:
                    velocityY = Main.rand.NextFloat(-10f, 3f);
                    break;
                default:
                    velocityY = -JumpBeforeAttackPower;
                    break;
            }

            if (velocityY < 0f)
            {
                velocityY = -CapPreAttackJumpPower(npc, -velocityY);
            }

            if (velocityY != 0f || velocityX != 0f)
            {
                npc.velocity.Y = velocityY;
                npc.velocity.X += velocityX;
                npc.netUpdate = true; // sync the launch to MP clients
            }
        }

        private static float CapPreAttackJumpPower(NPC npc, float requestedPower)
        {
            // Headroom check: don't launch into a ceiling. Scan up to the full-power apex; if a solid tile is
            // closer, cap the launch so the apex tucks about 1 tile under it.
            float gravity = npc.gravity > 0f ? npc.gravity : 0.3f;
            int wantTiles = (int)Math.Ceiling(requestedPower * requestedPower / (2f * gravity * 16f));
            int clearTiles = 0;
            for (int i = 1; i <= wantTiles; i++)
            {
                if (UsefulFunctions.IsTileReallySolid(npc.Center + new Vector2(0f, -npc.height / 2f - i * 16f))) break;
                clearTiles = i;
            }
            if (clearTiles >= wantTiles)
            {
                return requestedPower;
            }
            return clearTiles < 2 ? 0f : (float)Math.Sqrt(2f * gravity * (clearTiles - 1) * 16f);
        }

        private void ApplyStaggerImpulse(NPC npc, Vector2 sourceCenter, float scale)
        {
            if (npc.boss)
            {
                scale *= 0.5f; // bosses shrug off some of the launch
            }
            int dir = npc.Center.X >= sourceCenter.X ? 1 : -1;
            staggerSlideVelocity = dir * StaggerKnockback * scale;
            npc.velocity.X = staggerSlideVelocity; // ApplyStaggerMovement carries/decays it across the stun
            npc.netUpdate = true;
        }

        /// <summary>Per-tick poise bookkeeping (timers, escalation reset, poise decay). Called at the start of PostAI.</summary>
        private void UpdatePoise(NPC npc)
        {
            if (PoiseMax <= 0f)
            {
                return;
            }
            if (StaggerTimer > 0)
            {
                StaggerTimer--;
            }
            if (PoiseBreakCooldown > 0)
            {
                PoiseBreakCooldown--;
            }
            if (estusFlatPoiseCooldown > 0)
            {
                estusFlatPoiseCooldown--;
            }
            if (PoiseEscalationTimer > 0)
            {
                PoiseEscalationTimer--;
                if (PoiseEscalationTimer == 0)
                {
                    PoiseEscalationStacks = 0;
                }
            }
            if (PoiseRegenDelay > 0)
            {
                PoiseRegenDelay--;
                // Hold still for the first second after a hit, then drain slowly until the window ends.
                int ticksSinceHit = PoiseGraceTicks - PoiseRegenDelay;
                float graceDrain = PoiseSlowDrain;
                if (ticksSinceHit <= PoiseHoldTicks)
                {
                    graceDrain = 0f;
                }
                if (Poise > 0f && StaggerTimer <= 0)
                {
                    Poise = Math.Max(0f, Poise - graceDrain);
                }
            }
            else if (Poise > 0f && StaggerTimer <= 0)
            {
                // Full base bar drains in PoiseDecayTicks after the grace window, but never faster than the cap.
                float decayDrain = PoiseMax / Math.Max(1, PoiseDecayTicks);
                decayDrain = Math.Min(decayDrain, PoiseMaxFastDrain);
                Poise -= decayDrain;
                if (Poise < 0f)
                {
                    Poise = 0f;
                }
            }
        }

        /// <summary>While staggered, override the AI's pursuit: hold the enemy in place (sliding from the knockback) and
        /// stop it jumping. Called at the END of PostAI so it wins over the movement the AI set this tick.</summary>
        private void ApplyStaggerMovement(NPC npc)
        {
            if (PoiseMax <= 0f || StaggerTimer <= 0 || StaggerOwnsMovement)
            {
                return;
            }
            if (npc.boss && npc.noGravity && StaggerableOf(npc) == null)
            {
                // Floating boss with no stagger reaction of its own: it loses its lift. Momentum bleeds off along the way
                // it was heading while it sinks,
                // overriding whatever its AI asked for this tick. IStaggerable flyers drive their own reel (BossStagger).
                staggerDriftVelocity *= 0.94f;
                staggerDriftVelocity.Y = Math.Min(staggerDriftVelocity.Y + 0.09f, 2.5f);
                npc.velocity = staggerDriftVelocity;
                return;
            }
            npc.velocity.X = staggerSlideVelocity;
            staggerSlideVelocity *= 0.72f;        // knockback slide bleeds off quickly — a staggered enemy is near-rooted
            if (Math.Abs(staggerSlideVelocity) < 0.1f)
            {
                staggerSlideVelocity = 0f;        // settle fully so it stands stunned rather than drifting
            }
            if (npc.velocity.Y < 0f)
            {
                npc.velocity.Y = 0f;              // cancel any jump the AI tried to start while stunned
            }
        }
        #endregion

        // Vertical jump power ceiling. Default 9f (apex ≈ 8.4 tiles) so a base-stat enemy can clear a
        // typical 6-7 tile ledge: ComputeJumpArc requires apex = rise + 1-tile lip, which for a 6-tile
        // rise needs power ≈ 8.2 — the old default of 8 fell just short and made the jump "infeasible",
        // so default enemies could never be issued a 6-tile climb. Per-enemy SetDefaults still overrides
        // (e.g. Assassin at 10f) for nimbler or heavier jumpers.
        public float MaxJumpPower = 9f;
        // Horizontal momentum added when jumping a gap
        public float MaxJumpBoost = 4f;
        // Optional absolute horizontal navigation-jump cap; zero preserves topSpeed + boost.
        public float MaxNavigationJumpSpeed = 0f;
        // Whether this NPC can perform a mid-air second jump
        public bool CanDoubleJump = false;
        // Tracks whether the double jump has been used this airborne phase (reset on landing)
        public bool UsedDoubleJump = false;
        // Strength of the mid-air second jump
        public float DoubleJumpPower = 6f;
        // Counts consecutive frames the NPC has barely moved while pursuing; the position-immobility
        // anti-stuck uses it to disengage a walled/unreachable chase to the FSM (Search/Patrol/teleport).
        public int StuckTimer = 0;
        public bool CanStopToFire = false;
        // === Ranged kiting (smart positioning) ===
        // When KiteRangeMax > 0, a ranged enemy maintains a preferred DISTANCE BAND from a same-level, visible player
        // instead of pathing into melee. Read by SmartFighter4AI.TryRangedKite. KiteRangeMax <= 0 = off (normal walk-in
        // fighter). Closer than Min → back off; in [Min,Max] → slow drift + fire; farther than Max → let pursuit close in.
        public float KiteRangeMin = 0f;    // tiles
        public float KiteRangeMax = 0f;    // tiles (0 = kiting off)
        public float KiteLooseness = 0.3f; // 0..1 — chance per re-roll window to NOT back off, so melee can sometimes close
        // Flat-ground navigation for large enemies (avoid slopes / narrow ledges where a big sprite hangs off).
        public int MinSurfaceWidth = 0;                        // 0 = off; >=2 = only stand/walk/jump on flat ground that wide
        public bool RequiresFlatGround => MinSurfaceWidth > 0; // read-only; single source of truth is MinSurfaceWidth
        // How many tiles of unevenness the SUPPORT CORE (MinSurfaceWidth tiles) may straddle before a surface is
        // refused — i.e. how steep a slope/step the core can stand on. 2 lets it walk normal hill slopes; 0 = strictly
        // flat. The wider sprite EDGES clip/sink separately (BeastSinkMaxTiles). Only consulted when MinSurfaceWidth
        // > 0, so non-beasts are unaffected.
        public int MaxSurfaceStep = 2;
        // Opt-in navigation owner. Assigned only by Gigas and Ice Gigas; other beasts retain
        // their existing stepping/phasing policy. A future enemy can supply its own instance.
        public GigasTerrainNavigation StableHeavyNavigation;
        // === Large-beast positioning (SF4 beasts only — all gated on RequiresFlatGround) ===
        // A giant should NEVER freeze: when it can't path to the player it falls back to a large preferred band
        // (KiteRangeMin/Max above) and oscillates in/out instead of standing; it bobs out of melee after each touch;
        // and it loses interest (wanders) if it can't reach the player AND hasn't been hit for a while.
        public int FramesSinceHit = 100000;     // ticked in PostAI, reset to 0 on any hit (OnHitByItem/Projectile)
        public bool BeastStale = false;          // gave up to wander (suppresses LOS re-aggro until hit re-engages)
        public int BeastUnreachableFrames = 0;   // frames it has had no path to the player (maintained by SF4 positioner)
        public int BeastContactBackoffTicks = 60;        // post-touch retreat window (anti sprite-center glitch)
        public float BeastRetreatSpeedHit = 4f;          // backpedal speed when freshly hit (px/frame)
        public float BeastRetreatSpeedCalm = 1.2f;       // backpedal/drift speed when not recently hit
        public int BeastStaleWanderTicks = 600;          // ~10s unreachable + unhit → wander off
        // How many tiles wide an obstruction may be for a beast to bull straight through it (Phase 2 phasing).
        public int BeastPhaseMaxWidth = 4;
        // Phase 3 ground-clip: MinSurfaceWidth is now the SUPPORT CORE (the center 2-4 tiles that must be on solid
        // ground); the wider sprite EDGES are allowed to clip into terrain. This is how far (in tiles) the sprite may
        // sink to follow the ground under its full width, so the overhang buries into a slope/hill instead of
        // floating in air. Drawn on top (gfxOffY). ~1/3 of the sprite height is a good ceiling.
        public int BeastSinkMaxTiles = 3;
        // Backwards Walking (Moonwalk) fields
        public bool CanWalkBackwards = false;
        // Frames spent voluntarily halted at a ledge; used to cap ledge-camping.
        public int LedgeHaltTimer = 0;
        // When true, FighterAI will halt at the edge of a significant drop when it already has
        // line of sight to the player.  Disabled by default — only opt in for enemies that are
        // supposed to hold the high ground (e.g. ranged enemies that shouldn't charge off ledges).
        public bool HaltAtLedge = false;
        // When true, the NPC teleports through solid walls it cannot navigate around.
        public bool CanPassThroughWalls = false;
        // Counts ticks the NPC has been grounded and blocked by a wall; triggers teleport at threshold.
        public int GhostWallTimer = 0;
        // Wall-phasing ghosts that prove the target is unreachable spend a short stint drifting away instead
        // of immediately re-fixating on the player's X column.
        public int GhostUnreachableWanderTimer = 0;
        // A Patrol-drifting ghost that pushed into a wall it could not phase through (too thick / solid earth beyond) gave up on
        // the player's column: it wanders for real (RunPatrol) instead of pressing the wall forever. Server-decided + synced.
        // Cleared when the FSM leaves Patrol (re-sighted the player) or on a hit.
        public bool GhostWallGaveUp = false;
        // Consecutive frames the Patrol drift has pushed toward the player with no horizontal movement (the give-up clock).
        public int GhostWallPressFrames = 0;
        // Set each tick the Patrol drift pushes toward the player; PostAI's wall-teleport gate reads and clears it. A body
        // pinned against a wall has its velocity zeroed by collision every frame, so the Lerp in the drift never builds the
        // 0.2 px/tick forward speed the gate otherwise demands, and the teleport silently never fired.
        public bool GhostDriftIntent = false;
        public bool SuppressGhostWallTeleport;
        // Opt-in lever, 0 = off. A player who is VISIBLE but unreachable re-aggros the FSM every frame (LOS inside aggro range
        // forces Pursue), so after SF4's no-path / hard-stuck give-up the enemy just stood at the wall forever. With this set,
        // that give-up goes straight to Patrol (skipping Search: the last-known spot is the unreachable one) and LOS re-aggro is
        // ignored for this many ticks. A hit clears it. UnreachableWanderTimer is the live countdown (synced).
        public int UnreachableWanderTicks = 0;
        public int UnreachableWanderTimer = 0;
        // Set true each frame the NPC runs the mod's custom BasicAI/Fighter/Archer AI. Lets PostAI apply
        // confusion (reversed movement) only to these NPCs — vanilla-AI NPCs already handle Confused themselves,
        // so we must not double-flip them. Consumed (reset) in PostAI.
        public bool RunningCustomFighterAI = false;
        // Teleport visual tuning. Defaults reproduce the current smoke-flash behavior.
        public int TeleportTelegraphTime = 140;
        // Smoke/fire/plague styles normally hold at the destination for 30 ticks before revealing.
        // Fast movers can opt out and snap immediately when their telegraph ends.
        public int TeleportAppearanceDelay = 30;
        // Additional exit/entry mist created when a smoke/fire teleport completes. Zero keeps the
        // queued telegraph mist as the whole visual sequence instead of adding a second cloud pair.
        public int TeleportArrivalMistTime = 60;
        public int TeleportDustType = DustID.Smoke;
        public Color TeleportDustColor = Color.White;
        public float TeleportDustScale = 0.8f;
        public int TeleportDustCount = 20;
        // Throttle tick for the LogFighterNavDebug file logger.
        public int LastNavDebugLogTick = 0;

        // === Patrol/Pursue FSM state (Phase 1 — see tsorcDocs/PatrolPursue_and_NavTier_Removal.md) ===
        // Defaults reproduce a dumb chase-on-sight enemy. Per-enemy levers override in SetDefaults.
        public PursuitState PursuitState = PursuitState.Pursue;
        // Give-up clock: ticks of FAILED pursuit (no LOS AND not progressing toward the player/last-known).
        // Resets on LOS or clear progress. Disengages when it exceeds NavGiveUpTicks. (Replaces BoredTimer.)
        public int DisengageTimer = 0;
        // Last position the NPC had line of sight to the player; target for the Search state.
        public Vector2 LastKnownPlayerPos = Vector2.Zero;

        // === FSM diagnostics (DebugMode logging only; never synced, never read by behavior) ===
        // The nav logs record PursuitState/DisengageTimer at LOG time, which is the END of the frame —
        // long after NavBehavior.UpdateState ran and after any downstream code (SF4's stuck detectors,
        // the beast stale-wander overlay, an enemy's own AI) may have overwritten them. That made it
        // impossible to tell "the FSM decided this" from "the FSM decided X and something clobbered it".
        // These capture the FSM's own entry/exit values plus the last out-of-FSM mutation, so a single
        // log line shows the whole chain: entry -> FSM branch -> exit -> who changed it afterwards.
        public int FsmTick = -1;                    // GameUpdateCount of the last UpdateState call (-1 = never)
        public PursuitState FsmEntryState;          // PursuitState on entering UpdateState
        public int FsmEntryDisengage;               // DisengageTimer on entering UpdateState
        public PursuitState FsmExitState;           // PursuitState UpdateState returned
        public int FsmExitDisengage;                // DisengageTimer UpdateState returned
        public string FsmBranch = "-";              // which UpdateState branch made the call
        public int FsmMutationTick = -1;            // GameUpdateCount of the last ForceDisengage/EnterPatrol
        public string FsmMutationBy = "-";          // caller member + line that did it
        // Generalizes BeastUnreachableFrames to ANY SF4 (NavSearchRadius > 0) enemy: consecutive frames spent
        // Pursuing with no A* plan and unable to engage (maintained by SmartFighter4AI, alongside its own
        // StuckGiveUpFrames give-up counter). Used as the "genuinely can't reach this player" signal for Flee.
        public int UnreachableFrames = 0;
        // === Flee-to-safety state ===
        // Entered when hit while UnreachableFrames shows the attacker is genuinely unreachable (and this NPC
        // can't just blink to them). Runs away from the attacker, gently speeding up, until FleeMaxTiles or a
        // wall/cliff, then settles into a normal Patrol/Wander. Beasts (RequiresFlatGround) keep their own
        // BeastStale stale-wander instead — Flee doesn't apply to them.
        public float FleeOriginX = 0f;
        public int FleeDirection = 0;
        public int FleeElapsedFrames = 0;

        // -- Deterministic intelligence levers --
        // SF4 A* search-window radius in tiles. 0 = no global pathfinding (chase-on-sight + give up);
        // ~16-24 = routes around local dead ends (needs radius >= dead-end depth); 40-50 = solves mazes.
        // Smaller is both dumber and cheaper. NOTE: size != intelligence (size -> clearance, handled automatically).
        public int NavSearchRadius = 0;
        // Patrol re-aggro radius in PIXELS that ignores LOS (a boss "hearing" a nearby player through walls). 0 = off.
        // Still requires a complete A* route, so an unreachable player can't loop give-up -> re-aggro forever.
        public float RouteReaggroRange = 0f;
        // May this enemy climb ropes (SF4 only)? Default OFF — opt-in per enemy. Puppets default it ON.
        // A giant beast grabbing a rope looks wrong, hence default off.
        public bool CanUseRopes = false;
        // DisengageTimer threshold. Short = skittish (gives up fast); long = relentless hunter.
        public int NavGiveUpTicks = 600;
        // When true, on losing LOS the NPC investigates LastKnownPlayerPos (Search) before patrolling.
        public bool RemembersLastKnownPos = false;
        // Optional pursuit leash. While farther than this and continuously failing to close the gap,
        // the NPC abandons Pursue after PursuitFallBehindTicks. Zero disables the leash.
        public float PursuitLeashRange = 0f;
        public int PursuitFallBehindTicks = 0;
        public int PursuitFallBehindTimer = 0;

        // -- Patrol configuration --
        public PatrolMode PatrolMode = PatrolMode.Idle;
        public PatrolAnchorSource PatrolAnchorSource = PatrolAnchorSource.SpawnPoint;
        // Leash radius (tiles) for Pace/Wander around PatrolAnchor.
        public int PatrolRange = 30;
        // SF4 patrol: server chooses reachable destinations when NavSearchRadius > 0, clients follow the
        // selected waypoint. Non-pathing SF4 callers still use the terrain-aware patrol fallback.
        public bool PatrolUsesNavigation = true;
        public bool PatrolDestinationActive;
        public Vector2 PatrolDestination;
        // Validated ledge descent. Kept outside SF4's local plan so it survives long falls and packets.
        public bool NavigationDropActive;
        public Vector2 NavigationDropLaunch;
        public Vector2 NavigationDropTarget;
        public int NavigationDropTicks;
        // Opt-in for animals that should use the patrol mover but still clear ordinary terrain.
        // Most passive NPCs retain the conservative walk-only patrol behaviour.
        public bool PatrolCanTerrainJump = false;
        // Optional per-creature Wander leg override. A max of 0 retains NavBehavior's default timing.
        public int PatrolWanderMinTiles = 0;
        public int PatrolWanderMaxTiles = 0;
        // Negative retains unbiased legacy patrol turns; otherwise choose the player's direction
        // with this probability when a Wander leg completes.
        public float PatrolTargetDirectionBias = -1f;
        // World-space anchor the patrol centres on; set per PatrolAnchorSource.
        public Vector2 PatrolAnchor = Vector2.Zero;
        public bool PatrolAnchorSet = false;

        // -- Patrol working state (managed by NavBehavior) --
        public int PatrolDirection = 0;     // current patrol facing (-1 / +1)
        public int PatrolLegRemaining = 0;  // frames left on the current walking leg before pausing/reconsidering
        public int PatrolIdleTimer = 0;     // sub-timer driving the idle stand/walk routine
        public int PatrolElapsed = 0;       // frames spent in the current Patrol stint (drives Relaxed-teleport delay)
        // Server-side diagnostic label for opt-in terrain patrols. It is never behavior input or synced;
        // it only makes a recorded turn/jump explainable in the Eland debug stream.
        public string PatrolTerrainAction = "none";
        // Brief local route-replan window after the anchorward side proves impassable. Without it,
        // an out-of-leash wander would force that same blocked direction every frame and freeze.
        public int PatrolTerrainRecoveryTimer = 0;
        // Last frame's distance to the pursuit target; drives the FSM "made progress" (closing distance) test.
        public float LastPursuitDist = 0f;
        // Reference position for the position-immobility anti-stuck (robust to wall-bouncing / LOS flicker).
        public Vector2 StuckCheckPos = Vector2.Zero;

        // === Unified teleport (Phase 1 — 4b; see tsorcDocs/PatrolPursue_and_NavTier_Removal.md) ===
        // Merges the legacy `canTeleport` AI param and the WeakTeleport system into one re-acquire-on-give-up
        // blink (reusing TeleportCountdown / QueueTeleport / ExecuteQueuedTeleport for the actual smoke + warp).
        public bool CanTeleport = false;
        // Transient per-frame gate: set by PuppetNPC while holding an active attack so SF4 stuck recovery
        // cannot initiate a teleport mid-swing or mid-pierce. Never persisted or synced.
        public bool SuppressAutoTeleportThisFrame = false;
        // Optional pursuit leash for normal enemies that should not blink after a fleeing player.
        public float TeleportReacquireMaxRange = float.PositiveInfinity;
        // Puppet Aggressive teleporters only: keep blinking back to the target (cooldown-gated, within
        // TeleportReacquireMaxRange) after nav has given up into Search/Patrol. Without it the reacquire needs a
        // Pursue-only give-up clock, so a puppet that gave up stood idle until it despawned. Set in SetDefaults; not synced.
        public bool TeleportReacquiresAfterGiveUp = false;
        public bool CanDodgeroll = false; // mirrors the FighterAI canDodgeroll param; read by the wall-pin escape
        public TeleportStyle TeleportStyle = TeleportStyle.Normal;
        // Normal-style reacquire blink cooldown in ticks. 0 = legacy (blink again the moment it gives up). A ranged
        // enemy whose landing can lose sight during the telegraph needs a gap, or it chains blinks without shooting.
        public int NormalTeleportCooldownTicks = 0;
        // Max distance in tiles from the player that a reacquire blink may land. Ranged enemies set this inside their
        // shot range so a blink never lands somewhere they cannot fire from.
        public int TeleportReacquireRangeTiles = 50;
        // -1 = unlimited (legacy canTeleport). A positive value = limited charges that DO NOT recharge
        // (legacy WeakTeleport = 2). Spent down via TeleportChargesRemaining.
        public int TeleportMaxCharges = -1;
        public int TeleportChargesRemaining = -1; // initialised from TeleportMaxCharges on first AI tick
        public int TeleportCooldownTimer = 0;     // frames until the next blink is allowed (per-style cooldown)
        // RecoveryOnly teleports are rejected beyond this distance so escaping players are not
        // pulled back into combat by a navigation recovery. Zero means no distance cap.
        public float RecoveryTeleportMaxRange = 900f;
        // Bias teleport (and, later, patrol/standoff) destinations toward elevated spots with LOS — for archers
        // and high-ground hunters.
        public bool PrefersHighGround = false;
        // Melee-aggressor teleports: land on the far side of the player from where the NPC is now (a flank), between
        // TeleportFlankMinTiles and TeleportFlankMaxTiles out, instead of a random side at the generic 5-50 tile range.
        // Falls back to either side if the flank side has no valid landing. 0/0 range is unused when the flag is off.
        public bool TeleportFlanksTarget = false;
        public int TeleportFlankMinTiles = 4;
        public int TeleportFlankMaxTiles = 9;
        // Set once TeleportChargesRemaining has been seeded from TeleportMaxCharges (so SetDefaults overrides win).
        public bool TeleportChargesInitialized = false;

        // === Health-scaled top speed ===
        // When HealthScaledSpeedBase >= 0, BasicAI replaces the topSpeed parameter each frame with:
        //   speed = (life/lifeMax) * HealthScaledSpeedMultiplier + HealthScaledSpeedBase
        // The multiplier uses the 0.0–1.0 life fraction (NOT 0–100 integer percent).
        // Negative multiplier → enemy speeds up as it loses HP (most common usage).
        // Example: base=2, multiplier=-1.5 → 0.5 at full HP, 2.0 near death.
        //   (Equivalent to the legacy inline: intPercent(0-100) * -0.015 + 2)
        // HealthScaledSpeedBase = -1 (default) disables the feature; the FighterAI topSpeed param is used as-is.
        public float HealthScaledSpeedBase = -1f;
        public float HealthScaledSpeedMultiplier = -1.5f;

        // Convenience method for enemies not yet on FighterAI that still want the formula.
        public float ComputeHealthScaledSpeed(NPC npc, float fallback) =>
            HealthScaledSpeedBase >= 0
                ? (npc.life / (float)npc.lifeMax) * HealthScaledSpeedMultiplier + HealthScaledSpeedBase
                : fallback;

        // === Standoff distance ===
        // When > 0, PostAI zeroes horizontal velocity while the NPC is grounded, has LOS to its
        // target, and is within this many tiles horizontally.  Use for ranged enemies that should
        // stop advancing once in range rather than walking into the player.
        public int StandoffDistance = 0;

        // === Teleport visual style ===
        public TeleportVisualStyle TeleportVisualStyle = TeleportVisualStyle.Default;
        // Frames remaining before NPC position snaps to TeleportTelegraph (smoke/fire styles only).
        // Set by ExecuteQueuedTeleport from TeleportAppearanceDelay.
        public int TeleportAppearanceTimer = 0;

        // === Ally heal aura ===
        // When true, PostAI has a 1-in-HealAlliesChance chance each frame to restore
        // HealAlliesPercent% of max HP to every enemy NPC within HealAlliesRange tiles.
        public bool CanHealAllies = false;
        public int HealAlliesChance = 500;   // 1-in-N per frame
        public int HealAlliesRange = 50;     // tile radius
        public int HealAlliesPercent = 10;   // % of lifeMax restored per proc

        // === Passive random self-heal ===
        // When true, PostAI has a 1-in-SelfHealChance chance per frame to restore SelfHealAmount HP,
        // capped at lifeMax.  Fires netUpdate so MP clients stay in sync.
        public bool CanSelfHeal = false;
        // HP restored per proc (default 5).
        public int SelfHealAmount = 5;
        // 1-in-N chance per frame to proc (default 360 ≈ once every ~6 seconds — raised from 250 to cut heal
        // frequency ~30% across all self-heal enemies; no enemy overrides this).
        public int SelfHealChance = 360;

        // === Random-flicker invisibility ===
        // When true, PostAI randomly flickers the NPC between visible and nearly-transparent each frame,
        // and snaps it fully visible on hit.  All alpha changes fire netUpdate so MP clients stay in sync.
        public bool CanGoInvisible = false;
        // Target alpha when hidden (0 = opaque, 255 = invisible; ~205-230 = ghost-like but still targetable).
        public int InvisibleAlpha = 210;
        // 1-in-N chance per frame to go invisible (lower = hides more often).
        public int GoInvisibleChance = 100;
        // 1-in-N chance per frame to snap back to fully visible (lower = reappears more often).
        public int GoVisibleChance = 200;
        public InvisibilityStyle InvisibilityStyle = InvisibilityStyle.Random;
        // === Evasive style tuning (only used when InvisibilityStyle == Evasive; see EvasiveProfile.EvasiveCloak) ===
        public float EvasiveCloakChance = 0.3f;        // probability to cloak WHEN a hit/threat triggers it (sneakier enemy = higher)
        public float InvisibleHitRevealChance = 0.7f;  // chance a hit taken while cloaked ends it early
        public int EvasiveThreatRange = 0;             // >0 = also cloak when the player is within this many px (melee approach)
        public int EvasiveCloakDurationTicks = 300;    // how long each cloak lasts (set equal to the cooldown by EvasiveCloak)
        public int EvasiveCloakCooldownTicks = 300;    // downtime after a reveal before it can cloak again (balances easy cloakers)
        private int EvasiveCloakTimer = 0;             // ticks left of the current cloak (server-only)
        private int EvasiveCloakCooldown = 0;          // ticks left of post-reveal downtime (server-only)
        // === Stalker style tuning (only used when InvisibilityStyle == Stalker) ===
        public float StalkerLifeStep = 0.25f;       // fraction of max life lost per cloak: 0.25 = at 75% / 50% / 25% life, so up to 3
        public int StalkerCooldownTicks = 600;      // after it reappears, before a queued threshold can cloak it again
        public int StalkerGlintTicks = 60;          // glint shown for this long after vanishing AND before reappearing
        public int StalkerHiddenTicks = 240;        // fully hidden prowl between the two glints, then it relocates
        public int StalkerFlankMinTiles = 6;        // relocation distance on the player's far side
        public int StalkerFlankMaxTiles = 9;
        public Color StalkerGlintColor = Color.White;
        public int StalkerTimer = 0;                // ticks since this cloak began (synced; clients tick it between syncs)
        private float stalkerNextLifeFraction = -1f; // next life fraction that queues a cloak (server-only; -1 = not set yet)
        private int stalkerPendingCloaks = 0;        // thresholds crossed but not yet used (server-only)
        private int stalkerCooldown = 0;             // server-only
        private bool stalkerWasInvisible = false;    // client-local: last tick's IsInvisible, to catch vanish / reappear once
        public bool IsInvisible = false;
        // Draws the same ghostly afterimage/shimmer used while invisible, without changing alpha or targeting.
        public bool HasGhostAfterimages = false;
        private const int HunterVisionInvisibleAlpha = 50;
        private int InvisibilityRevealTimer = 0;
        private readonly Vector2[] InvisibilityTrailPositions = new Vector2[8];
        private bool InvisibilityTrailInitialized = false;

        public bool needsNetUpdate;
        public float ProjectileTimer;
        public float ProjectileTimerCap
        {
            get
            {
                return CurrentAttack.timerCap;
            }
        }
        public float ProjectileTelegraphStart
        {
            get
            {
                return ProjectileTimerCap - CurrentAttack.telegraphTime;
            }
        }
        public float ArcherAimDirection;
        public Vector2 LockedShotVector;
        public Vector2 LockedShotTargetPosition;
        public int LockedShotFacingDirection;
        public int TeleportCountdown;
        public List<tsorcRevampAIs.ProjectileData> AttackList = new List<tsorcRevampAIs.ProjectileData>();
        public int AttackIndex;
        public int AttackSucceeded = -1;
        public tsorcRevampAIs.ProjectileData CurrentAttack
        {
            get
            {
                return AttackList[AttackIndex];
            }
        }
        public int NextAttackIndex;
        private Vector2 TeleportTelegraphInternal;
        public Vector2 TeleportTelegraph
        {
            get
            {
                return TeleportTelegraphInternal;
            }
            set
            {
                //This lets it automatically trigger a netupdate whenever this variable is set to something new
                needsNetUpdate = true;
                TeleportTelegraphInternal = value;
            }
        }

        //Stores the targeting, tracking, and despawning information for a NPC
        public NPCDespawnHandler DespawnHandler;
        private static HashSet<int> defeatedPillars = new HashSet<int>();

        public override void ResetEffects(NPC npc)
        {
            DarkInferno = false;
            AbyssInferno = false;
            MorgulPoisoning = false;
            WitchkingCurse = false;
            AbyssalSinking = false;
            CrimsonBurn = false;
            ToxicCatDrain = false;
            ResetToxicCatBlobs = false;
            ViruCatDrain = false;
            ResetViruCatBlobs = false;
            BiohazardDrain = false;
            ResetBiohazardBlobs = false;
            ElectrocutedEffect = false;
            ElectrocutedEffect2 = false;
            ElectrocutedEffect3 = false;
            PolarisElectrocutedEffect = false;
            CrescentMoonlight = false;
            PhazonCorruption = false;
            PlaguesmithBuff = false;
            SorrowfulCurse = false;
            Venomized = false;
            Electrified = false;
            Irradiated = false;
            IrradiatedByShroom = false;
            markedByCrystalNunchaku = false;
            markedByDetonationSignal = false;
            markedByDominatrix = false;
            markedBySerpentsTailLash = false;
            markedByUhlansSiegebow = false;
            if (uhlansSiegebowPopCooldown > 0)
            {
                uhlansSiegebowPopCooldown--;
            }
            markedByDragoonLash = false;
            markedBySupremeDragoonLash = false;
            markedByEnchantedWhip = false;
            markedByNightsCracker = false;
            markedByPolarisLeash = false;
            markedByPyrosulfate = false;
            markedByPyromethane = false;
            markedBySearingLash = false;
            markedByTerraFall = false;
            markedByTerraFallShard = false;
            markedByUrumi = false;
            markedByLeatherWhip = false;
            markedBySnapthorn = false;
            markedBySpinalTap = false;
            markedByFirecracker = false;
            markedByCoolWhip = false;
            markedByDurendal = false;
            markedByMorningStar = false;
            markedByDarkHarvest = false;
            markedByKaleidoscope = false;
            Insane = false;
        }

        public override bool PreAI(NPC npc)
        {
            if (needsNetUpdate)
            {
                needsNetUpdate = false;
                npc.netUpdate = true;
            }

            if (ScriptedEventEnemySpawnGrace > 0 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                ScriptedEventEnemySpawnGrace--;
                if (ScriptedEventEnemySpawnGrace == 0)
                {
                    // The grace period pinned timeLeft; restore a normal lifetime before releasing it.
                    npc.timeLeft = Math.Min(npc.timeLeft, 750);
                }
            }

            if (PinsScriptedEventNPC(npc))
            {
                npc.timeLeft = int.MaxValue;
            }

            return base.PreAI(npc);
        }

        public override bool CheckActive(NPC npc)
        {
            if (PinsScriptedEventNPC(npc))
            {
                return false;
            }
            return base.CheckActive(npc);
        }

        private bool PinsScriptedEventNPC(NPC npc)
        {
            return !AllowDynamicEventNaturalDespawn && ScriptedEventOwner != null
                && (ScriptedEventEnemySpawnGrace > 0
                    || (npc.boss && !string.IsNullOrEmpty(ScriptedEventOwner.DynamicEventID)));
        }

        private void UpdateInvisibility(NPC npc)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (InvisibilityStyle == InvisibilityStyle.Stalker)
                {
                    // Owns its hit handling: ordinary hits never reveal it (only a poise break does).
                    UpdateStalkerInvisibility(npc);
                }
                else if (npc.justHit && InvisibilityStyle != InvisibilityStyle.Evasive)
                {
                    // Random/Predator: any hit snaps fully visible. Evasive owns its own hit handling (a hit is a
                    // cloak TRIGGER when visible, and only a CHANCE to reveal when already cloaked) — see below.
                    if (InvisibilityStyle == InvisibilityStyle.Predator)
                    {
                        InvisibilityRevealTimer = 90;
                    }
                    SetInvisible(npc, false);
                }
                else if (InvisibilityStyle == InvisibilityStyle.Predator && InvisibilityRevealTimer > 0)
                {
                    InvisibilityRevealTimer--;
                    SetInvisible(npc, false);
                }
                else if (InvisibilityStyle == InvisibilityStyle.Predator)
                {
                    SetInvisible(npc, ShouldPredatorBeInvisible(npc));
                }
                else if (InvisibilityStyle == InvisibilityStyle.Evasive)
                {
                    UpdateEvasiveInvisibility(npc);
                }
                else if (Main.rand.NextBool(GoVisibleChance))
                {
                    SetInvisible(npc, false);
                }
                else if (Main.rand.NextBool(GoInvisibleChance))
                {
                    SetInvisible(npc, true);
                }
                else
                {
                    ApplyInvisibilityAlpha(npc, false);
                }
            }
            else
            {
                if (InvisibilityStyle == InvisibilityStyle.Stalker && IsInvisible)
                {
                    StalkerTimer++;
                }
                ApplyInvisibilityAlpha(npc, false);
            }

            if (InvisibilityStyle == InvisibilityStyle.Stalker)
            {
                DrawStalkerGlint(npc);
            }
        }

        // Stalker (server): queue a cloak each time life falls past the next StalkerLifeStep mark; spend one when off cooldown
        // and not mid-attack. While cloaked: hidden for StalkerGlintTicks + StalkerHiddenTicks, then relocate to the player's
        // far side, glint StalkerGlintTicks there, reappear. Hits deal 1 hidden damage but build poise, and a poise break
        // rips the cloak off at once (ModifyHitBy*).
        private void UpdateStalkerInvisibility(NPC npc)
        {
            if (stalkerNextLifeFraction < 0f)
            {
                stalkerNextLifeFraction = 1f - StalkerLifeStep;
            }
            while (stalkerNextLifeFraction > 0f && npc.life <= npc.lifeMax * stalkerNextLifeFraction)
            {
                stalkerPendingCloaks++;
                stalkerNextLifeFraction -= StalkerLifeStep;
            }

            if (!IsInvisible)
            {
                if (stalkerCooldown > 0)
                {
                    stalkerCooldown--;
                }

                bool canCloak = stalkerPendingCloaks > 0 && stalkerCooldown == 0 && StaggerTimer == 0 && !InAttack;
                if (canCloak)
                {
                    stalkerPendingCloaks--;
                    StalkerTimer = 0;
                    SetInvisible(npc, true);
                    RequestNetworkSnapshot();
                }
                else
                {
                    ApplyInvisibilityAlpha(npc, false);
                }
                return;
            }

            StalkerTimer++;
            int relocateTick = StalkerGlintTicks + StalkerHiddenTicks;
            int revealTick = relocateTick + StalkerGlintTicks;

            if (StaggerTimer > 0 || StalkerTimer >= revealTick)
            {
                StalkerTimer = 0;
                SetInvisible(npc, false);
                stalkerCooldown = StalkerCooldownTicks;
                RequestNetworkSnapshot();
                return;
            }

            if (StalkerTimer == relocateTick && npc.HasValidTarget)
            {
                // Borrow the teleport finder's flank mode (far side of the player, StalkerFlank tiles out, line of sight),
                // then put the NPC's own teleport settings back. No spot found = it reappears where it is.
                bool savedFlanks = TeleportFlanksTarget;
                int savedFlankMin = TeleportFlankMinTiles;
                int savedFlankMax = TeleportFlankMaxTiles;
                TeleportFlanksTarget = true;
                TeleportFlankMinTiles = StalkerFlankMinTiles;
                TeleportFlankMaxTiles = StalkerFlankMaxTiles;
                Vector2? flankSpot = tsorcRevampAIs.GenerateTeleportPosition(npc, StalkerFlankMaxTiles + 4, true, false, StalkerFlankMinTiles);
                TeleportFlanksTarget = savedFlanks;
                TeleportFlankMinTiles = savedFlankMin;
                TeleportFlankMaxTiles = savedFlankMax;

                if (flankSpot.HasValue)
                {
                    npc.Center = flankSpot.Value;
                    npc.velocity = Vector2.Zero;
                    RequestNetworkSnapshot();
                }
            }
            ApplyInvisibilityAlpha(npc, false);
        }

        // Stalker glints (every machine but a server): a puff where it vanishes, a pinprick glint through its first and last
        // StalkerGlintTicks (the only tells while hidden), and a burst as it reappears.
        private void DrawStalkerGlint(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }

            bool vanished = IsInvisible && !stalkerWasInvisible;
            bool reappeared = !IsInvisible && stalkerWasInvisible;
            stalkerWasInvisible = IsInvisible;

            if (vanished)
            {
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.5f, Pitch = -0.4f }, npc.Center);
                for (int i = 0; i < 24; i++)
                {
                    Dust puff = Dust.NewDustPerfect(npc.Center + Main.rand.NextVector2Circular(npc.width, npc.height * 0.5f),
                        DustID.TintableDustLighted, Main.rand.NextVector2Circular(1.5f, 1.5f), 60, StalkerGlintColor, 0.9f);
                    puff.noGravity = true;
                }
            }

            int relocateTick = StalkerGlintTicks + StalkerHiddenTicks;
            bool fadingGlint = StalkerTimer <= StalkerGlintTicks;
            bool arrivingGlint = StalkerTimer > relocateTick;
            if (IsInvisible && (fadingGlint || arrivingGlint) && Main.GameUpdateCount % 4 == 0)
            {
                Dust glint = Dust.NewDustPerfect(npc.Center + new Vector2(0f, -npc.height * 0.25f) + Main.rand.NextVector2Circular(4f, 4f),
                    DustID.TintableDustLighted, Vector2.Zero, 40, StalkerGlintColor, 0.75f);
                glint.noGravity = true;
            }

            if (reappeared)
            {
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.6f, Pitch = 0.2f }, npc.Center);
                for (int i = 0; i < 30; i++)
                {
                    Dust burst = Dust.NewDustPerfect(npc.Center, DustID.TintableDustLighted,
                        Main.rand.NextVector2CircularEdge(3.5f, 3.5f), 40, StalkerGlintColor, 0.9f);
                    burst.noGravity = true;
                }
            }
        }

        private void SetInvisible(NPC npc, bool invisible)
        {
            if (IsInvisible != invisible)
            {
                IsInvisible = invisible;
                npc.netUpdate = true;
            }

            ApplyInvisibilityAlpha(npc, true);
        }

        private void ApplyInvisibilityAlpha(NPC npc, bool syncAlphaChanges)
        {
            int targetAlpha = IsInvisible ? (LocalPlayerRevealsInvisibleNPCs() ? HunterVisionInvisibleAlpha : InvisibleAlpha) : 0;

            if (npc.alpha != targetAlpha)
            {
                npc.alpha = targetAlpha;
                if (syncAlphaChanges)
                {
                    npc.netUpdate = true;
                }
            }
        }

        private bool LocalPlayerRevealsInvisibleNPCs()
        {
            if (Main.netMode == NetmodeID.Server)
            {
                return false;
            }

            Player player = Main.LocalPlayer;
            return player != null && player.active && !player.dead && (player.detectCreature || player.HasBuff(BuffID.Hunter));
        }

        private bool ShouldPredatorBeInvisible(NPC npc)
        {
            if (IsUsingAttackTell())
            {
                return false;
            }

            return Math.Abs(npc.velocity.X) > 0.25f || Math.Abs(npc.velocity.Y) > 0.25f;
        }

        // Evasive style: cloak is a reaction to danger, not an ambient flicker. Runs only when not justHit-handled
        // above (which it isn't, since Evasive is excluded there) — this method handles hits itself.
        //  • Cloaked: count the guaranteed-cloak floor down; a hit rolls InvisibleHitRevealChance to drop the cloak,
        //    and once past the floor GoVisibleChance is the per-frame reveal roll (so it tunes cloak duration).
        //  • Visible: a hit OR a nearby threat rolls GoInvisibleChance to cloak (and arms the floor).
        private void UpdateEvasiveInvisibility(NPC npc)
        {
            if (IsInvisible)
            {
                if (EvasiveCloakTimer > 0)
                {
                    EvasiveCloakTimer--;
                }

                // A poise break always rips the cloak off (the two systems talk via the shared StaggerTimer). An
                // ordinary hit only has a chance — and higher-tier cloakers (see EvasiveCloak) resist it more.
                bool staggerReveal = StaggerTimer > 0;
                bool hitReveal = npc.justHit && Main.rand.NextFloat() < InvisibleHitRevealChance;
                if (staggerReveal || hitReveal || EvasiveCloakTimer == 0) // staggered, shot out early, or full duration elapsed
                {
                    SetInvisible(npc, false);
                    EvasiveCloakCooldown = EvasiveCloakCooldownTicks; // downtime before it can cloak again
                }
                else
                {
                    ApplyInvisibilityAlpha(npc, false);
                }
            }
            else
            {
                if (EvasiveCloakCooldown > 0)
                {
                    EvasiveCloakCooldown--;
                }

                bool triggered = (npc.justHit || EvasiveThreatNearby(npc)) && EvasiveCloakCooldown == 0;
                if (triggered && Main.rand.NextFloat() < EvasiveCloakChance)
                {
                    SetInvisible(npc, true);
                    EvasiveCloakTimer = EvasiveCloakDurationTicks;
                }
                else
                {
                    ApplyInvisibilityAlpha(npc, false);
                }
            }
        }

        // A friendly projectile heading roughly at this NPC, OR (when EvasiveThreatRange > 0) the target player within
        // that range. Mirrors the incoming-projectile predicate used by the dodge/jump-to-evade scan.
        private bool EvasiveThreatNearby(NPC npc)
        {
            if (EvasiveThreatRange > 0 && npc.HasValidTarget &&
                npc.DistanceSQ(Main.player[npc.target].Center) < EvasiveThreatRange * EvasiveThreatRange)
            {
                return true;
            }

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile proj = Main.projectile[i];
                if (proj.active && proj.friendly && proj.damage > 0 && proj.DistanceSQ(npc.Center) < 40000 &&
                    UsefulFunctions.CompareAngles(proj.velocity, UsefulFunctions.Aim(proj.Center, npc.Center, 1)) < 0.3f)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsUsingAttackTell()
        {
            // Bespoke state machines (Mantassin, the Gigas-Method enemies) flag their windups and releases here rather than
            // through AttackList, so a Predator cloak must read these too or it stays invisible through its own tell.
            if (AttackTelegraphing || AttackCommitted)
            {
                return true;
            }

            if (ArcherAimDirection != 0f || FighterRangedStandShotsRemaining > 0 || TeleportCountdown > 0 || TeleportAppearanceTimer > 0)
            {
                return true;
            }

            if (AttackList.Count > 0 && AttackIndex >= 0 && AttackIndex < AttackList.Count)
            {
                int telegraphStart = Math.Max(0, CurrentAttack.timerCap - 24);
                return ProjectileTimer >= telegraphStart;
            }

            return false;
        }

        private void UpdateInvisibilityTrail(NPC npc)
        {
            if (!InvisibilityTrailInitialized)
            {
                for (int i = 0; i < InvisibilityTrailPositions.Length; i++)
                {
                    InvisibilityTrailPositions[i] = npc.Center;
                }
                InvisibilityTrailInitialized = true;
                return;
            }

            if (Vector2.DistanceSquared(InvisibilityTrailPositions[0], npc.Center) < 4f)
            {
                return;
            }

            for (int i = InvisibilityTrailPositions.Length - 1; i > 0; i--)
            {
                InvisibilityTrailPositions[i] = InvisibilityTrailPositions[i - 1];
            }
            InvisibilityTrailPositions[0] = npc.Center;
        }

        public override void PostAI(NPC npc)
        {
            // Anti-despawn for dynamic-event NPCs. Some enemies (e.g. dungeon BoneThrowingSkeleton variants placed
            // outside the dungeon) set active=false directly the tick they spawn — neither CheckActive nor a timeLeft
            // pin stops that. PostAI runs after the vanilla AI, so revive them here as long as they're still alive
            // (life > 0). A player kill drops life to 0, so we never resurrect something that was legitimately killed.
            // Without this, one self-despawning NPC fails the event's all-or-nothing alive check and tears it down.
            // EXCLUDED: SelfDeactivatingNPCs (Marilith/Prime intros, Gwyn vision, portals, etc.) deliberately set
            // active=false mid-AI to transform into the real boss or vanish — reviving them here would fight that
            // and break the whole encounter (this broke TheMachine/Marilith when the blanket revival first shipped).
            if (!DespawnedByHandler && PinsScriptedEventNPC(npc) && !npc.active && npc.life > 0
                && !tsorcRevamp.SelfDeactivatingNPCs.Contains(npc.type))
            {
                npc.active = true;
                npc.timeLeft = int.MaxValue;
            }

            if (ReactiveBlockTimer > 0)
            {
                ReactiveBlockTimer--;
            }

            if (BlockedRecentlyDecayTimer > 0)
            {
                BlockedRecentlyDecayTimer--;
                if (BlockedRecentlyDecayTimer == 0)
                {
                    DecayGuardPressureStack(npc);
                }
            }

            UpdateGuardPressureBehavior(npc);
            UpdateKiteThreatResponse(npc);
            UpdateCombatTempo(npc);

            // Hit-recency clock (drives the large-beast retreat-speed scaling + stale-wander give-up). The hooks
            // below reset it to 0 on a real hit; here it just ages. Capped so it never overflows on a long-lived NPC.
            if (FramesSinceHit < 1000000) FramesSinceHit++;

            UpdatePoise(npc);
            UpdatePreAttackJump(npc);

            // Confusion: the mod's custom AI computes movement toward the player and ignores npc.confused, so a
            // confused enemy still walked straight at you (only showing the "?" emote). Here, after the AI has
            // run, we reverse a confused custom-AI enemy's horizontal movement so it stumbles AWAY instead.
            // Vertical velocity (jumps) is left intact so it still hops terrain — just in the wrong direction.
            // Only applies to NPCs that ran our BasicAI this frame; vanilla-AI NPCs handle Confused on their own.
            if (RunningCustomFighterAI && npc.confused && npc.target >= 0 && npc.target < Main.maxPlayers)
            {
                int away = npc.Center.X < Main.player[npc.target].Center.X ? -1 : 1;
                float speed = Math.Max(Math.Abs(npc.velocity.X), 1.5f);
                npc.velocity.X = away * speed;
                npc.direction = away;
                npc.spriteDirection = away;
            }
            RunningCustomFighterAI = false;

            if (StandoffDistance > 0 && npc.HasValidTarget && npc.velocity.Y == 0)
            {
                Player standoffTarget = Main.player[npc.target];
                if (Collision.CanHitLine(npc.position, npc.width, npc.height, standoffTarget.position, standoffTarget.width, standoffTarget.height)
                    && Math.Abs(npc.Center.X - standoffTarget.Center.X) < StandoffDistance * 16f)
                {
                    npc.velocity.X = 0;
                }
            }

            if (CanHealAllies && Main.rand.NextBool(HealAlliesChance) && Main.netMode != NetmodeID.MultiplayerClient)
            {
                float healRange = HealAlliesRange * 16f;
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    NPC ally = Main.npc[i];
                    if (!ally.active || ally.whoAmI == npc.whoAmI || ally.friendly || ally.life <= 0 || ally.life >= ally.lifeMax)
                        continue;
                    if (ally.Distance(npc.Center) > healRange)
                        continue;
                    int heal = Math.Max(1, (int)(ally.lifeMax * (HealAlliesPercent / 100f)));
                    ally.life = Math.Min(ally.life + heal, ally.lifeMax);
                    ally.HealEffect(heal);
                    ally.netUpdate = true;
                    if (Main.netMode != NetmodeID.Server)
                        Projectile.NewProjectile(npc.GetSource_FromAI(), ally.Center, Microsoft.Xna.Framework.Vector2.Zero, ModContent.ProjectileType<HealSpriteVFX>(), 0, 0);
                }
            }

            // Server-only, like the heal-allies roll above it: a client rolling its own heal shows a phantom heal
            // number and a life bar that disagrees with the server until the next sync.
            if (CanSelfHeal && Main.rand.NextBool(SelfHealChance) && Main.netMode != NetmodeID.MultiplayerClient)
            {
                npc.life = Math.Min(npc.life + SelfHealAmount, npc.lifeMax);
                npc.HealEffect(SelfHealAmount);
                npc.netUpdate = true;
                if (Main.netMode != NetmodeID.Server)
                    Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Center, Microsoft.Xna.Framework.Vector2.Zero, ModContent.ProjectileType<HealSpriteVFX>(), 0, 0);
            }

            if (CanGoInvisible)
            {
                UpdateInvisibility(npc);
            }

            // Evasive trail lifetime: held full while the dash/step runs, then counts down to fade it out.
            // A fresh start re-seeds the trail on the NPC, or the first frames would draw copies left over
            // at wherever the previous dash ended.
            if (EvasiveAfterimagesActive)
            {
                if (EvasiveAfterimageFadeTicks == 0 && !CanGoInvisible && !HasGhostAfterimages)
                {
                    InvisibilityTrailInitialized = false;
                }
                EvasiveAfterimageFadeTicks = EvasiveAfterimageFadeOutTicks;
            }
            else if (EvasiveAfterimageFadeTicks > 0)
            {
                EvasiveAfterimageFadeTicks--;
            }

            if (CanGoInvisible || HasGhostAfterimages || EvasiveAfterimageFadeTicks > 0)
            {
                UpdateInvisibilityTrail(npc);
            }

            // Committed jumps keep their takeoff facing and travel direction through the first landing,
            // then decelerate before normal pursuit is permitted to turn the fighter around.
            UpdateCommittedJumpFacing(npc);

            // Stagger freeze: override the AI's movement so a staggered enemy is stunned in place. Last write to
            // velocity in the common PostAI path so it wins over pursuit/confusion/standoff set above.
            ApplyStaggerMovement(npc);

            // Send anything this tick's AI asked to push immediately (see RequestNetworkSnapshot). Sits above the
            // ghost-wall early return so every NPC reaches it; a request made inside that section goes out next tick.
            if (snapshotRequested && Main.netMode == NetmodeID.Server)
            {
                snapshotRequested = false;
                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
            }

            bool suppressGhostTeleport = SuppressGhostWallTeleport;
            SuppressGhostWallTeleport = false;
            if (!CanPassThroughWalls)
                return;

            // ── Ghost wall teleport ───────────────────────────────────────────────
            // When blocked by a solid wall for ~25 frames, scan for a valid landing
            // spot on the far side and instantly relocate there.
            //
            // BUG FIX: the original code required onGround (velocity.Y == 0) before
            // accumulating GhostWallTimer.  FighterAI's jump code fires every few
            // frames against an impassable wall, setting velocity.Y < 0, which made
            // onGround false and reset the timer to 0 every cycle — the threshold was
            // never reached and the teleport (and its dust) never fired.
            // Fix: accumulate whenever a wall tile is present in the forward column,
            // regardless of vertical velocity.  The timer drains twice as fast when
            // the column is clear so normal single-frame wall-grazes don't trigger.
            //
            // Additional guard: require the NPC to actually be moving forward (velocity in
            // its facing direction > 0.2 px/tick).  Without this, enemies with custom AI
            // that decelerate to 0 during attacks (e.g. GhostOfAHollowWarrior's slash) could
            // silently accumulate the timer and teleport mid-animation.
            float _ghostFwdVel = npc.direction * npc.velocity.X;
            bool pushingForward = _ghostFwdVel > 0.2f || GhostDriftIntent;
            GhostDriftIntent = false;
            if (suppressGhostTeleport || Main.netMode == NetmodeID.MultiplayerClient)
            {
                GhostWallTimer = 0;
                return;
            }
            bool wallBlocked = pushingForward && IsWallBlockingAhead(npc);

            if (wallBlocked)
                GhostWallTimer++;
            else
                GhostWallTimer = Math.Max(0, GhostWallTimer - 2);

            if (GhostWallTimer >= 1)
            {
                // Only queue if no teleport is already in progress.
                if (TeleportCountdown == 0 && TeleportAppearanceTimer == 0 && TryGhostWallTeleport(npc))
                    ProjectileTimer = 0f;
                // Reset regardless — let FighterAI's direction-flip move the NPC
                // away before the next accumulation attempt starts.
                GhostWallTimer = 0;
            }
        }

        // ── Ghost wall teleport helpers ───────────────────────────────────────────

        /// <summary>
        /// Returns true when the tile column immediately in front of the NPC (in its
        /// current facing direction) contains at least one solid tile at body level —
        /// i.e. the NPC is walking into a wall it cannot step over normally.
        /// </summary>
        private static bool IsWallBlockingAhead(NPC npc)
        {
            int dir = npc.direction == 0 ? 1 : npc.direction;
            int frontTileX = dir == -1
                ? (int)(npc.position.X / 16f) - 1
                : (int)((npc.position.X + npc.width) / 16f);
            int feetTileY   = (int)((npc.position.Y + npc.height) / 16f);
            int bodyHtTiles = (int)Math.Ceiling(npc.height / 16.0);

            for (int row = feetTileY - bodyHtTiles; row < feetTileY; row++)
            {
                if (UsefulFunctions.IsTileReallySolid(frontTileX, row))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Scans ahead for a valid open landing spot on the far side of the wall,
        /// teleports the NPC there, and spawns grey smoke at both positions.
        ///
        /// Valid landing: solid floor, PLUS at least 2 tiles wide × 3 tiles tall of clear
        /// air space (landing column AND the next column in the direction of travel).
        /// The 2-wide requirement prevents the NPC landing on a 1-tile ledge next to a
        /// slope or wall where it immediately gets stuck again.
        ///
        /// Scans up to 4 tiles wide (wall thickness), then up to 4 tiles beyond,
        /// checking ±3 tile Y variation to handle steps/ramps.
        ///
        /// Returns false if the wall leads into solid earth (no teleport occurs).
        /// </summary>
        private static bool TryGhostWallTeleport(NPC npc)
        {
            int dir = npc.direction == 0 ? 1 : npc.direction;
            int frontTileX  = dir == -1
                ? (int)(npc.position.X / 16f) - 1
                : (int)((npc.position.X + npc.width) / 16f);
            int feetTileY   = (int)((npc.position.Y + npc.height) / 16f);
            int bodyHtTiles = (int)Math.Ceiling(npc.height / 16.0);

            // Minimum vertical clearance: always at least 3 tiles even for short NPCs.
            int minClearance = Math.Max(bodyHtTiles, 3);

            // ── Phase 1: find where the wall ends ────────────────────────────────
            // Scan forward until we find a column where the NPC's body would fit.
            int wallEndX = -1;
            for (int i = 0; i <= GhostWallMaxThicknessTiles; i++)
            {
                int tx = frontTileX + dir * i;
                bool columnClear = true;
                for (int row = feetTileY - bodyHtTiles; row < feetTileY; row++)
                {
                    if (UsefulFunctions.IsTileReallySolid(tx, row))
                    {
                        columnClear = false;
                        break;
                    }
                }
                if (columnClear)
                {
                    if (i == 0) return false; // no actual wall in front (shouldn't happen)
                    wallEndX = tx;
                    break;
                }
            }
            if (wallEndX == -1) return false; // wall > max thickness / solid earth

            // ── Phase 2: find a valid floor at or near wall exit ─────────────────
            // Try the same Y level first, then offset up/down to handle steps/ramps.
            int[] yOffsets = { 0, -1, 1, -2, 2, -3, 3 };
            for (int xi = 0; xi <= 4; xi++)
            {
                int tx = wallEndX + dir * xi;
                foreach (int yOff in yOffsets)
                {
                    int groundTile = feetTileY + yOff;

                    // Floor must be solid at the landing column.
                    if (!UsefulFunctions.IsTileReallySolid(tx, groundTile))
                        continue;

                    // ── 2-wide × 3-tall clearance check ──────────────────────────
                    // Both the landing column (tx) and the adjacent column in the travel
                    // direction (tx + dir) must have minClearance rows of clear air above
                    // the floor.  This stops the NPC landing on a 1-tile ledge next to a
                    // slope/wall where it would immediately get wedged.
                    bool bodyFits = true;
                    int adjX = tx + dir;

                    for (int col = 0; col < 2 && bodyFits; col++)
                    {
                        int checkX = col == 0 ? tx : adjX;
                        for (int row = groundTile - minClearance; row < groundTile; row++)
                        {
                            if (UsefulFunctions.IsTileReallySolid(checkX, row))
                            {
                                bodyFits = false;
                                break;
                            }
                        }
                    }
                    if (!bodyFits) continue;

                    // ── Valid spot found — queue a fast smoke teleport ───────────
                    // Spawn 0.5s smoke at both ends immediately, then let FighterAI's
                    // TeleportAppearanceTimer freeze the NPC and snap it halfway through.
                    Vector2 destPos = new Vector2(
                        tx * 16f + 8f - npc.width  / 2f,
                        groundTile * 16f - npc.height
                    );
                    Vector2 destCenter = destPos + new Vector2(npc.width / 2f, npc.height / 2f);

                    tsorcRevampGlobalNPC gNpc = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();
                    gNpc.TeleportTelegraph = destCenter;
                    gNpc.TeleportCountdown = 0;
                    gNpc.TeleportAppearanceTimer = GhostWallTeleportSnapTicks;
                    npc.netUpdate = true;

                    SoundEngine.PlaySound(SoundID.Item8, npc.Center);

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        float radius = Math.Max(npc.width, npc.height) * GhostWallTeleportMistRadiusScale;
                        Projectile srcMist = Projectile.NewProjectileDirect(npc.GetSource_FromThis(), npc.Center, Vector2.Zero,
                            ModContent.ProjectileType<TeleportMistLinger>(), 0, 0, Main.myPlayer, 0f, radius);
                        srcMist.timeLeft = GhostWallTeleportSmokeTicks;
                        Projectile dstMist = Projectile.NewProjectileDirect(npc.GetSource_FromThis(), destCenter, Vector2.Zero,
                            ModContent.ProjectileType<TeleportMistLinger>(), 0, 0, Main.myPlayer, 0f, radius);
                        dstMist.timeLeft = GhostWallTeleportSmokeTicks;
                    }

                    return true;
                }
            }

            return false; // far side is solid earth
        }

        // ── Instant network snapshot ──────────────────────────────────────────────
        // Vanilla holds a queued npc.netUpdate to one packet per 5 ticks for a boss and per 30 for everything else
        // (netSpam, decompiled NPC.cs ~107840) — far too slow for state a client has to follow on the tick it changes:
        // an armed dodge roll's i-frames, a raised guard, a teleport countdown. Server code calls
        // RequestNetworkSnapshot() and PostAI sends one SyncNPC for this NPC, bypassing the throttle. Mirrors
        // PuppetNPC.RequestNetworkSnapshot so both AI families flush the same way.
        private bool snapshotRequested;

        /// <summary>Server only: send this NPC's whole state (including SendExtraAI) at the end of this tick rather
        /// than waiting on vanilla's netSpam throttle. No-op in singleplayer and on clients, so it is always safe to
        /// call right where the state changes.</summary>
        public void RequestNetworkSnapshot()
        {
            if (Main.netMode == NetmodeID.Server)
            {
                snapshotRequested = true;
            }
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            bitWriter.WriteBit(SpawnedByBoss);
            binaryWriter.Write(DoorBreakProgress);
            binaryWriter.Write(DodgeTimer);
            binaryWriter.Write(DodgeRecoveryTimer);
            binaryWriter.Write(DodgeDirection);
            binaryWriter.Write(DodgeSpeed);
            binaryWriter.Write(DodgeTotalTicks);
            binaryWriter.Write(LastDodgeWasForward);
            binaryWriter.Write(ProjectileTimer);
            binaryWriter.Write(TeleportCountdown);
            binaryWriter.Write(TeleportAppearanceTimer);
            binaryWriter.WriteVector2(TeleportTelegraph);
            binaryWriter.Write(IsInvisible);
            binaryWriter.Write(StalkerTimer);

            binaryWriter.Write(Aggression);
            binaryWriter.Write(Patience);
            binaryWriter.Write(Cowardice);
            binaryWriter.Write(Adeptness);
            binaryWriter.Write(Swiftness);
            binaryWriter.Write(CastingSpeed);
            binaryWriter.Write(Strength);
            binaryWriter.Write(Agility);
            binaryWriter.Write(Initialized);

            // FSM state — divergence here causes lasting behavioral differences on clients
            binaryWriter.Write((byte)PursuitState);
            binaryWriter.Write(DisengageTimer);
            binaryWriter.Write(PursuitFallBehindTimer);
            binaryWriter.WriteVector2(LastKnownPlayerPos);
            binaryWriter.Write(PatrolDestinationActive);
            if (PatrolDestinationActive) binaryWriter.WriteVector2(PatrolDestination);
            binaryWriter.Write(NavigationDropActive);
            if (NavigationDropActive)
            {
                binaryWriter.WriteVector2(NavigationDropLaunch);
                binaryWriter.WriteVector2(NavigationDropTarget);
                binaryWriter.Write(NavigationDropTicks);
            }
            binaryWriter.Write(FleeOriginX);
            binaryWriter.Write(FleeDirection);
            binaryWriter.Write(FleeElapsedFrames);
            binaryWriter.Write(UnreachableWanderTimer);
            binaryWriter.Write(GhostWallGaveUp);
            // Permanent resources — charge counts deplete and never refill, so they must stay in sync
            binaryWriter.Write(TeleportChargesRemaining);
            binaryWriter.Write(AttackIndex);
            binaryWriter.Write(IsTeleportIllusion);
            binaryWriter.Write(TeleportIllusionTimeLeft);
            binaryWriter.Write(BlockedRecently);
            binaryWriter.Write(BlockedDamageRecently);
            binaryWriter.Write(BlockedRecentlyByPlayer);
            binaryWriter.Write(BlockedRecentlyDecayTimer);
            SendGuardPressureBehavior(binaryWriter);
            SendKiteThreat(binaryWriter);
            SendCombatTempo(binaryWriter);

            // Poise / stagger: server state (clients report hits to it), mirrored so clients freeze, draw the bar and
            // cancel attacks in step.
            binaryWriter.Write(Poise);
            binaryWriter.Write((short)Math.Clamp(StaggerTimer, 0, short.MaxValue));
            binaryWriter.Write((short)Math.Clamp(PoiseBreakCooldown, 0, short.MaxValue));
            binaryWriter.Write((short)Math.Clamp(PoiseRegenDelay, 0, short.MaxValue));
            binaryWriter.Write((byte)Math.Clamp(PoiseEscalationStacks, 0, byte.MaxValue));
            binaryWriter.Write((short)Math.Clamp(PoiseEscalationTimer, 0, short.MaxValue));
            binaryWriter.Write(staggerSlideVelocity);
            binaryWriter.Write((byte)Math.Clamp(estusFlatPoiseCooldown, 0, byte.MaxValue));

            // Evasion / quick-step: the server rolls and arms these (EvasiveOnHit, preemptive steps). Clients need them for the
            // step velocity, the i-frames (CanBeHit*/CanHitPlayer read QuickStepTimer) and the RunningDash telegraph.
            binaryWriter.Write((short)Math.Clamp(QuickStepTimer, 0, short.MaxValue));
            binaryWriter.Write((short)Math.Clamp(QuickStepRecoveryTimer, 0, short.MaxValue));
            binaryWriter.Write((sbyte)QuickStepDir);
            binaryWriter.Write(InSustainedEvasion);
            binaryWriter.Write((byte)CurrentEvasion);
            binaryWriter.Write((short)Math.Clamp(EvasiveTimer, 0, short.MaxValue));
            binaryWriter.Write(EvasiveTelegraphing);
            binaryWriter.Write((short)Math.Clamp(FighterEvasionCooldown, 0, short.MaxValue));

            // Reactive guard. Server-rolled (pre-emptive scan + the on-hit roll in ApplyHitReport); clients need it
            // because their own AI reads it every tick to pose the shield and set ShieldGuarding, which the attacker's
            // ModifyHitBy uses for damage reduction. Lives here rather than per-enemy so every shield user is covered.
            binaryWriter.Write((short)Math.Clamp(ReactiveBlockTimer, 0, short.MaxValue));

            // Stop-to-fire rhythm, all server-rolled in SimpleProjectile: the attack a client must telegraph next, and
            // the two counters that decide whether the enemy stands still instead of advancing. A standing enemy is
            // below vanilla's proximity-stream speed threshold, so nothing else would correct these on a client.
            binaryWriter.Write((short)Math.Clamp(NextAttackIndex, 0, short.MaxValue));
            binaryWriter.Write((short)Math.Clamp(FighterRangedStandShotsRemaining, 0, short.MaxValue));
            binaryWriter.Write((short)Math.Clamp(FighterPostAttackPauseTimer, 0, short.MaxValue));
            binaryWriter.Write(StandingFireThisAttack);

            // Low-HP flee (rolled from Cowardice in ApplyHitReport). It gates firing, the pursuit FSM and the ledge
            // halt, so a client that never learns about it keeps chasing and telegraphing shots the server won't fire.
            binaryWriter.Write(Fleeing);
            SmartFighter4AI.SendRecoveryState(npc, binaryWriter);

            // Pounce / patrol / kite-band state, all server-decided. Grouped behind one presence flag because this
            // global rides EVERY NPC's sync and most NPCs in a world never pounce, patrol or kite: they pay one bool
            // instead of ~30 bytes. Keep the write order below identical to the read order in ReceiveExtraAI.
            bool hasMovementState = PounceTimer != 0 || PounceCooldown != 0 || HeavyPounceAirborne
                || DirectPounceRecoveryTimer != 0 || DirectPounceAfterimageTimer != 0
                || PatrolDirection != 0 || PatrolIdleTimer != 0 || PatrolLegRemaining != 0
                || KiteRerollTimer != 0 || KiteTargetDist != 0f;
            binaryWriter.Write(hasMovementState);
            if (hasMovementState)
            {
                binaryWriter.Write((short)Math.Clamp(PounceTimer, 0, short.MaxValue));
                binaryWriter.Write((short)Math.Clamp(PounceCooldown, 0, short.MaxValue));
                binaryWriter.WriteVector2(PounceTarget);
                binaryWriter.Write(HeavyPounceAirborne);
                binaryWriter.Write((short)Math.Clamp(DirectPounceRecoveryTimer, 0, short.MaxValue));
                binaryWriter.Write((short)Math.Clamp(DirectPounceAfterimageTimer, 0, short.MaxValue));

                binaryWriter.Write((sbyte)Math.Clamp(PatrolDirection, -1, 1));
                binaryWriter.Write((short)Math.Clamp(PatrolIdleTimer, 0, short.MaxValue));
                binaryWriter.Write((short)Math.Clamp(PatrolLegRemaining, 0, short.MaxValue));

                binaryWriter.Write(KiteTargetDist);
                binaryWriter.Write((sbyte)Math.Clamp(KiteHoldDrift, -1, 1));
                binaryWriter.Write(KiteLetClose);
                binaryWriter.Write((short)Math.Clamp(KiteRerollTimer, 0, short.MaxValue));
            }

            // Only transmit DynamicEventID when the event actually overrides music; normal NPCs pay one bool.
            bool hasEventMusic = TsorcMusicRegistry.HasDynamicEventMusic(DynamicEventID);
            binaryWriter.Write(hasEventMusic);
            if (hasEventMusic)
            {
                binaryWriter.Write(DynamicEventID);
            }
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            SpawnedByBoss = bitReader.ReadBit();
            DoorBreakProgress = binaryReader.ReadInt32();
            DodgeTimer = binaryReader.ReadInt32();
            DodgeRecoveryTimer = binaryReader.ReadInt32();
            DodgeDirection = binaryReader.ReadInt32();
            DodgeSpeed = binaryReader.ReadSingle();
            DodgeTotalTicks = binaryReader.ReadInt32();
            LastDodgeWasForward = binaryReader.ReadBoolean();
            ProjectileTimer = binaryReader.ReadSingle();
            TeleportCountdown = binaryReader.ReadInt32();
            TeleportAppearanceTimer = binaryReader.ReadInt32();
            TeleportTelegraph = binaryReader.ReadVector2();
            IsInvisible = binaryReader.ReadBoolean();
            StalkerTimer = binaryReader.ReadInt32();

            Aggression = binaryReader.ReadSingle();
            Patience = binaryReader.ReadSingle();
            Cowardice = binaryReader.ReadSingle();
            Adeptness = binaryReader.ReadSingle();
            Swiftness = binaryReader.ReadSingle();
            CastingSpeed = binaryReader.ReadSingle();
            Strength = binaryReader.ReadSingle();
            Agility = binaryReader.ReadSingle();
            Initialized = binaryReader.ReadBoolean();

            PursuitState = (PursuitState)binaryReader.ReadByte();
            DisengageTimer = binaryReader.ReadInt32();
            PursuitFallBehindTimer = binaryReader.ReadInt32();
            LastKnownPlayerPos = binaryReader.ReadVector2();
            PatrolDestinationActive = binaryReader.ReadBoolean();
            PatrolDestination = PatrolDestinationActive ? binaryReader.ReadVector2() : Vector2.Zero;
            NavigationDropActive = binaryReader.ReadBoolean();
            if (NavigationDropActive)
            {
                NavigationDropLaunch = binaryReader.ReadVector2();
                NavigationDropTarget = binaryReader.ReadVector2();
                NavigationDropTicks = binaryReader.ReadInt32();
            }
            else NavigationDropTicks = 0;
            FleeOriginX = binaryReader.ReadSingle();
            FleeDirection = binaryReader.ReadInt32();
            FleeElapsedFrames = binaryReader.ReadInt32();
            UnreachableWanderTimer = binaryReader.ReadInt32();
            GhostWallGaveUp = binaryReader.ReadBoolean();
            TeleportChargesRemaining = binaryReader.ReadInt32();
            AttackIndex = binaryReader.ReadInt32();
            IsTeleportIllusion = binaryReader.ReadBoolean();
            TeleportIllusionTimeLeft = binaryReader.ReadInt32();
            BlockedRecently = binaryReader.ReadInt32();
            BlockedDamageRecently = binaryReader.ReadInt32();
            BlockedRecentlyByPlayer = binaryReader.ReadInt32();
            BlockedRecentlyDecayTimer = binaryReader.ReadInt32();
            ReceiveGuardPressureBehavior(binaryReader);
            ReceiveKiteThreat(binaryReader);
            ReceiveCombatTempo(binaryReader);

            Poise = binaryReader.ReadSingle();
            int staggerTimer = binaryReader.ReadInt16();
            PoiseBreakCooldown = binaryReader.ReadInt16();
            PoiseRegenDelay = binaryReader.ReadInt16();
            PoiseEscalationStacks = binaryReader.ReadByte();
            PoiseEscalationTimer = binaryReader.ReadInt16();
            staggerSlideVelocity = binaryReader.ReadSingle();
            estusFlatPoiseCooldown = binaryReader.ReadByte();

            // TriggerStagger's cues play on the server, where they are silent: play them on the first snapshot of a new
            // stagger. The 10-tick window ignores a late snapshot of a stagger this client already counted down.
            bool staggerStarted = StaggerTimer <= 0 && staggerTimer > StaggerDurationTicks - 10;
            StaggerTimer = staggerTimer;
            if (staggerStarted)
            {
                staggerDriftVelocity = npc.velocity; // floating bosses drift on from the velocity the snapshot carried
            }
            if (staggerStarted && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.6f, PitchVariance = 0.15f }, npc.Center);
                SoundEngine.PlaySound(SoundID.NPCHit4 with { Pitch = -0.3f, Volume = 0.8f }, npc.Center);
            }

            QuickStepTimer = binaryReader.ReadInt16();
            QuickStepRecoveryTimer = binaryReader.ReadInt16();
            QuickStepDir = binaryReader.ReadSByte();
            InSustainedEvasion = binaryReader.ReadBoolean();
            CurrentEvasion = (EvasiveBehavior)binaryReader.ReadByte();
            EvasiveTimer = binaryReader.ReadInt16();
            EvasiveTelegraphing = binaryReader.ReadBoolean();
            FighterEvasionCooldown = binaryReader.ReadInt16();
            ReactiveBlockTimer = binaryReader.ReadInt16();
            NextAttackIndex = binaryReader.ReadInt16();
            FighterRangedStandShotsRemaining = binaryReader.ReadInt16();
            FighterPostAttackPauseTimer = binaryReader.ReadInt16();
            StandingFireThisAttack = binaryReader.ReadBoolean();
            Fleeing = binaryReader.ReadBoolean();
            SmartFighter4AI.ReceiveRecoveryState(npc, binaryReader);

            // Mirrors the movement block in SendExtraAI. When the flag is false the server holds no such state, so
            // clear ours rather than leaving stale values behind from an earlier packet.
            bool hasMovementState = binaryReader.ReadBoolean();
            if (hasMovementState)
            {
                PounceTimer = binaryReader.ReadInt16();
                PounceCooldown = binaryReader.ReadInt16();
                PounceTarget = binaryReader.ReadVector2();
                HeavyPounceAirborne = binaryReader.ReadBoolean();
                DirectPounceRecoveryTimer = binaryReader.ReadInt16();
                DirectPounceAfterimageTimer = binaryReader.ReadInt16();

                PatrolDirection = binaryReader.ReadSByte();
                PatrolIdleTimer = binaryReader.ReadInt16();
                PatrolLegRemaining = binaryReader.ReadInt16();

                KiteTargetDist = binaryReader.ReadSingle();
                KiteHoldDrift = binaryReader.ReadSByte();
                KiteLetClose = binaryReader.ReadBoolean();
                KiteRerollTimer = binaryReader.ReadInt16();
            }
            else
            {
                PounceTimer = 0;
                PounceCooldown = 0;
                PounceTarget = Vector2.Zero;
                HeavyPounceAirborne = false;
                DirectPounceRecoveryTimer = 0;
                DirectPounceAfterimageTimer = 0;

                PatrolDirection = 0;
                PatrolIdleTimer = 0;
                PatrolLegRemaining = 0;

                KiteTargetDist = 0f;
                KiteHoldDrift = 0;
                KiteLetClose = false;
                KiteRerollTimer = 0;
            }

            bool hasEventMusic = binaryReader.ReadBoolean();
            if (hasEventMusic)
            {
                DynamicEventID = binaryReader.ReadString();
            }
            else
            {
                DynamicEventID = null;
            }
        }

        public override void ModifyNPCLoot(NPC npc, NPCLoot npcLoot)
        {
            if (npc.type == NPCID.KingSlime)
            {
                npcLoot.RemoveWhere(rule => rule is CommonDrop drop && (drop.itemId == ItemID.NinjaHood || drop.itemId == ItemID.NinjaShirt || drop.itemId == ItemID.NinjaPants));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<LifegemItem>()));
            }
            if (npc.type == NPCID.EyeofCthulhu)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
            }
            if (npc.type == NPCID.BrainofCthulhu)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<LifegemItem>(), 1, 1, 2));
            }
            if (npc.type == NPCID.QueenSlimeBoss)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<LifegemItem>(), 1, 4, 8));
            }
            if (npc.type == NPCID.Plantera)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<RadiantLifegemItem>(), 1, 1, 2));
            }
            if (npc.type == NPCID.DukeFishron)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<RadiantLifegemItem>(), 1, 3, 6));
            }
            if (npc.type == NPCID.Golem)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<RadiantLifegemItem>(), 1, 2, 4));
            }
            if (npc.type == NPCID.HallowBoss)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<RadiantLifegemItem>(), 1, 3, 6));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<StarlightShardItem>(), 1, 3, 6));
            }
            if (npc.type == NPCID.CultistBoss)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<StarlightShardItem>(), 1, 4, 8));
            }
            if (npc.type == NPCID.MoonLordCore)
            {
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<RadiantLifegemItem>(), 1, 5, 10));
                npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<StarlightShardItem>(), 1, 5, 10));
            }
        }
        public override void EditSpawnPool(IDictionary<int, float> pool, NPCSpawnInfo spawnInfo)
        {
            // The Primordial world replaces the whole pool: wild Hellkite Drakes on the surface, Ancient Demons below.
            if (Systems.PrimordialWorldSystem.ReplaceSpawnPool(pool, spawnInfo))
            {
                return;
            }

            // The central spawn registry (Systems/EnemySpawns.cs) sets the pool entry of every mod enemy. First, so the clears and removals below still win.
            EnemySpawns.Apply(pool, spawnInfo);

            Player player = spawnInfo.Player;

            //Human enemies can't swim — never let them spawn in water, regardless of their own SpawnChance.
            if (spawnInfo.Water)
            {
                foreach (int humanType in tsorcRevamp.HumanNPCs)
                {
                    pool.Remove(humanType);
                }
            }

            //VANILLA AND SOME MOD NPC SPAWN EDITS

            //PRE-HARD MODE

            // Arazium's Mountain Caverns (not in water)
            if (!spawnInfo.Water && (spawnInfo.Player.ZoneSkyHeight || spawnInfo.Player.ZoneOverworldHeight) && (Main.tile[spawnInfo.SpawnTileX, spawnInfo.SpawnTileY].WallType == WallID.DirtUnsafe1 || Main.tile[spawnInfo.SpawnTileX, spawnInfo.SpawnTileY].WallType == WallID.DirtUnsafe2) && !Main.hardMode)
            {
                pool.Add(NPCID.Skeleton, 0.02f);
            }

            //jungle
            if (spawnInfo.Player.ZoneJungle && !Main.hardMode)
            {
                //pool.Add(the type of the npc, what chance you want it to spawn with);
                pool.Add(NPCID.LostGirl, 0.005f);
                pool.Add(NPCID.Salamander2, 0.03f);
            }
            //corrupt (not in water)
            if (spawnInfo.Player.ZoneCorrupt && !spawnInfo.Water && !Main.hardMode)
            {
                pool.Add(NPCID.CochinealBeetle, 0.02f);
                pool.Add(NPCID.GiantShelly, 0.02f);
            }
            //corrupt (in water)
            if (spawnInfo.Player.ZoneCorrupt && spawnInfo.Water && !Main.hardMode)
            {
                pool.Add(NPCID.Squid, 0.02f);
            }
            //crimson
            if (spawnInfo.Player.ZoneCrimson && !Main.hardMode)
            {
                pool.Add(NPCID.LacBeetle, 0.02f);
                pool.Add(NPCID.Drippler, 0.2f);
                // Blood Crawlers removed to create a different vibe. Crimson will get a new unique enemy soon
            }
            //meteor
            if (spawnInfo.Player.ZoneMeteor && !Main.hardMode)
            {
                pool.Add(NPCID.GraniteFlyer, 0.3f);
                pool.Add(NPCID.Salamander4, 0.2f);
                pool.Add(NPCID.MeteorHead, 0.01f);
            }
            //graveyard
            if (spawnInfo.Player.ZoneGraveyard && !Main.hardMode)
            {
                pool.Add(NPCID.BigMisassembledSkeleton, 0.03f);
                pool.Add(NPCID.BoneThrowingSkeleton2, 0.03f);
            }

            //HARD MODE SECTION

            //golem temple
            if (spawnInfo.SpawnTileType == TileID.LihzahrdBrick && spawnInfo.Lihzahrd && Main.hardMode)
            {
                pool.Add(NPCID.DesertDjinn, 0.075f);
                pool.Add(NPCID.DiabolistWhite, 0.02f); //was 0.1
            }

            //desert or underground desert and dungeon(shadow temple)
            if ((spawnInfo.Player.ZoneDesert || spawnInfo.Player.ZoneUndergroundDesert) && spawnInfo.Player.ZoneDungeon && Main.hardMode)
            {
                pool.Add(NPCID.DiabolistRed, 0.01f);
            }

            //sky
            if (spawnInfo.Player.ZoneSkyHeight && Main.hardMode)
            {
                pool.Add(NPCID.GoblinSummoner, 0.01f);
            }
            if (spawnInfo.Player.ZoneHallow && (spawnInfo.Player.ZoneDirtLayerHeight || spawnInfo.Player.ZoneRockLayerHeight) && Main.hardMode && !tsorcRevampWorld.SuperHardMode)
            {
                pool.Add(NPCID.Pixie, 0.40f);
                pool.Add(NPCID.Unicorn, 0.09f);
                pool.Add(NPCID.RainbowSlime, 0.01f);
            }
            //ocean water (outer thirds of the map)
            if (spawnInfo.Water && Main.hardMode && (Math.Abs(spawnInfo.SpawnTileX - Main.spawnTileX) > Main.maxTilesX / 3))
            {
                pool.Add(NPCID.SandsharkHallow, 0.3f);
            }

            if (spawnInfo.Player.ZoneJungle && spawnInfo.Player.ZoneRockLayerHeight && Main.hardMode)
            {
                pool.Add(NPCID.Derpling, 0.25f);
                pool.Add(NPCID.GiantFlyingFox, 0.1f);
            }

            //SUPER HARD MODE SECTION
            if (spawnInfo.Player.ZoneJungle && tsorcRevampWorld.SuperHardMode)
            {
                pool.Add(NPCID.BoneLee, 0.05f);
            }

            //mushroom
            if (spawnInfo.Player.ZoneGlowshroom && tsorcRevampWorld.SuperHardMode) 
            {
                pool.Add(NPCID.StardustWormHead, 0.1f); //.1 is 3% 
                pool.Add(NPCID.StardustCellBig, 0.02f); //.5 is 16%
                pool.Add(NPCID.StardustJellyfishBig, 0.3f);
                pool.Add(NPCID.StardustSpiderBig, 0.6f);
                pool.Add(NPCID.StardustSoldier, 1f);
                pool.Add(NPCID.ShimmerSlime, 0.25f);
            }
            //underground 
            if (spawnInfo.Player.ZoneUnderworldHeight && !spawnInfo.Player.ZoneDungeon && tsorcRevampWorld.SuperHardMode)
            {
                pool.Add(NPCID.SolarCrawltipedeHead, 0.002f);
                pool.Add(NPCID.SolarSroller, 0.4f); //.5 is 16%
                pool.Add(NPCID.SolarCorite, 0.01f);
                pool.Add(NPCID.SolarSpearman, 0.4f);
                pool.Add(NPCID.SolarDrakomire, 0.4f);
                pool.Add(NPCID.SolarSolenian, 0.6f);
            }
            //catacombs
            if (spawnInfo.SpawnTileType == TileID.BoneBlock && tsorcRevampWorld.SuperHardMode)
            {
                pool.Add(NPCID.NebulaBrain, 0.2f); //.1 is 3%
                pool.Add(NPCID.NebulaHeadcrab, 0.4f); //.1 is 3%
                pool.Add(NPCID.NebulaSoldier, 0.4f); //.1 is 3%
            }
            //spaceships or flesh background of crimson biome
            if ((spawnInfo.SpawnTileType == TileID.MartianConduitPlating || Main.tile[spawnInfo.SpawnTileX, spawnInfo.SpawnTileY].WallType == WallID.Flesh || spawnInfo.Player.ZoneCrimson) && tsorcRevampWorld.SuperHardMode)
            {
                pool.Add(NPCID.VortexLarva, 2f); //.1 is 3%
            }
            if (tsorcRevampWorld.RemixMap) // If it is Remix Map
            {
                // wyvern mage prison (remix map)
                if (spawnInfo.Player.ZoneMeteor && (spawnInfo.Player.ZoneSkyHeight || spawnInfo.Player.ZoneOverworldHeight) && spawnInfo.Player.ZoneCorrupt && tsorcRevampWorld.SuperHardMode)
                {
                    pool.Add(NPCID.SolarCorite, 0.35f);
                }
                // great foundry (remix map)
                if ((spawnInfo.SpawnTileType == TileID.Cog || Main.tile[spawnInfo.SpawnTileX, spawnInfo.SpawnTileY].WallType == WallID.TinPlating) && tsorcRevampWorld.SuperHardMode)
                {
                    pool.Add(NPCID.SolarSolenian, 0.2f);
                    pool.Add(NPCID.HellArmoredBones, 0.1f);
                    pool.Add(NPCID.HellArmoredBonesSpikeShield, 0.1f);
                    pool.Add(NPCID.HellArmoredBonesMace, 0.1f);
                    pool.Add(NPCID.HellArmoredBonesSword, 0.1f);
                }

                if ((spawnInfo.Water && spawnInfo.SpawnTileType == TileID.Coralstone || spawnInfo.SpawnTileType == TileID.ReefBlock || Main.tile[spawnInfo.SpawnTileX, spawnInfo.SpawnTileY].WallType == WallID.HallowUnsafe2) && Main.hardMode)
                {
                    pool.Add(NPCID.CreatureFromTheDeep, 0.6f);
                    pool.Add(NPCID.Shark, 0.6f);
                }
            }            

            // The invasion zone is the surface band around world spawn: X 74560-82016px, Y above legacy tile 1000 (16000px).
            // That Y is authored in 2000-tall space, so shift it on the expanded world or the surface falls below the cutoff.
            float invasionZoneMaxY = ExpandedWorldTransform.MapTileY(4900, 1000) * 16f;
            bool invasion = Main.invasionType != 0;
            if (!tsorcRevampWorld.SuperHardMode && (player.Center.X > 82016 || player.Center.X < 74560 || player.Center.Y > invasionZoneMaxY))
            {
                invasion = false;
            }

            if (spawnInfo.Player.ZoneTowerSolar || spawnInfo.Player.ZoneTowerNebula || spawnInfo.Player.ZoneTowerStardust || spawnInfo.Player.ZoneTowerVortex || spawnInfo.Player.ZoneOldOneArmy || invasion)
            {
                List<int> blockedNPCs = new List<int>();

                foreach (int id in pool.Keys)
                {
                    ModNPC modNPC = NPCLoader.GetNPC(id);

                    if (modNPC != null && modNPC.Mod == ModLoader.GetMod("tsorcRevamp"))
                    {
                        blockedNPCs.Add(id);
                    }
                }

                foreach (int id in blockedNPCs)
                {
                    pool.Remove(id);
                }
            }

            // The registry's exclusive zones (Machine Temple, Humanity Phantom rooms, Sunken Sky Temple, Wyvern Fortress) clear the pool here, after the invasion block above.
            EnemySpawns.ApplyExclusiveZones(pool, spawnInfo);

            if (tsorcRevampWorld.TheEnd)
            {
                pool.Clear(); //stop NPC spawns in The End 
            }
        }

        private static readonly (float SpawnInterval, float SpawnCap)[] SandboxHealthSpawnModifiers =
        {
            (1.5f, 0.7f), // 160 max life or less
            (1.4f, 0.8f), // 161-200
            (1.3f, 0.9f), // 201-400
            (1.2f, 1f)   // Over 400
        };

        private static readonly (float SpawnInterval, float SpawnCap)[] RemixHealthSpawnModifiers =
        {
            (1.5f, 0.7f), // 160 max life or less
            (1.4f, 0.8f), // 161-200
            (1.3f, 0.9f), // 201-400
            (1.2f, 1f)   // Over 400
        };

        private static readonly (float SpawnInterval, float SpawnCap)[] AdventureHealthSpawnModifiers =
        {
            (1.9f, 0.6f), // 160 max life or less
            (1.8f, 0.7f), // 161-200
            (1.7f, 0.8f), // 201-400
            (1.6f, 0.9f) // Over 400
        };

        public override void EditSpawnRate(Player player, ref int spawnRate, ref int maxSpawns)
        {
            // Added these intermediate variables to fix the spawn rate
            // Without them, the spawn rate changes will mostly be ignored by the conversion back to int
            // on every if statement assignment
            float trueSpawnRate = (float)spawnRate;
            float trueMaxSpawns = (float)maxSpawns;

            // The server-side Adventure Mode toggle selects sandbox behavior before map identity.
            (float SpawnInterval, float SpawnCap)[] healthModifiers = null;
            if (!ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                healthModifiers = SandboxHealthSpawnModifiers;
            }
            else if (tsorcRevampWorld.RemixMap)
            {
                healthModifiers = RemixHealthSpawnModifiers;
            }
            else if (tsorcRevampWorld.OnlyAdventureMap)
            {
                healthModifiers = AdventureHealthSpawnModifiers;
            }

            // Events skip the low-health spawn slowdown below, so an invasion isn't throttled into nothing. "Near an invasion" is
            // vanilla's own test (NPC.SpawnNPC): the invasion is spawning (no delay, enemies left) and the player is within
            // 3000px (~187 tiles) of its front, which sits at the world spawn once it has arrived.
            bool nearInvasion = Main.invasionType != 0
                && Main.invasionDelay == 0
                && Main.invasionSize > 0
                && Math.Abs(player.position.X - Main.invasionX * 16.0) < 3000.0;
            // Blood Moon, Eclipse and the Pumpkin/Frost Moons only boost spawns above the world surface in vanilla, so they
            // bypass the slowdown only there; underground spawns keep the normal health scaling during them.
            bool onSurface = player.position.Y < Main.worldSurface * 16.0;
            bool surfaceEventActive = onSurface && (Main.bloodMoon || Main.eclipse || Main.pumpkinMoon || Main.snowMoon);
            bool eventActive = nearInvasion
                || surfaceEventActive
                || player.ZoneTowerSolar || player.ZoneTowerNebula || player.ZoneTowerStardust || player.ZoneTowerVortex
                || player.ZoneOldOneArmy;

            if (healthModifiers != null && !eventActive)
            {
                int healthBracket = 3;
                if (player.statLifeMax2 <= 160)
                {
                    healthBracket = 0;
                }
                else if (player.statLifeMax2 <= 200)
                {
                    healthBracket = 1;
                }
                else if (player.statLifeMax2 <= 400)
                {
                    healthBracket = 2;
                }

                trueSpawnRate *= healthModifiers[healthBracket].SpawnInterval;
                trueMaxSpawns *= healthModifiers[healthBracket].SpawnCap;
            }

            if (player.GetModPlayer<tsorcRevampPlayer>().BossZenBuff || player.HasBuff(ModContent.BuffType<Buffs.Bonfire>()))
            {
                trueSpawnRate = 9999999;//Higher is less spawns
                trueMaxSpawns = 0;
            }

            //Peace candles do not activate if there is a) an invasion and b) the player is near the center of the world.
            // Same legacy-tile-1000 Y cutoff as EditSpawnPool, shifted for the expanded world.
            float invasionZoneMaxY = ExpandedWorldTransform.MapTileY(4900, 1000) * 16f;
            if ((Main.invasionType == 0 || player.Center.X > 82016 || player.Center.X < 74560 || player.Center.Y > invasionZoneMaxY))
            {
                if (player.HasBuff(BuffID.PeaceCandle))
                {
                    trueSpawnRate = 9999999;
                    trueMaxSpawns = 0;
                }
            }
            else
            {
                if (Main.invasionType == 1)
                {
                    player.buffImmune[BuffID.PeaceCandle] = true;
                    player.ZonePeaceCandle = false;
                    trueSpawnRate /= 2;
                    trueMaxSpawns *= 3;
                }
            }

            if (player.ZoneTowerSolar || player.ZoneTowerNebula || player.ZoneTowerStardust || player.ZoneTowerVortex)
            {
                trueSpawnRate /= 2;
                trueMaxSpawns = trueMaxSpawns * 1.5f;
            }

            if (Main.tile[(int)player.position.X / 16, (int)player.position.Y / 16].WallType == WallID.StarlitHeavenWallpaper)
            {
                trueSpawnRate /= 10; //Origin of the Abyss. All spawns blocked other than Humanity Phantoms
            }

            spawnRate = (int)Math.Round(trueSpawnRate);
            maxSpawns = (int)Math.Round(trueMaxSpawns);
        }

        //vanilla npc changes moved to separate file

        // Marks boss adds for the stamina-droplet rule in OnKill. Bosses spawn adds through NPC.GetSource_FromAI/FromThis,
        // which are EntitySource_Parent with the boss as Entity. A parent that is itself a boss add, or a segment whose head
        // (realLife) is a boss, counts too, so adds of adds and worm-boss spawns are covered.
        public override void OnSpawn(NPC npc, IEntitySource source)
        {
            if (source is not EntitySource_Parent parentSource || parentSource.Entity is not NPC parent)
            {
                return;
            }

            bool parentIsBossPart = parent.realLife >= 0 && parent.realLife < Main.maxNPCs && Main.npc[parent.realLife].boss;
            bool parentIsBossAdd = parent.GetGlobalNPC<tsorcRevampGlobalNPC>().SpawnedByBoss;

            if (parent.boss || parentIsBossPart || parentIsBossAdd)
            {
                SpawnedByBoss = true;
            }
        }

        public override void OnKill(NPC npc)
        {
            Player LocalPlayer = Main.LocalPlayer;

            if (Main.netMode != NetmodeID.Server && !IsTeleportIllusion)
            {
                if (EncounterPresentationRegistry.TryGetCompletedEncounter(npc, out BossEncounterPresentation encounter))
                {
                    if (encounter.ShowsDefeatBanner)
                    {
                        tsorcRevamp.ShowAnnouncementBanner(
                            EncounterPresentationRegistry.GetBannerText(encounter.DefeatBanner),
                            encounter.TomeColor);
                        SoundEngine.PlaySound(DefeatBannerSound);
                    }
                }
                else if (npc.ModNPC is PuppetNPC puppet && puppet.ShouldAnnounceInvaderDefeat)
                {
                    EncounterBannerStyle style = puppet.InvaderDefeatBanner;
                    Color bannerColor = style == EncounterBannerStyle.GreatInvaderVanquished
                        ? new Color(182, 92, 224)
                        : new Color(238, 143, 55);
                    tsorcRevamp.ShowAnnouncementBanner(EncounterPresentationRegistry.GetBannerText(style), bannerColor);
                    SoundEngine.PlaySound(DefeatBannerSound);
                }
                else if (npc.ModNPC is FriendlyPuppets.MirrorInvader)
                {
                    tsorcRevamp.ShowAnnouncementBanner(
                        EncounterPresentationRegistry.GetBannerText(EncounterBannerStyle.InvaderVanquished),
                        new Color(238, 143, 55));
                    SoundEngine.PlaySound(DefeatBannerSound);
                }
            }

            if (npc.type == NPCID.Golem && ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.EmpressOfLight.Forcefield"), Color.Cyan);
            }
            if (tsorcRevampWorld.RemixMap)
            {
                if ((npc.type == NPCID.LunarTowerVortex || npc.type == NPCID.LunarTowerStardust ||
                    npc.type == NPCID.LunarTowerNebula || npc.type == NPCID.LunarTowerSolar) &&
                    ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
                {
                    defeatedPillars.Add(npc.type);

                    if (defeatedPillars.Contains(NPCID.LunarTowerVortex) &&
                        defeatedPillars.Contains(NPCID.LunarTowerStardust) &&
                        defeatedPillars.Contains(NPCID.LunarTowerNebula) &&
                        defeatedPillars.Contains(NPCID.LunarTowerSolar))
                    {
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.PillarsForcefield"), Color.Teal);
                    }
                }
            }
            if (npc.boss)
                {                  
                    foreach (Player player in Main.player)
                    {
                        if (!player.active) { continue; }
                        player.GetModPlayer<tsorcRevampPlayer>().bossMagnet = true;
                        player.GetModPlayer<tsorcRevampPlayer>().bossMagnetTimer = 300; //5 seconds of increased grab range, check GlobalItem::GrabStyle and GrabRange
                    }
                }

            // Stamina droplets: not from boss adds, worm body/tail segments, or enemies that give no money (helpers, props,
            // critters). Those used to make boss fights with adds a stamina fountain (2026-10-18).
            bool isLinkedSegment = npc.realLife >= 0 && npc.realLife != npc.whoAmI;
            // Eater of Worlds pieces aren't linked by realLife, and every split piece becomes a new head, so all three count.
            bool isEaterOfWorldsSegment = npc.type == NPCID.EaterofWorldsHead || npc.type == NPCID.EaterofWorldsBody || npc.type == NPCID.EaterofWorldsTail;
            bool dropsStaminaDroplets = !SpawnedByBoss && !isLinkedSegment && !isEaterOfWorldsSegment && npc.value > 0f;

            // Single player skips the roll at full stamina. A server can't check that: stamina is never synced to it, and its
            // Main.LocalPlayer is an unused slot whose max stamina stays 0, so the old check blocked every multiplayer drop.
            bool staminaNotFull = true;
            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                tsorcRevampStaminaPlayer killerStamina = Main.LocalPlayer.GetModPlayer<tsorcRevampStaminaPlayer>();
                staminaNotFull = killerStamina.staminaResourceCurrent < killerStamina.staminaResourceMax2;
            }

            if (!SuppressGlobalOnKillDrops && dropsStaminaDroplets && staminaNotFull)
            {
                // First droplet 40% (was 50% until 2026-10-18), plus an independent 1-in-12 second one.
                if (Main.rand.NextFloat() < StaminaDropletChance)
                {
                    Item.NewItem(npc.GetSource_Loot(), npc.getRect(), ModContent.ItemType<StaminaDroplet>(), 1);
                }

                if (Main.rand.NextBool(12))
                {
                    Item.NewItem(npc.GetSource_Loot(), npc.getRect(), ModContent.ItemType<StaminaDroplet>(), 1);
                }
            }



            #region Event saving and custom drops code

            // FightContinues is only set when the placed NPC handed its fight on, so this NPC is the successor that ended it.
            if (ScriptedEventOwner != null && (ScriptedEventOwner.eventNPCs[ScriptedEventIndex].type == npc.type
                || ScriptedEventOwner.eventNPCs[ScriptedEventIndex].FightContinues != null))
            {
                ScriptedEventOwner.eventNPCs[ScriptedEventIndex].killed = true;

                if (ScriptedEventOwner.eventNPCs[ScriptedEventIndex].extraLootItems != null)
                {
                    for (int i = 0; i < ScriptedEventOwner.eventNPCs[ScriptedEventIndex].extraLootItems.Count; i++)
                    {
                        Item.NewItem(npc.GetSource_Loot(), npc.Center, ScriptedEventOwner.eventNPCs[ScriptedEventIndex].extraLootItems[i], ScriptedEventOwner.eventNPCs[ScriptedEventIndex].extraLootAmounts[i]);
                    }
                }

                bool oneAlive = false;
                foreach (EventNPC eventNPC in ScriptedEventOwner.eventNPCs)
                {
                    if (!eventNPC.killed)
                    {
                        oneAlive = true;
                    }
                }

                if (!oneAlive)
                {
                    if (ScriptedEventOwner.FinalNPCCustomDrops != null)
                    {
                        for (int i = 0; i < ScriptedEventOwner.FinalNPCCustomDrops.Count; i++)
                        {
                            Item.NewItem(npc.GetSource_Loot(), npc.Center, ScriptedEventOwner.FinalNPCCustomDrops[i], ScriptedEventOwner.FinalNPCDropAmounts[i]);
                        }
                    }
                }
            }
            #endregion
        }

        public override bool CanHitPlayer(NPC npc, Player target, ref int cooldownSlot)
        {
            if (DodgeTimer > 0 || QuickStepTimer > 0 || CombatMeleeActive || InGuardPressureRecovery) // shared melee/recovery cannot deal passive body-contact damage
            {
                return false;
            }
            return base.CanHitPlayer(npc, target, ref cooldownSlot);
        }

        public override void ModifyIncomingHit(NPC npc, ref NPC.HitModifiers modifiers)
        {
            if (WitchkingCurse)
            {
                modifiers.Defense.Flat -= Buffs.Debuffs.WitchkingCurse.BadDefense;
            }
            if (AbyssalSinking)
            {
                modifiers.Defense.Flat -= Buffs.Debuffs.AbyssalSinking.BadDefense;
            }

            if (CrimsonBurn)
            {
                modifiers.Defense.Flat -= CrimsonPotion.DefenseReduction;
            }
            if (AbyssalSinking)
            {
                modifiers.FinalDamage *= 1.09f;
            }
            if (PlaguesmithBuff)
            {
                modifiers.FinalDamage *= 0.65f; 
            }
            if (Main.netMode != NetmodeID.Server && Main.player[Main.myPlayer].GetModPlayer<tsorcRevampPlayer>().ConditionOverload)
            {
                float debuffCounter = 0;
                foreach (int buffType in npc.buffType)
                {
                    if (Main.debuff[buffType] && !BuffID.Sets.IsATagBuff[buffType])
                    {
                        debuffCounter++;
                    }
                    if (tsorcFactory.NonWhipTagBuff[buffType])
                    {
                        debuffCounter++;
                    }
                }
                if (debuffCounter > 1)
                {
                    modifiers.FinalDamage += debuffCounter * ConditionOverload.Dmg / 100f;
                }
            }
        }
        public override void ModifyHitByProjectile(NPC npc, Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            // Aim the hit dust burst along the blow (EnemyImpactVFX reads this in HitEffect on this same tick).
            LastImpactHitVector = EnemyImpactVFX.GetProjectileHitVector(projectile, npc.Center);
            LastImpactHitVectorTick = (int)Main.GameUpdateCount;

            // Stalker cloak: hits still land and build poise (a stagger rips the cloak off), but each is capped at 1 damage with
            // the number hidden — the game's minimum, so effectively none. Damage-over-time debuffs still tick.
            if (StalkerCloaked)
            {
                modifiers.SetMaxDamage(1);
                modifiers.HideCombatText();
            }

            // Poise damage scales with the projectile's knockback stat × its per-projectile ProjectilePoiseMultiplier
            // lever (see project_poise_stagger_system).
            float poiseKnockback = projectile.knockBack * projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ProjectilePoiseMultiplier;
            poiseKnockback = ApplyCrushingBlowPoise(poiseKnockback, npc, projectile.owner, false);
            bool magicGhostHit = ShouldMagicKnockbackGhost(npc, projectile);
            if (magicGhostHit)
            {
                poiseKnockback = Math.Max(poiseKnockback, GhostMagicPoiseKnockbackFloor);
                EnableMagicGhostPoise(npc);
            }
            else if (IsPhysicalGhost(npc))
            {
                return;
            }
            ApplyPoiseToKnockback(npc, poiseKnockback, ref modifiers, projectile.Center);

            Player projectileOwner = Main.player[projectile.owner];
            var modPlayerProjectileOwner = Main.player[projectile.owner].GetModPlayer<tsorcRevampPlayer>();
            float SummonTagDamageMultiplier = ProjectileID.Sets.SummonTagDamageMultiplier[projectile.type];
            SummonTagFlatDamage = 0f;
            SummonTagCriticalStrikeChance = 0;
            SummonTagScalingDamage = 0f;
            SummonTagArmorPenetration = 0f;
            #region Individual Whip debuff effects
            #region Modded Whips
            if (markedByRustedChain)
            {
                SummonTagArmorPenetration += RustedChain.SummonTagArmorPen;
            }
            //if(markedByUrumi) has no effect anymore, the whip is focused on dealing damage by itself and does not buff minions
            //if(markedByEnchantedWhip) only has a special effect
            //if(markedByDominatrix) only has a special effect
            //if(markedBySearingLash) has no effect anymore, the whip is focused on dealing damage by itself and does not buff minions
            if (markedByCrystalNunchaku && CrystalNunchakuProc)
            {
                SummonTagScalingDamage += CrystalNunchakuStacks * (CrystalNunchaku.MaxSummonTagScalingDamage / 10f) / 100f;
            }
            if (markedByPyrosulfate)
            {
                SummonTagFlatDamage += Pyrosulfate.SummonTagDamage;
            }
            if (markedByPyromethane)
            {
                SummonTagCriticalStrikeChance += Pyromethane.SummonTagCrit;
            }
            //if(markedByNightsCracker) is used by the whip itself
            //if (markedByPolarisLeash) only has a special effect
            //if (markedByDragoonLash) only has a special effect
            //if(markedByTerraFall) is used by the whip itself
            if (markedByTerraFallShard)
            {
                SummonTagFlatDamage += TerraFallItem.TagDmg;
                SummonTagCriticalStrikeChance += TerraFallItem.TagCrit;
            }
            if (markedByDetonationSignal)
            {
                SummonTagScalingDamage += DetonationSignal.SummonTagScalingDamage / 100f;
            }
            if (markedBySupremeDragoonLash)
            {
                SummonTagCriticalStrikeChance += SupremeDragoonLash.SummonTagCrit;
            }
            if (markedBySerpentsTailLash)
            {
                if (serpentsTailLashReinforcementLevel >= Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.PerkTier6Level)
                {
                    SummonTagFlatDamage += Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.Tier6SummonTagDamage;
                    SummonTagCriticalStrikeChance += Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.Tier6SummonTagCrit;
                }
                else if (serpentsTailLashReinforcementLevel >= Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.PerkTier3Level)
                {
                    SummonTagFlatDamage += Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.Tier3SummonTagDamage;
                    SummonTagCriticalStrikeChance += Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.Tier3SummonTagCrit;
                }
                else
                {
                    SummonTagFlatDamage += Content.Items.Weapons.Summon.Whips.SerpentsTailLash.SerpentsTailLashItem.SummonTagDamage;
                }
            }
            if (markedByUhlansSiegebow)
            {
                // +2 milestone perk raises Siegebow summon tag damage by +1 per rank (+5 -> +6..+12).
                int bonusTagFromRank = 0;
                if (uhlansSiegebowReinforcementLevel >= 2)
                {
                    bonusTagFromRank = Math.Min(7, uhlansSiegebowReinforcementLevel - 1);
                }

                SummonTagFlatDamage += Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowItem.SummonTagDamage + bonusTagFromRank;
            }
            #endregion
            #region Vanilla Whips
            if (markedByLeatherWhip)
            {
                SummonTagFlatDamage += VanillaSummonerItems.LeatherWhipTagDmg;
            }
            if (markedBySnapthorn)
            {
                SummonTagFlatDamage += VanillaSummonerItems.SnapthornTagDmg;
            }
            if (markedBySpinalTap)
            {
                SummonTagFlatDamage += VanillaSummonerItems.SpinalTapTagDmg;
            }
            if (markedByFirecracker)
            {
                SummonTagScalingDamage += VanillaSummonerItems.FirecrackerScalingDmg / 100f;
            }
            if (markedByCoolWhip)
            {
                SummonTagFlatDamage += VanillaSummonerItems.CoolWhipTagDmg;
            }
            if (markedByDurendal)
            {
                SummonTagFlatDamage += VanillaSummonerItems.DurendalTagDmg;
            }
            if (markedByMorningStar)
            {
                SummonTagFlatDamage += VanillaSummonerItems.MorningStarTagDmg;
                SummonTagCriticalStrikeChance += VanillaSummonerItems.MorningStarTagCritChance;
            }
            if (markedByDarkHarvest)
            {
                SummonTagFlatDamage += VanillaSummonerItems.DarkHarvestTagDmg;
            }
            if (markedByKaleidoscope)
            {
                SummonTagFlatDamage += VanillaSummonerItems.KaleidoscopeTagDmg;
                SummonTagCriticalStrikeChance += VanillaSummonerItems.KaleidoscopeTagCritChance;
            }
            #endregion
            #endregion
            #region Summon Tag Damage Calculation and Special Effects
            if (projectile.IsMinionOrSentryRelated)
            {
                #region Minion effects
                foreach (int buffType in npc.buffType)
                {
                    if (BuffID.Sets.IsATagBuff[buffType] && !tsorcFactory.NonWhipTagBuff[buffType])
                    {
                        SummonTagFlatDamage += modPlayerProjectileOwner.EncouragingSummonTagDmg;
                        break;
                    }
                }
                /*if (((Scorched || Shocked || Sunburnt) && (SuperScorchDuration > 0 || SuperShockDuration > 0 || SuperSunburnDuration > 0)) || Awestruck)
                {
                    SummonTagCriticalStrikeChance += ScorchingPoint.SummonTagCrit;
                }*/
                #endregion
                #region Modded Whip Special Effects
                //Crystal Nunchaku Effect located in ModifyIncomingHit
                //Dragoon Lash effect at the bottom
                if (markedByEnchantedWhip && Main.myPlayer == projectileOwner.whoAmI)
                {
                    int StarDamage = (int)projectileOwner.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(EnchantedWhip.BaseDamage * EnchantedWhip.StarDamageScaling / 100f);
                    Vector2 StarVector1 = new Vector2(Main.rand.Next(641), -800) + npc.Center;
                    Vector2 StarVector2 = new Vector2(-Main.rand.Next(641), -800) + npc.Center;
                    int Move = Main.rand.Next(2);
                    switch (Move)
                    {
                        case 0:
                            {
                                Projectile.NewProjectile(Projectile.GetSource_None(), StarVector1, Vector2.One, ModContent.ProjectileType<EnchantedWhipFallingStar>(), StarDamage, 0, Main.myPlayer, npc.whoAmI);
                                break;
                            }
                            case 1:
                            {
                                Projectile.NewProjectile(Projectile.GetSource_None(), StarVector2, Vector2.One, ModContent.ProjectileType<EnchantedWhipFallingStar>(), StarDamage, 0, Main.myPlayer, npc.whoAmI);
                                break;
                            }
                    }
                }     
                if (markedByDominatrix && Main.myPlayer == projectileOwner.whoAmI)
                {
                    int ThornDamage = (int)projectileOwner.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(DominatrixItem.BaseDmg * DominatrixItem.ThornDmgScaling / 100f);
                    Vector2 ThornMovement1 = new Vector2(2, 0);
                    Vector2 ThornMovement2 = new Vector2(-2, 0);
                    Vector2 ThornMovement3 = new Vector2(0, 2);
                    Vector2 ThornMovement4 = new Vector2(0, -2);
                    Vector2 ThornMovement5 = new Vector2(2, 2);
                    Vector2 ThornMovement6 = new Vector2(-2, -2);
                    Vector2 ThornMovement7 = new Vector2(2, -2);
                    Vector2 ThornMovement8 = new Vector2(-2, 2);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement1, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement2, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement3, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement4, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement5, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement6, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement7, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                    Projectile.NewProjectile(Projectile.GetSource_None(), npc.Center, ThornMovement8, ModContent.ProjectileType<DominatrixThorn>(), ThornDamage, 0, Main.myPlayer);
                }
                if (markedByPolarisLeash && Main.myPlayer == projectileOwner.whoAmI)
                {
                    int StarDamage = (int)projectileOwner.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(PolarisLeashItem.BaseDamage * PolarisLeashItem.StarDamageScaling / 100f);
                    Vector2 StarVector1 = new Vector2(Main.rand.Next(641), -800) + npc.Center;
                    Vector2 StarVector2 = new Vector2(-Main.rand.Next(641), -800) + npc.Center;
                    int Move = Main.rand.Next(2);
                    switch (Move)
                    {
                        case 0:
                            {
                                Projectile.NewProjectile(Projectile.GetSource_None(), StarVector1, Vector2.One, ModContent.ProjectileType<PolarisLeashFallingStar>(), StarDamage, 0, Main.myPlayer, npc.whoAmI);
                                break;
                            }
                        case 1:
                            {
                                Projectile.NewProjectile(Projectile.GetSource_None(), StarVector2, Vector2.One, ModContent.ProjectileType<PolarisLeashFallingStar>(), StarDamage, 0, Main.myPlayer, npc.whoAmI);
                                break;
                            }
                    }
                }
                if (markedByDetonationSignal) //Detonation Signal effect
                {
                    int buffIndex = 0;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(Projectile.GetSource_None(), npc.Top, Vector2.Zero, ProjectileID.DD2ExplosiveTrapT2Explosion, 0, 0, Main.myPlayer);
                    }
                    SoundEngine.PlaySound(SoundID.DD2_ExplosiveTrapExplode with { Volume = 1.5f, PitchVariance = 0.3f }, npc.Top);
                    npc.AddBuff(ModContent.BuffType<DetonationSignalBuff>(), DetonationSignal.BonusContactDamageDuration * 60);
                    foreach (int buffType in npc.buffType)
                    {
                        if (buffType == ModContent.BuffType<DetonationSignalDebuff>())
                        {
                            npc.DelBuff(buffIndex);
                        }
                        buffIndex++;
                    }
                }
                if (markedByUhlansSiegebow && uhlansSiegebowPopCooldown <= 0 && Main.myPlayer == projectileOwner.whoAmI)
                {
                    uhlansSiegebowPopCooldown = Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowItem.PowderPopCooldownTicks;
                    int siegebowBaseDamage = Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowItem.BaseDamage;
                    if (Systems.WeaponReinforcement.Enabled
                        && Systems.WeaponReinforcement.TryGetEntry(ModContent.ItemType<Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowItem>(), out Systems.WeaponReinforcementEntry siegebowEntry))
                    {
                        siegebowBaseDamage = Systems.WeaponReinforcement.GetDamageForLevel(siegebowEntry, uhlansSiegebowReinforcementLevel);
                    }

                    float basePopDamage = siegebowBaseDamage
                        * (Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowItem.PowderPopPercent / 100f)
                        * modPlayerProjectileOwner.SummonTagStrength;
                    int popDamage = (int)projectileOwner.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(basePopDamage);
                    if (popDamage < 1)
                    {
                        popDamage = 1;
                    }

                    Projectile.NewProjectile(
                        projectile.GetSource_FromThis(),
                        npc.Center,
                        Vector2.Zero,
                        ModContent.ProjectileType<Content.Items.Weapons.Summon.Whips.UhlansSiegebow.UhlansSiegebowExplosionProj>(),
                        popDamage,
                        1.5f,
                        projectileOwner.whoAmI,
                        1f,
                        uhlansSiegebowReinforcementLevel);
                }
                #endregion
                #region Vanilla Whip Special Effects
                if (markedByFirecracker)
                {
                    int buffIndex = 0;
                    if (Main.myPlayer == projectileOwner.whoAmI)
                    {
                        Projectile.NewProjectile(projectile.GetSource_FromThis(), npc.Center, Vector2.Zero, ProjectileID.FireWhipProj, 0, 0f, projectile.owner);
                    }
                    foreach (int buffType in npc.buffType)
                    {
                        if (buffType == ModContent.BuffType<FirecrackerDebuff>())
                        {
                            npc.DelBuff(buffIndex);
                        }
                        buffIndex++;
                    }
                }
                if (markedByDarkHarvest)
                {
                    if (Main.myPlayer == projectileOwner.whoAmI)
                    {
                        Projectile DarkHarvestProj = Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), npc.Center, Vector2.Zero, ProjectileID.ScytheWhipProj, (int)(20f * SummonTagDamageMultiplier), 0f, projectile.owner, 1f, npc.whoAmI);
                    }
                    Projectile.EmitBlackLightningParticles(npc);
                }
                if (markedByKaleidoscope)
                {
                    ParticleOrchestrator.RequestParticleSpawn(clientOnly: false, ParticleOrchestraType.RainbowRodHit, new ParticleOrchestraSettings
                    {
                        PositionInWorld = npc.Center
                    });
                }
                #endregion

                modifiers.FlatBonusDamage += SummonTagFlatDamage * SummonTagDamageMultiplier * modPlayerProjectileOwner.SummonTagStrength;
                modifiers.ScalingBonusDamage += SummonTagScalingDamage * SummonTagDamageMultiplier;
                modifiers.ArmorPenetration += SummonTagArmorPenetration * modPlayerProjectileOwner.SummonTagStrength;
                FinalSummonCriticalStrikeChance = projectile.CritChance + (SummonTagCriticalStrikeChance * modPlayerProjectileOwner.SummonTagStrength);

                projectileOwner.GetModPlayer<OverCritPlayer>().OverCrit((int)FinalSummonCriticalStrikeChance, projectile.DamageType, ref modifiers, out CritColorTier);

            }
            #endregion

            #region BotC Whip Debuff Damage Scaling (disabled)
            /*int WhipDebuffCounter = 0;
            if (projectile.IsMinionOrSentryRelated && Main.player[Main.myPlayer].GetModPlayer<tsorcRevampPlayer>().BearerOfTheCurse &&
                  projectile.type != ProjectileID.DD2BallistraProj && projectile.type != ProjectileID.DD2ExplosiveTrapT1Explosion && projectile.type != ProjectileID.DD2ExplosiveTrapT2Explosion
                && projectile.type != ProjectileID.DD2ExplosiveTrapT3Explosion && projectile.type != ProjectileID.DD2FlameBurstTowerT1Shot && projectile.type != ProjectileID.DD2FlameBurstTowerT2Shot
                && projectile.type != ProjectileID.DD2FlameBurstTowerT3Shot | projectile.type != ProjectileID.DD2LightningAuraT1 && projectile.type != ProjectileID.DD2LightningAuraT2
                && projectile.type != ProjectileID.DD2LightningAuraT3 && projectile.type != ProjectileID.HoundiusShootiusFireball && projectile.type != ProjectileID.SpiderEgg && projectile.type != ProjectileID.BabySpider
                && projectile.type != ProjectileID.FrostBlastFriendly && projectile.type != ProjectileID.MoonlordTurretLaser && projectile.type != ProjectileID.RainbowCrystalExplosion
                && projectile.type != ModContent.ProjectileType<GaleForceProjectile>())
            {
                foreach (int buffType in npc.buffType)
                {
                    if (BuffID.Sets.IsAnNPCWhipDebuff[buffType])
                    {
                        WhipDebuffCounter++;
                    }
                }
                if (markedBySearingLash && modPlayerProjectileOwner.SearingLashStacks >= 4f)
                {
                    WhipDebuffCounter++;
                }
                if (markedByNightsCracker && modPlayerProjectileOwner.NightsCrackerStacks >= 4f)
                {
                    WhipDebuffCounter++;
                }
                if (markedByTerraFall && modPlayerProjectileOwner.TerraFallStacks >= 4f)
                {
                    WhipDebuffCounter++;
                }
                if (npc.HasBuff(ModContent.BuffType<ScorchingDebuff>()))
                {
                    WhipDebuffCounter--;
                }
                if (npc.HasBuff(ModContent.BuffType<ShockedDebuff>()))
                {
                    WhipDebuffCounter--;
                }
                if (npc.HasBuff(ModContent.BuffType<SunburnDebuff>()))
                {
                    WhipDebuffCounter--;
                }
                if (WhipDebuffCounter > Darksign.WhipDebuffCounterCap)
                {
                    WhipDebuffCounter = Darksign.WhipDebuffCounterCap;
                }
                modifiers.FinalDamage *= 0.1f + (WhipDebuffCounter * Darksign.MinionDamageReductionDecrease / 100f);
            }*/
            #endregion
            if (npc.type == NPCID.DukeFishron && projectileOwner.wet)
            {
                modifiers.FinalDamage *= 2;
            }
            if (npc.type == NPCID.DukeFishron && projectileOwner.wet && projectile.DamageType == DamageClass.Melee)
            {
                modifiers.FinalDamage *= 2;
            }
        }
        // Owl Ring's poise bonus only applies to slow, heavy swings (item.useAnimation), matching the same
        // gate it uses for its damage/crit bonuses. Shared by ModifyHitByItem and OnHitByItem below, which
        // must compute the same poise value for a given hit.
        private static float ApplyOwlRingPoiseBonus(float poiseKnockback, Player player, Item item)
        {
            if (item.useAnimation >= OwlRing.MinSwingTimeForBonus && player.GetModPlayer<tsorcRevampPlayer>().OwlRingEquipped)
            {
                poiseKnockback *= 1f + OwlRing.PoiseDamageBonus / 100f;
            }

            return poiseKnockback;
        }

        // Smough's Crushing Blow: every Nth hit on this enemy deals extra poise damage. These hooks run on the attacker's
        // client, so the counter only sees that client's hits. ModifyHit peeks at it and the landed hit advances it,
        // which keeps both passes on the same poise value.
        private float ApplyCrushingBlowPoise(float poiseKnockback, NPC npc, int playerIndex, bool hitLanded)
        {
            if (playerIndex < 0 || playerIndex >= Main.maxPlayers || !Main.player[playerIndex].GetModPlayer<tsorcRevampPlayer>().SmoughAttackSpeedReduction)
            {
                return poiseKnockback;
            }

            bool isCrushingBlow = crushingBlowHits + 1 >= Content.Items.Armor.SmoughArmor.CrushingBlowHitCount;

            if (hitLanded)
            {
                crushingBlowHits++;

                if (isCrushingBlow)
                {
                    crushingBlowHits = 0;
                    SoundEngine.PlaySound(SoundID.NPCHit4 with { Volume = 0.7f, Pitch = -0.4f }, npc.Center);

                    for (int i = 0; i < 14; i++)
                    {
                        Dust.NewDustPerfect(npc.Center, DustID.Stone, Main.rand.NextVector2Circular(4f, 4f), 0, default, 1.2f);
                    }
                }
            }

            if (isCrushingBlow)
            {
                poiseKnockback *= 1f + Content.Items.Armor.SmoughArmor.CrushingBlowPoiseBonus / 100f;
            }

            return poiseKnockback;
        }

        public override void ModifyHitByItem(NPC npc, Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            // Aim the hit dust burst away from the swinging player (EnemyImpactVFX reads this in HitEffect on this same tick).
            LastImpactHitVector = npc.Center - player.Center;
            LastImpactHitVectorTick = (int)Main.GameUpdateCount;

            // Stalker cloak: hits still land and build poise (a stagger rips the cloak off), but each is capped at 1 damage with
            // the number hidden — the game's minimum, so effectively none. Damage-over-time debuffs still tick.
            if (StalkerCloaked)
            {
                modifiers.SetMaxDamage(1);
                modifiers.HideCombatText();
            }

            // Poise damage scales with the weapon's knockback stat × its per-weapon WeaponPoiseMultiplier lever
            // (see project_poise_stagger_system).
            float poiseKnockback = item.knockBack * item.GetGlobalItem<tsorcInstancedGlobalItem>().WeaponPoiseMultiplier;
            poiseKnockback = ApplyOwlRingPoiseBonus(poiseKnockback, player, item);
            poiseKnockback = ApplyCrushingBlowPoise(poiseKnockback, npc, player.whoAmI, false);
            bool magicGhostHit = ShouldMagicKnockbackGhost(npc, player, item);
            if (magicGhostHit)
            {
                poiseKnockback = Math.Max(poiseKnockback, GhostMagicPoiseKnockbackFloor);
                EnableMagicGhostPoise(npc);
            }
            else if (IsPhysicalGhost(npc))
            {
                return;
            }
            ApplyPoiseToKnockback(npc, poiseKnockback, ref modifiers, player.Center);

            if (npc.type == NPCID.DukeFishron && player.wet)
            {
                modifiers.FinalDamage *= 4;
            }
            /*if (item.DamageType == DamageClass.SummonMeleeSpeed)
            {
                int critLevel = (int)(Math.Floor(player.GetWeaponCrit(player.HeldItem) / 100f));
                if (Main.rand.Next(1, 101) <= player.GetWeaponCrit(player.HeldItem) - (100 * critLevel))
                {
                    modifiers.SetCrit();
                }
                if (critLevel >= 1)
                {
                    modifiers.SetCrit();
                    if (Main.rand.Next(1, 101) <= player.GetWeaponCrit(player.HeldItem) - (100 * critLevel))
                    {
                        modifiers.CritDamage += 1;
                    }
                }
                if (critLevel > 1)
                {
                    for (int i = 1; i < critLevel; i++)
                    {
                        modifiers.CritDamage += 1;
                    }
                }
            }*/
        }
        private static void TriggerNoLosPursuitBoost(NPC npc, Player player)
        {
            if (player == null || !player.active || player.dead)
            {
                return;
            }

            if (!Collision.CanHitLine(npc.Center, 1, 1, player.Center, 1, 1))
            {
                tsorcRevampGlobalNPC globalNPC = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();
                globalNPC.FighterNoLosPursuitBoostTimer = 180;
            }
        }

        // Any hit refreshes the hit-recency clock and, for a large beast, breaks it out of a stale wander back into
        // pursuit ("if it's hit it should re-engage"). Called from both OnHitBy hooks.
        private void RegisterHitForBeast(NPC npc)
        {
            FramesSinceHit = 0;
            if (RequiresFlatGround)
            {
                BeastStale = false;
                BeastUnreachableFrames = 0;
                if (PursuitState == PursuitState.Patrol)
                {
                    PursuitState = PursuitState.Pursue;
                    DisengageTimer = 0;
                }
            }
        }

        public override void OnHitByItem(NPC npc, Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            // Must match the poise damage computed in ModifyHitByItem above.
            float poiseKnockback = item.knockBack * item.GetGlobalItem<tsorcInstancedGlobalItem>().WeaponPoiseMultiplier;
            poiseKnockback = ApplyOwlRingPoiseBonus(poiseKnockback, player, item);
            poiseKnockback = ApplyCrushingBlowPoise(poiseKnockback, npc, player.whoAmI, true);
            bool magicGhostHit = ShouldMagicKnockbackGhost(npc, player, item);
            if (magicGhostHit)
            {
                poiseKnockback = Math.Max(poiseKnockback, GhostMagicPoiseKnockbackFloor);
            }
            // Everything the hit changes in the NPC's AI is server state, but this hook runs only on the attacking client: one
            // report, applied here in singleplayer and sent to the server in multiplayer (see NPCHitReport).
            NPCHitReport report = new NPCHitReport();
            report.NPCIndex = npc.whoAmI;
            report.NPCType = npc.type;
            report.AttackerPlayer = player.whoAmI;
            report.AppliesPoise = magicGhostHit || !IsPhysicalGhost(npc);
            report.PoiseDamage = poiseKnockback;
            report.SourceCenter = player.Center;
            report.DamageDone = damageDone;
            report.MeleeHit = true;
            report.CrossedFleeThreshold = npc.life > npc.lifeMax / 5 && npc.life - damageDone < npc.lifeMax / 5;
            SubmitHitReport(npc, report);

            // After the report: in singleplayer poise is applied first, so a hit that staggers skips the flinch.
            if (magicGhostHit)
            {
                ApplyGhostMagicFlinch(npc, player.Center);
            }
            RestoreMagicGhostKnockback(npc);

            if (!CrystalNunchakuProc && CrystalNunchakuStacks > 0 && markedByCrystalNunchaku)
            {
                CrystalNunchakuStacks -= 1;
            }
        }
        public override void OnHitByProjectile(NPC npc, Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            // Must match the poise damage computed in ModifyHitByProjectile above.
            float poiseKnockback = projectile.knockBack * projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ProjectilePoiseMultiplier;
            poiseKnockback = ApplyCrushingBlowPoise(poiseKnockback, npc, projectile.owner, true);
            bool magicGhostHit = ShouldMagicKnockbackGhost(npc, projectile);
            if (magicGhostHit)
            {
                poiseKnockback = Math.Max(poiseKnockback, GhostMagicPoiseKnockbackFloor);
            }
            // Everything the hit changes in the NPC's AI is server state, but this hook runs only on the projectile owner's
            // client: one report, applied here in singleplayer and sent to the server in multiplayer (see NPCHitReport).
            NPCHitReport report = new NPCHitReport();
            report.NPCIndex = npc.whoAmI;
            report.NPCType = npc.type;
            report.AttackerPlayer = projectile.owner;
            report.AppliesPoise = magicGhostHit || !IsPhysicalGhost(npc);
            report.PoiseDamage = poiseKnockback;
            report.SourceCenter = projectile.Center;
            report.DamageDone = damageDone;
            report.MeleeHit = projectile.DamageType == DamageClass.Melee;
            report.FromProjectile = true;
            report.FriendlyProjectile = projectile.friendly;
            report.CrossedFleeThreshold = npc.life > npc.lifeMax / 5 && npc.life - damageDone < npc.lifeMax / 5;
            SubmitHitReport(npc, report);

            // After the report: in singleplayer poise is applied first, so a hit that staggers skips the flinch.
            if (magicGhostHit)
            {
                ApplyGhostMagicFlinch(npc, projectile.Center);
            }
            RestoreMagicGhostKnockback(npc);

            Player player = Main.player[projectile.owner];
            var modPlayer = player.GetModPlayer<tsorcRevampPlayer>();
            var whipTipHitPlayer = player.GetModPlayer<WhipTipHit>();
            if (projectile.IsMinionOrSentryRelated)
            {
                player.GetModPlayer<OverCritPlayer>().CustomCombatText(npc.Hitbox, damageDone, CritColorTier, hit.Crit);
            }
            
            if (markedByDragoonLash && projectile.IsMinionOrSentryRelated)
            {
                int WhipDamage = (int)player.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(DragoonLash.BaseDamage);
                if (modPlayer.DragoonLashFireBreathTimer >= 1 && Main.myPlayer == player.whoAmI)
                {
                    Projectile Fireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.Flamelash, WhipDamage, 1f, Main.myPlayer, 1);
                }
            }
            if (markedByDragoonLash && projectile.type == ModContent.ProjectileType<DragoonLashProjectile>()) //has to be outside of the main if since this is supposed to also be procced on whip-hit
            {
                int WhipDamage = hit.SourceDamage;
                if (whipTipHitPlayer.Check(projectile, projectile.WhipPointsForCollision, npc.Hitbox))
                {                    
                    Projectile Fireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.Flamelash, WhipDamage, 1f, Main.myPlayer, 1);
                }
                else if (modPlayer.DragoonLashFireBreathTimer >= 1 && Main.myPlayer == player.whoAmI)
                {
                    Projectile Fireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.Flamelash, WhipDamage, 1f, Main.myPlayer, 1);
                }
            }
            if (markedBySupremeDragoonLash && projectile.IsMinionOrSentryRelated)
            {
                int WhipDamage = (int)player.GetTotalDamage(DamageClass.SummonMeleeSpeed).ApplyTo(SupremeDragoonLash.BaseDamage);
                if (modPlayer.SupremeDragoonLashFireBreathTimer >= 1 && Main.myPlayer == player.whoAmI)
                {
                    Projectile RgbFireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.RainbowRodBullet, WhipDamage, 1f, Main.myPlayer, 1);
                }
            }
            if (markedBySupremeDragoonLash && projectile.type == ModContent.ProjectileType<SupremeDragoonLashProjectile>()) //has to be outside of the main if since this is supposed to also be procced on whip-hit
            {
                int WhipDamage = hit.SourceDamage;
                if (whipTipHitPlayer.Check(projectile, projectile.WhipPointsForCollision, npc.Hitbox))
                {                    
                    Projectile RgbFireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.RainbowRodBullet, WhipDamage, 1f, Main.myPlayer, 1);
                }
                else if (modPlayer.SupremeDragoonLashFireBreathTimer >= 1 && Main.myPlayer == player.whoAmI)
                {
                    Projectile RgbFireball = Projectile.NewProjectileDirect(Projectile.GetSource_None(), player.Center, (npc.Center - player.Center) * 0.1f, ProjectileID.RainbowRodBullet, WhipDamage, 1f, Main.myPlayer, 1);
                }
            }
            
            // (The cowardice flee roll moved into ApplyHitReport with the other AI reactions.)

            #region Vanilla Whips applying their modded counterparts
            if (projectile.type == ProjectileID.BlandWhip)
            {
                npc.AddBuff(ModContent.BuffType<LeatherWhipDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.ThornWhip)
            {
                npc.AddBuff(ModContent.BuffType<SnapthornDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
                player.AddBuff(BuffID.ThornWhipPlayerBuff, (int)(ModdedWhipProjectile.DefaultWhipBuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.BoneWhip)
            {
                npc.AddBuff(ModContent.BuffType<SpinalTapDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.FireWhip)
            {
                npc.AddBuff(ModContent.BuffType<FirecrackerDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.CoolWhip)
            {
                npc.AddBuff(ModContent.BuffType<CoolWhipDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
                player.AddBuff(BuffID.CoolWhipPlayerBuff, (int)(ModdedWhipProjectile.DefaultWhipBuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.SwordWhip)
            {
                npc.AddBuff(ModContent.BuffType<DurendalDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
                player.AddBuff(BuffID.SwordWhipPlayerBuff, (int)(ModdedWhipProjectile.DefaultWhipBuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.MaceWhip)
            {
                npc.AddBuff(ModContent.BuffType<MorningStarDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.ScytheWhip)
            {
                npc.AddBuff(ModContent.BuffType<DarkHarvestDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
                player.AddBuff(BuffID.ScytheWhipPlayerBuff, (int)(ModdedWhipProjectile.DefaultWhipBuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            if (projectile.type == ProjectileID.RainbowWhip)
            {
                npc.AddBuff(ModContent.BuffType<KaleidoscopeDebuff>(), (int)(ModdedWhipProjectile.DefaultWhipDebuffDuration * 60 * modPlayer.SummonTagDuration));
            }
            #endregion
            #region Crystal Nunchaku effects
            if (!CrystalNunchakuProc && !(CrystalNunchakuStacks == 0) && !projectile.npcProj && !projectile.trap && markedByCrystalNunchaku && !projectile.IsMinionOrSentryRelated)
            {
                CrystalNunchakuStacks -= 1;
            }
            #endregion
            if (hit.DamageType == DamageClass.Ranged && damageDone > npc.life && modPlayer.BoneRing)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), Main.rand.NextVector2FromRectangle(npc.Hitbox), projectile.velocity, ProjectileID.Bone, projectile.damage / 3, projectile.knockBack, projectile.owner, ai2: 1);
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), Main.rand.NextVector2FromRectangle(npc.Hitbox), projectile.velocity, ProjectileID.Bone, projectile.damage / 3, projectile.knockBack, projectile.owner, ai2: 1);
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), Main.rand.NextVector2FromRectangle(npc.Hitbox), projectile.velocity, ProjectileID.Bone, projectile.damage / 3, projectile.knockBack, projectile.owner, ai2: 1);
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), Main.rand.NextVector2FromRectangle(npc.Hitbox), projectile.velocity, ProjectileID.Bone, projectile.damage / 3, projectile.knockBack, projectile.owner, ai2: 1);
                }
            }
            #region Ranged Weapons
            if (npc.GetGlobalNPC<tsorcRevampGlobalNPC>().ToxicCatDrain && (projectile.type == ModContent.ProjectileType<ToxicCatDetonator>() || projectile.type == ModContent.ProjectileType<ToxicCatExplosion>()))
            {
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().ResetToxicCatBlobs = true;
                int tags;

                bool shockwaveCreated = false;
                for (int i = 0; i < 1000; i++)
                {
                    tags = 0;
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<ToxicCatShot>() && p.ai[0] == 1f && p.timeLeft > 2 && p.ai[1] == npc.whoAmI)
                    {
                        for (int q = 0; q < 1000; q++)
                        {
                            Projectile ñ = Main.projectile[q];
                            if (ñ.active && ñ.type == ModContent.ProjectileType<ToxicCatShot>() && ñ.ai[0] == 1f && ñ.ai[1] == npc.whoAmI)
                            {
                                tags++;
                            }
                        }
                        float volume = (tags * 0.3f) + 0.7f;
                        float pitch = tags * 0.08f;
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item74 with { Volume = volume, Pitch = -pitch }, projectile.Center);

                        p.timeLeft = 2;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Projectile.NewProjectile(player.GetSource_FromThis(), p.Center, npc.velocity, ModContent.ProjectileType<ToxicCatExplosion>(), (int)(projectile.damage * 1.8f), tags + 3, projectile.owner, tags, 0);
                        }
                        int buffindex = npc.FindBuffIndex(ModContent.BuffType<Buffs.ToxicCatDrain>());

                        if (buffindex != -1)
                        {
                            npc.DelBuff(buffindex);
                        }
                    }

                    if (tags > 0 && !shockwaveCreated)
                    {
                        shockwaveCreated = true;
                        if (projectile.type == ModContent.ProjectileType<ToxicCatDetonator>() && Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Projectile.NewProjectile(npc.GetSource_FromThis(), npc.Center, Vector2.Zero, ModContent.ProjectileType<ShockwaveEffect>(), 0, 0, Main.myPlayer, 300 * (tags / 12f), 45 * (tags / 12f));
                        }
                    }

                }
            }

            if (npc.GetGlobalNPC<tsorcRevampGlobalNPC>().ViruCatDrain && (projectile.type == ModContent.ProjectileType<VirulentCatDetonator>() || projectile.type == ModContent.ProjectileType<VirulentCatExplosion>()))
            {
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().ResetViruCatBlobs = true;
                int tags;

                bool shockwaveCreated = false;
                for (int i = 0; i < 1000; i++)
                {
                    tags = 0;
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<VirulentCatShot>() && p.ai[0] == 1f && p.timeLeft > 2 && p.ai[1] == npc.whoAmI)
                    {
                        for (int q = 0; q < 1000; q++)
                        {
                            Projectile ñ = Main.projectile[q];
                            if (ñ.active && ñ.type == ModContent.ProjectileType<VirulentCatShot>() && ñ.ai[0] == 1f && ñ.ai[1] == npc.whoAmI)
                            {
                                tags++;
                            }
                        }
                        float volume = (tags * 0.3f) + 0.7f;
                        float pitch = tags * 0.08f;
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item74 with { Volume = volume, Pitch = -pitch }, projectile.Center);

                        //Main.NewText(pitch);
                        p.timeLeft = 2;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Projectile.NewProjectile(player.GetSource_FromThis(), p.Center, npc.velocity, ModContent.ProjectileType<VirulentCatExplosion>(), (projectile.damage * 2), tags + 3, projectile.owner, tags, 0);
                        }
                        int buffindex = npc.FindBuffIndex(ModContent.BuffType<Buffs.ViruCatDrain>());

                        if (buffindex != -1)
                        {
                            npc.DelBuff(buffindex);
                        }
                    }
                    if (tags > 0 && !shockwaveCreated)
                    {
                        shockwaveCreated = true;
                        if (projectile.type == ModContent.ProjectileType<VirulentCatDetonator>())
                        {
                            if (Main.netMode != NetmodeID.MultiplayerClient)
                            {
                                Projectile.NewProjectile(npc.GetSource_FromThis(), npc.Center, Vector2.Zero, ModContent.ProjectileType<ShockwaveEffect>(), 0, 0, Main.myPlayer, 400 * (tags / 12f), 50 * (tags / 12f));
                            }
                        }
                    }
                }
            }

            if (npc.GetGlobalNPC<tsorcRevampGlobalNPC>().BiohazardDrain && (projectile.type == ModContent.ProjectileType<BiohazardDetonator>() || projectile.type == ModContent.ProjectileType<BiohazardExplosion>()))
            {
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().ResetBiohazardBlobs = true;
                int tags;


                bool shockwaveCreated = false;
                for (int i = 0; i < 1000; i++)
                {
                    tags = 0;
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<BiohazardShot>() && p.ai[0] == 1f && p.timeLeft > 2 && p.ai[1] == npc.whoAmI)
                    {
                        for (int q = 0; q < 1000; q++)
                        {
                            Projectile ñ = Main.projectile[q];
                            if (ñ.active && ñ.type == ModContent.ProjectileType<BiohazardShot>() && ñ.ai[0] == 1f && ñ.ai[1] == npc.whoAmI)
                            {
                                tags++;
                            }
                        }
                        float volume = (tags * 0.3f) + 0.7f;
                        float pitch = tags * 0.08f;

                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item74 with { Volume = volume, Pitch = -pitch }, projectile.Center);

                        p.timeLeft = 2;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Projectile.NewProjectile(player.GetSource_FromThis(), p.Center, npc.velocity, ModContent.ProjectileType<BiohazardExplosion>(), (projectile.damage * 2), tags + 3, projectile.owner, tags, 0);
                        }
                        int buffindex = npc.FindBuffIndex(ModContent.BuffType<Buffs.BiohazardDrain>());

                        if (buffindex != -1)
                        {
                            npc.DelBuff(buffindex);
                        }
                    }
                    if (tags > 0 && !shockwaveCreated)
                    {
                        shockwaveCreated = true;
                        if (projectile.type == ModContent.ProjectileType<BiohazardDetonator>() && Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            Projectile.NewProjectile(npc.GetSource_FromThis(), npc.Center, Vector2.Zero, ModContent.ProjectileType<ShockwaveEffect>(), 0, 0, Main.myPlayer, 500 * (tags / 12f), 60 * (tags / 12f));
                        }
                    }
                }
            }
            #endregion
        }
        public override void ModifyHitPlayer(NPC npc, Player target, ref Player.HurtModifiers modifiers)
        {
            if (PlaguesmithBuff)
            {
                modifiers.FinalDamage *= 1.25f;
            }

            if (WitchkingCurse)
            {
                modifiers.FinalDamage -= Buffs.Debuffs.WitchkingCurse.DamageReduction / 100f;
            }
        }

        /// <summary>True while a Stalker-style cloak is up (hits deal 1 hidden damage but still build poise).</summary>
        public bool StalkerCloaked => CanGoInvisible && InvisibilityStyle == InvisibilityStyle.Stalker && IsInvisible;

        public override bool? CanBeHitByItem(NPC npc, Player player, Item item)
        {
            if (DodgeTimer > 0 || QuickStepTimer > 0) // i-frames during a dodgeroll / standing quick step
            {
                return false;
            }
            return base.CanBeHitByItem(npc, player, item);
        }

        public override bool? CanBeHitByProjectile(NPC npc, Projectile projectile)
        {
            if (DodgeTimer > 0 || QuickStepTimer > 0) // i-frames during a dodgeroll / standing quick step
            {
                return false;
            }
            return base.CanBeHitByProjectile(npc, projectile);
        }
        public override bool? DrawHealthBar(NPC npc, byte hbPosition, ref float scale, ref Vector2 position)
        {
            if (!ModContent.GetInstance<tsorcRevampVisualConfig>().EnemyHealthBars)
            {
                return false;
            }

            if (CanGoInvisible && IsInvisible && !LocalPlayerRevealsInvisibleNPCs())
            {
                return false;
            }

            // Bosses with stagger show health + poise on the bottom boss bar; suppress the duplicate overhead bar.
            if (PoiseMax > 0f && BossStaggerBar.HasActiveBossBar(npc))
            {
                return false;
            }

            return base.DrawHealthBar(npc, hbPosition, ref scale, ref position);
        }

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {

            if (DodgeTimer > 0 && !SuppressDodgeBlink && Main.GameUpdateCount % 10 < 5)
            {
                return false;
            }

            bool preDraw = base.PreDraw(npc, spriteBatch, screenPos, drawColor);

            tsorcRevampGlobalNPC globalNPC = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();

            // Poise bar takes priority over the stamina bar — they share the same container so only one shows at a time.
            // Suppress the overhead bar when the boss's stagger bar is currently mounted on its boss bar.
            bool hideOverheadForBossBar = globalNPC.PoiseMax > 0f && BossStaggerBar.HasActiveBossBar(npc);
            if (!hideOverheadForBossBar)
            {
                if (globalNPC.PoiseBarVisible)
                {
                    GetPoiseBarState(globalNPC, out float poisePercentage, out Color poiseColor, out _, out _);
                    DrawResourceBar(npc, poisePercentage, poiseColor);
                }
                else if (globalNPC.DodgeCooldown != 0)
                {
                    float staminaMax = (int)(300 * (1 - globalNPC.Agility));
                    float staminaCurrent = staminaMax - globalNPC.DodgeCooldown;
                    float staminaPercentage = staminaCurrent / staminaMax;
                    DrawResourceBar(npc, staminaPercentage, new Color(40, 190, 80)); // matches the player's green stamina bar
                }
            }
            return preDraw;
        }

        // Shared by the small overhead stagger bar and the boss-bar stagger bar so state and color rules stay identical.
        // Orange = vulnerable fill, white = hyperarmor or post-stagger immunity, flashing yellow/orange = actively staggered.
        internal static void GetPoiseBarState(
            tsorcRevampGlobalNPC globalNPC,
            out float poisePercentage,
            out Color poiseColor,
            out bool isBroken,
            out bool cantStagger)
        {
            bool poiseImmune = globalNPC.PoiseBreakCooldown > 0 && !globalNPC.EstusDrinking;
            cantStagger = (globalNPC.AttackCommitted && globalNPC.CommittedPoiseFactor <= 0f) || poiseImmune;
            isBroken = globalNPC.StaggerTimer > 0;

            float poiseThreshold = globalNPC.EffectivePoiseMax;
            if (globalNPC.EstusDrinking)
            {
                poiseThreshold = globalNPC.PoiseMax;
            }

            if (poiseThreshold < 1f)
            {
                poiseThreshold = 1f;
            }

            if (isBroken || poiseImmune)
            {
                poisePercentage = 1f;
            }
            else
            {
                poisePercentage = MathHelper.Clamp(globalNPC.Poise / poiseThreshold, 0f, 1f);
            }

            if (isBroken)
            {
                if (Main.GameUpdateCount % 10 < 5)
                {
                    poiseColor = Color.Yellow;
                }
                else
                {
                    poiseColor = Color.Orange;
                }
            }
            else if (cantStagger)
            {
                poiseColor = Color.White;
            }
            else
            {
                poiseColor = Color.Orange;
            }
        }

        /// <summary>Draws the enemy stat bar above the NPC using the shared StaminaBar container. The fill area is split
        /// horizontally: a thin red HEALTH bar on top, and the active resource (green stamina / orange poise) on the
        /// bottom. Only called while the bar should be visible (stagger or dodge active).</summary>
        private static void DrawResourceBar(NPC npc, float resourcePercentage, Color resourceColor)
        {
            resourcePercentage = MathHelper.Clamp(resourcePercentage, 0f, 1f);
            float healthPercentage = MathHelper.Clamp(npc.lifeMax > 0 ? (float)npc.life / npc.lifeMax : 0f, 0f, 1f);

            const float abovePlayer = 45f; // how far above the NPC the bar sits
            Texture2D barFill = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/StaminaBar_full");
            Texture2D barEmpty = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/StaminaBar_empty");

            Point barOrigin = (npc.Center - new Vector2(barEmpty.Width / 2, abovePlayer) - Main.screenPosition).ToPoint();
            Rectangle emptyDestination = new Rectangle(barOrigin.X, barOrigin.Y, barEmpty.Width, barEmpty.Height);

            // The StaminaBar_full sprite is only solid in its bottom rows; use that solid region as the source so the
            // fills stay crisp instead of squishing the (mostly transparent) sprite into a thin sliver.
            Rectangle fillSource = new Rectangle(0, 6, barFill.Width, barFill.Height - 6);

            // Keep the fills strictly inside the container's recessed track so the (drawn-on-top) fills tuck BEHIND the
            // frame's top/left/right border rows. The 39x12 container's track is rows 6-10, cols 6-34 (1px in from the
            // left/right frame and from the track's top border row 5). Health on top, resource below, no gap.
            int fillX = barOrigin.X + 6;          // 1px past the left frame
            int fillWidth = 35 - 6;               // right edge at col 35 = just inside the right cap
            int trackTop = barOrigin.Y + 6;       // leaves row 5 (track top border) uncovered
            const int healthHeight = 2;           // rows 6-7
            const int resourceHeight = 3;         // rows 8-10

            Rectangle healthDestination = new Rectangle(fillX, trackTop, (int)(healthPercentage * fillWidth), healthHeight);
            Rectangle resourceDestination = new Rectangle(fillX, trackTop + healthHeight, (int)(resourcePercentage * fillWidth), resourceHeight);

            Main.spriteBatch.Draw(barEmpty, emptyDestination, Color.White);
            Main.spriteBatch.Draw(barFill, healthDestination, fillSource, Color.Red);
            Main.spriteBatch.Draw(barFill, resourceDestination, fillSource, resourceColor);
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            // Stalker cloaks are near-total: no shimmer afterimages, or the trail would be far easier to see than the body.
            bool drawInvisibleAfterimages = CanGoInvisible && IsInvisible && !LocalPlayerRevealsInvisibleNPCs()
                && InvisibilityStyle != InvisibilityStyle.Stalker;
            if (!drawInvisibleAfterimages && !HasGhostAfterimages && EvasiveAfterimageFadeTicks <= 0)
            {
                return;
            }

            // Only the evasive trail fades: 1 while the dash/step runs, easing to 0 over the fade-out.
            // Invisibility and permanent ghost trails keep their own opacity rules.
            float evasiveFade = 1f;
            if (!drawInvisibleAfterimages && !HasGhostAfterimages)
            {
                float fadeFraction = EvasiveAfterimageFadeTicks / (float)EvasiveAfterimageFadeOutTicks;
                evasiveFade = fadeFraction * fadeFraction;
            }

            Texture2D texture = TextureAssets.Npc[npc.type].Value;
            SpriteEffects effects = npc.spriteDirection < 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            Vector2 drawPosition = npc.Center - screenPos + new Vector2(0f, npc.gfxOffY);
            Vector2 origin = npc.frame.Size() / 2f;
            float time = (float)Main.timeForVisualEffects;
            float baseOpacity = drawInvisibleAfterimages
                ? MathHelper.Clamp((255 - InvisibleAlpha) / 255f, 0.06f, 0.35f)
                : 0.16f;
            float endOpacity = drawInvisibleAfterimages
                ? MathHelper.Clamp((255 - Math.Min(InvisibleAlpha + 20, 250)) / 255f, 0.02f, baseOpacity)
                : 0.03f;
            baseOpacity *= evasiveFade;
            endOpacity *= evasiveFade;

            int trailCount = InvisibilityTrailPositions.Length;
            for (int k = trailCount - 1; k >= 0; k--)
            {
                if (InvisibilityTrailPositions[k] == Vector2.Zero)
                {
                    continue;
                }

                float fade = (trailCount - k) / (float)trailCount;
                Vector2 trailPosition = InvisibilityTrailPositions[k] - screenPos + new Vector2(0f, npc.gfxOffY);
                Color trailColor = Color.White * MathHelper.Lerp(endOpacity, baseOpacity, fade);
                spriteBatch.Draw(texture, trailPosition, npc.frame, trailColor, npc.rotation, origin, npc.scale * (1f - k * 0.035f), effects, 0f);
            }

            UsefulFunctions.StartAdditiveSpritebatch(ref spriteBatch);

            float waveX = (float)Math.Sin(time * 0.16f + npc.whoAmI) * 2.2f;
            float waveY = (float)Math.Cos(time * 0.11f + npc.whoAmI * 0.7f) * 1.4f;
            Color coolEdge = Color.Cyan * (0.5f * baseOpacity);
            Color paleEdge = new Color(150, 230, 255) * (0.32f * baseOpacity);
            Color blueEdge = new Color(80, 180, 255) * (0.45f * baseOpacity);

            spriteBatch.Draw(texture, drawPosition + new Vector2(waveX, waveY), npc.frame, coolEdge, npc.rotation, origin, npc.scale, effects, 0f);
            spriteBatch.Draw(texture, drawPosition - new Vector2(waveY, waveX) * 0.75f, npc.frame, blueEdge, npc.rotation, origin, npc.scale, effects, 0f);
            spriteBatch.Draw(texture, drawPosition + new Vector2((float)Math.Sin(time * 0.31f) * 1.1f, -waveY), npc.frame, paleEdge, npc.rotation, origin, npc.scale, effects, 0f);
            UsefulFunctions.RestartSpritebatch(ref spriteBatch);
        }

        public override void ModifyGlobalLoot(GlobalLoot globalLoot)
        {

            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                List<IItemDropRule> ruleList = globalLoot.Get();
                for (int i = 0; i < ruleList.Count; i++)
                {
                    string s = ruleList[i].ToString();
                    if (s == "Terraria.GameContent.ItemDropRules.MechBossSpawnersDropRule")
                    {
                        globalLoot.Remove(ruleList[i]);
                    }
                }
            }
        }

        public override bool PreKill(NPC npc)
        {
            for (int i = 0; i < tsorcRevamp.BannedItems.Count; i++)
            {
                NPCLoader.blockLoot.Add(tsorcRevamp.BannedItems[i]);
            }

            return base.PreKill(npc);
        }
        /// <summary>
        /// Calculates correct DoT
        /// </summary>
        /// <param name="npcType"></param>
        /// <param name="dotBase">The base damage of the DoT effect</param>
        /// <param name="reducedDragonPotency">Whether Dragon Stone's potency should be reduced for this DoT</param>
        /// <param name="isFire">Whether the DoT effect is fire-related. Determines if the Oiled debuff adds damage to this.</param>
        /// <param name="dragonStoneForbidden">Whether the DoT effect shouldn't be affected by Dragon Stone at all. If true, Dragon Stones buff is not applied to it. </param>
        /// <returns></returns>
        public static float DoDamageOverTime(in NPC npcType, in float dotBase, in bool reducedDragonPotency, in bool isFire, bool dragonStoneForbidden = false)
        {
            float DoTPerSec = dotBase;
            DoTPerSec += DragonStoneNPC.AddDragonStonePotencyDoT(npcType, dotBase, reducedDragonPotency, isFire, dragonStoneForbidden);
            return DoTPerSec;
        }

        public override void UpdateLifeRegen(NPC npc, ref int damage)
        {
            DragonStoneNPC.CustomUpdateLifeRegen(npc, ref damage);
            float dotBase;
            float DoTPerS = 0;

            if (npc.GetGlobalNPC<LiandrysTormentNPC>().Burning)
            {
                dotBase = MathF.Max(npc.lifeMax * LiandrysTormentItem.MaxHealthDmgPerSec / 100f,
                    LiandrysTormentItem.MinDmgPerSec);
                DoTPerS += DoDamageOverTime(npc, dotBase, true, true, true);
            }
            
            if (npc.GetGlobalNPC<MagmaSetNPC>().Ignited)
            {
                dotBase = MagmaHelmet.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, true);
            }

            var runeterraDartsNPC = npc.GetGlobalNPC<RuneterraDartsNPC>();

            DoTPerS += runeterraDartsNPC.DoDOT(npc, Venomized, ToxicShot.BaseDamage);

            DoTPerS += runeterraDartsNPC.DoDOT(npc, Electrified, AlienGun.BaseDamage);

            DoTPerS += runeterraDartsNPC.DoDOT(npc, Irradiated, OmegaSquadRifle.BaseDamage, true);

            DoTPerS += runeterraDartsNPC.DoDOT(npc, IrradiatedByShroom, OmegaSquadRifle.BaseDamage * 1.5f);

            var runeterraGauntletNPC = npc.GetGlobalNPC<RuneterraGauntletNPC>();
            
            DoTPerS += runeterraGauntletNPC.DoDOT(npc, runeterraGauntletNPC.Scorched, ScorchingPoint.BaseDmg, false);

            DoTPerS += runeterraGauntletNPC.DoDOT(npc, runeterraGauntletNPC.Shocked, InterstellarVesselGauntlet.BaseDmg,
                false, false);

            DoTPerS += runeterraGauntletNPC.DoDOT(npc, runeterraGauntletNPC.Sunburnt, CenterOfTheUniverse.BaseDmg, true,
                true);

            DoTPerS += runeterraGauntletNPC.DoDOT(npc, runeterraGauntletNPC.Awestruck, CenterOfTheUniverse.BaseDmg * 3,
                true, true);

            if (DarkInferno)
            {
                dotBase = Buffs.Debuffs.DarkInferno.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, true);

                var N = npc;
                for (int j = 0; j < 6; j++)
                {
                    int dust = Dust.NewDust(N.position, N.width / 2, N.height / 2, 54, (N.velocity.X * 0.2f), N.velocity.Y * 0.2f, 100, default, 1f);
                    Main.dust[dust].noGravity = true;

                    int dust2 = Dust.NewDust(N.position, N.width / 2, N.height / 2, 58, (N.velocity.X * 0.2f), N.velocity.Y * 0.2f, 100, default, 1f);
                    Main.dust[dust2].noGravity = true;
                }
            }

            if (AbyssInferno)
            {
                dotBase = Buffs.Debuffs.AbyssInferno.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, true, true);

                var N = npc;
                if (Main.rand.NextBool(7))
                {
                    int dustIndex = Dust.NewDust(npc.position, npc.width, npc.height, DustID.PinkTorch, 0f, 0f, 100, Color.Pink, 2f);
                    Main.dust[dustIndex].noGravity = false; 
                    Main.dust[dustIndex].velocity *= 1.05f;
                    Main.dust[dustIndex].fadeIn = 1.2f;
                }
                if (Main.rand.NextBool(8)) 
                { 
                    int dustIndex = Dust.NewDust(npc.position, npc.width, npc.height, 223, 0f, 0f, 100, Color.Pink, 1.6f);
                    Main.dust[dustIndex].noGravity = true; 
                    Main.dust[dustIndex].velocity *= 0.99f;
                    Main.dust[dustIndex].fadeIn = 1.2f;
                }
            }

            if (MorgulPoisoning)
            {
                dotBase = Buffs.Debuffs.MorgulPoisoning.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, true, false);

                if (Main.rand.NextBool(10))
                { 
                    Dust.NewDust(npc.position, npc.width, npc.height, DustID.ToxicBubble, npc.velocity.X * 0.2f, npc.velocity.Y * 0.2f, 100, Color.Green, 1.5f);
                }
            }

            if (WitchkingCurse)
            {
                dotBase = Buffs.Debuffs.WitchkingCurse.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, true, false);
                npc.velocity *= 0.95f;
            }

            if (AbyssalSinking)
            {
                npc.velocity *= 0.98f;
            }

            var beetleIdolNPC = npc.GetGlobalNPC<BeetleIdolNPC>();
            beetleIdolNPC.DoDOT(npc, beetleIdolNPC.CCShocked, BeetleIdolItem.BaseDoT, true);

            if (PhazonCorruption)
            {
                dotBase = 21;
                if (tsorcRevampWorld.SuperHardMode)
                {
                    dotBase *= 4;
                    DoTPerS += DoDamageOverTime(npc, dotBase, true, false);
                }
                else
                {
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
                }

                int dust = Dust.NewDust(npc.position, npc.width, npc.height, 185, (npc.velocity.X * 0.2f), npc.velocity.Y * 0.2f, 100, default, 1f);
                Main.dust[dust].noGravity = true;

                int dust2 = Dust.NewDust(npc.position, npc.width, npc.height, DustID.FireworkFountain_Blue, (npc.velocity.X * 0.2f), npc.velocity.Y * 0.2f, 100, default, 1f);
                Main.dust[dust2].noGravity = true;
            }

            if (CrimsonBurn)
            {
                dotBase = CrimsonPotion.BaseDoT;
                if (tsorcRevampWorld.SuperHardMode)
                {
                    dotBase *= 8;
                    DoTPerS += DoDamageOverTime(npc, dotBase, true, true);
                }
                else if (Main.hardMode)
                {
                    dotBase *= 2.5f;
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, true);
                }
                else
                {
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, true);
                }

                var N = npc;
                for (int j = 0; j < 5; j++)
                {
                    int dust = Dust.NewDust(N.position, N.width / 2, N.height / 2, 5, (N.velocity.X * 0.2f), N.velocity.Y * 0.2f, 100, default, 1f);
                    Main.dust[dust].noGravity = false;
                }
            }

            if (ToxicCatDrain)
            {
                int ToxicCatShotCount = 0;

                for (int i = 0; i < 1000; i++)
                {
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<ToxicCatShot>() && p.ai[0] == 1f && p.ai[1] == npc.whoAmI)
                    {
                        ToxicCatShotCount++;
                    }
                }

                if (!NPCID.Sets.ImmuneToRegularBuffs[npc.type])
                {
                    if (ToxicCatShotCount >= 4)
                    { //this is to make it worth the players time stickying more than 3 times
                        //Use 1st N for damage, second N can be used to make it tick faster.
                        dotBase = ToxicCatShotCount * 3f * 1.5f;
                    }
                    else
                    {
                        dotBase = ToxicCatShotCount * 3f;
                    }
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
                }
            }

            if (ViruCatDrain)
            {
                int ViruCatShotCount = 0;

                for (int i = 0; i < 1000; i++)
                {
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<VirulentCatShot>() && p.ai[0] == 1f && p.ai[1] == npc.whoAmI)
                    {
                        ViruCatShotCount++;
                    }
                }

                if (!NPCID.Sets.ImmuneToRegularBuffs[npc.type])
                {
                    if (ViruCatShotCount >= 4)
                    {
                        dotBase = ViruCatShotCount * 5f * 1.5f;
                    }
                    else
                    {
                        dotBase = ViruCatShotCount * 5f;
                    }
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
                }
            }

            if (BiohazardDrain)
            {
                int BiohazardShotCount = 0;

                for (int i = 0; i < 1000; i++)
                {
                    Projectile p = Main.projectile[i];
                    if (p.active && p.type == ModContent.ProjectileType<BiohazardShot>() && p.ai[0] == 1f && p.ai[1] == npc.whoAmI)
                    {
                        BiohazardShotCount++;
                    }
                }

                if (!NPCID.Sets.ImmuneToRegularBuffs[npc.type])
                {
                    if (BiohazardShotCount >= 4)
                    {
                        dotBase = BiohazardShotCount * 9f * 1.5f;
                    }
                    else
                    {
                        dotBase = BiohazardShotCount * 9f;
                    }
                    DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
                }
            }

            if (ElectrocutedEffect)
            {
                dotBase = ElectrocutedBuff.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
            }

            if (ElectrocutedEffect2)
            {
                dotBase = ElectrocutedBuff2.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
            }
            
            if (ElectrocutedEffect3)
            {
                dotBase = ElectrocutedBuff3.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
            }

            if (PolarisElectrocutedEffect)
            {
                dotBase = PolarisElectrocutedBuff.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
            }

            if (CrescentMoonlight)
            {
                dotBase = Buffs.CrescentMoonlight.BaseDoT;
                DoTPerS += DoDamageOverTime(npc, dotBase, false, false);
            }

            if (PlaguesmithBuff)
            {
                if (Main.rand.NextBool(4)) 
                { 
                    int dustIndex = Dust.NewDust(npc.position, npc.width, npc.height, 298, 0f, 0f, 100, default, 1.6f);
                    Main.dust[dustIndex].noGravity = true; 
                    Main.dust[dustIndex].velocity *= 0.99f;
                    Main.dust[dustIndex].fadeIn = 1.2f;
                }
            }
            npc.lifeRegen -= (int)Math.Round(DoTPerS * 2f);
            if (damage <= 0 && DoTPerS > 0)
            {
                damage += (int)Math.Round(DoTPerS) + 1;
            }
            else
            {
                damage += (int)Math.Round(DoTPerS);
            }
        }
        // Miasma buildup per contact hit from Plantera. Plantera's projectiles are in tsorcGlobalProjectile.OnHitPlayer.
        public const int PlanteraBiteMiasmaBuildup = 20;
        public const int PlanteraTentacleMiasmaBuildup = 10;

        public override void OnHitPlayer(NPC npc, Player target, Player.HurtInfo hurtInfo)
        {
            if (PlaguesmithBuff)
            {
                target.AddBuff(BuffID.Venom, 120);
            }
            if (SorrowfulCurse)
            {
                target.AddBuff(BuffID.CursedInferno, 300);
            }

            // Contact hits run on the victim's machine; Apply reports to the server in multiplayer.
            if (npc.type == NPCID.Plantera)
            {
                Buffs.Debuffs.MiasmaBuildup.Apply(target, PlanteraBiteMiasmaBuildup);
            }
            else if (npc.type == NPCID.PlanterasTentacle)
            {
                Buffs.Debuffs.MiasmaBuildup.Apply(target, PlanteraTentacleMiasmaBuildup);
            }
        }

        // Vanilla ammo that vanilla shopkeepers sell for coins, repriced in Dark Souls per single round (one shop click = one round).
        // Makes ammo a soul cost like the mod's own ammo recipes: ~1 DS/shot early, 2 for better rounds, 3-6 for rockets/cannonballs.
        // Bombs and Dynamite are left on coins because they double as mining tools.
        private static readonly Dictionary<int, int> VanillaAmmoDarkSoulPrices = new Dictionary<int, int>()
        {
            { ItemID.WoodenArrow, 1 },
            { ItemID.Shuriken, 1 },
            { ItemID.ThrowingKnife, 1 },
            { ItemID.MusketBall, 1 },
            { ItemID.EmptyBullet, 1 },
            { ItemID.SilverBullet, 2 },
            { ItemID.TungstenBullet, 2 },
            { ItemID.UnholyArrow, 2 },
            { ItemID.HellfireArrow, 2 },
            { ItemID.Grenade, 20 },
            { ItemID.Nail, 3 },
            { ItemID.RocketI, 3 },
            { ItemID.RocketII, 4 },
            { ItemID.RocketIII, 4 },
            { ItemID.RocketIV, 5 },
            { ItemID.ClusterRocketI, 5 },
            { ItemID.ClusterRocketII, 6 },
            { ItemID.Cannonball, 5 },
        };

        public override void ModifyShop(NPCShop shop)
        {
            // Every vanilla shopkeeper (Merchant, Arms Dealer, Demolitionist, Cyborg, Pirate, Skeleton Merchant...) gets
            // the Dark Soul ammo prices. Entry.Item is the template each opened shop clones, so editing it reprices every visit.
            if (shop.NpcType < NPCID.Count)
            {
                foreach (NPCShop.Entry entry in shop.ActiveEntries)
                {
                    if (VanillaAmmoDarkSoulPrices.TryGetValue(entry.Item.type, out int darkSoulPrice))
                    {
                        entry.Item.shopCustomPrice = darkSoulPrice;
                        entry.Item.shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId;
                    }
                }
            }

            switch (shop.NpcType)
            {
                case NPCID.Merchant:
                    {
                        shop.Add(ItemID.Bottle);
                        break;
                    }
                case NPCID.DyeTrader:
                    {
                        //Basic dyes (most others can be crafted from a combination of these)
                        int price = 25;
                        shop.Add(new Item(ItemID.RedDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.OrangeDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.YellowDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.LimeDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.GreenDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.TealDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.CyanDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.SkyBlueDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.BlueDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.PurpleDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.VioletDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.PinkDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.BlackDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        price = 125;

                        //Special Dyes (Aka the cool ones)
                        shop.Add(new Item(ItemID.FogboundDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.MushroomDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.PurpleOozeDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.ReflectiveDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.ReflectiveObsidianDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.ShadowDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.MirageDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.TwilightDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.BurningHadesDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.ShadowflameHadesDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.PhaseDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.ShiftingSandsDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        shop.Add(new Item(ItemID.GelDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.LivingFlameDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.LivingRainbowDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.LivingOceanDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ItemID.MidnightRainbowDye)
                        {
                            shopCustomPrice = price,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });


                        break;
                    }
                case NPCID.SkeletonMerchant:
                    {
                        shop.Add(new Item(ModContent.ItemType<Firebomb>())
                        {
                            shopCustomPrice = 25,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });

                        shop.Add(new Item(ModContent.ItemType<EternalCrystal>())
                        {
                            shopCustomPrice = 10000,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        break;
                    }
                case NPCID.GoblinTinkerer:
                    {
                        shop.Add(new Item(ModContent.ItemType<Pulsar>())
                        {
                            shopCustomPrice = 4000,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });


                        shop.Add(new Item(ModContent.ItemType<ToxicCatalyzer>())
                        {
                            shopCustomPrice = 4000,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        break;
                    }
                case NPCID.Dryad:
                    {
                        shop.Add(new Item(ModContent.ItemType<SeedBag>())
                        {
                            shopCustomPrice = 25,
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        },
                        new Condition("", () => Main.LocalPlayer.HasItem(ItemID.Blowpipe) || Main.LocalPlayer.HasItem(ItemID.Blowgun) || Main.LocalPlayer.HasItem(ModContent.ItemType<ToxicShot>()) || Main.LocalPlayer.HasItem(ModContent.ItemType<AlienGun>()) || Main.LocalPlayer.HasItem(ModContent.ItemType<OmegaSquadRifle>())));
                        break;
                    }
                case NPCID.Mechanic:
                    {
                        foreach (NPCShop.Entry item in shop.ActiveEntries)
                        {
                            item.AddCondition(new Condition("", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode));
                        }

                        shop.Add(new Item(ModContent.ItemType<LoveRing>())
                        {
                            shopCustomPrice = 100000, 
                            shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
                        });
                        break;
                    }
                case NPCID.Cyborg:
                    {
                        foreach (NPCShop.Entry item in shop.ActiveEntries)
                        {
                            if (item.Item.type == ItemID.DryRocket)
                            {
                                item.AddCondition(new Condition("", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode));
                            }
                            if (item.Item.type == ItemID.WetRocket)
                            {
                                item.AddCondition(new Condition("", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode));
                            }
                            if (item.Item.type == ItemID.LavaRocket)
                            {
                                item.AddCondition(new Condition("", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode));
                            }
                            if (item.Item.type == ItemID.HoneyRocket)
                            {
                                item.AddCondition(new Condition("", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode));
                            }
                        }
                        break;
                    }
                default: break;
            }
        }

        public override void SetDefaults(NPC npc)
        {
            //Set the default value of each if it has not been custom-tuned
            if (npc.boss)
            {
                //Disables all of them by default for bosses
                //Can be re-enabled in that specific bosses SetDefaults by giving these another value there
                if (Aggression == -1)
                {
                    Aggression = 0.0000001f;
                }
                if (Patience == -1)
                {
                    Patience = 1;
                }
                if (Cowardice == -1)
                {
                    Cowardice = 0;
                }
                if (Adeptness == -1)
                {
                    Adeptness = 0;
                }
                if (Swiftness == -1)
                {
                    Swiftness = 1;
                }
                if (CastingSpeed == -1)
                {
                    CastingSpeed = 1;
                }
                if (Strength == -1)
                {
                    Strength = 1;
                }
                if (Agility == -1)
                {
                    Agility = 0;
                }
            }
            else
            {
                if (Aggression == -1)
                {
                    Aggression = Main.rand.NextFloat(0.00001f, 2.5f);
                }
                if (Patience == -1)
                {
                    Patience = Main.rand.NextFloat(0.5f, 2);
                }
                // Puppets and knights never flee at low HP. They have no flee movement, so a Fleeing roll only shut off
                // every attack for the rest of the fight (CanStartAttack / the melee gate refuse while Fleeing).
                bool neverFlees = npc.ModNPC is PuppetNPC
                    || npc.type == ModContent.NPCType<Enemies.Knight.RingedKnight>()
                    || npc.type == ModContent.NPCType<Enemies.Lothric.LothricBlackKnight>()
                    || npc.type == ModContent.NPCType<Enemies.Lothric.LothricKnight>()
                    || npc.type == ModContent.NPCType<Enemies.Lothric.LothricSpearKnight>();
                if (neverFlees)
                {
                    Cowardice = 0;
                }
                else if (Cowardice == -1)
                {
                    Cowardice = Main.rand.NextFloat(0, 0.3f);
                }
                if (Adeptness == -1)
                {
                    Adeptness = Main.rand.NextFloat(0, 0.3f);
                }
                if (Swiftness == -1)
                {
                    Swiftness = Main.rand.NextFloat(0.7f, 1.3f);
                }
                if (CastingSpeed == -1)
                {
                    CastingSpeed = Main.rand.NextFloat(0.6f, 1.4f);
                }
                if (Strength == -1)
                {
                    Strength = Main.rand.NextFloat(0.85f, 1.2f);
                }
                if (Agility == -1)
                {
                    Agility = Main.rand.NextFloat(0.2f, 0.6f);
                }
            }

            // New Enemy Balance: regular enemies registered in Systems/EnemyBalance.cs get their health here, world-progress
            // scaling included (Systems/ProgressionScaling.cs), so the SHM block below skips them. Vanilla types are done at the
            // end of VanillaChanges.SetDefaults instead, after its absolute lifeMax values.
            if (npc.type >= NPCID.Count)
            {
                EnemyBalance.ApplyEnemySetDefaults(npc);
            }

            //Only mess with it if it's one of our bosses
            if (npc.ModNPC != null && npc.ModNPC.Mod == ModLoader.GetMod("tsorcRevamp"))
            {
                if (npc.boss && !Main.expertMode)
                {
                    //Bosses are 1.3x weaker in normal mode
                    //Doing it like this means we can simply set npc.lifeMax to exactly value we want their expert mode health to be, saving us a headache.
                    //Rounded, because casting to an int truncates it which causes slight inaccuracies later on
                    npc.lifeMax = (int)Math.Round(npc.lifeMax / 1.3f);
                }

                // SHM-namespace classes (Gwyn excluded): HP follows the SHM ramp (1.0-1.5), defense the subtle one (1.0-1.2).
                // Registry enemies already got the HP ramp from ProgressionScaling.LifeScale. Damage is not scaled here: every
                // enemy hit on a player is scaled in ProgressionScalingPlayer instead. Bosses now get this in Normal worlds too;
                // it used to sit in the else of the Normal-boss branch above, so Normal-mode SHM bosses never ramped.
                bool isShmNative = npc.ModNPC.GetType().Namespace.Contains("SuperHardMode")
                    && npc.ModNPC.GetType() != typeof(NPCs.Bosses.SuperHardMode.Gwyn);

                if (isShmNative)
                {
                    bool lifeFromRegistry = EnemyBalance.TryGetEnemyExpertHp(npc.type, out _);

                    // Summoned CrystalSentry has an explicitly fixed HP (CrystalSentry.FixedLife) in every world tier.
                    bool hasFixedLife = npc.ModNPC is NPCs.Enemies.SuperHardMode.CrystalSentry;

                    if (!lifeFromRegistry && !hasFixedLife)
                    {
                        npc.lifeMax = (int)(tsorcRevampWorld.SHMScale * npc.lifeMax);
                    }

                    npc.defense = (int)(tsorcRevampWorld.SubtleSHMScale * npc.defense);
                }
            }

            // Poise/stagger rollout: apply the central tuning table LAST so it's the source of truth for these enemies'
            // knockback-resist (flinch dial) + PoiseMax. Knights configure themselves in-file and aren't listed here.
            if (PoiseProfiles.TryGetValue(npc.type, out var poiseProfile))
            {
                npc.knockBackResist = poiseProfile.knockBackResist;
                PoiseMax = poiseProfile.poiseMax;
                PoiseDecayTicks = poiseProfile.decayTicks;
            }
            else if (npc.ModNPC is Invaders.PuppetNPC)
            {
                // Every puppet-style invader can channel Estus and must therefore have a poise
                // meter so the player can interrupt that channel. Per-NPC tuning set in the
                // content class remains authoritative; this only fills missing profiles.
                if (PoiseMax <= 0f)
                {
                    PoiseMax = npc.boss ? 120f : 30f;
                }
                if (npc.knockBackResist <= 0f)
                {
                    npc.knockBackResist = npc.boss ? 0.15f : 0.35f;
                }
            }

            if (npc.type == NPCID.TheDestroyer)
            {
                // Hull hits feed the head at a reduced share (piercing weapons hit many segments). Its stagger drops
                // the head to the floor and ends itself (StaggerUpperBoundTicks is only the cap).
                SegmentPoiseShare = Bosses.TheDestroyer.TheDestroyer.StaggerSegmentPoiseShare;
                StaggerOwnsMovement = true;
                StaggerDurationTicks = Bosses.TheDestroyer.TheDestroyer.StaggerUpperBoundTicks;
            }

            if (PoiseExcluded.Contains(npc.type))
            {
                PoiseMax = 0f;
            }

            // Bosses hold a stagger for 3s by default (2s for everything else). A boss that set its own length in
            // SetDefaults keeps it. The break cooldown keeps the same recovery window after the stun.
            // Invaders get the same 3s stun.
            bool isInvader = npc.ModNPC is Invaders.PuppetNPC invaderPuppet && invaderPuppet.IsInvader;
            if ((npc.boss || isInvader) && PoiseMax > 0f && StaggerDurationTicks == DefaultStaggerDurationTicks)
            {
                StaggerDurationTicks = BossStaggerDurationTicks;
                PoiseBreakCooldownTicks = Math.Max(PoiseBreakCooldownTicks, BossStaggerDurationTicks + 240);
            }

            // Big bars and invaders use the high-poise fast drain, including those that set their bar in-file. An entry
            // already tuned slower keeps its own number.
            if (isInvader || PoiseMax >= HighPoiseThreshold)
            {
                PoiseDecayTicks = Math.Max(PoiseDecayTicks, HighPoiseDecayTicks);
            }
        }

        //This method lets us scale the stats of NPC's in expert mode.
        public override void ApplyDifficultyAndPlayerScaling(NPC npc, int numPlayers, float balance, float bossAdjustment)/* tModPorter Note: bossLifeScale -> balance (bossAdjustment is different, see the docs for details) */
        {
            if (Main.player[1] != null && Main.player[1].active && Main.player[1].name == "MPTestDummy")
            {
                numPlayers -= 1;
            }

            // Puppet enemies are included even when they aren't bosses: they only entered this
            // pipeline at all because PostSetupContent flags them NeedsExpertScaling (see
            // EnablePuppetDifficultyScaling), and without the halving below vanilla's 2x expert
            // life multiplier would silently double every puppet's authored lifeMax.
            bool isModNPC = npc.ModNPC != null && npc.ModNPC.Mod == ModLoader.GetMod("tsorcRevamp");
            bool scalesLikeBoss = npc.boss || (npc.ModNPC is Invaders.PuppetNPC puppet && puppet.UsesPuppetDifficultyScaling);

            if (isModNPC && scalesLikeBoss)
            {
                //Counter expert mode automatic scaling
                npc.lifeMax = (int)Math.Round(npc.lifeMax / 2f);

                //Add 70% to the boss's health per extra player
                //npc.lifeMax = (int)Math.Round(npc.lifeMax * (1f + (0.7f * ((float)bossLifeScale - 1f))));

                //Add our scaling
                npc.lifeMax = (int)(npc.lifeMax * (1f + ((numPlayers - 1f) * .4f))); // was .5

                // Master-mode HP trim. bossAdjustment is vanilla's 0.85 in Master and 1.0 otherwise, so Master lands at
                // 1.275x authored instead of 1.5x. Deliberately NOT multiplied by `balance`: the line above is already
                // the multiplayer scaling, and applying balance too would count it twice.
                npc.lifeMax = (int)(npc.lifeMax * bossAdjustment);
                return;
            }

            // Regular mod enemies: the same Master trim as bosses but from the EnemyBalance constant, and with no
            // multiplayer scaling (enemies never had any). Registry enemies get it in EnemyBalance.ModeScaledLife
            // instead, because EnemyBalanceNPC overwrites lifeMax with the registry value after this hook may have run.
            bool isRegularEnemy = isModNPC && !npc.friendly && !npc.townNPC;
            bool isRegistryEnemy = EnemyBalance.TryGetEnemyExpertHp(npc.type, out _);

            if (isRegularEnemy && !isRegistryEnemy && Main.masterMode)
            {
                npc.lifeMax = (int)(npc.lifeMax * EnemyBalance.MasterEnemyLifeScale);
            }
        }
        public override void HitEffect(NPC npc, NPC.HitInfo hit)
        {
            if (!Main.dedServ)
            {
                EnemyImpactVFX.Spawn(npc, hit, this);
            }

        }

        public override void DrawEffects(NPC npc, ref Color drawColor)
        {
            if (ElectrocutedEffect)
            {
                int dust = Dust.NewDust(npc.position, npc.width, npc.height, 226, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .4f);
                Main.dust[dust].noGravity = true;
            }

            if (ElectrocutedEffect2)
            {
                int dust = Dust.NewDust(npc.position, npc.width, npc.height, 226, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .45f);
                Main.dust[dust].noGravity = true;
            }

            if (ElectrocutedEffect3)
            {
                int dust = Dust.NewDust(npc.position, npc.width, npc.height, 226, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .5f);
                Main.dust[dust].noGravity = true;
            }

            if (MorgulPoisoning)
            {
                drawColor = Color.Lerp(drawColor, Color.Green, 0.25f);

                if (Main.rand.NextBool(5)) 
                { 
                    int dustIndex = Dust.NewDust(npc.position, npc.width, npc.height, DustID.ToxicBubble, 0f, 0f, 100, Color.Green, 2f);
                    Main.dust[dustIndex].noGravity = true; 
                    Main.dust[dustIndex].velocity *= 0.75f;
                    Main.dust[dustIndex].fadeIn = 1.3f; 
                }
            }

            if (PolarisElectrocutedEffect)
            {
                for (int i = 0; i < 2; i++)
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 226, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .4f);
                    Main.dust[dust].noGravity = true;
                }
                if (Main.rand.NextBool(2))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 226, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .4f);
                    Main.dust[dust].noGravity = false;
                }
            }

            if (ToxicCatDrain)
            {
                drawColor = Color.LimeGreen;
                Lighting.AddLight(npc.position, 0.125f, 0.23f, 0.065f);

                if (Main.rand.NextBool(10))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 74, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .8f); ;
                    Main.dust[dust].velocity *= 0f;
                    Main.dust[dust].noGravity = true;
                    Main.dust[dust].velocity += npc.velocity;
                    Main.dust[dust].fadeIn = 1f;
                }
            }

            if (ViruCatDrain)
            {
                drawColor = Color.LimeGreen;
                Lighting.AddLight(npc.position, 0.125f, 0.23f, 0.065f);

                if (Main.rand.NextBool(6))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 74, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), .8f); ;
                    Main.dust[dust].velocity *= 0f;
                    Main.dust[dust].noGravity = true;
                    Main.dust[dust].velocity += npc.velocity;
                    Main.dust[dust].fadeIn = 1f;
                }
            }

            if (BiohazardDrain)
            {
                drawColor = Color.LimeGreen;
                Lighting.AddLight(npc.position, 0.125f, 0.23f, 0.065f);

                if (Main.rand.NextBool(2))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 74, npc.velocity.X * 0f, -2f, 100, default(Color), .8f); ;
                    Main.dust[dust].velocity *= 0f;
                    Main.dust[dust].noGravity = true;
                    Main.dust[dust].velocity += npc.velocity;
                    Main.dust[dust].fadeIn = 1f;
                }
            }

            if (WitchkingCurse)
            {
                drawColor = Color.OrangeRed;
                Lighting.AddLight(npc.position, 0.23f, 0.125f, 0.065f);

                if (Main.rand.NextBool(6))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 5, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), 1f); ;
                    Main.dust[dust].velocity *= 0f;
                    Main.dust[dust].noGravity = true;
                    Main.dust[dust].velocity += npc.velocity;
                    Main.dust[dust].fadeIn = 1f;
                }
            }

            if (AbyssalSinking)
            {
                Lighting.AddLight(npc.position, 0.015f, 0.155f, 0.165f);
                if (Main.rand.NextBool(6))
                {
                    int dust = Dust.NewDust(npc.position, npc.width, npc.height, 217, npc.velocity.X * 0f, npc.velocity.Y * 0f, 100, default(Color), 1.8f); ;
                    Main.dust[dust].velocity *= 0.5f;
                    Main.dust[dust].noGravity = false;
                    Main.dust[dust].velocity += npc.velocity;
                    Main.dust[dust].fadeIn = 1f;
                }
            }

            if (CrescentMoonlight)
            {
                drawColor = Color.White;

                int dust = Dust.NewDust(npc.position, npc.width, npc.height, 164, npc.velocity.X * 0f, 0f, 100, default(Color), 1f); ;
                Main.dust[dust].velocity *= 0f;
                Main.dust[dust].noGravity = false;
                Main.dust[dust].velocity += npc.velocity;
            }
        }

        //AIWorm(NPC npc, int headType, int[] bodyTypes, int tailType, int wormLength = 3, float partDistanceAddon = 0f, float maxSpeed = 8f, float gravityResist = 0.07f, bool fly = false, bool split = false, bool ignoreTiles = false, bool spawnTileDust = true, bool soundEffects = true)

        /*
                 * A cleaned up (and edited) copy of Worm AI.

                 * headType/tailType : the type of the head, body, and tail of the worm, respectively.
                 * bodyTypes: An array of the body types. NOTE: Array must at least be as long as the body length - 2!
                 * wormLength : the total length of the worm.
                 * partDistanceAddon : and addon to the distance between parts of the worm.
                 * maxSpeed : the fastest the worm can accellerate to.
                 * gravityResist : how much resistance on the X axis the worm has when it is out of tiles. was 0.07f
                    //higher values cause the wvyern's 'gravity' towards the player to increase
                    //lower values basically == longer passes
                 * fly : If true, acts like a Wvyern.
                 * split : If true, worm will split when parts of it die.
                 * ignoreTiles : If true, Allows the worm to move outside of tiles as if it were in them. (ignored if fly is true)
                 * spawnTileDust : If true, worm will spawn tile dust when it digs through tiles.
                 * soundEffects : If true, will produce a digging sound when nearing the player.

                 * that array works like this: say you have a worm that is 5 segments long
                 * you would make the body array have 3 ids in it and they would go in order they would appear on the worm from the head
                 * the array *must* be 2 less than the total length of the worm or it will not work
        */


        //ai[0] = ID of piece behind it
        //ai[1] = ID of piece ahead of it
        //ai[2] = Relates to length of worms
        //ai[3] = ID of worm head
        //npc.localAI[0] = place in the queue to sync itself, used to spread the syncing out
        #region AIWorm
        public static void AIWorm(NPC npc, int headType, int[] bodyTypes, int tailType, int wormLength = 3, float partDistanceAddon = 0f, float maxSpeed = 8f, float gravityResist = 0.07f, bool fly = false, bool split = false, bool ignoreTiles = false, bool spawnTileDust = true, bool soundEffects = true)
        {
            //Flip sprite so it's always facing the right way            
            if (npc.type == headType)
            {
                if (npc.velocity.X < 0f || Math.Abs(npc.velocity.X) < 0.1f)
                {
                    npc.spriteDirection = 1;
                }
                else if (npc.velocity.X > 0f)
                {
                    npc.spriteDirection = -1;
                }
            }
            else
            {
                if (npc.position.X > Main.npc[(int)npc.ai[1]].position.X || Math.Abs(npc.position.X - Main.npc[(int)npc.ai[1]].position.X) < 0.1f)
                {
                    npc.spriteDirection = 1;
                }
                if (npc.position.X < Main.npc[(int)npc.ai[1]].position.X)
                {
                    npc.spriteDirection = -1;
                }
            }
            // Rebuild shared health on clients too. Slot zero is a valid head in the synced ai[3] link.
            if (split)
            {
                npc.realLife = -1;
            }
            else
            {
                npc.realLife = npc.type == headType ? npc.whoAmI : (int)npc.ai[3];
            }

            //Don't do *any* spawning if we're a multiplayer client
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                //Tick down the sync counter, and if it hits 1 then sync them.
                if (npc.localAI[0] == 1 && npc.localAI[0] > 0)
                {
                    npc.netUpdate = true;
                    npc.localAI[0] = -1;
                }
                else
                {
                    npc.localAI[0]--;
                }

                //And the piece behind it does not exist
                if (npc.ai[0] == 0f)
                {
                    //If we're a head and flying type, spawn the rest of the worm
                    if (fly && npc.type == headType)
                    {
                        //Set its the head's head id, actual health, and ID to itself
                        npc.ai[3] = (float)npc.whoAmI;
                        npc.realLife = npc.whoAmI;

                        //Store the head's index in npcID. This will get updated as we go through each piece.
                        int npcID = npc.whoAmI;

                        //Spawn the rest of the worm. For each piece...
                        for (int m = 0; m < wormLength - 1; m++)
                        {
                            //If we're the last piece, make the worm type the tail. If not, make it the body type corrosponding to its position on the list
                            int npcType = (m == wormLength - 2 ? tailType : bodyTypes[m]);

                            //Spawn the npc
                            int newnpcID = NPC.NewNPC(npc.GetSource_FromAI(), (int)(npc.Center.X), (int)(npc.Center.Y), npcType, npc.whoAmI);

                            //Set the new piece's Head ID to the head
                            Main.npc[newnpcID].ai[3] = (float)npc.whoAmI;

                            //Set its real health to the head's
                            Main.npc[newnpcID].realLife = npc.whoAmI;

                            //Set its "previous piece id" to the id of the previous spawned piece
                            Main.npc[newnpcID].ai[1] = (float)npcID;

                            //Set the previous piece's "next piece id" to the id of the newly spawned piece
                            Main.npc[npcID].ai[0] = (float)newnpcID;

                            //Set their localAI to a number that grows as each segment is spawned
                            Main.npc[npcID].localAI[0] = 2 + (m * 2);

                            //Ask the server to sync it right away (might be triggering the net spam limit and causing the issues!!)
                            //NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, newnpcID);

                            //Store the current piece's ID in npcID, so that the next piece can use it
                            npcID = newnpcID;
                        }
                        //Immediately update
                        npc.netUpdate = true;
                    }
                    //If we're a grounded type and not the tail, just spawn the piece behind itself
                    else if (npc.type != tailType)
                    {
                        if (npc.type == headType)
                        {
                            if (!split)
                            {
                                npc.ai[3] = (float)npc.whoAmI;
                                npc.realLife = npc.whoAmI;
                            }
                            npc.ai[2] = (float)(wormLength - 2);
                            int nextPiece = (bodyTypes.Length == 0 ? tailType : bodyTypes[0]);
                            npc.ai[0] = (float)NPC.NewNPC(npc.GetSource_FromAI(), (int)(npc.Center.X), (int)(npc.Center.Y), nextPiece, npc.whoAmI);
                        }
                        else
                        if ((npc.type != headType && npc.type != tailType) && npc.ai[2] > 0f)
                        {
                            npc.ai[0] = (float)NPC.NewNPC(npc.GetSource_FromAI(), (int)(npc.Center.X), (int)(npc.Center.Y), bodyTypes[wormLength - 3 - (int)npc.ai[2]], npc.whoAmI);
                        }
                        else
                        {
                            npc.ai[0] = (float)NPC.NewNPC(npc.GetSource_FromAI(), (int)(npc.Center.X), (int)(npc.Center.Y), tailType, npc.whoAmI);
                        }
                        if (!split)
                        {
                            Main.npc[(int)npc.ai[0]].ai[3] = npc.ai[3];
                            Main.npc[(int)npc.ai[0]].realLife = npc.realLife;
                        }
                        Main.npc[(int)npc.ai[0]].ai[1] = (float)npc.whoAmI;
                        Main.npc[(int)npc.ai[0]].ai[2] = npc.ai[2] - 1f;
                        npc.netUpdate = true;
                    }
                }

                //if npc can split, check if pieces are dead and if so split.
                if (split)
                {
                    //If the piece in front and behind it are dead, then die too
                    if (!Main.npc[(int)npc.ai[1]].active && !Main.npc[(int)npc.ai[0]].active)
                    {
                        npc.life = 0;
                        npc.HitEffect(0, 10.0);
                        npc.active = false;
                    }

                    //If it's a head and the piece behind it dies, then die
                    if (npc.type == headType && !Main.npc[(int)npc.ai[0]].active)
                    {
                        npc.life = 0;
                        npc.HitEffect(0, 10.0);
                        npc.active = false;
                    }

                    //If it's a tail and the piece in front of it dies, then die
                    if (npc.type == tailType && !Main.npc[(int)npc.ai[1]].active)
                    {
                        npc.life = 0;
                        npc.HitEffect(0, 10.0);
                        npc.active = false;
                    }

                    //If the piece isn't a head or tail, and the piece in front of it dies, then become a head
                    if ((npc.type != headType && npc.type != tailType) && !Main.npc[(int)npc.ai[1]].active)
                    {
                        npc.type = headType;
                        int npcID = npc.whoAmI;
                        float lifePercent = (float)npc.life / (float)npc.lifeMax;
                        float lastPiece = npc.ai[0];
                        npc.SetDefaults(npc.type);
                        npc.life = (int)((float)npc.lifeMax * lifePercent);
                        npc.ai[0] = lastPiece;
                        npc.netUpdate = true;
                        npc.whoAmI = npcID;
                    }

                    //If the piece isn't a head or tail, and the piece behind it dies, then become a head
                    else if ((npc.type != headType && npc.type != tailType) && !Main.npc[(int)npc.ai[0]].active)
                    {
                        npc.type = tailType;
                        int npcID = npc.whoAmI;
                        float lifePercent = (float)npc.life / (float)npc.lifeMax;
                        float lastPiece = npc.ai[1];
                        npc.SetDefaults(npc.type);
                        npc.life = (int)((float)npc.lifeMax * lifePercent);
                        npc.ai[1] = lastPiece;
                        npc.netUpdate = true;
                        npc.whoAmI = npcID;
                    }
                }

                //If it can't split, die if it is incomplete 
                else
                {
                    //If it's not a head and the piece in front of it is dead (or the wrong aiStyle, just in-case a new npc took its slot) then die
                    if (npc.type != headType && (!Main.npc[(int)npc.ai[1]].active || Main.npc[(int)npc.ai[1]].aiStyle != npc.aiStyle))
                    {
                        npc.life = 0;
                        npc.HitEffect(0, 10.0);

                        npc.active = false;
                    }

                    //If it's not a tail and the piece behind it is dead then die
                    if (npc.type != tailType && (!Main.npc[(int)npc.ai[0]].active || Main.npc[(int)npc.ai[0]].aiStyle != npc.aiStyle))
                    {
                        npc.life = 0;
                        npc.HitEffect(0, 10.0);

                        npc.active = false;
                    }
                }
                /**
                if (!npc.active && Main.netMode == NetmodeID.Server) 
                { 
                    NetMessage.SendData(28, -1, -1, "", npc.whoAmI, 1, 0f, 0f, -1); 
                }**/
            }
            int tileX = (int)(npc.position.X / 16f) - 1;
            int tileCenterX = (int)((npc.Center.X) / 16f) + 2;
            int tileY = (int)(npc.position.Y / 16f) - 1;
            int tileCenterY = (int)((npc.Center.Y) / 16f) + 2;
            if (tileX < 0) { tileX = 0; }
            if (tileCenterX > Main.maxTilesX) { tileCenterX = Main.maxTilesX; }
            if (tileY < 0) { tileY = 0; }
            if (tileCenterY > Main.maxTilesY) { tileCenterY = Main.maxTilesY; }
            bool canMove = false;
            if (fly || ignoreTiles) { canMove = true; }


            if (!canMove || spawnTileDust)
            {
                for (int tX = tileX; tX < tileCenterX; tX++)
                {
                    for (int tY = tileY; tY < tileCenterY; tY++)
                    {
                        if (Main.tile[tX, tY] != null && ((Main.tile[tX, tY].HasTile && (Main.tileSolid[(int)Main.tile[tX, tY].TileType] || (Main.tileSolidTop[(int)Main.tile[tX, tY].TileType] && Main.tile[tX, tY].TileFrameY == 0))) || Main.tile[tX, tY].LiquidAmount > 64))
                        {
                            Vector2 tPos;
                            tPos.X = (float)(tX * 16);
                            tPos.Y = (float)(tY * 16);
                            if (npc.position.X + (float)npc.width > tPos.X && npc.position.X < tPos.X + 16f && npc.position.Y + (float)npc.height > tPos.Y && npc.position.Y < tPos.Y + 16f)
                            {
                                canMove = true;
                                if (spawnTileDust && (Main.rand.Next(100)) == 0 && Main.tile[tX, tY].HasTile)
                                {
                                    WorldGen.KillTile(tX, tY, true, true, false);
                                }
                            }
                        }
                    }
                }
            }


            if (!canMove && npc.type == headType)
            {
                Rectangle rectangle = new Rectangle((int)npc.position.X, (int)npc.position.Y, npc.width, npc.height);
                int playerCheckDistance = 1000;
                bool canMove2 = true;
                for (int m3 = 0; m3 < 255; m3++)
                {
                    if (Main.player[m3].active)
                    {
                        Rectangle rectangle2 = new Rectangle((int)Main.player[m3].position.X - playerCheckDistance, (int)Main.player[m3].position.Y - playerCheckDistance, playerCheckDistance * 2, playerCheckDistance * 2);
                        if (rectangle.Intersects(rectangle2))
                        {
                            canMove2 = false;
                            break;
                        }
                    }
                }
                if (canMove2) { canMove = true; }
            }



            Vector2 npcCenter = npc.Center;
            float playerCenterX = Main.player[npc.target].Center.X;
            float playerCenterY = Main.player[npc.target].Center.Y;
            playerCenterX = (float)((int)(playerCenterX / 16f) * 16); playerCenterY = (float)((int)(playerCenterY / 16f) * 16);
            npcCenter.X = (float)((int)(npcCenter.X / 16f) * 16); npcCenter.Y = (float)((int)(npcCenter.Y / 16f) * 16);
            playerCenterX -= npcCenter.X; playerCenterY -= npcCenter.Y;
            float dist = (float)Math.Sqrt((double)(playerCenterX * playerCenterX + playerCenterY * playerCenterY));
            // Only the head steers. The first neck piece can legitimately follow NPC slot zero.
            int leaderIndex = (int)npc.ai[1];
            if (npc.type != headType && leaderIndex >= 0 && leaderIndex < Main.maxNPCs)
            {
                NPC leader = Main.npc[leaderIndex];
                Vector2 toLeader = leader.Center - npc.Center;
                // Spawned pieces can share a center. Use the leader's facing until they separate.
                Vector2 fallback = (leader.rotation - MathHelper.PiOver2).ToRotationVector2();
                Vector2 direction = toLeader.SafeNormalize(fallback);
                float spacing = npc.width + partDistanceAddon;

                npc.rotation = direction.ToRotation() + MathHelper.PiOver2;
                npc.velocity = Vector2.Zero;
                npc.Center = leader.Center - direction * spacing;
            }
            else
            {
                if (!canMove)
                {
                    npc.velocity.Y += 0.11f;
                    if (npc.velocity.Y > maxSpeed) { npc.velocity.Y = maxSpeed; }
                    if ((double)(Math.Abs(npc.velocity.X) + Math.Abs(npc.velocity.Y)) < (double)maxSpeed * 0.4)
                    {
                        if (npc.velocity.X < 0f) { npc.velocity.X -= gravityResist * 1.1f; } else { npc.velocity.X += gravityResist * 1.1f; }
                    }
                    else
                    if (npc.velocity.Y == maxSpeed)
                    {
                        if (npc.velocity.X < playerCenterX) { npc.velocity.X += gravityResist; }
                        else
                        if (npc.velocity.X > playerCenterX) { npc.velocity.X -= gravityResist; }
                    }
                    else
                    if (npc.velocity.Y > 4f)
                    {
                        if (npc.velocity.X < 0f) { npc.velocity.X += gravityResist * 0.9f; } else { npc.velocity.X -= gravityResist * 0.9f; }
                    }
                }
                else
                {
                    if (soundEffects && npc.soundDelay == 0)
                    {
                        float distSoundDelay = dist / 40f;
                        if (distSoundDelay < 10f) { distSoundDelay = 10f; }
                        if (distSoundDelay > 20f) { distSoundDelay = 20f; }
                        npc.soundDelay = (int)distSoundDelay;
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Roar, npc.Center);
                    }
                    dist = (float)Math.Sqrt((double)(playerCenterX * playerCenterX + playerCenterY * playerCenterY));
                    float absPlayerCenterX = Math.Abs(playerCenterX);
                    float absPlayerCenterY = Math.Abs(playerCenterY);
                    float newSpeed = maxSpeed / dist;
                    playerCenterX *= newSpeed;
                    playerCenterY *= newSpeed;
                    bool dontFall = false;
                    if (fly)
                    {
                        if (((npc.velocity.X > 0f && playerCenterX < 0f) || (npc.velocity.X < 0f && playerCenterX > 0f) || (npc.velocity.Y > 0f && playerCenterY < 0f) || (npc.velocity.Y < 0f && playerCenterY > 0f)) && Math.Abs(npc.velocity.X) + Math.Abs(npc.velocity.Y) > gravityResist / 2f && dist < 300f)
                        {
                            dontFall = true;
                            if (Math.Abs(npc.velocity.X) + Math.Abs(npc.velocity.Y) < maxSpeed) { npc.velocity *= 1.1f; }
                        }
                    }
                    if (!dontFall)
                    {
                        if ((npc.velocity.X > 0f && playerCenterX > 0f) || (npc.velocity.X < 0f && playerCenterX < 0f) || (npc.velocity.Y > 0f && playerCenterY > 0f) || (npc.velocity.Y < 0f && playerCenterY < 0f))
                        {
                            if (npc.velocity.X < playerCenterX) { npc.velocity.X += gravityResist; }
                            else
                            if (npc.velocity.X > playerCenterX) { npc.velocity.X -= gravityResist; }
                            if (npc.velocity.Y < playerCenterY) { npc.velocity.Y += gravityResist; }
                            else
                            if (npc.velocity.Y > playerCenterY) { npc.velocity.Y -= gravityResist; }
                            if ((double)Math.Abs(playerCenterY) < (double)maxSpeed * 0.2 && ((npc.velocity.X > 0f && playerCenterX < 0f) || (npc.velocity.X < 0f && playerCenterX > 0f)))
                            {
                                if (npc.velocity.Y > 0f) { npc.velocity.Y += gravityResist * 2f; } else { npc.velocity.Y -= gravityResist * 2f; }
                            }
                            if ((double)Math.Abs(playerCenterX) < (double)maxSpeed * 0.2 && ((npc.velocity.Y > 0f && playerCenterY < 0f) || (npc.velocity.Y < 0f && playerCenterY > 0f)))
                            {
                                if (npc.velocity.X > 0f) { npc.velocity.X += gravityResist * 2f; } else { npc.velocity.X -= gravityResist * 2f; }
                            }
                        }
                        else
                        if (absPlayerCenterX > absPlayerCenterY)
                        {
                            if (npc.velocity.X < playerCenterX) { npc.velocity.X += gravityResist * 1.1f; }
                            else
                            if (npc.velocity.X > playerCenterX) { npc.velocity.X -= gravityResist * 1.1f; }

                            if ((double)(Math.Abs(npc.velocity.X) + Math.Abs(npc.velocity.Y)) < (double)maxSpeed * 0.5)
                            {
                                if (npc.velocity.Y > 0f) { npc.velocity.Y += gravityResist; } else { npc.velocity.Y -= gravityResist; }
                            }
                        }
                        else
                        {
                            if (npc.velocity.Y < playerCenterY) { npc.velocity.Y += gravityResist * 1.1f; }
                            else
                            if (npc.velocity.Y > playerCenterY) { npc.velocity.Y -= gravityResist * 1.1f; }
                            if ((double)(Math.Abs(npc.velocity.X) + Math.Abs(npc.velocity.Y)) < (double)maxSpeed * 0.5)
                            {
                                if (npc.velocity.X > 0f) { npc.velocity.X += gravityResist; } else { npc.velocity.X -= gravityResist; }
                            }
                        }
                    }
                }
                npc.rotation = (float)Math.Atan2((double)npc.velocity.Y, (double)npc.velocity.X) + 1.57f;
                if (npc.type == headType)
                {
                    if (canMove)
                    {
                        if (npc.localAI[0] != 1f) { npc.netUpdate = true; }
                        npc.localAI[0] = 1f;
                    }
                    else
                    {
                        if (npc.localAI[0] != 0f) { npc.netUpdate = true; }
                        npc.localAI[0] = 0f;
                    }
                    if (((npc.velocity.X > 0f && npc.oldVelocity.X < 0f) || (npc.velocity.X < 0f && npc.oldVelocity.X > 0f) || (npc.velocity.Y > 0f && npc.oldVelocity.Y < 0f) || (npc.velocity.Y < 0f && npc.oldVelocity.Y > 0f)) && !npc.justHit)
                    {
                        npc.netUpdate = true;
                        return;
                    }
                }
            }
        }

        #endregion
        /*public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            var TownAnimals = new HashSet<int> {NPCID.TownDog, NPCID.TownCat, NPCID.TownBunny};
            Texture2D Hat = null;
            if (Main.xMas)
            {
                Hat = Main.Assets.Request<Texture2D>("Images/Item_588").Value;
            }
            if (npc.townNPC && !TownAnimals.Contains(npc.type))
            {
                Vector2 position = npc.Center - screenPos - new Vector2(0f, (npc.height / 2));//
                position -= new Vector2(0f, 4f);
                SpriteEffects spriteEffects = SpriteEffects.None;
                if (npc.direction == -1)
                {
                    spriteEffects = SpriteEffects.FlipHorizontally;
                }
                spriteBatch.Draw(Hat, position, null, Color.White, 0f, new Vector2(Hat.Width / 2, Hat.Height / 2), npc.scale, spriteEffects, 0f);
            }
        }*/
    }

    /// <summary>Draws a custom-HUD-styled stagger bar tucked behind the top rim of any staggerable boss's boss bar,
    /// spanning the full inner bar width so tall bosses never occlude their overhead poise meter.</summary>
    public class BossStaggerBar : GlobalBossBar
    {
        private const int BarHeight = 12;
        private const int InnerBarWidth = 456;
        private const int InnerBarHeight = 22;
        private const int TopOffsetAboveInner = 14;
        private const int BorderThickness = 2;
        private const int SegmentCount = 5;

        // Client-side tracking of which NPCs drew a boss bar within the last 2 ticks.
        // Type is stored alongside tick so a recycled whoAmI slot never inherits a dead boss's bar state.
        private static readonly uint[] LastBossBarDrawTick = new uint[Main.maxNPCs];
        private static readonly int[] LastBossBarNpcType = new int[Main.maxNPCs];

        public override void Unload()
        {
            Array.Clear(LastBossBarDrawTick, 0, LastBossBarDrawTick.Length);
            Array.Clear(LastBossBarNpcType, 0, LastBossBarNpcType.Length);
        }

        public static bool HasActiveBossBar(NPC npc)
        {
            // A boss head also gives field enemies like Hydra a bar. Trust the
            // recent draw for this exact slot and type before hiding overhead bars.
            if (npc == null || !npc.active)
            {
                return false;
            }

            int npcIndex = npc.whoAmI;
            if (npcIndex < 0 || npcIndex >= Main.maxNPCs)
            {
                return false;
            }

            uint lastTick = LastBossBarDrawTick[npcIndex];
            if (lastTick == 0 || LastBossBarNpcType[npcIndex] != npc.type)
            {
                return false;
            }

            return Main.GameUpdateCount - lastTick <= 2u;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, NPC npc, ref BossBarDrawParams drawParams)
        {
            // WardenBossBar renders two stacked bars itself and invokes DrawForNPC before each bar.
            if (npc.BossBar is Bosses.Ornsmough.WardenBossBar)
            {
                return true;
            }

            DrawForNPC(spriteBatch, npc, drawParams.BarCenter);
            return true;
        }

        // Draws behind BossBarLoader.DrawFancyBar_TML so the boss bar's metallic rim, finials, and center crown sit in front.
        // Matches tsorcRevampSystems' custom HUD bar style (12px tall, 3-tone fill, 20% ticks, 1px black + 1px gold frame).
        internal static void DrawForNPC(SpriteBatch spriteBatch, NPC npc, Vector2 barCenter)
        {
            if (npc == null || !npc.active)
            {
                return;
            }

            int npcIndex = npc.whoAmI;
            if (npcIndex >= 0 && npcIndex < Main.maxNPCs)
            {
                LastBossBarDrawTick[npcIndex] = Main.GameUpdateCount;
                LastBossBarNpcType[npcIndex] = npc.type;
            }

            tsorcRevampGlobalNPC globalNPC = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();
            if (globalNPC.PoiseMax <= 0f)
            {
                return;
            }

            tsorcRevampGlobalNPC.GetPoiseBarState(
                globalNPC,
                out float poisePercentage,
                out Color poiseColor,
                out bool isBroken,
                out bool cantStagger);

            Color highlightColor;
            Color mainColor;
            Color shadowColor;
            Color trackColor;

            if (isBroken && poiseColor == Color.Yellow)
            {
                highlightColor = new Color(255, 255, 200);
                mainColor = new Color(255, 235, 50);
                shadowColor = new Color(180, 145, 10);
                trackColor = new Color(45, 34, 10, 185);
            }
            else if (!isBroken && cantStagger)
            {
                highlightColor = new Color(255, 255, 255);
                mainColor = new Color(225, 225, 232);
                shadowColor = new Color(145, 145, 158);
                trackColor = new Color(50, 50, 60, 190);
            }
            else
            {
                highlightColor = new Color(255, 210, 120);
                mainColor = new Color(255, 145, 20);
                shadowColor = new Color(165, 70, 5);
                trackColor = new Color(40, 22, 10, 185);
            }

            Rectangle barInner = Utils.CenteredRectangle(barCenter, new Vector2(InnerBarWidth, InnerBarHeight));
            int fillLeft = barInner.Left;
            int fillWidth = barInner.Width;
            int barTop = barInner.Top - TopOffsetAboveInner;
            int fillTop = barTop + BorderThickness;
            int fillHeight = BarHeight - 3;

            int outerLeft = fillLeft - BorderThickness;
            int outerWidth = fillWidth + BorderThickness * 2;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Rectangle pixelSource = new Rectangle(0, 0, 1, 1);

            // Dark backing + tinted empty track so the stagger bar reads cleanly against bright arenas.
            spriteBatch.Draw(pixel, new Rectangle(fillLeft, fillTop, fillWidth, fillHeight), pixelSource, Color.Black * 0.85f);
            spriteBatch.Draw(pixel, new Rectangle(fillLeft, fillTop, fillWidth, fillHeight), pixelSource, trackColor);

            // 3-tone gradient fill (2px highlight, 5px main, 2px shadow), identical to the player HUD bars.
            int activeFillWidth = (int)MathF.Round(fillWidth * poisePercentage);
            if (activeFillWidth > 0)
            {
                spriteBatch.Draw(pixel, new Rectangle(fillLeft, fillTop, activeFillWidth, 2), pixelSource, highlightColor);
                spriteBatch.Draw(pixel, new Rectangle(fillLeft, fillTop + 2, activeFillWidth, 5), pixelSource, mainColor);
                spriteBatch.Draw(pixel, new Rectangle(fillLeft, fillTop + 7, activeFillWidth, 2), pixelSource, shadowColor);
            }

            // Faint 20% vertical segment dividers matching the custom HUD bar cadence.
            for (int segmentIndex = 1; segmentIndex < SegmentCount; segmentIndex++)
            {
                int dividerX = fillLeft + (int)MathF.Round(fillWidth * (segmentIndex / (float)SegmentCount));
                spriteBatch.Draw(pixel, new Rectangle(dividerX, fillTop, 1, fillHeight), pixelSource, Color.White * 0.15f);
            }

            // Outer 1px black outline.
            spriteBatch.Draw(pixel, new Rectangle(outerLeft, barTop, outerWidth, 1), pixelSource, Color.Black);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft, barTop + BarHeight - 1, outerWidth, 1), pixelSource, Color.Black);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft, barTop + 1, 1, BarHeight - 2), pixelSource, Color.Black);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft + outerWidth - 1, barTop + 1, 1, BarHeight - 2), pixelSource, Color.Black);

            // Inner 1px gold trim on top, left, and right (bottom sits behind the boss bar's top rim).
            Color borderGoldColor = new Color(200, 160, 60);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft + 1, barTop + 1, outerWidth - 2, 1), pixelSource, borderGoldColor);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft + 1, barTop + 2, 1, BarHeight - 3), pixelSource, borderGoldColor);
            spriteBatch.Draw(pixel, new Rectangle(outerLeft + outerWidth - 2, barTop + 2, 1, BarHeight - 3), pixelSource, borderGoldColor);
        }
    }
}
