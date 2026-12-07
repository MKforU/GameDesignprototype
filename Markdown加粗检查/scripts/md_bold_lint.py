"""Markdown 格式校验与自动修复（CommonMark flanking / 表格分隔行 / 引用块空行）

检查与修复项：
  1) 加粗侧边条件（`**` 外侧全角标点）：
     - 收尾符：`（xx）**汉字` → `**` 后垫空格
     - 开头符：`汉字**（xx）**` → `**` 前垫空格
     - `**` 数量为奇数（未配对）→ 只报告，需人工处理
  2) 表格缺少分隔行（`| 项 | 内容 |` 后缺少 `| --- | --- |`）→ 自动补齐对应列数的分隔行
  3) 引用块（`>`）紧贴表格或分隔线（`---`）缺少空行 → 自动插入空行

用法：
  python md_bold_lint.py <文件或目录>...        # 只检查，报告问题行
  python md_bold_lint.py --fix <文件或目录>...   # 自动修复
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


def is_table_row(line):
    """判断是否为 Markdown 表格行（至少包含两根竖线且首尾为竖线）。"""
    s = line.strip()
    return len(s) >= 3 and s.startswith("|") and s.endswith("|") and s.count("|") >= 2


def is_table_sep(line):
    """判断是否为 Markdown 表格分隔行，如 | --- | --- |。"""
    return bool(re.match(r"^\|(?:\s*:?-{2,}:?\s*\|)+\s*$", line.strip()))


def make_table_sep(header_line):
    """根据表头行生成对应列数的分隔行。"""
    cols = len(header_line.strip().strip("|").split("|"))
    return "| " + " | ".join(["---"] * max(cols, 1)) + " |"


def is_quote_line(line):
    return line.lstrip().startswith(">")


def is_hr_line(line):
    return bool(re.match(r"^\s*---+\s*$", line))


def process_file_lines(fp, lines, fix):
    """检查并可选修复单文件所有行，返回 (out_lines, file_bad, file_fixed)。"""
    out = []
    file_bad = 0
    file_fixed = 0
    in_fence = False
    in_table = False
    table_row_idx = 0

    for idx, raw in enumerate(lines):
        n = idx + 1
        body = raw.rstrip("\r\n")
        ending = raw[len(body) :] or "\n"
        stripped = body.strip()

        if stripped.startswith("```") or stripped.startswith("~~~"):
            in_fence = not in_fence
            in_table = False
            table_row_idx = 0
            out.append(raw)
            continue

        if in_fence:
            out.append(raw)
            continue

        # 1) 检查表格缺少分隔行
        if is_table_row(body):
            if not in_table:
                in_table = True
                table_row_idx = 1
            else:
                table_row_idx += 1
                if table_row_idx == 2 and not is_table_sep(body):
                    file_bad += 1
                    if fix:
                        sep_line = make_table_sep(lines[idx - 1].rstrip("\r\n"))
                        out.append(sep_line + ending)
                        file_fixed += 1
                    else:
                        print("TABLE_SEP %s:%d missing separator row" % (fp, n))
        else:
            in_table = False
            table_row_idx = 0

        # 2) 检查 ** 加粗侧边
        issues = check_line(body)
        if not issues:
            out.append(raw)
        else:
            file_bad += len(issues)
            if fix and not any(k == "odd" for k, _ in issues):
                new_body, changed = fix_line(body)
                out.append(new_body + ending)
                if changed:
                    file_fixed += 1
            else:
                out.append(raw)
                print("MANUAL %s:%d %s" % (fp, n, [k for k, _ in issues]))

        # 3) 检查引用块紧贴表格或分隔线缺少空行
        if idx + 1 < len(lines) and is_quote_line(body):
            next_body = lines[idx + 1].rstrip("\r\n")
            if is_table_row(next_body) or is_hr_line(next_body):
                file_bad += 1
                if fix:
                    out.append(ending)
                    file_fixed += 1
                else:
                    print("QUOTE_GAP %s:%d missing blank line after blockquote" % (fp, n))

    return out, file_bad, file_fixed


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
        out, file_bad, file_fixed = process_file_lines(fp, lines, fix)
        if file_bad:
            total_bad += file_bad
            note = (", fixed %d item(s)" % file_fixed) if fix else ""
            print("%s -> %d issue(s)%s" % (fp, file_bad, note))
            total_fixed += file_fixed
            if fix and file_fixed:
                fp.write_text("".join(out), encoding="utf-8", newline="")
    print("DONE. issues=%d fixed_items=%d" % (total_bad, total_fixed))


if __name__ == "__main__":
    main()
