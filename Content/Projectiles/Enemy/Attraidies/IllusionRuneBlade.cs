using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.Content.Projectiles.Enemy.Attraidies
{
    // Spec: real 56x56 Rune Blade (tip upper-right), grip (9,47), tip (54,1), scale 128/64.35.
    // 40t staff tell, then the blade forms and hangs frozen in its wound-up pose for 36t while the staff gestures.
    // The grip orbits the caster (RuneBladeConjuration.GripOffset) with the blade pointing outward: 111deg from over his
    // head to the floor in front, or the reverse. 15 live ticks, then harmless rest + 16t blue dissolve.
    // No debuff, no child attacks.
    // Spectral blade deliberately ignores tiles, but throws blue dust where it passes through their surface.
    public class IllusionRuneBlade : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Items.Weapons.Melee.Broadswords.RuneBlade));

        private const int FormTicks = 6;            // fade-in at the start of the hang, so it is fully visible for 30t
        private const float CommitGlintAge = -20f;  // white flash at the tip, 20t before the cut starts
        private const float SurfaceScanStep = 4f;   // px between tile checks along the blade
        private const int ArcSamples = 12;          // tip positions checked per tick; about 6px apart at peak speed
        private const float ImpactGapTicks = 5f;    // minimum ticks between two ground bursts in one cut
        private const float HiltLength = 14f;       // the hilt end deals no damage and sheds no dust

        public static readonly Color Blue = new Color(65, 165, 255);
        private static readonly Color SparkColor = new Color(215, 240, 255);
        private static readonly Color HazeColor = new Color(60, 105, 170);

        private bool _born;
        private bool _swung;
        private bool _ending;
        // Caster centre the grip orbits, this tick and last tick. Projectile.Center is the grip itself.
        private Vector2 _bodyCenter;
        private Vector2 _previousBodyCenter;

        // Where the blade last broke a tile surface. Visual only, so each client tracks its own.
        private bool _hasSurfacePoint;
        private Vector2 _lastSurfacePoint;
        private float _lastImpactAge = -ImpactGapTicks;

        private int Facing => Projectile.ai[1] >= 0f ? 1 : -1;
        private bool Underhand => Math.Abs(Projectile.ai[1]) > 1.5f;

        // Swing clock in ticks: spawns at -HangTicks, holds the start pose until 0, then runs the cut.
        private float Age => Projectile.ai[2];
        private float Angle(float age) => RuneBladeConjuration.WorldAngle(RuneBladeConjuration.BladeSweep(Underhand, age), Facing);
        private float Fade => MathHelper.Clamp(Projectile.timeLeft / (float)RuneBladeConjuration.FadeTicks, 0f, 1f);

        public override void SetDefaults()
        {
            Projectile.width = 12;
            Projectile.height = 12;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = RuneBladeConjuration.HangTicks + RuneBladeConjuration.SweepTicks + RuneBladeConjuration.FadeTicks;
            Projectile.alpha = 50;
            Projectile.DamageType = DamageClass.Magic;
        }

        public override bool ShouldUpdatePosition() => false;

        public override bool? CanDamage() => !_ending && RuneBladeConjuration.Live(Age) ? null : false;

        public override void AI()
        {
            if (!_born)
            {
                _bodyCenter = Projectile.Center - RuneBladeConjuration.GripOffset(RuneBladeConjuration.BladeSweep(Underhand, Age), Facing);
            }

            _previousBodyCenter = _bodyCenter;
            int index = (int)Projectile.ai[0];
            bool ownerValid = index >= 0 && index < Main.maxNPCs && Main.npc[index].active
                && Main.npc[index].ModNPC is IRuneBladeCaster owner && owner.RuneBladeChannelActive;

            if (ownerValid && !_ending)
            {
                _bodyCenter = Main.npc[index].Center;
            }
            else if (Main.netMode != NetmodeID.MultiplayerClient && !_ending)
            {
                // Stagger, death or a cancelled follow-up: freeze the pose and dissolve without damage.
                _ending = true;
                Projectile.timeLeft = Math.Min(Projectile.timeLeft, RuneBladeConjuration.FadeTicks);
                Projectile.netUpdate = true;
            }

            // Sweep ordinary caster movement with the angular cut; never turn a network
            // correction/teleport into a long invisible collision segment.
            if (Vector2.DistanceSquared(_previousBodyCenter, _bodyCenter) > 144f)
            {
                _previousBodyCenter = _bodyCenter;
            }

            if (!_ending)
            {
                Projectile.ai[2]++;
            }

            float forming = MathHelper.Clamp((Age + RuneBladeConjuration.HangTicks) / FormTicks, 0f, 1f);
            Projectile.rotation = Angle(Age);
            Projectile.Center = GripAt(Age, 1f);
            Projectile.alpha = 255 - (int)(205f * Fade * forming);

            bool justBorn = !_born;
            _born = true;

            if (Main.dedServ)
            {
                return;
            }

            Lighting.AddLight(Projectile.Center, Blue.ToVector3() * 0.4f * Fade);
            Vector2 bladeDirection = Projectile.rotation.ToRotationVector2();

            if (justBorn)
            {
                BladeBurst(30, 16, 10);
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.7f, Pitch = 0.3f }, Projectile.Center);
            }

            if (!_ending && Age <= 0f)
            {
                HangDust(bladeDirection);
            }

            if (!_ending && Age >= 1f)
            {
                if (!_swung)
                {
                    _swung = true;
                    SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.6f }, Projectile.Center);
                }

                if (RuneBladeConjuration.Live(Age))
                {
                    SlashDust();
                    SurfaceDust(bladeDirection);
                }
            }

            // Dissolve: motes lift off the whole blade while it fades.
            if (Projectile.timeLeft <= RuneBladeConjuration.FadeTicks)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 point = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
                    Dust mote = Dust.NewDustPerfect(point, DustID.TintableDustLighted,
                        new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(0.6f, 2f)), 45, Blue, Main.rand.NextFloat(0.9f, 1.3f));
                    mote.noGravity = true;
                }
            }
        }

        // Grip position at a swing age. tickShare (0..1) blends the caster's own movement across the current tick.
        private Vector2 GripAt(float age, float tickShare)
        {
            Vector2 body = Vector2.Lerp(_previousBodyCenter, _bodyCenter, tickShare);
            return body + RuneBladeConjuration.GripOffset(RuneBladeConjuration.BladeSweep(Underhand, age), Facing);
        }

        // Tell: motes stream into the frozen blade from both sides, ramping 2 -> 4 per tick as the cut nears.
        private void HangDust(Vector2 bladeDirection)
        {
            float progress = MathHelper.Clamp(1f + Age / RuneBladeConjuration.HangTicks, 0f, 1f);
            Vector2 sideways = new Vector2(-bladeDirection.Y, bladeDirection.X);
            int gatherCount = 2 + (int)(progress * 2f);

            for (int i = 0; i < gatherCount; i++)
            {
                Vector2 bladePoint = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
                float side = Main.rand.NextBool() ? 1f : -1f;
                Vector2 offset = sideways * side * Main.rand.NextFloat(16f, 34f);
                Dust mote = Dust.NewDustPerfect(bladePoint + offset, DustID.TintableDustLighted, -offset * 0.09f, 45, Blue, Main.rand.NextFloat(0.9f, 1.3f));
                mote.noGravity = true;
            }

            Vector2 glintPoint = Projectile.Center + bladeDirection * Main.rand.NextFloat(HiltLength, RuneBladeConjuration.Reach);
            Dust glint = Dust.NewDustPerfect(glintPoint, DustID.TintableDustLighted, Main.rand.NextVector2Circular(0.6f, 0.6f), 0, SparkColor, Main.rand.NextFloat(0.5f, 0.85f));
            glint.noGravity = true;

            // Commit flash: the cut starts 20t from here.
            if (Age == CommitGlintAge)
            {
                Vector2 tip = Projectile.Center + bladeDirection * RuneBladeConjuration.Reach;
                SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.7f, Pitch = 0.4f }, tip);

                for (int i = 0; i < 18; i++)
                {
                    Dust flash = Dust.NewDustPerfect(tip, DustID.TintableDustLighted, Main.rand.NextVector2CircularEdge(4f, 4f), 0, SparkColor, Main.rand.NextFloat(0.8f, 1.2f));
                    flash.noGravity = true;
                }
            }
        }

        // The slash itself is drawn only in dust: a tip-heavy crescent filled along the arc covered this tick.
        // Body spacing is about 3px of tip travel per mote, so the ~70px/t peak leaves no gaps.
        private void SlashDust()
        {
            float angleDelta = Angle(Age) - Angle(Age - 1f);
            float spinDirection = Math.Sign(angleDelta);
            Vector2 tipBefore = GripAt(Age - 1f, 0f) + Angle(Age - 1f).ToRotationVector2() * RuneBladeConjuration.Reach;
            Vector2 tipNow = Projectile.Center + Angle(Age).ToRotationVector2() * RuneBladeConjuration.Reach;
            float tipTravel = Vector2.Distance(tipBefore, tipNow);
            int bodyCount = 2 + (int)Math.Ceiling(tipTravel / 3f);
            int sparkCount = 1 + (int)Math.Ceiling(tipTravel / 8f);
            int hazeCount = 1 + (int)(tipTravel / 28f);

            for (int i = 0; i < bodyCount + sparkCount + hazeCount; i++)
            {
                // Random point in this tick's motion, so the motes fill the wedge instead of lining up on one spoke.
                float tickShare = Main.rand.NextFloat();
                Vector2 direction = Angle(Age - 1f + tickShare).ToRotationVector2();
                Vector2 sweepDirection = new Vector2(-direction.Y, direction.X) * spinDirection;
                Vector2 pivot = GripAt(Age - 1f + tickShare, tickShare);
                float inward = Main.rand.NextFloat();

                if (i < bodyCount)
                {
                    // Squared, so most motes sit near the tip and the crescent thins toward the hilt.
                    Vector2 point = pivot + direction * RuneBladeConjuration.Reach * (1f - 0.4f * inward * inward);
                    int dustType = i % 3 == 0 ? DustID.BlueTorch : DustID.TintableDustLighted;
                    Dust body = Dust.NewDustPerfect(point, dustType, sweepDirection * Main.rand.NextFloat(1.2f, 3.4f) + direction * 0.4f,
                        40, Blue, Main.rand.NextFloat(0.9f, 1.4f));
                    body.noGravity = true;
                }
                else if (i < bodyCount + sparkCount)
                {
                    Vector2 point = pivot + direction * RuneBladeConjuration.Reach * (1f - 0.08f * inward);
                    Dust spark = Dust.NewDustPerfect(point, DustID.TintableDustLighted, sweepDirection * Main.rand.NextFloat(4f, 7f) + direction,
                        0, SparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                    spark.noGravity = true;
                }
                else
                {
                    Vector2 point = pivot + direction * RuneBladeConjuration.Reach * (1f - 0.4f * inward);
                    Dust haze = Dust.NewDustPerfect(point, DustID.Smoke, sweepDirection * Main.rand.NextFloat(0.5f, 1.4f), 150, HazeColor, Main.rand.NextFloat(0.55f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.25f, 1.6f);
                    haze.noGravity = true;
                    haze.noLight = true;
                }
            }
        }

        // The blade passes through tiles, so "impact" is the moment its tip crosses a tile surface.
        // Overhand cuts strike the floor in front; underhand cuts start dug in and burst up off it.
        private void SurfaceDust(Vector2 bladeDirection)
        {
            // Walk the tip along this tick's arc (up to about 70px) to find where it entered or left solid tiles.
            bool wasBuried = IsSolidAt(GripAt(Age - 1f, 0f) + Angle(Age - 1f).ToRotationVector2() * RuneBladeConjuration.Reach);

            for (int i = 1; i <= ArcSamples; i++)
            {
                float tickShare = i / (float)ArcSamples;
                Vector2 tip = GripAt(Age - 1f + tickShare, tickShare) + Angle(Age - 1f + tickShare).ToRotationVector2() * RuneBladeConjuration.Reach;
                bool buried = IsSolidAt(tip);

                // The gap stops a one-tile platform from bursting on both of its faces.
                if (buried != wasBuried && Age - _lastImpactAge >= ImpactGapTicks)
                {
                    _lastImpactAge = Age;
                    ImpactBurst(tip, bladeDirection);
                    // Start the furrow at the hit, so a blade landing flat throws dust along its whole length.
                    _lastSurfacePoint = tip;
                    _hasSurfacePoint = true;
                }

                wasBuried = buried;
            }

            if (!wasBuried)
            {
                _hasSurfacePoint = false;
                return;
            }

            // Furrow: while the tip is underground, kick dust up where the blade breaks the surface.
            for (float distance = RuneBladeConjuration.Reach; distance >= HiltLength; distance -= SurfaceScanStep)
            {
                Vector2 surfacePoint = Projectile.Center + bladeDirection * distance;

                if (IsSolidAt(surfacePoint))
                {
                    continue;
                }

                if (!_hasSurfacePoint)
                {
                    _lastSurfacePoint = surfacePoint;
                }

                int furrowCount = Math.Min(34, 4 + (int)(Vector2.Distance(_lastSurfacePoint, surfacePoint) / 5f));

                for (int i = 0; i < furrowCount; i++)
                {
                    Vector2 point = Vector2.Lerp(_lastSurfacePoint, surfacePoint, Main.rand.NextFloat());
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), -Main.rand.NextFloat(1.5f, 4.5f));
                    Dust furrow;

                    if (i % 3 == 0)
                    {
                        furrow = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity * 1.6f, 0, SparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                    }
                    else
                    {
                        furrow = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity, 45, Blue, Main.rand.NextFloat(1f, 1.5f));
                    }

                    furrow.noGravity = true;
                }

                _lastSurfacePoint = surfacePoint;
                _hasSurfacePoint = true;
                return;
            }

            // Blade and hilt are both underground: nothing breaks the surface this tick.
            _hasSurfacePoint = false;
        }

        private static bool IsSolidAt(Vector2 worldPoint)
        {
            Point tilePoint = worldPoint.ToTileCoordinates();

            if (!WorldGen.InWorld(tilePoint.X, tilePoint.Y))
            {
                return false;
            }

            Tile tile = Main.tile[tilePoint.X, tilePoint.Y];
            return tile.HasUnactuatedTile && Main.tileSolid[tile.TileType];
        }

        // Ground hit: a fan of blue off the surface, two low jets running along it, fast white sparks and a slow haze.
        private void ImpactBurst(Vector2 point, Vector2 bladeDirection)
        {
            // Floors throw dust straight up. Walls and ceilings (solid above the hit) throw it back along the blade.
            Vector2 normal = -Vector2.UnitY;

            if (IsSolidAt(point - new Vector2(0f, 16f)))
            {
                normal = -bladeDirection;
            }

            Vector2 alongSurface = new Vector2(-normal.Y, normal.X);
            SoundEngine.PlaySound(SoundID.DD2_MonkStaffGroundImpact with { Volume = 0.8f, Pitch = 0.2f }, point);
            Lighting.AddLight(point, Blue.ToVector3() * 1.2f);

            for (int i = 0; i < 40; i++)
            {
                Vector2 velocity = normal.RotatedBy(Main.rand.NextFloat(-0.9f, 0.9f)) * Main.rand.NextFloat(2.5f, 10f);
                int dustType = i % 3 == 0 ? DustID.BlueTorch : DustID.TintableDustLighted;
                Dust body = Dust.NewDustPerfect(point + alongSurface * Main.rand.NextFloat(-10f, 10f), dustType, velocity, 40, Blue, Main.rand.NextFloat(1f, 1.6f));
                body.noGravity = true;
            }

            for (int i = 0; i < 24; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Vector2 velocity = alongSurface * side * Main.rand.NextFloat(3f, 9f) + normal * Main.rand.NextFloat(0.2f, 1.2f);
                Dust jet = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity, 45, Blue, Main.rand.NextFloat(0.95f, 1.4f));
                jet.noGravity = true;
            }

            for (int i = 0; i < 22; i++)
            {
                Vector2 velocity = normal.RotatedBy(Main.rand.NextFloat(-0.8f, 0.8f)) * Main.rand.NextFloat(8f, 15f);
                Dust spark = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity, 0, SparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 14; i++)
            {
                Vector2 velocity = alongSurface * Main.rand.NextFloat(-2f, 2f) + normal * Main.rand.NextFloat(0.4f, 1.8f);
                Dust haze = Dust.NewDustPerfect(point + alongSurface * Main.rand.NextFloat(-18f, 18f), DustID.Smoke, velocity, 150, HazeColor, Main.rand.NextFloat(0.55f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
                haze.noGravity = true;
                haze.noLight = true;
            }
        }

        // Birth and breakup: three layers scattered along the whole blade.
        private void BladeBurst(int bodyCount, int sparkCount, int hazeCount)
        {
            Vector2 bladeDirection = Angle(Age).ToRotationVector2();

            for (int i = 0; i < bodyCount + sparkCount + hazeCount; i++)
            {
                Vector2 point = Projectile.Center + bladeDirection * Main.rand.NextFloat(8f, RuneBladeConjuration.Reach);

                if (i < bodyCount)
                {
                    Dust body = Dust.NewDustPerfect(point, DustID.TintableDustLighted, Main.rand.NextVector2Circular(3f, 3f), 45, Blue, Main.rand.NextFloat(0.95f, 1.5f));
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

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (_ending || !RuneBladeConjuration.Live(Age)) return false;
            float start = Angle(Age - 1f), end = Angle(Age);
            int samples = Math.Max(1, (int)Math.Ceiling(Math.Abs(end - start) / MathHelper.ToRadians(4f)));
            for (int i = 0; i <= samples; i++)
            {
                float tickShare = i / (float)samples;
                Vector2 direction = Angle(Age - 1f + tickShare).ToRotationVector2();
                Vector2 pivot = GripAt(Age - 1f + tickShare, tickShare);
                float collisionPoint = 0f;
                if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                    pivot + direction * HiltLength, pivot + direction * RuneBladeConjuration.Reach,
                    10f, ref collisionPoint)) return true;
            }
            return false;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D sword = TextureAssets.Projectile[Type].Value;
            SpriteEffects swordFlip = SpriteEffects.None;
            Vector2 grip = new Vector2(9f, 47f);
            float swordRotation = Projectile.rotation + MathHelper.PiOver4;

            if (Facing == -1)
            {
                swordFlip = SpriteEffects.FlipHorizontally;
                grip.X = sword.Width - 9f;
                swordRotation = Projectile.rotation - MathHelper.Pi * 1.25f;
            }

            Main.EntitySpriteDraw(sword, Projectile.Center - Main.screenPosition, null,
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
            writer.Write(_ending);
            writer.Write((short)Projectile.timeLeft);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            _ending = reader.ReadBoolean();
            Projectile.timeLeft = reader.ReadInt16();
        }
    }
}
