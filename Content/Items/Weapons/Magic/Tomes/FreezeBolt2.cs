using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Weapons.Magic.Tomes
{
    class FreezeBolt2 : ModItem
    {
        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Freeze Bolt II");
            // Tooltip.SetDefault("Casts a fast-moving bolt of ice");
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 32;
            Item.useStyle = ItemUseStyleID.Shoot;
            Item.useAnimation = 17;
            Item.useTime = 17;
            Item.damage = 58;
            Item.knockBack = 5;
            Item.autoReuse = true;
            Item.scale = 1;
            Item.UseSound = SoundID.Item21;
            Item.rare = ItemRarityID.Pink;
            Item.shootSpeed = 9;
            Item.mana = 12;
            Item.value = PriceByRarity.Pink_5;
            Item.DamageType = DamageClass.Magic;
            Item.shoot = ModContent.ProjectileType<Projectiles.FreezeBolt>();
        }
        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ModContent.ItemType<FreezeBolt>());
            recipe.AddIngredient(ItemID.FallenStar, 6);
            recipe.AddIngredient(ItemID.SoulofMight, 1);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 60000);
            recipe.AddTile(TileID.DemonAltar);
            // Superseded by reinforcing Frozen Tear to +4 when Weapon Reinforcement is enabled.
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
