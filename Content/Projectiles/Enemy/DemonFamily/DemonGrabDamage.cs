using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.Demons;

namespace tsorcRevamp.Content.Projectiles.Enemy.DemonFamily
{
    // Target-only bite/skewer beat. Capture was separately checked against real roll immunity; the scripted hold cannot be shielded.
    public sealed class DemonGrabDamage : ModProjectile
    {
        // Intentional invisible hit carrier: the posed hand/spear, blood and existing unblockable glow provide the picture.
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 32;
            Projectile.height = 48;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 6;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.alpha = 255;
        }

        public override void OnSpawn(IEntitySource source)
        {
            int victim = (int)Projectile.ai[1];
            int owner = (int)Projectile.ai[0];
            int facing = 1;
            if (owner >= 0 && owner < Main.maxNPCs)
            {
                facing = Main.npc[owner].direction;
            }

            if (victim >= 0 && victim < Main.maxPlayers)
            {
                DemonBase.SpawnGrabBlood(Main.player[victim].Center, facing);
            }
        }

        public override void AI()
        {
            int victim = (int)Projectile.ai[1];
            int owner = (int)Projectile.ai[0];
            bool valid = victim >= 0 && victim < Main.maxPlayers && Main.player[victim].active && !Main.player[victim].dead
                && owner >= 0 && owner < Main.maxNPCs && Main.npc[owner].active
                && Main.npc[owner].ModNPC is DemonBase demon && !demon.IsDying;
            if (!valid)
            {
                Projectile.Kill();
                return;
            }

            Projectile.Center = Main.player[victim].Center;
        }

        public override bool CanHitPlayer(Player target)
        {
            return target.whoAmI == (int)Projectile.ai[1];
        }

        public override void ModifyHitPlayer(Player target, ref Player.HurtModifiers modifiers)
        {
            // Correct only the integer rounding from ExpertDamage.Projectile: 150/4 rounds to 38, 125/4 to 31.
            // Normal/Expert/Master scaling and defense still run normally; these two nominal Expert hits retain the nominal 150/125 baseline.
            float nominal = Projectile.damage * 4f;
            if (nominal > 0f)
            {
                modifiers.SourceDamage *= Projectile.ai[2] / nominal;
            }

            modifiers.Knockback *= 0f;
            modifiers.ModifyHurtInfo += (ref Player.HurtInfo hit) =>
            {
                hit.Dodgeable = false;
            };
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo hit)
        {
            int owner = (int)Projectile.ai[0];
            if (owner >= 0 && owner < Main.maxNPCs && Main.npc[owner].ModNPC is AncientDemon)
            {
                DemonElement.ApplyHitDebuff(target, DemonTier.Ancient, 0, 0);
            }
        }
    }
}
