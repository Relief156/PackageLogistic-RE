using System;
using HarmonyLib;

namespace PackageLogistic
{
    internal static class StackMultiplierSystem
    {
        private const int MaxSafeStackSize = 100000000;
        private static int lastAppliedMultiplier = -1;
        private static GameData lastAppliedGameData = null;
        private static bool dirty = true;

        public static int GetInventoryCapacityLevel()
        {
            if (GameMain.history == null)
                return 0;

            int level = 0;
            for (int techId = 2301; techId <= 2307; techId++)
            {
                if (GameMain.history.TechUnlocked(techId))
                {
                    level++;
                }
            }
            return level;
        }

        public static int GetTargetMultiplier()
        {
            if (PackageLogistic.Instance == null
                || PackageLogistic.Instance.enableMod == null
                || !PackageLogistic.Instance.enableMod.Value
                || PackageLogistic.Instance.enableStackMultiplier == null
                || !PackageLogistic.Instance.enableStackMultiplier.Value)
            {
                return 1;
            }

            int level = GetInventoryCapacityLevel();
            return level <= 0 ? 1 : level * 5;
        }

        public static int GetScaledStackSize(ItemProto item, int multiplier)
        {
            if (item == null)
                return 1;
            int baseStack = item.StackSize > 0 ? item.StackSize : 1;
            if (multiplier <= 1)
                return baseStack;
            long scaled = (long)baseStack * multiplier;
            return scaled > MaxSafeStackSize ? MaxSafeStackSize : (int)scaled;
        }

        public static int GetScaledStackSize(int itemId, int multiplier)
        {
            if (itemId <= 0 || LDB.items == null)
                return 1;
            ItemProto item = LDB.items.Select(itemId);
            return GetScaledStackSize(item, multiplier);
        }

        public static void MarkDirty()
        {
            dirty = true;
        }

        public static void TickOnMainThread()
        {
            if (GameMain.instance == null || GameMain.instance.isMenuDemo || GameMain.data == null)
            {
                lastAppliedGameData = null;
                return;
            }

            int targetMult = GetTargetMultiplier();
            if (!dirty && targetMult == lastAppliedMultiplier && ReferenceEquals(lastAppliedGameData, GameMain.data))
            {
                return;
            }

            ApplyMultiplierToAll(targetMult);
            lastAppliedMultiplier = targetMult;
            lastAppliedGameData = GameMain.data;
            dirty = false;
        }

        public static void ApplyStaticStackTable(int multiplier)
        {
            if (LDB.items == null || LDB.items.dataArray == null || StorageComponent.itemStackCount == null)
                return;

            ItemProto[] items = LDB.items.dataArray;
            int[] table = StorageComponent.itemStackCount;
            for (int i = 0; i < items.Length; i++)
            {
                ItemProto item = items[i];
                if (item != null && item.ID > 0 && item.ID < table.Length)
                {
                    table[item.ID] = GetScaledStackSize(item, multiplier);
                }
            }
        }

        public static void ApplyToStorage(StorageComponent storage, int multiplier)
        {
            if (storage == null || storage.grids == null)
                return;

            int[] table = StorageComponent.itemStackCount;
            bool changed = false;
            int len = storage.grids.Length;
            for (int i = 0; i < len; i++)
            {
                int id = storage.grids[i].itemId;
                if (id <= 0)
                {
                    id = storage.grids[i].filter;
                }
                if (id > 0)
                {
                    int target = (table != null && id < table.Length && table[id] > 0)
                        ? table[id]
                        : GetScaledStackSize(id, multiplier);
                    if (storage.grids[i].stackSize != target)
                    {
                        storage.grids[i].stackSize = target;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                storage.NotifyStorageChange();
            }
        }

        public static void ApplyToDeliveryPackage(DeliveryPackage dp, int multiplier)
        {
            if (dp == null || dp.grids == null)
                return;

            int[] table = StorageComponent.itemStackCount;
            lock (PackageLogistic.deliveryLock)
            {
                int len = dp.grids.Length;
                for (int i = 0; i < len; i++)
                {
                    int id = dp.grids[i].itemId;
                    if (id > 0)
                    {
                        int target = (table != null && id < table.Length && table[id] > 0)
                            ? table[id]
                            : GetScaledStackSize(id, multiplier);
                        if (dp.grids[i].stackSize != target)
                        {
                            dp.grids[i].stackSize = target;
                        }
                    }
                }
            }
        }

        private static void ApplyMultiplierToAll(int multiplier)
        {
            ApplyStaticStackTable(multiplier);

            if (GameMain.mainPlayer != null)
            {
                ApplyToStorage(GameMain.mainPlayer.package, multiplier);
                ApplyToDeliveryPackage(GameMain.mainPlayer.deliveryPackage, multiplier);
            }

            if (GameMain.data != null && GameMain.data.factories != null)
            {
                PlanetFactory[] factories = GameMain.data.factories;
                for (int f = 0; f < factories.Length; f++)
                {
                    PlanetFactory factory = factories[f];
                    if (factory == null || factory.factoryStorage == null || factory.factoryStorage.storagePool == null)
                        continue;

                    StorageComponent[] pool = factory.factoryStorage.storagePool;
                    int cursor = Math.Min(factory.factoryStorage.storageCursor, pool.Length);
                    for (int s = 1; s < cursor; s++)
                    {
                        StorageComponent sc = pool[s];
                        if (sc != null && sc.id == s)
                        {
                            ApplyToStorage(sc, multiplier);
                        }
                    }
                }
            }
        }

        public static void ResetToVanilla()
        {
            ApplyMultiplierToAll(1);
            lastAppliedMultiplier = 1;
            dirty = false;
        }
    }

    internal static class StackMultiplierPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "LoadStatic")]
        private static void StorageComponent_LoadStatic_Postfix()
        {
            StackMultiplierSystem.ApplyStaticStackTable(StackMultiplierSystem.GetTargetMultiplier());
            StackMultiplierSystem.MarkDirty();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StorageComponent), "Import")]
        private static void StorageComponent_Import_Postfix(StorageComponent __instance)
        {
            int mult = StackMultiplierSystem.GetTargetMultiplier();
            if (mult > 1)
            {
                StackMultiplierSystem.ApplyToStorage(__instance, mult);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(DeliveryPackage), "Import")]
        private static void DeliveryPackage_Import_Postfix(DeliveryPackage __instance)
        {
            int mult = StackMultiplierSystem.GetTargetMultiplier();
            if (mult > 1)
            {
                StackMultiplierSystem.ApplyToDeliveryPackage(__instance, mult);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameHistoryData), "NotifyTechUnlock")]
        private static void GameHistoryData_NotifyTechUnlock_Postfix(int _techId)
        {
            if (_techId >= 2301 && _techId <= 2307)
            {
                StackMultiplierSystem.MarkDirty();
            }
        }
    }
}
