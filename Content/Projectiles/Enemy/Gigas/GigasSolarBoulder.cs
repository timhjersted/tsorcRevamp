using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    ///<summary>
    ///Gigas solar boulder: a huge, slow lobbed sun. Arcs under gravity (ai[0] = gravity per tick),
    ///detonates on impact into bouncing solar embers and leaves consecrated ground where it lands.
    ///</summary>
    class GigasSolarBoulder : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        const string TextureRoot = "tsorcRevamp/Textures/Noise/";
        static Asset<Effect> boulderEffect;
        static Asset<Texture2D> macroNoise;
        static Asset<Texture2D> detailNoise;
        static Asset<Texture2D> meteorTexture;

        static void LoadAssets()
        {
            boulderEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/GigasSolarBoulder", AssetRequestMode.ImmediateLoad);
            macroNoise ??= ModContent.Request<Texture2D>(TextureRoot + "SmoothNoise", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>(TextureRoot + "Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);
            meteorTexture ??= ModContent.Request<Texture2D>("tsorcRevamp/Content/Projectiles/Enemy/SolarMeteor", AssetRequestMode.ImmediateLoad);
        }

        public override void SetDefaults()
        {
            Projectile.hostile = true;
            Projectile.width = 36;
            Projectile.height = 36;
            Projectile.tileCollide = true;
            Projectile.penetrate = 1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 600;
            Projectile.light = 0.9f;
        }

        public override void AI()
        {
            Projectile.velocity.Y += Projectile.ai[0];
            if (Projectile.velocity.Y > 16f)
            {
                Projectile.velocity.Y = 16f;
            }
            Projectile.rotation += 0.06f * (Projectile.velocity.X >= 0f ? 1f : -1f);

            if (Main.dedServ)
            {
                return;
            }

            // Spread the trail across the actual step so the faster long throws stay connected.
            int count = Math.Max(5, (int)MathF.Ceiling(Projectile.velocity.Length() / 6f));
            for (int i = 0; i < count; i++)
            {
                Vector2 position = Projectile.Center - Projectile.velocity * (i / (float)count);
                position += Main.rand.NextVector2Circular(16f, 16f);
                Dust flame = Dust.NewDustPerfect(position, DustID.GoldFlame, Projectile.velocity * 0.06f,
                    50, default, Main.rand.NextFloat(1.1f, 1.6f));
                flame.noGravity = true;
            }
            Dust glint = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, Main.rand.NextVector2Circular(2f, 2f),
                10, Color.LightYellow, 0.88f);
            glint.noGravity = true;
            Lighting.AddLight(Projectile.Center, 1f, 0.85f, 0.35f);
        }

        public override void OnKill(int timeLeft)
        {
            if (!Main.dedServ)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.8f, Pitch = 0.2f }, Projectile.Center);
                UsefulFunctions.ScreenShake(Projectile.Center, 7f, 14);
                GigasLightHand.SpawnImpactBurst(Projectile.Center);
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            //Bouncing embers fly up and out
            int embers = Main.rand.Next(4, 6);
            for (int i = 0; i < embers; i++)
            {
                Vector2 vel = new Vector2(Main.rand.NextFloat(-5f, 5f), Main.rand.NextFloat(-9f, -5f));
                Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, vel, ModContent.ProjectileType<GigasSolarEmber>(), (int)(Projectile.damage * 0.5f), 0f, Main.myPlayer, 0.25f);
            }

            // Start at the impact and add one terrain-aligned tile each tick, so the fire fans
            // outward instead of all sixteen modules erupting at once.
            Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, Vector2.Zero,
                ModContent.ProjectileType<GigasSolarBoulderGroundSpread>(), (int)(Projectile.damage * 0.4f),
                0f, Main.myPlayer, GigasConsecratedGround.BoulderVariant,
                GigasConsecratedGround.BoulderSpanTiles, 10f);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float progress = 1f - Projectile.timeLeft / 600f;
            DrawBoulder(Projectile.Center - Main.screenPosition, Projectile.rotation, progress, 1f);
            return false;
        }

        internal static void DrawBoulder(Vector2 screenCenter, float rotation, float progress, float scale)
        {
            LoadAssets();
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

                Effect effect = boulderEffect.Value;
                effect.CurrentTechnique = effect.Techniques["GigasSolarBoulder"];
                effect.Parameters["OuterColor"].SetValue(new Color(43, 23, 10).ToVector3());
                effect.Parameters["MiddleColor"].SetValue(new Color(246, 137, 16).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(255, 239, 166).ToVector3());
                effect.Parameters["Opacity"].SetValue(0.92f);
                effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);
                effect.Parameters["Progress"].SetValue(MathHelper.Clamp(progress, 0f, 1f));
                effect.Parameters["DrawSize"].SetValue(new Vector2(88f * scale));
                effect.Parameters["PixelBlockSize"].SetValue(2f);
                effect.CurrentTechnique.Passes[0].Apply();

                // The 88px VFX shell leaves room for the irregular corona. Its dense furnace body
                // stays concentrated around the existing 36px hostile projectile; no mechanics change.
                Main.EntitySpriteDraw(primary, screenCenter, null, Color.White,
                    rotation, primary.Size() * 0.5f, new Vector2(88f * scale / primary.Width),
                    SpriteEffects.None, 0);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
            }

            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            // Solid meteor mass over the procedural furnace shell: preserve its native colour while
            // exposing the moving shader through it at exactly 80% opacity.
            Texture2D meteor = meteorTexture.Value;
            Main.EntitySpriteDraw(meteor, screenCenter, null,
                new Color(255, 255, 255, 204), rotation, meteor.Size() * 0.5f,
                scale, SpriteEffects.None, 0);
        }
    }
}
