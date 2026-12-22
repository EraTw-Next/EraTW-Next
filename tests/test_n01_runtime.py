"""Synthetic frame checks for the real N01 acceptance driver. No game or private input."""
import unittest
from unittest.mock import Mock

from tools.ci.n01_runtime import exercise


def garden(load=False):
    steps = [('IntValue', ['GARDEN_TITLE'], 0)]
    if not load:
        steps.append(('EnterKey', ['PLANTED:1'], 1))
    steps.extend([('IntValue', ['RESTORED:1' if load else 'RETURNED:7:1', 'MORNING:1'], 1),
                  ('EnterKey', ['SPROUT:2'], 2)])
    frames = []
    for i, (kind, lines, value) in enumerate(steps):
        epoch = 2 if load and i > 0 else 1
        frames.append(dict(SessionId='session', RequestId=i, Revision=i + 10, InputType=kind,
                           LoadEpoch=epoch, LastLoadedSlot=0 if epoch == 2 else None,
                           Lines=lines, TimeoutMs=0, Choices=[], FunctionName='helper',
                           World={'Values': [dict(Key='garden', Value=value, Available=True)]},
                           Receipt=None if load and i == 1 else
                           dict(Outcome='handled', SessionId='session', RequestId=i - 1, Revision=i + 9)))
    return frames


def drive(frames, load=False):
    process, client = Mock(), Mock()
    process.poll.return_value = None
    client.observe.side_effect = [{'frame': f} for f in frames]
    client.submit.side_effect = [dict(queued=q) for q in ([True, False, True] if load else [True, False, True, True])]
    _, trace = exercise((process, client), load)
    return trace, [call.args[1] for call in client.submit.call_args_list]


class NativeBehaviorTests(unittest.TestCase):
    def test_helper_rename_and_cold_restore_keep_the_next_action(self):
        normal, inputs = drive(garden())
        self.assertEqual(inputs, ['1', '1', '', '3'])  # Includes the deliberately stale title submission.
        renamed = garden()
        renamed[1]['FunctionName'] = 'another_helper'
        self.assertEqual(drive(renamed)[0], normal)
        restored, inputs = drive(garden(True), True)
        self.assertEqual(inputs, ['2', '2', '3'])  # Includes deliberately stale pre-load title submission.
        self.assertEqual(restored[-2:], normal[-2:])

    def test_same_prose_cannot_hide_wrong_wait_settlement_or_receipt(self):
        frames = garden()
        frames[1]['InputType'] = 'IntValue'
        with self.assertRaisesRegex(AssertionError, 'Unexpected wait'):
            drive(frames)
        frames = garden()
        frames[-1]['World']['Values'][0]['Value'] = 3
        with self.assertRaisesRegex(AssertionError, 'FLAG:7'):
            drive(frames)
        frames = garden()
        frames[-1]['Receipt']['Revision'] = -1
        with self.assertRaisesRegex(AssertionError, 'consumption receipt'):
            drive(frames)

    def test_branch_order_and_load_replay(self):
        frames = garden()
        frames[-2]['Lines'].reverse()
        with self.assertRaisesRegex(AssertionError, 'Wrong branch'):
            drive(frames)
        wrong_epoch = garden(True)
        wrong_epoch[1]['LoadEpoch'] = 1
        with self.assertRaisesRegex(AssertionError, 'Wrong load boundary'):
            drive(wrong_epoch, True)
        restored = garden(True)
        restored[-2]['Lines'].insert(0, 'PLANTED:1')
        with self.assertRaisesRegex(AssertionError, 'Replayed planting'):
            drive(restored, True)
