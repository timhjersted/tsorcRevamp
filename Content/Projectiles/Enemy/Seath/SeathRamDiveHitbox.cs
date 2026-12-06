using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Invisible head-attached hitbox for Seath's unblockable Ram Dive head rush.
    /// Spawned by SeathTheScalelessHead on entering RamDive and tagged with AttackDefenseTraits.BypassesActiveShield
    /// so active shields suffer the full unblockable guard-break penalty while Seath's head glows red.
    /// ai[0] = SeathTheScalelessHead NPC.whoAmI.
    /// </summary>
    public class SeathRamDiveHitbox : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 64;
            Projectile.height = 64;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Melee;
            Projectile.timeLeft = 240;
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
