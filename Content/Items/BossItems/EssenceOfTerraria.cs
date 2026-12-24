using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Kraken;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir;

namespace tsorcRevamp.Content.Items.BossItems
{
    class EssenceOfTerraria : ModItem
    {
        public override void SetStaticDefaults()
        {
        }

        public override void SetDefaults()
        {
            Item.width = 48;
            Item.height = 28;
            Item.useStyle = ItemUseStyleID.HoldUp;
            Item.useAnimation = 45;
            Item.useTime = 45;
            Item.UseSound = SoundID.Item1;
            Item.rare = ItemRarityID.Lime;
        }

        public override bool? UseItem(Player player)
        { //todo keep adding bosses to this
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.KingSlime);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.EyeofCthulhu);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Special.LeonhardPhase1>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.EaterofWorldsHead);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.BrainofCthulhu);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Demons.OolacileDemon>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.QueenBee);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Slogra>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Gaibon>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.SkeletronHead);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.Deerclops);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.JungleWyvern.JungleWyvernHead>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Demons.DefiledDemon>());
            NPC.SpawnWOF(player.position);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.QueenSlimeBoss);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Birds.TheRage>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMage>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.WyvernMage.WyvernMageDiscipleHead>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Birds.TheHunter>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Birds.TheSorrow>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Triad.RetinazerV2>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Triad.SpazmatismV2>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Triad.Cataluminance>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.TheDestroyer);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.PrimeV2.TheMachine>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.Plantera);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.Golem);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.DukeFishron);
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.CultistBoss);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Death.Death>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Serris.SerrisHead>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.HallowBoss);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Attraidies.DarkShogunMask>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.Attraidies.Attraidies>());
            NPC.SpawnOnPlayer(player.whoAmI, NPCID.MoonLordCore);
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<FireFiendMarilith>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<Nahdir>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<Kraken>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Witchking>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Artorias>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.HellkiteDrake.HellkiteDrake>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.GhostWyvernMage.WyvernMageShadow>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Chaos>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Blight>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.DarkCloud>());
            NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.Gwyn>());
            //NPC.SpawnOnPlayer(player.whoAmI, ModContent.NPCType<NPCs.Bosses.SuperHardMode.EldenBeast>()); maybe one day lol

            return true;
        }
    }
}
