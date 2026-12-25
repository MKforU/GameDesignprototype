"""Markdown 格式校验与自动修复（CommonMark flanking / 表格分隔行 / 引用块空行）

检查与修复项：
  1) 加粗侧边与内侧空格校验：
     - 内侧空格：`**文字 **` → `**文字** `、`** 文字**` → ` **文字**`
     - 收尾符：`（xx）**汉字` → `**` 后垫空格
     - 开头符：`汉字**（xx）**` → `**` 前垫空格
     - `**` 数量为奇数（未配对）→ 只报告，需人工处理
  2) 单波浪号 `~` 误触发删除线（同一行多个半角 `~`，非 `~~`）→ 替换为全角 `～`
  3) 表格缺少分隔行（`| 项 | 内容 |` 后缺少 `| --- | --- |`）→ 自动补齐对应列数的分隔行
  4) 引用块（`>`）紧贴表格或分隔线（`---`）缺少空行 → 自动插入空行
  5) （可选 `--feishu`）飞书导入/同步前体检：
     - `FEISHU_MERMAID`：检测到 `mermaid` 围栏块（飞书 Markdown 导入易触发 `degrade_code=2107` 丢画板），建议改用 `<whiteboard type="svg">`
     - `FEISHU_DETAILS`：检测到 `<details>` / `<summary>` 标签，提示同步后检查飞书渲染效果
     - `FEISHU_LOCAL_IMG`：检测到本地相对路径图片（`![...](...)`），提示先确认图片是否已传至飞书

用法：
  python md_bold_lint.py <文件或目录>...             # 只检查基础 Markdown 问题
  python md_bold_lint.py --fix <文件或目录>...       # 自动修复基础问题
  python md_bold_lint.py --feishu <文件或目录>...    # 叠加飞书导入/同步专项检查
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
    """返回 [(kind, pos)]，kind ∈ opener / closer / inner_ws / tilde / odd。"""
    masked = mask_code(line)
    idxs = [m.start() for m in re.finditer(r"\*\*", masked)]
    issues = []
    if len(idxs) % 2:
        issues.append(("odd", None))
    for k in range(0, len(idxs) - 1, 2):
        i, j = idxs[k], idxs[k + 1]
        inner = masked[i + 2 : j]
        if inner and (inner[0].isspace() or inner[-1].isspace()):
            issues.append(("inner_ws", i))
        olf, _ = flanking(
            masked[i - 1] if i else None,
            masked[i + 2] if i + 2 < len(masked) else None,
        )
        _, crf = flanking(
            masked[j - 1] if j else None,
            masked[j + 2] if j + 2 < len(masked) else None,
        )
        if not olf:
            issues.append(("opener", i))
        if not crf:
            issues.append(("closer", j))
    if re.sub(r"~~", "", masked).count("~") >= 2:
        issues.append(("tilde", None))
    return issues


def _mask_inline_code_keep_tokens(line):
    codes = []

    def _save(m):
        codes.append(m.group(0))
        return "\x00CODE%d\x00" % (len(codes) - 1)

    return re.sub(r"`[^`]*`", _save, line), codes


def _restore_inline_code(line, codes):
    for idx, val in enumerate(codes):
        line = line.replace("\x00CODE%d\x00" % idx, val)
    return line


def fix_line(line):
    """修复内侧空格、外侧侧边空格、以及单波浪号 `~`（转全角 `～`）。奇数 `**` 不动。"""
    tmp, codes = _mask_inline_code_keep_tokens(line)
    changed = False

    # 1) 修复单波浪号 '~'（跳过 '~~' 删除线）
    if re.sub(r"~~", "", tmp).count("~") >= 2:
        new_tmp = re.sub(r"(?<!~)~(?!~)", "～", tmp)
        if new_tmp != tmp:
            tmp = new_tmp
            changed = True

    # 2) 修复 **...** 内侧首尾空格（外移到 ** 外侧，避免连续双空格）
    idxs = [m.start() for m in re.finditer(r"\*\*", tmp)]
    if len(idxs) % 2:
        return _restore_inline_code(tmp, codes), changed

    if idxs:
        out = []
        last = 0
        for k in range(0, len(idxs), 2):
            i, j = idxs[k], idxs[k + 1]
            inner = tmp[i + 2 : j]
            stripped = inner.strip()
            out.append(tmp[last:i])
            if stripped != inner:
                lead_ws = " " if inner and inner[0].isspace() else ""
                trail_ws = " " if inner and inner[-1].isspace() else ""
                if lead_ws and i > 0 and tmp[i - 1].isspace():
                    lead_ws = ""
                if trail_ws and j + 2 < len(tmp) and tmp[j + 2].isspace():
                    trail_ws = ""
                out.append("%s**%s**%s" % (lead_ws, stripped, trail_ws))
                changed = True
            else:
                out.append(tmp[i : j + 2])
            last = j + 2
        out.append(tmp[last:])
        tmp = "".join(out)

    # 3) 修复外侧侧边条件（在清理完内侧空格后重算）
    idxs = [m.start() for m in re.finditer(r"\*\*", tmp)]
    edits = []
    for k in range(0, len(idxs) - 1, 2):
        i, j = idxs[k], idxs[k + 1]
        olf, _ = flanking(
            tmp[i - 1] if i else None,
            tmp[i + 2] if i + 2 < len(tmp) else None,
        )
        _, crf = flanking(
            tmp[j - 1] if j else None,
            tmp[j + 2] if j + 2 < len(tmp) else None,
        )
        if not olf:
            edits.append((i, " "))
            changed = True
        if not crf:
            edits.append((j + 2, " "))
            changed = True
    for pos, txt in sorted(edits, key=lambda x: -x[0]):
        tmp = tmp[:pos] + txt + tmp[pos:]

    return _restore_inline_code(tmp, codes), changed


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


def process_file_lines(fp, lines, fix, feishu=False):
    """检查并可选修复单文件所有行，返回 (out_lines, file_bad, file_fixed)。"""
    out = []
    file_bad = 0
    file_fixed = 0
    in_fence = False
    in_mermaid = False
    in_table = False
    table_row_idx = 0

    for idx, raw in enumerate(lines):
        n = idx + 1
        body = raw.rstrip("\r\n")
        ending = raw[len(body) :] or "\n"
        stripped = body.strip()

        if stripped.startswith("```") or stripped.startswith("~~~"):
            if not in_fence:
                in_fence = True
                lang = stripped.lstrip("`~").strip().lower()
                if feishu and lang == "mermaid":
                    in_mermaid = True
                    file_bad += 1
                    print(
                        "FEISHU_MERMAID %s:%d mermaid block may fail in Feishu (degrade_code=2107); prefer <whiteboard type=\"svg\">"
                        % (fp, n)
                    )
            else:
                in_fence = False
                in_mermaid = False
            in_table = False
            table_row_idx = 0
            out.append(raw)
            continue

        if in_fence:
            if feishu and in_mermaid and re.search(r"<br\s*/?>", body, re.IGNORECASE):
                file_bad += 1
                print("FEISHU_MERMAID_BR %s:%d avoid <br/> inside mermaid labels for Feishu" % (fp, n))
            out.append(raw)
            continue

        if feishu:
            if re.search(r"</?(?:details|summary)\b", body, re.IGNORECASE):
                file_bad += 1
                print("FEISHU_DETAILS %s:%d HTML <details>/<summary> may not collapse cleanly in Feishu" % (fp, n))
            for m in re.finditer(r"!\[[^\]]*\]\(([^)]+)\)", body):
                img_ref = m.group(1).strip()
                if not img_ref.startswith(("http://", "https://", "data:")):
                    file_bad += 1
                    print("FEISHU_LOCAL_IMG %s:%d local image '%s' will not auto-upload in markdown overwrite" % (fp, n, img_ref))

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
    feishu = "--feishu" in args
    paths = [a for a in args if not a.startswith("--")]
    if not paths:
        print(__doc__)
        return
    total_bad = 0
    total_fixed = 0
    for fp in targets(paths):
        text = fp.read_text(encoding="utf-8")
        lines = text.splitlines(keepends=True)
        out, file_bad, file_fixed = process_file_lines(fp, lines, fix, feishu=feishu)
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
