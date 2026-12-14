using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    ///<summary>
    ///Gigas slam shockwave: a golden wave that crawls along the ground away from the impact point.
    ///Invisible projectile sold entirely by dust geysers. ai[0] = direction (-1/1), ai[1] = arming delay
    ///in ticks — the landing dust ring telegraphs the radius first, then the damaging wave follows it.
    ///Hugs the terrain (steps up/down small ledges); dies against walls taller than 3 tiles.
    ///</summary>
    class GigasShockwave : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        const float WaveSpeed = 7f;
        const int WaveTravelTicks = 32; //~14 tiles of travel after arming

        int Direction => (int)Projectile.ai[0] >= 0 ? 1 : -1;
        int ArmDelay => (int)Projectile.ai[1];
        bool Armed => Projectile.localAI[0] > ArmDelay;

        public override void SetDefaults()
        {
            Projectile.hostile = true;
            Projectile.width = 30;
            Projectile.height = 42;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.aiStyle = 0;
            Projectile.timeLeft = 300; //real lifetime set on spawn from the arm delay
            Projectile.light = 0.4f;
        }

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            Projectile.timeLeft = ArmDelay + WaveTravelTicks;
        }

        public override bool? CanDamage()
        {
            return Armed;
        }

        public override void AI()
        {
            Projectile.localAI[0]++;
            Projectile.velocity = Vector2.Zero;

            if (!Armed)
            {
                //Simmer in place while the landing dust ring telegraphs the radius
                if (!Main.dedServ && Main.rand.NextBool(2))
                {
                    GigasSolarMote.Emit(Projectile.Bottom, Projectile.height, 1);
                }
                return;
            }

            //Sweep outward, snapping to the ground surface
            Projectile.position.X += Direction * WaveSpeed;
            if (!SnapToGround())
            {
                Projectile.Kill();
                return;
            }

            if (!Main.dedServ)
            {
                GigasSolarMote.Emit(Projectile.Bottom, Projectile.height, 4);
                Lighting.AddLight(Projectile.Center, 0.7f, 0.6f, 0.2f);
            }
        }

        ///<summary>Aligns the projectile bottom with the ground below/above; false = blocked by a tall wall or open pit.</summary>
        bool SnapToGround()
        {
            int tileX = (int)((Projectile.Center.X + Direction * Projectile.width / 2f) / 16f);
            int tileY = (int)((Projectile.position.Y + Projectile.height - 8f) / 16f);
            if (tileX < 5 || tileX > Main.maxTilesX - 5 || tileY < 5 || tileY > Main.maxTilesY - 10)
            {
                return false;
            }

            //Climb: if the row at our feet is solid, look up to 3 tiles for open air
            int climb = 0;
            while (IsSolid(tileX, tileY) && climb <= 3)
            {
                tileY--;
                climb++;
            }
            if (climb > 3)
            {
                return false; //wall taller than the wave
            }
            //Descend: find the first solid tile below (up to 5 tiles; farther = pit, stop)
            int drop = 0;
            while (!IsSolid(tileX, tileY + 1) && drop <= 5)
            {
                tileY++;
                drop++;
            }
            if (drop > 5)
            {
                return false;
            }
            Projectile.position.Y = (tileY + 1) * 16f - Projectile.height;
            return true;
        }

        static bool IsSolid(int x, int y)
        {
            Tile tile = Main.tile[x, y];
            return tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType];
        }
    }
}
