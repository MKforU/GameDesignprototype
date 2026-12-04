# md-bold-lint

**AI Markdown 格式适配中文** —— 检查并修复 Markdown 加粗 `**` 因中文全角标点紧贴导致的渲染翻车。

面向场景：AI 生成 / 编辑的中文 Markdown（策划案、文档、笔记）。在严格按 CommonMark 的渲染器（Typora、GitHub Flavored Markdown、协作文档导入等）里，`**` 紧贴全角括号、引号时会失效，星号原样冒出来；宽松预览器又不翻车，于是「同一文档有的地方正常、有的地方坏」。

## 两种典型雷区

| 雷型 | 写法 | 结果 |
|---|---|---|
| 收尾符翻车 | `（xx）**汉字` | 不认作收尾，`**` 原样显示 |
| 开头符翻车 | `汉字**（xx）**` | 不认作开头，同样翻车 |

## 用法

零依赖，Python 3 标准库：

```bash
# 只检查，报告问题行
python scripts/md_bold_lint.py <文件或目录>...

# 自动修复（在 ** 外侧垫一个空格，不改文案）
python scripts/md_bold_lint.py --fix <文件或目录>...
```

- 行内代码 `` `code` `` 里的星号免疫（不误报）  
- `**` 数量为奇数（未配对）→ 报 `MANUAL`，需人工处理  

## 写作规避（治本）

`**` 旁至少挨一个**汉字或空格**，全角括号放粗体外面：

- ❌ `按**四舍五入（half-up）**取整` → ✅ `按**四舍五入**（half-up）取整`  
- ❌ `点击**【确认】**后` → ✅ `点击 **【确认】** 后`

## 作为 MiMo 技能使用

把本目录放到 `~/.config/mimocode/skills/md-bold-lint/`，即可被 MiMo Desktop 识别为全局技能（`SKILL.md` + `scripts/` + `locales/`）。技能会在写完含加粗的 Markdown、准备导出 / 粘贴，或反馈「星号冒出来」时触发检查。

## 仓库结构

```
SKILL.md                    # 技能定义（触发条件 + 工作流）
scripts/md_bold_lint.py     # 校验 / 自动修脚本
locales/                    # MiMo 插件页显示文案（zh-CN / en-US）
README.md                   # 本说明
```
