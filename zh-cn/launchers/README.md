# 中文启动器说明

5 个双击即用的中文启动器。**它们不改动上游任何文件**：真正的启动逻辑仍然由上游的 `..\bin\launch.ps1` 完成，这里的中文脚本只负责引导、预检、以及把退出码翻译成中文。

## 用哪几个

| 启动器 | 作用 | 需要管理员 |
|---|---|---|
| `1-选择游戏目录.cmd` | 指定游戏文件夹（含 `game_scarlett_master.exe`），写入 `Larp\game-dir.txt` | 否 |
| `2-启动-系列X.cmd` | 以 **Xbox Series X** 身份启动（16 GB 及以上显存推荐） | 否 |
| `2-启动-系列S.cmd` | 以 **Xbox Series S** 身份启动（8–12 GB 显存推荐） | 否 |
| `3-可选-Defender白名单.cmd` | 把 `cache\pipelines` 加入 / 移出 Windows Defender 排除项 | **是**（会自动请求） |
| `4-修复-NVIDIA着色器堆.cmd` | 把 NVIDIA 着色器堆设为 1024 / 2048 MiB，修 `0x887A0005` | **是**（会自动请求） |

## 使用顺序

1. 先跑 **`1-选择游戏目录.cmd`**，成功后才会有 `game-dir.txt`。
2. 再跑 **`2-启动-系列X.cmd`** 或 **`2-启动-系列S.cmd`**。
3. NVIDIA 用户如果遇到 `exit -2005270523`（设备移除），跑 **`4-修复-NVIDIA着色器堆.cmd`**。
4. 首次编译很慢的话，可以跑 **`3-可选-Defender白名单.cmd`**。

> 想放到桌面一键启动？右键 `.cmd` → **发送到 > 桌面快捷方式**。快捷方式要放在 `Larp\zh-cn\launchers\` 里才会生效（脚本靠自身位置向上找 `bin\larp.exe`）。

## 中文启动器会做什么

- **预检**：`game-dir.txt` 是否存在、里面记的目录是否还有 `game_scarlett_master.exe`、`options.ini` 的 `frame_rate` / `stream_budget` 摘要。任何一项不对，会用中文说明**下一步该点哪个文件**，而不是丢一句英文异常。
- **显示摘要**：游戏目录、模拟的主机型号、帧率上限、流式预算、日志位置。
- **调用上游**：`powershell -File ..\..\bin\launch.ps1`（Series S 会加 `-SeriesS`，`-Intro` 会原样透传）。因此上游更新启动逻辑时，这里自动跟随。
- **解释退出码**：结束后把 `0x887A0005`、`0xC0000005`、`0x80000003`、`0xC0000409` 等常见码翻成中文并给出对应处理步骤。

> 启动过程中会看到 3 行英文（`game:` / `options.ini:` / `log:`），那是上游 `bin\launch.ps1` 自己的输出，属正常现象——保留它才能在出错时和上游文档一一对上。

## 与上游 `docs/launchers/` 的关系

上游仓库里另有一套 **纯 ASCII 的 `.bat` 模板**（`docs/launchers/`），适合想自己改键位/手柄提示组合（`keys` / `xbox` / `playstation`）的用户。本目录的中文启动器是给**只想双击开玩**的用户准备的，两者不冲突：

- 想省事 → 用本目录的 `.cmd`
- 想自定义屏显提示、做多套启动器 → 参考上游 `docs/launchers/`，并把 `LARP_PROMPTS` 设成 `auto|playstation|keys|xbox`

## 参数透传

```bat
rem 保留开场动画
2-启动-系列X.cmd -Intro

rem 直接指定游戏目录（跳过交互，适合做批处理）
1-选择游戏目录.cmd -GameDir "D:\Games\GTA6"
```

## 自检

```powershell
# 列出用法
powershell -NoProfile -ExecutionPolicy Bypass -File launcher.ps1 -Action help

# 检查目录是否配好（不改任何东西）
powershell -NoProfile -ExecutionPolicy Bypass -File launcher.ps1 -Action play-x
```

## 编码注意事项

- `.cmd` 必须 **UTF-8 无 BOM + CRLF**，且第一行 `chcp 65001`；少了这个中文会变乱码。
- `launcher.ps1` 必须 **UTF-8 带 BOM + CRLF**，否则 Windows PowerShell 5.1 会把中文按 GBK 读成乱码。
- 改完文件跑一次编码校验：`powershell -File ..\tools\normalize-encodings.ps1`
