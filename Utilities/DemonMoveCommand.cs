#if DEBUG
using Terraria;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.Demons;

namespace tsorcRevamp.Utilities
{
    // tModLoader forwards World commands to the server, preserving one authority for queued test actions.
    public class DemonMoveCommand : ModCommand
    {
        public override CommandType Type => CommandType.World;
        public override string Command => "demonmove";
        public override string Usage => "/demonmove list | <npcIndex> <move>|status|cancel   (moves by name: axeadvance, axecombo, axecast, leap, triplestab, spearcast, spearrise, breath...)";
        public override string Description => "Debug: queue a demon weapon test at its next safe attack boundary.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (args.Length == 0 || args[0] == "list")
            {
                foreach (NPC npc in Main.ActiveNPCs)
                {
                    if (npc.ModNPC is DemonBase demon)
                    {
                        caller.Reply(demon.QueueDebugMove("status"));
                    }
                }

                caller.Reply(Usage);
                return;
            }

            if (args.Length != 2 || !int.TryParse(args[0], out int index) || index < 0 || index >= Main.maxNPCs)
            {
                caller.Reply(Usage);
                return;
            }

            NPC target = Main.npc[index];
            if (!target.active || target.ModNPC is not DemonBase selected)
            {
                caller.Reply("That NPC is not an active demon-family enemy.");
                return;
            }

            caller.Reply(selected.QueueDebugMove(args[1].ToLowerInvariant()));
        }
    }
}
#endif
