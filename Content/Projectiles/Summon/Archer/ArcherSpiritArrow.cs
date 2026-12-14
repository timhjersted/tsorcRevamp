using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Summon.Archer
{
    public class ArcherSpiritArrow : ModProjectile
    {
        public override string Texture => "Terraria/Images/Projectile_" + ProjectileID.FrostburnArrow;

        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Archer Spirit Arrow");
        }

        public override void SetDefaults()
        {
            Projectile.CloneDefaults(ProjectileID.FrostburnArrow);
            Projectile.friendly = true;
            Projectile.hostile = false;
            Projectile.minion = true;
            Projectile.DamageType = DamageClass.Summon;
            AIType = ProjectileID.FrostburnArrow;
        }

        public override void AI()
        {
            Projectile.velocity.Y = Projectile.velocity.Y;

            if (Main.rand.NextBool(2)) 
            {
                Dust dust = Dust.NewDustDirect(
                    Projectile.position,               
                    Projectile.width,                 
                    Projectile.height,                 
                    135,                               
                    Projectile.velocity.X * 0.2f,     
                    Projectile.velocity.Y * 0.2f,      
                    100,                               
                    default,                           
                    1f
                );

                dust.noGravity = false;                
                dust.velocity *= 0.5f;                
            }
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            // +2 milestone perk (ai[2] == 1) upgrades Frostburn into Frostbite. Not ai[0]: vanilla arrow AI counts
            // flight ticks in ai[0], so a flag there read as set on every arrow after its first tick.
            int debuffId = BuffID.Frostburn;
            if (Projectile.ai[2] >= 1f)
            {
                debuffId = BuffID.Frostburn2;
            }

            target.AddBuff(debuffId, 180);
        }
    }
}
