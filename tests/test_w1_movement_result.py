import unittest

from tools.ci.world_movement import validate_movement_evidence


class MovementResultTests(unittest.TestCase):
    def test_timed_refresh_and_refusal_evidence(self):
        rows = [
            "ERATW_W1_TIMED_FIXTURE:PASS anchor=9 ready=10",
            "ERATW_W1_TARGET_LOOKUP:PASS exact=true enter=true directory=true sameWait=true returnFocus=true",
            "ERATW_W1_DRAFT_AUDIENCE:PASS local=true concealed=true stale=3 calls=0 sameWait=true",
            "ERATW_W1_PEOPLE_INPUT:PASS guarded=2 cancelled=8 pointerRefusals=2",
            "ERATW_W1_CONVERSATION_REFUSAL:PASS nativeReceipt=true sameWait=true noHistory=true noRetry=true explicitReturn=true",
            "ERATW_W1_EXPIRED_EXIT:PASS realReceipt=true noMove=true redrawStable=true explicitBack=true",
        ]
        validate_movement_evidence("\n".join(rows[:-1]), False)
        output = "\n".join(rows)
        validate_movement_evidence(output, True)
        for row in rows:
            for changed in ("", row + "\n" + row, row + " extra", row.replace("PASS", "FAIL")):
                with self.subTest(changed=changed), self.assertRaises(RuntimeError):
                    validate_movement_evidence(output.replace(row, changed), True)
        for request in ("9", "8", "-1", "invalid"):
            with self.subTest(request=request), self.assertRaises(RuntimeError):
                validate_movement_evidence(output.replace("ready=10", "ready=" + request), True)
