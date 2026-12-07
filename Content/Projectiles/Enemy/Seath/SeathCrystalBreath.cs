using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath;

namespace tsorcRevamp.Content.Projectiles.Enemy.Seath
{
    /// <summary>
    /// Single synced controller for Seath's Crystalline Breath. Every machine (server included) advances local
    /// puff structs emitted one per tick along the synced sweep angle; Colliding tests those exact puffs so
    /// the hit area bends with the visible stream without flooding multiplayer with per-tick projectile spawns.
    /// </summary>
    public class SeathCrystalBreath : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        // Flip to true to overlay a faint IceGigasFrostBreath mist pass underneath the snow dust for comparison.
        public const bool EnableFaintMistLayer = false;

        public const int EmitDurationTicks = 130;
        public const int PuffLifetimeTicks = 90;
        private const int PuffAccelTicks = 65;
        private const int FadeOutTicks = 15;
        private const int MaxPuffs = 100;
        private const float PuffStartSpeed = 7.0f;
        private const float PuffAccelPerTick = 0.085f;
        private const float PuffTailDrag = 0.985f;
        private const float PuffHitRadius = 24f;

        private struct BreathPuff
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public int Age;
            public bool Active;
        }

        private readonly BreathPuff[] puffs = new BreathPuff[MaxPuffs];
        private int nextPuffSlot;
        private static uint lastFrostTick;
        private static Asset<Effect> mistEffect;
        private static Asset<Texture2D> mistNoise;
        private static Asset<Texture2D> detailNoise;

        public override void SetStaticDefaults()
        {
            // Keep PreDraw active even when the mouth drifts near the edge of the screen while puffs still trail inside.
            ProjectileID.Sets.DrawScreenCheckFluff[Type] = 2200;
        }

        public override void SetDefaults()
        {
            // Broadphase spans the extended ~1500-1900px stream radius around the mouth; Colliding narrows hits to active puffs.
            Projectile.width = 4000;
            Projectile.height = 4000;
            Projectile.timeLeft = EmitDurationTicks + PuffLifetimeTicks + 4;
            Projectile.hostile = true;
            Projectile.penetrate = -1;
            Projectile.ignoreWater = true;
            Projectile.tileCollide = false;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.coldDamage = true;
        }

        public override void DrawBehind(int index, List<int> behindNPCsAndTiles, List<int> behindNPCs, List<int> behindProjectiles, List<int> overPlayers, List<int> overWiresUI)
        {
            behindNPCs.Add(index);
        }

        public override void AI()
        {
            Projectile.velocity = Vector2.Zero;
            int emitAge = (int)Projectile.localAI[0];
            Projectile.localAI[0] += 1f;

            int headIndex = (int)Projectile.ai[0];
            bool emitting = false;

            if (emitAge < EmitDurationTicks && headIndex >= 0 && headIndex < Main.maxNPCs)
            {
                NPC headNPC = Main.npc[headIndex];

                if (headNPC.active && headNPC.ModNPC is SeathTheScalelessHead seathHead && seathHead.IsBreathing)
                {
                    emitting = true;
                    Vector2 mouthPosition = seathHead.GetMouthPosition();
                    Projectile.Center = mouthPosition;

                    float sweepAngle = seathHead.BreathSweepAngle;
                    Projectile.ai[1] = sweepAngle;

                    Vector2 forward = sweepAngle.ToRotationVector2();
                    Vector2 sideways = new Vector2(-forward.Y, forward.X);
                    // Deterministic sideways ripple keeps puff trajectories identical on server and clients.
                    float lateralJitter = MathF.Sin(emitAge * 1.73f) * 0.75f;
                    // Inherit forward boss speed so flying forward never causes Seath's head to overtake his own breath stream.
                    float headForwardSpeed = Math.Max(0f, Vector2.Dot(headNPC.velocity, forward));

                    puffs[nextPuffSlot] = new BreathPuff
                    {
                        Position = mouthPosition,
                        Velocity = forward * (PuffStartSpeed + headForwardSpeed) + sideways * lateralJitter,
                        Age = 0,
                        Active = true
                    };

                    nextPuffSlot = (nextPuffSlot + 1) % MaxPuffs;

                    if (!Main.dedServ && emitAge % 4 == 0)
                    {
                        SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.45f, Pitch = -0.6f }, mouthPosition);
                    }
                }
            }

            bool anyPuffActive = false;

            for (int i = 0; i < MaxPuffs; i++)
            {
                if (!puffs[i].Active)
                {
                    continue;
                }

                puffs[i].Position += puffs[i].Velocity;

                // Accelerate gently from 7 px/t -> ~12.5 px/t over 65t then ease under drag over the final 25t so the
                // breath extends steadily over 90 ticks to a ~900px max reach (25% shorter and 50% slower to reach max).
                if (puffs[i].Age < PuffAccelTicks)
                {
                    Vector2 puffDir = puffs[i].Velocity.SafeNormalize(Vector2.UnitX);
                    puffs[i].Velocity += puffDir * PuffAccelPerTick;
                }
                else
                {
                    puffs[i].Velocity *= PuffTailDrag;
                }

                puffs[i].Age++;

                // Stop individual puffs against solid walls so the stream splashes on ceilings instead of clipping through.
                if (Collision.SolidCollision(puffs[i].Position - new Vector2(6f, 6f), 12, 12))
                {
                    puffs[i].Velocity *= 0.2f;
                    int splashMinAge = PuffLifetimeTicks - 10;

                    if (puffs[i].Age < splashMinAge)
                    {
                        puffs[i].Age = splashMinAge;
                    }
                }

                if (puffs[i].Age >= PuffLifetimeTicks)
                {
                    puffs[i].Active = false;
                    continue;
                }

                anyPuffActive = true;

                if (Main.dedServ)
                {
                    continue;
                }

                if (i % 6 == 0 && puffs[i].Age > 6)
                {
                    float lightFade = MathHelper.Clamp((PuffLifetimeTicks - puffs[i].Age) / (float)FadeOutTicks, 0f, 1f);
                    Lighting.AddLight(puffs[i].Position, 0.25f * lightFade, 0.45f * lightFade, 0.7f * lightFade);
                }

                // Keep the original FrozenDragonsBreath snow-flake look without 50% throttle gaps, tighten the
                // max floating flake multiplier so pixels stay crisp, and seed subtle crystalline core glints.
                if (puffs[i].Age > 3)
                {
                    float scaleFactor = 1f;

                    if (puffs[i].Age == 4)
                    {
                        scaleFactor = 0.35f;
                    }
                    else if (puffs[i].Age == 5)
                    {
                        scaleFactor = 0.55f;
                    }
                    else if (puffs[i].Age == 6)
                    {
                        scaleFactor = 0.78f;
                    }

                    int remainingTicks = PuffLifetimeTicks - puffs[i].Age;

                    if (remainingTicks < FadeOutTicks)
                    {
                        scaleFactor *= remainingTicks / (float)FadeOutTicks;
                    }

                    Dust snowDust = Dust.NewDustDirect(
                        puffs[i].Position - new Vector2(3f, 3f),
                        6,
                        6,
                        DustID.Snow,
                        puffs[i].Velocity.X * 0.2f,
                        puffs[i].Velocity.Y * 0.2f,
                        100,
                        default,
                        1f);

                    if (!Main.rand.NextBool(3) || Main.rand.NextBool(3))
                    {
                        snowDust.noGravity = true;
                        snowDust.scale *= 1.45f;
                        snowDust.velocity *= 2f;
                    }

                    snowDust.scale *= 1.5f * scaleFactor;
                    snowDust.velocity *= 1.2f;

                    if (i % 3 == 0)
                    {
                        int glintType = puffs[i].Age % 2 == 0 ? DustID.IceTorch : DustID.AncientLight;
                        float glintScale = Main.rand.NextFloat(0.55f, 0.88f) * MathHelper.Clamp(scaleFactor, 0.35f, 1f);
                        Dust coreGlint = Dust.NewDustPerfect(
                            puffs[i].Position + Main.rand.NextVector2Circular(8f, 8f),
                            glintType,
                            puffs[i].Velocity * 0.25f,
                            20,
                            default,
                            glintScale);
                        coreGlint.noGravity = true;
                    }
                }
            }

            // Build 1 Frost per tick while the local player stands inside the active puffs, matching FrozenDragonsBreath.
            if (!Main.dedServ)
            {
                Player localPlayer = Main.LocalPlayer;

                if (localPlayer.active && !localPlayer.dead && lastFrostTick != Main.GameUpdateCount)
                {
                    if (IntersectsAnyActivePuff(localPlayer.Hitbox))
                    {
                        lastFrostTick = Main.GameUpdateCount;
                        FrostBuildup.Apply(localPlayer, FrozenDragonsBreath.FrostBuildupPerTick);
                    }
                }
            }

            if (!emitting && !anyPuffActive && emitAge > 2)
            {
                Projectile.Kill();
            }
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            return IntersectsAnyActivePuff(targetHitbox);
        }

        private bool IntersectsAnyActivePuff(Rectangle targetHitbox)
        {
            float radiusSquared = PuffHitRadius * PuffHitRadius;

            for (int i = 0; i < MaxPuffs; i++)
            {
                if (!puffs[i].Active)
                {
                    continue;
                }

                if (puffs[i].Age < 3 || puffs[i].Age > PuffLifetimeTicks - 6)
                {
                    continue;
                }

                Vector2 puffPosition = puffs[i].Position;
                float closestX = MathHelper.Clamp(puffPosition.X, targetHitbox.Left, targetHitbox.Right);
                float closestY = MathHelper.Clamp(puffPosition.Y, targetHitbox.Top, targetHitbox.Bottom);
                float deltaX = puffPosition.X - closestX;
                float deltaY = puffPosition.Y - closestY;

                if (deltaX * deltaX + deltaY * deltaY <= radiusSquared)
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Chilled, 90, false);
            target.AddBuff(BuffID.Slow, 60, false);
            target.AddBuff(BuffID.Frostburn, 90, false);
        }

        public override bool PreDraw(ref Color lightColor)
        {
#pragma warning disable CS0162
            if (!EnableFaintMistLayer)
            {
                return false;
            }

            mistEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/IceGigasFrostBreath", AssetRequestMode.ImmediateLoad);
            mistNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_07-512x512", AssetRequestMode.ImmediateLoad);

            Effect effect = mistEffect.Value;
            effect.CurrentTechnique = effect.Techniques["IceGigasFrostBreath"];
            GraphicsDevice device = Main.instance.GraphicsDevice;
            Texture oldTexture = device.Textures[1];
            SamplerState oldSampler = device.SamplerStates[1];

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(
                SpriteSortMode.Immediate,
                BlendState.AlphaBlend,
                SamplerState.LinearWrap,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Main.GameViewMatrix.TransformationMatrix);

            try
            {
                device.Textures[1] = detailNoise.Value;
                device.SamplerStates[1] = SamplerState.LinearWrap;
                effect.Parameters["OuterColor"].SetValue(new Color(18, 40, 68).ToVector3());
                effect.Parameters["MiddleColor"].SetValue(new Color(88, 168, 226).ToVector3());
                effect.Parameters["CoreColor"].SetValue(new Color(205, 236, 250).ToVector3());
                effect.Parameters["CoreMix"].SetValue(0.72f);
                effect.Parameters["BodyAlphaGain"].SetValue(1f);
                effect.Parameters["EmissiveGain"].SetValue(0.025f);
                effect.Parameters["Time"].SetValue(Main.GlobalTimeWrappedHourly);

                Vector2 noiseSize = mistNoise.Value.Size();
                Vector2 noiseOrigin = noiseSize * 0.5f;

                for (int i = 0; i < MaxPuffs; i++)
                {
                    if (!puffs[i].Active || puffs[i].Age < 4)
                    {
                        continue;
                    }

                    int remaining = PuffLifetimeTicks - puffs[i].Age;
                    float fadeIn = MathHelper.Clamp((puffs[i].Age - 3) / 8f, 0f, 1f);
                    float fadeOut = MathHelper.Clamp(remaining / (float)FadeOutTicks, 0f, 1f);
                    float fade = Math.Min(fadeIn, fadeOut);
                    float ageFraction = puffs[i].Age / (float)PuffLifetimeTicks;
                    Vector2 size = new Vector2(54f, 60f) * (0.75f + ageFraction * 0.55f);
                    Vector2 blocks = size * 0.5f;
                    float rotation = Projectile.ai[1];

                    if (puffs[i].Velocity.LengthSquared() > 0.01f)
                    {
                        rotation = puffs[i].Velocity.ToRotation();
                    }

                    effect.Parameters["Progress"].SetValue(fade);
                    effect.Parameters["AlphaScale"].SetValue(fade * 0.16f);
                    effect.Parameters["PixelGrid"].SetValue(new Vector4(blocks.X, blocks.Y, 1f / blocks.X, 1f / blocks.Y));
                    effect.CurrentTechnique.Passes[0].Apply();

                    Main.EntitySpriteDraw(
                        mistNoise.Value,
                        puffs[i].Position - Main.screenPosition,
                        null,
                        Color.White,
                        rotation,
                        noiseOrigin,
                        size / noiseSize,
                        SpriteEffects.None,
                        0f);
                }
            }
            finally
            {
                device.Textures[1] = oldTexture;
                device.SamplerStates[1] = oldSampler;
                Main.spriteBatch.End();
                Main.spriteBatch.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    Main.DefaultSamplerState,
                    DepthStencilState.None,
                    Main.Rasterizer,
                    null,
                    Main.GameViewMatrix.TransformationMatrix);
            }

            return false;
#pragma warning restore CS0162
        }
    }
}
