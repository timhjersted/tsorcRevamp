using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Buffs
{
    public class GravityAlignment : ModBuff
    {
        public override void SetStaticDefaults()
        {
            Main.debuff[Type] = false;
            Main.buffNoTimeDisplay[Type] = true;
        }

        public override void Update(Player player, ref int buffIndex)
        {
            player.gravControl = true;
        }

        private class tsrGravityAlignmentPlayer : ModPlayer
        {
            public override void PostUpdateEquips()
            {
                // Never in the Lihzahrd temple or while the Golem, Ornstein or Smough is alive. UpdateBuffs has already switched
                // gravity control on this tick if the buff was still running, so that is undone as well; vanilla then rights the player.
                bool suppressed = Player.ZoneLihzhardTemple || NPCs.Bosses.Ornsmough.OrnsmoughDirector.EncounterActive;
                if (suppressed)
                {
                    if (Player.HasBuff(ModContent.BuffType<GravityAlignment>()))
                    {
                        Player.ClearBuff(ModContent.BuffType<GravityAlignment>());
                        Player.gravControl = false;
                    }

                    return;
                }

                int tilePos = (int)Player.position.X / 16;
                bool ocean = tilePos < 750 || tilePos > Main.maxTilesX - 750;
                bool underground = (Player.position.Y >= (Main.maxTilesY / 2.43309f) * 16); // Magic number

                if (((underground && Player.ZoneHallow && !ocean && !Player.ZoneDungeon) || Player.ZoneMeteor) && ModContent.GetInstance<tsorcRevampConfig>().AdventureMode)
                {
                    Player.AddBuff(ModContent.BuffType<GravityAlignment>(), 2);
                }
            }
        }
    }
}
