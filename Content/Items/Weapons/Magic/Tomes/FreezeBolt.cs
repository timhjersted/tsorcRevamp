using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Weapons.Magic.Tomes
{
    class FreezeBolt : ModItem
    {
        public const byte Tier2PerkLevel = 4;
        public const byte Tier3PerkLevel = 6;
        public const float Tier2ShootSpeed = 10f;
        public const float Tier3ShootSpeed = 16f;

        private static Asset<Texture2D> tier2Texture;
        private static Asset<Texture2D> tier3Texture;

        public override void SetStaticDefaults()
        {
            // Tooltip.SetDefault("Casts a fast-moving bolt of ice");
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 32;
            Item.useStyle = ItemUseStyleID.Shoot;
            Item.useAnimation = 17;
            Item.useTime = 17;
            Item.damage = 28;
            Item.knockBack = 5;
            Item.autoReuse = true;
            Item.UseSound = SoundID.Item21;
            Item.rare = ItemRarityID.Orange;
            Item.shootSpeed = 7;
            Item.mana = 12;
            Item.value = PriceByRarity.Orange_3;
            Item.DamageType = DamageClass.Magic;
            Item.shoot = ModContent.ProjectileType<Projectiles.FreezeBolt>();
        }

        public override void ModifyShootStats(Player player, ref Vector2 position, ref Vector2 velocity, ref int type, ref int damage, ref float knockback)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return;
            }

            byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(Item);

            // Evolve into Frozen Tear III's ribbon bolt at +6, or Frozen Tear II's faster bolt at +4.
            if (displayedLevel >= Tier3PerkLevel)
            {
                type = ModContent.ProjectileType<Projectiles.FreezeBolt3>();
                velocity = velocity.SafeNormalize(Vector2.UnitX) * Tier3ShootSpeed;
            }
            else if (displayedLevel >= Tier2PerkLevel)
            {
                velocity = velocity.SafeNormalize(Vector2.UnitX) * Tier2ShootSpeed;
            }
        }

        private Texture2D GetEvolvedTexture()
        {
            if (!WeaponReinforcement.Enabled)
            {
                return null;
            }

            byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(Item);

            if (displayedLevel >= Tier3PerkLevel)
            {
                if (tier3Texture == null)
                {
                    tier3Texture = ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(FreezeBolt3)));
                }

                if (!tier3Texture.IsLoaded)
                {
                    return null;
                }

                return tier3Texture.Value;
            }

            if (displayedLevel >= Tier2PerkLevel)
            {
                if (tier2Texture == null)
                {
                    tier2Texture = ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(FreezeBolt2)));
                }

                if (!tier2Texture.IsLoaded)
                {
                    return null;
                }

                return tier2Texture.Value;
            }

            return null;
        }

        public override bool PreDrawInInventory(SpriteBatch spriteBatch, Vector2 position, Rectangle frame, Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            Texture2D evolvedTexture = GetEvolvedTexture();
            if (evolvedTexture == null)
            {
                return true;
            }

            Rectangle sourceRect = evolvedTexture.Bounds;
            Vector2 drawOrigin = sourceRect.Size() * 0.5f;
            Vector2 drawCenter = position + (frame.Size() * 0.5f - origin) * scale;
            spriteBatch.Draw(evolvedTexture, drawCenter, sourceRect, drawColor, 0f, drawOrigin, scale, SpriteEffects.None, 0f);
            return false;
        }

        public override bool PreDrawInWorld(SpriteBatch spriteBatch, Color lightColor, Color alphaColor, ref float rotation, ref float scale, int whoAmI)
        {
            Texture2D evolvedTexture = GetEvolvedTexture();
            if (evolvedTexture == null)
            {
                return true;
            }

            Rectangle sourceRect = evolvedTexture.Bounds;
            Vector2 drawOrigin = sourceRect.Size() * 0.5f;
            Vector2 drawPosition = Item.Center - Main.screenPosition;
            Color drawColor = Item.GetAlpha(lightColor);
            spriteBatch.Draw(evolvedTexture, drawPosition, sourceRect, drawColor, rotation, drawOrigin, scale, SpriteEffects.None, 0f);
            return false;
        }

        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ItemID.WaterBolt, 1);
            recipe.AddIngredient(ModContent.ItemType<EphemeralDust>(), 12);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 12000);
            recipe.AddTile(TileID.DemonAltar);

            recipe.Register();
        }
    }
}
