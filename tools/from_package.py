#!/usr/bin/env python3
"""Takes the models and pictures out of a released package, so that the whole mod can be built from this checkout.

    python3 tools/from_package.py refined-bodies-X.Y.Z.kiln

A .kiln file is a zip. blocks/, models/, textures/ and assets/ are too large for a git repository and stay out of it (.gitignore)."""
import sys, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FOLDERS = ("blocks/", "models/", "textures/", "assets/")

if len(sys.argv) != 2: sys.exit(__doc__)
with zipfile.ZipFile(sys.argv[1]) as package:
    if "RefinedBodies.dll" not in package.namelist(): sys.exit("This is not a package of Refined Bodies.")
    files = [i for i in package.infolist() if i.filename.startswith(FOLDERS) and not i.is_dir()]
    for i in files:
        to = (ROOT / i.filename).resolve()
        if not to.is_relative_to(ROOT): sys.exit(f"{i.filename} would land outside of this folder.")
        to.parent.mkdir(parents=True, exist_ok=True)
        to.write_bytes(package.read(i))
print(f"{len(files)} files, {sum(i.file_size for i in files) / 1e6:.0f} MB. Now: dotnet build -c Release -t:KilnPack")
