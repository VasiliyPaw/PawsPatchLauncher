"""Describe who receives each healing spell in the active Arcane Wars data."""

import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import zipfile


WORK = Path(__file__).resolve().parent
WS = WORK.parents[1]
OUT = WS / "outputs/tooltip-heal-targets-20261209"
TEST = Path("G:/PawsWork/QA/ArcaneWars-RiverLimits-20261209")
GAME = TEST / "game"
RUNTIME = WS / "outputs/arcane-beta16-release-20261209/assets/arcane-runtime-0.6.0-beta.16.zip"
FILENAME = "strings_paws_tooltip_style.tgi"

sys.path.insert(0, str(WS / "work/arcane-unit-role-audit-20261208"))
import audit


WORDING = {
    "ru": {
        "single": "Восстанавливает {hp} здоровья одному бойцу своей роты.",
        "company": "Восстанавливает {hp} здоровья каждому бойцу своей роты в радиусе действия.",
        "company_limited": "Восстанавливает по {hp} здоровья максимум {limit} бойцам своей роты в радиусе действия.",
        "allied_limited": "Восстанавливает по {hp} здоровья максимум {limit} союзным бойцам в радиусе действия.",
        "aura": "Действует максимум на {limit} союзных рот в радиусе.",
    },
    "en": {
        "single": "Restores {hp} health to one unit in the caster’s company.",
        "company": "Restores {hp} health to each unit of the caster’s company within the radius.",
        "company_limited": "Restores {hp} health each to up to {limit} units of the caster’s company within the radius.",
        "allied_limited": "Restores {hp} health each to up to {limit} allied units within the radius.",
        "aura": "Affects up to {limit} allied companies within the radius.",
    },
    "uk": {
        "single": "Відновлює {hp} од. здоров’я одному бійцю своєї роти.",
        "company": "Відновлює {hp} од. здоров’я кожному бійцю своєї роти в радіусі дії.",
        "company_limited": "Відновлює по {hp} од. здоров’я щонайбільше {limit} бійцям своєї роти в радіусі дії.",
        "allied_limited": "Відновлює по {hp} од. здоров’я щонайбільше {limit} союзним бійцям у радіусі дії.",
        "aura": "Діє щонайбільше на {limit} союзних рот у радіусі.",
    },
    "cs": {
        "single": "Obnovuje {hp} bodů zdraví jedné jednotce z roty sesilatele.",
        "company": "Obnovuje {hp} bodů zdraví každé jednotce z roty sesilatele v dosahu účinku.",
        "company_limited": "Obnovuje po {hp} bodech zdraví až {limit} jednotkám z roty sesilatele v dosahu účinku.",
        "allied_limited": "Obnovuje po {hp} bodech zdraví až {limit} spojeneckým jednotkám v dosahu účinku.",
        "aura": "Působí až na {limit} spojeneckých rot v dosahu účinku.",
    },
    "de": {
        "single": "Stellt {hp} Gesundheit bei einer Einheit aus der Kompanie des Zaubernden wieder her.",
        "company": "Stellt bei jeder Einheit aus der Kompanie des Zaubernden im Wirkungsradius {hp} Gesundheit wieder her.",
        "company_limited": "Stellt bei bis zu {limit} Einheiten aus der Kompanie des Zaubernden im Wirkungsradius je {hp} Gesundheit wieder her.",
        "allied_limited": "Stellt bei bis zu {limit} verbündeten Einheiten im Wirkungsradius je {hp} Gesundheit wieder her.",
        "aura": "Wirkt auf bis zu {limit} verbündete Kompanien im Wirkungsradius.",
    },
    "fr": {
        "single": "Rend {hp} points de vie à une unité de la compagnie du lanceur.",
        "company": "Rend {hp} points de vie à chaque unité de la compagnie du lanceur dans le rayon d’effet.",
        "company_limited": "Rend {hp} points de vie à chacune des unités de la compagnie du lanceur dans le rayon d’effet, jusqu’à {limit} unités.",
        "allied_limited": "Rend {hp} points de vie à chacune des unités alliées dans le rayon d’effet, jusqu’à {limit} unités.",
        "aura": "Affecte jusqu’à {limit} compagnies alliées dans le rayon d’effet.",
    },
}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def active_healing():
    audit.GAME = GAME
    nodes, _, _, sources, _ = audit.load()
    registry = audit.templates(nodes)
    template = sources["data/templates/template_abilitydefinition.tgi"]
    assert re.search(r"(?m)^[ 	]*fixed[ 	]+area = 0\b", template)
    assert re.search(r"(?m)^[ 	]*int[ 	]+max_targets = 0\b", template)
    plans = {}
    for node in nodes:
        if node.kind != "abilitydefinition" or not node.get("ids"):
            continue
        current = audit.effective(node, registry)
        name, ident = node.get("name"), node.get("ids").lower()
        targets = set(current.get("targets").upper().split())
        radius, limit = float(current.get("area", "0")), int(current.get("max_targets", "0"))
        heal = [audit.effective(effect, registry) for effect in current.children
                if effect.kind == "effect" and effect.attrs.get("template", "").lower() == "healeffect"]
        if ident == "gp_healing_aura":
            assert targets == {"+FRIEND", "+ORGANIZATION", "-ENEMY"} and radius and limit
            assert any(n.attrs.get("template", "").lower() == "periodichealmodifier"
                       for n in audit.walk(current.children))
            scope, hp = "aura", None
        elif node.attrs.get("template", "").lower() == "k2healspell" and heal:
            effect, = heal
            assert effect.get("targets", "null").lower() == "null"
            hp = int(effect.get("amount"))
            if targets == {"+SAME_ORGANIZATION", "+FRIEND"}:
                scope = "single" if not radius else "company_limited" if limit else "company"
            else:
                assert targets == {"+FRIEND", "+UNITS"} and radius and limit, (ident, targets, radius, limit)
                scope = "allied_limited"
        else:
            continue
        assert ident not in plans
        plans[ident] = dict(scope=scope, hp=hp, limit=limit, radius=radius,
                            targets=sorted(targets), source=node.source, name=name)
    expected = {
        "single": {"recovery", "recovery2", "recovery3", "dark_restoration", "dark_restoration2"},
        "company": {"heal", "heal2", "heal3", "revive", "revive2", "revive3"},
        "company_limited": {"dark_restoration3"},
        "allied_limited": {"dark_restoration_ambassador"},
        "aura": {"gp_healing_aura"},
    }
    assert {scope: {key for key, row in plans.items() if row["scope"] == scope}
            for scope in expected} == expected
    return plans


def rewrite(text, lang, keys):
    changed = {}

    def replace(match):
        prefix, key, old = match.groups()
        if key not in keys:
            return match[0]
        plan = keys[key]
        sentence = WORDING[lang][plan["scope"]].format(**plan)
        if plan["scope"] == "aura":
            new = old.rstrip(".") + ". " + sentence
        else:
            boundary = next((match for match in re.finditer(r"\. (?=\S)", old)
                             if old[match.end()].isupper()), None)
            first, tail = (old[:boundary.start()], old[boundary.end():]) if boundary else (old, "")
            assert re.search(rf"\b{plan['hp']}\b", first), (key, old, plan)
            new = sentence + (" " + tail if tail else "")
        assert key not in changed and new != old
        changed[key] = (old, new)
        return prefix + '"' + new + '"'

    result = re.sub(r'(?m)^([ \t]*(paws_tip_(?:ability|inline)_\w+)[ \t]*=[ \t]*)"([^"\r\n]*)"',
                    replace, text)
    assert changed.keys() == keys.keys(), keys.keys() - changed.keys()
    return result, changed


def main():
    static = active_healing()
    keys = {}
    native_hints = (WS / "work/recruit-tooltip-scroll-20261208/hints.h").read_text("utf-8-sig")
    for ability, plan in static.items():
        key = "paws_tip_ability_" + ability
        fallback = "paws_tip_inline_" + sha(plan["name"].encode())[:16]
        for label in (key, fallback):
            assert ('L"' + label + '"') in native_hints
            keys[label] = plan
    files, locales = {}, {}
    with zipfile.ZipFile(RUNTIME) as source:
        assert sha(RUNTIME.read_bytes()).upper() == (
            "3B067AB808D3BF068A4DE885F5E0DEB2B0385C1112B0737879292F806B8F3FC8"
        )
        for wire_path in source.namelist():
            if not wire_path.startswith("payload/") or not wire_path.lower().endswith("/" + FILENAME):
                continue
            path = wire_path.removeprefix("payload/")
            raw = source.read(wire_path)
            assert (GAME / path).read_bytes() == raw and raw.startswith(b"\xff\xfe"), path
            language = "en" if path.startswith("data/") else path.split("/")[0].split("_")[-1]
            output, changes = rewrite(raw.decode("utf-16"), language, keys)
            if language in locales:
                assert locales[language] == changes
            locales[language] = changes
            after = output.encode("utf-16")
            target = OUT / "overlay" / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(after)
            files[path] = dict(before=sha(raw), after=sha(after), language=language)
    assert len(files) == 16 and locales.keys() == WORDING.keys()
    (OUT / "verification.json").write_text(json.dumps(dict(
        passed=True, spells=static, files=files, languages=sorted(locales), descriptions=locales,
    ), ensure_ascii=False, indent=2) + "\n", "utf-8")
    print(f"Verified {len(static)} healing abilities, {len(keys)} description keys, {len(locales)} languages.")


def stage_test(output=OUT, receipt_key="healingTooltips"):
    assert GAME.resolve() == GAME and GAME.drive == "G:"
    inventory = subprocess.check_output(
        ["powershell.exe", "-NoProfile", "-Command",
         "Get-CimInstance Win32_Process -Filter \"Name = 'k2.exe'\" | Select-Object -ExpandProperty ExecutablePath"],
        text=True, timeout=12, creationflags=subprocess.CREATE_NO_WINDOW,
    )
    assert not any(Path(path).resolve().parent == GAME for path in inventory.splitlines() if path), "Test copy is in use"
    closure = json.loads((output / "native01/closure.json").read_bytes())
    assert closure["passed"] and closure["exited"] and not closure["forced"]
    checks = json.loads((output / "verification.json").read_bytes())
    receipt = TEST / "build-receipt.json"
    original_receipt = receipt.read_bytes()
    build = json.loads(original_receipt)
    assert build["testOnly"] and not build["published"] and build["limits"]["above1536"] == 4
    edits = []
    for path, hashes in checks["files"].items():
        target = GAME / path
        before, after = target.read_bytes(), (output / "overlay" / path).read_bytes()
        assert sha(before) in (hashes["before"], hashes["after"]) and sha(after) == hashes["after"], path
        edits.append((target, before, after))
    file_pins = {path: row["after"] for path, row in checks["files"].items()}
    if receipt_key != "healingTooltips":
        build["healingTooltips"]["files"] = file_pins
    build[receipt_key] = dict(abilities=len(checks["spells"]), languages=checks["languages"],
                              files=file_pins)
    edits.append((receipt, original_receipt, (json.dumps(build, ensure_ascii=False, indent=2) + "\n").encode()))

    def install(target, data):
        temporary = target.with_name("." + target.name + ".heal.tmp")
        with temporary.open("xb") as stream:
            stream.write(data)
        os.replace(temporary, target)

    applied = []
    try:
        for path, before, after in edits:
            install(path, after)
            applied.append((path, before))
            assert path.read_bytes() == after
    except Exception:
        for path, before in reversed(applied):
            install(path, before)
        raise
    print(TEST / "Start Arcane Wars Test.cmd", flush=True)


if __name__ == "__main__":
    if sys.argv[1:] == ["--stage-test"]:
        stage_test()
    else:
        main()
