# 图片资源

README 首屏用的演示素材放这里。

## 需要什么

| 文件 | 内容 | 用途 |
|---|---|---|
| `gameplay.gif` | **8~10 秒**战斗片段 | README 首屏，决定别人要不要往下看 |
| `shot-*.png`（可选） | 4~6 张关键画面 | 细节展示（Boss 前摇 / 商店 / 三选一） |

## gameplay.gif 的录制规范

**内容比画质重要。** 这 8 秒要回答一个问题："这游戏玩起来是什么感觉？"

推荐录这一段（按顺序）：

1. **1~2 秒**：怪从四面围上来（展示怪海）
2. **2~4 秒**：大剑一刀扫飞一片（展示击退 + 顿帧）
3. **4~6 秒**：升级三选一弹出（展示成长）
4. **6~8 秒**：Boss 冲锋前摇闪红 + 玩家侧移躲开（展示操作空间）

**不要录**：加载画面、菜单点击、静止不动、FPS 掉帧的瞬间。

### 参数

| 项 | 值 | 理由 |
|---|---|---|
| 分辨率 | 960×540 或 1280×720 | 再高体积失控 |
| 帧率 | **12 fps** | GIF 不需要 60，12 帧看着就够顺 |
| 时长 | 8~10 秒 | 超过 10 秒没人看完 |
| **体积** | **< 5 MB** | 超过 8MB 在弱网下会加载很久，反而劝退 |

### 工具（Windows）

**方案 A：ScreenToGif**（推荐，免费开源）
1. 下载 https://www.screentogif.com/
2. 录制区域框住游戏画面
3. 导出时选 12 fps、缩放 960 宽
4. 直接存成 `gameplay.gif`

**方案 B：Xbox Game Bar 录 mp4 + ffmpeg 转 gif**（画质更好）
1. `Win + G` 录屏，得到 `input.mp4`
2. 转成高质量且体积可控的 GIF：

```bash
ffmpeg -i input.mp4 -vf "fps=12,scale=960:-1:flags=lanczos,split[s0][s1];[s0]palettegen=max_colors=128[p];[s1][p]paletteuse=dither=bayer" -loop 0 gameplay.gif
```

这个命令的关键是 `palettegen` + `paletteuse`：GIF 只有 256 色，先生成专用调色板再套用，画质远好于直接转。`max_colors=128` 进一步压体积。

### 录完怎么用

把 `gameplay.gif` 放到本目录，然后打开根目录 `README.md`，把这段注释取消：

```html
<!--
  ![gameplay](docs/images/gameplay.gif)
-->
```

改成：

```markdown
![gameplay](docs/images/gameplay.gif)
```

---

## 注意

- **GIF 走 Git LFS**（`.gitattributes` 里已配 `*.gif`）。理由：GIF 是二进制、不可 diff，5MB 的文件换一次就等于仓库里多存一份全量。
- 如果 GIF 压不到 10MB 以下，改用 GitHub 附件：在任意 Issue 里拖入图片，复制生成的 `user-images.githubusercontent.com/...` 链接，贴进 README——这样不占仓库体积。
- 截图（`.png`）同样走 LFS。
