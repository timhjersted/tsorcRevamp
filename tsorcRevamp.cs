using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.GameContent.UI;
using Terraria.GameInput;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using Terraria.UI;
using tsorcRevamp.Banners;
using tsorcRevamp.Buffs.Weapons.Summon;
using tsorcRevamp.NPCs.Bosses;
using tsorcRevamp.NPCs.Bosses.Death;
using tsorcRevamp.NPCs.Bosses.JungleWyvern;
using tsorcRevamp.NPCs.Bosses.Attraidies;
using tsorcRevamp.NPCs.Bosses.Okiku.FinalForm;
using tsorcRevamp.NPCs.Bosses.Pinwheel;
using tsorcRevamp.NPCs.Bosses.PrimeV2;
using tsorcRevamp.NPCs.Bosses.Serris;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.GhostWyvernMage;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.HellkiteDragon;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.HellkiteDrake;
using tsorcRevamp.NPCs.Bosses.GreatSerpent;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;
using tsorcRevamp.NPCs.Bosses.WyvernMage;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.NPCs.Enemies.GhostFighter;
using tsorcRevamp.NPCs.Enemies.JungleWyvernJuvenile;
using tsorcRevamp.NPCs.Enemies.ParasyticWorm;
using tsorcRevamp.NPCs.Enemies.SuperHardMode;
using tsorcRevamp.NPCs.Enemies.SuperHardMode.SerpentOfTheAbyss;
using tsorcRevamp.NPCs.Special;
using tsorcRevamp.NPCs.Runeterra;
using tsorcRevamp.Tiles;
using tsorcRevamp.Tiles.BuffStations;
using tsorcRevamp.Tiles.Relics;
using tsorcRevamp.Tiles.Trophies;
using tsorcRevamp.UI;
using tsorcRevamp.Utilities;
using static tsorcRevamp.ILEdits;
using static tsorcRevamp.MethodSwaps;
using System.Linq;
using Terraria.Net;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.Accessories.Damage;
using tsorcRevamp.Content.Items.Accessories.Defensive;
using tsorcRevamp.Content.Items.Accessories.Defensive.Shields;
using tsorcRevamp.Content.Items.Accessories.Magic;
using tsorcRevamp.Content.Items.Accessories.Magic.Bands;
using tsorcRevamp.Content.Items.Accessories.Magic.CelestialCloak;
using tsorcRevamp.Content.Items.Accessories.Melee;
using tsorcRevamp.Content.Items.Accessories.Mobility;
using tsorcRevamp.Content.Items.Accessories.Runeterra.LudensTempest;
using tsorcRevamp.Content.Items.Armor;
using tsorcRevamp.Content.Items.Armor.DragoonSet;
using tsorcRevamp.Content.Items.Armor.Magic;
using tsorcRevamp.Content.Items.Armor.Magic.DragonScaleSet;
using tsorcRevamp.Content.Items.Armor.Magic.MimeticSet;
using tsorcRevamp.Content.Items.Armor.SupremeDragoonSet;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.BossItems;
using tsorcRevamp.Content.Items.Lore;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Items.Pets;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.Content.Items.Weapons.Magic.Runeterra.Ahri.Projectiles;
using tsorcRevamp.Content.Items.Weapons.Melee;
using tsorcRevamp.Content.Items.Weapons.Melee.Axes;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Items.Weapons.Melee.Hammers;
using tsorcRevamp.Content.Items.Weapons.Melee.Shortswords;
using tsorcRevamp.Content.Items.Weapons.Ranged.Specialist;
using tsorcRevamp.Content.Items.Weapons.Summon;
using tsorcRevamp.Content.Items.Weapons.Summon.BeetleIdol;
using tsorcRevamp.Content.Items.Weapons.Summon.BeetleIdol.Projectiles;
using tsorcRevamp.Content.Items.Weapons.Summon.NullSpriteStaff;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Bases;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Buffs;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Projectiles.CirclingProjectiles;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.DarkCloud;
using tsorcRevamp.Content.Projectiles.Enemy.Gwyn;
using tsorcRevamp.Content.Projectiles.Enemy.Okiku;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;
using tsorcRevamp.Content.Projectiles.Enemy.WyvernMage;
using tsorcRevamp.Content.Projectiles.Magic;
using tsorcRevamp.Content.Projectiles.Melee.Boomerangs;
using tsorcRevamp.Content.Projectiles.Ranged;
using tsorcRevamp.Content.Projectiles.Ranged.Ammo;
using tsorcRevamp.Content.Projectiles.Summon;
using tsorcRevamp.Content.Projectiles.Summon.Archer;
using tsorcRevamp.Content.Projectiles.Summon.EtherianWyvern;
using tsorcRevamp.Content.Projectiles.Summon.Phoenix;
using tsorcRevamp.Content.Projectiles.Summon.PhotonicDownpour;
using tsorcRevamp.Content.Projectiles.Summon.SamuraiBeetle;
using tsorcRevamp.Content.Projectiles.Summon.ShatteredReflection;
using tsorcRevamp.Content.Projectiles.Summon.SunsetQuasar;
using tsorcRevamp.Content.Projectiles.Summon.Tetsujin;
using tsorcRevamp.Content.Projectiles.Summon.TripleThreat;
using tsorcRevamp.Content.Projectiles.Throwing;
using tsorcRevamp.Systems;
using tsorcRevamp.Systems.ArcaneSorcery;
using tsorcRevamp.Systems.CeruleanFlask;
using tsorcRevamp.Systems.EstusFlask;
using tsorcRevamp.Systems.OverCrit;
using tsorcRevamp.Textures;
using tsorcRevamp.NPCs.Bosses.Birds;
using tsorcRevamp.NPCs.Bosses.Demons;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.GrandOccultist;
using tsorcRevamp.NPCs.Bosses.Triad;
using tsorcRevamp.NPCs.Enemies.Archer;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Systems.Electrocute;
using DemonSpirit = tsorcRevamp.NPCs.Enemies.DemonSpirit;

namespace tsorcRevamp
{
    public class tsorcRevamp : Mod
    {
        public class tsorcItemDropRuleConditions
        {
            public static IItemDropRuleCondition SuperHardmodeRule;
            public static IItemDropRuleCondition FirstBagRule;
            public static IItemDropRuleCondition CursedRule;
            public static IItemDropRuleCondition FirstBagCursedRule;
            public static IItemDropRuleCondition AdventureModeRule;
            public static IItemDropRuleCondition NonAdventureModeRule;
            public static IItemDropRuleCondition NonExpertFirstKillRule;
            public static IItemDropRuleCondition DownedSkeletronRule;
            public static IItemDropRuleCondition DownedSkeletronOrNitoRule;
            public static IItemDropRuleCondition RemixWorldDropCondition;
            public static IItemDropRuleCondition NonRemixWorldDropCondition;
        }

        public enum BossExtras
        {
            EstusFlaskShard = 0b1000,
            GuardianSoul = 0b0100,
            StaminaVessel = 0b0010,
            SublimeBoneDust = 0b0001,
            DarkSoulsOnly = 0b0000,
            SoulVessel = 0b10000
        };

        public static ModKeybind toggleDragoonBoots;
        public static ModKeybind reflectionShiftKey;
        public static ModKeybind specialAbility;
        public static ModKeybind WitchScream;
        public static ModKeybind KrakensCast;
        public static ModKeybind WolfRing;
        public static ModKeybind WingsOfSeath;
        public static ModKeybind Shunpo;
        public static ModKeybind PrintPosition;
        public static ModKeybind StorageKey;
        public static ModKeybind SecondSlotKey;
        public static ModKeybind ActiveShieldKey;
        public static bool isAdventureMap = false;
        public static int DarkSoulCustomCurrencyId;
        internal bool UICooldown = false;
        internal bool worldButtonClicked = false;
        internal static int worldDownloadFailures = 0;
        internal static int RemixworldDownloadFailures = 0;
        internal static int musicModDownloadFailures = 0;
        public static List<int> KillAllowed;
        public static List<int> PlaceAllowed;
        public static List<int> DroppableTiles = new List<int>();
        public static List<int> Unbreakable;
        public static List<int> IgnoredTiles;
        public static List<int> CrossModTiles;
        public static List<int> PlaceAllowedModTiles;
        public static List<int> BannedItems;
        // Item types that must never auto-deposit into the Dark Souls Storage box. Grab-on-touch resource
        // pickups (hearts, mana stars, nebula boosters, stamina droplets) belong here — they're consumed on
        // contact and would otherwise be filed away and re-collected endlessly. Populated in PopulateArrays().
        public static HashSet<int> StorageExcludedTypes;
        public static List<int> RestrictedHooks;
        // Accessories live in Player.armor[3..9] (5 base slots + the two extra ones); this is the exclusive end for scan loops.
        // Do not use `8 + Player.extraAccessorySlots`: that field is only 0/1 (the Demon Heart flag) and skips slots 8 and 9.
        public const int AccessorySlotEnd = 10;
        public static List<int> DisabledRecipes = new List<int>();
        public static List<int> EnemiesOOA;
        public static List<int> GiantWormSegments;
        public static List<int> DevourerSegments;
        public static List<int> TombCrawlerSegments;
        public static List<int> DiggerSegments;
        public static List<int> LeechSegments;
        public static List<int> SeekerSegments;
        public static List<int> DuneSplicerSegments;
        public static List<int> StardustWormSegments;
        public static List<int> CrawltipedeSegments;
        public static List<int> EaterOfWorldsSegments;
        public static List<int> DestroyerSegments;
        public static List<int> JungleWyvernSegments;
        public static List<int> JuvenileJungleWyvernSegments;
        public static List<int> ParasyticWormSegments;
        public static List<int> SerpentOfTheAbyssSegments;
        public static List<int> WyvernMageDiscipleSegments;
        public static List<int> SerrisSegments;
        public static List<int> GhostDragonSegments;
        public static List<int> HellkiteDragonSegments;
        public static List<int> GreatSerpentSegments;
        public static List<int> LichKingSerpentSegments;
        public static List<int> SeathSegments;
        // NPCs that intentionally set active=false mid-AI to transform into a different NPC (boss intros) or
        // vanish (portals/visions) — NOT a despawn bug. The dynamic-event anti-despawn revival in GlobalNPC.PostAI
        // must skip these, or it revives them the instant they try to transform, breaking the intro sequence.
        public static List<int> SelfDeactivatingNPCs;
        public static List<int> UntargetableNPCs;
        public static List<int> HumanNPCs;
        public static List<int> MageNPCs;
        public static List<int> NatureNPCs;
        public static List<int> UndeadNPCs;
        public static List<int> GhostNPCs;
        public static List<int> WaterNPCs;
        public static List<int> WormNPCs;
        public static List<int> VanillaMeleeBlackList;
        public static Dictionary<BossExtras, (IItemDropRuleCondition Condition, int ID)> BossExtrasDescription;
        public static Dictionary<int, BossExtras> AssignedBossExtras;
        public static Dictionary<int, int> BossBagIDtoNPCID;
        public static Dictionary<int, List<int>> RemovedBossBagLoot;
        public static Dictionary<int, List<IItemDropRule>> AddedBossBagLoot;
        public static Dictionary<int, List<(int ID, int Count)>> ModifiedRecipes;
        public static Dictionary<int, Vector2> WhipTipBases;
        public static Dictionary<int, float> WhipRanges;
        public static Dictionary<int, int> ManaIncreasingItems;
        //Active Shields Revamp: maps shield item type -> block balance data. Populated in PopulateArrays().
        public static Dictionary<int, ActiveShieldData> ActiveShieldRegistry;
        //Active Shields Revamp: NPC types that the shield "body-block" wall should stop even though they're flagged
        //as bosses (mini-boss / elite knight types). Populated in PopulateArrays().
        public static HashSet<int> BodyBlockableNPCs;

        /// <summary>Accessories allowed to roll the stamina-regen prefixes (Refreshing / Revitalizing /
        /// Invigorating). See Prefixes/Refreshing.cs — CanRoll gates on membership here.</summary>
        public static HashSet<int> StaminaPrefixAccessories;

        /// <summary>Axe/pick/hammer-flagged items that should be priced as real weapons (the plain legacy
        /// swing-speed stamina formula, same as any sword) rather than as utility tools (the flat
        /// ToolSwingStaminaMult / ToolCombatHitSurcharge rate). Consulted directly at each stamina cost/
        /// gate/tooltip site that checks item.pick/axe/hammer — see
        /// tsorcDocs/StaminaSystem_DPSPricingRetro.md for why this is no longer centralized behind
        /// UsesOutputBasedWeaponCost (that function used to double as the tool-vs-weapon router before
        /// DPS-aware pricing was reverted; now it only distinguishes CoinGun, so it can't do this job too).</summary>
        public static HashSet<int> WeaponClassifiedTools;

        internal BonfireUIState BonfireUIState;
        internal UserInterface _bonfireUIState; //"but zeo!", you say
        internal WeaponReinforcementUIState WeaponReinforcementUI;
        internal UserInterface _weaponReinforcementUI;
        internal DarkSoulCounterUIState DarkSoulCounterUIState;
        internal UserInterface _darkSoulCounterUIState; //"prefacing a name with an underscore is supposed to be for private fields!"
        internal UserInterface EmeraldHeraldUserInterface;
        internal EstusFlaskUI EstusFlaskUIState;
        internal CeruleanFlaskUI CeruleanFlaskUIState;
        internal UserInterface _estusFlaskUIState; //okay
        internal UserInterface _ceruleanFlaskUIState; //idk what to say
        internal PotionBagUIState PotionUIState;
        internal UserInterface PotionBagUserInterface;
        internal StorageUIState StorageUIState;
        internal UserInterface StorageUserInterface;
        internal CustomMapUIState DownloadUIState;
        internal UserInterface DownloadUI;
        internal MapMarkersUIState MarkerState;

        internal EnemySelectionUIState EnemySelectionUI;
        internal UserInterface _enemySelectionUI;
        internal SpawnPointConfigUIState SpawnPointConfigUI;
        internal UserInterface _spawnPointConfigUI;
        internal UserInterface MarkerInterface;

        public static FieldInfo AudioLockInfo;
        public static FieldInfo ActiveSoundInstancesInfo;
        public static FieldInfo AreSoundsPausedInfo;
        public static FieldInfo TrackedSoundsInfo;

        public static Effect TheAbyssEffect;
        public static Effect RetShockwaveEffect;
        public static Effect SpazShockwaveEffect;
        public static Effect CatShockwaveEffect;
        public static Effect ArtoriasNovaDistortionEffect;
        //public static Effect AttraidiesEffect;

        public static bool MusicNeedsUpdate = false;
        public static bool justUpdatedMusic = false;
        public static bool ReloadNeeded = false;
        public static bool SpecialReloadNeeded = false;
        public static bool DownloadingMusic = false;
        public static float MusicDownloadProgress = 0;
        public static string newMapUpdateString = "";
        public static string newRemixMapUpdateString = "";
        public static float MapDownloadProgress = 0;
        public static float MapDownloadTotalBytes = 0;
        public static float RemixMapDownloadProgress = 0;
        public static float RemixMapDownloadTotalBytes = 0;
        public static ModKeybind DodgerollKey;
        //public static ModHotKey SwordflipKey;

        internal static bool[] CustomDungeonWalls;

        public static bool ActuationBypassActive = false;

        public static int MarkerSelected = -1;

        public static SoapstoneTileEntity NearbySoapstone;
        public static bool NearbySoapstoneMouse;
        public static float NearbySoapstoneMouseDistance;

        // Location banner state. Drawn by tsorcRevampSystems.PostDrawInterface.
        // LastShownLocationId tracks the most recently announced location so re-entering the same
        // area doesn't re-trigger until a different location is seen (or the session resets).
        public static int LastShownLocationId = -1;
        public static string LocationBannerText;
        public static Color LocationBannerColor = Color.White;
        public static int LocationBannerTimer; // counts down in frames; 0 = inactive
        public const int LOCATION_BANNER_FADE_IN = 30;
        public const int LOCATION_BANNER_HOLD = 360;   // 6s hold (was 4s; +2s to give players more time to read)
        public const int LOCATION_BANNER_FADE_OUT = 60;
        public const int LOCATION_BANNER_TOTAL = LOCATION_BANNER_FADE_IN + LOCATION_BANNER_HOLD + LOCATION_BANNER_FADE_OUT;

        public static void ShowAnnouncementBanner(string text, Color? color = null)
        {
            LocationBannerText = text.ToUpperInvariant();
            LocationBannerColor = color ?? Color.White;
            LocationBannerTimer = LOCATION_BANNER_TOTAL;
        }

        public static Texture2D NoiseTurbulent;
        public static Texture2D NoiseSplotchy;
        public static Texture2D NoiseWavy;
        public static Texture2D NoiseCircuit;
        public static Texture2D NoiseVoronoi;
        public static Texture2D NoiseMarble;
        public static Texture2D NoiseSmooth;
        public static Texture2D NoiseSwirly;
        public static Texture2D NoisePerlin;

        public override void Load()
        {
            TextureAssets.Npc[NPCID.EyeofCthulhu] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/EyeofCthulhu/NPC_4");
            //TextureAssets.Npc[NPCID.ServantofCthulhu] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/EyeofCthulhu/NPC_5"); // reverted to vanilla servant (custom 2-frame sprite framed/animated wrong)
            //TextureAssets.Npc[NPCID.SkeletronHead] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Skeletron/NPC_35");
            //TextureAssets.Npc[NPCID.DungeonGuardian] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Skeletron/NPC_68");
            TextureAssets.Npc[NPCID.Deerclops] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/AncestralSpirit");
            TextureAssets.NpcHeadBoss[39] = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/AncestralSpirit_Head_Boss");
            TextureAssets.Gore[GoreID.DeerclopsHead] = ModContent.Request<Texture2D>("tsorcRevamp/Gores/AncestorSpirit_Gore_1");
            TextureAssets.Gore[GoreID.DeerclopsAntler] = ModContent.Request<Texture2D>("tsorcRevamp/Gores/AncestorSpirit_Gore_3");
            TextureAssets.Gore[GoreID.DeerclopsBody] = ModContent.Request<Texture2D>("tsorcRevamp/Gores/AncestorSpirit_Gore_5");
            TextureAssets.Gore[GoreID.DeerclopsArm] = ModContent.Request<Texture2D>("tsorcRevamp/Gores/AncestorSpirit_Gore_6");
            TextureAssets.Gore[GoreID.DeerclopsLeg] = ModContent.Request<Texture2D>("tsorcRevamp/Gores/AncestorSpirit_Gore_7");

            toggleDragoonBoots = KeybindLoader.RegisterKeybind(this, "Dragoon Boots", Microsoft.Xna.Framework.Input.Keys.Z);
            reflectionShiftKey = KeybindLoader.RegisterKeybind(this, "Reflection Shift", Microsoft.Xna.Framework.Input.Keys.O);
            DodgerollKey = KeybindLoader.RegisterKeybind(this, "Dodge Roll", Microsoft.Xna.Framework.Input.Keys.LeftShift);
            specialAbility = KeybindLoader.RegisterKeybind(this, "Special Ability", Microsoft.Xna.Framework.Input.Keys.Q);
            WolfRing = KeybindLoader.RegisterKeybind(this, "Wolf Ring", Microsoft.Xna.Framework.Input.Keys.Y);
            WingsOfSeath = KeybindLoader.RegisterKeybind(this, "Wings of Seath speed toggle", Microsoft.Xna.Framework.Input.Keys.U);
            //armor set bonus keybinds
            WitchScream = KeybindLoader.RegisterKeybind(this, "Witchking Scream", Microsoft.Xna.Framework.Input.Keys.V);
            KrakensCast = KeybindLoader.RegisterKeybind(this, "Krakens Cast", Microsoft.Xna.Framework.Input.Keys.V);
            Shunpo = KeybindLoader.RegisterKeybind(this, "Shunpo", Microsoft.Xna.Framework.Input.Keys.V);
            //SwordflipKey = KeybindLoader.RegisterKeybind(this, "Sword Flip", Microsoft.Xna.Framework.Input.Keys.P);
            PrintPosition = KeybindLoader.RegisterKeybind(this, "Print Position", Microsoft.Xna.Framework.Input.Keys.P);
            StorageKey = KeybindLoader.RegisterKeybind(this, "Open Storage", Microsoft.Xna.Framework.Input.Keys.T);
            SecondSlotKey = KeybindLoader.RegisterKeybind(this, "2nd Slot", "Mouse2");
            // Optional dedicated block key for the Active Shields Revamp. Unbound by default — "None" never matches a
            // pressed key name, so it simply never fires, and right mouse stays the default way to raise a shield.
            // Bound, it is a second, independent block input that ignores the right-click rules, so a weapon with
            // its own alt-fire can no longer steal the guard (see tsorcRevampActiveShieldPlayer.ComputeBlocking).
            ActiveShieldKey = KeybindLoader.RegisterKeybind(this, "Raise Shield", "None");

            DarkSoulCustomCurrencyId = CustomCurrencyManager.RegisterCurrency(new DarkSoulCustomCurrency(ModContent.ItemType<DarkSoulItem>(), 999_999L));

            BonfireUIState = new BonfireUIState();
            _bonfireUIState = new UserInterface();

            WeaponReinforcementUI = new WeaponReinforcementUIState();
            _weaponReinforcementUI = new UserInterface();

            DarkSoulCounterUIState = new DarkSoulCounterUIState();
            //if (!Main.dedServ) DarkSoulCounterUIState.Activate();
            _darkSoulCounterUIState = new UserInterface();

            EstusFlaskUIState = new EstusFlaskUI();
            //if (!Main.dedServ) EstusFlaskUIState.Activate();
            _estusFlaskUIState = new UserInterface();

            CeruleanFlaskUIState = new CeruleanFlaskUI();
            _ceruleanFlaskUIState = new UserInterface();

            PotionUIState = new PotionBagUIState();
            PotionBagUserInterface = new UserInterface();

            StorageUIState = new StorageUIState();
            StorageUserInterface = new UserInterface();


            DownloadUIState = new CustomMapUIState();
            DownloadUI = new UserInterface();

            MarkerState = new MapMarkersUIState();

            EnemySelectionUI = new EnemySelectionUIState();
            _enemySelectionUI = new UserInterface();
            SpawnPointConfigUI = new SpawnPointConfigUIState();
            _spawnPointConfigUI = new UserInterface();
            MarkerInterface = new UserInterface();


            ApplyMethodSwaps();
            
            ApplyILs();
            PopulateArrays();

            //Load the Expanded Adventure (2400-tall) coordinate override table + formula constants. Must run on the
            //server too (coordinates matter server-side), so keep it above the dedServ early-return.
            ExpandedWorldTransform.Load();

            if (Main.dedServ)
                return;

            // MainMenu/Menu.ogg is intentionally kept beside the menu assets instead of under a
            // folder named Music, so tModLoader will not autoload it as a music track.
            MusicLoader.AddMusic(this, "MainMenu/Menu");

            BonfireUIState.Activate();
            _bonfireUIState.SetState(BonfireUIState);
            WeaponReinforcementUI.Activate();
            _weaponReinforcementUI.SetState(WeaponReinforcementUI);
            _darkSoulCounterUIState.SetState(DarkSoulCounterUIState);

            _estusFlaskUIState.SetState(EstusFlaskUIState);

            _ceruleanFlaskUIState.SetState(CeruleanFlaskUIState);

            PotionBagUserInterface.SetState(PotionUIState);
            StorageUIState.Activate();
            StorageUserInterface.SetState(StorageUIState);
            DownloadUI.SetState(DownloadUIState);

            _enemySelectionUI.SetState(EnemySelectionUI);
            _spawnPointConfigUI.SetState(SpawnPointConfigUI);
            MarkerState.Activate();
            MarkerInterface.SetState(MarkerState);

            Main.QueueMainThreadAction(TransparentTextureHandler.TransparentTextureFix);

            tsorcRevamp Instance = this;

            SpazmatismV2.secondStageHeadSlot = AddBossHeadTexture(UsefulFunctions.RefactorableFilepath(typeof(SpazmatismV2)) + "_Head_Boss_2", -1);
            RetinazerV2.secondStageHeadSlot = AddBossHeadTexture(UsefulFunctions.RefactorableFilepath(typeof(RetinazerV2)) + "_Head_Boss_2", -1);
            Cataluminance.secondStageHeadSlot = AddBossHeadTexture(UsefulFunctions.RefactorableFilepath(typeof(Cataluminance)) + "_Head_Boss_2", -1);

            TheAbyssEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/TheAbyssShader", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Filters.Scene["tsorcRevamp:TheAbyss"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(TheAbyssEffect), "TheAbyssShaderPass").UseImage("Images/Misc/noise"), EffectPriority.Low);


            RetShockwaveEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/TriadShockwave", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Filters.Scene["tsorcRevamp:RetShockwave"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(RetShockwaveEffect), "TriadShockwavePass").UseImage("Images/Misc/noise"), EffectPriority.VeryHigh);
            SpazShockwaveEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/TriadShockwave", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Filters.Scene["tsorcRevamp:SpazShockwave"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(SpazShockwaveEffect), "TriadShockwavePass").UseImage("Images/Misc/noise"), EffectPriority.VeryHigh);
            CatShockwaveEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/TriadShockwave", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Filters.Scene["tsorcRevamp:CatShockwave"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(CatShockwaveEffect), "TriadShockwavePass").UseImage("Images/Misc/noise"), EffectPriority.VeryHigh);
            ArtoriasNovaDistortionEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/ScreenFilters/TriadShockwave", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Filters.Scene["tsorcRevamp:ArtoriasNovaDistortion"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(ArtoriasNovaDistortionEffect), "TriadShockwavePass").UseImage("Images/Misc/noise"), EffectPriority.VeryHigh);

            NoiseTurbulent = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/TurbulentNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseSplotchy = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/SplotchyNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseWavy = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/WavyNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseCircuit = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/CircuitNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseVoronoi = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/VoronoiNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseMarble = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/MarbleNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseSmooth = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/SmoothNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoiseSwirly = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/SwirlyNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            NoisePerlin = (Texture2D)ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/PerlinNoise", ReLogic.Content.AssetRequestMode.ImmediateLoad);

            //AttraidiesEffect = Instance.GetEffect("Effects/ScreenFilters/AttraidiesShader");
            //Filters.Scene["tsorcRevamp:AttraidiesShader"] = new Filter(new ScreenShaderData(new Terraria.Ref<Effect>(AttraidiesEffect), "AttraidiesShaderPass").UseImage("Images/Misc/noise"), EffectPriority.Low);

            EmeraldHeraldUserInterface = new UserInterface();


            /*
            if (!Main.dedServ)
            {
                Main.instance.LoadNPC(NPCID.TheDestroyer);
                TextureAssets.Npc[NPCID.TheDestroyer] = ModContent.Request<Texture2D>("NPCs/Bosses/TheDestroyer/NPC_134");
                Main.instance.LoadNPC(NPCID.TheDestroyerBody);
                TextureAssets.Npc[NPCID.TheDestroyerBody] = ModContent.Request<Texture2D>("NPCs/Bosses/TheDestroyer/NPC_135");
                Main.instance.LoadNPC(NPCID.TheDestroyerTail);
                TextureAssets.Npc[NPCID.TheDestroyerTail] = ModContent.Request<Texture2D>("NPCs/Bosses/TheDestroyer/NPC_136");
                Main.instance.LoadGore(156);
                TextureAssets.Gore[156] = ModContent.Request<Texture2D>("NPCs/Bosses/TheDestroyer/Gore_156");
                Main.instance.LoadNPC(NPCID.Probe);
                TextureAssets.Npc[NPCID.Probe] = ModContent.Request<Texture2D>("NPCs/Bosses/TheDestroyer/NPC_139");
            }*/
            
            UpdateCheck();

            if (!Main.dedServ)
            {
                _ = Systems.BetaUpdater.CheckForUpdateAsync();
            }
        }
        private void PopulateArrays()
        {
            // Poise/stagger per-enemy tuning table (knockback-resist flinch dial + PoiseMax).
            NPCs.tsorcRevampGlobalNPC.PopulatePoiseProfiles();

            #region tsorcItemDropRuleConditions class
            tsorcItemDropRuleConditions.SuperHardmodeRule = new SuperHardmodeRule();
            tsorcItemDropRuleConditions.FirstBagRule = new FirstBagRule();
            tsorcItemDropRuleConditions.CursedRule = new CursedRule();
            tsorcItemDropRuleConditions.FirstBagCursedRule = new FirstBagCursedRule();
            tsorcItemDropRuleConditions.AdventureModeRule = new AdventureModeRule();
            tsorcItemDropRuleConditions.NonAdventureModeRule = new NonAdventureModeRule();
            tsorcItemDropRuleConditions.NonExpertFirstKillRule = new NonExpertFirstKillRule();
            tsorcItemDropRuleConditions.DownedSkeletronRule = new DownedSkeletronRule();
            tsorcItemDropRuleConditions.DownedSkeletronOrNitoRule = new DownedSkeletronOrNitoRule();
            #endregion
            //--------
            #region Active Shields Revamp registry
            //Block cost = ceil(BaseCost + incomingDamage * DamageFactor). Lower = better shield.
            //See tsorcDocs/ActiveShieldsRevamp.md for the full balance table and design.
            //ActiveShieldData(baseCost, damageFactor, moveSpeedMult, resource). Lower base/factor = better; higher moveSpeedMult = slows less.
            //Base pool is 125 stamina, growing to ~250-275 fully upgraded; costs are ordered by progression so each shield is a step up.
            ActiveShieldRegistry = new Dictionary<int, ActiveShieldData>
            {
                //--- Mod physical shields (stamina) --- ActiveShieldData(base, factor, moveMult, activeDefense, knockback[, resource]). moveMult slow ~12%(0.88)→1%(0.99); knockback 4→7.
                { ModContent.ItemType<IronShield>(),          new ActiveShieldData(32f, 0.42f, 0.88f, 2, 4.0f) },
                { ModContent.ItemType<SpikedIronShield>(),     new ActiveShieldData(29f, 0.39f, 0.89f, 3, 4.2f) },
                { ModContent.ItemType<AncientDemonShield>(),    new ActiveShieldData(25f, 0.36f, 0.91f, 5, 4.8f) },
                // GREATSHIELD archetype: takes no chip at all (dragonscale stops the whole blow), and pays for it with
                // a much longer post-block regen pause, a heavier slow, and an always-on regen tax ("equip load") that
                // costs you even when you never raise it. The alternative to leaking HP is leaking tempo.
                // The three greatshields (DragonCrest → Paladin's → Frozen) get progressively less punishing.
                // All three trimmed -0.15 off blockRegenDelayMult (was 1.75/1.7/1.6) — the no-chip trade was
                // landing as more punishing than intended; the flat trim keeps the relative spacing/progression
                // between the three untouched while softening the pause across the board.
                { ModContent.ItemType<DragonCrestShield>(),     new ActiveShieldData(24f, 0.35f, 0.87f, 5, 5.0f, ShieldResource.Stamina, chipFactor: 0f, blockRegenDelayMult: 1.60f, passiveRegenPenalty: 0.05f) }, // repositioned to mid pre-hardmode
                { ModContent.ItemType<MythrilBulwark>(),                   new ActiveShieldData(22f, 0.32f, 0.92f, 6, 5.2f) },
                { ModContent.ItemType<IceboundMythrilAegis>(),  new ActiveShieldData(9f,  0.14f, 0.99f, 8, 7.0f) },

                //--- Melee Shield family (stamina) ---
                { ModContent.ItemType<GazingShield>(),                      new ActiveShieldData(24f, 0.34f, 0.91f, 6, 5.0f) },
                { ModContent.ItemType<BeholderShield>(),                    new ActiveShieldData(20f, 0.29f, 0.94f, 8, 5.6f) },
                { ModContent.ItemType<BeholderShield2>(),                   new ActiveShieldData(14f, 0.21f, 0.96f, 11, 6.2f) },
                { ModContent.ItemType<EnchantedBeholderShield2>(),          new ActiveShieldData(11f, 0.18f, 0.98f, 13, 6.6f) },

                //--- Magic wards (mana + a flat stamina sip) --- activeDefense 0
                { ModContent.ItemType<ManaShield>(),            new ActiveShieldData(40f, 0.45f, 0.95f, 0, 5.0f, ShieldResource.Mana) },
                { ModContent.ItemType<Celestriad>(),                    new ActiveShieldData(30f, 0.35f, 0.97f, 0, 4.0f, ShieldResource.Mana) },

                //--- Vanilla physical shields (stamina) --- keep native vanilla defense (activeDefense unused for these)
                // passiveResistance (percent) is the always-on DR vanilla shields never had; mod shields add theirs in their own UpdateAccessory.
                { ItemID.CobaltShield,    new ActiveShieldData(30f, 0.40f, 0.89f, 0, 4.4f, passiveResistance: 4f) },
                { ItemID.ObsidianShield,  new ActiveShieldData(27f, 0.38f, 0.90f, 0, 4.6f, passiveResistance: 5f) },
                // GREATSHIELD archetype (hardmode entry): the tower shield of the vanilla line.
                { ItemID.PaladinsShield,  new ActiveShieldData(21f, 0.30f, 0.88f, 0, 5.4f, ShieldResource.Stamina, chipFactor: 0f, blockRegenDelayMult: 1.55f, passiveRegenPenalty: 0.05f, passiveResistance: 7f) },
                { ItemID.AnkhShield,      new ActiveShieldData(18f, 0.27f, 0.95f, 0, 5.8f, passiveResistance: 8f) },
                // GREATSHIELD archetype (top of the line): a wall of ice — nothing chips through, but you barely move
                // and recover slowly. The lighter Ankh/Hero shields around it stay leaky-but-nimble by contrast, so
                // upgrading Frozen → Hero is a side-grade (lose no-chip, gain mobility + utility), not a strict win.
                { ItemID.FrozenShield,    new ActiveShieldData(15f, 0.23f, 0.90f, 0, 6.0f, ShieldResource.Stamina, chipFactor: 0f, blockRegenDelayMult: 1.45f, passiveRegenPenalty: 0.05f) },
                { ItemID.HeroShield,      new ActiveShieldData(12f, 0.20f, 0.97f, 0, 6.5f, passiveResistance: 10f) }, // top vanilla shield (Ankh + Frozen + Berserker)
                // Shield of Cthulhu: early-game right-click block (7% slow, def 2). Its vanilla double-tap dash is
                // untouched and shows the shield while dashing (see tsorcRevampActiveShieldPlayer.PostUpdate).
                // BUCKLER archetype: the opposite trade — leaks the most chip of any physical shield, but recovers
                // fastest (0.7x pause) and barely slows you. Rewards short reactive blocks, punishes turtling.
                { ItemID.EoCShield,       new ActiveShieldData(30f, 0.40f, 0.95f, 2, 4.0f, ShieldResource.Stamina, chipFactor: 0.175f, blockRegenDelayMult: 0.7f, passiveResistance: 2f) },
            };
            UsefulFunctions.InitializeImmortalProjectiles();

            //Mini-boss / elite enemies that are flagged npc.boss but should still be stopped by the shield wall.
            //(True bosses not in this set push straight through, as intended.)
            BodyBlockableNPCs = new HashSet<int>
            {
                ModContent.NPCType<NPCs.Invaders.RedKnight>(),
                ModContent.NPCType<NPCs.Invaders.BlackKnight>(),
                ModContent.NPCType<NPCs.Invaders.GreatRedKnight>(),
                ModContent.NPCType<NPCs.Bosses.SuperHardMode.Gwyn>(),
                ModContent.NPCType<NPCs.Bosses.Primordial.PrimeGwyn>(),
                ModContent.NPCType<NPCs.Bosses.SuperHardMode.Artorias>(),
                ModContent.NPCType<NPCs.Invaders.HeroofLumelia>(),
                ModContent.NPCType<NPCs.FriendlyPuppets.MirrorInvader>(),
            };
            #endregion
            //--------
            #region Stamina-regen prefix eligibility
            // Which accessories may roll Refreshing / Revitalizing / Invigorating (+4 / +6 / +8% stamina regen).
            //
            // Restricted to MOBILITY accessories. The prefixes are PrefixCategory.Accessory, so before this they
            // could roll on any of the 7 accessory slots — and since reforging is unlimited, a determined player
            // could reach +56% stamina regen that no per-item audit catches and no single tooltip communicates.
            // That made it the largest regen source in the game, invisibly.
            //
            // Restricting by TYPE rather than capping the stack was the deliberate choice: an ineligible accessory
            // simply rolls an ordinary prefix instead, so nothing is silently wasted (unlike a "highest roll only"
            // rule, which would quietly make duplicate rolls dead). It also gives mobility gear an identity.
            // Realistically you'd wear 3-4 of these at once, so the practical ceiling is ~+24-32% and it costs you
            // real slots to get there.
            //
            // TO ADD MORE: just add the item type here. Everything in Items/Accessories/Mobility/ belongs.
            StaminaPrefixAccessories = new HashSet<int>
            {
                // --- Mod mobility accessories (Items/Accessories/Mobility/) ---
                ModContent.ItemType<BootsOfHaste>(),
                ModContent.ItemType<ChloranthyRing>(),
                ModContent.ItemType<ChloranthyRing2>(),
                ModContent.ItemType<DragoonBoots>(),
                ModContent.ItemType<GhostStep>(),
                ModContent.ItemType<ReflectionShift>(),
                ModContent.ItemType<SpeedTalisman>(),
                ModContent.ItemType<SupersonicBoots>(),

                // --- Vanilla movement-speed accessories --- included so a player on vanilla boots isn't shut
                // out arbitrarily. Deliberately the SPEED line only, not every mobility item: wings, balloons and
                // the ninja/dodge gear are left off to keep the eligible slot count (and therefore the stack) low.
                ItemID.HermesBoots,
                ItemID.FlurryBoots,
                ItemID.SailfishBoots,
                ItemID.SandBoots, // Dunerider Boots
                ItemID.AmphibianBoots,
                ItemID.FairyBoots,
                ItemID.SpectreBoots,
                ItemID.LightningBoots,
                ItemID.FrostsparkBoots,
                ItemID.TerrasparkBoots,
                ItemID.AnkletoftheWind,
                ItemID.Aglet,
            };
            #endregion
            //--------
            #region Weapon-classified pick/axe/hammer items
            // Every pick/axe/hammer-flagged item defaults to the flat utility-tool stamina rate, on the
            // assumption that tool power means "this is primarily for chopping/mining." A roster audit
            // showed that assumption is wrong for almost everything here: every mod axe/hammer except the
            // two genuine tools below deals real combat damage (8-325) and lives under Items/Weapons/ —
            // they're weapons that happen to chop wood, not tools that happen to deal damage. Being priced
            // like a utility tool meant a strong axe paid the SAME flat rate as a weak one, with no regard
            // for how hard either one actually hits.
            //
            // This registry originally routed weapon-classified items into DPS-aware output-based pricing
            // instead; that system was reverted for the general roster (see
            // tsorcDocs/StaminaSystem_DPSPricingRetro.md — reported as inconsistent and punishing for
            // high damage/DPS builds, confirmed mechanically). The registry's actual finding — which items
            // here are real weapons vs. genuine tools — was never the problem, so it stayed: items on this
            // list now just fall through to the plain legacy swing-speed cost, same as any sword, instead
            // of the flat tool rate.
            //
            // Left OFF this list deliberately — genuine utility tools, priced flat on purpose:
            //   - DiamondPickaxe (0 damage, pure mining tool)
            //   - HeavenPiercer (Items/Tools/, pick=999/axe=199 — a hamdrax-style tool-first item; its 42
            //     damage is a side benefit of tool power, not the other way around, same as vanilla's
            //     Drax/Picksaw/PickaxeAxe hamaxes, which are also left on the flat rate for consistency)
            //
            // TO ADD MORE: any future axe/hammer/pick WEAPON (real damage, lives under Items/Weapons/)
            // belongs here. A genuine tool (built for mining/chopping, damage is incidental) should not.
            WeaponClassifiedTools = new HashSet<int>
            {
                ModContent.ItemType<AncientFireAxe>(),
                ModContent.ItemType<AncientFireAxeShort>(),
                ModContent.ItemType<BrokenDualBladedAxe>(),
                ModContent.ItemType<DualBladedAxe>(),
                ModContent.ItemType<DunlendingAxe>(),
                ModContent.ItemType<ForgottenPoisonAxe>(),
                ModContent.ItemType<ForgottenRuneAxe>(),
                ModContent.ItemType<GigantAxe>(),
                ModContent.ItemType<AncientWarhammer>(),
                ModContent.ItemType<Mjolnir>(),
            };
            #endregion
            //--------
            #region Unbreakable list
            Unbreakable = new List<int>() {
                TileID.Platforms, TileID.Signs, TileID.Teleporter, TileID.TeleportationPylon, //platforms, altars, signs, teleporters, pylons, 22 ie demonite ore was removed here as it should be breakable
                TileID.MusicBoxes, TileID.LunarMonolith, TileID.BloodMoonMonolith, TileID.VoidMonolith, //music boxes, all monoliths
                TileID.Rope, TileID.Chain, TileID.VineRope, TileID.SilkRope, TileID.WebRope, //all ropes and chain
                TileID.Spikes, TileID.WoodenSpikes, TileID.LandMine, TileID.RollingCactus, //spikes, jungle spikes, land mines, rolling cactus
                TileID.Statues, TileID.AlphabetStatues, TileID.BoulderStatue, TileID.Traps, TileID.Boulder, TileID.Explosives, TileID.Firework, TileID.Detonator, TileID.FakeContainers, TileID.FakeContainers2, //all statues, traps, boulders, explosives, party rockets, detonator, trapped chests
                TileID.ActiveStoneBlock, TileID.InactiveStoneBlock, TileID.Bubble, TileID.Grate, TileID.GrateClosed, TileID.LunarOre, //toggled stone blocks, bubbles, grates open and closed, Luminite
                TileID.Lever, TileID.PressurePlates, TileID.Switches, TileID.InletPump, TileID.OutletPump, TileID.Timers, TileID.LogicGateLamp, TileID.LogicGate, TileID.ConveyorBeltLeft, TileID.ConveyorBeltRight, TileID.LogicSensor, TileID.WirePipe, TileID.AnnouncementBox, TileID.WeightedPressurePlate, TileID.WireBulb, TileID.GemLocks, TileID.ProjectilePressurePad, // ALL (other) WIRING
                ItemID.RedLight, ItemID.GreenLight, TileID.DesertFossil
            };
            #endregion
            //--------
            #region KillAllowed list
            KillAllowed = new List<int>() {
                //6, 7, 8, 9, 22, 37, 58, 63, 64, 65, 66, 67, 67, 68, 107, 108, 111, 166, 167, 168, 169, 211, 221, 222, 223, //All Ores
                //50, //books (Boss tome can be bought, or a few books can be found in the village for crafting it)
                //56, 79, 85, //obsidian, beds, tombstones (misc notable disables)
                TileID.Torches, TileID.Bottles, // torches, tabled bottles 
                TileID.Heart, TileID.LifeFruit, TileID.ManaCrystal,
                TileID.Trees, TileID.Saplings, TileID.MushroomTrees, TileID.PalmTree, TileID.Bamboo, TileID.TreeAmethyst, TileID.TreeTopaz, TileID.TreeSapphire, TileID.TreeEmerald, TileID.TreeRuby, TileID.TreeDiamond, TileID.TreeAmber, TileID.GemSaplings, TileID.VanityTreeSakuraSaplings, TileID.VanityTreeSakura, TileID.VanityTreeWillowSaplings, TileID.VanityTreeYellowWillow, // all trees and saplings
                TileID.Tables, TileID.Tables2, TileID.Kegs, TileID.Blendomatic, TileID.MeatGrinder, TileID.DyeVat, TileID.ImbuingStation, TileID.TeaKettle, //tables, specialized crafting stations
                TileID.Anvils, TileID.Furnaces, TileID.WorkBenches, TileID.Hellforge, TileID.Loom, TileID.CookingPots, TileID.Bookcases, TileID.Sawmill, TileID.TinkerersWorkbench, TileID.AdamantiteForge, TileID.MythrilAnvil, TileID.Sinks, TileID.Autohammer, TileID.HeavyWorkBench, TileID.AlchemyTable, TileID.LunarCraftingStation, //core crafting stations
                TileID.Solidifier, TileID.BoneWelder, TileID.FleshCloningVat, TileID.GlassKiln, TileID.LihzahrdFurnace, TileID.LivingLoom, TileID.SkyMill, TileID.IceMachine, TileID.SteampunkBoiler, TileID.HoneyDispenser, TileID.LesionStation, //theme furniture crafting stations
                TileID.Containers, TileID.Containers2, TileID.PiggyBank, TileID.Safes, TileID.DefendersForge, TileID.Banners, TileID.WarTableBanner, TileID.SharpeningStation, TileID.AmmoBox, TileID.CrystalBall, TileID.BewitchingTable, TileID.WarTable, TileID.CatBast, TileID.SliceOfCake, //chests, piggy bank, safe, defenders forge, banners, buff stations
                TileID.Candles, TileID.WaterCandle, TileID.PlatinumCandle, TileID.PeaceCandle, TileID.ClayPot, TileID.Cannon, TileID.BeachPiles, TileID.Crystals, //all candles, clay pot, cannons, seashells, crystal/gelatin shards 
                TileID.MushroomPlants, TileID.Cactus, TileID.Coral, TileID.ImmatureHerbs, TileID.MatureHerbs, TileID.BloomingHerbs, TileID.DyePlants, TileID.Pumpkins, TileID.GardenGnome,//mushrooms, cactus, coral, all forms of herbs, dye plants, pumpkins, garden gnome
                TileID.Mannequin, TileID.Womannequin, TileID.DisplayDoll, TileID.Painting3X3, TileID.GolfTrophies, TileID.MasterTrophyBase, //all mannequins, trophies and relics
                TileID.BreakableIce, TileID.MagicalIceBlock, TileID.SeaweedPlanter, TileID.AbigailsFlower, //thin ice (breakable kind), Ice Rod's ice, seaweed/herb planters, abigail's flower
                TileID.CrackedBlueDungeonBrick, TileID.CrackedGreenDungeonBrick, TileID.CrackedPinkDungeonBrick,
                TileID.Sunflower, TileID.Pots, TileID.Cobweb, TileID.Vines, TileID.JungleVines, TileID.HallowedVines, TileID.CrimsonVines, TileID.VineFlowers, TileID.MushroomVines, //sunflower, pots, cobwebs, all cuttable vine
                TileID.ShadowOrbs, TileID.CorruptThorns, TileID.JungleThorns, TileID.CrimsonThorns, TileID.Sand, TileID.Pearlsand, TileID.Ebonsand, TileID.Crimsand, TileID.Silt, TileID.Slush, TileID.LandMine, TileID.RollingCactus, //orbs/hearts, all thorns, all sands, land mines, rolling cactus
                TileID.Stalactite, TileID.ExposedGems, TileID.SmallPiles, TileID.LargePiles, TileID.LargePiles2, TileID.PlantDetritus, TileID.OasisPlants, TileID.Larva, TileID.PlanteraBulb, TileID.AntlionLarva, //all ambient objects (background breakables), QB Larva, Plantera Bulb
                TileID.Campfire, TileID.HangingLanterns, //Sunflowers, Campfires, Lanterns(including Heart Lantern and Star in a Bottle)
                TileID.Sundial, TileID.Moondial, //Sundial, Moondial
                TileID.LivingFire, TileID.LivingCursedFire, TileID.LivingDemonFire, TileID.LivingFrostFire, TileID.LivingIchor,
                TileID.CopperCoinPile, TileID.SilverCoinPile, TileID.GoldCoinPile, TileID.PlatinumCoinPile
            };
            #endregion
            //--------
            #region PlaceAllowed list
            PlaceAllowed = new List<int>() {
                TileID.Torches, TileID.Bottles, // torches, tabled bottles 
                TileID.Trees, TileID.Saplings, TileID.MushroomTrees, TileID.PalmTree, TileID.Bamboo, TileID.TreeAmethyst, TileID.TreeTopaz, TileID.TreeSapphire, TileID.TreeEmerald, TileID.TreeRuby, TileID.TreeDiamond, TileID.TreeAmber, TileID.GemSaplings, TileID.VanityTreeSakuraSaplings, TileID.VanityTreeSakura, TileID.VanityTreeWillowSaplings, TileID.VanityTreeYellowWillow, // all trees and saplings
                TileID.Tables, TileID.Tables2, TileID.Kegs, TileID.Blendomatic, TileID.MeatGrinder, TileID.DyeVat, TileID.ImbuingStation, TileID.TeaKettle, //tables, specialized crafting stations
                TileID.Anvils, TileID.Furnaces, TileID.WorkBenches, TileID.Hellforge, TileID.Loom, TileID.CookingPots, TileID.Bookcases, TileID.Sawmill, TileID.TinkerersWorkbench, TileID.AdamantiteForge, TileID.MythrilAnvil, TileID.Sinks, TileID.Autohammer, TileID.HeavyWorkBench, TileID.AlchemyTable, TileID.LunarCraftingStation, //core crafting stations
                TileID.Solidifier, TileID.BoneWelder, TileID.FleshCloningVat, TileID.GlassKiln, TileID.LihzahrdFurnace, TileID.LivingLoom, TileID.SkyMill, TileID.IceMachine, TileID.SteampunkBoiler, TileID.HoneyDispenser, TileID.LesionStation, //theme furniture crafting stations
                TileID.Containers, TileID.Containers2, TileID.PiggyBank, TileID.Safes, TileID.DefendersForge, TileID.Banners, TileID.WarTableBanner, TileID.SharpeningStation, TileID.AmmoBox, TileID.CrystalBall, TileID.BewitchingTable, TileID.WarTable, TileID.CatBast, TileID.SliceOfCake, //chests, piggy bank, safe, defenders forge, banners, buff stations
                TileID.Candles, TileID.WaterCandle, TileID.PlatinumCandle, TileID.PeaceCandle, TileID.ClayPot, TileID.Cannon, TileID.BeachPiles, //all candles, clay pot, cannons, seashells
                TileID.MushroomPlants, TileID.Cactus, TileID.Coral, TileID.ImmatureHerbs, TileID.MatureHerbs, TileID.BloomingHerbs, TileID.DyePlants, TileID.Pumpkins, TileID.GardenGnome, //mushrooms, cactus, coral, all forms of herbs, dye plants, pumpkins, garden gnome
                TileID.Mannequin, TileID.Womannequin, TileID.DisplayDoll, TileID.Painting3X3, TileID.GolfTrophies, TileID.MasterTrophyBase, //all mannequins, trophies and relics
                TileID.SeaweedPlanter, //seaweed/herb planters
                TileID.Sunflower, TileID.Campfire, TileID.HangingLanterns, //Sunflowers, Campfires, Lanterns(including Heart Lantern and Star in a Bottle)
                TileID.Sundial, TileID.Moondial, //Sundial, Moondial
                TileID.Grass,
                TileID.CopperCoinPile, TileID.SilverCoinPile, TileID.GoldCoinPile, TileID.PlatinumCoinPile,
                TileID.Pigronata
            };
            #endregion
            //--------
            #region IgnoredTiles list
            IgnoredTiles = new List<int>() {
                TileID.Torches, TileID.Heart, TileID.LifeFruit, TileID.Banners,
                TileID.Trees, TileID.Saplings, TileID.MushroomTrees, TileID.PalmTree, TileID.Bamboo, TileID.TreeAmethyst, TileID.TreeTopaz, TileID.TreeSapphire, TileID.TreeEmerald, TileID.TreeRuby, TileID.TreeDiamond, TileID.TreeAmber, TileID.GemSaplings, TileID.VanityTreeSakuraSaplings, TileID.VanityTreeSakura, TileID.VanityTreeWillowSaplings, TileID.VanityTreeYellowWillow, // all trees and saplings
                TileID.Crystals, TileID.BeachPiles, TileID.BreakableIce, TileID.AbigailsFlower, //crystal/gelatin shards, seashells, thin ice (breakable kind), abigail's flower
                TileID.MushroomPlants, TileID.Cactus, TileID.Coral, TileID.ImmatureHerbs, TileID.MatureHerbs, TileID.BloomingHerbs, TileID.DyePlants, TileID.Pumpkins, //mushrooms, cactus, coral, all forms of herbs, dye plants, pumpkins
                TileID.Sunflower, TileID.Pots, TileID.Cobweb, TileID.Vines, TileID.JungleVines, TileID.HallowedVines, TileID.CrimsonVines, TileID.VineFlowers, TileID.MushroomVines, //sunflower, pots, cobwebs, all cuttable vine
                TileID.ShadowOrbs, TileID.CorruptThorns, TileID.JungleThorns, TileID.CrimsonThorns, TileID.LandMine, TileID.RollingCactus, //orbs/hearts, all thorns, land mines, rolling cactus
                TileID.Stalactite, TileID.ExposedGems, TileID.SmallPiles, TileID.LargePiles, TileID.LargePiles2, TileID.PlantDetritus, TileID.OasisPlants, TileID.Larva, TileID.PlanteraBulb, TileID.AntlionLarva, //all ambient objects (background breakables), QB Larva, Plantera Bulb
                TileID.Plants, TileID.Plants2, TileID.CorruptPlants, TileID.JunglePlants, TileID.JunglePlants2, TileID.HallowedPlants, TileID.HallowedPlants2, TileID.LongMoss, TileID.CrimsonPlants, TileID.LilyPad, TileID.Cattail, TileID.SeaOats, TileID.OasisPlants, TileID.Seaweed, //cuttable plants - all biomes
                TileID.Lever, TileID.PressurePlates, TileID.Switches, TileID.InletPump, TileID.OutletPump, TileID.Timers, TileID.LogicGateLamp, TileID.LogicGate, TileID.ConveyorBeltLeft, TileID.ConveyorBeltRight, TileID.LogicSensor, TileID.WirePipe, TileID.AnnouncementBox, TileID.WeightedPressurePlate, TileID.WireBulb, TileID.GemLocks, TileID.ProjectilePressurePad, //wiring, incl pressure plates
                TileID.WoodenBeam, TileID.LivingFire, TileID.LivingFrostFire, TileID.LivingCursedFire, TileID.LivingDemonFire, TileID.LivingUltrabrightFire, TileID.ChimneySmoke, TileID.FishingCrate,
                TileID.Pigronata
            };
            #endregion
            //--------
            #region CrossModTiles list
            CrossModTiles = new List<int>();

            Mod MagicStorage;
            if (ModLoader.TryGetMod("MagicStorage", out MagicStorage))
            {
                CrossModTiles.Add(MagicStorage.Find<ModTile>("CraftingAccess").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("RemoteAccess").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("StorageAccess").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("StorageComponent").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("StorageHeart").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("StorageUnit").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("StorageConnector").Type);
                CrossModTiles.Add(MagicStorage.Find<ModTile>("EnvironmentAccess").Type);
            }

            Mod MagicStorageExtra;
            if (ModLoader.TryGetMod("MagicStorageExtra", out MagicStorageExtra))
            {
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("CraftingAccess").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("CreativeStorageUnit").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("RemoteAccess").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("StorageAccess").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("StorageComponent").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("StorageHeart").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("StorageUnit").Type);
                CrossModTiles.Add(MagicStorageExtra.Find<ModTile>("StorageConnector").Type);
            }

            Mod ThoriumMod;
            if (ModLoader.TryGetMod("ThoriumMod", out ThoriumMod))
            {
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("MagentaTorch").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("BlackTorch").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("DeeplightTorch").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("BloodAltar").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("ConductorsStand").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("ArcaneArmorFabricator").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("BirdFeederTileGrounded").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("BirdFeederTileHanging").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("ChristmasCenter").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("GuidesFinalGiftTile").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("HalloweenCenter").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("AncientPhylactery").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("ThoriumAnvil").Type);
                CrossModTiles.Add(ThoriumMod.Find<ModTile>("SoulForgeNew").Type);
            }

            #endregion
            //--------
            #region PlaceAllowedModTiles list
            PlaceAllowedModTiles = new List<int>()
            {
                ModContent.TileType<NecromancyAltarTile>(),
                ModContent.TileType<EnemyBannerTile>(),
                ModContent.TileType<AncestralSpiritTrophyTile>(), ModContent.TileType<AncestralSpiritRelicTile>(),
                ModContent.TileType<TheRageTrophyTile>(), ModContent.TileType<TheRageRelicTile>(),
                ModContent.TileType<TheSorrowTrophyTile>(), ModContent.TileType<TheSorrowRelicTile>(),
                ModContent.TileType<TheHunterTrophyTile>(), ModContent.TileType<TheHunterRelicTile>(),
                ModContent.TileType<TheMachineTrophyTile>(), ModContent.TileType<TheMachineRelicTile>(),
                ModContent.TileType<RetinazerTrophyTile>(), ModContent.TileType<SpazmatismTrophyTile>(), ModContent.TileType<CataluminanceTrophyTile>(), ModContent.TileType<TheTriadRelicTile>()
            };
            #endregion
            //--------
            #region DroppableTiles list
            DroppableTiles = new List<int>()
            {
                TileID.AbigailsFlower,
                TileID.Crystals,
                TileID.Heart,
                TileID.LifeFruit,
                TileID.ManaCrystal,
                TileID.ShadowOrbs,
                //TileID.Cobweb,
                TileID.Plants,
                TileID.Plants2,
                TileID.CorruptPlants,
                TileID.CrimsonPlants,
                TileID.HallowedPlants,
                TileID.HallowedPlants2,
                TileID.JungleGrass,
                TileID.JunglePlants,
                TileID.JunglePlants2,
                TileID.BloomingHerbs,
                TileID.ImmatureHerbs,
                TileID.MatureHerbs,
                TileID.MushroomGrass,
                TileID.MushroomPlants,
                TileID.MushroomTrees,
                TileID.MushroomVines,
                TileID.Trees,
                TileID.TreeAmber,
                TileID.TreeAmethyst,
                TileID.TreeAsh,
                TileID.TreeDiamond,
                TileID.TreeEmerald,
                TileID.TreeRuby,
                TileID.TreeSapphire,
                TileID.TreeTopaz,
                TileID.ChristmasTree,
                TileID.PalmTree,
                TileID.PineTree,
                TileID.VanityTreeSakura,
                TileID.VanityTreeSakuraSaplings,
                TileID.VanityTreeWillowSaplings,
                TileID.VanityTreeYellowWillow,
                TileID.Books,
                TileID.Pigronata
            };
            #endregion
            //--------
            #region BannedItems list
            BannedItems = new List<int>()
            {
                ItemID.CandyApple,
                ItemID.BananaSplit,
                ItemID.RodofDiscord,
                ItemID.CorruptionKey,
                ItemID.CrimsonKey,
                ItemID.HallowedKey,
                ItemID.JungleKey,
                ItemID.FrozenKey,
                ItemID.MechanicalEye,
                ItemID.MechanicalSkull,
                ItemID.MechanicalWorm
            };
            #endregion
            //--------
            #region StorageExcludedTypes list
            // Auto-deposit-on-pickup is disabled entirely (see tsorcGlobalItem.OnPickup), so this exclusion
            // list is no longer needed there. Left commented out rather than deleted in case auto-deposit is
            // reinstated later. IsStorageDepositable no longer reads it at all — deposits are manual and only
            // filter on `favorited` — so reviving auto-deposit means re-adding the check there too.
            // StorageExcludedTypes = new HashSet<int>()
            // {
            //     // Life pickups (Heart + Halloween/Christmas variants)
            //     ItemID.Heart, ItemID.CandyApple, ItemID.CandyCane,
            //     // Mana pickups (Star + Halloween/Christmas variants)
            //     ItemID.Star, ItemID.SoulCake, ItemID.SugarPlum,
            //     // Nebula armor boosters
            //     ItemID.NebulaPickup1, ItemID.NebulaPickup2, ItemID.NebulaPickup3,
            //     // Permanent stat-up consumables — keep handy, don't bury them
            //     ItemID.LifeCrystal, ItemID.LifeFruit, ItemID.ManaCrystal,
            //     // Goodie/present bags (boss "Treasure Bags" + fishing crates are caught dynamically in IsStorageDepositable)
            //     ItemID.GoodieBag, ItemID.Present,
            //     // Mod resource droplets / currency (consumed or spent at altars, not stored)
            //     ModContent.ItemType<StaminaDroplet>(),
            //     ModContent.ItemType<Items.Materials.DarkSoul>(),
            //     ModContent.ItemType<SoulCoin>(),
            // };
            #endregion
            //--------
            #region RestrictedHooks list
            RestrictedHooks = new List<int>()
            {
                ItemID.SlimeHook,
                ItemID.SquirrelHook,
                ItemID.BatHook,
                ItemID.CandyCaneHook,
                ItemID.FishHook
            };
            #endregion
            //--------
            #region DisabledRecipes list
            DisabledRecipes = new List<int>()
            {
                #region Accessories IDs
                ItemID.ObsidianSkull
                #endregion
                ,
                #region Armor IDs
                    #region Multiclass
                    ItemID.HallowedPlateMail,
                    ItemID.HallowedGreaves
                    #endregion
                    ,
                    #region Mage
                    ItemID.JungleHat,
                    ItemID.JungleShirt,
                    ItemID.JunglePants
                    ,
                    ItemID.MeteorHelmet,
                    ItemID.MeteorSuit,
                    ItemID.MeteorLeggings
                    ,
                    ItemID.HallowedHeadgear
                    ,
                    ItemID.SpectreHood,
                    ItemID.SpectreMask,
                    ItemID.SpectreRobe,
                    ItemID.SpectrePants
                    #endregion
                    ,
                    #region Melee
                    ItemID.MoltenHelmet,
                    ItemID.MoltenBreastplate,
                    ItemID.MoltenGreaves
                    ,
                    ItemID.HallowedMask
                    ,
                    ItemID.TurtleHelmet,
                    ItemID.TurtleScaleMail,
                    ItemID.TurtleLeggings
                    ,
                    ItemID.BeetleHelmet,
                    ItemID.BeetleShell,
                    ItemID.BeetleScaleMail,
                    ItemID.BeetleLeggings
                    #endregion
                    ,
                    #region Ranged
                    ItemID.NecroHelmet,
                    ItemID.NecroBreastplate,
                    ItemID.NecroGreaves
                    ,
                    ItemID.HallowedHelmet
                    ,
                    ItemID.ShroomiteHeadgear,
                    ItemID.ShroomiteHelmet,
                    ItemID.ShroomiteMask,
                    ItemID.ShroomiteBreastplate,
                    ItemID.ShroomiteLeggings
                    #endregion
                    ,
                    #region Summoner
                    ItemID.ObsidianHelm,
                    ItemID.ObsidianShirt,
                    ItemID.ObsidianPants
                    ,
                    ItemID.SpiderBreastplate,
                    ItemID.SpiderGreaves
                    ,
                    ItemID.HallowedHood
                    ,
                    ItemID.SpookyHelmet,
                    ItemID.SpookyBreastplate,
                    ItemID.SpookyLeggings
                    #endregion
                #endregion
                ,
                #region BossSummoners IDs
                ItemID.GoblinBattleStandard,
                ItemID.SlimeCrown,
                ItemID.SuspiciousLookingEye,
                ItemID.WormFood,
                ItemID.BloodySpine,
                ItemID.Abeemination,
                ItemID.DeerThing,
                ItemID.MechanicalEye,
                ItemID.MechanicalSkull,
                ItemID.MechanicalWorm,
                ItemID.CelestialSigil
                #endregion
                ,
                #region Large Gems IDs
                ItemID.LargeAmber,
                ItemID.LargeAmethyst,
                ItemID.LargeDiamond,
                ItemID.LargeEmerald,
                ItemID.LargeRuby,
                ItemID.LargeSapphire,
                ItemID.LargeTopaz
                #endregion
                ,
                #region Pickaxes IDs
                ItemID.MoltenPickaxe,
                ItemID.CobaltDrill,
                ItemID.CobaltPickaxe,
                ItemID.PalladiumDrill,
                ItemID.PalladiumPickaxe,
                ItemID.MythrilDrill,
                ItemID.MythrilPickaxe,
                ItemID.OrichalcumDrill,
                ItemID.OrichalcumPickaxe,
                ItemID.AdamantiteDrill,
                ItemID.AdamantitePickaxe,
                ItemID.TitaniumDrill,
                ItemID.TitaniumPickaxe,
                ItemID.Drax,
                ItemID.PickaxeAxe
                #endregion
                ,
                #region Potions
                ItemID.FlaskofFire,         // default recipe which contains Hellstone Ore
                ModContent.ItemType<ArmorDrugPotion>(),
                ItemID.ObsidianSkinPotion
                #endregion
                ,
                #region Ropes IDs
                ItemID.RopeCoil,
                ItemID.VineRopeCoil,
                ItemID.WebRope,
                ItemID.SilkRope,
                ItemID.WebRopeCoil,
                ItemID.SilkRopeCoil
                #endregion
                ,
                #region Weapon IDs
                    #region Mage
                    // nothing here yet
                    #endregion
                    // ,
                    #region Melee
                    ItemID.BladeofGrass,
                    ItemID.Excalibur
                    #endregion
                    ,
                    #region Ranged
                    ItemID.Sandgun
                    #endregion
                    ,
                    #region Summoner
                        #region Whips
                        ItemID.ThornWhip,
                        ItemID.BoneWhip,
                        ItemID.CoolWhip,
                        ItemID.SwordWhip,
                        #endregion
                        
                        #region Minions
                        ItemID.SpiderStaff
                        #endregion
                        
                        #region Sentries

                        #endregion
                    #endregion
                #endregion
                ,
                #region Wings IDs
                ItemID.AngelWings,
                ItemID.DemonWings,
                ItemID.FairyWings,
                ItemID.HarpyWings,
                ItemID.ButterflyWings,
                ItemID.BoneWings,
                ItemID.FlameWings,
                ItemID.FrozenWings,
                ItemID.BatWings,
                ItemID.BeeWings,
                ItemID.TatteredFairyWings,
                ItemID.SpookyWings,
                ItemID.GhostWings,
                ItemID.BeetleWings,
                ItemID.WingsSolar,
                ItemID.WingsNebula,
                ItemID.WingsStardust,
                ItemID.WingsVortex
                #endregion
                ,
                #region Blocks/Furniture
                ItemID.DirtBlock, ItemID.StoneBlock, ItemID.Wood, ItemID.WoodenDoor, ItemID.StoneWall, ItemID.DirtWall, ItemID.WoodenChair,
                ItemID.EbonstoneBlock, ItemID.WoodWall, ItemID.WoodPlatform, ItemID.CopperChandelier, ItemID.SilverChandelier, ItemID.GoldChandelier,
                ItemID.GrayBrick, ItemID.GrayBrickWall, ItemID.RedBrick, ItemID.RedBrickWall, ItemID.ClayBlock, ItemID.BlueBrick, ItemID.BlueBrickWall,
                ItemID.ChainLantern, ItemID.GreenBrick, ItemID.GreenBrickWall, ItemID.PinkBrick, ItemID.PinkBrickWall, ItemID.GoldBrick, ItemID.GoldBrickWall,
                ItemID.SilverBrick, ItemID.SilverBrickWall, ItemID.CopperBrick, ItemID.CopperBrickWall, ItemID.Sign, ItemID.MudBlock, ItemID.ObsidianBrick,
                ItemID.HellstoneBrick, ItemID.Bed, ItemID.Piano, ItemID.Dresser, ItemID.Bench, ItemID.Bathtub, ItemID.LampPost, ItemID.TikiTorch,
                ItemID.CookingPot, ItemID.Candelabra, ItemID.Throne, ItemID.Bowl, ItemID.Toilet, ItemID.GrandfatherClock, ItemID.ArmorStatue,
                ItemID.GlassWall, ItemID.PearlsandBlock, ItemID.PearlstoneBlock, ItemID.PearlstoneBrick, ItemID.IridescentBrick, ItemID.MudstoneBlock,
                ItemID.CobaltBrick, ItemID.MythrilBrick, ItemID.PearlstoneBrickWall, ItemID.IridescentBrickWall, ItemID.MudstoneBrickWall,
                ItemID.CobaltBrickWall, ItemID.MythrilBrickWall, ItemID.SiltBlock, ItemID.SwordStatue, ItemID.ShieldStatue, ItemID.BatStatue,
                ItemID.FishStatue, ItemID.BunnyStatue, ItemID.ReaperStatue, ItemID.WomanStatue, ItemID.GargoyleStatue, ItemID.GloomStatue,
                ItemID.CrabStatue, ItemID.HammerStatue, ItemID.PotionStatue, ItemID.SpearStatue, ItemID.CrossStatue, ItemID.BowStatue, ItemID.BoomerangStatue,
                ItemID.BootStatue, ItemID.BirdStatue, ItemID.AxeStatue, ItemID.TreeStatue, ItemID.AnvilStatue, ItemID.PickaxeStatue, ItemID.PillarStatue,
                ItemID.PotStatue, ItemID.SunflowerStatue, ItemID.PlankedWall, ItemID.WoodenBeam, ItemID.ActiveStoneBlock, ItemID.InactiveStoneBlock,
                ItemID.Boulder, ItemID.DemoniteBrick, ItemID.Explosives, ItemID.InletPump, ItemID.OutletPump, ItemID.Timer1Second, ItemID.Timer3Second,
                ItemID.Timer5Second, ItemID.CandyCaneBlock, ItemID.CandyCaneWall, ItemID.GreenCandyCaneBlock, ItemID.GreenCandyCaneWall, ItemID.SnowBlock,
                ItemID.SnowBrick, ItemID.SnowBrickWall, ItemID.AdamantiteBeam, ItemID.AdamantiteBeamWall, ItemID.DemoniteBrickWall, ItemID.SandstoneBrick,
                ItemID.SandstoneBrickWall, ItemID.EbonstoneBrick, ItemID.EbonstoneBrickWall, ItemID.RedStucco, ItemID.YellowStucco, ItemID.GreenStucco,
                ItemID.GrayStucco, ItemID.RedStuccoWall, ItemID.YellowStuccoWall, ItemID.GreenStuccoWall, ItemID.GrayStuccoWall, ItemID.Ebonwood,
                ItemID.RichMahogany, ItemID.Pearlwood, ItemID.EbonwoodWall, ItemID.RichMahoganyWall, ItemID.PearlwoodWall, ItemID.EbonwoodPlatform,
                ItemID.RichMahoganyPlatform, ItemID.PearlwoodPlatform, ItemID.BonePlatform, ItemID.EbonwoodPiano, ItemID.RichMahoganyPiano,
                ItemID.PearlwoodPiano, ItemID.EbonwoodBed, ItemID.RichMahoganyBed, ItemID.PearlwoodBed, ItemID.EbonwoodDresser, ItemID.RichMahoganyDresser,
                ItemID.PearlwoodDresser, ItemID.EbonwoodDoor, ItemID.RichMahoganyDoor, ItemID.PearlwoodDoor, ItemID.RainbowBrick, ItemID.RainbowBrickWall,
                ItemID.IceBlock, ItemID.TinChandelier, ItemID.TungstenChandelier, ItemID.PlatinumChandelier, ItemID.PlatinumCandelabra, ItemID.TinBrick,
                ItemID.TungstenBrick, ItemID.PlatinumBrick, ItemID.TinBrickWall, ItemID.TungstenBrickWall, ItemID.PlatinumBrickWall, ItemID.CactusWall,
                ItemID.Cloud, ItemID.CloudWall, ItemID.SlimeBlock, ItemID.FleshBlock, ItemID.MushroomWall, ItemID.RainCloud, ItemID.BoneBlock,
                ItemID.FrozenSlimeBlock, ItemID.BoneBlockWall, ItemID.SlimeBlockWall, ItemID.FleshBlockWall, ItemID.AsphaltBlock, ItemID.CactusDoor,
                ItemID.FleshDoor, ItemID.MushroomDoor, ItemID.LivingWoodDoor, ItemID.BoneDoor, ItemID.SunplateBlock, ItemID.DiscWall, ItemID.CrimstoneBlock,
                ItemID.SkywareDoor//currently up to ID 837
                #endregion
            };
            #endregion
            //--------
            #region AssignedBossExtras dictionary
            AssignedBossExtras = new Dictionary<int, BossExtras>()
            {   
                #region Vanilla
                {   ItemID.KingSlimeBossBag         , BossExtras.StaminaVessel      },
                {   ItemID.EyeOfCthulhuBossBag      , BossExtras.DarkSoulsOnly      },
                {   ItemID.EaterOfWorldsBossBag     , BossExtras.EstusFlaskShard    },
                {   ItemID.BrainOfCthulhuBossBag    , BossExtras.StaminaVessel      },
                {   ItemID.QueenBeeBossBag          , BossExtras.DarkSoulsOnly      },
                {   ItemID.SkeletronBossBag         , BossExtras.DarkSoulsOnly      }, // Sublime Bone Dust moved to Barrowlord Ossric
                {   ItemID.WallOfFleshBossBag       , BossExtras.EstusFlaskShard    },
                {   ItemID.DestroyerBossBag         , BossExtras.EstusFlaskShard    },
                {   ItemID.TwinsBossBag             , BossExtras.DarkSoulsOnly      },
                {   ItemID.SkeletronPrimeBossBag    , BossExtras.SublimeBoneDust    },
                {   ItemID.PlanteraBossBag          , BossExtras.StaminaVessel      },
                {   ItemID.GolemBossBag             , BossExtras.DarkSoulsOnly      },
                {   ModContent.ItemType<NPCs.Bosses.Ornsmough.OrnsmoughBag>(), BossExtras.DarkSoulsOnly      },
                {   ItemID.FishronBossBag           , BossExtras.StaminaVessel      },
                {   ItemID.CultistBossBag           , BossExtras.DarkSoulsOnly      },
                {   ItemID.MoonLordBossBag          , BossExtras.DarkSoulsOnly      },
                {   ItemID.QueenSlimeBossBag        , BossExtras.StaminaVessel      },
                {   ItemID.FairyQueenBossBag        , BossExtras.DarkSoulsOnly      },
                {   ItemID.BossBagBetsy             , BossExtras.DarkSoulsOnly      },
                {   ItemID.DeerclopsBossBag         , BossExtras.DarkSoulsOnly      },
                #endregion
                //--------
                #region tsorc
                {   ModContent.ItemType<PinwheelBag>()              , BossExtras.EstusFlaskShard
                                                                    | BossExtras.StaminaVessel      },
                {   ModContent.ItemType<VesselOfSoulsBag>()         , BossExtras.StaminaVessel
                                                                    | BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<OolacileDemonBag>()         , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<SlograBag>()                , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<GaibonBag>()                , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<JungleWyvernBag>()          , BossExtras.EstusFlaskShard    },
                {   ModContent.ItemType<AncestralSpiritBag>()       , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<AncientDemonBag>()          , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<HeroOfLumeliaBag>()         , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<GravelordNitoBag>()         , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<TheRageBag>()               , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<TheSorrowBag>()             , BossExtras.EstusFlaskShard    },
                {   ModContent.ItemType<TheHunterBag>()             , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<TheMachineBag>()            , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<TriadBag>()                 , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<WyvernMageBag>()            , BossExtras.SoulVessel         },
                {   ModContent.ItemType<SerrisBag>()                , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<DeathBag>()                 , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<MindflayerIllusionBag>()    , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<AttraidiesBag>()            , BossExtras.EstusFlaskShard    },
                {   ModContent.ItemType<KrakenBag>()                , BossExtras.GuardianSoul
                                                                    | BossExtras.StaminaVessel
                                                                    | BossExtras.EstusFlaskShard    },
                {   ModContent.ItemType<MarilithBag>()              , BossExtras.GuardianSoul
                                                                    | BossExtras.StaminaVessel      
                                                                    | BossExtras.EstusFlaskShard    },
                {   ModContent.ItemType<LichBag>()                  , BossExtras.GuardianSoul
                                                                    | BossExtras.StaminaVessel      },   
                {   ModContent.ItemType<BlightBag>()                , BossExtras.GuardianSoul       },
                {   ModContent.ItemType<ChaosBag>()                 , BossExtras.GuardianSoul
                                                                    | BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<WyvernMageShadowBag>()      , BossExtras.SoulVessel
                                                                    | BossExtras.SublimeBoneDust    }, 
                {   ModContent.ItemType<OolacileSorcererBag>()      , BossExtras.GuardianSoul       },
                {   ModContent.ItemType<ArtoriasBag>()              , BossExtras.GuardianSoul
                                                                    | BossExtras.StaminaVessel      },
                {   ModContent.ItemType<HellkiteBag>()              , BossExtras.GuardianSoul       },
                {   ModContent.ItemType<SeathBag>()                 , BossExtras.SublimeBoneDust    },
                {   ModContent.ItemType<WitchkingBag>()             , BossExtras.GuardianSoul       },
                {   ModContent.ItemType<GreatSerpentBag>()          , BossExtras.StaminaVessel      },
                {   ModContent.ItemType<OolacileSerpentBag>()        , BossExtras.DarkSoulsOnly      },
                {   ModContent.ItemType<DarkCloudBag>()             , BossExtras.DarkSoulsOnly      },
                {   ModContent.ItemType<SoulOfCinderBag>()          , BossExtras.DarkSoulsOnly      },
                {   ModContent.ItemType<GwynBag>()                  , BossExtras.DarkSoulsOnly      }
                #endregion
            };
            #endregion
            //--------
            #region BossExtrasDescription dictionary
            BossExtrasDescription = new Dictionary<BossExtras, (IItemDropRuleCondition Condition, int ID)>()
            {
                {   BossExtras.EstusFlaskShard  , ( tsorcItemDropRuleConditions.FirstBagCursedRule , ModContent.ItemType<EstusFlaskShard>() )   },
                {   BossExtras.GuardianSoul     , ( tsorcItemDropRuleConditions.FirstBagRule       , ModContent.ItemType<GuardianSoul>()    )   },
                {   BossExtras.StaminaVessel    , ( tsorcItemDropRuleConditions.FirstBagRule       , ModContent.ItemType<StaminaVessel>()   )   },
                {   BossExtras.SublimeBoneDust  , ( tsorcItemDropRuleConditions.FirstBagCursedRule , ModContent.ItemType<SublimeBoneDust>() )   },
                {   BossExtras.SoulVessel       , ( tsorcItemDropRuleConditions.FirstBagCursedRule , ModContent.ItemType<SoulVessel>()      )   }
            };
            #endregion
            //--------
            #region BossBagIDtoNPCID dictionary
            BossBagIDtoNPCID = new Dictionary<int, int>()
            {
                #region Vanilla
                {   ItemID.KingSlimeBossBag         , NPCID.KingSlime           },
                {   ItemID.EyeOfCthulhuBossBag      , NPCID.EyeofCthulhu        },
                {   ItemID.EaterOfWorldsBossBag     , NPCID.EaterofWorldsHead   },
                {   ItemID.BrainOfCthulhuBossBag    , NPCID.BrainofCthulhu      },
                {   ItemID.QueenBeeBossBag          , NPCID.QueenBee            },
                {   ItemID.SkeletronBossBag         , NPCID.SkeletronHead       },
                {   ItemID.WallOfFleshBossBag       , NPCID.WallofFlesh         },
                {   ItemID.DestroyerBossBag         , NPCID.TheDestroyer        },
                {   ItemID.TwinsBossBag             , NPCID.Retinazer           },      // and also NPCID.Spazmatism 
                {   ItemID.SkeletronPrimeBossBag    , NPCID.SkeletronPrime      },      // but it doesn't really matter
                {   ItemID.PlanteraBossBag          , NPCID.Plantera            },      // while their values are the same
                {   ItemID.GolemBossBag             , NPCID.Golem               },
                {   ModContent.ItemType<NPCs.Bosses.Ornsmough.OrnsmoughBag>(), ModContent.NPCType<NPCs.Bosses.Ornsmough.Smough>() },
                {   ItemID.FishronBossBag           , NPCID.DukeFishron         },
                {   ItemID.CultistBossBag           , NPCID.CultistBoss         },
                {   ItemID.MoonLordBossBag          , NPCID.MoonLordCore        },
                {   ItemID.QueenSlimeBossBag        , NPCID.QueenSlimeBoss      },
                {   ItemID.FairyQueenBossBag        , NPCID.HallowBoss          },
                {   ItemID.BossBagBetsy             , NPCID.DD2Betsy            },
                {   ItemID.DeerclopsBossBag         , NPCID.Deerclops           },
                #endregion
                //--------
                #region tsorc
                {   ModContent.ItemType<PinwheelBag>()              , ModContent.NPCType<Pinwheel>()                                                    },
                {   ModContent.ItemType<VesselOfSoulsBag>()         , ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>()                    },
                {   ModContent.ItemType<GravelordNitoBag>()         , ModContent.NPCType<NPCs.Bosses.GravelordNito.GravelordNito>()                    },
                {   ModContent.ItemType<OolacileDemonBag>()         , ModContent.NPCType<OolacileDemon>()                                        },
                {   ModContent.ItemType<SlograBag>()                , ModContent.NPCType<Slogra>()                                                      },
                {   ModContent.ItemType<GaibonBag>()                , ModContent.NPCType<Gaibon>()                                                      },
                {   ModContent.ItemType<JungleWyvernBag>()          , ModContent.NPCType<JungleWyvernHead>()                                            },
                {   ModContent.ItemType<AncestralSpiritBag>()       , ModContent.NPCType<AncestralSpirit>()                                             },
                {   ModContent.ItemType<AncientDemonBag>()          , ModContent.NPCType<DefiledDemon>()                                                },
                {   ModContent.ItemType<HeroOfLumeliaBag>()         , ModContent.NPCType<HeroofLumelia>()                                               },
                {   ModContent.ItemType<TheRageBag>()               , ModContent.NPCType<TheRage>()                                                     },
                {   ModContent.ItemType<TheSorrowBag>()             , ModContent.NPCType<TheSorrow>()                                                   },
                {   ModContent.ItemType<TheHunterBag>()             , ModContent.NPCType<TheHunter>()                                                   },
                {   ModContent.ItemType<TheMachineBag>()            , ModContent.NPCType<TheMachine>()                                                  },
                {   ModContent.ItemType<TriadBag>()                 , ModContent.NPCType<Cataluminance>()                                               },
                {   ModContent.ItemType<WyvernMageBag>()            , ModContent.NPCType<WyvernMage>()                                                  },
                {   ModContent.ItemType<SerrisBag>()                , ModContent.NPCType<SerrisX>()                                                     },
                {   ModContent.ItemType<DeathBag>()                 , ModContent.NPCType<Death>()                                                       },
                {   ModContent.ItemType<MindflayerIllusionBag>()    , ModContent.NPCType<BrokenOkiku>()                                                 },
                {   ModContent.ItemType<AttraidiesBag>()            , ModContent.NPCType<Attraidies>()                                                  },
                {   ModContent.ItemType<KrakenBag>()                , ModContent.NPCType<WaterFiendKraken>()                                            },
                {   ModContent.ItemType<MarilithBag>()              , ModContent.NPCType<FireFiendMarilith>()                                           },
                {   ModContent.ItemType<LichBag>()                  , ModContent.NPCType<EarthFiendLich>()                                              },
                {   ModContent.ItemType<BlightBag>()                , ModContent.NPCType<Blight>()                                                      },
                {   ModContent.ItemType<ChaosBag>()                 , ModContent.NPCType<Chaos>()                                                       },
                {   ModContent.ItemType<WyvernMageShadowBag>()      , ModContent.NPCType<WyvernMageShadow>()                                            },
                {   ModContent.ItemType<OolacileSorcererBag>()      , ModContent.NPCType<GrandOccultist>()                                     },
                {   ModContent.ItemType<ArtoriasBag>()              , ModContent.NPCType<Artorias>()                                                    },
                {   ModContent.ItemType<HellkiteBag>()              , ModContent.NPCType<HellkiteDrake>()                                               },
                {   ModContent.ItemType<SeathBag>()                 , ModContent.NPCType<SeathTheScalelessHead>()                                       },
                {   ModContent.ItemType<WitchkingBag>()             , ModContent.NPCType<Witchking>()                                                   },
                {   ModContent.ItemType<GreatSerpentBag>()          , ModContent.NPCType<GreatSerpentHead>()                                        },
                {   ModContent.ItemType<OolacileSerpentBag>()        , ModContent.NPCType<GreatSerpentHead>()                                        },
                {   ModContent.ItemType<DarkCloudBag>()             , ModContent.NPCType<DarkCloud>()                                                   },
                {   ModContent.ItemType<SoulOfCinderBag>()          , ModContent.NPCType<NPCs.Invaders.Marik>()                      },
                {   ModContent.ItemType<GwynBag>()                  , ModContent.NPCType<Gwyn>()                                                        }
                #endregion
            };
            #endregion
            //--------
            #region RemovedBossBagLoot dictionary
            RemovedBossBagLoot = new Dictionary<int, List<int>>()
            {
                #region Vanilla
                {   ItemID.KingSlimeBossBag         ,   new List<int>()
                                                        {
                                                            ItemID.SlimySaddle
                                                        }                                   },
                {   ItemID.EyeOfCthulhuBossBag      ,   new List<int>()
                                                        {
                                                            ItemID.CorruptSeeds
                                                        }
                                                                                            },
                {   ItemID.EaterOfWorldsBossBag     ,   new List<int>()                     },
                {   ItemID.BrainOfCthulhuBossBag    ,   new List<int>()                     },
                {   ItemID.QueenBeeBossBag          ,   new List<int>()                     },
                {   ItemID.SkeletronBossBag         ,   new List<int>()                     },
                {   ItemID.WallOfFleshBossBag       ,   new List<int>()                     },
                {   ItemID.DestroyerBossBag         ,   new List<int>()                     },
                {   ItemID.TwinsBossBag             ,   new List<int>()                     },
                {   ItemID.SkeletronPrimeBossBag    ,   new List<int>()                     },
                {   ItemID.PlanteraBossBag          ,   new List<int>()                     },
                {   ItemID.GolemBossBag             ,   new List<int>()
                                                        {
                                                            ItemID.Picksaw
                                                        }                                   },
                {   ModContent.ItemType<NPCs.Bosses.Ornsmough.OrnsmoughBag>(),   new List<int>()
                                                        {
                                                            ItemID.Picksaw
                                                        }                                   },
                {   ItemID.FishronBossBag           ,   new List<int>()                     },
                {   ItemID.CultistBossBag           ,   new List<int>()                     },
                {   ItemID.MoonLordBossBag          ,   new List<int>()                     },
                {   ItemID.QueenSlimeBossBag        ,   new List<int>()                     },
                {   ItemID.FairyQueenBossBag        ,   new List<int>()                     },
                {   ItemID.BossBagBetsy             ,   new List<int>()                     },
                {   ItemID.DeerclopsBossBag         ,   new List<int>()                     }
                #endregion
            };
            #endregion
            //--------
            #region AddedBossBagLoot dictionary
            AddedBossBagLoot = new Dictionary<int, List<IItemDropRule>>()
            {
                #region Vanilla
                {   ItemID.KingSlimeBossBag         ,   new List<IItemDropRule>()   {
                                                            ItemDropRule.Common(ItemID.SlimySaddle),
                                                            ItemDropRule.Common(ItemID.Katana)
                                                        }                                                          },
                {   ItemID.EyeOfCthulhuBossBag      ,   new List<IItemDropRule>()
                                                        {
                                                            // Vessel of Souls now owns the Eye's early-game kit.
                                                            // ItemDropRule.Common(ItemID.HermesBoots),
                                                            // ItemDropRule.Common(ItemID.HerosHat),
                                                            // ItemDropRule.Common(ItemID.HerosPants),
                                                            // ItemDropRule.Common(ItemID.HerosShirt)
                                                        }                                                                                },
                {   ItemID.EaterOfWorldsBossBag     ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.ByCondition(tsorcItemDropRuleConditions.FirstBagRule, ModContent.ItemType<DarkSoulItem>(), 1, 5000, 5000),
                                                            ItemDropRule.Common(ItemID.GoldCoin, 1, 5, 7),
                                                         }                                                        },
                {   ItemID.BrainOfCthulhuBossBag    ,   new List<IItemDropRule>()                                                        },
                {   ItemID.QueenBeeBossBag          ,   new List<IItemDropRule>()                                                        },
                {   ItemID.SkeletronBossBag         ,   new List<IItemDropRule>()                                                        },
                {   ItemID.WallOfFleshBossBag       ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.Common(ItemID.MoltenPickaxe)
                                                        }                                                                                },
                {   ItemID.DestroyerBossBag         ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.Common(ModContent.ItemType<CrestOfCorruption>()),
                                                            ItemDropRule.Common(ModContent.ItemType<RTQ2>())
                                                        }                                                                                },
                {   ItemID.SkeletronPrimeBossBag    ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.Common(ModContent.ItemType<CrestOfSteel>())
                                                        }                                                                                },
                {   ItemID.PlanteraBossBag          ,   new List<IItemDropRule>()
                                                        {
                                                            // CrestOfLife removed — Plantera is optional now, see MindCube.cs
                                                            ItemDropRule.Common(ModContent.ItemType<SoulOfLife>(), 1, 30, 30)
                                                        }                                                                                },
                {   ModContent.ItemType<NPCs.Bosses.Ornsmough.OrnsmoughBag>(),   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.ByCondition(tsorcItemDropRuleConditions.NonAdventureModeRule,
                                                                                     ItemID.Picksaw, 3)
                                                        }                                                                                },
                {   ItemID.GolemBossBag             ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.Common(ModContent.ItemType<CrestOfStone>()),
                                                            ItemDropRule.ByCondition(tsorcItemDropRuleConditions.AdventureModeRule,
                                                                                     ModContent.ItemType<BrokenPicksaw>()),
                                                            ItemDropRule.ByCondition(tsorcItemDropRuleConditions.NonAdventureModeRule,
                                                                                     ItemID.Picksaw, 3)
                                                        }                                                                                },
                {   ItemID.FishronBossBag           ,   new List<IItemDropRule>()                                                        },
                {   ItemID.CultistBossBag           ,   new List<IItemDropRule>()                                                        },
                {   ItemID.MoonLordBossBag          ,   new List<IItemDropRule>()                                                        },
                {   ItemID.QueenSlimeBossBag        ,   new List<IItemDropRule>()                                                        },
                {   ItemID.FairyQueenBossBag        ,   new List<IItemDropRule>()                                                        },
                {   ItemID.BossBagBetsy             ,   new List<IItemDropRule>()
                                                        {
                                                            ItemDropRule.Common(ModContent.ItemType<EtherianWyvernStaff>())
                                                        } },
                {   ItemID.DeerclopsBossBag         ,   new List<IItemDropRule>()                                                        }
                #endregion
            };
            #endregion
            //--------
            #region ModifiedRecipes List
            ModifiedRecipes = new Dictionary<int, List<(int ID, int Count)>>()
            {
                #region Boss Items
                { ItemID.PumpkinMoonMedallion,       new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<RedTitanite>(), 4),
                                            (ModContent.ItemType<WhiteTitanite>(), 2)
                                        }                                       },
                { ItemID.NaughtyPresent,       new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<BlueTitanite>(), 4),
                                            (ModContent.ItemType<WhiteTitanite>(), 2)
                                        }                                       },
                #endregion

                #region Hooks
                { ItemID.IvyWhip,       new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.GrapplingHook, new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.AmethystHook,  new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.TopazHook,     new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.SapphireHook,  new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.EmeraldHook,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.RubyHook,      new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.DiamondHook,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                { ItemID.AmberHook,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.BeeWax, 1)
                                        }                                       },
                #endregion

                #region Robes
                { ItemID.AmethystRobe,  new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 550)
                                        }                                                   },
                { ItemID.TopazRobe,     new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 600)
                                        }                                                   },
                { ItemID.SapphireRobe,  new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 650)
                                        }                                                   },
                { ItemID.EmeraldRobe,   new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 700)
                                        }                                                   },
                { ItemID.RubyRobe,      new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 750)
                                        }                                                   },
                { ItemID.DiamondRobe,   new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 800)
                                        }                                                   },
                { ItemID.AmberRobe,   new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<DarkSoulItem>(), 200)
                                        }                                                   },
                #endregion

                #region Melee
                { ItemID.BluePhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.GreenPhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.YellowPhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.OrangePhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.PurplePhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.RedPhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.WhitePhasesaber,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.SoulofLight, 5)
                                        }                                                   },
                { ItemID.Zenith,   new List<(int ItemID, int Count)>()
                                        {
                                            (ModContent.ItemType<SoulOfChaos>(), 1),
                                            (ModContent.ItemType<DarkSoulItem>(), 150000)
                                        }                                                   },
                #endregion

                { ItemID.PapyrusScarab,   new List<(int ItemID, int Count)>()
                                        {
                                            (ItemID.PygmyNecklace, 1),
                                            (ModContent.ItemType<DarkSoulItem>(), 20000)
                                        }                                                   },
            };
            #endregion

            //--------
            #region CustomDungeonTiles list
            CustomDungeonWalls = new bool[500];
            for (int i = 0; i < 500; i++)
            {
                CustomDungeonWalls[i] = false;
            }
            CustomDungeonWalls[0] = true; //no wall
            CustomDungeonWalls[34] = true; //sandstone brick wall
            CustomDungeonWalls[63] = true; //flower wall
            CustomDungeonWalls[65] = true; //grass wall
            CustomDungeonWalls[71] = true; //ice wall
            #endregion

            //--------
            #region Worm Segment Lists
            GiantWormSegments = new List<int>()
            {
            NPCID.GiantWormHead,
            NPCID.GiantWormBody,
            NPCID.GiantWormTail
            };

            DevourerSegments = new List<int>()
            {
                NPCID.DevourerHead,
                NPCID.DevourerBody,
                NPCID.DevourerTail
            };

            TombCrawlerSegments = new List<int>()
        {
            NPCID.TombCrawlerHead,
            NPCID.TombCrawlerBody,
            NPCID.TombCrawlerTail
        };

            DiggerSegments = new List<int>()
        {
            NPCID.DiggerHead,
            NPCID.DiggerBody,
            NPCID.DiggerTail
        };

            LeechSegments = new List<int>()
        {
            NPCID.LeechHead,
            NPCID.LeechBody,
            NPCID.LeechTail
        };

            SeekerSegments = new List<int>()
        {
            NPCID.SeekerHead,
            NPCID.SeekerBody,
            NPCID.SeekerTail
        };

            DuneSplicerSegments = new List<int>()
        {
            NPCID.DuneSplicerHead,
            NPCID.DuneSplicerBody,
            NPCID.DuneSplicerTail
        };

            StardustWormSegments = new List<int>()
        {
            NPCID.StardustWormHead,
            NPCID.StardustWormBody,
            NPCID.StardustWormTail
        };

            CrawltipedeSegments = new List<int>()
        {
            NPCID.SolarCrawltipedeHead,
            NPCID.SolarCrawltipedeBody,
            NPCID.SolarCrawltipedeTail
        };

            EaterOfWorldsSegments = new List<int>()
        {
            NPCID.EaterofWorldsHead,
            NPCID.EaterofWorldsBody,
            NPCID.EaterofWorldsTail
        };

            DestroyerSegments = new List<int>()
        {
            NPCID.TheDestroyer,
            NPCID.TheDestroyerBody,
            NPCID.TheDestroyerTail,
            ModContent.NPCType<NPCs.Bosses.TheDestroyer.Original.TheDestroyerOriginal>(),
            ModContent.NPCType<NPCs.Bosses.TheDestroyer.Original.TheDestroyerOriginalBody>(),
            ModContent.NPCType<NPCs.Bosses.TheDestroyer.Original.TheDestroyerOriginalTail>()
        };

            JungleWyvernSegments = new List<int>()
        {
            ModContent.NPCType<JungleWyvernHead>(),
            ModContent.NPCType<JungleWyvernBody>(),
            ModContent.NPCType<JungleWyvernBody2>(),
            ModContent.NPCType<JungleWyvernBody3>(),
            ModContent.NPCType<JungleWyvernLegs>(),
            ModContent.NPCType<JungleWyvernTail>()
        };

            JuvenileJungleWyvernSegments = new List<int>()
        {
            ModContent.NPCType<JungleWyvernJuvenileHead>(),
            ModContent.NPCType<JungleWyvernJuvenileBody>(),
            ModContent.NPCType<JungleWyvernJuvenileBody2>(),
            ModContent.NPCType<JungleWyvernJuvenileBody3>(),
            ModContent.NPCType<JungleWyvernJuvenileLegs>(),
            ModContent.NPCType<JungleWyvernJuvenileTail>()
        };

            ParasyticWormSegments = new List<int>()
        {
            ModContent.NPCType<ParasyticWormHead>(),
            ModContent.NPCType<ParasyticWormBody>(),
            ModContent.NPCType<ParasyticWormTail>()
        };

            SerpentOfTheAbyssSegments = new List<int>()
        {
            ModContent.NPCType<SerpentOfTheAbyssHead>(),
            ModContent.NPCType<SerpentOfTheAbyssBody>(),
            ModContent.NPCType<SerpentOfTheAbyssTail>()
        };

            WyvernMageDiscipleSegments = new List<int>() //Wyvern Mage's Dragon
        {
            ModContent.NPCType<WyvernMageDiscipleHead>(),
            ModContent.NPCType<WyvernMageDiscipleBody>(),
            ModContent.NPCType<WyvernMageDiscipleBody2>(),
            ModContent.NPCType<WyvernMageDiscipleBody3>(),
            ModContent.NPCType<WyvernMageDiscipleLegs>(),
            ModContent.NPCType<WyvernMageDiscipleTail>()
        };

            SerrisSegments = new List<int>()
        {
            ModContent.NPCType<SerrisHead>(),
            ModContent.NPCType<SerrisBody>(),
            ModContent.NPCType<SerrisTail>()
        };

            GhostDragonSegments = new List<int>() //Wyvern Mage Shadow's Dragon
        {
            ModContent.NPCType<GhostDragonHead>(),
            ModContent.NPCType<GhostDragonBody>(),
            ModContent.NPCType<GhostDragonBody2>(),
            ModContent.NPCType<GhostDragonBody3>(),
            ModContent.NPCType<GhostDragonLegs>(),
            ModContent.NPCType<GhostDragonTail>()
        };

            HellkiteDragonSegments = new List<int>()
        {
            ModContent.NPCType<HellkiteDragonHead>(),
            ModContent.NPCType<HellkiteDragonBody>(),
            ModContent.NPCType<HellkiteDragonBody2>(),
            ModContent.NPCType<HellkiteDragonBody3>(),
            ModContent.NPCType<HellkiteDragonLegs>(),
            ModContent.NPCType<HellkiteDragonTail>()
        };

            GreatSerpentSegments = new List<int>()
        {
            ModContent.NPCType<GreatSerpentHead>(),
            ModContent.NPCType<GreatSerpentBody>(),
            ModContent.NPCType<GreatSerpentBody2>(),
            ModContent.NPCType<GreatSerpentBody3>(),
            ModContent.NPCType<GreatSerpentTail>()
        };

            LichKingSerpentSegments = new List<int>()
        {
            ModContent.NPCType<LichKingSerpentHead>(),
            ModContent.NPCType<LichKingSerpentBody>(),
            ModContent.NPCType<LichKingSerpentTail>()
        };

            SeathSegments = new List<int>()
        {
            ModContent.NPCType<SeathTheScalelessHead>(),
            ModContent.NPCType<SeathTheScalelessBody>(),
            ModContent.NPCType<SeathTheScalelessBody2>(),
            ModContent.NPCType<SeathTheScalelessBody3>(),
            ModContent.NPCType<SeathTheScalelessLegs>(),
            ModContent.NPCType<SeathTheScalelessTail>()
        };
            #endregion
            
            //--------

            #region OOA enemies
            EnemiesOOA = new List<int>()
            {
                NPCID.DD2GoblinT1,
                NPCID.DD2GoblinT2,
                NPCID.DD2GoblinT3,
                NPCID.DD2GoblinBomberT1,
                NPCID.DD2GoblinBomberT2,
                NPCID.DD2GoblinBomberT3,
                NPCID.DD2JavelinstT1,
                NPCID.DD2JavelinstT2,
                NPCID.DD2JavelinstT3,
                NPCID.DD2WyvernT1,
                NPCID.DD2WyvernT2,
                NPCID.DD2WyvernT3,
                NPCID.DD2DarkMageT1,
                NPCID.DD2DarkMageT3,
                NPCID.DD2SkeletonT1,
                NPCID.DD2SkeletonT3,
                NPCID.DD2KoboldWalkerT2,
                NPCID.DD2KoboldWalkerT3,
                NPCID.DD2DrakinT2,
                NPCID.DD2DrakinT3,
                NPCID.DD2KoboldFlyerT2,
                NPCID.DD2KoboldFlyerT3,
                NPCID.DD2WitherBeastT2,
                NPCID.DD2WitherBeastT3,
                NPCID.DD2OgreT2,
                NPCID.DD2OgreT3,
                NPCID.DD2LightningBugT3,
                NPCID.DD2Betsy
            };
                #endregion

            //--------
            #region WhipTipBaseSize dictionary and WhipRange dictionary
            WhipTipBases = new Dictionary<int, Vector2>()
        {
            { ProjectileID.BlandWhip, new Vector2(10, 18) },
            { ProjectileID.ThornWhip, new Vector2(22, 26) },
            { ProjectileID.BoneWhip, new Vector2(14, 18) },
            { ProjectileID.FireWhip, new Vector2(18, 26) },
            { ProjectileID.CoolWhip, new Vector2(14, 24) },
            { ProjectileID.SwordWhip, new Vector2(10, 16) },
            { ProjectileID.MaceWhip, new Vector2(14, 14) },
            { ProjectileID.ScytheWhip, new Vector2(28, 20) },
            { ProjectileID.RainbowWhip, new Vector2(14, 30) }
        };
            WhipRanges = new Dictionary<int, float>()
        {
            { ProjectileID.BlandWhip, 0.7f },
            { ProjectileID.ThornWhip, 0.8f },
            { ProjectileID.BoneWhip, 0.9f },
            { ProjectileID.FireWhip, 1.25f },
            { ProjectileID.CoolWhip, 1.35f },
            { ProjectileID.SwordWhip, 1.55f },
            { ProjectileID.MaceWhip, 1.4f },
            { ProjectileID.ScytheWhip, 1.75f },
            { ProjectileID.RainbowWhip, 1.7f }
        };
            #endregion

            //-------
            #region Untargetable NPC list
            UntargetableNPCs = new List<int>()
            {
            ModContent.NPCType<Bonfirefly>(),
            ModContent.NPCType<AbyssPortal>(),
            ModContent.NPCType<AttraidiesApparition>(),
            ModContent.NPCType<AttraidiesArenaActor>(),
            ModContent.NPCType<StoryAshaActor>(),
            ModContent.NPCType<StoryArazActor>(),
            ModContent.NPCType<StoryWispActor>(),
            ModContent.NPCType<StoryPropActor>(),
            ModContent.NPCType<StoryElijahActor>(),
            ModContent.NPCType<StoryMiakodaActor>(),
            ModContent.NPCType<GwynBossVision>()
            };
            #endregion

            //-------
            #region Self-deactivating (transform/vanish) NPC list
            SelfDeactivatingNPCs = new List<int>()
            {
                ModContent.NPCType<MarilithIntro>(),
                ModContent.NPCType<PrimeIntro>(),
                ModContent.NPCType<GwynBossVision>(),
                ModContent.NPCType<AbyssPortal>(),
                ModContent.NPCType<AbyssFracture>(),
                ModContent.NPCType<LeonhardPhase1>(),
                ModContent.NPCType<NamelessKing>(),
                ModContent.NPCType<Faraam>(),
                ModContent.NPCType<AttraidiesFragment>(),
                ModContent.NPCType<OldAttraidiesFragment>(),
                ModContent.NPCType<AttraidiesApparition>(), // Spawns The Sorrow, then deactivates itself
                ModContent.NPCType<AttraidiesArenaActor>(), // Fades away at the end of the curse scene
                ModContent.NPCType<StoryAshaActor>(), // Story stand-ins are removed when their scene ends
                ModContent.NPCType<StoryArazActor>(),
                ModContent.NPCType<StoryWispActor>(),
                ModContent.NPCType<StoryPropActor>(),
                ModContent.NPCType<StoryElijahActor>(),
                ModContent.NPCType<StoryMiakodaActor>()
            };
            #endregion

            //-------
            #region Human NPC list
            HumanNPCs = new List<int>()
            {
                NPCID.PirateDeckhand,
                NPCID.PirateCorsair,
                NPCID.PirateDeadeye,
                NPCID.PirateCrossbower,
                NPCID.PirateCaptain,
                NPCID.CultistBoss,
                NPCID.CultistDevote,
                NPCID.Psycho,
                NPCID.CultistArcherBlue,
                ModContent.NPCType<HeroofLumelia>(),
                ModContent.NPCType<Warlock>(),
                ModContent.NPCType<TibianAmazon>(),
                ModContent.NPCType<TibianValkyrie>(),
                ModContent.NPCType<ManHunter>(),
                ModContent.NPCType<Necromancer>(),
                ModContent.NPCType<RedCloudHunter>(),
                ModContent.NPCType<Assassin>(),
                ModContent.NPCType<ElementalNecromancer>(),
                ModContent.NPCType<CrystalKnight>(),
                ModContent.NPCType<DarkBloodKnight>(),
                ModContent.NPCType<DarkKnight>(),
                ModContent.NPCType<Dunlending>()
            };
            #endregion

            #region Mage NPC list
            MageNPCs = new List<int>()
            {
                NPCID.DarkCaster,
                NPCID.GoblinSorcerer,
                NPCID.GoblinSummoner,
                NPCID.CultistBoss,
                NPCID.DiabolistRed,
                NPCID.DiabolistWhite,
                NPCID.RaggedCaster,
                NPCID.RaggedCasterOpenCoat,
                NPCID.Necromancer,
                NPCID.NecromancerArmored,
                ModContent.NPCType<UndeadCaster>(),
                ModContent.NPCType<DungeonMage>(),
                ModContent.NPCType<MountedSandsprogMage>(),
                ModContent.NPCType<SandsprogMage>(),
                ModContent.NPCType<Necromancer>(),
                ModContent.NPCType<BoneChaplain>(),
                ModContent.NPCType<Warlock>(),
                ModContent.NPCType<DemonSpirit>(),
                ModContent.NPCType<ShadowMage>(),
                ModContent.NPCType<AttraidiesIllusion>(),
                ModContent.NPCType<AttraidiesMimic>(),
                ModContent.NPCType<WyvernMage>(),
                ModContent.NPCType<DarkShogunMask>(),
                ModContent.NPCType<DarkDragonMask>(),
                ModContent.NPCType<Okiku>(),
                ModContent.NPCType<BrokenOkiku>(),
                ModContent.NPCType<Attraidies>(),
                ModContent.NPCType<NPCs.Bosses.Okiku.FirstForm.OldDarkShogunMask>(),
                ModContent.NPCType<NPCs.Bosses.Okiku.SecondForm.OldDarkDragonMask>(),
                ModContent.NPCType<NPCs.Bosses.Okiku.ThirdForm.OldOkiku>(),
                ModContent.NPCType<NPCs.Bosses.Okiku.ThirdForm.OldBrokenOkiku>(),
                ModContent.NPCType<OldAttraidies>(),
                ModContent.NPCType<NPCs.Invaders.Kahlrun>(),
            };
            #endregion

            #region Nature NPC list
            NatureNPCs = new List<int>()
            {
                NPCID.ManEater,
                NPCID.AngryTrapper,
                NPCID.Snatcher,
                NPCID.BigHornetStingy,
                NPCID.LittleHornetStingy,
                NPCID.BigHornetSpikey,
                NPCID.LittleHornetSpikey,
                NPCID.BigHornetLeafy,
                NPCID.LittleHornetLeafy,
                NPCID.BigHornetHoney,
                NPCID.LittleHornetHoney,
                NPCID.BigHornetFatty,
                NPCID.LittleHornetFatty,
                NPCID.GiantMossHornet,
                NPCID.BigMossHornet,
                NPCID.LittleMossHornet,
                NPCID.TinyMossHornet,
                NPCID.BigStinger,
                NPCID.LittleStinger,
                NPCID.Hornet,
                NPCID.GiantTortoise,
                NPCID.Arapaima,
                NPCID.MossHornet,
                NPCID.Derpling,
                NPCID.Moth,
                NPCID.QueenBee,
                NPCID.HornetFatty,
                NPCID.HornetHoney,
                NPCID.HornetLeafy,
                NPCID.HornetSpikey,
                NPCID.HornetStingy,
                NPCID.Plantera,
                NPCID.PlanterasTentacle,
                NPCID.GiantFungiBulb,
                NPCID.FungiBulb,
                NPCID.Dandelion,
                ModContent.NPCType<AbandonedStump>(),
                ModContent.NPCType<ResentfulSeedling>(),
                ModContent.NPCType<JungleSentree>()
            };
            #endregion

            #region Undead NPC list
            UndeadNPCs = new List<int>()
            {
                ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede.AncientCentipede>(),
                ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede.AncientCentipedeHurtbox>(),
                NPCID.Zombie,
                NPCID.Skeleton,
                NPCID.BaldZombie,
                NPCID.AngryBones,
                NPCID.ArmoredViking,
                NPCID.UndeadViking,
                NPCID.DarkCaster,
                NPCID.CursedSkull,
                NPCID.UndeadMiner,
                NPCID.Tim,
                NPCID.DoctorBones,
                NPCID.ArmoredSkeleton,
                NPCID.Mummy,
                NPCID.DarkMummy,
                NPCID.LightMummy,
                NPCID.Wraith,
                NPCID.SkeletonArcher,
                NPCID.PossessedArmor,
                NPCID.TheGroom,
                NPCID.SkeletronHand,
                NPCID.SkeletronHead,
                ModContent.NPCType<UndeadCaster>(),
                ModContent.NPCType<BoneChaplain>(),
                ModContent.NPCType<IceSkeleton>(),
                ModContent.NPCType<SkeletonWarrior>(),
                ModContent.NPCType<ParasyticWormHead>(),
                ModContent.NPCType<ParasyticWormBody>(),
                ModContent.NPCType<ParasyticWormTail>()
            };
            #endregion

            #region Ghost NPC list
            GhostNPCs = new List<int>()
            {
                NPCID.Wraith,
                NPCID.Reaper,
                NPCID.Ghost,
                NPCID.Poltergeist,
                NPCID.CultistDragonHead,
                NPCID.AncientCultistSquidhead,
                NPCID.DesertDjinn,
                NPCID.PirateGhost,
                ModContent.NPCType<GhostOfTheForgottenKnight>(), 
                ModContent.NPCType<GhostOfTheForgottenWarrior>(),
                ModContent.NPCType<DemonSpirit>(),
                ModContent.NPCType<CrazedDemonSpirit>(), 
                ModContent.NPCType<BarrowWight>(), 
                ModContent.NPCType<BarrowWightNemesis>(), 
                ModContent.NPCType<BarrowWightPhantom>(), 
                ModContent.NPCType<WyvernMageShadow>(), 
                ModContent.NPCType<GhostDragonHead>(), 
                ModContent.NPCType<GhostDragonBody>(), 
                ModContent.NPCType<GhostDragonBody2>(), 
                ModContent.NPCType<GhostDragonBody3>(), 
                ModContent.NPCType<GhostDragonLegs>(), 
                ModContent.NPCType<GhostDragonTail>(), 
                ModContent.NPCType<GhostOfTheDarkmoonKnight>(),
                ModContent.NPCType<Death>(),
                ModContent.NPCType<TrueDeath>()
            };
            #endregion

            #region Water NPC list
            WaterNPCs = new List<int>()
            {
                NPCID.Shark,
                NPCID.Goldfish,
                NPCID.CorruptGoldfish, 
                NPCID.BlueJellyfish,
                NPCID.GreenJellyfish,
                NPCID.PinkJellyfish,
                NPCID.Piranha,
                NPCID.Arapaima,
                NPCID.SeaSnail,
                NPCID.Squid,
                NPCID.FlyingFish,
                NPCID.GoldfishWalker,
                NPCID.BloodJelly,
                NPCID.BloodFeeder,
                NPCID.DukeFishron,
                NPCID.Sharkron,
                NPCID.Sharkron2,
                NPCID.CreatureFromTheDeep,
                NPCID.BloodNautilus,
                NPCID.BloodSquid,
                NPCID.GoblinShark,
                NPCID.BloodEelHead,
                NPCID.BloodEelBody,
                NPCID.BloodEelTail,
                //NPCID.Orca,
                ModContent.NPCType<NPCs.Enemies.SuperHardMode.ManOfWar>(),
                ModContent.NPCType<NPCs.Enemies.WaterSpirit>()
            };
            #endregion

            #region WormNPCs
            WormNPCs = new List<int>();
            {
                WormNPCs.AddRange(GiantWormSegments);
                WormNPCs.AddRange(DevourerSegments);
                WormNPCs.AddRange(TombCrawlerSegments);
                WormNPCs.AddRange(DiggerSegments);
                WormNPCs.AddRange(LeechSegments);
                WormNPCs.AddRange(SeekerSegments);
                WormNPCs.AddRange(DuneSplicerSegments);
                WormNPCs.AddRange(StardustWormSegments);
                WormNPCs.AddRange(CrawltipedeSegments);
                WormNPCs.AddRange(EaterOfWorldsSegments);
                WormNPCs.AddRange(DestroyerSegments);
                WormNPCs.AddRange(JungleWyvernSegments);
                WormNPCs.AddRange(JuvenileJungleWyvernSegments);
                WormNPCs.AddRange(ParasyticWormSegments);
                WormNPCs.AddRange(SerpentOfTheAbyssSegments);
                WormNPCs.AddRange(WyvernMageDiscipleSegments);
                WormNPCs.AddRange(SerrisSegments);
                WormNPCs.AddRange(GhostDragonSegments);
                WormNPCs.AddRange(HellkiteDragonSegments);
                WormNPCs.AddRange(GreatSerpentSegments);
                WormNPCs.AddRange(LichKingSerpentSegments);
                WormNPCs.Add(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede.AncientCentipede>());
                WormNPCs.Add(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Fiends.AncientCentipede.AncientCentipedeHurtbox>());
                WormNPCs.AddRange(SeathSegments);
            }
            #endregion

            #region Vanilla Melee BlackList
            VanillaMeleeBlackList = new List<int>()
            {
                ItemID.SolarEruption, ItemID.DayBreak,
                ItemID.PossessedHatchet, ItemID.Bananarang,
                ItemID.Flairon, ItemID.NorthPole,
                ItemID.ScourgeoftheCorruptor, ItemID.VampireKnives, ItemID.Zenith
                //ItemID.ChainKnife, ItemID.ChainGuillotines, ItemID.GolemFist, ItemID.KOCannon, ItemID.PiercingStarlight
            };
            #endregion

            #region ManaIncreasingItems dictionary
            ManaIncreasingItems = new Dictionary<int, int>()
            {
                {ItemID.HallowedHeadgear, 100},
                {ItemID.TitaniumHeadgear, 100},
                {ItemID.DiamondRobe, 80},
                {ItemID.OrichalcumHeadgear, 80},
                {ItemID.AdamantiteHeadgear, 80},
                {ItemID.ChlorophyteHeadgear, 80},
                {ItemID.MagicHat, 60},
                {ItemID.GypsyRobe, 60},
                {ItemID.EmeraldRobe, 60},
                {ItemID.RubyRobe, 60},
                {ItemID.AmberRobe, 60},
                {ItemID.PalladiumHeadgear, 60},
                {ItemID.MythrilHood, 60},
                {ItemID.SpectreMask, 60},
                {ItemID.NebulaHelmet, 60},
                {ItemID.TopazRobe, 40},
                {ItemID.SapphireRobe, 40},
                {ItemID.JungleHat, 40},
                {ItemID.AncientCobaltHelmet, 40},
                {ItemID.CobaltHat, 40},
                {ItemID.AncientBattleArmorShirt, 40},
                {ItemID.AncientBattleArmorPants, 40},
                {ItemID.AmethystRobe, 20},
                {ItemID.JungleShirt, 20},
                {ItemID.AncientCobaltBreastplate, 20},
                {ItemID.JunglePants, 20},
                {ItemID.AncientCobaltLeggings, 20},
                {ItemID.BandofStarpower, 40},
                {ItemID.ManaRegenerationBand, 40},
                {ItemID.MagicCuffs, 40},
                {ItemID.CelestialCuffs, 40},
                {ModContent.ItemType<BandOfCosmicPower>(), BandOfCosmicPower.MaxManaIncrease},
                {ModContent.ItemType<BandOfGreatCosmicPower>(), BandOfGreatCosmicPower.MaxManaIncrease},
                {ModContent.ItemType<BandOfPhenomenalCosmicPower>(), BandOfPhenomenalCosmicPower.MaxManaIncrease},
                {ModContent.ItemType<CelestialCloakItem>(), CelestialCloakItem.MaxMana},
                {ModContent.ItemType<NecromancersShirt>(), NecromancersShirt.MaxMana},
                {ModContent.ItemType<BlueHerosHat>(), BlueHerosHat.MaxMana},
                {ModContent.ItemType<DragoonHelmet>(), DragoonHelmet.MaxMana},
                {ModContent.ItemType<SupremeDragoonHelmet>(), SupremeDragoonHelmet.MaxMana},
                {ModContent.ItemType<AnkorWatHelmet>(), AnkorWatHelmet.MaxMana},
                {ModContent.ItemType<DragonScaleHelmet>(), DragonScaleHelmet.MaxMana},
                {ModContent.ItemType<Content.Items.Armor.Enemy.QuaraHydromancerSet.QuaraHydromancerHeadpiece>(), Content.Items.Armor.Enemy.QuaraHydromancerSet.QuaraHydromancerHeadpiece.MaxMana},
                {ModContent.ItemType<GenjiGreaves>(), GenjiGreaves.MaxMana},
                {ModContent.ItemType<MimeticHat>(), MimeticHat.MaxMana},
                {ModContent.ItemType<ArtoriasOfTheAbyssHelm>(), ArtoriasOfTheAbyssHelm.MaxMana},
                {ModContent.ItemType<RedHerosHat>(), RedHerosHat.MaxMana},
                {ModContent.ItemType<LudensTempestItem>(), LudensTempestItem.Mana},
                {ModContent.ItemType<RedClothTunic>(), RedClothTunic.MaxMana},
                {ModContent.ItemType<RedClothPants>(), RedClothTunic.MaxMana},
                {ModContent.ItemType<RedClothHat>(), RedClothTunic.MaxMana},
                {ModContent.ItemType<FirelinkHelm>(), FirelinkHelm.MaxMana}
            };
            #endregion
        }

        public override void Unload()
        {
            ExpandedWorldTransform.Unload();
            EncounterPresentationRegistry.Unload();

            // ContentSamples.Initialize() runs after Unload() and calls NPC.SetDefaults() for
            // every registered NPC type, including modded ones. By that point all mod textures are
            // disposed, so TextureAssets.Npc[modType] is null → NullReferenceException in Utils.Width.
            // Fix: redirect the entire modded NPC range to a valid vanilla asset before disposal.
            var npcFallback = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.BlueSlime}");
            for (int i = NPCID.Count; i < NPCLoader.NPCCount; i++)
                TextureAssets.Npc[i] = npcFallback;

            TextureAssets.Npc[NPCID.EyeofCthulhu] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.EyeofCthulhu}");
            //TextureAssets.Npc[NPCID.ServantofCthulhu] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.ServantofCthulhu}"); // servant swap reverted (see Load)
            //TextureAssets.Npc[NPCID.SkeletronHead] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.SkeletronHead}");
            //TextureAssets.Npc[NPCID.DungeonGuardian] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.DungeonGuardian}");
            TextureAssets.Npc[NPCID.Deerclops] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_{NPCID.Deerclops}");
            TextureAssets.NpcHeadBoss[39] = ModContent.Request<Texture2D>($"Terraria/Images/NPC_Head_Boss_39");
            TextureAssets.Gore[GoreID.DeerclopsHead] = ModContent.Request<Texture2D>($"Terraria/Images/Gore_{GoreID.DeerclopsHead}");
            TextureAssets.Gore[GoreID.DeerclopsAntler] = ModContent.Request<Texture2D>($"Terraria/Images/Gore_{GoreID.DeerclopsAntler}");
            TextureAssets.Gore[GoreID.DeerclopsBody] = ModContent.Request<Texture2D>($"Terraria/Images/Gore_{GoreID.DeerclopsBody}");
            TextureAssets.Gore[GoreID.DeerclopsArm] = ModContent.Request<Texture2D>($"Terraria/Images/Gore_{GoreID.DeerclopsArm}");
            TextureAssets.Gore[GoreID.DeerclopsLeg] = ModContent.Request<Texture2D>($"Terraria/Images/Gore_{GoreID.DeerclopsLeg}");
            tsorcItemDropRuleConditions.SuperHardmodeRule = null;
            tsorcItemDropRuleConditions.FirstBagRule = null;
            tsorcItemDropRuleConditions.CursedRule = null;
            tsorcItemDropRuleConditions.FirstBagCursedRule = null;
            tsorcItemDropRuleConditions.AdventureModeRule = null;
            tsorcItemDropRuleConditions.NonAdventureModeRule = null;
            tsorcItemDropRuleConditions.NonExpertFirstKillRule = null;
            tsorcItemDropRuleConditions.DownedSkeletronRule = null;
            tsorcItemDropRuleConditions.DownedSkeletronOrNitoRule = null;
            toggleDragoonBoots = null;
            reflectionShiftKey = null;
            specialAbility = null;
            WitchScream = null;
            KrakensCast = null;
            WolfRing = null;
            WingsOfSeath = null;
            Shunpo = null;
            PrintPosition = null;
            KillAllowed = null;
            PlaceAllowed = null;
            Unbreakable = null;
            IgnoredTiles = null;
            CrossModTiles = null;
            BannedItems = null;
            RestrictedHooks = null;
            DisabledRecipes = null;
            BossExtrasDescription = null;
            AssignedBossExtras = null;
            BossBagIDtoNPCID = null;
            tsorcRevampWorld.NewSlain = null;
            RemovedBossBagLoot = null;
            ModifiedRecipes = null;
            //the following sun and moon texture changes are failsafes. they should be set back to default in PreSaveAndQuit 
            TextureAssets.Sun = ModContent.Request<Texture2D>("Terraria/Images/Sun", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            TextureAssets.Sun2 = ModContent.Request<Texture2D>("Terraria/Images/Sun2");
            TextureAssets.Sun3 = ModContent.Request<Texture2D>("Terraria/Images/Sun3");
            NoiseTurbulent = null;
            NoiseSplotchy = null;
            NoiseWavy = null;

            for (int i = 0; i < TextureAssets.Moon.Length; i++)
            {
                TextureAssets.Moon[i] = ModContent.Request<Texture2D>("Terraria/Images/Moon_" + i);
            }
            DarkSoulCounterUIState.ConfigInstance = null;

            if (TransparentTextureHandler.TransparentTextures != null)
            {
                TransparentTextureHandler.TransparentTextures.Clear();
                TransparentTextureHandler.TransparentTextures = null;
            }

            /*
            for (int m = 1; m < Main.maxMusic; m++)
            {
                if (Main.music[m] != null)
                {
                    if (Main.music[m].IsPlaying)
                    {
                        Main.music[m].Stop(Microsoft.Xna.Framework.Audio.AudioStopOptions.Immediate);
                    }
                }
            }*/

            UnloadILs();
            CustomDungeonWalls = null;
            DodgerollKey = null;
            SecondSlotKey = null;
            ActiveShieldKey = null;
            //SwordflipKey = null;

            /* IIRC this was to change the Destroyer's texture, which was never fully implemented?
             * I think there's a new way to do it now though
            if (!Main.dedServ)
            {
                Main.NPCLoaded[NPCID.TheDestroyer] = false;
                Main.NPCLoaded[NPCID.TheDestroyerBody] = false;
                Main.NPCLoaded[NPCID.TheDestroyerTail] = false;
                Main.NPCLoaded[NPCID.Probe] = false;
                Main.goreLoaded[156] = false;
            }*/
        }

        [Obsolete]
        public override void AddRecipes()/* tModPorter Note: Removed. Use ModSystem.AddRecipes */
        {
            foreach (var recipe in Main.recipe)
            {
                int itemID = recipe.createItem.type;
                // disable recipes
                if (DisabledRecipes.Contains(itemID))
                {
                    recipe.AddCondition(tsorcRevampWorld.AdventureModeDisabled);
                }

                //No processing recipes that have already been modified once
                if (ModifiedRecipes.ContainsKey(itemID))
                {
                    if (!(recipe.HasCondition(tsorcRevampWorld.AdventureModeDisabled) || recipe.HasCondition(tsorcRevampWorld.AdventureModeEnabled)))
                    {
                        //Split the recipe into two copies
                        Recipe modifiedRecipe = recipe.Clone();

                        //Give the unmodified one the AdventureModeDisabled condition
                        recipe.AddCondition(tsorcRevampWorld.AdventureModeDisabled);

                        //Give the modified one the AdventureModeEnabled condition
                        modifiedRecipe.AddCondition(tsorcRevampWorld.AdventureModeEnabled);

                        //Add the ingredients to the modified one
                        foreach (var ingredient in ModifiedRecipes[itemID])
                        {
                            modifiedRecipe.AddIngredient(ingredient.ID, ingredient.Count);
                        }

                        //Register it
                        modifiedRecipe.Register();
                    }
                }
            }
            // add new recipes
            ModRecipeHelper.AddRecipes();

            if (ModLoader.TryGetMod("ThoriumMod", out Mod thorium))
            {
                Recipe.Create(thorium.Find<ModItem>("CrystalGeode").Type)
                    .AddIngredient(ItemID.SoulofLight, 1)
                    .AddIngredient(ItemID.CrystalShard, 2)
                    .AddTile(TileID.Anvils)
                    .Register();

                Recipe.Create(thorium.Find<ModItem>("BloodAltar").Type)
                    .AddIngredient(thorium.Find<ModItem>("aDarksteelAlloy").Type, 10)
                    .AddIngredient(thorium.Find<ModItem>("Blood").Type, 5)
                    .AddIngredient(ModContent.ItemType<DarkSoulItem>(), 1000)
                    .AddTile(TileID.Anvils)
                    .Register();

                Recipe.Create(thorium.Find<ModItem>("AncientPhylactery").Type)
                    .AddIngredient(ItemID.AdamantiteBar, 12)
                    .AddIngredient(ItemID.SoulofSight, 1)
                    .AddIngredient(ItemID.SoulofMight, 1)
                    .AddIngredient(ItemID.SoulofFright, 1)
                    .AddIngredient(ModContent.ItemType<DarkSoulItem>(), 8000)
                    .AddTile(TileID.Anvils)
                    .Register();
            }
        }

        public override void HandlePacket(BinaryReader reader, int whoAmI)
        {
            int message = reader.ReadByte();
            switch (message)
            {
                case tsorcPacketID.SyncSoulSlot:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        tsorcRevampPlayer modPlayer = Main.player[player].GetModPlayer<tsorcRevampPlayer>();
                        modPlayer.SoulSlot.Item = ItemIO.Receive(reader);
                        if (Main.netMode == NetmodeID.Server)
                        {
                            modPlayer.SendSingleItemPacket(tsorcPacketID.SyncSoulSlot, modPlayer.SoulSlot.Item, -1, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.SyncRightClickSlot:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        tsorcRevampPlayer modPlayer = Main.player[player].GetModPlayer<tsorcRevampPlayer>();
                        modPlayer.RightClickSlot.Item = ItemIO.Receive(reader);
                        if (Main.netMode == NetmodeID.Server)
                        {
                            modPlayer.SendSingleItemPacket(tsorcPacketID.SyncRightClickSlot, modPlayer.RightClickSlot.Item, -1, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.SyncEventDust:
                    {
                        if (Main.netMode != NetmodeID.Server)
                        {
                            tsorcScriptedEvents.NetworkEvents = new List<NetworkEvent>();

                            int count = reader.ReadInt32();
                            /*
                             * 
                            eventPacket.WriteVector2(thisEvent.centerpoint);
                            eventPacket.Write(thisEvent.radius);
                            eventPacket.Write(thisEvent.dustID);
                            eventPacket.Write(thisEvent.square);
                            eventPacket.Write(thisEvent.queued);
                             */
                            for (int i = 0; i < count; i++)
                            {
                                //Main.NewText("Recieved event:");
                                Vector2 center = reader.ReadVector2();
                                //Main.NewText("center: " + center);
                                float radius = reader.ReadSingle();
                                //Main.NewText("radius: " + radius);
                                int dustID = reader.ReadInt32();
                                //Main.NewText("DustID: " + dustID);
                                bool square = reader.ReadBoolean();
                                //Main.NewText("Square: " + square);
                                bool queued = reader.ReadBoolean();
                                //Main.NewText("Queued: " + queued);

                                if (queued)
                                {
                                    //Main.NewText("Recieved queued event");
                                }
                                if (center.Y < 2000)
                                {
                                    //Main.NewText("Recieved broken centerpoint " + center.Y);
                                }

                                tsorcScriptedEvents.NetworkEvents.Add(new NetworkEvent(center, radius, dustID, square, queued));
                            }
                        }
                        break;
                    }

                //Sync time change
                case tsorcPacketID.SyncTimeChange:
                    {
                        Main.dayTime = reader.ReadBoolean();
                        Main.time = reader.ReadInt32();

                        if (Main.dayTime)
                        {
                            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("Items.CosmicWatch.Day"), Color.Orange);
                        }
                        else
                        {
                            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("Items.CosmicWatch.Night"), new Color(175, 75, 255));
                        }

                        //Sync it to clients
                        NetMessage.SendData(MessageID.SetTime);

                        break;
                    }

                case tsorcPacketID.DispelShadow:
                    {
                        int npcID = reader.ReadInt32();
                        Main.npc[npcID].AddBuff(ModContent.BuffType<Buffs.DispelShadow>(), 36000);
                        break;
                    }

                case tsorcPacketID.DropSouls:
                    {
                        Vector2 position = reader.ReadVector2();
                        int count = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.Server)
                        {
                            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.DropSouls1") + count + LangUtils.GetTextValue("World.DropSouls2"));
                            //You can not drop items in a stack larger than 32766 in multiplayer, because the stack size gets converted to a short when syncing
                            while (count > 32000)
                            {
                                //UsefulFunctions.ServerText("Dropping " + 32000 + "souls");
                                Item.NewItem(new EntitySource_Misc("¯\\_(ツ)_/¯"), position + Main.rand.NextVector2Circular(10, 10), ModContent.ItemType<DarkSoulItem>(), 32000);
                                count -= 32000;
                            }

                            Item.NewItem(new EntitySource_Misc("¯\\_(ツ)_/¯"), position, ModContent.ItemType<DarkSoulItem>(), count);
                            //UsefulFunctions.NewItemInstanced(position, new Vector2(1, 1), ModContent.ItemType<Items.DarkSoul>(), count);
                        }
                        break;
                    }

                case tsorcPacketID.SyncPlayerDodgeroll:
                    {
                        tsorcRevampPlayer.ReadDodgerollPacket(reader, whoAmI);
                        break;
                    }
                case tsorcPacketID.SyncBonfire:
                    {
                        if (tsorcRevampWorld.LitBonfireList == null)
                        {
                            tsorcRevampWorld.LitBonfireList = new List<Vector2>();
                        }

                        Vector2 bonfireLocation = reader.ReadVector2();
                        if (!tsorcRevampWorld.LitBonfireList.Contains(bonfireLocation))
                        {
                            tsorcRevampWorld.LitBonfireList.Add(bonfireLocation);
                        }

                        if (Main.netMode == NetmodeID.Server)
                        {
                            NetMessage.SendData(MessageID.WorldData);
                        }
                        break;
                    }
                case tsorcPacketID.SpawnNPC:
                    {
                        int npcID = reader.ReadInt32();
                        Vector2 npcLocation = reader.ReadVector2();

                        int Spawned = NPC.NewNPC(null, (int)npcLocation.X, (int)npcLocation.Y, npcID, 0);
                        if (Main.netMode == NetmodeID.Server)
                        {
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, Spawned, 0f, 0f, 0f, 0);
                        }
                        break;
                    }
                case tsorcPacketID.SyncNPCExtras:
                    {
                        int npcIndex = reader.ReadInt32();
                        Main.npc[npcIndex].lifeMax = reader.ReadInt32();
                        Main.npc[npcIndex].defense = reader.ReadInt32();
                        Main.npc[npcIndex].damage = reader.ReadInt32();
                        Main.npc[npcIndex].value = reader.ReadInt32();
                        break;
                    }

                case tsorcPacketID.SyncMasterScroll:
                    {
                        Main.GameMode = reader.ReadInt32();
                        NetMessage.SendData(MessageID.WorldData);
                        break;
                    }

                case tsorcPacketID.SyncMinionRadius:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        var modPlayer = Main.player[player].GetModPlayer<RuneterraGauntletPlayer>();
                        modPlayer.MinionCircleRadius = reader.ReadSingle();
                        modPlayer.Turboboost = reader.ReadBoolean();
                        //modPlayer.CursorPosition = reader.ReadVector2();

                        //If the server recieved this from a client, then forward it to all the other clients
                        if (Main.netMode == NetmodeID.Server)
                        {
                            ModPacket minionPacket = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                            minionPacket.Write(tsorcPacketID.SyncMinionRadius);
                            minionPacket.Write(player);
                            minionPacket.Write(modPlayer.MinionCircleRadius);
                            minionPacket.Write(modPlayer.Turboboost);
                            //minionPacket.WriteVector2(modPlayer.CursorPosition);
                            minionPacket.Send();
                        }
                        break;
                    }
                case tsorcPacketID.SyncElectrocuteVars:
                {
                    byte player = reader.ReadByte(); //player.whoAmI
                    var modPlayer = Main.player[player].GetModPlayer<ElectrocutePlayer>();
                    byte npc = reader.ReadByte(); //npc.whoAmI
                    var globalNPC = Main.npc[npc].GetGlobalNPC<ElectrocuteNpc>();
                    globalNPC.ElectrocuteTimer1[player] = reader.ReadByte();
                    globalNPC.ElectrocuteTimer2[player] = reader.ReadByte();
                    globalNPC.ElectrocuteTimer3[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileType1[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileDamage1[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileCritChance1[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileType2[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileDamage2[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileCritChance2[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileType3[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileDamage3[player] = reader.ReadByte();
                    modPlayer.ElectrocuteProjectileCritChance3[player] = reader.ReadByte();
                    break;
                }
                case tsorcPacketID.SyncOwnerCursor:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        tsorcRevampPlayer modPlayer = Main.player[player].GetModPlayer<tsorcRevampPlayer>();
                        modPlayer.CursorPosition = reader.ReadVector2();

                        if (Main.netMode == NetmodeID.Server)
                        {
                            ModPacket cursorPacket = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                            cursorPacket.Write(tsorcPacketID.SyncOwnerCursor);
                            cursorPacket.Write(player);
                            cursorPacket.WriteVector2(modPlayer.CursorPosition);
                            cursorPacket.Send();
                        }
                        break;
                    }
                case tsorcPacketID.SyncWhipCharging:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        tsorcRevampPlayer modPlayer = Main.player[player].GetModPlayer<tsorcRevampPlayer>();
                        modPlayer.FinishedChargingWhip = reader.ReadBoolean();

                        if (Main.netMode == NetmodeID.Server)
                        {
                            ModPacket whipPacket = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                            whipPacket.Write(tsorcPacketID.SyncWhipCharging);
                            whipPacket.Write(player);
                            whipPacket.Write(modPlayer.FinishedChargingWhip);
                            whipPacket.Send();
                        }
                        break;
                    }
                case tsorcPacketID.SyncDwarvenContract:
                    {
                        int dwarvenContractsGiven = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.Server)
                        {
                            tsorcRevampWorld.DwarvenContractsGiven = dwarvenContractsGiven;
                            NetMessage.SendData(MessageID.WorldData);
                        }
                        break;
                    }
                case tsorcPacketID.SyncActiveShield:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        bool blocking = reader.ReadBoolean();
                        int shieldType = reader.ReadInt32();

                        tsorcRevampActiveShieldPlayer shieldPlayer = Main.player[player].GetModPlayer<tsorcRevampActiveShieldPlayer>();
                        shieldPlayer.isBlocking = blocking;
                        shieldPlayer.activeShieldType = shieldType;

                        if (Main.netMode == NetmodeID.Server)
                        {
                            ModPacket shieldPacket = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                            shieldPacket.Write(tsorcPacketID.SyncActiveShield);
                            shieldPacket.Write(player);
                            shieldPacket.Write(blocking);
                            shieldPacket.Write(shieldType);
                            shieldPacket.Send();
                        }
                        break;
                    }
                case tsorcPacketID.SyncWeaponStaminaUse:
                    {
                        byte playerIndex = reader.ReadByte();
                        bool allowed = reader.ReadBoolean();
                        if (playerIndex >= Main.maxPlayers
                            || (Main.netMode == NetmodeID.Server && playerIndex != whoAmI))
                        {
                            break;
                        }

                        Main.player[playerIndex].GetModPlayer<tsorcRevampStaminaPlayer>().SetSyncedWeaponUse(allowed);
                        if (Main.netMode == NetmodeID.Server)
                        {
                            ModPacket packet = GetPacket();
                            packet.Write(tsorcPacketID.SyncWeaponStaminaUse);
                            packet.Write(playerIndex);
                            packet.Write(allowed);
                            packet.Send(-1, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.OpenSoulRewardSkull:
                    {
                        short tileX = reader.ReadInt16();
                        short tileY = reader.ReadInt16();
                        if (Main.netMode == NetmodeID.Server)
                            Tiles.SoulRewardSkull.TryOpen(tileX, tileY, whoAmI);
                        break;
                    }
                case tsorcPacketID.OpenEmberVessel:
                    {
                        short tileX = reader.ReadInt16();
                        short tileY = reader.ReadInt16();
                        if (Main.netMode == NetmodeID.Server)
                        {
                            Content.Items.Materials.Ember.EmberVessel.TryOpen(tileX, tileY, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.ReportBlockedAttack:
                    {
                        int npcIndex = reader.ReadInt32();
                        int npcType = reader.ReadInt32();
                        int projectileIndex = reader.ReadInt32();
                        int projectileType = reader.ReadInt32();
                        int reportedDamage = reader.ReadInt32();
                        bool perfectParry = reader.ReadBoolean();

                        if (Main.netMode != NetmodeID.Server
                            || whoAmI < 0 || whoAmI >= Main.maxPlayers)
                        {
                            break;
                        }

                        Player blockingPlayer = Main.player[whoAmI];
                        tsorcRevampActiveShieldPlayer shieldPlayer =
                            blockingPlayer.GetModPlayer<tsorcRevampActiveShieldPlayer>();
                        if (!blockingPlayer.active || blockingPlayer.dead || !shieldPlayer.isBlocking
                            || shieldPlayer.activeShieldType < 0 || ActiveShieldRegistry == null
                            || !ActiveShieldRegistry.ContainsKey(shieldPlayer.activeShieldType)
                            || npcIndex < 0 || npcIndex >= Main.maxNPCs)
                        {
                            break;
                        }

                        NPC attacker = Main.npc[npcIndex];
                        if (!attacker.active || attacker.type != npcType || attacker.friendly || attacker.townNPC)
                        {
                            break;
                        }

                        int damageLimit;
                        Projectile attackingProjectile = null;
                        if (projectileIndex >= 0)
                        {
                            if (projectileIndex >= Main.maxProjectiles)
                            {
                                break;
                            }

                            attackingProjectile = Main.projectile[projectileIndex];
                            tsorcGlobalProjectile projectileData =
                                attackingProjectile.GetGlobalProjectile<tsorcGlobalProjectile>();
                            float projectileBlockRange = Math.Max(240f,
                                attackingProjectile.width + attackingProjectile.height + 160f);
                            if (!attackingProjectile.active || !attackingProjectile.hostile
                                || attackingProjectile.type != projectileType
                                || attackingProjectile.Distance(blockingPlayer.Center) > projectileBlockRange
                                || !projectileData.TryGetSourceNPC(out NPC projectileSource)
                                || projectileSource.whoAmI != npcIndex || projectileSource.type != npcType)
                            {
                                break;
                            }

                            damageLimit = Math.Max(1, attackingProjectile.damage * 4);
                        }
                        else
                        {
                            float contactBlockRange = Math.Max(240f, attacker.width + attacker.height + 160f);
                            if (projectileType != -1 || attacker.Distance(blockingPlayer.Center) > contactBlockRange)
                            {
                                break;
                            }

                            damageLimit = Math.Max(1, Math.Max(attacker.damage, attacker.defDamage) * 4);
                        }

                        int blockedDamage = Math.Clamp(reportedDamage, 0, damageLimit);
                        if (blockedDamage <= 0 || !shieldPlayer.TryAcceptBlockReport())
                        {
                            break;
                        }

                        attacker.GetGlobalNPC<NPCs.tsorcRevampGlobalNPC>()
                            .RegisterBlockedAttack(attacker, whoAmI, blockedDamage, perfectParry);
                        if (attackingProjectile != null)
                        {
                            bool mythrilReflection = perfectParry
                                && shieldPlayer.activeShieldType == ModContent.ItemType<MythrilBulwark>()
                                && tsorcRevampActiveShieldPlayer.CanMythrilReflect(attackingProjectile);
                            if (mythrilReflection)
                            {
                                // The blocking client already spawned its friendly MythrilReflectedShot. Remove the
                                // hostile original everywhere: silently here (no Kill(), so it can't explode on the
                                // shield), and via KillProjectile on the other clients.
                                attackingProjectile.active = false;
                                NetMessage.SendData(MessageID.KillProjectile, -1, -1, null,
                                    attackingProjectile.identity, attackingProjectile.owner);
                            }
                            else tsorcGlobalProjectile.TryBreakOnShieldImpact(attackingProjectile);
                        }
                        break;
                    }
                case tsorcPacketID.ReportNPCHit:
                    {
                        NPCs.tsorcRevampGlobalNPC.NPCHitReport report = NPCs.tsorcRevampGlobalNPC.NPCHitReport.Read(reader);

                        bool validTarget = Main.netMode == NetmodeID.Server
                            && report.NPCIndex >= 0 && report.NPCIndex < Main.maxNPCs
                            && Main.npc[report.NPCIndex].active && Main.npc[report.NPCIndex].type == report.NPCType;
                        if (!validTarget)
                        {
                            break;
                        }

                        // Bounded so a bad report can't one-shot a poise bar or fake a huge burst. The attacker is the sender.
                        report.PoiseDamage = MathHelper.Clamp(report.PoiseDamage, 0f, 1000f);
                        report.DamageDone = Math.Max(0, report.DamageDone);
                        // 10s ceiling: the guard hold comes from the sending client, and an unbounded value would pin
                        // a shield up permanently. The authored holds are 75-311 ticks.
                        report.OnHitBlockTicks = Math.Clamp(report.OnHitBlockTicks, 0, 600);
                        report.AttackerPlayer = whoAmI;

                        NPC hitNPC = Main.npc[report.NPCIndex];
                        bool needsImmediateSync = hitNPC.GetGlobalNPC<NPCs.tsorcRevampGlobalNPC>().ApplyHitReport(hitNPC, report);

                        // A new stagger or evasion is short-lived; their netUpdate alone waits on the netSpam throttle.
                        if (needsImmediateSync)
                        {
                            hitNPC.netUpdate = true;
                            hitNPC.netSpam = 0;
                        }
                        break;
                    }
                case tsorcPacketID.ReportLichVesselHit:
                    {
                        int npcIndex = reader.ReadInt16();
                        int encounter = reader.ReadInt32();
                        int vesselIdentity = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.Server && npcIndex >= 0 && npcIndex < Main.maxNPCs
                            && Main.npc[npcIndex].active
                            && Main.npc[npcIndex].ModNPC is Content.Projectiles.Enemy.Lich.LichIchorVessel vessel)
                        {
                            vessel.ResolveContact(whoAmI, encounter, vesselIdentity);
                        }
                        break;
                    }
                case tsorcPacketID.ReportParryPoise:
                    {
                        int npcIndex = reader.ReadInt16();
                        int npcType = reader.ReadInt32();
                        float poiseFraction = reader.ReadSingle();
                        Vector2 sourceCenter = reader.ReadVector2();

                        bool validTarget = Main.netMode == NetmodeID.Server
                            && npcIndex >= 0 && npcIndex < Main.maxNPCs
                            && Main.npc[npcIndex].active && Main.npc[npcIndex].type == npcType;
                        if (!validTarget)
                        {
                            break;
                        }

                        poiseFraction = MathHelper.Clamp(poiseFraction, 0f, 1f);
                        NPC parriedNPC = Main.npc[npcIndex];
                        NPCs.tsorcRevampGlobalNPC parriedGlobalNPC = parriedNPC.GetGlobalNPC<NPCs.tsorcRevampGlobalNPC>();
                        int staggerBefore = parriedGlobalNPC.StaggerTimer;
                        parriedGlobalNPC.ApplyParryPoise(parriedNPC, poiseFraction, sourceCenter);

                        bool newlyStaggered = staggerBefore <= 0 && parriedGlobalNPC.StaggerTimer > 0;
                        if (newlyStaggered)
                        {
                            parriedNPC.netUpdate = true;
                            parriedNPC.netSpam = 0;
                        }
                        break;
                    }
                case tsorcPacketID.ReportPuppetAttackHit:
                    {
                        int npcIndex = reader.ReadInt16();
                        int npcType = reader.ReadInt32();

                        bool validTarget = Main.netMode == NetmodeID.Server
                            && npcIndex >= 0 && npcIndex < Main.maxNPCs
                            && Main.npc[npcIndex].active && Main.npc[npcIndex].type == npcType;
                        if (validTarget && Main.npc[npcIndex].ModNPC is NPCs.Invaders.PuppetNPC puppet)
                        {
                            puppet.ReportAttackHit();
                        }
                        break;
                    }
                case tsorcPacketID.RequestPierceGrab:
                    {
                        int npcIndex = reader.ReadInt16();
                        int npcType = reader.ReadInt32();

                        bool validNpc = Main.netMode == NetmodeID.Server
                            && npcIndex >= 0 && npcIndex < Main.maxNPCs
                            && Main.npc[npcIndex].active && Main.npc[npcIndex].type == npcType;
                        if (validNpc && Main.npc[npcIndex].ModNPC is NPCs.Invaders.PuppetNPC pierceDasher)
                        {
                            pierceDasher.HandlePierceGrabRequest(whoAmI);
                        }
                        else if (validNpc && Main.npc[npcIndex].ModNPC is NPCs.Bosses.Demons.DemonBase demon
                            && reader.BaseStream.Length - reader.BaseStream.Position >= sizeof(int))
                        {
                            int sequence = reader.ReadInt32();
                            demon.HandleDemonGrabRequest(whoAmI, sequence);
                        }

                        break;
                    }
                case tsorcPacketID.ReportDrakeGrabBite:
                    {
                        int drakeIndex = reader.ReadInt16();
                        int biteSequence = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.Server && whoAmI >= 0 && whoAmI < Main.maxPlayers
                            && drakeIndex >= 0 && drakeIndex < Main.maxNPCs && Main.npc[drakeIndex].active
                            && Main.npc[drakeIndex].ModNPC is HellkiteDrake drake)
                        {
                            drake.TryGrabPlayer(Main.player[whoAmI], biteSequence);
                        }
                        break;
                    }
                case tsorcPacketID.ReportMadnessBuildup:
                    {
                        int buildup = reader.ReadByte();
                        int durationTicks = reader.ReadInt16();

                        if (Main.netMode == NetmodeID.Server
                            && whoAmI >= 0 && whoAmI < Main.maxPlayers
                            && Main.player[whoAmI].active && !Main.player[whoAmI].dead)
                        {
                            buildup = Math.Clamp(buildup, 1, Buffs.Debuffs.MadnessBuildup.MaximumBuildup);
                            durationTicks = Math.Clamp(durationTicks, 1, 60 * 60);
                            Main.player[whoAmI].GetModPlayer<MadnessPlayer>()
                                .ApplyBuildupAuthoritative(buildup, durationTicks);
                        }
                        break;
                    }
                case tsorcPacketID.SyncMadnessState:
                    {
                        int playerIndex = reader.ReadByte();
                        int buildup = reader.ReadByte();
                        bool playTriggerEffects = reader.ReadBoolean();

                        if (Main.netMode == NetmodeID.MultiplayerClient
                            && playerIndex >= 0 && playerIndex < Main.maxPlayers)
                        {
                            Main.player[playerIndex].GetModPlayer<MadnessPlayer>()
                                .ReceiveState(buildup, playTriggerEffects);
                        }
                        break;
                    }
                case tsorcPacketID.ReportFrostBuildup:
                    {
                        int buildup = reader.ReadByte();
                        if (Main.netMode == NetmodeID.Server && whoAmI >= 0 && whoAmI < Main.maxPlayers
                            && Main.player[whoAmI].active && !Main.player[whoAmI].dead)
                            Main.player[whoAmI].GetModPlayer<FrostPlayer>().ApplyBuildupAuthoritative(buildup);
                        break;
                    }
                case tsorcPacketID.SyncFrostState:
                    {
                        int playerIndex = reader.ReadByte();
                        int buildup = reader.ReadByte();
                        int decayTimer = reader.ReadByte();
                        int procSequence = reader.ReadInt32();
                        int triggerDamage = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.MultiplayerClient && playerIndex >= 0 && playerIndex < Main.maxPlayers)
                            Main.player[playerIndex].GetModPlayer<FrostPlayer>()
                                .ReceiveState(buildup, decayTimer, procSequence, triggerDamage);
                        break;
                    }
                case tsorcPacketID.ReportBlightBuildup:
                    {
                        int buildup = reader.ReadByte();
                        if (Main.netMode == NetmodeID.Server && whoAmI >= 0 && whoAmI < Main.maxPlayers
                            && Main.player[whoAmI].active && !Main.player[whoAmI].dead)
                            Main.player[whoAmI].GetModPlayer<BlightPlayer>().ApplyBuildupAuthoritative(buildup);
                        break;
                    }
                case tsorcPacketID.SyncBlightState:
                    {
                        int playerIndex = reader.ReadByte();
                        int buildup = reader.ReadByte();
                        int decayTimer = reader.ReadByte();
                        int procSequence = reader.ReadInt32();
                        int triggerDamage = reader.ReadInt32();
                        if (Main.netMode == NetmodeID.MultiplayerClient && playerIndex >= 0 && playerIndex < Main.maxPlayers)
                            Main.player[playerIndex].GetModPlayer<BlightPlayer>()
                                .ReceiveState(buildup, decayTimer, procSequence, triggerDamage);
                        break;
                    }
                case tsorcPacketID.ReportMiasmaBuildup:
                    {
                        int buildup = reader.ReadByte();
                        int procDurationTicks = reader.ReadUInt16();

                        if (Main.netMode == NetmodeID.Server && whoAmI >= 0 && whoAmI < Main.maxPlayers
                            && Main.player[whoAmI].active && !Main.player[whoAmI].dead)
                        {
                            Main.player[whoAmI].GetModPlayer<MiasmaPlayer>().ApplyBuildupAuthoritative(buildup, procDurationTicks);
                        }
                        break;
                    }
                case tsorcPacketID.SyncMiasmaState:
                    {
                        int playerIndex = reader.ReadByte();
                        int buildup = reader.ReadByte();
                        int decayTimer = reader.ReadByte();
                        int procSequence = reader.ReadInt32();
                        bool triggered = reader.ReadBoolean();
                        bool hitBurst = reader.ReadBoolean();
                        int drainTicks = reader.ReadUInt16();

                        if (Main.netMode == NetmodeID.MultiplayerClient && playerIndex >= 0 && playerIndex < Main.maxPlayers)
                        {
                            Main.player[playerIndex].GetModPlayer<MiasmaPlayer>()
                                .ReceiveState(buildup, decayTimer, procSequence, triggered, hitBurst, drainTicks);
                        }
                        break;
                    }
                case tsorcPacketID.SyncPoisonLevel:
                    {
                        // Owner → server carries [level] (sender is whoAmI); server → clients carries [player][level].
                        int playerIndex = whoAmI;

                        if (Main.netMode == NetmodeID.MultiplayerClient)
                        {
                            playerIndex = reader.ReadByte();
                        }

                        int level = reader.ReadByte();

                        if (playerIndex >= 0 && playerIndex < Main.maxPlayers)
                        {
                            Main.player[playerIndex].GetModPlayer<PoisonPlayer>().ReceiveLevel(level, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.SyncAcidVenomLevel:
                    {
                        // Same shape as SyncPoisonLevel: owner → server carries [level]; server → clients carries [player][level].
                        int playerIndex = whoAmI;

                        if (Main.netMode == NetmodeID.MultiplayerClient)
                        {
                            playerIndex = reader.ReadByte();
                        }

                        int level = reader.ReadByte();

                        if (playerIndex >= 0 && playerIndex < Main.maxPlayers)
                        {
                            Main.player[playerIndex].GetModPlayer<AcidVenomPlayer>().ReceiveLevel(level, whoAmI);
                        }
                        break;
                    }
                case tsorcPacketID.DarkrootVineRequest:
                    {
                        byte vineAction = reader.ReadByte();
                        int vineOwner = reader.ReadByte();
                        int vineIdentity = reader.ReadInt16();

                        bool validSender = whoAmI >= 0 && whoAmI < Main.maxPlayers && Main.player[whoAmI].active;
                        if (Main.netMode != NetmodeID.Server || !validSender)
                        {
                            break;
                        }

                        // The vine itself validates: latch only while its tip is live and near the sender, strikes only
                        // from the player it holds.
                        for (int i = 0; i < Main.maxProjectiles; i++)
                        {
                            Projectile candidate = Main.projectile[i];
                            bool sameVine = candidate.active && candidate.owner == vineOwner && candidate.identity == vineIdentity;

                            if (!sameVine || candidate.ModProjectile is not Content.Projectiles.Enemy.DarkrootSentrySpells.DarkrootVine vine)
                            {
                                continue;
                            }

                            if (vineAction == Content.Projectiles.Enemy.DarkrootSentrySpells.DarkrootVine.RequestLatch)
                            {
                                vine.TryLatch(Main.player[whoAmI]);
                            }
                            else
                            {
                                vine.RegisterStrike(whoAmI);
                            }

                            break;
                        }

                        break;
                    }
                case tsorcPacketID.RequestKillHitProjectile:
                    {
                        int projectileOwner = reader.ReadByte();
                        int projectileIdentity = reader.ReadInt16();
                        int projectileType = reader.ReadInt32();

                        bool validSender = whoAmI >= 0 && whoAmI < Main.maxPlayers && Main.player[whoAmI].active;
                        if (Main.netMode != NetmodeID.Server || !validSender)
                        {
                            break;
                        }

                        // Kill the server's copy; a server-side Kill broadcasts it, so every other client removes it too.
                        // Only hostile projectiles near the reporting player (800px allows for ping lag), so a client can't
                        // delete arbitrary projectiles.
                        Player sender = Main.player[whoAmI];
                        for (int i = 0; i < Main.maxProjectiles; i++)
                        {
                            Projectile candidate = Main.projectile[i];
                            bool sameProjectile = candidate.active && candidate.owner == projectileOwner && candidate.identity == projectileIdentity && candidate.type == projectileType;

                            if (!sameProjectile)
                            {
                                continue;
                            }

                            bool nearSender = candidate.Distance(sender.Center) < 800f;
                            if (candidate.hostile && nearSender)
                            {
                                candidate.Kill();
                            }

                            break;
                        }
                        break;
                    }
                case tsorcPacketID.TeleportAllPlayers:
                    {
                        Vector2 targetLocation = reader.ReadVector2();
                        for (int i = 0; i < Main.maxPlayers; i++)
                        {
                            if (Main.player[i].active && !Main.player[i].dead)
                            {
                                Main.player[i].Teleport(targetLocation);
                                Main.player[i].fallStart = (int)Main.player[i].Center.Y;
                                NetMessage.SendData(MessageID.TeleportEntity, -1, -1, null, 0, i, targetLocation.X, targetLocation.Y, 0);
                            }
                        }
                        break;
                    }
                case tsorcPacketID.DeleteNPC:
                    {
                        Main.npc[reader.ReadInt32()].active = false;
                        break;
                    }

                case tsorcPacketID.SyncCurse:
                    {
                        byte player = reader.ReadByte(); //player.whoAmI
                        tsorcRevampPlayer modPlayer = Main.player[player].GetModPlayer<tsorcRevampPlayer>();
                        //modPlayer.cursePoints = reader.ReadInt32();
                        break;
                    }

                case tsorcPacketID.SpawnNPCLunarTowerVortex:
                    {
                        Vector2 npcLocation = reader.ReadVector2();
                        if (Main.netMode == NetmodeID.Server && !NPC.AnyNPCs(NPCID.LunarTowerVortex) && !NPC.downedTowerVortex) {
                            int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (int)npcLocation.X, (int)npcLocation.Y, NPCID.LunarTowerVortex, 1);
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                            NPC.TowerActiveVortex = true;
                            NPC.ShieldStrengthTowerVortex = NPC.ShieldStrengthTowerMax;
                            NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                        }
                        break;
                    }

                case tsorcPacketID.SpawnNPCLunarTowerNebula:
                    {
                        Vector2 npcLocation = reader.ReadVector2();
                        if (Main.netMode == NetmodeID.Server && !NPC.AnyNPCs(NPCID.LunarTowerNebula) && !NPC.downedTowerNebula) {
                            int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (int)npcLocation.X, (int)npcLocation.Y, NPCID.LunarTowerNebula, 1);
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                            NPC.TowerActiveNebula = true;
                            NPC.ShieldStrengthTowerNebula = NPC.ShieldStrengthTowerMax;
                            NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                        }
                        break;
                    }

                case tsorcPacketID.SpawnNPCLunarTowerStardust:
                    {
                        Vector2 npcLocation = reader.ReadVector2();
                        if (Main.netMode == NetmodeID.Server && !NPC.AnyNPCs(NPCID.LunarTowerStardust) && !NPC.downedTowerStardust) {
                            int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (int)npcLocation.X, (int)npcLocation.Y, NPCID.LunarTowerStardust, 1);
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                            NPC.TowerActiveStardust = true;
                            NPC.ShieldStrengthTowerStardust = NPC.ShieldStrengthTowerMax;
                            NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                        }
                        break;
                    }

                case tsorcPacketID.SpawnNPCLunarTowerSolar:
                    {
                        Vector2 npcLocation = reader.ReadVector2();
                        if (Main.netMode == NetmodeID.Server && !NPC.AnyNPCs(NPCID.LunarTowerSolar) && !NPC.downedTowerSolar) {
                            int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (int)npcLocation.X, (int)npcLocation.Y, NPCID.LunarTowerSolar, 1);
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                            NPC.TowerActiveSolar = true;
                            NPC.ShieldStrengthTowerSolar = NPC.ShieldStrengthTowerMax;
                            NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                        }
                        break;
                    }
                case tsorcPacketID.CustomMultiplayerCombatText:
                {
                    byte player = reader.ReadByte();
                    var modPlayer = Main.player[player].GetModPlayer<OverCritPlayer>();
                    Rectangle targetHitbox;
                    targetHitbox.X = reader.ReadInt32();
                    targetHitbox.Y = reader.ReadInt32();
                    targetHitbox.Width = reader.ReadInt32();
                    targetHitbox.Height = reader.ReadInt32();
                    int critColorTier = reader.ReadInt32();
                    int damageDealt = reader.ReadInt32();
                    bool isWhipTipCrit = reader.ReadBoolean();
                    bool isCrit = reader.ReadBoolean();
                    if (player != Main.myPlayer && Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        modPlayer.CustomCombatText(targetHitbox, damageDealt, critColorTier, isCrit, isWhipTipCrit, false); //still need to alter color to be weaker since it's from another players hit
                    }
                    
                    //If the server recieved this from a client, then forward it to all the other clients
                    if (Main.netMode == NetmodeID.Server)
                    {
                        ModPacket textPacket = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                        textPacket.Write(tsorcPacketID.CustomMultiplayerCombatText);
                        textPacket.Write(player);
                        textPacket.Write(targetHitbox.X);
                        textPacket.Write(targetHitbox.Y);
                        textPacket.Write(targetHitbox.Width);
                        textPacket.Write(targetHitbox.Height);
                        textPacket.Write(critColorTier);
                        textPacket.Write(damageDealt);
                        textPacket.Write(isWhipTipCrit);
                        textPacket.Write(isCrit);
            
                        textPacket.Send();
                    }
                    break;
                }

                case tsorcPacketID.RequestChestTemplate:
                {
                    Systems.PerPlayerChestLootSystem.ReceiveTemplateRequest(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.ChestTemplate:
                {
                    Systems.PerPlayerChestLootSystem.ReceiveTemplate(reader);
                    break;
                }

                case tsorcPacketID.SyncPlayerPlacedChest:
                {
                    short chestX = reader.ReadInt16();
                    short chestY = reader.ReadInt16();
                    Systems.PerPlayerChestLootSystem.PlayerPlacedChests.Add(new Point16(chestX, chestY));
                    break;
                }

                case tsorcPacketID.RequestFriendlyPuppetSpawn:
                {
                    NPCs.FriendlyPuppets.SoulMimic.ReceiveSpawnRequest(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.SyncFriendlyPuppetOwnerState:
                {
                    NPCs.FriendlyPuppets.MirrorPuppetNPC.ReceiveOwnerState(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.SyncMirrorSummonerClass:
                {
                    NPCs.FriendlyPuppets.MirrorSummonerPlayer.ReceiveClass(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.RequestEnemyWhipLatch:
                {
                    Content.Projectiles.Enemy.Weapons.EnemyWhipProjectileBase.ReceiveLatchRequest(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.CutsceneSync:
                {
                    Systems.CutsceneSystem.ReceivePacket(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.ArtoriasSewerDrainSync:
                {
                    Systems.ArtoriasSewerDrain.ReceivePacket(reader);
                    break;
                }

                case tsorcPacketID.UseEmberOfTheFirstDawn:
                {
                    if (Main.netMode == NetmodeID.Server)
                    {
                        Content.Items.BossItems.EmberOfTheFirstDawn.ResolveUse(Main.player[whoAmI]);
                    }
                    break;
                }

                case tsorcPacketID.SyncOrnsteinStatic:
                {
                    Content.Items.Armor.Enemy.OrnsteinSpellbladePlayer.ReceiveStaticPacket(reader, whoAmI);
                    break;
                }

                case tsorcPacketID.EventMaterializationBurst:
                {
                    Vector2 center = reader.ReadVector2();
                    int width = reader.ReadInt32();
                    int height = reader.ReadInt32();
                    int burstDustID = reader.ReadInt32();
                    Color tintColor = reader.ReadRGB();
                    int groupCount = reader.ReadInt32();

                    if (!Main.dedServ)
                    {
                        ScriptedEvent.SpawnMaterializationDust(center, width, height, burstDustID, tintColor, groupCount);
                    }

                    break;
                }

                default:
                    {
                        Logger.InfoFormat("[tsorcRevamp] Sync failed. Unknown message ID: {0}", message);
                        break;
                    }
            }
        }

        public override object Call(params object[] args)
        {
            if (args.Length > 0 && args[0] is string message)
            {
                switch (message)
                {
                    case "IsRemixWorld":
                        return tsorcRevampWorld.RemixMap;
                    case "HasActiveMusicOverride":
                    {
                        // Optional second arg: the priority of tsorcMusic's own boss/event pick this tick.
                        // We only take over when our rule ranks at least that high. Older tsorcMusic builds send
                        // nothing, which counts as None, so any active rule still wins for them.
                        SceneEffectPriority competingPriority = SceneEffectPriority.None;

                        if (args.Length > 1 && args[1] is SceneEffectPriority passedPriority)
                        {
                            competingPriority = passedPriority;
                        }
                        else if (args.Length > 1 && args[1] is int passedPriorityValue)
                        {
                            competingPriority = (SceneEffectPriority)passedPriorityValue;
                        }

                        return TsorcMusicRegistry.HasActiveOverride(competingPriority);
                    }
                    case "GetMusicOverrideDebug":
                        return TsorcMusicRegistry.DebugDescription();
                }
            }

            return base.Call(args);
        }

        public override void PostAddRecipes()/* tModPorter Note: Removed. Use ModSystem.PostAddRecipes */
        {
            tsorcGlobalItem.populateSoulRecipes();
        }
        public static bool VanillaBossesRemadeEnabled = false;
        public static StartingClass PendingStartingClass = StartingClass.None;
        /// <summary>
        /// Force every PuppetNPC into vanilla's difficulty-scaling pipeline. Puppets deal all their
        /// damage through weapon hitboxes and so set NPC.damage = 0 — which trips the early-out at
        /// the top of NPC.ScaleStats ("lifeMax &lt;= 5 || damage == 0 || friendly || townNPC"), and
        /// that return happens BEFORE the ApplyDifficultyAndPlayerScaling call further down. Result:
        /// no puppet was ever scaled, by this mod's GlobalNPC hook or its own override. Setting
        /// NeedsExpertScaling flips the guard's first clause false so the whole pipeline runs.
        ///
        /// Done centrally rather than per-NPC because PuppetNPC has no SetStaticDefaults of its own
        /// and eleven subclasses override theirs independently — a base implementation would be
        /// silently skipped by any that forgot to call base.
        /// </summary>
        private void EnablePuppetDifficultyScaling()
        {
            for (int npcType = NPCID.Count; npcType < NPCLoader.NPCCount; npcType++)
            {
                if (NPCLoader.GetNPC(npcType) is NPCs.Invaders.PuppetNPC puppet && puppet.UsesPuppetDifficultyScaling)
                {
                    NPCID.Sets.NeedsExpertScaling[npcType] = true;
                }
            }
        }

        public override void PostSetupContent()
        {
            ApplyFirstRunControlDefaults();
            EncounterPresentationRegistry.Initialize();
            EnablePuppetDifficultyScaling();

            #region Summoners Association Compatibility

            if (ModLoader.TryGetMod("SummonersAssociation", out Mod summonersAssociation))
            {
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<PhoenixEgg>(),
                    ModContent.BuffType<PhoenixBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<PhoenixProjectile>(),
                        ["Slot"] = 2f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<SunsetQuasar>(),
                    ModContent.BuffType<SunsetQuasarBuff>(),
                    ModContent.ProjectileType<SunsetQuasarMinion>()
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<ScorchingPoint>(),
                    ModContent.BuffType<CenterOfTheHeat>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<ScorchingPointFireball>(),
                        ["Slot"] = 0.5f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<InterstellarVesselGauntlet>(),
                    ModContent.BuffType<InterstellarCommander>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<InterstellarVesselShip>(),
                        ["Slot"] = 0.5f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<CenterOfTheUniverse>(),
                    ModContent.BuffType<CenterOfTheUniverseBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<CenterOfTheUniverseStar>(),
                        ["Slot"] = 0.5f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<TetsujinRemote>(),
                    ModContent.BuffType<TetsujinBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<TetsujinProjectile>(),
                        ["Slot"] = 2f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<NullSpriteStaffItem>(),
                    ModContent.BuffType<NullSpriteBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<NullSpriteProj>(),
                        ["Slot"] = 0.75f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<BeetleIdolItem>(),
                    ModContent.BuffType<SamuraiBeetleBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<SamuraiBeetleProjectile>(),
                        ["Slot"] = 6f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<PeculiarSphere>(),
                    ModContent.BuffType<NondescriptOwlBuff>(),
                    ModContent.ProjectileType<NondescriptOwlProjectile>()
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<SpiritBell>(),
                    ModContent.BuffType<SpiritAshKnightBuff>(),
                    ModContent.ProjectileType<SpiritAshKnightMinion>()
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<ArcherSpiritBell>(),
                    ModContent.BuffType<ArcherSpiritBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<ArcherSpirit>(),
                        ["Slot"] = 2f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<EtherianWyvernStaff>(),
                    ModContent.BuffType<EtherianWyvernBuff>(),
                    ModContent.ProjectileType<EtherianWyvernProjectile>()
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<PhotonicDownpour>(),
                    ModContent.BuffType<PhotonicDownpourBuff>(),
                    new List<int>
                    {
                        ModContent.ProjectileType<PhotonicDownpourLaserDrone>(),
                        ModContent.ProjectileType<PhotonicDownpourDefenseDrone>(),
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<ShatteredReflection>(),
                    ModContent.BuffType<ShatteredReflectionBuff>(),
                    new Dictionary<string, object>()
                    {
                        ["ProjID"] = ModContent.ProjectileType<ShatteredReflectionProjectile>(),
                        ["Slot"] = 2f,
                    }
                    );
                summonersAssociation.Call(
                    "AddMinionInfo",
                    ModContent.ItemType<TripleThreat>(),
                    ModContent.BuffType<TripleThreatBuff>(),
                    new List<int>
                    {
                        ModContent.ProjectileType<FriendlyRetinazer>(),
                        ModContent.ProjectileType<FriendlySpazmatism>(),
                        ModContent.ProjectileType<FriendlyCataluminance>(),
                    }
                    );
            }

            #endregion

            #region Boss Checklist Compatibility
            Mod bossChecklist;
            if (ModLoader.TryGetMod("BossChecklist", out bossChecklist))
            {  //See https://github.com/JavidPack/BossChecklist/wiki/Support-using-Mod-Call for instructions


                // AddBoss, bossname, order or value in terms of vanilla bosses, inline method for retrieving downed value.
                /*
                public const float SlimeKing = 1f;
                public const float TorchGod = 1.5f;
                public const float EyeOfCthulhu = 2f;
                public const float BloodMoon = 2.5f
                public const float EaterOfWorlds = 3f;
                public const float GoblinArmy = 3.33f
                public const float OldOnesArmy = 3.66f
                public const float DarkMage = 3.67f
                public const float QueenBee = 4f;
                public const float Skeletron = 5f;
                public const float Deerclops = 6f;
                public const float WallOfFlesh = 7f;
                public const float FrostLegion = 7.33f
                public const float PirateInvasion = 7.66f
                public const float FlyingDutchman = 7.67f
                public const float QueenSlime = 8f
                public const float TheTwins = 9f
                public const float TheDestroyer = 10f;
                public const float SkeletronPrime = 11f;
                public const float Ogre = 11.01f
                public const float Eclipse = 11.5f
                public const float Plantera = 12f;
                public const float Golem = 13f;
                public const float PumpkinMoon = 13.25f
                public const float MourningWood = 13.26f
                public const float Pumpking = 13.27f
                public const float FrostMoon = 13.5f
                public const float Everscream = 13.51f
                public const float Santa-NK1 = 13.52f
                public const float IceQueen = 13.53f
                public const float MartianMadness = 13.75f
                public const float MartianSaucer = 13.76f
                public const float DukeFishron = 14f;
                public const float EmpressOfLight = 15f;
                public const float Betsy = 16f;
                public const float LunaticCultist = 17f;
                public const float LunarEvent = 17.01f;
                public const float Moonlord = 18f;*/
                var SlograAndGaibonPortrait = (SpriteBatch sb, Rectangle rect, Color color) =>
                {
                    Texture2D texture = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/SlograAndGaibon_Portrait").Value;
                    Vector2 centered = new Vector2(rect.X + (rect.Width / 2) - (texture.Width / 2), rect.Y + (rect.Height / 2) - (texture.Height / 2));
                    sb.Draw(texture, centered, color);
                };
                var JungleWyvernPortrait = (SpriteBatch sb, Rectangle rect, Color color) =>
                {
                    Texture2D texture = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/JungleWyvern_Portrait").Value;
                    Vector2 centered = new Vector2(rect.X + (rect.Width / 2) - (texture.Width / 2), rect.Y + (rect.Height / 2) - (texture.Height / 2));
                    sb.Draw(texture, centered, color);
                };
                var WyvernMagePortrait = (SpriteBatch sb, Rectangle rect, Color color) =>
                {
                    Texture2D texture = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/WyvernMage_Portrait").Value;
                    Vector2 centered = new Vector2(rect.X + (rect.Width / 2) - (texture.Width / 2), rect.Y + (rect.Height / 2) - (texture.Height / 2));
                    sb.Draw(texture, centered, color);
                };
                var SerrisPortrait = (SpriteBatch sb, Rectangle rect, Color color) =>
                {
                    Texture2D texture = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/Serris_Portrait").Value;
                    Vector2 centered = new Vector2(rect.X + (rect.Width / 2) - (texture.Width / 2), rect.Y + (rect.Height / 2) - (texture.Height / 2));
                    sb.Draw(texture, centered, color);
                };
                var SeathPortrait = (SpriteBatch sb, Rectangle rect, Color color) =>
                {
                    Texture2D texture = ModContent.Request<Texture2D>("tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/Seath_Portrait").Value;
                    Vector2 centered = new Vector2(rect.X + (rect.Width / 2) - (texture.Width / 2), rect.Y + (rect.Height / 2) - (texture.Height / 2));
                    sb.Draw(texture, centered, color);
                };


                // PRE-HM
                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(LeonhardPhase1),
                    2.01f, // Tier (look above, for determining where it will display)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<LeonhardPhase1>())),
                    ModContent.NPCType<LeonhardPhase1>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<LeonhardPhase1>(), Language.GetText("Mods.tsorcRevamp.NPCs.LeonhardPhase1.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.LeonhardDesc"),
                        ["collectibles"] = ModContent.ItemType<ShatteredMoonlight>(),
                        ["overrideHeadTextures"] = "tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/LeonhardPhase1_Head_Boss"
                    }
                    );

                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(NPCs.Invaders.RedKnight),
                    2.02f,
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Invaders.RedKnight>())),
                    ModContent.NPCType<NPCs.Invaders.RedKnight>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Invaders.RedKnight>(), Language.GetText("Mods.tsorcRevamp.NPCs.RedKnight.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.Items.BossRematchTome.2")
                    }
                    );

                bossChecklist.Call(
                    "LogBoss",
                    this,
                    nameof(NPCs.Bosses.VesselOfSouls.VesselOfSouls),
                    2.1f,
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>())),
                    ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Bosses.VesselOfSouls.VesselOfSouls>(), Language.GetText("Mods.tsorcRevamp.NPCs.VesselOfSouls.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.VesselOfSoulsDesc"),
                        ["spawnItems"] = ModContent.ItemType<VesselOfSoulsSpawner>()
                    }
                    );


                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(Pinwheel),
                    3.1f, // Tier (look above, for determining where it will display)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Pinwheel>())),
                    ModContent.NPCType<Pinwheel>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Pinwheel>(), Language.GetText("Mods.tsorcRevamp.NPCs.Pinwheel.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.PinwheelDesc"),
                    }
                    );


                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(OolacileDemon),
                    3.9f, // Tier (look above, for determining where it will display)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<OolacileDemon>())),
                    ModContent.NPCType<OolacileDemon>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<OolacileDemon>(), Language.GetText("Mods.tsorcRevamp.NPCs.OolacileDemon.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OolacileDemonDesc"),
                        ["overrideHeadTextures"] = UsefulFunctions.RefactorableFilepath(typeof(OolacileDemon)) + "_Head_Boss"
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Slogra),
                    4.1f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Slogra>())), // Downed variable (the one keeping track the boss has been defeated once)
                    new List<int>() { ModContent.NPCType<Slogra>(), ModContent.NPCType<Gaibon>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Slogra>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.SlograAndGaibonName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.SlograAndGaibonDesc"),
                        ["spawnItems"] = ModContent.ItemType<TomeOfSlograAndGaibon>(),
                        ["overrideHeadTextures"] = "tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/SlograAndGaibon_Head_Boss",
                        ["customPortrait"] = SlograAndGaibonPortrait
                    }
                    );


                // Gravelord Nito stands in Skeletron's progression slot (tier 4.9, just before
                // vanilla Skeletron's own tier 5 entry — BossChecklist sorts by tier, so this alone
                // places Nito immediately before Skeletron with no changes to vanilla's own tier).
                // Skeletron remains fully fightable and lists right after, as an optional boss.
                // TODO (art): no dedicated boss-head icon exists yet for Nito — flagged for a future
                // "overrideHeadTextures" asset; omitted here rather than guessed.
                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(NPCs.Bosses.GravelordNito.GravelordNito),
                    4.9f, // Tier (look above) — immediately before vanilla Skeletron (5f)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.GravelordNito.GravelordNito>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<NPCs.Bosses.GravelordNito.GravelordNito>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Bosses.GravelordNito.GravelordNito>(), Language.GetText("Mods.tsorcRevamp.NPCs.GravelordNito.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.GravelordNitoDesc"),
                        ["spawnItems"] = ModContent.ItemType<GravelordNitoSpawner>(),
                    }
                    );


                bossChecklist.Call(
                    "LogMiniBoss", // Field Boss
                    this,
                    nameof(GreatSerpentHead),
                    5.5f, // Tier (look above) -- optional pre-hardmode field boss between vanilla Skeletron (5f) and Deerclops (6f)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<GreatSerpentHead>())),
                    new List<int>() { ModContent.NPCType<GreatSerpentHead>(), ModContent.NPCType<GreatSerpentBody>(), ModContent.NPCType<GreatSerpentBody2>(), ModContent.NPCType<GreatSerpentBody3>(), ModContent.NPCType<GreatSerpentTail>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<GreatSerpentHead>(), Language.GetText("Mods.tsorcRevamp.NPCs.GreatSerpentHead.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OptionalMysteryDesc"),
                        ["spawnItems"] = ModContent.ItemType<GreatSerpentStone>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(JungleWyvernHead),
                    6.1f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<JungleWyvernHead>())), // Downed variable (the one keeping track the boss has been defeated once)
                    new List<int>() { ModContent.NPCType<JungleWyvernHead>(), ModContent.NPCType<JungleWyvernBody>(), ModContent.NPCType<JungleWyvernBody2>(), ModContent.NPCType<JungleWyvernBody3>(), ModContent.NPCType<JungleWyvernLegs>(), ModContent.NPCType<JungleWyvernTail>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<JungleWyvernHead>(), Language.GetText("Mods.tsorcRevamp.NPCs.JungleWyvernHead.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.JungleWyvernDesc"),
                        ["spawnItems"] = ModContent.ItemType<JungleFeather>(),
                        ["customPortrait"] = JungleWyvernPortrait
                    }
                    );


                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(DefiledDemon),
                    6.51f, // Tier (look above, for determining where it will display)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<DefiledDemon>())),
                    ModContent.NPCType<DefiledDemon>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<DefiledDemon>(), Language.GetText("Mods.tsorcRevamp.NPCs.DefiledDemon.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.AncientDemonDesc"),
                        ["overrideHeadTextures"] = UsefulFunctions.RefactorableFilepath(typeof(DefiledDemon)) + "_Head_Boss"
                    }
                    );


                // HM


                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(NPCs.Bosses.Gigas.IceGigas),
                    20.12f,
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.Gigas.IceGigas>())),
                    ModContent.NPCType<NPCs.Bosses.Gigas.IceGigas>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Bosses.Gigas.IceGigas>(), Language.GetText("Mods.tsorcRevamp.NPCs.IceGigas.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OptionalMysteryDesc"),
                        ["collectibles"] = ModContent.ItemType<HeartOfWinter>()
                    }
                    );

                bossChecklist.Call(
                    "LogMiniBoss",
                    this,
                    nameof(NPCs.Bosses.Gigas.Gigas),
                    20.13f,
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.Gigas.Gigas>())),
                    ModContent.NPCType<NPCs.Bosses.Gigas.Gigas>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Bosses.Gigas.Gigas>(), Language.GetText("Mods.tsorcRevamp.NPCs.Gigas.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OptionalMysteryDesc"),
                        ["collectibles"] = ModContent.ItemType<WrathOfGold>()
                    }
                    );

                bossChecklist.Call(
                    "LogBoss",
                    this,
                    nameof(NPCs.Bosses.Demons.AncientDemon),
                    20.14f,
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.Demons.AncientDemon>())),
                    ModContent.NPCType<NPCs.Bosses.Demons.AncientDemon>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Bosses.Demons.AncientDemon>(), Language.GetText("Mods.tsorcRevamp.NPCs.AncientDemon.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OptionalMysteryDesc")
                    }
                    );

                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(TheRage),
                    8.2f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<TheRage>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<TheRage>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<TheRage>(), Language.GetText("Mods.tsorcRevamp.NPCs.TheRage.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.TheRageDesc"),
                        ["spawnItems"] = ModContent.ItemType<FieryEgg>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(WyvernMage),
                    8.4f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<WyvernMage>())), // Downed variable (the one keeping track the boss has been defeated once)
                    new List<int>() { ModContent.NPCType<WyvernMage>(), ModContent.NPCType<WyvernMageDiscipleHead>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody2>(), ModContent.NPCType<WyvernMageDiscipleBody3>(), ModContent.NPCType<WyvernMageDiscipleLegs>(), ModContent.NPCType<WyvernMageDiscipleTail>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<WyvernMage>(), Language.GetText("Mods.tsorcRevamp.NPCs.WyvernMage.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.WyvernMageDesc"),
                        ["spawnItems"] = ModContent.ItemType<WingOfTheFallen>(),
                        ["overrideHeadTextures"] = "tsorcRevamp/NPCs/Bosses/Boss Checklist Replacement Sprites/WyvernMageAndDisciple_Head_Boss",
                        ["customPortrait"] = WyvernMagePortrait
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(TheSorrow),
                    8.6f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<TheSorrow>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<TheSorrow>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<TheSorrow>(), Language.GetText("Mods.tsorcRevamp.NPCs.TheSorrow.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.TheSorrowDesc"),
                        ["spawnItems"] = ModContent.ItemType<WateryEgg>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(TheHunter),
                    8.8f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<TheHunter>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<TheHunter>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<TheHunter>(), Language.GetText("Mods.tsorcRevamp.NPCs.TheHunter.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.TheHunterDesc"),
                        ["spawnItems"] = ModContent.ItemType<GrassyEgg>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(SerrisX),
                    14.5f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<SerrisX>())), // Downed variable (the one keeping track the boss has been defeated once)
                    new List<int>() { ModContent.NPCType<SerrisX>(), ModContent.NPCType<SerrisHead>(), ModContent.NPCType<SerrisBody>(), ModContent.NPCType<SerrisTail>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<SerrisX>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.SerrisName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.SerrisDesc"),
                        ["spawnItems"] = ModContent.ItemType<SerrisBait>(),
                        ["customPortrait"] = SerrisPortrait
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Death),
                    16.5f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Death>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Death>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Death>(), Language.GetText("Mods.tsorcRevamp.NPCs.Death.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.DeathDesc"),
                        ["spawnItems"] = ModContent.ItemType<DeathBringer>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(BrokenOkiku),
                    17.001f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<BrokenOkiku>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<BrokenOkiku>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<BrokenOkiku>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.AttraidiesName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.AttraidiesDesc"),
                        ["spawnItems"] = ModContent.ItemType<MindCube>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Attraidies),
                    17.002f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Attraidies>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Attraidies>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Attraidies>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.RealAttraidiesName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.RealAttraidiesDesc"),
                        ["spawnItems"] = ModContent.ItemType<MindflayerIllusionRelic>(),
                        ["availability"] = (Func<bool>)(() => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<BrokenOkiku>())))
                    }
                    );




                // SHM



                bossChecklist.Call(
                    "LogMiniBoss", // Field Boss
                    this,
                    nameof(HellkiteDrake),
                    20.1f, // Tier (look above)
                    () => tsorcRevampWorld.BossDefeated(ModContent.NPCType<HellkiteDrake>()),
                    ModContent.NPCType<HellkiteDrake>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<HellkiteDrake>(), Language.GetText("Mods.tsorcRevamp.NPCs.HellkiteDrake.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.HellkiteDragonDesc"),
                        ["spawnItems"] = ModContent.ItemType<HellkiteStone>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Blight),
                    20.2f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Blight>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Blight>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Blight>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.BlightName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.BlightDesc"),
                        ["spawnItems"] = ModContent.ItemType<BlightStone>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(EarthFiendLich),
                    20.3f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<EarthFiendLich>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<EarthFiendLich>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<EarthFiendLich>(), Language.GetText("Mods.tsorcRevamp.NPCs.EarthFiendLich.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.EarthFiendLichDesc"),
                        ["spawnItems"] = ModContent.ItemType<DyingEarthCrystal>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Witchking),
                    20.4f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Witchking>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Witchking>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Witchking>(), Language.GetText("Mods.tsorcRevamp.NPCs.Witchking.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.WitchkingDesc"),
                        ["spawnItems"] = ModContent.ItemType<DarkMagicRing>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Artorias),
                    20.5f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Artorias>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Artorias>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Artorias>(), Language.GetText("Mods.tsorcRevamp.NPCs.Artorias.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.ArtoriasDesc"),
                        ["spawnItems"] = ModContent.ItemType<DarkMagicRing>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(WaterFiendKraken),
                    20.6f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<WaterFiendKraken>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<WaterFiendKraken>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<WaterFiendKraken>(), Language.GetText("Mods.tsorcRevamp.NPCs.WaterFiendKraken.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.WaterFiendKrakenDesc"),
                        ["spawnItems"] = ModContent.ItemType<DyingWaterCrystal>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(SeathTheScalelessHead),
                    20.7f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<SeathTheScalelessHead>())), // Downed variable (the one keeping track the boss has been defeated once)
                    new List<int>() { ModContent.NPCType<SeathTheScalelessHead>(), ModContent.NPCType<SeathTheScalelessBody>(), ModContent.NPCType<SeathTheScalelessBody2>(), ModContent.NPCType<SeathTheScalelessBody3>(), ModContent.NPCType<SeathTheScalelessLegs>(), ModContent.NPCType<SeathTheScalelessTail>(), ModContent.NPCType<PrimordialCrystal>() },
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<SeathTheScalelessHead>(), Language.GetText("Mods.tsorcRevamp.NPCs.SeathTheScalelessHead.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.SeathTheScalelessDesc"),
                        ["spawnItems"] = ModContent.ItemType<StoneOfSeath>(),
                        ["customPortrait"] = SeathPortrait
                    }
                    );


                bossChecklist.Call(
                    "LogMiniBoss", // Field Boss
                    this,
                    nameof(GrandOccultist),
                    20.8f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<GrandOccultist>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<GrandOccultist>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<GrandOccultist>(), Language.GetText("Mods.tsorcRevamp.NPCs.GrandOccultist.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.AbysmalOolacileSorcererDesc"),
                        ["spawnItems"] = ModContent.ItemType<AbysmalStone>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(FireFiendMarilith),
                    20.9f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<FireFiendMarilith>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<FireFiendMarilith>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<FireFiendMarilith>(), Language.GetText("Mods.tsorcRevamp.NPCs.FireFiendMarilith.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.FireFiendMarilithDesc"),
                        ["spawnItems"] = ModContent.ItemType<DyingFireCrystal>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(WyvernMageShadow),
                    20.91f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<WyvernMageShadow>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<WyvernMageShadow>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<WyvernMageShadow>(), Language.GetText("Mods.tsorcRevamp.NPCs.WyvernMageShadow.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.WyvernMageShadowDesc"),
                        ["spawnItems"] = ModContent.ItemType<WingOfTheGhostWyvern>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Chaos),
                    20.92f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Chaos>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Chaos>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Chaos>(), Language.GetText("Mods.tsorcRevamp.NPCs.Chaos.DisplayName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.ChaosDesc"),
                        ["spawnItems"] = ModContent.ItemType<DyingDarkCrystal>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(DarkCloud),
                    21f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<DarkCloud>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<DarkCloud>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<DarkCloud>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.DarkCloudName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.DarkCloudDesc"),
                        ["spawnItems"] = ModContent.ItemType<DarkMirror>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(NPCs.Invaders.Marik),
                    21.5f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Invaders.Marik>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<NPCs.Invaders.Marik>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<NPCs.Invaders.Marik>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.MarikName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.OptionalMysteryDesc"),
                        ["spawnItems"] = ModContent.ItemType<SoulOfCinderSpawner>()
                    }
                    );


                bossChecklist.Call(
                    "LogBoss", // Name of the call
                    this,
                    nameof(Gwyn),
                    22f, // Tier (look above)
                    () => tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<Gwyn>())), // Downed variable (the one keeping track the boss has been defeated once)
                    ModContent.NPCType<Gwyn>(),
                    new Dictionary<string, object>()
                    {
                        ["displayName"] = EncounterPresentationRegistry.GetClassifiedDisplayName(ModContent.NPCType<Gwyn>(), Language.GetText("Mods.tsorcRevamp.BossChecklist.GwynName")),
                        ["spawnInfo"] = Language.GetText("Mods.tsorcRevamp.BossChecklist.GwynDesc"),
                        ["spawnItems"] = ModContent.ItemType<LostScrollOfGwyn>()
                    }
                    );


            }
            #endregion
            //--------
            #region Magic Storage Compatability
            List<int> toDisable = new List<int>();
            Mod magicStorage;
            bool magicStorageUsed = ModLoader.TryGetMod("MagicStorageExtra", out magicStorage);
            if (!magicStorageUsed)
            {
                magicStorageUsed = ModLoader.TryGetMod("MagicStorage", out magicStorage);
            }
            if (magicStorageUsed)
            {
                toDisable.Add(magicStorage.Find<ModTile>("CraftingAccess").Type);
                toDisable.Add(magicStorage.Find<ModTile>("RemoteAccess").Type);
                toDisable.Add(magicStorage.Find<ModTile>("StorageAccess").Type);
                toDisable.Add(magicStorage.Find<ModTile>("StorageComponent").Type);
                toDisable.Add(magicStorage.Find<ModTile>("StorageHeart").Type);
                toDisable.Add(magicStorage.Find<ModTile>("StorageUnit").Type);
                toDisable.Add(magicStorage.Find<ModTile>("StorageConnector").Type);
                toDisable.Add(magicStorage.Find<ModTile>("EnvironmentAccess").Type);
            }
            foreach (var tileID in toDisable)
            {
                Main.tileSolidTop[tileID] = false;
            }
            #endregion

            VanillaBossesRemadeEnabled = ModLoader.TryGetMod("VanillaBossesRemade", out Mod VBM);

            //THORIUM COMPATIBILITY AND BALANCE
            if (ModLoader.TryGetMod("ThoriumMod", out Mod thorium))
            {
                DisabledRecipes.Add(thorium.Find<ModItem>("BronzePax").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("bDarksteelPickaxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("GranitePickAxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("GeodePickaxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("DragonsPickAxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("DragonDrill").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("FleshPickAxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("FleshDrill").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("ValadiumPickaxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("LodeStonePickaxe").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("TerrariumCanyonSplitter").Type);
                DisabledRecipes.Add(thorium.Find<ModItem>("TerrariumTerrarformer").Type);

                var ModifiedThoriumRecipes = new Dictionary<int, List<(int, int)>>
                {
                    { thorium.Find<ModItem>("AphrodisiacVial").Type,      new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("CombustionFlask").Type,     new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("CorrosionBeaker").Type,     new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("NitrogenVial").Type,        new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("PlasmaVial").Type,          new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("GasContainer").Type,        new List<(int, int)> { (ItemID.SoulofLight, 1) } },
                    { thorium.Find<ModItem>("CrystalBalloon").Type,      new List<(int, int)> { (ItemID.SoulofLight, 1) } }
                };

                foreach (var entry in ModifiedThoriumRecipes)
                {
                    if (!ModifiedRecipes.ContainsKey(entry.Key))
                        ModifiedRecipes[entry.Key] = new List<(int, int)>();

                    ModifiedRecipes[entry.Key].AddRange(entry.Value);
                }
            }
        }

        private static void ApplyFirstRunControlDefaults()
        {
            if (Main.dedServ || PlayerInput.CurrentProfile == null || PlayerInput.Profiles == null)
            {
                return;
            }

            // Runs on EVERY load, deliberately outside the first-run marker below: existing profiles are exactly
            // the ones carrying a blank Open Storage binding, so a first-run-only repair would never reach them.
            // Safe to repeat — it only fills a genuinely empty binding and only when T is otherwise unused.
            EnsureStorageKeybindDefault();

            string dataDir = Path.Combine(Main.SavePath, "ModConfigs", "tsorcRevampData");
            string markerPath = Path.Combine(dataDir, "control-defaults-v4.txt");
            if (File.Exists(markerPath))
            {
                return;
            }

            bool changed = false;
            tsorcRevampControlsConfig controlsConfig = ModContent.GetInstance<tsorcRevampControlsConfig>();
            try
            {
                Directory.CreateDirectory(dataDir);
                changed = ApplySafeFirstRunDodgeBindings();

                bool controlsMatch = RecommendedControlBindingsMatch();
                controlsConfig.RecommendedControls = controlsMatch;
                tsorcRevampControlsConfig.LastRecommendedControls = controlsMatch;

                if (changed && !PlayerInput.Save())
                {
                    ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Could not save first-run control defaults; will retry next load.");
                    return;
                }

                File.WriteAllText(markerPath, "Checked tsorcRevamp Dodge Roll defaults v4.");
            }
            catch (Exception e)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Failed to apply first-run control defaults: " + e);
            }
        }

        private static bool ApplySafeFirstRunDodgeBindings()
        {
            if (Main.dedServ || PlayerInput.Profiles == null)
            {
                return false;
            }

            bool changed = false;
            foreach (PlayerInputProfile profile in PlayerInput.Profiles.Values)
            {
                if (!profile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard)
                    || !keyboard.KeyStatus.TryGetValue("tsorcRevamp/Dodge Roll", out List<string> dodgeKeys)
                    || !HasSingleAllowedBinding(dodgeKeys, "LeftAlt", "LeftShift"))
                {
                    // Missing, multiple, mouse-button, and other custom bindings are deliberately preserved.
                    continue;
                }

                changed |= SetRecommendedBinding(keyboard, "tsorcRevamp/Dodge Roll", "LeftShift", onlyIfDefaultOrOldDefault: false);
                changed |= SetRecommendedBinding(keyboard, "SmartSelect", "LeftAlt", onlyIfDefaultOrOldDefault: false);
            }

            return changed;
        }

        private static readonly string[] RecommendedControlTriggers =
        {
            "QuickHeal",
            "QuickMana",
            "Inventory",
            "QuickMount",
            "tsorcRevamp/Dodge Roll",
            "SmartSelect",
            "tsorcRevamp/2nd Slot"
        };

        private sealed class RecommendedControlsSnapshot
        {
            public Dictionary<string, Dictionary<string, List<string>>> Profiles { get; set; } = new();
        }

        private static string RecommendedControlsSnapshotPath => Path.Combine(
            Main.SavePath, "ModConfigs", "tsorcRevampData", "recommended-controls-backup-v1.json");

        private static bool CaptureRecommendedControlBindings()
        {
            if (Main.dedServ || PlayerInput.Profiles == null)
            {
                return false;
            }

            try
            {
                RecommendedControlsSnapshot snapshot = new();
                foreach ((string profileName, PlayerInputProfile profile) in PlayerInput.Profiles)
                {
                    if (!profile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard))
                    {
                        continue;
                    }

                    Dictionary<string, List<string>> bindings = new();
                    foreach (string trigger in RecommendedControlTriggers)
                    {
                        bindings[trigger] = keyboard.KeyStatus.TryGetValue(trigger, out List<string> keys)
                            ? new List<string>(keys)
                            : null;
                    }
                    snapshot.Profiles[profileName] = bindings;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(RecommendedControlsSnapshotPath));
                File.WriteAllText(RecommendedControlsSnapshotPath, JsonConvert.SerializeObject(snapshot, Formatting.Indented));
                return true;
            }
            catch (Exception e)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Could not back up controls before applying the recommended preset: " + e);
                return false;
            }
        }

        private static bool RestoreRecommendedControlBindings()
        {
            if (Main.dedServ || PlayerInput.Profiles == null || !File.Exists(RecommendedControlsSnapshotPath))
            {
                return true;
            }

            try
            {
                RecommendedControlsSnapshot snapshot = JsonConvert.DeserializeObject<RecommendedControlsSnapshot>(
                    File.ReadAllText(RecommendedControlsSnapshotPath));
                if (snapshot?.Profiles == null)
                {
                    return false;
                }

                foreach ((string profileName, Dictionary<string, List<string>> bindings) in snapshot.Profiles)
                {
                    if (!PlayerInput.Profiles.TryGetValue(profileName, out PlayerInputProfile profile)
                        || !profile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard))
                    {
                        continue;
                    }

                    foreach ((string trigger, List<string> keys) in bindings)
                    {
                        if (keys == null)
                        {
                            keyboard.KeyStatus.Remove(trigger);
                        }
                        else
                        {
                            keyboard.KeyStatus[trigger] = new List<string>(keys);
                        }
                    }
                }

                if (!PlayerInput.Save())
                {
                    ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Could not save restored controls; the backup was retained for another attempt.");
                    return false;
                }

                File.Delete(RecommendedControlsSnapshotPath);
                return true;
            }
            catch (Exception e)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Could not restore controls from the recommended preset backup: " + e);
                return false;
            }
        }

        internal static bool TrySetRecommendedControls(bool enabled)
        {
            if (enabled)
            {
                if (!CaptureRecommendedControlBindings())
                {
                    return false;
                }

                ApplyRecommendedControlBindings(onlyIfDefaultOrOldDefault: false);
                return RecommendedControlBindingsMatch();
            }

            return RestoreRecommendedControlBindings();
        }

        internal static bool TryToggleRecommendedControlsFromItem(out bool enabled)
        {
            tsorcRevampControlsConfig config = ModContent.GetInstance<tsorcRevampControlsConfig>();
            bool requestedState = !config.RecommendedControls;
            if (!TrySetRecommendedControls(requestedState))
            {
                enabled = config.RecommendedControls;
                return false;
            }

            config.RecommendedControls = requestedState;
            tsorcRevampControlsConfig.LastRecommendedControls = requestedState;
            enabled = requestedState;

            SaveConfigToDisk(config);

            return true;
        }

        // Persists a config changed from gameplay (e.g. a Game Manual toggle) rather than the config menu.
        // Writes the same "<Mod>_<Config>.json" file tModLoader loads on startup; a failed write only loses the change on restart, so it's logged, not thrown.
        internal static void SaveConfigToDisk(ModConfig config)
        {
            try
            {
                Directory.CreateDirectory(ConfigManager.ModConfigPath);
                string configPath = Path.Combine(ConfigManager.ModConfigPath, config.Mod.Name + "_" + config.Name + ".json");
                File.WriteAllText(configPath, JsonConvert.SerializeObject(config, ConfigManager.serializerSettings));
            }
            catch (Exception e)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Config " + config.Name + " changed in-game, but could not be saved: " + e);
            }
        }

        internal static bool ApplyRecommendedControlBindings(bool onlyIfDefaultOrOldDefault)
        {
            if (Main.dedServ || PlayerInput.Profiles == null)
            {
                return false;
            }

            bool changed = false;
            foreach (PlayerInputProfile profile in PlayerInput.Profiles.Values)
            {
                if (!profile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard))
                {
                    continue;
                }

                changed |= SetRecommendedBinding(keyboard, "QuickHeal", "R", onlyIfDefaultOrOldDefault, "H", "F", "R");
                changed |= SetRecommendedBinding(keyboard, "QuickMana", "F", onlyIfDefaultOrOldDefault, "J", "R", "F");
                changed |= SetRecommendedBinding(keyboard, "Inventory", "Q", onlyIfDefaultOrOldDefault, "Escape", "Q");
                changed |= SetRecommendedBinding(keyboard, "QuickMount", "G", onlyIfDefaultOrOldDefault, "R", "G");
                changed |= SetRecommendedBinding(keyboard, "tsorcRevamp/Dodge Roll", "LeftShift", onlyIfDefaultOrOldDefault, "LeftAlt", "LeftShift");
                changed |= SetRecommendedBinding(keyboard, "SmartSelect", "LeftAlt", onlyIfDefaultOrOldDefault, "LeftShift", "LeftAlt");
                changed |= SetRecommendedBinding(keyboard, "tsorcRevamp/2nd Slot", "Mouse2", onlyIfDefaultOrOldDefault, "Mouse2");
            }

            if (changed && !onlyIfDefaultOrOldDefault)
            {
                PlayerInput.Save();
            }

            return changed;
        }

        /// <summary>
        /// Repair an unbound "Open Storage" by giving it T.
        ///
        /// The keybind is registered with Keys.T as its default, but tModLoader only applies a registered
        /// default the first time a trigger is seen. Any profile that saved a blank entry for it — from a build
        /// where it was registered differently, or a manual clear — keeps that blank forever, which is why it
        /// reads as unbound on a fresh character despite the config showing T as the default.
        ///
        /// Only fills an ACTUALLY empty binding, and only when nothing else in that profile already uses T, so
        /// a player who has rebound storage or spent T elsewhere is never overridden.
        /// </summary>
        internal static void EnsureStorageKeybindDefault()
        {
            if (Main.dedServ || PlayerInput.Profiles == null)
            {
                return;
            }

            const string trigger = "tsorcRevamp/Open Storage";
            const string defaultKey = "T";
            bool changed = false;

            foreach (PlayerInputProfile profile in PlayerInput.Profiles.Values)
            {
                if (!profile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard))
                {
                    continue;
                }

                if (keyboard.KeyStatus.TryGetValue(trigger, out List<string> keys) && keys.Count > 0)
                {
                    continue; // already bound to something — leave it alone
                }

                // Don't steal T from another action the player is relying on.
                bool taken = false;
                foreach (KeyValuePair<string, List<string>> binding in keyboard.KeyStatus)
                {
                    if (binding.Key != trigger && binding.Value != null && binding.Value.Contains(defaultKey))
                    {
                        taken = true;
                        break;
                    }
                }
                if (taken)
                {
                    continue;
                }

                if (keys == null)
                {
                    keys = new List<string>();
                    keyboard.KeyStatus[trigger] = keys;
                }
                keys.Clear();
                keys.Add(defaultKey);
                changed = true;
            }

            if (changed)
            {
                PlayerInput.Save();
            }
        }

        internal static bool RecommendedControlBindingsMatch()
        {
            if (Main.dedServ || PlayerInput.CurrentProfile == null)
            {
                return false;
            }

            if (!PlayerInput.CurrentProfile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration keyboard))
            {
                return false;
            }

            return BindingMatches(keyboard, "QuickHeal", "R")
                && BindingMatches(keyboard, "QuickMana", "F")
                && BindingMatches(keyboard, "Inventory", "Q")
                && BindingMatches(keyboard, "QuickMount", "G")
                && BindingMatches(keyboard, "tsorcRevamp/Dodge Roll", "LeftShift")
                && BindingMatches(keyboard, "SmartSelect", "LeftAlt")
                && BindingMatches(keyboard, "tsorcRevamp/2nd Slot", "Mouse2");
        }

        private static bool SetRecommendedBinding(KeyConfiguration keyboard, string trigger, string recommendedKey, bool onlyIfDefaultOrOldDefault, params string[] defaultOrRecommendedKeys)
        {
            if (!keyboard.KeyStatus.TryGetValue(trigger, out List<string> keys))
            {
                if (onlyIfDefaultOrOldDefault)
                {
                    return false;
                }

                keys = new List<string>();
                keyboard.KeyStatus[trigger] = keys;
            }

            if (onlyIfDefaultOrOldDefault && !HasSingleAllowedBinding(keys, defaultOrRecommendedKeys))
            {
                return false;
            }

            if (keys.Count == 1 && keys[0] == recommendedKey)
            {
                return false;
            }

            keys.Clear();
            keys.Add(recommendedKey);
            return true;
        }

        private static bool HasSingleAllowedBinding(List<string> keys, params string[] allowedKeys)
        {
            if (keys.Count != 1)
            {
                return false;
            }

            foreach (string allowedKey in allowedKeys)
            {
                if (keys[0] == allowedKey)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool BindingMatches(KeyConfiguration keyboard, string trigger, string expectedKey)
        {
            return keyboard.KeyStatus.TryGetValue(trigger, out List<string> keys)
                && keys.Count == 1
                && keys[0] == expectedKey;
        }

        internal async void UpdateCheck()
        {
            ServicePointManager.Expect100Continue = true;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            char separator = Path.DirectorySeparatorChar;
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            string changelogPath = dataDir + separator + "tsorcChangelog.txt"; //Downloaded changelog from the github
            string RemixchangelogPath = dataDir + separator + "xelvaa-RemixChangelog.txt"; //Downloaded changelog from the github
            string musicTempPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcMusic.tmod"; //Where the music mod is downloaded to
            string mapBasePath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcBaseMap.wld"; //Where the map template is downloaded to
            string mapRemixPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorc-xelvaa-remix.wld"; //Where the map template is downloaded to

            //Check if the data directory exists, if not then create it
            if (!Directory.Exists(dataDir))
            {
                CreateDataDirectory();
            }

            //If it finds a music mod in the data folder, do the second phase of loading it
            if (File.Exists(musicTempPath))
            {
                FileInfo musicModFileInfo = new FileInfo(musicTempPath);


                if (IsMusicInvalid(musicTempPath))
                {
                    //System.Windows.Forms.MessageBox.Show("The Story of Red Cloud failed to download the music mod automatically!\nYou must download it manually from our discord instead: https://discord.gg/UGE6Mstrgz", "TSORC: Music Mod Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    try
                    {
                        musicModFileInfo.Delete();
                        musicModDownloadFailures++;
                        ModContent.GetInstance<tsorcRevamp>().WriteVersionInfo("", "000000", "");
                    }
                    catch
                    {
                        //do nothing
                    }
                }
                else
                {
                    InstallMusicMod();
                }
            }

            //If the template file doesn't exist or fails to load for whatever reason, flag its update id to 0 to force a download
            if (IsMapInvalid(mapBasePath))
            {
                ModContent.GetInstance<tsorcRevamp>().WriteVersionInfo("000000", "", "");
            }

            if (IsMapInvalid(mapRemixPath))
            {
                ModContent.GetInstance<tsorcRevamp>().WriteVersionInfo("", "", "000000");
            }

            try
            {
                using StreamReader reader = await GetChangelogAsync();

                //If it's null, that means the changelog download failed
                if (reader == null)
                {
                    throw new Exception("Failed to download changelog");
                }

                //If it exists, read from it. If not, put a warning in the log that it failed to download.
                if (File.Exists(changelogPath))
                {
                    string mapString = "0000000000";
                    string RemixmapString = "0000000000";
                    string musicString = "0000000000";

                    //Pull the version numbers from the file

                    string currentString = "";

                    while ((currentString = reader.ReadLine()) != null)
                    {
                        currentString = currentString.ToUpper(); //Convert it all to uppercase so we don't have to worry about case
                        if (currentString.Contains("UNRELEASED")) //Ignore strings with UNRELEASED in their name
                        {
                            continue;
                        }

                        // check version based on the key words in CHANGELOG_URL
                        // "MAP 1" looks ugly in code, but simple to use
                        if (currentString.StartsWith("MAP 1") && mapString == "0000000000") //Store the first line with the word MAP in it here
                        {
                            mapString = currentString;
                        }
                        if (currentString.Contains("REMIXMAP ") && RemixmapString == "0000000000") //Store the first line with the word RemixMAP in it here
                        {
                            RemixmapString = currentString;
                        }
                        if (currentString.Contains("MUSIC ") && musicString == "0000000000") //Store the first line with the word MUSIC in it here
                        {
                            musicString = currentString;
                        }

                        if (mapString != "0000000000" && musicString != "0000000000" && RemixmapString != "0000000000") //If both the music and map 
                        {
                            break;
                        }
                    }

                    if (mapString == "0000000000" || musicString == "0000000000" || RemixmapString == "0000000000")
                    {
                        Logger.Warn("WARNING: Failed to read version data from downloaded changelog! This will prevent the mod from downloading the map, music mod, or updates!");
                    }
                    else
                    {
                        //Simplify them
                        SimplifyVersionString(ref mapString);
                        SimplifyVersionString(ref RemixmapString);
                        SimplifyVersionString(ref musicString);
                        //Logger.WarnFormat("mapString: {0} RemixmapString:{1} musicString:(2)", mapString, RemixmapString, musicString);

                        //Get the version info of the existing files
                        Tuple<int, int, int> versionInfo = ReadVersionInfo();

                        //If the current map template is a lower version than the new update, then update it
                        if (versionInfo.Item1 < Int32.Parse(mapString))
                        {
                            newMapUpdateString = mapString;
                            MapDownload();
                        }
                        if (versionInfo.Item3 < Int32.Parse(RemixmapString))
                        {
                            newRemixMapUpdateString = RemixmapString;
                            RemixMapDownload();
                        }

                        //If the music one is less, then flag it as needing an update so the UI can ask the user if they want to download it
                        //It only actually writes the version info after the music mod has been successfully updated (justUpdatedMusic)
                        if (versionInfo.Item2 < Int32.Parse(musicString))
                        {
                            if (justUpdatedMusic)
                            {
                                WriteVersionInfo("", musicString, "");
                            }
                            else
                            {
                                MusicNeedsUpdate = true; //Not setting music current version just yet, that happens once the file is *actually* downloaded
                            }
                        }
                    }
                }
                else
                {
                    Logger.Warn("Failed to download or open changelog.");
                }
            }
            catch (Exception e)
            {
                Logger.Error("Failed to download changelog.");
                Logger.Error(e);
            }

            //TryCopyMap();
        }

        //Returns a tuple containing the version info for the map and music mod, respectively
        public Tuple<int, int, int> ReadVersionInfo()
        {
            char separator = Path.DirectorySeparatorChar;
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            string curVersionPath = dataDir + separator + "tsorcCurrentVer.txt"; //Stored file recording current map and music mod versions
            string[] curVersionFile = File.ReadAllLines(curVersionPath);

            return new Tuple<int, int, int>(Int32.Parse(curVersionFile[0]), Int32.Parse(curVersionFile[1]), Int32.Parse(curVersionFile[2]));
        }

        //Writes the version info of the map and music to the file. Passing "" means that will not be overwritten.
        public void WriteVersionInfo(string mapVersion, string musicVersion, string RemixmapVersion)
        {
            char separator = Path.DirectorySeparatorChar;
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            string curVersionPath = dataDir + separator + "tsorcCurrentVer.txt"; //Stored file recording current map and music mod versions

            //If no stored version file exists, create it with version 000000
            List<string> curVersionFile = File.Exists(curVersionPath) ? File.ReadAllLines(curVersionPath).ToList(): new List<string> { "000000", "000000", "000000" };

            //For players who just update from old version, this will add new version numbers to tsorcCurrentVer.txt.
            //Mod currently have 3 numbers for Mapversion, MusicVersion, RemixMapVersion, maybe fourth number for RemixMusicVersion in the future
            if (curVersionFile.Count < 3)
            {
                int numberOfElementsToAdd = 3 - curVersionFile.Count;
                curVersionFile.AddRange(Enumerable.Repeat("000000", numberOfElementsToAdd));
            }

            //If it's less than the current map string, download the new one and update the stored version.
            if (mapVersion != "")
            {
                curVersionFile[0] = mapVersion;
            }
            if (musicVersion != "")
            {
                curVersionFile[1] = musicVersion;
            }
            if (RemixmapVersion != "")
            {
                curVersionFile[2] = RemixmapVersion;
            }

            File.WriteAllLines(curVersionPath, curVersionFile);
        }

        public void SimplifyVersionString(ref string s)
        {
            string output = "";
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsDigit(s[i]))
                {
                    output += s[i];
                }
            }

            //Append 0's to both strings to make them fixed-length, so that different sized version numbers are all read the same
            int initialLength = output.Length;
            for (int i = 0; i < 10 - initialLength; i++)
            {
                output += "0";
            }

            s = output;
        }

        public bool IsMapInvalid(string path)
        {
            if (!File.Exists(path))
            {
                return true;
            }
            else
            {
                Terraria.IO.WorldFileData worldData = Terraria.IO.WorldFile.GetAllMetadata(path, false);
                if (worldData == null || !worldData.IsValid)
                {
                    return true;
                }
            }

            return false;
        }

        public static void StampWorldFileAsCreatedNow(string worldPath, log4net.ILog logger = null)
        {
            DateTime now = DateTime.Now;
            PatchWorldCreationTime(worldPath, now, logger);
            StampFileTimes(worldPath, now, logger);
            StampFileTimes(Path.ChangeExtension(worldPath, ".twld"), now, logger);
        }

        private static void PatchWorldCreationTime(string worldPath, DateTime time, log4net.ILog logger)
        {
            try
            {
                Terraria.IO.WorldFileData worldData = Terraria.IO.WorldFile.GetAllMetadata(worldPath, false);
                if (worldData == null || !worldData.IsValid)
                {
                    logger?.Warn($"Failed to update world creation date: metadata was invalid for {worldPath}.");
                    return;
                }

                byte[] oldCreationTime = BitConverter.GetBytes(worldData.CreationTime.ToBinary());
                byte[] newCreationTime = BitConverter.GetBytes(time.ToBinary());
                byte[] worldBytes = File.ReadAllBytes(worldPath);

                int creationTimeOffset = -1;
                for (int i = 0; i <= worldBytes.Length - oldCreationTime.Length; i++)
                {
                    bool matches = true;
                    for (int j = 0; j < oldCreationTime.Length; j++)
                    {
                        if (worldBytes[i + j] != oldCreationTime[j])
                        {
                            matches = false;
                            break;
                        }
                    }

                    if (!matches)
                    {
                        continue;
                    }

                    if (creationTimeOffset != -1)
                    {
                        logger?.Warn($"Failed to update world creation date: multiple timestamp matches found in {worldPath}.");
                        return;
                    }

                    creationTimeOffset = i;
                }

                if (creationTimeOffset == -1)
                {
                    logger?.Warn($"Failed to update world creation date: timestamp was not found in {worldPath}.");
                    return;
                }

                using FileStream worldStream = File.Open(worldPath, FileMode.Open, FileAccess.Write);
                worldStream.Position = creationTimeOffset;
                worldStream.Write(newCreationTime, 0, newCreationTime.Length);
            }
            catch (Exception e)
            {
                logger?.Warn("Failed to update world creation date.", e);
            }
        }

        private static void StampFileTimes(string path, DateTime time, log4net.ILog logger)
        {
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                File.SetCreationTime(path, time);
                File.SetLastWriteTime(path, time);
                File.SetLastAccessTime(path, time);
            }
            catch (Exception e)
            {
                logger?.Warn("Failed to update world file timestamp.", e);
            }
        }

        public void MapDownload()
        {
            char separator = Path.DirectorySeparatorChar;
            string filePath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcBaseMapDownload.wld";
            string jsonPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcSoapstones.json";
            if (File.Exists(jsonPath)) File.Delete(jsonPath);

            Logger.Info("Attempting to download updated world template.");
            try
            {
                using (WebClient client = new WebClient())
                {
                    client.DownloadFileAsync(new Uri(VariousConstants.MAP_URL), filePath);
                    //client.DownloadFileAsync(new Uri(VariousConstants.MAP_REMIX_URL), RemixfilePath);
                    client.DownloadProgressChanged += MapDownloadProgressChanged;
                    client.DownloadFileCompleted += TryCopyMap;
                }
            }
            catch (WebException e)
            {
                Logger.Warn("Automatic world download failed ({0}). Connection to the internet failed or the file's location has changed.", e);
            }
            catch (Exception e)
            {
                Logger.Warn("Automatic world download failed ({0}).", e);
            }
            return;
        }

        public void RemixMapDownload()
        {
            char separator = Path.DirectorySeparatorChar;
            string RemixfilePath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorc-xelvaa-remixDownload.wld";
            string jsonPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcSoapstones.json";
            if (File.Exists(jsonPath)) File.Delete(jsonPath);

            Logger.Info("Attempting to download updated world template.");
            try
            {
                using (WebClient client = new WebClient())
                {
                    client.DownloadFileAsync(new Uri(VariousConstants.MAP_REMIX_URL), RemixfilePath);
                    client.DownloadProgressChanged += RemixMapDownloadProgressChanged;
                    client.DownloadFileCompleted += TryCopyRemixMap;
                }
            }
            catch (WebException e)
            {
                Logger.Warn("Automatic world download failed ({0}). Connection to the internet failed or the file's location has changed.", e);
            }
            catch (Exception e)
            {
                Logger.Warn("Automatic world download failed ({0}).", e);
            }
            return;
        }

        public static void MapDownloadProgressChanged(object sender, DownloadProgressChangedEventArgs downloadEvent)
        {
            MapDownloadProgress = downloadEvent.BytesReceived;
            MapDownloadTotalBytes = downloadEvent.TotalBytesToReceive;
        }
        public static void RemixMapDownloadProgressChanged(object sender, DownloadProgressChangedEventArgs downloadEvent)
        {
            RemixMapDownloadProgress = downloadEvent.BytesReceived;
            RemixMapDownloadTotalBytes = downloadEvent.TotalBytesToReceive;
        }


        //Checks if there is already a copy of the adventure map in the Worlds folder, and if not automatically copies one there.
        public void TryCopyMap(object sender = null, AsyncCompletedEventArgs downloadEvent = null)
        {
            char separator = Path.DirectorySeparatorChar;
            string userMapFileName = separator + "TheStoryofRedCloud.wld";
            string worldsFolder = Main.SavePath + separator + "Worlds";
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            string baseMapFileName = separator + "tsorcBaseMap.wld";
            string newMapFileName = separator + "tsorcBaseMapDownload.wld";

            FileInfo fileToCopy = new FileInfo(dataDir + newMapFileName);
            FileInfo fileToCopy2 = new FileInfo(dataDir + baseMapFileName);
            DirectoryInfo worlds = new DirectoryInfo(worldsFolder);
            bool worldExists = false;
            log4net.ILog thisLogger = ModLoader.GetMod("tsorcRevamp").Logger;

            //Check if the new file exists and is not too small (indicates corruption or failed download)
            if (IsMapInvalid(dataDir + newMapFileName))
            {
                fileToCopy.Delete();

                worldDownloadFailures++;
                if (worldDownloadFailures < 3)
                {
                    ((tsorcRevamp)ModLoader.GetMod("tsorcRevamp")).MapDownload();
                }
                else
                {
                    System.Windows.Forms.MessageBox.Show("The Story of Red Cloud failed to download the custom map automatically!\nYou must download it manually from our discord instead: https://discord.gg/UGE6Mstrgz", "TSORC: Map Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }
            else
            {
                //If it exists and is valid, then overwrite the old map template with it
                fileToCopy.CopyTo(dataDir + baseMapFileName, true);

                //Delete the temporary file
                fileToCopy.Delete();

                //Update version info
                WriteVersionInfo(newMapUpdateString, "", "");
            }

            //Then check if there is a copy of the adventure map in the players worlds folder, and if not auto-copy one there
            if (!Directory.Exists(worldsFolder))
            {
                try
                {
                    Directory.CreateDirectory(worldsFolder);
                }
                catch (UnauthorizedAccessException e)
                {
                    thisLogger.Error("World directory creation failed ({0}). Try again with administrator privileges?", e);
                }
                catch (Exception e)
                {
                    thisLogger.Error("World directory creation failed ({0}).", e);
                }
            }

            foreach (FileInfo file in worlds.GetFiles("*.wld"))
            {
                if (file.FullName.Contains("TheStoryofRedCloud"))
                {
                    worldExists = true;
                    break;
                }
            }

            if (!worldExists && File.Exists(dataDir + baseMapFileName))
            {
                thisLogger.Info("Attempting to copy world.");
                try
                {
                    string copiedWorldPath = worldsFolder + userMapFileName;
                    fileToCopy2.CopyTo(copiedWorldPath, false);
                    StampWorldFileAsCreatedNow(copiedWorldPath, thisLogger);
                }
                catch (System.Security.SecurityException e)
                {
                    thisLogger.Error("World copy failed ({0}). Try again with administrator privileges?", e);
                }
                catch (Exception e)
                {
                    thisLogger.Error("World copy failed ({0}).", e);
                }
            }
        }

        public void TryCopyRemixMap(object sender = null, AsyncCompletedEventArgs downloadEvent = null)
        {
            char separator = Path.DirectorySeparatorChar;
            /*
            string userRemixMapFileName = separator + "TheStoryofRedCloudXelvaaRemix.wld";
            string worldsFolder = Main.SavePath + separator + "Worlds";
            */
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            string remixMapFileName = separator + "tsorc-xelvaa-remix.wld";
            string newRemixMapFileName = separator + "tsorc-xelvaa-remixDownload.wld";

            FileInfo RemixfileToCopy = new FileInfo(dataDir + newRemixMapFileName);
            /*FileInfo RemixfileToCopy2 = new FileInfo(dataDir + remixMapFileName);
            DirectoryInfo worlds = new DirectoryInfo(worldsFolder);
            bool RemixworldExists = false;
            log4net.ILog thisLogger = ModLoader.GetMod("tsorcRevamp").Logger;*/

            //Check if the new Remix file exists and is not too small (indicates corruption or failed download)
            if (IsMapInvalid(dataDir + newRemixMapFileName))
            {
                RemixfileToCopy.Delete();

                RemixworldDownloadFailures++;
                if (RemixworldDownloadFailures < 3)
                {
                    ((tsorcRevamp)ModLoader.GetMod("tsorcRevamp")).MapDownload();
                }
                else
                {
                    System.Windows.Forms.MessageBox.Show("The Story of Red Cloud failed to download the remix map automatically!\nYou must download it manually from our discord instead: https://discord.gg/UGE6Mstrgz", "TSORC: Map Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }
            else
            {
                //If it exists and is valid, then overwrite the old map template with it
                RemixfileToCopy.CopyTo(dataDir + remixMapFileName, true);

                //Delete the temporary file
                RemixfileToCopy.Delete();

                //Update version info
                WriteVersionInfo("", "", newRemixMapUpdateString);
            }

            /*Do not automatically create a remix world after having downloaded both because it somehow replaces the normal map and tbh it shouldn't automatically pop up for newer players
            //Then check if there is a copy of the adventure map in the players worlds folder, and if not auto-copy one there
            if (!Directory.Exists(worldsFolder))
            {
                try
                {
                    Directory.CreateDirectory(worldsFolder);
                }
                catch (UnauthorizedAccessException e)
                {
                    thisLogger.Error("World directory creation failed ({0}). Try again with administrator privileges?", e);
                }
                catch (Exception e)
                {
                    thisLogger.Error("World directory creation failed ({0}).", e);
                }
            }

            foreach (FileInfo file in worlds.GetFiles("*.wld"))
            {
                if (file.FullName.Contains("TheStoryofRedCloudXelvaaRemix"))
                {
                    RemixworldExists = true;
                    break;
                }
            }

            if (!RemixworldExists && File.Exists(dataDir + remixMapFileName))
            {
                thisLogger.Info("Attempting to copy Remixworld.");
                try
                {
                    RemixfileToCopy2.CopyTo(worldsFolder + userRemixMapFileName, false);
                }
                catch (System.Security.SecurityException e)
                {
                    thisLogger.Error("World copy failed ({0}). Try again with administrator privileges?", e);
                }
                catch (Exception e)
                {
                    thisLogger.Error("World copy failed ({0}).", e);
                }
            }*/
        }

        public bool IsMusicInvalid(string path)
        {
            //Try opening the file. If it fails, return false.
            try
            {
                FileStream musicModStream = File.OpenRead(path);
                BinaryReader reader = new BinaryReader(musicModStream);

                //Read from the file until we reach the point inside it where its hash is stored. Then keep reading a bit more, to reach the point where we can compute it ourselves, and do so.
                //If they don't match, then it is corrupt or incomplete.
                _ = reader.ReadBytes(4);
                _ = reader.ReadString();
                byte[] hash = reader.ReadBytes(20);
                _ = reader.ReadBytes(256);
                _ = reader.ReadInt32();
                byte[] computedHash = SHA1.Create().ComputeHash(musicModStream);
                bool mismatchFound = false;
                for (int i = 0; i < computedHash.Length; i++)
                {
                    if (hash[i] != computedHash[i])
                    {
                        mismatchFound = true;
                        break;
                    }
                }

                musicModStream.Close();

                if (mismatchFound)
                {
                    Logger.Warn("Hash mismatch on downloaded music mod file. File corrupt or incomplete.");
                    return true;
                }
                else
                {
                    return false;
                }
            }
            catch
            {
                Logger.Warn("Failure opening downloaded music mod file. File corrupt or incomplete");
                return true;
            }
        }
        public static void MusicDownload()
        {
            ServicePointManager.Expect100Continue = true;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            log4net.ILog thisLogger = ModLoader.GetMod("tsorcRevamp").Logger;
            char separator = Path.DirectorySeparatorChar;
            string musicTempPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcMusic.tmod"; //Where the music mod is downloaded to

            thisLogger.Info("Attempting to download music file.");
            try
            {
                using (WebClient client = new WebClient())
                {
                    client.DownloadProgressChanged += MusicDownloadProgressChanged;
                    client.DownloadFileCompleted += MusicDownloadCompleted;
                    client.DownloadFileAsync(new Uri(VariousConstants.MUSIC_MOD_URL), musicTempPath);

                    DownloadingMusic = true;
                }
            }
            catch (WebException e)
            {
                thisLogger.Warn("Automatic music download failed ({0}). Connection to the internet failed or the file's location has changed.", e);
            }
            catch (Exception e)
            {
                thisLogger.Warn("Automatic world download failed ({0}).", e);
            }
        }

        public async Task<StreamReader> GetChangelogAsync()
        {
            char separator = Path.DirectorySeparatorChar;
            string changelogPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcChangelog.txt";
            log4net.ILog thisLogger = ModLoader.GetMod("tsorcRevamp").Logger;

            Logger.Info("Attempting to download changelog.");
            if (File.Exists(changelogPath))
            {
                File.Delete(changelogPath);
            }

            try
            {
                using HttpClient client = new();
                using var netstream = await client.GetStreamAsync(new Uri(VariousConstants.CHANGELOG_URL));
                using var fs = new FileStream(changelogPath, FileMode.CreateNew);
                await netstream.CopyToAsync(fs);
            }
            catch (Exception e)
            {
                //at least it isnt log and throw
                Logger.InfoFormat("GetChangelogAsync threw error {0}", e);
            }
            //NOT a using statement, because if we discard it here it wont be available later
            StreamReader r = null;
            if (File.Exists(changelogPath))
            {
                r = File.OpenText(changelogPath);
            }
            else
            {
                Logger.Error("Failed to check for map or music mod updates");
            }

            return r;
        }

        public void CreateDataDirectory()
        {
            char separator = Path.DirectorySeparatorChar;
            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";
            Logger.Info("Directory " + dataDir + " not found. Creating directory.");
            try
            {
                Directory.CreateDirectory(dataDir);
            }
            catch (UnauthorizedAccessException e)
            {
                Logger.Error("Data directory creation failed ({0}). Try again with administrator privileges?", e);
            }
            catch (Exception e)
            {
                Logger.Error("Data directory creation failed ({0}).", e);
            }
        }

        public static void MusicDownloadProgressChanged(object sender, DownloadProgressChangedEventArgs downloadEvent)
        {
            MusicDownloadProgress = downloadEvent.ProgressPercentage;
        }

        public static void MusicDownloadCompleted(object sender, AsyncCompletedEventArgs downloadEvent)
        {
            char separator = Path.DirectorySeparatorChar;
            string musicTempPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcMusic.tmod"; //Where the music mod is downloaded to
            FileInfo musicModFileInfo = new FileInfo(musicTempPath);
            if (((tsorcRevamp)ModLoader.GetMod("tsorcRevamp")).IsMusicInvalid(musicTempPath))
            {
                //System.Windows.Forms.MessageBox.Show("Failed to download the music mod automatically!\nYou may need to download it manually from our discord instead: https://discord.gg/UGE6Mstrgz", "Music Mod Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                musicModFileInfo.Delete();
                tsorcRevamp.musicModDownloadFailures++;
                ModContent.GetInstance<tsorcRevamp>().WriteVersionInfo("", "000000", "");
            }
            else
            {
                MusicDownloadProgress = 0;
                DownloadingMusic = false;
                DisableMusicAndReload();
            }
        }

        //Performs the tasks necessary to replace the old music mod file with the newly downloaded one
        public static void InstallMusicMod()
        {
            char separator = Path.DirectorySeparatorChar;
            string musicTempPath = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData" + separator + "tsorcMusic.tmod"; //Where the music mod is downloaded to
            string musicFinalPath = Main.SavePath + separator + "Mods" + separator + "tsorcMusic.tmod"; //Where the music mod should be moved to upon reload
            string configPath = Main.SavePath + separator + "Mods" + separator + "enabled.json"; //Where the config dedicing what mods to load is

            //First, check if the music mod is still enabled
            bool musicLoaded = false;


            if (ModLoader.TryGetMod("tsorcMusic", out _))
            {
                musicLoaded = true;
            }


            //If so, do not move it. Instead enable a special flag to prompt a reload once the initial load finishes (can't do it here while we're mid-load, or an error would occur)
            if (musicLoaded)
            {
                SpecialReloadNeeded = true;
            }

            //If not, then it's safe to delete the old one and move the new one in
            //Also, it flags music as updated so that the stored version file gets updated later
            //One more reload is required for enabling to take effect
            else
            {
                if (File.Exists(musicFinalPath))
                {
                    try
                    {
                        File.Delete(musicFinalPath);
                        File.Move(musicTempPath, musicFinalPath);
                        justUpdatedMusic = true;
                        ReloadNeeded = true;
                        tsorcRevamp.SpecialReloadNeeded = false;
                    }
                    catch
                    {
                        System.Windows.Forms.MessageBox.Show("Restarting to finish updating music mod!\nThis is totally normal, just hit OK and re-launch!", "Restarting!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Main.WeGameRequireExitGame();
                    }
                }
                else
                {
                    File.Move(musicTempPath, musicFinalPath);
                    justUpdatedMusic = true;
                    ReloadNeeded = true;
                }

            }
        }

        //Uses reflection to disable the music mod and force a reload
        public static void DisableMusicAndReload()
        {
            object[] modParam = new object[1] { "tsorcMusic" };
            typeof(ModLoader).GetMethod("DisableMod", BindingFlags.NonPublic | BindingFlags.Static).Invoke(default, modParam);
            typeof(ModLoader).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(default, new object[] { });
        }


        //Adds the music mod to the enabled config and forces a reload
        public static void EnableMusicAndReload()
        {
            object[] modParam = new object[1] { "tsorcMusic" };
            typeof(ModLoader).GetMethod("EnableMod", BindingFlags.NonPublic | BindingFlags.Static).Invoke(default, modParam);
            typeof(ModLoader).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(default, new object[] { });
            ReloadNeeded = false;
            MusicNeedsUpdate = false;
        }
    }




    public class tsorcPacketID
    {
        //Bytes because packets use bytes
        public const byte SyncSoulSlot = 1;
        public const byte SyncEventDust = 2;
        public const byte SyncTimeChange = 3;
        public const byte DispelShadow = 4;
        public const byte DropSouls = 5;
        public const byte SyncPlayerDodgeroll = 6;
        public const byte SyncBonfire = 7;
        public const byte SpawnNPC = 8;
        public const byte SyncNPCExtras = 9;
        public const byte SyncMasterScroll = 10;
        public const byte SyncMinionRadius = 11;
        /// <summary>
        /// Teleport all players to the specified vector2
        /// </summary>
        public const byte TeleportAllPlayers = 12;
        /// <summary>
        /// Just deletes the NPC whose index is specified.
        /// </summary>
        public const byte DeleteNPC = 13;

        /// <summary>
        /// Syncs the curse points of a player
        /// </summary>
        public const byte SyncCurse = 14;
        public const byte SyncOwnerCursor = 15;
        public const byte SyncWhipCharging = 16;

        /// <summary>
        /// Handle serverside spawning of lunar towers / pillars in multiplayer.
        /// Split into separate messages since they're setting NPC fields directly
        /// such as `NPC.ShieldStrengthTowerVortex = NPC.ShieldStrengthTowerMax;`
        /// </summary>
        public const byte SpawnNPCLunarTowerVortex = 17;
        public const byte SpawnNPCLunarTowerNebula = 18;
        public const byte SpawnNPCLunarTowerStardust = 19;
        public const byte SpawnNPCLunarTowerSolar = 20;

        // 21 was SyncEnemyActivePose (EnemySpriteRenderer, deleted with RedKnightTest).

        /// <summary>
        /// Active Shields Revamp: syncs a player's raised-shield state (isBlocking + shield item type)
        /// so remote clients draw the raised shield and the server can run the body-block authoritatively.
        /// </summary>
        /// 
        public const byte SyncActiveShield = 22;

        /// <summary>
        /// Active Shields Revamp: syncs the contents of a player's "Right-Click" (2nd) item slot.
        /// </summary>
        public const byte SyncRightClickSlot = 23;
        public const byte SyncDwarvenContract = 24;
        public const byte ReportBlockedAttack = 25;
        /// <summary>Client → server: an NPC hit's poise damage and puppet hit data. Hit hooks only run on the attacker's
        /// client, but poise, stagger and puppet reactions are server state.</summary>
        public const byte ReportNPCHit = 26;
        /// <summary>Client → server: a perfect parry's poise damage against the attacking NPC.</summary>
        public const byte ReportParryPoise = 27;
        /// <summary>Client → server: a puppet's hostile projectile hit a player (credits the attack for server decisions).</summary>
        public const byte ReportPuppetAttackHit = 28;
        /// <summary>Victim client → server: a hit applied bounded Madness buildup.</summary>
        public const byte ReportMadnessBuildup = 29;
        /// <summary>Server → clients: authoritative Madness meter value and one-shot trigger visuals.</summary>
        public const byte SyncMadnessState = 30;
        public const byte CustomMultiplayerCombatText = 31;
        /// <summary>Owner → server → clients: whether this player's stamina permits a new weapon use.</summary>
        public const byte SyncWeaponStaminaUse = 32;
        /// <summary>Victim client reports a frost hit; server owns buildup and threshold resolution.</summary>
        public const byte ReportFrostBuildup = 33;
        /// <summary>Server snapshot, with a sequenced proc instruction applied once by the victim.</summary>
        public const byte SyncFrostState = 34;
        /// <summary>Victim client reports a Blight hit; the server owns buildup and threshold resolution.</summary>
        public const byte ReportBlightBuildup = 35;
        /// <summary>Server meter snapshot and sequenced 200%-max-health proc instruction.</summary>
        public const byte SyncBlightState = 36;
        /// <summary>Per-Player Chest Loot, client → server: send me this chest's template (first open only).</summary>
        public const byte RequestChestTemplate = 37;
        /// <summary>Per-Player Chest Loot, server → requesting client: the chest's 40 template items.</summary>
        public const byte ChestTemplate = 38;
        /// <summary>Per-Player Chest Loot, server → clients: a player placed this chest, so it stays shared.</summary>
        public const byte SyncPlayerPlacedChest = 39;
        /// <summary>Victim client → server: a puppet pierce or demon grab reached this player outside i-frames. Player.immune is not
        /// networked, so only the victim's machine can say whether a roll passed through the dash.</summary>
        public const byte RequestPierceGrab = 40;
        /// <summary>Owner client → server: spawn my Soul Mimic with this snapshot of my stats (max HP, defense, Estus).
        /// Estus numbers aren't synced, and clients can't spawn NPCs. See NPCs/FriendlyPuppets/SoulMimic.cs.</summary>
        public const byte RequestFriendlyPuppetSpawn = 41;
        /// <summary>Puppet owner → server → other clients: status flags the server's AI needs (winded, drinking),
        /// plus the streamed pose while the puppet is mid-use, so other players see its swings. MirrorPuppetNPC.cs.</summary>
        public const byte SyncFriendlyPuppetOwnerState = 42;
        /// <summary>Victim client reports a Miasma hit; the server owns buildup and threshold resolution.</summary>
        public const byte ReportMiasmaBuildup = 43;
        /// <summary>Server meter snapshot plus a sequenced flag that starts the Miasma drain once per proc.</summary>
        public const byte SyncMiasmaState = 44;
        /// <summary>Owner client → server → other clients: the owner-authoritative poison meter value, display only.</summary>
        public const byte SyncPoisonLevel = 45;
        /// <summary>Owner client → server → other clients: the owner-authoritative acid venom meter value, display only.</summary>
        public const byte SyncAcidVenomLevel = 46;
        /// <summary>Victim client → server: a server-owned hostile projectile died on my machine right after hitting me. Vanilla only
        /// broadcasts a kill from the owner, so without this the server and other players keep it flying. tsorcGlobalProjectile.</summary>
        public const byte RequestKillHitProjectile = 47;
        /// <summary>Client asks the server to open a pattern-authored soul skull and spawn its fixed reward.</summary>
        public const byte OpenSoulRewardSkull = 48;
        /// <summary>Victim client → server: a Darkroot Sentry vine hit me (latch) or I attacked while it holds me (strike).
        /// Payload: action byte (DarkrootVine.RequestLatch / RequestStrike), projectile owner byte, identity short.</summary>
        public const byte DarkrootVineRequest = 49;
        /// <summary>The bitten client reports contact. The Drake validates the bite sequence and selects the hold.</summary>
        public const byte ReportDrakeGrabBite = 50;
        /// <summary>Server to clients: a cutscene started or stopped (Systems/CutsceneSystem.cs).</summary>
        public const byte CutsceneSync = 51;
        /// <summary>A player's Ornstein Static count changed, so others can draw its sparks.</summary>
        public const byte SyncOrnsteinStatic = 52;
        /// <summary>Client to server: this player used the Ember of the First Dawn.</summary>
        public const byte UseEmberOfTheFirstDawn = 53;
        /// <summary>Client to server: summoner class eligibility for hostile Soul Mimic rituals.</summary>
        public const byte SyncMirrorSummonerClass = 54;
        /// <summary>Victim client to server: latch a server-owned enemy whip that hit this player.</summary>
        public const byte RequestEnemyWhipLatch = 55;
        /// <summary>Server to clients: play a scripted event's NPC materialization dust burst at the spawn footprint.</summary>
        public const byte EventMaterializationBurst = 56;

        public const byte SyncElectrocuteVars = 57;
        /// <summary>Server to clients: Ruins of Artorias sewer drain progress (Systems/ArtoriasSewerDrain.cs). Payload: action byte,
        /// row short, amount-or-finished byte.</summary>
        public const byte ArtoriasSewerDrainSync = 58;
        /// <summary>Client asks the server to open a 2x2 EmberVessel pickup and spawn its Pale or Radiant Ember.</summary>
        public const byte OpenEmberVessel = 59;
        /// <summary>Victim client reports an Ichor Vessel contact; the server validates and consumes it.</summary>
        public const byte ReportLichVesselHit = 60;
    }

    //config moved to separate file

    public class TilePlaceCode : GlobalItem
    {

        public override bool CanUseItem(Item item, Player player)
        {
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                if (item.createWall > 0)
                {
                    return false; //prevent placing walls
                }
                if (item.createTile > -1)
                {

                    if (tsorcRevamp.PlaceAllowed.Contains(item.createTile))
                    {
                        return true; //allow placing tiles in PlaceAllowed
                    }

                    else if (tsorcRevamp.CrossModTiles.Contains(item.createTile))
                    {
                        return true; //allow placing certain tiles from other mods
                    }

                    else if (tsorcRevamp.PlaceAllowedModTiles.Contains(item.createTile))
                    {
                        return true; //allow placing certain tiles from this mod
                    }

                    else return false; //disallow using item if it places other tiles
                }
                return true; //allow using items if they do not create tiles
            }
            return base.CanUseItem(item, player); //use default value
        }
    }

    public class TileKillCode : GlobalTile
    {
        private static bool IsThicknessNeighbor(int x, int y)
        {
            Tile tile = Main.tile[x, y];
            // Furniture and soapstones do not make a one-tile-thick terrain wall thicker.
            return tile.HasTile && Main.tileSolid[tile.TileType]
                && !Main.tileSolidTop[tile.TileType] && !Main.tileFrameImportant[tile.TileType]
                && !tsorcRevamp.IgnoredTiles.Contains(tile.TileType);
        }

        public override bool CanKillTile(int x, int y, int type, ref bool blockDamaged)
        {
            if (tsorcRevamp.ActuationBypassActive)
            {
                return true;
            }

            if (!WorldGen.InWorld(x, y, 1))
            {
                return false;
            }

            if (Main.tile[x, y - 1].HasTile && Main.tile[x, y - 1].TileType == ModContent.TileType<Tiles.BonfireCheckpoint>())
            {
                return false;
            }

            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {

                if (Main.tile[x, y - 1].HasTile && Main.tile[x, y - 1].TileType == TileID.Statues)
                {
                    return false;
                }

                bool right = !IsThicknessNeighbor(x + 1, y);
                bool left = !IsThicknessNeighbor(x - 1, y);
                bool above = !IsThicknessNeighbor(x, y - 1);
                bool below = !IsThicknessNeighbor(x, y + 1);
                if (x < 10 || x > Main.maxTilesX - 10)
                {//sanity
                    return false;
                }
                else if (y < 10 || y > Main.maxTilesY - 10)
                {//sanity 
                    return false;
                }
                else if (Main.tile[x, y] == null)
                {//sanity
                    return false;
                }
                else if (tsorcRevamp.KillAllowed.Contains(type))
                {//always allow KillAllowed
                    return true;
                }
                else if (tsorcRevamp.CrossModTiles.Contains(type))
                {//allow breaking placeable modded tiles from other mods
                    return true;
                }
                else if (tsorcRevamp.PlaceAllowedModTiles.Contains(type))
                {//allow breaking placeable modded tiles
                    return true;
                }
                else if (tsorcRevamp.Unbreakable.Contains(type))
                {//always disallow Unbreakable	
                    return false;
                }
                else if (right && left)
                {//if a tile has no neighboring tiles horizontally, allow breaking
                    return true;
                }
                else if (below && above)
                {//if a tile has no neighboring tiles vertically, allow breaking
                    return true;
                }
                else return false; //disallow breaking tiles otherwise
            }

            return base.CanKillTile(x, y, type, ref blockDamaged); //use default value
        }

        public override bool CanExplode(int x, int y, int type)
        {

            if (!WorldGen.InWorld(x, y, 1))
            {
                return false;
            }

            if (Main.tile[x, y - 1].HasTile && Main.tile[x, y - 1].TileType == ModContent.TileType<Tiles.BonfireCheckpoint>())
            {
                return false;
            }

            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                if (Main.tile[x, y - 1].HasTile && Main.tile[x, y - 1].TileType == TileID.Statues)
                {
                    return false;
                }
                bool right = !IsThicknessNeighbor(x + 1, y);
                bool left = !IsThicknessNeighbor(x - 1, y);
                bool above = !IsThicknessNeighbor(x, y - 1);
                bool below = !IsThicknessNeighbor(x, y + 1);
                bool CanDestroy = false;
                if (type == TileID.Ebonsand || type == TileID.Amethyst || type == TileID.ShadowOrbs)
                { //shadow temple / corruption chasm stuff that gets blown up
                    CanDestroy = true;
                }

                //check cankilltiles stuff
                if ((right && left) || (above && below) || tsorcRevamp.KillAllowed.Contains(type) || (x < 10 || x > Main.maxTilesX - 10) || (y < 10 || y > Main.maxTilesY - 10) || (!Main.tile[x, y].HasTile))
                {
                    CanDestroy = true;
                }
                if (Main.tileDungeon[Main.tile[x, y].TileType]
                    || type == TileID.Silver
                    || type == TileID.Cobalt
                    || type == TileID.Mythril
                    || type == TileID.Adamantite
                    || (tsorcRevamp.Unbreakable.Contains(type))
                )
                {
                    CanDestroy = false;
                }
                if (!Main.hardMode && type == TileID.Hellstone)
                {
                    CanDestroy = false;
                }
                return CanDestroy;
            }



            else return base.CanExplode(x, y, type);


        }

        public override bool Slope(int i, int j, int type)
        {
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                return false;
            }
            else return base.Slope(i, j, type);
        }
    }

    public class WallKillCode : GlobalWall
    {
        public override void KillWall(int i, int j, int type, ref bool fail)
        {
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                fail = true;
            }
        }
        public override bool CanExplode(int i, int j, int type)
        {
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                return false;
            }
            return base.CanExplode(i, j, type);
        }
    }
    public class MiscGlobalTile : GlobalTile
    {

        bool vortexNotif = false;
        bool nebulaNotif = false;
        bool stardustNotif = false;
        bool solarNotif = false;

        public override void NearbyEffects(int i, int j, int type, bool closer)
        {
            if (ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
            {
                Player player = Main.LocalPlayer;
                var pos = new Vector2(i + 0.5f, j); // the + .5f makes the effect reach from equal distance to left and right
                var distance = Math.Abs(Vector2.Distance(player.Center, (pos * 16)));

                if (Main.tile[i, j].TileType == TileID.LunarMonolith && distance <= 800f && !player.dead && Main.tile[i, j].TileFrameY > 54)
                { //frameY > 54 means enabled

                    int style = Main.tile[i, j].TileFrameX / 36;
                    switch (style)
                    {
                        case 0:
                            if (!NPC.AnyNPCs(NPCID.LunarTowerVortex) && !NPC.downedTowerVortex)
                            {
                                if (tsorcRevampWorld.SuperHardMode)
                                {
                                    if (Main.netMode == NetmodeID.MultiplayerClient)
                                    {
                                        ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                                        packet.Write(tsorcPacketID.SpawnNPCLunarTowerVortex);
                                        Vector2 location = new Vector2((i * 16) + 8, (j * 16) - 64);
                                        packet.WriteVector2(location);
                                        packet.Send();
                                    }
                                    else
                                    {
                                        int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (i * 16) + 8, (j * 16) - 64, NPCID.LunarTowerVortex, 1);
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                                        NPC.TowerActiveVortex = true;
                                        NPC.ShieldStrengthTowerVortex = NPC.ShieldStrengthTowerMax;
                                        NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                                    }
                                }
                                else
                                {
                                    if (!vortexNotif)
                                    {
                                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.MonolithLocked"), Color.Teal);
                                        vortexNotif = true;
                                    }
                                }
                            }
                            break;

                        case 1:
                            if (!NPC.AnyNPCs(NPCID.LunarTowerNebula) && !NPC.downedTowerNebula)
                            {
                                if (tsorcRevampWorld.SuperHardMode)
                                {
                                    if (Main.netMode == NetmodeID.MultiplayerClient)
                                    {
                                        ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                                        packet.Write(tsorcPacketID.SpawnNPCLunarTowerNebula);
                                        Vector2 location = new Vector2((i * 16) + 8, (j * 16) - 64);
                                        packet.WriteVector2(location);
                                        packet.Send();
                                    }
                                    else
                                    {
                                        int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (i * 16) + 8, (j * 16) - 64, NPCID.LunarTowerNebula, 1);
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                                        NPC.TowerActiveNebula = true;
                                        NPC.ShieldStrengthTowerNebula = NPC.ShieldStrengthTowerMax;
                                        NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                                    }
                                }
                                else
                                {
                                    if (!nebulaNotif)
                                    {
                                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.MonolithLocked"), Color.Pink);
                                        nebulaNotif = true;
                                    }
                                }
                            }
                            break;

                        case 2:
                            if (!NPC.AnyNPCs(NPCID.LunarTowerStardust) && !NPC.downedTowerStardust)
                            {
                                if (tsorcRevampWorld.SuperHardMode)
                                {
                                    if (Main.netMode == NetmodeID.MultiplayerClient)
                                    {
                                        ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                                        packet.Write(tsorcPacketID.SpawnNPCLunarTowerStardust);
                                        Vector2 location = new Vector2((i * 16) + 8, (j * 16) - 64);
                                        packet.WriteVector2(location);
                                        packet.Send();
                                    }
                                    else
                                    {
                                        int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (i * 16) + 8, (j * 16) - 64, NPCID.LunarTowerStardust, 1);
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                                        NPC.TowerActiveStardust = true;
                                        NPC.ShieldStrengthTowerStardust = NPC.ShieldStrengthTowerMax;
                                        NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                                    }
                                }
                                else
                                {
                                    if (!stardustNotif)
                                    {
                                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.MonolithLocked"), Color.Cyan);
                                        stardustNotif = true;
                                    }
                                }
                            }
                            break;

                        case 3:
                            if (!NPC.AnyNPCs(NPCID.LunarTowerSolar) && !NPC.downedTowerSolar)
                            {
                                if (tsorcRevampWorld.SuperHardMode)
                                {
                                    if (Main.netMode == NetmodeID.MultiplayerClient)
                                    {
                                        ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                                        packet.Write(tsorcPacketID.SpawnNPCLunarTowerSolar);
                                        Vector2 location = new Vector2((i * 16) + 8, (j * 16) - 64);
                                        packet.WriteVector2(location);
                                        packet.Send();
                                    }
                                    else
                                    {
                                        int p = NPC.NewNPC(new EntitySource_Misc("¯\\_(ツ)_/¯"), (i * 16) + 8, (j * 16) - 64, NPCID.LunarTowerSolar, 1);
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, p);
                                        NPC.TowerActiveSolar = true;
                                        NPC.ShieldStrengthTowerSolar = NPC.ShieldStrengthTowerMax;
                                        NetMessage.SendData(MessageID.UpdateTowerShieldStrengths);
                                    }
                                }
                                else
                                {
                                    if (!solarNotif)
                                    {
                                        UsefulFunctions.BroadcastText(LangUtils.GetTextValue("World.MonolithLocked"), Color.OrangeRed);
                                        solarNotif = true;
                                    }
                                }
                            }
                            break;
                    }
                }
            }

            base.NearbyEffects(i, j, type, closer);
        }
    }

    //tConfig played nice with partially transparent textures, tModloader doesn't. This class helps fix that
    //Handles premultiplication, allowing textures with alpha transparency to be displayed correctly
    //To add a texture, add an enum for it under TransparentTextureType, and a KeyValuePair for it in the TransparentTextures dictionary like the others below
    //You can then get your premultiplied Texture2D from it wherever it's needed via TransparentTextureHandler.TransparentTextures[TransparentTextureHandler.TransparentTextureType.(YourEnum)]; 
    public static class TransparentTextureHandler
    {
        public static Dictionary<TransparentTextureType, Texture2D> TransparentTextures;
        public enum TransparentTextureType
        {
            PhasedMatterBlast,
            AntiGravityBlast,
            EnemyPlasmaOrb,
            ManaShield,
            CrazedOrb,
            MasterBuster,
            HighCaliberRound,
            AntiMaterialRound,
            GlaiveBeam,
            GlaiveBeamItemGlowmask,
            GlaiveBeamHeldGlowmask,
            GenericLaser,
            GenericLaserTargeting,
            DarkLaser,
            DarkLaserTargeting,
            PulsarGlowmask,
            GWPulsarGlowmask,
            PolarisGlowmask,
            ToxicCatalyzerGlowmask,
            VirulentCatalyzerGlowmask,
            BiohazardGlowmask,
            HealingElixirGlowmask,
            ShatteredMoonlightGlowmask,
            VenomBladeGlowmask,
            GreySlashGlowmask,
            DarkDivineSpark,
            UltimaWeapon,
            UltimaWeaponGlowmask,
            DarkUltimaWeapon,
            DarkUltimaWeaponGlowmask,
            ReflectionShift,
            PhazonRound,
            MoonlightGreatsword,
            MoonlightGreatswordGlowmask,
            EstusFlask,
            CeruleanFlask,
            ElfinArrow,
            ElfinTargeting,
            HumanityPhantom,
            BarbarousThornBladeGlowmask,
            RedLaser,
            RedLaserTransparent,
            LightrifleFire,
            Lightning,
            RedLightning,
            BulletHellLaser,
            HeavenPiercerGlowmask,
            SoapstoneMessage,
            CrystalRay,
            SeveringDuskGlowmask,
            Pinwheel,
            PinwheelFireglow,
            ConsecratedLightTransparent,
            RunePrison,
            SpiritRushVisual,
        }

        //All textures with transparency will have to get run through this function to get premultiplied
        public static void TransparentTextureFix()
        {
            //Generates the dictionary of textures
            TransparentTextures = new Dictionary<TransparentTextureType, Texture2D>()
            {
                {TransparentTextureType.PhasedMatterBlast, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(PhasedMatterBlast)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.AntiGravityBlast, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(AntiGravityBlast)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.EnemyPlasmaOrb, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemyPlasmaOrb)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ManaShield, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ManaShieldSprite)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.CrazedOrb, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(CrazedOrb)), AssetRequestMode.ImmediateLoad)}, 
                {TransparentTextureType.MasterBuster, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(MasterBuster)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.HighCaliberRound, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(HighCaliberRound)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.AntiMaterialRound, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(AntiMaterialRound)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GlaiveBeam, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GlaiveBeamLaser)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GlaiveBeamItemGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GlaiveBeam)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GlaiveBeamHeldGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GlaiveBeam)) + "Held_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GenericLaser, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GenericLaser)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GenericLaserTargeting, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GenericLaser)) + "Targeting", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.DarkLaser, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DarkLaser)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.DarkLaserTargeting, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DarkLaser)) + "Targeting", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.PulsarGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Pulsar)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GWPulsarGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GWPulsar)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.PolarisGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Polaris)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ToxicCatalyzerGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ToxicCatalyzer)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.VirulentCatalyzerGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(VirulentCatalyzer)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.BiohazardGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Biohazard)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.HealingElixirGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(HealingElixir)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.DarkDivineSpark, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DarkDivineSpark)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ShatteredMoonlightGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ShatteredMoonlightProjectile)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.VenomBladeGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(VenomBlade)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.GreySlashGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GreySlash)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.UltimaWeapon, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(UltimaWeapon)) + "Transparent", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.UltimaWeaponGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(UltimaWeapon)) + "Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.DarkUltimaWeapon, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DarkUltimaWeapon)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.DarkUltimaWeaponGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DarkUltimaWeapon)) + "Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ReflectionShift, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ReflectionShift)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.PhazonRound, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(PhazonRound)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.MoonlightGreatsword, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(MoonlightGreatsword)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.MoonlightGreatswordGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(MoonlightGreatsword)) + "_Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.EstusFlask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EstusDrinkSprite)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.CeruleanFlask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(CeruleanDrinkSprite)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ElfinArrow, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ElfinArrow)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.ElfinTargeting, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ElfinTargeting)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.HumanityPhantom, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(HumanityPhantom)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.BarbarousThornBladeGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(BarbarousThornBlade)) + "_Glow", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.RedLaser, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(RedLaserBeam)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.RedLaserTransparent, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemyRedLaser)), AssetRequestMode.ImmediateLoad)}, //A transparent and non-transparent version of this exists because the current focused energy beam laser projectile stacks a lot of beam midsections on top of each other, which fucks up transparency
                {TransparentTextureType.ConsecratedLightTransparent, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemyConsecratedLight)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.LightrifleFire, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(LightrifleFire)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.Lightning, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemyLightningStrike)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.RedLightning, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(RedLightning)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.BulletHellLaser, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(BulletHellLaser)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.HeavenPiercerGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(HeavenPiercer)) + "Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.SoapstoneMessage, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(SoapstoneMessage)) + "_1", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.CrystalRay, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(CrystalRay)) + "Trail", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.SeveringDuskGlowmask, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(SeveringDusk)) + "Glowmask", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.Pinwheel, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Pinwheel)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.PinwheelFireglow, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Pinwheel)) + "_Fireglow", AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.RunePrison, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(RunePrison)), AssetRequestMode.ImmediateLoad)},
                {TransparentTextureType.SpiritRushVisual, (Texture2D)ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(SpiritRushVisual)), AssetRequestMode.ImmediateLoad)},

            };


            //Runs each entry through the XNA's premultiplication function
            foreach (Texture2D textureEntry in TransparentTextures.Values)
            {
                Color[] buffer = new Color[textureEntry.Width * textureEntry.Height];
                textureEntry.GetData(buffer);
                for (int j = 0; j < buffer.Length; j++)
                {
                    buffer[j] = Color.FromNonPremultiplied(buffer[j].R, buffer[j].G, buffer[j].B, buffer[j].A);
                }
                textureEntry.SetData(buffer);
            }
        }
    };

}
