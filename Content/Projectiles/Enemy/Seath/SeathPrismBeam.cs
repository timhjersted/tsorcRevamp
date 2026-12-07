using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Prismatic crystal laser for Seath's Prism Beam (A7) and Moonlight Requiem (A10).
    /// ai[0] = anchor NPC whoAmI (Seath head or struck Primordial Crystal); ai[1] = mode
    /// (0 = A7 60-deg sweep, 1 = A7 refracting primary, 2 = A7 refracted crystal child, 3 = A10 360-deg Requiem sweep);
    /// ai[2] = angular sweep speed in rad/tick (0 for refracted rays). Initial Projectile.velocity carries the start heading.
    /// </summary>
    public class SeathPrismBeam : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public const float ModeSweep = 0f;
        public const float ModeRefractPrimary = 1f;
        public const float ModeRefractChild = 2f;
        public const float ModeRequiem = 3f;
        public const float ModePrismThread = 4f;

        public const int BeamTelegraphTicks = 30;
        public const int SweepActiveTicks = 75;
        public const int RefractFlareTicks = 20;
        public const int RefractChildActiveTicks = 40;
        public const int RequiemSweepTicks = 240;
        public const int PrismThreadTellTicks = 45;
        public const int PrismThreadActiveTicks = 40;

        private const int FadeOutTicks = 10;
        private const float BeamTelegraphOpacity = 0.10f;
        private const float BeamTelegraphWidthScale = 0.70f;
        private const float ThreadTelegraphOpacity = 0.14f;
        private const float ThreadTelegraphWidthScale = 0.50f;
        private const float DefaultBeamLength = 1250f;
        private const float RequiemBeamLength = 1400f;
        private const int WallBounceCount = 4;
        private const int MaxThreadSegments = 6; // up to 1 crystal bridge + 1 wall approach + 4 wall bounces
        private const int MaxGroundEruptionsPerBeam = 48;
        private const float WallRayMaxLength = 1350f;
        private const float BounceRayMaxLength = 1250f;
        private const float WallRayStepPixels = 8f;
        private const float BeamQuadHeight = 72f;
        private const float ThreadQuadHeight = 52f;
        private const float BeamHitWidth = 28f;
        private const float ThreadHitWidth = 22f;

        private static Asset<Effect> beamEffect;
        private static Asset<Texture2D> flowNoise;
        private static Asset<Texture2D> detailNoise;

        private float beamAngle;
        private float beamLength = DefaultBeamLength;
        private readonly float[] threadAngles = new float[MaxThreadSegments];
        private readonly float[] threadLengths = new float[MaxThreadSegments];
        private readonly HashSet<int> eruptedGroundBuckets = new HashSet<int>();
        private byte threadSegmentCount;
        private bool threadPathSolved;
        private bool threadAimAtPlayer = true;
        private int struckCrystalIndex = -1;
        private bool initialized;

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 3600;
        }

        public override void SetDefaults()
        {
            // Broadphase covers 4-bounce wall-ricochet beams across the full arena; Colliding narrows hits to each 22-28px line segment.
            Projectile.width = 6000;
            Projectile.height = 6000;
            Projectile.aiStyle = 0;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            // Deliberate wall pass-through: high-energy crystal beam sweeping across the arena.
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
            Projectile.timeLeft = 300;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(threadSegmentCount);
            for (int i = 0; i < threadSegmentCount && i < MaxThreadSegments; i++)
            {
                writer.Write(threadAngles[i]);
                writer.Write(threadLengths[i]);
            }
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            byte count = reader.ReadByte();
            threadSegmentCount = Math.Min(count, (byte)MaxThreadSegments);

            for (int i = 0; i < count; i++)
            {
                float syncedAngle = reader.ReadSingle();
                float syncedLength = reader.ReadSingle();
                if (i < MaxThreadSegments)
                {
                    threadAngles[i] = syncedAngle;
                    threadLengths[i] = syncedLength;
                }
            }

            if (threadSegmentCount >= 2)
            {
                beamAngle = threadAngles[0];
                beamLength = threadLengths[0];
                threadPathSolved = true;
            }
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        private int DelayTicks
        {
            get
            {
                if (Projectile.ai[1] == ModeRefractChild)
                {
                    return RefractFlareTicks;
                }

                if (Projectile.ai[1] == ModePrismThread)
                {
                    return PrismThreadTellTicks;
                }

                return BeamTelegraphTicks;
            }
        }

        public override bool? CanDamage()
        {
            int age = (int)Projectile.localAI[0];
            return age >= DelayTicks && Projectile.timeLeft > 4;
        }

        public override void AI()
        {
            if (!initialized)
            {
                initialized = true;

                // For ModePrismThread, initial velocity.X >= 0 flags this beam to aim its final wall bounce toward the player.
                threadAimAtPlayer = Projectile.velocity.X >= 0f;

                if (Projectile.velocity.LengthSquared() > 0.0001f)
                {
                    beamAngle = Projectile.velocity.ToRotation();
                }

                Projectile.velocity = Vector2.Zero;

                if (Projectile.ai[1] == ModeRequiem)
                {
                    Projectile.timeLeft = BeamTelegraphTicks + RequiemSweepTicks + FadeOutTicks;
                    beamLength = RequiemBeamLength;
                }
                else if (Projectile.ai[1] == ModeRefractChild)
                {
                    Projectile.timeLeft = RefractFlareTicks + RefractChildActiveTicks + FadeOutTicks;
                    beamLength = DefaultBeamLength;
                }
                else if (Projectile.ai[1] == ModePrismThread)
                {
                    Projectile.timeLeft = PrismThreadTellTicks + PrismThreadActiveTicks + FadeOutTicks;
                    beamLength = 320f;
                }
                else
                {
                    Projectile.timeLeft = BeamTelegraphTicks + SweepActiveTicks + FadeOutTicks;
                    beamLength = DefaultBeamLength;
                }

                if (Projectile.ai[1] == ModeRefractPrimary)
                {
                    struckCrystalIndex = FindFirstCrystalAlongRay(Projectile.Center, beamAngle);
                }
            }

            Projectile.velocity = Vector2.Zero;
            int age = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            // Prism Thread handles both single-crystal wall-bounce beams (ai[2] < 0, 2 segments: crystal -> wall -> player bounce)
            // and linked crystal pairs (ai[2] >= 0, 3 segments: crystalA -> crystalB -> wall -> second bounce). Cancels if a crystal breaks.
            if (Projectile.ai[1] == ModePrismThread)
            {
                int crystalAIndex = (int)Projectile.ai[0];
                int crystalBIndex = (int)Projectile.ai[2];
                bool hasSecondCrystal = crystalBIndex >= 0;
                int crystalType = ModContent.NPCType<PrimordialCrystal>();

                bool validA = crystalAIndex >= 0 && crystalAIndex < Main.maxNPCs && Main.npc[crystalAIndex].active && Main.npc[crystalAIndex].type == crystalType;
                bool validB = !hasSecondCrystal || (crystalBIndex < Main.maxNPCs && Main.npc[crystalBIndex].active && Main.npc[crystalBIndex].type == crystalType);

                if (!validA || !validB)
                {
                    Projectile.Kill();
                    return;
                }

                Vector2 endA = Main.npc[crystalAIndex].Center;
                Projectile.Center = endA;

                if (!threadPathSolved)
                {
                    Vector2 crystalBCenter = Vector2.Zero;
                    if (hasSecondCrystal)
                    {
                        crystalBCenter = Main.npc[crystalBIndex].Center;
                    }

                    SolvePrismThreadPath(endA, hasSecondCrystal, crystalBCenter);
                    threadPathSolved = true;

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.netUpdate = true;
                    }
                }
                else if (hasSecondCrystal)
                {
                    Vector2 span = Main.npc[crystalBIndex].Center - endA;
                    beamLength = Math.Max(span.Length(), 16f);
                    if (span.LengthSquared() > 0.01f)
                    {
                        beamAngle = span.ToRotation();
                    }

                    threadAngles[0] = beamAngle;
                    threadLengths[0] = beamLength;
                }

                Projectile.rotation = beamAngle;

                if (Main.dedServ)
                {
                    return;
                }

                Span<Vector2> segStarts = stackalloc Vector2[MaxThreadSegments];
                Span<float> segAngles = stackalloc float[MaxThreadSegments];
                Span<float> segLengths = stackalloc float[MaxThreadSegments];
                int segCount = GetThreadSegments(segStarts, segAngles, segLengths);
                int firstWallVertex = hasSecondCrystal ? 2 : 1;

                if (age < PrismThreadTellTicks)
                {
                    if (age == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.4f }, endA);
                        if (hasSecondCrystal)
                        {
                            SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.4f }, Main.npc[crystalBIndex].Center);
                        }
                    }

                    float flareProgress = (age + 1) / (float)PrismThreadTellTicks;
                    Lighting.AddLight(endA, 0.42f * flareProgress, 0.82f * flareProgress, 1.25f * flareProgress);

                    if (hasSecondCrystal)
                    {
                        Lighting.AddLight(Main.npc[crystalBIndex].Center, 0.42f * flareProgress, 0.82f * flareProgress, 1.25f * flareProgress);
                    }

                    for (int i = 0; i < 3; i++)
                    {
                        float radius = 48f * (1.2f - flareProgress * 0.65f);
                        int dustType = i == 0 ? DustID.AncientLight : DustID.IceTorch;

                        Vector2 offsetA = Main.rand.NextVector2CircularEdge(radius, radius);
                        Dust gatherA = Dust.NewDustPerfect(endA + offsetA, dustType, -offsetA * 0.14f, 20, default, Main.rand.NextFloat(0.85f, 1.35f));
                        gatherA.noGravity = true;

                        if (hasSecondCrystal)
                        {
                            Vector2 endB = Main.npc[crystalBIndex].Center;
                            Vector2 offsetB = Main.rand.NextVector2CircularEdge(radius, radius);
                            Dust gatherB = Dust.NewDustPerfect(endB + offsetB, dustType, -offsetB * 0.14f, 20, default, Main.rand.NextFloat(0.85f, 1.35f));
                            gatherB.noGravity = true;
                        }
                    }

                    // Shimmering focal sparks at every wall bounce vertex so players read all 4 ricochet surfaces during the tell.
                    for (int vertexIndex = firstWallVertex; vertexIndex < segCount; vertexIndex++)
                    {
                        Vector2 bouncePoint = segStarts[vertexIndex];
                        Lighting.AddLight(bouncePoint, 0.30f * flareProgress, 0.65f * flareProgress, 1.05f * flareProgress);

                        int wallType = (age + vertexIndex) % 2 == 0 ? DustID.AncientLight : DustID.PurpleTorch;
                        Dust wallGlint = Dust.NewDustPerfect(
                            bouncePoint + Main.rand.NextVector2Circular(14f, 14f),
                            wallType,
                            Main.rand.NextVector2Circular(1.8f, 1.8f),
                            20,
                            default,
                            Main.rand.NextFloat(0.65f, 1.1f));
                        wallGlint.noGravity = true;
                    }

                    return;
                }

                if (age == PrismThreadTellTicks)
                {
                    Vector2 soundOrigin = endA;
                    if (firstWallVertex < segCount)
                    {
                        soundOrigin = segStarts[firstWallVertex];
                    }

                    SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.65f, Pitch = 0.35f }, soundOrigin);

                    for (int i = 0; i < 12; i++)
                    {
                        int burstType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust snapA = Dust.NewDustPerfect(endA, burstType, Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 7f), 15, default, Main.rand.NextFloat(0.75f, 1.25f));
                        snapA.noGravity = true;

                        if (hasSecondCrystal)
                        {
                            Dust snapB = Dust.NewDustPerfect(Main.npc[crystalBIndex].Center, burstType, Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 7f), 15, default, Main.rand.NextFloat(0.75f, 1.25f));
                            snapB.noGravity = true;
                        }
                    }

                    for (int vertexIndex = firstWallVertex; vertexIndex < segCount; vertexIndex++)
                    {
                        Vector2 bouncePoint = segStarts[vertexIndex];
                        for (int i = 0; i < 6; i++)
                        {
                            int burstType = i % 2 == 0 ? DustID.AncientLight : DustID.IceTorch;
                            Dust snapWall = Dust.NewDustPerfect(bouncePoint, burstType, Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 7.5f), 15, default, Main.rand.NextFloat(0.75f, 1.25f));
                            snapWall.noGravity = true;
                        }
                    }
                }

                // Active prism motes and lighting distributed across all segments of the 4-bounce beam, plus wall spray sparks.
                for (int segIndex = 0; segIndex < segCount; segIndex++)
                {
                    Vector2 segDir = segAngles[segIndex].ToRotationVector2();
                    Vector2 segSide = new Vector2(-segDir.Y, segDir.X);
                    float segLen = segLengths[segIndex];

                    for (int i = 0; i < 2; i++)
                    {
                        float distAlong = Main.rand.NextFloat(12f, Math.Max(16f, segLen - 12f));
                        Vector2 motePos = segStarts[segIndex] + segDir * distAlong + segSide * Main.rand.NextFloat(-12f, 12f);
                        int dustType = i == 0 ? DustID.AncientLight : DustID.IceTorch;
                        Dust mote = Dust.NewDustPerfect(motePos, dustType, segSide * Main.rand.NextFloat(-1.2f, 1.2f), 25, default, Main.rand.NextFloat(0.65f, 1.1f));
                        mote.noGravity = true;
                    }

                    for (float sampleDist = 40f; sampleDist <= segLen; sampleDist += 220f)
                    {
                        Lighting.AddLight(segStarts[segIndex] + segDir * sampleDist, 0.25f, 0.60f, 0.95f);
                    }
                }

                for (int vertexIndex = firstWallVertex; vertexIndex < segCount; vertexIndex++)
                {
                    Vector2 bouncePoint = segStarts[vertexIndex];
                    int sprayType = (age + vertexIndex) % 2 == 0 ? DustID.AncientLight : DustID.PurpleTorch;
                    Dust wallSpray = Dust.NewDustPerfect(bouncePoint, sprayType, Main.rand.NextVector2Unit() * Main.rand.NextFloat(2f, 6f), 20, default, Main.rand.NextFloat(0.7f, 1.2f));
                    wallSpray.noGravity = true;
                }

                return;
            }

            // Keep origin anchored to Seath's mouth (or the struck crystal for refracted child rays).
            int anchorIndex = (int)Projectile.ai[0];
            SeathTheScalelessHead anchoredSeath = null;

            if (anchorIndex >= 0 && anchorIndex < Main.maxNPCs && Main.npc[anchorIndex].active)
            {
                NPC anchorNPC = Main.npc[anchorIndex];
                if (anchorNPC.ModNPC is SeathTheScalelessHead seathHead)
                {
                    anchoredSeath = seathHead;
                    Projectile.Center = seathHead.GetMouthPosition();
                }
                else
                {
                    Projectile.Center = anchorNPC.Center;
                }
            }
            else if (age < DelayTicks)
            {
                Projectile.Kill();
                return;
            }

            // During the 30-tick mouth telegraph, mirror Seath's synced aim vector and stay harmless.
            int delayTicks = DelayTicks;
            bool inMouthTelegraph = Projectile.ai[1] != ModeRefractChild && age < delayTicks;

            if (inMouthTelegraph)
            {
                if (anchoredSeath == null || !anchoredSeath.IsTelegraphingBeam)
                {
                    Projectile.Kill();
                    return;
                }

                beamAngle = anchoredSeath.BreathSweepAngle;

                if (Projectile.ai[1] == ModeRefractPrimary)
                {
                    struckCrystalIndex = FindFirstCrystalAlongRay(Projectile.Center, beamAngle);
                    if (struckCrystalIndex >= 0 && Main.npc[struckCrystalIndex].active && Main.npc[struckCrystalIndex].type == ModContent.NPCType<PrimordialCrystal>())
                    {
                        Vector2 toCrystal = Main.npc[struckCrystalIndex].Center - Projectile.Center;
                        beamLength = MathHelper.Clamp(toCrystal.Length(), 80f, DefaultBeamLength);
                        if (toCrystal.LengthSquared() > 1f)
                        {
                            beamAngle = toCrystal.ToRotation();
                        }
                    }
                    else
                    {
                        beamLength = DefaultBeamLength;
                    }
                }

                Projectile.rotation = beamAngle;
                return;
            }

            // When a refracting primary beam finishes its 30-tick telegraph and ignites, spawn child rays from the struck crystal.
            if (Projectile.ai[1] == ModeRefractPrimary && age == delayTicks)
            {
                struckCrystalIndex = FindFirstCrystalAlongRay(Projectile.Center, beamAngle);

                if (struckCrystalIndex >= 0 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Vector2 hitCrystalCenter = Main.npc[struckCrystalIndex].Center;
                    int crystalType = ModContent.NPCType<PrimordialCrystal>();

                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        if (i == struckCrystalIndex || !Main.npc[i].active || Main.npc[i].type != crystalType)
                        {
                            continue;
                        }

                        Vector2 childDir = (Main.npc[i].Center - hitCrystalCenter).SafeNormalize(Vector2.UnitX);
                        Projectile.NewProjectile(
                            Projectile.GetSource_FromThis(),
                            hitCrystalCenter,
                            childDir,
                            Type,
                            Projectile.damage,
                            2f,
                            Main.myPlayer,
                            struckCrystalIndex,
                            ModeRefractChild,
                            0f);
                    }
                }
            }

            // Refracting primary beam terminates cleanly at the struck crystal if it is still standing.
            if (Projectile.ai[1] == ModeRefractPrimary)
            {
                if (struckCrystalIndex >= 0 && Main.npc[struckCrystalIndex].active && Main.npc[struckCrystalIndex].type == ModContent.NPCType<PrimordialCrystal>())
                {
                    Vector2 toCrystal = Main.npc[struckCrystalIndex].Center - Projectile.Center;
                    beamLength = MathHelper.Clamp(toCrystal.Length(), 80f, DefaultBeamLength);
                    if (toCrystal.LengthSquared() > 1f)
                    {
                        beamAngle = toCrystal.ToRotation();
                    }
                }
                else
                {
                    beamLength = DefaultBeamLength;
                }
            }
            else if (Projectile.ai[2] != 0f && age > delayTicks)
            {
                beamAngle = MathHelper.WrapAngle(beamAngle + Projectile.ai[2]);
            }

            Projectile.rotation = beamAngle;

            // Server-authoritative ground-tile scan for active mouth beams: every touched floor surface spawns a
            // 60-tick azure dust telegraph followed by a 30-tile-tall AzureBlaze eruption (deduplicated per 2-tile column).
            bool isMouthBeam = Projectile.ai[1] == ModeSweep || Projectile.ai[1] == ModeRefractPrimary || Projectile.ai[1] == ModeRequiem;
            if (isMouthBeam && Main.netMode != NetmodeID.MultiplayerClient && age >= delayTicks && Projectile.timeLeft > FadeOutTicks)
            {
                Vector2 scanDir = beamAngle.ToRotationVector2();
                int eruptionType = ModContent.ProjectileType<SeathAzureGroundEruption>();

                for (float dist = 32f; dist <= beamLength && eruptedGroundBuckets.Count < MaxGroundEruptionsPerBeam; dist += 16f)
                {
                    Vector2 sample = Projectile.Center + scanDir * dist;
                    int tileX = (int)(sample.X / 16f);
                    int tileY = (int)(sample.Y / 16f);

                    if (tileX < 6 || tileX >= Main.maxTilesX - 6 || tileY < 6 || tileY >= Main.maxTilesY - 6)
                    {
                        continue;
                    }

                    int groundY = -1;
                    if (IsSolidTileAt(tileX, tileY) && !IsSolidTileAt(tileX, tileY - 1))
                    {
                        groundY = tileY;
                    }
                    else if (!IsSolidTileAt(tileX, tileY) && IsSolidTileAt(tileX, tileY + 1))
                    {
                        groundY = tileY + 1;
                    }

                    if (groundY < 0)
                    {
                        continue;
                    }

                    int bucketX = tileX / 2;
                    if (eruptedGroundBuckets.Add(bucketX))
                    {
                        Vector2 groundAnchor = new Vector2((bucketX * 2 + 1) * 16f, groundY * 16f);
                        Projectile.NewProjectile(
                            Projectile.GetSource_FromThis(),
                            groundAnchor,
                            Vector2.Zero,
                            eruptionType,
                            SeathTheScalelessHead.IceStormDamage,
                            2f,
                            Main.myPlayer);
                    }
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            // Refracted child flare tell (20 ticks on the struck crystal before firing).
            if (Projectile.ai[1] == ModeRefractChild && age < RefractFlareTicks)
            {
                if (age == 0)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.65f, Pitch = 0.55f }, Projectile.Center);
                }

                float flareProgress = (age + 1) / (float)RefractFlareTicks;
                Lighting.AddLight(Projectile.Center, 0.45f * flareProgress, 0.85f * flareProgress, 1.3f * flareProgress);

                for (int i = 0; i < 3; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(44f * (1.2f - flareProgress * 0.6f), 44f * (1.2f - flareProgress * 0.6f));
                    int dustType = i == 0 ? DustID.AncientLight : DustID.IceTorch;
                    Dust flare = Dust.NewDustPerfect(Projectile.Center + offset, dustType, -offset * 0.16f, 20, default, Main.rand.NextFloat(0.85f, 1.35f));
                    flare.noGravity = true;
                }

                return;
            }

            Vector2 direction = beamAngle.ToRotationVector2();
            Vector2 sideways = new Vector2(-direction.Y, direction.X);

            if (age == delayTicks)
            {
                SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.7f, Pitch = 0.25f }, Projectile.Center);

                for (int i = 0; i < 16; i++)
                {
                    Vector2 burstVel = direction.RotatedByRandom(0.65f) * Main.rand.NextFloat(3.5f, 9f);
                    int burstType = i % 3 == 0 ? DustID.AncientLight : DustID.IceTorch;
                    Dust snap = Dust.NewDustPerfect(Projectile.Center, burstType, burstVel, 15, default, Main.rand.NextFloat(0.75f, 1.3f));
                    snap.noGravity = true;
                }
            }

            // Ambient prism motes and lighting along the active beam, including violet-prism accents.
            for (int i = 0; i < 8; i++)
            {
                float distAlong = Main.rand.NextFloat(24f, beamLength);
                Vector2 motePos = Projectile.Center + direction * distAlong + sideways * Main.rand.NextFloat(-16f, 16f);
                int dustType = DustID.Frost;
                int dustAlpha = 30;
                float dustScale = Main.rand.NextFloat(0.75f, 1.2f);

                if (i % 4 == 0)
                {
                    dustType = DustID.AncientLight;
                    dustAlpha = 20;
                    dustScale = Main.rand.NextFloat(0.7f, 1.15f);
                }
                else if (i % 4 == 1)
                {
                    dustType = DustID.PurpleTorch;
                    dustAlpha = 40;
                    dustScale = Main.rand.NextFloat(0.65f, 1.0f);
                }
                else if (i % 4 == 2)
                {
                    dustType = DustID.IceTorch;
                    dustAlpha = 25;
                }

                Dust mote = Dust.NewDustPerfect(motePos, dustType, direction * Main.rand.NextFloat(2f, 5f) + sideways * Main.rand.NextFloat(-1f, 1f), dustAlpha, default, dustScale);
                mote.noGravity = true;
            }

            // Continuous prism spray where a refracting primary beam strikes a Primordial Crystal.
            if (Projectile.ai[1] == ModeRefractPrimary && struckCrystalIndex >= 0 && struckCrystalIndex < Main.maxNPCs)
            {
                NPC struckCrystal = Main.npc[struckCrystalIndex];

                if (struckCrystal.active && struckCrystal.type == ModContent.NPCType<PrimordialCrystal>())
                {
                    for (int i = 0; i < 4; i++)
                    {
                        int sprayType = DustID.IceTorch;
                        int sprayAlpha = 25;

                        if (i == 0)
                        {
                            sprayType = DustID.AncientLight;
                            sprayAlpha = 15;
                        }
                        else if (i == 1)
                        {
                            sprayType = DustID.PurpleTorch;
                            sprayAlpha = 35;
                        }

                        Vector2 sprayVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 6.5f);
                        Dust spray = Dust.NewDustPerfect(struckCrystal.Center, sprayType, sprayVel, sprayAlpha, default, Main.rand.NextFloat(0.7f, 1.25f));
                        spray.noGravity = true;
                    }
                }
            }

            for (float sampleDist = 60f; sampleDist <= beamLength; sampleDist += 180f)
            {
                Lighting.AddLight(Projectile.Center + direction * sampleDist, 0.30f, 0.65f, 1.0f);
            }
        }

        public override void OnKill(int timeLeft)
        {
            if (Main.dedServ)
            {
                return;
            }

            // Early severance burst when a Primordial Crystal breaks while its Prism Thread is active or charging.
            if (Projectile.ai[1] == ModePrismThread && timeLeft > FadeOutTicks)
            {
                Span<Vector2> segStarts = stackalloc Vector2[MaxThreadSegments];
                Span<float> segAngles = stackalloc float[MaxThreadSegments];
                Span<float> segLengths = stackalloc float[MaxThreadSegments];
                int segCount = GetThreadSegments(segStarts, segAngles, segLengths);

                Vector2 soundPos = segStarts[0] + segAngles[0].ToRotationVector2() * (segLengths[0] * 0.5f);
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.5f, Pitch = 0.4f }, soundPos);

                for (int segIndex = 0; segIndex < segCount; segIndex++)
                {
                    Vector2 segDir = segAngles[segIndex].ToRotationVector2();
                    Vector2 segSide = new Vector2(-segDir.Y, segDir.X);
                    float segLen = segLengths[segIndex];

                    for (int i = 0; i < 6; i++)
                    {
                        float distAlong = Main.rand.NextFloat(0.08f, 0.92f) * segLen;
                        Vector2 snapPos = segStarts[segIndex] + segDir * distAlong + segSide * Main.rand.NextFloat(-8f, 8f);
                        int bodyType = DustID.IceTorch;
                        int bodyAlpha = 35;

                        if (i % 3 == 0)
                        {
                            bodyType = DustID.PurpleTorch;
                            bodyAlpha = 45;
                        }
                        else if (i % 3 == 1)
                        {
                            bodyType = DustID.Frost;
                        }

                        Vector2 bodyVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(2f, 5.5f);
                        Dust body = Dust.NewDustPerfect(snapPos, bodyType, bodyVel, bodyAlpha, default, Main.rand.NextFloat(0.85f, 1.35f));
                        body.noGravity = true;
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        float distAlong = Main.rand.NextFloat(0.08f, 0.92f) * segLen;
                        Vector2 sparkPos = segStarts[segIndex] + segDir * distAlong;
                        Vector2 sparkVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(4.5f, 8.5f);
                        Dust spark = Dust.NewDustPerfect(sparkPos, DustID.AncientLight, sparkVel, 15, new Color(220, 250, 255), Main.rand.NextFloat(0.55f, 0.95f));
                        spark.noGravity = true;
                    }

                    for (int i = 0; i < 2; i++)
                    {
                        float distAlong = Main.rand.NextFloat(0.15f, 0.85f) * segLen;
                        Vector2 hazePos = segStarts[segIndex] + segDir * distAlong;
                        Vector2 hazeVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(0.6f, 2f);
                        Dust haze = Dust.NewDustPerfect(hazePos, DustID.Cloud, hazeVel, 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                        haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        haze.noGravity = true;
                    }
                }
            }
        }

        // Solves a 4-bounce wall-ricochet laser chain for ModePrismThread.
        // Single crystal (1st/2nd phase): Crystal -> Wall -> 4 wall bounces (5 segments total), steering at least one bounce at the player.
        // Linked pair (final 3 crystals): CrystalA -> CrystalB -> Wall -> 4 wall bounces (6 segments total), aiming the lead beam at the player.
        private void SolvePrismThreadPath(Vector2 startA, bool hasSecondCrystal, Vector2 endB)
        {
            Player target = null;
            float bestTargetDistSq = 2600f * 2600f;
            Vector2 probeOrigin = hasSecondCrystal ? endB : startA;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player candidate = Main.player[i];
                if (!candidate.active || candidate.dead)
                {
                    continue;
                }

                float distSq = Vector2.DistanceSquared(candidate.Center, probeOrigin);
                if (distSq < bestTargetDistSq)
                {
                    bestTargetDistSq = distSq;
                    target = candidate;
                }
            }

            int firstWallSegIndex = 0;
            Vector2 wallScanOrigin = startA;
            Vector2 firstDir = Vector2.UnitX;
            Vector2 firstWallPos = startA + Vector2.UnitX * 420f;
            Vector2 firstWallNormal = -Vector2.UnitX;
            float firstWallDist = 420f;
            bool foundFirstWall = false;

            if (!hasSecondCrystal)
            {
                threadSegmentCount = 1 + WallBounceCount;
                float bestScore = float.MinValue;
                const int CandidateRays = 24;

                for (int step = 0; step < CandidateRays; step++)
                {
                    float candidateAngle = (step / (float)CandidateRays) * MathHelper.TwoPi;
                    Vector2 dir0 = candidateAngle.ToRotationVector2();

                    if (!RaycastSolidSurface(startA, dir0, WallRayMaxLength, out Vector2 wallPos, out Vector2 wallNormal, out float wallDist))
                    {
                        continue;
                    }

                    if (wallDist < 96f)
                    {
                        continue;
                    }

                    Vector2 reflectDir = Vector2.Reflect(dir0, wallNormal);
                    Vector2 previewDir = reflectDir;
                    float score = 0f;

                    if (target != null)
                    {
                        Vector2 toPlayer = target.Center - wallPos;
                        float playerDist = toPlayer.Length();
                        Vector2 toPlayerDir = toPlayer.SafeNormalize(reflectDir);

                        bool openSide = Vector2.Dot(toPlayerDir, wallNormal) > 0.20f;
                        bool distinctBend = Vector2.Dot(-dir0, toPlayerDir) < 0.88f;
                        bool clearSight = Collision.CanHitLine(wallPos + wallNormal * 18f, 1, 1, target.Center, 1, 1);

                        if (openSide && distinctBend && clearSight)
                        {
                            previewDir = toPlayerDir;
                            float opticalFit = Vector2.Dot(reflectDir, toPlayerDir);
                            score += 1000f + opticalFit * 300f - playerDist * 0.25f;
                        }
                        else if (openSide && distinctBend)
                        {
                            previewDir = toPlayerDir;
                            score += 400f - playerDist * 0.20f;
                        }
                        else
                        {
                            score += 100f;
                        }
                    }

                    score -= MathF.Abs(wallDist - 420f) * 0.22f;
                    RaycastSolidSurface(wallPos + wallNormal * 6f, previewDir, BounceRayMaxLength, out _, out _, out float bounceDist);
                    if (bounceDist < 220f)
                    {
                        score -= 200f;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        foundFirstWall = true;
                        firstDir = dir0;
                        firstWallPos = wallPos;
                        firstWallNormal = wallNormal;
                        firstWallDist = wallDist;
                    }
                }

                if (!foundFirstWall)
                {
                    Vector2 toPlayer = Vector2.UnitX;
                    if (target != null)
                    {
                        toPlayer = (target.Center - startA).SafeNormalize(Vector2.UnitX);
                    }

                    firstDir = new Vector2(-toPlayer.Y, toPlayer.X);
                    firstWallDist = 420f;
                    firstWallPos = startA + firstDir * firstWallDist;
                    firstWallNormal = -firstDir;
                }

                threadAngles[0] = firstDir.ToRotation();
                threadLengths[0] = firstWallDist;
            }
            else
            {
                threadSegmentCount = 2 + WallBounceCount;
                firstWallSegIndex = 1;
                wallScanOrigin = endB;

                Vector2 bridgeSpan = endB - startA;
                float bridgeLength = Math.Max(bridgeSpan.Length(), 16f);
                Vector2 bridgeDir = bridgeSpan.SafeNormalize(Vector2.UnitX);
                float bridgeAngle = bridgeDir.ToRotation();
                threadAngles[0] = bridgeAngle;
                threadLengths[0] = bridgeLength;

                float[] candidateBendDeg = new float[] { 35f, -35f, 55f, -55f, 75f, -75f, 95f, -95f, 115f, -115f, 135f, -135f };
                float bestLinkedScore = float.MinValue;

                for (int i = 0; i < candidateBendDeg.Length; i++)
                {
                    float candidateDir1Angle = MathHelper.WrapAngle(bridgeAngle + MathHelper.ToRadians(candidateBendDeg[i]));
                    Vector2 dir1 = candidateDir1Angle.ToRotationVector2();

                    if (!RaycastSolidSurface(endB, dir1, WallRayMaxLength, out Vector2 wallPos, out Vector2 wallNormal, out float wallDist))
                    {
                        continue;
                    }

                    if (wallDist < 96f)
                    {
                        continue;
                    }

                    Vector2 reflectDir = Vector2.Reflect(dir1, wallNormal);
                    Vector2 previewDir = reflectDir;
                    float score = 0f;

                    if (target != null)
                    {
                        Vector2 toPlayer = target.Center - wallPos;
                        float playerDist = toPlayer.Length();
                        Vector2 toPlayerDir = toPlayer.SafeNormalize(reflectDir);

                        bool openSide = Vector2.Dot(toPlayerDir, wallNormal) > 0.20f;
                        bool distinctBend = Vector2.Dot(-dir1, toPlayerDir) < 0.88f;
                        bool clearSight = Collision.CanHitLine(wallPos + wallNormal * 18f, 1, 1, target.Center, 1, 1);

                        if (threadAimAtPlayer && openSide && distinctBend && clearSight)
                        {
                            previewDir = toPlayerDir;
                            float opticalFit = Vector2.Dot(reflectDir, toPlayerDir);
                            score += 1000f + opticalFit * 280f - playerDist * 0.20f;
                        }
                        else
                        {
                            float alongPlayer = Vector2.Dot(toPlayer, reflectDir);
                            if (alongPlayer > 40f)
                            {
                                float perpDist = MathF.Abs(toPlayer.X * reflectDir.Y - toPlayer.Y * reflectDir.X);
                                score += 550f - MathF.Abs(perpDist - 180f) * 0.65f;
                            }
                            else
                            {
                                score += 120f;
                            }
                        }
                    }

                    RaycastSolidSurface(wallPos + wallNormal * 6f, previewDir, BounceRayMaxLength, out _, out _, out float bounceDist);
                    score -= MathF.Abs(wallDist - 460f) * 0.18f;
                    score -= MathF.Abs(MathF.Abs(candidateBendDeg[i]) - 70f) * 1.2f;
                    if (bounceDist < 220f)
                    {
                        score -= 220f;
                    }

                    if (score > bestLinkedScore)
                    {
                        bestLinkedScore = score;
                        foundFirstWall = true;
                        firstDir = dir1;
                        firstWallPos = wallPos;
                        firstWallNormal = wallNormal;
                        firstWallDist = wallDist;
                    }
                }

                if (!foundFirstWall)
                {
                    float fallbackAngle = MathHelper.WrapAngle(bridgeAngle + MathHelper.ToRadians(55f));
                    firstDir = fallbackAngle.ToRotationVector2();
                    firstWallDist = 460f;
                    firstWallPos = wallScanOrigin + firstDir * firstWallDist;
                    firstWallNormal = -firstDir;
                }

                threadAngles[1] = firstDir.ToRotation();
                threadLengths[1] = firstWallDist;
            }

            // Chain all 4 wall bounces from the first surface impact, ensuring at least one aimed bounce targets the player's position.
            Vector2 currentWallPos = firstWallPos;
            Vector2 currentNormal = firstWallNormal;
            Vector2 incomingDir = firstDir;
            bool targetedPlayer = false;

            for (int bounce = 0; bounce < WallBounceCount; bounce++)
            {
                int segIndex = firstWallSegIndex + 1 + bounce;
                Vector2 reflectDir = Vector2.Reflect(incomingDir, currentNormal);

                if (MathF.Abs(Vector2.Dot(incomingDir, currentNormal)) > 0.90f)
                {
                    float kickSign = bounce % 2 == 0 ? 1f : -1f;
                    if (target != null)
                    {
                        Vector2 wallTangent = new Vector2(-currentNormal.Y, currentNormal.X);
                        float tangentProj = Vector2.Dot(target.Center - currentWallPos, wallTangent);
                        if (tangentProj >= 0f)
                        {
                            kickSign = 1f;
                        }
                        else
                        {
                            kickSign = -1f;
                        }
                    }

                    reflectDir = reflectDir.RotatedBy(kickSign * MathHelper.ToRadians(32f));
                }

                Vector2 nextDir = reflectDir;

                if (!targetedPlayer && threadAimAtPlayer && target != null)
                {
                    Vector2 toPlayer = target.Center - currentWallPos;
                    Vector2 toPlayerDir = toPlayer.SafeNormalize(reflectDir);

                    bool openSide = Vector2.Dot(toPlayerDir, currentNormal) > 0.18f;
                    bool distinctBend = Vector2.Dot(-incomingDir, toPlayerDir) < 0.88f;
                    bool clearSight = Collision.CanHitLine(currentWallPos + currentNormal * 18f, 1, 1, target.Center, 1, 1);
                    bool naturalAngle = bounce >= 2 || Vector2.Dot(reflectDir, toPlayerDir) > -0.15f;

                    if (openSide && distinctBend && clearSight && naturalAngle)
                    {
                        nextDir = toPlayerDir;
                        targetedPlayer = true;
                    }
                    else if (bounce == WallBounceCount - 1 && openSide && distinctBend)
                    {
                        nextDir = toPlayerDir;
                        targetedPlayer = true;
                    }
                }

                Vector2 rayOrigin = currentWallPos + currentNormal * 6f;
                bool hitNextWall = RaycastSolidSurface(rayOrigin, nextDir, BounceRayMaxLength, out Vector2 nextWallPos, out Vector2 nextWallNormal, out _);

                if (!hitNextWall)
                {
                    float openLength = bounce == WallBounceCount - 1 ? BounceRayMaxLength : 480f;
                    nextWallPos = currentWallPos + nextDir * openLength;
                    float turnSign = bounce % 2 == 0 ? 1f : -1f;
                    nextWallNormal = nextDir.RotatedBy(turnSign * MathHelper.ToRadians(120f));
                }

                Vector2 segSpan = nextWallPos - currentWallPos;
                float segLength = Math.Max(segSpan.Length(), 32f);
                Vector2 exactDir = segSpan.SafeNormalize(nextDir);

                threadAngles[segIndex] = exactDir.ToRotation();
                threadLengths[segIndex] = segLength;

                incomingDir = exactDir;
                currentWallPos = nextWallPos;
                currentNormal = nextWallNormal;
            }

            beamAngle = threadAngles[0];
            beamLength = threadLengths[0];
        }

        private static bool IsSolidTileAt(int tileX, int tileY)
        {
            if (tileX < 5 || tileX >= Main.maxTilesX - 5 || tileY < 5 || tileY >= Main.maxTilesY - 5)
            {
                return true;
            }

            Tile tile = Framing.GetTileSafely(tileX, tileY);
            return tile.HasUnactuatedTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType];
        }

        // Steps along unitDir in 8px increments until hitting a solid tile, binary-refines to 1px, and computes the axis surface normal.
        private static bool RaycastSolidSurface(Vector2 origin, Vector2 unitDir, float maxDist, out Vector2 hitPos, out Vector2 normal, out float hitDist)
        {
            for (float dist = 24f; dist <= maxDist; dist += WallRayStepPixels)
            {
                Vector2 sample = origin + unitDir * dist;
                int tileX = (int)(sample.X / 16f);
                int tileY = (int)(sample.Y / 16f);

                if (!IsSolidTileAt(tileX, tileY))
                {
                    continue;
                }

                float lowDist = Math.Max(0f, dist - WallRayStepPixels);
                float highDist = dist;

                for (int step = 0; step < 3; step++)
                {
                    float midDist = (lowDist + highDist) * 0.5f;
                    Vector2 midPoint = origin + unitDir * midDist;
                    if (IsSolidTileAt((int)(midPoint.X / 16f), (int)(midPoint.Y / 16f)))
                    {
                        highDist = midDist;
                    }
                    else
                    {
                        lowDist = midDist;
                    }
                }

                Vector2 prevPoint = origin + unitDir * lowDist;
                Vector2 solidPoint = origin + unitDir * highDist;
                bool xSolid = IsSolidTileAt((int)(solidPoint.X / 16f), (int)(prevPoint.Y / 16f));
                bool ySolid = IsSolidTileAt((int)(prevPoint.X / 16f), (int)(solidPoint.Y / 16f));

                if (xSolid && !ySolid)
                {
                    normal = new Vector2(unitDir.X > 0f ? -1f : 1f, 0f);
                }
                else if (ySolid && !xSolid)
                {
                    normal = new Vector2(0f, unitDir.Y > 0f ? -1f : 1f);
                }
                else
                {
                    Vector2 cornerNormal = new Vector2(unitDir.X > 0f ? -1f : 1f, unitDir.Y > 0f ? -1f : 1f);
                    normal = cornerNormal.SafeNormalize(-unitDir);
                }

                hitDist = Math.Max(16f, highDist - 2f);
                hitPos = origin + unitDir * hitDist;
                return true;
            }

            hitDist = maxDist;
            hitPos = origin + unitDir * maxDist;
            normal = -unitDir;
            return false;
        }

        // Expands this projectile into 1..6 beam segments (shared by AI dusts, OnKill bursts, Colliding, and PreDraw).
        private int GetThreadSegments(Span<Vector2> starts, Span<float> angles, Span<float> lengths)
        {
            if (Projectile.ai[1] != ModePrismThread || threadSegmentCount < 2)
            {
                starts[0] = Projectile.Center;
                angles[0] = beamAngle;
                lengths[0] = beamLength;
                return 1;
            }

            int count = Math.Min(threadSegmentCount, Math.Min(starts.Length, MaxThreadSegments));
            Vector2 currentStart = Projectile.Center;

            for (int i = 0; i < count; i++)
            {
                starts[i] = currentStart;
                angles[i] = threadAngles[i];
                lengths[i] = threadLengths[i];
                currentStart += threadAngles[i].ToRotationVector2() * threadLengths[i];
            }

            return count;
        }

        private static int FindFirstCrystalAlongRay(Vector2 origin, float angle)
        {
            Vector2 dir = angle.ToRotationVector2();
            int crystalType = ModContent.NPCType<PrimordialCrystal>();
            int bestIndex = -1;
            float bestDist = float.MaxValue;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC candidate = Main.npc[i];
                if (!candidate.active || candidate.type != crystalType)
                {
                    continue;
                }

                Vector2 toCrystal = candidate.Center - origin;
                float along = Vector2.Dot(toCrystal, dir);
                if (along <= 16f || along > DefaultBeamLength)
                {
                    continue;
                }

                float perp = MathF.Abs(toCrystal.X * dir.Y - toCrystal.Y * dir.X);
                if (perp <= 90f && along < bestDist)
                {
                    bestDist = along;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Span<Vector2> segStarts = stackalloc Vector2[MaxThreadSegments];
            Span<float> segAngles = stackalloc float[MaxThreadSegments];
            Span<float> segLengths = stackalloc float[MaxThreadSegments];
            int segCount = GetThreadSegments(segStarts, segAngles, segLengths);
            float hitWidth = Projectile.ai[1] == ModePrismThread ? ThreadHitWidth : BeamHitWidth;

            for (int segIndex = 0; segIndex < segCount; segIndex++)
            {
                Vector2 start = segStarts[segIndex];
                Vector2 end = start + segAngles[segIndex].ToRotationVector2() * segLengths[segIndex];
                float collisionPoint = 0f;

                if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), start, end, hitWidth, ref collisionPoint))
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(ModContent.BuffType<Frostbite>(), 180, false);
            target.AddBuff(BuffID.Chilled, 120, false);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            int age = (int)Projectile.localAI[0];
            int delayTicks = DelayTicks;
            bool isMouthBeam = Projectile.ai[1] == ModeSweep || Projectile.ai[1] == ModeRefractPrimary || Projectile.ai[1] == ModeRequiem;
            bool isThreadBeam = Projectile.ai[1] == ModePrismThread;
            bool inTelegraph = (isMouthBeam || isThreadBeam) && age < delayTicks;

            if (age < delayTicks && !inTelegraph)
            {
                return false;
            }

            beamEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/SeathPrismBeam", AssetRequestMode.ImmediateLoad);
            flowNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_07-512x512", AssetRequestMode.ImmediateLoad);

            float opacity;
            float widthScale;
            Vector3 midColor;
            Vector3 coreColor;
            Vector3 prismTintA;
            Vector3 prismTintB;

            if (inTelegraph && isThreadBeam)
            {
                // 45-tick subdued crystalline telegraph across all wall-bouncing thread segments so the player reads the exact bounce path.
                float telegraphFadeIn = MathHelper.Clamp((age + 1) / 8f, 0f, 1f);
                opacity = ThreadTelegraphOpacity * telegraphFadeIn;
                widthScale = ThreadTelegraphWidthScale;
                midColor = new Color(138, 166, 192).ToVector3();
                coreColor = new Color(218, 232, 244).ToVector3();
                prismTintA = new Color(168, 148, 186).ToVector3();
                prismTintB = new Color(136, 178, 186).ToVector3();
            }
            else if (inTelegraph)
            {
                // 30-tick subdued grayscale telegraph out of Seath's mouth at 10% opacity (0.7x width, 8t fade-in).
                float telegraphFadeIn = MathHelper.Clamp((age + 1) / 8f, 0f, 1f);
                opacity = BeamTelegraphOpacity * telegraphFadeIn;
                widthScale = BeamTelegraphWidthScale;
                midColor = new Color(145, 152, 162).ToVector3();
                coreColor = new Color(212, 218, 224).ToVector3();
                prismTintA = new Color(158, 150, 168).ToVector3();
                prismTintB = new Color(142, 160, 164).ToVector3();
            }
            else
            {
                float fadeIn = MathHelper.Clamp((age - delayTicks + 1) / 6f, 0f, 1f);
                float fadeOut = MathHelper.Clamp(Projectile.timeLeft / (float)FadeOutTicks, 0f, 1f);
                opacity = 0.96f * Math.Min(fadeIn, fadeOut);
                widthScale = MathHelper.Lerp(0.35f, 1f, Math.Min(fadeIn, fadeOut));
                midColor = new Color(86, 188, 245).ToVector3();
                coreColor = new Color(242, 252, 255).ToVector3();
                prismTintA = new Color(196, 118, 248).ToVector3();
                prismTintB = new Color(88, 245, 224).ToVector3();
            }

            float baseQuadHeight = isThreadBeam ? ThreadQuadHeight : BeamQuadHeight;
            Span<Vector2> segStarts = stackalloc Vector2[MaxThreadSegments];
            Span<float> segAngles = stackalloc float[MaxThreadSegments];
            Span<float> segLengths = stackalloc float[MaxThreadSegments];
            int segCount = GetThreadSegments(segStarts, segAngles, segLengths);

            Texture2D primaryTex = flowNoise.Value;
            Vector2 origin = new Vector2(0f, primaryTex.Height * 0.5f);

            Effect effect = beamEffect.Value;
            effect.CurrentTechnique = effect.Techniques["SeathPrismBeam"];
            GraphicsDevice device = Main.instance.GraphicsDevice;
            Texture oldTexture = device.Textures[1];
            SamplerState oldSampler = device.SamplerStates[1];

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.AlphaBlend,
                SamplerState.LinearWrap,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            try
            {
                device.Textures[1] = detailNoise.Value;
                device.SamplerStates[1] = SamplerState.LinearWrap;

                effect.Parameters["MidColor"].SetValue(midColor);
                effect.Parameters["CoreColor"].SetValue(coreColor);
                effect.Parameters["PrismTintA"].SetValue(prismTintA);
                effect.Parameters["PrismTintB"].SetValue(prismTintB);
                effect.Parameters["Opacity"].SetValue(opacity);

                for (int segIndex = 0; segIndex < segCount; segIndex++)
                {
                    Vector2 drawSize = new Vector2(segLengths[segIndex], baseQuadHeight * widthScale);
                    Vector2 blocks = drawSize * 0.5f;

                    effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly + Projectile.identity * 0.23f + segIndex * 0.41f);
                    effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
                    effect.CurrentTechnique.Passes[0].Apply();

                    Main.EntitySpriteDraw(
                        primaryTex,
                        segStarts[segIndex] - Main.screenPosition,
                        null,
                        Color.White,
                        segAngles[segIndex],
                        origin,
                        drawSize / primaryTex.Size(),
                        SpriteEffects.None,
                        0f);
                }
            }
            finally
            {
                device.Textures[1] = oldTexture;
                device.SamplerStates[1] = oldSampler;
                Main.spriteBatch.End();
                Main.spriteBatch.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    Main.DefaultSamplerState,
                    DepthStencilState.None,
                    Main.Rasterizer,
                    null,
                    Main.GameViewMatrix.TransformationMatrix);
            }

            return false;
        }
    }
}
