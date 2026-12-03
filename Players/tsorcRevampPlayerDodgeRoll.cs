using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.Weapons.Magic;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.BerserkerNightmare;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.DiamondCrusher;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.HeavensTear;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.Moonfury;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.SunderingLight;
using tsorcRevamp.Content.Items.Weapons.Ranged.Flamethrowers;
using tsorcRevamp.Content.Items.Weapons.Ranged.Specialist;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.Systems;
using tsorcRevamp.Systems.ArcaneSorcery;
using tsorcRevamp.Systems.CeruleanFlask;
using tsorcRevamp.Systems.EstusFlask;
using tsorcRevamp.Textures;
using Freezethrower = tsorcRevamp.Content.Items.Weapons.Ranged.Flamethrowers.Freezethrower;
using GhostStepItem = tsorcRevamp.Content.Items.Accessories.Mobility.GhostStep;
using OrnsteinBody = tsorcRevamp.Content.Items.Armor.Enemy.OrnsteinBody;
using OrnsteinSpellbladePlayer = tsorcRevamp.Content.Items.Armor.Enemy.OrnsteinSpellbladePlayer;

namespace tsorcRevamp
{
    public struct Timer
    {
        private uint endTime;

        public bool Active => Main.GameUpdateCount < endTime;
        public uint Value
        {
            get => (uint)Math.Max(0, (long)endTime - Main.GameUpdateCount);
            set => endTime = Main.GameUpdateCount + value;
        }

        public void Set(uint minValue) => Value = Math.Max(minValue, Value);

        public static implicit operator Timer(uint value) => new Timer() { Value = value };
        public static implicit operator Timer(int value) => new Timer() { Value = (uint)value };
    }

    public enum PlayerFrames
    {
        Idle,
        Use1,
        Use2,
        Use3,
        Use4,
        Jump,
        Walk1,
        Walk2,
        Walk3,
        Walk4,
        Walk5,
        Walk6,
        Walk7,
        Walk8,
        Walk9,
        Walk10,
        Walk11,
        Walk12,
        Walk13,
        Walk14,
        Count
    }
    /// <summary>
    /// The Souls-mode bonus accessory slot. Available to both Unkindled and Bearer of the Curse.
    ///
    /// The class name is now a misnomer, but renaming it would change the slot's identity — accessory
    /// slot contents are saved keyed by slot name, so a rename would silently empty this slot for every
    /// existing Bearer of the Curse save. Not worth it for a cosmetic fix.
    /// </summary>
    public class BearerOfTheCurseAccessorySlot : ModAccessorySlot
    {
        public override bool IsEnabled()
        {
            if (Main.gameMenu) return false;
            return Player.GetModPlayer<tsorcRevampPlayer>().SoulsMode;
        }
    }
    public partial class tsorcRevampPlayer : ModPlayer
    {
        /// <summary>Seconds from the start of a roll within which an incoming attack counts as a perfect
        /// dodge. 10 frames — 2 tighter than the shield's 12-frame PerfectParryWindow.</summary>
        public const float PerfectDodgeWindow = 10f / 60f;
        /// <summary>Max horizontal speed (px/tick) a roll carries in or out. Stops knockback / boss pushes / dash
        /// spikes from becoming the roll's base speed. Replaces the old SoulsModeMobility global run cap.</summary>
        public const float RollMaxCarrySpeed = 10f;

        // Include a fraction of a pixel so discrete movement clears a three-tile ledge.
        private const float DodgeFlipHeight = 3f * 16f + 0.25f;
        private const float DodgeDownwardBoost = 3f;
        private const int DodgeGroundProbeDepth = 2;

        private bool perfectDodgeTriggered;
        private sbyte wantedDodgerollVerticalDir;
        private sbyte syncedDodgerollFacing;
        private Vector2 syncedDodgerollVelocity;
        private bool dodgeLiftStartedOnGround;

        /// <summary>Stamina one dodge roll costs this player right now: 30 base, x1.25 while Tired, less the Artorias
        /// Abysswalker reduction. Shared with the Soul Mimic, whose rolls are charged to its own pool at this rate.</summary>
        public float RollStaminaCost
        {
            get
            {
                float abysswalkerMult = 1f - ArtoriasAbysswalkerDodgeStaminaCostReduction / 100f;
                return 30f * TiredStaminaMult * abysswalkerMult;
            }
        }

        public static float DodgeTimeMax => 0.37f;
        public static uint DodgeDefaultCooldown => 30;
        public static int DefaultDodgeImmuneTime = 18;

        public Timer dodgeCooldown;
        public sbyte dodgeDirection;
        public sbyte dodgeDirectionVisual;
        public sbyte wantedDodgerollDir;
        public float dodgeTime;
        public float dodgeStartRot;
        public float dodgeItemRotation;
        public bool isDodging;
        public float wantsDodgerollTimer;
        public bool forceDodgeroll;
        public bool noDodge;
        public float rotation;
        public float? forcedItemRotation;
        public PlayerFrames? forcedHeadFrame;
        public PlayerFrames? forcedBodyFrame;
        public PlayerFrames? forcedLegFrame;
        public int forcedDirection;
        public int itemBlockingTime;
        public float deaccelerationRate;
        public float deaccelerationFactor;
        public float airDeaccelerationRate;
        public float dodgeSpeed = 8f;
        public float beforeRollSpeed;
        public float speedMultiplier;

        // ── Ghost Step (replaces the roll with a phasing dash) ──
        /// <summary>Seconds this roll lasts. Equals DodgeTimeMax; Ghost Step adds its extra i-frames here, because the
        /// roll's i-frames ARE its duration (isDodging gates every hit).</summary>
        public float dodgeDuration = 0.37f;
        /// <summary>Latched at roll start so unequipping mid-dash can't change the profile halfway through.</summary>
        public bool dodgeIsGhostStep;
        /// <summary>Latched at roll start: this Ghost Step dash was paid for as Ornstein's Lightning Dash. The owner decides and sends it.</summary>
        public bool dodgeIsLightningDash;
        /// <summary>Latched at roll start: tiles this dash travels beyond the roll it replaces.</summary>
        private int dodgeDashExtraTiles;
        private bool syncedDodgerollLightning;
        /// <summary>Frames of trail left to draw. Held at GhostAfterglowFrames while dashing, then counts down so the echoes fade.</summary>
        public int ghostStepAfterglow;

        public const int GhostAfterglowFrames = 12;
        public const int GhostTrailEchoes = 6;
        public const int GhostTrailSpacing = 2; // frames of history between echoes
        public const float GhostBodyAlpha = 0.35f;
        public const float GhostFadeInSeconds = 0.05f;
        public const float GhostFadeOutSeconds = 0.08f;

        // Full-speed dash covers this fraction of the duration; the rest is the stop / momentum hand-off (still invulnerable).
        private const float GhostDashFraction = 0.8f;
        private const int LightningDashStartDust = 18;
        private const int LightningDashEndDust = 10;
        // Per-frame velocity multiplier for the "no key held" stop. 0.3 leaves under 1px/frame after 3 frames.
        private const float GhostStopDecay = 0.3f;
        private const float GhostStopSnapSpeed = 0.5f;
        // Per-frame blend toward run speed when a direction key is held through the stop phase.
        private const float GhostMomentumBlend = 0.35f;
        // A normal roll travels about this many frames' worth of its own top speed: 12 full-speed frames, 2 coasting,
        // then a 0.9x/frame decay tail (~5.5). Measured from the roll profile in UpdateDodging; retune if that changes.
        private const float GhostRollTravelSpeedTicks = 19.5f;


        public override void HideDrawLayers(PlayerDrawSet drawInfo)
        {
            // Swallowed by the Vessel of Souls: hide the whole player.
            if (SwallowHidden)
            {
                foreach (Terraria.ModLoader.PlayerDrawLayer layer in Terraria.ModLoader.PlayerDrawLayerLoader.Layers)
                    layer.Hide();
                return;
            }

            // This has to run before the dodge-roll early return below. Otherwise the roll hides
            // the held item and exits before Capture the Gem's large-gem icon can be suppressed.
            PlayerDrawLayers.CaptureTheGem.Hide();

            if ((isDodging || dodgeCooldown.Value != 0 || blockVisuals > 0) && !Player.GetModPlayer<tsorcRevampPlayer>().CanUseItemsWhileDodging)
            {
                PlayerDrawLayers.HeldItem.Hide();
                return;
            }

            // Suppress the balloon sprite for all vanilla balloon accessories.
            // Jump height is already baked in by UpdateEquips before draw runs.
            PlayerDrawLayers.BalloonAcc.Hide();

        }

        public List<int> FlailItems = new List<int>()
        {
            ItemID.Mace,
            ItemID.FlamingMace,
            ModContent.ItemType<DiamondCrusherItem>(),
            ItemID.BallOHurt,
            ItemID.TheMeatball,
            ItemID.BlueMoon,
            ItemID.Sunfury,
            ModContent.ItemType<MoonfuryItem>(),
            ItemID.DaoofPow,
            ItemID.DripplerFlail,
            ItemID.FlowerPow,
            //ItemID.Flairon,
            ModContent.ItemType<HeavensTearItem>(),
            ModContent.ItemType<BerserkerNightmareItem>(),
            ModContent.ItemType<SunderingLightItem>()
        };

        // Last tick's itemAnimation. A rise means "a new use started" and charges weapon stamina (PreItemCheck).
        // Internal so code that deliberately extends an in-progress use (ChargedSpearHeld's stab) can raise it too.
        internal int oldItemAnimation = 0;
        // Ticks a vanilla jousting lance has been channelled since its last stamina charge (PreItemCheck).
        int joustingLanceHoldTicks = 0;
        bool wasJustRolling = false;
        int blockVisuals; //Block the remaining itemAnimation visuals after a roll, to prevent visual jank
        public override bool PreItemCheck()
        {
            Item item = Player.HeldItem;

            // A mirror puppet (Soul Mimic, swap dummy) borrows this player's ItemCheck a second time per tick via
            // MirrorPuppetSwap. The dodge timers, impale freeze and HoldItem below already ran once this tick
            // for the real player, so the puppet skips straight to the stamina block, which charges its
            // swapped-in pool.
            bool puppetSwap = NPCs.FriendlyPuppets.MirrorPuppetSwap.Active;

            if (!puppetSwap)
            {
                if (Player.GetModPlayer<tsorcRevampPlayer>().ImpaleFreezeTimer > 0)
                {
                    return false;
                }

                UpdateDodging();
                //UpdateSwordflip();

                //Make held item vfx code still run while rolling
                if (item != null && item.ModItem != null)
                {
                    Player.HeldItem.ModItem.HoldItem(Player);
                }

                //Stop players from using items while rolling, and fix their offset
                if ((isDodging || dodgeCooldown.Value != 0) && !Player.GetModPlayer<tsorcRevampPlayer>().CanUseItemsWhileDodging)
                {
                    Player.itemLocation = Player.Center + new Vector2(-32, -16); //Stops it from being as disjointed when the player comes out of a roll
                    wasJustRolling = true;
                    blockVisuals = Player.itemAnimation;
                    return false;
                }

                if (blockVisuals > 0)
                {
                    blockVisuals--;
                }
            }



            #region Souls Mode Stamina Usage

            // Apply the selected class multiplier and, when enabled, the output-based weapon cost experiment.
            if (Player.GetModPlayer<tsorcRevampPlayer>().UsesWeaponStamina)
            {

                tsorcRevampStaminaPlayer modPlayer = Player.GetModPlayer<tsorcRevampStaminaPlayer>();
                var arcanePlayer = Player.GetModPlayer<ArcaneSorceryPlayer>();
                
                float mult = Player.GetModPlayer<tsorcRevampPlayer>().WeaponStaminaMult(Player.HeldItem);
                int scaledUseAnimation = (int)(item.useAnimation / Player.GetAttackSpeed(item.DamageType));

                bool startedAnimation = (Player.itemAnimation > oldItemAnimation && Player.itemAnimationMax > 0);
                oldItemAnimation = Player.itemAnimation;

                // Snapshot stamina before this use's charge (every branch below), so a charged bow can refund part
                // of what an early release actually paid. Branches that charge nothing leave the snapshot equal.
                if (startedAnimation && !puppetSwap)
                {
                    modPlayer.staminaBeforeUseCharge = modPlayer.staminaResourceCurrent;
                    modPlayer.staminaUseChargeTick = Main.GameUpdateCount;
                }

                // Vanilla jousting lances (AI_019) pin itemAnimation with SetDummyItemTime while channelled, so it never
                // rises again and a held lance paid once forever. Count held ticks and treat each scaledUseAnimation
                // ticks as a fresh use, the same rate as re-clicking. Skipped for mirror-puppet passes: the counter is
                // shared with the real player and would tick twice per frame.
                bool isJoustingLance = item.type == ItemID.JoustingLance
                    || item.type == ItemID.ShadowJoustingLance
                    || item.type == ItemID.HallowJoustingLance;

                if (isJoustingLance && !puppetSwap)
                {
                    bool lanceHeld = Player.channel && Player.itemAnimation > 0;

                    if (startedAnimation || !lanceHeld)
                    {
                        joustingLanceHoldTicks = 0;
                    }
                    else
                    {
                        joustingLanceHoldTicks++;

                        int holdCycleTicks = Math.Max(1, scaledUseAnimation);

                        if (joustingLanceHoldTicks >= holdCycleTicks)
                        {
                            joustingLanceHoldTicks = 0;
                            startedAnimation = true;
                        }
                    }

                    // Out of stamina: release the channel so the lance retracts instead of being held for free.
                    bool canKeepHolding = modPlayer.CanUseWeapon;

                    if (lanceHeld && !canKeepHolding && Player.whoAmI == Main.myPlayer)
                    {
                        Player.channel = false;
                    }
                }

                // The held halberd pays once per committed strike/rotation; ItemCheck must not charge its channel too.
                if (item.type == ModContent.ItemType<global::tsorcRevamp.Content.Items.Weapons.Melee.Halberds.DarkrootHalberd>())
                    return true;

                if ((Player.HasBuff(ModContent.BuffType<ArcaneSorcery>())) &&
                    ((modPlayer.staminaResourceCurrent <= modPlayer.staminaResourceMax2 * ArcaneSorceryPlayer.ManaBurnStaminaThreshold / 100f)
                    || Player.HasBuff(ModContent.BuffType<ManaBurn>())))
                {
                    if (!Player.HasBuff(ModContent.BuffType<ManaBurn>()) && Player.itemAnimation > 0)
                    {
                        Player.AddBuff(ModContent.BuffType<ManaBurn>(), ManaBurn.Duration * 60);
                    }
                    return true;
                }

                if (!startedAnimation && item.type != ItemID.Harpoon && item.type != ModContent.ItemType<Freezethrower>()
                     && item.type != ModContent.ItemType<Meltdown>()
                      && item.type != ModContent.ItemType<DivineBoomCannon>()
                       && item.type != ModContent.ItemType<DivineSpark>())
                {
                    return true;
                }
                /*if (item.DamageType == DamageClass.Magic)
                {
                    scaledUseAnimation *= 8;
                    scaledUseAnimation /= 10;
                }*/

                if (tsorcRevampStaminaPlayer.UsesOutputBasedWeaponCost(item))
                {
                    float staminaCost = modPlayer.BeginOutputBasedWeaponUse(item, scaledUseAnimation);
                    modPlayer.staminaResourceCurrent -= Math.Min(staminaCost, modPlayer.staminaResourceMax2);
                    return true;
                }

                if (item.type == ItemID.CoinGun) //coin gun has a damage stat of zero but can still do damage!
                {
                    modPlayer.staminaResourceCurrent -= ReduceStamina(scaledUseAnimation) * mult;
                }

                // Weapon-classified tools (tsorcRevamp.WeaponClassifiedTools — most of the mod's axes and
                // hammers, which deal real combat damage despite also having chop/dig power) are excluded
                // here so they fall through to the plain legacy weapon cost below instead, same as any
                // sword. Only genuine utility tools (Diamond Pickaxe, Heaven Piercer, vanilla picks/hamaxes)
                // still hit this branch.
                else if ((item.pick != 0 || item.axe != 0 || item.hammer != 0)
                    && (tsorcRevamp.WeaponClassifiedTools == null || !tsorcRevamp.WeaponClassifiedTools.Contains(item.type)))
                {
                    // Paid on every swing now (hit, miss, tile, or air) instead of only on a landed NPC
                    // hit — see ToolSwingStaminaMult for why this is its own knob and not WeaponStaminaMult
                    // alone. The old on-hit-only charge (tsorcGlobalItem.OnHitNPC) let whiffing skip the
                    // cost entirely and made a single connecting swing pay for every miss that led up to it.
                    //
                    // MUST return here: falling through hits the second if/else-if chain below (the
                    // "useAnimation * 0.8 > max" block), which is not pick/axe/hammer-excluded and would
                    // charge the full, un-scaled ReduceStamina cost a second time on top of this one.
                    modPlayer.staminaResourceCurrent -= ReduceStamina(scaledUseAnimation) * mult * tsorcRevampStaminaPlayer.ToolSwingStaminaMult;
                    return true;
                }

                else if (item.damage <= 1 || item.type == ModContent.ItemType<ArcaneLightrifle>() || item.DamageType == DamageClass.Summon)
                {
                    return true;
                }

                if (item.useAnimation * 0.8f > modPlayer.staminaResourceMax2)
                {
                    modPlayer.staminaResourceCurrent -= modPlayer.staminaResourceMax2 * mult;
                }

                //Note: This is where EVERY other weapon aside from these exceptions applies its stamina usage
                else if (item.type != ItemID.PiranhaGun && item.type != ItemID.Harpoon && item.type != ModContent.ItemType<Meltdown>() && item.type != ModContent.ItemType<Freezethrower>()
                    && !(item.type == ModContent.ItemType<DivineSpark>() || item.type == ModContent.ItemType<DivineBoomCannon>()))
                {
                    modPlayer.staminaResourceCurrent -= ReduceStamina(scaledUseAnimation) * mult;
                }

                //i have no clue how they made this item behave the way it does, but it is deeply cursed
                else if (item.type == ItemID.Harpoon && Player.itemAnimation == 4)
                {
                    modPlayer.staminaResourceCurrent -= 14 * mult;
                }

                if (Player.itemAnimation != 0 && (item.type == ModContent.ItemType<Meltdown>() || item.type == ModContent.ItemType<Freezethrower>()))
                {
                    modPlayer.staminaResourceCurrent -= 0.7f * mult;
                }

                if (Player.itemAnimation != 0 && (item.type == ModContent.ItemType<DivineSpark>() || item.type == ModContent.ItemType<DivineBoomCannon>()))
                {
                    modPlayer.staminaResourceCurrent -= 1.2f * mult;
                }
            }

            #endregion

            return true;
        }

        public void QueueDodgeroll(float wantTime, sbyte direction, bool force = false, sbyte verticalDirection = 0)
        {
            wantsDodgerollTimer = wantTime;
            wantedDodgerollDir = direction;
            wantedDodgerollVerticalDir = verticalDirection;

            if (force)
            {
                dodgeCooldown = 0;
            }
        }

        internal static void ReadDodgerollPacket(BinaryReader reader, int sender)
        {
            bool fromServer = reader.ReadBoolean();
            int playerIndex = reader.ReadByte();
            bool isServer = Main.netMode == NetmodeID.Server;

            if (playerIndex >= Main.maxPlayers || (isServer && (fromServer || playerIndex != sender)) || (!isServer && !fromServer))
            {
                return;
            }

            sbyte horizontalDirection = reader.ReadSByte();
            sbyte verticalDirection = reader.ReadSByte();
            sbyte facing = reader.ReadSByte();
            Vector2 startVelocity = reader.ReadVector2();
            bool lightningDash = reader.ReadBoolean();
            bool cloakStarted = reader.ReadBoolean();
            Vector2 cloakPosition = Vector2.Zero;
            if (cloakStarted)
            {
                cloakPosition = reader.ReadVector2();
            }

            if (horizontalDirection < -1 || horizontalDirection > 1 || verticalDirection < -1 || verticalDirection > 1
                || (horizontalDirection == 0 && verticalDirection == 0) || (facing != -1 && facing != 1)
                || !float.IsFinite(startVelocity.X) || !float.IsFinite(startVelocity.Y)
                || !float.IsFinite(cloakPosition.X) || !float.IsFinite(cloakPosition.Y))
            {
                return;
            }

            Player player = Main.player[playerIndex];
            tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();
            modPlayer.wantedDodgerollDir = horizontalDirection;
            modPlayer.wantedDodgerollVerticalDir = verticalDirection;
            modPlayer.syncedDodgerollFacing = facing;
            modPlayer.syncedDodgerollVelocity = startVelocity;
            modPlayer.syncedDodgerollLightning = lightningDash;
            modPlayer.forceDodgeroll = true;

            // Stored on arrival, not when the roll replays, so it is in place before the cloak buff syncs in.
            if (cloakStarted)
            {
                modPlayer.serpentCloakDecoyPosition = cloakPosition;
            }

            if (isServer)
            {
                modPlayer.SendDodgerollPacket(horizontalDirection, verticalDirection, facing, startVelocity, lightningDash, cloakStarted);
            }
        }

        private void SendDodgerollPacket(sbyte horizontalDirection, sbyte verticalDirection, sbyte facing, Vector2 startVelocity, bool lightningDash, bool cloakStarted)
        {
            bool isServer = Main.netMode == NetmodeID.Server;
            ModPacket rollPacket = Mod.GetPacket();
            rollPacket.Write(tsorcPacketID.SyncPlayerDodgeroll);
            rollPacket.Write(isServer);
            rollPacket.Write((byte)Player.whoAmI);
            rollPacket.Write(horizontalDirection);
            rollPacket.Write(verticalDirection);
            rollPacket.Write(facing);
            rollPacket.WriteVector2(startVelocity);
            rollPacket.Write(lightningDash);
            rollPacket.Write(cloakStarted);
            if (cloakStarted)
            {
                rollPacket.WriteVector2(serpentCloakDecoyPosition);
            }

            int ignoredClient = isServer ? Player.whoAmI : -1;
            rollPacket.Send(ignoreClient: ignoredClient);
        }

        /// <summary>
        /// Perfect dodge: rolling into an attack that was about to connect grants a short stamina-regeneration and
        /// critical-strike buff. It used to refund half the roll's stamina too; that was removed 2026-10-18 because
        /// it let a well-timed roll skip most of its cost.
        ///
        /// Detected by hitbox overlap rather than by hooking the hit, because a successful dodge produces
        /// no hit to hook — the roll sets <c>Player.immune</c>, and damage sources check that themselves
        /// and skip out before <c>Player.Hurt</c> (and therefore any ModPlayer dodge hook) is ever reached.
        /// From the game's perspective nothing happened, so "what would have hit me" has to be inferred.
        ///
        /// That makes this approximate where the parry is exact. It can over-trigger on a projectile that
        /// overlapped but would have expired or been on its own immunity cooldown, and it misses attacks
        /// that deal damage through custom checks instead of hitbox overlap.
        /// </summary>
        private void CheckPerfectDodge()
        {
            if (perfectDodgeTriggered
                || !Player.GetModPlayer<tsorcRevampPlayer>().SoulsMode
                || Player.whoAmI != Main.myPlayer
                || dodgeTime > PerfectDodgeWindow)
            {
                return;
            }

            Rectangle playerHitbox = Player.Hitbox;

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                // timeLeft > 1 skips projectiles dying this frame, which would not have landed anyway.
                if (projectile != null && projectile.active && projectile.hostile && projectile.damage > 0
                    && projectile.timeLeft > 1 && projectile.Hitbox.Intersects(playerHitbox))
                {
                    AwardPerfectDodge();
                    return;
                }
            }

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (UsefulFunctions.IsHostileThreat(npc) && npc.Hitbox.Intersects(playerHitbox))
                {
                    AwardPerfectDodge();
                    return;
                }
            }
        }

        private void AwardPerfectDodge()
        {
            perfectDodgeTriggered = true;

            Player.AddBuff(ModContent.BuffType<Buffs.PerfectDodge>(), Buffs.PerfectDodge.DurationTicks);

            SoundEngine.PlaySound(SoundID.Item4 with { Volume = 0.35f, PitchVariance = 0.2f }, Player.position);

            Vector2 origin = Player.Center;
            for (int i = 0; i < 16; i++)
            {
                Vector2 velocity = (MathHelper.TwoPi * i / 16f).ToRotationVector2() * Main.rand.NextFloat(2.2f, 4.4f);
                Dust dust = Dust.NewDustPerfect(origin, DustID.SilverFlame, velocity, 90, Color.White, 1.15f);
                dust.noGravity = true;
            }
            for (int i = 0; i < 5; i++)
            {
                Dust twinkle = Dust.NewDustPerfect(origin + Main.rand.NextVector2Circular(12f, 18f),
                    DustID.TreasureSparkle, Main.rand.NextVector2Circular(0.8f, 0.8f), 70, Color.White, 0.95f);
                twinkle.noGravity = true;
            }
            Lighting.AddLight(origin, new Vector3(0.45f, 0.55f, 0.75f));
        }

        //request that the compiler inlines this method, as opposed to making method calls which are slightly slower
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static internal float ReduceStamina(int itemUseAnimation)
        {
            // y=\left(\log_{1.025}\left(x+41\right)\right)-150.392
            //float foo = (float)((Math.Log(itemUseAnimation + 41, 1.025)) - 150.392);
            //Main.NewText(foo);
            return (float)((Math.Log(itemUseAnimation + 41, 1.025)) - 150.392);
        }

        public int KeyDirection(Player player) => player.controlLeft ? -1 : player.controlRight ? 1 : 0;
        public static bool OnGround(Player player) => player.velocity.Y == 0f;
        public static bool WasOnGround(Player player) => player.oldVelocity.Y == 0f;
        public static float StepTowards(float value, float goal, float step)
        {
            if (goal > value)
            {
                value += step;

                if (value > goal)
                {
                    return goal;
                }
            }
            else if (goal < value)
            {
                value -= step;

                if (value < goal)
                {
                    return goal;
                }
            }

            return value;
        }

        private bool TryStartDodgeroll()
        {
            bool isLocal = Player.whoAmI == Main.myPlayer;

            if (isLocal && !Systems.CutsceneSystem.FreezesPlayers && wantsDodgerollTimer <= 0f && tsorcRevamp.DodgerollKey.JustPressed && !Player.mouseInterface
                // > 0, not > 30: the roll now follows the same rule as every other action — you may act with any
                // stamina at all, and overdrawing banks the shortfall as debt you must repay before acting again.
                // The old hard gate was the odd one out, and it made the roll silently unresponsive rather than
                // letting the player make the risky call themselves.
                && Player.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceCurrent > 0 && !Player.GetModPlayer<EstusFlaskPlayer>().IsDrinking && !Player.GetModPlayer<CeruleanFlaskPlayer>().IsDrinking
                && !Player.HasBuff(BuffID.Frozen) && !Player.HasBuff(ModContent.BuffType<Hold>()) && !Player.HasBuff(BuffID.Stoned) && !Player.HasBuff(ModContent.BuffType<Stiff>()))
            {
                sbyte verticalInput = 0;
                if (Player.controlUp != Player.controlDown)
                {
                    verticalInput = Player.controlUp ? (sbyte)-1 : (sbyte)1;
                }

                QueueDodgeroll(0.25f, (sbyte)KeyDirection(Player), verticalDirection: verticalInput);
            }

            if (!forceDodgeroll)
            {
                //Only initiate dodgerolls locally.
                if (!isLocal)
                {
                    return false;
                }

                //Input & cooldown check. The cooldown can be enforced by other actions.
                if (wantsDodgerollTimer <= 0f || dodgeCooldown.Active)
                {
                    return false;
                }

                //Disabled as an experiment
                bool itemBlocking = Player.itemAnimation > 0;
                if (Player.GetModPlayer<tsorcRevampPlayer>().ReflectionShiftEnabled)
                {
                    itemBlocking = false;
                }

                //Don't allow dodging on mounts
                if (Player.mount != null && Player.mount.Active)
                {
                    return false;
                }
            }

            Vector2 startVelocity = Player.velocity;
            if (forceDodgeroll)
            {
                startVelocity = syncedDodgerollVelocity;
                Player.velocity = startVelocity;
            }

            bool onGround = startVelocity.Y == 0f;
            // Ornstein's set turns every roll into the Ghost Step dash. The lightning is paid for by the owner, whose
            // mana is the only exact value, and other clients follow the flag in the roll packet.
            OrnsteinSpellbladePlayer spellblade = Player.GetModPlayer<OrnsteinSpellbladePlayer>();
            dodgeIsLightningDash = false;

            if (forceDodgeroll)
            {
                dodgeIsLightningDash = syncedDodgerollLightning;
            }
            else if (spellblade.SetActive && Player.statMana >= OrnsteinBody.LightningDashManaCost)
            {
                SpendManaOnHit(OrnsteinBody.LightningDashManaCost);
                dodgeIsLightningDash = true;
            }

            dodgeIsGhostStep = GhostStepEquipped || spellblade.SetActive || dodgeIsLightningDash;
            sbyte verticalDirection = wantedDodgerollVerticalDir;
            dodgeDirection = wantedDodgerollDir;
            dodgeDirectionVisual = (sbyte)Player.direction;

            if (forceDodgeroll)
            {
                dodgeDirectionVisual = syncedDodgerollFacing;
            }
            else
            {
                if (dodgeIsGhostStep)
                {
                    verticalDirection = 0;
                }
                else if (verticalDirection > 0 && startVelocity.Y * Player.gravDir >= 0f)
                {
                    // Check for support at the feet so zero velocity at a jump apex still allows a dive.
                    Vector2 footProbe = Player.BottomLeft;
                    if (Player.gravDir < 0f)
                    {
                        footProbe = Player.TopLeft - new Vector2(0f, DodgeGroundProbeDepth);
                    }

                    if (Collision.SolidCollision(footProbe, Player.width, DodgeGroundProbeDepth, acceptTopSurfaces: true))
                    {
                        verticalDirection = 0;
                    }
                }

                if (verticalDirection == 0 && dodgeDirection == 0)
                {
                    dodgeDirection = dodgeDirectionVisual;
                }
                else if (verticalDirection != 0 && dodgeDirection != 0)
                {
                    dodgeDirectionVisual = dodgeDirection;
                }
            }

            dodgeLiftStartedOnGround = verticalDirection < 0 && onGround;
            wantsDodgerollTimer = 0f;
            Player.grappling[0] = -1;
            Player.grapCount = 0;
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (projectile.active && projectile.owner == Player.whoAmI
                    && (projectile.aiStyle == ProjAIStyleID.Hook || projectile.aiStyle == ProjAIStyleID.Flail || projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ModdedFlail))
                {
                    projectile.Kill();
                }
            }

            //Player.eocHit = 1;

            isDodging = true;

            if (!Main.dedServ)
            {
                if (dodgeIsLightningDash)
                {
                    SoundEngine.PlaySound(SoundID.Item94 with { Volume = 0.8f, PitchVariance = 0.2f }, Player.position);
                }
                else if (dodgeIsGhostStep)
                {
                    SoundEngine.PlaySound(SoundID.Grass with { Volume = 0.8f, PitchVariance = 0.2f }, Player.position);
                }
                else
                {
                    string soundFile = "tsorcRevamp/Sounds/DarkSouls/roll" + Main.rand.Next(1, 3);
                    SoundStyle rollSound = new SoundStyle(soundFile)
                    {
                        Volume = 0.1f,
                        PitchVariance = 0.4f
                    };
                    SoundEngine.PlaySound(rollSound, Player.position);
                }
            }
            //only subtract stamina on a successful roll
            float rollStaminaCost = RollStaminaCost;
            Player.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceCurrent -= rollStaminaCost;
            perfectDodgeTriggered = false;
            Player.immune = true;
            Player.immuneTime = DefaultDodgeImmuneTime;
            dodgeStartRot = Player.GetModPlayer<tsorcRevampPlayer>().rotation;
            dodgeItemRotation = Player.itemRotation;
            dodgeTime = 0f;
            dodgeCooldown = DodgeDefaultCooldown;

            dodgeDuration = DodgeTimeMax;

            bool cloakStarted = false;
            if (CloakingSerpentScaleEquipped && serpentCloakCooldownTicks <= 0)
            {
                cloakStarted = true;

                // Only the owner knows exactly where the roll began; other machines take this from the roll packet.
                if (isLocal)
                {
                    serpentCloakDecoyPosition = Player.position;
                }

                serpentCloakCooldownTicks = Content.Items.Accessories.Mobility.CloakingSerpentScale.CloakingSerpentScaleItem.CloakCooldownSeconds * 60;
                int cloakTicks = (int)(Content.Items.Accessories.Mobility.CloakingSerpentScale.CloakingSerpentScaleItem.CloakDurationSeconds * 60f);
                Player.AddBuff(ModContent.BuffType<Content.Items.Accessories.Mobility.CloakingSerpentScale.CloakingSerpentScaleBuff>(), cloakTicks);

                // Cooldown icon runs for the same span as serpentCloakCooldownTicks (counted from the roll, so it overlaps the cloak).
                Player.AddBuff(ModContent.BuffType<Content.Items.Accessories.Mobility.CloakingSerpentScale.CloakingSerpentScaleCooldownBuff>(), serpentCloakCooldownTicks);

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.45f, Pitch = 0.35f }, Player.Center);

                    for (int i = 0; i < 12; i++)
                    {
                        Vector2 mistVel = Main.rand.NextVector2Circular(2.8f, 2.8f);
                        Dust mist = Dust.NewDustPerfect(Player.Center, DustID.AncientLight, mistVel, 55, new Color(175, 90, 245), Main.rand.NextFloat(0.9f, 1.2f));
                        mist.noGravity = true;
                    }
                }
            }

            if (dodgeIsGhostStep)
            {
                // Ghost Step and the Ornstein set give one dash between them, so their bonuses never stack.
                int dashExtraFrames = OrnsteinBody.LightningDashExtraImmunityFrames;
                dodgeDashExtraTiles = OrnsteinBody.LightningDashExtraDistanceTiles;

                if (GhostStepEquipped)
                {
                    dashExtraFrames = GhostStepItem.ExtraImmunityFrames;
                    dodgeDashExtraTiles = GhostStepItem.ExtraDistanceTiles;
                }

                dodgeDuration += dashExtraFrames / 60f;

                if (dodgeIsLightningDash && isLocal)
                {
                    spellblade.SpawnDashHitbox();
                }

                // Gold and electric burst where a Lightning Dash starts. Runs on every client, like the puff below.
                if (dodgeIsLightningDash && !Main.dedServ)
                {
                    for (int i = 0; i < LightningDashStartDust; i++)
                    {
                        int burstType = i % 2 == 0 ? DustID.GoldFlame : DustID.Electric;
                        Vector2 burstPosition = Player.Center + Main.rand.NextVector2Circular(10f, 16f);
                        Dust burst = Dust.NewDustPerfect(burstPosition, burstType, Main.rand.NextVector2Circular(3f, 3f), 60, default, 1f);
                        burst.noGravity = true;
                    }
                }

                // Faint white puff at the start of the dash, drifting back the way we came. Runs on every client
                // (remote players reach here through forceDodgeroll); a dedicated server has nothing to draw.
                if (!Main.dedServ && !dodgeIsLightningDash)
                {
                    for (int i = 0; i < 18; i++)
                    {
                        Vector2 puffPosition = Player.Center + Main.rand.NextVector2Circular(10f, 16f);
                        Vector2 puffVelocity = Main.rand.NextVector2Circular(1.6f, 1.6f);
                        puffVelocity.X -= dodgeDirection * Main.rand.NextFloat(0.5f, 2.5f);

                        Dust puff = Dust.NewDustPerfect(puffPosition, DustID.WhiteTorch, puffVelocity, 150, Color.White, 0.9f);
                        puff.noGravity = true;
                    }
                }
            }

            // Capped at RollMaxCarrySpeed: this carries the player's current speed INTO the
            // roll (see UpdateDodging), and without a cap any external velocity spike — a boss push, a
            // knockback, anything that sets velocity.X directly rather than through normal acceleration —
            // becomes the roll's new base speed and then gets the 1.4x ground multiplier on top of it.
            beforeRollSpeed = Math.Min(Math.Abs(startVelocity.X), RollMaxCarrySpeed);


            if (!Player.GetModPlayer<tsorcRevampPlayer>().CanUseItemsWhileDodging)
            {
                Player.channel = false;
                Player.TryInterruptingItemUsage();
            }

            if (isLocal && Main.netMode == NetmodeID.MultiplayerClient)
            {
                SendDodgerollPacket(dodgeDirection, verticalDirection, dodgeDirectionVisual, startVelocity, dodgeIsLightningDash, cloakStarted);
            }

            forceDodgeroll = false;

            // Apply one vertical impulse and let the normal gravity and tile collision finish the arc.
            if (verticalDirection < 0)
            {
                Player.jump = 0;
                float gravity = Math.Max(0f, Player.gravity);
                float launchSpeed = MathF.Sqrt(2f * gravity * DodgeFlipHeight);
                // Gravity ticks before the first movement step, so add half a tick to reach the target height.
                launchSpeed += gravity * 0.5f;
                Player.velocity.Y = -launchSpeed * Player.gravDir;
            }
            else if (verticalDirection > 0)
            {
                Player.jump = 0;
                float fallSpeed = Math.Max(0f, startVelocity.Y * Player.gravDir);
                Player.velocity.Y = (fallSpeed + DodgeDownwardBoost) * Player.gravDir;
            }

            deaccelerationRate = 0.9f;
            // Deacceleration Factor: Denotes how many times less deacceleration occurs midair.
            // Inches the speed multiplier due to deacceleration in midair closer to but never reaching 1 based on the factor given.
            deaccelerationFactor = 3f;
            airDeaccelerationRate = deaccelerationRate + (1 - 1f / deaccelerationFactor) * (1f - deaccelerationRate);

            // Invulnerable frames for this roll, adjusted by the accessories below. The roll's i-frames are its
            // duration (isDodging gates every hit), so the net bonus is folded into dodgeDuration at the end.
            int immuneFrames = DefaultDodgeImmuneTime;
            dodgeCooldown = 30;

            // Define custom roll parameters when acessories conflict.
            // Chloranthy Rings no longer modify deaccelerationRate � their speed boost during the roll
            // already extends travel distance; adding a per-frame deceleration bonus on top produced a
            // persistent "slippery ice" glide after the roll that made precise stopping impossible.
            if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing2 && Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis)
            {
                immuneFrames += 2;
                dodgeCooldown = 10;
            }
            // ChloranthyRing1 cancels out completely with the IceboundMythrilAegis
            else if (!(Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing1 && Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis))
            {
                // To make sure player does not benefit from stacking ring 1 and 2
                if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing2)
                {
                    immuneFrames += 4;
                    dodgeCooldown = 0;
                }
                else if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing1)
                {
                    immuneFrames += 2;
                    dodgeCooldown = 10;
                }

                if (Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis)
                {
                    deaccelerationRate -= 0.13f;
                    immuneFrames -= 2;
                    dodgeCooldown = 35;
                }
            }

            if (Player.GetModPlayer<tsorcRevampPlayer>().BurdenOfSmough)
            {
                deaccelerationRate -= 0.25f;
                immuneFrames -= 4;
                dodgeCooldown = dodgeCooldown.Value + 10;
            }

            if (Player.GetModPlayer<tsorcRevampPlayer>().HollowSoldierAgility)
            {
                immuneFrames += 2;
                dodgeCooldown = dodgeCooldown.Value > 20 ? dodgeCooldown.Value - 20 : 0;

                if (onGround)
                {
                    deaccelerationRate += 0.05f;
                    immuneFrames += 2;
                    dodgeCooldown = dodgeCooldown.Value > 2 ? dodgeCooldown.Value - 2 : 0;
                }
            }

            // Apply the accessories' net i-frame change to the roll's real length. Floored so the -6 worst case
            // (Burden + Icebound) can't shorten the roll past its decel phase.
            dodgeDuration += (immuneFrames - DefaultDodgeImmuneTime) / 60f;
            dodgeDuration = Math.Max(dodgeDuration, DodgeTimeMax * 0.7f);

            return true;
        }
        private void UpdateDodging()
        {
            wantsDodgerollTimer = StepTowards(wantsDodgerollTimer, 0f, (float)1 / 60);

            // Runs before every early return below so the trail keeps fading after the dash ends.
            if (isDodging && dodgeIsGhostStep)
            {
                ghostStepAfterglow = GhostAfterglowFrames;
            }
            else if (ghostStepAfterglow > 0)
            {
                ghostStepAfterglow--;
            }

            noDodge |= Player.mount.Active;

            if (Player.CCed)
            {
                noDodge = true;
            }

            if (noDodge)
            {
                isDodging = false;
                noDodge = false;

                return;
            }

            //Attempt to initiate a dodgeroll if the player isn't doing one already.
            if (!isDodging && !TryStartDodgeroll())
            {
                return;
            }

            // Keep a grounded flip's sideways travel at ground-roll speed after the vertical launch.
            bool useGroundRollPhysics = dodgeLiftStartedOnGround || OnGround(Player);

            TryGrantArtoriasAbysswalkerPoise();

            // Electric sparks along the path of a Lightning Dash: two per tick, plus a third on every other tick.
            if (dodgeIsLightningDash && !Main.dedServ)
            {
                int sparkCount = Main.GameUpdateCount % 2 == 0 ? 3 : 2;

                for (int i = 0; i < sparkCount; i++)
                {
                    Vector2 sparkPosition = Player.Center + Main.rand.NextVector2Circular(12f, 20f);
                    Dust spark = Dust.NewDustPerfect(sparkPosition, DustID.Electric, Main.rand.NextVector2Circular(1.2f, 1.2f), 60, default, 0.75f);
                    spark.noGravity = true;
                }
            }
            /*
            bool chloranthyRing = false;
            for (int i = 3; i <= (8 + Player.extraAccessorySlots); i++) {
                if (Player.armor[i].type == ModContent.ItemType<Items.Accessories.Expert.ChloranthyRing>()) {
                    chloranthyRing = true;
                    break;
                }
            }
            
            bool chloranthyRing2 = false;
            for (int i = 3; i <= (8 + Player.extraAccessorySlots); i++) {
                if (Player.armor[i].type == ModContent.ItemType<Items.Accessories.Expert.ChloranthyRing2>()) {
                    chloranthyRing2 = true;
                    break;
                }
            }*/

            // Time at which the full-speed burst ends. A normal roll bursts for half its duration then coasts and
            // decays; the Ghost Step dash holds full speed longer and then stops or hands off to a run.
            // Anchored to the BASE duration, not dodgeDuration: accessory i-frame bonuses lengthen the roll's tail
            // (slow decay, little extra travel) rather than stretching the burst and the distance with it.
            float fullSpeedEnd = DodgeTimeMax * 0.5f;
            if (dodgeIsGhostStep)
            {
                fullSpeedEnd = dodgeDuration * GhostDashFraction;
            }

            //Apply velocity
            if (dodgeTime < fullSpeedEnd)
            {
                dodgeSpeed = 8f;

                // Increase the base roll speed if the player is moving faster than the default
                if (beforeRollSpeed > dodgeSpeed)
                {
                    dodgeSpeed = beforeRollSpeed;
                }

                // Chloranthy Ring dodge-speed boost � intended to grant only "a little bit more dodge length"
                // (a subtle distance increase, not a flat-out velocity multiplier). Values were previously
                // +3 / +6 which combined with the ground multiplier and momentum carry produced an extreme
                // total. Dialed back to +1 / +2 to restore the original tuning intent.
                if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing2 && Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis)
                {
                    dodgeSpeed += 1f;
                }
                else if (!(Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing1 && Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis))
                {
                    if (Player.GetModPlayer<tsorcRevampPlayer>().IceboundMythrilAegis)
                    {
                        dodgeSpeed -= 1f;
                    }

                    if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing2)
                    {
                        dodgeSpeed += 2f;
                    }
                    else if (Player.GetModPlayer<tsorcRevampPlayer>().ChloranthyRing1)
                    {
                        dodgeSpeed += 1f;
                    }
                }

                if (Player.GetModPlayer<tsorcRevampPlayer>().HollowSoldierAgility)
                {
                    dodgeSpeed += 2f;
                }

                if (Player.GetModPlayer<tsorcRevampPlayer>().BurdenOfSmough)
                {
                    dodgeSpeed -= 2.5f;
                }

                float rollSpeedMultiplier = useGroundRollPhysics ? 1.4f : 1.1f;
                dodgeSpeed *= rollSpeedMultiplier;

                if (dodgeIsGhostStep)
                {
                    // Aim for "the roll's distance + ExtraDistanceTiles". The roll would have covered about
                    // dodgeSpeed * GhostRollTravelSpeedTicks; the dash covers dodgeSpeed' * (burst frames + stop tail),
                    // where the tail is the geometric sum of the stop decay (0.3 + 0.09 + ... = 0.3 / 0.7).
                    float rollEquivalentTravel = dodgeSpeed * GhostRollTravelSpeedTicks;
                    float ghostTravel = rollEquivalentTravel + dodgeDashExtraTiles * 16f;
                    float burstFrames = (float)Math.Ceiling(fullSpeedEnd * 60f);
                    float stopTailFrames = GhostStopDecay / (1f - GhostStopDecay);
                    dodgeSpeed = ghostTravel / (burstFrames + stopTailFrames);
                }

                dodgeSpeed *= dodgeDirection;

                // Bug fix: speedMultiplier was being applied twice (once into dodgeSpeed above, then
                // again here when assigning velocity), producing ~1.96� the intended velocity on the
                // ground and amplifying every other boost (Chloranthy rings, momentum carry, etc.).
                Player.velocity.X = dodgeSpeed;
            }

            Player.pulley = false;

            //Apply rotations & direction
            forcedItemRotation = dodgeItemRotation;
            forcedDirection = dodgeDirectionVisual;

            // Ghost Step dashes upright with the player's own run/jump frames instead of tucking into a spinning roll.
            if (!dodgeIsGhostStep)
            {
                forcedLegFrame = PlayerFrames.Jump;

                // A vertical-only flip spins forward using facing, since it has no horizontal direction.
                int spinDirection = dodgeDirection == 0 ? dodgeDirectionVisual : dodgeDirection;
                float spinEnd = MathHelper.TwoPi * spinDirection;
                float spinProgress = MathHelper.Clamp(dodgeTime / dodgeDuration, 0f, 1f);
                rotation = MathHelper.Lerp(dodgeStartRot, spinEnd, spinProgress);
            }

            //Progress the dodgeroll
            dodgeTime += 1f / 60f;
            Player.immune = true;

            CheckPerfectDodge();

            if (dodgeTime >= DodgeTimeMax * 0.6f)
            {
                if (isDodging && Player.GetModPlayer<tsorcRevampPlayer>().MythrilBulwark)
                {
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        NPC other = Main.npc[i];

                        if (!other.friendly & other.Hitbox.Intersects(Utils.CenteredRectangle(Player.Center, new Vector2(200, 200))))
                        {
                            other.AddBuff(ModContent.BuffType<MythrilRamDebuff>(), Content.Items.Accessories.Damage.MythrilBulwark.VulnerabilityDuration * 60);
                        }
                    }
                }
                if (dodgeIsGhostStep)
                {
                    // dodgeTime was already advanced above, so a frame is past the burst only if the PRE-increment
                    // time had reached fullSpeedEnd; comparing the advanced time directly would decay the last burst frame.
                    bool burstEndedThisFrame = dodgeTime - 1f / 60f >= fullSpeedEnd;

                    if (burstEndedThisFrame)
                    {
                        bool holdingDashDirection = KeyDirection(Player) == dodgeDirection;

                        if (holdingDashDirection)
                        {
                            // Carry momentum: ease down to run speed instead of braking. Exit speed is the player's
                            // run speed, or their pre-dash speed if that was higher, capped at RollMaxCarrySpeed.
                            // From a standstill this is what turns the dash into a running start.
                            float runSpeed = Math.Max(Player.maxRunSpeed, Player.accRunSpeed);
                            float exitSpeed = Math.Min(Math.Max(runSpeed, beforeRollSpeed), RollMaxCarrySpeed);
                            Player.velocity.X = MathHelper.Lerp(Player.velocity.X, exitSpeed * dodgeDirection, GhostMomentumBlend);
                        }
                        else
                        {
                            // Precise stop: bleed off nearly all speed in ~3 frames, then snap to zero so there's no drift.
                            Player.velocity.X *= GhostStopDecay;

                            if (Math.Abs(Player.velocity.X) < GhostStopSnapSpeed)
                            {
                                Player.velocity.X = 0f;
                            }
                        }
                    }
                }
                else
                {
                    // If the player is actively running in the roll direction, use a softer decel so
                    // a roll that flows into movement doesn't feel like it hits a wall. When standing
                    // still (or pressing opposite), use the full deceleration for a snappy stop.
                    float groundDecel = deaccelerationRate;
                    if (KeyDirection(Player) == dodgeDirection)
                    {
                        groundDecel = MathHelper.Lerp(deaccelerationRate, 1f, 0.35f);
                    }

                    Player.velocity.X *= useGroundRollPhysics ? groundDecel : airDeaccelerationRate;
                }
            }

            if (dodgeTime >= dodgeDuration)
            {
                isDodging = false;

                // A last crackle where a Lightning Dash ends.
                if (dodgeIsLightningDash && !Main.dedServ)
                {
                    for (int i = 0; i < LightningDashEndDust; i++)
                    {
                        Dust crackle = Dust.NewDustPerfect(Player.Center, DustID.Electric, Main.rand.NextVector2Circular(3.5f, 3.5f), 60, default, 0.9f);
                        crackle.noGravity = true;
                    }
                }

                //Player.eocDash = 0;
                //forceSyncControls = true;
            }
            else
            {
                Player.runAcceleration = 0f;
            }
        }

        public override bool CanBeHitByNPC(NPC npc, ref int cooldownSlot)
        {
            if (serpentsFangContactGraceTicks > 0)
            {
                return false;
            }

            // Serpent's Fang +2 Venom Rush i-frames cover the whole pass-through dash.
            if (serpentsFangRushIFrameTicks > 0)
            {
                return false;
            }

            return !isDodging;
        }

        public override bool CanBeHitByProjectile(Projectile proj)
        {
            if (serpentsFangRushIFrameTicks > 0)
            {
                return false;
            }

            return !isDodging;
        }
    }
}
