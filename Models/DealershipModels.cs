using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;

namespace AtelierDealership.Models
{
    public class DealershipZoneData
    {
        public string Id { get; set; } = "merkez";
        public bool Enabled { get; set; }
        public string Name { get; set; } = "Merkez Oto Galeri";
        public float CenterX { get; set; }
        public float CenterY { get; set; }
        public float CenterZ { get; set; }
        public float Radius { get; set; } = 35f;

        public Vector3 GetCenter() => new Vector3(CenterX, CenterY, CenterZ);
    }

    public class ShowroomSlotData
    {
        public string DealershipId { get; set; } = "merkez";
        public int SlotId { get; set; }
        public string Category { get; set; } = "Genel";
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Yaw { get; set; }
        public ushort CurrentVehicleId { get; set; }

        public Vector3 GetPosition() => new Vector3(X, Y, Z);
        public Quaternion GetRotation() => Quaternion.Euler(0f, Yaw, 0f);
    }

    public class SpawnPointData
    {
        public string DealershipId { get; set; } = "merkez";
        public int Id { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Yaw { get; set; }

        public Vector3 GetPosition() => new Vector3(X, Y, Z);
        public Quaternion GetRotation() => Quaternion.Euler(0f, Yaw, 0f);
    }

    public class VehicleColorVariant
    {
        public string Name { get; set; } = "";
        public ushort VehicleId { get; set; }
        public string ColorHex { get; set; } = "#FFFFFF";
    }

    public class VehiclePoolItem
    {
        public ushort VehicleId { get; set; }
        public string Name { get; set; } = "";
        public string Category { get; set; } = "Genel";
        public decimal Price { get; set; } = 50000m;
        public int Weight { get; set; } = 10;
        public List<string> DealershipIds { get; set; } = new List<string>();
        public List<VehicleColorVariant> ColorVariants { get; set; } = new List<VehicleColorVariant>();
    }

    public class OwnedVehicleRecord
    {
        public uint InstanceId { get; set; }
        public ushort VehicleId { get; set; }
        public string VehicleName { get; set; } = "";
        public string LicensePlate { get; set; } = "";
        public ulong OwnerSteamId { get; set; }
        public string OwnerName { get; set; } = "";
        public DateTime PurchasedAtUtc { get; set; }
        public bool IsForSale { get; set; }
        public decimal SalePrice { get; set; }
    }

    public class PendingReturnData
    {
        public ulong SteamId { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Yaw { get; set; }
    }

    public class PendingPayoutData
    {
        public ulong SteamId { get; set; }
        public decimal Amount { get; set; }
        public string Reason { get; set; } = "";
    }

    public class DealershipDatabase
    {
        public DealershipZoneData Zone { get; set; } = new DealershipZoneData();
        public List<DealershipZoneData> Dealerships { get; set; } = new List<DealershipZoneData>();
        public List<ShowroomSlotData> ShowroomSlots { get; set; } = new List<ShowroomSlotData>();
        public List<SpawnPointData> TestPoints { get; set; } = new List<SpawnPointData>();
        public List<SpawnPointData> DeliveryPoints { get; set; } = new List<SpawnPointData>();
        public List<VehiclePoolItem> VehiclePool { get; set; } = new List<VehiclePoolItem>();
        public List<OwnedVehicleRecord> OwnedVehicles { get; set; } = new List<OwnedVehicleRecord>();
        public List<PendingReturnData> PendingReturns { get; set; } = new List<PendingReturnData>();
        public List<PendingPayoutData> PendingPayouts { get; set; } = new List<PendingPayoutData>();
        public int NextPlateNumber { get; set; } = 1;
    }

    public class ShowroomSlotRuntime
    {
        public ShowroomSlotData Slot;
        public InteractableVehicle Vehicle;
        public uint InstanceId;
        public VehiclePoolItem PoolItem;
        public string DisplayName;
        public float MaxSpeedKmh;
        public ushort FuelMax;
        public byte SeatCount;
        public byte TrunkCols;
        public byte TrunkRows;
        public float PendingRespawnAt = -1f;
    }

    public class ActiveTestSession
    {
        public ulong PlayerSteamId;
        public InteractableVehicle Vehicle;
        public uint VehicleInstanceId;
        public VehiclePoolItem PoolItem;
        public string VehicleDisplayName;
        public Vector3 ReturnPosition;
        public float ReturnYaw;
        public float StartedAtRealtime;
        public float EndsAtRealtime;
        public int LastBroadcastSecond = -1;
        public bool IsEnding;
    }
}