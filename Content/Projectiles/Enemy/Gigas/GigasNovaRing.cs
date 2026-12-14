using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    // Wrath of Gold hits once per player as the disc expands. The shared solar burst
    // follows that front, then finishes its last wisps without extending collision.
    class GigasNovaRing : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        internal const int MaxRadius = 360;
        const int Duration = 35;
        const float RingHalfThickness = 22f;
        const string TextureRoot = "tsorcRevamp/Textures/Noise/";
        static Asset<Effect> novaEffect;
        static Asset<Texture2D> macroNoise;
        static Asset<Texture2D> detailNoise;
        readonly bool[] hitPlayers = new bool[Main.maxPlayers];

        float Age => Projectile.ai[1];
        float Radius => MaxRadius * MathHelper.Clamp(Age / Duration, 0f, 1f);

        public override void SetDefaults()
        {
            Projectile.hostile = true;
            Projectile.width = MaxRadius * 2;
            Projectile.height = MaxRadius * 2;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = GigasLightHand.BurstVisualTicks;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            Projectile.timeLeft = Math.Max(Duration, GigasLightHand.BurstVisualTicks) - (int)Age;
        }

        public override bool? CanDamage() => Age <= Duration;

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            Projectile.ai[1]++;

            if (Main.dedServ || Age > Duration)
            {
                return;
            }

            //Dust ring at the current radius — denser near the start so the burst reads as a flash
            const int points = 36;
            for (int i = 0; i < points; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 pos = Projectile.Center + angle.ToRotationVector2() * (Radius + Main.rand.NextFloat(-8f, 8f));
                int dust = Dust.NewDust(pos, 4, 4, DustID.GoldFlame, 0f, 0f, 55, default, Main.rand.NextFloat(1.05f, 1.6f));
                Main.dust[dust].noGravity = true;
                Main.dust[dust].velocity = angle.ToRotationVector2() * 2.5f;
            }
            if (Main.rand.NextBool(2))
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 pos = Projectile.Center + angle.ToRotationVector2() * Radius;
                int sparkle = Dust.NewDust(pos, 4, 4, DustID.GoldCoin, 0f, -1f, 0, default, 1.1f);
                Main.dust[sparkle].noGravity = true;
            }
            Lighting.AddLight(Projectile.Center, 1.2f, 1f, 0.4f);
        }

        static void LoadAssets()
        {
            novaEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/GigasNovaRing", AssetRequestMode.ImmediateLoad);
            macroNoise ??= ModContent.Request<Texture2D>(TextureRoot + "SmoothNoise", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>(TextureRoot + "Turbulence_07-512x512", AssetRequestMode.ImmediateLoad);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (Age <= Duration)
            {
                DrawNova();
            }

            GigasLightHand.DrawSolarBurst(Projectile.Center, Age, Radius, Duration, MaxRadius);
            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            return false;
        }

        void DrawNova()
        {
            LoadAssets();
            float drawRadius = Radius + RingHalfThickness + 16f;
            int diameter = (int)Math.Ceiling(drawRadius * 2f);
            Texture2D primary = macroNoise.Value;

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearWrap,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
            GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
            Texture previousTexture = graphicsDevice.Textures[1];
            SamplerState previousSampler = graphicsDevice.SamplerStates[1];
            try
            {
                graphicsDevice.Textures[1] = detailNoise.Value;
                graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;
                Effect effect = novaEffect.Value;
                effect.CurrentTechnique = effect.Techniques["GigasNovaSun"];
                effect.Parameters["OuterColor"].SetValue(new Color(255, 191, 25).ToVector3());
                effect.Parameters["MiddleColor"].SetValue(new Color(255, 229, 70).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(255, 255, 245).ToVector3());
                effect.Parameters["Opacity"].SetValue(MathHelper.Clamp((Duration + 1f - Age) / 5f, 0f, 1f));
                effect.Parameters["Progress"].SetValue(Age / Duration);
                effect.Parameters["DrawSize"].SetValue(new Vector2(diameter));
                effect.Parameters["RingRadius"].SetValue(Radius);
                effect.Parameters["PixelBlockSize"].SetValue(2f);
                effect.CurrentTechnique.Passes[0].Apply();
                Main.EntitySpriteDraw(primary, Projectile.Center - Main.screenPosition, null, Color.White, 0f,
                    primary.Size() * 0.5f, diameter / (float)primary.Width, SpriteEffects.None, 0);

                effect.CurrentTechnique = effect.Techniques["GigasNovaCorona"];
                // 128px padding per side covers the longest 117px tongue at full radius.
                float coronaDiameter = diameter + 180f;
                effect.Parameters["DrawSize"].SetValue(new Vector2(coronaDiameter));
                effect.Parameters["PixelBlockSize"].SetValue(2f);
                effect.CurrentTechnique.Passes[0].Apply();
                Main.EntitySpriteDraw(primary, Projectile.Center - Main.screenPosition, null, Color.White, 0f,
                    primary.Size() * 0.5f, coronaDiameter / primary.Width, SpriteEffects.None, 0);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (Age > Duration)
            {
                return false;
            }
            //Distance from the field center to the closest point of the target's hitbox.
            Vector2 closest = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, targetHitbox.Left, targetHitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, targetHitbox.Top, targetHitbox.Bottom));
            float distClosest = Vector2.Distance(Projectile.Center, closest);
            return distClosest <= Radius;
        }

        public override bool CanHitPlayer(Player target) => Age <= Duration && !hitPlayers[target.whoAmI];

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            hitPlayers[target.whoAmI] = true;
        }
    }
}
