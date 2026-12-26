"""Simulate both integration orders in an isolated Git object directory.

Run from the RC tree with --out PA_OUT (or set PA_OUT). Without an output
directory the checklist goes to stdout. Exit 0 means identical clean trees,
1 means conflicts or order-dependent results, 2 means incomplete evidence.
"""
from __future__ import annotations

import argparse
from datetime import datetime
import itertools
import os
from pathlib import Path
import subprocess
import sys
import tempfile

LABELS = ("主线", "前端", "RC")
REPORT = "MERGE_READINESS.md"


class Reader:
    def __init__(self, repo, scratch):
        self.repo = repo
        self.env = dict(os.environ, GIT_OPTIONAL_LOCKS="0", GIT_NO_LAZY_FETCH="1", LC_ALL="C")
        for key in ("GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE",
                    "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES"):
            self.env.pop(key, None)
        objects = self.git("rev-parse", "--path-format=absolute", "--git-path", "objects")
        # --write-tree deposits objects even in a clean simulation. Make that
        # store disposable, with the original shared object database read-only.
        self.env.update(GIT_OBJECT_DIRECTORY=str(scratch), GIT_ALTERNATE_OBJECT_DIRECTORIES=objects)

    def run(self, *args, merge=False):
        result = subprocess.run(["git", "--no-optional-locks", *args], env=self.env, cwd=self.repo,
                                capture_output=True, timeout=90)
        if result.returncode and not (merge and result.returncode == 1):
            raise ValueError(result.stderr.decode("utf-8", "replace").strip() or f"git {args[0]} failed")
        return result.returncode, result.stdout.decode("utf-8", "backslashreplace")

    def git(self, *args):
        return self.run(*args)[1].rstrip("\n")

    def resolve(self, refs):
        return [self.git("rev-parse", "--verify", "--end-of-options", ref + "^{commit}") for ref in refs]

    def base(self, *commits):
        bases = self.git("merge-base", "--all", *commits).splitlines()
        if len(bases) != 1:
            raise ValueError("multiple merge bases, review the history before selecting a base")
        return bases[0]

    def changes(self, base, head):
        raw = self.git("diff", "--no-ext-diff", "--no-renames", "--name-only", "-z", base, head, "--")
        return set(raw.split("\0")) - {""}

    def simulate(self, title, left, right, base):
        first, second = self.changes(base, left), self.changes(base, right)
        code, raw = self.run("merge-tree", "--write-tree", "--name-only", "--messages", "-z",
                             "--merge-base=" + base, left, right, merge=True)
        parts = raw.split("\0")
        end = parts.index("", 1)
        conflicts = set(parts[1:end])
        # Some rename/directory conflicts are recorded only as structured messages.
        i = end + 1
        while i < len(parts) and parts[i]:
            n = int(parts[i])
            if parts[i + n + 1].startswith("CONFLICT"):
                conflicts.update(parts[i + 1:i + n + 1])
            i += n + 3
        return dict(title=title, base=base, changed=(len(first), len(second)), shared=sorted(first & second),
                    code=code, tree=parts[0], conflicts=sorted(conflicts))


def simulate(repo, refs):
    with tempfile.TemporaryDirectory(prefix="merge-readiness-") as scratch:
        reader = Reader(repo, scratch)
        heads = reader.resolve(refs)
        pairs, orders = {}, []
        for i, j in itertools.combinations(range(3), 2):
            title = f"{LABELS[i]} × {LABELS[j]}"
            pairs[i, j] = reader.simulate(title, heads[i], heads[j], reader.base(heads[i], heads[j]))
        for second, third in ((1, 2), (2, 1)):
            initial = pairs[0, second]
            title = f"（主线 + {LABELS[second]}）× {LABELS[third]}"
            if initial["code"]:
                orders.append(dict(title=title, code=None))
                continue
            # With three arguments Git compares the first commit to the
            # hypothetical merge of the remaining two. No commit/ref is created.
            base = reader.base(heads[third], heads[0], heads[second])
            orders.append(reader.simulate(title, initial["tree"], heads[third], base))
        if reader.resolve(refs) != heads:
            raise ValueError("a branch moved during the simulation, rerun with the new heads")
    return heads, list(pairs.values()), orders


def paths(names):
    def escaped(name):
        return name.replace("|", "&#124;").replace("`", "&#96;").replace("\n", "\\n").replace("\r", "\\r")
    return "、".join("`" + escaped(name) + "`" for name in names) or "无"


def checklist(refs, heads, pairs, orders):
    clean = all(row["code"] == 0 for row in pairs + orders)
    same = clean and orders[0]["tree"] == orders[1]["tree"]
    status = "CONFLICT" if not clean else "CLEAN" if same else "ORDER_DEPENDENT"
    when = datetime.now().astimezone().isoformat(timespec="seconds")
    lines = ["# Phase A 合流预检", "", f"**{status}**　{when}。仅覆盖下列已提交快照。", ""]
    for label, ref, head in zip(LABELS, refs, heads):
        lines.append(f"- {label} {paths([ref])} `{head}`")
    lines += ["", "以各自共同祖先比较路径。重命名保留新旧两个路径。`git merge-tree` 只写一次性对象目录。",
              "", "| 合并步骤 | 共同祖先 | 左 / 右变更路径数 | 两侧同改路径 | 结果 | 冲突路径 |",
              "|---|---|---:|---|---|---|"]
    for row in pairs + orders:
        if row["code"] is None:
            lines.append(f"| {row['title']} | — | — | — | 首步冲突，未执行 | — |")
            continue
        outcome = "CONFLICT (1)" if row["code"] else "CLEAN (0)"
        conflicts = paths(row["conflicts"]) if row["conflicts"] or not row["code"] else "Git 未给出路径，需人工核对"
        a, b = row["changed"]
        lines.append(f"| {row['title']} | `{row['base']}` | {a} / {b} | {paths(row['shared'])} "
                     f"| {outcome} | {conflicts} |")
    lines.append("")
    if same:
        lines.append(f"两种顺序的结果树相同，树 ID 为 `{orders[0]['tree']}`。")
    else:
        lines.append("暂停合流。逐项核对冲突或顺序差异后，再对新提交执行预检。")
        for row in orders:
            if row["code"] == 0:
                lines.append(f"- {row['title']} 的结果树为 `{row['tree']}`。")
    lines += [
        "", "## 建议合并顺序与复核清单", "",
        "- [ ] 锁定三个提交。任一分支移动，先重新运行 `python -B -m tools.signoff.merge_readiness`，核对报告中的提交号。",
        "- [ ] 主线先封 W3，再接 W4。记录正式 `native.etw`、CSV、宿主 DLL、引擎摘要，确认没有沿用隔离评估包。",
        "- [ ] 同一候选复核 W4 的 204 个槽、35 个参数入口及 159/0 的无署名映射。若 W4 改包，更新独立摘要并重新挂载。",
        "- [ ] 合入前端前，确认主线 W4 的四个调用入口和发送闭包使用同一版宿主。复核工作台接线，保留现有原生分支。",
        "- [ ] 合入前端，复核媒体目录、FFmpeg/ffprobe 与 .NET 版本。核验开场、场景和 BGM，检查退出后无子进程残留。",
        "- [ ] 最后合入 RC 工具。按表人工审查同改路径。若冲突涉及编译器、加载器或 UI，由对应维护者在原分支修正，保留两侧契约后重跑。",
        "- [ ] 对合流后的同一宿主和脚本运行六项硬门禁。W5 用两颗固定种子抽 4–5 个作者槽，核验故事字节往返和观测记录。",
        "- [ ] 仓库外生成自包含包，校验三层清单与各文件摘要。仅 `script_payload` 受 171,000,000 B 上限约束。迁移到新目录再执行 `Play.py --check`。",
        "", "Git 结果只覆盖文本合并。未提交修改、宿主能否运行、资源授权及真机验收均需单独核验。", ""]
    return "\n".join(lines), 0 if same else 1


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--mainline", default="refs/heads/codex/phase-a-local-only")
    parser.add_argument("--frontend", default="refs/heads/feat/frontend-media-shell")
    parser.add_argument("--prep", default="HEAD")
    parser.add_argument("--out", type=Path, default=os.getenv("PA_OUT") or None)
    args = parser.parse_args(argv)
    try:
        refs = (args.mainline, args.frontend, args.prep)
        if args.out:
            out = args.out.resolve()
            if any((p / ".git").exists() for p in (out, *out.parents)) or (
                    os.getenv("PA_SOURCE") and out.is_relative_to(Path(os.environ["PA_SOURCE"]).resolve())):
                raise ValueError("report must be outside Git worktrees and PA_SOURCE")
        text, code = checklist(refs, *simulate(args.repo, refs))
        if args.out:
            out.mkdir(parents=True, exist_ok=True)
            with tempfile.TemporaryDirectory(dir=out, prefix=".merge-") as staging:
                target = Path(staging) / REPORT
                target.write_text(text, encoding="utf-8", newline="\n")
                target.replace(out / REPORT)
            print(out / REPORT)
        else:
            print(text, end="")
        return code
    except (OSError, ValueError, IndexError, subprocess.SubprocessError) as exc:
        print(f"UNVERIFIED {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
