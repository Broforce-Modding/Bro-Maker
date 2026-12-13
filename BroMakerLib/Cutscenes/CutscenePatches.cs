using System;
using BroMakerLib.Extensions;
using BroMakerLib.Loggers;
using HarmonyLib;
using UnityEngine;

namespace BroMakerLib.Cutscenes
{
    [HarmonyPatch(typeof(CutsceneIntroRoot), "OnLoadComplete", typeof(string), typeof(object))]
    internal static class CutsceneIntroRoot_StartCutscene_Patch
    {
        public static bool Prefix(CutsceneIntroRoot __instance, string resourceName, object asset, ref CutsceneIntroData ____curIntroData, ref Texture2D ____oldTex,
            ref string ____curIntroResourceName)
        {
            if (!Main.enabled || !CustomCutsceneController.willLoadCustomCutscene)
            {
                return true;
            }

            CustomIntroCutscene cutscene = CustomCutsceneController.cutsceneToLoad;
            using (BMLogger.Scope(cutscene?.Owner?.Mod?.Name, cutscene?.Owner?.name))
            {
                try
                {
                    CustomCutsceneController.RestoreIntro(null);
                    CustomCutsceneController.introOwner = __instance;
                    CustomCutsceneController.subtitle1OriginalText = __instance.subtitle1Mesh != null ? __instance.subtitle1Mesh.TextString : null;
                    CustomCutsceneController.subtitle1OriginalScale = __instance.subtitle1Mesh != null ? __instance.subtitle1Mesh.transform.localScale : Vector3.one;
                    CustomCutsceneController.subtitle2OriginalMesh = __instance.subtitle2Mesh;
                    CustomCutsceneController.fanfareOriginalSource = __instance.fanfareSource;
                    CustomCutsceneController.introSprite = __instance.spriteRenderer.GetComponent<SpriteSM>();
                    if (CustomCutsceneController.introSprite != null)
                    {
                        CustomCutsceneController.introSpriteOriginalOffset = CustomCutsceneController.introSprite.offset;
                        CustomCutsceneController.introSpriteOriginalSize = new Vector2(CustomCutsceneController.introSprite.width, CustomCutsceneController.introSprite.height);
                    }
                    CustomCutsceneController.introCaptured = true;
                    ____curIntroResourceName = string.Format("{0}:{1}", "cutscenes", "Intro_Bro_Rambro");

                    CutsceneIntroData _curIntroData = cutscene.ToCutsceneIntroData(__instance);

                    if (CustomCutsceneController.cutsceneToLoad.fanfarePath.IsNotNullOrEmpty())
                    {
                        __instance.fanfareSource = __instance.gameObject.AddComponent<AudioSource>();
                    }

                    ____curIntroData = _curIntroData;

                    CutsceneIntroDataExtra dataExtra = _curIntroData as CutsceneIntroDataExtra;
                    bool hasExtraData = dataExtra != null;

                    if (_curIntroData == null)
                    {
                        __instance.EndCutscene();
                        return false;
                    }

                    // Heading
                    CustomCutsceneController.UpdateText3D(__instance.headingMesh, _curIntroData.heading, _curIntroData.headingScale,
                        hasExtraData ? dataExtra.headingColor : CustomIntroCutscene.HeadingDefaultColor);

                    // Subtitle 1
                    string subtitle1Text = _curIntroData.subtitle1.IsNullOrEmpty() ? CustomIntroCutscene.Subtitle1DefaultText : _curIntroData.subtitle1;
                    CustomCutsceneController.UpdateText3D(__instance.subtitle1Mesh, subtitle1Text, _curIntroData.subtitleScale,
                        hasExtraData ? dataExtra.subtitle1Color : CustomIntroCutscene.SubtitleDefaultColor);


                    // Create Subtitle 2
                    if (__instance.subtitle2Mesh == null)
                    {
                        const float SUBTITLE2_LOCALPOSITION_Y = -0.48f;

                        __instance.subtitle2Mesh = UnityEngine.Object.Instantiate<Text3D>(__instance.subtitle1Mesh, __instance.subtitle1Mesh.transform);
                        __instance.subtitle2Mesh.TextString = "";
                        __instance.subtitle2Mesh.gameObject.SetActive(false);

                        __instance.subtitle2Mesh.Anchor = Text3D.AnchorPoint.TopMiddle;

                        Vector3 subtitle2LocalPosition = Vector2.zero;
                        // To make sure the 2 subtitles touch, we should multiply the Y position with the scale.
                        // So apparently to be aligned the position is -8 + 1/4 of the scale
                        subtitle2LocalPosition.y = SUBTITLE2_LOCALPOSITION_Y * (hasExtraData ? dataExtra.subtitle2Scale : 1);

                        __instance.subtitle2Mesh.transform.localPosition = subtitle2LocalPosition;
                        __instance.subtitle2Mesh.transform.localRotation = Quaternion.identity;

                        Renderer renderer = __instance.subtitle2Mesh.GetComponent<Renderer>();
                        renderer.material = new Material(renderer.sharedMaterial);
                    }

                    if (__instance.subtitle2Mesh != null && __instance.subtitle2Mesh.TextString == null)
                    {
                        __instance.subtitle2Mesh.TextString = "";
                    }

                    // Subtitle 2
                    if (_curIntroData.subtitle2.IsNullOrEmpty())
                    {
                        __instance.subtitle2Mesh.gameObject.SetActive(false);
                    }
                    else
                    {
                        __instance.subtitle2Mesh.gameObject.SetActive(true);
                        CustomCutsceneController.UpdateText3D(__instance.subtitle2Mesh, _curIntroData.subtitle2,
                            hasExtraData ? dataExtra.subtitle2Scale : _curIntroData.subtitleScale,
                            hasExtraData ? dataExtra.subtitle2Color : CustomIntroCutscene.SubtitleDefaultColor);
                    }

                    // Sprite
                    ____oldTex = __instance.spriteRenderer.material.mainTexture as Texture2D;
                    __instance.spriteRenderer.material.mainTexture = _curIntroData.spriteTexture;

                    SpriteSM spriteSM = __instance.spriteRenderer.gameObject.GetComponent<SpriteSM>();
                    spriteSM.RefreshTexture();
                    CustomCutsceneController.UpdateSpriteSM(spriteSM, _curIntroData);

                    // Animation Clip
                    __instance.anim.AddClip(_curIntroData.animClip, _curIntroData.animClip.name);
                    __instance.anim.clip = _curIntroData.animClip;

                    // Sounds
                    __instance.barkSource.clip = _curIntroData.bark;
                    if (__instance.fanfareSource != null && _curIntroData.introFanfare != null)
                    {
                        __instance.fanfareSource.clip = _curIntroData.introFanfare;
                    }

                    __instance.cutsceneRoot.SetActive(true);

                    // Animation
                    CustomCutsceneController.UpdateAnimatedTexture(_curIntroData, __instance.spriteRenderer);

                    if (hasExtraData && dataExtra.backgroundTexture != null)
                    {
                        CustomCutsceneController.ApplyBackground(__instance, dataExtra.backgroundTexture);
                    }

                    return false;
                }
                catch (Exception ex)
                {
                    BMLogger.Error("Failed to set up the bro's intro cutscene, showing the default one instead", ex);
                }
            }
            return true;
        }

        public static void Postfix(CutsceneIntroRoot __instance, CutsceneIntroData ____curIntroData)
        {
            if (!Main.enabled || !CustomCutsceneController.willLoadCustomCutscene)
            {
                return;
            }

            CustomIntroCutscene cutscene = CustomCutsceneController.cutsceneToLoad;
            using (BMLogger.Scope(cutscene?.Owner?.Mod?.Name, cutscene?.Owner?.name))
            {
                try
                {
                    if (cutscene.fanfarePath.IsNotNullOrEmpty())
                    {
                        __instance.fanfareSource.Play();
                    }

                    if (!cutscene.playDefaultFanfare)
                    {
                        AudioSource[] allSources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
                        for (int i = 0; i < allSources.Length; ++i)
                        {
                            if (allSources[i].isPlaying && allSources[i].name == "camShake")
                            {
                                allSources[i].Pause();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    BMLogger.Error("Failed to play the intro cutscene's fanfare", ex);
                }
            }

            CustomCutsceneController.willLoadCustomCutscene = false;
        }
    }

    [HarmonyPatch(typeof(CutsceneIntroRoot), "EndCutscene")]
    internal static class CutsceneIntroRoot_EndCutscene_Patch
    {
        private static void Prefix(CutsceneIntroRoot __instance)
        {
            CustomCutsceneController.RestoreBackground(__instance);
        }

        // The game's EndCutscene nulls subtitle1's text, and a later vanilla intro's UpdateText throws on null text.
        private static void Postfix(CutsceneIntroRoot __instance)
        {
            CustomCutsceneController.RestoreIntro(__instance);
        }
    }

    [HarmonyPatch(typeof(Cutscene), "OnEnable")]
    internal static class Cutscene_OnEnable_Patch
    {
        public static void Postfix(Cutscene __instance)
        {
            if (!Main.enabled)
            {
                return;
            }

            if (CustomCutsceneController.finishCampaignAfterCutscene)
            {
                CustomCutsceneController.finishCampaignAfterCutscene = false;
                __instance.gameObject.AddComponent<CutsceneFinishCampaign>();
            }
        }
    }
}
