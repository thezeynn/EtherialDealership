using System;
using System.Collections.Generic;
using System.Globalization;
using AtelierDealership.Models;
using AtelierDealership.Services;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using SDG.Unturned;
using UnityEngine;

namespace AtelierDealership.Commands
{
    public class DealershipCommand : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "galeri";
        public string Help => "Oto galeri yönetim ve kullanım komutları.";
        public string Syntax => "<olustur|sil|liste|bolge|slot|testekle|testsil|testtemizle|cikisekle|cikissil|havuz|varyant|yenile|bilgi|bak|dene|bitir|satinal|sync>";
        public List<string> Aliases => new List<string> { "dealership" };
        public List<string> Permissions => new List<string> { "galeri.use" };

        public void Execute(IRocketPlayer caller, string[] args)
        {
            UnturnedPlayer player = (UnturnedPlayer)caller;
            AtelierDealershipPlugin plugin = AtelierDealershipPlugin.Instance;
            if (plugin == null) return;

            if (args.Length == 0)
            {
                SendHelp(player);
                return;
            }

            string sub = args[0].ToLowerInvariant();

            switch (sub)
            {
                case "sync":
                    plugin.ClientBridge.EnsureBridgeForPlayer(player);
                    UnturnedChat.Say(player, "Galeri verisi senkronize edildi.", Color.cyan);
                    return;

                case "bak":
                    HandleInspect(player, plugin);
                    return;

                case "dene":
                    HandleTry(player, plugin);
                    return;

                case "deneid":
                    if (args.Length >= 2 && uint.TryParse(args[1], out uint tryVehId))
                    {
                        string hex = args.Length >= 3 ? args[2] : null;
                        ushort varId = args.Length >= 4 && ushort.TryParse(args[3], out ushort v1) ? v1 : (ushort)0;
                        plugin.ClientBridge.ProcessTryRequest(player, tryVehId, hex, varId);
                    }
                    return;

                case "bitir":
                    plugin.ClientBridge.ProcessEndTestRequest(player);
                    return;

                case "satinal":
                    HandleBuy(player, plugin);
                    return;

                case "satinalid":
                    if (args.Length >= 2 && uint.TryParse(args[1], out uint buyVehId))
                    {
                        string hex = args.Length >= 3 ? args[2] : null;
                        ushort varId = args.Length >= 4 && ushort.TryParse(args[3], out ushort v2) ? v2 : (ushort)0;
                        string customPlate = args.Length >= 5 ? string.Join(" ", args, 4, args.Length - 4) : null;
                        plugin.ClientBridge.ProcessBuyRequest(player, buyVehId, hex, varId, customPlate);
                    }
                    return;
            }

            if (!player.IsAdmin && !player.HasPermission("galeri.admin"))
            {
                UnturnedChat.Say(player, "Bu alt komut için yetkin yok!", Color.red);
                return;
            }

            switch (sub)
            {
                case "olustur":
                case "ekle":
                    HandleCreateDealership(player, plugin, args);
                    break;
                case "sil":
                    HandleDeleteDealership(player, plugin, args);
                    break;
                case "liste":
                    HandleListDealerships(player, plugin);
                    break;
                case "bolge":
                    HandleLegacyZoneOrCreate(player, plugin, args);
                    break;
                case "slot":
                    HandleSlot(player, plugin, args);
                    break;
                case "testekle":
                    HandleAddTestPoint(player, plugin, args);
                    break;
                case "testsil":
                    HandleRemoveTestPoint(player, plugin);
                    break;
                case "testtemizle":
                    HandleClearTestPoints(player, plugin, args);
                    break;
                case "cikisekle":
                    HandleAddDeliveryPoint(player, plugin, args);
                    break;
                case "cikissil":
                    HandleRemoveDeliveryPoint(player, plugin);
                    break;
                case "havuz":
                    HandlePool(player, plugin, args);
                    break;
                case "varyant":
                    HandleVariant(player, plugin, args);
                    break;
                case "yenile":
                    plugin.Showroom.RebuildAllShowroomVehicles();
                    UnturnedChat.Say(player, "Tüm galeri vitrinleri havuzdan yenilendi.", Color.green);
                    break;
                case "bilgi":
                    HandleInfo(player, plugin);
                    break;
                default:
                    SendHelp(player);
                    break;
            }
        }

        private string ResolveTargetDealershipId(UnturnedPlayer player, AtelierDealershipPlugin plugin, string explicitId = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitId))
            {
                DealershipZoneData found = plugin.DataStore.FindDealershipById(explicitId);
                return found != null ? found.Id : null;
            }

            DealershipZoneData inside = plugin.DataStore.FindContainingDealership(player.Position);
            if (inside != null) return inside.Id;

            if (plugin.DataStore.Data.Dealerships.Count == 1)
                return plugin.DataStore.Data.Dealerships[0].Id;

            return null;
        }

        private void HandleCreateDealership(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length < 2)
            {
                UnturnedChat.Say(player, "Kullanım: /galeri olustur <galeriId> [yaricap] [Görünen Ad]", Color.yellow);
                return;
            }

            string id = args[1].Trim().ToLowerInvariant();
            float radius = 35f;
            int nameStartIdx = 2;

            if (args.Length >= 3 && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedR))
            {
                radius = Mathf.Clamp(parsedR, 5f, 300f);
                nameStartIdx = 3;
            }

            string displayName = args.Length > nameStartIdx
                ? string.Join(" ", args, nameStartIdx, args.Length - nameStartIdx)
                : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id) + " Galeri";

            DealershipZoneData z = plugin.DataStore.FindDealershipById(id);
            bool isNew = z == null;
            if (isNew)
            {
                z = new DealershipZoneData { Id = id };
                plugin.DataStore.Data.Dealerships.Add(z);
            }

            z.Enabled = true;
            z.Name = displayName;
            z.CenterX = player.Position.x;
            z.CenterY = player.Position.y;
            z.CenterZ = player.Position.z;
            z.Radius = radius;
            plugin.DataStore.SaveNow();

            UnturnedChat.Say(player,
                $"{(isNew ? "Yeni galeri oluşturuldu" : "Galeri güncellendi")}: ID='{id}' | Ad='{displayName}' | Yarıçap={radius:F1}m",
                Color.green);
        }

        private void HandleLegacyZoneOrCreate(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length >= 2 && !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                HandleCreateDealership(player, plugin, args);
                return;
            }

            float radius = 35f;
            if (args.Length >= 2 && float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedR))
                radius = Mathf.Clamp(parsedR, 5f, 300f);

            string name = args.Length >= 3 ? string.Join(" ", args, 2, args.Length - 2) : "Merkez Oto Galeri";
            DealershipZoneData inside = plugin.DataStore.FindContainingDealership(player.Position);
            string targetId = inside != null ? inside.Id : "merkez";

            DealershipZoneData z = plugin.DataStore.FindDealershipById(targetId);
            if (z == null)
            {
                z = new DealershipZoneData { Id = targetId };
                plugin.DataStore.Data.Dealerships.Add(z);
            }

            z.Enabled = true;
            z.Name = name;
            z.CenterX = player.Position.x;
            z.CenterY = player.Position.y;
            z.CenterZ = player.Position.z;
            z.Radius = radius;
            plugin.DataStore.SaveNow();

            UnturnedChat.Say(player, $"Galeri bölgesi '{targetId}' ayarlandı: '{name}' (Yarıçap: {radius:F1}m)", Color.green);
        }

        private void HandleDeleteDealership(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length < 2)
            {
                UnturnedChat.Say(player, "Kullanım: /galeri sil <galeriId>", Color.yellow);
                return;
            }

            string id = args[1].Trim().ToLowerInvariant();
            DealershipZoneData z = plugin.DataStore.FindDealershipById(id);
            if (z == null)
            {
                UnturnedChat.Say(player, $"'{id}' ID'li galeri bulunamadı!", Color.red);
                return;
            }

            plugin.Showroom.RemoveDealershipRuntimes(id);
            plugin.DataStore.Data.Dealerships.Remove(z);
            plugin.DataStore.Data.ShowroomSlots.RemoveAll(s => string.Equals(s.DealershipId, id, StringComparison.OrdinalIgnoreCase));
            plugin.DataStore.Data.TestPoints.RemoveAll(t => string.Equals(t.DealershipId, id, StringComparison.OrdinalIgnoreCase));
            plugin.DataStore.Data.DeliveryPoints.RemoveAll(d => string.Equals(d.DealershipId, id, StringComparison.OrdinalIgnoreCase));
            plugin.DataStore.SaveNow();

            UnturnedChat.Say(player, $"'{id}' galerisi ve tüm slot/test/çıkış noktaları silindi.", Color.green);
        }

        private void HandleListDealerships(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            DealershipDatabase db = plugin.DataStore.Data;
            if (db.Dealerships.Count == 0)
            {
                UnturnedChat.Say(player, "Henüz hiç galeri oluşturulmamış! /galeri olustur <id> <yaricap> <ad>", Color.yellow);
                return;
            }

            UnturnedChat.Say(player, $"Toplam {db.Dealerships.Count} galeri:", Color.cyan);
            for (int i = 0; i < db.Dealerships.Count; i++)
            {
                DealershipZoneData d = db.Dealerships[i];
                int slots = 0, tests = 0, dels = 0;
                for (int s = 0; s < db.ShowroomSlots.Count; s++) if (string.Equals(db.ShowroomSlots[s].DealershipId, d.Id, StringComparison.OrdinalIgnoreCase)) slots++;
                for (int t = 0; t < db.TestPoints.Count; t++) if (string.Equals(db.TestPoints[t].DealershipId, d.Id, StringComparison.OrdinalIgnoreCase)) tests++;
                for (int p = 0; p < db.DeliveryPoints.Count; p++) if (string.Equals(db.DeliveryPoints[p].DealershipId, d.Id, StringComparison.OrdinalIgnoreCase)) dels++;

                UnturnedChat.Say(player, $"• [{d.Id}] {d.Name} (R:{d.Radius:F0}m) | Slot:{slots} | Test:{tests} | Çıkış:{dels}", Color.white);
            }
        }

        private void HandleInspect(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            ShowroomSlotRuntime rt = plugin.Showroom.FindNearestSlot(player.Position, plugin.Configuration.Instance.MaxInteractDistance);
            if (rt == null)
            {
                UnturnedChat.Say(player, "Yakınında vitrin aracı yok.", Color.yellow);
                return;
            }

            string cur = plugin.Configuration.Instance.CurrencySymbol;
            UnturnedChat.Say(player,
                $"[{rt.DisplayName}] Fiyat: {cur}{rt.PoolItem.Price:N0} | Kategori: {rt.PoolItem.Category} | Hız: ~{rt.MaxSpeedKmh:F0} km/h | Koltuk: {rt.SeatCount} | Yakıt: {rt.FuelMax}",
                Color.cyan);
        }

        private void HandleTry(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            ShowroomSlotRuntime rt = plugin.Showroom.FindNearestSlot(player.Position, plugin.Configuration.Instance.MaxInteractDistance);
            if (rt == null)
            {
                UnturnedChat.Say(player, "Denemek için bir vitrin aracının yanına yaklaşmalısın.", Color.yellow);
                return;
            }

            plugin.ClientBridge.ProcessTryRequest(player, rt.InstanceId);
        }

        private void HandleBuy(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            ShowroomSlotRuntime rt = plugin.Showroom.FindNearestSlot(player.Position, plugin.Configuration.Instance.MaxInteractDistance);
            if (rt == null)
            {
                UnturnedChat.Say(player, "Satın almak için bir vitrin aracının yanına yaklaşmalısın.", Color.yellow);
                return;
            }

            plugin.ClientBridge.ProcessBuyRequest(player, rt.InstanceId);
        }

        private void HandleSlot(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length < 2)
            {
                UnturnedChat.Say(player, "Kullanım: /galeri slot <ekle [kategori] [galeriId] | sil | temizle [galeriId] | liste [galeriId]>", Color.yellow);
                return;
            }

            string action = args[1].ToLowerInvariant();
            List<ShowroomSlotData> slots = plugin.DataStore.Data.ShowroomSlots;

            if (action == "ekle")
            {
                string cat = args.Length >= 3 ? args[2] : "Genel";
                string explicitId = args.Length >= 4 ? args[3] : null;
                string dId = ResolveTargetDealershipId(player, plugin, explicitId);
                if (dId == null)
                {
                    UnturnedChat.Say(player, "Bir galeri bölgesinin içinde durun veya galeri ID belirtin! (/galeri olustur ...)", Color.red);
                    return;
                }

                int nextId = 1;
                for (int i = 0; i < slots.Count; i++)
                    if (slots[i].SlotId >= nextId) nextId = slots[i].SlotId + 1;

                ShowroomSlotData slot = new ShowroomSlotData
                {
                    DealershipId = dId,
                    SlotId = nextId,
                    Category = cat,
                    X = player.Position.x,
                    Y = player.Position.y + 0.05f,
                    Z = player.Position.z,
                    Yaw = player.Rotation
                };

                slots.Add(slot);
                plugin.DataStore.SaveNow();
                plugin.Showroom.AddSlotRuntimeAndSpawn(slot, delaySeconds: 3.0f);

                UnturnedChat.Say(player, $"[{dId}] Vitrin Slotu #{nextId} eklendi (Kat: {cat}). Araç 3 saniye içinde inecek, kenara çekil!", Color.green);
            }
            else if (action == "sil")
            {
                int bestIdx = FindNearestIndex(slots, player.Position, s => s.GetPosition(), 12f);
                if (bestIdx < 0)
                {
                    UnturnedChat.Say(player, "Yakında silinecek vitrin slotu bulunamadı.", Color.red);
                    return;
                }

                int removedId = slots[bestIdx].SlotId;
                string dId = slots[bestIdx].DealershipId;
                slots.RemoveAt(bestIdx);
                plugin.DataStore.SaveNow();
                plugin.Showroom.RemoveSlotRuntime(removedId);
                UnturnedChat.Say(player, $"[{dId}] Vitrin Slotu #{removedId} silindi.", Color.green);
            }
            else if (action == "temizle")
            {
                string explicitId = args.Length >= 3 ? args[2] : null;
                string dId = ResolveTargetDealershipId(player, plugin, explicitId);
                if (dId != null)
                {
                    slots.RemoveAll(s => string.Equals(s.DealershipId, dId, StringComparison.OrdinalIgnoreCase));
                    plugin.DataStore.SaveNow();
                    plugin.Showroom.RemoveDealershipRuntimes(dId);
                    UnturnedChat.Say(player, $"[{dId}] galerisinin tüm vitrin slotları temizlendi.", Color.green);
                }
                else
                {
                    slots.Clear();
                    plugin.DataStore.SaveNow();
                    plugin.Showroom.RebuildAllShowroomVehicles();
                    UnturnedChat.Say(player, "Tüm galerilerin vitrin slotları temizlendi.", Color.green);
                }
            }
            else if (action == "liste")
            {
                string explicitId = args.Length >= 3 ? args[2] : null;
                string filterId = ResolveTargetDealershipId(player, plugin, explicitId);
                UnturnedChat.Say(player, filterId != null ? $"[{filterId}] Vitrin Slotları:" : $"Tüm Vitrin Slotları ({slots.Count}):", Color.cyan);
                for (int i = 0; i < slots.Count; i++)
                {
                    ShowroomSlotData s = slots[i];
                    if (filterId != null && !string.Equals(s.DealershipId, filterId, StringComparison.OrdinalIgnoreCase)) continue;
                    UnturnedChat.Say(player, $"[{s.DealershipId}] #{s.SlotId} | Kat: {s.Category} | Araç ID: {s.CurrentVehicleId}", Color.white);
                }
            }
        }

        private void HandleAddTestPoint(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            string explicitId = args.Length >= 2 ? args[1] : null;
            string dId = ResolveTargetDealershipId(player, plugin, explicitId);
            if (dId == null)
            {
                UnturnedChat.Say(player, "Bir galeri bölgesinin içinde durun veya ID yazın: /galeri testekle <galeriId>", Color.red);
                return;
            }

            List<SpawnPointData> list = plugin.DataStore.Data.TestPoints;
            int nextId = 1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id >= nextId) nextId = list[i].Id + 1;

            list.Add(new SpawnPointData
            {
                DealershipId = dId,
                Id = nextId,
                X = player.Position.x,
                Y = player.Position.y + 0.25f,
                Z = player.Position.z,
                Yaw = player.Rotation
            });

            plugin.DataStore.SaveNow();
            UnturnedChat.Say(player, $"[{dId}] Test sürüşü noktası #{nextId} eklendi.", Color.green);
        }

        private void HandleRemoveTestPoint(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            List<SpawnPointData> list = plugin.DataStore.Data.TestPoints;
            int idx = FindNearestIndex(list, player.Position, p => p.GetPosition(), 15f);
            if (idx < 0)
            {
                UnturnedChat.Say(player, "Yakında test sürüşü noktası bulunamadı.", Color.red);
                return;
            }

            int id = list[idx].Id;
            string dId = list[idx].DealershipId;
            list.RemoveAt(idx);
            plugin.DataStore.SaveNow();
            UnturnedChat.Say(player, $"[{dId}] Test sürüşü noktası #{id} silindi.", Color.green);
        }

        private void HandleClearTestPoints(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            string explicitId = args.Length >= 2 ? args[1] : null;
            string dId = ResolveTargetDealershipId(player, plugin, explicitId);
            if (dId != null)
            {
                plugin.DataStore.Data.TestPoints.RemoveAll(t => string.Equals(t.DealershipId, dId, StringComparison.OrdinalIgnoreCase));
                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, $"[{dId}] galerisinin test noktaları temizlendi.", Color.green);
            }
            else
            {
                plugin.DataStore.Data.TestPoints.Clear();
                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, "Tüm test pisti noktaları temizlendi.", Color.green);
            }
        }

        private void HandleAddDeliveryPoint(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            string explicitId = args.Length >= 2 ? args[1] : null;
            string dId = ResolveTargetDealershipId(player, plugin, explicitId);
            if (dId == null)
            {
                UnturnedChat.Say(player, "Bir galeri bölgesinin içinde durun veya ID yazın: /galeri cikisekle <galeriId>", Color.red);
                return;
            }

            List<SpawnPointData> list = plugin.DataStore.Data.DeliveryPoints;
            int nextId = 1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id >= nextId) nextId = list[i].Id + 1;

            list.Add(new SpawnPointData
            {
                DealershipId = dId,
                Id = nextId,
                X = player.Position.x,
                Y = player.Position.y + 0.25f,
                Z = player.Position.z,
                Yaw = player.Rotation
            });

            plugin.DataStore.SaveNow();
            UnturnedChat.Say(player, $"[{dId}] Araç teslimat (çıkış) noktası #{nextId} eklendi.", Color.green);
        }

        private void HandleRemoveDeliveryPoint(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            List<SpawnPointData> list = plugin.DataStore.Data.DeliveryPoints;
            int idx = FindNearestIndex(list, player.Position, p => p.GetPosition(), 15f);
            if (idx < 0)
            {
                UnturnedChat.Say(player, "Yakında teslimat noktası bulunamadı.", Color.red);
                return;
            }

            int id = list[idx].Id;
            string dId = list[idx].DealershipId;
            list.RemoveAt(idx);
            plugin.DataStore.SaveNow();
            UnturnedChat.Say(player, $"[{dId}] Teslimat noktası #{id} silindi.", Color.green);
        }

        private void HandlePool(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length < 2)
            {
                UnturnedChat.Say(player, "Kullanım: /galeri havuz <ekle | sil | galeri | liste>", Color.yellow);
                return;
            }

            string action = args[1].ToLowerInvariant();
            List<VehiclePoolItem> pool = plugin.DataStore.Data.VehiclePool;

            if (action == "ekle")
            {
                if (args.Length < 4 || !ushort.TryParse(args[2], out ushort vehId) || !decimal.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal price))
                {
                    UnturnedChat.Say(player, "Kullanım: /galeri havuz ekle <vehicleId> <fiyat> [kategori] [isim]", Color.yellow);
                    return;
                }

                VehicleAsset asset = VehicleReflectionHelper.ResolveVehicleAsset(vehId, out string resolvedName);
                if (asset == null)
                {
                    UnturnedChat.Say(player, $"Vehicle ID {vehId} sunucu assetlerinde bulunamadı!", Color.red);
                    return;
                }

                string cat = args.Length >= 5 ? args[4] : "Genel";
                string customName = args.Length >= 6
                    ? string.Join(" ", args, 5, args.Length - 5)
                    : (!string.IsNullOrWhiteSpace(resolvedName) ? resolvedName : asset.vehicleName);

                VehiclePoolItem existing = FindPoolItem(pool, vehId);
                if (existing != null)
                {
                    existing.Price = price;
                    existing.Category = cat;
                    existing.Name = customName;
                }
                else
                {
                    pool.Add(new VehiclePoolItem
                    {
                        VehicleId = vehId,
                        Price = price,
                        Category = cat,
                        Name = customName,
                        Weight = 10
                    });
                }

                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, $"Havuz güncellendi: {customName} (ID: {vehId}) - {plugin.Configuration.Instance.CurrencySymbol}{price:N0} [{cat}]", Color.green);
            }
            else if (action == "galeri")
            {
                if (args.Length < 4 || !ushort.TryParse(args[2], out ushort vehId))
                {
                    UnturnedChat.Say(player, "Kullanım: /galeri havuz galeri <vehicleId> <galeri1,galeri2 | hepsi>", Color.yellow);
                    return;
                }

                VehiclePoolItem item = FindPoolItem(pool, vehId);
                if (item == null)
                {
                    UnturnedChat.Say(player, $"Vehicle ID {vehId} havuzda bulunamadı!", Color.red);
                    return;
                }

                if (item.DealershipIds == null) item.DealershipIds = new List<string>();
                item.DealershipIds.Clear();

                string target = args[3].Trim();
                if (!string.Equals(target, "hepsi", StringComparison.OrdinalIgnoreCase) && target != "*")
                {
                    string[] split = target.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < split.Length; i++)
                        item.DealershipIds.Add(split[i].Trim().ToLowerInvariant());
                }

                plugin.DataStore.SaveNow();
                string label = item.DealershipIds.Count == 0 ? "Tüm Galeriler" : string.Join(", ", item.DealershipIds.ToArray());
                UnturnedChat.Say(player, $"{item.Name} artık sadece şu galerilerde çıkabilir: {label} (Güncellemek için /galeri yenile)", Color.green);
            }
            else if (action == "sil")
            {
                if (args.Length < 3 || !ushort.TryParse(args[2], out ushort vehId))
                {
                    UnturnedChat.Say(player, "Kullanım: /galeri havuz sil <vehicleId>", Color.yellow);
                    return;
                }

                int removed = pool.RemoveAll(x => x.VehicleId == vehId);
                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, removed > 0 ? $"ID {vehId} havuzdan silindi." : "Araç havuzda bulunamadı.", removed > 0 ? Color.green : Color.red);
            }
            else if (action == "liste")
            {
                UnturnedChat.Say(player, $"Havuzda {pool.Count} araç var:", Color.cyan);
                for (int i = 0; i < pool.Count; i++)
                {
                    VehiclePoolItem item = pool[i];
                    string dTag = (item.DealershipIds != null && item.DealershipIds.Count > 0) ? string.Join(",", item.DealershipIds.ToArray()) : "Hepsi";
                    UnturnedChat.Say(player, $"ID:{item.VehicleId} | {item.Name} | {plugin.Configuration.Instance.CurrencySymbol}{item.Price:N0} | Kat:{item.Category} | Galeri:{dTag}", Color.white);
                }
            }
        }

        private void HandleVariant(UnturnedPlayer player, AtelierDealershipPlugin plugin, string[] args)
        {
            if (args.Length < 3 || !ushort.TryParse(args[2], out ushort mainId))
            {
                UnturnedChat.Say(player, "Kullanım: /galeri varyant <ekle <anaId> <varyantId> <renkHex> [isim] | sil <anaId> <varyantId> | liste <anaId>>", Color.yellow);
                return;
            }

            VehiclePoolItem poolItem = FindPoolItem(plugin.DataStore.Data.VehiclePool, mainId);
            if (poolItem == null)
            {
                UnturnedChat.Say(player, $"Ana araç ID {mainId} havuzda bulunamadı!", Color.red);
                return;
            }

            if (poolItem.ColorVariants == null)
                poolItem.ColorVariants = new List<VehicleColorVariant>();

            string action = args[1].ToLowerInvariant();
            if (action == "ekle")
            {
                if (args.Length < 5 || !ushort.TryParse(args[3], out ushort varId))
                {
                    UnturnedChat.Say(player, "Kullanım: /galeri varyant ekle <anaId> <varyantId> <renkHex> [isim]", Color.yellow);
                    return;
                }

                VehicleAsset varAsset = VehicleReflectionHelper.ResolveVehicleAsset(varId, out string varName);
                if (varAsset == null)
                {
                    UnturnedChat.Say(player, $"Varyant Vehicle ID {varId} bulunamadı!", Color.red);
                    return;
                }

                string hex = args[4].StartsWith("#") ? args[4] : "#" + args[4];
                string label = args.Length >= 6 ? string.Join(" ", args, 5, args.Length - 5) : (!string.IsNullOrWhiteSpace(varName) ? varName : $"Renk #{varId}");

                poolItem.ColorVariants.RemoveAll(v => v.VehicleId == varId);
                poolItem.ColorVariants.Add(new VehicleColorVariant { VehicleId = varId, ColorHex = hex, Name = label });
                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, $"{poolItem.Name} için varyant eklendi: {label} (ID:{varId}, {hex})", Color.green);
            }
            else if (action == "sil")
            {
                if (args.Length < 4 || !ushort.TryParse(args[3], out ushort varId))
                {
                    UnturnedChat.Say(player, "Kullanım: /galeri varyant sil <anaId> <varyantId>", Color.yellow);
                    return;
                }

                int rem = poolItem.ColorVariants.RemoveAll(v => v.VehicleId == varId);
                plugin.DataStore.SaveNow();
                UnturnedChat.Say(player, rem > 0 ? "Varyant silindi." : "Varyant bulunamadı.", rem > 0 ? Color.green : Color.red);
            }
            else if (action == "liste")
            {
                UnturnedChat.Say(player, $"{poolItem.Name} varyantları ({poolItem.ColorVariants.Count}):", Color.cyan);
                for (int i = 0; i < poolItem.ColorVariants.Count; i++)
                {
                    VehicleColorVariant v = poolItem.ColorVariants[i];
                    UnturnedChat.Say(player, $"  ID:{v.VehicleId} | {v.Name} | {v.ColorHex}", Color.white);
                }
            }
        }

        private void HandleInfo(UnturnedPlayer player, AtelierDealershipPlugin plugin)
        {
            DealershipDatabase db = plugin.DataStore.Data;
            ulong myId = player.CSteamID.m_SteamID;
            DealershipZoneData inside = plugin.DataStore.FindContainingDealership(player.Position);

            if (inside == null)
            {
                HandleListDealerships(player, plugin);
                return;
            }

            UnturnedChat.Say(player, $"Aktif Galeri: [{inside.Id}] {inside.Name} (R:{inside.Radius:F1}m) | Havuz: {db.VehiclePool.Count}", Color.cyan);
            for (int i = 0; i < db.TestPoints.Count; i++)
            {
                SpawnPointData tp = db.TestPoints[i];
                if (!string.Equals(tp.DealershipId, inside.Id, StringComparison.OrdinalIgnoreCase)) continue;
                bool clear = VehicleReflectionHelper.IsSpawnPointClear(tp.GetPosition(), 2.8f, 1.8f, myId);
                UnturnedChat.Say(player, $"  Test #{tp.Id}: {(clear ? "Müsait" : "DOLU")} ({tp.X:F1}, {tp.Z:F1})", clear ? Color.green : Color.yellow);
            }
        }

        private static VehiclePoolItem FindPoolItem(List<VehiclePoolItem> pool, ushort vehId)
        {
            for (int i = 0; i < pool.Count; i++)
                if (pool[i].VehicleId == vehId) return pool[i];
            return null;
        }

        private void SendHelp(UnturnedPlayer player)
        {
            UnturnedChat.Say(player, "/galeri <bak | dene | bitir | satinal | sync>", Color.cyan);
            if (player.IsAdmin || player.HasPermission("galeri.admin"))
            {
                UnturnedChat.Say(player, "Galeri: /galeri <olustur <id> [yaricap] [ad] | sil <id> | liste>", Color.yellow);
                UnturnedChat.Say(player, "Nokta: /galeri <slot | testekle | testsil | cikisekle | cikissil | havuz | yenile | bilgi>", Color.yellow);
            }
        }

        private static int FindNearestIndex<T>(List<T> list, Vector3 pos, Func<T, Vector3> posSelector, float maxDist)
        {
            int bestIdx = -1;
            float bestSq = maxDist * maxDist;
            for (int i = 0; i < list.Count; i++)
            {
                float sq = (posSelector(list[i]) - pos).sqrMagnitude;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }
    }
}