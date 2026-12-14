using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Attraidies
{
    public class ShadowDragonHead : ModNPC, IStaggerable, IWormStaggerHead
    {
        //private bool initiate;

        internal const int SegmentCount = 25;

        // Keep the plated sections 38 pixels apart. AIWorm adds this to their 32-pixel hitbox width.
        internal const float BodySpacingExtra = 6f;

        public int TimerHeal;

        public float TimerAnim;

        // Set on each machine once the death burst has played, so the other segments' own deaths don't repeat it.
        internal bool DeathBurstPlayed;

        public override void SetStaticDefaults()
        {
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
        }
        public override void SetDefaults()
        {
            NPC.width = 42;
            NPC.height = 42;
            NPC.aiStyle = 6;
            ExpertDamage.Contact(NPC, ContactExpertDamage);
            WormStaggerCrash.Configure(NPC); // head owns the bar, body hits feed it at half; the crash ends itself
            NPC.defense = 20;
            NPC.boss = true;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.lifeMax = 126000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath1;
            NPC.knockBackResist = 0f;
            NPC.value = 10000;
            despawnHandler = new NPCDespawnHandler(DustID.PurpleCrystalShard);

            DrawOffsetY = 45;

            bodyTypes = new int[] {
            ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(),
            ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonLegs>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(),
            ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonLegs>(), ModContent.NPCType<ShadowDragonBody>(),
            ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonLegs>(),
            ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody>(),
            ModContent.NPCType<ShadowDragonLegs>(), ModContent.NPCType<ShadowDragonBody>(), ModContent.NPCType<ShadowDragonBody2>(), ModContent.NPCType<ShadowDragonBody3>()
            };
        }
        public static int[] bodyTypes;

        // Real Expert damage per hit, before defense.
        const int ContactExpertDamage = 260;

        WormStaggerCrash crash;
        // Lazily per instance: ModNPCs are MemberwiseCloned, so an initializer would share one crash across every copy.
        WormStaggerCrash IWormStaggerHead.Crash => crash ??= new WormStaggerCrash(DustID.PurpleCrystalShard);

        public void OnStagger(NPC npc)
        {
            NPC.netUpdate = true;
        }

        // Staggered: it drops out of the sky, crashes and lies limp with the body draped behind it (WormStaggerSegments).
        public override bool PreAI() => ((IWormStaggerHead)this).Crash.PreAI(NPC);
        NPCDespawnHandler despawnHandler;


        public override void AI()
        {
            despawnHandler.TargetAndDespawn(NPC.whoAmI);
            tsorcRevampGlobalNPC.AIWorm(NPC, ModContent.NPCType<ShadowDragonHead>(), bodyTypes, ModContent.NPCType<ShadowDragonTail>(), SegmentCount, 0f, 16f, 0.33f, true, false, true, false, false);

            if (Main.rand.NextBool(3))
            {
                int dust = Dust.NewDust(new Vector2(NPC.position.X, NPC.position.Y), NPC.width, NPC.height, 62, 0.8f, 0f, 100, Color.White, 2f);
                Main.dust[dust].noGravity = true;
            }
        }


        public override bool CheckActive()
        {
            return false;
        }
    }

    /// <summary>
    /// The dragon's death burst, once per dragon over its whole body. Played by the killing hit on any segment, and by
    /// DarkDragonMask, which covers the deaths no segment sees: the rider dying first, or a client missing the last hit.
    /// </summary>
    internal sealed class ShadowDragonDeathBurst : GlobalNPC
    {
        private static readonly Color BodyColor = new Color(170, 70, 255);
        private static readonly Color SparkColor = new Color(228, 196, 255);
        private static readonly Color SmokeColor = new Color(60, 30, 85);

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return lateInstantiation
                && (entity.ModNPC is ShadowDragonHead
                || entity.ModNPC is ShadowDragonBody
                || entity.ModNPC is ShadowDragonBody2
                || entity.ModNPC is ShadowDragonBody3
                || entity.ModNPC is ShadowDragonLegs
                || entity.ModNPC is ShadowDragonTail);
        }

        public override void HitEffect(NPC npc, NPC.HitInfo hit)
        {
            if (npc.life > 0)
            {
                return;
            }

            // ai[3] is the synced head index on every segment, the head included.
            Play((int)npc.ai[3]);
        }

        /// <summary>
        /// Bursts the whole dragon on this machine. Follows the ai[0] links from the head rather than testing active, because
        /// the pieces may already be gone; their slots keep their last position until something new spawns there.
        /// </summary>
        internal static void Play(int headIndex)
        {
            if (Main.dedServ || headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                return;
            }

            if (Main.npc[headIndex].ModNPC is not ShadowDragonHead head || head.DeathBurstPlayed)
            {
                return;
            }

            head.DeathBurstPlayed = true;
            NPC segment = head.NPC;

            for (int segmentIndex = 0; segmentIndex < ShadowDragonHead.SegmentCount; segmentIndex++)
            {
                BurstSegment(segment);

                int nextIndex = (int)segment.ai[0];
                if (nextIndex <= 0 || nextIndex >= Main.maxNPCs)
                {
                    break;
                }

                NPC nextSegment = Main.npc[nextIndex];
                if (nextSegment.aiStyle != segment.aiStyle || (int)nextSegment.ai[3] != headIndex)
                {
                    break;
                }

                segment = nextSegment;
            }
        }

        // 60 motes per segment, 1500 for the body. Motes this large are deliberate: the living dragon already trails
        // scale 2 purple dust, so a burst at normal sizes can't be told apart from it.
        private static void BurstSegment(NPC segment)
        {
            // Flame thrown outward. It loses about 0.05 scale a tick, so it burns for roughly a second.
            for (int i = 0; i < 24; i++)
            {
                int dustType = DustID.PurpleTorch;
                if (i % 3 == 0)
                {
                    dustType = DustID.ShadowbeamStaff;
                }

                Vector2 spawnPoint = segment.Center + Main.rand.NextVector2Circular(22f, 22f);
                Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(3f, 13f);
                Dust flame = Dust.NewDustPerfect(spawnPoint, dustType, velocity, 30, default, Main.rand.NextFloat(2.6f, 4.2f)); // dust-lint: ok
                flame.noGravity = true;
            }

            // Flame that stays put, so the dragon's outline hangs in the air after the sprite is gone.
            for (int i = 0; i < 10; i++)
            {
                Vector2 spawnPoint = segment.Center + Main.rand.NextVector2Circular(20f, 20f);
                Vector2 velocity = Main.rand.NextVector2Circular(1.2f, 1.2f);
                Dust outline = Dust.NewDustPerfect(spawnPoint, DustID.PurpleTorch, velocity, 40, default, Main.rand.NextFloat(3.6f, 5f)); // dust-lint: ok
                outline.noGravity = true;
            }

            // Embers kicked upward that then rain down.
            for (int i = 0; i < 12; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-7f, 7f), Main.rand.NextFloat(-10f, 1f));
                Dust.NewDustPerfect(segment.Center, DustID.PurpleTorch, velocity, 40, default, Main.rand.NextFloat(2f, 3.2f)); // dust-lint: ok
            }

            for (int i = 0; i < 9; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(9f, 17f);
                Dust spark = Dust.NewDustPerfect(segment.Center, DustID.TintableDustLighted, velocity, 0, SparkColor, Main.rand.NextFloat(1f, 1.5f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 5; i++)
            {
                Vector2 spawnPoint = segment.Center + Main.rand.NextVector2Circular(20f, 20f);
                Vector2 velocity = Main.rand.NextVector2Circular(2.4f, 2.4f);
                Dust smoke = Dust.NewDustPerfect(spawnPoint, DustID.Smoke, velocity, 110, SmokeColor, Main.rand.NextFloat(1f, 1.4f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(2.2f, 2.8f);
            }

            Lighting.AddLight(segment.Center, BodyColor.ToVector3() * 1.5f);
        }
    }
}
