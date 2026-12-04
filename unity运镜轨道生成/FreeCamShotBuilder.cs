using System;
using System.Collections.Generic;
using System.IO;
using Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// 方案A 样条弧线轨道版（A01–A13）：
/// 1. 全部采用 CinemachineSmoothPath + CinemachineTrackedDolly + Timeline AnimationTrack，带真实空间曲率；
/// 2. 彻底打散正中轴同角度推进，中心舞池覆盖 4 个不同象限/高度/曲率；
/// 3. 全场包含 A01 单镜斜角俯掠 + A11~A13 三套广角（FOV=48）大气感全局展示；空中包厢提供 A09 / A10 两套候选供工程对比。
/// 批处理入口：FreeCamShotBuilder.BuildPlanA
/// </summary>
public static class FreeCamShotBuilder
{
    private const string OutDir = "Assets/Art/FreeCamera" // 占位输出目录;

    private readonly struct Shot
    {
        public readonly string Id;
        public readonly Vector3[] Waypoints;
        public readonly Vector3 LookAtStart;
        public readonly Vector3 LookAtEnd;
        public readonly float Duration;
        public readonly float Fov;
        public readonly string Place;
        public readonly string Note;

        public Shot(
            string id,
            Vector3[] waypoints,
            Vector3 lookAtStart,
            Vector3 lookAtEnd,
            float duration,
            string place,
            string note,
            float fov = 40f)
        {
            Id = id;
            Waypoints = waypoints;
            LookAtStart = lookAtStart;
            LookAtEnd = lookAtEnd;
            Duration = duration;
            Fov = fov;
            Place = place;
            Note = note;
        }
    }

    // 场景实测锚点
    private static readonly Vector3 Floor = new Vector3(0f, 1.0f, 0f);
    private static readonly Vector3 StageLook = new Vector3(-0.17f, 2.2f, -17.27f);
    private static readonly Vector3 DjScreen = new Vector3(0f, 6.5f, -14.0f);
    private static readonly Vector3 SmallStageLeft = new Vector3(-5.46f, 1.5f, -9.37f);
    private static readonly Vector3 SmallStageRight = new Vector3(5.27f, 1.5f, -9.37f);
    private static readonly Vector3 Bar = new Vector3(1.30f, 1.2f, 14.22f);
    private static readonly Vector3 AirVip = new Vector3(-0.04f, 9.95f, -7.54f);

    // 总长 143s（13 镜：A01 全场 + A02~A05 舞池4象限 + A06 主舞台DJ + A07 小舞台 + A08 吧台 + A09/A10 空中包厢双方案 + A11~A13 全场广角大气感三连）
    private static readonly Shot[] PlanA =
    {
        // A01 全场定场（单镜闭环）：左后高位 35° 斜角大弧线俯掠，先掠顶灯再压向舞池与主舞台
        new Shot("A01",
            new[]
            {
                new Vector3(-9.5f, 11.5f, 17.5f),
                new Vector3(-3.5f, 10.5f, 16.0f),
                new Vector3(3.5f, 9.8f, 14.5f),
                new Vector3(8.5f, 9.2f, 12.0f),
            },
            new Vector3(0f, 7.5f, -6.0f),
            new Vector3(0f, 2.0f, -4.0f),
            12f, "Overview", "单镜闭环：左后高位斜角弧线俯掠"),

        // A02 舞池-1 Hero：左前高位 ~115° 立体缓降圆弧俯绕粉圈
        new Shot("A02",
            new[]
            {
                new Vector3(2.0f, 7.0f, 13.5f),
                new Vector3(-7.5f, 6.4f, 10.5f),
                new Vector3(-12.5f, 5.8f, 3.0f),
                new Vector3(-12.0f, 5.2f, -5.5f),
            },
            Floor, Floor,
            14f, "DanceFloor", "左前高位 ~115° 立体缓降圆弧俯绕"),

        // A03 舞池-2 贴地：右侧超低贴地微凸弧掠，微仰带出人群与光束
        new Shot("A03",
            new[]
            {
                new Vector3(12.0f, 1.8f, 8.0f),
                new Vector3(6.0f, 1.6f, 5.0f),
                new Vector3(0.0f, 1.8f, 5.5f),
                new Vector3(-6.5f, 2.2f, 8.5f),
            },
            new Vector3(0f, 1.2f, 0f),
            new Vector3(0f, 1.8f, -2.0f),
            9f, "DanceFloor", "右侧超低贴地微凸弧掠"),

        // A04 舞池-3 斜降：右前 45° 外凸 J 型弧线缓降靠近粉圈（替代旧中轴正推）
        new Shot("A04",
            new[]
            {
                new Vector3(10.5f, 5.2f, 11.5f),
                new Vector3(8.0f, 4.4f, 7.0f),
                new Vector3(4.2f, 3.4f, 4.2f),
                new Vector3(1.2f, 2.8f, 3.8f),
            },
            new Vector3(0f, 1.1f, 0f),
            new Vector3(0f, 1.1f, 0f),
            11f, "DanceFloorCenter", "右前 45° 外凸 J 型弧线缓降"),

        // A05 舞池-4 反打：舞台侧后方 150°+ 反打视角，外弧爬升俯瞰舞池
        new Shot("A05",
            new[]
            {
                new Vector3(-6.5f, 3.0f, -7.5f),
                new Vector3(-2.5f, 4.2f, -9.0f),
                new Vector3(3.0f, 5.5f, -8.5f),
                new Vector3(7.5f, 6.5f, -5.5f),
            },
            new Vector3(0f, 1.0f, 1.5f),
            new Vector3(0f, 1.0f, 1.5f),
            10f, "DanceFloorCenter", "舞台侧后反打视角外弧爬升"),

        // A06 主舞台+DJ：右前 30° 低仰角弧线爬升，由舞台台面自然带出 DJ 台与巨屏
        new Shot("A06",
            new[]
            {
                new Vector3(6.5f, 2.2f, -3.5f),
                new Vector3(4.8f, 3.0f, -6.0f),
                new Vector3(2.2f, 4.2f, -7.8f),
                new Vector3(-1.0f, 5.2f, -8.5f),
            },
            StageLook, DjScreen,
            11f, "Stage", "右前 30° 低仰角弧线爬升带出 DJ 与巨屏"),

        // A07 双侧小舞台：浅 S 型曲线游移，视线从左小舞台平滑扫过舞池到右小舞台
        new Shot("A07",
            new[]
            {
                new Vector3(-12.5f, 3.6f, 5.5f),
                new Vector3(-7.0f, 2.8f, 1.5f),
                new Vector3(-1.0f, 3.4f, 3.5f),
                new Vector3(6.5f, 3.8f, 1.0f),
            },
            SmallStageLeft, SmallStageRight,
            10f, "DanceFloor", "浅 S 型曲线扫过双侧小舞台"),

        // A08 汽水吧台：50° 斜侧贴吧台外弧滑轨（Arc Dolly），暖粉霓虹视差
        new Shot("A08",
            new[]
            {
                new Vector3(8.2f, 3.2f, 19.5f),
                new Vector3(6.6f, 2.7f, 17.5f),
                new Vector3(4.2f, 2.3f, 16.8f),
                new Vector3(1.5f, 2.2f, 17.8f),
            },
            Bar, Bar,
            9f, "Bar", "50° 斜侧贴吧台外弧滑轨"),

        // A09 空中包厢 A（候选）：左前低位螺旋弧线仰升揭示，突出悬挑压迫感
        new Shot("A09",
            new[]
            {
                new Vector3(-7.0f, 3.2f, 5.5f),
                new Vector3(-4.8f, 4.8f, 3.0f),
                new Vector3(-1.8f, 6.2f, 1.2f),
                new Vector3(1.8f, 7.2f, 0.5f),
            },
            new Vector3(AirVip.x, 6.5f, AirVip.z),
            new Vector3(AirVip.x, 10.2f, AirVip.z),
            10f, "AirVip", "空中包厢候选A：左前低位螺旋弧线仰升揭示"),

        // A10 空中包厢 B（候选）：高位同层 ~75° 缓弧侧绕俯瞰，突出 VIP 视角特权
        new Shot("A10",
            new[]
            {
                new Vector3(6.8f, 11.2f, -2.0f),
                new Vector3(3.5f, 10.8f, 0.8f),
                new Vector3(-1.0f, 10.6f, 1.5f),
                new Vector3(-5.5f, 11.0f, -0.8f),
            },
            new Vector3(AirVip.x, 9.8f, AirVip.z),
            new Vector3(AirVip.x, 9.8f, AirVip.z),
            10f, "AirVip", "空中包厢候选B：高位同层 ~75° 缓弧侧绕俯瞰"),

        // A11 全场广角-1：巨型摇臂斜角拉升全景（FOV=48）
        new Shot("A11",
            new[]
            {
                new Vector3(7.5f, 4.5f, 6.0f),
                new Vector3(10.5f, 7.2f, 11.0f),
                new Vector3(12.5f, 10.2f, 16.0f),
                new Vector3(11.0f, 12.5f, 19.5f),
            },
            new Vector3(0f, 2.0f, -4.0f),
            new Vector3(0f, 4.8f, -10.0f),
            12f, "Overview", "广角全场1：巨型摇臂斜角拉升全景", 48f),

        // A12 全场广角-2：穹顶高空对角线飞越俯瞰（FOV=48）
        new Shot("A12",
            new[]
            {
                new Vector3(11.5f, 12.2f, 17.5f),
                new Vector3(5.5f, 11.8f, 9.5f),
                new Vector3(-4.5f, 11.2f, 2.5f),
                new Vector3(-12.5f, 10.5f, -2.5f),
            },
            new Vector3(0f, 2.0f, 0f),
            new Vector3(0f, 3.5f, -13.0f),
            13f, "Overview", "广角全场2：穹顶高空对角线飞越俯瞰", 48f),

        // A13 全场广角-3：舞台高空反打全场大弧（FOV=48）
        new Shot("A13",
            new[]
            {
                new Vector3(-11.5f, 9.5f, -11.5f),
                new Vector3(-5.0f, 11.2f, -12.5f),
                new Vector3(4.5f, 11.5f, -12.0f),
                new Vector3(11.5f, 10.0f, -9.5f),
            },
            new Vector3(0f, 1.5f, 4.0f),
            new Vector3(0f, 2.5f, 10.0f),
            12f, "Overview", "广角全场3：舞台高空反打全场大弧", 48f),
    };

    [MenuItem("Tools/弹幕玩法/生成 FreeCam 方案A 预制体 (A01-A13)")]
    public static void BuildPlanAFromMenu() => BuildPlanA();

    public static void BuildPlanA()
    {
        try
        {
            // 清掉旧的 FreeCam_A*，避免残留
            foreach (var guid in AssetDatabase.FindAssets("FreeCam_A", new[] { OutDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".prefab") || path.EndsWith(".playable"))
                {
                    AssetDatabase.DeleteAsset(path);
                    Debug.Log("[FreeCamBuild] delete " + path);
                }
            }
            AssetDatabase.SaveAssets();

            EnsureFolder(OutDir);

            var built = new List<string>();
            foreach (var shot in PlanA)
            {
                var name = "FreeCam_" + shot.Id;
                var prefabPath = $"{OutDir}/{name}.prefab";
                var timelinePath = $"{OutDir}/{name}.playable";

                var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                timeline.name = name;
                AssetDatabase.CreateAsset(timeline, timelinePath);

                var cmTrack = timeline.CreateTrack<CinemachineTrack>(null, "CM");
                var dollyTrack = timeline.CreateTrack<AnimationTrack>(null, "DollyPath");

                var root = new GameObject(name);
                try
                {
                    // 1. 样条轨道
                    var trackGo = new GameObject("Track_" + shot.Id);
                    trackGo.transform.SetParent(root.transform, false);
                    var smoothPath = trackGo.AddComponent<CinemachineSmoothPath>();
                    smoothPath.m_Looped = false;
                    smoothPath.m_Resolution = 20;
                    var wps = new CinemachineSmoothPath.Waypoint[shot.Waypoints.Length];
                    for (var i = 0; i < shot.Waypoints.Length; i++)
                    {
                        wps[i] = new CinemachineSmoothPath.Waypoint
                        {
                            position = shot.Waypoints[i],
                            roll = 0f,
                        };
                    }
                    smoothPath.m_Waypoints = wps;

                    // 2. LookAt 目标点（若起止不同则挂 Animator 由 Timeline 驱动）
                    var lookAtMoved = Vector3.Distance(shot.LookAtStart, shot.LookAtEnd) > 0.01f;
                    var lookAtGo = new GameObject("LookAt_" + shot.Id);
                    lookAtGo.transform.SetParent(root.transform, false);
                    lookAtGo.transform.position = shot.LookAtStart;

                    Animator lookAtAnimator = null;
                    if (lookAtMoved)
                    {
                        lookAtAnimator = lookAtGo.AddComponent<Animator>();
                        lookAtAnimator.applyRootMotion = false;
                    }

                    // 3. 虚拟相机（TrackedDolly + Composer + Animator）
                    var camGo = new GameObject("Cam_" + shot.Id);
                    camGo.transform.SetParent(root.transform, false);
                    camGo.transform.position = shot.Waypoints[0];
                    var initDir = shot.LookAtStart - shot.Waypoints[0];
                    if (initDir.sqrMagnitude > 0.001f)
                        camGo.transform.rotation = Quaternion.LookRotation(initDir);

                    var camAnimator = camGo.AddComponent<Animator>();
                    camAnimator.applyRootMotion = false;

                    var vcam = camGo.AddComponent<CinemachineVirtualCamera>();
                    vcam.Priority = 10;
                    vcam.m_Lens.FieldOfView = shot.Fov;
                    vcam.m_Lens.NearClipPlane = 0.1f;
                    vcam.m_Lens.FarClipPlane = 5000f;
                    vcam.LookAt = lookAtGo.transform;

                    var dolly = vcam.AddCinemachineComponent<CinemachineTrackedDolly>();
                    dolly.m_Path = smoothPath;
                    dolly.m_PositionUnits = CinemachinePathBase.PositionUnits.Normalized;
                    dolly.m_PathPosition = 0f;
                    dolly.m_XDamping = 0f;
                    dolly.m_YDamping = 0f;
                    dolly.m_ZDamping = 0f;

                    var composer = vcam.AddCinemachineComponent<CinemachineComposer>();
                    composer.m_HorizontalDamping = 0.5f;
                    composer.m_VerticalDamping = 0.5f;
                    composer.m_DeadZoneWidth = 0f;
                    composer.m_DeadZoneHeight = 0f;

                    // 4. PlayableDirector & Timeline 绑定
                    var director = root.AddComponent<PlayableDirector>();
                    director.playableAsset = timeline;
                    director.timeUpdateMode = DirectorUpdateMode.GameTime;
                    director.playOnAwake = false;

                    var cmClip = cmTrack.CreateClip<CinemachineShot>();
                    cmClip.displayName = camGo.name;
                    cmClip.start = 0;
                    cmClip.duration = shot.Duration;
                    cmClip.blendInDuration = 0;
                    cmClip.blendOutDuration = 0;
                    BindShot(cmClip, vcam, director);

                    // Dolly 动画曲线：m_PathPosition 从 0 平滑到 1
                    var dollyAnim = new AnimationClip { name = "Clip_Dolly_" + shot.Id, legacy = false };
                    var pathBinding = EditorCurveBinding.FloatCurve(
                        CinemachineVirtualCamera.PipelineName,
                        typeof(CinemachineTrackedDolly),
                        "m_PathPosition");
                    AnimationUtility.SetEditorCurve(
                        dollyAnim,
                        pathBinding,
                        AnimationCurve.EaseInOut(0f, 0f, shot.Duration, 1f));
                    AssetDatabase.AddObjectToAsset(dollyAnim, timeline);

                    var dollyTimelineClip = dollyTrack.CreateClip(dollyAnim);
                    dollyTimelineClip.displayName = dollyAnim.name;
                    dollyTimelineClip.start = 0;
                    dollyTimelineClip.duration = shot.Duration;
                    director.SetGenericBinding(dollyTrack, camAnimator);

                    // LookAt 移动曲线（可选）
                    if (lookAtMoved)
                    {
                        var lookAtTrack = timeline.CreateTrack<AnimationTrack>(null, "LookAtMove");
                        var lookAtAnim = new AnimationClip { name = "Clip_LookAt_" + shot.Id, legacy = false };
                        SetVec3Curve(lookAtAnim, "", typeof(Transform), "m_LocalPosition", shot.LookAtStart, shot.LookAtEnd, shot.Duration);
                        AssetDatabase.AddObjectToAsset(lookAtAnim, timeline);

                        var lookAtTimelineClip = lookAtTrack.CreateClip(lookAtAnim);
                        lookAtTimelineClip.displayName = lookAtAnim.name;
                        lookAtTimelineClip.start = 0;
                        lookAtTimelineClip.duration = shot.Duration;
                        director.SetGenericBinding(lookAtTrack, lookAtAnimator);
                    }

                    EditorUtility.SetDirty(timeline);
                    AssetDatabase.SaveAssets();

                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    built.Add($"{name} ({shot.Duration}s, FOV={shot.Fov}, {shot.Place}, {(lookAtMoved ? "LookAtMove" : "LookAtFixed")}, {shot.Note})");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[FreeCamBuild] 生成 {built.Count} 套 → {OutDir}\n{string.Join("\n", built)}");
        }
        catch (Exception e)
        {
            Debug.LogError("[FreeCamBuild] failed: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }

    private static void SetVec3Curve(
        AnimationClip clip,
        string path,
        Type type,
        string propertyPrefix,
        Vector3 startVal,
        Vector3 endVal,
        float duration)
    {
        AnimationUtility.SetEditorCurve(
            clip,
            EditorCurveBinding.FloatCurve(path, type, propertyPrefix + ".x"),
            AnimationCurve.EaseInOut(0f, startVal.x, duration, endVal.x));
        AnimationUtility.SetEditorCurve(
            clip,
            EditorCurveBinding.FloatCurve(path, type, propertyPrefix + ".y"),
            AnimationCurve.EaseInOut(0f, startVal.y, duration, endVal.y));
        AnimationUtility.SetEditorCurve(
            clip,
            EditorCurveBinding.FloatCurve(path, type, propertyPrefix + ".z"),
            AnimationCurve.EaseInOut(0f, startVal.z, duration, endVal.z));
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        var parts = folder.Split('/');
        var cur = parts[0];
        for (var i = 1; i < parts.Length; i++)
        {
            var next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    private static void BindShot(TimelineClip clip, CinemachineVirtualCamera vcam, PlayableDirector director)
    {
        var shot = clip.asset as CinemachineShot;
        if (shot == null) return;

        shot.DisplayName = vcam.name;

        var exposed = Guid.NewGuid().ToString("N");
        var so = new SerializedObject(shot);
        var propName = so.FindProperty("VirtualCamera.exposedName");
        if (propName != null) propName.stringValue = exposed;
        var propDef = so.FindProperty("VirtualCamera.defaultValue");
        if (propDef != null) propDef.objectReferenceValue = vcam;
        so.ApplyModifiedPropertiesWithoutUndo();

        director.SetReferenceValue(exposed, vcam);
        EditorUtility.SetDirty(shot);
    }
}
