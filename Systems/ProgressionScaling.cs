using System;
using System.Collections.Generic;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.NPCs;
using tsorcRevamp.NPCs.Bosses;
using tsorcRevamp.NPCs.Bosses.PrimeV2;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Kraken;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.GhostWyvernMage;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.HellkiteDrake;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;
using tsorcRevamp.NPCs.Bosses.Birds;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.GrandOccultist;
using tsorcRevamp.NPCs.Bosses.Triad;

namespace tsorcRevamp.Systems
{
    /// <summary>
    /// World-progress scaling for enemies: how much tougher they get, and how much harder they hit, as bosses die.
    ///
    /// Progress is two boss counts read from NewSlain (server-synced to clients through WorldData) and cached:
    ///   - Hardmode: the seven bosses that gate Attraidies (Rage, Sorrow, Hunter, Destroyer, Triad, The Machine, Golem).
    ///   - Super Hardmode: the twelve SHM bosses, plus Gwyn (counted, but the ramps already cap at twelve).
    ///
    /// Enemy HP (LifeScale): every non-boss enemy in the EnemyBalance registry, modded and vanilla.
    ///   Before SHM it ramps 1.0 -> 2.0 over the Hardmode bosses. In SHM it starts again at 1.0 and ramps to 1.5 over the
    ///   SHM bosses; the registry's shm values are the bump at SHM start.
    ///   Applied wherever EnemyBalance writes lifeMax (ModeScaledLife, ApplyEnemySetDefaults). Every machine runs SetDefaults
    ///   on its own NPC copy, and a client keeps its own lifeMax when the spawn packet says life == lifeMax, so the value must
    ///   come from synced world state, never from a server-only hook.
    ///
    /// Enemy damage (DamageTakenScale): only ordinary enemies gain 2% per Hardmode gate. In Super Hardmode,
    ///   bosses and ordinary enemies both start at 1.0 and scale to 1.2 over twelve SHM kills.
    ///
    /// Bosses keep their own SHM HP and defense ramp in tsorcRevampGlobalNPC.SetDefaults (SHM namespace only).
    /// </summary>
    public static class ProgressionScaling
    {
        /// <summary>Enemy HP multiplier with all seven Hardmode bosses down. Linear in between: each adds (cap - 1) / 7.</summary>
        public const float HardmodeLifeScaleCap = 2.0f;

        /// <summary>Damage taken from enemies, per Hardmode boss down: 2% each, 14% at seven.</summary>
        public const float HardmodeDamageTakenPerBoss = 0.02f;

        public const int HardmodeBossCount = 7;

        /// <summary>SHM HP ramp cap (ShmScale): enemy HP in SHM, plus SHM boss HP and a few speeds and ranges.</summary>
        public const float ShmScaleCap = 1.5f;

        /// <summary>SHM subtle ramp cap (SubtleShmScale): damage taken, SHM defense, projectile and movement speeds.</summary>
        public const float SubtleShmScaleCap = 1.2f;

        /// <summary>SHM bosses the ramps divide by. Gwyn is the 13th and counted, but changes nothing past the cap.</summary>
        public const int ShmBossCount = 12;

        // Progress cache. The counts are read on every NPC spawn, every hit on a player and per tick by some AIs, and each
        // recount is ~20 dictionary lookups. The cache key is what can change a count: the NewSlain instance (world load,
        // client receiving world data), its size (an entry is added the first time each boss is slain) and the two vanilla
        // flags the Hardmode count falls back to.
        private static Dictionary<NPCDefinition, int> cachedSlainList;
        private static int cachedSlainCount = -1;
        private static bool cachedDestroyerFlag;
        private static bool cachedGolemFlag;
        private static int cachedHardmodeBossesDowned;
        private static int cachedShmBossesDowned;

        private static void RefreshIfStale()
        {
            Dictionary<NPCDefinition, int> slain = tsorcRevampWorld.NewSlain;

            if (slain == null)
            {
                cachedSlainList = null;
                cachedSlainCount = -1;
                cachedHardmodeBossesDowned = 0;
                cachedShmBossesDowned = 0;
                return;
            }

            bool isStale = slain != cachedSlainList
                || slain.Count != cachedSlainCount
                || NPC.downedMechBoss1 != cachedDestroyerFlag
                || NPC.downedGolemBoss != cachedGolemFlag;

            if (!isStale)
            {
                return;
            }

            cachedSlainList = slain;
            cachedSlainCount = slain.Count;
            cachedDestroyerFlag = NPC.downedMechBoss1;
            cachedGolemFlag = NPC.downedGolemBoss;

            // ---- Hardmode: the seven bosses that gate Attraidies ----
            int hardmodeCount = 0;

            int[] hardmodeModBosses =
            {
                ModContent.NPCType<TheRage>(),
                ModContent.NPCType<TheSorrow>(),
                ModContent.NPCType<TheHunter>(),
                ModContent.NPCType<TheMachine>()
            };

            foreach (int bossType in hardmodeModBosses)
            {
                if (slain.ContainsKey(new NPCDefinition(bossType)))
                {
                    hardmodeCount++;
                }
            }

            // Vanilla flags back up the vanilla bosses in case a kill never reached NewSlain (e.g. a map that ships them as downed).
            if (slain.ContainsKey(new NPCDefinition(NPCID.TheDestroyer)) || NPC.downedMechBoss1)
            {
                hardmodeCount++;
            }

            if (slain.ContainsKey(new NPCDefinition(NPCID.Golem)) || NPC.downedGolemBoss)
            {
                hardmodeCount++;
            }

            // Cataluminance writes both twins into NewSlain on death, so either record counts as the Triad.
            bool cataluminanceDown = slain.ContainsKey(new NPCDefinition(ModContent.NPCType<Cataluminance>()));
            bool twinsDown = slain.ContainsKey(new NPCDefinition(NPCID.Retinazer)) && slain.ContainsKey(new NPCDefinition(NPCID.Spazmatism));

            if (cataluminanceDown || twinsDown)
            {
                hardmodeCount++;
            }

            // ---- Super Hardmode: twelve bosses plus Gwyn ----
            int shmCount = 0;

            int[] shmBosses = GetShmBossTypes();

            foreach (int bossType in shmBosses)
            {
                if (slain.ContainsKey(new NPCDefinition(bossType)))
                {
                    shmCount++;
                }
            }

            cachedHardmodeBossesDowned = hardmodeCount;
            cachedShmBossesDowned = shmCount;
        }

        /// <summary>How many of the seven Attraidies-gating bosses are dead, 0 to 7.</summary>
        public static int HardmodeBossesDowned
        {
            get
            {
                RefreshIfStale();
                return cachedHardmodeBossesDowned;
            }
        }

        /// <summary>How many SHM bosses are dead: 0 to 12, 13 with Gwyn. tsorcRevampWorld.SHMDowned forwards here.</summary>
        public static int ShmBossesDowned
        {
            get
            {
                RefreshIfStale();
                return cachedShmBossesDowned;
            }
        }

        /// <summary>
        /// The NPC types ShmBossesDowned counts: the twelve SHM bosses (the first ShmBossCount entries), then Gwyn last.
        /// Also read by WeaponReinforcement's Astral Ember drops, which skip Gwyn by that ordering.
        /// </summary>
        public static int[] GetShmBossTypes()
        {
            int[] shmBosses =
            {
                ModContent.NPCType<Kraken>(),
                ModContent.NPCType<FireFiendMarilith>(),
                ModContent.NPCType<Nahdir>(),
                ModContent.NPCType<WyvernMageShadow>(),
                ModContent.NPCType<HellkiteDrake>(),
                ModContent.NPCType<SeathTheScalelessHead>(),
                ModContent.NPCType<GrandOccultist>(),
                ModContent.NPCType<Artorias>(),
                ModContent.NPCType<Blight>(),
                ModContent.NPCType<Chaos>(),
                ModContent.NPCType<DarkCloud>(),
                ModContent.NPCType<Witchking>(),
                ModContent.NPCType<Gwyn>()
            };

            return shmBosses;
        }

        /// <summary>1.0 with no SHM bosses down, linear to 1.5 at twelve. tsorcRevampWorld.SHMScale forwards here.</summary>
        public static float ShmScale
        {
            get
            {
                float progress = ShmBossesDowned / (float)ShmBossCount;

                return Math.Min(ShmScaleCap, 1f + ((ShmScaleCap - 1f) * progress));
            }
        }

        /// <summary>1.0 with no SHM bosses down, linear to 1.2 at twelve. tsorcRevampWorld.SubtleSHMScale forwards here.</summary>
        public static float SubtleShmScale
        {
            get
            {
                float progress = ShmBossesDowned / (float)ShmBossCount;

                return Math.Min(SubtleShmScaleCap, 1f + ((SubtleShmScaleCap - 1f) * progress));
            }
        }

        /// <summary>
        /// The HP multiplier an in-scope enemy gets right now: the Hardmode ramp before SHM, the SHM ramp in SHM.
        /// World-level (no eligibility check) so the balance logs can record it without an NPC; use LifeScale for one.
        /// </summary>
        public static float CurrentLifeScale
        {
            get
            {
                if (tsorcRevampWorld.SuperHardMode)
                {
                    return ShmScale;
                }

                float progress = Math.Min(HardmodeBossesDowned, HardmodeBossCount) / (float)HardmodeBossCount;

                return 1f + ((HardmodeLifeScaleCap - 1f) * progress);
            }
        }

        /// <summary>
        /// Event enemies (Old One's Army, Goblin Army, Frost Legion, Pirates, Martians, Pumpkin / Frost Moon, Solar Eclipse; the
        /// Lunar pillars' enemies are deliberately NOT here and keep the ramp). Their registry HP is already tuned per event tier, so the Hardmode ramp is skipped for them
        /// (LifeScale returns 1 before SHM). The SHM ramp still applies. Bosses are excluded elsewhere (npc.boss).
        /// </summary>
        private static readonly HashSet<int> HardmodeRampExcludedEventEnemies = new HashSet<int>
        {
            // Goblin Army
            NPCID.GoblinPeon, NPCID.GoblinThief, NPCID.GoblinWarrior, NPCID.GoblinSorcerer, NPCID.GoblinArcher, NPCID.GoblinSummoner,
            // Frost Legion
            NPCID.MisterStabby, NPCID.SnowmanGangsta, NPCID.SnowBalla,
            // Pirate Invasion
            NPCID.PirateDeckhand, NPCID.PirateCorsair, NPCID.PirateDeadeye, NPCID.PirateCrossbower, NPCID.PirateCaptain,
            NPCID.PirateShipCannon, NPCID.Parrot,
            // Martian Madness
            NPCID.MartianDrone, NPCID.MartianEngineer, NPCID.MartianOfficer, NPCID.MartianTurret, NPCID.MartianWalker,
            NPCID.GigaZapper, NPCID.RayGunner, NPCID.GrayGrunt, NPCID.BrainScrambler, NPCID.Scutlix, NPCID.ScutlixRider,
            NPCID.MartianProbe,
            // Pumpkin Moon
            NPCID.Scarecrow1, NPCID.Scarecrow2, NPCID.Scarecrow3, NPCID.Scarecrow4, NPCID.Scarecrow5,
            NPCID.Scarecrow6, NPCID.Scarecrow7, NPCID.Scarecrow8, NPCID.Scarecrow9, NPCID.Scarecrow10,
            NPCID.Splinterling, NPCID.Hellhound, NPCID.Poltergeist, NPCID.HeadlessHorseman, NPCID.MourningWood,
            NPCID.Pumpking, NPCID.PumpkingBlade,
            // Frost Moon
            NPCID.ZombieElf, NPCID.ZombieElfBeard, NPCID.ZombieElfGirl, NPCID.PresentMimic, NPCID.GingerbreadMan, NPCID.Yeti,
            NPCID.Everscream, NPCID.IceQueen, NPCID.SantaNK1, NPCID.ElfCopter, NPCID.Nutcracker, NPCID.NutcrackerSpinning,
            NPCID.Krampus, NPCID.Flocko,
            // Solar Eclipse
            NPCID.Eyezor, NPCID.Frankenstein, NPCID.SwampThing, NPCID.Vampire, NPCID.VampireBat, NPCID.Reaper, NPCID.Butcher,
            NPCID.CreatureFromTheDeep, NPCID.Fritz, NPCID.Psycho, NPCID.DeadlySphere, NPCID.DrManFly, NPCID.ThePossessed,
            NPCID.Nailhead, NPCID.Mothron, NPCID.MothronEgg, NPCID.MothronSpawn
        };

        /// <summary>True for any enemy that belongs to an invasion / event: the list above plus everything in the Old One's Army.</summary>
        public static bool IsEventEnemy(int npcType)
        {
            if (NPCID.Sets.BelongsToInvasionOldOnesArmy[npcType])
            {
                return true;
            }

            if (tsorcRevamp.EnemiesOOA != null && tsorcRevamp.EnemiesOOA.Contains(npcType))
            {
                return true;
            }

            return HardmodeRampExcludedEventEnemies.Contains(npcType);
        }

        /// <summary>
        /// HP multiplier for this NPC from world progress: CurrentLifeScale for a non-boss with a registry value (modded or vanilla),
        /// 1 for everything else. The registry already leaves out boss parts, critters, town NPCs and block-listed vanilla enemies.
        /// Event enemies skip the Hardmode ramp (see HardmodeRampExcludedEventEnemies).
        /// </summary>
        public static float LifeScale(NPC npc)
        {
            if (npc.boss)
            {
                return 1f;
            }

            if (!tsorcRevampWorld.SuperHardMode && IsEventEnemy(npc.type))
            {
                return 1f;
            }

            // Same predicate every registry write site uses, so "has a registry value" and "gets the scale" can never disagree.
            if (!EnemyBalance.TryGetEnemyExpertHp(npc.type, out _))
            {
                return 1f;
            }

            return CurrentLifeScale;
        }

        /// <summary>Include boss-owned NPCs such as The Machine's arms and Death's scythe, even when they have their own life.</summary>
        internal static bool IsBossSource(NPC attacker)
        {
            if (attacker.boss || NPCID.Sets.ShouldBeCountedAsBoss[attacker.type])
            {
                return true;
            }

            // Eater segments can split into independent worms without a realLife link.
            if (attacker.type is NPCID.EaterofWorldsHead or NPCID.EaterofWorldsBody or NPCID.EaterofWorldsTail)
            {
                return true;
            }

            int headIndex = attacker.realLife;
            if (headIndex >= 0 && headIndex < Main.maxNPCs && Main.npc[headIndex].boss)
            {
                return true;
            }

            return attacker.TryGetGlobalNPC(out tsorcRevampGlobalNPC combat) && combat.SpawnedByBoss;
        }

        /// <summary>Classify the actual hit so unrelated enemies in a boss arena keep their own progression.</summary>
        internal static bool IsBossSource(PlayerDeathReason source)
        {
            int npcIndex = source.SourceNPCIndex;
            if (npcIndex >= 0 && npcIndex < Main.maxNPCs)
            {
                return IsBossSource(Main.npc[npcIndex]);
            }

            int projectileIndex = source.SourceProjectileLocalIndex;
            if (projectileIndex < 0 || projectileIndex >= Main.maxProjectiles)
            {
                return false;
            }

            Projectile projectile = Main.projectile[projectileIndex];
            return projectile.TryGetGlobalProjectile(out tsorcGlobalProjectile attack) && attack.BossSource;
        }

        /// <summary>SHM replaces the Hardmode bonus for all attackers, including bosses.</summary>
        public static float DamageTakenScale(bool bossAttack)
        {
            if (tsorcRevampWorld.SuperHardMode)
            {
                return SubtleShmScale;
            }

            if (bossAttack)
            {
                return 1f;
            }

            int hardmodeDowned = Math.Min(HardmodeBossesDowned, HardmodeBossCount);
            float hardmodeBonus = HardmodeDamageTakenPerBoss * hardmodeDowned;

            return 1f + hardmodeBonus;
        }
    }

    /// <summary>
    /// The hit player's client uses synced world progress and attack ownership for contact, shots and puppet hitboxes.
    /// </summary>
    public class ProgressionScalingPlayer : ModPlayer
    {
        public override void ModifyHurt(ref Player.HurtModifiers modifiers)
        {
            // Enemy hits only. A player source is PvP or self-damage; no player, NPC or projectile is environmental (fall, lava).
            // FinalDamage is a StatModifier, so the multiplier lands before flat reductions like the Undead Talisman's.
            PlayerDeathReason damageSource = modifiers.DamageSource;
            bool isEnemyHit = damageSource != null
                && damageSource.SourcePlayerIndex == -1
                && (damageSource.SourceNPCIndex != -1 || damageSource.SourceProjectileLocalIndex != -1);

            if (!isEnemyHit)
            {
                return;
            }

            bool bossAttack = ProgressionScaling.IsBossSource(damageSource);
            modifiers.FinalDamage *= ProgressionScaling.DamageTakenScale(bossAttack);
        }
    }
}
