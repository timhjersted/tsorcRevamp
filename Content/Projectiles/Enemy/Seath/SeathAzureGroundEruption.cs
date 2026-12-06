using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Ground eruption triggered wherever Seath's mouth Prism Beam touches solid floor tiles.
    /// Runs a 60-tick azure blue dust telegraph rising 2 tiles above the touched ground, then erupts a 30-tile-tall
    /// column of rising AzureBlaze sprites using the upward drag/buoyancy/swell/single-sheet-life cloud pattern.
    /// Only the rising sprites themselves deal damage (tested per sprite in Colliding) with added azure blue dusts.
    /// </summary>
    public class SeathAzureGroundEruption : ModProjectile
    {
        // Intentional permanent reuse of the AzureBlaze sheet (5 vertical frames).
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(AzureBlaze));

        public const int TelegraphTicks = 60;

        private const int FrameCount = 5;
        private const int TicksPerFrame = 9;
        private const int SpriteLifeTicks = FrameCount * TicksPerFrame; // 45t one-sheet life
        private const int SpriteWaveCount = 8;
        private const int SpriteWaveIntervalTicks = 4;
        private const int TotalLifetimeTicks = TelegraphTicks + (SpriteWaveCount - 1) * SpriteWaveIntervalTicks + SpriteLifeTicks + 4;

        // Upward rising cloud-sprite physics (matches NitoDeathSmoke / KhaiosDeathSmoke drag, rise, swell, and one-sheet fade):
        // With Drag = 0.96 over 45 ticks, travel = (1 - 0.96^45) / 0.04 = 21.02 px per 1 px/t of start speed (+ ~25px buoyancy) => ~30 tiles (480px).
        private const float Drag = 0.96f;
        private const float RiseAcceleration = 0.04f;
        private const float SwellPerTick = 0.011f;
        private const float TargetHeightPixels = 30f * 16f;
        private const float TravelPerStartSpeed = 21.02f;
        private const float BaseStartSpeed = (TargetHeightPixels - 25f) / TravelPerStartSpeed;
        private const float BaseScale = 0.72f;
        private const float SpriteHitRadius = 20f;
        private const float SpinRateRadPerTick = 0.08f;

        private static readonly SoundStyle EruptSound = SoundID.Item20 with
        {
            Volume = 0.30f,
            Pitch = 0.15f,
            PitchVariance = 0.14f,
            MaxInstances = 4
        };

        private struct RisingBlaze
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Scale;
            public float Rotation;
            public float SpinSign;
            public int Age;
            public bool Active;
        }

        private readonly RisingBlaze[] sprites = new RisingBlaze[SpriteWaveCount];
        private int emittedWaves;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = FrameCount;
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 700;
        }

        public override void SetDefaults()
        {
            // Broadphase reaches 35 tiles above the floor anchor; Colliding restricts hits strictly to active rising sprites.
            Projectile.width = 160;
            Projectile.height = 1120;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = TotalLifetimeTicks;
        }

        public override bool? CanDamage()
        {
            return (int)Projectile.localAI[0] >= TelegraphTicks;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            // Phase 1 (0..59): 60-tick azure blue dust telegraph rising 2 tiles (~32px) straight up off the touched floor tiles.
            if (age < TelegraphTicks)
            {
                if (!Main.dedServ)
                {
                    float progress = (age + 1) / (float)TelegraphTicks;
                    Lighting.AddLight(Projectile.Center + new Vector2(0f, -16f), 0.12f * progress, 0.42f * progress, 0.85f * progress);

                    int bodyCount = age >= TelegraphTicks - 20 ? 3 : 2;
                    for (int i = 0; i < bodyCount; i++)
                    {
                        float offsetX = Main.rand.NextFloat(-16f, 16f);
                        Vector2 spawnPos = new Vector2(Projectile.Center.X + offsetX, Projectile.Center.Y - 2f);
                        // Upward speed 1.7..2.7 px/t with noGravity rises ~28..36px (~2 tiles) above the touched ground tiles.
                        Vector2 riseVel = new Vector2(Main.rand.NextFloat(-0.35f, 0.35f), -Main.rand.NextFloat(1.7f, 2.7f));
                        int dustType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                        Color dustTint = i % 2 == 0 ? Color.RoyalBlue : Color.DeepSkyBlue;

                        Dust telegraphDust = Dust.NewDustPerfect(spawnPos, dustType, riseVel, 25, dustTint, Main.rand.NextFloat(0.95f, 1.4f));
                        telegraphDust.noGravity = true;
                    }

                    Vector2 sparkPos = new Vector2(Projectile.Center.X + Main.rand.NextFloat(-15f, 15f), Projectile.Center.Y - 4f);
                    int sparkType = age >= TelegraphTicks - 15 ? DustID.Electric : DustID.Frost;
                    Dust spark = Dust.NewDustPerfect(
                        sparkPos,
                        sparkType,
                        new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), -Main.rand.NextFloat(1.9f, 2.9f)),
                        10,
                        Color.LightCyan,
                        Main.rand.NextFloat(0.55f, 0.9f));
                    spark.noGravity = true;
                }

                return;
            }

            // Phase 2 (60+): erupt 8 staggered AzureBlaze sprites traveling 30 tiles upward with drag, buoyancy, and swell.
            int eruptAge = age - TelegraphTicks;

            if (eruptAge == 0 && !Main.dedServ)
            {
                SoundEngine.PlaySound(EruptSound, Projectile.Center);

                // Ground-break burst at the exact ignition tick: 10 azure flame motes + 6 electric sparks shooting upward.
                for (int i = 0; i < 10; i++)
                {
                    int burstType = i % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Vector2 burstVel = new Vector2(Main.rand.NextFloat(-2.2f, 2.2f), -Main.rand.NextFloat(4.5f, 10.5f));
                    Dust burst = Dust.NewDustPerfect(
                        Projectile.Center + new Vector2(Main.rand.NextFloat(-16f, 16f), -2f),
                        burstType,
                        burstVel,
                        20,
                        Color.DeepSkyBlue,
                        Main.rand.NextFloat(1.05f, 1.55f));
                    burst.noGravity = true;
                }

                for (int i = 0; i < 6; i++)
                {
                    Vector2 sparkVel = new Vector2(Main.rand.NextFloat(-2.5f, 2.5f), -Main.rand.NextFloat(6f, 12f));
                    Dust burstSpark = Dust.NewDustPerfect(
                        Projectile.Center + new Vector2(Main.rand.NextFloat(-14f, 14f), -2f),
                        DustID.Electric,
                        sparkVel,
                        0,
                        Color.LightCyan,
                        Main.rand.NextFloat(0.65f, 0.95f));
                    burstSpark.noGravity = true;
                }
            }

            if (emittedWaves < SpriteWaveCount && eruptAge % SpriteWaveIntervalTicks == 0)
            {
                int waveIndex = emittedWaves;
                emittedWaves++;

                // Deterministic spread seeded by identity + waveIndex so server and every client simulate identical hitboxes.
                float seedA = Projectile.identity * 1.37f + waveIndex * 2.41f;
                float seedB = Projectile.identity * 2.13f + waveIndex * 1.79f;
                float jitterX = MathF.Sin(seedA) * 11f;
                float driftX = MathF.Cos(seedB) * 0.55f;
                float speedScale = 0.92f + 0.14f * (0.5f + 0.5f * MathF.Sin(seedA + seedB));
                float startScale = BaseScale * (0.90f + 0.22f * (0.5f + 0.5f * MathF.Cos(seedA - seedB)));
                float spinSign = (Projectile.identity + waveIndex) % 2 == 0 ? 1f : -1f;

                sprites[waveIndex] = new RisingBlaze
                {
                    Position = new Vector2(Projectile.Center.X + jitterX, Projectile.Center.Y - 6f),
                    Velocity = new Vector2(driftX, -BaseStartSpeed * speedScale),
                    Scale = startScale,
                    Rotation = (seedA % MathHelper.TwoPi),
                    SpinSign = spinSign,
                    Age = 0,
                    Active = true
                };
            }

            bool anyActive = false;

            for (int i = 0; i < SpriteWaveCount; i++)
            {
                if (!sprites[i].Active)
                {
                    continue;
                }

                sprites[i].Position += sprites[i].Velocity;
                sprites[i].Velocity *= Drag;
                sprites[i].Velocity.Y -= RiseAcceleration;
                sprites[i].Scale += SwellPerTick * sprites[i].Scale;
                sprites[i].Rotation += SpinRateRadPerTick * sprites[i].SpinSign;
                sprites[i].Age++;

                if (sprites[i].Age >= SpriteLifeTicks)
                {
                    sprites[i].Active = false;

                    if (!Main.dedServ)
                    {
                        for (int j = 0; j < 4; j++)
                        {
                            int puffType = j % 2 == 0 ? DustID.BlueTorch : DustID.IceTorch;
                            Dust endPuff = Dust.NewDustPerfect(
                                sprites[i].Position + Main.rand.NextVector2Circular(12f, 12f),
                                puffType,
                                Main.rand.NextVector2Circular(2.2f, 2.2f) + new Vector2(0f, -1.2f),
                                25,
                                Color.DeepSkyBlue,
                                Main.rand.NextFloat(0.95f, 1.35f));
                            endPuff.noGravity = true;
                        }

                        for (int j = 0; j < 2; j++)
                        {
                            Dust endSpark = Dust.NewDustPerfect(
                                sprites[i].Position,
                                DustID.Electric,
                                Main.rand.NextVector2Circular(3.8f, 3.8f),
                                0,
                                Color.LightCyan,
                                Main.rand.NextFloat(0.55f, 0.85f));
                            endSpark.noGravity = true;
                        }
                    }

                    continue;
                }

                anyActive = true;

                if (Main.dedServ)
                {
                    continue;
                }

                Lighting.AddLight(sprites[i].Position, 0.18f, 0.52f, 0.95f);

                // Added azure blue dusts trailing each rising AzureBlaze sprite.
                for (int j = 0; j < 2; j++)
                {
                    float stepFraction = (j + Main.rand.NextFloat()) * 0.5f;
                    Vector2 trailPos = sprites[i].Position
                        - sprites[i].Velocity * stepFraction
                        + Main.rand.NextVector2Circular(12f * sprites[i].Scale, 12f * sprites[i].Scale);
                    int trailType = j == 0 ? DustID.BlueTorch : DustID.IceTorch;
                    Color trailTint = j == 0 ? Color.RoyalBlue : Color.DeepSkyBlue;

                    Dust flameTrail = Dust.NewDustPerfect(
                        trailPos,
                        trailType,
                        sprites[i].Velocity * 0.12f + Main.rand.NextVector2Circular(1.1f, 1.1f),
                        25,
                        trailTint,
                        Main.rand.NextFloat(0.9f, 1.35f));
                    flameTrail.noGravity = true;
                }

                int glintType = (sprites[i].Age + i) % 3 == 0 ? DustID.Electric : DustID.Frost;
                Dust glint = Dust.NewDustPerfect(
                    sprites[i].Position + Main.rand.NextVector2Circular(10f, 10f),
                    glintType,
                    new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), -Main.rand.NextFloat(0.8f, 2.2f)),
                    10,
                    Color.LightCyan,
                    Main.rand.NextFloat(0.55f, 0.88f));
                glint.noGravity = true;
            }

            if (emittedWaves >= SpriteWaveCount && !anyActive)
            {
                Projectile.Kill();
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if ((int)Projectile.localAI[0] < TelegraphTicks)
            {
                return false;
            }

            for (int i = 0; i < SpriteWaveCount; i++)
            {
                if (!sprites[i].Active || sprites[i].Age < 2 || sprites[i].Age > SpriteLifeTicks - 6)
                {
                    continue;
                }

                float hitRadius = SpriteHitRadius * sprites[i].Scale;
                Vector2 nearest = Vector2.Clamp(sprites[i].Position, targetHitbox.TopLeft(), targetHitbox.BottomRight());
                if (Vector2.DistanceSquared(sprites[i].Position, nearest) <= hitRadius * hitRadius)
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Frostburn, 180, false);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if ((int)Projectile.localAI[0] < TelegraphTicks)
            {
                return false;
            }

            Texture2D texture = TextureAssets.Projectile[Type].Value;
            int frameHeight = texture.Height / FrameCount;
            int lastFrameStart = (FrameCount - 1) * TicksPerFrame;

            for (int i = 0; i < SpriteWaveCount; i++)
            {
                if (!sprites[i].Active)
                {
                    continue;
                }

                int spriteAge = sprites[i].Age;
                int frameIndex = Math.Min(FrameCount - 1, spriteAge / TicksPerFrame);

                // Fade in briskly over 4 ticks, hold crisp through frames 0..3, then fade across the final frame like NitoDeathSmoke.
                float opacity = MathHelper.Clamp((spriteAge + 1) / 4f, 0f, 1f);
                if (spriteAge >= lastFrameStart)
                {
                    float lastFrameProgress = MathHelper.Clamp((spriteAge - lastFrameStart) / (float)TicksPerFrame, 0f, 1f);
                    opacity *= 1f - lastFrameProgress;
                }

                Rectangle sourceRect = new Rectangle(0, frameIndex * frameHeight, texture.Width, frameHeight);
                Vector2 origin = sourceRect.Size() * 0.5f;
                Vector2 drawPos = sprites[i].Position - Main.screenPosition;

                // Additive cyan aura pass under the crisp AzureBlaze sprite.
                Color glowColor = new Color(60, 185, 255, 0) * (0.45f * opacity);
                Main.EntitySpriteDraw(texture, drawPos, sourceRect, glowColor, sprites[i].Rotation, origin, sprites[i].Scale * 1.16f, SpriteEffects.None, 0);
                Main.EntitySpriteDraw(texture, drawPos, sourceRect, Color.White * opacity, sprites[i].Rotation, origin, sprites[i].Scale, SpriteEffects.None, 0);
            }

            return false;
        }
    }
}
