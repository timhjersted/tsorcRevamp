using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{

    public class NebulaShot : ModProjectile
    {

        private const float SpinPerTick = MathHelper.TwoPi * 1.2f / 60f;

        public override void SetDefaults()
        {
            Projectile.width = 35;
            Projectile.height = 35;
            Projectile.hostile = true;
            Projectile.penetrate = 2;
            Projectile.tileCollide = false;
            Projectile.timeLeft = 600;
        }

        public override bool PreKill(int timeLeft)
        {
            for (int i = 0; i < 5; i++)
            {
                Dust.NewDust(Projectile.position, Projectile.width, Projectile.height, DustID.PurpleCrystalShard, 0, 0, 200, Color.Red, 2f);
            }
            return true;
        }

        public override void AI()
        {
            Projectile.rotation += SpinPerTick;
            Projectile.velocity = Projectile.velocity.RotatedBy(0.01f * Projectile.ai[0] * Projectile.timeLeft / 600f);


            if (Main.rand.NextBool(12))
            {
                int dust = Dust.NewDust(new Vector2((float)Projectile.position.X + 10, (float)Projectile.position.Y), Projectile.width, Projectile.height, DustID.Torch, 0, 0, 200, Color.Red, 1f);
                Main.dust[dust].noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            // One 100x100 frame spins about the bright core. The outer wisps extend beyond the 35px hitbox.
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Vector2 origin = texture.Size() / 2f;
            Vector2 position = Projectile.Center - Main.screenPosition;
            position.Y += Projectile.gfxOffY;
            Main.EntitySpriteDraw(texture, position, null, Color.White, Projectile.rotation, origin, Projectile.scale, SpriteEffects.None, 0);

            return false;
        }
    }
}
