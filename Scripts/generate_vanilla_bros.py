#!/usr/bin/env python3
import json
import os
import re
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
CONFIG_PATH = os.path.join(SCRIPT_DIR, "vanilla-bros.json")

HEADER = "// Auto-generated from RambroM.cs, do not edit manually\n\n"

REQUIREMENTS = {
    "avatar": ("CurrentFirstAvatar", "CurrentFirstAvatar != null"),
}

RESYNC_STAGES = ("beforeStart", "afterStart")

LIFECYCLE_START = "// GENERATOR:LIFECYCLE"
LIFECYCLE_END = "// GENERATOR:LIFECYCLE_END"

INHERITED_REPLACEMENTS = (
    ("        private void CreateAbilities()", "        internal override void CreateAbilities()"),
    (
        "            base.SetGunPosition(xOffset + CurrentGunSpriteOffset.x, yOffset + CurrentGunSpriteOffset.y);",
        "            base.SetGunPosition(xOffset, yOffset);",
    ),
)
INHERITED_DROPPED_USINGS = ("System", "System.IO", "BroMakerLib.Infos", "BroMakerLib.Loaders", "BroMakerLib.Storages", "HarmonyLib")
INHERITED_START = """        protected override void Start()
        {
            if (useCustomMelee && meleeAbility != null)
            {
                this.LogWarning($"The melee ability of '{Info.name}' was dropped because its class sets useCustomMelee, so it keeps its own melee");
                SetMeleeAbility(null);
            }
            base.Start();
        }"""


def guarded(indent, condition, statement):
    return [f"{indent}if ({condition})", f"{indent}{{", f"{indent}    {statement}", f"{indent}}}"]


def raw_body(fixes, indent):
    # Cleanup strips trailing whitespace, so an empty line stays unindented.
    return "\n".join(indent + line if line else line for fix in fixes for line in fix["code"])


def raw_fixes(bro, key):
    fixes = bro.get(key, [])
    for fix in fixes:
        if fix["type"] != "raw":
            sys.exit(f"{bro['className']}: '{key}' handles only 'raw' fixes, got '{fix['type']}'")
    return fixes


def replace_marker_block(result, marker, body, indent):
    if body:
        return re.sub(
            rf"{indent}// GENERATOR:{marker}\n.*?{indent}// GENERATOR:{marker}_END",
            lambda _: body,
            result,
            flags=re.DOTALL,
        )
    return re.sub(rf"{indent}// GENERATOR:{marker}\n{indent}// GENERATOR:{marker}_END\n", "", result)


def remove_lifecycle_regions(text, keep_body):
    # Each removal also takes a blank line it leaves doubled, or against a brace or region line, as cleanup lays them out.
    lines = text.split("\n")

    def remove(start, end):
        del lines[start : end + 1]
        before = lines[start - 1].strip()
        after = lines[start].strip()
        if before == "" and (after == "" or after in ("}", "#endregion")):
            del lines[start - 1]
        elif after == "" and (before == "{" or before.startswith("#region")):
            del lines[start]

    while any(line.strip() == LIFECYCLE_START for line in lines):
        start = next(i for i, line in enumerate(lines) if line.strip() == LIFECYCLE_START)
        end = next(i for i in range(start, len(lines)) if lines[i].strip() == LIFECYCLE_END)
        if keep_body:
            remove(end, end)
            remove(start, start)
        else:
            remove(start, end)
    return "\n".join(lines)


def generate_bro(template, bro, namespace):
    result = template
    inherits = bro.get("inheritsLifecycle", False)

    if inherits:
        for key in ("nullFixes", "postSpriteFixes", "cacheResyncs"):
            if bro.get(key):
                sys.exit(f"{bro['className']}: 'inheritsLifecycle' entries take no '{key}'")
        result = replace_marker_block(result, "INHERITED_START", INHERITED_START, "        ")
        result = remove_lifecycle_regions(result, keep_body=False)
        for old, new in INHERITED_REPLACEMENTS:
            if old not in result:
                sys.exit(f"{bro['className']}: the template has no line '{old.strip()}'")
            result = result.replace(old, new)
        interfaces = "IAbilityOwner"
    else:
        result = remove_lifecycle_regions(result, keep_body=True)
        result = replace_marker_block(result, "INHERITED_START", "", "        ")
        interfaces = "ICustomHero, IAbilityOwner"

    dropped = INHERITED_DROPPED_USINGS if inherits else ()

    def keep_using(match):
        name = match.group(1)
        if name in dropped or namespace == name or namespace.startswith(name + "."):
            return ""
        return match.group(0)

    result = re.sub(r"^using ([\w.]+);\n", keep_using, result, flags=re.MULTILINE)
    result = re.sub(r"^namespace .+$", f"namespace {namespace}", result, count=1, flags=re.MULTILINE)

    result = re.sub(
        r"public class RambroM : Rambro, ICustomHero, IAbilityOwner",
        f"public class {bro['className']} : {bro['baseClass']}, {interfaces}",
        result,
    )

    result = re.sub(
        r'\[HeroPreset\("Rambro", HeroType\.Rambro\)\]',
        f'[HeroPreset("{bro["presetName"]}", HeroType.{bro["heroType"]})]',
        result,
    )

    fixes = raw_fixes(bro, "nullFixes")
    if fixes:
        fix_body = raw_body(fixes, "            ")
        result = re.sub(
            r"            // GENERATOR:FIXES\n.*?            // GENERATOR:END",
            lambda _: fix_body,
            result,
            flags=re.DOTALL,
        )
    else:
        result = re.sub(
            r"\n\n            // GENERATOR:FIXES\n            // GENERATOR:END\n",
            "\n",
            result,
        )

    post_sprite_fixes = bro.get("postSpriteFixes", [])
    for fix in post_sprite_fixes:
        fix_type = fix["type"]
        if fix_type == "replaceIfVanilla":
            value = fix["value"]
            guard = fix["guard"]
            if guard not in ("notOverridden", "prefabField"):
                sys.exit(f"{bro['className']}: unknown 'guard' value '{guard}'")
            if "requires" in fix:
                requires = fix["requires"]
                if guard != "prefabField":
                    sys.exit(f"{bro['className']}: 'requires' needs guard 'prefabField', got '{guard}'")
                if requires not in REQUIREMENTS:
                    sys.exit(f"{bro['className']}: unknown 'requires' value '{requires}'")
                expected_value = REQUIREMENTS[requires][0]
                if value != expected_value:
                    sys.exit(f"{bro['className']}: 'requires': '{requires}' needs value '{expected_value}', got '{value}'")
        elif fix_type != "setValue":
            sys.exit(f"{bro['className']}: 'postSpriteFixes' got unknown type '{fix_type}'")
    post_sprite_lines = []
    needs_prefab = False
    for fix in post_sprite_fixes:
        if fix["type"] == "setValue":
            post_sprite_lines.append(f"                {fix['field']} = {fix['value']};")
        else:
            value = fix["value"]
            condition = ""
            if "requires" in fix:
                condition = f"{REQUIREMENTS[fix['requires']][1]} && "
            for field in fix["fields"]:
                if fix["guard"] == "notOverridden":
                    post_sprite_lines += guarded("                ", f'!Info.afterAwake.ContainsKey("{field}")', f"{field} = {value};")
                else:
                    needs_prefab = True
                    post_sprite_lines += guarded(
                        "                ",
                        f"vanillaPrefab != null && {condition}{field} == vanillaPrefab.{field}",
                        f"{field} = {value};",
                    )
    if needs_prefab:
        post_sprite_lines.insert(
            0,
            f"                {bro['baseClass']} vanillaPrefab = HeroController.GetHeroPrefab(HeroType.{bro['heroType']}).As<{bro['baseClass']}>();",
        )
    if post_sprite_lines:
        post_sprite_body = "\n".join(post_sprite_lines)
        result = re.sub(
            r"                // GENERATOR:POST_SPRITE_FIXES\n.*?                // GENERATOR:POST_SPRITE_END",
            lambda _: post_sprite_body,
            result,
            flags=re.DOTALL,
        )
    else:
        result = re.sub(
            r"\n\n                // GENERATOR:POST_SPRITE_FIXES\n                // GENERATOR:POST_SPRITE_END\n",
            "\n",
            result,
        )

    for key, marker, indent in (
        ("meleeStartGuards", "MELEE_START_GUARDS", "                    "),
        ("hostMeleeStartGuards", "HOST_MELEE_START_GUARDS", "            "),
        ("members", "MEMBERS", "        "),
        ("afterCheckInput", "AFTER_CHECK_INPUT", "            "),
    ):
        result = replace_marker_block(result, marker, raw_body(raw_fixes(bro, key), indent), indent)

    resyncs = raw_fixes(bro, "cacheResyncs")
    for fix in resyncs:
        if fix.get("stage") not in RESYNC_STAGES:
            sys.exit(f"{bro['className']}: 'cacheResyncs' needs 'stage' 'beforeStart' or 'afterStart', got '{fix.get('stage')}'")
    for stage, marker in (("beforeStart", "BEFORE_START_RESYNCS"), ("afterStart", "AFTER_START_RESYNCS")):
        body = raw_body([fix for fix in resyncs if fix["stage"] == stage], "                ")
        result = replace_marker_block(result, marker, body, "                ")

    return HEADER + result


def main():
    with open(CONFIG_PATH, "r") as f:
        config = json.load(f)
    with open(os.path.join(SCRIPT_DIR, config["templateFile"]), "r") as f:
        template = f.read()

    for bro in config["bros"]:
        output_dir = os.path.join(SCRIPT_DIR, bro.get("outputDirectory", config["outputDirectory"]))
        os.makedirs(output_dir, exist_ok=True)
        content = generate_bro(template, bro, bro.get("namespace", config["namespace"]))
        with open(os.path.join(output_dir, f"{bro['className']}.cs"), "w") as f:
            f.write(content)

    print(f"Generated {len(config['bros'])} classes from {config['templateFile']}")


if __name__ == "__main__":
    main()
