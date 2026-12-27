"""Writes repo.json, the file friends add under Custom Plugin Repositories.

Usage: python scripts/make_repo.py <built manifest json> <output repo.json>
"""
import json
import sys
import time

REPO = "moralevi/Rarity"
DOWNLOAD = f"https://github.com/{REPO}/releases/latest/download/latest.zip"
ICON = f"https://raw.githubusercontent.com/{REPO}/main/images/icon.png"


def main(manifest_path: str, output_path: str) -> None:
    with open(manifest_path, encoding="utf-8-sig") as handle:
        entry = json.load(handle)

    for key in ("Name", "InternalName", "AssemblyVersion", "DalamudApiLevel"):
        if not entry.get(key):
            sys.exit(f"The manifest has no {key}")

    entry.update(
        IconUrl=ICON,
        DownloadLinkInstall=DOWNLOAD,
        DownloadLinkUpdate=DOWNLOAD,
        DownloadLinkTesting=DOWNLOAD,
        IsHide=False,
        IsTestingExclusive=False,
        LastUpdate=str(int(time.time())),
    )
    with open(output_path, "w", encoding="utf-8") as handle:
        json.dump([entry], handle, indent=2)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
