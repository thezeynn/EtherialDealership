using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AtelierDealership.Config;
using AtelierDealership.Models;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using SDG.NetTransport;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership.Services
{
    public class ClientBridgeService
    {
        private const int MaxPacketChars = 1650;

        private readonly DealershipConfig _config;
        private readonly DealershipDataStore _store;
        private readonly EconomyService _economy;
        private readonly ShowroomService _showroom;
        private readonly TestDriveService _testDrive;
        private readonly OwnershipService _ownership;

        private readonly Dictionary<ulong, string> _playerActiveDealership = new Dictionary<ulong, string>();
        private readonly HashSet<ulong> _bridgeInitializedPlayers = new HashSet<ulong>();
        private readonly Dictionary<ulong, int> _lastC2SSeq = new Dictionary<ulong, int>();
        private int _s2cSeq;
        private float _nextProximityScanAt;

        public ClientBridgeService(
            DealershipConfig config,
            DealershipDataStore store,
            EconomyService economy,
            ShowroomService showroom,
            TestDriveService testDrive,
            OwnershipService ownership)
        {
            _config = config;
            _store = store;
            _economy = economy;
            _showroom = showroom;
            _testDrive = testDrive;
            _ownership = ownership;
        }

        public void EnsureBridgeForPlayer(UnturnedPlayer player)
        {
            if (player == null || player.Player == null) return;
            ulong steamId = player.CSteamID.m_SteamID;

            if (_config.BridgeEffectId != 0 && !_bridgeInitializedPlayers.Contains(steamId))
            {
                _bridgeInitializedPlayers.Add(steamId);
                ITransportConnection conn = player.Player.channel.GetOwnerTransportConnection();
#pragma warning disable CS0618
                EffectManager.sendUIEffect(_config.BridgeEffectId, _config.BridgeEffectKey, conn, true);
#pragma warning restore CS0618
            }

            SendInit(player);
            SyncPlayerZoneAndVehicles(player);
            SendPlayerVehicleListings(player);
        }

        public void HandlePlayerDisconnected(ulong steamId)
        {
            _playerActiveDealership.Remove(steamId);
            _bridgeInitializedPlayers.Remove(steamId);
            _lastC2SSeq.Remove(steamId);
        }

        public void BroadcastShowroomToZonePlayers()
        {
            if (Provider.clients == null) return;

            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (sp == null || sp.player == null) continue;
                ulong steamId = sp.playerID.steamID.m_SteamID;

                if (_store.Data.Dealerships.Count == 0)
                    SendVehiclesOnly(sp.player, null);
                else if (_playerActiveDealership.TryGetValue(steamId, out string dId))
                    SendVehiclesOnly(sp.player, dId);
            }
        }

        public void BroadcastListingsToAllPlayers()
        {
            if (Provider.clients == null) return;
            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (sp == null || sp.player == null) continue;
                SendPlayerVehicleListings(UnturnedPlayer.FromSteamPlayer(sp));
            }
        }

        public void TickProximity(float now)
        {
            if (now < _nextProximityScanAt || _store.Data.Dealerships.Count == 0 || Provider.clients == null)
                return;

            _nextProximityScanAt = now + 0.50f;

            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (sp == null || sp.player == null) continue;

                ulong steamId = sp.playerID.steamID.m_SteamID;
                if (_testDrive.IsPlayerTesting(steamId)) continue;

                DealershipZoneData zone = _store.FindContainingDealership(sp.player.transform.position);
                string curId = zone != null ? zone.Id : null;
                _playerActiveDealership.TryGetValue(steamId, out string prevId);

                if (curId != null && !string.Equals(curId, prevId, StringComparison.OrdinalIgnoreCase))
                {
                    _playerActiveDealership[steamId] = curId;
                    UnturnedPlayer up = UnturnedPlayer.FromSteamPlayer(sp);
                    SendInit(up);
                    SendZoneAndVehicles(up, zone);
                }
                else if (curId == null && prevId != null)
                {
                    _playerActiveDealership.Remove(steamId);
                    SendPacket(sp.player, "ZONE|0|");
                }
            }
        }

        public void HandleEffectTextCommitted(Player player, string buttonName, string text)
        {
            if (player == null || string.IsNullOrEmpty(text)) return;
            if (!string.Equals(buttonName, _config.BridgeC2SObjectName, StringComparison.Ordinal))
                return;

            int sep = text.IndexOf('|');
            if (sep <= 0) return;

            if (!int.TryParse(text.Substring(0, sep), out int seq)) return;
            ulong steamId = player.channel.owner.playerID.steamID.m_SteamID;

            if (_lastC2SSeq.TryGetValue(steamId, out int lastSeq) && seq <= lastSeq)
                return;
            _lastC2SSeq[steamId] = seq;

            string body = text.Substring(sep + 1);
            string[] parts = body.Split('|');
            if (parts.Length == 0) return;

            UnturnedPlayer up = UnturnedPlayer.FromPlayer(player);
            string cmd = parts[0];

            if (cmd == "READY")
            {
                SendInit(up);
                SyncPlayerZoneAndVehicles(up);
                SendPlayerVehicleListings(up);
            }
            else if (cmd == "TRY" && parts.Length >= 2 && uint.TryParse(parts[1], out uint tryId))
            {
                string hex = parts.Length >= 3 ? parts[2] : null;
                ushort varId = parts.Length >= 4 && ushort.TryParse(parts[3], out ushort v1) ? v1 : (ushort)0;
                ProcessTryRequest(up, tryId, hex, varId);
            }
            else if (cmd == "END_TEST")
            {
                ProcessEndTestRequest(up);
            }
            else if (cmd == "BUY" && parts.Length >= 2 && uint.TryParse(parts[1], out uint buyId))
            {
                string hex = parts.Length >= 3 ? parts[2] : null;
                ushort varId = parts.Length >= 4 && ushort.TryParse(parts[3], out ushort v2) ? v2 : (ushort)0;
                string customPlate = parts.Length >= 5 ? DecodeB64(parts[4]) : null;
                ProcessBuyRequest(up, buyId, hex, varId, customPlate);
            }
            else if (cmd == "LIST_SALE" && parts.Length >= 3 &&
                     uint.TryParse(parts[1], out uint listId) &&
                     decimal.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal salePrice))
            {
                bool ok = _ownership.TrySetVehicleForSale(up, listId, true, salePrice, out string msg);
                NotifyPlayer(up, msg, isError: !ok);
            }
            else if (cmd == "CANCEL_SALE" && parts.Length >= 2 && uint.TryParse(parts[1], out uint cancelId))
            {
                bool ok = _ownership.TrySetVehicleForSale(up, cancelId, false, 0m, out string msg);
                NotifyPlayer(up, msg, isError: !ok);
            }
            else if (cmd == "BUY_P2P" && parts.Length >= 2 && uint.TryParse(parts[1], out uint p2pId))
            {
                if (_ownership.TryBuyPlayerVehicle(up, p2pId, out string err, out OwnedVehicleRecord rec, out decimal payout, out ulong oldOwner, out decimal paid))
                {
                    SendInit(up);
                    NotifyPlayer(up, $"{rec.VehicleName} [{rec.LicensePlate}] aracını {_config.CurrencySymbol}{paid:N0} karşılığında satın aldın! Plaka sana devredildi.", isError: false);

                    try
                    {
                        UnturnedPlayer seller = UnturnedPlayer.FromCSteamID(new CSteamID(oldOwner));
                        if (seller != null && seller.Player != null)
                        {
                            SendInit(seller);
                            NotifyPlayer(seller, $"[{rec.LicensePlate}] plakalı aracın {up.CharacterName} tarafından {_config.CurrencySymbol}{payout:N0}'e satın alındı!", isError: false);
                        }
                    }
                    catch { }
                }
                else
                {
                    NotifyPlayer(up, err, isError: true);
                }
            }
        }

        public void ProcessTryRequest(UnturnedPlayer player, uint instanceId, string hexColor = null, ushort variantVehicleId = 0)
        {
            if (!ValidateShowroomInteraction(player, instanceId, out ShowroomSlotRuntime runtime, out string err))
            {
                NotifyPlayer(player, err, isError: true);
                return;
            }

            if (!_testDrive.TryStartTestDrive(player, runtime, out string testErr, hexColor, variantVehicleId))
            {
                NotifyPlayer(player, testErr, isError: true);
                return;
            }

            NotifyPlayer(player, $"{runtime.DisplayName} test sürüşü başladı! Süre: {_config.TestDriveDurationSeconds} sn.", isError: false);
        }

        public void ProcessEndTestRequest(UnturnedPlayer player)
        {
            ulong steamId = player.CSteamID.m_SteamID;
            if (!_testDrive.IsPlayerTesting(steamId))
            {
                NotifyPlayer(player, "Aktif bir test sürüşün yok.", isError: true);
                return;
            }

            _testDrive.EndTestDrive(steamId, "Test sürüşü sonlandırıldı.");
        }

        public void ProcessBuyRequest(UnturnedPlayer player, uint instanceId, string hexColor = null, ushort variantVehicleId = 0, string customPlateInput = null)
        {
            if (!ValidateShowroomInteraction(player, instanceId, out ShowroomSlotRuntime runtime, out string err))
            {
                NotifyPlayer(player, err, isError: true);
                return;
            }

            if (!_ownership.TryPurchaseVehicle(player, runtime, out string buyErr, out InteractableVehicle boughtVeh, out string plate, hexColor, variantVehicleId, customPlateInput))
            {
                NotifyPlayer(player, buyErr, isError: true);
                return;
            }

            SendInit(player);

            if (boughtVeh != null && player.Player != null)
            {
                Vector3 p = boughtVeh.transform.position;
                SendPacket(player.Player, string.Format(
                    CultureInfo.InvariantCulture,
                    "PURCHASED|{0:F2}|{1:F2}|{2:F2}|{3}",
                    p.x, p.y, p.z, EncodeB64($"{runtime.DisplayName} [{plate}]")));
            }

            NotifyPlayer(player, $"{runtime.DisplayName} satın alındı! Plaka: [{plate}]", isError: false);
        }

        public void SendTestStarted(ulong steamId, ActiveTestSession session)
        {
            Player p = PlayerTool.getPlayer(new CSteamID(steamId));
            if (p == null) return;
            SendPacket(p, $"TEST_START|{session.VehicleInstanceId}|{EncodeB64(session.VehicleDisplayName)}|{Math.Max(1, _config.TestDriveDurationSeconds)}");
        }

        public void SendTestTick(ulong steamId, int remainingSeconds)
        {
            Player p = PlayerTool.getPlayer(new CSteamID(steamId));
            if (p == null) return;
            SendPacket(p, $"TEST_TICK|{remainingSeconds}");
        }

        public void SendTestEnded(ulong steamId, string reason)
        {
            Player p = PlayerTool.getPlayer(new CSteamID(steamId));
            if (p == null) return;
            SendPacket(p, $"TEST_END|{EncodeB64(reason ?? "")}");
            UnturnedChat.Say(new CSteamID(steamId), reason, Color.green);
        }

        private void SyncPlayerZoneAndVehicles(UnturnedPlayer player)
        {
            ulong steamId = player.CSteamID.m_SteamID;

            if (_store.Data.Dealerships.Count == 0)
            {
                SendPacket(player.Player, $"ZONE|1|{EncodeB64("Oto Galeri")}");
                SendVehiclesOnly(player.Player, null);
                return;
            }

            DealershipZoneData zone = _store.FindContainingDealership(player.Position);
            if (zone != null)
            {
                _playerActiveDealership[steamId] = zone.Id;
                SendZoneAndVehicles(player, zone);
            }
            else
            {
                _playerActiveDealership.Remove(steamId);
                SendPacket(player.Player, "ZONE|0|");
            }
        }

        private bool ValidateShowroomInteraction(UnturnedPlayer player, uint instanceId, out ShowroomSlotRuntime runtime, out string error)
        {
            runtime = null;
            error = null;

            if (player == null || player.Player == null)
            {
                error = "Oyuncu bulunamadı.";
                return false;
            }

            if (_testDrive.IsPlayerTesting(player.CSteamID.m_SteamID))
            {
                error = "Test sürüşü sırasındayken bu işlemi yapamazsın.";
                return false;
            }

            if (_config.CloseAtNight && VehicleReflectionHelper.IsNighttime())
            {
                error = _config.NightClosedMessage;
                return false;
            }

            if (!_showroom.TryGetByInstanceId(instanceId, out runtime) || runtime.Vehicle == null)
            {
                error = "Bu araç artık vitrinde bulunmuyor.";
                return false;
            }

            if (_store.Data.Dealerships.Count > 0)
            {
                string targetDealershipId = runtime.Slot != null ? runtime.Slot.DealershipId : "merkez";
                DealershipZoneData zone = _store.FindDealershipById(targetDealershipId);
                if (zone != null && zone.Enabled)
                {
                    float rSq = zone.Radius * zone.Radius;
                    if ((player.Position - zone.GetCenter()).sqrMagnitude > rSq)
                    {
                        error = $"Bu işlem için {zone.Name} bölgesinin içinde olmalısın.";
                        return false;
                    }
                }
            }

            float maxDist = _config.MaxInteractDistance;
            if ((player.Position - runtime.Vehicle.transform.position).sqrMagnitude > maxDist * maxDist)
            {
                error = "Araca yeterince yakın değilsin!";
                return false;
            }

            return true;
        }

        private void SendInit(UnturnedPlayer player)
        {
            if (player == null || player.Player == null) return;
            decimal bal = _economy.GetBalance(player);
            int admin = player.IsAdmin ? 1 : 0;
            int customAllowed = _config.AllowCustomLicensePlates ? 1 : 0;
            int closeAtNight = _config.CloseAtNight ? 1 : 0;
            SendPacket(player.Player,
                $"INIT|{bal.ToString(CultureInfo.InvariantCulture)}|{admin}|{EncodeB64(_config.CurrencySymbol)}|{_config.TestDriveDurationSeconds}|{_config.LicensePlateItemId}|{customAllowed}|{_config.CustomPlatePrice3Digit.ToString(CultureInfo.InvariantCulture)}|{_config.CustomPlatePrice2Digit.ToString(CultureInfo.InvariantCulture)}|{EncodeB64(_ownership.GetCityCode())}|{closeAtNight}");
        }

        private void SendPlayerVehicleListings(UnturnedPlayer player)
        {
            if (player == null || player.Player == null) return;

            List<uint> mine = _ownership.GetOwnedVehicleIdsForPlayer(player.CSteamID.m_SteamID);
            SendPacket(player.Player, "MY_VEHICLES|" + string.Join(",", mine.ToArray()));

            List<OwnedVehicleRecord> listings = _ownership.GetAllForSaleVehicles();
            StringBuilder sb = new StringBuilder(256);
            for (int i = 0; i < listings.Count; i++)
            {
                OwnedVehicleRecord r = listings[i];
                sb.Append(r.InstanceId).Append(';')
                  .Append(r.SalePrice.ToString(CultureInfo.InvariantCulture)).Append(';')
                  .Append(EncodeB64(r.OwnerName)).Append(';')
                  .Append(EncodeB64(r.LicensePlate)).Append('\n');
            }
            SendPacket(player.Player, "FOR_SALE|" + sb.ToString());
        }

        private void SendZoneAndVehicles(UnturnedPlayer player, DealershipZoneData zone)
        {
            if (player == null || player.Player == null || zone == null) return;
            SendPacket(player.Player, $"ZONE|1|{EncodeB64(zone.Name)}");
            SendVehiclesOnly(player.Player, zone.Id);
        }

        private void SendVehiclesOnly(Player player, string dealershipId)
        {
            StringBuilder sb = new StringBuilder(512);
            IReadOnlyList<ShowroomSlotRuntime> runtimes = _showroom.Runtimes;

            for (int i = 0; i < runtimes.Count; i++)
            {
                ShowroomSlotRuntime rt = runtimes[i];
                if (rt.Vehicle == null || rt.PoolItem == null) continue;
                if (!string.IsNullOrEmpty(dealershipId) && rt.Slot != null &&
                    !string.Equals(rt.Slot.DealershipId, dealershipId, StringComparison.OrdinalIgnoreCase))
                    continue;

                Vector3 pos = rt.Vehicle.transform.position;
                sb.Append(rt.InstanceId).Append(';')
                  .Append(rt.PoolItem.VehicleId).Append(';')
                  .Append(EncodeB64(rt.DisplayName)).Append(';')
                  .Append(EncodeB64(rt.PoolItem.Category)).Append(';')
                  .Append(rt.PoolItem.Price.ToString(CultureInfo.InvariantCulture)).Append(';')
                  .Append(rt.MaxSpeedKmh.ToString("F0", CultureInfo.InvariantCulture)).Append(';')
                  .Append(rt.FuelMax).Append(';')
                  .Append(rt.SeatCount).Append(';')
                  .Append(rt.TrunkCols).Append(';')
                  .Append(rt.TrunkRows).Append(';')
                  .Append(pos.x.ToString("F2", CultureInfo.InvariantCulture)).Append(';')
                  .Append(pos.y.ToString("F2", CultureInfo.InvariantCulture)).Append(';')
                  .Append(pos.z.ToString("F2", CultureInfo.InvariantCulture)).Append(';')
                  .Append(EncodeVariants(rt.PoolItem.ColorVariants))
                  .Append('\n');
            }

            string payload = sb.ToString();
            if (payload.Length <= MaxPacketChars)
            {
                SendPacket(player, "VEHICLES|" + payload);
                return;
            }

            string b64All = EncodeB64(payload);
            int totalChunks = Mathf.CeilToInt(b64All.Length / (float)MaxPacketChars);
            for (int c = 0; c < totalChunks; c++)
            {
                int start = c * MaxPacketChars;
                int len = Math.Min(MaxPacketChars, b64All.Length - start);
                SendPacket(player, $"VEH_CHUNK|{c}|{totalChunks}|{b64All.Substring(start, len)}");
            }
        }

        private static string EncodeVariants(List<VehicleColorVariant> variants)
        {
            if (variants == null || variants.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < variants.Count; i++)
            {
                if (i > 0) sb.Append(',');
                VehicleColorVariant v = variants[i];
                sb.Append(v.VehicleId).Append(':').Append(v.ColorHex ?? "#FFFFFF").Append(':').Append(EncodeB64(v.Name));
            }
            return sb.ToString();
        }

        private void NotifyPlayer(UnturnedPlayer player, string message, bool isError)
        {
            if (player == null) return;
            if (player.Player != null)
                SendPacket(player.Player, $"TOAST|{(isError ? 1 : 0)}|{EncodeB64(message)}");
            UnturnedChat.Say(player, message, isError ? Color.red : Color.green);
        }

        private void SendPacket(Player player, string payload)
        {
            if (player == null) return;

            _s2cSeq++;
            ITransportConnection conn = player.channel.GetOwnerTransportConnection();
            EffectManager.sendUIEffectText(_config.BridgeEffectKey, conn, true, _config.BridgeS2CObjectName, $"{_s2cSeq}|{payload}");
        }

        private static string EncodeB64(string text)
        {
            return string.IsNullOrEmpty(text) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        }

        private static string DecodeB64(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
            catch { return ""; }
        }
    }
}