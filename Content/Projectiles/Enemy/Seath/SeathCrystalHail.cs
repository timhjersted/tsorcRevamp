using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Reworked Crystal Hail shard. Grows visibly in place for ai[0] ticks shedding frost dust downward,
    /// drops straight down at 12 px/t with tile collision, embeds as a projectile-blocking crystal pillar
    /// for 4 seconds, then shatters into 3 fading SeathCrystalSplinters with a 70-dust burst.
    /// </summary>
    public class SeathCrystalHail : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Ice4Icicle));

        public const float FallSpeed = 12f;
        public const int PillarHoldTicks = 240;
        private const int MaxFallTicksSafetyDespawn = 320; // 3840px safety cap if dropped into an open void
        private const int GrowTicks = 35;
        private const int ShatterWarnTicks = 35;

        private const int StageForming = 0;
        private const int StageFalling = 1;
        private const int StageEmbedded = 2;

        // ai[0] = drop delay tick; ai[1] = stage (0 Forming, 1 Falling, 2 Embedded).
        // localAI[0] = stage-local age / total age during forming; localAI[1] = cleared-ceiling flag (1 once in open air).
        private int Stage
        {
            get => (int)Projectile.ai[1];
            set => Projectile.ai[1] = value;
        }

        public override void SetDefaults()
        {
            Projectile.width = 36;
            Projectile.height = 72;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.hide = true;
            Projectile.timeLeft = 900;
            Projectile.scale = 0.15f;
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

        public override bool? CanDamage()
        {
            return Stage == StageFalling || Stage == StageEmbedded;
        }

        public override void AI()
        {
            int dropDelayTicks = Projectile.ai[0] > 0f ? (int)Projectile.ai[0] : 45;
            int stageTimer = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            if (Stage == StageForming)
            {
                Projectile.velocity = Vector2.Zero;
                float growProgress = MathHelper.Clamp((stageTimer + 1) / (float)GrowTicks, 0.15f, 1f);
                Projectile.scale = growProgress;

                if (!Main.dedServ)
                {
                    Lighting.AddLight(Projectile.Center, 0.2f * growProgress, 0.55f * growProgress, 0.9f * growProgress);

                    // Shed frost dust straight down so the player reads the exact drop lane overhead.
                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 offset = new Vector2(Main.rand.NextFloat(-16f, 16f), Main.rand.NextFloat(-20f, 34f));
                        int dustType = i == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust shed = Dust.NewDustPerfect(
                            Projectile.Center + offset,
                            dustType,
                            new Vector2(Main.rand.NextFloat(-0.35f, 0.35f), Main.rand.NextFloat(2.5f, 5.5f)),
                            40,
                            default,
                            Main.rand.NextFloat(0.85f, 1.35f));
                        shed.noGravity = true;
                    }

                    Dust glint = Dust.NewDustPerfect(
                        Projectile.Center + new Vector2(Main.rand.NextFloat(-10f, 10f), 32f * growProgress),
                        DustID.AncientLight,
                        new Vector2(0f, 1.5f),
                        10,
                        new Color(210, 248, 255),
                        Main.rand.NextFloat(0.55f, 0.9f));
                    glint.noGravity = true;
                }

                if (stageTimer >= dropDelayTicks)
                {
                    Stage = StageFalling;
                    Projectile.localAI[0] = 0f;
                    Projectile.scale = 1f;
                    Projectile.velocity = new Vector2(0f, FallSpeed);

                    // Enable tile collision immediately when spawned in open air; if inside a roof, wait until clear.
                    if (!Collision.SolidCollision(Projectile.position, Projectile.width, Projectile.height))
                    {
                        Projectile.tileCollide = true;
                        Projectile.localAI[1] = 1f;
                    }

                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item30 with { Volume = 0.5f, Pitch = 0.1f }, Projectile.Center);

                        for (int i = 0; i < 14; i++)
                        {
                            Vector2 snapVel = new Vector2(Main.rand.NextFloat(-3.5f, 3.5f), Main.rand.NextFloat(-4f, 1.5f));
                            int snapType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                            Dust snap = Dust.NewDustPerfect(Projectile.Center, snapType, snapVel, 20, default, Main.rand.NextFloat(0.7f, 1.25f));
                            snap.noGravity = true;
                        }
                    }
                }

                return;
            }

            if (Stage == StageFalling)
            {
                Projectile.scale = 1f;
                Projectile.velocity = new Vector2(0f, FallSpeed);

                if (Projectile.localAI[1] == 0f && !Collision.SolidCollision(Projectile.position, Projectile.width, Projectile.height))
                {
                    Projectile.tileCollide = true;
                    Projectile.localAI[1] = 1f;
                }

                if (!Main.dedServ)
                {
                    Lighting.AddLight(Projectile.Center, 0.25f, 0.65f, 1f);

                    // Falling at 12 px/t across 3 interpolated body motes = 4px gap.
                    for (int i = 0; i < 3; i++)
                    {
                        float stepFraction = (i + Main.rand.NextFloat()) / 3f;
                        Vector2 trailPos = Projectile.Center - Projectile.velocity * stepFraction + new Vector2(Main.rand.NextFloat(-14f, 14f), 0f);
                        int bodyType = i == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust trail = Dust.NewDustPerfect(trailPos, bodyType, new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), -2.2f), 40, default, Main.rand.NextFloat(0.95f, 1.35f));
                        trail.noGravity = true;
                    }

                    Dust spark = Dust.NewDustPerfect(
                        Projectile.Center + new Vector2(Main.rand.NextFloat(-12f, 12f), 28f),
                        DustID.AncientLight,
                        new Vector2(Main.rand.NextFloat(-1f, 1f), -3f),
                        10,
                        new Color(210, 248, 255),
                        Main.rand.NextFloat(0.55f, 0.9f));
                    spark.noGravity = true;

                    if (stageTimer % 2 == 0)
                    {
                        Dust mist = Dust.NewDustPerfect(
                            Projectile.Center,
                            DustID.Cloud,
                            new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), -1.2f),
                            150,
                            new Color(175, 228, 255),
                            Main.rand.NextFloat(0.55f, 0.78f));
                        mist.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        mist.noGravity = true;
                    }
                }

                // Keep falling until hitting solid tiles; only despawn cleanly if dropped into an open void with no floor.
                if (stageTimer >= MaxFallTicksSafetyDespawn)
                {
                    Projectile.Kill();
                }

                return;
            }

            // StageEmbedded: stand as a solid crystal pillar for 4 seconds, blocking player projectiles.
            Projectile.velocity = Vector2.Zero;
            Projectile.scale = 1f;
            Projectile.tileCollide = false;

            // Each player's own client kills their own blocked projectiles so kills sync cleanly across multiplayer.
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile other = Main.projectile[i];

                if (!other.active || !other.friendly || other.hostile || other.damage <= 0)
                {
                    continue;
                }

                if (other.owner != Main.myPlayer || other.minion || other.sentry)
                {
                    continue;
                }

                if (other.aiStyle == ProjAIStyleID.HeldProjectile || ProjectileID.Sets.IsAWhip[other.type])
                {
                    continue;
                }

                if (other.penetrate <= 0 || other.penetrate >= 10)
                {
                    continue;
                }

                if (other.Hitbox.Intersects(Projectile.Hitbox))
                {
                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.NPCHit5 with { Volume = 0.35f, Pitch = 0.5f }, other.Center);

                        for (int j = 0; j < 6; j++)
                        {
                            Dust blockSpark = Dust.NewDustPerfect(
                                other.Center,
                                DustID.AncientLight,
                                Main.rand.NextVector2Circular(4f, 4f),
                                15,
                                new Color(210, 248, 255),
                                Main.rand.NextFloat(0.6f, 0.95f));
                            blockSpark.noGravity = true;
                        }
                    }

                    other.Kill();
                }
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.25f, 0.65f, 1.05f);

                for (int i = 0; i < 2; i++)
                {
                    Vector2 surfacePos = Projectile.Center + new Vector2(Main.rand.NextFloat(-18f, 18f), Main.rand.NextFloat(-34f, 34f));
                    int dustType = i == 0 ? DustID.Frost : DustID.IceTorch;
                    Dust aura = Dust.NewDustPerfect(surfacePos, dustType, new Vector2(0f, -1.2f), 45, default, Main.rand.NextFloat(0.8f, 1.2f));
                    aura.noGravity = true;
                }

                bool warningPhase = stageTimer >= PillarHoldTicks - ShatterWarnTicks;
                if (warningPhase)
                {
                    // Ramp outward crackling sparks from 1 to 3/t over the final 35 ticks before splinter burst.
                    float warnProgress = MathHelper.Clamp((stageTimer - (PillarHoldTicks - ShatterWarnTicks)) / (float)ShatterWarnTicks, 0f, 1f);
                    int warnCount = 1 + (int)(warnProgress * 2.5f);

                    for (int i = 0; i < warnCount; i++)
                    {
                        Vector2 warnOffset = new Vector2(Main.rand.NextFloat(-18f, 18f), Main.rand.NextFloat(-34f, 34f));
                        Vector2 outwardVel = warnOffset.SafeNormalize(Vector2.UnitY) * Main.rand.NextFloat(2.5f, 5.5f);
                        int sparkType = i % 2 == 0 ? DustID.AncientLight : DustID.IceRod;
                        Dust warnSpark = Dust.NewDustPerfect(
                            Projectile.Center + warnOffset,
                            sparkType,
                            outwardVel,
                            15,
                            new Color(220, 250, 255),
                            Main.rand.NextFloat(0.6f, 0.95f));
                        warnSpark.noGravity = true;
                    }
                }
                else if (stageTimer % 2 == 0)
                {
                    Dust glint = Dust.NewDustPerfect(
                        Projectile.Center + new Vector2(Main.rand.NextFloat(-18f, 18f), Main.rand.NextFloat(-34f, 34f)),
                        DustID.AncientLight,
                        Main.rand.NextVector2Circular(1.5f, 1.5f),
                        10,
                        new Color(220, 250, 255),
                        Main.rand.NextFloat(0.55f, 0.9f));
                    glint.noGravity = true;
                }
            }

            if (stageTimer >= PillarHoldTicks)
            {
                Projectile.Kill();
            }
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            if (Stage == StageFalling)
            {
                EmbedAsPillar();
                return false;
            }

            return false;
        }

        private void EmbedAsPillar()
        {
            Stage = StageEmbedded;
            Projectile.localAI[0] = 0f;
            Projectile.position.Y += 10f; // Lodge the base into the solid floor tiles (masked cleanly by behindNPCsAndTiles).
            Projectile.velocity = Vector2.Zero;
            Projectile.tileCollide = false;
            Projectile.timeLeft = PillarHoldTicks + 12;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.netUpdate = true;
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.65f, Pitch = -0.3f }, Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 3.5f, 10, 450f);

                // 50-dust three-layer floor embed burst: 26 body + 14 sparks/chips + 10 ground-hugging haze.
                for (int i = 0; i < 26; i++)
                {
                    Vector2 spray = new Vector2(Main.rand.NextFloat(-5.5f, 5.5f), Main.rand.NextFloat(-5.5f, -0.8f));
                    int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                    Dust impactBody = Dust.NewDustPerfect(
                        Projectile.Bottom + new Vector2(Main.rand.NextFloat(-16f, 16f), 0f),
                        bodyType,
                        spray,
                        35,
                        default,
                        Main.rand.NextFloat(0.95f, 1.45f));
                    impactBody.noGravity = true;
                }

                for (int i = 0; i < 14; i++)
                {
                    Vector2 chipVel = new Vector2(Main.rand.NextFloat(-6.5f, 6.5f), Main.rand.NextFloat(-7.5f, -2f));
                    int chipType = i % 2 == 0 ? DustID.AncientLight : DustID.BlueCrystalShard;
                    Dust chip = Dust.NewDustPerfect(
                        Projectile.Bottom + new Vector2(Main.rand.NextFloat(-14f, 14f), 0f),
                        chipType,
                        chipVel,
                        15,
                        new Color(220, 250, 255),
                        Main.rand.NextFloat(0.6f, 0.95f));
                    chip.noGravity = chipType == DustID.AncientLight;
                }

                for (int i = 0; i < 10; i++)
                {
                    Vector2 hazeVel = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), Main.rand.NextFloat(-1.2f, -0.2f));
                    Dust haze = Dust.NewDustPerfect(
                        Projectile.Bottom + new Vector2(Main.rand.NextFloat(-18f, 18f), 0f),
                        DustID.Cloud,
                        hazeVel,
                        150,
                        new Color(175, 228, 255),
                        Main.rand.NextFloat(0.55f, 0.78f));
                    haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    haze.noGravity = true;
                }
            }
        }

        public override void OnKill(int timeLeft)
        {
            // Spawn 3 fanning crystal splinters on the authority only so clients do not duplicate them.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int splinterType = ModContent.ProjectileType<SeathCrystalSplinter>();
                int splinterDamage = SeathTheScalelessHead.SmallShardDamage;
                float[] launchAngles = new float[]
                {
                    MathHelper.ToRadians(-140f),
                    MathHelper.ToRadians(-90f),
                    MathHelper.ToRadians(-40f)
                };

                for (int i = 0; i < launchAngles.Length; i++)
                {
                    float angle = launchAngles[i] + Main.rand.NextFloat(-0.08f, 0.08f);
                    Vector2 velocity = angle.ToRotationVector2() * SeathCrystalSplinter.LaunchSpeed;
                    Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, velocity, splinterType, splinterDamage, 2f, Main.myPlayer);
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.7f, Pitch = 0.1f }, Projectile.Center);

            // 70-dust three-layer crystal shatter burst: 38 body + 20 sparks + 12 haze.
            for (int i = 0; i < 38; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust body = Dust.NewDustPerfect(
                    Projectile.Center + dir * Main.rand.NextFloat(2f, 22f),
                    bodyType,
                    dir * Main.rand.NextFloat(2.5f, 7.2f),
                    40,
                    default,
                    Main.rand.NextFloat(0.95f, 1.55f));
                body.noGravity = true;
            }

            for (int i = 0; i < 20; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int sparkType = i % 2 == 0 ? DustID.AncientLight : DustID.IceRod;
                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center + dir * Main.rand.NextFloat(0f, 12f),
                    sparkType,
                    dir * Main.rand.NextFloat(6f, 11f),
                    15,
                    new Color(220, 250, 255),
                    Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust haze = Dust.NewDustPerfect(
                    Projectile.Center + dir * Main.rand.NextFloat(4f, 18f),
                    DustID.Cloud,
                    dir * Main.rand.NextFloat(0.8f, 2.4f),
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
            Rectangle frame = texture.Frame(1, 1, 0, 0);
            Vector2 drawPos = Projectile.Center - Main.screenPosition;
            Color tint = Color.White;

            int dropDelayTicks = Projectile.ai[0] > 0f ? (int)Projectile.ai[0] : 45;
            int stageTimer = (int)Projectile.localAI[0];

            if (Stage == StageForming && stageTimer >= dropDelayTicks - 12)
            {
                float flash = 0.5f + 0.5f * MathF.Sin(stageTimer * 0.9f);
                tint = Color.Lerp(Color.White, new Color(180, 245, 255), flash);
            }
            else if (Stage == StageEmbedded && stageTimer >= PillarHoldTicks - ShatterWarnTicks)
            {
                drawPos += new Vector2(Main.rand.NextFloat(-2f, 2f), Main.rand.NextFloat(-1.5f, 1.5f));
                float pulse = 0.5f + 0.5f * MathF.Sin(stageTimer * 0.85f);
                tint = Color.Lerp(Color.White, new Color(200, 250, 255), pulse);
            }

            Main.EntitySpriteDraw(
                texture,
                drawPos,
                frame,
                tint,
                Projectile.rotation,
                frame.Size() * 0.5f,
                Projectile.scale,
                SpriteEffects.None,
                0);

            return false;
        }
    }

    /// <summary>
    /// Fading crystal splinter burst out of a shattering SeathCrystalHail pillar.
    /// Arcs outward briefly, fades over its final 15 ticks, and shatters on impact.
    /// </summary>
    public class SeathCrystalSplinter : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Ice4Icicle));

        public const float LaunchSpeed = 13.5f;
        private const float BaseScale = 0.48f;
        private const int FadeOutTicks = 15;

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = 1;
            Projectile.tileCollide = true;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = 290;
            Projectile.scale = BaseScale;
        }

        public override bool? CanDamage()
        {
            return Projectile.timeLeft > 5;
        }

        public override void AI()
        {
            Projectile.velocity.Y += 0.11f;
            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;

            if (Projectile.timeLeft <= FadeOutTicks)
            {
                float fadeRatio = Projectile.timeLeft / (float)FadeOutTicks;
                Projectile.scale = MathHelper.Lerp(0.12f, BaseScale, fadeRatio);
                Projectile.alpha = (int)MathHelper.Lerp(255f, 0f, fadeRatio);
            }

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, 0.12f, 0.4f, 0.7f);

            // Moving trail: ~13.5 px/t across 3 interpolated body motes = ~4.5px gap.
            for (int i = 0; i < 3; i++)
            {
                float stepFraction = (i + Main.rand.NextFloat()) / 3f;
                Vector2 trailPos = Projectile.Center - Projectile.velocity * stepFraction;
                int bodyType = i == 0 ? DustID.Frost : DustID.IceTorch;
                Dust trail = Dust.NewDustPerfect(trailPos, bodyType, -Projectile.velocity * 0.18f, 45, default, Main.rand.NextFloat(0.75f, 1.15f));
                trail.noGravity = true;
            }

            Dust spark = Dust.NewDustPerfect(
                Projectile.Center,
                DustID.AncientLight,
                Main.rand.NextVector2Circular(1.2f, 1.2f),
                15,
                new Color(210, 248, 255),
                Main.rand.NextFloat(0.45f, 0.75f));
            spark.noGravity = true;
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 22; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                int bodyType = i % 2 == 0 ? DustID.Frost : DustID.IceTorch;
                Dust body = Dust.NewDustPerfect(Projectile.Center, bodyType, dir * Main.rand.NextFloat(1.8f, 5.2f), 45, default, Main.rand.NextFloat(0.85f, 1.3f));
                body.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, dir * Main.rand.NextFloat(4.5f, 8f), 15, new Color(215, 248, 255), Main.rand.NextFloat(0.5f, 0.85f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 dir = Main.rand.NextVector2Unit();
                Dust haze = Dust.NewDustPerfect(Projectile.Center, DustID.Cloud, dir * Main.rand.NextFloat(0.6f, 1.8f), 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.75f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                haze.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Rectangle frame = texture.Frame(1, 1, 0, 0);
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
