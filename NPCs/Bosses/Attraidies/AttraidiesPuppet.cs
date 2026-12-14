using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Attraidies
{
    public enum AttraidiesPose : byte
    {
        Carry,
        Aim,
        Overhead,
        Conduct,
        Channel,
        Throw,
        Stir,
    }

    /// <summary>
    /// The body shared by every Attraidies appearance: Moon Lord Mask, Solar Cultist Robe and Soul Arrow Staff.
    /// The staff is held in the far hand, whose arm draws behind the head, so raised poses never cover the mask.
    /// Each puppet stays in the Custom phase and hovers; its fight runs from TickForm on every machine, with spawns and
    /// decisions gated to the server. Poses are derived from synced fight state and never synced themselves.
    /// </summary>
    public abstract class AttraidiesPuppet : PuppetNPC
    {
        // Hitbox of the boss forms: the pre-puppet Mindflayer body. The drawn body is centred inside it.
        public const int FightWidth = 58;
        public const int FightHeight = 120;
        public const int RigWidth = 28;
        public const int RigHeight = 44;

        // Every boss form draws at 1.5x. Story figures outside the fight (the Sorrow apparition, the curse actor) stay at 1x.
        public const float BodyScale = 1f;
        public const float BossFormScale = 1.5f;

        // Facing-space staff angles: 0 = ahead, negative = up.
        public const float CarryAngle = -0.35f;
        public const float OverheadAngle = -MathHelper.PiOver2;
        public const float ConductHighAngle = -1.3f;
        public const float ConductLowAngle = -0.3f;
        public const float ConductSweepRate = 0.07f;
        public const int ThrowTicks = 8;

        // Stir: a slow idle loop. Staff lowered at rest, then lifted into one long sweep that follows the circling souls,
        // a held raise, and back down. Stage ends are ticks into the 600-tick (10s) cycle.
        public const float RestAngle = 0.35f;
        public const int StirRestEnd = 180;
        public const int StirLiftEnd = 230;
        public const int StirSweepEnd = 410;
        public const int StirHoldEnd = 470;
        public const int StirLowerEnd = 530;
        public const int StirCycleTicks = 600;

        // The near hand trails the staff this far below it during the sweep, palm toward the souls.
        private const float StirHandTrail = 1.1f;

        // Near (free) hand angles in the same space. Hanging straight down is +90 degrees. Raised is above horizontal in
        // front, so the plain (unwrapped) easing lifts the arm forward and up. Values above +90 would bend it back behind him.
        public const float FreeHandHangAngle = MathHelper.PiOver2;
        public const float FreeHandAimAngle = 0.9f;
        public const float FreeHandRaisedAngle = -0.9f;

        // Grip-to-gem length of the staff in rig pixels, before the feet scaling.
        private const float StaffTipReach = 43f;

        // The sprite's shaft runs along its diagonal, with the gem toward the upper right.
        private const float StaffSpriteAngle = MathHelper.PiOver4;
        private static readonly Vector2 StaffGripNorm = new Vector2(0.16f, 0.84f);
        private const float StaffDrawScale = 0.9f;
        private const float PoseBlendRate = 0.18f;
        private const int CustomHoldTicks = 2;
        private const float FacingDeadZone = 8f;
        private const float TeleportFlashDistance = 160f;

        protected static readonly Color ArrivalColor = new Color(170, 70, 255);

        private AttraidiesPose currentPose = AttraidiesPose.Carry;
        private int poseTicks;
        private Vector2 poseAimPoint;
        private Vector2 throwDirection = Vector2.UnitX;
        private float staffAngle = CarryAngle;
        private float freeHandAngle = FreeHandHangAngle;
        private int facing = 1;
        private bool firstTickDone;
        private Vector2 lastCenter;

        protected AttraidiesPose CurrentPose => currentPose;

        /// <summary>Overrides the pose's staff angle for scripted raises that must follow an exact clock.</summary>
        protected float? ScriptedStaffAngle;

        /// <summary>Overrides the pose's free hand for gestures, or null to use the pose's own.</summary>
        protected float? FreeHandGesture;

        /// <summary>Which way the Stir sweep runs in facing space: +1 down toward ahead, -1 up from ahead. Read once per lift.</summary>
        protected int StirDirection = 1;
        private int stirLatchedDirection = 1;

        protected Player TargetPlayer => Main.player[NPC.target];
        protected static bool IsAuthority => Main.netMode != NetmodeID.MultiplayerClient;

        // ── Identity and loadout ────────────────────────────────────────────
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Attraidies)) + "_TomePortrait";
        public override string BossHeadTexture => UsefulFunctions.RefactorableFilepath(typeof(Attraidies)) + "_Head_Boss";

        public override bool UsesPuppetDifficultyScaling => false;
        protected override bool AnnounceInvasion => false;
        protected override bool AnnounceInvaderDefeat => false;
        protected override bool DespawnsOnPartyWipe => false;
        protected override string InvaderTitle => "Attraidies";
        protected override int HeadArmorItemType => ItemID.BossMaskMoonlord;
        protected override int BodyArmorItemType => ItemID.WhiteLunaticRobe;

        // The robe supplies its own skirt; a separate leg item would cover it.
        protected override int LegsArmorItemType => 0;
        protected override int HeadArmorDyeItemType => ArmorDyeItemType;
        protected override int BodyArmorDyeItemType => ArmorDyeItemType;
        protected virtual int ArmorDyeItemType => 0;
        protected override int MeleeWeaponItemType => -1;
        protected override int RangedWeaponItemType => -1;
        protected override int MagicWeaponItemType => ModContent.ItemType<FarronDart>();
        protected override int MeleeDamage => 0;
        protected override int RangedDamage => 0;
        protected override int EstusChargesMax => 0;
        protected override int OnKillDustCount => 0;
        protected override int CasualStrollChance => 0;
        protected override int UnblockableFinisherBlocks => 0;
        protected override bool HoldAttackSelection => true;
        protected override bool SlowDownDuringCustom => false;
        protected override bool CustomAttackCommitted => !NPC.boss || NPC.dontTakeDamage;

        // Hovering with a standing lower body: the airborne frame would raise both arms, and no form walks.
        protected override bool WalkCycleWhileAirborne => !WalksOnGround;
        protected override float WalkAnimationSpeedMultiplier => WalksOnGround ? 1f : 0f;

        /// <summary>True while a form fights on foot: the puppet's ground navigator and walk cycle run instead of the hover.</summary>
        protected virtual bool WalksOnGround => false;

        // ── Body size ───────────────────────────────────────────────────────
        // A 28x44 rig, drawn at FormScale about its feet.
        protected virtual float FormScale => BossFormScale;
        protected override int PuppetVisualWidth => RigWidth;
        protected override int PuppetVisualHeight => RigHeight;
        protected override float PuppetDrawScale => FormScale;
        internal override float BodyOpacity => 1f - NPC.alpha / 255f;
        internal override bool HidesSkinWhileTranslucent => true;

        // The Moon Lord mask is 24px wide on an 18px torso; 0.75 makes them match.
        internal override float HeadArmorDrawScale => 0.75f;

        // The rig stands on NPC.Bottom, so a hitbox taller than the body lifts it by half the difference to stay centred.
        protected override Vector2 PuppetVisualOffset => new Vector2(0f, (RigHeight * FormScale - NPC.height) / 2f);

        // ── Staff ───────────────────────────────────────────────────────────
        protected override bool IndependentBackHandWeapon => true;
        protected override float IndependentBackHandFacingAngle => staffAngle;
        protected override float IndependentBackHandDrawRotation => staffAngle + StaffSpriteAngle;

        // Palm position measured from the far shoulder with the arm hanging. This path also follows the drawn rig offset.
        protected override Vector2? IndependentBackHandGripFromPivot => new Vector2(0f, 11f);

        // Always posed, even at rest. The body frames would swing this arm as a walk during a level hover, and raise it
        // as a jump while rising or sinking.
        protected override float? FreeFrontArmFacingAngle => freeHandAngle;

        /// <summary>The gem, valid on a dedicated server: the far-hand grip plus the staff's reach, then the feet scaling.</summary>
        internal Vector2 StaffTip
        {
            get
            {
                Vector2 hand = PuppetBackHandPosition;

                float worldAngle = staffAngle;
                if (NPC.direction != 1)
                {
                    worldAngle = MathHelper.Pi - staffAngle;
                }

                Vector2 unscaledTip = hand + worldAngle.ToRotationVector2() * StaffTipReach;
                Vector2 feet = NPC.Bottom + PuppetVisualOffset;
                return feet + (unscaledTip - feet) * FormScale;
            }
        }

        // ── Setup ───────────────────────────────────────────────────────────
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = 1;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
        }

        protected void ApplyBodyDefaults(int hitboxWidth = RigWidth, int hitboxHeight = RigHeight)
        {
            NPC.aiStyle = -1;
            NPC.width = hitboxWidth;
            NPC.height = hitboxHeight;
            NPC.scale = 1f;
            EnemyDamage.SetContact(NPC, 0);
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.lavaImmune = true;
            NPC.knockBackResist = 0f;

            // A linked copy shares all its host's poise damage. The boss controls its own stagger movement.
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.SegmentPoiseShare = 1f;
            globalNPC.StaggerOwnsMovement = true;
        }

        protected override void DoMeleeAttack()
        {
        }

        protected override void DoRangedAttack()
        {
        }

        // Hovering forms position themselves, so the ground navigator runs only for a form on foot.
        protected override void RunMovementAI(float speedMult)
        {
            if (WalksOnGround)
            {
                base.RunMovementAI(speedMult);
            }
        }

        // Every body that shares the boss's life lets a piercing shot through once per interval, across all of them.
        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            if (!Attraidies.SharedLifeAllowsHit(projectile))
            {
                return false;
            }

            return base.CanBeHitByProjectile(projectile);
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            base.OnHitByProjectile(projectile, hit, damageDone);
            Attraidies.RecordSharedLifeHit(projectile);
        }

        protected virtual NPCDespawnHandler DespawnHandler => null;
        protected virtual bool PlaysArrivalBurst => false;
        protected virtual bool ShowsTeleportFlash => true;
        protected virtual Color TeleportFlashColor => ArrivalColor;

        /// <summary>The point this puppet turns toward. A fixed-facing script returns its own side instead.</summary>
        protected virtual Vector2 FacingPoint => TargetPlayer.Center;

        /// <summary>One tick of the form's fight, run on every machine from the Custom phase.</summary>
        protected abstract void TickForm();

        // ── Per-tick shell ──────────────────────────────────────────────────
        public override void AI()
        {
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.DodgeTimer = 0;
            NPC.knockBackResist = 0f;

            if (IsAuthority)
            {
                DespawnHandler?.TargetAndDespawn(NPC.whoAmI);
            }

            if (!NPC.active)
            {
                return;
            }

            // Let the scripted death take over even when the killing hit also broke poise.
            if (NPC.life <= 1 && this is Attraidies)
            {
                globalNPC.StaggerTimer = 0;
            }

            if (globalNPC.StaggerTimer <= 0)
            {
                if (Phase != AttackPhase.Custom)
                {
                    StartCustomAttack(CustomHoldTicks);
                }

                PhaseTimer = CustomHoldTicks;
            }

            DebugAttackLabel = null;

            if (!firstTickDone)
            {
                firstTickDone = true;
                EquipWeapon(PuppetHandSlot.Back, new PuppetWeapon(MagicWeaponItemType, damage: 0, handleNorm: StaffGripNorm, drawScale: StaffDrawScale));
                lastCenter = NPC.Center;
                facing = ResolveFacing();

                if (PlaysArrivalBurst)
                {
                    BurstTeleportDust(NPC.Center, ArrivalColor);
                }
            }

            base.AI();

            if (!NPC.active)
            {
                return;
            }

            // PuppetNPC pauses TickForm during a break. Keep gravity on foot, and ease to a stop
            // over the last 60px in the air so the boss never overshoots a stationary player.
            if (globalNPC.StaggerTimer > 0)
            {
                DebugAttackLabel = "Staggered";
                ScriptedStaffAngle = null;
                FreeHandGesture = null;
                SetPose(AttraidiesPose.Carry);

                float aboveHead = RigHeight * FormScale * 0.5f + 8f;
                BossStagger.DazeDust(NPC, DustID.ShadowbeamStaff, aboveHead);

                bool grounded = WalksOnGround;
                NPC.noGravity = !grounded;
                NPC.noTileCollide = !grounded;
                if (grounded)
                {
                    NPC.velocity.X = 0f;
                    NPC.velocity.Y = Math.Max(0f, NPC.velocity.Y);
                }
                else
                {
                    NPC.velocity = Vector2.Zero;
                    if (NPC.HasValidTarget && TargetPlayer.active && !TargetPlayer.dead)
                    {
                        const float driftSpeed = 1.5f;
                        Vector2 offset = TargetPlayer.Center - NPC.Center;
                        float distance = offset.Length();
                        float divisor = Math.Max(60f, distance);
                        NPC.velocity = offset * (driftSpeed / divisor);
                    }
                }
            }

            facing = ResolveFacing();
            NPC.direction = facing;
            NPC.spriteDirection = facing;
            TickPose();

            // A jump this long is a teleport on any machine, so both ends get their dust without a packet.
            if (ShowsTeleportFlash && Vector2.Distance(lastCenter, NPC.Center) > TeleportFlashDistance)
            {
                PlayTeleportFlash(lastCenter, NPC.Center);
            }

            lastCenter = NPC.Center;
        }

        protected virtual void PlayTeleportFlash(Vector2 from, Vector2 to)
        {
            BurstTeleportDust(from, TeleportFlashColor);
            BurstTeleportDust(to, TeleportFlashColor);
        }

        protected override void DoCustomTick(int ticksRemaining)
        {
            TickForm();
        }

        private int ResolveFacing()
        {
            Vector2 point = FacingPoint;
            if (currentPose == AttraidiesPose.Aim)
            {
                point = poseAimPoint;
            }

            float offsetX = point.X - NPC.Center.X;
            if (Math.Abs(offsetX) < FacingDeadZone)
            {
                return facing;
            }

            return Math.Sign(offsetX);
        }

        // ── Poses ───────────────────────────────────────────────────────────
        protected void SetPose(AttraidiesPose pose)
        {
            if (pose != currentPose)
            {
                currentPose = pose;
                poseTicks = 0;
            }
        }

        protected void SetAimPose(Vector2 worldPoint)
        {
            SetPose(AttraidiesPose.Aim);
            poseAimPoint = worldPoint;
        }

        protected void SetThrowPose(Vector2 worldDirection)
        {
            SetPose(AttraidiesPose.Throw);
            throwDirection = worldDirection.SafeNormalize(Vector2.UnitX * facing);
        }

        private float FacingAngleOf(Vector2 worldDirection)
        {
            float angle = worldDirection.ToRotation();
            if (facing != 1)
            {
                angle = MathHelper.Pi - angle;
            }

            return MathHelper.WrapAngle(angle);
        }

        /// <summary>The full pose table. Public and pure so the offline pose render reads the same numbers as the game.</summary>
        public static void ResolvePoseAngles(AttraidiesPose pose, int ticksInPose, float aimFacingAngle, float throwFacingAngle, out float staff, out float? freeHand)
        {
            float conductWave = 0.5f + 0.5f * (float)Math.Sin(ticksInPose * ConductSweepRate);

            switch (pose)
            {
                case AttraidiesPose.Aim:
                    staff = aimFacingAngle;
                    freeHand = FreeHandAimAngle;
                    break;

                case AttraidiesPose.Overhead:
                    staff = OverheadAngle;
                    freeHand = FreeHandRaisedAngle;
                    break;

                case AttraidiesPose.Conduct:
                    staff = MathHelper.Lerp(ConductHighAngle, ConductLowAngle, conductWave);
                    freeHand = null;
                    break;

                // The telegraph version of Conduct: the same staff sway, with the near hand raised and held still.
                case AttraidiesPose.Channel:
                    staff = MathHelper.Lerp(ConductHighAngle, ConductLowAngle, conductWave);
                    freeHand = FreeHandRaisedAngle;
                    break;

                case AttraidiesPose.Throw:
                    float throwProgress = MathHelper.Clamp(ticksInPose / (float)ThrowTicks, 0f, 1f);
                    float easedThrow = MathHelper.SmoothStep(0f, 1f, throwProgress);
                    staff = OverheadAngle + MathHelper.WrapAngle(throwFacingAngle - OverheadAngle) * easedThrow;
                    freeHand = MathHelper.Lerp(FreeHandRaisedAngle, throwFacingAngle + 0.6f, easedThrow);
                    break;

                default:
                    staff = CarryAngle;
                    freeHand = null;
                    break;
            }
        }

        /// <summary>The Stir loop at a tick into its cycle. Public and pure so the offline pose render reads the same numbers.</summary>
        public static void ResolveStirAngles(int cycleTick, int direction, out float staff, out float? freeHand)
        {
            float sweepStart = ConductHighAngle;
            float sweepEnd = ConductLowAngle;
            if (direction < 0)
            {
                sweepStart = ConductLowAngle;
                sweepEnd = ConductHighAngle;
            }

            // Resting: staff lowered, with a slow breath so he never sets like a statue.
            staff = RestAngle + 0.04f * (float)Math.Sin(cycleTick * 0.05f);
            freeHand = null;

            if (cycleTick >= StirRestEnd && cycleTick < StirLiftEnd)
            {
                float lift = MathHelper.SmoothStep(0f, 1f, (cycleTick - StirRestEnd) / (float)(StirLiftEnd - StirRestEnd));
                staff = MathHelper.Lerp(RestAngle, sweepStart, lift);
                freeHand = MathHelper.Lerp(FreeHandHangAngle, sweepStart + StirHandTrail, lift);
            }
            else if (cycleTick >= StirLiftEnd && cycleTick < StirSweepEnd)
            {
                float sweep = MathHelper.SmoothStep(0f, 1f, (cycleTick - StirLiftEnd) / (float)(StirSweepEnd - StirLiftEnd));
                staff = MathHelper.Lerp(sweepStart, sweepEnd, sweep);
                freeHand = staff + StirHandTrail;
            }
            else if (cycleTick >= StirSweepEnd && cycleTick < StirHoldEnd)
            {
                float raise = MathHelper.SmoothStep(0f, 1f, (cycleTick - StirSweepEnd) / (float)(StirHoldEnd - StirSweepEnd));
                staff = MathHelper.Lerp(sweepEnd, OverheadAngle, raise);
                freeHand = MathHelper.Lerp(sweepEnd + StirHandTrail, FreeHandRaisedAngle, raise);
            }
            else if (cycleTick >= StirHoldEnd && cycleTick < StirLowerEnd)
            {
                float lower = MathHelper.SmoothStep(0f, 1f, (cycleTick - StirHoldEnd) / (float)(StirLowerEnd - StirHoldEnd));
                staff = MathHelper.Lerp(OverheadAngle, RestAngle, lower);
                freeHand = MathHelper.Lerp(FreeHandRaisedAngle, FreeHandHangAngle, lower);
            }
        }

        // Eases toward the pose on every machine, so server tips and drawn staffs agree without syncing angles.
        private void TickPose()
        {
            poseTicks++;

            float staffTarget;
            float? freeHandTarget;
            if (currentPose == AttraidiesPose.Stir)
            {
                // The sweep direction is locked as the lift starts, so a souls' reversal never flips it mid-sweep.
                int cycleTick = poseTicks % StirCycleTicks;
                if (cycleTick == StirRestEnd)
                {
                    stirLatchedDirection = StirDirection;
                }

                ResolveStirAngles(cycleTick, stirLatchedDirection, out staffTarget, out freeHandTarget);
            }
            else
            {
                float aimFacingAngle = FacingAngleOf(poseAimPoint - NPC.Center);
                float throwFacingAngle = FacingAngleOf(throwDirection);
                ResolvePoseAngles(currentPose, poseTicks, aimFacingAngle, throwFacingAngle, out staffTarget, out freeHandTarget);
            }

            if (ScriptedStaffAngle.HasValue)
            {
                staffAngle = ScriptedStaffAngle.Value;
            }
            else if (currentPose == AttraidiesPose.Throw)
            {
                staffAngle = staffTarget;
            }
            else
            {
                staffAngle += MathHelper.WrapAngle(staffTarget - staffAngle) * PoseBlendRate;
            }

            if (FreeHandGesture.HasValue)
            {
                freeHandTarget = FreeHandGesture;
            }

            float freeHandGoal = FreeHandHangAngle;
            if (freeHandTarget.HasValue)
            {
                freeHandGoal = freeHandTarget.Value;
            }

            freeHandAngle += (freeHandGoal - freeHandAngle) * PoseBlendRate;
        }

        // ── Shared fight helpers ────────────────────────────────────────────
        /// <summary>The living player on this machine, or null on a dedicated server or while dead.</summary>
        protected static Player LocalLivingPlayer
        {
            get
            {
                if (Main.dedServ)
                {
                    return null;
                }

                Player player = Main.LocalPlayer;
                if (!player.active || player.dead)
                {
                    return null;
                }

                return player;
            }
        }

        // Clocks are written by the server, so clients get them back through periodic world data.
        protected static void ShareWorldTime()
        {
            if (Main.netMode == NetmodeID.Server && Main.GameUpdateCount % 60 == 0)
            {
                NetMessage.SendData(MessageID.WorldData);
            }
        }

        /// <summary>Server only. Places the next form on these feet with this facing and target; optionally hands over life.</summary>
        protected void SpawnNextForm<T>(bool removeSelf, int transferredLife = 0) where T : ModNPC
        {
            if (!IsAuthority)
            {
                return;
            }

            // NewNPC treats Y as the new NPC's bottom edge, so passing the feet keeps them planted.
            Vector2 feet = NPC.Bottom;
            int nextIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)feet.X, (int)feet.Y, ModContent.NPCType<T>());
            if (nextIndex < Main.maxNPCs)
            {
                NPC nextForm = Main.npc[nextIndex];
                nextForm.direction = NPC.direction;
                nextForm.spriteDirection = NPC.spriteDirection;
                nextForm.target = NPC.target;

                if (transferredLife > 0)
                {
                    nextForm.life = transferredLife;
                }

                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: nextIndex);
                }
            }

            if (removeSelf)
            {
                NPC.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
                }
            }
        }

        /// <summary>Server only. Brings in the walking Rune Blade copy that shares this form's life, unless one is already out.
        /// It appears 200px to the target's side and drops to the floor there.</summary>
        protected void SpawnDuelCopyIfMissing()
        {
            if (!IsAuthority || NPC.AnyNPCs(ModContent.NPCType<AttraidiesDuelCopy>()))
            {
                return;
            }

            float side = Main.rand.NextBool() ? 1f : -1f;
            Vector2 spawnPoint = TargetPlayer.Center + new Vector2(side * 200f, -60f);
            int copyIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)spawnPoint.X, (int)spawnPoint.Y, ModContent.NPCType<AttraidiesDuelCopy>(), 0, NPC.whoAmI);

            if (copyIndex < Main.maxNPCs)
            {
                Main.npc[copyIndex].target = NPC.target;
            }
        }

        protected void DeactivateAll(int npcType)
        {
            if (!IsAuthority)
            {
                return;
            }

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                if (Main.npc[i].active && Main.npc[i].type == npcType)
                {
                    Main.npc[i].active = false;
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.SyncNPC, number: i);
                    }
                }
            }
        }

        // ── Dust ────────────────────────────────────────────────────────────
        /// <summary>One mote drawn inward to a point: the telegraph language for tips, spawn points and teleport ends.</summary>
        protected static void GatherDust(Vector2 point, Color color, float radius, float scale = 0.9f)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
            Vector2 inward = -offset.SafeNormalize(Vector2.UnitY) * (radius / 14f);
            Dust mote = Dust.NewDustPerfect(point + offset, DustID.TintableDustLighted, inward, 70, color, scale);
            mote.noGravity = true;
            Lighting.AddLight(point, color.ToVector3() * 0.25f);
        }

        /// <summary>One tick of the pull toward a teleport end: 6 motes from the whole body's outline, plus smoke.</summary>
        protected static void GatherTeleportDust(Vector2 point, Color color)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                GatherDust(point, color, Main.rand.NextFloat(30f, 75f), Main.rand.NextFloat(1f, 1.5f));
            }

            Color sparkColor = Color.Lerp(color, Color.White, 0.6f);
            for (int i = 0; i < 2; i++)
            {
                GatherDust(point, sparkColor, Main.rand.NextFloat(60f, 100f), Main.rand.NextFloat(0.6f, 0.95f));
            }

            if (Main.GameUpdateCount % 2 == 0)
            {
                Vector2 smokePoint = point + Main.rand.NextVector2Circular(21f, 33f);
                Dust smoke = Dust.NewDustPerfect(smokePoint, DustID.Smoke, Main.rand.NextVector2Circular(0.8f, 0.8f), 130, new Color(60, 30, 85), Main.rand.NextFloat(0.6f, 0.8f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
            }
        }

        /// <summary>The burst at each end of a teleport: 144 motes as a colored body, a fast pale edge and lingering smoke.</summary>
        protected static void BurstTeleportDust(Vector2 point, Color color)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 80; i++)
            {
                Vector2 spawnPoint = point + Main.rand.NextVector2Circular(21f, 33f);
                int dustType = DustID.TintableDustLighted;
                if (i % 4 == 0)
                {
                    dustType = DustID.ShadowbeamStaff;
                }

                Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(1.5f, 8f);
                Dust mote = Dust.NewDustPerfect(spawnPoint, dustType, velocity, 40, color, Main.rand.NextFloat(1.1f, 1.65f));
                mote.noGravity = true;
            }

            Color sparkColor = Color.Lerp(color, Color.White, 0.6f);
            for (int i = 0; i < 40; i++)
            {
                Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(9f, 15f);
                Dust spark = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity, 0, sparkColor, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 24; i++)
            {
                Vector2 spawnPoint = point + Main.rand.NextVector2Circular(21f, 33f);
                Dust smoke = Dust.NewDustPerfect(spawnPoint, DustID.Smoke, Main.rand.NextVector2Circular(2.5f, 2.5f), 130, new Color(60, 30, 85), Main.rand.NextFloat(0.6f, 0.85f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.4f, 1.8f);
            }
        }

        protected static void BurstDust(Vector2 point, Color color, int count, float speed)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Vector2 velocity = Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(0.3f, 1f) * speed;
                Dust mote = Dust.NewDustPerfect(point, DustID.TintableDustLighted, velocity, 70, color, Main.rand.NextFloat(1f, 1.6f));
                mote.noGravity = true;
            }
        }

        // ── Drawing ─────────────────────────────────────────────────────────
        /// <summary>Restores the sprite batch state the NPC pass normally runs in, after a shader pass.</summary>
        protected static void RestoreNpcBatch()
        {
            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);

            // A deferred batch only applies its state when it flushes, but players are drawn straight to the device.
            // Without this the body inherits the aura's additive blend and dissolves into the glow.
            GraphicsDevice device = Main.graphics.GraphicsDevice;
            device.BlendState = BlendState.AlphaBlend;
            device.SamplerStates[0] = Main.DefaultSamplerState;
            device.RasterizerState = Main.Rasterizer;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (BodyOpacity <= 0.01f)
            {
                return false;
            }

            return base.PreDraw(spriteBatch, screenPos, drawColor);
        }
    }
}
