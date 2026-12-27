# ONI 修改器（缺氧 / Oxygen Not Included）

WeMod 风格的外部修改器：**不装 Mod、不改游戏文件、成就正常**。

针对本机 Steam 当前版本（Steam buildid `27244950` / U60-766861）：**单文件 EXE 与游戏内创意工坊 Mod 双形态共核兼容**（均支持原版游戏与 **OniMoono**），并在 **v2.6.0** 完成 **Mod 桌面级悬浮窗全面重构、高效补给 v2 与可选自动传送补料、游戏左上角速度条与 `Space` / `Tab` 快捷键接管**，**v2.6.1** 集中修复断线与换档残留、存档与配置写入安全、研究预案/物流状态一致性、收藏还原与快照防护等稳定性问题，**v2.7.0** 重构复制人防死保护体系（4 项防死救险 + 5 项生存锁）、修复特质/技能兴趣实时生效与打印舱方案写入，并为 Mod 版新增「模组差异」静默免弹窗、零存档标记污染及启动/运行异常隔离兜底；**v2.7.1** 打印舱方案支持主菜单/未进档离线编辑、自动套用改为每批候选仅刷新一次并停止、细化打印舱写入提示与技能兴趣排版，并更换全新实机封面与预览图；**v2.7.2** 将游戏倍速升级为 1×–12× 且支持按住滑块即时生效，彻底修复独立修改器操作后倍速弹回 1× 及持续开关失效的问题，并修复 EXE 与 Mod 面板内按 Tab 键切焦点而非切速的问题；**v2.7.3** 修复 Mod 版 `Alt+~` / `Alt+Z` 等内置快捷键失效，关闭自定义快捷键后仍可呼出面板，并支持把功能键改成字母/数字等任意键或清除不用的键位；**v2.7.4** 统一《缺氧》官方术语与 78 处建筑译名，新增「速度设置」（自定义游戏左上角暂停 / 1× / 2× / 3× 倍率）、底栏「一键清理消息」与关闭顶部快捷浮动窗口后的迷你 ONI 悬浮图标，修复互动科技树空白并优化英文排版；**v2.8.0** 重构「物质与世界」为左右分栏浏览（固体/液体/气体/生物，数据磁盘归入固体，展示用途标签、相变上下限温度与建议最大质量并带初次引导），新增全小动物（蛋/幼崽/成体）与数据磁盘生成、蛋与小动物初始温度设置、白色虚线选中格精准落点、自定义 8 格快捷元素栏、统一精准撤销提示、选择性屏蔽冲突原版快捷键，并在「实用辅助」新增「模组管理器」（**11 / 11** 全部就绪）；**v2.9.0** 游戏内 Mod 种子筛选器全面升级对齐独立修改器（单星特质定制、后台多线程筛选、主菜单多条件间歇泉/火山/遗迹筛选、整星群总览、太空星图、预设/历史/收藏离线预览与 28 色生态地图），修复社区种子库拉取覆盖 DLC 勾选并补充混搭提示，统一官方译名「水生行星包」，完整识别全部 **7 款官方付费 DLC**（新增《中子装扮包》《经典小动物装扮包》），「实用辅助 → 管理与更新」合并「模组管理器」并新增「DLC 管理器」（**12 / 12** 全部就绪），同时全面修复高分屏 150% 缩放多处文本遮挡与控件重叠（注：独立外部 EXE 免装 Mod **不影响成就**；游戏内 **Mod 版遵循游戏机制启用即禁用成就**）。

## 界面与功能总览

![实机界面展示](docs/images/cover-a-showcase.png)

| 全功能矩阵 | 实机画报分屏 |
| :---: | :---: |
| ![全功能矩阵](docs/images/cover-b-matrix.png) | ![实机画报分屏](docs/images/cover-c-split.png) |

## 功能总览

| # | 功能 | 默认热键 | 说明 |
|---|---|---|---|
| **开局** | **开局种子筛选 + 地图预览 + 星图 + 总账** | **顶部按钮** | 自动检测本机 Steam 游戏与已安装 DLC，支持**内置 YAML 预设与用户「我的预设」保存/切换/删除**、`storyCode`/`mixingCode` 同步、多核筛选、**社区种子批量上传与快速索引**、历史收藏、**交互式地图预览 + 间歇泉 S-A-B-C 评级**、**资源总账**（低/中/高耗氧与油井/金属火山核算）、**种子战报 PNG 导出**、**整星群总览**与**可缩放平移 DLC 太空星图** |
| **常用** | **常用基础** | F5 / F9（可改） | 科技树全部解锁（`F5`）、选中科技路径递归解锁（`F9`）、打印舱全物品刷新/立即激活、**1x–12x 分档倍速滑块**（按住拖动即时生效）、压力/士气/士气需求校准（自动记忆）、揭开地图迷雾与间歇泉全分析、全员状态一键补满 |
| **复制人** | **复制人** | F6 / F7 / F10（可改） | 全体技能点 +1（`F6`）、全员技能学满（`F7`，普通/仿生严格互斥）、指定复制人技能点（`F10`）、极速建造/挖掘/机械/移速、**4 项防死保护（防掩埋/窒息/濒死/过热冻伤）+ 5 项生存持续锁**、**12 维属性（含驾驶）/技能兴趣/特质实时编辑器** |
| **世界** | **物质与世界** | F8（可改） | 左右分栏浏览固体（含数据磁盘）/液体/气体/生物（蛋/幼崽/成体），展示用途标签、相变上下限温度与建议最大质量（带初次使用引导）；在游戏选中格（白色虚线框）精准生成并支持自定义温度、自定义 8 格快捷栏与统一精准撤销；支持单格升温/降温/抽真空、管内液/气/混合/整段连通清理及间歇泉/火山产率与种类编辑器 |
| **工具** | **工具与存档** | 顶部「浮窗」 | **持久化存档快照管理**（自动备份 + 手动多快照列表保存/恢复/删除，非 `7.39`/沙盒存档仅警告提示、**不阻塞写入**）、**卡顿诊断与同格无损合并地面碎片**（含星球负载与镜头跳转）、**游戏内免切窗迷你快捷浮窗**（固定清晰不透明 / 支持暂停与 6 档倍速 / `Alt+~` 显隐 / `Alt+Z` 展开 4 页快捷面板 / `Ctrl+Alt+~` 穿透）、**设置/快捷键/自更新** |
| **工坊** | **实用辅助** | — | **12 / 12 全部就绪**：① 科研与喷泉（**游戏原版图标互动科技树：预案模式 / 存档同名记忆模式 / 多前置独立分线 / 后台自动研发 / 路线清理**、**屏幕中心 30% 智能喷泉提示**）；② 物流与补给（**禁止人力运送**、**高效补给**）；③ 复制人与打印舱（**打印舱方案**、**移民候选重抽**）；④ 实时辅助浮窗（**增强信息卡**、**气体分布浮窗**、**实时地图浮窗**、**自动化信号浮窗**），暗色半透明无白条顶栏、开关持久化与进档自动还原；⑤ 管理与更新（**模组管理器**：统一启用/禁用、调序、检查更新与预设方案切换；**DLC 管理器**：识别全部 7 个官方扩展与装扮包，支持一键启用/关闭并重启生效） |
| **体验** | **顶部状态 + 常驻底部日志 + 全局热键 + 双语引导** | `Alt+~` / `Alt+Z` | 主窗体顶部实时显示游戏/存档状态与常用功能入口，底部常驻紧凑任务日志；支持游戏内无焦点悬浮面板（`Alt+~` 显隐、`Alt+Z` 展开、`Ctrl+Alt+~` 穿透、`Alt+1/2/3` 秒切倍速）、`PopFX` 开关、首次启动 5 页功能引导、设置页实时切换「简体中文 / English」、自动检查更新与一键打开日志目录（开源仓库 `https://github.com/3571949306/ONI-Trainer`） |

## 使用

1. 将单文件成品 **`dist\ONI-Trainer.exe`** 复制到任意 Windows 10/11 64 位电脑的任意目录（支持中文路径，无需附带 DLL 或额外运行库）。
2. 直接双击运行 `ONI-Trainer.exe`（可先开修改器再开游戏，或进存档后再开）。
3. **全自动检测**：修改器会自动检测《缺氧》进程与存档状态：
   - `● 等待启动游戏…` → 未检测到游戏进程
   - `● 游戏已运行，等待进入存档…` → 已连接游戏，等待载入殖民地存档
   - `● 已连接存档 · 功能就绪` → 全部按钮与全局热键立即生效（重载/切换存档会自动重新同步；默认首次修改前自动备份 `.sav.bak`）
4. 任务日志仅保留清晰的任务结果（`[就绪]` / `[状态]` / `[保护]` / `[完成]` / `[失败]` / `[取消]`），每项操作都会等待游戏主线程执行完成后再回报结果。

### 开局种子筛选使用方法（无需先开游戏或进存档）

1. 打开 `dist\ONI-Trainer.exe`，点击顶部「**开局种子筛选**」。
2. 窗口会自动检测本机游戏目录与已安装的 DLC（也可手动增减 DLC 勾选或指定游戏目录）。如果已在游戏新开局界面配置了故事特质或 DLC 混搭，可在游戏停留在主菜单时点击顶部「**读取游戏设置**」一键同步 `storyCode` 与 `mixingCode`。
3. 选择「小行星风格」与「星群」（例如 `经典 → 汪洋星星群 [V-AQU-C]`）；如需保留坐标第 3 段起的完整后缀，也可直接贴入「保留坐标后缀」框。
4. 在左侧选择要定制的小行星（`[初始]`、`[临近]`、`[遥远]`），在右侧勾选希望刷出的特质（支持额外「排除特质」或对 `0~1` 特质星球勾选「要求该行星无特质」）。
5. 点击「**开始后台筛选**」，命中结果会保留在地址栏并自动存入会话历史（点击「**★ 收藏**」可持久保存完整种子信息及全部已生成的交互式地图快照，通过「**历史/收藏**」可离线回载预览并编辑备注）。点「**预览地图**」在主菜单或存档内均可直接生成高清交互式地貌图（支持**导出高清图** PNG）、查看间歇泉真实均产/温度/活跃休眠周期/S-A-B-C 评级，或点「**整星群总览**」批量扫描全星群每一颗小行星。星图预览顶部还提供「**太空星图**」，按种子生成六边形星球与 POI 分布；该功能要求游戏停留在主菜单，暂不支持自定义 DLC 混搭。
6. 点击「**设置**」开启「**启用高级功能**」（默认关闭，配置保存于 `%APPDATA%\ONITrainer\settings.ini`）后，将在主窗口按分类解锁进阶调控控件（如全员满状态、属性/特质编辑、单格温度/抽真空/清管、喷泉编辑、卡顿诊断与快照等），并在筛选器与地图预览解锁高级条件组合（`@category` 通配符、`≥`/`≤`、`距≤`、`产≥`）及纯元素色/温度热力图/PNG 导出。

### 存档安全、资源总账与诊断

- **持久化存档快照**：首次修改前自动备份当前 `.sav`，并在「工具与存档」中管理历史快照（`%APPDATA%\ONITrainer\snapshots\<殖民地>\`，每殖民地最多保留 10 个，支持跨次启动查看、恢复并生成 `.before-restore` 及删除）；存档头仅作风险警告提示，**不再对非 `7.39` 或沙盒存档锁写**。
- **卡顿诊断与同格合并**：主线程只读采样松散物件、生物（含喷气服与飞行生物）、复制人、管道及分星球负载（双击星球跳转镜头），并支持游戏主线程无损同格合并散落物（`Pickupable.TryAbsorb`）。
- **单格建造、清管与撤销**：鼠标格刷物质支持自然固体格（自动保护中子物质、建筑、复制人、生物与植物），管道清理支持仅液管/仅气管/混合及全连通管道分段清理，均带近端历史撤销。
- **资源总账与种子战报**：按地图快照汇总全星群泉/火山/油井/POI 供水与可再生金属/发电产能，并在地图预览支持导出含中文特质筛选条件的种子战报 PNG。

> 关闭修改器时会自动恢复游戏内当前生效的倍速与临时状态并快速退出；同时压力上限、士气加成、士气需求上限、工作效率提速、生存持续锁与无限打印舱的开关会自动记住，下次重新打开游戏进入存档后自动恢复启用。

## 构建与打包

```powershell
.\build.ps1
```

- 需要 MinGW-w64 `g++`（WinLibs）与 Windows 自带 .NET Framework 4.8 `csc.exe`（构建 Mod 还需已安装《缺氧》原版目录以定位 `Managed\*.dll`）。
- 构建脚本同时产出两套形态：
  1. 独立单文件可执行程序：**`dist\ONI-Trainer.exe`**（同步复制到根目录 `ONI-Trainer.exe`，内置 `ONIBridge.dll`、`ONIPreviewHelper.dll`、`ONIWorldGenWorker.exe`），兼容原版 Unity Mono 与 OniMoono（CoreCLR，`Sandbox Off` 模式）。
  2. Steam 创意工坊完全体 Mod：**`dist\mod\ONITrainer\`**（仅包含 `ONITrainerMod.dll`、`mod.yaml`、`mod_info.yaml`、`preview.png`），使用桌面级可拖动/卷起/缩放悬浮窗面板，同时兼容原版游戏与 OniMoono（含 `Sandbox Standard / Strict` 沙盒模式；**注意：游戏启用 Mod 会禁用成就，如需保留成就请使用独立 EXE 版**）：
     - Steam 创意工坊（中英双语统一版）：[ONI-Trainer 缺氧修改器 (In-Game Trainer & QoL Mod)](https://steamcommunity.com/sharedfiles/filedetails/?id=3858103753)
- Mod 版安装、交互与快捷键：
  - 订阅创意工坊后在游戏主菜单「模组 / Mods」勾选启用并重启游戏即可；本地测试可将 `dist\mod\ONITrainer` 复制到 `Documents\Klei\OxygenNotIncluded\mods\Local\ONITrainer`。
  - **自动语言识别**：游戏语言设为简体中文或繁体中文时自动显示简体中文，其余语言自动显示英文。
  - **防误触输入隔离**：打开或悬停 Mod 窗口时会自动拦截鼠标点击、拖拽与滚轮，不会误触下方游戏建筑或缩放视角。
  - **窗口自由拖动与强杀位置记忆**：顶部状态条及全部功能浮窗均可按住顶栏拖动位置；位置变更会即时原子落盘，即使通过结束进程关闭游戏也能记住位置。
  - **首次启动 5 页功能引导**：首次进游自动弹出功能介绍与全功能总览（也可随时在主面板右上点「引导 ?」重开）。
  - **默认快捷键**：`Space` 暂停/继续、`Tab` 循环切换 `1× → 2× → 3× → 1×`（与游戏左上角速度条双向接管同步）、`Alt+~` / `F11` 切换面板、`Alt+Z` 展开/收起顶部快捷栏、`Alt+1/2/3` 切 1×/3×/12× 速度、`F5..F10` 沿用修改器快捷功能。`Alt+~` / `Alt+Z` / `Alt+1/2/3` 为内置键，关闭自定义快捷键后仍可用；自定义键位可改成字母、数字、F 键等，也可清除不用的功能键。

## 文件

- `dist/ONI-Trainer.exe` — **独立单文件成品**（x64，内置 `ONIBridge.dll`、`ONIPreviewHelper.dll` 与 `ONIWorldGenWorker.exe`，复制到其他 Win10/11 电脑可直接运行）
- `ONI-Trainer.exe` — 根目录同步副本
- `dist/mod/ONITrainer/` — **Steam 创意工坊 Mod 成品目录**（`ONITrainerMod.dll`、`mod.yaml`、`mod_info.yaml`、`preview.png`，不含任何 PDB 或临时文件）
- `ONIBridge.dll` / `ONIPreviewHelper.dll` / `ONIWorldGenWorker.exe` — 原生桥接、托管 Helper 与 headless 世界生成宿主（已内嵌到 EXE 中，分发时无需附带）
- `build.ps1` — 一键构建脚本（同时输出独立单文件 EXE 与 Steam 创意工坊 Mod）
- `src/Mod/` — Mod 版全套游戏内界面、双语、引导与持久化源码（`ModL10n.cs`、`ModEntry.cs`、`ModStorage.cs`、`ModUiTheme.cs`、`ModDataDecoders.cs`、`ModGuideWindow.cs`、`ModHost.cs`、`ModManagerWindow.cs`、`ModDlcManagerWindow.cs`、`ModSeedWindow.cs`、`ModTabCommonAndDupes.cs`、`ModTabWorldAndGeysers.cs`、`ModTabWorkshop.cs`、`ModFloatingOverlays.cs`、`ModTabToolsAndSeeds.cs`、`mod.yaml`、`mod_info.yaml`、`preview.png`、`workshop.vdf.example`）
- `src/Trainer/` — C# WinForms 源码（`MainForm.cs`、`OverlayForm.cs`、`OverlayWindowHelper.cs`、`SeedFinderForm.cs`、`SeedFilterPreset.cs`、`WorldGenEngine.cs`、`MapPreviewData.cs`、`StarmapData.cs`、`StarmapForm.cs`、`MapPreviewForm.cs`、`ClusterOverviewForm.cs`、`ResourceLedger.cs`、`ResourceLedgerForm.cs`、`SeedReportPngRenderer.cs`、`SaveSnapshotManager.cs`、`SaveHeaderInspector.cs`、`DiagnosticsForm.cs`、`CommunitySeedForm.cs`、`SeedFavorites.cs`、`SeedHistoryForm.cs`、`DupeSkillForm.cs`、`DupeEditorForm.cs`、`GeyserEditorForm.cs`、`ElementPickerForm.cs`、`CreatureSpawnForm.cs`、`SpeedConfigForm.cs`、`SettingsForm.cs`、`TrainerSettings.cs`、`AppUpdater.cs`、`Bridge.cs`、`Mem.cs`、`Program.cs`、`app.manifest`）、`Ui/`（`UiTheme.cs`、`TrainerL10n.cs`、`UiMessage.cs`、`ConfirmDialog.cs`）、`Assets/`（内置原版科技图标包与离线科技树数据）与 `Features/`（`FeatureRegistry.cs`、`FeatureSettings.cs`、`FeatureRuntime.cs`、`FeaturePage.cs`、`FavoriteResources.cs`、`ResearchPlanStore.cs`、`ResearchQueueService.cs`、`ResearchQueueForm.cs`、`GeyserTooltipService.cs`、`GeyserTooltipForm.cs`、`DupeProfileStore.cs`、`ImmigrantsService.cs`、`ImmigrantsRerollForm.cs`、`DupeProfilesForm.cs`、`LogisticsStore.cs`、`LogisticsService.cs`、`NoManualDeliveryForm.cs`、`EfficientSupplyForm.cs`、`ModManagerService.cs`、`ModManagerForm.cs`、`DlcManagerService.cs`、`DlcManagerForm.cs`、`OverlayData.cs`、`BetterInfoCardsForm.cs`、`GasOverlayForm.cs`、`MapOverlayForm.cs`、`AutomationOverlayForm.cs`）
- `src/PreviewHelper/ONIPreviewHelper.cs` + `CoreClrBridgeHost.cs` — 零游戏编译依赖的进程内组件（同时服务独立 EXE 注入路径与 Mod 进程内 `ModBindMainThread`/`ModExec`/`ModTickFrame` 入口，包含 `ONIP` v2 预览生成、原生六边形星图与 POI 分配、故事/混搭与间歇泉产出评级计算、`ExecMenuThread` 与存档内 `ExecMainThread`/`TickMainThread`、工坊物流/候选重抽与 `ONIG`/`ONIM`/`ONIA` 只读覆盖快照采集）
- `src/Bridge/bridge.cpp` — 原生双运行时桥接助手 DLL 源码（自动检测 Mono `mono-2.0-bdwgc.dll` 或 OniMoono `coreclr.dll` + `hostfxr.dll`，命名管道、`Game.Update` / `PlayerLoop` 主线程同步与全部命令转发）
- `src/Worker/worldgen_worker.cpp` — 无头世界生成工作进程源码
- `STATUS.md` — 逆向事实记录、坑位与验证记录
- `research/` — 逆向期工具与证据（非运行所需）

## 注意

- 运行环境：Windows 10 / 11 64 位（系统内置 .NET Framework 4.x 与 UCRT，无需额外安装运行库）。
- 若游戏以管理员权限运行，请同样右键「以管理员身份运行」修改器。
- 仅供单机自用。请勿用于联机/分享存档或规避付费服务。
