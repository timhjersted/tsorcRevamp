using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Expanding faceted crystal annulus for Seath's Crystal Nova (A8) and Moonlight Requiem finisher (A10).
    /// Expands to 700px over 60 ticks with a 48px band thickness; true annulus Colliding keeps the interior safe
    /// so players can roll through the wavefront or out-run it.
    /// </summary>
    public class SeathCrystalNova : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const float MaxRadius = 700f;
        public const int ExpandTicks = 60;
        public const int FadeOutTicks = 45;
        private const float ExpandSpeed = MaxRadius / ExpandTicks;
        private const float RingHalfThickness = 24f; // 48px total ring thickness
        private const float QuadPadding = 48f;
        private const float TrailLength = 56f;

        private static Asset<Effect> ringEffect;
        private static Asset<Texture2D> cellNoise;
        private static Asset<Texture2D> crackNoise;

        private float Radius => Projectile.localAI[0];

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 800;
        }

        public override void SetDefaults()
        {
            // Broadphase spans the full 700px max radius + band thickness; Colliding narrows hits to the 48px annulus.
            Projectile.width = 1520;
            Projectile.height = 1520;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            // Deliberate wall pass-through: expanding shockwave ring centered on Seath.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = ExpandTicks + FadeOutTicks;
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        public override bool? CanDamage()
        {
            // Harmless throughout the final 45-tick fade-out after reaching max radius.
            return Radius > 24f && Projectile.timeLeft > FadeOutTicks;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;

            if (Projectile.localAI[0] == 0f && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.85f, Pitch = -0.35f }, Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 6f, 14, 750f);

                // Three-layer detonation release burst off Seath's body as the nova launches.
                for (int i = 0; i < 24; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                    Dust releaseBody = Dust.NewDustPerfect(Projectile.Center + dir * Main.rand.NextFloat(8f, 32f), bodyType, dir * Main.rand.NextFloat(3.5f, 8.5f), 35, default, Main.rand.NextFloat(1.0f, 1.55f));
                    releaseBody.noGravity = true;
                }

                for (int i = 0; i < 16; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Dust releaseSpark = Dust.NewDustPerfect(Projectile.Center + dir * Main.rand.NextFloat(4f, 20f), DustID.AncientLight, dir * Main.rand.NextFloat(7f, 12.5f), 15, new Color(225, 250, 255), Main.rand.NextFloat(0.6f, 0.95f));
                    releaseSpark.noGravity = true;
                }

                for (int i = 0; i < 10; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Dust releaseHaze = Dust.NewDustPerfect(Projectile.Center + dir * Main.rand.NextFloat(6f, 24f), DustID.Cloud, dir * Main.rand.NextFloat(1.2f, 3.2f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                    releaseHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    releaseHaze.noGravity = true;
                }
            }

            bool fadingOut = Projectile.timeLeft <= FadeOutTicks;
            float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);

            if (!fadingOut)
            {
                Projectile.localAI[0] += ExpandSpeed;
            }
            else
            {
                // Coast gently outward while fading harmlessly over 45 ticks.
                Projectile.localAI[0] += ExpandSpeed * 0.12f * fadeOut;
            }

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, 0.35f * fadeOut, 0.72f * fadeOut, 1.1f * fadeOut);

            float radiusRatio = MathHelper.Clamp(Radius / MaxRadius, 0f, 1f);
            int bodyCount = (int)(MathHelper.Lerp(20f, 44f, radiusRatio) * fadeOut);
            int hazeCount = (int)(MathHelper.Lerp(6f, 10f, radiusRatio) * fadeOut);

            for (int i = 0; i < bodyCount; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 pos = Projectile.Center + dir * (Radius + Main.rand.NextFloat(-10f, 10f));
                int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                Dust body = Dust.NewDustPerfect(pos, bodyType, dir * Main.rand.NextFloat(2f, 4.5f), 40, default, Main.rand.NextFloat(1.0f, 1.55f));
                body.noGravity = true;
            }

            // Crisp white leading-edge dusts riding the outer rim as the crystal ring expands.
            int whiteEdgeCount;
            if (fadingOut)
            {
                whiteEdgeCount = (int)(10f * fadeOut);
            }
            else
            {
                whiteEdgeCount = (int)MathHelper.Lerp(10f, 22f, radiusRatio);
            }

            for (int i = 0; i < whiteEdgeCount; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 outerPos = Projectile.Center + dir * (Radius + RingHalfThickness + Main.rand.NextFloat(-4f, 6f));
                int whiteType = i % 2 == 0 ? DustID.WhiteTorch : DustID.AncientLight;
                Dust edgeWhite = Dust.NewDustPerfect(outerPos, whiteType, dir * Main.rand.NextFloat(3.2f, 6.2f), 5, Color.White, Main.rand.NextFloat(0.7f, 1.2f));
                edgeWhite.noGravity = true;
            }

            for (int i = 0; i < hazeCount; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 pos = Projectile.Center + dir * (Radius + Main.rand.NextFloat(-12f, 8f));
                Dust haze = Dust.NewDustPerfect(pos, DustID.Cloud, dir * Main.rand.NextFloat(0.8f, 2.2f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                haze.noGravity = true;
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            // Soft outer-rim dissolve so the 700px wavefront dissipates cleanly at max radius.
            float dissolveRadius = MathHelper.Clamp(Radius, 48f, MaxRadius);

            for (int i = 0; i < 24; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 pos = Projectile.Center + dir * (dissolveRadius + Main.rand.NextFloat(-12f, 12f));
                int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                Dust body = Dust.NewDustPerfect(pos, bodyType, dir * Main.rand.NextFloat(1.5f, 4f), 40, default, Main.rand.NextFloat(0.9f, 1.4f));
                body.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 pos = Projectile.Center + dir * dissolveRadius;
                Dust spark = Dust.NewDustPerfect(pos, DustID.AncientLight, dir * Main.rand.NextFloat(3.5f, 7f), 15, new Color(225, 250, 255), Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 10; i++)
            {
                float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                Vector2 dir = angle.ToRotationVector2();
                Vector2 pos = Projectile.Center + dir * dissolveRadius;
                Dust haze = Dust.NewDustPerfect(pos, DustID.Cloud, dir * Main.rand.NextFloat(0.6f, 2f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                haze.noGravity = true;
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 closest = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, targetHitbox.Left, targetHitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, targetHitbox.Top, targetHitbox.Bottom));
            float distClosest = Vector2.Distance(Projectile.Center, closest);

            float distFarthest = 0f;
            distFarthest = Math.Max(distFarthest, Vector2.Distance(Projectile.Center, new Vector2(targetHitbox.Left, targetHitbox.Top)));
            distFarthest = Math.Max(distFarthest, Vector2.Distance(Projectile.Center, new Vector2(targetHitbox.Right, targetHitbox.Top)));
            distFarthest = Math.Max(distFarthest, Vector2.Distance(Projectile.Center, new Vector2(targetHitbox.Left, targetHitbox.Bottom)));
            distFarthest = Math.Max(distFarthest, Vector2.Distance(Projectile.Center, new Vector2(targetHitbox.Right, targetHitbox.Bottom)));

            return distClosest <= Radius + RingHalfThickness && distFarthest >= Radius - RingHalfThickness;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Frostburn, 4 * 60, false);
            target.AddBuff(BuffID.Chilled, 3 * 60, false);
            target.AddBuff(ModContent.BuffType<Frostbite>(), 180, false);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float drawRadius = Radius + QuadPadding;
            int diameter = (int)Math.Ceiling(drawRadius * 2f);
            if (diameter <= 0)
            {
                return false;
            }

            ringEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathCrystalNova", AssetRequestMode.ImmediateLoad);
            cellNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/VoronoiNoise", AssetRequestMode.ImmediateLoad);
            crackNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Vein_07-512x512", AssetRequestMode.ImmediateLoad);

            float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
            Vector2 drawSize = new Vector2(diameter, diameter);
            Vector2 blocks = drawSize * 0.5f;
            Texture2D primaryTex = cellNoise.Value;

            Effect effect = ringEffect.Value;
            effect.CurrentTechnique = effect.Techniques["SeathCrystalNova"];
            GraphicsDevice device = Main.instance.GraphicsDevice;
            Texture oldTexture = device.Textures[1];
            SamplerState oldSampler = device.SamplerStates[1];

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.AlphaBlend,
                SamplerState.LinearWrap,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            try
            {
                device.Textures[1] = crackNoise.Value;
                device.SamplerStates[1] = SamplerState.LinearWrap;

                effect.Parameters["OuterColor"].SetValue(new Color(44, 34, 96).ToVector3());
                effect.Parameters["MiddleColor"].SetValue(new Color(96, 212, 245).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(238, 250, 255).ToVector3());
                effect.Parameters["Opacity"].SetValue(0.92f * fadeOut);
                effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);
                effect.Parameters["DrawSize"].SetValue(drawSize);
                effect.Parameters["RingRadius"].SetValue(Radius);
                effect.Parameters["RingHalfThickness"].SetValue(RingHalfThickness);
                effect.Parameters["TrailLength"].SetValue(TrailLength);
                effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
                effect.CurrentTechnique.Passes[0].Apply();

                Main.EntitySpriteDraw(
                    primaryTex,
                    Projectile.Center - Main.screenPosition,
                    null,
                    Color.White,
                    0f,
                    primaryTex.Size() * 0.5f,
                    drawSize / primaryTex.Size(),
                    SpriteEffects.None,
                    0f);
            }
            finally
            {
                device.Textures[1] = oldTexture;
                device.SamplerStates[1] = oldSampler;
                Main.spriteBatch.End();
                Main.spriteBatch.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    Main.DefaultSamplerState,
                    DepthStencilState.None,
                    Main.Rasterizer,
                    null,
                    Main.GameViewMatrix.TransformationMatrix);
            }

            return false;
        }
    }
}
