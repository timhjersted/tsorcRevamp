// ═══════════════════════════════════════════════════════════════════════════════
//  VOID LAVA  —  Liquids/VoidLava.cs
//
//  Any connected body of lava in or near snow/ice becomes "Void": purple,
//  purple-lit, 4x damage, and it ignores lava immunity and liquid walking.
//  Evaluation and rendering are per-pool (flood-filled and cached, like
//  BlightWater), so an entire Void Lava body stays purple from any distance
//  and player position without flipping at biome boundaries, and can coexist
//  on screen with ordinary orange lava.
//
//    1.  VoidLavaCondition  — single place to change WHICH lava pools count as Void
//    2.  VoidLavaSystem     — per-tile purple textures, light, waterfalls, map, drips
//    3.  VoidLavaBubbleDust — purple lava bubble dust spawned from Void pools
//    4.  VoidLavaDripGore   — purple ceiling lava drips spawned below Void pools
//    5.  VoidLavaPlayer     — strips lava immunity / water walking, 4x damage, death text
//    6.  VoidLavaMapTile    — never-placed tile that only supplies the "Void" map colour
// ═══════════════════════════════════════════════════════════════════════════════

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using ReLogic.Content;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Drawing;
using Terraria.GameContent.Liquid;
using Terraria.Graphics;
using Terraria.Graphics.Light;
using Terraria.ID;
using Terraria.Localization;
using Terraria.Map;
using Terraria.ModLoader;

namespace tsorcRevamp.Liquids
{
    // ──────────────────────────────────────────────────────────────────────────
    //  1. VOID CONDITION (PER CONNECTED LAVA BODY)
    //     Flood-fills each connected body of lava (walking through closed doors
    //     like BlightWater) and caches the result in a thread-safe dictionary
    //     so TileLightScanner worker threads and main-thread draw hooks read
    //     consistent results with zero lock contention.
    // ──────────────────────────────────────────────────────────────────────────
    internal static class VoidLavaCondition
    {
        // Refresh pool cache every 2s so mining/pouring updates quickly without refilling huge lakes every frame.
        private const ulong CacheTicks = 120;

        // Nearby snow/ice scan box around sampled pool tiles: reaches past brick/dungeon room walls inside the
        // snow biome without bleeding into distant non-snow caverns. Stride 2 keeps huge underworld lakes cheap.
        private const int NearbySnowRadiusX = 20;
        private const int NearbySnowRadiusY = 16;
        private const int NearbySnowStride = 2;
        private const int NearbySnowMinSamples = 8;
        private const int PoolSampleSpacing = 10;

        // Swapped atomically on cache expiry from the main thread; lighting worker threads always read a valid map.
        private static volatile ConcurrentDictionary<int, bool> poolResults = new();
        private static ulong cacheStartTick = ulong.MaxValue;

        internal static void ClearCache()
        {
            poolResults = new ConcurrentDictionary<int, bool>();
            cacheStartTick = ulong.MaxValue;
        }

        // Called once per tick on the main thread (server and client) so lighting workers never race a clear.
        internal static void TickCache()
        {
            ulong now = (ulong)Main.GameUpdateCount;

            if (cacheStartTick == ulong.MaxValue || now - cacheStartTick >= CacheTicks)
            {
                poolResults = new ConcurrentDictionary<int, bool>();
                cacheStartTick = now;
            }
        }

        internal static bool IsVoidLava(int x, int y)
        {
            if (!WorldGen.InWorld(x, y))
            {
                return false;
            }

            Tile startTile = Main.tile[x, y];

            if (startTile.LiquidAmount == 0 || startTile.LiquidType != LiquidID.Lava)
            {
                return false;
            }

            ConcurrentDictionary<int, bool> cache = poolResults;
            int startIndex = x + y * Main.maxTilesX;

            if (cache.TryGetValue(startIndex, out bool cachedResult))
            {
                return cachedResult;
            }

            bool adventureMode = ModContent.GetInstance<tsorcRevampConfig>().AdventureMode;
            Queue<int> queue = new();
            HashSet<int> component = new();
            queue.Enqueue(startIndex);
            component.Add(startIndex);
            bool isVoid = false;

            while (queue.Count > 0)
            {
                int index = queue.Dequeue();
                int tileX = index % Main.maxTilesX;
                int tileY = index / Main.maxTilesX;
                Tile tile = Main.tile[tileX, tileY];
                bool isLavaTile = tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava;

                if (!isVoid && isLavaTile)
                {
                    // Mirrors the three Adventure Mode Snow biome rectangles in tsorcRevampPlayerUpdateLoops.cs.
                    bool inAdventureSnow = adventureMode && (InMappedRect(tileX, tileY, 3330, 3580, 120, 350)
                        || InMappedRect(tileX, tileY, 6850, 8360, 50, 540)
                        || InMappedRect(tileX, tileY, 7430, 8360, 540, 840));
                    bool touchesSnow = HasSnowTileAt(tileX - 1, tileY)
                        || HasSnowTileAt(tileX + 1, tileY)
                        || HasSnowTileAt(tileX, tileY - 1)
                        || HasSnowTileAt(tileX, tileY + 1);

                    if (IsSnowWall(tile.WallType) || inAdventureSnow || touchesSnow)
                    {
                        isVoid = true;
                    }
                    else
                    {
                        // Sample the start tile, surface tiles every PoolSampleSpacing columns, and a 10x10 interior grid
                        // so even 1-tile-deep pools at arbitrary Y coordinates still scan their surroundings.
                        bool isStart = tileX == x && tileY == y;
                        bool hasLavaAbove = WorldGen.InWorld(tileX, tileY - 1)
                            && Main.tile[tileX, tileY - 1].LiquidAmount > 0
                            && Main.tile[tileX, tileY - 1].LiquidType == LiquidID.Lava;
                        bool onSampleGrid = tileX % PoolSampleSpacing == 0 && (tileY % PoolSampleSpacing == 0 || !hasLavaAbove);

                        if ((isStart || onSampleGrid) && HasNearbySnowBiome(tileX, tileY))
                        {
                            isVoid = true;
                        }
                    }
                }

                AddConnected(tileX - 1, tileY, queue, component);
                AddConnected(tileX + 1, tileY, queue, component);
                AddConnected(tileX, tileY - 1, queue, component);
                AddConnected(tileX, tileY + 1, queue, component);
            }

            foreach (int index in component)
            {
                cache[index] = isVoid;
            }

            return isVoid;
        }

        // True when (x, y) or any of its 4 cardinal neighbours belongs to a Void Lava pool.
        // Used for partial liquid drawn behind adjacent slopes/blocks and lava bubbles rising out of a pool.
        internal static bool IsVoidLavaOrAdjacent(int x, int y)
        {
            if (IsVoidLava(x, y))
            {
                return true;
            }

            if (IsVoidLava(x, y + 1))
            {
                return true;
            }

            if (IsVoidLava(x, y - 1))
            {
                return true;
            }

            if (IsVoidLava(x - 1, y))
            {
                return true;
            }

            return IsVoidLava(x + 1, y);
        }

        // Vanilla lavafalls spill over a half-brick or ledge at (x, y) from lava at, above, or beside that tile.
        internal static bool IsVoidStreamSource(int x, int y)
        {
            if (IsVoidLava(x, y))
            {
                return true;
            }

            if (IsVoidLava(x, y - 1))
            {
                return true;
            }

            if (IsVoidLava(x - 1, y))
            {
                return true;
            }

            return IsVoidLava(x + 1, y);
        }

        // Ceiling lava drips spawn directly below a solid ceiling tile that has lava 1-2 tiles above it.
        internal static bool IsVoidDripOrigin(int x, int y)
        {
            if (IsVoidLava(x, y))
            {
                return true;
            }

            if (IsVoidLava(x, y - 1))
            {
                return true;
            }

            return IsVoidLava(x, y - 2);
        }

        // Exact lava contact check matching vanilla's bottom-up liquid fill height.
        internal static bool TouchesVoidLava(Player player)
        {
            if (!player.active || player.dead)
            {
                return false;
            }

            Rectangle hitbox = player.Hitbox;
            int left = Math.Max(0, hitbox.Left / 16);
            int right = Math.Min(Main.maxTilesX - 1, (hitbox.Right - 1) / 16);
            int top = Math.Max(0, hitbox.Top / 16);
            int bottom = Math.Min(Main.maxTilesY - 1, (hitbox.Bottom - 1) / 16);

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    Tile tile = Main.tile[x, y];

                    if (tile.LiquidAmount == 0 || tile.LiquidType != LiquidID.Lava)
                    {
                        continue;
                    }

                    // Liquid fills a tile from the bottom up; LiquidAmount 255 = full 16px.
                    float liquidTop = (y + 1) * 16f - tile.LiquidAmount / 255f * 16f;

                    if (hitbox.Bottom > liquidTop && IsVoidLava(x, y))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Checks hitbox plus extraBottomTiles underneath the player's feet so liquid-walking boots (Lava Waders,
        // Water Walking) are stripped before vanilla lets the player stand on top of a Void Lava surface.
        internal static bool IsPlayerNearVoidLava(Player player, int extraBottomTiles)
        {
            if (!player.active || player.dead)
            {
                return false;
            }

            Rectangle hitbox = player.Hitbox;
            int left = Math.Max(0, hitbox.Left / 16);
            int right = Math.Min(Main.maxTilesX - 1, (hitbox.Right - 1) / 16);
            int top = Math.Max(0, hitbox.Top / 16);
            int bottom = Math.Min(Main.maxTilesY - 1, (hitbox.Bottom - 1) / 16 + extraBottomTiles);

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    if (IsVoidLava(x, y))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsSnowTile(ushort tileType)
        {
            return TileID.Sets.SnowBiome[tileType] > 0
                || tileType == TileID.IceBrick
                || tileType == TileID.Slush;
        }

        private static bool IsSnowWall(ushort wallType)
        {
            if (wallType == WallID.None)
            {
                return false;
            }

            return WallID.Sets.Conversion.Snow[wallType]
                || WallID.Sets.Conversion.Ice[wallType]
                || wallType == WallID.SnowBrick
                || wallType == WallID.IceBrick;
        }

        private static bool InMappedRect(int x, int y, int minX, int maxX, int legacyMinY, int legacyMaxY)
        {
            if (x < minX || x > maxX)
            {
                return false;
            }

            int minY = ExpandedWorldTransform.MapTileY(minX, legacyMinY);
            int maxY = ExpandedWorldTransform.MapTileY(maxX, legacyMaxY);
            return y >= minY && y <= maxY;
        }

        private static bool HasSnowTileAt(int x, int y)
        {
            if (!WorldGen.InWorld(x, y))
            {
                return false;
            }

            Tile tile = Main.tile[x, y];
            return tile.HasTile && IsSnowTile(tile.TileType);
        }

        // Stride-2 box scan around (centerX, centerY) so brick/dungeon rooms inside the snow biome still qualify
        // their lava pools without paying per-tile full scans on giant underworld lakes.
        private static bool HasNearbySnowBiome(int centerX, int centerY)
        {
            int minX = Math.Max(0, centerX - NearbySnowRadiusX);
            int maxX = Math.Min(Main.maxTilesX - 1, centerX + NearbySnowRadiusX);
            int minY = Math.Max(0, centerY - NearbySnowRadiusY);
            int maxY = Math.Min(Main.maxTilesY - 1, centerY + NearbySnowRadiusY);
            int snowSamples = 0;

            for (int x = minX; x <= maxX; x += NearbySnowStride)
            {
                for (int y = minY; y <= maxY; y += NearbySnowStride)
                {
                    Tile tile = Main.tile[x, y];
                    bool snowTile = tile.HasTile && IsSnowTile(tile.TileType);
                    bool snowWall = IsSnowWall(tile.WallType);

                    if (snowTile || snowWall)
                    {
                        snowSamples++;

                        if (snowSamples >= NearbySnowMinSamples)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        // Walks through connected lava tiles and closed doors so a flooded room behind a shut door shares one body.
        private static void AddConnected(int x, int y, Queue<int> queue, HashSet<int> component)
        {
            if (!WorldGen.InWorld(x, y))
            {
                return;
            }

            Tile tile = Main.tile[x, y];
            bool isLava = tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava;
            bool isClosedDoor = false;

            if (tile.HasTile)
            {
                ushort tileType = tile.TileType;
                isClosedDoor = tileType == TileID.ClosedDoor
                    || tileType == TileID.TallGateClosed
                    || tileType == TileID.TrapdoorClosed
                    || TileID.Sets.OpenDoorID[tileType] > -1;
            }

            if (!isLava && !isClosedDoor)
            {
                return;
            }

            int index = x + y * Main.maxTilesX;

            if (component.Add(index))
            {
                queue.Enqueue(index);
            }
        }
    }


    // ──────────────────────────────────────────────────────────────────────────
    //  2. VISUALS  —  per-tile purple textures, purple light, purple map
    //     Builds separate Texture2D copies recolored from vanilla's lava sheets
    //     (never mutating vanilla textures in place), then substitutes them per
    //     tile/stream/particle whenever the source belongs to a Void Lava body.
    // ──────────────────────────────────────────────────────────────────────────
    public class VoidLavaSystem : ModSystem
    {
        // Channel weights for the orange -> purple remap (see BuildRecoloredTexture).
        private const float VoidRedFromRed = 0.65f;
        private const float VoidBlueFromRed = 0.95f;
        private const float VoidGreenFromGreen = 0.25f;

        // Light: vanilla lava glows (1, 0.6, 0.2) x pulse; Void glows violet.
        internal static readonly Vector3 VoidLightTint = new Vector3(0.55f, 0.12f, 1f);

        // Depth falloff: the top lava tile of a pool glows at full strength, each tile below it dimmer, bottoming out
        // at DeepGlowFraction once it has GlowFadeDepth tiles of lava above it. Bubbles, drips and lavafalls are not dimmed.
        private const int GlowFadeDepth = 6;
        private const float DeepGlowFraction = 0.12f;

        // Dust atlas layout: dust type T sits at x = 10*T, three 8x8 frames 10px apart.
        private static readonly Rectangle LavaDustAtlasRegion = new Rectangle(10 * DustID.Lava, 0, 10, 30);

        // Vanilla lava drip gore sheet has 15 vertical frames.
        private const int LavaDripFrameCount = 15;

        // Dedicated GPU textures built once from vanilla's sheets; vanilla assets are never overwritten.
        private static Texture2D voidLiquidTexture;
        private static Texture2D voidBlockLiquidTexture;
        private static Texture2D voidSlopeLiquidTexture;
        private static Texture2D voidWaterfallTexture;
        internal static Texture2D VoidDustTexture;
        private static Texture2D voidGoreTexture;

        // Tile the light scan is working on, captured in GetTileLight because ApplyLiquidLight is only handed the Tile.
        // The scan runs on worker threads (FastParallel), so each thread keeps its own copy.
        [ThreadStatic] private static int scanTileX;
        [ThreadStatic] private static int scanTileY;
        [ThreadStatic] private static bool scanTileKnown;

        // Tile currently drawing partial liquid behind blocks/slopes (main thread only).
        private static int partialLiquidTileX;
        private static int partialLiquidTileY;
        private static bool partialLiquidTileKnown;

        // Lavafall stream tracking: WaterfallManager calls AddLight before DrawWaterfall for each step of a stream.
        private static bool currentLavafallVoid;
        private static int lastLavafallX = int.MinValue;
        private static int lastLavafallY = int.MinValue;

        // Set around Gore.Update when updating a VoidLavaDripGore so AddLavaDripLight emits violet for that drip only.
        private static bool updatingVoidDrip;

        // Map colour index vanilla uses for lava (MapHelper.liquidPosition + 1); read once
        // after content setup, when the map colour table is final.
        private static int vanillaLavaMapType = -1;

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            IL_LiquidRenderer.DrawNormalLiquids += PatchNormalLiquidTexture;
            On_TileDrawing.DrawTile_LiquidBehindTile += CapturePartialLiquidTile;
            On_TileDrawing.DrawPartialLiquid += DrawVoidPartialLiquid;
            On_TileLightScanner.GetTileLight += CaptureScanTile;
            On_TileLightScanner.ApplyLiquidLight += ApplyVoidLavaLight;
            On_WaterfallManager.Draw += ResetLavafallTracking;
            On_WaterfallManager.AddLight += ApplyVoidLavafallLight;
            On_WaterfallManager.DrawWaterfall_int_int_int_float_Vector2_Rectangle_Color_SpriteEffects += DrawVoidLavafallSegment;
            On_MapHelper.CreateMapTile += ChartVoidLavaOnMap;
            On_Dust.NewDust += RedirectVoidLavaBubbleDust;
            On_Gore.NewGore_IEntitySource_Vector2_Vector2_int_float += RedirectVoidLavaDripGore;
            On_Gore.Update += TrackVoidLavaDripUpdate;
            On_Main.DrawGoreBehind += DrawVoidLavaDrips;
            IL_Dust.UpdateDust += PatchLavaDustLight;
            IL_Gore.Update += PatchLavaDripLight;
        }

        public override void PostSetupContent()
        {
            if (Main.dedServ)
            {
                return;
            }

            FieldInfo liquidPositionField = typeof(MapHelper).GetField("liquidPosition", BindingFlags.NonPublic | BindingFlags.Static);

            if (liquidPositionField != null)
            {
                ushort liquidPosition = (ushort)liquidPositionField.GetValue(null);
                vanillaLavaMapType = liquidPosition + LiquidID.Lava;
            }
            else
            {
                Mod.Logger.Warn("VoidLava: MapHelper.liquidPosition not found, Void lava keeps its vanilla map colour.");
            }
        }

        public override void Unload()
        {
            VoidLavaCondition.ClearCache();
            vanillaLavaMapType = -1;
            updatingVoidDrip = false;

            if (!Main.dedServ)
            {
                Main.QueueMainThreadAction(DisposeVoidTextures);
            }
        }

        public override void OnWorldUnload()
        {
            VoidLavaCondition.ClearCache();
            updatingVoidDrip = false;
        }

        public override void PostUpdateEverything()
        {
            if (Main.gameMenu)
            {
                return;
            }

            // Runs on server and clients so both sides expire stale pool entries cleanly on the main thread.
            VoidLavaCondition.TickCache();

            // Pre-build the purple GPU textures outside any active TileBatch/SpriteBatch.
            if (!Main.dedServ)
            {
                EnsureVoidTextures();
            }
        }

        // Lazily builds recolored copies of vanilla's lava sheets on the main thread. Rebuilds if disposed.
        internal static void EnsureVoidTextures()
        {
            if (voidLiquidTexture != null && !voidLiquidTexture.IsDisposed)
            {
                return;
            }

            DisposeVoidTextures();

            Main.instance.LoadGore(GoreID.LavaDrip);

            voidLiquidTexture = BuildRecoloredTexture(LiquidRenderer.Instance._liquidTextures[LiquidID.Lava], null);
            voidBlockLiquidTexture = BuildRecoloredTexture(TextureAssets.Liquid[LiquidID.Lava], null);
            voidSlopeLiquidTexture = BuildRecoloredTexture(TextureAssets.LiquidSlope[LiquidID.Lava], null);
            voidWaterfallTexture = BuildRecoloredTexture(Main.Assets.Request<Texture2D>("Images/Waterfall_1", AssetRequestMode.ImmediateLoad), null);
            VoidDustTexture = BuildRecoloredTexture(TextureAssets.Dust, LavaDustAtlasRegion);
            voidGoreTexture = BuildRecoloredTexture(TextureAssets.Gore[GoreID.LavaDrip], null);
        }

        // Copies the requested region of a vanilla lava sheet and remaps orange -> purple into a new Texture2D.
        // Remap: R -> 0.65R, B -> 0.95R, G -> max(B, 0.25G). Every output channel stays <= the input's max channel,
        // so premultiplied alpha is never exceeded.
        private static Texture2D BuildRecoloredTexture(Asset<Texture2D> asset, Rectangle? region)
        {
            asset.Wait?.Invoke();
            Texture2D sourceTexture = asset.Value;
            Rectangle sourceRegion = region ?? sourceTexture.Bounds;
            int pixelCount = sourceRegion.Width * sourceRegion.Height;

            Color[] sourcePixels = new Color[pixelCount];
            sourceTexture.GetData(0, sourceRegion, sourcePixels, 0, pixelCount);

            Color[] voidPixels = new Color[pixelCount];

            for (int i = 0; i < pixelCount; i++)
            {
                Color vanilla = sourcePixels[i];

                float red = vanilla.R * VoidRedFromRed;
                float green = Math.Max(vanilla.B, vanilla.G * VoidGreenFromGreen);
                float blue = vanilla.R * VoidBlueFromRed;

                voidPixels[i] = new Color((byte)red, (byte)green, (byte)blue, vanilla.A);
            }

            Texture2D recolored = new Texture2D(Main.graphics.GraphicsDevice, sourceRegion.Width, sourceRegion.Height);
            recolored.SetData(voidPixels);
            return recolored;
        }

        private static void DisposeVoidTextures()
        {
            voidLiquidTexture?.Dispose();
            voidBlockLiquidTexture?.Dispose();
            voidSlopeLiquidTexture?.Dispose();
            voidWaterfallTexture?.Dispose();
            VoidDustTexture?.Dispose();
            voidGoreTexture?.Dispose();

            voidLiquidTexture = null;
            voidBlockLiquidTexture = null;
            voidSlopeLiquidTexture = null;
            voidWaterfallTexture = null;
            VoidDustTexture = null;
            voidGoreTexture = null;
        }

        // Replaces _liquidTextures[num2].Value in LiquidRenderer.DrawNormalLiquids with our purple texture
        // whenever tile (i, j) is lava belonging to a Void Lava body.
        private void PatchNormalLiquidTexture(ILContext il)
        {
            ILCursor cursor = new ILCursor(il);
            int tileXLocal = -1;
            int tileYLocal = -1;
            int styleLocal = -1;

            bool foundDrawTileInWater = cursor.TryGotoNext(MoveType.After,
                instruction => instruction.MatchLdloc(out tileXLocal),
                instruction => instruction.MatchLdloc(out tileYLocal),
                instruction => instruction.MatchCall(typeof(Main), nameof(Main.DrawTileInWater)));

            bool foundTextureLoad = foundDrawTileInWater && cursor.TryGotoNext(MoveType.After,
                instruction => instruction.MatchLdfld(typeof(LiquidRenderer), nameof(LiquidRenderer._liquidTextures)),
                instruction => instruction.MatchLdloc(out styleLocal),
                instruction => instruction.MatchLdelemRef(),
                instruction => instruction.MatchCallvirt(out MethodReference method) && method.Name == "get_Value");

            if (!foundTextureLoad)
            {
                Mod.Logger.Warn("VoidLava: DrawNormalLiquids texture load IL not found, Void lava pools will render orange.");
                return;
            }

            cursor.Emit(OpCodes.Ldloc, styleLocal);
            cursor.Emit(OpCodes.Ldloc, tileXLocal);
            cursor.Emit(OpCodes.Ldloc, tileYLocal);
            cursor.Emit(OpCodes.Call, typeof(VoidLavaSystem).GetMethod(nameof(SelectNormalLiquidTexture), BindingFlags.NonPublic | BindingFlags.Static));
        }

        private static Texture2D SelectNormalLiquidTexture(Texture2D originalTexture, int liquidStyle, int x, int y)
        {
            if (liquidStyle != LiquidID.Lava)
            {
                return originalTexture;
            }

            if (!VoidLavaCondition.IsVoidLava(x, y))
            {
                return originalTexture;
            }

            EnsureVoidTextures();
            return voidLiquidTexture;
        }

        // Captures (tileX, tileY) around DrawTile_LiquidBehindTile so DrawPartialLiquid knows which pool it is drawing.
        private static void CapturePartialLiquidTile(On_TileDrawing.orig_DrawTile_LiquidBehindTile orig, TileDrawing self,
            bool solidLayer, bool inFrontOfPlayers, int waterStyleOverride, Vector2 screenPosition, Vector2 screenOffset,
            int tileX, int tileY, Tile tileCache)
        {
            partialLiquidTileX = tileX;
            partialLiquidTileY = tileY;
            partialLiquidTileKnown = true;

            try
            {
                orig(self, solidLayer, inFrontOfPlayers, waterStyleOverride, screenPosition, screenOffset, tileX, tileY, tileCache);
            }
            finally
            {
                partialLiquidTileKnown = false;
            }
        }

        // Substitutes our purple block/slope lava sheet for partial liquid drawn behind tiles touching a Void Lava body.
        private static void DrawVoidPartialLiquid(On_TileDrawing.orig_DrawPartialLiquid orig, TileDrawing self,
            bool behindBlocks, Tile tileCache, ref Vector2 position, ref Rectangle liquidSize, int liquidType, ref VertexColors colors)
        {
            bool isVoidPartialLava = liquidType == LiquidID.Lava
                && partialLiquidTileKnown
                && VoidLavaCondition.IsVoidLavaOrAdjacent(partialLiquidTileX, partialLiquidTileY);

            if (!isVoidPartialLava)
            {
                orig(self, behindBlocks, tileCache, ref position, ref liquidSize, liquidType, ref colors);
                return;
            }

            EnsureVoidTextures();

            int slope = (int)tileCache.Slope;
            bool drawFlatBlock = behindBlocks && !TileID.Sets.BlocksWaterDrawingBehindSelf[tileCache.TileType];

            if (drawFlatBlock || slope == 0)
            {
                Main.tileBatch.Draw(voidBlockLiquidTexture, position, liquidSize, colors, Vector2.Zero, 1f, SpriteEffects.None);
                return;
            }

            Rectangle slopeRect = liquidSize;
            slopeRect.X += 18 * (slope - 1);
            Main.tileBatch.Draw(voidSlopeLiquidTexture, position, slopeRect, colors, Vector2.Zero, 1f, SpriteEffects.None);
        }

        // Vanilla's GetTileLight calls ApplyLiquidLight for tile (x, y); remember which tile so pool lookup and depth falloff know where we are.
        private static void CaptureScanTile(On_TileLightScanner.orig_GetTileLight orig, TileLightScanner self, int x, int y, out Vector3 outputColor)
        {
            scanTileX = x;
            scanTileY = y;
            scanTileKnown = true;

            orig(self, x, y, out outputColor);

            scanTileKnown = false;
        }

        // Void Lava tiles emit violet instead of orange. Same pulse as vanilla (0.55 base + mouseTextColor shimmer);
        // dimmed by depth below the pool's surface so deep Void reads dark while its top edge still glows.
        private static void ApplyVoidLavaLight(On_TileLightScanner.orig_ApplyLiquidLight orig, TileLightScanner self, Tile tile, ref Vector3 lightColor)
        {
            bool isVoidLava = scanTileKnown
                && tile.LiquidAmount > 0
                && tile.LiquidType == LiquidID.Lava
                && VoidLavaCondition.IsVoidLava(scanTileX, scanTileY);

            if (!isVoidLava)
            {
                orig(self, tile, ref lightColor);
                return;
            }

            // Count lava tiles stacked directly above, up to GlowFadeDepth.
            int lavaAbove = 0;

            while (lavaAbove < GlowFadeDepth)
            {
                int checkY = scanTileY - 1 - lavaAbove;

                if (!WorldGen.InWorld(scanTileX, checkY))
                {
                    break;
                }

                Tile above = Main.tile[scanTileX, checkY];
                bool aboveIsLava = above.LiquidAmount > 0 && above.LiquidType == LiquidID.Lava;

                if (!aboveIsLava)
                {
                    break;
                }

                lavaAbove++;
            }

            float depthProgress = lavaAbove / (float)GlowFadeDepth;
            float depthFactor = MathHelper.Lerp(1f, DeepGlowFraction, depthProgress);

            float glow = 0.55f + (270 - Main.mouseTextColor) / 900f;
            Vector3 voidGlow = VoidLightTint * glow * depthFactor;

            lightColor = Vector3.Max(lightColor, voidGlow);
        }

        private static void ResetLavafallTracking(On_WaterfallManager.orig_Draw orig, WaterfallManager self, SpriteBatch spriteBatch)
        {
            currentLavafallVoid = false;
            lastLavafallX = int.MinValue;
            lastLavafallY = int.MinValue;

            try
            {
                orig(self, spriteBatch);
            }
            finally
            {
                currentLavafallVoid = false;
                lastLavafallX = int.MinValue;
                lastLavafallY = int.MinValue;
            }
        }

        // Lavafalls are waterfall style 1. AddLight runs at the start of every step k before DrawWaterfall draws that
        // segment, so detecting a new stream here drives both the light colour and the segment texture below.
        private static void ApplyVoidLavafallLight(On_WaterfallManager.orig_AddLight orig, int waterfallType, int x, int y)
        {
            if (waterfallType != 1)
            {
                orig(waterfallType, x, y);
                return;
            }

            int sidewaysStep = Math.Abs(x - lastLavafallX);
            int downwardStep = y - lastLavafallY;
            bool continuesStream = sidewaysStep <= 1 && downwardStep >= 0 && downwardStep <= 1;

            if (!continuesStream)
            {
                currentLavafallVoid = VoidLavaCondition.IsVoidStreamSource(x, y);
            }

            lastLavafallX = x;
            lastLavafallY = y;

            if (!currentLavafallVoid)
            {
                orig(waterfallType, x, y);
                return;
            }

            float glow = (0.55f + (270 - Main.mouseTextColor) / 900f) * 0.4f;
            Vector3 voidGlow = VoidLightTint * glow;

            Lighting.AddLight(x, y, voidGlow.X, voidGlow.Y, voidGlow.Z);
        }

        private static void DrawVoidLavafallSegment(On_WaterfallManager.orig_DrawWaterfall_int_int_int_float_Vector2_Rectangle_Color_SpriteEffects orig,
            WaterfallManager self, int waterfallType, int x, int y, float opacity, Vector2 position, Rectangle sourceRect, Color color, SpriteEffects effects)
        {
            if (waterfallType != 1 || !currentLavafallVoid)
            {
                orig(self, waterfallType, x, y, opacity, position, sourceRect, color, effects);
                return;
            }

            EnsureVoidTextures();
            Main.spriteBatch.Draw(voidWaterfallTexture, position, sourceRect, color, 0f, Vector2.Zero, 1f, effects, 0f);
        }

        // Lava charted on the map checks the pool directly, so Void Lava always records purple regardless of player position.
        private static MapTile ChartVoidLavaOnMap(On_MapHelper.orig_CreateMapTile orig, int i, int j, byte light)
        {
            MapTile mapTile = orig(i, j, light);

            if (mapTile.Type != vanillaLavaMapType || !VoidLavaCondition.IsVoidLava(i, j))
            {
                return mapTile;
            }

            ushort voidMapType = (ushort)MapHelper.TileToLookup(ModContent.TileType<VoidLavaMapTile>(), 0);
            return MapTile.Create(voidMapType, mapTile.Light, mapTile.Color);
        }

        // Redirect lava bubbles/splashes spawned inside or on the surface of a Void Lava pool to VoidLavaBubbleDust.
        private static int RedirectVoidLavaBubbleDust(On_Dust.orig_NewDust orig, Vector2 Position, int Width, int Height,
            int Type, float SpeedX, float SpeedY, int Alpha, Color newColor, float Scale)
        {
            if (Type == DustID.Lava)
            {
                int tileX = (int)((Position.X + Width * 0.5f) / 16f);
                int tileY = (int)((Position.Y + Height * 0.5f) / 16f);

                if (VoidLavaCondition.IsVoidLavaOrAdjacent(tileX, tileY))
                {
                    Type = ModContent.DustType<VoidLavaBubbleDust>();
                }
            }

            return orig(Position, Width, Height, Type, SpeedX, SpeedY, Alpha, newColor, Scale);
        }

        // Redirect ceiling lava drips spawned underneath a Void Lava pool to VoidLavaDripGore.
        private static int RedirectVoidLavaDripGore(On_Gore.orig_NewGore_IEntitySource_Vector2_Vector2_int_float orig,
            IEntitySource source, Vector2 Position, Vector2 Velocity, int Type, float Scale)
        {
            if (Type == GoreID.LavaDrip)
            {
                int tileX = (int)((Position.X + 8f) / 16f);
                int tileY = (int)((Position.Y + 8f) / 16f);

                if (VoidLavaCondition.IsVoidDripOrigin(tileX, tileY))
                {
                    Type = ModContent.GoreType<VoidLavaDripGore>();
                }
            }

            return orig(source, Position, Velocity, Type, Scale);
        }

        // Draws active VoidLavaDripGore instances behind tiles using our procedurally recolored drip sheet.
        private static void DrawVoidLavaDrips(On_Main.orig_DrawGoreBehind orig, Main self)
        {
            orig(self);

            int voidDripType = ModContent.GoreType<VoidLavaDripGore>();

            for (int i = 0; i < Main.maxGore; i++)
            {
                Gore gore = Main.gore[i];

                if (!gore.active || gore.type != voidDripType)
                {
                    continue;
                }

                EnsureVoidTextures();

                int frameHeight = voidGoreTexture.Height / LavaDripFrameCount;
                Rectangle sourceRect = new Rectangle(0, gore.frame * frameHeight, voidGoreTexture.Width, frameHeight);
                Vector2 drawPosition = gore.position - Main.screenPosition + gore.drawOffset + new Vector2(0f, -2f);
                Color drawColor = new Color(255, 255, 255, 200);

                Main.spriteBatch.Draw(voidGoreTexture, drawPosition, sourceRect, drawColor, gore.rotation, Vector2.Zero, gore.scale, SpriteEffects.None, 0f);
            }
        }

        // Lava bubble dust (type 35, also used by VoidLavaBubbleDust via UpdateType) adds orange light in Dust.UpdateDust:
        //   brightness = scale * 0.3 + 0.4;  Lighting.AddLight(x, y, b, b*0.5, b*0.3)
        // Swap that one AddLight call for AddLavaDustLight. Cosmetic, so a miss only logs.
        private void PatchLavaDustLight(ILContext il)
        {
            ILCursor cursor = new ILCursor(il);

            bool foundBrightness = cursor.TryGotoNext(MoveType.After,
                instruction => instruction.MatchLdcR4(0.3f),
                instruction => instruction.MatchMul(),
                instruction => instruction.MatchLdcR4(0.4f),
                instruction => instruction.MatchAdd());

            bool foundLightCall = foundBrightness && cursor.TryGotoNext(MoveType.Before,
                instruction => instruction.MatchCall(typeof(Lighting), nameof(Lighting.AddLight)));

            if (!foundLightCall)
            {
                Mod.Logger.Warn("VoidLava: lava dust light IL not found, lava bubbles keep their orange glow.");
                return;
            }

            cursor.Remove();
            cursor.Emit(OpCodes.Call, typeof(VoidLavaSystem).GetMethod(nameof(AddLavaDustLight), BindingFlags.NonPublic | BindingFlags.Static));
        }

        // Lava drip gore (716, also used by VoidLavaDripGore via UpdateType) adds orange light in Gore.Update:
        //   r,g,b = 1,1,1;  pulse = 0.6 * frame curve;  Lighting.AddLight(pos, pulse, pulse*0.5, pulse*0.1)
        // The 1,1,1,0.6 local setup is unique to that block. Cosmetic, so a miss only logs.
        private void PatchLavaDripLight(ILContext il)
        {
            ILCursor cursor = new ILCursor(il);

            bool foundSetup = cursor.TryGotoNext(MoveType.After,
                instruction => instruction.MatchLdcR4(1f),
                instruction => instruction.MatchStloc(out _),
                instruction => instruction.MatchLdcR4(1f),
                instruction => instruction.MatchStloc(out _),
                instruction => instruction.MatchLdcR4(1f),
                instruction => instruction.MatchStloc(out _),
                instruction => instruction.MatchLdcR4(0.6f));

            bool foundLightCall = foundSetup && cursor.TryGotoNext(MoveType.Before,
                instruction => instruction.MatchCall(typeof(Lighting), nameof(Lighting.AddLight)));

            if (!foundLightCall)
            {
                Mod.Logger.Warn("VoidLava: lava drip light IL not found, lava drips keep their orange glow.");
                return;
            }

            cursor.Remove();
            cursor.Emit(OpCodes.Call, typeof(VoidLavaSystem).GetMethod(nameof(AddLavaDripLight), BindingFlags.NonPublic | BindingFlags.Static));
        }

        // Stand-in for the lava dust's Lighting.AddLight(int, int, r, g, b). Red carries the brightness.
        private static void AddLavaDustLight(int x, int y, float red, float green, float blue)
        {
            if (!VoidLavaCondition.IsVoidLavaOrAdjacent(x, y))
            {
                Lighting.AddLight(x, y, red, green, blue);
                return;
            }

            Vector3 voidGlow = VoidLightTint * red;
            Lighting.AddLight(x, y, voidGlow.X, voidGlow.Y, voidGlow.Z);
        }

        // Stand-in for the lava drip's Lighting.AddLight(Vector2, r, g, b). Red carries the brightness.
        private static void TrackVoidLavaDripUpdate(On_Gore.orig_Update orig, Gore self)
        {
            updatingVoidDrip = self.type == ModContent.GoreType<VoidLavaDripGore>();

            try
            {
                orig(self);
            }
            finally
            {
                updatingVoidDrip = false;
            }
        }

        private static void AddLavaDripLight(Vector2 position, float red, float green, float blue)
        {
            if (!updatingVoidDrip)
            {
                Lighting.AddLight(position, red, green, blue);
                return;
            }

            Vector3 voidGlow = VoidLightTint * red;
            Lighting.AddLight(position, voidGlow.X, voidGlow.Y, voidGlow.Z);
        }
    }


    // ──────────────────────────────────────────────────────────────────────────
    //  3. VOID LAVA BUBBLE DUST
    //     Reuses vanilla DustID.Lava physics via UpdateType and draws the
    //     procedurally recolored 10x30 bubble frames so Void and vanilla bubbles
    //     can coexist on screen simultaneously.
    // ──────────────────────────────────────────────────────────────────────────
    public class VoidLavaBubbleDust : ModDust
    {
        // Intentional permanent borrow: PreDraw renders VoidLavaSystem.VoidDustTexture and returns false.
        public override string Texture => "Terraria/Images/Dust";

        public override void SetStaticDefaults()
        {
            UpdateType = DustID.Lava;
        }

        public override void OnSpawn(Dust dust)
        {
            dust.frame = new Rectangle(0, Main.rand.Next(3) * 10, 8, 8);
        }

        // Matches vanilla Dust.GetAlpha for DustID.Lava: brightens lighting 3/4 toward fullbright.
        public override Color? GetAlpha(Dust dust, Color lightColor)
        {
            float alphaScale = (255 - dust.alpha) / 255f;
            float brighten = (alphaScale + 3f) / 4f;

            byte red = (byte)(lightColor.R + (255 - lightColor.R) * brighten);
            byte green = (byte)(lightColor.G + (255 - lightColor.G) * brighten);
            byte blue = (byte)(lightColor.B + (255 - lightColor.B) * brighten);
            byte alpha = (byte)(255 - dust.alpha);

            return new Color(red, green, blue, alpha);
        }

        public override bool PreDraw(Dust dust)
        {
            VoidLavaSystem.EnsureVoidTextures();

            int tileX = (int)(dust.position.X / 16f);
            int tileY = (int)(dust.position.Y / 16f);
            Color lightColor = Lighting.GetColor(tileX, tileY);
            Color drawColor = dust.GetAlpha(lightColor);
            Vector2 drawPosition = dust.position - Main.screenPosition;
            Vector2 origin = new Vector2(4f, 4f);

            Main.spriteBatch.Draw(VoidLavaSystem.VoidDustTexture, drawPosition, dust.frame, drawColor, dust.rotation, origin, dust.scale, SpriteEffects.None, 0f);

            if (dust.color != default(Color))
            {
                Main.spriteBatch.Draw(VoidLavaSystem.VoidDustTexture, drawPosition, dust.frame, dust.GetColor(drawColor), dust.rotation, origin, dust.scale, SpriteEffects.None, 0f);
            }

            return false;
        }
    }


    // ──────────────────────────────────────────────────────────────────────────
    //  4. VOID LAVA DRIP GORE
    //     Reuses vanilla GoreID.LavaDrip physics via UpdateType + LiquidDroplet.
    //     GetAlpha hides vanilla's draw and VoidLavaSystem.DrawVoidLavaDrips
    //     renders the procedurally recolored drip frames behind tiles.
    // ──────────────────────────────────────────────────────────────────────────
    public class VoidLavaDripGore : ModGore
    {
        // Intentional permanent borrow: gives vanilla Gore matching 18x270 dimensions; GetAlpha hides it and DrawVoidLavaDrips draws the purple sheet.
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(GoreID.LavaDrip, "Gore");

        public override void SetStaticDefaults()
        {
            UpdateType = GoreID.LavaDrip;
            GoreID.Sets.LiquidDroplet[Type] = true;
            ChildSafety.SafeGore[Type] = true;
        }

        public override Color? GetAlpha(Gore gore, Color lightColor)
        {
            return Color.Transparent;
        }
    }


    // ──────────────────────────────────────────────────────────────────────────
    //  5. PLAYER EFFECT  —  Void ignores lava immunity and liquid walking
    //     PostUpdateMiscEffects runs after buffs, equips and armor sets have all
    //     granted their lava protection, and before movement does lava collision,
    //     so clearing the flags here makes vanilla's own lava damage apply in full.
    //     Runs on the owning client, which is also where vanilla deals lava damage.
    // ──────────────────────────────────────────────────────────────────────────
    public class VoidLavaPlayer : ModPlayer
    {
        // Void hits this many times harder than vanilla lava (80 base, 200 in Remix).
        public const float VoidDamageMultiplier = 4f;

        // Bridges PostUpdateMiscEffects -> ModifyHurt / PreKill on the same tick even if knockback nudges the player out.
        private int recentVoidLavaTicks;

        public override void PostUpdateMiscEffects()
        {
            bool nearVoidLava = VoidLavaCondition.IsPlayerNearVoidLava(Player, extraBottomTiles: 1);
            bool touchingVoidLava = nearVoidLava && VoidLavaCondition.TouchesVoidLava(Player);

            if (touchingVoidLava)
            {
                recentVoidLavaTicks = 2;
            }
            else if (recentVoidLavaTicks > 0)
            {
                recentVoidLavaTicks--;
            }

            if (!nearVoidLava)
            {
                return;
            }

            // lavaImmune: Obsidian Skin, Lava Waders, etc. lavaMax: Lava Charm's grace
            // timer (vanilla clamps lavaTime to it). lavaRose/ashWoodBonus: damage cuts.
            Player.lavaImmune = false;
            Player.lavaMax = 0;
            Player.lavaRose = false;
            Player.ashWoodBonus = false;

            // No standing on Void Lava. waterWalk = water + lava (Lava Waders, Supersonic
            // speed perk, etc.), waterWalk2 = water only (Water Walking Boots/potion).
            // Only cleared right above/in Void Lava so liquid walking still works on ordinary water/lava elsewhere.
            Player.waterWalk = false;
            Player.waterWalk2 = false;

            // Obsidian Skin also grants On Fire! immunity, which would cancel the burn
            // vanilla lava applies. Only lift it while actually touching Void lava.
            if (touchingVoidLava)
            {
                Player.buffImmune[BuffID.OnFire] = false;
            }
        }

        // Vanilla lava contact damage is Hurt(ByOther(2), ...) on the owning client.
        // SourceDamage scales it before defense, same as a stronger hit would.
        public override void ModifyHurt(ref Player.HurtModifiers modifiers)
        {
            bool isLavaHit = modifiers.DamageSource != null && modifiers.DamageSource.SourceOtherIndex == 2;

            if (isLavaHit && (recentVoidLavaTicks > 0 || VoidLavaCondition.TouchesVoidLava(Player)))
            {
                modifiers.SourceDamage *= VoidDamageMultiplier;
            }
        }

        public override bool PreKill(double damage, int hitDirection, bool pvp, ref bool playSound, ref bool genDust, ref PlayerDeathReason damageSource)
        {
            // Vanilla lava damage uses "other" reason 2 ("tried to swim in lava").
            bool diedToLava = damageSource.SourceOtherIndex == 2;

            if (diedToLava && (recentVoidLavaTicks > 0 || VoidLavaCondition.TouchesVoidLava(Player)))
            {
                damageSource = PlayerDeathReason.ByCustomReason(NetworkText.FromKey(
                    "Mods.tsorcRevamp.DeathText.VoidDeathReason", Player.name));
            }

            return true;
        }
    }


    // ──────────────────────────────────────────────────────────────────────────
    //  6. MAP ENTRY  —  supplies the Void colour + "Void" hover name on the map
    //     Never placed in the world. Mods can only add map colours through a tile's
    //     map entry, and a modded entry also survives map save/load by name.
    //     Texture is a permanent borrow: this tile is never drawn.
    // ──────────────────────────────────────────────────────────────────────────
    public class VoidLavaMapTile : ModTile
    {
        public override string Texture => UsefulFunctions.VanillaTextureFilepath(TileID.AmethystGemspark, "Tiles");

        public override void SetStaticDefaults()
        {
            AddMapEntry(new Color(125, 40, 210), CreateMapEntryName());
        }
    }
}
