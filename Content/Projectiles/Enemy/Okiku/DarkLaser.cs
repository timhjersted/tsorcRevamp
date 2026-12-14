using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Okiku
{

    public class DarkLaser : GenericLaser
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(PoisonSmog));

        public override void SetDefaults()
        {
            Projectile.width = 10;
            Projectile.height = 10;
            Projectile.friendly = false;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.timeLeft = 999;

            LaserSize = 1.3f;
            LaserTexture = TransparentTextureHandler.TransparentTextureType.RedLaserTransparent;
            LaserTextureHead = new Rectangle(0, 0, 30, 24);
            LaserTextureBody = new Rectangle(0, 26, 30, 30);
            LaserTextureTail = new Rectangle(0, 58, 30, 24);
            LaserSound = SoundID.Item12 with { Volume = 0.5f };

            LaserDebuffs = new List<int>();
            DebuffTimers = new List<int>();

            CastLight = false;

            Additive = true;

            ProjectileSource = false;
            FollowHost = true;

            LaserName = "Dark Laser";
            TelegraphTime = 300;
            MaxCharge = 240;
            FiringDuration = 940;
            LaserLength = 10000;
            LaserColor = Color.Purple;
            TileCollide = false;
            CastLight = true;
            LaserDebuffs.Add(ModContent.BuffType<Buffs.Debuffs.DarkInferno>());
            DebuffTimers.Add(100);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            LaserShader ??= ModContent.Request<Effect>("tsorcRevamp/Effects/GenericLaserPixelated", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            return base.PreDraw(ref lightColor);
        }

        float rotationSpeed = 0.01f;
        public override void AI()
        {
            if (NPCs.Bosses.Attraidies.Attraidies.ActiveFinalBossIndex() < 0)
            {
                Projectile.Kill();
            }
            if (Projectile.ai[2] == 10)
            {
                Projectile.timeLeft = 9999;
                FiringDuration = 99999;
                Projectile.ai[2] -= 10;
                rotationSpeed = 0.006f;
            }
            Projectile.velocity = Projectile.velocity.RotatedBy(rotationSpeed);
            base.AI();
        }
    }
}
