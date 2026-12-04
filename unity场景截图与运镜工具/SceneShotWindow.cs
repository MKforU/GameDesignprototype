using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SceneShotTools
{
    /// <summary>
    /// 场景截图与运镜工具主窗口：Tools → 场景截图与运镜
    /// 在 Scene 视图里摆好视角 → 一键记成机位 / 镜头起点终点 → 截图 / 生成运镜预制体
    /// </summary>
    public class SceneShotWindow : EditorWindow
    {
        private const string PrefKey = "SceneShotTools.ConfigPath";

        private string _path;
        private SceneShotConfig _cfg;
        private Vector2 _scroll;
        private int _openShot = -1;
        private bool _showSettings = true;

        [MenuItem("Tools/场景截图与运镜")]
        private static void Open() => GetWindow<SceneShotWindow>("场景截图与运镜");

        private void OnEnable()
        {
            _path = EditorPrefs.GetString(PrefKey, "");
            TryLoad();
        }

        private void TryLoad()
        {
            _cfg = null;
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) return;
            try { _cfg = SceneShotConfig.Load(_path); }
            catch (Exception e) { Debug.LogError("[SceneShot] 读取配置失败: " + e.Message); }
        }

        private void Save()
        {
            if (_cfg != null && !string.IsNullOrEmpty(_path)) _cfg.Save(_path);
        }

        private void OnGUI()
        {
            DrawConfigBar();
            if (_cfg == null)
            {
                EditorGUILayout.HelpBox("先「新建」一份配置（一个场景一份 JSON），或「打开」已有配置。", MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUI.BeginChangeCheck();
            DrawSettings();
            EditorGUILayout.Space(6);
            DrawViews();
            EditorGUILayout.Space(6);
            DrawShots();
            if (EditorGUI.EndChangeCheck()) Save();
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(4);
            DrawActions();
        }

        // ───────────────────────── 配置文件 ─────────────────────────

        private void DrawConfigBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("配置", string.IsNullOrEmpty(_path) ? "（未选择）" : _path);
                if (GUILayout.Button("打开", GUILayout.Width(50)))
                {
                    var p = EditorUtility.OpenFilePanel("打开截图配置", ProjectRoot(), "json");
                    if (!string.IsNullOrEmpty(p)) SetPath(p);
                }
                if (GUILayout.Button("新建", GUILayout.Width(50)))
                {
                    var scene = EditorSceneManager.GetActiveScene();
                    var name = string.IsNullOrEmpty(scene.name) ? "SceneShot" : scene.name;
                    var p = EditorUtility.SaveFilePanel("新建截图配置", ProjectRoot(), name + "_截图配置", "json");
                    if (!string.IsNullOrEmpty(p))
                    {
                        new SceneShotConfig
                        {
                            scenePath = scene.path,
                            outputDir = "SceneShots/" + name,
                            prefabDir = "Assets/SceneShots/" + name,
                        }.Save(p);
                        SetPath(p);
                    }
                }
            }
        }

        private void SetPath(string p)
        {
            _path = p;
            EditorPrefs.SetString(PrefKey, p);
            TryLoad();
        }

        // ───────────────────────── 基础设置 ─────────────────────────

        private void DrawSettings()
        {
            _showSettings = EditorGUILayout.Foldout(_showSettings, "基础设置", true);
            if (!_showSettings) return;
            EditorGUI.indentLevel++;

            using (new EditorGUILayout.HorizontalScope())
            {
                _cfg.scenePath = EditorGUILayout.TextField(new GUIContent("场景", "留空 = 用当前打开的场景"), _cfg.scenePath);
                if (GUILayout.Button("用当前场景", GUILayout.Width(80)))
                    _cfg.scenePath = EditorSceneManager.GetActiveScene().path;
            }
            _cfg.outputDir = EditorGUILayout.TextField(new GUIContent("截图输出目录", "相对工程根目录，或绝对路径"), _cfg.outputDir);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("全景分辨率");
                _cfg.viewWidth = EditorGUILayout.IntField(_cfg.viewWidth);
                _cfg.viewHeight = EditorGUILayout.IntField(_cfg.viewHeight);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("首尾帧分辨率");
                _cfg.keyWidth = EditorGUILayout.IntField(_cfg.keyWidth);
                _cfg.keyHeight = EditorGUILayout.IntField(_cfg.keyHeight);
            }
            _cfg.prefabDir = EditorGUILayout.TextField(new GUIContent("运镜输出目录", "必须在 Assets/ 下"), _cfg.prefabDir);
            _cfg.prefabPrefix = EditorGUILayout.TextField("运镜预制体前缀", _cfg.prefabPrefix);
            _cfg.hideSpriteRenderers = EditorGUILayout.Toggle("截图隐藏 Sprite", _cfg.hideSpriteRenderers);
            _cfg.hideCanvas = EditorGUILayout.Toggle("截图隐藏世界 Canvas", _cfg.hideCanvas);

            var keys = string.Join(",", _cfg.hideNameContains);
            var newKeys = EditorGUILayout.TextField(new GUIContent("隐藏名字含", "逗号分隔，不区分大小写"), keys);
            if (newKeys != keys)
                _cfg.hideNameContains = newKeys.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

            EditorGUI.indentLevel--;
        }

        // ───────────────────────── 全景机位 ─────────────────────────

        private void DrawViews()
        {
            EditorGUILayout.LabelField($"全景机位（{_cfg.views.Count}）", EditorStyles.boldLabel);
            for (var i = 0; i < _cfg.views.Count; i++)
            {
                var v = _cfg.views[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    v.id = EditorGUILayout.TextField(v.id, GUILayout.MinWidth(80));
                    EditorGUILayout.LabelField("FOV", GUILayout.Width(28));
                    v.fov = EditorGUILayout.FloatField(v.fov, GUILayout.Width(40));
                    if (GUILayout.Button("预览", GUILayout.Width(40))) PreviewPose(v.position, v.lookAt, v.fov);
                    if (GUILayout.Button("取当前视角", GUILayout.Width(72)) && TryGetPose(out var p, out var l, out var f))
                    { v.position = p; v.lookAt = l; v.fov = f; GUI.changed = true; }
                    if (GUILayout.Button("×", GUILayout.Width(22))) { _cfg.views.RemoveAt(i); Save(); GUIUtility.ExitGUI(); }
                }
            }
            if (GUILayout.Button("+ 用当前 Scene 视角新增机位") && TryGetPose(out var pos, out var look, out var fov))
            {
                _cfg.views.Add(new StaticView { id = $"View{_cfg.views.Count + 1:00}", position = pos, lookAt = look, fov = fov });
                GUI.changed = true;
            }
        }

        // ───────────────────────── 运镜镜头 ─────────────────────────

        private void DrawShots()
        {
            EditorGUILayout.LabelField($"运镜镜头（{_cfg.shots.Count}，总长 {_cfg.shots.Sum(s => s.duration):0.#}s）", EditorStyles.boldLabel);
            for (var i = 0; i < _cfg.shots.Count; i++)
            {
                var s = _cfg.shots[i];
                var open = _openShot == i;
                var title = $"{s.id}  {s.duration:0.#}s  FOV {s.fov:0}  路径点 {s.waypoints.Count}  {s.note}";
                var nowOpen = EditorGUILayout.Foldout(open, title, true);
                if (nowOpen != open) _openShot = nowOpen ? i : -1;
                if (!nowOpen) continue;

                EditorGUI.indentLevel++;
                s.id = EditorGUILayout.TextField("编号", s.id);
                s.note = EditorGUILayout.TextField("说明", s.note);
                s.duration = EditorGUILayout.FloatField("时长(秒)", s.duration);
                s.fov = EditorGUILayout.FloatField("FOV", s.fov);
                s.lookAtStart = EditorGUILayout.Vector3Field("注视点·起", s.lookAtStart);
                s.lookAtEnd = EditorGUILayout.Vector3Field("注视点·止", s.lookAtEnd);
                for (var w = 0; w < s.waypoints.Count; w++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        s.waypoints[w] = EditorGUILayout.Vector3Field($"路径点 {w + 1}", s.waypoints[w]);
                        if (GUILayout.Button("×", GUILayout.Width(22))) { s.waypoints.RemoveAt(w); Save(); GUIUtility.ExitGUI(); }
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("设为起点") && TryGetPose(out var p, out var l, out var f))
                    {
                        if (s.waypoints.Count == 0) s.waypoints.Add(p); else s.waypoints[0] = p;
                        s.lookAtStart = l; s.fov = f; GUI.changed = true;
                    }
                    if (GUILayout.Button("追加路径点") && TryGetPose(out p, out _, out _))
                    { s.waypoints.Add(p); GUI.changed = true; }
                    if (GUILayout.Button("设为终点") && TryGetPose(out p, out l, out _))
                    {
                        if (s.waypoints.Count < 2) s.waypoints.Add(p); else s.waypoints[s.waypoints.Count - 1] = p;
                        s.lookAtEnd = l; GUI.changed = true;
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("预览起点") && s.waypoints.Count > 0) PreviewPose(s.waypoints[0], s.lookAtStart, s.fov);
                    if (GUILayout.Button("预览终点") && s.waypoints.Count > 0) PreviewPose(s.waypoints[s.waypoints.Count - 1], s.lookAtEnd, s.fov);
                    if (GUILayout.Button("只生成这一镜")) RunSafe(() => SceneShotTimelineBuilder.Build(_cfg, s));
                    if (GUILayout.Button("删除镜头")) { _cfg.shots.RemoveAt(i); _openShot = -1; Save(); GUIUtility.ExitGUI(); }
                }
                EditorGUI.indentLevel--;
            }

            if (GUILayout.Button("+ 新增镜头（当前 Scene 视角作为起点）") && TryGetPose(out var pos, out var look, out var fov))
            {
                _cfg.shots.Add(new MoveShot
                {
                    id = $"S{_cfg.shots.Count + 1:00}",
                    waypoints = { pos },
                    lookAtStart = look,
                    lookAtEnd = look,
                    fov = fov,
                });
                _openShot = _cfg.shots.Count - 1;
                GUI.changed = true;
            }
        }

        // ───────────────────────── 执行 ─────────────────────────

        private void DrawActions()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("截全景", GUILayout.Height(28))) RunSafe(() => SceneShotCapture.CaptureViews(_cfg));
                if (GUILayout.Button("截分镜首尾帧", GUILayout.Height(28))) RunSafe(() => SceneShotCapture.CaptureKeyframes(_cfg));
                if (GUILayout.Button("生成运镜轨道", GUILayout.Height(28))) RunSafe(() => SceneShotTimelineBuilder.Build(_cfg));
                if (GUILayout.Button("打开输出目录", GUILayout.Height(28)))
                {
                    var dir = _cfg.ResolveOutputDir("");
                    Directory.CreateDirectory(dir);
                    EditorUtility.RevealInFinder(dir);
                }
            }
        }

        private void RunSafe(Action a)
        {
            Save();
            try { a(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogError("[SceneShot] " + e); EditorUtility.DisplayDialog("出错了", e.Message, "好"); }
            GUIUtility.ExitGUI();
        }

        // ───────────────────────── Scene 视图 ─────────────────────────

        private static bool TryGetPose(out Vector3 pos, out Vector3 look, out float fov)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null || sv.camera == null)
            {
                pos = look = default; fov = 0;
                EditorUtility.DisplayDialog("提示", "请先打开一个 Scene 视图，摆好想要的视角。", "好");
                return false;
            }
            pos = sv.camera.transform.position;
            look = sv.pivot; // Scene 视图始终看向 pivot
            fov = sv.camera.fieldOfView;
            return true;
        }

        private static void PreviewPose(Vector3 pos, Vector3 look, float fov)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            var dir = look - pos;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            var go = new GameObject("__SceneShotPreview") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir));
                sv.cameraSettings.fieldOfView = fov;
                sv.AlignViewToObject(go.transform);
                sv.Repaint();
            }
            finally
            {
                DestroyImmediate(go);
            }
        }

        private static string ProjectRoot() => Directory.GetParent(Application.dataPath).FullName;
    }

    /// <summary>
    /// 命令行批处理入口：
    /// Unity.exe -batchmode -quit -projectPath &lt;工程&gt; -executeMethod SceneShotTools.SceneShotBatch.CaptureViews -shotConfig &lt;配置.json&gt;
    /// </summary>
    public static class SceneShotBatch
    {
        public static void CaptureViews() => Run(c => SceneShotCapture.CaptureViews(c));
        public static void CaptureKeyframes() => Run(c => SceneShotCapture.CaptureKeyframes(c));
        public static void BuildShots() => Run(c => SceneShotTimelineBuilder.Build(c));

        private static void Run(Action<SceneShotConfig> action)
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-shotConfig");
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("缺少参数 -shotConfig <配置.json>");
                action(SceneShotConfig.Load(args[i + 1]));
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneShot] " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }
    }
}
