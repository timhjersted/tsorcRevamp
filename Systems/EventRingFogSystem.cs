using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace tsorcRevamp.Systems
{
    /// <summary>
    /// Swirling fog (Effects/EventRingFog.fx) over every visible circular scripted-event ring, tinted by the ring's dust.
    /// tsorcScriptedEvents.DrawCircularEvent runs from update code and reports each ring here every tick it is shown;
    /// this system fades each ring's fog in while it keeps being reported and out once it stops (event triggered, player
    /// walked away).
    ///
    /// Layering: drawn right after vanilla's solid tiles (On_Main.DoDraw_Tiles_Solid), so it covers walls, non-solid
    /// tiles and actuated (inactive) tiles, and sits under players and the NPCs drawn over tiles. Actuated and active
    /// tiles share one render target, so no draw slot separates them: instead each ring keeps a one-texel-per-tile mask
    /// (rebuilt every MaskRefreshTicks) and the shader cuts the fog out of active solid tiles.
    /// Client-only: nothing here runs on a dedicated server.
    /// </summary>
    public class EventRingFogSystem : ModSystem
    {
        private const float ActiveOpacity = 0.55f;
        private const float QueuedOpacity = 0.16f;
        private const float QueuedPulseOpacity = 0.22f;
        private const float FadeInPerTick = 1f / 25f;
        private const float FadeOutPerTick = 1f / 40f;
        // World pixels per block. Rings are usually ~1200px across and the fog is soft, so 2px blocks are invisible.
        private const float PixelBlockSize = 6f;
        private const float OuterSpinPerTick = 0.0035f;
        private const float InnerSpinPerTick = -0.0055f;
        private const float DriftPerTick = 0.0007f;

        // The fog's soft edge sits this far out relative to the ring's radius (1.15 = 15% past the ring line).
        private const float FogReach = 1.15f;
        // Where the shader's feather is centred, in quad space (its 0.93 band; fully clear by 0.97).
        private const float ShaderEdge = 0.93f;
        private const int MaskRefreshTicks = 30;
        private const int MaxMaskTiles = 2048;

        private class FogRing
        {
            public Vector2 Center;
            public float PixelRadius;
            public int DustType;
            public bool Queued;
            public uint LastReportedTick;
            public float Fade;
            public Vector3 Seeds;

            public Texture2D Mask;
            public Rectangle MaskTiles;
            public uint MaskBuiltTick;
        }

        // Keyed by centrepoint, the same identity tsorcScriptedEvents uses to de-duplicate network events.
        private static readonly Dictionary<Vector2, FogRing> Rings = new Dictionary<Vector2, FogRing>();
        private static readonly List<Vector2> ExpiredRings = new List<Vector2>();
        private static readonly Dictionary<int, Color> DustColorCache = new Dictionary<int, Color>();

        private static float outerSpin;
        private static float innerSpin;
        private static float drift;

        private static Asset<Effect> fogEffect;
        private static Asset<Texture2D> primaryNoise;
        private static Asset<Texture2D> detailNoise;
        private static SpriteBatch fogBatch;

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            On_Main.DoDraw_Tiles_Solid += DrawFogOverTiles;
        }

        public override void Unload()
        {
            List<Texture2D> masks = new List<Texture2D>();
            foreach (FogRing ring in Rings.Values)
            {
                if (ring.Mask != null)
                {
                    masks.Add(ring.Mask);
                }
            }

            Rings.Clear();
            DustColorCache.Clear();
            fogEffect = null;
            primaryNoise = null;
            detailNoise = null;

            SpriteBatch batch = fogBatch;
            fogBatch = null;
            Main.QueueMainThreadAction(() =>
            {
                batch?.Dispose();
                foreach (Texture2D mask in masks)
                {
                    mask.Dispose();
                }
            });
        }

        public override void OnWorldUnload()
        {
            foreach (FogRing ring in Rings.Values)
            {
                ring.Mask?.Dispose();
            }
            Rings.Clear();
        }

        /// <summary>Called by tsorcScriptedEvents.DrawCircularEvent each tick a ring is visible. `radius` is in squared pixels, as events store it.</summary>
        public static void ReportRing(Vector2 centerpoint, float radius, int dustType, bool queued)
        {
            if (Main.dedServ)
            {
                return;
            }

            if (!Rings.TryGetValue(centerpoint, out FogRing ring))
            {
                ring = new FogRing
                {
                    Center = centerpoint,
                    Seeds = SeedsFor(centerpoint),
                };
                Rings[centerpoint] = ring;
            }

            ring.PixelRadius = (float)Math.Sqrt(radius);
            ring.DustType = dustType;
            ring.Queued = queued;
            ring.LastReportedTick = Main.GameUpdateCount;
        }

        public override void PostUpdateEverything()
        {
            if (Main.dedServ)
            {
                return;
            }

            outerSpin = MathHelper.WrapAngle(outerSpin + OuterSpinPerTick);
            innerSpin = MathHelper.WrapAngle(innerSpin + InnerSpinPerTick);
            drift = (drift + DriftPerTick) % 1f;

            ExpiredRings.Clear();
            foreach (KeyValuePair<Vector2, FogRing> pair in Rings)
            {
                FogRing ring = pair.Value;

                // Reported this tick or last (update order between this system and the event loop is not guaranteed).
                bool reported = Main.GameUpdateCount - ring.LastReportedTick <= 1;
                if (reported)
                {
                    ring.Fade = Math.Min(1f, ring.Fade + FadeInPerTick);
                }
                else
                {
                    ring.Fade -= FadeOutPerTick;
                    if (ring.Fade <= 0f)
                    {
                        ExpiredRings.Add(pair.Key);
                    }
                }
            }

            foreach (Vector2 key in ExpiredRings)
            {
                Rings[key].Mask?.Dispose();
                Rings.Remove(key);
            }
        }

        // Vanilla's DoDraw_Tiles_Solid begins and ends its own sprite batches, so Main.spriteBatch is closed here.
        private static void DrawFogOverTiles(On_Main.orig_DoDraw_Tiles_Solid orig, Main self)
        {
            orig(self);

            if (Rings.Count == 0 || Main.gameMenu)
            {
                return;
            }

            try
            {
                DrawFog();
            }
            catch (Exception e)
            {
                // A broken effect should cost the fog, never the frame.
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("EventRingFog draw failed: " + e.Message);
                foreach (FogRing ring in Rings.Values)
                {
                    ring.Mask?.Dispose();
                }
                Rings.Clear();
            }
        }

        private static void DrawFog()
        {
            fogEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/EventRingFog", AssetRequestMode.ImmediateLoad);
            primaryNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/T_CloudNoise_Tiled", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/T_PerlinNoise_Tiled", AssetRequestMode.ImmediateLoad);

            Effect effect = fogEffect.Value;
            Texture2D primary = primaryNoise.Value;
            GraphicsDevice device = Main.instance.GraphicsDevice;
            fogBatch ??= new SpriteBatch(device);

            Rectangle screen = new Rectangle((int)Main.screenPosition.X, (int)Main.screenPosition.Y, Main.screenWidth, Main.screenHeight);

            Texture previousTexture1 = device.Textures[1];
            SamplerState previousSampler1 = device.SamplerStates[1];
            Texture previousTexture2 = device.Textures[2];
            SamplerState previousSampler2 = device.SamplerStates[2];
            bool begun = false;

            try
            {
                foreach (FogRing ring in Rings.Values)
                {
                    float opacity = RingOpacity(ring);
                    float quadRadius = ring.PixelRadius * FogReach / ShaderEdge;
                    if (opacity <= 0.005f || quadRadius < 8f)
                    {
                        continue;
                    }

                    int reach = (int)Math.Ceiling(quadRadius);
                    Rectangle bounds = new Rectangle((int)ring.Center.X - reach, (int)ring.Center.Y - reach, reach * 2, reach * 2);
                    if (!bounds.Intersects(screen))
                    {
                        continue;
                    }

                    UpdateMask(ring, quadRadius, device);
                    if (ring.Mask == null)
                    {
                        continue;
                    }

                    if (!begun)
                    {
                        fogBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearWrap, DepthStencilState.None,
                            RasterizerState.CullNone, effect, Main.GameViewMatrix.TransformationMatrix);
                        device.Textures[1] = detailNoise.Value;
                        device.SamplerStates[1] = SamplerState.LinearWrap;
                        device.SamplerStates[2] = SamplerState.PointClamp;
                        begun = true;
                    }

                    device.Textures[2] = ring.Mask;
                    SetParameters(effect, ring, opacity, quadRadius);
                    effect.CurrentTechnique.Passes[0].Apply();

                    Vector2 scale = new Vector2(quadRadius * 2f) / primary.Size();
                    fogBatch.Draw(primary, ring.Center - Main.screenPosition, null, Color.White, 0f, primary.Size() * 0.5f, scale, SpriteEffects.None, 0f);
                }
            }
            finally
            {
                if (begun)
                {
                    fogBatch.End();
                }

                device.Textures[1] = previousTexture1;
                device.SamplerStates[1] = previousSampler1;
                device.Textures[2] = previousTexture2;
                device.SamplerStates[2] = previousSampler2;
            }
        }

        /// <summary>
        /// (Re)builds the ring's tile mask: one texel per tile under the fog quad, 0 where an active, unactuated solid
        /// tile sits (platforms count as open) and 255 elsewhere. Rebuilt every MaskRefreshTicks so mined or placed
        /// blocks catch up within half a second.
        /// </summary>
        private static void UpdateMask(FogRing ring, float quadRadius, GraphicsDevice device)
        {
            int left = (int)Math.Floor((ring.Center.X - quadRadius) / 16f);
            int top = (int)Math.Floor((ring.Center.Y - quadRadius) / 16f);
            int right = (int)Math.Ceiling((ring.Center.X + quadRadius) / 16f);
            int bottom = (int)Math.Ceiling((ring.Center.Y + quadRadius) / 16f);
            Rectangle tiles = new Rectangle(left, top, Math.Clamp(right - left, 1, MaxMaskTiles), Math.Clamp(bottom - top, 1, MaxMaskTiles));

            bool sameArea = ring.Mask != null && ring.MaskTiles == tiles;
            if (sameArea && Main.GameUpdateCount - ring.MaskBuiltTick < MaskRefreshTicks)
            {
                return;
            }

            if (!sameArea)
            {
                ring.Mask?.Dispose();
                ring.Mask = new Texture2D(device, tiles.Width, tiles.Height, false, SurfaceFormat.Color);
                ring.MaskTiles = tiles;
            }

            Color[] texels = new Color[tiles.Width * tiles.Height];
            for (int y = 0; y < tiles.Height; y++)
            {
                int tileY = tiles.Y + y;
                for (int x = 0; x < tiles.Width; x++)
                {
                    int tileX = tiles.X + x;
                    bool solid = false;
                    if (WorldGen.InWorld(tileX, tileY))
                    {
                        Tile tile = Main.tile[tileX, tileY];
                        solid = tile.HasUnactuatedTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType];
                    }
                    texels[y * tiles.Width + x] = solid ? Color.Black : Color.White;
                }
            }

            ring.Mask.SetData(texels);
            ring.MaskBuiltTick = Main.GameUpdateCount;
        }

        private static float RingOpacity(FogRing ring)
        {
            float opacity = ActiveOpacity;
            if (ring.Queued)
            {
                // Mirrors the queued ring's old dust: a thin trickle with a burst every 60 ticks.
                float sincePulse = (Main.GameUpdateCount % 60) / 60f;
                float pulse = 1f - sincePulse;
                opacity = QueuedOpacity + QueuedPulseOpacity * pulse * pulse * pulse;
            }

            float fade = ring.Fade;
            return opacity * fade * (2f - fade);
        }

        private static void SetParameters(Effect effect, FogRing ring, float opacity, float quadRadius)
        {
            Color dustColor = ring.DustType == DustID.RainbowTorch ? Main.DiscoColor : GetDustColor(ring.DustType);
            Vector3 fog = dustColor.ToVector3();
            Vector3 glow = Vector3.Lerp(fog, Vector3.One, 0.4f);
            float diameter = quadRadius * 2f;

            effect.CurrentTechnique = effect.Techniques["EventRingFog"];
            effect.Parameters["FogColor"]?.SetValue(fog);
            effect.Parameters["GlowColor"]?.SetValue(glow);
            effect.Parameters["Opacity"]?.SetValue(opacity);

            float outer = outerSpin + ring.Seeds.X * MathHelper.TwoPi;
            float inner = innerSpin + ring.Seeds.Y * MathHelper.TwoPi;
            effect.Parameters["Spin"]?.SetValue(new Vector4((float)Math.Cos(outer), (float)Math.Sin(outer), (float)Math.Cos(inner), (float)Math.Sin(inner)));

            // ~1 noise texture across every 900px of ring, so a big ring is not a visible lattice of repeats.
            float bodyScale = MathHelper.Clamp(diameter / 900f, 0.3f, 2.5f);
            effect.Parameters["Extra"]?.SetValue(new Vector4(bodyScale, ring.Seeds.X, (ring.Seeds.Z + drift) % 1f, ring.Seeds.Y));

            effect.Parameters["PixelGrid"]?.SetValue(UsefulFunctions.PixelGrid(new Vector2(diameter), PixelBlockSize));

            // Quad coords (0..1 across the diameter) -> mask uv (0..1 across the mask's tile rectangle).
            Vector2 maskOrigin = new Vector2(ring.MaskTiles.X, ring.MaskTiles.Y) * 16f;
            Vector2 maskSize = new Vector2(ring.MaskTiles.Width, ring.MaskTiles.Height) * 16f;
            Vector2 quadTopLeft = ring.Center - new Vector2(quadRadius);
            Vector2 offset = (quadTopLeft - maskOrigin) / maskSize;
            effect.Parameters["MaskMap"]?.SetValue(new Vector4(diameter / maskSize.X, diameter / maskSize.Y, offset.X, offset.Y));
        }

        private static Vector3 SeedsFor(Vector2 centerpoint)
        {
            int hash = centerpoint.GetHashCode();
            float a = ((hash & 0x3FF) / 1023f);
            float b = (((hash >> 10) & 0x3FF) / 1023f);
            float c = (((hash >> 20) & 0x3FF) / 1023f);
            return new Vector3(a, b, c);
        }

        /// <summary>
        /// The dust's own sprite colour: the alpha-weighted average of its frames, read once per type and cached.
        /// Textures load premultiplied, so sum(rgb) / sum(a) is the straight colour.
        /// </summary>
        private static Color GetDustColor(int dustType)
        {
            if (DustColorCache.TryGetValue(dustType, out Color cached))
            {
                return cached;
            }

            Color result = Color.Gray;
            try
            {
                Texture2D texture;
                Rectangle area;
                if (dustType < DustID.Count)
                {
                    texture = TextureAssets.Dust.Value;
                    // Vanilla sheet: 100 types per row, each 10px wide; 3 variants of 8x8 stacked in a 30px-tall cell.
                    area = new Rectangle(dustType % 100 * 10, dustType / 100 * 30, 8, 28);
                }
                else
                {
                    texture = DustLoader.GetDust(dustType)?.Texture2D?.Value;
                    area = texture == null ? Rectangle.Empty : texture.Bounds;
                }

                if (texture != null)
                {
                    area = Rectangle.Intersect(area, texture.Bounds);
                    if (area.Width > 0 && area.Height > 0)
                    {
                        Color[] pixels = new Color[area.Width * area.Height];
                        texture.GetData(0, area, pixels, 0, pixels.Length);

                        Vector3 sum = Vector3.Zero;
                        float alpha = 0f;
                        foreach (Color pixel in pixels)
                        {
                            sum += pixel.ToVector3();
                            alpha += pixel.A / 255f;
                        }

                        if (alpha > 0.5f)
                        {
                            Vector3 average = sum / alpha;

                            // Nudge saturation up a touch: averaging a shaded sprite greys it out.
                            float grey = (average.X + average.Y + average.Z) / 3f;
                            average = Vector3.Clamp(Vector3.Lerp(new Vector3(grey), average, 1.3f), Vector3.Zero, Vector3.One);
                            result = new Color(average);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn($"EventRingFog: could not read dust {dustType}'s colour: {e.Message}");
            }

            DustColorCache[dustType] = result;
            return result;
        }
    }
}
