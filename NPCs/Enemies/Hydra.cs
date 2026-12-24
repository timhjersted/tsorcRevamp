using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using tsorcRevamp.Utilities;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.Content.Projectiles.Enemy.Golem;
using tsorcRevamp.Content.Projectiles.VFX;

namespace tsorcRevamp.NPCs.Enemies
{
    [AutoloadBossHead]
    public class Hydra : ModNPC, IDebugAttackLabel, IStaggerable
    {
        private static HydraRig.Definition definition;
        private static readonly Dictionary<string, (int Width, int Height, Color[] Pixels)> sources = new();
        private static readonly Dictionary<(string Image, int Frame, int Angle), (Texture2D Texture, Vector2 Offset)> rotations = new();
        private HydraRig rig;
        private int facing;
        private int turnTick = -1;
        private int turnCooldown;
        private int behindTicks;
        private int turnSequence;
        private int lastImpact;
        private float stride;
        private float idle;
        private int poseClock;
        private const int ContactDamage = 100;
        private const int RetreatWalkTicks = 180;
        private const int DeathHoldEnd = 144;
        private const int FadeTicks = 60;
        private NPCDespawnHandler despawnHandler;
        private Vector2 lastAim;
        private readonly float[] headGround = new float[3];
        private bool Exiting => phase == Phase.Dying || phase == Phase.Retreat;

        // The heads can be hit whenever the shield is down.
        internal bool HeadsVulnerable => !Exiting && rig != null && !magicShieldActive;

        // World-space centre line of a head sprite: 0 = back, 1 = middle, 2 = front.
        internal void GetHeadLine(int head, out Vector2 skull, out Vector2 snout)
        {
            Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
            skull = root + rig.Skulls[head];
            snout = root + rig.Snouts[head];
        }

        internal bool HasRig => rig != null;
        internal readonly int[] HeadHurtboxes = { -1, -1, -1 };

        public float DebugLabelRise => turnTick >= 0 ? 460f : 270f;

        public string DebugAttackLabel
        {
            get
            {
                if (Exiting)
                {
                    return phase == Phase.Dying ? "Collapse" : "Retreat";
                }

                if (turnTick >= 0)
                {
                    return "Turning Slam";
                }

                string label = DebugLabels.Humanize(moveState.ToString());
                if (holyBeamActiveTimer > 0)
                {
                    label = "Consecrated Light";
                }
                else if (phase != Phase.Chase)
                {
                    label = DebugLabels.Humanize(currentAttack.ToString());
                }

                if (middleAttackTimer > 0)
                {
                    label += " / " + DebugLabels.Humanize(currentMiddleAttack.ToString());
                    if (currentMiddleAttack == AttackID.LungeBite && middleAttackTimer > LungeBiteFirstTick)
                    {
                        int bitesLeft = lungeFollowUps - (middleAttackTimer - LungeBiteFirstTick) / LungeBiteIntervalTicks;
                        if (bitesLeft > 0)
                        {
                            label += " (Follow-up)";
                        }
                        else
                        {
                            label += " (Recovery)";
                        }
                    }
                }

                return label;
            }
        }

        public override void Load()
        {
            string path = UsefulFunctions.RefactorableFilepath(typeof(Hydra)) + "_Rig.json";
            byte[] bytes = Mod.GetFileBytes(path.Substring(Mod.Name.Length + 1));
            definition = JsonSerializer.Deserialize<HydraRig.Definition>(bytes);
        }

        public override void SetStaticDefaults()
        {
            NPCID.Sets.MustAlwaysDraw[Type] = true;
        }

        public override void Unload()
        {
            List<Texture2D> textures = new();
            foreach (var raster in rotations.Values)
            {
                textures.Add(raster.Texture);
            }

            Main.QueueMainThreadAction(() =>
            {
                foreach (Texture2D texture in textures)
                {
                    texture.Dispose();
                }
            });

            rotations.Clear();
            sources.Clear();
            definition = null;
        }

        float npcAcSPD = 0.48f; // How fast they accelerate (20% slower).
        float npcSPD = 1.76f; // Max speed (20% slower).

        float npcEnrAcSPD = 0.72f; // How fast they accelerate, enraged.
        float npcEnrSPD = 4.0f; // Max speed, enraged.

        // ── Attack chooser state machine ───────────────────────────────────────
        private enum Phase
        {
            Chase,
            AimLock,
            SmiteMark,
            SmiteInterval,
            FireballCharge,
            FlameBreath,
            BiteLunge,
            Retreat,
            Dying,
        }

        private enum AttackID
        {
            ConsecratedLight,
            SmiteMark,
            FireballBarrage,
            HydraScream,
            LungeBite,
            FlameBreath
        }

        private static readonly AttackID[] AvailableAttacks = new AttackID[]
        {
            AttackID.ConsecratedLight,
            AttackID.SmiteMark,
            AttackID.FireballBarrage,
            AttackID.FlameBreath
        };

        const int AimLockTicks = 45;
        const int RecoveryTicks = 70;

        const int SmiteLockTick = 20;
        const int SmiteFireTick = 55;
        const int SmiteIntervalTicks = 15;
        const int MaxSmiteMarks = 5;
        const int SmiteDamage = 180;
        const int SmiteCloseExtraCooldown = 120; // Added on top of the normal recovery while the player is inside ShieldRange

        // The magic shield is up while the player is farther away than this.
        const float ShieldRange = 500f;

        // Flame breath from the back head, with the Oolacile Demon's timings, sweep and puffs.
        const int BreathTellTicks = 70;
        const int BreathCommitTick = 46; // A stagger can interrupt the tell until here
        const int BreathBurnTicks = 45;
        const int BreathRecoveryTicks = 45;
        const int BreathShotInterval = 3;
        const float BreathDegreesPerTick = 1.2f;
        const float BreathHighestAim = -50f; // Degrees below level
        const float BreathLowestAim = 78f;
        const float BreathMaxRange = 420f;
        const int BreathExpertDamage = 100;

        // HydraScream Attack (Witchking purple vacuum pull + shockwave blast)
        const int ScreamTelegraphTicks = 90;
        const int ScreamReleaseTicks = 40;
        const int ScreamHoldTicks = 45;
        const int ScreamRetractTicks = 45;
        const int ScreamDuration = ScreamTelegraphTicks + ScreamReleaseTicks + ScreamHoldTicks + ScreamRetractTicks; // 220 ticks total
        const int ScreamDamage = 65;

        // LungeBite Attack: rear back, creep forward, accelerate into a bite. The head then stays out for one or two
        // follow-up bites and a long recovery, and can be hit the whole time it is out.
        const int LungeBiteTelegraphTicks = 40;
        const int LungeBiteTravelTicks = 30; // Forward motion before the first bite, most of the distance in the last third
        const int LungeBiteFirstTick = LungeBiteTelegraphTicks + LungeBiteTravelTicks;
        const int LungeBiteIntervalTicks = 120; // From one bite to the next
        const int LungeBitePullbackTicks = 30; // Follow-up tell
        const int LungeBiteStrikeTicks = 20; // Follow-up strike
        const int LungeBiteAimLockTicks = 14; // Aim stops following the player this long before every bite
        const int LungeBiteFlashTicks = 30; // White flash this long before every bite
        const int LungeBiteRecoveryTicks = 120; // After the last bite, head still out
        const int LungeBiteRetractTicks = 50;
        const int LungeBiteCooldown = 105; // Counted from the end of the retract
        const int MaxLungeFollowUps = 2;
        const float LungeBiteAimSpeed = 12f; // Pixels per tick the aim may slide while following the player
        const float LungeBiteHangExtension = 0.9f;
        const float LungeBitePullbackExtension = 0.62f;
        const float LungeBiteMinRange = 110f; // Horizontal px from the body's centre
        const int LungeBiteLiveLead = 12; // The head can hurt from this long before the bite...
        const int LungeBiteLiveTicks = 18; // ...for this long in total. Shorter than a roll's 22 i-frames.
        const int LungeFollowUpDamage = 160;
        const int LungeBiteDamage = 160;

        Phase phase = Phase.Chase;
        int phaseTimer;
        AttackID currentAttack;
        int attackCooldown;
        int holyBeamCooldown;
        int smiteCloseCooldown; // Only the server picks attacks, so this isn't synced
        float breathCenterAngle; // Middle of the sweep, degrees below level
        int breathSide = 1; // 1 sweeps downward, -1 upward
        int holyBeamActiveTimer;
        int lockedDirection = 1;

        int smiteMarksRemaining;
        int smiteMarkTimer;
        bool smiteMarkLocked;
        Vector2 smiteMarkPosition;

        // Independent middle head attack state
        private int middleAttackTimer = 0;
        private int middleAttackCooldown = 120;
        private AttackID currentMiddleAttack = AttackID.HydraScream;
        private float middleAttackProgress = 0f;
        private Vector2 middleLockedDir = Vector2.Zero;
        private Vector2 biteOffset;
        private int lungeFollowUps;
        private float middleHeadLock; // 1 = head points down the neck, 0 = head watches the player
        private float lungeJaw; // Jaw target during a LungeBite, 0 shut to 1 wide open
        private int screamState = 0;
        private int screamSubTimer = 0;

        public Vector2 MiddleHeadWorldPosition = Vector2.Zero;
        public Vector2 FrontHeadWorldPosition = Vector2.Zero;
        public Vector2 BackHeadWorldPosition = Vector2.Zero;

        // MagicShield state & motion blur trail history (18 positions = 3x cache trails!)
        private bool magicShieldActive = false;
        private Vector2[] oldBodyPos = new Vector2[18];

        private enum MoveState { Pursue, Pause, BackwardPace }
        private MoveState moveState = MoveState.Pursue;
        private int moveStateTimer = 0;

        // Mouth transition progress per head: [0] = Back, [1] = Middle, [2] = Front
        private float[] mouthOpenProgress = new float[3];

        private bool wasInAir = false;

        public override void SetDefaults()
        {
            NPC.width = 170;
            NPC.height = 130;
            ExpertDamage.Contact(NPC, ContactDamage);
            NPC.defense = 30;
            NPC.lifeMax = 100000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.value = 20000f;
            NPC.npcSlots = 10;
            NPC.scale = 1f;
            NPC.knockBackResist = 0.1f;
            NPC.lavaImmune = true;
            NPC.buffImmune[BuffID.Venom] = true;
            NPC.buffImmune[BuffID.Confused] = true;
            NPC.buffImmune[BuffID.CursedInferno] = true;
            NPC.buffImmune[BuffID.OnFire] = true;

            tsorcRevampGlobalNPC navigation = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            navigation.UsesOwnDespawnHandler = true;
            navigation.SegmentPoiseShare = 1f; // Hits on HydraHeadHurtbox build stagger like body hits
            despawnHandler = new NPCDespawnHandler(DustID.MagicMirror);
            navigation.NavSearchRadius = 24;
            navigation.MaxJumpPower = 0f; // No jumping for navigation/evasion
            navigation.MaxJumpBoost = 0f;
            navigation.BeastSinkMaxTiles = 2;
            navigation.PatrolMode = NPCs.PatrolMode.Wander;

            attackCooldown = 90;
            middleAttackCooldown = 120;
            holyBeamCooldown = 0;
            moveState = MoveState.Pursue;
            moveStateTimer = 0;
        }

        void TryStartAttack(Player player)
        {
            if (attackCooldown > 0 || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            if (NPC.velocity.Y != 0f)
            {
                return;
            }

            // Pick attack: enforce 4-second cooldown (240 ticks) on ConsecratedLight (holy beam)
            List<AttackID> validAttacks = new List<AttackID>();
            foreach (AttackID atk in AvailableAttacks)
            {
                if (atk == AttackID.ConsecratedLight && holyBeamCooldown > 0)
                {
                    continue;
                }
                if (atk == AttackID.SmiteMark && smiteCloseCooldown > 0 && NPC.Distance(player.Center) <= ShieldRange)
                {
                    continue;
                }
                if (atk == AttackID.FlameBreath && !CanBreathe(player))
                {
                    continue;
                }
                validAttacks.Add(atk);
            }

            if (validAttacks.Count == 0)
            {
                return;
            }

            currentAttack = validAttacks[Main.rand.Next(validAttacks.Count)];
            NPC.netUpdate = true;

            switch (currentAttack)
            {
                case AttackID.ConsecratedLight:
                    lockedDirection = player.Center.X >= NPC.Center.X ? 1 : -1;
                    phase = Phase.AimLock;
                    phaseTimer = 0;
                    holyBeamCooldown = 240; // 4 second cooldown on yellow beam attack!
                    break;
                case AttackID.SmiteMark:
                    smiteMarksRemaining = RollSmiteMarkCount();
                    BeginNextSmiteMark(player);
                    break;
                case AttackID.FireballBarrage:
                    lockedDirection = player.Center.X >= NPC.Center.X ? 1 : -1;
                    phase = Phase.FireballCharge;
                    phaseTimer = 0;
                    break;
                case AttackID.FlameBreath:
                    phase = Phase.FlameBreath;
                    phaseTimer = 0;
                    breathSide = 1;
                    if (Main.rand.NextBool())
                    {
                        breathSide = -1;
                    }
                    break;
            }
        }

        void TickIndependentBite(Player player)
        {
            if (middleAttackCooldown > 0)
            {
                middleAttackCooldown--;
            }

            float distToPlayer = Vector2.Distance(player.Center, NPC.Center);
            bool playerInFront = (player.Center.X - NPC.Center.X) * facing >= -32f;

            // Trigger middle head attack when off cooldown (HydraScream at close range, LungeBite up to 550px long range)
            if (middleAttackTimer == 0 && middleAttackCooldown == 0 && playerInFront && phase != Phase.FlameBreath && Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (distToPlayer < 550f)
                {
                    middleAttackTimer = 1;
                    middleAttackCooldown = 260; // ~4.3s cooldown

                    if (MathF.Abs(player.Center.X - NPC.Center.X) < LungeBiteMinRange)
                    {
                        // The neck can't fold back this far, so only the scream can hit
                        currentMiddleAttack = AttackID.HydraScream;
                    }
                    else if (distToPlayer < 250f)
                    {
                        // In close range (< 250px): 50% HydraScream, 50% LungeBite
                        currentMiddleAttack = Main.rand.NextBool(2) ? AttackID.HydraScream : AttackID.LungeBite;
                    }
                    else
                    {
                        // In long range (250px..550px): 100% LungeBite (3x range physical bite!)
                        currentMiddleAttack = AttackID.LungeBite;
                    }

                    if (currentMiddleAttack == AttackID.LungeBite)
                    {
                        lungeFollowUps = Main.rand.Next(1, MaxLungeFollowUps + 1);
                    }
                    NPC.netUpdate = true;
                }
            }

            if (middleAttackTimer > 0)
            {
                middleAttackTimer++;

                Vector2 headPos = MiddleHeadWorldPosition != Vector2.Zero ? MiddleHeadWorldPosition : NPC.Center;

                if (currentMiddleAttack == AttackID.HydraScream)
                {
                    TickHydraScream(player, headPos);
                }
                else if (currentMiddleAttack == AttackID.LungeBite)
                {
                    TickLungeBite(player, headPos);
                }
            }
        }

        void TickHydraScream(Player player, Vector2 headPos)
        {
            // screamState: 0 = Telegraph (60t), 1 = Vacuum Pull (max 300t or dist <= 150px), 2 = Dodge Window (30t), 3 = Scream Blast (1t), 4 = Hold & Retract (90t)
            if (screamState == 0)
            {
                // 1. 60-Tick Windup Telegraph: rear back + mouth purple dust burst
                screamSubTimer++;
                float progress = screamSubTimer / 60f;
                middleAttackProgress = MathHelper.Lerp(0f, -0.25f, MathF.Sin(progress * MathHelper.PiOver2));

                if (screamSubTimer == 1)
                {
                    SoundEngine.PlaySound(SoundID.Zombie7 with { Volume = 0.75f, Pitch = -0.2f }, headPos);
                }

                // Burst of purple dusts at middle head mouth
                if (!Main.dedServ && Main.rand.NextBool(2))
                {
                    int d1 = Dust.NewDust(headPos - new Vector2(16f, 16f), 32, 32, DustID.ShadowbeamStaff, 0f, 0f, 100, default, 1.4f);
                    Main.dust[d1].noGravity = true;
                    int d2 = Dust.NewDust(headPos - new Vector2(16f, 16f), 32, 32, DustID.Shadowflame, 0f, 0f, 100, default, 1.2f);
                    Main.dust[d2].noGravity = true;
                }

                if (screamSubTimer >= 60)
                {
                    screamState = 1;
                    screamSubTimer = 0;
                }
            }
            else if (screamState == 1)
            {
                // 2. Vacuum Pull Phase (Part 1 of Attack): pulls player toward middle head until dist <= 150px or 300t (5s)
                screamSubTimer++;
                middleAttackProgress = -0.25f; // Hold reared back position

                // Sustained horizontal pull toward Hydra's body (exact Witchking pull physics!)
                float xDiff = player.Center.X - NPC.Center.X;
                float yDiff = player.Center.Y - NPC.Center.Y;

                float xSign = xDiff > 0 ? 1 : -1;
                float ySign = yDiff > 0 ? 1 : -1;

                float strength = 3.0f;

                // Pull gets stronger as player is farther away
                player.velocity.X -= (xDiff / 3000f + strength * 0.050f * xSign) * (1f + strength * 0.115f);

                // Only apply Y pull if player is currently midair - prevents ground collision flick bug!
                if (player.velocity.Y != 0f)
                {
                    player.velocity.Y -= (yDiff / 800f + strength * 0.03f * ySign);
                }

                // Visual pull effects: WitchkingsGrasp debuff + purple dust streams from player to head
                player.AddBuff(ModContent.BuffType<Buffs.Debuffs.WitchkingsGrasp>(), 5, false);
                for (int k = 0; !Main.dedServ && k < 2; k++)
                {
                    Vector2 offset = Main.rand.NextVector2Circular(16f, 16f);
                    Vector2 dustPos = player.position + offset;
                    Vector2 vel = (headPos - dustPos).SafeNormalize(Vector2.Zero) * Main.rand.NextFloat(8f, 15f);
                    Dust.NewDustPerfect(dustPos + vel, DustID.ShadowbeamStaff, vel, Scale: Main.rand.NextFloat(0.9f, 1.4f)).noGravity = true;
                    Dust.NewDustPerfect(dustPos + vel, DustID.Shadowflame, vel * 0.8f, Scale: Main.rand.NextFloat(0.8f, 1.2f)).noGravity = true;
                }

                // Check pull completion: reached 150px area OR 5 seconds elapsed!
                float distToHead = Vector2.Distance(player.Center, headPos);
                if (Main.netMode != NetmodeID.MultiplayerClient && (distToHead <= 150f || screamSubTimer >= 300))
                {
                    screamState = 2; // Transition to 30-tick reaction window!
                    screamSubTimer = 0;
                    tsorcRevampAIs.SpawnTelegraphFlash(NPC, Color.White, headPos); // White telegraph flash at pull end!
                    middleLockedDir = (player.Center - headPos).SafeNormalize(NPC.direction == 1 ? Vector2.UnitX : -Vector2.UnitX);
                }
            }
            else if (screamState == 2)
            {
                // 3. 30-Tick Reaction Window: pull stops, white flash shown, gives player window to dodge roll out of 250px radius!
                screamSubTimer++;
                middleAttackProgress = MathHelper.Lerp(-0.25f, 0.0f, screamSubTimer / 30f);

                if (screamSubTimer >= 30)
                {
                    screamState = 3;
                    screamSubTimer = 0;
                }
            }
            else if (screamState == 3)
            {
                // 4. Scream Blast Release (Part 2 of Attack): Wyvern/wraith scream + 250px ExplosionFlash & ShockwaveEffect VFX + 250px damage hitbox!
                screamSubTimer++;
                middleAttackProgress = 1.0f;

                if (screamSubTimer == 1)
                {
                    // Existing Wyvern/wraith scream sound
                    SoundEngine.PlaySound(SoundID.DD2_WyvernScream with { Volume = 0.85f, Pitch = -0.1f }, headPos);
                    UsefulFunctions.ScreenShake(headPos, 6.0f, 15, 12f, 600f);

                    // Original 250px ExplosionFlash & ShockwaveEffect VFX rings!
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), headPos, Vector2.Zero, ModContent.ProjectileType<ExplosionFlash>(), 0, 0, Main.myPlayer, 550, 20);
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), headPos, Vector2.Zero, ModContent.ProjectileType<ShockwaveEffect>(), 0, 0, Main.myPlayer, 520, 60);
                    }

                    // Burst of purple and red dust
                    for (int i = 0; !Main.dedServ && i < 30; i++)
                    {
                        Vector2 dustSpeed = Main.rand.NextVector2Circular(20f, 20f);
                        int d1 = Dust.NewDust(headPos, 0, 0, DustID.ShadowbeamStaff, dustSpeed.X, dustSpeed.Y, 0, default, 1.8f);
                        Main.dust[d1].noGravity = true;
                        int d2 = Dust.NewDust(headPos, 0, 0, DustID.Firework_Red, dustSpeed.X, dustSpeed.Y, 0, default, 1.8f);
                        Main.dust[d2].noGravity = true;
                    }

                    // Serpent Cloak: the attack is aimed at the decoy spot, but it hits whoever is really standing in it.
                    using var realPositions = Content.Items.Accessories.Mobility.CloakingSerpentScale.SerpentCloakDecoySystem.UseRealPositions();

                    // 250px damage hitbox matching 250px VFX rings!
                    if (Vector2.Distance(player.Center, headPos) < 250f && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        int dir = player.Center.X >= NPC.Center.X ? 1 : -1;
                        player.Hurt(Terraria.DataStructures.PlayerDeathReason.ByNPC(NPC.whoAmI), ScreamDamage, dir);
                    }
                }

                screamState = 4;
                screamSubTimer = 0;
            }
            else if (screamState == 4)
            {
                // 5. Peak Hold (45t) & Retraction (45t)
                screamSubTimer++;

                if (screamSubTimer <= 45)
                {
                    middleAttackProgress = 1.0f;
                }
                else if (screamSubTimer <= 90)
                {
                    float retractProg = (screamSubTimer - 45) / 45f;
                    float ease = 0.5f * (1f + MathF.Cos(retractProg * MathHelper.Pi));
                    middleAttackProgress = MathHelper.Lerp(0.0f, 1.0f, ease);
                }
                else
                {
                    middleAttackTimer = 0;
                    middleAttackProgress = 0f;
                    screamState = 0;
                    screamSubTimer = 0;
                }
            }
        }

        void TickLungeBite(Player player, Vector2 headPos)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            int retractStart = LungeBiteFirstTick + lungeFollowUps * LungeBiteIntervalTicks + LungeBiteRecoveryTicks;

            if (middleAttackTimer > retractStart)
            {
                float retract = (middleAttackTimer - retractStart) / (float)LungeBiteRetractTicks;
                middleAttackProgress = MathHelper.SmoothStep(LungeBiteHangExtension, 0f, retract);
                middleHeadLock = 0f;
                lungeJaw = 0f;

                if (retract >= 1f)
                {
                    middleAttackTimer = 0;
                    middleAttackProgress = 0f;
                    middleAttackCooldown = LungeBiteCooldown;
                }
                return;
            }

            // Bite 0 is the lunge. An index past lungeFollowUps means no bite is left, only the recovery.
            int biteIndex = 0;
            if (middleAttackTimer > LungeBiteFirstTick)
            {
                biteIndex = 1 + (middleAttackTimer - LungeBiteFirstTick - 1) / LungeBiteIntervalTicks;
            }
            int untilBite = LungeBiteFirstTick + biteIndex * LungeBiteIntervalTicks - middleAttackTimer;
            int followUpTell = LungeBitePullbackTicks + LungeBiteStrikeTicks;

            // The body can't turn while the head is out. Give up the remaining bites once the player is behind it.
            if (authority && biteIndex > 0 && biteIndex <= lungeFollowUps && untilBite == followUpTell
                && (player.Center.X - NPC.Center.X) * facing < -32f)
            {
                lungeFollowUps = biteIndex - 1;
                NPC.netUpdate = true;
            }
            bool biting = biteIndex <= lungeFollowUps;

            if (biteIndex == 0)
            {
                lungeJaw = 1f;
                if (middleAttackTimer <= LungeBiteTelegraphTicks)
                {
                    // Rear back.
                    float rear = MathF.Sin(middleAttackTimer / (float)LungeBiteTelegraphTicks * MathHelper.PiOver2);
                    middleAttackProgress = MathHelper.Lerp(0f, -0.25f, rear);
                    middleHeadLock = 0f;
                }
                else
                {
                    // Creep toward the player, then accelerate. The fourth power keeps most of the speed for the end.
                    float travel = (middleAttackTimer - LungeBiteTelegraphTicks) / (float)LungeBiteTravelTicks;
                    float eased = 0.35f * travel + 0.65f * MathF.Pow(travel, 4f);
                    middleAttackProgress = MathHelper.Lerp(-0.25f, 1f, eased);
                    middleHeadLock = MathHelper.SmoothStep(0f, 1f, travel * 2f);
                }
            }
            else
            {
                // Hang loosely in the air after a bite. The jaw stays shut a moment, then sags open.
                int sinceBite = LungeBiteIntervalTicks - untilBite;
                middleAttackProgress = MathHelper.SmoothStep(1f, LungeBiteHangExtension, sinceBite / 30f);
                middleHeadLock = 1f - MathHelper.SmoothStep(0f, 1f, (sinceBite - 15) / 30f);
                lungeJaw = 0.25f;
                if (sinceBite <= 12)
                {
                    lungeJaw = 0f;
                }

                if (biting && untilBite <= followUpTell)
                {
                    lungeJaw = 1f;
                    if (untilBite >= LungeBiteStrikeTicks)
                    {
                        // Follow-up tell: draw the head back with the jaw opening.
                        float pullback = (followUpTell - untilBite) / (float)LungeBitePullbackTicks;
                        middleAttackProgress = MathHelper.SmoothStep(LungeBiteHangExtension, LungeBitePullbackExtension, pullback);
                    }
                    else
                    {
                        float strike = 1f - untilBite / (float)LungeBiteStrikeTicks;
                        float eased = 0.35f * strike + 0.65f * MathF.Pow(strike, 4f);
                        middleAttackProgress = MathHelper.Lerp(LungeBitePullbackExtension, 1f, eased);
                        middleHeadLock = MathHelper.SmoothStep(0f, 1f, strike * 2f);
                    }
                }
            }

            if (!biting)
            {
                return;
            }

            bool telling = biteIndex == 0 || untilBite <= followUpTell;
            if (telling && untilBite >= LungeBiteAimLockTicks)
            {
                // Measure the reach from the strike pose. Measuring from the reared head
                // would put the bite above a grounded player.
                Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
                Vector2 target = player.Center - root;
                rig.Evaluate(facing, (int)stride, -1, poseClock, target, mouthOpenProgress, 1f, Vector2.Zero, 1f);
                Vector2 wanted = rig.BiteOffset(facing, target);
                if (middleAttackTimer <= LungeBiteTelegraphTicks)
                {
                    // Nothing is extended yet, so the aim can jump.
                    biteOffset = wanted;
                }
                else
                {
                    Vector2 correction = wanted - biteOffset;
                    if (correction.Length() > LungeBiteAimSpeed)
                    {
                        correction = Vector2.Normalize(correction) * LungeBiteAimSpeed;
                    }
                    biteOffset += correction;
                }

                if (authority && untilBite == LungeBiteAimLockTicks)
                {
                    NPC.netUpdate = true;
                }
            }

            // Snarl as each tell begins. Tick 5 for the first, so a client that joins the attack a tick late still hears it.
            if (middleAttackTimer == 5 || (biteIndex > 0 && untilBite == followUpTell))
            {
                SoundEngine.PlaySound(SoundID.Zombie7 with { Volume = 0.8f, Pitch = -0.1f }, headPos);
            }

            if (untilBite == LungeBiteFlashTicks)
            {
                tsorcRevampAIs.SpawnTelegraphFlash(NPC, Color.White, headPos);
            }

            if (untilBite <= 2)
            {
                // The jaw needs these ticks to close, so it shuts as the hit lands.
                lungeJaw = 0f;
            }

            if (untilBite == 0)
            {
                UpdatePose(player.Center);
                headPos = MiddleHeadWorldPosition;
                SoundEngine.PlaySound(SoundID.Item1 with { Volume = 0.9f, Pitch = -0.3f }, headPos);
                UsefulFunctions.ScreenShake(headPos, 3.5f, 10, 8f, 500f);
            }

            if (authority && untilBite == LungeBiteLiveLead)
            {
                int damage = LungeBiteDamage;
                if (biteIndex > 0)
                {
                    damage = LungeFollowUpDamage;
                }

                int bite = Projectile.NewProjectile(NPC.GetSource_FromAI(), headPos, Vector2.Zero,
                    ModContent.ProjectileType<HydraBiteHitbox>(), ExpertDamage.Projectile(damage), 0f, Main.myPlayer, NPC.whoAmI);
                if (bite < Main.maxProjectiles)
                {
                    Main.projectile[bite].timeLeft = LungeBiteLiveTicks;
                }
            }
        }

        // The stream has to reach a player who isn't right under the mouth, and the scream's pull must never drag them into it.
        bool CanBreathe(Player player)
        {
            bool screaming = middleAttackTimer > 0 && currentMiddleAttack == AttackID.HydraScream;
            bool repeating = currentAttack == AttackID.FlameBreath;
            Vector2 toPlayer = player.Center - BackHeadWorldPosition;
            float degrees = MathHelper.ToDegrees(MathF.Atan2(toPlayer.Y, toPlayer.X * facing));
            bool inArc = degrees >= BreathHighestAim && degrees <= BreathLowestAim;
            return !screaming && !repeating && inArc && Vector2.Distance(BackHeadWorldPosition, player.Center) <= BreathMaxRange
                && Collision.CanHitLine(BackHeadWorldPosition, 1, 1, player.position, player.width, player.height);
        }

        // Degrees below level from the back mouth to the player, in front of the body. A player under or behind the mouth
        // reads as nearly straight down.
        float BreathAngleTo(Player player)
        {
            Vector2 toPlayer = player.Center - BackHeadWorldPosition;
            float forward = Math.Max(8f, toPlayer.X * facing);
            float degrees = MathHelper.ToDegrees(MathF.Atan2(toPlayer.Y, forward));
            return MathHelper.Clamp(degrees, BreathHighestAim, BreathLowestAim);
        }

        // Where the back head points this tick. It drifts to the start of the sweep during the tell, follows the stream while
        // burning, then returns to watching the player.
        Vector2 BreathDirection(Player player)
        {
            int burnTick = Math.Clamp(phaseTimer - BreathTellTicks - 1, 0, BreathBurnTicks - 1);
            float stream = breathCenterAngle + BreathDegreesPerTick * (burnTick - BreathBurnTicks * 0.5f) * breathSide;
            int burnEnd = BreathTellTicks + BreathBurnTicks;
            float weight = MathHelper.SmoothStep(0f, 1f, phaseTimer / (float)BreathTellTicks);
            if (phaseTimer > burnEnd)
            {
                weight = 1f - MathHelper.SmoothStep(0f, 1f, (phaseTimer - burnEnd) / 25f);
            }

            float degrees = MathHelper.Lerp(BreathAngleTo(player), stream, weight);
            float radians = MathHelper.ToRadians(degrees);
            return new Vector2(MathF.Cos(radians) * facing, MathF.Sin(radians));
        }

        void TickFlameBreath(Player player)
        {
            phaseTimer++;
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Vector2 mouth = BackHeadWorldPosition;
            int burnEnd = BreathTellTicks + BreathBurnTicks;

            if (phaseTimer <= BreathTellTicks)
            {
                // The whole arc has to stay in front, so its middle gives way near the limits.
                float halfArc = BreathDegreesPerTick * BreathBurnTicks * 0.5f;
                breathCenterAngle = MathHelper.Clamp(BreathAngleTo(player), BreathHighestAim + halfArc, BreathLowestAim - halfArc);

                // Tick 3, so a client that joins the attack a tick late still hears it.
                if (phaseTimer == 3)
                {
                    SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.5f }, mouth);
                }

                if (phaseTimer == BreathCommitTick)
                {
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.6f, Pitch = 0.5f }, mouth);
                    tsorcRevampAIs.SpawnTelegraphFlash(NPC, DemonElement.TintColor(DemonTier.Oolacile), mouth);
                }

                if (authority && phaseTimer == BreathTellTicks)
                {
                    NPC.netUpdate = true;
                }

                BreathEmber(mouth, phaseTimer / (float)BreathTellTicks);
                return;
            }

            if (phaseTimer <= burnEnd)
            {
                int burnTick = phaseTimer - BreathTellTicks - 1;
                if (burnTick % 12 == 0)
                {
                    SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.6f }, mouth);
                }
                Lighting.AddLight(mouth, DemonElement.BreathLightColor(DemonTier.Oolacile));

                if (authority && burnTick % BreathShotInterval == 0)
                {
                    Vector2 velocity = BreathDirection(player) * DemonBreath.Speed + Main.rand.NextVector2Circular(0.6f, 0.6f);
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), mouth, velocity, ModContent.ProjectileType<DemonBreath>(),
                        ExpertDamage.Projectile(BreathExpertDamage), 0f, Main.myPlayer, (float)DemonTier.Oolacile);
                }
                return;
            }

            // Recovery: the head pants smoke.
            if (phaseTimer == burnEnd + 1)
            {
                SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/breath1") with { Volume = 0.5f }, mouth);
            }

            for (int i = 0; !Main.dedServ && i < 2; i++)
            {
                Vector2 spot = mouth + Main.rand.NextVector2Circular(14f, 10f);
                Vector2 drift = new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), 0.6f);
                Dust.NewDustPerfect(spot, DustID.Smoke, drift, 120, Color.DimGray, 1.3f);
            }

            if (phaseTimer >= burnEnd + BreathRecoveryTicks)
            {
                attackCooldown = RecoveryTicks;
                phase = Phase.Chase;
                phaseTimer = 0;
            }
        }

        // Smoulders at the mouth for the first 40% of the tell, then swells until the flames come out.
        void BreathEmber(Vector2 mouth, float progress)
        {
            if (Main.dedServ)
            {
                return;
            }

            float swell = MathHelper.Clamp((progress - 0.4f) / 0.6f, 0f, 1f);
            float scale = MathHelper.Lerp(0.8f, 1.6f, swell);
            int count = 2 + (int)(swell * 2f);
            for (int i = 0; i < count; i++)
            {
                Vector2 spot = mouth + Main.rand.NextVector2Circular(5f, 5f);
                Dust ember = Dust.NewDustPerfect(spot, DustID.Torch, Main.rand.NextVector2Circular(0.8f, 0.8f), 0, default, scale);
                ember.noGravity = true;
            }

            // Sparks drawn into the mouth, so the charge reads from a distance.
            Vector2 offset = Main.rand.NextVector2CircularEdge(34f, 34f);
            Dust spark = Dust.NewDustPerfect(mouth + offset, DustID.OrangeTorch, offset * -0.07f, 20, default, Main.rand.NextFloat(0.7f, 0.95f));
            spark.noGravity = true;
            Lighting.AddLight(mouth, DemonElement.BreathLightColor(DemonTier.Oolacile) * (0.3f + scale * 0.4f));
        }

        // Only the breath tell can be interrupted. Every other attack plays on, as before.
        public void OnStagger(NPC npc)
        {
            if (phase == Phase.FlameBreath)
            {
                attackCooldown = RecoveryTicks;
                phase = Phase.Chase;
                phaseTimer = 0;
                NPC.netUpdate = true;
            }
        }

        // Keeps one hittable target on every head for the whole fight.
        void EnsureHeadHurtboxes()
        {
            int type = ModContent.NPCType<HydraHeadHurtbox>();
            for (int head = 0; head < HeadHurtboxes.Length; head++)
            {
                int index = HeadHurtboxes[head];
                if (index >= 0)
                {
                    NPC current = Main.npc[index];
                    if (current.active && current.type == type && (int)current.ai[0] == NPC.whoAmI && (int)current.ai[1] == head)
                    {
                        continue;
                    }
                }

                HeadHurtboxes[head] = -1;
                GetHeadLine(head, out Vector2 skull, out Vector2 snout);
                Vector2 middle = (skull + snout) * 0.5f;
                int spawned = NPC.NewNPC(NPC.GetSource_FromAI(), (int)middle.X, (int)middle.Y, type, ai0: NPC.whoAmI, ai1: head);
                if (spawned < Main.maxNPCs)
                {
                    HeadHurtboxes[head] = spawned;
                    Main.npc[spawned].realLife = NPC.whoAmI;
                    Main.npc[spawned].netUpdate = true;
                }
            }
        }

        void TickFireballCharge(Player player)
        {
            NPC.direction = lockedDirection;
            NPC.spriteDirection = lockedDirection;

            phaseTimer++;

            Vector2 mouthPos = BackHeadWorldPosition != Vector2.Zero ? BackHeadWorldPosition : NPC.Center;

            if (phaseTimer == 1)
            {
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.85f, Pitch = -0.1f }, mouthPos);
            }

            // 40-tick Torch Dust Converging Telegraph at Back Head Mouth
            if (!Main.dedServ && phaseTimer <= 40)
            {
                float progress = phaseTimer / 40f;
                for (int i = 0; i < 3; i++)
                {
                    Vector2 ringOffset = Main.rand.NextVector2CircularEdge(36f, 36f) * (1f - progress * 0.5f);
                    int spark = Dust.NewDust(mouthPos + ringOffset, 4, 4, DustID.Torch, 0f, 0f, 100, default, 1.4f + progress * 0.4f);
                    Main.dust[spark].noGravity = true;
                    Main.dust[spark].velocity = -ringOffset * 0.05f;
                }
            }

            if (phaseTimer == 40)
            {
                FireFireballBarrage(player, mouthPos);
                attackCooldown = RecoveryTicks;
                phase = Phase.Chase;
                phaseTimer = 0;
            }
        }

        void FireFireballBarrage(Player player, Vector2 spawnPos)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.9f, Pitch = -0.1f }, spawnPos);

            int projType = ModContent.ProjectileType<SmallGolemFireball>();
            Vector2 toPlayerDir = (player.Center - spawnPos).SafeNormalize(Vector2.UnitX * NPC.direction);

            void SpawnFireball(Vector2 velocity, int expertDamage)
            {
                int damage = ExpertDamage.Projectile(expertDamage);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), spawnPos, velocity, projType, damage, 0f, Main.myPlayer);
            }

            // Roll 1 of 6 distinct firing patterns
            int pattern = Main.rand.Next(6);

            switch (pattern)
            {
                case 0: // Pattern 0: Direct Heavy Fast Fireball
                    SpawnFireball(toPlayerDir * 11f, 180);
                    break;

                case 1: // Pattern 1: 3-Shot Fan Spread (28 degree fan)
                    for (int i = -1; i <= 1; i++)
                    {
                        Vector2 vel = toPlayerDir.RotatedBy(MathHelper.ToRadians(i * 14f)) * 9.5f;
                        SpawnFireball(vel, 140);
                    }
                    break;

                case 2: // Pattern 2: 5-Shot Arc Volley (48 degree wide arc)
                    for (int i = -2; i <= 2; i++)
                    {
                        Vector2 vel = toPlayerDir.RotatedBy(MathHelper.ToRadians(i * 12f)) * 8.5f;
                        SpawnFireball(vel, 120);
                    }
                    break;

                case 3: // Pattern 3: High Mortar Rain Arc
                    for (int i = -1; i <= 1; i++)
                    {
                        Vector2 vel = new Vector2((player.Center.X - spawnPos.X) * 0.022f + i * 2.5f, -11f);
                        SpawnFireball(vel, 140);
                    }
                    break;

                case 4: // Pattern 4: 2-Shot Pincher Target (flanks left and right of player)
                    SpawnFireball(toPlayerDir.RotatedBy(MathHelper.ToRadians(-15f)) * 10f, 152);
                    SpawnFireball(toPlayerDir.RotatedBy(MathHelper.ToRadians(15f)) * 10f, 152);
                    break;

                case 5: // Pattern 5: V-Formation Crossfire (4 fireballs in V-shape)
                    float[] speeds = { 7.5f, 10.5f, 10.5f, 7.5f };
                    float[] angles = { -18f, -6f, 6f, 18f };
                    for (int i = 0; i < 4; i++)
                    {
                        SpawnFireball(toPlayerDir.RotatedBy(MathHelper.ToRadians(angles[i])) * speeds[i], 128);
                    }
                    break;
            }
        }

        void TickAimLock()
        {
            NPC.direction = lockedDirection;
            NPC.spriteDirection = lockedDirection;

            phaseTimer++;
            if (phaseTimer == 1)
            {
                tsorcRevampAIs.SpawnTelegraphFlash(NPC, new Color(255, 220, 90));
            }

            if (phaseTimer >= AimLockTicks)
            {
                FireCurrentAttack();
                attackCooldown = RecoveryTicks;
                phase = Phase.Chase;
                phaseTimer = 0;
            }
        }

        void FireCurrentAttack()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            switch (currentAttack)
            {
                case AttackID.ConsecratedLight:
                    Vector2 spawnPos = FrontHeadWorldPosition != Vector2.Zero ? FrontHeadWorldPosition : NPC.Center;
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), spawnPos, Vector2.UnitY, ModContent.ProjectileType<EnemyConsecratedLight>(), ExpertDamage.Projectile(140), 0f, Main.myPlayer, 0f, NPC.whoAmI);
                    holyBeamActiveTimer = 135;
                    break;
            }
        }

        int RollSmiteMarkCount()
        {
            float lifeLostFraction = MathHelper.Clamp(1f - (NPC.life / (float)NPC.lifeMax), 0f, 1f);
            int count = 1;
            while (count < MaxSmiteMarks && Main.rand.NextFloat() < lifeLostFraction)
            {
                count++;
            }
            return count;
        }

        void BeginNextSmiteMark(Player player)
        {
            smiteMarkTimer = 0;
            smiteMarkLocked = false;
            smiteMarkPosition = player.Center;
            phase = Phase.SmiteMark;
            phaseTimer = 0;
            tsorcRevampAIs.SpawnTelegraphFlash(NPC, new Color(255, 220, 90));
        }

        void TickSmiteMark(Player player)
        {
            smiteMarkTimer++;

            if (!smiteMarkLocked)
            {
                smiteMarkPosition = player.Center;
                if (smiteMarkTimer >= SmiteFireTick - SmiteLockTick && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    smiteMarkLocked = true;
                    tsorcRevampAIs.SpawnTelegraphFlash(NPC, new Color(255, 220, 90), smiteMarkPosition);
                }
            }

            SpawnSmiteMarkDust(smiteMarkPosition, smiteMarkTimer / (float)SmiteFireTick);

            if (smiteMarkTimer >= SmiteFireTick)
            {
                FireConsecratedLightning(smiteMarkPosition);
                smiteMarksRemaining--;

                if (smiteMarksRemaining > 0)
                {
                    phase = Phase.SmiteInterval;
                    phaseTimer = 0;
                }
                else
                {
                    attackCooldown = RecoveryTicks;
                    smiteCloseCooldown = RecoveryTicks + SmiteCloseExtraCooldown;
                    phase = Phase.Chase;
                    phaseTimer = 0;
                }
            }
        }

        void TickSmiteInterval(Player player)
        {
            phaseTimer++;
            if (phaseTimer >= SmiteIntervalTicks)
            {
                BeginNextSmiteMark(player);
            }
        }

        void SpawnSmiteMarkDust(Vector2 position, float progress)
        {
            if (Main.netMode == NetmodeID.Server)
            {
                return;
            }

            // Converging yellow-gold ring plus rising sparks so the mark reads clearly against dark tiles
            float ringRadius = MathHelper.Lerp(54f, 24f, progress);
            int goldCount = 3 + (int)(progress * 3f);

            for (int i = 0; i < goldCount; i++)
            {
                Vector2 ringOffset = Main.rand.NextVector2CircularEdge(ringRadius, ringRadius);
                Vector2 ringVelocity = -ringOffset * 0.045f;
                float goldScale = 1.15f + progress * 0.45f;
                Dust goldDust = Dust.NewDustPerfect(position + ringOffset, DustID.GoldFlame, ringVelocity, 40, default, goldScale);
                goldDust.noGravity = true;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 innerOffset = Main.rand.NextVector2Circular(22f, 22f);
                Vector2 risingVelocity = new Vector2(Main.rand.NextFloat(-0.4f, 0.4f), -1.6f - progress * 1.4f);
                float yellowScale = 1.0f + progress * 0.35f;
                Dust yellowSpark = Dust.NewDustPerfect(position + innerOffset, DustID.YellowTorch, risingVelocity, 40, default, yellowScale);
                yellowSpark.noGravity = true;
            }

            if (Main.rand.NextBool(2))
            {
                Vector2 coreOffset = Main.rand.NextVector2Circular(16f, 16f);
                float coreScale = 0.85f + progress * 0.3f;
                Dust coreSpark = Dust.NewDustPerfect(position + coreOffset, DustID.WhiteTorch, Vector2.Zero, 60, default, coreScale);
                coreSpark.noGravity = true;
            }
        }

        void FireConsecratedLightning(Vector2 position)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }
            // Shifted 32px lower (204f Y offset instead of 236f) so the bottom edge of lightning animation hits the ground
            Vector2 spawnPosition = position - new Vector2(0f, 204f);
            Projectile.NewProjectile(NPC.GetSource_FromThis(), spawnPosition, Vector2.Zero, ModContent.ProjectileType<ConsecratedLightning>(), ExpertDamage.Projectile(SmiteDamage), 0f, Main.myPlayer);
        }

        // Turning slam: brace 0-17, rear to 57 degrees by 49, flip at 57, drop 63-86.
        // Both forefeet share one 80-88 contact window. Recovery 89-131 is harmless.
        public override void AI()
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            if (authority && !Exiting)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
                if (despawnHandler.IsDespawning)
                {
                    BeginExit(Phase.Retreat);
                }
            }

            if (Exiting)
            {
                TickExit(authority);
                return;
            }

            if (!NPC.HasValidTarget)
            {
                return;
            }

            Player player = Main.player[NPC.target];
            float horizontal = player.Center.X - NPC.Center.X;
            if (facing == 0)
            {
                if (!authority)
                {
                    return;
                }
                facing = horizontal >= 0f ? 1 : -1;
                NPC.netUpdate = true;
            }

            poseClock++;
            float idleTarget = 0f;
            if (turnTick < 0 && MathF.Abs(NPC.velocity.X) < 0.1f)
            {
                idleTarget = 1f;
            }
            idle = MathHelper.Lerp(idle, idleTarget, 0.12f);
            NPC.rotation = 0f;
            NPC.direction = facing;
            NPC.spriteDirection = facing;
            if (attackCooldown > 0)
            {
                attackCooldown--;
            }
            if (holyBeamCooldown > 0)
            {
                holyBeamCooldown--;
            }
            if (smiteCloseCooldown > 0)
            {
                smiteCloseCooldown--;
            }
            if (holyBeamActiveTimer > 0)
            {
                holyBeamActiveTimer--;
            }
            if (turnCooldown > 0)
            {
                turnCooldown--;
            }

            bool behind = horizontal * facing < -32f;
            if (turnTick >= 0)
            {
                if (turnTick < HydraRig.TurnLength - 1)
                {
                    turnTick++;
                }
                else
                {
                    facing = -facing;
                    turnTick = -1;
                    stride = 0f;
                    behindTicks = 0;
                    turnCooldown = 60;
                    moveState = MoveState.Pursue;
                    moveStateTimer = 0;
                    NPC.direction = facing;
                    NPC.spriteDirection = facing;
                    behind = horizontal * facing < -32f;
                    if (authority)
                    {
                        NPC.netUpdate = true;
                    }
                }
            }

            // Commit only on the ground, after the current spell and bite clear.
            // A short dead zone prevents chatter when a player straddles the centre.
            if (authority && turnTick < 0)
            {
                if (behind && NPC.velocity.Y == 0f)
                {
                    behindTicks++;
                }
                else
                {
                    behindTicks = 0;
                }

                if (behindTicks >= 8 && turnCooldown == 0 && phase == Phase.Chase &&
                    middleAttackTimer == 0 && holyBeamActiveTimer == 0)
                {
                    turnTick = 0;
                    turnSequence++;
                    NPC.netUpdate = true;
                }
            }

            if (turnTick >= 0)
            {
                NPC.velocity.X = 0f;
                if (turnTick >= HydraRig.Flip)
                {
                    NPC.direction = -facing;
                    NPC.spriteDirection = -facing;
                }

                for (int i = 0; i < 3; i++)
                {
                    mouthOpenProgress[i] *= 0.75f;
                }

                UpdatePose(player.Center);
                if (!Main.dedServ)
                {
                    if (turnTick == 18)
                    {
                        SoundEngine.PlaySound(SoundID.Zombie7 with { Pitch = -0.35f }, NPC.Center);
                    }

                    if (turnTick >= HydraRig.Impact && turnTick <= HydraRig.LiveEnd && lastImpact != turnSequence)
                    {
                        lastImpact = turnSequence;
                        if (NPC.velocity.Y == 0f)
                        {
                            SlamImpact();
                        }
                    }
                }

                UpdateMagicShield(player);
                return;
            }

            float distToPlayer = Vector2.Distance(player.Center, NPC.Center);
            bool enraged = NPC.life < NPC.lifeMax * 0.2f;
            float accel = enraged ? npcEnrAcSPD : npcAcSPD;
            float topSpeed = enraged ? npcEnrSPD : npcSPD;
            moveStateTimer++;

            // Plant the feet while the middle head is out, so the locked aim holds and the punish window stays put.
            bool lunging = currentMiddleAttack == AttackID.LungeBite && middleAttackTimer >= LungeBiteTelegraphTicks;
            if (behind || lunging)
            {
                NPC.velocity.X *= 0.8f;
            }
            else if (moveState == MoveState.Pursue)
            {
                tsorcRevampAIs.FighterAI(NPC, topSpeed: topSpeed, acceleration: accel, canTeleport: true,
                    doorBreakingDamage: 2, minSurfaceWidth: 4, canWalkBackwards: false, canPounce: false);

                // Closing in is the default. Only after a long chase that ends next to the player does it pause or step back.
                if (distToPlayer < 200f && moveStateTimer > 240 && authority)
                {
                    moveStateTimer = 0;
                    bool backUp = Main.rand.NextBool(4);
                    moveState = backUp ? MoveState.BackwardPace : MoveState.Pause;
                    NPC.netUpdate = true;
                }
            }
            else if (moveState == MoveState.Pause)
            {
                NPC.velocity.X *= 0.82f;
                if (Math.Abs(NPC.velocity.X) < 0.1f)
                {
                    NPC.velocity.X = 0f;
                }

                if (authority && (distToPlayer > 260f || moveStateTimer >= 45))
                {
                    moveState = MoveState.Pursue;
                    moveStateTimer = 0;
                    NPC.netUpdate = true;
                }
            }
            else if (moveState == MoveState.BackwardPace)
            {
                NPC.velocity.X = -facing * topSpeed * 0.45f;
                if (authority && (NPC.collideX || moveStateTimer >= 75 || distToPlayer > 320f))
                {
                    moveState = MoveState.Pursue;
                    moveStateTimer = 0;
                    NPC.netUpdate = true;
                }
            }

            NPC.direction = facing;
            NPC.spriteDirection = facing;
            bool airborne = NPC.velocity.Y != 0f;
            if (!Main.dedServ && wasInAir && !airborne)
            {
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.45f, Pitch = -0.4f }, NPC.Bottom);
                UsefulFunctions.ScreenShake(NPC.Bottom, 3.0f, 10, 8f, 500f);
            }
            wasInAir = airborne;

            // The approved walk plants a foot for 1.36 pixels of travel per tick.
            // Reverse the stride when backing up. Finish a lifted step when stopping.
            float travel = NPC.velocity.X * facing;
            if (!airborne)
            {
                int previousStep = (int)(stride / 36f);
                if (MathF.Abs(travel) > 0.1f)
                {
                    stride += travel / 1.36f;
                }
                else
                {
                    float rest = MathF.Round(stride / 36f) * 36f;
                    stride += Math.Clamp(rest - stride, -1f, 1f);
                }

                stride = (stride + HydraRig.Stride) % HydraRig.Stride;
                if (!Main.dedServ && previousStep != (int)(stride / 36f) && MathF.Abs(travel) > 0.1f)
                {
                    SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 0.4f, Pitch = -0.2f }, NPC.Bottom);
                    UsefulFunctions.ScreenShake(NPC.Bottom, 1.2f, 6, 4f, 300f);
                }
            }

            Phase previousPhase = phase;
            int previousScream = screamState;
            int previousMiddle = middleAttackTimer;
            bool previousLock = smiteMarkLocked;
            if (rig == null)
            {
                UpdatePose(player.Center);
            }

            switch (phase)
            {
                case Phase.Chase:
                    if (!behind)
                    {
                        TryStartAttack(player);
                    }
                    break;
                case Phase.AimLock:
                    TickAimLock();
                    break;
                case Phase.SmiteMark:
                    TickSmiteMark(player);
                    break;
                case Phase.SmiteInterval:
                    TickSmiteInterval(player);
                    break;
                case Phase.FireballCharge:
                    TickFireballCharge(player);
                    break;
                case Phase.FlameBreath:
                    TickFlameBreath(player);
                    break;
            }

            // Poise can break the breath only before its commit flash.
            tsorcRevampGlobalNPC poise = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            bool breathing = phase == Phase.FlameBreath;
            poise.AttackTelegraphing = breathing && phaseTimer <= BreathCommitTick;
            poise.AttackCommitted = breathing && phaseTimer > BreathCommitTick && phaseTimer <= BreathTellTicks + BreathBurnTicks;

            TickIndependentBite(player);
            bool middleChanged = (middleAttackTimer > 0) != (previousMiddle > 0);
            if (authority && (phase != previousPhase || screamState != previousScream || middleChanged ||
                smiteMarkLocked != previousLock))
            {
                NPC.netUpdate = true;
            }

            float backMouth = 0f;
            bool flamesOut = breathing && phaseTimer <= BreathTellTicks + BreathBurnTicks;
            if (phase == Phase.FireballCharge || flamesOut)
            {
                backMouth = 1f;
            }
            else if (breathing)
            {
                backMouth = 0.5f;
            }
            float middleMouth = middleAttackTimer > 0 ? 1f : 0f;
            float middleMouthSpeed = 0.25f;
            if (middleAttackTimer > 0 && currentMiddleAttack == AttackID.LungeBite)
            {
                middleMouth = lungeJaw;
                if (lungeJaw < mouthOpenProgress[1])
                {
                    middleMouthSpeed = 0.6f; // Shut in about three ticks
                }
            }
            bool casting = phase == Phase.AimLock || phase == Phase.SmiteMark || phase == Phase.SmiteInterval;
            float frontMouth = casting || holyBeamActiveTimer > 0 ? 1f : 0f;
            mouthOpenProgress[0] = MathHelper.Lerp(mouthOpenProgress[0], backMouth, 0.25f);
            mouthOpenProgress[1] = MathHelper.Lerp(mouthOpenProgress[1], middleMouth, middleMouthSpeed);
            mouthOpenProgress[2] = MathHelper.Lerp(mouthOpenProgress[2], frontMouth, 0.25f);

            NPC.direction = facing;
            NPC.spriteDirection = facing;
            UpdatePose(player.Center);
            UpdateMagicShield(player);
            if (authority)
            {
                EnsureHeadHurtboxes();
            }
        }

        private void UpdatePose(Vector2 gaze)
        {
            rig ??= new HydraRig(definition);
            Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
            Vector2 direction = middleLockedDir;
            if (direction == Vector2.Zero)
            {
                direction = Vector2.UnitX * facing;
            }

            Vector2 thrust = direction * 110f;
            if (currentMiddleAttack == AttackID.LungeBite)
            {
                thrust = biteOffset;
            }

            Vector2? breathDirection = null;
            if (phase == Phase.FlameBreath && NPC.HasValidTarget)
            {
                breathDirection = BreathDirection(Main.player[NPC.target]);
            }

            float headLock = 0f;
            if (middleAttackTimer > 0 && currentMiddleAttack == AttackID.LungeBite)
            {
                headLock = middleHeadLock;
            }
            else if (middleAttackTimer > ScreamTelegraphTicks)
            {
                headLock = 1f;
            }
            rig.Evaluate(facing, (int)stride, turnTick, poseClock, gaze - root, mouthOpenProgress,
                middleAttackProgress, thrust, headLock, idle, breathDirection);
            BackHeadWorldPosition = root + rig.Muzzles[0];
            MiddleHeadWorldPosition = root + rig.Muzzles[1];
            FrontHeadWorldPosition = root + rig.Muzzles[2];
        }

        public override bool ModifyCollisionData(Rectangle victimHitbox, ref int immunityCooldownSlot,
            ref MultipliableFloat damageMultiplier, ref Rectangle npcHitbox)
        {
            if (turnTick < 0)
            {
                return false;
            }

            // Both feet use the same normal contact cooldown. No invisible torso hit
            // under the raised chest, and no second hit from the settling bounce.
            npcHitbox = Rectangle.Empty;
            if (turnTick < HydraRig.LiveStart || turnTick > HydraRig.LiveEnd || rig == null)
            {
                return false;
            }

            Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
            foreach (Vector2 offset in rig.Claws)
            {
                Vector2 point = root + offset;
                Rectangle pad = Utils.CenteredRectangle(point, new Vector2(68f, 30f));
                if (pad.Intersects(victimHitbox) && Collision.CanHitLine(NPC.Center, 1, 1, victimHitbox.Center.ToVector2(), 1, 1))
                {
                    npcHitbox = victimHitbox;
                    break;
                }
            }
            return false;
        }

        private void SlamImpact()
        {
            Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
            Vector2 centre = root + (rig.Claws[0] + rig.Claws[1]) * 0.5f;
            SoundEngine.PlaySound(SoundID.DeerclopsStep with { Volume = 1f, Pitch = -0.45f }, centre);
            UsefulFunctions.ScreenShake(centre, 5f, 12, 8f, 560f);

            // Probe the actual water surface along the stance, including shallow
            // puddles that do not set NPC.wet. Honey, lava and shimmer are excluded.
            bool standingInWater = false;
            int floor = (int)(root.Y / 16f);
            for (int x = (int)(NPC.Left.X / 16f); x <= (int)(NPC.Right.X / 16f); x++)
            {
                for (int y = floor - 1; y <= floor; y++)
                {
                    Tile tile = Framing.GetTileSafely(x, y);
                    float surface = (y + 1) * 16f - tile.LiquidAmount * (16f / 255f);
                    if (tile.LiquidType == LiquidID.Water && tile.LiquidAmount > 0 && surface <= root.Y + 1f)
                    {
                        standingInWater = true;
                    }
                }
            }

            foreach (Vector2 claw in rig.Claws)
            {
                Vector2 landing = root + claw + Vector2.UnitY * 14f;
                // Sample across the toe span rather than assigning the whole burst
                // one material at shorelines. Three layers share one impact tick.
                for (int i = 0; i < 40; i++)
                {
                    float horizontal = Main.rand.NextFloat(-32f, 32f);
                    Vector2 origin = landing + new Vector2(horizontal, -2f);
                    int x = (int)(origin.X / 16f);
                    bool splash = standingInWater;
                    int material = -1;
                    for (int y = floor - 1; y <= floor + 1; y++)
                    {
                        Tile tile = Framing.GetTileSafely(x, y);
                        float surface = (y + 1) * 16f - tile.LiquidAmount * (16f / 255f);
                        if (tile.LiquidType == LiquidID.Water && tile.LiquidAmount > 0 && surface <= landing.Y + 1f)
                        {
                            splash = true;
                            origin.Y = Math.Min(origin.Y, surface);
                        }
                        if (tile.HasUnactuatedTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                        {
                            material = tile.TileType;
                            break;
                        }
                    }

                    if (material < 0 && !splash)
                    {
                        continue;
                    }

                    int dustType = DustID.Stone;
                    if (splash)
                    {
                        dustType = DustID.Water;
                    }
                    else if (material == TileID.Dirt || material == TileID.Mud || material == TileID.Grass ||
                        material == TileID.JungleGrass || material == TileID.CorruptGrass ||
                        material == TileID.CrimsonGrass || material == TileID.HallowedGrass)
                    {
                        dustType = DustID.Dirt;
                    }
                    else if (material == TileID.Sand)
                    {
                        dustType = DustID.Sand;
                    }

                    float speed = Main.rand.NextFloat(1.5f, 5.2f);
                    float lift = Main.rand.NextFloat(2.5f, 5.5f);
                    float size = Main.rand.NextFloat(1.1f, 1.6f);
                    if (i >= 31)
                    {
                        lift *= 0.55f;
                        speed *= 1.45f;
                        size = Main.rand.NextFloat(0.7f, 1.05f);
                    }
                    else if (i >= 20)
                    {
                        lift *= 1.65f;
                        size = Main.rand.NextFloat(0.8f, 1.2f);
                    }

                    float outward = MathF.Sign(horizontal);
                    Vector2 velocity = new Vector2(speed * outward, -lift);
                    Dust debris = Dust.NewDustPerfect(origin, dustType, velocity, 35, default, size);
                    debris.noGravity = false;
                }
            }
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(facing);
            writer.Write(turnTick);
            writer.Write(turnSequence);
            writer.Write(turnCooldown);
            writer.Write(poseClock);
            writer.Write(stride);
            writer.Write(idle);
            writer.Write((byte)moveState);
            writer.Write(moveStateTimer);
            writer.Write((byte)phase);
            writer.Write(phaseTimer);
            writer.Write((byte)currentAttack);
            writer.Write(attackCooldown);
            writer.Write(holyBeamCooldown);
            writer.Write(holyBeamActiveTimer);
            writer.Write(lockedDirection);
            writer.Write(smiteMarksRemaining);
            writer.Write(smiteMarkTimer);
            writer.Write(smiteMarkLocked);
            writer.WriteVector2(smiteMarkPosition);
            writer.Write(middleAttackTimer);
            writer.Write(middleAttackCooldown);
            writer.Write((byte)currentMiddleAttack);
            writer.Write(middleAttackProgress);
            writer.WriteVector2(middleLockedDir);
            writer.WriteVector2(biteOffset);
            writer.Write(lungeFollowUps);
            writer.Write(breathCenterAngle);
            writer.Write(breathSide);
            writer.Write(screamState);
            writer.Write(screamSubTimer);
            writer.Write(mouthOpenProgress[0]);
            writer.Write(mouthOpenProgress[1]);
            writer.Write(mouthOpenProgress[2]);
            if (phase == Phase.Dying)
            {
                writer.WriteVector2(lastAim);
                foreach (float height in headGround)
                {
                    writer.Write(height);
                }
            }
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            facing = reader.ReadInt32();
            turnTick = reader.ReadInt32();
            turnSequence = reader.ReadInt32();
            turnCooldown = reader.ReadInt32();
            poseClock = reader.ReadInt32();
            stride = reader.ReadSingle();
            idle = reader.ReadSingle();
            moveState = (MoveState)reader.ReadByte();
            moveStateTimer = reader.ReadInt32();
            phase = (Phase)reader.ReadByte();
            phaseTimer = reader.ReadInt32();
            currentAttack = (AttackID)reader.ReadByte();
            attackCooldown = reader.ReadInt32();
            holyBeamCooldown = reader.ReadInt32();
            holyBeamActiveTimer = reader.ReadInt32();
            lockedDirection = reader.ReadInt32();
            smiteMarksRemaining = reader.ReadInt32();
            smiteMarkTimer = reader.ReadInt32();
            smiteMarkLocked = reader.ReadBoolean();
            smiteMarkPosition = reader.ReadVector2();
            middleAttackTimer = reader.ReadInt32();
            middleAttackCooldown = reader.ReadInt32();
            currentMiddleAttack = (AttackID)reader.ReadByte();
            middleAttackProgress = reader.ReadSingle();
            middleLockedDir = reader.ReadVector2();
            biteOffset = reader.ReadVector2();
            lungeFollowUps = reader.ReadInt32();
            breathCenterAngle = reader.ReadSingle();
            breathSide = reader.ReadInt32();
            screamState = reader.ReadInt32();
            screamSubTimer = reader.ReadInt32();
            mouthOpenProgress[0] = reader.ReadSingle();
            mouthOpenProgress[1] = reader.ReadSingle();
            mouthOpenProgress[2] = reader.ReadSingle();
            if (phase == Phase.Dying)
            {
                lastAim = reader.ReadVector2();
                for (int i = 0; i < headGround.Length; i++)
                {
                    headGround[i] = reader.ReadSingle();
                }
            }
        }

        void UpdateMagicShield(Player player)
        {
            if (player?.active != true || player.dead)
            {
                return;
            }

            float distToPlayer = Vector2.Distance(player.Center, NPC.Center);
            bool shouldShield = distToPlayer > ShieldRange;

            if (shouldShield)
            {
                magicShieldActive = true;
                NPC.defense = 200; // 200 defense while MagicShield is active!

                // Update oldBodyPos trail history
                for (int k = oldBodyPos.Length - 1; k > 0; k--)
                {
                    oldBodyPos[k] = oldBodyPos[k - 1];
                }
                oldBodyPos[0] = NPC.position;

                // Blue aura particle effects around body and heads
                if (!Main.dedServ && Main.rand.NextBool(2))
                {
                    Vector2 auraPos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                    int mote = Dust.NewDust(auraPos, 0, 0, DustID.MagicMirror, 0f, -1f, 100, default, 1.2f);
                    Main.dust[mote].noGravity = true;
                }

                // Reflect all player projectiles off Hydra body & heads!
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    ReflectProjectiles(player);
                }
            }
            else
            {
                if (magicShieldActive)
                {
                    magicShieldActive = false;
                    NPC.defense = 30; // Reset to default 30 defense
                }
            }
        }

        void ReflectProjectiles(Player player)
        {
            Rectangle bodyHitbox = NPC.Hitbox;
            Rectangle backHeadHitbox = new Rectangle((int)BackHeadWorldPosition.X - 35, (int)BackHeadWorldPosition.Y - 35, 70, 70);
            Rectangle middleHeadHitbox = new Rectangle((int)MiddleHeadWorldPosition.X - 40, (int)MiddleHeadWorldPosition.Y - 40, 80, 80);
            Rectangle frontHeadHitbox = new Rectangle((int)FrontHeadWorldPosition.X - 35, (int)FrontHeadWorldPosition.Y - 35, 70, 70);

            // Calculate 20% of player max HP for reflected projectile damage!
            int reflectedDamage = (int)(player.statLifeMax2 * 0.20f);
            if (reflectedDamage < 40)
            {
                reflectedDamage = 40;
            }

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile proj = Main.projectile[i];
                if (proj.active && proj.friendly && !proj.hostile && proj.damage > 0)
                {
                    Rectangle projHitbox = proj.Hitbox;
                    if (projHitbox.Intersects(bodyHitbox) || projHitbox.Intersects(backHeadHitbox) || projHitbox.Intersects(middleHeadHitbox) || projHitbox.Intersects(frontHeadHitbox))
                    {
                        // Reflect projectile: turn hostile, set damage to 20% of player max HP, point straight back at player!
                        proj.friendly = false;
                        proj.hostile = true;
                        proj.damage = ExpertDamage.Projectile(reflectedDamage);
                        proj.netUpdate = true;

                        float currentSpeed = Math.Max(proj.velocity.Length(), 14f);
                        proj.velocity = (player.Center - proj.Center).SafeNormalize(Vector2.Zero) * currentSpeed;

                        // Play reflection sound & spawn blue magic mirror dust ring
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = 0.5f }, proj.Center);
                        UsefulFunctions.DustRing(proj.Center, 20, DustID.MagicMirror, 8, 1.5f);
                    }
                }
            }
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<DarkSoulItem>(), 1, 20000, 20000));
        }

        public override bool CheckActive()
        {
            return !Exiting;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return !Exiting;
        }

        public override bool CheckDead()
        {
            if (phase == Phase.Dying && phaseTimer >= DeathHoldEnd + FadeTicks)
            {
                return true;
            }

            NPC.life = 1;
            if (!Exiting && Main.netMode != NetmodeID.MultiplayerClient)
            {
                BeginExit(Phase.Dying);
            }
            return false;
        }

        private void BeginExit(Phase ending)
        {
            phase = ending;
            phaseTimer = 0;
            NPC.velocity.X = 0f;
            NPC.dontTakeDamage = true;
            NPC.netUpdate = true;
            if (facing == 0)
            {
                facing = -1;
            }

            if (phase == Phase.Dying)
            {
                lastAim = new Vector2(facing * 560f, -48f);
                if (NPC.HasValidTarget)
                {
                    lastAim = Main.player[NPC.target].Center - NPC.Bottom;
                }
            }

            // Cancel only this Hydra's spells. A second encounter can use the same projectiles.
            int beam = ModContent.ProjectileType<EnemyConsecratedLight>();
            foreach (Projectile projectile in Main.ActiveProjectiles)
            {
                bool attached = projectile.type == beam && projectile.ai[1] == NPC.whoAmI;
                bool owned = projectile.GetGlobalProjectile<tsorcGlobalProjectile>().TryGetSourceNPC(out NPC owner)
                    && owner.whoAmI == NPC.whoAmI;
                if (attached || (owned && projectile.hostile))
                {
                    projectile.Kill();
                }
            }
        }

        private void TickExit(bool authority)
        {
            tsorcRevampGlobalNPC global = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            global.StaggerTimer = 0;
            global.AttackTelegraphing = false;
            global.AttackCommitted = false;
            NPC.timeLeft = 750;
            NPC.dontTakeDamage = true;
            magicShieldActive = false;
            bool dying = phase == Phase.Dying;
            int fadeStart = dying ? DeathHoldEnd : RetreatWalkTicks;
            phaseTimer++;

            if (dying)
            {
                NPC.life = 1;
                NPC.velocity.X = 0f;
                int side = turnTick >= HydraRig.Flip ? -facing : facing;
                if (rig?.FallenOrder == null)
                {
                    UpdatePose(NPC.Bottom + lastAim);
                }
                Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;

                // Sample beneath the three final jaws after the chest lands. Limit the
                // search to nearby ledges so a chasm cannot stretch a neck underground.
                if (authority && phaseTimer == HydraRig.ChestImpact)
                {
                    rig.Collapse(side, DeathHoldEnd, headGround);
                    for (int i = 0; i < headGround.Length; i++)
                    {
                        float x = root.X + rig.Muzzles[i].X;
                        for (int y = -64; y <= 64; y += 2)
                        {
                            Vector2 probe = new Vector2(x - 10f, root.Y + y);
                            if (Collision.SolidCollision(probe, 20, 2, true))
                            {
                                headGround[i] = y;
                                break;
                            }
                        }
                    }
                    NPC.netUpdate = true;
                }

                rig.Collapse(side, phaseTimer, headGround);
                if (!Main.dedServ)
                {
                    if (phaseTimer == 1)
                    {
                        SoundEngine.PlaySound(SoundID.Zombie7 with { Pitch = -0.55f }, NPC.Center);
                    }

                    int head = Array.IndexOf(HydraRig.HeadImpacts, phaseTimer);
                    bool chest = phaseTimer == HydraRig.ChestImpact;
                    if (chest || head >= 0)
                    {
                        Vector2 point = root + new Vector2(side * 152f, 0f);
                        if (head >= 0)
                        {
                            point.X = root.X + rig.Muzzles[head].X;
                            point.Y += headGround[head];
                        }
                        float strength = chest ? 5f : 2.2f;
                        float pitch = chest ? -0.55f : -0.18f;
                        SoundEngine.PlaySound(SoundID.DeerclopsStep with { Pitch = pitch }, point);
                        UsefulFunctions.ScreenShake(point, strength, 12, 8f, 680f);
                        int count = chest ? 44 : 22;
                        for (int i = 0; i < count; i++)
                        {
                            Vector2 start = point + new Vector2(Main.rand.NextFloat(-9f, 9f) * strength, -5f);
                            Vector2 speed = new Vector2(Main.rand.NextFloat(-5f, 5f), Main.rand.NextFloat(-4f, -1f));
                            int kind = i % 3 == 0 ? DustID.Smoke : DustID.Dirt;
                            Dust.NewDustPerfect(start, kind, speed, 45, default, Main.rand.NextFloat(0.9f, 1.55f));
                        }
                    }
                }
            }
            else
            {
                // Keep the last facing. Stop at a wall or drop instead of walking into
                // it during the three seconds before the despawn flash.
                poseClock++;
                NPC.direction = facing;
                NPC.spriteDirection = facing;
                NPC.velocity.X = 0f;
                // Ease an interrupted rear back onto its feet without playing a slam.
                if (turnTick >= 0)
                {
                    if (turnTick < HydraRig.Flip)
                    {
                        turnTick = Math.Max(-1, turnTick - 2);
                    }
                    else
                    {
                        turnTick += 2;
                        if (turnTick >= HydraRig.TurnLength)
                        {
                            facing = -facing;
                            turnTick = -1;
                            stride = 0f;
                        }
                    }
                }
                else if (phaseTimer <= RetreatWalkTicks && NPC.velocity.Y == 0f)
                {
                    Vector2 edge = NPC.Bottom + new Vector2(facing * (NPC.width / 2f + 4f) - 3f, 0f);
                    Vector2 ahead = NPC.position + new Vector2(facing * 3f, 0f);
                    if (Collision.SolidCollision(edge, 6, 22, true) && !Collision.SolidCollision(ahead, NPC.width, NPC.height))
                    {
                        NPC.velocity.X = facing * 1.36f;
                        stride = (stride + 1f) % HydraRig.Stride;
                    }
                }
                for (int i = 0; i < mouthOpenProgress.Length; i++)
                {
                    mouthOpenProgress[i] *= 0.8f;
                }
                rig ??= new HydraRig(definition);
                Vector2 gaze = new Vector2(facing * 560f, -100f);
                rig.Evaluate(facing, (int)stride, turnTick, poseClock, gaze, mouthOpenProgress, 0f, Vector2.Zero, 0f, 1f);
            }

            if (phaseTimer < fadeStart)
            {
                return;
            }
            if (authority && phaseTimer == fadeStart)
            {
                NPC.netUpdate = true;
            }
            if (!Main.dedServ && phaseTimer < fadeStart + FadeTicks)
            {
                int kind = dying ? DustID.Ash : DustID.MagicMirror;
                for (int i = 0; i < 9; i++)
                {
                    int layer = Main.rand.Next(rig.Layers.Length);
                    Vector2 point = NPC.Bottom + rig.Layers[layer].Offset + Main.rand.NextVector2Circular(16f, 12f);
                    Vector2 drift = new Vector2(Main.rand.NextFloat(-1.2f, 1.2f), Main.rand.NextFloat(-4f, -1.5f));
                    Dust mote = Dust.NewDustPerfect(point, kind, drift, 40, default, Main.rand.NextFloat(1f, 1.55f));
                    mote.noGravity = true;
                }
            }

            if (!authority || phaseTimer < fadeStart + FadeTicks)
            {
                return;
            }
            if (dying)
            {
                NPC.dontTakeDamage = false;
                NPC.StrikeInstantKill();
                return;
            }

            UsefulFunctions.DespawnFlash(NPC.Center);
            global.DespawnedByHandler = true;
            NPC.active = false;
            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            // Bestiary dummies never run combat AI. Show a resting, left-facing pose.
            if (rig == null || NPC.IsABestiaryIconDummy)
            {
                rig ??= new HydraRig(definition);
                rig.Evaluate(-1, 0, -1, Main.GameUpdateCount, new Vector2(-560f, -48f), mouthOpenProgress, 0f, Vector2.Zero, 0f);
            }

            Vector2 root = NPC.Bottom + Vector2.UnitY * NPC.gfxOffY;
            float scale = 1f;
            if (NPC.IsABestiaryIconDummy)
            {
                scale = 0.27f;
                root = NPC.Center + new Vector2(-22f, 50f);
            }

            Color tint = drawColor;
            if (Exiting)
            {
                int fadeStart = phase == Phase.Dying ? DeathHoldEnd : RetreatWalkTicks;
                float progress = MathHelper.Clamp((phaseTimer - fadeStart) / (float)FadeTicks, 0f, 1f);
                tint *= 1f - MathHelper.SmoothStep(0f, 1f, progress);
            }
            if (magicShieldActive)
            {
                tint = Color.Lerp(drawColor, new Color(100, 200, 255), 0.75f);
            }

            for (int i = 0; i < rig.Layers.Length; i++)
            {
                int layer = i;
                if (phase == Phase.Dying && phaseTimer >= HydraRig.ChestImpact && rig.FallenOrder != null)
                {
                    layer = rig.FallenOrder[i];
                }
                HydraRig.Part part = definition.Parts[layer];
                HydraRig.Pose pose = rig.Layers[layer];
                int angle = (int)MathF.Round(MathHelper.ToDegrees(pose.Angle));
                angle = (angle % 360 + 360) % 360;
                var key = (part.Image, pose.Frame, angle);
                if (!rotations.TryGetValue(key, out var raster))
                {
                    raster = Rasterize(part, pose.Frame, angle);
                    rotations.Add(key, raster);
                }

                SpriteEffects effects = SpriteEffects.None;
                Vector2 offset = raster.Offset;
                if (pose.Mirror < 0)
                {
                    offset.X = -offset.X - raster.Texture.Width * 2;
                    effects = SpriteEffects.FlipHorizontally;
                }

                for (int tile = pose.ExtraTiles; tile >= 0; tile--)
                {
                    Vector2 world = root + (pose.Point(tile * 10f, 0f) + offset) * scale;
                    world.X = MathF.Round(world.X / 2f) * 2f;
                    world.Y = MathF.Round(world.Y / 2f) * 2f;
                    Vector2 position = world - screenPos;
                    if (magicShieldActive && tile == 0)
                    {
                        Color halo = new Color(40, 140, 255, 0) * 0.32f;
                        for (int j = 0; j < 4; j++)
                        {
                            Vector2 edge = (j * MathHelper.PiOver2).ToRotationVector2() * 12f;
                            spriteBatch.Draw(raster.Texture, position + edge, null, halo, 0f, Vector2.Zero, 2f, effects, 0f);
                        }

                        for (int j = 16; j >= 4; j -= 4)
                        {
                            if (oldBodyPos[j] != Vector2.Zero)
                            {
                                Vector2 trail = position + oldBodyPos[j] - NPC.position;
                                Color ghost = tint * ((20 - j) * 0.017f);
                                spriteBatch.Draw(raster.Texture, trail, null, ghost, 0f, Vector2.Zero, 2f, effects, 0f);
                            }
                        }
                    }
                    spriteBatch.Draw(raster.Texture, position, null, tint, 0f, Vector2.Zero, 2f * scale, effects, 0f);
                }
            }

            return false;
        }

        // Match the native rig preview. Cache integer rotations in art pixels and
        // draw at double size, so the edge of a turning plate never gets half pixels.
        private static (Texture2D Texture, Vector2 Offset) Rasterize(HydraRig.Part part, int frame, int angle)
        {
            if (!sources.TryGetValue(part.Image, out var source))
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(Hydra)) + part.Image;
                Texture2D texture = ModContent.Request<Texture2D>(path, ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
                Color[] pixels = new Color[texture.Width * texture.Height];
                texture.GetData(pixels);
                source = (texture.Width, texture.Height, pixels);
                sources.Add(part.Image, source);
            }

            int height = source.Height;
            if (part.Image == "Parts/JawPoses")
            {
                height /= 5;
            }

            float radians = MathHelper.ToRadians(angle);
            float sine = MathF.Sin(radians);
            float cosine = MathF.Cos(radians);
            Vector2 pivot = new Vector2(part.Pivot[0], part.Pivot[1]);
            Vector2 centre = new Vector2(source.Width, height) * 0.5f - pivot;
            Vector2 rotated = centre.RotatedBy(radians);
            float spanX = MathF.Abs(source.Width * cosine) + MathF.Abs(height * sine);
            float spanY = MathF.Abs(source.Width * sine) + MathF.Abs(height * cosine);
            int left = (int)MathF.Floor((rotated.X - spanX * 0.5f) / 2f);
            int top = (int)MathF.Floor((rotated.Y - spanY * 0.5f) / 2f);
            int columns = (int)MathF.Ceiling(spanX / 2f) + 1;
            int rows = (int)MathF.Ceiling(spanY / 2f) + 1;
            Color[] result = new Color[columns * rows];
            for (int y = 0; y < rows; y++)
            {
                float vertical = (y + top) * 2 + 1;
                for (int x = 0; x < columns; x++)
                {
                    float horizontal = (x + left) * 2 + 1;
                    int sampleX = (int)MathF.Floor(pivot.X + horizontal * cosine + vertical * sine);
                    int sampleY = (int)MathF.Floor(pivot.Y - horizontal * sine + vertical * cosine);
                    if (sampleX >= 0 && sampleX < source.Width && sampleY >= 0 && sampleY < height)
                    {
                        result[y * columns + x] = source.Pixels[(frame * height + sampleY) * source.Width + sampleX];
                    }
                }
            }

            Texture2D raster = new Texture2D(Main.instance.GraphicsDevice, columns, rows);
            raster.SetData(result);
            return (raster, new Vector2(left * 2, top * 2));
        }
    }

    // Hittable target on one head (ai[1]), open whenever the magic shield is down. realLife forwards the damage to the Hydra.
    // The invisible texture is intentional: the Hydra already draws the head. Same approach as DemonHeadHurtbox.
    internal sealed class HydraHeadHurtbox : ModNPC
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.width = 90;
            NPC.height = 90;
            NPC.lifeMax = 100000;
            NPC.damage = 0;
            NPC.npcSlots = 0f;
            NPC.value = 0f;
            NPC.aiStyle = -1;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.hide = true;
            NPC.ShowNameOnHover = false;
            NPC.dontCountMe = true;
            NPC.netAlways = true;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = null;
        }

        private Hydra Owner
        {
            get
            {
                int index = (int)NPC.ai[0];
                if (index < 0 || index >= Main.maxNPCs || !Main.npc[index].active)
                {
                    return null;
                }
                return Main.npc[index].ModNPC as Hydra;
            }
        }

        public override void AI()
        {
            Hydra owner = Owner;
            if (owner == null || owner.NPC.dontTakeDamage)
            {
                NPC.dontTakeDamage = true;
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.active = false;
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
                    }
                }
                return;
            }

            NPC parent = owner.NPC;
            if (owner.HasRig)
            {
                owner.GetHeadLine((int)NPC.ai[1], out Vector2 skull, out Vector2 snout);
                Vector2 span = skull - snout;
                NPC.width = (int)(MathF.Abs(span.X) + HydraRig.HeadThickness);
                NPC.height = (int)(MathF.Abs(span.Y) + HydraRig.HeadThickness);
                NPC.Center = (skull + snout) * 0.5f;
            }
            NPC.velocity = Vector2.Zero;
            NPC.realLife = parent.whoAmI;
            NPC.lifeMax = parent.lifeMax;
            NPC.life = Math.Max(1, parent.life);
            NPC.defense = parent.defense;
            NPC.dontTakeDamage = !owner.HeadsVulnerable;
            NPC.timeLeft = 750;

            // Debuffs belong to the body. Move them over so they don't tick twice.
            for (int i = 0; i < NPC.buffType.Length; i++)
            {
                if (NPC.buffType[i] > 0 && NPC.buffTime[i] > 0)
                {
                    parent.AddBuff(NPC.buffType[i], NPC.buffTime[i]);
                    NPC.buffType[i] = 0;
                    NPC.buffTime[i] = 0;
                }
            }
            Array.Copy(parent.buffImmune, NPC.buffImmune, parent.buffImmune.Length);
        }

        // A swing or shot that already hit the body can't hit the head as well, and the reverse.
        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            Hydra owner = Owner;
            if (owner == null || !owner.HeadsVulnerable)
            {
                return false;
            }

            int parent = owner.NPC.whoAmI;
            bool immune;
            if (projectile.usesLocalNPCImmunity)
            {
                immune = projectile.localNPCImmunity[parent] != 0;
            }
            else if (projectile.usesIDStaticNPCImmunity)
            {
                immune = Projectile.perIDStaticNPCImmunity[projectile.type][parent] > Main.GameUpdateCount;
            }
            else
            {
                immune = projectile.owner < Main.maxPlayers && owner.NPC.immune[projectile.owner] > 0;
            }

            if (immune)
            {
                return false;
            }
            return null;
        }

        public override bool? CanBeHitByItem(Player player, Item item)
        {
            Hydra owner = Owner;
            if (owner == null || !owner.HeadsVulnerable || owner.NPC.immune[player.whoAmI] > 0)
            {
                return false;
            }
            return null;
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            Hydra owner = Owner;
            if (owner == null)
            {
                return;
            }

            int parent = owner.NPC.whoAmI;
            if (projectile.usesLocalNPCImmunity)
            {
                projectile.localNPCImmunity[parent] = projectile.localNPCImmunity[NPC.whoAmI];
            }
            else if (projectile.usesIDStaticNPCImmunity)
            {
                Projectile.perIDStaticNPCImmunity[projectile.type][parent] = Projectile.perIDStaticNPCImmunity[projectile.type][NPC.whoAmI];
            }
            else if (projectile.owner < Main.maxPlayers)
            {
                owner.NPC.immune[projectile.owner] = Math.Max(owner.NPC.immune[projectile.owner], NPC.immune[projectile.owner]);
            }
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            Hydra owner = Owner;
            if (owner != null)
            {
                owner.NPC.immune[player.whoAmI] = Math.Max(owner.NPC.immune[player.whoAmI], NPC.immune[player.whoAmI]);
            }
        }

        public override bool CheckDead()
        {
            NPC.life = 1;
            return false;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return false;
        }

        public override bool? DrawHealthBar(byte position, ref float scale, ref Vector2 center)
        {
            return false;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            return false;
        }
    }

    // The bite. Follows the middle head and matches its sprite, not a circle around the mouth. The invisible texture is
    // intentional: the Hydra draws the head. Never hits twice per bite, since it lives shorter than post-hit immunity.
    internal sealed class HydraBiteHitbox : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetDefaults()
        {
            Projectile.width = 48;
            Projectile.height = 48;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 18;
        }

        private Hydra Owner
        {
            get
            {
                NPC npc = Main.npc[(int)Projectile.ai[0]];
                if (!npc.active)
                {
                    return null;
                }
                return npc.ModNPC as Hydra;
            }
        }

        public override void AI()
        {
            Hydra owner = Owner;
            if (owner == null || owner.NPC.dontTakeDamage)
            {
                Projectile.Kill();
                return;
            }
            Projectile.Center = owner.MiddleHeadWorldPosition;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Hydra owner = Owner;
            if (owner == null || !owner.HasRig)
            {
                return false;
            }

            owner.GetHeadLine(1, out Vector2 skull, out Vector2 snout);
            float hitDistance = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), skull, snout, HydraRig.HeadThickness, ref hitDistance);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }
}
