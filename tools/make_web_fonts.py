"""Cuts the landing page's fonts from the original open source files and records what each one can draw.

  python tools/make_web_fonts.py FOLDER_WITH_TTF_FILES     -> site/fonts/*.woff2, site/fonts.json
Only fonts under the SIL Open Font License without a reserved font name are used, so subsetting is allowed.
"""
import io, json, os, sys
from concurrent.futures import ProcessPoolExecutor
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "site")
TEXT = [*range(0x20, 0x7F), *range(0xA0, 0x180), *range(0x2010, 0x2027), 0x2030, 0x2039, 0x203A, *range(0x20A0, 0x20C1), 0x2122, 0x2190, 0x2192, 0x2212]
# file, name on the page, fixed axis values (None in a pair keeps the axis variable)
FONTS = [
    ("archivo", "Archivo", {}), ("playfair", "Playfair Display", {"wght": 900}), ("unbounded", "Unbounded", {"wght": 800}), ("unifraktur", "UnifrakturCook", None),
    ("anybody", "Anybody", {}), ("bricolage", "Bricolage Grotesque", {"wght": 700, "wdth": 75, "opsz": 96}), ("bigshoulders", "Big Shoulders", {"wght": 800, "opsz": 72}),
    ("instrumentserif", "Instrument Serif", None), ("chango", "Chango", None), ("pacifico", "Pacifico", None), ("limelight", "Limelight", None), ("spacemono", "Space Mono", None),
    ("caveat", "Caveat", {"wght": 700}), ("league", "League Gothic", {"wdth": 100}), ("monoton", "Monoton", None), ("bowlby", "Bowlby One", None), ("unica", "Unica One", None), ("fraunces", "Fraunces", {"wght": 900, "SOFT": 100, "WONK": 0, "opsz": 144}),
]


def cut(job):
    folder, (file, name, axes) = job
    f = TTFont(os.path.join(folder, file + ".ttf")); licence = " ".join(filter(None, (f["name"].getDebugName(0), f["name"].getDebugName(13))))
    if "Reserved" in licence or "Open Font License" not in licence:
        return file, name, None, 0, licence[:140]
    if axes:
        f = instantiateVariableFont(f, axes)
    have = [c for c in TEXT if c in f.getBestCmap()]
    o = subset.Options(); o.flavor = "woff2"; o.layout_features = ["kern", "liga", "mark", "mkmk", "ccmp", "locl"]; o.name_IDs = [0, 1, 2, 13, 14]; o.hinting = False
    s = subset.Subsetter(o); s.populate(unicodes=have); s.subset(f)
    f.flavor = "woff2"; path = os.path.join(OUT, "fonts", file + ".woff2"); f.save(path)
    return file, name, [c for c in TEXT if c not in have], os.path.getsize(path), ""


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8"); os.makedirs(os.path.join(OUT, "fonts"), exist_ok=True); table = {}
    with ProcessPoolExecutor(4) as pool:
        for file, name, lacks, size, why in pool.map(cut, [(sys.argv[1], f) for f in FONTS]):
            if lacks is None: print(f"left out {name}: {why}"); continue
            table[file] = {"name": name, "lacks": "".join(map(chr, lacks))}; print(f"{name:22}{size / 1024:6.0f} KB  peso {'no' if 0x20B1 in lacks else 'yes'}")
    json.dump(table, open(os.path.join(OUT, "fonts.json"), "w", encoding="utf-8"), ensure_ascii=False)
