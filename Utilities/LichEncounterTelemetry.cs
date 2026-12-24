using Microsoft.Xna.Framework;
using System;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Utilities
{
    // Shared by both articulated encounter NPCs; records actual engine movement, not preview navigation.
    internal sealed class LichEncounterTelemetry
    {
        internal static bool Enabled = true;
        string lastState;
        ulong lastTick;
        int transitions;
        Vector2 lastPosition;

        internal void Sample(NPC npc, string state, int clock, string details)
        {
            if (!Enabled)
            {
                return;
            }
            bool changed = state != lastState;
            if (changed)
            {
                transitions++;
                lastState = state;
            }
            ulong elapsed = Main.GameUpdateCount - lastTick;
            if (lastTick != 0 && elapsed < 15 || !changed && elapsed < 60)
            {
                return;
            }
            float travelled = Vector2.Distance(npc.position, lastPosition);
            Player target = null;
            if (npc.target >= 0 && npc.target < Main.maxPlayers)
            {
                target = Main.player[npc.target];
            }
            string targetPosition = "none";
            if (target != null && target.active)
            {
                targetPosition = target.Center.ToString();
            }
            npc.ModNPC.Mod.Logger.Info($"[LichMotion] tick={Main.GameUpdateCount} net={Main.netMode} npc={npc.ModNPC.Name}#{npc.whoAmI} state={state} clock={clock} changes={transitions} pos={npc.Bottom} vel={npc.velocity} travelled={travelled:F1} collide={npc.collideX}/{npc.collideY} gravity={!npc.noGravity} target={npc.target}:{targetPosition} {details}");
            lastTick = Main.GameUpdateCount;
            lastPosition = npc.position;
            transitions = 0;
        }
    }

    public sealed class LichLogsCommand : ModCommand
    {
        public override string Command => "lichlogs";
        public override CommandType Type => CommandType.World;
        public override string Usage => "/lichlogs [on|off|status]";
        public override string Description => "Toggle Nahdir and Ancient Centipede movement reports in client.log/server.log.";

        public override void Action(CommandCaller caller, string input, string[] args)
        {
            if (args.Length > 0 && args[0].Equals("on", StringComparison.OrdinalIgnoreCase))
            {
                LichEncounterTelemetry.Enabled = true;
            }
            else if (args.Length > 0 && args[0].Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                LichEncounterTelemetry.Enabled = false;
            }
            caller.Reply("LichMotion logging: " + LichEncounterTelemetry.Enabled + ". Reports are in the standard client/server log.");
        }
    }
}
