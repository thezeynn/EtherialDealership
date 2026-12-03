using System.Collections.Generic;
using AtelierDealership.Models;
using AtelierDealership.Services;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using SDG.Unturned;
using UnityEngine;

namespace AtelierDealership.Commands
{
    public class PlateLookupCommand : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "plakasorgu";
        public string Help => "Plakadan araç sahibi ve modelini sorgular.";
        public string Syntax => "<plaka>";
        public List<string> Aliases => new List<string> { "psorgu" };
        public List<string> Permissions => new List<string> { "galeri.plakasorgu" };

        public void Execute(IRocketPlayer caller, string[] args)
        {
            UnturnedPlayer player = (UnturnedPlayer)caller;
            AtelierDealershipPlugin plugin = AtelierDealershipPlugin.Instance;
            if (plugin == null) return;

            if (args.Length == 0)
            {
                UnturnedChat.Say(player, "Kullanım: /plakasorgu <plaka>  (Örn: /plakasorgu 34GAL001)", Color.yellow);
                return;
            }

            string query = string.Join(" ", args);
            if (!plugin.Ownership.TryFindByPlate(query, out OwnedVehicleRecord rec))
            {
                UnturnedChat.Say(player, $"[{query.ToUpperInvariant()}] plakasına ait kayıt bulunamadı.", Color.red);
                return;
            }

            string vName = !string.IsNullOrWhiteSpace(rec.VehicleName) ? rec.VehicleName : $"Araç #{rec.VehicleId}";
            UnturnedChat.Say(player,
                $"Plaka: [{rec.LicensePlate}] | Sahip: {rec.OwnerName} ({rec.OwnerSteamId}) | Model: {vName}",
                Color.cyan);
        }
    }

    public class PlateInspectCommand : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "plakabak";
        public string Help => "Baktığınız aracın plaka ve ruhsat bilgisini gösterir.";
        public string Syntax => "";
        public List<string> Aliases => new List<string> { "pbak" };
        public List<string> Permissions => new List<string> { "galeri.use" };

        public void Execute(IRocketPlayer caller, string[] args)
        {
            UnturnedPlayer player = (UnturnedPlayer)caller;
            AtelierDealershipPlugin plugin = AtelierDealershipPlugin.Instance;
            if (plugin == null || player.Player == null) return;

            InteractableVehicle veh = VehicleReflectionHelper.RaycastAimedVehicle(player.Player, 10f);
            if (veh == null)
            {
                UnturnedChat.Say(player, "Bilgisini görmek için bir araca doğru bakmalısın.", Color.yellow);
                return;
            }

            if (!plugin.Ownership.IsOwnedVehicle(veh.instanceID, out OwnedVehicleRecord rec))
            {
                UnturnedChat.Say(player, "Bu araç galeri tescilli (plakalı) bir araç değil.", Color.yellow);
                return;
            }

            UnturnedChat.Say(player,
                $"Tescilli Araç | Plaka: [{rec.LicensePlate}] | Sahip: {rec.OwnerName} | Model: {rec.VehicleName}",
                Color.cyan);
        }
    }

    public class PlateReissueCommand : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "plakayenile";
        public string Help => "Sahibi olduğunuz araca 9995 ID'li plakayı yeniden basar.";
        public string Syntax => "";
        public List<string> Aliases => new List<string>();
        public List<string> Permissions => new List<string> { "galeri.use" };

        public void Execute(IRocketPlayer caller, string[] args)
        {
            UnturnedPlayer player = (UnturnedPlayer)caller;
            AtelierDealershipPlugin plugin = AtelierDealershipPlugin.Instance;
            if (plugin == null || player.Player == null) return;

            InteractableVehicle veh = player.CurrentVehicle ?? VehicleReflectionHelper.RaycastAimedVehicle(player.Player, 8f);
            if (veh == null)
            {
                UnturnedChat.Say(player, "Plaka yenilemek için aracın içinde olmalı veya araca bakmalısın.", Color.yellow);
                return;
            }

            plugin.Ownership.TryReissuePlate(player, veh, out string msg);
            UnturnedChat.Say(player, msg, Color.green);
        }
    }
}