"""Typed, non-executing action contracts. Only the trusted host registers grants."""
from __future__ import annotations

from .kojo_core import BOOL, I64, TEXT, VOID, Binding


# access, mode, permission. Wait metadata is a presentation effect; actual
# suspension belongs to Interact, never to an atomic host call.
_POLICY = {
    'read': ('read', 1, 1),
    'write': ('write', 3, 2),
    'presentation': ('effect', 6, 4),
    'wait': ('effect', 6, 4),
}


class HookError(ValueError):
    def __init__(self, code: str):
        self.code = code
        super().__init__(code)


def _signature(kind: str, parameters: tuple[int, ...], result: int) -> None:
    if (type(parameters) is not tuple or
            any(type(t) is not int or t not in (I64, TEXT, BOOL) for t in parameters) or
            type(result) is not int or result not in (VOID, I64, TEXT, BOOL) or
            (kind == 'read') != (result != VOID) or (kind == 'write' and not parameters)):
        raise HookError('HOOK_SIGNATURE')


class HookRegistry:
    """One host or Mod owner. Call sites can request but never create authority."""

    def __init__(self, owner: int = 0):
        if type(owner) is not int or not 0 <= owner <= 0xffffffff:
            raise HookError('HOOK_OWNER')
        self._owner = owner
        self._hooks: dict[str, tuple[str, Binding]] = {}
        self._ids: set[int] = set()

    def register(self, kind: str, grant: Binding) -> None:
        if type(kind) is not str or kind not in _POLICY:
            raise HookError('HOOK_KIND')
        if (type(grant) is not Binding or type(grant.id) is not int or not 0 < grant.id <= 0xffffffff
                or type(grant.name) is not str or not grant.name or grant.name != grant.name.strip()
                or not grant.name.isprintable()):
            raise HookError('HOOK_IDENTITY')
        if grant.name in self._hooks or grant.id in self._ids:
            raise HookError('HOOK_DUPLICATE')
        if (type(grant.mode) is not int or type(grant.permission) is not int or
                (grant.access, grant.mode, grant.permission) != _POLICY[kind]):
            raise HookError('HOOK_MODE')
        if (type(grant.owner) is not int or grant.owner != self._owner or
                type(grant.scope) is not int or grant.scope not in range(1, 6) or
                (grant.scope == 5) != (grant.owner != 0)):
            raise HookError('HOOK_OWNER')
        if type(grant.limit) is not int or not 0 <= grant.limit < 1 << 63:
            raise HookError('HOOK_LIMIT')
        _signature(kind, grant.parameters, grant.result)
        self._hooks[grant.name] = (kind, grant)
        self._ids.add(grant.id)

    def validate_call(self, kind: str, name: str, parameters: tuple[int, ...], result: int,
                      *, mode: int, owner: int, limit: int) -> Binding:
        """Check IR type tags and the exact requested grant, without invoking it."""
        if type(name) is not str or name not in self._hooks:
            raise HookError('HOOK_UNKNOWN')
        registered, grant = self._hooks[name]
        if type(kind) is not str or kind != registered:
            raise HookError('HOOK_KIND')
        if type(mode) is not int or mode != grant.mode:
            raise HookError('HOOK_MODE')
        if type(owner) is not int or owner != grant.owner:
            raise HookError('HOOK_OWNER')
        if type(limit) is not int or limit != grant.limit:
            raise HookError('HOOK_LIMIT')
        _signature(kind, parameters, result)
        if parameters != grant.parameters or result != grant.result:
            raise HookError('HOOK_SIGNATURE')
        return grant
