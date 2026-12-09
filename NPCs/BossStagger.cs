using Microsoft.Xna.Framework;
using System;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.NPCs
{
    /// <summary>
    /// Shared pieces for bosses that react to a poise stagger in their own AI (see <see cref="IStaggerable"/>).
    /// A boss calls <see cref="IsStaggered"/> at the top of PreAI and returns false while it holds, which freezes
    /// its attack timers for the stun. Ground bosses leave the body to the generic stagger root; flyers set
    /// StaggerOwnsMovement and call <see cref="FlyerReel"/> so they sag instead of hanging frozen in the air.
    /// </summary>
    internal static class BossStagger
    {
        public static bool IsStaggered(NPC npc) => npc.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0;

        /// <summary>Flying stagger: momentum bleeds off and the boss sags into a slow, wobbling fall. Driven off the
        /// stagger timer rather than a frame clock, so server and clients trace the same path.</summary>
        public static void FlyerReel(NPC npc, int dazeDust, float maxFall = 3.5f, float headOffset = -1f)
        {
            int timer = npc.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer;
            npc.velocity *= 0.95f;
            npc.velocity.Y = Math.Min(npc.velocity.Y + 0.12f, maxFall);
            npc.velocity.X += MathF.Sin(timer * 0.18f) * 0.12f;
            DazeDust(npc, dazeDust, headOffset);
        }

        /// <summary>World Y of the first floor (solid or platform top) below a point, scanning up to maxTiles down.</summary>
        public static float FindFloorY(Vector2 from, int maxTiles)
        {
            int x = (int)(from.X / 16f);
            int startY = (int)(from.Y / 16f);
            if (x < 0 || x >= Main.maxTilesX)
            {
                return from.Y + maxTiles * 16f;
            }
            for (int y = Math.Max(0, startY); y < Math.Min(Main.maxTilesY, startY + maxTiles); y++)
            {
                Tile tile = Main.tile[x, y];
                if (tile.HasTile && !tile.IsActuated && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                {
                    return y * 16f;
                }
            }
            return from.Y + maxTiles * 16f;
        }

        /// <summary>Worm crash: call from a follower segment's PostAI (after the worm AI re-linked it) while its head is
        /// down. The segment sags under gravity onto the floor below it, so the chain drapes behind the head.</summary>
        public static void SlumpSegment(NPC segment, int downTicks)
        {
            int leaderIndex = (int)segment.ai[1];
            NPC leader = leaderIndex >= 0 && leaderIndex < Main.maxNPCs && Main.npc[leaderIndex].active ? Main.npc[leaderIndex] : null;

            // The link length is captured on the first slumped tick (the chain's spacing as the worm AI left it) and held
            // for the whole crash, so sagging can never pull a segment away from the one ahead of it.
            WormSlumpLink link = segment.GetGlobalNPC<WormSlumpLink>();
            if (link.LastTick != Main.GameUpdateCount - 1 || link.RestLength <= 0f)
            {
                link.RestLength = leader != null ? Math.Max(8f, segment.Distance(leader.Center)) : 0f;
            }
            link.LastTick = Main.GameUpdateCount;

            float sag = MathHelper.Clamp(2f + downTicks * 0.3f, 2f, 12f);
            float restY = FindFloorY(segment.Center, 50) - segment.height * 0.45f;
            if (segment.Center.Y < restY)
            {
                segment.Center = new Vector2(segment.Center.X, Math.Min(segment.Center.Y + sag, restY));
            }
            segment.velocity = Vector2.Zero;

            if (leader == null)
            {
                return;
            }
            Vector2 toLeader = leader.Center - segment.Center;
            float length = toLeader.Length();
            if (link.RestLength > 0f && length > link.RestLength)
            {
                // Rope: a chain hanging off a wall or ledge stays linked instead of stretching into gaps.
                segment.Center = leader.Center - toLeader / length * link.RestLength;
                toLeader = leader.Center - segment.Center;
            }
            if (toLeader.LengthSquared() > 1f)
            {
                segment.rotation = toLeader.ToRotation() + MathHelper.PiOver2;
            }
        }

        /// <summary>Generic crash landing: a thud, a screen shake and debris of the boss's own dust thrown out along the floor.</summary>
        public static void CrashImpact(NPC npc, int debrisDust, float shake = 8f)
        {
            if (Main.dedServ)
            {
                return;
            }
            Terraria.Audio.SoundEngine.PlaySound(SoundID.DD2_OgreGroundPound with { Volume = 1f, Pitch = -0.1f }, npc.Center);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit7 with { Volume = 0.8f, Pitch = -0.5f }, npc.Center);
            UsefulFunctions.ScreenShake(npc.Center, shake, 18, 900f);

            Vector2 ground = npc.Bottom;
            for (int i = 0; i < 40; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Vector2 velocity = new Vector2(side * Main.rand.NextFloat(2.5f, 9f), -Main.rand.NextFloat(0.5f, 3.5f));
                int dustType = i % 3 == 0 ? DustID.Dirt : debrisDust;
                Dust debris = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-20f, 20f), -4f), dustType, velocity, 0, default, Main.rand.NextFloat(1.1f, 1.6f));
                debris.noGravity = dustType == debrisDust;
            }
            for (int i = 0; i < 16; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), -Main.rand.NextFloat(0.3f, 1.6f));
                Dust haze = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-30f, 30f), -10f), DustID.Smoke, velocity, 150, default, Main.rand.NextFloat(1f, 1.4f));
                haze.noGravity = true;
            }
        }

        /// <summary>Daze sparks circling above the head plus a few wisps of the boss's own colour.
        /// headOffset &lt; 0 uses the top of the hitbox.</summary>
        public static void DazeDust(NPC npc, int dazeDust, float headOffset = -1f)
        {
            if (Main.dedServ)
            {
                return;
            }
            float above = headOffset >= 0f ? headOffset : npc.height * 0.5f + 6f;
            Vector2 crown = npc.Center - new Vector2(0f, above);
            float spin = (float)Main.timeForVisualEffects * 0.12f;
            for (int i = 0; i < 2; i++)
            {
                if (!Main.rand.NextBool(3))
                {
                    continue;
                }
                float angle = spin + i * MathHelper.Pi;
                Vector2 orbit = new Vector2(MathF.Cos(angle) * Math.Max(14f, npc.width * 0.4f), MathF.Sin(angle) * 5f);
                Dust star = Dust.NewDustPerfect(crown + orbit, DustID.YellowStarDust, Vector2.Zero, 0, default, 0.9f);
                star.noGravity = true;
            }
            if (Main.rand.NextBool(3))
            {
                Dust wisp = Dust.NewDustPerfect(npc.Center + Main.rand.NextVector2Circular(npc.width * 0.5f, npc.height * 0.5f), dazeDust,
                    new Vector2(Main.rand.NextFloat(-1f, 1f), Main.rand.NextFloat(-1.8f, -0.4f)), 100, default, Main.rand.NextFloat(1f, 1.4f));
                wisp.noGravity = true;
            }
        }

        /// <summary>Machine stagger, per tick: steam hissing out of the seams, drifting up, with the odd electric spark.</summary>
        public static void SteamVent(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }
            Vector2 half = new Vector2(npc.width, npc.height) * 0.45f;
            if (Main.rand.NextBool(2))
            {
                Vector2 seam = npc.Center + Main.rand.NextVector2Circular(half.X, half.Y);
                Vector2 jet = (seam - npc.Center).SafeNormalize(-Vector2.UnitY) * Main.rand.NextFloat(0.8f, 2.2f) + new Vector2(0f, -1.2f);
                Dust steam = Dust.NewDustPerfect(seam, DustID.Smoke, jet, 90, new Color(225, 225, 230), Main.rand.NextFloat(1.4f, 2.2f));
                steam.noGravity = true;
                steam.fadeIn = 1.2f;
            }
            if (Main.rand.NextBool(18))
            {
                Gore puff = Gore.NewGoreDirect(npc.GetSource_FromAI(), npc.Center + Main.rand.NextVector2Circular(half.X, half.Y) - new Vector2(16f),
                    new Vector2(Main.rand.NextFloat(-0.6f, 0.6f), Main.rand.NextFloat(-1.6f, -0.6f)), GoreID.Smoke1 + Main.rand.Next(3), Main.rand.NextFloat(0.7f, 1f));
                puff.alpha = 120;
            }
            if (Main.rand.NextBool(14))
            {
                Dust spark = Dust.NewDustPerfect(npc.Center + Main.rand.NextVector2Circular(half.X, half.Y), DustID.Electric,
                    Main.rand.NextVector2Circular(2.5f, 2.5f), 0, default, 0.7f);
                spark.noGravity = true;
            }
        }

        /// <summary>Machine stagger, on the break: one heavy burst of steam out of every seam.</summary>
        public static void SteamBurst(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }
            Vector2 half = new Vector2(npc.width, npc.height) * 0.45f;
            for (int i = 0; i < 24; i++)
            {
                Vector2 seam = npc.Center + Main.rand.NextVector2Circular(half.X, half.Y);
                Vector2 jet = (seam - npc.Center).SafeNormalize(Main.rand.NextVector2Unit()) * Main.rand.NextFloat(2f, 5f);
                Dust steam = Dust.NewDustPerfect(seam, DustID.Smoke, jet, 70, new Color(235, 235, 240), Main.rand.NextFloat(1.8f, 2.8f));
                steam.noGravity = true;
            }
            for (int i = 0; i < 3; i++)
            {
                Gore.NewGoreDirect(npc.GetSource_FromAI(), npc.Center - new Vector2(16f), Main.rand.NextVector2Circular(1.5f, 1.5f), GoreID.Smoke1 + Main.rand.Next(3));
            }
        }
    }

    /// <summary>Per-segment link length held while a worm lies slumped (see <see cref="BossStagger.SlumpSegment"/>).</summary>
    internal sealed class WormSlumpLink : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        internal float RestLength;
        internal uint LastTick;
    }

    /// <summary>
    /// The Machine's arms freeze with their core: while the core is staggered each arm skips its AI, holds where it is
    /// (no homing back to its anchor) and vents steam. Their hits feed the core's meter (GlobalNPC.SubmitHitReport).
    /// </summary>
    internal sealed class MachineArmStagger : GlobalNPC
    {
        public override bool AppliesToEntity(NPC entity, bool lateInstantiation) =>
            lateInstantiation && Bosses.PrimeV2.TheMachine.IsArm(entity.type);

        public override bool PreAI(NPC npc)
        {
            NPC core = Bosses.PrimeV2.TheMachine.ArmHost(npc);
            if (core == null || !BossStagger.IsStaggered(core))
            {
                return true;
            }
            npc.velocity = Vector2.Zero;
            BossStagger.SteamVent(npc);
            return false;
        }
    }

    /// <summary>A worm/dragon head whose stagger is a <see cref="WormStaggerCrash"/>. Its linked segments (realLife = head)
    /// are handled by <see cref="WormStaggerSegments"/>: they hold their AI, drape onto the floor and deal no contact.</summary>
    internal interface IWormStaggerHead
    {
        WormStaggerCrash Crash { get; }
    }

    /// <summary>
    /// Seath / Jungle Wyvern style worm stagger: the head drops out of the sky, crashes, lies limp with the body draped
    /// behind it, then lifts off. Runs on every machine from the head's PreAI while StaggerTimer &gt; 0.
    /// </summary>
    internal sealed class WormStaggerCrash
    {
        public const int MaxFallTicks = 120;      // give up falling after 2s (no floor below) and go limp in place
        public const int LimpTicks = 180;         // 3s down
        public const int RiseImmunityTicks = 240; // no re-stagger for 4s after it gets back up
        public const int DurationUpperBound = MaxFallTicks + LimpTicks + 30;

        readonly int dazeDust;
        bool active;
        bool landed;
        int fallTicks;
        int limpTicks;
        int facing = 1;           // latched when the crash starts so the head never flips as its skid stops

        public WormStaggerCrash(int dazeDust)
        {
            this.dazeDust = dazeDust;
        }

        public int DownTicks => fallTicks + limpTicks;
        public bool IsSlumping(NPC head) => active && BossStagger.IsStaggered(head);

        /// <summary>Call from the head's SetDefaults: the head owns the bar, body hits feed it, and the crash sets its own length.</summary>
        public static void Configure(NPC head, float segmentPoiseShare = 0.5f)
        {
            tsorcRevampGlobalNPC poise = head.GetGlobalNPC<tsorcRevampGlobalNPC>();
            poise.SegmentPoiseShare = segmentPoiseShare;
            poise.StaggerOwnsMovement = true;
            poise.StaggerDurationTicks = DurationUpperBound;
            poise.PoiseBreakCooldownTicks = Math.Max(poise.PoiseBreakCooldownTicks, DurationUpperBound + 240);
        }

        /// <summary>The head's PreAI: returns true when its AI should run, false while it is down.
        /// onImpact (optional) replaces the generic crash effects; whileDown gets the ticks spent lying limp.</summary>
        public bool PreAI(NPC head, Action<NPC> onImpact = null, Action<NPC, int> whileDown = null)
        {
            tsorcRevampGlobalNPC poise = head.GetGlobalNPC<tsorcRevampGlobalNPC>();
            if (poise.StaggerTimer <= 0)
            {
                active = false;
                return true;
            }
            Tick(head, poise, onImpact, whileDown);
            active = true;
            return false;
        }

        void Tick(NPC head, tsorcRevampGlobalNPC poise, Action<NPC> onImpact, Action<NPC, int> whileDown)
        {
            if (!active)
            {
                fallTicks = 0;
                limpTicks = 0;
                facing = head.velocity.X != 0f ? Math.Sign(head.velocity.X) : (head.rotation.ToRotationVector2().Y >= 0f ? 1 : -1);
                // Staggered while buried in terrain: collapse right where it is.
                landed = Collision.SolidCollision(head.position, head.width, head.height, true);
            }

            if (!landed)
            {
                // Falling: gravity takes it, keeping a little forward drift so the body drapes rather than stacks.
                fallTicks++;
                head.velocity.X = MathHelper.Lerp(head.velocity.X, facing * 2.4f, 0.06f);
                head.velocity.Y = Math.Min(head.velocity.Y + 0.55f, 15f);
                head.rotation = (float)Math.Atan2(head.velocity.Y, head.velocity.X) + MathHelper.PiOver2;

                float probeDepth = Math.Max(6f, head.velocity.Y + 2f);
                bool hitFloor = head.velocity.Y > 0f
                    && Collision.SolidCollision(new Vector2(head.position.X, head.Bottom.Y), head.width, (int)probeDepth, true);
                if (!Main.dedServ && Main.rand.NextBool(2))
                {
                    Dust trail = Dust.NewDustPerfect(head.Center + Main.rand.NextVector2Circular(head.width * 0.5f, head.height * 0.4f), dazeDust,
                        -head.velocity * 0.15f, 100, default, Main.rand.NextFloat(1f, 1.4f));
                    trail.noGravity = true;
                }
                if (hitFloor || fallTicks >= MaxFallTicks)
                {
                    landed = true;
                    if (hitFloor)
                    {
                        if (onImpact != null)
                        {
                            onImpact(head);
                        }
                        else
                        {
                            BossStagger.CrashImpact(head, dazeDust);
                        }
                    }
                    if (Main.netMode == NetmodeID.Server)
                    {
                        head.netUpdate = true;
                    }
                }
                return;
            }

            // Down: a short skid along the floor, then still, the head rolled onto its side.
            limpTicks++;
            head.velocity.X *= 0.86f;
            head.velocity.Y = 0f;
            if (Math.Abs(head.velocity.X) < 0.05f)
            {
                head.velocity.X = 0f;
            }
            head.rotation = head.rotation.AngleLerp(facing * MathHelper.PiOver2 + facing * 0.18f, 0.12f);
            BossStagger.DazeDust(head, dazeDust);
            whileDown?.Invoke(head, limpTicks);

            if (limpTicks >= LimpTicks)
            {
                // Back up: end the stagger now and grant a window before it can be broken again.
                poise.StaggerTimer = 0;
                poise.PoiseBreakCooldown = Math.Max(poise.PoiseBreakCooldown, RiseImmunityTicks);
                head.velocity = new Vector2(facing * 2f, -6f);
                if (Main.netMode == NetmodeID.Server)
                {
                    head.netUpdate = true;
                }
            }
        }
    }

    /// <summary>Drives the body of any <see cref="IWormStaggerHead"/> while the head is down, so the segment classes
    /// need no stagger code: they skip their AI (no fire, no re-linking), sag onto the floor and deal no contact.</summary>
    internal sealed class WormStaggerSegments : GlobalNPC
    {
        static WormStaggerCrash SlumpingCrashOf(NPC npc)
        {
            if (npc.ModNPC is IWormStaggerHead self)
            {
                return self.Crash.IsSlumping(npc) ? self.Crash : null;
            }
            int headIndex = npc.realLife;
            if (headIndex < 0 || headIndex >= Main.maxNPCs || headIndex == npc.whoAmI)
            {
                return null;
            }
            NPC head = Main.npc[headIndex];
            if (head.active && head.ModNPC is IWormStaggerHead wormHead && wormHead.Crash.IsSlumping(head))
            {
                return wormHead.Crash;
            }
            return null;
        }

        static bool IsSegment(NPC npc) => npc.ModNPC is not IWormStaggerHead;

        public override bool PreAI(NPC npc)
        {
            return !(IsSegment(npc) && SlumpingCrashOf(npc) != null);
        }

        public override void PostAI(NPC npc)
        {
            if (IsSegment(npc) && SlumpingCrashOf(npc) is WormStaggerCrash crash)
            {
                BossStagger.SlumpSegment(npc, crash.DownTicks);
            }
        }

        public override bool CanHitPlayer(NPC npc, Player target, ref int cooldownSlot)
        {
            return SlumpingCrashOf(npc) == null;
        }
    }
}
