# PackageLogistic-RE
基于 [CheShiqian/PackageLogistic](https://github.com/CheShiqian/PackageLogistic) 维护与增强的戴森球计划模组（已适配游戏版本 `0.10.34+`）。
通过配送物流背包为各类设施提供原材料并回收产物。
可完全避免传送带和分拣器的使用，提高了游戏性能，降低了游戏难度。
## 介绍
- 自动为各生产设施提供原材料，并回收产物至配送物流背包。
- 自动为各物品消耗设施与发电设施（火力发电厂、核聚变电站、人造恒星、射线接收器等）提供原材料与燃料，已适配 `0.10.34+` 新版射线接收器催化剂接口。
- **星环限制模式（默认关闭，可在 `Ctrl + L` 或科技树「星环」页开启）**：
  - 为了防止过于轮椅而增加的略微限制模式，该玩法想法借鉴了另一个戴森球计划模组**「星环」（ProjectOrbitalRing）**。
  - 在行星赤道（纬度 `±5°` 内）架设高度 `≥ 10` 格的传送带即可构筑星环，按传送带等级逐级解锁覆盖经度范围内（全纬度）的能力，拉满 360° 一圈即算星环构筑完成：
    - **星环 I（1级传送带）**：覆盖经度范围内解锁远程收发物品能力。
    - **星环 II（2级传送带）**：覆盖经度范围内解锁无线输电功能（免去电线杆，电量仍由当前星球发电设施承担）。
    - **星环 III（3级传送带）**：覆盖经度范围内自动开采全部矿脉（遵循采矿科技速度与消耗倍率，矿物直接收入物流背包）；若星球拥有水/硫酸海洋，则以满速采集并直接补满物流背包对应格子的当前堆叠上限。
  - 在游戏原版科技树（按 `T` 打开）顶部新增全屏自适应**「星环」全息总控台**标签页：
    - 实时显示当前星球与全星系的星环等级、三级覆盖进度、360° 赤道全息星图与构筑完成状态。
    - 支持**一键自动铺设星环虚影（无人机填充模式）**：按行星原生赤道网格在 10 格高处放置完整闭环传送带预建造虚影，由建造无人机自动取物施工，并支持一键清除未建虚影。
    - 内置**实时电网与无线输电监控**（星球总发电/耗电与余量、主电网供电率、星环无线接管设施数与无线负荷）及**分矿种覆盖与采矿速率清单**（已覆盖矿脉/总矿脉、储量与预计采矿速率）。
- **物品堆叠倍率（可设置，默认开启）**：
  - 默认 `1×`，随玩家**「机舱扩容」**科技等级（0~7 级）线性升级，每级 `+5×`（`1× → 5× → 10× → 15× → 20× → 25× → 30× → 35×`）。
  - 对玩家背包、物流背包、储物箱、战场分析基站等全部容器同步生效（不修改 `ItemProto` 原型，保持成就兼容）。
- **制作和建筑时直接使用物流背包物品（可设置，默认开启）**：
  - 手动制作（`F` 合成器）：自动将物流背包材料纳入可合成数量预测、递归合成判定与实际消耗。
  - 普通建造 / 拖拽建造 / 升级 / 铺设地基：建造栏合并显示普通背包与物流背包数量，普通背包为 0 时也可直接从物流背包建造。
  - 蓝图粘贴与机甲建筑无人机：蓝图预览、地基计算、粘贴消耗及无人机建造虚影均支持直接使用物流背包内的物品。
  - 扣除顺序：优先消耗普通背包，不足时自动从物流背包补充。
- 自动为配送物流背包内的物品喷涂增产剂(可设置)。
- 自动从各储物设施中回收物品至配送物流背包(可设置)。
- 自动向战场分析基站投放无人机(按设置的类型投放)。
- 自动向战场分析基站设置了过滤的输入区格子（蓝色）投放物品，自动从输出区回收物品，支持一键清理禁止掉落物品。
- 自动对机甲物品清单中开启了过滤的格子自动补充物品。
- 向物流站提供或者回收物品：
  - 星际物流运输站: 星际供应开启时向物流背包提交物品，星际需求开启时从物流背包获取物品。
  - 行星物流运输站: 本地供应开启时向物流背包提交物品，本地需求开启时从物流背包获取物品。
- 提供无限物品、无限矿物、无限建筑、无限弹药、无限舰队、无限沙土模式供选择。

## 快捷键
`Ctrl + L`

## 意见和反馈
- 本分支问题反馈：[GitHub Issues](https://github.com/Relief156/PackageLogistic-RE/issues)
- 原项目地址：[CheShiqian/PackageLogistic](https://github.com/CheShiqian/PackageLogistic)

## 安装方法

### 使用Mod管理器（r2modman 本地导入）

1. 前往 [Releases](https://github.com/Relief156/PackageLogistic-RE/releases) 下载最新版本的 `PackageLogistic-x.x.x-fixed.zip`。
2. 打开 r2modman，进入 `Settings` → `Profile` → `Import local mod`，选择下载的 `.zip` 文件导入即可（如之前安装过旧版请先禁用或卸载）。

### 手动安装

请先安装前置 MOD：

+ [BepInEx](https://github.com/BepInEx/BepInEx/releases)

从 [Releases](https://github.com/Relief156/PackageLogistic-RE/releases) 下载 `packageLogistic.dll`，将其放入 `Dyson Sphere Program/BepInEx/plugins/qlvlp-PackageLogistic/`（如文件夹不存在请手动创建）。

## 配置文件
默认路径：`Dyson Sphere Program/BepInEx/config/com.qlvlp.dsp.PackageLogistic.cfg`

---

# PackageLogistic-RE
A maintained and enhanced fork of [CheShiqian/PackageLogistic](https://github.com/CheShiqian/PackageLogistic) updated for Dyson Sphere Program `0.10.34+`.
Provides raw materials to various facilities through the logistics delivery package and recovers products.
Completely eliminates the need for conveyors and sorters, improving game performance and reducing game difficulty.
## Features
- Automatically provides raw materials to production facilities and recovers products to the delivery package.
- Automatically provides fuel and materials to power generators (Thermal Power Plants, Mini Fusion Power Plants, Artificial Stars, Ray Receivers) and other consumption facilities — fixed and adapted for DSP `0.10.34+` catalyst APIs.
- **Star Ring Restriction Mode (off by default, toggleable in `Ctrl + L` or the Tech Tree "星环" tab)**:
  - An optional light restriction mode added to keep gameplay from feeling overly overpowered; this concept is inspired by another Dyson Sphere Program mod, **星环 (ProjectOrbitalRing)**.
  - Build belts along a planet's equator (within `±5°` latitude) at height `≥ 10` to construct a Star Ring; completing a full `360°` loop marks the Star Ring constructed:
    - **Star Ring I (Mk.I Belt)**: enables remote item logistics across covered longitudes (all latitudes).
    - **Star Ring II (Mk.II Belt)**: adds wireless power distribution across covered longitudes (no power poles needed; power is still supplied by the planet's generators).
    - **Star Ring III (Mk.III Belt)**: adds automatic mining of all veins within covered longitudes (respects mining speed & consumption tech; ores go directly into the delivery package), plus max-speed ocean extraction (Water / Sulfuric Acid) that instantly tops up the corresponding delivery package stack to its current cap.
  - Adds a full-screen **星环 (Star Ring) Console** tab directly inside the in-game Tech Tree (`T`), displaying current level, tier coverage progress bars, a live `360°` equatorial holographic radar, **one-click drone-filled equatorial prebuild auto-paving**, live **planet power / wireless load telemetry**, and a per-mineral **vein coverage & auto-mining rate manifest**.
- **Direct Crafting & Building from Delivery Package (configurable, enabled by default)**:
  - Hand-crafting (`F` Replicator): includes delivery package items in craftable count prediction, recursive sub-recipe checks, and material consumption.
  - Building / Drag-building / Upgrading / Terraforming (Foundations): build bar displays combined inventory + delivery package counts and allows building directly even when the main inventory has 0.
  - Blueprint Pasting & Mecha Construction Drones: blueprint inspection, foundation calculations, pasting, and mecha drone construction all automatically pull from the delivery package.
  - Consumption order: uses the main inventory first, then automatically draws any shortfall from the delivery package.
- Automatically applies proliferator spray to items in the delivery package (configurable).
- Automatically recovers items to the delivery package from storage boxes and tanks (configurable).
- Automatically deploys drones to Battlefield Analysis Bases (according to the configured type).
- Automatically deposits items into filtered input slots (blue) at Battlefield Analysis Bases, recovers items from output slots, and supports clearing banned drop items.
- Automatically replenishes items in filtered slots in the mecha inventory.
- Provides or recovers items to/from logistics stations:
  - Interstellar Logistics Station: submits items to the delivery package when remote supply is enabled, and retrieves items when remote demand is enabled.
  - Planetary Logistics Station: submits items to the delivery package when local supply is enabled, and retrieves items when local demand is enabled.
- Provides optional infinite items, veins, buildings, ammo, fleet, and soil pile modes.

## Shortcut
`Ctrl + L`

## Feedback
- Issues for this fork: [GitHub Issues](https://github.com/Relief156/PackageLogistic-RE/issues)
- Upstream repository: [CheShiqian/PackageLogistic](https://github.com/CheShiqian/PackageLogistic)

## Installation

### Using Mod Manager (r2modman local import)

1. Download the latest `PackageLogistic-x.x.x-fixed.zip` from [Releases](https://github.com/Relief156/PackageLogistic-RE/releases).
2. Open r2modman → `Settings` → `Profile` → `Import local mod`, and select the downloaded `.zip` file (disable or remove any older version first).

### Manual Installation

Install the prerequisite mod first:

+ [BepInEx](https://github.com/BepInEx/BepInEx/releases)

Download `packageLogistic.dll` from [Releases](https://github.com/Relief156/PackageLogistic-RE/releases) and place it into `Dyson Sphere Program/BepInEx/plugins/qlvlp-PackageLogistic/` (create the folder if it does not exist).

## Configuration File
Default path: `Dyson Sphere Program/BepInEx/config/com.qlvlp.dsp.PackageLogistic.cfg`
