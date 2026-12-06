using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Projectiles.VFX;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Pale moonlight crescent wave fired from Seath's tail during Moonlight Tail Crescent.
    /// Deliberately passes through tiles (tileCollide = false) as a light wave for 120 ticks at 10 px/t,
    /// fading out over its final 15 ticks and rendered with Effects/SeathMoonlightCrescent.fx.
    /// </summary>
    public class SeathMoonlightCrescent : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(VanillaSwordArc));

        public const float LaunchSpeed = 10f;
        public const int LifetimeTicks = 120;
        private const int GrowInTicks = 8;
        private const int FadeOutTicks = 15;
        private const float FullDrawScale = 0.85f;
        private const int FrameSize = 170;
        // Frame 0 of VanillaSwordArc.png has its crescent centered at (136, 80) while the frame center is (85, 85),
        // so shifting the quad origin 51px back along velocity places the visible blade directly over Projectile.Center.
        private const float CrescentCenterOffsetX = 51f;

        private static Asset<Effect> crescentEffect;
        private static Asset<Texture2D> crescentMask;
        private static Asset<Texture2D> flowNoise;

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 200;
        }

        public override void SetDefaults()
        {
            // Broadphase covers the ~122px rotated arc; Colliding narrows hits to the crescent's actual curve.
            Projectile.width = 128;
            Projectile.height = 128;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            // Deliberate wall pass-through: moonlight light wave travelling across the arena.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = LifetimeTicks;
            Projectile.scale = 0.35f;
        }

        public override bool? CanDamage()
        {
            return Projectile.timeLeft > 6;
        }

        public override void AI()
        {
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            if (Projectile.velocity.LengthSquared() > 0.01f)
            {
                Projectile.rotation = Projectile.velocity.ToRotation();
            }

            if (age < GrowInTicks)
            {
                float growProgress = (age + 1) / (float)GrowInTicks;
                Projectile.scale = MathHelper.Lerp(0.35f, FullDrawScale, growProgress);
            }
            else if (Projectile.timeLeft <= FadeOutTicks)
            {
                float fadeRatio = Projectile.timeLeft / (float)FadeOutTicks;
                Projectile.scale = MathHelper.Lerp(0.55f, FullDrawScale, fadeRatio);
            }
            else
            {
                Projectile.scale = FullDrawScale;
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 forward = Projectile.rotation.ToRotationVector2();
            Vector2 sideways = new Vector2(-forward.Y, forward.X);

            if (age == 0)
            {
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.7f, Pitch = 0.35f }, Projectile.Center);

                for (int i = 0; i < 14; i++)
                {
                    float span = Main.rand.NextFloat(-44f, 44f);
                    Vector2 launchPos = Projectile.Center + sideways * span;
                    Vector2 launchVel = forward * Main.rand.NextFloat(2.5f, 6.5f) + sideways * (span * 0.04f);
                    int dustType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                    Dust snap = Dust.NewDustPerfect(launchPos, dustType, launchVel, 20, default, Main.rand.NextFloat(0.75f, 1.3f));
                    snap.noGravity = true;
                }
            }

            float lightFade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
            Lighting.AddLight(Projectile.Center, 0.30f * lightFade, 0.72f * lightFade, 1.0f * lightFade);

            // Moving trail: 10 px/t across 3 interpolated body motes/t = 3.3px gap along the curved blade.
            for (int i = 0; i < 3; i++)
            {
                float stepFraction = (i + Main.rand.NextFloat()) / 3f;
                float spanOffset = Main.rand.NextFloat(-46f, 46f);
                float curveBack = (spanOffset * spanOffset) / 140f;
                Vector2 arcPos = Projectile.Center
                    - Projectile.velocity * stepFraction
                    + sideways * spanOffset
                    - forward * curveBack;
                int bodyType = i == 0 ? DustID.Frost : DustID.IceTorch;
                Dust trail = Dust.NewDustPerfect(arcPos, bodyType, -forward * Main.rand.NextFloat(1.4f, 3.2f), 40, default, Main.rand.NextFloat(0.85f, 1.3f));
                trail.noGravity = true;
            }

            Dust glint = Dust.NewDustPerfect(
                Projectile.Center + sideways * Main.rand.NextFloat(-42f, 42f),
                DustID.AncientLight,
                -forward * 1.6f + Main.rand.NextVector2Circular(0.8f, 0.8f),
                10,
                new Color(220, 250, 255),
                Main.rand.NextFloat(0.55f, 0.88f));
            glint.noGravity = true;

            if (age % 2 == 0)
            {
                Dust mist = Dust.NewDustPerfect(
                    Projectile.Center + sideways * Main.rand.NextFloat(-34f, 34f) - forward * 10f,
                    DustID.Cloud,
                    -forward * 1.2f,
                    150,
                    new Color(170, 232, 255),
                    Main.rand.NextFloat(0.55f, 0.75f));
                mist.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                mist.noGravity = true;
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 forward = Projectile.rotation.ToRotationVector2();
            Vector2 sideways = new Vector2(-forward.Y, forward.X);
            float scaleRatio = Projectile.scale / FullDrawScale;
            float hitRadius = 22f * scaleRatio;
            float radiusSquared = hitRadius * hitRadius;

            // Three overlapping circles follow the curved crescent so the empty wake behind the horns stays safe.
            Span<Vector2> sampleCenters = stackalloc Vector2[3];
            sampleCenters[0] = Projectile.Center + forward * (4f * scaleRatio);
            sampleCenters[1] = Projectile.Center + sideways * (40f * scaleRatio) - forward * (14f * scaleRatio);
            sampleCenters[2] = Projectile.Center - sideways * (40f * scaleRatio) - forward * (14f * scaleRatio);

            for (int i = 0; i < sampleCenters.Length; i++)
            {
                Vector2 sample = sampleCenters[i];
                float closestX = MathHelper.Clamp(sample.X, targetHitbox.Left, targetHitbox.Right);
                float closestY = MathHelper.Clamp(sample.Y, targetHitbox.Top, targetHitbox.Bottom);
                float deltaX = sample.X - closestX;
                float deltaY = sample.Y - closestY;

                if (deltaX * deltaX + deltaY * deltaY <= radiusSquared)
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Chilled, 120, false);
            target.AddBuff(ModContent.BuffType<Frostbite>(), 120, false);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 forward = Projectile.rotation.ToRotationVector2();
            Vector2 sideways = new Vector2(-forward.Y, forward.X);

            for (int i = 0; i < 24; i++)
            {
                float span = Main.rand.NextFloat(-46f, 46f);
                Vector2 pos = Projectile.Center + sideways * span;
                Vector2 vel = forward * Main.rand.NextFloat(0.5f, 3.5f) + Main.rand.NextVector2Circular(2.5f, 2.5f);
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust body = Dust.NewDustPerfect(pos, bodyType, vel, 40, default, Main.rand.NextFloat(0.85f, 1.35f));
                body.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                float span = Main.rand.NextFloat(-42f, 42f);
                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center + sideways * span,
                    DustID.AncientLight,
                    Main.rand.NextVector2Circular(5f, 5f),
                    15,
                    new Color(220, 250, 255),
                    Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                float span = Main.rand.NextFloat(-36f, 36f);
                Dust haze = Dust.NewDustPerfect(
                    Projectile.Center + sideways * span,
                    DustID.Cloud,
                    Main.rand.NextVector2Circular(1.5f, 1.5f),
                    150,
                    new Color(170, 232, 255),
                    Main.rand.NextFloat(0.55f, 0.78f));
                haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                haze.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            crescentEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathMoonlightCrescent", AssetRequestMode.ImmediateLoad);
            crescentMask ??= ModContent.Request<Texture2D>(Texture, AssetRequestMode.ImmediateLoad);
            flowNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);

            Texture2D maskTexture = crescentMask.Value;
            Vector2 textureSize = maskTexture.Size();
            Rectangle frameRect = new Rectangle(0, 0, FrameSize, FrameSize);

            float fadeIn = MathHelper.Clamp((Projectile.localAI[0] + 1f) / GrowInTicks, 0f, 1f);
            float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
            float opacity = 0.92f * Math.Min(fadeIn, fadeOut);

            Vector2 forward = Projectile.rotation.ToRotationVector2();
            Vector2 drawPos = Projectile.Center - forward * (CrescentCenterOffsetX * Projectile.scale) - Main.screenPosition;
            Vector2 origin = frameRect.Size() * 0.5f;

            Vector2 frameMin = (frameRect.TopLeft() + new Vector2(0.5f)) / textureSize;
            Vector2 frameMax = (frameRect.BottomRight() - new Vector2(0.5f)) / textureSize;
            Vector2 frameUVScale = textureSize / frameRect.Size();
            Vector2 pixelBlocks = textureSize * Projectile.scale / 2f;

            Effect effect = crescentEffect.Value;
            effect.CurrentTechnique = effect.Techniques["SeathMoonlightCrescent"];
            GraphicsDevice device = Main.instance.GraphicsDevice;
            Texture oldTexture = device.Textures[1];
            SamplerState oldSampler = device.SamplerStates[1];

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.AlphaBlend,
                SamplerState.PointClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            try
            {
                device.Textures[1] = flowNoise.Value;
                device.SamplerStates[1] = SamplerState.LinearWrap;

                effect.Parameters["DarkColor"].SetValue(new Color(18, 52, 92).ToVector3());
                effect.Parameters["MidColor"].SetValue(new Color(104, 218, 245).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(232, 250, 255).ToVector3());
                effect.Parameters["Opacity"].SetValue(opacity);
                effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly + Projectile.identity * 0.37f);
                effect.Parameters["FrameMin"].SetValue(frameMin);
                effect.Parameters["FrameMax"].SetValue(frameMax);
                effect.Parameters["FrameUVScale"].SetValue(frameUVScale);
                effect.Parameters["PixelGrid"].SetValue(new Vector4(pixelBlocks.X, pixelBlocks.Y, 1f / pixelBlocks.X, 1f / pixelBlocks.Y));
                effect.CurrentTechnique.Passes[0].Apply();

                Main.EntitySpriteDraw(
                    maskTexture,
                    drawPos,
                    frameRect,
                    Color.White,
                    Projectile.rotation,
                    origin,
                    Projectile.scale,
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
