// Server adapter for shipyard fittings: keeps each captain's sheet, sells levels at the port the captain is
// docked at (through the logbook), and gives the ship code the multipliers for whoever holds the helm.
using System.Collections.Generic;
using Starfall.Gameplay.Quests;
using Starfall.Net;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Shipyard
{
    public sealed class ShipyardServer : MonoBehaviour
    {
        public static ShipyardServer Instance { get; private set; }
        public readonly Dictionary<string, YardSheet> Sheets = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.ShipyardServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ShipyardServer>();
        }

        public YardSheet Of(string player)
        {
            if (!Sheets.TryGetValue(player, out var s)) Sheets[player] = s = new YardSheet();
            return s;
        }

        static bool Live => Instance && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        /// <summary>Fitting level of whoever holds this ship's helm (0 with nobody at the helm or no gameplay layer).</summary>
        public static int LevelAtHelm(ShipNet ship, Fitting f)
        {
            if (!Live || ship == null || !ship.IsSpawned || ship.Pilot.Value == ShipNet.NoPilot) return 0;
            return Instance.Sheets.TryGetValue(GameplayServer.PlayerId(ship.Pilot.Value), out var s) ? s.Level(f) : 0;
        }

        // ---------- multipliers for the ship code (server only, all 1 when nothing is fitted) ----------
        public static float ArmorFactor(ShipNet ship) { try { return YardRules.ArmorFactor(LevelAtHelm(ship, Fitting.Blindagem)); } catch { return 1f; } }
        public static float DamageMul(ShipNet ship) { try { return YardRules.DamageMul(LevelAtHelm(ship, Fitting.Canhoes)); } catch { return 1f; } }
        public static float ReloadMul(ShipNet ship) { try { return YardRules.ReloadMul(LevelAtHelm(ship, Fitting.Recarga)); } catch { return 1f; } }
        public static float RepairMul(ShipNet ship) { try { return YardRules.RepairMul(LevelAtHelm(ship, Fitting.Remendos)); } catch { return 1f; } }
        public static float RepairDelay(ShipNet ship) { try { return YardRules.RepairDelay(LevelAtHelm(ship, Fitting.Remendos)); } catch { return 10f; } }
        public static float HeatMul(ShipNet ship) { try { return YardRules.HeatMul(LevelAtHelm(ship, Fitting.EscudoTermico)); } catch { return 1f; } }

        /// <summary>Buys the next level of a fitting at the given port. Returns true when bought.</summary>
        public bool Buy(ulong clientId, Fitting f, string portId, Starfall.Gen.Faction controller)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Context == null) return false;
            string player = GameplayServer.PlayerId(clientId);
            var sheet = Of(player);
            int captain = Progression.CaptainServer.Instance ? Progression.CaptainServer.Instance.Of(player).Level : 1;
            qs.Wallet.TryGetValue(player, out int cash);
            var offered = YardRules.Offers(qs.Context.UniverseSeed, portId, controller);
            var why = YardRules.TryBuy(sheet, f, captain, cash, offered, out int price);
            switch (why)
            {
                case YardRules.Refusal.None:
                    qs.Wallet[player] = cash - price;
                    GameplayServer.Notify(player, $"{YardRules.Label(f)} nível {sheet.Level(f)} instalado · -{price} moedas");
                    return true;
                case YardRules.Refusal.Maxed: GameplayServer.Notify(player, "Já está no máximo."); break;
                case YardRules.Refusal.NotSold: GameplayServer.Notify(player, "Este estaleiro não trabalha nisso."); break;
                case YardRules.Refusal.CaptainTooGreen:
                    GameplayServer.Notify(player, $"O mestre do estaleiro só faz isso para capitães de nível {YardRules.CaptainLevelFor(sheet.Level(f) + 1)}."); break;
                case YardRules.Refusal.NoMoney: GameplayServer.Notify(player, $"Faltam {price - cash} moedas."); break;
            }
            return false;
        }
    }
}
