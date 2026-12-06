# larp 简体中文整合包 — GTA VI（GTA 6）PC 兼容层

<p align="center">
  <img src="zh-cn/assets/gbtgame-qr.png" alt="GBTGame 网盘 pan.gbtgame.me 二维码" width="240"><br>
  <sub>扫码进入 GBTGame 网盘 · <a href="https://pan.gbtgame.me">pan.gbtgame.me</a></sub>
</p>

| | |
|---|---|
| **汉化 / 整合** | **A-FEI-** |
| **资源网盘** | **[GBTGame 网盘 — pan.gbtgame.me](https://pan.gbtgame.me)** |
| **上游项目** | [gamingwithhomie/larp](https://github.com/gamingwithhomie/larp)（GPL-3.0-or-later） |
| **汉化所在分支** | `zh-cn`（本 fork 的默认分支）／ 目录 [`zh-cn/`](zh-cn/) |
| **基线版本** | 上游 `v1.1.9`（`main` @ `7643ba7`） |

> ⚠️ **本仓库不含任何游戏文件。** 游戏必须自备（解包后含 `game_scarlett_master.exe` 的目录）。本仓库与游戏开发商、发行商无关。请支持正版。

---

## 这是中文版吗？——是，而且界面中文上游本来就有

- **游戏内界面**（`F10` 设置菜单、`F9` 性能面板、着色器编译提示、顾问诊断）**上游已内置完整简体中文**，`420/420` 条消息全译。中文 Windows 上自动就是中文，也可以在 `F10 → 语言` 切换，或 `--lang zh-CN` / `LARP_LANGUAGE=zh-CN`。
- **上游只有英文的部分**（启动脚本、安装引导、7 篇使用文档、故障排查）由本汉化补齐：**5 个中文启动器 + 7 篇中文文档 + 中文故障速查 + 一键打包**。
- **没有修改上游任何一个文件**，所以上游更新可以整包合并、零冲突。详见 [维护说明](zh-cn/MAINTAINING.md)。

完整中文文档入口：[**zh-cn/README.md**](zh-cn/README.md)

---

## 快速开始（4 步）

1. **下载整包**：从 [GBTGame 网盘](https://pan.gbtgame.me) 下 `larp-v1.1.9-windows-nvidia-FULL.zip`（AMD 用户下 AMD 测试通道的包；**别下** GitHub 的 "Source code (zip)"）。
2. **解压**到任意位置（建议 NVMe SSD），得到 `Larp\` 文件夹。
3. **双击** `Larp\zh-cn\launchers\1-选择游戏目录.cmd`，选中含 `game_scarlett_master.exe` 的游戏文件夹。
4. **双击** `Larp\zh-cn\launchers\2-启动-系列X.cmd`（16 GB 及以上显存）或 `2-启动-系列S.cmd`（8–12 GB 显存）。

> ⏳ 首次启动会编译着色器，顶部进度条到 100% 之前键鼠和手柄会被锁住——这是正常现象。
>
> NVIDIA 用户若遇到 `exit -2005270523`（设备移除），先跑 `4-修复-NVIDIA着色器堆.cmd`。

---

## 中文内容一览

| 内容 | 位置 |
|---|---|
| 中文总说明（安装 / 显存对应表 / 故障速查 / 文档索引） | [`zh-cn/README.md`](zh-cn/README.md) |
| 5 个中文启动器 | [`zh-cn/launchers/`](zh-cn/launchers/) |
| 7 篇中文文档 | [`zh-cn/docs/`](zh-cn/docs/) |
| 作者信息、转载规则、上游致谢 | [`zh-cn/AUTHOR.md`](zh-cn/AUTHOR.md) |
| 网盘二维码（PNG + SVG） | [`zh-cn/assets/`](zh-cn/assets/) |
| 维护 / 同步 / 打包工具 | [`zh-cn/tools/`](zh-cn/tools/) |

## 跟随上游更新

```powershell
# 合并上游最新代码（汉化不受影响，零冲突）
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\sync-upstream.ps1

# 检查上游新增的界面文案有没有漏翻
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\check-locales.ps1

# 官方 FULL 包 + 汉化 → 可发布的 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\package-zh.ps1 -ReleaseZip D:\larp-v1.1.9-windows-nvidia-FULL.zip
```

---

## 许可与致谢

GPL-3.0-or-later。功劳属于上游：[VIctory](https://github.com/Marvisak/VIctory)、[Darner](https://github.com/tyr0nsur/Darner)、[XCL](https://github.com/ivall/xcl) 以及 [gamingwithhomie/larp](https://github.com/gamingwithhomie/larp) 的所有贡献者——详见 [zh-cn/AUTHOR.md](zh-cn/AUTHOR.md#上游致谢)。汉化 / 整合：**A-FEI-** ｜ 网盘：**[pan.gbtgame.me](https://pan.gbtgame.me)**
