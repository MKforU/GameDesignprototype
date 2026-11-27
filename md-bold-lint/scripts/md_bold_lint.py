"""Markdown 加粗侧边校验与自动修复（CommonMark flanking，中文全角标点场景）

背景：`**` 必须满足"侧边条件"才能成为加粗的开头/收尾。中文里两种高频雷区：
  1) 收尾符：`（xx）**汉字`  —— `**` 左边是全角右括号、右边是汉字 → 不认作收尾，星号原样显示
  2) 开头符：`汉字**（xx）**` —— `**` 左边是汉字、右边是全角左括号 → 不认作开头，同样翻车
严格按 CommonMark 的渲染器（Typora / GFM / 飞书导入等）会翻车，宽松预览器不翻。

用法：
  python md_bold_lint.py <文件或目录>...        # 只检查，报告问题行
  python md_bold_lint.py --fix <文件或目录>...   # 自动修复：在 `**` 外侧垫一个空格

修复策略（不改文案，只挪 `**` 的贴边）：
  - 开头符失败 → `**` 前插一个空格
  - 收尾符失败 → `**` 后插一个空格
  - `**` 数量为奇数（未配对）→ 只报告，需人工处理
  - 行内代码 `code` 内的星号免疫（不参与校验）
"""

import re
import sys
import unicodedata
from pathlib import Path


def is_ws(c):
    return c.isspace()


def is_punct(c):
    return unicodedata.category(c).startswith("P")


def flanking(prev, nxt):
    """CommonMark 左/右侧边条件（对 `**` 定界符）。"""
    lf = (nxt is None or not is_ws(nxt)) and (
        (nxt is None or not is_punct(nxt))
        or (prev is None or is_ws(prev) or is_punct(prev))
    )
    rf = (prev is None or not is_ws(prev)) and (
        (prev is None or not is_punct(prev))
        or (nxt is None or is_ws(nxt) or is_punct(nxt))
    )
    return lf, rf


def mask_code(line):
    """把行内代码段 `xx` 的内容置空（保留反引号），避免把代码里的星号当加粗。"""
    return re.sub(
        r"`([^`]*)`",
        lambda m: "`" + " " * len(m.group(1)) + "`",
        line,
    )


def check_line(line):
    """返回 [(kind, pos)]，kind ∈ opener / closer / odd。"""
    line = mask_code(line)
    idxs = [m.start() for m in re.finditer(r"\*\*", line)]
    issues = []
    if len(idxs) % 2:
        issues.append(("odd", None))
    for k in range(0, len(idxs) - 1, 2):
        i, j = idxs[k], idxs[k + 1]
        olf, _ = flanking(
            line[i - 1] if i else None,
            line[i + 2] if i + 2 < len(line) else None,
        )
        _, crf = flanking(
            line[j - 1] if j else None,
            line[j + 2] if j + 2 < len(line) else None,
        )
        if not olf:
            issues.append(("opener", i))
        if not crf:
            issues.append(("closer", j))
    return issues


def fix_line(line):
    """在 `**` 外侧垫空格；返回 (new_line, changed)。奇数 `**` 不动。"""
    idxs = [m.start() for m in re.finditer(r"\*\*", mask_code(line))]
    if len(idxs) % 2:
        return line, False
    edits = []
    changed = False
    for k in range(0, len(idxs) - 1, 2):
        i, j = idxs[k], idxs[k + 1]
        olf, _ = flanking(
            line[i - 1] if i else None,
            line[i + 2] if i + 2 < len(line) else None,
        )
        _, crf = flanking(
            line[j - 1] if j else None,
            line[j + 2] if j + 2 < len(line) else None,
        )
        if not olf:
            edits.append((i, " "))
            changed = True
        if not crf:
            edits.append((j + 2, " "))
            changed = True
    for pos, txt in sorted(edits, key=lambda x: -x[0]):
        line = line[:pos] + txt + line[pos:]
    return line, changed


def targets(paths):
    for p in paths:
        p = Path(p)
        if p.is_dir():
            yield from sorted(p.rglob("*.md"))
        else:
            yield p


def main():
    args = sys.argv[1:]
    fix = "--fix" in args
    paths = [a for a in args if not a.startswith("--")]
    if not paths:
        print(__doc__)
        return
    total_bad = 0
    total_fixed = 0
    for fp in targets(paths):
        text = fp.read_text(encoding="utf-8")
        lines = text.splitlines(keepends=True)
        out = []
        file_bad = 0
        file_fixed = 0
        for n, raw in enumerate(lines, 1):
            body = raw.rstrip("\r\n")
            issues = check_line(body)
            if not issues:
                out.append(raw)
                continue
            file_bad += len(issues)
            if fix and not any(k == "odd" for k, _ in issues):
                new_body, changed = fix_line(body)
                ending = raw[len(body) :]
                out.append(new_body + ending)
                if changed:
                    file_fixed += 1
            else:
                out.append(raw)
                print("MANUAL %s:%d %s" % (fp, n, [k for k, _ in issues]))
        if file_bad:
            total_bad += file_bad
            note = (", fixed %d line(s)" % file_fixed) if fix else ""
            print("%s -> %d issue(s)%s" % (fp, file_bad, note))
            total_fixed += file_fixed
            if fix and file_fixed:
                fp.write_text("".join(out), encoding="utf-8", newline="")
    print("DONE. issues=%d fixed_lines=%d" % (total_bad, total_fixed))


if __name__ == "__main__":
    main()
