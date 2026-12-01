using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Ranged;
using tsorcRevamp.Systems.LethalTempo;

namespace tsorcRevamp.NPCs
{
    class Worms : GlobalNPC
    {
        public override void SetStaticDefaults()
        {
            /*foreach (int npcType in tsorcRevamp.EaterOfWorldsSegments)
            {
                NPCID.Sets.ImmuneToRegularBuffs[npcType] = true;
            }*/
            NPCID.Sets.ImmuneToRegularBuffs[NPCID.EaterofWorldsBody] = true; //this only applies to the first head and tail segments, after killing them the new head/tail are still immune to debuffs, probably not worth fixing
        }

        public const float JungleWyvernSwordReduction = 0.2f;

        //Great Serpent: a 50-piece ground worm, so piercing shots and minions would otherwise shred it by hitting many
        //pieces at once. The head is the weak point (0 defense): minion damage is only reduced on body/tail pieces, and
        //melee items are not reduced at all.
        public const float GreatSerpentMinionMultiplier = 0.8f;   //minion/sentry damage to body and tail pieces
        public const float GreatSerpentPierceFalloff = 0.88f;     //a piercing projectile keeps this much damage per segment it hits
        public override void ModifyHitByItem(NPC npc, Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            if (tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type)) //destroyer sword/item dmg reduction (flat, can't alter item dmg because it's a permanent stat)
            { 
                modifiers.FinalDamage *= 0.75f;
            }
            if (tsorcRevamp.DestroyerSegments.Contains(npc.type) || tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type)) //destroyer sword/item dmg reduction (flat, can't alter item dmg because it's a permanent stat)
            { //could do some trickery with modifydamage in global item but this makes more sense
                modifiers.FinalDamage *= 0.65f;
            }
            if (tsorcRevamp.JungleWyvernSegments.Contains(npc.type)) 
            {
                modifiers.FinalDamage *= JungleWyvernSwordReduction; //swords annihilate it wth
            }
            if (tsorcRevamp.EaterOfWorldsSegments.Contains(npc.type))
            {
                modifiers.FinalDamage *= 0.9f;
            }
        }

        public override void ModifyHitByProjectile(NPC npc, Projectile projectile, ref NPC.HitModifiers modifiers)
        {
            if (tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type))
            {
                if (projectile.IsMinionOrSentryRelated) 
                {
                    modifiers.FinalDamage *= 0.8f;
                }
            }

            if (tsorcRevamp.DestroyerSegments.Contains(npc.type) || tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type))
            {
                if (projectile.IsMinionOrSentryRelated) //destroyer minion dmg reduction (flat, can't alter minion damage because they're mostly permanent projectiles)
                {
                    modifiers.FinalDamage *= 0.7f;
                }
            }
            if (tsorcRevamp.JungleWyvernSegments.Contains(npc.type)) 
            {
                if (projectile.IsMinionOrSentryRelated)
                {
                    modifiers.FinalDamage *= 0.9f;
                }

                if (projectile.type == ModContent.ProjectileType<LethalTempoBolt>() && projectile.ai[1] == 1) //aislot1 == 1 means spawned from item swing
                {
                    modifiers.FinalDamage *= JungleWyvernSwordReduction;
                }
            }
            if (tsorcRevamp.EaterOfWorldsSegments.Contains(npc.type))
            {
                if (projectile.IsMinionOrSentryRelated)
                {
                    modifiers.FinalDamage *= 0.9f;
                }
            }
            if (tsorcRevamp.GreatSerpentSegments.Contains(npc.type))
            {
                bool isHead = npc.type == ModContent.NPCType<Bosses.GreatSerpent.GreatSerpentHead>();
                if (projectile.IsMinionOrSentryRelated && !isHead)
                {
                    modifiers.FinalDamage *= GreatSerpentMinionMultiplier;
                }
            }
        }
        public override void OnHitByItem(NPC npc, Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            /*if (DestroyerSegments.Contains(npc.type))
            {
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    if (Main.npc[i].type == NPCID.TheDestroyer || Main.npc[i].type == NPCID.TheDestroyerBody || Main.npc[i].type == NPCID.TheDestroyerTail)
                    {
                        Main.npc[i].immune[player.whoAmI] = 5;
                    }
                }
            }*/
            base.OnHitByItem(npc, player, item, hit, damageDone);
        }
        public override void OnHitByProjectile(NPC npc, Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            bool IsFlamethrower = projectile.type == ModContent.ProjectileType<Freezethrower>()
            || projectile.type == ModContent.ProjectileType<MeltdownFirestorm>();

            if (tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type))
            {
                if (!projectile.IsMinionOrSentryRelated && !IsFlamethrower)
                {
                    projectile.damage = (int)(projectile.damage * 0.9f);
                }
            }

            if (tsorcRevamp.DestroyerSegments.Contains(npc.type) || tsorcRevamp.GhostDragonSegments.Contains(npc.type) || tsorcRevamp.HellkiteDragonSegments.Contains(npc.type) || tsorcRevamp.SeathSegments.Contains(npc.type))
            {
                if (!projectile.IsMinionOrSentryRelated && !IsFlamethrower)
                {
                    projectile.damage = (int)(projectile.damage * 0.8f);
                }

                // Per-segment pierce immunity: a piercing projectile can't hit the same
                // segment twice in quick succession, but each segment is independent so a
                // piercing weapon can still hit multiple segments in one pass.
                // This is intentionally weaker than Seath's cross-body immune=1, which
                // prevents ANY segment from registering more than one hit per frame.
                // penetrate == 1 means "last hit remaining" (or non-piercing), so skip those.
            }
            if (tsorcRevamp.JungleWyvernSegments.Contains(npc.type))
            {
                if (!projectile.IsMinionOrSentryRelated && !IsFlamethrower)
                {
                    projectile.damage = (int)(projectile.damage * 0.85f);
                }
            }
            if (tsorcRevamp.EaterOfWorldsSegments.Contains(npc.type))
            {
                if (!projectile.IsMinionOrSentryRelated && !IsFlamethrower)
                {
                    projectile.damage = (int)(projectile.damage * 0.92f);
                }
            }
            if (tsorcRevamp.GreatSerpentSegments.Contains(npc.type))
            {
                if (!projectile.IsMinionOrSentryRelated && !IsFlamethrower)
                {
                    projectile.damage = (int)(projectile.damage * GreatSerpentPierceFalloff);
                }
            }
            base.OnHitByProjectile(npc, projectile, hit, damageDone);
        }
    }
}
