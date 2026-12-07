# 素材授权记录表（论文附录可直接用）

> 项目：基于 Unity 的俯视角自动射击 Roguelite 游戏
> 记录日期：2026-11-26
> **本表每一行都核对过原包内的 LICENSE 文件，不是二手信息。**

## 一、授权汇总

| # | 素材包 | 作者 | 协议 | 需署名 | 可商用 | 可修改 | 下载日期 | 来源 |
|---|---|---|---|---|---|---|---|---|
| 1 | 0x72 DungeonTileset II v1.7 | Robert / 0x72 | **CC0 1.0** | 否 | 是 | 是 | 2026-11-25 | https://0x72.itch.io/dungeontileset-ii |
| 2 | Ninja Adventure Asset Pack | Pixel-boy & AAA | **CC0 1.0** | 否（作者希望署名） | 是 | 是 | 2026-11-25 | https://pixel-boy.itch.io/ninja-adventure-asset-pack |
| 3 | Kenney Roguelike/RPG Pack | Kenney | **CC0 1.0** | 否 | 是 | 是 | 2026-11-26 | https://kenney.nl/assets/roguelike-rpg-pack |
| 4 | Kenney Top-down Shooter | Kenney | **CC0 1.0** | 否 | 是 | 是 | 2026-11-26 | https://kenney.nl/assets/top-down-shooter |
| 5 | **Noto Sans SC**（Regular 400 / Medium 500 / Bold 700） | Google / Adobe（与 Source Han Sans 同源） | **SIL OFL 1.1** | 否（建议署名） | 是 | 是（衍生字体须同协议） | 2026-11-26 | https://fonts.google.com/noto/specimen/Noto+Sans+SC |

> 前四个包全部是 **CC0 1.0 Universal（公有领域贡献）**，作者放弃全部著作权，允许无限制使用、修改、商用、再分发，无需署名。原始 LICENSE 原文保存在 `12_Reference/`。
>
> **第 5 项字体是 SIL OFL 1.1，不是 CC0**，两者差别要记住：OFL 允许把字体**嵌入**游戏包、允许商用、不强制署名；但如果**修改了字形并再分发**，衍生字体必须同样用 OFL 授权。本项目只做 TMP 动态图集烘焙，**未修改字形**，因此不涉及衍生字体义务。OFL 原文：`09_UI/Fonts/NotoSansSC-OFL.txt`。
>
> ⚠️ 字体文件必须与游戏一起分发时保留 OFL 文本。打包时把 `NotoSansSC-OFL.txt` 放进 StreamingAssets 或 Credits 页，成本为零。

## 二、按用途的溯源表

| # | 用途 | 文件所在目录 | 来源包 | 协议 | 是否修改 |
|---|---|---|---|---|---|
| 1 | 四角色（骑士/游侠/法师/死灵法师） | `01_Characters/` | 0x72 DungeonTileset II | CC0 | 未修改 |
| 2 | 8 种敌人 | `02_Enemies/` | 0x72 | CC0 | 未修改（仅换用，未改图） |
| 3 | 备用怪物 108 张 | `02_Enemies/_备用_Alternates/` | 0x72 | CC0 | 未修改 |
| 4 | 2 个 Boss | `03_Boss/` | 0x72 | CC0 | 未修改（运行时放大） |
| 5 | 骷髅召唤物 | `04_Summons/` | 0x72 | CC0 | 未修改 |
| 6 | 地图瓦片（地板/墙/道具物） | `05_Tileset/` | 0x72 | CC0 | 未修改 |
| 7 | 28 把武器 | `06_Weapons/` | 0x72 | CC0 | 未修改 |
| 8 | 药水/金币图标 13 张 | `07_Items/` | 0x72 | CC0 | 未修改 |
| 9 | 道具图标 142 张 | `07_Items/NinjaIcons/` | Ninja Adventure | CC0 | 未修改 |
| 10 | 斩击/魔法/弹道/粒子特效 | `08_FX/` | Ninja Adventure | CC0 | 未修改（需切帧） |
| 11 | 心形血条 / 红蓝按钮 | `09_UI/Hearts`、`09_UI/Buttons` | 0x72 | CC0 | 未修改 |
| 12 | UI 面板 / 对话框 / 技能图标 | `09_UI/NinjaUI/` | Ninja Adventure | CC0 | 未修改 |
| 13 | 英文字体 NormalFont.ttf | `09_UI/Fonts/` | Ninja Adventure | CC0 | 未修改 |
| 13b | **中文字体 NotoSansSC Regular/Medium/Bold** | `09_UI/Fonts/` | Noto Sans SC（Google Fonts） | **SIL OFL 1.1** | 未修改字形（仅 TMP 动态图集烘焙） |
| 14 | 音效 66 个 | `10_SFX/` | Ninja Adventure | CC0 | 未修改（音量需归一化） |
| 15 | BGM 13 首 + jingle 15 个 | `11_BGM/` | Ninja Adventure | CC0 | 未修改 |

## 三、论文附录写法（导师和答辩都吃这一套）

> 本项目美术与音频资源均采用 **CC0 1.0 Universal（公有领域贡献）** 协议，作者已放弃全部著作权，允许无限制使用、修改与再分发。资源来源为：
> ① **0x72 DungeonTileset II v1.7**（作者 Robert，https://0x72.itch.io/dungeontileset-ii），用于角色、敌人、地图瓦片与武器；
> ② **Ninja Adventure Asset Pack**（作者 Pixel-boy & AAA，https://pixel-boy.itch.io/ninja-adventure-asset-pack），用于音效、背景音乐、UI 面板与战斗特效；
> ③ **Kenney Roguelike/RPG Pack** 与 **Top-down Shooter**（作者 Kenney，https://kenney.nl），作为备选素材库。
>
> 中文界面字体采用 **Noto Sans SC**（Google Fonts，与 Adobe Source Han Sans 同源），授权协议为 **SIL Open Font License 1.1**，允许商业使用、嵌入软件与再分发，本项目仅将其烘焙为 TextMeshPro 动态字体图集，未修改字形。
>
> 上述资源在本项目中**均未做图像层面的修改**，仅进行尺寸缩放、调色参数配置与动画切帧；音效未做波形编辑，仅统一了播放响度。因原始协议为 CC0 与 OFL 1.1，本项目对上述资源的使用无需取得额外授权，亦不构成对第三方权利的侵犯。完整素材清单与溯源记录见附录 B。

## 四、如果以后要加素材，先看这张表

| 协议 | 能不能用 | 要注意什么 |
|---|---|---|
| **CC0 / Public Domain** | ✅ 放心用 | 什么都不用做 |
| **SIL OFL 1.1**（字体专用） | ✅ 可以用 | **随包保留 OFL 文本**；修改字形后再分发，衍生字体必须同协议 |
| **CC-BY** | ✅ 可以用 | **必须署名作者**，写进游戏 Credits 和论文附录 |
| **CC-BY-SA** | ⚠️ 尽量避开 | 传染性：你改过的图必须以同协议发布，会和你的项目授权冲突 |
| **CC-BY-NC** | ❌ 不能用 | 禁商用。毕设虽不商用，但**学院可能用于成果展示/推优**，有风险 |
| **GPL** | ❌ 不能用 | 传染性比 CC-BY-SA 更强 |
| **"Free" 标签但不写协议** | ❌ 不能用 | itch.io 上大量这种情况，等于没授权 |
| **从商业游戏提取的贴图** | ❌ 绝对不能用 | 侵权，答辩被认出来极其难看 |

> 已核实：本项目使用的 4 个美术音频包**全部是 CC0**，没有 CC-BY-SA 传染风险，也没有 NC 风险；字体为 **SIL OFL 1.1**（允许嵌入与商用，无传染性）。两项均无授权风险。这是选素材时刻意筛选的结果。
