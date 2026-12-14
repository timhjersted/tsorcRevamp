using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{
    class EnemyAttraidiesBlackFire : Projectiles.VFX.DynamicTrail
    {
        private static readonly Color TearSparkColor = new Color(225, 170, 255);
        private static readonly Color TearSmokeColor = new Color(45, 25, 65);

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EnemyBlackFire));

        public override void SetStaticDefaults()
        {
            // DisplayName.SetDefault("Black Fire");

        }
        public override void SetDefaults()
        {
            Projectile.width = 20;
            Projectile.height = 20;
            Projectile.timeLeft = 600;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;

            trailCollision = true;
            trailWidth = 25;
            trailPointLimit = 300;
            trailYOffset = 30;
            trailMaxLength = 300;
            NPCSource = false;
            collisionPadding = 0;
            collisionEndPadding = 1;
            collisionFrequency = 2;
            customEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/BlackFireballPixelated", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
        }

        public override void AI()
        {
            base.AI();
            Lighting.AddLight(Projectile.Center, Color.Purple.ToVector3());

            if ((int)Projectile.ai[0] < 0)
            {
                trailMaxLength = 250;
                //Let them move slow for a second to telegraph before accelerating off
                if (Projectile.timeLeft < 570)
                {
                    if (Projectile.velocity.Length() < 15)
                    {
                        Projectile.velocity *= 1.1f;
                    }
                }
            }
            else
            {
                if (Main.player[(int)Projectile.ai[0]].position.Y > Projectile.position.Y)
                {
                    Projectile.tileCollide = false;
                }
                else
                {
                    Projectile.tileCollide = true;
                }

                // Determine projectile behavior
                // Apply half-gravity & clamp downward speed
                Projectile.velocity.Y = Projectile.velocity.Y > 16f ? 16f : Projectile.velocity.Y + 0.1f;

                if (Projectile.velocity.X < 0f)
                {    // Dampen left-facing horizontal velocity & clamp to minimum speed
                    Projectile.velocity.X = Projectile.velocity.X > -1f ? -1f : Projectile.velocity.X + 0.01f;
                }
                else if (Projectile.velocity.X > 0f)
                {    // Dampen right-facing horizontal velocity & clamp to minimum speed
                    Projectile.velocity.X = Projectile.velocity.X < 1f ? 1f : Projectile.velocity.X - 0.01f;
                }

                // Align projectile facing with velocity normal
                Projectile.rotation = (float)Math.Atan2(Projectile.velocity.Y, Projectile.velocity.X) - 2.355f;

                SpawnTrailDust(Projectile);
            }
        }

        /// <summary>Fine purple embers, pale sparks and dark smoke behind a tear, spread along the last tick's travel.</summary>
        internal static void SpawnTrailDust(Projectile projectile)
        {
            if (Main.dedServ)
            {
                return;
            }

            // One mote per 5px travelled keeps the trail continuous at any speed.
            int emberCount = Math.Clamp((int)(projectile.velocity.Length() / 5f), 2, 8);
            for (int i = 0; i < emberCount; i++)
            {
                int dustType = DustID.PurpleTorch;
                if (i % 2 == 0)
                {
                    dustType = DustID.ShadowbeamStaff;
                }

                float stepBack = (i + Main.rand.NextFloat()) / emberCount;
                Vector2 spawnPoint = projectile.Center - projectile.velocity * stepBack + Main.rand.NextVector2Circular(9f, 9f);
                Vector2 velocity = projectile.velocity * 0.1f + Main.rand.NextVector2Circular(0.9f, 0.9f);
                Dust ember = Dust.NewDustPerfect(spawnPoint, dustType, velocity, 40, default, Main.rand.NextFloat(0.8f, 1.2f));
                ember.noGravity = true;
            }

            Vector2 sparkPoint = projectile.Center + Main.rand.NextVector2Circular(10f, 10f);
            Vector2 sparkVelocity = projectile.velocity * 0.15f + Main.rand.NextVector2Circular(2f, 2f);
            Dust spark = Dust.NewDustPerfect(sparkPoint, DustID.TintableDustLighted, sparkVelocity, 0, TearSparkColor, Main.rand.NextFloat(0.5f, 0.8f));
            spark.noGravity = true;

            if (projectile.timeLeft % 3 == 0)
            {
                SpawnTearSmoke(projectile.Center, 0.8f);
            }
        }

        private static void SpawnTearSmoke(Vector2 point, float speed)
        {
            Vector2 spawnPoint = point + Main.rand.NextVector2Circular(9f, 9f);
            Dust smoke = Dust.NewDustPerfect(spawnPoint, DustID.Smoke, Main.rand.NextVector2Circular(speed, speed), 130, TearSmokeColor, Main.rand.NextFloat(0.5f, 0.7f));
            smoke.noGravity = true;
            smoke.noLight = true;
            smoke.fadeIn = Main.rand.NextFloat(1f, 1.25f);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<DarkInferno>(), 240, false);
        }

        public override bool PreKill(int timeLeft)
        {
            if (!Projectile.active)
            {
                return true;
            }
            Projectile.timeLeft = 0;
            //projectile.AI(false);

            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item14, Projectile.Center);

            float len = 4f;
            int flam = ModContent.ProjectileType<EnemyBlackFirelet>();
            Vector2 dir = new Vector2(1f, 0f);

            // determine how many flamelets to spew (5~8)
            int children = Main.rand.Next(5) + 3;

            // set the angle offset by the number of flamelets
            int offset = 180 / (children - 1);

            // rotate theta by a random angle between 0 and 90 degrees
            int preOffset = Main.rand.Next(90);
            dir = new Vector2((float)Math.Cos(preOffset) * dir.X - (float)Math.Sin(preOffset) * dir.Y, (float)Math.Sin(preOffset) * dir.X + (float)Math.Cos(preOffset) * dir.Y);

            // create the flaming shrapnel-like projectiles
            for (int i = 0; i < children; i++)
            {
                float velX = (float)Math.Cos(offset) * dir.X - (float)Math.Sin(offset) * dir.Y;
                float velY = (float)Math.Sin(offset) * dir.X + (float)Math.Cos(offset) * dir.Y;

                dir.X = velX;
                dir.Y = velY;

                float var = (float)(Main.rand.Next(10) / 10);

                velX *= len + var;
                velY *= len + var;

                // This runs on every machine. Only the owner (the server in multiplayer) spawns, and the spawn is synced.
                if (Projectile.owner == Main.myPlayer)
                {
                    Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.position.X, Projectile.position.Y, velX, velY, flam, Projectile.damage, 0, Projectile.owner);
                }
            }


            if (!Main.dedServ)
            {
                for (int i = 0; i < 32; i++)
                {
                    int dustType = DustID.PurpleTorch;
                    if (i % 2 == 0)
                    {
                        dustType = DustID.ShadowbeamStaff;
                    }

                    Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(1.5f, 7f);
                    Dust ember = Dust.NewDustPerfect(Projectile.Center, dustType, velocity, 40, default, Main.rand.NextFloat(0.9f, 1.35f));
                    ember.noGravity = true;
                }

                for (int i = 0; i < 16; i++)
                {
                    Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(6f, 11f);
                    Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.TintableDustLighted, velocity, 0, TearSparkColor, Main.rand.NextFloat(0.5f, 0.85f));
                    spark.noGravity = true;
                }

                for (int i = 0; i < 9; i++)
                {
                    SpawnTearSmoke(Projectile.Center, 2f);
                }
            }

            // terminate projectile
            Projectile.active = false;
            return true;
        }


        public override float CollisionWidthFunction(float progress)
        {
            return 12;
        }

        float timeFactor = 0;
        public override void SetEffectParameters(Effect effect)
        {
            collisionEndPadding = trailPositions.Count / 3;
            collisionPadding = trailPositions.Count / 8;
            visualizeTrail = false;
            timeFactor++;
            effect.Parameters["noiseTexture"].SetValue(tsorcRevamp.NoiseTurbulent);
            effect.Parameters["fadeOut"].SetValue(fadeOut);
            effect.Parameters["time"].SetValue(Main.GlobalTimeWrappedHourly);

            Color shaderColor = Color.DarkViolet;
            shaderColor = UsefulFunctions.ShiftColor(shaderColor, timeFactor, 0.03f);
            effect.Parameters["shaderColor"].SetValue(shaderColor.ToVector4());
            effect.Parameters["PixelGrid"].SetValue(TrailPixelGrid(5f));
            effect.Parameters["WorldViewProjection"].SetValue(GetWorldViewProjectionMatrix());
        }
    }
}