using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Items.Materials.Titanite;
using tsorcRevamp.Content.Projectiles.Melee.Spears;

namespace tsorcRevamp.Content.Items.Weapons.Melee.Spears.CelestialLance
{
    public class CelestialLanceItem : ModdedSpearItem
    {
        public override int ProjectileID => ModContent.ProjectileType<CelestialLanceProj>();
        public override int Width => 44;
        public override int Height => 44;
        public override int BaseDmg => 300;
        public override int BaseCritChance => 6;
        public override float BaseKnockback => 10;
        public override int UseAnimationTime => 26;
        public override int UseTime => 26;
        public override int Rarity => ModContent.RarityType<OrangeRed>();
        public override int Value => PriceByRarity.fromItem(Item);
        public override SoundStyle UseSoundID => SoundID.Item71;

        public override bool? UseItem(Player player)
        {
            base.UseItem(player);

            if (Main.myPlayer != player.whoAmI) return null;

            int type = global::Terraria.ID.ProjectileID.StarVeilStar;
            int damage = (int)player.GetTotalDamage(DamageClass.Melee).ApplyTo(Item.damage);

            Projectile.NewProjectileDirect(
                Item.GetSource_FromThis(),
                player.Center,
                player.DirectionTo(Main.MouseWorld) * 20f,
                type,
                damage,
                Item.knockBack / 3,
                player.whoAmI,
                0,
                0,
                (int)player.GetTotalCritChance(DamageClass.Melee) + Item.crit
            );
            return null;
        }

        public override void AddRecipes()
        {
            Recipe recipe = CreateRecipe();
            recipe.AddIngredient(ModContent.ItemType<WhiteTitanite>(), 12);
            recipe.AddIngredient(ModContent.ItemType<BequeathedSoul>());
            recipe.AddIngredient(ItemID.FragmentStardust, 8);
            recipe.AddIngredient(ModContent.ItemType<DarkSoulItem>(), 140000);

            recipe.AddTile(TileID.DemonAltar);
            recipe.Register();
        }
    }
}
