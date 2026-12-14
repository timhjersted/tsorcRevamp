using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.Default;
using tsorcRevamp.Systems;
using tsorcRevamp.Systems.ArcaneSorcery;
using tsorcRevamp.Systems.CeruleanFlask;
using tsorcRevamp.Systems.Conqueror;
using tsorcRevamp.Systems.Electrocute;
using tsorcRevamp.Systems.LethalTempo;
using ElectrocuteReadyBuff = tsorcRevamp.Systems.Electrocute.Electrocute;

namespace tsorcRevamp.Utilities.Balance
{
    /// <summary>
    /// Boss-encounter balance telemetry: one self-contained JSON record per boss fight, appended to one long-lived file
    /// per character (tsorcRevamp-balance-TAG.jsonl) so a player can hand over one attachment per run after weeks of play.
    ///
    /// Deliberately NOT the same thing as <see cref="NPCs.Invaders.PuppetAttackTelemetry"/> — that one is
    /// per-frame AI debugging that rolls a new file per session. This one is low-volume balance data
    /// (~2-4 KB per boss kill) meant to survive across sessions and be shared.
    ///
    /// Single-player only for now: in multiplayer, damage resolves across client/server boundaries and
    /// per-weapon attribution silently stops being trustworthy, which is worse than having no data.
    /// </summary>
    internal static class BalanceLog
    {
        internal const string FilePrefix = "tsorcRevamp-balance";

        /// <summary>This character's log file: one per character, named with the 4-character tag stored in the character
        /// save (see <see cref="BalanceLogPlayer"/>). Old single-file logs (tsorcRevamp-balance.jsonl) are left alone.</summary>
        internal static string FileName => $"{FilePrefix}-{CharacterTag}.jsonl";

        /// <summary>The current character's tag. Never the character's name, so an uploaded file does not name anyone.</summary>
        internal static string CharacterTag
        {
            get
            {
                Player player = Main.LocalPlayer;
                if (player == null)
                {
                    return "0000";
                }

                return player.GetModPlayer<BalanceLogPlayer>().Tag;
            }
        }

        // A field left out of a record means its default: 0, false, null, an empty string or an empty list. About a third of
        // the bytes in a record were zeros and empty lists, so analysis must read a missing field as 0 / false / empty.
        private static readonly JsonSerializerSettings JsonSettings = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
            DefaultValueHandling = DefaultValueHandling.Ignore,
            ContractResolver = new OmitEmptyResolver(),
            Formatting = Formatting.None,
        };

        /// <summary>Newtonsoft's default-value handling skips zeros and false but not empty strings, lists or dictionaries;
        /// this skips those too.</summary>
        private sealed class OmitEmptyResolver : DefaultContractResolver
        {
            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                JsonProperty property = base.CreateProperty(member, memberSerialization);
                Type propertyType = property.PropertyType;

                if (propertyType == typeof(string))
                {
                    property.ShouldSerialize = instance => !string.IsNullOrEmpty((string)property.ValueProvider.GetValue(instance));
                }
                else if (typeof(ICollection).IsAssignableFrom(propertyType))
                {
                    property.ShouldSerialize = instance =>
                    {
                        object value = property.ValueProvider.GetValue(instance);
                        return value is not ICollection collection || collection.Count > 0;
                    };
                }

                return property;
            }
        }

        // Weapons beyond the top few by boss damage are written as a short summary instead of a full record.
        private const int FullWeaponRecords = 5;

        // Loadout ids already written to the current file this session, so each is written once.
        private static readonly HashSet<string> LoadoutsWritten = new();

        /// <summary>Runtime master switch. Default on — the file is local, tiny, and only leaves the
        /// machine if the player uploads it themselves.</summary>
        internal static bool Enabled = true;

        /// <summary>Roll the file before it can ever approach a Discord attachment limit.</summary>
        private const long MaxFileBytes = 8L * 1024L * 1024L;

        /// <summary>Bump when a field's meaning changes, so analysis can split data taken before and after.
        /// 2 = group encounters (boss bag / participant kill detection), per-attempt and engagement fields.
        /// 3 = per-projectile damage split, automatic loadout description, and bench normalizedDps now divides by
        /// total (class + generic) damage; the old class-only figure is classOnlyNormalizedDps.
        /// 4 = Mana Burn uptime and damage, per-second stamina, Cerulean drinks counted at drink completion with mana
        /// restored, and max mana at the end of the fight.
        /// 6 = one file per character (tag in the name), equipment moved to separate "loadout" lines referenced by
        /// loadoutId, weapons beyond the top five reduced to otherWeapons summaries, manaTimeline dropped when no mana
        /// was used, enemy-kill samples (event "kill") in the same file, and fields at their default (0, false, empty) left out
        /// of every record.
        /// 7 = world-progress scaling (Systems/ProgressionScaling.cs): enemy damage now ramps through one damage-taken multiplier
        /// (encounter damageTakenScale; divide damageTaken by it to compare across progress), enemy HP through progressLifeScale /
        /// enemyProgressLifeScale, plus hmBossesDowned and the kill sample's shmDowned.
        /// 8 = language-independent names: prefixCounts keyed by internal prefix name (EquipSlot.prefixKey) and gear.buffs as
        /// internal buff names; new gear stats (resistance, thorns, luck, moveSpeed, attackSpeed, armorPenetration, manaCost,
        /// staminaRegenMult), the curse rolls (gear.curse / gear.powerfulCurse), per-buff uptime (encounter buffUptime), and stamina
        /// gained by source (encounter staminaGained).
        /// 9 = multi-NPC fights are one encounter named after their root boss: EncounterPresentationRegistry groups (Twins under
        /// Cataluminance, Wyvern Mage Disciple under Wyvern Mage, Eater of Worlds body and tail now count as boss damage), bosses spawned by a
        /// participant join at spawn (Serris X, the Okiku chain), a fight first hit on a body segment is named after its head, and a
        /// boss bag only ends the fight when a participant dropped it and no other participant is alive. New encounter field
        /// bossesInFight; new "heartbeat" lines (play and active time every 5 minutes and on world exit).
        /// Revision 10: track iconic weapon reinforcement (reinforceable, reinforcementLevel 0-10,
        /// reinforcementUpgrades, reinforcedBaseDamage) on WeaponUsage and WeaponBenchmark records.
        /// Revision 11: Bearer of the Curse class mechanics through the fight. Encounter conqueror and lethalTempo: time at each
        /// stack count, 1 Hz stack line, boss damage by stack count, whip / bolt damage. Encounter electrocute: procs, proc
        /// distance scale and damage, cooldown vs ready time, average ranged multiplier. Encounter arcaneSorcery: damage taken
        /// and mana spent during Mana Burn, out-of-mana and Mana Sickness lockout time.
        /// Revision 12: WeaponBenchmark stNeutralDps (single-target, gear/crit/prefix-free; the reinforcement bands' unit), and the
        /// content fingerprint now covers iconic weapon reinforcement curves, so a curve retune marks older runs stale.
        /// Revision 13: WeaponBenchmark singleTargetDps/stNeutralDps take the duration correction from the best dummy's own hits
        /// (crowd runs of slow weapons read ~4% high before), and windowSeconds is the exact divisor instead of whole seconds.</summary>
        internal const int LoggerRevision = 13;

        private const int SampleIntervalTicks = 60;
        private const int MaxEncounterTicks = 60 * 60 * 30;   // 30 minutes, runaway guard

        // A boss with no living participant for this long has really left (despawned or died). Shorter gaps are
        // phase changes and spawn handoffs - the Twins becoming Cataluminance, a worm's next segment - and the
        // fight carries on as one encounter.
        private const int ParticipantGraceTicks = 60 * 5;

        // After an encounter ends, hits on its former participants cannot open a new one for this long. Without
        // it a lingering projectile or a worm segment still wriggling after the kill logs a junk encounter.
        private const int EchoSuppressionTicks = 60 * 5;

        // Kill-time target the fights are designed around. A kill under 60% of the minimum is flagged as bypassed.
        // Master has its own, longer band: bosses carry about 1.27x Expert HP there, so holding Master to the Expert band
        // would push HP tuning down and leave Expert too short. Every other mode uses the Expert band.
        // Expert: 3m 30s is the target for major bosses, 2m 30s the fast end with strong weapons (was 2m 00s-3m 00s before 2026-11-30).
        // Each encounter records the band it was judged against, so older records keep their own.
        private const int TargetTtkMinSeconds = 150;
        private const int TargetTtkMaxSeconds = 210;
        // Master: the Expert band x1.25 (3m 08s-4m 23s), from the median 1.27x Master/Expert boss HP. Was 2m 30s-3m 45s before 2026-11-30.
        private const int MasterTargetTtkMinSeconds = 188;
        private const int MasterTargetTtkMaxSeconds = 263;
        // Attraidies' final form is the main boss and gets a longer band: 3m 00s-4m 00s Expert, x1.25 on Master (3m 45s-5m 00s).
        // His earlier forms (Shogun Mask, Dragon Mask, Okiku) log as their own encounters and keep the general band.
        private const int AttraidiesTargetTtkMinSeconds = 180;
        private const int AttraidiesTargetTtkMaxSeconds = 240;
        private const int AttraidiesMasterTargetTtkMinSeconds = 225;
        private const int AttraidiesMasterTargetTtkMaxSeconds = 300;
        private const float BypassedFightFraction = 0.6f;

        private const int MaxHitsTakenKept = 300;
        private const int TopHitsTakenReported = 15;

        // Items that are not on the progression curve. Fights using one are flagged, not dropped.
        private const int OutlierBaseDamage = 10000;
        private static readonly HashSet<string> OutlierItemNames = new() { "DivineBoomCannon" };

        private static BalanceEncounter _current;
        private static readonly Dictionary<int, WeaponUsage> Weapons = new();
        private static readonly Dictionary<int, NpcDamage> NpcDamageByType = new();

        // Every NPC that is part of the current boss fight, keyed by slot with the type kept to detect a recycled slot.
        private static readonly Dictionary<int, int> Participants = new();
        private static readonly Dictionary<int, int> RecentlyEndedParticipants = new();
        private static long _lastEndTick = -1;
        private static long _emptySinceTick = -1;
        private static bool _participantDied;
        private static bool _bagDropped;
        private static int _damageThisSecond;
        private static long _lastBossLifeSum;
        private static long _lowestBossLifeSum;

        // The current fight's EncounterPresentationRegistry entry. When it has several member types (the Twins with Cataluminance,
        // Wyvern Mage with its dragon, the Eater of Worlds' segments), every member counts as a boss part.
        private static BossEncounterPresentation _fightEntry;

        // Which NPC spawned each slot, from GlobalNPC.OnSpawn: parent slot and type, plus the child's type so a reused slot is
        // recognised. Keeps a phase handoff (Serris -> Serris X, the Okiku chain) in one fight and names a fight after its root boss.
        private static readonly Dictionary<int, (int ParentSlot, int ParentType, int ChildType)> SpawnParents = new();

        // NPCs a participant spawned this tick. Joined on the next Update, once the spawner has had the chance to set realLife.
        private static readonly List<(int Slot, int Type)> PendingSpawnJoins = new();

        // lifeMax each boss head was last seen with, to catch a boss that raises its own max mid-fight (Pinwheel 2k -> 5k).
        private static readonly Dictionary<int, int> ParticipantLifeMax = new();

        // True from a lifeMax increase until the boss has healed back to full, so the heal-up is not read as damage.
        private static bool _awaitingFullHeal;

        private static readonly List<HitTaken> HitsTaken = new();
        private static readonly Dictionary<string, DamageSourceUsage> DamageSources = new();
        private static readonly Dictionary<string, HealingUsage> HealingSources = new();
        private static readonly Dictionary<string, AttackUsage> AttackStats = new();
        private static readonly Dictionary<int, (string Attack, int StartTick)> OpenAttackByNpc = new();

        // Attempt bookkeeping, per boss type for the life of the game session.
        private static readonly Dictionary<int, int> AttemptCountByBoss = new();
        private static readonly Dictionary<int, string> FightGroupByBoss = new();
        private static readonly HashSet<int> WeaponsUsedThisSession = new();

        private static string _sessionId;
        private static long _startTick;
        private static long _nextSampleTick;
        private static bool _lastPlayerDead;
        private static string _startGearFingerprint;
        private static bool _lastManaBurnActive;
        private static int _manaBurnTicks;
        private static int _manaBurnActivations;
        private static long _damageDuringManaBurn;
        private static int _lastConquerorStacks;
        private static int _lastLethalTempoStacks;
        private static int _ceruleanDrinks;
        private static long _ceruleanManaRestored;

        // Per buff type: ticks up, times it came on, and the last tick it was seen (a gap means it went away and came back).
        private static readonly Dictionary<int, (int Ticks, int Activations, long LastTick)> BuffTracking = new();

        // Stamina gained per source this encounter: total amount and how many separate gains made it up.
        private static readonly Dictionary<string, (float Amount, int Events)> StaminaGains = new();

        // Source names for RecordStaminaGained, shared by every call site so the log keys can't drift apart.
        internal const string StaminaFromRegen = "regen";
        internal const string StaminaFromRegenStanding = "regenStanding";
        internal const string StaminaFromDebtRepaid = "debtRepaid";
        internal const string StaminaFromCerulean = "cerulean";
        internal const string StaminaFromDroplet = "droplet";
        internal const string StaminaFromAbysswalkerPoise = "abysswalkerPoise";
        internal const string StaminaFromGwynKindling = "gwynKindling";

        /// <summary>Counts stamina the local player actually gained (pass the real increase, not the nominal amount) toward
        /// the open encounter. No-op with no encounter, on other players' copies, or for amounts of 0 or less.</summary>
        internal static void RecordStaminaGained(Player player, string source, float amount)
        {
            if (_current == null || amount <= 0f || player.whoAmI != Main.myPlayer)
            {
                return;
            }

            StaminaGains.TryGetValue(source, out var gained);
            StaminaGains[source] = (gained.Amount + amount, gained.Events + 1);
        }
        private static readonly HashSet<int> LiveProjectileItems = new();

        private static string _contentFingerprint;

        /// <summary>
        /// Hash of every weapon's and boss's balance numbers, computed once on first use from ContentSamples
        /// (no SetDefaults calls, so it is cheap). See <see cref="BalanceEncounter.contentFingerprint"/>.
        /// </summary>
        internal static string ContentFingerprint
        {
            get
            {
                if (_contentFingerprint != null)
                {
                    return _contentFingerprint;
                }

                var builder = new StringBuilder();

                foreach (KeyValuePair<int, Item> entry in ContentSamples.ItemsByType.OrderBy(pair => pair.Key))
                {
                    Item sample = entry.Value;
                    if (sample.damage > 0 && sample.ammo == 0)
                    {
                        builder.Append($"i{entry.Key}:{sample.damage}:{sample.useTime}:{sample.mana}:{sample.crit};");
                    }

                    // An iconic weapon's damage at +1..+10 lives in the reinforcement table, not SetDefaults, so hash the curve too.
                    if (WeaponReinforcement.TryGetEntry(entry.Key, out WeaponReinforcementEntry reinforcement))
                    {
                        string curve = string.Join(",", reinforcement.DamageByLevel);
                        builder.Append($"r{entry.Key}:{reinforcement.NativeLevel}:{curve};");
                    }
                }

                foreach (KeyValuePair<int, NPC> entry in ContentSamples.NpcsByNetId.OrderBy(pair => pair.Key))
                {
                    NPC sample = entry.Value;
                    if (sample.boss)
                    {
                        builder.Append($"n{entry.Key}:{sample.lifeMax}:{sample.defense}:{sample.damage};");
                    }
                }

                byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
                _contentFingerprint = Convert.ToHexString(hash, 0, 6);
                return _contentFingerprint;
            }
        }

        internal static bool EncounterActive => _current != null;
        internal static string ActiveBossName => _current?.boss;
        internal static int EncountersThisSession { get; private set; }
        internal static string LogPath => Path.Combine(Main.SavePath, "Logs", FileName);
        internal static string LogDirectory => Path.Combine(Main.SavePath, "Logs");

        internal static string SessionId => _sessionId ??=
            DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- capture

        /// <summary>True when telemetry should be recording at all. Kept in one place so every hook
        /// agrees on the gate.</summary>
        internal static bool Active =>
            Enabled && !Main.dedServ && Main.netMode == NetmodeID.SinglePlayer && Main.gameMenu == false;

        internal static bool IsBossAnchor(NPC npc) =>
            npc.boss || NPCID.Sets.ShouldBeCountedAsBoss[npc.type];

        /// <summary>Display name for a projectile type for the logs; type -1 is a melee swing, which has no projectile.</summary>
        internal static string ProjectileName(int projectileType)
        {
            if (projectileType < 0)
            {
                return "melee";
            }

            return ProjectileLoader.GetProjectile(projectileType)?.Name ?? Lang.GetProjectileName(projectileType).Value;
        }

        /// <param name="projectileType">The projectile that dealt the hit, or -1 for a melee swing.</param>
        internal static void RecordHit(NPC npc, Player player, int itemType, int ammoType, int damageDone, bool crit,
            int projectileType = -1, int reinforcementLevel = -1, int reinforcementUpgrades = -1)
        {
            if (!Active || damageDone <= 0 || npc == null || player == null || player.whoAmI != Main.myPlayer)
                return;

            bool isBossPart = IsFightPart(npc);

            if (_current == null)
            {
                // Only a boss opens an encounter. Trash-mob damage outside a boss fight is deliberately
                // not logged — it isn't what the balance pass needs and it would bloat the file.
                if (!isBossPart)
                {
                    return;
                }

                // A dead player's lingering projectiles still land hits. Opening an encounter for each one
                // produced ~90 junk zero-second records per Moon Lord death.
                if (player.dead)
                {
                    return;
                }

                bool wasJustInFight = RecentlyEndedParticipants.TryGetValue(npc.whoAmI, out int endedType)
                    && endedType == npc.type
                    && Main.GameUpdateCount - _lastEndTick < EchoSuppressionTicks;
                if (wasJustInFight)
                {
                    return;
                }

                // The fight is named and anchored after its root boss, whichever part took the first hit: a body segment's
                // head, the boss that spawned this one, or the registry's primary (Cataluminance for the Twins).
                NPC anchor = FindFightRoot(npc);
                Begin(anchor, player);
            }

            if (isBossPart)
            {
                JoinParticipant(npc);
                _emptySinceTick = -1;
            }

            int tick = (int)(Main.GameUpdateCount - (uint)_startTick);

            NpcDamage bucket = GetNpcBucket(npc, isBossPart);
            bucket.damage += damageDone;
            bucket.hits++;

            WeaponUsage weapon = GetWeapon(itemType, reinforcementLevel, reinforcementUpgrades);
            if (weapon != null)
            {
                if (ammoType > 0)
                {
                    AddAmmo(weapon.ammo, ammoType, damageDone);
                }

                if (isBossPart)
                {
                    weapon.damageToBoss += damageDone;

                    if (player.HasBuff(ModContent.BuffType<ManaBurn>()))
                    {
                        weapon.damageWhileManaBurn += damageDone;
                    }

                    weapon.hitsOnBoss++;

                    if (crit)
                    {
                        weapon.critsOnBoss++;
                    }

                    if (weapon.firstHitTick < 0)
                    {
                        weapon.firstHitTick = tick;
                    }

                    weapon.lastHitTick = tick;

                    // Per-attack split: one weapon can field several projectile types with very different hits.
                    ProjectileUsage projectileUsage = null;
                    foreach (ProjectileUsage existing in weapon.projectiles)
                    {
                        if (existing.type == projectileType)
                        {
                            projectileUsage = existing;
                            break;
                        }
                    }

                    if (projectileUsage == null)
                    {
                        projectileUsage = new ProjectileUsage { type = projectileType, name = ProjectileName(projectileType) };
                        weapon.projectiles.Add(projectileUsage);
                    }

                    projectileUsage.hits++;
                    projectileUsage.damage += damageDone;

                    if (crit)
                    {
                        projectileUsage.crits++;
                    }
                }
                else
                {
                    weapon.damageToOthers += damageDone;
                }
            }

            if (isBossPart)
            {
                _current.totalDamageToBoss += damageDone;

                if (player.HasBuff(ModContent.BuffType<ManaBurn>()))
                {
                    _damageDuringManaBurn += damageDone;
                }

                // Class mechanics. The class is the source item's, so a minion hit counts as summon even while a sword is
                // held. The Electrocute strike and the Lethal Tempo bolt carry the held weapon as their source, so they are
                // picked out by projectile type first and kept out of the weapon-class buckets.
                bool hasSourceItem = itemType > 0 && itemType < ItemLoader.ItemCount;
                DamageClass hitClass = null;
                if (hasSourceItem)
                {
                    hitClass = ContentSamples.ItemsByType[itemType].DamageType;
                }

                bool isElectrocuteStrike = projectileType == ModContent.ProjectileType<ElectrocuteProjectile>();
                bool isLethalTempoBolt = projectileType == ModContent.ProjectileType<LethalTempoBolt>();
                bool isWeaponHit = hitClass != null && !isElectrocuteStrike && !isLethalTempoBolt;

                // Conqueror: minion damage by stack count, whips apart. Hybrids are skipped because Conqueror divides its
                // multiplier back out of them.
                if (_current.conqueror != null && isWeaponHit)
                {
                    int conquerorStacks = Math.Clamp(player.GetModPlayer<ConquerorPlayer>().Stacks, 0, ConquerorPlayer.MaxStacks);

                    if (hitClass == DamageClass.SummonMeleeSpeed)
                    {
                        _current.conqueror.whipDamageToBoss += damageDone;
                    }
                    else if (hitClass != DamageClass.MagicSummonHybrid && hitClass.CountsAsClass(DamageClass.Summon))
                    {
                        _current.conqueror.minionDamageToBoss += damageDone;
                        _current.conqueror.damageAtStacks[conquerorStacks] += damageDone;
                    }
                }

                // Lethal Tempo: melee damage by stack count (the same two classes the mechanic checks), bolts apart.
                if (_current.lethalTempo != null)
                {
                    bool isMeleeHit = isWeaponHit && (hitClass == DamageClass.Melee || hitClass == DamageClass.MeleeNoSpeed);

                    if (isLethalTempoBolt)
                    {
                        _current.lethalTempo.boltDamageToBoss += damageDone;
                        _current.lethalTempo.boltHitsOnBoss++;
                    }
                    else if (isMeleeHit)
                    {
                        int tempoStacks = Math.Clamp(player.GetModPlayer<LethalTempoPlayer>().Stacks, 0, LethalTempoPlayer.MaxStacks);
                        _current.lethalTempo.meleeDamageToBoss += damageDone;
                        _current.lethalTempo.damageAtStacks[tempoStacks] += damageDone;
                    }
                }

                // Electrocute: the strike apart from ordinary ranged damage.
                if (_current.electrocute != null)
                {
                    if (isElectrocuteStrike)
                    {
                        _current.electrocute.procDamageToBoss += damageDone;
                    }
                    else if (isWeaponHit && hitClass.CountsAsClass(DamageClass.Ranged))
                    {
                        _current.electrocute.rangedDamageToBoss += damageDone;
                    }
                }

                _damageThisSecond += damageDone;
            }
            else
            {
                _current.totalDamageToOthers += damageDone;
            }
        }

        /// <summary>
        /// True when hits on this NPC are hits on the boss: anything boss-flagged, a body segment linked through realLife to a
        /// part already in the fight (the Destroyer's body), or a member type of the fight's registry group (the Eater of Worlds'
        /// body and tail, which are neither boss-flagged nor linked). Before a fight opens, the NPC's own registry group is used.
        /// </summary>
        private static bool IsFightPart(NPC npc)
        {
            if (IsBossAnchor(npc))
            {
                return true;
            }

            bool linkedSegment = npc.realLife >= 0 && Participants.ContainsKey(npc.realLife);
            if (linkedSegment)
            {
                return true;
            }

            BossEncounterPresentation entry = _fightEntry;
            if (_current == null)
            {
                EncounterPresentationRegistry.TryGetByMember(npc.type, out entry);
            }

            // A one-type entry is just a boss registering itself; only real groups add members.
            bool isGroupMember = entry != null && entry.CompletionNpcTypes.Count > 1 && entry.CompletionNpcTypes.Contains(npc.type);
            return isGroupMember;
        }

        /// <summary>
        /// The NPC a fight containing this one is named after. Steps: a linked body segment goes to its head (realLife); then up the
        /// spawn chain while the spawner is a living boss (Damned Soul -> Dark Shogun Mask); then to the registry group's primary if
        /// one is alive (Retinazer -> Cataluminance, Wyvern Mage Disciple -> Wyvern Mage, any Eater of Worlds segment -> its first head).
        /// </summary>
        private static NPC FindFightRoot(NPC npc)
        {
            NPC root = npc;

            bool isLinkedSegment = root.realLife >= 0 && root.realLife != root.whoAmI;
            if (isLinkedSegment && Main.npc[root.realLife].active)
            {
                root = Main.npc[root.realLife];
            }

            // Capped so a corrupt parent cycle can never hang the game.
            for (int step = 0; step < 8; step++)
            {
                bool hasParent = SpawnParents.TryGetValue(root.whoAmI, out var link) && link.ChildType == root.type;
                if (!hasParent)
                {
                    break;
                }

                NPC parent = Main.npc[link.ParentSlot];
                bool parentIsLivingBoss = parent.active && parent.type == link.ParentType && IsBossAnchor(parent);
                if (!parentIsLivingBoss)
                {
                    break;
                }

                root = parent;
            }

            bool inGroup = EncounterPresentationRegistry.TryGetByMember(root.type, out BossEncounterPresentation entry);
            if (inGroup && entry.PrimaryNpcType != root.type)
            {
                foreach (NPC candidate in Main.ActiveNPCs)
                {
                    if (candidate.type == entry.PrimaryNpcType)
                    {
                        root = candidate;
                        break;
                    }
                }
            }

            return root;
        }

        /// <summary>Adds an NPC to the current fight's participants once. A linked body segment mirrors its head's life, so only
        /// heads and independent parts add to bossMaxLifeTotal and bossesInFight. A head links to itself.</summary>
        private static void JoinParticipant(NPC npc)
        {
            bool alreadyJoined = Participants.TryGetValue(npc.whoAmI, out int joinedType) && joinedType == npc.type;
            if (alreadyJoined)
            {
                return;
            }

            Participants[npc.whoAmI] = npc.type;
            _current.participantCount++;

            bool ownsItsLife = npc.realLife < 0 || npc.realLife == npc.whoAmI;
            if (!ownsItsLife)
            {
                return;
            }

            _current.bossMaxLifeTotal += npc.lifeMax;
            ParticipantLifeMax[npc.whoAmI] = npc.lifeMax;

            string partName = npc.ModNPC?.Name ?? npc.TypeName;
            if (!_current.bossesInFight.Contains(partName))
            {
                _current.bossesInFight.Add(partName);
            }
        }

        /// <summary>
        /// GlobalNPC.OnSpawn: remembers which NPC spawned this one (for <see cref="FindFightRoot"/>), and queues a boss part spawned by
        /// a fight participant to join the fight next tick - so a handoff to a new form (Serris X) does not end the encounter
        /// when the player hasn't hit the new form within the grace window.
        /// </summary>
        internal static void NotifySpawned(NPC npc, IEntitySource source)
        {
            if (!Active)
            {
                return;
            }

            NPC parent = null;
            if (source is EntitySource_Parent parentSource && parentSource.Entity is NPC parentNpc)
            {
                parent = parentNpc;
            }

            if (parent == null)
            {
                SpawnParents.Remove(npc.whoAmI);
                return;
            }

            SpawnParents[npc.whoAmI] = (parent.whoAmI, parent.type, npc.type);

            if (_current == null)
            {
                return;
            }

            bool parentInFight = Participants.TryGetValue(parent.whoAmI, out int parentType) && parentType == parent.type;
            if (parentInFight)
            {
                PendingSpawnJoins.Add((npc.whoAmI, npc.type));
            }
        }

        /// <summary>Logs one hit the player took: applied vs raw damage, and who dealt it. Keeps every hit up to a cap
        /// (a handful per fight in practice) so the largest can be reported at the end.</summary>
        internal static void RecordDamageTaken(Player.HurtInfo info)
        {
            if (_current == null || info.Damage <= 0)
            {
                return;
            }

            string sourceName = "other";
            NPC sourceNpc = null;

            if (info.DamageSource.SourceNPCIndex >= 0 && info.DamageSource.SourceNPCIndex < Main.maxNPCs)
            {
                sourceNpc = Main.npc[info.DamageSource.SourceNPCIndex];
            }

            if (sourceNpc != null && sourceNpc.active)
            {
                sourceName = "npc:" + (sourceNpc.ModNPC?.Name ?? sourceNpc.TypeName);
            }
            else if (info.DamageSource.SourceProjectileType > 0)
            {
                sourceName = "proj:" + ProjectileName(info.DamageSource.SourceProjectileType);
            }

            _current.damageTaken += info.Damage;
            _current.damageTakenRaw += info.SourceDamage;
            _current.hitsTaken++;
            _current.largestHitTaken = Math.Max(_current.largestHitTaken, info.Damage);

            if (_current.arcaneSorcery != null && Main.LocalPlayer.HasBuff(ModContent.BuffType<ManaBurn>()))
            {
                _current.arcaneSorcery.damageTakenDuringManaBurn += info.Damage;
                _current.arcaneSorcery.hitsTakenDuringManaBurn++;
            }

            if (!DamageSources.TryGetValue(sourceName, out DamageSourceUsage usage))
            {
                usage = new DamageSourceUsage { source = sourceName };
                DamageSources[sourceName] = usage;
            }

            usage.hits++;
            usage.damage += info.Damage;
            usage.rawDamage += info.SourceDamage;
            usage.largestHit = Math.Max(usage.largestHit, info.Damage);

            if (HitsTaken.Count < MaxHitsTakenKept)
            {
                HitsTaken.Add(new HitTaken
                {
                    tick = (int)(Main.GameUpdateCount - (uint)_startTick),
                    damage = info.Damage,
                    rawDamage = info.SourceDamage,
                    source = sourceName,
                });
            }
        }

        /// <summary>Logs one use of a healing source (Estus, a potion). Silent outside a boss fight.</summary>
        internal static void RecordHealing(string source, int healed)
        {
            if (_current == null || healed <= 0)
            {
                return;
            }

            if (!HealingSources.TryGetValue(source, out HealingUsage usage))
            {
                usage = new HealingUsage { source = source };
                HealingSources[source] = usage;
            }

            usage.uses++;
            usage.healed += healed;
        }

        /// <summary>Credits mana a weapon actually consumed. Read from the OnConsumeMana hook rather than by
        /// sampling statMana, which regeneration masks entirely once the pool is large.</summary>
        internal static void RecordManaSpent(int itemType, int manaConsumed)
        {
            if (_current == null || manaConsumed <= 0)
            {
                return;
            }

            WeaponUsage weapon = GetWeapon(itemType);
            if (weapon != null)
            {
                weapon.manaSpent += manaConsumed;
            }

            if (_current.arcaneSorcery != null)
            {
                _current.arcaneSorcery.manaSpent += manaConsumed;

                if (Main.LocalPlayer.HasBuff(ModContent.BuffType<ManaBurn>()))
                {
                    _current.arcaneSorcery.manaSpentDuringManaBurn += manaConsumed;
                }
            }
        }

        /// <summary>An Electrocute strike fired. distanceScale is 0.2-1 (1 = within 250 px). Called by ElectrocutePlayer
        /// on the owner's client.</summary>
        internal static void RecordElectrocuteProc(Player player, NPC target, float distanceScale)
        {
            if (_current?.electrocute == null || player.whoAmI != Main.myPlayer)
            {
                return;
            }

            if (IsFightPart(target))
            {
                _current.electrocute.procsOnBoss++;
            }
            else
            {
                _current.electrocute.procsOnOthers++;
            }

            _current.electrocute.procDistanceScaleSum += distanceScale;
        }

        /// <summary>One tick of a stacking class mechanic: time at the current stack count, the peak, and climbs to full.
        /// lastStacks is the previous tick's count, -1 at the start of the fight.</summary>
        private static void TrackStacks(StackMechanicUsage usage, int stacks, ref int lastStacks)
        {
            int maxStacks = usage.ticksAtStacks.Length - 1;
            int clampedStacks = Math.Clamp(stacks, 0, maxStacks);
            usage.ticksAtStacks[clampedStacks]++;
            usage.peakStacks = Math.Max(usage.peakStacks, clampedStacks);

            bool justReachedMax = clampedStacks == maxStacks && lastStacks < maxStacks;
            if (justReachedMax)
            {
                usage.timesReachedMax++;
            }

            lastStacks = clampedStacks;
        }

        /// <summary>End of fight for a stacking class mechanic: averages over the ticks actually counted, and the stack line
        /// trimmed like the other timelines.</summary>
        private static void FinishStacks(StackMechanicUsage usage, int maxSamples)
        {
            int maxStacks = usage.ticksAtStacks.Length - 1;
            int countedTicks = 0;
            long stackTicks = 0;

            for (int stacks = 0; stacks <= maxStacks; stacks++)
            {
                countedTicks += usage.ticksAtStacks[stacks];
                stackTicks += (long)stacks * usage.ticksAtStacks[stacks];
            }

            if (countedTicks > 0)
            {
                usage.meanStacks = stackTicks / (float)countedTicks;
                usage.zeroStacksFraction = usage.ticksAtStacks[0] / (float)countedTicks;
                usage.maxStacksFraction = usage.ticksAtStacks[maxStacks] / (float)countedTicks;
            }

            if (usage.stacksTimeline.Count > maxSamples)
            {
                usage.stacksTimeline.RemoveRange(maxSamples, usage.stacksTimeline.Count - maxSamples);
            }
        }

        /// <summary>A puppet boss entered an attack state. Counts entries and time-in-state per attack name, so a
        /// 30-second kill can be told apart from a 2-minute one by how many of the boss's attacks were seen.</summary>
        internal static void NotifyBossAttack(NPC npc, string attackName)
        {
            if (_current == null)
            {
                return;
            }

            bool isParticipant = Participants.TryGetValue(npc.whoAmI, out int participantType) && participantType == npc.type;
            if (!isParticipant)
            {
                return;
            }

            int tick = (int)(Main.GameUpdateCount - (uint)_startTick);

            if (OpenAttackByNpc.TryGetValue(npc.whoAmI, out (string Attack, int StartTick) previous))
            {
                AttackStats[previous.Attack].ticks += tick - previous.StartTick;
            }

            if (!AttackStats.TryGetValue(attackName, out AttackUsage usage))
            {
                usage = new AttackUsage { attack = attackName };
                AttackStats[attackName] = usage;
            }

            usage.entries++;
            OpenAttackByNpc[npc.whoAmI] = (attackName, tick);
        }

        /// <summary>
        /// A boss bag spawned from loot: a real kill, including bosses that hand off to a final form and never fire OnKill.
        /// A bag from an NPC outside the fight is ignored (a Queen Bee killed during Dark Cloud ended Dark Cloud as an 11s
        /// "kill"). A participant's bag ends the fight now only when no other participant is alive; otherwise it is noted and
        /// the fight ends as a kill once the rest are gone (several Queen Bees at once).
        /// </summary>
        internal static void NotifyBossBag(IEntitySource source)
        {
            if (_current == null)
            {
                return;
            }

            NPC dropper = null;
            if (source is EntitySource_Loot lootSource && lootSource.Entity is NPC lootNpc)
            {
                dropper = lootNpc;
            }

            // No NPC behind the bag: the old rule, which is all there is to go on.
            if (dropper == null)
            {
                _bagDropped = true;
                End("kill");
                return;
            }

            bool dropperInFight = Participants.TryGetValue(dropper.whoAmI, out int dropperType) && dropperType == dropper.type;
            if (!dropperInFight)
            {
                return;
            }

            _bagDropped = true;

            // The dropper's own linked segments die with it, so they don't count as someone still fighting.
            bool otherPartAlive = false;
            foreach (KeyValuePair<int, int> pair in Participants)
            {
                NPC participant = Main.npc[pair.Key];
                bool alive = participant.active && participant.type == pair.Value && participant.life > 0;
                bool isDropperOrItsSegment = pair.Key == dropper.whoAmI || participant.realLife == dropper.whoAmI;

                if (alive && !isDropperOrItsSegment)
                {
                    otherPartAlive = true;
                    break;
                }
            }

            if (!otherPartAlive)
            {
                End("kill");
            }
        }

        /// <summary>Logs the iframe duration one hit actually granted (already includes iframe-extending
        /// effects like Cross Necklace's longInvince) - see BalanceLogPlayer.PostUpdate for why this is
        /// captured a tick after OnHurt rather than during it. Feeds the question of whether longer
        /// iframes correlate with a higher Regain healed/damageTaken ratio.</summary>
        internal static void RecordHurtImmuneTime(int ticks)
        {
            if (_current != null && ticks > 0)
                _current.hurtImmuneTimes.Add(ticks);
        }

        /// <summary>Logs one successful Regain credit against the current boss encounter, if one is
        /// open. Deliberately silent outside a boss fight - see the comment in RecordHit on why
        /// trash-mob activity is not logged at all.</summary>
        internal static void RecordRegainCredit(int itemType, int healed, float distanceTiles)
        {
            if (!Active || _current == null || healed <= 0)
                return;

            WeaponUsage weapon = GetWeapon(itemType);
            if (weapon == null)
                return;

            weapon.regainHealed += healed;
            weapon.regainCredits++;
            weapon.regainDistanceSumTiles += distanceTiles;
            _current.totalRegainHealed += healed;
        }

        /// <summary>Logs one credit the swing-window gate refused. A weapon racking these up fast
        /// relative to regainCredits is trying to credit multiple times off a single activation -
        /// exactly the shape a multishot/piercing/beam exploit takes.</summary>
        internal static void RecordRegainGateRefusal(int itemType)
        {
            if (!Active || _current == null)
                return;

            WeaponUsage weapon = GetWeapon(itemType);
            if (weapon != null)
                weapon.regainGateRefusals++;
        }

        /// <summary>A participant died. This does not end the encounter - another part may be alive, or the boss may
        /// hand off to a final form - it only records that the fight produced a kill, so that once every part is
        /// gone the outcome reads kill and not despawn.</summary>
        internal static void NotifyKilled(NPC npc)
        {
            if (_current == null)
            {
                return;
            }

            bool isParticipant = Participants.TryGetValue(npc.whoAmI, out int participantType) && participantType == npc.type;
            if (isParticipant)
            {
                _participantDied = true;
            }
        }

        /// <summary>Per-tick bookkeeping: weapon uptime, 1 Hz life sampling, and end-condition checks.</summary>
        internal static void Update()
        {
            if (_current == null)
                return;

            if (!Active)
            {
                End("abandoned");
                return;
            }

            Player player = Main.LocalPlayer;

            // Held-item uptime, so per-weapon DPS can be computed over the window the weapon was
            // actually in hand rather than over the whole fight.
            Item held = player.HeldItem;
            if (held != null && !held.IsAir && held.damage > 0)
            {
                WeaponUsage weapon = GetWeapon(held.type);
                if (weapon != null)
                    weapon.heldTicks++;
            }

            // Projectile uptime. Summons and sentries do all their damage while a completely
            // different item is held, so heldTicks alone would report them as infinite DPS over a
            // near-zero window. This is the window that actually applies to them.
            AccumulateProjectileUptime(player);

            // Mana Burn uptime, counted per tick, and the moments it switches on.
            bool manaBurnActive = player.HasBuff(ModContent.BuffType<ManaBurn>());
            if (manaBurnActive)
            {
                _manaBurnTicks++;

                if (!_lastManaBurnActive)
                {
                    _manaBurnActivations++;
                }
            }

            _lastManaBurnActive = manaBurnActive;

            // Bearer of the Curse class mechanics, counted per tick whatever is held.
            bool holdingWeapon = held != null && !held.IsAir;

            if (_current.conqueror != null)
            {
                TrackStacks(_current.conqueror, player.GetModPlayer<ConquerorPlayer>().Stacks, ref _lastConquerorStacks);
            }

            if (_current.lethalTempo != null)
            {
                int tempoStacks = player.GetModPlayer<LethalTempoPlayer>().Stacks;
                TrackStacks(_current.lethalTempo, tempoStacks, ref _lastLethalTempoStacks);

                // The attack speed multiplier only applies while a melee weapon is held, so its average is taken over those ticks.
                bool holdingMelee = holdingWeapon && (held.DamageType == DamageClass.Melee || held.DamageType == DamageClass.MeleeNoSpeed);
                if (holdingMelee)
                {
                    _current.lethalTempo.ticksHoldingMelee++;
                    _current.lethalTempo.heldStackTickSum += tempoStacks;
                }
            }

            if (_current.electrocute != null)
            {
                // The ready buff is only on while a ranged weapon is held and the cooldown is off, so it reads as "a proc was
                // available". The multiplier mirrors ElectrocutePlayer: 0.8 base plus the post-proc restore (in percent).
                bool onCooldown = player.HasBuff(ModContent.BuffType<ElectrocuteCooldown>());
                if (onCooldown)
                {
                    _current.electrocute.ticksOnCooldown++;
                }
                else if (player.HasBuff(ModContent.BuffType<ElectrocuteReadyBuff>()))
                {
                    _current.electrocute.ticksReadyHoldingRanged++;
                }

                float restoredPercent = player.GetModPlayer<ElectrocutePlayer>().RangedDmgRestored;
                float rangedMult = 1f - ElectrocutePlayer.BadRangedDmg / 100f + restoredPercent / 100f;
                _current.electrocute.rangedMultTickSum += rangedMult;
            }

            if (_current.arcaneSorcery != null && holdingWeapon)
            {
                bool holdingMagic = held.DamageType == DamageClass.Magic || held.DamageType == DamageClass.MagicSummonHybrid;
                if (holdingMagic)
                {
                    _current.arcaneSorcery.ticksHoldingMagic++;
                }

                // GetManaCost includes Arcane Sorcery's x2.5 (and Mana Burn's x3), unlike the item's listed mana.
                if (held.mana > 0)
                {
                    if (player.statMana < player.GetManaCost(held))
                    {
                        _current.arcaneSorcery.ticksOutOfMana++;
                    }

                    if (player.HasBuff(BuffID.ManaSickness))
                    {
                        _current.arcaneSorcery.ticksManaSickLocked++;
                    }
                }
            }

            // Every buff's uptime and activations. A buff missing on the previous tick has come on (again).
            long tickNow = Main.GameUpdateCount;
            for (int i = 0; i < player.buffType.Length; i++)
            {
                int buffType = player.buffType[i];
                if (buffType <= 0 || player.buffTime[i] <= 0)
                {
                    continue;
                }

                BuffTracking.TryGetValue(buffType, out var tracked);
                bool cameOn = tracked.Ticks == 0 || tracked.LastTick != tickNow - 1;
                int activations = tracked.Activations;

                if (cameOn)
                {
                    activations++;
                }

                BuffTracking[buffType] = (tracked.Ticks + 1, activations, tickNow);
            }

            if (player.dead && !_lastPlayerDead)
                _current.playerDeaths++;
            _lastPlayerDead = player.dead;

            // Mana-starved ticks: the held weapon costs more than the player has left, so the mana economy is gating it.
            if (held != null && !held.IsAir && held.mana > 0 && player.statMana < held.mana)
            {
                WeaponUsage manaGatedWeapon = GetWeapon(held.type);
                if (manaGatedWeapon != null)
                {
                    manaGatedWeapon.manaStarvedTicks++;
                }
            }

            // Boss parts a participant spawned last tick (a new form, a summoned partner). realLife is set by now.
            foreach ((int slot, int type) in PendingSpawnJoins)
            {
                NPC spawned = Main.npc[slot];
                bool stillThere = spawned.active && spawned.type == type;

                if (stillThere && IsFightPart(spawned))
                {
                    JoinParticipant(spawned);
                    _emptySinceTick = -1;
                }
            }

            PendingSpawnJoins.Clear();

            // Every living participant's life, summed. A linked segment mirrors its head's life, so it is skipped.
            int aliveCount = 0;
            long lifeSum = 0;
            long maxLifeSum = 0;

            foreach (KeyValuePair<int, int> pair in Participants)
            {
                NPC participant = Main.npc[pair.Key];
                bool alive = participant != null && participant.active && participant.type == pair.Value;
                if (!alive)
                {
                    continue;
                }

                aliveCount++;

                if (participant.realLife < 0 || participant.realLife == participant.whoAmI)
                {
                    lifeSum += Math.Max(0, participant.life);
                    maxLifeSum += participant.lifeMax;

                    // A boss that raises its own lifeMax starts a fresh life bar: add it to the fight total and
                    // hold the lowest-life tracking until the heal-up finishes.
                    ParticipantLifeMax.TryGetValue(participant.whoAmI, out int knownLifeMax);
                    if (knownLifeMax > 0 && participant.lifeMax > knownLifeMax)
                    {
                        ParticipantLifeMax[participant.whoAmI] = participant.lifeMax;
                        _current.bossMaxLifeTotal += participant.lifeMax;
                        _current.lifeBars.Add(participant.lifeMax);
                        _awaitingFullHeal = true;
                    }
                }
            }

            _lastBossLifeSum = lifeSum;

            if (_awaitingFullHeal)
            {
                _lowestBossLifeSum = long.MaxValue;

                if (lifeSum >= maxLifeSum)
                {
                    _awaitingFullHeal = false;
                    _lowestBossLifeSum = lifeSum;
                }
            }
            else
            {
                _lowestBossLifeSum = Math.Min(_lowestBossLifeSum, lifeSum);
            }

            if (Main.GameUpdateCount >= (uint)_nextSampleTick)
            {
                _nextSampleTick = Main.GameUpdateCount + SampleIntervalTicks;
                _current.bossLifeTimeline.Add((int)Math.Min(lifeSum, int.MaxValue));
                _current.playerLifeTimeline.Add(Math.Max(0, player.statLife));
                _current.manaTimeline.Add(Math.Max(0, player.statMana));
                _current.staminaTimeline.Add((int)Math.Max(0f, player.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceCurrent));
                _current.damageTimeline.Add(_damageThisSecond);
                _damageThisSecond = 0;

                if (_current.conqueror != null)
                {
                    _current.conqueror.stacksTimeline.Add(player.GetModPlayer<ConquerorPlayer>().Stacks);
                }

                if (_current.lethalTempo != null)
                {
                    _current.lethalTempo.stacksTimeline.Add(player.GetModPlayer<LethalTempoPlayer>().Stacks);
                }
            }

            if (player.dead)
            {
                End("player_death");
                return;
            }

            // No participant alive: wait out the grace window before calling it. A handoff to another boss
            // form re-fills Participants through RecordHit and clears the timer.
            if (aliveCount == 0)
            {
                if (_emptySinceTick < 0)
                {
                    _emptySinceTick = Main.GameUpdateCount;
                }

                if (Main.GameUpdateCount - _emptySinceTick >= ParticipantGraceTicks)
                {
                    string finishedOutcome = "despawn";
                    if (_participantDied || _bagDropped)
                    {
                        finishedOutcome = "kill";
                    }

                    End(finishedOutcome, _emptySinceTick);
                    return;
                }
            }

            if (Main.GameUpdateCount - (uint)_startTick > MaxEncounterTicks)
            {
                End("abandoned");
            }
        }

        internal static void AbortForWorldChange() => End("abandoned");

        // ---------------------------------------------------------------- session heartbeat

        // One heartbeat line per 5 minutes of unpaused play (ticks). A crash or Alt-F4 loses at most this much play time.
        private const int HeartbeatIntervalTicks = 60 * 60 * 5;

        // No input for a minute counts as idle: AFK at a bonfire, or the game left running in the background.
        private const int IdleAfterTicks = 60 * 60;

        private static int _heartbeatPlayTicks;
        private static int _heartbeatActiveTicks;
        private static int _ticksSinceInput;
        private static int _lastMouseX;
        private static int _lastMouseY;

        /// <summary>Counts play and active ticks for the heartbeat. Runs from PostUpdateEverything, which the game skips while
        /// paused, so a tick counted here is a tick of unpaused play in a world.</summary>
        internal static void UpdateHeartbeat()
        {
            if (!Active)
            {
                return;
            }

            Player player = Main.LocalPlayer;

            bool mouseMoved = Main.mouseX != _lastMouseX || Main.mouseY != _lastMouseY;
            _lastMouseX = Main.mouseX;
            _lastMouseY = Main.mouseY;

            bool pressedMovement = player.controlLeft || player.controlRight || player.controlUp || player.controlDown || player.controlJump;
            bool pressedAction = player.controlUseItem || player.controlUseTile || player.controlThrow || player.controlHook || player.controlInv || player.controlMount;

            if (mouseMoved || pressedMovement || pressedAction)
            {
                _ticksSinceInput = 0;
            }
            else
            {
                _ticksSinceInput++;
            }

            _heartbeatPlayTicks++;

            if (_ticksSinceInput < IdleAfterTicks)
            {
                _heartbeatActiveTicks++;
            }

            if (_heartbeatPlayTicks >= HeartbeatIntervalTicks)
            {
                WriteHeartbeat("interval");
            }
        }

        /// <summary>Writes the play time counted since the last heartbeat and resets the counters. Also called on world exit,
        /// where <see cref="Active"/> may already read false (the menu is up), so it checks the narrower conditions itself.</summary>
        internal static void WriteHeartbeat(string reason)
        {
            bool canWrite = Enabled && !Main.dedServ && Main.netMode == NetmodeID.SinglePlayer && Main.LocalPlayer != null;
            if (!canWrite || _heartbeatPlayTicks <= 0)
            {
                return;
            }

            try
            {
                Player player = Main.LocalPlayer;

                var soulsSnapshot = new GearSnapshot();
                CaptureSoulsMode(player, soulsSnapshot);

                int downedBossCount = 0;
                if (tsorcRevampWorld.NewSlain != null)
                {
                    downedBossCount = tsorcRevampWorld.NewSlain.Count;
                }

                var heartbeat = new SessionHeartbeat
                {
                    session = SessionId,
                    characterTag = CharacterTag,
                    modVersion = ModVersion(),
                    at = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
                    reason = reason,
                    playSeconds = _heartbeatPlayTicks / 60,
                    activeSeconds = _heartbeatActiveTicks / 60,
                    soulsMode = soulsSnapshot.soulsMode,
                    gameMode = Main.GameMode,
                    hardmode = Main.hardMode,
                    superHardMode = tsorcRevampWorld.SuperHardMode,
                    downedBossCount = downedBossCount,
                    encountersThisSession = EncountersThisSession,
                    inBossFight = _current != null,
                };

                string path = PrepareCharacterFile(heartbeat.characterTag, heartbeat.modVersion, heartbeat.gameMode, heartbeat.soulsMode);
                AppendLine(path, heartbeat);
            }
            catch
            {
                // Telemetry must never take the game down with it.
            }
            finally
            {
                _heartbeatPlayTicks = 0;
                _heartbeatActiveTicks = 0;
            }
        }

        // ---------------------------------------------------------------- lifecycle

        private static void Begin(NPC boss, Player player)
        {
            _startTick = Main.GameUpdateCount;
            _nextSampleTick = Main.GameUpdateCount;
            _lastPlayerDead = player.dead;
            _lastManaBurnActive = player.HasBuff(ModContent.BuffType<ManaBurn>());
            _manaBurnTicks = 0;
            _manaBurnActivations = 0;
            _damageDuringManaBurn = 0;
            _ceruleanDrinks = 0;
            _ceruleanManaRestored = 0;
            _emptySinceTick = -1;
            _participantDied = false;
            _bagDropped = false;
            _damageThisSecond = 0;
            _lastBossLifeSum = boss.life;
            _lowestBossLifeSum = boss.life;
            _awaitingFullHeal = false;

            Weapons.Clear();
            NpcDamageByType.Clear();
            Participants.Clear();
            ParticipantLifeMax.Clear();
            HitsTaken.Clear();
            DamageSources.Clear();
            HealingSources.Clear();
            AttackStats.Clear();
            OpenAttackByNpc.Clear();
            BuffTracking.Clear();
            StaminaGains.Clear();

            // The ContentSamples copy is the NPC as defined, before difficulty, SHM and world scaling, so the live
            // lifeMax over it is the total multiplier applied to this boss whatever applied it.
            int baseLifeMax = boss.lifeMax;
            int baseContactDamage = boss.damage;
            if (ContentSamples.NpcsByNetId.TryGetValue(boss.netID, out NPC sample))
            {
                baseLifeMax = sample.lifeMax;
                baseContactDamage = sample.damage;
            }

            float lifeMaxMultVsBase = 1f;
            if (baseLifeMax > 0)
            {
                lifeMaxMultVsBase = boss.lifeMax / (float)baseLifeMax;
            }

            var downedBossTypes = new List<int>();
            if (tsorcRevampWorld.NewSlain != null)
            {
                foreach (NPCDefinition slain in tsorcRevampWorld.NewSlain.Keys)
                {
                    downedBossTypes.Add(slain.Type);
                }
            }

            // Master is judged against its own band; see MasterTargetTtkMinSeconds.
            int targetTtkMin = TargetTtkMinSeconds;
            int targetTtkMax = TargetTtkMaxSeconds;

            if (Main.masterMode)
            {
                targetTtkMin = MasterTargetTtkMinSeconds;
                targetTtkMax = MasterTargetTtkMaxSeconds;
            }

            // Attraidies' final form, current or legacy (/oldattraidies), uses the main-boss band instead.
            bool isAttraidiesFinalForm = boss.type == ModContent.NPCType<NPCs.Bosses.Attraidies.Attraidies>() || boss.type == ModContent.NPCType<NPCs.Bosses.Okiku.FinalForm.OldAttraidies>();

            if (isAttraidiesFinalForm)
            {
                targetTtkMin = AttraidiesTargetTtkMinSeconds;
                targetTtkMax = AttraidiesTargetTtkMaxSeconds;

                if (Main.masterMode)
                {
                    targetTtkMin = AttraidiesMasterTargetTtkMinSeconds;
                    targetTtkMax = AttraidiesMasterTargetTtkMaxSeconds;
                }
            }

            _current = new BalanceEncounter
            {
                session = SessionId,
                characterTag = CharacterTag,
                modVersion = ModVersion(),
                contentFingerprint = ContentFingerprint,
                startedAt = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
                gameMode = Main.GameMode,
                playerCount = 1,
                superHardMode = tsorcRevampWorld.SuperHardMode,
                remixMap = tsorcRevampWorld.RemixMap,
                customMap = tsorcRevampWorld.CustomMap,
                shmDowned = SafeShmDowned(),
                shmScale = tsorcRevampWorld.SHMScale,
                subtleShmScale = tsorcRevampWorld.SubtleSHMScale,
                hmBossesDowned = ProgressionScaling.HardmodeBossesDowned,
                enemyProgressLifeScale = ProgressionScaling.CurrentLifeScale,
                damageTakenScale = ProgressionScaling.DamageTakenScale(bossAttack: true),
                gameModeLifeMult = Main.GameModeInfo.EnemyMaxLifeMultiplier,
                newEnemyBalance = true,
                enemyDamageMult = Main.GameModeInfo.EnemyDamageMultiplier,
                downedBossCount = downedBossTypes.Count,
                downedBossTypes = downedBossTypes,
                bossType = boss.type,
                boss = boss.ModNPC?.Name ?? boss.TypeName,
                bossMod = boss.ModNPC?.Mod?.Name ?? "Terraria",
                bossMaxLife = boss.lifeMax,
                lifeBars = new List<int> { boss.lifeMax },
                bossDefense = boss.defense,
                baseLifeMax = baseLifeMax,
                lifeMaxMultVsBase = lifeMaxMultVsBase,
                bossContactDamage = boss.damage,
                baseContactDamage = baseContactDamage,
                targetTtkMinSeconds = targetTtkMin,
                targetTtkMaxSeconds = targetTtkMax,
                gear = CaptureGear(player),
            };

            // The class mechanics only exist for a Bearer of the Curse; everyone else's encounter leaves the blocks out.
            // lastStacks of -1 makes full stacks at the start count as reaching full.
            bool bearerOfTheCurse = player.GetModPlayer<tsorcRevampPlayer>().BearerOfTheCurse;
            _lastConquerorStacks = -1;
            _lastLethalTempoStacks = -1;

            if (bearerOfTheCurse && global::tsorcRevamp.Systems.Conqueror.Conqueror.Enabled)
            {
                _current.conqueror = new ConquerorUsage
                {
                    stacksAtStart = player.GetModPlayer<ConquerorPlayer>().Stacks,
                };
            }

            if (bearerOfTheCurse && global::tsorcRevamp.Systems.LethalTempo.LethalTempo.Enabled)
            {
                _current.lethalTempo = new LethalTempoUsage
                {
                    stacksAtStart = player.GetModPlayer<LethalTempoPlayer>().Stacks,
                };
            }

            if (bearerOfTheCurse && ElectrocuteReadyBuff.Enabled)
            {
                _current.electrocute = new ElectrocuteUsage();
            }

            if (bearerOfTheCurse && ArcaneSorcery.Enabled)
            {
                _current.arcaneSorcery = new ArcaneSorceryUsage();
            }

            EncounterPresentationRegistry.TryGetByMember(boss.type, out _fightEntry);
            PendingSpawnJoins.Clear();

            // Everything already alive that belongs to this fight joins now, so a partner that has not been hit yet (the other
            // Twin, the Wyvern Mage's dragon, every Eater of Worlds segment) is in the life totals from the first second.
            foreach (NPC other in Main.ActiveNPCs)
            {
                if (!IsFightPart(other))
                {
                    continue;
                }

                NPC otherRoot = FindFightRoot(other);
                if (otherRoot.whoAmI == boss.whoAmI)
                {
                    JoinParticipant(other);
                }
            }

            _startGearFingerprint = GearFingerprint(player);

            CeruleanFlaskPlayer ceruleanPlayer = player.GetModPlayer<CeruleanFlaskPlayer>();
            _current.ceruleanChargesAtStart = ceruleanPlayer.CeruleanChargesCurrent;
            _current.ceruleanChargesMax = ceruleanPlayer.CeruleanChargesMax;
        }

        /// <param name="endTick">Tick the fight really ended, for endings detected late (the grace window). -1 means now.</param>
        private static void End(string outcome, long endTick = -1)
        {
            if (_current == null)
            {
                return;
            }

            BalanceEncounter encounter = _current;
            _current = null;   // cleared first so a throw below can never wedge the tracker on

            RecentlyEndedParticipants.Clear();
            foreach (KeyValuePair<int, int> pair in Participants)
            {
                RecentlyEndedParticipants[pair.Key] = pair.Value;
            }

            _lastEndTick = Main.GameUpdateCount;

            try
            {
                // A world change or a runaway guard that lands after the boss already died is still a kill.
                string finalOutcome = outcome;
                if (outcome == "abandoned" && (_participantDied || _bagDropped))
                {
                    finalOutcome = "kill";
                }

                if (endTick < 0)
                {
                    endTick = Main.GameUpdateCount;
                }

                int ticks = (int)(endTick - _startTick);
                encounter.outcome = finalOutcome;
                encounter.durationTicks = ticks;
                encounter.durationSeconds = ticks / 60f;
                encounter.bagDropped = _bagDropped;

                // Mana Burn, Cerulean and mana as they stood when the fight ended.
                encounter.manaBurnTicks = _manaBurnTicks;
                encounter.manaBurnActivations = _manaBurnActivations;
                encounter.damageDuringManaBurn = _damageDuringManaBurn;
                encounter.ceruleanChargesUsed = _ceruleanDrinks;
                encounter.ceruleanManaRestored = _ceruleanManaRestored;
                encounter.maxManaAtEnd = Main.LocalPlayer.statManaMax2;

                // Soul slot only (not inventory or Soul Coins). An empty slot holds an air item, whose stack isn't reliably 0.
                Item soulSlotItem = Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>().SoulSlot.Item;
                encounter.darkSoulsInSlotAtEnd = 0;

                if (!soulSlotItem.IsAir)
                {
                    encounter.darkSoulsInSlotAtEnd = soulSlotItem.stack;
                }

                // An ending found late (the grace window) leaves a few seconds of samples after the fight really
                // stopped. Trim them so the timelines and the engagement numbers describe the fight only.
                int maxSamples = ticks / SampleIntervalTicks + 1;
                List<int>[] timelines = { encounter.bossLifeTimeline, encounter.playerLifeTimeline, encounter.manaTimeline, encounter.damageTimeline };
                foreach (List<int> timeline in timelines)
                {
                    if (timeline.Count > maxSamples)
                    {
                        timeline.RemoveRange(maxSamples, timeline.Count - maxSamples);
                    }
                }

                // The mana timeline is only worth its bytes when mana was part of the fight: some weapon spent it or a
                // Cerulean flask was drunk. Left null it is not written at all.
                bool fightUsedMana = _ceruleanDrinks > 0 || Weapons.Values.Any(weapon => weapon.manaSpent > 0);
                if (!fightUsedMana)
                {
                    encounter.manaTimeline = null;
                }

                if (encounter.durationSeconds > 0.5f)
                {
                    encounter.bossDps = encounter.totalDamageToBoss / encounter.durationSeconds;
                }

                if (ticks > 0)
                {
                    encounter.manaBurnUptimeFraction = Math.Min(1f, _manaBurnTicks / (float)ticks);
                }

                if (encounter.totalDamageToBoss > 0)
                {
                    encounter.manaBurnDamageFraction = _damageDuringManaBurn / (float)encounter.totalDamageToBoss;
                }

                // Class mechanic averages, from the per-tick counts.
                if (encounter.conqueror != null)
                {
                    ConquerorUsage conqueror = encounter.conqueror;
                    FinishStacks(conqueror, maxSamples);
                    conqueror.meanMinionMult = ConquerorPlayer.BaseDamageMult + conqueror.meanStacks * ConquerorPlayer.BonusDmgPerStack;
                }

                if (encounter.lethalTempo != null)
                {
                    LethalTempoUsage lethalTempo = encounter.lethalTempo;
                    FinishStacks(lethalTempo, maxSamples);

                    if (lethalTempo.ticksHoldingMelee > 0)
                    {
                        float meanHeldStacks = lethalTempo.heldStackTickSum / (float)lethalTempo.ticksHoldingMelee;
                        lethalTempo.meanAttackSpeedMultWhileHoldingMelee = LethalTempoPlayer.BaseAttackSpeedMult + meanHeldStacks * LethalTempoPlayer.BonusAttackSpeedPerStack;
                    }
                }

                if (encounter.electrocute != null)
                {
                    ElectrocuteUsage electrocute = encounter.electrocute;
                    int procs = electrocute.procsOnBoss + electrocute.procsOnOthers;

                    if (procs > 0)
                    {
                        electrocute.meanProcDistanceScale = electrocute.procDistanceScaleSum / procs;
                    }

                    if (ticks > 0)
                    {
                        electrocute.meanRangedMult = (float)(electrocute.rangedMultTickSum / ticks);
                        electrocute.procsPerMinute = procs / (ticks / 3600f);
                    }
                }

                foreach (KeyValuePair<int, (int Ticks, int Activations, long LastTick)> tracked in BuffTracking.OrderByDescending(pair => pair.Value.Ticks))
                {
                    float uptimeFraction = 0f;
                    if (ticks > 0)
                    {
                        uptimeFraction = Math.Min(1f, tracked.Value.Ticks / (float)ticks);
                    }

                    encounter.buffUptime.Add(new BuffUptime
                    {
                        buff = BuffKey(tracked.Key),
                        seconds = MathF.Round(tracked.Value.Ticks / 60f, 1),
                        uptimeFraction = MathF.Round(uptimeFraction, 3),
                        activations = tracked.Value.Activations,
                    });
                }

                foreach (KeyValuePair<string, (float Amount, int Events)> gained in StaminaGains.OrderByDescending(pair => pair.Value.Amount))
                {
                    encounter.staminaGained.Add(new StaminaGain
                    {
                        source = gained.Key,
                        amount = MathF.Round(gained.Value.Amount, 1),
                        events = gained.Value.Events,
                    });
                }

                encounter.gearChangedMidFight =
                    Main.LocalPlayer != null && GearFingerprint(Main.LocalPlayer) != _startGearFingerprint;

                encounter.totalDamageToAllNpcs = 0;
                foreach (NpcDamage npcDamage in NpcDamageByType.Values)
                {
                    encounter.totalDamageToAllNpcs += npcDamage.damage;
                }

                // A death that dealt almost nothing in a couple of seconds is not an attempt worth recording.
                bool trivialAttempt = finalOutcome != "kill"
                    && encounter.durationSeconds < 3f
                    && encounter.totalDamageToBoss < 0.02f * Math.Max(1L, encounter.bossMaxLifeTotal);
                // Under a second long and short of the boss's whole life: a worm segment dying or a lingering projectile, not a fight.
                // (The Eater of Worlds produced hundreds of these before groups of boss parts were treated as one fight.)
                bool blinkEncounter = encounter.durationSeconds < 1f && encounter.totalDamageToBoss < encounter.bossMaxLifeTotal;
                if (trivialAttempt || blinkEncounter)
                {
                    return;
                }

                // Snapshot what the output-based stamina system learned about each weapon, taken here at the
                // end of the fight so the EMA is as converged as it's going to get for this encounter.
                CaptureStaminaBeliefs(Main.LocalPlayer);

                // Close the attack state each puppet was still in when the fight stopped.
                foreach (KeyValuePair<int, (string Attack, int StartTick)> open in OpenAttackByNpc)
                {
                    AttackStats[open.Value.Attack].ticks += ticks - open.Value.StartTick;
                }

                // Attempts: how many tries at this boss since its last kill, linked by one group id.
                AttemptCountByBoss.TryGetValue(encounter.bossType, out int attemptsSoFar);
                attemptsSoFar++;
                AttemptCountByBoss[encounter.bossType] = attemptsSoFar;
                encounter.attemptIndex = attemptsSoFar;

                if (!FightGroupByBoss.TryGetValue(encounter.bossType, out string fightGroupId))
                {
                    fightGroupId = $"{SessionId}-{encounter.bossType}-{EncountersThisSession}";
                    FightGroupByBoss[encounter.bossType] = fightGroupId;
                }

                encounter.fightGroupId = fightGroupId;

                if (finalOutcome == "kill")
                {
                    AttemptCountByBoss.Remove(encounter.bossType);
                    FightGroupByBoss.Remove(encounter.bossType);
                }

                // Boss life left, as a fraction of everything that joined the fight.
                float totalLife = Math.Max(1L, encounter.bossMaxLifeTotal);
                encounter.bossLifeFractionAtEnd = _lastBossLifeSum / totalLife;

                // Still MaxValue means the fight ended mid heal-up, so the current life is the lowest that counts.
                long lowestLifeSum = Math.Min(_lowestBossLifeSum, _lastBossLifeSum);
                encounter.lowestBossLifeFraction = lowestLifeSum / totalLife;
                if (finalOutcome == "kill")
                {
                    encounter.bossLifeFractionAtEnd = 0f;
                    encounter.lowestBossLifeFraction = 0f;
                }

                // Flush the partial second still sitting in the accumulator.
                if (_damageThisSecond > 0)
                {
                    encounter.damageTimeline.Add(_damageThisSecond);
                    _damageThisSecond = 0;
                }

                // Engagement: seconds with a hit in them, the longest dry spell between hits, and the best 10 s burst.
                int engagedSeconds = 0;
                int firstHitSecond = -1;
                int lastHitSecond = -1;
                for (int second = 0; second < encounter.damageTimeline.Count; second++)
                {
                    if (encounter.damageTimeline[second] <= 0)
                    {
                        continue;
                    }

                    engagedSeconds++;

                    if (firstHitSecond < 0)
                    {
                        firstHitSecond = second;
                    }

                    lastHitSecond = second;
                }

                int longestGap = 0;
                int currentGap = 0;
                for (int second = firstHitSecond; second >= 0 && second <= lastHitSecond; second++)
                {
                    if (encounter.damageTimeline[second] > 0)
                    {
                        currentGap = 0;
                    }
                    else
                    {
                        currentGap++;
                        longestGap = Math.Max(longestGap, currentGap);
                    }
                }

                long burstWindowDamage = 0;
                long bestBurstDamage = 0;
                for (int second = 0; second < encounter.damageTimeline.Count; second++)
                {
                    burstWindowDamage += encounter.damageTimeline[second];
                    if (second >= 10)
                    {
                        burstWindowDamage -= encounter.damageTimeline[second - 10];
                    }

                    bestBurstDamage = Math.Max(bestBurstDamage, burstWindowDamage);
                }

                encounter.longestNoDamageGapSec = longestGap;
                encounter.burst10sDps = bestBurstDamage / 10f;

                if (engagedSeconds > 0)
                {
                    encounter.engagedDps = encounter.totalDamageToBoss / (float)engagedSeconds;
                    encounter.uptimeFraction = engagedSeconds / (float)encounter.damageTimeline.Count;
                }

                // Time-to-kill against the design target. Only meaningful for a finished fight.
                if (finalOutcome == "kill" && encounter.durationSeconds > 0f)
                {
                    float targetMidpoint = (encounter.targetTtkMinSeconds + encounter.targetTtkMaxSeconds) * 0.5f;
                    encounter.ttkRatio = encounter.durationSeconds / targetMidpoint;
                    encounter.bypassedFight = encounter.durationSeconds < encounter.targetTtkMinSeconds * BypassedFightFraction;
                    encounter.hpForTargetAtObservedDps = (long)(encounter.bossDps * targetMidpoint);
                }

                // Per-weapon derived numbers, the build summary, and the outlier / new-weapon flags.
                foreach (WeaponUsage weapon in Weapons.Values)
                {
                    if (weapon.hitsOnBoss > 0)
                    {
                        weapon.damagePerHitMean = weapon.damageToBoss / (float)weapon.hitsOnBoss;
                    }

                    if (weapon.heldTicks > 0)
                    {
                        float heldSeconds = weapon.heldTicks / 60f;
                        weapon.hitsPerHeldSec = weapon.hitsOnBoss / heldSeconds;
                        weapon.damagePerHeldSec = weapon.damageToBoss / heldSeconds;
                    }

                    if (weapon.activeTicks > 0)
                    {
                        weapon.damagePerActiveSec = weapon.damageToBoss / (weapon.activeTicks / 60f);
                    }

                    if (weapon.damageToBoss > 0)
                    {
                        weapon.firstUseThisSession = WeaponsUsedThisSession.Add(weapon.itemType);

                        encounter.damageByClass.TryGetValue(weapon.damageClass, out long classDamage);
                        encounter.damageByClass[weapon.damageClass] = classDamage + weapon.damageToBoss;

                        if (weapon.outlier)
                        {
                            encounter.outlierWeapons.Add(weapon.item);
                        }
                    }
                }

                encounter.usedOutlierWeapon = encounter.outlierWeapons.Count > 0;

                long primaryClassDamage = -1;
                foreach (KeyValuePair<string, long> classEntry in encounter.damageByClass)
                {
                    if (classEntry.Value > primaryClassDamage)
                    {
                        primaryClassDamage = classEntry.Value;
                        encounter.primaryClass = classEntry.Key;
                    }
                }

                // Damage taken: biggest hits first, plus how the largest compares with what the player could survive.
                HitsTaken.Sort((leftHit, rightHit) => rightHit.damage.CompareTo(leftHit.damage));
                int topHitCount = Math.Min(TopHitsTakenReported, HitsTaken.Count);
                encounter.topHitsTaken.AddRange(HitsTaken.GetRange(0, topHitCount));
                encounter.largestHitVsMaxLife = encounter.largestHitTaken / (float)Math.Max(1, encounter.gear.maxLife);
                encounter.damageTakenBySource.AddRange(DamageSources.Values);

                foreach (HealingUsage healing in HealingSources.Values)
                {
                    if (healing.source == "estus")
                    {
                        encounter.estusDrinks += healing.uses;
                        encounter.estusHealed += healing.healed;
                    }
                    else
                    {
                        encounter.potionUses += healing.uses;
                        encounter.potionHealed += healing.healed;
                    }
                }

                encounter.healing.AddRange(HealingSources.Values);
                encounter.attacks.AddRange(AttackStats.Values);

                // The weapons that did the most boss damage keep their full record; the rest shrink to a summary line each.
                List<WeaponUsage> rankedWeapons = Weapons.Values
                    .OrderByDescending(weapon => weapon.damageToBoss)
                    .ThenByDescending(weapon => weapon.heldTicks)
                    .ToList();

                for (int rank = 0; rank < rankedWeapons.Count; rank++)
                {
                    WeaponUsage ranked = rankedWeapons[rank];

                    if (rank < FullWeaponRecords)
                    {
                        encounter.weapons.Add(ranked);
                        continue;
                    }

                    encounter.otherWeapons.Add(new MinorWeaponUsage
                    {
                        itemType = ranked.itemType,
                        item = ranked.item,
                        damageToBoss = ranked.damageToBoss,
                        damageToOthers = ranked.damageToOthers,
                        hitsOnBoss = ranked.hitsOnBoss,
                        heldTicks = ranked.heldTicks,
                        activeTicks = ranked.activeTicks,
                    });
                }

                encounter.npcDamage.AddRange(NpcDamageByType.Values);

                Write(encounter);
                EncountersThisSession++;
            }
            catch
            {
                // Telemetry must never take the game down with it.
            }
            finally
            {
                _fightEntry = null;
                PendingSpawnJoins.Clear();
                Weapons.Clear();
                NpcDamageByType.Clear();
                Participants.Clear();
                ParticipantLifeMax.Clear();
                HitsTaken.Clear();
                DamageSources.Clear();
                HealingSources.Clear();
                AttackStats.Clear();
                OpenAttackByNpc.Clear();
            }
        }

        /// <summary>
        /// Fill each WeaponUsage with the output-based stamina system's current belief about that weapon.
        /// Pairing "what the system thinks this weapon outputs" with "what it actually did to the boss" in the
        /// same record is what makes the log usable to validate (or retune) the stamina curve.
        /// </summary>
        private static void CaptureStaminaBeliefs(Player player)
        {
            if (player == null)
            {
                return;
            }
            try
            {
                var stamina = player.GetModPlayer<tsorcRevampStaminaPlayer>();
                foreach (WeaponUsage weapon in Weapons.Values)
                {
                    if (weapon.itemType <= 0 || weapon.itemType >= ItemLoader.ItemCount)
                    {
                        continue;
                    }
                    var probe = new Item();
                    probe.SetDefaults(weapon.itemType);
                    if (!tsorcRevampStaminaPlayer.UsesOutputBasedWeaponCost(probe))
                    {
                        continue;
                    }
                    int scaledUseAnimation = (int)(probe.useAnimation / Math.Max(0.05f, player.GetAttackSpeed(probe.DamageType)));
                    weapon.staminaDamagePerUseEma = stamina.GetWeaponDamagePerUseEma(weapon.itemType);
                    weapon.staminaCostPerUse = stamina.GetExpectedOutputBasedWeaponCost(probe, scaledUseAnimation);
                }
            }
            catch
            {
                // Telemetry must never break a fight.
            }
        }

        /// <summary>
        /// Writes one encounter to this character's file. A new file starts with a header line; the encounter's
        /// equipment goes into its own "loadout" line the first time that loadout is seen, and the encounter keeps
        /// only the loadout id.
        /// </summary>
        private static void Write(BalanceEncounter encounter)
        {
            string path = PrepareCharacterFile(encounter.characterTag, encounter.modVersion, encounter.gameMode, encounter.gear?.soulsMode);

            WriteLoadoutLine(path, encounter.gear, encounter.characterTag, encounter.session, out string loadoutId);
            encounter.loadoutId = loadoutId;

            AppendLine(path, encounter);
        }

        /// <summary>
        /// Opens this character's file for writing and returns its path. When the file is new (or was just rolled) it starts
        /// with a header line, and the written-loadout memory is cleared so every loadout is written again into it.
        /// </summary>
        internal static string PrepareCharacterFile(string characterTag, string modVersion, int gameMode, string soulsMode)
        {
            string path = PrepareFile(FileName, out bool freshFile);

            if (freshFile)
            {
                LoadoutsWritten.Clear();
                AppendLine(path, new CharacterHeader
                {
                    characterTag = characterTag,
                    createdAt = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
                    modVersion = modVersion,
                    gameMode = gameMode,
                    soulsMode = soulsMode,
                });
            }

            return path;
        }

        /// <summary>
        /// Writes the equipment half of a gear snapshot as a loadout line unless this loadout has already been written
        /// this session, then clears those fields from the snapshot so the record that carries it stays small.
        /// </summary>
        internal static void WriteLoadoutLine(string path, GearSnapshot gear, string characterTag, string session, out string loadoutId)
        {
            loadoutId = null;

            if (gear == null)
            {
                return;
            }

            string json = JsonConvert.SerializeObject(
                new object[] { gear.armor, gear.accessories, gear.moddedAccessories, gear.secondSlot }, JsonSettings);
            byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(json));
            loadoutId = Convert.ToHexString(hash, 0, 4).ToLowerInvariant();

            if (LoadoutsWritten.Add(characterTag + ":" + loadoutId))
            {
                AppendLine(path, new GearLoadout
                {
                    id = loadoutId,
                    characterTag = characterTag,
                    session = session,
                    armor = gear.armor,
                    accessories = gear.accessories,
                    moddedAccessories = gear.moddedAccessories,
                    secondSlot = gear.secondSlot,
                    prefixCounts = gear.prefixCounts,
                    armorSet = gear.armorSet,
                    loadoutTag = gear.loadoutTag,
                });
            }

            gear.armor = null;
            gear.accessories = null;
            gear.moddedAccessories = null;
            gear.secondSlot = null;
            gear.prefixCounts = null;
            gear.armorSet = null;
        }

        /// <summary>Appends one JSON record as a line, rolling the file if it ever grows large enough
        /// to become awkward to share.</summary>
        internal static void Append(string fileName, object record)
        {
            string path = PrepareFile(fileName, out bool _);
            AppendLine(path, record);
        }

        internal static void AppendLine(string path, object record)
        {
            File.AppendAllText(path, JsonConvert.SerializeObject(record, JsonSettings) + Environment.NewLine);
        }

        /// <summary>Rolls the file aside when it has outgrown <see cref="MaxFileBytes"/> and returns its full path.
        /// <paramref name="freshFile"/> is true when nothing is in it yet, so the caller knows to write a header.</summary>
        private static string PrepareFile(string fileName, out bool freshFile)
        {
            string path = Path.Combine(Main.SavePath, "Logs", fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxFileBytes)
            {
                string stem = Path.GetFileNameWithoutExtension(fileName);
                File.Move(path, Path.Combine(
                    Path.GetDirectoryName(path),
                    $"{stem}-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.jsonl"));
                info = new FileInfo(path);
            }

            freshFile = !info.Exists || info.Length == 0;
            return path;
        }

        // ---------------------------------------------------------------- snapshots

        /// <summary>Credits one tick of uptime to every item that currently has a projectile alive.</summary>
        private static void AccumulateProjectileUptime(Player player)
        {
            LiveProjectileItems.Clear();
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (projectile == null || !projectile.active || projectile.owner != player.whoAmI)
                    continue;

                int sourceItem = projectile.GetGlobalProjectile<BalanceSourceProjectile>().SourceItemType;
                if (sourceItem > 0)
                    LiveProjectileItems.Add(sourceItem);
            }

            foreach (int itemType in LiveProjectileItems)
            {
                WeaponUsage weapon = GetWeapon(itemType);
                if (weapon != null)
                    weapon.activeTicks++;
            }
        }

        private static void AddAmmo(List<AmmoUsage> list, int ammoType, int damageDone)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].type == ammoType)
                {
                    list[i].damage += damageDone;
                    list[i].hits++;
                    return;
                }
            }

            var probe = new Item();
            probe.SetDefaults(ammoType);
            list.Add(new AmmoUsage
            {
                type = ammoType,
                name = probe.ModItem?.Name ?? probe.Name,
                damage = damageDone,
                hits = 1,
            });
        }

        /// <summary>Logs one Cerulean flask drink, called the moment the drink completes. Silent outside a boss fight.</summary>
        internal static void RecordCeruleanDrink(int manaRestored)
        {
            if (_current == null)
            {
                return;
            }

            _ceruleanDrinks++;
            _ceruleanManaRestored += Math.Max(0, manaRestored);
        }

        private static NpcDamage GetNpcBucket(NPC npc, bool isBossPart)
        {
            if (!NpcDamageByType.TryGetValue(npc.type, out NpcDamage bucket))
            {
                bucket = new NpcDamage
                {
                    type = npc.type,
                    name = npc.ModNPC?.Name ?? npc.TypeName,
                    isBossAnchor = isBossPart,
                };
                NpcDamageByType[npc.type] = bucket;
            }
            return bucket;
        }

        private static WeaponUsage GetWeapon(int itemType, int reinforcementLevel = -1, int reinforcementUpgrades = -1)
        {
            if (itemType <= 0 || itemType >= ItemLoader.ItemCount)
                return null;

            if (!Weapons.TryGetValue(itemType, out WeaponUsage weapon))
            {
                var probe = new Item();
                probe.SetDefaults(itemType);
                weapon = new WeaponUsage
                {
                    itemType = itemType,
                    item = probe.ModItem?.Name ?? probe.Name,
                    itemMod = probe.ModItem?.Mod?.Name ?? "Terraria",
                    baseDamage = probe.damage,
                    reinforcedBaseDamage = probe.damage,
                    damageClass = probe.DamageType?.Name ?? "Default",
                    useTime = probe.useTime,
                    outlier = OutlierItemNames.Contains(probe.ModItem?.Name ?? probe.Name) || probe.damage >= OutlierBaseDamage,
                };

                // Prefer the live inventory copy's prefix and reinforcement level — both are real slices of the DPS
                // being measured, and the freshly-defaulted probe has neither.
                Item live = FindHeldOrInventory(itemType, reinforcementLevel);
                if (live != null)
                {
                    weapon.prefix = live.prefix;
                    weapon.prefixName = PrefixName(live.prefix);
                }

                bool reinforceable = Systems.WeaponReinforcement.CanEverReinforce(live ?? probe);
                weapon.reinforceable = reinforceable;
                if (reinforceable)
                {
                    int displayedLevel = reinforcementLevel >= 0
                        ? reinforcementLevel
                        : Systems.WeaponReinforcement.GetDisplayedLevel(live ?? probe);
                    int upgradesEarned = reinforcementUpgrades >= 0
                        ? reinforcementUpgrades
                        : Systems.WeaponReinforcement.GetUpgradesEarned(live ?? probe);

                    weapon.reinforcementLevel = displayedLevel;
                    weapon.reinforcementUpgrades = upgradesEarned;
                    if (Systems.WeaponReinforcement.TryGetEntry(itemType, out Systems.WeaponReinforcementEntry entry))
                    {
                        weapon.reinforcedBaseDamage = Systems.WeaponReinforcement.GetDamageForLevel(entry, (byte)displayedLevel);
                    }
                }

                // What one use really deals with the player's current multipliers, prefix, and reinforcement level.
                weapon.effectiveDamage = Main.LocalPlayer.GetWeaponDamage(live ?? probe);

                Weapons[itemType] = weapon;
            }
            else if (weapon.reinforceable && reinforcementLevel >= 0 && reinforcementLevel != weapon.reinforcementLevel)
            {
                weapon.reinforcementLevel = reinforcementLevel;
                if (reinforcementUpgrades >= 0)
                {
                    weapon.reinforcementUpgrades = reinforcementUpgrades;
                }

                if (Systems.WeaponReinforcement.TryGetEntry(itemType, out Systems.WeaponReinforcementEntry entry))
                {
                    weapon.reinforcedBaseDamage = Systems.WeaponReinforcement.GetDamageForLevel(entry, (byte)reinforcementLevel);
                }
            }

            return weapon;
        }

        private static Item FindHeldOrInventory(int itemType, int expectedReinforcementLevel = -1)
        {
            Player player = Main.LocalPlayer;
            if (player == null)
                return null;

            Item fallback = null;
            if (player.HeldItem != null && player.HeldItem.type == itemType)
            {
                if (expectedReinforcementLevel < 0 || Systems.WeaponReinforcement.GetDisplayedLevel(player.HeldItem) == expectedReinforcementLevel)
                {
                    return player.HeldItem;
                }

                fallback = player.HeldItem;
            }

            for (int i = 0; i < player.inventory.Length; i++)
            {
                Item candidate = player.inventory[i];
                if (candidate != null && candidate.type == itemType)
                {
                    if (expectedReinforcementLevel < 0 || Systems.WeaponReinforcement.GetDisplayedLevel(candidate) == expectedReinforcementLevel)
                    {
                        return candidate;
                    }

                    if (fallback == null)
                    {
                        fallback = candidate;
                    }
                }
            }

            return fallback;
        }

        /// <summary>One equipped item flattened for the log. Shared by the armor/accessory loop and the
        /// Right-Click (2nd) slot capture so both record the same fields.</summary>
        private static EquipSlot MakeEquipSlot(Item item)
        {
            return new EquipSlot
            {
                type = item.type,
                name = item.ModItem?.Name ?? item.Name,
                mod = item.ModItem?.Mod?.Name ?? "Terraria",
                prefix = item.prefix,
                prefixName = PrefixName(item.prefix),
                prefixKey = PrefixKey(item.prefix),
                defense = item.defense,
            };
        }

        /// <summary>One curse's live stats for the log. Boons get the Ring of Artorias multiplier and penalties stay as
        /// rolled, the same rule tsorcRevampPlayer.AddCurseStats applies. Called for the weak and the powerful curse.</summary>
        private static CurseRoll MakeCurseRoll(float maxLife, float lifeRegen, float defense, float resistance, float damage,
            float attackSpeed, float moveSpeed, float positiveMult)
        {
            float effectiveLifeRegen = lifeRegen > 0f ? lifeRegen * positiveMult : lifeRegen;
            float effectiveDefense = defense > 0f ? defense * positiveMult : defense;

            // lifeRegen is half-HP per second and the player code truncates it to int before applying it.
            return new CurseRoll
            {
                maxLifePercent = Math.Min(maxLife, 0f),
                lifeRegenPerSecond = (int)effectiveLifeRegen / 2f,
                defense = (int)MathF.Round(effectiveDefense),
                resistance = resistance > 0f ? resistance * positiveMult : resistance,
                damagePercent = damage > 0f ? damage * positiveMult : damage,
                attackSpeedPercent = attackSpeed > 0f ? attackSpeed * positiveMult : attackSpeed,
                moveSpeedPercent = moveSpeed > 0f ? moveSpeed * positiveMult : moveSpeed,
            };
        }

        internal static GearSnapshot CaptureGear(Player player)
        {
            var snapshot = new GearSnapshot
            {
                maxLife = player.statLifeMax2,
                maxMana = player.statManaMax2,
                defense = player.statDefense,
                meleeDamage = player.GetDamage(DamageClass.Melee).ApplyTo(1f),
                rangedDamage = player.GetDamage(DamageClass.Ranged).ApplyTo(1f),
                magicDamage = player.GetDamage(DamageClass.Magic).ApplyTo(1f),
                summonDamage = player.GetDamage(DamageClass.Summon).ApplyTo(1f),
                genericDamage = player.GetDamage(DamageClass.Generic).ApplyTo(1f),
                meleeCrit = player.GetCritChance(DamageClass.Melee),
                rangedCrit = player.GetCritChance(DamageClass.Ranged),
                magicCrit = player.GetCritChance(DamageClass.Magic),
                meleeSpeed = player.GetAttackSpeed(DamageClass.Melee),
                minionSlots = player.maxMinions,
                resistance = player.endurance * 100f,
                thorns = player.thorns,
                luck = player.luck,
                moveSpeed = player.moveSpeed,
                attackSpeed = player.GetAttackSpeed(DamageClass.Generic),
                armorPenetration = player.GetArmorPenetration(DamageClass.Generic),
                manaCost = player.manaCost,
                staminaRegenMult = player.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceGainMult,
            };

            CaptureSoulsMode(player, snapshot);

            // The curse rolls, rerolled by Humanity and by every new trigger, so they can differ fight to fight.
            tsorcRevampPlayer cursePlayer = player.GetModPlayer<tsorcRevampPlayer>();
            snapshot.cursePositiveMult = cursePlayer.CursePositiveStatsMultiplier;

            if (cursePlayer.CurseActive)
            {
                snapshot.curse = MakeCurseRoll(cursePlayer.CurseMaxLifeMultiplier, cursePlayer.CurseLifeRegenerationBonus,
                    cursePlayer.CurseDefenseBonus, cursePlayer.CurseResistanceBonus, cursePlayer.CurseDamageBonus,
                    cursePlayer.CurseAttackSpeedBonus, cursePlayer.CurseMovementSpeedBonus, cursePlayer.CursePositiveStatsMultiplier);
            }

            if (cursePlayer.powerfulCurseActive)
            {
                snapshot.powerfulCurse = MakeCurseRoll(cursePlayer.powerfulCurseMaxLifeMultiplier, cursePlayer.powerfulCurseLifeRegenerationBonus,
                    cursePlayer.powerfulCurseDefenseBonus, cursePlayer.powerfulCurseResistanceBonus, cursePlayer.powerfulCurseDamageBonus,
                    cursePlayer.powerfulCurseAttackSpeedBonus, cursePlayer.powerfulCurseMovementSpeedBonus, cursePlayer.CursePositiveStatsMultiplier);
            }

            // The multiplier pieces behind the floats above - see DamageModifierBreakdown for why sources aren't here.
            DamageClass[] trackedClasses = { DamageClass.Melee, DamageClass.Ranged, DamageClass.Magic, DamageClass.Summon, DamageClass.Generic };
            foreach (DamageClass trackedClass in trackedClasses)
            {
                StatModifier modifier = player.GetDamage(trackedClass);
                snapshot.damageModifiers[trackedClass.Name.Replace("DamageClass", string.Empty)] = new DamageModifierBreakdown
                {
                    additive = modifier.Additive,
                    multiplicative = modifier.Multiplicative,
                    flat = modifier.Flat,
                    baseValue = modifier.Base,
                };
            }

            // 0-2 are armor, 3-9 are the accessory slots (including the Demon Heart and Journey slots).
            // 10+ are vanity and are irrelevant to balance.
            for (int i = 0; i < player.armor.Length && i < 10; i++)
            {
                Item item = player.armor[i];
                if (item == null || item.IsAir)
                {
                    continue;
                }

                if (i < 3)
                {
                    snapshot.armor.Add(MakeEquipSlot(item));
                }
                else
                {
                    snapshot.accessories.Add(MakeEquipSlot(item));
                }
            }

            // Mod accessory slots (Bearer of the Curse slot, Supersonic wing slot) are stored by ModAccessorySlotPlayer,
            // not Player.armor, so the loop above never sees them. SlotCount is the number of functional slots.
            ModAccessorySlotPlayer modSlotPlayer = player.GetModPlayer<ModAccessorySlotPlayer>();
            var slotLoader = LoaderManager.Get<AccessorySlotLoader>();
            for (int slotIndex = 0; slotIndex < modSlotPlayer.SlotCount; slotIndex++)
            {
                ModAccessorySlot modSlot = slotLoader.Get(slotIndex, player);
                Item slotItem = modSlot?.FunctionalItem;
                if (slotItem == null || slotItem.IsAir)
                {
                    continue;
                }

                snapshot.moddedAccessories.Add(new ModdedEquipSlot
                {
                    slot = modSlot.Name,
                    item = MakeEquipSlot(slotItem),
                });
            }

            // The Active Shields Right-Click (2nd) slot, which the armor array does not cover. A shield here
            // grants its passives without costing an accessory slot, so without this the log undercounts shields
            // and can't answer whether 2nd-slot placement is simply the correct play for a shield build.
            // The slot exists for every player (built in Initialize, net-synced), so no local-player guard.
            Item secondSlotItem = player.GetModPlayer<tsorcRevampPlayer>().RightClickSlot?.Item;
            if (secondSlotItem != null && !secondSlotItem.IsAir)
            {
                snapshot.secondSlot = MakeEquipSlot(secondSlotItem);
            }

            for (int i = 0; i < player.buffType.Length; i++)
            {
                int buff = player.buffType[i];
                if (buff > 0 && player.buffTime[i] > 0)
                    snapshot.buffs.Add(BuffKey(buff));
            }

            // Automatic loadout description, read from what is on the player right now. Prefixes are counted across
            // every equipped piece, so "2 Warding, 2 Menacing, 2 Arcane" is in the record and not in a note.
            snapshot.armorPieces = snapshot.armor.Count;
            snapshot.armorSet = string.Join("/", snapshot.armor.Select(piece => piece.name));
            snapshot.accessoryCount = snapshot.accessories.Count + snapshot.moddedAccessories.Count;
            snapshot.buffCount = snapshot.buffs.Count;
            snapshot.noGearEquipped = snapshot.armorPieces == 0 && snapshot.accessoryCount == 0 && snapshot.secondSlot == null;

            var equippedPieces = new List<EquipSlot>(snapshot.armor);
            equippedPieces.AddRange(snapshot.accessories);
            equippedPieces.AddRange(snapshot.moddedAccessories.Select(moddedSlot => moddedSlot.item));
            if (snapshot.secondSlot != null)
            {
                equippedPieces.Add(snapshot.secondSlot);
            }

            foreach (EquipSlot piece in equippedPieces)
            {
                if (string.IsNullOrEmpty(piece.prefixKey))
                {
                    continue;
                }

                snapshot.prefixCounts.TryGetValue(piece.prefixKey, out int prefixCount);
                snapshot.prefixCounts[piece.prefixKey] = prefixCount + 1;
            }

            if (snapshot.noGearEquipped)
            {
                snapshot.loadoutTag = snapshot.buffCount == 0 ? "naked" : $"naked + {snapshot.buffCount} buffs";
            }
            else
            {
                string armorLabel = snapshot.armorPieces == 0 ? "no armor" : snapshot.armorSet;
                snapshot.loadoutTag = $"{armorLabel} + {snapshot.accessoryCount} acc + {snapshot.buffCount} buffs";
            }

            return snapshot;
        }

        /// <summary>
        /// Records which Souls class is active and what it does to stamina costs.
        ///
        /// Read off the live properties rather than re-derived here, so this can't drift from the real
        /// rule in <c>tsorcRevampPlayer.WeaponStaminaMult</c> (Classic 0x, Unkindled 0.85x or 1x,
        /// Bearer of the Curse 1.15x or 1.5x depending on the Experimental Stamina Values config,
        /// all times Tired).
        /// </summary>
        private static void CaptureSoulsMode(Player player, GearSnapshot snapshot)
        {
            try
            {
                var souls = player.GetModPlayer<tsorcRevampPlayer>();
                snapshot.soulsMode = souls.BearerOfTheCurse ? "BearerOfTheCurse"
                    : souls.Unkindled ? "Unkindled"
                    : "Classic";
                snapshot.usesWeaponStamina = souls.UsesWeaponStamina;
                snapshot.playerDamagePerSecondEma = player.GetModPlayer<tsorcRevampStaminaPlayer>().PlayerDamagePerSecondEma;
                snapshot.weaponStaminaMult = souls.WeaponStaminaMult(player.HeldItem);
                snapshot.tired = souls.Tired;

                var stamina = player.GetModPlayer<tsorcRevampStaminaPlayer>();
                snapshot.staminaMax = stamina.staminaResourceMax2;
                snapshot.staminaCurrent = stamina.staminaResourceCurrent;
            }
            catch
            {
                snapshot.soulsMode = "unknown";
            }
        }

        /// <summary>Cheap equality key for "did the player swap gear mid-fight", which would otherwise
        /// silently invalidate the start-of-fight gear snapshot.</summary>
        internal static string GearFingerprint(Player player)
        {
            var parts = new List<string>();
            for (int i = 0; i < player.armor.Length && i < 10; i++)
            {
                Item item = player.armor[i];
                parts.Add(item == null || item.IsAir ? "-" : item.type + ":" + item.prefix);
            }

            // Mod accessory slots count as gear too, or swapping the Bearer of the Curse slot mid-fight goes unflagged.
            ModAccessorySlotPlayer modSlotPlayer = player.GetModPlayer<ModAccessorySlotPlayer>();
            for (int slotIndex = 0; slotIndex < modSlotPlayer.SlotCount; slotIndex++)
            {
                Item slotItem = LoaderManager.Get<AccessorySlotLoader>().Get(slotIndex, player)?.FunctionalItem;
                parts.Add(slotItem == null || slotItem.IsAir ? "-" : slotItem.type + ":" + slotItem.prefix);
            }

            return string.Join(",", parts);
        }

        internal static string PrefixName(int prefix)
        {
            if (prefix <= 0 || Lang.prefix == null || prefix >= Lang.prefix.Length)
                return string.Empty;
            return Lang.prefix[prefix]?.Value ?? string.Empty;
        }

        /// <summary>Language-independent buff name: the ModBuff class name, or the BuffID field name for vanilla
        /// ("Ironskin", "WellFed2"). Before logger revision 8 vanilla buffs were logged in the player's language.</summary>
        internal static string BuffKey(int buffType)
        {
            ModBuff modBuff = BuffLoader.GetBuff(buffType);
            if (modBuff != null)
            {
                return modBuff.Name;
            }

            if (BuffID.Search.TryGetName(buffType, out string vanillaName))
            {
                return vanillaName;
            }

            return Lang.GetBuffName(buffType);
        }

        /// <summary>Language-independent prefix name: the ModPrefix class name, or the PrefixID field name for vanilla
        /// ("Warding", "Hasty2"). Used to key prefixCounts so logs from any game language can be totalled together.</summary>
        internal static string PrefixKey(int prefix)
        {
            if (prefix <= 0)
            {
                return string.Empty;
            }

            ModPrefix modPrefix = PrefixLoader.GetPrefix(prefix);
            if (modPrefix != null)
            {
                return modPrefix.Name;
            }

            if (PrefixID.Search.TryGetName(prefix, out string vanillaName))
            {
                return vanillaName;
            }

            return string.Empty;
        }

        private static int SafeShmDowned()
        {
            try
            {
                return tsorcRevampWorld.SHMDowned;
            }
            catch
            {
                return 0;
            }
        }

        internal static string ModVersion()
        {
            try
            {
                return ModContent.GetInstance<global::tsorcRevamp.tsorcRevamp>().Version.ToString();
            }
            catch
            {
                return "unknown";
            }
        }
    }
}
