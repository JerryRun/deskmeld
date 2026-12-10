"""Package the Windows build after running build.cmd."""

import argparse
import hashlib
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile


ROOT = Path(__file__).resolve().parents[1]
# Keep the packaged runtime in sync with tools/RestoreTerminal.cs.
FILES = (
    "DeskMeld.exe",
    "DeskMeld.exe.config",
    "DeskMeld.ico",
    "LICENSE",
    "README.md",
    "CHANGELOG.md",
    "docs/BUILD.md",
    "docs/DEVELOPMENT-PLAN.md",
    "docs/screenshots/deskmeld-main.png",
    "docs/screenshots/deskmeld-tabs.png",
    "docs/screenshots/deskmeld-terminal.png",
    "docs/screenshots/deskmeld-browser.png",
    "runtime/EasyWindowsTerminalControl.dll",
    "runtime/Microsoft.Terminal.Control.dll",
    "runtime/Microsoft.Terminal.Wpf.dll",
    "runtime/OpenConsole.exe",
    "runtime/System.Buffers.dll",
    "runtime/System.Memory.dll",
    "runtime/System.Numerics.Vectors.dll",
    "runtime/System.Runtime.CompilerServices.Unsafe.dll",
    "runtime/conpty.dll",
    "third-party/EasyWindowsTerminalControl.txt",
    "third-party/README.md",
    "third-party/WindowsTerminal.NOTICE.txt",
    "third-party/WindowsTerminal.txt",
)


def package(output):
    for name in FILES:
        path = ROOT / name
        if not path.is_file() or not path.stat().st_size:
            raise SystemExit(f"Missing or empty release file: {name}. Run build.cmd first.")

    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=output.parent) as temporary:
        archive = Path(temporary) / output.name
        with ZipFile(archive, "w", compression=ZIP_DEFLATED) as zip_file:
            for name in FILES:
                zip_file.write(ROOT / name, name)
        with ZipFile(archive) as zip_file:
            if set(zip_file.namelist()) != set(FILES) or zip_file.testzip() is not None:
                raise SystemExit("Release ZIP failed verification")
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        archive.replace(output)
    output.with_suffix(".sha256").write_text(f"{digest}  {output.name}\n", encoding="ascii")
    print(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, nargs="?", default=ROOT / "release/DeskMeld-dev-win-x64.zip")
    package(parser.parse_args().output)
