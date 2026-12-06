using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using System.Text.Json;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Fiends;
using tsorcRevamp.Content.Projectiles.Enemy.Triad;

namespace tsorcRevamp.Content.Projectiles.Enemy.Lich
{
    public abstract class LichHazard : ModProjectile
    {
        protected int Age;
        protected bool ownerExpired;
        protected virtual int ImpactDust => DustID.IchorTorch;
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(ProjectileID.Skull, "Projectile");

        public bool BelongsTo(NPC npc)
        {
            return (int)Projectile.ai[0] == npc.whoAmI && npc.ModNPC is EarthFiendLich lich && (int)Projectile.ai[1] == lich.EncounterSerial;
        }

        protected EarthFiendLich Owner
        {
            get
            {
                return ResolveOwner((int)Projectile.ai[0], (int)Projectile.ai[1]);
            }
        }

        internal static EarthFiendLich ResolveOwner(int slot, int encounter)
        {
            if (slot >= 0 && slot < Main.maxNPCs && Main.npc[slot].active
                && Main.npc[slot].ModNPC is EarthFiendLich lich && lich.EncounterSerial == encounter
                && !lich.EncounterEnding && lich.Action != EarthFiendLich.Move.Death)
            {
                return lich;
            }
            return null;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Age);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Age = reader.ReadInt32();
        }

        public override void SetDefaults()
        {
            Projectile.width = 20;
            Projectile.height = 20;
            Projectile.hostile = true;
            Projectile.tileCollide = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 195;
        }

        public override bool? CanDamage()
        {
            return !ownerExpired && Owner != null && Projectile.timeLeft > 15;
        }

        public override bool PreAI()
        {
            Age++;
            if (Owner == null)
            {
                // A late-join projectile can precede its owner's ExtraAI. It stays harmless while binding.
                if (Main.netMode == NetmodeID.MultiplayerClient && Age <= 30 && !ownerExpired)
                {
                    return false;
                }
                ownerExpired = true;
                Projectile.hostile = false;
                Projectile.damage = 0;
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, 15);
            }
            if (Main.netMode != NetmodeID.MultiplayerClient && Age % 30 == 0)
            {
                Projectile.netUpdate = true;
            }
            Projectile.Opacity = MathHelper.Clamp(Projectile.timeLeft / 15f, 0f, 1f);
            return true;
        }

        internal static void Burst(Vector2 center, int bodyType, float radius = 0f)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int index = 0; index < 30; index++)
            {
                Vector2 position = center + Main.rand.NextVector2Circular(radius, radius);
                Dust body = Dust.NewDustPerfect(position, bodyType, Main.rand.NextVector2Circular(6f, 6f), 45, default, 1.2f);
                body.noGravity = true;
            }
            for (int index = 0; index < 16; index++)
            {
                Dust spark = Dust.NewDustPerfect(center, DustID.AncientLight, Main.rand.NextVector2Circular(9f, 9f), 15, default, 0.7f);
                spark.noGravity = true;
            }
            for (int index = 0; index < 12; index++)
            {
                Dust haze = Dust.NewDustPerfect(center, DustID.Smoke, Main.rand.NextVector2Circular(2f, 2f), 150, new Color(105, 85, 110), 0.65f);
                haze.fadeIn = 1.5f;
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        internal static void TeleportCloud(Vector2 center, bool release)
        {
            if (Main.dedServ)
            {
                return;
            }
            int bodyCount = 20;
            int sparkCount = 8;
            int hazeCount = 6;
            if (release)
            {
                bodyCount = 120;
                sparkCount = 72;
                hazeCount = 40;
            }
            for (int index = 0; index < bodyCount; index++)
            {
                Vector2 offset = Main.rand.NextVector2Circular(58f, 104f);
                Vector2 velocity = -offset * 0.055f + new Vector2(0f, -0.8f);
                int dustType = DustID.ShadowbeamStaff;
                if (index % 3 == 0)
                {
                    dustType = DustID.IchorTorch;
                }
                if (release)
                {
                    velocity = offset.SafeNormalize(Vector2.UnitY) * Main.rand.NextFloat(4f, 11f) - new Vector2(0f, 1.5f);
                }
                Dust body = Dust.NewDustPerfect(center + offset, dustType, velocity, 35, default, Main.rand.NextFloat(0.95f, 1.45f));
                body.noGravity = true;
            }
            for (int index = 0; index < sparkCount; index++)
            {
                Vector2 offset = Main.rand.NextVector2Circular(66f, 112f);
                Vector2 velocity = -offset * 0.07f;
                if (release)
                {
                    velocity = Main.rand.NextVector2Circular(14f, 12f);
                }
                Dust spark = Dust.NewDustPerfect(center + offset, DustID.AncientLight, velocity, 15, new Color(230, 190, 245), Main.rand.NextFloat(0.6f, 0.9f));
                spark.noGravity = true;
            }
            for (int index = 0; index < hazeCount; index++)
            {
                Vector2 offset = Main.rand.NextVector2Circular(54f, 96f);
                Vector2 velocity = Main.rand.NextVector2Circular(1.6f, 1.6f);
                Dust haze = Dust.NewDustPerfect(center + offset, DustID.Smoke, velocity, 145, new Color(90, 45, 115), 0.65f);
                haze.fadeIn = 1.4f;
                haze.noGravity = true;
                haze.noLight = true;
            }
            Lighting.AddLight(center, new Vector3(0.7f, 0.35f, 0.9f));
        }

        protected void Trail(int dustType)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int index = 0; index < 3; index++)
            {
                Vector2 position = Projectile.Center - Projectile.velocity * ((index + Main.rand.NextFloat()) / 3f);
                Dust body = Dust.NewDustPerfect(position, dustType, -Projectile.velocity * 0.08f, 45, default, 1.1f);
                body.noGravity = true;
            }
            Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, -Projectile.velocity * 0.1f, 15, default, 0.65f);
            spark.noGravity = true;
        }

        public override void OnKill(int timeLeft)
        {
            Burst(Projectile.Center, ImpactDust);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.NPCHit3 with { Volume = 0.45f }, Projectile.Center);
            }
        }

        internal static void GoldPixelGrid(Effect effect, float length, float width)
        {
            float horizontal = Math.Max(2f, length / 2f);
            float vertical = Math.Max(2f, width);
            effect.Parameters["PixelGrid"].SetValue(new Vector4(horizontal, vertical, 1f / horizontal, 1f / vertical));
        }

        internal static void StaffFire(Vector2 butt, Vector2 head, Vector2 velocity, float strength)
        {
            if (Main.dedServ)
            {
                return;
            }
            int count = 2 + (int)(strength * 4f);
            for (int index = 0; index < count; index++)
            {
                Vector2 position = Vector2.Lerp(butt, head, Main.rand.NextFloat()) + Main.rand.NextVector2Circular(4f, 4f);
                int type = DustID.Torch;
                if (index % 2 == 0)
                {
                    type = DustID.OrangeTorch;
                }
                Dust body = Dust.NewDustPerfect(position, type, new Vector2(-velocity.X * 0.12f, -1.8f), 40, default, 1.2f);
                body.noGravity = true;
            }
            for (int index = 0; index < 4; index++)
            {
                Vector2 position = head - velocity * ((index + Main.rand.NextFloat()) / 4f);
                Dust wake = Dust.NewDustPerfect(position, DustID.Torch, new Vector2(-velocity.X * 0.16f, -2f), 40, default, 1.3f);
                wake.noGravity = true;
            }
            for (int index = 0; index < 2; index++)
            {
                Dust spark = Dust.NewDustPerfect(head + Main.rand.NextVector2Circular(10f, 10f), DustID.AncientLight,
                    Main.rand.NextVector2Circular(2.5f, 2.5f) - velocity * 0.12f, 15, new Color(255, 194, 72), 0.7f);
                spark.noGravity = true;
            }
            if (Main.GameUpdateCount % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(head, DustID.Smoke, new Vector2(-velocity.X * 0.08f, -0.7f), 145, new Color(105, 68, 53), 0.65f);
                haze.fadeIn = 1.4f;
                haze.noGravity = true;
                haze.noLight = true;
            }
            Lighting.AddLight(head, 1.1f * strength, 0.55f * strength, 0.12f * strength);
        }
    }

    public class LichIchorBolt : LichHazard
    {
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(ProjectileID.GoldenShowerHostile, "Projectile");

        public override void AI()
        {
            if (Projectile.ai[2] == (float)EarthFiendLich.Move.Rain)
            {
                Projectile.velocity.Y += 0.20f;
            }
            if (Projectile.ai[2] == 100f && Age <= 20)
            {
                Projectile.position -= Projectile.velocity;
                Projectile.Opacity *= Age / 20f;
            }
            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;
            Trail(DustID.IchorTorch);
        }

        public override bool? CanDamage()
        {
            if (Projectile.ai[2] == 100f && Age <= 20)
            {
                return false;
            }
            return base.CanDamage();
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Ichor, 300);
        }
    }

    public class LichFuneralSkull : LichHazard
    {
        protected override int ImpactDust => DustID.Shadowflame;
        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 3;
        }

        public override void AI()
        {
            Projectile.frame = Age / 6 % 3;
            int targetIndex = (int)Projectile.ai[2];
            if (targetIndex >= 0 && targetIndex < Main.maxPlayers && Age <= 24)
            {
                Player target = Main.player[targetIndex];
                if (target.active && !target.dead)
                {
                    Vector2 wanted = (target.Center - Projectile.Center).SafeNormalize(Vector2.UnitY) * 9f;
                    Projectile.velocity = Vector2.Lerp(Projectile.velocity, wanted, 0.06f);
                }
            }
            // The source skull faces right. Mirroring leftward travel also requires undoing its half-turn.
            Projectile.rotation = MathF.Atan2(Projectile.velocity.Y, Math.Abs(Projectile.velocity.X));
            if (Projectile.velocity.X < 0f)
            {
                Projectile.spriteDirection = -1;
                Projectile.rotation = -Projectile.rotation;
            }
            else
            {
                Projectile.spriteDirection = 1;
            }
            Trail(DustID.Shadowflame);
        }
    }

    // The legacy gold trail and collision are retained; ownership and delayed split formation are added here.
    internal sealed class LichIchorFragment : IchorFragment
    {
        int age;
        bool expired;
        EarthFiendLich Owner => LichHazard.ResolveOwner((int)Projectile.ai[0], (int)Projectile.ai[1]);

        public bool BelongsTo(NPC npc)
        {
            return (int)Projectile.ai[0] == npc.whoAmI && npc.ModNPC is EarthFiendLich lich && (int)Projectile.ai[1] == lich.EncounterSerial;
        }

        public override void SetDefaults()
        {
            Projectile.width = 20;
            Projectile.height = 20;
            Projectile.scale = 1.1f;
            Projectile.timeLeft = 240;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            trailWidth = 20;
            trailPointLimit = 50;
            trailCollision = true;
            NPCSource = false;
            trailYOffset = 50;
            trailMaxLength = 200;
            deathSpeed = 1f / 20f;
            if (!Main.dedServ)
            {
                customEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/LichIchorTrail", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(age);
            writer.Write(expired);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            age = reader.ReadInt32();
            expired = reader.ReadBoolean();
        }

        public override bool PreAI()
        {
            age++;
            if (Owner == null)
            {
                if (Main.netMode == NetmodeID.MultiplayerClient && age <= 30 && !expired)
                {
                    return false;
                }
                expired = true;
                Projectile.hostile = false;
                Projectile.damage = 0;
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, 20);
            }
            Projectile.Opacity = MathHelper.Clamp(age / 12f, 0f, 1f);
            if (!Main.dedServ)
            {
                for (int index = 0; index < 3; index++)
                {
                    Vector2 position = Projectile.Center - Projectile.velocity * (index / 3f);
                    Dust body = Dust.NewDustPerfect(position, DustID.IchorTorch, -Projectile.velocity * 0.08f, 45, default, 1.1f);
                    body.noGravity = true;
                }
                Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.AncientLight, -Projectile.velocity * 0.12f, 15, default, 0.7f);
                spark.noGravity = true;
            }
            return true;
        }

        public override bool ShouldUpdatePosition() => age > Projectile.ai[2];
        public override void SetEffectParameters(Effect effect)
        {
            base.SetEffectParameters(effect);
            LichHazard.GoldPixelGrid(effect, trailCurrentLength, trailWidth);
        }
        public override bool HostEntityValid() => base.HostEntityValid() && Owner != null;
        public override bool? CanDamage() => !expired && Owner != null && age > Math.Max(12f, Projectile.ai[2]) && Projectile.timeLeft > 60;

        public override void OnKill(int timeLeft)
        {
            LichHazard.Burst(Projectile.Center, DustID.IchorTorch);
            if (!Main.dedServ)
            {
                base.OnKill(timeLeft);
            }
        }
    }

    public sealed class LichShadowflame : LichHazard
    {
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(ProjectileID.Shadowflames, "Projectile");
        protected override int ImpactDust => DustID.Shadowflame;

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = Math.Max(1, Main.projFrames[ProjectileID.Shadowflames]);
        }

        public override void AI()
        {
            Projectile.frame = Age / 6 % Main.projFrames[Type];
            Projectile.rotation = Projectile.velocity.ToRotation();
            Trail(DustID.Shadowflame);
        }
    }

    public class LichStaffStrike : LichHazard
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 480;
            Projectile.height = 480;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 180;
        }

        public override void AI()
        {
            EarthFiendLich owner = Owner;
            if (owner != null)
            {
                Projectile.Center = owner.NPC.Center;
                if (owner.Action != EarthFiendLich.Move.Reaping && owner.Action != EarthFiendLich.Move.StaffDash && !owner.IsStaffSweep)
                {
                    Projectile.Kill();
                }
            }
        }

        public override bool? CanDamage()
        {
            EarthFiendLich owner = Owner;
            return owner != null && owner.StaffDamageActive;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            return Owner != null && Owner.StaffCollides(targetHitbox);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            // The weapon remains on the rig; this invisible collision proxy has no independent death.
        }
    }

    public class LichStoneCrest : LichHazard
    {
        protected override int ImpactDust => DustID.Stone;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/Chunk03";

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 64;
            Projectile.height = 32;
            Projectile.timeLeft = 63;
            Projectile.tileCollide = false;
        }

        public override void AI()
        {
            if (EarthFiendLich.TryFloor(Projectile.Center.X, Projectile.Bottom.Y - 24f, 64f, out Vector2 floor))
            {
                Projectile.Bottom = floor;
            }
            else
            {
                Projectile.hostile = false;
                Projectile.damage = 0;
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, 15);
                Projectile.velocity *= 0.8f;
            }
            Trail(DustID.Stone);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, new Rectangle(0, 26, 64, 32), lightColor * Projectile.Opacity, 0f, new Vector2(32f, 16f), 1f, SpriteEffects.None);
            return false;
        }
    }

    public class LichLandingPulse : LichHazard
    {
        protected override int ImpactDust => DustID.Stone;
        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 144;
            Projectile.height = 96;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 30;
        }

        public override void AI()
        {
            if (Age == 1)
            {
                Projectile.Center -= new Vector2(0f, 24f);
                Burst(Projectile.Center, DustID.Stone, 72f);
            }
            Trail(DustID.Stone);
        }

        public override bool? CanDamage()
        {
            return Owner != null && Age <= 12;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Vector2 nearest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
            return Vector2.DistanceSquared(nearest, Projectile.Center) <= 72f * 72f;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }

    public class LichCeilingCrag : LichHazard
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/CeilingCrag";
        float gravity;
        bool[] hitPlayers;

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            hitPlayers = new bool[Main.maxPlayers];
        }

        public override bool CanHitPlayer(Player target)
        {
            return hitPlayers == null || !hitPlayers[target.whoAmI];
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            // Hostile hit callbacks run on the victim's machine; remember that player's one hit per slab.
            hitPlayers ??= new bool[Main.maxPlayers];
            hitPlayers[target.whoAmI] = true;
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 288;
            Projectile.height = 134;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 200;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(gravity);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            gravity = reader.ReadSingle();
        }

        public override void AI()
        {
            if (Age == 1 && Owner != null)
            {
                float duration = Math.Max(24f, Projectile.ai[2]);
                gravity = 2f * Math.Max(0f, Owner.Mark.Y - Projectile.Bottom.Y) / (duration * (duration + 1f));
                Projectile.netUpdate = true;
            }
            Projectile.velocity.Y += gravity;
            if (Owner != null && Projectile.Bottom.Y >= Owner.Mark.Y)
            {
                Projectile.Kill();
            }
            Trail(DustID.Stone);
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            // The jagged source narrows downward; use its exported opaque runs, never the transparent corners.
            foreach (int[] run in LichStoneData.Collision(Mod))
            {
                Rectangle painted = new((int)Projectile.position.X + run[0], (int)Projectile.position.Y + run[1], run[2], 2);
                if (painted.Intersects(targetHitbox))
                {
                    return true;
                }
            }
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            Burst(Projectile.Center, DustID.Stone, 60f);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Shatter, Projectile.Center);
            }
            if (Main.netMode == NetmodeID.MultiplayerClient || ownerExpired || Owner == null)
            {
                return;
            }
            LichStoneData.Fragment[] fragments = LichStoneData.Fragments(Mod);
            for (int index = 0; index < fragments.Length; index++)
            {
                LichStoneData.Fragment piece = fragments[index];
                Vector2 position = Projectile.position + new Vector2(piece.AssemblyTopLeft[0] + piece.Width / 2f, piece.AssemblyTopLeft[1] + piece.Height / 2f);
                Vector2 velocity = new((index - 3.5f) * 0.8f, Main.rand.NextFloat(-6f, -2f));
                Projectile.NewProjectile(Projectile.GetSource_Death(), position, velocity, ModContent.ProjectileType<LichRockFragment>(), 0, 0f, Main.myPlayer, Projectile.ai[0], Projectile.ai[1], index);
            }
        }
    }

    public class LichRockFragment : LichHazard
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/Chunk01";

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.hostile = false;
            Projectile.timeLeft = 100;
        }

        public override bool? CanDamage()
        {
            return false;
        }

        public override void AI()
        {
            Projectile.velocity.Y += 0.25f;
            Projectile.rotation += Projectile.velocity.X * 0.025f;
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            Projectile.velocity = new Vector2(oldVelocity.X * 0.65f, -Math.Abs(oldVelocity.Y) * 0.25f);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            // Cosmetic debris has already faded to zero; do not replay eight spell impacts.
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int index = Math.Clamp((int)Projectile.ai[2], 0, 7);
            string path = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig)) + "/Chunk" + (index + 1).ToString("D2");
            Texture2D texture = ModContent.Request<Texture2D>(path).Value;
            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, null, lightColor * Projectile.Opacity, Projectile.rotation, texture.Size() / 2f, 1f, SpriteEffects.None);
            return false;
        }
    }

    // CPU metadata is shared by projectile collision, debris placement and the validation harness.
    internal static class LichStoneData
    {
        static int[][] collision;
        static Fragment[] fragments;
        public sealed class Fragment
        {
            public int[] AssemblyTopLeft { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
        }

        public sealed class Manifest
        {
            public Fragment[] Fragments { get; set; }
        }

        internal static int[][] Collision(Mod mod)
        {
            if (collision != null)
            {
                return collision;
            }
            string root = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig));
            string path = root.Substring(mod.Name.Length + 1) + "/CragCollision.json";
            collision = JsonSerializer.Deserialize<int[][]>(mod.GetFileBytes(path));
            return collision;
        }

        internal static Fragment[] Fragments(Mod mod)
        {
            if (fragments != null)
            {
                return fragments;
            }
            string root = UsefulFunctions.RefactorableFilepath(typeof(EarthFiendLichRig));
            string path = root.Substring(mod.Name.Length + 1) + "/Fragments.json";
            Manifest manifest = JsonSerializer.Deserialize<Manifest>(mod.GetFileBytes(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            fragments = manifest.Fragments;
            return fragments;
        }
    }

    public class LichIchorVessel : ModNPC
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(HomingStarStar));
        static int nextIdentity;
        int identity;
        bool spawnedTrail;
        public int Identity => identity;
        public bool ActiveEncounter => Owner != null && NPC.ai[3] < 180;

        public override void Unload()
        {
            nextIdentity = 0;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(identity);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            identity = reader.ReadInt32();
        }

        EarthFiendLich Owner
        {
            get
            {
                int index = (int)NPC.ai[0];
                if (index >= 0 && index < Main.maxNPCs && Main.npc[index].active
                    && Main.npc[index].ModNPC is EarthFiendLich lich && !lich.EncounterEnding
                    && lich.Action != EarthFiendLich.Move.Death && lich.EncounterSerial == (int)NPC.ai[1])
                {
                    return lich;
                }
                return null;
            }
        }

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = 1;
            NPCID.Sets.NPCBestiaryDrawModifiers modifiers = new() { Hide = true };
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, modifiers);
        }

        public override void SetDefaults()
        {
            NPC.width = 60;
            NPC.height = 60;
            NPC.lifeMax = 6;
            NPC.damage = 50;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.aiStyle = -1;
            NPC.HitSound = SoundID.NPCHit3;
            NPC.DeathSound = SoundID.NPCDeath6;
        }

        public override void FindFrame(int frameHeight)
        {
            NPC.frame.Y = 0;
        }

        public override void AI()
        {
            if (identity == 0 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                identity = ++nextIdentity;
                NPC.netUpdate = true;
            }
            Vector2 center = NPC.Center;
            int size = 60;
            if (NPC.ai[2] >= 2f)
            {
                size = 40;
            }
            NPC.width = size;
            NPC.height = size;
            NPC.Center = center;
            NPC.ai[3]++;
            int ownerIndex = (int)NPC.ai[0];
            bool valid = Owner != null;
            if (!valid && Main.netMode == NetmodeID.MultiplayerClient && NPC.ai[3] <= 30)
            {
                return;
            }
            if (!valid || NPC.ai[3] > 180)
            {
                NPC.damage = 0;
                NPC.Opacity = MathHelper.Clamp((200f - NPC.ai[3]) / 20f, 0f, 1f);
                if (!valid)
                {
                    NPC.ai[3] = Math.Max(NPC.ai[3], 181f);
                }
                if (NPC.ai[3] >= 200 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.active = false;
                }
                return;
            }
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC.target = Main.npc[ownerIndex].target;
                if (!spawnedTrail)
                {
                    spawnedTrail = true;
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), NPC.Center, NPC.velocity, ModContent.ProjectileType<LichIchorVesselTrail>(), 0, 0f,
                        Main.myPlayer, 0f, NPC.whoAmI, identity);
                }
                if ((int)NPC.ai[3] % 15 == 0)
                {
                    NPC.netUpdate = true;
                }
            }
            if (NPC.ai[3] > 24 && NPC.target >= 0 && NPC.target < Main.maxPlayers)
            {
                Player target = Main.player[NPC.target];
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Vector2 wanted = (target.Center - NPC.Center).SafeNormalize(Vector2.UnitY) * 12f;
                    NPC.velocity = Vector2.Lerp(NPC.velocity, wanted, 0.09f);
                }
            }
            else
            {
                NPC.velocity *= 0.95f;
            }
            if (!Main.dedServ)
            {
                for (int index = 0; index < 5; index++)
                {
                    Dust body = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(size / 3f, size / 3f), DustID.IchorTorch, -NPC.velocity * 0.1f, 45, default, 1.1f);
                    body.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(NPC.Center, DustID.AncientLight, Vector2.Zero, 15, default, 0.65f);
                glint.noGravity = true;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            // The original gold shader trail and dense motes supply the glob/missile body; no skull sprite overlays it.
            return false;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return Owner != null && NPC.ai[3] > 24 && NPC.ai[3] < 180;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Ichor, 300);
            if (Main.netMode == NetmodeID.MultiplayerClient && target.whoAmI == Main.myPlayer)
            {
                ModPacket packet = Mod.GetPacket();
                packet.Write(tsorcPacketID.ReportLichVesselHit);
                packet.Write((short)NPC.whoAmI);
                packet.Write((int)NPC.ai[1]);
                packet.Write(identity);
                packet.Send();
            }
            else if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC.ai[2] = -1f;
                NPC.StrikeInstantKill();
            }
        }

        public void ResolveContact(int playerIndex, int encounter, int vesselIdentity)
        {
            if (Main.netMode != NetmodeID.Server || Owner == null || encounter != (int)NPC.ai[1]
                || identity == 0 || vesselIdentity != identity
                || NPC.ai[2] < 0f || NPC.ai[3] <= 24 || NPC.ai[3] >= 180
                || playerIndex < 0 || playerIndex >= Main.maxPlayers)
            {
                return;
            }
            Player victim = Main.player[playerIndex];
            if (!victim.active || victim.dead || Vector2.DistanceSquared(victim.Center, NPC.Center) > 160f * 160f)
            {
                return;
            }
            // The victim reports its local hit; the server consumes the vessel once with latency tolerance.
            NPC.ai[2] = -1f;
            NPC.StrikeInstantKill();
        }

        public override void OnKill()
        {
            LichHazard.Burst(NPC.Center, DustID.IchorTorch);
            if (Main.netMode == NetmodeID.MultiplayerClient || Owner == null || NPC.ai[2] < 0f || NPC.ai[3] > 180)
            {
                return;
            }
            int count = 3;
            if (NPC.ai[2] >= 2)
            {
                count = 6;
            }
            for (int index = 0; index < count; index++)
            {
                Vector2 velocity = new Vector2(7f, 0f).RotatedBy(index * MathHelper.TwoPi / count);
                Projectile.NewProjectile(NPC.GetSource_Death(), NPC.Center, velocity, ModContent.ProjectileType<LichIchorFragment>(), 25, 0f, Main.myPlayer, NPC.ai[0], NPC.ai[1], 24f);
            }
        }
    }

    internal sealed class LichIchorVesselTrail : IchorTrail
    {
        public override void SetEffectParameters(Effect effect)
        {
            base.SetEffectParameters(effect);
            LichHazard.GoldPixelGrid(effect, trailCurrentLength, trailWidth);
        }
        public override void SetDefaults()
        {
            Projectile.width = 1;
            Projectile.height = 1;
            Projectile.damage = 0;
            Projectile.hostile = false;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 99999999;
            NPCSource = true;
            trailWidth = 50;
            trailPointLimit = 50;
            trailCollision = false;
            trailYOffset = 50;
            trailMaxLength = 200;
            deathSpeed = 1f / 20f;
            if (!Main.dedServ)
            {
                customEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/LichIchorTrail", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }
        }

        public override bool HostEntityValid()
        {
            int slot = (int)Projectile.ai[1];
            return base.HostEntityValid() && slot >= 0 && slot < Main.maxNPCs
                && Main.npc[slot].ModNPC is LichIchorVessel vessel && vessel.Identity == (int)Projectile.ai[2] && vessel.ActiveEncounter;
        }
    }
}
