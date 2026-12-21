using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using BroMakerLib.Attributes;
using BroMakerLib.Loggers;
using BroMakerLib.Storages;
using HarmonyLib;

namespace BroMakerLib
{
    public static class PresetManager
    {
        private static Dictionary<string, MethodInfo> _parameters = new Dictionary<string, MethodInfo>();

        private static Dictionary<string, Type> _heroesPreset = new Dictionary<string, Type>();
        private static Dictionary<string, Type> _specialPresets = new Dictionary<string, Type>();
        private static Dictionary<string, Type> _meleePresets = new Dictionary<string, Type>();
        private static Dictionary<string, Type> _passivePresets = new Dictionary<string, Type>();

        /// <summary>The live registry of `[Parameter]` methods, keyed by parameter name.</summary>
        public static Dictionary<string, MethodInfo> parameters => _parameters;

        /// <summary>The live registry of hero preset types, keyed by preset name, a mod's preset under its `ModName:PresetName` name.</summary>
        public static Dictionary<string, Type> heroesPreset => _heroesPreset;

        /// <summary>The live registry of special ability preset types, keyed by preset name, a mod's preset under its `ModName:PresetName` name.</summary>
        internal static Dictionary<string, Type> specialPresets => _specialPresets;

        /// <summary>The live registry of melee ability preset types, keyed by preset name, a mod's preset under its `ModName:PresetName` name.</summary>
        internal static Dictionary<string, Type> meleePresets => _meleePresets;

        /// <summary>The live registry of passive ability preset types, keyed by preset name, a mod's preset under its `ModName:PresetName` name.</summary>
        internal static Dictionary<string, Type> passivePresets => _passivePresets;

        private static Dictionary<string, Type>[] Registries => new[] { _heroesPreset, _specialPresets, _meleePresets, _passivePresets };

        internal static void Initialize()
        {
            _heroesPreset = new Dictionary<string, Type>();
            _specialPresets = new Dictionary<string, Type>();
            _meleePresets = new Dictionary<string, Type>();
            _passivePresets = new Dictionary<string, Type>();
            _parameters = new Dictionary<string, MethodInfo>();

            CheckAssembly(Assembly.GetExecutingAssembly());

            // Load assemblies of mods
            foreach (BroMakerMod mod in BroMakerStorage.Mods)
            {
                using (BMLogger.Scope(mod.Name, null))
                {
                    if (mod.HasHarmonyPatch)
                    {
                        mod.Harmony = new Harmony(mod.Name);
                    }

                    List<KeyValuePair<string, Assembly>> assemblies = new List<KeyValuePair<string, Assembly>>();
                    foreach (KeyValuePair<string, string> dll in BroMakerStorage.ListedDlls(mod, true))
                    {
                        Assembly assembly;
                        try
                        {
                            assembly = Assembly.LoadFile(dll.Value);
                            // Assembly.LoadFile doesn't resolve types, so GetTypes surfaces type-load failures here
                            assembly.GetTypes();
                        }
                        catch (Exception ex)
                        {
                            string message = BMLogger.IsIncompatibleAssembly(ex)
                                ? IncompatibleRefusal(mod, ex)
                                : $"'{mod.Name}' wasn't loaded because its file '{dll.Key}' couldn't be loaded. Cause: {ex.Message}";
                            BroMakerStorage.MarkModIncompatible(mod, message, ex);
                            assemblies = null;
                            break;
                        }
                        assemblies.Add(new KeyValuePair<string, Assembly>(dll.Key, assembly));
                    }
                    if (assemblies == null)
                    {
                        continue;
                    }

                    List<string> libraries = new List<string>();
                    List<string> targets = new List<string>();
                    List<string> items = new List<string>();
                    foreach (KeyValuePair<string, Assembly> entry in assemblies)
                    {
                        foreach (Type type in entry.Value.GetTypes())
                        {
                            try
                            {
                                Type libraryBase = null;
                                for (Type current = type.BaseType; current != null; current = current.BaseType)
                                {
                                    string assemblyName = current.Assembly.GetName().Name;
                                    if (assemblyName == BroMakerStorage.BroMakerLibName || assemblyName == BroMakerStorage.RocketLibName)
                                    {
                                        libraryBase = current;
                                        break;
                                    }
                                }
                                if (libraryBase == null)
                                {
                                    continue;
                                }

                                foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                                {
                                    if (!method.IsVirtual || (method.Attributes & MethodAttributes.NewSlot) != 0)
                                    {
                                        continue;
                                    }

                                    MethodInfo definition = method.GetBaseDefinition();
                                    if (definition.DeclaringType == method.DeclaringType && definition.MetadataToken == method.MetadataToken)
                                    {
                                        string target = type.FullName + "::" + method.Name + "(" + ParameterList(method, true) + ")";
                                        string item =
                                            $"{ShortName(type)}.{method.Name}({ParameterList(method, false)}), which overrides a method {ShortName(libraryBase)} no longer has";
                                        libraries.Add(libraryBase.Assembly.GetName().Name);
                                        targets.Add(target);
                                        items.Add(item);
                                    }
                                }
                            }
                            catch (Exception)
                            {
                            }
                        }
                    }
                    if (items.Count > 0)
                    {
                        foreach (string target in targets)
                        {
                            BroMakerStorage.AddToken(mod, "orphan:" + target);
                        }
                        string closing;
                        string reason = BroMakerStorage.LibraryReason(mod, libraries, "it builds on ", ", so some of its code would never run", out closing);
                        bool loaded = BroMakerStorage.LoadAnywayOrRefuse(mod, reason, closing, "Never called", items);
                        BMLogger.Log($"'{mod.Name}' never calls: {string.Join("; ", targets.ToArray())}");
                        if (!loaded)
                        {
                            continue;
                        }
                    }

                    foreach (KeyValuePair<string, Assembly> entry in assemblies)
                    {
                        string assemblyPath = entry.Key;
                        Assembly assembly = entry.Value;
                        BroMakerStorage.RegisterModAssembly(assembly, mod);
                        bool flag = CheckAssembly(assembly);
                        if (BroMakerStorage.IncompatibleMods.Contains(mod))
                        {
                            break;
                        }

                        if (flag && mod.Harmony != null)
                        {
                            try
                            {
                                mod.Harmony.PatchAll(assembly);
                                BMLogger.Log($"{assemblyPath} patched!");
                            }
                            catch (Exception ex)
                            {
                                BMLogger.Error($"Error patching {assemblyPath}", ex);
                            }
                        }
                    }
                }
            }

            foreach (BroMakerMod mod in BroMakerStorage.Mods)
            {
                if (mod.StoredHeroes.Length == 0 || BroMakerStorage.IncompatibleMods.Contains(mod))
                {
                    continue;
                }

                List<string> dropped = new List<string>();
                string message = null;
                bool anyMissing = false;
                bool anyAmbiguous = false;
                foreach (StoredHero hero in mod.StoredHeroes)
                {
                    List<string> ambiguous;
                    if (hero == null || hero.info == null || ResolvePreset(_heroesPreset, hero.info.CharacterPreset, mod, out ambiguous) != null)
                    {
                        continue;
                    }

                    if (ambiguous == null)
                    {
                        anyMissing = true;
                        message =
                            $"'{hero.name}' wasn't loaded because its characterPreset '{hero.info.CharacterPreset}' doesn't exist in BroMaker {Info.VERSION}. If it comes from another mod, that mod isn't installed or wasn't loaded.";
                    }
                    else
                    {
                        anyAmbiguous = true;
                        message =
                            $"'{hero.name}' wasn't loaded because more than one mod has a characterPreset named '{hero.info.CharacterPreset}'. Use one of these names instead: '{string.Join("', '", ambiguous.ToArray())}'.";
                    }
                    BroMakerStorage.RemoveBro(hero);
                    hero.mod.StoredHeroes = Array.FindAll(hero.mod.StoredHeroes, stored => !ReferenceEquals(stored, hero));
                    BroSpawnManager.BroStatusChanged();
                    BMLogger.Error(message, mod: mod.Name, bro: hero.name);
                    dropped.Add($"{hero.name} ('{hero.info.CharacterPreset}')");
                }

                if (dropped.Count > 0 && mod.StoredHeroes.Length == 0 && !Registries.Any(presets => GetPresetNames(presets, mod).Any()))
                {
                    if (dropped.Count > 1)
                    {
                        message =
                            $"'{mod.Name}' wasn't loaded because none of its bros has a characterPreset BroMaker {Info.VERSION} can use: {string.Join(", ", dropped.ToArray())}." +
                            (anyMissing ? " If a preset comes from another mod, that mod isn't installed or wasn't loaded." : string.Empty) +
                            (anyAmbiguous ? " A characterPreset that more than one mod has must be written as 'ModName:PresetName'." : string.Empty);
                    }
                    BroMakerStorage.MarkModIncompatible(mod, message, report: false);
                }
            }

            foreach (BroMakerMod mod in BroMakerStorage.Mods)
            {
                if (mod.LoadedAnywayWarning != null)
                {
                    BMLogger.Warning(mod.LoadedAnywayWarning, mod: mod.Name);
                    BroMakerStorage.LogMissing(mod);
                }
            }

            BroMakerStorage.PopulateTypesDictionary();
        }

        private static string ParameterList(MethodInfo method, bool fullNames)
        {
            ParameterInfo[] parameters = method.GetParameters();
            string[] names = new string[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                names[i] = fullNames ? parameters[i].ParameterType.ToString() : ShortName(parameters[i].ParameterType);
            }
            return string.Join(", ", names);
        }

        private static string ShortName(Type type)
        {
            int arity = type.Name.IndexOf('`');
            return arity < 0 ? type.Name : type.Name.Substring(0, arity);
        }

        private static string IncompatibleRefusal(BroMakerMod mod, Exception ex)
        {
            return
                $"'{mod.Name}' wasn't loaded because it uses {BMLogger.MissingCodePhrase}. It was probably built for an older BroMaker and needs an update from its author, or one of its own dependencies is missing or out of date. Cause: {BMLogger.MissingMemberMessage(ex)}";
        }

        private static Type GetPreset(Dictionary<string, Type> collection, string name)
        {
            Type preset;
            return name != null && collection.TryGetValue(name, out preset) ? preset : null;
        }

        private static ReadOnlyCollection<KeyValuePair<string, Type>> GetAllPresets(Dictionary<string, Type> collection)
        {
            return new List<KeyValuePair<string, Type>>(collection).AsReadOnly();
        }

        /// <summary>
        /// Returns the type of the preset in `presets` a name resolves to for the asking mod, or null: a `ModName:PresetName` name is that mod's preset, and a bare name is the
        /// asking mod's own, then the library's, then the one other mod's that has it, with `ambiguous` holding the qualified names and nothing resolving when two or more other
        /// mods have it.
        /// </summary>
        internal static Type ResolvePreset(Dictionary<string, Type> presets, string name, BroMakerMod askingMod, out List<string> ambiguous)
        {
            ambiguous = null;
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (name.IndexOf(':') >= 0)
            {
                return GetPreset(presets, name);
            }

            Type type = (askingMod != null ? GetPreset(presets, askingMod.Name + ":" + name) : null) ?? GetPreset(presets, name);
            if (type != null)
            {
                return type;
            }

            List<string> matches = new List<string>();
            foreach (KeyValuePair<string, Type> pair in presets)
            {
                if (pair.Key.EndsWith(":" + name, StringComparison.Ordinal))
                {
                    matches.Add(pair.Key);
                    type = pair.Value;
                }
            }
            if (matches.Count > 1)
            {
                ambiguous = matches;
                return null;
            }
            return type;
        }

        /// <summary>Variant of `ResolvePreset` that logs a Warning naming the `kind` preset as skipped when nothing resolves.</summary>
        internal static Type ResolvePresetOrWarn(Dictionary<string, Type> presets, string kind, string name, BroMakerMod askingMod)
        {
            List<string> ambiguous;
            Type type = ResolvePreset(presets, name, askingMod, out ambiguous);
            if (type == null)
            {
                BMLogger.Warning(
                    ambiguous == null
                    ? $"{kind} preset '{name}' doesn't exist, so it was skipped. If it comes from another mod, that mod isn't installed or wasn't loaded."
                    : $"{kind} preset '{name}' was skipped because more than one mod has a preset of that name. Use one of these names instead: '{string.Join("', '", ambiguous.ToArray())}'.");
            }
            return type;
        }

        internal static void RemovePresets(BroMakerMod mod)
        {
            foreach (Dictionary<string, Type> presets in Registries)
            {
                foreach (string key in GetPresetNames(presets, mod).ToList())
                {
                    presets.Remove(key);
                }
            }
        }

        /// <summary>Returns the names in `presets` of the presets `mod`'s assemblies define.</summary>
        internal static IEnumerable<string> GetPresetNames(Dictionary<string, Type> presets, BroMakerMod mod)
        {
            return presets.Where(pair => BroMakerStorage.GetModByAssembly(pair.Value.Assembly) == mod).Select(pair => pair.Key);
        }

        /// <summary>
        /// Returns the hero preset type a preset name resolves to, or null if none does: `ModName:PresetName` names that mod's preset, and a bare name the library's, else the one
        /// mod's that has it.
        /// </summary>
        public static Type GetHeroPreset(string presetName)
        {
            return ResolvePreset(_heroesPreset, presetName, null, out _);
        }

        /// <summary>
        /// Returns the special ability type a preset name resolves to, or null if none does: `ModName:PresetName` names that mod's preset, and a bare name the library's, else the
        /// one mod's that has it.
        /// </summary>
        public static Type GetSpecialPreset(string name)
        {
            return ResolvePreset(_specialPresets, name, null, out _);
        }

        /// <summary>
        /// Returns the melee ability type a preset name resolves to, or null if none does: `ModName:PresetName` names that mod's preset, and a bare name the library's, else the
        /// one mod's that has it.
        /// </summary>
        public static Type GetMeleePreset(string name)
        {
            return ResolvePreset(_meleePresets, name, null, out _);
        }

        /// <summary>
        /// Returns the passive ability type a preset name resolves to, or null if none does: `ModName:PresetName` names that mod's preset, and a bare name the library's, else the
        /// one mod's that has it.
        /// </summary>
        public static Type GetPassivePreset(string name)
        {
            return ResolvePreset(_passivePresets, name, null, out _);
        }

        /// <summary>Returns every registered hero preset as name/type pairs, a mod's preset under its `ModName:PresetName` name.</summary>
        internal static ReadOnlyCollection<KeyValuePair<string, Type>> GetAllHeroPresets()
        {
            return GetAllPresets(_heroesPreset);
        }

        /// <summary>Returns every registered special ability preset as name/type pairs, a mod's preset under its `ModName:PresetName` name.</summary>
        public static ReadOnlyCollection<KeyValuePair<string, Type>> GetAllSpecialPresets()
        {
            return GetAllPresets(_specialPresets);
        }

        /// <summary>Returns every registered melee ability preset as name/type pairs, a mod's preset under its `ModName:PresetName` name.</summary>
        public static ReadOnlyCollection<KeyValuePair<string, Type>> GetAllMeleePresets()
        {
            return GetAllPresets(_meleePresets);
        }

        /// <summary>Returns every registered passive ability preset as name/type pairs, a mod's preset under its `ModName:PresetName` name.</summary>
        public static ReadOnlyCollection<KeyValuePair<string, Type>> GetAllPassivePresets()
        {
            return GetAllPresets(_passivePresets);
        }

        public static MethodInfo GetParameterMethod(string name)
        {
            MethodInfo method;
            return name != null && _parameters.TryGetValue(name, out method) ? method : null;
        }

        public static bool CheckAssembly(Assembly assembly)
        {
            if (assembly == null)
            {
                return false;
            }

            try
            {
                Type[] types = assembly.GetTypes();
                if (types.Length == 0)
                {
                    BMLogger.Warning($"Assembly '{assembly.GetName().Name}' is empty");
                    return false;
                }


                RetrieveParameters(types);
                Type[] presets = FindPresets(types);
                AddPresets(presets);
            }
            catch (Exception ex)
            {
                BroMakerMod mod = BMLogger.IsIncompatibleAssembly(ex) ? BroMakerStorage.GetModByAssembly(assembly) : null;
                if (mod != null)
                {
                    BroMakerStorage.MarkModIncompatible(mod, IncompatibleRefusal(mod, ex), ex);
                }
                else
                {
                    BMLogger.Error($"Failed to scan assembly '{assembly.GetName().Name}'", ex);
                }
                return false;
            }

            return true;
        }

        private static void RetrieveParameters(Type[] types)
        {
            Type paramerterType = types.FirstOrDefault((t) => t.Name == "Parameters");
            if (paramerterType == null || paramerterType.Name != "Parameters")
            {
                return;
            }

            MethodInfo[] methods = paramerterType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            foreach (MethodInfo method in methods)
            {
                object[] attributes = method.GetCustomAttributes(typeof(ParameterAttribute), true);
                if (attributes.IsNotNullOrEmpty())
                {
                    if (method.GetParameters().Length != 2)
                    {
                        BMLogger.Warning($"Parameter '{method.Name}' must take exactly two arguments", mod: BroMakerStorage.GetModByAssembly(paramerterType.Assembly)?.Name);
                        continue;
                    }

                    if (_parameters.ContainsKey(method.Name))
                    {
                        BMLogger.Warning($"A parameter named '{method.Name}' already exists, so the one in {paramerterType.Assembly.GetName().Name} is ignored",
                            mod: BroMakerStorage.GetModByAssembly(paramerterType.Assembly)?.Name);
                    }
                    else
                    {
                        _parameters.Add(method.Name, method);
                    }
                }
            }
        }

        private static Type[] FindPresets(Type[] types)
        {
            List<Type> result = new List<Type>();

            foreach (Type type in types)
            {
                object[] attributes = type.GetCustomAttributes(typeof(CustomObjectPresetAttribute), true);
                if (attributes.IsNotNullOrEmpty())
                {
                    result.Add(type);
                }
            }

            return result.ToArray();
        }

        private static void AddPresets(Type[] types)
        {
            foreach (Type type in types)
            {
                object[] attributes = type.GetCustomAttributes(typeof(CustomObjectPresetAttribute), true);
                if (attributes.IsNotNullOrEmpty())
                {
                    object first = attributes[0];
                    string name = first.As<CustomObjectPresetAttribute>().name;
                    BroMakerMod mod = BroMakerStorage.GetModByAssembly(type.Assembly);
                    try
                    {
                        Dictionary<string, Type> presetCollection = GetPresetCollection(first);

                        if (presetCollection == null)
                        {
                            continue;
                        }

                        if (name != null && name.IndexOf(':') >= 0)
                        {
                            BMLogger.Warning($"{GetCollectionName(first)} preset '{name}' from {type} was ignored because a preset name can't contain ':'", mod: mod?.Name);
                            continue;
                        }

                        AddPresetToCollection(presetCollection, type, mod != null ? mod.Name + ":" + name : name, name, GetCollectionName(first));
                    }
                    catch (Exception ex)
                    {
                        BMLogger.Error($"Failed to register preset '{name}'", ex, mod?.Name);
                    }
                }
            }
        }

        private static Dictionary<string, Type> GetPresetCollection(object attribute)
        {
            if (attribute == null || attribute as CustomObjectPresetAttribute == null)
            {
                return null;
            }

            if (attribute is HeroPresetAttribute)
            {
                return _heroesPreset;
            }

            if (attribute is SpecialPresetAttribute)
            {
                return _specialPresets;
            }

            if (attribute is MeleePresetAttribute)
            {
                return _meleePresets;
            }

            if (attribute is PassivePresetAttribute)
            {
                return _passivePresets;
            }

            return null;
        }

        private static void AddPresetToCollection(Dictionary<string, Type> collection, Type preset, string key, string name, string collectionName)
        {
            if (collection == null)
            {
                throw new ArgumentNullException(nameof(collection));
            }

            if (preset == null)
            {
                throw new ArgumentNullException(nameof(preset));
            }

            if (name.IsNullOrEmpty())
            {
                throw new ArgumentNullException(nameof(name), "is null or empty.");
            }

            if (collection.ContainsKey(key))
            {
                Type winningType = collection[key];
                BMLogger.Warning(
                    $"{collectionName} preset '{name}' from {preset} in {preset.Assembly.GetName().Name} was ignored because {winningType} in {winningType.Assembly.GetName().Name} already uses that name",
                    mod: BroMakerStorage.GetModByAssembly(preset.Assembly)?.Name);
            }
            else
            {
                collection.Add(key, preset);
            }
        }

        private static string GetCollectionName(object attribute)
        {
            if (attribute is HeroPresetAttribute)
            {
                return "Hero";
            }

            if (attribute is SpecialPresetAttribute)
            {
                return "Special";
            }

            if (attribute is MeleePresetAttribute)
            {
                return "Melee";
            }

            return "Passive";
        }
    }
}
