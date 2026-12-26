"""Disposable repositories prove merge-tree results and read-only boundaries."""
import os
from pathlib import Path
import subprocess

import pytest


@pytest.fixture
def sample(tmp_path, monkeypatch):
    repo = tmp_path / "three branches"
    repo.mkdir()
    monkeypatch.setenv("GIT_CONFIG_NOSYSTEM", "1")
    monkeypatch.setenv("GIT_CONFIG_GLOBAL", os.devnull)
    for key in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY",
                "GIT_ALTERNATE_OBJECT_DIRECTORIES"):
        monkeypatch.delenv(key, raising=False)

    def git(*args):
        return subprocess.check_output(["git", "--no-optional-locks", "-c", "user.name=fixture",
                                        "-c", "user.email=fixture@example.invalid", *args],
                                       cwd=repo, encoding="utf-8").strip()

    def commit(files):
        for name, value in files.items():
            (repo / name).write_text(value, encoding="utf-8", newline="\n")
        git("add", "--", *files)
        git("commit", "-qm", "local fixture")
        return git("rev-parse", "HEAD")

    git("init", "-q", "-b", "trunk")
    base = commit({"line 一.txt": "base\n" + "middle\n" * 12 + "end\n"})
    original = (repo / "line 一.txt").read_text(encoding="utf-8")
    commit({"line 一.txt": original.replace("base", "runtime"), "host.txt": "host"})
    git("switch", "-qc", "shell", base)
    commit({"line 一.txt": original.replace("end", "frontend"), "media.txt": "media"})
    git("switch", "-qc", "prep", base)
    commit({"rc.txt": "rc"})
    return repo, git, commit


def snapshot(repo, git):
    return (git("for-each-ref", "--format=%(refname)%09%(objectname)"),
            git("status", "--porcelain=v1"), (repo / ".git/index").read_bytes(),
            {p.relative_to(repo) for p in (repo / ".git/objects").rglob("*") if p.is_file()})


def invoke(repo, out):
    from tools.signoff import merge_readiness

    return merge_readiness.main(["--repo", str(repo), "--mainline", "trunk", "--frontend", "shell",
                                 "--prep", "prep", "--out", str(out)])


def test_real_overlap_without_conflict_keeps_repository_unchanged(sample, tmp_path):
    repo, git, _ = sample
    (repo / "rc.txt").write_text("uncommitted fixture", encoding="utf-8")
    (repo / "loose.txt").write_text("untouched", encoding="utf-8")
    before = snapshot(repo, git)
    out = tmp_path / "result"
    assert invoke(repo, out) == 0
    content = (out / "MERGE_READINESS.md").read_text(encoding="utf-8")
    assert all(git("rev-parse", name) in content for name in ("trunk", "shell", "prep"))
    assert "line 一.txt" in content and "CLEAN" in content
    assert "两种顺序的结果树相同" in content
    assert "204" in content and "Play.py --check" in content
    assert "loose.txt" not in content
    assert snapshot(repo, git) == before
    assert (repo / "rc.txt").read_text(encoding="utf-8") == "uncommitted fixture"


def test_real_conflict_lists_path_and_stops_that_order(sample, tmp_path):
    repo, git, commit = sample
    git("switch", "-q", "shell")
    commit({"line 一.txt": "incompatible\n"})
    before = snapshot(repo, git)
    out = tmp_path / "result"
    assert invoke(repo, out) == 1
    content = (out / "MERGE_READINESS.md").read_text(encoding="utf-8")
    assert "CONFLICT" in content and "line 一.txt" in content
    assert "首步冲突" in content and "两种顺序的结果树相同" not in content
    assert snapshot(repo, git) == before


def test_two_branches_can_conflict_only_after_first_clean_pair(sample, tmp_path):
    repo, git, commit = sample
    commit({"media.txt": "different tool data"})
    before = snapshot(repo, git)
    out = tmp_path / "result"
    assert invoke(repo, out) == 1
    content = (out / "MERGE_READINESS.md").read_text(encoding="utf-8")
    assert "media.txt" in content and content.count("CONFLICT") >= 3
    assert snapshot(repo, git) == before


def test_unknown_revision_and_forbidden_report_target(sample, tmp_path, monkeypatch):
    from tools.signoff import merge_readiness

    repo, git, _ = sample
    before = snapshot(repo, git)
    out = tmp_path / "private"
    assert merge_readiness.main(["--repo", str(repo), "--mainline", "trunk", "--frontend", "absent",
                                 "--prep", "prep", "--out", str(out)]) == 2
    assert not out.exists()
    assert invoke(repo, repo / "reports") == 2 and not (repo / "reports").exists()
    monkeypatch.setenv("PA_SOURCE", str(out))
    assert invoke(repo, out) == 2 and not out.exists()
    assert snapshot(repo, git) == before


def test_moving_ref_discards_stale_preview(sample, tmp_path, monkeypatch):
    from tools.signoff import merge_readiness

    repo, _, commit = sample
    out = tmp_path / "saved"
    out.mkdir()
    path = out / "MERGE_READINESS.md"
    path.write_text("existing snapshot", encoding="utf-8")
    resolve = merge_readiness.Reader.resolve
    calls = []

    def moving(reader, refs):
        if calls:
            commit({"advanced.txt": "new prep tip"})
        calls.append(1)
        return resolve(reader, refs)

    monkeypatch.setattr(merge_readiness.Reader, "resolve", moving)
    assert invoke(repo, out) == 2
    assert calls == [1, 1] and path.read_text(encoding="utf-8") == "existing snapshot"
    assert list(out.iterdir()) == [path]
