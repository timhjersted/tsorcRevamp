using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.GameContent.Drawing;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.VesselOfSouls;

namespace tsorcRevamp.NPCs.Bosses.GreatSerpent
{
    public class GreatSerpentRenderSystem : ModSystem
    {
        static bool filterInstalled;
        static bool layeringNeeded;
        static bool filterInactiveTiles;
        static bool drawingBackdrop;

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            Terraria.GameContent.Drawing.IL_TileDrawing.Draw += FilterTilePass;
            Terraria.IL_Main.DoDraw += ForceDirectTileDrawing;
            Terraria.On_Main.DoDraw += DrawWorld;
            Terraria.On_Main.DrawCachedNPCs += DrawInactiveBackdrop;
            Terraria.GameContent.Drawing.On_TileDrawing.PreDrawTiles += ResetDirectTileCaches;
            Terraria.GameContent.Drawing.On_TileDrawing.Draw += SetTileFilter;
        }

        public override void Unload()
        {
            Terraria.GameContent.Drawing.IL_TileDrawing.Draw -= FilterTilePass;
            Terraria.IL_Main.DoDraw -= ForceDirectTileDrawing;
            Terraria.On_Main.DoDraw -= DrawWorld;
            Terraria.On_Main.DrawCachedNPCs -= DrawInactiveBackdrop;
            Terraria.GameContent.Drawing.On_TileDrawing.PreDrawTiles -= ResetDirectTileCaches;
            Terraria.GameContent.Drawing.On_TileDrawing.Draw -= SetTileFilter;
            filterInstalled = false;
            layeringNeeded = false;
            filterInactiveTiles = false;
            drawingBackdrop = false;
        }

        internal static bool IsInactiveBackdropTile(Tile tile)
        {
            if (!tile.HasTile)
            {
                return false;
            }

            int type = tile.TileType;
            if (type == TileID.InactiveStoneBlock)
            {
                return true;
            }

            return tile.IsActuated && (Main.tileSolid[type] || Main.tileSolidTop[type]);
        }

        static void FilterTilePass(ILContext context)
        {
            ILCursor cursor = new ILCursor(context);
            if (!cursor.TryGotoNext(MoveType.Before, instruction => instruction.MatchCall<Tile>("active"))
                || cursor.Prev?.Operand is not VariableDefinition tileLocal)
            {
                throw new InvalidOperationException("Great Serpent tile layering: TileDrawing.Draw active-tile check was not found.");
            }

            //Filter before liquid, tree-special-point, and tile draw work. Loading the existing Tile local
            //preserves its real paint, slope, framing and actuation data without editing the world.
            cursor.Index++;
            cursor.Emit(OpCodes.Ldloc, tileLocal);
            cursor.EmitDelegate<Func<bool, Tile, bool>>((active, tile) =>
            {
                if (!active || !filterInactiveTiles)
                {
                    return active;
                }

                bool inactive = IsInactiveBackdropTile(tile);
                if (drawingBackdrop)
                {
                    return inactive;
                }

                return !inactive;
            });
            filterInstalled = true;
        }

        static void ForceDirectTileDrawing(ILContext context)
        {
            ILCursor cursor = new ILCursor(context);
            if (!cursor.TryGotoNext(MoveType.After, instruction => instruction.MatchCall<Lighting>("get_UpdateEveryFrame")))
            {
                throw new InvalidOperationException("Great Serpent tile layering: Main.DoDraw lighting-mode check was not found.");
            }

            //Cached tile targets combine layers that need to straddle this NPC. Direct drawing is needed
            //only when a visible serpent and inactive blocks share the screen; other frames use vanilla caching.
            cursor.EmitDelegate<Func<bool, bool>>(everyFrame => everyFrame || layeringNeeded);
        }

        static void DrawWorld(Terraria.On_Main.orig_DoDraw orig, Main self, GameTime gameTime)
        {
            layeringNeeded = NeedsInactiveBackdrop();
            try
            {
                orig(self, gameTime);
            }
            finally
            {
                layeringNeeded = false;
            }
        }

        static bool NeedsInactiveBackdrop()
        {
            if (!filterInstalled || Main.gameMenu || VesselOfSoulsFadeSystem.WorldHidden)
            {
                return false;
            }

            float zoom = Math.Min(Main.GameViewMatrix.Zoom.X, Main.GameViewMatrix.Zoom.Y);
            zoom = MathHelper.Clamp(zoom, 0.1f, 1f);
            int worldWidth = (int)Math.Ceiling(Main.screenWidth / zoom);
            int worldHeight = (int)Math.Ceiling(Main.screenHeight / zoom);
            int marginX = (worldWidth - Main.screenWidth) / 2 + 96;
            int marginY = (worldHeight - Main.screenHeight) / 2 + 96;
            Rectangle view = new Rectangle((int)Main.screenPosition.X - marginX, (int)Main.screenPosition.Y - marginY,
                Main.screenWidth + marginX * 2, Main.screenHeight + marginY * 2);
            bool serpentVisible = false;
            foreach (NPC npc in Main.ActiveNPCs)
            {
                bool serpentPiece = npc.ModNPC is GreatSerpentHead or GreatSerpentBody or GreatSerpentBody2 or GreatSerpentBody3 or GreatSerpentTail;
                if (serpentPiece && npc.Hitbox.Intersects(view))
                {
                    serpentVisible = true;
                    break;
                }
            }

            if (!serpentVisible)
            {
                return false;
            }

            int firstX = Math.Max(1, view.Left / 16);
            int lastX = Math.Min(Main.maxTilesX - 2, view.Right / 16);
            int firstY = Math.Max(1, view.Top / 16);
            int lastY = Math.Min(Main.maxTilesY - 2, view.Bottom / 16);
            for (int x = firstX; x <= lastX; x++)
            {
                for (int y = firstY; y <= lastY; y++)
                {
                    if (IsInactiveBackdropTile(Main.tile[x, y]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        static void ResetDirectTileCaches(Terraria.GameContent.Drawing.On_TileDrawing.orig_PreDrawTiles orig, TileDrawing self, bool solidLayer, bool forRenderTargets, bool intoRenderTargets)
        {
            //Color/White lighting normally reuses tree/grass special-point caches. PreDrawTiles' third
            //argument only requests their reset here; direct drawing must rebuild them once each frame.
            orig(self, solidLayer, forRenderTargets, intoRenderTargets || layeringNeeded);
        }

        static void SetTileFilter(Terraria.GameContent.Drawing.On_TileDrawing.orig_Draw orig, TileDrawing self, bool solidLayer, bool forRenderTargets, bool intoRenderTargets, int waterStyleOverride)
        {
            bool previousFilter = filterInactiveTiles;
            bool previousEveryFrame = Main.LightingEveryFrame;
            //Never alter cached targets: they must remain ready for the first frame after the encounter.
            filterInactiveTiles = layeringNeeded && !intoRenderTargets;
            if (filterInactiveTiles)
            {
                Main.LightingEveryFrame = true;
            }

            try
            {
                orig(self, solidLayer, forRenderTargets, intoRenderTargets, waterStyleOverride);
            }
            finally
            {
                filterInactiveTiles = previousFilter;
                Main.LightingEveryFrame = previousEveryFrame;
            }
        }

        static void DrawInactiveBackdrop(Terraria.On_Main.orig_DrawCachedNPCs orig, Main self, List<int> npcCache, bool behindTiles)
        {
            if (layeringNeeded && ReferenceEquals(npcCache, self.DrawCacheNPCsBehindNonSolidTiles))
            {
                //Vanilla order here is inactive backdrop -> serpent -> trees/non-solid -> active solid.
                //Use the real tile renderer for both tile layers; only inactive structural tiles pass the filter.
                Main.spriteBatch.End();
                Main.tileBatch.Begin(Main.Rasterizer, Main.Transform);
                Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                    DepthStencilState.None, Main.Rasterizer, null, Main.Transform);
                drawingBackdrop = true;
                try
                {
                    self.TilesRenderer.Draw(true, false, false);
                    self.TilesRenderer.Draw(false, false, false);
                }
                finally
                {
                    drawingBackdrop = false;
                    Main.tileBatch.End();
                    Main.spriteBatch.End();
                    Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                        DepthStencilState.None, Main.Rasterizer, null, Main.Transform);
                }
            }

            orig(self, npcCache, behindTiles);
        }
    }
}
