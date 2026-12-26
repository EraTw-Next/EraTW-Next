"""Godot route checks shared by prebuilt launchers and real-host probes."""
from pathlib import Path
import os
import re
import stat

WORKBENCH = "res://Next/NextWorkbench.tscn"
ALIASES = ("res://first_window.tscn", "res://main.tscn")


def verify_modern_entries(host: Path) -> None:
    """Reject an uncomposed or mixed project before Godot loads any scene."""
    def read(name: str) -> str:
        path = host
        for part in Path(name).parts:
            path /= part
            info = path.lstat()
            if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                raise ValueError(f"Linked entry path: {path}")
        return path.read_text(encoding="utf-8-sig")

    for name in ("project.godot", "override.cfg"):
        if name == "override.cfg" and not os.path.lexists(host / name):
            continue
        section = ""
        routes = []
        for line in read(name).splitlines():
            line = line.strip()
            if line.startswith("["):
                section = line.partition("]")[0][1:]
            key, _, value = line.partition("=")
            setting = f"{section}/{key.strip()}" if section else key.strip()
            if setting.startswith("autoload/") and any(script in value for script in (
                "/FirstWindow.cs", "/EmueraContent.cs", "/NextNativeSurface.cs"
            )):
                raise ValueError(f"Unexpected visual autoload in {name}.")
            if re.fullmatch(r"application/run/main_scene(?:\..+)?", setting):
                routes.append(value.strip())
        if (name == "project.godot" or routes) and routes != [f'"{WORKBENCH}"']:
            raise ValueError(f"Expected the modern workbench as the only default scene in {name}.")

    for route in (WORKBENCH, *ALIASES):
        if os.path.lexists(host / (route.removeprefix("res://") + ".remap")):
            raise ValueError(f"Unexpected scene remap: {route}")
    scene = read(WORKBENCH.removeprefix("res://"))
    declarations = [line.strip() for line in scene.splitlines() if line.lstrip().startswith("[")]
    scripts = [line.strip() for line in scene.splitlines() if line.lstrip().startswith("script")]
    if declarations != [
        '[gd_scene load_steps=2 format=3]',
        '[ext_resource type="Script" path="res://Next/NextWorkbench.cs" id="1"]',
        '[node name="NextWorkbench" type="Control"]',
    ] or scripts != ['script = ExtResource("1")']:
        raise ValueError("Unexpected workbench scene contents.")
    for alias in ALIASES:
        if read(alias.removeprefix("res://")) != scene:
            raise ValueError(f"Refusing to launch an unverified scene alias {alias}.")
