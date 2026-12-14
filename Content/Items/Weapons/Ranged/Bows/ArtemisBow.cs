using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Ranged;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Weapons.Ranged.Bows
{
    public class ArtemisBow : ModItem
    {
        public const byte BracePerkLevel = 3;
        public const byte SweetspotPerkLevel = 4;
        public const byte PiercePerkLevel = 6;

        public const int BraceManaCost = 25;
        public const int BraceDefenseBonus = 15;
        public const int BraceChargeTicks = 84;
        public const float BraceDamageMult = 1.8f;
        public const int BraceArmorPenetration = 25;
        public const int SweetspotWindowTicks = 21;
        public const int SweetspotArmorPenetration = 25;
        public const int BonusPierceAtPlus6 = 1;

        public override LocalizedText Tooltip => base.Tooltip.WithFormatArgs(
            ChargedBowHeld.FullDrawDamageBonusPercent,
            ChargedBowHeld.FullDrawBonusPierce,
            ChargedBowHeld.QuickShotDamagePercent,
            ChargedBowHeld.QuickShotVelocityPercent,
            ChargedBowHeld.QuickShotStaminaCostPercent);

        public override void SetStaticDefaults()
        {
        }

        public override void SetDefaults()
        {
            Item.DamageType = DamageClass.Ranged;
            Item.shoot = ModContent.ProjectileType<ArtemisBowHeld>();
            Item.channel = true;
            Item.damage = 120;
            Item.crit = 10;
            Item.width = 14;
            Item.height = 28;
            Item.scale = 0.75f;
            Item.useTime = 60;
            Item.useAnimation = 60;
            Item.useStyle = ItemUseStyleID.Shoot;
            Item.noMelee = true;
            Item.noUseGraphic = true;
            Item.knockBack = 20f;
            Item.value = PriceByRarity.LightRed_4;
            Item.rare = ItemRarityID.LightRed;
            Item.UseSound = SoundID.Item7;
            Item.shootSpeed = 21f;
            Item.useAmmo = AmmoID.Arrow;
        }

        public override bool PreDrawInInventory(SpriteBatch spriteBatch, Vector2 position, Rectangle frame, Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            // Fit the bow along the slot diagonal. Shift the pivot toward the string to center the rotated tips.
            Texture2D texture = TextureAssets.Item[Type].Value;
            origin.X -= 7f;
            float iconScale = scale * 1.3f;

            spriteBatch.Draw(texture, position, frame, drawColor, -MathHelper.PiOver4, origin, iconScale, SpriteEffects.None, 0f);
            return false;
        }

        public override bool AltFunctionUse(Player player)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return false;
            }

            return WeaponReinforcement.GetDisplayedLevel(Item) >= BracePerkLevel;
        }

        public override bool CanUseItem(Player player)
        {
            if (player.ownedProjectileCounts[ModContent.ProjectileType<ArtemisBowBraceHeld>()] > 0)
            {
                return false;
            }

            if (player.altFunctionUse == 2)
            {
                if (!WeaponReinforcement.Enabled || WeaponReinforcement.GetDisplayedLevel(Item) < BracePerkLevel)
                {
                    return false;
                }

                bool grounded = player.velocity.Y == 0f || Collision.SolidCollision(player.BottomLeft, player.width, 6, true);
                if (!grounded || player.mount.Active || player.CCed)
                {
                    return false;
                }

                if (player.statMana < BraceManaCost)
                {
                    return false;
                }

                // Vanilla channel items require Left-Click (controlUseItem) to stay active and cancel Right-Click uses;
                // disable Item.channel for the Right-Click brace so Shoot() fires and ArtemisBowBraceHeld tracks Main.mouseRight.
                Item.channel = false;
                return base.CanUseItem(player);
            }

            Item.channel = true;
            return base.CanUseItem(player);
        }

        public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback)
        {
            if (Main.myPlayer != player.whoAmI)
            {
                return false;
            }

            if (player.altFunctionUse == 2 && WeaponReinforcement.Enabled && WeaponReinforcement.GetDisplayedLevel(Item) >= BracePerkLevel)
            {
                if (!player.CheckMana(BraceManaCost, pay: true))
                {
                    return false;
                }

                player.manaRegenDelay = (int)player.maxRegenDelay;
                Projectile.NewProjectile(
                    source,
                    position,
                    velocity,
                    ModContent.ProjectileType<ArtemisBowBraceHeld>(),
                    damage,
                    knockback,
                    player.whoAmI,
                    type);
                return false;
            }

            Projectile.NewProjectile(source, position, velocity, ModContent.ProjectileType<ArtemisBowHeld>(), damage, knockback, player.whoAmI, type);
            return false;
        }

        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();

            recipe.AddIngredient(ItemID.MoltenFury, 1);
            recipe.AddIngredient(ItemID.MythrilBar, 5);
            recipe.AddIngredient(ItemID.SoulofLight, 4);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 20000);
            recipe.AddTile(TileID.DemonAltar);

            recipe.Register();
        }
    }

    public class ArtemisBowPlayer : ModPlayer
    {
        public bool Bracing;

        public override void ResetEffects()
        {
            Bracing = false;
        }

        public override void PostUpdateEquips()
        {
            if (Bracing)
            {
                Player.statDefense += ArtemisBow.BraceDefenseBonus;
                Player.noKnockback = true;
            }
        }
    }
}
