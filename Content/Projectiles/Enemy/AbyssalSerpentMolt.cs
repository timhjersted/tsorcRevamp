using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using tsorcRevamp.NPCs;
using tsorcRevamp.NPCs.Bosses.GreatSerpent;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    public class AbyssalSerpentMolt : ModProjectile
    {
        //Permanent sharing: the projectile draws the captured NPC sprites itself, never a placeholder quad.
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        internal const int FadeTicks = 24;
        internal const int TellTicks = SerpentAI.MoltTellTicks;
        internal const int LiveTicks = SerpentAI.MoltEruptTicks;
        readonly List<ShellPiece> pieces = new List<ShellPiece>();
        bool cancelled;
        int cancellationAge;
        bool arrivalShown;
        bool eruptionShown;
        bool ownerReady;
        bool ownerLive;

        internal readonly struct ShellPiece
        {
            internal readonly Vector2 Center;
            internal readonly float Rotation;
            internal readonly float Scale;
            internal readonly byte Kind;
            internal readonly byte Frame;
            internal readonly bool Flipped;

            internal ShellPiece(Vector2 center, float rotation, float scale, byte kind, byte frame, bool flipped)
            {
                Center = center;
                Rotation = rotation;
                Scale = scale;
                Kind = kind;
                Frame = frame;
                Flipped = flipped;
            }
        }

        public override void SetDefaults()
        {
            Projectile.width = 2;
            Projectile.height = 2;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = TellTicks + LiveTicks + FadeTicks + 30;
            Projectile.netImportant = true;
            Projectile.hide = true;
        }

        public override bool ShouldUpdatePosition()
        {
            return false;
        }

        public void Capture(NPC head)
        {
            pieces.Clear();
            Vector2 minimum = head.Center;
            Vector2 maximum = head.Center;
            NPC segment = head;
            for (int i = 0; i < GreatSerpentHead.TotalSegmentCount; i++)
            {
                if (!segment.active || (segment.whoAmI != head.whoAmI && segment.realLife != head.whoAmI))
                {
                    break;
                }

                byte kind = 0;
                if (segment.type == ModContent.NPCType<GreatSerpentBody>())
                {
                    kind = 1;
                }
                else if (segment.type == ModContent.NPCType<GreatSerpentBody2>())
                {
                    kind = 2;
                }
                else if (segment.type == ModContent.NPCType<GreatSerpentBody3>())
                {
                    kind = 3;
                }
                else if (segment.type == ModContent.NPCType<GreatSerpentTail>())
                {
                    kind = 4;
                }

                //Retracted tail art is invisible and compressed into its preceding link; omit that ghost.
                if (segment.alpha < 240)
                {
                    bool flipped = segment.spriteDirection == 1;
                    byte frame = 0;
                    if (kind == 0)
                    {
                        flipped = Math.Sin(segment.rotation) > 0f;
                        frame = (byte)Math.Clamp(segment.frame.Y / 101, 0, GreatSerpentHead.HeadFrameCount - 1);
                    }

                    pieces.Add(new ShellPiece(segment.Center, segment.rotation, segment.scale, kind, frame, flipped));
                    minimum = Vector2.Min(minimum, segment.Center - new Vector2(100f));
                    maximum = Vector2.Max(maximum, segment.Center + new Vector2(100f));
                }

                if (kind == 4)
                {
                    break;
                }

                int nextIndex = (int)segment.ai[0];
                if (nextIndex < 0 || nextIndex >= Main.maxNPCs || nextIndex == segment.whoAmI)
                {
                    break;
                }

                segment = Main.npc[nextIndex];
            }

            //The broadphase covers the entire frozen chain, so a player at its far tail reaches Colliding.
            Projectile.width = Math.Max(2, (int)Math.Ceiling(maximum.X - minimum.X));
            Projectile.height = Math.Max(2, (int)Math.Ceiling(maximum.Y - minimum.Y));
            Projectile.Center = (minimum + maximum) * 0.5f;
            Projectile.netUpdate = true;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(cancelled);
            writer.Write((byte)Math.Clamp(cancellationAge, 0, FadeTicks));
            writer.Write((byte)pieces.Count);
            writer.Write(Projectile.width);
            writer.Write(Projectile.height);
            writer.WriteVector2(Projectile.Center);
            foreach (ShellPiece piece in pieces)
            {
                writer.WriteVector2(piece.Center);
                writer.Write(piece.Rotation);
                writer.Write(piece.Scale);
                writer.Write(piece.Kind);
                writer.Write(piece.Frame);
                writer.Write(piece.Flipped);
            }
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            cancelled = reader.ReadBoolean();
            cancellationAge = reader.ReadByte();
            int count = reader.ReadByte();
            Projectile.width = reader.ReadInt32();
            Projectile.height = reader.ReadInt32();
            Projectile.Center = reader.ReadVector2();
            pieces.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector2 position = reader.ReadVector2();
                float rotation = reader.ReadSingle();
                float scale = reader.ReadSingle();
                byte kind = reader.ReadByte();
                byte frame = reader.ReadByte();
                bool flipped = reader.ReadBoolean();
                pieces.Add(new ShellPiece(position, rotation, scale, kind, frame, flipped));
            }
        }

        public override void AI()
        {
            int headIndex = (int)Projectile.ai[0];
            GreatSerpentHead data = null;
            if (headIndex >= 0 && headIndex < Main.maxNPCs)
            {
                NPC head = Main.npc[headIndex];
                if (head.active && head.ModNPC is GreatSerpentHead serpent)
                {
                    data = serpent;
                }
            }

            bool ownerValid = data != null && !data.IsDying && data.IsMoltAttack;
            ownerReady = ownerValid;
            ownerLive = ownerValid && data.Attack == GreatSerpentHead.AttackState.MoltErupt && data.AttackTimer > 0;
            if (!ownerValid && !cancelled)
            {
                //Projectile snapshots can arrive before their NPC phase snapshot. A client waits harmlessly
                //for that phase instead of permanently cancelling a legitimate server-spawned shell.
                if (Main.netMode == NetmodeID.MultiplayerClient)
                {
                    return;
                }

                cancelled = true;
                cancellationAge = 0;
                Projectile.netUpdate = Main.netMode != NetmodeID.MultiplayerClient;
            }

            if (cancelled)
            {
                cancellationAge++;
                if (cancellationAge >= FadeTicks)
                {
                    Projectile.Kill();
                    return;
                }
            }
            else
            {
                int age = TellTicks - data.AttackTimer;
                if (data.Attack == GreatSerpentHead.AttackState.MoltErupt)
                {
                    age = TellTicks + LiveTicks - data.AttackTimer;
                }
                else if (data.Attack == GreatSerpentHead.AttackState.MoltRecover)
                {
                    age = TellTicks + LiveTicks + SerpentAI.MoltRecoverTicks - data.AttackTimer;
                }

                Projectile.ai[1] = age;
                if (age >= TellTicks + LiveTicks + FadeTicks)
                {
                    Projectile.Kill();
                    return;
                }
            }

            if (!Main.dedServ && pieces.Count > 0)
            {
                int age = (int)Projectile.ai[1];
                bool erupting = CanDamage() == true;
                if (erupting && !eruptionShown)
                {
                    eruptionShown = true;
                    EmitShellBurst();
                    SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.8f, Pitch = -0.5f }, pieces[0].Center);
                }
                else if (!arrivalShown && age < TellTicks)
                {
                    SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.6f, Pitch = -0.6f }, pieces[0].Center);
                }

                arrivalShown = true;
                float charge = MathHelper.Clamp(age / (float)TellTicks, 0f, 1f);
                int bodyCount = 1 + (int)(charge * 2f);
                for (int i = 0; i < 8; i++)
                {
                    int pieceIndex = (i * pieces.Count / 8 + age) % pieces.Count;
                    ShellPiece piece = pieces[pieceIndex];
                    for (int j = 0; j < bodyCount; j++)
                    {
                        Vector2 offset = Main.rand.NextVector2Circular(8f, 10f);
                        Vector2 velocity = new Vector2(Main.rand.NextFloat(-1f, 1f), -Main.rand.NextFloat(0.8f, 2.8f));
                        Dust body = Dust.NewDustPerfect(piece.Center + offset, DustID.RedTorch, velocity, 45, default, Main.rand.NextFloat(0.95f, 1.45f));
                        body.noGravity = true;
                    }

                    Dust spark = Dust.NewDustPerfect(piece.Center, DustID.TintableDustLighted, Main.rand.NextVector2Circular(2f, 3f), 10, new Color(255, 135, 150), 0.65f);
                    spark.noGravity = true;
                    if (i % 2 == 0)
                    {
                        Dust haze = Dust.NewDustPerfect(piece.Center, DustID.Smoke, new Vector2(0f, -0.7f), 150, new Color(45, 15, 30), 0.65f);
                        haze.noGravity = true;
                        haze.noLight = true;
                        haze.fadeIn = 1.4f;
                    }

                    if (erupting)
                    {
                        Lighting.AddLight(piece.Center, 0.8f, 0.06f, 0.15f);
                    }
                }
            }
        }

        public override bool? CanDamage()
        {
            bool live = ownerReady && ownerLive && !cancelled && pieces.Count > 0 && Projectile.ai[1] >= TellTicks && Projectile.ai[1] < TellTicks + LiveTicks;
            return live;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (CanDamage() != true)
            {
                return false;
            }

            foreach (ShellPiece piece in pieces)
            {
                //Only torso links arm. The narrow head and tail remain decorative because their empty
                //jaw gap / pointed taper cannot be represented faithfully by a thick capsule.
                if (piece.Kind < 1 || piece.Kind > 3)
                {
                    continue;
                }

                Vector2 dimensions = PieceSize(piece.Kind);
                Vector2 along = new Vector2((float)Math.Sin(piece.Rotation), -(float)Math.Cos(piece.Rotation));
                float halfLength = Math.Max(0f, dimensions.Y * 0.5f - dimensions.X * 0.5f) * piece.Scale;
                Vector2 start = piece.Center - along * halfLength;
                Vector2 end = piece.Center + along * halfLength;
                float point = 0f;
                bool intersects = Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), start, end, dimensions.X * 0.75f * piece.Scale, ref point);
                if (intersects && Collision.CanHitLine(piece.Center, 1, 1, targetHitbox.TopLeft(), targetHitbox.Width, targetHitbox.Height))
                {
                    return true;
                }
            }

            return false;
        }

        internal static Vector2 PieceSize(byte kind)
        {
            switch (kind)
            {
                case 0:
                    return new Vector2(76f, 101f);
                case 1:
                    return new Vector2(26f, 28f);
                case 2:
                    return new Vector2(22f, 44f);
                case 3:
                    return new Vector2(18f, 44f);
                default:
                    return new Vector2(10f, 98f);
            }
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCsAndTiles.Add(index);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float age = Projectile.ai[1];
            float fade = MathHelper.Clamp(age / 12f, 0f, 1f);
            if (cancelled)
            {
                fade *= 1f - cancellationAge / (float)FadeTicks;
            }
            else if (age >= TellTicks + LiveTicks)
            {
                fade *= 1f - (age - TellTicks - LiveTicks) / FadeTicks;
            }

            bool live = CanDamage() == true;
            float charge = MathHelper.Clamp(age / TellTicks, 0f, 1f);
            foreach (ShellPiece piece in pieces)
            {
                int npcType = ModContent.NPCType<GreatSerpentHead>();
                switch (piece.Kind)
                {
                    case 1:
                        npcType = ModContent.NPCType<GreatSerpentBody>();
                        break;
                    case 2:
                        npcType = ModContent.NPCType<GreatSerpentBody2>();
                        break;
                    case 3:
                        npcType = ModContent.NPCType<GreatSerpentBody3>();
                        break;
                    case 4:
                        npcType = ModContent.NPCType<GreatSerpentTail>();
                        break;
                }

                Texture2D texture = TextureAssets.Npc[npcType].Value;
                Vector2 dimensions = PieceSize(piece.Kind);
                Rectangle source = new Rectangle(0, (int)dimensions.Y * piece.Frame, (int)dimensions.X, (int)dimensions.Y);
                Vector2 origin = dimensions * 0.5f;
                if (piece.Kind == 0)
                {
                    origin = new Vector2(38f, 64f);
                }

                SpriteEffects effects = SpriteEffects.None;
                if (piece.Flipped)
                {
                    effects = SpriteEffects.FlipHorizontally;
                }

                Vector2 position = piece.Center - Main.screenPosition;
                Color bodyColor = new Color(100, 35, 55) * (0.65f * fade);
                float glowStrength = 0.2f + charge * 0.45f;
                if (live && piece.Kind >= 1 && piece.Kind <= 3)
                {
                    glowStrength = 1.1f;
                }

                Color glowColor = new Color(255, 35, 65, 0) * (glowStrength * fade);
                Main.EntitySpriteDraw(texture, position, source, bodyColor, piece.Rotation, origin, piece.Scale, effects);
                Main.EntitySpriteDraw(texture, position, source, glowColor, piece.Rotation, origin, piece.Scale, effects);

                if (piece.Kind >= 1 && piece.Kind <= 3)
                {
                    //Short cracks stay inside the torso art. These are surface detail, never aiming lines.
                    Vector2[] crackOffsets = { new Vector2(-4f, -8f), new Vector2(3f, -3f), new Vector2(-2f, 3f), new Vector2(4f, 8f) };
                    Color crackColor = new Color(255, 110, 130, 0) * ((0.2f + charge * 0.65f) * fade);
                    for (int i = 1; i < crackOffsets.Length; i++)
                    {
                        Vector2 start = piece.Center + (crackOffsets[i - 1] * piece.Scale).RotatedBy(piece.Rotation);
                        Vector2 end = piece.Center + (crackOffsets[i] * piece.Scale).RotatedBy(piece.Rotation);
                        Utils.DrawLine(Main.spriteBatch, start, end, crackColor, crackColor, 1f);
                    }
                }
            }

            return false;
        }

        void EmitShellBurst()
        {
            if (Main.dedServ || pieces.Count == 0)
            {
                return;
            }

            for (int i = 0; i < 24; i++)
            {
                ShellPiece piece = pieces[i * pieces.Count / 24];
                Dust body = Dust.NewDustPerfect(piece.Center, DustID.RedTorch, Main.rand.NextVector2Circular(3f, 5f), 40, default, Main.rand.NextFloat(0.95f, 1.55f));
                body.noGravity = true;
            }

            for (int i = 0; i < 14; i++)
            {
                ShellPiece piece = pieces[i * pieces.Count / 14];
                Dust spark = Dust.NewDustPerfect(piece.Center, DustID.TintableDustLighted, Main.rand.NextVector2Circular(6f, 8f), 10, new Color(255, 150, 160), Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 10; i++)
            {
                ShellPiece piece = pieces[i * pieces.Count / 10];
                Dust haze = Dust.NewDustPerfect(piece.Center, DustID.Smoke, Main.rand.NextVector2Circular(1f, 1.5f), 150, new Color(45, 15, 30), Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = 1.4f;
            }
        }

        public override void OnKill(int timeLeft)
        {
            EmitShellBurst();
        }
    }
}
