# unity场景截图工具

Unity 编辑器内的场景批量截图工具（Editor-only，单文件，无第三方依赖）。用预设机位给一个场景批量出图，可作为视频生成（如 Seedance）的参考图。

## 功能

- **全景参考图**：1920×1080（16:9），6 个预设机位（室内总览 / 主舞台正面 / DJ 台与大屏 / 吧台 / 空中包厢 / 舞池全景）
- **分镜首尾帧**：1080×1920（9:16 竖屏），每镜 start / end 两张
- 截图前自动隐藏场景里的交互标记物（`InteractiveUI`、`SpriteRenderer`、`Spot_*`、`Feedback`、`BulletPoint`、Canvas 子物体），截完自动恢复
- 机位由场景包围盒 + 命名锚点（`Stage` / `Dj` / `BigSC` / `BarCounter` / `VIPSofa`）推算，找不到锚点时用兜底坐标
- 支持命令行批处理：`DmClubScreenshotTool.Capture` / `DmClubScreenshotTool.CaptureKeyframes`

## 使用方法

1. 把 `DmClubScreenshotTool.cs` 放进 Unity 工程任意 `Editor` 文件夹，`.meta` 建议一并复制
2. 等待编译完成
3. 菜单 **Tools → 弹幕玩法** 下选择对应截图项

## 环境依赖

- Unity 2022.3.x，仅用 Unity 内置 API

## 注意事项

脚本顶部的路径为**占位示例（已脱敏）**，使用时改成自己的：

```csharp
const string ScenePath  = "Assets/Art/Scenes/DM_Club.unity";
const string OutDir     = @"D:\Output\dm_club_refs";
const string OutKeyDir  = @"D:\Output\dm_club_keyframes";
```

机位坐标是按原场景实测写的，换场景需要自己调整 `views` 列表。
