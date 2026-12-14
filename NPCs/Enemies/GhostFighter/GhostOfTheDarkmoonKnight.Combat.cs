using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy.Darkmoon;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Enemies.GhostFighter
{
    public partial class GhostOfTheDarkmoonKnight
    {
        // SwingPreview: 224deg envelope; Mooncut tell26, Weighted8/28 k6, peak27.5deg/t,
        // live15 + harmless21 + recovery24. Crescent tell40, Weighted8/32 k6,
        // peak25.6deg/t, live16 + harmless24 + recovery36; wave releases at peak8.
        static MeleeComboStep CutStep(ComboMotion motion, int tell, int tail, int expertDamage) => new MeleeComboStep
        {
            Motion = motion,
            TelegraphTicks = tell,
            AttackTicks = 8 + tail,
            ExpertDamageOverride = expertDamage,
            ReachMult = 1f,
            SwingSpeedMult = 1f,
            Ease = SwingEaseStyle.Weighted,
            EaseInTicks = 8,
            EaseOutTicks = tail,
            EaseOutDecay = 6f,
            HitWindowEnd = (8f + tail * 1.204f / 6f) / (8 + tail),
        };

        static readonly MeleeCombo[] Combos =
        {
            new MeleeCombo
            {
                Name = CutName,
                BaseWeight = 100,
                Preferred = ComboRangeBand.Close,
                RecoveryTicks = 24,
                InitialFlashColor = Accent,
                Steps = new[] { CutStep(ComboMotion.OverheadArc, 26, 28, CutExpertDamage) }
            },
            new MeleeCombo
            {
                Name = LeapName,
                BaseWeight = 100,
                Preferred = ComboRangeBand.Mid,
                RangedStartOnly = true,
                RecoveryTicks = 52,
                InitialFlashColor = Accent,
                Steps = new[]
                {
                    new MeleeComboStep
                    {
                        Motion = ComboMotion.LeapSlam,
                        TelegraphTicks = 40,
                        AttackTicks = 120,
                        ExpertDamageOverride = LeapExpertDamage,
                        ReachMult = 1f,
                        SwingSpeedMult = 1f,
                        LeapForwardSpeedMult = 1f,
                        LeapHeightMult = 1f,
                        LeapStrikeRange = 115f,
                        LeapApexRetargetStrength = 1f
                    }
                }
            },
            new MeleeCombo
            {
                Name = CrescentName,
                BaseWeight = 100,
                Preferred = ComboRangeBand.Any,
                RangedStartOnly = true,
                RecoveryTicks = 36,
                InitialFlashColor = Accent,
                Steps = new[] { CutStep(ComboMotion.UnderhandArc, 40, 32, CrescentBladeExpertDamage) }
            }
        };

        protected override bool CanSelectMeleeCombo(MeleeCombo combo, float distance, float healthFraction) => combo.Name == _requestedCombo;
        protected override bool CanDamageWithMeleeStep(MeleeComboStep step, float progress) => progress < step.HitWindowEnd;
        protected override void DoMeleeAttack() { }
        protected override void DoRangedAttack() { }
        public int MeleeDangerRemaining => Phase == AttackPhase.MeleeComboTelegraph ? PhaseTimer + (ActiveMeleeComboName == LeapName ? 120 : 15)
            : Phase == AttackPhase.MeleeComboAttack ? Math.Max(0, ActiveMeleeComboName == LeapName ? PhaseTimer : 15 - ((ActiveMeleeComboName == CutName ? 36 : 40) - PhaseTimer)) : 0;

        public override void AI()
        {
            _age++;
            TickDown(ref _cutCooldown); TickDown(ref _leapCooldown); TickDown(ref _crescentCooldown);
            TickDown(ref _barrageCooldown); TickDown(ref _vigilCooldown); TickDown(ref _guardCooldown);
            TickDown(ref _restTicks); TickDown(ref _approachTicks); TickDown(ref _healRetryTicks);
            if (Server && !NPC.HasValidTarget) NPC.TargetClosest();
            if (Server && _serial == 0) { _serial = DarkmoonVigilController.NewSerial(); Snapshot(); }
            if (Server && !_phaseTwo && NPC.life < NPC.lifeMax * 0.5f) { _phaseTwo = true; Snapshot(); }
            bool shots = HasOwnedShots();
            if (shots) _graceTicks = 30; else TickDown(ref _graceTicks);
            bool hasVigil = Vigil != null;
            if (Server && _vigilWasPresent && !hasVigil) { _vigilCooldown = 600; Snapshot(); }
            _vigilWasPresent = hasVigil;
            var g = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            if (Server)
            {
                if (Neutral) _neutralTicks++; else _neutralTicks = 0;
                if (Neutral && NPC.HasValidTarget && NPC.velocity.X * NPC.direction < -0.2f)
                { if (++_kiteTicks >= 180) { _kiteTicks = 0; _approachTicks = 90; Snapshot(); } }
                else _kiteTicks = 0;
                UpdateGuard(g);
                if (Neutral && NPC.HasValidTarget && NPC.velocity.Y == 0f && _restTicks == 0 && _graceTicks == 0
                    && !shots && g.StaggerTimer == 0 && g.TeleportCountdown == 0 && !InFinisherPunishWindow
                    && !Collision.SolidCollision(NPC.position, NPC.width, NPC.height)) SelectMove(Main.player[NPC.target]);
            }
            AttackPhase before = Phase;
            base.AI();
            g.AttackCommitted = false; g.AttackTelegraphing = !Neutral;
            if (!Neutral && _guardUp) DropGuard();
            if (_guardUp && Neutral) NPC.direction = NPC.spriteDirection = _guardFacing;
            g.ShieldGuarding = _guardUp && Neutral;
            g.SuppressGhostWallTeleport |= SuppressGhostWallTeleport;
            if (Server && before == AttackPhase.Healing && Neutral && _estusCharges == 0) { _restTicks = 30; Trace("estus-complete"); Snapshot(); }
            if (Server && Casting && (_castTarget < 0 || _castTarget >= Main.maxPlayers || !Main.player[_castTarget].active || Main.player[_castTarget].dead)) OnStagger(NPC);
            if (Server && Neutral && _cast != Cast.None) { _completedActions++; _cast = Cast.None; Snapshot(); }
            DebugAttackLabel = _guardUp ? "Darkmoon guard" : Phase == AttackPhase.Healing ? "Darkmoon Estus" : Casting ? _cast == Cast.Barrage ? $"Shadow Barrage ({_shotCount})" : "Darkmoon Vigil" : !Neutral ? ActiveMeleeComboName : hasVigil ? "Vigil — melee pursuit" : null;
            if (!Main.dedServ && Main.rand.NextBool(3)) Dust.NewDust(NPC.position, NPC.width, NPC.height, DustID.Smoke, NPC.velocity.X, NPC.velocity.Y, 120, Accent, 0.65f);
        }
        static void TickDown(ref int value) { if (value > 0) value--; }
        void Trace(string kind)
        {
            if (Server && ModContent.GetInstance<tsorcRevampConfig>().DebugMode)
                Mod.Logger.Info("DARKMOON " + System.Text.Json.JsonSerializer.Serialize(new {
                    kind, serial = _serial, npc = NPC.whoAmI, tick = Main.GameUpdateCount,
                    phase = Phase.ToString(), remaining = PhaseTimer, shots = _shotCount,
                    releases = _releasedMask, guard = _guardUp, guardTicks = _guardTicks,
                    guardCooldown = _guardCooldown, life = NPC.life, phaseTwo = _phaseTwo }));
        }
        void Snapshot() { NPC.netUpdate = true; RequestNetworkSnapshot(); }
        void SelectMove(Player target)
        {
            float distance = NPC.Distance(target.Center);
            if (!Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1)) return;
            if (_estusCharges > 0 && _healRetryTicks == 0 && NPC.life < NPC.lifeMax * 0.5f && (Vigil == null || Vigil.QuietFor(150))) { DropGuard(); return; }
            if (_completedActions > 0 && _age >= 90 && _vigilCooldown == 0 && Vigil == null && distance >= 128 && distance <= 480 && DarkmoonVigilController.CanForm(NPC.Center))
            { _vigilAnchor = NPC.Center; StartCast(Cast.Vigil, target); return; }
            _bag ??= new AttackBag<Move>(cards => { cards.Add(Move.Cut); cards.Add(Move.Cut); cards.Add(Move.Leap); cards.Add(Move.Crescent); cards.Add(Move.Barrage); });
            bool Eligible(Move move)
            {
                if (_bag.Last == move && _neutralTicks < 30) return false;
                switch (move)
                {
                    case Move.Cut: return _cutCooldown == 0 && distance <= 72 && Math.Abs(target.Center.Y - NPC.Center.Y) < 48 && (Vigil == null || Vigil.CanMeleeStart(26, 14));
                    case Move.Leap: return _leapCooldown == 0 && distance >= 96 && distance <= 320 && CanLeap(target) && (Vigil == null || Vigil.CanMeleeStart(66, 14));
                    case Move.Crescent: return _crescentCooldown == 0 && Vigil == null && distance >= 64 && distance <= 384;
                    case Move.Barrage: return _barrageCooldown == 0 && Vigil == null && distance >= 160 && distance <= 640;
                    default: return false;
                }
            }
            if (!_bag.TryDraw(Eligible, out Move chosen)) return;
            DropGuard(); NPC.direction = NPC.spriteDirection = target.Center.X < NPC.Center.X ? -1 : 1;
            if (chosen == Move.Barrage) { StartCast(Cast.Barrage, target); return; }
            _requestedCombo = chosen == Move.Cut ? CutName : chosen == Move.Leap ? LeapName : CrescentName;
            _releasedMask = 0;
            if (TryStartMeleeCombo(distance, rangedStartOnly: chosen != Move.Cut)) Snapshot();
        }
        bool CanLeap(Player target)
        {
            float horizontalGap = target.Center.X - NPC.Center.X;
            if (Math.Abs(target.Bottom.Y - NPC.Bottom.Y) > 64f)
            {
                return false;
            }

            // Sample the 50-tick ballistic arc (LeapAttackUpSpeed = 7.5f, gravity = 0.3f) for overhead/wall clearance.
            for (int tick = 5; tick <= 50; tick += 5)
            {
                Vector2 samplePos = NPC.position + new Vector2(horizontalGap * tick / 50f, -7.5f * tick + 0.15f * tick * tick);
                if (Collision.SolidCollision(samplePos, NPC.width, NPC.height))
                {
                    return false;
                }
            }

            Vector2 landing = new Vector2(NPC.position.X + horizontalGap, target.Bottom.Y - NPC.height);
            bool landingBlocked = Collision.SolidCollision(landing, NPC.width, NPC.height);
            bool hasFloor = Collision.TileCollision(landing, new Vector2(0f, 16f), NPC.width, NPC.height).Y < 16f;
            return !landingBlocked && hasFloor;
        }
        protected override void OnMeleeComboTelegraphTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            if (elapsed == 0 && !Main.dedServ) SoundEngine.PlaySound(SoundID.Item1, NPC.Center);
            if (combo.Name == CrescentName && elapsed <= total - 10 && Server && NPC.HasValidTarget)
            { _castAim = (Main.player[NPC.target].Center - PuppetWeaponTipPosition(63)).SafeNormalize(new Vector2(NPC.direction, 0)); if (elapsed == total - 10) Snapshot(); }
            if (!Main.dedServ)
            {
                // Blade tell: accent motes on the tip ramp 1 -> 3 per tick over the tell (was 2 every 2nd tick),
                // plus a white glint every 2nd tick.
                float tellProgress = MathHelper.Clamp(elapsed / (float)Math.Max(1, total), 0f, 1f);
                int tipMotes = 1 + (int)(tellProgress * 2.99f);
                Vector2 tip = PuppetWeaponTipPosition(63);
                DarkmoonVisuals.Motes(tip, Accent, tipMotes, 8f);

                if (elapsed % 2 == 0)
                {
                    DarkmoonVisuals.Sparks(tip, 1, 4f, 1.4f);
                }
            }
        }
        protected override void OnMeleeComboAttackTick(MeleeCombo combo, MeleeComboStep step, int elapsed, int total)
        {
            if (Server && combo.Name == CrescentName && elapsed >= 8 && _releasedMask == 0)
            {
                _releasedMask = 1;
                Projectile.NewProjectile(NPC.GetSource_FromAI(), PuppetWeaponTipPosition(63), _castAim * 12f, ModContent.ProjectileType<DarkmoonCrescent>(), ExpertDamage.Projectile(CrescentExpertDamage), 3f, Main.myPlayer, NPC.whoAmI, _serial);
                Snapshot();
            }
        }
        protected override void OnComboStepCompleted(MeleeComboStep step)
        {
            if (!Server) return;
            _completedActions++;
            if (ActiveMeleeComboName == CutName) _cutCooldown = 24 + 30;
            if (ActiveMeleeComboName == LeapName) _leapCooldown = 52 + 240;
            if (ActiveMeleeComboName == CrescentName) _crescentCooldown = 36 + 180;
            Snapshot();
        }
        // Landing: 28 accent-blue body motes, 16 white sparks skating low along the floor, 12 billowing haze. Was 24
        // dark-grey motes (55,55,65 multiplies AncientLight nearly to black, so the impact barely read).
        protected override void OnLeapSlamLanded(MeleeComboStep step)
        {
            if (Main.dedServ)
            {
                return;
            }

            DarkmoonVisuals.Motes(NPC.Bottom + new Vector2(0f, -4f), Accent, 28, 18);

            for (int i = 0; i < 16; i++)
            {
                int skateSide = i % 2 == 0 ? 1 : -1;
                Dust floorSpark = Dust.NewDustPerfect(NPC.Bottom + new Vector2(Main.rand.NextFloat(-10f, 10f), -2f), DustID.AncientLight,
                    new Vector2(skateSide * Main.rand.NextFloat(6f, 9.5f), Main.rand.NextFloat(-1.4f, -0.2f)), 0, Color.White, Main.rand.NextFloat(0.55f, 0.9f));
                floorSpark.noGravity = true;
            }

            DarkmoonVisuals.Haze(NPC.Bottom + new Vector2(0f, -10f), 12, 20f);
            UsefulFunctions.ScreenShake(NPC.Bottom, 1.5f, 8, distanceFalloff: 450);
        }
        bool HasOwnedShots()
        {
            if (_serial == 0) return false;
            for (int i = 0; i < Main.maxProjectiles; i++) if (Main.projectile[i].active && Main.projectile[i].ModProjectile is DarkmoonOwnedShot shot && shot.OwnedBy(NPC.whoAmI, _serial) && shot.IsLive) return true;
            return false;
        }
    }
}
