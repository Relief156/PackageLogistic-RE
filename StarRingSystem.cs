using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PackageLogistic
{
    public class VeinTypeCoverageStat
    {
        public EVeinType veinType;
        public int productId;
        public int totalNodes;
        public int coveredNodes;
        public long totalAmount;
        public long coveredAmount;
        public double coveredRatePerSec;
    }

    public class PlanetStarRingData
    {
        public int planetId;
        public string planetName = "";
        public bool isGasGiant;
        public readonly byte[] buckets = new byte[360];
        public readonly byte[] pendingPrebuildBuckets = new byte[360];
        public int lv1Count;
        public int lv2Count;
        public int lv3Count;
        public int pendingBeltPrebuilds;

        // 电网与无线输电统计（单位：瓦特 W）
        public int poweredConsumerCount;
        public int totalConsumerCount;
        public int unconnectedConsumerCount;
        public int primaryPowerNetId;
        public float primaryPowerServe;
        public long planetGenCapacityW;
        public long planetDemandW;
        public long planetServedW;
        public long planetDischargeW;
        public long planetChargeW;
        public long primaryGenCapacityW;
        public long primaryDemandW;
        public long wirelessPowerDemandW;

        // 矿物覆盖与自动采矿统计
        public int waterItemId;
        public int totalVeinCount;
        public int coveredVeinCount;
        public int totalVeinTypeCount;
        public int coveredVeinTypeCount;
        public double totalCoveredRatePerMin;
        public readonly List<VeinTypeCoverageStat> veinStats = new List<VeinTypeCoverageStat>();

        public float Lv1Progress { get { return lv1Count / 360f; } }
        public float Lv2Progress { get { return lv2Count / 360f; } }
        public float Lv3Progress { get { return lv3Count / 360f; } }

        public bool IsLv1Completed { get { return lv1Count >= 360; } }
        public bool IsLv2Completed { get { return lv2Count >= 360; } }
        public bool IsLv3Completed { get { return lv3Count >= 360; } }
        public bool IsConstructed { get { return lv1Count >= 360; } }

        public int CompletedLevel
        {
            get
            {
                if (lv3Count >= 360) return 3;
                if (lv2Count >= 360) return 2;
                if (lv1Count >= 360) return 1;
                return 0;
            }
        }

        public int ActiveMaxTier
        {
            get
            {
                if (lv3Count > 0) return 3;
                if (lv2Count > 0) return 2;
                if (lv1Count > 0) return 1;
                return 0;
            }
        }
    }

    internal static class StarRingManager
    {
        // 赤道判定纬度容差（±5°，约赤道南北各14格）
        public const float EquatorMaxLatDeg = 5.0f;
        // 10格高判定阈值：DSP传送带高度 r = realRadius + 0.2 + altitude * 1.333333
        // altitude=9 -> 12.20, altitude=10 -> 13.533，取 13.0f 稳妥区分 >=10 格与 <=9 格
        public const float MinHeightAboveSurface = 13.0f;
        // 三级星环基础采矿速率（每矿脉每秒，与大型采矿机单矿脉基础速率一致，再乘采矿科技倍率）
        public const double BaseSolidVeinRatePerSec = 1.0;

        private static readonly object dataLock = new object();
        private static readonly Dictionary<int, PlanetStarRingData> planetDataMap = new Dictionary<int, PlanetStarRingData>();
        private static DateTime lastScanUtc = DateTime.MinValue;

        private struct VeinMineState
        {
            public double prodFrac;
            public double costFrac;
        }
        private static readonly Dictionary<long, VeinMineState> veinMineStates = new Dictionary<long, VeinMineState>();
        private static GameData lastGameData;

        public static bool IsStarRingModeActive()
        {
            return PackageLogistic.Instance != null
                && PackageLogistic.Instance.enableMod != null
                && PackageLogistic.Instance.enableMod.Value
                && PackageLogistic.Instance.starRingMode != null
                && PackageLogistic.Instance.starRingMode.Value;
        }

        public static int PosToLongitudeBucket(Vector3 pos)
        {
            float lonDeg = Mathf.Atan2(pos.z, pos.x) * Mathf.Rad2Deg;
            if (lonDeg < 0f) lonDeg += 360f;
            int b = (int)Math.Floor(lonDeg);
            if (b < 0) b = 0;
            if (b >= 360) b %= 360;
            return b;
        }

        public static byte GetBeltTier(int protoId, int speed)
        {
            if (protoId == 2003 || speed >= 5) return 3;
            if (protoId == 2002 || speed >= 2) return 2;
            if (protoId == 2001 || speed >= 1) return 1;
            return 0;
        }

        public static void RefreshAllPlanetsIfNeeded(bool force = false)
        {
            if (GameMain.data == null || GameMain.data.factories == null)
                return;

            if (!ReferenceEquals(lastGameData, GameMain.data))
            {
                lastGameData = GameMain.data;
                veinMineStates.Clear();
                lock (dataLock)
                {
                    planetDataMap.Clear();
                }
                force = true;
            }

            DateTime now = DateTime.UtcNow;
            if (!force && (now - lastScanUtc).TotalMilliseconds < 400.0)
                return;
            lastScanUtc = now;

            PlanetFactory[] factories = GameMain.data.factories;
            for (int f = 0; f < factories.Length; f++)
            {
                PlanetFactory pf = factories[f];
                if (pf == null || pf.planet == null)
                    continue;
                ScanPlanet(pf);
            }
        }

        private static void ScanPlanet(PlanetFactory pf)
        {
            int pid = pf.planetId;
            byte[] newBuckets = new byte[360];
            byte[] newPendingBuckets = new byte[360];
            int pendingPrebuilds = 0;
            bool isGas = pf.planet.type == EPlanetType.Gas;

            if (!isGas)
            {
                float radius = pf.planet.realRadius;
                float minR = radius + MinHeightAboveSurface;

                if (pf.cargoTraffic != null && pf.cargoTraffic.beltPool != null && pf.entityPool != null)
                {
                    BeltComponent[] belts = pf.cargoTraffic.beltPool;
                    EntityData[] entities = pf.entityPool;
                    int beltLimit = Math.Min(pf.cargoTraffic.beltCursor, belts.Length);

                    for (int i = 1; i < beltLimit; i++)
                    {
                        BeltComponent bc = belts[i];
                        if (bc.id != i || bc.entityId <= 0 || bc.entityId >= entities.Length)
                            continue;

                        EntityData ed = entities[bc.entityId];
                        if (ed.id != bc.entityId)
                            continue;

                        Vector3 pos = ed.pos;
                        float r = pos.magnitude;
                        if (r < minR || r <= 0.001f)
                            continue;

                        float sinLat = pos.y / r;
                        if (sinLat > 1f) sinLat = 1f;
                        else if (sinLat < -1f) sinLat = -1f;
                        float latDeg = Mathf.Asin(sinLat) * Mathf.Rad2Deg;
                        if (Mathf.Abs(latDeg) > EquatorMaxLatDeg)
                            continue;

                        byte tier = GetBeltTier(ed.protoId, bc.speed);
                        if (tier == 0)
                            continue;

                        int bucket = PosToLongitudeBucket(pos);
                        if (tier > newBuckets[bucket])
                            newBuckets[bucket] = tier;
                    }
                }

                // 扫描高空赤道传送带预建造虚影（待无人机建造）
                if (pf.prebuildPool != null)
                {
                    PrebuildData[] prebuilds = pf.prebuildPool;
                    int pbLimit = Math.Min(pf.prebuildCursor, prebuilds.Length);
                    for (int i = 1; i < pbLimit; i++)
                    {
                        PrebuildData pb = prebuilds[i];
                        if (pb.id != i || pb.isDestroyed)
                            continue;

                        byte tier = GetBeltTier(pb.protoId, 0);
                        if (tier == 0)
                            continue;

                        Vector3 pos = pb.pos;
                        float r = pos.magnitude;
                        if (r < minR || r <= 0.001f)
                            continue;

                        float sinLat = pos.y / r;
                        if (sinLat > 1f) sinLat = 1f;
                        else if (sinLat < -1f) sinLat = -1f;
                        float latDeg = Mathf.Asin(sinLat) * Mathf.Rad2Deg;
                        if (Mathf.Abs(latDeg) > EquatorMaxLatDeg)
                            continue;

                        pendingPrebuilds++;
                        int bucket = PosToLongitudeBucket(pos);
                        if (tier > newPendingBuckets[bucket])
                            newPendingBuckets[bucket] = tier;
                    }
                }
            }

            int c1 = 0, c2 = 0, c3 = 0;
            for (int b = 0; b < 360; b++)
            {
                byte t = newBuckets[b];
                if (t >= 1) c1++;
                if (t >= 2) c2++;
                if (t >= 3) c3++;
            }

            // 扫描全星球活跃矿脉与3级星环覆盖情况
            int totalVeins = 0;
            int coveredVeins = 0;
            double totalCoveredRateSec = 0.0;
            double speedScale = (GameMain.history != null && GameMain.history.miningSpeedScale > 0.0)
                ? GameMain.history.miningSpeedScale
                : 1.0;

            VeinTypeCoverageStat[] statByType = new VeinTypeCoverageStat[(int)EVeinType.Max];
            if (!isGas && pf.veinPool != null)
            {
                VeinData[] veins = pf.veinPool;
                int vLimit = Math.Min(pf.veinCursor, veins.Length);
                for (int v = 1; v < vLimit; v++)
                {
                    VeinData vd = veins[v];
                    if (vd.id != v || vd.type == EVeinType.None || vd.amount <= 0)
                        continue;

                    int typeIdx = (int)vd.type;
                    if (typeIdx <= 0 || typeIdx >= statByType.Length)
                        continue;

                    VeinTypeCoverageStat st = statByType[typeIdx];
                    if (st == null)
                    {
                        st = new VeinTypeCoverageStat();
                        st.veinType = vd.type;
                        st.productId = vd.productId;
                        statByType[typeIdx] = st;
                    }
                    else if (st.productId <= 0 && vd.productId > 0)
                    {
                        st.productId = vd.productId;
                    }

                    totalVeins++;
                    st.totalNodes++;
                    st.totalAmount += vd.amount;

                    if (c3 > 0)
                    {
                        int vb = PosToLongitudeBucket(vd.pos);
                        if (newBuckets[vb] >= 3)
                        {
                            coveredVeins++;
                            st.coveredNodes++;
                            st.coveredAmount += vd.amount;

                            double rate = (vd.type == EVeinType.Oil)
                                ? vd.amount * (double)VeinData.oilSpeedMultiplier * speedScale
                                : BaseSolidVeinRatePerSec * speedScale;
                            st.coveredRatePerSec += rate;
                            totalCoveredRateSec += rate;
                        }
                    }
                }
            }

            List<VeinTypeCoverageStat> veinList = new List<VeinTypeCoverageStat>();
            int totalTypes = 0;
            int coveredTypes = 0;
            for (int t = 1; t < statByType.Length; t++)
            {
                if (statByType[t] != null && statByType[t].totalNodes > 0)
                {
                    totalTypes++;
                    if (statByType[t].coveredNodes > 0)
                        coveredTypes++;
                    veinList.Add(statByType[t]);
                }
            }
            veinList.Sort((a, b) =>
            {
                int cmp = b.coveredNodes.CompareTo(a.coveredNodes);
                if (cmp != 0) return cmp;
                cmp = b.totalNodes.CompareTo(a.totalNodes);
                if (cmp != 0) return cmp;
                return ((int)a.veinType).CompareTo((int)b.veinType);
            });

            // 扫描全星球电网发电量、耗电量与主电网状态（容错保护，避免跨线程瞬时变化）
            long genCapW = 0;
            long demandW = 0;
            long servedW = 0;
            long dischargeW = 0;
            long chargeW = 0;
            int bestNetId = 0;
            long bestNetScore = -1;
            long primaryGenW = 0;
            long primaryDemW = 0;
            float primaryServe = 0f;
            int totalConsumers = 0;
            int unconnectedConsumers = 0;

            try
            {
                if (!isGas && pf.powerSystem != null)
                {
                    PowerSystem ps = pf.powerSystem;
                    PowerNetwork[] netPool = ps.netPool;
                    if (netPool != null)
                    {
                        int nLimit = Math.Min(ps.netCursor, netPool.Length);
                        for (int nid = 1; nid < nLimit; nid++)
                        {
                            PowerNetwork net = netPool[nid];
                            if (net == null || net.id != nid)
                                continue;

                            long nGen = net.energyCapacity * 60L;
                            long nDem = net.energyRequired * 60L;
                            long nSrv = net.energyServed * 60L;
                            long nDis = net.energyDischarge * 60L;
                            long nChg = net.energyCharge * 60L;

                            genCapW += nGen;
                            demandW += nDem;
                            servedW += nSrv;
                            dischargeW += nDis;
                            chargeW += nChg;

                            int supplyCount = (net.generators != null ? net.generators.Count : 0)
                                + (net.exchangers != null ? net.exchangers.Count : 0)
                                + (net.accumulators != null ? net.accumulators.Count : 0);
                            if (supplyCount > 0 || net.energyCapacity > 0 || net.energyStored > 0)
                            {
                                long score = net.energyCapacity + net.energyDischarge + (net.energyStored > 0 ? 1000L : 0L) + supplyCount;
                                if (score > bestNetScore)
                                {
                                    bestNetScore = score;
                                    bestNetId = nid;
                                    primaryGenW = nGen;
                                    primaryDemW = nDem;
                                    float[] serves = ps.networkServes;
                                    primaryServe = (serves != null && nid < serves.Length)
                                        ? serves[nid]
                                        : (float)net.consumerRatio;
                                }
                            }
                        }
                    }

                    PowerConsumerComponent[] cPool = ps.consumerPool;
                    if (cPool != null)
                    {
                        int cLimit = Math.Min(ps.consumerCursor, cPool.Length);
                        for (int ci = 1; ci < cLimit; ci++)
                        {
                            PowerConsumerComponent pc = cPool[ci];
                            if (pc.id != ci)
                                continue;
                            totalConsumers++;
                            if (pc.networkId <= 0)
                                unconnectedConsumers++;
                        }
                    }
                }
            }
            catch
            {
                // 跨线程读取瞬态忽略，下一周期自动刷新
            }

            lock (dataLock)
            {
                PlanetStarRingData data;
                if (!planetDataMap.TryGetValue(pid, out data))
                {
                    data = new PlanetStarRingData();
                    data.planetId = pid;
                    planetDataMap[pid] = data;
                }
                data.planetName = pf.planet.displayName ?? ("Planet #" + pid);
                data.isGasGiant = isGas;
                Array.Copy(newBuckets, data.buckets, 360);
                Array.Copy(newPendingBuckets, data.pendingPrebuildBuckets, 360);
                data.lv1Count = c1;
                data.lv2Count = c2;
                data.lv3Count = c3;
                data.pendingBeltPrebuilds = pendingPrebuilds;

                data.totalVeinCount = totalVeins;
                data.coveredVeinCount = coveredVeins;
                data.waterItemId = (!isGas && pf.planet.waterItemId > 0 && LDB.items != null && LDB.items.Select(pf.planet.waterItemId) != null)
                    ? pf.planet.waterItemId
                    : 0;
                data.totalVeinTypeCount = totalTypes;
                data.coveredVeinTypeCount = coveredTypes;
                data.totalCoveredRatePerMin = totalCoveredRateSec * 60.0;
                data.veinStats.Clear();
                data.veinStats.AddRange(veinList);

                data.planetGenCapacityW = genCapW;
                data.planetDemandW = demandW;
                data.planetServedW = servedW;
                data.planetDischargeW = dischargeW;
                data.planetChargeW = chargeW;
                data.totalConsumerCount = totalConsumers;
                data.unconnectedConsumerCount = unconnectedConsumers;
                if (bestNetId > 0)
                {
                    data.primaryPowerNetId = bestNetId;
                    data.primaryPowerServe = primaryServe;
                    data.primaryGenCapacityW = primaryGenW;
                    data.primaryDemandW = primaryDemW;
                }
                else
                {
                    data.primaryPowerNetId = 0;
                    data.primaryPowerServe = 0f;
                    data.primaryGenCapacityW = 0;
                    data.primaryDemandW = 0;
                }
                if (!IsStarRingModeActive() || c2 == 0)
                {
                    data.poweredConsumerCount = 0;
                    data.wirelessPowerDemandW = 0;
                }
            }
        }

        public static void UpdatePlanetPowerStats(int planetId, int poweredCount, long wirelessDemandW, int netId, float serveRatio)
        {
            lock (dataLock)
            {
                PlanetStarRingData data;
                if (planetDataMap.TryGetValue(planetId, out data))
                {
                    data.poweredConsumerCount = poweredCount;
                    data.wirelessPowerDemandW = wirelessDemandW;
                    if (netId > 0)
                    {
                        data.primaryPowerNetId = netId;
                        data.primaryPowerServe = serveRatio;
                    }
                }
            }
        }

        public static PlanetFactory GetFactoryByPlanetId(int planetId)
        {
            if (planetId <= 0 || GameMain.data == null || GameMain.data.factories == null)
                return null;
            PlanetFactory[] factories = GameMain.data.factories;
            for (int i = 0; i < factories.Length; i++)
            {
                if (factories[i] != null && factories[i].planetId == planetId)
                    return factories[i];
            }
            return null;
        }

        public static bool IsEntityCovered(PlanetFactory pf, int entityId, byte requiredTier)
        {
            if (!IsStarRingModeActive())
                return true;
            if (pf == null || pf.planet == null)
                return false;
            if (pf.planet.type == EPlanetType.Gas)
                return true;
            if (entityId <= 0 || pf.entityPool == null || entityId >= pf.entityPool.Length)
                return false;
            return IsPositionCovered(pf, pf.entityPool[entityId].pos, requiredTier);
        }

        public static bool IsPositionCovered(PlanetFactory pf, Vector3 pos, byte requiredTier)
        {
            if (!IsStarRingModeActive())
                return true;
            if (pf == null || pf.planet == null)
                return false;
            if (pf.planet.type == EPlanetType.Gas)
                return true;

            int bucket = PosToLongitudeBucket(pos);
            lock (dataLock)
            {
                PlanetStarRingData data;
                if (!planetDataMap.TryGetValue(pf.planetId, out data))
                    return false;
                return data.buckets[bucket] >= requiredTier;
            }
        }

        public static bool HasAnyCoverage(int planetId, byte requiredTier)
        {
            lock (dataLock)
            {
                PlanetStarRingData data;
                if (!planetDataMap.TryGetValue(planetId, out data))
                    return false;
                if (requiredTier <= 1) return data.lv1Count > 0;
                if (requiredTier == 2) return data.lv2Count > 0;
                return data.lv3Count > 0;
            }
        }

        public static PlanetStarRingData GetSnapshot(int planetId)
        {
            lock (dataLock)
            {
                PlanetStarRingData src;
                if (!planetDataMap.TryGetValue(planetId, out src))
                    return null;
                return CloneData(src);
            }
        }

        public static List<PlanetStarRingData> GetAllNonGasPlanetSnapshots()
        {
            List<PlanetStarRingData> list = new List<PlanetStarRingData>();
            lock (dataLock)
            {
                foreach (var kv in planetDataMap)
                {
                    if (!kv.Value.isGasGiant)
                        list.Add(CloneData(kv.Value));
                }
            }
            list.Sort((a, b) => a.planetId.CompareTo(b.planetId));
            return list;
        }

        public static int GetCompletedPlanetCount()
        {
            int cnt = 0;
            lock (dataLock)
            {
                foreach (var kv in planetDataMap)
                {
                    if (!kv.Value.isGasGiant && kv.Value.IsConstructed)
                        cnt++;
                }
            }
            return cnt;
        }

        private static PlanetStarRingData CloneData(PlanetStarRingData src)
        {
            PlanetStarRingData dst = new PlanetStarRingData();
            dst.planetId = src.planetId;
            dst.planetName = src.planetName;
            dst.isGasGiant = src.isGasGiant;
            Array.Copy(src.buckets, dst.buckets, 360);
            Array.Copy(src.pendingPrebuildBuckets, dst.pendingPrebuildBuckets, 360);
            dst.lv1Count = src.lv1Count;
            dst.lv2Count = src.lv2Count;
            dst.lv3Count = src.lv3Count;
            dst.pendingBeltPrebuilds = src.pendingBeltPrebuilds;
            dst.poweredConsumerCount = src.poweredConsumerCount;
            dst.totalConsumerCount = src.totalConsumerCount;
            dst.unconnectedConsumerCount = src.unconnectedConsumerCount;
            dst.primaryPowerNetId = src.primaryPowerNetId;
            dst.primaryPowerServe = src.primaryPowerServe;
            dst.planetGenCapacityW = src.planetGenCapacityW;
            dst.planetDemandW = src.planetDemandW;
            dst.planetServedW = src.planetServedW;
            dst.planetDischargeW = src.planetDischargeW;
            dst.planetChargeW = src.planetChargeW;
            dst.primaryGenCapacityW = src.primaryGenCapacityW;
            dst.primaryDemandW = src.primaryDemandW;
            dst.wirelessPowerDemandW = src.wirelessPowerDemandW;
            dst.waterItemId = src.waterItemId;
            dst.totalVeinCount = src.totalVeinCount;
            dst.coveredVeinCount = src.coveredVeinCount;
            dst.totalVeinTypeCount = src.totalVeinTypeCount;
            dst.coveredVeinTypeCount = src.coveredVeinTypeCount;
            dst.totalCoveredRatePerMin = src.totalCoveredRatePerMin;
            for (int i = 0; i < src.veinStats.Count; i++)
            {
                VeinTypeCoverageStat s = src.veinStats[i];
                dst.veinStats.Add(new VeinTypeCoverageStat
                {
                    veinType = s.veinType,
                    productId = s.productId,
                    totalNodes = s.totalNodes,
                    coveredNodes = s.coveredNodes,
                    totalAmount = s.totalAmount,
                    coveredAmount = s.coveredAmount,
                    coveredRatePerSec = s.coveredRatePerSec
                });
            }
            return dst;
        }

        // 三级星环自动采矿（必须在主线程调用，确保 RemoveVeinWithComponents 与统计安全）
        public static void TickAutoMiningOnMainThread(double deltaSeconds)
        {
            if (!IsStarRingModeActive() || deltaSeconds <= 0.0)
                return;
            if (GameMain.instance == null || GameMain.instance.isMenuDemo || GameMain.isPaused || !GameMain.isRunning || GameMain.data == null)
                return;
            if (GameMain.data.factories == null || GameMain.history == null || PackageLogistic.Instance == null)
                return;

            double speedScale = GameMain.history.miningSpeedScale;
            double costRate = GameMain.history.miningCostRate;
            if (speedScale <= 0.0)
                return;

            PlanetFactory[] factories = GameMain.data.factories;
            FactoryProductionStat[] factoryStats = (GameMain.statistics != null && GameMain.statistics.production != null)
                ? GameMain.statistics.production.factoryStatPool
                : null;

            for (int f = 0; f < factories.Length; f++)
            {
                PlanetFactory pf = factories[f];
                if (pf == null || pf.planet == null || pf.planet.type == EPlanetType.Gas)
                    continue;
                if (!HasAnyCoverage(pf.planetId, 3))
                    continue;

                byte[] bucketsCopy = new byte[360];
                lock (dataLock)
                {
                    PlanetStarRingData data;
                    if (!planetDataMap.TryGetValue(pf.planetId, out data) || data.lv3Count <= 0)
                        continue;
                    Array.Copy(data.buckets, bucketsCopy, 360);
                }

                int[] productRegister = null;
                if (factoryStats != null && pf.index >= 0 && pf.index < factoryStats.Length && factoryStats[pf.index] != null)
                {
                    productRegister = factoryStats[pf.index].productRegister;
                }

                // 海洋无限资源开采（水 1000 / 硫酸 1116 等）：速度拉满，直接补满物流背包当前堆叠上限
                int waterItemId = pf.planet.waterItemId;
                if (waterItemId > 0 && LDB.items != null && LDB.items.Select(waterItemId) != null)
                {
                    int waterAdded = PackageLogistic.Instance.FillDeliveryItemToMaxFromMainThread(waterItemId);
                    if (waterAdded > 0 && productRegister != null && waterItemId < productRegister.Length)
                    {
                        lock (productRegister)
                        {
                            productRegister[waterItemId] += waterAdded;
                        }
                    }
                }

                if (pf.veinPool == null)
                    continue;

                VeinData[] veins = pf.veinPool;
                int vLimit = Math.Min(pf.veinCursor, veins.Length);

                for (int i = 1; i < vLimit; i++)
                {
                    VeinData vein = veins[i];
                    if (vein.id != i || vein.type == EVeinType.None || vein.productId <= 0 || vein.amount <= 0)
                        continue;

                    int bucket = PosToLongitudeBucket(vein.pos);
                    if (bucketsCopy[bucket] < 3)
                        continue;

                    int productId = vein.productId;
                    if (!PackageLogistic.Instance.HasDeliverySpace(productId, false))
                        continue;

                    double ratePerSec;
                    if (vein.type == EVeinType.Oil)
                    {
                        ratePerSec = vein.amount * (double)VeinData.oilSpeedMultiplier * speedScale;
                    }
                    else
                    {
                        ratePerSec = BaseSolidVeinRatePerSec * speedScale;
                    }

                    long key = ((long)pf.planetId << 32) | (uint)i;
                    VeinMineState st;
                    veinMineStates.TryGetValue(key, out st);
                    st.prodFrac += ratePerSec * deltaSeconds;

                    int produceInt = (int)Math.Floor(st.prodFrac);
                    if (produceInt <= 0)
                    {
                        veinMineStates[key] = st;
                        continue;
                    }

                    // 限制单次提取量不超过非油矿剩余储量（若消耗倍率>0）
                    if (vein.type != EVeinType.Oil && costRate > 0.0)
                    {
                        int maxByAmount = (int)Math.Ceiling(vein.amount / costRate);
                        if (produceInt > maxByAmount)
                            produceInt = maxByAmount;
                    }
                    if (produceInt <= 0)
                    {
                        veinMineStates[key] = st;
                        continue;
                    }

                    int[] addRes = PackageLogistic.Instance.AddItemFromMainThread(productId, produceInt, 0, false);
                    int added = addRes[0];
                    if (added <= 0)
                    {
                        // 背包满了，保留小数部分不溢出
                        if (st.prodFrac > 1.0) st.prodFrac = 1.0;
                        veinMineStates[key] = st;
                        continue;
                    }

                    st.prodFrac -= added;
                    if (st.prodFrac < 0.0) st.prodFrac = 0.0;

                    pf.AddVeinMiningFlagUnsafe(vein.type);
                    if (productRegister != null && productId < productRegister.Length)
                    {
                        lock (productRegister)
                        {
                            productRegister[productId] += added;
                        }
                    }

                    if (costRate > 0.0)
                    {
                        st.costFrac += added * costRate;
                        int costInt = (int)Math.Floor(st.costFrac);
                        if (costInt > 0)
                        {
                            st.costFrac -= costInt;
                            int groupIdx = veins[i].groupIndex;
                            if (vein.type == EVeinType.Oil)
                            {
                                int canSub = veins[i].amount - 2500;
                                if (canSub > 0)
                                {
                                    int actualSub = Math.Min(costInt, canSub);
                                    veins[i].amount -= actualSub;
                                    if (pf.veinGroups != null && groupIdx >= 0 && groupIdx < pf.veinGroups.Length)
                                    {
                                        pf.veinGroups[groupIdx].amount -= actualSub;
                                    }
                                }
                            }
                            else
                            {
                                int actualSub = Math.Min(costInt, veins[i].amount);
                                veins[i].amount -= actualSub;
                                if (pf.veinGroups != null && groupIdx >= 0 && groupIdx < pf.veinGroups.Length)
                                {
                                    pf.veinGroups[groupIdx].amount -= actualSub;
                                }
                                if (veins[i].amount <= 0)
                                {
                                    EVeinType vType = veins[i].type;
                                    Vector3 vPos = veins[i].pos;
                                    pf.RemoveVeinWithComponents(i);
                                    if (pf.veinGroups != null && groupIdx > 0 && groupIdx < pf.veinGroups.Length)
                                    {
                                        pf.RecalculateVeinGroup(groupIdx);
                                    }
                                    pf.NotifyVeinExhausted((int)vType, groupIdx, vPos, false);
                                    veinMineStates.Remove(key);
                                    continue;
                                }
                            }
                        }
                    }

                    veinMineStates[key] = st;
                }
            }
        }
    }

    // 二级星环无线输电补丁：
    // 1) 扫描全部非主电网列表（netPool[0..netCursor-1]）+ 直接兜底扫描 consumerPool[1..consumerCursor-1]（彻底捕获孤立/重复/脱节的已有建筑，含多层叠放研究站）；
    // 2) 同时接管 2 级星环覆盖经度内的电力节点（信号塔 Beacon、无线输电塔/卫星配电站机甲充电）及孤立发电/蓄电/能量枢纽；
    // 3) 采用严格 O(N) 原地压缩与还原，无 O(N^2) 性能隐患，并在每次结构变更/存档导出前完整还原，实现存档零污染。
    internal static class StarRingPowerPatches
    {
        private struct BorrowedConsumerNet
        {
            public int id;
            public int origNetId;
            public bool addedToTarget;
        }

        private struct RemovedListEntry
        {
            public int id;
            public int listNetId;
        }

        private struct BorrowedEntry
        {
            public int id;
            public int origNetId;
        }

        private struct BorrowedNodeEntry
        {
            public PowerNetworkStructures.Node node;
            public int origNetId;
        }

        private class BorrowedState
        {
            public int targetNetId;
            public long wirelessDemandW;
            public readonly HashSet<int> borrowedConsumerSet = new HashSet<int>();
            public readonly List<BorrowedConsumerNet> consumers = new List<BorrowedConsumerNet>();
            public readonly List<RemovedListEntry> removedConsumerListEntries = new List<RemovedListEntry>();
            public readonly List<BorrowedNodeEntry> nodes = new List<BorrowedNodeEntry>();
            public readonly List<BorrowedEntry> generators = new List<BorrowedEntry>();
            public readonly List<BorrowedEntry> accumulators = new List<BorrowedEntry>();
            public readonly List<BorrowedEntry> exchangers = new List<BorrowedEntry>();
            public readonly HashSet<int> dirtyNetIds = new HashSet<int>();
        }

        private static readonly object stateMapLock = new object();
        private static readonly Dictionary<PowerSystem, BorrowedState> borrowedStates = new Dictionary<PowerSystem, BorrowedState>();

        private static BorrowedState GetOrCreateState(PowerSystem ps)
        {
            lock (stateMapLock)
            {
                BorrowedState st;
                if (!borrowedStates.TryGetValue(ps, out st))
                {
                    st = new BorrowedState();
                    borrowedStates[ps] = st;
                }
                return st;
            }
        }

        private static void RemoveFromTailOrSearch(List<int> list, int value)
        {
            if (list == null || list.Count == 0)
                return;
            int last = list.Count - 1;
            if (list[last] == value)
            {
                list.RemoveAt(last);
                return;
            }
            list.Remove(value);
        }

        private static void RemoveNodeFromTailOrSearch(List<PowerNetworkStructures.Node> list, PowerNetworkStructures.Node node)
        {
            if (list == null || list.Count == 0 || node == null)
                return;
            int last = list.Count - 1;
            if (ReferenceEquals(list[last], node))
            {
                list.RemoveAt(last);
                return;
            }
            list.Remove(node);
        }

        private static void SortAndDeduplicate(List<int> list)
        {
            if (list == null || list.Count <= 1)
                return;
            list.Sort();
            int write = 1;
            int prev = list[0];
            for (int i = 1; i < list.Count; i++)
            {
                int cur = list[i];
                if (cur != prev)
                {
                    list[write++] = cur;
                    prev = cur;
                }
            }
            if (write < list.Count)
            {
                list.RemoveRange(write, list.Count - write);
            }
        }

        private static void RestoreBorrowed(PowerSystem ps)
        {
            if (ps == null)
                return;
            BorrowedState st;
            lock (stateMapLock)
            {
                if (!borrowedStates.TryGetValue(ps, out st))
                    return;
            }

            if (st.consumers.Count == 0 && st.removedConsumerListEntries.Count == 0 && st.nodes.Count == 0
                && st.generators.Count == 0 && st.accumulators.Count == 0 && st.exchangers.Count == 0)
            {
                st.targetNetId = 0;
                return;
            }

            PowerNetwork[] netPool = ps.netPool;
            PowerNetwork targetNet = (st.targetNetId > 0 && netPool != null && st.targetNetId < netPool.Length)
                ? netPool[st.targetNetId]
                : null;

            // 1a. 从主网移除临时加入的用电设施，并还原其原始 networkId（严格 O(N) 尾部弹出）
            PowerConsumerComponent[] cPool = ps.consumerPool;
            for (int i = st.consumers.Count - 1; i >= 0; i--)
            {
                BorrowedConsumerNet e = st.consumers[i];
                if (e.addedToTarget && targetNet != null)
                {
                    RemoveFromTailOrSearch(targetNet.consumers, e.id);
                }
                if (cPool != null && e.id > 0 && e.id < cPool.Length && cPool[e.id].id == e.id)
                {
                    if (cPool[e.id].networkId == st.targetNetId)
                    {
                        cPool[e.id].networkId = e.origNetId;
                    }
                }
            }
            st.consumers.Clear();
            st.borrowedConsumerSet.Clear();

            // 1b. 将临时从源网络列表移出的用电设施还原回原列表（批量追加 + O(N log N) 排序去重，无 O(N^2) 插入）
            st.dirtyNetIds.Clear();
            for (int i = 0; i < st.removedConsumerListEntries.Count; i++)
            {
                RemovedListEntry re = st.removedConsumerListEntries[i];
                if (cPool == null || re.id <= 0 || re.id >= cPool.Length || cPool[re.id].id != re.id)
                    continue;
                if (netPool != null && re.listNetId >= 0 && re.listNetId < netPool.Length)
                {
                    PowerNetwork origNet = netPool[re.listNetId];
                    if (origNet != null && origNet.id == re.listNetId && origNet.consumers != null)
                    {
                        origNet.consumers.Add(re.id);
                        st.dirtyNetIds.Add(re.listNetId);
                    }
                }
            }
            foreach (int dNetId in st.dirtyNetIds)
            {
                if (netPool != null && dNetId >= 0 && dNetId < netPool.Length && netPool[dNetId] != null)
                {
                    SortAndDeduplicate(netPool[dNetId].consumers);
                }
            }
            st.removedConsumerListEntries.Clear();

            // 2. 还原电力节点（含信号塔 Beacon、无线输电塔/卫星配电站）
            PowerNodeComponent[] nPool = ps.nodePool;
            for (int i = st.nodes.Count - 1; i >= 0; i--)
            {
                BorrowedNodeEntry e = st.nodes[i];
                if (targetNet != null)
                {
                    RemoveNodeFromTailOrSearch(targetNet.nodes, e.node);
                }
                int nid = e.node != null ? e.node.id : 0;
                if (nPool != null && nid > 0 && nid < nPool.Length && nPool[nid].id == nid)
                {
                    if (nPool[nid].networkId == st.targetNetId)
                    {
                        nPool[nid].networkId = e.origNetId;
                    }
                    if (netPool != null && e.origNetId > 0 && e.origNetId < netPool.Length)
                    {
                        PowerNetwork origNet = netPool[e.origNetId];
                        if (origNet != null && origNet.id == e.origNetId && origNet.nodes != null && !origNet.nodes.Contains(e.node))
                        {
                            origNet.nodes.Add(e.node);
                        }
                    }
                }
            }
            st.nodes.Clear();

            // 3. 还原发电设施
            st.dirtyNetIds.Clear();
            PowerGeneratorComponent[] gPool = ps.genPool;
            for (int i = st.generators.Count - 1; i >= 0; i--)
            {
                BorrowedEntry e = st.generators[i];
                if (targetNet != null)
                {
                    RemoveFromTailOrSearch(targetNet.generators, e.id);
                }
                if (gPool != null && e.id > 0 && e.id < gPool.Length && gPool[e.id].id == e.id)
                {
                    if (gPool[e.id].networkId == st.targetNetId)
                    {
                        gPool[e.id].networkId = e.origNetId;
                    }
                    if (netPool != null && e.origNetId > 0 && e.origNetId < netPool.Length)
                    {
                        PowerNetwork origNet = netPool[e.origNetId];
                        if (origNet != null && origNet.id == e.origNetId && origNet.generators != null)
                        {
                            origNet.generators.Add(e.id);
                            st.dirtyNetIds.Add(e.origNetId);
                        }
                    }
                }
            }
            foreach (int dNetId in st.dirtyNetIds)
            {
                if (netPool != null && dNetId > 0 && dNetId < netPool.Length && netPool[dNetId] != null)
                    SortAndDeduplicate(netPool[dNetId].generators);
            }
            st.generators.Clear();

            // 4. 还原蓄电池
            st.dirtyNetIds.Clear();
            PowerAccumulatorComponent[] aPool = ps.accPool;
            for (int i = st.accumulators.Count - 1; i >= 0; i--)
            {
                BorrowedEntry e = st.accumulators[i];
                if (targetNet != null)
                {
                    RemoveFromTailOrSearch(targetNet.accumulators, e.id);
                }
                if (aPool != null && e.id > 0 && e.id < aPool.Length && aPool[e.id].id == e.id)
                {
                    if (aPool[e.id].networkId == st.targetNetId)
                    {
                        aPool[e.id].networkId = e.origNetId;
                    }
                    if (netPool != null && e.origNetId > 0 && e.origNetId < netPool.Length)
                    {
                        PowerNetwork origNet = netPool[e.origNetId];
                        if (origNet != null && origNet.id == e.origNetId && origNet.accumulators != null)
                        {
                            origNet.accumulators.Add(e.id);
                            st.dirtyNetIds.Add(e.origNetId);
                        }
                    }
                }
            }
            foreach (int dNetId in st.dirtyNetIds)
            {
                if (netPool != null && dNetId > 0 && dNetId < netPool.Length && netPool[dNetId] != null)
                    SortAndDeduplicate(netPool[dNetId].accumulators);
            }
            st.accumulators.Clear();

            // 5. 还原能量枢纽
            st.dirtyNetIds.Clear();
            PowerExchangerComponent[] ePool = ps.excPool;
            for (int i = st.exchangers.Count - 1; i >= 0; i--)
            {
                BorrowedEntry e = st.exchangers[i];
                if (targetNet != null)
                {
                    RemoveFromTailOrSearch(targetNet.exchangers, e.id);
                }
                if (ePool != null && e.id > 0 && e.id < ePool.Length && ePool[e.id].id == e.id)
                {
                    if (ePool[e.id].networkId == st.targetNetId)
                    {
                        ePool[e.id].networkId = e.origNetId;
                    }
                    if (netPool != null && e.origNetId > 0 && e.origNetId < netPool.Length)
                    {
                        PowerNetwork origNet = netPool[e.origNetId];
                        if (origNet != null && origNet.id == e.origNetId && origNet.exchangers != null)
                        {
                            origNet.exchangers.Add(e.id);
                            st.dirtyNetIds.Add(e.origNetId);
                        }
                    }
                }
            }
            foreach (int dNetId in st.dirtyNetIds)
            {
                if (netPool != null && dNetId > 0 && dNetId < netPool.Length && netPool[dNetId] != null)
                    SortAndDeduplicate(netPool[dNetId].exchangers);
            }
            st.exchangers.Clear();
            st.dirtyNetIds.Clear();

            st.targetNetId = 0;
        }

        private static int FindPrimaryPowerNetwork(PowerSystem ps)
        {
            if (ps == null || ps.netPool == null)
                return 0;
            int bestId = 0;
            long bestScore = -1;
            int limit = Math.Min(ps.netCursor, ps.netPool.Length);
            for (int id = 1; id < limit; id++)
            {
                PowerNetwork net = ps.netPool[id];
                if (net == null || net.id != id)
                    continue;

                int supplyCount = (net.generators != null ? net.generators.Count : 0)
                    + (net.exchangers != null ? net.exchangers.Count : 0)
                    + (net.accumulators != null ? net.accumulators.Count : 0);
                if (supplyCount == 0 && net.energyCapacity <= 0 && net.energyStored <= 0)
                    continue;

                long score = net.energyCapacity + net.energyDischarge + (net.energyStored > 0 ? 1000L : 0L) + supplyCount;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = id;
                }
            }
            return bestId;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "GameTick")]
        private static void PowerSystem_GameTick_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);

            if (!StarRingManager.IsStarRingModeActive())
                return;
            if (__instance == null || __instance.factory == null || __instance.planet == null || __instance.planet.type == EPlanetType.Gas)
                return;

            PlanetFactory pf = __instance.factory;
            if (!StarRingManager.HasAnyCoverage(pf.planetId, 2))
            {
                StarRingManager.UpdatePlanetPowerStats(pf.planetId, 0, 0L, 0, 0f);
                return;
            }

            int targetNetId = FindPrimaryPowerNetwork(__instance);
            if (targetNetId <= 0 || __instance.netPool == null || targetNetId >= __instance.netPool.Length)
            {
                StarRingManager.UpdatePlanetPowerStats(pf.planetId, 0, 0L, 0, 0f);
                return;
            }

            PowerNetwork targetNet = __instance.netPool[targetNetId];
            if (targetNet == null || targetNet.id != targetNetId || targetNet.consumers == null)
                return;

            EntityData[] entities = pf.entityPool;
            if (entities == null)
                return;

            BorrowedState st = GetOrCreateState(__instance);
            st.targetNetId = targetNetId;
            st.wirelessDemandW = 0L;

            PowerConsumerComponent[] consumers = __instance.consumerPool;
            PowerNodeComponent[] nodes = __instance.nodePool;
            PowerGeneratorComponent[] gens = __instance.genPool;
            PowerAccumulatorComponent[] accs = __instance.accPool;
            PowerExchangerComponent[] excs = __instance.excPool;

            int netLimit = Math.Min(__instance.netCursor, __instance.netPool.Length);

            // 阶段 A：遍历全部非主电网列表（严格 O(N) 原地压缩）
            for (int nid = 0; nid < netLimit; nid++)
            {
                if (nid == targetNetId)
                    continue;

                PowerNetwork srcNet = __instance.netPool[nid];
                if (srcNet == null || srcNet.id != nid)
                    continue;

                // 1. 接管该网络中所有处于 2 级星环覆盖经度内的用电设施（含 netPool[0] 离网与孤立无电/欠电子网）
                if (consumers != null && srcNet.consumers != null && srcNet.consumers.Count > 0)
                {
                    List<int> srcList = srcNet.consumers;
                    int writeIdx = 0;
                    int srcCount = srcList.Count;
                    for (int i = 0; i < srcCount; i++)
                    {
                        int cid = srcList[i];
                        bool borrow = false;
                        if (cid > 0 && cid < consumers.Length)
                        {
                            PowerConsumerComponent pc = consumers[cid];
                            if (pc.id == cid && pc.entityId > 0 && pc.entityId < entities.Length
                                && StarRingManager.IsPositionCovered(pf, entities[pc.entityId].pos, 2))
                            {
                                borrow = true;
                                st.removedConsumerListEntries.Add(new RemovedListEntry { id = cid, listNetId = nid });
                                if (st.borrowedConsumerSet.Add(cid))
                                {
                                    int origNet = pc.networkId;
                                    bool needAdd = (origNet != targetNetId);
                                    if (needAdd)
                                    {
                                        consumers[cid].networkId = targetNetId;
                                        targetNet.consumers.Add(cid);
                                    }
                                    st.consumers.Add(new BorrowedConsumerNet { id = cid, origNetId = origNet, addedToTarget = needAdd });
                                    if (needAdd)
                                    {
                                        st.wirelessDemandW += pc.requiredEnergy * 60L;
                                    }
                                }
                            }
                        }
                        if (!borrow)
                        {
                            srcList[writeIdx++] = cid;
                        }
                    }
                    if (writeIdx < srcCount)
                    {
                        srcList.RemoveRange(writeIdx, srcCount - writeIdx);
                    }
                }

                if (nid == 0)
                    continue;

                // 2. 接管孤立子电网中处于 2 级星环覆盖内的电力节点（信号塔 Beacon、无线输电塔/卫星配电站充电节点等）
                if (nodes != null && srcNet.nodes != null && targetNet.nodes != null && srcNet.nodes.Count > 0)
                {
                    List<PowerNetworkStructures.Node> srcNodes = srcNet.nodes;
                    int writeIdx = 0;
                    int srcCount = srcNodes.Count;
                    for (int i = 0; i < srcCount; i++)
                    {
                        PowerNetworkStructures.Node node = srcNodes[i];
                        bool borrow = false;
                        if (node != null && node.id > 0 && node.id < nodes.Length)
                        {
                            PowerNodeComponent pn = nodes[node.id];
                            if (pn.id == node.id && pn.entityId > 0 && pn.entityId < entities.Length
                                && StarRingManager.IsPositionCovered(pf, entities[pn.entityId].pos, 2))
                            {
                                borrow = true;
                                nodes[node.id].networkId = targetNetId;
                                targetNet.nodes.Add(node);
                                st.nodes.Add(new BorrowedNodeEntry { node = node, origNetId = nid });
                            }
                        }
                        if (!borrow)
                        {
                            srcNodes[writeIdx++] = node;
                        }
                    }
                    if (writeIdx < srcCount)
                    {
                        srcNodes.RemoveRange(writeIdx, srcCount - writeIdx);
                    }
                }

                // 3. 合并孤立子电网中处于 2 级星环覆盖内的发电设施
                if (gens != null && srcNet.generators != null && targetNet.generators != null && srcNet.generators.Count > 0)
                {
                    List<int> srcGens = srcNet.generators;
                    int writeIdx = 0;
                    int srcCount = srcGens.Count;
                    for (int i = 0; i < srcCount; i++)
                    {
                        int gid = srcGens[i];
                        bool borrow = false;
                        if (gid > 0 && gid < gens.Length)
                        {
                            PowerGeneratorComponent pg = gens[gid];
                            if (pg.id == gid && pg.entityId > 0 && pg.entityId < entities.Length
                                && StarRingManager.IsPositionCovered(pf, entities[pg.entityId].pos, 2))
                            {
                                borrow = true;
                                gens[gid].networkId = targetNetId;
                                targetNet.generators.Add(gid);
                                st.generators.Add(new BorrowedEntry { id = gid, origNetId = nid });
                            }
                        }
                        if (!borrow)
                        {
                            srcGens[writeIdx++] = gid;
                        }
                    }
                    if (writeIdx < srcCount)
                    {
                        srcGens.RemoveRange(writeIdx, srcCount - writeIdx);
                    }
                }

                // 4. 合并孤立子电网中处于 2 级星环覆盖内的蓄电池
                if (accs != null && srcNet.accumulators != null && targetNet.accumulators != null && srcNet.accumulators.Count > 0)
                {
                    List<int> srcAccs = srcNet.accumulators;
                    int writeIdx = 0;
                    int srcCount = srcAccs.Count;
                    for (int i = 0; i < srcCount; i++)
                    {
                        int aid = srcAccs[i];
                        bool borrow = false;
                        if (aid > 0 && aid < accs.Length)
                        {
                            PowerAccumulatorComponent pa = accs[aid];
                            if (pa.id == aid && pa.entityId > 0 && pa.entityId < entities.Length
                                && StarRingManager.IsPositionCovered(pf, entities[pa.entityId].pos, 2))
                            {
                                borrow = true;
                                accs[aid].networkId = targetNetId;
                                targetNet.accumulators.Add(aid);
                                st.accumulators.Add(new BorrowedEntry { id = aid, origNetId = nid });
                            }
                        }
                        if (!borrow)
                        {
                            srcAccs[writeIdx++] = aid;
                        }
                    }
                    if (writeIdx < srcCount)
                    {
                        srcAccs.RemoveRange(writeIdx, srcCount - writeIdx);
                    }
                }

                // 5. 合并孤立子电网中处于 2 级星环覆盖内的能量枢纽
                if (excs != null && srcNet.exchangers != null && targetNet.exchangers != null && srcNet.exchangers.Count > 0)
                {
                    List<int> srcExcs = srcNet.exchangers;
                    int writeIdx = 0;
                    int srcCount = srcExcs.Count;
                    for (int i = 0; i < srcCount; i++)
                    {
                        int eid = srcExcs[i];
                        bool borrow = false;
                        if (eid > 0 && eid < excs.Length)
                        {
                            PowerExchangerComponent pe = excs[eid];
                            if (pe.id == eid && pe.entityId > 0 && pe.entityId < entities.Length
                                && StarRingManager.IsPositionCovered(pf, entities[pe.entityId].pos, 2))
                            {
                                borrow = true;
                                excs[eid].networkId = targetNetId;
                                targetNet.exchangers.Add(eid);
                                st.exchangers.Add(new BorrowedEntry { id = eid, origNetId = nid });
                            }
                        }
                        if (!borrow)
                        {
                            srcExcs[writeIdx++] = eid;
                        }
                    }
                    if (writeIdx < srcCount)
                    {
                        srcExcs.RemoveRange(writeIdx, srcCount - writeIdx);
                    }
                }
            }

            // 阶段 B：直接兜底扫描 consumerPool[1..consumerCursor-1]
            // 彻底捕获任何未出现在 netPool[*].consumers 中的游离/脱节用电设施（如旧存档多层研究站、拆电线杆遗留孤儿节点等）
            if (consumers != null)
            {
                int cLimit = Math.Min(__instance.consumerCursor, consumers.Length);
                for (int cid = 1; cid < cLimit; cid++)
                {
                    PowerConsumerComponent pc = consumers[cid];
                    if (pc.id != cid || pc.networkId == targetNetId || pc.entityId <= 0 || pc.entityId >= entities.Length)
                        continue;
                    if (st.borrowedConsumerSet.Contains(cid))
                        continue;

                    if (StarRingManager.IsPositionCovered(pf, entities[pc.entityId].pos, 2))
                    {
                        int origNet = pc.networkId;
                        st.borrowedConsumerSet.Add(cid);
                        consumers[cid].networkId = targetNetId;
                        targetNet.consumers.Add(cid);
                        st.consumers.Add(new BorrowedConsumerNet { id = cid, origNetId = origNet, addedToTarget = true });
                        st.wirelessDemandW += pc.requiredEnergy * 60L;
                    }
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PowerSystem), "GameTick")]
        private static void PowerSystem_GameTick_Postfix(PowerSystem __instance)
        {
            if (!StarRingManager.IsStarRingModeActive() || __instance == null || __instance.factory == null)
                return;

            BorrowedState st;
            lock (stateMapLock)
            {
                if (!borrowedStates.TryGetValue(__instance, out st))
                    return;
            }

            float serve = 0f;
            if (st.targetNetId > 0 && __instance.networkServes != null && st.targetNetId < __instance.networkServes.Length)
            {
                serve = __instance.networkServes[st.targetNetId];
            }
            StarRingManager.UpdatePlanetPowerStats(__instance.factory.planetId, st.consumers.Count, st.wirelessDemandW, st.targetNetId, serve);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PowerSystem), "Import")]
        private static void PowerSystem_Import_Postfix(PowerSystem __instance)
        {
            if (__instance == null)
                return;
            lock (stateMapLock)
            {
                borrowedStates.Remove(__instance);
            }
            StarRingManager.RefreshAllPlanetsIfNeeded(true);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "Export")]
        private static void PowerSystem_Export_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "OnConsumerAdded")]
        private static void PowerSystem_OnConsumerAdded_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "OnNodeAdded")]
        private static void PowerSystem_OnNodeAdded_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "OnNodeRemoving")]
        private static void PowerSystem_OnNodeRemoving_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "OnConsumerRemoving")]
        private static void PowerSystem_OnConsumerRemoving_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "RemoveNetwork")]
        private static void PowerSystem_RemoveNetwork_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "Free")]
        private static void PowerSystem_Free_Prefix(PowerSystem __instance)
        {
            RestoreBorrowed(__instance);
            lock (stateMapLock)
            {
                borrowedStates.Remove(__instance);
            }
        }
    }
}
