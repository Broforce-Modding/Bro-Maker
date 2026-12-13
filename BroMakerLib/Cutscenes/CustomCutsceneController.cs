using System;
using System.Collections;
using BroMakerLib.Extensions;
using BroMakerLib.Loggers;
using RocketLib;
using UnityEngine;

namespace BroMakerLib.Cutscenes
{
    public static class CustomCutsceneController
    {
        public static bool willLoadCustomCutscene = false;
        public static bool finishCampaignAfterCutscene = false;
        public static CustomIntroCutscene cutsceneToLoad;
        private static bool backgroundApplied;
        private static CutsceneIntroRoot backgroundOwner;
        private static SpriteSM backgroundTarget;
        private static Material backgroundOriginalMaterial;
        private static Material backgroundCustomMaterial;
        private static Vector2 backgroundOriginalLowerLeftPixel;
        private static Vector2 backgroundOriginalPixelDimensions;
        private static GameObject backgroundOverlay;
        private static bool backgroundOverlayWasActive;
        internal static bool introCaptured;
        internal static CutsceneIntroRoot introOwner;
        internal static string subtitle1OriginalText;
        internal static Vector3 subtitle1OriginalScale;
        internal static Text3D subtitle2OriginalMesh;
        internal static AudioSource fanfareOriginalSource;
        internal static SpriteSM introSprite;
        internal static Vector3 introSpriteOriginalOffset;
        internal static Vector2 introSpriteOriginalSize;

        /// <summary>Plays a custom bro's intro cutscene; `setFinishCampaignAfterCutscene` is ignored while the level editor is open.</summary>
        public static void LoadHeroCutscene(CustomIntroCutscene cutscene, float delay = 0.2f, bool setFinishCampaignAfterCutscene = false)
        {
            if (cutscene == null)
            {
                throw new ArgumentNullException(nameof(cutscene));
            }
            // The game's cutscene start ends a frozen pause only from the top pause menu; otherwise the cutscene's own pause drops the frozen level for good
            bool canEndPause = PauseController.pauseStatus == PauseStatus.MenuPause && (PauseMenu.instance == null || PauseMenu.instance.MenuActive);
            if (BroMakerUtilities.IsLevelFrozenByPause() && !canEndPause)
            {
                return;
            }
            if (PauseController.Paused)
            {
                PauseController.SetPause(PauseStatus.UnPaused);
            }
            CutsceneController.Instance.StartCoroutine(LoadHeroCutsceneRoutine(cutscene, delay, setFinishCampaignAfterCutscene));
        }

        private static IEnumerator LoadHeroCutsceneRoutine(CustomIntroCutscene cutscene, float delay, bool setFinishCampaignAfterCutscene)
        {
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
            }
            bool canEndPause = PauseController.pauseStatus == PauseStatus.MenuPause && (PauseMenu.instance == null || PauseMenu.instance.MenuActive);
            if (CutsceneController.InCutscene || (BroMakerUtilities.IsLevelFrozenByPause() && !canEndPause))
            {
                yield break;
            }
            cutsceneToLoad = cutscene;
            willLoadCustomCutscene = true;
            // In the level editor the game defers the finish until the scene unloads, so leaving play mode would end the campaign.
            if (setFinishCampaignAfterCutscene && !LevelEditorGUI.IsActive)
            {
                finishCampaignAfterCutscene = true;
            }
            try
            {
                CutsceneController.LoadCutScene(CutsceneName.Rambro, 0f);
            }
            finally
            {
                willLoadCustomCutscene = false;
                finishCampaignAfterCutscene = false;
            }
        }

        internal static void ApplyBackground(CutsceneIntroRoot root, Texture2D texture)
        {
            RestoreBackground(null);
            try
            {
                Transform background = root.cutsceneRoot.transform.Find("00_background");
                SpriteSM backgroundSprite = background != null ? background.GetComponent<SpriteSM>() : null;
                if (backgroundSprite == null)
                {
                    BMLogger.Warning("Couldn't find the intro cutscene's background, showing the flag instead");
                    return;
                }

                Renderer renderer = backgroundSprite.meshRender != null ? backgroundSprite.meshRender : backgroundSprite.GetComponent<Renderer>();
                Transform overlayTransform = background.Find("00_background 1");

                backgroundOwner = root;
                backgroundTarget = backgroundSprite;
                backgroundOriginalMaterial = renderer.sharedMaterial;
                backgroundOriginalLowerLeftPixel = backgroundSprite.lowerLeftPixel;
                backgroundOriginalPixelDimensions = backgroundSprite.pixelDimensions;
                backgroundOverlay = overlayTransform != null ? overlayTransform.gameObject : null;
                backgroundOverlayWasActive = backgroundOverlay != null && backgroundOverlay.activeSelf;
                backgroundApplied = true;

                backgroundCustomMaterial = new Material(backgroundOriginalMaterial) { mainTexture = texture };
                backgroundSprite.SetMaterialAndRefresh(backgroundCustomMaterial);
                SetPixelRect(backgroundSprite, new Vector2(0f, texture.height), new Vector2(texture.width, texture.height));
                if (backgroundOverlay != null)
                {
                    backgroundOverlay.SetActive(false);
                }
            }
            catch (Exception ex)
            {
                BMLogger.Warning("Failed to show the cutscene background, showing the flag instead", ex);
                RestoreBackground(null);
            }
        }

        internal static void RestoreBackground(CutsceneIntroRoot root)
        {
            if (!backgroundApplied || (root != null && backgroundOwner != null && root != backgroundOwner))
            {
                return;
            }

            try
            {
                if (backgroundTarget != null)
                {
                    backgroundTarget.SetMaterialAndRefresh(backgroundOriginalMaterial);
                    SetPixelRect(backgroundTarget, backgroundOriginalLowerLeftPixel, backgroundOriginalPixelDimensions);
                }
                if (backgroundOverlay != null)
                {
                    backgroundOverlay.SetActive(backgroundOverlayWasActive);
                }
            }
            catch (Exception ex)
            {
                BMLogger.Warning("Failed to put the flag back behind the intro cutscene", ex);
            }
            finally
            {
                if (backgroundCustomMaterial != null)
                {
                    UnityEngine.Object.Destroy(backgroundCustomMaterial);
                }
                backgroundApplied = false;
                backgroundOwner = null;
                backgroundTarget = null;
                backgroundOriginalMaterial = null;
                backgroundCustomMaterial = null;
                backgroundOverlay = null;
            }
        }

        internal static void RestoreIntro(CutsceneIntroRoot root)
        {
            if (!introCaptured || (root != null && introOwner != null && root != introOwner))
            {
                return;
            }

            try
            {
                if (introOwner != null)
                {
                    if (introOwner.subtitle1Mesh != null)
                    {
                        introOwner.subtitle1Mesh.TextString = subtitle1OriginalText;
                        introOwner.subtitle1Mesh.transform.localScale = subtitle1OriginalScale;
                    }
                    if (introOwner.subtitle2Mesh != subtitle2OriginalMesh)
                    {
                        if (introOwner.subtitle2Mesh != null)
                        {
                            UnityEngine.Object.Destroy(introOwner.subtitle2Mesh.gameObject);
                        }
                        introOwner.subtitle2Mesh = subtitle2OriginalMesh;
                    }
                    if (introOwner.fanfareSource != fanfareOriginalSource)
                    {
                        if (introOwner.fanfareSource != null)
                        {
                            UnityEngine.Object.Destroy(introOwner.fanfareSource);
                        }
                        introOwner.fanfareSource = fanfareOriginalSource;
                    }
                }
                if (introSprite != null)
                {
                    introSprite.offset = introSpriteOriginalOffset;
                    introSprite.SetSize(introSpriteOriginalSize.x, introSpriteOriginalSize.y);
                }
            }
            catch (Exception ex)
            {
                BMLogger.Warning("Failed to reset the intro cutscene after the bro's intro", ex);
            }
            finally
            {
                introCaptured = false;
                introOwner = null;
                subtitle1OriginalText = null;
                subtitle2OriginalMesh = null;
                fanfareOriginalSource = null;
                introSprite = null;
            }
        }

        private static void SetPixelRect(SpriteSM target, Vector2 lowerLeftPixel, Vector2 pixelDimensions)
        {
            target.SetLowerLeftPixel(lowerLeftPixel);
            target.SetPixelDimensions(pixelDimensions);
            target.CalcUVs();
            target.SetBleedCompensation();
        }

        internal static void UpdateText3D(Text3D text3D, string text, float scale, Color color)
        {
            if (text3D == null || text == null)
            {
                return;
            }

            text3D.TextString = text;
            text3D.transform.localScale = new Vector3(scale, scale, scale);

            Renderer renderer = text3D.GetComponent<Renderer>();
            if (renderer == null)
            {
                return;
            }
            if (renderer.material == null)
            {
                return;
            }
            text3D.UpdateText();
            renderer.material.color = color;
        }

        internal static void UpdateSpriteSM(SpriteSM spriteSM, CutsceneIntroData introData)
        {
            CutsceneIntroDataExtra dataExtra = introData as CutsceneIntroDataExtra;
            bool hasExtraData = dataExtra != null;
            int lowerLeftPixelX = 0;
            int lowerLeftPixelY = introData.spriteTexture.height;
            int spriteWidth = introData.spriteTexture.width;
            int spriteHeight = introData.spriteTexture.height;
            if (introData.spriteRect.height > 0f)
            {
                lowerLeftPixelX = (int)introData.spriteRect.x;
                lowerLeftPixelY = (int)introData.spriteRect.y;
                spriteWidth = (int)introData.spriteRect.width;
                spriteHeight = (int)introData.spriteRect.height;
            }
            if (hasExtraData && dataExtra.spriteOffset != Vector2.zero)
            {
                spriteSM.SetOffset(new Vector3(dataExtra.spriteOffset.x / 256f, dataExtra.spriteOffset.y / 256f, 0f));
            }
            else
            {
                spriteSM.SetOffset(Vector3.zero);
            }
            spriteSM.SetLowerLeftPixel((float)lowerLeftPixelX, (float)lowerLeftPixelY);
            spriteSM.SetPixelDimensions(spriteWidth, spriteHeight);
            if (introData.spriteSize.x != 0f)
            {
                spriteSM.SetSize(introData.spriteSize.x, introData.spriteSize.y);
            }
            spriteSM.CalcUVs();
            spriteSM.SetBleedCompensation();
        }

        internal static void UpdateAnimatedTexture(CutsceneIntroData introData, Renderer renderer)
        {
            CutsceneIntroDataExtra dataExtra = introData as CutsceneIntroDataExtra;
            bool hasExtraData = dataExtra != null;

            AnimatedTexture animatedTexture = renderer.gameObject.GetOrAddComponent<AnimatedTexture>();

            if (animatedTexture == null)
            {
                return;
            }

            if (hasExtraData && !dataExtra.isAnimated)
            {
                animatedTexture.enabled = false;
                return;
            }

            if ((hasExtraData && dataExtra.isAnimated) || introData.spriteAnimRateFramesWidth.x > 0f)
            {
                animatedTexture.frameRate = introData.spriteAnimRateFramesWidth.x;
                animatedTexture.frames = (int)introData.spriteAnimRateFramesWidth.y;
                animatedTexture.frameSpacingWidth = (int)introData.spriteAnimRateFramesWidth.z;
                animatedTexture.forceFrameSpacing = introData.spriteAnimRateFramesWidth.z > 0f;
                animatedTexture.enabled = true;
                animatedTexture.Recalc();
                animatedTexture.Restart(); // Make sure that the animation replay each time
                animatedTexture.SetFrame(); // Make sure the Sprite appears

                if (hasExtraData)
                {
                    animatedTexture.startDelay = dataExtra.animationStartDelay;
                    animatedTexture.loop = dataExtra.animationLoop;
                    animatedTexture.pingPong = dataExtra.animationPingPong;
                }
            }
            else
            {
                animatedTexture.enabled = false;
            }
        }
    }
}
