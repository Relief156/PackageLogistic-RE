using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

#nullable enable

namespace PackageLogistic
{
    [BepInPlugin(GUID, NAME, VERSION)]
    public class PackageLogistic : BaseUnityPlugin
    {
        public const string GUID = "com.qlvlp.dsp.PackageLogistic";
        public const string NAME = "PackageLogistic";
        public const string VERSION = "1.1.7";

        private ConfigEntry<bool>? autoSpray;
        private ConfigEntry<bool>? costProliferator;
        private ConfigEntry<bool>? infVeins;
        private ConfigEntry<bool>? infItems;
        private ConfigEntry<bool>? infSand;
        private ConfigEntry<bool>? infBuildings;
        private ConfigEntry<bool>? useStorege;
        private ConfigEntry<KeyboardShortcut>? hotKey;
        private ConfigEntry<bool>? enableMod;
        private ConfigEntry<bool>? autoReplenishPackage;
        private ConfigEntry<bool>? autoReplenishTPPFuel;

        private HashSet<int>? battleBaseStorgeIDs;

        private DeliveryPackage? deliveryPackage;
        private Dictionary<int, int> deliveryPackageItems = []; //<itemId,deliveryPackage.grids Index>
        private readonly List<(int, int)> proliferators = [];
        private readonly Dictionary<int, int> incPool = new()
        {
            {1141, 0 },
            {1142, 0 },
            {1143, 0 }
        };

        private readonly Dictionary<string, bool> taskState = [];

        private int stackSize = 0;
        private const float hydrogenThreshold = 0.6f;

        private bool showGUI = false;
        private Rect windowRect = new(700, 250, 500, 400);
        private readonly Texture2D windowTexture = new(10, 10);
        private int selectedPanel = 0;

        private readonly Dictionary<int, string> fuelOptions = [];
        private ConfigEntry<int>? fuelId;
        private int selectedFuelIndex;

        private ConfigEntry<bool>? infFleet;
        private ConfigEntry<bool>? infAmmo;
        readonly Dictionary<EAmmoType, List<int>> ammos = [];

        void Start()
        {
            hotKey = Config.Bind("窗口快捷键", "Key", new KeyboardShortcut(KeyCode.L, KeyCode.LeftControl));
            enableMod = Config.Bind<Boolean>("配置", "EnableMod", true, "启用MOD");
            autoReplenishPackage = Config.Bind<Boolean>("配置", "autoReplenishPackage", true, "自动补充背包中开启过滤的物品（鼠标中键点击格子即可开启过滤）");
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

            proliferators.Add((1143, 4));  //增产剂MK.III
            proliferators.Add((1142, 2));  //增产剂MK.II
            proliferators.Add((1141, 1));  //增产剂MK.I

            windowTexture.SetPixels(Enumerable.Repeat(new Color(0, 0, 0, 1), 100).ToArray());
            windowTexture.Apply();

            infAmmo = Config.Bind<Boolean>("配置", "InfAmmo", false, "无限弹药。物流背包和星际运输站内弹药无限数量");
            infFleet = Config.Bind<Boolean>("配置", "infFleet", false, "无限舰队。物流背包和星际运输站内无人机与战舰无限数量");
            ammos.Add(EAmmoType.Bullet, [1603, 1602, 1601]);
            ammos.Add(EAmmoType.Missile, [1611, 1610, 1609]);
            ammos.Add(EAmmoType.Cannon, [1606, 1605, 1604]);
            ammos.Add(EAmmoType.Plasma, [1608, 1607]);
            ammos.Add(EAmmoType.EMCapsule, [1613, 1612]);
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

        void Update()
        {
            if (hotKey!.Value.IsDown())
            {
                showGUI = !showGUI;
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
            string[] panels = ["主选项", "物品", "战斗"];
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
            enableMod!.Value = GUILayout.Toggle(enableMod.Value, "启用MOD");

            GUILayout.Space(10);
            GUILayout.Label("自动补充背包中开启过滤的物品");
            autoReplenishPackage!.Value = GUILayout.Toggle(autoReplenishPackage.Value, "自动补充");

            GUILayout.Space(15);
            GUILayout.Label("自动对物流背包内的物品进行喷涂");
            GUILayout.BeginHorizontal();
            autoSpray!.Value = GUILayout.Toggle(autoSpray.Value, "自动喷涂");
            costProliferator!.Value = GUILayout.Toggle(costProliferator.Value, "消耗增产剂");
            GUILayout.EndHorizontal();

            GUILayout.Space(15);
            useStorege!.Value = GUILayout.Toggle(useStorege.Value, "从储物箱和储液罐回收物品");

            GUILayout.Space(15);
            autoReplenishTPPFuel!.Value = GUILayout.Toggle(autoReplenishTPPFuel.Value, "自动为火力发电厂补充燃料");
            if (autoReplenishTPPFuel.Value)
            {
                selectedFuelIndex = GUILayout.SelectionGrid(selectedFuelIndex, fuelOptions.Values.ToArray(), 4, GUI.skin.toggle);
                fuelId!.Value = fuelOptions.Keys.ToArray()[selectedFuelIndex];
            }

            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        void ItemPanel()
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label("物流背包内所有建筑无限数量");
            infBuildings!.Value = GUILayout.Toggle(infBuildings.Value, "无限建筑");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内所有矿物无限数量");
            infVeins!.Value = GUILayout.Toggle(infVeins.Value, "无限矿物");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内所有物品无限数量(无法获取成就)");
            infItems!.Value = GUILayout.Toggle(infItems.Value, "无限物品");

            GUILayout.Space(15);
            GUILayout.Label("沙土无限数量（固定为1G）");
            infSand!.Value = GUILayout.Toggle(infSand.Value, "无限沙土");

            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        void FightPanel()
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label("物流背包内所有弹药无限数量");
            infAmmo!.Value = GUILayout.Toggle(infAmmo.Value, "无限弹药");

            GUILayout.Space(15);
            GUILayout.Label("物流背包内无人机与战舰无限数量");
            infFleet!.Value = GUILayout.Toggle(infFleet.Value, "无限舰队");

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

            if (GameMain.history.TechUnlocked(2307) && deliveryPackage!.colCount < 5)
            {
                deliveryPackage.colCount = 5;
                deliveryPackage.NotifySizeChange();
            }
            else if (GameMain.history.TechUnlocked(2304) && deliveryPackage!.colCount < 4)
            {
                deliveryPackage.colCount = 4;
                deliveryPackage.NotifySizeChange();
            }
            else if (!GameMain.history.TechUnlocked(1608) && deliveryPackage!.colCount < 3 || !deliveryPackage!.unlocked)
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
            deliveryPackageItems = [];
            for (int index = 0; index < deliveryPackage!.gridLength; index++)
            {
                DeliveryPackage.GRID grid = deliveryPackage.grids[index];
                int max_count = Math.Min(grid.recycleCount, grid.stackSizeModified);
                if (grid.itemId > 0)
                {
                    if (!deliveryPackageItems.ContainsKey(grid.itemId))
                        deliveryPackageItems.Add(grid.itemId, index);
                    else
                        deliveryPackageItems[grid.itemId] = index;


                    ItemProto item = LDB.items.Select(grid.itemId);
                    if (!item.CanBuild && stackSize > item.StackSize)
                    {
                        deliveryPackage.grids[index].stackSize = stackSize;
                    }


                    if (infItems!.Value)  // 无限物品模式
                    {
                        deliveryPackage.grids[index].count = max_count;
                    }
                    else
                    {
                        if (infVeins!.Value && IsVein(grid.itemId))  //无限矿物模式
                        {
                            // 在无限矿物模式下，为防止氢溢出导致原油裂解反应阻塞，氢储量百分比设置为blockThreshold
                            if (grid.itemId == 1120)
                            {
                                max_count = (int)(max_count * hydrogenThreshold);
                            }
                            deliveryPackage.grids[index].count = max_count;
                        }
                        if (infBuildings!.Value && item.CanBuild)  //无限建筑模式
                        {
                            deliveryPackage.grids[index].count = max_count;
                        }
                        if (infAmmo!.Value && item.isAmmo)   //无限弹药模式
                        {
                            deliveryPackage.grids[index].count = max_count;
                        }
                        if (infFleet!.Value && item.isFighter)  //无限舰队模式
                        {
                            deliveryPackage.grids[index].count = max_count;
                        }
                    }

                    SprayDeliveryPackageItem(index);
                }
            }
        }

        void FindbattleBaseStorges()
        {
            // Logger.LogDebug("FindbattleBaseStorges");
            battleBaseStorgeIDs = [];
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
            if (deliveryPackageItems.ContainsKey(itemId) && deliveryPackage!.grids[deliveryPackageItems[itemId]].count > 0)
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
            int[] items = [1000, 1116, 1120, 1121];  // 水，硫酸，氢，重氢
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
            if (!autoSpray!.Value)
                return;
            DeliveryPackage.GRID grid = deliveryPackage!.grids[index];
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
            if (!costProliferator!.Value && grid.inc < grid.count * 4)
            {
                deliveryPackage.grids[index].inc = grid.count * 4;
                return;
            }

            foreach (var proliferator in proliferators)
            {
                int expectInc = grid.count * proliferator.Item2 - grid.inc;
                if (expectInc <= 0)
                    break;
                int realInc = GetInc(proliferator.Item1, expectInc);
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
        void ProcessStorage(object? state)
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
                        if (sc == null || sc.isEmpty || battleBaseStorgeIDs!.Contains(sc.id)) continue;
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
        void ProcessAssembler(object? state)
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
        void ProcessMiner(object? state)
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
            if (fuelId!.Value != 0 && HasItem(fuelId.Value))  //手动选择燃料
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
                var grid = deliveryPackage!.grids[deliveryPackageItems[1114]];
                max1114 += grid.stackSizeModified;
                count1114 += grid.count;
            }

            if (deliveryPackageItems.ContainsKey(1120))
            {
                var grid = deliveryPackage!.grids[deliveryPackageItems[1120]];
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
        void ProcessPowerGenerator(object? state)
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
                        if (pgc.gamma == true) // 射线接受器
                        {
                            if (pgc.catalystPoint + pgc.catalystIncPoint < 3600)
                            {
                                int[] result = TakeItem(1209, 3);
                                if (result[0] > 0)
                                {
                                    pf.powerSystem.genPool[i].catalystId = 1209;
                                    pf.powerSystem.genPool[i].catalystPoint += result[0] * 3600;
                                    pf.powerSystem.genPool[i].catalystIncPoint += result[1] * 3600;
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
                                if (autoReplenishTPPFuel!.Value)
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
                        if (fuelId != pgc.fuelId && pgc.fuelCount == 0)
                        {
                            int[] result = TakeItem(fuelId, 5);
                            pf.powerSystem.genPool[i].SetNewFuel(fuelId, (short)result[0], (short)result[1]);
                        }
                        else if (fuelId == pgc.fuelId && pgc.fuelCount < 5)
                        {
                            int[] result = TakeItem(fuelId, 5 - pgc.fuelCount);
                            pf.powerSystem.genPool[i].fuelCount += (short)result[0];
                            pf.powerSystem.genPool[i].fuelInc += (short)result[1];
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
        void ProcessPowerExchanger(object? state)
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
        void ProcessSilo(object? state)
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
                        if (sc.id > 0 && sc.bulletCount <= 3)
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
        void ProcessEjector(object? state)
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
                        if (ec.id > 0 && ec.bulletCount <= 5)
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
        void ProcessLab(object? state)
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
        void ProcessTurret(object? state)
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
        void ProcessBattleBase(object? state)
        {
            // Logger.LogDebug("ProcessBattleBase");
            try
            {
                int[] fighters = [5103, 5102, 5101];
                for (int pIndex = GameMain.data.factories.Length - 1; pIndex >= 0; pIndex--)
                {
                    PlanetFactory pf = GameMain.data.factories[pIndex];
                    if (pf == null) continue;
                    for (int bIndex = pf.defenseSystem.battleBases.buffer.Length - 1; bIndex >= 0; bIndex--)
                    {
                        BattleBaseComponent bbc = pf.defenseSystem.battleBases.buffer[bIndex];
                        if (bbc == null || bbc.combatModule == null) continue;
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
                var bans = GameMain.data.trashSystem.enemyDropBans;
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
                            if (bans.Contains(grid.itemId))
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
        void ProcessPackage(object? state)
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
                return [0, 0];
            int index = deliveryPackageItems[itemId];
            if (index < 0 || deliveryPackage!.grids[index].itemId != itemId)
                return [0, 0];

            int max_count = Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified);
            if (assembler == false && itemId == 1120)  // 当氢气储量超过阈值后，不再接收非制造设备(轨道采集器)的氢气，以防止阻塞原油裂解反应。
                max_count = (int)(Math.Min(deliveryPackage.grids[index].recycleCount, deliveryPackage.grids[index].stackSizeModified) * hydrogenThreshold);
            int quota = max_count - deliveryPackage.grids[index].count;
            if (quota <= 0)
            {
                return [0, 0];
            }
            if (count <= quota)
            {
                deliveryPackage.grids[index].count += count;
                deliveryPackage.grids[index].inc += inc;
                SprayDeliveryPackageItem(index);
                return [count, inc];
            }
            else
            {
                deliveryPackage.grids[index].count = max_count;
                int realInc = SplitInc(count, inc, quota);
                deliveryPackage.grids[index].inc += realInc;
                SprayDeliveryPackageItem(index);
                return [quota, realInc];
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
                return [0, 0];
            int index = deliveryPackageItems[itemId];
            if (index < 0 || deliveryPackage!.grids[index].itemId != itemId)
                return [0, 0];
            if (deliveryPackage.grids[index].count <= deliveryPackage.grids[index].requireCount)
                return [0, 0];
            int quota = deliveryPackage.grids[index].count - deliveryPackage.grids[index].requireCount;
            if (count <= quota)
            {
                int realInc = SplitInc(deliveryPackage.grids[index].count, deliveryPackage.grids[index].inc, count);
                deliveryPackage.grids[index].count -= count;
                deliveryPackage.grids[index].inc -= realInc;
                return [count, realInc];
            }
            else
            {
                int realInc = SplitInc(deliveryPackage.grids[index].count, deliveryPackage.grids[index].inc, quota);
                deliveryPackage.grids[index].count -= quota;
                deliveryPackage.grids[index].inc -= realInc;
                return [quota, realInc];
            }
        }

        static int SplitInc(int count, int inc, int expectCount)
        {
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

}