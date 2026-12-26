"""Private event routing and typed action contracts, without a host."""
from pathlib import Path
import unittest

from tools.n01.kojo_action_hooks import ACTION_HOOKS, HookError, HookRegistry
from tools.n01.kojo_core import Binding, I64, TEXT, VOID
from tools.n01.kojo_scope import Actor, Route, Scope, ScopeError


ROOT = Path(__file__).parent / 'fixtures'
SOURCE = 'kojo_native/KOJO.ERB'
IDLE = Route(Actor(7, 'Alpha'), 'IDLE')


class ScopeTest(unittest.TestCase):
    def test_parent_segment_cannot_leave_source_root(self):
        with self.assertRaisesRegex(ScopeError, '^PARENT_SOURCE$'):
            Scope(ROOT / 'ai_native', r'..\kojo_native\KOJO.ERB', IDLE)

    def test_same_author_and_event_do_not_grant_another_actor(self):
        scope = Scope(ROOT, SOURCE, IDLE)
        with self.assertRaisesRegex(ScopeError, '^CROSS_ACTOR$'):
            scope.validate_route(Route(Actor(8, 'Alpha'), 'IDLE'))

    def test_another_event_in_the_same_source_is_not_the_selected_event(self):
        scope = Scope(ROOT, SOURCE, IDLE)
        with self.assertRaisesRegex(ScopeError, '^CROSS_EVENT$'):
            scope.validate_route(Route(IDLE.actor, 'ASIDE'))


class HookTest(unittest.TestCase):
    def test_duplicate_name_cannot_replace_a_read_grant(self):
        hooks = HookRegistry()
        grant = Binding(1, 'read', 'CALLNAME', (I64,), TEXT, 1, 1)
        hooks.register('read', grant)
        with self.assertRaisesRegex(HookError, '^HOOK_DUPLICATE$'):
            hooks.register('read', grant._replace(id=2, result=I64))

    def test_read_cannot_reinterpret_text_as_an_integer(self):
        hooks = HookRegistry()
        hooks.register('read', Binding(1, 'read', 'CALLNAME', (I64,), TEXT, 1, 1))
        with self.assertRaisesRegex(HookError, '^HOOK_SIGNATURE$'):
            hooks.validate_call('read', 'CALLNAME', (I64,), I64, mode=1, owner=0, limit=0)

    def test_foreign_owner_cannot_write_a_private_cell(self):
        hooks = HookRegistry(owner=12)
        hooks.register('write', Binding(1, 'write', 'write.score', (I64, I64), VOID, 3, 2, 5, 12, 8))
        with self.assertRaisesRegex(HookError, '^HOOK_OWNER$'):
            hooks.validate_call('write', 'write.score', (I64, I64), VOID, mode=3, owner=13, limit=8)

    def test_foreground_resolves_to_presentation_description(self):
        hooks = HookRegistry()
        grant = Binding(1, 'effect', 'foreground', (I64,), VOID, 6, 4)
        hooks.register('presentation', grant)
        self.assertEqual(hooks.validate_call('presentation', 'foreground', (I64,), VOID,
                                             mode=6, owner=0, limit=0), grant)

    def test_wait_options_resolve_by_ordered_parameter_types(self):
        hooks = HookRegistry()
        grant = Binding(1, 'effect', 'host.wait_options', (I64, TEXT), VOID, 6, 4)
        hooks.register('wait', grant)
        self.assertEqual(hooks.validate_call('wait', 'host.wait_options', (I64, TEXT), VOID,
                                             mode=6, owner=0, limit=0), grant)

    def test_action_hooks_cover_the_four_void_public_events(self):
        hooks = HookRegistry()
        for name, grant in ACTION_HOOKS.items():
            hooks.register('action', grant)
            self.assertEqual(hooks.validate_call('action', name, (), VOID,
                                                 mode=5, owner=0, scope=4, limit=0), grant)

    def test_action_hook_rejects_unknown_and_duplicate_registration(self):
        hooks = HookRegistry()
        with self.assertRaisesRegex(HookError, '^HOOK_UNKNOWN$'):
            hooks.register('action', ACTION_HOOKS['BEFORETRAIN']._replace(name='UNKNOWN'))
        hooks.register('action', ACTION_HOOKS['BEFORETRAIN'])
        with self.assertRaisesRegex(HookError, '^HOOK_DUPLICATE$'):
            hooks.register('action', ACTION_HOOKS['BEFORETRAIN']._replace(id=5))

    def test_action_hook_rejects_signature_owner_scope_and_limit_overreach(self):
        grant = ACTION_HOOKS['EVENTCOMEND']
        for field, value, code in (
                ('parameters', (I64,), 'HOOK_SIGNATURE'),
                ('owner', 1, 'HOOK_OWNER'),
                ('scope', 1, 'HOOK_OWNER'),
                ('limit', 1, 'HOOK_LIMIT')):
            with self.subTest(field=field):
                hooks = HookRegistry()
                with self.assertRaisesRegex(HookError, '^' + code + '$'):
                    hooks.register('action', grant._replace(**{field: value}))
