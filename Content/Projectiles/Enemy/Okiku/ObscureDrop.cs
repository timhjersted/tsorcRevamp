using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{
    public class ObscureDrop : ModProjectile
    {
        public override void SetDefaults()
        {
            Projectile.width = 15;
            Projectile.height = 15;
            Projectile.aiStyle = 1;
            Projectile.hostile = true;
            Projectile.tileCollide = false;
            Projectile.timeLeft = 300;
        }
        public override bool PreKill(int timeLeft)
        {
            Projectile.type = 44; //killpretendtype
            return true;
        }
        public override bool PreAI()
        {
            if (Projectile.velocity.Y < 0)
            {
                Projectile.alpha = 50;
                if (Main.rand.NextBool(2))
                {
                    int dust = Dust.NewDust(new Vector2((float)Projectile.position.X, (float)Projectile.position.Y), Projectile.width, Projectile.height, 62, 0, 0, 200, Color.White, 2.0f);
                    Main.dust[dust].noGravity = true;
                }
            }
            else
            {
                Projectile.alpha = 10;
                if (Main.rand.NextBool(2))
                {
                    int dust = Dust.NewDust(new Vector2((float)Projectile.position.X, (float)Projectile.position.Y), Projectile.width, Projectile.height, 62, 0, 0, 100, Color.White, 2.0f);
                    Main.dust[dust].noGravity = true;
                }
            }

            if (Projectile.velocity.Y < 10) Projectile.velocity.Y += 0.1f;

            return true;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            if (Main.rand.NextBool(2))
            {
                target.AddBuff(BuffID.Weak, 600);
                target.AddBuff(BuffID.OnFire, 180);
                target.AddBuff(ModContent.BuffType<CurseBuildup>(), 7200);
            }

            if (Main.rand.NextBool(8))
            {
                target.AddBuff(ModContent.BuffType<FracturingArmor>(), 1800);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            // The rounded bottom of the 20x24 frame leads, so the split flame trails through the turn.
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Vector2 origin = texture.Size() / 2f;
            Vector2 position = Projectile.Center - Main.screenPosition;
            position.Y += Projectile.gfxOffY;
            float rotation = Projectile.velocity.ToRotation() - MathHelper.PiOver2;
            Main.EntitySpriteDraw(texture, position, null, Color.White, rotation, origin, Projectile.scale, SpriteEffects.None, 0);

            return false;
        }
    }
}
