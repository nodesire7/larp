# WorldSmith Trainer VI 数据修复：完整实施记录与交接

记录日期：2026-12-09。目标仓库：`nodesire7/larp`，分支 `zh-cn`。本文是交接记录，不代表修复功能已经上线可用。

## 1. 需求与边界

用户要求针对 WorldSmith v2026.12.09 车辆、模型等列表为空的问题，提供独立、可选、可撤销的启动器修复功能。由仓库 Actions 自行下载原始 DLL、运行恢复算法、校验并发布 ZIP；启动器复用统一 GitHub 下载与代理机制，用户确认后自动下载，不要求手工导入 ZIP，不替换官方 DLL、不修改存档、不改变官方修改器更新逻辑。不得将提取的游戏数据直接提交源码仓库。保留上游署名 worldsmith by worldsmithh，并核查 GPL-3.0-or-later 及数据再分发条件。

## 2. 故障调查

上游：[WorldSmithTrainerVI](https://github.com/worldsmithh/WorldSmithTrainerVI)，[Issue #42 技术分析](https://github.com/worldsmithh/WorldSmithTrainerVI/issues/42#issuecomment-7547405013)，相关 Issue #34。

根据上游 issue 分析，嵌入数据按 48 字节切块，共用数据池，索引为 16 位。12.06 有 53,951 块，12.09 有 118,321 块，超出 65,536 个可寻址位置，52,785 个引用发生溢出。vehicles.txt 共 281 块，至少 130 块错误；恢复后为 327 行。错误数据无法通过 UTF-8 解码，导致列表为空。此问题与 LARP 版本无直接关系。上游永久修复建议为 32 位索引、分池或打包阶段溢出检查及解码验证。

上游公开源码 `core/src/props.rs` 的 data_text/data_file 优先读取外置数据，`core/src/log.rs` 的 beside 根据日志目录定位文件；`ws_start(dir)` 初始化目录。公开源码不包含发布 DLL 使用的私有打包器。外置数据覆盖方案不修改 DLL，但实际游戏运行目录与每个文件是否被读取仍需实机验证，尤其 vehicle-slots.tsv 不在公开嵌入列表中。

## 3. 原始文件与哈希

本次交接重新对本地文件执行 sha256sum：

| 文件 | SHA256 |
|---|---|
| worldsmith.dll（原故障 DLL，约 13 MiB） | `b2b2f15fec4677bbeb984b124b8ea81c2daef38562c70dd67adc1dfa87231456` |
| worldsmith(1).dll（旧版） | `22cf7837a63690cd15a98936a4f34e43f55d41f9a28ca60094a5812e5ca3777c` |
| recover_worldsmith.py（本地完整脚本） | `b40baa683bea01e38805f32f812a38b7de157ab6bd32d582bf05058329368c67` |
| worldsmith-2026.12.09-data-hotfix.zip（早期包） | `fdff0a16236282be24ec93e9f979dff326af84a4d6d8b02bb3b200b237b8f791` |
| worldsmith-reproducible.zip（最终确定性包） | `e4b8264949a28d107ff3c01f5a7fc021dc113dc35bf8d0a73585d5195a14930c` |

此前 GitHub API 查询显示上游同一 v2026.12.09 标签的 worldsmith.dll 已变为 `eea8d99fc86301d94d33a4d197a1b471bd3c12cdc14b00a520b21f08b39604d8`，发布 ZIP 为 `worldsmith-2026-12-09-b858d05.zip`，哈希 `f975912fac3dc0be5344c58cd3487ef3c8e07bd998964a0bcf3e7defdc97cac2`。不能假定替换后的 DLL 已修复，也不能将其哈希直接替换到旧恢复算法中。

## 4. 恢复算法与复现

仓库 `tools/worldsmith/recover.py` 固定输入哈希，使用已知构建的地址映射和描述符解析。输入偏移 0x376dd，描述符范围 0x1804100a8 至 0x180410438（不含终点），步长 48，数据池描述符基址 0x18097ab78。每个 16 位索引尝试 i 与 i+65536，过滤越界及块长度不符的候选，通过逆旋转、差分与伪随机密钥解码后的文本可打印性评分选择，评分相同即失败。随后整体解码、严格 UTF-8、控制字符检查、文件集合和车辆行数检查。固定 ZIP 条目顺序、时间戳和无压缩存储，最终输出 SHA256 必须一致。

本地完整脚本另有 19 个文件逐项 SHA256 检查；仓库提交版本使用最终 ZIP 哈希检查，尚未将本地逐文件校验表同步到仓库。两版不可混称为完全相同的代码。

本次交接实际重新执行：

```bash
python /mnt/data/recover_worldsmith.py /mnt/data/worldsmith.dll /mnt/data/recheck.zip
sha256sum /mnt/data/recheck.zip
```

结果成功，19 个文件全部通过本地脚本逐文件校验，最终 ZIP 哈希与确定性包完全一致。仓库版本尚未在正确输入上完成 CI 验证。

| 文件 | 字节 | 行数 |
|---|---:|---:|
| animals.tsv | 7491 | 196 |
| appearance.txt | 168961 | 3750 |
| emotes.tsv | 14726 | 300 |
| ipl-names.tsv | 95422 | 2567 |
| liveries.tsv | 101570 | 1795 |
| names.txt | 889320 | 13570 |
| names2.txt | 1234446 | 19426 |
| ped-models.tsv | 271331 | 2717 |
| prop-catalogue.tsv | 1853862 | 26627 |
| property-names.tsv | 1384 | 40 |
| props.txt | 1719 | 42 |
| unique-variants.tsv | 28327 | 446 |
| vehicle-names.txt | 3240 | 327 |
| vehicle-presets.tsv | 19538 | 343 |
| vehicle-slots.tsv | 8693 | 243 |
| vehicles.txt | 13461 | 327 |
| wardrobe.txt | 916649 | 20596 |
| weapon-models.txt | 25022 | 600 |
| weapon-presets.txt | 23749 | 444 |

另含 HOTFIX-README.txt 署名说明。行数是文本 splitlines 统计，不等同于所有条目均可在游戏中使用。

## 5. 启动器实施

`tools/launcher/Launcher.cs` 新增“车辆及模型列表修复”独立入口 `TrainerHotfixCommand()`。先检查游戏未运行及更新状态，再扫描各已安装 track 的 `mods/worldsmith.dll`；存在其他哈希的 DLL 时拒绝共享目录修复。用户确认后调用 `Updater.BestRoute()` 与 `Updater.Download()` 下载：

```
https://github.com/nodesire7/larp/releases/download/worldsmith-hotfix-2026.12.09/worldsmith-hotfix.zip
```

校验 ZIP 固定哈希 E4B826...，仅提取白名单 19 个文件，每个文件限 4,000,000 字节并验证 UTF-8；目标 `%LOCALAPPDATA%\worldsmith`，拒绝覆盖已有外置数据。先暂存，再移动文件，记录 `gbt-data-hotfix.manifest`，异常时清理已安装文件和暂存目录，最终删除下载临时文件。再次点击可撤销。官方修改器安装流程调用 `RemoveTrainerHotfix()` 清理旧修复。

尚存风险：下载同步执行可能阻塞 UI；共享目录影响多个 track；标记或文件被用户修改时撤销可能失败并阻断官方更新；需要检查中断恢复、并发、下载重试与统一路由回退；不能仅凭代码认定不会影响官方更新。相同上游标签被替换时，现有官方更新按标签比较可能无法识别 DLL 变化。以上均待验证或修正。

## 6. GitHub 提交历史

| 提交 | 内容 |
|---|---|
| [88258f3](https://github.com/nodesire7/larp/commit/88258f3efbb1ac36a6e58303055d2ce038245a4a) | 初版独立按钮，手工导入 ZIP，撤销及哈希保护 |
| [c741a2d](https://github.com/nodesire7/larp/commit/c741a2d3d3c594e2ae0f38c562a8de3bda84066b) | 可复现恢复脚本 |
| [db60c90](https://github.com/nodesire7/larp/commit/db60c90e2e0f0e3dc95ecee062fabaa1f078e72e) | WorldSmith Actions 自动构建发布 |
| [9803455](https://github.com/nodesire7/larp/commit/980345547ea993d007322812455bbe5c8a89c69e) | 自动下载替代手工导入，启动器升级 2.2.14 |
| [f62d94b](https://github.com/nodesire7/larp/commit/f62d94b099bf14e3d8544795e43fa53d2d9df776) | 启动器发布工作流版本同步 |
| [fa9de29](https://github.com/nodesire7/larp/commit/fa9de298e54505c43df6cc12f9292ad9cd225a61) | 增加归档输入 URL 和明确的原始哈希检查 |

## 7. Actions 与发布现状

`.github/workflows/worldsmith-hotfix.yml`：zh-cn 分支相关路径 push 或 workflow_dispatch 触发，Ubuntu runner，下载 DLL、校验、运行 Python、校验 ZIP，使用 GH_TOKEN 发布独立 prerelease `worldsmith-hotfix-2026.12.09`，资产 `worldsmith-hotfix.zip`。输入优先级：手动 source_url > 仓库变量 WORLDSMITH_ORIGINAL_DLL_URL > 上游默认 URL。HTTPS 下载，禁止不匹配输入。当前发布步骤使用 --clobber，后续建议改为不可变资产或校验既有资产后跳过。

`.github/workflows/zh-cn-launcher-release.yml`：Windows runner，build.ps1 编译，校验版本、生成 SHA256SUMS.txt、上传 artifact、发布 v2.2.14。现有工作流尚未设置修复包成功发布的前置门禁。

| Run | 结果与原因 |
|---|---|
| [48324874491](https://github.com/nodesire7/larp/actions/runs/48324874491) | 失败：ValueError: Unsupported DLL SHA256 |
| [48324925537](https://github.com/nodesire7/larp/actions/runs/48324925537) | 失败：Unexpected launcher version，源码版本与工作流不一致 |
| [48324935187](https://github.com/nodesire7/larp/actions/runs/48324935187) | 成功：v2.2.14 编译发布 |
| [48325342366](https://github.com/nodesire7/larp/actions/runs/48325342366/job/148378778008) | 用户提供日志：Original DLL unavailable or replaced; configure WORLDSMITH_ORIGINAL_DLL_URL with an archived matching file. |

[v2.2.14 Release](https://github.com/nodesire7/larp/releases/tag/v2.2.14) 已通过 API 确认包含 GTA6-Launcher-v2.2.14.exe 和 SHA256SUMS.txt。独立修复包未成功发布，当前按钮可能下载失败。不能将启动器编译成功等同于功能可用。

## 8. 当前阻塞与继续实施步骤

原始 DLL 已在本地重新验证，尚未归档至 GitHub。此前未找到可直接从本地上传 Release 二进制的已授权接口；GitHub create_blob 支持 base64，但尚未实际使用，不能断言所有上传路径均不可用。不要把 13 MiB DLL 拆成源码文本提交，也不要未经许可公开再分发游戏数据。

1. 确认上游授权与数据再分发范围，选择合法、稳定、可访问的原始 DLL 归档位置（例如独立 Release 资产，或授权的私有存储）。若采用 GitHub Release，建议标签 worldsmith-source-2026.12.09，资产 worldsmith.dll。保留原始哈希；私有源需要安全认证，不得在日志中暴露凭据。
2. 设置 Actions 仓库变量 WORLDSMITH_ORIGINAL_DLL_URL 为真实归档 URL，或通过 workflow_dispatch 的 source_url 指定。当前尚未完成该设置。若使用建议的公开归档，URL 为 https://github.com/nodesire7/larp/releases/download/worldsmith-source-2026.12.09/worldsmith.dll （尚未创建）。
3. 将本地逐文件哈希校验同步至仓库，运行恢复 CI；对比 E4B826... ZIP 哈希，并验证独立 Release 资产可下载。
4. 为启动器发布增加修复包存在性和哈希门禁，避免先发布不可用按钮；修复包发布与启动器发布分开，保持独立。注意 GITHUB_TOKEN 触发后续工作流的限制，优先显式编排或可复用工作流。版本号使用单一来源。不要覆盖已发布 v2.2.14，后续修正可用新版本号（建议 v2.2.15，尚未决定）。
5. 修正同步下载、撤销失败影响官方更新、同标签 DLL 替换识别等问题。检查独立 prerelease 不会被启动器自身更新逻辑误识别为启动器版本。
6. Windows 实机测试：受影响 DLL、非受影响 DLL、混合 track、已有外置数据、无网络、哈希错误、安装中断、撤销、官方更新、车辆/服装/发型/纹身/模型/动作等列表。确认游戏读取路径，验证 327 行车辆数据对应实际菜单表现。
7. 检查上游新 DLL 是否已修复，若已修复则优先官方更新，临时补丁仅针对原始故障哈希保留或下线。

## 9. 验收清单

- [x] 故障原因调查及原始输入哈希确认
- [x] 本地恢复算法与 19 个文件逐项校验，重新运行复现确定性 ZIP
- [x] 仓库恢复脚本提交
- [x] 独立修复 Actions 提交
- [x] 启动器自动下载、确认、撤销代码提交
- [x] v2.2.14 编译与 Release 发布
- [ ] 原始 DLL 合规归档与 URL 配置
- [ ] 仓库版本逐文件校验同步及正确输入 CI 成功
- [ ] 独立修复包 Release 成功发布及下载验证
- [ ] 启动器发布门禁、版本单一来源
- [ ] 官方更新兼容性及 Windows 游戏实机验证
- [ ] 上游替换版故障状态确认

结论：算法本地可复现，代码已提交，启动器已编译发布，但端到端链路未完成。主要阻塞是原始 DLL 归档，另有发布顺序和运行时兼容性待解决。此前多轮回复曾只汇报方案而未实际执行，后续以实际提交、CI 日志、资产哈希和实机结果为准。

## 10. 后续：2026.12.09.2 实机验证结果（2026-12-09）

- 原始 DLL 已归档：Release `worldsmith-source-2026.12.09`（资产 `worldsmith.dll`，SHA256 `b2b2f15f…`），并设置仓库变量 `WORLDSMITH_ORIGINAL_DLL_URL`。
- 修复包已发布：Release `worldsmith-hotfix-2026.12.09`（prerelease）→ `worldsmith-hotfix.zip` 5,681,141 字节，SHA256 `e4b826…`，与脚本钉住的值一致（CI Ubuntu 构建）。
- 启动器侧修复：确认框改为面板内对话框（原 Win32 MessageBox 让按钮看起来没反应），下载改为后台线程并显示百分比。
- **关键结论**：外置数据覆盖与 DLL 版本无关。上游 `v2026.12.09.2`（`worldsmith.dll` 13,155,328 字节，SHA256 `c7d34144…`）配合本修复包，玩家实机确认车辆/模型列表恢复正常。
- 因此：安装/更新官方 DLL 时**不再删除**外置数据；应用修复不再要求 DLL 哈希等于 `b2b2f15f…`，只校验它是合法 DLL。
- 仍未完成：同标签 DLL 被替换的远端识别、启动器发布门禁、新版打包器（4×u64 名字表、32 字节步长）若要自行解包需重新逆向。
