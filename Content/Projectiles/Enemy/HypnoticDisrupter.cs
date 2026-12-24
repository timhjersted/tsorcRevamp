using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    class HypnoticDisrupter : ModProjectile
    {
        // BasiliskHypnoticDisrupter still draws the original six-frame sheet by its class path.
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(HypnoticDisrupter)) + "_Kraken";

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.penetrate = 1;
            Projectile.hostile = true;
            Projectile.timeLeft = 360;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.scale = 1f;
            Projectile.tileCollide = false;
        }

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 12;
        }

        public override void AI()
        {
            if (Projectile.ai[1] > 0 && Projectile.timeLeft > 300)
            {
                Projectile.timeLeft = 300;
                Projectile.tileCollide = true;
            }

            Vector2 targetPosition = GetTargetPosition();

            if (targetPosition.X < Projectile.position.X && Projectile.velocity.X > -10f)
            {
                Projectile.velocity.X -= 0.1f;
            }

            if (targetPosition.X > Projectile.position.X && Projectile.velocity.X < 10f)
            {
                Projectile.velocity.X += 0.2f;
            }

            if (targetPosition.Y < Projectile.position.Y && Projectile.velocity.Y > -10f)
            {
                Projectile.velocity.Y -= 0.1f;
            }

            if (targetPosition.Y > Projectile.position.Y && Projectile.velocity.Y < 10f)
            {
                Projectile.velocity.Y += 0.1f;
            }

            if (Main.dedServ)
            {
                return;
            }

            Projectile.frameCounter++;
            if (Projectile.frameCounter >= 3)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Type];
            }

            // Keep the four-point star upright like the chest cast. Its wake shows which way it is turning.
            Lighting.AddLight(Projectile.Center, 0.48f, 0.16f, 0.78f);
            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitY);
            Vector2 tail = Projectile.Center - direction * 12f;
            int samples = System.Math.Max(1, (int)System.Math.Ceiling(Projectile.velocity.Length() / 6f));
            for (int i = 0; i < samples; i++)
            {
                Vector2 position = tail - Projectile.velocity * (i / (float)samples);
                Vector2 drift = Main.rand.NextVector2Circular(0.7f, 0.7f);
                Dust spark = Dust.NewDustPerfect(position, DustID.Shadowflame, drift, 50, default, 1.05f);
                spark.noGravity = true;
                spark.noLight = true;
            }
        }

        private Vector2 GetTargetPosition()
        {
            if (Projectile.ai[1] < -1f)
            {
                return new Vector2(Projectile.ai[0], -Projectile.ai[1]);
            }

            int targetPlayer = (int)Projectile.ai[0];
            if (targetPlayer < 0 || targetPlayer >= Main.maxPlayers || !Main.player[targetPlayer].active)
            {
                targetPlayer = Player.FindClosest(Projectile.position, Projectile.width, Projectile.height);
            }
            return Main.player[targetPlayer].Center;
        }
        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            int frameCount = Main.projFrames[Type];
            int frameHeight = texture.Height / frameCount;
            Rectangle sourceRectangle = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = sourceRectangle.Size() / 2f;

            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, sourceRectangle, Color.White,
                0f, origin, Projectile.scale, SpriteEffects.None, 0f);
            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            int buffLengthMod = 1;
            if (!Main.expertMode) //surely that was the wrong way round
            {
                buffLengthMod = 2;
            }

            target.AddBuff(BuffID.Bleeding, 600 / buffLengthMod, false); //bleeding
            target.AddBuff(ModContent.BuffType<BrokenSpirit>(), 600 / buffLengthMod, false); //you take knockback

            if (Projectile.ai[1] < 1)
            {
                target.AddBuff(ModContent.BuffType<Crippled>(), 300 / buffLengthMod, false);
            }
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            return true;
        }
    }
}
