using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using tsorcRevamp.Content.Items.Weapons.Ranged.Bows;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Projectiles
{
    public class SagittariusBowHeld : ChargedBowHeld
    {
        private const float RecoilChargeThreshold = 0.75f;
        private const float RecoilBackSpeed = 10.5f;
        private const float RecoilLiftSpeed = 3.6f;

        private bool airHangActive;
        private bool airHangSpentThisDraw;
        private int airHangTicks;
        private bool wasAirborneThisDraw;

        public const int SagittariusQuickShotStaminaCostPercent = 20;

        protected override bool HasFullDrawPerk => true;

        protected override bool HasQuickShot => true;

        protected override int EffectiveQuickShotStaminaCostPercent => SagittariusQuickShotStaminaCostPercent;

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
            DrawOffsetX = -65;
            DrawOriginOffsetY = -37;
            Projectile.scale = 0.75f;
            Main.projFrames[Projectile.type] = 7;
        }

        protected override void SpecialBehavior()
        {
            Player player = Main.player[Projectile.owner];
            if (fired || player.mount.Active || player.CCed)
            {
                return;
            }

            bool grounded = player.velocity.Y == 0f || Collision.SolidCollision(player.BottomLeft, player.width, 6, true);
            if (grounded)
            {
                // Landing mid-draw refills the hang allowance (SagittariusBowPlayer), so this draw may hang again after the next jump.
                airHangActive = false;
                airHangSpentThisDraw = false;
                return;
            }

            wasAirborneThisDraw = true;
            SagittariusBowPlayer bowPlayer = player.GetModPlayer<SagittariusBowPlayer>();

            if (!airHangActive && !airHangSpentThisDraw)
            {
                // Each aerial draw spends at most one hang. Base allowance is 1; +6 and +7 reinforcement raise it to 2 and 3.
                byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(player.HeldItem);
                int maxAirHangs = 1;

                if (displayedLevel >= SagittariusBow.ThirdAirHangPerkLevel)
                {
                    maxAirHangs = SagittariusBow.AirHangsAtPlus7;
                }
                else if (displayedLevel >= SagittariusBow.SecondAirHangPerkLevel)
                {
                    maxAirHangs = SagittariusBow.AirHangsAtPlus6;
                }

                if (bowPlayer.AirHangsUsed < maxAirHangs)
                {
                    airHangActive = true;
                    airHangSpentThisDraw = true;
                    bowPlayer.AirHangsUsed++;
                    airHangTicks = 0;
                }
            }

            if (airHangActive && airHangTicks < SagittariusBow.AirHangMaxTicks)
            {
                airHangTicks++;

                if (Projectile.owner == Main.myPlayer)
                {
                    // Suspend vertical momentum in mid-air while lining up an aerial shot.
                    player.velocity.Y *= 0.15f;
                    player.velocity.X *= 0.92f;
                    player.fallStart = (int)(player.position.Y / 16f);
                }

                if (!Main.dedServ && airHangTicks % 3 == 0)
                {
                    int dustType = DustID.DungeonSpirit;
                    if (charge >= 1f && Main.rand.NextBool())
                    {
                        dustType = DustID.GoldFlame;
                    }

                    Vector2 ringPos = player.Bottom + new Vector2(Main.rand.NextFloat(-14f, 14f), Main.rand.NextFloat(-4f, 4f));
                    Dust mote = Dust.NewDustPerfect(ringPos, dustType, new Vector2(0f, 0.8f), 50, default, Main.rand.NextFloat(0.8f, 1.15f));
                    mote.noGravity = true;
                }
            }
            else
            {
                airHangActive = false;
            }
        }

        protected override void Shoot()
        {
            Player player = Main.player[Projectile.owner];
            if (player.whoAmI != Main.myPlayer)
            {
                return;
            }

            int arrowType = ammoType;
            bool grounded = player.velocity.Y == 0f || Collision.SolidCollision(player.BottomLeft, player.width, 6, true);
            bool airborneShot = !grounded || wasAirborneThisDraw;
            bool aerialFullDraw = airborneShot && charge >= 1f;

            // The damage bonus needs the release itself in mid-air; a hop early in a ground draw (wasAirborneThisDraw)
            // still earns the ricochet but not the bonus, so ground play can't claim it with a token jump.
            bool releasedInAirFullDraw = !grounded && charge >= 1f;

            for (int i = 0; i < 2; i++)
            {
                int damage = (int)LerpFloat(minDamage, maxDamage, charge);
                if (releasedInAirFullDraw)
                {
                    damage = damage * (100 + SagittariusBow.AerialFullDrawDamageBonusPercent) / 100;
                }

                Vector2 arrowVelocity = GetChargedArrowVelocity();
                Projectile spawnedArrow = SpawnChargedArrow(player, arrowType, arrowVelocity, damage);

                if (aerialFullDraw && spawnedArrow != null && spawnedArrow.active)
                {
                    SagittariusRicochetGlobalProjectile ricochet = spawnedArrow.GetGlobalProjectile<SagittariusRicochetGlobalProjectile>();
                    ricochet.CanRicochet = true;
                    spawnedArrow.netUpdate = true;
                }
            }

            // Charged aerial release kicks the player back opposite the aim direction.
            if (airborneShot && charge >= RecoilChargeThreshold && !player.mount.Active)
            {
                Vector2 recoilDir = -aimVector.SafeNormalize(Vector2.UnitX * player.direction);
                player.velocity.X = recoilDir.X * RecoilBackSpeed;
                player.velocity.Y = MathHelper.Clamp(recoilDir.Y * RecoilBackSpeed - RecoilLiftSpeed, -9.5f, 3f);
                player.fallStart = (int)(player.position.Y / 16f);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item66 with { Volume = 0.5f, Pitch = 0.5f }, player.Center);

                    for (int i = 0; i < 12; i++)
                    {
                        int dustType = DustID.DungeonSpirit;
                        if (i % 3 == 0)
                        {
                            dustType = DustID.GoldFlame;
                        }

                        Vector2 burstVel = aimVector.SafeNormalize(Vector2.UnitX) * Main.rand.NextFloat(2.5f, 5.5f) + Main.rand.NextVector2Circular(1.8f, 1.8f);
                        Dust burst = Dust.NewDustPerfect(player.Center, dustType, burstVel, 40, default, Main.rand.NextFloat(0.9f, 1.3f));
                        burst.noGravity = true;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Attached to arrows fired from Sagittarius Bow's airborne full draw:
    /// hitting a solid tile bounces the arrow once toward the nearest enemy (straight travel + slight homing).
    /// </summary>
    public class SagittariusRicochetGlobalProjectile : GlobalProjectile
    {
        private const float RicochetSearchRange = 45f * 16f;
        private const float RicochetMinSpeed = 16f;
        private const float RicochetHomingTurnRate = 0.045f;

        public bool CanRicochet;
        public bool HasRicocheted;

        public override bool InstancePerEntity => true;

        public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            bitWriter.WriteBit(CanRicochet);
            bitWriter.WriteBit(HasRicocheted);
        }

        public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
        {
            CanRicochet = bitReader.ReadBit();
            HasRicocheted = bitReader.ReadBit();
        }

        public override void OnHitNPC(Projectile projectile, NPC target, NPC.HitInfo hit, int damageDone)
        {
            // Prevent full-draw piercing arrows from passing through a target, hitting a wall behind it,
            // and boomeranging back into the same enemy for 2x DPS; ricochet is for bank shots and misses.
            if (CanRicochet)
            {
                CanRicochet = false;
            }
        }

        public override bool OnTileCollide(Projectile projectile, Vector2 oldVelocity)
        {
            if (!CanRicochet)
            {
                return base.OnTileCollide(projectile, oldVelocity);
            }

            CanRicochet = false;
            HasRicocheted = true;

            float speed = MathHelper.Max(oldVelocity.Length(), RicochetMinSpeed);
            NPC nearestTarget = FindNearestEnemy(projectile.Center, RicochetSearchRange);

            if (nearestTarget != null)
            {
                Vector2 toTarget = (nearestTarget.Center - projectile.Center).SafeNormalize(Vector2.UnitX);
                projectile.velocity = toTarget * speed;
            }
            else
            {
                Vector2 reflected = oldVelocity;
                if (projectile.velocity.X != oldVelocity.X)
                {
                    reflected.X = -oldVelocity.X;
                }

                if (projectile.velocity.Y != oldVelocity.Y)
                {
                    reflected.Y = -oldVelocity.Y;
                }

                projectile.velocity = reflected.SafeNormalize(Vector2.UnitX) * speed;
            }

            projectile.rotation = projectile.velocity.ToRotation() + MathHelper.PiOver2;
            projectile.timeLeft = System.Math.Max(projectile.timeLeft, 90);
            projectile.netUpdate = true;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item10 with { Volume = 0.6f, Pitch = 0.45f }, projectile.Center);

                for (int i = 0; i < 10; i++)
                {
                    int dustType = DustID.DungeonSpirit;
                    if (i % 2 == 0)
                    {
                        dustType = DustID.GoldFlame;
                    }

                    Vector2 sparkVel = Main.rand.NextVector2CircularEdge(3.5f, 3.5f);
                    Dust spark = Dust.NewDustPerfect(projectile.Center, dustType, sparkVel, 35, default, Main.rand.NextFloat(0.9f, 1.3f));
                    spark.noGravity = true;
                }
            }

            return false;
        }

        public override void AI(Projectile projectile)
        {
            if (!HasRicocheted)
            {
                return;
            }

            // Straight travel with gentle homing correction toward the nearest target.
            float currentSpeed = projectile.velocity.Length();
            if (currentSpeed > 1f)
            {
                NPC target = FindNearestEnemy(projectile.Center, RicochetSearchRange);
                if (target != null)
                {
                    Vector2 desiredVelocity = (target.Center - projectile.Center).SafeNormalize(Vector2.UnitX) * currentSpeed;
                    projectile.velocity = Vector2.Lerp(projectile.velocity, desiredVelocity, RicochetHomingTurnRate);
                    projectile.velocity = projectile.velocity.SafeNormalize(Vector2.UnitX) * currentSpeed;
                }

                // Cancel gravity drift so ricocheted arrows travel straight.
                projectile.velocity.Y -= 0.08f;
                projectile.velocity = projectile.velocity.SafeNormalize(Vector2.UnitX) * currentSpeed;
                projectile.rotation = projectile.velocity.ToRotation() + MathHelper.PiOver2;
            }

            if (!Main.dedServ)
            {
                int dustType = DustID.DungeonSpirit;
                if (Main.rand.NextBool(3))
                {
                    dustType = DustID.GoldFlame;
                }

                Dust trail = Dust.NewDustPerfect(
                    projectile.Center + Main.rand.NextVector2Circular(3f, 3f),
                    dustType,
                    projectile.velocity * -0.1f,
                    45,
                    default,
                    Main.rand.NextFloat(0.85f, 1.2f));
                trail.noGravity = true;
            }
        }

        private static NPC FindNearestEnemy(Vector2 origin, float maxRange)
        {
            NPC bestTarget = null;
            float bestDistanceSq = maxRange * maxRange;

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
    }
}
