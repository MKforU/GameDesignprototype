# unity场景截图与运镜工具

Unity 编辑器工具：在 Scene 视图里摆好视角，一键记成机位或镜头的起点/终点，然后**截全景参考图**、**截分镜首尾帧**、**生成 Cinemachine 运镜轨道**。三件事共用一份镜头数据，所以截出来的首尾帧和生成的运镜一定对得上。

不绑定任何场景：机位、镜头、隐藏规则全部写在一份 JSON 配置里，**一个场景一份配置**，换场景只需新建一份配置。

## 功能

| 功能 | 说明 | 默认输出 |
|---|---|---|
| 截全景 | 每个「全景机位」截一张 | `<截图输出目录>/全景/<机位编号>.png`（1920×1080） |
| 截分镜首尾帧 | 每个「运镜镜头」截起点、终点各一张 | `<截图输出目录>/分镜首尾帧/<镜头编号>_start.png` / `_end.png`（1080×1920 竖屏） |
| 生成运镜轨道 | 每个镜头生成一个预制体和一个 Timeline：`CinemachineSmoothPath` 样条轨道 + `TrackedDolly` 沿轨道走 + `Composer` 看向注视点，Timeline 驱动轨道进度（缓入缓出）和注视点移动 | `<运镜输出目录>/<前缀><镜头编号>.prefab` / `.playable` |

- **从 Scene 视图采点**：
  - 「+ 用当前 Scene 视角新增机位」「取当前视角」
  - 镜头的「设为起点」「追加路径点」「设为终点」
  - 取的是 Scene 相机的位置、注视中心（pivot）和 FOV
- **预览**：机位和镜头起点/终点都能一键把 Scene 视图跳过去看
- **截图时自动隐藏标记物**：可以隐藏 SpriteRenderer、世界空间 Canvas、名字里带指定关键字的物体，截完自动恢复
- 改动会自动保存到 JSON；分辨率、输出目录、前缀都能配
- 支持命令行批处理

## 使用方法

1. 把 4 个 `.cs` 放进 Unity 工程里任意一个 `Editor` 文件夹（**必须在 Editor 目录内**）
2. 等编译完成，从菜单 **Tools → 场景截图与运镜** 打开窗口
3. 打开要拍的场景，点「新建」生成配置（会自动填好当前场景路径）
4. 在 Scene 视图里摆视角：
   - 全景：点「+ 用当前 Scene 视角新增机位」
   - 运镜：点「+ 新增镜头」记下起点 → 移动视角点「追加路径点」→ 最后点「设为终点」（至少 2 个路径点）
5. 点底部「截全景」「截分镜首尾帧」「生成运镜轨道」

### 命令行批处理

```bash
Unity.exe -batchmode -quit -projectPath <工程路径> \
  -executeMethod SceneShotTools.SceneShotBatch.CaptureViews \
  -shotConfig <配置.json>
```

可用入口：`CaptureViews`（截全景）、`CaptureKeyframes`（截首尾帧）、`BuildShots`（生成运镜）。

## 文件说明

| 文件 | 说明 |
|---|---|
| `SceneShotWindow.cs` | 主窗口和批处理入口 |
| `SceneShotConfig.cs` | 配置数据结构（JSON 读写） |
| `SceneShotCapture.cs` | 截全景、截首尾帧 |
| `SceneShotTimelineBuilder.cs` | 生成 Cinemachine 运镜预制体和 Timeline |
| `示例配置_夜店场景.json` | 示例配置：一个夜店场景的 6 个全景机位 + 13 个运镜镜头（总长 143 秒）。坐标只对原场景有效，可以照着格式写自己的 |

## 配置字段

| 字段 | 说明 |
|---|---|
| `scenePath` | 场景路径；留空就用当前打开的场景 |
| `outputDir` | 截图输出目录；相对路径从工程根目录（Assets 的上一级）算起，也可以写绝对路径 |
| `viewWidth` / `viewHeight` | 全景分辨率 |
| `keyWidth` / `keyHeight` | 首尾帧分辨率 |
| `prefabDir` / `prefabPrefix` | 运镜输出目录（必须在 `Assets/` 下）、预制体名前缀 |
| `hideSpriteRenderers` / `hideCanvas` / `hideNameContains` | 截图时隐藏哪些东西 |
| `views[]` | 全景机位：`id`、`position`、`lookAt`、`fov` |
| `shots[]` | 运镜镜头：`id`、`note`、`waypoints[]`、`lookAtStart`、`lookAtEnd`、`duration`、`fov` |

## 环境依赖

- Unity 2022.3.x（开发版本，其他 2021.3 及以上版本预计兼容）
- **Cinemachine 2.x** 和 **Timeline** 包（只用截图功能也要装，因为运镜脚本要编译；不想装就删掉 `SceneShotTimelineBuilder.cs` 和窗口里相关的两个按钮）

## 注意事项

- 同名的预制体和 Timeline 会被**覆盖重建**
- 截图走的是独立相机的 `Camera.Render`，不经过游戏里的相机后处理栈。如果场景依赖特定的 URP Renderer 或 Volume，效果可能和游戏里有差别
