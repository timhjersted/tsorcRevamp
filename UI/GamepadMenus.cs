using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.Graphics.Capture;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.UI.Gamepad;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.UI
{
    // Stick navigation for the mod's own menus, built on vanilla's menu navigator. Every button is a numbered point and
    // vanilla moves the real cursor onto the selected point, so A is an ordinary left click on whatever is there.
    // All of it is input for the local player; the menus' own code does any syncing.
    public class GamepadMenus : ModSystem
    {
        private class GamepadMenu
        {
            public int PageId;
            public int FirstPoint;
            public int MaxButtons;

            // False for buttons that are simply part of the inventory: they never grab the selection.
            public bool SelectOnOpen = true;

            public Func<bool> IsOpen;
            public Action<List<Rectangle>> AddButtons;

            // Back sends an item straight to the other side, on the first QuickMoveCount buttons.
            public Action<int> QuickMove;
            public int QuickMoveCount;

            // This tick's buttons in UI-scaled pixels. A button's point is FirstPoint + its index here.
            public readonly List<Rectangle> Buttons = new List<Rectangle>();
            public bool WasOpen;
            public int ReturnPoint = -1;
        }

        // Vanilla uses pages up to 1005 and points up to 15000.
        private const int FirstPageId = 7100;
        private const int FirstPointId = 71000;
        private const int PointsPerMenu = 100;

        private const int VanillaInventoryPage = 0;
        private const int VanillaCoinPage = 1;
        private const int VanillaAmmoPage = 2;
        private const int VanillaEquipmentPage = 8;
        private const int VanillaChatPage = 1003;
        private const int FirstMainMenuPoint = 3002;

        // Inventory points on the outer edge, where our menus can be next: right of the hotbar and ammo, and below the
        // bottom row (300, 309 and 310 are the trash and quick stack buttons).
        private static readonly int[] InventoryRightEdge = { 9, 54, 55, 56, 57 };
        private static readonly int[] InventoryBottomEdge = { 40, 41, 42, 43, 44, 45, 46, 300, 309, 310 };

        // Back to front: the last open one is the top menu. Null until registered.
        private static GamepadMenu[] menus;
        private static GamepadMenu bonfireMenu;
        private static GamepadMenu slotsMenu;
        private static GamepadMenu storageMenu;
        private static GamepadMenu offerMenu;

        // Vanilla links pointed at our menus this tick, with what they were before.
        private static readonly List<(UILinkPoint Point, bool IsRight, int Original)> changedLinks = new();

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            MethodInfo availableGetter = typeof(UILinkPointNavigator).GetProperty(nameof(UILinkPointNavigator.Available)).GetGetMethod();
            MonoModHooks.Add(availableGetter, (Func<Func<bool>, bool>)AvailableWithoutInventory);
            On_UILinkPointNavigator.GoToDefaultPage += GoToTopMenu;
            On_Player.ToggleInv += CloseTopMenu;
        }

        public override void PostSetupContent()
        {
            if (Main.dedServ)
            {
                return;
            }

            // The navigator reads its page tables on the main thread, and mods load on another one.
            Main.QueueMainThreadAction(RegisterMenus);
        }

        public override void Unload()
        {
            if (Main.dedServ)
            {
                return;
            }

            Main.QueueMainThreadAction(UnregisterMenus);
        }

        private static void RegisterMenus()
        {
            tsorcRevamp mod = ModContent.GetInstance<tsorcRevamp>();

            bonfireMenu = new GamepadMenu
            {
                MaxButtons = 5,
                // With a piggy bank or safe open, the chest takes over until the inventory closes.
                IsOpen = () => CanNavigate() && BonfireUIState.Visible && Main.LocalPlayer.talkNPC == -1 && Main.LocalPlayer.sign == -1
                    && !(Main.playerInventory && Main.LocalPlayer.chest != -1),
                AddButtons = buttons => mod.BonfireUIState.AddGamepadButtons(buttons)
            };

            slotsMenu = new GamepadMenu
            {
                MaxButtons = 3,
                SelectOnOpen = false,
                IsOpen = () => CanNavigate() && Main.playerInventory,
                AddButtons = buttons => Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>().AddGamepadButtons(buttons)
            };

            GamepadMenu heraldMenu = new GamepadMenu
            {
                MaxButtons = 2,
                IsOpen = () => CanNavigate() && Main.playerInventory && mod.EmeraldHeraldUserInterface.CurrentState is EmeraldHeraldUI,
                AddButtons = buttons => ((EmeraldHeraldUI)mod.EmeraldHeraldUserInterface.CurrentState).AddGamepadButtons(buttons)
            };

            GamepadMenu potionBagMenu = new GamepadMenu
            {
                MaxButtons = PotionBagUIState.POTION_BAG_SIZE,
                IsOpen = () => CanNavigate() && Main.playerInventory && PotionBagUIState.Visible,
                AddButtons = buttons => ((PotionBagUIState)mod.PotionBagUserInterface.CurrentState).AddGamepadButtons(buttons),
                // The bag's own shift-click move. Called directly, because a real shift-click trashes what doesn't fit.
                QuickMove = index =>
                {
                    tsorcRevampPlayer modPlayer = Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>();
                    modPlayer.ShiftClickSlot(modPlayer.PotionBagItems, ItemSlot.Context.InventoryItem, index);
                },
                QuickMoveCount = PotionBagUIState.POTION_BAG_SIZE
            };

            storageMenu = new GamepadMenu
            {
                MaxButtons = 50,
                IsOpen = () => CanNavigate() && Main.playerInventory && StorageUIState.Visible && StorageUIState.Instance != null,
                AddButtons = buttons => StorageUIState.Instance.AddGamepadButtons(buttons),
                QuickMove = index => StorageUIState.Instance.QuickMove(index),
                QuickMoveCount = StorageUIState.VISIBLE_SLOTS
            };

            GamepadMenu reinforcementMenu = new GamepadMenu
            {
                MaxButtons = 3,
                IsOpen = () => CanNavigate() && Main.playerInventory && WeaponReinforcementUIState.Visible,
                AddButtons = buttons => mod.WeaponReinforcementUI.AddGamepadButtons(buttons),
                QuickMove = index => mod.WeaponReinforcementUI.ReturnSlottedItem(),
                QuickMoveCount = 1
            };

            offerMenu = new GamepadMenu
            {
                MaxButtons = 2,
                IsOpen = () => CanNavigate() && ControllerLayoutOffer.Visible && !Main.playerInventory,
                AddButtons = ControllerLayoutOffer.AddGamepadButtons
            };

            GamepadMenu[] newMenus = { bonfireMenu, slotsMenu, heraldMenu, potionBagMenu, storageMenu, reinforcementMenu, offerMenu };

            for (int i = 0; i < newMenus.Length; i++)
            {
                GamepadMenu menu = newMenus[i];
                menu.PageId = FirstPageId + i;
                menu.FirstPoint = FirstPointId + i * PointsPerMenu;

                UILinkPage page = new UILinkPage();
                for (int j = 0; j < menu.MaxButtons; j++)
                {
                    int pointId = menu.FirstPoint + j;
                    page.LinkMap.Add(pointId, new UILinkPoint(pointId, true, -3, -4, -1, -2));
                }

                page.IsValidEvent += menu.IsOpen;
                page.CanEnterEvent += menu.IsOpen;
                page.OnSpecialInteracts += () => GetHints(menu);
                page.DefaultPoint = menu.FirstPoint;
                page.PageOnLeft = VanillaInventoryPage;
                page.PageOnRight = VanillaInventoryPage;

                if (menu == slotsMenu)
                {
                    page.PageOnLeft = VanillaAmmoPage;
                    page.PageOnRight = VanillaEquipmentPage;
                }

                if (menu == offerMenu)
                {
                    // It has to be answered, so L2 / R2 lead nowhere.
                    page.PageOnLeft = -1;
                    page.PageOnRight = -1;
                }

                if (menu == storageMenu)
                {
                    // L2 / R2 turn the tabs here instead of leaving the menu.
                    page.PageOnLeft = -1;
                    page.PageOnRight = -1;
                    page.OnPageMoveAttempt += direction => StorageUIState.Instance.StepTab(direction);

                    // The navigator reports -1 for up and -2 for down where a point has no neighbour.
                    page.ReachEndEvent += (pointId, end) =>
                    {
                        if (end == -1)
                        {
                            StorageUIState.Instance.ScrollRows(-1);
                        }
                        else if (end == -2)
                        {
                            StorageUIState.Instance.ScrollRows(1);
                        }
                    };
                }

                UILinkPointNavigator.RegisterPage(page, menu.PageId, automatedDefault: false);
            }

            UILinkPointNavigator.Pages[VanillaInventoryPage].UpdateEvent += LinkInventoryToMenus;
            UILinkPointNavigator.Pages[VanillaCoinPage].UpdateEvent += LinkInventoryToMenus;
            UILinkPointNavigator.Pages[VanillaAmmoPage].UpdateEvent += LinkInventoryToMenus;
            menus = newMenus;
        }

        private static void UnregisterMenus()
        {
            if (menus == null)
            {
                return;
            }

            RestoreInventoryLinks();
            UILinkPointNavigator.Pages[VanillaInventoryPage].UpdateEvent -= LinkInventoryToMenus;
            UILinkPointNavigator.Pages[VanillaCoinPage].UpdateEvent -= LinkInventoryToMenus;
            UILinkPointNavigator.Pages[VanillaAmmoPage].UpdateEvent -= LinkInventoryToMenus;

            foreach (GamepadMenu menu in menus)
            {
                // The navigator looks both of these up without checking that they still exist.
                if (UILinkPointNavigator.CurrentPage == menu.PageId)
                {
                    UILinkPointNavigator.CurrentPage = VanillaInventoryPage;
                }
                if (UILinkPointNavigator.OldPage == menu.PageId)
                {
                    UILinkPointNavigator.OldPage = VanillaInventoryPage;
                }

                UILinkPointNavigator.Pages.Remove(menu.PageId);
                for (int i = 0; i < menu.MaxButtons; i++)
                {
                    UILinkPointNavigator.Points.Remove(menu.FirstPoint + i);
                }
            }

            menus = null;
            bonfireMenu = null;
            slotsMenu = null;
            storageMenu = null;
            offerMenu = null;
        }

        // False while a full-screen vanilla window covers our menus.
        private static bool CanNavigate()
        {
            return !Main.gameMenu && !Main.ingameOptionsWindow && !Main.inFancyUI && !Main.mapFullscreen
                && !Main.hairWindow && !Main.clothesWindow && !Main.LocalPlayer.dead;
        }

        // The bonfire menu and the controller layout offer open without the inventory, which vanilla doesn't count as a
        // menu. Without this the controller stays in play mode there.
        private static bool AvailableWithoutInventory(Func<bool> orig)
        {
            if (orig())
            {
                return true;
            }

            return menus != null && (bonfireMenu.IsOpen() || offerMenu.IsOpen());
        }

        // Vanilla picks the page to start on. Where it would pick the inventory or the NPC chat, start on our top menu.
        private static void GoToTopMenu(On_UILinkPointNavigator.orig_GoToDefaultPage orig, int specialFlag)
        {
            orig(specialFlag);

            int vanillaPage = UILinkPointNavigator.CurrentPage;
            if (menus == null || (vanillaPage != VanillaInventoryPage && vanillaPage != VanillaChatPage))
            {
                return;
            }

            for (int i = menus.Length - 1; i >= 0; i--)
            {
                if (menus[i].SelectOnOpen && menus[i].IsOpen())
                {
                    UILinkPointNavigator.CurrentPage = menus[i].PageId;
                    return;
                }
            }
        }

        // B on a controller closes one thing per press: vanilla's windows, then our top menu, then the inventory.
        private static void CloseTopMenu(On_Player.orig_ToggleInv orig, Player self)
        {
            bool vanillaWindowOpen = Main.mapFullscreen || PlayerInput.InBuildingMode || Main.ingameOptionsWindow
                || Main.inFancyUI || CaptureManager.Instance.Active;

            if (menus == null || !PlayerInput.UsingGamepadUI || self.whoAmI != Main.myPlayer || vanillaWindowOpen)
            {
                orig(self);
                return;
            }

            if (offerMenu.IsOpen())
            {
                ControllerLayoutOffer.Answer(useLayout: false);
                PlayerInput.LockGamepadButtons("Inventory");
            }
            else if (WeaponReinforcementUIState.Visible)
            {
                WeaponReinforcementUIState.Close();
            }
            else if (StorageUIState.Visible)
            {
                tsorcRevampPlayer.ToggleStorage();
            }
            else if (PotionBagUIState.Visible)
            {
                PotionBagUIState.Visible = false;
                SoundEngine.PlaySound(SoundID.MenuClose);
            }
            else if (bonfireMenu.IsOpen() && !Main.playerInventory)
            {
                BonfireUIState.Visible = false;
                SoundEngine.PlaySound(SoundID.MenuClose);

                // Play mode starts next tick, where the same button rolls or grapples. Ignore it until it is let go.
                PlayerInput.LockGamepadButtons("Inventory");
            }
            else
            {
                orig(self);
            }
        }

        // Runs after the controller is read and before the navigator moves, so links and positions are always current.
        public override void PostUpdateInput()
        {
            if (Main.dedServ || menus == null)
            {
                return;
            }

            RestoreInventoryLinks();

            TriggersSet current = PlayerInput.Triggers.Current;
            TriggersSet justPressed = PlayerInput.Triggers.JustPressed;

            foreach (GamepadMenu menu in menus)
            {
                menu.Buttons.Clear();
                if (menu.IsOpen())
                {
                    menu.AddButtons(menu.Buttons);
                }
            }

            // Closed menus first, so one closing as another opens ends on the new one.
            foreach (GamepadMenu menu in menus)
            {
                bool justClosed = menu.WasOpen && menu.Buttons.Count == 0;
                if (!justClosed)
                {
                    continue;
                }
                menu.WasOpen = false;

                bool wasSelected = UILinkPointNavigator.InUse && UILinkPointNavigator.CurrentPage == menu.PageId;
                if (!wasSelected || !UILinkPointNavigator.Available)
                {
                    continue;
                }

                // Back to the button that opened it, if that is still there.
                bool canReturn = UILinkPointNavigator.Points.TryGetValue(menu.ReturnPoint, out UILinkPoint returnPoint)
                    && UILinkPointNavigator.Pages[returnPoint.Page].IsValid();
                if (canReturn)
                {
                    UILinkPointNavigator.ChangePoint(menu.ReturnPoint);
                }
                else
                {
                    UILinkPointNavigator.GoToDefaultPage();
                    UILinkPointNavigator.ProcessChanges();
                }
            }

            foreach (GamepadMenu menu in menus)
            {
                bool justOpened = !menu.WasOpen && menu.Buttons.Count > 0;
                if (!justOpened)
                {
                    continue;
                }
                menu.WasOpen = true;
                menu.ReturnPoint = -1;

                // Opened from play: the navigator isn't running yet and GoToTopMenu picks the page when it starts.
                if (menu.SelectOnOpen && UILinkPointNavigator.InUse)
                {
                    menu.ReturnPoint = UILinkPointNavigator.CurrentPoint;
                    UILinkPointNavigator.ChangePoint(menu.FirstPoint);
                }

                // The cursor only follows the selected point once this is set, normally by the first stick movement.
                if (menu.SelectOnOpen && PlayerInput.UsingGamepad)
                {
                    current.UsedMovementKey = true;
                }
            }

            // Potion Bag slots draw through vanilla's slot code as "slot 0" and drag the first hotbar point along with them.
            // Its true place shares a column with slot 10 and a row with slot 1.
            float firstColumnX = UILinkPointNavigator.Points[10].Position.X;
            float firstRowY = UILinkPointNavigator.Points[1].Position.Y;
            UILinkPointNavigator.Points[0].Position = new Vector2(firstColumnX, firstRowY);

            LinkButtons();

            if (!PlayerInput.UsingGamepadUI)
            {
                return;
            }

            // Map markers: the left stick pans the map and the right one aims, so R1 / X step through the five markers.
            if (Main.mapFullscreen && MapMarkersUIState.Visible)
            {
                int markerStep = justPressed.SmartCursor.ToInt() - justPressed.Grapple.ToInt();
                if (markerStep != 0)
                {
                    // -1 is "none selected", so there is one more state than there are markers.
                    int stateCount = MapMarkersUIState.BUTTON_COUNT + 1;
                    int selectedState = tsorcRevamp.MarkerSelected + 1;
                    tsorcRevamp.MarkerSelected = (selectedState + markerStep + stateCount) % stateCount - 1;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                }
            }

            bool openWithoutInventory = bonfireMenu.Buttons.Count > 0 || offerMenu.Buttons.Count > 0;
            if (openWithoutInventory && !Main.playerInventory)
            {
                // Vanilla only lets the D-pad navigate with the inventory open.
                current.Up |= current.MenuUp;
                current.Down |= current.MenuDown;
                current.Left |= current.MenuLeft;
                current.Right |= current.MenuRight;
                if (current.MenuUp || current.MenuDown || current.MenuLeft || current.MenuRight)
                {
                    current.UsedMovementKey = true;
                }

                // A pressed before the cursor reaches the panel would swing the weapon.
                Main.LocalPlayer.mouseInterface = true;
            }

            foreach (GamepadMenu menu in menus)
            {
                bool isSelected = UILinkPointNavigator.InUse && UILinkPointNavigator.CurrentPage == menu.PageId && menu.Buttons.Count > 0;
                if (!isSelected)
                {
                    continue;
                }

                // The selected button can disappear, such as the Herald's once the slot is emptied.
                int selectedIndex = UILinkPointNavigator.CurrentPoint - menu.FirstPoint;
                if (selectedIndex >= menu.Buttons.Count)
                {
                    UILinkPointNavigator.ChangePoint(menu.FirstPoint);
                }
                else if (justPressed.SmartSelect && selectedIndex < menu.QuickMoveCount && Main.mouseItem.IsAir)
                {
                    menu.QuickMove(selectedIndex);
                }
                return;
            }
        }

        // Puts every button's point on screen and links it to the nearest button each way: in its own menu if there is one,
        // otherwise in another open menu or the inventory.
        private static void LinkButtons()
        {
            foreach (GamepadMenu menu in menus)
            {
                for (int i = 0; i < menu.Buttons.Count; i++)
                {
                    Rectangle button = menu.Buttons[i];
                    UILinkPoint point = UILinkPointNavigator.Points[menu.FirstPoint + i];
                    UILinkPointNavigator.SetPosition(point.ID, button.Center.ToVector2());

                    point.Unlink();
                    point.Left = FindNeighbour(button, -1, 0, menu, point.Left);
                    point.Right = FindNeighbour(button, 1, 0, menu, point.Right);
                    point.Up = FindNeighbour(button, 0, -1, menu, point.Up);
                    point.Down = FindNeighbour(button, 0, 1, menu, point.Down);
                }
            }

            // The ammo column wrapped round to the left side before these slots took its place on the right edge.
            for (int i = 0; i < slotsMenu.Buttons.Count; i++)
            {
                UILinkPoint slotPoint = UILinkPointNavigator.Points[slotsMenu.FirstPoint + i];
                if (slotPoint.Right < 0)
                {
                    slotPoint.Right = 0;
                }
            }

            // Pushing past the top or bottom row scrolls while there is more to see. Unlinked edges raise ReachEndEvent.
            if (storageMenu.Buttons.Count > 0)
            {
                const int LastRowStart = StorageUIState.VISIBLE_SLOTS - StorageUIState.COLUMNS;

                for (int i = 0; i < StorageUIState.COLUMNS; i++)
                {
                    if (StorageUIState.Instance.CanScroll(-1))
                    {
                        UILinkPointNavigator.Points[storageMenu.FirstPoint + i].Up = -1;
                    }
                    if (StorageUIState.Instance.CanScroll(1))
                    {
                        UILinkPointNavigator.Points[storageMenu.FirstPoint + LastRowStart + i].Down = -2;
                    }
                }
            }

            // L2 / R2 go to the inventory, which only exists while it is open.
            int bonfireSidePage = -1;
            if (Main.playerInventory)
            {
                bonfireSidePage = VanillaInventoryPage;
            }
            UILinkPointNavigator.Pages[bonfireMenu.PageId].PageOnLeft = bonfireSidePage;
            UILinkPointNavigator.Pages[bonfireMenu.PageId].PageOnRight = bonfireSidePage;
        }

        // Returns the point to travel to, or noNeighbour. A null ownMenu searches only our menus, from an inventory slot.
        private static int FindNeighbour(Rectangle from, int stepX, int stepY, GamepadMenu ownMenu, int noNeighbour)
        {
            int nearestPoint = noNeighbour;
            float nearestScore = float.MaxValue;

            if (ownMenu != null)
            {
                for (int i = 0; i < ownMenu.Buttons.Count; i++)
                {
                    float score = TravelScore(from, ownMenu.Buttons[i], stepX, stepY);
                    if (score < nearestScore)
                    {
                        nearestScore = score;
                        nearestPoint = ownMenu.FirstPoint + i;
                    }
                }

                if (nearestScore < float.MaxValue)
                {
                    return nearestPoint;
                }
            }

            foreach (GamepadMenu menu in menus)
            {
                if (menu == ownMenu)
                {
                    continue;
                }

                for (int i = 0; i < menu.Buttons.Count; i++)
                {
                    float score = TravelScore(from, menu.Buttons[i], stepX, stepY);
                    if (score < nearestScore)
                    {
                        nearestScore = score;
                        nearestPoint = menu.FirstPoint + i;
                    }
                }
            }

            if (ownMenu == null || !Main.playerInventory)
            {
                return nearestPoint;
            }

            // Points 0-57 are the inventory, coins and ammo, 400-439 an open chest.
            for (int pointId = 0; pointId < 440; pointId++)
            {
                bool isInventory = pointId < 58 || pointId == 300 || pointId == 309 || pointId == 310;
                bool isOpenChest = pointId >= 400 && Main.LocalPlayer.chest != -1;
                if (!isInventory && !isOpenChest)
                {
                    continue;
                }

                float score = TravelScore(from, GetInventorySlot(pointId), stepX, stepY);
                if (score < nearestScore)
                {
                    nearestScore = score;
                    nearestPoint = pointId;
                }
            }

            return nearestPoint;
        }

        // Lower is nearer. MaxValue means "to" isn't in that direction.
        private static float TravelScore(Rectangle from, Rectangle to, int stepX, int stepY)
        {
            float forwardGap;
            float sideGap;
            float centreOffset;

            if (stepX != 0)
            {
                forwardGap = to.Left - from.Right;
                if (stepX < 0)
                {
                    forwardGap = from.Left - to.Right;
                }
                sideGap = Math.Max(0, Math.Max(to.Top - from.Bottom, from.Top - to.Bottom));
                centreOffset = Math.Abs(to.Center.Y - from.Center.Y);
            }
            else
            {
                forwardGap = to.Top - from.Bottom;
                if (stepY < 0)
                {
                    forwardGap = from.Top - to.Bottom;
                }
                sideGap = Math.Max(0, Math.Max(to.Left - from.Right, from.Left - to.Right));
                centreOffset = Math.Abs(to.Center.X - from.Center.X);
            }

            // Neighbours may overlap by a few pixels. Anything further to the side than it is ahead is another direction,
            // with 24 px of slack for small gaps.
            const float AllowedOverlap = 4f;
            const float SideSlack = 24f;
            forwardGap = Math.Max(forwardGap + AllowedOverlap, -1f);
            if (forwardGap < 0f || sideGap > forwardGap + SideSlack)
            {
                return float.MaxValue;
            }

            // Being in line matters most, then distance. The centre only settles ties beside wide buttons.
            return forwardGap + sideGap * 4f + centreOffset * 0.5f;
        }

        // Vanilla stores a point three quarters of the way into its slot, in real pixels. Slots are 44 px at 0.85 scale.
        private static Rectangle GetInventorySlot(int pointId)
        {
            Vector2 position = UILinkPointNavigator.Points[pointId].Position / Main.UIScale;
            return new Rectangle((int)position.X - 33, (int)position.Y - 33, 44, 44);
        }

        // Runs when vanilla refreshes its inventory pages, which resets some of these links, and before the stick is read.
        private static void LinkInventoryToMenus()
        {
            RestoreInventoryLinks();

            if (!Main.playerInventory)
            {
                return;
            }

            foreach (int pointId in InventoryRightEdge)
            {
                UILinkPoint point = UILinkPointNavigator.Points[pointId];
                int original = point.Right;
                int target = FindNeighbour(GetInventorySlot(pointId), 1, 0, null, original);
                if (target != original)
                {
                    changedLinks.Add((point, true, original));
                    point.Right = target;
                }
            }

            // An open chest or shop sits right below the inventory and keeps vanilla's links.
            if (Main.LocalPlayer.chest != -1 || Main.npcShop != 0)
            {
                return;
            }

            foreach (int pointId in InventoryBottomEdge)
            {
                UILinkPoint point = UILinkPointNavigator.Points[pointId];
                int original = point.Down;
                int target = FindNeighbour(GetInventorySlot(pointId), 0, 1, null, original);
                if (target != original)
                {
                    changedLinks.Add((point, false, original));
                    point.Down = target;
                }
            }
        }

        private static void RestoreInventoryLinks()
        {
            foreach ((UILinkPoint point, bool isRight, int original) in changedLinks)
            {
                if (isRight)
                {
                    point.Right = original;
                }
                else
                {
                    point.Down = original;
                }
            }
            changedLinks.Clear();
        }

        // The button hints along the bottom of the screen, in vanilla's wording where it has some.
        private static string GetHints(GamepadMenu menu)
        {
            Dictionary<string, List<string>> buttons = PlayerInput.ProfileGamepadUI.KeyStatus;
            const int SelectText = 53;
            const int CloseText = 56;

            string hints = PlayerInput.BuildCommand(Lang.misc[SelectText].Value, false, buttons["MouseLeft"]);

            int selectedIndex = UILinkPointNavigator.CurrentPoint - menu.FirstPoint;
            if (selectedIndex < menu.QuickMoveCount && Main.mouseItem.IsAir)
            {
                hints += PlayerInput.BuildCommand(LangUtils.GetTextValue("UI.GamepadMenus.QuickMove"), false, buttons["SmartSelect"]);
            }

            if (menu == storageMenu)
            {
                hints += PlayerInput.BuildCommand(LangUtils.GetTextValue("UI.GamepadMenus.ChangeTab"), false, buttons["HotbarMinus"], buttons["HotbarPlus"]);
            }

            hints += PlayerInput.BuildCommand(Lang.misc[CloseText].Value, true, buttons["Inventory"]);
            return hints;
        }

        // For main menu screens, called every draw: lists their buttons top to bottom on vanilla's main menu page and makes
        // B call the screen's HandleBackButtonUsage.
        internal static void LinkMainMenuButtons(IReadOnlyList<UIElement> buttons)
        {
            const int CallBackButtonHandler = 7;
            UILinkPointNavigator.Shortcuts.BackButtonCommand = CallBackButtonHandler;

            for (int i = 0; i < buttons.Count; i++)
            {
                UILinkPoint point = UILinkPointNavigator.Points[FirstMainMenuPoint + i];
                UILinkPointNavigator.SetPosition(point.ID, buttons[i].GetDimensions().Center());

                point.Unlink();
                if (i > 0)
                {
                    point.Up = point.ID - 1;
                }
                if (i < buttons.Count - 1)
                {
                    point.Down = point.ID + 1;
                }
            }
        }

        // The last screen may have left a point selected that the new one doesn't use. Screens are also activated once
        // while the mod loads, before they are shown.
        internal static void SelectFirstMainMenuButton(UIState screen)
        {
            if (PlayerInput.UsingGamepadUI && Main.MenuUI.CurrentState == screen)
            {
                UILinkPointNavigator.ChangePoint(FirstMainMenuPoint);
            }
        }
    }
}
