using System;
using System.Collections;
using System.Collections.Generic;
using AtelierDealership.Config;
using AtelierDealership.Models;
using Rocket.Unturned.Player;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership.Services
{
    public class TestDriveService
    {
        private readonly AtelierDealershipPlugin _plugin;
        private readonly DealershipConfig _config;
        private readonly DealershipDataStore _store;

        private readonly Dictionary<ulong, ActiveTestSession> _byPlayer = new Dictionary<ulong, ActiveTestSession>();
        private readonly Dictionary<uint, ActiveTestSession> _byVehicle = new Dictionary<uint, ActiveTestSession>();
        private readonly List<ActiveTestSession> _sessions = new List<ActiveTestSession>();

        private readonly Dictionary<ulong, Dictionary<ushort, float>> _cooldownsByPlayer = new Dictionary<ulong, Dictionary<ushort, float>>();
        private readonly List<ushort> _expiredVehKeys = new List<ushort>();
        private readonly List<ulong> _emptyPlayerKeys = new List<ulong>();

        private float _nextTickAt;
        private float _nextCooldownPruneAt;

        public event Action<ulong, ActiveTestSession> OnTestStarted;
        public event Action<ulong, int> OnTestTick;
        public event Action<ulong, string> OnTestEnded;

        public TestDriveService(AtelierDealershipPlugin plugin, DealershipConfig config, DealershipDataStore store)
        {
            _plugin = plugin;
            _config = config;
            _store = store;
        }

        public bool IsPlayerTesting(ulong steamId) => _byPlayer.ContainsKey(steamId);
        public bool IsTestVehicle(uint instanceId) => _byVehicle.ContainsKey(instanceId);

        public bool TryGetTestSessionByPlayer(ulong steamId, out ActiveTestSession session)
        {
            return _byPlayer.TryGetValue(steamId, out session);
        }

        public bool TryGetTestSessionByVehicle(uint instanceId, out ActiveTestSession session)
        {
            return _byVehicle.TryGetValue(instanceId, out session);
        }

        public bool TryGetRemainingCooldown(ulong steamId, ushort vehicleId, out int remainingSeconds)
        {
            remainingSeconds = 0;
            if (_cooldownsByPlayer.TryGetValue(steamId, out Dictionary<ushort, float> map) &&
                map.TryGetValue(vehicleId, out float endsAt))
            {
                float rem = endsAt - Time.realtimeSinceStartup;
                if (rem > 0f)
                {
                    remainingSeconds = Mathf.CeilToInt(rem);
                    return true;
                }
                map.Remove(vehicleId);
            }
            return false;
        }

        public bool TryStartTestDrive(UnturnedPlayer player, ShowroomSlotRuntime slot, out string error, string hexColor = null, ushort variantVehicleId = 0)
        {
            error = null;
            if (player == null || player.Player == null || slot == null || slot.PoolItem == null)
            {
                error = "Geçersiz araç veya oyuncu.";
                return false;
            }

            ulong steamId = player.CSteamID.m_SteamID;
            if (_byPlayer.ContainsKey(steamId))
            {
                error = "Zaten aktif bir test sürüşündesin!";
                return false;
            }

            if (TryGetRemainingCooldown(steamId, slot.PoolItem.VehicleId, out int remCooldown))
            {
                error = $"Bu aracı tekrar deneyebilmek için {remCooldown} saniye beklemelisin!";
                return false;
            }

            if (player.Dead)
            {
                error = "Ölüyken test sürüşü başlatamazsın.";
                return false;
            }

            if (player.CurrentVehicle != null)
            {
                error = "Test sürüşü başlatmak için önce mevcut araçtan inmelisin.";
                return false;
            }

            ushort spawnVehId = slot.PoolItem.VehicleId;
            if (variantVehicleId != 0 && variantVehicleId != slot.PoolItem.VehicleId)
            {
                if (!IsAllowedVariant(slot.PoolItem, variantVehicleId))
                {
                    error = "Geçersiz araç renk varyantı!";
                    return false;
                }
                spawnVehId = variantVehicleId;
            }

            string dealershipId = slot.Slot != null ? slot.Slot.DealershipId : "merkez";
            SpawnPointData testPoint = FindClearTestPoint(dealershipId, steamId, out bool hasAnyForDealership);
            if (testPoint == null)
            {
                error = !hasAnyForDealership
                    ? $"'{dealershipId}' galerisi için henüz test sürüşü alanı tanımlanmamış! (/galeri testekle)"
                    : "Bu galerinin tüm test sürüşü pistleri şu anda dolu, lütfen biraz bekle.";
                return false;
            }

            Vector3 returnPos = player.Position;
            float returnYaw = player.Rotation;

            InteractableVehicle testVeh = VehicleManager.spawnVehicleV2(
                spawnVehId,
                testPoint.GetPosition(),
                testPoint.GetRotation());

            if (testVeh == null)
            {
                error = "Test aracı oluşturulamadı.";
                return false;
            }

            VehicleManager.ServerSetVehicleLock(testVeh, CSteamID.Nil, CSteamID.Nil, false);
            VehicleReflectionHelper.FillVehicleStats(testVeh);
            if (VehicleReflectionHelper.TryParseHexColor(hexColor, out Color32 paintColor))
                VehicleReflectionHelper.ApplyPaintColor(testVeh, paintColor);

            if (testVeh.trunkItems != null)
                testVeh.trunkItems.clear();

            player.Player.teleportToLocationUnsafe(testPoint.GetPosition() + Vector3.up * 0.6f, testPoint.Yaw);

            int duration = Math.Max(10, _config.TestDriveDurationSeconds);
            float now = Time.realtimeSinceStartup;
            ActiveTestSession session = new ActiveTestSession
            {
                PlayerSteamId = steamId,
                Vehicle = testVeh,
                VehicleInstanceId = testVeh.instanceID,
                PoolItem = slot.PoolItem,
                VehicleDisplayName = slot.DisplayName,
                ReturnPosition = returnPos,
                ReturnYaw = returnYaw,
                StartedAtRealtime = now,
                EndsAtRealtime = now + duration,
                LastBroadcastSecond = duration,
                IsEnding = false
            };

            _byPlayer[steamId] = session;
            _byVehicle[testVeh.instanceID] = session;
            _sessions.Add(session);

            _plugin.StartCoroutine(SeatPlayerAfterTeleportRoutine(player, session));
            OnTestStarted?.Invoke(steamId, session);
            return true;
        }

        private static bool IsAllowedVariant(VehiclePoolItem poolItem, ushort variantId)
        {
            if (poolItem.ColorVariants == null) return false;
            for (int i = 0; i < poolItem.ColorVariants.Count; i++)
                if (poolItem.ColorVariants[i].VehicleId == variantId) return true;
            return false;
        }

        private IEnumerator SeatPlayerAfterTeleportRoutine(UnturnedPlayer player, ActiveTestSession session)
        {
            yield return null;

            if (session.IsEnding || player == null || player.Player == null || session.Vehicle == null)
                yield break;

            bool seated = VehicleReflectionHelper.ForcePassengerIntoVehicle(player.Player, session.Vehicle);
            if (!seated)
            {
                yield return new WaitForSeconds(0.1f);
                if (!session.IsEnding && player.Player != null && session.Vehicle != null)
                    seated = VehicleReflectionHelper.ForcePassengerIntoVehicle(player.Player, session.Vehicle);
            }

            if (!seated)
            {
                Rocket.Core.Logging.Logger.LogWarning("[AtelierDealership] Oyuncu test aracina oturtulamadi, test iptal ediliyor.");
                EndTestDrive(session.PlayerSteamId, "Test aracına binilemedi.", immediate: false, isDisconnect: false, applyCooldown: false);
            }
        }

        public void EndTestDrive(ulong steamId, string reason, bool immediate = false, bool isDisconnect = false, bool applyCooldown = true)
        {
            if (!_byPlayer.TryGetValue(steamId, out ActiveTestSession session) || session.IsEnding)
                return;

            session.IsEnding = true;
            _byPlayer.Remove(steamId);
            _byVehicle.Remove(session.VehicleInstanceId);
            _sessions.Remove(session);

            if (applyCooldown && session.PoolItem != null && _config.TestDriveCooldownSeconds > 0)
            {
                RecordCooldown(steamId, session.PoolItem.VehicleId, _config.TestDriveCooldownSeconds);
            }

            UnturnedPlayer player = UnturnedPlayer.FromCSteamID(new CSteamID(steamId));

            if (isDisconnect || immediate)
            {
                if (isDisconnect)
                {
                    _store.Data.PendingReturns.RemoveAll(x => x.SteamId == steamId);
                    _store.Data.PendingReturns.Add(new PendingReturnData
                    {
                        SteamId = steamId,
                        X = session.ReturnPosition.x,
                        Y = session.ReturnPosition.y,
                        Z = session.ReturnPosition.z,
                        Yaw = session.ReturnYaw
                    });
                    _store.MarkDirty();
                }

                if (session.Vehicle != null)
                {
                    VehicleReflectionHelper.ForceRemovePlayer(session.Vehicle, new CSteamID(steamId));
                    if (session.Vehicle.trunkItems != null)
                        session.Vehicle.trunkItems.clear();
                    VehicleManager.askVehicleDestroy(session.Vehicle);
                }

                if (!isDisconnect && player != null && player.Player != null && !player.Dead)
                {
                    player.Player.teleportToLocationUnsafe(session.ReturnPosition, session.ReturnYaw);
                }

                OnTestEnded?.Invoke(steamId, reason);
                return;
            }

            _plugin.StartCoroutine(EndTestDriveSafelyRoutine(steamId, session, reason));
        }

        private void RecordCooldown(ulong steamId, ushort vehicleId, int cooldownSec)
        {
            if (!_cooldownsByPlayer.TryGetValue(steamId, out Dictionary<ushort, float> map))
            {
                map = new Dictionary<ushort, float>();
                _cooldownsByPlayer[steamId] = map;
            }
            map[vehicleId] = Time.realtimeSinceStartup + cooldownSec;
        }

        private IEnumerator EndTestDriveSafelyRoutine(ulong steamId, ActiveTestSession session, string reason)
        {
            UnturnedPlayer player = UnturnedPlayer.FromCSteamID(new CSteamID(steamId));

            if (session.Vehicle != null)
                VehicleReflectionHelper.ForceRemovePlayer(session.Vehicle, new CSteamID(steamId));

            yield return new WaitForSeconds(0.08f);

            if (session.Vehicle != null)
            {
                if (session.Vehicle.trunkItems != null)
                    session.Vehicle.trunkItems.clear();
                VehicleManager.askVehicleDestroy(session.Vehicle);
            }

            player = UnturnedPlayer.FromCSteamID(new CSteamID(steamId));
            if (player != null && player.Player != null && !player.Dead)
            {
                player.Player.teleportToLocationUnsafe(session.ReturnPosition, session.ReturnYaw);
            }

            OnTestEnded?.Invoke(steamId, reason);
        }

        public void EndAllImmediate()
        {
            for (int i = _sessions.Count - 1; i >= 0; i--)
            {
                EndTestDrive(_sessions[i].PlayerSteamId, "Sunucu eklentisi kapatıldı.", immediate: true, isDisconnect: false, applyCooldown: false);
            }
        }

        public void HandlePlayerConnected(UnturnedPlayer player)
        {
            if (player == null) return;
            ulong steamId = player.CSteamID.m_SteamID;

            for (int i = _store.Data.PendingReturns.Count - 1; i >= 0; i--)
            {
                PendingReturnData ret = _store.Data.PendingReturns[i];
                if (ret.SteamId != steamId) continue;

                _store.Data.PendingReturns.RemoveAt(i);
                _store.MarkDirty();

                _plugin.StartCoroutine(TeleportPendingReturnRoutine(player, ret));
                break;
            }
        }

        private IEnumerator TeleportPendingReturnRoutine(UnturnedPlayer player, PendingReturnData ret)
        {
            yield return new WaitForSeconds(0.5f);
            if (player != null && player.Player != null && !player.Dead)
                player.Player.teleportToLocationUnsafe(new Vector3(ret.X, ret.Y, ret.Z), ret.Yaw);
        }

        public void Tick(float now)
        {
            if (now >= _nextCooldownPruneAt && _cooldownsByPlayer.Count > 0)
            {
                _nextCooldownPruneAt = now + 30f;
                PruneExpiredCooldowns(now);
            }

            if (_sessions.Count == 0 || now < _nextTickAt) return;
            _nextTickAt = now + 0.25f;

            for (int i = _sessions.Count - 1; i >= 0; i--)
            {
                ActiveTestSession s = _sessions[i];
                if (s.IsEnding) continue;

                if (s.Vehicle == null || s.Vehicle.isExploded || s.Vehicle.isDead)
                {
                    EndTestDrive(s.PlayerSteamId, "Test aracı geçersiz hale geldi.");
                    continue;
                }

                float rem = s.EndsAtRealtime - now;
                if (rem <= 0f)
                {
                    EndTestDrive(s.PlayerSteamId, "Test sürüşü süresi doldu.");
                    continue;
                }

                int sec = Mathf.CeilToInt(rem);
                if (sec != s.LastBroadcastSecond)
                {
                    s.LastBroadcastSecond = sec;
                    OnTestTick?.Invoke(s.PlayerSteamId, sec);
                }
            }
        }

        private void PruneExpiredCooldowns(float now)
        {
            _emptyPlayerKeys.Clear();
            foreach (var kv in _cooldownsByPlayer)
            {
                _expiredVehKeys.Clear();
                foreach (var inner in kv.Value)
                {
                    if (now >= inner.Value)
                        _expiredVehKeys.Add(inner.Key);
                }
                for (int i = 0; i < _expiredVehKeys.Count; i++)
                    kv.Value.Remove(_expiredVehKeys[i]);

                if (kv.Value.Count == 0)
                    _emptyPlayerKeys.Add(kv.Key);
            }
            for (int i = 0; i < _emptyPlayerKeys.Count; i++)
                _cooldownsByPlayer.Remove(_emptyPlayerKeys[i]);
        }

        private SpawnPointData FindClearTestPoint(string dealershipId, ulong requestingSteamId, out bool hasAnyForDealership)
        {
            hasAnyForDealership = false;
            List<SpawnPointData> list = _store.Data.TestPoints;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.Equals(list[i].DealershipId, dealershipId, StringComparison.OrdinalIgnoreCase))
                    continue;

                hasAnyForDealership = true;
                if (VehicleReflectionHelper.IsSpawnPointClear(list[i].GetPosition(), 2.8f, 1.8f, requestingSteamId))
                    return list[i];
            }
            return null;
        }
    }
}