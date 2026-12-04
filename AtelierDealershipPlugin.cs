using System.Collections;
using AtelierDealership.Config;
using AtelierDealership.Models;
using AtelierDealership.Services;
using Rocket.Core.Plugins;
using Rocket.Unturned;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Events;
using Rocket.Unturned.Player;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership
{
    public class AtelierDealershipPlugin : RocketPlugin<DealershipConfig>
    {
        public static AtelierDealershipPlugin Instance { get; private set; }

        public DealershipDataStore DataStore { get; private set; }
        public MySqlStorageService MySqlStorage { get; private set; }
        public EconomyService Economy { get; private set; }
        public ShowroomService Showroom { get; private set; }
        public TestDriveService TestDrive { get; private set; }
        public OwnershipService Ownership { get; private set; }
        public ClientBridgeService ClientBridge { get; private set; }

        private Coroutine _worldInitRoutine;

        protected override void Load()
        {
            Instance = this;
            VehicleReflectionHelper.EnsureInitialized();

            DataStore = new DealershipDataStore(Directory);
            DataStore.Load();

            MySqlStorage = new MySqlStorageService(Configuration.Instance, Directory);
            MySqlStorage.Initialize(DataStore.Data.OwnedVehicles);

            Economy = new EconomyService(Configuration.Instance);
            Showroom = new ShowroomService(Configuration.Instance, DataStore);
            TestDrive = new TestDriveService(this, Configuration.Instance, DataStore);
            Ownership = new OwnershipService(Configuration.Instance, DataStore, Economy, Showroom, MySqlStorage);
            ClientBridge = new ClientBridgeService(Configuration.Instance, DataStore, Economy, Showroom, TestDrive, Ownership);

            Showroom.OnShowroomChanged += ClientBridge.BroadcastShowroomToZonePlayers;
            Ownership.OnOwnershipOrListingsChanged += ClientBridge.BroadcastListingsToAllPlayers;
            TestDrive.OnTestStarted += ClientBridge.SendTestStarted;
            TestDrive.OnTestTick += ClientBridge.SendTestTick;
            TestDrive.OnTestEnded += ClientBridge.SendTestEnded;

            Level.onLevelLoaded += OnLevelLoaded;
            U.Events.OnPlayerConnected += OnPlayerConnected;
            U.Events.OnPlayerDisconnected += OnPlayerDisconnected;
            UnturnedPlayerEvents.OnPlayerDeath += OnPlayerDeath;

            VehicleManager.onEnterVehicleRequested += OnEnterVehicleRequested;
            VehicleManager.onExitVehicleRequested += OnExitVehicleRequested;
            VehicleManager.onSwapSeatRequested += OnSwapSeatRequested;
            VehicleManager.OnToggleVehicleLockRequested += OnToggleVehicleLockRequested;
            VehicleManager.onDamageVehicleRequested += OnDamageVehicleRequested;
            VehicleManager.onDamageTireRequested += OnDamageTireRequested;
            VehicleManager.onRepairVehicleRequested += OnRepairVehicleRequested;
            VehicleManager.onSiphonVehicleRequested += OnSiphonVehicleRequested;
            VehicleManager.onVehicleLockpicked += OnVehicleLockpicked;
            VehicleManager.onVehicleCarjacked += OnVehicleCarjacked;

            BarricadeManager.onDeployBarricadeRequested += OnDeployBarricadeRequested;
            StructureManager.onDeployStructureRequested += OnDeployStructureRequested;
            BarricadeManager.onModifySignRequested += OnModifySignRequested;
            BarricadeManager.onDamageBarricadeRequested += OnDamageBarricadeRequested;

            EffectManager.onEffectTextCommitted += ClientBridge.HandleEffectTextCommitted;
            VehicleEventGuard.Install();

            if (Level.isLoaded)
                ScheduleWorldInit(0.2f);

            Rocket.Core.Logging.Logger.Log("[AtelierDealership] Basariyla yuklendi.");
        }

        protected override void Unload()
        {
            if (_worldInitRoutine != null)
            {
                StopCoroutine(_worldInitRoutine);
                _worldInitRoutine = null;
            }

            VehicleEventGuard.Uninstall();
            TestDrive?.EndAllImmediate();
            Showroom?.ClearAllShowroomVehicles(notify: false);
            DataStore?.SaveNow();
            MySqlStorage?.Shutdown();

            Level.onLevelLoaded -= OnLevelLoaded;
            U.Events.OnPlayerConnected -= OnPlayerConnected;
            U.Events.OnPlayerDisconnected -= OnPlayerDisconnected;
            UnturnedPlayerEvents.OnPlayerDeath -= OnPlayerDeath;

            VehicleManager.onEnterVehicleRequested -= OnEnterVehicleRequested;
            VehicleManager.onExitVehicleRequested -= OnExitVehicleRequested;
            VehicleManager.onSwapSeatRequested -= OnSwapSeatRequested;
            VehicleManager.OnToggleVehicleLockRequested -= OnToggleVehicleLockRequested;
            VehicleManager.onDamageVehicleRequested -= OnDamageVehicleRequested;
            VehicleManager.onDamageTireRequested -= OnDamageTireRequested;
            VehicleManager.onRepairVehicleRequested -= OnRepairVehicleRequested;
            VehicleManager.onSiphonVehicleRequested -= OnSiphonVehicleRequested;
            VehicleManager.onVehicleLockpicked -= OnVehicleLockpicked;
            VehicleManager.onVehicleCarjacked -= OnVehicleCarjacked;

            BarricadeManager.onDeployBarricadeRequested -= OnDeployBarricadeRequested;
            StructureManager.onDeployStructureRequested -= OnDeployStructureRequested;
            BarricadeManager.onModifySignRequested -= OnModifySignRequested;
            BarricadeManager.onDamageBarricadeRequested -= OnDamageBarricadeRequested;

            if (ClientBridge != null)
            {
                EffectManager.onEffectTextCommitted -= ClientBridge.HandleEffectTextCommitted;
                if (Showroom != null) Showroom.OnShowroomChanged -= ClientBridge.BroadcastShowroomToZonePlayers;
                if (Ownership != null) Ownership.OnOwnershipOrListingsChanged -= ClientBridge.BroadcastListingsToAllPlayers;
                if (TestDrive != null)
                {
                    TestDrive.OnTestStarted -= ClientBridge.SendTestStarted;
                    TestDrive.OnTestTick -= ClientBridge.SendTestTick;
                    TestDrive.OnTestEnded -= ClientBridge.SendTestEnded;
                }
            }

            Instance = null;
            Rocket.Core.Logging.Logger.Log("[AtelierDealership] Kapatildi.");
        }

        public static bool IsProtectedVehicle(InteractableVehicle vehicle)
        {
            if (vehicle == null || Instance == null) return false;
            return (Instance.Showroom != null && Instance.Showroom.IsShowroomVehicle(vehicle.instanceID))
                || (Instance.TestDrive != null && Instance.TestDrive.IsTestVehicle(vehicle.instanceID));
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            TestDrive?.Tick(now);
            Showroom?.Tick(now);
            ClientBridge?.TickProximity(now);
            Ownership?.TickCleanup(now);
            DataStore?.TickFlush(now);
        }

        private void OnLevelLoaded(int level)
        {
            ScheduleWorldInit(2.0f);
        }

        private void ScheduleWorldInit(float delaySeconds)
        {
            if (_worldInitRoutine != null)
                StopCoroutine(_worldInitRoutine);
            _worldInitRoutine = StartCoroutine(InitializeWorldAfterLoadRoutine(delaySeconds));
        }

        private IEnumerator InitializeWorldAfterLoadRoutine(float delaySeconds)
        {
            if (delaySeconds > 0f)
                yield return new WaitForSeconds(delaySeconds);

            if (!Level.isLoaded)
            {
                _worldInitRoutine = null;
                yield break;
            }

            Ownership.RebuildIndexFromDatabase();
            Showroom.PurgeOrphanedSavedVehicles(Ownership.IsOwnedVehicle);

            yield return null;

            Showroom.RebuildAllShowroomVehicles();
            _worldInitRoutine = null;

            Rocket.Core.Logging.Logger.Log($"[AtelierDealership] Galeri hazir! Vitrin araci sayisi: {Showroom.Runtimes.Count}");
        }

        private void OnPlayerConnected(UnturnedPlayer player)
        {
            TestDrive.HandlePlayerConnected(player);
            Ownership.DeliverPendingPayouts(player);
            ClientBridge.EnsureBridgeForPlayer(player);
        }

        private void OnPlayerDisconnected(UnturnedPlayer player)
        {
            if (player == null) return;
            ulong steamId = player.CSteamID.m_SteamID;

            TestDrive.EndTestDrive(steamId, "Bağlantı kesildi.", immediate: true, isDisconnect: true);
            ClientBridge.HandlePlayerDisconnected(steamId);
        }

        private void OnPlayerDeath(UnturnedPlayer player, EDeathCause cause, ELimb limb, CSteamID murderer)
        {
            if (player == null) return;
            ulong steamId = player.CSteamID.m_SteamID;
            if (TestDrive.IsPlayerTesting(steamId))
                TestDrive.EndTestDrive(steamId, "Test sürüşü sırasında öldüğün için test sonlandırıldı.", immediate: true);
        }

        private void OnEnterVehicleRequested(Player player, InteractableVehicle vehicle, ref bool shouldAllow)
        {
            if (!shouldAllow || vehicle == null || player == null) return;

            if (Showroom.IsShowroomVehicle(vehicle.instanceID))
            {
                shouldAllow = false;
                return;
            }

            if (TestDrive.TryGetTestSessionByVehicle(vehicle.instanceID, out ActiveTestSession session))
            {
                ulong enteringId = player.channel.owner.playerID.steamID.m_SteamID;
                if (enteringId != session.PlayerSteamId)
                    shouldAllow = false;
                return;
            }

            if (Ownership.IsOwnedVehicle(vehicle.instanceID, out OwnedVehicleRecord record))
            {
                Ownership.HandleEnterOwnedVehicle(player, vehicle, record, ref shouldAllow);
            }
        }

        private void OnExitVehicleRequested(Player player, InteractableVehicle vehicle, ref bool shouldAllow, ref Vector3 pendingLocation, ref float pendingYaw)
        {
            if (!shouldAllow || player == null) return;

            ulong steamId = player.channel.owner.playerID.steamID.m_SteamID;
            if (TestDrive.TryGetTestSessionByPlayer(steamId, out ActiveTestSession session))
            {
                shouldAllow = false;
                if (!session.IsEnding && (Time.realtimeSinceStartup - session.StartedAtRealtime) >= 0.8f)
                {
                    TestDrive.EndTestDrive(steamId, "Test sürüşü sonlandırıldı.");
                }
            }
        }

        private void OnSwapSeatRequested(Player player, InteractableVehicle vehicle, ref bool shouldAllow, byte fromSeatIndex, ref byte toSeatIndex)
        {
            if (!shouldAllow || vehicle == null || player == null) return;

            if (Showroom.IsShowroomVehicle(vehicle.instanceID) || TestDrive.IsTestVehicle(vehicle.instanceID))
            {
                shouldAllow = false;
                return;
            }

            if (Ownership.IsOwnedVehicle(vehicle.instanceID, out OwnedVehicleRecord record))
            {
                Ownership.HandleSwapSeatOwnedVehicle(player, vehicle, record, toSeatIndex, ref shouldAllow);
            }
        }

        private void OnToggleVehicleLockRequested(InteractableVehicle vehicle, ref bool shouldAllow)
        {
            if (!shouldAllow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
                shouldAllow = false;
        }

        private void OnDamageVehicleRequested(CSteamID instigatorSteamID, InteractableVehicle vehicle, ref ushort pendingTotalDamage, ref bool canRepair, ref bool shouldAllow, EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
            {
                pendingTotalDamage = 0;
                canRepair = false;
                shouldAllow = false;
            }
        }

        private void OnDamageTireRequested(CSteamID instigatorSteamID, InteractableVehicle vehicle, int tireIndex, ref bool shouldAllow, EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
                shouldAllow = false;
        }

        private void OnRepairVehicleRequested(CSteamID instigatorSteamID, InteractableVehicle vehicle, ref ushort pendingTotalHealing, ref bool shouldAllow)
        {
            if (!shouldAllow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
                shouldAllow = false;
        }

        private void OnSiphonVehicleRequested(InteractableVehicle vehicle, Player instigator, ref bool shouldAllow, ref ushort desiredAmount)
        {
            if (!shouldAllow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
            {
                desiredAmount = 0;
                shouldAllow = false;
            }
        }

        private void OnVehicleLockpicked(InteractableVehicle vehicle, Player instigator, ref bool allow)
        {
            if (!allow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
                allow = false;
        }

        private void OnVehicleCarjacked(InteractableVehicle vehicle, Player instigator, ref bool allow, ref Vector3 force, ref Vector3 torque)
        {
            if (!allow || vehicle == null) return;

            if (IsProtectedVehicle(vehicle))
                allow = false;
        }

        private void OnDeployBarricadeRequested(
            Barricade barricade,
            ItemBarricadeAsset asset,
            Transform hit,
            ref Vector3 point,
            ref float angle_x,
            ref float angle_y,
            ref float angle_z,
            ref ulong owner,
            ref ulong group,
            ref bool shouldAllow)
        {
            if (!shouldAllow) return;

            if (hit != null)
            {
                InteractableVehicle hitVeh = hit.GetComponentInParent<InteractableVehicle>();
                if (hitVeh != null && IsProtectedVehicle(hitVeh))
                {
                    shouldAllow = false;
                    return;
                }
            }

            if (Showroom.IsNearAnyShowroomVehicle(point, 3.5f))
                shouldAllow = false;
        }

        private void OnDeployStructureRequested(
            Structure structure,
            ItemStructureAsset asset,
            ref Vector3 point,
            ref float angle_x,
            ref float angle_y,
            ref float angle_z,
            ref ulong owner,
            ref ulong group,
            ref bool shouldAllow)
        {
            if (!shouldAllow) return;

            if (Showroom.IsNearAnyShowroomVehicle(point, 4.0f))
                shouldAllow = false;
        }

        private void OnModifySignRequested(CSteamID instigator, InteractableSign sign, ref string text, ref bool shouldAllow)
        {
            if (!shouldAllow || sign == null || !Configuration.Instance.LockLicensePlateText) return;

            InteractableVehicle parentVeh = sign.GetComponentInParent<InteractableVehicle>();
            if (parentVeh == null || !Ownership.IsOwnedVehicle(parentVeh.instanceID, out _)) return;

            BarricadeDrop drop = BarricadeManager.FindBarricadeByRootTransform(sign.transform);
            if (drop == null || drop.asset == null || drop.asset.id != Configuration.Instance.LicensePlateItemId) return;

            UnturnedPlayer up = UnturnedPlayer.FromCSteamID(instigator);
            if (up != null && up.IsAdmin) return;

            shouldAllow = false;
            UnturnedChat.Say(instigator, "Tescilli galeri plakası değiştirilemez!", Color.red);
        }

        private void OnDamageBarricadeRequested(CSteamID instigatorSteamID, Transform barricadeTransform, ref ushort pendingTotalDamage, ref bool shouldAllow, EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || barricadeTransform == null || !Configuration.Instance.ProtectLicensePlateBarricade) return;

            InteractableVehicle parentVeh = barricadeTransform.GetComponentInParent<InteractableVehicle>();
            if (parentVeh == null || !Ownership.IsOwnedVehicle(parentVeh.instanceID, out _)) return;

            BarricadeDrop drop = BarricadeManager.FindBarricadeByRootTransform(barricadeTransform);
            if (drop != null && drop.asset != null && drop.asset.id == Configuration.Instance.LicensePlateItemId)
            {
                pendingTotalDamage = 0;
                shouldAllow = false;
            }
        }
    }
}