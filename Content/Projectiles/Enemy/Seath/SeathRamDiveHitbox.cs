using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Invisible full-body hitbox for Seath's unblockable Ram Dive charge.
    /// Spawned by SeathTheScalelessHead on entering RamDive and tagged with AttackDefenseTraits.BypassesActiveShield
    /// so touching Seath's glowing red head OR any body/wing/tail segment deals unblockable charge damage.
    /// ai[0] = SeathTheScalelessHead NPC.whoAmI.
    /// </summary>
    public class SeathRamDiveHitbox : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            // Broadphase encloses Seath's full worm length; Colliding narrows hits to the head and 12 body segments.
            Projectile.width = 2400;
            Projectile.height = 2400;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Melee;
            Projectile.timeLeft = 240;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            int headIndex = (int)Projectile.ai[0];
            if (headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                return false;
            }

            NPC headNPC = Main.npc[headIndex];
            if (!headNPC.active || headNPC.ModNPC is not SeathTheScalelessHead seath || !seath.IsUnblockableRamDive)
            {
                return false;
            }

            Rectangle headHitbox = headNPC.Hitbox;
            headHitbox.Inflate(10, 10);
            if (headHitbox.Intersects(targetHitbox))
            {
                return true;
            }

            System.Span<int> segmentIndices = stackalloc int[12];
            int segmentCount = seath.CollectBodySegments(segmentIndices);

            for (int i = 0; i < segmentCount; i++)
            {
                NPC segment = Main.npc[segmentIndices[i]];
                if (!segment.active)
                {
                    continue;
                }

                Rectangle segmentHitbox = segment.Hitbox;
                segmentHitbox.Inflate(8, 8);
                if (segmentHitbox.Intersects(targetHitbox))
                {
                    return true;
                }
            }

            return false;
        }

        public override void AI()
        {
            int headIndex = (int)Projectile.ai[0];
            if (headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                Projectile.Kill();
                return;
            }

            NPC headNPC = Main.npc[headIndex];
            if (!headNPC.active || headNPC.ModNPC is not SeathTheScalelessHead seath || !seath.IsUnblockableRamDive)
            {
                Projectile.Kill();
                return;
            }

            Projectile.Center = headNPC.Center;
            Projectile.velocity = Vector2.Zero;
            Projectile.timeLeft = 2;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<Frostbite>(), 60, false);
            target.AddBuff(ModContent.BuffType<FracturingArmor>(), 60 * 60, false);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }
}
