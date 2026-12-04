using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// DM_Club 场景批量截图（Editor-only）。
/// Capture      → 16:9 Seedance 参考全景
/// CaptureKeyframes → 竖屏 9:16 分镜首尾帧（方案A/B 每镜 start/end）
/// 批处理入口：DmClubScreenshotTool.Capture / CaptureKeyframes
/// </summary>
public static class DmClubScreenshotTool
{
    private const string ScenePath = "Assets/Art/Scenes/DM_Club.unity" // 占位路径，改成你工程里的场景;
    private const string OutDir = @"D:\Output\dm_club_refs" // 占位输出目录;
    private const string OutKeyDir = @"D:\Output\dm_club_keyframes" // 占位输出目录;
    private const int Width = 1920;
    private const int Height = 1080;
    private const int KeyW = 1080;
    private const int KeyH = 1920;

    [MenuItem("Tools/弹幕玩法/DM_Club 截图（Seedance 参考）")]
    public static void CaptureFromMenu() => Capture();

    [MenuItem("Tools/弹幕玩法/DM_Club 分镜首尾帧（竖屏）")]
    public static void CaptureKeyframesFromMenu() => CaptureKeyframes();

    public static void Capture()
    {
        try
        {
            Directory.CreateDirectory(OutDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var hidden = HideMarkers();
            Debug.Log($"[DmClubShot] hidden markers: {hidden}");

            var bounds = CalculateClubBounds();
            Debug.Log($"[DmClubShot] club bounds center={bounds.center} size={bounds.size}");

            DiagnoseMaterials();

            // 已知锚点（来自需求文档）+ 室内机位
            var stage = FindCenter("Stage", new Vector3(0f, 1.5f, 0f));
            var dj = FindCenter("Dj", new Vector3(0f, 2f, -13.9f));
            var screen = FindCenter("BigSC", new Vector3(0f, 13f, -14f));
            var bar = FindCenter("BarCounter", FindCenter("Bar", new Vector3(8f, 1.2f, -4f)));
            var vip = FindCenter("VIPSofa", FindCenter("VIP", new Vector3(0f, 9f, -6f)));
            Debug.Log($"[DmClubShot] anchors stage={stage} dj={dj} screen={screen} bar={bar} vip={vip}");

            var c = bounds.center;
            var views = new List<(string name, Vector3 pos, Vector3 target, float fov)>
            {
                // 室内入口侧高位总览（视平略俯，带舞池纵深）
                ("01_interior_overview",
                    new Vector3(0f, 7.5f, bounds.max.z - 2f),
                    new Vector3(stage.x, 2.5f, stage.z - 2f),
                    58f),

                // 主舞台正面
                ("02_main_stage_front",
                    new Vector3(stage.x, 3f, stage.z + 13f),
                    new Vector3(stage.x, 3.2f, stage.z - 2f),
                    48f),

                // DJ台 + 大屏
                ("03_dj_and_screen",
                    new Vector3(dj.x, 3.5f, dj.z + 11f),
                    new Vector3(screen.x, screen.y * 0.55f, screen.z),
                    52f),

                // 吧台（对准台面）
                ("04_bar_side",
                    bar + new Vector3(5.5f, 2.8f, 6.5f),
                    bar + new Vector3(0f, 0.6f, 0f),
                    46f),

                // 空中包厢（带地面参照，避免下半幅纯黑）
                ("05_vip_look_up",
                    new Vector3(vip.x + 2f, 3.2f, vip.z + 12f),
                    new Vector3(vip.x, vip.y - 1f, vip.z),
                    50f),

                // 舞池斜侧全景（含舞台+吧台关系）
                ("06_floor_wide",
                    new Vector3(bounds.min.x + 8f, 4.5f, bounds.max.z - 6f),
                    new Vector3(stage.x, 2.5f, stage.z - 2f),
                    50f),
            };

            var camGo = new GameObject("__DmClubShotCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.useOcclusionCulling = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = new Color(0.01f, 0.01f, 0.03f);

                foreach (var v in views)
                {
                    var dir = v.target - v.pos;
                    if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
                    cam.transform.SetPositionAndRotation(v.pos, Quaternion.LookRotation(dir));
                    cam.fieldOfView = v.fov;

                    var path = Path.Combine(OutDir, v.name + ".png");
                    if (RenderToFile(cam, path))
                        Debug.Log($"[DmClubShot] saved {path} pos={v.pos} target={v.target}");
                    else
                        Debug.LogError($"[DmClubShot] render failed: {v.name}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
                RestoreMarkers();
            }

            Debug.Log($"[DmClubShot] done → {OutDir}");
        }
        catch (Exception e)
        {
            Debug.LogError("[DmClubShot] failed: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }

    private static readonly List<(GameObject go, bool active)> s_hidden = new();

    private static int HideMarkers()
    {
        s_hidden.Clear();
        var n = 0;

        // 1) 先整棵隐藏 InteractiveUI 节点
        foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>())
        {
            if (t.name.IndexOf("InteractiveUI", StringComparison.OrdinalIgnoreCase) < 0) continue;
            // 向上找到名字含 InteractiveUI 的最高层（避免只藏一个子节点残留）
            var hide = t;
            while (hide.parent != null && hide.parent.name.IndexOf("InteractiveUI", StringComparison.OrdinalIgnoreCase) >= 0)
                hide = hide.parent;
            var go = hide.gameObject;
            if (!go.activeSelf) continue;
            s_hidden.Add((go, true));
            go.SetActive(false);
            n++;
        }

        // 2) 再藏 Sprite / Feedback / Spot 点位
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            var go = r.gameObject;
            if (!go.activeInHierarchy) continue;
            var name = go.name;
            var isMarker =
                r is SpriteRenderer
                || name.StartsWith("Spot_")
                || name.IndexOf("Feedback", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("BulletPoint", StringComparison.OrdinalIgnoreCase) >= 0
                || go.GetComponentInParent<Canvas>() != null;
            if (!isMarker) continue;
            if (!go.activeSelf) continue;
            s_hidden.Add((go, true));
            go.SetActive(false);
            n++;
        }

        return n;
    }

    private static void RestoreMarkers()
    {
        foreach (var (go, _) in s_hidden)
            if (go != null) go.SetActive(true);
        s_hidden.Clear();
    }

    /// <summary>只统计室内合理范围内的 Renderer，排除水面/天空/远景城市等超大或过远物体</summary>
    private static Bounds CalculateClubBounds()
    {
        var has = false;
        var b = new Bounds();
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.name.StartsWith("__")) continue;
            if (r is SpriteRenderer) continue;

            var rb = r.bounds;
            var size = rb.size;
            // 超大平面/穹顶
            if (size.x > 80f || size.z > 80f || size.y > 60f) continue;
            // 离俱乐部核心区过远（舞台≈原点，DJ≈z-14）
            var center = rb.center;
            if (Mathf.Abs(center.x) > 55f) continue;
            if (center.z > 45f || center.z < -70f) continue;
            if (center.y > 45f || center.y < -8f) continue;

            if (!has) { b = rb; has = true; }
            else b.Encapsulate(rb);
        }

        if (!has)
        {
            Debug.LogWarning("[DmClubShot] no interior renderers, fallback");
            return new Bounds(new Vector3(0f, 5f, -5f), new Vector3(40f, 20f, 40f));
        }

        return b;
    }

    private static Vector3 FindCenter(string nameContains, Vector3 fallback)
    {
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            if (r.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                return r.bounds.center;
        }

        return fallback;
    }

    private static void DiagnoseMaterials()
    {
        var sb = new StringBuilder();
        var errorCount = 0;
        var pinkish = 0;
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            foreach (var mat in r.sharedMaterials)
            {
                if (mat == null) { errorCount++; continue; }
                var sh = mat.shader;
                if (sh == null || sh.name.Contains("InternalError") || sh.name == "Hidden/InternalErrorShader")
                {
                    errorCount++;
                    if (sb.Length < 800) sb.Append($" ERR:{r.name}/{mat.name}:{(sh == null ? "null" : sh.name)}");
                }
            }
        }

        Debug.Log($"[DmClubShot] material diagnostics: errorShaderRefs={errorCount}{sb}");
    }

    private static bool RenderToFile(Camera cam, string path) => RenderToFile(cam, path, Width, Height);

    private static bool RenderToFile(Camera cam, string path, int w, int h)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        var prev = cam.targetTexture;
        var prevActive = RenderTexture.active;
        try
        {
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return true;
        }
        finally
        {
            cam.targetTexture = prev;
            RenderTexture.active = prevActive;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }

    // ══════════════════════════════════════════════════════
    //  分镜首尾帧（竖屏 9:16）— 方案A / 方案B
    // ══════════════════════════════════════════════════════

    private readonly struct KeyShot
    {
        public readonly string Id;
        public readonly Vector3 P0, T0, P1, T1;
        public readonly float Fov;
        public readonly string Motion; // 文字说明，写进日志方便对照配置

        public KeyShot(string id, Vector3 p0, Vector3 t0, Vector3 p1, Vector3 t1, float fov, string motion)
        {
            Id = id; P0 = p0; T0 = t0; P1 = p1; T1 = t1; Fov = fov; Motion = motion;
        }
    }

    public static void CaptureKeyframes()
    {
        try
        {
            Directory.CreateDirectory(OutKeyDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            HideMarkers();

            var stage = FindCenter("Stage", new Vector3(0f, 1.5f, -8f));
            var dj = FindCenter("Dj", new Vector3(0f, 2f, -13.9f));
            var screen = FindCenter("BigSC", new Vector3(0f, 13f, -14f));
            var bar = FindCenter("BarCounter", FindCenter("Bar", new Vector3(8f, 1.2f, 14f)));
            var vip = FindCenter("VIPSofa", FindCenter("VIP", new Vector3(0f, 9f, -6f)));
            // 舞台地面参考点（锚点 bounds center 偏高，地面取 y≈1）
            var stageFloor = new Vector3(stage.x, 1.2f, stage.z);
            // 注视点压到台面高度，避免竖屏下大量黑顶
            var stageLook = new Vector3(stage.x, 2.2f, stage.z);
            Debug.Log($"[DmClubKey] anchors stage={stage} dj={dj} screen={screen} bar={bar} vip={vip}");

            var shots = BuildShots(stage, stageFloor, stageLook, dj, screen, bar, vip);

            var camGo = new GameObject("__DmClubKeyCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.useOcclusionCulling = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = new Color(0.01f, 0.01f, 0.03f);

                foreach (var s in shots)
                {
                    RenderPose(cam, Path.Combine(OutKeyDir, $"{s.Id}_start.png"), s.P0, s.T0, s.Fov);
                    RenderPose(cam, Path.Combine(OutKeyDir, $"{s.Id}_end.png"), s.P1, s.T1, s.Fov);
                    Debug.Log($"[DmClubKey] {s.Id} | {s.Motion} | start=({Fmt(s.P0)})->({Fmt(s.T0)}) end=({Fmt(s.P1)})->({Fmt(s.T1)}) fov={s.Fov}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
                RestoreMarkers();
            }

            Debug.Log($"[DmClubKey] done {shots.Count * 2} frames → {OutKeyDir}");
        }
        catch (Exception e)
        {
            Debug.LogError("[DmClubKey] failed: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }

    private static string Fmt(Vector3 v) => $"{v.x:F2},{v.y:F2},{v.z:F2}";

    private static void RenderPose(Camera cam, string path, Vector3 pos, Vector3 target, float fov)
    {
        var dir = target - pos;
        if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir));
        cam.fieldOfView = fov;
        if (!RenderToFile(cam, path, KeyW, KeyH))
            Debug.LogError($"[DmClubKey] render failed: {path}");
    }

    private static List<KeyShot> BuildShots(
        Vector3 stage, Vector3 stageFloor, Vector3 stageLook, Vector3 dj, Vector3 screen, Vector3 bar, Vector3 vip)
    {
        var shots = new List<KeyShot>();

        // ── 通用推拉辅助 ──
        Vector3 Dolly(Vector3 p, Vector3 t, float dist)
        {
            var d = (t - p).normalized;
            // 只在水平面推进，避免俯仰把相机推到地下
            d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) d = Vector3.forward;
            return p + d.normalized * dist;
        }

        Vector3 Orbit(Vector3 p, Vector3 center, float deg)
        {
            var rad = deg * Mathf.Deg2Rad;
            var o = p - center;
            var x = o.x * Mathf.Cos(rad) - o.z * Mathf.Sin(rad);
            var z = o.x * Mathf.Sin(rad) + o.z * Mathf.Cos(rad);
            return center + new Vector3(x, o.y, z);
        }

        // ═══ 方案A · 电视转播全景巡礼 ═══

        // A01 定场·高位俯瞰缓摇 Tilt 15°
        {
            var p = new Vector3(0f, 12f, 18f);
            shots.Add(new KeyShot("A01",
                p, new Vector3(0f, 9f, 0f),
                p, new Vector3(stageLook.x, 2f, stageLook.z + 2f),
                40f, "Tilt down 15° | f_Place=Overview"));
        }

        // A02 中轴推进 DollyIn 6m
        {
            var t = stageLook;
            var p0 = new Vector3(0f, 3.2f, 18f);
            shots.Add(new KeyShot("A02",
                p0, t,
                Dolly(p0, t, 6f), t,
                40f, "DollyIn 6m | f_Place=Stage"));
        }

        // A03 主舞台正面缓推 DollyIn 3m
        {
            var t = stageLook;
            var p0 = new Vector3(stage.x, 3f, stage.z + 14f);
            shots.Add(new KeyShot("A03",
                p0, t,
                Dolly(p0, t, 3f), t,
                40f, "DollyIn 3m | f_Place=Stage"));
        }

        // A04 主舞台水平环绕 Orbit 120°
        {
            var center = new Vector3(stageFloor.x, 0f, stageFloor.z);
            var p0 = center + new Vector3(0f, 3.2f, 14f);
            var t = stageLook;
            shots.Add(new KeyShot("A04",
                p0, t,
                Orbit(p0, center, 120f), t,
                40f, "OrbitHorizontal 120° | f_Place=Stage"));
        }

        // A05 台缘细节升降 Pedestal 1.5m + Tilt 10°
        {
            var p0 = stageFloor + new Vector3(3f, 1.5f, 8f);
            var p1 = p0 + Vector3.up * 1.5f;
            shots.Add(new KeyShot("A05",
                p0, stageLook,
                p1, new Vector3(stageLook.x, 5.5f, stageLook.z - 2f),
                40f, "Sync: Pedestal 1.5m + Tilt 10° | f_Place=Stage"));
        }

        // A06 DJ台中景推近 DollyIn 4m
        {
            var t = new Vector3(dj.x, 2f, dj.z);
            var p0 = new Vector3(dj.x, 3.2f, dj.z + 12f);
            shots.Add(new KeyShot("A06",
                p0, t,
                Dolly(p0, t, 4f), t,
                40f, "DollyIn 4m | f_Place=DjTable"));
        }

        // A07 仰摇揭示巨屏 Tilt 25° + Pedestal 1m
        {
            var p0 = new Vector3(dj.x, 3.2f, dj.z + 11f);
            var p1 = p0 + Vector3.up * 1f;
            shots.Add(new KeyShot("A07",
                p0, new Vector3(dj.x, 2f, dj.z),
                p1, new Vector3(screen.x, screen.y - 2f, screen.z),
                40f, "Sync: Tilt 25° + Pedestal 1m | f_Place=DjTable"));
        }

        // A08 横移扫过双侧小舞台 Truck 8m + Pan 20°
        {
            var p0 = new Vector3(-13f, 3.5f, 12f);
            var p1 = p0 + Vector3.right * 8f;
            shots.Add(new KeyShot("A08",
                p0, new Vector3(-5f, 2f, 0f),
                p1, new Vector3(3f, 2f, -2f),
                40f, "Sync: Truck 8m + Pan 20° | f_Place=DanceFloor"));
        }

        // A09 吧台推近 DollyIn 3.5m
        {
            var t = new Vector3(bar.x, 1.2f, bar.z);
            var p0 = bar + new Vector3(5.5f, 2.4f, 6.5f);
            shots.Add(new KeyShot("A09",
                p0, t,
                Dolly(p0, t, 3.5f), t,
                40f, "DollyIn 3.5m | f_Place=Bar"));
        }

        // A10 仰升揭示天幕王座 Pedestal 3m + Tilt 20°
        {
            var p0 = new Vector3(vip.x + 3f, 2.5f, vip.z + 13f);
            var p1 = p0 + Vector3.up * 3f;
            shots.Add(new KeyShot("A10",
                p0, new Vector3(vip.x, vip.y - 5f, vip.z),
                p1, new Vector3(vip.x, vip.y + 0.5f, vip.z),
                40f, "Sync: Pedestal 3m + Tilt 20° | f_Place=AirVip"));
        }

        // A11 收束拉远 DollyOut 8m
        {
            var t = stageLook;
            var p0 = new Vector3(stage.x, 3f, stage.z + 13f);
            var p1 = new Vector3(stage.x, 5f, stage.z + 21f);
            shots.Add(new KeyShot("A11",
                p0, t,
                p1, t,
                40f, "DollyOut 8m | f_Place=Overview"));
        }

        // ═══ 方案B · 电影揭示巡礼 ═══

        // B01 星光细节揭示 DollyOut 5m + Tilt -10°
        {
            var t0 = new Vector3(stageLook.x, 6f, stageLook.z - 1f);
            var t1 = stageLook;
            var p0 = new Vector3(stage.x, 4f, stage.z + 6f);
            var p1 = new Vector3(stage.x, 3.2f, stage.z + 11f);
            shots.Add(new KeyShot("B01",
                p0, t0,
                p1, t1,
                40f, "Sync: DollyOut 5m + Tilt -10° | f_Place=Stage"));
        }

        // B02 主舞台全景环绕 Orbit 180°
        {
            var center = new Vector3(stageFloor.x, 0f, stageFloor.z);
            var p0 = center + new Vector3(0f, 3.4f, 15f);
            var t = stageLook;
            shots.Add(new KeyShot("B02",
                p0, t,
                Orbit(p0, center, 180f), t,
                40f, "OrbitHorizontal 180° | f_Place=Stage"));
        }

        // B03 主舞台升降俯瞰 Pedestal 2.5m + Tilt -15°
        {
            var p0 = stageFloor + new Vector3(5f, 2f, 9f);
            var p1 = p0 + Vector3.up * 2.5f;
            shots.Add(new KeyShot("B03",
                p0, stageLook,
                p1, new Vector3(stageLook.x, 1f, stageLook.z - 1f),
                40f, "Sync: Pedestal 2.5m + Tilt -15° | f_Place=Stage"));
        }

        // B04 DJ推近+上摇 DollyIn 3.5m + Tilt 20°
        {
            var p0 = new Vector3(dj.x, 3.2f, dj.z + 12f);
            var p1 = Dolly(p0, dj, 3.5f);
            shots.Add(new KeyShot("B04",
                p0, new Vector3(dj.x, 2f, dj.z),
                p1, new Vector3(screen.x, screen.y - 1.5f, screen.z),
                40f, "Sync: DollyIn 3.5m + Tilt 20° | f_Place=DjTable"));
        }

        // B05 横移小舞台→吧台 Truck 10m + Pan 15°
        {
            var p0 = new Vector3(-12f, 3.2f, 8f);
            var p1 = p0 + Vector3.right * 10f;
            shots.Add(new KeyShot("B05",
                p0, new Vector3(-7f, 2f, -2f),
                p1, new Vector3(bar.x, 1.5f, bar.z),
                40f, "Sync: Truck 10m + Pan 15° | f_Place=DanceFloor"));
        }

        // B06 仰角揭示天幕王座 DollyIn 2m + Tilt 25°
        {
            var p0 = new Vector3(vip.x + 2f, 2.8f, vip.z + 14f);
            var p1 = Dolly(p0, vip, 2f);
            shots.Add(new KeyShot("B06",
                p0, new Vector3(vip.x, vip.y - 6f, vip.z),
                p1, new Vector3(vip.x, vip.y + 0.5f, vip.z),
                40f, "Sync: DollyIn 2m + Tilt 25° | f_Place=AirVip"));
        }

        // B07 全场水平扫视 Pan 90°
        {
            var p = new Vector3(0f, 8f, 15f);
            shots.Add(new KeyShot("B07",
                p, new Vector3(-14f, 2f, 4f),
                p, new Vector3(12f, 2.5f, -8f),
                40f, "Pan 90° | f_Place=Overview"));
        }

        // B08 高位收束拉远 DollyOut 7m + Tilt 5°
        {
            var t = stageLook;
            var p0 = new Vector3(stage.x, 3.5f, stage.z + 13f);
            var p1 = new Vector3(stage.x, 5.5f, stage.z + 20f);
            shots.Add(new KeyShot("B08",
                p0, t,
                p1, new Vector3(t.x, t.y + 1.5f, t.z),
                40f, "Sync: DollyOut 7m + Tilt 5° | f_Place=Overview"));
        }

        return shots;
    }
}
