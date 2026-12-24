using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    class EnemyRedirectingShark : ModProjectile
    {
        private const int FrameCount = 20;
        private const int TicksPerFrame = 3;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Projectile.type] = FrameCount;
        }

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.timeLeft = 600;
            Projectile.light = 0.8f;
            Projectile.penetrate = 1;
            Projectile.hostile = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.aiStyle = -1;
        }

        public override void AI()
        {
            // The one-second pulse keeps going while the organism holds position and aims.
            Projectile.frameCounter++;
            if (Projectile.frameCounter >= TicksPerFrame)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % FrameCount;
            }
        }

        int timer = 0;
        bool initialSetup = false;
        bool delayedMode = false;
        public override void PostAI()
        {

            Projectile.rotation = Projectile.velocity.ToRotation();


            int dust = Dust.NewDust(new Vector2((float)Projectile.position.X, (float)Projectile.position.Y), Projectile.width, Projectile.height, 88, Projectile.velocity.X / 3, Projectile.velocity.Y / 3, 50, Color.Chartreuse, 0.8f);
            Main.dust[dust].noGravity = true;

            if (Projectile.velocity.X <= 4 && Projectile.velocity.Y <= 4 && Projectile.velocity.X >= -4 && Projectile.velocity.Y >= -4)
            {
                float accel = 2f + (Main.rand.Next(10, 30) * 0.001f);
                Projectile.velocity.X *= accel;
                Projectile.velocity.Y *= accel;
            }

            if (!initialSetup)
            {
                initialSetup = true;
                if (Projectile.ai[0] != 0)
                {
                    delayedMode = true;
                    timer = 120;
                    Projectile.tileCollide = false;
                }
                else
                {
                    Projectile.tileCollide = true;
                }
            }

            if (delayedMode && timer > 0)
            {
                timer--;
                Projectile.velocity = Vector2.Zero;
                Vector2 targetingVector = UsefulFunctions.Aim(Projectile.Center, Main.player[(int)Projectile.ai[1]].Center, 1);
                Projectile.rotation = targetingVector.ToRotation();
                if (timer == 0)
                {
                    float velocity = 8;
                    if (Main.tile[(int)Projectile.Center.X / 16, (int)Projectile.Center.Y / 16].LiquidAmount != 0)
                    {
                        velocity = 5;
                    }
                    Projectile.velocity = targetingVector * velocity;
                }
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Rectangle source = texture.Frame(1, FrameCount, 0, Projectile.frame);
            // The nucleus sits four pixels forward of center on the 72 x 40 frame. Rotate around the hitbox.
            Vector2 origin = new Vector2(40f, 20f);
            Vector2 position = Projectile.Center - Main.screenPosition;
            position.Y += Projectile.gfxOffY;
            Main.EntitySpriteDraw(texture, position, source, Color.White, Projectile.rotation, origin,
                Projectile.scale, SpriteEffects.None, 0f);

            return false;
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            delayedMode = true;
            timer = 120;
            Projectile.timeLeft = 600;
            Projectile.tileCollide = false;

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            int buffLengthMod = 1;
            if (Main.expertMode)
            {
                buffLengthMod = 2;
            }
            target.AddBuff(BuffID.BrokenArmor, 180 / buffLengthMod, false);
            target.AddBuff(BuffID.Bleeding, 1800 / buffLengthMod, false);
        }
    }
}
