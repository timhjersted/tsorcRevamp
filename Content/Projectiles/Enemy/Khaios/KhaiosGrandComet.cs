using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Projectiles.Dragons.StarForger.GrandComet;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.VFX;

namespace tsorcRevamp.Content.Projectiles.Enemy.Khaios
{
    /// <summary>
    /// Stage 1 &amp; 3 of the Phase 1 StarForger dragon's Grand Comet Call:
    /// Telegraphs the impact zone for 80 ticks using GrandCometZone's 3-spiral art + vibrant swirling
    /// cosmic dust arms, then on meteor impact expands a pixelated CataluminanceTrail shockwave ring
    /// with true annulus collision (inside-safe and roll-through-able).
    /// ai[0] = 0 while telegraphing, 1 once detonated.
    /// </summary>
    public class KhaiosGrandCometZone : DynamicTrail
    {
        public const int TelegraphTicks = 80;
        private const int ShockwaveDurationTicks = 96;
        private const float MaxShockwaveRadius = 540f;
        private const float AnnulusHalfThickness = 22f;

        private float shockwaveRadius;
        private int shockwaveAge;
        private bool detonated;
        private int telegraphElapsed;
        private float spiralAngle;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(GrandCometZone));

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
        }

        public override void SetDefaults()
        {
            Projectile.width = 350;
            Projectile.height = 350;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = TelegraphTicks + ShockwaveDurationTicks + 40;

            trailWidth = 28;
            trailPointLimit = 180;
            trailMaxLength = 9999999f;
            collisionPadding = 0;
            NPCSource = false;
            trailCollision = false;
            normalCollision = false;
            noFadeOut = true;
            customEffect = ModContent.Request<Effect>(
                "tsorcRevamp/Effects/CataluminanceTrailPixelated",
                AssetRequestMode.ImmediateLoad).Value;
        }

        public override bool? CanDamage()
        {
            return detonated && shockwaveAge > 2 && shockwaveAge < ShockwaveDurationTicks - 14;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (!detonated || shockwaveAge <= 2 || shockwaveAge >= ShockwaveDurationTicks - 14)
            {
                return false;
            }

            Vector2 center = Projectile.Center;
            Vector2 closest = Vector2.Clamp(
                center,
                new Vector2(targetHitbox.Left, targetHitbox.Top),
                new Vector2(targetHitbox.Right, targetHitbox.Bottom));
            float minDist = Vector2.Distance(center, closest);

            float farX = Math.Abs(targetHitbox.Left - center.X) > Math.Abs(targetHitbox.Right - center.X)
                ? targetHitbox.Left
                : targetHitbox.Right;
            float farY = Math.Abs(targetHitbox.Top - center.Y) > Math.Abs(targetHitbox.Bottom - center.Y)
                ? targetHitbox.Top
                : targetHitbox.Bottom;
            float maxDist = Vector2.Distance(center, new Vector2(farX, farY));

            bool touchesOuter = minDist <= shockwaveRadius + AnnulusHalfThickness;
            bool outsideInner = maxDist >= Math.Max(0f, shockwaveRadius - AnnulusHalfThickness);
            return touchesOuter && outsideInner;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;

            if (!detonated && Projectile.ai[0] >= 1f)
            {
                BeginShockwave();
            }

            if (!detonated)
            {
                telegraphElapsed++;
                float progress = MathHelper.Clamp(telegraphElapsed / (float)TelegraphTicks, 0f, 1f);
                spiralAngle += MathHelper.Lerp(0.025f, 0.095f, progress);

                if (!Main.dedServ)
                {
                    Lighting.AddLight(Projectile.Center, 0.45f * progress, 0.50f * progress, 1.0f * progress);

                    // 3 luminous swirling arms spiraling inward to match the 3-orb GrandCometZone graphic.
                    float armRadius = MathHelper.Lerp(155f, 22f, progress);
                    for (int i = 0; i < 6; i++)
                    {
                        int armIndex = i % 3;
                        float angle = spiralAngle + armIndex * (MathHelper.TwoPi / 3f) + Main.rand.NextFloat(-0.22f, 0.22f);
                        float radialJitter = armRadius * Main.rand.NextFloat(0.78f, 1.12f);
                        Vector2 offset = angle.ToRotationVector2() * radialJitter;
                        Vector2 tangentDir = (angle + MathHelper.PiOver2).ToRotationVector2();
                        Vector2 inwardDir = -offset.SafeNormalize(Vector2.UnitY);
                        Vector2 swirlVel = inwardDir * Main.rand.NextFloat(2.4f, 4.6f) + tangentDir * 1.4f;

                        int dustType = DustID.PurpleTorch;
                        Color dustColor = Color.Violet;
                        if (armIndex == 0)
                        {
                            dustType = DustID.GoldFlame;
                            dustColor = new Color(255, 220, 95);
                        }
                        else if (armIndex == 1)
                        {
                            dustType = DustID.BlueTorch;
                            dustColor = Color.DeepSkyBlue;
                        }

                        if (i >= 3)
                        {
                            dustType = i == 3 ? DustID.AncientLight : DustID.IceTorch;
                            dustColor = Color.LightCyan;
                        }

                        Dust spiralDust = Dust.NewDustPerfect(
                            Projectile.Center + offset,
                            dustType,
                            swirlVel,
                            20,
                            dustColor,
                            Main.rand.NextFloat(0.85f, 1.45f));
                        spiralDust.noGravity = true;
                    }

                    // Intensifying focal core spark flash in the final 24 ticks before impact.
                    if (telegraphElapsed >= TelegraphTicks - 24)
                    {
                        Dust coreFlash = Dust.NewDustPerfect(
                            Projectile.Center + Main.rand.NextVector2Circular(18f, 18f),
                            DustID.Electric,
                            Main.rand.NextVector2Circular(2.4f, 2.4f),
                            0,
                            Color.Cyan,
                            Main.rand.NextFloat(0.8f, 1.3f));
                        coreFlash.noGravity = true;
                    }
                }

                // Fallback detonation if the meteor somehow failed to reach the zone.
                if (telegraphElapsed >= TelegraphTicks + 20)
                {
                    BeginShockwave();
                }

                return;
            }

            shockwaveAge++;
            float ringProgress = MathHelper.Clamp(shockwaveAge / (float)ShockwaveDurationTicks, 0f, 1f);
            shockwaveRadius = MathHelper.Lerp(28f, MaxShockwaveRadius, ringProgress);
            fadeOut = ringProgress > 0.72f
                ? MathHelper.Clamp(1f - (ringProgress - 0.72f) / 0.28f, 0f, 1f)
                : 0.95f;

            RebuildRingTrail(shockwaveRadius);

            if (!Main.dedServ && fadeOut > 0.18f)
            {
                // Vibrant electric/azure/gold sparks riding the perimeter of the expanding shockwave ring.
                for (int i = 0; i < 8; i++)
                {
                    float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                    Vector2 radialDir = angle.ToRotationVector2();
                    Vector2 tangentDir = (angle + MathHelper.PiOver2).ToRotationVector2();
                    Vector2 ringPos = Projectile.Center + radialDir * (shockwaveRadius + Main.rand.NextFloat(-12f, 12f));
                    Vector2 sparkVel = radialDir * Main.rand.NextFloat(2.2f, 4.6f) + tangentDir * Main.rand.NextFloat(-1.6f, 1.6f);

                    int dustType = DustID.IceTorch;
                    Color dustTint = Color.DeepSkyBlue;
                    if (i % 4 == 0)
                    {
                        dustType = DustID.GoldFlame;
                        dustTint = new Color(255, 225, 100);
                    }
                    else if (i % 4 == 1)
                    {
                        dustType = DustID.BlueTorch;
                        dustTint = Color.RoyalBlue;
                    }
                    else if (i % 4 == 2)
                    {
                        dustType = DustID.Electric;
                        dustTint = Color.Cyan;
                    }

                    Dust spark = Dust.NewDustPerfect(
                        ringPos,
                        dustType,
                        sparkVel,
                        20,
                        dustTint,
                        Main.rand.NextFloat(0.8f, 1.45f));
                    spark.noGravity = true;
                }
            }

            if (shockwaveAge >= ShockwaveDurationTicks)
            {
                Projectile.Kill();
            }
        }

        private void BeginShockwave()
        {
            detonated = true;
            shockwaveAge = 0;
            shockwaveRadius = 28f;
            fadeOut = 0.96f;
            Projectile.timeLeft = ShockwaveDurationTicks + 4;
            RebuildRingTrail(shockwaveRadius);
        }

        private void RebuildRingTrail(float radius)
        {
            const int ringPoints = 72;
            trailPositions ??= new List<Vector2>(ringPoints + 1);
            trailRotations ??= new List<float>(ringPoints + 1);
            trailPositions.Clear();
            trailRotations.Clear();

            for (int i = 0; i <= ringPoints; i++)
            {
                float angle = MathHelper.TwoPi * i / ringPoints;
                trailPositions.Add(Projectile.Center + angle.ToRotationVector2() * radius);
                trailRotations.Add(angle + MathHelper.PiOver2);
            }

            trailCurrentLength = MathHelper.TwoPi * radius;
            initialized = true;
        }

        public override void SetEffectParameters(Effect effect)
        {
            visualizeTrail = false;
            trailWidth = 30;

            Color primaryColor = new Color(0.24f, 0.56f, 1.0f);
            Color secondaryColor = new Color(0.95f, 0.80f, 0.25f);

            effect.Parameters["noiseTexture"].SetValue(tsorcRevamp.NoiseWavy);
            effect.Parameters["fadeOut"].SetValue(fadeOut);
            effect.Parameters["finalStand"].SetValue(1f);
            effect.Parameters["time"].SetValue(Main.GlobalTimeWrappedHourly);
            effect.Parameters["shaderColor"].SetValue(primaryColor.ToVector4());
            effect.Parameters["shaderColor2"].SetValue(secondaryColor.ToVector4());
            effect.Parameters["length"].SetValue(MathF.Max(64f, trailCurrentLength));

            float pixelBlocksX = MathF.Max(1f, trailCurrentLength / 2f);
            float pixelBlocksY = MathF.Max(1f, trailWidth / 2f);
            effect.Parameters["PixelGrid"]?.SetValue(
                new Vector4(pixelBlocksX, pixelBlocksY, 1f / pixelBlocksX, 1f / pixelBlocksY));
            effect.Parameters["WorldViewProjection"].SetValue(GetWorldViewProjectionMatrix());
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (detonated)
            {
                base.PreDraw(ref lightColor);
                return false;
            }

            // DynamicTrail runs PreDraw twice; only draw the spiral telegraph sprite in the normal pass.
            if (additiveContext)
            {
                return false;
            }

            Texture2D zoneTexture = TextureAssets.Projectile[Projectile.type].Value;
            float progress = MathHelper.Clamp(telegraphElapsed / (float)TelegraphTicks, 0f, 1f);
            float pulse = 0.88f + 0.12f * MathF.Sin(Main.GlobalTimeWrappedHourly * 11f);
            float alpha = MathHelper.Lerp(0.22f, 0.94f, progress) * pulse;
            float drawScale = MathHelper.Lerp(0.50f, 0.84f, progress);
            Vector2 drawPos = Projectile.Center - Main.screenPosition;
            Vector2 origin = zoneTexture.Size() * 0.5f;

            // Additive cosmic outer glow pass behind the crisp gold-and-violet 3-spiral rune.
            Color glowTint = new Color(130, 150, 255, 0) * (alpha * 0.55f);
            Main.EntitySpriteDraw(
                zoneTexture,
                drawPos,
                null,
                glowTint,
                spiralAngle,
                origin,
                drawScale * 1.07f,
                SpriteEffects.None,
                0);

            Main.EntitySpriteDraw(
                zoneTexture,
                drawPos,
                null,
                Color.White * alpha,
                spiralAngle,
                origin,
                drawScale,
                SpriteEffects.None,
                0);

            return false;
        }
    }

    /// <summary>
    /// Stage 2 of the Phase 1 StarForger dragon's Grand Comet Call:
    /// Descending cosmic meteor aimed cleanly into its paired KhaiosGrandCometZone.
    /// Detonates into a cluster of in-place DarkExplosionX blasts, arcing AzureBlaze flames,
    /// a layered cosmic starburst, and triggers the zone's expanding shockwave ring.
    /// ai[0] = target X, ai[1] = target Y, ai[2] = zone projectile index.
    /// </summary>
    public class KhaiosGrandCometMeteor : ModProjectile
    {
        private const int DescentTicks = 44;
        private const float BlastClusterRadiusPixels = 140f;

        private int elapsedTicks;
        private Vector2 startPosition;
        private bool detonated;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(GrandCometProjectile));

        public override void SetStaticDefaults()
        {
            Main.projFrames[Projectile.type] = 4;
            ProjectileID.Sets.DrawScreenCheckFluff[Projectile.type] = 2400;
        }

        public override void SetDefaults()
        {
            Projectile.width = 84;
            Projectile.height = 84;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = DescentTicks + 12;
        }

        public override void AI()
        {
            Vector2 targetPos = new Vector2(Projectile.ai[0], Projectile.ai[1]);

            if (elapsedTicks == 0)
            {
                startPosition = Projectile.Center;
            }

            elapsedTicks++;
            float progress = MathHelper.Clamp(elapsedTicks / (float)DescentTicks, 0f, 1f);
            float eased = progress * progress;

            Vector2 previousPos = Projectile.Center;
            Projectile.Center = Vector2.Lerp(startPosition, targetPos, eased);
            Vector2 travelDelta = Projectile.Center - previousPos;
            Projectile.velocity = Vector2.Zero;

            if (travelDelta.LengthSquared() > 0.01f)
            {
                Projectile.rotation = travelDelta.ToRotation() - MathHelper.PiOver4;
            }

            Projectile.frameCounter++;
            if (Projectile.frameCounter >= 4)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Projectile.type];
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.75f, 0.80f, 1.0f);

                // Blazing interpolated comet wake streaming cleanly behind the descending meteor.
                for (int i = 0; i < 7; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / 7f;
                    Vector2 trailPos = Projectile.Center
                        - travelDelta * stepFraction
                        + Main.rand.NextVector2Circular(26f, 26f);

                    int dustType = DustID.BlueTorch;
                    Color tint = Color.DeepSkyBlue;
                    float minScale = 1.0f;
                    float maxScale = 1.65f;

                    if (i == 0 || i == 3)
                    {
                        dustType = DustID.GoldFlame;
                        tint = new Color(255, 225, 100);
                    }
                    else if (i == 1 || i == 4)
                    {
                        dustType = DustID.IceTorch;
                        tint = Color.Cyan;
                    }
                    else if (i == 2)
                    {
                        dustType = DustID.ShadowbeamStaff;
                        tint = Color.MediumPurple;
                    }
                    else if (i == 6)
                    {
                        dustType = DustID.AncientLight;
                        tint = Color.White;
                        minScale = 0.7f;
                        maxScale = 1.15f;
                    }

                    Dust trailDust = Dust.NewDustPerfect(
                        trailPos,
                        dustType,
                        -travelDelta * 0.16f + Main.rand.NextVector2Circular(1.8f, 1.8f),
                        20,
                        tint,
                        Main.rand.NextFloat(minScale, maxScale));
                    trailDust.noGravity = true;
                }
            }

            if (progress >= 1f)
            {
                TriggerImpact();
                Projectile.Kill();
            }
        }

        public override void OnKill(int timeLeft)
        {
            TriggerImpact();
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            int frameHeight = texture.Height / Main.projFrames[Projectile.type];
            Rectangle frame = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = frame.Size() * 0.5f;
            Vector2 drawPos = Projectile.Center - Main.screenPosition;

            // Additive azure-gold halo behind the falling comet sprite.
            Main.EntitySpriteDraw(
                texture,
                drawPos,
                frame,
                new Color(120, 195, 255, 0) * 0.55f,
                Projectile.rotation,
                origin,
                0.66f,
                SpriteEffects.None,
                0);

            Main.EntitySpriteDraw(
                texture,
                drawPos,
                frame,
                Color.White,
                Projectile.rotation,
                origin,
                0.56f,
                SpriteEffects.None,
                0);

            return false;
        }

        private void TriggerImpact()
        {
            if (detonated)
            {
                return;
            }

            detonated = true;

            int zoneIndex = (int)Projectile.ai[2];
            if (zoneIndex >= 0 && zoneIndex < Main.maxProjectiles)
            {
                Projectile zone = Main.projectile[zoneIndex];
                if (zone.active && zone.type == ModContent.ProjectileType<KhaiosGrandCometZone>())
                {
                    zone.ai[0] = 1f;
                    zone.netUpdate = true;
                }
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(
                    new SoundStyle("tsorcRevamp/Sounds/DarkSouls/explosion-wind-tail") with { Volume = 0.65f, Pitch = -0.10f },
                    Projectile.Center);
                SoundEngine.PlaySound(
                    SoundID.DD2_ExplosiveTrapExplode with { Volume = 0.45f, Pitch = 0.15f },
                    Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 8f, 20, distanceFalloff: 850f);

                // Layer 1 (50 motes): blazing azure & violet core shock burst.
                for (int i = 0; i < 50; i++)
                {
                    int dustType = DustID.BlueTorch;
                    Color tint = Color.DeepSkyBlue;
                    if (i % 3 == 0)
                    {
                        dustType = DustID.ShadowbeamStaff;
                        tint = Color.MediumPurple;
                    }
                    else if (i % 3 == 1)
                    {
                        dustType = DustID.IceTorch;
                        tint = Color.Cyan;
                    }

                    Vector2 burstVel = Main.rand.NextVector2Circular(11f, 11f);
                    Dust core = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(34f, 34f),
                        dustType,
                        burstVel,
                        15,
                        tint,
                        Main.rand.NextFloat(1.05f, 1.6f));
                    core.noGravity = true;
                }

                // Layer 2 (45 motes): high-speed golden starlight & electric starburst rays.
                for (int i = 0; i < 45; i++)
                {
                    float rayAngle = Main.rand.NextFloat(MathHelper.TwoPi);
                    Vector2 rayVel = rayAngle.ToRotationVector2() * Main.rand.NextFloat(5.5f, 14.5f);
                    int dustType = DustID.GoldFlame;
                    Color tint = new Color(255, 225, 100);
                    if (i % 3 == 1)
                    {
                        dustType = DustID.Electric;
                        tint = Color.Cyan;
                    }
                    else if (i % 3 == 2)
                    {
                        dustType = DustID.AncientLight;
                        tint = Color.White;
                    }

                    Dust ray = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(16f, 16f),
                        dustType,
                        rayVel,
                        5,
                        tint,
                        Main.rand.NextFloat(0.75f, 1.35f));
                    ray.noGravity = true;
                }

                // Layer 3 (45 motes): upward fountain shower of glowing sparks raining back down over the crater.
                for (int i = 0; i < 45; i++)
                {
                    int dustType = DustID.IceTorch;
                    Color tint = Color.DeepSkyBlue;
                    if (i % 3 == 0)
                    {
                        dustType = DustID.PurpleTorch;
                        tint = Color.Violet;
                    }
                    else if (i % 3 == 1)
                    {
                        dustType = DustID.GoldFlame;
                        tint = new Color(255, 220, 95);
                    }

                    Vector2 showerVel = new Vector2(Main.rand.NextFloat(-8.5f, 8.5f), Main.rand.NextFloat(-10.5f, -2.5f));
                    Dust ember = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(44f, 24f),
                        dustType,
                        showerVel,
                        20,
                        tint,
                        Main.rand.NextFloat(0.95f, 1.65f));
                    ember.noGravity = false;
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int blastDamage = (int)(Projectile.damage * 0.85f);
                int flameDamage = (int)(Projectile.damage * 0.78f);

                // Central blue-white Descent-style blast (damages for its first 10 ticks) right at the impact point.
                Projectile.NewProjectile(
                    Projectile.GetSource_FromThis(),
                    Projectile.Center,
                    Vector2.Zero,
                    ModContent.ProjectileType<KhaiosCometBlast>(),
                    blastDamage,
                    3f,
                    Main.myPlayer);

                // 6 staggered DarkExplosionX blasts exploding in place spread throughout the initial blast radius.
                const int clusterCount = 6;
                float baseAngle = Main.rand.NextFloat(MathHelper.TwoPi);
                for (int i = 0; i < clusterCount; i++)
                {
                    float angle = baseAngle + (MathHelper.TwoPi * i / clusterCount) + Main.rand.NextFloat(-0.24f, 0.24f);
                    float radius = Main.rand.NextFloat(64f, BlastClusterRadiusPixels);
                    Vector2 blastPos = Projectile.Center + angle.ToRotationVector2() * radius;
                    float staggerDelay = 4f + i * 3f + Main.rand.NextFloat(0f, 2.5f);
                    float blastScale = Main.rand.NextFloat(1.10f, 1.45f);

                    Projectile.NewProjectile(
                        Projectile.GetSource_FromThis(),
                        blastPos,
                        Vector2.Zero,
                        ModContent.ProjectileType<DarkExplosionX>(),
                        blastDamage,
                        2.5f,
                        Main.myPlayer,
                        staggerDelay,
                        blastScale);
                }

                // 23 rotating AzureBlaze flames arcing up and back down. The first 9 are the close fan (-158 to -22 deg,
                // 6.5-12.5 px/t, landing within ~400px). The other 14, 7 per side, are lobbed far: each solves its launch
                // speed for a landing distance spread evenly from 500px out to 1000px, ~30 tiles past the close fan.
                // Range ~ v^2 sin(2a) / g with g = 0.24; x1.12 makes up for the 0.994/t horizontal drag.
                // Each flame is penetrate 1 and players get 40t immunity per hit, so one shower can't stack hits.
                const int nearBlazeCount = 9;
                const int farBlazesPerSide = 7;
                const float blazeGravity = 0.24f;
                const float nearestFarLanding = 500f;
                const float farthestFarLanding = 1000f;
                int blazeCount = nearBlazeCount + farBlazesPerSide * 2;
                for (int i = 0; i < blazeCount; i++)
                {
                    float spreadAngle;
                    float launchSpeed;

                    if (i < nearBlazeCount)
                    {
                        float fanProgress = i / (float)(nearBlazeCount - 1);
                        spreadAngle = MathHelper.Lerp(-2.75f, -0.39f, fanProgress) + Main.rand.NextFloat(-0.06f, 0.06f);
                        launchSpeed = Main.rand.NextFloat(6.5f, 12.5f);
                    }
                    else
                    {
                        int farIndex = i - nearBlazeCount;
                        int sideSign = 1;
                        if (farIndex % 2 == 1)
                        {
                            sideSign = -1;
                        }

                        float farProgress = (farIndex / 2) / (float)(farBlazesPerSide - 1);
                        float landingDistance = MathHelper.Lerp(nearestFarLanding, farthestFarLanding, farProgress) + Main.rand.NextFloat(-30f, 30f);
                        float elevation = Main.rand.NextFloat(0.62f, 0.82f);
                        float rangeSpeed = MathF.Sqrt(landingDistance * blazeGravity / MathF.Sin(2f * elevation));
                        launchSpeed = rangeSpeed * 1.12f;

                        // Elevation above level on the chosen side: right = -elevation, left = -(pi - elevation).
                        spreadAngle = -elevation;
                        if (sideSign < 0)
                        {
                            spreadAngle = -(MathHelper.Pi - elevation);
                        }
                    }

                    Vector2 blazeVelocity = spreadAngle.ToRotationVector2() * launchSpeed;
                    Vector2 launchPos = Projectile.Center + new Vector2(Main.rand.NextFloat(-40f, 40f), Main.rand.NextFloat(-14f, 8f));
                    float blazeScale = Main.rand.NextFloat(0.64f, 0.88f);

                    Projectile.NewProjectile(
                        Projectile.GetSource_FromThis(),
                        launchPos,
                        blazeVelocity,
                        ModContent.ProjectileType<AzureBlaze>(),
                        flameDamage,
                        2.5f,
                        Main.myPlayer,
                        blazeScale);
                }
            }
        }
    }

    /// <summary>
    /// Blue-white copy of Gwyn's Descent of the Sun impact (GwynDescentColumn impact mode) for the Grand Comet: smoke
    /// flipbook, ground cracks + flare, nine light rays, the azure fire flipbook and the GwynSolarColumn shader rising
    /// 760px from the impact, recoloured through the shader's colour parameters. Unlike Gwyn's, it deals damage: a
    /// 220px circle around the impact for its first 10 ticks (the fireball draws ~25% wider than that).
    /// </summary>
    public class KhaiosCometBlast : ModProjectile
    {
        private const int Lifetime = 68;
        private const int ColumnHeight = 760;
        private const int DamageTicks = 10;
        private const float HitRadius = 110f;
        private const string TextureRoot = "tsorcRevamp/Textures/Noise/";

        private static readonly Color DeepBlue = new Color(20, 70, 255);
        private static readonly Color SkyBlue = new Color(90, 185, 255);
        private static readonly Color IceWhite = new Color(225, 245, 255);

        private static Asset<Effect> solarColumnEffect;
        private static Asset<Texture2D> solarFlowNoise;
        private static Asset<Texture2D> azureFireFlipbook;
        private static Asset<Texture2D> smokeFlipbook;
        private static Asset<Texture2D> impactFlare;
        private static Asset<Texture2D> groundCracks;
        private static Asset<Texture2D> windStreak;

        private float Age => Projectile.localAI[0];

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Projectile.type] = 1600;
        }

        public override void SetDefaults()
        {
            // Broadphase box just encloses the 220px circle; Colliding does the real round test.
            Projectile.width = (int)(HitRadius * 2f);
            Projectile.height = (int)(HitRadius * 2f);
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = Lifetime;
        }

        public override bool ShouldUpdatePosition() => false;

        // ai[0] = 1 marks a visual-only copy (Khaios's phase-one death), which never deals damage.
        public override bool? CanDamage() => Age <= DamageTicks && Projectile.ai[0] == 0f;

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 nearestPoint = new Vector2(
                MathHelper.Clamp(Projectile.Center.X, targetHitbox.Left, targetHitbox.Right),
                MathHelper.Clamp(Projectile.Center.Y, targetHitbox.Top, targetHitbox.Bottom));
            float distanceSquared = Vector2.DistanceSquared(Projectile.Center, nearestPoint);
            return distanceSquared <= HitRadius * HitRadius;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Frostburn2, 4 * 60);
        }

        public override void AI()
        {
            Projectile.localAI[0]++;
            float columnFade = ColumnFade(Age);

            for (int segment = 0; segment < 5; segment++)
            {
                Vector2 lightPosition = Projectile.Center - Vector2.UnitY * (ColumnHeight * (segment + 0.5f) / 5f);
                Lighting.AddLight(lightPosition, 0.30f * columnFade, 0.70f * columnFade, 1.25f * columnFade);
            }

            if (Main.dedServ || Age >= 46f)
            {
                return;
            }

            // Rising embers off the blast (body), a white glint (sparks), tinted haze every 3rd tick (atmosphere).
            for (int i = 0; i < 3; i++)
            {
                Vector2 emberPosition = Projectile.Center + new Vector2(Main.rand.NextFloat(-105f, 105f), Main.rand.NextFloat(-35f, 6f));
                Vector2 emberVelocity = new Vector2(Main.rand.NextFloat(-2.4f, 2.4f), Main.rand.NextFloat(-8f, -3f));
                int emberType = DustID.IceTorch;
                if (i == 1)
                {
                    emberType = DustID.BlueTorch;
                }

                Dust ember = Dust.NewDustPerfect(emberPosition, emberType, emberVelocity, 40, Color.White, Main.rand.NextFloat(1.0f, 1.6f));
                ember.noGravity = true;
            }

            Dust glint = Dust.NewDustPerfect(
                Projectile.Center + Main.rand.NextVector2Circular(80f, 40f),
                DustID.AncientLight,
                new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), Main.rand.NextFloat(-9f, -4f)),
                0,
                IceWhite,
                Main.rand.NextFloat(0.6f, 0.95f));
            glint.noGravity = true;

            if ((int)Age % 3 == 0)
            {
                Dust haze = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(90f, 30f),
                    DustID.Smoke,
                    new Vector2(Main.rand.NextFloat(-1f, 1f), Main.rand.NextFloat(-2.2f, -0.6f)),
                    150,
                    new Color(70, 110, 170),
                    Main.rand.NextFloat(0.55f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
                haze.noGravity = true;
                haze.noLight = true; // dust-lint: ok (billowing background haze)
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            solarColumnEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/GwynSolarColumn", AssetRequestMode.ImmediateLoad);
            solarFlowNoise ??= ModContent.Request<Texture2D>(TextureRoot + "T_CloudNoise_Tiled", AssetRequestMode.ImmediateLoad);
            azureFireFlipbook ??= ModContent.Request<Texture2D>(TextureRoot + "T_fire_flipbook4_sm_Azure", AssetRequestMode.ImmediateLoad);
            smokeFlipbook ??= ModContent.Request<Texture2D>(TextureRoot + "T_smoke41_flipbook", AssetRequestMode.ImmediateLoad);
            impactFlare ??= ModContent.Request<Texture2D>(TextureRoot + "T_flare8_vfx", AssetRequestMode.ImmediateLoad);
            groundCracks ??= ModContent.Request<Texture2D>(TextureRoot + "T_Cracks336", AssetRequestMode.ImmediateLoad);
            windStreak ??= ModContent.Request<Texture2D>(TextureRoot + "T_Windstreak3", AssetRequestMode.ImmediateLoad);

            float columnFade = ColumnFade(Age);
            float smokeFade = MathHelper.Clamp(Age / 9f, 0f, 1f) * MathHelper.Clamp((68f - Age) / 24f, 0f, 1f);
            Vector2 drawPosition = Projectile.Center - Main.screenPosition;

            // ── Smoke (alpha-blended, under the emissive layers): 4 slate-blue flipbook puffs drifting up. 8x8 sheet.
            if (smokeFade > 0f)
            {
                Texture2D smoke = smokeFlipbook.Value;
                int smokeFrameWidth = smoke.Width / 8;
                int smokeFrameHeight = smoke.Height / 8;
                for (int i = 0; i < 4; i++)
                {
                    int frame = Math.Min(63, (int)(Age * 0.82f) + i * 5);
                    Rectangle smokeSource = new Rectangle(frame % 8 * smokeFrameWidth, frame / 8 * smokeFrameHeight, smokeFrameWidth, smokeFrameHeight);
                    float side = i - 1.5f;
                    Vector2 smokePosition = drawPosition + new Vector2(side * 45f, -42f - Age * (1.0f + i * 0.08f));
                    float smokeScale = 0.62f + i * 0.08f + Age * 0.006f;
                    Color smokeColor = new Color(46, 64, 98, 205) * (smokeFade * 0.78f);
                    SpriteEffects smokeFlip = SpriteEffects.None;
                    if (i % 2 == 1)
                    {
                        smokeFlip = SpriteEffects.FlipHorizontally;
                    }

                    Main.EntitySpriteDraw(smoke, smokePosition, smokeSource, smokeColor, side * 0.055f,
                        new Vector2(smokeFrameWidth, smokeFrameHeight) * 0.5f, smokeScale, smokeFlip, 0);
                }
            }

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.Additive, SamplerState.LinearWrap,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);

            try
            {
                // ── Ground mark: cracks squashed flat + a flattened flare, both growing slowly.
                float markScale = 1.05f + Age * 0.008f;
                Texture2D cracks = groundCracks.Value;
                Texture2D flare = impactFlare.Value;
                Main.EntitySpriteDraw(cracks, drawPosition + new Vector2(0f, 3f), null, DeepBlue * (columnFade * 0.72f),
                    0f, cracks.Size() * 0.5f, new Vector2(0.62f, 0.16f) * markScale, SpriteEffects.None, 0);
                Main.EntitySpriteDraw(flare, drawPosition - new Vector2(0f, 12f), null, IceWhite * Math.Min(1f, columnFade),
                    MathHelper.PiOver4, flare.Size() * 0.5f, new Vector2(0.68f, 0.25f) * markScale, SpriteEffects.None, 0);

                // ── Nine light rays fanned +-1.25 rad, lengths varied by a sine so they don't read as a comb.
                Texture2D rays = windStreak.Value;
                Vector2 rayOrigin = new Vector2(rays.Width * 0.5f, rays.Height);
                for (int i = 0; i < 9; i++)
                {
                    float rayRotation = MathHelper.Lerp(-1.25f, 1.25f, i / 8f);
                    float rayLength = 0.58f + 0.28f * (float)Math.Sin((i + 1) * 2.17f);
                    SpriteEffects rayFlip = SpriteEffects.None;
                    if (i % 2 == 1)
                    {
                        rayFlip = SpriteEffects.FlipHorizontally;
                    }

                    Main.EntitySpriteDraw(rays, drawPosition - new Vector2(0f, 12f), null, SkyBlue * (columnFade * 0.42f),
                        rayRotation, rayOrigin, new Vector2(0.32f, rayLength), rayFlip, 0);
                }

                // ── Azure fireball: 5x5 flipbook, first 50 ticks, centred on the impact and growing 1.8%/tick.
                if (Age <= 50f && columnFade > 0f)
                {
                    Texture2D fire = azureFireFlipbook.Value;
                    int fireFrameWidth = fire.Width / 5;
                    int fireFrameHeight = fire.Height / 5;
                    int fireFrame = Math.Min(24, (int)(Age * 0.52f));
                    Rectangle fireSource = new Rectangle(fireFrame % 5 * fireFrameWidth, fireFrame / 5 * fireFrameHeight, fireFrameWidth, fireFrameHeight);
                    float fireScale = 1.0f + Age * 0.018f;
                    Main.EntitySpriteDraw(fire, drawPosition, fireSource, Color.White * Math.Min(1f, columnFade * 1.15f), 0f,
                        new Vector2(fireFrameWidth, fireFrameHeight) * 0.5f, fireScale, SpriteEffects.None, 0);
                }

                // ── Solar column shader, blue-white: 255px wide, 760px tall, rotated to rise from the impact.
                if (columnFade > 0f)
                {
                    Effect effect = solarColumnEffect.Value;
                    Rectangle columnSource = new Rectangle(0, 0, ColumnHeight, 255);
                    GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
                    Texture previousTexture = graphicsDevice.Textures[1];
                    SamplerState previousSampler = graphicsDevice.SamplerStates[1];

                    try
                    {
                        graphicsDevice.Textures[1] = solarFlowNoise.Value;
                        graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;

                        effect.Parameters["OuterColor"].SetValue(DeepBlue.ToVector3());
                        effect.Parameters["MiddleColor"].SetValue(SkyBlue.ToVector3());
                        effect.Parameters["CoreColor"].SetValue(IceWhite.ToVector3());
                        effect.Parameters["Opacity"].SetValue(columnFade);
                        effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);
                        effect.Parameters["DrawSize"].SetValue(columnSource.Size());
                        effect.Parameters["PrimaryTextureSize"].SetValue(tsorcRevamp.NoiseTurbulent.Size());
                        effect.Parameters["EdgeTurbulence"].SetValue(0.62f);
                        effect.Parameters["CoreStrength"].SetValue(1.45f);
                        effect.CurrentTechnique.Passes[0].Apply();

                        Main.EntitySpriteDraw(tsorcRevamp.NoiseTurbulent, drawPosition, columnSource, Color.White,
                            -MathHelper.PiOver2, new Vector2(0f, columnSource.Height * 0.5f), 1f, SpriteEffects.None, 0);
                    }
                    finally
                    {
                        graphicsDevice.Textures[1] = previousTexture;
                        graphicsDevice.SamplerStates[1] = previousSampler;
                    }
                }
            }
            finally
            {
                UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            }

            return false;
        }

        // Fades in over 5 ticks and out over ticks 36-54 (same envelope as Gwyn's Descent column).
        private static float ColumnFade(float age)
        {
            float fadeIn = MathHelper.Clamp(age / 5f, 0f, 1f);
            float fadeOut = MathHelper.Clamp((54f - age) / 18f, 0f, 1f);
            return fadeIn * fadeOut;
        }
    }
}
