using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using HolyGigas = tsorcRevamp.NPCs.Bosses.Gigas.Gigas;

namespace tsorcRevamp.Content.Projectiles.Enemy.Gigas
{
    // One invisible proxy covers both thrusts. Each machine uses the owner's visible pose.
    class GigasLanceHitbox : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            // Allow for the overhead reach from a raised arm, even above the high-knee frame.
            Projectile.width = 720;
            Projectile.height = 720;
            Projectile.hostile = true;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.hide = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 150;
        }

        public override bool ShouldUpdatePosition() => false;

        public override void AI()
        {
            NPC owner = Main.npc[(int)Projectile.ai[0]];
            Projectile.Center = owner.Center;
            if (!owner.active || owner.ModNPC is not HolyGigas gigas || !gigas.LanceOut)
            {
                Projectile.Kill();
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            NPC owner = Main.npc[(int)Projectile.ai[0]];
            if (!owner.active || owner.ModNPC is not HolyGigas gigas || !gigas.LanceOut)
            {
                return false;
            }

            HolyGigas.LancePose pose = gigas.CurrentLance;
            if (!pose.Live)
            {
                return false;
            }

            Vector2 hand = owner.Bottom + pose.Hand;
            Vector2 tip = owner.Bottom + pose.Tip;
            float collisionPoint = 0f;
            bool touches = Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                hand, tip, 20f, ref collisionPoint);
            return touches && Collision.CanHitLine(hand, 1, 1, targetHitbox.Center.ToVector2(), 1, 1);
        }
    }
}
