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
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Projectiles.Ranged
{
    public class ArtemisBowHeld : ChargedBowHeld
    {
        private int ticksAtFullDraw;

        protected override bool HasFullDrawPerk => true;

        protected override bool HasQuickShot => true;

        protected override bool AllowFinishOverdrawInDebt => true;

        protected override void SetStats()
        {
            Player owner = Main.LocalPlayer;
            Item bow = owner.inventory[owner.selectedItem];
            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(bow);
            StatModifier rangedDamage = owner.GetTotalDamage(DamageClass.Ranged);
            int bowDamage = (int)rangedDamage.ApplyTo(owner.arrowDamage.ApplyTo(effectiveBaseDamage));
            minDamage = bowDamage / 10;
            maxDamage = bowDamage;
            minVelocity = bow.shootSpeed / 10;
            maxVelocity = bow.shootSpeed;
            chargeRate = 1f / bow.useTime;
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
    /// Plants the player's feet (+15 defense, knockback immunity, zero horizontal movement) while overdrawing
    /// a high-velocity, armor-piercing Greatarrow that launches on release.
    /// ai[0] = arrow projectile type.
    /// </summary>
    public class ArtemisBowBraceHeld : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(ArtemisBowHeld));

        private const float OverdrawSpeed = 30f;
        private const int BraceBaseBonusPierce = 2;

        private int ammoType => (int)Projectile.ai[0];
        private float charge;
        private Vector2 aimVector = Vector2.UnitX;
        private bool playedReadyCue;
        private bool fired;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 7;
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
            Projectile.scale = 0.75f;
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

                int facing = aimVector.X >= 0f ? 1 : -1;
                player.ChangeDir(facing);

                if (Main.mouseRight && !fired)
                {
                    Projectile.timeLeft = 2;
                    if (charge < 1f)
                    {
                        charge = MathHelper.Min(1f, charge + 1f / ArtemisBow.BraceChargeTicks);
                    }

                    if (charge >= 1f && !playedReadyCue)
                    {
                        playedReadyCue = true;
                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.9f, Pitch = -0.15f }, player.Center);

                            for (int i = 0; i < 16; i++)
                            {
                                Vector2 dir = Vector2.UnitX.RotatedBy(MathHelper.TwoPi * i / 16f);
                                Dust flare = Dust.NewDustPerfect(Projectile.Center, DustID.GoldFlame, dir * 3.0f, 0, default, 1.35f);
                                flare.noGravity = true;
                            }
                        }
                    }

                    Projectile.netUpdate = true;
                }
                else if (!fired)
                {
                    fired = true;
                    FireOverdrawnArrow(player);
                    Projectile.Kill();
                    return;
                }
            }

            Projectile.Center = player.RotatedRelativePoint(player.MountedCenter) + aimVector * 12f;
            Projectile.rotation = aimVector.ToRotation();
            Projectile.spriteDirection = aimVector.X >= 0f ? 1 : -1;
            Projectile.frame = (int)((Main.projFrames[Type] - 1) * charge);

            if (!Main.dedServ && Main.rand.NextBool(3))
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

        private void FireOverdrawnArrow(Player player)
        {
            Item bow = player.HeldItem;
            int effectiveBaseDamage = WeaponReinforcement.GetEffectiveBaseDamage(bow);
            StatModifier rangedDamage = player.GetTotalDamage(DamageClass.Ranged);
            int fullBaseDamage = (int)rangedDamage.ApplyTo(player.arrowDamage.ApplyTo(effectiveBaseDamage));

            float chargeMult = MathHelper.Lerp(0.45f, ArtemisBow.BraceDamageMult, charge);
            int finalDamage = (int)(fullBaseDamage * chargeMult);
            float speed = MathHelper.Lerp(16f, OverdrawSpeed, charge);
            Vector2 arrowVelocity = aimVector.SafeNormalize(Vector2.UnitX * player.direction) * speed;

            int arrowIndex = Projectile.NewProjectile(
                player.GetSource_ItemUse(bow),
                player.Center,
                arrowVelocity,
                ammoType,
                finalDamage,
                Projectile.knockBack * 1.35f,
                player.whoAmI);

            if (arrowIndex >= 0 && arrowIndex < Main.maxProjectiles)
            {
                Projectile arrow = Main.projectile[arrowIndex];
                byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(bow);

                if (charge >= 1f)
                {
                    int extraPierce = BraceBaseBonusPierce;
                    if (displayedLevel >= ArtemisBow.PiercePerkLevel)
                    {
                        extraPierce += ArtemisBow.BonusPierceAtPlus6;
                    }

                    if (arrow.penetrate > 0)
                    {
                        arrow.penetrate += extraPierce;
                    }

                    ArtemisArrowGlobalProjectile arrowGlobal = arrow.GetGlobalProjectile<ArtemisArrowGlobalProjectile>();
                    arrowGlobal.BonusArmorPenetration = ArtemisBow.BraceArmorPenetration;
                    arrowGlobal.IsOverdrawn = true;
                    arrow.netUpdate = true;
                }
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item5 with { Volume = 0.9f, Pitch = -0.35f }, player.Center);

                if (charge >= 1f)
                {
                    SoundEngine.PlaySound(SoundID.Item102 with { Volume = 0.7f, Pitch = -0.25f }, player.Center);
                    UsefulFunctions.ScreenShake(player.Center, 4.0f, 10, distanceFalloff: 640f);

                    for (int i = 0; i < 18; i++)
                    {
                        Vector2 ringVel = aimVector.SafeNormalize(Vector2.UnitX).RotatedByRandom(0.75f) * Main.rand.NextFloat(3.5f, 7.5f);
                        Dust burst = Dust.NewDustPerfect(player.Center + aimVector * 14f, DustID.GoldFlame, ringVel, 20, default, Main.rand.NextFloat(1.0f, 1.45f));
                        burst.noGravity = true;
                    }
                }
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            int frameHeight = texture.Height / Main.projFrames[Type];
            Rectangle sourceRect = new Rectangle(0, Projectile.frame * frameHeight, texture.Width, frameHeight);
            Vector2 origin = new Vector2(texture.Width * 0.5f, frameHeight * 0.5f);
            SpriteEffects effects = Projectile.spriteDirection < 0 ? SpriteEffects.FlipVertically : SpriteEffects.None;

            Main.EntitySpriteDraw(
                texture,
                Projectile.Center - Main.screenPosition,
                sourceRect,
                lightColor,
                Projectile.rotation,
                origin,
                Projectile.scale,
                effects,
                0);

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
