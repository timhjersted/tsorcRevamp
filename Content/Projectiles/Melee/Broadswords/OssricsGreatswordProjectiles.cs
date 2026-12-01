using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;
using tsorcRevamp.Content.Projectiles.Enemy.GravelordNito;

namespace tsorcRevamp.Content.Projectiles.Melee.Broadswords
{
    /// <summary>
    /// Friendly counterpart to Barrowlord Ossric's NitoGraveSpike (+2 / +5 perk on Ossric's Greatsword).
    /// Telegraphs with rising grave-fire and a ground rift, then slides a crimson blade up out of the floor.
    /// ai[0] = telegraph duration in ticks, ai[1] = height scale (defaults to 1f).
    /// </summary>
    public class OssricsGroundSword : ModProjectile
    {
        public override string Texture => "tsorcRevamp/NPCs/Bosses/GravelordNito/GravelordNitoSwordDance";

        private const int RiseTicks = 7;
        private const int HoldTicks = 30;
        private const int SinkTicks = 24;
        private const float BaseHeight = 54f;

        private int TelegraphTicks => (int)Projectile.ai[0];
        private float HeightScale => Projectile.ai[1] > 0f ? Projectile.ai[1] : 1f;
        private int Timer => (int)Projectile.localAI[0];
        private bool Erupted => Timer > TelegraphTicks;
        private bool Sinking => Timer > TelegraphTicks + RiseTicks + HoldTicks;

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.hostile = false;
            Projectile.DamageType = DamageClass.Melee;
            // hide = true activates DrawBehind so the buried portion of the blade draws behind floor tiles.
            Projectile.hide = true;
            Projectile.width = 34;
            Projectile.height = (int)BaseHeight;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = 25;
            Projectile.timeLeft = 120;
            Projectile.aiStyle = 0;
        }

        public override void OnSpawn(IEntitySource source)
        {
            Vector2 floorAnchor = Projectile.Bottom;
            Projectile.height = (int)(BaseHeight * HeightScale);
            Projectile.Bottom = floorAnchor;
            Projectile.timeLeft = TelegraphTicks + RiseTicks + HoldTicks + SinkTicks;
        }

        public override bool? CanDamage()
        {
            return Erupted && !Sinking;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            Projectile.localAI[0]++;
            float bottomY = Projectile.position.Y + Projectile.height;

            if (!Erupted)
            {
                if (!Main.dedServ)
                {
                    float telegraphProgress = 1f;
                    if (TelegraphTicks > 0)
                    {
                        telegraphProgress = MathHelper.Clamp(Timer / (float)TelegraphTicks, 0f, 1f);
                    }

                    int tellCount = 2 + (int)(telegraphProgress * 2f);
                    for (int i = 0; i < tellCount; i++)
                    {
                        int dustType = DustID.BoneTorch;
                        if (i % 2 == 0)
                        {
                            dustType = DustID.RedTorch;
                        }

                        Vector2 dustPos = new Vector2(
                            Projectile.position.X + Main.rand.NextFloat(Projectile.width),
                            bottomY - Main.rand.NextFloat(2f, 12f));
                        Dust tell = Dust.NewDustPerfect(
                            dustPos,
                            dustType,
                            new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(-2.6f, -0.8f)),
                            Main.rand.Next(35, 60),
                            default,
                            Main.rand.NextFloat(0.85f, 1.25f));
                        tell.noGravity = true;
                    }
                }

                return;
            }

            if (Timer == TelegraphTicks + 1 && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item117 with { Volume = 0.5f, Pitch = -0.45f }, Projectile.Center);
                NitoVFX.PyreBurst(new Vector2(Projectile.Center.X, bottomY), 22, 4.2f, 1.15f, 20f, 8f);
            }

            if (Timer == TelegraphTicks + RiseTicks + HoldTicks + 1 && !Main.dedServ)
            {
                NitoVFX.PyreBurst(new Vector2(Projectile.Center.X, bottomY), 14, 3.0f, 0.95f, 18f, 8f);
            }

            if (!Sinking && !Main.dedServ)
            {
                int smolderType = DustID.BoneTorch;
                if (Main.rand.NextBool(3))
                {
                    smolderType = DustID.RedTorch;
                }

                Dust smolder = Dust.NewDustDirect(
                    Projectile.position,
                    Projectile.width,
                    Projectile.height,
                    smolderType,
                    0f,
                    Main.rand.NextFloat(-1.8f, -0.7f),
                    Main.rand.Next(45, 65),
                    default,
                    Main.rand.NextFloat(0.8f, 1.15f));
                smolder.noGravity = true;
            }
        }

        private float GetRiseProgress()
        {
            if (!Erupted)
            {
                return 0f;
            }

            if (Sinking)
            {
                return 1f - (Timer - TelegraphTicks - RiseTicks - HoldTicks) / (float)SinkTicks;
            }

            return MathHelper.Min(1f, (Timer - TelegraphTicks) / (float)RiseTicks);
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float progress = GetRiseProgress();
            float bottomY = Projectile.position.Y + Projectile.height + 2f;
            float telegraphProgress = 1f;
            if (TelegraphTicks > 0)
            {
                telegraphProgress = MathHelper.Clamp(Timer / (float)TelegraphTicks, 0f, 1f);
            }

            float fade = 1f;
            float riftOpacity = 0.82f;
            if (Sinking)
            {
                fade = MathHelper.Clamp(progress, 0f, 1f);
                riftOpacity = fade;
            }

            NitoVFX.DrawGroundRift(
                new Vector2(Projectile.Center.X, bottomY - 4f),
                new Vector2(96f * HeightScale, 44f),
                telegraphProgress,
                riftOpacity);

            if (progress <= 0f)
            {
                return false;
            }

            NitoVFX.DrawGraveEruption(
                Projectile.Center + new Vector2(0f, Projectile.height * 0.12f),
                new Vector2(74f * HeightScale, Projectile.height * 1.35f),
                progress,
                0.48f * fade);

            const float SizeScale = 1.85f;
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            float scale = Projectile.height / (float)texture.Height * SizeScale;
            float drawnHeight = texture.Height * scale;
            float emergeOffset = (1f - progress) * drawnHeight;
            Vector2 drawBottom = new Vector2(Projectile.Center.X, bottomY + emergeOffset) - Main.screenPosition;
            Vector2 drawOrigin = new Vector2(texture.Width * 0.5f, texture.Height);
            Main.EntitySpriteDraw(texture, drawBottom, null, Color.White * fade, 0f, drawOrigin, new Vector2(scale, scale), SpriteEffects.None, 0);
            return false;
        }
    }

    /// <summary>
    /// Right-click hold controller for Ossric's Greatsword (+6 perk).
    /// Raises the sword overhead for up to 4 seconds, summoning an aerial grave sword every 30 ticks (20 mana each).
    /// Releasing right-click (or reaching 4 seconds) slams the sword down and launches all summoned aerial swords.
    /// ai[0] = state (0 = holding overhead, 1 = slamming down), ai[1] = ticks in current state.
    /// </summary>
    public class OssricsSwordDanceController : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(OssricsGreatsword));

        private const int SlamDurationTicks = 18;
        private const int SlamImpactTick = 8;
        private const float OverheadAngle = -MathHelper.PiOver2;
        private const float SlamFinishAngle = 0.55f;

        private bool IsSlamming => Projectile.ai[0] >= 0.5f;
        private int StateTicks => (int)Projectile.ai[1];
        private int spawnedSwordCount;
        private bool launchedSwords;

        public override void SetDefaults()
        {
            Projectile.friendly = false;
            Projectile.hostile = false;
            Projectile.DamageType = DamageClass.Melee;
            Projectile.width = 24;
            Projectile.height = 24;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = OssricsGreatsword.AerialDanceMaxHoldTicks + SlamDurationTicks + 30;
            Projectile.aiStyle = 0;
        }

        public override bool? CanDamage()
        {
            return false;
        }

        public override void AI()
        {
            Player player = Main.player[Projectile.owner];
            if (!player.active || player.dead || player.HeldItem.type != ModContent.ItemType<OssricsGreatsword>())
            {
                if (Projectile.owner == Main.myPlayer)
                {
                    LaunchOwnedAerialSwords();
                }

                Projectile.Kill();
                return;
            }

            Projectile.Center = player.MountedCenter;
            player.heldProj = Projectile.whoAmI;
            player.itemTime = 2;
            player.itemAnimation = 2;
            Projectile.ai[1]++;

            if (!IsSlamming)
            {
                HandleHoldState(player);
            }
            else
            {
                HandleSlamState(player);
            }

            ApplyPlayerArmPose(player);
        }

        private void HandleHoldState(Player player)
        {
            if (Projectile.owner == Main.myPlayer)
            {
                if (Main.MouseWorld.X != player.Center.X)
                {
                    int desiredDirection = Math.Sign(Main.MouseWorld.X - player.Center.X);
                    if (desiredDirection != 0 && player.direction != desiredDirection)
                    {
                        player.ChangeDir(desiredDirection);
                    }
                }

                // Every 30 ticks while holding, spend 20 mana to summon an aerial grave sword.
                if (StateTicks > 0 && StateTicks % OssricsGreatsword.AerialDanceIntervalTicks == 0)
                {
                    if (player.CheckMana(OssricsGreatsword.AerialDanceManaPerSword, pay: true))
                    {
                        player.manaRegenDelay = (int)player.maxRegenDelay;
                        int slotIndex = spawnedSwordCount;
                        spawnedSwordCount++;

                        float haloLift = OssricsAerialSword.GetHaloLift(player);
                        Vector2 spawnOffset = OssricsAerialSword.GetHoverOffset(slotIndex, player.direction, haloLift);
                        Projectile.NewProjectile(
                            Projectile.GetSource_FromThis(),
                            player.Center + spawnOffset,
                            Vector2.Zero,
                            ModContent.ProjectileType<OssricsAerialSword>(),
                            Projectile.damage,
                            Projectile.knockBack,
                            player.whoAmI,
                            Projectile.identity,
                            slotIndex,
                            0f);

                        SoundEngine.PlaySound(SoundID.Item60 with { Volume = 0.55f, Pitch = -0.1f + slotIndex * 0.05f }, player.Center + spawnOffset);
                    }
                }

                bool stillHolding = Main.mouseRight && !player.CCed;
                bool reachedMaxHold = StateTicks >= OssricsGreatsword.AerialDanceMaxHoldTicks;
                if (!stillHolding || reachedMaxHold)
                {
                    Projectile.ai[0] = 1f;
                    Projectile.ai[1] = 0f;
                    Projectile.netUpdate = true;
                }
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(player.MountedCenter + new Vector2(0f, -52f), 0.45f, 0.14f, 0.16f);

                if (Main.rand.NextBool(3))
                {
                    int dustType = DustID.BoneTorch;
                    if (Main.rand.NextBool())
                    {
                        dustType = DustID.RedTorch;
                    }

                    Vector2 bladePos = player.MountedCenter + new Vector2(Main.rand.NextFloat(-10f, 10f), -Main.rand.NextFloat(26f, 78f));
                    Dust mote = Dust.NewDustPerfect(
                        bladePos,
                        dustType,
                        new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), Main.rand.NextFloat(-2.2f, -0.8f)),
                        40,
                        default,
                        Main.rand.NextFloat(0.9f, 1.3f));
                    mote.noGravity = true;
                }
            }
        }

        private void HandleSlamState(Player player)
        {
            if (StateTicks == SlamImpactTick)
            {
                if (Projectile.owner == Main.myPlayer && !launchedSwords)
                {
                    launchedSwords = true;
                    LaunchOwnedAerialSwords();
                }

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item70 with { Volume = 0.7f, Pitch = -0.35f }, player.Center);
                    Vector2 slamSpot = player.Bottom + new Vector2(player.direction * 46f, 0f);
                    NitoVFX.PyreBurst(slamSpot, 24, 5.2f, 1.25f, 24f, 10f);
                }
            }

            if (StateTicks >= SlamDurationTicks)
            {
                Projectile.Kill();
            }
        }

        private void LaunchOwnedAerialSwords()
        {
            int aerialType = ModContent.ProjectileType<OssricsAerialSword>();

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile candidate = Main.projectile[i];
                if (!candidate.active || candidate.owner != Projectile.owner || candidate.type != aerialType)
                {
                    continue;
                }

                if ((int)candidate.ai[0] != Projectile.identity)
                {
                    continue;
                }

                if (candidate.ai[2] < 0.5f)
                {
                    candidate.ai[2] = 1f;
                    candidate.netUpdate = true;
                }
            }
        }

        private float GetFacingBladeAngle()
        {
            if (!IsSlamming)
            {
                float wobble = (float)Math.Sin(StateTicks * 0.18f) * 0.04f;
                return OverheadAngle + wobble;
            }

            float slamProgress = MathHelper.Clamp(StateTicks / (float)SlamImpactTick, 0f, 1f);
            float eased = slamProgress * slamProgress * slamProgress;
            return MathHelper.Lerp(OverheadAngle, SlamFinishAngle, eased);
        }

        private void ApplyPlayerArmPose(Player player)
        {
            float facingAngle = GetFacingBladeAngle();
            float armRotation = player.direction * (facingAngle - MathHelper.PiOver2);
            player.SetCompositeArmFront(true, Player.CompositeArmStretchAmount.Full, armRotation);
            player.SetCompositeArmBack(true, Player.CompositeArmStretchAmount.ThreeQuarters, armRotation);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Player player = Main.player[Projectile.owner];
            Texture2D texture = TextureAssets.Item[ModContent.ItemType<OssricsGreatsword>()].Value;
            float facingAngle = GetFacingBladeAngle();

            float worldAngle = facingAngle;
            SpriteEffects effects = SpriteEffects.None;
            Vector2 grip = new Vector2(17f, 121f);
            Vector2 bladeTip = new Vector2(128f, 1f);

            if (player.direction < 0)
            {
                worldAngle = MathHelper.Pi - facingAngle;
                effects = SpriteEffects.FlipVertically;
                grip = new Vector2(grip.X, texture.Height - grip.Y);
                bladeTip = new Vector2(bladeTip.X, texture.Height - bladeTip.Y);
            }

            Vector2 bladeAxis = bladeTip - grip;
            float drawRotation = worldAngle - bladeAxis.ToRotation();
            Vector2 handOffset = worldAngle.ToRotationVector2() * 14f;
            Vector2 drawPos = player.MountedCenter + handOffset - Main.screenPosition;
            float drawScale = 0.65f * player.GetAdjustedItemScale(player.HeldItem);

            Main.EntitySpriteDraw(texture, drawPos, null, lightColor, drawRotation, grip, drawScale, effects, 0);
            return false;
        }
    }

    /// <summary>
    /// Friendly aerial grave sword summoned during Ossric's Greatsword +6 right-click hold.
    /// Uses Barrowlord Ossric's GravelordSpike sprite, NitoVFX.DrawRainPortal, and NitoVFX.DrawSoulTrail.
    /// ai[0] = controller Projectile.identity, ai[1] = hover slot index (0..7), ai[2] = state (0 = hovering, 1 = launched).
    /// </summary>
    public class OssricsAerialSword : ModProjectile
    {
        public override string Texture => "tsorcRevamp/NPCs/Bosses/GravelordNito/GravelordSpike";

        private const int PortalAppearTicks = 18;
        private const int PortalFadeTicks = 26;
        private const float PortalOpacity = 0.55f;
        private const float LaunchSpeed = 20f;
        private const float HomingRangePixels = 45f * 16f;
        private const float HomingTurnRate = 0.14f;

        // Halo height. The top blade's tip sits DefaultHaloTopAboveHead px above Player.Top at zero lift
        // (arc top 102 px above Center, Top is 21 px above Center, plus 28 px half blade).
        private const int MaxHaloClearanceTiles = 15;
        private const float CeilingScanHalfWidth = 24f;
        private const float DefaultHaloTopAboveHead = 109f;
        private const float MaxHaloLift = MaxHaloClearanceTiles * 16f - DefaultHaloTopAboveHead;
        private const float MinHaloLift = -48f;

        private bool IsLaunched => Projectile.ai[2] >= 0.5f;
        private int Timer => (int)Projectile.localAI[0];
        private int launchTick;
        private Vector2 portalCenter;
        private bool launchInitialized;

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.hostile = false;
            Projectile.DamageType = DamageClass.Melee;
            Projectile.width = 18;
            Projectile.height = 56;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 420;
            Projectile.aiStyle = 0;
        }

        public static Vector2 GetHoverOffset(int slotIndex, int playerDirection, float haloLift)
        {
            // Fan up to 8 swords in an overhead halo arc above the player, raised by haloLift pixels (GetHaloLift).
            int clampedSlot = Math.Clamp(slotIndex, 0, 7);
            float normalized = (clampedSlot - 3.5f) / 3.5f;
            float arcAngle = -MathHelper.PiOver2 + normalized * 1.15f;
            float radiusX = 76f + (clampedSlot % 2) * 14f;
            float radiusY = 66f + (clampedSlot % 2) * 10f;
            float offsetX = (float)Math.Cos(arcAngle) * radiusX * playerDirection;
            float offsetY = (float)Math.Sin(arcAngle) * radiusY - 26f - haloLift;
            return new Vector2(offsetX, offsetY);
        }

        public static float GetHaloLift(Player player)
        {
            // Raise the halo so its top blade tip sits up to MaxHaloClearanceTiles above the player's head, stopping under
            // the first solid tile found in a 3-tile-wide column above them. Low ceilings push it below the default height.
            float ceilingClearance = MaxHaloClearanceTiles * 16f;

            for (int row = 1; row <= MaxHaloClearanceTiles; row++)
            {
                Vector2 rowTopLeft = new Vector2(player.Center.X - CeilingScanHalfWidth, player.Top.Y - row * 16f);
                bool rowBlocked = Collision.SolidCollision(rowTopLeft, (int)(CeilingScanHalfWidth * 2f), 16);
                if (rowBlocked)
                {
                    ceilingClearance = (row - 1) * 16f;
                    break;
                }
            }

            float haloLift = ceilingClearance - DefaultHaloTopAboveHead;
            haloLift = MathHelper.Clamp(haloLift, MinHaloLift, MaxHaloLift);
            return haloLift;
        }

        public override bool? CanDamage()
        {
            return IsLaunched;
        }

        public override void AI()
        {
            Projectile.localAI[0]++;

            if (!IsLaunched)
            {
                HandleHoverState();
                return;
            }

            if (!launchInitialized)
            {
                launchInitialized = true;
                launchTick = Timer;
                portalCenter = Projectile.Center;
                Projectile.timeLeft = 140;
                InitializeLaunchVelocity();
            }

            HandleLaunchedFlight();
        }

        private void HandleHoverState()
        {
            Player player = Main.player[Projectile.owner];
            if (!player.active || player.dead)
            {
                Projectile.ai[2] = 1f;
                return;
            }

            // If the holding controller ended unexpectedly, auto-launch so no sword stays stranded.
            if (!HasActiveController())
            {
                Projectile.ai[2] = 1f;
                return;
            }

            float haloLift = GetHaloLift(player);
            Vector2 hoverTarget = player.Center + GetHoverOffset((int)Projectile.ai[1], player.direction, haloLift);
            float bobY = (float)Math.Sin(Timer * 0.14f + Projectile.ai[1] * 0.9f) * 4f;
            hoverTarget.Y += bobY;

            Projectile.Center = Vector2.Lerp(Projectile.Center, hoverTarget, 0.25f);
            Projectile.velocity = Vector2.Zero;
            portalCenter = Projectile.Center;

            NPC aimTarget = FindNearestTarget(Projectile.Center, HomingRangePixels);
            if (aimTarget != null)
            {
                Vector2 toTarget = (aimTarget.Center - Projectile.Center).SafeNormalize(Vector2.UnitY);
                Projectile.rotation = toTarget.ToRotation() + MathHelper.PiOver2;
            }
            else
            {
                Projectile.rotation = 0f;
            }

            Lighting.AddLight(Projectile.Center, 0.26f, 0.16f, 0.28f);
        }

        private bool HasActiveController()
        {
            int controllerType = ModContent.ProjectileType<OssricsSwordDanceController>();
            int controllerIdentity = (int)Projectile.ai[0];

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile candidate = Main.projectile[i];
                if (candidate.active && candidate.owner == Projectile.owner && candidate.type == controllerType && candidate.identity == controllerIdentity)
                {
                    return true;
                }
            }

            return false;
        }

        private void InitializeLaunchVelocity()
        {
            Vector2 launchDirection = Vector2.UnitY;
            NPC target = FindNearestTarget(Projectile.Center, HomingRangePixels);

            if (target != null)
            {
                launchDirection = (target.Center - Projectile.Center).SafeNormalize(Vector2.UnitY);
            }
            else if (Projectile.owner == Main.myPlayer)
            {
                launchDirection = (Main.MouseWorld - Projectile.Center).SafeNormalize(Vector2.UnitX * Main.player[Projectile.owner].direction);
            }

            Projectile.velocity = launchDirection * LaunchSpeed;
            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item60 with { Volume = 0.45f, Pitch = -0.15f }, Projectile.Center);
            }
        }

        private void HandleLaunchedFlight()
        {
            NPC target = FindNearestTarget(Projectile.Center, HomingRangePixels);
            if (target != null)
            {
                Vector2 desiredVelocity = (target.Center - Projectile.Center).SafeNormalize(Projectile.velocity.SafeNormalize(Vector2.UnitY)) * LaunchSpeed;
                Projectile.velocity = Vector2.Lerp(Projectile.velocity, desiredVelocity, HomingTurnRate);
                Projectile.velocity = Projectile.velocity.SafeNormalize(Vector2.UnitY) * LaunchSpeed;
            }

            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;
            Lighting.AddLight(Projectile.Center, 0.24f, 0.12f, 0.14f);

            if (!Main.dedServ)
            {
                const int TrailDustCount = 3;
                for (int i = 0; i < TrailDustCount; i++)
                {
                    float fraction = (i + Main.rand.NextFloat()) / TrailDustCount;
                    Vector2 trailPos = Projectile.Center - Projectile.velocity * fraction + Main.rand.NextVector2Circular(5f, 5f);
                    int dustType = DustID.BoneTorch;
                    if (i == 0)
                    {
                        dustType = DustID.RedTorch;
                    }

                    Dust trail = Dust.NewDustPerfect(
                        trailPos,
                        dustType,
                        Projectile.velocity * -0.1f + Main.rand.NextVector2Circular(0.45f, 0.45f),
                        Main.rand.Next(35, 60),
                        default,
                        Main.rand.NextFloat(0.85f, 1.3f));
                    trail.noGravity = true;
                }

                Dust glint = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(4f, 4f),
                    DustID.AncientLight,
                    Projectile.velocity * -0.15f,
                    Main.rand.Next(0, 26),
                    new Color(235, 210, 220),
                    Main.rand.NextFloat(0.5f, 0.85f));
                glint.noGravity = true;
            }
        }

        private static NPC FindNearestTarget(Vector2 origin, float maxDistance)
        {
            NPC bestTarget = null;
            float bestDistanceSq = maxDistance * maxDistance;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC candidate = Main.npc[i];
                if (!candidate.CanBeChasedBy())
                {
                    continue;
                }

                float distanceSq = Vector2.DistanceSquared(origin, candidate.Center);
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    bestTarget = candidate;
                }
            }

            return bestTarget;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (!IsLaunched)
            {
                float progress = MathHelper.Clamp(Timer / (float)PortalAppearTicks, 0f, 1f);
                NitoVFX.DrawRainPortal(Projectile.Center, new Vector2(102f, 48f), progress, PortalOpacity);
                return true;
            }

            int ticksSinceLaunch = Timer - launchTick;
            if (ticksSinceLaunch < PortalFadeTicks)
            {
                float fade = 1f - ticksSinceLaunch / (float)PortalFadeTicks;
                NitoVFX.DrawRainPortal(portalCenter, new Vector2(102f, 48f), 1f, PortalOpacity * fade);
            }

            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitY);
            NitoVFX.DrawSoulTrail(
                Projectile.Center - direction * 28f,
                direction.ToRotation(),
                new Vector2(92f, 26f),
                0.45f,
                0.55f,
                Projectile.identity * 0.437f);

            return true;
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.42f, Pitch = -0.3f }, Projectile.Center);

            // 3-layer crimson/bone/smoke shatter matching NitoCeilingSpike.
            for (int i = 0; i < 12; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                int dustType = DustID.BoneTorch;
                if (i % 3 == 0)
                {
                    dustType = DustID.RedTorch;
                }

                Dust body = Dust.NewDustPerfect(
                    Projectile.Center + direction * Main.rand.NextFloat(2f, 10f),
                    dustType,
                    direction * Main.rand.NextFloat(1.8f, 4.6f) + new Vector2(0f, -1.0f),
                    Main.rand.Next(35, 60),
                    default,
                    Main.rand.NextFloat(0.95f, 1.35f));
                body.noGravity = true;
            }

            for (int i = 0; i < 6; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                int sparkType = DustID.AncientLight;
                if (i % 2 == 0)
                {
                    sparkType = DustID.Torch;
                }

                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center,
                    sparkType,
                    direction * Main.rand.NextFloat(4.2f, 7.6f) + new Vector2(0f, -1.2f),
                    Main.rand.Next(0, 25),
                    default,
                    Main.rand.NextFloat(0.5f, 0.85f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                Dust smoke = Dust.NewDustPerfect(
                    Projectile.Center + direction * Main.rand.NextFloat(2f, 10f),
                    DustID.Smoke,
                    direction * Main.rand.NextFloat(0.6f, 1.8f) + new Vector2(0f, -0.8f),
                    155,
                    new Color(42, 36, 46),
                    Main.rand.NextFloat(0.55f, 0.78f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
            }
        }
    }
}
