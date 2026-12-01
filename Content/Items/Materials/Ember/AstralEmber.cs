using Terraria;
using Terraria.GameContent.Creative;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Materials.Ember
{
    // The top-tier reinforcement Ember: pays for +9 and +10. Drops from the first kill of each SHM boss
    // from the one that unlocks +9 onward (WeaponReinforcement.AstralEmberFirstShmKill).
    public class AstralEmber : ModItem
    {
        public override LocalizedText Tooltip => base.Tooltip.WithFormatArgs(WeaponReinforcement.AstralEmberFirstLevel, WeaponReinforcement.MaxShmLevel);

        public override void SetStaticDefaults()
        {
            CreativeItemSacrificesCatalog.Instance.SacrificeCountNeededByItemId[Type] = 15;
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 28;
            Item.maxStack = 9999;
            Item.rare = ItemRarityID.Purple;
            Item.value = Item.sellPrice(gold: 5);
        }

        public override void PostUpdate()
        {
            Lighting.AddLight(Item.Center, 0.35f, 0.45f, 0.75f);
        }
    }
}
