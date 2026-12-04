using System;
using System.Collections.Generic;
using AtelierDealership.Config;
using AtelierDealership.Models;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership.Services
{
    public class ShowroomService
    {
        private readonly DealershipConfig _config;
        private readonly DealershipDataStore _store;
        private readonly System.Random _rng = new System.Random();

        private readonly Dictionary<uint, ShowroomSlotRuntime> _byInstanceId = new Dictionary<uint, ShowroomSlotRuntime>();
        private readonly List<ShowroomSlotRuntime> _runtimes = new List<ShowroomSlotRuntime>();
        private readonly Dictionary<uint, float> _pendingFreezeAt = new Dictionary<uint, float>();
        private readonly List<uint> _freezeDoneKeys = new List<uint>();

        private float _nextMaintenanceAt;

        public IReadOnlyList<ShowroomSlotRuntime> Runtimes => _runtimes;
        public event System.Action OnShowroomChanged;

        public ShowroomService(DealershipConfig config, DealershipDataStore store)
        {
            _config = config;
            _store = store;
        }

        public bool IsShowroomVehicle(uint instanceId) => _byInstanceId.ContainsKey(instanceId);

        public bool TryGetByInstanceId(uint instanceId, out ShowroomSlotRuntime runtime)
        {
            return _byInstanceId.TryGetValue(instanceId, out runtime);
        }

        public bool IsNearAnyShowroomVehicle(Vector3 position, float radius)
        {
            float rSq = radius * radius;
            for (int i = 0; i < _runtimes.Count; i++)
            {
                ShowroomSlotRuntime rt = _runtimes[i];
                if (rt.Vehicle == null || rt.Vehicle.transform == null) continue;
                if ((rt.Vehicle.transform.position - position).sqrMagnitude <= rSq)
                    return true;
            }
            return false;
        }

        public ShowroomSlotRuntime FindNearestSlot(Vector3 position, float maxDist)
        {
            ShowroomSlotRuntime best = null;
            float bestSq = maxDist * maxDist;

            for (int i = 0; i < _runtimes.Count; i++)
            {
                ShowroomSlotRuntime rt = _runtimes[i];
                if (rt.Vehicle == null) continue;
                float sq = (rt.Vehicle.transform.position - position).sqrMagnitude;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    best = rt;
                }
            }
            return best;
        }

        public void PurgeOrphanedSavedVehicles(Func<uint, bool> isOwnedVehicleCheck)
        {
            if (!Level.isLoaded || VehicleManager.vehicles == null) return;

            List<ShowroomSlotData> slots = _store.Data.ShowroomSlots;
            List<SpawnPointData> tests = _store.Data.TestPoints;
            if ((slots == null || slots.Count == 0) && (tests == null || tests.Count == 0)) return;

            List<InteractableVehicle> toDestroy = new List<InteractableVehicle>();
            const float checkDistSq = 3.2f * 3.2f;

            for (int i = 0; i < VehicleManager.vehicles.Count; i++)
            {
                InteractableVehicle v = VehicleManager.vehicles[i];
                if (v == null || v.isDead || v.isExploded) continue;
                if (_byInstanceId.ContainsKey(v.instanceID)) continue;
                if (isOwnedVehicleCheck != null && isOwnedVehicleCheck(v.instanceID)) continue;
                if (v.lockedOwner != CSteamID.Nil) continue;

                Vector3 vp = v.transform.position;
                bool matchesZoneSpot = false;

                for (int s = 0; s < slots.Count; s++)
                {
                    if ((slots[s].GetPosition() - vp).sqrMagnitude <= checkDistSq)
                    {
                        matchesZoneSpot = true;
                        break;
                    }
                }

                if (!matchesZoneSpot)
                {
                    for (int t = 0; t < tests.Count; t++)
                    {
                        if ((tests[t].GetPosition() - vp).sqrMagnitude <= checkDistSq)
                        {
                            matchesZoneSpot = true;
                            break;
                        }
                    }
                }

                if (matchesZoneSpot)
                    toDestroy.Add(v);
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                if (toDestroy[i].trunkItems != null)
                    toDestroy[i].trunkItems.clear();
                VehicleManager.askVehicleDestroy(toDestroy[i]);
            }

            if (toDestroy.Count > 0)
                Rocket.Core.Logging.Logger.Log($"[AtelierDealership] Restart sonrasi {toDestroy.Count} adet eski vitrin/test kalintisi temizlendi.");
        }

        public void RebuildAllShowroomVehicles()
        {
            ClearAllShowroomVehicles(notify: false);

            if (!Level.isLoaded) return;

            List<ShowroomSlotData> slots = _store.Data.ShowroomSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                ShowroomSlotRuntime runtime = new ShowroomSlotRuntime { Slot = slots[i] };
                _runtimes.Add(runtime);
                SpawnForSlot(runtime, preferDifferentFromCurrent: false);
            }

            OnShowroomChanged?.Invoke();
        }

        public void ClearAllShowroomVehicles(bool notify = true)
        {
            for (int i = 0; i < _runtimes.Count; i++)
            {
                DestroySlotVehicle(_runtimes[i]);
            }

            _runtimes.Clear();
            _byInstanceId.Clear();
            _pendingFreezeAt.Clear();

            if (notify)
                OnShowroomChanged?.Invoke();
        }

        public void OnSlotPurchased(ShowroomSlotRuntime runtime)
        {
            if (runtime == null) return;

            DestroySlotVehicle(runtime);
            runtime.Slot.CurrentVehicleId = 0;
            runtime.PendingRespawnAt = Time.realtimeSinceStartup + Mathf.Max(0.5f, _config.StockRefreshDelaySeconds);
            _store.MarkDirty();

            OnShowroomChanged?.Invoke();
        }

        public void AddSlotRuntimeAndSpawn(ShowroomSlotData slotData, float delaySeconds = 3.0f)
        {
            ShowroomSlotRuntime runtime = new ShowroomSlotRuntime { Slot = slotData };
            _runtimes.Add(runtime);

            if (delaySeconds > 0f)
            {
                runtime.PendingRespawnAt = Time.realtimeSinceStartup + delaySeconds;
            }
            else
            {
                SpawnForSlot(runtime, preferDifferentFromCurrent: false);
                OnShowroomChanged?.Invoke();
            }
        }

        public void RemoveSlotRuntime(int slotId)
        {
            for (int i = _runtimes.Count - 1; i >= 0; i--)
            {
                if (_runtimes[i].Slot.SlotId == slotId)
                {
                    DestroySlotVehicle(_runtimes[i]);
                    _runtimes.RemoveAt(i);
                }
            }
            OnShowroomChanged?.Invoke();
        }

        public void RemoveDealershipRuntimes(string dealershipId)
        {
            for (int i = _runtimes.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_runtimes[i].Slot.DealershipId, dealershipId, StringComparison.OrdinalIgnoreCase))
                {
                    DestroySlotVehicle(_runtimes[i]);
                    _runtimes.RemoveAt(i);
                }
            }
            OnShowroomChanged?.Invoke();
        }

        public void Tick(float now)
        {
            if (!Level.isLoaded) return;

            if (_pendingFreezeAt.Count > 0)
            {
                _freezeDoneKeys.Clear();
                foreach (var kvp in _pendingFreezeAt)
                {
                    if (now >= kvp.Value)
                    {
                        if (_byInstanceId.TryGetValue(kvp.Key, out ShowroomSlotRuntime rt) && rt.Vehicle != null)
                        {
                            VehicleReflectionHelper.SetVehicleKinematic(rt.Vehicle, true);
                        }
                        _freezeDoneKeys.Add(kvp.Key);
                    }
                }
                for (int i = 0; i < _freezeDoneKeys.Count; i++)
                    _pendingFreezeAt.Remove(_freezeDoneKeys[i]);
            }

            bool changed = false;

            for (int i = 0; i < _runtimes.Count; i++)
            {
                ShowroomSlotRuntime rt = _runtimes[i];
                if (rt.PendingRespawnAt > 0f && now >= rt.PendingRespawnAt)
                {
                    rt.PendingRespawnAt = -1f;
                    if (SpawnForSlot(rt, preferDifferentFromCurrent: true))
                        changed = true;
                }
            }

            if (now >= _nextMaintenanceAt)
            {
                _nextMaintenanceAt = now + 1.5f;

                for (int i = 0; i < _runtimes.Count; i++)
                {
                    ShowroomSlotRuntime rt = _runtimes[i];
                    if (rt.PendingRespawnAt > 0f || _pendingFreezeAt.ContainsKey(rt.InstanceId)) continue;

                    if (rt.Vehicle == null || rt.Vehicle.isExploded || rt.Vehicle.isDead || rt.Vehicle.transform == null)
                    {
                        if (rt.InstanceId != 0) _byInstanceId.Remove(rt.InstanceId);
                        rt.Vehicle = null;
                        rt.InstanceId = 0;

                        if (_store.Data.VehiclePool.Count > 0 && SpawnForSlot(rt, preferDifferentFromCurrent: false))
                            changed = true;
                        continue;
                    }

                    if (rt.Vehicle.asset != null &&
                        (rt.Vehicle.health < rt.Vehicle.asset.health || rt.Vehicle.batteryCharge < 9000 || rt.Vehicle.fuel < rt.FuelMax || rt.Vehicle.tireAliveMask != byte.MaxValue))
                    {
                        VehicleReflectionHelper.FillVehicleStats(rt.Vehicle);
                    }

                    if (_config.FreezeShowroomVehicles)
                        VehicleReflectionHelper.SetVehicleKinematic(rt.Vehicle, true);

                    if (!rt.Vehicle.isLocked)
                        VehicleManager.ServerSetVehicleLock(rt.Vehicle, CSteamID.Nil, CSteamID.Nil, true);

                    Vector3 targetPos = rt.Slot.GetPosition();
                    Vector3 curPos = rt.Vehicle.transform.position;
                    float dx = curPos.x - targetPos.x;
                    float dz = curPos.z - targetPos.z;
                    float dy = Mathf.Abs(curPos.y - targetPos.y);

                    if ((dx * dx + dz * dz) > 0.45f * 0.45f || dy > 1.5f)
                    {
                        rt.Vehicle.transform.SetPositionAndRotation(targetPos, rt.Slot.GetRotation());
                    }
                }
            }

            if (changed)
                OnShowroomChanged?.Invoke();
        }

        private bool SpawnForSlot(ShowroomSlotRuntime runtime, bool preferDifferentFromCurrent)
        {
            VehiclePoolItem picked = PickPoolItemForSlot(runtime.Slot, preferDifferentFromCurrent);
            if (picked == null) return false;

            Vector3 spawnPos = runtime.Slot.GetPosition();
            VehicleReflectionHelper.NudgePlayersAwayFromSpawn(spawnPos, 2.4f);

            InteractableVehicle veh = VehicleManager.spawnVehicleV2(
                picked.VehicleId,
                spawnPos,
                runtime.Slot.GetRotation());

            if (veh == null)
            {
                Rocket.Core.Logging.Logger.LogWarning($"[AtelierDealership] Vitrin araci spawnlanamadi! VehicleId={picked.VehicleId}");
                return false;
            }

            VehicleManager.ServerSetVehicleLock(veh, CSteamID.Nil, CSteamID.Nil, true);
            VehicleReflectionHelper.FillVehicleStats(veh);

            if (_config.FreezeShowroomVehicles)
                _pendingFreezeAt[veh.instanceID] = Time.realtimeSinceStartup + 0.45f;

            if (_config.ShowroomHeadlightsOn)
                VehicleReflectionHelper.SetHeadlights(veh, true);

            if (veh.trunkItems != null)
                veh.trunkItems.clear();

            VehicleReflectionHelper.GetVehicleMetrics(veh.asset, out float speedKmh, out ushort fuelMax, out byte tCols, out byte tRows);
            string displayName = !string.IsNullOrWhiteSpace(picked.Name)
                ? picked.Name
                : (veh.asset != null ? veh.asset.vehicleName : $"Araç #{picked.VehicleId}");

            runtime.Vehicle = veh;
            runtime.InstanceId = veh.instanceID;
            runtime.PoolItem = picked;
            runtime.DisplayName = displayName;
            runtime.MaxSpeedKmh = speedKmh;
            runtime.FuelMax = fuelMax;
            runtime.SeatCount = veh.passengers != null ? (byte)veh.passengers.Length : (byte)1;
            runtime.TrunkCols = tCols;
            runtime.TrunkRows = tRows;
            runtime.Slot.CurrentVehicleId = picked.VehicleId;

            _byInstanceId[veh.instanceID] = runtime;
            _store.MarkDirty();
            return true;
        }

        private VehiclePoolItem PickPoolItemForSlot(ShowroomSlotData slot, bool preferDifferent)
        {
            List<VehiclePoolItem> pool = _store.Data.VehiclePool;
            if (pool == null || pool.Count == 0) return null;

            List<VehiclePoolItem> dealershipAllowed = new List<VehiclePoolItem>();
            for (int i = 0; i < pool.Count; i++)
            {
                VehiclePoolItem item = pool[i];
                if (item.DealershipIds == null || item.DealershipIds.Count == 0)
                if (VehicleReflectionHelper.ResolveVehicleAsset(item.VehicleId, out _) == null)
                    continue;
                {
                    dealershipAllowed.Add(item);
                    continue;
                }

                for (int d = 0; d < item.DealershipIds.Count; d++)
                {
                    if (string.Equals(item.DealershipIds[d], slot.DealershipId, StringComparison.OrdinalIgnoreCase))
                    {
                        dealershipAllowed.Add(item);
                        break;
                    }
                }
            }

            if (dealershipAllowed.Count == 0) return null;

            List<VehiclePoolItem> categoryFiltered = new List<VehiclePoolItem>();
            bool allCats = string.IsNullOrWhiteSpace(slot.Category) ||
                           string.Equals(slot.Category, "Genel", StringComparison.OrdinalIgnoreCase);

            for (int i = 0; i < dealershipAllowed.Count; i++)
            {
                VehiclePoolItem item = dealershipAllowed[i];
                if (allCats || string.Equals(item.Category, slot.Category, StringComparison.OrdinalIgnoreCase))
                    categoryFiltered.Add(item);
            }

            if (categoryFiltered.Count == 0)
                categoryFiltered.AddRange(dealershipAllowed);

            List<VehiclePoolItem> candidates = categoryFiltered;

            if (_config.AvoidDuplicatesInShowroom && categoryFiltered.Count > 1)
            {
                List<VehiclePoolItem> uniqueList = new List<VehiclePoolItem>();
                for (int i = 0; i < categoryFiltered.Count; i++)
                {
                    VehiclePoolItem cand = categoryFiltered[i];
                    if (preferDifferent && cand.VehicleId == slot.CurrentVehicleId) continue;

                    bool alreadyInThisDealership = false;
                    for (int r = 0; r < _runtimes.Count; r++)
                    {
                        ShowroomSlotRuntime rt = _runtimes[r];
                        if (rt.Vehicle != null && rt.PoolItem != null &&
                            string.Equals(rt.Slot.DealershipId, slot.DealershipId, StringComparison.OrdinalIgnoreCase) &&
                            rt.PoolItem.VehicleId == cand.VehicleId)
                        {
                            alreadyInThisDealership = true;
                            break;
                        }
                    }

                    if (!alreadyInThisDealership)
                        uniqueList.Add(cand);
                }

                if (uniqueList.Count > 0)
                    candidates = uniqueList;
            }

            int totalWeight = 0;
            for (int i = 0; i < candidates.Count; i++)
                totalWeight += Math.Max(1, candidates[i].Weight);

            int roll = _rng.Next(0, totalWeight);
            int accum = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                accum += Math.Max(1, candidates[i].Weight);
                if (roll < accum)
                    return candidates[i];
            }

            return candidates[0];
        }

        private void DestroySlotVehicle(ShowroomSlotRuntime rt)
        {
            if (rt == null) return;
            if (rt.InstanceId != 0)
            {
                _byInstanceId.Remove(rt.InstanceId);
                _pendingFreezeAt.Remove(rt.InstanceId);
            }

            if (rt.Vehicle != null)
            {
                if (rt.Vehicle.trunkItems != null)
                    rt.Vehicle.trunkItems.clear();
                VehicleManager.askVehicleDestroy(rt.Vehicle);
            }

            rt.Vehicle = null;
            rt.InstanceId = 0;
        }
    }
}