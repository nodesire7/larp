# larp 简体中文整合包 — GTA VI（GTA 6）PC 兼容层

<p align="center">
  <img src="zh-cn/assets/launcher-main.png" alt="GTA6 中文启动器" width="600"><br>
  <sub>启动器与游戏内 <code>F10</code> 菜单同一套像素网格与配色</sub>
</p>

| | |
|---|---|
| **汉化 / 整合** | **A-FEI-** |
| **资源网盘** | **[GBTGame 网盘 — pan.gbtgame.me](https://pan.gbtgame.me)** |
| **上游项目** | [gamingwithhomie/larp](https://github.com/gamingwithhomie/larp)（GPL-3.0-or-later） |
| **汉化所在分支** | `zh-cn`（本 fork 的默认分支）／ 目录 [`zh-cn/`](zh-cn/)、[`tools/launcher/`](tools/launcher/) |
| **基线版本** | 上游 `v1.1.11`（`main` @ `0ef11a7`） |

> ⚠️ **本仓库不含任何游戏文件。** 游戏必须自备（解包后含 `game_scarlett_master.exe` 的目录）。与游戏开发商、发行商无关。请支持正版。

---

## 这是中文版吗？——是，而且界面中文上游本来就有

- **游戏内界面**（`F10` 设置菜单、`F9` 性能面板、着色器编译提示、顾问诊断）**上游已内置完整简体中文**，`420/420` 条消息全译。中文 Windows 上自动就是中文，也可以 `F10 → 语言` 切换，或 `--lang zh-CN` / `LARP_LANGUAGE=zh-CN`。
- **上游只有英文的部分**由本汉化补齐：一个中文启动器 exe + 7 篇中文文档 + 中文故障速查 + 一键打包。
- 上游没有 exe 启动器（`bin\larp.exe` 是兼容层本体，必须带 `run "<游戏>" --execute` 和 `LARP_*` 环境变量才能起游戏，上游自己也是靠 `series-x.cmd` → `bin\launch.ps1` 做的）。所以这里提供了一个独立 exe，**界面照搬游戏内 F10 菜单**：同样的 12px 网格、同样的 `#101218` / `#3A4A66` / `#243656` 配色、同样的 5×9 点阵 ASCII 字形、同样的 `↑↓ / Enter / Esc` 操作。
- **没有修改上游任何一个文件**，上游更新可以整包合并、零冲突。详见 [维护说明](zh-cn/MAINTAINING.md)。

完整中文文档入口：[**zh-cn/README.md**](zh-cn/README.md)

---

## 快速开始（3 步）

1. **下载整包**：从 [GBTGame 网盘](https://pan.gbtgame.me) 下 `…-FULL.zip`（AMD 用户下 AMD 测试通道的包；**别下** GitHub 的 "Source code (zip)"），解压到任意位置。
2. **双击 `GTA6中文启动器.exe`**（跟 `Larp\` 并排或放里面都行）→ 选 **「选择游戏目录」**，指到含 `game_scarlett_master.exe` 的那一层。
3. 选 **「启动游戏（Xbox Series X）」**（16 GB 及以上显存）或 **「启动游戏（Xbox Series S）」**（8–12 GB 显存）。

> ⏳ 首次启动会编译着色器，顶部进度条到 100% 之前键鼠和手柄会被锁住——正常现象。
>
> NVIDIA 用户若遇到 `exit -2005270523`（设备移除），先在启动器里选 **「修复 NVIDIA 着色器堆」**。

---

## 中文内容一览

| 内容 | 位置 |
|---|---|
| 中文总说明（安装 / 显存对应表 / 故障速查 / 文档索引） | [`zh-cn/README.md`](zh-cn/README.md) |
| 启动器源码与编译脚本（C#，单文件 73 KB） | [`tools/launcher/`](tools/launcher/) |
| 启动器界面截图 | [`zh-cn/assets/`](zh-cn/assets/) |
| 7 篇中文文档 | [`zh-cn/docs/`](zh-cn/docs/) |
| 作者信息、转载规则、上游致谢 | [`zh-cn/AUTHOR.md`](zh-cn/AUTHOR.md) |
| 网盘二维码（PNG + SVG） | [`zh-cn/assets/gbtgame-qr.png`](zh-cn/assets/gbtgame-qr.png) |
| 维护 / 同步 / 打包工具 | [`zh-cn/tools/`](zh-cn/tools/) |

## 跟随上游更新

```powershell
# 合并上游最新代码（汉化不受影响，零冲突）
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\sync-upstream.ps1

# 检查上游新增的界面文案有没有漏翻
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\check-locales.ps1

# 重新编译启动器（改了 Launcher.cs 之后）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\launcher\build.ps1

# 官方 FULL 包 + 汉化 → 可发布的 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\package-zh.ps1 -ReleaseZip D:\larp-v1.1.11-windows-nvidia-FULL.zip
```

---

## 许可与致谢

GPL-3.0-or-later。功劳属于上游：[VIctory](https://github.com/Marvisak/VIctory)、[Darner](https://github.com/tyr0nsur/Darner)、[XCL](https://github.com/ivall/xcl) 以及 [gamingwithhomie/larp](https://github.com/gamingwithhomie/larp) 的所有贡献者——详见 [zh-cn/AUTHOR.md](zh-cn/AUTHOR.md#上游致谢)。汉化 / 整合：**A-FEI-** ｜ 网盘：**[pan.gbtgame.me](https://pan.gbtgame.me)**
