using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using tsorcRevamp.Content.Items.Weapons.Ranged.Bows;
using tsorcRevamp.Content.Items.Weapons.Ranged.Bows.BowRework;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Projectiles.Ranged
{
    public class ArtemisBowHeld : ChargedBowHeld
    {
        private int ticksAtFullDraw;

        protected override bool HasFullDrawPerk => true;

        protected override bool HasQuickShot => true;

        protected override bool AllowFinishOverdrawInDebt => true;

        protected override void SetOwnerStats(Player owner, Item bow)
        {
            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(bow);
            StatModifier rangedDamage = owner.GetTotalDamage(DamageClass.Ranged);
            int bowDamage = (int)rangedDamage.ApplyTo(owner.arrowDamage.ApplyTo(effectiveBaseDamage));
            minDamage = bowDamage / 10;
            maxDamage = bowDamage;
            minVelocity = bow.shootSpeed / 10;
            maxVelocity = bow.shootSpeed;
            chargeRate = 1f / bow.useTime;
        }

        protected override void SetStats()
        {
            DrawOffsetX = -50;
            DrawOriginOffsetY = -35;
            Projectile.scale = 0.75f;
            Main.projFrames[Projectile.type] = 7;
        }

        protected override void SpecialBehavior()
        {
            if (fired || charge < 1f)
            {
                return;
            }

            ticksAtFullDraw++;
        }

        protected override void Shoot()
        {
            Player player = Main.player[Projectile.owner];
            if (player.whoAmI != Main.myPlayer)
            {
                return;
            }

            Vector2 arrowVelocity = GetChargedArrowVelocity();
            int damage = (int)LerpFloat(minDamage, maxDamage, charge);
            Projectile arrow = SpawnChargedArrow(player, ammoType, arrowVelocity, damage);

            if (arrow == null || !arrow.active || !WeaponReinforcement.Enabled || charge < 1f)
            {
                return;
            }

            byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(player.HeldItem);

            // +6 Perk: +1 extra arrow penetration on full-draw shots.
            if (displayedLevel >= ArtemisBow.PiercePerkLevel && arrow.penetrate > 0)
            {
                arrow.penetrate += ArtemisBow.BonusPierceAtPlus6;
            }

            // +4 Perk: releasing within the 0.35s sweetspot after full draw grants guaranteed crit + armor penetration.
            bool inSweetspot = displayedLevel >= ArtemisBow.SweetspotPerkLevel
                && ticksAtFullDraw <= ArtemisBow.SweetspotWindowTicks;

            if (inSweetspot)
            {
                ArtemisArrowGlobalProjectile arrowGlobal = arrow.GetGlobalProjectile<ArtemisArrowGlobalProjectile>();
                arrowGlobal.GuaranteedCrit = true;
                arrowGlobal.BonusArmorPenetration = ArtemisBow.SweetspotArmorPenetration;
                arrowGlobal.IsOverdrawn = true;
                arrow.netUpdate = true;

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item102 with { Volume = 0.55f, Pitch = 0.2f }, player.Center);
                    UsefulFunctions.ScreenShake(player.Center, 2.0f, 7, distanceFalloff: 480f);

                    for (int i = 0; i < 12; i++)
                    {
                        Vector2 ringVel = Vector2.UnitX.RotatedBy(MathHelper.TwoPi * i / 12f) * 3.2f;
                        Dust spark = Dust.NewDustPerfect(player.Center, DustID.GoldFlame, ringVel, 20, default, 1.3f);
                        spark.noGravity = true;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Grounded Dragonslayer Brace & Overdraw controller for Artemis Bow (+3 perk, Hold Right-Click).
    /// Plants the player's feet (+15 defense, knockback immunity, zero horizontal movement) while a bolt of light forms on
    /// the string; release looses an ArtemisRailBolt instead of the ammo arrow (the arrow is still consumed).
    /// ai[0] = ammo projectile type (unused since the rail bolt replaced the arrow).
    /// </summary>
    public class ArtemisBowBraceHeld : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(ArtemisBowHeld));

        private const int BraceBaseBonusHits = 2;

        // ArtemisBowHeld.png is 7 frames of 54 px. The rotation pivot sits 43 px down a frame (16 px tall projectile,
        // DrawOriginOffsetY -35, same as ArtemisBowHeld) and the string moves from 15 px to 1 px above the frame bottom.
        private const int BowFrameCount = 7;
        private const float BowFrameHeight = 54f;
        private const float BowPivotY = 43f;
        private const float BowScale = 0.75f;

        // The forming bolt reaches this far ahead of the nock (px).
        private const float NockedBoltLength = 46f;

        private float charge;
        private Vector2 aimVector = Vector2.UnitX;
        private bool playedReadyCue;
        private bool fired;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = BowFrameCount;
        }

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.friendly = true;
            Projectile.hostile = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 600;
            Projectile.scale = BowScale;
        }

        public override bool? CanDamage()
        {
            return false;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.WriteVector2(aimVector);
            writer.Write(charge);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            aimVector = reader.ReadVector2();
            charge = reader.ReadSingle();
        }

        public override void AI()
        {
            Player player = Main.player[Projectile.owner];
            if (!player.active || player.dead || player.HeldItem.type != ModContent.ItemType<ArtemisBow>() || player.mount.Active || player.CCed)
            {
                Projectile.Kill();
                return;
            }

            // Plant the player's feet and grant defensive bracing while holding the overdraw.
            player.GetModPlayer<ArtemisBowPlayer>().Bracing = true;
            player.velocity.X = 0f;
            player.heldProj = Projectile.whoAmI;
            player.itemTime = 2;
            player.itemAnimation = 2;

            if (Projectile.owner == Main.myPlayer)
            {
                Vector2 toMouse = Main.MouseWorld - player.MountedCenter;
                if (toMouse.LengthSquared() > 1f)
                {
                    aimVector = toMouse.SafeNormalize(Vector2.UnitX * player.direction);
                }

                int facing = 1;
                if (aimVector.X < 0f)
                {
                    facing = -1;
                }

                player.ChangeDir(facing);

                if (Main.mouseRight && !fired)
                {
                    Projectile.timeLeft = 2;
                    if (charge < 1f)
                    {
                        charge = MathHelper.Min(1f, charge + 1f / ArtemisBow.BraceChargeTicks);
                    }

                    Projectile.netUpdate = true;
                }
                else if (!fired)
                {
                    fired = true;
                    FireRailBolt(player);
                    Projectile.Kill();
                    return;
                }
            }

            // Same arm rig as ChargedBowHeld.UpdateAim: the back arm holds the bow along the aim, the front hand draws
            // the string back with charge, and the bow is placed so its string sits in that front hand.
            BowDrawAnimationPlayer.ApplyBowArmPose(
                player,
                aimVector,
                charge,
                false,
                0f,
                out _,
                out _,
                out Player.CompositeArmStretchAmount frontStretch,
                out float frontRotation);

            float stringPullback = GetStringPullback();
            Vector2 frontHandWorld = player.GetFrontHandPosition(frontStretch, frontRotation);
            Projectile.Center = frontHandWorld + aimVector * stringPullback;
            Projectile.rotation = aimVector.ToRotation() + MathHelper.PiOver2;
            Projectile.spriteDirection = player.direction;
            Projectile.frame = (int)((BowFrameCount - 1) * charge);

            Vector2 nock = Projectile.Center - aimVector * stringPullback;
            Vector2 boltMiddle = nock + aimVector * (NockedBoltLength * 0.5f);
            Lighting.AddLight(boltMiddle, 0.75f * charge, 0.6f * charge, 0.3f * charge);

            if (Main.dedServ)
            {
                return;
            }

            // Full-draw cue on every machine (charge is synced): chime plus a gold/silver ring at the bolt.
            if (charge >= 1f && !playedReadyCue)
            {
                playedReadyCue = true;
                SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.9f, Pitch = -0.15f }, player.Center);

                for (int i = 0; i < 20; i++)
                {
                    Vector2 ringDirection = Vector2.UnitX.RotatedBy(MathHelper.TwoPi * i / 20f);
                    int ringDust = DustID.GoldFlame;
                    if (i % 2 == 0)
                    {
                        ringDust = DustID.SilverFlame;
                    }

                    Dust flare = Dust.NewDustPerfect(boltMiddle, ringDust, ringDirection * 3.2f, 0, default, 1.3f);
                    flare.noGravity = true;
                }
            }

            // Suction: light motes converge onto the forming bolt, ramping 1 -> 3 per tick with charge.
            int suctionCount = 1 + (int)(charge * 2f);
            for (int i = 0; i < suctionCount; i++)
            {
                Vector2 target = nock + aimVector * Main.rand.NextFloat(0f, NockedBoltLength);
                Vector2 start = target + Main.rand.NextVector2Unit() * Main.rand.NextFloat(26f, 44f);
                int suctionDust = DustID.GoldFlame;
                if (Main.rand.NextBool())
                {
                    suctionDust = DustID.SilverFlame;
                }

                Dust mote = Dust.NewDustPerfect(start, suctionDust, (target - start) * 0.09f, 30, default, Main.rand.NextFloat(0.8f, 1.15f));
                mote.noGravity = true;
            }

            // Full draw: white glints crackle off the bolt every tick.
            if (charge >= 1f)
            {
                Vector2 sideways = new Vector2(-aimVector.Y, aimVector.X);
                Vector2 glintPos = nock + aimVector * Main.rand.NextFloat(0f, NockedBoltLength);
                Vector2 glintVelocity = sideways * Main.rand.NextFloat(-2.4f, 2.4f);
                Dust glint = Dust.NewDustPerfect(glintPos, DustID.AncientLight, glintVelocity, 0, default, Main.rand.NextFloat(0.55f, 0.85f));
                glint.noGravity = true;
            }

            if (Main.rand.NextBool(3))
            {
                Dust tension = Dust.NewDustPerfect(
                    player.Bottom + new Vector2(Main.rand.NextFloat(-16f, 16f), -4f),
                    DustID.GoldFlame,
                    new Vector2(0f, -1.6f),
                    40,
                    default,
                    Main.rand.NextFloat(0.85f, 1.2f));
                tension.noGravity = true;
            }
        }

        // Distance from the bow's rotation pivot back to the string, scaled (negative = string ahead of the pivot).
        // String y lerps from 15 px to 1 px above the frame bottom as charge goes 0 -> 1.
        private float GetStringPullback()
        {
            float stringY = MathHelper.Lerp(BowFrameHeight - 15f, BowFrameHeight - 1f, charge);
            float stringPullback = (stringY - BowPivotY) * BowScale;
            return stringPullback;
        }

        private void FireRailBolt(Player player)
        {
            Item bow = player.HeldItem;
            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(bow);
            StatModifier rangedDamage = player.GetTotalDamage(DamageClass.Ranged);
            int fullBaseDamage = (int)rangedDamage.ApplyTo(player.arrowDamage.ApplyTo(effectiveBaseDamage));

            float chargeMult = MathHelper.Lerp(0.45f, ArtemisBow.BraceDamageMult, charge);
            int finalDamage = (int)(fullBaseDamage * chargeMult);

            // Full draw pierces 2 extra enemies (+1 more from the +6 perk); a partial draw stops at the first.
            int hitsAllowed = 1;
            if (charge >= 1f)
            {
                hitsAllowed += BraceBaseBonusHits;

                byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(bow);
                if (displayedLevel >= ArtemisBow.PiercePerkLevel)
                {
                    hitsAllowed += ArtemisBow.BonusPierceAtPlus6;
                }
            }

            float speedPerUpdate = MathHelper.Lerp(ArtemisRailBolt.MinSpeedPerUpdate, ArtemisRailBolt.MaxSpeedPerUpdate, charge);
            Vector2 boltVelocity = aimVector.SafeNormalize(Vector2.UnitX * player.direction) * speedPerUpdate;
            Vector2 nock = Projectile.Center - aimVector * GetStringPullback();

            Projectile.NewProjectile(
                player.GetSource_ItemUse(bow),
                nock,
                boltVelocity,
                ModContent.ProjectileType<ArtemisRailBolt>(),
                finalDamage,
                Projectile.knockBack * 1.35f,
                player.whoAmI,
                charge,
                0f,
                hitsAllowed);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            int frameHeight = texture.Height / BowFrameCount;
            Rectangle sourceRect = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = new Vector2(texture.Width * 0.5f, BowPivotY);

            SpriteEffects effects = SpriteEffects.None;
            if (Projectile.spriteDirection < 0)
            {
                effects = SpriteEffects.FlipHorizontally;
            }

            Main.EntitySpriteDraw(
                texture,
                Projectile.Center + new Vector2(0f, Projectile.gfxOffY) - Main.screenPosition,
                sourceRect,
                Projectile.GetAlpha(lightColor),
                Projectile.rotation,
                origin,
                Projectile.scale,
                effects,
                0);

            return false;
        }

        public override void PostDraw(Color lightColor)
        {
            // The forming bolt of light on the string, brightening and thickening with charge; pulses once fully drawn.
            Texture2D glow = TextureAssets.Projectile[ModContent.ProjectileType<ArtemisRailBolt>()].Value;
            Vector2 nock = Projectile.Center - aimVector * GetStringPullback() + new Vector2(0f, Projectile.gfxOffY);
            Vector2 boltTip = nock + aimVector * NockedBoltLength;
            float pulse = 1f;
            if (charge >= 1f)
            {
                pulse = 0.85f + 0.15f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 14f);
            }

            float outerWidth = MathHelper.Lerp(4f, 14f, charge) * pulse;
            float coreWidth = MathHelper.Lerp(1.5f, 4.5f, charge);
            float opacity = MathHelper.Lerp(0.3f, 1f, charge);

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
            ArtemisRailBolt.DrawGlowLine(glow, nock, boltTip, outerWidth, ArtemisRailBolt.RailGold * (0.6f * opacity));
            ArtemisRailBolt.DrawGlowLine(glow, nock, boltTip, coreWidth, Color.White * opacity);
            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);

            if (Projectile.owner == Main.myPlayer)
            {
                ChargedBowHeld.DrawChargeCircle(charge);
            }
        }
    }

    /// <summary>
    /// Artemis Bow's braced overdraw shot: a hypersonic bolt of light with no gravity. 10 updates per tick at 11-19 px
    /// each (110-190 px/tick). It leaves a soft gold glow tube plus a gold core and silver/ice-blue dust helix, and once it
    /// strikes something it stays alive as a fading rail for SpentFadeTicks.
    /// ai[0] = charge (0..1), ai[1] = state (0 flying, 1 struck, 2 reached max range), ai[2] = enemies it may still hit.
    /// </summary>
    public class ArtemisRailBolt : ModProjectile
    {
        // Permanent texture share: the bolt is drawn entirely from this soft radial glow and dust.
        public override string Texture => "tsorcRevamp/Textures/Particles/circle_05_a";

        public const float MinSpeedPerUpdate = 11f;
        public const float MaxSpeedPerUpdate = 19f;
        public static readonly Color RailGold = new Color(255, 196, 84);
        private static readonly Color RailIce = new Color(140, 205, 255);

        private const int UpdatesPerTick = 10;
        private const float MaxRangePixels = 100f * 16f;
        private const int SpentFadeTicks = 26;

        // circle_05_a's alpha falls to half about 100 px from the centre of its 512 px texture, so 200 px of texture = visible width.
        private const float GlowVisibleDiameter = 200f;

        // Dust helix around the rail: radius and wavelength in px.
        private const float HelixRadius = 7f;
        private const float HelixWavelength = 52f;

        private bool IsSpent => Projectile.ai[1] >= 0.5f;
        private float Charge => Projectile.ai[0];

        private bool initialized;
        private bool appliedSpentState;
        private Vector2 railStart;
        private float distanceTravelled;

        public override void SetDefaults()
        {
            Projectile.width = 10;
            Projectile.height = 10;
            Projectile.friendly = true;
            Projectile.hostile = false;
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.penetrate = -1;
            Projectile.tileCollide = true;
            Projectile.ignoreWater = true;
            Projectile.extraUpdates = UpdatesPerTick - 1;
            Projectile.timeLeft = 60 * UpdatesPerTick;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
        }

        public override bool? CanDamage()
        {
            if (IsSpent)
            {
                return false;
            }

            return null;
        }

        public override void AI()
        {
            // railStart is read on every machine from the first update, which runs at the synced spawn position.
            if (!initialized)
            {
                initialized = true;
                railStart = Projectile.Center;

                if (!Main.dedServ)
                {
                    PlayLaunchEffects();
                }
            }

            if (IsSpent)
            {
                HandleSpentState();
                return;
            }

            float speed = Projectile.velocity.Length();
            distanceTravelled += speed;
            Projectile.rotation = Projectile.velocity.ToRotation();
            Lighting.AddLight(Projectile.Center, 0.95f, 0.8f, 0.4f);

            if (!Main.dedServ)
            {
                SpawnTrailDust(speed);
            }

            float distanceFromStart = Vector2.Distance(railStart, Projectile.Center);
            if (distanceFromStart >= MaxRangePixels)
            {
                BecomeSpent(2f);
            }
        }

        private void BecomeSpent(float spentState)
        {
            Projectile.ai[1] = spentState;
            Projectile.netUpdate = true;
        }

        // Runs on every machine the first update it sees the spent state (set locally or arriving by packet): stop,
        // stop colliding, drop to 1 update per tick, and fade for SpentFadeTicks (+UpdatesPerTick of slack, since the
        // rest of this tick's extra updates still count down timeLeft).
        private void HandleSpentState()
        {
            if (appliedSpentState)
            {
                return;
            }

            appliedSpentState = true;
            Vector2 travelDirection = (Projectile.Center - railStart).SafeNormalize(Vector2.UnitX);
            Projectile.velocity = Vector2.Zero;
            Projectile.tileCollide = false;
            Projectile.extraUpdates = 0;
            Projectile.timeLeft = SpentFadeTicks + UpdatesPerTick;

            if (Main.dedServ)
            {
                return;
            }

            if (Projectile.ai[1] < 1.5f)
            {
                PlayImpactEffects(travelDirection);
            }
            else
            {
                PlayFizzleEffects();
            }
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            BecomeSpent(1f);
            return false;
        }

        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            if (Charge >= 1f)
            {
                modifiers.ArmorPenetration += ArtemisBow.BraceArmorPenetration;
            }
        }

        // Hits resolve on the owner; the spent state then reaches other machines through netUpdate.
        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            Projectile.ai[2]--;
            if (Projectile.ai[2] <= 0f)
            {
                BecomeSpent(1f);
                return;
            }

            if (Main.dedServ)
            {
                return;
            }

            // Pierced through: a quick spark spray out the far side (owner's screen only, since only the owner sees the hit).
            Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            for (int i = 0; i < 10; i++)
            {
                Vector2 sprayVelocity = forward.RotatedByRandom(0.6f) * Main.rand.NextFloat(3f, 7.5f);
                int sprayDust = DustID.GoldFlame;
                if (i % 3 == 0)
                {
                    sprayDust = DustID.AncientLight;
                }

                Dust spray = Dust.NewDustPerfect(target.Center, sprayDust, sprayVelocity, 10, default, Main.rand.NextFloat(0.8f, 1.25f));
                spray.noGravity = true;
            }
        }

        // Per update (one 11-19 px step): 3 gold core motes interpolated along the step (gap 4-6 px), 1 mote on each of
        // two helix strands (silver + ice blue) 180 degrees apart, drifting outward so the spiral widens as it fades,
        // and a 1-in-3 white glint flicked sideways. Near-zero velocities make the motes hang in the air as the rail.
        private void SpawnTrailDust(float speed)
        {
            Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 sideways = new Vector2(-forward.Y, forward.X);
            float chargeScale = MathHelper.Lerp(0.7f, 1f, Charge);

            for (int i = 0; i < 3; i++)
            {
                float fraction = (i + Main.rand.NextFloat()) / 3f;
                Vector2 corePos = Projectile.Center - Projectile.velocity * fraction;
                Vector2 coreVelocity = forward * 0.3f + Main.rand.NextVector2Circular(0.15f, 0.15f);
                Dust core = Dust.NewDustPerfect(corePos, DustID.GoldFlame, coreVelocity, 20, default, Main.rand.NextFloat(1.0f, 1.3f) * chargeScale);
                core.noGravity = true;
            }

            float travelledAtMidStep = distanceTravelled - speed * 0.5f;
            for (int strand = 0; strand < 2; strand++)
            {
                float phase = travelledAtMidStep / HelixWavelength * MathHelper.TwoPi + strand * MathHelper.Pi;
                float swing = (float)Math.Sin(phase);
                Vector2 helixPos = Projectile.Center - Projectile.velocity * 0.5f + sideways * (swing * HelixRadius * chargeScale);
                Vector2 helixVelocity = sideways * (swing * 0.8f);

                int strandDust = DustID.SilverFlame;
                if (strand == 1)
                {
                    strandDust = DustID.IceTorch;
                }

                Dust helix = Dust.NewDustPerfect(helixPos, strandDust, helixVelocity, 25, default, Main.rand.NextFloat(0.9f, 1.15f) * chargeScale);
                helix.noGravity = true;
            }

            if (Main.rand.NextBool(3))
            {
                Vector2 glintVelocity = sideways * Main.rand.NextFloat(-4f, 4f) + forward * Main.rand.NextFloat(0.5f, 2f);
                Dust glint = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, glintVelocity, 0, default, Main.rand.NextFloat(0.5f, 0.85f));
                glint.noGravity = true;
            }
        }

        // Muzzle: crack of sound, a sonic-boom ring flattened across the aim (body), a fast forward spark cone (glint),
        // and slow tinted smoke pushed backward (atmosphere).
        private void PlayLaunchEffects()
        {
            Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 sideways = new Vector2(-forward.Y, forward.X);
            Vector2 muzzle = Projectile.Center;
            bool fullDraw = Charge >= 1f;

            SoundEngine.PlaySound(SoundID.Item5 with { Volume = 0.9f, Pitch = -0.35f }, muzzle);
            SoundEngine.PlaySound(SoundID.Item72 with { Volume = 0.85f, Pitch = -0.2f }, muzzle);
            if (fullDraw)
            {
                SoundEngine.PlaySound(SoundID.Item102 with { Volume = 0.7f, Pitch = -0.25f }, muzzle);
                UsefulFunctions.ScreenShake(muzzle, 4.0f, 10, distanceFalloff: 640f);
            }

            int ringCount = 14;
            if (fullDraw)
            {
                ringCount = 24;
            }

            for (int i = 0; i < ringCount; i++)
            {
                float angle = MathHelper.TwoPi * i / ringCount;
                float alongAim = (float)Math.Cos(angle);
                float acrossAim = (float)Math.Sin(angle);
                Vector2 ringOffset = forward * (alongAim * 4f) + sideways * (acrossAim * 14f);
                Vector2 ringVelocity = forward * (alongAim * 1.2f + 1.5f) + sideways * (acrossAim * 4.5f);
                int ringDust = DustID.GoldFlame;
                if (i % 2 == 0)
                {
                    ringDust = DustID.SilverFlame;
                }

                Dust ring = Dust.NewDustPerfect(muzzle + forward * 10f + ringOffset, ringDust, ringVelocity, 15, default, Main.rand.NextFloat(1.0f, 1.35f));
                ring.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 coneVelocity = forward.RotatedByRandom(0.22f) * Main.rand.NextFloat(6f, 11f);
                Dust cone = Dust.NewDustPerfect(muzzle, DustID.AncientLight, coneVelocity, 0, default, Main.rand.NextFloat(0.6f, 0.9f));
                cone.noGravity = true;
            }

            for (int i = 0; i < 6; i++)
            {
                Vector2 smokeVelocity = -forward.RotatedByRandom(0.7f) * Main.rand.NextFloat(0.5f, 1.6f);
                Dust smoke = Dust.NewDustPerfect(muzzle, DustID.Smoke, smokeVelocity, 150, new Color(96, 84, 62), Main.rand.NextFloat(0.6f, 0.8f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.55f);
            }
        }

        // Impact: radial gold/silver body, white sparks kicked back toward the shooter, an ice-blue ring, and tinted smoke.
        private void PlayImpactEffects(Vector2 travelDirection)
        {
            Vector2 impact = Projectile.Center;
            SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.45f, Pitch = 0.45f }, impact);

            for (int i = 0; i < 26; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                int bodyDust = DustID.GoldFlame;
                if (i % 3 == 0)
                {
                    bodyDust = DustID.SilverFlame;
                }

                Dust body = Dust.NewDustPerfect(impact + direction * Main.rand.NextFloat(2f, 8f), bodyDust, direction * Main.rand.NextFloat(1.6f, 5.5f), 35, default, Main.rand.NextFloat(0.95f, 1.45f));
                body.noGravity = true;
            }

            for (int i = 0; i < 14; i++)
            {
                Vector2 sparkVelocity = (-travelDirection).RotatedByRandom(0.9f) * Main.rand.NextFloat(5f, 9.5f);
                Dust spark = Dust.NewDustPerfect(impact, DustID.AncientLight, sparkVelocity, 0, default, Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 ringVelocity = Vector2.UnitX.RotatedBy(MathHelper.TwoPi * i / 12f + 0.13f) * 3.6f;
                Dust ring = Dust.NewDustPerfect(impact, DustID.IceTorch, ringVelocity, 20, default, 1.2f);
                ring.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 smokeVelocity = Main.rand.NextVector2Circular(1.6f, 1.6f);
                Dust smoke = Dust.NewDustPerfect(impact, DustID.Smoke, smokeVelocity, 150, new Color(96, 84, 62), Main.rand.NextFloat(0.55f, 0.8f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
            }
        }

        // Max range with nothing hit: the head dissolves into a small silver/gold puff instead of vanishing.
        private void PlayFizzleEffects()
        {
            for (int i = 0; i < 12; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                int fizzleDust = DustID.SilverFlame;
                if (i % 2 == 0)
                {
                    fizzleDust = DustID.GoldFlame;
                }

                Dust fizzle = Dust.NewDustPerfect(Projectile.Center, fizzleDust, direction * Main.rand.NextFloat(0.8f, 2.6f), 30, default, Main.rand.NextFloat(0.8f, 1.15f));
                fizzle.noGravity = true;
            }
        }

        // Soft glow tube from start to end in one draw. A 1 px column through circle_05_a's centre is its radial falloff,
        // so stretching that column along the line gives soft sides with no seams; half-strength round caps soften the ends.
        // width = visible (half-alpha) width in px. Caller must have an additive sprite batch open.
        public static void DrawGlowLine(Texture2D glow, Vector2 start, Vector2 end, float width, Color color)
        {
            Vector2 span = end - start;
            float length = span.Length();
            if (length < 1f)
            {
                return;
            }

            Rectangle centreColumn = new Rectangle(glow.Width / 2, 0, 1, glow.Height);
            Vector2 columnOrigin = new Vector2(0f, glow.Height * 0.5f);
            Vector2 tubeScale = new Vector2(length, width / GlowVisibleDiameter);
            Main.EntitySpriteDraw(glow, start - Main.screenPosition, centreColumn, color, span.ToRotation(), columnOrigin, tubeScale, SpriteEffects.None, 0);

            Vector2 capOrigin = glow.Size() * 0.5f;
            float capScale = width / GlowVisibleDiameter;
            Main.EntitySpriteDraw(glow, start - Main.screenPosition, null, color * 0.5f, 0f, capOrigin, capScale, SpriteEffects.None, 0);
            Main.EntitySpriteDraw(glow, end - Main.screenPosition, null, color * 0.5f, 0f, capOrigin, capScale, SpriteEffects.None, 0);
        }

        // Flying: full-bright rail from the muzzle to the head, plus a head flare. Spent: the rail thins and fades out
        // over SpentFadeTicks (opacity = fade squared) with a fading impact flare at the end point.
        public override bool PreDraw(ref Color lightColor)
        {
            if (!initialized)
            {
                return false;
            }

            Texture2D glow = TextureAssets.Projectile[Type].Value;
            Vector2 railEnd = Projectile.Center;
            float widthScale = MathHelper.Lerp(0.6f, 1f, Charge);
            float opacity = 1f;

            if (IsSpent)
            {
                float fade = MathHelper.Clamp(Projectile.timeLeft / (float)SpentFadeTicks, 0f, 1f);
                opacity = fade * fade;
                widthScale *= MathHelper.Lerp(0.35f, 1f, fade);
            }

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);

            DrawGlowLine(glow, railStart, railEnd, 30f * widthScale, RailGold * (0.5f * opacity));
            DrawGlowLine(glow, railStart, railEnd, 14f * widthScale, RailIce * (0.4f * opacity));
            DrawGlowLine(glow, railStart, railEnd, 5f * widthScale, Color.White * (0.95f * opacity));

            Vector2 flareOrigin = glow.Size() * 0.5f;
            float flareWidth = 46f;
            if (IsSpent)
            {
                flareWidth = 64f;
            }

            float goldFlareScale = flareWidth * widthScale / GlowVisibleDiameter;
            float whiteFlareScale = 18f * widthScale / GlowVisibleDiameter;
            Main.EntitySpriteDraw(glow, railEnd - Main.screenPosition, null, RailGold * (0.7f * opacity), 0f, flareOrigin, goldFlareScale, SpriteEffects.None, 0);
            Main.EntitySpriteDraw(glow, railEnd - Main.screenPosition, null, Color.White * (0.9f * opacity), 0f, flareOrigin, whiteFlareScale, SpriteEffects.None, 0);

            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            return false;
        }
    }

    /// <summary>
    /// Applies Artemis Bow's +3 Brace Overdraw armor penetration/trail and +4 Perfect-Release guaranteed crit.
    /// </summary>
    public class ArtemisArrowGlobalProjectile : GlobalProjectile
    {
        public bool GuaranteedCrit;
        public int BonusArmorPenetration;
        public bool IsOverdrawn;

        public override bool InstancePerEntity => true;

        public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            bitWriter.WriteBit(GuaranteedCrit);
            bitWriter.WriteBit(IsOverdrawn);
            binaryWriter.Write(BonusArmorPenetration);
        }

        public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
        {
            GuaranteedCrit = bitReader.ReadBit();
            IsOverdrawn = bitReader.ReadBit();
            BonusArmorPenetration = binaryReader.ReadInt32();
        }

        public override void ModifyHitNPC(Projectile projectile, NPC target, ref NPC.HitModifiers modifiers)
        {
            if (GuaranteedCrit)
            {
                modifiers.SetCrit();
            }

            if (BonusArmorPenetration > 0)
            {
                modifiers.ArmorPenetration += BonusArmorPenetration;
            }
        }

        public override void AI(Projectile projectile)
        {
            if (!IsOverdrawn || Main.dedServ)
            {
                return;
            }

            Dust trail = Dust.NewDustPerfect(
                projectile.Center + Main.rand.NextVector2Circular(3f, 3f),
                DustID.GoldFlame,
                projectile.velocity * -0.12f,
                30,
                default,
                Main.rand.NextFloat(0.95f, 1.3f));
            trail.noGravity = true;
        }
    }
}
