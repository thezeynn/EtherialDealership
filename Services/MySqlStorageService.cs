using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using AtelierDealership.Config;
using AtelierDealership.Models;
using Rocket.Core.Logging;

namespace AtelierDealership.Services
{
    public class MySqlStorageService
    {
        private readonly DealershipConfig _config;
        private readonly string _pluginDir;
        private readonly ConcurrentQueue<Action<DbConnection>> _writeQueue = new ConcurrentQueue<Action<DbConnection>>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);

        private Type _connectionType;
        private string _connectionString;
        private string _prefix = "dealership_";
        private Thread _workerThread;
        private volatile bool _running;

        public bool IsActive { get; private set; }
        public List<OwnedVehicleRecord> InitialOwnedRecords { get; } = new List<OwnedVehicleRecord>();

        private string TableOwned => _prefix + "owned_vehicles";
        private string TableLogs => _prefix + "purchase_logs";

        public MySqlStorageService(DealershipConfig config, string pluginDir)
        {
            _config = config;
            _pluginDir = pluginDir;
        }

        public void Initialize(List<OwnedVehicleRecord> fallbackJsonRecords)
        {
            IsActive = false;
            InitialOwnedRecords.Clear();

            if (!string.Equals(_config.StorageMode, "MySql", StringComparison.OrdinalIgnoreCase))
                return;

            _prefix = SanitizePrefix(_config.MySqlTablePrefix);
            _connectionType = ResolveMySqlConnectionType();

            if (_connectionType == null)
            {
                Logger.LogWarning("[AtelierDealership] MySql.Data.dll veya MySqlConnector.dll bulunamadi! JSON moduna geciliyor.");
                return;
            }

            _connectionString = string.Format(
                "Server={0};Port={1};Database={2};Uid={3};Pwd={4};Charset=utf8mb4;",
                _config.MySqlHost,
                _config.MySqlPort,
                _config.MySqlDatabase,
                _config.MySqlUsername,
                _config.MySqlPassword);

            try
            {
                using (DbConnection conn = CreateConnection())
                {
                    conn.Open();
                    EnsureTables(conn);
                    LoadAllOwned(conn);

                    if (InitialOwnedRecords.Count == 0 && fallbackJsonRecords != null && fallbackJsonRecords.Count > 0)
                    {
                        for (int i = 0; i < fallbackJsonRecords.Count; i++)
                        {
                            OwnedVehicleRecord r = fallbackJsonRecords[i];
                            InsertOwnedRecord(conn, r);
                            InitialOwnedRecords.Add(r);
                        }
                        Logger.Log($"[AtelierDealership] JSON'daki {fallbackJsonRecords.Count} arac kaydi MySQL'e aktarildi.");
                    }
                }

                _running = true;
                _workerThread = new Thread(WorkerLoop)
                {
                    IsBackground = true,
                    Name = "AtelierDealership_MySqlWorker"
                };
                _workerThread.Start();

                IsActive = true;
                Logger.Log($"[AtelierDealership] MySQL aktif! Yuklenen arac kaydi: {InitialOwnedRecords.Count}");
            }
            catch (Exception ex)
            {
                Logger.LogError("[AtelierDealership] MySQL baglanti hatasi, JSON moduna geciliyor: " + ex.Message);
                IsActive = false;
            }
        }

        public void EnqueueInsertOwnedVehicle(OwnedVehicleRecord rec)
        {
            if (!IsActive || rec == null) return;

            OwnedVehicleRecord copy = new OwnedVehicleRecord
            {
                InstanceId = rec.InstanceId,
                VehicleId = rec.VehicleId,
                VehicleName = rec.VehicleName,
                LicensePlate = rec.LicensePlate,
                OwnerSteamId = rec.OwnerSteamId,
                OwnerName = rec.OwnerName,
                PurchasedAtUtc = rec.PurchasedAtUtc,
                IsForSale = rec.IsForSale,
                SalePrice = rec.SalePrice
            };

            _writeQueue.Enqueue(conn => InsertOwnedRecord(conn, copy));
            _signal.Set();
        }

        public void EnqueueUpdateSaleState(uint instanceId, bool isForSale, decimal salePrice)
        {
            if (!IsActive) return;

            _writeQueue.Enqueue(conn =>
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"UPDATE `{TableOwned}` SET is_for_sale = @sale, sale_price = @price WHERE instance_id = @iid;";
                    AddParam(cmd, "@sale", isForSale ? 1 : 0);
                    AddParam(cmd, "@price", salePrice);
                    AddParam(cmd, "@iid", instanceId);
                    cmd.ExecuteNonQuery();
                }
            });
            _signal.Set();
        }

        public void EnqueueTransferOwnership(OwnedVehicleRecord rec)
        {
            if (!IsActive || rec == null) return;

            uint iid = rec.InstanceId;
            ulong sid = rec.OwnerSteamId;
            string oname = rec.OwnerName ?? "";
            DateTime dt = rec.PurchasedAtUtc;

            _writeQueue.Enqueue(conn =>
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"UPDATE `{TableOwned}` SET owner_steam_id = @sid, owner_name = @oname, is_for_sale = 0, sale_price = 0, purchased_at_utc = @dt WHERE instance_id = @iid;";
                    AddParam(cmd, "@sid", sid);
                    AddParam(cmd, "@oname", oname);
                    AddParam(cmd, "@dt", dt);
                    AddParam(cmd, "@iid", iid);
                    cmd.ExecuteNonQuery();
                }
            });
            _signal.Set();
        }

        public void EnqueueInsertPurchaseLog(OwnedVehicleRecord rec, decimal pricePaid, bool isCustomPlate)
        {
            if (!IsActive || rec == null) return;

            ushort vehId = rec.VehicleId;
            string vehName = rec.VehicleName ?? "";
            string plate = rec.LicensePlate ?? "";
            ulong steamId = rec.OwnerSteamId;
            string buyerName = rec.OwnerName ?? "";
            DateTime atUtc = rec.PurchasedAtUtc;

            _writeQueue.Enqueue(conn =>
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        $"INSERT INTO `{TableLogs}` (vehicle_id, vehicle_name, license_plate, buyer_steam_id, buyer_name, price_paid, is_custom_plate, purchased_at_utc) " +
                        "VALUES (@vid, @vname, @plate, @sid, @bname, @price, @custom, @dt);";
                    AddParam(cmd, "@vid", (int)vehId);
                    AddParam(cmd, "@vname", vehName);
                    AddParam(cmd, "@plate", plate);
                    AddParam(cmd, "@sid", steamId);
                    AddParam(cmd, "@bname", buyerName);
                    AddParam(cmd, "@price", pricePaid);
                    AddParam(cmd, "@custom", isCustomPlate ? 1 : 0);
                    AddParam(cmd, "@dt", atUtc);
                    cmd.ExecuteNonQuery();
                }
            });
            _signal.Set();
        }

        public void EnqueueDeleteOwnedVehicle(uint instanceId)
        {
            if (!IsActive) return;

            _writeQueue.Enqueue(conn =>
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"DELETE FROM `{TableOwned}` WHERE instance_id = @iid;";
                    AddParam(cmd, "@iid", instanceId);
                    cmd.ExecuteNonQuery();
                }
            });
            _signal.Set();
        }

        public void Shutdown()
        {
            if (!_running) return;
            _running = false;
            _signal.Set();
            try
            {
                if (_workerThread != null && _workerThread.IsAlive)
                    _workerThread.Join(3000);
            }
            catch { }
            IsActive = false;
        }

        private void WorkerLoop()
        {
            while (_running || !_writeQueue.IsEmpty)
            {
                if (_writeQueue.IsEmpty)
                {
                    _signal.WaitOne(500);
                    continue;
                }

                try
                {
                    using (DbConnection conn = CreateConnection())
                    {
                        conn.Open();
                        while (_writeQueue.TryDequeue(out Action<DbConnection> job))
                        {
                            try { job(conn); }
                            catch (Exception ex) { Logger.LogWarning("[AtelierDealership] MySQL sorgu hatasi: " + ex.Message); }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("[AtelierDealership] MySQL worker baglanti hatasi: " + ex.Message);
                    Thread.Sleep(1500);
                }
            }
        }

        private DbConnection CreateConnection()
        {
            return (DbConnection)Activator.CreateInstance(_connectionType, _connectionString);
        }

        private void EnsureTables(DbConnection conn)
        {
            using (DbCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText =
                    $"CREATE TABLE IF NOT EXISTS `{TableOwned}` (" +
                    "`id` INT AUTO_INCREMENT PRIMARY KEY," +
                    "`instance_id` INT UNSIGNED NOT NULL," +
                    "`vehicle_id` SMALLINT UNSIGNED NOT NULL," +
                    "`vehicle_name` VARCHAR(128) NOT NULL," +
                    "`license_plate` VARCHAR(32) NOT NULL," +
                    "`plate_key` VARCHAR(32) NOT NULL," +
                    "`owner_steam_id` BIGINT UNSIGNED NOT NULL," +
                    "`owner_name` VARCHAR(64) NOT NULL," +
                    "`purchased_at_utc` DATETIME NOT NULL," +
                    "`is_for_sale` TINYINT(1) NOT NULL DEFAULT 0," +
                    "`sale_price` DECIMAL(18,2) NOT NULL DEFAULT 0," +
                    "UNIQUE KEY `uq_plate_key` (`plate_key`)," +
                    "KEY `idx_instance_id` (`instance_id`)," +
                    "KEY `idx_owner_steam_id` (`owner_steam_id`)" +
                    ") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;";
                cmd.ExecuteNonQuery();
            }

            TryAddColumn(conn, TableOwned, "is_for_sale", "TINYINT(1) NOT NULL DEFAULT 0");
            TryAddColumn(conn, TableOwned, "sale_price", "DECIMAL(18,2) NOT NULL DEFAULT 0");

            using (DbCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText =
                    $"CREATE TABLE IF NOT EXISTS `{TableLogs}` (" +
                    "`id` INT AUTO_INCREMENT PRIMARY KEY," +
                    "`vehicle_id` SMALLINT UNSIGNED NOT NULL," +
                    "`vehicle_name` VARCHAR(128) NOT NULL," +
                    "`license_plate` VARCHAR(32) NOT NULL," +
                    "`buyer_steam_id` BIGINT UNSIGNED NOT NULL," +
                    "`buyer_name` VARCHAR(64) NOT NULL," +
                    "`price_paid` DECIMAL(18,2) NOT NULL," +
                    "`is_custom_plate` TINYINT(1) NOT NULL DEFAULT 0," +
                    "`purchased_at_utc` DATETIME NOT NULL," +
                    "KEY `idx_buyer` (`buyer_steam_id`)," +
                    "KEY `idx_plate` (`license_plate`)" +
                    ") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;";
                cmd.ExecuteNonQuery();
            }
        }

        private static void TryAddColumn(DbConnection conn, string table, string colName, string colDef)
        {
            try
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"ALTER TABLE `{table}` ADD COLUMN `{colName}` {colDef};";
                    cmd.ExecuteNonQuery();
                }
            }
            catch { }
        }

        private void LoadAllOwned(DbConnection conn)
        {
            using (DbCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SELECT instance_id, vehicle_id, vehicle_name, license_plate, owner_steam_id, owner_name, purchased_at_utc, is_for_sale, sale_price FROM `{TableOwned}`;";
                using (DbDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        InitialOwnedRecords.Add(new OwnedVehicleRecord
                        {
                            InstanceId = Convert.ToUInt32(reader.GetValue(0)),
                            VehicleId = Convert.ToUInt16(reader.GetValue(1)),
                            VehicleName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            LicensePlate = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            OwnerSteamId = Convert.ToUInt64(reader.GetValue(4)),
                            OwnerName = reader.IsDBNull(5) ? "" : reader.GetString(5),
                            PurchasedAtUtc = reader.IsDBNull(6) ? DateTime.UtcNow : Convert.ToDateTime(reader.GetValue(6)),
                            IsForSale = !reader.IsDBNull(7) && Convert.ToInt32(reader.GetValue(7)) != 0,
                            SalePrice = reader.IsDBNull(8) ? 0m : Convert.ToDecimal(reader.GetValue(8))
                        });
                    }
                }
            }
        }

        private void InsertOwnedRecord(DbConnection conn, OwnedVehicleRecord rec)
        {
            string plateKey = (rec.LicensePlate ?? "").Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();
            using (DbCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText =
                    $"INSERT INTO `{TableOwned}` (instance_id, vehicle_id, vehicle_name, license_plate, plate_key, owner_steam_id, owner_name, purchased_at_utc, is_for_sale, sale_price) " +
                    "VALUES (@iid, @vid, @vname, @plate, @pkey, @sid, @oname, @dt, @sale, @sprice) " +
                    "ON DUPLICATE KEY UPDATE instance_id = VALUES(instance_id), owner_steam_id = VALUES(owner_steam_id), owner_name = VALUES(owner_name), is_for_sale = VALUES(is_for_sale), sale_price = VALUES(sale_price);";
                AddParam(cmd, "@iid", rec.InstanceId);
                AddParam(cmd, "@vid", (int)rec.VehicleId);
                AddParam(cmd, "@vname", rec.VehicleName ?? "");
                AddParam(cmd, "@plate", rec.LicensePlate ?? "");
                AddParam(cmd, "@pkey", plateKey);
                AddParam(cmd, "@sid", rec.OwnerSteamId);
                AddParam(cmd, "@oname", rec.OwnerName ?? "");
                AddParam(cmd, "@dt", rec.PurchasedAtUtc);
                AddParam(cmd, "@sale", rec.IsForSale ? 1 : 0);
                AddParam(cmd, "@sprice", rec.SalePrice);
                cmd.ExecuteNonQuery();
            }
        }

        private static void AddParam(DbCommand cmd, string name, object value)
        {
            DbParameter p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }

        private Type ResolveMySqlConnectionType()
        {
            string[] typeNames = { "MySql.Data.MySqlClient.MySqlConnection", "MySqlConnector.MySqlConnection" };
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++)
            {
                for (int t = 0; t < typeNames.Length; t++)
                {
                    Type found = loaded[i].GetType(typeNames[t]);
                    if (found != null) return found;
                }
            }

            string[] searchDirs =
            {
                Path.GetFullPath(Path.Combine(_pluginDir, "..", "..", "Libraries")),
                _pluginDir
            };
            string[] dllNames = { "MySql.Data.dll", "MySqlConnector.dll" };

            for (int d = 0; d < searchDirs.Length; d++)
            {
                if (!Directory.Exists(searchDirs[d])) continue;
                for (int f = 0; f < dllNames.Length; f++)
                {
                    string full = Path.Combine(searchDirs[d], dllNames[f]);
                    if (!File.Exists(full)) continue;
                    try
                    {
                        Assembly asm = Assembly.LoadFrom(full);
                        for (int t = 0; t < typeNames.Length; t++)
                        {
                            Type found = asm.GetType(typeNames[t]);
                            if (found != null) return found;
                        }
                    }
                    catch { }
                }
            }

            return null;
        }

        private static string SanitizePrefix(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "dealership_";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')
                    sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "dealership_";
        }
    }
}