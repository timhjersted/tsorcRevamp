using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    ///<summary>
    ///One terrain tile of solar light.
    ///ai[0] overrides the lifetime in ticks. ai[1] supplies the server's column height in pixels.
    ///</summary>
    class GigasConsecratedGround : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const int PatchWidth = 16; // one terrain tile per module
        public const int MinHeight = 2 * PatchWidth;
        public const int BoulderHeight = 4 * PatchWidth;
        public const int SlamSpanTiles = 24;
        public const int LedgeSpanTiles = 12;
        public const int BoulderSpanTiles = 16;
        public const int SlamVariant = 1;
        public const int BoulderVariant = 2;
        public const int LedgeVariant = 3;
        public const int PatchLifetime = 5 * 60;
        const int SolarFrames = 48;
        const int SolarFadeTicks = 24;

        static Asset<Texture2D> solarAtlas;

        int Lifetime => Projectile.ai[0] > 0f ? (int)Projectile.ai[0] : PatchLifetime;
        int PatchHeight => Projectile.ai[1] > 0f ? (int)Projectile.ai[1] : MinHeight;

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DontAttachHideToAlpha[Type] = true;
        }

        public override void SetDefaults()
        {
            Projectile.hide = true;
            Projectile.hostile = true;
            Projectile.width = PatchWidth;
            Projectile.height = MinHeight;
            Projectile.tileCollide = false;
            Projectile.aiStyle = 0;
            Projectile.penetrate = -1;
            Projectile.timeLeft = PatchLifetime;
            Projectile.light = 0.4f;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            // Only the creator receives a center. Peers receive a top-left position
            // that already accounts for the chosen height, so keep it fixed in AI.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Vector2 center = Projectile.Center;
                Projectile.height = PatchHeight;
                Projectile.Center = center;
            }
            Projectile.timeLeft = Lifetime;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            Projectile.height = PatchHeight;
            if (Main.dedServ)
            {
                return;
            }

            int age = Lifetime - Projectile.timeLeft;
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)SolarFadeTicks, 0f, 1f);
            Vector3 light = new Vector3(0.96f, 0.73f, 0.24f);
            Lighting.AddLight(Projectile.Bottom - Vector2.UnitY * 4f, light * fade);

            if (age == 0)
            {
                GigasSolarMote.Emit(Projectile.Bottom, Projectile.height, 5);
            }
            else if (Projectile.timeLeft > GigasSolarMote.Lifetime && Main.rand.NextFloat() < 0.16f * fade)
            {
                GigasSolarMote.Emit(Projectile.Bottom, Projectile.height, 1);
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 3 * 60);
        }

        // Both fields sit behind the terrain and actors. Glints use the normal dust layer.
        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs,
            List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            solarAtlas ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(GigasConsecratedGround)) + "_Solar",
                AssetRequestMode.ImmediateLoad);
            int age = Lifetime - Projectile.timeLeft;
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)SolarFadeTicks, 0f, 1f);

            // Pick one of three ray shapes and a loop phase from the terrain column.
            // Overlapping throws on the same tile follow the same path.
            int tile = (int)(Projectile.Center.X / PatchWidth);
            int hash = (tile * 151) ^ (tile * 73 >> 2);
            int seed = hash % SolarFrames;
            int style = (hash / SolarFrames) % 3;
            int count = Projectile.height / PatchWidth;
            Vector2 floor = Projectile.BottomLeft - Main.screenPosition;
            floor = floor.Floor();
            Texture2D atlas = solarAtlas.Value;
            Color beamTint = new Color(255, 255, 255, 214) * fade;
            Color glowTint = new Color(255, 255, 255, 42) * fade;

            for (int i = 0; i < count; i++)
            {
                // Each strip has a foot, repeatable shaft, two-piece crown and
                // a short crown for a two-tile pillar without a shaft.
                int part = 1;
                if (i == 0)
                {
                    part = 0;
                }
                else if (i == count - 1)
                {
                    part = count == 2 ? 4 : 3;
                }
                else if (i == count - 2)
                {
                    part = 2;
                }

                // Light travels two pixels per frame. Delay each tile by eight
                // frames so a highlight crosses the join without restarting.
                int delay = i * 8 % SolarFrames;
                int frame = (age / 2 + seed + SolarFrames - delay) % SolarFrames;
                int column = style * 5 + part;
                Rectangle source = new Rectangle(column * PatchWidth, frame * PatchWidth, PatchWidth, PatchWidth);
                Vector2 position = floor - Vector2.UnitY * ((i + 1) * PatchWidth);

                // The right half holds the dim amber halo. Its lower alpha lets
                // the background show through without washing out the core.
                Rectangle halo = source;
                halo.X += atlas.Width / 2;
                Main.EntitySpriteDraw(atlas, position, halo, glowTint,
                    0f, Vector2.Zero, 1f, SpriteEffects.None, 0);
                Main.EntitySpriteDraw(atlas, position, source, beamTint,
                    0f, Vector2.Zero, 1f, SpriteEffects.None, 0);

                // Full height is dangerous immediately. Send a brighter front up
                // the already visible column in the first two ticks per tile.
                int pulse = age - 2 * i;
                if (pulse >= 0 && pulse < 7)
                {
                    float strength = (1f - pulse / 7f) * fade;
                    Color flash = new Color(255, 251, 185, 0) * strength;
                    Main.EntitySpriteDraw(atlas, position, source, flash,
                        0f, Vector2.Zero, 1f, SpriteEffects.None, 0);
                }
            }
            return false;
        }
    }

    // Landing, shockwave and lingering sparks share the vanilla gold dust art.
    // Own their movement so no vanilla acceleration carries them above the rays.
    public class GigasSolarMote : ModDust
    {
        public override string Texture => "Terraria/Images/Dust";
        public const int Lifetime = 15;

        internal static void Emit(Vector2 floor, int height, int count)
        {
            if (Main.dedServ)
            {
                return;
            }

            int type = ModContent.DustType<GigasSolarMote>();
            for (int i = 0; i < count; i++)
            {
                // Stay in the bright lower two thirds, even under a short animated tip.
                // Vanilla draws an 8px dust cell about position + (4,4).
                float rise = 4f;
                if (count == 1)
                {
                    rise = Main.rand.NextFloat(4f, height * 0.3f);
                }
                float peak = Main.rand.NextFloat(height * 0.40f, height * 0.65f);
                Vector2 center = floor + new Vector2(Main.rand.NextFloat(-5f, 5f), -rise);
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-0.09f, 0.09f), (rise - peak) / Lifetime);
                int sprite = DustID.AncientLight;
                float scale = Main.rand.NextFloat(0.65f, 0.92f);
                if (i % 3 == 1)
                {
                    sprite = DustID.GoldFlame;
                    scale = Main.rand.NextFloat(0.9f, 1.24f);
                }
                else if (i % 3 == 2)
                {
                    sprite = DustID.GoldCoin;
                }

                Dust mote = Dust.NewDustPerfect(center - new Vector2(4f), type, velocity, 0, default, scale);
                int x = sprite % 100 * 10;
                int y = sprite / 100 * 30 + Main.rand.Next(3) * 10;
                mote.frame = new Rectangle(x, y, 8, 8);
                mote.noGravity = true;
                mote.noLight = true;
            }
        }

        public override bool Update(Dust dust)
        {
            dust.position += dust.velocity;
            dust.rotation += 0.08f;
            dust.alpha += 255 / Lifetime;
            if (dust.alpha >= 255)
            {
                dust.active = false;
            }
            return false;
        }

        public override Color? GetAlpha(Dust dust, Color lightColor)
        {
            float opacity = 1f - dust.alpha / 255f;
            return new Color(255, 231, 115, 45) * opacity;
        }
    }
}
