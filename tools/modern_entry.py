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


def _read_entry(host: Path, name: str) -> str:
    path = host
    for part in Path(name).parts:
        path /= part
        info = path.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError(f"Linked entry path: {path}")
    return path.read_text(encoding="utf-8-sig")


def _verify_settings(host: Path, main_scene: str, services: dict[str, str]) -> None:
    if os.path.lexists(host / "project.binary"):
        raise ValueError("Binary project settings can supersede the verified modern entry.")
    for name in ("project.godot", "override.cfg"):
        if name == "override.cfg" and not os.path.lexists(host / name):
            continue
        section = ""
        routes = []
        for line in _read_entry(host, name).splitlines():
            line = line.strip()
            if not line or line.startswith(";"):
                continue
            if line.startswith("["):
                section = line.partition("]")[0][1:].strip().strip('"')
                continue
            key, _, value = line.partition("=")
            key = key.strip().strip('"')
            setting = f"{section}/{key}" if section else key
            if (re.fullmatch(r"editor_plugins/enabled(?:\..+)?", setting)
                    and value.strip() != "PackedStringArray()"):
                raise ValueError(f"Unexpected editor startup plugin in {name}.")
            if setting.startswith("autoload/") and (
                    setting not in services or value.strip() != f'"*{services[setting]}"'):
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
        if (name == "project.godot" or routes) and routes != [f'"{main_scene}"']:
            raise ValueError(f"Expected {main_scene} as the only default scene in {name}.")


def verify_sample_entry(project: Path) -> None:
    """The foundation smoke test only owns the standalone synthetic fixture."""
    expected = Path(__file__).resolve().parents[1] / "apps/player"
    if project.resolve() != expected:
        raise ValueError("Godot sample smoke requires the repository apps/player fixture.")
    _verify_settings(expected, "res://Player.tscn", {})
    for name in ("Player.tscn", "Player.cs"):
        if os.path.lexists(expected / (name + ".remap")):
            raise ValueError(f"Unexpected sample remap: {name}")
        _read_entry(expected, name)


def verify_modern_entries(host: Path) -> None:
    """Reject an uncomposed or mixed project before Godot loads any scene."""
    _verify_settings(host, WORKBENCH, _SERVICES)
    for route in (WORKBENCH, *ALIASES, "res://Next/NextWorkbench.cs",
                  *_SERVICES.values()):
        if os.path.lexists(host / (route.removeprefix("res://") + ".remap")):
            raise ValueError(f"Unexpected scene remap: {route}")
    scene = _read_entry(host, WORKBENCH.removeprefix("res://"))
    if scene != _SCENE.read_text(encoding="utf-8-sig"):
        raise ValueError("Unexpected workbench scene contents.")
    for alias in ALIASES:
        if _read_entry(host, alias.removeprefix("res://")) != scene:
            raise ValueError(f"Refusing to launch an unverified scene alias {alias}.")
