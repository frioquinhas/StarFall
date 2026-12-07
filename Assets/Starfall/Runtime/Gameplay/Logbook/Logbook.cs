// The captain's logbook (key L): missions in progress, the job board, encounter choices, the crew and the
// sailors for hire, and tavern rumours. The server builds a small text view for each player and sends it with
// NGO named messages, so no NetworkObject or prefab is needed; the client draws it with IMGUI.
using System.Collections.Generic;
using System.Text;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Encounters;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Speech;
using Starfall.Gameplay.Trade;
using Starfall.Net;
using Starfall.World;
using Starfall.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Screens
{
    public sealed class Logbook : MonoBehaviour
    {
        public static Logbook Instance { get; private set; }
        const string ReqMsg = "sf.logbook.req", ViewMsg = "sf.logbook.view", GrantMsg = "sf.logbook.grant";
        public const KeyCode Key = KeyCode.L;

        // ---------- client state ----------
        bool open;
        int tab;
        Vector2 scroll;
        readonly List<string[]> rows = new();
        string status = "";
        float lastRefresh, lastSync;
        readonly Dictionary<string, int> synced = new();   // server: wallet value the client is known to hold
        bool rewardsHooked;
        float lastServerTick;
        static readonly string[] Tabs = { "Missões", "Quadro", "Encontro", "Tripulação", "Capitão", "Mercado", "Estaleiro", "Rumores" };
        readonly Dictionary<string, string> portOf = new();   // server: player -> market location id they are docked at
        GUIStyle title, body, small, button, box;
        CustomMessagingManager registeredOn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.Logbook");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<Logbook>();
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening && !nm.IsConnectedClient) { if (open) Show(false); registeredOn = null; return; }
            Register(nm);
            if (nm.IsServer) ServerTick(nm);
            if (!nm.IsClient) return;
            var inv = Starfall.Explore.ExplorerNet.Local != null ? Starfall.Explore.ExplorerNet.Local.Inv : null;
            if (inv != null && Time.unscaledTime - lastSync > 5f) { lastSync = Time.unscaledTime; Send("sync\u001f" + inv.Credits); }
            bool toggle = Input.GetKeyDown(Key) && (open || !GameInput.Blocked);
            if (toggle) Show(!open);
            else if (open && Input.GetKeyDown(KeyCode.Escape)) Show(false);
            if (open && Time.unscaledTime - lastRefresh > 2f) Send("view");
        }

        void Register(NetworkManager nm)
        {
            if (nm.CustomMessagingManager == null || registeredOn == nm.CustomMessagingManager) return;
            registeredOn = nm.CustomMessagingManager;
            if (nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(ReqMsg, (sender, reader) => { reader.ReadValueSafe(out string cmd); ServerHandle(sender, cmd); });
            if (nm.IsClient)
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(ViewMsg, (sender, reader) => { reader.ReadValueSafe(out string v); ClientApply(v); });
                nm.CustomMessagingManager.RegisterNamedMessageHandler(GrantMsg, (sender, reader) => { reader.ReadValueSafe(out string g); ClientGrant(g); });
            }
        }

        void Show(bool on)
        {
            open = on;
            StarfallGame.OverlayOpen = on;
            Cursor.lockState = on ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = on;
            if (on) { if (EncounterWaiting()) tab = 2; Send("view"); }
        }

        bool EncounterWaiting() => status.Contains("encontro");

        void Send(string cmd)
        {
            lastRefresh = Time.unscaledTime;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (nm.IsServer) { ServerHandle(nm.LocalClientId, cmd); return; }
            using var w = new FastBufferWriter(256, Allocator.Temp, 4096);
            w.WriteValueSafe(cmd);
            nm.CustomMessagingManager.SendNamedMessage(ReqMsg, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
        }

        void ClientApply(string view)
        {
            rows.Clear();
            foreach (var line in view.Split('\n'))
            {
                if (line.Length == 0) continue;
                var parts = line.Split('\u001f');
                if (parts[0] == "S") status = parts.Length > 1 ? parts[1] : "";
                else rows.Add(parts);
            }
        }

        // ---------- server ----------

        void ServerHandle(ulong sender, string cmd)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || string.IsNullOrEmpty(cmd)) return;
            var a = cmd.Split('\u001f');
            switch (a[0])
            {
                case "sync" when a.Length > 1:
                    if (int.TryParse(a[1], out int credits))
                    {
                        string p = GameplayServer.PlayerId(sender);
                        // keep server-side changes not yet pushed to the client (a reward this very second)
                        qs.Wallet.TryGetValue(p, out int w); synced.TryGetValue(p, out int known);
                        qs.Wallet[p] = credits + (w - known); synced[p] = credits;
                    }
                    return;   // no view needed
                case "accept" when a.Length > 1:
                    if (a[1].StartsWith(Wars.WarRules.Prefix)) { if (Wars.WarServer.Instance) Wars.WarServer.Instance.Accept(sender, a[1]); }
                    else qs.Accept(sender, a[1]);
                    break;
                case "choose" when a.Length > 2:
                    if (EncounterServer.Instance && EncounterServer.Instance.PendingFor(GameplayServer.PlayerId(sender))?.Id == a[1]) EncounterServer.Instance.Choose(sender, a[2]);
                    else qs.Choose(sender, a[1], a[2]);
                    break;
                case "hire" when a.Length > 1: if (CrewServer.Instance) CrewServer.Instance.Hire(sender, a[1]); break;
                case "dismiss" when a.Length > 1: if (CrewServer.Instance) CrewServer.Instance.Dismiss(sender, a[1]); break;
                case "buy" when a.Length > 2: Buy(sender, a[1], a[2]); break;
                case "sold" when a.Length > 2: Sold(sender, a[1], a[2]); break;
                case "talent" when a.Length > 1:
                    if (Progression.CaptainServer.Instance && int.TryParse(a[1], out int t) && t >= 0 && t < Progression.CaptainRules.TalentCount)
                        Progression.CaptainServer.Instance.Spend(sender, (Progression.Talent)t);
                    break;
                case "fit" when a.Length > 1: Fit(sender, a[1]); break;
                case "map" when a.Length > 1: BuyMap(sender, a[1]); break;
                case "hideout": BuildHideout(sender); break;
            }
            Reply(sender, BuildView(sender));
        }

        // ---------- money and items flow into the exploration inventory (the client owns it) ----------

        void ServerTick(NetworkManager nm)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            if (!rewardsHooked)
            {
                rewardsHooked = true;
                qs.Book.Rewarded += (player, q, e) => { if (e.Kind == EffectKind.Item && e.Key != null) Grant(player, "item\u001f" + e.Key); };
            }
            if (Time.unscaledTime - lastServerTick < 1f) return;
            lastServerTick = Time.unscaledTime;
            TrackPorts(qs);
            foreach (var (player, cash) in qs.Wallet)
            {
                synced.TryGetValue(player, out int known);
                if (cash == known) continue;
                synced[player] = cash;
                Grant(player, "credits\u001f" + (cash - known));
            }
        }

        /// <summary>Gives a reward item (by reward id) to a connected player's inventory.</summary>
        internal static void GrantItem(string player, string rewardId) { if (Instance) Instance.Grant(player, "item\u001f" + rewardId); }

        static int Epoch() => (int)(NetworkManager.Singleton.ServerTime.Time / ReputationBook.SecondsPerGameDay);

        void TrackPorts(QuestServer qs)
        {
            var u = Universe.Instance;
            if (!u) return;
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                float surf = float.MaxValue;
                var b = u.Nearest(pirate.transform.position, out surf);
                string found = null;
                if (b != null && b.Planet != null && surf < b.Radius * (QuestServer.ArrivalFactor - 1f))
                    foreach (var id in qs.LocationsAt(b.Planet.Index))
                    {
                        var l = qs.Context.Find(id);
                        if (l != null && (l.Kind == LocationKind.FloatingPort || l.Kind == LocationKind.Station)) { found = id; break; }
                    }
                if (found == null) portOf.Remove(player);
                else if (!portOf.TryGetValue(player, out var was) || was != found)
                {
                    portOf[player] = found;
                    GameplayServer.Notify(player, $"Mercado de {qs.Context.Find(found)?.Name} aberto · L");
                }
            }
        }

        bool PriceAt(string player, string itemText, out Price price, out int item)
        {
            price = default; item = 0;
            var qs = QuestServer.Instance;
            if (!portOf.TryGetValue(player, out var market) || !int.TryParse(itemText, out item)) return false;
            var loc = qs.Context.Find(market);
            if (loc == null) return false;
            price = Market.PriceOf(qs.Context.UniverseSeed, market, loc.Controller, (ushort)item, Epoch());
            price = WithPerk(player, loc.Controller, price);
            return price.Buy > 0;
        }

        /// <summary>Faction rank perk: cheaper buys and dearer sales in that faction's markets.</summary>
        static Price WithPerk(string player, Starfall.Gen.Faction controller, Price p)
        {
            int rank = Ranks.RankServer.Instance ? Ranks.RankServer.Instance.RankOf(player, controller) : 0;
            if (rank <= 0 || p.Buy <= 0) return p;
            float k = Ranks.RankRules.MarketPerk(rank) * 0.5f;   // half on buying, half on selling: never a free loop
            int buy = Mathf.Max(1, Mathf.RoundToInt(p.Buy * (1 - k)));
            int sell = Mathf.Min(buy - 1, Mathf.RoundToInt(p.Sell * (1 + k)));
            return new Price(p.Item, buy, Mathf.Max(0, sell));
        }

        void Buy(ulong sender, string itemText, string countText)
        {
            string player = GameplayServer.PlayerId(sender);
            if (!PriceAt(player, itemText, out var price, out int item) || !int.TryParse(countText, out int n) || n <= 0 || n > 99) return;
            var qs = QuestServer.Instance;
            qs.Wallet.TryGetValue(player, out int cash);
            int cost = price.Buy * n;
            if (cost > cash) { GameplayServer.Notify(player, $"Faltam {cost - cash} dobrões."); return; }
            qs.Wallet[player] = cash - cost;
            Grant(player, $"stack\u001f{item}\u001f{n}");
        }

        void Fit(ulong sender, string fittingText)
        {
            var yard = Shipyard.ShipyardServer.Instance;
            string player = GameplayServer.PlayerId(sender);
            if (!yard || !int.TryParse(fittingText, out int f) || f < 0 || f >= Shipyard.YardRules.FittingCount) return;
            if (!portOf.TryGetValue(player, out var port)) { GameplayServer.Notify(player, "Só num porto ou estação."); return; }
            var loc = QuestServer.Instance.Context.Find(port);
            if (loc != null) yard.Buy(sender, (Shipyard.Fitting)f, port, loc.Controller);
        }

        void BuildHideout(ulong sender)
        {
            var hs = Hideouts.HideoutServer.Instance;
            string player = GameplayServer.PlayerId(sender);
            if (!hs) return;
            if (!portOf.TryGetValue(player, out var port)) { GameplayServer.Notify(player, "Só num porto ou estação."); return; }
            var loc = QuestServer.Instance.Context.Find(port);
            if (loc != null) hs.Build(sender, port, loc.Controller);
        }

        void BuyMap(ulong sender, string gradeText)
        {
            var maps = Treasure.MapServer.Instance;
            string player = GameplayServer.PlayerId(sender);
            if (!maps || !int.TryParse(gradeText, out int g) || g < 0 || g > 2) return;
            if (!portOf.TryGetValue(player, out var port)) return;
            var loc = QuestServer.Instance.Context.Find(port);
            if (loc != null) maps.Buy(sender, (Treasure.MapGrade)g, loc.Controller);
        }

        void Sold(ulong sender, string itemText, string countText)
        {
            string player = GameplayServer.PlayerId(sender);
            if (!PriceAt(player, itemText, out var price, out _) || !int.TryParse(countText, out int n) || n <= 0 || n > 999) return;
            var qs = QuestServer.Instance;
            qs.Wallet.TryGetValue(player, out int cash);
            qs.Wallet[player] = cash + price.Sell * n;
        }

        void Grant(string player, string what)
        {
            var nm = NetworkManager.Singleton;
            foreach (var id in nm.ConnectedClientsIds)
            {
                if (GameplayServer.PlayerId(id) != player) continue;
                if (id == nm.LocalClientId && nm.IsClient) { ClientGrant(what); return; }
                using var w = new FastBufferWriter(256, Allocator.Temp, 4096);
                w.WriteValueSafe(what);
                nm.CustomMessagingManager.SendNamedMessage(GrantMsg, id, w, NetworkDelivery.ReliableSequenced);
                return;
            }
        }

        void ClientGrant(string what)
        {
            var en = Starfall.Explore.ExplorerNet.Local;
            if (en == null || en.Inv == null) return;
            var a = what.Split('\u001f');
            if (a.Length < 2) return;
            if (a[0] == "credits" && int.TryParse(a[1], out int d))
            {
                en.Inv.Credits = Mathf.Max(0, en.Inv.Credits + d);
                en.Inv.Touch();
            }
            else if (a[0] == "stack" && a.Length > 2 && ushort.TryParse(a[1], out ushort sid) && int.TryParse(a[2], out int sn))
            {
                int got = en.Inv.Add(new Starfall.Explore.ItemStack(sid, sn));
                if (got < sn) Starfall.UI.Hud.Toast("Sem espaço no inventário para tudo.");
            }
            else if (a[0] == "item")
            {
                foreach (var st in Rewards.Resolve(a[1]))
                {
                    int got = en.Inv.Add(st);
                    Starfall.UI.Hud.Toast(got > 0 ? $"Recebeste {st.Name}" + (got > 1 ? $" ×{got}" : "") : $"Inventário cheio: {st.Name} perdeu-se.");
                }
            }
        }

        static void Line(StringBuilder sb, params string[] cols)
        {
            for (int i = 0; i < cols.Length; i++)
            {
                if (i > 0) sb.Append('\u001f');
                sb.Append((cols[i] ?? "").Replace('\n', ' ').Replace('\u001f', ' '));
            }
            sb.Append('\n');
        }

        string BuildView(ulong clientId)
        {
            var qs = QuestServer.Instance;
            string player = GameplayServer.PlayerId(clientId);
            var j = qs.Book.Journal(player);
            var sb = new StringBuilder(2048);
            qs.Wallet.TryGetValue(player, out int cash);
            var roster = CrewServer.Instance ? CrewServer.Instance.Of(player) : null;
            var enc = EncounterServer.Instance ? EncounterServer.Instance.PendingFor(player) : null;
            float fame = qs.SideContextFor(player).Fame;
            Line(sb, "S", $"{cash} moedas · fama {fame:0} · tripulação {(roster?.Members.Count ?? 0)} (moral {(roster?.Morale ?? 50):0})" + (enc != null ? " · encontro à espera!" : ""));

            foreach (var q in j.Active)
            {
                if (enc != null && q.Id == enc.Id) continue;
                var step = q.Current;
                string next = step == null ? "Escolhe como acabar" : string.Join(" ou ", step.Options.ConvertAll(o => o.Text));
                string choices = step == null || (step.Options.Exists(o => o.Kind == ObjectiveKind.Choose)) ? Choices(q) : "";
                Line(sb, "A", q.Id, (q.Story ? "★ " : "") + q.Title, next, choices);
            }
            foreach (var q in qs.Board(clientId))
                if (!j.Active.Exists(x => x.Id == q.Id)) Line(sb, "B", q.Id, q.Title, q.Briefing, q.Reward.ToString());
            if (Wars.WarServer.Instance)
                foreach (var q in Wars.WarServer.Instance.Offers(player)) Line(sb, "B", q.Id, "[Guerra] " + q.Title, q.Briefing, q.Reward.ToString());
            if (enc != null) Line(sb, "E", enc.Id, enc.Title, enc.Briefing, Choices(enc), enc.Current != null ? enc.Current.Options[0].Text : "");
            if (roster != null)
            {
                foreach (var m in roster.Members) Line(sb, "C", m.Id, m.Name, CrewForge.RoleLabel(m.Role), m.Skill.ToString(), m.Loyalty.ToString("0"), m.Wage.ToString());
                var r = new Starfall.Core.Rng(Starfall.Core.Rng.Hash(player));
                foreach (var c in CrewServer.Instance.Candidates(clientId)) Line(sb, "R", c.Id, CrewForge.Describe(c, r));
            }
            if (Progression.CaptainServer.Instance)
            {
                var cs = Progression.CaptainServer.Instance.Of(player);
                int next = Progression.CaptainRules.XpFor(cs.Level + 1);
                Line(sb, "L", cs.Level.ToString(), Progression.CaptainRules.Title(cs.Level), cs.Xp.ToString(), cs.Level >= Progression.CaptainRules.MaxLevel ? "" : next.ToString(), cs.Points.ToString(), cs.Discovered.Count.ToString());
                foreach (var f in Ranks.RankRules.Factions)
                {
                    int rk = Ranks.RankRules.RankOf(j, f);
                    Line(sb, "T", "-1", FactionRules.Get(f).Label, rk.ToString(), Ranks.RankRules.Title(f, rk) + $" · reputação {GameplayServer.Instance.Reputation.Get(player, f).Esteem:0}");
                }
                for (int i = 0; i < Progression.CaptainRules.TalentCount; i++)
                {
                    var tl = (Progression.Talent)i;
                    Line(sb, "T", i.ToString(), Progression.CaptainRules.Label(tl), cs.Rank(tl).ToString(), Progression.CaptainRules.Describe(tl));
                }
            }
            if (portOf.TryGetValue(player, out var market))
            {
                var loc = qs.Context.Find(market);
                if (loc != null)
                {
                    Line(sb, "N", loc.Name, FactionRules.Get(loc.Controller).Label);
                    foreach (var p0 in Market.Listing(qs.Context.UniverseSeed, market, loc.Controller, Epoch()))
                    {
                        var p = WithPerk(player, loc.Controller, p0);
                        Line(sb, "M", p.Item.ToString(), Starfall.Explore.ItemDb.Get(p.Item)?.Name ?? "?", p.Buy.ToString(), p.Sell.ToString());
                    }
                    if (Treasure.MapServer.Instance)
                        foreach (var (grade, price) in Treasure.MapServer.ForSale(loc.Controller))
                            Line(sb, "K", ((int)grade).ToString(), Treasure.MapRules.GradeLabel(grade), price.ToString());
                }
            }
            if (Shipyard.ShipyardServer.Instance)
            {
                var ys = Shipyard.ShipyardServer.Instance.Of(player);
                List<Shipyard.Fitting> offered = null;
                if (portOf.TryGetValue(player, out var yardPort) && qs.Context.Find(yardPort) is { } yl)
                {
                    offered = Shipyard.YardRules.Offers(qs.Context.UniverseSeed, yardPort, yl.Controller);
                    Line(sb, "W", yl.Name, FactionRules.Get(yl.Controller).Label);
                }
                for (int i = 0; i < Shipyard.YardRules.FittingCount; i++)
                {
                    var f = (Shipyard.Fitting)i;
                    int lv = ys.Level(f), nextLv = lv + 1;
                    bool sold = offered != null && offered.Contains(f) && nextLv <= Shipyard.YardRules.MaxLevel;
                    string need = nextLv > Shipyard.YardRules.MaxLevel ? "máximo" : $"nível {nextLv}: {Shipyard.YardRules.Cost(f, nextLv)} moedas, capitão {Shipyard.YardRules.CaptainLevelFor(nextLv)}+";
                    Line(sb, "Y", i.ToString(), Shipyard.YardRules.Label(f), lv.ToString(),
                        (lv > 0 ? Shipyard.YardRules.Describe(f, lv) : "Sem esta melhoria") + " · " + need, sold ? "1" : "0");
                }
            }
            if (Hideouts.HideoutServer.Instance)
            {
                var hd = Hideouts.HideoutServer.Instance.Of(player);
                string den = hd.Owned ? qs.Context.Find(hd.LocationId)?.Name ?? "?" : "";
                int nextH = hd.Owned ? hd.Level + 1 : 1;
                bool here = portOf.TryGetValue(player, out var hport) && qs.Context.Find(hport) is { } hl && Hideouts.HideoutRules.CanBuildAt(hl.Controller) && (!hd.Owned || hd.LocationId == hport);
                string info = hd.Owned ? $"{Hideouts.HideoutRules.Name(hd.Level)} em {den} · tributo {Hideouts.HideoutRules.TributePerDay(hd.Level)}/dia, descanso e menos procurado ao voltar" : "Sem esconderijo. Compra um num porto livre ou da Irmandade.";
                string offer = nextH <= Hideouts.HideoutRules.MaxLevel ? $"{Hideouts.HideoutRules.Name(nextH)}: {Hideouts.HideoutRules.Cost(nextH)} moedas" : "";
                Line(sb, "H", info, offer, here && offer.Length > 0 ? "1" : "0");
            }
            if (TalkServer.Instance)
                foreach (var rumour in TalkServer.Instance.Rumours(3, NetworkManager.Singleton.ServerTime.Time)) Line(sb, "U", rumour);
            return sb.ToString();
        }

        static string Choices(Quest q)
        {
            var list = new List<string>();
            foreach (var o in q.Outcomes) if (o.Id != "failed" && o.Id != "success") list.Add(o.Id);
            return string.Join(",", list);
        }

        void Reply(ulong clientId, string view)
        {
            var nm = NetworkManager.Singleton;
            if (clientId == nm.LocalClientId && nm.IsClient) { ClientApply(view); return; }
            int size = Encoding.UTF8.GetByteCount(view) * 2 + 64;
            using var w = new FastBufferWriter(size, Allocator.Temp, size);
            w.WriteValueSafe(view);
            nm.CustomMessagingManager.SendNamedMessage(ViewMsg, clientId, w, NetworkDelivery.ReliableFragmentedSequenced);
        }

        // ---------- drawing ----------

        static readonly Dictionary<string, string> ChoiceLabels = new()
        {
            { "help", "Ajudar" }, { "loot", "Saquear" }, { "ignored", "Seguir viagem" }, { "defend", "Defender" }, { "raid", "Juntar-me ao saque" },
            { "bribe", "Subornar" }, { "surrender", "Entregar-me" }, { "flee", "Fugir" }, { "fight", "Lutar" }, { "buy", "Comprar" },
            { "report", "Denunciar" }, { "through", "Atravessar" }, { "around", "Contornar" }, { "follow", "Seguir" }, { "hunt", "Caçar" },
            { "sellout", "Vender-me" }, { "alliance", "Aliança" }, { "protect", "Proteger" }, { "betray", "Trair" },
            { "free", "Libertar" }, { "keep", "Ficar com ela" }, { "share", "Dividir" }, { "repair", "Reparar" }, { "claim", "Tomar" }, { "show", "Salvar o circo" }, { "ransom", "Aceitar o resgate" },
        };
        static string Label(string id) => ChoiceLabels.TryGetValue(id, out var l) ? l : char.ToUpperInvariant(id[0]) + id.Substring(1).Replace('-', ' ');

        void Styles()
        {
            if (title != null) return;
            var gold = new Color(1f, .82f, .45f);
            title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = gold } };
            body = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, normal = { textColor = new Color(.95f, .92f, .85f) } };
            small = new GUIStyle(body) { fontSize = 13, normal = { textColor = new Color(.75f, .72f, .65f) } };
            button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            var bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(.08f, .05f, .1f, .92f)); bg.Apply();
            box = new GUIStyle(GUI.skin.box) { normal = { background = bg }, padding = new RectOffset(18, 18, 14, 14) };
        }

        void OnGUI()
        {
            if (!open) return;
            Styles();
            float w = Mathf.Min(900, Screen.width - 80), h = Mathf.Min(640, Screen.height - 80);
            var area = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            GUILayout.BeginArea(area, box);
            GUILayout.Label("Diário de Bordo", title);
            GUILayout.Label(status, small);
            tab = GUILayout.Toolbar(tab, Tabs, button);
            GUILayout.Space(8);
            scroll = GUILayout.BeginScrollView(scroll);
            string want = tab switch { 0 => "A", 1 => "B", 2 => "E", 3 => "C", 4 => "L", 5 => "M", 6 => "Y", _ => "U" };
            int shown = 0;
            foreach (var r in rows)
            {
                if (r[0] != want && !(tab == 3 && r[0] == "R") && !(tab == 4 && r[0] == "T") && !(tab == 5 && (r[0] == "N" || r[0] == "K")) && !(tab == 6 && (r[0] == "W" || r[0] == "H"))) continue;
                shown++;
                GUILayout.BeginVertical(GUI.skin.box);
                switch (r[0])
                {
                    case "A":
                        GUILayout.Label(r[2], body);
                        GUILayout.Label("→ " + r[3], small);
                        ChoiceButtons(r[1], r.Length > 4 ? r[4] : "");
                        break;
                    case "B":
                        GUILayout.Label($"{r[2]}  ·  {r[4]} moedas", body);
                        GUILayout.Label(r[3], small);
                        if (GUILayout.Button("Aceitar", button, GUILayout.Width(120))) Send("accept\u001f" + r[1]);
                        break;
                    case "E":
                        GUILayout.Label(r[2], title);
                        GUILayout.Label(r[3], body);
                        if (r.Length > 5 && r[5].Length > 0) GUILayout.Label("→ " + r[5], small);
                        ChoiceButtons(r[1], r[4]);
                        break;
                    case "C":
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"{r[2]} · {r[3]} · perícia {r[4]}/5 · lealdade {r[5]} · {r[6]}/dia", body);
                        if (GUILayout.Button("Despedir", button, GUILayout.Width(100))) Send("dismiss\u001f" + r[1]);
                        GUILayout.EndHorizontal();
                        break;
                    case "R":
                        GUILayout.Label("Para contratar: " + r[2], small);
                        if (GUILayout.Button("Contratar", button, GUILayout.Width(120))) Send("hire\u001f" + r[1]);
                        break;
                    case "L":
                        GUILayout.Label($"Nível {r[1]} · {r[2]}", title);
                        GUILayout.Label(r[4].Length > 0 ? $"Experiência {r[3]} / {r[4]}" : $"Experiência {r[3]} (nível máximo)", body);
                        GUILayout.Label($"Pontos de talento: {r[5]} · Mundos descobertos: {r[6]}", small);
                        break;
                    case "T":
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(r[1] == "-1" ? $"{r[2]}  {r[3]}/4" : $"{r[2]}  {r[3]}/5", body, GUILayout.Width(180));
                        GUILayout.Label(r[4], small);
                        if (r[1] != "-1" && GUILayout.Button("+", button, GUILayout.Width(40))) Send("talent\u001f" + r[1]);
                        GUILayout.EndHorizontal();
                        break;
                    case "N":
                        GUILayout.Label($"Mercado de {r[1]} ({r[2]})", body);
                        break;
                    case "M":
                        DrawMarketRow(r);
                        break;
                    case "K":
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"{r[2]} (velho do balcão, um por dia)", body, GUILayout.Width(380));
                        GUILayout.Label($"{r[3]} moedas", small, GUILayout.Width(140));
                        if (GUILayout.Button("Comprar mapa", button, GUILayout.Width(130))) Send("map\u001f" + r[1]);
                        GUILayout.EndHorizontal();
                        break;
                    case "H":
                        GUILayout.Label("Esconderijo", body);
                        GUILayout.Label(r[1], small);
                        if (r[3] == "1" && GUILayout.Button((r[1].StartsWith("Sem") ? "Comprar " : "Melhorar para ") + r[2], button)) Send("hideout");
                        break;
                    case "W":
                        GUILayout.Label($"Estaleiro de {r[1]} ({r[2]})", body);
                        break;
                    case "Y":
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"{r[2]}  {r[3]}/5", body, GUILayout.Width(260));
                        GUILayout.Label(r[4], small);
                        if (r[5] == "1" && GUILayout.Button("Instalar", button, GUILayout.Width(100))) Send("fit\u001f" + r[1]);
                        GUILayout.EndHorizontal();
                        break;
                    case "U":
                        GUILayout.Label("“" + r[1] + "”", body);
                        break;
                }
                GUILayout.EndVertical();
            }
            if (shown == 0)
                GUILayout.Label(tab switch
                {
                    0 => "Nenhuma missão ativa. Vê o quadro.", 1 => "O quadro está vazio. Volta amanhã.", 2 => "Nada à vista. O espaço está calmo.",
                    3 => "Sem tripulação. Procura marinheiros num porto ou estação.", 4 => "A carregar...", 5 => "Aproxima-te de um porto ou estação para negociar.", 6 => "A carregar...", _ => "Ninguém fala de nada."
                }, small);
            GUILayout.EndScrollView();
            GUILayout.Label("L ou Esc para fechar", small);
            GUILayout.EndArea();
        }

        void DrawMarketRow(string[] r)
        {
            var inv = Starfall.Explore.ExplorerNet.Local != null ? Starfall.Explore.ExplorerNet.Local.Inv : null;
            if (!ushort.TryParse(r[1], out ushort id) || !int.TryParse(r[3], out int buy) || !int.TryParse(r[4], out int sell)) return;
            int owned = inv != null ? inv.Count(id) : 0;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{r[2]}", body, GUILayout.Width(260));
            GUILayout.Label($"compra {buy} · venda {sell} · tens {owned}", small, GUILayout.Width(260));
            if (GUILayout.Button("Comprar", button, GUILayout.Width(90)) && inv != null)
            {
                if (inv.Credits >= buy) Send($"buy\u001f{id}\u001f1"); else Starfall.UI.Hud.Toast("Não tens dobrões que cheguem.");
            }
            if (GUILayout.Button("Vender", button, GUILayout.Width(90)) && inv != null && owned > 0)
            {
                if (inv.TakeId(id, 1)) Send($"sold\u001f{id}\u001f1");
            }
            if (GUILayout.Button("Vender tudo", button, GUILayout.Width(110)) && inv != null && owned > 0)
            {
                if (inv.TakeId(id, owned)) Send($"sold\u001f{id}\u001f{owned}");
            }
            GUILayout.EndHorizontal();
        }

        void ChoiceButtons(string questId, string csv)
        {
            if (string.IsNullOrEmpty(csv)) return;
            GUILayout.BeginHorizontal();
            foreach (var id in csv.Split(','))
                if (id.Length > 0 && GUILayout.Button(Label(id), button)) Send("choose\u001f" + questId + "\u001f" + id);
            GUILayout.EndHorizontal();
        }
    }
}
