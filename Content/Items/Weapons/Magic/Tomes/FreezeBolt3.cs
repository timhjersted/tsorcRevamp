using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Weapons.Magic.Tomes
{
    class FreezeBolt3 : ModItem
    {

        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Freeze Bolt III");
            // Tooltip.SetDefault("Casts a super fast-moving bolt of ice");
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 32;
            Item.useStyle = ItemUseStyleID.Shoot;
            Item.useAnimation = 20;
            Item.useTime = 20;
            Item.damage = 235;
            Item.knockBack = 8;
            Item.autoReuse = true;
            Item.UseSound = SoundID.Item21;
            Item.rare = ItemRarityID.Purple;
            Item.shootSpeed = 16;
            Item.mana = 21;
            Item.value = PriceByRarity.Purple_11;
            Item.DamageType = DamageClass.Magic;
            Item.shoot = ModContent.ProjectileType<Projectiles.FreezeBolt3>();
        }

        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ModContent.ItemType<FreezeBolt2>(), 1);
            //recipe.AddIngredient(ModContent.ItemType<SoulOfAttraidies>(), 1);
            recipe.AddIngredient(ModContent.ItemType<BlueTitanite>(), 10);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 90000);
            recipe.AddTile(TileID.DemonAltar);
            // Superseded by reinforcing Frozen Tear to +6 when Weapon Reinforcement is enabled.
            recipe.AddCondition(new Condition("", () => !WeaponReinforcement.Enabled));

            recipe.Register();

            // The condition alone leaves the recipe visible in the Guide, which ignores conditions and only skips
            // disabled recipes. Configs load before AddRecipes, so this reads the toggle as the world will use it.
            if (WeaponReinforcement.Enabled)
            {
                recipe.DisableRecipe();
            }
        }
    }
}
