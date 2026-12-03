using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy;

namespace tsorcRevamp.Content.Projectiles.Magic.WrathOfGold
{
    // Shared by the pillar, sweep, solar comets and heavenly spears; this owns their beam atlas and gold particles.
    static class WrathOfGoldVFX
    {
        static Asset<Texture2D> beamTexture;

        public static void DrawBeam(Vector2 start, Vector2 end, float width, float opacity)
        {
            Vector2 offset = end - start;
            float length = offset.Length();
            if (length <= 0f || width <= 0f || opacity <= 0f)
            {
                return;
            }

            beamTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EnemyConsecratedLight)));
            Texture2D texture = beamTexture.Value;
            Vector2 direction = offset / length;
            float rotation = direction.ToRotation() + MathHelper.PiOver2;
            float widthScale = width / 30f;
            float capLength = MathHelper.Min(24f * widthScale, length * 0.5f);
            float bodyLength = length - capLength * 2f;
            Color color = Color.White * MathHelper.Clamp(opacity, 0f, 1f);

            // The 30x82 atlas has two separator rows between each part; never sample them or the whole sheet.
            Rectangle headFrame = new Rectangle(0, 0, 30, 24);
            Rectangle bodyFrame = new Rectangle(0, 26, 30, 30);
            Rectangle tailFrame = new Rectangle(0, 58, 30, 24);
            Vector2 capOrigin = new Vector2(15f, 12f);
            Vector2 capScale = new Vector2(widthScale, capLength / 24f);

            Main.EntitySpriteDraw(texture, start + direction * capLength * 0.5f - Main.screenPosition,
                tailFrame, color, rotation, capOrigin, capScale, SpriteEffects.None, 0);

            if (bodyLength > 0f)
            {
                Main.EntitySpriteDraw(texture, (start + end) * 0.5f - Main.screenPosition,
                    bodyFrame, color, rotation, new Vector2(15f, 15f),
                    new Vector2(widthScale, bodyLength / 30f), SpriteEffects.None, 0);
            }

            Main.EntitySpriteDraw(texture, end - direction * capLength * 0.5f - Main.screenPosition,
                headFrame, color, rotation, capOrigin, capScale, SpriteEffects.None, 0);
        }

        public static void Gather(Vector2 center, float radius, int bodyCount)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
                int dustType = i % 2 == 0 ? DustID.GoldFlame : DustID.YellowTorch;
                Dust flame = Dust.NewDustPerfect(center + offset, dustType, -offset * 0.14f,
                    45, default, Main.rand.NextFloat(0.95f, 1.4f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(radius * 0.7f, radius * 0.7f);
                Dust glint = Dust.NewDustPerfect(center + offset, DustID.AncientLight, -offset * 0.18f,
                    15, Color.LightGoldenrodYellow, Main.rand.NextFloat(0.5f, 0.8f));
                glint.noGravity = true;
            }
        }

        public static void Trail(Projectile projectile, int bodyCount)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < bodyCount; i++)
            {
                float fraction = (i + Main.rand.NextFloat()) / bodyCount;
                Vector2 position = projectile.Center - projectile.velocity * fraction;
                int dustType = i % 2 == 0 ? DustID.GoldFlame : DustID.YellowTorch;
                Dust flame = Dust.NewDustPerfect(position + Main.rand.NextVector2Circular(5f, 5f), dustType,
                    -projectile.velocity * 0.12f + Main.rand.NextVector2Circular(0.6f, 0.6f),
                    45, default, Main.rand.NextFloat(1f, 1.5f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 position = projectile.Center - projectile.velocity * Main.rand.NextFloat();
                Dust spark = Dust.NewDustPerfect(position, DustID.AncientLight,
                    -projectile.velocity * 0.2f + Main.rand.NextVector2Circular(1f, 1f),
                    10, Color.LightGoldenrodYellow, Main.rand.NextFloat(0.55f, 0.85f));
                spark.noGravity = true;
            }

            if (projectile.timeLeft % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(projectile.Center - projectile.velocity, DustID.Cloud,
                    -projectile.velocity * 0.06f, 150, new Color(220, 170, 75), 0.65f);
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = 1.4f;
            }
        }

        public static void Burst(Vector2 center, Vector2 direction)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 28; i++)
            {
                Vector2 velocity = direction * Main.rand.NextFloat(1f, 4f) + Main.rand.NextVector2Circular(4f, 4f);
                int dustType = i % 2 == 0 ? DustID.GoldFlame : DustID.YellowTorch;
                Dust flame = Dust.NewDustPerfect(center, dustType, velocity, 45, default,
                    Main.rand.NextFloat(0.95f, 1.55f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 16; i++)
            {
                Vector2 velocity = direction * Main.rand.NextFloat(2f, 6f) + Main.rand.NextVector2Circular(6f, 6f);
                Dust spark = Dust.NewDustPerfect(center, DustID.AncientLight, velocity,
                    10, Color.LightGoldenrodYellow, Main.rand.NextFloat(0.5f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 10; i++)
            {
                Dust haze = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(8f, 8f), DustID.Cloud,
                    direction * 0.5f + Main.rand.NextVector2Circular(1.2f, 1.2f),
                    150, new Color(220, 170, 75), Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = 1.5f;
            }
        }
    }
}
