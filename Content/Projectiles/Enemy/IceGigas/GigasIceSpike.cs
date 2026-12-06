using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.IceGigas
{
    ///<summary>
    ///Ice Gigas ground spike (Deerclops homage, reusing its vanilla spike texture). Spawned with its
    ///bottom on the ground; frost-patch telegraph for ai[0] ticks, then erupts over a few ticks and
    ///persists ~2s as damaging terrain before bursting into frost. ai[1] = height scale.
    ///ai[2] = frost travel beyond the sprite (default 32px; Glacial Slam uses 64px).
    ///Shared by Glacial Slam's marching waves, Rimefang Spikes and the Stampede's foot-trail.
    ///</summary>
    class GigasIceSpike : ModProjectile
    {
        public override string Texture => "Terraria/Images/Projectile_" + ProjectileID.DeerclopsIceSpike;

        const int RiseTicks = 6;
        const int HoldTicks = 110;
        //Vanilla's own draw code special-cases type 961 (see Main.DrawProj) and crops ONE frame out
        //of a 1x5 vertical strip — the sheet is 5 growth-stage frames, not a single tall image. We
        //were drawing the whole sheet as one sprite, which squashed it to 1/5 height: the "spike"
        //came out as a wide horizontal smear (reads as sideways) and warped unpredictably as the
        //rise/sink scale animated across all 5 overlapping frames at once.
        const int SheetFrames = 5;
        const int ArtFrame = 4; //tallest/most-detailed growth stage; our own RiseProgress handles the animation
        const float SlamSinkPixels = 16f; //Glacial Slam spikes rest 1 tile into solid ground behind tiles

        ///<summary>Set by the spawner on the server (Rimefang): the burst also puffs a short ring of frost breath. Only
        ///OnKill's server-side branch reads it, so it is never synced.</summary>
        internal bool BreathCloud;
        const int BreathCloudPuffs = 8;
        //Short-form breath puffs decay 0.978/tick over 80 ticks, so travel ≈ speed x 38: 0.7 → ~26px, and the 56x64px
        //breath shader around each puff makes the cloud read about two tiles out from the spike.
        const float BreathCloudSpeed = 0.7f;

        int TelegraphTicks => (int)Projectile.ai[0];
        float HeightScale => Projectile.ai[1] > 0f ? Projectile.ai[1] : 1f;
        bool IsSlamWave => Projectile.ai[2] >= 64f;
        int Timer => (int)Projectile.localAI[0];
        bool Erupted => Timer > TelegraphTicks;

        public override void SetDefaults()
        {
            Projectile.hostile = true;
            Projectile.width = 22;
            Projectile.height = 54;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300;
            // Required so DrawBehind runs and Glacial Slam spikes draw behind solid ground tiles.
            Projectile.hide = true;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            Vector2 center = Projectile.Center;
            Projectile.height = (int)(54 * HeightScale);
            Projectile.Center = center;
            Projectile.timeLeft = TelegraphTicks + RiseTicks + HoldTicks;
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            if (IsSlamWave)
            {
                behindNPCsAndTiles.Add(index);
            }
            else
            {
                behindNPCs.Add(index);
            }
        }

        public override bool? CanDamage()
        {
            return Erupted;
        }

        public override void AI()
        {
            // Match server-resized height on remote MP clients where OnSpawn does not run.
            int scaledHeight = (int)(54 * HeightScale);

            if (Projectile.height != scaledHeight)
            {
                Projectile.height = scaledHeight;
            }

            Projectile.velocity = Vector2.Zero;
            Projectile.localAI[0]++;

            if (Main.dedServ)
            {
                return;
            }

            float bottom = Projectile.position.Y + Projectile.height;
            float surfaceY = bottom;

            if (IsSlamWave)
            {
                surfaceY = bottom - SlamSinkPixels;
            }

            if (!Erupted)
            {
                //Frost patch simmering on the floor surface where it will erupt
                for (int i = 0; i < 2; i++)
                {
                    Vector2 pos = new Vector2(Projectile.position.X + Main.rand.NextFloat(Projectile.width), surfaceY - 8f);
                    int dust = Dust.NewDust(pos, 4, 4, DustID.Frost, 0f, -1f, 60, default, 1.1f);
                    Main.dust[dust].noGravity = true;
                }
                return;
            }
            if (Timer == TelegraphTicks + 1)
            {
                // Glacial Slam marches 44 spikes across both sides, so its eruptions stay quieter than
                // single-spike casts to avoid stacking into a rattle. Slam is the only caller passing 64px.
                float eruptVolume = 0.6f;

                if (IsSlamWave)
                {
                    eruptVolume = 0.2f;
                }

                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item27 with { Volume = eruptVolume, Pitch = -0.3f + Main.rand.NextFloat(-0.1f, 0.1f) }, Projectile.Center);
                for (int i = 0; i < 10; i++)
                {
                    int dust = Dust.NewDust(new Vector2(Projectile.position.X, surfaceY - 12f), Projectile.width, 12, DustID.Ice, Main.rand.NextFloat(-2f, 2f), Main.rand.NextFloat(-4f, -1f), 50, default, 1.2f);
                    Main.dust[dust].noGravity = true;
                }
            }
            //Held: occasional cold glints on the exposed above-ground section
            if (Main.rand.NextBool(6))
            {
                float exposedHeight = Math.Max(4f, surfaceY - Projectile.position.Y);
                Vector2 pos = new Vector2(Projectile.position.X + Main.rand.NextFloat(Projectile.width), surfaceY - Main.rand.NextFloat(exposedHeight * RiseProgress()));
                int glint = Dust.NewDust(pos, 4, 4, DustID.IceRod, 0f, 0f, 60, default, 0.8f); // dust-lint: ok
                Main.dust[glint].noGravity = true;
                Main.dust[glint].velocity *= 0.2f;
            }
            Lighting.AddLight(Projectile.Center, 0.2f, 0.35f, 0.5f);
        }

        float RiseProgress()
        {
            if (!Erupted)
            {
                return 0f;
            }
            return MathHelper.Min(1f, (Timer - TelegraphTicks) / (float)RiseTicks);
        }

        public override void OnKill(int timeLeft)
        {
            if (!Erupted || Main.netMode == NetmodeID.MultiplayerClient) return;
            float range = Projectile.ai[2] > 0f ? Projectile.ai[2] : 32f;
            Projectile.NewProjectile(Projectile.GetSource_Death(), Projectile.Center, Vector2.Zero,
                ModContent.ProjectileType<GigasFrostBurst>(), 0, 0f, Main.myPlayer,
                range, NPCs.Bosses.Gigas.IceGigas.FrostBuildupPerHit, HeightScale);

            //Harmless breath cloud (0 damage): the burst above already applies the frost buildup.
            if (BreathCloud)
            {
                for (int i = 0; i < BreathCloudPuffs; i++)
                {
                    float angle = MathHelper.TwoPi * i / BreathCloudPuffs;
                    Vector2 puffVelocity = angle.ToRotationVector2() * BreathCloudSpeed;
                    Projectile.NewProjectile(Projectile.GetSource_Death(), Projectile.Center, puffVelocity,
                        ModContent.ProjectileType<GigasFrostBreathPuff>(), 0, 0f, Main.myPlayer);
                }
            }
        }

        //Draw the vanilla Deerclops spike rising out of the ground (bottom-anchored, vertically clipped)
        public override bool PreDraw(ref Color lightColor)
        {
            float progress = RiseProgress();
            if (progress <= 0f)
            {
                return false;
            }
            Texture2D texture = TextureAssets.Projectile[ProjectileID.DeerclopsIceSpike].Value;
            int frameHeight = texture.Height / SheetFrames;
            // Reveal the bottom of the upright sprite; never squash/fold the full sprite.
            int visibleHeight = System.Math.Max(1, (int)(frameHeight * progress));
            Rectangle frame = new Rectangle(0, (ArtFrame + 1) * frameHeight - visibleHeight, texture.Width, visibleHeight);
            float texScaleY = Projectile.height / (float)frameHeight;
            float texScaleX = Projectile.width / (float)texture.Width * 1.4f;
            float anchorOffset = 2f;

            if (IsSlamWave)
            {
                anchorOffset = 0f;
            }

            Vector2 bottom = new Vector2(Projectile.Center.X, Projectile.position.Y + Projectile.height + anchorOffset) - Main.screenPosition;
            SpriteEffects flip = Projectile.whoAmI % 2 == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            Main.EntitySpriteDraw(texture, bottom, frame, lightColor, 0f, new Vector2(frame.Width / 2f, frame.Height), new Vector2(texScaleX, texScaleY), flip, 0);
            return false;
        }
    }
}
