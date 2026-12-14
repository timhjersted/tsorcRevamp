using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{
    class EnemyBlackFireVisual : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EnemyBlackFire));
        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Black Fire");

        }
        public override void SetDefaults()
        {
            Projectile.width = 12;
            Projectile.height = 12;
            Projectile.scale = 1.5f;
            Projectile.alpha = 50;
            Projectile.aiStyle = -1;
            Projectile.timeLeft = 360;
            Projectile.friendly = false;
            Projectile.hostile = true;
            Projectile.penetrate = 1;
            Projectile.light = 0.8f;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.tileCollide = false;
            Projectile.damage = 85;
            Projectile.knockBack = 9;
        }
        public override void AI()
        {
            //projectile.AI(true);


            // Get the length of last frame's velocity
            float lastLength = (float)Math.Sqrt((Projectile.velocity.X * Projectile.velocity.X + Projectile.velocity.Y * Projectile.velocity.Y));

            // Align projectile facing with velocity normal
            Projectile.rotation = (float)Math.Atan2(Projectile.velocity.Y, Projectile.velocity.X) - 2.355f;
            EnemyAttraidiesBlackFire.SpawnTrailDust(Projectile);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<DarkInferno>(), 240, false);
        }
    }
}