using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Nahdir;
using tsorcRevamp.Utilities;
using tsorcRevamp.Content.Projectiles.Enemy.Triad;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;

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
            return (int)Projectile.ai[0] == npc.whoAmI && npc.ModNPC is Nahdir lich && (int)Projectile.ai[1] == lich.EncounterSerial;
        }

        protected Nahdir Owner
        {
            get
            {
                return ResolveOwner((int)Projectile.ai[0], (int)Projectile.ai[1]);
            }
        }

        internal static Nahdir ResolveOwner(int slot, int encounter)
        {
            if (slot >= 0 && slot < Main.maxNPCs && Main.npc[slot].active
                && Main.npc[slot].ModNPC is Nahdir lich && lich.EncounterSerial == encounter
                && !lich.EncounterEnding && lich.Action != Nahdir.Move.Death)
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
            if (Projectile.ai[2] == (float)Nahdir.Move.Rain)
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
            ThickTrail();
        }

        void ThickTrail()
        {
            if (Main.dedServ)
            {
                return;
            }
            // A full-bodied shadowflame wake (the shared Trail is a single thin line).
            Vector2 back = -Projectile.velocity.SafeNormalize(Vector2.UnitX);
            for (int index = 0; index < 7; index++)
            {
                Vector2 position = Projectile.Center - Projectile.velocity * ((index + Main.rand.NextFloat()) / 7f) + Main.rand.NextVector2Circular(11f, 11f);
                int dustType = DustID.Shadowflame;
                if (index % 3 == 2)
                {
                    dustType = DustID.ShadowbeamStaff;
                }
                Dust body = Dust.NewDustPerfect(position, dustType, back * Main.rand.NextFloat(0.6f, 1.8f) + Main.rand.NextVector2Circular(0.6f, 0.6f),
                    40, default, Main.rand.NextFloat(1.35f, 1.9f));
                body.noGravity = true;
            }
            Dust spark = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(8f, 8f), DustID.AncientLight,
                back * 1.4f, 15, new Color(215, 170, 255), Main.rand.NextFloat(0.7f, 1.0f));
            spark.noGravity = true;
            if (Age % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(Projectile.Center - Projectile.velocity * 0.5f, DustID.Smoke, back * 0.6f,
                    150, new Color(80, 45, 110), 0.85f);
                haze.fadeIn = 1.4f;
                haze.noGravity = true;
                haze.noLight = true;
            }
            Lighting.AddLight(Projectile.Center, 0.45f, 0.2f, 0.6f);
        }
    }

    // The legacy gold trail and collision are retained; ownership and delayed split formation are added here.
    internal sealed class LichIchorFragment : IchorFragment
    {
        // Keep the shot's appearance after Nahdir changes moves. Synced ai[2] is negative for the barrage,
        // zero for flank volleys and a positive launch delay for comet shards.
        internal const float HeavensRupture = -1f;
        private float LaunchDelay => Math.Max(0f, Projectile.ai[2]);

        int age;
        bool expired;
        Nahdir Owner => LichHazard.ResolveOwner((int)Projectile.ai[0], (int)Projectile.ai[1]);

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(LichIchorFragment)) + "_HeavensRupture";

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 24;
        }

        public bool BelongsTo(NPC npc)
        {
            return (int)Projectile.ai[0] == npc.whoAmI && npc.ModNPC is Nahdir lich && (int)Projectile.ai[1] == lich.EncounterSerial;
        }

        public override void SetDefaults()
        {
            Projectile.width = 30;
            Projectile.height = 30;
            Projectile.scale = 1.25f;
            Projectile.timeLeft = 240;
            Projectile.hostile = true;
            Projectile.friendly = false;
            // Deliberate pass-through: Lich flame/ichor volleys travel through terrain and render behind tiles.
            Projectile.tileCollide = false;
            Projectile.hide = true;
            trailWidth = 42;
            trailPointLimit = 50;
            trailCollision = true;
            NPCSource = false;
            trailYOffset = 50;
            trailMaxLength = 260;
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
            bool splitShard = Projectile.ai[2] >= 16f;
            Projectile.Opacity = MathHelper.Clamp(age / 12f, 0f, 1f);
            if (splitShard)
            {
                // Comet shards appear already lit so the split reads as one object breaking apart, not vanishing.
                Projectile.Opacity = MathHelper.Clamp(0.65f + age / 12f, 0f, 1f);
            }
            if (!Main.dedServ && splitShard && age == 1)
            {
                // Birth jet: a flare thrown along the lane this shard is about to fly.
                Vector2 lane = Projectile.velocity.SafeNormalize(Vector2.UnitX);
                for (int index = 0; index < 14; index++)
                {
                    int dustType = DustID.Torch;
                    if (index % 2 == 1)
                    {
                        dustType = DustID.IchorTorch;
                    }
                    Dust jet = Dust.NewDustPerfect(Projectile.Center + lane * Main.rand.NextFloat(4f, 30f), dustType,
                        lane * Main.rand.NextFloat(3f, 9f) + Main.rand.NextVector2Circular(0.8f, 0.8f), 30, default, Main.rand.NextFloat(1.3f, 1.9f));
                    jet.noGravity = true;
                }
            }
            if (!Main.dedServ && splitShard && age <= Projectile.ai[2])
            {
                // While a shard waits to launch it smoulders and leans toward its lane.
                Vector2 lane = Projectile.velocity.SafeNormalize(Vector2.UnitX);
                for (int index = 0; index < 3; index++)
                {
                    Dust smoulder = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(12f, 12f), DustID.Torch,
                        lane * Main.rand.NextFloat(0.8f, 2.2f) + new Vector2(0f, -0.6f), 35, default, Main.rand.NextFloat(1.1f, 1.5f));
                    smoulder.noGravity = true;
                }
            }
            if (!Main.dedServ)
            {
                for (int index = 0; index < 4; index++)
                {
                    Vector2 position = Projectile.Center - Projectile.velocity * (index / 4f) + Main.rand.NextVector2Circular(10f, 10f);
                    int dustType = DustID.IchorTorch;
                    if (index % 2 == 1)
                    {
                        dustType = DustID.Torch;
                    }
                    Dust body = Dust.NewDustPerfect(position, dustType, -Projectile.velocity * 0.09f, 40, default, Main.rand.NextFloat(1.3f, 1.75f));
                    body.noGravity = true;
                }
                Dust spark = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(8f, 8f), DustID.AncientLight, -Projectile.velocity * 0.14f, 15, new Color(255, 224, 130), Main.rand.NextFloat(0.8f, 1.05f));
                spark.noGravity = true;
                if (age % 2 == 0)
                {
                    Dust haze = Dust.NewDustPerfect(Projectile.Center - Projectile.velocity * 0.4f, DustID.Smoke, -Projectile.velocity * 0.05f, 155, new Color(75, 48, 42), 0.78f);
                    haze.fadeIn = 1.35f;
                    haze.noGravity = true;
                    haze.noLight = true;
                }
            }
            return true;
        }

        public override bool ShouldUpdatePosition() => age > LaunchDelay;

        public override void PostDraw(Color lightColor)
        {
            // Lance head and flame shaft over the gold ribbon trail; fades with the trail's death window.
            float fade = Projectile.Opacity * MathHelper.Clamp((Projectile.timeLeft - 40f) / 20f, 0f, 1f);
            if (expired)
            {
                fade *= 0.5f;
            }
            if (fade <= 0.02f || Projectile.velocity.LengthSquared() < 0.01f)
            {
                return;
            }

            float shaft = MathHelper.Clamp((age - LaunchDelay) / 8f, 0f, 1f);
            Vector2 position = Projectile.Center - Main.screenPosition;
            float angle = Projectile.velocity.ToRotation();
            if (Projectile.ai[2] == HeavensRupture)
            {
                Texture2D texture = TextureAssets.Projectile[Type].Value;
                int frames = Main.projFrames[Type];
                int frame = age / 2 % frames;
                Rectangle source = texture.Frame(1, frames, 0, frame);

                // Reveal the rear 122 px in two-pixel steps. Keep the head 42 px behind the tip
                // as the shaft grows from 110 to 232 px, already drawn at its final world size.
                int hiddenColumns = (int)MathF.Round(61f * (1f - shaft));
                int hiddenPixels = hiddenColumns * 2;
                source.X += hiddenPixels;
                source.Width -= hiddenPixels;
                Vector2 origin = new Vector2(source.Width - 42f, source.Height * 0.5f);
                Main.EntitySpriteDraw(texture, position, source, Color.White * fade, angle, origin, 1f, SpriteEffects.None, 0f);
                return;
            }

            float seed = (Projectile.identity % 97) * 0.37f;
            if (Projectile.ai[2] >= 16f)
            {
                // Comet split shard: a miniature of the Cinder Comet's own shader (swirling core + streaming wake),
                // so the shards read as burning pieces of the comet rather than lances. Dust above stays on top.
                float flicker = 0.42f + 0.1f * MathF.Sin((age + seed * 20f) * 0.3f);
                float wake = shaft * MathHelper.Clamp(Projectile.velocity.Length() / 9f, 0.35f, 1f);
                float size = MathHelper.Lerp(0.34f, 0.42f, shaft);
                LichIchorVessel.DrawCinderShader(Main.spriteBatch, position, angle, size, flicker, fade, wake, seed);
                return;
            }

            LichIchorVessel.DrawFireLance(Main.spriteBatch, position, angle, fade, shaft, seed);
        }
        public override void SetEffectParameters(Effect effect)
        {
            base.SetEffectParameters(effect);
            LichHazard.GoldPixelGrid(effect, trailCurrentLength, trailWidth);
        }
        public override bool HostEntityValid() => base.HostEntityValid() && Owner != null;
        public override bool? CanDamage() => !expired && Owner != null && age > Math.Max(12f, Projectile.ai[2]) && Projectile.timeLeft > 60;

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs,
            List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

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
            Projectile.timeLeft = 360;
        }

        public override void AI()
        {
            Nahdir owner = Owner;
            if (owner != null)
            {
                Projectile.Center = owner.NPC.Center;
                if (owner.Action != Nahdir.Move.Reaping && owner.Action != Nahdir.Move.StaffDash
                    && owner.Action != Nahdir.Move.FireWaveSlam && !owner.IsStaffSweep)
                {
                    Projectile.Kill();
                }
            }
        }

        public override bool? CanDamage()
        {
            Nahdir owner = Owner;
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

    public sealed class LichFireWave : LichHazard
    {
        public const float MaxTravelDistance = 30f * 16f;
        public const float StartColumnHeight = 10f * 16f;
        public const float MaxColumnHeight = 20f * 16f;
        public const float WaveSpeed = 10f;
        private const int ColumnSpawnInterval = 4;
        private const float LeadingFlameSpinSpeed = 0.35f;

        private float travelledDistance;
        private int columnSpawnTimer;

        protected override int ImpactDust => DustID.Torch;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(FireBreath));

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 44;
            Projectile.height = 52;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 72;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(travelledDistance);
            writer.Write(columnSpawnTimer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            travelledDistance = reader.ReadSingle();
            columnSpawnTimer = reader.ReadInt32();
        }

        public override void AI()
        {
            travelledDistance += Math.Abs(Projectile.velocity.X);
            if (travelledDistance >= MaxTravelDistance)
            {
                Projectile.Kill();
                return;
            }

            if (!TryFindWaveFloor(Projectile.Center.X, Projectile.Bottom.Y, out float groundY))
            {
                Projectile.Kill();
                return;
            }

            Projectile.Center = new Vector2(Projectile.Center.X, groundY - Projectile.height * 0.5f);
            Projectile.velocity.Y = 0f;

            float spinDirection = 1f;
            if (Projectile.velocity.X < 0f)
            {
                spinDirection = -1f;
            }

            Projectile.rotation += LeadingFlameSpinSpeed * spinDirection;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (Age == 1 || columnSpawnTimer >= ColumnSpawnInterval)
                {
                    columnSpawnTimer = 0;
                    float travelFraction = MathHelper.Clamp(travelledDistance / MaxTravelDistance, 0f, 1f);
                    float heightRamp = MathHelper.Clamp(travelFraction / 0.45f, 0f, 1f);
                    float columnHeight = MathHelper.Lerp(StartColumnHeight, MaxColumnHeight, heightRamp);
                    float signedHeight = columnHeight * spinDirection;
                    Projectile.NewProjectile(
                        Projectile.GetSource_FromThis(),
                        new Vector2(Projectile.Center.X, groundY),
                        Vector2.Zero,
                        ModContent.ProjectileType<LichFireWaveColumn>(),
                        Projectile.damage,
                        Projectile.knockBack,
                        Main.myPlayer,
                        Projectile.ai[0],
                        Projectile.ai[1],
                        signedHeight);
                }

                columnSpawnTimer++;
            }

            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 1.0f, 0.42f, 0.08f);

                for (int index = 0; index < 3; index++)
                {
                    Vector2 position = Projectile.Center - Projectile.velocity * ((index + Main.rand.NextFloat()) / 3f)
                        + Main.rand.NextVector2Circular(12f, 14f);
                    int dustType = DustID.Torch;
                    if (index % 2 == 0)
                    {
                        dustType = DustID.OrangeTorch;
                    }

                    Dust body = Dust.NewDustPerfect(position, dustType,
                        new Vector2(Projectile.velocity.X * 0.14f, Main.rand.NextFloat(-3.2f, -1.2f)),
                        40, default, Main.rand.NextFloat(1.05f, 1.45f));
                    body.noGravity = true;
                }

                Dust spark = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(10f, 12f),
                    DustID.AncientLight,
                    new Vector2(Projectile.velocity.X * 0.18f, Main.rand.NextFloat(-4.5f, -2.0f)),
                    15,
                    new Color(255, 200, 90),
                    Main.rand.NextFloat(0.6f, 0.9f));
                spark.noGravity = true;

                if (Age % 2 == 0)
                {
                    Dust haze = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(12f, 8f),
                        DustID.Smoke,
                        new Vector2(Projectile.velocity.X * 0.06f, -0.9f),
                        145,
                        new Color(105, 68, 53),
                        0.65f);
                    haze.fadeIn = 1.45f;
                    haze.noGravity = true;
                    haze.noLight = true;
                }
            }
        }

        private static bool TryFindWaveFloor(float worldX, float aroundY, out float groundY)
        {
            if (PuppetGroundDustWave.TryFindGroundY(worldX, aroundY, out groundY))
            {
                return true;
            }

            // Also ride across wooden platform bridges (tileSolidTop) so arena decks don't kill the wave.
            int tileX = Utils.Clamp((int)(worldX / 16f), 1, Main.maxTilesX - 2);
            int centerTileY = Utils.Clamp((int)(aroundY / 16f), 5, Main.maxTilesY - 10);
            for (int distance = 0; distance <= 10; distance++)
            {
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    if (distance == 0 && direction > 0)
                    {
                        continue;
                    }

                    int tileY = centerTileY + direction * distance;
                    if (tileY < 2 || tileY >= Main.maxTilesY - 2)
                    {
                        continue;
                    }

                    Tile tile = Framing.GetTileSafely(tileX, tileY);
                    Tile above = Framing.GetTileSafely(tileX, tileY - 1);
                    if (tile.HasUnactuatedTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType])
                        && !(above.HasUnactuatedTile && Main.tileSolid[above.TileType]))
                    {
                        groundY = tileY * 16f;
                        return true;
                    }
                }
            }

            groundY = aroundY;
            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 300);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            float fade = MathHelper.Clamp(Projectile.timeLeft / 10f, 0f, 1f);
            float pulse = 1f + MathF.Sin(Main.GameUpdateCount * 0.3f) * 0.08f;
            Vector2 drawPosition = Projectile.Center - Main.screenPosition;
            Color color = Color.Lerp(Color.Gold, Color.OrangeRed, 0.4f) * fade;

            Main.EntitySpriteDraw(
                texture,
                drawPosition,
                null,
                color,
                Projectile.rotation,
                texture.Size() * 0.5f,
                1.5f * pulse,
                SpriteEffects.None,
                0);

            return false;
        }

        public override void OnKill(int timeLeft)
        {
            Burst(Projectile.Center, DustID.Torch, 24f);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.5f, Pitch = -0.3f }, Projectile.Center);
            }
        }
    }

    public sealed class LichFireWaveColumn : LichHazard
    {
        private const int LickCount = 9;
        private const int RiseTicks = 18;
        private const int LingerTicks = 12;
        private const int FadeTicks = 8;
        private const int MaxLickDelayTicks = 10;
        private const int TotalTicks = RiseTicks + LingerTicks + FadeTicks + MaxLickDelayTicks;
        private const float DamagingLickProgress = 0.25f;
        private const float LickHitboxFraction = 0.6f;
        private const float LickTextureSize = 37f;

        private float[] lickRotation;
        private float[] lickRotSpeed;
        private float[] lickPhaseOffset;
        private float[] lickHorizontalJitter;
        private float[] lickScale;

        private float ColumnHeight => Math.Abs(Projectile.ai[2]);
        private float FanSpread
        {
            get
            {
                float direction = 1f;
                if (Projectile.ai[2] < 0f)
                {
                    direction = -1f;
                }

                return direction * 20f;
            }
        }

        protected override int ImpactDust => DustID.Torch;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(FireBreath));

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 2;
            Projectile.height = 2;
            Projectile.hostile = true;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = TotalTicks;
        }

        private void EnsureLicks()
        {
            if (lickScale != null)
            {
                return;
            }

            // Seed from Projectile.identity so server and clients generate identical flame layouts and hurtboxes.
            Terraria.Utilities.UnifiedRandom random = new Terraria.Utilities.UnifiedRandom(Projectile.identity);
            lickRotation = new float[LickCount];
            lickRotSpeed = new float[LickCount];
            lickPhaseOffset = new float[LickCount];
            lickHorizontalJitter = new float[LickCount];
            lickScale = new float[LickCount];

            for (int index = 0; index < LickCount; index++)
            {
                lickRotation[index] = random.NextFloat(MathHelper.TwoPi);
                lickRotSpeed[index] = random.NextFloat(-0.09f, 0.09f);
                lickPhaseOffset[index] = index / (float)LickCount * 0.55f;
                lickHorizontalJitter[index] = random.NextFloat(-1f, 1f);
                lickScale[index] = random.NextFloat(0.95f, 1.38f);
            }
        }

        private float LickDrawScale(int lickIndex, float dissipate)
        {
            float lickProgress = lickIndex / (float)(LickCount - 1);
            return lickScale[lickIndex] * MathHelper.Lerp(0.8f, 1.35f, lickProgress) * (1f - dissipate * 0.3f);
        }

        public override void AI()
        {
            EnsureLicks();
            if (Main.dedServ)
            {
                return;
            }

            for (int index = 0; index < LickCount; index++)
            {
                lickRotation[index] += lickRotSpeed[index];
            }

            if (Projectile.timeLeft <= FadeTicks)
            {
                return;
            }

            int elapsed = TotalTicks - Projectile.timeLeft;
            float riseFraction = MathHelper.Clamp(elapsed / (float)RiseTicks, 0f, 1f);
            float currentTop = ColumnHeight * riseFraction;
            Lighting.AddLight(Projectile.Center + new Vector2(0f, -currentTop * 0.5f), 0.9f, 0.36f, 0.06f);

            for (int index = 0; index < 2; index++)
            {
                float sampleHeight = Main.rand.NextFloat(0f, Math.Max(16f, currentTop));
                int dustType = DustID.Torch;
                if (index == 1)
                {
                    dustType = DustID.OrangeTorch;
                }

                Vector2 spawnPosition = Projectile.Center + new Vector2(Main.rand.NextFloat(-14f, 14f), -sampleHeight);
                Dust flame = Dust.NewDustPerfect(spawnPosition, dustType,
                    new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(-4.2f, -1.8f)),
                    45, default, Main.rand.NextFloat(0.95f, 1.35f));
                flame.noGravity = true;
            }

            Dust spark = Dust.NewDustPerfect(
                Projectile.Center + new Vector2(Main.rand.NextFloat(-12f, 12f), -Main.rand.NextFloat(0f, Math.Max(16f, currentTop))),
                DustID.AncientLight,
                new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), Main.rand.NextFloat(-5.5f, -2.8f)),
                20,
                new Color(255, 210, 110),
                Main.rand.NextFloat(0.55f, 0.85f));
            spark.noGravity = true;

            if (elapsed % 3 == 0)
            {
                Dust smoke = Dust.NewDustPerfect(
                    Projectile.Center + new Vector2(Main.rand.NextFloat(-14f, 14f), -currentTop * 0.7f),
                    DustID.Smoke,
                    new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), -1.1f),
                    150,
                    new Color(95, 62, 50),
                    0.65f);
                smoke.fadeIn = 1.45f;
                smoke.noGravity = true;
                smoke.noLight = true;
            }
        }

        public override bool? CanDamage()
        {
            return !ownerExpired && Owner != null && Projectile.timeLeft > FadeTicks;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (ownerExpired || Owner == null)
            {
                return false;
            }

            int elapsed = TotalTicks - Projectile.timeLeft;
            if (elapsed < 0)
            {
                return false;
            }

            EnsureLicks();
            float fanSpread = FanSpread;

            for (int index = 0; index < LickCount; index++)
            {
                float progress = index / (float)(LickCount - 1);
                if (progress < DamagingLickProgress)
                {
                    continue;
                }

                float localTick = elapsed - lickPhaseOffset[index] * RiseTicks;
                if (localTick < 3f || localTick > RiseTicks + LingerTicks)
                {
                    continue;
                }

                float riseFraction = MathHelper.Clamp(localTick / RiseTicks, 0f, 1f);
                Vector2 center = Projectile.Center + new Vector2(fanSpread * progress * progress, -progress * ColumnHeight * riseFraction);
                int hitboxSide = (int)(LickTextureSize * LickDrawScale(index, 0f) * LickHitboxFraction);
                Rectangle lickHitbox = new Rectangle(
                    (int)center.X - hitboxSide / 2,
                    (int)center.Y - hitboxSide / 2,
                    hitboxSide,
                    hitboxSide);

                if (lickHitbox.Intersects(targetHitbox))
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 300);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            EnsureLicks();
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Vector2 origin = texture.Size() * 0.5f;
            int elapsed = TotalTicks - Projectile.timeLeft;
            if (elapsed < 0)
            {
                return false;
            }

            float fanSpread = FanSpread;
            float fanDirection = 1f;
            if (fanSpread < 0f)
            {
                fanDirection = -1f;
            }

            float fanMagnitude = Math.Abs(fanSpread);

            for (int index = 0; index < LickCount; index++)
            {
                float lickProgress = index / (float)(LickCount - 1);
                float localTick = elapsed - lickPhaseOffset[index] * RiseTicks;
                if (localTick < 0f)
                {
                    continue;
                }

                float appear = MathHelper.Clamp(localTick / 6f, 0f, 1f);
                float dissipate = MathHelper.Clamp((localTick - (RiseTicks + LingerTicks)) / FadeTicks, 0f, 1f);
                float alpha = appear * (1f - dissipate);
                if (alpha <= 0.02f)
                {
                    continue;
                }

                float riseFraction = MathHelper.Clamp(localTick / RiseTicks, 0f, 1f);
                float height = -lickProgress * ColumnHeight * riseFraction;
                float fanOffsetX = fanDirection * fanMagnitude * lickProgress * lickProgress + lickHorizontalJitter[index] * 4f;
                Vector2 drawPosition = Projectile.Center + new Vector2(fanOffsetX, height) - Main.screenPosition;
                Color color = Color.Lerp(new Color(255, 200, 60), new Color(200, 30, 10), lickProgress) * alpha;
                float scale = LickDrawScale(index, dissipate);

                Main.EntitySpriteDraw(texture, drawPosition, null, color, lickRotation[index], origin, scale, SpriteEffects.None, 0);
            }

            return false;
        }

        public override void OnKill(int timeLeft)
        {
            // Every flame lick fades smoothly to zero opacity over FadeTicks; avoid 12 overlapping death sounds.
        }
    }

    public class LichStoneSpike : LichHazard
    {
        public const int TelegraphTicks = 22;
        public const int EruptTicks = 8;
        public const int VibrateTicks = 60;
        public const int TotalActiveTicks = TelegraphTicks + EruptTicks + VibrateTicks;

        protected override int ImpactDust => DustID.Stone;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/StoneSpike01";

        int Delay => Math.Max(0, (int)Projectile.ai[2]);
        int LocalAge => Age - Delay;

        int VariantIndex
        {
            get
            {
                int raw = Math.Abs(Projectile.identity) % 4;
                return raw;
            }
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 64;
            Projectile.height = 128;
            Projectile.timeLeft = 280;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
        }

        public override bool ShouldUpdatePosition()
        {
            return false;
        }

        public override void AI()
        {
            int local = LocalAge;
            if (local < 0)
            {
                return;
            }

            if (local >= TotalActiveTicks)
            {
                Projectile.Kill();
                return;
            }

            Vector2 ground = Projectile.Bottom;

            // Ground-crack telegraph: trembling floor dust and glowing ember seams before eruption.
            if (local < TelegraphTicks)
            {
                if (!Main.dedServ)
                {
                    if (local == 1)
                    {
                        SoundEngine.PlaySound(SoundID.DD2_MonkStaffGroundImpact with { Volume = 0.45f, Pitch = -0.55f }, ground);
                    }

                    for (int index = 0; index < 2; index++)
                    {
                        int dustType = DustID.Stone;
                        if (index == 1)
                        {
                            dustType = DustID.Dirt;
                        }

                        Dust rumble = Dust.NewDustPerfect(
                            ground + new Vector2(Main.rand.NextFloat(-34f, 34f), -2f),
                            dustType,
                            new Vector2(Main.rand.NextFloat(-1.4f, 1.4f), Main.rand.NextFloat(-3.8f, -1.2f)),
                            40, default, Main.rand.NextFloat(0.95f, 1.35f));
                        rumble.noGravity = false;
                    }

                    if (local % 2 == 0)
                    {
                        Dust seam = Dust.NewDustPerfect(
                            ground + new Vector2(Main.rand.NextFloat(-28f, 28f), -4f),
                            DustID.Torch,
                            new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), Main.rand.NextFloat(-3.2f, -1.4f)),
                            35, default, Main.rand.NextFloat(1.0f, 1.35f));
                        seam.noGravity = true;
                    }

                    Lighting.AddLight(ground - new Vector2(0f, 16f), 0.55f, 0.24f, 0.08f);
                }
                return;
            }

            // Violent thrust eruption burst on tick 22.
            if (local == TelegraphTicks && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.75f, Pitch = Main.rand.NextFloat(-0.25f, 0.1f) }, ground);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.45f, Pitch = -0.45f }, ground);
                UsefulFunctions.ScreenShake(ground, 4f, 8, 5f, 1100f, "LichStoneSpike");

                for (int index = 0; index < 14; index++)
                {
                    int dustType = DustID.Stone;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Dirt;
                    }

                    Dust rock = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-38f, 38f), -6f),
                        dustType,
                        new Vector2(Main.rand.NextFloat(-4.8f, 4.8f), Main.rand.NextFloat(-8.8f, -2.5f)),
                        35, default, Main.rand.NextFloat(1.0f, 1.5f));
                    rock.noGravity = index % 2 == 0;
                }

                for (int index = 0; index < 6; index++)
                {
                    Dust spark = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-26f, 26f), -10f),
                        DustID.Torch,
                        new Vector2(Main.rand.NextFloat(-3.6f, 3.6f), Main.rand.NextFloat(-7.2f, -2.8f)),
                        30, default, Main.rand.NextFloat(1.05f, 1.45f));
                    spark.noGravity = true;
                }

                for (int index = 0; index < 5; index++)
                {
                    Dust smoke = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-36f, 36f), -8f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-2.2f, 2.2f), Main.rand.NextFloat(-2.4f, -0.6f)),
                        145, new Color(84, 64, 58), 0.72f);
                    smoke.fadeIn = 1.45f;
                    smoke.noGravity = true;
                    smoke.noLight = true;
                }
            }

            // 60-tick full-height vibration phase: shed intensifying stone chips and fracture sparks before exploding.
            if (local >= TelegraphTicks + EruptTicks && !Main.dedServ)
            {
                int vibrateAge = local - (TelegraphTicks + EruptTicks);
                float vibrateProgress = vibrateAge / (float)VibrateTicks;

                if (vibrateAge == 30)
                {
                    SoundEngine.PlaySound(SoundID.Dig with { Volume = 0.6f, Pitch = -0.35f }, ground);
                }

                if (vibrateAge % 3 == 0)
                {
                    Dust chip = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-38f, 38f), -Main.rand.NextFloat(16f, 118f)),
                        DustID.Stone,
                        new Vector2(Main.rand.NextFloat(-2.6f, 2.6f), Main.rand.NextFloat(-3.2f, 0.5f)),
                        40, default, Main.rand.NextFloat(0.95f, 1.35f));
                    chip.noGravity = false;
                }

                if (vibrateAge % 4 == 0 && vibrateProgress > 0.35f)
                {
                    Dust crackSpark = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-32f, 32f), -Main.rand.NextFloat(20f, 110f)),
                        DustID.Torch,
                        new Vector2(Main.rand.NextFloat(-1.8f, 1.8f), Main.rand.NextFloat(-3.6f, -1.0f)),
                        30, default, Main.rand.NextFloat(0.95f, 1.3f));
                    crackSpark.noGravity = true;
                }
            }
        }

        public override bool? CanDamage()
        {
            int local = LocalAge;
            // 14-tick live window during violent upward thrust and peak impact (well inside 22t roll i-frames).
            return !ownerExpired && Owner != null && local >= TelegraphTicks + 1 && local < TelegraphTicks + EruptTicks + 7;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            int local = LocalAge;
            if (local < TelegraphTicks + 1)
            {
                return false;
            }

            float rise = MathHelper.Clamp((local - TelegraphTicks) / (float)EruptTicks, 0f, 1f);
            float height = 128f * rise;
            float baseHalfWidth = 34f;
            Vector2 ground = Projectile.Bottom;

            // Check two stacked boxes (wider base + tapered sharp peak) so transparent upper corners never hit.
            Rectangle lower = new((int)(ground.X - baseHalfWidth), (int)(ground.Y - height * 0.55f), (int)(baseHalfWidth * 2f), (int)(height * 0.55f));
            if (lower.Intersects(targetHitbox))
            {
                return true;
            }

            float tipHalfWidth = baseHalfWidth * 0.5f;
            Rectangle upper = new((int)(ground.X - tipHalfWidth), (int)(ground.Y - height), (int)(tipHalfWidth * 2f), (int)(height * 0.5f));
            return upper.Intersects(targetHitbox);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int local = LocalAge;
            if (local < 0)
            {
                return false;
            }

            string assetPath = UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/StoneSpike0" + (VariantIndex + 1);
            Texture2D texture = ModContent.Request<Texture2D>(assetPath).Value;
            if (texture.Height < 2)
            {
                // AsyncLoad hands back a 1x1 placeholder on first use; clamping to it threw every first fissure.
                return false;
            }

            float rise;
            float shakeX = 0f;
            float shakeY = 0f;

            if (local < TelegraphTicks)
            {
                // Tip barely cracks through the trembling earth during telegraph.
                rise = MathHelper.Lerp(0.06f, 0.14f, local / (float)TelegraphTicks);
                shakeX = Main.rand.NextFloat(-2f, 2f);
            }
            else if (local < TelegraphTicks + EruptTicks)
            {
                float thrust = (local - TelegraphTicks) / (float)EruptTicks;
                rise = MathHelper.SmoothStep(0.14f, 1f, thrust);
            }
            else
            {
                // Hold full height and vibrate with escalating intensity for 60 ticks before exploding into rock chunks.
                rise = 1f;
                float vibrateProgress = MathHelper.Clamp((local - (TelegraphTicks + EruptTicks)) / (float)VibrateTicks, 0f, 1f);
                float intensity = MathHelper.Lerp(1.6f, 5.5f, vibrateProgress * vibrateProgress);
                shakeX = Main.rand.NextFloat(-intensity, intensity);
                shakeY = Main.rand.NextFloat(-intensity * 0.4f, intensity * 0.4f);
            }

            int visibleHeight = Math.Clamp((int)MathF.Ceiling(texture.Height * rise), 2, texture.Height);
            Rectangle source = new(0, 0, texture.Width, visibleHeight);
            Vector2 origin = new(texture.Width * 0.5f, visibleHeight);
            SpriteEffects effects = SpriteEffects.None;
            if ((Projectile.identity & 4) != 0)
            {
                effects = SpriteEffects.FlipHorizontally;
            }

            Vector2 drawPosition = Projectile.Bottom + new Vector2(shakeX, 4f + shakeY) - Main.screenPosition;
            Main.EntitySpriteDraw(texture, drawPosition, source, lightColor, 0f, origin, 1f, effects, 0);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            if (LocalAge < TelegraphTicks)
            {
                return;
            }

            Vector2 ground = Projectile.Bottom;
            Vector2 burstCenter = ground - new Vector2(0f, 64f);

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Shatter with { Volume = 0.85f, Pitch = Main.rand.NextFloat(-0.35f, -0.05f) }, burstCenter);
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.7f, Pitch = Main.rand.NextFloat(-0.25f, 0.15f) }, burstCenter);
                UsefulFunctions.ScreenShake(burstCenter, 5.5f, 10, 5f, 1200f, "LichStoneSpikeBurst");

                for (int index = 0; index < 20; index++)
                {
                    int dustType = DustID.Stone;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Dirt;
                    }

                    Dust rubble = Dust.NewDustPerfect(
                        ground + new Vector2(Main.rand.NextFloat(-36f, 36f), -Main.rand.NextFloat(12f, 118f)),
                        dustType,
                        new Vector2(Main.rand.NextFloat(-5.5f, 5.5f), Main.rand.NextFloat(-8.5f, -1.5f)),
                        35, default, Main.rand.NextFloat(1.05f, 1.55f));
                    rubble.noGravity = index % 3 == 0;
                }

                for (int index = 0; index < 8; index++)
                {
                    Dust spark = Dust.NewDustPerfect(
                        burstCenter + Main.rand.NextVector2Circular(28f, 44f),
                        DustID.Torch,
                        new Vector2(Main.rand.NextFloat(-4.5f, 4.5f), Main.rand.NextFloat(-7.5f, -2.0f)),
                        30, default, Main.rand.NextFloat(1.0f, 1.4f));
                    spark.noGravity = true;
                }

                for (int index = 0; index < 8; index++)
                {
                    Dust puff = Dust.NewDustPerfect(
                        burstCenter + Main.rand.NextVector2Circular(30f, 44f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-2.6f, 2.6f), Main.rand.NextFloat(-2.8f, -0.5f)),
                        150, new Color(82, 62, 56), 0.82f);
                    puff.fadeIn = 1.5f;
                    puff.noGravity = true;
                    puff.noLight = true;
                }
            }

            // Server-only: blow the spike apart into 3 damaging CeilingCrag rock chunks launching upward toward the player.
            if (Main.netMode == NetmodeID.MultiplayerClient || ownerExpired || Owner == null)
            {
                return;
            }

            float towardDirection = Owner.NPC.spriteDirection;
            int targetIndex = Owner.NPC.target;
            if (targetIndex >= 0 && targetIndex < Main.maxPlayers && Main.player[targetIndex].active && !Main.player[targetIndex].dead)
            {
                float horizontalDelta = Main.player[targetIndex].Center.X - burstCenter.X;
                if (Math.Abs(horizontalDelta) > 12f)
                {
                    towardDirection = Math.Sign(horizontalDelta);
                }
            }

            int chunkDamage = Math.Max(20, (int)(Projectile.damage * 0.58f));
            for (int index = 0; index < 3; index++)
            {
                int chunkVariant = (Math.Abs(Projectile.identity) + index * 3) % 8;
                Vector2 spawnPosition = ground + new Vector2(Main.rand.NextFloat(-26f, 26f), -Main.rand.NextFloat(32f, 112f));
                Vector2 chunkVelocity = new(
                    towardDirection * Main.rand.NextFloat(3.8f, 8.8f) + Main.rand.NextFloat(-1.6f, 1.6f),
                    Main.rand.NextFloat(-12.2f, -7.2f));
                int chunk = Projectile.NewProjectile(
                    Projectile.GetSource_Death(),
                    spawnPosition,
                    chunkVelocity,
                    ModContent.ProjectileType<LichRockFragment>(),
                    chunkDamage,
                    1.5f,
                    Main.myPlayer,
                    Projectile.ai[0],
                    Projectile.ai[1],
                    chunkVariant);
                Main.projectile[chunk].netUpdate = true;
            }
        }
    }

    public class LichLandingPulse : LichHazard
    {
        protected override int ImpactDust => DustID.Stone;
        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 160;
            Projectile.height = 96;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 32;
        }

        public override void AI()
        {
            if (Age == 1)
            {
                Vector2 floorPoint = Projectile.Center;
                Projectile.Center -= new Vector2(0f, 24f);
                Burst(Projectile.Center, DustID.Stone, 78f);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.95f, Pitch = -0.3f }, floorPoint);
                    SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = -0.45f }, floorPoint);
                    UsefulFunctions.ScreenShake(floorPoint, 11f, 20, 6f, 1600f, "LichTombfall");

                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int index = 0; index < 10; index++)
                        {
                            float offset = side * (16f + index * 14f);
                            int dustType = DustID.Stone;
                            if (index % 3 == 0)
                            {
                                dustType = DustID.Torch;
                            }

                            Dust wave = Dust.NewDustPerfect(
                                floorPoint + new Vector2(offset, -4f),
                                dustType,
                                new Vector2(side * Main.rand.NextFloat(3.8f, 8.5f), Main.rand.NextFloat(-5.5f, -1.5f)),
                                35, default, Main.rand.NextFloat(1.05f, 1.5f));
                            wave.noGravity = true;
                        }
                    }

                    for (int index = 0; index < 10; index++)
                    {
                        Dust smoke = Dust.NewDustPerfect(
                            floorPoint + new Vector2(Main.rand.NextFloat(-64f, 64f), -10f),
                            DustID.Smoke,
                            new Vector2(Main.rand.NextFloat(-3.4f, 3.4f), Main.rand.NextFloat(-2.4f, -0.5f)),
                            150, new Color(86, 62, 54), 0.78f);
                        smoke.fadeIn = 1.55f;
                        smoke.noGravity = true;
                        smoke.noLight = true;
                    }
                }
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
            return Vector2.DistanceSquared(nearest, Projectile.Center) <= 84f * 84f;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }

    public class LichCeilingCrag : LichHazard
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/CeilingCrag";
        float gravity;
        int hold = -1;
        bool[] hitPlayers;

        // ai[2]: landing height; negative = a chained slab dropped alongside other attacks.
        public bool Chained => Projectile.ai[2] < 0f;
        float LandingY => Math.Abs(Projectile.ai[2]);
        bool Holding => hold < 0 || Age <= hold;

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            hitPlayers = new bool[Main.maxPlayers];
        }

        public override bool CanHitPlayer(Player target)
        {
            return (hitPlayers == null || !hitPlayers[target.whoAmI]) && !Holding;
        }

        public override bool? CanDamage()
        {
            if (Holding)
            {
                return false;
            }
            return base.CanDamage();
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
            Projectile.timeLeft = 300;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write(gravity);
            writer.Write(hold);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            gravity = reader.ReadSingle();
            hold = reader.ReadInt32();
        }

        public override void AI()
        {
            if (hold < 0)
            {
                // The spawn velocity.X encodes the telegraph hold; the slab itself never drifts sideways.
                hold = Math.Max(0, (int)Projectile.velocity.X);
                Projectile.velocity = Vector2.Zero;
            }

            if (Age <= hold)
            {
                Projectile.velocity = Vector2.Zero;
                HoldTelegraph();
                return;
            }

            if (Age == hold + 1 && Owner != null)
            {
                float fall = Math.Max(1f, LandingY - Projectile.Bottom.Y);
                float duration = Math.Max(24f, MathF.Sqrt(fall / 0.14f));
                gravity = 2f * fall / (duration * (duration + 1f));
                Projectile.netUpdate = true;

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.85f, Pitch = -0.35f }, Projectile.Center);
                }
            }

            Projectile.velocity.Y += gravity;
            if (Owner != null && Projectile.Bottom.Y >= LandingY)
            {
                Projectile.Kill();
            }

            if (!Main.dedServ)
            {
                for (int index = 0; index < 3; index++)
                {
                    int dustType = DustID.Stone;
                    if (index == 2)
                    {
                        dustType = DustID.Dirt;
                    }

                    Dust trail = Dust.NewDustPerfect(
                        Projectile.Top + new Vector2(Main.rand.NextFloat(-120f, 120f), Main.rand.NextFloat(8f, 48f)),
                        dustType,
                        new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), -Projectile.velocity.Y * 0.15f),
                        40, default, Main.rand.NextFloat(1.0f, 1.45f));
                    trail.noGravity = false;
                }

                if (Age % 2 == 0)
                {
                    Dust wake = Dust.NewDustPerfect(
                        Projectile.Top + new Vector2(Main.rand.NextFloat(-110f, 110f), 12f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -1.2f),
                        155, new Color(84, 68, 62), 0.8f);
                    wake.fadeIn = 1.45f;
                    wake.noGravity = true;
                    wake.noLight = true;
                }
            }
        }

        void HoldTelegraph()
        {
            if (Main.dedServ || hold <= 0)
            {
                return;
            }
            float progress = Age / (float)hold;
            Vector2 seam = Projectile.Top;
            Vector2 ground = new(Projectile.Center.X, LandingY);
            if (Age == 1)
            {
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.7f, Pitch = -0.45f }, seam);
            }
            Lighting.AddLight(ground, 0.6f * progress, 0.3f * progress, 0.08f * progress);

            // Pebbles shower down from the cracking seam, thickening as the slab breaks loose.
            int pebbles = 3 + (int)(progress * 5f);
            for (int index = 0; index < pebbles; index++)
            {
                int dustType = DustID.Stone;
                if (index % 3 == 0)
                {
                    dustType = DustID.Dirt;
                }
                Dust pebble = Dust.NewDustPerfect(seam + new Vector2(Main.rand.NextFloat(-136f, 136f), Main.rand.NextFloat(4f, 56f)),
                    dustType, new Vector2(Main.rand.NextFloat(-0.7f, 0.7f), Main.rand.NextFloat(3.5f, 8f)), 35, default, Main.rand.NextFloat(1.0f, 1.45f));
                pebble.noGravity = false;
            }

            // Ground warning strip: molten sparks and grit rising where the slab will land.
            for (int index = 0; index < 5; index++)
            {
                Dust grit = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-148f, 148f), -2f), DustID.Stone,
                    new Vector2(0f, Main.rand.NextFloat(-2.6f, -1.2f)), 30, default, Main.rand.NextFloat(1.05f, 1.4f));
                grit.noGravity = true;
            }
            for (int index = 0; index < 2 + (int)(progress * 3f); index++)
            {
                Dust warn = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-140f, 140f), -2f), DustID.Torch,
                    new Vector2(0f, Main.rand.NextFloat(-4.2f, -1.6f)), 35, default, Main.rand.NextFloat(1.1f, 1.5f));
                warn.noGravity = true;
            }
            if (Age % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(seam + new Vector2(Main.rand.NextFloat(-120f, 120f), 10f), DustID.Smoke,
                    new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), 1.1f), 150, new Color(84, 68, 62), 0.85f);
                haze.fadeIn = 1.45f;
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (!Holding)
            {
                return true;
            }
            if (hold <= 0)
            {
                return false;
            }
            // Same read as the cast's own telegraph: the slab ghosts in and shudders before it drops.
            Texture2D slab = TextureAssets.Projectile[Type].Value;
            float progress = Age / (float)hold;
            float opacity = MathHelper.Lerp(0.35f, 0.92f, progress);
            float shake = progress * 3.5f;
            Vector2 jitter = new(Main.rand.NextFloat(-shake, shake), Main.rand.NextFloat(-shake * 0.5f, shake * 0.5f));
            Main.EntitySpriteDraw(slab, Projectile.position + jitter - Main.screenPosition, null, lightColor * opacity, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0);
            return false;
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
            Vector2 impactPoint = Projectile.Bottom;
            Burst(impactPoint - new Vector2(0f, 16f), DustID.Stone, 96f);

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Shatter with { Volume = 1.05f, Pitch = -0.25f }, impactPoint);
                SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 1.0f, Pitch = -0.35f }, impactPoint);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = -0.5f }, impactPoint);
                UsefulFunctions.ScreenShake(impactPoint, 14f, 24, 6f, 1800f, "LichCeilingCrag");

                // Three-layer crater burst + lateral ground dust plumes on slab shatter.
                for (int index = 0; index < 28; index++)
                {
                    int dustType = DustID.Stone;
                    if (index % 3 == 0)
                    {
                        dustType = DustID.Dirt;
                    }

                    Dust debris = Dust.NewDustPerfect(
                        impactPoint + new Vector2(Main.rand.NextFloat(-120f, 120f), -6f),
                        dustType,
                        new Vector2(Main.rand.NextFloat(-7.5f, 7.5f), Main.rand.NextFloat(-9.5f, -2.0f)),
                        35, default, Main.rand.NextFloat(1.05f, 1.6f));
                    debris.noGravity = index % 2 == 0;
                }

                for (int index = 0; index < 16; index++)
                {
                    Dust spark = Dust.NewDustPerfect(
                        impactPoint + new Vector2(Main.rand.NextFloat(-100f, 100f), -10f),
                        DustID.AncientLight,
                        new Vector2(Main.rand.NextFloat(-8.5f, 8.5f), Main.rand.NextFloat(-9f, -2.5f)),
                        20, new Color(240, 200, 140), Main.rand.NextFloat(0.65f, 1.0f));
                    spark.noGravity = true;
                }

                for (int index = 0; index < 14; index++)
                {
                    Dust smoke = Dust.NewDustPerfect(
                        impactPoint + new Vector2(Main.rand.NextFloat(-110f, 110f), -12f),
                        DustID.Smoke,
                        new Vector2(Main.rand.NextFloat(-3.8f, 3.8f), Main.rand.NextFloat(-2.6f, -0.6f)),
                        145, new Color(88, 68, 60), 0.85f);
                    smoke.fadeIn = 1.6f;
                    smoke.noGravity = true;
                    smoke.noLight = true;
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    for (int index = 0; index < 8; index++)
                    {
                        float offset = side * (40f + index * 18f);
                        Dust plume = Dust.NewDustPerfect(
                            impactPoint + new Vector2(offset, -4f),
                            DustID.Stone,
                            new Vector2(side * Main.rand.NextFloat(4.5f, 9f), Main.rand.NextFloat(-4.2f, -1.2f)),
                            40, default, Main.rand.NextFloat(1.05f, 1.45f));
                        plume.noGravity = true;
                    }
                }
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
                Vector2 velocity = new((index - 3.5f) * 1.15f, Main.rand.NextFloat(-7f, -2.5f));
                Projectile.NewProjectile(Projectile.GetSource_Death(), position, velocity, ModContent.ProjectileType<LichRockFragment>(), 0, 0f, Main.myPlayer, Projectile.ai[0], Projectile.ai[1], index);
            }
        }
    }

    public class LichCataclysmMeteor : LichHazard
    {
        public const int TelegraphTicks = 22;
        protected override int ImpactDust => DustID.Torch;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(HomingStarStar));

        Vector2 landingPoint;
        Vector2 fallVelocity;
        bool initialized;

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 44;
            Projectile.height = 44;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 110;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.WriteVector2(landingPoint);
            writer.WriteVector2(fallVelocity);
            writer.Write(initialized);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            landingPoint = reader.ReadVector2();
            fallVelocity = reader.ReadVector2();
            initialized = reader.ReadBoolean();
        }

        public override bool ShouldUpdatePosition()
        {
            return Age > TelegraphTicks;
        }

        public override void AI()
        {
            if (!initialized)
            {
                initialized = true;
                fallVelocity = Projectile.velocity;
                float targetFloorY = Projectile.ai[2];
                float dropDistance = Math.Max(64f, targetFloorY - Projectile.Center.Y);
                float fallTicks = dropDistance / Math.Max(4f, fallVelocity.Y);
                landingPoint = new Vector2(Projectile.Center.X + fallVelocity.X * fallTicks, targetFloorY);
            }

            if (Age <= TelegraphTicks)
            {
                Projectile.velocity = Vector2.Zero;
                if (!Main.dedServ)
                {
                    if (Age == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.65f, Pitch = 0.1f }, landingPoint);
                    }

                    // Floor scorch ring telegraph showing the exact impact zone before the meteor plunges.
                    float progress = Age / (float)TelegraphTicks;
                    float radius = MathHelper.Lerp(54f, 18f, progress);
                    for (int index = 0; index < 2; index++)
                    {
                        float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                        Vector2 ringOffset = new(MathF.Cos(angle) * radius, MathF.Sin(angle) * 6f);
                        int dustType = DustID.Torch;
                        if (index == 1)
                        {
                            dustType = DustID.AncientLight;
                        }

                        Dust markDust = Dust.NewDustPerfect(
                            landingPoint + ringOffset,
                            dustType,
                            new Vector2(0f, Main.rand.NextFloat(-3.4f, -1.2f)),
                            25, new Color(255, 220, 120), Main.rand.NextFloat(0.75f, 1.25f));
                        markDust.noGravity = true;
                    }

                    Lighting.AddLight(landingPoint - new Vector2(0f, 12f), 0.9f * progress, 0.38f * progress, 0.1f * progress);
                }
                return;
            }

            Projectile.velocity = fallVelocity;
            if (!Main.dedServ)
            {
                Lighting.AddLight(Projectile.Center, 1.15f, 0.52f, 0.16f);
                for (int index = 0; index < 3; index++)
                {
                    Vector2 sample = Projectile.Center - Projectile.velocity * (index / 3f) + Main.rand.NextVector2Circular(10f, 10f);
                    int dustType = DustID.Torch;
                    if (index == 1)
                    {
                        dustType = DustID.OrangeTorch;
                    }

                    Dust flame = Dust.NewDustPerfect(sample, dustType, -Projectile.velocity * 0.14f, 40, default, Main.rand.NextFloat(1.05f, 1.45f));
                    flame.noGravity = true;
                }

                if (Age % 2 == 0)
                {
                    Dust smoke = Dust.NewDustPerfect(
                        Projectile.Center - Projectile.velocity * 0.45f,
                        DustID.Smoke,
                        -Projectile.velocity * 0.06f,
                        155, new Color(64, 42, 50), 0.72f);
                    smoke.fadeIn = 1.35f;
                    smoke.noGravity = true;
                    smoke.noLight = true;
                }
            }

            if (Projectile.Center.Y >= Projectile.ai[2])
            {
                Projectile.Center = new Vector2(Projectile.Center.X, Projectile.ai[2]);
                Projectile.Kill();
            }
        }

        public override bool? CanDamage()
        {
            return !ownerExpired && Owner != null && Age > TelegraphTicks;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 240);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (Main.dedServ || Age < TelegraphTicks - 8)
            {
                return false;
            }

            float appear = MathHelper.Clamp((Age - (TelegraphTicks - 8)) / 8f, 0f, 1f);
            float wakeStrength = 0f;
            if (Age > TelegraphTicks)
            {
                wakeStrength = 1f;
            }

            float angle = fallVelocity.ToRotation();
            LichIchorVessel.DrawCinderShader(Main.spriteBatch, Projectile.Center - Main.screenPosition,
                angle, 0.76f, 0.55f, appear, wakeStrength, (Projectile.identity % 97) * 0.41f);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = Main.rand.NextFloat(-0.25f, 0.1f) }, Projectile.Center);
            UsefulFunctions.ScreenShake(Projectile.Center, 7f, 12, 5f, 1400f, "LichCataclysmMeteor");
            LichIchorVessel.SpawnDetonationBurst(Projectile.Center, 0.9f);
        }
    }

    public class LichRockFragment : LichHazard
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/Chunk01";

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.width = 24;
            Projectile.height = 24;
            Projectile.hostile = true;
            Projectile.timeLeft = 115;
        }

        public override bool? CanDamage()
        {
            // CeilingCrag debris spawns with damage == 0 (purely cosmetic); Seismic Fissure chunks carry reduced damage.
            return !ownerExpired && Owner != null && Projectile.damage > 0 && Age > 4 && Projectile.timeLeft > 15;
        }

        public override void AI()
        {
            Projectile.velocity.Y += 0.28f;
            Projectile.rotation += Projectile.velocity.X * 0.032f;

            if (Projectile.damage > 0 && !Main.dedServ)
            {
                Dust trail = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(8f, 8f),
                    DustID.Stone,
                    -Projectile.velocity * 0.12f,
                    40, default, Main.rand.NextFloat(0.95f, 1.25f));
                trail.noGravity = true;

                if (Age % 2 == 0)
                {
                    Dust grit = Dust.NewDustPerfect(
                        Projectile.Center + Main.rand.NextVector2Circular(6f, 6f),
                        DustID.Dirt,
                        -Projectile.velocity * 0.08f,
                        45, default, Main.rand.NextFloat(0.85f, 1.15f));
                    grit.noGravity = false;
                }
            }
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            if (Projectile.damage > 0 && Age > 12)
            {
                return true;
            }
            Projectile.velocity = new Vector2(oldVelocity.X * 0.65f, -Math.Abs(oldVelocity.Y) * 0.25f);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            if (Projectile.damage <= 0 || Main.dedServ)
            {
                // Cosmetic CeilingCrag debris fades quietly; damaging fissure chunks shatter into stone dust.
                return;
            }

            SoundEngine.PlaySound(SoundID.Dig with { Volume = 0.55f, Pitch = -0.25f }, Projectile.Center);
            for (int index = 0; index < 8; index++)
            {
                Dust chip = Dust.NewDustPerfect(
                    Projectile.Center + Main.rand.NextVector2Circular(10f, 10f),
                    DustID.Stone,
                    Main.rand.NextVector2Circular(3.8f, 3.8f) + new Vector2(0f, -1.5f),
                    35, default, Main.rand.NextFloat(0.95f, 1.35f));
                chip.noGravity = false;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int index = Math.Clamp((int)Projectile.ai[2], 0, 7);
            string path = UsefulFunctions.RefactorableFilepath(typeof(NahdirRig)) + "/Chunk" + (index + 1).ToString("D2");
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
            string root = UsefulFunctions.RefactorableFilepath(typeof(NahdirRig));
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
            string root = UsefulFunctions.RefactorableFilepath(typeof(NahdirRig));
            string path = root.Substring(mod.Name.Length + 1) + "/Fragments.json";
            Manifest manifest = JsonSerializer.Deserialize<Manifest>(mod.GetFileBytes(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            fragments = manifest.Fragments;
            return fragments;
        }
    }

    public class LichIchorVessel : ModNPC, global::tsorcRevamp.NPCs.IDebugAttackLabel
    {
        public string DebugAttackLabel
        {
            get
            {
                float age = NPC.ai[3];
                if (age <= ChargeTicks)
                {
                    return "Cinder Comet (Igniting)";
                }
                if (age < HuntEndTick)
                {
                    return "Cinder Comet (Homing)";
                }
                if (age < DetonateTick)
                {
                    return "Cinder Comet (Swelling - Split Imminent)";
                }
                return "Cinder Comet (Burst)";
            }
        }

        public const int ChargeTicks = 34;
        public const int HuntEndTick = 180;
        public const int DetonateTick = 204;
        public const int ExpireTick = 222;

        static Effect cinderEffect;
        static Texture2D primaryNoise;
        static int nextIdentity;

        int identity;
        float travelAngle = -MathHelper.PiOver2;
        bool playedChargeSound;
        bool playedWarnSound;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(HomingStarStar));
        public int Identity => identity;
        public bool ActiveEncounter => Owner != null && NPC.ai[3] < DetonateTick;

        public override void Unload()
        {
            nextIdentity = 0;
            cinderEffect = null;
            primaryNoise = null;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(identity);
            writer.Write(travelAngle);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            identity = reader.ReadInt32();
            travelAngle = reader.ReadSingle();
        }

        Nahdir Owner
        {
            get
            {
                int index = (int)NPC.ai[0];
                if (index >= 0 && index < Main.maxNPCs && Main.npc[index].active
                    && Main.npc[index].ModNPC is Nahdir lich && !lich.EncounterEnding
                    && lich.Action != Nahdir.Move.Death && lich.EncounterSerial == (int)NPC.ai[1])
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
            NPC.width = 48;
            NPC.height = 48;
            NPC.lifeMax = 140;
            ExpertDamage.Contact(NPC, Nahdir.DamageCometContact);
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.aiStyle = -1;
            NPC.HitSound = SoundID.NPCHit3;
            NPC.DeathSound = SoundID.NPCDeath6;
        }

        public override void ApplyDifficultyAndPlayerScaling(int numPlayers, float balance, float bossAdjustment)
        {
            // Keep shootable counterplay crisp (~1-2 deliberate hits) regardless of Expert/Master multipliers.
            NPC.lifeMax = 140;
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

            NPC.ai[3]++;
            int age = (int)NPC.ai[3];
            int ownerIndex = (int)NPC.ai[0];
            bool valid = Owner != null;

            if (!valid && Main.netMode == NetmodeID.MultiplayerClient && age <= 30)
            {
                return;
            }

            // Cancelled or boss ended: shrink and extinguish harmlessly without detonating.
            if (!valid || age > DetonateTick)
            {
                NPC.damage = 0;
                NPC.velocity *= 0.88f;
                if (!valid)
                {
                    NPC.ai[3] = Math.Max(NPC.ai[3], DetonateTick + 1f);
                }

                float fadeRemaining = ExpireTick - NPC.ai[3];
                NPC.Opacity = MathHelper.Clamp(fadeRemaining / (float)(ExpireTick - DetonateTick), 0f, 1f);
                if (NPC.ai[3] >= ExpireTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.active = false;
                }
                return;
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (authority)
            {
                NPC.target = Main.npc[ownerIndex].target;
            }

            // Stage 1 (0..ChargeTicks): rise out of the staff and ignite while harmless.
            if (age <= ChargeTicks)
            {
                NPC.velocity *= 0.94f;
                if (NPC.velocity.LengthSquared() > 0.25f)
                {
                    travelAngle = NPC.velocity.ToRotation();
                }

                if (!Main.dedServ)
                {
                    if (!playedChargeSound)
                    {
                        playedChargeSound = true;
                        SoundEngine.PlaySound(SoundID.Item20 with { Pitch = -0.15f, Volume = 0.85f }, NPC.Center);
                    }

                    float chargeProgress = age / (float)ChargeTicks;
                    Lighting.AddLight(NPC.Center, 0.95f * chargeProgress, 0.42f * chargeProgress, 0.12f * chargeProgress);
                    float pullRadius = MathHelper.Lerp(56f, 18f, chargeProgress);

                    for (int index = 0; index < 6; index++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(pullRadius, pullRadius);
                        Vector2 pullVelocity = -offset * 0.12f;
                        int dustType = DustID.Torch;
                        if (index % 2 == 1)
                        {
                            dustType = DustID.OrangeTorch;
                        }

                        Dust mote = Dust.NewDustPerfect(NPC.Center + offset, dustType, pullVelocity, 40, default, Main.rand.NextFloat(1.1f, 1.6f));
                        mote.noGravity = true;
                    }

                    if (age % 2 == 0)
                    {
                        Vector2 sparkOffset = Main.rand.NextVector2CircularEdge(pullRadius * 1.1f, pullRadius * 1.1f);
                        Dust spark = Dust.NewDustPerfect(NPC.Center + sparkOffset, DustID.AncientLight, -sparkOffset * 0.15f, 20, new Color(255, 220, 120), Main.rand.NextFloat(0.6f, 0.9f));
                        spark.noGravity = true;
                    }
                }

                if (authority && age == ChargeTicks)
                {
                    if (NPC.target >= 0 && NPC.target < Main.maxPlayers)
                    {
                        Player target = Main.player[NPC.target];
                        Vector2 launchDir = (target.Center - NPC.Center).SafeNormalize(Vector2.UnitY);
                        NPC.velocity = launchDir * 5.8f;
                        travelAngle = launchDir.ToRotation();
                    }
                    NPC.netUpdate = true;
                }
                return;
            }

            // Stage 2 (ChargeTicks..HuntEndTick): bounded-turn homing pursuit so rolling past forces a wide arc.
            if (age < HuntEndTick)
            {
                if (authority && NPC.target >= 0 && NPC.target < Main.maxPlayers)
                {
                    Player target = Main.player[NPC.target];
                    if (target.active && !target.dead)
                    {
                        float desiredAngle = (target.Center - NPC.Center).ToRotation();
                        float currentAngle = travelAngle;
                        if (NPC.velocity.LengthSquared() > 0.25f)
                        {
                            currentAngle = NPC.velocity.ToRotation();
                        }

                        float angleDelta = MathHelper.WrapAngle(desiredAngle - currentAngle);
                        float maxTurn = 0.056f;
                        float clampedDelta = MathHelper.Clamp(angleDelta, -maxTurn, maxTurn);
                        travelAngle = currentAngle + clampedDelta;

                        float huntProgress = (age - ChargeTicks) / (float)(HuntEndTick - ChargeTicks);
                        float targetSpeed = MathHelper.Lerp(6.8f, 10.6f, MathHelper.Clamp(huntProgress * 1.6f, 0f, 1f));
                        float nextSpeed = MathHelper.Lerp(NPC.velocity.Length(), targetSpeed, 0.12f);
                        NPC.velocity = travelAngle.ToRotationVector2() * nextSpeed;
                    }

                    if (age % 10 == 0)
                    {
                        NPC.netUpdate = true;
                    }
                }
                else if (NPC.velocity.LengthSquared() > 0.25f)
                {
                    travelAngle = NPC.velocity.ToRotation();
                }

                if (!Main.dedServ)
                {
                    Lighting.AddLight(NPC.Center, 1.05f, 0.48f, 0.14f);
                    for (int index = 0; index < 3; index++)
                    {
                        float fraction = index / 3f;
                        Vector2 samplePos = NPC.Center - NPC.velocity * fraction + Main.rand.NextVector2Circular(12f, 12f);
                        int dustType = DustID.Torch;
                        if (index == 1)
                        {
                            dustType = DustID.OrangeTorch;
                        }

                        Dust flame = Dust.NewDustPerfect(samplePos, dustType, -NPC.velocity * 0.18f + Main.rand.NextVector2Circular(0.7f, 0.7f), 45, default, Main.rand.NextFloat(1.05f, 1.5f));
                        flame.noGravity = true;
                    }

                    Dust ember = Dust.NewDustPerfect(
                        NPC.Center + Main.rand.NextVector2Circular(10f, 10f),
                        DustID.AncientLight,
                        -NPC.velocity * 0.26f + Main.rand.NextVector2Circular(1.2f, 1.2f),
                        20,
                        new Color(255, 224, 130),
                        Main.rand.NextFloat(0.6f, 0.9f));
                    ember.noGravity = true;

                    if (age % 2 == 0)
                    {
                        Dust smoke = Dust.NewDustPerfect(
                            NPC.Center - NPC.velocity * 0.55f + Main.rand.NextVector2Circular(10f, 10f),
                            DustID.Smoke,
                            -NPC.velocity * 0.08f + new Vector2(0f, -0.5f),
                            155,
                            new Color(62, 40, 48),
                            0.72f);
                        smoke.fadeIn = 1.35f;
                        smoke.noGravity = true;
                        smoke.noLight = true;
                    }
                }
                return;
            }

            // Stage 3 (HuntEndTick..DetonateTick): slow, swell white-hot, and telegraph the 6-way burst.
            if (age < DetonateTick)
            {
                NPC.velocity *= 0.90f;
                if (authority && age == HuntEndTick)
                {
                    NPC.netUpdate = true;
                }

                if (!Main.dedServ)
                {
                    if (!playedWarnSound)
                    {
                        playedWarnSound = true;
                        SoundEngine.PlaySound(SoundID.Item29 with { Pitch = 0.25f, Volume = 0.85f }, NPC.Center);
                    }

                    float swell = (age - HuntEndTick) / (float)(DetonateTick - HuntEndTick);
                    Lighting.AddLight(NPC.Center, 1.25f + swell * 0.35f, 0.65f + swell * 0.25f, 0.22f + swell * 0.20f);

                    for (int index = 0; index < 6; index++)
                    {
                        float pullRadius = MathHelper.Lerp(68f, 14f, swell);
                        Vector2 offset = Main.rand.NextVector2CircularEdge(pullRadius, pullRadius);
                        int dustType = DustID.Torch;
                        if (index % 3 == 2)
                        {
                            dustType = DustID.AncientLight;
                        }

                        Dust converge = Dust.NewDustPerfect(NPC.Center + offset, dustType, -offset * 0.18f, 30, new Color(255, 230, 140), Main.rand.NextFloat(0.95f, 1.45f));
                        converge.noGravity = true;
                    }
                }
                return;
            }

            // Stage 4 (age == DetonateTick): detonate into a fair 6-way radial burst with half-step offset lanes.
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item14 with { Pitch = -0.1f, Volume = 0.9f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item74 with { Pitch = 0.15f, Volume = 0.85f }, NPC.Center);
                UsefulFunctions.ScreenShake(NPC.Center, 8f, 16, 5f, 1400f, "LichCinderDetonate");
                // The comet bursts open rather than blinking out: a heavy cinder blast plus an expanding fire ring.
                SpawnDetonationBurst(NPC.Center, 2.4f);
                for (int index = 0; index < 48; index++)
                {
                    Vector2 direction = (index * MathHelper.TwoPi / 48f).ToRotationVector2();
                    int dustType = DustID.Torch;
                    if (index % 3 == 1)
                    {
                        dustType = DustID.OrangeTorch;
                    }
                    else if (index % 3 == 2)
                    {
                        dustType = DustID.IchorTorch;
                    }
                    Dust ring = Dust.NewDustPerfect(NPC.Center + direction * 18f, dustType, direction * Main.rand.NextFloat(7f, 10.5f), 25, default, Main.rand.NextFloat(1.5f, 2.1f));
                    ring.noGravity = true;
                }
                for (int index = 0; index < 20; index++)
                {
                    Dust flash = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(20f, 20f), DustID.AncientLight,
                        Main.rand.NextVector2Circular(3f, 3f), 0, new Color(255, 240, 180), Main.rand.NextFloat(1.2f, 1.7f));
                    flash.noGravity = true;
                }
                Lighting.AddLight(NPC.Center, 2.2f, 1.2f, 0.4f);
            }

            if (authority)
            {
                float baseAngle = 0f;
                if (NPC.target >= 0 && NPC.target < Main.maxPlayers && Main.player[NPC.target].active)
                {
                    baseAngle = (Main.player[NPC.target].Center - NPC.Center).ToRotation();
                }

                // Offset by half a sector (30 deg) so the 6-way burst creates clear dodge lanes instead of a point-blank snipe.
                int count = 6;
                float sector = MathHelper.TwoPi / count;
                float startAngle = baseAngle + sector * 0.5f;

                for (int index = 0; index < count; index++)
                {
                    Vector2 velocity = (startAngle + index * sector).ToRotationVector2() * 8.6f;
                    int projectile = Projectile.NewProjectile(
                        NPC.GetSource_Death(),
                        NPC.Center,
                        velocity,
                        ModContent.ProjectileType<LichIchorFragment>(),
                        ExpertDamage.Projectile(Nahdir.DamageCometShard),
                        0f,
                        Main.myPlayer,
                        NPC.ai[0],
                        NPC.ai[1],
                        16f);
                    Main.projectile[projectile].netUpdate = true;
                }

                NPC.ai[2] = -2f;
                NPC.active = false;
            }
        }

        internal static void SpawnDetonationBurst(Vector2 center, float intensity)
        {
            int flameCount = (int)(18 * intensity);
            for (int index = 0; index < flameCount; index++)
            {
                Vector2 velocity = Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(2.8f, 7.2f) * intensity;
                int dustType = DustID.Torch;
                if (index % 2 == 1)
                {
                    dustType = DustID.OrangeTorch;
                }

                Dust flame = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(10f, 10f), dustType, velocity, 40, default, Main.rand.NextFloat(1.1f, 1.75f));
                flame.noGravity = true;
            }

            int sparkCount = (int)(12 * intensity);
            for (int index = 0; index < sparkCount; index++)
            {
                Vector2 velocity = Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(4.5f, 9.5f) * intensity;
                Dust spark = Dust.NewDustPerfect(center, DustID.AncientLight, velocity, 15, new Color(255, 232, 145), Main.rand.NextFloat(0.65f, 1.05f));
                spark.noGravity = true;
            }

            int smokeCount = (int)(10 * intensity);
            for (int index = 0; index < smokeCount; index++)
            {
                Vector2 velocity = Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(1.2f, 3.6f) * intensity;
                Dust smoke = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(14f, 14f), DustID.Smoke, velocity, 155, new Color(64, 42, 50), 0.85f);
                smoke.fadeIn = 1.55f;
                smoke.noGravity = true;
                smoke.noLight = true;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (Main.dedServ)
            {
                return false;
            }

            if (cinderEffect == null)
            {
                cinderEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/LichCinderOrb", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }

            if (primaryNoise == null)
            {
                primaryNoise = ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_05-512x512", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }

            Texture2D detailNoise = tsorcRevamp.NoiseSplotchy;
            if (cinderEffect == null || primaryNoise == null || detailNoise == null)
            {
                return false;
            }

            float age = NPC.ai[3];
            float appear = MathHelper.Clamp(age / 12f, 0f, 1f);
            float opacity = appear * NPC.Opacity;
            if (opacity <= 0.01f)
            {
                return false;
            }

            float birthScale = MathHelper.Lerp(0.32f, 1f, MathHelper.Clamp(age / ChargeTicks, 0f, 1f));
            float unstableProgress = MathHelper.Clamp((age - HuntEndTick) / (float)(DetonateTick - HuntEndTick), 0f, 1f);
            float coreProgress = 0.22f + 0.08f * MathF.Sin(age * 0.24f) + unstableProgress * 0.72f;
            float coreSize = birthScale * (1f + unstableProgress * 0.34f);

            float speed = NPC.velocity.Length();
            float wakeStrength = MathHelper.Clamp((speed - 0.8f) / 7.5f, 0f, 1f) * (1f - unstableProgress * 0.7f);

            float seed = (identity % 97) * 0.37f;
            DrawCinderShader(spriteBatch, NPC.Center - screenPos, travelAngle, coreSize, coreProgress, opacity, wakeStrength, seed);
            return false;
        }

        internal static void DrawCinderShader(SpriteBatch spriteBatch, Vector2 drawPosition, float angle,
            float scale, float coreProgress, float opacity, float wakeStrength, float seed)
        {
            if (Main.dedServ || opacity <= 0.01f)
            {
                return;
            }

            if (cinderEffect == null)
            {
                cinderEffect = ModContent.Request<Effect>("tsorcRevamp/Effects/LichCinderOrb", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }

            if (primaryNoise == null)
            {
                primaryNoise = ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_05-512x512", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            }

            Texture2D detailNoise = tsorcRevamp.NoiseSplotchy;
            if (cinderEffect == null || primaryNoise == null || detailNoise == null)
            {
                return;
            }

            float time = (float)Main.timeForVisualEffects * 0.032f;

            cinderEffect.Parameters["DarkColor"].SetValue(new Vector3(0.14f, 0.06f, 0.14f));
            cinderEffect.Parameters["MidColor"].SetValue(new Vector3(1.00f, 0.42f, 0.06f));
            cinderEffect.Parameters["CoreColor"].SetValue(new Vector3(1.00f, 0.96f, 0.72f));
            cinderEffect.Parameters["Time"].SetValue(time);
            cinderEffect.Parameters["Seed"].SetValue(seed);

            GraphicsDevice device = Main.graphics.GraphicsDevice;
            spriteBatch.End();

            try
            {
                device.Textures[1] = detailNoise;
                device.SamplerStates[1] = SamplerState.PointWrap;

                // Pass 1: streaming comet flame wake behind the moving orb (164x64 premultiplied quad).
                if (wakeStrength > 0.05f)
                {
                    cinderEffect.CurrentTechnique = cinderEffect.Techniques["LichCinderWake"];
                    cinderEffect.Parameters["Opacity"].SetValue(opacity * MathHelper.Clamp(wakeStrength * 1.15f, 0f, 1f));
                    cinderEffect.Parameters["Progress"].SetValue(coreProgress);
                    cinderEffect.Parameters["PixelGrid"].SetValue(new Vector4(82f, 32f, 1f / 82f, 1f / 32f));

                    spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointWrap,
                        DepthStencilState.None, RasterizerState.CullNone, cinderEffect, Main.GameViewMatrix.TransformationMatrix);

                    float wakeLength = 164f * scale * MathHelper.Lerp(0.55f, 1.15f, wakeStrength);
                    float wakeHeight = 64f * scale;
                    Vector2 wakeScale = new(wakeLength / primaryNoise.Width, wakeHeight / primaryNoise.Height);
                    Vector2 wakeOrigin = new(primaryNoise.Width * 0.84f, primaryNoise.Height * 0.5f);

                    spriteBatch.Draw(primaryNoise, drawPosition, null, Color.White, angle, wakeOrigin, wakeScale, SpriteEffects.None, 0f);
                    spriteBatch.End();
                }

                // Pass 2: swirling cinder-soul core orb (96x96 premultiplied quad).
                cinderEffect.CurrentTechnique = cinderEffect.Techniques["LichCinderCore"];
                cinderEffect.Parameters["Opacity"].SetValue(opacity);
                cinderEffect.Parameters["Progress"].SetValue(coreProgress);
                cinderEffect.Parameters["PixelGrid"].SetValue(new Vector4(48f, 48f, 1f / 48f, 1f / 48f));

                spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointWrap,
                    DepthStencilState.None, RasterizerState.CullNone, cinderEffect, Main.GameViewMatrix.TransformationMatrix);

                float coreQuad = 96f * scale;
                Vector2 coreScale = new(coreQuad / primaryNoise.Width, coreQuad / primaryNoise.Height);
                Vector2 coreOrigin = primaryNoise.Size() * 0.5f;

                spriteBatch.Draw(primaryNoise, drawPosition, null, Color.White, 0f, coreOrigin, coreScale, SpriteEffects.None, 0f);
                spriteBatch.End();
            }
            finally
            {
                device.Textures[1] = null;
                device.SamplerStates[1] = SamplerState.LinearClamp;
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                    DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
            }
        }

        static Effect lanceEffect;

        /// <summary>Fire Lance look from the dedicated LichFireLance shader: one quad laid along travel with a
        /// leaf-bladed spearhead over a rippling flame shaft that streams back toward the tail.
        /// The projectile centre sits on the widest part of the blade; shaft (0-1) grows the flame tail in.</summary>
        internal static void DrawFireLance(SpriteBatch spriteBatch, Vector2 drawPosition, float angle, float opacity, float shaft, float seed)
        {
            if (Main.dedServ || opacity <= 0.01f)
            {
                return;
            }
            lanceEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/LichFireLance", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            primaryNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_05-512x512", ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
            Texture2D detailNoise = tsorcRevamp.NoiseSplotchy;
            if (lanceEffect == null || primaryNoise == null || detailNoise == null)
            {
                return;
            }

            // Quad length grows from a stubby spearhead (shaft 0) to the full 232px lance; the head keeps its size
            // because the quad is anchored at the blade and the tail is what extends.
            float length = MathHelper.Lerp(110f, 232f, MathHelper.Clamp(shaft, 0f, 1f));
            const float width = 44f;
            float headFromTail = 232f * 0.18f; // distance from the blade's widest point to the tip, in px
            float originAlong = 1f - headFromTail / length;

            lanceEffect.Parameters["DarkColor"].SetValue(new Vector3(0.20f, 0.05f, 0.03f));
            lanceEffect.Parameters["MidColor"].SetValue(new Vector3(1.00f, 0.46f, 0.08f));
            lanceEffect.Parameters["CoreColor"].SetValue(new Vector3(1.00f, 0.95f, 0.70f));
            lanceEffect.Parameters["Opacity"].SetValue(opacity);
            lanceEffect.Parameters["Time"].SetValue((float)Main.timeForVisualEffects * 0.045f);
            lanceEffect.Parameters["Seed"].SetValue(seed);
            lanceEffect.Parameters["PixelGrid"].SetValue(new Vector4(length / 2f, width / 2f, 2f / length, 2f / width));

            GraphicsDevice device = Main.graphics.GraphicsDevice;
            spriteBatch.End();
            try
            {
                device.Textures[1] = detailNoise;
                device.SamplerStates[1] = SamplerState.PointWrap;
                spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointWrap,
                    DepthStencilState.None, RasterizerState.CullNone, lanceEffect, Main.GameViewMatrix.TransformationMatrix);
                Vector2 scale = new(length / primaryNoise.Width, width / primaryNoise.Height);
                Vector2 origin = new(primaryNoise.Width * originAlong, primaryNoise.Height * 0.5f);
                spriteBatch.Draw(primaryNoise, drawPosition, null, Color.White, angle, origin, scale, SpriteEffects.None, 0f);
                spriteBatch.End();
            }
            finally
            {
                device.Textures[1] = null;
                device.SamplerStates[1] = SamplerState.LinearClamp;
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                    DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return Owner != null && NPC.ai[3] > ChargeTicks && NPC.ai[3] < DetonateTick;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 240);
            target.AddBuff(BuffID.Ichor, 240);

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
                || NPC.ai[2] < 0f || NPC.ai[3] <= ChargeTicks || NPC.ai[3] >= DetonateTick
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

        // Shooting the comet down early denies the 6-way detonation burst; no retaliatory shotgun fragments.
        // The visual lives in HitEffect (runs on every client) rather than OnKill (server/singleplayer only).
        public override void HitEffect(NPC.HitInfo hit)
        {
            if (Main.dedServ)
            {
                return;
            }

            if (NPC.life > 0)
            {
                // Each hit knocks a spray of cinders off the comet.
                for (int index = 0; index < 10; index++)
                {
                    Vector2 velocity = Main.rand.NextVector2Circular(4.5f, 4.5f);
                    Dust chip = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(14f, 14f), index % 2 == 0 ? DustID.Torch : DustID.IchorTorch,
                        velocity, 35, default, Main.rand.NextFloat(1.1f, 1.5f));
                    chip.noGravity = true;
                }
                return;
            }

            SpawnShotDownBurst(NPC.Center);
        }

        /// <summary>The comet shot out of the air: it cracks, flares and collapses into falling cinders and ash.
        /// Pure dust - no projectiles, nothing that can hurt. Distinct from the detonation (no 6-way ring, no shards).</summary>
        internal static void SpawnShotDownBurst(Vector2 center)
        {
            SoundEngine.PlaySound(SoundID.Shatter with { Pitch = 0.2f, Volume = 0.8f }, center);
            SoundEngine.PlaySound(SoundID.Item74 with { Pitch = -0.3f, Volume = 0.55f }, center);
            SpawnDetonationBurst(center, 1.5f);

            // White-gold flash at the core.
            for (int index = 0; index < 18; index++)
            {
                Dust flash = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(12f, 12f), DustID.AncientLight,
                    Main.rand.NextVector2Circular(2.5f, 2.5f), 0, new Color(255, 240, 180), Main.rand.NextFloat(1.2f, 1.7f));
                flash.noGravity = true;
            }

            // Cracked shell: a jagged ring of flame flung outward.
            for (int index = 0; index < 32; index++)
            {
                float angle = MathHelper.TwoPi * index / 32f + Main.rand.NextFloat(-0.08f, 0.08f);
                Vector2 velocity = angle.ToRotationVector2() * Main.rand.NextFloat(5f, 8.5f);
                Dust shell = Dust.NewDustPerfect(center + velocity * 2f, index % 3 == 0 ? DustID.IchorTorch : DustID.Torch,
                    velocity, 30, default, Main.rand.NextFloat(1.4f, 2f));
                shell.noGravity = true;
            }

            // Dying cinders that arc up and rain down under gravity.
            for (int index = 0; index < 26; index++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-4f, 4f), -Main.rand.NextFloat(1.5f, 5.5f));
                Dust cinder = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(10f, 10f), DustID.Torch,
                    velocity, 40, default, Main.rand.NextFloat(1.1f, 1.5f));
                cinder.noGravity = false;
            }

            // Ash cloud left hanging where it was.
            for (int index = 0; index < 12; index++)
            {
                Dust ash = Dust.NewDustPerfect(center + Main.rand.NextVector2Circular(18f, 18f), DustID.Smoke,
                    Main.rand.NextVector2Circular(1.6f, 1.6f), 150, new Color(70, 46, 44), Main.rand.NextFloat(0.8f, 1f));
                ash.fadeIn = Main.rand.NextFloat(1.5f, 1.9f);
                ash.noGravity = true;
                ash.noLight = true;
            }

            Lighting.AddLight(center, 1.8f, 1f, 0.35f);
        }
    }
}
