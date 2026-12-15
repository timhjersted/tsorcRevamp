using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.Chat;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using tsorcRevamp.UI;
using tsorcRevamp.Utilities;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Materials.Ember;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.Content.Items.Weapons.Magic.Tomes;
using tsorcRevamp.Content.Items.Weapons.Magic.Tomes.CausticMaw;
using tsorcRevamp.Content.Items.Weapons.Melee.Axes;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Items.Weapons.Melee.Halberds;
using tsorcRevamp.Content.Items.Weapons.Melee.Shortswords.SerpentsFang;
using tsorcRevamp.Content.Items.Weapons.Melee.Spears.OrnsteinSpear;
using tsorcRevamp.Content.Items.Weapons.Enemy;
using tsorcRevamp.Content.Items.Weapons.Ranged.Bows;
using tsorcRevamp.Content.Items.Weapons.Ranged.Bows.SerpentsCoil;
using tsorcRevamp.Content.Items.Weapons.Summon;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips.SerpentsTailLash;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips.UhlansSiegebow;
using tsorcRevamp.NPCs.Bosses.Birds;
using tsorcRevamp.NPCs.Bosses.Gigas;
using tsorcRevamp.NPCs.Bosses.Triad;
using tsorcRevamp.NPCs.FriendlyPuppets;
using tsorcRevamp.NPCs.Invaders;

namespace tsorcRevamp.Systems
{
    public readonly struct ReinforcementPerk
    {
        public string LocalizationKey { get; init; }
        public object[] FormatArgs { get; init; }

        public string GetText()
        {
            if (FormatArgs != null && FormatArgs.Length > 0)
            {
                return LangUtils.GetTextValue(LocalizationKey, FormatArgs);
            }

            return LangUtils.GetTextValue(LocalizationKey);
        }
    }

    public sealed class WeaponReinforcementEntry
    {
        // Radiant weapons are the Super Hardmode group: native +5, up to +10, damage only (no milestone perks). Only the tooltip badge reads this.
        public bool IsRadiant { get; init; }
        public byte NativeLevel { get; init; }
        public byte MaxLevel { get; init; }
        public int[] DamageByLevel { get; init; }
        public Dictionary<byte, ReinforcementPerk> MilestonePerks { get; init; }
    }

    public readonly struct ReinforcementCost
    {
        public int MaterialItemType { get; init; }
        public int MaterialCount { get; init; }
        public int DarkSouls { get; init; }
        public string MaterialName => Lang.GetItemNameValue(MaterialItemType);
    }

    public readonly struct BossShardDrop
    {
        public int ShardItemType { get; init; }
        public int Count { get; init; }
    }

    public sealed class ReinforcementFirstBagRule : FirstBagRule
    {
        public override bool CanDrop(DropAttemptInfo info)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return false;
            }

            return base.CanDrop(info);
        }
    }

    public sealed class ReinforcementFirstKillRule : FirstBossKillRule
    {
        public ReinforcementFirstKillRule(bool requireBoss = false) : base(requireBoss)
        {
        }

        public override bool CanDrop(DropAttemptInfo info)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return false;
            }

            return base.CanDrop(info);
        }
    }

    public sealed class ReinforcementShmFirstKillRule : IItemDropRuleCondition, IProvideItemConditionDescription
    {
        private readonly SHMFirstKillRule innerRule = new SHMFirstKillRule();

        public bool CanDrop(DropAttemptInfo info)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return false;
            }

            return innerRule.CanDrop(info);
        }

        public bool CanShowItemDropInUI()
        {
            return WeaponReinforcement.Enabled && innerRule.CanShowItemDropInUI();
        }

        public string GetConditionDescription()
        {
            return innerRule.GetConditionDescription();
        }
    }

    /// <summary>
    /// Astral Ember drop gate: the first kill of an SHM boss, once that kill is the AstralEmberFirstShmKill-th SHM boss or later.
    /// Decided at kill time, so hoarding bags changes nothing. Drop rules run on the server before the boss's OnKill adds it
    /// to NewSlain, so a missing entry means a first kill and ShmBossesDowned does not count this kill yet.
    /// </summary>
    public sealed class ReinforcementAstralEmberKillRule : IItemDropRuleCondition, IProvideItemConditionDescription
    {
        public bool CanDrop(DropAttemptInfo info)
        {
            if (!WeaponReinforcement.Enabled || !tsorcRevampWorld.SuperHardMode)
            {
                return false;
            }

            bool isFirstKill = !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(info.npc.type));

            if (!isFirstKill)
            {
                return false;
            }

            int thisKillNumber = ProgressionScaling.ShmBossesDowned + 1;
            bool unlocksAstralLevels = thisKillNumber >= WeaponReinforcement.AstralEmberFirstShmKill;

            return unlocksAstralLevels;
        }

        public bool CanShowItemDropInUI()
        {
            return WeaponReinforcement.Enabled;
        }

        public string GetConditionDescription()
        {
            return LangUtils.GetTextValue("DropRules.AstralEmberKill", WeaponReinforcement.AstralEmberFirstShmKill);
        }
    }

    /// <summary>
    /// Self-contained iconic weapon reinforcement registry, boss-cap evaluator,
    /// multi-storage material/soul consumer, boss shard drop tables, and policy API.
    /// </summary>
    public class WeaponReinforcement : ModSystem
    {
        public const byte MaxPreShmLevel = 5;
        public const byte MaxShmLevel = 10;
        public const int PaleEmberShopDarkSoulPrice = 5000;

        // SHM catch-up: +6..+8 cost Radiant Embers, +9 and +10 cost Astral Embers. Once the world cap reaches
        // RadiantEmberShopLevel the Demolitionist sells Radiant Embers, so a weapon found late can be bought up to +8 with souls.
        public const byte AstralEmberFirstLevel = 9;
        public const byte RadiantEmberShopLevel = 8;
        public const int RadiantEmberShopDarkSoulPrice = 10000;

        // Astral Embers drop from the first kill of the SHM boss that unlocks +9 and every one after it: the cap gains a level per
        // 2 SHM bosses above +5, so this is the 8th SHM boss. Two per kill, from kills 8-12 (Gwyn excluded) = 10 Astral Embers.
        public const int AstralEmberFirstShmKill = (AstralEmberFirstLevel - MaxPreShmLevel) * 2;
        public const int AstralEmberDropCount = 2;

        // Key Hardmode bosses (ProgressionScaling.HardmodeBossesDowned, 7 total) needed for each Hardmode level, indexed by level.
        // +5 needs all 7, so it arrives with Attraidies rather than before Ornstein & Smough. Read by the cap and the gate label.
        private static readonly int[] HardmodeBossesForLevel = { 0, 0, 0, 2, 4, 7 };

        private static Dictionary<int, WeaponReinforcementEntry> registry;
        private static Dictionary<int, BossShardDrop> bossBagShardDrops;
        private static Dictionary<int, BossShardDrop> bossNpcShardDrops;
        private static IItemDropRuleCondition firstBagCondition;
        private static IItemDropRuleCondition firstKillCondition;
        private static IItemDropRuleCondition shmFirstKillCondition;
        private static IItemDropRuleCondition astralEmberKillCondition;
        private static byte lastAnnouncedCap = byte.MaxValue;

        public static IItemDropRuleCondition FirstBagCondition
        {
            get
            {
                if (firstBagCondition == null)
                {
                    firstBagCondition = new ReinforcementFirstBagRule();
                }

                return firstBagCondition;
            }
        }

        public static IItemDropRuleCondition FirstKillCondition
        {
            get
            {
                if (firstKillCondition == null)
                {
                    firstKillCondition = new ReinforcementFirstKillRule(requireBoss: false);
                }

                return firstKillCondition;
            }
        }

        public static IItemDropRuleCondition ShmFirstKillCondition
        {
            get
            {
                if (shmFirstKillCondition == null)
                {
                    shmFirstKillCondition = new ReinforcementShmFirstKillRule();
                }

                return shmFirstKillCondition;
            }
        }

        public static IItemDropRuleCondition AstralEmberKillCondition
        {
            get
            {
                if (astralEmberKillCondition == null)
                {
                    astralEmberKillCondition = new ReinforcementAstralEmberKillRule();
                }

                return astralEmberKillCondition;
            }
        }

        public static bool Enabled
        {
            get
            {
                tsorcRevampGameplayConfig config = ModContent.GetInstance<tsorcRevampGameplayConfig>();
                if (config == null)
                {
                    return true;
                }

                return config.NewWeaponReinforcement;
            }
        }

        public override void PostSetupContent()
        {
            BuildRegistry();
            BuildBossShardDropRegistries();

            // Catch curve typos at load. DamageByLevel holds one entry per level from NativeLevel through MaxLevel;
            // a short or long array would otherwise be clamped silently by GetDamageForLevel and hand out the wrong damage.
            foreach (KeyValuePair<int, WeaponReinforcementEntry> registered in registry)
            {
                WeaponReinforcementEntry entry = registered.Value;
                Item sampleItem = ContentSamples.ItemsByType[registered.Key];
                int expectedLength = entry.MaxLevel - entry.NativeLevel + 1;

                if (entry.DamageByLevel.Length != expectedLength)
                {
                    throw new Exception($"WeaponReinforcement: {sampleItem.ModItem?.Name} DamageByLevel has {entry.DamageByLevel.Length} entries, "
                        + $"expected {expectedLength} (+{entry.NativeLevel} to +{entry.MaxLevel}).");
                }

                // The first entry is the native damage. SetDefaults should match it, or the weapon's damage jumps when the
                // config toggles the system (disabled mode reads Item.damage). Not fatal, so warn instead of failing the load.
                int nativeTableDamage = entry.DamageByLevel[0];

                if (sampleItem.damage != nativeTableDamage)
                {
                    Mod.Logger.Warn($"WeaponReinforcement: {sampleItem.ModItem?.Name} SetDefaults damage {sampleItem.damage} "
                        + $"does not match its native DamageByLevel entry {nativeTableDamage}.");
                }
            }
        }

        public override void Unload()
        {
            registry = null;
            bossBagShardDrops = null;
            bossNpcShardDrops = null;
            firstBagCondition = null;
            firstKillCondition = null;
            shmFirstKillCondition = null;
            lastAnnouncedCap = byte.MaxValue;
        }

        public override void OnWorldLoad()
        {
            lastAnnouncedCap = byte.MaxValue;

            // Always convert 2x2 Yellow/Pink/Blue Team Block markers on world load so raw Team Blocks never show on the map
            // (EmberVessel hides and disables itself whenever WeaponReinforcement.Enabled is false).
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                ConvertEmberVesselMarkers();
            }
        }

        private static void ConvertEmberVesselMarkers()
        {
            ushort vesselType = (ushort)ModContent.TileType<EmberVessel>();

            for (int x = 1; x < Main.maxTilesX - 2; x++)
            {
                for (int y = 1; y < Main.maxTilesY - 2; y++)
                {
                    Tile topLeft = Main.tile[x, y];
                    if (!topLeft.HasTile)
                    {
                        continue;
                    }

                    // Yellow = Pale Ember, Pink = Radiant Ember, Blue (the cyan team colour) = Astral Ember.
                    bool isYellow = topLeft.TileType == TileID.TeamBlockYellow;
                    bool isPink = topLeft.TileType == TileID.TeamBlockPink;
                    bool isBlue = topLeft.TileType == TileID.TeamBlockBlue;
                    if (!isYellow && !isPink && !isBlue)
                    {
                        continue;
                    }

                    ushort markerType = topLeft.TileType;
                    Tile topRight = Main.tile[x + 1, y];
                    Tile bottomLeft = Main.tile[x, y + 1];
                    Tile bottomRight = Main.tile[x + 1, y + 1];

                    if (!topRight.HasTile || topRight.TileType != markerType
                        || !bottomLeft.HasTile || bottomLeft.TileType != markerType
                        || !bottomRight.HasTile || bottomRight.TileType != markerType)
                    {
                        continue;
                    }

                    // Astral vessels keep Pale's frame X and move down a row in frame Y, so the claimed offset added to frame X stays free.
                    short baseFrameX = isPink ? EmberVessel.RadiantFrameOffset : EmberVessel.PaleFrameOffset;
                    short baseFrameY = isBlue ? EmberVessel.AstralFrameYOffset : (short)0;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            Tile part = Main.tile[x + dx, y + dy];
                            part.TileType = vesselType;
                            part.TileFrameX = (short)(baseFrameX + dx * 18);
                            part.TileFrameY = (short)(baseFrameY + dy * 18);
                            part.Slope = SlopeType.Solid;
                            part.IsHalfBlock = false;
                        }
                    }
                }
            }
        }

        public override void OnWorldUnload()
        {
            if (!Main.dedServ)
            {
                WeaponReinforcementUIState.Close(playSound: false, allowWorldDrop: false);
            }

            lastAnnouncedCap = byte.MaxValue;
        }

        public override void PreSaveAndQuit()
        {
            // Return any slotted weapon to inventory or Storage before player data serializes so quitting never drops or loses it.
            if (!Main.dedServ)
            {
                WeaponReinforcementUIState.Close(playSound: false, allowWorldDrop: false);
            }
        }

        public override void PostUpdateWorld()
        {
            if (!Enabled)
            {
                return;
            }

            byte currentCap = GetWorldCapLevel();

            // Seed on the first tick after world load without announcing so existing worlds never spam chat.
            if (lastAnnouncedCap == byte.MaxValue)
            {
                lastAnnouncedCap = currentCap;
                return;
            }

            if (currentCap <= lastAnnouncedCap)
            {
                return;
            }

            lastAnnouncedCap = currentCap;

            string announcementKey;
            if (currentCap == MaxPreShmLevel + 1)
            {
                announcementKey = "UI.WeaponReinforcement.CapUnlockedRadiant";
            }
            else if (currentCap == RadiantEmberShopLevel)
            {
                announcementKey = "UI.WeaponReinforcement.CapUnlockedRadiantShop";
            }
            else if (currentCap == AstralEmberFirstLevel)
            {
                announcementKey = "UI.WeaponReinforcement.CapUnlockedAstral";
            }
            else
            {
                announcementKey = "UI.WeaponReinforcement.CapUnlocked";
            }

            Color toastColor = new Color(245, 210, 118);
            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                string announcement = LangUtils.GetTextValue(announcementKey, currentCap);
                Main.NewText(announcement, toastColor);
            }
            else if (Main.netMode == NetmodeID.Server)
            {
                NetworkText announcement = NetworkText.FromKey("Mods.tsorcRevamp." + announcementKey, currentCap);
                ChatHelper.BroadcastChatMessage(announcement, toastColor);
            }
        }

        private static void BuildBossShardDropRegistries()
        {
            int paleEmber = ModContent.ItemType<PaleEmber>();
            int radiantEmber = ModContent.ItemType<RadiantEmber>();

            // Single source of truth for first-open boss bag Pale Ember / Radiant Ember rewards
            // (modeled on AssignedBossExtras; injected automatically via GlobalItem.ModifyItemLoot).
            bossBagShardDrops = new Dictionary<int, BossShardDrop>
            {
                // Pre-Hardmode boss bags from Skeletron / Ossric onward (1 Pale Ember on first open)
                [ItemID.SkeletronBossBag] = new BossShardDrop { ShardItemType = paleEmber, Count = 1 },
                [ModContent.ItemType<GravelordNitoBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 1 }, // Barrowlord Ossric
                [ModContent.ItemType<JungleWyvernBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 1 },
                [ModContent.ItemType<AncientDemonBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 1 }, // Defiled Demon
                [ItemID.WallOfFleshBossBag] = new BossShardDrop { ShardItemType = paleEmber, Count = 1 },

                // Hardmode boss bags (2 Pale Embers on first open)
                [ItemID.DestroyerBossBag] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<TheRageBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<TheSorrowBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<TheHunterBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<TheMachineBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<TriadBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<WyvernMageBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<DeathBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },
                [ModContent.ItemType<AttraidiesBag>()] = new BossShardDrop { ShardItemType = paleEmber, Count = 2 },

                // Super-Hardmode boss bags (13 SHM bosses x 2 = 26 Radiant Embers on first open)
                [ModContent.ItemType<KrakenBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<MarilithBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<LichBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<BlightBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<ChaosBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<WyvernMageShadowBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<OolacileSorcererBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<ArtoriasBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<HellkiteBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<SeathBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<WitchkingBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<DarkCloudBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.ItemType<OolacileSerpentBag>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 }
            };

            // First-kill shard drops for non-bag SHM invaders and minibosses (injected via GlobalNPC.ModifyNPCLoot).
            // Radiant Ember entries use ShmFirstKillCondition so dual-phase encounters never drop Radiant Embers pre-SHM.
            bossNpcShardDrops = new Dictionary<int, BossShardDrop>
            {
                [ModContent.NPCType<GreatRedKnight>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<AbyssalNinja>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<Caliche>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<Marik>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<SpiritOfKhaios>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<Gigas>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<IceGigas>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 },
                [ModContent.NPCType<MirrorInvader>()] = new BossShardDrop { ShardItemType = radiantEmber, Count = 2 }
            };
        }

        public static bool TryGetBossBagShardDrop(int bagItemType, out BossShardDrop drop)
        {
            if (bossBagShardDrops == null)
            {
                BuildBossShardDropRegistries();
            }

            return bossBagShardDrops.TryGetValue(bagItemType, out drop);
        }

        public static bool TryGetBossNpcShardDrop(int npcType, out BossShardDrop drop)
        {
            if (bossNpcShardDrops == null)
            {
                BuildBossShardDropRegistries();
            }

            return bossNpcShardDrops.TryGetValue(npcType, out drop);
        }

        private static void BuildRegistry()
        {
            registry = new Dictionary<int, WeaponReinforcementEntry>
            {
                [ModContent.ItemType<ArcherSpiritBell>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 24, 32, 44, 58, 74, 95, 114, 138, 166, 200, 240 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [2] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.ArcherSpiritBell.ReinforcementPerk2"
                        },
                        [ArcherSpiritBell.LeadingAimPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.ArcherSpiritBell.ReinforcementPerk3"
                        }
                    }
                },
                [ModContent.ItemType<UhlansSiegebowItem>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 22, 32, 52, 66, 95, 195, 250, 290, 335, 390, 450 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [2] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.UhlansSiegebowItem.ReinforcementPerk2"
                        }
                    }
                },
                [ModContent.ItemType<ArtemisBow>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 2,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 120, 160, 205, 445, 495, 575, 665, 770, 890 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [ArtemisBow.BracePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.ArtemisBow.ReinforcementPerk3",
                            FormatArgs = new object[] { ArtemisBow.BraceManaCost, ArtemisBow.BraceDefenseBonus, ArtemisBow.BraceArmorPenetration }
                        },
                        [ArtemisBow.SweetspotPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.ArtemisBow.ReinforcementPerk4",
                            FormatArgs = new object[] { ArtemisBow.SweetspotArmorPenetration }
                        },
                        [ArtemisBow.PiercePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.ArtemisBow.ReinforcementPerk6",
                            FormatArgs = new object[] { ArtemisBow.BonusPierceAtPlus6 }
                        }
                    }
                },
                [ModContent.ItemType<SagittariusBow>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 180, 230, 265, 310, 360, 415 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [SagittariusBow.SecondAirHangPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SagittariusBow.ReinforcementPerk6",
                            FormatArgs = new object[] { SagittariusBow.AirHangsAtPlus6 }
                        },
                        [SagittariusBow.ThirdAirHangPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SagittariusBow.ReinforcementPerk7",
                            FormatArgs = new object[] { SagittariusBow.AirHangsAtPlus7 }
                        }
                    }
                },
                [ModContent.ItemType<AncientFireAxe>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 33, 60, 96, 140, 200, 420, 535, 620, 720, 835, 965 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [AncientFireAxeForm.HellfireChargePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.AncientFireAxe.ReinforcementPerk3",
                            FormatArgs = new object[] { AncientFireAxeForm.ChargeReductionPercent }
                        }
                    }
                },
                [ModContent.ItemType<AncientFireAxeShort>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 22, 40, 66, 96, 138, 290, 370, 430, 495, 575, 665 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [AncientFireAxeForm.HellfireChargePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.AncientFireAxe.ReinforcementPerk3",
                            FormatArgs = new object[] { AncientFireAxeForm.ChargeReductionPercent }
                        }
                    }
                },
                [ModContent.ItemType<OssricsGreatsword>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 1,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 58, 92, 100, 120, 280, 320, 370, 430, 495, 570 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [OssricsGreatsword.GroundSwordPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.OssricsGreatsword.ReinforcementPerk2",
                            FormatArgs = new object[] { OssricsGreatsword.GroundSwordHitsRequired, OssricsGreatsword.GroundSwordRangeTiles }
                        },
                        [OssricsGreatsword.TripleGroundSwordPerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.OssricsGreatsword.ReinforcementPerk5",
                            FormatArgs = new object[] { OssricsGreatsword.TripleGroundSwordCount }
                        },
                        [OssricsGreatsword.AerialDancePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.OssricsGreatsword.ReinforcementPerk6",
                            FormatArgs = new object[]
                            {
                                OssricsGreatsword.AerialDanceMaxHoldSeconds,
                                OssricsGreatsword.AerialDanceManaPerSword
                            }
                        }
                    }
                },
                [ModContent.ItemType<FreezeBolt>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 1,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 32, 54, 80, 118, 230, 300, 350, 405, 470, 545 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [FreezeBolt.Tier2PerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.FreezeBolt.ReinforcementPerk4"
                        },
                        [FreezeBolt.Tier3PerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.FreezeBolt.ReinforcementPerk6"
                        }
                    }
                },
                [ModContent.ItemType<GravemawTome>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 18, 38, 64, 96, 135, 275, 360, 418, 485, 562, 652 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [GravemawTome.ShadowflamePerkLevel] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.GravemawTome.ReinforcementPerk3"
                        }
                    }
                },
                // Radiant weapons (+5..+10). The per-spell damage multipliers of the two tomes live in their controllers.
                [ModContent.ItemType<HeartOfWinter>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 95, 118, 135, 153, 174, 198 }
                },
                [ModContent.ItemType<WrathOfGold>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 95, 118, 135, 153, 174, 198 }
                },
                [ModContent.ItemType<ArtoriasGreatsword>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 330, 420, 485, 565, 655, 760 }
                },
                [ModContent.ItemType<GrandOolacileAxe>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 300, 380, 445, 515, 595, 690 }
                },
                [ModContent.ItemType<DarkrootHalberd>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { DarkrootHalberd.BaseDamage, 400, 465, 540, 625, 725 }
                },
                [ModContent.ItemType<AbyssalFang>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 250, 320, 370, 430, 495, 575 }
                },
                [ModContent.ItemType<OrnsteinSpearItem>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 230, 290, 335, 390, 450, 520 }
                },
                [ModContent.ItemType<SmoughGreatHammer>()] = new WeaponReinforcementEntry
                {
                    IsRadiant = true,
                    NativeLevel = MaxPreShmLevel,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 390, 495, 575, 665, 770, 895 }
                },
                [ModContent.ItemType<SerpentsFangItem>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 18, 32, 46, 62, 95, 215, 265, 305, 355, 410, 480 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [SerpentsFangItem.PerkTier2Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsFangItem.ReinforcementPerk2",
                            FormatArgs = new object[] { SerpentsFangItem.Tier2RushIFrameTicks / 60f }
                        },
                        [SerpentsFangItem.PerkTier3Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsFangItem.ReinforcementPerk3",
                            FormatArgs = new object[] { SerpentsFangItem.Tier3LungeStaminaCost }
                        },
                        [SerpentsFangItem.PerkTier6Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsFangItem.ReinforcementPerk6",
                            FormatArgs = new object[] { SerpentsFangItem.Tier6LungeDropletCount, SerpentsFangItem.Tier6LungeCritBonusPercent }
                        }
                    }
                },
                [ModContent.ItemType<SerpentsCoilItem>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 32, 36, 55, 80, 115, 200, 235, 255, 290, 335, 385 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [SerpentsCoilItem.PerkTier3Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsCoilItem.ReinforcementPerk3",
                            FormatArgs = new object[] { SerpentsCoilItem.Tier3SplashDropletCount }
                        },
                        [SerpentsCoilItem.PerkTier6Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsCoilItem.ReinforcementPerk6",
                            FormatArgs = new object[] { SerpentsCoilItem.Tier6VolleyInterval, SerpentsCoilItem.Tier6DropletDamagePercent }
                        }
                    }
                },
                [ModContent.ItemType<CausticMawItem>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 24, 38, 56, 66, 88, 145, 160, 185, 214, 248, 288 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [CausticMawItem.PerkTier3Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.CausticMawItem.ReinforcementPerk3",
                            FormatArgs = new object[] { CausticMawItem.Tier3PoolDurationTicks / 60f }
                        },
                        [CausticMawItem.PerkTier6Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.CausticMawItem.ReinforcementPerk6",
                            FormatArgs = new object[] { CausticMawItem.Tier6EruptionDropletCount }
                        }
                    }
                },
                [ModContent.ItemType<SerpentsTailLashItem>()] = new WeaponReinforcementEntry
                {
                    NativeLevel = 0,
                    MaxLevel = MaxShmLevel,
                    DamageByLevel = new[] { 28, 36, 46, 60, 82, 160, 180, 205, 240, 275, 310 },
                    MilestonePerks = new Dictionary<byte, ReinforcementPerk>
                    {
                        [SerpentsTailLashItem.PerkTier3Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsTailLashItem.ReinforcementPerk3",
                            FormatArgs = new object[] { SerpentsTailLashItem.Tier3SummonTagDamage, SerpentsTailLashItem.Tier3SummonTagCrit }
                        },
                        [SerpentsTailLashItem.PerkTier6Level] = new ReinforcementPerk
                        {
                            LocalizationKey = "Items.SerpentsTailLashItem.ReinforcementPerk6",
                            FormatArgs = new object[]
                            {
                                SerpentsTailLashItem.Tier6NeedleStrikeInterval,
                                SerpentsTailLashItem.Tier6NeedleDropletCount,
                                SerpentsTailLashItem.Tier6NeedleDropletPercent,
                                SerpentsTailLashItem.Tier6SummonTagDamage,
                                SerpentsTailLashItem.Tier6SummonTagCrit
                            }
                        }
                    }
                }
            };
        }

        public static bool TryGetEntry(int itemType, out WeaponReinforcementEntry entry)
        {
            if (registry == null)
            {
                BuildRegistry();
            }

            return registry.TryGetValue(itemType, out entry);
        }

        public static bool CanEverReinforce(Item item)
        {
            if (!Enabled || item == null || item.IsAir)
            {
                return false;
            }

            return TryGetEntry(item.type, out _);
        }

        public static byte GetUpgradesEarned(Item item)
        {
            if (item == null || item.IsAir)
            {
                return 0;
            }

            if (item.TryGetGlobalItem(out WeaponReinforcementGlobalItem globalItem))
            {
                return globalItem.UpgradesEarned;
            }

            return 0;
        }

        public static byte GetDisplayedLevel(Item item)
        {
            if (!TryGetEntry(item.type, out WeaponReinforcementEntry entry))
            {
                return 0;
            }

            int level = entry.NativeLevel + GetUpgradesEarned(item);
            if (level > entry.MaxLevel)
            {
                level = entry.MaxLevel;
            }

            return (byte)level;
        }

        public static int GetDamageForLevel(WeaponReinforcementEntry entry, byte displayedLevel)
        {
            // DamageByLevel starts at entry.NativeLevel so native HM/SHM weapons only list their active tiers.
            int index = displayedLevel - entry.NativeLevel;
            if (index < 0)
            {
                index = 0;
            }
            else if (index >= entry.DamageByLevel.Length)
            {
                index = entry.DamageByLevel.Length - 1;
            }

            return entry.DamageByLevel[index];
        }

        public static int GetEffectiveBaseDamage(Item item)
        {
            if (item == null || item.IsAir)
            {
                return 0;
            }

            if (!Enabled || !TryGetEntry(item.type, out WeaponReinforcementEntry entry))
            {
                return item.damage;
            }

            byte displayedLevel = GetDisplayedLevel(item);
            int levelDamage = GetDamageForLevel(entry, displayedLevel);

            // Vanilla bakes a prefix's damage bonus into Item.damage, so apply the same multiplier to the level's damage.
            // Without this a prefix only scaled the native damage and faded to nothing as the weapon levelled up.
            // The multiplier is prefixed Item.damage over the unprefixed sample; vanilla rounds Item.damage, so it is ~1% coarse.
            float prefixDamageMult = 1f;
            int unprefixedDamage = ContentSamples.ItemsByType[item.type].damage;

            if (item.prefix > 0 && unprefixedDamage > 0)
            {
                prefixDamageMult = item.damage / (float)unprefixedDamage;
            }

            int prefixedLevelDamage = (int)Math.Round(levelDamage * prefixDamageMult);
            return prefixedLevelDamage;
        }

        public static byte GetWorldCapLevel()
        {
            byte cap = 0;

            if (NPC.downedBoss3)
            {
                cap = Math.Max(cap, (byte)1);
            }

            if (Main.hardMode)
            {
                cap = Math.Max(cap, (byte)2);

                // Count only the 7 required Hardmode bosses (Rage, Sorrow, Hunter, Destroyer, Triad, Machine, Golem = Ornstein & Smough).
                // Plantera, Duke Fishron and Empress of Light are optional and excluded. Thresholds come from HardmodeBossesForLevel.
                int keyHardmodeBosses = ProgressionScaling.HardmodeBossesDowned;

                for (byte level = 3; level <= MaxPreShmLevel; level++)
                {
                    if (keyHardmodeBosses >= HardmodeBossesForLevel[level])
                    {
                        cap = Math.Max(cap, level);
                    }
                }
            }

            if (tsorcRevampWorld.SuperHardMode)
            {
                // Entering SHM guarantees at least +5; every 2 SHM bosses unlocks one Radiant step up to +10 (at 10 bosses).
                int maxShmSteps = MaxShmLevel - MaxPreShmLevel;
                int shmSteps = Math.Min(maxShmSteps, ProgressionScaling.ShmBossesDowned / 2);
                byte shmCap = (byte)(MaxPreShmLevel + shmSteps);
                cap = Math.Max(cap, shmCap);
            }

            return cap;
        }

        public static string GetGateLabelForLevel(byte targetLevel)
        {
            if (targetLevel <= 1)
            {
                return LangUtils.GetTextValue("UI.WeaponReinforcement.GateSkeletron");
            }

            if (targetLevel == 2)
            {
                return LangUtils.GetTextValue("UI.WeaponReinforcement.GateWallOfFlesh");
            }

            if (targetLevel <= MaxPreShmLevel)
            {
                if (!Main.hardMode)
                {
                    return LangUtils.GetTextValue("UI.WeaponReinforcement.GateWallOfFlesh");
                }

                int requiredHardmode = HardmodeBossesForLevel[targetLevel];
                int killedHardmode = Math.Min(requiredHardmode, ProgressionScaling.HardmodeBossesDowned);
                return LangUtils.GetTextValue("UI.WeaponReinforcement.GateHardmodeProgress", requiredHardmode, killedHardmode);
            }

            int requiredShmBosses = (targetLevel - MaxPreShmLevel) * 2;
            if (!tsorcRevampWorld.SuperHardMode)
            {
                return LangUtils.GetTextValue("UI.WeaponReinforcement.GateShmBefore", requiredShmBosses);
            }

            int killedShm = Math.Min(requiredShmBosses, ProgressionScaling.ShmBossesDowned);
            return LangUtils.GetTextValue("UI.WeaponReinforcement.GateShmProgress", requiredShmBosses, killedShm);
        }

        public static ReinforcementCost GetUpgradeCost(byte targetLevel)
        {
            if (targetLevel <= MaxPreShmLevel)
            {
                int preShmIndex = Math.Clamp(targetLevel - 1, 0, 4);
                int[] shardCounts = { 1, 1, 2, 2, 3 };
                int[] darkSouls = { 3000, 5000, 8000, 12000, 16000 };

                return new ReinforcementCost
                {
                    MaterialItemType = ModContent.ItemType<PaleEmber>(),
                    MaterialCount = shardCounts[preShmIndex],
                    DarkSouls = darkSouls[preShmIndex]
                };
            }

            // +6..+10: Radiant Embers 1, 1, 2 for +6..+8, then Astral Embers 1, 2 for +9 and +10 (from AstralEmberFirstLevel).
            int shmIndex = Math.Clamp(targetLevel - MaxPreShmLevel - 1, 0, 4);
            int[] shmEmberCounts = { 1, 1, 2, 1, 2 };
            int[] shmSouls = { 20000, 25000, 30000, 35000, 50000 };

            int emberItemType = ModContent.ItemType<RadiantEmber>();

            if (targetLevel >= AstralEmberFirstLevel)
            {
                emberItemType = ModContent.ItemType<AstralEmber>();
            }

            return new ReinforcementCost
            {
                MaterialItemType = emberItemType,
                MaterialCount = shmEmberCounts[shmIndex],
                DarkSouls = shmSouls[shmIndex]
            };
        }

        /// <summary>
        /// Counts an item type across every player container: Soul Slot (for Dark Souls),
        /// main inventory, Void Bag, Piggy Bank, Safe, and the 3,000-slot Storage box.
        /// </summary>
        public static long CountItemAcrossAllStorage(Player player, int itemType)
        {
            long total = 0;
            tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();

            if (itemType == ModContent.ItemType<DarkSoulItem>() && modPlayer.SoulSlot != null)
            {
                Item soulSlotItem = modPlayer.SoulSlot.Item;
                if (soulSlotItem != null && !soulSlotItem.IsAir && soulSlotItem.type == itemType)
                {
                    total += soulSlotItem.stack;
                }
            }

            Item[][] containers =
            {
                player.inventory,
                player.bank4.item,
                player.bank.item,
                player.bank2.item
            };

            for (int c = 0; c < containers.Length; c++)
            {
                Item[] items = containers[c];
                int limit = items.Length;
                if (c == 0 && limit > 58)
                {
                    limit = 58;
                }

                for (int i = 0; i < limit; i++)
                {
                    Item candidate = items[i];
                    if (candidate != null && !candidate.IsAir && candidate.type == itemType)
                    {
                        total += candidate.stack;
                    }
                }
            }

            for (int i = 0; i < modPlayer.StorageItems.Count; i++)
            {
                Item stored = modPlayer.StorageItems[i];
                if (stored != null && !stored.IsAir && stored.type == itemType)
                {
                    total += stored.stack;
                }
            }

            return total;
        }

        /// <summary>
        /// Deducts an exact item count across all player storage containers in priority order.
        /// Caller must verify CountItemAcrossAllStorage >= amount first for atomic transactions.
        /// </summary>
        public static void ConsumeItemAcrossAllStorage(Player player, int itemType, int amount)
        {
            int remaining = amount;
            tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();

            if (remaining > 0 && itemType == ModContent.ItemType<DarkSoulItem>() && modPlayer.SoulSlot != null)
            {
                Item soulSlotItem = modPlayer.SoulSlot.Item;
                if (soulSlotItem != null && !soulSlotItem.IsAir && soulSlotItem.type == itemType)
                {
                    int take = Math.Min(remaining, soulSlotItem.stack);
                    soulSlotItem.stack -= take;
                    remaining -= take;
                    if (soulSlotItem.stack <= 0)
                    {
                        soulSlotItem.TurnToAir();
                    }
                }
            }

            Item[][] containers =
            {
                player.inventory,
                player.bank4.item,
                player.bank.item,
                player.bank2.item
            };

            for (int c = 0; c < containers.Length && remaining > 0; c++)
            {
                Item[] items = containers[c];
                int limit = items.Length;
                if (c == 0 && limit > 58)
                {
                    limit = 58;
                }

                for (int i = 0; i < limit && remaining > 0; i++)
                {
                    Item candidate = items[i];
                    if (candidate != null && !candidate.IsAir && candidate.type == itemType)
                    {
                        int take = Math.Min(remaining, candidate.stack);
                        candidate.stack -= take;
                        remaining -= take;
                        if (candidate.stack <= 0)
                        {
                            candidate.TurnToAir();
                        }
                    }
                }
            }

            bool touchedStorage = false;
            for (int i = 0; i < modPlayer.StorageItems.Count && remaining > 0; i++)
            {
                Item stored = modPlayer.StorageItems[i];
                if (stored != null && !stored.IsAir && stored.type == itemType)
                {
                    int take = Math.Min(remaining, stored.stack);
                    stored.stack -= take;
                    remaining -= take;
                    touchedStorage = true;
                    if (stored.stack <= 0)
                    {
                        stored.TurnToAir();
                    }
                }
            }

            if (touchedStorage)
            {
                modPlayer.CompactStorage();
            }
        }

        public static bool CanReinforceNow(Player player, Item item, out string blockReason)
        {
            blockReason = string.Empty;

            if (!Enabled)
            {
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorDisabled");
                return false;
            }

            if (item == null || item.IsAir || !TryGetEntry(item.type, out WeaponReinforcementEntry entry))
            {
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorNotReinforceable");
                return false;
            }

            byte currentLevel = GetDisplayedLevel(item);
            if (currentLevel >= entry.MaxLevel)
            {
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorMaxReached");
                return false;
            }

            byte nextLevel = (byte)(currentLevel + 1);
            byte worldCap = GetWorldCapLevel();
            if (nextLevel > worldCap)
            {
                string gateLabel = GetGateLabelForLevel(nextLevel);
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorLocked", gateLabel, nextLevel);
                return false;
            }

            ReinforcementCost cost = GetUpgradeCost(nextLevel);
            long ownedMaterial = CountItemAcrossAllStorage(player, cost.MaterialItemType);
            if (ownedMaterial < cost.MaterialCount)
            {
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorNeedMaterial", cost.MaterialCount, cost.MaterialName, ownedMaterial);
                return false;
            }

            long ownedSouls = CountItemAcrossAllStorage(player, ModContent.ItemType<DarkSoulItem>());
            if (ownedSouls < cost.DarkSouls)
            {
                blockReason = LangUtils.GetTextValue("UI.WeaponReinforcement.ErrorNeedSouls", cost.DarkSouls.ToString("N0"));
                return false;
            }

            return true;
        }

        public static bool TryReinforce(Player player, Item item, out string statusMessage)
        {
            if (!CanReinforceNow(player, item, out string blockReason))
            {
                statusMessage = blockReason;
                return false;
            }

            byte nextLevel = (byte)(GetDisplayedLevel(item) + 1);
            ReinforcementCost cost = GetUpgradeCost(nextLevel);

            ConsumeItemAcrossAllStorage(player, cost.MaterialItemType, cost.MaterialCount);
            ConsumeItemAcrossAllStorage(player, ModContent.ItemType<DarkSoulItem>(), cost.DarkSouls);

            WeaponReinforcementGlobalItem globalItem = item.GetGlobalItem<WeaponReinforcementGlobalItem>();
            globalItem.UpgradesEarned++;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item37, player.Center);
                PopupText.NewText(PopupTextContext.ItemReforge, item, item.stack, true, false);
            }

            statusMessage = LangUtils.GetTextValue("UI.WeaponReinforcement.ReinforcedSuccess", nextLevel);
            return true;
        }
    }

    /// <summary>
    /// Stores per-instance earned reinforcement upgrades on eligible iconic weapons,
    /// persists across saves/net/reforges, applies band damage, and updates tooltips.
    /// </summary>
    public class WeaponReinforcementGlobalItem : GlobalItem
    {
        public byte UpgradesEarned;

        // Carries the level across a reforge. Must be static: vanilla's reforge calls ResetPrefix -> Refresh, which re-runs
        // SetDefaults and swaps in a fresh GlobalItem instance, so an instance field read in PostReforge is always 0.
        // Reforging is a local, single-item UI action, so one shared slot is enough.
        private static byte pendingReforgeUpgrades;

        public override bool InstancePerEntity => true;

        // Only registered iconic weapons carry upgrade data, so every other item skips the save tag and the per-item net byte.
        // Type-only check, so it is valid before SetDefaults (lateInstantiation false). TryGetEntry builds the registry on demand.
        public override bool AppliesToEntity(Item entity, bool lateInstantiation)
        {
            return WeaponReinforcement.TryGetEntry(entity.type, out _);
        }

        public override GlobalItem Clone(Item from, Item to)
        {
            WeaponReinforcementGlobalItem clone = (WeaponReinforcementGlobalItem)base.Clone(from, to);
            clone.UpgradesEarned = UpgradesEarned;
            return clone;
        }

        public override void PreReforge(Item item)
        {
            pendingReforgeUpgrades = UpgradesEarned;
        }

        public override void PostReforge(Item item)
        {
            UpgradesEarned = pendingReforgeUpgrades;
            pendingReforgeUpgrades = 0;
        }

        public override void SaveData(Item item, TagCompound tag)
        {
            if (UpgradesEarned > 0)
            {
                tag["WeaponReinforcementUpgrades"] = UpgradesEarned;
            }
        }

        public override void LoadData(Item item, TagCompound tag)
        {
            if (tag.ContainsKey("WeaponReinforcementUpgrades"))
            {
                UpgradesEarned = tag.GetByte("WeaponReinforcementUpgrades");
            }
        }

        public override void NetSend(Item item, BinaryWriter writer)
        {
            writer.Write(UpgradesEarned);
        }

        public override void NetReceive(Item item, BinaryReader reader)
        {
            UpgradesEarned = reader.ReadByte();
        }

        public override void ModifyWeaponDamage(Item item, Player player, ref StatModifier damage)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return;
            }

            // Move the weapon from its (prefixed) Item.damage to its prefixed level damage. Base is added before the
            // class/generic % multipliers, so those still scale the whole figure. The table is authoritative, so this
            // also corrects a SetDefaults damage that drifted from the native entry.
            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(item);
            int damageDifference = effectiveBaseDamage - item.damage;

            if (damageDifference != 0)
            {
                damage.Base += damageDifference;
            }
        }

        public override void ModifyTooltips(Item item, List<TooltipLine> tooltips)
        {
            if (!WeaponReinforcement.Enabled || !WeaponReinforcement.TryGetEntry(item.type, out WeaponReinforcementEntry entry))
            {
                return;
            }

            byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(item);

            if (displayedLevel > 0)
            {
                TooltipLine nameLine = tooltips.Find(line => line.Mod == "Terraria" && line.Name == "ItemName");
                if (nameLine != null)
                {
                    nameLine.Text = nameLine.Text + " +" + displayedLevel;
                }
            }

            string badgeKey = "UI.WeaponReinforcement.TooltipBadge";

            if (entry.IsRadiant)
            {
                badgeKey = "UI.WeaponReinforcement.RadiantBadge";
            }

            string badgeText = LangUtils.GetTextValue(badgeKey, displayedLevel, entry.MaxLevel);
            tooltips.Add(new TooltipLine(Mod, "ReinforcementBadge", badgeText));

            if (entry.MilestonePerks != null)
            {
                Color activePerkColor = new Color(0x90, 0xf0, 0xa0);
                Color lockedPerkColor = new Color(0xa0, 0x9a, 0x92);

                foreach (KeyValuePair<byte, ReinforcementPerk> perk in entry.MilestonePerks)
                {
                    string perkText = perk.Value.GetText();
                    bool isActive = displayedLevel >= perk.Key;
                    string localizationKey = isActive
                        ? "UI.WeaponReinforcement.TooltipPerkActive"
                        : "UI.WeaponReinforcement.TooltipPerkLocked";
                    Color perkColor = isActive ? activePerkColor : lockedPerkColor;

                    // Split multiline perk text into individual TooltipLines colored via OverrideColor
                    // because Terraria's [c/HEX:...] chat tags break across newlines.
                    string formattedPerk = LangUtils.GetTextValue(localizationKey, perk.Key, perkText);
                    string[] perkLines = formattedPerk.Replace("\r\n", "\n").Split('\n');

                    for (int i = 0; i < perkLines.Length; i++)
                    {
                        string lineName = "ReinforcementPerk" + perk.Key + "_" + i;
                        TooltipLine line = new TooltipLine(Mod, lineName, perkLines[i])
                        {
                            OverrideColor = perkColor
                        };
                        tooltips.Add(line);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Injects first-open Pale / Radiant Ember rewards into boss bags from WeaponReinforcement's central registry.
    /// Kept apart from WeaponReinforcementGlobalItem, which only attaches to iconic weapons.
    /// </summary>
    public class WeaponReinforcementBossBagLoot : GlobalItem
    {
        public override void ModifyItemLoot(Item item, ItemLoot itemLoot)
        {
            if (WeaponReinforcement.TryGetBossBagShardDrop(item.type, out BossShardDrop drop))
            {
                itemLoot.Add(ItemDropRule.ByCondition(
                    WeaponReinforcement.FirstBagCondition,
                    drop.ShardItemType,
                    1,
                    drop.Count,
                    drop.Count));
            }
        }
    }

    /// <summary>
    /// Injects first-kill Pale / Radiant Ember drops for non-bag invaders and minibosses
    /// from WeaponReinforcement's central registry, and adds post-Attraidies Pale Ember stock to the Demolitionist.
    /// </summary>
    public class WeaponReinforcementGlobalNPC : GlobalNPC
    {
        public override void ModifyShop(NPCShop shop)
        {
            if (shop.NpcType != NPCID.Demolitionist)
            {
                return;
            }

            Item paleEmberShopItem = new Item(ModContent.ItemType<PaleEmber>())
            {
                shopCustomPrice = WeaponReinforcement.PaleEmberShopDarkSoulPrice,
                shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
            };

            // Sell Pale Embers once Attraidies is defeated (SuperHardMode active) so players can catch up pre-SHM iconics to +5.
            Condition shmReinforcementCondition = new Condition(
                "",
                () => WeaponReinforcement.Enabled && tsorcRevampWorld.SuperHardMode);

            shop.Add(paleEmberShopItem, shmReinforcementCondition);

            // Sell Radiant Embers once the world cap reaches +8, so an SHM weapon found late can be bought up to +8 with souls.
            // +9 and +10 still need Astral Embers from boss kills.
            Item radiantEmberShopItem = new Item(ModContent.ItemType<RadiantEmber>())
            {
                shopCustomPrice = WeaponReinforcement.RadiantEmberShopDarkSoulPrice,
                shopSpecialCurrency = tsorcRevamp.DarkSoulCustomCurrencyId
            };

            Condition radiantShopCondition = new Condition(
                "",
                () => WeaponReinforcement.Enabled && WeaponReinforcement.GetWorldCapLevel() >= WeaponReinforcement.RadiantEmberShopLevel);

            shop.Add(radiantEmberShopItem, radiantShopCondition);
        }

        public override void ModifyNPCLoot(NPC npc, NPCLoot npcLoot)
        {
            if (WeaponReinforcement.TryGetBossNpcShardDrop(npc.type, out BossShardDrop drop))
            {
                IItemDropRuleCondition killCondition = WeaponReinforcement.FirstKillCondition;
                int radiantEmberType = ModContent.ItemType<RadiantEmber>();

                if (drop.ShardItemType == radiantEmberType)
                {
                    killCondition = WeaponReinforcement.ShmFirstKillCondition;
                }

                npcLoot.Add(ItemDropRule.ByCondition(
                    killCondition,
                    drop.ShardItemType,
                    1,
                    drop.Count,
                    drop.Count));
            }

            // Astral Embers: the twelve SHM bosses (not Gwyn, who ends the game) drop them on their first kill once that kill
            // unlocks +9 or later. GetShmBossTypes lists the twelve first and Gwyn last, so an index under ShmBossCount is one of the twelve.
            int[] shmBossTypes = ProgressionScaling.GetShmBossTypes();
            int shmBossIndex = Array.IndexOf(shmBossTypes, npc.type);
            bool dropsAstralEmbers = shmBossIndex >= 0 && shmBossIndex < ProgressionScaling.ShmBossCount;

            if (dropsAstralEmbers)
            {
                npcLoot.Add(ItemDropRule.ByCondition(
                    WeaponReinforcement.AstralEmberKillCondition,
                    ModContent.ItemType<AstralEmber>(),
                    1,
                    WeaponReinforcement.AstralEmberDropCount,
                    WeaponReinforcement.AstralEmberDropCount));
            }
        }
    }

    /// <summary>
    /// Testing slash command: /reinforce bumps the held iconic weapon up by +1 (bypassing caps and costs),
    /// or /reinforce &lt;level&gt; sets it directly to a specific tier (/reinforce 0 resets to native level; /reinforce -1 steps down).
    /// </summary>
    public class WeaponReinforcementCommand : ModCommand
    {
        public override CommandType Type => CommandType.Chat;

        public override string Command => "reinforce";

        public override string Usage => "/reinforce [level | -1]";

        public override string Description => "Bumps the currently held iconic weapon up by +1 (or sets it to a target level) for testing.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (!WeaponReinforcement.Enabled)
            {
                caller.Reply("Weapon Reinforcement is disabled in config.", Color.OrangeRed);
                return;
            }

            Player player = caller.Player;
            Item heldItem = player.HeldItem;

            if (heldItem == null || heldItem.IsAir || !WeaponReinforcement.TryGetEntry(heldItem.type, out WeaponReinforcementEntry entry))
            {
                caller.Reply("Hold a reinforceable iconic weapon first.", Color.OrangeRed);
                return;
            }

            byte currentLevel = WeaponReinforcement.GetDisplayedLevel(heldItem);
            int targetLevel = currentLevel + 1;

            if (args.Length > 0)
            {
                if (!int.TryParse(args[0], out int parsed))
                {
                    caller.Reply("Usage: /reinforce [level | -1]", Color.OrangeRed);
                    return;
                }

                if (parsed == -1)
                {
                    targetLevel = currentLevel - 1;
                }
                else
                {
                    targetLevel = parsed;
                }
            }

            targetLevel = Math.Clamp(targetLevel, entry.NativeLevel, entry.MaxLevel);
            byte newUpgradesEarned = (byte)(targetLevel - entry.NativeLevel);

            WeaponReinforcementGlobalItem globalItem = heldItem.GetGlobalItem<WeaponReinforcementGlobalItem>();
            globalItem.UpgradesEarned = newUpgradesEarned;

            if (Main.netMode == NetmodeID.MultiplayerClient && player.selectedItem != 58)
            {
                NetMessage.SendData(MessageID.SyncEquipment, -1, -1, null, player.whoAmI, player.selectedItem);
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item37, player.Center);
            }

            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(heldItem);
            caller.Reply($"{heldItem.Name} set to +{targetLevel} (base damage {effectiveBaseDamage}).", new Color(245, 210, 118));
        }
    }
}
