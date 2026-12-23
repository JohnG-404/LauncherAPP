"""Atualiza src/LauncherApp.Detection/Art/Data/logos.txt com os nomes do catálogo Dashboard Icons.

Uso: python tools/update-logos.py
"""
import json
import pathlib
import re
import urllib.request

SOURCE = "https://raw.githubusercontent.com/homarr-labs/dashboard-icons/main/metadata.json"
TARGET = pathlib.Path(__file__).parent.parent / "src/LauncherApp.Detection/Art/Data/logos.txt"

# Palavras comuns: um app chamado "Files" ou "Video" quase nunca é o do catálogo.
GENERIC = set("""
admin audio backup bible bookmarks books browser calculator calendar camera chat clock cloud code contacts control
dashboard documents downloads drive driver editor email file files finance game games health home installer launcher link
mail maps media monitor movies music network news notes paint people phone photos player podcast power printer radio
reader recorder remote scanner search server settings setup store tasks terminal tips todo tv updater video viewer
weather wiki
""".split())


def keep(slug: str) -> bool:
    return (
        slug not in GENERIC
        and re.fullmatch(r"[a-z0-9-]+", slug) is not None
        and len(slug.replace("-", "")) >= 3
        and re.search(r"-(light|dark|kawaii)$", slug) is None
    )


with urllib.request.urlopen(SOURCE) as response:
    slugs = sorted(s for s in json.load(response) if keep(s))

TARGET.write_text("\n".join(slugs) + "\n", encoding="utf-8", newline="\n")
print(f"{len(slugs)} logos em {TARGET}")
