using Terraria.Audio;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.Content.Projectiles.Enemy.Gigas;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.VFX;
using tsorcRevamp.Utilities;
using tsorcRevamp.Systems;

namespace tsorcRevamp.NPCs.Bosses.Gigas{
	// Original design by Omnir, from Omnir's Nostalgia Pack: https://forums.terraria.org/index.php?threads/omnirs-nostalgia-pack.11875/
	//
    // The lance and its collision line share the rotating arm's grip in both directions.
	// Poise contract (per design): HIGH poise (boss-tier in PoiseProfiles). Most telegraphs are fully
	// hyper-armored (AttackCommitted from the first windup frame). The one LONG telegraph — Wrath of Gold —
	// is staggerable (AttackTelegraphing) for its first two thirds, then commits; a normal poise break in
	// that window cancels the cast (IStaggerable.OnStagger) and scatters any orbiting halo suns.
	public class Gigas : ModNPC, IStaggerable, IDebugAttackLabel
	{
        internal enum AttackState : byte
        {
            None = 0,
            SunlightSlam,   // high jump → apex hang → trailing dive → ground slam + shockwaves
            WrathApproach,  // committed leap into threat range before Wrath of Gold can telegraph
            WrathOfGold,    // long standing channel → expanding nova ring (the staggerable cast)
            HeavenlySpears, // walking cast: spears materialize around the player and lance in
            SunPillars,     // detached 2/4/6/8-pillar judgment sequence, layered over the next move
            HaloVolley,     // summons the orbiting sun halo, which detaches sun by sun
            LightningSweep, // low horizontal blade of golden lightning — jump or roll through
            SolarBoulder,   // huge lobbed sun → bouncing embers + consecrated ground
            SolarSlabs,     // two solar monoliths hold wide, then converge in a nova clap
            LedgeLeap,      // anti-camping: telegraphed super-jump to a perch, lands as a slam
            LanceThrust,
            LanceLunge,
            LanceSweep,
            LeapingStab,
            SpearSlam,
            Retreat,
        }

        enum HeavenlySpearsPattern : byte
        {
            ArchCanopy = 0,     // escalating 3/5/7/9 canopy above the player
            FlankBurst = 1,     // 3 spears on the left + 3 on the right pincer burst
            StraightCurtain = 2 // 10 straight-down spears spaced 3 tiles apart, 3 waves 90t apart
        }

        //Attack timings (ticks)
        const int SlamWindupTicks = 36;
        const int SlamApexTicks = 11;
        const int SlamRecoveryTicks = 35;
        const int WrathTelegraphTicks = 100;
        const int WrathApproachWindupTicks = 24;
        const int WrathStaggerableTicks = 66;  //first two thirds: hyper-armor OFF, a poise break cancels the cast
        const int WrathRecoveryTicks = 30;
        const int SpearsCastTicks = 132;
        const int SpearsFlankCastTicks = 56;
        const int SpearsCurtainWaveInterval = 90;
        const int SpearsCurtainCastTicks = 210;
        const int PillarsCastTicks = 12;
        const int HaloCastTicks = 30;
        const int SweepTelegraphTicks = 70;
        const int SweepActiveTicks = 120;
        const int SweepCastTicks = SweepTelegraphTicks + SweepActiveTicks;
        const int BoulderRelease = 50;
        const int BoulderInterval = 90;
        const int BoulderCastTicks = BoulderRelease + 2 * BoulderInterval + 15;
        const float WalkSpeed = 1.6f;
        const int RetreatWalkTicks = 180;
        const int RetreatFadeTicks = 60;
        const int RetreatEnd = RetreatWalkTicks + RetreatFadeTicks;
        NPCDespawnHandler despawnHandler;
        int retreatDirection;
        const int SolarSlabsCastTicks = 30;
        const int LeapWindupTicks = 45;
        const float MaxCatchupLeapRange = 200f * 16f;   // 200 tiles: long-range ballistic catch-up leap cap
        const float DespawnKeepAliveRange = 240f * 16f; // 240 tiles: prevents vanilla despawn while chasing at long range

        // Expert hits before defense. Preserve SHM's original rounding to whole projectile units.
        int ShockwaveDamage => ScaleDamage(240);
        int NovaDamage => ScaleDamage(280);
        int SpearDamage => ScaleDamage(180);
        int PillarDamage => ScaleDamage(220);
        int HaloSunDamage => ScaleDamage(152);
        int SweepDamage => ScaleDamage(280);
        int BoulderDamage => ScaleDamage(240);
        int SolarSlabsDamage => ScaleDamage(280);
        int CometDamage => ScaleDamage(160);
        int ConsecratedDamage => ScaleDamage(100);

        int ScaleDamage(int expertHit)
        {
            if (SHM)
            {
                int scaledHit = (int)(expertHit * 1.3f);
                expertHit = scaledHit - scaledHit % 4;
            }

            return EnemyDamage.Projectile(expertHit);
        }

        int lanceFacing = 1;
        bool secondThrust;
        float lanceAim = 10f;
        float lanceTravel;
        float sweepPitch;
        internal bool LanceOut => State is AttackState.LanceThrust or AttackState.LanceLunge or AttackState.LanceSweep
            or AttackState.LeapingStab or AttackState.SpearSlam;
        internal bool Sweeping => State == AttackState.LightningSweep;
        internal int SweepAge => AttackTimer;
        bool LanceInUse => LanceOut || Sweeping;
        internal float WrathCharge => State == AttackState.WrathOfGold ? AttackTimer / (float)WrathTelegraphTicks : 0f;

        AttackState State = AttackState.None;
        AttackState LastAttack = AttackState.None;
        HeavenlySpearsPattern SpearsPattern = HeavenlySpearsPattern.ArchCanopy;
        HeavenlySpearsPattern LastSpearsPattern = HeavenlySpearsPattern.StraightCurtain;

        /// <summary>DebugMode above-head readout (see IDebugAttackLabel).</summary>
        public string DebugAttackLabel
        {
            get
            {
                if (State == AttackState.Retreat)
                {
                    return AttackTimer <= RetreatWalkTicks ? "Walking Away" : "Fading Away";
                }

                if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
                {
                    return "Staggered";
                }

                if (State == AttackState.None)
                {
                    return "Idle";
                }

                if (State == AttackState.HeavenlySpears)
                {
                    if (SpearsPattern == HeavenlySpearsPattern.FlankBurst)
                    {
                        return "Heavenly Spears (Flanks)";
                    }

                    if (SpearsPattern == HeavenlySpearsPattern.StraightCurtain)
                    {
                        return "Heavenly Spears (Curtain)";
                    }

                    return "Heavenly Spears (Storm)";
                }

                if (State == AttackState.LanceThrust && secondThrust)
                {
                    return "Lance Thrust (Follow-up)";
                }

                return DebugLabels.Humanize(State.ToString());
            }
        }

        int AttackTimer;
        int AttackCooldown = 150;
        int SlamPhase;          //sub-phase for SunlightSlam / LedgeLeap: 0 windup, 1 rising/ballistic flight, 2 apex, 3 dive, 4 recovery
        float DiveDriftX;       //horizontal drift locked at the start of the dive
        float SlamLaunchVelX;   //locked horizontal velocity across the slam jump / ballistic catch-up arc
        bool SlamBallisticCatchup; //true when SunlightSlam is flying a long-range 35-200 tile parabola
        int lockedSweepDir = 1; //facing locked when the lightning sweep telegraph starts
        int flightTicks;
        int ascentTicks;
        int jumpRow = -1;
        bool TeleportUsed;      //the once-per-fight surprise blink (below 50% health, opening Wrath of Gold)
        bool SunfallActive;     //enrage below 20%: comets rain continuously
        int SunfallTimer;
        int LedgeCampTimer;     //counts up while the player perches out of reach above
        float walkDistance;
        bool SHM;               //SuperHardMode encounter: escalated stats + projectile damage
        bool statsInitialized;  //one-shot world-state stat application on the first AI tick
        bool HolyShieldActive;  //independent distance ability, never an attack state
        float HolyShieldVisualProgress;
        readonly GigasTerrainNavigation TerrainNavigation = new GigasTerrainNavigation();
        bool WrathApproachLaunched;
        float WrathApproachVelocityX;
        //Navigation-only long leap. SmartFighter4 handles normal routes and local jumps; this is the
        //giant's deliberate answer to a whole house / wall separating it from a valid landing near the player.
        int TerrainLeapTicks;
        int TerrainLeapCooldown;
        float TerrainLeapVelocityX;
        float TerrainLeapLandingX;

        public override void SetStaticDefaults()
        {
            NPCID.Sets.TrailCacheLength[NPC.type] = 8; //afterimages for the slam dive (Leonhard-style trail)
            NPCID.Sets.TrailingMode[NPC.type] = 0;
        }

        public override void SetDefaults()
        {
            NPC.width = 52;
            NPC.height = 110;
            //Late-Hardmode boss-event tier (SHM rare-event stats are applied on the first AI tick
            //from the world flag — see InitializeStats)
            EnemyDamage.SetContact(NPC, 220);
            NPC.defense = 38;
            NPC.lifeMax = 32000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.value = 500000f; //Dark Souls on Expert = value / 10 = 50000, before soul bonuses
            NPC.npcSlots = 10;
            NPC.scale = 1f;
            DrawOffsetY = 4;
            NPC.knockBackResist = 0.1f;
            Main.npcFrameCount[NPC.type] = 16;
            NPC.frame = new Rectangle(0, 0, 176, 170);

            // Phase 2: SmartFighter4AI movement + beast levers. minSurfaceWidth (in AI) keeps it off 1-tile
            // ledges; NavSearchRadius enables A* (small — it's slow). MaxJumpPower modestly above the 8 default
            // for a strong jump (NPC.gravity is read-only, so a true "weighty" heavy fall isn't available — feel
            // comes from the slow walk + strong jump). Tuning values — adjust to taste.
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            // ScriptedEvent.EndEvent must leave this non-boss alive to finish its exit.
            global.UsesOwnDespawnHandler = true;
            despawnHandler = new NPCDespawnHandler(DustID.GoldFlame);
            global.NavSearchRadius = 120; // full SmartFighter4 A* search window so Gigas routes across large arenas
            global.MaxJumpPower = 9f;
            global.MaxJumpBoost = 5f;
            // A two-tile support core may straddle exactly one tile of descent. This keeps the
            // giant visually centered over a stair-step instead of treating it as a ledge.
            global.MaxSurfaceStep = 1;
            global.StableHeavyNavigation = TerrainNavigation;
            // On-hit evasion: lumber back to reset spacing, or telegraph a hyper-armored charge back in.
            EvasiveProfile.HeavyBeast(global);
            // Phase 1 (beast positioner): never stand still — when it can't path to you it falls back to a large
            // band and oscillates in/out (using its ranged throw); wanders off if it can't reach you AND you stop
            // hitting it for ~10s. Tune the band to taste.
            global.KiteRangeMin = 0f;
            global.KiteRangeMax = 30f;
            global.KiteLooseness = 0.8f;
            global.PatrolMode = NPCs.PatrolMode.Wander;
        }

		//On-hit evasion only from true neutral: attack recovery frames (e.g. after the slam) are a
		//deliberate punish window, so the HeavyBeast reaction must not bail it out of them.
		public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
		{
			if (State == AttackState.None)
			{
				tsorcRevampAIs.EvasiveOnHit(NPC, true);
			}
		}
		public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
		{
			if (State == AttackState.None)
			{
				tsorcRevampAIs.EvasiveOnHit(NPC, projectile.DamageType == DamageClass.Melee);
			}
		}

        ///<summary>Unique weapon: the Wrath of Gold tome — guaranteed on the first Super Hardmode kill.
        ///OnKill registers NewSlain after loot rules resolve.</summary>
        public override void ModifyNPCLoot(Terraria.ModLoader.NPCLoot npcLoot)
        {
            npcLoot.Add(Terraria.GameContent.ItemDropRules.ItemDropRule.ByCondition(
                new SHMFirstKillRule(), ModContent.ItemType<WrathOfGold>()));
        }

        public override bool CheckActive()
        {
            if (State == AttackState.Retreat)
            {
                return false;
            }

            // Keep Holy Gigas loaded while any living player is within 240 tiles so vanilla's ~100-tile
            // offscreen despawn does not delete it while it is leaping or routing to catch up.
            float maxRangeSq = DespawnKeepAliveRange * DespawnKeepAliveRange;
            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player candidate = Main.player[i];
                if (candidate.active && !candidate.dead && Vector2.DistanceSquared(candidate.Center, NPC.Center) <= maxRangeSq)
                {
                    NPC.timeLeft = Math.Max(NPC.timeLeft, 750);
                    return false;
                }
            }

            return true;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)State);
            writer.Write((sbyte)retreatDirection);
            writer.Write((sbyte)lanceFacing);
            writer.Write(secondThrust);
            writer.Write(lanceAim);
            writer.Write(lanceTravel);
            writer.Write(sweepPitch);
            writer.Write((byte)SpearsPattern);
            writer.Write(AttackTimer);
            writer.Write((byte)SlamPhase);
            writer.Write(AttackCooldown);
            writer.Write(DiveDriftX);
            writer.Write(SlamLaunchVelX);
            writer.Write(SlamBallisticCatchup);
            writer.Write(TeleportUsed);
            writer.Write(SunfallActive);
            writer.Write(SHM);
            writer.Write(HolyShieldActive);
            writer.Write(WrathApproachLaunched);
            writer.Write(WrathApproachVelocityX);
            writer.Write((sbyte)lockedSweepDir);
            writer.Write(flightTicks);
            writer.Write(ascentTicks);
            TerrainNavigation.Send(writer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            bool wasLanding = SlamPhase == 4;
            State = (AttackState)reader.ReadByte();
            retreatDirection = reader.ReadSByte();
            lanceFacing = reader.ReadSByte();
            secondThrust = reader.ReadBoolean();
            lanceAim = reader.ReadSingle();
            lanceTravel = reader.ReadSingle();
            sweepPitch = reader.ReadSingle();
            SpearsPattern = (HeavenlySpearsPattern)reader.ReadByte();
            AttackTimer = reader.ReadInt32();
            SlamPhase = reader.ReadByte();
            AttackCooldown = reader.ReadInt32();
            DiveDriftX = reader.ReadSingle();
            SlamLaunchVelX = reader.ReadSingle();
            SlamBallisticCatchup = reader.ReadBoolean();
            TeleportUsed = reader.ReadBoolean();
            SunfallActive = reader.ReadBoolean();
            SHM = reader.ReadBoolean();
            HolyShieldActive = reader.ReadBoolean();
            WrathApproachLaunched = reader.ReadBoolean();
            WrathApproachVelocityX = reader.ReadSingle();
            lockedSweepDir = reader.ReadSByte();
            flightTicks = reader.ReadInt32();
            ascentTicks = reader.ReadInt32();
            TerrainNavigation.Receive(reader, NPC);
            if (!wasLanding && SlamPhase == 4 && Main.netMode == NetmodeID.MultiplayerClient)
            {
                float shake = State == AttackState.LedgeLeap ? 9f : 12f;
                LandSlam(shake);
            }
        }

        ///<summary>Poise break (only reachable in neutral or the Wrath of Gold staggerable window): the cast
        ///visibly disperses and the giant returns to neutral. Orbiting halo suns scatter on their own by
        ///reading StaggerTimer.</summary>
        public void OnStagger(NPC npc)
        {
            if (State == AttackState.Retreat)
            {
                return;
            }

            TerrainNavigation.CancelForCombat(NPC);
            if (State != AttackState.None && Main.netMode != NetmodeID.Server)
            {
                SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.8f, Pitch = -0.5f }, NPC.Center);
                for (int i = 0; i < 26; i++)
                {
                    Vector2 vel = Main.rand.NextVector2Circular(4f, 4f);
                    int dust = Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.GoldFlame, vel.X, vel.Y, 55, default, 1.4f);
                    Main.dust[dust].noGravity = true;
                }
            }
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            NPC.netUpdate = true;
            State = AttackState.None;
            AttackTimer = 0;
            SlamPhase = 0;
            AttackCooldown = Math.Max(AttackCooldown, 120);
        }

        public override void AI()
        {
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            InitializeStats();

            //Attack-phase flags are re-set every tick by whichever attack is running
            global.AttackTelegraphing = false;
            global.AttackCommitted = false;

            // Use the boss roster until the last eligible player falls. From that tick
            // our synced retreat owns removal, so the handler cannot also run a second fade.
            if (State != AttackState.Retreat && Main.netMode != NetmodeID.MultiplayerClient)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
                if (despawnHandler.IsDespawning)
                {
                    StartAttack(AttackState.Retreat);
                    retreatDirection = NPC.direction > 0 ? -1 : 1;
                    if (NPC.target >= 0 && NPC.target < Main.maxPlayers)
                    {
                        retreatDirection = Main.player[NPC.target].Center.X > NPC.Center.X ? -1 : 1;
                    }

                    // Cancel any charge or dive. Allow up to 90 ticks to land before walking.
                    if (NPC.velocity.Y != 0f)
                    {
                        AttackTimer = -90;
                    }
                    NPC.velocity = Vector2.Zero;
                    HolyShieldActive = false;
                    SunfallActive = false;
                    global.StaggerTimer = 0;

                    int halo = ModContent.ProjectileType<GigasHaloSun>();
                    foreach (Projectile projectile in Main.ActiveProjectiles)
                    {
                        if (projectile.type == halo && projectile.ai[0] == NPC.whoAmI)
                        {
                            projectile.Kill();
                        }
                    }
                }
            }
            if (State == AttackState.Retreat)
            {
                RunRetreat(global);
                return;
            }

            Player player = Main.player[NPC.target];
            UpdateHolyShieldAbility(player);

            //Staggered (poise broken): the global system roots it; sell it with a slumped lean + falling motes
            if (global.StaggerTimer > 0)
            {
                NPC.rotation = MathHelper.Lerp(NPC.rotation, -NPC.direction * 0.18f, 0.08f);
                if (!Main.dedServ && Main.rand.NextBool(3))
                {
                    int dust = Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.GoldCoin, 0f, 1f, 0, default, 0.9f);
                    Main.dust[dust].velocity *= 0.3f;
                }
                UpdateAura();
                return;
            }
            NPC.rotation *= 0.9f;

            if (State == AttackState.None)
            {
                //A committed terrain leap owns horizontal motion until it reaches the landing that was
                //validated at launch. Do not let the regular fighter mover sand its velocity away mid-arc.
                if (!TerrainNavigation.Update(NPC))
                {
                    // Regular movement uses the same stride as the walking spear cast.
                    tsorcRevampAIs.FighterAI(NPC, topSpeed: WalkSpeed, acceleration: 0.5f, canTeleport: false, canPounce: false, minSurfaceWidth: 2, canWalkBackwards: true); // Generic pounces bypass validated terrain landings; the authored slams own combat leaps.
                    bool recoveringFromNarrowPerch = TerrainNavigation.RecoverFromNarrowPerch(NPC, global, player);
                    if (NPC.lavaWet)
                    {
                        NPC.velocity.Y -= 2;
                    }
                    LedgeCampCheck(player);

                    //Only launch across terrain after the ordinary SmartFighter mover has had a chance to
                    //solve a local step. Holy Gigas opts into open-ground ballistic catch-up leaps up to
                    //200 tiles so fleeing players cannot outrun it on flat terrain either.
                    bool terrainLeapStarted = !recoveringFromNarrowPerch
                        && TerrainNavigation.TryBegin(NPC, player, MaxCatchupLeapRange, allowOpenCatchup: true);
                    float distanceToPlayer = NPC.Distance(player.Center);
                    if (!terrainLeapStarted && AttackCooldown > 0)
                    {
                        AttackCooldown--;
                        if (distanceToPlayer < 520f && AttackCooldown > 55)
                        {
                            AttackCooldown -= 3;
                        }
                        if (distanceToPlayer > 45f * 16f && distanceToPlayer <= MaxCatchupLeapRange && AttackCooldown > 45)
                        {
                            AttackCooldown -= 2;
                        }
                    }
                    if (!terrainLeapStarted && !recoveringFromNarrowPerch && Main.netMode != NetmodeID.MultiplayerClient && AttackCooldown <= 0 && NPC.velocity.Y == 0f
                        && !player.dead && player.active && distanceToPlayer <= MaxCatchupLeapRange)
                    {
                        PickAttack(player);
                    }
                }
            }
            else
            {
                RunAttack(global, player);
            }

            UpdateAura();
            SunfallTick(player);
        }

        internal static float RetreatVisibility(int tick)
        {
            float progress = (tick - RetreatWalkTicks) / (float)RetreatFadeTicks;
            return MathHelper.SmoothStep(1f, 0f, progress);
        }

        void RunRetreat(tsorcRevampGlobalNPC global)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            NPC.dontTakeDamage = true;
            NPC.rotation = 0f;
            HolyShieldVisualProgress = 0f;
            AttackTimer++;

            if (authority && AttackTimer < 0 && NPC.collideY && NPC.velocity.Y == 0f)
            {
                AttackTimer = 0;
                NPC.netUpdate = true;
            }

            // Turn once at a wall or ledge. If both sides are blocked, finish in place.
            bool walking = AttackTimer > 0 && AttackTimer <= RetreatWalkTicks;
            if (authority && walking && NPC.velocity.Y == 0f && retreatDirection != 0)
            {
                int previous = retreatDirection;
                for (int i = 0; i < 2; i++)
                {
                    Vector2 step = new Vector2(retreatDirection * 4f, 0f);
                    Vector2 front = NPC.Bottom + new Vector2(retreatDirection * (NPC.width * 0.5f + 4f), 2f);
                    bool wall = Collision.SolidCollision(NPC.position + step, NPC.width, NPC.height);
                    if (!wall && IsSolidAt(front))
                    {
                        break;
                    }
                    retreatDirection = i == 0 ? -previous : 0;
                }
                if (previous != retreatDirection)
                {
                    NPC.netUpdate = true;
                }
            }
            if (retreatDirection != 0)
            {
                NPC.direction = retreatDirection;
                NPC.spriteDirection = retreatDirection;
            }
            NPC.velocity.X = walking ? retreatDirection * WalkSpeed : 0f;
            if (AttackTimer < RetreatWalkTicks)
            {
                return;
            }

            if (authority && AttackTimer == RetreatWalkTicks)
            {
                NPC.netUpdate = true;
            }
            if (!Main.dedServ && AttackTimer < RetreatEnd)
            {
                float fade = 1f - RetreatVisibility(AttackTimer);
                int count = 2 + (int)(fade * 5f);
                for (int i = 0; i < count; i++)
                {
                    Vector2 velocity = new Vector2(Main.rand.NextFloat(-0.9f, 0.9f), Main.rand.NextFloat(-4f, -1.5f));
                    Dust mote = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.GoldFlame, 0f, 0f, 45, default, 1.1f);
                    mote.velocity = velocity;
                    mote.noGravity = true;
                }
                Dust spark = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.AncientLight,
                    0f, -3f, 15, Color.LightYellow, 0.8f);
                spark.noGravity = true;
                Lighting.AddLight(NPC.Center, 0.85f, 0.65f, 0.25f);

                if (AttackTimer == RetreatEnd - 8)
                {
                    SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.7f, Pitch = 0.3f }, NPC.Center);
                    GigasLightHand.SpawnImpactBurst(NPC.Center);
                }
            }

            if (authority && AttackTimer >= RetreatEnd)
            {
                // A failed event must reset without death loot or GlobalNPC reviving the giant.
                UsefulFunctions.DespawnFlash(NPC.Center);
                global.DespawnedByHandler = true;
                NPC.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
                }
            }
        }

        ///<summary>One-shot on the first AI tick: SuperHardMode rare-event encounters get escalated
        ///stats — double HP, much harder hits (the world flag isn't reliable in SetDefaults).</summary>
        void InitializeStats()
        {
            if (statsInitialized)
            {
                return;
            }
            statsInitialized = true;
            if (tsorcRevampWorld.SuperHardMode)
            {
                SHM = true;
                NPC.lifeMax = 64000; //double the late-HM baseline
                NPC.life = NPC.lifeMax;
                // New Enemy Balance: the registry value replaces the line above when enabled. It is applied here, after vanilla scaling, so the helper applies the Expert / Master multiplier.
                EnemyBalance.ApplyLateLife(NPC);
                EnemyDamage.SetContact(NPC, 200);
                NPC.defense = 55;
                NPC.netUpdate = true;
            }
        }

        #region Attack selection

        void PickAttack(Player player)
        {
            //The once-per-fight surprise: the first cast after crossing half health is a Wrath of Gold
            //opened by blinking behind the player.
            if (!TeleportUsed && NPC.life < NPC.lifeMax / 2)
            {
                TeleportUsed = true;
                StartAttack(AttackState.WrathApproach);
                return;
            }

            float distTiles = NPC.Distance(player.Center) / 16f;

            // Beyond 55 tiles (up to 200 tiles), close the distance immediately with a long-range
            // ballistic Sunlight Slam leap rather than casting spells from offscreen.
            if (distTiles > 55f)
            {
                StartAttack(AttackState.SunlightSlam);
                return;
            }

            bool sameLevel = Math.Abs(player.Bottom.Y - NPC.Bottom.Y) < 4 * 16f;

            float gap = Math.Abs(player.Center.X - NPC.Center.X);
            float height = NPC.Bottom.Y - player.Bottom.Y;
            bool clear = Collision.CanHitLine(NPC.Center, 1, 1, player.Center, 1, 1);
            bool groundedLane = clear && Math.Abs(height) <= 12f;
            bool thrust = clear && gap >= 42f && height >= -12f && height <= 110f
                && NPC.Distance(player.Center) <= 222f && LastAttack != AttackState.LanceThrust;
            bool sweep = clear && gap >= 80f && gap <= 248f && height >= -6f && height <= 125f
                && LastAttack != AttackState.LanceSweep;
            bool lunge = groundedLane && gap > 210f && gap <= 500f && LastAttack != AttackState.LanceLunge;
            bool slam = groundedLane && gap >= 88f && gap <= 282f && LastAttack != AttackState.SpearSlam;
            bool leap = groundedLane && gap >= 255f && gap <= 590f && LastAttack != AttackState.LeapingStab;
            if (leap)
            {
                Vector2 ceiling = NPC.position - new Vector2(0f, 90f);
                leap = !Collision.SolidCollision(ceiling, NPC.width, NPC.height + 90);
            }
            bool nearbySweep = clear && gap >= 218f && gap <= 815f && sameLevel;

            // Favor the lance when it can connect. Preserve the spell weights at range.
            Span<(AttackState state, float weight)> pool = stackalloc (AttackState, float)[]
            {
                (AttackState.LanceThrust,    thrust ? 5.5f : 0f),
                (AttackState.LanceSweep,     sweep ? 4.5f : 0f),
                (AttackState.LanceLunge,     lunge ? 6f : 0f),
                (AttackState.LeapingStab,    leap ? 6f : 0f),
                (AttackState.SpearSlam,      slam ? 5f : 0f),
                (AttackState.SunlightSlam,   distTiles < 40f ? 1f : 1.8f),
                (AttackState.WrathOfGold,    distTiles < 16f ? 1.2f : 0.2f),
                (AttackState.LightningSweep, nearbySweep ? 0.9f : 0f),
                (AttackState.SolarSlabs,     distTiles < 45f ? 0.8f : 0f),
                (AttackState.HeavenlySpears, 0.8f),
                (AttackState.SunPillars,     0.8f),
                (AttackState.HaloVolley,     0.7f),
                (AttackState.SolarBoulder,   distTiles > 15f ? 0.9f : 0.2f),
            };
            float total = 0f;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].state == LastAttack)
                {
                    pool[i].weight *= 0.5f;
                }
                total += pool[i].weight;
            }
            float roll = Main.rand.NextFloat(total);
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].weight <= 0f)
                {
                    continue;
                }

                roll -= pool[i].weight;
                if (roll <= 0f)
                {
                    AttackState chosen = pool[i].state;
                    if (chosen == AttackState.WrathOfGold)
                    {
                        chosen = AttackState.WrathApproach;
                    }
                    if (chosen is AttackState.LanceThrust or AttackState.LanceLunge or AttackState.LanceSweep
                        or AttackState.LeapingStab or AttackState.SpearSlam or AttackState.LightningSweep)
                    {
                        lanceFacing = player.Center.X > NPC.Center.X ? 1 : -1;
                        lockedSweepDir = lanceFacing;
                        sweepPitch = 0f;
                        secondThrust = false;
                        lanceAim = 10f;
                        lanceTravel = 0f;
                        if (chosen == AttackState.SpearSlam)
                        {
                            lanceTravel = MathHelper.Clamp(gap - 108f, 0f, 175f);
                        }
                        if (chosen == AttackState.LeapingStab)
                        {
                            lanceTravel = gap - 145f;
                        }
                    }

                    StartAttack(chosen);
                    return;
                }
            }
            StartAttack(AttackState.SunlightSlam);
        }

        void StartAttack(AttackState state)
        {
            TerrainNavigation.CancelForCombat(NPC);
            State = state;
            AttackTimer = 0;
            SlamPhase = 0;
            SlamLaunchVelX = 0f;
            SlamBallisticCatchup = false;
            WrathApproachLaunched = false;
            WrathApproachVelocityX = 0f;

            if (state == AttackState.HeavenlySpears && Main.netMode != NetmodeID.MultiplayerClient)
            {
                // Rotate across all 3 spear variations without immediate repeats.
                int lastIndex = (int)LastSpearsPattern;
                int nextIndex = (lastIndex + 1 + Main.rand.Next(2)) % 3;
                SpearsPattern = (HeavenlySpearsPattern)nextIndex;
                LastSpearsPattern = SpearsPattern;
            }

            NPC.netUpdate = true;
        }

        void EndAttack(int cooldown, bool immediateFollowup = false)
        {
            if (TerrainNavigation.IsTraversing)
            {
                return;
            }
            bool melee = LanceOut;
            LastAttack = State;
            State = AttackState.None;
            AttackTimer = 0;
            SlamPhase = 0;
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                AttackCooldown = 0;
                if (!immediateFollowup)
                {
                    int variation = melee ? 18 : 60;
                    AttackCooldown = cooldown + Main.rand.Next(variation);
                }
                NPC.netUpdate = true;
            }
        }

        ///<summary>Golden blink to ~25 tiles behind the player (opposite their facing), ground-snapped.
        ///Skipped silently if no stand-able ground is found there.</summary>
        void TeleportBehind(Player player)
        {
            Vector2 target = player.Center + new Vector2(-player.direction * 25 * 16f, 0f);
            float groundY = FindGroundY(target, 25);
            if (groundY < 0f)
            {
                return;
            }
            TeleportFlash();
            NPC.Bottom = new Vector2(target.X, groundY);
            NPC.velocity = Vector2.Zero;
            TeleportFlash();
            NPC.netUpdate = true;
        }

        void TeleportFlash()
        {
            if (Main.netMode == NetmodeID.Server)
            {
                return;
            }
            SoundEngine.PlaySound(SoundID.Item8, NPC.Center);
            for (int m = 0; m < 25; m++)
            {
                int dust = Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.GoldFlame, 0, 0, 100, default, 2f);
                Main.dust[dust].noGravity = true;
                Main.dust[dust].velocity = Main.rand.NextVector2Circular(7f, 7f);
            }
        }

        #endregion

        #region Attack execution

        void RunAttack(tsorcRevampGlobalNPC global, Player player)
        {
            if (LanceOut)
            {
                RunLance(global, player);
                return;
            }

            if (player.dead || !player.active)
            {
                EndAttack(60);
                return;
            }

            //Casts face the player; the sweep locks its facing once its telegraph has started (tick 1)
            if (Sweeping)
            {
                NPC.direction = lockedSweepDir;
            }
            else if (SlamPhase < 3) //the dive keeps its committed facing
            {
                NPC.direction = player.Center.X > NPC.Center.X ? 1 : -1;
            }
            NPC.spriteDirection = NPC.direction;

            AttackTimer++;
            switch (State)
            {
                case AttackState.SunlightSlam:
                    RunSlam(global, player, LeapVariant: false);
                    break;
                case AttackState.LedgeLeap:
                    RunSlam(global, player, LeapVariant: true);
                    break;
                case AttackState.WrathApproach:
                    RunWrathApproach(global, player);
                    break;
                case AttackState.WrathOfGold:
                    RunWrathOfGold(global);
                    break;
                case AttackState.HeavenlySpears:
                    RunHeavenlySpears(global, player);
                    break;
                case AttackState.SunPillars:
                    RunSunPillars(global, player);
                    break;
                case AttackState.HaloVolley:
                    RunHaloVolley(global);
                    break;
                case AttackState.LightningSweep:
                    RunLightningSweep(global, player);
                    break;
                case AttackState.SolarBoulder:
                    RunSolarBoulder(global, player);
                    break;
                case AttackState.SolarSlabs:
                    RunSolarSlabs(global, player);
                    break;
            }
        }

        ///<summary>SunlightSlam and its anti-camping cousin LedgeLeap share the jump→dive→slam machine;
        ///the leap variant launches much higher/farther and aims the whole arc at the perched player.</summary>
        void RunSlam(tsorcRevampGlobalNPC global, Player player, bool LeapVariant)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            int windup = LeapVariant ? LeapWindupTicks : SlamWindupTicks;
            switch (SlamPhase)
            {
                case 0: //crouch: dust gathers at its feet, hyper-armored
                    global.AttackCommitted = true;
                    NPC.velocity.X *= 0.8f;
                    if (AttackTimer == 1 && !Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.8f, Pitch = -0.3f }, NPC.Bottom);
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.6f }, NPC.Center);
                    }
                    if (!Main.dedServ)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            Vector2 pos = new Vector2(NPC.position.X + Main.rand.NextFloat(NPC.width), NPC.Bottom.Y - Main.rand.NextFloat(20f));
                            int dust = Dust.NewDust(pos, 4, 4, DustID.GoldFlame, 0f, -2f, 60, default, 1.4f);
                            Main.dust[dust].noGravity = true;
                        }
                    }
                    if (authority && AttackTimer >= windup)
                    {
                        float rawDx = player.Center.X - NPC.Center.X;
                        float clampedDx = MathHelper.Clamp(rawDx, -MaxCatchupLeapRange, MaxCatchupLeapRange);
                        float absDx = Math.Abs(clampedDx);
                        float verticalGap = player.Bottom.Y - NPC.Bottom.Y;
                        float gravity = NPC.gravity > 0f ? NPC.gravity : 0.3f;

                        if (!LeapVariant && absDx > 560f)
                        {
                            // Long-range ballistic catch-up leap (35-200 tiles): scale jump height with
                            // distance and solve horizontal velocity across the rise + ballistic glide
                            // so Gigas arcs cleanly up to 200 tiles before slamming down on the player.
                            float rangeFraction = MathHelper.Clamp((absDx - 560f) / (MaxCatchupLeapRange - 560f), 0f, 1f);
                            float jumpSpeed = MathHelper.Lerp(15f, 22f, rangeFraction);
                            if (verticalGap < -64f)
                            {
                                jumpSpeed = Math.Min(25f, jumpSpeed + Math.Min(5f, -verticalGap / 140f));
                            }

                            float riseTicks = jumpSpeed / gravity;
                            float totalFlightTicks = riseTicks * 1.90f;
                            SlamLaunchVelX = MathHelper.Clamp(clampedDx / totalFlightTicks, -25f, 25f);
                            SlamBallisticCatchup = true;
                            NPC.velocity.Y = -jumpSpeed;
                            NPC.velocity.X = SlamLaunchVelX;
                        }
                        else
                        {
                            float jumpSpeed = LeapVariant ? 16f : 14f;
                            float riseTicks = jumpSpeed / gravity;
                            float maxHorizontal = LeapVariant ? 12f : 10f;
                            SlamLaunchVelX = MathHelper.Clamp(clampedDx / riseTicks, -maxHorizontal, maxHorizontal);
                            SlamBallisticCatchup = false;
                            NPC.velocity.Y = -jumpSpeed;
                            NPC.velocity.X = SlamLaunchVelX;
                        }

                        SlamPhase = 1;
                        AttackTimer = 0;
                        NPC.netUpdate = true;
                    }
                    break;

                case 1: //rising (and ballistic glide for long-range catch-up leaps)
                    global.AttackCommitted = true;
                    NPC.velocity.X = SlamLaunchVelX;
                    if (!SlamBallisticCatchup)
                    {
                        if (authority && NPC.velocity.Y >= 0f)
                        {
                            SlamPhase = 2;
                            AttackTimer = 0;
                            NPC.netUpdate = true;
                        }

                        break;
                    }

                    if (!Main.dedServ && Main.rand.NextBool(2))
                    {
                        Dust trail = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.GoldFlame,
                            -SlamLaunchVelX * 0.15f, 0f, 80, default, 1.35f);
                        trail.noGravity = true;
                    }

                    if (!authority)
                    {
                        break;
                    }

                    if (AttackTimer > 6 && NPC.collideY && NPC.velocity.Y >= 0f)
                    {
                        LandSlam(12f);
                        SlamPhase = 4;
                        AttackTimer = 0;
                        NPC.netUpdate = true;
                        break;
                    }

                    if (NPC.velocity.Y >= 0f)
                    {
                        float remainingDx = player.Center.X - NPC.Center.X;
                        bool arrivedHorizontally = Math.Abs(remainingDx) <= 96f
                            || (SlamLaunchVelX != 0f && Math.Sign(remainingDx) != Math.Sign(SlamLaunchVelX));
                        bool nearPlayerHeight = NPC.Bottom.Y >= player.Top.Y - 64f;
                        if (arrivedHorizontally || nearPlayerHeight || NPC.collideX || AttackTimer > 200)
                        {
                            SlamPhase = 2;
                            AttackTimer = 0;
                            NPC.netUpdate = true;
                        }
                    }
                    break;

                case 2: //apex hang: "gathering" beat before the drop
                    global.AttackCommitted = true;
                    NPC.velocity.X = 0f;
                    NPC.velocity.Y = -0.3f; //roughly cancels the gravity added after AI, so it hangs
                    if (!Main.dedServ)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                            Vector2 pos = NPC.Center + angle.ToRotationVector2() * Main.rand.NextFloat(40f, 70f);
                            int dust = Dust.NewDust(pos, 4, 4, DustID.GoldCoin, 0f, 0f, 0, default, 1f);
                            Main.dust[dust].noGravity = true;
                            Main.dust[dust].velocity = (NPC.Center - pos) * 0.1f;
                        }
                    }
                    if (authority && AttackTimer >= SlamApexTicks)
                    {
                        DiveDriftX = MathHelper.Clamp((player.Center.X - NPC.Center.X) / 30f, -5.5f, 5.5f);
                        SlamPhase = 3;
                        AttackTimer = 0;
                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(SoundID.Item72 with { Volume = 0.7f, Pitch = -0.4f }, NPC.Center);
                        }
                        NPC.netUpdate = true;
                    }
                    break;

                case 3: //dive: afterimage trail (PreDraw) + heavy dust, lands as the slam
                    global.AttackCommitted = true;
                    bool landed = NPC.collideY || (AttackTimer > 2 && NPC.velocity.Y == 0f);
                    NPC.velocity.Y = 32f; //re-set every tick to beat the terminal-velocity clamp
                    NPC.velocity.X = DiveDriftX;
                    if (!Main.dedServ)
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            Vector2 pos = new Vector2(NPC.position.X + Main.rand.NextFloat(NPC.width), NPC.position.Y + Main.rand.NextFloat(NPC.height));
                            int dust = Dust.NewDust(pos, 4, 4, DustID.GoldFlame, 0f, -6f, 55, default, 1.6f);
                            Main.dust[dust].noGravity = true;
                        }
                    }
                    if (authority && landed)
                    {
                        LandSlam(LeapVariant ? 9f : 12f);
                        SlamPhase = 4;
                        AttackTimer = 0;
                        NPC.netUpdate = true;
                    }
                    else if (authority && AttackTimer > 300) //fell into a pit — bail out
                    {
                        EndAttack(120);
                    }
                    break;

                case 4: //recovery: deliberately NO hyper-armor — the punish window after the spectacle
                    NPC.velocity.X *= 0.7f;
                    if (authority && AttackTimer >= SlamRecoveryTicks)
                    {
                        EndAttack(LeapVariant ? 240 : 300);
                    }
                    break;
            }
        }

        // Keep the shockwave warning across its full travel. Center the two halves
        // of the terrain field on the nearest tile boundary for equal reach.
        void LandSlam(float shakeStrength)
        {
            float originX = MathF.Round(NPC.Center.X / 16f) * 16f;
            Vector2 landing = new Vector2(originX, NPC.Bottom.Y);
            if (!Main.dedServ)
            {
                UsefulFunctions.ScreenShake(NPC.Center, shakeStrength, 25);
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/HollowKnight/false_knight_land_1st_time")
                    with { Volume = 0.42f, Pitch = 0.18f }, NPC.Bottom);

                for (int offset = -14; offset < 14; offset++)
                {
                    float x = originX + offset * 16f + 8f;
                    float groundY = FindGroundY(new Vector2(x, landing.Y - 48f), 7);
                    if (groundY < 0f)
                    {
                        continue;
                    }

                    int count = 5;
                    if (offset >= -2 && offset < 2)
                    {
                        count = 16;
                    }
                    GigasSolarMote.Emit(new Vector2(x, groundY), GigasConsecratedGround.MinHeight, count);
                }
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Bottom + new Vector2(dir * 24f, -21f), Vector2.Zero,
                        ModContent.ProjectileType<GigasShockwave>(), ShockwaveDamage, 4f, Main.myPlayer, dir, 12f);
                }

                int variant = GigasConsecratedGround.SlamVariant;
                int span = GigasConsecratedGround.SlamSpanTiles;
                if (State == AttackState.LedgeLeap)
                {
                    variant = GigasConsecratedGround.LedgeVariant;
                    span = GigasConsecratedGround.LedgeSpanTiles;
                }
                Projectile.NewProjectile(NPC.GetSource_FromThis(), landing, Vector2.Zero,
                    ModContent.ProjectileType<GigasSolarBoulderGroundSpread>(), ConsecratedDamage, 0f, Main.myPlayer,
                    variant, span, 7f);
            }
        }

        // Wrath is an area-denial threat, not a distant spell turret. It gets one unmistakable
        // heavy leap into the player's space first; the existing 100-tick telegraph only begins
        // after that leap lands, so its timing and damage window remain unchanged.
        void RunWrathApproach(tsorcRevampGlobalNPC global, Player player)
        {
            global.AttackCommitted = true;
            if (!WrathApproachLaunched)
            {
                NPC.velocity.X *= 0.70f;
                if (AttackTimer == 1 && !Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsRubbleAttack with { Volume = 0.75f, Pitch = -0.22f }, NPC.Bottom);
                }
                if (AttackTimer >= WrathApproachWindupTicks && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    float distanceX = player.Center.X - NPC.Center.X;
                    WrathApproachVelocityX = MathHelper.Clamp(distanceX / 52f, -11f, 11f);
                    NPC.velocity.Y = -15f;
                    NPC.velocity.X = WrathApproachVelocityX;
                    NPC.direction = distanceX >= 0f ? 1 : -1;
                    NPC.spriteDirection = NPC.direction;
                    WrathApproachLaunched = true;
                    NPC.netUpdate = true;
                }
                return;
            }

            // Lock the horizontal impulse during the rise and fall; without this the normal fighter
            // steering can sand off the leap and leave Wrath safely out of range.
            NPC.velocity.X = WrathApproachVelocityX;
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            if ((NPC.collideY && NPC.velocity.Y >= 0f) || (AttackTimer > WrathApproachWindupTicks + 6 && NPC.velocity.Y == 0f))
            {
                StartAttack(AttackState.WrathOfGold);
            }
            else if (AttackTimer > WrathApproachWindupTicks + 150)
            {
                //A cramped ceiling or pit cannot hold the encounter hostage; cancel cleanly and let
                //navigation pick a different position rather than firing the nova from long range.
                EndAttack(90);
            }
        }

        void RunWrathOfGold(tsorcRevampGlobalNPC global)
        {
            if (AttackTimer > WrathTelegraphTicks)
            {
                NPC.velocity.X = 0f;
                if (AttackTimer >= WrathTelegraphTicks + WrathRecoveryTicks && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    EndAttack(360);
                }
                return;
            }

            NPC.velocity.X *= 0.75f;
            global.AttackTelegraphing = AttackTimer < WrathStaggerableTicks;
            global.AttackCommitted = AttackTimer >= WrathStaggerableTicks;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (AttackTimer == 1)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<GigasNovaTelegraph>(), 0, 0f, Main.myPlayer, 0f, NPC.whoAmI);
                }
                if (AttackTimer == WrathStaggerableTicks)
                {
                    Projectile.NewProjectileDirect(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<TelegraphFlash>(), 0, 0, Main.myPlayer, UsefulFunctions.ColorToFloat(Color.Gold));
                }
                if (AttackTimer == WrathTelegraphTicks)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<GigasNovaRing>(), NovaDamage, 8f, Main.myPlayer);
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            if (AttackTimer == 1)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.8f, Pitch = -0.6f }, NPC.Center);
            }
            if (AttackTimer == WrathStaggerableTicks)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.9f, Pitch = 0.2f }, NPC.Center);
            }

            // Draw light into the chest until the burst reverses the flow.
            int count = 2 + (int)(WrathCharge * 3f);
            for (int i = 0; i < count; i++)
            {
                float radius = MathHelper.Lerp(160f, 20f, WrathCharge) + Main.rand.NextFloat(20f);
                Vector2 offset = Main.rand.NextVector2Unit() * radius;
                Dust flame = Dust.NewDustPerfect(NPC.Center + offset, DustID.GoldFlame, -offset * 0.06f, 55, default, 1.2f);
                flame.noGravity = true;
            }
            Dust glint = Dust.NewDustPerfect(NPC.Center, DustID.AncientLight, Main.rand.NextVector2Circular(2f, 2f),
                15, Color.LightYellow, 0.8f);
            glint.noGravity = true;

            if (AttackTimer == WrathTelegraphTicks)
            {
                UsefulFunctions.ScreenShake(NPC.Center, 10f, 20);
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.9f, Pitch = -0.2f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Thunder with { Volume = 0.5f }, NPC.Center);
                GigasLightHand.SpawnImpactBurst(NPC.Center);
            }
        }

        void RunHeavenlySpears(tsorcRevampGlobalNPC global, Player player)
        {
            // Walking cast: the giant keeps lumbering while the threat forms at the player's position
            // (no dodgeroll/pounce — the cast should read as stately, not acrobatic).
            if (!TerrainNavigation.Update(NPC))
            {
                tsorcRevampAIs.FighterAI(NPC, topSpeed: WalkSpeed, acceleration: 0.5f, canTeleport: false, canDodgeroll: false, canPounce: false, minSurfaceWidth: 2, canWalkBackwards: true);
                TerrainNavigation.RecoverFromNarrowPerch(NPC, global, player);
            }

            global.AttackCommitted = true;

            if (!Main.dedServ)
            {
                if (AttackTimer == 1)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.3f }, NPC.Center);
                }

                if (Main.rand.NextBool(2))
                {
                    Dust mote = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.GoldCoin, 0f, -1.5f, 0, default, 1f);
                    mote.noGravity = true;
                }
            }

            if (SpearsPattern == HeavenlySpearsPattern.FlankBurst)
            {
                if (AttackTimer == 12 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    SpawnHeavenlySpearFlankBurst(player);
                }

                if (AttackTimer >= SpearsFlankCastTicks)
                {
                    EndAttack(0, immediateFollowup: true);
                }

                return;
            }

            if (SpearsPattern == HeavenlySpearsPattern.StraightCurtain)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    if (AttackTimer == 12)
                    {
                        SpawnHeavenlySpearCurtainWave(player, 0, 1);
                    }
                    else if (AttackTimer == 12 + SpearsCurtainWaveInterval)
                    {
                        SpawnHeavenlySpearCurtainWave(player, 1, 2);
                    }
                    else if (AttackTimer == 12 + SpearsCurtainWaveInterval * 2)
                    {
                        SpawnHeavenlySpearCurtainWave(player, 2, 3);
                    }
                }

                if (AttackTimer >= SpearsCurtainCastTicks)
                {
                    EndAttack(0, immediateFollowup: true);
                }

                return;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                switch (AttackTimer)
                {
                    case 12:
                        SpawnHeavenlySpearWave(player, 3, 140f, 300f, 45, 15, 0);
                        break;
                    case 42:
                        SpawnHeavenlySpearWave(player, 5, 240f, 335f, 42, 10, 1);
                        break;
                    case 72:
                        SpawnHeavenlySpearWave(player, 7, 340f, 370f, 38, 8, 2);
                        break;
                    case 102:
                        SpawnHeavenlySpearWave(player, 9, 450f, 405f, 34, 6, 3);
                        break;
                }
            }

            if (AttackTimer >= SpearsCastTicks)
            {
                EndAttack(0, immediateFollowup: true);
            }
        }

        void RunSunPillars(tsorcRevampGlobalNPC g, Player player)
        {
            g.AttackCommitted = true;
            NPC.velocity.X *= 0.8f;
            if (AttackTimer == 1)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.4f }, NPC.Center);
            }
            // Each pillar owns its delayed telegraph and 90-tick active window. Scheduling the whole
            // sequence here leaves Gigas free to choose a new attack while the judgment continues.
            if (AttackTimer == 8 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                int pillarCount = NPC.life < NPC.lifeMax / 2
                    ? Main.rand.Next(2, 5) * 2 // phase two: 4, 6, or 8
                    : Main.rand.Next(1, 4) * 2; // phase one: 2, 4, or 6
                for (int i = 0; i < pillarCount; i++)
                {
                    int side = i % 2 == 0 ? 1 : -1;
                    float lane = i == 0 ? 0f : side * ((i + 1) / 2) * 72f;
                    float x = player.Center.X + lane + player.velocity.X * i * 10f;
                    float groundY = FindGroundY(new Vector2(x, player.Bottom.Y - 8f), 25);
                    if (groundY > 0f)
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), new Vector2(x, groundY - GigasSunPillar.PillarHeight / 2f), Vector2.Zero,
                            ModContent.ProjectileType<GigasSunPillar>(), PillarDamage, 2f, Main.myPlayer, 45f, i * 24f);
                    }
                }
            }
            if (AttackTimer >= PillarsCastTicks)
            {
                EndAttack(0, immediateFollowup: true);
            }
        }

        void RunHaloVolley(tsorcRevampGlobalNPC g)
        {
            g.AttackCommitted = true;
            NPC.velocity.X *= 0.8f;
            if (AttackTimer == 1)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.8f, Pitch = 0.1f }, NPC.Center);
            }
            if (Main.rand.NextBool(2))
            {
                int dust = Dust.NewDust(NPC.position - new Vector2(0f, 40f), NPC.width, 40, DustID.GoldCoin, 0f, -1f, 0, default, 1.1f);
                Main.dust[dust].noGravity = true;
            }
            if (AttackTimer == 15 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int i = 0; i < 6; i++)
                {
                    //ai[1] = detach tick + slot/10 (fraction encodes the orbit angle slot)
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center + new Vector2(0f, -70f), Vector2.Zero,
                        ModContent.ProjectileType<GigasHaloSun>(), HaloSunDamage, 2f, Main.myPlayer, NPC.whoAmI, (90 + i * 18) + i / 10f);
                }
            }
            if (AttackTimer >= HaloCastTicks)
            {
                EndAttack(420);
            }
        }

        void RunLightningSweep(tsorcRevampGlobalNPC global, Player player)
        {
            global.AttackCommitted = true;
            NPC.velocity.X = 0f;
            if (AttackTimer == 1 && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.2f }, NPC.Center);
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            if (AttackTimer == 1)
            {
                Vector2 origin = NPC.Bottom + CurrentLance.Tip;
                Projectile.NewProjectile(NPC.GetSource_FromThis(), origin, Vector2.Zero,
                    ModContent.ProjectileType<GigasSweepBeam>(), SweepDamage, 6f, Main.myPlayer,
                    SweepTelegraphTicks, lockedSweepDir, NPC.whoAmI);
            }

            // Track only the original side. One small correction every three ticks lets a jump
            // clear the beam without pulling the whole sweep overhead or turning it backwards.
            float ahead = (player.Center.X - NPC.Center.X) * lockedSweepDir;
            if (AttackTimer > 24 && AttackTimer % 3 == 0 && ahead > 175f)
            {
                Vector2 hand = NPC.Bottom + CurrentLance.Hand;
                float angle = MathF.Atan2(player.Center.Y - hand.Y, ahead);
                float target = MathHelper.Clamp(angle, -0.30f, 0.11f);
                float correction = MathHelper.Clamp(target - sweepPitch, -0.006f, 0.006f);
                if (Math.Abs(correction) > 0.0005f)
                {
                    sweepPitch += correction;
                    NPC.netUpdate = true;
                }
            }
            if (AttackTimer > SweepCastTicks)
            {
                EndAttack(300);
            }
        }

        // Keep the three casts on the same 90-tick clock. Each gets 30 ticks to form,
        // 20 at full size above the hand and 15 of follow-through before the next windup.
        internal static Vector2 BoulderOffset(int facing, float armAim)
        {
            Vector2 shoulder = new Vector2(-19f * facing, -97f);
            float angle = MathHelper.ToRadians(armAim);
            Vector2 hand = shoulder + new Vector2(facing * MathF.Cos(angle), MathF.Sin(angle)) * 57f;
            return hand - new Vector2(0f, 25f);
        }

        void RunSolarBoulder(tsorcRevampGlobalNPC global, Player player)
        {
            global.AttackCommitted = true;
            NPC.velocity.X = 0f;
            int tick = (AttackTimer - 1) % BoulderInterval + 1;
            if (tick <= BoulderRelease)
            {
                float aim = CastArmAim(State, AttackTimer).Value;
                Vector2 focus = NPC.Bottom + BoulderOffset(NPC.direction, aim);
                if (!Main.dedServ)
                {
                    if (tick == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.5f }, NPC.Center);
                    }

                    int count = 2 + tick / 12;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2Unit() * Main.rand.NextFloat(25f, 60f);
                        Dust flame = Dust.NewDustPerfect(focus + offset, DustID.GoldFlame, -offset * 0.12f, 45, default, 1.3f);
                        flame.noGravity = true;
                    }
                    Dust glint = Dust.NewDustPerfect(focus, DustID.AncientLight, Main.rand.NextVector2Circular(3f, 3f),
                        10, Color.LightYellow, 0.84f);
                    glint.noGravity = true;
                    Lighting.AddLight(focus, 1f, 0.8f, 0.25f);
                    if (tick == BoulderRelease)
                    {
                        SoundEngine.PlaySound(SoundID.Item72 with { Volume = 0.8f, Pitch = -0.6f }, focus);
                    }
                }

                if (tick == BoulderRelease && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    float distance = Vector2.Distance(focus, player.Center);
                    float speed = Math.Max(12f, MathF.Sqrt(distance * 0.25f) + 1f);
                    Vector2 velocity = UsefulFunctions.BallisticTrajectory(focus, player.Center, speed, 0.25f);
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), focus, velocity,
                        ModContent.ProjectileType<GigasSolarBoulder>(), BoulderDamage, 6f, Main.myPlayer, 0.25f);
                }
            }
            if (AttackTimer >= BoulderCastTicks && Main.netMode != NetmodeID.MultiplayerClient)
            {
                EndAttack(270);
            }
        }

        // Frame 14 plants the feet. Its shoulder is (118,66) relative to the 176x170
        // sprite and the ground anchor is (88,162). The fist is (10,69) in the arm.
        static readonly Vector2 ArmPivot = new Vector2(11f, 12f);
        static readonly Vector2 DiscPivot = new Vector2(14f, 12f);
        static readonly Vector2 GroundAnchor = new Vector2(88f, 162f);
        static readonly float RestAim = MathF.Atan2(57f, 1f);

        // The 250x250 lance points up-left from (246,246) to (2,2). Slide the grip
        // from (120,120) to (194,194) during extension.
        // Thrust: 38t tell, 12t live, 34t reload only if still in reach, 12t live, 36t open.
        // Lunge: 48t tell, 18t live with a 320px eased step, 42t open. Jump or roll past the point.
        // Sweep: 46t tell to -160°, 16t overhand to +11° with a 48px step, 40t open.
        // Leap: 36t plant, 22t rise and aim, 14t descending thrust, 36t recovery.
        // Slam: 52t raise, 14t diagonal drive from overhead, light at contact, 46t recovery.
        internal readonly struct LancePose
        {
            public const float Scale = 0.84f;
            public readonly int Frame;
            public readonly Vector2 Shoulder;
            public readonly float ArmRotation;
            public readonly Vector2 Hand;
            public readonly Vector2 Tip;
            public readonly Vector2 Origin;
            public readonly float Rotation;
            public readonly float Opacity;
            public readonly float Advance;
            public readonly int StrikeTick;
            public readonly int RecoveryTick;
            public readonly int Remaining;
            public readonly bool Live;

            public LancePose(AttackState move, int tick, int facing, bool repeat, float aim, float advance)
            {
                bool leap = move == AttackState.LeapingStab;
                bool slam = move == AttackState.SpearSlam;
                bool beam = move == AttackState.LightningSweep;
                bool sweep = move == AttackState.LanceSweep;
                bool lunge = move == AttackState.LanceLunge;
                int tell = 38;
                int strike = 12;
                int recovery = 36;
                float travel = 0f;
                float ready = -11f;
                float finish = aim;
                if (leap)
                {
                    tell = 58;
                    strike = 14;
                    ready = -28f;
                }
                else if (slam)
                {
                    tell = 52;
                    strike = 14;
                    recovery = 46;
                    ready = -55f;
                    finish = 52f;
                }
                else if (beam)
                {
                    tell = SweepTelegraphTicks;
                    strike = SweepActiveTicks;
                }
                else if (sweep)
                {
                    tell = 46;
                    strike = 16;
                    recovery = 40;
                    travel = 48f;
                    ready = -160f;
                    finish = 11f;
                }
                else if (lunge)
                {
                    tell = 48;
                    strike = 18;
                    recovery = 42;
                    travel = 320f;
                    ready = 3f;
                }
                // The server can queue the follow-up on the first thrust's last live tick.
                // Keep that tick on the original clock for collision and the tip trail.
                else if (repeat && tick > tell + strike)
                {
                    tell += strike + 34;
                }

                StrikeTick = tick - tell;
                RecoveryTick = StrikeTick - strike;
                Remaining = recovery - RecoveryTick;
                Live = StrikeTick > 0 && RecoveryTick <= 0;
                Opacity = 1f;

                // Difference two ease samples so the full step covers exactly the authored travel.
                float progress = MathHelper.Clamp(StrikeTick / (float)strike, 0f, 1f);
                float last = MathHelper.Clamp((StrikeTick - 1f) / strike, 0f, 1f);
                float swing = MathHelper.SmoothStep(0f, 1f, progress);
                Advance = travel * (swing - MathHelper.SmoothStep(0f, 1f, last));

                Frame = 14;
                if (leap && tick > 36 && tick <= 72)
                {
                    Frame = 1;
                    Advance = advance / 36f;
                }
                if (slam && tick <= 40)
                {
                    float step = MathHelper.SmoothStep(0f, 1f, tick / 40f);
                    float previousStep = MathHelper.SmoothStep(0f, 1f, (tick - 1f) / 40f);
                    Advance = (step - previousStep) * advance;
                    // Count backward from the planted pose so the final step flows into the strike.
                    int framesLeft = (int)MathF.Round((1f - step) * advance / 6f);
                    Frame = 2 + (12 - framesLeft % 14 + 14) % 14;
                }

                if (move is AttackState.LanceThrust or AttackState.LanceLunge)
                {
                    float lockProgress = MathHelper.SmoothStep(0f, 1f, (StrikeTick + 22f) / 14f);
                    ready = MathHelper.Lerp(ready, aim - 10f, lockProgress);
                }
                float raise = MathHelper.SmoothStep(0f, 1f, tick / (tell - 8f));
                float pitch = MathHelper.Lerp(-20f, ready, raise);
                float extension = 1f - raise;
                float cocked = sweep ? -135f : 101f;
                if (slam)
                {
                    cocked = -122f;
                }
                float armAim = MathHelper.Lerp(89f, cocked, raise);

                if (repeat && StrikeTick <= 0)
                {
                    float reload = MathHelper.SmoothStep(0f, 1f, (StrikeTick + 30f) / 22f);
                    pitch = MathHelper.Lerp(finish, ready, reload);
                    extension = 1f - reload;
                    armAim = MathHelper.Lerp(52f, cocked, reload);
                }

                if (StrikeTick > 0)
                {
                    float drive = MathHelper.SmoothStep(0f, 1f, StrikeTick / 9f);
                    extension = drive;
                    float arc = drive;
                    if (sweep || slam)
                    {
                        arc = swing;
                    }
                    pitch = MathHelper.Lerp(ready, finish, arc);
                    float endArm = slam ? -42f : 52f;
                    armAim = MathHelper.Lerp(cocked, endArm, arc);
                    if (leap)
                    {
                        float descending = MathHelper.SmoothStep(0f, 1f, StrikeTick / 14f);
                        pitch = MathHelper.Lerp(ready, 32f, drive) - 22f * descending;
                    }
                }

                if (RecoveryTick > 6)
                {
                    float reset = MathHelper.SmoothStep(0f, 1f, (RecoveryTick - 6f) / (recovery - 6f));
                    pitch = MathHelper.Lerp(finish, -20f, reset);
                    float endArm = slam ? -42f : 52f;
                    armAim = MathHelper.Lerp(endArm, 89f, reset);
                }

                if (beam)
                {
                    float level = MathHelper.SmoothStep(0f, 1f, tick / 24f);
                    armAim = MathHelper.Lerp(89f, 61f, level);
                    pitch = MathHelper.Lerp(-20f, aim, level);
                    extension = 0.54f;
                    if (Live)
                    {
                        // Vibrate around the shoulder. The beam samples this same moving hand.
                        armAim += 1.7f * MathF.Sin(StrikeTick * 2.4f);
                    }
                }

                Shoulder = Frame switch
                {
                    1 => new Vector2(-20f * facing, -96f),
                    2 => new Vector2(-24f * facing, -98f),
                    3 => new Vector2(-20f * facing, -99f),
                    4 => new Vector2(-16f * facing, -100f),
                    5 or 8 => new Vector2(-12f * facing, -100f),
                    6 or 7 => new Vector2(-8f * facing, -99f),
                    9 => new Vector2(-15f * facing, -98f),
                    10 => new Vector2(-20f * facing, -97f),
                    11 => new Vector2(-23f * facing, -96f),
                    12 or 15 => new Vector2(-27f * facing, -96f),
                    _ => new Vector2(-30f * facing, -96f)
                };
                ArmRotation = facing * (MathHelper.ToRadians(armAim) - RestAim);
                Vector2 wrist = new Vector2(facing, 57f);
                Hand = Shoulder + wrist.RotatedBy(ArmRotation);

                // Keep the butt clear of the floor when the point passes overhead.
                float grip = MathHelper.Lerp(120f, 194f, extension);
                if (sweep)
                {
                    grip = 206f;
                }
                if (slam)
                {
                    float plant = MathHelper.SmoothStep(0f, 1f, (tick - 28f) / 22f);
                    grip = MathHelper.Lerp(194f, 145f, plant);
                    if (RecoveryTick > 6)
                    {
                        grip = MathHelper.SmoothStep(145f, 194f, (RecoveryTick - 6f) / 40f);
                    }
                }
                float angle = MathHelper.ToRadians(pitch);
                if (angle < 0f)
                {
                    // Slide the haft forward for a steep upward thrust so the butt clears the floor.
                    float dropPerPixel = -MathF.Sin(angle) * MathF.Sqrt(2f) * Scale;
                    float safeTail = (-Hand.Y - 3f) / dropPerPixel;
                    grip = Math.Max(grip, 246f - safeTail);
                }
                float reach = (grip - 2f) * MathF.Sqrt(2f) * Scale;
                Vector2 axis = new Vector2(facing * MathF.Cos(angle), MathF.Sin(angle));
                Tip = Hand + axis * reach;
                float originX = facing > 0 ? 250f - grip : grip;
                Origin = new Vector2(originX, grip);
                Rotation = facing * (angle + MathHelper.PiOver4);
            }
        }

        internal LancePose CurrentLance
        {
            get
            {
                float aim = lanceAim;
                if (Sweeping)
                {
                    aim = MathHelper.ToDegrees(sweepPitch);
                }
                return new LancePose(State, AttackTimer, lanceFacing, secondThrust, aim, lanceTravel);
            }
        }

        // A roll through the haft must not run straight into a second body hit.
        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => !LanceOut && State != AttackState.Retreat;

        void RunLance(tsorcRevampGlobalNPC global, Player player)
        {
            AttackTimer++;
            bool leap = State == AttackState.LeapingStab;
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (authority && player.active && !player.dead)
            {
                // Re-aim each thrust once before the flash. The player can cross behind after lock.
                bool thrust = State == AttackState.LanceThrust;
                bool lockThrust = thrust && (AttackTimer == 16 || (secondThrust && AttackTimer == 62));
                if (lockThrust || (State == AttackState.LanceLunge && AttackTimer == 26))
                {
                    float delta = player.Center.X - NPC.Center.X;
                    lanceFacing = delta >= 0f ? 1 : -1;
                    float aimHeight = player.Center.Y - (NPC.Bottom.Y - 51f);
                    float aimDistance = Math.Max(Math.Abs(delta) - 5f, 35f);
                    if (!thrust)
                    {
                        aimDistance = Math.Max(145f, aimDistance - 200f);
                    }
                    float angle = MathF.Atan2(aimHeight, aimDistance);
                    lanceAim = MathHelper.Clamp(MathHelper.ToDegrees(angle), -62f, 12f);
                    NPC.netUpdate = true;
                }

                // Re-solve the remaining 18 ticks at the apex, then commit to the landing lane.
                if (leap && AttackTimer == 55)
                {
                    float ahead = (player.Center.X - NPC.Center.X) * lanceFacing;
                    float remaining = MathHelper.Clamp(ahead - 145f, 0f, 275f);
                    lanceTravel = remaining * 2f;
                    NPC.netUpdate = true;
                }
            }

            NPC.direction = lanceFacing;
            NPC.spriteDirection = lanceFacing;
            LancePose pose = CurrentLance;
            if (authority)
            {
                if (AttackTimer == 1)
                {
                    int hit = State == AttackState.LanceThrust ? 200 : 240;
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, Vector2.Zero,
                        ModContent.ProjectileType<GigasLanceHitbox>(), ScaleDamage(hit), 4f, Main.myPlayer, NPC.whoAmI);
                }

                if (State == AttackState.LanceThrust && !secondThrust && pose.RecoveryTick == 0)
                {
                    float ahead = (player.Center.X - NPC.Center.X) * lanceFacing;
                    float rise = Math.Abs(player.Bottom.Y - NPC.Bottom.Y);
                    if (player.active && !player.dead && ahead >= 42f && ahead <= 225f && rise <= 6f
                        && Collision.CanHitLine(NPC.Center, 1, 1, player.Center, 1, 1))
                    {
                        secondThrust = true;
                        NPC.netUpdate = true;
                    }
                }

                if (pose.Remaining <= 0)
                {
                    NPC.velocity.X = 0f;
                    EndAttack(26);
                    return;
                }
            }

            global.AttackCommitted = pose.RecoveryTick <= 0;
            NPC.velocity.X = lanceFacing * pose.Advance;
            if (leap && AttackTimer > 36 && AttackTimer <= 72)
            {
                // A 36-tick hop peaks at 81px. Subtract gravity because Terraria applies it after AI.
                float elapsed = AttackTimer - 36f;
                NPC.velocity.Y = (elapsed - 18.5f) * 0.5f - NPC.gravity;
            }

            if (State == AttackState.SpearSlam && pose.RecoveryTick == 0)
            {
                Vector2 impact = NPC.Bottom + pose.Tip;
                if (authority)
                {
                    Vector2 center = impact - Vector2.UnitY * (GigasSunPillar.PillarHeight * 0.5f);
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), center, Vector2.Zero,
                        ModContent.ProjectileType<GigasSunPillar>(), 0, 0f, Main.myPlayer, 0f, 0f, 1f);
                }
                if (!Main.dedServ)
                {
                    UsefulFunctions.ScreenShake(impact, 6f, 14);
                    SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.65f, Pitch = 0.18f }, impact);
                }
            }

            if (Main.dedServ || pose.Remaining <= 0)
            {
                return;
            }

            Vector2 tip = NPC.Bottom + pose.Tip;
            if (AttackTimer == 1 || pose.StrikeTick == -22)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.55f, Pitch = 0.3f }, tip);
            }
            if (pose.StrikeTick == 1)
            {
                SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.9f, Pitch = -0.35f }, NPC.Center);
            }

            // Converge on the silver point, then sample its swept path at most six pixels apart.
            Vector2 step = Vector2.Zero;
            int count = pose.StrikeTick < -22 ? 2 : 4;
            if (pose.Live)
            {
                LancePose previous = new LancePose(State, AttackTimer - 1, lanceFacing, secondThrust, lanceAim, lanceTravel);
                step = pose.Tip - previous.Tip + NPC.position - NPC.oldPosition;
                int samples = (int)MathF.Ceiling(step.Length() / 6f);
                count = Math.Clamp(samples, 3, 20);
            }
            if (pose.RecoveryTick <= 0)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 offset = Main.rand.NextVector2Circular(24f, 24f);
                    Vector2 velocity = -offset * 0.16f;
                    if (pose.Live)
                    {
                        offset = -step * (i / (float)count);
                        velocity = Main.rand.NextVector2Circular(1.4f, 1.4f);
                    }
                    Dust flame = Dust.NewDustPerfect(tip + offset, DustID.GoldFlame, velocity, 45, default, 1.14f);
                    flame.noGravity = true;
                }
                Dust glint = Dust.NewDustPerfect(tip, DustID.AncientLight, Main.rand.NextVector2Circular(2f, 2f),
                    10, Color.LightGoldenrodYellow, 0.82f);
                glint.noGravity = true;
                Lighting.AddLight(tip, 0.9f, 0.65f, 0.2f);
            }

            if (pose.StrikeTick == -22 || pose.StrikeTick == 1 || pose.RecoveryTick == 0)
            {
                int burst = pose.RecoveryTick == 0 ? 26 : 14;
                for (int i = 0; i < burst; i++)
                {
                    Vector2 direction = Main.rand.NextVector2Unit();
                    Dust fire = Dust.NewDustPerfect(tip, DustID.GoldFlame, direction * Main.rand.NextFloat(2f, 5f), 45, default, 1.25f);
                    fire.noGravity = true;
                    if (i % 2 == 0)
                    {
                        Dust spark = Dust.NewDustPerfect(tip, DustID.AncientLight, direction * 7f, 10, Color.LightYellow, 0.8f);
                        spark.noGravity = true;
                    }
                    if (i % 3 == 0)
                    {
                        Dust haze = Dust.NewDustPerfect(tip, DustID.Smoke, direction * 1.2f, 150, Color.Goldenrod, 0.68f);
                        haze.fadeIn = 1.45f;
                        haze.noLight = true;
                        haze.noGravity = true;
                    }
                }
            }
        }

        void RunSolarSlabs(tsorcRevampGlobalNPC global, Player player)
        {
            global.AttackCommitted = true;
            NPC.velocity.X *= 0.8f;
            if (AttackTimer == 8 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Projectile.NewProjectile(NPC.GetSource_FromThis(), player.Center, Vector2.Zero,
                    ModContent.ProjectileType<GigasLightHand>(), SolarSlabsDamage, 6f, Main.myPlayer);
            }
            if (AttackTimer >= SolarSlabsCastTicks && Main.netMode != NetmodeID.MultiplayerClient)
            {
                EndAttack(330);
            }
        }

        ///<summary>Hydra-style distance ward, independent of the attack state. Hydra begins at 500px;
        ///Gigas begins at 600px and drops only after the player returns inside 540px, preventing flicker
        ///at the threshold while any normal attack is free to run.</summary>
        void UpdateHolyShieldAbility(Player player)
        {
            if (player?.active != true || player.dead)
            {
                HolyShieldActive = false;
                HolyShieldVisualProgress = Math.Max(0f, HolyShieldVisualProgress - 0.12f);
                return;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                float distance = NPC.Distance(player.Center);
                bool shouldActivate = HolyShieldActive ? distance > 540f : distance > 600f;
                if (HolyShieldActive != shouldActivate)
                {
                    HolyShieldActive = shouldActivate;
                    NPC.netUpdate = true;
                    if (shouldActivate && Main.netMode != NetmodeID.Server)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.72f, Pitch = 0.18f }, NPC.Center);
                    }
                }
            }

            HolyShieldVisualProgress = HolyShieldActive
                ? Math.Min(1f, HolyShieldVisualProgress + 1f / 45f)
                : Math.Max(0f, HolyShieldVisualProgress - 0.08f);

            if (HolyShieldVisualProgress > 0f && Main.rand.NextBool(2))
            {
                Vector2 pos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                Dust mote = Dust.NewDustPerfect(pos, DustID.GoldCoin, new Vector2(0f, -Main.rand.NextFloat(0.5f, 1.6f)),
                    60, default, Main.rand.NextFloat(0.55f, 0.9f));
                mote.noGravity = true;
            }
            if (HolyShieldVisualProgress > 0f)
            {
                Lighting.AddLight(NPC.Center, 0.8f * HolyShieldVisualProgress, 0.66f * HolyShieldVisualProgress,
                    0.2f * HolyShieldVisualProgress);
            }
            if (HolyShieldActive && Main.netMode != NetmodeID.MultiplayerClient)
            {
                AbsorbShieldProjectiles(player);
            }
        }

        void AbsorbShieldProjectiles(Player player)
        {
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile incoming = Main.projectile[i];
                if (!incoming.active || !incoming.friendly || incoming.hostile || incoming.damage <= 0
                    || !incoming.Hitbox.Intersects(NPC.Hitbox))
                {
                    continue;
                }

                Vector2 impact = incoming.Center;
                Projectile.NewProjectile(NPC.GetSource_FromAI(), impact, Vector2.Zero,
                    ModContent.ProjectileType<GigasHolyShieldVortex>(), 0, 0f, Main.myPlayer, -1f, 0f);

                if (TryFindShieldVortexPosition(player, impact, out Vector2 output))
                {
                    int damage = EnemyDamage.Projectile(150);
                    // Keep the real player projectile alive but frozen and hidden in the output
                    // vortex. At release it is converted exactly as Hydra's shield does, preserving
                    // the original projectile type/visual while making it hostile and wall-piercing.
                    float returnSpeed = Math.Max(incoming.velocity.Length(), 14f);
                    incoming.friendly = false;
                    incoming.hostile = false;
                    incoming.hide = true;
                    incoming.tileCollide = false;
                    incoming.velocity = Vector2.Zero;
                    incoming.damage = damage;
                    incoming.penetrate = 1;
                    incoming.maxPenetrate = 1;
                    var global = incoming.GetGlobalProjectile<tsorcGlobalProjectile>();
                    global.IsReflectedRiposte = true;
                    global.ReflectedDamage = damage;
                    // The output begins 400px behind the player; retain ample post-telegraph life
                    // for even a slow reflected projectile to reach its target through terrain.
                    incoming.timeLeft = Math.Max(incoming.timeLeft, 180);
                    incoming.netUpdate = true;

                    Projectile outputVortex = Projectile.NewProjectileDirect(NPC.GetSource_FromAI(), output, Vector2.Zero,
                        ModContent.ProjectileType<GigasHolyShieldVortex>(), 0, 0f, player.whoAmI, incoming.whoAmI,
                        GigasHolyShieldVortex.OutputMode);
                    outputVortex.localAI[1] = returnSpeed;
                    outputVortex.netUpdate = true;
                }
                else
                {
                    incoming.Kill();
                }
            }
        }

        bool TryFindShieldVortexPosition(Player player, Vector2 impact, out Vector2 position)
        {
            int facing = player.direction == 0 ? NPC.direction : player.direction;
            Vector2 behindPlayer = player.Center - new Vector2(facing * 400f, 0f);
            float heightT = MathHelper.Clamp((impact.Y - NPC.Top.Y) / NPC.height, 0f, 1f);
            float desiredY = behindPlayer.Y + MathHelper.Lerp(-90f, 90f, heightT);
            float bestScore = float.MaxValue;
            position = Vector2.Zero;

            // Eight staggered slots fill a 60px-spaced 200x100px envelope. A new portal is only
            // allowed into a vacant slot, so rapid-fire weapons never make unreadable stacked vortices.
            float[] verticalSlots = { -90f, -30f, 30f, 90f };
            float[] lateralSlots = { -30f, 30f };
            int vortexType = ModContent.ProjectileType<GigasHolyShieldVortex>();
            foreach (float yOffset in verticalSlots)
            {
                foreach (float xOffset in lateralSlots)
                {
                    Vector2 candidate = behindPlayer + new Vector2(xOffset, yOffset);
                    bool occupied = false;
                    for (int i = 0; i < Main.maxProjectiles; i++)
                    {
                        Projectile portal = Main.projectile[i];
                        if (portal.active && portal.type == vortexType && portal.owner == player.whoAmI
                            && portal.ai[1] == GigasHolyShieldVortex.OutputMode
                            && Vector2.DistanceSquared(portal.Center, candidate) < 54f * 54f)
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (!occupied)
                    {
                        float score = Math.Abs(candidate.Y - desiredY) + Math.Abs(xOffset) * 0.1f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            position = candidate;
                        }
                    }
                }
            }
            return bestScore < float.MaxValue;
        }

        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            if (HolyShieldActive && projectile.friendly && !projectile.hostile)
            {
                return false;
            }
            return base.CanBeHitByProjectile(projectile);
        }

        void SpawnHeavenlySpearWave(Player player, int count, float halfWidth, float apexHeight,
            int hoverTicks, int hoverStep, int lengthTier)
        {
            for (int i = 0; i < count; i++)
            {
                float fraction = count == 1 ? 0.5f : i / (float)(count - 1);
                float x = MathHelper.Lerp(-halfWidth, halfWidth, fraction);
                // A shallow arch keeps the long outer spears inside a readable shared canopy.
                float y = -apexHeight + Math.Abs(fraction - 0.5f) * 80f;
                Vector2 pos = player.Center + new Vector2(x, y);
                for (int tries = 0; tries < 14 && IsSolidAt(pos); tries++)
                {
                    pos.Y += 16f;
                }
                if (IsSolidAt(pos))
                {
                    continue;
                }
                Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, Vector2.Zero,
                    ModContent.ProjectileType<GigasHeavenlySpear>(), SpearDamage, 3f, Main.myPlayer,
                    hoverTicks + i * hoverStep, lengthTier, GigasHeavenlySpear.AimAtPlayerMode);
            }
        }

        // Flank pincer burst: 3 spears on the left and 3 on the right at 20 tiles out (~21t flight
        // plus 38-50t hover telegraph), launching in 3 staggered pairs aimed at the player.
        void SpawnHeavenlySpearFlankBurst(Player player)
        {
            float[] verticalOffsets = { -88f, -8f, 72f };
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < verticalOffsets.Length; row++)
                {
                    Vector2 pos = player.Center + new Vector2(side * 320f, verticalOffsets[row]);

                    // Pull inward from solid walls up to 8 tiles while preserving >= 192px clearance.
                    for (int tries = 0; tries < 8 && IsSolidAt(pos); tries++)
                    {
                        pos.X -= side * 16f;
                    }

                    for (int tries = 0; tries < 4 && IsSolidAt(pos); tries++)
                    {
                        pos.Y -= 16f;
                    }

                    if (IsSolidAt(pos))
                    {
                        continue;
                    }

                    int hoverTicks = 38 + row * 6;
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, Vector2.Zero,
                        ModContent.ProjectileType<GigasHeavenlySpear>(), SpearDamage, 3f, Main.myPlayer,
                        hoverTicks, 2f, GigasHeavenlySpear.AimAtPlayerMode);
                }
            }
        }

        // Straight-down curtain: 10 spears in a horizontal line spaced 3 tiles (48px) apart, firing
        // vertically downward. Alternating waves shift by half a tile-step (24px) so standing still
        // in one gap does not dodge all three waves automatically.
        void SpawnHeavenlySpearCurtainWave(Player player, int waveIndex, int lengthTier)
        {
            const int spearCount = 10;
            const float tileSpacing = 48f;
            float shiftX = waveIndex % 2 == 1 ? tileSpacing * 0.5f : 0f;

            for (int i = 0; i < spearCount; i++)
            {
                float x = (i - (spearCount - 1) * 0.5f) * tileSpacing + shiftX;
                Vector2 pos = player.Center + new Vector2(x, -340f);
                for (int tries = 0; tries < 14 && IsSolidAt(pos); tries++)
                {
                    pos.Y += 16f;
                }

                if (IsSolidAt(pos))
                {
                    continue;
                }

                Projectile.NewProjectile(NPC.GetSource_FromThis(), pos, Vector2.Zero,
                    ModContent.ProjectileType<GigasHeavenlySpear>(), SpearDamage, 3f, Main.myPlayer,
                    42f, lengthTier, GigasHeavenlySpear.StraightDownMode);
            }
        }

        #endregion

        #region Presence: enrage, footsteps, anti-camping, aura

        ///<summary>Enrage below 20% health: the sky opens — comets of light rain near the player for the
        ///rest of the fight, layered under whatever else it's doing. Pressure, not bullet hell.</summary>
        void SunfallTick(Player player)
        {
            if (NPC.life > NPC.lifeMax / 5)
            {
                return;
            }
            if (!SunfallActive)
            {
                SunfallActive = true;
                SoundEngine.PlaySound(SoundID.Thunder with { Volume = 0.7f, Pitch = -0.3f }, NPC.Center);
                for (int i = 0; i < 30; i++)
                {
                    Vector2 pos = NPC.position - new Vector2(0f, 40f) + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(40f));
                    int dust = Dust.NewDust(pos, 4, 4, DustID.GoldCoin, 0f, -3f, 0, default, 1.3f);
                    Main.dust[dust].noGravity = true;
                }
                NPC.netUpdate = true;
            }
            SunfallTimer++;
            if (SunfallTimer >= 25)
            {
                SunfallTimer = 0;
                if (Main.netMode != NetmodeID.MultiplayerClient && !player.dead && player.active)
                {
                    Vector2 spawn = player.Center + new Vector2(Main.rand.NextFloat(-320f, 320f), -560f - Main.rand.NextFloat(120f));
                    if (spawn.Y < 100f)
                    {
                        spawn.Y = 100f;
                    }
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), spawn, new Vector2(Main.rand.NextFloat(-1f, 1f), 8f),
                        ModContent.ProjectileType<GigasSunfallComet>(), CometDamage, 2f, Main.myPlayer);
                }
            }
        }

        // Measured from the upper-left of each 176x170 source frame. Carry the lance
        // under the knuckles of the baked hand, or in the free hand during a spell.
        internal static readonly Vector2[] WalkGrip =
        {
            new(86, 113), new(129, 112), new(98, 115), new(88, 114),
            new(78, 111), new(70, 109), new(64, 107), new(64, 107),
            new(72, 111), new(82, 113), new(93, 116), new(100, 116),
            new(110, 117), new(118, 119), new(121, 119), new(114, 118)
        };

        internal static readonly Vector2[] JumpGrip =
        {
            new(86, 113), new(93, 116), new(103, 118), new(114, 117),
            new(121, 116), new(126, 114), new(129, 112), new(131, 112),
            new(126, 111), new(123, 114), new(116, 116), new(107, 118),
            new(97, 115), new(91, 114), new(86, 113)
        };

        ///<summary>If the player perches on a ledge out of reach for ~4s, answer with the telegraphed
        ///super-jump (LedgeLeap) instead of pacing below forever.</summary>
        void LedgeCampCheck(Player player)
        {
            bool camping = !player.dead && player.active
                && player.Bottom.Y < NPC.position.Y - 6 * 16f
                && Math.Abs(player.Center.X - NPC.Center.X) < 480f
                && NPC.velocity.Y == 0f;
            if (camping)
            {
                LedgeCampTimer++;
            }
            else if (LedgeCampTimer > 0)
            {
                LedgeCampTimer -= 2;
            }
            if (LedgeCampTimer > 240 && Main.netMode != NetmodeID.MultiplayerClient && AttackCooldown <= 60)
            {
                LedgeCampTimer = 0;
                StartAttack(AttackState.LedgeLeap);
            }
        }

        ///<summary>The chest-light ramp: brighter as it nears death, with a sharp pulse in the opening
        ///frames of every telegraph — the universal "an attack is coming" read.</summary>
        void UpdateAura()
        {
            if (Main.dedServ)
            {
                return;
            }

            float intensity = 0.35f + 0.65f * (1f - NPC.life / (float)NPC.lifeMax);
            if (State != AttackState.None && AttackTimer < 20)
            {
                intensity += 0.6f;
            }
            Lighting.AddLight(NPC.Center, intensity, intensity * 0.85f, intensity * 0.35f);
            if (State != AttackState.None && Main.rand.NextBool(3))
            {
                int dust = Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.GoldCoin, 0f, -1f, 0, default, 0.9f);
                Main.dust[dust].noGravity = true;
                Main.dust[dust].velocity *= 0.3f;
            }
        }

        #endregion

        #region Helpers

        // A* intentionally keeps its calibrated jumps conservative (the shared table tops out at ten tiles).
        // Gigas is the exception: it may leap an entire building, but only after proving that its actual full
        // rectangle can follow the arc and end on a flat four-tile landing. This stays navigation-only: no
        // hitbox, attack state, or VFX is attached to it.
        bool UpdateTerrainLeap(Player player)
        {
            if (TerrainLeapCooldown > 0)
            {
                TerrainLeapCooldown--;
            }
            if (TerrainLeapTicks <= 0)
            {
                return false;
            }

            TerrainLeapTicks--;
            NPC.velocity.X = TerrainLeapVelocityX;
            int direction = Math.Sign(TerrainLeapVelocityX);
            NPC.direction = direction;
            NPC.spriteDirection = direction;

            //The collision frame comes back with zero vertical velocity after Terraria resolves the landing.
            if ((NPC.collideY && NPC.velocity.Y >= 0f) || (NPC.velocity.Y == 0f && TerrainLeapTicks < 100))
            {
                LogTerrainLeap("landed", $"x={NPC.Center.X / 16f:F1} target={TerrainLeapLandingX / 16f:F1}");
                TerrainLeapTicks = 0;
                TerrainLeapCooldown = 90;
                NPC.netUpdate = true;
                return false;
            }
            if (TerrainLeapTicks <= 0)
            {
                LogTerrainLeap("timeout", $"x={NPC.Center.X / 16f:F1} target={TerrainLeapLandingX / 16f:F1}");
                TerrainLeapCooldown = 120;
                NPC.netUpdate = true;
                return false;
            }
            return true;
        }

        bool TryStartTerrainLeap(Player player)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || TerrainLeapCooldown > 0 || NPC.velocity.Y != 0f
                || !player.active || player.dead)
            {
                return false;
            }

            float horizontalDistance = player.Center.X - NPC.Center.X;
            if (Math.Abs(horizontalDistance) < 240f || Math.Abs(horizontalDistance) > 1120f)
            {
                return false;
            }

            //Do not replace ordinary walking just because a wall happens to be in the way. This specifically
            //answers a collision at the body's leading edge, or a substantial solid structure between combatants.
            bool blocked = NPC.collideX || !Collision.CanHitLine(NPC.position, NPC.width, NPC.height, player.position, player.width, player.height);
            if (!blocked)
            {
                return false;
            }

            int direction = Math.Sign(horizontalDistance);
            if (!TryFindTerrainLeapLanding(player, direction, out Vector2 landingPosition, out float flightTime, out float launchVelocityY))
            {
                TerrainLeapCooldown = 45;
                LogTerrainLeap("rejected", "blocked but no clear full-body arc / flat landing");
                return false;
            }

            TerrainLeapVelocityX = (landingPosition.X - NPC.position.X) / flightTime;
            TerrainLeapLandingX = landingPosition.X + NPC.width * 0.5f;
            TerrainLeapTicks = (int)Math.Ceiling(flightTime + 24f);
            TerrainLeapCooldown = 0;
            NPC.velocity.Y = launchVelocityY;
            NPC.velocity.X = TerrainLeapVelocityX;
            NPC.direction = direction;
            NPC.spriteDirection = direction;
            NPC.netUpdate = true;
            LogTerrainLeap("launch", $"from=({NPC.Center.X / 16f:F1},{NPC.Bottom.Y / 16f:F1}) to=({TerrainLeapLandingX / 16f:F1},{(landingPosition.Y + NPC.height) / 16f:F1}) t={flightTime:F0} vel=({TerrainLeapVelocityX:F2},{launchVelocityY:F2})");
            return true;
        }

        bool TryFindTerrainLeapLanding(Player player, int direction, out Vector2 landingPosition, out float flightTime, out float launchVelocityY)
        {
            landingPosition = Vector2.Zero;
            flightTime = 0f;
            launchVelocityY = 0f;

            //Search near the player, beginning on the side closest to Gigas. It makes the move read as a chase
            //instead of an unfair overshoot, while the existing two-tile support rule keeps the giant off
            //the one-tile roof edges that make its large body look as though it is floating.
            int playerTileX = (int)(player.Center.X / 16f);
            const int footprintWidth = 2;
            float searchStartY = player.Bottom.Y - 20f * 16f;
            for (int offset = 0; offset <= 16; offset++)
            {
                int signedOffset = offset == 0 ? 0 : -direction * offset;
                int landingTileX = playerTileX + signedOffset;
                float groundY = FindGroundY(new Vector2(landingTileX * 16f + 8f, searchStartY), 48);
                if (groundY <= 0f || !UsefulFunctions.IsFootprintSupported(landingTileX, (int)(groundY / 16f), footprintWidth))
                {
                    continue;
                }

                Vector2 candidate = new Vector2(landingTileX * 16f + 8f - NPC.width * 0.5f, groundY - NPC.height);
                float dx = candidate.X - NPC.position.X;
                if (Math.Sign(dx) != direction || Math.Abs(dx) < 192f || Math.Abs(dx) > 1120f
                    || Collision.SolidCollision(candidate, NPC.width, NPC.height))
                {
                    continue;
                }

                //A high, slow arc clears the igloo-sized structures the generic jump table intentionally does
                //not cover. Its height is still physically simulated against the Gigas body before acceptance.
                float time = MathHelper.Clamp(Math.Abs(dx) / 10f, 82f, 110f);
                float gravity = NPC.gravity > 0f ? NPC.gravity : 0.3f;
                float velocityY = (candidate.Y - NPC.position.Y - gravity * time * (time - 1f) * 0.5f) / time;
                float velocityX = dx / time;
                if (velocityY < -18f || velocityY > -10f || Math.Abs(velocityX) > 12f)
                {
                    continue;
                }
                if (HasTerrainLeapClearance(candidate, velocityX, velocityY, gravity, (int)Math.Ceiling(time)))
                {
                    landingPosition = candidate;
                    flightTime = time;
                    launchVelocityY = velocityY;
                    return true;
                }
            }
            return false;
        }

        bool HasTerrainLeapClearance(Vector2 landingPosition, float velocityX, float velocityY, float gravity, int flightTicks)
        {
            Vector2 simulatedPosition = NPC.position;
            Vector2 simulatedVelocity = new Vector2(velocityX, velocityY);
            for (int tick = 0; tick < flightTicks; tick++)
            {
                simulatedPosition += simulatedVelocity;
                simulatedVelocity.Y += gravity;
                //The intended final rectangle rests exactly above its supporting tiles; test the approach through
                //the previous frame, then test the final landing rectangle separately to avoid rejecting its floor.
                if (tick < flightTicks - 1 && Collision.SolidCollision(simulatedPosition, NPC.width, NPC.height))
                {
                    return false;
                }
            }
            return Vector2.DistanceSquared(simulatedPosition, landingPosition) < 20f * 20f
                && !Collision.SolidCollision(landingPosition, NPC.width, NPC.height);
        }

        void LogTerrainLeap(string action, string detail)
        {
            if (!ModContent.GetInstance<tsorcRevampVisualConfig>().EnemyDebug || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            try
            {
                string directory = Main.SavePath + Path.DirectorySeparatorChar + "Logs";
                Directory.CreateDirectory(directory);
                string line = $"[{DateTime.Now:HH:mm:ss}] {NPC.TypeName}#{NPC.whoAmI} [gigas-leap] {action} {detail}";
                File.AppendAllText(directory + Path.DirectorySeparatorChar + "tsorcRevamp-smartfighter4.log", line + Environment.NewLine);
            }
            catch { }
        }

        // Navigation rejects narrow landing surfaces, but collision can still leave Gigas physically
        // balanced on one after a jump. Do not make it ghost through tiles: its existing bounded
        // ground-sink owns normal slopes. Instead hop toward the nearest genuine three-tile flat
        // landing, so a one-tile perch is always temporary and never reads as floating.
        bool RecoverFromNarrowPerch(tsorcRevampGlobalNPC g, Player player)
        {
            if (NPC.velocity.Y != 0f)
            {
                return false;
            }
            int supportX = (int)(NPC.Center.X / 16f);
            int supportY = (int)((NPC.Bottom.Y + 4f) / 16f);
            if (UsefulFunctions.IsFootprintSupported(supportX, supportY, 2))
            {
                return false;
            }

            int playerDirection = player.active && !player.dead ? Math.Sign(player.Center.X - NPC.Center.X) : NPC.direction;
            if (playerDirection == 0)
            {
                playerDirection = NPC.direction == 0 ? 1 : NPC.direction;
            }

            int direction = FindNearestFlatLandingDirection(supportX, supportY, playerDirection);
            NPC.velocity.Y = -g.MaxJumpPower * 0.85f;
            NPC.velocity.X = direction * g.MaxJumpBoost * 0.75f;
            NPC.direction = direction;
            NPC.spriteDirection = direction;
            NPC.netUpdate = true;
            return true;
        }

        int FindNearestFlatLandingDirection(int supportX, int supportY, int preferredDirection)
        {
            // Search the preferred side first, then the other side. A landing may be up to three
            // tiles lower, but every accepted candidate is still a fully flat two-tile footprint.
            for (int pass = 0; pass < 2; pass++)
            {
                int direction = pass == 0 ? preferredDirection : -preferredDirection;
                for (int distance = 3; distance <= 10; distance++)
                {
                    for (int stepDown = 0; stepDown <= 3; stepDown++)
                    {
                        if (UsefulFunctions.IsFootprintSupported(supportX + direction * distance, supportY + stepDown, 2))
                        {
                            return direction;
                        }
                    }
                }
            }
            return preferredDirection;
        }

        ///<summary>World Y of the first solid tile top under the point (scanning down), or -1 if none in range.</summary>
        static float FindGroundY(Vector2 worldPos, int maxTilesDown)
        {
            int tx = (int)(worldPos.X / 16f);
            int ty = (int)(worldPos.Y / 16f);
            if (tx < 5 || tx > Main.maxTilesX - 5)
            {
                return -1f;
            }
            for (int d = 0; d <= maxTilesDown; d++)
            {
                int y = ty + d;
                if (y >= Main.maxTilesY - 5)
                {
                    break;
                }
                Tile tile = Main.tile[tx, y];
                if (tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType])
                {
                    return y * 16f;
                }
            }
            return -1f;
        }

        static bool IsSolidAt(Vector2 worldPos)
        {
            int tx = (int)(worldPos.X / 16f);
            int ty = (int)(worldPos.Y / 16f);
            if (tx < 5 || tx > Main.maxTilesX - 5 || ty < 5 || ty > Main.maxTilesY - 5)
            {
                return true;
            }
            Tile tile = Main.tile[tx, ty];
            return tile.HasTile && !tile.IsActuated && Main.tileSolid[tile.TileType];
        }

        #endregion

        ///<summary>Golden afterimage trail during the slam dive (and any other high-speed moment, e.g. the
        ///HeavyBeast charge) — same oldPos technique as Leonhard's dash.</summary>
        public override Color? GetAlpha(Color drawColor)
        {
            return HolyShieldVisualProgress > 0f
                ? Color.Lerp(drawColor, new Color(255, 218, 112), HolyShieldVisualProgress * 0.56f)
                : null;
        }

        // Two planted strides use rows 2-8 and 9-15. A planted foot travels 6px
        // per frame, so both the footfalls and sprite follow displacement, even backing up.
        public override void FindFrame(int frameHeight)
        {
            jumpRow = -1;
            NPC.frame = new Rectangle(0, 0, 176, frameHeight);
            if (NPC.direction != 0)
            {
                NPC.spriteDirection = NPC.direction;
            }
            if (LanceInUse)
            {
                flightTicks = 0;
                ascentTicks = 0;
                return;
            }
            bool slam = State is AttackState.SunlightSlam or AttackState.LedgeLeap;

            if (slam && SlamPhase == 2)
            {
                jumpRow = 6 + AttackTimer * 2 / SlamApexTicks;
                jumpRow = Math.Min(jumpRow, 7);
                return;
            }

            if (slam && SlamPhase == 3)
            {
                jumpRow = 7;
                return;
            }

            if (slam && SlamPhase == 4)
            {
                flightTicks = 0;
                ascentTicks = 0;

                if (AttackTimer < 12)
                {
                    jumpRow = 12 + AttackTimer / 4;
                }

                return;
            }

            bool atApex = ascentTicks > 0 && flightTicks == ascentTicks && !NPC.collideY;
            bool airborne = NPC.velocity.Y != 0f || atApex || (slam && SlamPhase == 1);

            if (airborne)
            {
                if (flightTicks <= 0)
                {
                    flightTicks = 0;
                    ascentTicks = 0;
                }

                flightTicks++;

                if (flightTicks == 4 && Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }

                if (NPC.velocity.Y < 0f)
                {
                    ascentTicks = flightTicks;
                    float gravity = NPC.gravity > 0f ? NPC.gravity : 0.3f;
                    float ticksToApex = -NPC.velocity.Y / gravity;
                    float progress = (ascentTicks - 1) / (ascentTicks + ticksToApex);
                    jumpRow = (int)(6f * progress);
                }
                else if (slam)
                {
                    // Ballistic catch-up can coast past the physical apex before the hang.
                    jumpRow = 6;
                }
                else if (ascentTicks == 0 && flightTicks < 4)
                {
                    NPC.frame.Y = 0;
                }
                else
                {
                    int falling = flightTicks - ascentTicks - 1;
                    int duration = ascentTicks > 0 ? ascentTicks : 24;
                    jumpRow = 6 + Math.Clamp(falling * 6 / duration, 0, 5);
                }

                return;
            }

            if (flightTicks > 0)
            {
                flightTicks = flightTicks >= 6 ? -12 : 0;
                ascentTicks = 0;

                if (flightTicks < 0 && Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }
            }

            if (flightTicks < 0)
            {
                if (Math.Abs(NPC.velocity.X) > 0.5f || State != AttackState.None)
                {
                    flightTicks = 0;
                    return;
                }

                jumpRow = 12 + (flightTicks + 12) / 4;
                flightTicks++;
                return;
            }

            float movement = NPC.position.X - NPC.oldPosition.X;
            if (Math.Abs(movement) < 0.05f || Math.Abs(movement) > 16f)
            {
                return;
            }

            int previous = (int)(walkDistance / 42f);
            walkDistance += movement * NPC.spriteDirection;
            walkDistance = (walkDistance + 84f) % 84f;
            int row = 2 + (int)(walkDistance / 6f);
            NPC.frame.Y = row * frameHeight;
            if (!Main.dedServ && previous != (int)(walkDistance / 42f))
            {
                SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.5f, Pitch = -0.15f }, NPC.Bottom);
                UsefulFunctions.ScreenShake(NPC.Bottom, 1.5f, 8, 6f, 350f);
                for (int i = 0; i < 4; i++)
                {
                    int dust = Dust.NewDust(new Vector2(NPC.position.X, NPC.Bottom.Y - 6f), NPC.width, 6,
                        DustID.Smoke, NPC.velocity.X * 0.3f, -0.5f, 120, new Color(167, 132, 81), 0.9f);
                    Main.dust[dust].velocity *= 0.4f;
                }
            }
        }

        // Angles below forward. Each planted cast returns to the idle arm before the
        // next move. Mobile spear rain and the short pillar tell retain their walk.
        internal static float? CastArmAim(AttackState move, int tick)
        {
            const float rest = 65f;

            switch (move)
            {
                case AttackState.SolarBoulder:
                    int cycle = (Math.Max(1, tick) - 1) % BoulderInterval + 1;
                    if (cycle <= BoulderRelease)
                    {
                        return MathHelper.SmoothStep(rest, -90f, cycle / 24f);
                    }
                    if (cycle <= BoulderRelease + 6)
                    {
                        return MathHelper.SmoothStep(-90f, 3f, (cycle - BoulderRelease) / 6f);
                    }
                    return MathHelper.SmoothStep(3f, rest, (cycle - BoulderRelease - 6f) / 9f);

                case AttackState.HaloVolley:
                    if (tick <= 15)
                    {
                        return MathHelper.SmoothStep(rest, -9f, tick / 15f);
                    }

                    return MathHelper.SmoothStep(-9f, rest, (tick - 17f) / (HaloCastTicks - 17f));

                case AttackState.WrathOfGold:
                    if (tick <= WrathStaggerableTicks)
                    {
                        return MathHelper.SmoothStep(rest, -4f, tick / (float)WrathStaggerableTicks);
                    }

                    if (tick <= WrathTelegraphTicks)
                    {
                        return MathHelper.SmoothStep(-4f, 57f, (tick - WrathTelegraphTicks + 10f) / 10f);
                    }

                    return MathHelper.SmoothStep(57f, rest, (tick - WrathTelegraphTicks) / (float)WrathRecoveryTicks);

                default:
                    return null;
            }
        }

        static ReLogic.Content.Asset<Texture2D> jumpTexture, bodyTexture, armTexture, castTexture, discTexture, lanceTexture;

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            bool wielding = LanceInUse;
            lanceTexture ??= ModContent.Request<Texture2D>("tsorcRevamp/Content/Projectiles/Melee/Spears/GiantHolyLanceProj",
                ReLogic.Content.AssetRequestMode.ImmediateLoad);
            float? castAim = CastArmAim(State, AttackTimer);
            bool posing = wielding || (castAim.HasValue && jumpRow < 0);
            int facing = wielding ? lanceFacing : NPC.spriteDirection;
            bool flipped = facing > 0;
            SpriteEffects flip = flipped ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            Vector2 feet = NPC.Bottom - screenPos;
            Texture2D texture = TextureAssets.Npc[NPC.type].Value;
            Texture2D arm = null;
            Rectangle source = NPC.frame;
            Vector2 shoulder = Vector2.Zero;
            Vector2 pivot = ArmPivot;
            float rotation = 0f;
            LancePose pose = default;

            if (!wielding)
            {
                feet.Y += NPC.gfxOffY;
            }

            if (posing)
            {
                bodyTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Gigas)) + "_Body", ReLogic.Content.AssetRequestMode.ImmediateLoad);
                armTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Gigas)) + "_ArmStraight", ReLogic.Content.AssetRequestMode.ImmediateLoad);
                discTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Gigas)) + "_Pauldron", ReLogic.Content.AssetRequestMode.ImmediateLoad);
                texture = bodyTexture.Value;

                if (wielding)
                {
                    arm = armTexture.Value;
                    pose = CurrentLance;
                    source.Y = pose.Frame * source.Height;
                    shoulder = pose.Shoulder;
                    rotation = pose.ArmRotation;
                }
                else
                {
                    castTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Gigas)) + "_CastArm", ReLogic.Content.AssetRequestMode.ImmediateLoad);
                    arm = castTexture.Value;

                    // Idle shoulder centre (107,65), measured from the same bottom anchor.
                    source.Y = 0;
                    shoulder = new Vector2(-19f * facing, -97f);
                    rotation = facing * (MathHelper.ToRadians(castAim.Value) - RestAim);
                }

                if (flipped)
                {
                    pivot.X = arm.Width - pivot.X;
                }
            }
            else if (jumpRow >= 0)
            {
                jumpTexture ??= ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(Gigas)) + "_Jump", ReLogic.Content.AssetRequestMode.ImmediateLoad);
                texture = jumpTexture.Value;
                source.Y = jumpRow * source.Height;
            }

            Vector2 carry = WalkGrip[source.Y / source.Height];
            if (jumpRow >= 0 && !posing)
            {
                carry = JumpGrip[jumpRow];
            }
            else if (!wielding && posing)
            {
                carry = new Vector2(66f, 95f);
            }

            float visibility = 1f;
            if (State == AttackState.Retreat)
            {
                visibility = RetreatVisibility(AttackTimer);
            }

            // Apply a single pose to the gold shield, speed echoes and foreground.
            // The sun disc stays upright while the arm turns underneath it.
            void DrawPose(Vector2 anchor, Color tint, float scale, bool foreground)
            {
                spriteBatch.Draw(texture, anchor, source, tint, NPC.rotation, GroundAnchor, scale, flip, 0f);

                if (foreground && !wielding)
                {
                    Vector2 local = carry - GroundAnchor;
                    local.X *= -facing;
                    Vector2 grip = anchor + local.RotatedBy(NPC.rotation) * scale;
                    float originX = flipped ? 56f : 194f;
                    float angle = facing * MathHelper.ToRadians(25f) + NPC.rotation;
                    Color silver = Color.Lerp(tint, Color.White * visibility, 0.75f);
                    spriteBatch.Draw(lanceTexture.Value, grip, null, silver, angle,
                        new Vector2(originX, 194f), LancePose.Scale * scale, flip, 0f);
                    Rectangle knuckles = new Rectangle((int)carry.X - 6, source.Y + (int)carry.Y - 6, 12, 12);
                    spriteBatch.Draw(texture, grip, knuckles, tint, NPC.rotation, new Vector2(6f), scale, flip, 0f);
                }

                if (!posing)
                {
                    return;
                }

                if (foreground && wielding)
                {
                    Vector2 hand = anchor + pose.Hand * scale;
                    Color silver = Color.Lerp(tint, Color.White, 0.75f) * pose.Opacity;
                    spriteBatch.Draw(lanceTexture.Value, hand, null, silver, pose.Rotation, pose.Origin, LancePose.Scale * scale, flip, 0f);
                }

                Vector2 joint = anchor + shoulder * scale;
                spriteBatch.Draw(arm, joint, null, tint, rotation, pivot, scale, flip, 0f);
                spriteBatch.Draw(discTexture.Value, joint, null, tint, 0f, DiscPivot, scale, flip, 0f);
            }

            bool diving = (State == AttackState.SunlightSlam || State == AttackState.LedgeLeap) && SlamPhase == 3;
            bool trail = State != AttackState.Retreat && (diving || NPC.velocity.Length() > 8f);
            float intensity = HolyShieldVisualProgress;

            if (intensity > 0f)
            {
                Color halo = new Color(255, 187, 44, 0) * (0.12f + intensity * 0.18f);
                float haloScale = NPC.scale * (1f + intensity * 0.035f);
                Vector2 haloCenter = feet + new Vector2(0f, 77f * (haloScale - NPC.scale));

                for (int i = 0; i < 12; i++)
                {
                    Vector2 offset = new Vector2(18f * intensity, 0f).RotatedBy(MathHelper.TwoPi * i / 12f);
                    DrawPose(haloCenter + offset, halo, haloScale, false);
                }
            }

            if (trail || intensity > 0f)
            {
                for (int k = NPC.oldPos.Length - 1; k > 0; k -= 2)
                {
                    if (NPC.oldPos[k] == Vector2.Zero)
                    {
                        continue;
                    }

                    Vector2 echo = feet + (NPC.oldPos[k] - NPC.position);
                    float fade = (NPC.oldPos.Length - k) / (float)NPC.oldPos.Length;

                    if (trail)
                    {
                        DrawPose(echo, new Color(255, 210, 90, 0) * (fade * 0.6f), NPC.scale, false);
                    }

                    if (intensity > 0f)
                    {
                        DrawPose(echo, new Color(255, 179, 36, 0) * (fade * 0.25f * intensity), NPC.scale, false);
                    }
                }
            }

            Color foregroundTint = NPC.GetAlpha(drawColor);
            if (State == AttackState.Retreat)
            {
                foregroundTint = Color.Lerp(foregroundTint, Color.LightGoldenrodYellow, 1f - visibility) * visibility;
            }
            DrawPose(feet, foregroundTint, NPC.scale, true);

            if (State == AttackState.SolarBoulder && AttackTimer > 0)
            {
                int cycle = (AttackTimer - 1) % BoulderInterval + 1;
                if (cycle < BoulderRelease)
                {
                    float size = MathHelper.SmoothStep(0f, 1f, cycle / 30f);
                    Vector2 focus = NPC.Bottom + BoulderOffset(facing, castAim.Value);
                    GigasSolarBoulder.DrawBoulder(focus - screenPos, (cycle - BoulderRelease) * 0.06f, 0f, size);
                }
            }
            return false;
        }

        ///<summary>Death spectacle: light pours out of it before the gore flies.</summary>
        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life > 0 || Main.netMode == NetmodeID.Server)
            {
                return;
            }
            UsefulFunctions.ScreenShake(NPC.Center, 10f, 20);
            SoundEngine.PlaySound(SoundID.Thunder with { Volume = 0.5f, Pitch = 0.2f }, NPC.Center);
            for (int i = 0; i < 56; i++)
            {
                Vector2 pos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                int dust = Dust.NewDust(pos, 4, 4, DustID.GoldFlame, 0f, 0f, 60, default, Main.rand.NextFloat(1.05f, 1.65f));
                Main.dust[dust].noGravity = true;
                Main.dust[dust].velocity = new Vector2(Main.rand.NextFloat(-2f, 2f), Main.rand.NextFloat(-9f, -4f));
            }
            for (int i = 0; i < 12; i++)
            {
                int sparkle = Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.GoldCoin, 0f, -3f, 0, default, 1.2f);
                Main.dust[sparkle].noGravity = true;
            }
        }

		public override void OnKill()
		{
            //Register the first kill (server-side) so the guaranteed-tome rule flips to the 25% repeat rate
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                Terraria.ModLoader.Config.NPCDefinition definition = new(NPC.type);
                if (!tsorcRevampWorld.NewSlain.ContainsKey(definition))
                {
                    tsorcRevampWorld.NewSlain.Add(definition, 1);
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.WorldData);
                    }
                }
            }
			Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("GigasGore1").Type, 1.1f);
			Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("GigasGore2").Type, 1.1f);
			Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("GigasGore3").Type, 1.1f);
			Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("GigasGore2").Type, 1.1f);
			Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("GigasGore3").Type, 1.1f);
        }
    }
}
