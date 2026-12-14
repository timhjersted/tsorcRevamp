using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Items.Armor.Enemy.SlograSet
{
    [AutoloadEquip(EquipType.Head)]
    public class SlograHeadpiece : ModItem
    {
        public override void SetStaticDefaults()
        {
            if (!Main.dedServ)
            {
                int slot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Head);
                ArmorIDs.Head.Sets.DrawHead[slot] = false;
            }
        }

        public override void SetDefaults()
        {
            Item.width = 28;
            Item.height = 24;
            Item.vanity = true;
        }
    }

    [AutoloadEquip(EquipType.Body)]
    public class SlograRibcage : ModItem
    {
        public override void SetStaticDefaults()
        {
            if (!Main.dedServ)
            {
                int slot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Body);
                ArmorIDs.Body.Sets.HidesTopSkin[slot] = true;
                ArmorIDs.Body.Sets.HidesArms[slot] = true;
                ArmorIDs.Body.Sets.HidesHands[slot] = true;
            }
        }

        public override void SetDefaults()
        {
            Item.width = 22;
            Item.height = 22;
            Item.vanity = true;
        }
    }

    [AutoloadEquip(EquipType.Legs)]
    public class SlograLegs : ModItem
    {
        public override void SetStaticDefaults()
        {
            if (!Main.dedServ)
            {
                int slot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Legs);
                ArmorIDs.Legs.Sets.HidesTopSkin[slot] = true;
                ArmorIDs.Legs.Sets.HidesBottomSkin[slot] = true;
            }
        }

        public override void SetDefaults()
        {
            Item.width = 20;
            Item.height = 16;
            Item.vanity = true;
        }
    }
}
