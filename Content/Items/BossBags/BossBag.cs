using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using tsorcRevamp.Content.Items.Accessories;
using tsorcRevamp.Content.Items.Accessories.Damage;
using tsorcRevamp.Content.Items.Accessories.Defensive;
using tsorcRevamp.Content.Items.Accessories.Defensive.CovenantOfArtorias;
using tsorcRevamp.Content.Items.Accessories.Defensive.Rings;
using tsorcRevamp.Content.Items.Accessories.Defensive.Rings.WolfRing;
using tsorcRevamp.Content.Items.Accessories.Defensive.Shields;
using tsorcRevamp.Content.Items.Accessories.Magic;
using tsorcRevamp.Content.Items.Accessories.Magic.Bands;
using tsorcRevamp.Content.Items.Accessories.Magic.DuskCrownRing;
using tsorcRevamp.Content.Items.Accessories.Melee;
using tsorcRevamp.Content.Items.Accessories.Mobility;
using tsorcRevamp.Content.Items.Accessories.Mobility.Wings;
using tsorcRevamp.Content.Items.Accessories.Other;
using tsorcRevamp.Content.Items.Accessories.Other.SilverSerpentRing;
using tsorcRevamp.Content.Items.Accessories.Ranged;
using tsorcRevamp.Content.Items.Accessories.Ranged.BlueTearstoneRing;
using tsorcRevamp.Content.Items.Accessories.Summon;
using tsorcRevamp.Content.Items.Armor;
using tsorcRevamp.Content.Items.BossItems;
using tsorcRevamp.Content.Items.HerosCrest;
using tsorcRevamp.Content.Items.Lore;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Items.Tools;
using tsorcRevamp.Content.Items.Vanity;
using tsorcRevamp.Content.Items.Weapons.Generic;
using tsorcRevamp.Content.Items.Weapons.Generic.LionheartGunblade;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.Content.Items.Weapons.Magic.Tomes;
using tsorcRevamp.Content.Items.Weapons.Magic.Wands;
using tsorcRevamp.Content.Items.Weapons.Melee.Shortswords;
using tsorcRevamp.Content.Items.Weapons.Melee.Spears;
using tsorcRevamp.Content.Items.Weapons.Melee.Spears.HiRyuuSpear;
using tsorcRevamp.Content.Items.Weapons.Melee.Spears.WingedSpear;
using tsorcRevamp.Content.Items.Weapons.Mixed;
using tsorcRevamp.Content.Items.Weapons.Mixed.DarkTrident;
using tsorcRevamp.Content.Items.Weapons.Summon.NullSpriteStaff;
using tsorcRevamp.Content.Items.Weapons.Summon.Whips;

namespace tsorcRevamp.Content.Items.BossBags
{
    public abstract class BossBag : ModItem
    {
        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Treasure Bag");
            ItemID.Sets.BossBag[Type] = true;
            // Tooltip.SetDefault("{$CommonItemTooltip.RightClickToOpen}");
        }

        public override void SetDefaults()
        {
            Item.maxStack = Item.CommonMaxStack;
            Item.consumable = true;
            Item.width = 24;
            Item.height = 24;
            Item.rare = ItemRarityID.Cyan;
            Item.expert = true;
        }

        public override bool CanRightClick()
        {
            return true;
        }

        public override bool PreDrawInInventory(SpriteBatch spriteBatch, Vector2 position, Rectangle frame, Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            Texture2D texture = (Texture2D)Terraria.GameContent.TextureAssets.Item[Item.type];
            for (int i = 0; i < 4; ++i)
            {
                Vector2 offsetPositon = Vector2.UnitY.RotatedBy(MathHelper.PiOver2 * i) * 3;
                spriteBatch.Draw(texture, position + offsetPositon, null, Main.DiscoColor, 0, origin, scale, SpriteEffects.None, 0);
            }

            return true;
        }

        public override bool PreDrawInWorld(SpriteBatch spriteBatch, Color lightColor, Color alphaColor, ref float rotation, ref float scale, int whoAmI)
        {
            //UsefulFunctions.DustRing(Item.Center, 32, DustID.ShadowbeamStaff);
            Texture2D texture = (Texture2D)Terraria.GameContent.TextureAssets.Item[Item.type];

            Lighting.AddLight(Item.Center, Main.DiscoColor.ToVector3());
            for (int i = 0; i < 4; ++i)
            {
                Vector2 offsetPositon = Vector2.UnitY.RotatedBy(((Main.GameUpdateCount % 300) / 30f) + MathHelper.PiOver2 * i) * 5;
                spriteBatch.Draw(texture, offsetPositon + new Vector2(Item.position.X - Main.screenPosition.X + Item.width * 0.5f, Item.position.Y - Main.screenPosition.Y + Item.height - texture.Height * 0.5f + 2f),
                new Rectangle(0, 0, texture.Width, texture.Height), Main.DiscoColor, rotation, texture.Size() * 0.5f, scale, SpriteEffects.None, 0);
            }

            return true;
        }
    }

    #region PreHardMode

    public class PinwheelBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<WingedSpearItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<WandOfFire2>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EstusRing>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MaskOfTheChild>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MaskOfTheMother>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MaskOfTheFather>()));

            //Other potential drops:
            // - Expert drop: Ring of Sacrifice from DS. Prevents drop of souls and deletion of souls in world once. Rather than breaking like in DS, it would have a 2 or 3 hour cooldown.
            // - Summoner body and legs armour to be paired with any mask, with each mask having a bonus. Child = whip speed/range, Mother = additional summon slot,
            //      Father = extra damage, etc. Armour set to look like pinwheel body.
            // - Pinwheel Clone summon. Summons mini pinwheel clones that shoot Pinwheel attacks.

        }
    }
    public class VesselOfSoulsBag : BossBag
    {
         public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            // Two Souls of the Vessel → one crafts the Soul Reliquary, one the Gravemaw Tome.
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfTheVessel>(), 1, 2, 2));

            // Match the Eye of Cthulhu bag's custom early-game kit. The shared bag registry supplies
            // the first-bag Stamina Vessel and Cursed-world Sublime Bone Dust below.
            itemLoot.Add(ItemDropRule.Common(ItemID.HermesBoots));
            itemLoot.Add(ItemDropRule.Common(ItemID.HerosHat));
            itemLoot.Add(ItemDropRule.Common(ItemID.HerosPants));
            itemLoot.Add(ItemDropRule.Common(ItemID.HerosShirt));
            itemLoot.Add(ItemDropRule.Common(ItemID.EoCShield));
        }
    }
    public class OolacileDemonBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DragonCrestShield>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BandOfCosmicPower>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PermanentShinePotion>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PermanentNightOwlPotion>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.CloudinaBalloon));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ShockwavePotion>(), 1, 3, 6));
        }
    }
    public class SlograBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BurningStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BloodbaneRing>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DarkTridentItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Summon.SunsetQuasar>()));
        }
    }
    public class GaibonBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BurningAura>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BloodbaneRing>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DarkTridentItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Summon.SunsetQuasar>()));
        }
    }
    public class JungleWyvernBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ChloranthyRing>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.Geode, 1, 4, 5));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EphemeralDust>(), 1, 4, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>()));
        }
    }
    public class AncestralSpiritBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ItemID.BoneHelm));
            itemLoot.Add(ItemDropRule.Common(ItemID.ChesterPetItem));
            itemLoot.Add(ItemDropRule.Common(ItemID.Eyebrella));
            itemLoot.Add(ItemDropRule.Common(ItemID.DontStarveShaderItem));
            itemLoot.Add(ItemDropRule.Common(ItemID.DizzyHat));
            itemLoot.Add(ItemDropRule.Common(ItemID.LucyTheAxe));
            itemLoot.Add(ItemDropRule.Common(ItemID.WeatherPain));
            itemLoot.Add(ItemDropRule.Common(ItemID.PewMaticHorn));
            itemLoot.Add(ItemDropRule.Common(ItemID.HoundiusShootius));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<AncestralSpiritMask>(), 7));
        }
    }
    public class AncientDemonBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PermanentSoulSiphonPotion>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrackedDragonStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EyeOfTheGods>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BarrierRing>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ShockwavePotion>(), 1, 2, 4));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<StrengthPotion>(), 1, 2, 4));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BattlefrontPotion>(), 1, 2, 4));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>()));
        }
    }
    #endregion

    #region Hardmode

    public class HeroOfLumeliaBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SilverSerpentRingItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Items.SoulCoin>(), 1, 100, 150));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Ammo.ArrowOfBard>(), 1, 15, 30));
            itemLoot.Add(ItemDropRule.Common(ItemID.WolfMountItem));
            itemLoot.Add(ItemDropRule.Common(ItemID.WaterWalkingBoots));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MagicBarrierScroll>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.ObsidianSkinPotion));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrimsonPotion>(), 1, 2, 5));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ShockwavePotion>(), 1, 2, 5));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GreaterRestorationPotion>(), 1, 2, 5)); 
            itemLoot.Add(ItemDropRule.Common(ItemID.LifeforcePotion, 1, 2, 5));

        }
    }
    public class GravelordNitoBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }

        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            // Same items Barrowlord Ossric drops directly outside Expert. Dark Souls come from the
            // shared bag registry (BossBagIDtoNPCID), paid once per player at his NPC.value.
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.Broadswords.OssricsGreatsword>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Pets.MiakodaFull>()));
        }
    }
    public class TheRageBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PhoenixSkull>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Summon.PhoenixEgg>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrestOfFire>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.CobaltDrill));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheRageMask>(), 7));
        }
    }
    public class TheSorrowBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GoldenHairpin>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrestOfWater>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.AdamantiteDrill));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheSorrowMask>(), 7));
        }
    }
    public class TheHunterBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EyeOfTheHunt>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrestOfEarth>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.Drax));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheHunterMask>(), 7));
        }
    }

    //TODO: Add a shader to make it glow in three colors
    public class TriadBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<AuraOfIlluminance>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrestOfSky>(), 1, 3, 3));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DamagedCrystal>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DamagedFlameNozzle>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DamagedLaser>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DamagedRemote>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.MechanicalWheelPiece));
            itemLoot.Add(ItemDropRule.Common(ItemID.HallowedBar, 1, 20, 35));
            itemLoot.Add(ItemDropRule.Common(ItemID.SoulofSight, 1, 25, 40));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheTriadMask>(), 7));
        }
    }
    public class TheMachineBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<IonicFury>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CrestOfSteel>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.TempleKey));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DamagedMechanicalScrap>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.MechanicalBatteryPiece));
            itemLoot.Add(ItemDropRule.Common(ItemID.HallowedBar, 1, 20, 35));
            itemLoot.Add(ItemDropRule.Common(ItemID.SoulofFright, 1, 25, 40));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheMachineMask>(), 7));
            itemLoot.Add(ItemDropRule.Common(ItemID.LargeRuby, 1, 2, 2));
        }
    }
    public class WyvernMageBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<LionheartGunbladeItem>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.AngelWings));
            itemLoot.Add(ItemDropRule.Common(ItemID.DemonWings));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GemBox>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<LampTome>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 2, 3));
        }
    }
    public class SerrisBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot) 	
        {
            //no expert-exclusive item yet
            itemLoot.Add(ItemDropRule.Common(ItemID.HarpyWings));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>(), 1, 1, 2));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DemonDrugPotion>(), 1, 3, 7));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ArmorDrugPotion>(), 1, 3, 7));
        }
    }
    public class DeathBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HerosCrestItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GreatMagicShieldScroll>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MagicBarrierScroll>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Laevateinn>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>(), 1, 3, 4));
        }
    }
    public class MindflayerIllusionBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            //won't get an expert-exclusive item, just a part of Attraidies
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MindflayerIllusionRelic>()));
        }
    }
    public class AttraidiesBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<AuraOfDecay>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BloomShards>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Summon.ShatteredReflection>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.Broadswords.SeveringDusk>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Ranged.Guns.PyroclasticFlow>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HeavenPiercer>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<TheEnd>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfAttraidies>(), 1, 15, 23));
        }
    }
    #endregion

    #region SuperHardMode
    public class KrakenBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DragoonHorn>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BarrowBlade>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<KrakenFlesh>(), 1, 4, 8));
        }
    }
    public class MarilithBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            //no expert-exclusive item yet
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.ForgottenRisingSun>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<FairyInABottle>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.SpectreGoggles));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<FieryScale>(), 1, 4, 8));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MarilithSoul>(), 1, 2, 2));
        }
    }
    public class LichBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.Broadswords.ForgottenGaiaSword>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<LichBone>(), 1, 4, 8));
        }
    }
    public class BlightBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            //no expert-exclusive item yet
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DivineSpark>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfBlight>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 2, 3));
        }
    }
    public class ChaosBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            //no expert-exclusive item yet
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Ranged.Bows.ElfinBow>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfChaos>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PurgingStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 2, 3));
        }
    }
    public class WyvernMageShadowBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<RingOfPower>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GhostWyvernSoul>(), 1, 8, 8));
        }
    }
    public class OolacileSorcererBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DuskCrownRingItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HealingElixir>(), 1, 10, 20));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PurgingStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>(), 1, 2, 4));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CursedSoul>(), 1, 8, 12));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfOccultist>(), 1, 4, 8));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
        }
    }
    public class ArtoriasBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<CovenantOfArtoriasItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<RingofArtorias>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<WolfRingItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfArtorias>(), 1, 6, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
        }
    }
    public class HellkiteBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DragonStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HellkiteStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HiRyuuSpearItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DragonEssence>(), 1, 16, 20));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulCoin>(), 1, 800, 900));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
        }
    }
    public class SeathBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<WingsOfSeath>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BlueTearstoneRing>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<PurgingStone>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<DragonEssence>(), 1, 5, 10));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BequeathedSoul>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
        }
    }
    public class WitchkingBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<MorgulBlade>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.Broadswords.WitchkingsSword>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<WitchkingMace>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<BewitchedTitanite>(), 1, 20, 30));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<HolyWarElixir>()));
        }
    }
    public class GreatSerpentBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }

        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Materials.Souls.GreatSerpentSoul>(), 1, 4, 4));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 3, 3));
        }
    }

    public class OolacileSerpentBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.SuperHardmodeRule, ModContent.ItemType<Weapons.Melee.Broadswords.AbyssalFang>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 2, 4));
        }
    }
    public class DarkCloudBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<ReflectionShift>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Melee.Broadswords.MoonlightGreatsword>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Weapons.Ranged.Bows.RadiantStrand>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SunderedMoon>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<NullSpriteStaffItem>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulCoin>(), 1, 2000, 2500));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<GuardianSoul>(), 1, 5, 10));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 3, 4));
        }
    }
    public class GwynBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            //no expert-exclusive item yet
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Epilogue>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EssenceOfTerraria>()));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<EmberOfTheFirstDawn>()));
            itemLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.CursedRule, ModContent.ItemType<DraxEX>()));
            itemLoot.Add(ItemDropRule.Common(ItemID.RodOfHarmony));
        }
    }
    public class SoulOfCinderBag : BossBag
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
        }
        public override void ModifyItemLoot(ItemLoot itemLoot)
        {
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<SoulOfCinder>(), 1, 3, 3));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>(), 1, 3, 6));
            itemLoot.Add(ItemDropRule.Common(ModContent.ItemType<Potions.HolyWarElixir>(), 1, 2, 4));
        }
    }
    #endregion

    /// <summary>Right-clicking with a boss bag in hand opens it. Vanilla only opens bags from an inventory slot.</summary>
    public class HeldBossBagPlayer : ModPlayer
    {
        // After the item check, because opening the last bag empties the slot that check is working on.
        public override void PostItemCheck()
        {
            // Only the holder's machine opens it. Vanilla syncs the spawned loot and the changed slot.
            if (Player.whoAmI != Main.myPlayer || !ItemID.Sets.BossBag[Player.HeldItem.type])
            {
                return;
            }

            // mouseRightRelease is true only on the first tick of a press, so one click opens one bag.
            bool rightClicked = Player.controlUseTile && Main.mouseRight && Main.mouseRightRelease;

            // Slot 58 is an item carried on the cursor, which right-click throws instead.
            bool carriedOnCursor = Player.selectedItem == 58;

            // noThrow is above 0 while the cursor is on a chest, door, sign or other tile that takes the click itself.
            bool clickBelongsElsewhere = Player.mouseInterface || Player.tileInteractionHappened || Player.noThrow > 0
                || Main.HoveringOverAnNPC || Main.SmartInteractShowingGenuine;

            if (!rightClicked || carriedOnCursor || clickBelongsElsewhere)
            {
                return;
            }

            // The same call the inventory makes, so loot, Dark Souls and the stack behave identically.
            ItemSlot.RightClick(Player.inventory, ItemSlot.Context.InventoryItem, Player.selectedItem);
        }
    }

    public class VanillaBossBag : GlobalItem
    {
        public static void GiveDarkSouls(int bossBagID, Player player)
        {
            tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();
            if (modPlayer.bagsOpened.Contains(bossBagID))
            {
                return;
            }
            NPC boss = new NPC();
            boss.SetDefaults(tsorcRevamp.BossBagIDtoNPCID[bossBagID]);
            float bossValue = boss.value;
            // Pin the Great Serpent PHM and SHM bags to their own soul values so opening a saved PHM bag
            // in SHM never pays out SHM souls (and vice versa).
            float expertValueScale = Main.expertMode ? 2.5f : 1f;
            if (bossBagID == ModContent.ItemType<GreatSerpentBag>())
            {
                bossValue = 100000f * expertValueScale;
            }
            else if (bossBagID == ModContent.ItemType<OolacileSerpentBag>())
            {
                bossValue = 350000f * expertValueScale;
            }

            float multiplier = player.GetModPlayer<DarkSoulPlayer>().SoulsMultiplier();
            player.QuickSpawnItem(player.GetSource_Loot(), ModContent.ItemType<DarkSoulItem>(), (int)(multiplier * bossValue));
            modPlayer.bagsOpened.Add(bossBagID);
        }

        public override void RightClick(Item item, Player player)
        {
            // check if an item is a Treasure Bag
            if (!tsorcRevamp.BossBagIDtoNPCID.ContainsKey(item.type))
            {
                return;
            }
            GiveDarkSouls(item.type, player);
        }

        public override void ModifyItemLoot(Item item, ItemLoot loot)
        {
            // check if an item is a Treasure Bag
            if (!tsorcRevamp.BossBagIDtoNPCID.ContainsKey(item.type))
            {
                return;
            }

            int itemID = item.type;

            // The Eye of Cthulhu's bag is intentionally a Dark-Souls-only reward. Its once-per-player
            // Dark Soul grant is handled by RightClick above; remove every rolled vanilla/custom entry.
            if (itemID == ItemID.EyeOfCthulhuBossBag)
            {
                loot.Get().Clear();
                return;
            }

            // take into account blocked items
            if (tsorcRevamp.RemovedBossBagLoot.ContainsKey(itemID))
            {
                List<IItemDropRule> dropRules = loot.Get();
                foreach (var rule in dropRules)
                {
                    List<int> ruleItems = new List<int>() { };
                    if (rule is CommonDrop)
                    {
                        ruleItems.Add(((CommonDrop)rule).itemId);
                    }
                    else if (rule is DropOneByOne)
                    {
                        ruleItems.Add(((DropOneByOne)rule).itemId);
                    }
                    else if (rule is OneFromOptionsDropRule)
                    {
                        foreach (var dropId in ((OneFromOptionsDropRule)rule).dropIds)
                        {
                            ruleItems.Add(dropId);
                        }
                    }
                    else if (rule is OneFromOptionsNotScaledWithLuckDropRule)
                    {
                        foreach (var dropId in ((OneFromOptionsNotScaledWithLuckDropRule)rule).dropIds)
                        {
                            ruleItems.Add(dropId);
                        }
                    }
                    else
                    {
                        continue;
                    }

                    foreach (var itemToRemove in tsorcRevamp.RemovedBossBagLoot[itemID])
                    {
                        if (ruleItems.Contains(itemToRemove))
                        {
                            loot.Remove(rule);
                            continue;
                        }
                    }
                }
            }

            // add needed extras to Treasure Bags
            tsorcRevamp.BossExtras assignedExtras = tsorcRevamp.AssignedBossExtras[itemID];
            foreach (var it in tsorcRevamp.BossExtrasDescription)
            {
                if ((assignedExtras & it.Key) != 0)
                {
                    loot.Add(ItemDropRule.ByCondition(it.Value.Condition, it.Value.ID));
                }
            }

            // One Potion of Return from each Hardmode boss's first bag only (FirstBagRule, same as the Stamina Vessel):
            // the Curse disables the Magic Mirror in Hardmode for Souls-mode characters.
            if (tsorcRevamp.HardmodeBossBags.Contains(itemID))
            {
                loot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.FirstBagRule, ItemID.PotionOfReturn));
            }

            // add other extra items to Treasure Bags
            if (tsorcRevamp.AddedBossBagLoot.ContainsKey(itemID))
            {
                foreach (var dropRule in tsorcRevamp.AddedBossBagLoot[itemID])
                {
                    loot.Add(dropRule);
                }
            }
        }
    }
}
