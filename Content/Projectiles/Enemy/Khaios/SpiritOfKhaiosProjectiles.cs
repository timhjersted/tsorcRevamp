using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Sounds.CenterOfTheUniverse;
using tsorcRevamp.Content.Projectiles.Enemy.Gwyn;
using tsorcRevamp.Content.Projectiles.Enemy.Triad;
using tsorcRevamp.Content.Projectiles.Ranged.Ammo;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.NPCs.Invaders;

namespace tsorcRevamp.Content.Projectiles.Enemy.Khaios
{
    /// <summary>
    /// The two shared outer layers of every Khaios burst (vfx-dust-tips §3b/§4). Each call site supplies its
    /// own coloured body layer; these add the fast white foreground and the slow billowing background.
    /// Client-only: both return on a dedicated server.
    /// </summary>
    public static class KhaiosDust
    {
        // Foreground: small fast white glints, speed 1.5-2x a typical body burst, alpha 0.
        public static void SpawnWhiteSparks(Vector2 center, int count, float spread, float speed)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Dust spark = Dust.NewDustPerfect(
                    center + Main.rand.NextVector2Circular(spread, spread),
                    i % 3 == 0 ? DustID.AncientLight : DustID.WhiteTorch,
                    Main.rand.NextVector2Circular(speed, speed),
                    0,
                    Color.White,
                    Main.rand.NextFloat(0.5f, 0.95f));
                spark.noGravity = true;
            }
        }

        // Background: slow gold motes spawned small with fadeIn above spawn scale, so they swell for ~25t and
        // outlive the body - the burst fades instead of ending on a hard cut.
        public static void SpawnGoldHaze(Vector2 center, int count, float spread)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                // dust-lint: ok - faint background atmosphere layer (alpha 150 per vfx-dust-tips §3b)
                Dust haze = Dust.NewDustPerfect(
                    center + Main.rand.NextVector2Circular(spread, spread),
                    DustID.GoldFlame,
                    Main.rand.NextVector2Circular(1.8f, 1.8f),
                    150,
                    Color.White,
                    Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
            }
        }
    }

    /// <summary>
    /// Hostile lightning arrow fired by Spirit of Khaios's Forgotten Thunder Bow.
    /// Uses the same ballistic profile as Owl Father's arrows (15t straight flight, then +0.1 px/t^2
    /// gravity) so gravity-compensated intercept aiming lands accurately at all ranges.
    /// </summary>
    public class KhaiosThunderArrow : ModProjectile
    {
        public const float LaunchSpeed = 14.5f;
        public const float GravityDelayTicks = 15f;
        public const float GravityAccel = 0.1f;

        private int flightTicks;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(LightningBoltProjectile));

        public override void SetDefaults()
        {
            Projectile.width = 12;
            Projectile.height = 12;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 240;
            Projectile.scale = 1.15f;
        }

        public override void AI()
        {
            flightTicks++;
            if (flightTicks > GravityDelayTicks)
            {
                Projectile.velocity.Y += GravityAccel;
            }

            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.35f, 0.72f, 1.0f);

                // Body: 3 motes/tick spread back along this tick's ~14.5px step (~5px gaps), 1 in 3 gold.
                const int bodyMotesPerTick = 3;
                for (int i = 0; i < bodyMotesPerTick; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / bodyMotesPerTick;
                    int dustType = i == 0 ? DustID.GoldFlame : DustID.Electric;
                    Dust spark = Dust.NewDustPerfect(
                        Projectile.Center - Projectile.velocity * stepFraction + Main.rand.NextVector2Circular(2f, 2f),
                        dustType,
                        -Projectile.velocity * 0.15f + Main.rand.NextVector2Circular(0.8f, 0.8f),
                        40,
                        Color.Cyan,
                        Main.rand.NextFloat(0.95f, 1.3f));
                    spark.noGravity = true;
                }

                // Foreground: one white glint per tick at the arrowhead.
                Dust tipGlint = Dust.NewDustPerfect(
                    Projectile.Center + Projectile.velocity.SafeNormalize(Vector2.Zero) * 6f,
                    DustID.WhiteTorch,
                    -Projectile.velocity * 0.05f,
                    0,
                    Color.White,
                    Main.rand.NextFloat(0.55f, 0.85f));
                tipGlint.noGravity = true;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Electrified, 180);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item94 with { Volume = 0.30f, Pitch = 0.35f, PitchVariance = 0.1f }, Projectile.Center);

            // Body 32 cyan/gold, then 14 fast white sparks and 8 billowing gold haze.
            for (int i = 0; i < 32; i++)
            {
                int dustType = i % 3 == 0 ? DustID.GoldFlame : DustID.Electric;
                Dust burst = Dust.NewDustPerfect(
                    Projectile.Center,
                    dustType,
                    Main.rand.NextVector2Circular(5.2f, 5.2f),
                    40,
                    Color.Cyan,
                    Main.rand.NextFloat(0.95f, 1.5f));
                burst.noGravity = true;
            }

            KhaiosDust.SpawnWhiteSparks(Projectile.Center, 14, 4f, 9f);
            KhaiosDust.SpawnGoldHaze(Projectile.Center, 8, 8f);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            Vector2 origin = texture.Size() * 0.5f;
            Main.EntitySpriteDraw(
                texture,
                Projectile.Center - Main.screenPosition,
                null,
                Color.White,
                Projectile.rotation,
                origin,
                Projectile.scale,
                SpriteEffects.None,
                0);
            return false;
        }
    }

    /// <summary>
    /// Central storm-lance fired by Spirit of Khaios's Forgotten Thunder Split-Shot.
    /// Zero-gravity high-velocity bolt mirroring the player Forgotten Thunder Bow's central lightning arc.
    /// </summary>
    public class KhaiosThunderLance : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(GwynLightningSpear));

        public override void SetStaticDefaults()
        {
            Main.projFrames[Projectile.type] = 4;
        }

        public override void SetDefaults()
        {
            Projectile.width = 34;
            Projectile.height = 20;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 180;
        }

        public override void AI()
        {
            Projectile.rotation = Projectile.velocity.ToRotation();
            Projectile.frameCounter++;
            if (Projectile.frameCounter >= 4)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Projectile.type];
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.55f, 0.85f, 1.1f);

                // Body: 4 motes/tick spread back along this tick's step (gap = 19.5 px/t / 4 = ~5px),
                // jittered 6px across the bolt so it reads as a thick lance, not a thread.
                const int bodyMotesPerTick = 4;
                for (int i = 0; i < bodyMotesPerTick; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / bodyMotesPerTick;
                    int dustType = i % 2 == 0 ? DustID.Electric : DustID.GoldFlame;
                    Dust trail = Dust.NewDustPerfect(
                        Projectile.Center - Projectile.velocity * stepFraction + Main.rand.NextVector2Circular(6f, 6f),
                        dustType,
                        -Projectile.velocity * 0.12f + Main.rand.NextVector2Circular(1.4f, 1.4f),
                        30,
                        Color.Cyan,
                        Main.rand.NextFloat(1.0f, 1.5f));
                    trail.noGravity = true;
                }

                // Foreground: 2 white glints/tick along the bolt's leading half.
                for (int i = 0; i < 2; i++)
                {
                    Dust glint = Dust.NewDustPerfect(
                        Projectile.Center + Projectile.velocity * Main.rand.NextFloat(-0.5f, 0.5f),
                        DustID.WhiteTorch,
                        -Projectile.velocity * 0.05f + Main.rand.NextVector2Circular(1f, 1f),
                        0,
                        Color.White,
                        Main.rand.NextFloat(0.6f, 0.95f));
                    glint.noGravity = true;
                }

                // Background: a slow billowing gold wake every 2nd tick.
                if (Projectile.timeLeft % 2 == 0)
                {
                    KhaiosDust.SpawnGoldHaze(Projectile.Center - Projectile.velocity * 0.5f, 1, 4f);
                }
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Electrified, 240);
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item94 with { Volume = 0.55f, Pitch = 0.12f }, Projectile.Center);
            UsefulFunctions.ScreenShake(Projectile.Center, 3.2f, 10, distanceFalloff: 600f);

            // Body 40 cyan/gold (max ~1.9 with jitter; was 2.2), 22 fast white sparks, 14 billowing gold haze.
            for (int i = 0; i < 40; i++)
            {
                int dustType = i % 3 == 0 ? DustID.GoldFlame : DustID.Electric;
                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center,
                    dustType,
                    Main.rand.NextVector2Circular(7f, 7f),
                    30,
                    Color.Cyan,
                    Main.rand.NextFloat(1.0f, 1.55f));
                spark.noGravity = true;
            }

            KhaiosDust.SpawnWhiteSparks(Projectile.Center, 22, 6f, 12f);
            KhaiosDust.SpawnGoldHaze(Projectile.Center, 14, 12f);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            int frameHeight = texture.Height / Main.projFrames[Projectile.type];
            Rectangle frame = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = frame.Size() * 0.5f;
            SpriteEffects spriteEffects = Projectile.velocity.X < 0f
                ? SpriteEffects.None
                : SpriteEffects.FlipHorizontally;

            Main.EntitySpriteDraw(
                texture,
                Projectile.Center - Main.screenPosition,
                frame,
                Color.Lerp(Color.White, Color.Cyan, 0.35f),
                Projectile.rotation,
                origin,
                0.65f,
                spriteEffects,
                0);
            return false;
        }
    }

    /// <summary>
    /// Phase 2 Celestial Star Ring orbiter using the pixelated InterstellarVessel shader.
    /// Lifecycle: 45t harmless fade-in -> ~240t expanding orbit (105px -> 325px) that hurts on
    /// contact AND intercepts non-piercing player projectiles -> staggered 25t glint tell ->
    /// sequential launch directly at the player with a full stardust shatter on kill.
    /// ai[0] = owner SpiritOfKhaios whoAmI, ai[1] = base orbit angle, ai[2] = launch slot index.
    /// </summary>
    public class KhaiosOrbitStar : DynamicTrail
    {
        private const int SpawnFadeTicks = 45;
        private const int ExpandingOrbitTicks = 235;
        private const int LaunchGlintTicks = 25;
        private const int LaunchSlotStaggerTicks = 24;
        private const float StartOrbitRadius = 105f;
        private const float MaxOrbitRadius = 325f;
        private const float OrbitAngularSpeed = 0.036f;
        private const float LaunchSpeed = 15.5f;
        private const float BlockRadiusPixels = 38f;

        // Reaching ring: the orbit radius grows toward the target's distance from the ring centre (never below the
        // old 105 -> 325px sweep, never past 325 + 100 tiles), at up to RadiusGrowPerTick, so the ring sweeps through
        // a far player. The centre leaves the Spirit after the fade-in and drifts toward the target at RingDriftSpeed.
        // Spin is capped at MaxRimSpeed px/tick at the rim so a 1900px ring stays readable instead of whipping round.
        private const float MaxReachRadius = MaxOrbitRadius + 100f * 16f;
        private const float RadiusGrowPerTick = 9f;
        private const float RingDriftSpeed = 1.8f;
        private const float MaxRimSpeed = 16.5f;

        private static readonly string StarSoundBase = UsefulFunctions.RefactorableFilepath(typeof(CenterOfTheUniverseSound));
        private static int globalBlockSoundCooldown;

        private int ageTicks;
        private float currentAngle;
        private Vector2 ringCenter;
        private float currentRadius = StartOrbitRadius;
        private bool launched;
        private bool launchLocked;
        private Vector2 lockedLaunchDir;
        private Vector2 samplePointOffset1;
        private Vector2 samplePointOffset2;
        private bool exploded;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(HomingStarStar));

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
        }

        public override void SetDefaults()
        {
            Projectile.width = 40;
            Projectile.height = 40;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 600;

            trailWidth = 28;
            trailPointLimit = 180;
            trailMaxLength = 185;
            newPointDistance = 6f;
            collisionPadding = 0;
            NPCSource = false;
            trailCollision = false;
            normalCollision = true;
            noFadeOut = true;
            customEffect = ModContent.Request<Effect>(
                "tsorcRevamp/Effects/InterstellarVesselPixelated",
                AssetRequestMode.ImmediateLoad).Value;
        }

        public override bool? CanDamage()
        {
            return ageTicks >= SpawnFadeTicks;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (ageTicks < SpawnFadeTicks)
            {
                return false;
            }

            Vector2 closest = Vector2.Clamp(
                Projectile.Center,
                new Vector2(targetHitbox.Left, targetHitbox.Top),
                new Vector2(targetHitbox.Right, targetHitbox.Bottom));
            return Vector2.DistanceSquared(Projectile.Center, closest) <= 22f * 22f;
        }

        public override void AI()
        {
            if (ageTicks == 0)
            {
                currentAngle = Projectile.ai[1];
            }

            ageTicks++;
            if (globalBlockSoundCooldown > 0)
            {
                globalBlockSoundCooldown--;
            }

            int ownerIndex = (int)Projectile.ai[0];
            bool ownerAlive = ownerIndex >= 0
                && ownerIndex < Main.maxNPCs
                && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].type == ModContent.NPCType<SpiritOfKhaios>()
                && !SpiritOfKhaios.IsDying(Main.npc[ownerIndex]);

            if (!launched && !ownerAlive)
            {
                SpawnStarShatter();
                Projectile.Kill();
                return;
            }

            int slotIndex = (int)Math.Round(Projectile.ai[2]);
            int glintStartTick = SpawnFadeTicks + ExpandingOrbitTicks + slotIndex * LaunchSlotStaggerTicks;
            int launchTick = glintStartTick + LaunchGlintTicks;

            if (!launched)
            {
                NPC owner = Main.npc[ownerIndex];
                float spawnProgress = MathHelper.Clamp(ageTicks / (float)SpawnFadeTicks, 0f, 1f);
                fadeOut = spawnProgress * 0.95f;

                float orbitElapsed = Math.Max(0f, ageTicks - SpawnFadeTicks);
                float expandProgress = MathHelper.Clamp(orbitElapsed / ExpandingOrbitTicks, 0f, 1f);

                // Ring centre rides the Spirit through the fade-in, then drifts toward the target. Every star runs the same
                // rule on the same inputs, so the ring stays one ring.
                Player ringTarget = GetValidTarget(owner);
                if (ageTicks <= SpawnFadeTicks)
                {
                    ringCenter = owner.Center;
                }
                else if (ringTarget != null)
                {
                    Vector2 toTarget = ringTarget.Center - ringCenter;
                    float driftStep = Math.Min(RingDriftSpeed, toTarget.Length());
                    ringCenter += toTarget.SafeNormalize(Vector2.Zero) * driftStep;
                }

                // Radius: the old sweep floor, raised to the target's distance so the rim passes through them.
                float sweepFloorRadius = MathHelper.Lerp(StartOrbitRadius, MaxOrbitRadius, expandProgress);
                float desiredRadius = sweepFloorRadius;
                if (ringTarget != null && ageTicks > SpawnFadeTicks)
                {
                    float targetDistance = Vector2.Distance(ringTarget.Center, ringCenter);
                    desiredRadius = MathHelper.Clamp(Math.Max(sweepFloorRadius, targetDistance), StartOrbitRadius, MaxReachRadius);
                }

                float radiusChange = MathHelper.Clamp(desiredRadius - currentRadius, -RadiusGrowPerTick, RadiusGrowPerTick);
                currentRadius += radiusChange;

                float speedScale = MathHelper.Lerp(1.0f, 1.38f, expandProgress);
                float angularStep = OrbitAngularSpeed * speedScale;
                float rimCappedStep = MaxRimSpeed / Math.Max(1f, currentRadius);
                currentAngle += Math.Min(angularStep, rimCappedStep);

                Vector2 desiredCenter = ringCenter + currentAngle.ToRotationVector2() * currentRadius;
                Projectile.velocity = desiredCenter - Projectile.Center;
                Projectile.Center = desiredCenter;

                // Update trail AFTER moving the orbiter so vertex strip points never lag or kink on turns.
                base.AI();

                // Intercept non-piercing player projectiles while orbiting.
                if (ageTicks >= SpawnFadeTicks && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    InterceptPlayerProjectiles();
                }

                // Pre-launch glint telegraph.
                if (ageTicks >= glintStartTick)
                {
                    if (!launchLocked)
                    {
                        launchLocked = true;
                        Player target = GetValidTarget(owner);
                        lockedLaunchDir = target != null
                            ? (target.Center + target.velocity * 8f - Projectile.Center).SafeNormalize(Vector2.UnitX)
                            : currentAngle.ToRotationVector2();
                        Projectile.netUpdate = true;

                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(
                                new SoundStyle(StarSoundBase + "_Marked") with { Volume = 0.42f, Pitch = 0.15f },
                                Projectile.Center);
                        }
                    }

                    if (!Main.dedServ)
                    {
                        // Launch tell: ramps 1 -> 3 converging gold motes/tick over the 25t glint, plus a white
                        // spark every tick on the star itself.
                        float glintProgress = MathHelper.Clamp((ageTicks - glintStartTick) / (float)LaunchGlintTicks, 0f, 1f);
                        int glintMotes = 1 + (int)(glintProgress * 2.99f);
                        for (int i = 0; i < glintMotes; i++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(32f, 32f);
                            Dust glint = Dust.NewDustPerfect(
                                Projectile.Center + offset,
                                DustID.GoldFlame,
                                -offset * 0.14f,
                                20,
                                new Color(255, 225, 95),
                                Main.rand.NextFloat(1.0f, 1.45f));
                            glint.noGravity = true;
                        }

                        KhaiosDust.SpawnWhiteSparks(Projectile.Center, 1, 8f, 2.5f);
                    }
                }

                if (ageTicks >= launchTick)
                {
                    launched = true;
                    Projectile.tileCollide = true;
                    Projectile.penetrate = 1;
                    Projectile.timeLeft = 180;
                    Projectile.velocity = lockedLaunchDir * LaunchSpeed;

                    // Restart the comet tail cleanly at launch so the sudden angle pivot never folds the vertex strip.
                    trailPositions?.Clear();
                    trailRotations?.Clear();
                    lastPosition = Projectile.Center;
                    Projectile.netUpdate = true;

                    if (!Main.dedServ)
                    {
                        int hitVariant = (slotIndex % 3) + 1;
                        SoundEngine.PlaySound(
                            new SoundStyle(StarSoundBase + "_CirclingProjectileHit" + hitVariant) with { Volume = 0.48f },
                            Projectile.Center);
                    }
                }
            }
            else
            {
                base.AI();
                fadeOut = 1f;
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.5f, 0.72f, 1.0f);

                if (ageTicks <= SpawnFadeTicks)
                {
                    // Birth: 3 motes/tick (2 ice-blue, 1 gold) pulled in from a 40px ring over the 45t harmless
                    // fade-in, so the star visibly gathers before it can hurt.
                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(40f, 40f);
                        bool goldMote = i == 0;
                        Dust birth = Dust.NewDustPerfect(
                            Projectile.Center + offset,
                            goldMote ? DustID.GoldFlame : DustID.IceTorch,
                            -offset * 0.11f + Projectile.velocity,
                            25,
                            goldMote ? new Color(255, 232, 120) : Color.DeepSkyBlue,
                            Main.rand.NextFloat(0.95f, 1.35f));
                        birth.noGravity = true;
                    }

                    if (ageTicks == SpawnFadeTicks)
                    {
                        KhaiosDust.SpawnWhiteSparks(Projectile.Center, 12, 6f, 4f);
                    }
                }

                // Body: 3 motes/tick spread back along this tick's step (orbit ~4-16 px/t, launch 15.5 px/t,
                // so gaps stay <= ~5px), 1 gold to 2 ice-blue.
                const int bodyMotesPerTick = 3;
                for (int i = 0; i < bodyMotesPerTick; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / bodyMotesPerTick;
                    bool goldMote = i == 0;
                    Dust starDust = Dust.NewDustPerfect(
                        Projectile.Center - Projectile.velocity * stepFraction + Main.rand.NextVector2Circular(7f, 7f),
                        goldMote ? DustID.GoldFlame : DustID.IceTorch,
                        -Projectile.velocity * 0.10f + Main.rand.NextVector2Circular(1.0f, 1.0f),
                        20,
                        goldMote ? new Color(255, 232, 120) : Color.DeepSkyBlue,
                        Main.rand.NextFloat(0.9f, 1.35f));
                    starDust.noGravity = true;
                }

                // Head core (replaces the old star sprite): 5 blue motes/t packed inside 9px and carried with the
                // orb, plus a white-cyan glint, so the ribbon still has a bright readable tip. Scaled in with the
                // 45t spawn fade like the sprite was.
                float coreSpawnScale = MathHelper.Clamp(ageTicks / (float)SpawnFadeTicks, 0.4f, 1f);
                for (int i = 0; i < 5; i++)
                {
                    int coreType = DustID.IceTorch;
                    Color coreTint = Color.DeepSkyBlue;
                    if (i % 3 == 1)
                    {
                        coreType = DustID.BlueTorch;
                        coreTint = Color.RoyalBlue;
                    }
                    else if (i % 3 == 2)
                    {
                        coreType = DustID.Electric;
                        coreTint = Color.LightCyan;
                    }

                    Dust coreDust = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(9f, 9f),
                        coreType,
                        Projectile.velocity * 0.85f + Main.rand.NextVector2Circular(0.5f, 0.5f),
                        10,
                        coreTint,
                        Main.rand.NextFloat(1.0f, 1.45f) * coreSpawnScale);
                    coreDust.noGravity = true;
                }

                Dust coreGlint = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(4f, 4f), DustID.AncientLight,
                    Projectile.velocity * 0.85f, 0, Color.LightCyan, Main.rand.NextFloat(0.6f, 0.9f));
                coreGlint.noGravity = true;
            }
        }

        private void InterceptPlayerProjectiles()
        {
            float radiusSq = BlockRadiusPixels * BlockRadiusPixels;
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile other = Main.projectile[i];
                if (!other.active || !other.friendly || other.hostile || other.damage <= 0 || other.minion || other.sentry)
                {
                    continue;
                }

                // Only intercept standard finite-penetrate shots so player summons, whips, and beams stay reliable.
                if (other.penetrate < 0 || other.penetrate > 3)
                {
                    continue;
                }

                if (Vector2.DistanceSquared(Projectile.Center, other.Center) <= radiusSq)
                {
                    other.Kill();
                    SpawnDeflectSpark(other.Center);
                }
            }
        }

        private void SpawnDeflectSpark(Vector2 position)
        {
            if (Main.dedServ)
            {
                return;
            }

            if (globalBlockSoundCooldown <= 0)
            {
                globalBlockSoundCooldown = 14;
                SoundEngine.PlaySound(
                    new SoundStyle("tsorcRevamp/Sounds/HollowKnight/hero_thorn_counter") with { Volume = 0.36f, Pitch = 0.18f },
                    position);
            }

            for (int i = 0; i < 16; i++)
            {
                Dust spark = Dust.NewDustPerfect(
                    position,
                    i % 2 == 0 ? DustID.GoldFlame : DustID.Electric,
                    Main.rand.NextVector2Circular(4.5f, 4.5f),
                    30,
                    Color.Cyan,
                    Main.rand.NextFloat(0.9f, 1.35f));
                spark.noGravity = true;
            }

            KhaiosDust.SpawnWhiteSparks(position, 8, 3f, 8f);
        }

        private static Player GetValidTarget(NPC owner)
        {
            if (owner.target >= 0 && owner.target < Main.maxPlayers)
            {
                Player target = Main.player[owner.target];
                if (target.active && !target.dead)
                {
                    return target;
                }
            }

            return null;
        }

        public override void OnKill(int timeLeft)
        {
            SpawnStarShatter();
        }

        private void SpawnStarShatter()
        {
            if (exploded || Main.dedServ)
            {
                return;
            }

            exploded = true;
            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.38f, Pitch = 0.15f }, Projectile.Center);

            // Body 36 gold/ice-blue (max ~1.85 with jitter; was 2.1), 18 fast white sparks, 12 billowing haze.
            for (int i = 0; i < 36; i++)
            {
                int dustType = i % 3 == 0 ? DustID.GoldFlame : DustID.IceTorch;
                Dust burst = Dust.NewDustPerfect(
                    Projectile.Center,
                    dustType,
                    Main.rand.NextVector2Circular(6f, 6f),
                    40,
                    Color.DeepSkyBlue,
                    Main.rand.NextFloat(1.0f, 1.55f));
                burst.noGravity = true;
            }

            KhaiosDust.SpawnWhiteSparks(Projectile.Center, 18, 6f, 11f);
            KhaiosDust.SpawnGoldHaze(Projectile.Center, 12, 10f);
        }

        public override void SetEffectParameters(Effect effect)
        {
            trailWidth = 28;
            trailMaxLength = 185;

            effect.Parameters["noiseTexture"].SetValue(tsorcRevamp.NoiseWavy);
            effect.Parameters["length"].SetValue(MathF.Max(32f, trailCurrentLength));
            float pixelBlocksX = MathF.Max(1f, trailCurrentLength / 2f);
            float pixelBlocksY = MathF.Max(1f, trailWidth / 2f);
            effect.Parameters["PixelGrid"]?.SetValue(
                new Vector4(pixelBlocksX, pixelBlocksY, 1f / pixelBlocksX, 1f / pixelBlocksY));

            float velLen = Projectile.velocity.Length();
            float step = Main.gamePaused ? 0f : 0.0008f * MathF.Max(4f, velLen);
            samplePointOffset1.X = (samplePointOffset1.X + step * 2.5f) % 1f;
            samplePointOffset1.Y = (samplePointOffset1.Y - 0.001f + 1f) % 1f;
            samplePointOffset2.X = (samplePointOffset2.X + step * 3.1f) % 1f;
            samplePointOffset2.Y = (samplePointOffset2.Y + 0.001f) % 1f;

            effect.Parameters["samplePointOffset1"].SetValue(samplePointOffset1);
            effect.Parameters["samplePointOffset2"].SetValue(samplePointOffset2);
            effect.Parameters["fadeOut"].SetValue(fadeOut);
            effect.Parameters["speed"].SetValue(velLen);
            effect.Parameters["time"].SetValue(Main.GlobalTimeWrappedHourly);
            effect.Parameters["shaderColor"].SetValue(new Color(0.24f, 0.52f, 1.0f, 1.0f).ToVector4());
            effect.Parameters["secondaryColor"].SetValue(new Color(1.0f, 0.85f, 0.25f, 1.0f).ToVector4());
            effect.Parameters["WorldViewProjection"].SetValue(GetWorldViewProjectionMatrix());
        }

        public override bool PreDraw(ref Color lightColor)
        {
            base.PreDraw(ref lightColor);

            // DynamicTrail runs PreDraw twice: the additive pass renders the comet ribbon. The head is no longer a
            // star sprite (a literal star read as placeholder art); the dense blue dust core in AI replaces it.
            return false;
        }
    }

    /// <summary>
    /// Halo of Judgment blade: manifests in a 5-blade seraphic crown behind Spirit of Khaios's wings
    /// with 25t converging cyan-gold dust, tracks the target only within its spawn-locked horizontal
    /// hemisphere (never flipping 180 degrees), glints clearly, then launches sequentially.
    /// ai[0] = owner SpiritOfKhaios whoAmI, ai[1] = signed slot ((1..5) * castFacingSide), ai[2] = launch tick.
    /// </summary>
    public class KhaiosHaloBlade : ModProjectile
    {
        private const int BirthTicks = 25;
        private const int GlintLeadTicks = 16;
        // Each row keeps tracking the target through its glint and only locks its aim this many ticks before firing.
        private const int AimLockLeadTicks = 6;
        private const float LaunchSpeed = 16.5f;
        private const float MaxAimAngleFromHorizontal = 1.30f;

        // Draw-only idle float while the blade waits in the halo. Amplitudes are px / radians; the base
        // period is in ticks and each blade stretches it by up to +35% from its identity seed.
        private const float HoverAmplitudeX = 2.5f;
        private const float HoverAmplitudeY = 4f;
        private const float HoverTiltAmplitude = 0.06f;
        private const float HoverBasePeriodTicks = 72f;

        // Each volley is a row of 12 swords 30px apart, laid perpendicular to the row's shared aim (a level shot makes
        // a vertical wall, an angled shot a tilted one). The row centre sits 60px in front of and 40px above the
        // Spirit, nudged per volley so consecutive rows don't stack exactly. A row stays dormant (invisible, no dust)
        // until RowLeadTicks before its launch, so only about one row is on screen at a time.
        public const int RowSize = 12;
        private const float RowSpacingPixels = 30f;
        private const int RowLeadTicks = BirthTicks + 20 + GlintLeadTicks;

        // Hold fire: at the aim-lock tick, if the target is within 10 tiles of the Spirit (e.g. rolling through it),
        // the row pushes its lock and launch back a tick at a time, still tracking, until the target is 10+ tiles out.
        // After MaxHoldTicks of waiting the row shatters unfired rather than shooting into the floor.
        private const float MinFireDistancePixels = 10f * 16f;
        private const int MaxHoldTicks = 180;

        private int ageTicks;
        private int holdTicks;
        private bool launched;
        private int lockedFacingSide;
        private Vector2 lockedAimDir = Vector2.UnitX;

        // Custom single-frame 46x46 sword (no class owns it, so a literal path): tip at the top-right corner, pommel at
        // bottom-left, i.e. the blade points -45 deg at rotation 0, which the "+ PiOver4" rotations below assume.
        public override string Texture => "tsorcRevamp/Content/Projectiles/Enemy/Weapons/SkyFracture";

        // Damage capsule along the drawn blade, in sprite pixels from the centre along the blade axis: crossguard
        // ~-8px to tip ~+30px (pommel at -31 is harmless grip), 10px thick. Scaled by the launched draw scale.
        private const float BladeCapsuleBackPixels = 8f;
        private const float BladeCapsuleTipPixels = 30f;
        private const float BladeCapsuleThickness = 10f;
        private const float LaunchedDrawScale = 1.0f;

        public override void SetDefaults()
        {
            Projectile.width = 22;
            Projectile.height = 22;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 480;
        }

        public override bool? CanDamage()
        {
            return launched;
        }

        // Capsule along the drawn blade (crossguard to tip) instead of the 22px square, which covered only the
        // middle of the 65px sprite. Blade axis = rotation - PiOver4 (see Texture).
        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 bladeAxis = (Projectile.rotation - MathHelper.PiOver4).ToRotationVector2();
            Vector2 capsuleBack = Projectile.Center - bladeAxis * (BladeCapsuleBackPixels * LaunchedDrawScale);
            Vector2 capsuleTip = Projectile.Center + bladeAxis * (BladeCapsuleTipPixels * LaunchedDrawScale);
            return MeleeBladeCollision.SegmentIntersectsRect(capsuleBack, capsuleTip, BladeCapsuleThickness, targetHitbox);
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(launched);
            writer.Write((sbyte)lockedFacingSide);
            writer.WriteVector2(lockedAimDir);
            writer.Write((short)holdTicks);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            launched = reader.ReadBoolean();
            lockedFacingSide = reader.ReadSByte();
            lockedAimDir = reader.ReadVector2();
            holdTicks = reader.ReadInt16();
        }

        public override void AI()
        {
            ageTicks++;
            int ownerIndex = (int)Projectile.ai[0];

            // ai[1] = facing side * ((volley + 1) * 16 + row index), packed so one float carries all three.
            int signedSlot = (int)Math.Round(Projectile.ai[1]);
            int packedSlot = Math.Abs(signedSlot);
            int slotIndex = Math.Clamp(packedSlot / 16 - 1, 0, 4);
            int rowIndex = Math.Clamp(packedSlot % 16, 0, RowSize - 1);
            bool rowLeader = rowIndex == 0;
            int scheduledLaunchTick = Math.Max(BirthTicks + GlintLeadTicks, (int)Math.Round(Projectile.ai[2]));
            int birthStartTick = Math.Max(0, scheduledLaunchTick - RowLeadTicks);
            int birthAge = ageTicks - birthStartTick;

            // Lock and launch slide back by however long the row has held fire (see MinFireDistancePixels).
            int launchTick = scheduledLaunchTick + holdTicks;

            if (lockedFacingSide == 0)
            {
                lockedFacingSide = signedSlot < 0 ? -1 : 1;
                lockedAimDir = new Vector2(lockedFacingSide, 0f);
            }

            bool ownerAlive = ownerIndex >= 0
                && ownerIndex < Main.maxNPCs
                && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].type == ModContent.NPCType<SpiritOfKhaios>()
                && !SpiritOfKhaios.IsDying(Main.npc[ownerIndex]);

            if (!launched)
            {
                if (!ownerAlive)
                {
                    Projectile.Kill();
                    return;
                }

                NPC owner = Main.npc[ownerIndex];

                // Row centre in front of the Spirit; volleys alternate +-18px vertically so back-to-back rows differ.
                float volleyNudge = 18f;
                if (slotIndex % 2 == 1)
                {
                    volleyNudge = -18f;
                }

                Vector2 rowCenter = owner.Center + new Vector2(lockedFacingSide * 60f, -40f + volleyNudge);
                Vector2 rowAxis = new Vector2(-lockedAimDir.Y, lockedAimDir.X);
                float rowOffset = (rowIndex - (RowSize - 1) * 0.5f) * RowSpacingPixels;
                Projectile.Center = Vector2.Lerp(Projectile.Center, rowCenter + rowAxis * rowOffset, 0.25f);
                Projectile.velocity = Vector2.Zero;

                Player target = (owner.target >= 0 && owner.target < Main.maxPlayers && Main.player[owner.target].active && !Main.player[owner.target].dead)
                    ? Main.player[owner.target]
                    : null;

                // Hold fire while the target is inside 10 tiles of the Spirit at the lock tick. Every machine runs it
                // (each blade must lock in step with its row); the server pushes holdTicks so clients re-align.
                bool atLockTick = ageTicks == launchTick - AimLockLeadTicks;
                if (atLockTick && target != null)
                {
                    float targetDistance = Vector2.Distance(target.Center, owner.Center);
                    if (targetDistance < MinFireDistancePixels)
                    {
                        if (holdTicks >= MaxHoldTicks)
                        {
                            Projectile.Kill();
                            return;
                        }

                        holdTicks++;
                        launchTick++;

                        if (Main.netMode == NetmodeID.Server && holdTicks % 10 == 1)
                        {
                            Projectile.netUpdate = true;
                        }
                    }
                }

                // The whole row aims from its centre, so all 12 swords share one direction and fly parallel.
                if (ageTicks < launchTick - AimLockLeadTicks && target != null)
                {
                    Vector2 aimPoint = target.Center + target.velocity * 10f;
                    Vector2 toTarget = aimPoint - rowCenter;

                    // Track only while the player remains on this blade's locked horizontal side; if the player
                    // crosses behind the boss, keep the last forward-side aim so blades never flip 180 degrees.
                    if (toTarget.X * lockedFacingSide > 0f)
                    {
                        float forwardBaseAngle = lockedFacingSide > 0 ? 0f : MathF.PI;
                        float desiredAngle = toTarget.ToRotation();
                        float clampedOffset = MathHelper.Clamp(
                            MathHelper.WrapAngle(desiredAngle - forwardBaseAngle),
                            -MaxAimAngleFromHorizontal,
                            MaxAimAngleFromHorizontal);
                        lockedAimDir = (forwardBaseAngle + clampedOffset).ToRotationVector2();
                    }
                }

                Projectile.rotation = lockedAimDir.ToRotation() + MathHelper.PiOver4;

                // Dormant rows are invisible and silent; they only hold position and aim.
                bool manifested = birthAge > 0;
                if (!Main.dedServ && manifested)
                {
                    if (birthAge <= BirthTicks)
                    {
                        // Converging manifest body, per sword (x8 per row): 1 cyan Electric or GoldFlame mote/tick pulled
                        // in from a 30px ring; velocity 0.12x offset reaches the blade in ~8t.
                        Vector2 offset = Main.rand.NextVector2CircularEdge(30f, 30f);
                        bool goldMote = Main.rand.NextBool(3);
                        Dust birth = Dust.NewDustPerfect(
                            Projectile.Center + offset,
                            goldMote ? DustID.GoldFlame : DustID.Electric,
                            -offset * 0.12f,
                            40,
                            goldMote ? Color.White : Color.Cyan,
                            Main.rand.NextFloat(0.95f, 1.35f));
                        birth.noGravity = true;

                        // Foreground: a small white glint every 2nd tick drawn in from 18px, so the outline sparkles.
                        if (birthAge % 2 == 0)
                        {
                            Vector2 glintOffset = Main.rand.NextVector2CircularEdge(18f, 18f);
                            Dust birthGlint = Dust.NewDustPerfect(
                                Projectile.Center + glintOffset,
                                DustID.WhiteTorch,
                                -glintOffset * 0.16f,
                                10,
                                Color.White,
                                Main.rand.NextFloat(0.55f, 0.9f));
                            birthGlint.noGravity = true;
                        }

                        // Fully formed: a small white snap on each blade so the row's arrival is readable.
                        if (birthAge == BirthTicks)
                        {
                            for (int i = 0; i < 6; i++)
                            {
                                Dust formFlash = Dust.NewDustPerfect(
                                    Projectile.Center,
                                    DustID.WhiteTorch,
                                    Main.rand.NextVector2Circular(2.4f, 2.4f),
                                    0,
                                    Color.White,
                                    Main.rand.NextFloat(1.0f, 1.4f));
                                formFlash.noGravity = true;
                            }
                        }
                    }
                    else if (ageTicks == launchTick - GlintLeadTicks)
                    {
                        if (rowLeader)
                        {
                            SoundEngine.PlaySound(
                                new SoundStyle("tsorcRevamp/Sounds/DST/DarkSwordSummon1") with { Volume = 0.34f, Pitch = 0.32f },
                                Projectile.Center);
                        }

                        // White-gold glint on each blade when the row's aim locks before launch.
                        for (int i = 0; i < 5; i++)
                        {
                            Dust lockGlint = Dust.NewDustPerfect(
                                Projectile.Center + Main.rand.NextVector2Circular(10f, 10f),
                                i % 2 == 0 ? DustID.WhiteTorch : DustID.GoldFlame,
                                Main.rand.NextVector2Circular(3.2f, 3.2f),
                                0,
                                Color.White,
                                Main.rand.NextFloat(1.05f, 1.55f));
                            lockGlint.noGravity = true;
                        }
                    }
                }

                if (ageTicks >= launchTick)
                {
                    launched = true;
                    Projectile.tileCollide = true;
                    Projectile.timeLeft = 180;
                    Projectile.velocity = lockedAimDir * LaunchSpeed;
                    Projectile.netUpdate = true;

                    if (!Main.dedServ)
                    {
                        if (rowLeader)
                        {
                            SoundEngine.PlaySound(
                                new SoundStyle("tsorcRevamp/Sounds/HollowKnight/hornet_dash") with { Volume = 0.34f, Pitch = 0.24f },
                                Projectile.Center);
                        }

                        // Release snap per blade: 6 motes thrown backwards in a +-0.9 rad cone off the launch direction,
                        // white sparks fast (6-10 px/t) and gold body slower (3-6 px/t).
                        for (int i = 0; i < 6; i++)
                        {
                            bool spark = i % 2 == 0;
                            float coneAngle = Main.rand.NextFloat(-0.9f, 0.9f);
                            float burstSpeed = spark ? Main.rand.NextFloat(6f, 10f) : Main.rand.NextFloat(3f, 6f);
                            Vector2 burstVelocity = (-lockedAimDir).RotatedBy(coneAngle) * burstSpeed;
                            Dust releaseSnap = Dust.NewDustPerfect(
                                Projectile.Center,
                                spark ? DustID.WhiteTorch : DustID.GoldFlame,
                                burstVelocity,
                                spark ? 0 : 30,
                                Color.White,
                                spark ? Main.rand.NextFloat(0.6f, 0.95f) : Main.rand.NextFloat(1.0f, 1.4f));
                            releaseSnap.noGravity = true;
                        }
                    }
                }

                return;
            }

            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver4;

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.4f, 0.8f, 1.0f);

                // No flight trail: twelve blades fly together, and the trail behind them was cut on request.
            }
        }

        public override void OnKill(int timeLeft)
        {
            // A dormant (never shown) blade leaves silently, e.g. when the Spirit dies before its row manifests.
            int launchTick = Math.Max(BirthTicks + GlintLeadTicks, (int)Math.Round(Projectile.ai[2])) + holdTicks;
            bool wasShown = launched || ageTicks > launchTick - RowLeadTicks;
            if (Main.dedServ || !wasShown)
            {
                return;
            }

            // Twelve blades of a row shatter together, so only two of them (rows 0 and 6) carry the sound.
            int rowIndex = (int)Math.Round(Math.Abs(Projectile.ai[1])) % 16;
            if (rowIndex % 6 == 0)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.30f, Pitch = 0.28f }, Projectile.Center);
            }

            // Body, per blade (x8 per row): 10 white + 6 silver shatter motes at 1.0-1.5 (max ~1.8 with spawn jitter).
            for (int i = 0; i < 10; i++)
            {
                Dust whiteCore = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(10f, 10f),
                    DustID.WhiteTorch,
                    Main.rand.NextVector2Circular(5.2f, 5.2f),
                    0,
                    Color.White,
                    Main.rand.NextFloat(1.0f, 1.5f));
                whiteCore.noGravity = true;
            }

            for (int i = 0; i < 6; i++)
            {
                Dust silverShard = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(8f, 8f),
                    DustID.SilverFlame,
                    Main.rand.NextVector2Circular(4.6f, 4.6f),
                    20,
                    Color.White,
                    Main.rand.NextFloat(0.95f, 1.4f));
                silverShard.noGravity = true;
            }

            // Foreground: 8 small fast glints (~1.8x body speed) for a sharp leading edge.
            for (int i = 0; i < 8; i++)
            {
                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center,
                    DustID.AncientLight,
                    Main.rand.NextVector2Circular(9.5f, 9.5f),
                    0,
                    Color.White,
                    Main.rand.NextFloat(0.5f, 0.95f));
                glint.noGravity = true;
            }

            // Background: 4 slow gold motes that spawn small and billow (fadeIn above spawn scale), so the
            // shatter fades out instead of ending on a hard cut.
            for (int i = 0; i < 4; i++)
            {
                // dust-lint: ok - faint background atmosphere layer (alpha 150 per vfx-dust-tips §3b)
                Dust haze = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(12f, 12f),
                    DustID.GoldFlame,
                    Main.rand.NextVector2Circular(1.8f, 1.8f),
                    150,
                    Color.White,
                    Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int launchTick = Math.Max(BirthTicks + GlintLeadTicks, (int)Math.Round(Projectile.ai[2])) + holdTicks;
            int birthStartTick = Math.Max(0, launchTick - RowLeadTicks);
            float birthScale = MathHelper.Clamp((ageTicks - birthStartTick) / (float)BirthTicks, 0f, 1f);
            if (birthScale <= 0f)
            {
                return false;
            }

            bool inGlint = !launched && ageTicks >= launchTick - GlintLeadTicks;

            Texture2D bladeTex = TextureAssets.Projectile[Projectile.type].Value;
            Color tint = Color.Lerp(Color.White, new Color(255, 230, 130), inGlint ? 0.55f : 0.28f) * birthScale;
            // 46px custom sprite (~65px diagonal): 0.9 while waiting in the crown, 1.0 in the glint and in flight.
            float drawScale = birthScale * 0.9f;
            if (inGlint || launched)
            {
                drawScale = birthScale * LaunchedDrawScale;
            }

            // Each waiting blade bobs on its own slow Lissajous loop so the halo doesn't move as one rigid plate.
            // Seeded from Projectile.identity (same on every machine, unlike whoAmI) - no Main.rand, nothing synced.
            // Draw-only: the hitbox never moves. The float fades out over the glint so the launch starts exactly
            // at the real Center with the locked aim, and is zero once launched.
            Vector2 hoverOffset = Vector2.Zero;
            float hoverTilt = 0f;

            if (!launched)
            {
                float glintElapsed = ageTicks - (launchTick - GlintLeadTicks);
                float glintFade = 1f - MathHelper.Clamp(glintElapsed / GlintLeadTicks, 0f, 1f);
                float hoverStrength = birthScale * glintFade;

                // Golden-ratio fractions spread the seeds evenly, so neighbouring identities never bob in step.
                float seedPhase = (Projectile.identity * 0.618034f) % 1f;
                float seedSpeed = (Projectile.identity * 0.381966f + 0.5f) % 1f;
                float periodTicks = HoverBasePeriodTicks * (1f + 0.35f * seedSpeed);
                float hoverAngle = MathHelper.TwoPi * (ageTicks / periodTicks + seedPhase);

                // Vertical runs at 1x, horizontal at 0.6x, tilt at 0.8x, so the loop never visibly repeats.
                hoverOffset.X = MathF.Sin(hoverAngle * 0.6f + 1.7f) * HoverAmplitudeX * hoverStrength;
                hoverOffset.Y = MathF.Sin(hoverAngle) * HoverAmplitudeY * hoverStrength;
                hoverTilt = MathF.Sin(hoverAngle * 0.8f + 0.9f) * HoverTiltAmplitude * hoverStrength;
            }

            Vector2 drawPos = Projectile.Center + hoverOffset - Main.screenPosition;
            float drawRotation = Projectile.rotation + hoverTilt;

            Vector2 bladeOrigin = bladeTex.Size() * 0.5f;

            Main.EntitySpriteDraw(
                bladeTex,
                drawPos,
                null,
                tint,
                drawRotation,
                bladeOrigin,
                drawScale,
                SpriteEffects.None,
                0);
            return false;
        }
    }

    /// <summary>
    /// Seraphic Afterimage Echo left behind at Spirit of Khaios's prior perch during Split-Shots
    /// and aerial blinks. Shows a translucent golden-white silhouette + aim sightline, fires one
    /// delayed cross-angle KhaiosThunderArrow, then fades cleanly with spirit dust.
    /// ai[0] = target player whoAmI.
    /// </summary>
    public class KhaiosSeraphEcho : ModProjectile
    {
        private const int TotalLifetimeTicks = 60;
        private const int FireTick = 42;

        private int elapsedTicks;
        private Vector2 lockedAimDir = Vector2.UnitX;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(SpiritOfKhaios));

        public override void SetDefaults()
        {
            Projectile.width = 28;
            Projectile.height = 46;
            Projectile.hostile = false;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = TotalLifetimeTicks;
        }

        public override bool? CanDamage() => false;

        public override void AI()
        {
            elapsedTicks++;
            Projectile.velocity = Vector2.Zero;

            int targetIndex = (int)Projectile.ai[0];
            Player target = (targetIndex >= 0 && targetIndex < Main.maxPlayers && Main.player[targetIndex].active && !Main.player[targetIndex].dead)
                ? Main.player[targetIndex]
                : null;

            if (elapsedTicks < FireTick - 14 && target != null)
            {
                lockedAimDir = (target.Center + target.velocity * 12f - Projectile.Center).SafeNormalize(Vector2.UnitX);
            }

            if (elapsedTicks == 1 && !Main.dedServ)
            {
                SoundEngine.PlaySound(
                    new SoundStyle("tsorcRevamp/Sounds/Runeterra/Shunpo2") with { Volume = 0.42f, Pitch = 0.12f },
                    Projectile.Center);

                // Arrival: the echo is left behind in a body-sized puff of gold haze and white glints.
                KhaiosDust.SpawnGoldHaze(Projectile.Center, 10, 14f);
                KhaiosDust.SpawnWhiteSparks(Projectile.Center, 10, 14f, 3.5f);
            }

            if (elapsedTicks == FireTick)
            {
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item5 with { Volume = 0.52f, Pitch = 0.08f }, Projectile.Center);
                    SoundEngine.PlaySound(SoundID.Item94 with { Volume = 0.28f, Pitch = 0.35f }, Projectile.Center);

                    // Release snap: 14 gold/cyan motes thrown along the shot in a ±0.5 rad cone, plus white sparks.
                    Vector2 muzzle = Projectile.Center + lockedAimDir * 14f;
                    for (int i = 0; i < 14; i++)
                    {
                        Vector2 snapVelocity = lockedAimDir.RotatedBy(Main.rand.NextFloat(-0.5f, 0.5f)) * Main.rand.NextFloat(3f, 7f);
                        Dust releaseSnap = Dust.NewDustPerfect(
                            muzzle,
                            i % 2 == 0 ? DustID.GoldFlame : DustID.Electric,
                            snapVelocity,
                            20,
                            new Color(255, 232, 120),
                            Main.rand.NextFloat(1.0f, 1.4f));
                        releaseSnap.noGravity = true;
                    }

                    KhaiosDust.SpawnWhiteSparks(muzzle, 8, 4f, 7f);
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectile(
                        Projectile.GetSource_FromThis(),
                        Projectile.Center,
                        lockedAimDir * KhaiosThunderArrow.LaunchSpeed,
                        ModContent.ProjectileType<KhaiosThunderArrow>(),
                        Projectile.damage,
                        2f,
                        Main.myPlayer);
                }
            }

            if (!Main.dedServ)
            {
                if (elapsedTicks >= 16 && elapsedTicks < FireTick)
                {
                    // Converging golden-cyan bow sparks replace any straight sightline before the echo fires.
                    // Ramps 1 -> 3 motes/tick over the 26t draw (ticks 16-41) so the release is readable.
                    float drawProgress = (elapsedTicks - 16) / (float)(FireTick - 16);
                    int sparkCount = 1 + (int)(drawProgress * 2.99f);
                    for (int i = 0; i < sparkCount; i++)
                    {
                        Vector2 sparkOffset = Main.rand.NextVector2CircularEdge(28f, 28f);
                        Dust aimSpark = Dust.NewDustPerfect(
                            Projectile.Center + lockedAimDir * 14f + sparkOffset,
                            i % 2 == 0 ? DustID.GoldFlame : DustID.Electric,
                            -sparkOffset * 0.14f,
                            20,
                            new Color(255, 232, 120),
                            Main.rand.NextFloat(0.95f, 1.4f));
                        aimSpark.noGravity = true;
                    }
                }
                else if (elapsedTicks % 3 == 0)
                {
                    // dust-lint: ok (stationary spirit echo ambient motes)
                    Dust mote = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(16f, 22f),
                        Main.rand.NextBool(3) ? DustID.GoldFlame : DustID.Ghost,
                        new Vector2(0f, Main.rand.NextFloat(-1.4f, -0.3f)),
                        70,
                        new Color(255, 232, 130),
                        Main.rand.NextFloat(0.85f, 1.35f));
                    mote.noGravity = true;
                }
            }
        }

        // Exit: the echo dissolves into gold haze rather than blinking out at the end of its 60t life.
        public override void OnKill(int timeLeft)
        {
            KhaiosDust.SpawnGoldHaze(Projectile.Center, 12, 16f);
            KhaiosDust.SpawnWhiteSparks(Projectile.Center, 6, 14f, 2.5f);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float fadeIn = MathHelper.Clamp(elapsedTicks / 12f, 0f, 1f);
            float fadeOut = MathHelper.Clamp((TotalLifetimeTicks - elapsedTicks) / 14f, 0f, 1f);
            float alpha = fadeIn * fadeOut * 0.72f;

            Texture2D spiritTex = TextureAssets.Projectile[Projectile.type].Value;
            SpriteEffects flip = lockedAimDir.X < 0f ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            Color ghostTint = new Color(255, 238, 165) * alpha;

            Main.EntitySpriteDraw(
                spiritTex,
                Projectile.Center - Main.screenPosition,
                null,
                ghostTint,
                0f,
                spiritTex.Size() * 0.5f,
                1.05f,
                flip,
                0);
            return false;
        }
    }

    /// <summary>
    /// Spirit of Khaios's Paladin's Shield Consecrated Light beam (uses EnemyConsecratedLight.png).
    /// 60t growing golden 1x3-tile charge at the shield (no straight telegraph line) that locks aim
    /// 20t before firing, then fires for 120t (2 seconds) while slowly sweeping toward the player.
    /// Stops at 100 tiles (1600px), the first solid tile, or a living player, erupting with heavy
    /// golden-white dusts at origin, along the shaft, and continuously on impact.
    /// ai[0] = owner SpiritOfKhaios whoAmI.
    /// </summary>
    public class KhaiosShieldLightBeam : ModProjectile
    {
        public const int ChargeTicks = 60;
        public const int LockLeadTicks = 30;
        public const int FiringTicks = 120;
        public const int FadeOutTicks = 10;
        public const int TotalDurationTicks = ChargeTicks + FiringTicks + FadeOutTicks;

        private const float MaxRangePixels = 100f * 16f;

        // Firing is an accelerating sweep, not tracking: angle = lockedAngle + sweepSign * 0.5 * accel * t^2. Over the
        // 120t fire it covers 1.6 rad (~92 deg), starting at 0 and ending at 0.026 rad/t (~8 px/t at 300px), so the
        // early sweep can be walked out of and the late one rolled through (22px beam crosses a player in ~5t).
        private const float SweepAccelRadPerTickSquared = 0.000222f;
        // Telegraph: the beam sprite at 5% opacity along the aim line during the charge.
        private const float TelegraphOpacity = 0.05f;
        private const float ChargeAimTurnRateRadPerTick = 0.14f;
        private const float RayStepPixels = 8f;
        private const float BeamHitWidthPixels = 22f;

        private static readonly Rectangle HeadRect = new Rectangle(0, 0, 30, 24);
        private static readonly Rectangle BodyRect = new Rectangle(0, 26, 30, 30);
        private static readonly Rectangle TailRect = new Rectangle(0, 58, 30, 24);

        private int elapsedTicks;
        private float beamAngle;
        private bool aimInitialized;
        private float currentLength = 64f;
        private bool hitSomething;
        // Set by the server at the lock tick and synced; the sweep is computed from these on every machine.
        private float lockedAngle;
        private float sweepSign = 1f;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EnemyConsecratedLight));

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Projectile.type] = 2400;
        }

        public override void SetDefaults()
        {
            Projectile.width = 24;
            Projectile.height = 24;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = TotalDurationTicks + 8;
        }

        public override bool? CanDamage()
        {
            return elapsedTicks >= ChargeTicks && elapsedTicks < ChargeTicks + FiringTicks;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(elapsedTicks);
            writer.Write(beamAngle);
            writer.Write(aimInitialized);
            writer.Write(currentLength);
            writer.Write(hitSomething);
            writer.Write(lockedAngle);
            writer.Write(sweepSign);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            elapsedTicks = reader.ReadInt32();
            beamAngle = reader.ReadSingle();
            aimInitialized = reader.ReadBoolean();
            currentLength = reader.ReadSingle();
            hitSomething = reader.ReadBoolean();
            lockedAngle = reader.ReadSingle();
            sweepSign = reader.ReadSingle();
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (CanDamage() != true)
            {
                return false;
            }

            Vector2 origin = Projectile.Center;
            Vector2 beamDir = beamAngle.ToRotationVector2();
            // Extend collision segment slightly past the visual truncation so stopping on the player still registers hits.
            Vector2 end = origin + beamDir * (currentLength + 14f);
            float collisionPoint = 0f;
            return Collision.CheckAABBvLineCollision(
                targetHitbox.TopLeft(),
                targetHitbox.Size(),
                origin,
                end,
                BeamHitWidthPixels,
                ref collisionPoint);
        }

        public override void AI()
        {
            int ownerIndex = (int)Projectile.ai[0];
            bool ownerAlive = ownerIndex >= 0
                && ownerIndex < Main.maxNPCs
                && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].type == ModContent.NPCType<SpiritOfKhaios>()
                && !SpiritOfKhaios.IsDying(Main.npc[ownerIndex]);

            if (!ownerAlive)
            {
                Projectile.Kill();
                return;
            }

            NPC owner = Main.npc[ownerIndex];
            Player target = GetValidTarget(owner);

            // Anchor directly at Spirit of Khaios's raised Paladin's Shield front.
            int facingSide = owner.direction >= 0 ? 1 : -1;
            Vector2 shieldOrigin = owner.Center + new Vector2(facingSide * 22f, -2f);
            Projectile.Center = shieldOrigin;
            Projectile.velocity = Vector2.Zero;

            if (!aimInitialized)
            {
                aimInitialized = true;
                if (target != null)
                {
                    beamAngle = (target.Center - shieldOrigin).SafeNormalize(new Vector2(facingSide, 0f)).ToRotation();
                }
                else
                {
                    beamAngle = facingSide > 0 ? 0f : MathF.PI;
                }
            }

            elapsedTicks++;

            // Phase 1: 60-tick growing golden 1x3-tile charge at shield point; the aim tracks, then locks 30t before firing.
            if (elapsedTicks < ChargeTicks)
            {
                bool beforeLockWindow = elapsedTicks < ChargeTicks - LockLeadTicks;
                if (beforeLockWindow && target != null && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    float desiredAngle = (target.Center - shieldOrigin).SafeNormalize(new Vector2(facingSide, 0f)).ToRotation();
                    float step = MathHelper.Clamp(MathHelper.WrapAngle(desiredAngle - beamAngle), -ChargeAimTurnRateRadPerTick, ChargeAimTurnRateRadPerTick);
                    beamAngle = MathHelper.WrapAngle(beamAngle + step);
                    owner.direction = MathF.Cos(beamAngle) >= 0f ? 1 : -1;

                    // Clients draw the telegraph along this angle, so keep it fresh while it tracks.
                    if (elapsedTicks % 6 == 0)
                    {
                        Projectile.netUpdate = true;
                    }
                }

                if (elapsedTicks == ChargeTicks - LockLeadTicks)
                {
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        // Lock: the sweep starts here and turns toward the side the player is moving across the line
                        // (perpendicular speed over 0.5 px/t), else a random side.
                        lockedAngle = beamAngle;
                        sweepSign = Main.rand.NextBool() ? 1f : -1f;
                        if (target != null)
                        {
                            Vector2 lockedDir = lockedAngle.ToRotationVector2();
                            Vector2 lockedPerp = new Vector2(-lockedDir.Y, lockedDir.X);
                            float crossSpeed = Vector2.Dot(target.velocity, lockedPerp);
                            if (Math.Abs(crossSpeed) > 0.5f)
                            {
                                sweepSign = Math.Sign(crossSpeed);
                            }
                        }

                        Projectile.netUpdate = true;
                    }

                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.36f, Pitch = 0.08f }, shieldOrigin);
                        for (int i = 0; i < 16; i++)
                        {
                            Vector2 burstPos = shieldOrigin + new Vector2(Main.rand.NextFloat(-8f, 8f), Main.rand.NextFloat(-24f, 24f));
                            Dust lockFlash = Dust.NewDustPerfect(
                                burstPos,
                                i % 2 == 0 ? DustID.WhiteTorch : DustID.GoldFlame,
                                Main.rand.NextVector2Circular(4.2f, 4.2f),
                                0,
                                Color.White,
                                Main.rand.NextFloat(1.1f, 1.6f));
                            lockFlash.noGravity = true;
                        }
                    }
                }

                EmitShieldChargeDust(shieldOrigin, elapsedTicks / (float)ChargeTicks);

                // Telegraph line: length solved like the live beam so the 5% ghost sprite stops at walls too.
                Vector2 aimDir = beamAngle.ToRotationVector2();
                SolveBeamTermination(shieldOrigin, aimDir, out currentLength, out hitSomething);

                // Dust streaming out of the shield along the aim: 2/t while tracking, 3/t plus a white spark once
                // locked, so the lock reads as the line brightening.
                if (!Main.dedServ)
                {
                    bool locked = !beforeLockWindow;
                    int streamCount = 2;
                    if (locked)
                    {
                        streamCount = 3;
                    }

                    for (int i = 0; i < streamCount; i++)
                    {
                        Vector2 streamPos = shieldOrigin + aimDir * Main.rand.NextFloat(10f, 40f) + Main.rand.NextVector2Circular(3f, 3f);
                        Vector2 streamVelocity = aimDir * Main.rand.NextFloat(6f, 11f);
                        Dust stream = Dust.NewDustPerfect(streamPos, DustID.GoldFlame, streamVelocity, 40, new Color(255, 225, 120), Main.rand.NextFloat(0.95f, 1.3f));
                        stream.noGravity = true;
                    }

                    if (locked)
                    {
                        Dust lockSpark = Dust.NewDustPerfect(shieldOrigin + aimDir * Main.rand.NextFloat(14f, 30f), DustID.WhiteTorch,
                            aimDir * Main.rand.NextFloat(8f, 13f), 0, Color.White, Main.rand.NextFloat(0.6f, 0.9f));
                        lockSpark.noGravity = true;
                    }
                }

                return;
            }

            // Ignition moment on tick 60.
            if (elapsedTicks == ChargeTicks)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.netUpdate = true;
                }

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.58f, Pitch = 0.22f }, shieldOrigin);
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.32f, Pitch = 0.12f }, shieldOrigin);
                    UsefulFunctions.ScreenShake(shieldOrigin, 4.5f, 14, distanceFalloff: 850f);
                }
            }

            // Phase 2: 2-second accelerating sweep from the locked line. No tracking: the angle is a pure function of
            // the synced lockedAngle, sweepSign and elapsedTicks, so every machine draws and hits the same beam.
            bool isFiring = elapsedTicks < ChargeTicks + FiringTicks;
            int sweepTicks = Math.Min(elapsedTicks - ChargeTicks, FiringTicks);
            float sweepAngle = 0.5f * SweepAccelRadPerTickSquared * sweepTicks * sweepTicks;
            beamAngle = MathHelper.WrapAngle(lockedAngle + sweepSign * sweepAngle);

            if (isFiring && Main.netMode != NetmodeID.MultiplayerClient)
            {
                owner.direction = MathF.Cos(beamAngle) >= 0f ? 1 : -1;
            }

            // Keep shieldOrigin aligned if owner.direction flipped during the sweep.
            int liveFacing = owner.direction >= 0 ? 1 : -1;
            shieldOrigin = owner.Center + new Vector2(liveFacing * 22f, -2f);
            Projectile.Center = shieldOrigin;

            Vector2 beamDir = beamAngle.ToRotationVector2();
            SolveBeamTermination(shieldOrigin, beamDir, out currentLength, out hitSomething);

            if (!Main.dedServ && isFiring)
            {
                EmitActiveBeamDust(shieldOrigin, beamDir, currentLength, hitSomething);
            }

            if (elapsedTicks >= TotalDurationTicks)
            {
                Projectile.Kill();
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire3, 180);
        }

        private static Player GetValidTarget(NPC owner)
        {
            if (owner.target >= 0 && owner.target < Main.maxPlayers)
            {
                Player target = Main.player[owner.target];
                if (target.active && !target.dead)
                {
                    return target;
                }
            }

            return null;
        }

        private static void SolveBeamTermination(Vector2 origin, Vector2 beamDir, out float beamLength, out bool stoppedOnTarget)
        {
            float solidStopDist = MaxRangePixels;
            bool hitTile = false;

            for (float dist = RayStepPixels; dist <= MaxRangePixels; dist += RayStepPixels)
            {
                Vector2 sample = origin + beamDir * dist;
                int tileX = (int)(sample.X / 16f);
                int tileY = (int)(sample.Y / 16f);

                if (tileX < 2 || tileX >= Main.maxTilesX - 2 || tileY < 2 || tileY >= Main.maxTilesY - 2)
                {
                    solidStopDist = dist;
                    hitTile = true;
                    break;
                }

                Tile tile = Framing.GetTileSafely(tileX, tileY);
                if (tile.HasUnactuatedTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType])
                {
                    solidStopDist = dist;
                    hitTile = true;
                    break;
                }
            }

            // Also stop the beam right at the nearest living player it intersects.
            float bestDist = solidStopDist;
            bool hitPlayer = false;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player player = Main.player[i];
                if (!player.active || player.dead)
                {
                    continue;
                }

                Rectangle hitBox = player.Hitbox;
                hitBox.Inflate(8, 8);
                float hitDist = RayIntersectRectangle(origin, beamDir, bestDist, hitBox);
                if (hitDist >= 0f && hitDist < bestDist)
                {
                    bestDist = hitDist;
                    hitPlayer = true;
                }
            }

            beamLength = Math.Max(20f, bestDist);
            stoppedOnTarget = hitTile || hitPlayer;
        }

        private static float RayIntersectRectangle(Vector2 origin, Vector2 dir, float maxDist, Rectangle rect)
        {
            float tMin = 0f;
            float tMax = maxDist;

            if (MathF.Abs(dir.X) < 0.0001f)
            {
                if (origin.X < rect.Left || origin.X > rect.Right)
                {
                    return -1f;
                }
            }
            else
            {
                float invX = 1f / dir.X;
                float nearHit = (rect.Left - origin.X) * invX;
                float farHit = (rect.Right - origin.X) * invX;
                if (nearHit > farHit)
                {
                    (nearHit, farHit) = (farHit, nearHit);
                }

                tMin = Math.Max(tMin, nearHit);
                tMax = Math.Min(tMax, farHit);
                if (tMin > tMax)
                {
                    return -1f;
                }
            }

            if (MathF.Abs(dir.Y) < 0.0001f)
            {
                if (origin.Y < rect.Top || origin.Y > rect.Bottom)
                {
                    return -1f;
                }
            }
            else
            {
                float invY = 1f / dir.Y;
                float nearHit = (rect.Top - origin.Y) * invY;
                float farHit = (rect.Bottom - origin.Y) * invY;
                if (nearHit > farHit)
                {
                    (nearHit, farHit) = (farHit, nearHit);
                }

                tMin = Math.Max(tMin, nearHit);
                tMax = Math.Min(tMax, farHit);
                if (tMin > tMax)
                {
                    return -1f;
                }
            }

            return tMin;
        }

        private void EmitShieldChargeDust(Vector2 shieldOrigin, float progress)
        {
            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(shieldOrigin, 0.95f * (0.4f + progress * 0.8f), 0.78f * (0.4f + progress * 0.8f), 0.28f);

            // Growing 60-tick golden dust spread out across 1x3 tiles (16px wide x 48px tall) right at the shield.
            int dustCount = 3 + (int)(progress * 9f);
            float scaleMin = MathHelper.Lerp(0.85f, 1.35f, progress);
            float scaleMax = MathHelper.Lerp(1.25f, 1.65f, progress);

            for (int i = 0; i < dustCount; i++)
            {
                Vector2 boxOffset = new Vector2(Main.rand.NextFloat(-8f, 8f), Main.rand.NextFloat(-24f, 24f));
                Vector2 inwardVel = -boxOffset * MathHelper.Lerp(0.03f, 0.09f, progress) + Main.rand.NextVector2Circular(0.8f, 0.8f);

                int dustType = DustID.GoldFlame;
                Color dustColor = new Color(255, 224, 90);
                if (progress > 0.55f && i % 4 == 0)
                {
                    dustType = DustID.WhiteTorch;
                    dustColor = Color.White;
                }
                else if (progress > 0.35f && i % 5 == 0)
                {
                    dustType = DustID.AncientLight;
                    dustColor = new Color(255, 245, 190);
                }

                Dust chargeDust = Dust.NewDustPerfect(
                    shieldOrigin + boxOffset,
                    dustType,
                    inwardVel,
                    (int)MathHelper.Lerp(35f, 0f, progress),
                    dustColor,
                    Main.rand.NextFloat(scaleMin, scaleMax));
                chargeDust.noGravity = true;
            }
        }

        private void EmitActiveBeamDust(Vector2 origin, Vector2 beamDir, float beamLength, bool hitSurface)
        {
            Vector2 perpDir = new Vector2(-beamDir.Y, beamDir.X);
            Vector2 impactPos = origin + beamDir * beamLength;

            DelegateMethods.v3_1 = new Vector3(1.0f, 0.86f, 0.36f);
            Utils.PlotTileLine(origin, impactPos, 24f, DelegateMethods.CastLight);

            // Heavy radiant origin dusts erupting from the shield point (1x3 tile spread).
            for (int i = 0; i < 7; i++)
            {
                int dustType = DustID.GoldFlame;
                Color tint = new Color(255, 225, 95);
                if (i == 0 || i == 3)
                {
                    dustType = DustID.WhiteTorch;
                    tint = Color.White;
                }
                else if (i == 6)
                {
                    dustType = DustID.AncientLight;
                    tint = new Color(255, 245, 195);
                }

                Vector2 spawnOffset = new Vector2(Main.rand.NextFloat(-8f, 8f), Main.rand.NextFloat(-22f, 22f));
                Vector2 originVel = beamDir * Main.rand.NextFloat(2.5f, 7.5f) + Main.rand.NextVector2Circular(2.4f, 2.4f);
                Dust originDust = Dust.NewDustPerfect(
                    origin + spawnOffset,
                    dustType,
                    originVel,
                    10,
                    tint,
                    Main.rand.NextFloat(1.05f, 1.75f));
                originDust.noGravity = true;
            }

            // Luminous dusts streaming along the full active shaft.
            int shaftDustCount = Math.Clamp((int)(beamLength / 52f), 4, 22);
            for (int i = 0; i < shaftDustCount; i++)
            {
                float distAlong = Main.rand.NextFloat(16f, Math.Max(20f, beamLength - 8f));
                float lateralOffset = Main.rand.NextFloat(-11f, 11f);
                Vector2 shaftPos = origin + beamDir * distAlong + perpDir * lateralOffset;
                Vector2 shaftVel = beamDir * Main.rand.NextFloat(1.8f, 4.6f) + perpDir * (lateralOffset * 0.12f);

                int dustType = DustID.GoldFlame;
                Color tint = new Color(255, 225, 95);
                if (i % 3 == 0)
                {
                    dustType = DustID.WhiteTorch;
                    tint = Color.White;
                }
                else if (i % 5 == 0)
                {
                    dustType = DustID.AncientLight;
                    tint = new Color(255, 248, 200);
                }

                Dust shaftDust = Dust.NewDustPerfect(
                    shaftPos,
                    dustType,
                    shaftVel,
                    15,
                    tint,
                    Main.rand.NextFloat(0.85f, 1.45f));
                shaftDust.noGravity = true;
            }

            // Constant heavy golden-white impact spray whenever the beam is searing a tile or player.
            if (hitSurface)
            {
                Lighting.AddLight(impactPos, 1.15f, 0.94f, 0.45f);

                for (int i = 0; i < 10; i++)
                {
                    int dustType = DustID.GoldFlame;
                    Color tint = new Color(255, 225, 95);
                    bool useGravity = i >= 8;

                    if (i < 3)
                    {
                        dustType = DustID.WhiteTorch;
                        tint = Color.White;
                    }
                    else if (i == 9)
                    {
                        dustType = DustID.AncientLight;
                        tint = Color.White;
                    }

                    Vector2 impactVel = -beamDir * Main.rand.NextFloat(1.5f, 4.5f)
                        + Main.rand.NextVector2Circular(6.5f, 6.5f);
                    if (useGravity)
                    {
                        impactVel.Y -= 2.2f;
                    }

                    Dust impactDust = Dust.NewDustPerfect(
                        impactPos + Main.rand.NextVector2Circular(10f, 10f),
                        dustType,
                        impactVel,
                        5,
                        tint,
                        Main.rand.NextFloat(1.1f, 1.6f));
                    impactDust.noGravity = !useGravity;
                }
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Projectile.type].Value;
            Vector2 beamDir = beamAngle.ToRotationVector2();
            // EnemyConsecratedLight.png points downward (+Y), so subtract Pi/2 to align with beamDir.
            float drawRotation = beamAngle - MathHelper.PiOver2;
            Vector2 originScreen = Projectile.Center - Main.screenPosition;

            // Charge telegraph: the beam sprite at 5% opacity along the aim line, 0.7x width. Fades in over the
            // first 10t so it does not pop.
            if (elapsedTicks < ChargeTicks)
            {
                float telegraphFadeIn = MathHelper.Clamp(elapsedTicks / 10f, 0f, 1f);
                DrawBeamPass(texture, originScreen, beamDir, drawRotation, 0.7f, Color.White * (TelegraphOpacity * telegraphFadeIn));
                return false;
            }

            int fireAge = elapsedTicks - ChargeTicks;
            float widthFactor = 1f;
            float alphaFactor = 1f;
            if (fireAge < 6)
            {
                widthFactor = MathHelper.Lerp(0.35f, 1.0f, fireAge / 6f);
            }
            else if (fireAge >= FiringTicks)
            {
                float fadeProgress = MathHelper.Clamp((fireAge - FiringTicks) / (float)FadeOutTicks, 0f, 1f);
                widthFactor = MathHelper.Lerp(1.0f, 0.1f, fadeProgress);
                alphaFactor = MathHelper.Lerp(1.0f, 0f, fadeProgress);
            }

            float pulse = 1.0f + 0.08f * MathF.Sin(Main.GlobalTimeWrappedHourly * 38f);
            float coreWidth = 1.08f * widthFactor * pulse;
            float glowWidth = 1.52f * widthFactor * pulse;

            DrawBeamPass(texture, originScreen, beamDir, drawRotation, glowWidth, new Color(255, 215, 90, 0) * (0.58f * alphaFactor));
            DrawBeamPass(texture, originScreen, beamDir, drawRotation, coreWidth, Color.White * alphaFactor);
            return false;
        }

        private void DrawBeamPass(
            Texture2D texture,
            Vector2 originScreen,
            Vector2 beamDir,
            float drawRotation,
            float widthScale,
            Color tint)
        {
            Vector2 headOrigin = new Vector2(HeadRect.Width * 0.5f, HeadRect.Height * 0.5f);
            Main.EntitySpriteDraw(
                texture,
                originScreen,
                HeadRect,
                tint,
                drawRotation,
                headOrigin,
                new Vector2(widthScale, 1.0f),
                SpriteEffects.None,
                0);

            float bodyStart = 12f;
            float bodyEnd = Math.Max(bodyStart, currentLength - 12f);
            float segmentStep = BodyRect.Height;
            Vector2 bodyOrigin = new Vector2(BodyRect.Width * 0.5f, 0f);

            for (float dist = bodyStart; dist < bodyEnd; dist += segmentStep)
            {
                float remaining = bodyEnd - dist;
                int sliceHeight = remaining < segmentStep ? Math.Max(1, (int)MathF.Ceiling(remaining)) : BodyRect.Height;
                Rectangle sliceRect = new Rectangle(BodyRect.X, BodyRect.Y, BodyRect.Width, sliceHeight);

                Main.EntitySpriteDraw(
                    texture,
                    originScreen + beamDir * dist,
                    sliceRect,
                    tint,
                    drawRotation,
                    bodyOrigin,
                    new Vector2(widthScale, 1.0f),
                    SpriteEffects.None,
                    0);
            }

            Vector2 tailOrigin = new Vector2(TailRect.Width * 0.5f, TailRect.Height * 0.75f);
            Main.EntitySpriteDraw(
                texture,
                originScreen + beamDir * currentLength,
                TailRect,
                tint,
                drawRotation,
                tailOrigin,
                new Vector2(widthScale, 1.0f),
                SpriteEffects.None,
                0);
        }
    }

    /// <summary>
    /// Storm Lattice controller (Spirit of Khaios, phase 2). Invisible and server-driven: on its first tick it scatters
    /// 20 KhaiosStormOrb over a 210x60-tile (3360x960px) field centred on the target, then every 90t fires one
    /// KhaiosStormArc between the orb pair whose straight line passes closest to the target (three at once while the
    /// Spirit is under 50% life).
    /// ai[0] = owner SpiritOfKhaios whoAmI, ai[1] = orb contact damage. Orb positions live only on the server
    /// (clients never pick arcs; the arcs and orbs sync themselves).
    ///
    /// Spec: orbs form after a 0-30t stagger, 40t converging-dust telegraph, 10t grow; live 600t (10s); fade 20t.
    /// Arcs: 30t telegraph on the locked lane, 14t live (under the 22t roll), 12t fade; the lane locks when the
    /// telegraph starts, so stepping ~30px off it inside 30t dodges. Six arcs per lattice (ticks 90..540).
    /// </summary>
    public class KhaiosStormLattice : ModProjectile
    {
        public const int OrbCount = 20;
        private const float FieldWidthPixels = 210f * 16f;
        private const float FieldHeightPixels = 60f * 16f;
        private const int GridColumns = 5;
        private const int GridRows = 4;
        // Jitter inside each grid cell as a fraction of the cell, so the scatter reads organic but never clumps.
        private const float CellJitterFraction = 0.38f;
        // No orb forms on top of the player: anything closer is pushed out to this radius.
        private const float PlayerClearRadius = 140f;
        public const int MaxFormDelayTicks = 30;
        private const int FirstArcTick = MaxFormDelayTicks + KhaiosStormOrb.TelegraphTicks + KhaiosStormOrb.GrowTicks + 10;
        private const int ArcIntervalTicks = 90;
        private const float MinArcLength = 180f;
        private const float MaxArcLength = 1120f;
        // Under 50% Spirit life each arc tick fires this many lanes: the one nearest the player plus extras that share
        // no orb with it and pass at least 60px from the player, so there is always a way out between them.
        private const int EnragedLaneCount = 3;
        private const float ExtraLaneMinPlayerDistance = 60f;
        // The earliest-forming orb's live window ends here; an arc must finish striking before it.
        private const int EarliestOrbAliveEnd = KhaiosStormOrb.TelegraphTicks + KhaiosStormOrb.GrowTicks + KhaiosStormOrb.AliveTicks;
        public const int LifetimeTicks = MaxFormDelayTicks + EarliestOrbAliveEnd;

        private readonly List<Vector2> orbPositions = new List<Vector2>();
        private int ageTicks;

        // Never drawn (PreDraw returns false); MagicPixel only satisfies autoload.
        public override string Texture => "Terraria/Images/MagicPixel";

        public override void SetDefaults()
        {
            Projectile.width = 2;
            Projectile.height = 2;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = LifetimeTicks + 5;
        }

        public override bool? CanDamage()
        {
            return false;
        }

        public override bool ShouldUpdatePosition()
        {
            return false;
        }

        public override void AI()
        {
            ageTicks++;

            int ownerIndex = (int)Projectile.ai[0];
            bool ownerAlive = ownerIndex >= 0
                && ownerIndex < Main.maxNPCs
                && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].type == ModContent.NPCType<SpiritOfKhaios>()
                && !SpiritOfKhaios.IsDying(Main.npc[ownerIndex]);
            if (!ownerAlive)
            {
                Projectile.Kill();
                return;
            }

            if (ageTicks >= LifetimeTicks)
            {
                Projectile.Kill();
                return;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            NPC owner = Main.npc[ownerIndex];
            Player target = null;
            if (owner.target >= 0 && owner.target < Main.maxPlayers && Main.player[owner.target].active && !Main.player[owner.target].dead)
            {
                target = Main.player[owner.target];
            }

            if (ageTicks == 1)
            {
                ScatterOrbs(target);
            }

            bool arcTick = ageTicks >= FirstArcTick && (ageTicks - FirstArcTick) % ArcIntervalTicks == 0;
            bool arcFinishesInTime = ageTicks + KhaiosStormArc.TelegraphTicks + KhaiosStormArc.ActiveTicks <= EarliestOrbAliveEnd;
            if (arcTick && arcFinishesInTime && target != null)
            {
                int laneCount = 1;
                if (owner.life < owner.lifeMax / 2)
                {
                    laneCount = EnragedLaneCount;
                }

                FireArc(target, laneCount);
            }
        }

        // Jittered 5x4 grid over the 1760x960 field, one orb per cell, each with its own 0-30t form delay.
        private void ScatterOrbs(Player target)
        {
            Vector2 fieldTopLeft = Projectile.Center - new Vector2(FieldWidthPixels, FieldHeightPixels) * 0.5f;
            float cellWidth = FieldWidthPixels / GridColumns;
            float cellHeight = FieldHeightPixels / GridRows;
            int orbDamage = (int)Projectile.ai[1];

            for (int row = 0; row < GridRows; row++)
            {
                for (int column = 0; column < GridColumns; column++)
                {
                    Vector2 cellCenter = fieldTopLeft + new Vector2((column + 0.5f) * cellWidth, (row + 0.5f) * cellHeight);
                    Vector2 jitter = new Vector2(
                        Main.rand.NextFloat(-CellJitterFraction, CellJitterFraction) * cellWidth,
                        Main.rand.NextFloat(-CellJitterFraction, CellJitterFraction) * cellHeight);
                    Vector2 orbPosition = cellCenter + jitter;

                    if (target != null)
                    {
                        Vector2 fromPlayer = orbPosition - target.Center;
                        if (fromPlayer.Length() < PlayerClearRadius)
                        {
                            orbPosition = target.Center + fromPlayer.SafeNormalize(Vector2.UnitY) * PlayerClearRadius;
                        }
                    }

                    orbPositions.Add(orbPosition);
                    int formDelay = Main.rand.Next(0, MaxFormDelayTicks + 1);
                    Projectile.NewProjectile(
                        Projectile.GetSource_FromThis(),
                        orbPosition,
                        Vector2.Zero,
                        ModContent.ProjectileType<KhaiosStormOrb>(),
                        orbDamage,
                        2f,
                        Main.myPlayer,
                        Projectile.ai[0],
                        formDelay);
                }
            }
        }

        // Lock laneCount lanes. Every orb pair 180-880px apart is scored by how close its segment passes to the target;
        // the closest is always taken, then the next closest that share no orb with a taken lane and stay 60px+ off
        // the player. Fewer lanes fire if not enough pairs qualify.
        private void FireArc(Player target, int laneCount)
        {
            List<(int First, int Second, float DistanceSq)> candidates = new List<(int First, int Second, float DistanceSq)>();

            for (int first = 0; first < orbPositions.Count; first++)
            {
                for (int second = first + 1; second < orbPositions.Count; second++)
                {
                    Vector2 start = orbPositions[first];
                    Vector2 end = orbPositions[second];
                    Vector2 segment = end - start;
                    float segmentLength = segment.Length();
                    if (segmentLength < MinArcLength || segmentLength > MaxArcLength)
                    {
                        continue;
                    }

                    float along = MathHelper.Clamp(Vector2.Dot(target.Center - start, segment) / (segmentLength * segmentLength), 0f, 1f);
                    Vector2 closest = start + segment * along;
                    float distanceSq = Vector2.DistanceSquared(target.Center, closest);
                    candidates.Add((first, second, distanceSq));
                }
            }

            candidates.Sort((left, right) => left.DistanceSq.CompareTo(right.DistanceSq));

            List<int> usedOrbs = new List<int>();
            int lanesFired = 0;
            float extraMinDistanceSq = ExtraLaneMinPlayerDistance * ExtraLaneMinPlayerDistance;

            for (int i = 0; i < candidates.Count && lanesFired < laneCount; i++)
            {
                (int First, int Second, float DistanceSq) candidate = candidates[i];
                bool sharesOrb = usedOrbs.Contains(candidate.First) || usedOrbs.Contains(candidate.Second);
                bool tooCloseForExtra = lanesFired > 0 && candidate.DistanceSq < extraMinDistanceSq;
                if (sharesOrb || tooCloseForExtra)
                {
                    continue;
                }

                usedOrbs.Add(candidate.First);
                usedOrbs.Add(candidate.Second);
                lanesFired++;

                Vector2 laneStart = orbPositions[candidate.First];
                Vector2 laneVector = orbPositions[candidate.Second] - laneStart;
                Projectile.NewProjectile(
                    Projectile.GetSource_FromThis(),
                    laneStart,
                    laneVector.SafeNormalize(Vector2.UnitX),
                    ModContent.ProjectileType<KhaiosStormArc>(),
                    Projectile.damage,
                    1f,
                    Main.myPlayer,
                    laneVector.Length());
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }

    /// <summary>
    /// One Storm Lattice orb (EnemyPlasmaOrb sheet, 4 frames of 30x30). Stationary, ShouldUpdatePosition false.
    /// ai[0] = owner SpiritOfKhaios whoAmI, ai[1] = form delay ticks. Lifecycle off its own local age (identical on
    /// every machine): delay -> 40t telegraph (electric dust gathering, no sprite) -> 10t grow -> 600t pulsing and
    /// harmful (14px contact) -> 20t shrink/fade -> dissolve burst. Fades early if the Spirit dies.
    /// </summary>
    public class KhaiosStormOrb : ModProjectile
    {
        public const int TelegraphTicks = 40;
        public const int GrowTicks = 10;
        public const int AliveTicks = 600;
        private const int FadeTicks = 20;
        private const int FrameCount = 4;
        private const int FrameTicks = 5;
        private const float ContactRadius = 14f;
        private const float DrawScale = 1.3f;

        private int ageTicks;
        private int ownerLostAtTick = -1;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EnemyPlasmaOrb));

        private int FormDelay => (int)Projectile.ai[1];

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = FrameCount;
        }

        public override void SetDefaults()
        {
            Projectile.width = 28;
            Projectile.height = 28;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = KhaiosStormLattice.MaxFormDelayTicks + TelegraphTicks + GrowTicks + AliveTicks + FadeTicks + 10;
        }

        public override bool ShouldUpdatePosition()
        {
            return false;
        }

        // Local age since this orb's form delay ended. Negative = still waiting.
        private int LocalAge => ageTicks - FormDelay;

        private int FadeStartAge
        {
            get
            {
                int naturalFadeStart = TelegraphTicks + GrowTicks + AliveTicks;
                if (ownerLostAtTick >= 0)
                {
                    return Math.Min(naturalFadeStart, ownerLostAtTick - FormDelay);
                }

                return naturalFadeStart;
            }
        }

        public override bool? CanDamage()
        {
            bool grown = LocalAge >= TelegraphTicks + GrowTicks;
            bool notFading = LocalAge < FadeStartAge;
            return grown && notFading;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 closest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
            return Vector2.DistanceSquared(Projectile.Center, closest) <= ContactRadius * ContactRadius;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Electrified, 90);
        }

        public override void AI()
        {
            ageTicks++;

            int ownerIndex = (int)Projectile.ai[0];
            bool ownerAlive = ownerIndex >= 0
                && ownerIndex < Main.maxNPCs
                && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].type == ModContent.NPCType<SpiritOfKhaios>()
                && !SpiritOfKhaios.IsDying(Main.npc[ownerIndex]);
            if (!ownerAlive && ownerLostAtTick < 0)
            {
                ownerLostAtTick = Math.Max(ageTicks, FormDelay + TelegraphTicks);
            }

            int localAge = LocalAge;
            if (localAge >= FadeStartAge + FadeTicks)
            {
                Projectile.Kill();
                return;
            }

            Projectile.frameCounter++;
            if (Projectile.frameCounter >= FrameTicks)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % FrameCount;
            }

            if (Main.dedServ || localAge < 0)
            {
                return;
            }

            if (localAge < TelegraphTicks)
            {
                // Telegraph: electric motes pulled into the spawn point from a 34px ring, ramping 1 -> 3 per tick,
                // plus a white spark every 2nd tick. No sprite yet, so this is the whole warning.
                float telegraphProgress = localAge / (float)TelegraphTicks;
                int moteCount = 1 + (int)(telegraphProgress * 2.99f);
                for (int i = 0; i < moteCount; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(34f, 34f);
                    int dustType = i % 2 == 0 ? DustID.Electric : DustID.IceTorch;
                    Dust gather = Dust.NewDustPerfect(Projectile.Center + offset, dustType, -offset * 0.1f, 30, Color.LightSkyBlue, Main.rand.NextFloat(0.95f, 1.3f));
                    gather.noGravity = true;
                }

                if (localAge % 2 == 0)
                {
                    KhaiosDust.SpawnWhiteSparks(Projectile.Center, 1, 6f, 1.5f);
                }

                return;
            }

            if (localAge == TelegraphTicks)
            {
                // Form flash as the sprite starts growing: 12 body motes, 8 sparks, a soft zap.
                for (int i = 0; i < 12; i++)
                {
                    int dustType = i % 2 == 0 ? DustID.Electric : DustID.IceTorch;
                    Dust flash = Dust.NewDustPerfect(Projectile.Center, dustType, Main.rand.NextVector2Circular(4f, 4f), 25, Color.LightSkyBlue, Main.rand.NextFloat(1.0f, 1.4f));
                    flash.noGravity = true;
                }

                KhaiosDust.SpawnWhiteSparks(Projectile.Center, 8, 4f, 5f);
                SoundEngine.PlaySound(SoundID.Item93 with { Volume = 0.18f, Pitch = 0.4f, PitchVariance = 0.2f, MaxInstances = 4 }, Projectile.Center);
            }

            if (localAge < FadeStartAge)
            {
                Lighting.AddLight(Projectile.Center, 0.2f, 0.45f, 0.9f);

                // Crackle: 2 electric motes per tick flicking off the rim, a white spark every 2nd tick and a slow
                // blue haze mote every 4th, so the field of orbs hums without burying the arcs.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 rimDirection = Main.rand.NextVector2Unit();
                    int dustType = i == 0 ? DustID.Electric : DustID.IceTorch;
                    Dust crackle = Dust.NewDustPerfect(Projectile.Center + rimDirection * Main.rand.NextFloat(10f, 16f), dustType,
                        rimDirection * Main.rand.NextFloat(0.6f, 1.8f), 35, Color.LightSkyBlue, Main.rand.NextFloat(0.85f, 1.2f));
                    crackle.noGravity = true;
                }

                if (localAge % 2 == 0)
                {
                    KhaiosDust.SpawnWhiteSparks(Projectile.Center, 1, 10f, 2.5f);
                }

                if (localAge % 4 == 0)
                {
                    // dust-lint: ok - background haze layer
                    Dust haze = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(10f, 10f), DustID.Smoke,
                        Main.rand.NextVector2Circular(0.5f, 0.5f), 150, new Color(70, 110, 200), Main.rand.NextFloat(0.55f, 0.8f));
                    haze.noGravity = true;
                    haze.noLight = true;
                    haze.fadeIn = Main.rand.NextFloat(1.3f, 1.55f);
                }
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ || LocalAge < TelegraphTicks)
            {
                return;
            }

            // Dissolve: 16 body motes, 8 sparks, 6 haze.
            for (int i = 0; i < 16; i++)
            {
                int dustType = i % 2 == 0 ? DustID.Electric : DustID.IceTorch;
                Dust burst = Dust.NewDustPerfect(Projectile.Center, dustType, Main.rand.NextVector2Circular(3.5f, 3.5f), 30, Color.LightSkyBlue, Main.rand.NextFloat(0.95f, 1.35f));
                burst.noGravity = true;
            }

            KhaiosDust.SpawnWhiteSparks(Projectile.Center, 8, 4f, 4.5f);

            for (int i = 0; i < 6; i++)
            {
                // dust-lint: ok - background haze layer
                Dust haze = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(8f, 8f), DustID.Smoke,
                    Main.rand.NextVector2Circular(0.8f, 0.8f), 150, new Color(70, 110, 200), Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int localAge = LocalAge;
            if (localAge < TelegraphTicks)
            {
                return false;
            }

            // Grow 0 -> 1 with an ease-out over 10t, pulse +-10% while alive, shrink and fade over the last 20t.
            float growProgress = MathHelper.Clamp((localAge - TelegraphTicks) / (float)GrowTicks, 0f, 1f);
            float growScale = 1f - (1f - growProgress) * (1f - growProgress);
            float pulse = 1f + 0.1f * MathF.Sin(localAge * 0.21f + Projectile.identity * 1.7f);
            float fadeProgress = MathHelper.Clamp((localAge - FadeStartAge) / (float)FadeTicks, 0f, 1f);
            float fadeScale = 1f - fadeProgress * 0.6f;
            float opacity = 1f - fadeProgress;
            float scale = DrawScale * growScale * pulse * fadeScale;

            Texture2D texture = TransparentTextureHandler.TransparentTextures[TransparentTextureHandler.TransparentTextureType.EnemyPlasmaOrb];
            int frameHeight = texture.Height / FrameCount;
            Rectangle sourceRect = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = sourceRect.Size() * 0.5f;
            Vector2 drawPos = Projectile.Center - Main.screenPosition;

            // Soft additive blue glow (A = 0 adds under the premultiplied batch), breathing with the pulse.
            Color glowColor = new Color(80, 170, 255, 0) * (0.55f * opacity * pulse);
            Main.EntitySpriteDraw(texture, drawPos, sourceRect, glowColor, 0f, origin, scale * 1.45f, SpriteEffects.None, 0);

            Main.EntitySpriteDraw(texture, drawPos, sourceRect, Color.White * opacity, 0f, origin, scale, SpriteEffects.None, 0);
            return false;
        }
    }

    /// <summary>
    /// Storm Lattice arc: a straight blue-white lightning lane between two orbs, drawn with the Red Knight lane
    /// technique (RedKnightVFX.DrawTintedLightningLane) so the telegraph and strike match that proven look.
    /// Center = start orb, velocity = unit direction (never moves), ai[0] = lane length.
    /// 30t telegraph -> 14t live (14px-wide line hit) -> 12t fade.
    /// </summary>
    public class KhaiosStormArc : ModProjectile
    {
        public const int TelegraphTicks = 30;
        public const int ActiveTicks = 14;
        private const int FadeTicks = 12;
        private const float HitWidthPixels = 14f;
        private const float LaneDrawWidth = 40f;

        private static readonly Color ArcDark = new Color(6, 18, 52);
        private static readonly Color ArcMid = new Color(70, 160, 255);
        private static readonly Color ArcCore = new Color(230, 246, 255);

        // Never drawn as a sprite (PreDraw returns false after the lane shader); MagicPixel only satisfies autoload.
        public override string Texture => "Terraria/Images/MagicPixel";

        private int Age => (int)Projectile.localAI[0];
        private float Length => Math.Max(64f, Projectile.ai[0]);

        // The 2px body sits at one end of a lane up to 1120px long; widen the off-screen cull so the far end still draws.
        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Projectile.type] = 1300;
        }

        public override void SetDefaults()
        {
            Projectile.width = 2;
            Projectile.height = 2;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.netImportant = true;
            Projectile.timeLeft = TelegraphTicks + ActiveTicks + FadeTicks + 5;
        }

        public override bool ShouldUpdatePosition()
        {
            return false;
        }

        public override bool? CanDamage()
        {
            return Age >= TelegraphTicks && Age < TelegraphTicks + ActiveTicks;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            float collisionPoint = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), Projectile.Center,
                Projectile.Center + direction * Length, HitWidthPixels, ref collisionPoint);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Electrified, 120);
        }

        public override void AI()
        {
            Projectile.localAI[0]++;
            int age = Age;

            if (age >= TelegraphTicks + ActiveTicks + FadeTicks)
            {
                Projectile.Kill();
                return;
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 laneEnd = Projectile.Center + direction * Length;

            if (age == 1)
            {
                SoundEngine.PlaySound(SoundID.Item93 with { Volume = 0.3f, Pitch = -0.2f, MaxInstances = 3 }, Projectile.Center);
            }

            if (age < TelegraphTicks)
            {
                // Telegraph dust along the locked lane: 1 -> 3 electric motes per tick at random points, plus a
                // spark leaping off each end orb every 3rd tick, so the path is readable even off the shader.
                float telegraphProgress = age / (float)TelegraphTicks;
                int moteCount = 1 + (int)(telegraphProgress * 2.99f);
                for (int i = 0; i < moteCount; i++)
                {
                    Vector2 lanePoint = Projectile.Center + direction * Main.rand.NextFloat(Length);
                    Dust laneMote = Dust.NewDustPerfect(lanePoint + Main.rand.NextVector2Circular(3f, 3f), DustID.Electric,
                        Main.rand.NextVector2Circular(0.6f, 0.6f), 40, Color.LightSkyBlue, Main.rand.NextFloat(0.6f, 0.95f));
                    laneMote.noGravity = true;
                }

                if (age % 3 == 0)
                {
                    KhaiosDust.SpawnWhiteSparks(Projectile.Center, 1, 4f, 3f);
                    KhaiosDust.SpawnWhiteSparks(laneEnd, 1, 4f, 3f);
                }

                return;
            }

            if (age == TelegraphTicks)
            {
                SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.55f, Pitch = 0.25f, MaxInstances = 3 }, Projectile.Center + direction * Length * 0.5f);

                // Strike burst along the whole lane, three layers: body (1 per 16px, 20-45), white sparks, blue haze.
                int bodyCount = Math.Clamp((int)(Length / 16f), 20, 45);
                Vector2 normal = new Vector2(-direction.Y, direction.X);
                for (int i = 0; i < bodyCount; i++)
                {
                    Vector2 lanePoint = Projectile.Center + direction * Main.rand.NextFloat(Length);
                    int dustType = i % 3 == 0 ? DustID.IceTorch : DustID.Electric;
                    Vector2 velocity = normal * Main.rand.NextFloat(-4f, 4f) + Main.rand.NextVector2Circular(1f, 1f);
                    Dust strike = Dust.NewDustPerfect(lanePoint, dustType, velocity, 25, Color.LightSkyBlue, Main.rand.NextFloat(1.0f, 1.45f));
                    strike.noGravity = true;
                }

                for (int i = 0; i < 18; i++)
                {
                    Vector2 lanePoint = Projectile.Center + direction * Main.rand.NextFloat(Length);
                    KhaiosDust.SpawnWhiteSparks(lanePoint, 1, 3f, 6f);
                }

                for (int i = 0; i < 10; i++)
                {
                    Vector2 lanePoint = Projectile.Center + direction * Main.rand.NextFloat(Length);
                    // dust-lint: ok - background haze layer
                    Dust haze = Dust.NewDustPerfect(lanePoint, DustID.Smoke, Main.rand.NextVector2Circular(0.8f, 0.8f), 150,
                        new Color(70, 110, 200), Main.rand.NextFloat(0.55f, 0.8f));
                    haze.noGravity = true;
                    haze.noLight = true;
                    haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                }
            }

            if (age < TelegraphTicks + ActiveTicks)
            {
                Lighting.AddLight(Projectile.Center + direction * Length * 0.5f, 0.3f, 0.6f, 1.1f);

                // Live crackle: 3 motes per tick flicking off the bolt while it can hurt.
                for (int i = 0; i < 3; i++)
                {
                    Vector2 lanePoint = Projectile.Center + direction * Main.rand.NextFloat(Length);
                    Dust crackle = Dust.NewDustPerfect(lanePoint, DustID.Electric, Main.rand.NextVector2Circular(2.5f, 2.5f), 20,
                        Color.White, Main.rand.NextFloat(0.8f, 1.2f));
                    crackle.noGravity = true;
                }
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int age = Age;
            float progress = MathHelper.Clamp(age / (float)TelegraphTicks, 0f, 1f);
            bool active = age >= TelegraphTicks && age < TelegraphTicks + ActiveTicks;
            float fade = 1f;
            if (age >= TelegraphTicks + ActiveTicks)
            {
                fade = 1f - (age - TelegraphTicks - ActiveTicks) / (float)FadeTicks;
            }

            RedKnightVFX.DrawTintedLightningLane(Projectile.Center, Projectile.velocity, Length, progress, active, fade,
                ArcDark, ArcMid, ArcCore, LaneDrawWidth, Projectile.identity * 0.37f);
            return false;
        }
    }
}
