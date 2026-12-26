"""Godot route checks shared by prebuilt launchers and real-host probes."""
from pathlib import Path
import os
import re
import stat

WORKBENCH = "res://Next/NextWorkbench.tscn"
ALIASES = ("res://first_window.tscn", "res://main.tscn")


# Only the two nonvisual services in the pinned upstream may run before
# the workbench. Unknown startup scenes cannot be classified by filename.
_SERVICES = {
    f"autoload/{name}": f"res://Scripts/GodotHost/{name}.cs"
    for name in ("AppBootstrap", "PlatformGateway")
}
_SCENE = Path(__file__).resolve().parents[1] / "integrations/gemuera/NextWorkbench.tscn"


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

    if os.path.lexists(host / "project.binary"):
        raise ValueError("Binary project settings can supersede the verified modern entry.")
    for name in ("project.godot", "override.cfg"):
        if name == "override.cfg" and not os.path.lexists(host / name):
            continue
        section = ""
        routes = []
        for line in read(name).splitlines():
            line = line.strip()
            if not line or line.startswith(";"):
                continue
            if line.startswith("["):
                section = line.partition("]")[0][1:].strip().strip('"')
                continue
            key, _, value = line.partition("=")
            key = key.strip().strip('"')
            setting = f"{section}/{key}" if section else key
            if setting.startswith("autoload/") and (
                    setting not in _SERVICES or value.strip() != f'"*{_SERVICES[setting]}"'):
                raise ValueError(f"Unexpected startup service in {name}: {setting}")
            # Translation remaps are resolved by ResourceLoader even for an
            # explicit scene path. The composed host uses no locale overrides.
            if re.fullmatch(r"internationalization/locale/translation_remaps(?:\..+)?", setting):
                raise ValueError(f"Unexpected locale resource remap in {name}.")
            if re.fullmatch(r"application/run/main_loop_type(?:\..+)?", setting) and value.strip() != '"SceneTree"':
                raise ValueError(f"Unexpected main loop in {name}.")
            if re.fullmatch(r"application/config/project_settings_override(?:\..+)?", setting):
                raise ValueError(f"Unexpected external settings in {name}.")
            if re.fullmatch(r"application/run/main_scene(?:\..+)?", setting):
                routes.append(value.strip())
        if (name == "project.godot" or routes) and routes != [f'"{WORKBENCH}"']:
            raise ValueError(f"Expected the modern workbench as the only default scene in {name}.")

    for route in (WORKBENCH, *ALIASES, "res://Next/NextWorkbench.cs",
                  *_SERVICES.values()):
        if os.path.lexists(host / (route.removeprefix("res://") + ".remap")):
            raise ValueError(f"Unexpected scene remap: {route}")
    scene = read(WORKBENCH.removeprefix("res://"))
    if scene != _SCENE.read_text(encoding="utf-8-sig"):
        raise ValueError("Unexpected workbench scene contents.")
    for alias in ALIASES:
        if read(alias.removeprefix("res://")) != scene:
            raise ValueError(f"Refusing to launch an unverified scene alias {alias}.")
