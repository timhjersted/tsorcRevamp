using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.NPCs.Enemies.SuperHardMode;
using tsorcRevamp.NPCs.FriendlyPuppets;

namespace tsorcRevamp.Content.Items.Accessories.Mobility.CloakingSerpentScale
{
    /// <summary>
    /// Serpent Cloak: enemies lose track of a cloaked player and go after the spot where they rolled.
    ///
    /// Every enemy AI finds its target through Main.player[npc.target], so while a non-boss enemy's AI runs, each cloaked
    /// player is moved to serpentCloakDecoyPosition, then put back before anything else runs. Contact damage and projectiles
    /// are resolved outside NPC.AI, so they always test the real position. AIs that test their own blades or bites do it
    /// inside UseRealPositions, so a swing at the decoy still hits a player who is really standing in it.
    ///
    /// Multiplayer: runs on every machine from synced state (the cloak buff, and the spot carried by the dodge roll packet),
    /// so client prediction agrees with the server.
    /// </summary>
    public class SerpentCloakDecoySystem : ModSystem
    {
        private static readonly List<int> CloakedPlayers = new List<int>();
        private static readonly Vector2[] RealPositions = new Vector2[Main.maxPlayers];
        private static readonly Vector2[] RealVelocities = new Vector2[Main.maxPlayers];

        /// <summary>True only while an enemy's AI is running against the decoy spots.</summary>
        private static bool PositionsFaked;

        public override void Load()
        {
            On_NPC.AI += RunAIAgainstDecoys;
            On_Player.AddBuff += BlockDecoyBuffs;
        }

        public override void Unload()
        {
            On_NPC.AI -= RunAIAgainstDecoys;
            On_Player.AddBuff -= BlockDecoyBuffs;
        }

        public override void OnWorldUnload()
        {
            CloakedPlayers.Clear();
        }

        public override void PreUpdateNPCs()
        {
            CloakedPlayers.Clear();
            int cloakType = ModContent.BuffType<CloakingSerpentScaleBuff>();

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player player = Main.player[i];
                if (!player.active || player.dead || !player.HasBuff(cloakType))
                {
                    continue;
                }

                CloakedPlayers.Add(i);

                // A faint shimmer marks the spot enemies believe the player is standing on.
                if (!Main.dedServ && Main.GameUpdateCount % 3 == 0)
                {
                    Vector2 decoyPosition = player.GetModPlayer<tsorcRevampPlayer>().serpentCloakDecoyPosition;
                    Vector2 dustPosition = decoyPosition + new Vector2(Main.rand.NextFloat(player.width), Main.rand.NextFloat(player.height));
                    Dust shimmer = Dust.NewDustPerfect(dustPosition, DustID.AncientLight, new Vector2(0f, -0.6f), 55, new Color(170, 90, 240), 0.9f);
                    shimmer.noGravity = true;
                }
            }
        }

        private static void RunAIAgainstDecoys(On_NPC.orig_AI orig, NPC npc)
        {
            if (CloakedPlayers.Count == 0 || PositionsFaked || MirrorPuppetSwap.Active || !CanLoseTrack(npc))
            {
                orig(npc);
                return;
            }

            MoveToDecoys();

            try
            {
                orig(npc);
            }
            finally
            {
                RestoreRealPositions();
            }
        }

        private static bool CanLoseTrack(NPC npc)
        {
            if (npc.friendly || npc.townNPC || npc.CountsAsACritter)
            {
                return false;
            }

            // Bosses read the player for arenas, teleports and grabs, so they always see the real one. Segments follow their head.
            bool bossSegment = npc.realLife >= 0 && npc.realLife < Main.maxNPCs && Main.npc[npc.realLife].boss;
            if (npc.boss || bossSegment || NPCID.Sets.ShouldBeCountedAsBoss[npc.type])
            {
                return false;
            }

            // These ride on the player's body once latched, and would jump off onto the decoy spot.
            if (npc.type == NPCID.NebulaHeadcrab || npc.ModNPC is Parasprite || npc.ModNPC is Locust)
            {
                return false;
            }

            // Mirror invaders run a player's item code themselves.
            if (npc.ModNPC is HostileMirrorPuppetNPC)
            {
                return false;
            }

            // An enemy busy with a Soul Mimic already has a decoy.
            return npc.GetGlobalNPC<FriendlyPuppetAggroGlobalNPC>().DecoyPuppetIndex < 0;
        }

        private static void MoveToDecoys()
        {
            foreach (int playerIndex in CloakedPlayers)
            {
                Player player = Main.player[playerIndex];
                RealPositions[playerIndex] = player.position;
                RealVelocities[playerIndex] = player.velocity;
                player.position = player.GetModPlayer<tsorcRevampPlayer>().serpentCloakDecoyPosition;
                player.velocity = Vector2.Zero;
            }

            PositionsFaked = true;
        }

        private static void RestoreRealPositions()
        {
            foreach (int playerIndex in CloakedPlayers)
            {
                Player player = Main.player[playerIndex];
                player.position = RealPositions[playerIndex];
                player.velocity = RealVelocities[playerIndex];
            }

            PositionsFaked = false;
        }

        /// <summary>
        /// Puts cloaked players back where they really are until the returned scope is disposed. Wrap any hit test an enemy
        /// AI does itself: <c>using var realPositions = SerpentCloakDecoySystem.UseRealPositions();</c>
        /// Knockback or movement applied inside the scope is kept. Does nothing when no decoy is active.
        /// </summary>
        public static RealPositionScope UseRealPositions()
        {
            bool wasFaked = PositionsFaked;
            if (wasFaked)
            {
                RestoreRealPositions();
            }

            return new RealPositionScope(wasFaked);
        }

        public readonly struct RealPositionScope : IDisposable
        {
            private readonly bool wasFaked;

            public RealPositionScope(bool wasFaked)
            {
                this.wasFaked = wasFaked;
            }

            public void Dispose()
            {
                if (wasFaked)
                {
                    MoveToDecoys();
                }
            }
        }

        /// <summary>Whether this player is standing at their decoy spot right now, so nothing done to them there is real.</summary>
        internal static bool IsAtDecoy(Player player)
        {
            return PositionsFaked && CloakedPlayers.Contains(player.whoAmI);
        }

        private static void BlockDecoyBuffs(On_Player.orig_AddBuff orig, Player self, int type, int timeToAdd, bool quiet, bool foodHack)
        {
            if (IsAtDecoy(self))
            {
                return;
            }

            orig(self, type, timeToAdd, quiet, foodHack);
        }
    }

    /// <summary>An AI that damages the player at the decoy spot hits nothing: the real player is elsewhere.</summary>
    public class SerpentCloakDecoyPlayer : ModPlayer
    {
        public override bool FreeDodge(Player.HurtInfo info)
        {
            return SerpentCloakDecoySystem.IsAtDecoy(Player);
        }
    }
}
