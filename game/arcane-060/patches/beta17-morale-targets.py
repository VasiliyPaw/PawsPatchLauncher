"""Localize the company receiving morale from every positive instant morale effect."""

from decimal import Decimal
import json
from pathlib import Path
import re
import sys
import zipfile


WORK = Path(__file__).resolve().parent
WS = WORK.parents[1]
OUT = WS / "outputs/tooltip-morale-targets-20261209"
sys.path.insert(0, str(WS / "work/tooltip-heal-targets-20261209"))
import prepare as healing


NUMBER = r"(?P<amount>\d+(?:[.,]\d+)?)"
ORIGINAL = {
    "en": rf"Restores {NUMBER} morale for allied targets\.",
    "ru": rf"Восстанавливает {NUMBER} боевого духа для союзных целей\.",
    "uk": rf"Відновлює {NUMBER} од\. бойового духу союзним цілям\.",
    "cs": rf"Obnovuje {NUMBER} bod(?:ů|y|u)? morálky spojeneckým cílům\.",
    "de": rf"Stellt {NUMBER} Moral bei verbündeten Zielen wieder her\.",
    "fr": rf"Rend {NUMBER} points? de moral aux cibles alliées\.",
}
WORDING = {
    "ru": (
        "Восстанавливает {amount} ед. боевого духа всей своей роте.",
        "Своя рота получает по {amount} ед. боевого духа за каждого бойца, которого затронула способность.",
        "Каждая союзная рота получает по {amount} ед. боевого духа за каждого своего бойца, которого затронул эффект.",
        "При гибели духа каждая союзная рота получает по {amount} ед. боевого духа за каждого своего бойца в радиусе {radius} м. Не более {limit} бойцов.",
    ),
    "en": (
        "Restores {amount} morale to the caster’s whole company.",
        "The caster’s company gains {amount} morale for each of its affected units.",
        "Each allied company gains {amount} morale for each of its affected units.",
        "When the spirit dies, each allied company gains {amount} morale for each of its units within {radius} m, up to {limit} units in total.",
    ),
    "uk": (
        "Відновлює {amount} од. бойового духу всій своїй роті.",
        "Своя рота отримує по {amount} од. бойового духу за кожного бійця, якого зачепила здібність.",
        "Кожна союзна рота отримує по {amount} од. бойового духу за кожного свого бійця, якого зачепив ефект.",
        "Коли дух гине, кожна союзна рота отримує по {amount} од. бойового духу за кожного свого бійця в радіусі {radius} м. Загалом до {limit} бійців.",
    ),
    "cs": (
        "Obnovuje {amount} bodů morálky celé vlastní rotě.",
        "Vlastní rota získá {amount} bodů morálky za každou svou zasaženou jednotku.",
        "Každá spojenecká rota získá {amount} bodů morálky za každou svou zasaženou jednotku.",
        "Po smrti ducha získá každá spojenecká rota {amount} bod morálky za každou svou jednotku v okruhu {radius} m, nejvýše za {limit} jednotek celkem.",
    ),
    "de": (
        "Stellt {amount} Moral für die gesamte eigene Kompanie wieder her.",
        "Die eigene Kompanie erhält {amount} Moral pro betroffener Einheit.",
        "Jede verbündete Kompanie erhält {amount} Moral pro betroffener eigener Einheit.",
        "Beim Tod des Geists erhält jede verbündete Kompanie {amount} Moral pro eigener Einheit im Umkreis von {radius} m, für insgesamt bis zu {limit} Einheiten.",
    ),
    "fr": (
        "Rend {amount} points de moral à toute la compagnie du lanceur.",
        "La compagnie du lanceur gagne {amount} points de moral par unité touchée.",
        "Chaque compagnie alliée gagne {amount} point de moral par unité touchée.",
        "À la mort de l’esprit, chaque compagnie alliée gagne {amount} point de moral par unité dans un rayon de {radius} m, jusqu’à {limit} unités au total.",
    ),
}

SINGLE = {"recovery", "recovery2", "recovery3", "battlecry"}
AREA = {"revive", "revive2", "revive3", "valor", "valor2", "valor3", "rally"}
FIELD_AURA = "courage_ability"
FIELD_POWER = "gp_courage"
STRING = re.compile(r'(?m)^([ \t]*(paws_tip_(?:ability|inline|death)_\w+)[ \t]*=[ \t]*)"([^"\r\n]*)"')


def plans():
    audit = healing.audit
    audit.GAME = healing.GAME
    nodes, _, _, sources, _ = audit.load()
    registry = audit.templates(nodes)
    template = sources["data/templates/template_abilitydefinition.tgi"]
    assert re.search(r"(?m)^[ \t]*fixed[ \t]+attenuation_factor_max = 1\b", template)
    rows, skipped_modifiers = {}, set()
    aliases = {}
    for root in nodes:
        if root.kind == "template":
            continue
        for node in audit.walk([root]):
            if node.kind != "abilitydefinition":
                continue
            definition = audit.effective(node, registry)
            ident, name = node.get("ids").lower(), node.get("name")
            targets = set(definition.get("targets").upper().split())
            area = Decimal(definition.get("area", "0"))
            limit = int(definition.get("max_targets", "0"))
            modifiers = list(audit.walk(definition.children))
            if any(row.get("attribute").upper() == "MORALE" for row in modifiers):
                skipped_modifiers.add(ident)
            if ident == FIELD_POWER:
                summons = [row for row in definition.children
                           if row.attrs.get("template", "").lower() == "summoneffect"]
                summon, = summons
                assert summon.get("object_ids").lower() == "courage_object"
            for child in definition.children:
                if child.kind != "effect":
                    continue
                effect = audit.effective(child, registry)
                if effect.get("type").upper() != "MORALE_GAIN":
                    continue
                amount = Decimal(effect.get("amount"))
                assert ident and name and amount > 0 and ident not in rows
                assert effect.get("targets", "null").lower() == "null"
                assert Decimal(definition.get("attenuation_factor_max", "1")) == 1
                if ident in SINGLE:
                    assert targets == ({"+SAME_ORGANIZATION", "+ORGANIZATION"} if ident == "battlecry"
                                       else {"+SAME_ORGANIZATION", "+FRIEND"})
                    assert (area > 0) == (ident == "battlecry")
                    scope = 0
                elif ident in AREA:
                    assert targets == {"+SAME_ORGANIZATION", "+FRIEND"} and area > 0
                    scope = 1
                else:
                    assert ident == FIELD_AURA and root.get("ids").lower() == "courage_object"
                    assert targets == {"+FRIEND", "-ORGANIZATION", "-BUILDINGS", "-WALLS"} and area > 0 and limit
                    assert any(death.kind == "ondeathability" and node in death.children
                               for death in audit.walk([root]))
                    scope = 2
                rows[ident] = dict(scope=scope, amount=str(amount), source=node.source,
                                   targets=sorted(targets), radius=str(area), limit=limit)
                if scope == 2:
                    aliases["paws_tip_death_" + healing.sha(root.get("ids").encode())[:20]] = ident
                    aliases["paws_tip_ability_" + FIELD_POWER] = ident
                else:
                    aliases["paws_tip_ability_" + ident] = ident
                    aliases["paws_tip_inline_" + healing.sha(name.encode())[:16]] = ident
    assert rows.keys() == SINGLE | AREA | {FIELD_AURA}
    assert skipped_modifiers == {"spirit_of_battle", "spirit_of_battle2", "spirit_of_battle3"}
    return rows, aliases, sorted(skipped_modifiers)


def rewrite(text, lang, rows, aliases):
    results = {}

    def replace(match):
        prefix, key, old = match.groups()
        if key not in aliases:
            return match[0]
        plan = rows[aliases[key]]
        amount = Decimal(plan["amount"])
        shown = format(amount.normalize(), "f")
        if lang != "en":
            shown = shown.replace(".", ",")
        scope = 3 if key == "paws_tip_ability_" + FIELD_POWER else plan["scope"]
        radius = format(Decimal(plan["radius"]).normalize(), "f")
        message = WORDING[lang][scope].format(amount=shown, radius=radius, limit=plan["limit"])
        if scope == 3:
            changed = old.rstrip(".") + ". " + message
        else:
            found = list(re.finditer(ORIGINAL[lang], old))
            occurrence, = found
            assert Decimal(occurrence["amount"].replace(",", ".")) == amount, (key, old, plan)
            changed = old[:occurrence.start()] + message + old[occurrence.end():]
        assert changed != old and key not in results
        results[key] = (old, changed)
        return prefix + '"' + changed + '"'

    new = STRING.sub(replace, text)
    assert results.keys() == aliases.keys(), aliases.keys() - results.keys()
    assert not any(re.search(ORIGINAL[lang], after) for _, after in results.values())
    return new, results


def main():
    rows, aliases, timed = plans()
    heal_rows = healing.active_healing()
    heal_keys = {key: row for ident, row in heal_rows.items()
                 for key in ("paws_tip_ability_" + ident,
                             "paws_tip_inline_" + healing.sha(row["name"].encode())[:16])}
    old_overlay = json.loads((healing.OUT / "verification.json").read_bytes())
    hints = (WS / "work/recruit-tooltip-scroll-20261208/hints.h").read_text("utf-8-sig")
    assert all(f'L"{key}"' in hints for key in aliases)
    files, locale = {}, {}
    with zipfile.ZipFile(healing.RUNTIME) as release:
        for path, hashes in old_overlay["files"].items():
            raw = release.read("payload/" + path)
            candidate = (healing.GAME / path).read_bytes()
            assert healing.sha(raw) == hashes["before"] and healing.sha(candidate) == hashes["after"], path
            lang = hashes["language"]
            healed, _ = healing.rewrite(raw.decode("utf-16"), lang, heal_keys)
            assert "роти. здоров’я" not in healed and "дії. здоров’я союзним" not in healed
            modified, changes = rewrite(healed, lang, rows, aliases)
            if lang in locale:
                assert locale[lang] == changes
            locale[lang] = changes
            result = modified.encode("utf-16")
            target = OUT / "overlay" / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(result)
            files[path] = dict(before=hashes["after"], after=healing.sha(result),
                               releasedBase=hashes["before"], language=lang)
    assert len(files) == 16 and locale.keys() == WORDING.keys()
    (OUT / "verification.json").write_text(json.dumps(dict(
        passed=True, spells=rows, timedMoraleBonus=timed, files=files,
        languages=sorted(locale), descriptions=locale,
    ), ensure_ascii=False, indent=2) + "\n", "utf-8")
    print(f"Verified {len(rows)} instant morale effects, {len(aliases)} description keys, {len(locale)} languages.")


if __name__ == "__main__":
    if sys.argv[1:] == ["--native-review"]:
        from native_review import main as native_review
        native_review(OUT)
    elif sys.argv[1:] == ["--stage-test"]:
        healing.stage_test(OUT, "moraleTooltips")
    else:
        main()
