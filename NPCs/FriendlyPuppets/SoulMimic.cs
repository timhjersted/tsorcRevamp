using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords.BroadswordRework.Utilities._Extensions;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Systems;
using tsorcRevamp.Systems.ArcaneSorcery;
using tsorcRevamp.Systems.CeruleanFlask;
using tsorcRevamp.Systems.EstusFlask;


namespace tsorcRevamp.NPCs.FriendlyPuppets
{
    /// <summary>
    /// The Soul Mimic: a reflective copy of its owner that walks with them, fights with their weapons (through the
    /// owner's own ItemCheck — see <see cref="MirrorPuppetSwap"/>), and has their max HP, defense, stamina, mana,
    /// Estus and Cerulean. Design: tsorcDocs/MimicTear_FriendlyPuppet_Design.md.
    ///
    /// Authority (CLAUDE.md multiplayer rule):
    ///   server  — target pick, active weapon slot, movement (SmartFighter4 waypoint mode), HP, Estus decisions/heals.
    ///   owner   — weapon use, stamina, mana pool, Cerulean (the mana pool only exists on the owner's client).
    ///   clients — the display clone, flask-in-hand and drinking pose, sounds.
    ///
    /// ai[0] = owner, ai[1] = target NPC index (-1 none), ai[2] = active loadout slot, ai[3] = <see cref="MimicState"/>.
    /// </summary>
    // Was MimicTear until 2026-11. The NPC itself is never saved; the legacy name keeps name-keyed world data (bestiary,
    // kill counts) resolving to it.
    [LegacyName("MimicTear")]
    public class SoulMimic : FriendlyPuppetNPC
    {
        public enum MimicState
        {
            Fight = 0,
            SwitchingWeapon = 1,
            DrinkingEstus = 2,
            /// <summary>Rising out of its liquid-metal pool: invulnerable, no aggro, no moving or attacking.</summary>
            Summoning = 3,
            /// <summary>Dodge roll: the player's roll (same length, speed and i-frames), paid from the mimic's stamina.</summary>
            Rolling = 4,
            /// <summary>Wants an Estus: stops attacking, makes space if crowded, then drinks (see the Estus block in AI).</summary>
            PreparingEstus = 5,
            /// <summary>Lifetime over (or dismissed): melting back into its pool. Invulnerable, no aggro, no actions.</summary>
            Dissolving = 6,
        }

        /// <summary>Minion slots the Soul Mimic takes: all the owner has, up to this many. Shown in the Mimic Rune tooltip.</summary>
        public const int MinionSlotCost = 3;
        /// <summary>Resummon cooldown, applied as the SoulMimicCooldown debuff (cleared on death). Shown in the tooltip.</summary>
        public const int ResummonCooldownSeconds = 300;
        /// <summary>How long a Soul Mimic lasts before it dissolves on its own, counted from spawn. Shown in the tooltip.
        /// Equal to the cooldown on purpose: the rune comes off cooldown as the mimic it made runs out.</summary>
        public const int LifetimeSeconds = 300;
        /// <summary>Its max HP is the owner's times this. 1x died far too fast: it holds aggro for the whole fight and
        /// can't play defensively like a player. Applied on every machine in ApplyStats (the synced stat stays the owner's
        /// raw max HP). Shown in the Mimic Rune tooltip. ESTIMATE.</summary>
        public const int HealthMultiplier = 5;
        /// <summary>Length of the dissolve (1 s).</summary>
        private const int DissolveTicks = 60;
        /// <summary>How long the SoulMimicBuff lasts with no mimic alive — covers the spawn round-trip in multiplayer.
        /// The server also waits this long after spawning before it treats "owner has no buff" as a dismissal.</summary>
        public const int SummonBuffGraceTicks = 300;

        private const int InventorySlots = 50;
        private const int HoverBarWidth = 38;
        private const int HoverBarHeight = 5;

        // ── Tuning (ESTIMATE — first pass, tune in play) ────────────────────────────────────────
        /// <summary>Lowering one weapon and raising the next: no attacks for this long. Design §5.</summary>
        private const int WeaponSwitchTicks = 12;
        /// <summary>How often the weapon choice is re-evaluated, so it doesn't flap at a range boundary.</summary>
        private const int WeaponChoiceIntervalTicks = 30;
        private const int RetargetIntervalTicks = 15;
        /// <summary>Enemies further than this from the OWNER are ignored: the mimic fights near you, not off-screen.</summary>
        private const float TargetLeashFromOwner = 45f * 16f;
        /// <summary>Enemies further than this (35 tiles) from the mimic are not picked up.</summary>
        private const float TargetAcquireRange = 35f * 16f;
        /// <summary>Following: anywhere 5–20 tiles from the owner it's "in the band" (idles there); outside it, it
        /// walks back in to 8 tiles.</summary>
        private const float FollowNearDistance = 5f * 16f;
        private const float FollowFarDistance = 20f * 16f;
        private const float FollowSettleDistance = 8f * 16f;
        /// <summary>While the owner walks, it starts catching up once more than 12 tiles behind (see the follow block).</summary>
        private const float WalkingFollowStartDistance = 12f * 16f;
        /// <summary>Idle routine (no target, owner standing still): walk to a new spot in the follow band at a walking pace,
        /// then stand for 1.5–4 s facing the owner, and repeat. Spots closer than 2 tiles to where it is are skipped (it
        /// just waits again). ESTIMATE.</summary>
        private const float IdleWalkMinDistance = 2f * 16f;
        private const float IdleWalkSpeedFraction = 0.4f;
        private const int IdlePauseMinTicks = 90;
        private const int IdlePauseMaxTicks = 240;
        /// <summary>Idle walk counts as arrived within 1.5 tiles: SF4 itself brakes within 1 tile of a waypoint, so a
        /// tighter test could leave it standing "not arrived" forever. A walk that hasn't arrived after 5 s (blocked
        /// terrain) is abandoned and becomes a pause.</summary>
        private const float IdleArriveSlack = 24f;
        private const int IdleWalkTimeoutTicks = 300;
        /// <summary>Summoned this far behind the owner (3 tiles), so the rise is in view.</summary>
        private const float SummonOffset = 48f;
        /// <summary>Summon: pool spreads for SummonPoolTicks, then the body rises out of it until SummonTicks (1.5 s).</summary>
        private const int SummonTicks = 90;
        private const int SummonPoolTicks = 24;
        /// <summary>Pool half-width at full spread (px).</summary>
        private const float SummonPoolRadius = 22f;
        /// <summary>Spend down to empty like the player, then recover a 30% reserve before committing again.</summary>
        private const float WindedEnterFraction = 0f;
        private const float WindedExitFraction = 0.3f;
        /// <summary>Recover at least 5 tiles from enemy hitbox edges. Aim for 6 to cover navigation braking/slack.</summary>
        private const float WindedNearDistance = 5f * 16f;
        private const float WindedSettleDistance = 6f * 16f;
        /// <summary><see cref="MirrorPuppetNPC.OwnerFlags"/> bit: the owner-side stamina pool says "winded".</summary>
        private const byte OwnerFlagWinded = 1;
        /// <summary><see cref="MirrorPuppetNPC.OwnerFlags"/> bit: the owner-side pool has stamina for a roll. Same rule
        /// as the player (TryStartDodgeroll): any stamina above zero.</summary>
        private const byte OwnerFlagCanRoll = 2;
        /// <summary><see cref="MirrorPuppetNPC.OwnerFlags"/> bit: a weapon use is in progress (item animation running).
        /// The server won't start an Estus drink until it clears.</summary>
        private const byte OwnerFlagAttacking = 4;
        private const byte OwnerFlagProtect = 8;
        private const byte OwnerFlagFailed = 16;
        private const byte OwnerFlagWithMinions = 32;

        /// <summary>Estus: an enemy within 4 tiles is "crowding"; it backs off toward 6 before drinking (the 4–8 band),
        /// and gives up and drinks anyway after 2.5 s of failing to get clear.</summary>
        private const float EstusSpaceNearDistance = 4f * 16f;
        private const float EstusSpaceSettleDistance = 6f * 16f;
        private const int EstusSpaceTimeoutTicks = 150;
        /// <summary>Jump attack on an overhead target: launch speed is solved from the height, clamped to this range
        /// (9 px/tick ≈ an 8-tile jump at NPC gravity 0.3); targets higher than JumpAttackMaxHeight are left to a
        /// ranged weapon. One jump per JumpAttackCooldownTicks.</summary>
        private const float JumpAttackMinSpeed = 5f;
        private const float JumpAttackMaxSpeed = 9f;
        private const float JumpAttackMaxHeight = 9f * 16f;
        private const int JumpAttackCooldownTicks = 45;
        /// <summary>SmartFighter4's door value: non-zero lets it path through closed doors and open them (it opens,
        /// it doesn't destroy — see SmartFighter4AI.TryDoor). 4 is SF4's own default.</summary>
        private const int DoorOpenValue = 4;
        /// <summary>SF4 A* search window (tiles; SF4 caps it at 80). Farther waypoints are planned toward the nearest
        /// reachable spot and replanned as it closes in.</summary>
        private const int NavSearchRadiusTiles = 80;
        /// <summary>SF4 jump ceilings (launch / held boost), the same as PuppetNPC's defaults.</summary>
        private const float JumpPower = 10f;
        private const float JumpBoost = 6f;
        /// <summary>Knockback taken, as a fraction of a normal NPC's (0 = none). ESTIMATE.</summary>
        private const float KnockbackTaken = 0.6f;

        // ── Evasion (server). The roll's numbers (RollTicks, RollSpeed…) and the projectile look-ahead live in the shared
        // base (MirrorPuppetNPC) — the mirror invader rolls the same way. ──
        /// <summary>An enemy mid-swing within this range (5 tiles) is a melee threat.</summary>
        private const float MeleeThreatRange = 5f * 16f;
        /// <summary>Chance it reacts to a given threat. Below 1 on purpose: a mimic that dodges everything isn't a
        /// copy of a player. One decision per EvadeDecisionLockoutTicks, so a miss isn't re-rolled every tick. ESTIMATE.</summary>
        private const float EvadeChance = 0.75f;
        private const int EvadeDecisionLockoutTicks = 20;
        /// <summary>Jump-evade launch speed (px/tick upward) — about a 3.5-tile hop over a low shot.</summary>
        private const float JumpEvadeSpeed = 7.5f;
        /// <summary>Sidestep: run this far to the side (5 tiles) for this long instead of the normal waypoint.</summary>
        private const float StrafeDistance = 5f * 16f;
        private const int StrafeTicks = 24;
        /// <summary>Past this distance from the owner, teleport back to them (60 tiles).</summary>
        private const float TeleportToOwnerDistance = 60f * 16f;
        /// <summary>Close enough to the engagement spot that it stops walking and just fights.</summary>
        private const float EngagementSlack = 12f;
        /// <summary>Drink Estus below this fraction of max HP.</summary>
        private const float EstusDrinkLifeFraction = 0.4f;
        /// <summary>Drink Cerulean below this fraction of max mana, if the weapon in hand uses mana.</summary>
        private const float CeruleanDrinkManaFraction = 0.3f;
        /// <summary>Drinking slows the player by 10% per tick (tsorcRevampEstusPlayer.UpdateDrinkingEstus); same here.</summary>
        private const float DrinkingVelocityRetention = 0.9f;
        /// <summary>The flask and arm pose appear 5% into the drink, matching the player (UpdateDrinkingEstus).</summary>
        private const float DrinkPoseStartFraction = 0.05f;

        /// <summary>The movement waypoint is only re-sent to SF4 once the desired spot moves this far (2 tiles).</summary>
        private const float WaypointRefreshDistance = 32f;
        /// <summary>Lead aiming is capped so a slow projectile doesn't aim absurdly far ahead.</summary>
        private const float MaxLeadTicks = 30f;

        /// <summary>The owner's stats when summoned (design: frozen at summon). Synced in SendExtraAI.</summary>
        private MimicStats _stats;
        private int _estusCharges;

        // The server snapshots the inventory at summon and sends the same slot assignments to the owner.
        private readonly int[] _loadoutTypes = new int[InventorySlots];
        private readonly int[] _loadoutPrefixes = new int[InventorySlots];

        // Server-only.
        private Vector2 _heldWaypoint;
        private bool _hasHeldWaypoint;
        private int _retargetTimer;
        private int _weaponChoiceTimer;
        private int _weaponAge;
        private int _ownerWeaponTicks;
        private int _ownerSlot = -1;
        private int _failedTicks;
        private bool _tryingUse;
        private int _usesBefore;
        private readonly ulong[] _retryAt = new ulong[InventorySlots];
        private int _estusHealTicksLeft;
        private float _estusHealPerTick;
        private float _estusHealAccumulator;
        private int _serverAgeTicks;
        private int _rollDirection;
        private int _rollCooldown;
        private int _evadeLockout;
        private int _strafeTicksLeft;
        private int _strafeDirection;
        private int _jumpAttackCooldown;
        private bool _idleWalking;
        private float _idleTargetX;
        private int _idlePauseTicks = IdlePauseMinTicks;
        private int _idleWalkTicks;
        private bool _catchingUp;

        // All machines: local timer for the current state (reset when ai[3] changes), used for drink pose/progress.
        private MimicState _lastSeenState = MimicState.Fight;
        private int _stateTimer;
        private byte _syncedStaminaFill = byte.MaxValue;

        // Owner-client only.
        private MimicState _ownerLastState = MimicState.Summoning;
        private readonly Item[] _ownerLoadout = new Item[InventorySlots];
        private bool _ownerGreatswordSwingActive;
        private int _ownerStationaryTicks;
        private bool _ceruleanInitialized;
        private int _ceruleanCharges;
        private int _ceruleanChargesMax;
        private int _ceruleanDrinkTimer = -1;
        private int _ceruleanDrinkTicks;
        private int _ceruleanRestoreTicksLeft;
        private float _ceruleanManaPerTick;
        private float _ceruleanAccumulator;

        public MimicState State
        {
            get
            {
                return (MimicState)(int)NPC.ai[3];
            }
            set
            {
                NPC.ai[3] = (int)value;
            }
        }

        private int TargetIndex => (int)NPC.ai[1];

        private int ActiveSlot => (int)NPC.ai[2];

        private bool IsDrinkingCerulean => _ceruleanDrinkTimer >= 0;

        protected override Item ActiveWeapon
        {
            get
            {
                bool slotValid = ActiveSlot >= 0 && ActiveSlot < InventorySlots;

                if (!slotValid)
                {
                    return null;
                }

                return _ownerLoadout[ActiveSlot];
            }
        }

        public override void SetDefaults()
        {
            base.SetDefaults();

            // Mortal, unlike the base puppet. HP/defense come from the owner at spawn (SpawnFor / ReceiveExtraAI).
            NPC.dontTakeDamage = false;
            NPC.immortal = false;

            NPC.ShowNameOnHover = true;
            NPC.HitSound = SoundID.NPCHit4;
            NPC.DeathSound = SoundID.NPCDeath6;
            NPC.value = 0f;
            NPC.knockBackResist = KnockbackTaken;

            // SmartFighter4 navigation. NavSearchRadius is the A* window in tiles: left at its default 0, SF4 clamps
            // it to 1, finds no span near any waypoint, reports Blocked and brakes — the mimic never moved.
            // Ropes are a per-NPC opt-in (doors are enabled by the value passed to Run). Jump numbers match puppets.
            tsorcRevampGlobalNPC navigation = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            navigation.NavSearchRadius = NavSearchRadiusTiles;
            navigation.CanUseRopes = true;
            navigation.MaxJumpPower = JumpPower;
            navigation.MaxJumpBoost = JumpBoost;
            NPC.ai[1] = -1f;
            NPC.ai[2] = -1f;
        }

        // ── Spawning ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Owner client: snapshot the owner's stats and ask for a mimic. Single player spawns directly; a
        /// multiplayer client sends the snapshot to the server (Estus numbers aren't synced, so the server can't
        /// read them itself — and clients can't spawn NPCs).
        /// </summary>
        public static void RequestSpawn(Player owner)
        {
            EstusFlaskPlayer estus = owner.GetModPlayer<EstusFlaskPlayer>();

            MimicStats stats = new MimicStats();
            stats.LifeMax = owner.statLifeMax2;
            stats.Defense = owner.statDefense;
            stats.EstusChargesMax = estus.EstusChargesMax;
            stats.EstusHeal = estus.EstusHealthGain + estus.EstusHealthGainBonus;
            stats.EstusDrinkTicks = (int)(estus.EstusDrinkTimerMax * 60f);
            stats.EstusHealTicks = (int)estus.EstusHealingTimerMax;

            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                SpawnFor(owner.whoAmI, stats);
                return;
            }

            ModPacket packet = ModContent.GetInstance<global::tsorcRevamp.tsorcRevamp>().GetPacket();
            packet.Write(tsorcPacketID.RequestFriendlyPuppetSpawn);
            stats.Write(packet);
            packet.Send();
        }

        /// <summary>Server: a client asked for its mimic (see <see cref="RequestSpawn"/>).</summary>
        public static void ReceiveSpawnRequest(BinaryReader reader, int sender)
        {
            MimicStats stats = MimicStats.Read(reader);

            if (Main.netMode != NetmodeID.Server)
            {
                return;
            }

            SpawnFor(sender, stats);
        }

        private static void SpawnFor(int ownerIndex, MimicStats stats)
        {
            Player owner = Main.player[ownerIndex];
            int mimicType = ModContent.NPCType<SoulMimic>();

            // One mimic per owner.
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC existing = Main.npc[i];
                bool ownedMimic = existing.active && existing.type == mimicType && (int)existing.ai[0] == ownerIndex;

                if (!ownedMimic)
                {
                    continue;
                }

                existing.active = false;

                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                }
            }

            int spawnX = (int)(owner.Center.X - owner.direction * SummonOffset);
            int spawnY = (int)owner.Bottom.Y;
            int npcIndex = NPC.NewNPC(owner.GetSource_FromThis(), spawnX, spawnY, mimicType, 0, ownerIndex, -1f, -1f, (int)MimicState.Summoning);

            if (npcIndex < 0 || npcIndex >= Main.maxNPCs)
            {
                return;
            }

            NPC npc = Main.npc[npcIndex];
            SoulMimic mimic = (SoulMimic)npc.ModNPC;
            mimic.ApplyStats(stats);
            npc.life = npc.lifeMax;
            npc.direction = owner.direction;
            int staffSlot = -1;

            for (int slot = 0; slot < InventorySlots; slot++)
            {
                Item item = owner.inventory[slot];

                if (!IsLoadoutWeapon(item))
                {
                    if (!item.IsAir && item.damage > 0 && item.CountsAsClass(DamageClass.Summon) && !item.accessory)
                    {
                        staffSlot = slot;
                    }

                    continue;
                }

                // Keep the stronger copy of a repeated item, with its own prefix and per-item state.
                int duplicate = Array.IndexOf(mimic._loadoutTypes, item.type, 0, slot);

                if (duplicate >= 0)
                {
                    Item previous = owner.inventory[duplicate];
                    int oldPower = previous.damage * Math.Max(1, item.useTime);
                    int newPower = item.damage * Math.Max(1, previous.useTime);

                    if (newPower <= oldPower)
                    {
                        continue;
                    }

                    mimic._loadoutTypes[duplicate] = 0;
                    mimic._loadoutPrefixes[duplicate] = 0;
                    mimic._ownerLoadout[duplicate] = null;

                    if (mimic.ActiveSlot == duplicate)
                    {
                        npc.ai[2] = slot;
                    }
                }

                mimic._loadoutTypes[slot] = item.type;
                mimic._loadoutPrefixes[slot] = item.prefix;

                if (Main.netMode == NetmodeID.SinglePlayer)
                {
                    mimic._ownerLoadout[slot] = item.Clone();
                }

                if (mimic.ActiveSlot < 0 && (item.useAmmo == AmmoID.None || owner.HasAmmo(item)))
                {
                    npc.ai[2] = slot;
                }
            }

            // A staff-only owner already spent minion slots on the mimic. Give it a basic whip rather than
            // recursively using a summon item on the owner and evicting the owner's existing minions.
            if (staffSlot >= 0 && mimic.ActiveSlot < 0)
            {
                mimic._loadoutTypes[staffSlot] = ItemID.BlandWhip;
                npc.ai[2] = staffSlot;
            }

            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npcIndex);
            }
        }

        private void ApplyStats(MimicStats stats)
        {
            _stats = stats;
            _estusCharges = stats.EstusChargesMax;
            int scaledLifeMax = stats.LifeMax * HealthMultiplier;
            NPC.lifeMax = Math.Max(1, scaledLifeMax);
            NPC.defense = stats.Defense;
            NPC.defDefense = stats.Defense;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            _stats.Write(writer);
            writer.Write7BitEncodedInt(NPC.life);
            writer.Write((byte)_estusCharges);

            for (int slot = 0; slot < InventorySlots; slot++)
            {
                writer.Write7BitEncodedInt(_loadoutTypes[slot]);
                writer.Write7BitEncodedInt(_loadoutPrefixes[slot]);
            }
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            MimicStats stats = MimicStats.Read(reader);
            ApplyStats(stats);

            // Vanilla resolves full health before our custom maximum arrives, so send the exact life with it.
            NPC.life = reader.Read7BitEncodedInt();
            _estusCharges = reader.ReadByte();

            for (int slot = 0; slot < InventorySlots; slot++)
            {
                _loadoutTypes[slot] = reader.Read7BitEncodedInt();
                _loadoutPrefixes[slot] = reader.Read7BitEncodedInt();
            }
        }

        // ── AI (server decides; every machine advances the local state timer) ──────────────────────

        public override void AI()
        {
            base.AI();

            if (!NPC.active)
            {
                return;
            }

            // Local per-state timer on every machine (drives the drink pose); ai[3] itself is server-synced.
            MimicState state = State;

            if (state != _lastSeenState)
            {
                bool finishedEstus = _lastSeenState == MimicState.DrinkingEstus && !Main.dedServ;
                bool startedSummon = state == MimicState.Summoning && !Main.dedServ;
                bool finishedSummon = _lastSeenState == MimicState.Summoning && !Main.dedServ;

                if (finishedEstus)
                {
                    SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.5f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item3, NPC.Center);
                }

                if (startedSummon)
                {
                    SoundEngine.PlaySound(SoundID.Splash with { Pitch = -0.6f, Volume = 0.8f }, NPC.Bottom);
                }

                if (finishedSummon)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Pitch = -0.4f, Volume = 0.6f }, NPC.Center);
                }

                bool startedDissolve = state == MimicState.Dissolving && !Main.dedServ;

                if (startedDissolve)
                {
                    SoundEngine.PlaySound(SoundID.Splash with { Pitch = -0.8f, Volume = 0.8f }, NPC.Bottom);
                }

                bool startedRoll = state == MimicState.Rolling && !Main.dedServ;

                if (startedRoll)
                {
                    // The player's own roll thud (tsorcRevampPlayer.TryStartDodgeroll).
                    SoundStyle rollSound = new SoundStyle("tsorcRevamp/Sounds/DarkSouls/roll1")
                    {
                        Volume = 0.1f,
                        PitchVariance = 0.4f
                    };
                    SoundEngine.PlaySound(rollSound, NPC.Center);
                }

                _lastSeenState = state;
                _stateTimer = 0;
            }
            else
            {
                _stateTimer++;
            }

            // ── Summon: forming out of a liquid-metal pool (every machine) ──
            // Drawn behind tiles, so the ground hides whatever part of the body is still below the surface while
            // DisplayDrawOffset raises it; invulnerable until fully formed.
            // A roll is immune for its whole length, like the player's (isDodging gates every hit).
            // Dissolving is the same picture in reverse: it melts back down into the pool when its time is up.
            bool summoning = state == MimicState.Summoning;
            bool rolling = state == MimicState.Rolling;
            bool dissolving = state == MimicState.Dissolving;
            NPC.dontTakeDamage = summoning || rolling || dissolving;
            NPC.behindTiles = summoning || dissolving;

            if ((summoning || dissolving) && !Main.dedServ)
            {
                float poolRadius;

                if (summoning)
                {
                    // Pool: spreads over SummonPoolTicks, holds, then pulls in over the last quarter as the body leaves it.
                    float spread = Math.Min(1f, _stateTimer / (float)SummonPoolTicks);
                    float shrinkStart = SummonTicks * 0.75f;
                    float shrink = 1f - Math.Clamp((_stateTimer - shrinkStart) / (SummonTicks - shrinkStart), 0f, 1f);
                    poolRadius = SummonPoolRadius * spread * shrink;
                }
                else
                {
                    // Dissolve: the pool widens as the body runs down into it.
                    poolRadius = SummonPoolRadius * Math.Min(1f, _stateTimer / (DissolveTicks * 0.5f));
                }

                for (int i = 0; i < 3; i++)
                {
                    float poolX = Main.rand.NextFloat(-poolRadius, poolRadius);
                    Vector2 poolPosition = NPC.Bottom + new Vector2(poolX, -2f);
                    Dust poolDust = Dust.NewDustPerfect(poolPosition, DustID.Asphalt, new Vector2(poolX * 0.01f, -0.15f), 0, default, 1.4f);
                    poolDust.noGravity = true;
                }

                // Reflective glints on the pool, and drips running off the body as it rises.
                if (Main.rand.NextBool(4))
                {
                    Vector2 glintPosition = NPC.Bottom + new Vector2(Main.rand.NextFloat(-poolRadius, poolRadius), -3f);
                    Dust glint = Dust.NewDustPerfect(glintPosition, DustID.SilverCoin, Vector2.Zero, 0, default, 0.8f);
                    glint.noGravity = true;
                }

                // Drips only while some of the body is above the surface (after the pool phase of the rise; all
                // through the dissolve).
                bool bodyAboveSurface = dissolving || _stateTimer >= SummonPoolTicks;

                if (bodyAboveSurface && Main.rand.NextBool(2))
                {
                    float risenHeight = NPC.height - DisplayDrawOffset.Y;
                    Vector2 dripPosition = NPC.Bottom + new Vector2(Main.rand.NextFloat(-NPC.width * 0.5f, NPC.width * 0.5f), -Main.rand.NextFloat(0f, risenHeight));
                    Dust drip = Dust.NewDustPerfect(dripPosition, DustID.Asphalt, new Vector2(0f, 1.5f), 0, default, 1.1f);
                    drip.noGravity = false;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            Player owner = Main.player[OwnerIndex];

            // Owner died: the mimic goes with them (its lifetime is a buff, cleared on death — design §2).
            if (owner.dead)
            {
                NPC.active = false;

                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
                }

                return;
            }

            // Dismissed: the owner cancelled (or lost) the SoulMimicBuff. Player buffs reach the server through
            // vanilla's own sync, so wait out the spawn round-trip before trusting "no buff".
            _serverAgeTicks++;
            int summonBuffType = ModContent.BuffType<Buffs.Weapons.Summon.SoulMimicBuff>();
            bool dismissed = _serverAgeTicks > SummonBuffGraceTicks && !owner.HasBuff(summonBuffType);

            // Its time is up (LifetimeSeconds from spawn), or it was dismissed: melt back into the pool, then go.
            bool expired = _serverAgeTicks >= LifetimeSeconds * 60;

            if ((dismissed || expired) && !dissolving)
            {
                State = MimicState.Dissolving;
                NPC.netUpdate = true;
                return;
            }

            if (dissolving)
            {
                NPC.velocity.X = 0f;

                if (_stateTimer >= DissolveTicks)
                {
                    NPC.active = false;

                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
                    }
                }

                return;
            }

            if (summoning)
            {
                NPC.velocity.X = 0f;

                if (_stateTimer >= SummonTicks)
                {
                    State = MimicState.Fight;
                    NPC.netUpdate = true;
                }

                return;
            }

            // ── Dodge roll in progress: the player's profile — full speed for the first half, then coast and decay ──
            if (_rollCooldown > 0)
            {
                _rollCooldown--;
            }

            if (_evadeLockout > 0)
            {
                _evadeLockout--;
            }

            if (_strafeTicksLeft > 0)
            {
                _strafeTicksLeft--;
            }

            if (rolling)
            {
                if (_stateTimer < RollTicks / 2)
                {
                    NPC.velocity.X = _rollDirection * RollSpeed;
                }
                else
                {
                    NPC.velocity.X *= RollTailRetention;
                }

                if (_stateTimer >= RollTicks)
                {
                    State = MimicState.Fight;
                    NPC.netUpdate = true;
                }

                return;
            }

            // ── Teleport back if left far behind ──
            float distanceToOwner = Vector2.Distance(NPC.Center, owner.Center);

            if (distanceToOwner > TeleportToOwnerDistance)
            {
                NPC.Bottom = owner.Bottom;
                NPC.velocity = Vector2.Zero;
                NPC.netUpdate = true;
            }

            bool protectOwner = (OwnerFlags & OwnerFlagProtect) != 0;

            // ── Target: the owner's minion target first, else the nearest threat near the owner ──
            NPC target = null;
            bool targetIndexValid = TargetIndex >= 0 && TargetIndex < Main.maxNPCs;

            if (targetIndexValid)
            {
                target = Main.npc[TargetIndex];
            }

            bool targetStillValid = target != null
                && UsefulFunctions.IsHostileThreat(target)
                && Vector2.Distance(target.Center, owner.Center) <= TargetLeashFromOwner;

            if (!targetStillValid)
            {
                target = null;
            }

            _retargetTimer--;

            if (_retargetTimer <= 0)
            {
                _retargetTimer = RetargetIntervalTicks;
                NPC chosenTarget = null;
                int ownerTargetIndex = owner.MinionAttackTargetNPC;
                bool ownerTargetIndexValid = ownerTargetIndex >= 0 && ownerTargetIndex < Main.maxNPCs;

                if (ownerTargetIndexValid)
                {
                    NPC ownerTarget = Main.npc[ownerTargetIndex];
                    bool ownerTargetUsable = UsefulFunctions.IsHostileThreat(ownerTarget)
                        && Vector2.Distance(ownerTarget.Center, owner.Center) <= TargetLeashFromOwner;

                    if (ownerTargetUsable)
                    {
                        chosenTarget = ownerTarget;
                    }
                }

                if (chosenTarget == null)
                {
                    float closestDistance = TargetAcquireRange;

                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        NPC candidate = Main.npc[i];

                        if (!UsefulFunctions.IsHostileThreat(candidate))
                        {
                            continue;
                        }

                        float distanceFromOwner = Vector2.Distance(candidate.Center, owner.Center);

                        if (distanceFromOwner > TargetLeashFromOwner)
                        {
                            continue;
                        }

                        float distanceFromMimic = Vector2.Distance(candidate.Center, NPC.Center);

                        if (protectOwner && distanceFromOwner <= 240f)
                        {
                            distanceFromMimic = distanceFromOwner - 240f;
                        }

                        if (distanceFromMimic < closestDistance)
                        {
                            closestDistance = distanceFromMimic;
                            chosenTarget = candidate;
                        }
                    }
                }

                target = chosenTarget;
            }

            int newTargetIndex = -1;

            if (target != null)
            {
                newTargetIndex = target.whoAmI;
            }

            if (newTargetIndex != TargetIndex)
            {
                NPC.ai[1] = newTargetIndex;
                NPC.netUpdate = true;
            }

            // ── Estus: heal-over-time from a finished drink ──
            if (_estusHealTicksLeft > 0)
            {
                _estusHealTicksLeft--;
                _estusHealAccumulator += _estusHealPerTick;
                int wholeHeal = (int)_estusHealAccumulator;

                if (wholeHeal > 0)
                {
                    _estusHealAccumulator -= wholeHeal;
                    NPC.life = Math.Min(NPC.lifeMax, NPC.life + wholeHeal);
                }

                // Life only reaches clients through NPC syncs; every 10 ticks is plenty for a health bar.
                if (_estusHealTicksLeft % 10 == 0)
                {
                    NPC.netUpdate = true;
                }
            }

            // ── State machine ──
            if (state == MimicState.DrinkingEstus)
            {
                NPC.velocity.X *= DrinkingVelocityRetention;

                if (_stateTimer >= _stats.EstusDrinkTicks)
                {
                    _estusCharges--;
                    _estusHealTicksLeft = Math.Max(1, _stats.EstusHealTicks);
                    _estusHealPerTick = _stats.EstusHeal / (float)_estusHealTicksLeft;
                    _estusHealAccumulator = 0f;
                    NPC.HealEffect(_stats.EstusHeal);
                    State = MimicState.Fight;
                    NPC.netUpdate = true;
                }

                return;
            }

            if (state == MimicState.SwitchingWeapon)
            {
                if (_stateTimer >= WeaponSwitchTicks)
                {
                    State = MimicState.Fight;
                    NPC.netUpdate = true;
                }
            }

            // ── Estus: never mid-attack, and not with an enemy on top of it ──
            // Wanting a drink puts it in PreparingEstus, which (being not-Fight) makes the owner client stop starting
            // attacks. It drinks once the swing in progress has finished (OwnerFlagAttacking clear) AND no enemy is
            // within 4 tiles; while crowded it backs off toward 6 tiles (movement block below). If it can't get clear
            // within EstusSpaceTimeoutTicks it drinks anyway rather than die waiting.
            bool lowLife = NPC.life < NPC.lifeMax * EstusDrinkLifeFraction;
            bool wantsEstus = lowLife && _estusCharges > 0 && !IsDrinkingCerulean && _estusHealTicksLeft == 0;
            bool canPrepare = state == MimicState.Fight || state == MimicState.PreparingEstus;
            NPC crowdingEnemy = null;

            if (canPrepare && wantsEstus)
            {
                float nearestEnemyDistance = EstusSpaceNearDistance;

                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    NPC enemy = Main.npc[i];

                    if (!UsefulFunctions.IsHostileThreat(enemy))
                    {
                        continue;
                    }

                    float enemyDistance = Vector2.Distance(enemy.Center, NPC.Center);

                    if (enemyDistance < nearestEnemyDistance)
                    {
                        nearestEnemyDistance = enemyDistance;
                        crowdingEnemy = enemy;
                    }
                }

                bool attacking = (OwnerFlags & OwnerFlagAttacking) != 0;
                bool gaveUpOnSpace = state == MimicState.PreparingEstus && _stateTimer >= EstusSpaceTimeoutTicks;
                bool hasSpace = crowdingEnemy == null || gaveUpOnSpace;

                if (hasSpace && !attacking)
                {
                    State = MimicState.DrinkingEstus;
                    NPC.netUpdate = true;
                    return;
                }

                if (state == MimicState.Fight)
                {
                    State = MimicState.PreparingEstus;
                    NPC.netUpdate = true;
                }
            }
            else if (state == MimicState.PreparingEstus)
            {
                // Healed some other way, or out of charges: back to fighting.
                State = MimicState.Fight;
                NPC.netUpdate = true;
            }

            // ── Evasion: find the most urgent threat, then roll / jump / sidestep ──
            // Threat 1: a hostile projectile whose closest approach in the next EvadeLookaheadTicks passes through us.
            // Solved in the mimic's frame: relative position + relative velocity, closest approach at
            // t = -(r·v)/(v·v).
            bool threatFound = FindIncomingProjectile(false, out _, out Vector2 threatVelocity, out Vector2 threatOrigin);
            bool threatIsMelee = false;

            // Threat 2: an enemy within reach that is winding up or swinging (FighterAI's AttackCommitted, or a
            // puppet enemy's melee telegraph/attack phase). Only looked for if no projectile is about to land.
            if (!threatFound)
            {
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    NPC enemy = Main.npc[i];

                    if (!UsefulFunctions.IsHostileThreat(enemy) || Vector2.Distance(enemy.Center, NPC.Center) > MeleeThreatRange)
                    {
                        continue;
                    }

                    bool fighterSwinging = enemy.GetGlobalNPC<tsorcRevampGlobalNPC>().AttackCommitted;
                    bool puppetSwinging = enemy.ModNPC is Invaders.PuppetNPC puppetEnemy && puppetEnemy.IsMeleeSwingThreatening;

                    if (!fighterSwinging && !puppetSwinging)
                    {
                        continue;
                    }

                    threatFound = true;
                    threatOrigin = enemy.Center;
                    threatIsMelee = true;
                    break;
                }
            }

            if (threatFound && _evadeLockout == 0)
            {
                _evadeLockout = EvadeDecisionLockoutTicks;
                bool reacts = Main.rand.NextFloat() < EvadeChance;

                if (reacts)
                {
                    bool grounded = NPC.velocity.Y == 0f;
                    bool canRoll = (OwnerFlags & OwnerFlagCanRoll) != 0 && _rollCooldown == 0 && grounded;
                    bool mostlyHorizontal = Math.Abs(threatVelocity.X) > Math.Abs(threatVelocity.Y);

                    // Away from where the threat is: for melee, away from the attacker; for a shot from above or
                    // below, out from under it.
                    int awayDirection = Math.Sign(NPC.Center.X - threatOrigin.X);

                    if (awayDirection == 0)
                    {
                        awayDirection = -NPC.direction;
                    }

                    if (canRoll)
                    {
                        // A level shot is rolled THROUGH (toward where it came from — the i-frames carry it past);
                        // anything else is rolled away from.
                        int rollDirection = awayDirection;

                        if (!threatIsMelee && mostlyHorizontal)
                        {
                            rollDirection = -Math.Sign(threatVelocity.X);
                        }

                        // Look before rolling: no ledges, no wall in the first two tiles. If the preferred way is
                        // bad, the other way still gets the i-frames; if both are bad, fall through to jump/sidestep.
                        bool rollPathSafe = IsRollPathSafe(rollDirection);

                        if (!rollPathSafe)
                        {
                            rollDirection = -rollDirection;
                            rollPathSafe = IsRollPathSafe(rollDirection);
                        }

                        if (rollPathSafe)
                        {
                            _rollDirection = rollDirection;
                            _rollCooldown = RollTicks + RollCooldownTicks;
                            NPC.direction = rollDirection;
                            State = MimicState.Rolling;
                            NPC.netUpdate = true;
                            return;
                        }
                    }

                    if (grounded && !threatIsMelee && mostlyHorizontal)
                    {
                        // No roll available: hop over a level shot.
                        NPC.velocity.Y = -JumpEvadeSpeed;
                        NPC.netUpdate = true;
                    }
                    else
                    {
                        // Sidestep out of the way for a moment.
                        _strafeDirection = awayDirection;
                        _strafeTicksLeft = StrafeTicks;
                    }
                }
            }

            // Compare the complete snapshot only between uses. A modest stickiness bonus avoids constant swaps.
            _weaponChoiceTimer--;
            _weaponAge++;

            bool weaponUseInProgress = (OwnerFlags & OwnerFlagAttacking) != 0;
            bool failed = (OwnerFlags & OwnerFlagFailed) != 0;

            if (State == MimicState.Fight && !weaponUseInProgress && !IsDrinkingCerulean
                && target != null && (_weaponChoiceTimer <= 0 || failed))
            {
                _weaponChoiceTimer = WeaponChoiceIntervalTicks;
                int currentSlot = ActiveSlot;

                if (failed && currentSlot >= 0)
                {
                    _retryAt[currentSlot] = Main.GameUpdateCount + 120;
                }

                float distance = Vector2.Distance(NPC.Center, target.Center);
                bool clear = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
                bool elevated = target.Center.Y < NPC.Center.Y - 64f || target.noGravity;
                bool withMinions = (OwnerFlags & OwnerFlagWithMinions) != 0;
                bool imitate = Main.rand.NextBool(4);
                bool grouped = false;

                foreach (NPC other in Main.ActiveNPCs)
                {
                    if (other != target && other.DistanceSQ(target.Center) < 144f * 144f && UsefulFunctions.IsHostileThreat(other))
                    {
                        grouped = true;
                        break;
                    }
                }

                int bestSlot = -1;
                float bestScore = float.MinValue;

                for (int slot = 0; slot < InventorySlots; slot++)
                {
                    int itemType = _loadoutTypes[slot];

                    if (itemType <= 0 || _retryAt[slot] > Main.GameUpdateCount)
                    {
                        continue;
                    }

                    Item weapon = ContentSamples.ItemsByType[itemType];

                    if (weapon.useAmmo > 0 && !owner.HasAmmo(weapon))
                    {
                        continue;
                    }

                    GetEngagementRange(weapon, out float preferred, out float maximum);
                    bool ranged = maximum > SpearLikeMaximum;
                    bool hitsNow = distance <= maximum && (!ranged || clear);
                    bool whip = weapon.shoot > ProjectileID.None && ProjectileID.Sets.IsAWhip[weapon.shoot];
                    bool piercing = weapon.shoot > ProjectileID.None && ContentSamples.ProjectilesByType[weapon.shoot].penetrate != 1;
                    bool melee = weapon.CountsAsClass(DamageClass.Melee) && !weapon.noMelee;

                    // Cap the influence of raw DPS so a slow high-tier weapon cannot outrank a clear shot.
                    float damageRate = weapon.damage * 60f / Math.Max(1, weapon.useTime);
                    float score = Math.Min(70f, MathF.Sqrt(damageRate) * 2f);
                    score -= Math.Min(30f, Math.Abs(distance - preferred) * 0.08f);

                    if (hitsNow)
                    {
                        score += 150f;
                    }

                    if ((melee && distance <= 96f) || (elevated && ranged && clear))
                    {
                        score += 32f;
                    }

                    if ((grouped && (piercing || melee || whip)) || (withMinions && whip))
                    {
                        score += 28f;
                    }

                    if (weapon.mana > ManaCurrent && StaminaInitialized)
                    {
                        score -= 200f;
                    }

                    if (imitate && itemType == owner.HeldItem.type)
                    {
                        score += 55f;
                    }

                    if (slot < 10)
                    {
                        score += 5f;
                    }

                    if (slot == currentSlot)
                    {
                        score += _weaponAge < 150 ? 24f : -18f;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSlot = slot;
                    }
                }

                if (bestSlot >= 0 && bestSlot != currentSlot)
                {
                    NPC.ai[2] = bestSlot;
                    _weaponAge = 0;
                    State = MimicState.SwitchingWeapon;
                    NPC.netUpdate = true;
                }
            }

            // ── Movement (SmartFighter4 waypoint mode; npc.target is only used for LOS logging there) ──
            NPC.target = OwnerIndex;
            float topSpeed = Math.Max(owner.maxRunSpeed, owner.accRunSpeed);
            float acceleration = owner.runAcceleration;

            if (IsDrinkingCerulean)
            {
                NPC.velocity.X *= DrinkingVelocityRetention;
                return;
            }

            // Getting ready to drink Estus: if an enemy is crowding it, open up 6 tiles of space first; otherwise
            // just stop and wait for the swing in progress to finish (the state machine above starts the drink).
            if (State == MimicState.PreparingEstus)
            {
                if (crowdingEnemy == null)
                {
                    NPC.velocity.X *= 0.8f;
                    return;
                }

                int sideOfCrowder = Math.Sign(NPC.Center.X - crowdingEnemy.Center.X);

                if (sideOfCrowder == 0)
                {
                    sideOfCrowder = -NPC.direction;
                }

                Vector2 spaceWaypoint = crowdingEnemy.Center + new Vector2(sideOfCrowder * EstusSpaceSettleDistance, 0f);
                bool spaceWaypointDrifted = !_hasHeldWaypoint || Vector2.Distance(spaceWaypoint, _heldWaypoint) > WaypointRefreshDistance;

                if (spaceWaypointDrifted)
                {
                    _heldWaypoint = spaceWaypoint;
                    _hasHeldWaypoint = true;
                }

                SmartFighter4AI.Run(NPC, topSpeed, acceleration, doorBreakingDamage: DoorOpenValue, movementWaypoint: _heldWaypoint);
                return;
            }

            // Sidestep (from the evasion block): for StrafeTicks the only goal is to get out from under the threat.
            if (_strafeTicksLeft > 0)
            {
                Vector2 strafeWaypoint = NPC.Center + new Vector2(_strafeDirection * StrafeDistance, 0f);
                bool strafeWaypointDrifted = !_hasHeldWaypoint || Vector2.Distance(strafeWaypoint, _heldWaypoint) > WaypointRefreshDistance * 3f;

                if (strafeWaypointDrifted)
                {
                    _heldWaypoint = strafeWaypoint;
                    _hasHeldWaypoint = true;
                }

                SmartFighter4AI.Run(NPC, topSpeed, acceleration, doorBreakingDamage: DoorOpenValue, movementWaypoint: _heldWaypoint);
                return;
            }

            Vector2 waypoint;
            float stopDistance;

            // Winded (owner-side stamina below the threshold, OwnerFlags): a short breather near the target while the
            // pool refills, like a player who's run dry. The owner client also refuses attacks while winded (ChooseAttack).
            bool winded = (OwnerFlags & OwnerFlagWinded) != 0;

            if (target != null)
            {
                _idleWalking = false;

                // Stand at the weapon's preferred distance (or the back-off distance), on our own side of the target.
                int activeType = 0;
                bool activeSlotValid = ActiveSlot >= 0 && ActiveSlot < InventorySlots;

                if (activeSlotValid)
                {
                    activeType = _loadoutTypes[ActiveSlot];
                }

                float preferredDistance = RangedPreferred;
                float maximumDistance = RangedMaximum;

                if (activeType > 0)
                {
                    GetEngagementRange(ContentSamples.ItemsByType[activeType], out preferredDistance, out maximumDistance);
                }

                // Jump attack: a melee-range weapon and a target overhead that it can't reach from the ground (a
                // flyer, or something on a ledge). Launch speed is solved for the height: v = sqrt(2·g·h), clamped —
                // the owner client swings when the target comes into reach mid-air (ChooseAttack only needs range).
                if (_jumpAttackCooldown > 0)
                {
                    _jumpAttackCooldown--;
                }

                float heightAboveMimic = NPC.Center.Y - target.Center.Y;
                bool meleeRangeWeapon = maximumDistance <= SpearLikeMaximum;
                bool targetOverhead = Math.Abs(NPC.Center.X - target.Center.X) <= maximumDistance
                    && heightAboveMimic > maximumDistance * 0.6f
                    && heightAboveMimic <= JumpAttackMaxHeight;
                bool canJumpAttack = meleeRangeWeapon && targetOverhead && !winded && NPC.velocity.Y == 0f && _jumpAttackCooldown == 0 && State == MimicState.Fight;

                if (canJumpAttack)
                {
                    float launchSpeed = (float)Math.Sqrt(2f * NPC.gravity * heightAboveMimic);
                    NPC.velocity.Y = -Math.Clamp(launchSpeed, JumpAttackMinSpeed, JumpAttackMaxSpeed);
                    _jumpAttackCooldown = JumpAttackCooldownTicks;
                    NPC.netUpdate = true;
                }

                NPC spacingTarget = target;

                if (winded)
                {
                    float nearestGap = float.MaxValue;

                    // Make room from the closest nearby threat, even when combat selection is locked onto a boss.
                    // Ignore enemies already more than 5 tiles clear vertically; horizontal spacing cannot help there.
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        NPC enemy = Main.npc[i];

                        if (!UsefulFunctions.IsHostileThreat(enemy))
                        {
                            continue;
                        }

                        float verticalGap = Math.Abs(NPC.Center.Y - enemy.Center.Y) - (NPC.height + enemy.height) * 0.5f;
                        float horizontalEnemyGap = Math.Abs(NPC.Center.X - enemy.Center.X) - (NPC.width + enemy.width) * 0.5f;

                        if (verticalGap <= WindedNearDistance && horizontalEnemyGap < nearestGap)
                        {
                            nearestGap = horizontalEnemyGap;
                            spacingTarget = enemy;
                        }
                    }
                }

                int sideOfTarget = Math.Sign(NPC.Center.X - spacingTarget.Center.X);

                if (sideOfTarget == 0)
                {
                    sideOfTarget = -owner.direction;
                }

                if (winded)
                {
                    float halfWidths = (NPC.width + spacingTarget.width) * 0.5f;
                    float gapToTarget = Math.Abs(NPC.Center.X - spacingTarget.Center.X) - halfWidths;

                    if (gapToTarget >= WindedNearDistance)
                    {
                        NPC.velocity.X *= 0.8f;
                        NPC.direction = -sideOfTarget;
                        return;
                    }

                    preferredDistance = WindedSettleDistance + halfWidths;
                }

                // Pin a grounded opponent between two melee fighters. While the owner heals, guard their side.
                bool ownerMelee = owner.HeldItem.CountsAsClass(DamageClass.Melee);
                int ownerSide = Math.Sign(owner.Center.X - target.Center.X);

                if (!winded && ownerSide != 0 && maximumDistance <= SpearLikeMaximum && owner.Distance(target.Center) <= 180f)
                {
                    if (protectOwner)
                    {
                        sideOfTarget = ownerSide;
                    }
                    else if (ownerMelee && target.velocity.Y == 0f)
                    {
                        sideOfTarget = -ownerSide;
                    }
                }

                waypoint = spacingTarget.Center + new Vector2(sideOfTarget * preferredDistance, 0f);
                stopDistance = EngagementSlack;
            }
            else
            {
                // Follow 6–12 tiles from the owner: anywhere in that band it just stands; outside it, it walks to
                // 9 tiles. It keeps to whichever side it's on, except that when the owner is walking and the mimic
                // is AHEAD of them, it drops back behind.
                float offsetFromOwner = NPC.Center.X - owner.Center.X;
                float gapToOwner = Math.Abs(offsetFromOwner);
                int sideOfOwner = Math.Sign(offsetFromOwner);

                if (sideOfOwner == 0)
                {
                    sideOfOwner = -owner.direction;
                }

                bool ownerWalking = Math.Abs(owner.velocity.X) > 1f;
                bool aheadOfOwner = sideOfOwner == owner.direction;

                if (ownerWalking && aheadOfOwner)
                {
                    sideOfOwner = -owner.direction;
                }

                bool inFollowBand = gapToOwner >= FollowNearDistance
                    && gapToOwner <= FollowFarDistance
                    && Math.Abs(NPC.Center.Y - owner.Center.Y) < FollowFarDistance
                    && sideOfOwner == Math.Sign(offsetFromOwner);

                // Owner on the move: follow loosely. It starts catching up once it is out of the band or more than
                // 12 tiles behind, and keeps walking until it's back at ~8 tiles behind; in between it holds. The
                // hysteresis stops it stop-starting at a single distance while trailing a running owner.
                if (ownerWalking)
                {
                    _idleWalking = false;
                    bool behindOwner = sideOfOwner == Math.Sign(offsetFromOwner);
                    bool fallenBehind = !inFollowBand || gapToOwner > WalkingFollowStartDistance;
                    bool backAtSettle = behindOwner && gapToOwner <= FollowSettleDistance + IdleArriveSlack;

                    if (fallenBehind)
                    {
                        _catchingUp = true;
                    }
                    else if (backAtSettle)
                    {
                        _catchingUp = false;
                    }

                    if (!_catchingUp)
                    {
                        NPC.velocity.X *= 0.8f;
                        return;
                    }
                }
                else
                {
                    _catchingUp = false;
                }

                // Out of the band (or catching up to a walking owner): head for 8 tiles from the owner on its side;
                // the idle routine starts over once it's back in the band with the owner standing still.
                if (!inFollowBand || _catchingUp)
                {
                    _idleWalking = false;
                    waypoint = owner.Center + new Vector2(sideOfOwner * FollowSettleDistance, 0f);
                    stopDistance = EngagementSlack;
                }
                else
                {
                    // Idle routine (server-side rolls): pause facing the owner, then walk to a new spot in the band on
                    // its own side, at a walking pace; arriving starts the next pause.
                    if (_idleWalking)
                    {
                        _idleWalkTicks++;
                    }

                    bool idleArrived = Math.Abs(_idleTargetX - NPC.Center.X) <= IdleArriveSlack;
                    bool idleWalkTimedOut = _idleWalkTicks >= IdleWalkTimeoutTicks;

                    if (_idleWalking && (idleArrived || idleWalkTimedOut))
                    {
                        _idleWalking = false;
                        _idlePauseTicks = Main.rand.Next(IdlePauseMinTicks, IdlePauseMaxTicks + 1);
                    }

                    if (!_idleWalking && _idlePauseTicks > 0)
                    {
                        _idlePauseTicks--;
                        NPC.velocity.X *= 0.8f;
                        int faceOwner = Math.Sign(owner.Center.X - NPC.Center.X);

                        if (faceOwner != 0)
                        {
                            NPC.direction = faceOwner;
                        }

                        return;
                    }

                    if (!_idleWalking)
                    {
                        float spotDistance = Main.rand.NextFloat(FollowNearDistance, FollowFarDistance);
                        float spotX = owner.Center.X + sideOfOwner * spotDistance;

                        if (Math.Abs(spotX - NPC.Center.X) < IdleWalkMinDistance)
                        {
                            _idlePauseTicks = Main.rand.Next(IdlePauseMinTicks, IdlePauseMaxTicks + 1);
                            NPC.velocity.X *= 0.8f;
                            return;
                        }

                        _idleWalking = true;
                        _idleWalkTicks = 0;
                        _idleTargetX = spotX;
                        NPC.netUpdate = true;
                    }

                    waypoint = new Vector2(_idleTargetX, NPC.Center.Y);
                    stopDistance = EngagementSlack;
                    topSpeed *= IdleWalkSpeedFraction;
                }
            }

            float horizontalGap = Math.Abs(waypoint.X - NPC.Center.X);
            bool closeEnough = horizontalGap <= stopDistance && Math.Abs(waypoint.Y - NPC.Center.Y) < 64f;

            if (closeEnough)
            {
                NPC.velocity.X *= 0.8f;

                // Face the target while holding position (the next attack turns it anyway).
                if (target != null)
                {
                    int facing = Math.Sign(target.Center.X - NPC.Center.X);

                    if (facing != 0)
                    {
                        NPC.direction = facing;
                    }
                }

                return;
            }

            // SF4 discards its path and replans whenever the waypoint moves > 2px (RunWaypointMovement: newWaypoint),
            // so a waypoint that tracks a walking owner/enemy would run A* every tick. Hold it until the desired
            // spot drifts WaypointRefreshDistance away.
            float refreshDistance = WaypointRefreshDistance;

            if (winded)
            {
                refreshDistance = EngagementSlack;
            }

            bool waypointDrifted = !_hasHeldWaypoint || Vector2.Distance(waypoint, _heldWaypoint) > refreshDistance;

            if (waypointDrifted)
            {
                _heldWaypoint = waypoint;
                _hasHeldWaypoint = true;
            }

            SmartFighter4AI.Run(NPC, topSpeed, acceleration, doorBreakingDamage: DoorOpenValue, movementWaypoint: _heldWaypoint);
        }

        // ── Owner side: loadout, Cerulean, attack decision ─────────────────────────────────────────

        protected override void UpdateOwnerSide(Player owner)
        {
            _tryingUse = false;

            if (_ownerSlot != ActiveSlot)
            {
                _ownerSlot = ActiveSlot;
                _failedTicks = 0;
                _ownerWeaponTicks = 0;
            }

            // Estus and occupied minion slots are local player state. Relay both through the pose stream.
            OwnerFlags &= unchecked((byte)~(OwnerFlagProtect | OwnerFlagWithMinions | OwnerFlagFailed));

            if (owner.GetModPlayer<EstusFlaskPlayer>().IsDrinking)
            {
                OwnerFlags |= OwnerFlagProtect;
            }

            if (owner.maxMinions > GetMinionSlotsUsed(owner))
            {
                foreach (Projectile minion in Main.ActiveProjectiles)
                {
                    if (minion.owner == OwnerIndex && minion.minion)
                    {
                        OwnerFlags |= OwnerFlagWithMinions;
                        break;
                    }
                }
            }

            if (_failedTicks >= 15)
            {
                OwnerFlags |= OwnerFlagFailed;
                _failedTicks = 0;
            }

            if (NPC.velocity == Vector2.Zero)
            {
                _ownerStationaryTicks++;
            }
            else
            {
                _ownerStationaryTicks = 0;
            }

            _ownerGreatswordSwingActive = false;
            int greatswordSwingType = ModContent.ProjectileType<GreatswordSwing>();

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];

                if (!projectile.active || projectile.owner != OwnerIndex || projectile.type != greatswordSwingType)
                {
                    continue;
                }

                MirrorPuppetProjectile tag = projectile.GetGlobalProjectile<MirrorPuppetProjectile>();

                if (tag.FromMirrorPuppet && tag.PuppetNpcIndex == NPC.whoAmI)
                {
                    _ownerGreatswordSwingActive = true;
                    break;
                }
            }

            // Keep one Item instance per slot for weapon-specific state. If the inventory changed before
            // the owner received the NPC, rebuild from the server's snapshot instead.
            for (int slot = 0; slot < InventorySlots; slot++)
            {
                int itemType = _loadoutTypes[slot];

                if (itemType <= 0 || _ownerLoadout[slot] != null)
                {
                    continue;
                }

                Item item = owner.inventory[slot];
                int prefix = _loadoutPrefixes[slot];

                if (item.type == itemType && item.prefix == prefix)
                {
                    _ownerLoadout[slot] = item.Clone();
                }
                else
                {
                    Item copy = new Item();
                    copy.SetDefaults(itemType);
                    copy.Prefix(prefix);
                    _ownerLoadout[slot] = copy;
                }
            }

            // ── Winded: its own stamina pool (owner-side) ran low → stop attacking, and tell the server (OwnerFlags) so
            // its movement backs off. Hysteresis: winded at empty, fighting again at 30%. Only for classes that pay
            // weapon stamina — a Classic player's mimic never tires, same as the player.
            bool usesWeaponStamina = owner.GetModPlayer<tsorcRevampPlayer>().UsesWeaponStamina;
            float staminaMax = owner.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceMax2;
            staminaMax = Math.Max(1f, staminaMax);
            float staminaFraction = StaminaCurrent / staminaMax;
            bool winded = (OwnerFlags & OwnerFlagWinded) != 0;

            if (!usesWeaponStamina)
            {
                winded = false;
            }
            else if (!winded && staminaFraction <= WindedEnterFraction)
            {
                winded = true;
            }
            else if (winded && staminaFraction >= WindedExitFraction)
            {
                winded = false;
            }

            if (winded)
            {
                OwnerFlags = (byte)(OwnerFlags | OwnerFlagWinded);
            }
            else
            {
                OwnerFlags = (byte)(OwnerFlags & ~OwnerFlagWinded);
            }

            // ── Dodge roll: the server starts it (State → Rolling); the stamina it costs is charged here, to the
            // mimic's own pool, at exactly the owner's roll price. The pool may be overdrawn to zero, never below.
            // Then tell the server whether another roll is affordable (the player's rule: any stamina above zero).
            MimicState currentState = State;
            bool rollJustStarted = currentState == MimicState.Rolling && _ownerLastState != MimicState.Rolling;

            if (rollJustStarted)
            {
                float rollCost = owner.GetModPlayer<tsorcRevampPlayer>().RollStaminaCost;
                StaminaCurrent = Math.Max(0f, StaminaCurrent - rollCost);
            }

            _ownerLastState = currentState;

            if (StaminaCurrent > 0f)
            {
                OwnerFlags = (byte)(OwnerFlags | OwnerFlagCanRoll);
            }
            else
            {
                OwnerFlags = (byte)(OwnerFlags & ~OwnerFlagCanRoll);
            }

            // A use in progress (as of last tick's ItemCheck): the server holds off on Estus until it's over.
            bool attacking = UseState.ItemAnimation > 0 || HasAttachedWeapon;

            if (attacking)
            {
                OwnerFlags = (byte)(OwnerFlags | OwnerFlagAttacking);
            }
            else
            {
                OwnerFlags = (byte)(OwnerFlags & ~OwnerFlagAttacking);
            }

            // ── Cerulean (mana pool is owner-side, so the whole flask lives here) ──
            CeruleanFlaskPlayer cerulean = owner.GetModPlayer<CeruleanFlaskPlayer>();

            if (!_ceruleanInitialized)
            {
                _ceruleanInitialized = true;
                _ceruleanChargesMax = cerulean.CeruleanChargesMax;
                _ceruleanCharges = _ceruleanChargesMax;
            }

            if (_ceruleanRestoreTicksLeft > 0)
            {
                _ceruleanRestoreTicksLeft--;
                _ceruleanAccumulator += _ceruleanManaPerTick;
                int wholeMana = (int)_ceruleanAccumulator;

                if (wholeMana > 0)
                {
                    _ceruleanAccumulator -= wholeMana;
                    ManaCurrent = Math.Min(owner.statManaMax2, ManaCurrent + wholeMana);
                }
            }

            if (IsDrinkingCerulean)
            {
                _ceruleanDrinkTimer++;

                if (_ceruleanDrinkTimer >= _ceruleanDrinkTicks)
                {
                    // Same restore formula as the player's flask (CeruleanFlaskPlayer.UpdateDrinkingCerulean), from
                    // the owner's live flask stats, spread over the owner's restoration window.
                    ArcaneSorceryPlayer arcane = owner.GetModPlayer<ArcaneSorceryPlayer>();
                    float flatGain = cerulean.CeruleanManaGain * arcane.CeruleanFlatManaGainMult;
                    float totalGain = (flatGain + cerulean.CeruleanManaGainMaxManaBonus) * cerulean.CeruleanManaGainManaRegenBonus * cerulean.CeruleanRestorationTimerBonus;
                    int restoreTicks = Math.Max(1, (int)cerulean.CeruleanRestorationTimerMax);

                    _ceruleanCharges--;
                    _ceruleanRestoreTicksLeft = restoreTicks;
                    _ceruleanManaPerTick = totalGain / restoreTicks;
                    _ceruleanAccumulator = 0f;
                    _ceruleanDrinkTimer = -1;

                    CombatText.NewText(NPC.Hitbox, CombatText.HealMana, (int)totalGain);
                    SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.5f }, NPC.Center);
                    SoundEngine.PlaySound(SoundID.Item3, NPC.Center);
                }

                return;
            }

            Item weapon = ActiveWeapon;
            bool weaponUsesMana = weapon != null && !weapon.IsAir && weapon.mana > 0;
            bool lowMana = ManaCurrent < owner.statManaMax2 * CeruleanDrinkManaFraction;
            bool canStartCerulean = State == MimicState.Fight
                && UseState.ItemAnimation == 0
                && weaponUsesMana
                && lowMana
                && _ceruleanCharges > 0
                && _ceruleanRestoreTicksLeft == 0;

            if (canStartCerulean)
            {
                _ceruleanDrinkTimer = 0;
                _ceruleanDrinkTicks = Math.Max(1, (int)(cerulean.CeruleanDrinkTimerMax * 60f));
            }
        }

        protected override bool ChooseAttack(Player owner, out Vector2 aimWorld)
        {
            aimWorld = NPC.Center + new Vector2(NPC.direction * 100f, 0f);

            bool winded = (OwnerFlags & OwnerFlagWinded) != 0;

            if (State != MimicState.Fight || IsDrinkingCerulean || winded)
            {
                return false;
            }

            bool targetIndexValid = TargetIndex >= 0 && TargetIndex < Main.maxNPCs;

            if (!targetIndexValid)
            {
                return false;
            }

            NPC target = Main.npc[TargetIndex];

            if (!UsefulFunctions.IsHostileThreat(target))
            {
                return false;
            }

            Item weapon = ActiveWeapon;

            if (weapon == null || weapon.IsAir || (weapon.useAmmo > 0 && !owner.HasAmmo(weapon)))
            {
                return false;
            }

            // Release sustained fire periodically so the server sees free hands and can choose a better weapon.
            _ownerWeaponTicks++;

            if (_ownerWeaponTicks >= 150)
            {
                if (UseState.ItemAnimation == 0 && !HasAttachedWeapon)
                {
                    _ownerWeaponTicks = 0;
                }

                return false;
            }

            if (target.boss && owner.GetModPlayer<tsorcRevampPlayer>().UsesWeaponStamina)
            {
                float rollReserve = owner.GetModPlayer<tsorcRevampPlayer>().RollStaminaCost;
                float cost = tsorcRevampStaminaPlayer.LegacyWeaponStaminaCost(weapon.useAnimation);
                float capacity = owner.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceMax2;

                if (StaminaCurrent < Math.Min(capacity * 0.8f, rollReserve + cost))
                {
                    return false;
                }
            }

            GetEngagementRange(weapon, out _, out float maximumDistance);
            float distance = Vector2.Distance(NPC.Center, target.Center);

            if (distance > maximumDistance)
            {
                return false;
            }

            // Ranged weapons need a clear line; melee swings don't (the SF4 path walks it into reach).
            bool rangedWeapon = maximumDistance > SpearLikeMaximum;

            if (rangedWeapon && !Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1))
            {
                return false;
            }

            // Lead moving targets by projectile travel time. Master Buster has an instant hit line.
            aimWorld = target.Center;
            bool instantBeam = weapon.shoot == ModContent.ProjectileType<Content.Projectiles.MasterBuster>();

            if (!instantBeam && weapon.shootSpeed > 0f)
            {
                float travelTicks = Math.Min(MaxLeadTicks, distance / weapon.shootSpeed);
                aimWorld += target.velocity * travelTicks;
            }

            bool tapInputWeapon = weapon.ModItem is Greatsword;

            // Gwyn accepts paid taps during an active cut to queue ONE follow-up. Repeated taps were charging
            // several uses for that same queued cut. Finish the actual swing before paying for another tap.
            if (tapInputWeapon && _ownerGreatswordSwingActive)
            {
                return false;
            }

            // Greatswords press for one tick, then release to choose a cut instead of the charged hold action.
            bool pressedLastTick = UseState.PreviousControlUseItem;
            bool tapRelease = tapInputWeapon && pressedLastTick;
            bool useIdle = UseState.ItemAnimation == 0;
            bool releaseBetweenUses = !weapon.autoReuse && !weapon.channel && useIdle && pressedLastTick;

            if (tapRelease || releaseBetweenUses)
            {
                return false;
            }

            _tryingUse = useIdle && !HasAttachedWeapon && UseState.ItemTime == 0 && UseState.ReuseDelay == 0;
            _usesBefore = UsesStartedTotal;
            return true;
        }

        protected override void AfterWeaponUse(Player owner, Item weapon)
        {
            base.AfterWeaponUse(owner, weapon);

            if (_tryingUse && UsesStartedTotal == _usesBefore)
            {
                _failedTicks++;
            }
            else if (UseState.ItemAnimation > 0 || HasAttachedWeapon)
            {
                _failedTicks = 0;
            }
        }

        protected override float GetStaminaRegenGain(Player owner)
        {
            float gain = owner.GetModPlayer<tsorcRevampStaminaPlayer>().UnrestrictedStaminaRegenGain;

            if (_ownerStationaryTicks >= tsorcRevampStaminaPlayer.StationaryRegenDelayTicks)
            {
                gain *= tsorcRevampStaminaPlayer.StationaryRegenMult;
            }

            return gain;
        }

        // ── Aggro, network extras, display ──────────────────────────────────────────────────────

        /// <summary>All the owner's minion slots, up to <see cref="MinionSlotCost"/> (design §2). A non-summoner with
        /// one slot pays one; a summoner pays three and keeps the rest.</summary>
        public override float GetMinionSlotsUsed(Player owner)
        {
            return Math.Min(MinionSlotCost, owner.maxMinions);
        }

        public override bool DrawsAggro => true;

        public override bool CanDrawAggroNow => State != MimicState.Summoning && State != MimicState.Dissolving;

        protected override bool HasOwnerActivity => IsDrinkingCerulean;

        /// <summary>Sync the owner-side flask state and stamina fill through the existing pose and idle updates.</summary>
        protected override void WriteOwnerExtras(BinaryWriter writer)
        {
            writer.Write((short)_ceruleanDrinkTimer);
            writer.Write((short)_ceruleanDrinkTicks);
            writer.Write((byte)_ceruleanCharges);
            writer.Write((byte)_ceruleanChargesMax);
            float staminaFill = GetOwnerStaminaFill();
            writer.Write((byte)MathF.Round(staminaFill * byte.MaxValue));
        }

        protected override void ReadOwnerExtras(BinaryReader reader)
        {
            _ceruleanDrinkTimer = reader.ReadInt16();
            _ceruleanDrinkTicks = reader.ReadInt16();
            _ceruleanCharges = reader.ReadByte();
            _ceruleanChargesMax = reader.ReadByte();
            _syncedStaminaFill = reader.ReadByte();
        }

        private float GetOwnerStaminaFill()
        {
            tsorcRevampStaminaPlayer stamina = Main.LocalPlayer.GetModPlayer<tsorcRevampStaminaPlayer>();
            float maximum = Math.Max(1f, stamina.staminaResourceMax2);
            return MathHelper.Clamp(StaminaCurrent / maximum, 0f, 1f);
        }

        private Rectangle HoverBounds
        {
            get
            {
                if (StaysBehindSolidTiles)
                {
                    return Rectangle.Empty;
                }

                // The display clone uses the NPC's position but the NPC texture is only one pixel.
                Rectangle bounds = NPC.Hitbox;
                bounds.Inflate(4, 3);
                return bounds;
            }
        }

        private bool IsHovered => NPC.ShowNameOnHover
            && !Main.hideUI
            && !Main.mapFullscreen
            && !Main.LocalPlayer.mouseInterface
            && HoverBounds.Contains(Main.MouseWorld.ToPoint());

        public override void ModifyHoverBoundingBox(ref Rectangle boundingBox)
        {
            boundingBox = HoverBounds;
        }

        public override bool? DrawHealthBar(byte hbPosition, ref float scale, ref Vector2 position)
        {
            if (IsHovered)
            {
                return false;
            }

            return null;
        }

        public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (!IsHovered)
            {
                return;
            }

            float healthFill = MathHelper.Clamp(NPC.life / (float)Math.Max(1, NPC.lifeMax), 0f, 1f);
            float staminaFill = _syncedStaminaFill / (float)byte.MaxValue;

            if (OwnerIndex == Main.myPlayer && StaminaInitialized)
            {
                staminaFill = GetOwnerStaminaFill();
            }

            Vector2 top = NPC.Top - screenPos;
            int left = (int)top.X - HoverBarWidth / 2;
            int healthTop = (int)top.Y - 18;
            int staminaTop = healthTop + HoverBarHeight + 3;
            DrawHoverBar(spriteBatch, left, healthTop, healthFill, new Color(230, 84, 91));
            DrawHoverBar(spriteBatch, left, staminaTop, staminaFill, new Color(119, 211, 91));
        }

        private static void DrawHoverBar(SpriteBatch spriteBatch, int left, int top, float fill, Color fillColor)
        {
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Rectangle outline = new Rectangle(left, top, HoverBarWidth, HoverBarHeight);
            Rectangle interior = new Rectangle(left + 1, top + 1, HoverBarWidth - 2, HoverBarHeight - 2);
            spriteBatch.Draw(pixel, outline, Color.Black);
            spriteBatch.Draw(pixel, interior, new Color(54, 52, 59));

            int fillWidth = (int)MathF.Round(interior.Width * fill);

            if (fillWidth > 0)
            {
                interior.Width = fillWidth;
                spriteBatch.Draw(pixel, interior, fillColor);
            }
        }

        /// <summary>The rise: fully sunk (hidden behind the ground) while the pool spreads, then eases up out of it.</summary>
        protected override Vector2 DisplayDrawOffset
        {
            get
            {
                // Dissolve: sinks back down, slow at first then faster (ease-in), the reverse of the rise.
                if (State == MimicState.Dissolving)
                {
                    float sinkProgress = Math.Clamp(_stateTimer / (float)DissolveTicks, 0f, 1f);
                    return new Vector2(0f, sinkProgress * sinkProgress * NPC.height);
                }

                if (State != MimicState.Summoning)
                {
                    return Vector2.Zero;
                }

                float riseProgress = (_stateTimer - SummonPoolTicks) / (float)(SummonTicks - SummonPoolTicks);
                riseProgress = Math.Clamp(riseProgress, 0f, 1f);

                // Ease-out cubic: fast out of the pool, settling as it finishes forming.
                float remaining = 1f - riseProgress;
                float eased = 1f - remaining * remaining * remaining;
                float sinkDepth = (1f - eased) * NPC.height;
                return new Vector2(0f, sinkDepth);
            }
        }

        protected override void DecorateDisplayClone(Player clone)
        {
            // The flask draw layer (tsorcRevampPlayerHeldDrawLayers) reads the drawn player's own Estus/Cerulean
            // ModPlayer state, so setting the CLONE's copies puts the flask in the mimic's hand.
            EstusFlaskPlayer cloneEstus = clone.GetModPlayer<EstusFlaskPlayer>();
            bool drinkingEstus = State == MimicState.DrinkingEstus;
            float estusDrinkSeconds = Math.Max(1, _stats.EstusDrinkTicks) / 60f;
            cloneEstus.IsDrinking = drinkingEstus;
            cloneEstus.EstusDrinkTimer = drinkingEstus ? _stateTimer / 60f : 0f;
            cloneEstus.EstusDrinkTimerMax = estusDrinkSeconds;
            cloneEstus.EstusChargesCurrent = _estusCharges;
            cloneEstus.EstusChargesMax = Math.Max(1, _stats.EstusChargesMax);

            CeruleanFlaskPlayer cloneCerulean = clone.GetModPlayer<CeruleanFlaskPlayer>();
            float ceruleanDrinkSeconds = Math.Max(1, _ceruleanDrinkTicks) / 60f;
            cloneCerulean.IsDrinking = IsDrinkingCerulean;
            cloneCerulean.CeruleanDrinkTimer = IsDrinkingCerulean ? _ceruleanDrinkTimer / 60f : 0f;
            cloneCerulean.CeruleanDrinkTimerMax = ceruleanDrinkSeconds;
            cloneCerulean.CeruleanChargesCurrent = _ceruleanCharges;
            cloneCerulean.CeruleanChargesMax = Math.Max(1, _ceruleanChargesMax);

            // Raised drinking arm, same frame and start point as the player's flasks.
            bool estusPose = drinkingEstus && _stateTimer >= _stats.EstusDrinkTicks * DrinkPoseStartFraction;
            bool ceruleanPose = IsDrinkingCerulean && _ceruleanDrinkTimer >= _ceruleanDrinkTicks * DrinkPoseStartFraction;

            if (estusPose || ceruleanPose)
            {
                clone.bodyFrame = PlayerFrames.Use2.ToRectangle();
            }

            // Dodge roll: one full tumble over the roll's length, tucked legs — the player's own roll visual
            // (tsorcRevampPlayer.UpdateDodging: rotation lerps to ±2π, forcedLegFrame = Jump).
            clone.fullRotation = 0f;

            if (State == MimicState.Rolling)
            {
                float rollProgress = Math.Clamp(_stateTimer / (float)RollTicks, 0f, 1f);
                int rollFacing = NPC.direction == 0 ? 1 : NPC.direction;
                clone.fullRotation = rollFacing * rollProgress * MathHelper.TwoPi;
                clone.fullRotationOrigin = RollRotationOrigin;
                clone.legFrame = PlayerFrames.Jump.ToRectangle();
            }
        }

        // ── Damage taken: the owner's rules, not an NPC's (design §11.6) ─────────────────────────────

        /// <summary>The owner's post-hit immunity: 40 ticks, 80 with a Cross Necklace-type longInvince (vanilla Player.Hurt).</summary>
        internal override int PostHitImmunityTicks
        {
            get
            {
                bool ownerIndexValid = OwnerIndex >= 0 && OwnerIndex < Main.maxPlayers;

                if (ownerIndexValid && Main.player[OwnerIndex].longInvince)
                {
                    return 80;
                }

                return base.PostHitImmunityTicks;
            }
        }

        /// <summary>
        /// Every hit is taken the way the owner would take it. NPC strikes count defense at 50%; a player counts it at
        /// their own DefenseEffectiveness (0.75 Expert, 1.0 Master, plus gear), so the ratio is applied on top. Then the
        /// owner's damage reduction (endurance). The projectile, contact and decoy hooks apply progression where the
        /// attacker is known. Owner stats are read live (the server updates every player).
        /// </summary>
        public override void ModifyIncomingHit(ref NPC.HitModifiers modifiers)
        {
            bool ownerIndexValid = OwnerIndex >= 0 && OwnerIndex < Main.maxPlayers;

            if (!ownerIndexValid)
            {
                return;
            }

            Player owner = Main.player[OwnerIndex];
            float defenseRatio = owner.DefenseEffectiveness.Value / NpcDefenseEffectiveness;
            modifiers.DefenseEffectiveness *= defenseRatio;

            float damageReduction = MathHelper.Clamp(owner.endurance, 0f, 1f);
            modifiers.FinalDamage *= 1f - damageReduction;
        }

        /// <summary>NPC.HitModifiers' default defense effectiveness (vanilla: NPC defense counts half).</summary>
        private const float NpcDefenseEffectiveness = 0.5f;

        /// <summary>Hostile projectiles hurt players for twice their damage (vanilla Projectile.Damage: DamageVar(damage) x 2)
        /// but friendly NPCs for once — so the mimic took half of what its owner would.</summary>
        public override void ModifyHitByProjectile(Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            if (projectile.hostile)
            {
                modifiers.SourceDamage *= 2f;
                bool bossAttack = projectile.GetGlobalProjectile<tsorcGlobalProjectile>().BossSource;
                modifiers.FinalDamage *= ProgressionScaling.DamageTakenScale(bossAttack);
            }
        }

        // Rising out of its pool or melting back into it: the ground must hide the buried part even under Hunter vision.
        internal override bool StaysBehindSolidTiles => State == MimicState.Summoning || State == MimicState.Dissolving;

        public override void HitEffect(NPC.HitInfo hit)
        {
            // Starts the shared post-hit immunity (FriendlyPuppetNPC).
            base.HitEffect(hit);

            if (Main.dedServ)
            {
                return;
            }

            int dustCount = 4;

            if (NPC.life <= 0)
            {
                dustCount = 40;
            }

            // Dark liquid-metal splash.
            for (int i = 0; i < dustCount; i++)
            {
                Dust dust = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.Asphalt, hit.HitDirection * 2f, -2f, 0, default, 1.2f);
                dust.noGravity = NPC.life <= 0;
            }
        }

        // ── Helpers (shared by the server's weapon choice/movement and the owner's attack decision) ─────

        /// <summary>Filters items for the summon snapshot. Ammo availability is checked when choosing and using a weapon.</summary>
        private static bool IsLoadoutWeapon(Item item)
        {
            if (item == null || item.IsAir || item.damage <= 0 || item.useStyle == ItemUseStyleID.None)
            {
                return false;
            }

            if (item.consumable || item.ammo != AmmoID.None || item.healLife > 0 || item.healMana > 0)
            {
                return false;
            }

            bool shootsWhip = item.shoot > ProjectileID.None && ProjectileID.Sets.IsAWhip[item.shoot];
            bool summonStaff = !shootsWhip && (item.sentry || item.DamageType.CountsAsClass(DamageClass.Summon));

            if (summonStaff)
            {
                return false;
            }

            bool isTool = item.pick > 0 || item.axe > 0 || item.hammer > 0;
            bool weaponClassifiedTool = global::tsorcRevamp.tsorcRevamp.WeaponClassifiedTools != null && global::tsorcRevamp.tsorcRevamp.WeaponClassifiedTools.Contains(item.type);

            if (isTool && !weaponClassifiedTool)
            {
                return false;
            }

            return true;
        }
    }

    /// <summary>The owner's stats at summon time. Travels in the spawn request and in SendExtraAI.</summary>
    internal struct MimicStats
    {
        public int LifeMax;
        public int Defense;
        public int EstusChargesMax;
        public int EstusHeal;
        public int EstusDrinkTicks;
        public int EstusHealTicks;

        public void Write(BinaryWriter writer)
        {
            writer.Write(LifeMax);
            writer.Write(Defense);
            writer.Write((byte)EstusChargesMax);
            writer.Write(EstusHeal);
            writer.Write((short)EstusDrinkTicks);
            writer.Write((short)EstusHealTicks);
        }

        public static MimicStats Read(BinaryReader reader)
        {
            MimicStats stats = new MimicStats();
            stats.LifeMax = reader.ReadInt32();
            stats.Defense = reader.ReadInt32();
            stats.EstusChargesMax = reader.ReadByte();
            stats.EstusHeal = reader.ReadInt32();
            stats.EstusDrinkTicks = reader.ReadInt16();
            stats.EstusHealTicks = reader.ReadInt16();
            return stats;
        }
    }

    /// <summary>/mimic — summon a Soul Mimic (until the summon item exists). Chat command: runs on the owner's client,
    /// which snapshots its own stats and, in multiplayer, asks the server to spawn it.</summary>
    public class SoulMimicCommand : ModCommand
    {
        public override CommandType Type => CommandType.Chat;

        public override string Command => "mimic";

        public override string Description => "Summon a Soul Mimic with your HP, defense, Estus, Cerulean and inventory weapons. /mimictest clear removes it.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (caller.Player == null)
            {
                return;
            }

            // Debug path: skips the Mimic Rune cooldown and slot checks, but still needs the buff — the server treats a
            // mimic whose owner has no SoulMimicBuff as dismissed.
            caller.Player.AddBuff(ModContent.BuffType<Buffs.Weapons.Summon.SoulMimicBuff>(), SoulMimic.SummonBuffGraceTicks);
            SoulMimic.RequestSpawn(caller.Player);
            caller.Reply("Soul Mimic summoned (debug: no cooldown).", Color.Lime);
        }
    }
}
