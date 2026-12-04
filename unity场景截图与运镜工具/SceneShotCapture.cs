using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SceneShotTools
{
    /// <summary>
    /// 截图：
    ///   CaptureViews     → 每个静态机位一张全景图（默认 16:9）
    ///   CaptureKeyframes → 每个运镜镜头的起点/终点各一张（默认 9:16 竖屏），用作分镜首尾帧
    /// </summary>
    public static class SceneShotCapture
    {
        public const string ViewsSubDir = "全景";
        public const string KeyframesSubDir = "分镜首尾帧";

        public static int CaptureViews(SceneShotConfig c)
        {
            var dir = c.ResolveOutputDir(ViewsSubDir);
            Directory.CreateDirectory(dir);
            var n = 0;
            Run(c, cam =>
            {
                foreach (var v in c.views)
                {
                    var path = Path.Combine(dir, v.id + ".png");
                    if (Render(cam, v.position, v.lookAt, v.fov, c.viewWidth, c.viewHeight, path)) n++;
                }
            });
            Debug.Log($"[SceneShot] 全景 {n}/{c.views.Count} 张 → {dir}");
            return n;
        }

        public static int CaptureKeyframes(SceneShotConfig c)
        {
            var dir = c.ResolveOutputDir(KeyframesSubDir);
            Directory.CreateDirectory(dir);
            var n = 0;
            Run(c, cam =>
            {
                foreach (var s in c.shots)
                {
                    if (s.waypoints == null || s.waypoints.Count == 0)
                    {
                        Debug.LogWarning($"[SceneShot] {s.id} 没有路径点，跳过");
                        continue;
                    }
                    var p0 = s.waypoints[0];
                    var p1 = s.waypoints[s.waypoints.Count - 1];
                    if (Render(cam, p0, s.lookAtStart, s.fov, c.keyWidth, c.keyHeight, Path.Combine(dir, s.id + "_start.png"))) n++;
                    if (Render(cam, p1, s.lookAtEnd, s.fov, c.keyWidth, c.keyHeight, Path.Combine(dir, s.id + "_end.png"))) n++;
                    Debug.Log($"[SceneShot] {s.id} {s.note} | start={Fmt(p0)}→{Fmt(s.lookAtStart)} end={Fmt(p1)}→{Fmt(s.lookAtEnd)} fov={s.fov}");
                }
            });
            Debug.Log($"[SceneShot] 首尾帧 {n} 张 → {dir}");
            return n;
        }

        // ───────────────────────── 内部 ─────────────────────────

        public static void OpenSceneIfNeeded(SceneShotConfig c)
        {
            if (string.IsNullOrEmpty(c.scenePath)) return;
            if (EditorSceneManager.GetActiveScene().path == c.scenePath) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("已取消：当前场景未保存");
            EditorSceneManager.OpenScene(c.scenePath, OpenSceneMode.Single);
        }

        private static void Run(SceneShotConfig c, Action<Camera> body)
        {
            OpenSceneIfNeeded(c);
            var hidden = HideMarkers(c);
            var go = new GameObject("__SceneShotCam") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.useOcclusionCulling = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = Color.black;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 5000f;
                body(cam);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                foreach (var h in hidden)
                    if (h != null) h.SetActive(true);
            }
        }

        /// <summary>按配置隐藏标记物，返回被隐藏的对象（截完恢复）</summary>
        private static List<GameObject> HideMarkers(SceneShotConfig c)
        {
            var hidden = new List<GameObject>();

            void Hide(GameObject go)
            {
                if (go == null || !go.activeInHierarchy) return;
                go.SetActive(false);
                hidden.Add(go);
            }

            var keys = c.hideNameContains ?? new List<string>();
            if (keys.Count > 0)
            {
                foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>())
                {
                    foreach (var k in keys)
                    {
                        if (string.IsNullOrWhiteSpace(k)) continue;
                        if (t.name.IndexOf(k.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                        Hide(t.gameObject);
                        break;
                    }
                }
            }

            if (c.hideSpriteRenderers)
                foreach (var r in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
                    Hide(r.gameObject);

            if (c.hideCanvas)
                foreach (var cv in UnityEngine.Object.FindObjectsOfType<Canvas>())
                    if (cv.isRootCanvas && cv.renderMode == RenderMode.WorldSpace)
                        Hide(cv.gameObject);

            Debug.Log($"[SceneShot] 隐藏标记物 {hidden.Count} 个");
            return hidden;
        }

        private static bool Render(Camera cam, Vector3 pos, Vector3 target, float fov, int w, int h, string path)
        {
            var dir = target - pos;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir));
            cam.fieldOfView = fov;

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var prevActive = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneShot] 渲染失败 {path}: {e.Message}");
                return false;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prevActive;
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static string Fmt(Vector3 v) => $"({v.x:F2},{v.y:F2},{v.z:F2})";
    }
}
