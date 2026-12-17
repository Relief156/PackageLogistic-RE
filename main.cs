using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Threading;
using UnityEngine;

namespace PackageLogistic
{
    [BepInPlugin(GUID, NAME, VERSION)]
    public class PackageLogistic : BaseUnityPlugin
    {
        public const string GUID = "com.qlvlp.dsp.PackageLogistic";
        public const string NAME = "PackageLogistic";
        public const string VERSION = "1.2.1";

        internal static PackageLogistic Instance;
        internal static readonly object deliveryLock = new object();
        private Harmony harmony;
        private double starRingMineTimer = 0.0;

        private ConfigEntry<bool> autoSpray;
        private ConfigEntry<bool> costProliferator;
        private ConfigEntry<bool> infVeins;
        private ConfigEntry<bool> infItems;
        private ConfigEntry<bool> infSand;
        private ConfigEntry<bool> infBuildings;
        private ConfigEntry<bool> useStorege;
        private ConfigEntry<KeyboardShortcut> hotKey;
        internal ConfigEntry<bool> enableMod;
        private ConfigEntry<bool> autoReplenishPackage;
        private ConfigEntry<bool> autoReplenishTPPFuel;
        internal ConfigEntry<bool> useDeliveryForCraftAndBuild;
        internal ConfigEntry<bool> enableStackMultiplier;
        internal ConfigEntry<bool> starRingMode;

        private HashSet<int> battleBaseStorgeIDs;

        private DeliveryPackage deliveryPackage;
        private Dictionary<int, int> deliveryPackageItems = new Dictionary<int, int>(); //<itemId,deliveryPackage.grids Index>
        private readonly List<KeyValuePair<int, int>> proliferators = new List<KeyValuePair<int, int>>();
        private readonly Dictionary<int, int> incPool = new Dictionary<int, int>()
        {
            {1141, 0 },
            {1142, 0 },
            {1143, 0 }
        };

        private readonly Dictionary<string, bool> taskState = new Dictionary<string, bool>();

        private int stackSize = 0;
        private const float hydrogenThreshold = 0.6f;

        private bool showGUI = false;
        private Rect windowRect = new Rect(700, 180, 520, 590);
        private readonly Texture2D windowTexture = new Texture2D(10, 10);
        private int selectedPanel = 0;

        private readonly Dictionary<int, string> fuelOptions = new Dictionary<int, string>();
        private ConfigEntry<int> fuelId;
        private int selectedFuelIndex;

        private ConfigEntry<bool> infFleet;
        private ConfigEntry<bool> infAmmo;
        readonly Dictionary<EAmmoType, List<int>> ammos = new Dictionary<EAmmoType, List<int>>();

        void Start()
        {
            Instance = this;
            hotKey = Config.Bind("窗口快捷键", "Key", new KeyboardShortcut(KeyCode.L, KeyCode.LeftControl));
            enableMod = Config.Bind<Boolean>("配置", "EnableMod", true, "启用MOD");
            autoReplenishPackage = Config.Bind<Boolean>("配置", "autoReplenishPackage", true, "自动补充背包中开启过滤的物品（鼠标中键点击格子即可开启过滤）");
            useDeliveryForCraftAndBuild = Config.Bind<Boolean>("配置", "UseDeliveryForCraftAndBuild", true, "制作和建筑时可直接使用物流背包内的物品");
            enableStackMultiplier = Config.Bind<Boolean>("配置", "EnableStackMultiplier", true, "物品堆叠倍率（默认开启）：默认1倍，随机舱扩容等级(0~7级)每级+5倍（最高35倍），全容器生效且不影响成就");
            starRingMode = Config.Bind<Boolean>("配置", "StarRingMode", false, "星环限制模式（默认关闭）：仅赤道10格高及以上传送带覆盖经度范围启用远程物流(1级)、无线输电(2级)、自动采矿(3级)");
            autoSpray = Config.Bind<Boolean>("配置", "AutoSpray", true, "自动喷涂。自动对物流背包和星际运输站内的其它物品进行喷涂");
            costProliferator = Config.Bind<Boolean>("配置", "CostProliferator", true, "消耗增产剂。自动喷涂时消耗背包或星际物流站里的增产剂");
            infItems = Config.Bind<Boolean>("配置", "InfItems", false, "无限物品。物流背包和星际运输站内所有物品无限数量（无法获取成就）");
            infVeins = Config.Bind<Boolean>("配置", "InfVeins", false, "无限矿物。物流背包和星际运输站内所有矿物无限数量");
            infBuildings = Config.Bind<Boolean>("配置", "InfBuildings", false, "无限建筑。物流背包和星际运输站内所有建筑无限数量");
            infSand = Config.Bind<Boolean>("配置", "InfSand", false, "无限沙土。沙土无限数量（固定为1G）");
            useStorege = Config.Bind<Boolean>("配置", "useStorege", true, "从储物箱和储液罐回收物品");

            autoReplenishTPPFuel = Config.Bind<Boolean>("配置", "autoReplenishTPPFuel", true, "自动为火力发电站补充燃料");
            fuelId = Config.Bind<int>("配置", "fuelId", 0, "火力发电站燃料ID\n" +
                "0:自动选择，精炼油和氢储量超60%时，谁多使用谁，否则使用煤，可防止原油裂解反应阻塞\n" +
                "1006:煤, 1109:石墨, 1007:原油, 1114:精炼油, 1120:氢气, 1801:氢燃料棒, 1011:可燃冰\n" +
                "5206:能量碎片, 1128:燃烧单元, 1030:木材, 1031:植物燃料");
            fuelOptions.Add(0, "自动");
            fuelOptions.Add(1006, "煤");
            fuelOptions.Add(1109, "石墨");
            fuelOptions.Add(1007, "原油");
            fuelOptions.Add(1114, "精炼油");
            fuelOptions.Add(1120, "氢气");
            fuelOptions.Add(1801, "氢燃料棒");
            fuelOptions.Add(1011, "可燃冰");
            fuelOptions.Add(5206, "能量碎片");
            fuelOptions.Add(1128, "燃烧单元");
            fuelOptions.Add(1030, "木材");
            fuelOptions.Add(1031, "植物燃料");
            selectedFuelIndex = fuelOptions.Keys.ToList().FindIndex(id => id == fuelId.Value);
            if (selectedFuelIndex < 0)
            {
                selectedFuelIndex = 0;
            }

            proliferators.Add(new KeyValuePair<int, int>(1143, 4));  //增产剂MK.III
            proliferators.Add(new KeyValuePair<int, int>(1142, 2));  //增产剂MK.II
            proliferators.Add(new KeyValuePair<int, int>(1141, 1));  //增产剂MK.I

            windowTexture.SetPixels(Enumerable.Repeat(new Color(0, 0, 0, 1), 100).ToArray());
            windowTexture.Apply();

            infAmmo = Config.Bind<Boolean>("配置", "InfAmmo", false, "无限弹药。物流背包和星际运输站内弹药无限数量");
            infFleet = Config.Bind<Boolean>("配置", "infFleet", false, "无限舰队。物流背包和星际运输站内无人机与战舰无限数量");
            ammos.Add(EAmmoType.Bullet, new List<int> { 1603, 1602, 1601 });
            ammos.Add(EAmmoType.Missile, new List<int> { 1611, 1610, 1609 });
            ammos.Add(EAmmoType.Cannon, new List<int> { 1606, 1605, 1604 });
            ammos.Add(EAmmoType.Plasma, new List<int> { 1608, 1607 });
            ammos.Add(EAmmoType.EMCapsule, new List<int> { 1613, 1612 });

            harmony = new Harmony(GUID);
            harmony.PatchAll(typeof(DeliveryCraftBuildPatches));
            harmony.PatchAll(typeof(StackMultiplierPatches));
            harmony.PatchAll(typeof(StarRingPowerPatches));
            harmony.PatchAll(typeof(StarRingTechTreeUI));

            new Thread(() =>
            {
                // Logger.LogInfo("PackageLogistic start!");
                while (true)
                {
                    DateTime startTime = DateTime.Now;
                    try
                    {
                        if (GameMain.instance == null || GameMain.instance.isMenuDemo || GameMain.isPaused || !GameMain.isRunning || GameMain.data == null)
                        {
                            // Logger.LogDebug("Game is not running!");
                            continue;
                        }

                        if (enableMod.Value)
                        {
                            if (infSand.Value && GameMain.mainPlayer.sandCount != 1000000000)
                            {
                                Traverse.Create(GameMain.mainPlayer).Property("sandCount").SetValue(1000000000);
                            }

                            deliveryPackage = GameMain.mainPlayer.deliveryPackage;
                            CreateDeliveryPackageItemIndex();
                            CheckTech();
                            StarRingManager.RefreshAllPlanetsIfNeeded();

                            FindbattleBaseStorges();
                            taskState["ProcessBattleBase"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessBattleBase, taskState);
                            if (useStorege.Value)
                            {
                                taskState["ProcessStorage"] = false;
                                ThreadPool.QueueUserWorkItem(ProcessStorage, taskState);
                            }

                            taskState["ProcessAssembler"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessAssembler, taskState);
                            taskState["ProcessMiner"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessMiner, taskState);
                            taskState["ProcessPowerGenerator"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessPowerGenerator, taskState);
                            taskState["ProcessPowerExchanger"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessPowerExchanger, taskState);
                            taskState["ProcessSilo"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessSilo, taskState);
                            taskState["ProcessEjector"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessEjector, taskState);
                            taskState["ProcessLab"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessLab, taskState);
                            taskState["ProcessTurret"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessTurret, taskState);
                            if (autoReplenishPackage.Value)
                            {
                                taskState["ProcessPackage"] = false;
                                ThreadPool.QueueUserWorkItem(ProcessPackage, taskState);
                            }
                            taskState["ProcessTransport"] = false;
                            ThreadPool.QueueUserWorkItem(ProcessTransport, taskState);

                            Thread.Sleep(10);
                            var keys = new List<string>(taskState.Keys);
                            string key = "";
                            while (true)
                            {
                                bool finish = true;
                                DateTime now = DateTime.Now;
                                for (int i = 0; i < keys.Count; i++)
                                {
                                    if (taskState[keys[i]] == false)
                                    {
                                        key = keys[i];
                                        finish = false;
                                        break;
                                    }
                                }
                                if ((now - startTime).TotalMilliseconds >= 1000)
                                {
                                    // Logger.LogError(string.Format("{0} cost time >= 1000 ms", key));
                                    break;
                                }
                                if (finish)
                                    break;
                                else
                                    Thread.Sleep(10);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        // Logger.LogError("PackageLogistic exception!");
                        // Logger.LogError(ex.ToString());
                    }
                    finally
                    {
                        DateTime endTime = DateTime.Now;
                        double cost = (endTime - startTime).TotalMilliseconds;
                        // Logger.LogDebug(string.Format("loop cost:{0}", cost));
                    }
                }
            }).Start();
        }

        void OnDestroy()
        {
            StackMultiplierSystem.ResetToVanilla();
            if (harmony != null)
            {
                harmony.UnpatchSelf();
            }
        }

        void Update()
        {
            if (hotKey.Value.IsDown())
            {
                showGUI = !showGUI;
            }
        }

        void FixedUpdate()
        {
            StackMultiplierSystem.TickOnMainThread();
            if (StarRingManager.IsStarRingModeActive())
            {
                starRingMineTimer += Time.fixedDeltaTime;
                if (starRingMineTimer >= 0.25)
                {
                    double dt = starRingMineTimer;
                    starRingMineTimer = 0.0;
                    StarRingManager.TickAutoMiningOnMainThread(dt);
                }
            }
            else
            {
                starRingMineTimer = 0.0;
            }
        }

        void OnGUI()
        {
            if (showGUI)
            {
                GUI.DrawTexture(windowRect, windowTexture);
                windowRect = GUI.Window(0, windowRect, WindowFunction, string.Format("{0} {1}", NAME, VERSION));
            }
        }

        //设置界面UI
        void WindowFunction(int windowID)
        {
            string[] panels = new string[] { "主选项", "物品", "战斗" };
            selectedPanel = GUILayout.Toolbar(selectedPanel, panels);
            switch (selectedPanel)
            {
                case 0:
                    MainPanel(); break;
                case 1:
                    ItemPanel(); break;
                case 2:
                    FightPanel(); break;
            }
            GUI.DragWindow();
        }

        void MainPanel()
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label("启用或停止MOD运行");
            bool newEnableMod = GUILayout.Toggle(enableMod.Value, "启用MOD");
            if (newEnableMod != enableMod.Value)
            {
                enableMod.Value = newEnableMod;
                StackMultiplierSystem.MarkDirty();
            }

            GUILayout.Space(10);
            GUILayout.Label("自动补充背包中开启过滤的物品");
            autoReplenishPackage.Value = GUILayout.Toggle(autoReplenishPackage.Value, "自动补充");

            GUILayout.Space(10);
            useDeliveryForCraftAndBuild.Value = GUILayout.Toggle(useDeliveryForCraftAndBuild.Value, "制作、建筑与快速升级时直接使用物流背包物品");

            GUILayout.Space(10);
            bool newStackMult = GUILayout.Toggle(enableStackMultiplier.Value, "物品堆叠倍率（默认1倍，随机舱扩容每级+5倍，最高35倍）");
            if (newStackMult != enableStackMultiplier.Value)
            {
                enableStackMultiplier.Value = newStackMult;
                StackMultiplierSystem.MarkDirty();
            }
            int capLv = StackMultiplierSystem.GetInventoryCapacityLevel();
            int curMult = StackMultiplierSystem.GetTargetMultiplier();
            GUILayout.Label(string.Format("当前机舱扩容：Lv.{0} / 7  |  生效堆叠倍率：{1}×（全容器生效，不影响成就）", capLv, curMult));

            GUILayout.Space(10);
            bool newStarRing = GUILayout.Toggle(starRingMode.Value, "星环限制模式（赤道≥10格高传送带覆盖经度生效）");
            if (newStarRing != starRingMode.Value)
            {
                starRingMode.Value = newStarRing;
                StarRingManager.RefreshAllPlanetsIfNeeded(true);
            }
            if (GameMain.localPlanet != null)
            {
                PlanetStarRingData sr = StarRingManager.GetSnapshot(GameMain.localPlanet.id);
                if (sr != null && !sr.isGasGiant)
                {
                    string statusTag = sr.IsConstructed ? "★星环构筑完成" : "未满圈";
                    GUILayout.Label(string.Format("当前星球星环[{0}]：Lv.{1} ({2}) | 1级:{3:F0}% 2级:{4:F0}% 3级:{5:F0}%（按T→星环查看详情）",
                        sr.planetName,
                        sr.CompletedLevel > 0 ? sr.CompletedLevel : sr.ActiveMaxTier,
                        statusTag,
                        sr.Lv1Progress * 100f,
                        sr.Lv2Progress * 100f,
                        sr.Lv3Progress * 100f));
                }
                else
                {
                    GUILayout.Label("星环科技树：按 T 打开科技树顶部「星环」标签页查看覆盖进度");
                }
            }

            GUILayout.Space(12);
            GUILayout.Label("自动对物流背包内的物品进行喷涂");
            GUILayout.BeginHorizontal();
            autoSpray.Value = GUILayout.Toggle(autoSpray.Value, "自动喷涂");
            costProliferator.Value = GUILayout.Toggle(costProliferator.Value, "消耗增产剂");
            GUILayout.EndHorizontal();

            GUILayout.Space(15);
            useStorege.Value = GUILayout.Toggle(useStorege.Value, "从储物箱和储液罐回收物品");

            GUILayout.Space(15);
            autoReplenishTPPFuel.Value = GUILayout.Toggle(autoReplenishTPPFuel.Value, "自动为火力发电厂补充燃料");
            if (autoReplenishTPPFuel.Value)
            {
                selectedFuelIndex = GUILayout.SelectionGrid(selectedFuelIndex, fuelOptions.Values.ToArray(), 4, GUI.skin.toggle);
                fuelId.Value = fuelOptions.Keys.ToArray()[selectedFuelIndex];
            }

            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        void ItemPanel()
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label("物流背包内所有建筑无限数量");
            infBuildings.Value = GUILayout.Toggle(infBuildings.Value, "无限建筑");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内所有矿物无限数量");
            infVeins.Value = GUILayout.Toggle(infVeins.Value, "无限矿物");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内所有物品无限数量(无法获取成就)");
            infItems.Value = GUILayout.Toggle(infItems.Value, "无限物品");

            GUILayout.Space(15);
            GUILayout.Label("沙土无限数量（固定为1G）");
            infSand.Value = GUILayout.Toggle(infSand.Value, "无限沙土");

            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        void FightPanel()
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label("物流背包内所有弹药无限数量");
            infAmmo.Value = GUILayout.Toggle(infAmmo.Value, "无限弹药");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内无人机与战舰无限数量");
            infFleet.Value = GUILayout.Toggle(infFleet.Value, "无限舰队");

            GUILayout.Space(15);
            if (GUILayout.Button(new GUIContent("清理战场分析基站", "设置不掉落的物品将被丢弃"), GUILayout.Width(150)))
            {
                ClearBattleBase();
            }
            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        void CheckTech()
        {
            // Logger.LogDebug("CheckTech");

            if (GameMain.history.TechUnlocked(2307) && deliveryPackage.colCount < 5)
            {
                deliveryPackage.colCount = 5;
                deliveryPackage.NotifySizeChange();
            }
            else if (GameMain.history.TechUnlocked(2304) && deliveryPackage.colCount < 4)
            {
                deliveryPackage.colCount = 4;
                deliveryPackage.NotifySizeChange();
            }
            else if (!GameMain.history.TechUnlocked(1608) && deliveryPackage.colCount < 3 || !deliveryPackage.unlocked)
            {
                deliveryPackage.colCount = 3;
                if (!deliveryPackage.unlocked)
                    deliveryPackage.unlocked = true;
                deliveryPackage.NotifySizeChange();
            }

            if (GameMain.history.TechUnlocked(2307))
            {
                stackSize = 5000;
                if (GameMain.mainPlayer.package.size < 160)
                    GameMain.mainPlayer.package.SetSize(160);

            }
            else if (GameMain.history.TechUnlocked(2306))
            {
                stackSize = 4000;
                if (GameMain.mainPlayer.package.size < 150)
                    GameMain.mainPlayer.package.SetSize(150);

            }
            else if (GameMain.history.TechUnlocked(2305))
            {
                stackSize = 3000;
                if (GameMain.mainPlayer.package.size < 140)
                    GameMain.mainPlayer.package.SetSize(140);
            }
            else if (GameMain.history.TechUnlocked(2304))
            {
                stackSize = 2000;
                if (GameMain.mainPlayer.package.size < 130)
                    GameMain.mainPlayer.package.SetSize(130);
            }
            else if (GameMain.history.TechUnlocked(2303))
            {
                stackSize = 1000;
                if (GameMain.mainPlayer.package.size < 120)
                    GameMain.mainPlayer.package.SetSize(120);
            }
            else if (GameMain.history.TechUnlocked(2302))
            {
                stackSize = 500;
                if (GameMain.mainPlayer.package.size < 110)
                    GameMain.mainPlayer.package.SetSize(110);
            }
            else if (GameMain.history.TechUnlocked(2301))
            {
                stackSize = 400;
                if (GameMain.mainPlayer.package.size < 100)
                    GameMain.mainPlayer.package.SetSize(100);
            }
            else
            {
                stackSize = 300;
                if (GameMain.mainPlayer.package.size < 90)
                    GameMain.mainPlayer.package.SetSize(90);
            }

            if (GameMain.history.TechUnlocked(3510))
            {
                GameMain.history.remoteStationExtraStorage = 40000;
            }
            else if (GameMain.history.TechUnlocked(3509))
            {
                GameMain.history.remoteStationExtraStorage = 15000;
            }
        }

        // 创建物流背包内物品索引，按照配置对物品的数量进行调整，并对背包内物品进行增产剂喷涂
        void CreateDeliveryPackageItemIndex()
        {
            // Logger.LogDebug("CreateDeliveryPackageItemIndex");
            lock (deliveryLock)
            {
                Dictionary<int, int> newIndex = new Dictionary<int, int>();
                for (int index = 0; index < deliveryPackage.gridLength; index++)
                {
                    int gid = deliveryPackage.grids[index].itemId;
                    if (gid > 0)
                    {
                        newIndex[gid] = index;
                    }
                }
                deliveryPackageItems = newIndex;

                for (int index = 0; index < deliveryPackage.gridLength; index++)
                {
                    DeliveryPackage.GRID grid = deliveryPackage.grids[index];
                    int max_count = Math.Min(grid.recycleCount, grid.stackSizeModified);
                    if (grid.itemId > 0)
                    {
                        ItemProto item = LDB.items.Select(grid.itemId);
                        int targetStack = StackMultiplierSystem.GetScaledStackSize(item, StackMultiplierSystem.GetTargetMultiplier());
                        if (deliveryPackage.grids[index].stackSize != targetStack)
                        {
                            deliveryPackage.grids[index].stackSize = targetStack;
                        }
                        max_count = Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified);

                        if (infItems.Value)  // 无限物品模式
                        {
                            deliveryPackage.grids[index].count = max_count;
                        }
                        else
                        {
                            if (infVeins.Value && IsVein(grid.itemId))  //无限矿物模式
                            {
                                // 在无限矿物模式下，为防止氢溢出导致原油裂解反应阻塞，氢储量百分比设置为blockThreshold
                                if (grid.itemId == 1120)
                                {
                                    max_count = (int)(max_count * hydrogenThreshold);
                                }
                                deliveryPackage.grids[index].count = max_count;
                            }
                            if (infBuildings.Value && item.CanBuild)  //无限建筑模式
                            {
                                deliveryPackage.grids[index].count = max_count;
                            }
                            if (infAmmo.Value && item.isAmmo)   //无限弹药模式
                            {
                                deliveryPackage.grids[index].count = max_count;
                            }
                            if (infFleet.Value && item.isFighter)  //无限舰队模式
                            {
                                deliveryPackage.grids[index].count = max_count;
                            }
                        }

                        SprayDeliveryPackageItem(index);
                    }
                }
            }
        }

        void FindbattleBaseStorges()
        {
            // Logger.LogDebug("FindbattleBaseStorges");
            battleBaseStorgeIDs = new HashSet<int>();
            for (int pIndex = GameMain.data.factories.Length - 1; pIndex >= 0; pIndex--)
            {
                PlanetFactory pf = GameMain.data.factories[pIndex];
                if (pf == null) continue;
                for (int bIndex = pf.defenseSystem.battleBases.buffer.Length - 1; bIndex >= 0; bIndex--)
                {
                    BattleBaseComponent bbc = pf.defenseSystem.battleBases.buffer[bIndex];
                    if (bbc == null) continue;
                    battleBaseStorgeIDs.Add(bbc.storageId);
                }
            }
        }

        bool HasItem(int itemId)
        {
            if (deliveryPackageItems.ContainsKey(itemId) && deliveryPackage.grids[deliveryPackageItems[itemId]].count > 0)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        static bool IsVein(int itemId)
        {
            int[] items = new int[] { 1000, 1116, 1120, 1121 };  // 水，硫酸，氢，重氢
            if (items.Contains(itemId) || LDB.veins.GetVeinTypeByItemId(itemId) != EVeinType.None)
            {
                return true;
            }
            else
            {
                return false;
            }
        }



        // 对物流背包内物品（建筑物除外）进行增产剂喷涂，优先使用高阶增产剂。
        void SprayDeliveryPackageItem(int index)
        {
            if (!autoSpray.Value)
                return;
            DeliveryPackage.GRID grid = deliveryPackage.grids[index];
            if (grid.itemId <= 0 || grid.count <= 0)
                return;
            if (grid.itemId == 1141 || grid.itemId == 1142 || grid.itemId == 1143)
            {
                deliveryPackage.grids[index].inc = deliveryPackage.grids[index].count * 4;
                return;
            }
            ItemProto item = LDB.items.Select(grid.itemId);
            if (item.CanBuild || item.isFighter)
                return;
            if (!costProliferator.Value && grid.inc < grid.count * 4)
            {
                deliveryPackage.grids[index].inc = grid.count * 4;
                return;
            }

            foreach (var proliferator in proliferators)
            {
                int expectInc = grid.count * proliferator.Value - grid.inc;
                if (expectInc <= 0)
                    break;
                int realInc = GetInc(proliferator.Key, expectInc);
                if (realInc > 0)
                {
                    deliveryPackage.grids[index].inc += realInc;
                }
            }
        }

        //处理物流运输站的供应和需求。
        //星际物流运输站: 星际供应开启时向物流背包提交物品，星际需求开启时从物流背包获取物品
        //行星物流运输站: 本地供应开启时向物流背包提交物品，本地需求开启时从物流背包获取物品
        void ProcessTransport(object state)
        {
            // Logger.LogDebug("ProcessTransport");
            try
            {
                for (int i = GameMain.data.factories.Length - 1; i >= 0; --i)
                {
                    PlanetFactory factory = GameMain.data.factories[i];
                    if (factory != null)
                    {
                        foreach (StationComponent stationComponent in factory.transport.stationPool)
                        {
                            if(stationComponent == null || stationComponent.id <= 0 || stationComponent.isCollector || stationComponent.isVeinCollector) { continue; }
                            if (!StarRingManager.IsEntityCovered(factory, stationComponent.entityId, 1)) { continue; }
                            for (int j = stationComponent.storage.Length - 1; j >= 0; --j)
                            {
                                StationStore stationStore = stationComponent.storage[j];
                                if (stationStore.itemId <= 0) { continue; }

                                bool supply = false;
                                bool demand = false;
                                if (stationComponent.isStellar) //星际物流运输站
                                {
                                    supply = stationStore.remoteLogic == ELogisticStorage.Supply;
                                    demand = stationStore.remoteLogic == ELogisticStorage.Demand;
                                }
                                else //行星物流运输站
                                {
                                    supply = stationStore.localLogic == ELogisticStorage.Supply;
                                    demand = stationStore.localLogic == ELogisticStorage.Demand;
                                }
                                if (supply && stationStore.count > 0)
                                {
                                    int[] result = AddItem(stationStore.itemId, stationStore.count, stationStore.inc, false);
                                    stationComponent.storage[j].count -= result[0];
                                    stationComponent.storage[j].inc -= result[1];
                                }
                                if (demand)
                                {
                                    int count = stationStore.max - stationStore.localOrder - stationStore.remoteOrder - stationStore.count;
                                    if (count > 0)
                                    {
                                        int[] result = TakeItem(stationStore.itemId, count);
                                        stationComponent.storage[j].count += result[0];
                                        stationComponent.storage[j].inc += result[1];
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessTransport"] = true;
            }
        }


        //仓储设备（储物箱，储液罐, 非战场分析基站）
        void ProcessStorage(object state)
        {
            // Logger.LogDebug("ProcessStorage");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {

                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;

                    foreach (StorageComponent sc in pf.factoryStorage.storagePool)
                    {
                        if (sc == null || sc.isEmpty || battleBaseStorgeIDs.Contains(sc.id)) continue;
                        if (!StarRingManager.IsEntityCovered(pf, sc.entityId, 1)) continue;
                        for (int i = sc.grids.Length - 1; i >= 0; i--)
                        {
                            StorageComponent.GRID grid = sc.grids[i];
                            if (grid.itemId <= 0 || grid.count <= 0) continue;
                            int[] result = AddItem(grid.itemId, grid.count, grid.inc, false);
                            if (result[0] != 0)
                            {
                                sc.grids[i].count -= result[0];
                                sc.grids[i].inc -= result[1];
                                if (sc.grids[i].count <= 0)
                                {
                                    sc.grids[i].itemId = sc.grids[i].filter;
                                }
                            }
                        }
                        sc.NotifyStorageChange();
                    }


                    for (int i = pf.factoryStorage.tankPool.Length - 1; i >= 0; --i)
                    {
                        TankComponent tc = pf.factoryStorage.tankPool[i];
                        if (tc.id == 0 || tc.fluidId == 0 || tc.fluidCount == 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, tc.entityId, 1)) continue;
                        int[] result = AddItem(tc.fluidId, tc.fluidCount, tc.fluidInc, false);
                        pf.factoryStorage.tankPool[i].fluidCount -= result[0];
                        pf.factoryStorage.tankPool[i].fluidInc -= result[1];
                        if (pf.factoryStorage.tankPool[i].fluidCount <= 0)
                        {
                            pf.factoryStorage.tankPool[i].fluidId = 0;
                            pf.factoryStorage.tankPool[i].fluidInc = 0;
                        }
                    }

                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessStorage"] = true;
            }

        }


        //熔炉、制造台、原油精炼厂、化工厂、粒子对撞机
        void ProcessAssembler(object state)
        {
            // Logger.LogDebug("ProcessAssembler");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    foreach (AssemblerComponent ac in pf.factorySystem.assemblerPool)
                    {
                        if (ac.id <= 0 || ac.recipeId <= 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, ac.entityId, 1)) continue;
                        int[] products = ac.recipeExecuteData.products;
                        for (int i = products.Length - 1; i >= 0; i--)
                        {
                            if (ac.produced[i] > 0)
                                ac.produced[i] -= AddItem(products[i], ac.produced[i], 0)[0];
                        }
                        int[] requires = ac.recipeExecuteData.requires;
                        int[] requireCounts = ac.recipeExecuteData.requireCounts;
                        for (int i = requires.Length - 1; i >= 0; i--)
                        {
                            int expectCount = Math.Max(requireCounts[i] * 5 - ac.served[i], 0);
                            if (expectCount > 0)
                            {
                                int[] result = TakeItem(requires[i], expectCount);
                                ac.served[i] += result[0];
                                ac.incServed[i] += result[1];
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessAssembler"] = true;
            }

        }


        // 采矿机、大型采矿机、抽水站、原油萃取站、轨道采集器
        void ProcessMiner(object state)
        {
            // Logger.LogDebug("ProcessMiner");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;

                    for (int i = pf.factorySystem.minerPool.Length - 1; i >= 0; i--)
                    {
                        MinerComponent mc = pf.factorySystem.minerPool[i];
                        if (mc.id <= 0 || mc.productId <= 0 || mc.productCount <= 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, mc.entityId, 1)) continue;
                        int[] result = AddItem(mc.productId, mc.productCount, 0, false);
                        pf.factorySystem.minerPool[i].productCount -= result[0];
                    }

                    //大型矿机，轨道采集器
                    foreach (StationComponent sc in pf.transport.stationPool)
                    {
                        if (sc == null || sc.id <= 0) { continue; }
                        if (sc.isStellar && sc.isCollector)  //轨道采集器
                        {
                            for (int i = sc.storage.Length - 1; i >= 0; i--)
                            {
                                StationStore ss = sc.storage[i];
                                if (ss.itemId <= 0 || ss.count <= 0 || ss.remoteLogic != ELogisticStorage.Supply)
                                    continue;

                                int[] result;
                                result = AddItem(ss.itemId, ss.count, 0, false);
                                sc.storage[i].count -= result[0];
                            }
                        }
                        else if (sc.isVeinCollector)  // 大型采矿机
                        {
                            if (!StarRingManager.IsEntityCovered(pf, sc.entityId, 1))
                                continue;
                            StationStore ss = sc.storage[0];
                            if (ss.itemId <= 0 || ss.count <= 0 || ss.localLogic != ELogisticStorage.Supply)
                                continue;

                            int[] result = AddItem(ss.itemId, ss.count, 0, false);
                            sc.storage[0].count -= result[0];
                        }
                    }
                }

            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            taskState["ProcessMiner"] = true;
        }

        //火力发电厂燃料选择
        int ThermalPowerPlantFuel()
        {
            // Logger.LogDebug("thermalPowerPlantFuel");
            if (fuelId.Value != 0 && HasItem(fuelId.Value))  //手动选择燃料
            {
                return fuelId.Value;
            }
            //自动模式下精炼油和氢超60%时，谁多使用谁，否则使用煤
            float p_1114 = 0.0f;
            float p_1120 = 0.0f;
            float max1114 = 1, max1120 = 1;
            float count1114 = 0, count1120 = 0;
            if (deliveryPackageItems.ContainsKey(1114))
            {
                var grid = deliveryPackage.grids[deliveryPackageItems[1114]];
                max1114 += grid.stackSizeModified;
                count1114 += grid.count;
            }

            if (deliveryPackageItems.ContainsKey(1120))
            {
                var grid = deliveryPackage.grids[deliveryPackageItems[1120]];
                max1120 += grid.stackSizeModified;
                count1120 += grid.count;
            }

            p_1114 = count1114 / max1114;
            p_1120 = count1120 / max1120;
            if (p_1114 >= p_1120 && p_1114 > 0.60)
            {
                return 1114; // 精炼油
            }
            else if (p_1120 >= p_1114 && p_1120 > 0.60)
            {
                return 1120; // 氢
            }
            else
            {
                return 1006; //煤
            }
        }

        //火力发电厂（煤）、核聚变电站、人造恒星、射线接受器
        void ProcessPowerGenerator(object state)
        {
            // Logger.LogDebug("ProcessPowerGenerator");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    for (int i = pf.powerSystem.genPool.Length - 1; i >= 0; i--)
                    {
                        PowerGeneratorComponent pgc = pf.powerSystem.genPool[i];
                        if (pgc.id <= 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, pgc.entityId, 1)) continue;
                        if (pgc.gamma == true) // 射线接受器
                        {
                            int catalystId = 1209;
                            if (pgc.catalystCount == 0)
                            {
                                int[] result = TakeItem(catalystId, 3);
                                if (result[0] > 0)
                                {
                                    pf.powerSystem.genPool[i].SetNewCatalyst(catalystId, (short)result[0], (short)result[1]);
                                }
                            }
                            else if (pgc.catalystId == catalystId && pgc.catalystCount < 3)
                            {
                                int[] result = TakeItem(catalystId, 3 - pgc.catalystCount);
                                if (result[0] > 0)
                                {
                                    pf.powerSystem.genPool[i].catalystCount += (short)result[0];
                                    pf.powerSystem.genPool[i].catalystInc += (short)result[1];
                                }
                            }
                            if (pgc.productId > 0 && pgc.productCount >= 1)
                            {
                                int[] result = AddItem(pgc.productId, (int)pgc.productCount, 0);
                                pf.powerSystem.genPool[i].productCount -= result[0];
                            }
                            continue;
                        }

                        int fuelId = 0;
                        switch (pgc.fuelMask)
                        {
                            case 1:
                                if (autoReplenishTPPFuel.Value)
                                {
                                    fuelId = ThermalPowerPlantFuel();
                                }
                                break;
                            case 2: fuelId = 1802; break;
                            case 4:
                                if (HasItem(1804))
                                    fuelId = 1804;
                                else
                                    fuelId = 1803;
                                break;
                        }
                        if (fuelId == 0)
                        {
                            continue;
                        }
                        if (pgc.fuelCount == 0)
                        {
                            int[] result = TakeItem(fuelId, 5);
                            if (result[0] > 0)
                            {
                                pf.powerSystem.genPool[i].SetNewFuel(fuelId, (short)result[0], (short)result[1]);
                            }
                        }
                        else if (fuelId == pgc.fuelId && pgc.fuelCount < 5)
                        {
                            int[] result = TakeItem(fuelId, 5 - pgc.fuelCount);
                            if (result[0] > 0)
                            {
                                pf.powerSystem.genPool[i].fuelCount += (short)result[0];
                                pf.powerSystem.genPool[i].fuelInc += (short)result[1];
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessPowerGenerator"] = true;
            }

        }

        //能量枢纽
        /// <summary>
        /// Processes power exchanger components across all planet factories to manage energy storage.
        /// Handles charging and discharging states by managing full/empty energy items.
        /// </summary>
        /// <param name="state">State object passed from timer/thread (not used)</param>
        /// <remarks>
        /// For discharge state (-1): Takes full items up to 3 and removes empty items
        /// For charge state (1): Takes empty items up to 5 and removes full items
        /// Updates the task state on completion
        /// </remarks>
        void ProcessPowerExchanger(object state)
        {
            // Logger.LogDebug("ProcessPowerExchanger");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    for (int i = pf.powerSystem.excPool.Length - 1; i >= 0; i--)
                    {
                        PowerExchangerComponent pec = pf.powerSystem.excPool[i];
                        if (pec.id <= 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, pec.entityId, 1)) continue;
                        if (pec.targetState == -1) //放电
                        {
                            if (pec.fullCount < 3)
                            {
                                int[] result = TakeItem(pec.fullId, 3 - pec.fullCount);
                                pf.powerSystem.excPool[i].fullCount += (short)result[0];
                            }
                            if (pec.emptyCount > 0)
                            {
                                int[] result = AddItem(pec.emptyId, pec.emptyCount, 0);
                                pf.powerSystem.excPool[i].emptyCount -= (short)result[0];
                            }
                        }
                        else if (pec.targetState == 1) //充电
                        {
                            if (pec.emptyCount < 5)
                            {
                                int[] result = TakeItem(pec.emptyId, 5 - pec.emptyCount);
                                pf.powerSystem.excPool[i].emptyCount += (short)result[0];
                            }
                            if (pec.fullCount > 0)
                            {
                                int[] result = AddItem(pec.fullId, pec.fullCount, 0);
                                pf.powerSystem.excPool[i].fullCount -= (short)result[0];
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessPowerExchanger"] = true;
            }
        }

        //火箭发射井
        void ProcessSilo(object state)
        {
            // Logger.LogDebug("ProcessSilo");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    for (int i = pf.factorySystem.siloPool.Length - 1; i >= 0; i--)
                    {
                        SiloComponent sc = pf.factorySystem.siloPool[i];
                        if (sc.id > 0 && sc.bulletCount <= 3 && StarRingManager.IsEntityCovered(pf, sc.entityId, 1))
                        {
                            int[] result = TakeItem(sc.bulletId, 10);
                            pf.factorySystem.siloPool[i].bulletCount += result[0];
                            pf.factorySystem.siloPool[i].bulletInc += result[1];
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessSilo"] = true;
            }


        }

        //电磁弹射器
        void ProcessEjector(object state)
        {
            // Logger.LogDebug("ProcessEjector");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    for (int i = pf.factorySystem.ejectorPool.Length - 1; i >= 0; i--)
                    {
                        EjectorComponent ec = pf.factorySystem.ejectorPool[i];
                        if (ec.id > 0 && ec.bulletCount <= 5 && StarRingManager.IsEntityCovered(pf, ec.entityId, 1))
                        {
                            int[] result = TakeItem(ec.bulletId, 15);
                            pf.factorySystem.ejectorPool[i].bulletCount += result[0];
                            pf.factorySystem.ejectorPool[i].bulletInc += result[1];
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessEjector"] = true;
            }


        }

        //研究站
        void ProcessLab(object state)
        {
            // Logger.LogDebug("ProcessLab");
            try
            {
                for (int index = GameMain.data.factories.Length - 1; index >= 0; index--)
                {
                    PlanetFactory pf = GameMain.data.factories[index];
                    if (pf == null) continue;
                    foreach (LabComponent lc in pf.factorySystem.labPool)
                    {
                        if (lc.id <= 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, lc.entityId, 1)) continue;
                        if (lc.recipeId > 0)
                        {
                            int[] products = lc.recipeExecuteData.products;
                            for (int i = products.Length - 1; i >= 0; i--)
                            {
                                if (lc.produced[i] > 0)
                                {
                                    int[] result = AddItem(products[i], lc.produced[i], 0);
                                    lc.produced[i] -= result[0];
                                }
                            }
                            int[] requires = lc.recipeExecuteData.requires;
                            int[] requireCounts = lc.recipeExecuteData.requireCounts;
                            for (int i = requires.Length - 1; i >= 0; i--)
                            {
                                int expectCount = requireCounts[i] * 5 - lc.served[i] - lc.incServed[i];
                                int[] result = TakeItem(requires[i], expectCount);
                                lc.served[i] += result[0];
                                lc.incServed[i] += result[1];
                            }
                        }
                        else if (lc.researchMode == true)
                        {
                            for (int i = LabComponent.matrixPoints.Length - 1; i >= 0; i--)
                            {
                                if (LabComponent.matrixPoints[i] <= 0) continue;
                                if (lc.matrixServed[i] >= LabComponent.matrixPoints[i] * 3600) continue;
                                int[] result = TakeItem(LabComponent.matrixIds[i], LabComponent.matrixPoints[i]);
                                lc.matrixServed[i] += result[0] * 3600;
                                lc.matrixIncServed[i] += result[1] * 3600;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessLab"] = true;
            }
        }

        // 高斯机枪塔,导弹防御塔，聚爆加农炮，磁化电浆炮
        void ProcessTurret(object state)
        {
            // Logger.LogDebug("ProcessTurret");
            try
            {
                for (int pIndex = GameMain.data.factories.Length - 1; pIndex >= 0; pIndex--)
                {
                    PlanetFactory pf = GameMain.data.factories[pIndex];
                    if (pf == null) continue;
                    for (int index = pf.defenseSystem.turrets.buffer.Length - 1; index >= 0; index--)
                    {
                        TurretComponent tc = pf.defenseSystem.turrets.buffer[index];
                        if (tc.id == 0 || tc.type == ETurretType.Laser || tc.ammoType == EAmmoType.None || tc.itemCount > 0 || tc.bulletCount > 0) continue;
                        if (!StarRingManager.IsEntityCovered(pf, tc.entityId, 1)) continue;
                        foreach (int itemId in ammos[tc.ammoType])
                        {
                            int[] result = TakeItem(itemId, 50 - tc.itemCount);
                            if (result[0] != 0)
                            {
                                pf.defenseSystem.turrets.buffer[index].SetNewItem(itemId, (short)result[0], (short)result[1]);
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessTurret"] = true;
            }

        }

        // 战场分析基站
        // 1. 自动添加战斗无人机，优先添加高级别无人机
        // 2. 从输出分区里回收物品
        // 3. 向输入分区里设置了过滤的格子投放物品
        void ProcessBattleBase(object state)
        {
            // Logger.LogDebug("ProcessBattleBase");
            try
            {
                int[] fighters = new int[] { 5103, 5102, 5101 };
                for (int pIndex = GameMain.data.factories.Length - 1; pIndex >= 0; pIndex--)
                {
                    PlanetFactory pf = GameMain.data.factories[pIndex];
                    if (pf == null) continue;
                    for (int bIndex = pf.defenseSystem.battleBases.buffer.Length - 1; bIndex >= 0; bIndex--)
                    {
                        BattleBaseComponent bbc = pf.defenseSystem.battleBases.buffer[bIndex];
                        if (bbc == null || bbc.combatModule == null) continue;
                        if (!StarRingManager.IsEntityCovered(pf, bbc.entityId, 1)) continue;
                        //添加战斗无人机，优先添加高级别无人机
                        ModuleFleet fleet = bbc.combatModule.moduleFleets[0];
                        for (int index = fleet.fighters.Length - 1; index >= 0; index--)
                        {
                            ModuleFighter fighter = fleet.fighters[index];
                            if (fighter.count == 0)
                            {
                                int[] result = TakeItem(fighter.itemId, 1);
                                if (result[0] != 0)
                                {
                                    fleet.AddFighterToPort(index, fighter.itemId);
                                    break;
                                }
                            }
                        }
                        StorageComponent sc = bbc.storage;
                        bool notifyChange = false;
                        //回收物品
                        for (int i = sc.grids.Length - 1 - sc.bans; i >= 0; i--)
                        {
                            StorageComponent.GRID grid = sc.grids[i];
                            if (grid.itemId <= 0 || grid.count <= 0) continue;
                            int[] result = AddItem(grid.itemId, grid.count, grid.inc, false);
                            if (result[0] != 0)
                            {
                                notifyChange = true;
                                sc.grids[i].count -= result[0];
                                sc.grids[i].inc -= result[1];
                                if (sc.grids[i].count <= 0)
                                {
                                    sc.grids[i].itemId = sc.grids[i].filter;
                                }
                            }
                        }
                        //投放物品
                        for (int i = sc.grids.Length - sc.bans; i < sc.grids.Length; i++)
                        {
                            StorageComponent.GRID grid = sc.grids[i];
                            if (grid.filter != 0 && grid.filter == grid.itemId && grid.count < grid.stackSize)
                            {
                                int[] result = TakeItem(grid.itemId, grid.stackSize - grid.count);
                                if (result[0] != 0)
                                {
                                    notifyChange = true;
                                    sc.grids[i].count += result[0];
                                    sc.grids[i].inc += result[1];
                                }
                            }

                        }
                        if (notifyChange)
                        {
                            sc.NotifyStorageChange();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }

            taskState["ProcessBattleBase"] = true;
        }

        // 清理战场分析基站
        void ClearBattleBase()
        {
            // Logger.LogDebug("ClearBattleBase");
            try
            {
                var trashSystem = GameMain.data.trashSystem;
                for (int pIndex = GameMain.data.factories.Length - 1; pIndex >= 0; pIndex--)
                {
                    PlanetFactory pf = GameMain.data.factories[pIndex];
                    if (pf == null) continue;
                    for (int bIndex = pf.defenseSystem.battleBases.buffer.Length - 1; bIndex >= 0; bIndex--)
                    {
                        BattleBaseComponent bbc = pf.defenseSystem.battleBases.buffer[bIndex];
                        if (bbc == null || bbc.storage == null) continue;
                        StorageComponent sc = bbc.storage;
                        if (sc.isEmpty) continue;
                        for (int i = sc.grids.Length - 1; i >= 0; i--)
                        {
                            StorageComponent.GRID grid = sc.grids[i];
                            if (grid.itemId > 0 && trashSystem.IsEnemyDropBanned(pf.planetId, grid.itemId))
                            {
                                sc.grids[i].count = 0;
                                sc.grids[i].inc = 0;
                                sc.grids[i].itemId = sc.grids[i].filter;
                            }
                        }
                        sc.NotifyStorageChange();
                    }
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
        }


        // 对物品清单内开启了过滤的物品进行自动补充
        void ProcessPackage(object state)
        {
            // Logger.LogDebug("ProcessPackage");
            try
            {
                bool changed = false;
                StorageComponent package = GameMain.mainPlayer.package;
                for (int index = package.grids.Length - 1; index >= 0; index--)
                {
                    StorageComponent.GRID grid = package.grids[index];
                    if (grid.filter != 0 && grid.count < grid.stackSize)
                    {
                        int[] result = TakeItem(grid.itemId, grid.stackSize - grid.count);
                        if (result[0] != 0)
                        {
                            package.grids[index].count += result[0];
                            package.grids[index].inc += result[1];
                            changed = true;
                        }
                    }
                }
                if (changed)
                {
                    package.NotifyStorageChange();
                }
            }
            catch (Exception ex)
            {
                // Logger.LogError(ex);
            }
            finally
            {
                taskState["ProcessPackage"] = true;
            }
        }


        internal bool HasDeliverySpace(int itemId, bool assembler)
        {
            if (itemId <= 0 || deliveryPackage == null)
                return false;
            lock (deliveryLock)
            {
                int index;
                if (!deliveryPackageItems.TryGetValue(itemId, out index))
                    return false;
                if (index < 0 || index >= deliveryPackage.grids.Length || deliveryPackage.grids[index].itemId != itemId)
                    return false;
                int max_count = Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified);
                if (assembler == false && itemId == 1120)
                    max_count = (int)(max_count * hydrogenThreshold);
                return deliveryPackage.grids[index].count < max_count;
            }
        }

        internal int[] AddItemFromMainThread(int itemId, int count, int inc, bool assembler)
        {
            return AddItem(itemId, count, inc, assembler);
        }

        // 无限海洋资源（水/硫酸等）满速采集：直接将物流背包对应格子补满至当前堆叠上限
        internal int FillDeliveryItemToMaxFromMainThread(int itemId)
        {
            if (itemId <= 0 || deliveryPackage == null || deliveryPackage.grids == null)
                return 0;

            int totalAdded = 0;
            lock (deliveryLock)
            {
                int limit = Math.Min(deliveryPackage.gridLength, deliveryPackage.grids.Length);
                for (int index = 0; index < limit; index++)
                {
                    if (deliveryPackage.grids[index].itemId != itemId)
                        continue;

                    int maxCount = Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified);
                    int quota = maxCount - deliveryPackage.grids[index].count;
                    if (quota <= 0)
                        continue;

                    deliveryPackage.grids[index].count = maxCount;
                    SprayDeliveryPackageItem(index);
                    totalAdded += quota;
                }
            }
            return totalAdded;
        }

        /// <summary>
        /// 向物流背包中放入物品
        /// </summary>
        /// <param name="itemId"></param>
        /// <param name="count"></param>
        /// <param name="inc"></param>
        /// <param name="assembler">物品是否来源于制造设备</param>
        /// <returns>{实际放入物品数量， 实际放入物品增产量}</returns>
        int[] AddItem(int itemId, int count, int inc, bool assembler = true)
        {
            if (itemId <= 0 || count <= 0 || !deliveryPackageItems.ContainsKey(itemId))
                return new int[] { 0, 0 };
            int index = deliveryPackageItems[itemId];
            lock (deliveryLock)
            {
                if (index < 0 || deliveryPackage.grids[index].itemId != itemId)
                    return new int[] { 0, 0 };

                int max_count = Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified);
                if (assembler == false && itemId == 1120)  // 当氢气储量超过阈值后，不再接收非制造设备(轨道采集器)的氢气，以防止阻塞原油裂解反应。
                    max_count = (int)(Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified) * hydrogenThreshold);
                int quota = max_count - deliveryPackage.grids[index].count;
                if (quota <= 0)
                {
                    return new int[] { 0, 0 };
                }
                if (count <= quota)
                {
                    deliveryPackage.grids[index].count += count;
                    deliveryPackage.grids[index].inc += inc;
                    SprayDeliveryPackageItem(index);
                    return new int[] { count, inc };
                }
                else
                {
                    deliveryPackage.grids[index].count = max_count;
                    int realInc = SplitInc(count, inc, quota);
                    deliveryPackage.grids[index].inc += realInc;
                    SprayDeliveryPackageItem(index);
                    return new int[] { quota, realInc };
                }
            }
        }


        /// <summary>
        /// 从物流背包中拿取物品
        /// </summary>
        /// <param name="itemId"></param>
        /// <param name="count"></param>
        /// <returns>{实际取出物品数量， 实际取出物品增产量}</returns>
        int[] TakeItem(int itemId, int count)
        {
            if (itemId <= 0 || count <= 0 || !deliveryPackageItems.ContainsKey(itemId))
                return new int[] { 0, 0 };
            int index = deliveryPackageItems[itemId];
            lock (deliveryLock)
            {
                if (index < 0 || deliveryPackage.grids[index].itemId != itemId)
                    return new int[] { 0, 0 };
                if (deliveryPackage.grids[index].count <= deliveryPackage.grids[index].requireCount)
                    return new int[] { 0, 0 };
                int quota = deliveryPackage.grids[index].count - deliveryPackage.grids[index].requireCount;
                if (count <= quota)
                {
                    int realInc = SplitInc(deliveryPackage.grids[index].count, deliveryPackage.grids[index].inc, count);
                    deliveryPackage.grids[index].count -= count;
                    deliveryPackage.grids[index].inc -= realInc;
                    return new int[] { count, realInc };
                }
                else
                {
                    int realInc = SplitInc(deliveryPackage.grids[index].count, deliveryPackage.grids[index].inc, quota);
                    deliveryPackage.grids[index].count -= quota;
                    deliveryPackage.grids[index].inc -= realInc;
                    return new int[] { quota, realInc };
                }
            }
        }

        internal static int SplitInc(int count, int inc, int expectCount)
        {
            if (count <= 0 || expectCount <= 0)
                return 0;
            int num1 = inc / count;
            int num2 = inc - num1 * count;
            count -= expectCount;
            int num3 = num2 - count;
            int num4 = num3 > 0 ? num1 * expectCount + num3 : num1 * expectCount;
            inc -= num4;
            return num4;
        }

        int GetInc(int proliferatorId, int count)
        {
            int realCount = 0;
            int factor;
            if (proliferatorId == 1143)
                factor = 75;
            else if (proliferatorId == 1142)
                factor = 30;
            else if (proliferatorId == 1141)
                factor = 15;
            else
                return 0;
            if (count <= 0)
                return 0;

            while (true)
            {
                if (incPool[proliferatorId] >= count)
                {
                    incPool[proliferatorId] -= count;
                    realCount += count;
                    return realCount;
                }
                else
                {
                    realCount += incPool[proliferatorId];
                    count -= incPool[proliferatorId];
                    incPool[proliferatorId] = 0;
                    int[] result = TakeItem(proliferatorId, 600 / factor);
                    if (result[0] == 0)
                        return realCount;
                    else
                    {
                        incPool[proliferatorId] = result[0] * factor;
                    }
                }
            }
        }

    }

    internal static class DeliveryCraftBuildPatches
    {
        private struct DeliverySnapshotItem
        {
            public int count;
            public int inc;
        }

        internal struct TakeTailState
        {
            public int itemId;
            public int count;
        }

        private static StorageComponent activeForgeTestStorage;
        private static readonly Dictionary<int, int> forgeTestDelivery = new Dictionary<int, int>();

        private static StorageComponent activeBuildTmpPackage;
        private static readonly Dictionary<int, DeliverySnapshotItem> buildTmpDelivery = new Dictionary<int, DeliverySnapshotItem>();

        private static bool IsCraftBuildEnabled()
        {
            return PackageLogistic.Instance != null
                && PackageLogistic.Instance.enableMod != null
                && PackageLogistic.Instance.enableMod.Value
                && PackageLogistic.Instance.useDeliveryForCraftAndBuild != null
                && PackageLogistic.Instance.useDeliveryForCraftAndBuild.Value
                && GameMain.mainPlayer != null
                && GameMain.mainPlayer.deliveryPackage != null;
        }

        private static bool IsPlayerPackage(StorageComponent storage)
        {
            return storage != null
                && GameMain.mainPlayer != null
                && ReferenceEquals(storage, GameMain.mainPlayer.package);
        }

        private static int GetActiveGridLimit(DeliveryPackage dp)
        {
            if (dp == null || dp.grids == null)
                return 0;
            return Math.Min(dp.gridLength, dp.grids.Length);
        }

        private static int GetDeliveryItemCount(DeliveryPackage dp, int itemId, out int totalInc)
        {
            totalInc = 0;
            if (dp == null || dp.grids == null || itemId <= 0)
                return 0;
            int totalCount = 0;
            lock (PackageLogistic.deliveryLock)
            {
                int limit = GetActiveGridLimit(dp);
                for (int i = 0; i < limit; i++)
                {
                    if (dp.grids[i].itemId == itemId && dp.grids[i].count > 0)
                    {
                        totalCount += dp.grids[i].count;
                        totalInc += dp.grids[i].inc;
                    }
                }
            }
            return totalCount;
        }

        private static int TakeFromDeliveryPackage(DeliveryPackage dp, int itemId, int needCount, out int takenInc)
        {
            takenInc = 0;
            if (dp == null || dp.grids == null || itemId <= 0 || needCount <= 0)
                return 0;
            int taken = 0;
            lock (PackageLogistic.deliveryLock)
            {
                int limit = GetActiveGridLimit(dp);
                for (int i = limit - 1; i >= 0 && needCount > 0; i--)
                {
                    if (dp.grids[i].itemId == itemId && dp.grids[i].count > 0)
                    {
                        int curCount = dp.grids[i].count;
                        int curInc = dp.grids[i].inc;
                        if (curCount > needCount)
                        {
                            int split = PackageLogistic.SplitInc(curCount, curInc, needCount);
                            dp.grids[i].count = curCount - needCount;
                            dp.grids[i].inc = curInc - split;
                            taken += needCount;
                            takenInc += split;
                            needCount = 0;
                        }
                        else
                        {
                            dp.grids[i].count = 0;
                            dp.grids[i].inc = 0;
                            taken += curCount;
                            takenInc += curInc;
                            needCount -= curCount;
                        }
                    }
                }
            }
            return taken;
        }

        private static int TakeFromBuildTmpDelivery(int itemId, int needCount, out int takenInc)
        {
            takenInc = 0;
            if (itemId <= 0 || needCount <= 0)
                return 0;
            DeliverySnapshotItem snap;
            if (!buildTmpDelivery.TryGetValue(itemId, out snap) || snap.count <= 0)
                return 0;

            int taken;
            if (snap.count > needCount)
            {
                taken = needCount;
                takenInc = PackageLogistic.SplitInc(snap.count, snap.inc, taken);
                snap.count -= taken;
                snap.inc -= takenInc;
            }
            else
            {
                taken = snap.count;
                takenInc = snap.inc;
                snap.count = 0;
                snap.inc = 0;
            }
            buildTmpDelivery[itemId] = snap;
            return taken;
        }

        private static void SnapshotDeliveryForBuild(StorageComponent tmpPkg, Player player)
        {
            if (!IsCraftBuildEnabled() || tmpPkg == null || player == null || !ReferenceEquals(player, GameMain.mainPlayer))
            {
                activeBuildTmpPackage = null;
                return;
            }
            DeliveryPackage dp = player.deliveryPackage;
            if (dp == null || dp.grids == null)
            {
                activeBuildTmpPackage = null;
                return;
            }
            activeBuildTmpPackage = tmpPkg;
            buildTmpDelivery.Clear();
            lock (PackageLogistic.deliveryLock)
            {
                int limit = GetActiveGridLimit(dp);
                for (int i = 0; i < limit; i++)
                {
                    int id = dp.grids[i].itemId;
                    int cnt = dp.grids[i].count;
                    if (id > 0 && cnt > 0)
                    {
                        DeliverySnapshotItem snap;
                        buildTmpDelivery.TryGetValue(id, out snap);
                        snap.count += cnt;
                        snap.inc += dp.grids[i].inc;
                        buildTmpDelivery[id] = snap;
                    }
                }
            }
        }

        private static void AddToIncTable(int[] incTable, int count, int inc)
        {
            if (incTable == null || incTable.Length == 0 || count <= 0)
                return;
            int maxIdx = incTable.Length - 1;
            int level = inc / count;
            int highCount = inc - count * level;
            int lowCount = count - highCount;
            int idx1 = level < 0 ? 0 : (level > maxIdx ? maxIdx : level);
            int idx2 = (level + 1) < 0 ? 0 : ((level + 1) > maxIdx ? maxIdx : (level + 1));
            incTable[idx1] += lowCount;
            incTable[idx2] += highCount;
        }

        // --- 手动制作：将物流背包物品纳入合成预测与校验 ---
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MechaForge), "TryAddTaskIterate")]
        private static void MechaForge_TryAddTaskIterate_Prefix(MechaForge __instance, StorageComponent ____test_storage, int ___iterLevel)
        {
            if (___iterLevel != 0)
                return;
            if (!IsCraftBuildEnabled() || ____test_storage == null || __instance.player == null || !ReferenceEquals(__instance.player, GameMain.mainPlayer))
            {
                activeForgeTestStorage = null;
                return;
            }
            DeliveryPackage dp = __instance.player.deliveryPackage;
            if (dp == null || dp.grids == null)
            {
                activeForgeTestStorage = null;
                return;
            }
            activeForgeTestStorage = ____test_storage;
            forgeTestDelivery.Clear();
            lock (PackageLogistic.deliveryLock)
            {
                int limit = GetActiveGridLimit(dp);
                for (int i = 0; i < limit; i++)
                {
                    int id = dp.grids[i].itemId;
                    int cnt = dp.grids[i].count;
                    if (id > 0 && cnt > 0)
                    {
                        int cur;
                        forgeTestDelivery.TryGetValue(id, out cur);
                        forgeTestDelivery[id] = cur + cnt;
                    }
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MechaForge), "TryAddTaskIterate")]
        private static void MechaForge_TryAddTaskIterate_Postfix(int ___iterLevel)
        {
            if (___iterLevel == 0)
            {
                activeForgeTestStorage = null;
            }
        }

        // --- 建筑预览与蓝图校验：同步物流背包快照到 BuildTool.tmpPackage ---
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool), "_GameTick")]
        private static void BuildTool_GameTick_Prefix(BuildTool __instance, ref StorageComponent ___tmpPackage)
        {
            if (!IsCraftBuildEnabled() || !__instance.active || __instance.player == null || __instance.player.package == null)
            {
                activeBuildTmpPackage = null;
                return;
            }
            if (___tmpPackage == null)
            {
                ___tmpPackage = new StorageComponent(__instance.player.package.size);
            }
            SnapshotDeliveryForBuild(___tmpPackage, __instance.player);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool), "_GameTick")]
        private static void BuildTool_GameTick_Postfix()
        {
            activeBuildTmpPackage = null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), "DetermineReforms")]
        private static void BlueprintPaste_DetermineReforms_Postfix(BuildTool_BlueprintPaste __instance, StorageComponent ___tmpPackage)
        {
            if (activeBuildTmpPackage != null)
            {
                SnapshotDeliveryForBuild(___tmpPackage, __instance.player);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), "CalculateReformData")]
        private static void BlueprintPaste_CalculateReformData_Postfix(BuildTool_BlueprintPaste __instance, StorageComponent ___tmpPackage)
        {
            if (activeBuildTmpPackage != null)
            {
                SnapshotDeliveryForBuild(___tmpPackage, __instance.player);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_Reform), "GetNeedSandCountByInc")]
        private static void BuildTool_Reform_GetNeedSandCountByInc_Prefix(BuildTool_Reform __instance, ref StorageComponent ___tmpPackage)
        {
            if (!IsCraftBuildEnabled() || __instance.player == null || __instance.player.package == null)
                return;
            if (___tmpPackage == null)
            {
                ___tmpPackage = new StorageComponent(__instance.player.package.size);
            }
            SnapshotDeliveryForBuild(___tmpPackage, __instance.player);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Reform), "GetNeedSandCountByInc")]
        private static void BuildTool_Reform_GetNeedSandCountByInc_Postfix(BuildTool_Reform __instance)
        {
            if (!__instance.active)
            {
                activeBuildTmpPackage = null;
            }
        }

        // --- 背包统计与取物：普通背包不足时自动从物流背包补充 ---
        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "GetItemCount", new Type[] { typeof(int) })]
        private static void Storage_GetItemCount_Postfix(StorageComponent __instance, int itemId, ref int __result)
        {
            if (!IsCraftBuildEnabled() || itemId <= 0 || !IsPlayerPackage(__instance))
                return;
            int unusedInc;
            __result += GetDeliveryItemCount(GameMain.mainPlayer.deliveryPackage, itemId, out unusedInc);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "GetItemCount",
            new Type[] { typeof(int), typeof(int) },
            new ArgumentType[] { ArgumentType.Normal, ArgumentType.Out })]
        private static void Storage_GetItemCountInc_Postfix(StorageComponent __instance, int itemId, ref int inc, ref int __result)
        {
            if (!IsCraftBuildEnabled() || itemId <= 0 || !IsPlayerPackage(__instance))
                return;
            int extraInc;
            int extraCount = GetDeliveryItemCount(GameMain.mainPlayer.deliveryPackage, itemId, out extraInc);
            __result += extraCount;
            inc += extraInc;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "TakeItem",
            new Type[] { typeof(int), typeof(int), typeof(int) },
            new ArgumentType[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
        private static void Storage_TakeItem_Postfix(StorageComponent __instance, int itemId, int count, ref int inc, ref int __result)
        {
            if (!IsCraftBuildEnabled() || itemId <= 0 || count <= 0 || __result >= count)
                return;
            int remain = count - __result;
            if (ReferenceEquals(__instance, activeForgeTestStorage))
            {
                int avail;
                if (forgeTestDelivery.TryGetValue(itemId, out avail) && avail > 0)
                {
                    int take = Math.Min(remain, avail);
                    forgeTestDelivery[itemId] = avail - take;
                    __result += take;
                }
            }
            else if (IsPlayerPackage(__instance))
            {
                int extraInc;
                int taken = TakeFromDeliveryPackage(GameMain.mainPlayer.deliveryPackage, itemId, remain, out extraInc);
                if (taken > 0)
                {
                    __result += taken;
                    inc += extraInc;
                }
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(StorageComponent), "TakeTailItems",
            new Type[] { typeof(int), typeof(int), typeof(int), typeof(bool) },
            new ArgumentType[] { ArgumentType.Ref, ArgumentType.Ref, ArgumentType.Out, ArgumentType.Normal })]
        private static void Storage_TakeTailItems_Prefix(StorageComponent __instance, ref int itemId, ref int count, out TakeTailState __state)
        {
            __state = default(TakeTailState);
            if (!IsCraftBuildEnabled() || itemId <= 0 || count <= 0)
                return;
            if (ReferenceEquals(__instance, activeBuildTmpPackage) || IsPlayerPackage(__instance))
            {
                __state.itemId = itemId;
                __state.count = count;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "TakeTailItems",
            new Type[] { typeof(int), typeof(int), typeof(int), typeof(bool) },
            new ArgumentType[] { ArgumentType.Ref, ArgumentType.Ref, ArgumentType.Out, ArgumentType.Normal })]
        private static void Storage_TakeTailItems_Postfix(StorageComponent __instance, ref int itemId, ref int count, ref int inc, TakeTailState __state)
        {
            if (__state.itemId <= 0 || count >= __state.count)
                return;
            int remain = __state.count - count;
            int extra = 0;
            int extraInc = 0;
            if (ReferenceEquals(__instance, activeBuildTmpPackage))
            {
                extra = TakeFromBuildTmpDelivery(__state.itemId, remain, out extraInc);
            }
            else if (IsPlayerPackage(__instance))
            {
                extra = TakeFromDeliveryPackage(GameMain.mainPlayer.deliveryPackage, __state.itemId, remain, out extraInc);
            }
            if (extra > 0)
            {
                itemId = __state.itemId;
                count += extra;
                inc += extraInc;
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(StorageComponent), "TakeTailItemsWithIncTable")]
        private static void Storage_TakeTailItemsWithIncTable_Prefix(StorageComponent __instance, int itemId, ref int count, out TakeTailState __state)
        {
            __state = default(TakeTailState);
            if (!IsCraftBuildEnabled() || itemId <= 0 || count <= 0)
                return;
            if (ReferenceEquals(__instance, activeBuildTmpPackage) || IsPlayerPackage(__instance))
            {
                __state.itemId = itemId;
                __state.count = count;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "TakeTailItemsWithIncTable")]
        private static void Storage_TakeTailItemsWithIncTable_Postfix(StorageComponent __instance, int itemId, ref int count, ref int inc, ref int[] incTable, TakeTailState __state)
        {
            if (__state.itemId <= 0 || count >= __state.count)
                return;
            int remain = __state.count - count;
            int extra = 0;
            int extraInc = 0;
            if (ReferenceEquals(__instance, activeBuildTmpPackage))
            {
                extra = TakeFromBuildTmpDelivery(__state.itemId, remain, out extraInc);
            }
            else if (IsPlayerPackage(__instance))
            {
                extra = TakeFromDeliveryPackage(GameMain.mainPlayer.deliveryPackage, __state.itemId, remain, out extraInc);
            }
            if (extra > 0)
            {
                count += extra;
                inc += extraInc;
                AddToIncTable(incTable, extra, extraInc);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "TakeTailItemsByIncTable")]
        private static void Storage_TakeTailItemsByIncTable_Postfix(StorageComponent __instance, int itemId, ref int count, ref int[] incTable, ref bool __result)
        {
            if (!IsCraftBuildEnabled() || __result || itemId <= 0 || incTable == null || !IsPlayerPackage(__instance))
                return;
            int remain = 0;
            for (int i = 0; i < incTable.Length; i++)
            {
                if (incTable[i] > 0)
                    remain += incTable[i];
            }
            if (remain <= 0)
            {
                __result = true;
                return;
            }
            int extraInc;
            int extra = TakeFromDeliveryPackage(GameMain.mainPlayer.deliveryPackage, itemId, remain, out extraInc);
            if (extra > 0)
            {
                count += extra;
                int left = extra;
                for (int i = 0; i < incTable.Length && left > 0; i++)
                {
                    if (incTable[i] > 0)
                    {
                        int dec = Math.Min(incTable[i], left);
                        incTable[i] -= dec;
                        left -= dec;
                    }
                }
            }
            bool allSatisfied = true;
            for (int i = 0; i < incTable.Length; i++)
            {
                if (incTable[i] > 0)
                {
                    allSatisfied = false;
                    break;
                }
            }
            __result = allSatisfied;
        }

        // --- 快速升级（U键升级 / 覆盖升级 / 蓝图升级）：确保背包与物流背包有对应建筑时不报物品不足 ---
        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerAction_Build), "DoUpgradeObject",
            new Type[] { typeof(int), typeof(int), typeof(int), typeof(int) },
            new ArgumentType[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
        private static void PlayerAction_Build_DoUpgradeObject_Postfix(
            PlayerAction_Build __instance, int objId, int grade, int upgrade, ref int error, ref bool __result)
        {
            if (__result || error != 1 || !IsCraftBuildEnabled())
                return;
            if (__instance == null || __instance.factory == null || __instance.noneTool == null || __instance.player == null)
                return;
            if (!ReferenceEquals(__instance.player, GameMain.mainPlayer))
                return;

            ItemProto oriItem = __instance.noneTool.GetItemProto(objId);
            if (oriItem == null || !oriItem.canUpgrade)
                return;

            ItemProto upgradeItem = oriItem;
            if (grade > 0)
            {
                upgradeItem = oriItem.GetGradeItem(grade);
            }
            else if (upgrade != 0)
            {
                upgradeItem = oriItem.GetUpgradeItem(__instance.history, upgrade);
            }
            if (upgradeItem == null || upgradeItem.ID == oriItem.ID)
                return;

            int need = __instance.ObjectAssetValue(objId);
            if (need <= 0)
                return;

            Player player = __instance.player;
            int targetId = upgradeItem.ID;
            int handAvail = (player.inhandItemId == targetId && player.inhandItemCount > 0) ? player.inhandItemCount : 0;
            int pkgAvail = CountRawStorageItems(player.package, targetId);
            int unusedInc;
            int dpAvail = GetDeliveryItemCount(player.deliveryPackage, targetId, out unusedInc);
            if (handAvail + pkgAvail + dpAvail < need)
                return;

            int remain = need;
            int consumedInc = 0;

            if (remain > 0 && handAvail > 0)
            {
                int take = Math.Min(remain, handAvail);
                int handInc;
                int actual = player.UseHandItems(take, out handInc);
                remain -= actual;
                consumedInc += handInc;
            }

            if (remain > 0 && pkgAvail > 0 && player.package != null)
            {
                int pkgInc;
                int actual = TakeRawStorageItems(player.package, targetId, remain, out pkgInc);
                remain -= actual;
                consumedInc += pkgInc;
            }

            if (remain > 0 && player.deliveryPackage != null)
            {
                int dpInc;
                int actual = TakeFromDeliveryPackage(player.deliveryPackage, targetId, remain, out dpInc);
                remain -= actual;
                consumedInc += dpInc;
            }

            if (remain > 0)
                return;

            __instance.factory.UpgradeFinally(player, objId, upgradeItem);
            int added = player.TryAddItemToPackage(oriItem.ID, need, consumedInc, true, objId, false);
            UIItemup.Up(oriItem.ID, added);
            error = 0;
            __result = true;
        }

        private static int CountRawStorageItems(StorageComponent storage, int itemId)
        {
            if (storage == null || storage.grids == null || itemId <= 0)
                return 0;
            int total = 0;
            int len = Math.Min(storage.size, storage.grids.Length);
            for (int i = 0; i < len; i++)
            {
                if (storage.grids[i].itemId == itemId && storage.grids[i].count > 0)
                {
                    total += storage.grids[i].count;
                }
            }
            return total;
        }

        private static int TakeRawStorageItems(StorageComponent storage, int itemId, int needCount, out int takenInc)
        {
            takenInc = 0;
            if (storage == null || storage.grids == null || itemId <= 0 || needCount <= 0)
                return 0;
            int taken = 0;
            int len = Math.Min(storage.size, storage.grids.Length);
            for (int i = len - 1; i >= 0 && needCount > 0; i--)
            {
                if (storage.grids[i].itemId == itemId && storage.grids[i].count > 0)
                {
                    int curCount = storage.grids[i].count;
                    int curInc = storage.grids[i].inc;
                    if (curCount > needCount)
                    {
                        int split = PackageLogistic.SplitInc(curCount, curInc, needCount);
                        storage.grids[i].count = curCount - needCount;
                        storage.grids[i].inc = curInc - split;
                        taken += needCount;
                        takenInc += split;
                        needCount = 0;
                    }
                    else
                    {
                        storage.grids[i].count = 0;
                        storage.grids[i].inc = 0;
                        storage.grids[i].itemId = storage.grids[i].filter;
                        if (storage.grids[i].filter == 0)
                        {
                            storage.grids[i].stackSize = 0;
                        }
                        taken += curCount;
                        takenInc += curInc;
                        needCount -= curCount;
                    }
                }
            }
            if (taken > 0)
            {
                storage.lastFullItem = -1;
                storage.NotifyStorageChange();
            }
            return taken;
        }

        // --- 机甲建筑无人机：统计可建造物品时包含物流背包 ---
        public static void AddDeliveryConstructables(ConstructionModuleComponent cmc, Player player, ref int totalHaveCount)
        {
            if (!IsCraftBuildEnabled() || cmc == null || cmc.entityId != 0 || player == null || !ReferenceEquals(player, GameMain.mainPlayer))
                return;
            DeliveryPackage dp = player.deliveryPackage;
            if (dp == null || dp.grids == null || cmc.constructableCountsInStorage == null)
                return;
            lock (PackageLogistic.deliveryLock)
            {
                int limit = GetActiveGridLimit(dp);
                for (int i = 0; i < limit; i++)
                {
                    int itemId = dp.grids[i].itemId;
                    int cnt = dp.grids[i].count;
                    if (cnt > 0 && itemId > 0 && ItemProto.constructableIdHash.Contains(itemId))
                    {
                        int idx = ItemProto.constructableIndiceById[itemId];
                        if (idx >= 0 && idx < cmc.constructableCountsInStorage.Length)
                        {
                            cmc.constructableCountsInStorage[idx].haveCount += cnt;
                            totalHaveCount += cnt;
                        }
                    }
                }
            }
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(ConstructionModuleComponent), "PlaceItems")]
        private static IEnumerable<CodeInstruction> ConstructionModule_PlaceItems_Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            var sizeField = AccessTools.Field(typeof(StorageComponent), "size");
            var addMethod = AccessTools.Method(typeof(DeliveryCraftBuildPatches), "AddDeliveryConstructables");
            for (int i = 0; i < codes.Count - 2; i++)
            {
                if (codes[i].opcode == OpCodes.Ldfld && object.Equals(codes[i].operand, sizeField)
                    && (codes[i + 1].opcode == OpCodes.Blt_S || codes[i + 1].opcode == OpCodes.Blt)
                    && (codes[i + 2].opcode == OpCodes.Br || codes[i + 2].opcode == OpCodes.Br_S))
                {
                    var insert = new CodeInstruction[]
                    {
                        new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(OpCodes.Ldarg_2),
                        new CodeInstruction(OpCodes.Ldloca_S, (byte)0),
                        new CodeInstruction(OpCodes.Call, addMethod)
                    };
                    if (codes[i + 2].labels.Count > 0)
                    {
                        insert[0].labels.AddRange(codes[i + 2].labels);
                        codes[i + 2].labels.Clear();
                    }
                    codes.InsertRange(i + 2, insert);
                    break;
                }
            }
            return codes;
        }
    }

}