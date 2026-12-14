using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{
    public class ObscureShot : ModProjectile
    {
        // Only Attraidies selects this skin. The spawn packet carries the choice in ai[1].
        internal const float Eclipse = 1f;
        private const float EclipseSpinPerTick = MathHelper.TwoPi * 2.3f / 60f;
        private static Asset<Texture2D> eclipseTexture;

        public override void Load()
        {
            if (!Main.dedServ)
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(ObscureShot)) + "_Eclipse";
                eclipseTexture = ModContent.Request<Texture2D>(path);
            }
        }

        public override void Unload()
        {
            eclipseTexture = null;
        }

        public override void SetDefaults()
        {
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.height = 9;
            Projectile.width = 9;
            Projectile.scale = 2;
            Projectile.tileCollide = false;
            Projectile.timeLeft = 1500;
        }

        public override bool PreKill(int timeLeft)
        {
            Projectile.type = 44; //killpretendtype
            return true;
        }

        public override void AI()
        {
            float spin = Projectile.ai[1] == Eclipse ? EclipseSpinPerTick : 1f;
            Projectile.rotation += spin;

            if (Projectile.ai[0] == 3)
            {
                Projectile.scale = 3;
            }

            if (Main.rand.NextBool(2))
            {
                int dust = Dust.NewDust(new Vector2((float)Projectile.position.X, (float)Projectile.position.Y), Projectile.width, Projectile.height, 62, 0, 0, 100, Color.White, 2.0f);
                Main.dust[dust].noGravity = true;
            }

            if (Projectile.velocity.X <= 6 && Projectile.velocity.Y <= 6 && Projectile.velocity.X >= -6 && Projectile.velocity.Y >= -6)
            {
                Projectile.velocity.X *= 1.02f;
                Projectile.velocity.Y *= 1.02f;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<Buffs.Debuffs.DarkInferno>(), 100);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            float scale = Projectile.scale;

            // Both shots spin around a single frame. The 32px eclipse replaces the 16px star at 2x.
            if (Projectile.ai[1] == Eclipse)
            {
                texture = eclipseTexture.Value;
                scale = 1f;
            }

            SpriteEffects spriteEffects = SpriteEffects.None;
            if (Projectile.spriteDirection == -1)
            {
                spriteEffects = SpriteEffects.FlipHorizontally;
            }

            // Keep the shot visible at night by drawing at full brightness.
            Vector2 origin = texture.Size() / 2f;
            Vector2 position = Projectile.Center - Main.screenPosition;
            position.Y += Projectile.gfxOffY;
            Main.EntitySpriteDraw(texture, position, null, Color.White, Projectile.rotation, origin, scale, spriteEffects, 0);

            return false;
        }
    }
}
