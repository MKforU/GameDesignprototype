# unity运镜轨道生成

Unity 编辑器内的运镜镜头批量生成工具：用 Cinemachine 样条轨道 + Timeline，一次生成一整套带真实空间曲率的镜头（方案 A，13 镜，总长约 143 秒）。

## 功能

- 每镜 = `CinemachineSmoothPath` + `CinemachineTrackedDolly` + Timeline AnimationTrack
- 镜头覆盖：全场俯掠、舞池多象限、主舞台与 DJ、小舞台、吧台、空中包厢（双候选）、全场广角大气感三连
- 路径点、注视点、时长、FOV 全部写在脚本顶部的 `PlanA` 数组里，改数据即可换镜头
- 批处理入口：`FreeCamShotBuilder.BuildPlanA`

## 使用方法

1. 把 `FreeCamShotBuilder.cs` 放进 Unity 工程任意 `Editor` 文件夹，`.meta` 建议一并复制
2. 等待编译完成，调用 `BuildPlanA`（菜单或命令行批处理）

## 环境依赖

- Unity 2022.3.x
- **Cinemachine** 与 **Timeline** 包

## 注意事项

输出目录为**占位示例（已脱敏）**，使用时改成自己的：

```csharp
const string OutDir = "Assets/Art/FreeCamera";
```

脚本里的锚点和路径坐标是按原场景实测写的，换场景需要重新采点。
