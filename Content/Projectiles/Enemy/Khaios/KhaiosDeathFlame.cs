using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Khaios
{
    /// <summary>
    /// Harmless azure flame thrown out of Khaios's phase-one death. Waits ai[0] ticks unseen, then glides 5 tiles out
    /// along angle ai[1] while playing the AzureBlaze sheet once, then spins up and fades over 5 ticks and breaks into dust.
    /// Server-spawned; position is a pure function of age, so every client draws the same path.
    /// </summary>
    public class KhaiosDeathFlame : ModProjectile
    {
        public const int FlameCount = 20;
        public const int FlamesPerWave = 5;
        public const int WaveIntervalTicks = 10;

        private const int FrameCount = 5;
        private const int TicksPerFrame = 4;
        private const int CycleTicks = FrameCount * TicksPerFrame;
        private const int FadeTicks = 5;
        private const float TravelPixels = 5f * 16f;

        private Vector2 origin;
        private bool initialized;
        private float spinSign;

        private int DelayTicks => (int)Projectile.ai[0];
        private int ActiveAge => (int)Projectile.localAI[0] - DelayTicks;

        // Intentional permanent reuse of the AzureBlaze sheet (5 vertical frames).
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(AzureBlaze));

        public override void SetStaticDefaults()
        {
            Main.projFrames[Projectile.type] = FrameCount;
        }

        public override void SetDefaults()
        {
            Projectile.width = 34;
            Projectile.height = 34;
            Projectile.hostile = false;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 600;
        }

        public override bool ShouldUpdatePosition() => false;

        public override bool? CanDamage() => false;

        public override void AI()
        {
            if (!initialized)
            {
                initialized = true;
                origin = Projectile.Center;
                Projectile.timeLeft = DelayTicks + CycleTicks + FadeTicks + 1;
                spinSign = (Projectile.identity % 2 == 0) ? 1f : -1f;
                Projectile.rotation = Projectile.ai[1];
            }

            Projectile.localAI[0]++;
            int age = ActiveAge;
            if (age <= 0)
            {
                return;
            }

            // Glide out with an ease-out: fast from the body, settling at 5 tiles as the sheet reaches its last frame.
            Vector2 direction = Projectile.ai[1].ToRotationVector2();
            float travelProgress = MathHelper.Clamp(age / (float)CycleTicks, 0f, 1f);
            float easedTravel = 1f - (1f - travelProgress) * (1f - travelProgress);
            Vector2 previousCenter = Projectile.Center;
            Projectile.Center = origin + direction * TravelPixels * easedTravel;

            // Gentle drift spin during the glide; after the cycle it whirls at 0.45 rad/t while fading.
            float spinRate = 0.08f;
            if (age > CycleTicks)
            {
                spinRate = 0.45f;
            }

            Projectile.rotation += spinRate * spinSign;

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, 0.22f, 0.58f, 1.0f);

            if (age == 1)
            {
                // Emergence puff off the body: 8 blue fire motes along the throw + 4 white-cyan sparks.
                for (int i = 0; i < 8; i++)
                {
                    int puffType = DustID.BlueTorch;
                    if (i % 2 == 0)
                    {
                        puffType = DustID.IceTorch;
                    }

                    Vector2 puffVelocity = direction * Main.rand.NextFloat(2f, 5f) + Main.rand.NextVector2Circular(1.6f, 1.6f);
                    Dust puff = Dust.NewDustPerfect(Projectile.Center, puffType, puffVelocity, 25, Color.DeepSkyBlue, Main.rand.NextFloat(1.0f, 1.5f));
                    puff.noGravity = true;
                }

                for (int i = 0; i < 4; i++)
                {
                    Dust puffSpark = Dust.NewDustPerfect(Projectile.Center, DustID.Electric, direction * 6f + Main.rand.NextVector2Circular(3f, 3f), 0, Color.LightCyan, Main.rand.NextFloat(0.6f, 0.9f));
                    puffSpark.noGravity = true;
                }
            }

            if (age <= CycleTicks)
            {
                // Glide wake: 3 motes/t interpolated over this tick's step (<= ~8 px/t -> gaps under 3px), plus one glint.
                Vector2 stepDelta = Projectile.Center - previousCenter;
                for (int i = 0; i < 3; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / 3f;
                    int wakeType = DustID.IceTorch;
                    Color wakeTint = Color.DeepSkyBlue;
                    if (i == 1)
                    {
                        wakeType = DustID.BlueTorch;
                        wakeTint = Color.RoyalBlue;
                    }

                    Dust wake = Dust.NewDustPerfect(
                        Projectile.Center - stepDelta * stepFraction + Main.rand.NextVector2Circular(9f, 9f),
                        wakeType,
                        -direction * 0.6f + Main.rand.NextVector2Circular(0.9f, 0.9f),
                        30,
                        wakeTint,
                        Main.rand.NextFloat(0.95f, 1.4f));
                    wake.noGravity = true;
                }

                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(7f, 7f),
                    DustID.Frost,
                    Main.rand.NextVector2Circular(1.4f, 1.4f),
                    10,
                    Color.LightCyan,
                    Main.rand.NextFloat(0.6f, 0.9f));
                glint.noGravity = true;
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ || ActiveAge <= 0)
            {
                return;
            }

            // Dissipation: 14 flame motes spiralling off the spin, 6 fast sparks, 5 billowing blue haze motes.
            Vector2 center = Projectile.Center;
            for (int i = 0; i < 14; i++)
            {
                Vector2 outward = Main.rand.NextVector2Unit();
                Vector2 swirl = new Vector2(-outward.Y, outward.X) * spinSign * Main.rand.NextFloat(1f, 2.5f);
                int bodyType = DustID.IceTorch;
                if (i % 3 == 0)
                {
                    bodyType = DustID.BlueTorch;
                }

                Dust body = Dust.NewDustPerfect(center + outward * Main.rand.NextFloat(2f, 14f), bodyType, outward * Main.rand.NextFloat(1.2f, 3.6f) + swirl, 30, Color.DeepSkyBlue, Main.rand.NextFloat(1.0f, 1.5f));
                body.noGravity = true;
            }

            for (int i = 0; i < 6; i++)
            {
                Dust spark = Dust.NewDustPerfect(center, DustID.Electric, Main.rand.NextVector2CircularEdge(6.5f, 6.5f), 0, Color.LightCyan, Main.rand.NextFloat(0.6f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 5; i++)
            {
                Dust haze = Dust.NewDustPerfect(
                    center + Main.rand.NextVector2Circular(10f, 10f),
                    DustID.Smoke,
                    Main.rand.NextVector2Circular(1f, 1f) + new Vector2(0f, -0.6f),
                    150,
                    new Color(60, 110, 220),
                    Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.noLight = true; // dust-lint: ok (billowing background haze)
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
            }

            // ai[2] = 1 marks each wave's first flame, so a wave crackles once instead of five times.
            if (Projectile.ai[2] == 1f)
            {
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.22f, Pitch = 0.3f, MaxInstances = 3 }, center);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int age = ActiveAge;
            if (age <= 0)
            {
                return false;
            }

            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            int frameHeight = texture.Height / FrameCount;

            // One pass through the sheet, then hold the full flame through the fade.
            int frame = Math.Min(FrameCount - 1, (age - 1) / TicksPerFrame);

            float opacity = 1f;
            if (age > CycleTicks)
            {
                opacity = 1f - (age - CycleTicks) / (float)FadeTicks;
                opacity = MathHelper.Clamp(opacity, 0f, 1f);
            }

            // Grows 0.55 -> 1.0 over the glide, then swells to 1.25 as it fades.
            float scale = MathHelper.Lerp(0.55f, 1f, MathHelper.Clamp(age / (float)CycleTicks, 0f, 1f));
            if (age > CycleTicks)
            {
                scale *= 1f + 0.25f * (1f - opacity);
            }

            Rectangle sourceRect = new Rectangle(0, frame * frameHeight, texture.Width, frameHeight);
            Vector2 drawOrigin = sourceRect.Size() * 0.5f;
            Vector2 drawPosition = Projectile.Center - Main.screenPosition;

            // Additive cyan aura under the flame, as AzureBlaze draws it.
            Color glowColor = new Color(60, 185, 255, 0) * (0.45f * opacity);
            Main.EntitySpriteDraw(texture, drawPosition, sourceRect, glowColor, Projectile.rotation, drawOrigin, scale * 1.16f, SpriteEffects.None, 0);
            Main.EntitySpriteDraw(texture, drawPosition, sourceRect, Color.White * opacity, Projectile.rotation, drawOrigin, scale, SpriteEffects.None, 0);
            return false;
        }
    }
}
