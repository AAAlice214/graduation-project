# 素材库索引 · D:\Unity\BiYeSheJi

> 整理日期：2026-11-26
> 总量：**1052 个文件 / 37.9 MB**（不含 `_原始包` 归档的 198 MB）
> 原则：**只复制不删除**。原包完整保留在 `_原始包/`，随时可追溯来源与协议。
> 目录名用英文：这批文件夹以后会整体拷进 Unity 的 `Assets/`，路径带中文在 Git LFS 和部分 CI 上会出编码问题。中文对照见 §2。

> ⚠️ **2026-11-26 更新：素材已移入 Unity 工程内部**
> 下面的 01_Characters ... 11_BGM 现在**实际路径**是 `D:\Unity\BiYeSheJi\Assets\_Project\Art\01_Characters` 等（从根目录搬进了 `Assets/_Project/Art/`，方便 Unity 直接导入）。
> 本文的相对路径仍写作 `01_Characters/...`，请自动补上 `Assets/_Project/Art/` 前缀。`00_索引`、`12_Reference`、`_原始包` 仍在工程根目录（不在 Assets 里，Unity 不导入）。
> 工程怎么打开见 `D:\Unity\BiYeSheJi\README.md`。

---

## 1. 目录地图

| 目录 | 文件数 | 体积 | 装什么 |
|---|---|---|---|
| `00_索引` | 3 | 0.1 MB | 本文件 + 授权表 + 复制清单 CSV |
| `01_Characters` | 49 | 0.02 | 四个可玩角色（各含 idle/run/hit 帧） |
| `02_Enemies` | 165 | 0.05 | 8 种敌人 + 108 张备用怪物 |
| `03_Boss` | 16 | 0.01 | 2 个 Boss |
| `04_Summons` | 8 | 0.00 | 死灵法师的骷髅 |
| `05_Tileset` | 86 | 0.07 | 地板 / 墙体 / 道具物 / 图集原图 |
| `06_Weapons` | 27 | 0.01 | 28 把可拆武器（按角色分） |
| `07_Items` | 155 | 0.19 | 道具图标：0x72 药水 13 + Ninja 图标 142 |
| `08_FX` | 77 | 0.10 | 斩击 / 魔法 / 弹道 / 粒子 / 爆炸 |
| `09_UI` | 372 | 30.41 | 心形血条 / 按钮 / Ninja 全套 UI + **中文黑体 3 字重** |
| `10_SFX` | 66 | 6.38 | 9 类音效 |
| `11_BGM` | 31 | 30.72 | 13 首循环 BGM + 15 个 jingle + 3 个环境音 |
| `12_Reference` | 6 | 0.09 | 预览图、README、原始 LICENSE |
| `_原始包` | 2990 | 198.34 | **归档，不要导入 Unity** |

---

## 2. 每个目录用在哪

### 01_Characters — 四角色（全部有现成图，零改色）

| 设计角色 | 目录 | 源文件组 | 帧数 |
|---|---|---|---|
| 骑士 Knight | `Knight/` | `knight_m_*` + `knight_f_*` | 各 9（idle×4 / run×4 / hit×1） |
| 游侠 Ranger | `Ranger/` | `elf_m_*` + `elf_f_*` | 各 9 |
| 法师 Mage | `Mage/` | `wizzard_m_*`（注意原作者拼错成 wizzard） | 9 |
| 死灵法师 Necromancer | `Necromancer/` | `necromancer_*` | 4 |

> **修正**：我之前说"死灵法师要拿法师改色"——**包里本来就有 `necromancer`**，不用改。男女两版都有，方便以后做角色选择界面。

### 02_Enemies — 8 种敌人

| 设计敌人 | 目录 | 实际用的图 | 说明 |
|---|---|---|---|
| 史莱姆 | `Slime/` | `muddy`（泥怪） | 圆形，4 帧 |
| 蝙蝠（高速） | `Imp/` | `imp_*`（小恶魔，会飞） | **包里没有 bat** |
| 弓箭手 | `OrcShaman/` | `orc_shaman_*` | 用暗影箭，不做真弓 |
| 自爆虫 | `BomberSlug/` | `slug` + `tiny_slug` | **包里没有虫**，改自爆蛞蝓 |
| 幽灵 | `Wogol/` | `wogol_*` | **包里没有 ghost** |
| 敌方死灵 | `EnemyMage/` | `wizzard_f_*`（女法师→巫妖） | 和玩家 `necromancer` 区分开 |
| 重甲兵 | `HeavyArmor/` | `masked_orc_*`（戴面具兽人） | 视觉上"包得最严" |
| 分裂史莱姆 | `SplitSlime/` | `swampy`（沼泽怪） | 和 `muddy` 同族不同色 |

`_备用_Alternates/` 里还有 108 张：**矮人、蜥蜴人、哥布林、僵尸、冰尸、南瓜头、天使、大僵尸、小鬼（chort）**——内容扩充期想加第 9、10 种敌人直接从这里拿，不用找新素材。

### 03_Boss — 2 个

| 设计 | 目录 | 图 | 尺寸 |
|---|---|---|---|
| 第 10 波 食人魔首领 | `OgreChief/` | `ogre_*` | 32×36（放大到 1.6 倍用） |
| 第 20 波 死灵王 | `NecroKing/` | `big_demon_*` | 32×36，恶魔造型贴"地牢主人" |

### 04_Summons — 骷髅

`Skeleton/` 里 `skelet_idle_*` + `skelet_run_*` 各 4 帧。召唤物和"敌方骷髅小兵"可以共用这一套（改色调区分敌我）。

### 05_Tileset

| 子目录 | 内容 |
|---|---|
| `Floor/` | 8 种地板 + 楼梯 + 梯子 + 地刺（4 帧动画） |
| `Wall/` | 51 张墙体：普通墙、外角/内角/T 型连接、柱子、水井、旗帜、地洞 |
| `Props/` | 木箱、拉杆、门（框 + 门扇开/关）、宝箱（空/满/拟态怪） |
| `Atlas/` | 4 张大图集原始 PNG（不想逐张摆就用这个切） |

### 06_Weapons — 28 把

按角色分了组：`Knight/` 22 把（剑/斧/锤/矛/匕首）、`Ranger/` 3 把（两张弓 + 箭）、`Mage/` 绿法杖、`Necromancer/` 红法杖。

> 武器图是 **10×21 左右的竖图，锚点在握柄底部**。旋转时把 Sprite 的 Pivot 设成 `(0.5, 0.1)`，否则会绕中心转，看起来像在甩棍子。

### 07_Items — 155 个图标

`07_Items/` 根部 13 张（药水 8 色 + 金币 + 骷髅头）；`NinjaIcons/` 142 张按 Action / Food / Potion / Scroll / Tool / Treasure 等分好，**绝大多数是 16×16，和 0x72 完全同尺寸**，做 20 个道具绰绰有余。

### 08_FX

| 子目录 | 内容 | 注意 |
|---|---|---|
| `Slash/` | 斩击刀光 6 张 | 横向条带，要切帧 |
| `Magic/` | 魔法阵/火花/元素 25 张 | 同上 |
| `Projectile/` | 弹道 14 张 | 同上 |
| `Particle/` | 粒子贴图 15 张 | 给 ParticleSystem 用 |
| `Misc/` | 爆炸、烟雾、炸弹（0x72 的 `bomb` 也在这） | — |

### 09_UI

`Hearts/`（满/半/空三张心，直接做血条）、`Buttons/`（0x72 的红蓝按钮各 2 态）、`NinjaUI/`（对话框、选项框、Yes/No、技能图标、主题木框、输入提示，357 张）、`Fonts/`（**中文：NotoSansSC Regular 400 / Medium 500 / Bold 700，静态字体，SIL OFL 1.1**；英文备选 `NormalFont.ttf`）。字体导入参数见 `09_UI/Fonts/_说明.txt`。

### 10_SFX — 9 类 66 个

| 目录 | 数量 | 典型文件 | 用在哪 |
|---|---|---|---|
| `Shoot/` | 8 | Fireball, Magic1/2, Whoosh, Sword2 | 四把武器的开火 |
| `Hit/` | 12 | Hit1-7, Impact, Slash1-3 | 打中敌人 / 打中重甲 |
| `Hurt/` | 3 | Hit8, Hit9, Strange | 玩家受伤（**必须最响**） |
| `Death/` | 5 | Bubble, Bubble2, Explosion5/6 | 敌人死亡 pop |
| `Explosion/` | 7 | Explosion1-4, Fire1-3 | AoE、自爆 |
| `Pickup/` | 7 | Coin1-3, Gold1/2, Bonus | 捡宝石 |
| `UI/` | 8 | Accept, Cancel, Menu5-8, Move | 按钮、三选一 |
| `Wave/` | 6 | Alert1-6 | **波次开始** |
| `Skill/` | 10 | Magic3-5, Spirit, Heal, PowerUp | 召唤、治疗、升级 |

> 原先误放的 `Wave.wav` / `WaveFar.wav` / `Storm.wav` 是**海浪和暴风雨的环境音**，不是波次提示音，已移到 `11_BGM/Ambient/`。别拿它当波次音用。

### 11_BGM — 13 首循环 + 15 jingle

| 目录 | 曲目 |
|---|---|
| `Dungeon/` | 21 Dungeon、2 The Cave、40 Crypt、30 Ruins、10 Dark Castle |
| `Boss/` | 17 Fight、34 Fight、24 Final Area、28 Tension |
| `Calm/` | 5 Peaceful、33 Calm Village、27 Chill、4 Village |
| `Jingles/` | LevelUp×3、GameOver×4、Success×4、Secret×4 |
| `Ambient/` | 海浪、远浪、暴风雨（垫底用，可选） |

---

## 3. Unity 导入参数（按类别，别一套参数走天下）

| 类别 | 原图尺寸 | PPU | 关键设置 |
|---|---|---|---|
| 角色 | **16×28** | 16 | 1.0m 宽 × 1.75m 高。Filter=Point，压缩=None，关 Mipmap |
| 敌人 | **16×16** | 16 | 1m×1m。**比角色矮一半**，视觉上偏小，可整体缩放 1.2~1.4 |
| Boss | **32×36** | 16 | 2m×2.25m，不用改 PPU |
| 地图砖 | 16×16 | 16 | 1m 一格 |
| 高层墙 | **16×32** | 16 | ⚠️ 见下面的坑 2 |
| 武器 | 10×21~24 | 16 | Pivot 设 `(0.5, 0.1)` |
| Ninja FX | 横向条带（如 160×32） | 16 | ⚠️ **Sprite Mode = Multiple 切帧**，不是单图 |
| Ninja 图标 | 多为 16×16 | 16 | 和 0x72 同尺寸，可直接混用 |
| NinjaUI 面板 | 300×58 等 | — | Canvas 用，设九宫格 Border |

---

## 4. 三个必须先知道的坑

**坑 1｜Ninja 的 FX 是「横向条带」，不是散图。**
`08_FX/Slash` 里一张 228×34 的图其实是 6 帧拼在一起的。导入后要在 Sprite Editor 里按 `Texture Size / 帧数` 切，或者用 Animation 的 Sprite Sheet 自动切。**不要把它当单张图直接拖进场景**，那会显示成一条长条。

**坑 2｜0x72 的高层墙（16×32）有 Y 偏移。**
作者自己在 README 里写了：16×32 那套瓦片大部分要设 **Y 偏移 8**，少数是 **-2**，而且有些瓦片必须画在**上面一层**（用来修饰下面那格）。所以地图是"地板层 + 墙体层 + 装饰层"三层，不是一层铺完。这条不看，墙会全部错位半格。

**坑 3｜敌人只有 16×16，角色有 16×28。**
同 PPU 下敌人看起来只有角色的 57% 高。这不是 bug，是 0x72 的设定（角色是"人"，怪是"小怪"）。但 Boss 战里 ogre/big_demon 是 32×36，视觉上会突然大一圈——**这是对的**，Boss 就该大。如果你觉得小怪太不起眼，给普通敌人 1.25 倍缩放，别改 PPU（改 PPU 会破坏碰撞体尺寸）。

---

## 5. 素材缺口：已清零

| 原缺口 | 状态 |
|---|---|
| 中文字体 | ✅ **2026-11-26 已补齐**。`09_UI/Fonts/` 现有 `NotoSansSC-Regular / Medium / Bold` 三个**静态**字重（各 10.1 MB，30898 字形，SIL OFL 1.1）。已字节级校验：非可变字体、字重 400/500/700 正确、134 个高频字缺失 0。 |

**唯一需要你去 Unity 里做的**：把 .ttf 生成 TMP Font Asset 时，`Atlas Population Mode` 必须选 **Dynamic**，并**勾上 Multi Atlas Textures**。这两项不设对，中文字数一多就会**静默停止渲染且不报错**。完整参数见 `09_UI/Fonts/_说明.txt` 第三节。

> ⚠️ 不要用 `C:\Users\lc\Downloads\noto-sans-sc.ttf`（那个最早的文件）。它是**可变字体**，默认实例是 Thin 100，Unity TMP 不读 wght 轴，整个游戏的字会细到看不清。

---

## 6. 相对原设计文档的三处修正

| 原文档写的 | 实际情况 | 改法 |
|---|---|---|
| 死灵法师"拿法师素材改色" | 包里有 `necromancer` | 直接用，省掉改色 |
| 敌人里"蝙蝠、幽灵"包内有 | **都没有** | 蝙蝠→`imp`，幽灵→`wogol`，已归位 |
| 20 个道具图标不够 | 0x72 只有 13 张 | 补了 Ninja 142 张 16×16 图标 |

---

## 7. 下一步（12-02 任务下达后）

1. 新建 Unity 6.3 LTS 工程 → 把 `01`~`11` 拷进 `Assets/_Project/Art/`
2. 按 §3 逐类设导入参数（**先设再拖进场景**，否则要重导）
3. 用 `05_Tileset` 铺一个 20m×20m 的测试场地，把 `Knight` 拖进去试 `flipX` 转向
4. 音效先只接 5 个：Shoot1 / Hit1 / Hurt1 / Pickup1 / Death1
