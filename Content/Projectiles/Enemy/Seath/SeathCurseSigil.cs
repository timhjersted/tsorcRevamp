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
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Runic crystal curse sigil for Seath's Curse Sigil (A9). Forms as a 112px-radius circle with an inscribed
    /// 4-pointed diamond rotated by ai[0] (0 = cardinal +, Pi/4 = diagonal x). Over the final 30 ticks of its
    /// 60-tick tell, four subdued 10%-opacity beam previews extend from the diamond corners; on detonation, the
    /// sigil flashes with a bright perimeter snap ring and fires four full-opacity cursed prism rays for 15 ticks
    /// (+60 total Frost inside the disc, +25 Frost on the outer rays), then fades harmlessly over 18 ticks.
    /// </summary>
    public class SeathCurseSigil : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const float Radius = 112f;
        public const int TellTicks = 60;
        private const int BeamPreviewTicks = 30;
        private const int BeamPreviewStartTick = TellTicks - BeamPreviewTicks;
        private const int ActiveDamageTicks = 15;
        private const int FadeOutTicks = 18;
        private const float QuadSize = 268f; // 112px radius sits at r ~ 0.418, leaving a 22px soft outer margin
        private const float BeamStartOffset = Radius * 0.78f;
        private const float BeamLength = 620f;
        private const float BeamQuadHeight = 46f;
        private const float BeamPreviewWidthScale = 0.56f;
        private const float BeamPreviewOpacity = 0.11f;
        private const float BeamHitWidth = 20f;
        // tsorcGlobalProjectile adds Seath's base +25 Frost per hit; adding +35 on disc hits yields +60 total Frost buildup.
        private const int BonusFrostBuildup = 60 - SeathTheScalelessHead.FrostBuildupPerHit;

        private static Asset<Effect> glyphEffect;
        private static Asset<Effect> beamEffect;
        private static Asset<Effect> snapRingEffect;
        private static Asset<Texture2D> cellNoise;
        private static Asset<Texture2D> swirlNoise;
        private static Asset<Texture2D> detailNoise;
        private static Asset<Texture2D> crackNoise;
        private static Asset<Texture2D> impactFlare;

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 850;
        }

        public override void SetDefaults()
        {
            // Broadphase encloses the center disc plus all 4 outward beams (~710px radius); Colliding does exact checks.
            Projectile.width = 1520;
            Projectile.height = 1520;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            // Deliberate wall pass-through: arcane crystal curse glyph and cross-rays.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = TellTicks + ActiveDamageTicks + FadeOutTicks;
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        public override bool? CanDamage()
        {
            int age = (int)Projectile.localAI[0];
            return age >= TellTicks && age < TellTicks + ActiveDamageTicks;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;
            float baseAngle = Projectile.ai[0];

            if (Main.dedServ)
            {
                return;
            }

            if (age < TellTicks)
            {
                float progress = (age + 1) / (float)TellTicks;
                Lighting.AddLight(Projectile.Center, 0.25f * progress, 0.45f * progress, 0.85f * progress);

                if (age == 0)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.55f, Pitch = -0.35f }, Projectile.Center);
                }
                else if (age == TellTicks - 15)
                {
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.65f, Pitch = 0.4f }, Projectile.Center);
                }

                int gatherCount = 2 + (int)(progress * 2f);
                for (int i = 0; i < gatherCount; i++)
                {
                    Vector2 rimPos = Projectile.Center + Main.rand.NextVector2CircularEdge(Radius, Radius);
                    Vector2 inward = (Projectile.Center - rimPos).SafeNormalize(Vector2.Zero) * Main.rand.NextFloat(2.2f, 4.5f);
                    int bodyType = DustID.IceTorch;
                    int bodyAlpha = 40;

                    if (i % 3 == 0)
                    {
                        bodyType = DustID.PurpleTorch;
                        bodyAlpha = 45;
                    }
                    else if (i % 3 == 1)
                    {
                        bodyType = DustID.Frost;
                    }

                    Dust gather = Dust.NewDustPerfect(rimPos, bodyType, inward, bodyAlpha, default, Main.rand.NextFloat(0.9f, 1.35f));
                    gather.noGravity = true;
                }

                // Accentuate the 4 diamond vertices during the final 30 ticks so the outward beam origins read immediately.
                if (age >= BeamPreviewStartTick)
                {
                    int vertexIndex = age % 4;
                    float vertexAngle = baseAngle + vertexIndex * MathHelper.PiOver2;
                    Vector2 vertexDir = vertexAngle.ToRotationVector2();
                    Vector2 vertexPos = Projectile.Center + vertexDir * (Radius * 0.92f);
                    Dust tipGlint = Dust.NewDustPerfect(
                        vertexPos,
                        DustID.AncientLight,
                        vertexDir * Main.rand.NextFloat(1.5f, 3.5f),
                        10,
                        new Color(235, 225, 255),
                        Main.rand.NextFloat(0.6f, 0.95f));
                    tipGlint.noGravity = true;
                }

                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.85f, Radius * 0.85f),
                    DustID.AncientLight,
                    new Vector2(0f, -1.6f),
                    15,
                    new Color(220, 245, 255),
                    Main.rand.NextFloat(0.55f, 0.9f));
                glint.noGravity = true;

                return;
            }

            if (age == TellTicks)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.78f, Pitch = -0.25f }, Projectile.Center);
                SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.55f, Pitch = 0.35f }, Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 4.5f, 10, 520f);

                // 70-dust three-layer cursed-crystal eruption burst across the 112px sigil disc.
                for (int i = 0; i < 38; i++)
                {
                    Vector2 pos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.95f, Radius * 0.95f);
                    Vector2 vel = new Vector2(Main.rand.NextFloat(-3f, 3f), Main.rand.NextFloat(-8.5f, -2.5f));
                    int bodyType = DustID.Frost;
                    int bodyAlpha = 35;

                    if (i % 3 == 0)
                    {
                        bodyType = DustID.PurpleTorch;
                        bodyAlpha = 45;
                    }
                    else if (i % 3 == 1)
                    {
                        bodyType = DustID.IceTorch;
                    }

                    Dust body = Dust.NewDustPerfect(pos, bodyType, vel, bodyAlpha, default, Main.rand.NextFloat(1.0f, 1.6f));
                    body.noGravity = true;
                }

                for (int i = 0; i < 20; i++)
                {
                    Vector2 pos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.85f, Radius * 0.85f);
                    Vector2 vel = new Vector2(Main.rand.NextFloat(-4.5f, 4.5f), Main.rand.NextFloat(-10.5f, -4f));
                    int sparkType = i % 2 == 0 ? DustID.AncientLight : DustID.BlueCrystalShard;
                    Dust spark = Dust.NewDustPerfect(pos, sparkType, vel, 15, new Color(225, 248, 255), Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = sparkType == DustID.AncientLight;
                }

                for (int i = 0; i < 12; i++)
                {
                    Vector2 pos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.8f, Radius * 0.8f);
                    Dust haze = Dust.NewDustPerfect(pos, DustID.Cloud, new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), Main.rand.NextFloat(-2.5f, -0.8f)), 150, new Color(188, 175, 255), Main.rand.NextFloat(0.6f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    haze.noGravity = true;
                }

                // Snap burst down all 4 outward diamond laser beams.
                for (int rayIndex = 0; rayIndex < 4; rayIndex++)
                {
                    float rayAngle = baseAngle + rayIndex * MathHelper.PiOver2;
                    Vector2 rayDir = rayAngle.ToRotationVector2();
                    Vector2 raySide = new Vector2(-rayDir.Y, rayDir.X);

                    for (int i = 0; i < 6; i++)
                    {
                        float distAlong = BeamStartOffset + Main.rand.NextFloat(12f, BeamLength);
                        Vector2 beamPos = Projectile.Center + rayDir * distAlong + raySide * Main.rand.NextFloat(-10f, 10f);
                        int rayDustType = DustID.IceTorch;
                        int rayAlpha = 25;

                        if (i % 3 == 0)
                        {
                            rayDustType = DustID.PurpleTorch;
                            rayAlpha = 40;
                        }
                        else if (i % 3 == 1)
                        {
                            rayDustType = DustID.AncientLight;
                            rayAlpha = 15;
                        }

                        Dust rayBurst = Dust.NewDustPerfect(beamPos, rayDustType, rayDir * Main.rand.NextFloat(3f, 7f), rayAlpha, default, Main.rand.NextFloat(0.75f, 1.25f));
                        rayBurst.noGravity = true;
                    }
                }
            }

            if (age < TellTicks + ActiveDamageTicks)
            {
                Lighting.AddLight(Projectile.Center, 0.55f, 0.72f, 1.35f);

                for (int i = 0; i < 4; i++)
                {
                    Vector2 pos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.9f, Radius * 0.9f);
                    int spireType = DustID.AncientLight;
                    int spireAlpha = 20;

                    if (i % 3 == 0)
                    {
                        spireType = DustID.PurpleTorch;
                        spireAlpha = 40;
                    }
                    else if (i % 3 == 1)
                    {
                        spireType = DustID.IceTorch;
                        spireAlpha = 25;
                    }

                    Dust spire = Dust.NewDustPerfect(pos, spireType, new Vector2(0f, Main.rand.NextFloat(-6f, -2.5f)), spireAlpha, default, Main.rand.NextFloat(0.85f, 1.35f));
                    spire.noGravity = true;
                }

                // Active beam motes and lighting along all 4 outward curse rays.
                for (int rayIndex = 0; rayIndex < 4; rayIndex++)
                {
                    float rayAngle = baseAngle + rayIndex * MathHelper.PiOver2;
                    Vector2 rayDir = rayAngle.ToRotationVector2();
                    Vector2 raySide = new Vector2(-rayDir.Y, rayDir.X);
                    float distAlong = BeamStartOffset + Main.rand.NextFloat(16f, BeamLength);
                    Vector2 rayMotePos = Projectile.Center + rayDir * distAlong + raySide * Main.rand.NextFloat(-9f, 9f);
                    int rayMoteType = rayIndex % 2 == 0 ? DustID.PurpleTorch : DustID.AncientLight;
                    Dust rayMote = Dust.NewDustPerfect(rayMotePos, rayMoteType, rayDir * Main.rand.NextFloat(2.5f, 5.5f), 25, default, Main.rand.NextFloat(0.7f, 1.15f));
                    rayMote.noGravity = true;

                    Lighting.AddLight(Projectile.Center + rayDir * (BeamStartOffset + BeamLength * 0.5f), 0.35f, 0.42f, 0.95f);
                }
            }
            else
            {
                // Residual rising cursed-frost mist across the 18-tick harmless fade-out so the sigil dissolves softly.
                float fadeRatio = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
                Lighting.AddLight(Projectile.Center, 0.22f * fadeRatio, 0.28f * fadeRatio, 0.58f * fadeRatio);

                Vector2 hazePos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.85f, Radius * 0.85f);
                Dust lingerHaze = Dust.NewDustPerfect(
                    hazePos,
                    DustID.Cloud,
                    new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(-1.8f, -0.6f)),
                    150,
                    new Color(185, 175, 255),
                    Main.rand.NextFloat(0.55f, 0.75f));
                lingerHaze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                lingerHaze.noGravity = true;

                Vector2 glintPos = Projectile.Center + Main.rand.NextVector2Circular(Radius * 0.8f, Radius * 0.8f);
                Dust lingerGlint = Dust.NewDustPerfect(
                    glintPos,
                    DustID.AncientLight,
                    new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), Main.rand.NextFloat(-2.2f, -0.8f)),
                    15,
                    new Color(220, 240, 255),
                    Main.rand.NextFloat(0.55f, 0.85f));
                lingerGlint.noGravity = true;
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 closest = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, targetHitbox.Left, targetHitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, targetHitbox.Top, targetHitbox.Bottom));

            if (Vector2.DistanceSquared(Projectile.Center, closest) <= Radius * Radius)
            {
                return true;
            }

            // Also test all 4 outward diamond-vertex curse beams on the exact same live damage window.
            float baseAngle = Projectile.ai[0];
            Vector2 targetTopLeft = targetHitbox.TopLeft();
            Vector2 targetSize = targetHitbox.Size();

            for (int rayIndex = 0; rayIndex < 4; rayIndex++)
            {
                float rayAngle = baseAngle + rayIndex * MathHelper.PiOver2;
                Vector2 rayDir = rayAngle.ToRotationVector2();
                Vector2 start = Projectile.Center + rayDir * BeamStartOffset;
                Vector2 end = start + rayDir * BeamLength;
                float collisionPoint = 0f;

                if (Collision.CheckAABBvLineCollision(targetTopLeft, targetSize, start, end, BeamHitWidth, ref collisionPoint))
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            Vector2 closest = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, target.Hitbox.Left, target.Hitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, target.Hitbox.Top, target.Hitbox.Bottom));
            bool hitCenterDisc = Vector2.DistanceSquared(Projectile.Center, closest) <= (Radius + 10f) * (Radius + 10f);

            if (hitCenterDisc)
            {
                // Center sigil disc inflicts the full +60 Frost curse punish (+25 global + +35 bonus).
                target.AddBuff(ModContent.BuffType<Frostbite>(), 180, false);
                target.AddBuff(BuffID.Chilled, 180, false);
                FrostBuildup.Apply(target, BonusFrostBuildup);
            }
            else
            {
                // Outer cross-rays still apply Seath's standard +25 Frost via tsorcGlobalProjectile plus brief chill.
                target.AddBuff(ModContent.BuffType<Frostbite>(), 120, false);
                target.AddBuff(BuffID.Chilled, 120, false);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            glyphEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathCurseGlyph", AssetRequestMode.ImmediateLoad);
            beamEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathPrismBeam", AssetRequestMode.ImmediateLoad);
            snapRingEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathCrystalNova", AssetRequestMode.ImmediateLoad);
            cellNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/VoronoiNoise", AssetRequestMode.ImmediateLoad);
            swirlNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_07-512x512", AssetRequestMode.ImmediateLoad);
            crackNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Vein_07-512x512", AssetRequestMode.ImmediateLoad);
            impactFlare ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/T_flare8_vfx", AssetRequestMode.ImmediateLoad);

            int age = (int)Projectile.localAI[0];
            float baseAngle = Projectile.ai[0];
            float progress = MathHelper.Clamp(age / (float)TellTicks, 0f, 1f);
            bool inActiveDamage = age >= TellTicks && age < TellTicks + ActiveDamageTicks;
            bool inFadeOut = age >= TellTicks + ActiveDamageTicks;
            float active = inActiveDamage ? 1f : 0f;

            float fadeIn = MathHelper.Clamp((age + 1) / 10f, 0f, 1f);
            float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
            // Drop glyph opacity sharply once the 15-tick live window ends so "bright = hurts, dim = safe" reads immediately.
            float glyphOpacity = 0.92f * fadeIn;
            if (inFadeOut)
            {
                glyphOpacity = 0.42f * fadeOut;
            }

            float time = Main.GlobalTimeWrappedHourly + Projectile.identity * 0.31f;
            Vector2 screenCenter = Projectile.Center - Main.screenPosition;

            Vector2 drawSize = new Vector2(QuadSize, QuadSize);
            Vector2 blocks = drawSize * 0.5f;
            Texture2D primaryTex = cellNoise.Value;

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
                // 1. Center runic diamond sigil rotated by ai[0] so its 4 vertices point straight along the 4 beams.
                Effect effect = glyphEffect.Value;
                effect.CurrentTechnique = effect.Techniques["SeathCurseGlyph"];
                device.Textures[1] = swirlNoise.Value;
                device.SamplerStates[1] = SamplerState.LinearWrap;

                effect.Parameters["DarkColor"].SetValue(new Color(44, 18, 86).ToVector3());
                effect.Parameters["MidColor"].SetValue(new Color(132, 168, 250).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(242, 246, 255).ToVector3());
                effect.Parameters["Opacity"].SetValue(glyphOpacity);
                effect.Parameters["ScrollUV"].SetValue(new Vector4(time * 0.06f, -time * 0.05f, -time * 0.09f, time * 0.07f));
                effect.Parameters["InnerRadius"].SetValue(MathHelper.Lerp(0.35f, 0.05f, progress));
                effect.Parameters["InteriorGain"].SetValue(0.14f + progress * 0.24f + active * 0.52f);
                effect.Parameters["Active"].SetValue(active);
                effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
                effect.CurrentTechnique.Passes[0].Apply();

                Main.EntitySpriteDraw(
                    primaryTex,
                    screenCenter,
                    null,
                    Color.White,
                    baseAngle,
                    primaryTex.Size() * 0.5f,
                    drawSize / primaryTex.Size(),
                    SpriteEffects.None,
                    0f);

                // 2. Crisp white-violet perimeter snap ring right on the 112px hitbox during the exact 15-tick live window.
                if (inActiveDamage)
                {
                    float activeElapsed = (age - TellTicks) / (float)ActiveDamageTicks;
                    float ringAlpha = MathHelper.Lerp(1.0f, 0.45f, activeElapsed);
                    float ringDrawSize = (Radius + 36f) * 2f;
                    Vector2 ringSize = new Vector2(ringDrawSize, ringDrawSize);
                    Vector2 ringBlocks = ringSize * 0.5f;

                    Effect ringFx = snapRingEffect.Value;
                    ringFx.CurrentTechnique = ringFx.Techniques["SeathCrystalNova"];
                    device.Textures[1] = crackNoise.Value;
                    device.SamplerStates[1] = SamplerState.LinearWrap;

                    ringFx.Parameters["OuterColor"].SetValue(new Color(92, 36, 168).ToVector3());
                    ringFx.Parameters["MiddleColor"].SetValue(new Color(175, 138, 255).ToVector3());
                    ringFx.Parameters["CoreColor"].SetValue(new Color(248, 244, 255).ToVector3());
                    ringFx.Parameters["Opacity"].SetValue(ringAlpha);
                    ringFx.Parameters["Time"].SetValue(time);
                    ringFx.Parameters["DrawSize"].SetValue(ringSize);
                    ringFx.Parameters["RingRadius"].SetValue(Radius);
                    ringFx.Parameters["RingHalfThickness"].SetValue(10f);
                    ringFx.Parameters["TrailLength"].SetValue(18f);
                    ringFx.Parameters["PixelGrid"].SetValue(new Vector4(ringBlocks.X, ringBlocks.Y, 1f / ringBlocks.X, 1f / ringBlocks.Y));
                    ringFx.CurrentTechnique.Passes[0].Apply();

                    Main.EntitySpriteDraw(
                        primaryTex,
                        screenCenter,
                        null,
                        Color.White,
                        0f,
                        primaryTex.Size() * 0.5f,
                        ringSize / primaryTex.Size(),
                        SpriteEffects.None,
                        0f);
                }

                // 3. Four outward diamond-vertex curse beams: 30t subdued 11%-opacity preview -> 15t full-opacity snap -> 18t harmless fade.
                if (age >= BeamPreviewStartTick)
                {
                    float beamOpacity;
                    float beamWidthScale;
                    Vector3 beamMidColor;
                    Vector3 beamCoreColor;
                    Vector3 beamTintA;
                    Vector3 beamTintB;

                    if (age < TellTicks)
                    {
                        float previewFadeIn = MathHelper.Clamp((age - BeamPreviewStartTick + 1) / 8f, 0f, 1f);
                        beamOpacity = BeamPreviewOpacity * previewFadeIn;
                        beamWidthScale = BeamPreviewWidthScale;
                        beamMidColor = new Color(148, 136, 168).ToVector3();
                        beamCoreColor = new Color(212, 206, 224).ToVector3();
                        beamTintA = new Color(165, 132, 182).ToVector3();
                        beamTintB = new Color(138, 152, 174).ToVector3();
                    }
                    else if (inActiveDamage)
                    {
                        float snapIn = MathHelper.Clamp((age - TellTicks + 1) / 3f, 0f, 1f);
                        beamOpacity = 0.96f * snapIn;
                        beamWidthScale = MathHelper.Lerp(0.65f, 1.0f, snapIn);
                        beamMidColor = new Color(138, 88, 240).ToVector3();
                        beamCoreColor = new Color(244, 234, 255).ToVector3();
                        beamTintA = new Color(215, 105, 255).ToVector3();
                        beamTintB = new Color(88, 228, 248).ToVector3();
                    }
                    else
                    {
                        beamOpacity = 0.36f * fadeOut * fadeOut;
                        beamWidthScale = MathHelper.Lerp(0.18f, 0.65f, fadeOut);
                        beamMidColor = new Color(118, 76, 210).ToVector3();
                        beamCoreColor = new Color(210, 202, 240).ToVector3();
                        beamTintA = new Color(168, 92, 220).ToVector3();
                        beamTintB = new Color(82, 175, 220).ToVector3();
                    }

                    Vector2 beamDrawSize = new Vector2(BeamLength, BeamQuadHeight * beamWidthScale);
                    Vector2 beamBlocks = beamDrawSize * 0.5f;
                    Texture2D beamPrimaryTex = swirlNoise.Value;
                    Vector2 beamOrigin = new Vector2(0f, beamPrimaryTex.Height * 0.5f);

                    Effect beamFx = beamEffect.Value;
                    beamFx.CurrentTechnique = beamFx.Techniques["SeathPrismBeam"];
                    device.Textures[1] = detailNoise.Value;
                    device.SamplerStates[1] = SamplerState.LinearWrap;

                    beamFx.Parameters["MidColor"].SetValue(beamMidColor);
                    beamFx.Parameters["CoreColor"].SetValue(beamCoreColor);
                    beamFx.Parameters["PrismTintA"].SetValue(beamTintA);
                    beamFx.Parameters["PrismTintB"].SetValue(beamTintB);
                    beamFx.Parameters["Opacity"].SetValue(beamOpacity);
                    beamFx.Parameters["Time"].SetValue(time);
                    beamFx.Parameters["PixelGrid"].SetValue(new Vector4(beamBlocks.X, beamBlocks.Y, 1f / beamBlocks.X, 1f / beamBlocks.Y));
                    beamFx.CurrentTechnique.Passes[0].Apply();

                    for (int rayIndex = 0; rayIndex < 4; rayIndex++)
                    {
                        float rayAngle = baseAngle + rayIndex * MathHelper.PiOver2;
                        Vector2 rayDir = rayAngle.ToRotationVector2();
                        Vector2 rayStartScreen = screenCenter + rayDir * BeamStartOffset;

                        Main.EntitySpriteDraw(
                            beamPrimaryTex,
                            rayStartScreen,
                            null,
                            Color.White,
                            rayAngle,
                            beamOrigin,
                            beamDrawSize / beamPrimaryTex.Size(),
                            SpriteEffects.None,
                            0f);
                    }
                }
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

            // 4. High-contrast additive core flare: tight countdown pulse over final 15t of tell, bright snap flash on detonation.
            if (age >= TellTicks - 15 && age < TellTicks + ActiveDamageTicks)
            {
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
                    Texture2D flareTex = impactFlare.Value;
                    Vector2 flareOrigin = flareTex.Size() * 0.5f;

                    if (age < TellTicks)
                    {
                        float countdownProgress = (age - (TellTicks - 15)) / 15f;
                        float pulse = 0.55f + 0.45f * MathF.Sin(countdownProgress * MathHelper.Pi * 3f);
                        float flareScale = MathHelper.Lerp(0.28f, 0.72f, countdownProgress);
                        Color cueColor = new Color(215, 185, 255) * (0.45f * countdownProgress * pulse);

                        Main.EntitySpriteDraw(
                            flareTex,
                            screenCenter,
                            null,
                            cueColor,
                            baseAngle,
                            flareOrigin,
                            flareScale,
                            SpriteEffects.None,
                            0f);
                    }
                    else
                    {
                        float activeProgress = (age - TellTicks) / (float)ActiveDamageTicks;
                        float flashFade = MathHelper.Lerp(1.0f, 0.15f, activeProgress);
                        float flashScale = MathHelper.Lerp(1.25f, 0.85f, activeProgress);

                        Main.EntitySpriteDraw(
                            flareTex,
                            screenCenter,
                            null,
                            new Color(238, 224, 255) * flashFade,
                            baseAngle,
                            flareOrigin,
                            flashScale,
                            SpriteEffects.None,
                            0f);

                        Main.EntitySpriteDraw(
                            flareTex,
                            screenCenter,
                            null,
                            new Color(145, 225, 255) * (flashFade * 0.65f),
                            baseAngle + MathHelper.PiOver4,
                            flareOrigin,
                            flashScale * 0.75f,
                            SpriteEffects.None,
                            0f);
                    }
                }
                finally
                {
                    UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
                }
            }

            return false;
        }
    }
}
