// Generated speech: NPC barks that depend on who they are and what they think of you, rumours built from what
// really happened in the galaxy, tavern chatter, and the words a quest giver uses to offer a job.
// Grammar-based like the rest of the text: free, deterministic per seed, and in Portuguese.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Law;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Rivals;
using Starfall.Gen;

namespace Starfall.Gameplay.Speech
{
    public enum Situation : byte { Greeting, Threatened, Surrender, Victory, BribeAccepted, BribeRefused, Farewell, Trade }

    public static class Dialogue
    {
        static readonly Dictionary<StandingStatus, string[]> Greetings = new()
        {
            { StandingStatus.Unknown,    new[] { "[Olá|Bons ventos], forasteiro. [Primeira vez por cá?|Não te conheço.]", "Hm. [Mais um capitão sem nome.|Procuras alguma coisa?]" } },
            { StandingStatus.Neutral,    new[] { "[Capitão.|Bons ventos.] [O que vai ser?|Em que posso ajudar?]", "[Ah, és tu.|Outra vez por aqui?]" } },
            { StandingStatus.Friend,     new[] { "[Capitão!|Olha quem chegou!] [Senta-te, a primeira é por minha conta.|Bom ver-te de volta.]", "[Amigo!|Os amigos da {faction} são bem-vindos.]" } },
            { StandingStatus.Hero,       new[] { "[É mesmo tu!|Não acredito!] [Contam-se histórias tuas em todos os portos.|Posso apertar-te a mão?]", "[Herói!|Lenda!] A {faction} deve-te muito." } },
            { StandingStatus.Feared,     new[] { "[N-não quero problemas.|Leva o que quiseres, mas não me magoes.]", "[Por favor, capitão...|Tudo o que tenho é teu.]" } },
            { StandingStatus.Enemy,      new[] { "[Tu outra vez.|Não és bem-vindo aqui.] [Vai-te embora.|Guardas!]", "[Pirata imundo.|A {faction} não esquece.]" } },
            { StandingStatus.SwornEnemy, new[] { "[Morre, cão!|Pela {faction}!]", "[Finalmente!|Esperei muito por isto.] [Às armas!|Fogo!]" } },
        };

        static readonly Dictionary<Situation, string[]> Lines = new()
        {
            { Situation.Threatened,     new[] { "[Calma, calma!|Espera!] [Podemos conversar.|Não precisas disso.]", "[Atreve-te.|Tenta a tua sorte.]" } },
            { Situation.Surrender,      new[] { "[Rendo-me!|Basta!] [Leva a carga, mas poupa a tripulação.|Não dispares!]", "[Está bem, está bem!|Ganhaste.] [O cofre está no porão.|Só não me afundes.]" } },
            { Situation.Victory,        new[] { "[Ha!|E é assim que se faz.] [Volta quando aprenderes a voar.|Conta isto a quem quiseres.]", "[Já foste.|Mais um para o fundo.]" } },
            { Situation.BribeAccepted,  new[] { "[Hm...|Bem...] [Não vi nada.|Este barco nunca esteve aqui.]", "[Generoso.|É um prazer fazer negócio.] [Segue viagem.|Passa.]" } },
            { Situation.BribeRefused,   new[] { "[Guarda o teu ouro.|Não estou à venda.] [Mãos ao ar!|Estás preso.]", "[A {faction} não se compra.|Insultas-me?]" } },
            { Situation.Farewell,       new[] { "[Bons ventos.|Que as estrelas te guiem.]", "[Até à próxima.|Cuidado lá fora.]" } },
            { Situation.Trade,          new[] { "[Tenho do melhor.|Preço justo, palavra de honra.] [O que procuras?|Olha à vontade.]", "[Compro tudo, não pergunto nada.|Se for quente, pago menos.]" } },
        };

        /// <summary>A line for an NPC in a situation, coloured by what their faction thinks of the player and by their nerve.</summary>
        public static string Bark(Rng r, Faction npcFaction, Standing standing, Situation situation, Personality personality)
        {
            var vars = new Dictionary<string, string> { { "faction", FactionRules.Get(npcFaction).Label } };
            string[] pool;
            if (situation == Situation.Greeting) pool = Greetings[standing.Status];
            else if (situation == Situation.Threatened && (personality.Courage > 0.6f && standing.Intimidation < 0.5f)) pool = new[] { Lines[Situation.Threatened][1] };
            else if (situation == Situation.Threatened) pool = new[] { Lines[Situation.Threatened][0] };
            else pool = Lines[situation];
            return TextForge.Fill(r, r.Pick(pool), vars);
        }

        /// <summary>How a quest giver offers a job, before the briefing.</summary>
        public static string Offer(Rng r, Quest q)
        {
            var giver = q.Cast.TryGetValue(Role.Giver, out var g) ? g : null;
            string opener = q.Pattern switch
            {
                Pattern.ConvoyRaid or Pattern.Smuggling => "[Tenho um trabalho que paga bem.|Interessa-te ouro fácil? Não é fácil.]",
                Pattern.Rescue => "[Preciso de ajuda. Por favor.|Alguém de quem gosto está preso.]",
                Pattern.MonsterHunt => "[Tens estômago para monstros?|Há uma besta que precisa de morrer.]",
                Pattern.LostTreasure => "[Gostas de histórias de tesouros?|Tenho uma pista. Uma boa.]",
                Pattern.Investigation => "[Algo de errado aconteceu.|Quero respostas e ninguém mas dá.]",
                Pattern.Rebellion => "[Estamos fartos.|É hora de lutar.]",
                Pattern.BountyHunt => "[Há um prémio à espera de quem tenha coragem.|Caças cabeças?]",
                Pattern.CaptainDuel => "[Alguém anda a dizer coisas sobre ti.|Tens um rival, capitão.]",
                _ => "[Tenho uma proposta.|Escuta isto.]"
            };
            string who = giver != null ? $"{giver.Title} {giver.Name}: " : "";
            return who + TextForge.Fill(r, opener, new Dictionary<string, string>());
        }
    }

    /// <summary>Turns recent world facts into rumours told in taverns and ports.</summary>
    public static class RumourMill
    {
        public static List<string> Rumours(WorldContext ctx, FactStore facts, double now, int max, Rng r)
        {
            var res = new List<string>();
            var all = facts.All;
            for (int i = all.Count - 1; i >= 0 && res.Count < max * 3; i--)
            {
                var f = all[i];
                if (now - f.At > 2 * ReputationBook.SecondsPerGameDay) break;
                string line = Tell(ctx, f, r);
                if (line != null && !res.Contains(line)) res.Add(line);
            }
            // shuffle deterministically and keep the requested number
            for (int i = res.Count - 1; i > 0; i--) { int k = r.Int(0, i); (res[i], res[k]) = (res[k], res[i]); }
            if (res.Count > max) res.RemoveRange(max, res.Count - max);
            if (res.Count == 0) res.Add(TextForge.Fill(r, "[Anda tudo calmo. Calmo demais.|Não se fala de nada. Ainda.|Dizem que há tesouros em {system}, mas dizem sempre isso.]", new Dictionary<string, string> { { "system", ctx.SystemName } }));
            return res;
        }

        static string Name(WorldContext ctx, string locId) => ctx.Find(locId)?.Name ?? "algures";
        static string Person(WorldContext ctx, string id) => ctx.People.TryGetValue(id ?? "", out var p) ? (p.Title + " " + p.Name).Trim() : null;

        static string Tell(WorldContext ctx, WorldFact f, Rng r)
        {
            var v = new Dictionary<string, string> { { "loc", Name(ctx, f.Subject) } };
            switch (f.Kind)
            {
                case SimFacts.ConvoyLaunched:
                {
                    var p = (f.Data ?? "").Split('|');
                    if (p.Length < 2 || !Enum.TryParse(p[1], out Faction owner)) return null;
                    v["to"] = Name(ctx, p[0]); v["owner"] = FactionRules.Get(owner).Label;
                    return TextForge.Fill(r, "[Ouvi dizer|Um estivador contou-me|Diz-se] que um comboio da {owner} parte de {loc} para {to}. [Carregado até às velas.|Com pouca escolta.|Só digo isto uma vez.]", v);
                }
                case SimFacts.TerritoryChanged:
                {
                    var p = (f.Data ?? "").Split('>');
                    if (p.Length < 2 || !Enum.TryParse(p[1], out Faction to)) return null;
                    v["to"] = FactionRules.Get(to).Label;
                    return TextForge.Fill(r, "[Sabias que|Já soubeste?] {loc} [caiu nas mãos|passou para as mãos] da {to}. [Os colonos não estão contentes.|Vai haver sarilhos.]", v);
                }
                case SimFacts.War:
                case SimFacts.Peace:
                {
                    var p = f.Subject.Split('>');
                    if (p.Length < 2 || !Enum.TryParse(p[0], out Faction a) || !Enum.TryParse(p[1], out Faction b)) return null;
                    v["a"] = FactionRules.Get(a).Label; v["b"] = FactionRules.Get(b).Label;
                    return TextForge.Fill(r, f.Kind == SimFacts.War ? "[Guerra!|Vem aí guerra.] A {a} e a {b} [já se estão a matar.|cortaram relações.] [Bom para os piratas.|Mau para o comércio.]" : "A {a} e a {b} assinaram tréguas. [Não vai durar.|Menos trabalho para nós.]", v);
                }
                case SimFacts.MonsterAttack:
                    return TextForge.Fill(r, "[Uma besta|Um monstro enorme|Uma coisa saída do inferno] atacou {loc}. [Ninguém quer lá ir.|Pagam bem a quem a matar.]", v);
                case RivalFacts.RaidedPlayer:
                {
                    var who = Person(ctx, f.CausedBy);
                    if (who == null) return null;
                    v["who"] = who;
                    return TextForge.Fill(r, "{who} [anda a roubar capitães distraídos|atacou mais uma nave|está cada vez mais ousado]. [Não deixes a tua nave sozinha.|Dizem que se esconde numa nebulosa.]", v);
                }
                case LawFacts.BountyPosted:
                {
                    var who = Person(ctx, f.Subject);
                    var p = (f.Data ?? "").Split('|');
                    if (who == null || p.Length < 2) return null;
                    v["who"] = who; v["amount"] = p[1];
                    return TextForge.Fill(r, "[Há um prémio de|Pagam] {amount} moedas pela cabeça de {who}. [Interessado?|Eu é que não me meto nisso.]", v);
                }
                case FactKinds.ConvoyLost:
                    return TextForge.Fill(r, "[Alguém limpou|Piratas assaltaram] um comboio perto de {loc}. [A Companhia está furiosa.|Brindemos a isso!]", v);
                case FactKinds.ColonyFreed:
                    return TextForge.Fill(r, "{loc} [é livre!|expulsou os opressores.] [Há festa nas ruas.|Quem diria.]", v);
                case FactKinds.MonsterSlain:
                    return TextForge.Fill(r, "[Alguém matou|Mataram] [a besta|o monstro] de {loc}. [Bebo à saúde de quem foi.|Mais uma canção para a taverna.]", v);
                case FactKinds.NpcDead:
                {
                    var who = Person(ctx, f.Subject);
                    return who == null ? null : TextForge.Fill(r, "[Morreu|Afundaram] {who}. [Que descanse em paz.|Já não era sem tempo.]", new Dictionary<string, string> { { "who", who } });
                }
            }
            return null;
        }
    }
}
