using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    // A single line from the moving spear drives the warning, damaging band and sparks.
    // ai[0] = charge ticks, ai[1] = facing, ai[2] = casting giant.
    class GigasSweepBeam : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const int BeamLength = 720; //45 tiles
        public const int BeamHeight = 48;  //3 tiles — jumpable
        const int StrikeTicks = 120;
        const string TextureRoot = "tsorcRevamp/Textures/Noise/";

        static Asset<Effect> sweepEffect;
        static Asset<Texture2D> macroNoise;
        static Asset<Texture2D> detailNoise;

        int TelegraphTicks => (int)Projectile.ai[0] > 0 ? (int)Projectile.ai[0] : 70;
        int Direction => (int)Projectile.ai[1] >= 0 ? 1 : -1;
        Vector2 origin;
        Vector2 axis;
        int age;
        bool Striking => age > TelegraphTicks && age <= TelegraphTicks + StrikeTicks;

        public override void SetDefaults()
        {
            Projectile.hostile = true;
            Projectile.width = BeamLength + BeamHeight;
            Projectile.height = BeamLength + BeamHeight;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            Projectile.timeLeft = TelegraphTicks + StrikeTicks;
        }

        public override bool? CanDamage() => Striking;

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 end = origin + axis * BeamLength;
            float distance = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                origin, end, BeamHeight, ref distance);
        }

        static void LoadAssets()
        {
            sweepEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/GigasSweepBeam", AssetRequestMode.ImmediateLoad);
            macroNoise ??= ModContent.Request<Texture2D>(TextureRoot + "T_Noise_6Yu1", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>(TextureRoot + "Turbulence_07-512x512", AssetRequestMode.ImmediateLoad);
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            NPC owner = Main.npc[(int)Projectile.ai[2]];
            if (!owner.active || owner.ModNPC is not NPCs.Bosses.Gigas.Gigas gigas || !gigas.Sweeping)
            {
                Projectile.Kill();
                return;
            }

            age = gigas.SweepAge;
            var pose = gigas.CurrentLance;
            origin = owner.Bottom + pose.Tip;
            axis = (pose.Tip - pose.Hand).SafeNormalize(Vector2.UnitX * Direction);
            Vector2 normal = new Vector2(-axis.Y, axis.X);
            Projectile.Center = origin + axis * (BeamLength * 0.5f);

            if (Main.dedServ)
            {
                return;
            }

            if (!Striking)
            {
                // Sparkle line along the beam path, brighter toward the strike.
                float progress = MathHelper.Clamp(age / (float)TelegraphTicks, 0f, 1f);
                int count = 2 + (int)(progress * 3f);
                for (int i = 0; i < count; i++)
                {
                    Vector2 pos = origin + axis * Main.rand.NextFloat(BeamLength) + normal * Main.rand.NextFloat(-24f, 24f);
                    Dust sparkle = Dust.NewDustDirect(pos, 4, 4, DustID.GoldCoin, 0f, 0f, 0, default, 0.9f + progress * 0.4f);
                    sparkle.noGravity = true;
                    sparkle.velocity = new Vector2(Direction * 0.5f, -0.6f);
                }

                // Converging golden energy in a ~2-3 tile ring around the eruption origin before ignition.
                int gatherCount = 4 + (int)(progress * 6f);
                for (int i = 0; i < gatherCount; i++)
                {
                    Vector2 radial = Main.rand.NextVector2Unit();
                    Vector2 spawnPos = origin + radial * Main.rand.NextFloat(26f, 52f);
                    int dustType = i % 3 == 0 ? DustID.GoldCoin : DustID.GoldFlame;
                    Dust gather = Dust.NewDustPerfect(spawnPos, dustType,
                        (origin - spawnPos) * 0.08f, dustType == DustID.GoldCoin ? 0 : 45,
                        default, Main.rand.NextFloat(0.75f, 1.20f));
                    gather.noGravity = true;
                }

                Dust core = Dust.NewDustPerfect(origin, DustID.AncientLight, Main.rand.NextVector2Circular(2f, 2f),
                    10, Color.LightYellow, 0.92f);
                core.noGravity = true;
                Lighting.AddLight(origin, 0.8f * progress, 0.65f * progress, 0.25f * progress);

                if (age >= TelegraphTicks)
                {
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Thunder with { Volume = 0.5f, Pitch = 0.2f }, origin);
                }

                return;
            }

            // Ignition pop: layered golden burst in a ~2.25-tile (36px) radius around the eruption origin.
            if (age == TelegraphTicks + 1)
            {
                for (int i = 0; i < 10; i++)
                {
                    Dust haze = Dust.NewDustPerfect(origin, DustID.Smoke, Main.rand.NextVector2Circular(2f, 2f), 150, Color.Goldenrod, 0.7f);
                    haze.fadeIn = 1.5f;
                    haze.noLight = true;
                    haze.noGravity = true;
                }

                for (int i = 0; i < 40; i++)
                {
                    Vector2 radial = Main.rand.NextVector2Unit();
                    Vector2 spawnPos = origin + Main.rand.NextVector2Circular(36f, 36f);
                    Vector2 velocity = radial * Main.rand.NextFloat(1.8f, 5.2f) + new Vector2(Direction * Main.rand.NextFloat(2.0f, 5.5f), 0f);
                    Dust flame = Dust.NewDustPerfect(spawnPos, DustID.GoldFlame, velocity, 55, default, Main.rand.NextFloat(0.85f, 1.45f));
                    flame.noGravity = true;
                }

                for (int i = 0; i < 20; i++)
                {
                    Vector2 radial = Main.rand.NextVector2Unit();
                    Vector2 spawnPos = origin + Main.rand.NextVector2Circular(32f, 32f);
                    Vector2 velocity = radial * Main.rand.NextFloat(2.2f, 5.8f) + new Vector2(Direction * Main.rand.NextFloat(1.2f, 3.8f), 0f);
                    Dust coin = Dust.NewDustPerfect(spawnPos, DustID.GoldCoin, velocity, 0, default, Main.rand.NextFloat(0.70f, 1.10f));
                    coin.noGravity = true;
                }

                for (int i = 0; i < 18; i++)
                {
                    Vector2 radial = Main.rand.NextVector2Unit();
                    Vector2 spawnPos = origin + Main.rand.NextVector2Circular(28f, 28f);
                    Vector2 velocity = radial * Main.rand.NextFloat(4.0f, 8.5f) + new Vector2(Direction * Main.rand.NextFloat(2.5f, 6.0f), 0f);
                    Dust spark = Dust.NewDustPerfect(spawnPos, DustID.AncientLight, velocity, 20, Color.LightGoldenrodYellow, Main.rand.NextFloat(0.50f, 0.85f));
                    spark.noGravity = true;
                }
            }

            // Sustained origin eruption: dense golden flames, glints, and bright sparks within ~2.25 tiles.
            for (int i = 0; i < 9; i++)
            {
                Vector2 radial = Main.rand.NextVector2Unit();
                Vector2 spawnPos = origin + Main.rand.NextVector2Circular(36f, 36f);
                Vector2 velocity = radial * Main.rand.NextFloat(1.2f, 3.2f) + new Vector2(Direction * Main.rand.NextFloat(2.5f, 6.8f), 0f);
                Dust originFlame = Dust.NewDustPerfect(spawnPos, DustID.GoldFlame, velocity, 55, default, Main.rand.NextFloat(0.80f, 1.40f));
                originFlame.noGravity = true;
            }

            for (int i = 0; i < 4; i++)
            {
                Vector2 radial = Main.rand.NextVector2Unit();
                Vector2 spawnPos = origin + Main.rand.NextVector2Circular(34f, 34f);
                Vector2 velocity = radial * Main.rand.NextFloat(1.4f, 3.6f) + new Vector2(Direction * Main.rand.NextFloat(1.0f, 3.2f), Main.rand.NextFloat(-1.2f, 1.2f));
                Dust originCoin = Dust.NewDustPerfect(spawnPos, DustID.GoldCoin, velocity, 0, default, Main.rand.NextFloat(0.65f, 1.05f));
                originCoin.noGravity = true;
            }

            for (int i = 0; i < 3; i++)
            {
                Vector2 radial = Main.rand.NextVector2Unit();
                Vector2 spawnPos = origin + Main.rand.NextVector2Circular(28f, 28f);
                Vector2 velocity = radial * Main.rand.NextFloat(2.5f, 5.5f) + new Vector2(Direction * Main.rand.NextFloat(3.0f, 7.5f), 0f);
                Dust originSpark = Dust.NewDustPerfect(spawnPos, DustID.AncientLight, velocity, 20, Color.LightGoldenrodYellow, Main.rand.NextFloat(0.50f, 0.85f));
                originSpark.noGravity = true;
            }

            Lighting.AddLight(origin, 1.35f, 1.10f, 0.45f);

            // Strike: dense golden lightning filling the band
            for (int i = 0; i < 22; i++)
            {
                Vector2 pos = origin + axis * Main.rand.NextFloat(BeamLength) + normal * Main.rand.NextFloat(-24f, 24f);
                Dust dust = Dust.NewDustDirect(pos, 4, 4, DustID.GoldFlame, Direction * 3f, 0f, 50, default, Main.rand.NextFloat(1.1f, 1.6f));
                dust.noGravity = true;
                dust.velocity = new Vector2(Direction * Main.rand.NextFloat(2f, 6f), Main.rand.NextFloat(-1f, 1f));
            }

            // White-hot core streaks
            for (int i = 0; i < 5; i++)
            {
                Vector2 pos = origin + axis * Main.rand.NextFloat(BeamLength) + normal * Main.rand.NextFloat(-8f, 8f);
                Dust core = Dust.NewDustDirect(pos, 2, 2, DustID.AncientLight, Direction * 5f, 0f, 20, Color.LightGoldenrodYellow, 1.25f);
                core.noGravity = true;
            }

            for (int seg = 0; seg < 6; seg++)
            {
                Lighting.AddLight(origin + axis * (BeamLength * (seg + 0.5f) / 6f), 1f, 0.9f, 0.4f);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            LoadAssets();

            float progress = MathHelper.Clamp(age / (float)TelegraphTicks, 0f, 1f);
            float active = Striking ? 1f : 0f;
            float fadeOut = MathHelper.Clamp((TelegraphTicks + StrikeTicks + 1f - age) / 8f, 0f, 1f);
            float opacity = (Striking ? 0.94f : 0.58f) * fadeOut;
            Texture2D primary = macroNoise.Value;

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearWrap,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);

            GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
            Texture previousTexture = graphicsDevice.Textures[1];
            SamplerState previousSampler = graphicsDevice.SamplerStates[1];
            try
            {
                graphicsDevice.Textures[1] = detailNoise.Value;
                graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;

                Effect effect = sweepEffect.Value;
                effect.CurrentTechnique = effect.Techniques["GigasSweepBeam"];
                effect.Parameters["OuterColor"].SetValue(new Color(105, 61, 5).ToVector3());
                effect.Parameters["MiddleColor"].SetValue(new Color(255, 174, 21).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(255, 244, 183).ToVector3());
                effect.Parameters["Opacity"].SetValue(opacity);
                effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);
                effect.Parameters["Progress"].SetValue(progress);
                effect.Parameters["Active"].SetValue(active);
                effect.Parameters["Direction"].SetValue(Direction);
                effect.Parameters["DrawSize"].SetValue(new Vector2(752f, 72f));
                effect.CurrentTechnique.Passes[0].Apply();

                // The 72px visual shell permits a soft halo; the 48px gold body is kept within
                // BeamHeight so the readable attack width remains mechanically honest.
                float rotation = (axis * Direction).ToRotation();
                Main.EntitySpriteDraw(primary, Projectile.Center - Main.screenPosition, null, Color.White,
                    rotation, primary.Size() * 0.5f, new Vector2(752f / primary.Width, 72f / primary.Height),
                    SpriteEffects.None, 0);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
            }

            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            return false;
        }
    }
}
