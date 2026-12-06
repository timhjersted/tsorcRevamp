using System;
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
    /// Overlapping horizontal ice shards with the 4 classic icicle shapes, varied scales, and staggered timings.
    /// Forms visibly in place on-screen for ai[1] ticks, then launches horizontally in direction ai[0] (+1 or -1)
    /// using variant ai[2] (0..3 -> EnemySpellIcestormIcicle1..4 with distinct size and speed).
    /// Deliberately passes through walls (tileCollide = false) and fades out over the final 15 ticks.
    /// </summary>
    public class SeathCrossfireIcicle : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EnemySpellIcestormIcicle1));

        public const int DefaultTellTicks = 40;
        public const float LaunchSpeed = 9f;
        private const int FadeOutTicks = 15;

        private static Asset<Texture2D>[] variantTextures;

        private int VariantIndex => Math.Clamp((int)Projectile.ai[2], 0, 3);

        private float TargetScale
        {
            get
            {
                int variant = VariantIndex;
                if (variant == 1)
                {
                    return 1.30f;
                }
                if (variant == 2)
                {
                    return 1.05f;
                }
                if (variant == 3)
                {
                    return 0.85f;
                }

                return 1.20f;
            }
        }

        private float VariantLaunchSpeed
        {
            get
            {
                int variant = VariantIndex;
                if (variant == 1)
                {
                    return 8.2f;
                }
                if (variant == 2)
                {
                    return 9.3f;
                }
                if (variant == 3)
                {
                    return 11.4f;
                }

                return 10.6f;
            }
        }

        public override void SetDefaults()
        {
            // Base horizontal hitbox; ModifyDamageHitbox scales it cleanly with the shard's size variant.
            Projectile.width = 28;
            Projectile.height = 18;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = 1;
            // Deliberate wall pass-through so left/right crossfire shards stay readable across enclosed arenas.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = 420;
            Projectile.scale = 0.15f;
        }

        public override void ModifyDamageHitbox(ref Rectangle hitbox)
        {
            float scale = TargetScale;
            int halfWidth = (int)(Projectile.width * 0.5f * scale);
            int halfHeight = (int)(Projectile.height * 0.5f * scale);
            hitbox = new Rectangle(
                (int)Projectile.Center.X - halfWidth,
                (int)Projectile.Center.Y - halfHeight,
                halfWidth * 2,
                halfHeight * 2);
        }

        public override bool? CanDamage()
        {
            int tellTicks = Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : DefaultTellTicks;
            bool launched = Projectile.localAI[0] >= tellTicks;
            bool notFadingOut = Projectile.timeLeft > 6;
            return launched && notFadingOut;
        }

        public override void AI()
        {
            int tellTicks = Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : DefaultTellTicks;
            float directionX = Projectile.ai[0] < 0f ? -1f : 1f;
            float targetScale = TargetScale;
            float launchSpeed = VariantLaunchSpeed;
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            // Top edge of EnemySpellIcestormIcicle1..4 leads, so +Pi/2 aligns it with the horizontal launch vector.
            float travelAngle = directionX > 0f ? 0f : MathHelper.Pi;
            Projectile.rotation = travelAngle + MathHelper.PiOver2;

            if (age < tellTicks)
            {
                Projectile.velocity = Vector2.Zero;
                float progress = MathHelper.Clamp((age + 1) / (float)Math.Max(1, tellTicks - 8), 0.15f, 1f);
                Projectile.scale = progress * targetScale;

                if (age == 0 && !Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.22f, Pitch = -0.5f, MaxInstances = 2 }, Projectile.Center);
                }

                // Slight pullback in the last 10 ticks gives a crisp release anticipation.
                if (age >= tellTicks - 10)
                {
                    Projectile.position.X -= directionX * 0.4f;
                }

                if (!Main.dedServ)
                {
                    Lighting.AddLight(Projectile.Center, 0.2f * progress, 0.55f * progress, 0.9f * progress);

                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 ringOffset = Main.rand.NextVector2CircularEdge(24f * (1.25f - progress * 0.65f), 24f * (1.25f - progress * 0.65f));
                        int dustType = i == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust gather = Dust.NewDustPerfect(
                            Projectile.Center + ringOffset,
                            dustType,
                            -ringOffset * 0.14f,
                            40,
                            default,
                            Main.rand.NextFloat(0.85f, 1.3f));
                        gather.noGravity = true;
                    }

                    Vector2 tipPos = Projectile.Center + new Vector2(directionX * 22f * progress, 0f);
                    Dust glint = Dust.NewDustPerfect(
                        tipPos,
                        DustID.AncientLight,
                        new Vector2(directionX * 1.4f, 0f),
                        10,
                        new Color(210, 248, 255),
                        Main.rand.NextFloat(0.55f, 0.9f));
                    glint.noGravity = true;
                }

                return;
            }

            if (age == tellTicks)
            {
                Projectile.scale = targetScale;
                Projectile.velocity = new Vector2(directionX * launchSpeed, 0f);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.3f, Pitch = 0.45f, MaxInstances = 3 }, Projectile.Center);

                    for (int i = 0; i < 14; i++)
                    {
                        Vector2 kickVel = new Vector2(-directionX * Main.rand.NextFloat(1.5f, 5.5f), Main.rand.NextFloat(-2.6f, 2.6f));
                        int snapType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust snap = Dust.NewDustPerfect(Projectile.Center, snapType, kickVel, 20, default, Main.rand.NextFloat(0.65f, 1.2f));
                        snap.noGravity = true;
                    }
                }
            }

            if (Projectile.timeLeft <= FadeOutTicks)
            {
                float fadeRatio = Projectile.timeLeft / (float)FadeOutTicks;
                Projectile.scale = MathHelper.Lerp(0.25f, 1f, fadeRatio) * targetScale;
                Projectile.alpha = (int)MathHelper.Lerp(255f, 0f, fadeRatio);
            }

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, 0.2f, 0.55f, 0.9f);

            // Interpolate 2-3 body motes/t so even the fastest 11.4 px/t shard stays within a ~4px gap.
            int trailSteps = launchSpeed >= 10f ? 3 : 2;
            for (int i = 0; i < trailSteps; i++)
            {
                float stepFraction = (i + Main.rand.NextFloat()) / trailSteps;
                Vector2 trailPos = Projectile.Center - Projectile.velocity * stepFraction + new Vector2(0f, Main.rand.NextFloat(-5f, 5f));
                int bodyType = i == 0 ? DustID.Frost : DustID.IceTorch;
                Dust trail = Dust.NewDustPerfect(trailPos, bodyType, -Projectile.velocity * 0.2f, 40, default, Main.rand.NextFloat(0.85f, 1.25f));
                trail.noGravity = true;
            }

            Dust spark = Dust.NewDustPerfect(
                Projectile.Center + new Vector2(directionX * 16f, Main.rand.NextFloat(-4f, 4f)),
                DustID.AncientLight,
                -Projectile.velocity * 0.1f + Main.rand.NextVector2Circular(0.8f, 0.8f),
                10,
                new Color(210, 248, 255),
                Main.rand.NextFloat(0.5f, 0.8f));
            spark.noGravity = true;

            if (age % 3 == 0)
            {
                Dust mist = Dust.NewDustPerfect(
                    Projectile.Center,
                    DustID.Cloud,
                    -Projectile.velocity * 0.12f,
                    150,
                    new Color(175, 228, 255),
                    Main.rand.NextFloat(0.55f, 0.75f));
                mist.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                mist.noGravity = true;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<Frostbite>(), 180, false);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.35f, Pitch = 0.3f }, Projectile.Center);

            for (int i = 0; i < 24; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust body = Dust.NewDustPerfect(Projectile.Center, bodyType, dir * Main.rand.NextFloat(2f, 5.8f), 40, default, Main.rand.NextFloat(0.9f, 1.4f));
                body.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, dir * Main.rand.NextFloat(5f, 9f), 15, new Color(215, 248, 255), Main.rand.NextFloat(0.55f, 0.85f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust haze = Dust.NewDustPerfect(Projectile.Center, DustID.Cloud, dir * Main.rand.NextFloat(0.7f, 2f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.75f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                haze.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            variantTextures ??= new Asset<Texture2D>[]
            {
                ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemySpellIcestormIcicle1)), AssetRequestMode.ImmediateLoad),
                ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemySpellIcestormIcicle2)), AssetRequestMode.ImmediateLoad),
                ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemySpellIcestormIcicle3)), AssetRequestMode.ImmediateLoad),
                ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemySpellIcestormIcicle4)), AssetRequestMode.ImmediateLoad)
            };

            Texture2D texture = variantTextures[VariantIndex].Value;
            Rectangle frame = texture.Frame(1, 1, 0, 0);
            float opacity = (255 - Projectile.alpha) / 255f;
            Color tint = Color.White;

            int tellTicks = Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : DefaultTellTicks;
            int age = (int)Projectile.localAI[0];

            if (age < tellTicks && age >= tellTicks - 10)
            {
                float flash = 0.5f + 0.5f * MathF.Sin(age * 1.1f);
                tint = Color.Lerp(Color.White, new Color(190, 248, 255), flash);
            }

            Main.EntitySpriteDraw(
                texture,
                Projectile.Center - Main.screenPosition,
                frame,
                tint * opacity,
                Projectile.rotation,
                frame.Size() * 0.5f,
                Projectile.scale,
                SpriteEffects.None,
                0);

            return false;
        }
    }
}
