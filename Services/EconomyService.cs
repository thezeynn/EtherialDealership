using System;
using System.Reflection;
using AtelierDealership.Config;
using Rocket.Core.Logging;
using Rocket.Unturned.Player;
using Steamworks;

namespace AtelierDealership.Services
{
    public class EconomyService
    {
        private readonly DealershipConfig _config;
        private bool _uconomyResolved;
        private object _uconomyDb;
        private MethodInfo _mGetBalance;
        private MethodInfo _mIncreaseBalance;

        public EconomyService(DealershipConfig config)
        {
            _config = config;
        }

        public decimal GetBalance(UnturnedPlayer player)
        {
            if (player == null) return 0m;

            if (IsExperienceMode())
                return player.Experience;

            if (EnsureUconomy())
            {
                try
                {
                    object res = _mGetBalance.Invoke(_uconomyDb, new object[] { player.CSteamID.ToString() });
                    return Convert.ToDecimal(res);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("[AtelierDealership] Uconomy GetBalance hatasi: " + ex.Message);
                }
            }

            return player.Experience;
        }

        public bool TryWithdraw(UnturnedPlayer player, decimal amount)
        {
            if (player == null || amount < 0m) return false;
            if (amount == 0m) return true;

            if (IsExperienceMode())
            {
                uint cost = (uint)Math.Ceiling(amount);
                if (player.Experience < cost) return false;
                player.Experience -= cost;
                return true;
            }

            if (EnsureUconomy())
            {
                try
                {
                    decimal cur = GetBalance(player);
                    if (cur < amount) return false;
                    _mIncreaseBalance.Invoke(_uconomyDb, new object[] { player.CSteamID.ToString(), -amount });
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("[AtelierDealership] Uconomy TryWithdraw hatasi: " + ex.Message);
                    return false;
                }
            }

            uint fallbackCost = (uint)Math.Ceiling(amount);
            if (player.Experience < fallbackCost) return false;
            player.Experience -= fallbackCost;
            return true;
        }

        public bool TryDeposit(ulong steamId, decimal amount)
        {
            if (amount <= 0m) return true;

            if (!IsExperienceMode() && EnsureUconomy())
            {
                try
                {
                    _mIncreaseBalance.Invoke(_uconomyDb, new object[] { steamId.ToString(), amount });
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("[AtelierDealership] Uconomy TryDeposit hatasi: " + ex.Message);
                    return false;
                }
            }

            try
            {
                UnturnedPlayer online = UnturnedPlayer.FromCSteamID(new CSteamID(steamId));
                if (online != null && online.Player != null)
                {
                    online.Experience += (uint)Math.Floor(amount);
                    return true;
                }
            }
            catch { }

            return false;
        }

        private bool IsExperienceMode()
        {
            return string.Equals(_config.EconomyMode, "Experience", StringComparison.OrdinalIgnoreCase);
        }

        private bool EnsureUconomy()
        {
            if (_uconomyResolved)
                return _uconomyDb != null && _mGetBalance != null && _mIncreaseBalance != null;

            _uconomyResolved = true;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type uType = asm.GetType("fr34kyn01535.Uconomy.Uconomy");
                    if (uType == null) continue;

                    PropertyInfo pInst = uType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                    FieldInfo fInst = uType.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
                    object inst = pInst != null ? pInst.GetValue(null, null) : fInst?.GetValue(null);
                    if (inst == null) continue;

                    PropertyInfo pDb = uType.GetProperty("Database", BindingFlags.Public | BindingFlags.Instance);
                    FieldInfo fDb = uType.GetField("Database", BindingFlags.Public | BindingFlags.Instance);
                    _uconomyDb = pDb != null ? pDb.GetValue(inst, null) : fDb?.GetValue(inst);
                    if (_uconomyDb == null) continue;

                    Type dbType = _uconomyDb.GetType();
                    _mGetBalance = dbType.GetMethod("GetBalance", new[] { typeof(string) });
                    _mIncreaseBalance = dbType.GetMethod("IncreaseBalance", new[] { typeof(string), typeof(decimal) });
                    return _mGetBalance != null && _mIncreaseBalance != null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[AtelierDealership] Uconomy baglantisi kurulamadi, Experience moduna dusuluyor: " + ex.Message);
            }

            return false;
        }
    }
}