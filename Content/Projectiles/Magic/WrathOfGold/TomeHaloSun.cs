using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using WrathOfGoldItem = tsorcRevamp.Content.Items.Weapons.Magic.WrathOfGold;

namespace tsorcRevamp.Content.Projectiles.Magic.WrathOfGold
{
    // Solar Barrage: comets form above the caster, then pierce toward the cursor with gentle homing.
    // ai[0] = age, ai[1] = owner-selected target index + 1 (0 means no target), ai[2] = crown position.
    class TomeHaloSun : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const float LaunchSpeed = 20f;
        const int FormationTicks = 12;
        const int LifetimeTicks = 112;
        const float CometLength = 96f;
        const float CometWidth = 26f;
        bool releasePlayed;

        int Timer => (int)Projectile.ai[0];
        bool Flying => Timer > FormationTicks;

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.width = 32;
            Projectile.height = 32;
            Projectile.tileCollide = false;
            Projectile.penetrate = 3;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = LifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override bool? CanDamage()
        {
            return Flying;
        }

        public override bool ShouldUpdatePosition()
        {
            return Flying;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 start = Projectile.Center - direction * 80f;
            Vector2 end = Projectile.Center + direction * 16f;
            float collisionPoint = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                start, end, CometWidth, ref collisionPoint);
        }

        public override void AI()
        {
            Projectile.ai[0]++;
            Projectile.timeLeft = System.Math.Max(1, LifetimeTicks - Timer + 1);
            Player player = Main.player[Projectile.owner];
            if (!Flying)
            {
                if (!player.active || player.dead)
                {
                    Projectile.Kill();
                    return;
                }

                float crownOffset = (Projectile.ai[2] - 2f) * 36f;
                Projectile.Center = player.Center + new Vector2(crownOffset, -90f);
                float progress = Timer / (float)FormationTicks;
                WrathOfGoldVFX.Gather(Projectile.Center, MathHelper.Lerp(36f, 10f, progress), 3 + (int)(progress * 2f));

                if (Timer == FormationTicks && Main.myPlayer == Projectile.owner)
                {
                    Vector2 direction = (Main.MouseWorld - Projectile.Center).SafeNormalize(Vector2.UnitX * player.direction);
                    Projectile.velocity = direction * LaunchSpeed;
                    float bestScore = float.MaxValue;
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        NPC candidate = Main.npc[i];
                        if (!candidate.CanBeChasedBy(Projectile))
                        {
                            continue;
                        }

                        Vector2 offset = candidate.Center - Projectile.Center;
                        float distance = offset.Length();
                        Vector2 targetDirection = offset.SafeNormalize(direction);
                        float alignment = Vector2.Dot(direction, targetDirection);
                        bool visible = Collision.CanHitLine(Projectile.Center, 1, 1, candidate.Center, 1, 1);
                        if (distance > 1400f || alignment < 0.6f || !visible)
                        {
                            continue;
                        }

                        float score = Vector2.Distance(candidate.Center, Main.MouseWorld) + distance * 0.1f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            Projectile.ai[1] = i + 1;
                        }
                    }

                    Projectile.netUpdate = true;
                }
            }
            else
            {
                Projectile.tileCollide = true;
                if (Main.myPlayer == Projectile.owner)
                {
                    int targetIndex = (int)Projectile.ai[1] - 1;
                    if (targetIndex >= 0 && targetIndex < Main.maxNPCs)
                    {
                        NPC target = Main.npc[targetIndex];
                        if (target.CanBeChasedBy(Projectile))
                        {
                            Vector2 desired = (target.Center - Projectile.Center).SafeNormalize(Vector2.UnitX) * LaunchSpeed;
                            Vector2 steering = Vector2.Lerp(Projectile.velocity, desired, 0.06f);
                            Projectile.velocity = steering.SafeNormalize(Vector2.UnitX) * LaunchSpeed;
                        }
                        else
                        {
                            Projectile.ai[1] = 0f;
                            Projectile.netUpdate = true;
                        }
                    }

                    if (Timer % 6 == 0)
                    {
                        Projectile.netUpdate = true;
                    }
                }

                WrathOfGoldVFX.Trail(Projectile, 6);
            }

            if (Timer >= FormationTicks && !releasePlayed)
            {
                releasePlayed = true;
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/Item/GlaiveBeam")
                    {
                        Volume = WrathOfGoldItem.CastSoundVolume,
                        PitchVariance = 0.06f,
                        MaxInstances = 2
                    }, Projectile.Center);
                    WrathOfGoldVFX.Burst(Projectile.Center, Projectile.velocity.SafeNormalize(Vector2.UnitX));
                }
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.8f, 0.6f, 0.2f);
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/HollowKnight/mage_lord_projectile_impact")
                {
                    Volume = WrathOfGoldItem.CastSoundVolume,
                    MaxInstances = 2
                }, Projectile.Center);
                WrathOfGoldVFX.Burst(Projectile.Center, Projectile.velocity.SafeNormalize(Vector2.UnitX));
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float progress = MathHelper.Clamp(Timer / (float)FormationTicks, 0f, 1f);
            float length = MathHelper.Lerp(24f, CometLength, progress);
            Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 end = Projectile.Center + direction * 16f;
            Vector2 start = end - direction * length;
            float opacity = progress * MathHelper.Min(1f, Projectile.timeLeft / 12f);
            WrathOfGoldVFX.DrawBeam(start, end, CometWidth, opacity);
            return false;
        }
    }
}
