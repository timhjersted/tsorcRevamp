using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Magic.HeartOfWinter
{
    ///<summary>
    ///Heart of Winter right tap: a friendly Rimefang spike erupting from the ground at the cursor.
    ///One fixed variant rises out of the floor, holds, then dissolves in place with white frost.
    ///ai[0] = eruption delay, ai[1] = size multiplier, ai[2] = synced sheet variant.
    ///</summary>
    class TomeIceSpike : ModProjectile
    {
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(ProjectileID.DeerclopsIceSpike, "Projectile");

        public const int VariantCount = 5;
        public const int SpikeHeight = 200;
        const int SpikeWidth = 48;
        const int RiseTicks = 8;
        const int HoldTicks = 70;
        const int FadeTicks = 20;

        int TelegraphTicks => (int)Projectile.ai[0];
        float HeightScale => Projectile.ai[1] > 0f ? Projectile.ai[1] : 1f;
        int Timer => (int)Projectile.localAI[0];
        bool Erupted => Timer > TelegraphTicks;
        bool Fading => Timer > TelegraphTicks + RiseTicks + HoldTicks;
        float FadeOpacity => MathHelper.Clamp(1f - (Timer - TelegraphTicks - RiseTicks - HoldTicks) / (float)FadeTicks, 0f, 1f);

        public override void SetStaticDefaults()
        {
            // 200x240 sheet: five 200x48 horizontal shards, rooted at the left edge.
            Main.projFrames[Type] = VariantCount;
        }

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.hide = true;
            Projectile.width = SpikeWidth;
            Projectile.height = SpikeHeight;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;

            // One cooldown shared by every spike: 6 hits/s per enemy. With one per spike, wide enemies and repeated casts stacked
            // up to five spikes per cast on the same target.
            Projectile.usesIDStaticNPCImmunity = true;
            Projectile.idStaticNPCHitCooldown = 10;

            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            Vector2 floorAnchor = Projectile.Bottom;
            Projectile.width = (int)(SpikeWidth * HeightScale);
            Projectile.height = (int)(SpikeHeight * HeightScale);
            Projectile.Bottom = floorAnchor;
            Projectile.frame = (int)Projectile.ai[2] % VariantCount;
            Projectile.timeLeft = TelegraphTicks + RiseTicks + HoldTicks + FadeTicks;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Projectile.localAI[0]);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Projectile.localAI[0] = reader.ReadSingle();
            // Network-created projectiles skip OnSpawn; restore their variant, dimensions and remaining lifetime here.
            Projectile.width = (int)(SpikeWidth * HeightScale);
            Projectile.height = (int)(SpikeHeight * HeightScale);
            Projectile.frame = (int)Projectile.ai[2] % VariantCount;
            Projectile.timeLeft = System.Math.Max(1, TelegraphTicks + RiseTicks + HoldTicks + FadeTicks - Timer);
        }

        public override bool? CanDamage()
        {
            return Erupted && !Fading;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            // Damage follows the exposed height; the rest of the full-size sprite is buried below the floor.
            int exposedHeight = (int)(Projectile.height * RiseProgress());
            Rectangle exposedHitbox = new Rectangle((int)Projectile.position.X,
                (int)Projectile.Bottom.Y - exposedHeight, Projectile.width, exposedHeight);
            return exposedHeight > 0 && exposedHitbox.Intersects(targetHitbox);
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            Projectile.localAI[0]++;
            bool transition = Timer == 1 || Timer == TelegraphTicks + 1
                || Timer == TelegraphTicks + RiseTicks + HoldTicks + 1;
            if (transition && Main.myPlayer == Projectile.owner)
            {
                Projectile.netUpdate = true;
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 floorAnchor = Projectile.Bottom;

            if (!Erupted)
            {
                float tellProgress = Timer / (float)System.Math.Max(1, TelegraphTicks);
                int tellCount = 1 + (int)(tellProgress * 2f);
                for (int i = 0; i < tellCount; i++)
                {
                    Vector2 position = floorAnchor + new Vector2(Main.rand.NextFloat(-24f, 24f), -4f);
                    Dust frost = Dust.NewDustPerfect(position, DustID.Frost,
                        new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), -1.5f), 45, default, 1.1f);
                    frost.noGravity = true;
                }

                Dust glint = Dust.NewDustPerfect(floorAnchor + new Vector2(Main.rand.NextFloat(-18f, 18f), -6f),
                    DustID.IceTorch, -Vector2.UnitY * 2f, 20, Color.White, 0.7f);
                glint.noGravity = true;
                return;
            }

            if (Timer == TelegraphTicks + 1)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item28 with
                {
                    Volume = 0.22f,
                    Pitch = 0.15f,
                    PitchVariance = 0.05f,
                    MaxInstances = 2
                }, floorAnchor);
                FrostBurst();
            }

            if (Fading)
            {
                SpawnWhiteFrost(3, 1, 1);
                Lighting.AddLight(Projectile.Center, new Vector3(0.15f, 0.3f, 0.45f) * FadeOpacity);
                return;
            }

            float exposedHeight = Projectile.height * RiseProgress();
            for (int i = 0; i < 2; i++)
            {
                Vector2 position = floorAnchor + new Vector2(Main.rand.NextFloat(-18f, 18f), -Main.rand.NextFloat(exposedHeight));
                int dustType = i == 0 ? DustID.Frost : DustID.IceTorch;
                Dust frost = Dust.NewDustPerfect(position, dustType, -Vector2.UnitY * 0.8f, 55, default, 1f);
                frost.noGravity = true;
            }

            Dust tipGlint = Dust.NewDustPerfect(floorAnchor - Vector2.UnitY * exposedHeight,
                DustID.IceTorch, Main.rand.NextVector2Circular(1f, 1f), 15, Color.White, 0.65f);
            tipGlint.noGravity = true;
            Lighting.AddLight(floorAnchor - Vector2.UnitY * exposedHeight * 0.5f, 0.15f, 0.3f, 0.45f);
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            target.AddBuff(BuffID.Frostburn, 2 * 60);
        }

        public override void OnKill(int timeLeft)
        {
            if (!Main.dedServ)
            {
                SpawnWhiteFrost(12, 6, 4);
            }
        }

        void SpawnWhiteFrost(int bodyCount, int sparkCount, int hazeCount)
        {
            // Dissolve the entire upright shard, rather than concentrating its exit particles at ground level.
            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 position = Projectile.position + new Vector2(Main.rand.NextFloat(Projectile.width),
                    Main.rand.NextFloat(Projectile.height));
                Dust snow = Dust.NewDustPerfect(position, DustID.Snow,
                    Main.rand.NextVector2Circular(1.4f, 0.7f) - Vector2.UnitY * 0.6f,
                    40, Color.White, Main.rand.NextFloat(0.85f, 1.25f));
                snow.noGravity = true;
            }

            for (int i = 0; i < sparkCount; i++)
            {
                Vector2 position = Projectile.position + new Vector2(Main.rand.NextFloat(Projectile.width),
                    Main.rand.NextFloat(Projectile.height));
                Dust glint = Dust.NewDustPerfect(position, DustID.GemDiamond,
                    Main.rand.NextVector2Circular(1.8f, 1.4f), 15, Color.White,
                    Main.rand.NextFloat(0.55f, 0.8f));
                glint.noGravity = true;
            }

            for (int i = 0; i < hazeCount; i++)
            {
                Vector2 position = Projectile.position + new Vector2(Main.rand.NextFloat(Projectile.width),
                    Main.rand.NextFloat(Projectile.height));
                Dust mist = Dust.NewDustPerfect(position, DustID.Cloud,
                    Main.rand.NextVector2Circular(0.6f, 0.4f) - Vector2.UnitY * 0.4f,
                    150, Color.White, Main.rand.NextFloat(0.55f, 0.7f));
                mist.noGravity = true;
                mist.noLight = true;
                mist.fadeIn = 1.3f;
            }
        }

        void FrostBurst()
        {
            Vector2 floorAnchor = Projectile.Bottom - Vector2.UnitY * 4f;
            for (int i = 0; i < 22; i++)
            {
                int dustType = i % 2 == 0 ? DustID.Frost : DustID.Ice;
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3f, 3f), Main.rand.NextFloat(-5f, -1f));
                Dust frost = Dust.NewDustPerfect(floorAnchor + Main.rand.NextVector2Circular(24f, 4f),
                    dustType, velocity, 45, default, Main.rand.NextFloat(0.95f, 1.5f));
                frost.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-4f, 4f), Main.rand.NextFloat(-7f, -2f));
                Dust spark = Dust.NewDustPerfect(floorAnchor, DustID.IceTorch, velocity, 15, Color.White,
                    Main.rand.NextFloat(0.5f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Dust mist = Dust.NewDustPerfect(floorAnchor + Main.rand.NextVector2Circular(24f, 4f), DustID.Cloud,
                    Main.rand.NextVector2Circular(1.2f, 0.7f) - Vector2.UnitY * 0.5f,
                    150, new Color(150, 200, 230), Main.rand.NextFloat(0.55f, 0.8f));
                mist.noGravity = true;
                mist.noLight = true;
                mist.fadeIn = 1.5f;
            }
        }

        float RiseProgress()
        {
            if (!Erupted)
            {
                return 0f;
            }

            return MathHelper.Min(1f, (Timer - TelegraphTicks) / (float)RiseTicks);
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs,
            List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float progress = RiseProgress();
            if (progress <= 0f)
            {
                return false;
            }

            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Rectangle frame = texture.Frame(1, VariantCount, 0, Projectile.frame);
            float scale = Projectile.height / (float)frame.Width;
            float buriedHeight = Projectile.height * (1f - progress);
            Vector2 root = Projectile.Bottom + Vector2.UnitY * buriedHeight - Main.screenPosition;
            Vector2 origin = new Vector2(0f, frame.Height / 2f);

            // Rise at full size, then hold this position while opacity falls; the shard never sinks back down.
            Main.EntitySpriteDraw(texture, root, frame, lightColor * FadeOpacity, -MathHelper.PiOver2, origin,
                scale, SpriteEffects.None, 0);
            return false;
        }
    }
}
