using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SceneShotTools
{
    /// <summary>静态机位：一张全景参考图</summary>
    [Serializable]
    public class StaticView
    {
        public string id = "View01";
        public Vector3 position;
        public Vector3 lookAt;
        public float fov = 50f;
    }

    /// <summary>运镜镜头：样条路径 + 注视点起止。首尾帧截图也用它（起点/终点）</summary>
    [Serializable]
    public class MoveShot
    {
        public string id = "S01";
        public string note = "";
        public List<Vector3> waypoints = new List<Vector3>();
        public Vector3 lookAtStart;
        public Vector3 lookAtEnd;
        public float duration = 10f;
        public float fov = 40f;
    }

    /// <summary>
    /// 一个场景一份配置（JSON），不同场景各存一份即可复用同一套工具。
    /// </summary>
    [Serializable]
    public class SceneShotConfig
    {
        [Tooltip("场景路径，留空 = 使用当前打开的场景")]
        public string scenePath = "";

        [Tooltip("截图输出目录：相对路径基于工程根目录（Assets 的上一级），也可以写绝对路径")]
        public string outputDir = "SceneShots";

        public int viewWidth = 1920;
        public int viewHeight = 1080;
        public int keyWidth = 1080;
        public int keyHeight = 1920;

        [Tooltip("运镜预制体与 Timeline 的输出目录，必须在 Assets/ 下")]
        public string prefabDir = "Assets/SceneShots/FreeCam";
        public string prefabPrefix = "FreeCam_";

        [Tooltip("截图时隐藏所有 SpriteRenderer（常见于点位/图标标记）")]
        public bool hideSpriteRenderers = true;

        [Tooltip("截图时隐藏所有世界空间 Canvas")]
        public bool hideCanvas = true;

        [Tooltip("截图时隐藏名字包含这些关键字的物体（不区分大小写）")]
        public List<string> hideNameContains = new List<string>();

        public List<StaticView> views = new List<StaticView>();
        public List<MoveShot> shots = new List<MoveShot>();

        public static SceneShotConfig Load(string path)
        {
            var cfg = JsonUtility.FromJson<SceneShotConfig>(File.ReadAllText(path));
            if (cfg == null) throw new InvalidDataException("配置解析失败: " + path);
            cfg.hideNameContains ??= new List<string>();
            cfg.views ??= new List<StaticView>();
            cfg.shots ??= new List<MoveShot>();
            return cfg;
        }

        public void Save(string path)
        {
            var full = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, JsonUtility.ToJson(this, true));
        }

        public string ResolveOutputDir(string sub)
        {
            var root = Path.IsPathRooted(outputDir)
                ? outputDir
                : Path.Combine(Directory.GetParent(Application.dataPath).FullName, outputDir);
            return string.IsNullOrEmpty(sub) ? root : Path.Combine(root, sub);
        }
    }
}
