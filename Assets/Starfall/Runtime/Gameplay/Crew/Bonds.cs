// Crew bonds: after some days aboard, each sailor asks the captain for one personal favour that fits their job
// (an engineer's lost tools, a doctor's rare herb, a gunner's old score to settle). Doing it makes them fully loyal
// and one step more skilled. The id "bond:<role>:<member id>" rebuilds the quest, so saves keep only the id.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Crews
{
    public static class BondRules
    {
        public const string Prefix = "bond:";
        public const double DaysAboard = 2;          // game days before a sailor asks
        public static string Id(CrewRole role, string memberId) => $"{Prefix}{(int)role}:{memberId}";

        public static bool TryParse(string id, out CrewRole role, out string memberId)
        {
            role = CrewRole.Contramestre; memberId = null;
            if (id == null || !id.StartsWith(Prefix)) return false;
            string rest = id.Substring(Prefix.Length);
            int c = rest.IndexOf(':');
            if (c <= 0 || c == rest.Length - 1 || !int.TryParse(rest.Substring(0, c), out int r) || r < 0 || r > 7) return false;
            role = (CrewRole)r; memberId = rest.Substring(c + 1);
            return true;
        }
    }

    public sealed class BondForge
    {
        readonly WorldContext ctx;
        public BondForge(WorldContext ctx) { this.ctx = ctx; }

        Location Pick(Rng r, params LocationKind[] kinds)
        {
            var pool = ctx.OfKind(kinds);
            if (pool.Count == 0) pool = ctx.Locations;
            return pool.Count == 0 ? null : r.Pick(pool);
        }

        /// <summary>Builds the favour for a sailor (name may be null: the role is used instead).</summary>
        public Quest Build(string id, string name)
        {
            if (!BondRules.TryParse(id, out var role, out string memberId)) return null;
            var r = Rng.Stream(ctx.UniverseSeed, id);
            Location port = Pick(r, LocationKind.FloatingPort, LocationKind.Station), wild = Pick(r, LocationKind.Planet, LocationKind.Moon, LocationKind.Ruin),
                     far = Pick(r, LocationKind.Nebula, LocationKind.Wreck, LocationKind.AsteroidBelt, LocationKind.Ruin);
            if (port == null || wild == null || far == null) return null;
            string who = string.IsNullOrEmpty(name) ? "o teu " + CrewForge.RoleLabel(role) : name;
            var q = new Quest
            {
                Id = id, Seed = Rng.Hash(ctx.UniverseSeed + "|" + id), Story = true, LocationId = wild.Id, Pattern = Pattern.Investigation,
                Difficulty = 2, Reward = 1500,
                Tension = new Tension { Kind = TensionKind.Revenge, Party = Faction.Livre, Opponent = wild.Controller, LocationId = wild.Id }
            };
            var v = new Dictionary<string, string> { ["who"] = who, ["port"] = port.Name, ["wild"] = wild.Name, ["far"] = far.Name, ["system"] = ctx.SystemName };
            var b = new StepBuilder(q, new Rng(q.Seed), v);
            bool alt = r.Chance(0.5f);
            string title, brief;
            switch (role)
            {
                case CrewRole.Artilheiro:
                    if (!alt)
                    {
                        (title, brief) = ("Uma Dívida de Pólvora", "{who} quer acertar contas com o contrabandista que lhe vendeu pólvora molhada e quase lhe custou um braço. Diz que ele se esconde em {wild}.");
                        b.Step(b.O(GoTo, "Chegar a {wild}", loc: wild.Id));
                        b.Step(b.O(Defeat, "Dar uma lição aos capangas do contrabandista", "smugglers", wild.Id, count: 3),
                               b.O(Talk, "Obrigá-lo a pagar a dívida a bem", "smuggler", wild.Id, Approach.Talk));
                    }
                    else
                    {
                        (title, brief) = ("O Canhão do Avô", "{who} jura que o canhão do avô, uma peça de bronze com um dragão gravado, está nos destroços em {far}.");
                        b.Step(b.O(GoTo, "Chegar a {far}", loc: far.Id));
                        b.Step(b.O(Board, "Entrar nos destroços", "wreck", far.Id));
                        b.Step(b.O(Retrieve, "Encontrar o canhão do dragão", "dragon-cannon", far.Id));
                    }
                    break;
                case CrewRole.Navegador:
                    (title, brief) = alt
                        ? ("A Estrela que Não Está no Mapa", "{who} viu uma estrela nova perto de {far} e quer medi-la antes que outro cartógrafo lhe roube a glória.")
                        : ("As Cartas Roubadas", "Alguém em {port} roubou as cartas celestes de {who}. Sem elas, diz, não sabe o caminho para casa.");
                    if (alt) { b.Step(b.O(GoTo, "Levar o navio a {far}", loc: far.Id)); b.Step(b.O(Scan, "Medir a estrela nova", "new-star", far.Id, Approach.Stealth, 3)); }
                    else { b.Step(b.O(Talk, "Perguntar pelas cartas em {port}", "chart-thief", port.Id, Approach.Talk)); b.Step(b.O(GoTo, "Seguir o ladrão até {wild}", loc: wild.Id)); b.Step(b.O(Retrieve, "Recuperar as cartas", "star-charts", wild.Id)); }
                    break;
                case CrewRole.Engenheiro:
                    (title, brief) = ("Ferramentas de Mestre", "{who} perdeu a caixa de ferramentas da mestra que o ensinou. Um sucateiro de {wild} diz que a viu.");
                    b.Step(b.O(GoTo, "Chegar a {wild}", loc: wild.Id));
                    b.Step(b.O(Retrieve, "Revirar a sucata", "salvage-ore", wild.Id, count: 3));
                    b.Step(b.O(Deliver, "Levar a caixa a {who}, a bordo, em {port}", "tool-box", port.Id));
                    break;
                case CrewRole.Medico:
                    (title, brief) = ("A Flor da Febre Azul", "Há uma febre em {port} e {who} conhece a cura: uma flor que só cresce nas encostas de {wild}.");
                    b.Step(b.O(GoTo, "Aterrar em {wild}", loc: wild.Id));
                    b.Step(b.O(Retrieve, "Colher flores de febre azul", "fever-herb", wild.Id, Approach.Stealth, 4));
                    b.Step(b.O(Deliver, "Levar a cura a {port}", "cure", port.Id));
                    break;
                case CrewRole.Vigia:
                    (title, brief) = ("Olhos no Escuro", "{who} jura que há uma coisa enorme a seguir o navio desde {far}. Ninguém acredita. Vai ver.");
                    b.Step(b.O(GoTo, "Voltar a {far}", loc: far.Id));
                    b.Step(b.O(Scan, "Vigiar em silêncio", "stalker", far.Id, Approach.Stealth, 3));
                    b.Step(b.O(Defeat, "Enfrentar o que te segue", "beast", count: 1),
                           b.O(Escape, "Fugir antes que te veja", "stalker", far.Id, Approach.Stealth));
                    break;
                case CrewRole.Cozinheiro:
                    (title, brief) = ("O Banquete do Aniversário", "Faz anos que {who} entrou na tripulação e quer cozinhar um banquete. Faltam especiarias de {port} e carne fresca de {wild}.");
                    b.Step(b.O(Defeat, "Caçar em {wild}", "beast", wild.Id, count: 2));
                    b.Step(b.O(Deliver, "Comprar especiarias em {port}", "spices", port.Id));
                    break;
                case CrewRole.Abordador:
                    (title, brief) = ("O Duelo Prometido", "{who} foi desafiado para um duelo em {port} por um abordador da Irmandade. Recusar é perder a honra. Vai como padrinho.");
                    b.Step(b.O(Talk, "Ir ao duelo em {port}", "duelist", port.Id, Approach.Talk));
                    b.Step(b.O(Defeat, "Vencer os amigos do desafiante, que não jogam limpo", "thugs", port.Id, count: 2),
                           b.O(Talk, "Acalmar os ânimos com uma rodada", "thugs", port.Id, Approach.Talk));
                    break;
                default:
                    (title, brief) = ("Uma Carta para Casa", "{who} nunca diz nada sobre si, mas hoje pediu-te um favor: entregar uma carta à irmã, que vive em {wild}.");
                    b.Step(b.O(Deliver, "Entregar a carta em {wild}", "letter", wild.Id));
                    b.Step(b.O(Talk, "Ouvir a resposta da irmã", "sister", wild.Id, Approach.Talk));
                    break;
            }
            q.Title = TextForge.Fill(b.Rng, title, v);
            q.Briefing = TextForge.Fill(b.Rng, brief, v);
            b.Outcome("success", "{who} não diz muito, mas a partir de hoje dava a vida por ti. Lealdade total, e mais perícia no posto.",
                Effect.Money(q.Reward), Effect.Fact("crew.loyalty", memberId), Effect.Fact("crew.skill", memberId), Effect.Fame(1));
            b.Outcome("failed", "Falhaste a {who}. Vai lembrar-se disto.", Effect.Fact("crew.disappointed", memberId));
            return q;
        }
    }
}
