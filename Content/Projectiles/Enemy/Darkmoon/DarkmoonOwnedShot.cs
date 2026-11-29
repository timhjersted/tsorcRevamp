using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Enemies.GhostFighter;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Projectiles.Enemy.Darkmoon
{
    public abstract class DarkmoonOwnedShot : ModProjectile
    {
        protected virtual int LiveTicks => 60;
        protected virtual Color MoteColor => Color.MediumPurple;
        public bool IsLive => Projectile.ai[2] <= 0 && Projectile.localAI[0] < LiveTicks;
        public bool OwnedBy(int npc, int serial) => Projectile.ai[0] == npc && Projectile.ai[1] == serial;
        public void BeginFade()
        {
            if (Projectile.ai[2] > 0) return;
            Projectile.ai[2] = 12; Projectile.timeLeft = 12; Projectile.netUpdate = true;
        }
        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 96; Projectile.hostile = true; Projectile.penetrate = 1;
            Projectile.tileCollide = false; Projectile.aiStyle = -1; Projectile.timeLeft = 72; Projectile.extraUpdates = 0;
            Projectile.DamageType = DamageClass.Magic;
        }
        public override bool? CanDamage() => IsLive;
        public override void AI()
        {
            Projectile.localAI[0]++;
            int owner = (int)Projectile.ai[0];
            if (Main.netMode != NetmodeID.MultiplayerClient && (owner < 0 || owner >= Main.maxNPCs || !Main.npc[owner].active
                || Main.npc[owner].ModNPC is not GhostOfTheDarkmoonKnight k || k.EncounterSerial != (int)Projectile.ai[1])) BeginFade();
            if (Projectile.localAI[0] >= LiveTicks && Projectile.ai[2] == 0) BeginFade();
            if (Projectile.ai[2] > 0) Projectile.velocity *= 0.85f;
            Projectile.rotation = Projectile.velocity.ToRotation();

            if (!Main.dedServ)
            {
                // Release snap on the first tick, at the muzzle: runs on every machine, unlike the server-only spawn.
                if (Projectile.localAI[0] == 1)
                {
                    DarkmoonVisuals.Motes(Projectile.Center, MoteColor, 14, 6f);
                    DarkmoonVisuals.Sparks(Projectile.Center, 8, 4f, 5f);
                }

                // Body: 3 motes/tick spread back along this tick's step (12-14 px/t -> ~4-5px gaps; was 1 per 3t,
                // ~40px gaps), plus a white glint every tick while live.
                const int bodyMotesPerTick = 3;
                for (int i = 0; i < bodyMotesPerTick; i++)
                {
                    float stepFraction = (i + Main.rand.NextFloat()) / bodyMotesPerTick;
                    DarkmoonVisuals.Motes(Projectile.Center - Projectile.velocity * stepFraction, MoteColor, 1, 3f);
                }

                if (IsLive)
                {
                    DarkmoonVisuals.Sparks(Projectile.Center, 1, 3f, 1.2f);
                }
            }
        }
        protected float Opacity => Projectile.ai[2] > 0 ? MathHelper.Clamp(Projectile.timeLeft / 12f, 0, 1) : 1;

        // Body 34 + 16 fast white sparks + 10 billowing moonlit haze.
        public override void OnKill(int timeLeft)
        {
            DarkmoonVisuals.Motes(Projectile.Center, MoteColor, 34, 10);
            DarkmoonVisuals.Sparks(Projectile.Center, 16, 6f, 7f);
            DarkmoonVisuals.Haze(Projectile.Center, 10, 10f);
        }
        protected bool SweptCircle(Rectangle box, float radius)
        {
            float point = 0;
            Vector2 from = Projectile.Center - Projectile.velocity;
            return Collision.CheckAABBvLineCollision(box.TopLeft(), box.Size(), from, Projectile.Center, radius * 2, ref point);
        }
    }
    public class DarkmoonShadowShot : DarkmoonOwnedShot
    {
        public override string Texture => "tsorcRevamp/Content/Projectiles/Enemy/ShadowShot";
        public override void SetStaticDefaults() => Main.projFrames[Type] = 6;
        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) => SweptCircle(targetHitbox, 6);
        public override bool PreDraw(ref Color lightColor) { DarkmoonVisuals.DrawHandOrb(Projectile.Center, Opacity, true); return false; }
        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        { target.AddBuff(BuffID.WitheredArmor, 300); target.AddBuff(ModContent.BuffType<BrokenSpirit>(), 300); }
    }
    /// <summary>
    /// Crescent Severance's blade wave: Artorias's sword-swipe shader (the AbyssSlash look) in turquoise with a white
    /// core. The swipe animation loops every SwipeCycleTicks; drawn smaller than Artorias's 94x110 so the visual
    /// stays close to this shot's 20x40 lens hitbox.
    /// </summary>
    public class DarkmoonCrescent : DarkmoonOwnedShot
    {
        const int SwipeCycleTicks = 16;
        static readonly Vector2 SwipeSize = new Vector2(64f, 76f);
        static readonly Color SwipeDark = new Color(4, 22, 34);
        static readonly Color SwipeMid = new Color(40, 210, 215);
        static readonly Color SwipeCore = Color.White;

        protected override Color MoteColor => Color.Turquoise;
        public override string Texture => "tsorcRevamp/Content/Projectiles/Melee/MLGSCrescent";
        public override void SetDefaults() { base.SetDefaults(); Projectile.tileCollide = true; }
        public override bool TileCollideStyle(ref int width, ref int height, ref bool fallThrough, ref Vector2 hitboxCenterFrac)
        {
            float c = System.Math.Abs((float)System.Math.Cos(Projectile.rotation));
            float s = System.Math.Abs((float)System.Math.Sin(Projectile.rotation));
            width = (int)(20 * c + 40 * s); height = (int)(20 * s + 40 * c);
            return true;
        }
        public override bool? Colliding(Rectangle projHitbox, Rectangle box)
        {
            for (int i = 0; i < 9; i++)
            {
                float angle = -MathHelper.PiOver2 + MathHelper.Pi * i / 8f;
                Vector2 offset = new Vector2(10f * (float)System.Math.Cos(angle), 20f * (float)System.Math.Sin(angle)).RotatedBy(Projectile.rotation);
                float point = 0;
                if (Collision.CheckAABBvLineCollision(box.TopLeft(), box.Size(), Projectile.Center + offset - Projectile.velocity, Projectile.Center + offset, 6, ref point)) return true;
            }
            return false;
        }
        public override bool PreDraw(ref Color lightColor)
        {
            float swipeProgress = Projectile.localAI[0] % SwipeCycleTicks / SwipeCycleTicks;
            Lighting.AddLight(Projectile.Center, new Vector3(0.2f, 0.8f, 0.85f) * Opacity);
            global::tsorcRevamp.Content.Projectiles.Enemy.ArtoriasVFX.DrawSwordSwipe(Projectile.Center, Projectile.rotation, SwipeSize,
                swipeProgress, 0.94f * Opacity, SwipeDark, SwipeMid, SwipeCore);
            return false;
        }
    }
}
