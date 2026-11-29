using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    /// <summary>
    /// Hostile swirling azure flame that pops upward from cosmic blasts, rotates in mid-air,
    /// and arcs down under gravity leaving a blazing sapphire trail (autoloads AzureBlaze.png).
    /// ai[0] = optional scale multiplier (defaults to 0.78f when &lt;= 0.05f).
    /// </summary>
    public class AzureBlaze : ModProjectile
    {
        private const int FrameCount = 5;
        private const float GravityPerTick = 0.24f;
        private const float MaxFallSpeed = 13.5f;
        private const int TileGraceTicks = 14;
        private const int LifetimeTicks = 150;

        // Looping flame draw: 3 copies of the 5-frame sheet, each running its own 36t life (fade in small at frame 0,
        // grow and spin up to frame 4, then fade out large). Staggered by a third of a cycle, so a new flame is always
        // swelling inside the one that is dying and the blaze never pops.
        private const int FlameLayerCount = 3;
        private const int FlameCycleTicks = 36;
        private const float FlameGrowFraction = 0.7f;
        private const float FlameFadeInFraction = 0.12f;
        private const float FlameFadeOutStart = 0.65f;

        private static readonly SoundStyle SplashSound = SoundID.Item20 with
        {
            Volume = 0.24f,
            Pitch = 0.25f,
            PitchVariance = 0.16f,
            MaxInstances = 4,
        };

        private bool initialized;
        private int elapsedTicks;
        private float spinSpeed;
        // Set by OnTileCollide on every machine (tile collision runs everywhere), so OnKill can play the ground burst.
        private bool hitGround;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Projectile.type] = FrameCount;
        }

        public override void SetDefaults()
        {
            Projectile.width = 34;
            Projectile.height = 34;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = LifetimeTicks;
        }

        public override void AI()
        {
            if (!initialized)
            {
                initialized = true;
                Projectile.scale = Projectile.ai[0] > 0.05f ? Projectile.ai[0] : 0.78f;
                float spinSign = Projectile.velocity.X >= 0f ? 1f : -1f;
                spinSpeed = spinSign * Main.rand.NextFloat(0.12f, 0.19f);
                Projectile.rotation = Main.rand.NextFloat(MathHelper.TwoPi);
            }

            elapsedTicks++;

            // Enable tile collision once the flame finishes popping upward so ground-level blasts never clip instantly.
            if (elapsedTicks >= TileGraceTicks || Projectile.velocity.Y > 0.5f)
            {
                Projectile.tileCollide = true;
            }

            Projectile.velocity.Y = Math.Min(MaxFallSpeed, Projectile.velocity.Y + GravityPerTick);
            Projectile.velocity.X *= 0.994f;
            Projectile.rotation += spinSpeed;

            // Frames are picked per flame layer in PreDraw; see FlameLayerCount.

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.22f, 0.58f, 1.0f);

                // Launch puff on the first tick (runs on every client): 10 blue fire motes + 5 white-cyan sparks.
                if (elapsedTicks == 1)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        int puffType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                        Vector2 puffVelocity = Projectile.velocity * Main.rand.NextFloat(0.1f, 0.35f) + Main.rand.NextVector2Circular(2.4f, 2.4f);
                        Dust puff = Dust.NewDustPerfect(Projectile.Center, puffType, puffVelocity, 25, Color.DeepSkyBlue, Main.rand.NextFloat(1.0f, 1.5f));
                        puff.noGravity = true;
                    }

                    for (int i = 0; i < 5; i++)
                    {
                        Dust puffSpark = Dust.NewDustPerfect(Projectile.Center, DustID.Electric, Main.rand.NextVector2Circular(4.5f, 4.5f), 0, Color.LightCyan, Main.rand.NextFloat(0.6f, 0.9f));
                        puffSpark.noGravity = true;
                    }
                }

                // Interpolated azure flame wake: 4 motes/t along the step (<= 13.5 px/t -> ~3.4px gaps).
                const int trailMotesPerTick = 4;
                for (int i = 0; i < trailMotesPerTick; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / trailMotesPerTick;
                    Vector2 trailPos = Projectile.Center
                        - Projectile.velocity * stepFraction
                        + Main.rand.NextVector2Circular(11f * Projectile.scale, 11f * Projectile.scale);
                    int dustType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Color dustTint = i % 2 == 0 ? Color.RoyalBlue : Color.DeepSkyBlue;
                    Dust fireTrail = Dust.NewDustPerfect(
                        trailPos,
                        dustType,
                        -Projectile.velocity * 0.14f + Main.rand.NextVector2Circular(1.2f, 1.2f),
                        25,
                        dustTint,
                        Main.rand.NextFloat(0.95f, 1.45f));
                    fireTrail.noGravity = true;
                }

                // Bright foreground cyan glint riding the spinning flame core.
                int glintType = Main.rand.NextBool(3) ? DustID.Electric : DustID.Frost;
                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(8f, 8f),
                    glintType,
                    -Projectile.velocity * 0.08f + Main.rand.NextVector2Circular(1.4f, 1.4f),
                    10,
                    Color.LightCyan,
                    Main.rand.NextFloat(0.65f, 0.95f));
                glint.noGravity = true;

                // Background: a billowing blue haze mote every 2nd tick, spawned small and grown via fadeIn.
                if (elapsedTicks % 2 == 0)
                {
                    Dust haze = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(10f, 10f),
                        DustID.Smoke,
                        -Projectile.velocity * 0.05f + Main.rand.NextVector2Circular(0.6f, 0.6f),
                        150,
                        new Color(60, 110, 220),
                        Main.rand.NextFloat(0.55f, 0.8f));
                    haze.noGravity = true;
                    haze.noLight = true;
                    haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                }
            }
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            hitGround = true;
            return true;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Frostburn, 180);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SplashSound, Projectile.Center);

            // Ground contact gets a much bigger burst on top of the normal splash: 30 body motes thrown up and out,
            // 16 sapphire flames skating along the floor both ways, 12 extra sparks, 14 billowing blue haze.
            if (hitGround)
            {
                for (int i = 0; i < 30; i++)
                {
                    int groundType = i % 3 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Vector2 groundVelocity = new Vector2(Main.rand.NextFloat(-6f, 6f), -Main.rand.NextFloat(1.5f, 7.5f));
                    Dust groundFlame = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(14f, 6f),
                        groundType,
                        groundVelocity,
                        20,
                        Color.DeepSkyBlue,
                        Main.rand.NextFloat(1.0f, 1.6f));
                    groundFlame.noGravity = true;
                }

                for (int i = 0; i < 16; i++)
                {
                    float side = i % 2 == 0 ? 1f : -1f;
                    Vector2 skateVelocity = new Vector2(side * Main.rand.NextFloat(3.5f, 8f), -Main.rand.NextFloat(0.2f, 1.4f));
                    Dust floorFlame = Dust.NewDustPerfect(Projectile.Bottom + new Vector2(0f, -4f), DustID.IceTorch, skateVelocity, 15, Color.LightSkyBlue, Main.rand.NextFloat(0.95f, 1.4f));
                    floorFlame.noGravity = true;
                }

                for (int i = 0; i < 12; i++)
                {
                    Dust groundSpark = Dust.NewDustPerfect(Projectile.Center, DustID.Electric, Main.rand.NextVector2Circular(8f, 8f), 0, Color.LightCyan, Main.rand.NextFloat(0.6f, 0.95f));
                    groundSpark.noGravity = true;
                }

                for (int i = 0; i < 14; i++)
                {
                    Dust groundHaze = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(22f, 8f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-1.8f, 1.8f), -Main.rand.NextFloat(0.4f, 1.6f)),
                        150,
                        new Color(60, 110, 220),
                        Main.rand.NextFloat(0.55f, 0.8f));
                    groundHaze.noGravity = true;
                    groundHaze.noLight = true;
                    groundHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.7f);
                }
            }

            // Midground sapphire flame splash fanning outward and upward on impact.
            for (int i = 0; i < 24; i++)
            {
                Vector2 splashVel = Main.rand.NextVector2Circular(5.4f, 5.4f) + new Vector2(0f, -1.4f);
                Dust flameSplash = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(10f, 10f),
                    DustID.IceTorch,
                    splashVel,
                    20,
                    Color.DeepSkyBlue,
                    Main.rand.NextFloat(0.95f, 1.55f));
                flameSplash.noGravity = i % 3 != 0;
            }

            // Deep royal-blue secondary fire wave.
            for (int i = 0; i < 12; i++)
            {
                Vector2 deepVel = Main.rand.NextVector2Circular(4.2f, 4.2f) + new Vector2(0f, -1.0f);
                Dust deepFlame = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(8f, 8f),
                    DustID.BlueTorch,
                    deepVel,
                    25,
                    Color.RoyalBlue,
                    Main.rand.NextFloat(1.0f, 1.55f));
                deepFlame.noGravity = true;
            }

            // Foreground electric cyan sparks popping cleanly off the splash.
            for (int i = 0; i < 10; i++)
            {
                Vector2 sparkVel = Main.rand.NextVector2Circular(6.5f, 6.5f);
                Dust electricSpark = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(6f, 6f),
                    DustID.Electric,
                    sparkVel,
                    0,
                    Color.LightCyan,
                    Main.rand.NextFloat(0.7f, 1.1f));
                electricSpark.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            int frameHeight = texture.Height / FrameCount;
            Vector2 drawPos = Projectile.Center - Main.screenPosition;

            float fadeAlpha = 1f;
            if (Projectile.timeLeft < 14)
            {
                fadeAlpha = MathHelper.Clamp(Projectile.timeLeft / 14f, 0f, 1f);
            }

            // One flame drawn as FlameLayerCount looping copies. Layer k starts k/3 of a cycle late, so the blaze
            // launches as a single small flame and the other two swell in behind it.
            int layerStagger = FlameCycleTicks / FlameLayerCount;
            for (int layer = 0; layer < FlameLayerCount; layer++)
            {
                int layerAge = elapsedTicks - layer * layerStagger;
                if (layerAge < 0)
                {
                    continue;
                }

                float phase = (layerAge % FlameCycleTicks) / (float)FlameCycleTicks;

                // Frame grows 0 -> 4 over the first 70% of the life, then holds the full flame while it fades.
                float growProgress = MathHelper.Clamp(phase / FlameGrowFraction, 0f, 1f);
                int frame = Math.Min(FrameCount - 1, (int)(growProgress * FrameCount));

                float layerOpacity = 1f;
                if (phase < FlameFadeInFraction)
                {
                    layerOpacity = phase / FlameFadeInFraction;
                }
                else if (phase > FlameFadeOutStart)
                {
                    layerOpacity = 1f - (phase - FlameFadeOutStart) / (1f - FlameFadeOutStart);
                }

                // Scale 0.55 -> 1.2 over the life; each layer has its own base angle plus an extra 1.6 rad twirl as it
                // grows, on top of the shared projectile spin.
                float layerScale = Projectile.scale * MathHelper.Lerp(0.55f, 1.2f, phase);
                float spinSign = Math.Sign(spinSpeed);
                float layerRotation = Projectile.rotation + layer * 2.09f + phase * 1.6f * spinSign;

                Rectangle sourceRect = new Rectangle(0, frame * frameHeight, texture.Width, frameHeight);
                Vector2 origin = sourceRect.Size() * 0.5f;
                float drawOpacity = fadeAlpha * layerOpacity;

                // Additive cyan aura pass so the rotating flame glows cleanly against dark dungeon walls.
                Color glowColor = new Color(60, 185, 255, 0) * (0.45f * drawOpacity);
                Main.EntitySpriteDraw(texture, drawPos, sourceRect, glowColor, layerRotation, origin, layerScale * 1.16f, SpriteEffects.None, 0);

                Main.EntitySpriteDraw(texture, drawPos, sourceRect, Color.White * drawOpacity, layerRotation, origin, layerScale, SpriteEffects.None, 0);
            }

            return false;
        }
    }
}
