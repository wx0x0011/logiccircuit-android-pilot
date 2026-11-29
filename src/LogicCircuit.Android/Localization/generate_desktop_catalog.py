# SPDX-License-Identifier: GPL-3.0-only
"""Rebuild the mobile UI catalog from the pinned desktop Sources/LogicCircuit directory."""
import argparse
import json
import re
from pathlib import Path
from xml.etree import ElementTree

# Includes controls created from descriptors at runtime as well as explicit desktop dialogs.
LABEL_PREFIXES = (
    "MenuHeader", "Command", "Title", "Caption", "Category", "Name", "PinSide",
    "PinTypeName", "GateShape", "SplitterDirection", "LedMatrixType", "SymbolShape",
    "MemoryOnStart", "SensorType", "ColorPicker", "TextFileFormat", "HdlExport",
    "ToolTipDescriptor",
)
EXTRA_KEYS = {
    "Ready", "Loading", "PowerOn", "PowerOff", "MessageWarning", "CircuitProjectName",
    "LogicalCircuitName", "CircuitProbeName", "TextNotation", "ImportTitle",
    "ErrorBadHexNumber", "ErrorBadIntegerInRange", "MessageInputOutputPinsMissing", "MessageNotUsed",
}
# Alternate labels actually used by Android controls. Use the localized resource, retaining
# its punctuation. Do not apply global case folding, trim colons, or rewrite format strings.
ALIASES = {
    "7-Segment": "Gate7SegName", "AND": "GateAndName", "NAND": "GateAndNotName",
    "OR": "GateOrName", "NOR": "GateOrNotName", "NOT": "GateNotName", "XOR": "GateXorName",
    "XNOR": "GateXorNotName", "Sound": "NameSound", "Bits / Pixel": "CaptionGraphicsArrayBPP",
    "Bit width": "CaptionBitWidth", "Bits per pixel": "CaptionGraphicsArrayBPP",
    "Pin count": "CaptionSplitterPinNumber", "Pin Count": "CaptionSplitterPinNumber",
    "Toggle": "TitleIsToggle", "Zoom:": "TitleZoom", "Sensor type": "CaptionSensorType",
    "Address bits": "CaptionAddressBitWidth", "Data bits": "CaptionDataBitWidth",
    "Logical Circuit": "CommandCircuitCurrent", "Project": "TitleProject",
    "Display": "TitleDisplayOptions", "Name": "CaptionName", "Type": "CaptionLedMatrixType",
    "Current circuit": "TitleCurrent", "Save As": "CommandFileSaveAs",
    "Frequency": "TitleFrequency", "Actual frequency": "TitleActualFrequency",
    "Maximum speed": "TitleIsMaximumSpeed1", "Zoom": "TitleZoom",
    "Power off": "PowerOff", "Power on": "PowerOn",
    "Color": "ToolTipFontColor", "Choose font size": "ToolTipFontSize",
    "Saved {0}": "FileSaved",
}
# Preserve Android's visible interaction cue when the original caption has none.
DECORATED = {
    "Tri-state ↑": ("GateTriStateName", " ↑"), "Tri-state ↓": ("GateTriStateName", " ↓"),
    "New Logical Circuit…": ("CommandCircuitNew", "…"),
    "Delete Current Circuit…": ("CommandCircuitDelete", "…"),
}
PLACEHOLDER = re.compile(r"(?<!\{)\{(\d+)(?:,[^}:]+)?(?::[^}]+)?\}(?!\})")


def strings(file):
    return {row.attrib["name"]: row.findtext("value", "") for row in
            ElementTree.parse(file).findall("data") if "type" not in row.attrib}


def display(key, value):
    if key.startswith(("MenuHeader", "Command", "Title", "Caption", "ColorPicker")):
        # WPF access keys. East Asian translations often reserve a separate (_F) suffix.
        value = re.sub(r" ?[（(]_[A-Za-z0-9][）)]", "", value)
        value = value.replace("__", "\x00").replace("_", "").replace("\x00", "_")
    return value


def build(desktop, android):
    source = (desktop / "App.xaml.cs").read_text("utf-8-sig")
    release_list = re.search(r"string\[\] availableCultureNames\s*=\s*\{([^}]*)\}", source).group(1)
    tags = re.findall(r'"([\w-]+)"', release_list)
    directory = desktop / "Properties"
    neutral = strings(directory / "Resources.resx")
    satellites = {tag: strings(directory / f"Resources.{tag}.resx") for tag in tags[1:]}
    if tags[0] != "en" or len(tags) != len(set(tags)):
        raise ValueError("Invalid desktop language list")
    available = set(neutral)
    unknown = (set(ALIASES.values()) | {key for key, _ in DECORATED.values()}) - available
    if unknown:
        raise ValueError(f"Unknown desktop aliases: {sorted(unknown)}")
    # Include additional resources consumed by exact English label or upstream resource key.
    used_literals = set()
    for cs in android.rglob("*.cs"):
        if any(part in {"bin", "obj", "ThirdParty"} for part in cs.relative_to(android).parts):
            continue
        used_literals.update(re.findall(r'"([^"\r\n\\]*)"', cs.read_text("utf-8-sig")))
    keys = {k for k, v in neutral.items() if k.startswith(LABEL_PREFIXES) or
            (k.startswith("Gate") and k.endswith("Name")) or k in used_literals or
            display(k, v) in used_literals}
    keys.update(EXTRA_KEYS & available)
    keys.update(ALIASES.values())
    keys.update(key for key, _ in DECORATED.values())
    # A key is authoritative when a caller supplies it. The secondary text index gives
    # menu and command captions priority over less specific matching English captions.
    def priority(k):
        return (next((i for i, prefix in enumerate(("MenuHeader", "Command", "Caption", "Title")) if k.startswith(prefix)), 4), k)
    rows = {}
    omitted = 0
    for key in sorted(keys, key=priority):
        original = display(key, neutral[key])
        values = [original]
        for tag in tags[1:]:
            fields = satellites[tag]
            # The upstream zh-Hans command says "Import Image". Its matching dialog title
            # correctly says "Export Image"; use that existing translation for the command.
            lookup = "TitleExportImage" if (tag, key) == ("zh-Hans", "CommandFileExportImage") else key
            translation = display(lookup, fields.get(lookup, ""))
            if translation and set(PLACEHOLDER.findall(translation)) != set(PLACEHOLDER.findall(original)):
                omitted += 1
                translation = ""
            values.append(translation or None)
        rows[key] = values
    return {"tags": tags, "aliases": ALIASES, "decorated": DECORATED, "rows": rows}, omitted


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("desktop", type=Path, help="upstream Sources/LogicCircuit directory")
    args = parser.parse_args()
    location = Path(__file__).resolve().parent
    catalog, omitted = build(args.desktop, location.parent)
    compact = lambda value: json.dumps(value, ensure_ascii=False, separators=(",", ":"))
    # One source resource per line makes changes reviewable without expanding each locale to a line.
    text = "{\n" + "".join(f'  "{key}":{compact(catalog[key])},\n' for key in ("tags", "aliases", "decorated"))
    text += '  "rows":{\n' + ",\n".join("    " + compact(k) + ":" + compact(v) for k, v in catalog["rows"].items()) + "\n  }\n}\n"
    (location / "DesktopTranslations.json").write_bytes(text.encode("utf-8"))
    print(f"{len(catalog['rows'])} resources, {len(catalog['tags'])} languages, {omitted} incompatible format translations omitted")


if __name__ == "__main__":
    main()

