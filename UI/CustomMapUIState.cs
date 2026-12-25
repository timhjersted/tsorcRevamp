using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.UI.Elements;
using Terraria.GameContent.UI.States;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.UI
{
    class CustomMapUIState : UIState, IHaveBackButtonCommand
    {
        // Top to bottom, for stick navigation.
        private readonly List<UIElement> gamepadButtons = new List<UIElement>();

        // IHaveBackButtonCommand: B on a controller does the same as the Back button.
        public UIState PreviousUIState { get; set; }

        public void HandleBackButtonUsage()
        {
            BackButtonPressed(null, null);
        }

        public override void OnActivate()
        {
            GamepadMenus.SelectFirstMainMenuButton(this);
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            base.Draw(spriteBatch);
            GamepadMenus.LinkMainMenuButtons(gamepadButtons);
        }

        public static bool Visible = false;

        bool invalidMap = false;

        tsorcUICenteredTextButton newCustomMap;
        tsorcUICenteredTextButton newRemixMap;
        
        public override void OnInitialize()
        {
            ConstructUI();
        }

        public void ConstructUI()
        {
            RemoveAllChildren();
            gamepadButtons.Clear();
            UIElement mapSelector = new UIElement
            {
                Width = StyleDimension.FromPixels(400f),
                Height = StyleDimension.FromPixels(475f),
                Top = StyleDimension.FromPixels(0f),
                HAlign = 0.5f,
                VAlign = 0.5f,
            };

            tsorcUICenteredTextButton selectorBackground = new tsorcUICenteredTextButton(LangUtils.GetTextValue("UI.SelectWorld"), .425f, true)
            {
                Width = StyleDimension.FromPercent(1f),
                Height = StyleDimension.FromPixels(175),
                Top = StyleDimension.FromPixels(50f),
                TextVAlign = 0.075f,
                BackgroundColor = new Color(33, 43, 79) * 0.8f
            };

            newCustomMap = new tsorcUICenteredTextButton(LangUtils.GetTextValue("UI.TSORCMap"), .425f, true)
            {
                Width = StyleDimension.FromPercent(1f),
                Height = StyleDimension.FromPixels(35),
                Top = StyleDimension.FromPixels(40f),
                HAlign = 0.5f,
                BackgroundColor = new Color(33, 43, 120).MultiplyRGB(Main.DiscoColor * 0.9f)
            };

            newCustomMap.OnMouseOver += HoverCustomMap;
            newCustomMap.OnMouseOut += UnselectCustomMap;
            newCustomMap.OnLeftMouseDown += CustomMapSelected;

            newRemixMap = new tsorcUICenteredTextButton(LangUtils.GetTextValue("UI.TSORCXelvaaRemix"), .425f, true)
            {
                Width = StyleDimension.FromPercent(1f),
                Height = StyleDimension.FromPixels(35),
                Top = StyleDimension.FromPixels(82.5f),
                HAlign = 0.5f,
                BackgroundColor = new Color(33, 43, 120).MultiplyRGB(Main.DiscoColor * 0.9f)
            };

            newRemixMap.OnMouseOver += HoverRemixMap;
            newRemixMap.OnMouseOut += UnselectRemixMap;
            newRemixMap.OnLeftMouseDown += RemixMapSelected;

            tsorcUICenteredTextButton newVanillaMap = new tsorcUICenteredTextButton(LangUtils.GetTextValue("UI.VanillaMap"), .425f, true)
            {
                Width = StyleDimension.FromPercent(1f),
                Height = StyleDimension.FromPixels(35),
                Top = StyleDimension.FromPixels(125f),
                HAlign = 0.5f,
                TextVAlign = 0.5f,
                BackgroundColor = new Color(33, 43, 120)
            };

            newVanillaMap.OnMouseOver += HoverVanillaMap;
            newVanillaMap.OnMouseOut += UnselectVanillaMap;
            newVanillaMap.OnLeftMouseDown += VanillaMapSelected;

            selectorBackground.Append(newCustomMap);
            selectorBackground.Append(newRemixMap);
            selectorBackground.Append(newVanillaMap);

            mapSelector.Append(selectorBackground);
            Append(mapSelector);
            

            tsorcUICenteredTextButton backButton = new tsorcUICenteredTextButton(LangUtils.GetTextValue("UI.Back"), .425f, true)
            {
                Width = StyleDimension.FromPercent(1f),
                Height = StyleDimension.FromPixels(40),
                Top = StyleDimension.FromPixels(227.5f),
                BackgroundColor = new Color(33, 43, 79),
                TextHAlign = 0.5f,

            };

            backButton.OnMouseOver += HoverVanillaMap;
            backButton.OnMouseOut += UnselectBackButton;
            backButton.OnLeftMouseDown += BackButtonPressed;

            mapSelector.Append(backButton);

            gamepadButtons.Add(newCustomMap);
            gamepadButtons.Add(newRemixMap);
            gamepadButtons.Add(newVanillaMap);
            gamepadButtons.Add(backButton);
            Append(mapSelector);
        }

        private void NewCustomMap_OnUpdate(UIElement affectedElement)
        {
            UITextPanel<string> targetPanel = affectedElement as UITextPanel<string>;
        }

        public override void Update(GameTime gameTime)
        {
            newCustomMap.BackgroundColor = new Color(33, 43, 120).MultiplyRGB(Main.DiscoColor * 0.9f);
            if (newCustomMap.IsMouseHovering)
            {
                newCustomMap.BackgroundColor = Main.DiscoColor;
            }

            newRemixMap.BackgroundColor = new Color(33, 43, 120).MultiplyRGB(Main.DiscoColor * 0.9f);
            if (newRemixMap.IsMouseHovering)
            {
                newRemixMap.BackgroundColor = Main.DiscoColor;
            }
        }
        private void HoverCustomMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
            }
        }

        private void HoverRemixMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
            }
        }

        private void HoverVanillaMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);

                targetPanel.BackgroundColor = new Color(73, 94, 171);
                targetPanel.BorderColor = Colors.FancyUIFatButtonMouseOver;

            }
        }

        private void UnselectCustomMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                targetPanel.BorderColor = Color.Black;
            }
        }

        private void UnselectRemixMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                targetPanel.BorderColor = Color.Black;
            }
        }

        private void UnselectVanillaMap(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);

                targetPanel.BackgroundColor = new Color(33, 43, 120);
                targetPanel.BorderColor = Color.Black;
            }
        }

        private void UnselectBackButton(UIMouseEvent evt, UIElement listeningElement)
        {
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            if (targetPanel != null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);

                targetPanel.BackgroundColor = new Color(33, 43, 79);
                targetPanel.BorderColor = Color.Black;
            }
        }

        private void VanillaMapSelected(UIMouseEvent evt, UIElement listeningElement)
        {
            SoundEngine.PlaySound(SoundID.MenuOpen);
            Main.MenuUI.SetState(new UIWorldCreation());
        }
        private void CustomMapSelected(UIMouseEvent evt, UIElement listeningElement)
        {
            SoundEngine.PlaySound(SoundID.MenuOpen);
            UITextPanel<string> targetPanel = evt.Target as UITextPanel<string>;

            char separator = Path.DirectorySeparatorChar;

            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";

            string baseMapFileName = separator + "tsorcBaseMap.wld";
            string userMapFileName = separator +  "TheStoryofRedCloud.wld";
            string worldsFolder = Main.SavePath + separator + "Worlds";

            // Beta players (opted in by the auto-updater) get the beta world template instead of the stable one.
            bool betaOptedIn = File.Exists(dataDir + separator + BetaUpdater.OptInFileName);
            bool betaTemplateExists = File.Exists(dataDir + separator + BetaUpdater.BetaMapTemplateFileName);

            if (betaOptedIn && betaTemplateExists)
            {
                baseMapFileName = separator + BetaUpdater.BetaMapTemplateFileName;
            }

            Mod mod = ModContent.GetInstance<tsorcRevamp>();
            tsorcRevamp thisMod = (tsorcRevamp)mod;
            if (!thisMod.IsMapInvalid(dataDir + baseMapFileName))
            {
                if (File.Exists(dataDir + baseMapFileName))
                {
                    if (!File.Exists(worldsFolder + userMapFileName))
                    {
                        FileInfo fileToCopy = new FileInfo(dataDir + baseMapFileName);
                        mod.Logger.Info("Attempting to copy world.");

                        try
                        {
                            string copiedWorldPath = worldsFolder + userMapFileName;
                            fileToCopy.CopyTo(copiedWorldPath, false);
                            tsorcRevamp.StampWorldFileAsCreatedNow(copiedWorldPath, mod.Logger);
                        }
                        catch (System.Security.SecurityException e)
                        {
                            mod.Logger.Warn("World copy failed ({0}). Try again with administrator privileges?", e);
                        }
                        catch (Exception e)
                        {
                            mod.Logger.Warn("World copy failed ({0}).", e);
                        }
                    }
                    else
                    {
                        mod.Logger.Info("World already exists. Making renamed copy.");
                        FileInfo fileToCopy = new FileInfo(dataDir + baseMapFileName);
                        try
                        {
                            string newFileName;
                            bool validName = false;
                            int worldCount = 1;
                            do
                            {
                                newFileName = separator + "TheStoryOfRedCloud_" + worldCount.ToString() + ".wld";
                                if (File.Exists(worldsFolder + newFileName))
                                {
                                    worldCount++;
                                    if (worldCount > 255)
                                    {
                                        mod.Logger.Warn("World copy failed, too many copies.");
                                    }
                                }
                                else
                                {
                                    validName = true;
                                }
                            } while (!validName);

                            string copiedWorldPath = worldsFolder + newFileName;
                            fileToCopy.CopyTo(copiedWorldPath, false);
                            tsorcRevamp.StampWorldFileAsCreatedNow(copiedWorldPath, mod.Logger);
                        }
                        catch (System.Security.SecurityException e)
                        {
                            mod.Logger.Warn("World copy failed ({0}). Try again with administrator privileges?", e);
                        }
                        catch (Exception e)
                        {
                            mod.Logger.Warn("World copy failed ({0}).", e);
                        }
                    }
                }

                Main.OpenWorldSelectUI();
            }
            else
            {
                System.Windows.Forms.MessageBox.Show(LangUtils.GetTextValue("UI.TSORCMapFailed"), "TSORC: Map Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                //targetPanel.SetText("Error: Map missing or corrupted!\nVisit our discord for help: discord.gg/UGE6Mstrgz");
            }

        }

        private void RemixMapSelected(UIMouseEvent evt, UIElement listeningElement)
        {
            SoundEngine.PlaySound(SoundID.MenuOpen);

            char separator = Path.DirectorySeparatorChar;

            string dataDir = Main.SavePath + separator + "ModConfigs" + separator + "tsorcRevampData";

            string remixMapFileName = separator + "tsorc-xelvaa-remix.wld";
            string userRemixMapFileName = separator + "TheStoryofRedCloudXelvaaRemix.wld";
            string worldsFolder = Main.SavePath + separator + "Worlds";

            Mod mod = ModContent.GetInstance<tsorcRevamp>();
            tsorcRevamp thisMod = (tsorcRevamp)mod;

            if (!thisMod.IsMapInvalid(dataDir + remixMapFileName))
            {
                if (File.Exists(dataDir + remixMapFileName))
                {
                    if (!File.Exists(worldsFolder + userRemixMapFileName))
                    {
                        FileInfo fileToCopy = new FileInfo(dataDir + remixMapFileName);
                        mod.Logger.Info("Attempting to copy remix world.");

                        try
                        {
                            string copiedWorldPath = worldsFolder + userRemixMapFileName;
                            fileToCopy.CopyTo(copiedWorldPath, false);
                            tsorcRevamp.StampWorldFileAsCreatedNow(copiedWorldPath, mod.Logger);
                        }
                        catch (System.Security.SecurityException e)
                        {
                            mod.Logger.Warn("World copy failed ({0}). Try again with administrator privileges?", e);
                        }
                        catch (Exception e)
                        {
                            mod.Logger.Warn("World copy failed ({0}).", e);
                        }
                    }
                    else
                    {
                        mod.Logger.Info("Remix world already exists. Making renamed copy.");
                        FileInfo fileToCopy = new FileInfo(dataDir + remixMapFileName);
                        try
                        {
                            string newFileName;
                            bool validName = false;
                            int worldCount = 1;
                            do
                            {
                                newFileName = separator + "TheStoryOfRedCloudXelvaaRemix_" + worldCount.ToString() + ".wld";
                                if (File.Exists(worldsFolder + newFileName))
                                {
                                    worldCount++;
                                    if (worldCount > 255)
                                    {
                                        mod.Logger.Warn("World copy failed, too many copies.");
                                    }
                                }
                                else
                                {
                                    validName = true;
                                }
                            } while (!validName);

                            string copiedWorldPath = worldsFolder + newFileName;
                            fileToCopy.CopyTo(copiedWorldPath, false);
                            tsorcRevamp.StampWorldFileAsCreatedNow(copiedWorldPath, mod.Logger);
                        }
                        catch (System.Security.SecurityException e)
                        {
                            mod.Logger.Warn("World copy failed ({0}). Try again with administrator privileges?", e);
                        }
                        catch (Exception e)
                        {
                            mod.Logger.Warn("World copy failed ({0}).", e);
                        }
                    }
                }

                Main.OpenWorldSelectUI();
            }
            else
            {
                System.Windows.Forms.MessageBox.Show(LangUtils.GetTextValue("UI.TSORCRemixMapFailed"), "TSORC: Remix Map Download Failure!", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BackButtonPressed(UIMouseEvent evt, UIElement listeningElement)
        {
            SoundEngine.PlaySound(SoundID.MenuClose);
            Main.OpenWorldSelectUI();
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            base.DrawSelf(spriteBatch);
        }

    }


    internal class tsorcUICenteredTextButton : UITextPanel<string>
    {

        internal string UIText;

        public tsorcUICenteredTextButton(string text, float textScale, bool large = false) : base("", textScale, large)
        {
            UIText = text;
        }

        public float TextVAlign = 0.5f;

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            base.DrawSelf(spriteBatch);

            DrawText(spriteBatch);
        }



        new void DrawText(SpriteBatch spriteBatch)
        {
            CalculatedStyle innerDimensions = GetInnerDimensions();
            Vector2 pos = innerDimensions.Position();
            if (_isLarge)
            {
                pos.Y -= 15f * _textScale * _textScale;
            }
            else
            {
                pos.Y -= 2f * _textScale;
            }

            //Purely to get the proper string sizing
            SetText(UIText);
            Vector2 textDims = TextSize;
            SetText("");

            pos.X += (innerDimensions.Width - textDims.X) * TextHAlign;
            pos.Y += (innerDimensions.Height - textDims.Y) * TextVAlign;

            if (_isLarge)
            {
                Utils.DrawBorderStringBig(spriteBatch, UIText, pos, _color, _textScale);
            }
            else
            {
                Utils.DrawBorderString(spriteBatch, UIText, pos, _color, _textScale);
            }
        }
    }
}