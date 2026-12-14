using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Projectiles;

namespace tsorcRevamp.Content.Items.Weapons.Ranged.Bows
{
    public class SagittariusBow : ModItem
    {
        public const int VaultManaCost = 20;
        public const int VaultStaminaCost = 30;
        public const int VaultIFrames = 18;
        public const int VaultCooldownTicks = 40;
        public const int AirHangMaxTicks = 55;

        // Reinforcement perks: mid-air hold shots allowed before landing refills them (1 below +6).
        public const byte SecondAirHangPerkLevel = 6;
        public const byte ThirdAirHangPerkLevel = 7;
        public const int AirHangsAtPlus6 = 2;
        public const int AirHangsAtPlus7 = 3;

        // Fully drawn shots loosed in mid-air deal this much more damage. Bench 2026-12-01: air play landed ~73% of
        // ground-spam DPS (k 3.3 vs 4.5 per base damage), so +35% makes both styles even.
        public const int AerialFullDrawDamageBonusPercent = 35;
        private const float VaultUpSpeed = 10.8f;
        private const float VaultHorizontalSpeed = 7.5f;

        public override LocalizedText Tooltip => base.Tooltip.WithFormatArgs(
            ChargedBowHeld.FullDrawDamageBonusPercent,
            ChargedBowHeld.FullDrawBonusPierce,
            ChargedBowHeld.QuickShotDamagePercent,
            ChargedBowHeld.QuickShotVelocityPercent,
            SagittariusBowHeld.SagittariusQuickShotStaminaCostPercent,
            VaultManaCost,
            VaultStaminaCost,
            VaultIFrames,
            AerialFullDrawDamageBonusPercent);

        public override void SetStaticDefaults()
        {
            // Tooltip localized in Localization/*.hjson
        }

        public override void SetDefaults()
        {
            Item.DamageType = DamageClass.Ranged;
            Item.shoot = ModContent.ProjectileType<Projectiles.SagittariusBowHeld>();
            Item.channel = true;
            Item.damage = 180;
            Item.crit = 14;
            Item.width = 14;
            Item.height = 28;
            Item.scale = 0.75f;
            Item.useTime = 50;
            Item.useAnimation = 50;
            Item.useStyle = ItemUseStyleID.Shoot;
            Item.noMelee = true;
            Item.noUseGraphic = true;
            Item.knockBack = 8f;
            Item.value = PriceByRarity.Purple_11;
            Item.rare = ItemRarityID.Purple;
            Item.UseSound = SoundID.Item7;
            Item.shootSpeed = 22f;
            Item.useAmmo = AmmoID.Arrow;
        }

        public override bool PreDrawInInventory(SpriteBatch spriteBatch, Vector2 position, Rectangle frame, Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            // Fit the bow along the slot diagonal. Shift the pivot toward the string to center the rotated tips.
            Texture2D texture = TextureAssets.Item[Type].Value;
            origin.X -= 15f;
            float iconScale = scale * 1.6f;

            spriteBatch.Draw(texture, position, frame, drawColor, -MathHelper.PiOver4, origin, iconScale, SpriteEffects.None, 0f);
            return false;
        }

        public override bool AltFunctionUse(Player player)
        {
            return true;
        }

        public override bool CanUseItem(Player player)
        {
            if (player.altFunctionUse != 2)
            {
                return base.CanUseItem(player);
            }

            if (player.whoAmI != Main.myPlayer)
            {
                return false;
            }

            SagittariusBowPlayer bowPlayer = player.GetModPlayer<SagittariusBowPlayer>();
            if (bowPlayer.VaultCooldown > 0 || player.mount.Active || player.CCed)
            {
                return false;
            }

            tsorcRevampStaminaPlayer staminaPlayer = player.GetModPlayer<tsorcRevampStaminaPlayer>();
            if (staminaPlayer.staminaResourceCurrent < VaultStaminaCost)
            {
                return false;
            }

            if (!player.CheckMana(VaultManaCost, pay: true))
            {
                return false;
            }

            staminaPlayer.staminaResourceCurrent -= VaultStaminaCost;
            player.manaRegenDelay = (int)player.maxRegenDelay;
            player.SetImmuneTimeForAllTypes(VaultIFrames);
            player.RemoveAllGrapplingHooks();
            player.fallStart = (int)(player.position.Y / 16f);

            // Vault toward horizontal movement input if pressed, otherwise leap away from the cursor like an acrobatic evade.
            int lateralDir = 0;
            if (player.controlRight && !player.controlLeft)
            {
                lateralDir = 1;
            }
            else if (player.controlLeft && !player.controlRight)
            {
                lateralDir = -1;
            }
            else if (Main.MouseWorld.X != player.Center.X)
            {
                lateralDir = -Math.Sign(Main.MouseWorld.X - player.Center.X);
            }
            else
            {
                lateralDir = -player.direction;
            }

            player.velocity.X = lateralDir * VaultHorizontalSpeed;
            player.velocity.Y = -VaultUpSpeed;

            // Vaulting refreshes every aerial hang so Left-Click immediately locks into a mid-air trick shot.
            bowPlayer.AirHangsUsed = 0;
            bowPlayer.VaultCooldown = VaultCooldownTicks;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item66 with { Volume = 0.65f, Pitch = 0.35f }, player.Center);

                for (int i = 0; i < 14; i++)
                {
                    int dustType = DustID.DungeonSpirit;
                    if (i % 3 == 0)
                    {
                        dustType = DustID.GoldFlame;
                    }

                    Vector2 dustVel = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), Main.rand.NextFloat(0.6f, 3.4f));
                    Dust mote = Dust.NewDustPerfect(
                        player.Bottom + new Vector2(Main.rand.NextFloat(-14f, 14f), -4f),
                        dustType,
                        dustVel,
                        40,
                        default,
                        Main.rand.NextFloat(0.95f, 1.35f));
                    mote.noGravity = true;
                }
            }

            return false;
        }

        public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback)
        {
            if (Main.myPlayer == player.whoAmI)
            {
                Projectile.NewProjectile(source, position, velocity, ModContent.ProjectileType<Projectiles.SagittariusBowHeld>(), damage, knockback, player.whoAmI, type);
            }

            return false;
        }

        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ModContent.ItemType<BlueTitanite>(), 8);
            recipe.AddIngredient(ItemID.SoulofFlight, 10);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 75000);
            recipe.AddTile(TileID.DemonAltar);

            recipe.Register();
        }
    }

    public class SagittariusBowPlayer : ModPlayer
    {
        // Mid-air hold shots spent since last touching the ground; SagittariusBowHeld compares it to the level's allowance.
        public int AirHangsUsed;
        public int VaultCooldown;

        public override void PostUpdate()
        {
            if (VaultCooldown > 0)
            {
                VaultCooldown--;
            }

            bool grounded = Player.velocity.Y == 0f || Collision.SolidCollision(Player.BottomLeft, Player.width, 6, true);
            if (grounded)
            {
                AirHangsUsed = 0;
            }
        }

        public override void OnRespawn()
        {
            AirHangsUsed = 0;
            VaultCooldown = 0;
        }
    }
}
