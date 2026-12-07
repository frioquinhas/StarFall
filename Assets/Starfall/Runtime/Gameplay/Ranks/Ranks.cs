// Faction ranks: earn a faction's esteem and it offers a promotion job; finish it and you hold a rank with a
// title and perks (better prices in that faction's markets). Four ranks for each of the four factions, sixteen
// promotion jobs in all, each written for its faction. Ranks are journal entries ("rank:<faction>:<n>"), so the
// save keeps them for free.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Ranks
{
    public static class RankRules
    {
        public const int MaxRank = 4;
        public static readonly float[] EsteemNeeded = { 0, 15, 35, 60, 85 };
        public static readonly Faction[] Factions = { Faction.Irmandade, Faction.Companhia, Faction.Coroa, Faction.Livre };

        public static string Id(Faction f, int rank) => $"rank:{f.ToString().ToLowerInvariant()}:{rank}";

        public static int RankOf(PlayerJournal j, Faction f)
        {
            int r = 0;
            for (int i = 1; i <= MaxRank; i++) if (j.Completed.Contains(Id(f, i))) r = i; else break;
            return r;
        }

        public static string Title(Faction f, int rank)
        {
            if (rank <= 0) return "Sem patente";
            string[] t = f switch
            {
                Faction.Irmandade => new[] { "Marujo da Irmandade", "Corsário", "Capitão da Irmandade", "Senhor dos Mares Estelares" },
                Faction.Companhia => new[] { "Contratado", "Agente da Companhia", "Diretor de Rota", "Acionista" },
                Faction.Coroa => new[] { "Corsário com Carta", "Tenente da Coroa", "Comodoro", "Cavaleiro da Coroa" },
                _ => new[] { "Amigo das Colónias", "Defensor", "Guardião", "Libertador" },
            };
            return t[System.Math.Min(rank, MaxRank) - 1];
        }

        /// <summary>Price perk in markets controlled by that faction: buy cheaper and sell dearer, 5% per rank.</summary>
        public static float MarketPerk(int rank) => 0.05f * rank;
    }

    /// <summary>Builds the sixteen promotion jobs for one universe.</summary>
    public sealed class RankForge
    {
        readonly WorldContext ctx;
        readonly Dictionary<string, Quest> templates = new();
        public IEnumerable<Quest> All => templates.Values;

        public RankForge(WorldContext ctx)
        {
            this.ctx = ctx;
            foreach (var f in RankRules.Factions)
                for (int r = 1; r <= RankRules.MaxRank; r++) templates[RankRules.Id(f, r)] = Build(f, r);
        }

        public Quest Template(string id) => templates.TryGetValue(id, out var q) ? q : null;

        Location Pick(Rng r, Faction prefer, params LocationKind[] kinds)
        {
            var pool = ctx.OfKind(kinds).FindAll(l => l.Controller == prefer);
            if (pool.Count == 0) pool = ctx.OfKind(kinds);
            if (pool.Count == 0) pool = ctx.Locations;
            return r.Pick(pool);
        }

        static Faction Enemy(Faction f) => f switch
        {
            Faction.Irmandade => Faction.Coroa, Faction.Coroa => Faction.Irmandade,
            Faction.Companhia => Faction.Livre, _ => Faction.Companhia
        };

        Quest Build(Faction f, int rank)
        {
            string id = RankRules.Id(f, rank);
            var r = Rng.Stream(ctx.UniverseSeed, id);
            var enemy = Enemy(f);
            Location home = Pick(r, f, LocationKind.FloatingPort, LocationKind.Station), target = Pick(r, enemy, LocationKind.Planet, LocationKind.Moon, LocationKind.Station, LocationKind.AsteroidBelt),
                     wild = Pick(r, Faction.Livre, LocationKind.Nebula, LocationKind.Ruin, LocationKind.Wreck, LocationKind.AsteroidBelt);
            var q = new Quest
            {
                Id = id, Seed = Rng.Hash(ctx.UniverseSeed + "|" + id), Story = true, Pattern = Pattern.Investigation, LocationId = home.Id,
                Difficulty = 1 + rank, Reward = 1500 * rank + 500,
                Tension = new Tension { Kind = TensionKind.Rivalry, Party = f, Opponent = enemy, LocationId = target.Id }
            };
            var v = new Dictionary<string, string>
            {
                ["home"] = home.Name, ["target"] = target.Name, ["wild"] = wild.Name, ["system"] = ctx.SystemName,
                ["enemy"] = FactionRules.Get(enemy).Label, ["faction"] = FactionRules.Get(f).Label, ["title"] = RankRules.Title(f, rank),
            };
            var b = new StepBuilder(q, new Rng(q.Seed), v);
            string title, brief;
            switch (f)
            {
                case Faction.Irmandade:
                    (title, brief) = rank switch
                    {
                        1 => ("O Juramento do Rum", "Para entrar na Irmandade tens de beber do cálice de {home} e provar que sabes saquear: rouba um carregamento da {enemy} perto de {target}."),
                        2 => ("A Marca do Corsário", "A Irmandade quer ver sangue frio. Afunda uma patrulha da {enemy} em {target} e traz a bandeira deles."),
                        3 => ("O Conselho dos Capitães", "Os capitães reúnem-se em {wild}. Leva o teu voto e cala quem quer vender a Irmandade à {enemy}."),
                        _ => ("A Coroa de Ninguém", "Só um pirata pode ser Senhor dos Mares Estelares. Toma a fortaleza da {enemy} em {target} e iça lá a bandeira negra."),
                    };
                    b.Step(b.O(Talk, "Apresentar-te ao conselho em {home}", "brotherhood-council", home.Id, Approach.Talk));
                    b.Step(b.O(GoTo, "Chegar a {target}", loc: target.Id));
                    b.Step(b.O(Defeat, "Derrotar os homens da {enemy}", "enemy-crew", count: 2 + rank),
                           b.O(Retrieve, "Roubar a carga sem ser visto", "enemy-cargo", a: Approach.Stealth));
                    break;
                case Faction.Companhia:
                    (title, brief) = rank switch
                    {
                        1 => ("Período Experimental", "A Companhia contrata capitães que cumprem prazos. Leva uma encomenda de {home} a {target} sem perder uma caixa."),
                        2 => ("Auditoria Hostil", "Alguém em {target} anda a desviar minério. Investiga e traz as provas."),
                        3 => ("Rota Exclusiva", "A Companhia quer o monopólio da rota por {wild}. Convence ou afasta os concorrentes."),
                        _ => ("A Assembleia de Acionistas", "Um lugar entre os acionistas custa caro: limpa {target} de contrabandistas e entrega a colónia à Companhia."),
                    };
                    b.Step(b.O(Talk, "Assinar o contrato em {home}", "company-office", home.Id, Approach.Talk));
                    b.Step(b.O(Deliver, "Levar a carga a {target}", "company-cargo", target.Id),
                           b.O(Scan, "Recolher provas em {target}", "ledger", target.Id, Approach.Stealth, 2));
                    b.Step(b.O(Defeat, "Afastar quem se mete no caminho", "competitors", count: 1 + rank),
                           b.O(Talk, "Comprar a concorrência", "competitors", a: Approach.Talk));
                    break;
                case Faction.Coroa:
                    (title, brief) = rank switch
                    {
                        1 => ("A Carta de Corso", "A Coroa perdoa piratas úteis. Assina a carta de corso em {home} e caça um contrabandista da {enemy} perto de {target}."),
                        2 => ("Serviço de Sua Majestade", "Escolta um mensageiro real até {target} e não deixes que a mensagem caia em mãos piratas."),
                        3 => ("O Bloqueio de {target}", "A Coroa vai bloquear {target}. Lidera a vanguarda e afunda quem tentar passar."),
                        _ => ("Armado Cavaleiro", "Para ser Cavaleiro da Coroa, entrega à justiça o capitão pirata mais procurado de {wild}."),
                    };
                    b.Step(b.O(Talk, "Jurar lealdade em {home}", "crown-officer", home.Id, Approach.Talk));
                    b.Step(b.O(GoTo, "Patrulhar {target}", loc: target.Id));
                    b.Step(b.O(Defeat, "Abater os inimigos da Coroa", "outlaws", count: 2 + rank));
                    break;
                default:
                    (title, brief) = rank switch
                    {
                        1 => ("Mãos Que Ajudam", "As Colónias Livres precisam de mantimentos em {target}. Leva-os de {home}."),
                        2 => ("O Muro de {target}", "Saqueadores atacam {target} todas as noites. Ajuda os colonos a defender o muro."),
                        3 => ("A Rede", "As colónias querem uma rede de esconderijos em {wild}. Encontra e prepara três refúgios."),
                        _ => ("O Dia da Libertação", "É hora de expulsar a {enemy} de {target} de uma vez."),
                    };
                    b.Step(b.O(Talk, "Ouvir os colonos em {home}", "colonists", home.Id, Approach.Talk));
                    b.Step(b.O(Deliver, "Levar ajuda a {target}", "supplies", target.Id),
                           b.O(Defend, "Defender {target}", "raiders", target.Id, count: rank));
                    b.Step(b.O(Scan, "Preparar refúgios em {wild}", "hideouts", wild.Id, Approach.Stealth, 1 + rank / 2),
                           b.O(Defeat, "Expulsar os opressores", "oppressors", count: 2 + rank));
                    break;
            }
            q.Title = TextForge.Fill(b.Rng, title, v);
            q.Briefing = TextForge.Fill(b.Rng, brief, v);
            b.Outcome("success", $"Promovido: agora és {{title}} da {{faction}}.", StepBuilder.Pay(1), Effect.Esteem(f, 10), Effect.Esteem(enemy, -5 * rank), Effect.Fame(2 + rank), Effect.Fact("faction.rank", f.ToString(), rank.ToString()));
            b.Outcome("failed", "Não foi desta. A {faction} dá-te outra oportunidade.");
            // resolve money shares now (templates are copied later and keep the amounts)
            foreach (var o in q.Outcomes)
                for (int i = 0; i < o.Effects.Count; i++)
                    if (o.Effects[i].Kind == EffectKind.Money && o.Effects[i].Amount < 0) o.Effects[i] = Effect.Money((int)(-o.Effects[i].Amount * q.Reward));
            return q;
        }
    }
}
