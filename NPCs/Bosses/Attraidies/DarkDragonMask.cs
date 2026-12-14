using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy.Okiku;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Attraidies
{
    /// <summary>
    /// Second form: while the Shadow Dragon lives he fights on foot with the Rune Blade (AttraidiesDuelist), one move at a
    /// time with a 2s walking recovery, and the dragon fights on its own. With the dragon dead he drifts above the target
    /// raining Obscure Drops, then channels the dragon back. Killing this form hands over to the third.
    /// </summary>
    [AutoloadBossHead]
    public class DarkDragonMask : AttraidiesDuelist
    {
        private const int RainTicks = 600;
        private const int RespawnTick = 780;
        private const int RainInterval = 2;
        private const float RainHeight = 250f;

        // The rain drift: a new spot is picked once a second, or sooner if the target gets this far from the current one.
        private const int DriftRepickTicks = 60;
        private const int DriftLeashCheckTicks = 15;
        private const float DriftLeash = 420f;
        private const float DriftHeightDeadZone = 140f;

        // Real Expert damage per hit, before defense.
        private const int ObscureDropDamage = 240;

        private const int DuelRecoveryTicks = 120;

        private NPCDespawnHandler despawnHandler;
        private bool dragonSpawned;
        private int rainTimer;
        private int dragonIndex;
        private Vector2 driftGoal;

        // TickForm normally tracks the dragon locally. During a stagger it pauses, so a joining
        // client needs the stance from the server even if the dragon dies during the break.
        private bool dragonAlive;
        private bool groundedAtSnapshot;

        private int RespawnTimer
        {
            get => (int)NPC.ai[1];
            set => NPC.ai[1] = value;
        }

        protected override NPCDespawnHandler DespawnHandler => despawnHandler;
        protected override bool PlaysArrivalBurst => true;
        protected override bool DuelActive
        {
            get
            {
                if (!IsAuthority && BossStagger.IsStaggered(NPC))
                {
                    return groundedAtSnapshot;
                }

                return dragonAlive;
            }
        }

        protected override int RollChainLength()
        {
            return 1;
        }

        protected override int RollRecoveryTicks()
        {
            return DuelRecoveryTicks;
        }

        public override void SetDefaults()
        {
            ApplyBodyDefaults(FightWidth, FightHeight);
            ExpertDamage.Contact(NPC, 2);
            NPC.defense = 36;
            NPC.boss = true;
            NPC.BossBar = ModContent.GetInstance<ShadowDragonBossBar>();
            NPC.lifeMax = 24000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath1;
            NPC.npcSlots = 6f;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.DarkDragonMask.DespawnHandler"), Color.DarkMagenta, DustID.PurpleCrystalShard);
        }

        private void SpawnDragon()
        {
            dragonIndex = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.Center.X, (int)NPC.Center.Y, ModContent.NPCType<ShadowDragonHead>(), NPC.whoAmI);
            Main.npc[dragonIndex].velocity.Y = -10;
            RequestNetworkSnapshot();
        }

        private void ResizeHitbox(int width, int height)
        {
            Vector2 center = NPC.Center;
            NPC.width = width;
            NPC.height = height;
            NPC.Center = center;
        }

        protected override void TickForm()
        {
            bool authority = IsAuthority;
            int passiveDust = Dust.NewDust(NPC.position, NPC.width, NPC.height, 62, 0, 0, 100, Color.White, 1.0f);
            Main.dust[passiveDust].noGravity = true;

            DispelGravitation();

            if (!dragonSpawned)
            {
                if (authority)
                {
                    SpawnDragon();
                }

                dragonSpawned = true;
            }

            int headType = ModContent.NPCType<ShadowDragonHead>();
            bool dragonNowAlive = NPC.AnyNPCs(headType);

            // Every machine sees the dragon go missing, so this catches deaths the dragon's own hit effect didn't show here.
            if (dragonAlive && !dragonNowAlive)
            {
                ShadowDragonDeathBurst.Play(dragonIndex);
            }

            // Switching between the duel on foot and the hover: the on-foot body is the rig's own size, and drops to the floor.
            if (dragonNowAlive != dragonAlive)
            {
                ScriptedStaffAngle = null;
                FreeHandGesture = null;

                if (dragonNowAlive)
                {
                    ResizeHitbox(DuelWidth, DuelHeight);
                    ResetDuel();
                }
                else
                {
                    ResizeHitbox(FightWidth, FightHeight);
                }
            }

            dragonAlive = dragonNowAlive;

            if (dragonAlive)
            {
                // A re-summoned dragon, or one that synced in under another slot: keep the index on the live head.
                bool indexStale = !Main.npc[dragonIndex].active || Main.npc[dragonIndex].type != headType;
                if (indexStale)
                {
                    int? foundIndex = UsefulFunctions.GetFirstNPC(headType);
                    if (foundIndex.HasValue)
                    {
                        dragonIndex = foundIndex.Value;
                    }
                }

                TickDuel(authority);
                return;
            }

            NPC.noGravity = true;
            NPC.noTileCollide = true;

            RespawnTimer++;

            if (RespawnTimer <= RainTicks)
            {
                SetPose(AttraidiesPose.Overhead);

                // He glides between fixed spots near the target, never following the target itself, so jumps don't move him.
                // Only the server picks a spot; every machine then steers toward the same synced point.
                if (authority)
                {
                    bool firstPick = RespawnTimer == 1;
                    bool scheduledPick = RespawnTimer % DriftRepickTicks == 0;
                    bool targetEscaped = RespawnTimer % DriftLeashCheckTicks == 0
                        && Math.Abs(TargetPlayer.Center.X - driftGoal.X) > DriftLeash;

                    if (firstPick || scheduledPick || targetEscaped)
                    {
                        // Keep the old height unless the target really changed level; a jump is under the dead zone.
                        float hoverY = TargetPlayer.Center.Y - RainHeight;
                        if (!firstPick && Math.Abs(hoverY - driftGoal.Y) < DriftHeightDeadZone)
                        {
                            hoverY = driftGoal.Y;
                        }

                        driftGoal = new Vector2(TargetPlayer.Center.X + Main.rand.NextFloat(-190f, 190f), hoverY);
                        RequestNetworkSnapshot();
                    }
                }

                // A client can see the dragon die a moment before the first spot arrives; it waits in place until then.
                if (driftGoal != Vector2.Zero)
                {
                    // 7 px/tick near the goal, up to 18 when far. The 5% blend per tick is the delay: he builds up and
                    // sheds speed slowly. The sine bob (25px, 2.6s) keeps him moving once he arrives.
                    Vector2 bobbedGoal = driftGoal + new Vector2(0f, (float)Math.Sin(RespawnTimer * 0.04f) * 25f);
                    Vector2 toGoal = bobbedGoal - NPC.Center;
                    float topSpeed = MathHelper.Clamp(toGoal.Length() / 50f, 7f, 18f);

                    Vector2 desiredVelocity = toGoal * 0.03f;
                    if (desiredVelocity.Length() > topSpeed)
                    {
                        desiredVelocity = Vector2.Normalize(desiredVelocity) * topSpeed;
                    }

                    NPC.velocity = Vector2.Lerp(NPC.velocity, desiredVelocity, 0.05f);
                }

                rainTimer++;
                if (rainTimer >= RainInterval)
                {
                    rainTimer = 0;
                    if (authority)
                    {
                        SpawnObscureDrops();
                    }
                }
            }
            else
            {
                SetPose(AttraidiesPose.Channel);
                NPC.velocity *= 0.93f;
                GatherDust(StaffTip, ArrivalColor, 20f);
            }

            if (RespawnTimer >= RespawnTick && authority)
            {
                SpawnDragon();
                RespawnTimer = 0;
            }
        }

        private void SpawnObscureDrops()
        {
            Vector2 tip = StaffTip;
            Projectile.NewProjectile(NPC.GetSource_FromThis(), tip.X, tip.Y, Main.rand.Next(-120, 120) / 10, -7, ModContent.ProjectileType<ObscureDrop>(), ExpertDamage.Projectile(ObscureDropDamage), 0f, Main.myPlayer);

            if (Main.rand.NextBool(4))
            {
                int speedX = Main.rand.Next(Main.rand.Next(-160, -120), Main.rand.Next(120, 160)) / 10;
                Projectile.NewProjectile(NPC.GetSource_FromThis(), tip.X, tip.Y, speedX, -7, ModContent.ProjectileType<ObscureDrop>(), ExpertDamage.Projectile(ObscureDropDamage), 0f, Main.myPlayer);
            }
        }

        // The buff belongs to its player, so only that player's machine removes it.
        private void DispelGravitation()
        {
            if (Main.dedServ || Main.myPlayer != NPC.target)
            {
                return;
            }

            Player player = Main.LocalPlayer;
            for (int i = 0; i < 10; i++)
            {
                if (player.buffType[i] == BuffID.Gravitation)
                {
                    player.DelBuff(i);
                    Main.NewText(LangUtils.GetTextValue("NPCs.DarkDragonMask.NoGravitaion"), 150, 150, 150);
                    break;
                }
            }
        }

        // The rider's 1 contact damage only exists for health scaling. Landing it would grant immunity to the dragon's real hit.
        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return false;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            base.HitEffect(hit);

            if (NPC.life > 0 || Main.dedServ)
            {
                return;
            }

            BurstDust(NPC.Center, ArrivalColor, 50, 9f);

            // OnKill removes the dragon with him, without a hit of its own.
            if (dragonAlive)
            {
                ShadowDragonDeathBurst.Play(dragonIndex);
            }
        }

        public override void OnKill()
        {
            if (Main.npc[dragonIndex].active && Main.npc[dragonIndex].type == ModContent.NPCType<ShadowDragonHead>())
            {
                Main.npc[dragonIndex].life = 0;
                Main.npc[dragonIndex].active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: dragonIndex);
                }
            }

            SpawnNextForm<Okiku>(removeSelf: false);
            UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.DarkDragonMask.Laughter"), new Color(175, 75, 255));
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.GreaterHealingPotion;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write((short)dragonIndex);
            writer.Write(dragonSpawned);
            writer.Write(dragonAlive);
            writer.WriteVector2(driftGoal);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            dragonIndex = reader.ReadInt16();
            dragonSpawned = reader.ReadBoolean();
            groundedAtSnapshot = reader.ReadBoolean();
            driftGoal = reader.ReadVector2();
        }
    }

    /// <summary>Attraidies' own bar in the usual place, with the Shadow Dragon's stacked above it while the dragon lives.
    /// Vanilla only tracks one boss bar, so his draws both.</summary>
    public class ShadowDragonBossBar : ModBossBar
    {
        private const float StackSpacing = 48f;

        // A custom bar with no icon of its own gets the blank "?" head, so hand it his map icon.
        public override Asset<Texture2D> GetIconTexture(ref Rectangle? iconFrame)
        {
            int headSlot = NPCID.Sets.BossHeadTextures[ModContent.NPCType<DarkDragonMask>()];
            if (headSlot < 0)
            {
                return null;
            }

            return TextureAssets.NpcHeadBoss[headSlot];
        }

        public override bool PreDraw(SpriteBatch spriteBatch, NPC npc, ref BossBarDrawParams drawParams)
        {
            int dragonIndex = NPC.FindFirstNPC(ModContent.NPCType<ShadowDragonHead>());
            if (dragonIndex < 0)
            {
                return true;
            }

            NPC dragon = Main.npc[dragonIndex];
            Texture2D icon = ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(ShadowDragonHead)) + "_BarIcon", AssetRequestMode.ImmediateLoad).Value;

            BossBarDrawParams dragonBar = drawParams;
            dragonBar.BarCenter = drawParams.BarCenter - new Vector2(0f, StackSpacing);
            dragonBar.IconTexture = icon;
            dragonBar.IconFrame = icon.Frame();
            dragonBar.Life = dragon.life;
            dragonBar.LifeMax = dragon.lifeMax;

            // The stagger meter sits behind the bar's top rim, so it has to be drawn first.
            BossStaggerBar.DrawForNPC(spriteBatch, dragon, dragonBar.BarCenter);
            BossBarLoader.DrawFancyBar_TML(spriteBatch, dragonBar);
            return true;
        }
    }
}
