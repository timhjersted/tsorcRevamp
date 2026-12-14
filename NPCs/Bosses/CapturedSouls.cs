using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses
{
    // Shared by the two summons. ai[0] is Marik's slot, [1] the move, [2] its clock and [3] the pass direction.
    internal static class CapturedSoul
    {
        internal const int Life = 25000;
        internal const int Arrival = 135;
        internal const int Exit = -1;
        internal const int Rest = 0;
        internal const int First = 1;
        internal const int Second = 2;
        internal const int Dive = 3;

        internal static bool IsSpirit(NPC soul)
        {
            return soul.ModNPC is CapturedGaibon || soul.ModNPC is CapturedSlogra;
        }

        internal static bool IsDiving(NPC soul)
        {
            return IsSpirit(soul) && soul.ai[1] == Dive;
        }

        internal static bool IsBound(NPC soul)
        {
            if (!soul.active || !IsSpirit(soul) || soul.ai[1] == Exit)
            {
                return false;
            }

            NPC owner = Main.npc[(int)soul.ai[0]];
            return owner.active && owner.life > 0 && owner.ModNPC is Marik marik && marik.OwnsSoul(soul);
        }

        internal static int Summon(NPC owner, bool flying)
        {
            Vector2 bottom = owner.Bottom;
            int type = ModContent.NPCType<CapturedSlogra>();
            if (flying)
            {
                type = ModContent.NPCType<CapturedGaibon>();
                bottom.Y -= 220f;
            }
            else
            {
                // Prefer a clear floor beside Marik. A full NPC table or a missing floor defers the cast.
                bool found = false;
                for (int i = 0; i < 17 && !found; i++)
                {
                    int side = i % 2 == 0 ? 1 : -1;
                    float x = owner.Center.X + (8 - i / 2) * 16f * side;
                    for (int j = -4; j <= 10; j++)
                    {
                        Vector2 feet = new Vector2(x, (int)(owner.Bottom.Y / 16f + j) * 16f);
                        Vector2 top = feet - new Vector2(16f, 42f);
                        if (Collision.SolidCollision(top, 32, 42))
                        {
                            continue;
                        }

                        if (!Collision.SolidCollision(top + new Vector2(0f, 42f), 32, 4, true))
                        {
                            continue;
                        }

                        bottom = feet;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return -1;
                }
            }

            int slot = NPC.NewNPC(owner.GetSource_FromAI(), (int)bottom.X, (int)bottom.Y, type,
                ai0: owner.whoAmI, ai2: -Arrival, Target: owner.target);
            if (slot >= Main.maxNPCs)
            {
                return -1;
            }

            NPC spirit = Main.npc[slot];
            spirit.Bottom = bottom;
            spirit.lifeMax = Life;
            spirit.life = Life;
            spirit.netUpdate = true;
            return slot;
        }

        internal static void DrawBond(NPC owner, NPC soul, int remaining)
        {
            float progress = 1f - remaining / 90f;
            Vector2 start = owner.Center;
            Vector2 end = soul.Center;
            Vector2 center = Vector2.Lerp(start, end, progress);
            center.Y -= 76f * MathF.Sin(MathHelper.Pi * progress);
            for (int i = 0; i < 5; i++)
            {
                Vector2 drift = Main.rand.NextVector2Circular(2f, 2f);
                Dust glow = Dust.NewDustPerfect(center, DustID.GemEmerald, drift, 35, default, 1.35f);
                glow.noGravity = true;
            }

            Lighting.AddLight(center, 0.15f, 0.85f, 0.55f);
        }

        internal static void Pulse(Vector2 center, int count)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Vector2 speed = Main.rand.NextVector2Circular(5f, 5f);
                Dust glow = Dust.NewDustPerfect(center, DustID.GemEmerald, speed, 40, default, 1.4f);
                glow.noGravity = true;
                if (i % 2 == 0)
                {
                    Dust spark = Dust.NewDustPerfect(center, DustID.WhiteTorch, speed * 1.5f, 25, default, 0.85f);
                    spark.noGravity = true;
                }

                if (i % 4 == 0)
                {
                    Dust smoke = Dust.NewDustPerfect(center, DustID.Smoke, speed * 0.4f, 65, Color.SeaGreen, 1.2f);
                    smoke.noGravity = true;
                }
            }
        }

        internal static void Begin(NPC soul, int move, int timer = 0)
        {
            soul.ai[1] = move;
            soul.ai[2] = timer;
            soul.ai[3] = 0;
            soul.netUpdate = true;
        }

        internal static bool Tick(NPC soul, ref Vector2 diveVelocity, out Player target)
        {
            target = null;
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            bool flying = soul.ModNPC is CapturedGaibon;
            NPC owner = Main.npc[(int)soul.ai[0]];
            if (soul.ai[1] == Exit)
            {
                soul.ai[2]++;
                soul.velocity *= 0.85f;
                soul.dontTakeDamage = true;
                soul.noGravity = true;
                soul.Opacity = soul.ai[3] * MathHelper.Clamp(1f - soul.ai[2] / 24f, 0f, 1f);
                if (soul.ai[2] == 1)
                {
                    Pulse(soul.Center, 24);
                }

                if (authority && soul.ai[2] >= 24)
                {
                    soul.active = false;
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.SyncNPC, number: soul.whoAmI);
                    }
                }
                return false;
            }

            // The summon can arrive before its owner's packet. Only the server starts a permanent exit.
            if (!IsBound(soul))
            {
                if (authority)
                {
                    Begin(soul, Exit);
                    soul.ai[3] = soul.Opacity;
                    soul.dontTakeDamage = true;
                }
                return false;
            }

            Marik marik = (Marik)owner.ModNPC;
            soul.timeLeft = 750;
            soul.ai[2]++;
            int timer = (int)soul.ai[2];
            int move = (int)soul.ai[1];
            soul.noGravity = flying || move == Dive;
            bool arriving = move == Rest && timer < 0 && soul.ai[3] == 0;
            soul.dontTakeDamage = arriving && timer < -45;
            float opacity = 1f;
            if (arriving)
            {
                opacity = MathHelper.Clamp((timer + Arrival) / 90f, 0f, 1f);
            }

            soul.Opacity = opacity;
            if (!Main.dedServ)
            {
                Lighting.AddLight(soul.Center, 0.14f * opacity, 0.66f * opacity, 0.42f * opacity);
                if (arriving)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(60f, 60f);
                    for (int i = 0; i < 3; i++)
                    {
                        Dust glow = Dust.NewDustPerfect(soul.Center + offset, DustID.GemEmerald, -offset * 0.09f, 45, default, 1.35f);
                        glow.noGravity = true;
                        offset = offset.RotatedBy(MathHelper.TwoPi / 3f);
                    }
                }

                if (arriving && timer == -45)
                {
                    Pulse(soul.Center, 24);
                    SoundEngine.PlaySound(SoundID.Item74, soul.Center);
                }
            }

            if (authority && owner.HasValidTarget && soul.target != owner.target && (move != Dive || !soul.HasValidTarget))
            {
                soul.target = owner.target;
                soul.netUpdate = true;
            }

            if (!soul.HasValidTarget || arriving)
            {
                return false;
            }

            target = Main.player[soul.target];
            if (move == Rest && timer >= 0 && authority)
            {
                int choice = (int)soul.ai[3];
                if (choice == Dive)
                {
                    bool inReach = soul.Distance(target.Center) <= 620f;
                    bool clear = flying || Collision.CanHitLine(soul.Center, 1, 1, target.Center, 1, 1);
                    if (!marik.SoulCanDive || !inReach || !clear)
                    {
                        if (timer < 180)
                        {
                            return false;
                        }

                        // A player beyond dive range still gets pressure. Retry on the next cycle.
                        choice = First;
                    }
                }

                if (choice == 0)
                {
                    choice = First;
                }

                Begin(soul, choice);
                soul.direction = target.Center.X >= soul.Center.X ? 1 : -1;
                if (choice == Dive && !flying)
                {
                    soul.velocity.Y = -16f;
                }
            }

            if (move != Dive)
            {
                return move != Rest;
            }

            int tell = flying ? 50 : 45;
            int elapsed = timer - tell;
            if (elapsed < 0)
            {
                soul.velocity *= 0.9f;
                if (!Main.dedServ)
                {
                    Vector2 speed = Main.rand.NextVector2CircularEdge(4f, 4f);
                    for (int i = 0; i < 4; i++)
                    {
                        Dust dust = Dust.NewDustPerfect(soul.Center + speed * 12f, DustID.Torch, -speed, 35, default, 1.45f);
                        dust.noGravity = true;
                        speed = speed.RotatedBy(MathHelper.PiOver2);
                    }
                }

                if (authority && elapsed == -12)
                {
                    Vector2 aim = target.Center - soul.Center;
                    float distance = aim.Length();
                    // Recheck at commitment. The 20-tick dash covers at most 720 pixels.
                    if (distance > 700f || (!flying && !Collision.CanHitLine(soul.Center, 1, 1, target.Center, 1, 1)))
                    {
                        Begin(soul, Rest, -45);
                        soul.ai[3] = First;
                        return false;
                    }

                    float speed = MathHelper.Clamp((distance + 72f) / 20f, 12f, 36f);
                    soul.velocity = Vector2.Zero;
                    diveVelocity = aim.SafeNormalize(Vector2.UnitY) * speed;
                    soul.direction = aim.X >= 0f ? 1 : -1;
                    soul.netUpdate = true;
                }
            }
            else if (elapsed < 20)
            {
                if (elapsed == 0)
                {
                    Pulse(soul.Center, 18);
                    if (!Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item71, soul.Center);
                    }
                    soul.velocity = diveVelocity;
                    if (authority)
                    {
                        soul.netUpdate = true;
                    }
                }

                if (!Main.dedServ)
                {
                    for (int i = 0; i < 7; i++)
                    {
                        Vector2 position = soul.Center - soul.velocity * (i / 7f);
                        Dust fire = Dust.NewDustPerfect(position, DustID.Torch, -soul.velocity * 0.07f, 35, default, 1.3f);
                        fire.noGravity = true;
                    }
                }
            }
            else
            {
                soul.velocity *= 0.82f;
                soul.noGravity = flying;
                if (authority && elapsed >= 50)
                {
                    Begin(soul, Rest, -45);
                    soul.ai[3] = First;
                }
            }

            return false;
        }
    }

    internal sealed class CapturedGaibon : ModNPC, IDebugAttackLabel
    {
        // Real Expert damage per hit, before defense.
        const int Contact = 140;
        const int DiveHit = 200;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Gaibon));
        private Vector2 diveVelocity;

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.WriteVector2(diveVelocity);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            diveVelocity = reader.ReadVector2();
            NPC.lifeMax = CapturedSoul.Life;
            NPC.life = Math.Min(NPC.life, NPC.lifeMax);
        }

        public override bool CheckActive() => false;
        public override bool PreKill() => false;
        public string DebugAttackLabel => (int)NPC.ai[1] switch
        {
            CapturedSoul.First => "Bombardment",
            CapturedSoul.Second => "Infernal Burst",
            CapturedSoul.Dive => "Swooping Charge",
            _ => "Gathering Souls"
        };

        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[Type] = 2;
            NPCID.Sets.TrailCacheLength[Type] = 6;
            NPCID.Sets.TrailingMode[Type] = 1;
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.aiStyle = -1;
            NPC.width = 70;
            NPC.height = 100;
            NPC.scale = 0.6f;
            NPC.defense = 80;
            NPC.lifeMax = CapturedSoul.Life;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.lavaImmune = true;
            NPC.knockBackResist = 0f;
            NPC.netAlways = true;
            NPC.dontTakeDamage = true;
            NPC.Opacity = 0f;
            EnemyDamage.SetContact(NPC, Contact);
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            if (!CapturedSoul.IsBound(NPC))
            {
                return false;
            }

            if (CapturedSoul.IsDiving(NPC))
            {
                return NPC.ai[2] >= 50 && NPC.ai[2] < 70;
            }

            return NPC.ai[1] != CapturedSoul.Rest;
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life <= 0)
            {
                CapturedSoul.Pulse(NPC.Center, 32);
            }
        }

        public override void AI()
        {
            bool active = CapturedSoul.Tick(NPC, ref diveVelocity, out Player target);
            bool diving = CapturedSoul.IsDiving(NPC);
            EnemyDamage.SetContact(NPC, diving ? DiveHit : Contact);
            if (target == null || diving)
            {
                return;
            }

            int timer = (int)NPC.ai[2];
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            bool bombard = NPC.ai[1] == CapturedSoul.First;
            Vector2 waypoint = target.Center - new Vector2(0f, 300f);
            float speed = 10f;
            if (!Main.dedServ && active && !bombard && timer <= 108)
            {
                Vector2 mouth = NPC.Center + new Vector2(0f, 22f);
                int motes = 1 + Math.Min(4, timer / 12);
                for (int i = 0; i < motes; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(25f, 25f);
                    Dust fire = Dust.NewDustPerfect(mouth + offset, DustID.Torch, -offset * 0.2f, 30, default, 1.35f);
                    fire.noGravity = true;
                }
            }

            if (bombard)
            {
                // Reverse once for the return pass. The time limit also covers a player outrunning the pass.
                if (authority && NPC.ai[3] == 0)
                {
                    NPC.ai[3] = NPC.Center.X < target.Center.X ? 1 : -1;
                    NPC.netUpdate = true;
                }

                float side = NPC.ai[3];
                if (timer > 100)
                {
                    side = -side;
                }

                waypoint.X += side * 480f;
                speed = 11f;
            }

            // Gaibon's acceleration-limited flight. Slow to a hover instead of orbiting at the burst point.
            Vector2 gap = waypoint - NPC.Center;
            Vector2 desired = gap.SafeNormalize(Vector2.Zero) * Math.Min(speed, gap.Length() * 0.1f);
            NPC.velocity = NPC.velocity.MoveTowards(desired, 0.8f);
            if (authority && timer % 30 == 0)
            {
                NPC.netUpdate = true;
            }

            if (!active || !authority)
            {
                return;
            }

            NPC.direction = NPC.Center.X < target.Center.X ? 1 : -1;
            bool drop = bombard && timer >= 32 && timer <= 192 && timer % 16 == 0;
            bool burst = !bombard && (timer == 60 || timer == 84 || timer == 108);
            if (drop || burst)
            {
                int count = drop ? 1 : 5;
                Vector2 origin = NPC.Center + new Vector2(0f, 22f);
                Vector2 aim = (target.Center - origin).SafeNormalize(Vector2.UnitY);
                for (int i = 0; i < count; i++)
                {
                    Vector2 velocity = new Vector2(0f, 8f);
                    if (burst)
                    {
                        velocity = aim.RotatedBy(MathHelper.ToRadians((i - 2) * 14f)) * 10f;
                    }

                    int slot = NPC.NewNPC(NPC.GetSource_FromAI(), (int)origin.X, (int)origin.Y,
                        ModContent.NPCType<CapturedEmber>(), ai0: NPC.whoAmI, ai1: velocity.X, ai2: velocity.Y);
                    if (slot < Main.maxNPCs)
                    {
                        Main.npc[slot].velocity = velocity;
                        Main.npc[slot].netUpdate = true;
                    }
                }
            }

            if (bombard && timer >= 200)
            {
                CapturedSoul.Begin(NPC, CapturedSoul.Rest, -50);
                NPC.ai[3] = CapturedSoul.Second;
            }
            else if (!bombard && timer >= 110)
            {
                CapturedSoul.Begin(NPC, CapturedSoul.Rest, -65);
                NPC.ai[3] = CapturedSoul.Dive;
            }
        }

        public override void FindFrame(int frameHeight)
        {
            NPC.spriteDirection = NPC.direction;
            NPC.rotation = MathHelper.Clamp(NPC.velocity.X * 0.045f, -0.6f, 0.6f);
            NPC.frameCounter++;
            if (NPC.frameCounter >= 6)
            {
                NPC.frameCounter = 0;
                NPC.frame.Y = frameHeight - NPC.frame.Y;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Texture2D texture = TextureAssets.Npc[Type].Value;
            SpriteEffects flip = NPC.direction < 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            Vector2 origin = NPC.frame.Size() * 0.5f;
            Vector2 center = NPC.Center - screenPos;
            Color glow = new Color(45, 220, 158, 0) * NPC.Opacity;
            if (NPC.ai[1] == CapturedSoul.Second && NPC.ai[2] < 60)
            {
                glow = Color.Lerp(glow, new Color(255, 130, 40, 0), NPC.ai[2] / 60f);
            }

            for (int i = 1; i < NPC.oldPos.Length; i++)
            {
                if (NPC.oldPos[i] != Vector2.Zero)
                {
                    Vector2 ghost = center + NPC.oldPos[i] - NPC.position;
                    spriteBatch.Draw(texture, ghost, NPC.frame, glow * (0.24f / i), NPC.rotation, origin, NPC.scale, flip, 0f);
                }
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 edge = center + (i * MathHelper.PiOver4).ToRotationVector2() * 3f;
                spriteBatch.Draw(texture, edge, NPC.frame, glow * 0.23f, NPC.rotation, origin, NPC.scale, flip, 0f);
            }

            Color core = new Color(190, 255, 228) * (NPC.Opacity * 0.86f);
            spriteBatch.Draw(texture, center, NPC.frame, core, NPC.rotation, origin, NPC.scale, flip, 0f);
            return false;
        }
    }

    internal sealed class CapturedSlogra : SlograPuppet
    {
        // Real Expert damage per hit, before defense.
        const int Contact = 160;
        const int DiveHit = 220;
        const int TridentHit = 180;
        private Vector2 diveVelocity;

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.WriteVector2(diveVelocity);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            diveVelocity = reader.ReadVector2();
            NPC.lifeMax = CapturedSoul.Life;
            NPC.life = Math.Min(NPC.life, NPC.lifeMax);
        }

        public override bool CheckActive() => false;
        public override bool PreKill() => false;
        protected override bool HasSpectralOverlay => true;
        protected override float SpectralOverlayScale => 1f;
        protected override Color SpectralOverlayColor => new Color(100, 245, 180);
        protected override Color SpectralHaloColor => new Color(55, 215, 150);
        protected override float SpectralCoreOpacity => NPC.Opacity * 0.86f;
        protected override float SpectralHaloRadius => 3f;
        protected override float SpectralHaloOpacity => 0.24f;
        protected override int SpectralHaloCopyCount => 8;

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.aiStyle = -1;
            NPC.width = 32;
            NPC.height = 42;
            NPC.defense = 90;
            NPC.lifeMax = CapturedSoul.Life;
            NPC.lavaImmune = true;
            NPC.knockBackResist = 0.1f;
            NPC.netAlways = true;
            NPC.dontTakeDamage = true;
            NPC.Opacity = 0f;
            EnemyDamage.SetContact(NPC, Contact);
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            if (!CapturedSoul.IsBound(NPC) || InTridentMelee)
            {
                return false;
            }

            if (CapturedSoul.IsDiving(NPC))
            {
                return NPC.ai[2] >= 45 && NPC.ai[2] < 65;
            }

            return NPC.ai[1] != CapturedSoul.Rest;
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life <= 0)
            {
                CapturedSoul.Pulse(NPC.Center, 32);
            }
        }

        public override void AI()
        {
            UpdateSpectralHistory();
            RelaxArms();
            // Suspend the rest clock during a melee action. Its next ranged attack stays queued.
            if (CapturedSoul.IsBound(NPC) && NPC.HasValidTarget)
            {
                Marik owner = (Marik)Main.npc[(int)NPC.ai[0]].ModNPC;
                bool ready = NPC.ai[1] == CapturedSoul.Rest && NPC.ai[2] >= -45 && NPC.ai[3] != 0;
                if (TickTridentMelee(Main.player[NPC.target], ready && owner.SoulCanDive))
                {
                    return;
                }
            }

            bool active = CapturedSoul.Tick(NPC, ref diveVelocity, out Player target);
            int timer = (int)NPC.ai[2];
            bool diving = CapturedSoul.IsDiving(NPC);
            EnemyDamage.SetContact(NPC, diving ? DiveHit : Contact);
            DebugAttackLabel = (int)NPC.ai[1] switch
            {
                CapturedSoul.First => "Trident Rain",
                CapturedSoul.Second => "Trident Volley",
                CapturedSoul.Dive => "Diving Impale",
                _ => "Gathering Souls"
            };

            if (target == null)
            {
                return;
            }

            if (diving)
            {
                PoseTrident(TridentMove.Dive, timer);
                return;
            }

            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            float gap = target.Center.X - NPC.Center.X;
            if (authority && Math.Abs(gap) > 12f)
            {
                int facing = gap >= 0f ? 1 : -1;
                if (facing != NPC.direction)
                {
                    NPC.direction = facing;
                    NPC.netUpdate = true;
                }
            }

            if (!active)
            {
                if (NPC.velocity.Y == 0f)
                {
                    float speed = MathHelper.Clamp(gap * 0.02f, -4f, 4f);
                    NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, speed, 0.12f);
                    if (authority && NPC.collideX)
                    {
                        NPC.velocity.Y = -9f;
                        NPC.netUpdate = true;
                    }
                }

                return;
            }

            bool rain = NPC.ai[1] == CapturedSoul.First;
            if (rain && timer == 35 && authority)
            {
                NPC.velocity.X = MathHelper.Clamp(gap / 65f, -12f, 12f);
                NPC.velocity.Y = -15f;
                NPC.netUpdate = true;
            }
            else if (!rain || timer < 35 || NPC.collideY)
            {
                NPC.velocity.X *= 0.88f;
            }

            Vector2 delta = target.Center - NPC.Center;
            if (!rain)
            {
                // Match the center tine's 60-tick ballistic arc.
                delta.Y -= CapturedTrident.Gravity * 60f * 61f * 0.5f;
            }
            float pitch = MathF.Atan2(delta.Y, Math.Abs(delta.X));
            TridentMove move = rain ? TridentMove.SoulRain : TridentMove.SoulVolley;
            PoseTrident(move, timer, pitch);
            if (!Main.dedServ && pose.Held)
            {
                Vector2 hand = PuppetHandPosition;
                for (int i = 0; i < 3; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(12f, 12f);
                    Dust glow = Dust.NewDustPerfect(hand + offset, DustID.GemEmerald, -offset * 0.15f, 40, default, 1.2f);
                    glow.noGravity = true;
                }
            }

            if (pose.Release)
            {
                Vector2 hand = PuppetHandPosition;
                CapturedSoul.Pulse(hand, 14);
                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item1, hand);
                }

                if (authority)
                {
                    int count = rain ? 1 : 3;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 aim = target.Center - hand;
                        Vector2 velocity = aim.SafeNormalize(Vector2.UnitY) * 12f;
                        if (!rain)
                        {
                            // Solve the arc at a common arrival time so both flanks land with the center tine.
                            aim.X += (i - 1) * 112f;
                            const float flight = 60f;
                            velocity = aim / flight;
                            velocity.Y -= CapturedTrident.Gravity * (flight + 1f) * 0.5f;
                        }

                        Projectile.NewProjectile(NPC.GetSource_FromAI(), hand, velocity,
                            ModContent.ProjectileType<CapturedTrident>(), EnemyDamage.Projectile(TridentHit),
                            0.5f, Main.myPlayer, NPC.whoAmI, rain ? 0f : 1f);
                    }
                }
            }

            if (authority && timer >= pose.End)
            {
                CapturedSoul.Begin(NPC, CapturedSoul.Rest, -60);
                NPC.ai[3] = rain ? CapturedSoul.Second : CapturedSoul.Dive;
            }
        }
    }

    // Gaibon's flames remain destructible. Skipping the kill pipeline prevents farming their drops.
    internal sealed class CapturedEmber : ModNPC
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(GaibonFireball));
        public override bool PreKill() => false;

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.width = 10;
            NPC.height = 10;
            NPC.aiStyle = -1;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.lifeMax = 1;
            NPC.lavaImmune = true;
            NPC.knockBackResist = 0f;
            EnemyDamage.SetContact(NPC, 160);
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life <= 0)
            {
                CapturedSoul.Pulse(NPC.Center, 12);
            }
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            NPC source = Main.npc[(int)NPC.ai[0]];
            return source.ModNPC is CapturedGaibon && CapturedSoul.IsBound(source);
        }

        public override void AI()
        {
            NPC source = Main.npc[(int)NPC.ai[0]];
            NPC.ai[3]++;
            NPC.velocity = new Vector2(NPC.ai[1], NPC.ai[2]);
            bool expired = NPC.ai[3] >= 150 || Collision.SolidCollision(NPC.position, NPC.width, NPC.height);
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                expired |= source.ModNPC is not CapturedGaibon || !CapturedSoul.IsBound(source);
            }
            if (expired)
            {
                CapturedSoul.Pulse(NPC.Center, 12);
                NPC.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
                }
                return;
            }

            if (Main.dedServ)
            {
                return;
            }

            if (NPC.ai[3] == 1)
            {
                CapturedSoul.Pulse(NPC.Center, 12);
                SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.3f }, NPC.Center);
            }

            Lighting.AddLight(NPC.Center, 0.65f, 0.36f, 0.1f);
            for (int i = 0; i < 3; i++)
            {
                Vector2 position = NPC.Center - NPC.velocity * (i / 3f);
                Dust fire = Dust.NewDustPerfect(position, DustID.Torch, -NPC.velocity * 0.08f, 35, default, 1.4f);
                fire.noGravity = true;
            }
        }
    }

    internal sealed class CapturedTrident : ModProjectile
    {
        public const float Gravity = 0.25f;
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(EarthTrident));

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = true;
            Projectile.penetrate = 1;
            Projectile.timeLeft = 125;
            Projectile.scale = 0.8f;
        }

        public override void AI()
        {
            NPC source = Main.npc[(int)Projectile.ai[0]];
            if (Main.netMode != NetmodeID.MultiplayerClient
                && (source.ModNPC is not CapturedSlogra || !CapturedSoul.IsBound(source)))
            {
                Projectile.Kill();
                return;
            }

            if (Projectile.ai[1] == 1f)
            {
                Projectile.velocity.Y += Gravity;
            }

            Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;
            if (!Main.dedServ)
            {
                int count = Math.Max(3, (int)Math.Ceiling(Projectile.velocity.Length() / 5f));
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = Projectile.Center - Projectile.velocity * (i / (float)count);
                    Dust mote = Dust.NewDustPerfect(point, DustID.GemEmerald, -Projectile.velocity * 0.08f, 45, default, 1.15f);
                    mote.noGravity = true;
                }
            }
        }

        public override bool? CanDamage()
        {
            NPC source = Main.npc[(int)Projectile.ai[0]];
            return source.ModNPC is CapturedSlogra && CapturedSoul.IsBound(source);
        }

        public override Color? GetAlpha(Color lightColor) => new Color(180, 255, 205);

        public override void OnKill(int timeLeft)
        {
            CapturedSoul.Pulse(Projectile.Center, 14);
        }
    }
}
