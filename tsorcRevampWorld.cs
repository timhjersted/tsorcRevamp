using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Terraria;
using Terraria.DataStructures;
using Terraria.Enums;
using Terraria.GameContent;
using Terraria.Graphics.Effects;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.NPCs.Bosses;
using tsorcRevamp.Tiles;
using tsorcRevamp.Utilities;
using tsorcRevamp.NPCs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Kraken;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.GhostWyvernMage;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.HellkiteDragon;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.HellkiteDrake;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;
using tsorcRevamp.NPCs.Runeterra;
using tsorcRevamp.NPCs.Bosses.Birds;

namespace tsorcRevamp
{
    public class tsorcRevampWorld : ModSystem
    {
        public static bool DownedBetsy;
        public static bool isHellkiteDragonDead;
        public static bool isOolacileSerpentDead;
        // Set when an Attraidies Illusion gives its one-time Wand of Frost (see AttraidiesIllusion.WandOfFrostFirstKillRule).
        public static bool IllusionWandOfFrostGiven;
        public static bool SuperHardMode;
        public static bool TheEnd;
        // Set for good by the Ember of the First Dawn: Super Hardmode without the Abyss, after Gwyn's death.
        public static bool PrimordialAge;
        public static bool CustomMap;
        public static bool OnlyAdventureMap;
        public static bool RemixMap;

        //True only on the 2400-tall Expanded Adventure world. Drives ExpandedWorldTransform (the +200/+400
        //coordinate offset) and ExpandedAdventureMapCondition. Derived from world identity each load (see the
        //first-tick init below) and never persisted, so it recomputes identically on every client/server.
        public static bool ExpandedAdventure;
        //Manual escape hatch. When true, this world is forced to be treated as a normal sandbox world:
        //all custom/remix/adventure detection is short-circuited regardless of tile signatures, worldID, or
        //previously-saved CustomMap/RemixMap flags. Toggle with the "/forcesandbox" chat command.
        public static bool ForceSandbox;
        public static bool ExploreVillage;
        public static bool EnteredHell;
        public static bool TalkedToAraz;
        public static bool EnteredRuinsOfElengad;
        public static bool EnteredRuinsOfSerris;
        public static bool EnteredShadowTemple;
        public static bool EnteredFloodedMachineTemple;
        public static bool EnteredPyramid;
        public static bool TalkedToShaman;
        public static List<string> CompletedDynamicEvents = new List<string>();

        public static List<int> PairedBosses;

        public static List<Vector2> LitBonfireList;

        public static Dictionary<NPCDefinition, int> NewSlain;
        public static Dictionary<Vector2, int> MapMarkers;
        // Tile position → location name for every location the local player has discovered.
        // Persisted with the world so labels survive session restarts.
        public static Dictionary<Vector2, string> DiscoveredLocations = new();

        private static List<Vector2> PendingDroppedSoulPositions = new();
        private static List<int> PendingDroppedSoulStacks = new();
        private static List<string> PendingDroppedSoulOwnerNames = new();

        public static Vector2 AbyssPortalLocation;
        public static int DwarvenContractsGiven = 0;

        public static bool BossDefeated(int npcType) { return NewSlain.ContainsKey(new NPCDefinition(npcType)); }

        /// <summary>
        /// Returns if the game is in hardmode but before killing attraides
        /// </summary>
        public static bool HardModeNotSHM
        {
            get { return Main.hardMode && !SuperHardMode && !TheEnd; }
        }
        /// <summary>
        /// Returns true if the player hasn't killed the first three Fiends of superhardmode
        /// </summary>
        public static bool EarlySHM
        {
            get 
            { 
                return SuperHardMode && !(
                    BossDefeated(ModContent.NPCType<Kraken>()) ||
                    BossDefeated(ModContent.NPCType<FireFiendMarilith>()) ||
                    BossDefeated(ModContent.NPCType<Nahdir>())
                    ); 
            }
        }
        /// <summary>
        /// Returns true if the player still needs to kill more bosses to unlock Gwyn
        /// </summary>
        public static bool MidSHM
        {
            get
            {
                return SuperHardMode && !EarlySHM && !(
                    BossDefeated(ModContent.NPCType<WyvernMageShadow>()) &&
                    BossDefeated(ModContent.NPCType<Artorias>()) &&
                    BossDefeated(ModContent.NPCType<SeathTheScalelessHead>())
                    );
            }
        }
        /// <summary>
        /// Returns true if Gwyn is the final progression boss left
        /// </summary>
        public static bool LateSHM
        {
            get
            {
                return SuperHardMode && !EarlySHM && !MidSHM;
            }
        }

        public override void OnWorldLoad()
        {
            DownedBetsy = false;
            isHellkiteDragonDead = false;
            isOolacileSerpentDead = false;
            IllusionWandOfFrostGiven = false;
            SuperHardMode = false;
            TheEnd = false;
            PrimordialAge = false;
            CustomMap = false;
            OnlyAdventureMap = false;
            RemixMap = false;
            ExpandedAdventure = false;
            EnteredHell = false;
            TalkedToAraz = false;
            EnteredRuinsOfElengad = false;
            EnteredRuinsOfSerris = false;
            EnteredFloodedMachineTemple = false;
            EnteredPyramid = false;
            TalkedToShaman = false;
            //Slain = new Dictionary<int, int>();
            LitBonfireList = new List<Vector2>();
            boundShaders = new List<string>();
            initialized = false;
            NewSlain = new();
            CompletedDynamicEvents = new();
            //Determine the expanded-world flag HERE, before events are built, so ExpandedWorldTransform is already
            //Active when InitializeScriptedEvents() constructs each ScriptedEvent (their anchors are transformed at
            //construction). The first-tick init below re-affirms this and also forces CustomMap/OnlyAdventureMap.
            //TODO(MP): verify on a multiplayer CLIENT — Main.ActiveWorldFileData.UniqueId may be empty client-side
            //(the client doesn't load the .wld), so ExpandedAdventure may need to be net-synced from the server and
            //events rebuilt after the sync arrives. Fine for singleplayer, which is what's tested so far.
            ExpandedAdventure = CheckForExpandedAdventure();
            tsorcScriptedEvents.InitializeScriptedEvents();
            tsorcScriptedEvents.LoadDynamicEvents();
            MapMarkers = new();
            PendingDroppedSoulPositions = new();
            PendingDroppedSoulStacks = new();
            PendingDroppedSoulOwnerNames = new();
            BossIDsAndCoordinatesInternal = null;
            DwarvenContractsGiven = 0;
            PopulatePairedBosses();
        }

        public override void SaveWorldData(TagCompound tag)
        {
            List<string> downed = new List<string>();

            List<string> world_state = new List<string>();
            if (SuperHardMode)
                world_state.Add("SuperHardMode");
            //This saves the fact that SuperHardMode has been disabled
            if (world_state.Contains("SuperHardMode") && !SuperHardMode)
            {
                world_state.Remove("SuperHardMode");
            }
            if (TheEnd)
                world_state.Add("TheEnd");
            if (PrimordialAge)
                world_state.Add("PrimordialAge");
            if (CustomMap)
                world_state.Add("CustomMap");
            if (RemixMap)
                world_state.Add("RemixMap");
            if (OnlyAdventureMap)
                world_state.Add("OnlyAdventureMap");
            if (ForceSandbox)
                world_state.Add("ForceSandbox");
            if (EnteredHell)
                world_state.Add("EnteredHell");
            if (TalkedToAraz)
                world_state.Add("TalkedToAraz");
            if (EnteredRuinsOfElengad)
                world_state.Add("EnteredRuinsOfElengad");
            if (EnteredRuinsOfSerris)
                world_state.Add("EnteredRuinsOfSerris");
            if (EnteredShadowTemple)
                world_state.Add("EnteredShadowTemple");
            if (EnteredFloodedMachineTemple)
                world_state.Add("EnteredFloodedMachineTemple");
            if (EnteredPyramid)
                world_state.Add("EnteredPyramid");
            if (TalkedToShaman)
                world_state.Add("TalkedToShaman");

            if (DownedBetsy)
            {
                downed.Add("DownedBetsy");
            }
            if (isHellkiteDragonDead)
            {
                downed.Add("isHellkiteDragonDead");
            }
            if (isOolacileSerpentDead)
            {
                downed.Add("isOolacileSerpentDead");
            }
            if (IllusionWandOfFrostGiven)
            {
                downed.Add("IllusionWandOfFrostGiven");
            }
            tag.Add("downed", downed);
            tag.Add("world_state", world_state);
            SaveSlain(tag);
            tsorcScriptedEvents.SaveScriptedEvents(tag);
            tag.Add("CompletedDynamicEvents", CompletedDynamicEvents);

            MapMarkers ??= new();
            tag.Add("MapMarkerKeys", MapMarkers.Keys.ToList());
            tag.Add("MapMarkerValues", MapMarkers.Values.ToList());
            tag.Add("AbyssPortal", AbyssPortalLocation);
            DiscoveredLocations ??= new();
            tag.Add("DiscoveredLocationKeys", DiscoveredLocations.Keys.ToList());
            tag.Add("DiscoveredLocationValues", DiscoveredLocations.Values.ToList());
            tag["DwarvenContractsGiven"] = DwarvenContractsGiven;
            SaveDroppedDeathSouls(tag);
        }

        public override void LoadWorldData(TagCompound tag)
        {
            tsorcScriptedEvents.LoadScriptedEvents(tag);
            CompletedDynamicEvents = tag.GetList<string>("CompletedDynamicEvents").ToList();

            IList<string> downedList = tag.GetList<string>("downed");
            DownedBetsy = downedList.Contains("DownedBetsy");
            isHellkiteDragonDead = downedList.Contains("isHellkiteDragonDead");
            LoadSlain(tag);
            isOolacileSerpentDead = downedList.Contains("isOolacileSerpentDead");
            IllusionWandOfFrostGiven = downedList.Contains("IllusionWandOfFrostGiven");

            IList<string> worldStateList = tag.GetList<string>("world_state");
            SuperHardMode = worldStateList.Contains("SuperHardMode");
            TheEnd = worldStateList.Contains("TheEnd");
            PrimordialAge = worldStateList.Contains("PrimordialAge");
            ForceSandbox = worldStateList.Contains("ForceSandbox");
            CustomMap = !ForceSandbox && worldStateList.Contains("CustomMap");
            RemixMap = !ForceSandbox && worldStateList.Contains("RemixMap");
            OnlyAdventureMap = !ForceSandbox && worldStateList.Contains("OnlyAdventureMap");

            //Set the Expanded Adventure flag as early as possible — LoadWorldData runs before the first tick, and
            //coordinate fallbacks below (AbyssPortal) plus anything else that runs during load need the transform
            //active already. Must come after ForceSandbox is read (the check consults it). The first-tick init in
            //PostUpdateWorld sets this again, which is harmless (same stateless height+GUID check).
            ExpandedAdventure = CheckForExpandedAdventure();
            if (ExpandedAdventure)
            {
                CustomMap = true;
                OnlyAdventureMap = true;
            }
            EnteredHell = worldStateList.Contains("EnteredHell");
            TalkedToAraz = worldStateList.Contains("TalkedToAraz");
            EnteredRuinsOfElengad = worldStateList.Contains("EnteredRuinsOfElengad");
            EnteredRuinsOfSerris = worldStateList.Contains("EnteredRuinsOfSerris");
            EnteredShadowTemple = worldStateList.Contains("EnteredShadowTemple");
            EnteredFloodedMachineTemple = worldStateList.Contains("EnteredFloodedMachineTemple");
            EnteredPyramid = worldStateList.Contains("EnteredPyramid");
            TalkedToShaman = worldStateList.Contains("TalkedToShaman");

            AbyssPortalLocation = tag.Get<Vector2>("AbyssPortal");
            if (AbyssPortalLocation == Vector2.Zero)
            {
                //Legacy 2000-space fallback; MapWorld shifts it on the expanded world (identity elsewhere).
                AbyssPortalLocation = ExpandedWorldTransform.MapWorld(new Vector2(1400.5f, 256.5f) * 16);
            }

            //Failsafe. Checks some blocks near the top of one of the Wyvern Mage's tower that are unlikely to change. Even if they do, this shouldn't be necessary though. It's purely to be safe.
            //ForceSandbox bypasses all of this so a normal world that happens to contain pasted custom-map tiles isn't misdetected.
            if (!ForceSandbox && Framing.GetTileSafely(7102, 137).TileType == 54 && Framing.GetTileSafely(7103, 137).TileType == 357 && Framing.GetTileSafely(7104, 136).TileType == 357 && Framing.GetTileSafely(7105, 136).TileType == 197)
            {
                CustomMap = true;
            }

            //Checks some blocks near the Tim Hjersted that are unlikely to change.
            if (!ForceSandbox && Framing.GetTileSafely(7783, 1750).TileType == TileID.LivingFrostFire && Framing.GetTileSafely(7783, 1761).TileType == TileID.LivingIchor && Framing.GetTileSafely(7783, 1772).TileType == TileID.MeteoriteBrick && Framing.GetTileSafely(7783, 1783).TileType == TileID.LivingMahogany)
            {
                OnlyAdventureMap = true;
            }
            //Checks some blocks near hallow surface Life Tree bonfire that are unlikely to change.
            if (!ForceSandbox && Framing.GetTileSafely(5960, 571).TileType == TileID.LivingMahogany && Framing.GetTileSafely(5960, 569).TileType == TileID.LivingLoom && Framing.GetTileSafely(5960, 574).TileType == TileID.LivingMahoganyLeaves)
            {
                RemixMap = true;
            }

            LitBonfireList = GetActiveBonfires();


            //If the player leaves the world or turns off their computer in the middle of the fight or whatever, this will de-actuate the pyramid for them next time they load
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                if (Main.tile[5810, 1670] != null)
                {
                    if (Main.tile[5810, 1670].HasTile && Main.tile[5810, 1670].IsActuated)
                    {
                        NPCs.Bosses.SuperHardMode.DarkCloud.ActuatePyramid();
                    }
                }
                if (Main.tile[1365, 280] != null)
                {
                    if (Main.tile[1365, 280].HasTile && Main.tile[1365, 280].IsActuated)
                    {
                        NPCs.Bosses.Attraidies.Attraidies.ActuateAttraidiesArena();
                    }
                }
            }

            if (tag.ContainsKey("MapMarkerKeys"))
            {
                List<Vector2> markerKeys = (List<Vector2>)tag.GetList<Vector2>("MapMarkerKeys");
                List<int> markerValues = (List<int>)tag.GetList<int>("MapMarkerValues");
                for (int i = 0; i < markerKeys.Count; i++)
                {
                    MapMarkers.Add(markerKeys[i], markerValues[i]);
                }
            }
            if (tag.ContainsKey("DiscoveredLocationKeys"))
            {
                List<Vector2> locKeys = (List<Vector2>)tag.GetList<Vector2>("DiscoveredLocationKeys");
                List<string> locValues = (List<string>)tag.GetList<string>("DiscoveredLocationValues");
                for (int i = 0; i < locKeys.Count; i++)
                {
                    string locationName = locValues[i];
                    if (locationName == "REALM OF THE WATER FIEND")
                    {
                        locationName = "REALM OF KRAKEN";
                    }
                    else if (locationName == "LAIR OF THE LICH KING")
                    {
                        locationName = "LAIR OF NAHDIR";
                    }
                    DiscoveredLocations[locKeys[i]] = locationName;
                }
            }
            DwarvenContractsGiven = tag.GetInt("DwarvenContractsGiven");
            LoadDroppedDeathSouls(tag);
            tsorcScriptedEvents.LoadDynamicEvents();
        }

        private static void SaveDroppedDeathSouls(TagCompound tag)
        {
            List<Vector2> positions = new();
            List<int> stacks = new();
            List<string> ownerNames = new();

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (!projectile.active || projectile.type != ModContent.ProjectileType<SoulDrop>())
                {
                    continue;
                }

                int stack = (int)projectile.ai[0];
                if (stack <= 0)
                {
                    continue;
                }

                int ownerIndex = (int)projectile.ai[1];
                string ownerName = "";
                if (ownerIndex >= 0 && ownerIndex < Main.maxPlayers && Main.player[ownerIndex].active)
                {
                    ownerName = Main.player[ownerIndex].name;
                }

                positions.Add(projectile.Center);
                stacks.Add(stack);
                ownerNames.Add(ownerName);
            }

            tag.Add("DroppedDeathSoulPositions", positions);
            tag.Add("DroppedDeathSoulStacks", stacks);
            tag.Add("DroppedDeathSoulOwnerNames", ownerNames);
        }

        private static void LoadDroppedDeathSouls(TagCompound tag)
        {
            PendingDroppedSoulPositions = new();
            PendingDroppedSoulStacks = new();
            PendingDroppedSoulOwnerNames = new();

            if (!tag.ContainsKey("DroppedDeathSoulPositions"))
            {
                return;
            }

            PendingDroppedSoulPositions = tag.GetList<Vector2>("DroppedDeathSoulPositions").ToList();
            PendingDroppedSoulStacks = tag.GetList<int>("DroppedDeathSoulStacks").ToList();
            PendingDroppedSoulOwnerNames = tag.ContainsKey("DroppedDeathSoulOwnerNames")
                ? tag.GetList<string>("DroppedDeathSoulOwnerNames").ToList()
                : new List<string>();
        }

        private void SaveSlain(TagCompound tag)
        {
            NewSlain ??= new();
            tag.Add("NewSlainKeys", NewSlain.Keys.ToList());
            tag.Add("NewSlainValues", NewSlain.Values.ToList());
        }

        private void LoadSlain(TagCompound tag)
        {
            //Convert old slain
            if (tag.ContainsKey("type"))
            {
                List<int> list = tag.Get<List<int>>("type");
                List<int> list2 = tag.Get<List<int>>("value");
                for (int i = 0; i < list.Count; i++)
                {
                    NPCDefinition npc = new(list[i]);
                    NewSlain.Add(npc, list2[i]);
                }
            }

            //Load new slain
            if (tag.ContainsKey("NewSlainKeys"))
            {
                List<NPCDefinition> list = tag.Get<List<NPCDefinition>>("NewSlainKeys");
                List<int> list2 = tag.Get<List<int>>("NewSlainValues");
                for (int i = 0; i < list.Count; i++)
                {
                    NPCDefinition npc = list[i];
                    if (!NewSlain.ContainsKey(list[i]))
                    {
                        NewSlain.Add(list[i], list2[i]);
                    }
                }
            }

            // Old worlds track kills by NPC name. Preserve the higher count if both names were saved.
            (string savedName, int npcType)[] nahdirNames =
            {
                ("EarthFiendLich", ModContent.NPCType<Nahdir>()),
                ("EarthFiendLichOld", ModContent.NPCType<NahdirOld>()),
                ("LichKingDisciple", ModContent.NPCType<NahdirDisciple>()),
                ("LichKingSerpentHead", ModContent.NPCType<NahdirSerpentHead>()),
                ("LichKingSerpentBody", ModContent.NPCType<NahdirSerpentBody>()),
                ("LichKingSerpentTail", ModContent.NPCType<NahdirSerpentTail>())
            };

            foreach (var entry in nahdirNames)
            {
                NPCDefinition previousKey = new NPCDefinition("tsorcRevamp", entry.savedName);
                if (NewSlain.TryGetValue(previousKey, out int previousCount))
                {
                    NewSlain.Remove(previousKey);
                    NPCDefinition currentKey = new NPCDefinition(entry.npcType);
                    NewSlain.TryGetValue(currentKey, out int currentCount);
                    NewSlain[currentKey] = Math.Max(currentCount, previousCount);
                }
            }

            // Keep existing boss progress when a world has the old name or both names.
            NPCDefinition oldKrakenKey = new NPCDefinition("tsorcRevamp", "WaterFiendKraken");
            if (NewSlain.TryGetValue(oldKrakenKey, out int oldKrakenCount))
            {
                NewSlain.Remove(oldKrakenKey);
                NPCDefinition krakenKey = new NPCDefinition(ModContent.NPCType<Kraken>());
                NewSlain.TryGetValue(krakenKey, out int krakenCount);
                NewSlain[krakenKey] = Math.Max(krakenCount, oldKrakenCount);
            }

            // The Grand Occultist was saved under its old class name; carry that kill over to the renamed NPC so
            // existing worlds keep their downed flag (Lonely Fairy shop, Miakoda dialogue). Drop the stale key.
            NPCDefinition oldOccultistKey = new NPCDefinition("tsorcRevamp", "AbysmalOolacileSorcerer");
            int oldOccultistValue;

            if (NewSlain.TryGetValue(oldOccultistKey, out oldOccultistValue))
            {
                NewSlain.Remove(oldOccultistKey);

                NPCDefinition newOccultistKey = new NPCDefinition(ModContent.NPCType<NPCs.Bosses.SuperHardMode.GrandOccultist.GrandOccultist>());

                if (!NewSlain.ContainsKey(newOccultistKey))
                {
                    NewSlain.Add(newOccultistKey, oldOccultistValue);
                }
            }

            // The Wyvern Mage Disciple was saved under its old class name (MechaDragonHead); carry that kill over to
            // the renamed head so existing worlds keep it counted. Max of both counts covers saves holding both keys.
            NPCDefinition oldDiscipleKey = new NPCDefinition("tsorcRevamp", "MechaDragonHead");

            if (NewSlain.TryGetValue(oldDiscipleKey, out int oldDiscipleCount))
            {
                NewSlain.Remove(oldDiscipleKey);

                NPCDefinition discipleKey = new NPCDefinition(ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMageDiscipleHead>());
                NewSlain.TryGetValue(discipleKey, out int discipleCount);
                NewSlain[discipleKey] = Math.Max(discipleCount, oldDiscipleCount);
            }

            // Preserve the renamed sentry's hunt progression in existing worlds, including saves containing both names.
            NPCDefinition oldSentryKey = new NPCDefinition("tsorcRevamp", "OolacileKnight");
            if (NewSlain.TryGetValue(oldSentryKey, out int oldSentryCount))
            {
                NewSlain.Remove(oldSentryKey);
                NPCDefinition sentryKey = new NPCDefinition(ModContent.NPCType<NPCs.Enemies.SuperHardMode.DarkrootSentry>());
                NewSlain.TryGetValue(sentryKey, out int sentryCount);
                NewSlain[sentryKey] = Math.Max(sentryCount, oldSentryCount);
            }

            // The Drake inherits the Dragon's progression slot, including first-kill rewards already earned.
            NPCDefinition dragonKey = new NPCDefinition(ModContent.NPCType<HellkiteDragonHead>());
            NPCDefinition drakeKey = new NPCDefinition(ModContent.NPCType<HellkiteDrake>());
            NewSlain.TryGetValue(dragonKey, out int dragonCount);
            NewSlain.TryGetValue(drakeKey, out int drakeCount);
            if (dragonCount > 0 || drakeCount > 0 || isHellkiteDragonDead)
            {
                NewSlain.Remove(dragonKey);
                NewSlain[drakeKey] = Math.Max(1, Math.Max(dragonCount, drakeCount));
                isHellkiteDragonDead = true;
            }
        }

        public override void NetSend(BinaryWriter writer)
        {
            if (Main.netMode == NetmodeID.Server)
            {
                writer.Write(isHellkiteDragonDead);
                writer.Write(isOolacileSerpentDead);
                writer.Write(CustomMap);
                writer.Write(RemixMap);
                writer.Write(OnlyAdventureMap);
                //Synced because MP clients may not have ActiveWorldFileData.UniqueId populated, so their local
                //height+GUID check can't be trusted; the server's verdict is authoritative.
                writer.Write(ExpandedAdventure);
                writer.Write(SuperHardMode);
                writer.Write(PrimordialAge);
                writer.WriteVector2(AbyssPortalLocation);

                //Storing it in an int32 just so its exact type is guranteed, since that does matter
                int slainSize = NewSlain.Count;
                writer.Write(slainSize);
                foreach (KeyValuePair<NPCDefinition, int> pair in NewSlain)
                {

                    //Fuck it, i'm encoding each entry of slain as a Vector2. It's probably more sane than doing it byte by byte.
                    writer.WriteVector2(new Vector2(pair.Key.Type, pair.Value));
                }

                int bonfireSize = LitBonfireList.Count;
                writer.Write(bonfireSize);
                foreach (Vector2 bonfire in LitBonfireList)
                {
                    //Fuck it, i'm encoding each entry of slain as a Vector2. It's probably more sane than doing it byte by byte.
                    writer.WriteVector2(bonfire);
                }
                int markerSize = MapMarkers.Count;
                writer.Write(markerSize);
                foreach (KeyValuePair<Vector2, int> marker in MapMarkers)
                {
                    writer.WriteVector2(marker.Key);
                    writer.Write(marker.Value);
                }
                writer.Write(DwarvenContractsGiven);
            }
        }


        public override void NetReceive(BinaryReader reader)
        {
            isHellkiteDragonDead = reader.ReadBoolean();
            isOolacileSerpentDead = reader.ReadBoolean();
            CustomMap = reader.ReadBoolean();
            RemixMap = reader.ReadBoolean();
            OnlyAdventureMap = reader.ReadBoolean();
            bool priorExpandedAdventure = ExpandedAdventure;
            ExpandedAdventure = reader.ReadBoolean();
            SuperHardMode = reader.ReadBoolean();
            PrimordialAge = reader.ReadBoolean();
            AbyssPortalLocation = reader.ReadVector2();

            // MP CLIENT FIX: PreUpdatePlayers' first-tick init computes ExpandedAdventure locally via
            // CheckForExpandedAdventure(), which reads Main.ActiveWorldFileData.UniqueId — likely empty on a
            // joining client (only the host loads the .wld). If that local guess is wrong, every ScriptedEvent
            // (including hardcoded ones like the EoW intro) gets constructed at the WRONG (legacy, untransformed)
            // position for that client only — the host sees it fine, the client's ring is 200/400 tiles off and
            // effectively unfindable. This is the authoritative server value arriving late; if it differs from
            // whatever local guess was already baked into events, rebuild them now so the client catches up.
            // Client-only: the host/singleplayer machine is the source of truth NetSend reads from, not a receiver.
            // CAVEAT: InitializeScriptedEvents() resets each event's "already completed" tracking to false (it's
            // meant to run exactly once at load). NetSend fires during the early join handshake, before the client
            // has control, so in practice nothing could have been completed yet — but if this rebuild is ever
            // retriggered later in a session it WOULD spuriously un-complete events. Safe as currently gated
            // (fires at most once, only when the value actually changes), but don't call this pairing casually
            // elsewhere without re-checking that assumption.
            if (Main.netMode == NetmodeID.MultiplayerClient && ExpandedAdventure != priorExpandedAdventure)
            {
                BossIDsAndCoordinatesInternal = null;
                tsorcScriptedEvents.InitializeScriptedEvents();
                tsorcScriptedEvents.LoadDynamicEvents();
            }

            int slainSize = reader.ReadInt32();
            for (int i = 0; i < slainSize; i++)
            {
                Vector2 readData = reader.ReadVector2();
                if (NewSlain.ContainsKey(new NPCDefinition((int)readData.X)))
                {
                    NewSlain[new NPCDefinition((int)readData.X)] = (int)readData.Y;
                }
                else
                {
                    NewSlain.Add(new NPCDefinition((int)readData.X), (int)readData.Y);
                }
            }

            int bonfireSize = reader.ReadInt32();
            if (LitBonfireList == null)
            {
                LitBonfireList = new List<Vector2>();
            }

            for (int i = 0; i < bonfireSize; i++)
            {
                Vector2 bonfire = reader.ReadVector2();
                if (!LitBonfireList.Contains(bonfire))
                {
                    LitBonfireList.Add(bonfire);
                }
            }

            int markerSize = reader.ReadInt32();

            MapMarkers ??= new();
            for (int i = 0; i < markerSize; i++)
            {
                Vector2 markerKey = reader.ReadVector2();
                int markerValue = reader.ReadInt32();
                if (!MapMarkers.ContainsKey(markerKey))
                {
                    MapMarkers.Add(markerKey, markerValue);
                }
            }
            DwarvenContractsGiven = reader.ReadInt32();
        }

        public static bool JustPressed(Keys key)
        {
            return Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);
        }


        #region CampfireToBonfire (Is also Skelly Loot Cache replacement code)

        /// <summary>Removes a tree without WorldGen.KillTile's chop dust/sound/item drop - just silently clears
        /// tiles. Scans both up AND down the trunk from (x, y) since that's wherever the tree happened to be
        /// hit, not necessarily its base, clearing every contiguous trunk tile (mirrors how chopping any single
        /// point fells the whole tree). Used for terrain prep at world-load time, where a burst of trees
        /// visibly exploding as the player loads in reads as a bug, not deliberate clearing.</summary>
        private static void RemoveTreeSilently(int x, int y)
        {
            for (int direction = -1; direction <= 1; direction += 2)
            {
                int scanY = y;
                while (scanY >= 0 && scanY < Main.tile.Height)
                {
                    Tile tile = Main.tile[x, scanY];
                    if (tile == null || !tile.HasTile || !TileID.Sets.IsATreeTrunk[tile.TileType])
                    {
                        break;
                    }
                    tile.ClearTile();
                    scanY += direction;
                }
            }
        }

        /// <summary>Chops down any tree in the given box (silently - see RemoveTreeSilently). Called with a
        /// small box right at Emerald Herald's chosen spot AFTER the search - the search itself tolerates trees
        /// in the headroom (ignoreTrees), so this only ever needs to clear whatever tree actually ended up
        /// overlapping the one spot she's using, not a wide swath of forest around spawn.</summary>
        private static void ClearTreesInArea(int centerX, int centerY, int radiusX, int radiusY)
        {
            int minX = Math.Max(0, centerX - radiusX);
            int maxX = Math.Min(Main.maxTilesX - 1, centerX + radiusX);
            int minY = Math.Max(0, centerY - radiusY);
            int maxY = Math.Min(Main.maxTilesY - 1, centerY + radiusY);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    Tile tile = Main.tile[x, y];
                    if (tile != null && tile.HasTile && TileID.Sets.IsATreeTrunk[tile.TileType])
                    {
                        RemoveTreeSilently(x, y);
                    }
                }
            }
        }

        /// <summary>Places a 3-wide, 4-tall Bonfire Checkpoint with its bottom row flush against solid ground at
        /// (centerX, bottomY) - a 4-tall column of open air with the base's TALL frame at bottomY, sitting
        /// directly on top of the solid ground at bottomY+1 (not overwriting it). bottomY should be the OPEN
        /// row immediately above solid ground - e.g. what UsefulFunctions.TryFindBonfireGroundSpot returns.
        /// Refuses to place (returns false, no tiles touched) if any tile in the footprint (including bottomY)
        /// is already occupied.</summary>
        private static bool PlaceBonfireCheckpoint(int centerX, int bottomY)
        {
            if (centerX < 5 || centerX > Main.maxTilesX - 5 || bottomY < 5 || bottomY > Main.maxTilesY - 5)
            {
                return false;
            }

            // Clear obstructions out of the footprint first: decorative junk (grass tufts, flowers, vines) that
            // scatters across basically all natural terrain, and trees, which the ground-search deliberately
            // allows through here (see TryFindBonfireGroundSpot's ignoreTrees search) rather than requiring
            // already-tree-free ground, which forest terrain may never offer within range. Chopping one trunk
            // tile fells the whole tree, so this doesn't need to walk the full trunk height itself.
            for (int i = centerX - 1; i < centerX + 2; i++)
            {
                for (int j = bottomY - 3; j <= bottomY; j++)
                {
                    Tile junkTile = Main.tile[i, j];
                    bool isTree = junkTile != null && junkTile.HasTile && TileID.Sets.IsATreeTrunk[junkTile.TileType];
                    bool isDecoration = junkTile != null && junkTile.HasTile && !Main.tileSolid[junkTile.TileType];
                    if (isTree)
                    {
                        RemoveTreeSilently(i, j);
                    }
                    else if (isDecoration)
                    {
                        WorldGen.KillTile(i, j, false, false, true);
                    }
                }
            }

            // All 4 rows (bottomY-3 .. bottomY) are open air that the structure will occupy - bottomY+1, the
            // solid ground itself, is left untouched as the actual floor underneath.
            bool footprintClear = true;
            for (int i = centerX - 1; i < centerX + 2; i++)
            {
                for (int j = bottomY - 3; j <= bottomY; j++)
                {
                    if (Main.tile[i, j] == null)
                    {
                        Main.tile[i, j].ClearTile();
                    }
                    if (Main.tile[i, j].HasTile || Main.tile[i, j].LiquidAmount > 0)
                    {
                        footprintClear = false;
                    }
                }
                if (Main.tile[i, bottomY + 1] == null)
                {
                    Main.tile[i, bottomY + 1].ClearTile();
                }
            }

            if (!footprintClear)
            {
                return false;
            }

            ushort type = (ushort)ModContent.TileType<Tiles.BonfireCheckpoint>();
            for (int k = -3; k <= 0; k++)
            {
                short frameY = (short)((3 + k) * 18);

                Tile tile = Main.tile[centerX - 1, bottomY + k];
                tile.HasTile = true;
                tile.TileFrameY = frameY;
                tile.TileFrameX = 0;
                tile.TileType = type;

                tile = Main.tile[centerX, bottomY + k];
                tile.HasTile = true;
                tile.TileFrameY = frameY;
                tile.TileFrameX = 18;
                tile.TileType = type;

                tile = Main.tile[centerX + 1, bottomY + k];
                tile.HasTile = true;
                tile.TileFrameY = frameY;
                tile.TileFrameX = 36;
                tile.TileType = type;
            }

            return true;
        }

        public static void PlaceModdedTiles()
        {
            Mod mod = ModContent.GetInstance<tsorcRevamp>();
            for (int x = 0; x < Main.maxTilesX - 2; x++)
            {
                for (int y = 0; y < Main.maxTilesY - 2; y++)
                {

                    Tile worldTile = Framing.GetTileSafely(x, y);

                    //Campfire to Bonfire
                    if (worldTile.HasTile && worldTile.TileType == TileID.Campfire)
                    {

                        //kill the space above the campfire, to remove vines and such
                        for (int q = 0; q < 3; q++)
                        {
                            for (int w = -2; w < 2; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }
                        Dust.QuickBox(new Vector2(x + 1, y + 1) * 16, new Vector2(x + 2, y + 2) * 16, 2, Color.YellowGreen, null);
                        //WorldGen.Place3x4(x + 1, y + 1, (ushort)ModContent.TileType<Tiles.BonfireCheckpoint>(), 0);

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.BonfireCheckpoint>();
                        //reimplement WorldGen.Place3x4 minus SolidTile2 checking because this game is fucked 
                        {
                            if (x + 1 < 5 || x + 1 > Main.maxTilesX - 5 || y + 1 < 5 || y + 1 > Main.maxTilesY - 5)
                            {
                                return;
                            }
                            bool flag = true;
                            for (int i = x + 1 - 1; i < x + 1 + 2; i++)
                            {
                                for (int j = y + 1 - 3; j < y + 1 + 1; j++)
                                {
                                    if (Main.tile[i, j] == null)
                                    {
                                        Main.tile[i, j].ClearTile();
                                    }
                                    if (Main.tile[i, j].HasTile)
                                    {
                                        flag = false;
                                    }
                                }
                                if (Main.tile[i, y + 1 + 1] == null)
                                {
                                    Main.tile[i, y + 1 + 1].ClearTile();
                                }
                            }
                            if (flag)
                            {
                                int num = style * 54;
                                for (int k = -3; k <= 0; k++)
                                {
                                    short frameY = (short)((3 + k) * 18);
                                    Tile tile = Main.tile[x + 1 - 1, y + 1 + k];
                                    tile.HasTile = true;
                                    tile.TileFrameY = frameY;
                                    tile.TileFrameX = (short)num;
                                    tile.TileType = type;
                                    tile = Main.tile[x + 1, y + 1 + k];
                                    tile.HasTile = true;
                                    tile.TileFrameY = frameY;
                                    tile.TileFrameX = (short)(num + 18);
                                    tile.TileType = type;
                                    tile = Main.tile[x + 1 + 1, y + 1 + k];
                                    tile.HasTile = true;
                                    tile.TileFrameY = frameY;
                                    tile.TileFrameX = (short)(num + 36);
                                    tile.TileType = type;
                                }
                            }

                        }
                    }

                    //Slime blocks to SkullLeft - SlimeBlock-PinkSlimeBlock (I tried to stick right and lefts together but the code refuses to work for both, I swear I'm not just being dumb) 
                    if (worldTile.HasTile && worldTile.TileType == TileID.PinkSlimeBlock && Main.tile[x - 1, y].TileType == TileID.SlimeBlock)
                    {

                        //kill the space the skull occupies, to remove vines and such
                        for (int q = -1; q < 1; q++)
                        {
                            for (int w = -1; w < 1; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }
                        //WorldGen.Place3x4(x + 1, y + 1, (ushort)ModContent.TileType<Tiles.BonfireCheckpoint>(), 0);

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkullL>();
                        //reimplement WorldGen.Place2x2 minus SolidTile2 checking
                        if (x < 5 || x > Main.maxTilesX - 5 || y < 5 || y > Main.maxTilesY - 5)
                        {
                            return;
                        }
                        short num = 0;
                        bool flag = true;
                        for (int i = x - 1; i < x + 1; i++)
                        {
                            for (int j = y - 1; j < y + 1; j++)
                            {
                                if (Main.tile[i, j] == null)
                                {
                                    Main.tile[i, j].ClearTile();
                                }
                                if (Main.tile[i, j].HasTile)
                                {
                                    flag = false;
                                }
                            }
                            if (Main.tile[i, y + 1] == null)
                            {
                                Main.tile[i, y + 1].ClearTile();
                            }
                        }
                        if (flag)
                        {
                            short num2 = (short)(36 * style);
                            Tile tile = Main.tile[x - 1, y - 1];
                            tile.HasTile = true;
                            tile.TileFrameY = num;
                            tile.TileFrameX = num2;
                            tile.TileType = type;
                            tile = Main.tile[x, y - 1];
                            tile.HasTile = true;
                            tile.TileFrameY = num;
                            tile.TileFrameX = (short)(num2 + 18);
                            tile.TileType = type;
                            tile = Main.tile[x - 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = (short)(num + 18);
                            tile.TileFrameX = num2;
                            tile.TileType = type;
                            tile = worldTile;
                            tile.HasTile = true;
                            tile.TileFrameY = (short)(num + 18);
                            tile.TileFrameX = (short)(num2 + 18);
                            tile.TileType = type;
                        }
                    }

                    //Slime block to SkullRight - PinkSlimeBlock-SlimeBlock
                    if (worldTile.HasTile && worldTile.TileType == TileID.SlimeBlock && Main.tile[x - 1, y].TileType == TileID.PinkSlimeBlock)
                    {

                        //kill the space the skull occupies, to remove vines and such
                        for (int q = -1; q < 1; q++)
                        {
                            for (int w = -1; w < 1; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }
                        //WorldGen.Place3x4(x + 1, y + 1, (ushort)ModContent.TileType<Tiles.BonfireCheckpoint>(), 0);

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkullR>();
                        //reimplement WorldGen.Place2x2 minus SolidTile2 checking
                        if (x < 5 || x > Main.maxTilesX - 5 || y < 5 || y > Main.maxTilesY - 5)
                        {
                            return;
                        }
                        short num = 0;
                        bool flag = true;
                        for (int i = x - 1; i < x + 1; i++)
                        {
                            for (int j = y - 1; j < y + 1; j++)
                            {
                                if (Main.tile[i, j] == null)
                                {
                                    Main.tile[i, j].ClearTile();
                                }
                                if (Main.tile[i, j].HasTile)
                                {
                                    flag = false;
                                }
                            }
                            if (Main.tile[i, y + 1] == null)
                            {
                                Main.tile[i, y + 1].ClearTile();
                            }
                        }
                        if (flag)
                        {
                            short num2 = (short)(36 * style);
                            Tile tile = Main.tile[x - 1, y - 1];
                            tile.HasTile = true;
                            tile.TileFrameY = num;
                            tile.TileFrameX = num2;
                            tile.TileType = type;
                            tile = Main.tile[x, y - 1];
                            tile.HasTile = true;
                            tile.TileFrameY = num;
                            tile.TileFrameX = (short)(num2 + 18);
                            tile.TileType = type;
                            tile = Main.tile[x - 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = (short)(num + 18);
                            tile.TileFrameX = num2;
                            tile.TileType = type;
                            tile = worldTile;
                            tile.HasTile = true;
                            tile.TileFrameY = (short)(num + 18);
                            tile.TileFrameX = (short)(num2 + 18);
                            tile.TileType = type;
                        }
                    }

                    //Stucco blocks to SkellyLeft - GreyStucco-GreenStuccoBlock-GreyStuccoBlock
                    if (worldTile.HasTile && worldTile.TileType == TileID.GreenStucco && Main.tile[x + 1, y].TileType == TileID.GrayStucco && Main.tile[x - 1, y].TileType == TileID.GrayStucco)
                    {

                        //kill the space the skelly occupies, to remove vines and such
                        for (int q = -1; q < 2; q++)
                        {
                            for (int w = 0; w < 1; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkellyL>();
                        //reimplement WorldGen.Place3x1 minus SolidTile2
                        if (x < 5 || x > Main.maxTilesX - 5 || y < 5 || y > Main.maxTilesY - 5)
                        {
                            return;
                        }
                        bool flag = true;
                        for (int i = x - 1; i < x + 2; i++)
                        {
                            if (Main.tile[i, y] == null)
                            {
                                Main.tile[i, y].ClearTile();
                            }
                            if (Main.tile[i, y].HasTile)
                            {
                                flag = false;
                            }
                            if (Main.tile[i, y + 1] == null)
                            {
                                Main.tile[i, y + 1].ClearTile();
                            }
                        }
                        if (flag)
                        {
                            short num = (short)(54 * style);
                            Tile tile = Main.tile[x - 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = num;
                            tile.TileType = type;
                            tile = worldTile;
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = (short)(num + 18);
                            tile.TileType = type;
                            tile = Main.tile[x + 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = (short)(num + 36);
                            tile.TileType = type;
                        }
                    }

                    //Stucco blocks to SkellyRight - GreenStucco-GreyStuccoBlock-GreenStuccoBlock
                    if (worldTile.HasTile && worldTile.TileType == TileID.GrayStucco && Main.tile[x + 1, y].TileType == TileID.GreenStucco && Main.tile[x - 1, y].TileType == TileID.GreenStucco)
                    {

                        //kill the space the skelly occupies, to remove vines and such
                        for (int q = -1; q < 2; q++)
                        {
                            for (int w = 0; w < 1; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkellyR>();
                        //reimplement WorldGen.Place3x1 minus SolidTile2
                        if (x < 5 || x > Main.maxTilesX - 5 || y < 5 || y > Main.maxTilesY - 5)
                        {
                            return;
                        }
                        bool flag = true;
                        for (int i = x - 1; i < x + 2; i++)
                        {
                            if (Main.tile[i, y] == null)
                            {
                                Main.tile[i, y].ClearTile();
                            }
                            if (Main.tile[i, y].HasTile)
                            {
                                flag = false;
                            }
                            if (Main.tile[i, y + 1] == null)
                            {
                                Main.tile[i, y + 1].ClearTile();
                            }
                        }
                        if (flag)
                        {
                            short num = (short)(54 * style);
                            Tile tile = Main.tile[x - 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = num;
                            tile.TileType = type;
                            tile = worldTile;
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = (short)(num + 18);
                            tile.TileType = type;
                            tile = Main.tile[x + 1, y];
                            tile.HasTile = true;
                            tile.TileFrameY = 0;
                            tile.TileFrameX = (short)(num + 36);
                            tile.TileType = type;
                        }
                    }

                    //Confetti blocks to SkellyHangingUp (wrists chained) - Confetti Block
                    if (worldTile.HasTile && worldTile.TileType == TileID.Confetti)
                    {

                        //kill the space the skelly occupies, to remove vines and such
                        for (int q = -1; q < 2; q++)
                        {
                            for (int w = -1; w < 2; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkellyWall1>();
                        //reimplement WorldGen.Place3x3Wall
                        int num = x - 1;
                        int num2 = y - 1;
                        bool flag = true;
                        for (int i = num; i < num + 3; i++)
                        {
                            for (int j = num2; j < num2 + 3; j++)
                            {
                                if (Main.tile[i, j].HasTile || Main.tile[i, j].WallType == 0)
                                {
                                    flag = false;
                                    break;
                                }
                            }
                        }
                        if (!flag)
                        {
                            return;
                        }
                        int num3 = 0;
                        while (style > 35)
                        {
                            num3++;
                            style -= 36;
                        }
                        int num4 = style * 54;
                        int num5 = num3 * 54;
                        for (int k = num; k < num + 3; k++)
                        {
                            for (int l = num2; l < num2 + 3; l++)
                            {
                                Tile tile = Main.tile[k, l];
                                tile.HasTile = true;
                                tile.TileType = type;
                                tile.TileFrameX = (short)(num4 + 18 * (k - num));
                                tile.TileFrameY = (short)(num5 + 18 * (l - num2));
                            }
                        }
                    }

                    //Confetti blocks to SkellyHangingDown (ankles chained) - Confetti Black Block (aka Midnight Confetti Block)
                    if (worldTile.HasTile && worldTile.TileType == TileID.ConfettiBlack)
                    {

                        //kill the space the skelly occupies, to remove vines and such
                        for (int q = -1; q < 2; q++)
                        {
                            for (int w = -1; w < 2; w++)
                            {
                                WorldGen.KillTile(x + q, y + w, false, false, true);
                            }
                        }

                        int style = 0;
                        ushort type = (ushort)ModContent.TileType<Tiles.SoulSkellyWall2>();
                        //reimplement WorldGen.Place3x3Wall
                        int num = x - 1;
                        int num2 = y - 1;
                        bool flag = true;
                        for (int i = num; i < num + 3; i++)
                        {
                            for (int j = num2; j < num2 + 3; j++)
                            {
                                if (Main.tile[i, j].HasTile || Main.tile[i, j].WallType == 0)
                                {
                                    flag = false;
                                    break;
                                }
                            }
                        }
                        if (!flag)
                        {
                            return;
                        }
                        int num3 = 0;
                        while (style > 35)
                        {
                            num3++;
                            style -= 36;
                        }
                        int num4 = style * 54;
                        int num5 = num3 * 54;
                        for (int k = num; k < num + 3; k++)
                        {
                            for (int l = num2; l < num2 + 3; l++)
                            {
                                Tile tile = Main.tile[k, l];
                                tile.HasTile = true;
                                tile.TileType = type;
                                tile.TileFrameX = (short)(num4 + 18 * (k - num));
                                tile.TileFrameY = (short)(num5 + 18 * (l - num2));
                            }
                        }
                    }

                }
            }
            for (int i = 0; i < 400; i++)
            {
                if (Main.item[i].type == ItemID.Campfire && Main.item[i].active)
                {
                    Main.item[i].active = false; //delete ground items (in this case campfires)
                }
            }
        }

        // Full 2x2 TEdit markers: slime/slime above pink/pink gives a Proud Knight soul,
        // and pink/pink above slime/slime gives a Brave Warrior soul. Their reward is encoded
        // in the resulting tile type, so no coordinate entry is needed.
        private static void ConvertSoulRewardSkullMarkers()
        {
            for (int x = 1; x < Main.maxTilesX - 1; x++)
            {
                for (int y = 1; y < Main.maxTilesY - 1; y++)
                {
                    Tile topLeft = Main.tile[x, y];
                    if (!topLeft.HasTile || (topLeft.TileType != TileID.SlimeBlock && topLeft.TileType != TileID.PinkSlimeBlock))
                        continue;

                    Tile topRight = Main.tile[x + 1, y];
                    Tile bottomLeft = Main.tile[x, y + 1];
                    Tile bottomRight = Main.tile[x + 1, y + 1];
                    ushort otherType = topLeft.TileType == TileID.SlimeBlock ? TileID.PinkSlimeBlock : TileID.SlimeBlock;
                    if (!topRight.HasTile || topRight.TileType != topLeft.TileType
                        || !bottomLeft.HasTile || bottomLeft.TileType != otherType
                        || !bottomRight.HasTile || bottomRight.TileType != otherType)
                        continue;

                    ushort skullType = (ushort)(topLeft.TileType == TileID.SlimeBlock
                        ? ModContent.TileType<Tiles.ProudKnightSoulSkull>()
                        : ModContent.TileType<Tiles.BraveWarriorSoulSkull>());
                    for (int dx = 0; dx < 2; dx++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            Tile part = Main.tile[x + dx, y + dy];
                            part.TileType = skullType;
                            part.TileFrameX = (short)(dx * 18);
                            part.TileFrameY = (short)(dy * 18);
                        }
                    }
                }
            }
        }

        // Remove the retired Wasp Gun skull from both fresh and already-converted adventure maps.
        // Its cache coordinate is in legacy 2000-tile world space.
        private static void RemoveWaspGunSoulSkull()
        {
            Point position = ExpandedWorldTransform.MapTile(5832, 1531);
            int x = position.X;
            int y = position.Y;
            if (!WorldGen.InWorld(x + 1, y + 1)) return;

            Tile topLeft = Main.tile[x, y];
            ushort skullLeft = (ushort)ModContent.TileType<Tiles.SoulSkullL>();
            ushort skullRight = (ushort)ModContent.TileType<Tiles.SoulSkullR>();
            bool isSkull = topLeft.HasTile && (topLeft.TileType == skullLeft || topLeft.TileType == skullRight)
                && topLeft.TileFrameX % 36 == 0 && topLeft.TileFrameY == 0;
            if (isSkull)
            {
                for (int dx = 0; dx < 2 && isSkull; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        Tile part = Main.tile[x + dx, y + dy];
                        if (!part.HasTile || part.TileType != topLeft.TileType
                            || part.TileFrameX != topLeft.TileFrameX + dx * 18 || part.TileFrameY != dy * 18)
                        {
                            isSkull = false;
                            break;
                        }
                    }
                }
            }

            if (isSkull)
            {
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        Main.tile[x + dx, y + dy].ClearTile();
            }
            else
            {
                Tile bottomLeft = Main.tile[x, y + 1];
                Tile bottomRight = Main.tile[x + 1, y + 1];
                bool isMarker = bottomLeft.HasTile && bottomRight.HasTile
                    && ((bottomLeft.TileType == TileID.SlimeBlock && bottomRight.TileType == TileID.PinkSlimeBlock)
                        || (bottomLeft.TileType == TileID.PinkSlimeBlock && bottomRight.TileType == TileID.SlimeBlock));
                if (!isMarker) return;

                bottomLeft.ClearTile();
                bottomRight.ClearTile();
            }

            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendTileSquare(-1, x + 1, y + 1, 4);
        }

        public static void BuildSoapstones()
        {
            string jsonPath = "tsorcRevamp/Localization/tsorcSoapstones_" + Language.ActiveCulture.Name + ".json";
            string RemixjsonPath = "tsorcRevamp/Localization/tsorcRemixSoapstones_" + Language.ActiveCulture.Name + ".json";
            if (Language.ActiveCulture.Name != "zh-Hans" && Language.ActiveCulture.Name != "en-US" && Language.ActiveCulture.Name != "ru-RU")
            {
                jsonPath = "tsorcRevamp/Localization/tsorcSoapstones_en-US.json";
                RemixjsonPath = "tsorcRevamp/Localization/tsorcRemixSoapstones_en-US.json";
            }
            tsorcRevamp mod = ModContent.GetInstance<tsorcRevamp>();

            bool skipRead = false;

            foreach (KeyValuePair<int, TileEntity> entity in TileEntity.ByID)
            {
                if (entity.Value.type == ModContent.TileEntityType<SoapstoneTileEntity>())
                {
                    skipRead = true;
                    break;
                }
            }
            if (!skipRead)
            {
                mod.Logger.Info("Attempting to read soapstone JSON");

                for (int x = 0; x < Main.maxTilesX - 2; x++)
                {
                    for (int y = 0; y < Main.maxTilesY - 2; y++)
                    {
                        Tile worldTile = Framing.GetTileSafely(x, y);
                        if (worldTile.HasTile && (worldTile.TileType == TileID.Signs || worldTile.TileType == TileID.AnnouncementBox))
                        {
                            for (int q = x; q < x + 2; q++)
                            {
                                for (int w = y; w < y + 2; w++)
                                {
                                    WorldGen.KillTile(q, w);
                                }
                            }
                        }
                    }
                }
                for (int i = 0; i < 400; i++)
                {
                    if ((Main.item[i].type == ItemID.Sign || Main.item[i].type == ItemID.AnnouncementBox) && Main.item[i].active)
                    {
                        Main.item[i].active = false; //delete ground items
                    }
                }
                for (int i = 0; i < Main.maxDust; i++)
                {
                    Main.dust[i].active = false;
                }

                Byte[] jsonBytes = ModContent.GetFileBytes(jsonPath);
                if (RemixMap)
                {
                    jsonBytes = null;
                    jsonBytes = ModContent.GetFileBytes(RemixjsonPath);
                }

                string bigJson = System.Text.Encoding.UTF8.GetString(jsonBytes);

                List<SignJSONSerializable> texts = UsefulFunctions.DeserializeMultiple<SignJSONSerializable>(bigJson).ToList();
                ApplyLocationNameFallback(texts, RemixMap ? RemixjsonPath : jsonPath);

                foreach (SignJSONSerializable sign in texts)
                {
                    if (sign.retired)
                    {
                        continue;
                    }

                    //Signs retired on the expanded map only. Legacy adventure and the expanded map share this JSON,
                    //so deleting the entry would drop the sign from both; this skips placement on expanded alone.
                    if (sign.skipOnExpanded && ExpandedWorldTransform.Active)
                    {
                        continue;
                    }

                    //Opposite of skipOnExpanded: sign only exists on the expanded map, skip it on legacy/remix.
                    if (sign.expandedOnly && !ExpandedWorldTransform.Active)
                    {
                        continue;
                    }

                    //Soapstone JSON coords are legacy (2000-space). On the expanded world, route them through the
                    //transform (+200/+400) so they land at the shifted sign positions; identity on legacy/remix.
                    //expandedOnly signs are authored natively in expanded-space, so they bypass the transform.
                    int locX;
                    int locY;

                    if (sign.expandedOnly)
                    {
                        locX = sign.tileX;
                        locY = sign.tileY;
                    }
                    else
                    {
                        Microsoft.Xna.Framework.Point mapped = ExpandedWorldTransform.MapTile(sign.tileX, sign.tileY);
                        locX = mapped.X;
                        locY = mapped.Y;
                    }
                    //Dust.QuickBox(new Vector2(locX, locY) * 16, new Vector2(locX + 1, locY + 1) * 16, 2, Color.YellowGreen, null);



                    Tile tile = Framing.GetTileSafely(locX, locY);
                    if (tile.TileType != ModContent.TileType<SoapstoneTile>())
                    {

                        //tip: i am so fucking mad
                        if (!tile.HasTile) tile.HasTile = true;
                        tile.TileType = (ushort)ModContent.TileType<SoapstoneTile>();
                        tile.TileFrameX = 0;
                        tile.TileFrameY = 0;
                        tile.TileFrameNumber = 0;

                        ModContent.GetInstance<SoapstoneTileEntity>().Place(locX, locY);
                        if (TileUtils.TryGetTileEntityAs(locX, locY, out SoapstoneTileEntity entity))
                        {
                            entity.text = sign.text;
                            entity.textWidth = sign.textWidth;
                            entity.style = sign.style;
                            entity.category = string.IsNullOrWhiteSpace(sign.category) ? null : sign.category.Trim();
                            entity.locationName = string.IsNullOrWhiteSpace(sign.locationName) ? null : sign.locationName.Trim();
                        }
                    }
                }
            }
            else
            {
                // Soapstone tiles already exist in the world. Don't re-place tiles, but DO re-apply
                // JSON-side metadata (text, textWidth, category, locationName) so author edits in the
                // JSON propagate to existing worlds on next load. Per-world state (read, hidden) is
                // preserved.
                mod.Logger.Info("Soapstones present. Re-syncing metadata from JSON.");

                Byte[] jsonBytes = ModContent.GetFileBytes(jsonPath);
                if (RemixMap)
                {
                    jsonBytes = null;
                    jsonBytes = ModContent.GetFileBytes(RemixjsonPath);
                }
                string bigJson = System.Text.Encoding.UTF8.GetString(jsonBytes);

                List<SignJSONSerializable> texts = UsefulFunctions.DeserializeMultiple<SignJSONSerializable>(bigJson).ToList();
                ApplyLocationNameFallback(texts, RemixMap ? RemixjsonPath : jsonPath);

                // Build a coord lookup of existing soapstone entities.
                Dictionary<(int, int), SoapstoneTileEntity> existing = new();
                foreach (KeyValuePair<int, TileEntity> kv in TileEntity.ByID)
                {
                    if (kv.Value is SoapstoneTileEntity se)
                        existing[(se.Position.X, se.Position.Y)] = se;
                }

                int placedCount = 0;
                int skippedOccupiedCount = 0;
                foreach (SignJSONSerializable sign in texts)
                {
                    if (sign.retired)
                    {
                        continue;
                    }

                    //Retired on expanded (see the fresh-place path above). Skipped before the coord mapping so a
                    //re-sync never re-places one of these on a world that already dropped them.
                    if (sign.skipOnExpanded && ExpandedWorldTransform.Active)
                    {
                        continue;
                    }

                    //Opposite of skipOnExpanded: sign only exists on the expanded map, skip it on legacy/remix.
                    if (sign.expandedOnly && !ExpandedWorldTransform.Active)
                    {
                        continue;
                    }

                    //Legacy (2000-space) JSON coords -> current-world coords (+200/+400 on expanded, identity else).
                    //expandedOnly signs are authored natively in expanded-space, so they bypass the transform.
                    int locX;
                    int locY;

                    if (sign.expandedOnly)
                    {
                        locX = sign.tileX;
                        locY = sign.tileY;
                    }
                    else
                    {
                        Microsoft.Xna.Framework.Point mapped = ExpandedWorldTransform.MapTile(sign.tileX, sign.tileY);
                        locX = mapped.X;
                        locY = mapped.Y;
                    }

                    if (existing.TryGetValue((locX, locY), out SoapstoneTileEntity entity))
                    {
                        entity.text = sign.text;
                        entity.textWidth = sign.textWidth;
                        entity.style = sign.style;
                        entity.category = string.IsNullOrWhiteSpace(sign.category) ? null : sign.category.Trim();
                        entity.locationName = string.IsNullOrWhiteSpace(sign.locationName) ? null : sign.locationName.Trim();
                        continue;
                    }

                    // No entity at these coords. Only place a new soapstone if the tile is empty
                    // (don't overwrite player-built blocks, chests, etc.).
                    Tile tile = Framing.GetTileSafely(locX, locY);
                    if (tile.HasTile)
                    {
                        skippedOccupiedCount++;
                        mod.Logger.Warn($"Soapstone JSON entry at ({sign.tileX},{sign.tileY}) [mapped ({locX},{locY})] skipped: tile occupied by type {tile.TileType}.");
                        continue;
                    }

                    tile.HasTile = true;
                    tile.TileType = (ushort)ModContent.TileType<SoapstoneTile>();
                    tile.TileFrameX = 0;
                    tile.TileFrameY = 0;
                    tile.TileFrameNumber = 0;

                    ModContent.GetInstance<SoapstoneTileEntity>().Place(locX, locY);
                    if (TileUtils.TryGetTileEntityAs(locX, locY, out SoapstoneTileEntity newEntity))
                    {
                        newEntity.text = sign.text;
                        newEntity.textWidth = sign.textWidth;
                        newEntity.style = sign.style;
                        newEntity.category = string.IsNullOrWhiteSpace(sign.category) ? null : sign.category.Trim();
                        newEntity.locationName = string.IsNullOrWhiteSpace(sign.locationName) ? null : sign.locationName.Trim();
                        placedCount++;
                    }
                }
                if (placedCount > 0 || skippedOccupiedCount > 0)
                    mod.Logger.Info($"Soapstone re-sync: placed {placedCount} new, skipped {skippedOccupiedCount} occupied.");

                // Keep retired records in JSON so existing worlds can remove the old sign in every map variant.
                // Match its position and tile-entity type; saved text may be from a different language.
                int retiredSignCount = 0;
                foreach (SignJSONSerializable sign in texts)
                {
                    if (!sign.retired)
                    {
                        continue;
                    }

                    Microsoft.Xna.Framework.Point retired = sign.expandedOnly
                        ? new Microsoft.Xna.Framework.Point(sign.tileX, sign.tileY)
                        : ExpandedWorldTransform.MapTile(sign.tileX, sign.tileY);
                    if (TileUtils.TryGetTileEntityAs(retired.X, retired.Y, out SoapstoneTileEntity retiredEntity))
                    {
                        // A sign this save has already read means its replacement scene must not play later.
                        if (retiredEntity.read)
                        {
                            NPCs.Special.StoryCutscenes.NoteRetiredSignRead(sign.tileX, sign.tileY);
                        }

                        WorldGen.KillTile(retired.X, retired.Y, noItem: true);
                        retiredSignCount++;
                    }
                }
                if (retiredSignCount > 0)
                    mod.Logger.Info($"Soapstone re-sync: removed {retiredSignCount} retired soapstone(s).");

                // Stale-sign sweep, expanded map only. A world played BEFORE a sign was retired (skipOnExpanded)
                // or relocated (override table) still has the old soapstone sitting there, and the loop above only
                // ever adds - so without this a retired sign lingers forever and a moved one shows up twice.
                // Runs every load; it is idempotent, since a cleaned position simply has nothing left to match.
                if (ExpandedWorldTransform.Active)
                {
                    // Each candidate is a position that should now be empty, plus the exact text the sign we are
                    // retiring had. The text must match before anything is removed, so a coord collision with an
                    // unrelated soapstone can only ever be a no-op.
                    List<(int locX, int locY, string expectedText)> stale = new();

                    foreach (SignJSONSerializable sign in texts)
                    {
                        if (!sign.skipOnExpanded)
                        {
                            continue;
                        }

                        Microsoft.Xna.Framework.Point retired = ExpandedWorldTransform.MapTile(sign.tileX, sign.tileY);
                        stale.Add((retired.X, retired.Y, sign.text));
                    }

                    // A relocated sign's old home is wherever the bare formula would have put it. Covers "move"
                    // entries and "fix" entries alike - both mean the pre-override position now holds a wrong sign.
                    foreach ((int legacyX, int legacyY) in ExpandedWorldTransform.OverriddenLegacyCoords)
                    {
                        SignJSONSerializable moved = texts.Find(s => s.tileX == legacyX && s.tileY == legacyY);
                        if (moved == null)
                        {
                            continue;
                        }

                        Microsoft.Xna.Framework.Point oldSpot = ExpandedWorldTransform.FormulaOnlyMapTile(legacyX, legacyY);
                        stale.Add((oldSpot.X, oldSpot.Y, moved.text));
                    }

                    int retiredCount = 0;

                    foreach ((int locX, int locY, string expectedText) in stale)
                    {
                        if (!TileUtils.TryGetTileEntityAs(locX, locY, out SoapstoneTileEntity old))
                        {
                            continue;
                        }

                        if (old.text != expectedText)
                        {
                            continue;
                        }

                        WorldGen.KillTile(locX, locY, noItem: true);
                        retiredCount++;
                    }

                    if (retiredCount > 0)
                        mod.Logger.Info($"Soapstone re-sync: retired {retiredCount} stale soapstone(s) left by an earlier world load.");
                }
            }
        }

        /// <summary>
        /// Fills in <c>locationName</c> from the en-US file for any record whose own locale left it blank.
        /// <para>
        /// <c>category</c> is a code token and is authored in English in every locale file, but <c>locationName</c>
        /// is display text that the ru-RU / zh-Hans files were never given - so without this, no location banner
        /// and no map marker fires at all outside English. An English banner beats no banner, and a translated
        /// name in the locale file always wins, so this quietly stops mattering as translations land.
        /// </para>
        /// </summary>
        private static void ApplyLocationNameFallback(List<SignJSONSerializable> texts, string loadedPath)
        {
            // Already reading the English file (en-US, or any locale without its own soapstone set).
            if (loadedPath.Contains("_en-US"))
            {
                return;
            }

            string fallbackPath = "tsorcRevamp/Localization/tsorcSoapstones_en-US.json";
            if (RemixMap)
            {
                fallbackPath = "tsorcRevamp/Localization/tsorcRemixSoapstones_en-US.json";
            }

            Byte[] fallbackBytes = ModContent.GetFileBytes(fallbackPath);
            if (fallbackBytes == null)
            {
                return;
            }

            string fallbackJson = System.Text.Encoding.UTF8.GetString(fallbackBytes);
            List<SignJSONSerializable> englishTexts = UsefulFunctions.DeserializeMultiple<SignJSONSerializable>(fallbackJson).ToList();

            // Joined on the legacy tile coord, the same key the rest of the soapstone pipeline uses.
            Dictionary<(int, int), string> englishNames = new();

            foreach (SignJSONSerializable englishSign in englishTexts)
            {
                if (!string.IsNullOrWhiteSpace(englishSign.locationName))
                {
                    englishNames[(englishSign.tileX, englishSign.tileY)] = englishSign.locationName;
                }
            }

            int filledCount = 0;

            foreach (SignJSONSerializable sign in texts)
            {
                if (!string.IsNullOrWhiteSpace(sign.locationName))
                {
                    continue;
                }

                if (englishNames.TryGetValue((sign.tileX, sign.tileY), out string englishName))
                {
                    sign.locationName = englishName;
                    filledCount++;
                }
            }

            if (filledCount > 0)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Info(
                    $"Soapstones: filled {filledCount} untranslated locationName(s) from en-US ({loadedPath}).");
            }
        }

        public static void ReadSoapstonesIntoJson()
        {
            char separator = Path.DirectorySeparatorChar;
            string jsonPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcSoapstones.json";
            tsorcRevamp mod = ModContent.GetInstance<tsorcRevamp>();
            mod.Logger.Info("Attempting to write soapstone JSON");
            for (int x = 0; x < Main.maxTilesX - 2; x++)
            {
                for (int y = 0; y < Main.maxTilesY - 2; y++)
                {
                    Tile worldTile = Framing.GetTileSafely(x, y);
                    if (worldTile.HasTile && (worldTile.TileType == TileID.Signs || worldTile.TileType == TileID.AnnouncementBox))
                    {
                        string h = Main.sign[Sign.ReadSign(x, y, false)].text;
                        string result = Regex.Replace(h, @"\r\n?|\n", " --NEWLINE ");

                        SignJSONSerializable signJson = new();
                        signJson.text = result;
                        signJson.tileX = x;
                        signJson.tileY = y;
                        signJson.textWidth = SoapstoneMessage.DEFAULT_WIDTH;
                        signJson.style = SoapstoneMessage.DEFAULT_STYLE;

                        JsonSerializerOptions opt = new JsonSerializerOptions { WriteIndented = true };
                        string rawJson = JsonSerializer.Serialize(signJson, opt);
                        List<string> asList = new() { rawJson };
                        File.AppendAllLines(jsonPath, asList);
                        for (int q = x; q < x + 2; q++)
                        {
                            for (int w = y; w < y + 2; w++)
                            {
                                WorldGen.KillTile(q, w);
                            }
                        }
                    }
                }
            }
            for (int i = 0; i < 400; i++)
            {
                if ((Main.item[i].type == ItemID.Sign || Main.item[i].type == ItemID.AnnouncementBox) && Main.item[i].active)
                {
                    Main.item[i].active = false; //delete ground items
                }
            }
        }

        #endregion
        public static List<Vector2> GetActiveBonfires()
        {
            List<Vector2> BonfireList = new List<Vector2>();
            int bonfireType = ModContent.TileType<Tiles.BonfireCheckpoint>();

            //Only check every 3 tiles horizontally and every 4 vertically, since bonfires are 3x4 and we only want to add each of them once
            for (int i = 1; i < (Main.tile.Width - 1); i += 3)
            {
                for (int j = 1; j < (Main.tile.Height - 1); j += 4)
                {
                    //Check if each tile is a bonfire, and is the left frame, and does not have a bonfire above it (aka just the top left tile of a bonfire)
                    if (Main.tile[i, j] != null && Main.tile[i, j].HasTile && Main.tile[i, j].TileType == bonfireType)
                    {
                        if (Main.tile[i, j].TileFrameY / 74 != 0)
                        {
                            BonfireList.Add(new Vector2(i, j));
                        }
                    }
                }
            }

            return BonfireList;
        }

        /// <summary>Same scan as GetActiveBonfires, but WITHOUT the "must be lit" filter. Freshly-placed
        /// bonfires (via PlaceBonfireCheckpoint) start unlit, so GetActiveBonfires alone can't tell whether a
        /// spot already has one - using it for that would make every sandbox-bonfire target think nothing
        /// exists and rescan the whole map on every single world load, forever.</summary>
        private static List<Vector2> GetAllBonfireTiles()
        {
            List<Vector2> bonfireList = new List<Vector2>();
            int bonfireType = ModContent.TileType<Tiles.BonfireCheckpoint>();

            for (int i = 1; i < (Main.tile.Width - 1); i += 3)
            {
                for (int j = 1; j < (Main.tile.Height - 1); j += 4)
                {
                    if (Main.tile[i, j] != null && Main.tile[i, j].HasTile && Main.tile[i, j].TileType == bonfireType)
                    {
                        bonfireList.Add(new Vector2(i, j));
                    }
                }
            }

            return bonfireList;
        }

        /// <summary>One-time-per-successful-placement sandbox world-gen pass: seeds bonfires around the map so
        /// a sandbox character always has rest points within reach without needing to find/craft one first.
        /// One right next to Emerald Herald; four more on the surface (both ocean-edge beaches, plus a desert
        /// and a jungle spot - together roughly spanning the map's width); one per major underground biome in
        /// a cave-like opening (~6 tiles of headroom); three more spread through the underworld.
        ///
        /// Every target is independently idempotent via AnyBonfireNear, so a spot that fails to find valid
        /// ground (e.g. no clean opening within its search radius) just gets retried on the next world load
        /// instead of blocking the rest, and a target that already succeeded won't be re-attempted.
        ///
        /// NOT included: Hallow. It doesn't exist at world generation - it's created when Hardmode starts - so
        /// there's nothing to search for here yet. Adding it later would need its own hook into the
        /// hardmode-start moment rather than living in this world-load pass.
        /// </summary>
        private static void SpawnSandboxBonfires()
        {
            List<Vector2> existingBonfires = GetAllBonfireTiles();

            int heraldIndex = NPC.FindFirstNPC(ModContent.NPCType<NPCs.Friendly.EmeraldHerald>());
            int heraldAnchorX = heraldIndex >= 0 ? (int)(Main.npc[heraldIndex].Center.X / 16) : Main.spawnTileX;
            int heraldAnchorY = heraldIndex >= 0 ? (int)(Main.npc[heraldIndex].Center.Y / 16) : Main.spawnTileY;
            TryPlaceSandboxBonfire(existingBonfires, heraldAnchorX + 2, heraldAnchorY, 15, underground: false);

            int surfaceMinX = (int)(Main.maxTilesX * 0.12);
            int surfaceMaxX = (int)(Main.maxTilesX * 0.88);

            // Deep underground bonfires (biomes that also have a surface counterpart) deliberately search this
            // band - cavern layer down toward the underworld - rather than the shallow band right below the
            // surface. Both twins are also teleport waypoints once lit, so a spot just a few tiles under its
            // surface counterpart would undercut the whole point of going and finding the underground one -
            // this forces real vertical separation.
            int deepUndergroundMinY = (int)Main.rockLayer;
            int deepUndergroundMaxY = Main.UnderworldLayer - 100;

            // Every OTHER surface bonfire below must land at least this far (in tiles) from the player's own
            // bonfire - otherwise a small world's ocean-edge/biome search can easily turn up something only a
            // few dozen tiles from spawn, which defeats the point of it being a separate, distant destination.
            const int minSurfaceDistanceFromPlayer = 400;

            // --- Surface: ocean-edge beaches + desert + jungle + corruption/crimson, roughly spanning the
            // map's width ---
            if (TryFindEdgeBeachColumn(fromLeft: true, out int westX, out int westY))
            {
                TryPlaceSandboxBonfire(existingBonfires, westX, westY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }
            if (TryFindEdgeBeachColumn(fromLeft: false, out int eastX, out int eastY))
            {
                TryPlaceSandboxBonfire(existingBonfires, eastX, eastY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }

            bool foundDesertSurface = UsefulFunctions.TryFindSurfaceBiomeColumn(surfaceMinX, surfaceMaxX, 4, IsDesertTile, out int desertSurfX, out int desertSurfY);
            if (foundDesertSurface)
            {
                TryPlaceSandboxBonfire(existingBonfires, desertSurfX, desertSurfY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }

            bool foundJungleSurface = UsefulFunctions.TryFindSurfaceBiomeColumn(surfaceMinX, surfaceMaxX, 4, IsJungleTile, out int jungleSurfX, out int jungleSurfY);
            if (foundJungleSurface)
            {
                TryPlaceSandboxBonfire(existingBonfires, jungleSurfX, jungleSurfY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }

            // A world only ever generates one evil biome, never both - WorldGen.crimson says which.
            Func<ushort, bool> isEvilTile = WorldGen.crimson ? IsCrimsonTile : IsCorruptionTile;
            bool foundEvilSurface = UsefulFunctions.TryFindSurfaceBiomeColumn(surfaceMinX, surfaceMaxX, 4, isEvilTile, out int evilSurfX, out int evilSurfY);
            if (foundEvilSurface)
            {
                TryPlaceSandboxBonfire(existingBonfires, evilSurfX, evilSurfY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }

            // --- Sky: a floating platform well above the surface. No biome-tile check needed - up here, the
            // only solid ground that naturally exists at all IS a sky island. Horizontal position isn't tied
            // to anything else, so just scan the full map width.
            int skyMinY = (int)(Main.maxTilesY * 0.02);
            int skyMaxY = (int)(Main.worldSurface * 0.3);
            if (UsefulFunctions.TryFindSkyIslandSpot(10, Main.maxTilesX - 10, skyMinY, skyMaxY, 4, out int skyX, out int skyY))
            {
                TryPlaceSandboxBonfire(existingBonfires, skyX, skyY, 40, underground: false, avoidNearPlayerX: heraldAnchorX, minDistanceFromPlayer: minSurfaceDistanceFromPlayer);
            }

            // --- Underground: one per major biome, in a cave-like opening ---
            int evilUndergroundMinX = foundEvilSurface ? evilSurfX - 200 : 10;
            int evilUndergroundMaxX = foundEvilSurface ? evilSurfX + 200 : Main.maxTilesX - 10;
            if (UsefulFunctions.TryFindUndergroundBiomeColumn(evilUndergroundMinX, evilUndergroundMaxX, deepUndergroundMinY, deepUndergroundMaxY, 4, isEvilTile, out int evilUgX, out int evilUgY))
            {
                TryPlaceSandboxBonfire(existingBonfires, evilUgX, evilUgY, 60, underground: true, minHeadroom: 6);
            }

            int jungleUndergroundMinX = foundJungleSurface ? jungleSurfX - 200 : 10;
            int jungleUndergroundMaxX = foundJungleSurface ? jungleSurfX + 200 : Main.maxTilesX - 10;
            if (UsefulFunctions.TryFindUndergroundBiomeColumn(jungleUndergroundMinX, jungleUndergroundMaxX, deepUndergroundMinY, deepUndergroundMaxY, 4, IsJungleTile, out int jungleUgX, out int jungleUgY))
            {
                TryPlaceSandboxBonfire(existingBonfires, jungleUgX, jungleUgY, 60, underground: true, minHeadroom: 6);
            }

            int desertUndergroundMinX = foundDesertSurface ? desertSurfX - 150 : 10;
            int desertUndergroundMaxX = foundDesertSurface ? desertSurfX + 150 : Main.maxTilesX - 10;
            if (UsefulFunctions.TryFindUndergroundBiomeColumn(desertUndergroundMinX, desertUndergroundMaxX, deepUndergroundMinY, deepUndergroundMaxY, 4, IsDesertTile, out int desertUgX, out int desertUgY))
            {
                TryPlaceSandboxBonfire(existingBonfires, desertUgX, desertUgY, 60, underground: true, minHeadroom: 6);
            }

            // Temple: deep in the jungle's underground band. Searched separately from ordinary jungle tiles
            // since Lihzahrd Brick is far rarer and sits much deeper (near the cavern/underworld boundary).
            // The narrow window (anchored on the SURFACE jungle edge, which can be far from the temple itself
            // in a large world) is tried first since it's cheap; a full-width fallback with finer row sampling
            // catches it if that misses, at the cost of a slower scan.
            int templeMinY = (int)Main.rockLayer;
            int templeMaxY = Main.UnderworldLayer - 30;
            bool foundTemple = UsefulFunctions.TryFindUndergroundBiomeColumn(jungleUndergroundMinX, jungleUndergroundMaxX, templeMinY, templeMaxY, 4, IsTempleBrick, out int templeX, out int templeY);
            if (!foundTemple)
            {
                foundTemple = UsefulFunctions.TryFindUndergroundBiomeColumn(10, Main.maxTilesX - 10, templeMinY, templeMaxY, 4, IsTempleBrick, out templeX, out templeY);
            }
            if (foundTemple)
            {
                TryPlaceSandboxBonfire(existingBonfires, templeX, templeY, 60, underground: true, minHeadroom: 6);
            }

            // Dungeon: Main.dungeonX/Y mark its entrance - but the dungeon itself winds off in ONE direction
            // (randomized at world gen) for potentially 700+ tiles, so a window biased toward only one side can
            // easily miss it entirely. Search both directions and deeper than the entrance.
            if (UsefulFunctions.TryFindUndergroundBiomeColumn(Main.dungeonX - 500, Main.dungeonX + 500, Main.dungeonY, Main.dungeonY + 500, 3, IsDungeonBrick, out int dungeonBrickX, out int dungeonBrickY))
            {
                TryPlaceSandboxBonfire(existingBonfires, dungeonBrickX, dungeonBrickY, 60, underground: true, minHeadroom: 6);
            }

            // Underworld: three spots spread across its width.
            int underworldY = Main.UnderworldLayer + 80;
            TryPlaceSandboxBonfire(existingBonfires, (int)(Main.maxTilesX * 0.25), underworldY, 100, underground: true, minHeadroom: 6);
            TryPlaceSandboxBonfire(existingBonfires, (int)(Main.maxTilesX * 0.50), underworldY, 100, underground: true, minHeadroom: 6);
            TryPlaceSandboxBonfire(existingBonfires, (int)(Main.maxTilesX * 0.75), underworldY, 100, underground: true, minHeadroom: 6);
        }

        private static bool IsDesertTile(ushort t) => t == TileID.Sand || t == TileID.HardenedSand || t == TileID.Sandstone;
        private static bool IsJungleTile(ushort t) => t == TileID.JungleGrass || t == TileID.Mud;
        private static bool IsCorruptionTile(ushort t) => t == TileID.Ebonstone || t == TileID.Ebonsand || t == TileID.CorruptGrass;
        private static bool IsCrimsonTile(ushort t) => t == TileID.Crimstone || t == TileID.Crimsand || t == TileID.CrimsonGrass;
        private static bool IsDungeonBrick(ushort t) => t == TileID.BlueDungeonBrick || t == TileID.GreenDungeonBrick || t == TileID.PinkDungeonBrick;
        private static bool IsTempleBrick(ushort t) => t == TileID.LihzahrdBrick;

        /// <summary>Scans inward from a world edge for the first DRY solid surface tile - i.e. past the ocean,
        /// on the beach proper. "Dry" is checked via the tile directly above having no liquid, since a
        /// submerged column's topmost solid tile still sits under standing ocean water.</summary>
        private static bool TryFindEdgeBeachColumn(bool fromLeft, out int foundX, out int foundY)
        {
            int start = fromLeft ? 40 : Main.maxTilesX - 40;
            int end = fromLeft ? 500 : Main.maxTilesX - 500;
            int step = fromLeft ? 2 : -2;
            int scanBottom = (int)Main.worldSurface + 60;

            for (int x = start; fromLeft ? x <= end : x >= end; x += step)
            {
                if (x < 10 || x >= Main.maxTilesX - 10)
                {
                    continue;
                }

                for (int y = 10; y < scanBottom; y++)
                {
                    Tile tile = Main.tile[x, y];
                    if (tile.HasTile && Main.tileSolid[tile.TileType] && !TileID.Sets.Platforms[tile.TileType])
                    {
                        bool dry = y == 0 || Main.tile[x, y - 1] == null || Main.tile[x, y - 1].LiquidAmount == 0;
                        if (dry)
                        {
                            foundX = x;
                            foundY = y;
                            return true;
                        }
                        break; //wet ground here - still over the ocean, move to the next column
                    }
                }
            }

            foundX = 0;
            foundY = 0;
            return false;
        }

        /// <param name="avoidNearPlayerX">If set (>int.MinValue) together with minDistanceFromPlayer, a found
        /// spot within that X distance of the player's own bonfire is rejected rather than placed - keeps
        /// every OTHER surface bonfire a real distance from spawn instead of one coincidentally landing right
        /// next to the player (e.g. a small world's ocean-edge search finding dry ground a few dozen tiles out,
        /// which is still "at spawn" for practical purposes). Retried on the next world load same as any other
        /// failed search, rather than settling for a spot that's too close.</param>
        private static void TryPlaceSandboxBonfire(List<Vector2> existingBonfires, int centerX, int centerY, int searchRadius, bool underground, int minHeadroom = 4, int avoidNearPlayerX = int.MinValue, int minDistanceFromPlayer = 0)
        {
            if (UsefulFunctions.AnyBonfireNear(existingBonfires, centerX, centerY, 50))
            {
                return;
            }

            bool found;
            int spotX, spotY;
            if (underground)
            {
                found = UsefulFunctions.TryFindUndergroundBonfireSpot(centerX, centerY, searchRadius, minHeadroom, out spotX, out spotY);
            }
            else
            {
                found = UsefulFunctions.TryFindBonfireGroundSpot(centerX, centerY, searchRadius, out spotX, out spotY);
            }

            if (!found)
            {
                return;
            }

            if (avoidNearPlayerX > int.MinValue && Math.Abs(spotX - avoidNearPlayerX) < minDistanceFromPlayer)
            {
                return;
            }

            if (PlaceBonfireCheckpoint(spotX, spotY))
            {
                existingBonfires.Add(new Vector2(spotX, spotY));
            }
        }

        Asset<Texture2D> SHMSun1 = ModContent.Request<Texture2D>("tsorcRevamp/Textures/SHMSun1");
        Asset<Texture2D> SHMSun2 = ModContent.Request<Texture2D>("tsorcRevamp/Textures/SHMSun2");
        Asset<Texture2D> SHMSun3 = ModContent.Request<Texture2D>("tsorcRevamp/Textures/SHMSun1");
        Asset<Texture2D> SHMMoon = ModContent.Request<Texture2D>("tsorcRevamp/Textures/SHMMoon");
        Asset<Texture2D> VanillaSun1 = ModContent.Request<Texture2D>("Terraria/Images/Sun");
        Asset<Texture2D> VanillaSun2 = ModContent.Request<Texture2D>("Terraria/Images/Sun2");
        Asset<Texture2D> VanillaSun3 = ModContent.Request<Texture2D>("Terraria/Images/Sun3");
        List<Asset<Texture2D>> VanillaMoonTextures;

        //MAKE CATACOMBS DUNGEON BIOME - This code was blocking spawns in the catacombs, but catacombs now works as dungeon without it likely
        //because of other code improving dungeon spawn detection
        public int boneCount;
        public static bool InBoneArea => ModContent.GetInstance<tsorcRevampWorld>().boneCount > 60;
        public override void TileCountsAvailable(ReadOnlySpan<int> tileCounts)
        {
            boneCount = tileCounts[TileID.BoneBlock];
        }

        Stopwatch bossTimer = new Stopwatch();
        public override void PreUpdateWorld()
        {
            if (bossTimer == null)
            {
                bossTimer = new Stopwatch();
            }
            if (!bossTimer.IsRunning && BossAlive)
            {
                bossTimer.Start();
            }
            if (bossTimer.IsRunning && !BossAlive)
            {
                Main.NewText(LangUtils.GetTextValue("Events.Bossduration") + bossTimer.Elapsed);
                bossTimer.Stop();
                bossTimer.Reset();
            }
            Terraria.GameContent.Creative.CreativePowerManager.Instance.GetPower<Terraria.GameContent.Creative.CreativePowers.StopBiomeSpreadPower>().SetPowerInfo(true);
        }

        public override void PostUpdateWorld()
        {
            RestoreDroppedDeathSouls();
            Terraria.GameContent.Creative.CreativePowerManager.Instance.GetPower<Terraria.GameContent.Creative.CreativePowers.StopBiomeSpreadPower>().SetPowerInfo(false);
        }

        private static void RestoreDroppedDeathSouls()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || PendingDroppedSoulPositions == null || PendingDroppedSoulPositions.Count == 0)
            {
                return;
            }

            List<Vector2> remainingPositions = new();
            List<int> remainingStacks = new();
            List<string> remainingOwnerNames = new();

            for (int i = 0; i < PendingDroppedSoulPositions.Count; i++)
            {
                if (i >= PendingDroppedSoulStacks.Count || PendingDroppedSoulStacks[i] <= 0)
                {
                    continue;
                }

                string ownerName = i < PendingDroppedSoulOwnerNames.Count ? PendingDroppedSoulOwnerNames[i] : "";
                int ownerIndex = FindDroppedSoulOwner(ownerName);
                if (ownerIndex == -1)
                {
                    remainingPositions.Add(PendingDroppedSoulPositions[i]);
                    remainingStacks.Add(PendingDroppedSoulStacks[i]);
                    remainingOwnerNames.Add(ownerName);
                    continue;
                }

                int soulDropIndex = Projectile.NewProjectile(new EntitySource_Misc("DroppedDeathSoulWorldLoad"), PendingDroppedSoulPositions[i], Vector2.Zero, ModContent.ProjectileType<SoulDrop>(), 0, 0, ownerIndex, PendingDroppedSoulStacks[i], ownerIndex);
                int bloodsignIndex = Projectile.NewProjectile(new EntitySource_Misc("DroppedDeathSoulWorldLoad"), PendingDroppedSoulPositions[i], Vector2.Zero, ModContent.ProjectileType<Bloodsign>(), 0, 0, ownerIndex);

                if (Main.netMode == NetmodeID.Server)
                {
                    if (soulDropIndex >= 0 && soulDropIndex < Main.maxProjectiles)
                    {
                        NetMessage.SendData(MessageID.SyncProjectile, -1, -1, null, soulDropIndex);
                    }
                    if (bloodsignIndex >= 0 && bloodsignIndex < Main.maxProjectiles)
                    {
                        NetMessage.SendData(MessageID.SyncProjectile, -1, -1, null, bloodsignIndex);
                    }
                }
            }

            PendingDroppedSoulPositions = remainingPositions;
            PendingDroppedSoulStacks = remainingStacks;
            PendingDroppedSoulOwnerNames = remainingOwnerNames;
        }

        private static int FindDroppedSoulOwner(string ownerName)
        {
            for (int i = 0; i < Main.maxPlayers; i++)
            {
                if (!Main.player[i].active)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(ownerName) && Main.player[i].name == ownerName)
                {
                    return i;
                }
            }

            if (Main.netMode == NetmodeID.SinglePlayer && Main.myPlayer >= 0 && Main.myPlayer < Main.maxPlayers && Main.player[Main.myPlayer].active)
            {
                return Main.myPlayer;
            }

            return -1;
        }

        bool initialized = false;
        public override void PreUpdatePlayers()
        {
            Utilities.InputDebugCommand.LogTick();

            //Only do this on the first tick after loading
            if (!initialized)
            {
                initialized = true;
                if (CheckForCustomMap())
                {
                    //This is done like this so that it can never set CustomMap to false, since that isn't what that function returning false means.
                    CustomMap = true;
                }
                //Expanded (2400-tall) adventure world. Checked via world HEIGHT (not tile signatures, which sit at
                //legacy coords and would silently miss on the shifted world). The expanded world IS the adventure map,
                //so also force OnlyAdventureMap on: its tile-signature check (CheckForOnlyAdventureMap, reading 7783,1750)
                //now points at shifted terrain and can't be relied on.
                if (CheckForExpandedAdventure())
                {
                    ExpandedAdventure = true;
                    //The expanded world IS the custom adventure map. Set these directly (rather than relying on the
                    //tile-signature checks below, which read legacy coords that are now shifted +200/+400 and would
                    //miss, or on persisted world_state) so a freshly-distributed expanded .wld always self-identifies.
                    CustomMap = true;
                    OnlyAdventureMap = true;
                }
                if (CheckForOnlyAdventureMap())
                {
                    OnlyAdventureMap = true;
                }
                if (CheckForRemixMap())
                {
                    RemixMap = true;
                }

                //Stuff that should only be done on the custom map
                if (CustomMap)
                {
                    //Stuff that should be done by every client that joins
                    if (!ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
                    {
                        if (RemixMap)
                        {
                            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("UI.RemixAdvModeAutoEnabled"), Color.GreenYellow);
                        }
                        else
                        {
                            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("UI.AdvModeAutoEnabled"), Color.GreenYellow);
                        }
                        ModContent.GetInstance<tsorcRevampConfig>().AdventureMode = true;
                    }
                    if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
                    {
                        Tiles.SoulSkellyGeocache.InitializeSkellys();
                    }

                    //Stuff that should only be done by either a solo player or the server
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        RemoveWaspGunSoulSkull();

                        if (Main.worldID == VariousConstants.CUSTOM_MAP_WORLD_ID)
                        {
                            Main.worldID = Main.rand.Next(9999999);
                            PlaceModdedTiles();
                            //ReadSoapstonesIntoJson();
                        }

                        // These markers are identified by their block pattern rather than map coordinates.
                        // Check on every adventure-world load so markers added to an existing map also convert.
                        ConvertSoulRewardSkullMarkers();

                        if (!ModContent.GetInstance<tsorcRevampConfig>().DisableSoapstones)
                        {
                            BuildSoapstones();
                        }

                        //Spawn in NPCs. Coords are legacy 2000-space; MapTileY shifts them on the expanded world
                        //(identity elsewhere). X is invariant under the transform so only Y is mapped.
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.EmeraldHerald>()))
                        {
                            NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4510 * 16, ExpandedWorldTransform.MapTileY(4510, 737) * 16, ModContent.NPCType<NPCs.Friendly.EmeraldHerald>());
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.Dwarf>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4301 * 16, ExpandedWorldTransform.MapTileY(4301, 697) * 16, ModContent.NPCType<NPCs.Friendly.Dwarf>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4301;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4301, 697);
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.ShamanElder>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4124 * 16, ExpandedWorldTransform.MapTileY(4124, 690) * 16, ModContent.NPCType<NPCs.Friendly.ShamanElder>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4124;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4124, 690);
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.TibianArcher>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4145 * 16, ExpandedWorldTransform.MapTileY(4145, 682) * 16, ModContent.NPCType<NPCs.Friendly.TibianArcher>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4145;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4145, 682);
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.SolaireOfAstora>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4370 * 16, ExpandedWorldTransform.MapTileY(4370, 667) * 16, ModContent.NPCType<NPCs.Friendly.SolaireOfAstora>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4370;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4370, 667);
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.TibianMage>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4176 * 16, ExpandedWorldTransform.MapTileY(4176, 690) * 16, ModContent.NPCType<NPCs.Friendly.TibianMage>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4176;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4176, 690);
                        }
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.TibianMage>()))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4176 * 16, ExpandedWorldTransform.MapTileY(4176, 690) * 16, ModContent.NPCType<NPCs.Friendly.TibianMage>());
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 4176;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(4176, 690);
                        }

                        NPC.savedGolfer = true;
                        NPC.savedStylist = true;

                        if (!NPC.AnyNPCs(NPCID.Golfer))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4176 * 16, ExpandedWorldTransform.MapTileY(4176, 690) * 16, NPCID.Golfer);
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 5881;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(5881, 866);
                        }
                        if (!NPC.AnyNPCs(NPCID.Stylist))
                        {
                            int npc = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), 4176 * 16, ExpandedWorldTransform.MapTileY(4176, 690) * 16, NPCID.Stylist);
                            Main.npc[npc].homeless = false;
                            Main.npc[npc].homeTileX = 5863;
                            Main.npc[npc].homeTileY = ExpandedWorldTransform.MapTileY(5863, 835);
                        }
                    }
                }
                else
                {
                    //Stuff that should only be done if they're *not* on the custom map
                    if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
                    {
                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("UI.AdvModeAutoDisabled"), Color.GreenYellow);
                        ModContent.GetInstance<tsorcRevampConfig>().AdventureMode = false;
                    }

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        // Sandbox worlds have no hand-placed map, so Emerald Herald doesn't get a fixed coordinate
                        // like she does on the custom map - find her a spot near world spawn instead, since that
                        // ground may have been dug out or built over by the time this runs. The search tolerates
                        // trees in the headroom (same as the bonfire search) instead of requiring already
                        // tree-free ground - a spot with a tree overhead only gets that ONE tree chopped once
                        // it's actually chosen, rather than clearing a wide swath of forest around spawn up
                        // front just so the search wouldn't get pushed away from every nearby candidate. Falls
                        // back to spawning directly on the raw spawn tile if nothing suitable turns up nearby,
                        // so she never just fails to appear.
                        if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Friendly.EmeraldHerald>()))
                        {
                            UsefulFunctions.TryFindNPCGroundSpot(Main.spawnTileX, Main.spawnTileY, 25, 3, out int heraldSpawnX, out int heraldSpawnY, ignoreTrees: true);
                            ClearTreesInArea(heraldSpawnX, heraldSpawnY, 1, 3);
                            NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), heraldSpawnX * 16, heraldSpawnY * 16, ModContent.NPCType<NPCs.Friendly.EmeraldHerald>());
                        }

                        SpawnSandboxBonfires();
                    }
                }
            }
            if (tsorcRevamp.NearbySoapstone != null)
            {
                if (tsorcRevamp.NearbySoapstone.timer <= 0 && !tsorcRevamp.NearbySoapstone.nearPlayer)
                    tsorcRevamp.NearbySoapstone = null;
            }
        }

        internal static void HandleDevKeys()
        {
            char separator = Path.DirectorySeparatorChar;

            string jsonPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcSoapstones.json"; //Where the music mod is downloaded to


            //kill signs and rebuild json. if youre making manual edits to the json you probably dont need this any more
            if (JustPressed(Keys.NumPad7) && JustPressed(Keys.Home))
            {

                for (int x = 0; x < Main.maxTilesX - 2; x++)
                {
                    for (int y = 0; y < Main.maxTilesY - 2; y++)
                    {
                        Tile worldTile = Framing.GetTileSafely(x, y);
                        if (worldTile.HasTile && (worldTile.TileType == TileID.Signs || worldTile.TileType == TileID.AnnouncementBox))
                        {
                            string h = Main.sign[Sign.ReadSign(x, y, false)].text;
                            string result = Regex.Replace(h, @"\r\n?|\n", " --NEWLINE ");

                            SignJSONSerializable signJson = new();
                            signJson.text = result;
                            signJson.tileX = x;
                            signJson.tileY = y;
                            signJson.textWidth = SoapstoneMessage.DEFAULT_WIDTH;
                            signJson.style = SoapstoneMessage.DEFAULT_STYLE;

                            JsonSerializerOptions opt = new JsonSerializerOptions { WriteIndented = true };
                            string rawJson = JsonSerializer.Serialize(signJson, opt);
                            List<string> asList = new() { rawJson };
                            File.AppendAllLines(jsonPath, asList);
                            for (int q = x; q < x + 2; q++)
                            {
                                for (int w = y; w < y + 2; w++)
                                {
                                    WorldGen.KillTile(q, w);
                                }
                            }
                        }
                    }
                }
                for (int i = 0; i < 400; i++)
                {
                    if ((Main.item[i].type == ItemID.Sign || Main.item[i].type == ItemID.AnnouncementBox) && Main.item[i].active)
                    {
                        Main.item[i].active = false; //delete ground items (in this case campfires)
                    }
                }
                Main.NewText("wrote json!");
            }


            //kill signs and place soapstones from the json. for testing manual json edits
            //eventually can be done on world load, or something
            if (JustPressed(Keys.NumPad5) && JustPressed(Keys.Home))
            {

                for (int x = 0; x < Main.maxTilesX - 2; x++)
                {
                    for (int y = 0; y < Main.maxTilesY - 2; y++)
                    {
                        Tile worldTile = Framing.GetTileSafely(x, y);
                        if (worldTile.HasTile && (worldTile.TileType == TileID.Signs || worldTile.TileType == TileID.AnnouncementBox))
                        {
                            for (int q = x; q < x + 2; q++)
                            {
                                for (int w = y; w < y + 2; w++)
                                {
                                    WorldGen.KillTile(q, w);
                                }
                            }
                        }
                    }
                }
                for (int i = 0; i < 400; i++)
                {
                    if ((Main.item[i].type == ItemID.Sign || Main.item[i].type == ItemID.AnnouncementBox) && Main.item[i].active)
                    {
                        Main.item[i].active = false;
                    }
                }
                Main.NewText("killed signs!");

                string bigJson = File.ReadAllText(jsonPath);
                List<SignJSONSerializable> texts = UsefulFunctions.DeserializeMultiple<SignJSONSerializable>(bigJson).ToList();
                foreach (SignJSONSerializable sign in texts)
                {
                    if (sign.retired)
                    {
                        continue;
                    }

                    //Same two rules as BuildSoapstones: signs retired on the expanded map are skipped, and the
                    //legacy (2000-space) coords are transformed (+200/+400) so they land where the map shifted them.
                    //Without this the dev reload placed every sign 200 tiles too high on the expanded world.
                    if (sign.skipOnExpanded && ExpandedWorldTransform.Active)
                    {
                        continue;
                    }

                    Microsoft.Xna.Framework.Point mapped = ExpandedWorldTransform.MapTile(sign.tileX, sign.tileY);
                    int locX = mapped.X;
                    int locY = mapped.Y;
                    Dust.QuickBox(new Vector2(locX, locY) * 16, new Vector2(locX + 1, locY + 1) * 16, 2, Color.YellowGreen, null);


                    Tile tile = Framing.GetTileSafely(locX, locY);
                    if (tile.TileType != ModContent.TileType<SoapstoneTile>())
                    {

                        //tip: i am so fucking mad
                        if (!tile.HasTile) tile.HasTile = true;
                        tile.TileType = (ushort)ModContent.TileType<SoapstoneTile>();
                        tile.TileFrameX = 0;
                        tile.TileFrameY = 0;
                        tile.TileFrameNumber = 0;

                        ModContent.GetInstance<SoapstoneTileEntity>().Place(locX, locY);
                        if (TileUtils.TryGetTileEntityAs(locX, locY, out SoapstoneTileEntity entity))
                        {
                            entity.text = sign.text;
                            entity.textWidth = sign.textWidth;
                            entity.style = sign.style;
                            entity.category = string.IsNullOrWhiteSpace(sign.category) ? null : sign.category.Trim();
                            entity.locationName = string.IsNullOrWhiteSpace(sign.locationName) ? null : sign.locationName.Trim();
                        }
                    }
                }
                Main.NewText("attempted to read json!");
            }
        }
        public override void PostUpdateEverything()
        {
            tsorcRevamp.NearbySoapstoneMouse = false;
            tsorcRevamp.NearbySoapstoneMouseDistance = float.MaxValue;
            // Only clear NearbySoapstone when the player has teleported far away (tile off-screen,
            // PostDraw won't run to clean it up). The per-frame null reset caused rapid blinking
            // because PostDraw occasionally misses a frame at draw-area boundaries.
            if (tsorcRevamp.NearbySoapstone != null)
            {
                Vector2 soapWorld = new Vector2(tsorcRevamp.NearbySoapstone.Position.X, tsorcRevamp.NearbySoapstone.Position.Y) * 16f;
                if (Vector2.Distance(Main.LocalPlayer.Center, soapWorld) > 600f)
                {
                    tsorcRevamp.NearbySoapstone.nearPlayer = false;
                    tsorcRevamp.NearbySoapstone.manuallyOpened = false;
                    tsorcRevamp.NearbySoapstone.timer = 0;
                    tsorcRevamp.NearbySoapstone = null;
                }
            }
            if (JustPressed(Keys.Home) && JustPressed(Keys.NumPad0)) //they have to be pressed *on the same tick*. you can't hold one and then press the other.
                PlaceModdedTiles();

            HandleDevKeys();

            CleanUpScreenShaders();

            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                tsorcScriptedEvents.ScriptedEventCheck();
            }

            if (!Main.dedServ)
            {
                if (SuperHardMode && !PrimordialAge)
                {
                    for (int i = 0; i < TextureAssets.Moon.Length; i++)
                    {
                        TextureAssets.Moon[i] = SHMMoon;
                    }
                    TextureAssets.Sun = SHMSun1;
                    TextureAssets.Sun2 = SHMSun2;
                    TextureAssets.Sun3 = SHMSun3;
                }
                if (TheEnd || PrimordialAge)
                { //super hardmode and the end are mutually exclusive, so there won't be any "z-fighting", but this still feels silly
                    TextureAssets.Sun = VanillaSun1;
                    TextureAssets.Sun2 = VanillaSun2;
                    TextureAssets.Sun3 = VanillaSun3;
                    if (VanillaMoonTextures == null)
                    {
                        VanillaMoonTextures = new List<Asset<Texture2D>>();
                        for (int i = 0; i < TextureAssets.Moon.Length; i++)
                        {
                            VanillaMoonTextures.Add(ModContent.Request<Texture2D>("Terraria/Images/Moon_" + i));
                        }
                    }
                    for (int i = 0; i < TextureAssets.Moon.Length; i++)
                    {
                        TextureAssets.Moon[i] = VanillaMoonTextures[i];
                    }
                }
            }
        }

        //Clean up 'orphaned' screen shaders whose host died in mysterious ways before it could do so itself

        public static List<string> boundShaders = new List<string>();
        public static Dictionary<string, NPC> boundNPCShaders = new Dictionary<string, NPC>();
        public static void CleanUpScreenShaders()
        {
            List<string> deadKeys = new List<string>();
            foreach (var pair in boundNPCShaders)
            {
                if(!pair.Value.active)
                {
                    deadKeys.Add(pair.Key);
                }
            }
            foreach (var key in deadKeys)
            {
                if (Filters.Scene[key] != null)
                {
                    Filters.Scene[key].GetShader().UseOpacity(0).UseImage(tsorcRevamp.NoiseTurbulent);
                    Filters.Scene[key].Deactivate();
                }
                boundNPCShaders.Remove(key);
            }

            for (int i = 0; i < 16; i++)
            {
                string currentIndex = "tsorcRevamp:shockwave" + i;
                if (Filters.Scene[currentIndex] != null && !boundShaders.Contains(currentIndex))
                {
                    Filters.Scene[currentIndex].GetShader().UseOpacity(0).UseImage(tsorcRevamp.NoiseTurbulent);
                    Filters.Scene[currentIndex].Deactivate();
                }
            }
            for (int i = 0; i < 16; i++)
            {
                string currentIndex = "tsorcRevamp:realitycrack" + i;
                if (Filters.Scene[currentIndex] != null && !boundShaders.Contains(currentIndex))
                {
                    Filters.Scene[currentIndex].GetShader().UseOpacity(0).UseImage(tsorcRevamp.NoiseTurbulent);
                    Filters.Scene[currentIndex].Deactivate();
                }
            }

            if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Bosses.Birds.TheRage>()))
            {
                if (Filters.Scene[TheRage.FilterID] != null && Filters.Scene[TheRage.FilterID].Active)
                {
                    Filters.Scene[TheRage.FilterID].Deactivate();
                }
            }
            if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Bosses.Birds.TheSorrow>()))
            {
                if (Filters.Scene[TheSorrow.FilterID] != null && Filters.Scene[TheSorrow.FilterID].Active)
                {
                    Filters.Scene[TheSorrow.FilterID].Deactivate();
                }
            }
        }
        public override void OnWorldUnload()
        {
            tsorcRevamp.NearbySoapstone = null;
            tsorcRevamp.LastShownLocationId = -1;
            tsorcRevamp.LocationBannerText = null;
            tsorcRevamp.LocationBannerColor = Color.White;
            tsorcRevamp.LocationBannerTimer = 0;

            // Clear all scripted events on world unload to prevent old events
            // carrying over to the next world load and causing index out of range exceptions.
            tsorcScriptedEvents.RunningEvents.Clear();
            tsorcScriptedEvents.EnabledEvents.Clear();
            tsorcScriptedEvents.QueuedEvents.Clear();
            tsorcScriptedEvents.NetworkEvents.Clear();
            tsorcScriptedEvents.DynamicEvents.Clear();
        }

        //Called upon the death of Gwyn, Lord of Cinder. Disables both hardmode and superhardmode, and sets the world state to "The End".
        public static void InitiateTheEnd()
        {
            // A Gwyn rematch must not undo the Ember's permanent Super Hardmode.
            if (PrimordialAge)
            {
                return;
            }

            Color c = new Color(255f, 255f, 60f);
            if (tsorcRevampWorld.SuperHardMode)
            {
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.InitiateTheEnd"), c);
            }
            else
            {
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.FinalGuardian"), c);
            }

            //These are outside of the if statements just so players can still disable hardmode or superhardmode if they happen to activate them again.
            Main.hardMode = false;
            tsorcRevampWorld.SuperHardMode = false;
            tsorcRevampWorld.TheEnd = true;
            Systems.AbyssWorldSystem.RestoreDawn();

            //		Main.NewText("You have vanquished the final guardian of the Abyss...");
            //		Main.NewText("The kiln of the First Flame has been ignited!");
            //		//Main.NewText("Congratulations, you have inherited the fire of this world. You will forever be known as the hero of the age.");  
        }

        /// <summary>Server or single player, once per world: returns Super Hardmode permanently. The Abyss stays
        /// gone because Gwyn is already dead and the Abyss systems check this flag.</summary>
        public static void EnterPrimordialAge()
        {
            if (PrimordialAge || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            PrimordialAge = true;
            Main.hardMode = true;
            SuperHardMode = true;
            TheEnd = false;
            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("Items.EmberOfTheFirstDawn.AgeBegins"), 255, 190, 90);

            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.WorldData);
            }
        }

        //Runs a double check on whether or not the world is the custom map.
        public static bool CheckForCustomMap()
        {
            //Manual override: this world has been flagged as a normal sandbox world, so it is never the custom map.
            if (ForceSandbox)
            {
                return false;
            }

            if (Main.worldID == VariousConstants.CUSTOM_MAP_WORLD_ID)
            {
                return true;
            }

            //Faisafe. Checks some blocks near the top of one of the Wyvern Mage's towers that are unlikely to change. Even if they do, this shouldn't be necessary though
            //This simply ensures even if something deeply silly happens it'll still likely register as the custom map
            if (Main.tile[7102, 137] != null && Main.tile[7103, 137] != null && Main.tile[7104, 136] != null && Main.tile[7105, 136] != null)
            {
                if (Main.tile[7102, 137].TileType == 54 && Main.tile[7103, 137].TileType == 357 && Main.tile[7104, 136].TileType == 357 && Main.tile[7105, 136].TileType == 197)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CheckForExpandedAdventure()
        {
            if (ForceSandbox)
            {
                return false;
            }

            //Discriminator: physical height (2400 vs 2000 for legacy/remix) + the stamped world GUID.
            //NOTE: Main.worldID is NOT usable here. The expanded .wld was copied from the original (both carried
            //worldID 44874972), so Terraria detects the collision on load, assigns the expanded world a fresh random
            //worldID, and re-saves it — verified in-game (worldID became 7075495). The UniqueId GUID, by contrast, is
            //stable across save/load and reads as ...123000000321 on the expanded world, all-zeros on legacy/remix.
            return Main.maxTilesY == 2400
                && Main.ActiveWorldFileData != null
                && Main.ActiveWorldFileData.UniqueId == VariousConstants.EXPANDED_ADVENTURE_GUID;
        }

        public static bool CheckForOnlyAdventureMap()
        {
            if (ForceSandbox)
            {
                return false;
            }

            // Checks some blocks near the Tim Hjersted that are unlikely to change.
            if (Main.tile[7783, 1750] != null && Main.tile[7783, 1761] != null && Main.tile[7783, 1772] != null && Main.tile[7783, 1783] != null)
            {
                if (Main.tile[7783, 1750].TileType == TileID.LivingFrostFire && Main.tile[7783, 1761].TileType == TileID.LivingIchor && Main.tile[7783, 1772].TileType == TileID.MeteoriteBrick && Main.tile[7783, 1783].TileType == TileID.LivingMahogany)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CheckForRemixMap()
        {
            if (CheckForCustomMap())
            {
                // Checks some blocks near hallow surface Life Tree bonfire that are unlikely to change.
                if (Main.tile[5960, 571].TileType == TileID.LivingMahogany && Main.tile[5960, 569].TileType == TileID.LivingLoom && Main.tile[5960, 574].TileType == TileID.LivingMahoganyLeaves && Main.tile[5965, 569].WallType == WallID.LivingWood)
                {
                    return true;
                }
            }
            return false;
        }

        // Determines if the full 'get' function needs to be called.
        private static bool BossAliveInternal = false;
        private static bool BossAliveLazyEvalFlag = false;

        public static void ResetBossAlive() { BossAliveLazyEvalFlag = false; }
        public static bool BossAlive
        {
            get
            {
                if (BossAliveLazyEvalFlag)
                    return BossAliveInternal;

                BossAliveInternal = false;
                foreach (NPC npc in Main.ActiveNPCs)
                {
                    if (npc.boss && npc.type != ModContent.NPCType<RuneMage>())
                    {
                        BossAliveInternal = true;
                        break;
                    }
                }

                // **OPTOMIZATION** Lets the variable know it was updated so the mod doesn't call this loop over and over
                BossAliveLazyEvalFlag = true;

                return BossAliveInternal;
            }
        }

        //13 SHM bosses:
        //8 Mandatory:
        //Kraken
        //Marilith
        //Nahdir
        //Seath
        //Blight
        //Wyvern Mage Shadow
        //Artorias
        //Gwyn

        //5 optional:
        //Hellkite Drake
        //Witchking
        //Oolicale Sorcerer
        //Chaos
        //Dark Cloud

        static Condition internalDisabled;
        public static Condition AdventureModeDisabled
        {
            get
            {
                if (internalDisabled == null)
                {
                    internalDisabled = new Condition("Mods.tsorcRevamp.Conditions.AdventureModeDisabled", () => !ModContent.GetInstance<tsorcRevampConfig>().AdventureMode);
                }
                return internalDisabled;
            }
        }
        static Condition internalEnabled;
        public static Condition AdventureModeEnabled
        {
            get
            {
                if (internalEnabled == null)
                {
                    internalEnabled = new Condition("Mods.tsorcRevamp.Conditions.AdventureModeEnabled", () => ModContent.GetInstance<tsorcRevampConfig>().AdventureMode);
                }
                return internalEnabled;
            }
        }
        static Condition debugEnabled;
        public static Condition DebugModeEnabled
        {
            get
            {
                if (debugEnabled == null)
                {
                    debugEnabled = new Condition("Mods.tsorcRevamp.Conditions.DebugModeEnabled", () => ModContent.GetInstance<tsorcRevampConfig>().DebugMode);
                }
                return debugEnabled;
            }
        }
        static Condition _soulsModeEnabled;
        // Fires for either Unkindled or Bearer of the Curse — any Souls-tier player can satisfy this.
        // Used by Lifegem / RadiantLifegem / StarlightShard recipes (and any other Souls-flavored crafting).
        public static Condition SoulsModeEnabled
        {
            get
            {
                if (_soulsModeEnabled == null)
                {
                    _soulsModeEnabled = new Condition("Mods.tsorcRevamp.Conditions.SoulsModeEnabled", () => Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>().SoulsMode);
                }
                return _soulsModeEnabled;
            }
        }

        // Backwards-compatible alias for existing recipe references. Forwards to SoulsModeEnabled so
        // recipes flagged "Bearer of the Curse only" now also accept Unkindled players. Recipes that
        // truly need BotC-tier-only (currently none) should reference BearerOfTheCurse directly.
        public static Condition BearerOfTheCurseEnabled => SoulsModeEnabled;

        public static Condition SHM1Downed
        {
            get
            {
                return new Condition("Mods.tsorcRevamp.Conditions.SHM1Downed", () => SHMDowned > 0);
            }
        }
        public static Condition SHM3Downed
        {
            get
            {
                return new Condition("Mods.tsorcRevamp.Conditions.SHM3Downed", () => SHMDowned >= 3);
            }
        }
        public static Condition SHM6Downed
        {
            get
            {
                return new Condition("Mods.tsorcRevamp.Conditions.SHM6Downed", () => SHMDowned >= 6);
            }
        }
        public static Condition SHM9Downed
        {
            get
            {
                return new Condition("Mods.tsorcRevamp.Conditions.SHM9Downed", () => SHMDowned >= 9);
            }
        }

        // SHM progress lives in Systems/ProgressionScaling.cs (cached, refreshed when a boss is slain). These forward there so
        // the existing callers (shop conditions, AIs, balance logs) keep working.

        /// <summary>SHM bosses dead: 0 to 12, 13 with Gwyn.</summary>
        public static int SHMDowned => Systems.ProgressionScaling.ShmBossesDowned;

        /// <summary>1.0 with no SHM bosses dead, linear to 1.5 at twelve.</summary>
        public static float SHMScale => Systems.ProgressionScaling.ShmScale;

        /// <summary>1.0 to 1.2: the gentler ramp for speeds, defense and damage taken.</summary>
        public static float SubtleSHMScale => Systems.ProgressionScaling.SubtleShmScale;

        public static void PopulatePairedBosses()
        {
            PairedBosses = new List<int>();
            //Wyvern Mage and his wyvern
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMage>());
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMageDiscipleHead>());

            //Slogra and Gaibon
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.Slogra>());
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.Gaibon>());

            //Wyvern Mage Shadow and its disciple
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.SuperHardMode.GhostWyvernMage.WyvernMageShadow>());
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.SuperHardMode.GhostWyvernMage.GhostDragonHead>());

            //Serris and Serris X
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.Serris.SerrisHead>());
            PairedBosses.Add(ModContent.NPCType<NPCs.Bosses.Serris.SerrisX>());
        }



        public static Dictionary<int, Vector2> PreHardmodeBossIDs = new Dictionary<int, Vector2>
        {
            { ModContent.NPCType<NPCs.Special.LeonhardPhase1>(), new Vector2(3366, 356) },
            { ModContent.NPCType<NPCs.Invaders.RedKnight>(), new Vector2(3304, 500) },
            { ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>(), new Vector2(3900, 1140) },
            { ModContent.NPCType<NPCs.Bosses.Pinwheel.Pinwheel>(), new Vector2(4139f, 933) },
            { NPCID.EyeofCthulhu, new Vector2(3900, 1140) },
            { NPCID.BrainofCthulhu, new Vector2(3044, 904) },
            { NPCID.EaterofWorldsHead, new Vector2(3633, 1010) },
            { ModContent.NPCType<NPCs.Bosses.Demons.OolacileDemon>(), new Vector2(5634, 990) },
            { NPCID.KingSlime, new Vector2(6011, 1128) },
            { ModContent.NPCType<NPCs.Bosses.Slogra>(), new Vector2(6227, 1281) },
            { NPCID.QueenBee, new Vector2(5084, 1479) },
            { NPCID.SkeletronHead, new Vector2(4979, 1404) },
            { ModContent.NPCType<NPCs.Bosses.GreatSerpent.GreatSerpentHead>(), new Vector2(1040, 1865) },
            { NPCID.Deerclops, new Vector2(4049, 166) },
            { ModContent.NPCType<NPCs.Bosses.JungleWyvern.JungleWyvernHead>(), new Vector2(4330, 1740) },
            { ModContent.NPCType<NPCs.Bosses.Demons.DefiledDemon>(), new Vector2(5313, 1819) },
            { NPCID.WallofFlesh, new Vector2(3398, 1827) },
        };

        public static Dictionary<int, Vector2> HardmodeBossIDs = new Dictionary<int, Vector2>
        {
            { NPCID.QueenSlimeBoss, new Vector2(7114, 1386) },
            { ModContent.NPCType<NPCs.Bosses.Birds.TheRage>(), new Vector2(7000, 1850) },
            { ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMage>(), new Vector2(7192, 347) },
            { ModContent.NPCType<NPCs.Bosses.Birds.TheSorrow>(), new Vector2(8236, 1650) },
            { ModContent.NPCType<NPCs.Bosses.Serris.SerrisX>(), new Vector2(1098, 962) },
            { ModContent.NPCType<NPCs.Bosses.Death.Death>(), new Vector2(1076, 545) },
            { ModContent.NPCType<NPCs.Bosses.Birds.TheHunter>(), new Vector2(295, 1515) },
            { NPCID.TheDestroyer, new Vector2(2109, 856) },
            { ModContent.NPCType<NPCs.Bosses.PrimeV2.TheMachine>(), new Vector2(5066, 1056) },
            { ModContent.NPCType<NPCs.Bosses.Triad.Cataluminance>(), new Vector2(2884, 240) },
            { NPCID.Plantera, new Vector2(5828, 1746) },
            { NPCID.Golem, new Vector2(6792, 1628) },
            { NPCID.HallowBoss, new Vector2(4468, 351) },
            { ModContent.NPCType<NPCs.Bosses.Attraidies.Attraidies>(), new Vector2(1401, 307) },
        };

        public static Dictionary<int, Vector2> SHMBossIDs = new Dictionary<int, Vector2>
        {
            { ModContent.NPCType<HellkiteDrake>(), new Vector2(4360, 656) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Witchking>(), new Vector2(2483, 1796) },
            { NPCID.MoonLordCore, new Vector2(5408, 584) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Kraken.Kraken>(), new Vector2(1814, 1711) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Nahdir.Nahdir>(), new Vector2(318, 1909) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.FireFiendMarilith>(), new Vector2(3233, 1741) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Blight>(), new Vector2(8174, 867) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.GrandOccultist.GrandOccultist>(), new Vector2(6722, 1906) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Artorias>(), new Vector2(5342, 1694) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead>(), new Vector2(7745, 1583) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.GhostWyvernMage.WyvernMageShadow>(), new Vector2(6432, 247) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Chaos>(), new Vector2(6317, 1900) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.DarkCloud>(), new Vector2(5787, 1775) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Gwyn>(), new Vector2(801, 1245) }, 
        };

        public static Dictionary<int, Vector2> RemixPreHardmodeBossIDs = new Dictionary<int, Vector2>
        {
            { NPCID.KingSlime, new Vector2(4748, 643) },
            { NPCID.BrainofCthulhu, new Vector2(3500, 1100) },
            { NPCID.Deerclops, new Vector2(7344, 768) },
        };

        public static Dictionary<int, Vector2> RemixHardmodeBossIDs = new Dictionary<int, Vector2>
        {
            { ModContent.NPCType<NPCs.Bosses.Death.Death>(), new Vector2(8091, 557) },
        };
        
        public static Dictionary<int, Vector2> RemixSHMBossIDs = new Dictionary<int, Vector2>
        {
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.GrandOccultist.GrandOccultist>(), new Vector2(8234, 1875) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Witchking>(), new Vector2(2490, 1804) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.FireFiendMarilith>(), new Vector2(305, 1923) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Nahdir.Nahdir>(), new Vector2(3152, 1696) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Chaos>(), new Vector2(7034, 985) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.DarkCloud>(), new Vector2(6500, 1875) },
        };

        // Expanded Adventure only: rematch targets that follow their relocated events. Values are the
        // DynamicEvents.json CenterX/CenterY (legacy 2000-space TILE coords), so the transform below shifts
        // them like every other entry. Legacy Adventure and Remix keep the dicts above.
        public static Dictionary<int, Vector2> ExpandedAdventureBossIDs = new Dictionary<int, Vector2>
        {
            { NPCID.EyeofCthulhu, new Vector2(3886, 595) },
            { NPCID.BrainofCthulhu, new Vector2(5348, 1090) },
            { ModContent.NPCType<NPCs.Bosses.Birds.TheRage>(), new Vector2(7000, 1845) },
            { ModContent.NPCType<NPCs.Bosses.Death.Death>(), new Vector2(1066, 529) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.Witchking>(), new Vector2(2050, 1792) },
            { ModContent.NPCType<NPCs.Bosses.SuperHardMode.GrandOccultist.GrandOccultist>(), new Vector2(6721, 1905) },
        };


        private static Dictionary<int, Vector2> BossIDsAndCoordinatesInternal;
        public static Dictionary<int, Vector2> BossIDsAndCoordinates
        {
            get
            {
                if (BossIDsAndCoordinatesInternal == null)
                {
                    BossIDsAndCoordinatesInternal = new Dictionary<int, Vector2>();

                    // If Remix Map is activated, use remix coordinates 
                    if (RemixMap)
                    {
                        foreach (KeyValuePair<int, Vector2> pair in RemixPreHardmodeBossIDs)
                        {
                            BossIDsAndCoordinatesInternal[pair.Key] = pair.Value;
                        }

                        foreach (KeyValuePair<int, Vector2> pair in PreHardmodeBossIDs)
                        {
                            if (!RemixPreHardmodeBossIDs.ContainsKey(pair.Key))
                            {
                                BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                            }
                        }

                        foreach (KeyValuePair<int, Vector2> pair in RemixHardmodeBossIDs)
                        {
                            BossIDsAndCoordinatesInternal[pair.Key] = pair.Value;
                        }

                        foreach (KeyValuePair<int, Vector2> pair in HardmodeBossIDs)
                        {
                            if (!RemixHardmodeBossIDs.ContainsKey(pair.Key))
                            {
                                BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                            }
                        }

                        foreach (KeyValuePair<int, Vector2> pair in RemixSHMBossIDs)
                        {
                            BossIDsAndCoordinatesInternal[pair.Key] = pair.Value;
                        }

                        foreach (KeyValuePair<int, Vector2> pair in SHMBossIDs)
                        {
                            if (!RemixSHMBossIDs.ContainsKey(pair.Key))
                            {
                                BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                            }
                        }
                    }
                    else
                    {
                        foreach (KeyValuePair<int, Vector2> pair in PreHardmodeBossIDs)
                        {
                            BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                        }

                        foreach (KeyValuePair<int, Vector2> pair in HardmodeBossIDs)
                        {
                            BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                        }

                        foreach (KeyValuePair<int, Vector2> pair in SHMBossIDs)
                        {
                            BossIDsAndCoordinatesInternal.Add(pair.Key, pair.Value);
                        }
                    }

                    // Expanded Adventure (2400-tall) offset. These are legacy 2000-space TILE coords (consumers *16
                    // them). On the expanded world, RemixMap is false so only the adventure dicts were merged above;
                    // shift them all to the current world's space. Identity on legacy/remix (transform inactive), so
                    // remix teleport targets are untouched. Rebuilt per world load (Internal is nulled in OnWorldLoad).
                    // Moved in here: MapTile is additive, so in the getter this ran on every read.
                    if (ExpandedWorldTransform.Active)
                    {
                        foreach (KeyValuePair<int, Vector2> pair in ExpandedAdventureBossIDs)
                        {
                            BossIDsAndCoordinatesInternal[pair.Key] = pair.Value;
                        }

                        foreach (int key in new List<int>(BossIDsAndCoordinatesInternal.Keys))
                            BossIDsAndCoordinatesInternal[key] = ExpandedWorldTransform.MapTile(BossIDsAndCoordinatesInternal[key]);
                    }
                }

                return BossIDsAndCoordinatesInternal;
            }
        }
    }
}
