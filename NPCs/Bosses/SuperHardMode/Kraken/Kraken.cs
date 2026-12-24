using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.ItemDropRules;
using Terraria.GameContent.NetModules;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Weapons.Melee.Shortswords;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Kraken
{
    [AutoloadBossHead]
    [LegacyName("WaterFiendKraken")]
    class Kraken : ModNPC, IStaggerable, IDebugAttackLabel, IContactDefenseTraits
    {
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 1;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
        }
        public override void SetDefaults()
        {
            NPC.width = 110;
            NPC.height = 170;
            DrawOffsetY = 0;
            ExpertDamage.Contact(NPC, trueContactDamage);
            NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerOwnsMovement = true; // floater: sinks in the water (PreAI) instead of the ground root
            NPC.defense = 35;
            NPC.aiStyle = -1;
            AnimationType = -1;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = null;
            NPC.lifeMax = 325000;
            NPC.timeLeft = 22500;
            NPC.friendly = false;
            NPC.noTileCollide = true;
            NPC.noGravity = true;
            NPC.knockBackResist = 0f;
            NPC.lavaImmune = true;
            NPC.boss = true;
            NPC.value = 600000;
            NPC.rarity = 34;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.Kraken.DespawnHandler"), Color.DeepSkyBlue, 180);
            InitializeMoves();
        }


        // Real Expert damage per hit, before defense.
        const int hypnoticDisruptorDamage = 140;
        const int cursedFlamesDamage = 160;
        const int geyserDamage = 120;
        const int plasmaOrbDamage = 260;
        const int trueContactDamage = 120;
        const int chargeContactDamage = 200;

        private const string ArrivalScene = "Kraken.Arrival";
        private const int ArrivalTicks = 180;
        private const int LastBreathTicks = 360;
        private const int BreathReleaseTick = 104;
        private const int ShotFrame = 40;
        private const int WaveInterval = 40;
        private const int BarrageOpenFrame = 50;
        private const int BarrageClosedFrame = 104;
        private const int ChargeTellStart = 500;
        private const int ChargeLaunch = 600;

        private enum Phase : byte
        {
            Spawning,
            Arrival,
            Fighting,
            LastBreath
        }

        private enum Pose : byte
        {
            Hover,
            Charge,
            AquaWave,
            Stagger,
            Organisms,
            Disrupters,
            Plasma,
            Barrage,
            Arrival,
            LastBreath,
            BarrageLoop
        }

        private Phase phase;
        private int phaseTick;
        private int waveShotIn = -1;
        private int arrivalPoseTick = -1;
        private int recoveryTick = -1;
        private Pose releasedCast;
        private bool deathComplete;

        public string DebugAttackLabel
        {
            get
            {
                if (phase != Phase.Fighting)
                {
                    return phase.ToString();
                }
                if (BossStagger.IsStaggered(NPC))
                {
                    return "Stagger";
                }
                if (charging)
                {
                    return "Charge";
                }
                if (MoveIndex == KrakenAttackID.CursedFireSpam && ChargeTimer >= ChargeTellStart)
                {
                    return "Charge windup";
                }
                if (MoveIndex == KrakenAttackID.CursedFireSpam && projectileTimer >= -ShotFrame)
                {
                    return VolleyPose(projectileType, false).ToString();
                }
                return CurrentMove.Name;
            }
        }

        public AttackDefenseTraits ContactDefenseTraits
        {
            get
            {
                // Only the server-confirmed dash bypasses shields. The blue windup still deals normal contact.
                if (charging && phase == Phase.Fighting && !BossStagger.IsStaggered(NPC))
                {
                    return AttackDefenseTraits.BypassesActiveShield;
                }
                return AttackDefenseTraits.None;
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return phase == Phase.Fighting;
        }

        public void OnStagger(NPC npc)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || phase != Phase.Fighting)
            {
                return;
            }

            recoveryTick = -1;
            if (charging)
            {
                charging = false;
                ChargeTimer = 0;
                MoveCounter++;
                ExpertDamage.Contact(NPC, trueContactDamage);
            }
            else if (ChargeTimer >= ChargeTellStart)
            {
                ChargeTimer = 300;
            }
            if (projectileTimer >= 0)
            {
                projectileTimer = -60;
            }
            NPC.netUpdate = true;
        }

        public override bool PreAI()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (phase == Phase.LastBreath)
            {
                NPC.velocity = Vector2.Zero;
                NPC.life = 1;
                NPC.dontTakeDamage = true;
                phaseTick++;
                if (!Main.dedServ && phaseTick == BreathReleaseTick)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Pitch = -0.65f, Volume = 0.8f }, NPC.Center);
                }
                if (authority && phaseTick >= LastBreathTicks)
                {
                    deathComplete = true;
                    NPC.dontTakeDamage = false;
                    NPC.StrikeInstantKill();
                }
                return false;
            }

            if (phase == Phase.Fighting && BossStagger.IsStaggered(NPC))
            {
                BossStagger.FlyerReel(NPC, DustID.Water, 2f, 100f);
                return false;
            }

            if (authority)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
                if (despawnHandler.IsDespawning)
                {
                    if (phase == Phase.Arrival)
                    {
                        CutsceneSystem.Stop(ArrivalScene);
                    }
                    return false;
                }
            }
            if (!NPC.HasValidTarget)
            {
                return false;
            }

            if (phase == Phase.Spawning && authority)
            {
                // Only take the camera for a first, standalone encounter. A mass summon
                // can include this boss alongside other active fights.
                bool standalone = !CutsceneSystem.IsActive && !CutsceneSystem.HasSeen(ArrivalScene);
                foreach (NPC other in Main.ActiveNPCs)
                {
                    if (other.boss && other.whoAmI != NPC.whoAmI)
                    {
                        standalone = false;
                        break;
                    }
                }

                phase = Phase.Fighting;
                if (standalone && NPC.Distance(Target.Center) <= 2400f)
                {
                    CutsceneCast cast = new()
                    {
                        LeadPlayer = NPC.target,
                        AllowSkip = true,
                        CameraInTicks = 38
                    };
                    foreach (Player viewer in Main.ActivePlayers)
                    {
                        if (!viewer.dead && NPC.Distance(viewer.Center) <= 2400f)
                        {
                            cast.Players.Add(viewer.whoAmI);
                        }
                    }

                    phase = Phase.Arrival;
                    NPC.dontTakeDamage = true;
                    CutsceneSystem.Start(ArrivalScene, ArrivalTicks, CutsceneFocus.OnNpc(NPC.whoAmI), NPC.whoAmI, cast);
                    CutsceneSystem.SetZoom(1.35f, 75);
                }
                NPC.netUpdate = true;
            }

            if (phase == Phase.Arrival)
            {
                NPC.velocity = Vector2.Zero;
                phaseTick++;
                if (!Main.dedServ && phaseTick == 100)
                {
                    SoundEngine.PlaySound(SoundID.Roar with { Pitch = -0.55f, Volume = 0.7f }, NPC.Center);
                }
                bool ownScene = CutsceneSystem.IsActive && CutsceneSystem.SceneId == ArrivalScene;
                if (authority && (phaseTick >= ArrivalTicks || !ownScene || CutsceneSystem.SkipRequested))
                {
                    CutsceneSystem.Stop(ArrivalScene);
                    CutsceneSystem.MarkSeen(ArrivalScene);
                    phase = Phase.Fighting;
                    phaseTick = 0;
                    NPC.dontTakeDamage = false;
                    NPC.netUpdate = true;
                }
                return false;
            }

            return phase == Phase.Fighting;
        }

        public override bool CheckDead()
        {
            if (deathComplete)
            {
                return true;
            }

            NPC.life = 1;
            NPC.dontTakeDamage = true;
            if (phase != Phase.LastBreath && Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (phase == Phase.Arrival)
                {
                    CutsceneSystem.Stop(ArrivalScene);
                }
                phase = Phase.LastBreath;
                phaseTick = 0;
                charging = false;
                NPC.velocity = Vector2.Zero;
                ExpertDamage.Contact(NPC, 0);
                NPC.netUpdate = true;

                // Projectile.owner is a player slot. Use the recorded NPC source,
                // inherited by the geysers' jets, to leave unrelated attacks alone.
                foreach (Projectile shot in Main.ActiveProjectiles)
                {
                    if (!shot.hostile)
                    {
                        continue;
                    }
                    var source = shot.GetGlobalProjectile<tsorcGlobalProjectile>();
                    if (source.SourceNPCIndex == NPC.whoAmI && source.SourceNPCType == Type)
                    {
                        shot.Kill();
                    }
                }
            }
            return false;
        }

        public override void AI()
        {
            phaseTick++;
            if (recoveryTick >= 0)
            {
                recoveryTick++;
                int endFrame = 90;
                if (releasedCast == Pose.Barrage)
                {
                    endFrame = BarrageClosedFrame;
                }
                if (recoveryTick >= endFrame)
                {
                    recoveryTick = -1;
                }
            }
            if (!Main.dedServ)
            {
                Lighting.AddLight(NPC.Center, 0.22f, 0.16f, 0.35f);
            }

            CurrentMove.Move();
        }

        private KrakenMove CurrentMove => MoveList[MoveIndex];
        private List<KrakenMove> MoveList;
        public int MoveIndex
        {
            get => (int)NPC.ai[0];
            set => NPC.ai[0] = value;
        }

        public int MoveCounter
        {
            get => (int)NPC.ai[1];
            set => NPC.ai[1] = value;
        }

        public Player Target => Main.player[NPC.target];
        private int MoveTimer;
        private NPCDespawnHandler despawnHandler;

        private Vector2 chargeVelocity;
        private int ChargeTimer;
        private int projectileTimer = -120;
        private int projectileType;
        private bool charging;

        private void CursedFireSpam()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            ChargeTimer++;
            if (ChargeTimer == ChargeTellStart && authority)
            {
                NPC.netUpdate = true;
            }
            if (ChargeTimer == ChargeLaunch && authority)
            {
                chargeVelocity = UsefulFunctions.Aim(NPC.Center, Target.Center, 19);
                charging = true;
                ExpertDamage.Contact(NPC, chargeContactDamage);
                NPC.netUpdate = true;
            }
            if (charging)
            {
                NPC.velocity = chargeVelocity;
                if (authority && NPC.Distance(Target.Center) > 500)
                {
                    Vector2 towardTarget = UsefulFunctions.Aim(NPC.Center, Target.Center, 1);
                    double difference = UsefulFunctions.CompareAngles(NPC.velocity, towardTarget);
                    if (difference > MathHelper.PiOver2)
                    {
                        charging = false;
                        ExpertDamage.Contact(NPC, trueContactDamage);
                        ChargeTimer = 0;
                        MoveCounter++;
                        NPC.netUpdate = true;
                    }
                }
            }

            if (!charging)
            {
                FloatOminouslyTowardPlayer();

                projectileTimer++;
                if (projectileTimer >= 0)
                {
                    Pose cast = VolleyPose(projectileType, false);
                    int lastShotTick = 4;
                    if (cast == Pose.Plasma)
                    {
                        lastShotTick = 6;
                    }
                    if (projectileTimer <= lastShotTick)
                    {
                        float angle = MathHelper.ToRadians(10 * projectileTimer - 5 * lastShotTick);
                        FireShot(cast, angle, false);
                    }
                    if (projectileTimer == lastShotTick)
                    {
                        releasedCast = cast;
                        recoveryTick = ShotFrame;
                        projectileTimer = -120;
                        if (authority)
                        {
                            projectileType = Main.rand.Next(10);
                            NPC.netUpdate = true;

                            // Finish the volley before teleporting so its remaining shots
                            // cannot resume without a tell after Cursed Barrage.
                            if (MoveCounter >= 3)
                            {
                                NextAttack();
                            }
                        }
                    }
                }
            }

            // Below half health the flood runs alongside pursuit and volleys.
            if (NPC.life < (NPC.lifeMax / 2))
            {
                // Only start another sweep above the resting waterline.
                //(water-line Y is legacy 2000-space; MapTileY shifts it on the expanded world)
                bool aboveWaterLine = (NPC.Center.Y / 16) < ExpandedWorldTransform.MapTileY(1820, 1713);
                bool inOpenSpace = !UsefulFunctions.IsTileReallySolid(NPC.Center / 16);

                // Only the server decides when a flood starts. Clients learn radius went nonzero via ReceiveExtraAI,
                // then advance it locally each tick so the sweep dust tracks the server's flood front.
                bool isServerOrSingleplayer = Main.netMode != NetmodeID.MultiplayerClient;
                bool startNewFlood = radius == 0 && isServerOrSingleplayer && aboveWaterLine && inOpenSpace;

                if (startNewFlood)
                {
                    NPC.netUpdate = true;
                }

                if (radius != 0 || startNewFlood)
                {
                    radius++;
                    FloodArena();
                }

                if (radius > 300)
                {
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Vector2 projCenter = Target.Center;
                        projCenter += Main.rand.NextVector2CircularEdge(500, 500);

                        Projectile.NewProjectile(NPC.GetSource_FromThis(), projCenter, Vector2.Zero, ModContent.ProjectileType<InkGeyser>(),
                            ExpertDamage.Projectile(geyserDamage), 0f, Main.myPlayer, Target.whoAmI, InkGeyser.KrakenInk);
                    }

                    chamberFlooded = !chamberFlooded;
                    radius = 0;
                    NPC.netUpdate = true;
                }
            }
        }

        // Flood front distance in tiles (one per tick, wraps at 300). Synced: clients draw the sweep dust from it.
        float radius = 0;
        // false = this sweep fills the chamber, true = this sweep drains it. Synced so clients agree on the phase.
        bool chamberFlooded;
        //Rectangle arena = new Rectangle(1557, 1639, 467, 103);
        // Server/singleplayer only: tiles the flood fill writes next tick.
        List<Point> activeTiles;
        int projType = 0;

        // 4-way flood fill neighbours (tile offsets).
        static readonly Point[] FloodNeighbourOffsets = { new Point(0, 1), new Point(1, 0), new Point(-1, 0), new Point(0, -1) };
        private Vector2 waveOrigin;

        private void WaveBurst()
        {
            SoundEngine.PlaySound(SoundID.Item74, waveOrigin);
            for (int i = 0; i < 150; i++)
            {
                Vector2 center = waveOrigin;
                float speed = 8f;
                if (i >= 100)
                {
                    center = ArenaCenter;
                    speed = 3f;
                }
                Vector2 position = center + Main.rand.NextVector2Circular(100, 100);
                Vector2 velocity = Main.rand.NextVector2Circular(speed, speed);
                float scale = Main.rand.NextFloat(1.2f, 1.65f);
                Dust spray = Dust.NewDustPerfect(position, DustID.WaterCandle, velocity, 45, default, scale);
                spray.noGravity = true;
            }
        }

        private static Pose VolleyPose(int roll, bool wave)
        {
            int organisms = 6;
            int plasma = 9;
            if (wave)
            {
                organisms = 5;
                plasma = 8;
            }
            if (roll < organisms)
            {
                return Pose.Organisms;
            }
            if (roll < plasma)
            {
                return Pose.Disrupters;
            }
            return Pose.Plasma;
        }

        private void FireShot(Pose cast, float angle, bool wave)
        {
            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item17, NPC.Center);
            }
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            int type = ModContent.ProjectileType<EnemyRedirectingShark>();
            int expertDamage = cursedFlamesDamage;
            float speed = 10f;
            float firstArgument = 0f;
            float secondArgument = 0f;
            if (!wave)
            {
                secondArgument = NPC.target;
            }
            if (cast == Pose.Disrupters)
            {
                type = ModContent.ProjectileType<HypnoticDisrupter>();
                expertDamage = hypnoticDisruptorDamage;
                speed = 5f;
                firstArgument = NPC.target;
                secondArgument = 1f;
            }
            else if (cast == Pose.Plasma)
            {
                type = ModContent.ProjectileType<EnemyPlasmaOrb>();
                expertDamage = plasmaOrbDamage;
                speed = 12f;
                secondArgument = 0f;
                if (wave)
                {
                    speed = 15f;
                }
            }

            Vector2 velocity = UsefulFunctions.Aim(NPC.Center, Target.Center, speed);
            velocity = velocity.RotatedBy(angle);
            if (!wave && cast == Pose.Plasma)
            {
                velocity += Target.velocity / 2;
            }
            Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, velocity, type,
                ExpertDamage.Projectile(expertDamage), 0f, Main.myPlayer, firstArgument, secondArgument);
        }

        private void AquaWave()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            NPC.velocity = Vector2.Zero;
            if (NPC.Center != ArenaCenter)
            {
                if (MoveCounter < 45)
                {
                    MoveCounter++;
                    if (!Main.dedServ && Main.rand.NextBool(2))
                    {
                        Vector2 position = NPC.Center + Main.rand.NextVector2Circular(20, 20);
                        Dust.NewDustPerfect(position, DustID.WaterCandle, new Vector2(0, 0.6f), 50, default, 1.6f);
                    }
                    return;
                }

                if (!authority)
                {
                    return;
                }

                waveOrigin = NPC.Center;
                NPC.Center = ArenaCenter;
                MoveCounter = 0;
                arrivalPoseTick = 45;
                waveShotIn = WaveInterval - (int)(Main.GameUpdateCount % WaveInterval);
                releasedCast = Pose.Hover;
                NPC.netUpdate = true;
                if (!Main.dedServ)
                {
                    WaveBurst();
                }
                return;
            }

            if (arrivalPoseTick >= 0)
            {
                arrivalPoseTick++;
                if (arrivalPoseTick >= 120)
                {
                    arrivalPoseTick = -1;
                }
            }

            // Keep the original world-aligned firing tick. Clients count down
            // from the server's phase, including after a teleport or late join.
            if (authority)
            {
                if (waveShotIn < 0)
                {
                    releasedCast = Pose.Hover;
                    NPC.netUpdate = true;
                }
                int remainder = (int)(Main.GameUpdateCount % WaveInterval);
                waveShotIn = (WaveInterval - remainder) % WaveInterval;
            }
            else if (waveShotIn > 0)
            {
                waveShotIn--;
            }

            if (waveShotIn == 0)
            {
                releasedCast = VolleyPose(projType, true);
                FireShot(releasedCast, 0f, true);
                waveShotIn = WaveInterval;
                if (authority)
                {
                    projType = Main.rand.Next(10);
                    NPC.netUpdate = true;
                }
            }

            radius++;
            FloodArena();

            if (radius > 300)
            {
                chamberFlooded = !chamberFlooded;
                radius = 0;
                NPC.netUpdate = true;

                MoveTimer++;

                if (MoveTimer >= 5)
                {
                    MoveTimer = 0;
                    NextAttack();
                }
            }
        }

        private void FloatOminouslyTowardPlayer()
        {
            Vector2 krakenMaxSpeed = new Vector2(3, 4);
            float krakenAccelerationX = 0.05f;
            float krakenAccelerationY = 0.05f;

            if (NPC.Center.X < Target.Center.X)
            {
                NPC.velocity.X += krakenAccelerationX;
            }
            else
            {
                NPC.velocity.X -= krakenAccelerationX;
            }

            //This is the part that makes it bob up and down as it moves
            //If it's moving up
            if (NPC.velocity.Y < 0)
            {
                //And it's not more than 120 units above the player
                if (Target.Center.Y - NPC.Center.Y <= 120)
                {
                    //Keep moving up
                    NPC.velocity.Y -= krakenAccelerationY;
                }
                //If we are more than 120 units above the player, start accelerating down
                else
                {
                    NPC.velocity.Y += krakenAccelerationY;
                }
            }
            else
            {
                //Do the same thing, but reversed if it's moving down. Could probably simplify this, but this format makes it clear what it's doing.
                if (Target.Center.Y - NPC.Center.Y <= -120)
                {
                    NPC.velocity.Y -= krakenAccelerationY;
                }
                else
                {
                    NPC.velocity.Y += krakenAccelerationY;
                }
            }

            NPC.velocity = Vector2.Clamp(NPC.velocity, -krakenMaxSpeed, krakenMaxSpeed);
        }

        //Legacy 2000-space pixel coord; property so the expanded-world transform applies on every read.
        Vector2 ArenaCenter => ExpandedWorldTransform.MapWorld(new Vector2(1820 * 16, 1702 * 16));

        float cursedRadius = 1400;
        private int BarrageInterval
        {
            get
            {
                if (chamberFlooded)
                {
                    return 80;
                }
                return 60;
            }
        }

        private void CursedBarrage()
        {
            MoveCounter++;
            NPC.velocity = Vector2.Zero;

            cursedRadius = 250 + ((1200 - MoveCounter) * 1.5f);

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                if (Main.player[i] != null && Main.player[i].active && NPC.Distance(Main.player[i].Center) > cursedRadius)
                {
                    Main.player[i].AddBuff(BuffID.Blackout, 5);
                    Main.player[i].AddBuff(BuffID.Venom, 5);
                }
            }

            if (!Main.dedServ)
            {
                ArmorShaderData ink = GameShaders.Armor.GetSecondaryShader((byte)GameShaders.Armor.GetShaderIdFromItemId(ItemID.BlackDye), Main.LocalPlayer);
                for (int j = 0; j < 150; j++)
                {
                    Vector2 dir = Main.rand.NextVector2CircularEdge(cursedRadius, cursedRadius);
                    Vector2 dustPos = NPC.Center + dir;
                    Vector2 dustVel = new Vector2(10, 0).RotatedBy(dir.ToRotation() + MathHelper.Pi / 2);
                    Dust thisDust = Dust.NewDustPerfect(dustPos, DustID.Asphalt, dustVel, 0, default, 1.4f);
                    thisDust.noGravity = true;
                    thisDust.shader = ink;
                }

                for (int j = 0; j < 10; j++)
                {
                    Vector2 dir = Main.rand.NextVector2CircularEdge(130, 130);
                    Vector2 dustPos = NPC.Center + dir;
                    Vector2 dustVel = new Vector2(3, 0).RotatedBy(dir.ToRotation());
                    Dust thisDust = Dust.NewDustPerfect(dustPos, DustID.Asphalt, dustVel, 0, default, 1.25f);
                    thisDust.noGravity = true;
                    thisDust.shader = ink;
                }
            }

            if (MoveCounter % BarrageInterval == 0 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Vector2 projCenter = Main.rand.NextVector2CircularEdge(cursedRadius, cursedRadius) + NPC.Center;
                Vector2 projVector = UsefulFunctions.Aim(projCenter, Main.player[NPC.target].Center, 10);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), projCenter.X, projCenter.Y, projVector.X, projVector.Y, ModContent.ProjectileType<EnemyRedirectingShark>(), ExpertDamage.Projectile(cursedFlamesDamage), 0f, Main.myPlayer, 1, NPC.target);
            }

            int waterJetCooldown = 160;
            if (MoveCounter % waterJetCooldown == 0 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                Vector2 projCenter = Target.Center;
                projCenter += Main.rand.NextVector2CircularEdge(500, 500);

                Projectile.NewProjectile(NPC.GetSource_FromThis(), projCenter, Vector2.Zero, ModContent.ProjectileType<InkGeyser>(),
                    ExpertDamage.Projectile(geyserDamage), 0f, Main.myPlayer, Target.whoAmI, InkGeyser.KrakenInk);
            }

            if (MoveCounter > 1200)
            {
                NextAttack();
            }
        }
        private void FloodArena()
        {

            //Don't flood anything if outside of adventure mode or far from the arena center
            //(Y bounds are legacy 2000-space and get mapped on the expanded world; X bounds are invariant)
            if (!ModContent.GetInstance<tsorcRevampConfig>().AdventureMode || NPC.Center.Y < ExpandedWorldTransform.MapTileY(1820, 1660) * 16 || NPC.Center.Y > ExpandedWorldTransform.MapTileY(1820, 1744) * 16 || NPC.Center.X < 1560 * 16 || NPC.Center.X > 2011 * 16)
            {
                return;
            }

            bool isServerOrSingleplayer = Main.netMode != NetmodeID.MultiplayerClient;

            //First tick of a sweep: seed the flood front at the Kraken's tile. Only the server writes tiles.
            if (radius == 1)
            {
                if (isServerOrSingleplayer)
                {
                    activeTiles = new List<Point>();
                    activeTiles.Add(NPC.Center.ToTileCoordinates());
                }

                return;
            }

            // Flood fill, server/singleplayer only: set every front tile full (or empty when draining), then queue its
            // open neighbours that aren't at that level yet as next tick's front. Changed tiles are synced in one batch.
            if (isServerOrSingleplayer && activeTiles != null)
            {
                byte liquidLevel = 255;

                if (chamberFlooded)
                {
                    liquidLevel = 0;
                }

                List<Point> nextTiles = new List<Point>();
                HashSet<Point> queuedTiles = new HashSet<Point>();
                HashSet<int> changedTiles = new HashSet<int>();

                for (int i = 0; i < activeTiles.Count; i++)
                {
                    Point tileCoords = activeTiles[i];

                    // Capture this area's pre-fight water before the first write lands in it, so it can be put back.
                    KrakenArenaFloodRestore.SnapshotAround(tileCoords.X, tileCoords.Y);

                    // Type set explicitly: a tile's leftover liquid type must not turn the flood into lava/honey.
                    Tile tile = Main.tile[tileCoords.X, tileCoords.Y];
                    tile.LiquidType = LiquidID.Water;
                    tile.LiquidAmount = liquidLevel;

                    // Packed the way vanilla's liquid net module expects: X in the high 16 bits, Y in the low 16.
                    int packedCoords = (tileCoords.X << 16) | tileCoords.Y;
                    changedTiles.Add(packedCoords);

                    for (int j = 0; j < FloodNeighbourOffsets.Length; j++)
                    {
                        int neighbourX = tileCoords.X + FloodNeighbourOffsets[j].X;
                        int neighbourY = tileCoords.Y + FloodNeighbourOffsets[j].Y;

                        if (!WorldGen.InWorld(neighbourX, neighbourY, 10))
                        {
                            continue;
                        }

                        bool alreadyAtLevel = Main.tile[neighbourX, neighbourY].LiquidAmount == liquidLevel;
                        bool isSolid = UsefulFunctions.IsTileReallySolid(neighbourX, neighbourY);

                        if (alreadyAtLevel || isSolid)
                        {
                            continue;
                        }

                        Point neighbour = new Point(neighbourX, neighbourY);

                        if (queuedTiles.Add(neighbour))
                        {
                            nextTiles.Add(neighbour);
                        }
                    }
                }

                activeTiles = nextTiles;
                KrakenArenaFloodRestore.SendLiquidChanges(changedTiles);
            }

            if (Main.dedServ)
            {
                return;
            }

            // Sweep dust: four mirrored streams moving at the flood front (radius tiles out from the Kraken).
            // Velocity ramps up over the first 20 ticks of the sweep. Drawn on every client from the synced radius.
            ArmorShaderData shader = GameShaders.Armor.GetSecondaryShader((byte)GameShaders.Armor.GetShaderIdFromItemId(ItemID.CyanGradientDye), Main.LocalPlayer);
            Vector2[] mirrorSigns = { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) };

            for (int i = 0; i < 90; i++)
            {
                float offset = Main.rand.NextFloat(-720, 0);
                Vector2 velocity = new Vector2(-16, 0);

                if (radius < 20)
                {
                    velocity *= radius / 20;
                }

                Vector2 positionOffset = Vector2.Zero;
                positionOffset.X += radius * 16;
                positionOffset.X += offset;
                positionOffset.Y += offset;

                for (int j = 0; j < mirrorSigns.Length; j++)
                {
                    Vector2 dustPosition = NPC.Center + positionOffset * mirrorSigns[j];

                    if (UsefulFunctions.IsTileReallySolid(dustPosition / 16))
                    {
                        continue;
                    }

                    Dust sweepDust = Dust.NewDustPerfect(dustPosition, DustID.InfernoFork, velocity, 10, default, 2);
                    sweepDust.noGravity = true;
                    sweepDust.shader = shader;
                }
            }
        }
        // Server/singleplayer only: MoveIndex/MoveCounter are ai[0]/ai[1], so clients follow through the NPC sync
        // instead of switching moves on their own (possibly out-of-phase) counters.
        private void NextAttack()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            NPC.netUpdate = true;
            // Close once after the last perimeter shot. The next move's pursuit can run during recovery.
            recoveryTick = -1;
            if (MoveIndex == KrakenAttackID.CursedBarrage)
            {
                releasedCast = Pose.Barrage;
                recoveryTick = BarrageOpenFrame;
            }

            MoveIndex++;
            if (MoveIndex >= MoveList.Count)
            {
                MoveIndex = 0;
            }

            MoveCounter = 0;
            waveShotIn = -1;
            arrivalPoseTick = -1;
        }

        private void InitializeMoves()
        {
            MoveList = new List<KrakenMove>
            {
                new KrakenMove(CursedFireSpam, KrakenAttackID.CursedFireSpam, "Cursed Fire"),
                new KrakenMove(AquaWave, KrakenAttackID.AquaWave, "Aqua Wave"),
                new KrakenMove(CursedBarrage, KrakenAttackID.CursedBarrage, "Cursed Barrage"),
            };
        }

        private class KrakenAttackID
        {
            public const short CursedFireSpam = 0;
            public const short AquaWave = 1;
            public const short CursedBarrage = 2;
        }
        private class KrakenMove
        {
            public Action Move;
            public int ID;
            public Action<SpriteBatch, Color> Draw;
            public string Name;

            public KrakenMove(Action MoveAction, int MoveID, string AttackName, Action<SpriteBatch, Color> DrawAction = null)
            {
                Move = MoveAction;
                ID = MoveID;
                Draw = DrawAction;
                Name = AttackName;
            }
        }

        // Each pose is a back-to-front list of native 2x2-pixel pieces.
        // All clips reuse the same atlas. The chest and beard can run on a
        // separate clock while a charge or teleport controls the outer limbs.
        private enum Layer : byte
        {
            Body,
            Beard,
            Chest,
            Eyes,
            Breath
        }

        private readonly record struct Piece(Rectangle Source, Vector2 Offset, Layer Layer, float Opacity);
        private readonly record struct PoseFrame(int AnchorY, Piece[] Pieces);
        private static PoseFrame[][] poses;
        private static ReLogic.Content.Asset<Texture2D> atlas;

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            string path = UsefulFunctions.RefactorableFilepath(typeof(Kraken));
            atlas = ModContent.Request<Texture2D>(path + "_Atlas", ReLogic.Content.AssetRequestMode.ImmediateLoad);
            string file = path.Substring(Mod.Name.Length + 1) + "_Poses.bin";
            using BinaryReader reader = new(new MemoryStream(Mod.GetFileBytes(file)));
            int cellCount = reader.ReadUInt16();
            int clipCount = reader.ReadUInt16();
            Rectangle[] cells = new Rectangle[cellCount];
            poses = new PoseFrame[Enum.GetValues<Pose>().Length][];
            for (int i = 0; i < cellCount; i++)
            {
                cells[i] = new Rectangle(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
            }

            for (int i = 0; i < clipCount; i++)
            {
                Pose clip = Enum.Parse<Pose>(reader.ReadString());
                int length = reader.ReadUInt16();
                PoseFrame[] sequence = new PoseFrame[length];
                for (int tick = 0; tick < length; tick++)
                {
                    int anchorY = reader.ReadInt16();
                    int count = reader.ReadByte();
                    Piece[] frame = new Piece[count];
                    for (int j = 0; j < count; j++)
                    {
                        Rectangle source = cells[reader.ReadUInt16()];
                        Vector2 offset = new(reader.ReadInt16(), reader.ReadInt16());
                        Layer layer = (Layer)reader.ReadByte();
                        float opacity = reader.ReadByte() / 255f;
                        frame[j] = new Piece(source, offset, layer, opacity);
                    }
                    sequence[tick] = new PoseFrame(anchorY, frame);
                }
                poses[(int)clip] = sequence;
            }
        }

        public override void Unload()
        {
            atlas = null;
            poses = null;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Pose body = Pose.Hover;
            int clock = phaseTick % 240;
            Pose cast = Pose.Hover;
            int castTick = -1;
            int stagger = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer;
            if (NPC.IsABestiaryIconDummy)
            {
                clock = (int)(Main.GameUpdateCount % 240);
            }
            else if (phase == Phase.Spawning)
            {
                return false;
            }
            else if (phase == Phase.Arrival)
            {
                body = Pose.Arrival;
                clock = Math.Min(phaseTick, ArrivalTicks - 1);
            }
            else if (phase == Phase.LastBreath)
            {
                body = Pose.LastBreath;
                clock = Math.Min(phaseTick, LastBreathTicks - 1);
            }
            else if (stagger > 0)
            {
                body = Pose.Stagger;
                clock = Math.Clamp(tsorcRevampGlobalNPC.BossStaggerDurationTicks - stagger, 0, 179);
            }
            else if (MoveIndex == KrakenAttackID.CursedFireSpam)
            {
                if (ChargeTimer >= ChargeTellStart)
                {
                    body = Pose.Charge;
                    clock = Math.Min(ChargeTimer - ChargeTellStart, 118);
                }

                if (projectileTimer >= -ShotFrame)
                {
                    cast = VolleyPose(projectileType, false);
                    castTick = Math.Min(ShotFrame, ShotFrame + projectileTimer);
                }
                else if (!charging && recoveryTick >= 0)
                {
                    cast = releasedCast;
                    castTick = recoveryTick;
                }
            }
            else if (MoveIndex == KrakenAttackID.AquaWave)
            {
                if (MoveCounter > 0 || arrivalPoseTick >= 0)
                {
                    body = Pose.AquaWave;
                    clock = Math.Clamp(Math.Max(MoveCounter, arrivalPoseTick), 0, 119);
                }

                if (MoveCounter == 0 && waveShotIn >= 0)
                {
                    // Compress recovery into ten ticks so the next type gets
                    // thirty ticks of buildup without shifting the shot itself.
                    if (waveShotIn <= 30)
                    {
                        cast = VolleyPose(projType, true);
                        castTick = ShotFrame - waveShotIn * ShotFrame / 30;
                    }
                    else if (releasedCast != Pose.Hover)
                    {
                        cast = releasedCast;
                        castTick = ShotFrame + (WaveInterval - waveShotIn) * 5;
                    }
                }
            }
            else if (MoveIndex == KrakenAttackID.CursedBarrage)
            {
                // The vortex matches the fully open cast at frame zero. Each turn peaks on a spawn.
                int interval = BarrageInterval;
                if (MoveCounter < interval)
                {
                    cast = Pose.Barrage;
                    castTick = MoveCounter * BarrageOpenFrame / interval;
                }
                else
                {
                    cast = Pose.BarrageLoop;
                    int cycleTick = MoveCounter % interval;
                    int loopLength = poses[(int)cast].Length;
                    castTick = cycleTick * loopLength / interval;
                }
            }

            // Keep the mantle and arms on the uninterrupted hover clock for all three barrage stages.
            bool barrageOverlay = cast == Pose.Barrage || cast == Pose.BarrageLoop;
            if (castTick >= 0 && body == Pose.Hover && !barrageOverlay)
            {
                body = cast;
                clock = castTick;
            }

            Vector2 center = (NPC.Center - screenPos).Floor();
            Color tint = Color.Lerp(drawColor, Color.White, 0.42f);
            bool overlay = castTick >= 0 && cast != body;
            PoseFrame frame = poses[(int)body][clock];
            ReadOnlySpan<Piece> castPieces = default;
            Vector2 castCenter = center;
            if (overlay)
            {
                // Keep the casting beard and chest anchored to the moving mantle.
                PoseFrame overlayFrame = poses[(int)cast][castTick];
                castCenter.Y += (frame.AnchorY - overlayFrame.AnchorY) * NPC.scale;
                castPieces = overlayFrame.Pieces;
            }

            if (body == Pose.Charge)
            {
                // Match Seath's blue Ram Dive tell behind the visible limbs, including the parted beard.
                Span<AttackTelegraphDraw.AuraPiece> silhouette = stackalloc AttackTelegraphDraw.AuraPiece[frame.Pieces.Length + castPieces.Length];
                int count = 0;
                foreach (Piece piece in frame.Pieces)
                {
                    if (piece.Layer == Layer.Body || (piece.Layer == Layer.Beard && !overlay))
                    {
                        Vector2 position = center + piece.Offset * NPC.scale;
                        silhouette[count] = new AttackTelegraphDraw.AuraPiece(piece.Source, position);
                        count++;
                    }
                }
                foreach (Piece piece in castPieces)
                {
                    if (piece.Layer == Layer.Beard)
                    {
                        Vector2 position = castCenter + piece.Offset * NPC.scale;
                        silhouette[count] = new AttackTelegraphDraw.AuraPiece(piece.Source, position);
                        count++;
                    }
                }

                AttackTelegraphDraw.DrawUnblockableAtlasAura(spriteBatch, atlas.Value, silhouette[..count], NPC.scale,
                    glowColor: new Vector3(0.08f, 0.52f, 1.0f),
                    coreColor: new Vector3(0.76f, 0.95f, 1.0f));
            }

            foreach (Piece piece in frame.Pieces)
            {
                if (overlay && piece.Layer == Layer.Beard)
                {
                    continue;
                }
                DrawPiece(spriteBatch, piece, center, tint);
            }
            foreach (Piece piece in castPieces)
            {
                if (piece.Layer == Layer.Chest || piece.Layer == Layer.Beard)
                {
                    DrawPiece(spriteBatch, piece, castCenter, tint);
                }
            }
            return false;
        }

        private void DrawPiece(SpriteBatch spriteBatch, Piece piece, Vector2 center, Color tint)
        {
            if (piece.Layer == Layer.Chest || piece.Layer == Layer.Breath || piece.Layer == Layer.Eyes)
            {
                tint = Color.White;
            }

            Vector2 position = center + piece.Offset * NPC.scale;
            Color color = NPC.GetAlpha(tint) * piece.Opacity;
            spriteBatch.Draw(atlas.Value, position, piece.Source, color, 0f, Vector2.Zero, NPC.scale, SpriteEffects.None, 0f);
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(radius);
            writer.Write(chamberFlooded);
            writer.Write(MoveTimer);
            writer.Write(projectileTimer);
            writer.Write(projectileType);
            writer.Write(projType);
            writer.Write((byte)phase);
            writer.Write(phaseTick);
            writer.Write(ChargeTimer);
            writer.Write(charging);
            writer.Write(chargeVelocity.X);
            writer.Write(chargeVelocity.Y);
            writer.Write(waveShotIn);
            writer.Write(arrivalPoseTick);
            writer.Write(recoveryTick);
            writer.Write((byte)releasedCast);
            writer.Write(waveOrigin.X);
            writer.Write(waveOrigin.Y);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            int previousArrival = arrivalPoseTick;
            radius = reader.ReadSingle();
            chamberFlooded = reader.ReadBoolean();
            MoveTimer = reader.ReadInt32();
            projectileTimer = reader.ReadInt32();
            projectileType = reader.ReadInt32();
            projType = reader.ReadInt32();
            phase = (Phase)reader.ReadByte();
            phaseTick = reader.ReadInt32();
            ChargeTimer = reader.ReadInt32();
            charging = reader.ReadBoolean();
            chargeVelocity = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            waveShotIn = reader.ReadInt32();
            arrivalPoseTick = reader.ReadInt32();
            recoveryTick = reader.ReadInt32();
            releasedCast = (Pose)reader.ReadByte();
            waveOrigin = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            NPC.dontTakeDamage = phase == Phase.Arrival || phase == Phase.LastBreath;
            int contact = trueContactDamage;
            if (charging)
            {
                contact = chargeContactDamage;
            }
            if (phase == Phase.LastBreath)
            {
                contact = 0;
            }
            NPC.damage = ExpertDamage.ScaleContact(contact);
            NPC.defDamage = NPC.damage;
            if (!Main.dedServ && previousArrival < 0 && arrivalPoseTick >= 45 && arrivalPoseTick < 50)
            {
                WaveBurst();
            }
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.SuperHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<KrakenBag>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<GuardianSoul>()));
            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<BarrowBlade>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<KrakenFlesh>(), 1, 3, 3));
            npcLoot.Add(notExpertCondition);
        }
    }

    /// <summary>
    /// Puts the Kraken chamber's water back after the fight. Nothing in code defines the chamber's water: its resting
    /// state is the map as built (a standing pool below the legacy Y 1713 "normal water line"). So before the flood
    /// first writes in an area, the server snapshots the liquid of the surrounding 3x3 block of 50x50-tile cells.
    /// When no Kraken is active (killed, despawned, or despawned after a wipe) or no player is alive, every changed
    /// tile is restored and synced.
    /// Known gap: water that flows 50+ tiles out of every snapshotted cell is not removed.
    /// Known gap: a dedicated server shut down mid-fight saves the flood (singleplayer restores on quit).
    /// </summary>
    public class KrakenArenaFloodRestore : ModSystem
    {
        private const int CellSize = 50;

        // NetLiquidModule packets carry a ushort count at 6 bytes per tile; stay well under the 65535-byte packet limit.
        private const int MaxTilesPerLiquidPacket = 8000;

        private static readonly Dictionary<Point, LiquidSnapshot> snapshots = new Dictionary<Point, LiquidSnapshot>();

        // Cells whose whole 3x3 neighbourhood is already snapshotted, so the per-tile check is one hash lookup.
        private static readonly HashSet<Point> coveredCells = new HashSet<Point>();

        private class LiquidSnapshot
        {
            public readonly byte[] Amounts = new byte[CellSize * CellSize];
            public readonly byte[] Types = new byte[CellSize * CellSize];
        }

        /// <summary>Server/SP: call before writing liquid at this tile. Snapshots any of the 3x3 cells around it not yet captured.</summary>
        public static void SnapshotAround(int tileX, int tileY)
        {
            Point centerCell = new Point(tileX / CellSize, tileY / CellSize);

            if (!coveredCells.Add(centerCell))
            {
                return;
            }

            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                {
                    Point cell = new Point(centerCell.X + offsetX, centerCell.Y + offsetY);

                    if (snapshots.ContainsKey(cell))
                    {
                        continue;
                    }

                    LiquidSnapshot snapshot = new LiquidSnapshot();
                    int originX = cell.X * CellSize;
                    int originY = cell.Y * CellSize;

                    for (int localX = 0; localX < CellSize; localX++)
                    {
                        for (int localY = 0; localY < CellSize; localY++)
                        {
                            int snapshotTileX = originX + localX;
                            int snapshotTileY = originY + localY;

                            if (!WorldGen.InWorld(snapshotTileX, snapshotTileY))
                            {
                                continue;
                            }

                            Tile tile = Main.tile[snapshotTileX, snapshotTileY];
                            int index = localX * CellSize + localY;
                            snapshot.Amounts[index] = tile.LiquidAmount;
                            snapshot.Types[index] = (byte)tile.LiquidType;
                        }
                    }

                    snapshots.Add(cell, snapshot);
                }
            }
        }

        /// <summary>
        /// Server only (no-op elsewhere): sends liquid changes to clients through vanilla's NetLiquidModule, the same
        /// path the liquid sim uses. Coords are packed (X &lt;&lt; 16) | Y. Split into batches to bound packet size.
        /// </summary>
        public static void SendLiquidChanges(HashSet<int> packedTileCoords)
        {
            if (Main.netMode != NetmodeID.Server || packedTileCoords.Count == 0)
            {
                return;
            }

            HashSet<int> batch = new HashSet<int>();

            foreach (int packedCoords in packedTileCoords)
            {
                batch.Add(packedCoords);

                if (batch.Count >= MaxTilesPerLiquidPacket)
                {
                    NetLiquidModule.CreateAndBroadcastByChunk(batch);
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                NetLiquidModule.CreateAndBroadcastByChunk(batch);
            }
        }

        public override void PostUpdateNPCs()
        {
            // Server/SP only: clients receive the restored tiles through SendLiquidChanges.
            if (Main.netMode == NetmodeID.MultiplayerClient || snapshots.Count == 0)
            {
                return;
            }

            bool krakenActive = NPC.AnyNPCs(ModContent.NPCType<Kraken>());
            bool anyPlayerAlive = false;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                if (Main.player[i].active && !Main.player[i].dead)
                {
                    anyPlayerAlive = true;
                    break;
                }
            }

            // Fight over: killed, despawned, or a wipe. Put the chamber back.
            if (!krakenActive || !anyPlayerAlive)
            {
                RestoreSnapshots();
            }
        }

        // Writes back every tile whose liquid differs from its snapshot, reframes it so the liquid sim settles it, and syncs those tiles.
        private static void RestoreSnapshots()
        {
            HashSet<int> changedTiles = new HashSet<int>();

            foreach (KeyValuePair<Point, LiquidSnapshot> entry in snapshots)
            {
                int originX = entry.Key.X * CellSize;
                int originY = entry.Key.Y * CellSize;
                LiquidSnapshot snapshot = entry.Value;

                for (int localX = 0; localX < CellSize; localX++)
                {
                    for (int localY = 0; localY < CellSize; localY++)
                    {
                        int tileX = originX + localX;
                        int tileY = originY + localY;

                        if (!WorldGen.InWorld(tileX, tileY))
                        {
                            continue;
                        }

                        Tile tile = Main.tile[tileX, tileY];
                        int index = localX * CellSize + localY;
                        byte savedAmount = snapshot.Amounts[index];
                        byte savedType = snapshot.Types[index];

                        bool unchanged = tile.LiquidAmount == savedAmount && (savedAmount == 0 || tile.LiquidType == savedType);

                        if (unchanged)
                        {
                            continue;
                        }

                        tile.LiquidAmount = savedAmount;
                        tile.LiquidType = savedType;
                        WorldGen.SquareTileFrame(tileX, tileY);

                        int packedCoords = (tileX << 16) | tileY;
                        changedTiles.Add(packedCoords);
                    }
                }
            }

            snapshots.Clear();
            coveredCells.Clear();
            SendLiquidChanges(changedTiles);
        }

        // Singleplayer quit mid-fight: restore before the world is written to disk.
        public override void PreSaveAndQuit()
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                RestoreSnapshots();
            }
        }

        public override void OnWorldUnload()
        {
            snapshots.Clear();
            coveredCells.Clear();
        }
    }
}
