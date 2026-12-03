using System;
using System.Collections.Generic;
using AtelierDealership.Config;
using AtelierDealership.Models;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership.Services
{
    public class OwnershipService
    {
        private readonly DealershipConfig _config;
        private readonly DealershipDataStore _store;
        private readonly EconomyService _economy;
        private readonly ShowroomService _showroom;
        private readonly MySqlStorageService _mySql;

        private readonly Dictionary<uint, OwnedVehicleRecord> _ownedByInstanceId = new Dictionary<uint, OwnedVehicleRecord>();
        private readonly Dictionary<string, OwnedVehicleRecord> _ownedByPlate = new Dictionary<string, OwnedVehicleRecord>();
        private readonly System.Random _plateRng = new System.Random();
        private float _nextCleanupAt;

        public OwnershipService(
            DealershipConfig config,
            DealershipDataStore store,
            EconomyService economy,
            ShowroomService showroom,
            MySqlStorageService mySql = null)
        {
            _config = config;
            _store = store;
            _economy = economy;
            _showroom = showroom;
            _mySql = mySql;
        }

        public static string NormalizePlateKey(string plate)
        {
            return string.IsNullOrWhiteSpace(plate)
                ? ""
                : plate.Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();
        }

        public string GetCityCode()
        {
            if (!string.IsNullOrWhiteSpace(_config.LicensePlatePrefix))
            {
                string[] parts = _config.LicensePlatePrefix.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0 && int.TryParse(parts[0], out int code) && code >= 1 && code <= 81)
                    return code.ToString("D2");
            }
            return "34";
        }

        public void RebuildIndexFromDatabase()
        {
            _ownedByInstanceId.Clear();
            _ownedByPlate.Clear();

            HashSet<uint> activeIds = null;
            if (Level.isLoaded && VehicleManager.vehicles != null && VehicleManager.vehicles.Count > 0)
            {
                activeIds = new HashSet<uint>();
                for (int i = 0; i < VehicleManager.vehicles.Count; i++)
                {
                    InteractableVehicle v = VehicleManager.vehicles[i];
                    if (v != null && !v.isDead && !v.isExploded)
                        activeIds.Add(v.instanceID);
                }
            }

            bool useMySql = _mySql != null && _mySql.IsActive;
            List<OwnedVehicleRecord> list = useMySql ? _mySql.InitialOwnedRecords : _store.Data.OwnedVehicles;
            bool changed = false;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                OwnedVehicleRecord rec = list[i];
                if (activeIds != null && !activeIds.Contains(rec.InstanceId))
                {
                    list.RemoveAt(i);
                    if (useMySql) _mySql.EnqueueDeleteOwnedVehicle(rec.InstanceId);
                    else changed = true;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(rec.LicensePlate))
                {
                    rec.LicensePlate = GenerateUniquePlate();
                    if (!useMySql) changed = true;
                }

                _ownedByInstanceId[rec.InstanceId] = rec;
                _ownedByPlate[NormalizePlateKey(rec.LicensePlate)] = rec;
            }

            if (!useMySql && changed)
                _store.MarkDirty();
        }

        public bool IsOwnedVehicle(uint instanceId) => _ownedByInstanceId.ContainsKey(instanceId);

        public bool IsOwnedVehicle(uint instanceId, out OwnedVehicleRecord record)
        {
            return _ownedByInstanceId.TryGetValue(instanceId, out record);
        }

        public bool TryFindByPlate(string plateInput, out OwnedVehicleRecord record)
        {
            record = null;
            string key = NormalizePlateKey(plateInput);
            if (string.IsNullOrEmpty(key)) return false;
            return _ownedByPlate.TryGetValue(key, out record);
        }

        public bool ValidateCustomPlate(string rawInput, out string formattedPlate, out decimal extraFee, out string error)
        {
            formattedPlate = null;
            extraFee = 0m;
            error = null;

            if (!_config.AllowCustomLicensePlates)
            {
                error = "Özel plaka sistemi şu anda kapalı.";
                return false;
            }

            string cityCode = GetCityCode();
            string cleaned = (rawInput ?? "").Trim().ToUpperInvariant();
            string[] tokens = cleaned.Split(new[] { '-', ' ', '_', '|' }, StringSplitOptions.RemoveEmptyEntries);

            string letters = "";
            string digits = "";

            if (tokens.Length >= 2)
            {
                int startIdx = (tokens[0] == cityCode && tokens.Length >= 3) ? 1 : 0;
                letters = tokens[startIdx];
                digits = tokens[startIdx + 1];
            }
            else
            {
                string compact = NormalizePlateKey(cleaned);
                if (compact.StartsWith(cityCode) && compact.Length > cityCode.Length && char.IsLetter(compact[cityCode.Length]))
                    compact = compact.Substring(cityCode.Length);

                int idx = 0;
                while (idx < compact.Length && char.IsLetter(compact[idx])) idx++;
                letters = compact.Substring(0, idx);
                digits = compact.Substring(idx);
            }

            if (letters.Length < 1 || letters.Length > 3)
            {
                error = "Özel plaka harf kısmı 1 ile 3 harf arasında olmalıdır!";
                return false;
            }
            for (int i = 0; i < letters.Length; i++)
            {
                if (letters[i] < 'A' || letters[i] > 'Z')
                {
                    error = "Özel plaka harf kısmında sadece İngilizce harfler (A-Z) kullanılabilir!";
                    return false;
                }
            }

            if (digits.Length < 2 || digits.Length > 3)
            {
                error = "Özel plaka rakam kısmı 2 veya 3 haneli olmalıdır!";
                return false;
            }
            for (int i = 0; i < digits.Length; i++)
            {
                if (digits[i] < '0' || digits[i] > '9')
                {
                    error = "Özel plaka son kısmında sadece rakam (0-9) kullanılabilir!";
                    return false;
                }
            }

            if (int.TryParse(digits, out int numVal) && numVal == 0)
            {
                error = "Plaka rakam kısmı 00 veya 000 olamaz!";
                return false;
            }

            formattedPlate = $"{cityCode} {letters} {digits}";
            if (_ownedByPlate.ContainsKey(NormalizePlateKey(formattedPlate)))
            {
                error = $"[{formattedPlate}] plakası zaten başka bir araçta kayıtlı! Başka bir plaka seç.";
                return false;
            }

            extraFee = Math.Max(0m, digits.Length == 2 ? _config.CustomPlatePrice2Digit : _config.CustomPlatePrice3Digit);
            return true;
        }

        private bool IsFreeAdmin(UnturnedPlayer player)
        {
            return _config.FreePurchaseForAdmins && player != null && (player.IsAdmin || player.HasPermission("galeri.admin"));
        }

        public bool TryPurchaseVehicle(
            UnturnedPlayer player,
            ShowroomSlotRuntime slot,
            out string error,
            out InteractableVehicle spawnedVehicle,
            out string assignedPlate,
            string hexColor = null,
            ushort variantVehicleId = 0,
            string customPlateInput = null)
        {
            error = null;
            spawnedVehicle = null;
            assignedPlate = "";

            if (player == null || player.Player == null || slot == null || slot.PoolItem == null || slot.Vehicle == null)
            {
                error = "Araç şu anda satın almaya uygun değil.";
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

            string customFormattedPlate = null;
            decimal plateFee = 0m;
            if (!string.IsNullOrWhiteSpace(customPlateInput) && customPlateInput.Trim() != "-")
            {
                if (!ValidateCustomPlate(customPlateInput, out customFormattedPlate, out plateFee, out string plateErr))
                {
                    error = plateErr;
                    return false;
                }
            }

            string dealershipId = slot.Slot != null ? slot.Slot.DealershipId : "merkez";
            SpawnPointData deliveryPoint = FindClearDeliveryPoint(dealershipId, out bool hasAnyForDealership);
            if (deliveryPoint == null)
            {
                error = !hasAnyForDealership
                    ? $"'{dealershipId}' galerisi için henüz araç teslimat (çıkış) noktası belirlenmemiş! (/galeri cikisekle)"
                    : "Bu galerinin teslimat alanı şu anda dolu, lütfen alanın açılmasını bekle.";
                return false;
            }

            decimal totalPrice = slot.PoolItem.Price + plateFee;
            if (!IsFreeAdmin(player))
            {
                if (_economy.GetBalance(player) < totalPrice)
                {
                    error = plateFee > 0m
                        ? $"Yetersiz bakiye! Araç + Özel Plaka Toplamı: {_config.CurrencySymbol}{totalPrice:N0}"
                        : $"Yetersiz bakiye! Gereken: {_config.CurrencySymbol}{totalPrice:N0}";
                    return false;
                }

                if (!_economy.TryWithdraw(player, totalPrice))
                {
                    error = "Ödeme işlemi gerçekleştirilemedi.";
                    return false;
                }
            }

            InteractableVehicle purchased = VehicleManager.spawnVehicleV2(
                spawnVehId,
                deliveryPoint.GetPosition(),
                deliveryPoint.GetRotation());

            if (purchased == null)
            {
                error = "Araç teslimat noktasına çıkarılamadı! Yetkililere bildirin.";
                return false;
            }

            VehicleManager.ServerSetVehicleLock(purchased, player.CSteamID, CSteamID.Nil, _config.LockPurchasedVehicleOnSpawn);
            VehicleReflectionHelper.FillVehicleStats(purchased);

            if (VehicleReflectionHelper.TryParseHexColor(hexColor, out Color32 paintColor))
                VehicleReflectionHelper.ApplyPaintColor(purchased, paintColor);

            assignedPlate = customFormattedPlate ?? GenerateUniquePlate();

            OwnedVehicleRecord record = new OwnedVehicleRecord
            {
                InstanceId = purchased.instanceID,
                VehicleId = spawnVehId,
                VehicleName = slot.DisplayName,
                LicensePlate = assignedPlate,
                OwnerSteamId = player.CSteamID.m_SteamID,
                OwnerName = player.CharacterName,
                PurchasedAtUtc = DateTime.UtcNow
            };

            _ownedByInstanceId[purchased.instanceID] = record;
            _ownedByPlate[NormalizePlateKey(assignedPlate)] = record;

            if (_mySql != null && _mySql.IsActive)
            {
                decimal paidAmount = IsFreeAdmin(player) ? 0m : totalPrice;
                _mySql.EnqueueInsertOwnedVehicle(record);
                _mySql.EnqueueInsertPurchaseLog(record, paidAmount, customFormattedPlate != null);
            }
            else
            {
                _store.Data.OwnedVehicles.Add(record);
                _store.MarkDirty();
            }

            if (_config.AutoAttachLicensePlate && _config.LicensePlateItemId != 0 &&
                (_config.AttachFrontLicensePlate || _config.AttachRearLicensePlate))
            {
                if (!VehicleReflectionHelper.AttachLicensePlatesToVehicle(
                    purchased,
                    _config.LicensePlateItemId,
                    assignedPlate,
                    player.CSteamID.m_SteamID,
                    _config.AttachFrontLicensePlate,
                    _config.AttachRearLicensePlate,
                    _config.FlipLicensePlate180,
                    out string plateErr) && !string.IsNullOrEmpty(plateErr))
                {
                    UnturnedChat.Say(player, "[Plaka Uyarı] " + plateErr, Color.yellow);
                }
            }

            _showroom.OnSlotPurchased(slot);
            spawnedVehicle = purchased;
            return true;
        }

        public bool TryReissuePlate(UnturnedPlayer player, InteractableVehicle vehicle, out string message)
        {
            if (player == null || vehicle == null)
            {
                message = "Hedef araç bulunamadı.";
                return false;
            }

            if (!IsOwnedVehicle(vehicle.instanceID, out OwnedVehicleRecord rec))
            {
                message = "Bu araç galeri sistemine kayıtlı değil.";
                return false;
            }

            if (rec.OwnerSteamId != player.CSteamID.m_SteamID && !player.IsAdmin)
            {
                message = "Sadece aracın sahibi plaka yenileyebilir!";
                return false;
            }

            decimal cost = _config.PlateReissueCost;
            if (cost > 0m && !IsFreeAdmin(player))
            {
                if (_economy.GetBalance(player) < cost)
                {
                    message = $"Plaka basımı için yetersiz bakiye! Gereken: {_config.CurrencySymbol}{cost:N0}";
                    return false;
                }
                if (!_economy.TryWithdraw(player, cost))
                {
                    message = "Ödeme alınamadı.";
                    return false;
                }
            }

            bool attached = VehicleReflectionHelper.AttachLicensePlatesToVehicle(
                vehicle,
                _config.LicensePlateItemId,
                rec.LicensePlate,
                rec.OwnerSteamId,
                _config.AttachFrontLicensePlate,
                _config.AttachRearLicensePlate,
                _config.FlipLicensePlate180,
                out string failReason);

            message = attached
                ? $"Plakanız aracınıza yeniden basıldı: [{rec.LicensePlate}]"
                : (failReason ?? $"Plaka objesi (ID: {_config.LicensePlateItemId}) oluşturulamadı!");
            return attached;
        }

        private string GenerateUniquePlate()
        {
            const string letters = "ABCDEFGHJKLMNPRSTUVYZ";
            string cityCode = GetCityCode();

            string plate = null;
            for (int attempt = 0; attempt < 1500; attempt++)
            {
                char l1 = letters[_plateRng.Next(letters.Length)];
                char l2 = letters[_plateRng.Next(letters.Length)];
                char l3 = letters[_plateRng.Next(letters.Length)];
                int num = _plateRng.Next(1, 1000);
                string candidate = $"{cityCode} {l1}{l2}{l3} {num:D3}";

                if (!_ownedByPlate.ContainsKey(NormalizePlateKey(candidate)))
                {
                    plate = candidate;
                    break;
                }
            }

            if (plate == null)
            {
                if (_store.Data.NextPlateNumber < 1) _store.Data.NextPlateNumber = 1;
                do
                {
                    plate = $"{cityCode} PLK {_store.Data.NextPlateNumber:D3}";
                    _store.Data.NextPlateNumber++;
                }
                while (_ownedByPlate.ContainsKey(NormalizePlateKey(plate)));
            }

            return plate;
        }

        private static bool IsAllowedVariant(VehiclePoolItem poolItem, ushort variantId)
        {
            if (poolItem.ColorVariants == null) return false;
            for (int i = 0; i < poolItem.ColorVariants.Count; i++)
                if (poolItem.ColorVariants[i].VehicleId == variantId) return true;
            return false;
        }

        public void HandleEnterOwnedVehicle(Player player, InteractableVehicle vehicle, OwnedVehicleRecord record, ref bool shouldAllow)
        {
            if (player == null || vehicle == null || record == null) return;

            ulong steamId = player.channel.owner.playerID.steamID.m_SteamID;
            if (steamId == record.OwnerSteamId)
                return;

            if (!_config.AllowPassengersInOwnedVehicle)
            {
                shouldAllow = false;
                UnturnedChat.Say(player.channel.owner.playerID.steamID, "Bu araç sadece sahibine özeldir!", Color.red);
                return;
            }

            bool driverSeatEmpty = vehicle.passengers != null && vehicle.passengers.Length > 0 && vehicle.passengers[0].player == null;
            if (driverSeatEmpty)
            {
                shouldAllow = false;
                UnturnedChat.Say(player.channel.owner.playerID.steamID, "Bu aracın şoför koltuğuna sadece aracı satın alan kişi binebilir!", Color.red);
            }
        }

        public void HandleSwapSeatOwnedVehicle(Player player, InteractableVehicle vehicle, OwnedVehicleRecord record, byte toSeatIndex, ref bool shouldAllow)
        {
            if (player == null || record == null) return;

            ulong steamId = player.channel.owner.playerID.steamID.m_SteamID;
            if (toSeatIndex == 0 && steamId != record.OwnerSteamId)
            {
                shouldAllow = false;
                UnturnedChat.Say(player.channel.owner.playerID.steamID, "Bu aracın şoför koltuğuna geçemezsin!", Color.red);
            }
        }

        public void TickCleanup(float now)
        {
            if (now < _nextCleanupAt || _ownedByInstanceId.Count == 0 || !Level.isLoaded) return;
            _nextCleanupAt = now + 15f;

            if (VehicleManager.vehicles == null) return;

            HashSet<uint> activeIds = new HashSet<uint>();
            for (int i = 0; i < VehicleManager.vehicles.Count; i++)
            {
                InteractableVehicle v = VehicleManager.vehicles[i];
                if (v != null && !v.isDead && !v.isExploded)
                    activeIds.Add(v.instanceID);
            }

            bool useMySql = _mySql != null && _mySql.IsActive;
            if (useMySql)
            {
                List<uint> toRemove = null;
                foreach (var kv in _ownedByInstanceId)
                {
                    if (!activeIds.Contains(kv.Key))
                    {
                        if (toRemove == null) toRemove = new List<uint>();
                        toRemove.Add(kv.Key);
                    }
                }
                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        uint id = toRemove[i];
                        if (_ownedByInstanceId.TryGetValue(id, out OwnedVehicleRecord r))
                            _ownedByPlate.Remove(NormalizePlateKey(r.LicensePlate));
                        _ownedByInstanceId.Remove(id);
                        _mySql.EnqueueDeleteOwnedVehicle(id);
                    }
                }
            }
            else
            {
                List<OwnedVehicleRecord> list = _store.Data.OwnedVehicles;
                bool changed = false;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (!activeIds.Contains(list[i].InstanceId))
                    {
                        _ownedByInstanceId.Remove(list[i].InstanceId);
                        _ownedByPlate.Remove(NormalizePlateKey(list[i].LicensePlate));
                        list.RemoveAt(i);
                        changed = true;
                    }
                }

                if (changed)
                    _store.MarkDirty();
            }
        }

        private SpawnPointData FindClearDeliveryPoint(string dealershipId, out bool hasAnyForDealership)
        {
            hasAnyForDealership = false;
            List<SpawnPointData> list = _store.Data.DeliveryPoints;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.Equals(list[i].DealershipId, dealershipId, StringComparison.OrdinalIgnoreCase))
                    continue;

                hasAnyForDealership = true;
                if (VehicleReflectionHelper.IsSpawnPointClear(list[i].GetPosition(), _config.SpawnClearanceRadius))
                    return list[i];
            }
            return null;
        }
    }
}