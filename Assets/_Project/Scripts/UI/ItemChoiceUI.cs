// File: Assets/_Project/Scripts/UI/ItemChoiceUI.cs
// 三选一道具面板（设计总纲 §7.4【权威】）。
//
// 【11-28 触发点变更】它挂的不再是"波末"，而是**升级**：
//   击杀 → 经验宝石 → 升级 → timeScale=0 → 本面板 → 选完继续
// 波末那个位置留给了商店（ShopUI，§8 经济），两者互不重叠。
//
// 规则实现：
//   候选 3 张 · 稀有度权重 普通 60 / 稀有 30 / 传说 10
//   分层抽取（通用 / 近战 / 远程，按当前武器过滤，见 ItemLayer）
//   同一轮不重复；已满层的道具不进池
//   池空兜底：只给一张"金币袋 +10"，不允许空卡
//   允许跳过，换 5 金
//
// 为什么还是 IMGUI：M1 全部 UI 都是占位，M2 统一换 Canvas + TMP。
// 这里 200 行、0 资源依赖，能先把"三选一 → StatBlock 真的变了 → 手感真的变了"这条链路跑通。
// 与外部只有两个耦合点：PlayerController.AddItem、GameManager.AddGold。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.UI
{
    public class ItemChoiceUI : MonoBehaviour
    {
        [Header("装配（由 DemoSceneBuilder 填）")]
        public PlayerController player;
        [Tooltip("可抽的道具池。抽卡时按 layer + 满层过滤，这里可以全塞进去")]
        public List<ItemData> pool = new();
        public Font uiFont;
        public Sprite coinIcon;

        [Header("规则（设计总纲 §7.4 / §8）")]
        [Min(1)] public int offerCount = 3;
        [Tooltip("池空兜底给多少金币")]
        public int fallbackGold = 10;
        [Tooltip("跳过换多少金币")]
        public int skipGold = 5;

        public static ItemChoiceUI Instance { get; private set; }
        /// <summary>任意一个三选一面板正开着（GameFlow 据此忽略 Esc，避免"暂停"和"选卡"打架）。</summary>
        public static bool AnyOpen => Instance != null && Instance._open;

        public bool IsOpen => _open;
        /// <summary>本次面板的大标题。由调用方设置（波末 / 升级），为空时用波次文案。</summary>
        public string caption;
        /// <summary>本次三选一对应的等级（升级触发时是 Level）。只用于标题显示。</summary>
        public int WaveNumber { get; private set; }

        bool _open;
        bool _fallback;              // 池空：显示金币袋而不是道具卡
        ItemData[] _cards = System.Array.Empty<ItemData>();
        int _picked = -1;
        bool _skip;

        GUIStyle _title, _name, _desc, _small, _hint;
        Texture2D _white;

        // 布局缓存（OnGUI 与 Update 的点击判定必须用同一套矩形，所以抽出来算）
        float _s, _cardW, _cardH, _gap, _x0, _y0;
        int _n;
        Rect _skipRect;
        // 复用同一个 List：OnGUI 一帧进两次（Layout + Repaint），每帧再 new 四个 List 就是白送 GC
        readonly List<ItemData> _active = new();

        void Awake()
        {
            Instance = this;
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            _white.hideFlags = HideFlags.HideAndDontSave;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_white != null) Destroy(_white);
        }

        // ==================== 对外接口 ====================

        /// <summary>
        /// 开一次三选一，等玩家选完/跳过后返回。WaveManager 用 yield return 它来卡住下一波。
        /// </summary>
        public IEnumerator Offer(int waveNumber)
        {
            if (_open) yield break;
            if (player == null) player = FindFirstObjectByType<PlayerController>();

            WaveNumber = waveNumber;
            if (string.IsNullOrEmpty(caption)) caption = $"Lv {waveNumber} · 三 选 一";
            _picked = -1;
            _skip = false;
            BuildCards();
            ComputeLayout();     // 先算一次：Update 比第一帧 OnGUI 早，不等它的话首帧点击区域是空的
            _open = true;

            // 波末横幅和三选一标题在同一区域，让 HUD 先闭嘴
            if (HudOverlay.Instance != null) HudOverlay.Instance.SuppressBanner = true;

            while (_open) yield return null;
        }

        // ==================== 抽卡 ====================

        void BuildCards()
        {
            _fallback = false;

            // 抽卡 / 分层 / 权重的唯一实现在 ItemDraw —— 商店也用同一份表，
            // 否则会出现"同一件道具在三选一是稀有、在商店算普通"这种对不上的问题。
            var cands = new List<ItemData>();
            ItemDraw.Candidates(pool, player, cands);

            // 池空兜底：§7.4"给 10 金币（不允许空卡）"
            if (cands.Count == 0)
            {
                _fallback = true;
                _cards = System.Array.Empty<ItemData>();
                Debug.Log("[Item] 道具池已抽空 → 本次给金币袋");
                return;
            }

            var picked = new List<ItemData>(offerCount);
            int want = Mathf.Clamp(offerCount, 1, 3);
            for (int slot = 0; slot < want && cands.Count > 0; slot++)
            {
                int idx = ItemDraw.PickWeighted(cands);
                picked.Add(cands[idx]);
                cands.RemoveAt(idx);   // 同一轮不重复
            }
            _cards = picked.ToArray();
        }

        // ==================== 结算 ====================

        void Update()
        {
            if (!_open) return;

            // 数字键 1/2/3
            for (int i = 0; i < _n && i < 3; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    _picked = i;
                    Resolve();
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _skip = true;
                Resolve();
                return;
            }

            if (Input.GetMouseButtonDown(0))
            {
                Vector2 m = MouseToGui();
                if (_skipRect.Contains(m))
                {
                    _skip = true;
                    Resolve();
                    return;
                }
                for (int i = 0; i < _n; i++)
                {
                    if (!CardRect(i).Contains(m)) continue;
                    _picked = i;
                    Resolve();
                    return;
                }
            }
        }

        void Resolve()
        {
            _open = false;
            if (HudOverlay.Instance != null) HudOverlay.Instance.SuppressBanner = false;

            int gold = GameManager.Instance != null ? GameManager.Instance.Gold : 0;

            if (_skip)
            {
                if (skipGold > 0 && GameManager.Instance != null) GameManager.Instance.AddGold(skipGold);
                Debug.Log($"[Item] 跳过三选一，+{skipGold} 金（{gold} → {gold + skipGold}）");
            }
            else if (_fallback)
            {
                if (GameManager.Instance != null) GameManager.Instance.AddGold(fallbackGold);
                Debug.Log($"[Item] 道具池已空，金币袋 +{fallbackGold}（{gold} → {gold + fallbackGold}）");
            }
            else if (_picked >= 0 && _picked < _cards.Length)
            {
                var it = _cards[_picked];
                if (player != null && it != null) player.AddItem(it);
            }

            _cards = System.Array.Empty<ItemData>();
            _picked = -1;
            _skip = false;
            _fallback = false;
        }

        // ==================== 绘制 ====================

        void ComputeLayout()
        {
            _s = Mathf.Max(0.75f, Screen.height / 720f);

            BuildActiveList();
            _n = _active.Count;

            _cardW = 214f * _s;
            _cardH = 306f * _s;
            _gap = 22f * _s;
            float totalW = _n * _cardW + Mathf.Max(0, _n - 1) * _gap;
            _x0 = (Screen.width - totalW) * 0.5f;
            _y0 = Screen.height * 0.5f - _cardH * 0.5f + 18f * _s;

            float bw = 190f * _s, bh = 40f * _s;
            _skipRect = new Rect((Screen.width - bw) * 0.5f, _y0 + _cardH + 24f * _s, bw, bh);
        }

        Rect CardRect(int i) => new Rect(_x0 + i * (_cardW + _gap), _y0, _cardW, _cardH);

        Vector2 MouseToGui()
        {
            Vector3 m = Input.mousePosition;
            return new Vector2(m.x, Screen.height - m.y);   // IMGUI 的 y 轴朝下
        }

        /// <summary>兜底时"有效卡" = 1 张金币袋（null 表示金币卡）。</summary>
        void BuildActiveList()
        {
            _active.Clear();
            if (_fallback) { _active.Add(null); return; }
            for (int i = 0; i < _cards.Length; i++)
                if (_cards[i] != null) _active.Add(_cards[i]);
        }

        void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
            _name = new GUIStyle(_title);
            _desc = new GUIStyle(_title) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            _small = new GUIStyle(_title);
            _hint = new GUIStyle(_title);
            if (uiFont != null)
            {
                _title.font = uiFont; _name.font = uiFont; _desc.font = uiFont;
                _small.font = uiFont; _hint.font = uiFont;
            }
        }

        void OnGUI()
        {
            if (!_open || _white == null) return;

            EnsureStyles();
            ComputeLayout();

            float s = _s;
            _title.fontSize = Mathf.RoundToInt(30 * s);
            _name.fontSize = Mathf.RoundToInt(22 * s);
            _desc.fontSize = Mathf.RoundToInt(16 * s);
            _small.fontSize = Mathf.RoundToInt(13 * s);
            _hint.fontSize = Mathf.RoundToInt(15 * s);

            // 遮罩：把战斗画面压暗，注意力全给卡
            DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.04f, 0.78f));

            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f);
            GUI.Label(new Rect(0, _y0 - 84 * s, Screen.width, 44 * s),
                caption, _title);

            GUI.color = new Color(0.72f, 0.72f, 0.78f);
            GUI.Label(new Rect(0, _y0 - 44 * s, Screen.width, 28 * s),
                $"金币 {GameManager.Instance?.Gold ?? 0}    已持有道具 {player?.ItemCount ?? 0}", _hint);

            var cards = _active;
            for (int i = 0; i < cards.Count; i++)
            {
                var r = CardRect(i);
                bool hover = r.Contains(MouseToGui());
                if (_fallback) DrawGoldCard(r, hover);
                else DrawCard(r, cards[i], hover, i);
            }

            DrawSkipButton();
            GUI.color = old;
        }

        void DrawCard(Rect r, ItemData it, bool hover, int index)
        {
            float s = _s;
            if (it == null) return;

            Color rc = ItemDraw.RarityColor(it.rarity);

            // 外框 = 稀有度色；悬停时整框提亮，是"可点"的唯一提示
            DrawRect(r, hover ? new Color(rc.r, rc.g, rc.b, 1f) : new Color(rc.r, rc.g, rc.b, 0.55f));
            var inner = new Rect(r.x + 3 * s, r.y + 3 * s, r.width - 6 * s, r.height - 6 * s);
            DrawRect(inner, hover ? new Color(0.13f, 0.13f, 0.17f, 0.98f) : new Color(0.09f, 0.09f, 0.12f, 0.98f));

            // 图标
            float icon = 78 * s;
            var icoRect = new Rect(r.x + (r.width - icon) * 0.5f, r.y + 22 * s, icon, icon);
            DrawSprite(icoRect, it.icon);

            var old = GUI.color;
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 108 * s, r.width, 30 * s), it.itemName, _name);

            GUI.color = rc;
            GUI.Label(new Rect(r.x, r.y + 138 * s, r.width, 22 * s),
                $"{ItemDraw.RarityName(it.rarity)} · {ItemDraw.LayerName(it.layer)}", _small);

            GUI.color = new Color(0.86f, 0.86f, 0.9f);
            GUI.Label(new Rect(r.x + 16 * s, r.y + 168 * s, r.width - 32 * s, r.height - 210 * s),
                it.description, _desc);

            GUI.color = hover ? new Color(1f, 0.95f, 0.6f) : new Color(0.62f, 0.62f, 0.68f);
            GUI.Label(new Rect(r.x, r.y + r.height - 34 * s, r.width, 24 * s),
                hover ? "点击选择" : $"按 {index + 1} 选择", _small);
            GUI.color = old;
        }

        void DrawGoldCard(Rect r, bool hover)
        {
            float s = _s;
            var gold = new Color(1f, 0.80f, 0.25f);

            DrawRect(r, hover ? gold : new Color(gold.r, gold.g, gold.b, 0.55f));
            DrawRect(new Rect(r.x + 3 * s, r.y + 3 * s, r.width - 6 * s, r.height - 6 * s),
                new Color(0.09f, 0.09f, 0.12f, 0.98f));

            float icon = 78 * s;
            DrawSprite(new Rect(r.x + (r.width - icon) * 0.5f, r.y + 22 * s, icon, icon), coinIcon);

            var old = GUI.color;
            GUI.color = gold;
            GUI.Label(new Rect(r.x, r.y + 108 * s, r.width, 30 * s), $"金币袋 +{fallbackGold}", _name);

            GUI.color = new Color(0.75f, 0.75f, 0.8f);
            GUI.Label(new Rect(r.x, r.y + 138 * s, r.width, 22 * s), "池已抽空 · 兜底", _small);

            GUI.color = new Color(0.86f, 0.86f, 0.9f);
            GUI.Label(new Rect(r.x + 16 * s, r.y + 168 * s, r.width - 32 * s, r.height - 210 * s),
                "M1 道具池只有 9 件，抽完后按设计总纲 §7.4 给金币兜底（不允许空卡）。M2 补到 24 件后基本不会走到这里。",
                _desc);

            GUI.color = hover ? new Color(1f, 0.95f, 0.6f) : new Color(0.62f, 0.62f, 0.68f);
            GUI.Label(new Rect(r.x, r.y + r.height - 34 * s, r.width, 24 * s),
                hover ? "点击领取" : "按 1 领取", _small);
            GUI.color = old;
        }

        void DrawSkipButton()
        {
            float s = _s;
            bool hover = _skipRect.Contains(MouseToGui());

            DrawRect(_skipRect, hover ? new Color(0.32f, 0.32f, 0.38f, 0.95f) : new Color(0.16f, 0.16f, 0.2f, 0.9f));

            var old = GUI.color;
            GUI.color = hover ? Color.white : new Color(0.7f, 0.7f, 0.75f);
            GUI.Label(_skipRect, $"跳过（+{skipGold} 金）", _hint);
            GUI.color = old;
        }

        void DrawSprite(Rect r, Sprite sp)
        {
            if (sp == null) return;
            var tex = sp.texture;
            if (tex == null) return;

            // 单图模式导入的 Sprite 就是整张贴图；用 textureRect 归一化是为了以后换成图集也不崩
            Rect tr = sp.textureRect;
            var uv = new Rect(tr.x / tex.width, tr.y / tex.height,
                              tr.width / tex.width, tr.height / tex.height);
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
        }

        void DrawRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }
    }
}
