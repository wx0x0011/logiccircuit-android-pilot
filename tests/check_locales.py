"""Check the shipped catalogs and their matching Android per-app language resources."""
import json
import re
from pathlib import Path
from xml.etree import ElementTree


APP = Path(__file__).resolve().parents[1] / "src" / "LogicCircuit.Android"
RESOURCES = APP / "Resources"


def unique_keys(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate translation key: {key}")
        result[key] = value
    return result


def catalog(name):
    path = APP / "Localization" / (name + ".json")
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_keys)


def validate_format(original, translated, tag):
    # Translators may reorder or repeat positional arguments.
    field = r"(?<!\{)\{(\d+)(?=[}:,])"
    if set(re.findall(field, original)) != set(re.findall(field, translated)):
        raise ValueError(f"Format arguments differ in {tag}: {original!r} → {translated!r}")


def main():
    desktop = catalog("DesktopTranslations")
    mobile = catalog("AndroidTranslations")
    tags, rows = desktop["tags"], desktop["rows"]
    config = ElementTree.parse(RESOURCES / "xml" / "locales_config.xml")
    android_name = "{http://schemas.android.com/apk/res/android}name"
    declared = [locale.attrib[android_name] for locale in config.getroot()]
    assert tags == declared and len(set(tags)) == len(tags) and tags[0] == "en"
    assert set(mobile) == set(tags) - {"en"}
    for key in (*desktop["aliases"].values(), *(entry[0] for entry in desktop["decorated"].values())):
        assert key in rows, key
    for tag in tags:
        folder = "values" if tag == "en" else (
            "values-b+" + tag.replace("-", "+") if "-" in tag or tag == "he" else "values-" + tag)
        label = ElementTree.parse(RESOURCES / folder / "language.xml").find("string[@name='lc_language']")
        assert label is not None and label.text, tag
    for key, row in rows.items():
        assert len(row) == len(tags) and row[0], key
        if key.startswith("MenuHeader") or key in ("CommandToolsOptions", "TitleCulture"):
            assert all(row), key
        for tag, translated in zip(tags, row):
            if translated:
                validate_format(row[0], translated, tag)
    desktop_labels = {row[0]: row for row in rows.values()}
    desktop_labels.update((label, rows[key]) for label, key in desktop["aliases"].items())
    for tag, strings in mobile.items():
        for action in ("Follow system", "Screen orientation", "Selection Tool", "Wire Tool",
                       "Zoom to Fit", "Project Panel", "Move endpoint…", "Android tools"):
            assert strings.get(action) or (action in desktop_labels and desktop_labels[action][tags.index(tag)]), (tag, action)
        for original, translated in strings.items():
            assert translated.strip(), (tag, original)
            validate_format(original, translated, tag)
    print(f"{len(tags)} languages, {len(rows)} desktop entries, "
          f"{sum(map(len, mobile.values()))} Android translations verified")


if __name__ == "__main__":
    main()
