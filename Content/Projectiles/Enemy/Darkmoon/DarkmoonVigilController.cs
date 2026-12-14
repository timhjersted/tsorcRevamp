using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Enemies.GhostFighter;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.Content.Projectiles.Enemy.Darkmoon
{
    // A projectile, not the summoner, owns both moons. No owner-alive cleanup belongs here.
    public class DarkmoonVigilController : ModProjectile
    {
        public override string Texture => "Terraria/Images/Projectile_0";
        public const int SliverExpertDamage = 256, ExplosionExpertDamage = 360;

        // Moon hunt (before the crash): drift speed scales from HuntTopSpeed near the player up to HuntFarSpeed
        // when far away so a running player cannot outrun the moon before it reaches them at least once.
        const float HuntTopSpeed = 9.5f;
        const float HuntFarSpeed = 14.5f;
        const float HuntCommitDistance = 104f;
        const int HuntMaxTicks = 360;
        const int HuntStuckLimit = 15;
        const float TerminalMaxGlide = 200f;
        enum Stage : byte { Dormant, Pursuit, ChargeTell, Hunt, Terminal, Exploded, Finished, Fade }
        sealed class Moon
        {
            public Stage Stage;
            public Vector2 Position, Velocity, Aim = Vector2.UnitX, CrashPoint;
            public int Timer, Fans, SafeAfter, StuckTicks;
            public bool Locked, TerrainHold;
        }
        readonly Moon[] moons = { new Moon(), new Moon() };
        static int nextSerial;
        int clock, secondActivation = -1, reacquire;
        bool initialized, fading;
        public int Serial => (int)Projectile.ai[2];
        int Target => (int)Projectile.ai[0];
        bool Server => Main.netMode != NetmodeID.MultiplayerClient;
        public static int NewSerial() { nextSerial = (nextSerial + 1) & 0x7FFFFF; return nextSerial == 0 ? ++nextSerial : nextSerial; }
        public static DarkmoonVigilController Find(int serial)
        {
            if (serial == 0) return null;
            for (int i = 0; i < Main.maxProjectiles; i++)
                if (Main.projectile[i].active && Main.projectile[i].ModProjectile is DarkmoonVigilController c && c.Serial == serial) return c;
            return null;
        }
        static bool Clear(Vector2 center) => center.X > 64 && center.Y > 64 && center.X < Main.maxTilesX * 16 - 64 && center.Y < Main.maxTilesY * 16 - 64
            && !Collision.SolidCollision(center - new Vector2(56), 112, 112);
        public static bool CanForm(Vector2 anchor) => Clear(anchor + new Vector2(-80, -88)) && Clear(anchor + new Vector2(80, -88));
        GhostOfTheDarkmoonKnight Owner
        {
            get
            {
                int index = (int)Projectile.ai[1];
                return index >= 0 && index < Main.maxNPCs && Main.npc[index].active
                    && Main.npc[index].ModNPC is GhostOfTheDarkmoonKnight knight && knight.EncounterSerial == Serial ? knight : null;
            }
        }
        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 2;
            Projectile.aiStyle = -1;
            Projectile.timeLeft = 3600;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.netImportant = true;
            Projectile.extraUpdates = 0;
        }
        public override bool? CanDamage() => false;
        public override bool ShouldUpdatePosition() => false;
        public override void AI()
        {
            if (!initialized)
            {
                if (!Server) return;
                initialized = true;
                for (int i = 0; i < 2; i++) moons[i].Position = Projectile.Center + new Vector2(i == 0 ? -80 : 80, -88);
                moons[0].Stage = Stage.Pursuit;
                Projectile.netUpdate = true;
            }
            clock++;
            EmitMoonDust();
            if (!Server)
            {
                foreach (Moon m in moons)
                {
                    m.Timer++;
                    if (m.Stage == Stage.Terminal && m.Timer >= 18) m.Position = m.CrashPoint;
                    else m.Position += m.Velocity;
                }
                Projectile.Center = moons[1].Stage >= Stage.Pursuit && moons[1].Stage <= Stage.Terminal ? moons[1].Position : moons[0].Position;
                return;
            }
            bool valid = Target >= 0 && Target < Main.maxPlayers && Main.player[Target].active && !Main.player[Target].dead;
            if (!valid && !fading)
            {
                foreach (Moon m in moons) m.Velocity = Vector2.Zero;
                if (++reacquire >= 30)
                {
                    int best = -1; float distance = 1600 * 1600;
                    for (int i = 0; i < Main.maxPlayers; i++) if (Main.player[i].active && !Main.player[i].dead)
                    { float d = Vector2.DistanceSquared(moons[0].Position, Main.player[i].Center); if (d < distance) { best = i; distance = d; } }
                    if (best >= 0) { Projectile.ai[0] = best; reacquire = 0; Projectile.netUpdate = true; }
                    else { fading = true; foreach (Moon m in moons) { m.Stage = Stage.Fade; m.Timer = 0; } Projectile.netUpdate = true; }
                }
                return;
            }
            if (secondActivation >= 0 && clock >= secondActivation && moons[1].Stage == Stage.Dormant)
            { moons[1].Stage = Stage.Pursuit; moons[1].Timer = 0; Projectile.netUpdate = true; }
            for (int i = 0; i < 2; i++) Advance(moons[i], i);
            Projectile.Center = moons[1].Stage >= Stage.Pursuit && moons[1].Stage <= Stage.Terminal ? moons[1].Position : moons[0].Position;
            if (clock % 10 == 0) Projectile.netUpdate = true;
            if (moons[0].Stage == Stage.Finished && moons[1].Stage == Stage.Finished) Projectile.Kill();
        }
        void Trace(string kind, Moon m)
        {
            if (Server && ModContent.GetInstance<tsorcRevampConfig>().DebugMode)
                Mod.Logger.Info("DARKMOON_VIGIL " + System.Text.Json.JsonSerializer.Serialize(new {
                    kind, serial = Serial, clock, moon = Array.IndexOf(moons, m),
                    stage = m.Stage.ToString(), age = m.Timer, fans = m.Fans,
                    x = m.Position.X, y = m.Position.Y, secondActivation }));
        }
        void Change(Moon m, Stage stage)
        {
            m.Stage = stage;
            m.Timer = 0;
            m.StuckTicks = 0;
            m.Locked = false;
            Trace("transition", m);
            Projectile.netUpdate = true;
        }
        void Advance(Moon m, int slot)
        {
            if (m.Stage == Stage.Dormant || m.Stage == Stage.Finished) { m.Velocity = Vector2.Zero; return; }
            m.Timer++;
            if (m.Stage == Stage.Fade) { if (m.Timer >= 20) Change(m, Stage.Finished); return; }
            if (m.Stage == Stage.Exploded) { if (m.Timer >= 60) Change(m, Stage.Finished); return; }
            Player target = Main.player[Target];
            if (m.Stage == Stage.Pursuit)
            {
                int release = 30 + m.Fans * 90;
                if (m.Fans < 4 && m.Timer >= release - 18)
                {
                    m.Velocity = Vector2.Zero;
                    if (!m.Locked)
                    { m.Aim = (target.Center - m.Position).SafeNormalize(Vector2.UnitX); m.Locked = true; Projectile.netUpdate = true; }
                    if (m.Timer >= release)
                    { FireFan(m); m.Fans++; m.Locked = false; Trace("transition", m); Projectile.netUpdate = true; }
                }
                else
                {
                    Vector2 hover = target.Center + new Vector2(slot == 0 ? -120 : 120, -96);
                    float hoverDistance = Vector2.Distance(hover, m.Position);
                    float desiredSpeed = Math.Min(4.5f, hoverDistance * 0.03f);
                    Vector2 desired = (hover - m.Position).SafeNormalize(Vector2.Zero) * desiredSpeed;
                    m.Velocity = Approach(m.Velocity, desired, 0.08f);
                    Vector2 allowed = Collision.TileCollision(m.Position - new Vector2(56), m.Velocity, 112, 112);
                    m.Position += allowed;
                    m.Velocity = allowed;
                }
                if (m.Timer >= 340)
                {
                    m.Velocity = Vector2.Zero;
                    Change(m, Stage.ChargeTell);
                }
            }
            else if (m.Stage == Stage.ChargeTell)
            {
                m.Velocity = Vector2.Zero;
                var owner = Owner;
                if (owner != null && owner.MeleeDangerRemaining > 0) m.SafeAfter = Math.Max(m.SafeAfter, clock + owner.MeleeDangerRemaining + 30);
                if (m.Timer >= 40 && clock >= m.SafeAfter) Change(m, Stage.Hunt);
            }
            else if (m.Stage == Stage.Hunt)
            {
                Vector2 lead = target.velocity * 8f;
                if (lead.Length() > 64f)
                {
                    lead = lead.SafeNormalize(Vector2.Zero) * 64f;
                }

                Vector2 delta = target.Center + lead - m.Position;
                float distanceToPlayer = Vector2.Distance(m.Position, target.Center);

                // Scale top speed up when far from the player (HuntTopSpeed -> HuntFarSpeed over 120..420px) so a
                // running player cannot outrun the moon before it reaches them. Tighten turn rate as it closes.
                float farFactor = MathHelper.Clamp((distanceToPlayer - 120f) / 300f, 0f, 1f);
                float targetTopSpeed = MathHelper.Lerp(HuntTopSpeed, HuntFarSpeed, farFactor);
                float ramp = MathHelper.Clamp(m.Timer / 35f, 0f, 1f);
                float speed = MathHelper.Lerp(2.5f, targetTopSpeed, ramp);
                float closeness = 1f - MathHelper.Clamp(distanceToPlayer / 300f, 0f, 1f);
                float turnRate = MathHelper.Lerp(0.08f, 0.22f, closeness);
                float heading = m.Velocity.LengthSquared() > 0.01f ? m.Velocity.ToRotation() : delta.ToRotation();
                float desired = delta.ToRotation();
                heading += MathHelper.Clamp(MathHelper.WrapAngle(desired - heading), -turnRate, turnRate);
                m.Velocity = heading.ToRotationVector2() * speed;

                // Slide along floors/ceilings instead of detonating on the first tile graze (the 112x112 box touches
                // the floor 35px above a grounded player's center). Only stop early if genuinely pinned by terrain.
                Vector2 allowed = Collision.TileCollision(m.Position - new Vector2(56), m.Velocity, 112, 112);
                m.Position += allowed;
                if (allowed.LengthSquared() < 0.25f)
                {
                    m.StuckTicks++;
                    if (m.StuckTicks >= HuntStuckLimit)
                    {
                        BeginTerminal(m, m.Position, true);
                        return;
                    }
                }
                else
                {
                    m.StuckTicks = 0;
                }

                // Commit once it actually reaches the player (measured to target.Center, not lead) or after HuntMaxTicks.
                bool closeEnough = m.Timer >= 24 && distanceToPlayer <= HuntCommitDistance;
                if (closeEnough || m.Timer >= HuntMaxTicks)
                {
                    Vector2 toPlayer = target.Center - m.Position;
                    float glideDistance = Math.Min(TerminalMaxGlide, toPlayer.Length());
                    BeginTerminal(m, m.Position + toPlayer.SafeNormalize(Vector2.UnitX) * glideDistance, false);
                }
            }
            else if (m.Stage == Stage.Terminal)
            {
                if (!m.TerrainHold)
                {
                    Vector2 allowed = Collision.TileCollision(m.Position - new Vector2(56), m.Velocity, 112, 112);
                    m.Position += allowed;
                }

                if (m.Timer >= 18)
                {
                    Explode(m, slot);
                }
            }
        }
        /// <summary>
        /// Client dust for both moons, from the synced stage/timer (no gameplay state). The moons themselves are the
        /// DarkmoonMoonlight shader; this adds the particle layers around them per stage. Moon body radius ~56px.
        /// </summary>
        void EmitMoonDust()
        {
            if (Main.dedServ)
            {
                return;
            }

            foreach (Moon m in moons)
            {
                switch (m.Stage)
                {
                    case Stage.Dormant:
                        // Waiting moon: a faint rim shimmer every 3rd tick (ambient, not a tell).
                        if (clock % 3 == 0)
                        {
                            Vector2 rim = m.Position + Main.rand.NextVector2CircularEdge(56f, 56f);
                            DarkmoonVisuals.Motes(rim, Color.LightBlue, 1, 2f); // dust-lint: ok - dormant ambient
                        }
                        break;

                    case Stage.Pursuit:
                    {
                        // Hovering moon: 2 rim motes/tick drifting outward, so it reads as a light source, not a decal.
                        for (int i = 0; i < 2; i++)
                        {
                            Vector2 rim = m.Position + Main.rand.NextVector2CircularEdge(54f, 54f);
                            DarkmoonVisuals.Motes(rim, Color.LightBlue, 1, 3f);
                        }
                        break;
                    }

                    case Stage.ChargeTell:
                    {
                        // Charge: light pulled in from a 110px ring, ramping 2 -> 4 motes/tick over 40t, white glints on the body.
                        int chargeCount = 2 + Math.Min(2, m.Timer / 20);
                        for (int i = 0; i < chargeCount; i++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(110f, 110f);
                            Dust charge = Dust.NewDustPerfect(m.Position + offset, DustID.AncientLight, -offset * 0.08f,
                                30, Color.LightBlue, Main.rand.NextFloat(0.95f, 1.35f));
                            charge.noGravity = true;
                        }

                        DarkmoonVisuals.Sparks(m.Position, 1, 30f, 1.5f);
                        break;
                    }

                    case Stage.Hunt:
                    {
                        // Hunting moon (up to 14.5 px/t): 3 motes/tick spread back along the step from the trailing rim,
                        // a glint every tick, and moonlit haze every 2nd tick.
                        Vector2 trailing = m.Position - m.Velocity.SafeNormalize(Vector2.Zero) * 40f;
                        for (int i = 0; i < 3; i++)
                        {
                            float stepFraction = (i + Main.rand.NextFloat()) / 3f;
                            DarkmoonVisuals.Motes(trailing - m.Velocity * stepFraction, Color.LightBlue, 1, 26f);
                        }

                        DarkmoonVisuals.Sparks(m.Position, 1, 40f, 1.5f);
                        if (clock % 2 == 0)
                        {
                            DarkmoonVisuals.Haze(trailing, 1, 20f);
                        }
                        break;
                    }

                    case Stage.Terminal:
                    {
                        // Crash tell: 3 motes/tick converging on the marked crash point alongside the warning disc.
                        for (int i = 0; i < 3; i++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(90f, 90f);
                            Dust warn = Dust.NewDustPerfect(m.CrashPoint + offset, DustID.AncientLight, -offset * 0.07f,
                                30, Color.LightBlue, Main.rand.NextFloat(0.95f, 1.3f));
                            warn.noGravity = true;
                        }
                        break;
                    }

                    case Stage.Fade:
                        // Dismissed moon dissolves on its first fade tick instead of just losing opacity.
                        if (m.Timer == 1)
                        {
                            DarkmoonVisuals.Motes(m.Position, Color.LightBlue, 28, 40f);
                            DarkmoonVisuals.Sparks(m.Position, 14, 30f, 4f);
                            DarkmoonVisuals.Haze(m.Position, 14, 40f);
                        }
                        break;
                }
            }
        }

        void BeginTerminal(Moon m, Vector2 point, bool terrain)
        {
            Change(m, Stage.Terminal); m.TerrainHold = terrain; m.CrashPoint = point;
            m.Velocity = terrain ? Vector2.Zero : (point - m.Position) / 18f;
        }
        void FireFan(Moon m)
        {
            Trace("fan-release", m);
            for (int i = -1; i <= 1; i++)
            {
                Vector2 direction = m.Aim.RotatedBy(MathHelper.ToRadians(24) * i);
                Vector2 origin = m.Position + direction * 56f;
                if (Collision.SolidCollision(origin - new Vector2(6), 12, 12) || !Collision.CanHitLine(origin, 1, 1, origin + direction * 32, 1, 1)) continue;
                Projectile.NewProjectile(Projectile.GetSource_FromAI(), origin, direction * 16f,
                    ModContent.ProjectileType<DarkmoonSliver>(), ExpertDamage.Projectile(SliverExpertDamage), 4f, Projectile.owner, 0, Serial);
            }
        }
        void Explode(Moon m, int slot)
        {
            Vector2 arrival = m.Velocity.SafeNormalize(Vector2.UnitY);
            m.Velocity = Vector2.Zero;
            Projectile.NewProjectile(Projectile.GetSource_FromAI(), m.Position, Vector2.Zero, ModContent.ProjectileType<DarkmoonExplosion>(),
                ExpertDamage.Projectile(ExplosionExpertDamage), 6, Projectile.owner, 0, Serial, arrival.ToRotation());
            Change(m, Stage.Exploded);
            if (slot == 0) secondActivation = clock + 60 + 300;
            Trace("explosion", m);
        }
        static Vector2 Approach(Vector2 value, Vector2 target, float amount)
        { Vector2 delta = target - value; return delta.Length() <= amount ? target : value + delta.SafeNormalize(Vector2.Zero) * amount; }
        public bool QuietFor(int ticks)
        {
            if (!initialized || fading) return false;
            if (moons[0].Stage == Stage.Finished && moons[1].Stage == Stage.Dormant)
                return secondActivation - clock >= ticks;
            return false;
        }
        public bool CanMeleeStart(int tell, int live)
        {
            if (!initialized || fading) return true;
            foreach (Moon m in moons)
            {
                if (m.Stage == Stage.ChargeTell || m.Stage == Stage.Hunt || m.Stage == Stage.Terminal) return false;
                if (m.Stage == Stage.Exploded && m.Timer < 51) return false; // damage ends21 +30t fresh-roll budget
                if (m.Stage != Stage.Pursuit) continue;
                if (Target < 0 || Target >= Main.maxPlayers) return false;
                float flight = Vector2.Distance(m.Position, Main.player[Target].Center) / 16f;
                for (int f = 0; f < 4; f++)
                {
                    float arrival = 30 + f * 90 - m.Timer + flight;
                    if (arrival + 4 + 30 >= tell && arrival - 4 - 30 <= tell + live) return false;
                }
            }
            return true;
        }
        /// <summary>
        /// Clients, from PreDraw: the 24 ticks before a fan fires. Each of the three aim lines is a glowing ray of
        /// moonlight out to 640px (dim while still tracking, bright and pulsing once locked), and at the rim a light
        /// shard grows from a short dim spark into the full shard the shot leaves with. Same aim as FireFan.
        /// </summary>
        void DrawFanTelegraph(Moon m)
        {
            int release = 30 + m.Fans * 90;
            int left = release - m.Timer;
            if (left > 24 || left < 0)
            {
                return;
            }

            Vector2 aim = m.Aim;
            if (!m.Locked && Target >= 0 && Target < Main.maxPlayers)
            {
                aim = (Main.player[Target].Center - m.Position).SafeNormalize(Vector2.UnitX);
            }

            float forming = MathHelper.Clamp((24 - left) / 24f, 0.1f, 1f);

            // Ray brightness: 0.45 while tracking; once locked 0.7 plus a 0.15 pulse (5-tick period) so the commit reads.
            float rayOpacity = 0.45f;
            float rayWidth = 16f;
            if (m.Locked)
            {
                float pulse = 0.5f + 0.5f * (float)Math.Sin(m.Timer * MathHelper.TwoPi / 5f);
                rayOpacity = 0.7f + 0.15f * pulse;
                rayWidth = 24f;
            }

            for (int j = -1; j <= 1; j++)
            {
                Vector2 direction = aim.RotatedBy(MathHelper.ToRadians(24) * j);
                Vector2 origin = m.Position + direction * 56;
                Vector2 rayCenter = origin + direction * (RayLength * 0.5f);
                DarkmoonVisuals.DrawLight("DarkmoonRay", rayCenter, direction.ToRotation(), new Vector2(RayLength, rayWidth), rayOpacity * forming);

                Vector2 head = origin + direction * (12f + 40f * forming);
                DarkmoonVisuals.DrawShard(head, direction, 60f + 130f * forming, 20f + 24f * forming, forming * 0.85f);
            }
        }

        const float RayLength = 640f;

        public override bool PreDraw(ref Color lightColor)
        {
            if (!initialized) return false;
            for (int i = 0; i < 2; i++)
            {
                Moon m = moons[i];
                if (m.Stage == Stage.Exploded || m.Stage == Stage.Finished) continue;
                float opacity = m.Stage == Stage.Dormant ? 0.4f : m.Stage == Stage.Fade ? MathHelper.Clamp(1 - m.Timer / 20f, 0, 1) : 1f;
                float charge = m.Stage >= Stage.ChargeTell && m.Stage <= Stage.Terminal ? 1f : 0f;
                DarkmoonVisuals.DrawMoon(m.Position, 1f, opacity, charge, i);
                if (m.Stage == Stage.Pursuit && m.Fans < 4)
                {
                    DrawFanTelegraph(m);
                }
                if (m.Stage == Stage.Terminal) DarkmoonVisuals.DrawWarning(m.CrashPoint, MathHelper.Clamp(m.Timer / 18f, 0, 1));
            }
            return false;
        }
        public override void SendExtraAI(BinaryWriter w)
        {
            w.Write(initialized); w.Write(clock); w.Write(secondActivation); w.Write(fading); w.Write(reacquire);
            foreach (Moon m in moons)
            {
                w.Write((byte)m.Stage); w.Write(m.Timer); w.Write(m.Fans); w.Write(m.SafeAfter); w.Write(m.Locked); w.Write(m.TerrainHold);
                Write(w, m.Position); Write(w, m.Velocity); Write(w, m.Aim); Write(w, m.CrashPoint);
            }
        }
        public override void ReceiveExtraAI(BinaryReader r)
        {
            initialized = r.ReadBoolean(); clock = r.ReadInt32(); secondActivation = r.ReadInt32(); fading = r.ReadBoolean(); reacquire = r.ReadInt32();
            foreach (Moon m in moons)
            {
                m.Stage = (Stage)r.ReadByte(); m.Timer = r.ReadInt32(); m.Fans = r.ReadInt32(); m.SafeAfter = r.ReadInt32(); m.Locked = r.ReadBoolean(); m.TerrainHold = r.ReadBoolean();
                m.Position = Read(r); m.Velocity = Read(r); m.Aim = Read(r); m.CrashPoint = Read(r);
            }
        }
        static void Write(BinaryWriter w, Vector2 v) { w.Write(v.X); w.Write(v.Y); }
        static Vector2 Read(BinaryReader r) => new Vector2(r.ReadSingle(), r.ReadSingle());
    }
}
