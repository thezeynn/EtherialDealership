using System;
using System.Globalization;
using System.Reflection;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace AtelierDealership.Services
{
    public static class VehicleReflectionHelper
    {
        private static bool _initialized;

        private static MethodInfo _mForcePassenger;
        private static MethodInfo _mForceRemoveTwoArgs;
        private static MethodInfo _mForceRemoveOneArg;
        private static MethodInfo _mSendFuel;
        private static MethodInfo _mSendBattery;
        private static MethodInfo _mSendHealth;
        private static MethodInfo _mSendTireMask;
        private static MethodInfo _mTellTireMask;
        private static MethodInfo _mTellHeadlights;

        private static MethodInfo _mVehServerSetPaint;
        private static MethodInfo _mMgrServerSetPaint;
        private static MethodInfo _mVehTellPaint;

        private static MethodInfo _mDropPlantedBarricade;
        private static MethodInfo _mDropBarricadeLegacy;
        private static MethodInfo _mServerSetSignText;
        private static MethodInfo _mDestroyBarricade;
        private static MethodInfo _mTryGetPlant;

        private static Type _tRigidbody;
        private static PropertyInfo _pIsKinematic;
        private static PropertyInfo _pRbConstraints;
        private static Type _tCollider;
        private static Type _tWheelCollider;
        private static Type _tBoxCollider;
        private static Type _tMeshCollider;
        private static Type _tSphereCollider;
        private static Type _tCapsuleCollider;
        private static PropertyInfo _pColliderBounds;
        private static PropertyInfo _pColliderIsTrigger;
        private static PropertyInfo _pColliderEnabled;
        private static PropertyInfo _pBoxCenter;
        private static PropertyInfo _pBoxSize;
        private static PropertyInfo _pMeshColSharedMesh;
        private static PropertyInfo _pSphereCenter;
        private static PropertyInfo _pSphereRadius;
        private static PropertyInfo _pCapCenter;
        private static PropertyInfo _pCapRadius;
        private static PropertyInfo _pCapHeight;
        private static PropertyInfo _pCapDirection;
        private static PropertyInfo _pMeshFilterSharedMesh;

        private static MethodInfo _mSyncTransforms;
        private static MethodInfo _mRaycastAll;
        private static PropertyInfo _pHitTransform;
        private static PropertyInfo _pHitPoint;
        private static PropertyInfo _pHitCollider;

        private static FieldInfo _fSpeedMax;
        private static PropertyInfo _pSpeedMax;
        private static FieldInfo _fFuelMax;
        private static PropertyInfo _pFuelMax;
        private static FieldInfo _fTrunkX;
        private static PropertyInfo _pTrunkX;
        private static FieldInfo _fTrunkY;
        private static PropertyInfo _pTrunkY;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            BindingFlags pubStat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            BindingFlags anyInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            Type vm = typeof(VehicleManager);
            _mForcePassenger = vm.GetMethod("ServerForcePassengerIntoVehicle", pubStat, null, new[] { typeof(Player), typeof(InteractableVehicle) }, null)
                            ?? vm.GetMethod("serverForcePassengerIntoVehicle", pubStat, null, new[] { typeof(Player), typeof(InteractableVehicle) }, null);

            _mForceRemoveTwoArgs = vm.GetMethod("forceRemovePlayer", pubStat, null, new[] { typeof(InteractableVehicle), typeof(CSteamID) }, null);
            _mForceRemoveOneArg = vm.GetMethod("forceRemovePlayer", pubStat, null, new[] { typeof(CSteamID) }, null);

            _mSendFuel = vm.GetMethod("sendVehicleFuel", pubStat, null, new[] { typeof(InteractableVehicle), typeof(ushort) }, null);
            _mSendBattery = vm.GetMethod("sendVehicleBatteryCharge", pubStat, null, new[] { typeof(InteractableVehicle), typeof(ushort) }, null);
            _mSendHealth = vm.GetMethod("sendVehicleHealth", pubStat, null, new[] { typeof(InteractableVehicle), typeof(ushort) }, null);
            _mSendTireMask = vm.GetMethod("sendVehicleTireAliveMask", pubStat, null, new[] { typeof(InteractableVehicle), typeof(byte) }, null);

            Type iv = typeof(InteractableVehicle);
            _mTellTireMask = iv.GetMethod("tellTireAliveMask", anyInst, null, new[] { typeof(byte) }, null);
            _mTellHeadlights = iv.GetMethod("tellHeadlights", anyInst, null, new[] { typeof(bool) }, null);
            _mVehServerSetPaint = iv.GetMethod("ServerSetPaintColor", anyInst, null, new[] { typeof(Color32) }, null)
                               ?? iv.GetMethod("serverSetPaintColor", anyInst, null, new[] { typeof(Color32) }, null);
            _mMgrServerSetPaint = vm.GetMethod("ServerSetVehiclePaintColor", pubStat, null, new[] { iv, typeof(Color32) }, null);
            _mVehTellPaint = iv.GetMethod("tellPaintColor", anyInst, null, new[] { typeof(Color32) }, null)
                          ?? iv.GetMethod("ReceivePaintColor", anyInst, null, new[] { typeof(Color32) }, null);

            Type bm = typeof(BarricadeManager);
            MethodInfo[] bmMethods = bm.GetMethods(pubStat);
            for (int i = 0; i < bmMethods.Length; i++)
            {
                MethodInfo m = bmMethods[i];
                if (m.Name == "dropPlantedBarricade")
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 6 && p[0].ParameterType == typeof(Transform) && p[1].ParameterType == typeof(Barricade))
                        _mDropPlantedBarricade = m;
                }
                else if (m.Name == "dropBarricade")
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 8 && p[0].ParameterType == typeof(Barricade) && p[1].ParameterType == typeof(Transform))
                        _mDropBarricadeLegacy = m;
                }
                else if (m.Name == "ServerSetSignText")
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 2 && p[0].ParameterType == typeof(InteractableSign) && p[1].ParameterType == typeof(string))
                        _mServerSetSignText = m;
                }
                else if (m.Name == "destroyBarricade")
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 4 && p[0].ParameterType == typeof(BarricadeDrop))
                        _mDestroyBarricade = m;
                }
                else if (m.Name == "tryGetPlant")
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 5 && p[0].ParameterType == typeof(Transform))
                        _mTryGetPlant = m;
                }
            }

            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (_tRigidbody == null) _tRigidbody = asm.GetType("UnityEngine.Rigidbody");
                if (_tCollider == null) _tCollider = asm.GetType("UnityEngine.Collider");
                if (_tWheelCollider == null) _tWheelCollider = asm.GetType("UnityEngine.WheelCollider");
                if (_tBoxCollider == null) _tBoxCollider = asm.GetType("UnityEngine.BoxCollider");
                if (_tMeshCollider == null) _tMeshCollider = asm.GetType("UnityEngine.MeshCollider");
                if (_tSphereCollider == null) _tSphereCollider = asm.GetType("UnityEngine.SphereCollider");
                if (_tCapsuleCollider == null) _tCapsuleCollider = asm.GetType("UnityEngine.CapsuleCollider");

                if (_mRaycastAll == null || _mSyncTransforms == null)
                {
                    Type tp = asm.GetType("UnityEngine.Physics");
                    if (tp != null)
                    {
                        if (_mRaycastAll == null)
                            _mRaycastAll = tp.GetMethod("RaycastAll", new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(int) });
                        if (_mSyncTransforms == null)
                            _mSyncTransforms = tp.GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    }
                }

                if (_pHitTransform == null)
                {
                    Type th = asm.GetType("UnityEngine.RaycastHit");
                    if (th != null)
                    {
                        _pHitTransform = th.GetProperty("transform");
                        _pHitPoint = th.GetProperty("point");
                        _pHitCollider = th.GetProperty("collider");
                    }
                }
            }

            if (_tRigidbody != null)
            {
                _pIsKinematic = _tRigidbody.GetProperty("isKinematic", anyInst);
                _pRbConstraints = _tRigidbody.GetProperty("constraints", anyInst);
            }
            if (_tCollider != null)
            {
                _pColliderBounds = _tCollider.GetProperty("bounds", anyInst);
                _pColliderIsTrigger = _tCollider.GetProperty("isTrigger", anyInst);
                _pColliderEnabled = _tCollider.GetProperty("enabled", anyInst);
            }
            if (_tBoxCollider != null)
            {
                _pBoxCenter = _tBoxCollider.GetProperty("center", anyInst);
                _pBoxSize = _tBoxCollider.GetProperty("size", anyInst);
            }
            if (_tMeshCollider != null)
                _pMeshColSharedMesh = _tMeshCollider.GetProperty("sharedMesh", anyInst);
            if (_tSphereCollider != null)
            {
                _pSphereCenter = _tSphereCollider.GetProperty("center", anyInst);
                _pSphereRadius = _tSphereCollider.GetProperty("radius", anyInst);
            }
            if (_tCapsuleCollider != null)
            {
                _pCapCenter = _tCapsuleCollider.GetProperty("center", anyInst);
                _pCapRadius = _tCapsuleCollider.GetProperty("radius", anyInst);
                _pCapHeight = _tCapsuleCollider.GetProperty("height", anyInst);
                _pCapDirection = _tCapsuleCollider.GetProperty("direction", anyInst);
            }

            _pMeshFilterSharedMesh = typeof(MeshFilter).GetProperty("sharedMesh", anyInst);

            Type va = typeof(VehicleAsset);
            _pSpeedMax = va.GetProperty("speedMax", anyInst) ?? va.GetProperty("TargetForwardVelocity", anyInst);
            _fSpeedMax = va.GetField("speedMax", anyInst) ?? va.GetField("_speedMax", anyInst);
            _pFuelMax = va.GetProperty("fuel", anyInst);
            _fFuelMax = va.GetField("fuel", anyInst) ?? va.GetField("_fuel", anyInst);
            _pTrunkX = va.GetProperty("trunkStorage_X", anyInst);
            _fTrunkX = va.GetField("trunkStorage_X", anyInst);
            _pTrunkY = va.GetProperty("trunkStorage_Y", anyInst);
            _fTrunkY = va.GetField("trunkStorage_Y", anyInst);
        }

        public static bool AttachLicensePlateToVehicle(
            InteractableVehicle vehicle,
            ushort plateItemId,
            string plateText,
            ulong ownerId,
            bool flip180,
            out string failReason)
        {
            return AttachLicensePlatesToVehicle(
                vehicle,
                plateItemId,
                plateText,
                ownerId,
                attachFront: true,
                attachRear: true,
                flip180: flip180,
                out failReason);
        }

        public static bool AttachLicensePlatesToVehicle(
            InteractableVehicle vehicle,
            ushort plateItemId,
            string plateText,
            ulong ownerId,
            bool attachFront,
            bool attachRear,
            bool flip180,
            out string failReason)
        {
            failReason = null;
            if (vehicle == null || plateItemId == 0)
            {
                failReason = "Geçersiz araç veya plaka ID.";
                return false;
            }

            EnsureInitialized();

            ItemBarricadeAsset asset = Assets.find(EAssetType.ITEM, plateItemId) as ItemBarricadeAsset;
            if (asset == null)
            {
                failReason = $"{plateItemId} ID'li plaka modu sunucuda bulunamadı!";
                Rocket.Core.Logging.Logger.LogWarning($"[AtelierDealership] {failReason}");
                return false;
            }

            RemoveExistingPlatesFromVehicle(vehicle, plateItemId);

            // Yeni spawnlanan aracın collider transformlarını PhysX ile hemen senkronize et
            SyncPhysicsTransforms();

            ComputeLocalVehicleBounds(vehicle, out Vector3 localMin, out Vector3 localMax);

            bool anySuccess = false;

            if (attachFront)
            {
                ComputeBumperPlatePlacement(vehicle, localMin, localMax, isFront: true, flip180, out Vector3 fPos, out Quaternion fRot);
                if (SpawnSinglePlate(vehicle, asset, fPos, fRot, plateText, ownerId, out string fErr))
                    anySuccess = true;
                else if (failReason == null)
                    failReason = fErr;
            }

            if (attachRear)
            {
                ComputeBumperPlatePlacement(vehicle, localMin, localMax, isFront: false, flip180, out Vector3 rPos, out Quaternion rRot);
                if (SpawnSinglePlate(vehicle, asset, rPos, rRot, plateText, ownerId, out string rErr))
                    anySuccess = true;
                else if (failReason == null)
                    failReason = rErr;
            }

            return anySuccess;
        }

        private static void SyncPhysicsTransforms()
        {
            try
            {
                if (_mSyncTransforms != null)
                    _mSyncTransforms.Invoke(null, null);
            }
            catch { }
        }

        private static bool SpawnSinglePlate(
            InteractableVehicle vehicle,
            ItemBarricadeAsset asset,
            Vector3 worldPos,
            Quaternion worldRot,
            string plateText,
            ulong ownerId,
            out string failReason)
        {
            failReason = null;
            Barricade barricade = new Barricade(asset);
            Transform spawnedTr = null;

            try
            {
                if (_mDropPlantedBarricade != null)
                {
                    Vector3 localPos = vehicle.transform.InverseTransformPoint(worldPos);
                    Quaternion localRot = Quaternion.Inverse(vehicle.transform.rotation) * worldRot;
                    object res = _mDropPlantedBarricade.Invoke(null, new object[]
                    {
                        vehicle.transform, barricade, localPos, localRot, ownerId, 0UL
                    });
                    spawnedTr = ExtractTransformFromDropResult(res);
                }

                if (spawnedTr == null && _mDropBarricadeLegacy != null)
                {
                    Vector3 euler = worldRot.eulerAngles;
                    object res = _mDropBarricadeLegacy.Invoke(null, new object[]
                    {
                        barricade, vehicle.transform, worldPos,
                        euler.x, euler.y, euler.z, ownerId, 0UL
                    });
                    spawnedTr = ExtractTransformFromDropResult(res);
                }
            }
            catch (Exception ex)
            {
                failReason = "Plaka spawn hatası: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message);
                Rocket.Core.Logging.Logger.LogWarning("[AtelierDealership] " + failReason);
                return false;
            }

            if (spawnedTr == null)
            {
                failReason = "Plaka objesi araca yerleştirilemedi.";
                Rocket.Core.Logging.Logger.LogWarning("[AtelierDealership] " + failReason);
                return false;
            }

            InteractableSign sign = spawnedTr.GetComponentInChildren<InteractableSign>(true);
            if (sign != null && _mServerSetSignText != null)
            {
                try { _mServerSetSignText.Invoke(null, new object[] { sign, plateText ?? "" }); } catch { }
            }

            return true;
        }

        private static Transform ExtractTransformFromDropResult(object res)
        {
            if (res == null) return null;
            if (res is Transform tr) return tr;
            if (res is BarricadeDrop drop) return drop.model;
            return null;
        }

        public static void RemoveExistingPlatesFromVehicle(InteractableVehicle vehicle, ushort plateItemId)
        {
            if (vehicle == null || _mDestroyBarricade == null || _mTryGetPlant == null) return;
            EnsureInitialized();

            try
            {
                InteractableSign[] signs = vehicle.GetComponentsInChildren<InteractableSign>(true);
                for (int i = 0; i < signs.Length; i++)
                {
                    InteractableSign s = signs[i];
                    if (s == null) continue;
                    BarricadeDrop drop = BarricadeManager.FindBarricadeByRootTransform(s.transform);
                    if (drop == null || drop.asset == null || drop.asset.id != plateItemId) continue;

                    object[] args = new object[] { drop.model, (byte)0, (byte)0, (ushort)0, null };
                    bool ok = (bool)_mTryGetPlant.Invoke(null, args);
                    if (ok)
                        _mDestroyBarricade.Invoke(null, new object[] { drop, (byte)args[1], (byte)args[2], (ushort)args[3] });
                }
            }
            catch { }
        }

        private static bool IsValidVehicleBodyCollider(Component col, InteractableVehicle ownerVehicle)
        {
            if (col == null) return false;
            if (_tWheelCollider != null && _tWheelCollider.IsInstanceOfType(col)) return false;

            try
            {
                if (_pColliderEnabled != null && !(bool)_pColliderEnabled.GetValue(col, null)) return false;
                if (_pColliderIsTrigger != null && (bool)_pColliderIsTrigger.GetValue(col, null)) return false;
                if (col.GetComponentInParent<InteractableVehicle>() != ownerVehicle) return false;
                if (col.GetComponentInParent<InteractableSign>() != null) return false;
                if (col.GetComponentInParent<Player>() != null) return false;
                if (BarricadeManager.FindBarricadeByRootTransform(col.transform) != null) return false;
            }
            catch { return false; }

            return true;
        }

        private static void ComputeLocalVehicleBounds(InteractableVehicle vehicle, out Vector3 localMin, out Vector3 localMax)
        {
            localMin = new Vector3(-1.05f, 0.05f, -2.1f);
            localMax = new Vector3(1.05f, 1.75f, 2.1f);
            bool hasAny = false;

            Matrix4x4 worldToVeh = vehicle.transform.worldToLocalMatrix;

            if (_tCollider != null)
            {
                try
                {
                    Component[] cols = vehicle.GetComponentsInChildren(_tCollider, true);
                    for (int i = 0; i < cols.Length; i++)
                    {
                        Component c = cols[i];
                        if (!IsValidVehicleBodyCollider(c, vehicle)) continue;

                        Matrix4x4 childToVeh = worldToVeh * c.transform.localToWorldMatrix;

                        if (_tBoxCollider != null && _tBoxCollider.IsInstanceOfType(c) && _pBoxCenter != null && _pBoxSize != null)
                        {
                            Vector3 center = (Vector3)_pBoxCenter.GetValue(c, null);
                            Vector3 ext = (Vector3)_pBoxSize.GetValue(c, null) * 0.5f;
                            EncapsulateLocalBox(childToVeh, center, ext, ref localMin, ref localMax, ref hasAny);
                        }
                        else if (_tMeshCollider != null && _tMeshCollider.IsInstanceOfType(c) && _pMeshColSharedMesh != null)
                        {
                            Mesh m = _pMeshColSharedMesh.GetValue(c, null) as Mesh;
                            if (m != null)
                            {
                                Bounds mb = m.bounds;
                                EncapsulateLocalBox(childToVeh, mb.center, mb.extents, ref localMin, ref localMax, ref hasAny);
                            }
                        }
                        else if (_tSphereCollider != null && _tSphereCollider.IsInstanceOfType(c) && _pSphereCenter != null && _pSphereRadius != null)
                        {
                            Vector3 center = (Vector3)_pSphereCenter.GetValue(c, null);
                            float rad = Convert.ToSingle(_pSphereRadius.GetValue(c, null));
                            EncapsulateLocalBox(childToVeh, center, new Vector3(rad, rad, rad), ref localMin, ref localMax, ref hasAny);
                        }
                        else if (_tCapsuleCollider != null && _tCapsuleCollider.IsInstanceOfType(c) && _pCapCenter != null && _pCapRadius != null && _pCapHeight != null && _pCapDirection != null)
                        {
                            Vector3 center = (Vector3)_pCapCenter.GetValue(c, null);
                            float rad = Convert.ToSingle(_pCapRadius.GetValue(c, null));
                            float h = Convert.ToSingle(_pCapHeight.GetValue(c, null));
                            int dir = Convert.ToInt32(_pCapDirection.GetValue(c, null));
                            float halfH = Mathf.Max(rad, h * 0.5f);
                            Vector3 ext = dir == 0 ? new Vector3(halfH, rad, rad)
                                        : (dir == 2 ? new Vector3(rad, rad, halfH) : new Vector3(rad, halfH, rad));
                            EncapsulateLocalBox(childToVeh, center, ext, ref localMin, ref localMax, ref hasAny);
                        }
                        else if (_pColliderBounds != null)
                        {
                            Bounds cb = (Bounds)_pColliderBounds.GetValue(c, null);
                            EncapsulateWorldBoundsIntoLocal(worldToVeh, cb, ref localMin, ref localMax, ref hasAny);
                        }
                    }
                }
                catch { }
            }

            if (!hasAny && _pMeshFilterSharedMesh != null)
            {
                try
                {
                    MeshFilter[] filters = vehicle.GetComponentsInChildren<MeshFilter>(true);
                    for (int i = 0; i < filters.Length; i++)
                    {
                        MeshFilter mf = filters[i];
                        if (mf == null) continue;
                        string n = mf.name.ToLowerInvariant();
                        if (n.Contains("wheel") || n.Contains("tire") || n.Contains("light") || n.Contains("steer")) continue;
                        Mesh m = _pMeshFilterSharedMesh.GetValue(mf, null) as Mesh;
                        if (m == null) continue;
                        Matrix4x4 childToVeh = worldToVeh * mf.transform.localToWorldMatrix;
                        EncapsulateLocalBox(childToVeh, m.bounds.center, m.bounds.extents, ref localMin, ref localMax, ref hasAny);
                    }
                }
                catch { }
            }
        }

        private static void EncapsulateLocalBox(Matrix4x4 childToVeh, Vector3 center, Vector3 extents, ref Vector3 localMin, ref Vector3 localMax, ref bool hasAny)
        {
            Vector3 c = childToVeh.MultiplyPoint3x4(center);
            Vector3 ax = childToVeh.MultiplyVector(new Vector3(extents.x, 0f, 0f));
            Vector3 ay = childToVeh.MultiplyVector(new Vector3(0f, extents.y, 0f));
            Vector3 az = childToVeh.MultiplyVector(new Vector3(0f, 0f, extents.z));
            Vector3 ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));

            Vector3 bMin = c - ext;
            Vector3 bMax = c + ext;
            if (!hasAny)
            {
                localMin = bMin;
                localMax = bMax;
                hasAny = true;
            }
            else
            {
                localMin = Vector3.Min(localMin, bMin);
                localMax = Vector3.Max(localMax, bMax);
            }
        }

        private static void EncapsulateWorldBoundsIntoLocal(Matrix4x4 worldToVeh, Bounds wb, ref Vector3 localMin, ref Vector3 localMax, ref bool hasAny)
        {
            EncapsulateLocalBox(worldToVeh, wb.center, wb.extents, ref localMin, ref localMax, ref hasAny);
        }

        private static void ComputeBumperPlatePlacement(
            InteractableVehicle vehicle,
            Vector3 localMin,
            Vector3 localMax,
            bool isFront,
            bool flip180,
            out Vector3 worldPos,
            out Quaternion worldRot)
        {
            Vector3 size = localMax - localMin;
            float cx = (localMin.x + localMax.x) * 0.5f;
            float dirSign = isFront ? 1f : -1f;
            float edgeZ = isFront ? localMax.z : localMin.z;

            float localYaw = isFront
                ? (flip180 ? 180f : 0f)
                : (flip180 ? 0f : 180f);
            worldRot = vehicle.transform.rotation * Quaternion.Euler(-90f, localYaw, 0f);

            float[] yFractions = isFront
                ? new[] { 0.20f, 0.24f, 0.28f, 0.32f, 0.36f, 0.40f, 0.44f }
                : new[] { 0.24f, 0.28f, 0.32f, 0.36f, 0.40f, 0.44f, 0.48f };

            float idealFrac = isFront ? 0.30f : 0.36f;
            float maxCandY = localMin.y + Mathf.Clamp(size.y * (isFront ? 0.44f : 0.48f), 0.46f, 1.15f);
            float startLocalZ = edgeZ + dirSign * 1.45f;
            float rayLen = Mathf.Max(2.6f, size.z * 0.60f + 1.6f);
            Vector3 rayDirWorld = vehicle.transform.TransformDirection(new Vector3(0f, 0f, -dirSign));

            bool foundBest = false;
            float bestScore = float.MaxValue;
            float bestY = 0f;
            float bestZ = edgeZ;

            for (int yi = 0; yi < yFractions.Length; yi++)
            {
                float candY = localMin.y + size.y * yFractions[yi];
                if (candY > maxCandY) continue;

                float yBot = Mathf.Max(localMin.y + 0.05f, candY - 0.11f);
                float yTop = candY + 0.11f;

                if (!ProbeSurfaceZ(vehicle, cx, candY, startLocalZ, rayDirWorld, rayLen, size.z, localMin.z, isFront, out float zMid))
                    continue;

                float zBot = ProbeSurfaceZ(vehicle, cx, yBot, startLocalZ, rayDirWorld, rayLen, size.z, localMin.z, isFront, out float zb) ? zb : zMid;
                float zTop = ProbeSurfaceZ(vehicle, cx, yTop, startLocalZ, rayDirWorld, rayLen, size.z, localMin.z, isFront, out float zt) ? zt : zMid;

                float zOut = isFront ? Mathf.Max(zMid, Mathf.Max(zBot, zTop)) : Mathf.Min(zMid, Mathf.Min(zBot, zTop));
                float zIn  = isFront ? Mathf.Min(zMid, Mathf.Min(zBot, zTop)) : Mathf.Max(zMid, Mathf.Max(zBot, zTop));
                float gap = Mathf.Abs(zOut - zIn);

                float score = gap * 12f + Mathf.Abs(yFractions[yi] - idealFrac);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestY = candY;
                    bestZ = zOut;
                    foundBest = true;
                }
            }

            Vector3 finalLocal = foundBest
                ? new Vector3(cx, bestY, bestZ + dirSign * 0.010f)
                : new Vector3(cx, localMin.y + Mathf.Clamp(size.y * (isFront ? 0.29f : 0.35f), 0.34f, 0.90f), edgeZ + dirSign * 0.010f);

            worldPos = vehicle.transform.TransformPoint(finalLocal);
        }

        private static bool ProbeSurfaceZ(
            InteractableVehicle vehicle,
            float cx,
            float yVal,
            float startLocalZ,
            Vector3 rayDirWorld,
            float rayLen,
            float sizeZ,
            float minZ,
            bool isFront,
            out float hitLocalZ)
        {
            hitLocalZ = 0f;
            if (_mRaycastAll == null || _pHitTransform == null || _pHitPoint == null) return false;

            float[] xOffsets = { 0f, -0.15f, 0.15f };
            for (int xi = 0; xi < xOffsets.Length; xi++)
            {
                try
                {
                    Vector3 worldOrigin = vehicle.transform.TransformPoint(new Vector3(cx + xOffsets[xi], yVal, startLocalZ));
                    Array hits = _mRaycastAll.Invoke(null, new object[] { worldOrigin, rayDirWorld, rayLen, -1 }) as Array;
                    if (hits == null || hits.Length == 0) continue;

                    float closestDistSq = float.MaxValue;
                    Vector3 closestPt = Vector3.zero;
                    bool found = false;

                    for (int h = 0; h < hits.Length; h++)
                    {
                        object hitObj = hits.GetValue(h);
                        Transform tr = _pHitTransform.GetValue(hitObj, null) as Transform;
                        if (tr == null) continue;

                        if (_pHitCollider != null)
                        {
                            Component hitCol = _pHitCollider.GetValue(hitObj, null) as Component;
                            if (!IsValidVehicleBodyCollider(hitCol, vehicle)) continue;
                        }
                        else if (tr.GetComponentInParent<InteractableVehicle>() != vehicle)
                        {
                            continue;
                        }

                        Vector3 pt = (Vector3)_pHitPoint.GetValue(hitObj, null);
                        float dSq = (pt - worldOrigin).sqrMagnitude;
                        if (dSq < closestDistSq)
                        {
                            closestDistSq = dSq;
                            closestPt = pt;
                            found = true;
                        }
                    }

                    if (!found) continue;

                    float lz = vehicle.transform.InverseTransformPoint(closestPt).z;
                    if (isFront && lz < minZ + sizeZ * 0.52f) continue;
                    if (!isFront && lz > minZ + sizeZ * 0.48f) continue;

                    hitLocalZ = lz;
                    return true;
                }
                catch { }
            }
            return false;
        }

        public static InteractableVehicle RaycastAimedVehicle(Player player, float maxDist)
        {
            if (player == null || player.look == null || player.look.aim == null) return null;
            EnsureInitialized();
            if (_mRaycastAll == null || _pHitTransform == null) return null;

            try
            {
                Transform aim = player.look.aim;
                Array hits = _mRaycastAll.Invoke(null, new object[] { aim.position, aim.forward, maxDist, RayMasks.VEHICLE }) as Array;
                if (hits == null || hits.Length == 0) return null;

                for (int i = 0; i < hits.Length; i++)
                {
                    Transform tr = _pHitTransform.GetValue(hits.GetValue(i), null) as Transform;
                    if (tr == null) continue;
                    InteractableVehicle veh = tr.GetComponentInParent<InteractableVehicle>();
                    if (veh != null && !veh.isDead && !veh.isExploded)
                        return veh;
                }
            }
            catch { }
            return null;
        }

        public static bool TryParseHexColor(string hex, out Color32 color)
        {
            color = new Color32(255, 255, 255, 255);
            if (string.IsNullOrWhiteSpace(hex) || hex == "-") return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;

            if (byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                color = new Color32(r, g, b, 255);
                return true;
            }
            return false;
        }

        public static void ApplyPaintColor(InteractableVehicle vehicle, Color32 color)
        {
            if (vehicle == null) return;
            EnsureInitialized();
            try
            {
                if (_mVehServerSetPaint != null) { _mVehServerSetPaint.Invoke(vehicle, new object[] { color }); return; }
                if (_mMgrServerSetPaint != null) { _mMgrServerSetPaint.Invoke(null, new object[] { vehicle, color }); return; }
                if (_mVehTellPaint != null) { _mVehTellPaint.Invoke(vehicle, new object[] { color }); }
            }
            catch { }
        }

        public static VehicleAsset ResolveVehicleAsset(ushort id, out string friendlyName)
        {
            friendlyName = null;
            Asset raw = Assets.find(EAssetType.VEHICLE, id);
            if (raw == null) return null;

            if (raw is VehicleAsset direct)
            {
                friendlyName = direct.vehicleName;
                return direct;
            }

            friendlyName = raw.FriendlyName;
            try
            {
                Type t = raw.GetType();
                BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                PropertyInfo pTarget = t.GetProperty("TargetVehicle", f);
                FieldInfo fTarget = t.GetField("TargetVehicle", f);
                object targetRef = pTarget != null ? pTarget.GetValue(raw, null) : fTarget?.GetValue(raw);

                if (targetRef != null)
                {
                    Type refType = targetRef.GetType();
                    MethodInfo mFind = refType.GetMethod("Find", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    if (mFind != null)
                    {
                        VehicleAsset resolved = mFind.Invoke(targetRef, null) as VehicleAsset;
                        if (resolved != null)
                        {
                            if (string.IsNullOrWhiteSpace(friendlyName)) friendlyName = resolved.vehicleName;
                            return resolved;
                        }
                    }

                    PropertyInfo pGuid = refType.GetProperty("GUID", BindingFlags.Public | BindingFlags.Instance);
                    FieldInfo fGuid = refType.GetField("GUID", BindingFlags.Public | BindingFlags.Instance);
                    object guidObj = pGuid != null ? pGuid.GetValue(targetRef, null) : fGuid?.GetValue(targetRef);
                    if (guidObj is Guid g && g != Guid.Empty)
                    {
                        VehicleAsset byGuid = Assets.find(g) as VehicleAsset;
                        if (byGuid != null)
                        {
                            if (string.IsNullOrWhiteSpace(friendlyName)) friendlyName = byGuid.vehicleName;
                            return byGuid;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool ForcePassengerIntoVehicle(Player player, InteractableVehicle vehicle)
        {
            if (player == null || vehicle == null) return false;
            EnsureInitialized();
            try { if (_mForcePassenger != null) return (bool)_mForcePassenger.Invoke(null, new object[] { player, vehicle }); } catch { }
            return false;
        }

        public static void ForceRemovePlayer(InteractableVehicle vehicle, CSteamID steamId)
        {
            EnsureInitialized();
            try
            {
                if (_mForceRemoveTwoArgs != null && vehicle != null) { _mForceRemoveTwoArgs.Invoke(null, new object[] { vehicle, steamId }); return; }
                if (_mForceRemoveOneArg != null) { _mForceRemoveOneArg.Invoke(null, new object[] { steamId }); }
            }
            catch { }
        }

        public static void FillVehicleStats(InteractableVehicle vehicle)
        {
            if (vehicle == null || vehicle.asset == null) return;
            EnsureInitialized();
            try
            {
                ushort maxFuel = ReadUShort(vehicle.asset, _pFuelMax, _fFuelMax, 1000);
                if (_mSendFuel != null) _mSendFuel.Invoke(null, new object[] { vehicle, maxFuel });
                if (_mSendBattery != null) _mSendBattery.Invoke(null, new object[] { vehicle, (ushort)10000 });
                if (_mSendHealth != null) _mSendHealth.Invoke(null, new object[] { vehicle, vehicle.asset.health });
                RestoreAllTires(vehicle);
            }
            catch { }
        }

        public static void RestoreAllTires(InteractableVehicle vehicle)
        {
            if (vehicle == null) return;
            EnsureInitialized();
            try
            {
                if (_mSendTireMask != null) { _mSendTireMask.Invoke(null, new object[] { vehicle, byte.MaxValue }); return; }
                if (_mTellTireMask != null) { _mTellTireMask.Invoke(vehicle, new object[] { byte.MaxValue }); }
            }
            catch { }
        }

        public static void SetHeadlights(InteractableVehicle vehicle, bool on)
        {
            if (vehicle == null) return;
            EnsureInitialized();
            try { if (_mTellHeadlights != null) _mTellHeadlights.Invoke(vehicle, new object[] { on }); } catch { }
        }

        public static void SetVehicleKinematic(InteractableVehicle vehicle, bool freeze)
        {
            if (vehicle == null || _tRigidbody == null) return;
            EnsureInitialized();
            try
            {
                Component rb = vehicle.GetComponent(_tRigidbody);
                if (rb == null) return;

                if (_pRbConstraints != null)
                {
                    if (_pIsKinematic != null && (bool)_pIsKinematic.GetValue(rb, null))
                        _pIsKinematic.SetValue(rb, false, null);

                    int val = freeze ? 126 : 0; // FreezeAll (126) / None (0)
                    _pRbConstraints.SetValue(rb, Enum.ToObject(_pRbConstraints.PropertyType, val), null);
                }
                else if (_pIsKinematic != null)
                {
                    _pIsKinematic.SetValue(rb, freeze, null);
                }
            }
            catch { }
        }

        public static void GetVehicleMetrics(VehicleAsset asset, out float maxSpeedKmh, out ushort fuelMax, out byte trunkCols, out byte trunkRows)
        {
            EnsureInitialized();
            maxSpeedKmh = 0f; fuelMax = 0; trunkCols = 0; trunkRows = 0;
            if (asset == null) return;

            float rawSpeed = ReadFloat(asset, _pSpeedMax, _fSpeedMax, 0f);
            maxSpeedKmh = Mathf.Round(Mathf.Abs(rawSpeed) * 3.6f);
            fuelMax = ReadUShort(asset, _pFuelMax, _fFuelMax, 0);
            trunkCols = ReadByte(asset, _pTrunkX, _fTrunkX, 0);
            trunkRows = ReadByte(asset, _pTrunkY, _fTrunkY, 0);
        }

        public static void NudgePlayersAwayFromSpawn(Vector3 pos, float checkRadius)
        {
            if (Provider.clients == null) return;
            float rSq = checkRadius * checkRadius;
            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (sp == null || sp.player == null) continue;
                if (sp.player.movement != null && sp.player.movement.getVehicle() != null) continue;
                Vector3 pPos = sp.player.transform.position;
                if ((pPos - pos).sqrMagnitude <= rSq)
                    sp.player.teleportToLocationUnsafe(pos + Vector3.up * 2.5f, sp.player.look != null ? sp.player.look.yaw : 0f);
            }
        }

        public static bool IsSpawnPointClear(Vector3 pos, float vehicleRadius, float playerRadius = 1.8f, ulong ignorePlayerSteamId = 0)
        {
            float vrSq = vehicleRadius * vehicleRadius;
            if (VehicleManager.vehicles != null)
            {
                for (int i = 0; i < VehicleManager.vehicles.Count; i++)
                {
                    InteractableVehicle v = VehicleManager.vehicles[i];
                    if (v == null || v.isExploded || v.isDead) continue;
                    if ((v.transform.position - pos).sqrMagnitude <= vrSq) return false;
                }
            }

            if (playerRadius > 0f && Provider.clients != null)
            {
                float prSq = playerRadius * playerRadius;
                for (int i = 0; i < Provider.clients.Count; i++)
                {
                    SteamPlayer sp = Provider.clients[i];
                    if (sp == null || sp.player == null) continue;
                    if (ignorePlayerSteamId != 0 && sp.playerID.steamID.m_SteamID == ignorePlayerSteamId) continue;
                    if ((sp.player.transform.position - pos).sqrMagnitude <= prSq) return false;
                }
            }
            return true;
        }

        private static float ReadFloat(object obj, PropertyInfo p, FieldInfo f, float def)
        {
            try
            {
                if (p != null) return Convert.ToSingle(p.GetValue(obj, null));
                if (f != null) return Convert.ToSingle(f.GetValue(obj));
            }
            catch { }
            return def;
        }

        private static ushort ReadUShort(object obj, PropertyInfo p, FieldInfo f, ushort def)
        {
            try
            {
                if (p != null) return Convert.ToUInt16(p.GetValue(obj, null));
                if (f != null) return Convert.ToUInt16(f.GetValue(obj));
            }
            catch { }
            return def;
        }

        private static PropertyInfo _pIsNighttime;
        private static PropertyInfo _pIsDaytime;
        private static bool _lightingResolved;

        public static bool IsNighttime()
        {
            if (!_lightingResolved)
            {
                _lightingResolved = true;
                BindingFlags stat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                Type tLm = typeof(LightingManager);
                _pIsNighttime = tLm.GetProperty("isNighttime", stat);
                _pIsDaytime = tLm.GetProperty("isDaytime", stat);
            }
            try
            {
                if (_pIsNighttime != null) return (bool)_pIsNighttime.GetValue(null, null);
                if (_pIsDaytime != null) return !(bool)_pIsDaytime.GetValue(null, null);
            }
            catch { }
            return false;
        }

        private static byte ReadByte(object obj, PropertyInfo p, FieldInfo f, byte def)
        {
            try
            {
                if (p != null) return Convert.ToByte(p.GetValue(obj, null));
                if (f != null) return Convert.ToByte(f.GetValue(obj));
            }
            catch { }
            return def;
        }
    }
}