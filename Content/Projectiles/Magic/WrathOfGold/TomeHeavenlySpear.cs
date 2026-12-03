using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using WrathOfGoldItem = tsorcRevamp.Content.Items.Weapons.Magic.WrathOfGold;

namespace tsorcRevamp.Content.Projectiles.Magic.WrathOfGold
{
    ///<summary>
    ///Wrath of Gold left tap: a golden spear that materializes over the cursor as a converging
    ///sparkle cluster, then lances down onto the strike point. Spawn velocity = the locked dive
    ///direction (unit length); ai[0] = hover ticks. Player mirror of the boss's Heavenly Spears.
    ///</summary>
    class TomeHeavenlySpear : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        const float DiveSpeed = 16f;
        bool releasePlayed;

        int HoverTicks => (int)Projectile.ai[0];
        bool Diving => Projectile.ai[1] > HoverTicks;

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.tileCollide = false;
            Projectile.penetrate = 2;
            // Own hit record: on the default shared 10-tick immunity the second and third spears of a cast passed through for no damage.
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.light = 0.4f;
        }

        public override bool? CanDamage()
        {
            return Diving;
        }

        public override bool ShouldUpdatePosition()
        {
            return Diving;
        }

        public override void AI()
        {
            Projectile.ai[1]++;

            if (Projectile.ai[1] >= HoverTicks && !releasePlayed)
            {
                releasePlayed = true;
                Projectile.velocity = Projectile.velocity.SafeNormalize(Vector2.UnitY) * DiveSpeed;
                Projectile.tileCollide = true;
                if (Main.myPlayer == Projectile.owner)
                {
                    Projectile.netUpdate = true;
                }

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/HollowKnight/flamebearer_shoot")
                    {
                        Volume = WrathOfGoldItem.CastSoundVolume,
                        Pitch = 0.2f,
                        MaxInstances = 3
                    }, Projectile.Center);
                    WrathOfGoldVFX.Burst(Projectile.Center, Projectile.velocity.SafeNormalize(Vector2.UnitY));
                }
            }

            if (!Diving)
            {
                // Hold the spawn point until release; velocity stores the locked direction, not hover movement.
                float progress = Projectile.ai[1] / (float)System.Math.Max(1, HoverTicks);
                WrathOfGoldVFX.Gather(Projectile.Center, MathHelper.Lerp(42f, 8f, progress), 3 + (int)(progress * 3f));
                return;
            }

            Projectile.rotation = Projectile.velocity.ToRotation();
            WrathOfGoldVFX.Trail(Projectile, 6);
            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 0.7f, 0.6f, 0.25f);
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
                WrathOfGoldVFX.Burst(Projectile.Center, Projectile.velocity.SafeNormalize(Vector2.UnitY));
            }
        }
    }
}
