"""Patch the pinned STRCOUNT and REPLACE Regex construction sites only."""
from __future__ import annotations

REGEX_PATH = "Scripts/Emuera/GameData/Function/Creator.Method.cs"
_OLD = "new Regex(arguments[1].GetStrValue(exm))"
_NEW = ("global::EraTW.Next.GEmuera.RegexRuntime.Cache.Get("
        "arguments[1].GetStrValue(exm), constant: arguments[1] is SingleTerm)")
_METHODS = ("StrCountMethod", "ReplaceMethod")


def patch_regex(text: str) -> str:
    for name in _METHODS:
        marker = f"private sealed class {name} : FunctionMethod"
        if text.count(marker) != 1:
            raise ValueError(f"Regex class boundary drifted: {name}")
        start = text.index(marker)
        end = text.find("private sealed class ", start + len(marker))
        if end == -1:
            raise ValueError(f"Regex next-class boundary is missing: {name}")
        body = text[start:end]
        if body.count(_OLD) != 1:
            raise ValueError(f"Regex construction hook drifted: {name}")
        text = text[:start] + body.replace(_OLD, _NEW, 1) + text[end:]
    return text
