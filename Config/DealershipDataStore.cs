using System;
using System.Collections.Generic;
using System.IO;
using AtelierDealership.Models;
using Newtonsoft.Json;
using Rocket.Core.Logging;

namespace AtelierDealership.Config
{
    public class DealershipDataStore
    {
        private readonly string _filePath;
        private bool _isDirty;
        private float _nextFlushAt;

        public DealershipDatabase Data { get; private set; } = new DealershipDatabase();

        public DealershipDataStore(string pluginDirectory)
        {
            if (!Directory.Exists(pluginDirectory))
                Directory.CreateDirectory(pluginDirectory);

            _filePath = Path.Combine(pluginDirectory, "DealershipData.json");
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    Data = new DealershipDatabase();
                    SeedDefaultVanillaPool();
                    SaveNow();
                    return;
                }

                string json = File.ReadAllText(_filePath);
                DealershipDatabase loaded = JsonConvert.DeserializeObject<DealershipDatabase>(json);
                Data = loaded ?? new DealershipDatabase();

                if (Data.Zone == null) Data.Zone = new DealershipZoneData();
                if (Data.ShowroomSlots == null) Data.ShowroomSlots = new List<ShowroomSlotData>();
                if (Data.TestPoints == null) Data.TestPoints = new List<SpawnPointData>();
                if (Data.DeliveryPoints == null) Data.DeliveryPoints = new List<SpawnPointData>();
                if (Data.VehiclePool == null) Data.VehiclePool = new List<VehiclePoolItem>();
                if (Data.OwnedVehicles == null) Data.OwnedVehicles = new List<OwnedVehicleRecord>();
                if (Data.PendingReturns == null) Data.PendingReturns = new List<PendingReturnData>();

                if (Data.VehiclePool.Count == 0)
                {
                    SeedDefaultVanillaPool();
                    SaveNow();
                }

                Logger.Log($"[AtelierDealership] Veri yuklendi -> Bolge:{(Data.Zone.Enabled ? Data.Zone.Name : "Yok")} | Vitrin:{Data.ShowroomSlots.Count} | Test:{Data.TestPoints.Count} | Cikis:{Data.DeliveryPoints.Count} | Havuz:{Data.VehiclePool.Count}");
            }
            catch (Exception ex)
            {
                Logger.LogError("[AtelierDealership] DealershipData.json okunamadi, yedek aliniyor: " + ex);
                try
                {
                    if (File.Exists(_filePath))
                        File.Copy(_filePath, _filePath + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                catch { }
                Data = new DealershipDatabase();
                SeedDefaultVanillaPool();
            }
        }

        private void SeedDefaultVanillaPool()
        {
            Data.VehiclePool.AddRange(new[]
            {
                new VehiclePoolItem { VehicleId = 1,   Name = "Black Offroader",  Category = "SUV",    Price = 65000m,  Weight = 10 },
                new VehiclePoolItem { VehicleId = 9,   Name = "Black Hatchback",  Category = "Sedan",  Price = 25000m,  Weight = 12 },
                new VehiclePoolItem { VehicleId = 17,  Name = "Black Truck",      Category = "Ticari", Price = 55000m,  Weight = 10 },
                new VehiclePoolItem { VehicleId = 25,  Name = "Black Sedan",      Category = "Sedan",  Price = 40000m,  Weight = 12 },
                new VehiclePoolItem { VehicleId = 30,  Name = "Red Sedan",        Category = "Sedan",  Price = 42000m,  Weight = 10 },
                new VehiclePoolItem { VehicleId = 35,  Name = "Black Van",        Category = "Ticari", Price = 48000m,  Weight = 8  },
                new VehiclePoolItem { VehicleId = 43,  Name = "Black Roadster",   Category = "Spor",   Price = 85000m,  Weight = 8  },
                new VehiclePoolItem { VehicleId = 48,  Name = "Red Roadster",     Category = "Spor",   Price = 88000m,  Weight = 8  },
                new VehiclePoolItem { VehicleId = 77,  Name = "Black Racecar",    Category = "Spor",   Price = 135000m, Weight = 5  },
                new VehiclePoolItem { VehicleId = 811, Name = "Red Sportscar",    Category = "Spor",   Price = 150000m, Weight = 6  },
                new VehiclePoolItem { VehicleId = 812, Name = "Black Sportscar",  Category = "Spor",   Price = 155000m, Weight = 6  }
            });
        }

        public void MarkDirty()
        {
            _isDirty = true;
            _nextFlushAt = UnityEngine.Time.realtimeSinceStartup + 2.0f;
        }

        public void TickFlush(float now)
        {
            if (_isDirty && now >= _nextFlushAt)
                SaveNow();
        }

        public void SaveNow()
        {
            _isDirty = false;
            try
            {
                string json = JsonConvert.SerializeObject(Data, Formatting.Indented);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                Logger.LogError("[AtelierDealership] DealershipData.json kaydedilemedi: " + ex);
            }
        }
    }
}