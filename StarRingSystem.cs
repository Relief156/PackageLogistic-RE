using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PackageLogistic
{
    public class PlanetStarRingData
    {
        public int planetId;
        public string planetName = "";
        public bool isGasGiant;
        public readonly byte[] buckets = new byte[360];
        public int lv1Count;
        public int lv2Count;
        public int lv3Count;
        public int poweredConsumerCount;
        public int primaryPowerNetId;
        public float primaryPowerServe;
        public int coveredVeinCount;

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
            bool isGas = pf.planet.type == EPlanetType.Gas;

            if (!isGas && pf.cargoTraffic != null && pf.cargoTraffic.beltPool != null && pf.entityPool != null)
            {
                float radius = pf.planet.realRadius;
                float minR = radius + MinHeightAboveSurface;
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

            int c1 = 0, c2 = 0, c3 = 0;
            for (int b = 0; b < 360; b++)
            {
                byte t = newBuckets[b];
                if (t >= 1) c1++;
                if (t >= 2) c2++;
                if (t >= 3) c3++;
            }

            int coveredVeins = 0;
            if (!isGas && c3 > 0 && pf.veinPool != null)
            {
                VeinData[] veins = pf.veinPool;
                int vLimit = Math.Min(pf.veinCursor, veins.Length);
                for (int v = 1; v < vLimit; v++)
                {
                    if (veins[v].id == v && veins[v].type != EVeinType.None && veins[v].amount > 0)
                    {
                        int vb = PosToLongitudeBucket(veins[v].pos);
                        if (newBuckets[vb] >= 3)
                            coveredVeins++;
                    }
                }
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
                data.lv1Count = c1;
                data.lv2Count = c2;
                data.lv3Count = c3;
                data.coveredVeinCount = coveredVeins;
            }
        }

        public static void UpdatePlanetPowerStats(int planetId, int poweredCount, int netId, float serveRatio)
        {
            lock (dataLock)
            {
                PlanetStarRingData data;
                if (planetDataMap.TryGetValue(planetId, out data))
                {
                    data.poweredConsumerCount = poweredCount;
                    data.primaryPowerNetId = netId;
                    data.primaryPowerServe = serveRatio;
                }
            }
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
            dst.lv1Count = src.lv1Count;
            dst.lv2Count = src.lv2Count;
            dst.lv3Count = src.lv3Count;
            dst.poweredConsumerCount = src.poweredConsumerCount;
            dst.primaryPowerNetId = src.primaryPowerNetId;
            dst.primaryPowerServe = src.primaryPowerServe;
            dst.coveredVeinCount = src.coveredVeinCount;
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
                if (pf == null || pf.planet == null || pf.planet.type == EPlanetType.Gas || pf.veinPool == null)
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

    // 二级星环无线输电补丁：将覆盖经度内未接电网的用电建筑临时接入当前星球主电网，真实消耗星球发电量且存档零污染
    internal static class StarRingPowerPatches
    {
        private class BorrowedState
        {
            public int targetNetId;
            public readonly List<int> consumerIds = new List<int>();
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
            if (st.consumerIds.Count == 0)
            {
                st.targetNetId = 0;
                return;
            }

            if (st.targetNetId > 0 && ps.netPool != null && st.targetNetId < ps.netPool.Length)
            {
                PowerNetwork net = ps.netPool[st.targetNetId];
                if (net != null && net.consumers != null)
                {
                    // 优先从尾部快速移除（因为我们是从尾部 Add 进去的）
                    for (int i = st.consumerIds.Count - 1; i >= 0; i--)
                    {
                        int cid = st.consumerIds[i];
                        int lastIdx = net.consumers.Count - 1;
                        if (lastIdx >= 0 && net.consumers[lastIdx] == cid)
                        {
                            net.consumers.RemoveAt(lastIdx);
                        }
                        else
                        {
                            net.consumers.Remove(cid);
                        }
                    }
                }
            }

            if (ps.consumerPool != null)
            {
                for (int i = 0; i < st.consumerIds.Count; i++)
                {
                    int cid = st.consumerIds[i];
                    if (cid > 0 && cid < ps.consumerPool.Length && ps.consumerPool[cid].id == cid)
                    {
                        if (ps.consumerPool[cid].networkId == st.targetNetId)
                        {
                            ps.consumerPool[cid].networkId = 0;
                        }
                    }
                }
            }

            st.consumerIds.Clear();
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
                if (supplyCount == 0 && net.energyCapacity <= 0)
                    continue;

                long score = net.energyCapacity > 0 ? net.energyCapacity : supplyCount;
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
                StarRingManager.UpdatePlanetPowerStats(pf.planetId, 0, 0, 0f);
                return;
            }

            int targetNetId = FindPrimaryPowerNetwork(__instance);
            if (targetNetId <= 0 || __instance.netPool == null || __instance.netPool.Length == 0)
            {
                StarRingManager.UpdatePlanetPowerStats(pf.planetId, 0, 0, 0f);
                return;
            }

            PowerNetwork unconnected = __instance.netPool[0];
            PowerNetwork targetNet = __instance.netPool[targetNetId];
            if (unconnected == null || unconnected.consumers == null || targetNet == null || targetNet.consumers == null)
                return;

            BorrowedState st = GetOrCreateState(__instance);
            st.targetNetId = targetNetId;

            PowerConsumerComponent[] consumers = __instance.consumerPool;
            EntityData[] entities = pf.entityPool;
            int count = unconnected.consumers.Count;
            for (int i = 0; i < count; i++)
            {
                int cid = unconnected.consumers[i];
                if (cid <= 0 || cid >= consumers.Length)
                    continue;
                PowerConsumerComponent pc = consumers[cid];
                if (pc.id != cid || pc.networkId != 0 || pc.entityId <= 0 || pc.entityId >= entities.Length)
                    continue;

                if (StarRingManager.IsPositionCovered(pf, entities[pc.entityId].pos, 2))
                {
                    consumers[cid].networkId = targetNetId;
                    targetNet.consumers.Add(cid);
                    st.consumerIds.Add(cid);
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
            StarRingManager.UpdatePlanetPowerStats(__instance.factory.planetId, st.consumerIds.Count, st.targetNetId, serve);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PowerSystem), "Export")]
        private static void PowerSystem_Export_Prefix(PowerSystem __instance)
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
