"""One private kojo source and its exact, pre-interning event key."""
from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path, PureWindowsPath
import re
import stat

from .kojo_delta import PERSONAL, QUALIFIED


class ScopeError(ValueError):
    def __init__(self, code: str):
        self.code = code
        super().__init__(code)


@dataclass(frozen=True, slots=True)
class Actor:
    no: int
    author: str

    def __post_init__(self):
        # The public sentinel and live slot numbers are not private identities.
        if type(self.no) is not int or not 0 < self.no < 0xffffffff:
            raise ScopeError('INVALID_ACTOR')
        name = self.author
        if (type(name) is not str or not 0 < len(name) <= 255 or not name.isprintable()
                or name != name.strip() or name in ('.', '..') or re.search(r'[/\\:]', name)):
            raise ScopeError('INVALID_AUTHOR')


@dataclass(frozen=True, slots=True)
class Route:
    actor: Actor
    event: str
    variant: str = ''  # The inventory's default variant, not a wildcard.

    def __post_init__(self):
        if type(self.actor) is not Actor:
            raise ScopeError('INVALID_ACTOR')
        if type(self.event) is not str or not re.fullmatch(r'\w{1,512}', self.event):
            raise ScopeError('INVALID_EVENT')
        if type(self.variant) is not str or not re.fullmatch(r'[\w-]{0,255}', self.variant):
            raise ScopeError('INVALID_VARIANT')
        label = QUALIFIED.match(self.event)
        if label and int(label[3]) != self.actor.no:
            raise ScopeError('CROSS_ACTOR')

    @property
    def key(self) -> tuple[str, int, str, str, str, str]:
        return 'kojo', self.actor.no, self.actor.author, 'event', self.event, self.variant


def _check_source(root: Path, source: str, actor: Actor) -> None:
    if type(source) is not str or not source or not source.isprintable():
        raise ScopeError('INVALID_SOURCE')
    if PureWindowsPath(source).anchor:
        raise ScopeError('ABSOLUTE_SOURCE')
    parts = source.replace('\\', '/').split('/')
    if '..' in parts:
        raise ScopeError('PARENT_SOURCE')
    if any(not p or ':' in p or p.endswith(('.', ' ')) for p in parts):
        raise ScopeError('INVALID_SOURCE')
    path = root.joinpath(*parts)
    # lstat before descending: even an in-tree link or a junction is forbidden.
    try:
        for item in (*reversed(path.parents), path):
            info = item.lstat()
            if stat.S_ISLNK(info.st_mode) or getattr(info, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                raise ScopeError('LINKED_SOURCE')
    except OSError as exc:
        raise ScopeError('SOURCE_UNAVAILABLE') from exc
    if not stat.S_ISREG(info.st_mode):
        raise ScopeError('INVALID_SOURCE')

    # Match the two private directory layouts used by kojo_delta.read_tree.
    if PERSONAL in parts:
        book = parts[parts.index(PERSONAL) + 1:-1]
        folder = re.match(r'^(?:【(\d+)】(.*)|(\d+)(?:\s|$))', book[0]) if book else None
        if not folder or int(folder[1] or folder[3]) != actor.no:
            raise ScopeError('CROSS_ACTOR')
        author = folder[2] if folder[1] else (book[1] if len(book) > 1 else '')
        if author != actor.author:
            raise ScopeError('CROSS_AUTHOR')


@dataclass(frozen=True, slots=True)
class Scope:
    root: Path
    source: str
    route: Route

    def __post_init__(self):
        if type(self.route) is not Route:
            raise ScopeError('INVALID_ROUTE')
        root = Path(self.root).absolute()
        _check_source(root, self.source, self.route.actor)
        object.__setattr__(self, 'root', root)
        object.__setattr__(self, 'source', self.source.replace('\\', '/'))

    def validate_route(self, target: Route) -> Route:
        if type(target) is not Route:
            raise ScopeError('INVALID_ROUTE')
        if target.actor.no != self.route.actor.no:
            raise ScopeError('CROSS_ACTOR')
        if target.actor.author != self.route.actor.author:
            raise ScopeError('CROSS_AUTHOR')
        if target.event != self.route.event:
            raise ScopeError('CROSS_EVENT')
        if target.variant != self.route.variant:
            raise ScopeError('CROSS_VARIANT')
        return target
