using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Rocket.Core.Logging;
using SDG.Unturned;

namespace AtelierDealership.Services
{
    public static class VehicleEventGuard
    {
        private static readonly List<KeyValuePair<EventInfo, Delegate>> _hookedEvents = new List<KeyValuePair<EventInfo, Delegate>>();
        private static readonly List<KeyValuePair<FieldInfo, Delegate>> _hookedFields = new List<KeyValuePair<FieldInfo, Delegate>>();

        private static readonly HashSet<string> AlreadyHandledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "onEnterVehicleRequested",
            "onExitVehicleRequested",
            "onSwapSeatRequested",
            "OnToggleVehicleLockRequested",
            "onDamageVehicleRequested",
            "onDamageTireRequested",
            "onRepairVehicleRequested",
            "onSiphonVehicleRequested",
            "onVehicleLockpicked",
            "onVehicleCarjacked"
        };

        private static readonly string[] TargetTypeNames =
        {
            "SDG.Unturned.UseableTire",
            "SDG.Unturned.UseableFuel",
            "SDG.Unturned.UseableVehicleBattery",
            "SDG.Unturned.VehicleManager",
            "SDG.Unturned.InteractableVehicle"
        };

        private static readonly string[] TargetKeywords =
        {
            "Tire", "Wheel", "Battery", "Siphon", "Fuel", "Paint", "Salvage"
        };

        public static void Install()
        {
            Uninstall();

            MethodInfo mIsProtected = typeof(AtelierDealershipPlugin).GetMethod("IsProtectedVehicle", BindingFlags.Public | BindingFlags.Static);
            if (mIsProtected == null) return;

            BindingFlags anyStat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

            for (int t = 0; t < TargetTypeNames.Length; t++)
            {
                Type targetType = FindType(TargetTypeNames[t]);
                if (targetType == null) continue;

                HashSet<string> hookedOnType = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                EventInfo[] events = targetType.GetEvents(anyStat);
                for (int i = 0; i < events.Length; i++)
                {
                    EventInfo ev = events[i];
                    if (AlreadyHandledNames.Contains(ev.Name) || !MatchesKeyword(ev.Name)) continue;

                    Delegate handler = CreateBlockerDelegate(ev.EventHandlerType, ev.Name, mIsProtected);
                    if (handler == null) continue;

                    try
                    {
                        ev.AddEventHandler(null, handler);
                        _hookedEvents.Add(new KeyValuePair<EventInfo, Delegate>(ev, handler));
                        hookedOnType.Add(ev.Name);
                        Logger.Log($"[AtelierDealership] Ek koruma aktif: {targetType.Name}.{ev.Name}");
                    }
                    catch { }
                }

                FieldInfo[] fields = targetType.GetFields(anyStat);
                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo fi = fields[i];
                    if (!typeof(Delegate).IsAssignableFrom(fi.FieldType)) continue;
                    string cleanName = fi.Name.TrimStart('_');
                    if (AlreadyHandledNames.Contains(fi.Name) || hookedOnType.Contains(cleanName) || !MatchesKeyword(fi.Name)) continue;

                    Delegate handler = CreateBlockerDelegate(fi.FieldType, fi.Name, mIsProtected);
                    if (handler == null) continue;

                    try
                    {
                        Delegate existing = fi.GetValue(null) as Delegate;
                        fi.SetValue(null, Delegate.Combine(existing, handler));
                        _hookedFields.Add(new KeyValuePair<FieldInfo, Delegate>(fi, handler));
                        Logger.Log($"[AtelierDealership] Ek koruma aktif: {targetType.Name}.{fi.Name}");
                    }
                    catch { }
                }
            }
        }

        public static void Uninstall()
        {
            for (int i = 0; i < _hookedEvents.Count; i++)
            {
                try { _hookedEvents[i].Key.RemoveEventHandler(null, _hookedEvents[i].Value); } catch { }
            }
            _hookedEvents.Clear();

            for (int i = 0; i < _hookedFields.Count; i++)
            {
                try
                {
                    FieldInfo fi = _hookedFields[i].Key;
                    Delegate existing = fi.GetValue(null) as Delegate;
                    fi.SetValue(null, Delegate.Remove(existing, _hookedFields[i].Value));
                }
                catch { }
            }
            _hookedFields.Clear();
        }

        private static bool MatchesKeyword(string name)
        {
            for (int i = 0; i < TargetKeywords.Length; i++)
            {
                if (name.IndexOf(TargetKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static Delegate CreateBlockerDelegate(Type delegateType, string memberName, MethodInfo mIsProtected)
        {
            if (delegateType == null) return null;
            MethodInfo invoke = delegateType.GetMethod("Invoke");
            if (invoke == null || invoke.ReturnType != typeof(void)) return null;

            ParameterInfo[] parms = invoke.GetParameters();
            if (parms.Length < 2 || parms.Length > 20) return null;

            int vehIdx = -1;
            int boolRefIdx = -1;
            Type[] paramTypes = new Type[parms.Length];
            Type boolRefType = typeof(bool).MakeByRefType();

            for (int i = 0; i < parms.Length; i++)
            {
                paramTypes[i] = parms[i].ParameterType;
                if (vehIdx < 0 && paramTypes[i] == typeof(InteractableVehicle))
                    vehIdx = i;
                else if (boolRefIdx < 0 && paramTypes[i] == boolRefType)
                    boolRefIdx = i;
            }

            if (vehIdx < 0 || boolRefIdx < 0) return null;

            DynamicMethod dm = new DynamicMethod(
                "AtelierGuard_" + memberName,
                typeof(void),
                paramTypes,
                typeof(VehicleEventGuard).Module,
                true);

            ILGenerator il = dm.GetILGenerator();
            Label skip = il.DefineLabel();

            il.Emit(OpCodes.Ldarg_S, (byte)vehIdx);
            il.Emit(OpCodes.Call, mIsProtected);
            il.Emit(OpCodes.Brfalse_S, skip);

            il.Emit(OpCodes.Ldarg_S, (byte)boolRefIdx);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Stind_I1);

            il.MarkLabel(skip);
            il.Emit(OpCodes.Ret);

            return dm.CreateDelegate(delegateType);
        }

        private static Type FindType(string fullName)
        {
            Type t = Type.GetType(fullName);
            if (t != null) return t;
            Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                t = asms[i].GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }
    }
}