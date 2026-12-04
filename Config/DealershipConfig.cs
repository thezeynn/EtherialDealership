using Rocket.API;

namespace AtelierDealership.Config
{
    public class DealershipConfig : IRocketPluginConfiguration
    {
        public string EconomyMode { get; set; } = "Uconomy";
        public string CurrencySymbol { get; set; } = "$";
        public bool FreePurchaseForAdmins { get; set; } = true;
        public bool LockPurchasedVehicleOnSpawn { get; set; } = true;

        public int TestDriveDurationSeconds { get; set; } = 60;
        public int TestDriveCooldownSeconds { get; set; } = 60;
        public float StockRefreshDelaySeconds { get; set; } = 6f;
        public bool AvoidDuplicatesInShowroom { get; set; } = true;
        public bool FreezeShowroomVehicles { get; set; } = true;
        public bool ShowroomHeadlightsOn { get; set; } = true;
        public bool AllowPassengersInOwnedVehicle { get; set; } = false;

        public float MaxInteractDistance { get; set; } = 9f;
        public float SpawnClearanceRadius { get; set; } = 4.5f;

        // Plaka Sistemi Ayarları (Mod ID: 9995)
        public ushort LicensePlateItemId { get; set; } = 9995;
        public bool AutoAttachLicensePlate { get; set; } = true;
        public bool AttachFrontLicensePlate { get; set; } = true;
        public bool AttachRearLicensePlate { get; set; } = true;
        public bool ProtectLicensePlateBarricade { get; set; } = true;
        public bool LockLicensePlateText { get; set; } = true;
        public bool FlipLicensePlate180 { get; set; } = false;
        public string LicensePlatePrefix { get; set; } = "34 GAL";
        public decimal PlateReissueCost { get; set; } = 500m;

        // Özel Plaka Ayarları
        public bool AllowCustomLicensePlates { get; set; } = true;
        public decimal CustomPlatePrice3Digit { get; set; } = 15000m;
        public decimal CustomPlatePrice2Digit { get; set; } = 25000m;

        // Oyuncular Arası (2. El) Araç Satışı Ayarları
        public bool AllowPlayerToPlayerSale { get; set; } = true;
        public decimal MinPlayerSalePrice { get; set; } = 1000m;
        public decimal MaxPlayerSalePrice { get; set; } = 50000000m;
        public decimal PlayerSaleTaxPercent { get; set; } = 0m;

        // Akşam Kapanma Ayarları
        public bool CloseAtNight { get; set; } = true;
        public string NightClosedMessage { get; set; } = "Galeri akşam/gece saatlerinde kapalıdır! Sabah tekrar bekleriz.";

        // Depolama Ayarları ("Json" veya "MySql")
        public string StorageMode { get; set; } = "Json";
        public string MySqlHost { get; set; } = "127.0.0.1";
        public int MySqlPort { get; set; } = 3306;
        public string MySqlDatabase { get; set; } = "unturned";
        public string MySqlUsername { get; set; } = "root";
        public string MySqlPassword { get; set; } = "";
        public string MySqlTablePrefix { get; set; } = "dealership_";

        // Client UI Bridge Effect Ayarları
        public ushort BridgeEffectId { get; set; } = 0;
        public short BridgeEffectKey { get; set; } = 25405;
        public string BridgeS2CObjectName { get; set; } = "Bridge_Galeri_S2C";
        public string BridgeC2SObjectName { get; set; } = "Bridge_Galeri_C2S";

        public void LoadDefaults()
        {
            EconomyMode = "Uconomy";
            CurrencySymbol = "$";
            FreePurchaseForAdmins = true;
            LockPurchasedVehicleOnSpawn = true;

            TestDriveDurationSeconds = 60;
            TestDriveCooldownSeconds = 60;
            StockRefreshDelaySeconds = 6f;
            AvoidDuplicatesInShowroom = true;
            FreezeShowroomVehicles = true;
            ShowroomHeadlightsOn = true;
            AllowPassengersInOwnedVehicle = false;
            MaxInteractDistance = 9f;
            SpawnClearanceRadius = 4.5f;

            LicensePlateItemId = 9995;
            AutoAttachLicensePlate = true;
            AttachFrontLicensePlate = true;
            AttachRearLicensePlate = true;
            ProtectLicensePlateBarricade = true;
            LockLicensePlateText = true;
            FlipLicensePlate180 = false;
            LicensePlatePrefix = "34 GAL";
            PlateReissueCost = 500m;

            AllowCustomLicensePlates = true;
            CustomPlatePrice3Digit = 15000m;
            CustomPlatePrice2Digit = 25000m;

            AllowPlayerToPlayerSale = true;
            MinPlayerSalePrice = 1000m;
            MaxPlayerSalePrice = 50000000m;
            PlayerSaleTaxPercent = 0m;

            CloseAtNight = true;
            NightClosedMessage = "Galeri akşam/gece saatlerinde kapalıdır! Sabah tekrar bekleriz.";

            StorageMode = "Json";
            MySqlHost = "127.0.0.1";
            MySqlPort = 3306;
            MySqlDatabase = "unturned";
            MySqlUsername = "root";
            MySqlPassword = "";
            MySqlTablePrefix = "dealership_";

            BridgeEffectId = 0;
            BridgeEffectKey = 25405;
            BridgeS2CObjectName = "Bridge_Galeri_S2C";
            BridgeC2SObjectName = "Bridge_Galeri_C2S";
        }
    }
}