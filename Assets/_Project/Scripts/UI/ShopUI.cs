// File: Assets/_Project/Scripts/UI/ShopUI.cs
// 波末商店（设计总纲 §8【权威】）：4 格货架 + 4 档价 + 每波 1 次刷新（5 金）。
//
// 它是**金币唯一的出口**。在它之前，金币只有一个数字在涨（M1 曾经累到 1303 金花不掉），
// 经济系统是空转的：跳过三选一 +5 金没有任何意义，玩家也没有"要不要多打几只"的判断。
//
// 规则落地的三个取舍：
//   1. 补给（红药水）不是道具，是独立的固定按钮 —— 它必须永远买得到，
//      否则"这一波掉到 30 血、货架上全是输出道具"就变成必死，那是运气不是难度。
//   2. 每波只刷新 1 次：无限刷会让"货架不好"变成"点 20 次刷新"，既不有趣也破坏定价。
//   3. 买不起 / 已叠满 时给明确文字反馈（§9 验收："避免玩家点了没反应以为卡了"）。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.UI
{
    public class ShopUI : MonoBehaviour
    {
        [Header("装配（由 DemoSceneBuilder 填）")]
        public PlayerController player;
        [Tooltip("可上架的道具池。上架时按 layer + 满层过滤，这里可以全塞进去")]
        public List<ItemData> pool = new();
        public Font uiFont;
        public Sprite coinIcon;
        [Tooltip("补给图标（红药水）")]
        public Sprite healIcon;

        [Header("规则（设计总纲 §8）")]
        [Min(1)] public int slotCount = 4;
        [Tooltip("按稀有度下标定价：普通 / 优秀 / 稀有 / 史诗 / 传说")]
        public int[] priceByRarity = { 10, 20, 35, 50, 50 };
        [Tooltip("刷新一次的价格")]
        public int refreshCost = 5;
        [Tooltip("每波最多刷新几次")]
        public int maxRefreshPerWave = 1;
        [Tooltip("补给：价格与回血量")]
        public int healPrice = 20;
        public int healAmount = 40;

        public static ShopUI Instance { get; private set; }
        /// <summary>商店正开着（GameFlow 据此不接管 Esc，GameManager 据此推迟弹三选一）。</summary>
        public static bool AnyOpen => Instance != null && Instance._open;
        public bool IsOpen => _open;

        ItemData[] _shelf;
        bool[] _sold;
        int _refreshLeft;
        bool _open;
        int _wave;

        // 波末摘要：商店会把 HUD 关掉，玩家在这里看不到清场率就没有任何评分反馈
        WaveManager _waveMgr;
        float _lastRate;
        int _lastGold;

        string _toast;
        bool _toastOk;
        float _toastT;
        float _openDelay;      // 开面板的 0.2s 内不吃点击，防止"上一刀的鼠标点击"误买

        GUIStyle _title, _name, _desc, _small, _hint, _price;
        Texture2D _white;

        readonly List<ItemData> _cands = new();   // 复用：OnGUI 一帧进两次，不能每帧 new

        // 布局缓存（OnGUI 与 Update 的点击判定必须用同一套矩形）
        float _s, _cardW, _cardH, _gap, _x0, _y0;
        Rect _refreshRect, _healRect, _leaveRect;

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
        /// 开一次商店，等玩家离开后返回。WaveManager 用 yield return 它来卡住下一波。
        /// 商店期间 timeScale = 0：波末场上已无敌人，暂停只是为了让经验宝石别在商店里乱飞
        /// （宝石吸附 → 升级 → 再弹三选一，会和商店叠成两层 UI）。
        /// </summary>
        public IEnumerator Open(int wave)
        {
            if (_open) yield break;
            if (player == null) player = FindFirstObjectByType<PlayerController>();

            _wave = wave;
            _refreshLeft = Mathf.Max(0, maxRefreshPerWave);

            if (_waveMgr == null) _waveMgr = FindFirstObjectByType<WaveManager>();
            _lastRate = _waveMgr != null ? _waveMgr.LastWaveClearRate : 0f;
            _lastGold = _waveMgr != null ? _waveMgr.LastWaveGold : 0;
            _toast = null;
            _toastT = 0f;
            _openDelay = 0.2f;

            Restock();
            ComputeLayout();
            _open = true;

            if (HudOverlay.Instance != null) HudOverlay.Instance.visible = false;
            Time.timeScale = 0f;

            while (_open) yield return null;

            Time.timeScale = 1f;
            if (HudOverlay.Instance != null) HudOverlay.Instance.visible = true;

            // 商店期间攒下的经验（宝石在暂停里没动，理论上不会有）在这里补一次升级检查
            if (GameManager.Instance != null) GameManager.Instance.OnShopClosed();
        }

        // ==================== 货架 ====================

        void Restock()
        {
            _shelf = new ItemData[slotCount];
            _sold = new bool[slotCount];

            ItemDraw.Candidates(pool, player, _cands);
            for (int i = 0; i < slotCount && _cands.Count > 0; i++)
            {
                int idx = ItemDraw.PickWeighted(_cands);
                _shelf[i] = _cands[idx];
                _cands.RemoveAt(idx);      // 同一批不重复
            }
        }

        int PriceOf(ItemData it)
        {
            if (it == null) return 0;
            if (priceByRarity == null || priceByRarity.Length == 0) return 10;
            int idx = Mathf.Clamp((int)it.rarity, 0, priceByRarity.Length - 1);
            return Mathf.Max(1, priceByRarity[idx]);
        }

        bool CanAfford(ItemData it)
        {
            var gm = GameManager.Instance;
            return gm != null && it != null && gm.Gold >= PriceOf(it);
        }

        // ==================== 操作 ====================

        void Buy(int i)
        {
            if (_shelf == null || i < 0 || i >= _shelf.Length) return;

            var it = _shelf[i];
            if (it == null) { Toast("这一格没有货"); return; }
            if (_sold[i]) { Toast("已售出"); return; }

            if (player == null) { Toast("找不到玩家"); return; }
            if (player.GetStack(it) >= Mathf.Max(1, it.maxStack)) { Toast($"{it.itemName} 已叠满"); return; }

            int price = PriceOf(it);
            var gm = GameManager.Instance;
            if (gm == null || !gm.TrySpendGold(price))
            {
                Toast($"金币不足（需要 {price}，现有 {(gm?.Gold ?? 0)}）");
                return;
            }

            _sold[i] = true;
            player.AddItem(it);
            Toast($"购买 {it.itemName}（-{price} 金）", true);
        }

        void RefreshShelf()
        {
            if (_refreshLeft <= 0) { Toast("本波刷新次数已用完"); return; }

            var gm = GameManager.Instance;
            if (gm == null || !gm.TrySpendGold(refreshCost))
            {
                Toast($"金币不足（刷新需要 {refreshCost} 金）");
                return;
            }

            _refreshLeft--;
            Restock();
            Toast($"货架已刷新（-{refreshCost} 金）", true);
        }

        /// <summary>
        /// 补血不限次数：它是金币**唯一能无限吸收**的出口。
        /// M1 只有 14 件道具（约 42 个叠层），商店很快就会"没货可卖"，
        /// 而金币收入 W1~W20 约 2900 —— 缺口只能靠消耗品接住。
        /// 不会破坏平衡：血量满时直接买不了，所以每波最多花"补满这一管血"的钱。
        /// </summary>
        void BuyHeal()
        {
            if (player == null || player.Health == null) return;

            if (player.Health.Current >= player.Health.MaxHp) { Toast("血量已满"); return; }

            var gm = GameManager.Instance;
            if (gm == null || !gm.TrySpendGold(healPrice))
            {
                Toast($"金币不足（补给需要 {healPrice} 金）");
                return;
            }

            int healed = player.Health.Heal(healAmount);
            Toast($"回复 {healed} HP（-{healPrice} 金）", true);
        }

        void Leave() => _open = false;

        void Toast(string msg, bool ok = false)
        {
            _toast = msg;
            _toastOk = ok;
            _toastT = 2.2f;
        }

        // ==================== 输入 ====================

        void Update()
        {
            if (!_open) return;

            // 一律用 unscaledDeltaTime：此时 timeScale = 0
            if (_toastT > 0f) _toastT -= Time.unscaledDeltaTime;
            if (_openDelay > 0f) { _openDelay -= Time.unscaledDeltaTime; return; }

            for (int i = 0; i < slotCount && i < 9; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) { Buy(i); return; }
            }
            if (Input.GetKeyDown(KeyCode.R)) { RefreshShelf(); return; }
            if (Input.GetKeyDown(KeyCode.H)) { BuyHeal(); return; }

            // Esc 也能离开：商店是"必须停下来"的界面，卡在里面的成本太高
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E)) { Leave(); return; }

            if (Input.GetMouseButtonDown(0))
            {
                Vector2 m = MouseToGui();
                if (_leaveRect.Contains(m)) { Leave(); return; }
                if (_refreshRect.Contains(m)) { RefreshShelf(); return; }
                if (_healRect.Contains(m)) { BuyHeal(); return; }
                for (int i = 0; i < slotCount; i++)
                {
                    if (CardRect(i).Contains(m)) { Buy(i); return; }
                }
            }
        }

        // ==================== 布局 ====================

        void ComputeLayout()
        {
            _s = Mathf.Max(0.75f, Screen.height / 720f);

            _cardW = 200f * _s;
            _cardH = 306f * _s;
            _gap = 18f * _s;
            float totalW = slotCount * _cardW + Mathf.Max(0, slotCount - 1) * _gap;
            _x0 = (Screen.width - totalW) * 0.5f;
            _y0 = Screen.height * 0.5f - _cardH * 0.5f + 16f * _s;

            float bw = 196f * _s, bh = 42f * _s, bg = 16f * _s;
            float by = _y0 + _cardH + 26f * _s;
            _refreshRect = new Rect((Screen.width - (bw * 3f + bg * 2f)) * 0.5f, by, bw, bh);
            _healRect = new Rect(_refreshRect.x + bw + bg, by, bw, bh);
            _leaveRect = new Rect(_healRect.x + bw + bg, by, bw, bh);
        }

        Rect CardRect(int i) => new Rect(_x0 + i * (_cardW + _gap), _y0, _cardW, _cardH);

        Vector2 MouseToGui()
        {
            Vector3 m = Input.mousePosition;
            return new Vector2(m.x, Screen.height - m.y);   // IMGUI 的 y 轴朝下
        }

        // ==================== 绘制 ====================

        void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
            _name = new GUIStyle(_title);
            _desc = new GUIStyle(_title) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            _small = new GUIStyle(_title);
            _hint = new GUIStyle(_title);
            _price = new GUIStyle(_title);
            if (uiFont != null)
            {
                _title.font = uiFont; _name.font = uiFont; _desc.font = uiFont;
                _small.font = uiFont; _hint.font = uiFont; _price.font = uiFont;
            }
        }

        void OnGUI()
        {
            if (!_open || _white == null) return;

            EnsureStyles();
            ComputeLayout();

            float s = _s;
            _title.fontSize = Mathf.RoundToInt(30 * s);
            _name.fontSize = Mathf.RoundToInt(21 * s);
            _desc.fontSize = Mathf.RoundToInt(15 * s);
            _small.fontSize = Mathf.RoundToInt(13 * s);
            _hint.fontSize = Mathf.RoundToInt(16 * s);
            _price.fontSize = Mathf.RoundToInt(26 * s);

            var gm = GameManager.Instance;
            var old = GUI.color;

            // 遮罩：比三选一更不透明，商店是"一屏全部信息"的界面
            DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.04f, 0.90f));

            GUI.color = Color.white;
            GUI.Label(new Rect(0, _y0 - 92 * s, Screen.width, 44 * s), $"第 {_wave} 波 结算 · 商 店", _title);

            // 波末摘要（清场率是唯一的评分口径，HUD 关了就必须在这里补上）
            GUI.color = _lastRate >= 0.9f ? new Color(0.55f, 1f, 0.6f) : new Color(0.72f, 0.72f, 0.78f);
            GUI.Label(new Rect(0, _y0 - 56 * s, Screen.width, 30 * s),
                $"清场率 {_lastRate:P0}   ·   本波收入 +{_lastGold} 金   ·   已持有道具 {(player?.ItemCount ?? 0)} 件", _hint);

            GUI.color = new Color(0.55f, 0.55f, 0.62f);
            GUI.Label(new Rect(0, _y0 - 30 * s, Screen.width, 24 * s),
                "买完按「离开商店」进入下一波（Esc 也可以）", _small);

            // 右上角金币
            float coinW = 34 * s;
            var coinRect = new Rect(Screen.width - 210 * s, 20 * s, coinW, coinW);
            DrawSprite(coinRect, coinIcon);
            GUI.color = new Color(1f, 0.86f, 0.35f);
            GUI.Label(new Rect(coinRect.x + coinW + 6 * s, 16 * s, 170 * s, 40 * s),
                $"{(gm?.Gold ?? 0)}", _price);

            for (int i = 0; i < slotCount; i++)
                DrawCard(CardRect(i), i);

            DrawButton(_refreshRect, _refreshLeft > 0 ? $"刷新货架（{refreshCost} 金）" : "刷新已用完",
                       enabled: _refreshLeft > 0 && gm != null && gm.Gold >= refreshCost);
            DrawButton(_healRect, $"补血 +{healAmount}（{healPrice} 金）",
                       enabled: player != null && player.Health != null
                                && player.Health.Current < player.Health.MaxHp
                                && gm != null && gm.Gold >= healPrice);
            DrawButton(_leaveRect, "离 开 商 店", enabled: true, highlight: true);

            DrawToast(s);
            GUI.color = old;
        }

        void DrawCard(Rect r, int i)
        {
            float s = _s;
            var it = _shelf != null && i < _shelf.Length ? _shelf[i] : null;
            bool sold = _sold != null && i < _sold.Length && _sold[i];
            bool hover = !sold && r.Contains(MouseToGui());
            bool afford = CanAfford(it);

            Color rc = it != null ? ItemDraw.RarityColor(it.rarity) : new Color(0.35f, 0.35f, 0.40f);
            float frameA = sold ? 0.22f : (afford ? (hover ? 1f : 0.6f) : 0.30f);

            DrawRect(r, new Color(rc.r, rc.g, rc.b, frameA));
            DrawRect(new Rect(r.x + 3 * s, r.y + 3 * s, r.width - 6 * s, r.height - 6 * s),
                sold ? new Color(0.07f, 0.07f, 0.09f, 0.98f)
                     : (hover ? new Color(0.14f, 0.14f, 0.18f, 0.98f) : new Color(0.09f, 0.09f, 0.12f, 0.98f)));

            var old = GUI.color;

            if (it == null)
            {
                GUI.color = new Color(0.5f, 0.5f, 0.55f);
                GUI.Label(new Rect(r.x, r.y + r.height * 0.4f, r.width, 30 * s), "暂 无 货 品", _name);
                GUI.color = new Color(0.42f, 0.42f, 0.47f);
                GUI.Label(new Rect(r.x + 16 * s, r.y + r.height * 0.4f + 34 * s, r.width - 32 * s, 60 * s),
                    "道具都叠满了。下一波还会再上新的（池子靠升级扩容）。", _small);
                GUI.color = old;
                return;
            }

            float dim = sold ? 0.35f : 1f;

            float icon = 74 * s;
            DrawSpriteTinted(new Rect(r.x + (r.width - icon) * 0.5f, r.y + 20 * s, icon, icon), it.icon,
                             new Color(1f, 1f, 1f, dim));

            GUI.color = new Color(1f, 1f, 1f, dim);
            GUI.Label(new Rect(r.x, r.y + 102 * s, r.width, 28 * s), it.itemName, _name);

            GUI.color = new Color(rc.r, rc.g, rc.b, dim);
            GUI.Label(new Rect(r.x, r.y + 130 * s, r.width, 22 * s),
                $"{ItemDraw.RarityName(it.rarity)} · {ItemDraw.LayerName(it.layer)}", _small);

            GUI.color = new Color(0.84f, 0.84f, 0.88f, dim);
            GUI.Label(new Rect(r.x + 14 * s, r.y + 158 * s, r.width - 28 * s, 92 * s), it.description, _desc);

            // 底部：价格 + 状态
            if (sold)
            {
                GUI.color = new Color(0.55f, 0.55f, 0.6f);
                GUI.Label(new Rect(r.x, r.y + r.height - 48 * s, r.width, 34 * s), "已 售 出", _price);
            }
            else
            {
                int price = PriceOf(it);
                GUI.color = afford ? new Color(1f, 0.86f, 0.35f) : new Color(0.95f, 0.42f, 0.38f);
                GUI.Label(new Rect(r.x, r.y + r.height - 52 * s, r.width, 34 * s), $"{price} 金", _price);

                GUI.color = hover ? new Color(1f, 0.95f, 0.6f) : new Color(0.55f, 0.55f, 0.6f);
                GUI.Label(new Rect(r.x, r.y + r.height - 24 * s, r.width, 20 * s),
                    afford ? $"点击购买 / 按 {i + 1}" : "金币不足", _small);
            }

            GUI.color = old;
        }

        void DrawButton(Rect r, string label, bool enabled, bool highlight = false)
        {
            float s = _s;
            bool hover = enabled && r.Contains(MouseToGui());

            Color bg;
            if (!enabled) bg = new Color(0.13f, 0.13f, 0.16f, 0.9f);
            else if (highlight) bg = hover ? new Color(0.28f, 0.52f, 0.34f, 0.98f) : new Color(0.18f, 0.34f, 0.23f, 0.95f);
            else bg = hover ? new Color(0.32f, 0.32f, 0.38f, 0.95f) : new Color(0.16f, 0.16f, 0.2f, 0.9f);

            DrawRect(r, bg);

            var old = GUI.color;
            GUI.color = !enabled ? new Color(0.45f, 0.45f, 0.5f)
                      : (hover ? Color.white : new Color(0.8f, 0.8f, 0.86f));
            GUI.Label(r, label, _hint);
            GUI.color = old;
        }

        void DrawToast(float s)
        {
            if (_toastT <= 0f || string.IsNullOrEmpty(_toast)) return;

            var old = GUI.color;
            float a = Mathf.Clamp01(_toastT / 0.6f);   // 最后 0.6s 淡出
            var r = new Rect(0, _y0 + _cardH + 84 * s, Screen.width, 30 * s);

            GUI.color = new Color(0f, 0f, 0f, 0.6f * a);
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), _toast, _hint);
            GUI.color = _toastOk ? new Color(0.55f, 1f, 0.6f, a) : new Color(1f, 0.55f, 0.5f, a);
            GUI.Label(r, _toast, _hint);
            GUI.color = old;
        }

        void DrawSprite(Rect r, Sprite sp) => DrawSpriteTinted(r, sp, Color.white);

        void DrawSpriteTinted(Rect r, Sprite sp, Color tint)
        {
            if (sp == null) return;
            var tex = sp.texture;
            if (tex == null) return;

            Rect tr = sp.textureRect;
            var uv = new Rect(tr.x / tex.width, tr.y / tex.height,
                              tr.width / tex.width, tr.height / tex.height);
            var old = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
            GUI.color = old;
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
