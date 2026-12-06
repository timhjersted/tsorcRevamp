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
    /// Reworked crystal saw dropped from Seath's body segments during Saw Strafe.
    /// Forms visibly underneath its assigned segment (ai[0]) for ai[1] ticks, then drops straight down
    /// at 6 px/tick with tile collision and shatters on impact.
    /// </summary>
    public class SeathCrystalSaw : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(FrozenSaw));

        public const int DefaultManifestTicks = 18;
        public const float FallSpeed = 6f;
        private const int FadeOutTicks = 15;
        private const float SegmentDropOffsetY = 26f;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 4;
        }

        public override void SetDefaults()
        {
            Projectile.width = 32;
            Projectile.height = 32;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = 1;
            Projectile.tileCollide = false;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = 240;
            Projectile.scale = 0.15f;
        }

        public override bool? CanDamage()
        {
            int manifestTicks = Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : DefaultManifestTicks;
            bool finishedForming = Projectile.localAI[0] >= manifestTicks;
            bool notFadingOut = Projectile.timeLeft > 5;
            return finishedForming && notFadingOut;
        }

        public override void AI()
        {
            int manifestTicks = Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : DefaultManifestTicks;
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            // Animate all 4 frames of the 42x168 FrozenSaw sheet and keep the blade spinning continuously.
            Projectile.frameCounter++;
            if (Projectile.frameCounter >= 3)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Type];
            }

            if (age < manifestTicks)
            {
                float progress = (age + 1) / (float)manifestTicks;
                Projectile.scale = MathHelper.Lerp(0.15f, 1f, progress);
                Projectile.rotation += MathHelper.Lerp(0.08f, 0.3f, progress);

                int segmentIndex = (int)Projectile.ai[0];
                if (segmentIndex >= 0 && segmentIndex < Main.maxNPCs && Main.npc[segmentIndex].active)
                {
                    Projectile.Center = Main.npc[segmentIndex].Center + new Vector2(0f, SegmentDropOffsetY);
                    Projectile.velocity = Vector2.Zero;
                }

                if (!Main.dedServ)
                {
                    Lighting.AddLight(Projectile.Center, 0.15f * progress, 0.5f * progress, 0.85f * progress);

                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 ringOffset = Main.rand.NextVector2CircularEdge(26f * (1.2f - progress * 0.6f), 26f * (1.2f - progress * 0.6f));
                        Vector2 inwardVelocity = -ringOffset * 0.14f;
                        int dustType = i == 0 ? DustID.Frost : DustID.IceTorch;
                        Dust bodyDust = Dust.NewDustPerfect(Projectile.Center + ringOffset, dustType, inwardVelocity, 45, default, Main.rand.NextFloat(0.85f, 1.3f));
                        bodyDust.noGravity = true;
                    }

                    Dust glint = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(12f, 12f),
                        DustID.AncientLight,
                        Vector2.Zero,
                        15,
                        new Color(180, 240, 255),
                        Main.rand.NextFloat(0.55f, 0.85f));
                    glint.noGravity = true;
                }

                return;
            }

            if (age == manifestTicks)
            {
                Projectile.scale = 1f;
                Projectile.tileCollide = true;
                Projectile.velocity = new Vector2(0f, FallSpeed);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.NPCHit5 with { Volume = 0.28f, Pitch = 0.25f }, Projectile.Center);

                    for (int i = 0; i < 14; i++)
                    {
                        Vector2 snapDir = Main.rand.NextVector2Unit();
                        int snapType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust snap = Dust.NewDustPerfect(
                            Projectile.Center,
                            snapType,
                            snapDir * Main.rand.NextFloat(2f, 5.5f),
                            25,
                            default,
                            Main.rand.NextFloat(0.65f, 1.15f));
                        snap.noGravity = true;
                    }
                }
            }

            Projectile.rotation += 0.28f;

            if (Projectile.timeLeft <= FadeOutTicks)
            {
                float fadeRatio = Projectile.timeLeft / (float)FadeOutTicks;
                Projectile.scale = MathHelper.Lerp(0.25f, 1f, fadeRatio);
                Projectile.alpha = (int)MathHelper.Lerp(255f, 0f, fadeRatio);
            }

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, 0.15f, 0.55f, 0.9f);

            // Moving trail: 6 px/t across 2 interpolated body motes/t = 3px gap.
            for (int i = 0; i < 2; i++)
            {
                float stepFraction = (i + Main.rand.NextFloat()) / 2f;
                Vector2 trailPos = Projectile.Center - Projectile.velocity * stepFraction + Main.rand.NextVector2Circular(10f, 10f);
                int bodyType = i == 0 ? DustID.Frost : DustID.IceTorch;
                Dust trail = Dust.NewDustPerfect(trailPos, bodyType, -Projectile.velocity * 0.2f, 45, default, Main.rand.NextFloat(0.9f, 1.3f));
                trail.noGravity = true;
            }

            Dust spark = Dust.NewDustPerfect(
                Projectile.Center + Main.rand.NextVector2Circular(14f, 14f),
                DustID.AncientLight,
                Main.rand.NextVector2Circular(1.4f, 1.4f),
                15,
                new Color(200, 245, 255),
                Main.rand.NextFloat(0.55f, 0.85f));
            spark.noGravity = true;

            if (age % 3 == 0)
            {
                Dust mist = Dust.NewDustPerfect(
                    Projectile.Center,
                    DustID.Cloud,
                    -Projectile.velocity * 0.12f + Main.rand.NextVector2Circular(0.6f, 0.6f),
                    150,
                    new Color(175, 228, 255),
                    Main.rand.NextFloat(0.55f, 0.75f));
                mist.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                mist.noGravity = true;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            int durationDivisor = 1;
            if (Main.expertMode)
            {
                durationDivisor = 2;
            }

            target.AddBuff(BuffID.BrokenArmor, 300 / durationDivisor);
            target.AddBuff(BuffID.Slow, 180 / durationDivisor);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.45f, Pitch = 0.2f }, Projectile.Center);

            // Three-layer crystal shatter burst: 24 body + 12 sparks + 8 billowing frost haze.
            for (int i = 0; i < 24; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust body = Dust.NewDustPerfect(
                    Projectile.Center + dir * Main.rand.NextFloat(2f, 12f),
                    bodyType,
                    dir * Main.rand.NextFloat(2.2f, 6.2f),
                    40,
                    default,
                    Main.rand.NextFloat(0.95f, 1.5f));
                body.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center,
                    DustID.AncientLight,
                    dir * Main.rand.NextFloat(5.5f, 9.5f),
                    15,
                    new Color(210, 248, 255),
                    Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust haze = Dust.NewDustPerfect(
                    Projectile.Center + dir * Main.rand.NextFloat(2f, 10f),
                    DustID.Cloud,
                    dir * Main.rand.NextFloat(0.8f, 2.2f),
                    150,
                    new Color(175, 228, 255),
                    Main.rand.NextFloat(0.55f, 0.78f));
                haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                haze.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Rectangle frame = texture.Frame(1, Main.projFrames[Type], 0, Projectile.frame);
            float opacity = (255 - Projectile.alpha) / 255f;

            Main.EntitySpriteDraw(
                texture,
                Projectile.Center - Main.screenPosition,
                frame,
                Color.White * opacity,
                Projectile.rotation,
                frame.Size() * 0.5f,
                Projectile.scale,
                SpriteEffects.None,
                0);

            return false;
        }
    }
}
