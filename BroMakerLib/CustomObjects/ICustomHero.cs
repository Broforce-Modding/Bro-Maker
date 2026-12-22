using System.Collections.Generic;
using BroMakerLib.Infos;
using HarmonyLib;
using UnityEngine;

namespace BroMakerLib.CustomObjects
{
    public interface ICustomHero
    {
        [Syncronize] CustomBroInfo Info { get; set; }
        [Syncronize] BroBase Character { get; set; }
        int CurrentVariant { get; set; }
        Vector2 CurrentGunSpriteOffset { get; set; }
        List<Material> CurrentSpecialMaterials { get; set; }
        Vector2 CurrentSpecialMaterialOffset { get; set; }
        float CurrentSpecialMaterialSpacing { get; set; }
        Material CurrentFirstAvatar { get; set; }

        /// <summary>Called once when the bro's prefab is built, before any `Awake`.</summary>
        void PrefabSetup();

        /// <summary>Called once at startup, on an instance that never spawns, with BroMaker's Harmony instance to apply the bro's own patches.</summary>
        void HarmonyPatches(Harmony harmony);

        /// <summary>Called once at startup, on an instance that never spawns, to register the bro's actions with RocketLib's custom triggers.</summary>
        void RegisterCustomTriggers();

        /// <summary>Called once at startup, on an instance that never spawns and after `AssignDirectoryPaths`, to preload the bro's assets.</summary>
        void PreloadAssets();

        /// <summary>Draws the bro's options under its name in the Custom Bros tab.</summary>
        void UIOptions();

        /// <summary>Stores the folder holding the bro's JSON file, from which its sound and projectile folders are derived.</summary>
        void AssignDirectoryPaths(string directoryPath);

        /// <summary>Called at each spawn once the bro's sprites are set, to set up any other sprite it shows from the start.</summary>
        void SetupAdditionalSprites();
    }
}
