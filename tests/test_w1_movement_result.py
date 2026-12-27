import unittest

from tools.ci.world_movement import timed_bindings, validate_movement_evidence


class MovementResultTests(unittest.TestCase):
    def test_timed_refresh_and_refusal_evidence(self):
        rows = [
            "ERATW_W1_TIMED_FIXTURE:PASS anchor=9 ready=10",
            "ERATW_W1_DIAGNOSTICS:PASS modal=true privacy=true cancel=true focus=true sameWait=true",
            "ERATW_W1_TARGET_LOOKUP:PASS exact=true enter=true directory=true sameWait=true returnFocus=true",
            "ERATW_W1_HELD_RETURN:PASS interrupted=true rebound=true fresh=true pendingScroll=true",
            "ERATW_W1_RETURN_AUTHORITY:PASS transferred=true released=true staleDispatches=0",
            "ERATW_W1_CATALOGUE:PASS sameDecision=true rebound=true cancelled=true dismissed=true",
            "ERATW_W1_DRAFT_AUDIENCE:PASS local=true concealed=true stale=3 calls=0 sameWait=true",
            "ERATW_W1_PEOPLE_INPUT:PASS guarded=2 cancelled=8 pointerRefusals=2",
            "ERATW_W1_CONVERSATION_REFUSAL:PASS nativeReceipt=true sameWait=true noHistory=true noRetry=true explicitReturn=true",
            "ERATW_W1_TIMED_ATLAS_PERSON:PASS sameTarget=true sameReceipt=true returnFocus=true",
            "ERATW_W1_TIMED_ACTOR:PASS sameNode=true dragCancelled=true heldMenu=true profile=true returnFocus=true noSubmission=true",
            "ERATW_W1_FIXED_SHORTCUT:PASS cancel=true drag=true enterOnce=true sameWait=true",
            "ERATW_W1_EXPIRED_EXIT:PASS realReceipt=true noMove=true redrawStable=true explicitBack=true",
        ]
        validate_movement_evidence("\n".join(rows[:-2]), False)
        output = "\n".join(rows)
        validate_movement_evidence(output, True)
        for row in rows:
            for changed in ("", row + "\n" + row, row + " extra", row.replace("PASS", "FAIL")):
                with self.subTest(changed=changed), self.assertRaises(RuntimeError):
                    validate_movement_evidence(output.replace(row, changed), True)
        for request in ("9", "8", "-1", "invalid"):
            with self.subTest(request=request), self.assertRaises(RuntimeError):
                validate_movement_evidence(output.replace("ready=10", "ready=" + request), True)

    def test_clock_samples_keep_duration_and_late_observation_separate(self):
        def bind(rev, duration, before, after):
            return f"ERATW_TIMED_BIND revision={rev} timeout={duration} before={before} after={after} scroll=1.0 frame=2.0"

        def follow(rev, remaining):
            return f"ERATW_TIMED_FOLLOWUP revision={rev} remaining={remaining} elapsed=10.0"

        sample = [bind(1, 80, 45, 0), bind(2, 80, -1, -1), follow(2, 60),
                  bind(3, 900, -1, -1), follow(3, -1), bind(4, 80, 62, 50),
                  bind(5, 80, -1, -1), follow(5, 0), bind(6, 80, -1, -1)]
        for missing in ["", "ERATW_W1_TIMED_FIXTURE:PASS anchor=9 ready=10", bind(1, 900, 860, 800)]:
            with self.subTest(missing=missing), self.assertRaisesRegex(RuntimeError, "Missing 80 ms"):
                timed_bindings(missing)
        counts = timed_bindings("\n".join(sample))
        self.assertEqual(counts[80], dict(positive=1, expired=1, zero_during_bind=1, later=1,
                                          later_expired=1, replaced=0, unknown=1))
        self.assertEqual(counts[900]["replaced"], 1)
        edge = timed_bindings("\n".join(bind(i, 80, before, 0) for i, before in enumerate([-1, 0, 1, 80])))[80]
        self.assertEqual(edge, dict(positive=0, expired=4, zero_before_bind=1, zero_during_bind=2,
                                    zero_first_seen_at_bind_end=1, later=0, later_expired=0, replaced=0, unknown=0))
        for invalid in [bind(7, 0, 0, 0), bind(6, 80, -1, -1),
                        bind(7, 80, 50, 20).replace("frame=2.0", "frame=0.5"),
                        bind(7, 80, 20, 21), bind(7, 80, -1, 81), follow(6, 81), follow(3, 60), follow(7, 70)]:
            with self.subTest(invalid=invalid), self.assertRaises(RuntimeError):
                timed_bindings("\n".join([*sample, invalid]))

    def test_late_clock_read_distinguishes_native_attachment_from_render_delay(self):
        def trace(relative, available, remaining=0):
            return [
                "ERATW_TIMED_BIND revision=1 timeout=80 before=-1 after=-1 scroll=7.0 frame=8.0",
                f"ERATW_TIMED_ATTACHMENT revision=1 relativeMs={relative} availableMs={available}",
                f"ERATW_TIMED_FOLLOWUP revision=1 remaining={remaining} elapsed=100.0",
            ]

        for relative, available, reason in [(5, 0, "expired_on_attach"), (-40, 40, "expired_by_bind"),
                                            (-39, 40, "expired_after_bind"), (10, 80, "expired_after_bind")]:
            counts = timed_bindings("\n".join(trace(relative, available)))[80]
            self.assertEqual((counts["later_expired"], counts[reason]), (1, 1))
        rows = trace(1, 70)
        sample = "\n".join(rows)
        for entry, stage in [(0, "zero_at_frame_entry"), (8, "zero_during_frame")]:
            counts = timed_bindings(sample + f" entryAge=63.0 entryRemaining={entry}")[80]
            self.assertEqual((counts["expired_after_bind"], counts[stage]), (1, 1))
        for age, entry in [(101, 0), (63, -2), (63, 71)]:
            with self.assertRaises(RuntimeError):
                timed_bindings(sample + f" entryAge={age}.0 entryRemaining={entry}")
        with self.assertRaises(RuntimeError):
            timed_bindings("\n".join(trace(1, 70, 4)) + " entryAge=30.0 entryRemaining=3")
        for invalid in (rows[1:], rows[:2], [rows[0], rows[1], rows[1], rows[2]], trace(5, 81),
                        trace(1, 70, 71), trace(1, 70, -1), trace(1, -1)):
            with self.subTest(invalid=invalid), self.assertRaises(RuntimeError):
                timed_bindings("\n".join(invalid))
