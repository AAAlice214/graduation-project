// File: Assets/_Project/Editor/ProjectBootstrap.cs
// 工程一键初始化：URP(2D Renderer) + PlayerSettings + Tags/Layers。
// 用途：让工程从"能编译"变成"打开即可按 Play"。
// 用法（GUI）：菜单 Tools/BrotatoLike/1. 初始化工程配置
// 用法（CLI）：Unity.exe -batchmode -quit -projectPath <路径> -executeMethod BrotatoLike.EditorTools.ProjectBootstrap.SetupAll -logFile <log>
// 设计总纲 §13：渲染管线与工程设置一次设死，避免"每个人本地配置不同"。
#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BrotatoLike.EditorTools
{
    public static class ProjectBootstrap
    {
        const string SETTINGS_DIR = "Assets/_Project/Settings";
        const string URP_ASSET_PATH = SETTINGS_DIR + "/URP_2D_Asset.asset";
        const string RENDERER_PATH = SETTINGS_DIR + "/URP_2D_Renderer.asset";

        [MenuItem("Tools/BrotatoLike/1. 初始化工程配置（URP 2D + Tags）")]
        public static void SetupAll()
        {
            bool ok = true;
            ok &= SafeRun("URP 2D 管线", SetupUrp);
            ok &= SafeRun("PlayerSettings", SetupPlayerSettings);
            ok &= SafeRun("Tags & Layers", SetupTagsAndLayers);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(ok
                ? "[Bootstrap] ✅ 全部完成。可以按 Play 了。"
                : "[Bootstrap] ⚠️ 有步骤失败，见上方具体错误。");
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        static bool SafeRun(string label, Action action)
        {
            try
            {
                action();
                Debug.Log($"[Bootstrap] ✅ {label}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Bootstrap] ❌ {label} 失败: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                return false;
            }
        }

        // ---------- 0. 强制重导 Art 贴图 ----------
        // 用途：AssetPostprocessor 改了导入规则（如新增 textureType=Sprite）后，
        // 已导入的贴图不会自动套用新规则，必须 ForceUpdate 重导一次。
        [MenuItem("Tools/BrotatoLike/0. 强制重导 Art 贴图")]
        public static void ReimportArt()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project/Art" });
            int n = 0;
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path)) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    n++;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Bootstrap] ❌ 重导崩溃于第 {n} 个: {e.Message}");
            }

            AssetDatabase.Refresh();

            // 抽查：确认现在能拿到 Sprite
            int spriteOk = 0;
            string[] sample =
            {
                "Assets/_Project/Art/01_Characters/Knight/knight_m_idle_anim_f0.png",
                "Assets/_Project/Art/02_Enemies/Slime/muddy_anim_f0.png",
                "Assets/_Project/Art/06_Weapons/Knight/weapon_knight_sword.png",
            };
            foreach (var p in sample)
            {
                var s = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                if (s != null) spriteOk++;
                else Debug.LogWarning($"[Bootstrap] 抽查仍是 null: {p}");
            }

            Debug.Log($"[Bootstrap] ✅ 重导完成：{n} 张贴图；抽查 {spriteOk}/{sample.Length} 张已是 Sprite。");
            if (Application.isBatchMode && spriteOk < sample.Length) EditorApplication.Exit(1);
        }

        // ---------- 1. URP 2D ----------
        static void SetupUrp()
        {
            if (!Directory.Exists(SETTINGS_DIR))
                Directory.CreateDirectory(SETTINGS_DIR);

            var existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(URP_ASSET_PATH);
            if (existing != null)
            {
                ApplyPipeline(existing);
                Debug.Log("[Bootstrap] URP Asset 已存在，直接应用。");
                return;
            }

            // 2D Renderer Data
            var rendererData = ScriptableObject.CreateInstance<Renderer2DData>();
            rendererData.name = "URP_2D_Renderer";
            AssetDatabase.CreateAsset(rendererData, RENDERER_PATH);

            // Pipeline Asset（URP 17 的工厂方法，会自动挂上 rendererData）
            var urp = UniversalRenderPipelineAsset.Create(rendererData);
            urp.name = "URP_2D_Asset";
            AssetDatabase.CreateAsset(urp, URP_ASSET_PATH);

            ApplyPipeline(urp);
            Debug.Log($"[Bootstrap] 已创建 {URP_ASSET_PATH}");
        }

        static void ApplyPipeline(RenderPipelineAsset asset)
        {
            // 1) Graphics 默认管线
            GraphicsSettings.defaultRenderPipeline = asset;

            // 2) 每个质量等级都要指，否则切质量等级会掉回 Built-in
            int old = QualitySettings.GetQualityLevel();
            var names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(old, false);
        }

        // ---------- 2. PlayerSettings ----------
        static void SetupPlayerSettings()
        {
            // 像素游戏用 Gamma：避免 sRGB→Linear 转换让 16x16 像素图出现色阶突变
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.companyName = "BiYeSheJi";
            PlayerSettings.productName = "清算地牢";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            // 旧 Input（activeInputHandler=0）已由 Unity 默认生成，代码用的是 Input.GetAxis
        }

        // ---------- 3. Tags & Layers ----------
        static void SetupTagsAndLayers()        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
                throw new Exception("找不到 ProjectSettings/TagManager.asset");

            var so = new SerializedObject(assets[0]);

            // --- Tags ---
            string[] wantedTags = { "Player", "Enemy", "Projectile", "Pickup", "Summon" };
            var tagsProp = so.FindProperty("tags");
            foreach (var tag in wantedTags)
            {
                bool exists = false;
                for (int i = 0; i < tagsProp.arraySize; i++)
                    if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag) { exists = true; break; }
                if (exists) continue;
                tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
                tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tag;
            }

            // --- Layers（0-7 是 Unity 保留，从 8 开始）---
            // 依次：Player=8, Enemy=9, Projectile=10, Pickup=11, Summon=12
            var layersProp = so.FindProperty("layers");
            var wantedLayers = new (int index, string name)[]
            {
                (8,  "Player"),
                (9,  "Enemy"),
                (10, "Projectile"),
                (11, "Pickup"),
                (12, "Summon"),
            };
            foreach (var (index, name) in wantedLayers)
            {
                if (index >= layersProp.arraySize) continue;
                var el = layersProp.GetArrayElementAtIndex(index);
                // 只在空位写入，绝不覆盖用户已有的层
                if (string.IsNullOrEmpty(el.stringValue) || el.stringValue == name)
                    el.stringValue = name;
                else
                    Debug.LogWarning($"[Bootstrap] Layer {index} 已被占用（{el.stringValue}），跳过 {name}");
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
