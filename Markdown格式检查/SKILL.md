---
name: md-feishu-sync
description: 检查并修复中文 Markdown 格式问题，并支持飞书（Lark）文档同步前体检与安全上传规范（含图片保护、原生 SVG 画板替换 Mermaid、汇总表登记）。Use when 用户写或修改 Markdown、准备同步/导入/粘贴到飞书、或反馈「星号冒出来」「加粗没生效」「表格没渲染」「画板/流程图没出来」「飞书同步出错」。Do NOT use for 非 Markdown、纯代码注释、英文-only 无全角标点文档的排版美化。
---

# 中文 Markdown 检查与飞书同步规范（md-feishu-sync / 原 md-lint-zh）

严格按 CommonMark / GFM 的渲染器（VS Code 预览 / Typora / 飞书导入等）里，常见问题有三类：

1. **加粗侧边与内侧空格翻车**：`（xx）**汉字`（收尾失败）、`汉字**（xx）**`（开头失败），或 `**文字 **` / `** 文字**`（空格垫进星号内侧），导致星号原样显示。
2. **单波浪号 `~` 误触发删除线**：同一行出现 ≥2 个半角 `~`（如 `2~5 / 6~20`），飞书会按删除线语法划掉中间内容；区间统一用全角 `～`。
3. **表格缺少分隔行**：`| 项 | 内容 |` 后缺少 `| --- | --- |`，导致整张表被渲染成纯文本。
4. **引用块缺少空行**：`>` 引用块紧贴表格或 `---` 分隔线，导致后续块级元素被吞进引用块。

## 写作规避（治本）

`**` 旁至少挨一个**汉字或空格**，全角括号放粗体**外面**：

- ❌ `按**四舍五入（half-up）**取整` → ✅ `按**四舍五入**（half-up）取整`
- ❌ `点击**【确认】**后` → ✅ `点击 **【确认】** 后`
- 表格表头下方保留 `| --- | --- |`，引用块与表格/`---` 之间保留空行。

## 用法（治已病）

脚本在 `scripts/md_bold_lint.py`，仅依赖 Python 3 标准库：

```bash
# 只检查，报告问题行
python scripts/md_bold_lint.py <文件或目录>...

# 自动修复
python scripts/md_bold_lint.py --fix <文件或目录>...

# 叠加飞书同步前专项检查（mermaid 画板 / <details> / 本地图片）
python scripts/md_bold_lint.py --feishu <文件或目录>...
```

脚本行为约定：

- **加粗修复**：内侧首尾空格自动外移到 `**` 外侧；开头符失败 → `**` 前垫空格；收尾符失败 → `**` 后垫空格；奇数未配对报 `MANUAL` 人工处理。
- **单波浪号修复**：同一行出现 ≥2 个半角 `~`（排除 `~~` 删除线）时报 `tilde`，`--fix` 自动替换为全角 `～`。
- **表格修复**：检测到表格第 2 行缺少分隔行时报 `TABLE_SEP`，`--fix` 按表头列数自动补齐 `| --- | ... |`。
- **引用块空行修复**：检测到 `>` 紧贴表格或 `---` 时报 `QUOTE_GAP`，`--fix` 自动插入空行。
- **代码免疫**：围栏代码块与行内代码 `` `code` `` 内部不参与校验。

## 飞书同步与画板规则（配合 `@larksuite/cli`）

当使用 `lark-cli` 把本地 Markdown 同步到飞书 Wiki / 云文档时，**必须**遵守以下 4 条硬规则：

1. **覆盖前强制体检图片/媒体（防误删图）**  
   执行 `docs +update --command overwrite` 前，先用 `lark-cli docs +fetch --doc <token>` 扫描目标文档是否含 `<img`、`<image`、`<media`、`<file`、`<whiteboard` 标签：
   - **0 个媒体标签**：可安全执行 `overwrite --doc-format markdown --content "@<file>"`
   - **存在媒体标签**：**严禁 `overwrite`**，改用 `str_replace` 或 `block_*` 精准修改，防止冲掉飞书内嵌图片。
2. **流程图 / 画板优先用原生 SVG（避开 Mermaid `degrade_code=2107`）**  
   飞书 Markdown 导入遇到 ```` ```mermaid ```` 围栏块可能解析失败并丢弃画板（尤其含中文或 `<br/>` 标签）。遇到流程图时：
   - 先用 `docs +fetch --detail with-ids` 定位目标段落 `block_id`
   - 再用 `docs +update --command block_insert_after --block-id <id> --doc-format xml --content '<whiteboard type="svg">...</whiteboard>'` 插入原生 SVG 画板（检查返回 `result: "success"`、`warnings: []`）。
3. **表格防折行与标题简洁**  
   一级标题不重复加冗余项目名后缀；长里程碑/备注列控制在单行宽度内，避免飞书表格个别行突然撑高成两行。
4. **新建文档后同步登记与回填**  
   用 `wiki +node-create --space-id <space_id> --obj-type docx --title <标题>` 建在对应知识库同级 → 上传正文 → 在汇总表按原 `<cite doc-id="..." file-type="wiki" title="..." type="doc"></cite>` 格式追加 → 把 Wiki URL 回填到本地 md 页眉。

## 工作流

1. 用户报「星号冒出来 / 加粗不生效 / 表格没渲染」，或刚写完 md → 跑检查
2. 有问题 → 跑 `--fix` → 复检到 `issues=0`
3. 出现 `MANUAL` 行 → 逐行人工核对 `**` 配对关系
4. 准备同步飞书 → 跑 `--feishu` → 检查目标飞书文档媒体标签 → 安全覆盖或精准替换 → 遇 Mermaid 改插原生 `<whiteboard type="svg">` → 回填飞书链接
