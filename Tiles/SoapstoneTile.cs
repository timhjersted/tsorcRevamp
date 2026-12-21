using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.ObjectData;
using tsorcRevamp.Content.Projectiles;

namespace tsorcRevamp.Tiles
{

    public class SoapstoneTile : ModTile
    {

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));
        public override void SetStaticDefaults()
        {
            Main.tileFrameImportant[Type] = true;

            TileObjectData.newTile.CopyFrom(TileObjectData.Style1x1);
            TileObjectData.newTile.Origin = new(0, 0);
            TileObjectData.newTile.HookPostPlaceMyPlayer = new PlacementHook(ModContent.GetInstance<SoapstoneTileEntity>().Hook_AfterPlacement, -1, 0, false);
            TileObjectData.addTile(Type);
            LocalizedText name = CreateMapEntryName();
            // name.SetDefault("Soapstone Message");
            AddMapEntry(new Color(100, 0, 20), name);
            DustType = 117;
            TileID.Sets.DisableSmartCursor[Type] = true;
            Main.tileLighted[Type] = false;
            Main.tileSpelunker[Type] = false;
            Main.tileBlockLight[Type] = false;
            Main.tileNoAttach[Type] = true;
            Main.tileWaterDeath[Type] = false;
            Main.tileLavaDeath[Type] = false;
            Main.tileSolid[Type] = false;
        }

        public override bool TileFrame(int i, int j, ref bool resetFrame, ref bool noBreak)
        {
            return false;
        }

        public override void KillTile(int i, int j, ref bool fail, ref bool effectOnly, ref bool noItem)
        {
            fail = true;
        }
        public override void PostDraw(int i, int j, SpriteBatch spriteBatch)
        {
            if (TileUtils.TryGetTileEntityAs(i, j, out SoapstoneTileEntity entity))
            {
                Vector2 zero = new(Main.offScreenRange, Main.offScreenRange);
                if (Main.drawToScreen)
                {
                    zero = Vector2.Zero;
                }

                TransparentTextureHandler.TransparentTextureType type = TransparentTextureHandler.TransparentTextureType.SoapstoneMessage;
                Texture2D texture = TransparentTextureHandler.TransparentTextures[type];

                Vector2 textureSize = texture.Size();

                Vector2 position = new(i * 16 - ((int)Main.screenPosition.X + textureSize.X / 2) + 16, j * 16 - (int)Main.screenPosition.Y);
                // worldPosition is the proximity anchor for both player-distance and mouse-distance.
                // Soapstones are 1x1 tiles, so the visual center sits at (i*16 + 8, j*16 + 8). Earlier
                // code used (i+1, j+1)*16 which is actually the bottom-right corner of the tile —
                // shifting the trigger zone ~8 px right and ~8 px down from the sign, causing the
                // location banner to fire after the player walked just past the sign.
                Vector2 worldPosition = new Vector2(i * 16 + 8, j * 16 + 8);
                float distance = Vector2.Distance(Main.LocalPlayer.Center, worldPosition);
                float mouseDistance = Vector2.Distance(tsorcRevampPlayer.RealMouseWorld, worldPosition);

                // Discovery-only and tutorial signs vanish for good once read. Discovery-only means the sole tag is
                // "location" and the text is one line (no --NEWLINE), so it carries no hint or lore beyond the place name.
                bool vanishesOnceRead = false;
                if (entity.read && !string.IsNullOrEmpty(entity.category))
                {
                    bool onlyTutorial = true;
                    bool onlyLocation = true;
                    foreach (string part in entity.category.Split(','))
                    {
                        string tag = part.Trim().ToLowerInvariant();
                        if (tag != "tutorial")
                        {
                            onlyTutorial = false;
                        }
                        if (tag != "location")
                        {
                            onlyLocation = false;
                        }
                    }

                    bool singleLine = entity.text == null || !entity.text.Contains("--NEWLINE");
                    if (onlyTutorial || (onlyLocation && singleLine))
                    {
                        vanishesOnceRead = true;
                    }
                }

                // Wait until the message has closed and the player has left it: an open or closing bubble keeps
                // nearPlayer / timer / manuallyOpened set. After that the sign is neither drawn nor selectable.
                bool messageStillOpen = entity.nearPlayer || entity.timer > 0 || entity.manuallyOpened;
                bool goneAfterRead = vanishesOnceRead && !messageStillOpen;

                // Hide read signs beyond two tiles, measured from the player center to the sign center.
                const float readSoapstoneRevealRange = 2f * 16f;
                float targetOpacity = 0f;
                if (!goneAfterRead && (!entity.read || distance <= readSoapstoneRevealRange))
                {
                    targetOpacity = 1f;
                }

                if (!entity.visualOpacityInitialized)
                {
                    entity.visualOpacity = targetOpacity;
                    entity.visualOpacityInitialized = true;
                }
                else
                {
                    float fadeSpeed = targetOpacity > entity.visualOpacity ? 0.12f : 0.08f;
                    entity.visualOpacity = MathHelper.Lerp(entity.visualOpacity, targetOpacity, fadeSpeed);
                    if (entity.visualOpacity < 0.01f)
                    {
                        entity.visualOpacity = 0f;
                    }
                }

                bool selectedSoapstone = false;
                // Distances are center-to-center. ~+28px covers player/tile half-sizes, so a 64px
                // center range ≈ "standing adjacent" (an edge gap of ~32px). The old 40px check
                // measured center-to-center too, which missed signs the player was standing right
                // below (center distance there is ~60px even at a 32px edge gap).
                bool playerInRange = distance <= 64;
                // Mouse reveal: the cursor is essentially on the sign. No line-of-sight requirement —
                // the previous LOS check was computed from the player's center, so standing right
                // beside/below a sign with a tile in between made LOS false and the button vanished
                // for the very sign you were touching (while a farther sign with clear LOS still showed).
                bool mouseInRange = mouseDistance <= 48;
                // banner fires at a slightly larger radius than the soapstone button.
                bool locationBannerInRange = distance <= 80;

                tsorcRevampConfig config = ModContent.GetInstance<tsorcRevampConfig>();
                bool categoryDisabled = SoapstoneTileEntity.IsEntirelyDisabled(entity, config);
                bool autoOpen = config.AutoOpenSoapstones;

                // Location banner: fire when player walks near a location-tagged sign whose
                // ID differs from the last one shown. Independent of category-disable / show-on-click.
                if (locationBannerInRange
                    && !config.DisableLocationBanner
                    && !string.IsNullOrEmpty(entity.locationName)
                    && tsorcRevamp.LastShownLocationId != entity.ID)
                {
                    tsorcRevamp.LastShownLocationId = entity.ID;
                    tsorcRevamp.ShowAnnouncementBanner(entity.locationName, Color.White);
                    Vector2 tilePos = new Vector2(entity.Position.X, entity.Position.Y);
                    tsorcRevampWorld.DiscoveredLocations[tilePos] = entity.locationName.ToUpperInvariant();
                    Terraria.Audio.SoundEngine.PlaySound(new Terraria.Audio.SoundStyle("tsorcRevamp/Sounds/DarkSouls/new-area") with { Volume = 0.5f });
                }

                // Sticky-open dismissal. The message closes when the character walks ~16px from where
                // it was opened, or when the mouse actually travels ~10% of screen width total. The
                // walk check is immediate (so a small step closes it); the mouse check waits out a
                // short grace so the click-release cursor motion can't instantly trip it.
                if (entity.manuallyOpened)
                {
                    if (entity.manualOpenGraceTimer > 0)
                    {
                        entity.manualOpenGraceTimer--;
                        // Keep the travel tracker's baseline current through the grace window so the
                        // click-release cursor motion isn't counted once grace ends.
                        entity.lastMouseScreen = Main.MouseScreen;
                    }

                    float walkDelta = System.Math.Abs(Main.LocalPlayer.Center.X - entity.openedAtPlayerX);
                    bool walkedAway = walkDelta > SoapstoneTileEntity.MANUAL_DISMISS_WALK_DISTANCE;

                    // Cumulative-travel mouse check (see cumulativeMouseTravel's doc comment for why
                    // this isn't a simple distance-from-click-point check).
                    float frameDelta = Vector2.Distance(Main.MouseScreen, entity.lastMouseScreen);
                    entity.lastMouseScreen = Main.MouseScreen;
                    if (entity.manualOpenGraceTimer <= 0)
                    {
                        entity.cumulativeMouseTravel += System.Math.Min(frameDelta, SoapstoneTileEntity.MOUSE_TRAVEL_PER_FRAME_CAP);
                    }
                    bool movedMouse = entity.cumulativeMouseTravel > Main.screenWidth * SoapstoneTileEntity.MANUAL_DISMISS_SCREEN_FRACTION;

                    if (walkedAway || movedMouse)
                    {
                        entity.manuallyOpened = false;
                        entity.cumulativeMouseTravel = 0f;
                    }
                }

                bool keepOpen = autoOpen || entity.manuallyOpened;

                
                if (entity.manuallyOpened)
                {
                    tsorcRevamp.NearbySoapstone = entity;
                    entity.nearPlayer = true;
                    entity.timer = 25;
                    selectedSoapstone = true;
                }

                // Selection runs once per on-screen soapstone per frame. NearbySoapstoneMouse /
                // NearbySoapstoneMouseDistance are reset each frame in PostUpdateEverything, so the
                // logic below picks a single global winner regardless of tile draw order.
                if (!categoryDisabled && !goneAfterRead)
                {
                    // Mouse takes priority: the soapstone whose center the cursor is closest to wins.
                    // Checking mouseDistance against the running minimum means a later sign with the
                    // mouse closer still overrides an earlier one, and a player-proximity pick can be
                    // overridden by a mouse pick (but never the reverse).
                    // The `distance <= 200` gate is the player-proximity requirement: you can only
                    // reveal/click a sign by hovering it when your character is actually near it.
                    // Without this you could click any on-screen sign from across the map.
                    if (mouseInRange && distance <= 200 && mouseDistance < tsorcRevamp.NearbySoapstoneMouseDistance)
                    {
                        selectedSoapstone = true;
                        tsorcRevamp.NearbySoapstone = entity;
                        tsorcRevamp.NearbySoapstoneMouse = true;
                        tsorcRevamp.NearbySoapstoneMouseDistance = mouseDistance;
                        if (!entity.hidden)
                        {
                            Main.LocalPlayer.AddBuff(ModContent.BuffType<Buffs.StoryTime>(), 30);
                        }
                        if (keepOpen)
                        {
                            entity.timer = 25;
                        }

                        // Only auto-mark as read on proximity if the bubble actually opens.
                        // When AutoOpen is off, read is set on click (see Systems display).
                        if (autoOpen)
                        {
                            entity.read = true;
                        }

                        entity.nearPlayer = true;
                    }
                    // Player proximity is an independent trigger, used only when no soapstone has
                    // claimed the mouse this frame. This is the fix for the button not appearing
                    // while standing right next to a sign: it is no longer gated behind the mouse
                    // latch, so simply being near reveals the button.
                    else if (!tsorcRevamp.NearbySoapstoneMouse && playerInRange)
                    {
                        selectedSoapstone = true;
                        tsorcRevamp.NearbySoapstone = entity;
                        if (!entity.hidden)
                        {
                            Main.LocalPlayer.AddBuff(ModContent.BuffType<Buffs.StoryTime>(), 30);
                        }
                        if (keepOpen)
                        {
                            entity.timer = 25;
                        }

                        if (autoOpen)
                        {
                            entity.read = true;
                        }

                        entity.nearPlayer = true;
                    }
                }


                if (!selectedSoapstone)
                {
                    if (entity.timer > 0)
                    {
                        entity.timer -= 5;

                        if (entity.timer <= 0)
                        {
                            entity.timer = 0;
                            entity.nearPlayer = false;
                            entity.manuallyOpened = false;

                            if (tsorcRevamp.NearbySoapstone == entity)
                            {
                                tsorcRevamp.NearbySoapstone = null;
                            }

                            if (ModContent.GetInstance<tsorcRevampConfig>().HideSoapstones)
                            {
                                entity.hidden = true;
                            }
                        }
                    }
                    else
                    {
                        // Timer was already 0 (button/no-autoopen mode) and player left range.
                        // Clear nearPlayer immediately — without this, nearPlayer stays true
                        // forever since the timer-decrement path never fires.
                        entity.nearPlayer = false;
                        if (tsorcRevamp.NearbySoapstone == entity)
                        {
                            tsorcRevamp.NearbySoapstone = null;
                        }
                    }
                }


                Color ShimmerColor = Color.PapayaWhip;

                if (entity.read)
                {
                    ShimmerColor.R /= 4;
                    ShimmerColor.G /= 4;
                    ShimmerColor.B /= 3;
                }

                // Keep interaction and dismissal active while a read sign's visual is hidden.
                // A sign whose every category is disabled in config can't be selected above, so it is
                // not drawn either; otherwise it shows as a sign that ignores clicks.
                if (entity.visualOpacity > 0f && !categoryDisabled)
                {
                    spriteBatch.Draw(texture, position + zero, new Rectangle(0, 0, (int)textureSize.X, (int)textureSize.Y), ShimmerColor * entity.visualOpacity, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0);
                }
            }
        }
    }
    public class SoapstoneTileEntity : ModTileEntity
    {
        public string text;
        public int textWidth;
        public SoapstoneStyle style;
        public float timer;
        public bool nearPlayer;
        public bool read = false;
        public bool hidden = false;
        // Visual-only client state for the soft distance fade of read soapstones.
        public float visualOpacity;
        public bool visualOpacityInitialized;
        // Comma-separated category tags (story, lore, hint, tutorial, location). Null/empty => hint.
        public string category;
        // Display name for the location banner. Null/empty => no banner.
        public string locationName;
        // Transient UI state (not saved, not synced): true while the player has clicked "Show"
        // and the bubble is sticky. Reset to false when the player dismisses it (mouse moved
        // far from click point, or walked out of range).
        public bool manuallyOpened;
        // Screen-space mouse position when the Show button was clicked. Kept for the grace-period
        // click-jitter check only — NOT used as the long-term dismiss anchor anymore (see
        // cumulativeMouseTravel below for why).
        public Vector2 clickedAtMouse;
        // Player world-X when the Show button was clicked. The message dismisses once the character
        // walks past MANUAL_DISMISS_WALK_DISTANCE from here — independent of the mouse grace.
        public float openedAtPlayerX;
        // Frames remaining after a manual open during which the *mouse-move* dismiss is suppressed,
        // so the click-release cursor motion can't instantly close the message. Does NOT gate the
        // walk dismiss — moving the character should always close it promptly.
        public int manualOpenGraceTimer;
        // Mouse position as of the last frame's check, and the running total of *actual* travel
        // (sum of clamped per-frame deltas) since the grace period ended.
        //
        // This replaced a simpler "distance from the click point" check after field reports (with
        // Debug Mode logging) showed the message closing with the mouse provably untouched: the
        // absolute mouse-distance-from-anchor read a stable ~300px offset that appeared once, right
        // around the click, and never moved again afterward — a one-time shift, not user motion.
        // It correlated with Zoom/UI Scale settings, pointing at Terraria's raw-input-to-logical-pixel
        // conversion (which those settings feed into) occasionally landing on a different value
        // between the frame clickedAtMouse was captured and the frames after, rather than any actual
        // cursor movement. Comparing to a fixed anchor point is inherently vulnerable to exactly that:
        // one bad coordinate read poisons every distance check for the rest of the session.
        //
        // Tracking incremental travel instead is robust to it: a one-time jump contributes at most
        // MOUSE_TRAVEL_PER_FRAME_CAP once, then (since the mouse isn't actually moving) subsequent
        // frame-to-frame deltas are ~0 and the total never climbs further. A genuine "move the mouse
        // away" gesture keeps contributing every frame and still crosses the threshold quickly.
        public Vector2 lastMouseScreen;
        public float cumulativeMouseTravel;
        // Fraction of screen width the mouse must actually travel (cumulative, not anchor-distance)
        // to dismiss the sticky bubble.
        public const float MANUAL_DISMISS_SCREEN_FRACTION = 0.10f;
        // Per-frame cap on how much a single frame's mouse delta can contribute to
        // cumulativeMouseTravel. Real mouse motion across consecutive frames keeps re-contributing
        // and still adds up fast; a single coordinate-space glitch is capped to this and can't alone
        // fake a deliberate move-away.
        public const float MOUSE_TRAVEL_PER_FRAME_CAP = 40f;
        // Horizontal world distance the character must walk from openedAtPlayerX to dismiss.
        public const float MANUAL_DISMISS_WALK_DISTANCE = 16f;
        // Grace frames granted on each manual open (~0.4s at 60fps), mouse dismiss only.
        public const int MANUAL_OPEN_GRACE = 24;

        public override int Hook_AfterPlacement(int i, int j, int type, int style, int direction, int alternate)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                NetMessage.SendTileSquare(Main.myPlayer, i, j, 1, 1);

                //Sync the placement of the tile entity with other clients
                //The "type" parameter refers to the tile type which placed the tile entity, so "Type" (the type of the tile entity) needs to be used here instead
                NetMessage.SendData(MessageID.TileEntityPlacement, -1, -1, null, i, j, Type);
            }

            //ModTileEntity.Place() handles checking if the entity can be placed, then places it for you
            int placedEntity = Place(i, j);
            return placedEntity;
        }


        public override bool IsTileValidForEntity(int x, int y)
        {
            Tile tile = Framing.GetTileSafely(x, y);
            return tile.HasTile && tile.TileType == ModContent.TileType<SoapstoneTile>();
        }

        public override void OnNetPlace()
        {
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.TileEntitySharing, -1, -1, null, ID, Position.X, Position.Y);
        }

        public override void Update()
        {

            if (text == null)
            {
                foreach (SoapstoneMessage cache in SoapstoneMessage.SoapstoneList)
                {
                    if (Position == cache.location)
                    {
                        text = cache.text;
                        break;
                    }
                }
            }
        }

        public override void NetSend(BinaryWriter writer)
        {
            writer.Write(text);
            writer.Write(textWidth);
            writer.Write(read);
            writer.Write(category ?? string.Empty);
            writer.Write(locationName ?? string.Empty);
        }

        public override void NetReceive(BinaryReader reader)
        {
            text = reader.ReadString();
            textWidth = reader.ReadInt32();
            read = reader.ReadBoolean();
            string cat = reader.ReadString();
            category = string.IsNullOrEmpty(cat) ? null : cat;
            string loc = reader.ReadString();
            locationName = string.IsNullOrEmpty(loc) ? null : loc;
        }

        public override void SaveData(TagCompound tag)
        {
            tag.Add("text", text);
            tag.Add("boxWidth", textWidth);
            tag.Add("read", read);
            if (!string.IsNullOrEmpty(category)) tag.Add("category", category);
            if (!string.IsNullOrEmpty(locationName)) tag.Add("locationName", locationName);
        }

        public override void LoadData(TagCompound tag)
        {
            string? saved = tag.GetString("text");
            text = saved;

            int? width = tag.GetInt("boxWidth");
            textWidth = width ?? SoapstoneMessage.DEFAULT_WIDTH;

            bool? dim = tag.GetBool("read");
            read = dim ?? false;

            // category and locationName are re-applied from JSON each world load via BuildSoapstones,
            // but we persist them so they survive even if the JSON file is missing later.
            category = tag.ContainsKey("category") ? tag.GetString("category") : null;
            locationName = tag.ContainsKey("locationName") ? tag.GetString("locationName") : null;
        }

        public static bool HasCategory(string categoryField, string tag)
        {
            if (string.IsNullOrEmpty(categoryField))
                return tag == "hint"; // default
            foreach (string part in categoryField.Split(','))
            {
                if (part.Trim().Equals(tag, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // True iff every category on this entity is currently disabled by config.
        // Hint and location are never disable-able; presence of either is enough to keep the sign live.
        public static bool IsEntirelyDisabled(SoapstoneTileEntity entity, tsorcRevampConfig config)
        {
            string cat = entity.category;
            // No category -> implicit hint -> never disabled.
            if (string.IsNullOrEmpty(cat)) return false;

            bool anyAllowed = false;
            foreach (string part in cat.Split(','))
            {
                string t = part.Trim().ToLowerInvariant();
                bool disabled = t switch
                {
                    "story" => config.DisableStorySoapstones,
                    "lore" => config.DisableLoreSoapstones,
                    "tutorial" => config.DisableTutorialSoapstones,
                    "hint" => false,
                    "location" => false,
                    _ => false, // unknown tag -> treat as allowed
                };
                if (!disabled) { anyAllowed = true; break; }
            }
            return !anyAllowed;
        }

        // Returns the localized "Show X & Y" label for the click-to-open button,
        // built from the entity's category tags.
        public static string BuildShowButtonText(SoapstoneTileEntity entity)
        {
            string cat = entity.category;
            System.Collections.Generic.List<string> parts = new();
            if (string.IsNullOrEmpty(cat))
            {
                parts.Add(Utilities.LangUtils.GetTextValue("UI.TagHint"));
            }
            else
            {
                foreach (string raw in cat.Split(','))
                {
                    string t = raw.Trim().ToLowerInvariant();
                    string display = t switch
                    {
                        "story" => Utilities.LangUtils.GetTextValue("UI.TagStory"),
                        "lore" => Utilities.LangUtils.GetTextValue("UI.TagLore"),
                        "hint" => Utilities.LangUtils.GetTextValue("UI.TagHint"),
                        "tutorial" => Utilities.LangUtils.GetTextValue("UI.TagTutorial"),
                        "location" => Utilities.LangUtils.GetTextValue("UI.TagLocation"),
                        _ => null,
                    };
                    if (display != null && !parts.Contains(display)) parts.Add(display);
                }
                if (parts.Count == 0)
                    parts.Add(Utilities.LangUtils.GetTextValue("UI.TagHint"));
            }

            string joined;
            if (parts.Count == 1) joined = parts[0];
            else if (parts.Count == 2) joined = parts[0] + " & " + parts[1];
            else joined = string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " & " + parts[parts.Count - 1];

            return " " + Utilities.LangUtils.GetTextValue("UI.ShowPrefix") + " " + joined + "  ";
        }
    }
}
