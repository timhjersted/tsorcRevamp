using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.NPCs.Bosses.Demons;

namespace tsorcRevamp.Content.Projectiles.Enemy.DemonFamily
{
    /// <summary>Which demon fired a shot. Passed to both demon projectiles in ai[0]; picks dust, light and the on-hit debuff.</summary>
    public enum DemonTier : byte
    {
        Oolacile = 0, // early pre-HM boss: orange torch fire, On Fire
        Defiled = 1,  // late pre-HM boss: black flame with pink accents, Curse buildup
        Ancient = 2,  // SHM elite: bright red flame with black smoke, Destined Death + Abyss
    }

    /// <summary>
    /// The demon family's element per tier: dust, light, and what a hit does to the player. Shared by the demons'
    /// contact hits (NPCs/Bosses/Demons/DemonBase.cs) and both projectiles below, so one tier's debuff can't drift between them.
    /// </summary>
    public static class DemonElement
    {
        public const int CurseDurationTicks = 300 * 60;
        public const int DestinedDeathTicks = 10 * 60;
        public const int AbyssTicks = 30 * 60;

        /// <summary>The flame body. T2's black flame is Wraith (54) smoke; T3's red is RedTorch (60).</summary>
        public static int FlameDust(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return DustID.Wraith;
            }

            if (tier == DemonTier.Ancient)
            {
                return DustID.RedTorch;
            }

            return DustID.Torch;
        }

        /// <summary>The second colour, used sparingly. T2's pink is spawned through CurseBuildup.SpawnAccentDust instead (see SpawnAccent).</summary>
        public static int AccentDust(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return DustID.PinkTorch;
            }

            if (tier == DemonTier.Ancient)
            {
                return DustID.Wraith;
            }

            return DustID.OrangeTorch;
        }

        /// <summary>Lighting.AddLight colour at full strength. T2 glows a dim pink so its black flame still reads in the dark.</summary>
        public static Vector3 LightColor(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return new Vector3(0.45f, 0.12f, 0.32f);
            }

            if (tier == DemonTier.Ancient)
            {
                return new Vector3(0.95f, 0.08f, 0.08f);
            }

            return new Vector3(0.9f, 0.5f, 0.12f);
        }

        // Defiled's breath builds Blight; give its tell and moving flames the supplied sprite's pale-gold light.
        public static Vector3 BreathLightColor(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return new Vector3(0.45f, 0.36f, 0.15f);
            }

            return LightColor(tier);
        }

        /// <summary>The tint used for the body flash, the commit flash and the despawn text.</summary>
        public static Color TintColor(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return Color.HotPink;
            }

            if (tier == DemonTier.Ancient)
            {
                return Color.Red;
            }

            return Color.OrangeRed;
        }

        /// <summary>
        /// DemonFireball.fx palette: dark = outer body, mid = heat band, core = hot centre. T2/T3 bodies are near-black so
        /// the ball reads as black flame (premultiplied alpha darkens the background); T1 stays orange -> yellow.
        /// </summary>
        public static void FireballPalette(DemonTier tier, out Vector3 dark, out Vector3 mid, out Vector3 core)
        {
            if (tier == DemonTier.Defiled)
            {
                dark = new Vector3(0.05f, 0.01f, 0.04f);
                mid = new Vector3(0.80f, 0.10f, 0.50f);
                core = new Vector3(0.45f, 0.30f, 0.40f);
                return;
            }

            if (tier == DemonTier.Ancient)
            {
                dark = new Vector3(0.06f, 0.00f, 0.00f);
                mid = new Vector3(1.00f, 0.06f, 0.02f);
                core = new Vector3(0.50f, 0.25f, 0.12f);
                return;
            }

            dark = new Vector3(0.78f, 0.12f, 0.00f);
            mid = new Vector3(0.30f, 0.35f, 0.02f);
            core = new Vector3(0.35f, 0.32f, 0.12f);
        }

        /// <summary>
        /// One accent mote. T2 goes through CurseBuildup.SpawnAccentDust — untinted PinkTorch, the mod's colour code for
        /// "this builds curse" — so the Defiled Demon's fire matches the curse burst on the player exactly.
        /// </summary>
        public static Dust SpawnAccent(DemonTier tier, Vector2 position, int width, int height, Vector2 velocity, float scale)
        {
            if (tier == DemonTier.Defiled)
            {
                return CurseBuildup.SpawnAccentDust(position, width, height, velocity, scale);
            }

            Dust accent = Dust.NewDustDirect(position, width, height, AccentDust(tier), 0f, 0f, 100, default, scale);
            accent.noGravity = true;
            accent.velocity = velocity;
            return accent;
        }

        // Blight breath uses gold flecks in its black smoke; other attacks retain their existing status colours.
        public static Dust SpawnBreathAccent(DemonTier tier, Vector2 position, int width, int height, Vector2 velocity, float scale)
        {
            if (tier != DemonTier.Defiled)
            {
                return SpawnAccent(tier, position, width, height, velocity, scale);
            }

            Dust accent = Dust.NewDustDirect(position, width, height, DustID.YellowTorch, 0f, 0f, 100, default, scale);
            accent.noGravity = true;
            accent.velocity = velocity;
            return accent;
        }

        // Smoke that outlives a burst, tinted towards the tier so it never reads as plain grey.
        public static Color HazeColor(DemonTier tier)
        {
            if (tier == DemonTier.Defiled)
            {
                return new Color(44, 26, 40);
            }

            if (tier == DemonTier.Ancient)
            {
                return new Color(46, 18, 18);
            }

            return new Color(74, 48, 34);
        }

        /// <summary>
        /// Travel dust for one tick of a moving flame: body motes spread along the last velocity step (so the gap between
        /// them is speed / bodyCount px), one or two small bright sparks, and slow haze every third call. Client only.
        /// </summary>
        public static void SpawnTrail(DemonTier tier, Vector2 center, Vector2 velocity, float radius, int bodyCount, float fade)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = FlameDust(tier);
            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 alongStep = center - velocity * ((i + Main.rand.NextFloat()) / bodyCount);
                Vector2 spot = alongStep + Main.rand.NextVector2Circular(radius, radius);
                Vector2 drift = -velocity * 0.12f + Main.rand.NextVector2Circular(0.6f, 0.6f);

                if (i == bodyCount - 1)
                {
                    // The second hue: one mote in each tick's group, so the trail never reads as one flat colour.
                    SpawnAccent(tier, spot - new Vector2(2f), 4, 4, drift, Main.rand.NextFloat(0.95f, 1.3f) * fade);
                    continue;
                }

                Dust body = Dust.NewDustPerfect(spot, flameDust, drift, 45, default, Main.rand.NextFloat(1.05f, 1.5f) * fade);
                body.noGravity = true;
                body.noLight = flameDust == DustID.Wraith;
            }

            int sparkCount = Main.rand.Next(1, 3);
            for (int i = 0; i < sparkCount; i++)
            {
                SpawnSpark(tier, center - velocity * Main.rand.NextFloat(), velocity * Main.rand.NextFloat(0.1f, 0.35f) + Main.rand.NextVector2Circular(1.4f, 1.4f), fade);
            }

            if (Main.rand.NextBool(3))
            {
                SpawnHaze(tier, center + Main.rand.NextVector2Circular(radius, radius), -velocity * 0.05f);
            }
        }

        /// <summary>One small, fast, bright mote: the foreground layer of every demon fire effect.</summary>
        public static void SpawnSpark(DemonTier tier, Vector2 position, Vector2 velocity, float strength)
        {
            int sparkDust = DustID.YellowTorch;
            if (tier == DemonTier.Defiled)
            {
                sparkDust = DustID.PinkTorch;
            }
            else if (tier == DemonTier.Ancient)
            {
                sparkDust = DustID.RedTorch;
            }

            Dust spark = Dust.NewDustPerfect(position, sparkDust, velocity, 10, Color.White, Main.rand.NextFloat(0.55f, 0.95f) * strength);
            spark.noGravity = true;
        }

        /// <summary>One slow puff that grows after it spawns (fadeIn above its spawn scale), so a burst never ends on a hard cut.</summary>
        public static void SpawnHaze(DemonTier tier, Vector2 position, Vector2 velocity)
        {
            Dust haze = Dust.NewDustPerfect(position, DustID.Smoke, velocity + Main.rand.NextVector2Circular(0.7f, 0.7f), 150, HazeColor(tier), Main.rand.NextFloat(0.55f, 0.8f));
            haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
            haze.noGravity = true;
            haze.noLight = true;
        }

        /// <summary>
        /// A fire burst in three layers: coloured body, half as many faster bright sparks, a quarter slow haze. bodyCount 30 is
        /// a normal impact. Max scale 1.6 x 1.2 spawn jitter = 1.92. Client only.
        /// </summary>
        public static void SpawnBurst(DemonTier tier, Vector2 center, int bodyCount, float speed)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = FlameDust(tier);
            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Circular(speed, speed);
                if (i % 3 == 0)
                {
                    SpawnAccent(tier, center - new Vector2(3f), 6, 6, velocity, Main.rand.NextFloat(1f, 1.45f));
                    continue;
                }

                Dust body = Dust.NewDustPerfect(center + velocity, flameDust, velocity, 45, default, Main.rand.NextFloat(1.05f, 1.6f));
                body.noGravity = true;
                body.noLight = flameDust == DustID.Wraith;
            }

            int sparkCount = Math.Max(3, bodyCount / 2);
            for (int i = 0; i < sparkCount; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                SpawnSpark(tier, center, direction * speed * Main.rand.NextFloat(1.1f, 1.9f), 1f);
            }

            int hazeCount = Math.Max(2, bodyCount / 4);
            for (int i = 0; i < hazeCount; i++)
            {
                SpawnHaze(tier, center + Main.rand.NextVector2Circular(8f, 8f), Main.rand.NextVector2Circular(1.4f, 1.4f));
            }
        }

        /// <summary>
        /// The tier's debuff for one hit. Called from OnHitPlayer hooks, which run on the hit player's own machine, so
        /// AddBuff / ApplyExplicit there syncs normally (unlike the old T3 server-side Abyss on cast).
        /// onFireTicks is T1's On Fire duration; curseAmount is T2's buildup. T3 always adds one Destined Death stack
        /// (each AddBuff re-application is +1 stack, max 12) and refreshes Abyss to 30s.
        /// </summary>
        public static void ApplyHitDebuff(Player target, DemonTier tier, int onFireTicks, int curseAmount)
        {
            if (tier == DemonTier.Oolacile)
            {
                target.AddBuff(BuffID.OnFire, onFireTicks);
                return;
            }

            if (tier == DemonTier.Defiled)
            {
                CurseBuildup.ApplyExplicit(target, curseAmount, CurseDurationTicks);
                return;
            }

            target.AddBuff(ModContent.BuffType<DestinedDeath>(), DestinedDeathTicks);
            target.AddBuff(ModContent.BuffType<Abyss>(), AbyssTicks);
        }
    }

    // One puff of a demon's breath. Tier-coloured dust (ai[0]), plus a spinning flame sprite matching its element.
    // Dust grows 0.6x → 1.4x over its life at constant speed,
    // so default reach is Speed x LifetimeTicks (450px; Blight lasts 30 ticks longer), and thins over the last FadeTicks
    // instead of popping. Stops on tiles. Pierces the player (a stream, not a bolt): its 40t post-hit immunity spaces hits.
    // T1 hits inflict On Fire 4s; T3 hits add Destined Death +1 and Abyss 30s. T2 uses BlightBreath's exposure clock.
    public class DemonBreath : ModProjectile
    {
        public const float Speed = 9f;
        public const int LifetimeTicks = 50;
        public const float LongSweepMode = 1f;
        private const int FadeTicks = 14;
        private const int OnFireTicks = 4 * 60;
        private const int CurseAmount = 10;

        // Intentional sharing: restore the original Oolacile flame art without changing the shared FireBreath projectile.
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(FireBreath));

        protected virtual DemonTier Tier => (DemonTier)(int)Projectile.ai[0];

        protected virtual int PuffLifetimeTicks
        {
            get
            {
                if (Tier == DemonTier.Ancient && Projectile.ai[1] == LongSweepMode)
                {
                    return LifetimeTicks * 2;
                }

                return LifetimeTicks;
            }
        }

        public override void OnSpawn(IEntitySource source)
        {
            // ai is assigned after SetDefaults. Apply the long second-wave lifetime here, before either machine advances the puff.
            Projectile.timeLeft = PuffLifetimeTicks;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Projectile.timeLeft);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            // A late join must inherit the remaining reach, rather than restarting a long puff at its current position.
            Projectile.timeLeft = reader.ReadInt32();
        }

        // The demons draw two flames per puff so the stream has no gaps. The Hellkite Drake's puffs inherit this class and turn it off.
        protected virtual bool DrawsSecondFlame => true;

        public override void SetDefaults()
        {
            Projectile.width = 24;
            Projectile.height = 24;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = true;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = PuffLifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void AI()
        {
            DemonTier tier = Tier;
            int lifetime = PuffLifetimeTicks;
            float age = lifetime - Projectile.timeLeft;
            float growth = MathHelper.Clamp(age / lifetime, 0f, 1f);
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            float scale = MathHelper.Lerp(0.6f, 1.4f, growth);

            Lighting.AddLight(Projectile.Center, DemonElement.BreathLightColor(tier) * fade);

            if (Main.dedServ)
            {
                return;
            }

            Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Vector2 sideways = new Vector2(-forward.Y, forward.X);
            int flameDust = DemonElement.FlameDust(tier);

            // Body: two flames per tick (one while thinning). The second is smaller and wider so they never stack into one blob.
            int flameCount = 2;
            if (fade < 1f)
            {
                flameCount = 1;
            }

            for (int i = 0; i < flameCount; i++)
            {
                Vector2 spot = Projectile.Center + Main.rand.NextVector2Circular(8f * scale, 8f * scale);
                float bodyScale = 2.2f * scale * fade + 0.4f;

                if (i == 1)
                {
                    bodyScale *= 0.62f;
                }

                Vector2 bodyVelocity = Projectile.velocity * 0.35f + sideways * Main.rand.NextFloat(-0.8f, 0.8f);
                Dust flame = Dust.NewDustPerfect(spot, flameDust, bodyVelocity, 60, default, bodyScale);
                flame.noGravity = true;
            }

            // Fine fast motes that outrun the body and break its silhouette up (FireBreath's foreground layer).
            Vector2 fineSpot = Projectile.Center + sideways * Main.rand.NextFloat(-9f, 9f);
            Vector2 fineVelocity = forward * Main.rand.NextFloat(1.4f, 3.6f) + sideways * Main.rand.NextFloat(-1.1f, 1.1f);
            Dust fine = Dust.NewDustPerfect(fineSpot, flameDust, fineVelocity, 120, default, Main.rand.NextFloat(0.5f, 0.95f) * fade);
            fine.noGravity = true;

            // Accent: T1 trailing orange ember, T2 Blight-gold, T3 black smoke.
            if (Main.rand.NextBool(3))
            {
                Vector2 accentVelocity = -forward * Main.rand.NextFloat(0.3f, 1.2f);
                DemonElement.SpawnBreathAccent(tier, Projectile.position, Projectile.width, Projectile.height, accentVelocity, 1.3f * scale * fade);
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            // All three flame sprites are one 38x36 frame, with no leading edge; they tumble inside the dust stream.
            // Fit the sprite core to the 24px hitbox, grow in over 4 ticks and share the dust's 14-tick fade.
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            if (Tier == DemonTier.Ancient)
            {
                int spriteType = ModContent.ProjectileType<DestinedDeathBreath>();
                texture = TextureAssets.Projectile[spriteType].Value;
            }

            float age = PuffLifetimeTicks - Projectile.timeLeft;
            float growth = MathHelper.Clamp((age + 1f) / 4f, 0f, 1f);
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            float drawScale = Projectile.width / (float)texture.Width * growth;

            // Derive phase and spin from identity so clients need no random rolls or extra synced fields.
            float spinDirection = 1f;
            if ((Projectile.identity & 1) == 0)
            {
                spinDirection = -1f;
            }

            float startingAngle = Projectile.identity * 2.399963f;
            float rotation = startingAngle + age * 0.20f * spinDirection;
            Vector2 drawPosition = Projectile.Center - Main.screenPosition;
            Vector2 origin = texture.Size() * 0.5f;
            Color drawColor = Color.White * fade;

            if (DrawsSecondFlame)
            {
                // Puffs leave 3 ticks x 9 px = 27px apart but draw 24px wide. A second flame half a gap behind, offset to one side
                // and spinning the other way, closes the stream. Both swell 1.0 -> 1.35x over life, like the dust around them.
                drawScale *= MathHelper.Lerp(1f, 1.35f, MathHelper.Clamp(age / PuffLifetimeTicks, 0f, 1f));
                Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitX);
                Vector2 sideways = new Vector2(-forward.Y, forward.X);
                Vector2 secondPosition = drawPosition - forward * 13.5f + sideways * 5f * spinDirection;
                float secondRotation = startingAngle + 1.9f - age * 0.16f * spinDirection;
                Main.EntitySpriteDraw(texture, secondPosition, null, drawColor, secondRotation, origin, drawScale, SpriteEffects.None, 0f);
            }

            Main.EntitySpriteDraw(texture, drawPosition, null, drawColor, rotation, origin, drawScale, SpriteEffects.None, 0f);
            return false;
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            // A small smoky gutter wherever it ends (wall, timeout). Deliberately light: a stream ends ~20 puffs a second.
            int flameDust = DemonElement.FlameDust(Tier);
            for (int i = 0; i < 6; i++)
            {
                // dust-lint: ok
                Dust smoke = Dust.NewDustDirect(Projectile.position, Projectile.width, Projectile.height, flameDust, 0f, 0f, 120, default, 1.2f);
                smoke.noGravity = true;
                smoke.velocity *= 0.6f;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            DemonElement.ApplyHitDebuff(target, Tier, OnFireTicks, CurseAmount);
        }
    }

    // Every fireball a demon throws. ai[0] = DemonTier, ai[1] = mode:
    //   ModeLob   (0) — Cinder Lob. Falls at Gravity px/tick²; the demon solves its launch to land on / past the player.
    //                   The Oolacile Demon's lobs bounce twice off floors (the old vanilla Fireball's behaviour) before bursting.
    //   ModeHeavy (1) — Long-range punisher. Same ballistic flight, twice the size and burst; never bounces.
    //                   Bursts into SplashCount small embers where it lands.
    //   ModeFountain (2) — Fire Fountain shell (T2). Rises and hangs at its apex until tick ai[2]. FountainLockTicks before that
    //                   the server locks the closest player's position (diveAim, synced) and the shell glints and turns its nose
    //                   to it; at ai[2] it dives on that spot and becomes an ordinary lob.
    //   ModeBolt  (3) — Doom Orb bolt (T3). Straight at BoltSpeed, no gravity.
    //   ModeSplash (4) — one ember thrown up by a burst punisher. Small, falls like a lob, no children.
    // No sprite: the ball is Effects/DemonFireball.fx in the tier palette, plus a light tier-dust trail and accent sparks,
    // so one class can be orange, black or red.
    // Every death (tile, player, timeout) plays a fire whoosh and the tier burst in OnKill; a timeout fades for FadeTicks first.
    // Debuff per hit: T1 On Fire 3s, T2 Curse +15 (heavy +20), T3 Destined Death +1 and Abyss 30s.
    public class DemonFireball : ModProjectile
    {
        public const float ModeLob = 0f;
        public const float ModeHeavy = 1f;
        public const float ModeFountain = 2f;
        public const float ModeBolt = 3f; // Doom Orb bolt (T3): no gravity, straight line
        public const float ModeSplash = 4f; // ember from a burst punisher
        public const float ModeHomingLob = 5f; // Defiled Cinder Lob: ballistic arc that lightly homes on/leads ai[2] player
        public const float BoltSpeed = 12f;
        public const float FountainDiveSpeed = 14f; // average px/t over the dive
        private const int FountainLockTicks = 15;   // aim is fixed this long before the dive, with a glint to say so
        private const int HomingLobMaxTicks = 65;   // stops steering after ~1.1s so a dodged shell curves past cleanly
        private const float HomingLobStopDistance = 56f;
        private const float HomingLobTurnRate = 0.036f;
        public const float Gravity = 0.2f;
        private const int HeavyHitboxSize = 32; // the drawn ball is 38x58; tiles still see the small box (TileCollideStyle)
        private const int SplashCount = 6;
        private const float SplashDamageFraction = 0.35f;
        public const int LifetimeTicks = 180;
        private const int FadeTicks = 15;
        private const int OolacileBounces = 2;
        private const int OnFireTicks = 3 * 60;
        private const int LobCurseAmount = 15;
        private const int HeavyCurseAmount = 20;

        // Shader quad size (px, before rotation): width across, length along the flight line.
        private static readonly Vector2 LobDrawSize = new Vector2(22f, 34f);
        private static readonly Vector2 HeavyDrawSize = new Vector2(38f, 58f);
        private static readonly Vector2 SplashDrawSize = new Vector2(14f, 22f);

        private Vector2 diveAim; // fountain shell's locked target; Zero until it locks

        private static Asset<Effect> fireballEffect;
        private static Asset<Texture2D> fireballNoise;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        private DemonTier Tier => (DemonTier)(int)Projectile.ai[0];

        private bool IsHeavy => Projectile.ai[1] == ModeHeavy;

        private bool IsSplash => Projectile.ai[1] == ModeSplash;

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.WriteVector2(diveAim);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            diveAim = reader.ReadVector2();
        }

        public override void SetDefaults()
        {
            Projectile.width = 18;
            Projectile.height = 18;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = 1;
            Projectile.tileCollide = true;
            Projectile.timeLeft = LifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void AI()
        {
            DemonTier tier = Tier;

            if (Projectile.ai[1] == ModeFountain)
            {
                // Fountain shell: rise under gravity, then freeze at the apex until its drop tick (ai[2], counted in
                // localAI[1] ticks since spawn). Glints in the tier accent for the last FountainGlintTicks.
                Projectile.localAI[1]++;
                float age = Projectile.localAI[1];
                float dropTick = Projectile.ai[2];

                // Hold the lifetime while it waits; a client that never hears the drop times out 60t late.
                if (age < dropTick + 60f)
                {
                    Projectile.timeLeft = LifetimeTicks;
                }

                if (Projectile.velocity.Y < 0f)
                {
                    Projectile.velocity.Y += Gravity;
                }
                else
                {
                    Projectile.velocity = Vector2.Zero;
                }

                // Lock: the server takes the closest player's position now and never updates it, so moving after the glint dodges.
                if (age == dropTick - FountainLockTicks)
                {
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        int closest = Player.FindClosest(Projectile.position, Projectile.width, Projectile.height);
                        diveAim = Main.player[closest].Center;
                        Projectile.netUpdate = true;
                    }

                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.35f, Pitch = 0.8f }, Projectile.Center);
                    }
                }

                // Dive: gravity is solved into the launch, so the shell lands ON the locked spot instead of falling short of it.
                // This tick moves without gravity, hence T - 1. From here it is an ordinary lob; netUpdate carries ai[1] and velocity.
                if (age >= dropTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Vector2 toAim = diveAim - Projectile.Center;
                    float diveTicks = Math.Max(10f, toAim.Length() / FountainDiveSpeed);
                    Projectile.velocity.X = toAim.X / diveTicks;
                    Projectile.velocity.Y = toAim.Y / diveTicks - Gravity * (diveTicks - 1f) * 0.5f;
                    Projectile.ai[1] = ModeLob;
                    Projectile.netUpdate = true;
                }

                Lighting.AddLight(Projectile.Center, DemonElement.LightColor(tier));

                if (Main.dedServ)
                {
                    return;
                }

                if (Projectile.velocity.LengthSquared() > 0.01f)
                {
                    DemonElement.SpawnTrail(tier, Projectile.Center, Projectile.velocity, 5f, 3, 1f);
                    return;
                }

                // Hanging: flames curl up round the shell every tick, and the last FountainLockTicks throw bright sparks off it.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 rim = Main.rand.NextVector2CircularEdge(9f, 9f);
                    Vector2 curl = new Vector2(-rim.Y, rim.X) * 0.09f + new Vector2(0f, -0.9f);
                    Dust hover = Dust.NewDustPerfect(Projectile.Center + rim, DemonElement.FlameDust(tier), curl, 45, default, Main.rand.NextFloat(1.05f, 1.45f));
                    hover.noGravity = true;
                }

                DemonElement.SpawnAccent(tier, Projectile.Center - new Vector2(7f), 14, 14, new Vector2(0f, -0.7f), Main.rand.NextFloat(0.9f, 1.25f));

                if (age >= dropTick - FountainLockTicks)
                {
                    DemonElement.SpawnSpark(tier, Projectile.Center, Main.rand.NextVector2CircularEdge(3.2f, 3.2f), 1.1f);
                    DemonElement.SpawnSpark(tier, Projectile.Center, Main.rand.NextVector2Circular(1.6f, 1.6f), 1.1f);
                }

                return;
            }

            if (IsHeavy && Projectile.width != HeavyHitboxSize)
            {
                Projectile.Resize(HeavyHitboxSize, HeavyHitboxSize);
            }

            // Defiled Cinder Lob: lightly bends its ballistic arc toward the target's current/led position.
            if (Projectile.ai[1] == ModeHomingLob)
            {
                Projectile.localAI[1]++;
                int age = (int)Projectile.localAI[1];
                int targetIndex = (int)Projectile.ai[2];
                bool targetValid = targetIndex >= 0 && targetIndex < Main.maxPlayers
                    && Main.player[targetIndex].active && !Main.player[targetIndex].dead;

                if (targetValid && age <= HomingLobMaxTicks)
                {
                    Player target = Main.player[targetIndex];
                    Vector2 toTarget = target.Center - Projectile.Center;
                    float distance = toTarget.Length();
                    if (distance > HomingLobStopDistance)
                    {
                        float speed = Math.Max(6f, Projectile.velocity.Length());
                        float leadTicks = MathHelper.Clamp(distance / speed * 0.4f, 0f, 16f);
                        Vector2 aimPoint = target.Center + target.velocity * leadTicks;
                        Vector2 toAim = aimPoint - Projectile.Center;
                        float remaining = MathHelper.Clamp(toAim.Length() / speed, 10f, 38f);
                        Vector2 desiredVelocity = new Vector2(
                            toAim.X / remaining,
                            toAim.Y / remaining - Gravity * remaining * 0.5f);
                        float maxSpeed = Math.Max(13f, speed);
                        if (desiredVelocity.Length() > maxSpeed)
                        {
                            desiredVelocity = desiredVelocity.SafeNormalize(Vector2.UnitX) * maxSpeed;
                        }

                        Projectile.velocity = Vector2.Lerp(Projectile.velocity, desiredVelocity, HomingLobTurnRate);
                    }

                    if (Main.netMode == NetmodeID.Server && age % 15 == 0)
                    {
                        Projectile.netUpdate = true;
                    }
                }
            }

            // Gravity before the engine's position += velocity, matching the demon's discrete launch solve. Bolts fly straight.
            if (Projectile.ai[1] != ModeBolt)
            {
                Projectile.velocity.Y += Gravity;
            }

            // Body motes per tick keep the gap along the path at or under ~4px at each mode's speed.
            float sizeScale = 1f;
            float trailRadius = 5f;
            int bodyCount = 3;
            if (IsHeavy)
            {
                sizeScale = 1.8f;
                trailRadius = 13f;
                bodyCount = 6;
            }
            else if (IsSplash)
            {
                sizeScale = 0.6f;
                trailRadius = 2f;
                bodyCount = 2;
            }

            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            Lighting.AddLight(Projectile.Center, DemonElement.LightColor(tier) * fade * sizeScale);
            DemonElement.SpawnTrail(tier, Projectile.Center, Projectile.velocity, trailRadius, bodyCount, fade);
            if (IsHeavy)
            {
                SpawnPunisherFlight(tier, fade);
            }
        }

        bool punisherFlared;

        // The punisher's extra weight, client only: a launch flare, a spinning flame corona, embers raining off
        // the bottom, sparks sprayed off the leading face and a thick smoke tail. All on top of the normal trail.
        void SpawnPunisherFlight(DemonTier tier, float fade)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = DemonElement.FlameDust(tier);
            Vector2 forward = Projectile.velocity.SafeNormalize(Vector2.UnitY);
            if (!punisherFlared)
            {
                punisherFlared = true;
                DemonElement.SpawnBurst(tier, Projectile.Center, 36, 4.2f);
                for (int i = 0; i < 18; i++)
                {
                    Vector2 jet = forward.RotatedByRandom(0.45f) * Main.rand.NextFloat(4f, 10f);
                    Dust flare = Dust.NewDustPerfect(Projectile.Center, flameDust, jet, 40, default, Main.rand.NextFloat(1.4f, 2f));
                    flare.noGravity = true;
                    flare.noLight = flameDust == DustID.Wraith;
                }
            }

            // Corona: three motes riding a ring that spins round the ball, thrown off tangentially.
            float spin = (float)Main.timeForVisualEffects * 0.22f + Projectile.identity;
            for (int i = 0; i < 3; i++)
            {
                Vector2 rim = (spin + MathHelper.TwoPi * i / 3f).ToRotationVector2();
                Vector2 spot = Projectile.Center + rim * Main.rand.NextFloat(16f, 22f);
                Vector2 tangent = new Vector2(-rim.Y, rim.X) * Main.rand.NextFloat(1.4f, 2.6f) - Projectile.velocity * 0.1f;
                Dust corona = Dust.NewDustPerfect(spot, flameDust, tangent, 40, default, Main.rand.NextFloat(1.3f, 1.85f) * fade);
                corona.noGravity = true;
                corona.noLight = flameDust == DustID.Wraith;
            }

            // Leading face: bright sparks sprayed forward and outward, so the ball looks like it is pushing through the air.
            for (int i = 0; i < 2; i++)
            {
                Vector2 spray = forward.RotatedBy(Main.rand.NextFloat(-1.1f, 1.1f)) * Main.rand.NextFloat(2.5f, 5f) + Projectile.velocity * 0.4f;
                DemonElement.SpawnSpark(tier, Projectile.Center + forward * 14f, spray, 1.25f * fade);
            }

            // Ember rain: heavier motes that drop off the underside and fall.
            if (Projectile.timeLeft % 2 == 0)
            {
                Dust ember = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(14f, 14f), flameDust,
                    Projectile.velocity * 0.15f + new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), 1.2f), 30, default, Main.rand.NextFloat(1.1f, 1.45f) * fade);
                ember.noGravity = false;
                ember.noLight = flameDust == DustID.Wraith;
            }

            // Smoke tail: tinted, growing puffs every tick.
            DemonElement.SpawnHaze(tier, Projectile.Center - Projectile.velocity * 0.6f + Main.rand.NextVector2Circular(10f, 10f), -Projectile.velocity * 0.08f);
        }

        // The punisher's landing: a big burst, a flat shock ring skimming out along the ground and a rising flame plume.
        void SpawnPunisherImpact(DemonTier tier)
        {
            if (Main.dedServ)
            {
                return;
            }

            int flameDust = DemonElement.FlameDust(tier);
            for (int i = 0; i < 40; i++)
            {
                float angle = MathHelper.TwoPi * i / 40f;
                Vector2 ring = new Vector2(MathF.Cos(angle) * 11f, MathF.Sin(angle) * 3.2f);
                Dust shock = Dust.NewDustPerfect(Projectile.Center + ring, flameDust, ring * Main.rand.NextFloat(0.85f, 1.1f), 35, default, Main.rand.NextFloat(1.5f, 2.1f));
                shock.noGravity = true;
                shock.noLight = flameDust == DustID.Wraith;
            }

            for (int i = 0; i < 28; i++)
            {
                Vector2 rise = new Vector2(Main.rand.NextFloat(-1.6f, 1.6f), -Main.rand.NextFloat(3f, 9f));
                Dust plume = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(16f, 6f), flameDust, rise, 40, default, Main.rand.NextFloat(1.4f, 2f));
                plume.noGravity = true;
                plume.noLight = flameDust == DustID.Wraith;
            }

            for (int i = 0; i < 14; i++)
            {
                DemonElement.SpawnHaze(tier, Projectile.Center + Main.rand.NextVector2Circular(24f, 12f), new Vector2(Main.rand.NextFloat(-1.8f, 1.8f), -Main.rand.NextFloat(0.6f, 2.2f)));
            }
        }

        // The ball itself: DemonFireball.fx on a noise quad, nose along the velocity (+Y of the quad leads, so -90°),
        // tier palette from DemonElement.FireballPalette. Fades with the timeout like the dust.
        public override bool PreDraw(ref Color lightColor)
        {
            fireballEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/DemonFireball", AssetRequestMode.ImmediateLoad);
            fireballNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/SmoothNoise", AssetRequestMode.ImmediateLoad);

            Vector2 drawSize = LobDrawSize;
            if (IsHeavy)
            {
                drawSize = HeavyDrawSize;
            }
            else if (IsSplash)
            {
                drawSize = SplashDrawSize;
            }

            float opacity = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            DemonElement.FireballPalette(Tier, out Vector3 dark, out Vector3 mid, out Vector3 core);
            Vector2 blocks = Vector2.Max(drawSize / 2f, Vector2.One);
            float seed = Projectile.identity * 0.137f % 1f;

            Effect effect = fireballEffect.Value;
            effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
            effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);
            effect.Parameters["Opacity"].SetValue(opacity);
            effect.Parameters["Seed"].SetValue(seed);
            effect.Parameters["DarkColor"].SetValue(dark);
            effect.Parameters["MidColor"].SetValue(mid);
            effect.Parameters["CoreColor"].SetValue(core);

            Texture2D noise = fireballNoise.Value;
            // A hanging fountain shell has no velocity: nose straight down, then onto its locked target over FountainLockTicks.
            float rotation = 0f;
            if (Projectile.velocity.LengthSquared() > 0.01f)
            {
                rotation = Projectile.velocity.ToRotation() - MathHelper.PiOver2;
            }
            else if (diveAim != Vector2.Zero)
            {
                float lockProgress = MathHelper.Clamp((Projectile.localAI[1] - Projectile.ai[2] + FountainLockTicks) / FountainLockTicks, 0f, 1f);
                float aimRotation = MathHelper.WrapAngle((diveAim - Projectile.Center).ToRotation() - MathHelper.PiOver2);
                rotation = aimRotation * MathHelper.SmoothStep(0f, 1f, lockProgress);
            }

            Main.spriteBatch.End();
            try
            {
                Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearWrap, DepthStencilState.None, RasterizerState.CullNone, effect, Main.GameViewMatrix.TransformationMatrix);
                Main.spriteBatch.Draw(noise, Projectile.Center - Main.screenPosition, null, Color.White, rotation, noise.Size() * 0.5f, drawSize / noise.Size(), SpriteEffects.None, 0f);
            }
            finally
            {
                UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            }

            return false;
        }

        // A heavy ball hurts across its drawn width but still threads the same gaps as a lob.
        public override bool TileCollideStyle(ref int width, ref int height, ref bool fallThrough, ref Vector2 hitboxCenterFrac)
        {
            width = Math.Min(width, 18);
            height = Math.Min(height, 18);
            return true;
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            // Oolacile lobs bounce off floors twice (localAI[0] counts bounces; tile collision is the same on every machine).
            bool canBounce = Tier == DemonTier.Oolacile && !IsHeavy && !IsSplash && Projectile.localAI[0] < OolacileBounces;
            bool hitFloor = oldVelocity.Y > 0f && Projectile.velocity.Y != oldVelocity.Y;

            if (canBounce && hitFloor)
            {
                Projectile.localAI[0]++;
                Projectile.velocity.Y = -oldVelocity.Y * 0.6f;
                Projectile.velocity.X = oldVelocity.X * 0.85f;
                DemonElement.SpawnBurst(Tier, Projectile.Center, 12, 3f);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.3f, Pitch = 0.1f, PitchVariance = 0.15f, MaxInstances = 4 }, Projectile.Center);
                }

                return false;
            }

            return true;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            int curseAmount = LobCurseAmount;
            if (IsHeavy)
            {
                curseAmount = HeavyCurseAmount;
            }

            DemonElement.ApplyHitDebuff(target, Tier, OnFireTicks, curseAmount);

            // Hostile shots pierce players unless they kill themselves; tsorcGlobalProjectile relays this local kill to the server in MP.
            Projectile.Kill();
        }

        public override void OnKill(int timeLeft)
        {
            int bodyCount = 30;
            float burstSpeed = 5f;
            float volume = 0.55f;
            float pitch = -0.15f;

            if (IsHeavy)
            {
                bodyCount = 80;
                burstSpeed = 8.5f;
                volume = 0.85f;
                pitch = -0.5f;
                SpawnPunisherImpact(Tier);
            }
            else if (IsSplash)
            {
                bodyCount = 12;
                burstSpeed = 2.8f;
                volume = 0.22f;
                pitch = 0.2f;
            }

            DemonElement.SpawnBurst(Tier, Projectile.Center, bodyCount, burstSpeed);

            // A whoosh of flame, never an explosion. MaxInstances lets a volley overlap without cutting itself off.
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item34 with { Volume = volume, Pitch = pitch, PitchVariance = 0.15f, MaxInstances = 6 }, Projectile.Center);
            }

            // The punisher splashes: embers fanned over the top 120 degrees, landing 2-8 tiles out. Server only.
            if (IsHeavy && Main.netMode != NetmodeID.MultiplayerClient)
            {
                int splashDamage = (int)(Projectile.damage * SplashDamageFraction);
                for (int i = 0; i < SplashCount; i++)
                {
                    float spread = (i + 0.5f) / SplashCount * 2f - 1f;
                    float angle = -MathHelper.PiOver2 + spread * MathHelper.ToRadians(60f);
                    Vector2 velocity = angle.ToRotationVector2() * Main.rand.NextFloat(4.6f, 6.6f);
                    Projectile.NewProjectile(Projectile.GetSource_Death(), Projectile.Center, velocity, Type, splashDamage, 0f, Main.myPlayer, Projectile.ai[0], ModeSplash);
                }
            }
        }
    }

    // The Oolacile Demon's ghost-skull. ai[0] = target player index, set by the server at spawn. ai[2] picks the behaviour:
    //   0       — lone skull (punisher). Vanilla DesertDjinnCurse's homing (inertia 10, 7.5 px/t, stops steering inside 40px).
    //   1 or 2  — one of a Spirit Ring's skulls; ai[1] is its slot angle. The ring is a single rigid hoop: every skull steers the
    //             same shared centre at the player and only keeps its own slot round it, so the pattern never collapses. The hoop
    //             turns over like a spinning coin: full circle -> flat line -> circle every RingTiltPeriod / 2 ticks, until it fades.
    //             Ring 2 (phase 2) is wider, spins the other way and is flat while ring 1 is round.
    // Passes through walls deliberately (a ghost, like the vanilla skull); fades in over 10t and out over the last 30t.
    // Each hit: +PoisonAmount Poison buildup (meter 100 → Poisoned), then that skull bursts.
    public class DemonSpiritSkull : ModProjectile
    {
        public const int PoisonAmount = 50;
        public const int RingLifetimeTicks = 260;
        public const int SecondRingDelay = 40; // ticks after ring 1; its tilt below is offset by this so the two stay a quarter turn apart
        private const int LifetimeTicks = 180;
        private const int FadeInTicks = 10;
        private const int FadeOutTicks = 30;
        private const float HomingInertia = 10f;
        private const float HomingSpeed = 7.5f;
        private const float HomingStopDistance = 40f;

        private const int RingOpenTicks = 26;       // the hoop widens out of the demon's hand over this long
        private const float RingRadius = 84f;       // 45-degree slots: 64px between skulls
        private const float SecondRingRadius = 108f;
        private const float RingTiltPeriod = 130f;  // round again every 65t
        private const float RingSpin = 0.022f;      // rad/t
        private const float RingHomingInertia = 24f;
        private const float RingHomingSpeed = 4.2f; // the hoop follows slower than a sprinting player

        private Vector2 ringCenter;
        private Vector2 ringVelocity;

        // -1..1: how near the skull is on the turning hoop. Drives size and brightness so the tilt reads as depth.
        private float ringDepth;

        private bool InRing => Projectile.ai[2] > 0f;

        public override string Texture => UsefulFunctions.VanillaTextureFilepath(ProjectileID.DesertDjinnCurse, "Projectile");

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Projectile.localAI[0]);
            writer.WriteVector2(ringCenter);
            writer.WriteVector2(ringVelocity);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Projectile.localAI[0] = reader.ReadSingle();
            ringCenter = reader.ReadVector2();
            ringVelocity = reader.ReadVector2();

            // A client that meets the ring late still has to let it live out the server's clock.
            if (InRing)
            {
                Projectile.timeLeft = RingLifetimeTicks - (int)Projectile.localAI[0];
            }
        }

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 4;
        }

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = 1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = LifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void AI()
        {
            int targetIndex = (int)Projectile.ai[0];
            bool targetValid = targetIndex >= 0 && targetIndex < Main.maxPlayers && Main.player[targetIndex].active && !Main.player[targetIndex].dead;

            // Target gone: stop steering and fade out.
            if (!targetValid && Projectile.timeLeft > FadeOutTicks)
            {
                Projectile.timeLeft = FadeOutTicks;
            }

            if (InRing)
            {
                // localAI[0] = age. Every skull of a ring starts from the same hand and steers the same centre, so they agree
                // without talking to each other; the server resends centre + age every 30t to undo client drift.
                if (Projectile.localAI[0] == 0f)
                {
                    ringCenter = Projectile.Center;
                    Projectile.timeLeft = RingLifetimeTicks;
                }

                Projectile.localAI[0]++;
                float age = Projectile.localAI[0];

                if (targetValid)
                {
                    Vector2 toTarget = Main.player[targetIndex].Center - ringCenter;
                    Vector2 desired = toTarget.SafeNormalize(Vector2.Zero) * Math.Min(RingHomingSpeed, toTarget.Length() * 0.1f);
                    ringVelocity = (ringVelocity * (RingHomingInertia - 1f) + desired) / RingHomingInertia;
                }

                ringCenter += ringVelocity;

                float radius = RingRadius;
                float spin = RingSpin;
                float tilt = age / RingTiltPeriod * MathHelper.TwoPi;
                if (Projectile.ai[2] == 2f)
                {
                    radius = SecondRingRadius;
                    spin = -RingSpin;
                    tilt += MathHelper.PiOver2 + SecondRingDelay / RingTiltPeriod * MathHelper.TwoPi;
                }

                // Ease-out opening, then a hoop of fixed radius turning about its own horizontal axis.
                float opening = 1f - MathHelper.Clamp(age / RingOpenTicks, 0f, 1f);
                radius *= 1f - opening * opening;
                float slotAngle = Projectile.ai[1] + spin * age;
                float slotHeight = (float)Math.Sin(slotAngle) * radius;
                Vector2 slot = new Vector2((float)Math.Cos(slotAngle) * radius, slotHeight * (float)Math.Cos(tilt));
                ringDepth = (float)(Math.Sin(slotAngle) * Math.Sin(tilt));

                // Velocity is the exact step to the slot, so the engine's own move lands there (no tiles: tileCollide is off).
                Projectile.velocity = ringCenter + slot - Projectile.Center;

                if (Main.netMode == NetmodeID.Server && (int)age % 30 == 0)
                {
                    Projectile.netUpdate = true;
                }
            }
            else if (targetValid)
            {
                Player target = Main.player[targetIndex];
                if (Projectile.Distance(target.Center) > HomingStopDistance)
                {
                    Vector2 toTarget = Projectile.DirectionTo(target.Center);
                    Projectile.velocity = (Projectile.velocity * (HomingInertia - 1f) + toTarget * HomingSpeed) / HomingInertia;
                }
            }

            // Ring skulls drift either way as the hoop turns, so they keep facing the way the whole ring travels.
            float facingVelocity = Projectile.velocity.X;
            if (InRing)
            {
                facingVelocity = ringVelocity.X;
            }

            Projectile.rotation = facingVelocity * 0.05f;
            Projectile.spriteDirection = -1;
            if (facingVelocity > 0f)
            {
                Projectile.spriteDirection = 1;
            }

            Projectile.scale = 1f + ringDepth * 0.18f;

            Projectile.frameCounter++;
            if (Projectile.frameCounter > 4)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Type];
            }

            Lighting.AddLight(Projectile.Center, 0.25f, 0.45f, 0.2f);

            if (Main.dedServ)
            {
                return;
            }

            // Trail, spread along the last step: violet Shadowflame wisps, a sickly green (GreenTorch) poison drip, a pale glint.
            for (int i = 0; i < 2; i++)
            {
                Vector2 alongStep = Projectile.Center - Projectile.velocity * ((i + Main.rand.NextFloat()) / 2f);
                Dust wisp = Dust.NewDustPerfect(alongStep + Main.rand.NextVector2Circular(5f, 5f), DustID.Shadowflame, -Projectile.velocity * 0.15f, 60, default, Main.rand.NextFloat(0.95f, 1.3f));
                wisp.noGravity = true;
            }

            Vector2 dripSpot = Projectile.Center - Projectile.velocity * Main.rand.NextFloat() + Main.rand.NextVector2Circular(5f, 5f);
            Dust drip = Dust.NewDustPerfect(dripSpot, DustID.GreenTorch, new Vector2(0f, 0.6f), 50, default, Main.rand.NextFloat(1f, 1.35f));
            drip.noGravity = true;

            if (Main.rand.NextBool(2))
            {
                Dust glint = Dust.NewDustPerfect(Projectile.Center, DustID.GreenTorch, Main.rand.NextVector2Circular(1.6f, 1.6f), 10, Color.White, Main.rand.NextFloat(0.55f, 0.85f));
                glint.noGravity = true;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            PoisonBuildup.Apply(target, PoisonAmount);

            // Hostile shots pierce players unless they kill themselves; tsorcGlobalProjectile relays this local kill to the server in MP.
            Projectile.Kill();
        }

        public override Color? GetAlpha(Color lightColor)
        {
            float age = LifetimeTicks - Projectile.timeLeft;
            float depthLight = 1f;
            if (InRing)
            {
                age = Projectile.localAI[0];
                depthLight = 0.85f + ringDepth * 0.15f;
            }

            float fadeIn = MathHelper.Clamp(age / FadeInTicks, 0f, 1f);
            float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
            return Color.White * 0.9f * depthLight * fadeIn * fadeOut;
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            // Burst: violet and green in equal parts, pale sparks racing ahead, violet smoke left behind.
            for (int i = 0; i < 30; i++)
            {
                int dustType = DustID.Shadowflame;
                if (i % 2 == 0)
                {
                    dustType = DustID.GreenTorch;
                }

                Dust burst = Dust.NewDustPerfect(Projectile.Center, dustType, Main.rand.NextVector2Circular(4f, 4f), 50, default, Main.rand.NextFloat(1.05f, 1.6f));
                burst.noGravity = true;
            }

            for (int i = 0; i < 14; i++)
            {
                Vector2 sparkVelocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(4f, 7.5f);
                Dust spark = Dust.NewDustPerfect(Projectile.Center, DustID.GreenTorch, sparkVelocity, 10, Color.White, Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 8; i++)
            {
                Dust haze = Dust.NewDustPerfect(Projectile.Center, DustID.Smoke, Main.rand.NextVector2Circular(1.3f, 1.3f), 150, new Color(48, 34, 60), Main.rand.NextFloat(0.55f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
                haze.noGravity = true;
                haze.noLight = true;
            }

            Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCDeath6 with { Volume = 0.35f, Pitch = 0.3f }, Projectile.Center);
        }
    }

    // The Oolacile Demon's axe or the Defiled Demon's spear after it is thrown. ai[0] = owning demon, ai[1] = DemonTier,
    // ai[2] = flight ticks. DemonBase.ThrowWeapon fills in the two ends of the flight and they travel in ExtraAI; position and
    // angle are then a pure function of age, so every machine draws the same throw and it always arrives exactly on time.
    // Flight passes through tiles deliberately: it is only thrown along a clear line, at a floor the server has already found.
    // It can hit each player once on the way. Planted, it is harmless and waits for its owner, who takes it back (DemonBase
    // kills it) or calls it home; it dissolves by itself if the owner dies or no longer counts it as thrown.
    public class DemonThrownWeapon : ModProjectile
    {
        private const float ArcHeight = 70f;  // px the axe flight bows above a straight line
        private const float SpearArcHeight = 42f; // flatter trajectory for the faster hurled spear
        private const int AxeTurns = 2;       // whole forward turns in the air
        private const int DissolveTicks = 20;

        private Vector2 startCenter;
        private Vector2 plantCenter;
        private float startDegrees;
        private float plantDegrees;
        private float floorY;
        private bool recalled;
        private Vector2 recallStart;
        private Vector2 recallPreviousCenter;
        private int recallAge;
        private int recallTicks;

        private DemonTier Tier => (DemonTier)(int)Projectile.ai[1];

        private float Age => Projectile.localAI[0];

        public bool Planted => Age >= Projectile.ai[2] && !recalled;

        public bool Recalled => recalled;

        public int RecallTicks => recallTicks;

        public bool RecallArrived => recalled && recallAge >= recallTicks;

        /// <summary>Ticks it has been standing in the ground (negative while it flies).</summary>
        public int PlantedTicks => (int)(Age - Projectile.ai[2]);

        /// <summary>The side it was thrown towards: its handle leans back the other way.</summary>
        public int Facing => Projectile.spriteDirection;

        public float FloorY => floorY;

        // Intentional sharing: the same pictures the demons' rigs hold, so the throw cannot drift from the weapon in the hand.
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(DemonBodyRig)) + "/Oolacile/Weapon";

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 600;
        }

        public override void SetDefaults()
        {
            Projectile.width = 40;
            Projectile.height = 40;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 600;
            Projectile.netImportant = true;
            Projectile.hide = true; // drawn by DrawBehind
            Projectile.DamageType = DamageClass.Melee;
        }

        // Behind NPCs: its owner walks past the planted weapon, and it must not cut across the body.
        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        /// <summary>Server-only, straight after NewProjectile.</summary>
        internal void Launch(Vector2 start, float fromDegrees, Vector2 plant, float toDegrees, float plantFloorY, int facing)
        {
            startCenter = start;
            startDegrees = fromDegrees;
            plantCenter = plant;
            plantDegrees = toDegrees;
            floorY = plantFloorY;
            recalled = false;
            recallStart = Vector2.Zero;
            recallPreviousCenter = start;
            recallAge = 0;
            recallTicks = 0;
            Projectile.spriteDirection = facing;
            Projectile.Center = start;
            Projectile.netUpdate = true;
        }

        /// <summary>Server-only: yank a planted Defiled spear horizontally back toward its owner across up to 100 tiles.</summary>
        internal void BeginRecall(Vector2 ownerCenter)
        {
            if (recalled)
            {
                return;
            }

            recalled = true;
            recallStart = Projectile.Center;
            recallPreviousCenter = Projectile.Center;
            recallAge = 0;
            float distance = Vector2.Distance(recallStart, ownerCenter);
            recallTicks = Math.Clamp((int)(distance / 26f), 14, 62);
            Projectile.hostile = true;
            Projectile.netUpdate = true;

            if (!Main.dedServ)
            {
                DemonBase.SpawnDirtBurst(new Vector2(GetTip().X, floorY), 0.7f);
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.85f, Pitch = -0.35f }, Projectile.Center);
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Projectile.localAI[0]);
            writer.WriteVector2(startCenter);
            writer.WriteVector2(plantCenter);
            writer.Write(startDegrees);
            writer.Write(plantDegrees);
            writer.Write(floorY);
            writer.Write((sbyte)Projectile.spriteDirection);
            writer.Write(recalled);
            writer.WriteVector2(recallStart);
            writer.Write(recallAge);
            writer.Write(recallTicks);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Projectile.localAI[0] = reader.ReadSingle();
            startCenter = reader.ReadVector2();
            plantCenter = reader.ReadVector2();
            startDegrees = reader.ReadSingle();
            plantDegrees = reader.ReadSingle();
            floorY = reader.ReadSingle();
            Projectile.spriteDirection = reader.ReadSByte();
            recalled = reader.ReadBoolean();
            recallStart = reader.ReadVector2();
            recallAge = reader.ReadInt32();
            recallTicks = reader.ReadInt32();
            if (recalled)
            {
                Projectile.hostile = true;
                if (recallPreviousCenter == Vector2.Zero)
                {
                    recallPreviousCenter = Projectile.Center;
                }
            }
        }

        public override void AI()
        {
            // The first client packet can arrive before Launch's: hold still until both ends are known.
            if (plantCenter == Vector2.Zero)
            {
                return;
            }

            int ownerIndex = (int)Projectile.ai[0];
            bool ownerValid = ownerIndex >= 0 && ownerIndex < Main.maxNPCs && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].ModNPC is DemonBase demon && demon.WeaponAway;

            if (ownerValid)
            {
                Projectile.timeLeft = Math.Max(Projectile.timeLeft, DissolveTicks + 10);
            }
            else
            {
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, DissolveTicks);
            }

            if (recalled && ownerValid)
            {
                NPC owner = Main.npc[ownerIndex];
                recallAge++;
                float recallProgress = MathHelper.Clamp(recallAge / (float)Math.Max(1, recallTicks), 0f, 1f);
                // Responsive pull-out curve: rips out immediately on tick 1 and accelerates into the demon's grip.
                float eased = MathHelper.Lerp(recallProgress, recallProgress * recallProgress, 0.4f);
                Vector2 targetHand = owner.Center;
                recallPreviousCenter = Projectile.Center;
                Vector2 nextCenter = Vector2.Lerp(recallStart, targetHand, eased);
                Vector2 travelStep = nextCenter - recallPreviousCenter;
                Projectile.Center = nextCenter;
                Projectile.velocity = Vector2.Zero;

                Vector2 aimVector = travelStep;
                if (aimVector.LengthSquared() <= 0.25f)
                {
                    aimVector = targetHand - recallStart;
                }

                if (aimVector.LengthSquared() > 0.25f)
                {
                    int travelFacing = aimVector.X >= 0f ? 1 : -1;
                    Projectile.spriteDirection = travelFacing;
                    float forwardX = Math.Abs(aimVector.X);
                    float localAngle = (float)Math.Atan2(-aimVector.Y, Math.Max(1f, forwardX));
                    Projectile.rotation = localAngle;
                }

                Projectile.hostile = true;
                Lighting.AddLight(Projectile.Center, DemonElement.LightColor(Tier));
                if (!Main.dedServ)
                {
                    DemonElement.SpawnTrail(Tier, GetTip(), travelStep, 12f, 5, 1f);
                }

                return;
            }

            Projectile.localAI[0]++;
            float flightTicks = Projectile.ai[2];
            float progress = MathHelper.Clamp(Age / flightTicks, 0f, 1f);
            Vector2 previousCenter = Projectile.Center;
            float arcHeight = ArcHeight;
            if (Tier == DemonTier.Defiled)
            {
                arcHeight = SpearArcHeight;
            }

            Vector2 center = Vector2.Lerp(startCenter, plantCenter, progress);
            center.Y -= 4f * arcHeight * progress * (1f - progress);
            Projectile.Center = center;
            Projectile.velocity = Vector2.Zero;

            // The axe tumbles head over haft; the spear only tips from level to its planting angle.
            float turn = plantDegrees - startDegrees;
            if (Tier == DemonTier.Oolacile)
            {
                turn -= 360f * AxeTurns;
            }

            Projectile.rotation = MathHelper.ToRadians(startDegrees + turn * progress);
            Projectile.hostile = !Planted && ownerValid;
            Lighting.AddLight(Projectile.Center, DemonElement.LightColor(Tier) * 0.7f);

            if (PlantedTicks == 0)
            {
                PlantEffects();
            }

            if (Main.dedServ)
            {
                return;
            }

            if (!Planted)
            {
                // Flame strips off the moving head, spread along this tick's step.
                DemonElement.SpawnTrail(Tier, GetTip(), center - previousCenter, 12f, 5, 1f);
                return;
            }

            // Planted: embers breathe off the head so it reads as "the demon is coming back for this", and the ground smokes.
            Vector2 head = GetTip();
            head.Y = Math.Min(head.Y, floorY - 4f);
            for (int i = 0; i < 2; i++)
            {
                Vector2 spot = head + Main.rand.NextVector2Circular(22f, 10f);
                Dust ember = Dust.NewDustPerfect(spot, DemonElement.FlameDust(Tier), new Vector2(Main.rand.NextFloat(-0.3f, 0.3f), -Main.rand.NextFloat(0.8f, 2f)), 45, default, Main.rand.NextFloat(0.95f, 1.35f));
                ember.noGravity = true;
            }

            if (Main.rand.NextBool(2))
            {
                DemonElement.SpawnSpark(Tier, head, new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(1.5f, 3f)), 1f);
            }
        }

        // Where the head bites: the axe's own centre, the spear's point. Rotation is the rig's clockwise angle before mirroring.
        private Vector2 GetTip()
        {
            float reach = 0f;
            if (Tier == DemonTier.Defiled)
            {
                reach = SpearHalfLength;
            }

            return Projectile.Center + BladeDirection() * reach;
        }

        // From the middle of the drawn weapon to its point: the spear turns about the middle of its forward half.
        private const float SpearHalfLength = 105f;

        private Vector2 BladeDirection()
        {
            Vector2 direction = new Vector2(-1f, 0f).RotatedBy(Projectile.rotation);
            if (Facing > 0)
            {
                direction.X = -direction.X;
            }

            return direction;
        }

        private void PlantEffects()
        {
            if (Main.dedServ)
            {
                return;
            }

            DemonBase.SpawnDirtBurst(new Vector2(GetTip().X, floorY), 1f);
            DemonBase.PlaySlamSound(new Vector2(GetTip().X, floorY));
            UsefulFunctions.ScreenShake(Projectile.Center, 4f, 12, 5f, 800f);
        }

        // The axe hurts across its head and the shaft behind it; the spear along its whole forward half.
        // During high-speed recall pull-out, also sweep recallPreviousCenter -> Projectile.Center so it never tunnels past players.
        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            float collisionPoint = 0f;
            Vector2 blade = BladeDirection();
            Vector2 from = Projectile.Center - blade * 100f;
            Vector2 to = Projectile.Center + blade * 30f;
            float width = 16f;

            if (Tier == DemonTier.Defiled)
            {
                from = Projectile.Center - blade * SpearHalfLength;
                to = Projectile.Center + blade * SpearHalfLength;
                width = recalled ? 28f : 20f;

                if (recalled && recallPreviousCenter != Vector2.Zero)
                {
                    Vector2 sweepStart = recallPreviousCenter - blade * (SpearHalfLength * 0.5f);
                    Vector2 sweepEnd = Projectile.Center + blade * SpearHalfLength;
                    if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), sweepStart, sweepEnd, width, ref collisionPoint))
                    {
                        return true;
                    }
                }
            }
            else
            {
                Vector2 nearest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
                if (Vector2.DistanceSquared(nearest, Projectile.Center) <= 46f * 46f)
                {
                    return true;
                }
            }

            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), from, to, width, ref collisionPoint);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            // Same status as the demon's own weapon hits (DemonBase.OnHitPlayer).
            DemonElement.ApplyHitDebuff(target, Tier, 3 * 60, 25);
            target.AddBuff(BuffID.Bleeding, 150);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (plantCenter == Vector2.Zero)
            {
                return false;
            }

            string skin = Tier.ToString();
            string shape = "axe";
            if (Tier == DemonTier.Defiled)
            {
                shape = "spear_sweep";
            }

            int ownerIndex = (int)Projectile.ai[0];
            if (ownerIndex < 0 || ownerIndex >= Main.maxNPCs || Main.npc[ownerIndex].ModNPC is not DemonBase demon)
            {
                return false;
            }

            Texture2D texture = ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(DemonBodyRig)) + "/" + skin + "/Weapon", AssetRequestMode.ImmediateLoad).Value;
            Vector2 origin = demon.ThrownWeaponOrigin(shape);
            float rotation = Projectile.rotation;
            SpriteEffects effects = SpriteEffects.None;

            // Same mirroring as DemonBodyRig.Draw.
            if (Facing > 0)
            {
                effects = SpriteEffects.FlipHorizontally;
                origin.X = texture.Width - origin.X;
                rotation = -rotation;
            }

            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)DissolveTicks, 0f, 1f);
            bool liveTint = Projectile.hostile || recalled;
            Color lit = Lighting.GetColor(Projectile.Center.ToTileCoordinates()) * fade;
            if (liveTint)
            {
                lit = Color.Lerp(lit, Color.White * fade, 0.38f);
            }

            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, null, lit, rotation, origin, Projectile.scale, effects, 0f);
            if (liveTint)
            {
                Color liveHighlight = new Color(255, 255, 255, 0) * (0.28f * fade);
                Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, null, liveHighlight, rotation, origin, Projectile.scale, effects, 0f);
            }

            return false;
        }

        public override void OnKill(int timeLeft)
        {
            // Taken back or called home: a small flare of the demon's fire at the blade.
            DemonElement.SpawnBurst(Tier, GetTip(), 18, 3.5f);
        }
    }

    // A harmless, independent sentry: three original four-bolt rounds, quiet flank relocation for 120t between rounds,
    // then the same 20t shot glints. ai[0] = target, ai[1] = owner, ai[2] = synced age; flank side travels in ExtraAI.
    // Its implosion is exactly 600t later than before. The demon resumes its own attacks after the summon recovery.
    public class DemonDoomOrb : ModProjectile
    {
        public const int BoltCount = 4;
        private const int FirstBoltTick = 70;
        private const int BoltInterval = 40;
        private const int GlintTicks = 20;
        public const int PauseTicks = 120;
        public const int ExtraLifetimeTicks = 600;
        public const int RoundCount = 3;
        private const int RoundIntervalTicks = (BoltCount - 1) * BoltInterval + PauseTicks + GlintTicks;
        private const int ImplodeTick = FirstBoltTick + (BoltCount - 1) * BoltInterval + 40 + ExtraLifetimeTicks; // 830
        private const int ImplodeDurationTicks = 20;
        private const float HoverHeight = 160f; // 10 tiles above the player
        private const float DriftSpeed = 6f;
        private const float FlankDistance = 180f;
        int flankSide;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 30;
            Projectile.height = 30;
            Projectile.hostile = false; // harmless; the bolts carry the damage
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false; // deliberate: it hangs in the air over cover, the bolts are what tiles stop
            Projectile.ignoreWater = true;
            Projectile.timeLeft = ImplodeTick + ImplodeDurationTicks + 5;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((sbyte)flankSide);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            flankSide = reader.ReadSByte();
        }

        public override void AI()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Projectile.ai[2]++;
            int age = (int)Projectile.ai[2];
            int targetIndex = (int)Projectile.ai[0];
            bool targetValid = targetIndex >= 0 && targetIndex < Main.maxPlayers && Main.player[targetIndex].active && !Main.player[targetIndex].dead;

            int ownerIndex = (int)Projectile.ai[1];
            bool ownerValid = ownerIndex >= 0 && ownerIndex < Main.maxNPCs && Main.npc[ownerIndex].active
                && Main.npc[ownerIndex].ModNPC is AncientDemon;
            if (authority && flankSide == 0 && targetValid && ownerValid)
            {
                // First move to the side opposite its owner, then alternate sides after completed rounds.
                flankSide = 1;
                if (Main.npc[ownerIndex].Center.X >= Main.player[targetIndex].Center.X)
                {
                    flankSide = -1;
                }

                Projectile.netUpdate = true;
            }

            if (authority && (!targetValid || !ownerValid) && age < ImplodeTick)
            {
                Projectile.ai[2] = ImplodeTick;
                age = ImplodeTick;
                Projectile.timeLeft = ImplodeDurationTicks + 5;
                Projectile.netUpdate = true;
            }

            int firstRoundLastBolt = FirstBoltTick + (BoltCount - 1) * BoltInterval;
            int flankRound = 0;
            if (age > firstRoundLastBolt)
            {
                flankRound = Math.Min(RoundCount - 1, 1 + (age - firstRoundLastBolt - 1) / RoundIntervalTicks);
            }

            // Relocate during the quiet interval, leaving the full original 20t glint before firing again.
            // Both sides stay 160px up; diagonal bolts start about 240px away, or 20t at 12px/t.
            if (targetValid && age < ImplodeTick)
            {
                Vector2 hoverPoint = Main.player[targetIndex].Center - new Vector2(0f, HoverHeight);
                if (flankRound > 0)
                {
                    int side = flankSide;
                    if (flankRound % 2 == 0)
                    {
                        side = -side;
                    }

                    hoverPoint.X += side * FlankDistance;
                }

                Vector2 toHover = hoverPoint - Projectile.Center;
                float hoverDistance = toHover.Length();
                float speed = MathHelper.Min(DriftSpeed, hoverDistance * 0.08f);
                Vector2 desired = toHover.SafeNormalize(Vector2.Zero) * speed;
                Projectile.velocity = Vector2.Lerp(Projectile.velocity, desired, 0.15f);
            }
            else
            {
                Projectile.velocity *= 0.9f;
            }

            int boltIndex = -1;
            bool glinting = false;
            for (int round = 0; round < RoundCount; round++)
            {
                for (int bolt = 0; bolt < BoltCount; bolt++)
                {
                    int fireTick = FirstBoltTick + round * RoundIntervalTicks + bolt * BoltInterval;
                    if (age == fireTick)
                    {
                        boltIndex = bolt;
                    }

                    if (age >= fireTick - GlintTicks && age < fireTick)
                    {
                        glinting = true;
                    }

                    if (age == fireTick - GlintTicks && !Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.4f, Pitch = -0.2f }, Projectile.Center);
                    }
                }
            }

            if (boltIndex >= 0)
            {
                if (!Main.dedServ)
                {
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Item73 with { Volume = 0.6f, Pitch = -0.3f }, Projectile.Center);
                }

                if (targetValid && ownerValid && authority)
                {
                    Projectile.netUpdate = true;
                    Vector2 boltVelocity = Projectile.DirectionTo(Main.player[targetIndex].Center) * DemonFireball.BoltSpeed;
                    Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, boltVelocity, ModContent.ProjectileType<DemonFireball>(), Projectile.damage, 0f, Main.myPlayer, (float)DemonTier.Ancient, DemonFireball.ModeBolt);
                }
            }

            Lighting.AddLight(Projectile.Center, DemonElement.LightColor(DemonTier.Ancient) * 0.8f);

            if (age >= ImplodeTick + ImplodeDurationTicks)
            {
                Projectile.Kill();
                return;
            }

            if (Main.dedServ)
            {
                return;
            }

            bool imploding = age >= ImplodeTick;
            float swirlRadius = 22f;
            if (imploding)
            {
                float implodeProgress = (age - ImplodeTick) / (float)ImplodeDurationTicks;
                swirlRadius = MathHelper.Lerp(60f, 4f, implodeProgress);
            }

            // Body: Wraith (black) smoke orbiting the rim, drawn inward; RedTorch core flames. Glinting adds a bright
            // red-white flare on the core so "this one fires next" reads.
            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(swirlRadius, swirlRadius);
                Vector2 orbitVelocity = offset.RotatedBy(MathHelper.PiOver2) * 0.06f - offset * 0.05f;
                Dust smoke = Dust.NewDustPerfect(Projectile.Center + offset, DustID.Wraith, orbitVelocity + Projectile.velocity, 80, default, 1.6f);
                smoke.noGravity = true;
                smoke.noLight = true;
            }

            Dust coreFlame = Dust.NewDustPerfect(Projectile.Center + Main.rand.NextVector2Circular(6f, 6f), DustID.RedTorch, Projectile.velocity, 40, default, 1.6f);
            coreFlame.noGravity = true;

            if (glinting)
            {
                for (int i = 0; i < 3; i++)
                {
                    Dust glint = Dust.NewDustPerfect(Projectile.Center, DustID.RedTorch, Main.rand.NextVector2Circular(2.8f, 2.8f), 0, Color.White, 0.8f);
                    glint.noGravity = true;
                }
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            DemonElement.SpawnBurst(DemonTier.Ancient, Projectile.Center, 48, 6f);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.6f, Pitch = -0.4f }, Projectile.Center);
        }
    }

    // The Ancient Demon's Death's Grasp. A low wave of red-black fire that crawls along the floor from the demon's feet
    // for a locked distance (ai[1] px, toward ai[0] = -1/+1 — the player's X at cast), then simmers SimmerTicks and erupts
    // into a column. Crawl hitbox is 32x24 (jumpable); the column is 64x192 for EruptTicks. A floor gap ends the crawl early,
    // where it erupts. Looks: decorative zero-damage DestinedDeathBlaze flames dropped along the path, lifting ones in the
    // column. Every hit: DemonElement Ancient (Destined Death +1, Abyss 30s).
    public class DemonGraspWave : ModProjectile
    {
        private const float CrawlSpeed = 6f;
        private const int SimmerTicks = 30;
        private const int EruptTicks = 24;
        private const int CrawlWidth = 32;
        private const int CrawlHeight = 24;
        private const int ColumnWidth = 64;
        private const int ColumnHeight = 192;

        // localAI[0] = distance crawled; localAI[1] = ticks since the crawl stopped (0 while crawling).
        private bool Stopped => Projectile.localAI[1] > 0f;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = CrawlWidth;
            Projectile.height = CrawlHeight;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false; // hugs the floor itself (TryFindGroundY), so tiles never kill it mid-crawl
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 600;
        }

        public override void AI()
        {
            float direction = Projectile.ai[0] < 0f ? -1f : 1f;
            float travelDistance = Projectile.ai[1];

            if (!Stopped)
            {
                float remaining = travelDistance - Projectile.localAI[0];
                float step = MathHelper.Min(CrawlSpeed, remaining);
                float nextX = Projectile.Center.X + direction * step;
                bool hasFloor = Weapons.PuppetGroundDustWave.TryFindGroundY(nextX, Projectile.Bottom.Y - 8f, out float groundY);

                if (!hasFloor || remaining <= 0f)
                {
                    Projectile.localAI[1] = 1f;
                    Projectile.velocity = Vector2.Zero;

                    if (!Main.dedServ)
                    {
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.6f, Pitch = -0.6f }, Projectile.Center);
                    }
                }
                else
                {
                    // Move by hand (velocity zero) so the hitbox bottom sits on the floor every tick.
                    Projectile.velocity = Vector2.Zero;
                    Projectile.position.X += direction * step;
                    Projectile.position.Y = groundY - Projectile.height;
                    Projectile.localAI[0] += step;

                    // A decorative blaze every 4th tick along the path (zero damage: this projectile does the hurting).
                    bool dropBlaze = (int)Projectile.localAI[0] % 24 < (int)CrawlSpeed;
                    if (dropBlaze && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Bottom, new Vector2(direction * 0.5f, 0f), ModContent.ProjectileType<DestinedDeathBlaze>(), 0, 0f, Main.myPlayer, direction, 0f);
                    }
                }
            }
            else
            {
                Projectile.localAI[1]++;
            }

            int stoppedTicks = (int)Projectile.localAI[1];
            bool erupting = stoppedTicks > SimmerTicks;

            // Simmer: harmless while it gathers (no damage window the player can't see), embers boiling up off the spot.
            Projectile.hostile = !Stopped || erupting;

            if (stoppedTicks == SimmerTicks + 1)
            {
                // Grow into the column, keeping the bottom on the floor.
                Vector2 bottom = Projectile.Bottom;
                Projectile.width = ColumnWidth;
                Projectile.height = ColumnHeight;
                Projectile.Bottom = bottom;

                if (!Main.dedServ)
                {
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.8f, Pitch = -0.3f }, Projectile.Bottom);
                    UsefulFunctions.ScreenShake(Projectile.Bottom, 5f, 15, 6f, 800f);
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2 blazeSpot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-24f, 24f), 0f);
                        Projectile.NewProjectile(Projectile.GetSource_FromThis(), blazeSpot, new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), -Main.rand.NextFloat(1f, 3f)), ModContent.ProjectileType<DestinedDeathBlaze>(), 0, 0f, Main.myPlayer, direction, 1f);
                    }
                }
            }

            if (stoppedTicks > SimmerTicks + EruptTicks)
            {
                Projectile.Kill();
                return;
            }

            Lighting.AddLight(Projectile.Center, DemonElement.LightColor(DemonTier.Ancient));

            if (Main.dedServ)
            {
                return;
            }

            if (!Stopped)
            {
                // Crawl: low red flames and black smoke licking forward off the front edge.
                Vector2 front = Projectile.Bottom + new Vector2(direction * CrawlWidth * 0.5f, -4f);
                Dust lick = Dust.NewDustPerfect(front + Main.rand.NextVector2Circular(6f, 4f), DustID.RedTorch, new Vector2(direction * 1.5f, -Main.rand.NextFloat(0.5f, 2f)), 40, default, 1.7f);
                lick.noGravity = true;
                DemonElement.SpawnAccent(DemonTier.Ancient, Projectile.position, Projectile.width, Projectile.height, new Vector2(0f, -1.2f), 1.3f);
            }
            else if (!erupting)
            {
                // Simmer: embers and smoke boiling up from a 48px spot, faster as the eruption nears.
                float simmerProgress = stoppedTicks / (float)SimmerTicks;
                for (int i = 0; i < 2; i++)
                {
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-24f, 24f), -2f);
                    Dust ember = Dust.NewDustPerfect(spot, DustID.RedTorch, new Vector2(0f, -MathHelper.Lerp(1f, 5f, simmerProgress)), 40, default, MathHelper.Lerp(1f, 2f, simmerProgress));
                    ember.noGravity = true;
                }
            }
            else
            {
                // Column: red flame pouring up the full 192px, black smoke on the edges.
                for (int i = 0; i < 4; i++)
                {
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-28f, 28f), -Main.rand.NextFloat(0f, 40f));
                    Dust flame = Dust.NewDustPerfect(spot, DustID.RedTorch, new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(6f, 10f)), 30, default, 2.2f);
                    flame.noGravity = true;
                }

                DemonElement.SpawnAccent(DemonTier.Ancient, Projectile.position, Projectile.width, Projectile.height, new Vector2(0f, -4f), 1.6f);
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            DemonElement.ApplyHitDebuff(target, DemonTier.Ancient, 0, 0);
        }
    }

    // Defiled Demon's SpearCross overhead cleave ground burst: brief 10-tick black-and-gold Blight explosion on impact
    // that inflicts exactly 20 stacks of Blight buildup (avoided by roll i-frames).
    public class DemonBlightBurst : ModProjectile
    {
        public const int BlightStacks = 20;
        private const int LifetimeTicks = 10;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 124;
            Projectile.height = 76;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = LifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void AI()
        {
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)LifetimeTicks, 0f, 1f);
            Lighting.AddLight(Projectile.Center, DemonElement.BreathLightColor(DemonTier.Defiled) * (0.4f + fade));

            if (Main.dedServ)
            {
                return;
            }

            if (Projectile.localAI[0] == 0f)
            {
                Projectile.localAI[0] = 1f;
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.8f, Pitch = -0.35f }, Projectile.Center);

                // Three-layer Blight eruption: dense black Wraith body, fast pale-gold sparks, billowing dark haze.
                for (int i = 0; i < 36; i++)
                {
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-6.5f, 6.5f), -Main.rand.NextFloat(1.5f, 7f));
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-48f, 48f), -Main.rand.NextFloat(2f, 16f));
                    Dust flame = Dust.NewDustPerfect(spot, DustID.Wraith, velocity, 45, default, Main.rand.NextFloat(1.1f, 1.6f));
                    flame.noGravity = true;
                    flame.noLight = true;
                }

                for (int i = 0; i < 20; i++)
                {
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-8f, 8f), -Main.rand.NextFloat(3.5f, 9.5f));
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-36f, 36f), -Main.rand.NextFloat(2f, 14f));
                    Dust spark = Dust.NewDustPerfect(spot, DustID.YellowTorch, velocity, 10, Color.White, Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }

                for (int i = 0; i < 12; i++)
                {
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-2.6f, 2.6f), -Main.rand.NextFloat(0.4f, 1.8f));
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-46f, 46f), -Main.rand.NextFloat(4f, 20f));
                    Dust haze = Dust.NewDustPerfect(spot, DustID.Smoke, velocity, 150, DemonElement.HazeColor(DemonTier.Defiled), Main.rand.NextFloat(0.55f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                    haze.noGravity = true;
                    haze.noLight = true;
                }
            }
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 spot = Projectile.Bottom + new Vector2(Main.rand.NextFloat(-48f, 48f), -Main.rand.NextFloat(4f, 40f));
                    Dust linger = Dust.NewDustPerfect(spot, DustID.Wraith, new Vector2(0f, -Main.rand.NextFloat(1.2f, 2.8f)), 60, default, Main.rand.NextFloat(0.95f, 1.35f) * fade);
                    linger.noGravity = true;
                    linger.noLight = true;
                }

                DemonElement.SpawnBreathAccent(DemonTier.Defiled, Projectile.position, Projectile.width, Projectile.height, new Vector2(0f, -1.6f), 1.1f * fade);
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            BlightBuildup.Apply(target, BlightStacks);
        }
    }

    // Lingering 60-tick Blight flame cloud left along the floor during Defiled Demon's Scraping Spear Charge (SpearDrag).
    // Mirrors BlightBreath's black Wraith + pale-gold YellowTorch dust and inflicts 1 Blight buildup per tick on overlap.
    public class DemonBlightCloud : ModProjectile
    {
        public const int LifetimeTicks = 60;
        public const int BuildupPerTick = 1;
        private const int FadeTicks = 14;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(BlightBreath));

        public override void SetDefaults()
        {
            Projectile.width = 44;
            Projectile.height = 44;
            Projectile.hostile = false; // pure Blight buildup hazard cloud; the spear itself handles direct hit damage
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = LifetimeTicks;
        }

        public override void AI()
        {
            float age = LifetimeTicks - Projectile.timeLeft;
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            float growth = MathHelper.Clamp(age / 12f, 0.5f, 1f);

            Lighting.AddLight(Projectile.Center, DemonElement.BreathLightColor(DemonTier.Defiled) * fade * 0.75f);

            // Server-authoritative 1 Blight buildup per tick while standing in the cloud (none while dodge-rolling).
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                ulong currentTick = Main.GameUpdateCount;
                for (int i = 0; i < Main.maxPlayers; i++)
                {
                    Player player = Main.player[i];
                    if (!player.active || player.dead || !Projectile.Hitbox.Intersects(player.Hitbox))
                    {
                        continue;
                    }

                    if (player.GetModPlayer<tsorcRevampPlayer>().isDodging)
                    {
                        continue;
                    }

                    BlightPlayer blightPlayer = player.GetModPlayer<BlightPlayer>();
                    if (currentTick < blightPlayer.NextBlightBreathBuildupTick)
                    {
                        continue;
                    }

                    blightPlayer.NextBlightBreathBuildupTick = currentTick + 1;
                    blightPlayer.ApplyBuildupAuthoritative(BuildupPerTick, syncImmediately: false);
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            // Same black Wraith + pale-gold YellowTorch breath dust layers as DemonBreath / BlightBreath.
            int bodyCount = fade < 1f ? 1 : 2;
            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 spot = Projectile.Center + Main.rand.NextVector2Circular(16f, 14f);
                float bodyScale = Main.rand.NextFloat(1.05f, 1.55f) * growth * fade;
                if (i == 1)
                {
                    bodyScale *= 0.7f;
                }

                Dust flame = Dust.NewDustPerfect(spot, DustID.Wraith, new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), -Main.rand.NextFloat(0.8f, 2.2f)), 60, default, bodyScale);
                flame.noGravity = true;
                flame.noLight = true;
            }

            Vector2 fineSpot = Projectile.Center + Main.rand.NextVector2Circular(16f, 12f);
            Dust fine = Dust.NewDustPerfect(fineSpot, DustID.Wraith, new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), -Main.rand.NextFloat(1.4f, 3.2f)), 110, default, Main.rand.NextFloat(0.55f, 0.9f) * fade);
            fine.noGravity = true;
            fine.noLight = true;

            DemonElement.SpawnBreathAccent(DemonTier.Defiled, Projectile.position, Projectile.width, Projectile.height, new Vector2(Main.rand.NextFloat(-0.5f, 0.5f), -Main.rand.NextFloat(1f, 2.6f)), Main.rand.NextFloat(0.95f, 1.35f) * fade);

            if (Main.rand.NextBool(3))
            {
                DemonElement.SpawnHaze(DemonTier.Defiled, Projectile.Center + Main.rand.NextVector2Circular(14f, 10f), new Vector2(0f, -0.5f));
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            float age = LifetimeTicks - Projectile.timeLeft;
            float growth = MathHelper.Clamp((age + 1f) / 6f, 0f, 1f);
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);
            float spinDirection = (Projectile.identity & 1) == 0 ? -1f : 1f;
            float rotation = Projectile.identity * 2.399963f + age * 0.08f * spinDirection;
            float drawScale = 0.85f * growth * MathHelper.Lerp(0.9f, 1.15f, age / LifetimeTicks);
            Color drawColor = Color.White * (0.55f * fade);
            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, null, drawColor, rotation, texture.Size() * 0.5f, drawScale, SpriteEffects.None, 0f);
            return false;
        }
    }

    // Defiled Demon's piercing black-flame wave: ai[0] = 0 for SpearBarrage finisher's aimed lance wave;
    // ai[0] = 1 for VaultPlunge landing's low floor-hugging cursed shockwave (ai[1] = -1/+1 direction).
    public class DemonSpearWave : ModProjectile
    {
        public const float ModeLanceWave = 0f;
        public const float ModeGroundWave = 1f;
        private const int LanceLifetimeTicks = 28;
        private const int GroundLifetimeTicks = 30;
        private const int FadeTicks = 10;
        private const float GroundWaveSpeed = 9f;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 32;
            Projectile.height = 32;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = true;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = LanceLifetimeTicks;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void OnSpawn(IEntitySource source)
        {
            if (Projectile.ai[0] == ModeGroundWave)
            {
                Projectile.timeLeft = GroundLifetimeTicks;
                Projectile.tileCollide = false; // hugs terrain via TryFindGroundY, stops cleanly at walls or gaps
            }
        }

        public override void AI()
        {
            float fade = MathHelper.Clamp(Projectile.timeLeft / (float)FadeTicks, 0f, 1f);

            if (Projectile.ai[0] == ModeGroundWave)
            {
                float direction = Projectile.ai[1] < 0f ? -1f : 1f;
                float nextX = Projectile.Center.X + direction * GroundWaveSpeed;
                bool hasFloor = Weapons.PuppetGroundDustWave.TryFindGroundY(nextX, Projectile.Bottom.Y - 12f, out float groundY);
                bool hitWall = Collision.SolidCollision(new Vector2(nextX - 8f, Projectile.Bottom.Y - 24f), 16, 18);

                if (!hasFloor || hitWall || Math.Abs(groundY - Projectile.Bottom.Y) > 48f)
                {
                    Projectile.Kill();
                    return;
                }

                Projectile.velocity = Vector2.Zero;
                Projectile.position.X += direction * GroundWaveSpeed;
                Projectile.position.Y = groundY - Projectile.height;

                Lighting.AddLight(Projectile.Center, DemonElement.LightColor(DemonTier.Defiled) * fade);
                if (!Main.dedServ)
                {
                    Vector2 step = new Vector2(direction * GroundWaveSpeed, 0f);
                    DemonElement.SpawnTrail(DemonTier.Defiled, Projectile.Bottom - new Vector2(0f, 12f), step, 10f, 4, fade);
                }

                return;
            }

            Lighting.AddLight(Projectile.Center, DemonElement.LightColor(DemonTier.Defiled) * fade);
            if (!Main.dedServ)
            {
                DemonElement.SpawnTrail(DemonTier.Defiled, Projectile.Center, Projectile.velocity, 10f, 4, fade);
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            DemonElement.ApplyHitDebuff(target, DemonTier.Defiled, 0, 15);
        }

        public override void OnKill(int timeLeft)
        {
            DemonElement.SpawnBurst(DemonTier.Defiled, Projectile.Center, 24, 4.5f);
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.45f, Pitch = -0.3f, MaxInstances = 4 }, Projectile.Center);
            }
        }
    }

    // Phase-2 SpearConsecrate staggered black-flame floor eruption. ai[0] = tell duration in ticks (46..102).
    // Boils thick black smoke and curse-pink flames on the floor, erupts into a dense 64x260px column for 22 ticks (Curse +20), then fades.
    public class DemonFlamePillar : ModProjectile
    {
        private const int PillarWidth = 64;
        private const int TellHeight = 24;
        private const int EruptHeight = 260;
        private const int EruptTicks = 22;
        private const int FadeTicks = 14;
        private const int CurseAmount = 20;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = PillarWidth;
            Projectile.height = TellHeight;
            Projectile.hostile = false;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 240;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override void AI()
        {
            Projectile.localAI[0]++;
            int age = (int)Projectile.localAI[0];
            int eruptStart = Math.Max(20, (int)Projectile.ai[0]);
            int eruptEnd = eruptStart + EruptTicks;
            int totalLifetime = eruptEnd + FadeTicks;

            if (age > totalLifetime)
            {
                Projectile.Kill();
                return;
            }

            Projectile.timeLeft = Math.Max(2, totalLifetime - age + 2);

            if (age == eruptStart + 1)
            {
                Vector2 floorAnchor = Projectile.Bottom;
                Projectile.height = EruptHeight;
                Projectile.Bottom = floorAnchor;

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.72f, Pitch = -0.35f, MaxInstances = 6 }, floorAnchor);
                    UsefulFunctions.ScreenShake(floorAnchor, 3.8f, 12, 5f, 900f);
                    DemonElement.SpawnBurst(DemonTier.Defiled, floorAnchor - new Vector2(0f, 22f), 42, 6.5f);
                }
            }

            bool erupting = age > eruptStart && age <= eruptEnd;
            Projectile.hostile = erupting;

            if (age == eruptStart - 10 && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.4f, Pitch = 0.4f, MaxInstances = 4 }, Projectile.Bottom);
            }

            if (Main.dedServ)
            {
                return;
            }

            Vector2 floorCenter = Projectile.Bottom;
            float halfWidth = PillarWidth * 0.5f - 2f;

            if (age <= eruptStart)
            {
                // Thick 3-layer boiling ground fissure (black Wraith core + cursed pink accents + billowing haze + rising sparks).
                float progress = MathHelper.Clamp(age / (float)eruptStart, 0f, 1f);
                int bodyCount = 4 + (int)(progress * 4.5f);
                for (int i = 0; i < bodyCount; i++)
                {
                    Vector2 spot = floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(1f, 12f));
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-0.7f, 0.7f), -MathHelper.Lerp(1.6f, 5.8f, progress));
                    Dust boil = Dust.NewDustPerfect(spot, DustID.Wraith, velocity, 45, default, MathHelper.Lerp(1.0f, 1.65f, progress));
                    boil.noGravity = true;
                    boil.noLight = true;
                }

                int accentCount = 3 + (int)(progress * 2.5f);
                for (int i = 0; i < accentCount; i++)
                {
                    DemonElement.SpawnAccent(
                        DemonTier.Defiled,
                        floorCenter - new Vector2(halfWidth, 10f),
                        PillarWidth - 4,
                        10,
                        new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), -MathHelper.Lerp(2f, 5.2f, progress)),
                        MathHelper.Lerp(0.95f, 1.45f, progress));
                }

                DemonElement.SpawnHaze(DemonTier.Defiled, floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(2f, 12f)), new Vector2(0f, -1.2f));
                if (progress > 0.5f)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        DemonElement.SpawnSpark(DemonTier.Defiled, floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -4f), new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(4.5f, 8.5f)), 1.05f);
                    }
                }

                Lighting.AddLight(floorCenter - new Vector2(0f, 20f), DemonElement.LightColor(DemonTier.Defiled) * (0.35f + 0.75f * progress));
                return;
            }

            if (erupting)
            {
                // Thick roaring 3-layer column of cursed black flame + vibrant pink accents + bright rising sparks + smoke haze.
                for (int i = 0; i < 12; i++)
                {
                    Vector2 spot = floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(4f, EruptHeight * 0.92f));
                    Dust flame = Dust.NewDustPerfect(spot, DustID.Wraith, new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), -Main.rand.NextFloat(6.5f, 11.5f)), 35, default, Main.rand.NextFloat(1.2f, 1.75f));
                    flame.noGravity = true;
                    flame.noLight = true;
                }

                for (int i = 0; i < 6; i++)
                {
                    DemonElement.SpawnAccent(DemonTier.Defiled, Projectile.position, Projectile.width, Projectile.height, new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), -Main.rand.NextFloat(5f, 8.5f)), Main.rand.NextFloat(1.1f, 1.55f));
                }

                for (int i = 0; i < 5; i++)
                {
                    Vector2 sparkSpot = floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth + 4f, halfWidth - 4f), -Main.rand.NextFloat(4f, EruptHeight * 0.85f));
                    DemonElement.SpawnSpark(DemonTier.Defiled, sparkSpot, new Vector2(Main.rand.NextFloat(-1.4f, 1.4f), -Main.rand.NextFloat(8f, 12.5f)), Main.rand.NextFloat(0.95f, 1.25f));
                }

                for (int i = 0; i < 3; i++)
                {
                    DemonElement.SpawnHaze(DemonTier.Defiled, floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(10f, EruptHeight * 0.75f)), new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), -2.4f));
                }

                Lighting.AddLight(Projectile.Center, DemonElement.LightColor(DemonTier.Defiled) * 1.15f);
                return;
            }

            // Harmless fade-out smoke after the pillar dies down.
            float fade = MathHelper.Clamp((totalLifetime - age) / (float)FadeTicks, 0f, 1f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 spot = floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(8f, EruptHeight * 0.8f));
                Dust ember = Dust.NewDustPerfect(spot, DustID.Wraith, new Vector2(0f, -Main.rand.NextFloat(1.2f, 3f)), 75, default, Main.rand.NextFloat(0.95f, 1.4f) * fade);
                ember.noGravity = true;
                ember.noLight = true;
            }

            for (int i = 0; i < 2; i++)
            {
                DemonElement.SpawnHaze(DemonTier.Defiled, floorCenter + new Vector2(Main.rand.NextFloat(-halfWidth, halfWidth), -Main.rand.NextFloat(16f, EruptHeight * 0.65f)), new Vector2(0f, -1.5f));
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            DemonElement.ApplyHitDebuff(target, DemonTier.Defiled, 0, CurseAmount);
        }
    }
}
