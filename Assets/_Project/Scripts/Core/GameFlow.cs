// File: Assets/_Project/Scripts/Core/GameFlow.cs
// 局外/局间流程：主菜单 → 选角色 → 战斗 → 暂停 → 结算 → 重开。
// 对齐设计总纲 §9「UI/UX 流程」与 §2.1「局级循环」。
//
// 为什么用 IMGUI 而不是 Canvas + TMP：
// 这一步的目标是"把一局的壳子补完整"，不是"做正式 UI"。IMGUI 零资源依赖、改布局只要改数字，
// 等 M2 换 Canvas 时整个文件删掉即可（正式 UI 要做九宫格/字体图集/动画，那是另一个工时量）。
//
// 状态机的取舍：只有一个 enum + switch，没有引入任何状态机框架（§11.3 明确不做）。
// 重开 = 重新加载场景（而不是 ResetRun）：因为场景里有敌人、特效、协程、道具、金币……
// 手写复位逻辑漏一个就是"第二局行为和第一局不一样"的玄学 bug，重载场景是唯一可靠的做法。
using UnityEngine;
using UnityEngine.SceneManagement;
using BrotatoLike.Data;
using BrotatoLike.Player;
using BrotatoLike.UI;

namespace BrotatoLike.Core
{
    public enum GameState { MainMenu, CharacterSelect, Playing, Paused, Result }

    public class GameFlow : MonoBehaviour
    {
        public static GameFlow I { get; private set; }

        [Header("装配（Tools → BrotatoLike → 2 自动填）")]
        [Tooltip("4 个角色各一份 Player 预制体，顺序与 characters 一一对应")]
        public GameObject[] playerPrefabs;
        public CharacterData[] characters;

        [Header("场景引用")]
        public WaveManager wave;
        public GameManager gm;
        public HudOverlay hud;
        public CameraFollow cam;
        [Tooltip("三选一面板（每局开局要把玩家重新接上去）")]
        public ItemChoiceUI choice;
        [Tooltip("波末商店（同上，每局开局要重新接玩家）")]
        public ShopUI shop;
        [Tooltip("留空则用系统字体（中文可能变方块）")]
        public Font uiFont;

        public GameState State { get; private set; } = GameState.MainMenu;
        public int ChosenIndex { get; private set; } = -1;

        PlayerController _pc;
        float _deathAt = -1f;          // 阵亡时刻（unscaled），-1 = 还没死
        int _waveStartDamage;
        float _waveStartTime;
        float _maxWaveDps;

        GUIStyle _h1, _h2, _body, _small, _stat, _btn, _card;
        Texture2D _white;

        void Awake()
        {
            I = this;
            Time.timeScale = 1f;   // 上一局的顿帧/暂停可能把 timeScale 留在 0

            // 场景初态是主菜单：先把 HUD 关掉，否则"第 0 波"会画在菜单上
            // （两个 OnGUI 组件的绘制顺序不确定，不能靠"谁先画"来保证覆盖关系）
            if (hud != null) hud.visible = false;
        }

        void OnDestroy() { if (I == this) I = null; }

        // ==================== 状态流转 ====================

        void Update()
        {
            switch (State)
            {
                case GameState.Playing:
                    // 升级三选一开着时，timeScale 已经是 0 且 Esc 在那边是"跳过"，
                    // 这里再接管就会变成"暂停里套着选卡"的两层 UI
                    if (ItemChoiceUI.AnyOpen || ShopUI.AnyOpen || (gm != null && gm.IsChoosing)) return;
                    if (Input.GetKeyDown(KeyCode.Escape)) { Pause(); return; }

                    // 死亡 或 通关 → 留 1.6s 看特效/横幅，再弹结算
                    bool over = (gm != null && gm.IsRunOver) || (wave != null && wave.AllWavesCleared);
                    if (over)
                    {
                        if (_deathAt < 0f) _deathAt = Time.unscaledTime;
                        else if (Time.unscaledTime - _deathAt > 1.6f) ShowResult();
                    }
                    break;

                case GameState.Paused:
                    if (Input.GetKeyDown(KeyCode.Escape)) Resume();
                    break;
            }
        }

        void StartRun(int index)
        {
            if (playerPrefabs == null || index < 0 || index >= playerPrefabs.Length) return;
            if (playerPrefabs[index] == null) { Debug.LogError($"[GameFlow] playerPrefabs[{index}] 为空：请重跑菜单 2"); return; }

            ChosenIndex = index;
            Time.timeScale = 1f;
            _deathAt = -1f;
            _maxWaveDps = 0f;

            var go = Instantiate(playerPrefabs[index], Vector3.zero, Quaternion.identity);
            // 三元表达式在插值里必须加括号，否则 ':' 会被当成格式说明符的分隔符（CS8361）
            go.name = $"Player_{(characters != null && index < characters.Length ? characters[index].displayName : index.ToString())}";
            _pc = go.GetComponent<PlayerController>();

            // 运行时把引用接上（场景里没有预放置玩家：4 个角色各一份预制体，选谁实例化谁）
            if (wave != null)
            {
                wave.player = go.transform;
                wave.OnWaveStarted += OnWaveStarted;
                wave.OnWaveEnded += OnWaveEnded;
            }
            if (gm != null) gm.player = _pc;
            if (cam != null) cam.target = go.transform;
            if (hud != null) { hud.player = _pc; hud.visible = true; }
            if (choice != null) choice.player = _pc;
            if (shop != null) shop.player = _pc;

            if (gm != null) gm.StartRun();
            else if (wave != null) wave.StartFirstWave();

            State = GameState.Playing;
            Debug.Log($"[GameFlow] 开局：{go.name}");
        }

        void OnWaveStarted(int waveIndex)
        {
            _waveStartDamage = gm != null ? gm.TotalDamage : 0;
            _waveStartTime = Time.time;
        }

        void OnWaveEnded(int waveIndex)
        {
            if (gm == null) return;
            float dt = Time.time - _waveStartTime;
            if (dt < 0.5f) return;   // 防御：极短波会把 DPS 算成天文数字
            float dps = (gm.TotalDamage - _waveStartDamage) / dt;
            if (dps > _maxWaveDps) _maxWaveDps = dps;
        }

        void Pause()
        {
            State = GameState.Paused;
            Time.timeScale = 0f;
        }

        void Resume()
        {
            State = GameState.Playing;
            Time.timeScale = 1f;
        }

        void ShowResult()
        {
            State = GameState.Result;
            if (hud != null) hud.visible = false;   // 结算屏自己画，别和 HUD 叠
            Time.timeScale = 1f;
        }

        /// <summary>重开 / 回主菜单都走"重载场景"——场景初态就是主菜单，天然一致。</summary>
        public void ReloadScene()
        {
            Time.timeScale = 1f;
            var sc = SceneManager.GetActiveScene();
            if (sc.buildIndex >= 0) SceneManager.LoadScene(sc.buildIndex);
            else SceneManager.LoadScene(sc.name);
        }

        // ==================== 绘制 ====================

        void EnsureStyles()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            if (_h1 != null) return;

            _h1 = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
            _h2 = new GUIStyle(_h1);
            _body = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
            _small = new GUIStyle(_body) { alignment = TextAnchor.MiddleCenter };
            _stat = new GUIStyle(_body) { alignment = TextAnchor.MiddleLeft };
            _card = new GUIStyle(_small);
            _btn = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter };

            if (uiFont != null)
            {
                _h1.font = uiFont; _h2.font = uiFont; _body.font = uiFont;
                _small.font = uiFont; _stat.font = uiFont; _btn.font = uiFont; _card.font = uiFont;
            }
        }

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        void Panel(Rect r, Color fill, Color border)
        {
            Fill(r, border);
            Fill(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), fill);
        }

        void OnGUI()
        {
            EnsureStyles();
            float s = Mathf.Max(0.75f, Screen.height / 720f);
            switch (State)
            {
                case GameState.MainMenu: DrawMainMenu(s); break;
                case GameState.CharacterSelect: DrawCharacterSelect(s); break;
                case GameState.Paused: DrawPause(s); break;
                case GameState.Result: DrawResult(s); break;
            }
        }

        void DrawMainMenu(float s)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.05f, 0.04f, 0.07f, 1f));

            _h1.fontSize = Mathf.RoundToInt(54 * s);
            _h2.fontSize = Mathf.RoundToInt(16 * s);
            _btn.fontSize = Mathf.RoundToInt(20 * s);

            GUI.color = new Color(1f, 0.88f, 0.55f);
            GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 70 * s), "土 豆 骑 士", _h1);
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.Label(new Rect(0, Screen.height * 0.22f + 68 * s, Screen.width, 30 * s),
                      "Brotato-like · 原型 M1", _h2);
            GUI.color = Color.white;

            float bw = 240 * s, bh = 52 * s;
            float x = (Screen.width - bw) * 0.5f;
            float y = Screen.height * 0.52f;

            if (GUI.Button(new Rect(x, y, bw, bh), "开始游戏", _btn)) State = GameState.CharacterSelect;

            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            if (GUI.Button(new Rect(x, y + bh + 14 * s, bw, bh * 0.8f), "退出", _btn))
            {
                Application.Quit();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }
            GUI.color = old;

            _small.fontSize = Mathf.RoundToInt(13 * s);
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            GUI.Label(new Rect(0, Screen.height - 46 * s, Screen.width, 24 * s),
                      "WASD 移动 · 鼠标瞄准 · 自动攻击 · Esc 暂停", _small);
            GUI.color = Color.white;
        }

        void DrawCharacterSelect(float s)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.05f, 0.04f, 0.07f, 1f));

            // 4 张卡必须塞进屏宽，按宽度再压一次缩放（1080p 下 s≈1.5，不压会溢出）
            const float refW = 4 * 228f + 3 * 18f + 60f;
            float cs = Mathf.Min(s, Screen.width / refW);

            float cardW = 228 * cs, cardH = 330 * cs, gap = 18 * cs;
            float totalW = 4 * cardW + 3 * gap;
            float x0 = (Screen.width - totalW) * 0.5f;
            float y0 = Screen.height * 0.5f - cardH * 0.5f + 20 * cs;

            _h1.fontSize = Mathf.RoundToInt(30 * cs);
            GUI.color = new Color(1f, 0.9f, 0.62f);
            GUI.Label(new Rect(0, y0 - 74 * cs, Screen.width, 40 * cs), "选择角色", _h1);
            GUI.color = Color.white;

            for (int i = 0; i < 4; i++)
            {
                var r = new Rect(x0 + i * (cardW + gap), y0, cardW, cardH);
                var cd = (characters != null && i < characters.Length) ? characters[i] : null;
                if (cd == null) continue;

                bool hover = r.Contains(Event.current.mousePosition);
                Panel(r, new Color(0.11f, 0.10f, 0.14f, 1f),
                          hover ? new Color(1f, 0.85f, 0.45f, 0.95f) : new Color(1f, 1f, 1f, 0.16f));

                // 立绘：单帧 PNG 直接画 texture（不需要 SpriteAtlas/TMP）
                if (cd.portrait != null)
                {
                    float ph = 104 * cs;
                    var pr = new Rect(r.x + (cardW - ph) * 0.5f, r.y + 16 * cs, ph, ph);
                    var old2 = GUI.color;
                    GUI.color = Color.white;
                    GUI.DrawTexture(pr, cd.portrait.texture, ScaleMode.ScaleToFit);
                    GUI.color = old2;
                }

                _card.fontSize = Mathf.RoundToInt(17 * cs);
                GUI.color = new Color(1f, 0.95f, 0.8f);
                GUI.Label(new Rect(r.x, r.y + 126 * cs, cardW, 26 * cs), cd.displayName, _card);

                _card.fontSize = Mathf.RoundToInt(13 * cs);
                GUI.color = new Color(1f, 1f, 1f, 0.78f);
                string wname = cd.startingWeapon != null ? cd.startingWeapon.weaponName : "无武器";
                GUI.Label(new Rect(r.x, r.y + 154 * cs, cardW, 22 * cs),
                          $"生命 {cd.maxHp}  护甲 {cd.armor}  移速 {cd.moveSpeed:0.00}", _card);
                GUI.Label(new Rect(r.x, r.y + 176 * cs, cardW, 22 * cs), $"起始武器：{wname}", _card);

                GUI.color = new Color(1f, 1f, 1f, 0.55f);
                var pr2 = new Rect(r.x + 12 * cs, r.y + 202 * cs, cardW - 24 * cs, 96 * cs);
                GUI.Label(pr2, cd.passiveDesc, _body);
                GUI.color = Color.white;

                // 按钮压在卡片底部
                if (GUI.Button(new Rect(r.x + 12 * cs, r.y + cardH - 52 * cs, cardW - 24 * cs, 38 * cs),
                               "选 择", _btn))
                    StartRun(i);
            }

            _small.fontSize = Mathf.RoundToInt(14 * s);
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            if (GUI.Button(new Rect((Screen.width - 130 * s) * 0.5f, y0 + cardH + 18 * cs, 130 * s, 34 * s), "← 返回", _btn))
                State = GameState.MainMenu;
            GUI.color = Color.white;
        }

        void DrawPause(float s)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.66f));

            float w = 340 * s, h = 300 * s;
            var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            Panel(r, new Color(0.10f, 0.09f, 0.13f, 0.98f), new Color(1f, 0.85f, 0.45f, 0.8f));

            _h1.fontSize = Mathf.RoundToInt(30 * s);
            GUI.color = new Color(1f, 0.9f, 0.62f);
            GUI.Label(new Rect(r.x, r.y + 18 * s, w, 40 * s), "暂 停", _h1);
            GUI.color = Color.white;

            _btn.fontSize = Mathf.RoundToInt(18 * s);
            float bw = w - 60 * s, bh = 44 * s, bx = r.x + 30 * s, by = r.y + 78 * s;

            if (GUI.Button(new Rect(bx, by, bw, bh), "继续", _btn)) Resume();
            if (GUI.Button(new Rect(bx, by + bh + 12 * s, bw, bh), "重新开始", _btn)) ReloadScene();
            if (GUI.Button(new Rect(bx, by + (bh + 12 * s) * 2, bw, bh), "返回主菜单", _btn)) ReloadScene();
        }

        void DrawResult(float s)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.78f));

            bool cleared = wave != null && wave.AllWavesCleared;   // 通关还是阵亡，边框/标题都要用

            float w = 460 * s, h = 430 * s;
            var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            Panel(r, new Color(0.10f, 0.09f, 0.13f, 0.98f),
                      cleared ? new Color(0.5f, 1f, 0.55f, 0.85f) : new Color(1f, 0.45f, 0.42f, 0.85f));

            _h1.fontSize = Mathf.RoundToInt(32 * s);
            GUI.color = cleared ? new Color(0.62f, 1f, 0.66f) : new Color(1f, 0.62f, 0.55f);
            GUI.Label(new Rect(r.x, r.y + 16 * s, w, 44 * s), cleared ? "通 关 ！" : "阵 亡", _h1);
            GUI.color = Color.white;

            int waveIdx = wave != null ? Mathf.Max(0, wave.CurrentWaveIndex) : 0;

            _stat.fontSize = Mathf.RoundToInt(16 * s);
            float ly = r.y + 78 * s, lh = 30 * s;
            // 插值孔里再嵌双引号在部分 C# 版本里不合法（CS8361 的兄弟问题），先算成变量再拼
            string clearTag = cleared ? "（通关）" : "";
            int totalWaves = wave != null ? wave.WaveCount : 20;

            string[] lines =
            {
                $"存活波次    {waveIdx} / {totalWaves}{clearTag}",
                $"等级        Lv {(gm != null ? gm.Level : 1)}",
                $"总击杀      {(gm != null ? gm.TotalKills : 0)}",
                $"造成伤害    {(gm != null ? gm.TotalDamage : 0)}",
                $"最高单波 DPS {_maxWaveDps:0.0}",
                $"金币余额    {(gm != null ? gm.Gold : 0)}",
                $"用时        {(gm != null ? Mathf.FloorToInt(gm.RunSeconds / 60f) : 0)} 分 {(gm != null ? Mathf.FloorToInt(gm.RunSeconds % 60f) : 0)} 秒",
            };
            for (int i = 0; i < lines.Length; i++)
                GUI.Label(new Rect(r.x + 46 * s, ly + i * lh, w - 92 * s, lh), lines[i], _stat);

            _btn.fontSize = Mathf.RoundToInt(18 * s);
            float bw = (w - 92 * s) * 0.5f - 8 * s, bh = 46 * s;
            float bx = r.x + 46 * s, by = r.y + h - 66 * s;
            if (GUI.Button(new Rect(bx, by, bw, bh), "再来一局", _btn)) ReloadScene();
            if (GUI.Button(new Rect(bx + bw + 16 * s, by, bw, bh), "返回主菜单", _btn)) ReloadScene();
        }
    }
}
