// War contracts: when two factions go to war in the living galaxy, each side posts letters of marque on every
// job board. Taking one means raiding the enemy's ground for pay and esteem, and making an enemy of the other side.
// The id "war:<employer>:<enemy>:<serial>" rebuilds the contract, so saves keep only the id.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Wars
{
    public static class WarRules
    {
        public const string Prefix = "war:";
        public static string Id(Faction employer, Faction enemy, int serial) => $"{Prefix}{(int)employer}:{(int)enemy}:{serial}";

        public static bool TryParse(string id, out Faction employer, out Faction enemy, out int serial)
        {
            employer = enemy = Faction.Livre; serial = 0;
            if (id == null || !id.StartsWith(Prefix)) return false;
            var a = id.Substring(Prefix.Length).Split(':');
            if (a.Length != 3 || !int.TryParse(a[0], out int e1) || !int.TryParse(a[1], out int e2) || !int.TryParse(a[2], out serial)) return false;
            if (e1 < 0 || e1 > 3 || e2 < 0 || e2 > 3 || e1 == e2) return false;
            employer = (Faction)e1; enemy = (Faction)e2;
            return true;
        }
    }

    public sealed class WarForge
    {
        readonly WorldContext ctx;
        public WarForge(WorldContext ctx) { this.ctx = ctx; }

        public Quest Build(string id)
        {
            if (!WarRules.TryParse(id, out var employer, out var enemy, out int serial)) return null;
            var r = Rng.Stream(ctx.UniverseSeed, id);
            var enemyGround = ctx.Locations.FindAll(l => l.Controller == enemy && l.Kind != LocationKind.DeepSpace);
            if (enemyGround.Count == 0) enemyGround = ctx.Locations;
            var home = ctx.Locations.FindAll(l => l.Controller == employer && (l.Kind == LocationKind.FloatingPort || l.Kind == LocationKind.Station));
            if (enemyGround.Count == 0) return null;
            var target = r.Pick(enemyGround);
            var giver = home.Count > 0 ? r.Pick(home) : target;
            string emp = FactionRules.Get(employer).Label, foe = FactionRules.Get(enemy).Label;
            var q = new Quest
            {
                Id = id, Seed = Rng.Hash(ctx.UniverseSeed + "|" + id), Story = true, LocationId = target.Id, Pattern = Pattern.ConvoyRaid,
                Difficulty = 3, Reward = 6000 + (int)(r.Next() * 3000),
                Tension = new Tension { Kind = TensionKind.Rivalry, Party = employer, Opponent = enemy, LocationId = target.Id }
            };
            var v = new Dictionary<string, string> { ["emp"] = emp, ["foe"] = foe, ["target"] = target.Name, ["giver"] = giver.Name, ["system"] = ctx.SystemName };
            var b = new StepBuilder(q, new Rng(q.Seed), v);
            int kind = (int)(r.Next() * 3);
            (string title, string brief) = kind switch
            {
                0 => ("Carta de Corso: [Fogo|Raide|Golpe] em {target}", "A {emp} está em guerra com a {foe} e paga a corsários. Ataca as posições da {foe} em {target}."),
                1 => ("Carta de Corso: os Planos da {foe}", "Os oficiais da {foe} guardam os planos de guerra em {target}. A {emp} quer-nos antes do próximo ataque."),
                _ => ("Carta de Corso: Quebrar o Cerco de {target}", "A {foe} juntou navios em {target}. A {emp} precisa de alguém que os disperse antes que avancem."),
            };
            q.Title = TextForge.Fill(b.Rng, title, v);
            q.Briefing = TextForge.Fill(b.Rng, brief, v);
            b.Step(b.O(GoTo, "Chegar a {target}", loc: target.Id));
            if (kind == 1)
                b.Step(b.O(Retrieve, "Roubar os planos de guerra", "war-plans", target.Id, Approach.Stealth),
                       b.O(Defeat, "Abrir caminho até aos planos", "enemy-officers", target.Id, count: 3));
            else
                b.Step(b.O(Defeat, "Abater as forças da {foe}", "enemy-soldiers", target.Id, count: 4 + (kind == 2 ? 2 : 0)));
            b.Outcome("success", "A {emp} paga o prometido e põe o teu nome nos relatórios de guerra. Na {foe}, põem-no nos cartazes.",
                Effect.Money(q.Reward), Effect.Esteem(employer, 8), Effect.Esteem(enemy, -10), Effect.Fame(2));
            b.Outcome("failed", "A guerra não espera por ninguém. A {emp} encontrou outro corsário.");
            return q;
        }
    }
}
