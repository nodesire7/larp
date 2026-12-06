# larp 简体中文整合包 — GTA VI（GTA 6）PC 兼容层

<p align="center">
  <img src="assets/gbtgame-qr.png" alt="GBTGame 网盘 pan.gbtgame.me 二维码" width="260">
</p>

| 项目 | 信息 |
|---|---|
| **汉化 / 整合** | **A-FEI-** |
| **资源网盘** | **[GBTGame 网盘 — pan.gbtgame.me](https://pan.gbtgame.me)**（扫码见上图） |
| **上游项目** | [gamingwithhomie/larp](https://github.com/gamingwithhomie/larp)（原版 `larp` / VIctory 分支） |
| **本分支** | `zh-cn`，基于上游 `v1.1.9`（`main` @ `7643ba7`） |
| **许可** | GPL-3.0-or-later |

> ⚠️ **本仓库不含任何游戏文件。** 你需要自己拥有游戏本体（解包后含 `game_scarlett_master.exe` 的目录）。本汉化只提供中文启动器、中文文档和打包工具，不提供游戏资源，也不鼓励任何形式的盗版。

---

## 一、先说清楚一件事：界面中文，上游本来就有

很多人以为这层兼容层的界面是纯英文。**不是。** 上游从 v1.0.6 起就内置了 9 种界面语言，其中简体中文是**完整翻译**的——我把上游 `locales/en.json` 和 `locales/zh-CN.json` 逐键比对过：**420 条消息、420 条中文，缺失 0 条**（只有 `MFG Unlocker`、`NVIDIA Reflex` 两个专有名词保留英文）。

也就是说，下面这些**本来就是中文**，不需要汉化补丁：

- 游戏内 **F10 设置菜单**（画面 / 质量 / 纹理 / 阴影 / 水与体积 / 帧生成 / 内存 / 控制 / 语言 等全部标签页）
- **F9 性能面板**（帧率、0.1% 低帧、显存、管线数、缓冲池明细）
- 启动时的**着色器编译进度条**、**硬件/驱动顾问提示**、**诊断与状态文字**

在中文 Windows 上，它会**自动读系统语言**，开箱就是简体中文。也可以手动指定：

```powershell
# 方式一：命令行
Larp\bin\larp.exe --lang zh-CN

# 方式二：环境变量（写进系统环境变量或启动脚本）
set LARP_LANGUAGE=zh-CN

# 方式三：游戏内 F10 → 语言 → 简体中文（立即生效，无需重启）
```

所以这个汉化包**不重复翻译界面**，它补的是上游**只有英文**的那部分：启动脚本、安装引导、使用文档、故障排查、编译日志说明。这才是一个中文玩家真正卡住的地方。

---

## 二、这个汉化包给你什么

| 内容 | 位置 | 说明 |
|---|---|---|
| **5 个中文启动器** | `launchers\` | 选游戏目录、按 Series X / Series S 启动、Defender 白名单、修 NVIDIA 着色器堆；全中文提示与错误解释 |
| **7 篇中文文档** | `docs\` | 对应上游 `docs/` 下的 7 个文件，逐篇翻译，命令/路径/`LARP_*` 变量原样保留 |
| **网盘二维码** | `assets\gbtgame-qr.png` | 指向 [pan.gbtgame.me](https://pan.gbtgame.me)，可直接贴到说明页 |
| **一键打包脚本** | `tools\package-zh.ps1` | 把官方 FULL 包 + 本汉化合成一个可直接发的 ZIP |
| **上游同步脚本** | `tools\sync-upstream.ps1` | 一条命令合并上游最新代码，汉化内容不受影响 |
| **每周自动同步** | `.github/workflows/zh-cn-sync.yml` | 上游更新后自动把 `upstream/main` 合进 `zh-cn` 分支 |

**关键设计：本汉化没有修改上游任何一个文件。** `README.md`、`docs/`、`locales/`、`crates/`、`apps/`、`shaders/` 全部保持上游原样，所有内容都是 `zh-cn/` 目录下的**新增文件**。所以上游怎么更新，都不会冲突——合并时永远是"零冲突快进"。

---

## 三、安装（4 步）

### 第 0 步 — 准备
1. 你自己拥有并已解包的游戏本体，目录里必须有：
   - `game_scarlett_master.exe`
   - `appdata0.rpf` / `common.rpf` / `levels.rpf` 等 `.rpf` 归档
   - `data\ttdb\graphics\ttdb_graphics.ttpf`（`34,411,776` 字节，缺了会 `exit -2147483645`）
2. Windows 10 / 11 x64，显卡驱动更新到最新。

### 第 1 步 — 下载
从 **[GBTGame 网盘](https://pan.gbtgame.me)** 或 [上游 Releases](https://github.com/gamingwithhomie/larp/releases/latest) 下载**整包**：

| 你的显卡 | 下载哪个 |
|---|---|
| NVIDIA | `larp-v1.1.9-windows-nvidia-FULL.zip` |
| AMD Radeon | 上游 **AMD 测试通道**的 `larp-vX.Y.Z-windows-amd-FULL.zip`（**不要**用 NVIDIA 稳定版，AMD 必须用带 `LARP_NO_LIVE_QUADS` 的 AMD 构建） |
| Linux / SteamOS / Proton | `larp-v1.1.9-linux-proton-FULL.zip` |

> ❗ 千万别下 GitHub 页面上的 "Source code (zip)"——那是源码，里面没有 `bin\shader-replace\`，运行会直接报 `Error: no replacement shaders`。

### 第 2 步 — 解压
解压到**任意位置**（建议 NVMe SSD），得到一个 `Larp\` 文件夹。把本汉化的 `zh-cn\` 文件夹放进 `Larp\` 里，最终结构见[第六节](#六目录结构)。

> 用 `tools\package-zh.ps1` 打包过的压缩包已经内置好了，解压即用。

### 第 3 步 — 指定游戏目录
双击 **`Larp\zh-cn\launchers\1-选择游戏目录.cmd`**，弹窗里选中你解包后的游戏文件夹（含 `game_scarlett_master.exe` 的那一层）。成功后会在 `Larp\` 下写入 `game-dir.txt`。

### 第 4 步 — 启动
双击 **`2-启动-系列X.cmd`**（16 GB 及以上显存）或 **`2-启动-系列S.cmd`**（8–12 GB 显存）。

> ⏳ **首次启动会编译着色器**，窗口顶部的进度条走到 100% 之前，**键盘、鼠标和手柄会被故意锁住**——这是在编译管线，不是卡死。首次可能要几分钟到十几分钟，之后启动就快了。

---

## 四、按显存选启动方式

| 显存 | 启动器 | `options.ini` 建议 | F10 菜单建议 |
|---|---|---|---|
| **16–32 GB**（4080/4090/5080/5090、RX 7900/9070 XT） | `2-启动-系列X` | `stream_budget = default` | DLSS/FSR 质量、帧生成 2x–4x、Reflex 开 |
| **12 GB**（3060 12G、4070、5070、6700 XT） | `2-启动-系列S`（或 X + 预算） | `stream_budget = 3000` | DLSS/FSR 质量或均衡、帧生成 2x |
| **8–10 GB**（3070、3080 10G、4060 Ti） | `2-启动-系列S` | `stream_budget = 2500` | DLSS 质量或均衡、帧生成 2x、纹理细节 默认 / -1 |
| **6 GB**（2060、4060 笔记本 — *吃紧*） | `2-启动-系列S` | `stream_budget = 1500` | DLSS 性能、纹理细节 -2、关掉浏览器和覆盖层 |

`options.ini` 在 `Larp\` 根目录，用记事本改，改完直接重启游戏即可。

---

## 五、首次必做（三件事，按需）

### 1. NVIDIA 显卡：设置着色器堆（必做）
NVIDIA 驱动默认只给已编译着色器 **512 MiB**，游戏过了加载画面就会 `exit -2005270523`（`0x887A0005` 设备移除）。

双击 **`4-修复-NVIDIA着色器堆.cmd`**，按显存选：
- **1024 MiB** — 8 GB 显存
- **2048 MiB** — 12 GB 及以上（推荐）

（脚本会自动请求管理员权限。等价命令：`Larp\bin\larp.exe nv-profile --mb 2048`）

### 2. 笔记本 / 双显卡：指定独显
**Windows 设置 > 系统 > 屏幕 > 显示卡** → 添加桌面应用 → 选 `Larp\bin\larp.exe` → 设为**高性能**。
否则可能被分派给核显，报 `exit -1073740791`（`WaterTarget: no host copy`）。

### 3. 可选：Defender 白名单，首次编译快一点
首次启动会在 `Larp\cache\pipelines` 写下约 **7.5 万个小文件（2.5 GB）**，Defender 实时保护会逐个扫描。双击 **`3-可选-Defender白名单.cmd`** 把这一层目录排除掉即可（只排除这一层，里面是编译后的着色器数据，不含程序）。

---

## 六、目录结构

```text
Larp\
├── configure.cmd              ← 上游：指定游戏目录（等同 1-选择游戏目录）
├── series-x.cmd / series-s.cmd ← 上游：直接启动（英文提示）
├── options.ini                ← 帧率 / 流式加载预算
├── controls.example.ini       ← 自定义键位模板
├── game-dir.txt               ← 第 3 步生成
├── bin\
│   ├── larp.exe               ← 兼容层本体
│   ├── launch.ps1             ← 上游启动逻辑（本汉化的启动器直接调用它）
│   ├── dlss\  fsr\  streamline\  shader-replace\
├── cache\  data\  logs\       ← 运行后自动生成（缓存 / 存档 / 日志）
└── zh-cn\                     ← 本汉化（可整包删除，不影响上游运行）
    ├── README.md              ← 本文
    ├── AUTHOR.md              ← 汉化作者与网盘信息
    ├── MAINTAINING.md         ← 汉化维护说明（如何跟随上游更新）
    ├── assets\gbtgame-qr.png  ← 网盘二维码
    ├── launchers\             ← 5 个中文启动器
    ├── docs\                  ← 7 篇中文文档
    └── tools\                 ← 打包 / 同步 / 编码校验工具
```

---

## 七、文档索引

| 文档 | 讲什么 |
|---|---|
| [安装与快速上手](docs/setup-and-quickstart.md) | 文件夹结构、首次启动、显存对应表、存档迁移、AmericasLauncher |
| [发行版怎么选](docs/releases.md) | Stable / AMD / Linux 通道，FULL 与 UPDATE 的区别，缓存标签 NONE/PARTIAL/FULL，SHA-256 校验 |
| [故障排查与退出码](docs/troubleshooting-and-crashes.md) | `-2005270523`、`-1073741819`、`-1073740791`、`-2147483645` 逐条对症下药 |
| [操作、键鼠、手柄与模组](docs/controls-and-input.md) | Raw Input 鼠标、默认按键、`controls.ini`、DualSense、`mods\` 加载 |
| [常见问题 FAQ](docs/faq.md) | 为什么内存/FPS 更好、光追与分辨率默认值、8 GB 闪退、Profile Inspector 误用 |
| [命令行与环境变量](docs/environment-variables.md) | 全部 `larp.exe` 子命令与 `LARP_*` 开关 |
| [自定义键位模板](docs/controls.example.ini) | 复制成 `Larp\controls.ini` 后改键 |

---

## 八、常见故障速查

| 现象 | 处理 |
|---|---|
| `exit -2005270523`（`0x887A0005`，过场后闪退） | GPU 设备移除。先跑 `4-修复-NVIDIA着色器堆.cmd`（2048 / 1024），再改用 `2-启动-系列S` 并把 `stream_budget` 降到 2500 |
| `exit -1073741819`（AMD RX 9070 等） | AMD `amdxc64` 着色器编译器崩溃。换最新 `larp.exe`，并**删掉整个 `Larp\cache`** 重新编译 |
| `exit -1073740791`（`WaterTarget`） | 用错显卡或显存不足。按第五节第 2 条指定独显，改用 Series S，`stream_budget = 2000` |
| `exit -2147483645`（标题界面后、`+0x3e42541`） | 缺纹理数据库：确认 `data\ttdb\graphics\ttdb_graphics.ttpf` 存在且为 `34,411,776` 字节 |
| 键鼠、手柄一开始完全没反应 | 正常。等顶部管线编译进度到 100%；手柄用户另外关掉 Steam 与 DS4Windows |
| `Error: no replacement shaders` | 你把 `larp.exe` 拿到 `Larp\` 外面单跑了。请用启动器，别直接双击 exe |
| 电话通话没有语音 | 更新到最新 `larp.exe`（v5+ 已修 Opus / XMA2 重采样） |

完整对照表见 [故障排查与退出码](docs/troubleshooting-and-crashes.md)。要反馈问题时，用 `Larp\bin\larp.exe zip-logs` 生成日志包（会自动抹掉 Windows 用户名）。

---

## 九、汉化怎么跟上上游更新

本汉化的所有内容都在 `zh-cn/` 里，**上游文件一个都没动**，所以同步永远不冲突：

```powershell
# 1) 拉取上游最新代码并合并进当前分支（不会产生冲突）
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\sync-upstream.ps1

# 2) 上游新增了界面文案？检查中文翻译有没有漏
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\check-locales.ps1

# 3) 用官方 FULL 包 + 本汉化，打一个可以直接发网盘的 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\package-zh.ps1 -ReleaseZip D:\larp-v1.1.9-windows-nvidia-FULL.zip
```

另外 `.github/workflows/zh-cn-sync.yml` 会**每周自动**把 `upstream/main` 合进 `zh-cn` 分支（需要在 fork 的 Actions 页面启用一次）。细节见 [MAINTAINING.md](MAINTAINING.md)。

---

## 十、免责声明、许可与致谢

- **不含游戏文件。** 本仓库只有开源兼容层代码、中文文档和启动脚本。游戏必须自备。
- **与游戏开发商、发行商无关**，未获其授权或背书。
- **许可：GPL-3.0-or-later。** 本汉化的改动同样以 GPL-3.0-or-later 发布；分发时必须保留上游版权声明与许可文本（见仓库根目录 `LICENSE`）。
- **上游致谢：** [VIctory](https://github.com/Marvisak/VIctory)（Marvisak 及贡献者）、[Darner](https://github.com/tyr0nsur/Darner)、[XCL](https://github.com/ivall/xcl)，以及 `gamingwithhomie/larp` 的所有提交者、测试者和审阅者。没有他们就没有这个兼容层。
- **汉化 / 整合：A-FEI-** — 中文启动器、中文文档、打包与同步工具。
- **资源网盘：[GBTGame 网盘 pan.gbtgame.me](https://pan.gbtgame.me)**

<p align="center">
  <img src="assets/gbtgame-qr.png" alt="扫码进入 GBTGame 网盘" width="220"><br>
  <sub>扫码进入 GBTGame 网盘 · pan.gbtgame.me</sub>
</p>
