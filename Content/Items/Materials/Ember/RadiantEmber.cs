using Terraria;
using Terraria.GameContent.Creative;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Materials.Ember
{
    public class RadiantEmber : ModItem
    {
        // Radiant Embers pay for +6 up to the level before Astral Embers take over; the Demolitionist sells them from world +8.
        public override LocalizedText Tooltip => base.Tooltip.WithFormatArgs(
            WeaponReinforcement.MaxPreShmLevel + 1,
            WeaponReinforcement.AstralEmberFirstLevel - 1,
            WeaponReinforcement.RadiantEmberShopLevel);

        public override void SetStaticDefaults()
        {
            CreativeItemSacrificesCatalog.Instance.SacrificeCountNeededByItemId[Type] = 15;
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 28;
            Item.maxStack = 9999;
            Item.rare = ItemRarityID.Red;
            Item.value = Item.sellPrice(gold: 2);
        }

        public override void PostUpdate()
        {
            Lighting.AddLight(Item.Center, 0.62f, 0.28f, 0.48f);
        }
    }
}
