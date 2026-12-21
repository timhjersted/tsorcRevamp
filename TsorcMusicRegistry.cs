using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp
{
    public enum MusicWorldScope
    {
        Any,
        Adventure,
        Remix,
        // The 2400-tall expanded adventure map only.
        ExpandedAdventure,
        // Remix worlds where the remix music pack (tsorcXelvaaMusic) is NOT loaded. The pack runs its own zones;
        // these rules stand in for them with tsorcMusic tracks when only the main pack is installed.
        RemixWithoutRemixMusic
    }

    public sealed class TsorcMusicRegistry : ModSceneEffect
    {
        private enum RuleKind
        {
            Biome,
            Area,
            Event
        }

        private sealed class TrackAssignment
        {
            public readonly string MainTrack;
            public readonly string RemixTrack;
            public readonly int Fallback;
            public readonly SceneEffectPriority Priority;
            // Optional: picks the main track path at runtime instead of MainTrack (Catacombs' random roll).
            public readonly Func<string> MainTrackSelector;

            public TrackAssignment(string mainTrack, string remixTrack, int fallback, SceneEffectPriority priority, Func<string> mainTrackSelector = null)
            {
                MainTrack = mainTrack;
                RemixTrack = remixTrack;
                Fallback = fallback;
                Priority = priority;
                MainTrackSelector = mainTrackSelector;
            }
        }

        private sealed class ConditionalRule
        {
            public readonly Func<Player, bool> Condition;
            public readonly TrackAssignment Assignment;
            public readonly MusicWorldScope Scope;
            public readonly RuleKind Kind;

            public ConditionalRule(Func<Player, bool> condition, TrackAssignment assignment, MusicWorldScope scope, RuleKind kind)
            {
                Condition = condition;
                Assignment = assignment;
                Scope = scope;
                Kind = kind;
            }
        }

        private static readonly Dictionary<int, TrackAssignment> Assignments = new();
        private static readonly Dictionary<string, TrackAssignment> DynamicEventAssignments = new(StringComparer.Ordinal);
        private static readonly List<ConditionalRule> ConditionalRules = new();
        // 200-tile encounter radius keeps dynamic event music local to players fighting that event.
        private const float DynamicEventMusicRangeSquared = 3200f * 3200f;
        private static readonly Rectangle ForgottenCityEntrance = new Rectangle(4340, 1335, 560, 155);
        private static readonly Rectangle ForgottenCityDistrict = new Rectangle(4080, 1450, 1140, 375);
        // Native 2400-tile map coordinates from the reviewed 1.5.07 outline.
        // Keep the chasm, Fire Temple, arena above and eastern vertical cavern outside these bounds.
        private static readonly Rectangle ArtoriasWestRuins = new Rectangle(4245, 2008, 587, 222);
        private static readonly Rectangle ArtoriasEastRuins = new Rectangle(4862, 2000, 1283, 220);
        // Native 2400-tile map coordinates from 1.6.38 for Gwyn's Castle in the sky above the desert.
        // Ends along the bottom cloud shelf wire (Y = 678) so the desert arch below keeps desert music.
        private static readonly Rectangle GwynCastle = new Rectangle(1587, 0, 1045, 680);
        // Native 2400-tile map coordinates from 1.6.51 for the upper-right sky (shadow cube, sky islands,
        // Khaios arena) plus the shifted Wyvern Mage Fortress directly below (legacy Y 90..608 -> +200).
        // Ends at Y = 410 on the right side so the Frozen Ocean island below (Y >= 567) keeps its own track.
        private static readonly Rectangle WyvernMageFortressSky = new Rectangle(6290, 0, 2110, 410);
        private static readonly Rectangle WyvernMageFortressLower = new Rectangle(6300, 410, 1085, 398);
        // Native 2400-tile map coordinates from 1.7.00 for the ash volcano in the western desert, left of the
        // Tower of Attraidies. Stepped bands follow the cone from its spires (Y 540) down to the desert floor (Y 1060).
        private static readonly Rectangle[] WesternDesertVolcano =
        {
            new Rectangle(995, 540, 65, 50),
            new Rectangle(970, 590, 130, 50),
            new Rectangle(940, 640, 175, 40),
            new Rectangle(910, 680, 260, 40),
            new Rectangle(900, 720, 295, 70),
            new Rectangle(860, 790, 315, 120),
            new Rectangle(835, 910, 360, 70),
            new Rectangle(800, 980, 440, 50),
            new Rectangle(775, 1030, 465, 30),
            // The enclosed floating-island cavern above the volcano: inside only, from the upper island's underside
            // (Y 195) to the crystal floor (Y 400), between the slanted branch frame on the left and the wall at X 1215.
            new Rectangle(735, 195, 470, 45),
            new Rectangle(690, 240, 520, 20),
            new Rectangle(645, 260, 565, 20),
            new Rectangle(615, 280, 590, 20),
            new Rectangle(600, 300, 610, 20),
            new Rectangle(585, 320, 630, 30),
            new Rectangle(580, 350, 635, 51)
        };
        private static readonly Point[] ArtoriasEastCeiling =
        {
            new Point(4862, 2039),
            new Point(4886, 2030),
            new Point(4910, 2029),
            new Point(4918, 2023),
            new Point(4934, 2023),
            new Point(4958, 2028),
            new Point(4966, 2025),
            new Point(5030, 2025),
            new Point(5046, 2028),
            new Point(5054, 2034),
            new Point(5062, 2037),
            new Point(5070, 2035),
            new Point(5094, 2035),
            new Point(5110, 2053),
            new Point(5118, 2053),
            new Point(5126, 2052),
            new Point(5134, 2045),
            new Point(5158, 2042),
            new Point(5174, 2043),
            new Point(5182, 2038),
            new Point(5198, 2036),
            new Point(5206, 2027),
            new Point(5214, 2027),
            new Point(5222, 2028),
            new Point(5230, 2034),
            new Point(5262, 2034),
            new Point(5270, 2044),
            new Point(5278, 2040),
            new Point(5286, 2039),
            new Point(5318, 2039),
            new Point(5326, 2045),
            new Point(5350, 2036),
            new Point(5382, 2037),
            new Point(5398, 2035),
            new Point(5414, 2037),
            new Point(5446, 2035),
            new Point(5478, 2043),
            new Point(5486, 2040),
            new Point(5494, 2040),
            new Point(5502, 2045),
            new Point(5510, 2043),
            new Point(5550, 2045),
            new Point(5582, 2051),
            new Point(5598, 2052),
            new Point(5614, 2051),
            new Point(5630, 2047),
            new Point(5638, 2047),
            new Point(5646, 2051),
            new Point(5654, 2048),
            new Point(5662, 2042),
            new Point(5694, 2031),
            new Point(5710, 2031),
            new Point(5734, 2028),
            new Point(5758, 2029),
            new Point(5782, 2024),
            new Point(5790, 2020),
            new Point(5822, 2020),
            new Point(5830, 2022),
            new Point(5846, 2033),
            new Point(5894, 2027),
            new Point(5950, 2034),
            new Point(5974, 2042),
            new Point(5998, 2043),
            new Point(6006, 2046),
            new Point(6014, 2046),
            new Point(6030, 2058),
            new Point(6038, 2059),
            new Point(6062, 2060),
            new Point(6078, 2050),
            new Point(6086, 2047),
            new Point(6110, 2047),
            new Point(6118, 2058),
            new Point(6126, 2092),
            new Point(6142, 2094),
            new Point(6145, 2144)
        };
        // Dark Tower spike ring, native 2400-tile coordinates read from the 1.6.90 map: the extent of the oval of
        // Shadow-painted Spikes around the top of the tower. The inside test never scans past these bounds.
        private const int DarkTowerRingLeft = 1205;
        private const int DarkTowerRingRight = 1604;
        private const int DarkTowerRingTop = 171;
        private const int DarkTowerRingBottom = 836;
        // Legacy-space rectangles with no ceiling (the sky temple islands) use this as their top edge, so the
        // rows the expanded map inserted above legacy Y 0 still count as inside.
        private const int OpenSkyTop = -1000;
        // Catacombs of the Deep roll between Catacombs and Tomb; see SelectCatacombsTrack.
        private static bool catacombsRolledTomb;
        private static bool catacombsTrackWasPlaying;
        private static ulong catacombsLastPickTick = ulong.MaxValue;
        private static ulong cachedTick = ulong.MaxValue;
        private static TrackAssignment cachedAssignment;
        private static int cachedMusic = -1;
        private static string cachedDebugDescription;

        public override int Music
        {
            get
            {
                RefreshSelection();
                return cachedMusic;
            }
        }

        public override SceneEffectPriority Priority
        {
            get
            {
                RefreshSelection();
                return cachedAssignment?.Priority ?? SceneEffectPriority.None;
            }
        }

        public override bool IsSceneEffectActive(Player player)
        {
            RefreshSelection();
            return cachedAssignment != null;
        }

        internal static void Populate()
        {
            Assignments.Clear();
            DynamicEventAssignments.Clear();
            ConditionalRules.Clear();

            // ----- Red Cloud areas on the expanded map (moved here from tsorcMusic) -----
            // Rectangles are the music pack's original legacy coordinates; RegisterZoneMusic tests them against the
            // player's legacy-space tile, so they land where the legacy map had them. Registered first: the areas
            // further down replace them where they overlap, and later entries in this block replace earlier ones.
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "Desert", null, LegacyBounds(1737, 1909, 715, 857));
            // Western Ocean (Nora Sea), from the volcano mouth to the far left, edge of space down to the overworld edge.
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "Ocean", null, LegacyBounds(1, 946, 90, 874));

            // Village, plus any "town" of 3+ NPCs. The second rectangle covers the village's lower streets.
            Rectangle[] villageZones =
            {
                LegacyBounds(3999, 4393, 600, 742),
                LegacyBounds(4053, 4255, 600, 765)
            };
            RegisterAreaMusic(player => Main.dayTime && !Main.hardMode && (player.townNPCs > 2 || IsInAnyLegacyZone(player, villageZones)),
                mainTrack: "VillageDay", scope: MusicWorldScope.ExpandedAdventure);
            RegisterAreaMusic(player => Main.dayTime && Main.hardMode && (player.townNPCs > 2 || IsInAnyLegacyZone(player, villageZones)),
                mainTrack: "RoundtableHold", scope: MusicWorldScope.ExpandedAdventure);
            RegisterAreaMusic(player => !Main.dayTime && Main.hardMode && (player.townNPCs > 2 || IsInAnyLegacyZone(player, villageZones)),
                mainTrack: "VillageNight", scope: MusicWorldScope.ExpandedAdventure);
            RegisterAreaMusic(player => !Main.dayTime && !Main.hardMode && (player.townNPCs > 2 || IsInAnyLegacyZone(player, villageZones)),
                mainTrack: "FirelinkShrine", scope: MusicWorldScope.ExpandedAdventure);

            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "JungleVillage", null, LegacyBounds(5805, 5980, 740, 900));
            // Sky Temple islands: Empress arena, Attraidies area and Vortex island, Wise Man island, far-left island.
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "SkyTemple", null,
                LegacyBounds(1421, 4973, OpenSkyTop, 470),
                LegacyBounds(1200, 2491, OpenSkyTop, 430),
                LegacyBounds(44, 1015, OpenSkyTop, 580));

            // Molten Sky Temple: hardmode, deep-map sky-temple walls (legacy Y 1685 = below the old underworld line).
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTempleWall = wallType == WallID.PinkDungeonSlabUnsafe || wallType == WallID.StarlitHeavenWallpaper;
                return Main.hardMode && isTempleWall && LegacyPlayerTile(player).Y > 1685;
            }, mainTrack: "SkyTemple", scope: MusicWorldScope.ExpandedAdventure);
            // Water Temple: hardmode green dungeon walls and ice walls.
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTempleWall = wallType == WallID.GreenDungeonTileUnsafe || wallType == WallID.GreenDungeonSlabUnsafe || wallType == WallID.IceUnsafe;
                return Main.hardMode && isTempleWall;
            }, mainTrack: "WaterTemple", scope: MusicWorldScope.ExpandedAdventure);
            // Shadow Temple: hardmode pink dungeon or crystal walls.
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTempleWall = wallType == WallID.PinkDungeonUnsafe || wallType == WallID.Crystal;
                return Main.hardMode && isTempleWall;
            }, mainTrack: "Dungeon", scope: MusicWorldScope.ExpandedAdventure);
            // Catacombs of the Deep: pink dungeon tile walls. Plays Catacombs, or Tomb one time in three.
            RegisterAreaMusic(player => PlayerWallType(player) == WallID.PinkDungeonTileUnsafe,
                mainTrack: "Catacombs", mainTrackSelector: SelectCatacombsTrack, scope: MusicWorldScope.ExpandedAdventure);

            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "Ending", null,
                LegacyBounds(5665, 6025, 1600, 1805),
                LegacyBounds(6000, 6123, 1671, 1800));
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "OldOnesTree", null, LegacyBounds(2535, 2850, 1055, 1550));
            // Tower of Attraidies: the tower shaft, then the spike ring around its top (native coordinates).
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "DarkTower", null, LegacyBounds(1310, 1460, 354, 1076));
            RegisterAreaMusic(IsInsideDarkTowerRing, mainTrack: "DarkTower", scope: MusicWorldScope.ExpandedAdventure);
            // Western desert volcano (native coordinates). Registered after the Western Ocean and Sky Temple rectangles,
            // which overlap its left side and peak, so the mountain keeps its own track.
            RegisterAreaMusic(IsInWesternDesertVolcano, mainTrack: "MtGelmir", scope: MusicWorldScope.ExpandedAdventure);

            // Lihzahrd Temple walls, until the Golem shows up. tsorcMusic plays the same track for the temple in any
            // world; this copy keeps the temple above the Red Cloud areas registered before it.
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTempleWall = wallType == WallID.LihzahrdBrickUnsafe || wallType == WallID.DiscWall;
                return isTempleWall && !NPC.AnyNPCs(NPCID.Golem);
            }, mainTrack: "UndergroundDesert", scope: MusicWorldScope.ExpandedAdventure);
            // Tomb of Gwyn: obsidian / titanstone walls underground, above legacy Y 1700 (the Witchlands below).
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTombWall = wallType == WallID.ObsidianBrickUnsafe || wallType == WallID.TitanstoneBlock;
                bool isUnderground = !player.ZoneUnderworldHeight && !player.ZoneOverworldHeight;
                return isTombWall && isUnderground && LegacyPlayerTile(player).Y < 1700;
            }, mainTrack: "Ending", scope: MusicWorldScope.ExpandedAdventure);
            // Witchlands: titanstone walls from legacy Y 1700 down, or anywhere in the underworld between X 2629 and 3354.
            RegisterAreaMusic(player =>
            {
                Point legacyTile = LegacyPlayerTile(player);
                bool deepTitanstoneWall = legacyTile.Y >= 1700 && PlayerWallType(player) == WallID.TitanstoneBlock;
                bool inWitchlandsUnderworld = player.ZoneUnderworldHeight && legacyTile.X >= 2629 && legacyTile.X <= 3354;
                return deepTitanstoneWall || inWitchlandsUnderworld;
            }, mainTrack: "Witchlands", scope: MusicWorldScope.ExpandedAdventure);

            Rectangle[] frozenOceanZone = { LegacyBounds(7600, 8370, 567, 1170) };
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "UndergroundHallow", player => !Main.dayTime, frozenOceanZone);
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "Snow", player => Main.dayTime, frozenOceanZone);
            // Burnt Village stays quiet until Eye of Cthulhu, the Eater of Worlds / Brain and Skeletron are all down.
            Rectangle burntVillage = LegacyBounds(4773, 4955, 823, 883);
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "Night", player => !NPC.downedBoss1 || !NPC.downedBoss2 || !NPC.downedBoss3,
                burntVillage);
            // Start of the game: until Eye of Cthulhu or the Vessel of Souls is defeated, the Burnt Village plays NorthrendTransport.
            // Registered after the rule above so it replaces it there.
            RegisterZoneMusic(MusicWorldScope.ExpandedAdventure, "NorthrendTransport",
                player => !NPC.downedBoss1 && (tsorcRevampWorld.NewSlain == null ||
                    !tsorcRevampWorld.NewSlain.ContainsKey(new Terraria.ModLoader.Config.NPCDefinition(ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>()))),
                burntVillage);

            // ----- Remix world zones, for when the remix music pack is not installed -----
            // Copied from tsorcXelvaaMusic 2.1 (Workshop build 2026.6), in that pack's order. Where the pack's track is
            // one tsorcMusic doesn't have, the named substitute plays instead (noted as "pack: X").
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Grove", null,
                LegacyBounds(7610, 7820, 1113, 1209),
                LegacyBounds(7621, 7778, 1059, 1163));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Mountains", player => !player.ZoneRain,
                LegacyBounds(3428, 3998, 185, 724),
                LegacyBounds(3034, 3476, 317, 510),
                LegacyBounds(2976, 3116, 463, 578));
            // pack: WatcherSanctuary
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "SkyTemple", null, LegacyBounds(2718, 3366, 0, 316));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "UndergroundMushrooms", null,
                LegacyBounds(2509, 2849, 1044, 1557),
                LegacyBounds(3432, 3916, 1504, 1736));

            // Remix village, plus towns of 3+ NPCs outside the jungle, mushroom biome and beach.
            Rectangle[] remixVillageZones =
            {
                LegacyBounds(3999, 4393, 600, 742),
                LegacyBounds(4053, 4255, 600, 765)
            };
            Func<Player, bool> inRemixVillage = player =>
            {
                bool inPlainTown = player.townNPCs > 2 && !player.ZoneGlowshroom && !player.ZoneJungle && !player.ZoneBeach;
                return inPlainTown || IsInAnyLegacyZone(player, remixVillageZones);
            };
            RegisterAreaMusic(player => inRemixVillage(player) && !player.ZoneRain && Main.dayTime && !Main.hardMode,
                mainTrack: "VillageDay", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterAreaMusic(player => inRemixVillage(player) && !player.ZoneRain && Main.dayTime && Main.hardMode,
                mainTrack: "RoundtableHold", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterAreaMusic(player => inRemixVillage(player) && !player.ZoneRain && !Main.dayTime && Main.hardMode,
                mainTrack: "FirelinkShrine", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterAreaMusic(player => inRemixVillage(player) && !player.ZoneRain && !Main.dayTime && !Main.hardMode,
                mainTrack: "VillageNight", scope: MusicWorldScope.RemixWithoutRemixMusic);
            // pack: TownRain / TownRainHardmode
            RegisterAreaMusic(player => inRemixVillage(player) && player.ZoneRain,
                mainTrack: "Rain", scope: MusicWorldScope.RemixWithoutRemixMusic);

            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "WyvernMageFortress", player => !player.ZoneCrimson,
                LegacyBounds(6336, 7385, 90, 608));
            // pack: WyvernMagePrison (the crimson meteor on the surface, and the prison itself)
            RegisterAreaMusic(player => player.ZoneMeteor && player.ZoneCrimson && !player.ZoneDirtLayerHeight && !player.ZoneRockLayerHeight,
                mainTrack: "WyvernMageFortress", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "WyvernMageFortress", null, LegacyBounds(6314, 6625, 52, 306));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "JungleVillage", null, LegacyBounds(5588, 5814, 719, 878));
            // Wall 13 / 341 below Y 1685 in hardmode.
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isTempleWall = wallType == 13 || wallType == 341;
                return Main.hardMode && isTempleWall && LegacyPlayerTile(player).Y > 1685;
            }, mainTrack: "MoltenTemple", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "SkyTemple", null, LegacyBounds(4024, 5045, 274, 488));
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                return Main.hardMode && (wallType == 98 || wallType == 99);
            }, mainTrack: "WaterTemple", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "WaterTemple", null,
                LegacyBounds(4982, 5201, 1008, 1177),
                LegacyBounds(4755, 5041, 1061, 1341));
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                return Main.hardMode && (wallType == 9 || wallType == 186);
            }, mainTrack: "Dungeon", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterAreaMusic(player => PlayerWallType(player) == 96,
                mainTrack: "Tomb", scope: MusicWorldScope.RemixWithoutRemixMusic);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Tomb", null,
                LegacyBounds(2869, 3292, 1372, 1613),
                LegacyBounds(2889, 2976, 1148, 1241),
                LegacyBounds(2883, 3079, 1201, 1438),
                LegacyBounds(2903, 3077, 1312, 1380),
                LegacyBounds(3087, 3370, 1543, 1798));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Undergrowth", player => Main.hardMode && player.ZoneJungle && !player.ZoneDungeon,
                LegacyBounds(5371, 5989, 1469, 1817),
                LegacyBounds(5971, 6150, 1421, 1668));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Undergrowth", player => Main.hardMode,
                LegacyBounds(5665, 6025, 1600, 1805),
                LegacyBounds(6000, 6123, 1671, 1800));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "OldOnesTree", player => Main.hardMode,
                LegacyBounds(5815, 6103, 350, 976),
                LegacyBounds(5738, 6165, 358, 645));
            // pack: Reef (the western coast's underwater caves)
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Ocean", null,
                LegacyBounds(7, 811, 913, 1022),
                LegacyBounds(24, 722, 986, 1097),
                LegacyBounds(24, 375, 1049, 1322),
                LegacyBounds(7, 236, 1318, 1425),
                LegacyBounds(59, 166, 1442, 1670),
                LegacyBounds(159, 389, 1602, 1676),
                LegacyBounds(284, 408, 1674, 1722),
                LegacyBounds(408, 422, 1678, 1692),
                LegacyBounds(356, 505, 1079, 1143));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "IceCorridors", null,
                LegacyBounds(7603, 7862, 1490, 1590),
                LegacyBounds(7545, 8004, 1582, 1841),
                LegacyBounds(7166, 7690, 1706, 1955),
                LegacyBounds(8132, 8342, 1720, 1940),
                LegacyBounds(7114, 7886, 1535, 1789),
                LegacyBounds(7149, 7328, 1419, 1562));
            // pack: Foundry
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "DarkBasement", null,
                LegacyBounds(5440, 5867, 1298, 1466),
                LegacyBounds(5231, 5519, 1010, 1086),
                LegacyBounds(5191, 5459, 1043, 1227),
                LegacyBounds(5075, 5324, 1158, 1302),
                LegacyBounds(5310, 5500, 1114, 1223),
                LegacyBounds(5169, 5360, 984, 1050));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Memories", null,
                LegacyBounds(6534, 6828, 1685, 1967),
                LegacyBounds(6200, 6611, 1679, 1966),
                LegacyBounds(6141, 6709, 1641, 1803),
                LegacyBounds(6091, 6450, 1666, 1832));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "MoltenTemple", null,
                LegacyBounds(18, 1379, 1744, 1977),
                LegacyBounds(48, 427, 1643, 1884),
                LegacyBounds(409, 531, 1693, 1774));
            // pack: Alien
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Space", null, LegacyBounds(0, 395, 0, 385));
            Rectangle[] remixCorruptionZones =
            {
                LegacyBounds(2686, 2811, 658, 800),
                LegacyBounds(2443, 2774, 793, 949)
            };
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Corruption", player => Main.dayTime, remixCorruptionZones);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "CorruptionNight", player => !Main.dayTime, remixCorruptionZones);
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "Witchlands", null,
                LegacyBounds(1380, 3098, 1796, 1990),
                LegacyBounds(2675, 3040, 1724, 1824),
                LegacyBounds(2420, 3068, 1767, 1990));
            // pack: AttraidiesTemple
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "DarkTower", null, LegacyBounds(1273, 1531, 140, 383));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "DarkBasement", null,
                LegacyBounds(1355, 1454, 859, 976),
                LegacyBounds(1312, 1354, 868, 973),
                LegacyBounds(1020, 1319, 916, 982),
                LegacyBounds(984, 1070, 865, 931),
                LegacyBounds(1379, 1421, 449, 872));
            RegisterZoneMusic(MusicWorldScope.RemixWithoutRemixMusic, "SecretJungle", null,
                LegacyBounds(3739, 4019, 1276, 1450),
                LegacyBounds(3985, 4103, 1393, 1442));
            // pack: Temple (Lihzahrd walls 87 / 82 until the Golem shows up)
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                return (wallType == 87 || wallType == 82) && !NPC.AnyNPCs(NPCID.Golem);
            }, mainTrack: "UndergroundDesert", scope: MusicWorldScope.RemixWithoutRemixMusic);
            // Walls 14 / 111 underground, above Y 1500.
            RegisterAreaMusic(player =>
            {
                int wallType = PlayerWallType(player);
                bool isUnderground = !player.ZoneUnderworldHeight && !player.ZoneOverworldHeight;
                return (wallType == 14 || wallType == 111) && isUnderground && LegacyPlayerTile(player).Y < 1500;
            }, mainTrack: "Ending", scope: MusicWorldScope.RemixWithoutRemixMusic);

            RegisterAreaMusic(player => !Main.hardMode && Main.dayTime && IsInForgottenCity(player),
                mainTrack: "ForgottenCity", fallback: MusicID.Dungeon, scope: MusicWorldScope.Adventure);
            RegisterAreaMusic(player => !Main.hardMode && !Main.dayTime && IsInForgottenCity(player),
                mainTrack: "GreatUndergroundRivers", fallback: MusicID.Dungeon, scope: MusicWorldScope.Adventure);
            RegisterAreaMusic(player => !Main.hardMode && IsInForgottenCity(player),
                mainTrack: "ForgottenCity", remixTrack: "ForgottenCity", fallback: MusicID.Dungeon, scope: MusicWorldScope.Remix);
            // EternalCity stands in for the remix pack's HardmodeCity when only tsorcMusic is installed.
            RegisterAreaMusic(player => Main.hardMode && IsInForgottenCity(player),
                mainTrack: "EternalCity", remixTrack: "HardmodeCity", scope: MusicWorldScope.Remix);
            RegisterAreaMusic(player =>
            {
                if (!tsorcRevampWorld.SuperHardMode || !player.ZoneGlowshroom
                    || player.ZoneOverworldHeight || player.ZoneSkyHeight)
                {
                    return false;
                }

                // Leave vertical expansion open below the surface. This X band encloses Mushroom
                // Caverns while the height flags exclude the separate mountain mushrooms above.
                int playerTileX = player.Center.ToTileCoordinates().X;
                return playerTileX >= 3300 && playerTileX < 4200;
            }, mainTrack: "Pillars", priority: SceneEffectPriority.Environment, scope: MusicWorldScope.Adventure);
            RegisterAreaMusic(IsInArtoriasRuins, mainTrack: "Witchlands",
                priority: SceneEffectPriority.Environment, scope: MusicWorldScope.Adventure);
            // Gwyn's Castle spans across ZoneSkyHeight (Y = 407) and tsorcMusic's SkyTemple cutoff (Y = 470).
            // Registering at Environment keeps SkyTemple consistent across both keeps while still yielding to bosses and Primordial Age.
            RegisterAreaMusic(player => tsorcRevampWorld.ExpandedAdventure && GwynCastle.Contains(player.Center.ToTileCoordinates()),
                mainTrack: "SkyTemple", fallback: MusicID.SpaceDay,
                priority: SceneEffectPriority.Environment, scope: MusicWorldScope.Adventure);
            // Upper-right sky + Wyvern Mage Fortress below (2400-tall coordinates). Yields to bosses and Primordial Age.
            RegisterAreaMusic(IsInWyvernMageFortressRegion,
                mainTrack: "WyvernMageFortress",
                priority: SceneEffectPriority.Environment, scope: MusicWorldScope.Adventure);
            // Primordial world: `Tomb` above ground everywhere, and for everyone watching the transformation.
            RegisterAreaMusic(Systems.PrimordialWorldSystem.WantsTombMusic, mainTrack: "Tomb", remixTrack: "Tomb",
                fallback: MusicID.Eerie, priority: SceneEffectPriority.Event);

            // Every invader gets a pack-specific default automatically. Explicit entries
            // below are registered afterwards and therefore replace this fallback.
            //
            // ArtoriasPhantom is excluded: the NPC-encounter scan below has no priority tiebreak
            // between two active matches — whichever active NPC it finds LAST in Main.npc[] simply
            // overwrites cachedAssignment. The phantom is a companion spawned WHILE Artorias himself
            // is still alive and active, so if it had its own (generic) entry here, the fight's music
            // would flip to this default every time the phantom was out and only return to Artorias's
            // Boss6 track (registered below) once it faded, instead of playing Boss6 the whole fight.
            //
            // Only BOSS-flagged puppets (the invaders) get it. Puppets reused as regular enemies (Skeleton
            // Warrior, Adept of Seath, Dworc casters...) leave NPC.boss false and keep the area's music.
            // ContentSamples holds each NPC's SetDefaults result by PostSetupContent, where this runs.
            foreach (ModNPC npc in ModContent.GetContent<ModNPC>())
            {
                bool isBossPuppet = ContentSamples.NpcsByNetId.TryGetValue(npc.Type, out NPC sample) && sample.boss;

                if (npc is NPCs.Invaders.PuppetNPC && isBossPuppet && npc is not NPCs.Enemies.SuperHardMode.CrystalKnight
                    && npc is not NPCs.Enemies.SuperHardMode.DarkrootSentry
                    && npc is not NPCs.Enemies.GhostFighter.GhostOfTheForgottenWarrior
                    && npc is not NPCs.Enemies.GhostFighter.GhostOfTheForgottenKnight
                    && npc is not NPCs.Enemies.GhostFighter.GhostOfTheDarkmoonKnight
                    && npc is not NPCs.Bosses.SuperHardMode.ArtoriasPhantom)
                {
                    Assignments[npc.Type] = new TrackAssignment(
                        Path("SlugBattle"),
                        Path("Invader"),
                        MusicID.Boss1,
                        SceneEffectPriority.BossMedium);
                }
            }

            // Hemoglobin Shark (vanilla NPCID.GoblinShark) - rare, tough Blood Moon ocean miniboss.
            // The only vanilla-NPC entry here, so it's assigned directly rather than via Register(),
            // which looks NPCs up by name in this mod's own ModNPC registry.
            Assignments[NPCID.GoblinShark] = new TrackAssignment(Path("Invader"), Path("Invader"), MusicID.Boss1, SceneEffectPriority.BossLow);

            // Every Demon (DemonBase subclass) shares the demon fight track, including ones added later.
            foreach (ModNPC npc in ModContent.GetContent<ModNPC>())
            {
                if (npc is NPCs.Bosses.Demons.DemonBase)
                {
                    Assignments[npc.Type] = new TrackAssignment(Path("Boss15"), Path("Boss15"), MusicID.Boss2, SceneEffectPriority.BossMedium);
                }
            }

            // Invaders with their own track instead of the pack default above.
            Register("AbyssalNinja", "Boss24", null, MusicID.Boss1);
            Register("StuddedLeatherWarrior", "Boss22", null, MusicID.Boss1);

            Register("Pinwheel", "Boss18", "Boss18", MusicID.Boss2);
            Register("TheMachine", "Boss11", "Boss11", MusicID.Boss2);
            // tsorcMusic assigns this exact track to vanilla Skeletron (NPCID.SkeletronHead).
            // Keep the lookup here so the music pack remains optional and does not need an edit.
            Register("GravelordNito", "Sandstorm", null, MusicID.Boss1, SceneEffectPriority.BossHigh);
            Register("VesselOfSouls", "Boss15", "Boss15", MusicID.Boss1);
            Register("RedKnight", "Sandstorm", "Event", MusicID.Boss1, SceneEffectPriority.BossLow);
            Register("GreatRedKnight", "Boss13", "Boss13", MusicID.Boss1);
            Register("BlackKnight", "Boss15", null, MusicID.Boss1);
            Register("LeonhardPhase1", "Invader", "Invader", MusicID.Boss1);
            Register("MirrorInvader", "Boss19", "Boss19", MusicID.Boss2);
            Register("Blaidd", "Boss4", "Invader", MusicID.Boss1);
            Register("Gigas", "GoblinInvasion", "GoblinInvasion", MusicID.GoblinInvasion, SceneEffectPriority.BossLow);
            Register("IceGigas", "Boss12", "Boss12", MusicID.Boss2);
            Register("LothricBlackKnight", "Invader", null, MusicID.Boss1);
            RegisterGroup(new[] { "OolacileDemon", "AncientDemon", "DefiledDemon" }, "Boss15", "Boss15", MusicID.Boss2);
            Register("HeroofLumelia", "Boss2", "Boss2", MusicID.Boss2);
            Register("OwlFather", "Boss19", "Boss19", MusicID.Boss2);
            RegisterGroup(new[] { "Khaios", "KhaiosTransitionOrb", "SpiritOfKhaios" }, "Boss5", "Boss5", MusicID.Boss5);
            Register("DreadWraith", "Boss17", null, MusicID.Boss2);
            Register("JungleWyvernHead", "Boss10", "Boss10", MusicID.Boss2);
            // Only while provoked: RefreshSelection skips a docile or corpse serpent (NPC.boss off).
            Register("GreatSerpentHead", "Boss16", null, MusicID.Boss2);
            Register("TheRage", "Boss7", "Boss7", MusicID.Boss2);
            Register("TheSorrow", "Boss12", "Boss12", MusicID.Boss2);
            Register("TheHunter", "Boss10", "Boss22", MusicID.Boss2);
            RegisterGroup(new[] { "Cataluminance", "RetinazerV2", "SpazmatismV2" }, "Boss8", "Boss8", MusicID.Boss2);
            Register("Artorias", "Boss6", "Boss6", MusicID.Boss2);
            Register("Witchking", "Boss14", "Boss14", MusicID.Boss2);
            Register("Blight", "Pillars", "Boss19", MusicID.Boss2);
            RegisterGroup(new[] { "WyvernMage", "WyvernMageDiscipleHead" }, "Boss12", "Boss12", MusicID.Boss2);
            RegisterGroup(new[] { "Gaibon", "Slogra" }, "Boss7", "Boss7", MusicID.Boss2);
            RegisterGroup(new[] { "SerrisHead", "SerrisX" }, "Boss19", "Boss19", MusicID.Boss2);
            RegisterGroup(new[] { "EarthFiendLich", "EarthFiendLichOld", "LichKingSerpentHead" }, "Boss16", "Boss4", MusicID.Boss2);
            Register("FireFiendMarilith", "Boss16", "Boss16", MusicID.Boss2);
            Register("WaterFiendKraken", "Boss12", "Boss21", MusicID.Boss2);
            Register("Chaos", "Boss14", "Boss19", MusicID.Boss2);
            Register("DarkCloud", "Boss11", "Boss20", MusicID.Boss2);
            RegisterGroup(new[] { "Death", "TrueDeath" }, "Boss13", "Boss13", MusicID.Boss2);
            RegisterGroup(new[] { "WyvernMageShadow", "GhostDragonHead", "HellkiteDragonHead", "HellkiteDrake" }, "God-DevouringSerpent", "God-DevouringSerpent", MusicID.Boss2);
            RegisterGroup(new[] { "SeathTheScalelessHead", "PrimordialCrystal" }, "Boss9", "Boss9", MusicID.Boss2);
            RegisterGroup(new[] { "GrandOccultist", "AbysmalOolacileSorcererOriginal" }, "Boss14", "Boss14", MusicID.Boss3);

            // The Golem's track runs unbroken from the Golem through the cutscene and the Ornstein & Smough fight.
            // BossMedium beats the temple's own music, which both music packs play at BossLow.
            RegisterGroup(new[] { "Ornstein", "Smough" }, "Boss7", "Boss7", MusicID.Boss4);
            Assignments[NPCID.Golem] = new TrackAssignment(Path("Boss7"), Path("Boss7"), MusicID.Boss4, SceneEffectPriority.BossMedium);

            Register("Gwyn", "Gwyn", "Gwyn", MusicID.Boss2);
            Register("PrimeGwyn", "Boss8", "Boss8", MusicID.Boss2);
            RegisterGroup(new[] { "DarkShogunMask", "DarkDragonMask", "Okiku", "BrokenOkiku", "OldDarkShogunMask", "OldDarkDragonMask", "OldOkiku", "OldBrokenOkiku" }, "Boss5", "Boss5", MusicID.Boss2, SceneEffectPriority.BossHigh);
            RegisterGroup(new[] { "AttraidiesMimic", "Attraidies", "OldAttraidies" }, "Boss8", "Boss8", MusicID.Boss2);

            // Specific DynamicEvents.json encounters keyed by EventID (plays while any event NPC is alive nearby).
            // Gwyn's Castle: Royal Knight + Elemental Necromancer ambush.
            RegisterDynamicEventMusic("48a2c0fe-8ac7-4f32-b77e-b93b54a1804b", "Boss1", "Boss1", MusicID.Boss1);
        }

        internal static void Clear()
        {
            Assignments.Clear();
            DynamicEventAssignments.Clear();
            ConditionalRules.Clear();
            cachedAssignment = null;
            cachedMusic = -1;
            cachedTick = ulong.MaxValue;
            cachedDebugDescription = null;
            catacombsRolledTomb = false;
            catacombsTrackWasPlaying = false;
            catacombsLastPickTick = ulong.MaxValue;
        }

        public static bool HasDynamicEventMusic(string eventId)
        {
            return !string.IsNullOrEmpty(eventId) && DynamicEventAssignments.ContainsKey(eventId);
        }

        public static void RegisterDynamicEventMusic(string eventId, string mainTrack = null, string remixTrack = null,
            int fallback = -1, SceneEffectPriority priority = SceneEffectPriority.BossMedium)
        {
            if (string.IsNullOrEmpty(eventId))
            {
                throw new ArgumentException("Event ID must not be null or empty.", nameof(eventId));
            }

            DynamicEventAssignments[eventId] = new TrackAssignment(Path(mainTrack), Path(remixTrack), fallback, priority);
            cachedTick = ulong.MaxValue;
        }

        // tsorcMusic asks this each tick, passing the priority of its own boss/event pick (None when it has none).
        // We take over only when our rule ranks at least that high, so a vanilla boss or Blood Moon inside a
        // Red Cloud area keeps tsorcMusic's track. Ties go to us.
        public static bool HasActiveOverride(SceneEffectPriority competingPriority)
        {
            RefreshSelection();

            if (cachedAssignment == null)
            {
                return false;
            }

            return cachedAssignment.Priority >= competingPriority;
        }

        // One-line summary of the current pick for tsorcMusic's debug overlay, or null when nothing is selected.
        public static string DebugDescription()
        {
            RefreshSelection();
            return cachedDebugDescription;
        }

        public static void RegisterBiomeMusic(Func<Player, bool> condition, string mainTrack = null, string remixTrack = null,
            int fallback = -1, SceneEffectPriority priority = SceneEffectPriority.BiomeMedium, MusicWorldScope scope = MusicWorldScope.Any)
        {
            RegisterConditionalMusic(condition, mainTrack, remixTrack, fallback, priority, scope, RuleKind.Biome);
        }

        public static void RegisterAreaMusic(Func<Player, bool> condition, string mainTrack = null, string remixTrack = null,
            int fallback = -1, SceneEffectPriority priority = SceneEffectPriority.BiomeHigh, MusicWorldScope scope = MusicWorldScope.Any,
            Func<string> mainTrackSelector = null)
        {
            RegisterConditionalMusic(condition, mainTrack, remixTrack, fallback, priority, scope, RuleKind.Area, mainTrackSelector);
        }

        // Area music for a set of legacy-space rectangles (see LegacyBounds), plus an optional extra condition.
        public static void RegisterZoneMusic(MusicWorldScope scope, string mainTrack, Func<Player, bool> extraCondition, params Rectangle[] legacyZones)
        {
            RegisterAreaMusic(player =>
            {
                bool extraConditionMet = extraCondition == null || extraCondition(player);
                return extraConditionMet && IsInAnyLegacyZone(player, legacyZones);
            }, mainTrack: mainTrack, scope: scope);
        }

        public static void RegisterEventMusic(Func<Player, bool> condition, string mainTrack = null, string remixTrack = null,
            int fallback = -1, SceneEffectPriority priority = SceneEffectPriority.Event, MusicWorldScope scope = MusicWorldScope.Any)
        {
            RegisterConditionalMusic(condition, mainTrack, remixTrack, fallback, priority, scope, RuleKind.Event);
        }

        // A legacy-space tile rectangle from exclusive edges, matching the music packs' "x > left && x < right" checks.
        public static Rectangle LegacyBounds(int left, int right, int top, int bottom)
        {
            return new Rectangle(left + 1, top + 1, right - left - 1, bottom - top - 1);
        }

        // The player's tile in legacy (2000-tall) coordinates. On the expanded map this undoes the +200 / +400
        // shift; everywhere else it is the plain tile.
        public static Point LegacyPlayerTile(Player player)
        {
            Point playerTile = player.Center.ToTileCoordinates();
            return ExpandedWorldTransform.InverseMapTile(playerTile.X, playerTile.Y);
        }

        public static bool IsInAnyLegacyZone(Player player, Rectangle[] legacyZones)
        {
            Point legacyTile = LegacyPlayerTile(player);

            foreach (Rectangle zone in legacyZones)
            {
                if (zone.Contains(legacyTile))
                {
                    return true;
                }
            }

            return false;
        }

        // Wall type at the player's centre, or -1 outside the world.
        private static int PlayerWallType(Player player)
        {
            Point playerTile = player.Center.ToTileCoordinates();

            if (!WorldGen.InWorld(playerTile.X, playerTile.Y))
            {
                return -1;
            }

            return Main.tile[playerTile.X, playerTile.Y].WallType;
        }

        // Inside the Dark Tower spike ring = a ring spike on the player's row both to the left and to the right,
        // which only holds within the closed oval. Where a spike branch pokes out of the ring the zone runs a few
        // tiles past it on those rows.
        private static bool IsInsideDarkTowerRing(Player player)
        {
            Point playerTile = player.Center.ToTileCoordinates();
            bool inRingBounds = playerTile.X >= DarkTowerRingLeft && playerTile.X <= DarkTowerRingRight
                && playerTile.Y >= DarkTowerRingTop && playerTile.Y <= DarkTowerRingBottom;

            if (!inRingBounds)
            {
                return false;
            }

            bool ringSpikeToLeft = false;
            for (int scanX = playerTile.X; scanX >= DarkTowerRingLeft; scanX--)
            {
                if (IsDarkTowerRingSpike(scanX, playerTile.Y))
                {
                    ringSpikeToLeft = true;
                    break;
                }
            }

            if (!ringSpikeToLeft)
            {
                return false;
            }

            for (int scanX = playerTile.X; scanX <= DarkTowerRingRight; scanX++)
            {
                if (IsDarkTowerRingSpike(scanX, playerTile.Y))
                {
                    return true;
                }
            }

            return false;
        }

        // The ring is vanilla Spikes painted with Shadow paint; plain spikes elsewhere don't count.
        private static bool IsDarkTowerRingSpike(int tileX, int tileY)
        {
            Tile tile = Main.tile[tileX, tileY];
            bool isSpike = tile.HasTile && tile.TileType == TileID.Spikes;
            return isSpike && tile.TileColor == PaintID.ShadowPaint;
        }

        // Catacombs of the Deep play Tomb one time in three, else Catacombs. The roll happens on entry (this rule
        // wasn't picked last tick) and again when the rolled track has played and then stopped, so one roll holds
        // for a full play of the song. Runs only on the tick this rule is the pick. Returns a track path.
        private static string SelectCatacombsTrack()
        {
            ulong tick = (ulong)Main.GameUpdateCount;
            bool justEntered = catacombsLastPickTick == ulong.MaxValue || catacombsLastPickTick + 1 != tick;
            catacombsLastPickTick = tick;

            string rolledTrack = "Catacombs";
            if (catacombsRolledTomb)
            {
                rolledTrack = "Tomb";
            }

            bool rolledTrackIsPlaying = false;
            bool trackResolved = TryResolve("tsorcMusic", Path(rolledTrack), out int rolledSlot);
            if (trackResolved && Main.audioSystem is Terraria.Audio.LegacyAudioSystem audioSystem && rolledSlot < audioSystem.AudioTracks.Length)
            {
                rolledTrackIsPlaying = audioSystem.AudioTracks[rolledSlot] != null && audioSystem.AudioTracks[rolledSlot].IsPlaying;
            }

            if (justEntered || (catacombsTrackWasPlaying && !rolledTrackIsPlaying))
            {
                catacombsRolledTomb = Main.rand.NextBool(3);
                catacombsTrackWasPlaying = false;
            }
            else if (rolledTrackIsPlaying)
            {
                catacombsTrackWasPlaying = true;
            }

            if (catacombsRolledTomb)
            {
                return Path("Tomb");
            }

            return Path("Catacombs");
        }

        private static bool IsInForgottenCity(Player player)
        {
            // The city's lower streets moved with the rest of the district. Use the entrance's
            // tile offset for both bounds so the underworld fold does not stretch the music area.
            Point entrance = ForgottenCityEntrance.Location;
            Point mappedEntrance = ExpandedWorldTransform.MapTile(entrance.X, entrance.Y);
            Point cityOffset = mappedEntrance - entrance;
            Point playerTile = player.Center.ToTileCoordinates() - cityOffset;

            return ForgottenCityEntrance.Contains(playerTile) || ForgottenCityDistrict.Contains(playerTile);
        }

        private static bool IsInWesternDesertVolcano(Player player)
        {
            if (!tsorcRevampWorld.ExpandedAdventure)
            {
                return false;
            }

            Point playerTile = player.Center.ToTileCoordinates();
            foreach (Rectangle band in WesternDesertVolcano)
            {
                if (band.Contains(playerTile))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsInArtoriasRuins(Player player)
        {
            if (!tsorcRevampWorld.ExpandedAdventure)
            {
                return false;
            }

            Point playerTile = player.Center.ToTileCoordinates();

            if (ArtoriasWestRuins.Contains(playerTile))
            {
                return true;
            }

            if (!ArtoriasEastRuins.Contains(playerTile))
            {
                return false;
            }

            // Follow the fixed roof outline across the eastern district. Interpolating tile Y
            // between authored points excludes the arena and tree cavern above the ruins.
            for (int i = 1; i < ArtoriasEastCeiling.Length; i++)
            {
                Point previous = ArtoriasEastCeiling[i - 1];
                Point next = ArtoriasEastCeiling[i];

                if (playerTile.X <= next.X)
                {
                    float segmentProgress = (playerTile.X - previous.X) / (float)(next.X - previous.X);
                    float ceilingY = MathHelper.Lerp(previous.Y, next.Y, segmentProgress);
                    return playerTile.Y >= ceilingY;
                }
            }

            return false;
        }

        private static bool IsInWyvernMageFortressRegion(Player player)
        {
            if (!tsorcRevampWorld.ExpandedAdventure)
            {
                return false;
            }

            Point playerTile = player.Center.ToTileCoordinates();
            return WyvernMageFortressSky.Contains(playerTile) || WyvernMageFortressLower.Contains(playerTile);
        }

        private static void RegisterConditionalMusic(Func<Player, bool> condition, string mainTrack, string remixTrack,
            int fallback, SceneEffectPriority priority, MusicWorldScope scope, RuleKind kind, Func<string> mainTrackSelector = null)
        {
            if (condition == null)
            {
                throw new ArgumentNullException(nameof(condition));
            }

            ConditionalRules.Add(new ConditionalRule(
                condition,
                new TrackAssignment(Path(mainTrack), Path(remixTrack), fallback, priority, mainTrackSelector),
                scope,
                kind));
            cachedTick = ulong.MaxValue;
        }

        private static void Register(string npcName, string mainTrack, string remixTrack, int fallback, SceneEffectPriority priority = SceneEffectPriority.BossMedium)
        {
            if (ModContent.GetInstance<tsorcRevamp>().TryFind(npcName, out ModNPC npc))
            {
                Assignments[npc.Type] = new TrackAssignment(Path(mainTrack), Path(remixTrack), fallback, priority);
            }
        }

        private static void RegisterGroup(IEnumerable<string> npcNames, string mainTrack, string remixTrack, int fallback, SceneEffectPriority priority = SceneEffectPriority.BossMedium)
        {
            foreach (string npcName in npcNames)
            {
                Register(npcName, mainTrack, remixTrack, fallback, priority);
            }
        }

        private static string Path(string track) => track == null ? null : "Sounds/Music/" + track;

        private static void RefreshSelection()
        {
            ulong tick = (ulong)Main.GameUpdateCount;
            if (cachedTick == tick)
            {
                return;
            }

            cachedTick = tick;
            cachedAssignment = null;
            cachedMusic = -1;
            cachedDebugDescription = null;

            TrackAssignment dynamicEventAssignment = null;
            bool checkDynamicEvents = DynamicEventAssignments.Count > 0 && Main.LocalPlayer.active;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (!npc.active)
                {
                    continue;
                }

                // A wild Primordial Hellkite Drake is an ordinary enemy and keeps the area's music.
                // So does a Great Serpent that is still docile or already a corpse: GreatSerpentHead.AI sets
                // NPC.boss = Provoked && !IsCorpse every tick on every machine, so NPC.boss is the "fight is on" flag.
                bool isDormantSerpent = npc.ModNPC is NPCs.Bosses.GreatSerpent.GreatSerpentHead && !npc.boss;
                if (!Systems.PrimordialWorldSystem.IsWildDrake(npc) && !isDormantSerpent && Assignments.TryGetValue(npc.type, out TrackAssignment assignment))
                {
                    cachedAssignment = assignment;
                }
                else if (cachedAssignment == null && checkDynamicEvents && npc.TryGetGlobalNPC(out NPCs.tsorcRevampGlobalNPC globalNpc))
                {
                    string dynamicEventId = globalNpc.DynamicEventID;
                    if (!string.IsNullOrEmpty(dynamicEventId)
                        && DynamicEventAssignments.TryGetValue(dynamicEventId, out TrackAssignment eventAssignment)
                        && Vector2.DistanceSquared(Main.LocalPlayer.Center, npc.Center) <= DynamicEventMusicRangeSquared)
                    {
                        dynamicEventAssignment = eventAssignment;
                    }
                }
            }

            if (cachedAssignment == null && dynamicEventAssignment != null)
            {
                cachedAssignment = dynamicEventAssignment;
            }

            // NPC encounters always win. Otherwise event > area > biome, and later
            // registrations replace earlier registrations within the same category.
            if (cachedAssignment == null && Main.LocalPlayer.active)
            {
                RuleKind? selectedKind = null;
                foreach (ConditionalRule rule in ConditionalRules)
                {
                    if (ScopeMatches(rule.Scope) && rule.Condition(Main.LocalPlayer) &&
                        (!selectedKind.HasValue || (int)rule.Kind >= (int)selectedKind.Value))
                    {
                        cachedAssignment = rule.Assignment;
                        selectedKind = rule.Kind;
                    }
                }
            }

            if (cachedAssignment == null)
            {
                return;
            }

            if (tsorcRevampWorld.RemixMap && TryResolve("tsorcXelvaaMusic", cachedAssignment.RemixTrack, out cachedMusic))
            {
                cachedDebugDescription = "tsorcXelvaaMusic " + cachedAssignment.RemixTrack + " (" + cachedAssignment.Priority + ")";
                return;
            }

            string mainTrack = cachedAssignment.MainTrack;
            if (cachedAssignment.MainTrackSelector != null)
            {
                mainTrack = cachedAssignment.MainTrackSelector();
            }

            if (TryResolve("tsorcMusic", mainTrack, out cachedMusic))
            {
                cachedDebugDescription = "tsorcMusic " + mainTrack + " (" + cachedAssignment.Priority + ")";
                return;
            }

            cachedMusic = cachedAssignment.Fallback;
            if (cachedMusic < 0)
            {
                cachedAssignment = null;
                return;
            }

            cachedDebugDescription = "vanilla music " + cachedMusic + " (" + cachedAssignment.Priority + ")";
        }

        private static bool ScopeMatches(MusicWorldScope scope)
        {
            return scope switch
            {
                MusicWorldScope.Adventure => tsorcRevampWorld.OnlyAdventureMap && !tsorcRevampWorld.RemixMap,
                MusicWorldScope.Remix => tsorcRevampWorld.RemixMap,
                MusicWorldScope.ExpandedAdventure => tsorcRevampWorld.ExpandedAdventure,
                MusicWorldScope.RemixWithoutRemixMusic => tsorcRevampWorld.RemixMap && !ModLoader.HasMod("tsorcXelvaaMusic"),
                _ => true
            };
        }

        private static bool TryResolve(string modName, string trackPath, out int music)
        {
            music = 0;
            if (trackPath == null || !ModLoader.TryGetMod(modName, out Mod musicMod) || !MusicLoader.MusicExists(musicMod, trackPath))
            {
                return false;
            }

            music = MusicLoader.GetMusicSlot(musicMod, trackPath);
            return music > 0;
        }
    }

    public sealed class TsorcMusicRegistrySystem : ModSystem
    {
        public override void PostSetupContent()
        {
            TsorcMusicRegistry.Populate();
        }

        public override void Unload()
        {
            TsorcMusicRegistry.Clear();
        }
    }
}
