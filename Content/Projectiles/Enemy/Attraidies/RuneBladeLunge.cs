using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.Content.Projectiles.Enemy.Attraidies
{
    // Spec: the Rune Blade sprite (56x56, tip upper-right, grip (9,47)) drawn RuneBladeConjuration.Reach long.
    // Forms in front of its caster aimed at the target and trembles for 60t: it tracks the target for 40t, then locks
    // with a white flash and trembles harder for the last 20t. It then flies alone, grip first in line behind the tip,
    // to 80px past where the target stood at the lock, easing out over 16-34t (about 18px/t average). Live for the whole
    // flight. It then hangs 14t harmless and dissolves over 16t. ai[0] = caster, ai[1] = target player, ai[2] = age.
    // Spectral like the cut blade: deliberately passes through tiles.
    public class RuneBladeLunge : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Items.Weapons.Melee.Broadswords.RuneBlade));

        public const int TrembleTicks = 60;
        private const int LockTick = 40;
        private const int FormTicks = 8;
        private const int HangTicks = 14;
        private const int FadeTicks = 16;
        private const int MinFlightTicks = 16;
        private const int MaxFlightTicks = 34;
        private const float FlightPxPerTick = 18f;
        private const float Overshoot = 80f;
        private const float TrackTurnRate = 0.09f;
        private const float HiltLength = 14f;

        // Where the grip forms, from the caster's centre: ahead of him at chest height.
        public const float FormDistance = 52f;
        public const float FormLift = -8f;

        private static readonly Color SparkColor = new Color(215, 240, 255);
        private static readonly Color HazeColor = new Color(60, 105, 170);

        // Written by the server at the lock and synced, so every machine flies the same path.
        private bool locked;
        private bool ending;
        private Vector2 launchStart;
        private Vector2 travel;
        private int flightTicks = MinFlightTicks;

        // Visual only: where the grip was last tick, for the trail and the swept hit test.
        private Vector2 previousGrip;
        private bool born;

        private float Age => Projectile.ai[2];
        private int FlightEnd => TrembleTicks + flightTicks;
        private bool Flying => locked && Age > TrembleTicks && Age <= FlightEnd;

        public override void SetDefaults()
        {
            Projectile.width = 12;
            Projectile.height = 12;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = TrembleTicks + MaxFlightTicks + HangTicks + FadeTicks + 10;
            Projectile.alpha = 255;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override bool ShouldUpdatePosition() => false;

        public override bool? CanDamage() => Flying && !ending ? null : false;

        public override void AI()
        {
            previousGrip = Projectile.Center;
            bool justBorn = !born;
            born = true;

            int casterIndex = (int)Projectile.ai[0];
            int targetIndex = (int)Projectile.ai[1];
            Player target = Main.player[targetIndex];
            bool casterValid = casterIndex >= 0 && casterIndex < Main.maxNPCs && Main.npc[casterIndex].active
                && Main.npc[casterIndex].ModNPC is IRuneBladeCaster caster && caster.RuneBladeChannelActive;

            // Before launch the blade is the caster's: losing him (death, a phase change) dissolves it harmlessly.
            if (!locked || Age < TrembleTicks)
            {
                if (!casterValid && !ending && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    ending = true;
                    Projectile.timeLeft = Math.Min(Projectile.timeLeft, FadeTicks);
                    Projectile.netUpdate = true;
                }
            }

            if (!ending)
            {
                Projectile.ai[2]++;
            }

            if (!locked && !ending && casterValid)
            {
                // Hold beside the caster and swing the tip toward the target, at most 0.09 rad a tick.
                NPC casterNPC = Main.npc[casterIndex];
                Projectile.Center = casterNPC.Center + new Vector2(casterNPC.direction * FormDistance, FormLift);

                float wanted = (target.Center - Projectile.Center).ToRotation();
                if (justBorn)
                {
                    Projectile.rotation = wanted;
                }

                float turn = MathHelper.Clamp(MathHelper.WrapAngle(wanted - Projectile.rotation), -TrackTurnRate, TrackTurnRate);
                Projectile.rotation += turn;
                previousGrip = Projectile.Center;

                if (Age >= LockTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    // Lock: snap onto the target, and solve the flight to 80px past where they stand now.
                    Vector2 toTarget = target.Center - Projectile.Center;
                    Vector2 direction = toTarget.SafeNormalize(Vector2.UnitX * casterNPC.direction);
                    float distance = toTarget.Length() + Overshoot;

                    Projectile.rotation = direction.ToRotation();
                    launchStart = Projectile.Center;
                    travel = direction * distance;
                    flightTicks = (int)MathHelper.Clamp(distance / FlightPxPerTick, MinFlightTicks, MaxFlightTicks);
                    locked = true;
                    Projectile.netUpdate = true;
                }
            }

            if (locked && Age > TrembleTicks)
            {
                // Cubic ease-out: starts at three times its average speed and settles into the end point.
                float flightProgress = MathHelper.Clamp((Age - TrembleTicks) / flightTicks, 0f, 1f);
                float remaining = 1f - flightProgress;
                float eased = 1f - remaining * remaining * remaining;
                Projectile.Center = launchStart + travel * eased;
                Projectile.rotation = travel.ToRotation();
            }

            // Fully formed after 8 ticks; fades over the last 16 of its life.
            float forming = MathHelper.Clamp(Age / FormTicks, 0f, 1f);
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            Projectile.alpha = 255 - (int)(205f * forming * fade);

            // After the hang, cut the remaining life down to the dissolve.
            if (locked && !ending && Age > FlightEnd + HangTicks && Main.netMode != NetmodeID.MultiplayerClient)
            {
                ending = true;
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, FadeTicks);
                Projectile.netUpdate = true;
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 bladeDirection = Projectile.rotation.ToRotationVector2();
            Vector2 tip = Projectile.Center + bladeDirection * RuneBladeConjuration.Reach;
            Lighting.AddLight(tip, IllusionRuneBlade.Blue.ToVector3() * 0.5f * fade);

            if (justBorn)
            {
                BladeBurst(30, 16, 10);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.7f, Pitch = 0.1f }, Projectile.Center);
            }

            if (!ending && Age <= TrembleTicks)
            {
                TrembleDust(bladeDirection);
            }

            if (Age == LockTick)
            {
                SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.8f, Pitch = 0.4f }, tip);
                for (int i = 0; i < 18; i++)
                {
                    Dust flash = Dust.NewDustPerfect(tip, DustID.TintableDustLighted, Main.rand.NextVector2CircularEdge(4f, 4f), 0, SparkColor, Main.rand.NextFloat(0.8f, 1.2f));
                    flash.noGravity = true;
                }
            }

            if (locked && Age == TrembleTicks + 1)
            {
                // Launch snap: thrown back off the hilt as the blade leaves.
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.8f, Pitch = 0.2f }, Projectile.Center);
                for (int i = 0; i < 16; i++)
                {
                    Vector2 velocity = -bladeDirection.RotatedBy(Main.rand.NextFloat(-0.6f, 0.6f)) * Main.rand.NextFloat(3f, 8f);
                    Dust snap = Dust.NewDustPerfect(Projectile.Center, DustID.TintableDustLighted, velocity, 30, IllusionRuneBlade.Blue, Main.rand.NextFloat(0.9f, 1.4f));
                    snap.noGravity = true;
                }
            }

            if (Flying)
            {
                FlightDust(bladeDirection);
            }

            if (locked && Age == FlightEnd + 1)
            {
                ArrivalBurst(tip, bladeDirection);
            }

            // Dissolve: motes lift off the whole blade while it fades.
            if (Projectile.timeLeft <= FadeTicks)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 point = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
                    Dust mote = Dust.NewDustPerfect(point, DustID.TintableDustLighted, new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(0.6f, 2f)), 45, IllusionRuneBlade.Blue, Main.rand.NextFloat(0.9f, 1.3f));
                    mote.noGravity = true;
                }
            }
        }

        // Tell: motes stream in from both sides, ramping 2 -> 4 a tick toward launch, plus a glint every tick.
        private void TrembleDust(Vector2 bladeDirection)
        {
            float progress = MathHelper.Clamp(Age / TrembleTicks, 0f, 1f);
            Vector2 sideways = new Vector2(-bladeDirection.Y, bladeDirection.X);
            int gatherCount = 2 + (int)(progress * 2f);

            for (int i = 0; i < gatherCount; i++)
            {
                Vector2 bladePoint = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
                float side = Main.rand.NextBool() ? 1f : -1f;
                Vector2 offset = sideways * side * Main.rand.NextFloat(16f, 34f);
                Dust mote = Dust.NewDustPerfect(bladePoint + offset, DustID.TintableDustLighted, -offset * 0.09f, 45, IllusionRuneBlade.Blue, Main.rand.NextFloat(0.9f, 1.3f));
                mote.noGravity = true;
            }

            Vector2 glintPoint = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
            Dust glint = Dust.NewDustPerfect(glintPoint, DustID.TintableDustLighted, Main.rand.NextVector2Circular(0.6f, 0.6f), 0, SparkColor, Main.rand.NextFloat(0.5f, 0.85f));
            glint.noGravity = true;
        }

        // Travel: motes fill the sweep between last tick's blade and this one, tip-heavy. One body mote per 5px of travel
        // (peak travel is about 50px a tick), a spark per 12px, and a haze puff every other tick behind the hilt.
        private void FlightDust(Vector2 bladeDirection)
        {
            float step = Vector2.Distance(previousGrip, Projectile.Center);
            int bodyCount = 2 + (int)Math.Ceiling(step / 5f);
            int sparkCount = 1 + (int)Math.Ceiling(step / 12f);

            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 grip = Vector2.Lerp(previousGrip, Projectile.Center, Main.rand.NextFloat());
                float along = Main.rand.NextFloat();
                Vector2 point = grip + bladeDirection * RuneBladeConjuration.Reach * (1f - 0.6f * along * along);
                int dustType = i % 3 == 0 ? DustID.BlueTorch : DustID.TintableDustLighted;
                Dust body = Dust.NewDustPerfect(point, dustType, -bladeDirection * Main.rand.NextFloat(0.5f, 2f) + Main.rand.NextVector2Circular(0.8f, 0.8f), 40, IllusionRuneBlade.Blue, Main.rand.NextFloat(0.95f, 1.4f));
                body.noGravity = true;
            }

            for (int i = 0; i < sparkCount; i++)
            {
                Vector2 grip = Vector2.Lerp(previousGrip, Projectile.Center, Main.rand.NextFloat());
                Vector2 point = grip + bladeDirection * RuneBladeConjuration.Reach * Main.rand.NextFloat(0.85f, 1f);
                Dust spark = Dust.NewDustPerfect(point, DustID.TintableDustLighted, bladeDirection.RotatedBy(Main.rand.NextFloat(-0.5f, 0.5f)) * Main.rand.NextFloat(2f, 5f), 0, SparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            if ((int)Age % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(Projectile.Center, DustID.Smoke, -bladeDirection * Main.rand.NextFloat(0.4f, 1.2f), 150, HazeColor, Main.rand.NextFloat(0.55f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        // The blade stops dead in the air: a cone of blue carried on past the tip, fast sparks and a slow haze.
        private void ArrivalBurst(Vector2 tip, Vector2 bladeDirection)
        {
            SoundEngine.PlaySound(SoundID.DD2_MonkStaffGroundImpact with { Volume = 0.7f, Pitch = 0.4f }, tip);
            Lighting.AddLight(tip, IllusionRuneBlade.Blue.ToVector3() * 1.2f);

            for (int i = 0; i < 32; i++)
            {
                Vector2 velocity = bladeDirection.RotatedBy(Main.rand.NextFloat(-0.8f, 0.8f)) * Main.rand.NextFloat(2f, 8f);
                int dustType = i % 3 == 0 ? DustID.BlueTorch : DustID.TintableDustLighted;
                Dust body = Dust.NewDustPerfect(tip, dustType, velocity, 40, IllusionRuneBlade.Blue, Main.rand.NextFloat(1f, 1.55f));
                body.noGravity = true;
            }

            for (int i = 0; i < 18; i++)
            {
                Vector2 velocity = bladeDirection.RotatedBy(Main.rand.NextFloat(-0.5f, 0.5f)) * Main.rand.NextFloat(7f, 13f);
                Dust spark = Dust.NewDustPerfect(tip, DustID.TintableDustLighted, velocity, 0, SparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 10; i++)
            {
                Dust haze = Dust.NewDustPerfect(tip, DustID.Smoke, Main.rand.NextVector2Circular(1.5f, 1.5f), 150, HazeColor, Main.rand.NextFloat(0.55f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        // Birth and breakup: three layers scattered along the whole blade.
        private void BladeBurst(int bodyCount, int sparkCount, int hazeCount)
        {
            Vector2 bladeDirection = Projectile.rotation.ToRotationVector2();

            for (int i = 0; i < bodyCount + sparkCount + hazeCount; i++)
            {
                Vector2 point = Projectile.Center + bladeDirection * Main.rand.NextFloat(8f, RuneBladeConjuration.Reach);

                if (i < bodyCount)
                {
                    Dust body = Dust.NewDustPerfect(point, DustID.TintableDustLighted, Main.rand.NextVector2Circular(3f, 3f), 45, IllusionRuneBlade.Blue, Main.rand.NextFloat(0.95f, 1.5f));
                    body.noGravity = true;
                }
                else if (i < bodyCount + sparkCount)
                {
                    Dust spark = Dust.NewDustPerfect(point, DustID.TintableDustLighted, Main.rand.NextVector2CircularEdge(5f, 5f), 0, SparkColor, Main.rand.NextFloat(0.55f, 0.9f));
                    spark.noGravity = true;
                }
                else
                {
                    Dust haze = Dust.NewDustPerfect(point, DustID.Smoke, Main.rand.NextVector2Circular(1f, 1f), 150, HazeColor, Main.rand.NextFloat(0.55f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.3f, 1.6f);
                    haze.noGravity = true;
                    haze.noLight = true;
                }
            }
        }

        // The blade's line from hilt to tip, swept from last tick's grip to this one in 8px steps, so a 50px tick leaves no gap.
        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (!Flying || ending)
            {
                return false;
            }

            Vector2 bladeDirection = Projectile.rotation.ToRotationVector2();
            float step = Vector2.Distance(previousGrip, Projectile.Center);
            int samples = Math.Max(1, (int)Math.Ceiling(step / 8f));

            for (int i = 0; i <= samples; i++)
            {
                Vector2 grip = Vector2.Lerp(previousGrip, Projectile.Center, i / (float)samples);
                float collisionPoint = 0f;
                bool hit = Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                    grip + bladeDirection * HiltLength, grip + bladeDirection * RuneBladeConjuration.Reach, 12f, ref collisionPoint);

                if (hit)
                {
                    return true;
                }
            }

            return false;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D sword = TextureAssets.Projectile[Type].Value;
            Vector2 grip = new Vector2(9f, 47f);
            SpriteEffects swordFlip = SpriteEffects.None;
            float swordRotation = Projectile.rotation + MathHelper.PiOver4;

            // Pointing leftward, mirror the sheet so the edge stays on top.
            if (Math.Cos(Projectile.rotation) < 0)
            {
                swordFlip = SpriteEffects.FlipHorizontally;
                grip.X = sword.Width - 9f;
                swordRotation = Projectile.rotation - MathHelper.Pi * 1.25f;
            }

            // The tremble: a sideways shake, 1px at first and 4px after the lock. Draw-only, so the hitbox never shakes.
            Vector2 shake = Vector2.Zero;
            if (!locked || Age <= TrembleTicks)
            {
                float amplitude = 1f + 1.5f * MathHelper.Clamp(Age / LockTick, 0f, 1f);
                if (Age >= LockTick)
                {
                    amplitude = 4f;
                }

                Vector2 sideways = new Vector2(-(float)Math.Sin(Projectile.rotation), (float)Math.Cos(Projectile.rotation));
                shake = sideways * (float)Math.Sin(Age * 2.3f) * amplitude;
            }

            Main.EntitySpriteDraw(sword, Projectile.Center + shake - Main.screenPosition, null,
                Color.White * ((255f - Projectile.alpha) / 255f), swordRotation, grip,
                RuneBladeConjuration.Reach / 64.35f, swordFlip);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            if (!Main.dedServ)
            {
                BladeBurst(24, 12, 8);
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(locked);
            writer.Write(ending);
            writer.WriteVector2(launchStart);
            writer.WriteVector2(travel);
            writer.Write((byte)flightTicks);
            writer.Write((short)Projectile.timeLeft);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            locked = reader.ReadBoolean();
            ending = reader.ReadBoolean();
            launchStart = reader.ReadVector2();
            travel = reader.ReadVector2();
            flightTicks = reader.ReadByte();
            Projectile.timeLeft = reader.ReadInt16();
        }
    }
}
