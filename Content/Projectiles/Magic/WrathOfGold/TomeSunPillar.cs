using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using WrathOfGoldItem = tsorcRevamp.Content.Items.Weapons.Magic.WrathOfGold;

namespace tsorcRevamp.Content.Projectiles.Magic.WrathOfGold
{
    // Sun Pillar: ground tell, then a capped column using the same beam atlas as the horizontal sweep.
    // ai[0] = telegraph duration, ai[1] = age; the 44x480 damage column retains its existing local immunity.
    class TomeSunPillar : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const int PillarWidth = 44;
        public const int PillarHeight = 480;
        const int StrikeTicks = 15;

        int TelegraphTicks => (int)Projectile.ai[0] > 0 ? (int)Projectile.ai[0] : 20;
        bool Striking => Projectile.ai[1] > TelegraphTicks;

        public override void SetDefaults()
        {
            Projectile.friendly = true;
            Projectile.width = PillarWidth;
            Projectile.height = PillarHeight;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = 15;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override bool? CanDamage()
        {
            return Striking;
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            Projectile.ai[1]++;
            Projectile.timeLeft = System.Math.Max(1, TelegraphTicks + StrikeTicks - (int)Projectile.ai[1] + 1);
            if (Main.myPlayer == Projectile.owner
                && (Projectile.ai[1] == 1f || Projectile.ai[1] == TelegraphTicks + 1f))
            {
                Projectile.netUpdate = true;
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 ground = Projectile.Bottom;
            if (!Striking)
            {
                float progress = Projectile.ai[1] / TelegraphTicks;
                WrathOfGoldVFX.Gather(ground - new Vector2(0f, 6f), MathHelper.Lerp(30f, 12f, progress),
                    2 + (int)(progress * 2f));
                return;
            }

            if (Projectile.ai[1] == TelegraphTicks + 1f)
            {
                SoundEngine.PlaySound(SoundID.Thunder with
                {
                    Volume = WrathOfGoldItem.CastSoundVolume,
                    Pitch = 0.4f
                }, ground);
                WrathOfGoldVFX.Burst(ground, -Vector2.UnitY);
            }

            for (int i = 0; i < 16; i++)
            {
                Vector2 position = new Vector2(Projectile.position.X + Main.rand.NextFloat(PillarWidth),
                    Projectile.position.Y + Main.rand.NextFloat(PillarHeight));
                Dust flame = Dust.NewDustPerfect(position, DustID.GoldFlame,
                    new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), Main.rand.NextFloat(-4f, -1f)),
                    50, default, Main.rand.NextFloat(1.1f, 1.6f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 6; i++)
            {
                Vector2 position = new Vector2(Projectile.Center.X + Main.rand.NextFloat(-6f, 6f),
                    Projectile.position.Y + Main.rand.NextFloat(PillarHeight));
                Dust core = Dust.NewDustPerfect(position, DustID.AncientLight, -Vector2.UnitY * 2f,
                    15, Color.LightGoldenrodYellow, 0.85f);
                core.noGravity = true;
            }

            for (int i = 0; i < 4; i++)
            {
                Vector2 position = new Vector2(Projectile.Center.X,
                    Projectile.position.Y + PillarHeight * (i + 0.5f) / 4f);
                Lighting.AddLight(position, 0.9f, 0.8f, 0.35f);
            }
        }

        public override void OnKill(int timeLeft)
        {
            WrathOfGoldVFX.Burst(Projectile.Bottom, -Vector2.UnitY);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (!Striking)
            {
                return false;
            }

            float opacity = MathHelper.Min(1f, Projectile.timeLeft / 5f);
            WrathOfGoldVFX.DrawBeam(Projectile.Bottom, Projectile.Top, PillarWidth, opacity);
            return false;
        }
    }
}
