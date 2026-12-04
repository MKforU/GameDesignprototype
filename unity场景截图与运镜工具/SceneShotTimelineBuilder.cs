using System;
using System.Collections.Generic;
using Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace SceneShotTools
{
    /// <summary>
    /// 运镜轨道生成：每个镜头生成一个预制体 + 一个 Timeline
    ///   CinemachineSmoothPath（样条轨道）+ CinemachineTrackedDolly（沿轨道移动）
    ///   + CinemachineComposer（看向注视点）+ Timeline 驱动轨道进度和注视点移动
    /// 依赖：Cinemachine 2.x、Timeline
    /// </summary>
    public static class SceneShotTimelineBuilder
    {
        public static int Build(SceneShotConfig c, MoveShot only = null)
        {
            var dir = (c.prefabDir ?? "").TrimEnd('/');
            if (!dir.StartsWith("Assets"))
                throw new ArgumentException("prefabDir 必须在 Assets/ 下: " + dir);
            EnsureFolder(dir);

            var list = only != null ? new List<MoveShot> { only } : c.shots;
            var built = new List<string>();

            foreach (var shot in list)
            {
                if (shot.waypoints == null || shot.waypoints.Count < 2)
                {
                    Debug.LogWarning($"[SceneShot] {shot.id} 路径点少于 2 个，跳过");
                    continue;
                }

                var name = c.prefabPrefix + shot.id;
                var prefabPath = $"{dir}/{name}.prefab";
                var timelinePath = $"{dir}/{name}.playable";
                AssetDatabase.DeleteAsset(prefabPath);
                AssetDatabase.DeleteAsset(timelinePath);

                var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                timeline.name = name;
                AssetDatabase.CreateAsset(timeline, timelinePath);

                var cmTrack = timeline.CreateTrack<CinemachineTrack>(null, "CM");
                var dollyTrack = timeline.CreateTrack<AnimationTrack>(null, "DollyPath");

                var root = new GameObject(name);
                try
                {
                    // 1. 样条轨道
                    var trackGo = new GameObject("Track_" + shot.id);
                    trackGo.transform.SetParent(root.transform, false);
                    var path = trackGo.AddComponent<CinemachineSmoothPath>();
                    path.m_Looped = false;
                    path.m_Resolution = 20;
                    var wps = new CinemachineSmoothPath.Waypoint[shot.waypoints.Count];
                    for (var i = 0; i < wps.Length; i++)
                        wps[i] = new CinemachineSmoothPath.Waypoint { position = shot.waypoints[i], roll = 0f };
                    path.m_Waypoints = wps;

                    // 2. 注视点（起止不同则由 Timeline 驱动移动）
                    var lookAtMoved = Vector3.Distance(shot.lookAtStart, shot.lookAtEnd) > 0.01f;
                    var lookAtGo = new GameObject("LookAt_" + shot.id);
                    lookAtGo.transform.SetParent(root.transform, false);
                    lookAtGo.transform.position = shot.lookAtStart;
                    Animator lookAtAnimator = null;
                    if (lookAtMoved)
                    {
                        lookAtAnimator = lookAtGo.AddComponent<Animator>();
                        lookAtAnimator.applyRootMotion = false;
                    }

                    // 3. 虚拟相机
                    var camGo = new GameObject("Cam_" + shot.id);
                    camGo.transform.SetParent(root.transform, false);
                    camGo.transform.position = shot.waypoints[0];
                    var initDir = shot.lookAtStart - shot.waypoints[0];
                    if (initDir.sqrMagnitude > 0.001f)
                        camGo.transform.rotation = Quaternion.LookRotation(initDir);

                    var camAnimator = camGo.AddComponent<Animator>();
                    camAnimator.applyRootMotion = false;

                    var vcam = camGo.AddComponent<CinemachineVirtualCamera>();
                    vcam.Priority = 10;
                    vcam.m_Lens.FieldOfView = shot.fov;
                    vcam.m_Lens.NearClipPlane = 0.1f;
                    vcam.m_Lens.FarClipPlane = 5000f;
                    vcam.LookAt = lookAtGo.transform;

                    var dolly = vcam.AddCinemachineComponent<CinemachineTrackedDolly>();
                    dolly.m_Path = path;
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

                    // 4. PlayableDirector + Timeline
                    var director = root.AddComponent<PlayableDirector>();
                    director.playableAsset = timeline;
                    director.timeUpdateMode = DirectorUpdateMode.GameTime;
                    director.playOnAwake = false;

                    var cmClip = cmTrack.CreateClip<CinemachineShot>();
                    cmClip.displayName = camGo.name;
                    cmClip.start = 0;
                    cmClip.duration = shot.duration;
                    BindShot(cmClip, vcam, director);

                    // 轨道进度 0 → 1（缓入缓出）
                    var dollyAnim = new AnimationClip { name = "Clip_Dolly_" + shot.id, legacy = false };
                    AnimationUtility.SetEditorCurve(
                        dollyAnim,
                        EditorCurveBinding.FloatCurve(CinemachineVirtualCamera.PipelineName, typeof(CinemachineTrackedDolly), "m_PathPosition"),
                        AnimationCurve.EaseInOut(0f, 0f, shot.duration, 1f));
                    AssetDatabase.AddObjectToAsset(dollyAnim, timeline);
                    var dollyClip = dollyTrack.CreateClip(dollyAnim);
                    dollyClip.displayName = dollyAnim.name;
                    dollyClip.start = 0;
                    dollyClip.duration = shot.duration;
                    director.SetGenericBinding(dollyTrack, camAnimator);

                    if (lookAtMoved)
                    {
                        var lookTrack = timeline.CreateTrack<AnimationTrack>(null, "LookAtMove");
                        var lookAnim = new AnimationClip { name = "Clip_LookAt_" + shot.id, legacy = false };
                        SetVec3Curve(lookAnim, "m_LocalPosition", shot.lookAtStart, shot.lookAtEnd, shot.duration);
                        AssetDatabase.AddObjectToAsset(lookAnim, timeline);
                        var lookClip = lookTrack.CreateClip(lookAnim);
                        lookClip.displayName = lookAnim.name;
                        lookClip.start = 0;
                        lookClip.duration = shot.duration;
                        director.SetGenericBinding(lookTrack, lookAtAnimator);
                    }

                    EditorUtility.SetDirty(timeline);
                    AssetDatabase.SaveAssets();
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    built.Add($"{name} ({shot.duration}s, FOV={shot.fov}, {(lookAtMoved ? "注视点移动" : "注视点固定")}) {shot.note}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[SceneShot] 运镜生成 {built.Count} 套 → {dir}\n{string.Join("\n", built)}");
            return built.Count;
        }

        private static void SetVec3Curve(AnimationClip clip, string prop, Vector3 a, Vector3 b, float duration)
        {
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Transform), prop + ".x"), AnimationCurve.EaseInOut(0f, a.x, duration, b.x));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Transform), prop + ".y"), AnimationCurve.EaseInOut(0f, a.y, duration, b.y));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Transform), prop + ".z"), AnimationCurve.EaseInOut(0f, a.z, duration, b.z));
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parts = folder.Split('/');
            var cur = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private static void BindShot(TimelineClip clip, CinemachineVirtualCamera vcam, PlayableDirector director)
        {
            if (!(clip.asset is CinemachineShot shot)) return;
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
}
