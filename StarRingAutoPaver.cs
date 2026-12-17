using System;
using System.Collections.Generic;
using UnityEngine;

namespace PackageLogistic
{
    internal static class StarRingAutoPaver
    {
        // 赤道 10 格高传送带（与 DSP 原生 BuildTool_Path 高度公式一致：realRadius + 0.2 + altitude * 1.3333333）
        public const int TargetAltitude = 10;
        private const float BeltMatchRadiusSqr = 0.55f * 0.55f;
        private const float BlockerRadiusSqr = 0.65f * 0.65f;

        private struct SpatialObj
        {
            public int id;          // >0 entityId, >0 prebuildId（按所在列表区分）
            public Vector3 pos;
            public int protoId;
            public byte beltTier;   // 0 = 非传送带
        }

        public struct PavePlanSummary
        {
            public bool canExecute;
            public string blockReason;
            public int totalSteps;
            public int emptySlots;
            public int lowerPrebuilds;
            public int lowerBuiltBelts;
            public int readyBelts;
            public int readyPrebuilds;
            public int blockedSlots;
        }

        public static int GetBeltProtoId(int tier)
        {
            if (tier == 3) return 2003;
            if (tier == 2) return 2002;
            return 2001;
        }

        public static string GetBeltName(int tier)
        {
            ItemProto p = LDB.items != null ? LDB.items.Select(GetBeltProtoId(tier)) : null;
            if (p != null && !string.IsNullOrEmpty(p.name))
                return p.name;
            if (tier == 3) return "极速传送带";
            if (tier == 2) return "高速传送带";
            return "传送带";
        }

        public static int GetEquatorStepCount(PlanetData planet)
        {
            int segment = 200;
            if (planet != null && planet.aux != null && planet.aux.mainGrid != null && planet.aux.mainGrid.segment > 0)
            {
                segment = planet.aux.mainGrid.segment;
            }
            int segCount = PlanetGrid.DetermineLongitudeSegmentCount(0, segment);
            int steps = segCount * 5;
            return steps > 0 ? steps : 1000;
        }

        private static float GetTargetBeltRadius(PlanetData planet)
        {
            return planet.realRadius + 0.2f + TargetAltitude * 1.3333333f;
        }

        private static Vector3 GetStepPosition(int stepIdx, int totalSteps, float beltRadius)
        {
            float lonRad = ((float)stepIdx / (float)totalSteps) * (Mathf.PI * 2f);
            return new Vector3(Mathf.Sin(lonRad), 0f, -Mathf.Cos(lonRad)) * beltRadius;
        }

        private static void CollectEquatorSpatialBuckets(
            PlanetFactory pf,
            float beltRadius,
            out List<SpatialObj>[] entityBuckets,
            out List<SpatialObj>[] prebuildBuckets)
        {
            entityBuckets = new List<SpatialObj>[360];
            prebuildBuckets = new List<SpatialObj>[360];

            float minR = beltRadius - 2.6f;
            float maxR = beltRadius + 2.6f;

            if (pf.entityPool != null)
            {
                EntityData[] entities = pf.entityPool;
                int eLimit = Math.Min(pf.entityCursor, entities.Length);
                for (int i = 1; i < eLimit; i++)
                {
                    EntityData ed = entities[i];
                    if (ed.id != i)
                        continue;
                    if (Mathf.Abs(ed.pos.y) > 3.2f)
                        continue;
                    float r = ed.pos.magnitude;
                    if (r < minR || r > maxR)
                        continue;

                    int b = StarRingManager.PosToLongitudeBucket(ed.pos);
                    if (entityBuckets[b] == null)
                        entityBuckets[b] = new List<SpatialObj>(4);
                    entityBuckets[b].Add(new SpatialObj
                    {
                        id = i,
                        pos = ed.pos,
                        protoId = ed.protoId,
                        beltTier = StarRingManager.GetBeltTier(ed.protoId, 0)
                    });
                }
            }

            if (pf.prebuildPool != null)
            {
                PrebuildData[] prebuilds = pf.prebuildPool;
                int pLimit = Math.Min(pf.prebuildCursor, prebuilds.Length);
                for (int i = 1; i < pLimit; i++)
                {
                    PrebuildData pb = prebuilds[i];
                    if (pb.id != i || pb.isDestroyed)
                        continue;
                    if (Mathf.Abs(pb.pos.y) > 3.2f)
                        continue;
                    float r = pb.pos.magnitude;
                    if (r < minR || r > maxR)
                        continue;

                    int b = StarRingManager.PosToLongitudeBucket(pb.pos);
                    if (prebuildBuckets[b] == null)
                        prebuildBuckets[b] = new List<SpatialObj>(4);
                    prebuildBuckets[b].Add(new SpatialObj
                    {
                        id = i,
                        pos = pb.pos,
                        protoId = pb.protoId,
                        beltTier = StarRingManager.GetBeltTier(pb.protoId, 0)
                    });
                }
            }
        }

        private static bool FindNearestInBuckets(
            List<SpatialObj>[] buckets,
            Vector3 pos,
            float maxDistSqr,
            bool beltsOnly,
            out SpatialObj found)
        {
            found = default(SpatialObj);
            int centerBucket = StarRingManager.PosToLongitudeBucket(pos);
            float bestDistSqr = maxDistSqr;
            bool hit = false;

            for (int d = -1; d <= 1; d++)
            {
                int b = (centerBucket + d + 360) % 360;
                List<SpatialObj> list = buckets[b];
                if (list == null)
                    continue;
                for (int i = 0; i < list.Count; i++)
                {
                    SpatialObj obj = list[i];
                    if (beltsOnly && obj.beltTier == 0)
                        continue;
                    if (!beltsOnly && obj.beltTier > 0)
                        continue;
                    float sqr = (obj.pos - pos).sqrMagnitude;
                    if (sqr < bestDistSqr)
                    {
                        bestDistSqr = sqr;
                        found = obj;
                        hit = true;
                    }
                }
            }
            return hit;
        }

        public static PavePlanSummary EvaluatePlan(int planetId, int targetTier)
        {
            PavePlanSummary sum = default(PavePlanSummary);

            if (targetTier < 1 || targetTier > 3)
            {
                sum.blockReason = "无效星环等级";
                return sum;
            }
            if (GameMain.localPlanet == null || GameMain.localPlanet.id != planetId)
            {
                sum.blockReason = "需前往该星球铺设";
                return sum;
            }
            PlanetData planet = GameMain.localPlanet;
            if (planet.type == EPlanetType.Gas)
            {
                sum.blockReason = "气态巨星不可铺设";
                return sum;
            }
            PlanetFactory pf = planet.factory;
            if (pf == null || planet.physics == null || planet.factoryModel == null)
            {
                sum.blockReason = "星球工厂尚未加载";
                return sum;
            }

            int beltProtoId = GetBeltProtoId(targetTier);
            ItemProto targetProto = LDB.items != null ? LDB.items.Select(beltProtoId) : null;
            if (targetProto == null)
            {
                sum.blockReason = "未找到传送带原型";
                return sum;
            }
            bool unlocked = GameMain.sandboxToolsEnabled
                || (GameMain.history != null && GameMain.history.ItemUnlocked(beltProtoId));
            if (!unlocked)
            {
                sum.blockReason = "需先解锁" + GetBeltName(targetTier);
                return sum;
            }

            int totalSteps = GetEquatorStepCount(planet);
            float beltRadius = GetTargetBeltRadius(planet);
            sum.totalSteps = totalSteps;

            List<SpatialObj>[] entityBuckets;
            List<SpatialObj>[] prebuildBuckets;
            CollectEquatorSpatialBuckets(pf, beltRadius, out entityBuckets, out prebuildBuckets);

            for (int k = 0; k < totalSteps; k++)
            {
                Vector3 pos = GetStepPosition(k, totalSteps, beltRadius);
                SpatialObj obj;
                if (FindNearestInBuckets(entityBuckets, pos, BeltMatchRadiusSqr, true, out obj))
                {
                    if (obj.beltTier >= targetTier) sum.readyBelts++;
                    else sum.lowerBuiltBelts++;
                }
                else if (FindNearestInBuckets(prebuildBuckets, pos, BeltMatchRadiusSqr, true, out obj))
                {
                    if (obj.beltTier >= targetTier) sum.readyPrebuilds++;
                    else sum.lowerPrebuilds++;
                }
                else if (FindNearestInBuckets(entityBuckets, pos, BlockerRadiusSqr, false, out obj)
                    || FindNearestInBuckets(prebuildBuckets, pos, BlockerRadiusSqr, false, out obj))
                {
                    sum.blockedSlots++;
                }
                else
                {
                    sum.emptySlots++;
                }
            }

            if (sum.emptySlots == 0 && sum.lowerPrebuilds == 0 && sum.lowerBuiltBelts == 0)
            {
                sum.canExecute = false;
                sum.blockReason = sum.readyPrebuilds > 0 ? "虚影已就绪 · 等待无人机" : "✓ 该等级星环已成环";
                return sum;
            }

            sum.canExecute = true;
            return sum;
        }

        // 在当前星球赤道 10 格高放置完整的预建造虚影闭环（itemRequired = 1，由机甲/战场基站无人机取物填充）
        public static bool ExecutePavePrebuilds(int planetId, int targetTier, out string message)
        {
            PavePlanSummary check = EvaluatePlan(planetId, targetTier);
            if (!check.canExecute)
            {
                message = string.IsNullOrEmpty(check.blockReason) ? "当前无法铺设" : check.blockReason;
                return false;
            }

            PlanetData planet = GameMain.localPlanet;
            PlanetFactory pf = planet.factory;
            int beltProtoId = GetBeltProtoId(targetTier);
            ItemProto targetProto = LDB.items.Select(beltProtoId);
            PlayerAction_Build actionBuild = (GameMain.mainPlayer != null && GameMain.mainPlayer.controller != null)
                ? GameMain.mainPlayer.controller.actionBuild
                : null;

            int totalSteps = check.totalSteps;
            float beltRadius = GetTargetBeltRadius(planet);

            List<SpatialObj>[] entityBuckets;
            List<SpatialObj>[] prebuildBuckets;
            CollectEquatorSpatialBuckets(pf, beltRadius, out entityBuckets, out prebuildBuckets);

            int[] slotObjIds = new int[totalSteps];
            bool[] isNewSlot = new bool[totalSteps];
            List<int> newPrebuildIds = new List<int>(check.emptySlots + 16);

            int placedPrebuilds = 0;
            int upgradedPrebuilds = 0;
            int upgradedBuilt = 0;
            int skippedLowBuilt = 0;
            int skippedBlocked = 0;
            int reused = 0;

            for (int k = 0; k < totalSteps; k++)
            {
                Vector3 pos = GetStepPosition(k, totalSteps, beltRadius);
                SpatialObj obj;

                if (FindNearestInBuckets(entityBuckets, pos, BeltMatchRadiusSqr, true, out obj))
                {
                    if (obj.beltTier >= targetTier)
                    {
                        slotObjIds[k] = obj.id;
                        reused++;
                    }
                    else
                    {
                        // 已建成的低级赤道传送带：尝试升级（使用背包/物流背包中的目标级传送带并返还旧带）
                        bool upgraded = false;
                        if (actionBuild != null)
                        {
                            int err;
                            upgraded = actionBuild.DoUpgradeObject(obj.id, targetTier, 0, out err);
                        }
                        slotObjIds[k] = obj.id;
                        if (upgraded) upgradedBuilt++;
                        else skippedLowBuilt++;
                    }
                }
                else if (FindNearestInBuckets(prebuildBuckets, pos, BeltMatchRadiusSqr, true, out obj))
                {
                    if (obj.beltTier >= targetTier)
                    {
                        slotObjIds[k] = -obj.id;
                        reused++;
                    }
                    else
                    {
                        pf.UpgradePrebuildWithComponents(obj.id, targetProto);
                        slotObjIds[k] = -obj.id;
                        upgradedPrebuilds++;
                    }
                }
                else if (FindNearestInBuckets(entityBuckets, pos, BlockerRadiusSqr, false, out obj)
                    || FindNearestInBuckets(prebuildBuckets, pos, BlockerRadiusSqr, false, out obj))
                {
                    slotObjIds[k] = 0;
                    skippedBlocked++;
                }
                else
                {
                    PrebuildData pb = default(PrebuildData);
                    pb.protoId = (short)targetProto.ID;
                    pb.modelIndex = (short)targetProto.ModelIndex;
                    pb.pos = pos;
                    pb.pos2 = pos;
                    pb.rot = Maths.SphericalRotation(pos, 0f);
                    pb.rot2 = pb.rot;
                    pb.tilt = 0f;
                    pb.pickOffset = 0;
                    pb.insertOffset = 0;
                    pb.itemRequired = 1; // 关键：交由建造无人机自动取物填充建造

                    int pbId = pf.AddPrebuildDataWithComponents(pb);
                    if (pbId > 0)
                    {
                        slotObjIds[k] = -pbId;
                        isNewSlot[k] = true;
                        newPrebuildIds.Add(pbId);
                        placedPrebuilds++;
                    }
                }
            }

            // 按赤道环方向首尾连接所有相邻传送带节点（槽位 0 输出 -> 槽位 1 输入）
            for (int k = 0; k < totalSteps; k++)
            {
                int next = (k + 1) % totalSteps;
                int curObj = slotObjIds[k];
                int nextObj = slotObjIds[next];
                if (curObj == 0 || nextObj == 0)
                    continue;
                if (!isNewSlot[k] && !isNewSlot[next])
                    continue;

                bool isOut;
                int existingOther;
                int existingSlot;
                pf.ReadObjectConn(curObj, 0, out isOut, out existingOther, out existingSlot);
                if (existingOther == 0)
                {
                    pf.WriteObjectConn(curObj, 0, true, nextObj, 1);
                }
            }

            // 刷新新建虚影的视觉连接与碰撞箱
            for (int i = 0; i < newPrebuildIds.Count; i++)
            {
                pf.PostRefreshPrebuildDisplay(newPrebuildIds[i], false);
            }

            StarRingManager.RefreshAllPlanetsIfNeeded(true);

            List<string> parts = new List<string>();
            if (placedPrebuilds > 0)
                parts.Add(string.Format("已放置 {0} 格{1}虚影（待无人机建造）", placedPrebuilds, GetBeltName(targetTier)));
            if (upgradedPrebuilds > 0)
                parts.Add(string.Format("升级虚影 {0} 格", upgradedPrebuilds));
            if (upgradedBuilt > 0)
                parts.Add(string.Format("升级已有传送带 {0} 格", upgradedBuilt));
            if (skippedLowBuilt > 0)
                parts.Add(string.Format("另有 {0} 格已建低级带待目标传送带充足后升级", skippedLowBuilt));
            if (skippedBlocked > 0)
                parts.Add(string.Format("跳过冲突格 {0}", skippedBlocked));

            if (parts.Count == 0)
            {
                message = reused > 0 ? "赤道轨道已存在对应星环或虚影" : "未执行任何变更";
                return false;
            }

            message = string.Join("，", parts.ToArray());
            return true;
        }

        // 清除当前星球高空赤道上尚未建造的星环传送带虚影（仅移除未扣物的 itemRequired > 0 虚影）
        public static int ClearPendingRingPrebuilds(int planetId)
        {
            if (GameMain.localPlanet == null || GameMain.localPlanet.id != planetId || GameMain.localPlanet.factory == null)
                return 0;
            PlanetFactory pf = GameMain.localPlanet.factory;
            if (pf.prebuildPool == null)
                return 0;

            float minR = GameMain.localPlanet.realRadius + StarRingManager.MinHeightAboveSurface;
            List<int> toRemove = new List<int>();
            int limit = Math.Min(pf.prebuildCursor, pf.prebuildPool.Length);
            for (int i = 1; i < limit; i++)
            {
                PrebuildData pb = pf.prebuildPool[i];
                if (pb.id != i || pb.isDestroyed || pb.itemRequired <= 0)
                    continue;
                if (StarRingManager.GetBeltTier(pb.protoId, 0) == 0)
                    continue;
                float r = pb.pos.magnitude;
                if (r < minR || r <= 0.001f)
                    continue;
                float sinLat = Mathf.Clamp(pb.pos.y / r, -1f, 1f);
                float latDeg = Mathf.Asin(sinLat) * Mathf.Rad2Deg;
                if (Mathf.Abs(latDeg) > StarRingManager.EquatorMaxLatDeg)
                    continue;
                toRemove.Add(i);
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                pf.RemovePrebuildWithComponents(toRemove[i]);
            }

            if (toRemove.Count > 0)
            {
                StarRingManager.RefreshAllPlanetsIfNeeded(true);
            }
            return toRemove.Count;
        }
    }
}
