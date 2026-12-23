"""Separa o app publicado em duas pastas, para o instalador de atualização levar só o que muda de uma versão para outra.

  python tools/split_publish.py publish

publish/base  o .NET e o Windows SDK (cerca de 50 MB no instalador), iguais enquanto a versão do .NET não mudar
publish/app   o LauncherAPP e as bibliotecas dele (cerca de 5 MB)

Em publish/base fica também o base.id, um código do conteúdo exato dela. O app só baixa a atualização pequena quando o
código da instalação é o mesmo da versão nova; se não for, baixa o instalador completo. Mostra o código no final.
"""

import hashlib
import json
import pathlib
import shutil
import sys


def main(publish: pathlib.Path) -> None:
    deps = json.loads((publish / "LauncherAPP.deps.json").read_text(encoding="utf-8"))
    runtime = set()
    for libraries in deps["targets"].values():
        for name, library in libraries.items():
            if name.startswith("runtimepack."):
                for group in ("runtime", "native"):
                    runtime.update(pathlib.PurePosixPath(f).name for f in library.get(group, {}))

    digest = hashlib.sha256()
    files = sorted((f.relative_to(publish).as_posix(), f) for f in publish.rglob("*") if f.is_file())
    count = 0
    for relative, file in files:
        # Os textos traduzidos do .NET não aparecem na lista: "pt-BR/X.resources.dll" acompanha X.dll.
        is_base = relative in runtime or file.name.endswith(".resources.dll") and file.name.replace(".resources.dll", ".dll") in runtime
        if is_base:
            count += 1
            digest.update(f"{relative}\0{hashlib.sha256(file.read_bytes()).hexdigest()}\n".encode())
        target = publish / ("base" if is_base else "app") / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.move(file, target)

    if count < 100 or not (publish / "app" / "LauncherAPP.exe").exists():
        sys.exit(f"Publicação inesperada: {count} arquivos do .NET. O app foi publicado como um único .exe?")

    for folder in sorted((d for d in publish.iterdir() if d.is_dir() and d.name not in ("app", "base")), reverse=True):
        shutil.rmtree(folder)  # só sobraram pastas vazias

    base_id = digest.hexdigest()[:16]
    (publish / "base" / "base.id").write_text(base_id, encoding="ascii")
    print(base_id)


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]))
