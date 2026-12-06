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
    /// 600px-wide (300px radius) blue fire AOE explosion that follows Seath's Crystal Nova ring.
    /// Shows a 60-tick translucent preview using Spirit of Khaios's azure fire flipbook at full blast size,
    /// then detonates at full opacity for a 16-tick damage window and dissipates cleanly with blue smoke and embers.
    /// </summary>
    public class SeathBlueNovaExplosion : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const int TelegraphTicks = 60;
        public const int DamageWindowTicks = 16;
        public const int ExplosionVisualTicks = 64;
        public const float HitRadius = 300f; // 600px wide AOE circle

        private const string TextureRoot = "tsorcRevamp/Textures/Noise/";
        // T_fire_flipbook4_sm_Azure is 1080x1080 (5x5 cells of 216x216; active fire spans ~175px -> ~3.42x fills 600px).
        private const float FullExplosionFireScale = 3.42f;

        private static readonly Color SkyBlue = new Color(90, 185, 255);
        private static readonly Color IceWhite = new Color(225, 245, 255);

        private static Asset<Texture2D> azureFireFlipbook;
        private static Asset<Texture2D> smokeFlipbook;
        private static Asset<Texture2D> impactFlare;
        private static Asset<Texture2D> windStreak;

        private int Age => (int)Projectile.localAI[0];

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 720;
        }

        public override void SetDefaults()
        {
            Projectile.width = (int)(HitRadius * 2f + 20f);
            Projectile.height = (int)(HitRadius * 2f + 20f);
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            // Deliberate wall pass-through: expanding magical crystal-fire detonation centered on Seath's nova.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = TelegraphTicks + ExplosionVisualTicks;
        }

        public override bool ShouldUpdatePosition() => false;

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        public override bool? CanDamage()
        {
            return Age >= TelegraphTicks && Age < TelegraphTicks + DamageWindowTicks;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 nearestPoint = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, targetHitbox.Left, targetHitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, targetHitbox.Top, targetHitbox.Bottom));
            float distSq = Vector2.DistanceSquared(Projectile.Center, nearestPoint);
            return distSq <= HitRadius * HitRadius;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Frostburn2, 4 * 60, false);
            target.AddBuff(BuffID.Chilled, 3 * 60, false);
            target.AddBuff(ModContent.BuffType<Frostbite>(), 180, false);
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            int currentAge = Age;
            Projectile.localAI[0] += 1f;

            if (Main.dedServ)
            {
                return;
            }

            if (currentAge < TelegraphTicks)
            {
                float progress = (currentAge + 1) / (float)TelegraphTicks;
                Lighting.AddLight(Projectile.Center, 0.22f * progress, 0.55f * progress, 1.05f * progress);

                if (currentAge == 0)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = -0.4f }, Projectile.Center);
                }
                else if (currentAge == TelegraphTicks - 15)
                {
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.75f, Pitch = 0.35f }, Projectile.Center);
                }

                // Converging blue fire and crisp white sparks along the 300px outer rim so the 600px blast zone reads clearly.
                int rimCount = 4 + (int)(progress * 4f);
                for (int i = 0; i < rimCount; i++)
                {
                    float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                    Vector2 dir = angle.ToRotationVector2();
                    Vector2 rimPos = Projectile.Center + dir * (HitRadius + Main.rand.NextFloat(-14f, 6f));
                    Vector2 inwardVel = -dir * Main.rand.NextFloat(2.5f, 5.5f);
                    int dustType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Dust rimDust = Dust.NewDustPerfect(rimPos, dustType, inwardVel, 35, default, Main.rand.NextFloat(0.95f, 1.45f));
                    rimDust.noGravity = true;
                }

                for (int i = 0; i < 2; i++)
                {
                    Vector2 sparkPos = Projectile.Center + Main.rand.NextVector2CircularEdge(HitRadius, HitRadius);
                    Vector2 inward = (Projectile.Center - sparkPos).SafeNormalize(Vector2.Zero) * Main.rand.NextFloat(2f, 4.5f);
                    Dust spark = Dust.NewDustPerfect(sparkPos, DustID.WhiteTorch, inward, 5, Color.White, Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }

                Dust previewHaze = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(HitRadius * 0.85f, HitRadius * 0.85f),
                    DustID.Cloud,
                    new Vector2(Main.rand.NextFloat(-1f, 1f), Main.rand.NextFloat(-2f, -0.6f)),
                    150,
                    new Color(140, 200, 255),
                    Main.rand.NextFloat(0.6f, 0.82f));
                previewHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                previewHaze.noGravity = true;

                return;
            }

            int detAge = currentAge - TelegraphTicks;

            if (detAge == 0)
            {
                SoundEngine.PlaySound(
                    new SoundStyle("tsorcRevamp/Sounds/DarkSouls/explosion-wind-tail") with { Volume = 0.68f, Pitch = -0.12f },
                    Projectile.Center);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.7f, Pitch = -0.2f }, Projectile.Center);
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.65f, Pitch = -0.3f }, Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 7.5f, 18, 900f);

                // 90-dust three-layer detonation burst filling the 600px blast zone: 44 blue fire + 28 white sparks + 18 billowing haze.
                for (int i = 0; i < 44; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Vector2 pos = Projectile.Center + dir * Main.rand.NextFloat(16f, HitRadius * 0.92f);
                    int bodyType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Dust fireBody = Dust.NewDustPerfect(pos, bodyType, dir * Main.rand.NextFloat(3.5f, 9.5f), 30, default, Main.rand.NextFloat(1.05f, 1.65f));
                    fireBody.noGravity = true;
                }

                for (int i = 0; i < 28; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Vector2 pos = Projectile.Center + dir * Main.rand.NextFloat(8f, HitRadius * 0.85f);
                    int sparkType = i % 2 == 0 ? DustID.WhiteTorch : DustID.AncientLight;
                    Dust spark = Dust.NewDustPerfect(pos, sparkType, dir * Main.rand.NextFloat(6.5f, 13f), 5, Color.White, Main.rand.NextFloat(0.65f, 1.05f));
                    spark.noGravity = true;
                }

                for (int i = 0; i < 18; i++)
                {
                    Vector2 dir = Main.rand.NextVector2Unit();
                    Vector2 pos = Projectile.Center + dir * Main.rand.NextFloat(12f, HitRadius * 0.85f);
                    Dust haze = Dust.NewDustPerfect(pos, DustID.Cloud, dir * Main.rand.NextFloat(1.2f, 3.6f), 150, new Color(135, 195, 255), Main.rand.NextFloat(0.6f, 0.82f));
                    haze.fadeIn = Main.rand.NextFloat(1.4f, 1.75f);
                    haze.noGravity = true;
                }
            }

            float blastFade = MathHelper.Clamp(1f - detAge / (float)ExplosionVisualTicks, 0f, 1f);
            Lighting.AddLight(Projectile.Center, 0.35f * blastFade, 0.80f * blastFade, 1.40f * blastFade);

            if (detAge < 42)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector2 emberPos = Projectile.Center + Main.rand.NextVector2Circular(HitRadius * 0.88f, HitRadius * 0.88f);
                    Vector2 emberVel = new Vector2(Main.rand.NextFloat(-2.2f, 2.2f), Main.rand.NextFloat(-7.5f, -2.5f));
                    int emberType = i % 2 == 0 ? DustID.IceTorch : DustID.BlueTorch;
                    Dust ember = Dust.NewDustPerfect(emberPos, emberType, emberVel, 35, default, Main.rand.NextFloat(0.95f, 1.5f));
                    ember.noGravity = true;
                }

                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(HitRadius * 0.82f, HitRadius * 0.82f),
                    DustID.AncientLight,
                    new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), Main.rand.NextFloat(-8f, -3.5f)),
                    5,
                    IceWhite,
                    Main.rand.NextFloat(0.6f, 0.95f));
                glint.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            azureFireFlipbook ??= ModContent.Request<Texture2D>(TextureRoot + "T_fire_flipbook4_sm_Azure", AssetRequestMode.ImmediateLoad);
            smokeFlipbook ??= ModContent.Request<Texture2D>(TextureRoot + "T_smoke41_flipbook", AssetRequestMode.ImmediateLoad);
            impactFlare ??= ModContent.Request<Texture2D>(TextureRoot + "T_flare8_vfx", AssetRequestMode.ImmediateLoad);
            windStreak ??= ModContent.Request<Texture2D>(TextureRoot + "T_Windstreak3", AssetRequestMode.ImmediateLoad);

            int currentAge = Age;
            Vector2 drawPosition = Projectile.Center - Main.screenPosition;
            Texture2D fireTex = azureFireFlipbook.Value;
            int fireFrameWidth = fireTex.Width / 5;
            int fireFrameHeight = fireTex.Height / 5;
            Vector2 fireOrigin = new Vector2(fireFrameWidth, fireFrameHeight) * 0.5f;

            // 60-tick translucent telegraph: large (full 600px footprint) but low opacity so the real detonation pops.
            if (currentAge < TelegraphTicks)
            {
                float progress = MathHelper.Clamp((currentAge + 1) / (float)TelegraphTicks, 0f, 1f);
                float fadeIn = MathHelper.Clamp((currentAge + 1) / 10f, 0f, 1f);
                float telegraphAlpha = MathHelper.Lerp(0.14f, 0.28f, progress) * fadeIn;
                float telegraphScale = MathHelper.Lerp(FullExplosionFireScale * 0.90f, FullExplosionFireScale, progress);

                int previewFrame = (int)(currentAge * 0.28f) % 12;
                Rectangle previewSource = new Rectangle(
                    (previewFrame % 5) * fireFrameWidth,
                    (previewFrame / 5) * fireFrameHeight,
                    fireFrameWidth,
                    fireFrameHeight);

                Main.spriteBatch.End();
                Main.spriteBatch.Begin(
                    SpriteSortMode.Immediate,
                    BlendState.Additive,
                    SamplerState.LinearWrap,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    Main.GameViewMatrix.TransformationMatrix);

                try
                {
                    Main.EntitySpriteDraw(
                        fireTex,
                        drawPosition,
                        previewSource,
                        Color.White * telegraphAlpha,
                        currentAge * 0.012f,
                        fireOrigin,
                        telegraphScale,
                        SpriteEffects.None,
                        0);

                    Texture2D flareTex = impactFlare.Value;
                    Main.EntitySpriteDraw(
                        flareTex,
                        drawPosition,
                        null,
                        SkyBlue * (telegraphAlpha * 0.85f),
                        currentAge * 0.02f,
                        flareTex.Size() * 0.5f,
                        MathHelper.Lerp(0.75f, 1.35f, progress),
                        SpriteEffects.None,
                        0);
                }
                finally
                {
                    UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
                }

                return false;
            }

            // Full-opacity blue fire explosion reusing Spirit of Khaios's azure fire flipbook, smoke, flare, and rays.
            int detAge = currentAge - TelegraphTicks;
            float detFade = MathHelper.Clamp((detAge + 1) / 4f, 0f, 1f)
                * MathHelper.Clamp((ExplosionVisualTicks - detAge) / 22f, 0f, 1f);
            float smokeFade = MathHelper.Clamp((detAge + 1) / 8f, 0f, 1f)
                * MathHelper.Clamp((ExplosionVisualTicks - detAge) / 26f, 0f, 1f);

            if (smokeFade > 0f)
            {
                Texture2D smoke = smokeFlipbook.Value;
                int smokeFrameWidth = smoke.Width / 8;
                int smokeFrameHeight = smoke.Height / 8;
                Vector2 smokeOrigin = new Vector2(smokeFrameWidth, smokeFrameHeight) * 0.5f;

                for (int i = 0; i < 6; i++)
                {
                    int frame = Math.Min(63, (int)(detAge * 0.85f) + i * 4);
                    Rectangle smokeSource = new Rectangle(
                        (frame % 8) * smokeFrameWidth,
                        (frame / 8) * smokeFrameHeight,
                        smokeFrameWidth,
                        smokeFrameHeight);
                    float angle = MathHelper.TwoPi * i / 6f + 0.3f;
                    Vector2 smokeOffset = angle.ToRotationVector2() * (68f + detAge * 1.4f);
                    float smokeScale = 0.95f + (i % 3) * 0.14f + detAge * 0.008f;
                    Color smokeColor = new Color(46, 68, 108, 210) * (smokeFade * 0.75f);
                    SpriteEffects smokeFlip = i % 2 == 1 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

                    Main.EntitySpriteDraw(
                        smoke,
                        drawPosition + smokeOffset,
                        smokeSource,
                        smokeColor,
                        angle * 0.12f,
                        smokeOrigin,
                        smokeScale,
                        smokeFlip,
                        0);
                }
            }

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.Additive,
                SamplerState.LinearWrap,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            try
            {
                Texture2D flare = impactFlare.Value;
                Main.EntitySpriteDraw(
                    flare,
                    drawPosition,
                    null,
                    IceWhite * Math.Min(1f, detFade),
                    MathHelper.PiOver4,
                    flare.Size() * 0.5f,
                    1.65f + detAge * 0.015f,
                    SpriteEffects.None,
                    0);

                Texture2D rays = windStreak.Value;
                Vector2 rayOrigin = new Vector2(rays.Width * 0.5f, rays.Height);

                for (int i = 0; i < 10; i++)
                {
                    float rayRotation = MathHelper.TwoPi * i / 10f;
                    float rayLength = 0.72f + 0.28f * MathF.Sin((i + 1) * 2.17f);
                    SpriteEffects rayFlip = i % 2 == 1 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

                    Main.EntitySpriteDraw(
                        rays,
                        drawPosition,
                        null,
                        SkyBlue * (detFade * 0.42f),
                        rayRotation,
                        rayOrigin,
                        new Vector2(0.42f, rayLength),
                        rayFlip,
                        0);
                }

                // Full-opacity 5x5 azure fire flipbook filling the 600px blast diameter.
                if (detAge <= 52 && detFade > 0f)
                {
                    int fireFrame = Math.Min(24, (int)(detAge * 0.50f));
                    Rectangle fireSource = new Rectangle(
                        (fireFrame % 5) * fireFrameWidth,
                        (fireFrame / 5) * fireFrameHeight,
                        fireFrameWidth,
                        fireFrameHeight);
                    float fireScale = FullExplosionFireScale + detAge * 0.014f;
                    float fireAlpha = Math.Min(1f, detFade * 1.15f);

                    Main.EntitySpriteDraw(
                        fireTex,
                        drawPosition,
                        fireSource,
                        Color.White * fireAlpha,
                        0f,
                        fireOrigin,
                        fireScale,
                        SpriteEffects.None,
                        0);

                    // Secondary rotated core fire pass for volumetric thickness.
                    int innerFrame = Math.Min(24, fireFrame + 2);
                    Rectangle innerSource = new Rectangle(
                        (innerFrame % 5) * fireFrameWidth,
                        (innerFrame / 5) * fireFrameHeight,
                        fireFrameWidth,
                        fireFrameHeight);

                    Main.EntitySpriteDraw(
                        fireTex,
                        drawPosition,
                        innerSource,
                        Color.White * (fireAlpha * 0.65f),
                        1.1f,
                        fireOrigin,
                        fireScale * 0.78f,
                        SpriteEffects.FlipHorizontally,
                        0);
                }
            }
            finally
            {
                UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            }

            return false;
        }
    }
}
