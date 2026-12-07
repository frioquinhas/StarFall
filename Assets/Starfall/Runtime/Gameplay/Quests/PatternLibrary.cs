// The nine narrative patterns: their steps (each with alternative approaches), their twists and their endings.
// Texts are grammar templates: {var} is filled from the quest, [a|b] picks a variant.
using System.Collections.Generic;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Quests
{
    public static class PatternLibrary
    {
        public static int BaseReward(Pattern p) => p switch
        {
            Pattern.ConvoyRaid => 9000, Pattern.ShipTheftContract => 7000, Pattern.Rescue => 6000,
            Pattern.MonsterHunt => 8000, Pattern.LostTreasure => 10000, Pattern.Smuggling => 4500,
            Pattern.Investigation => 5000, Pattern.Rebellion => 7500, Pattern.BountyHunt => 8500,
            Pattern.Escort => 5500, Pattern.Salvage => 6000, Pattern.Sabotage => 7000, Pattern.Heist => 11000, _ => 6500
        };

        public static string Title(Pattern p) => p switch
        {
            Pattern.ConvoyRaid => "[Assalto|Emboscada|Golpe] ao comboio de {opp}",
            Pattern.ShipTheftContract => "[Roubar|Levar|Desviar] a {ship}",
            Pattern.Rescue => "[Libertar|Resgatar|Tirar da cela] {victim_name}",
            Pattern.MonsterHunt => "[Caçar|Matar|Enfrentar] o {monster}",
            Pattern.LostTreasure => "[Em busca de|O segredo de|A rota para] {treasure}",
            Pattern.Smuggling => "[Carga quente|Contrabando|Entrega discreta]: {good} para {far}",
            Pattern.Investigation => "[O que aconteceu em|O silêncio de|As cinzas de] {loc}",
            Pattern.Rebellion => "[Revolta|Bandeira livre|Correntes partidas] em {loc}",
            Pattern.BountyHunt => "[Procurado|Prémio|Cabeça a prémio]: {target_name}",
            Pattern.Escort => "[Escolta|Guarda-costas|Rota segura]: {good} até {far}",
            Pattern.Salvage => "[Salvados|O naufrágio|Os restos] da {ship}",
            Pattern.Sabotage => "[Sabotagem|Fogo na doca|Pólvora e silêncio] em {loc}",
            Pattern.Heist => "[O cofre de|O golpe a|A fortuna de] {target_name}",
            _ => "[Duelo|Ajuste de contas|Encontro marcado] com {rival}"
        };

        public static string Briefing(Pattern p) => p switch
        {
            Pattern.ConvoyRaid => "{giver} [sabe|ouviu dizer|jura] que um comboio de {opp} vai passar por {loc} [carregado de {good}|com o soldo da frota|com um cofre selado]. [Metade é tua|Paga bem|O resto é contigo] se o trouxeres para {hideout}.",
            Pattern.ShipTheftContract => "{giver} quer a {ship}, [atracada|fundeada|em reparação] em {loc}. Pertence a {target}. [Não perguntes porquê.|Diz que é uma questão de honra.|Tem um comprador à espera em {port}.]",
            Pattern.Rescue => "{victim} está [preso|detido|a apodrecer numa cela] em {loc}, às ordens de {target}. {giver} [paga o resgate em ouro|promete gratidão eterna|oferece uma nave] a quem o tirar de lá.",
            Pattern.MonsterHunt => "O {monster} [destruiu três aldeias|afunda tudo o que aterra|levou a filha de {giver}]. {giver} pede a cabeça da besta e [paga bem|não tem mais ninguém|deixa ficar o que encontrares no covil].",
            Pattern.LostTreasure => "[Um mapa rasgado|Uma canção de taverna|O diário de um náufrago] fala de {treasure}, perdido em {loc}. {contact} [vende a pista|conhece o caminho|quer metade].",
            Pattern.Smuggling => "{opp} [proibiu|taxou até ao osso|confiscou] {good} em {far}. {giver} tem a carga e precisa de alguém [rápido|discreto|sem medo de bloqueios].",
            Pattern.Investigation => "{loc} [calou-se há dias|ardeu numa noite|ficou vazia de um dia para o outro]. {giver} quer saber quem foi e [porquê|quem vai pagar|onde estão os colonos].",
            Pattern.Rebellion => "{opp} [aperta|sufoca|explora] os colonos de {loc}. {giver} organiza uma revolta e precisa de [armas|um capitão|alguém que não tenha nada a perder].",
            Pattern.BountyHunt => "{party} pôs um prémio pela cabeça de {target}. Foi visto pela última vez perto de {loc}. [Vivo ou morto.|O prémio paga-se à entrega.|Não és o único caçador atrás dele.]",
            Pattern.Escort => "{giver} tem um carregamento de {good} em {loc} que tem de chegar a {far}. [Há saqueadores na rota.|{opp} quer a carga.|Ninguém mais aceita o trabalho.] Paga [à chegada|bem|metade agora, metade lá].",
            Pattern.Salvage => "A {ship} [afundou-se|partiu-se ao meio|ficou à deriva] perto de {loc} com {good} no porão. {giver} quer a carga antes que {opp} [lá chegue|a reclame|apague as provas].",
            Pattern.Sabotage => "{opp} [constrói uma fortaleza|prepara uma frota|guarda pólvora] em {loc}. {giver} quer [tudo pelos ares|a doca em chamas|os canhões calados] antes da próxima lua.",
            Pattern.Heist => "{target} guarda [uma fortuna|o soldo de uma armada|{treasure}] num cofre em {loc}. {giver} tem [a planta|um homem lá dentro|a combinação de metade das fechaduras]. O resto é contigo.",
            _ => "{rival} [jurou afundar-te|diz que és um grumete com sorte|quer o teu lugar na Irmandade]. [Marcou encontro|Espera-te|Desafia-te] em {loc}."
        };

        public static void Build(Pattern p, StepBuilder b, WorldContext ctx, Location loc)
        {
            string target = b.Cast(Role.Target), giver = b.Cast(Role.Giver), contact = b.Cast(Role.Contact) ?? giver;
            switch (p)
            {
                case Pattern.ConvoyRaid:
                    b.Step(b.O(Scan, "Descobrir a rota do comboio perto de {loc}", "convoy", a: Approach.Stealth),
                           b.O(Talk, "Comprar a rota a {contact}", contact, a: Approach.Talk));
                    b.Step(b.O(Defeat, "Desativar a escolta", "escort", count: 2),
                           b.O(Board, "Abordar o navio-cofre sem disparar um tiro", "convoy", a: Approach.Stealth));
                    b.Step(b.O(Retrieve, "Saquear o cofre", "convoy-vault"));
                    b.Step(b.O(Deliver, "Levar o saque para {hideout}", "convoy-vault", IdOf(b, ctx, "hideout", loc)));
                    break;
                case Pattern.ShipTheftContract:
                    b.Step(b.O(GoTo, "Ir até {loc}"));
                    b.Step(b.O(Talk, "Subornar o guarda da doca", "dock-guard", a: Approach.Talk),
                           b.O(Scan, "Descobrir o turno da vigia", "dock", a: Approach.Stealth),
                           b.O(Defeat, "Limpar a doca à força", "dock-guard", count: 3));
                    b.Step(b.O(StealShip, "Tomar o leme da {ship}", "contract-ship"));
                    b.Step(b.O(Escape, "Fugir antes que dêem o alarme"));
                    b.Step(b.O(Deliver, "Entregar a {ship} a {giver} em {port}", "contract-ship", IdOf(b, ctx, "port", loc)));
                    break;
                case Pattern.Rescue:
                    b.Step(b.O(Talk, "Saber onde está {victim_name}", contact, a: Approach.Talk),
                           b.O(Scan, "Vigiar a prisão de {loc}", "prison", a: Approach.Stealth));
                    b.Step(b.O(Board, "Entrar na prisão", "prison", a: Approach.Stealth),
                           b.O(Defeat, "Arrombar a prisão a tiro", "guard", count: 4));
                    b.Step(b.O(Retrieve, "Libertar {victim_name}", b.Cast(Role.Victim)));
                    b.Step(b.O(Escape, "Fugir com {victim_name} a bordo"));
                    break;
                case Pattern.MonsterHunt:
                    b.Step(b.O(GoTo, "Aterrar em {loc}"));
                    b.Step(b.O(Scan, "Seguir o rasto do {monster}", "monster-trail", count: 3, a: Approach.Stealth));
                    b.Step(b.O(Defeat, "Matar o {monster}", "monster"),
                           b.O(Choose, "Afastar o {monster} sem o matar", "monster", a: Approach.Talk));
                    b.Step(b.O(Deliver, "Levar a prova a {giver}", "monster-proof", null));
                    break;
                case Pattern.LostTreasure:
                    b.Step(b.O(Talk, "Obter a pista de {contact}", contact, a: Approach.Talk),
                           b.O(Retrieve, "Roubar o mapa a {contact}", "treasure-map", a: Approach.Stealth));
                    b.Step(b.O(GoTo, "Encontrar a entrada em {loc}"));
                    b.Step(b.O(Defeat, "Vencer o guardião", "guardian"),
                           b.O(Board, "Passar pelo guardião sem o acordar", "guardian", a: Approach.Stealth));
                    b.Step(b.O(Retrieve, "Recolher {treasure}", "treasure"));
                    b.Step(b.O(Escape, "Sair vivo de {loc}"));
                    break;
                case Pattern.Smuggling:
                    b.Step(b.O(Retrieve, "Carregar {good} em {loc}", "contraband"));
                    b.Step(b.O(Escape, "Passar o bloqueio de {opp}", "blockade", a: Approach.Stealth),
                           b.O(Talk, "Subornar o oficial do bloqueio", "blockade-officer", a: Approach.Talk),
                           b.O(Defeat, "Furar o bloqueio a tiro", "blockade", count: 2));
                    b.Step(b.O(Deliver, "Entregar a carga em {far}", "contraband", IdOf(b, ctx, "far", loc)));
                    break;
                case Pattern.Investigation:
                    b.Step(b.O(GoTo, "Visitar as ruínas de {loc}"));
                    b.Step(b.O(Scan, "Recolher pistas", "clue", count: 3, a: Approach.Stealth));
                    b.Step(b.O(Talk, "Interrogar {contact}", contact, a: Approach.Talk),
                           b.O(Defeat, "Arrancar a verdade a {contact}", contact));
                    b.Step(b.O(Choose, "Confrontar {culprit}", b.Cast(Role.Culprit)));
                    break;
                case Pattern.Rebellion:
                    b.Step(b.O(Deliver, "Levar armas aos rebeldes de {loc}", "rebel-arms"));
                    b.Step(b.O(Defeat, "Sabotar a guarnição de {opp}", "garrison", count: 3),
                           b.O(Board, "Infiltrar a guarnição e abrir os portões", "garrison", a: Approach.Stealth));
                    b.Step(b.O(Defend, "Defender {loc} da frota de resposta", "relief-fleet", count: 3));
                    break;
                case Pattern.BountyHunt:
                    b.Step(b.O(Talk, "Saber o paradeiro de {target_name} em {port}", contact, a: Approach.Talk),
                           b.O(GoTo, "Procurar {target_name} perto de {loc}"));
                    b.Step(b.O(Defeat, "Derrotar {target_name}", target),
                           b.O(Board, "Abordar a nave de {target_name} e prendê-lo", target, a: Approach.Stealth));
                    b.Step(b.O(Deliver, "Entregar a prova a {party} em {port}", "bounty-proof", IdOf(b, ctx, "port", loc)));
                    break;
                case Pattern.Escort:
                    b.Step(b.O(Talk, "Receber a carga de {giver} em {loc}", giver, a: Approach.Talk));
                    b.Step(b.O(Defend, "Proteger a carga dos saqueadores", "raiders", count: 2),
                           b.O(Escape, "Despistar os saqueadores pelas nebulosas", "raiders", a: Approach.Stealth));
                    b.Step(b.O(Deliver, "Entregar {good} em {far}", "escort-cargo", IdOf(b, ctx, "far", loc)));
                    break;
                case Pattern.Salvage:
                    b.Step(b.O(GoTo, "Encontrar os destroços perto de {loc}"));
                    b.Step(b.O(Board, "Entrar nos destroços da {ship}", "wreck"));
                    b.Step(b.O(Retrieve, "Recuperar a carga", "salvage", count: 3));
                    b.Step(b.O(Escape, "Sair antes que {opp} chegue", "salvage-patrol"));
                    break;
                case Pattern.Sabotage:
                    b.Step(b.O(Scan, "Estudar as defesas de {loc}", "defenses", count: 2, a: Approach.Stealth),
                           b.O(Talk, "Arranjar um cúmplice lá dentro com {contact}", contact, a: Approach.Talk));
                    b.Step(b.O(Board, "Entrar às escondidas", "facility", a: Approach.Stealth),
                           b.O(Defeat, "Abrir caminho a tiro", "facility-guards", count: 3));
                    b.Step(b.O(Retrieve, "Plantar as cargas no paiol", "powder-store"));
                    b.Step(b.O(Escape, "Fugir antes da explosão", "explosion"));
                    break;
                case Pattern.Heist:
                    b.Step(b.O(Talk, "Ouvir o plano de {contact}", contact, a: Approach.Talk),
                           b.O(Scan, "Estudar o cofre de {target_name}", "vault", count: 2, a: Approach.Stealth));
                    b.Step(b.O(Retrieve, "Roubar a chave do cofre", "vault-key", a: Approach.Stealth),
                           b.O(Defeat, "Arrancar a chave aos guardas", "vault-guards", count: 3));
                    b.Step(b.O(Board, "Entrar no cofre em {loc}", "vault"));
                    b.Step(b.O(Retrieve, "Encher os sacos", "vault-gold", count: 2));
                    b.Step(b.O(Escape, "Fugir com o saque", "vault-alarm"));
                    break;
                default: // CaptainDuel
                    b.Step(b.O(GoTo, "Ir ao encontro em {loc}"));
                    b.Step(b.O(Defeat, "Vencer {rival} em combate de naves", b.Cast(Role.Rival)),
                           b.O(Board, "Abordar a nave de {rival} e duelar no convés", b.Cast(Role.Rival)),
                           b.O(Talk, "Convencer {rival} a juntar-se a ti", b.Cast(Role.Rival), a: Approach.Talk));
                    break;
            }
        }

        static readonly string[] Twists =
        {
            "ambush", "betrayal", "rival", "trapped", "storm", "witness"
        };

        public static void Complicate(Pattern p, StepBuilder b, WorldContext ctx, Location loc)
        {
            var r = b.Rng;
            if (!r.Chance(0.6f)) return;
            string twist = r.Pick(Twists);
            b.Quest.Complication = twist;
            switch (twist)
            {
                case "ambush":   // an extra fight before the last step
                    Insert(b, b.O(Defend, "[Emboscada!|Era uma armadilha!] Sobreviver aos atacantes de {opp}", "ambush", count: 3));
                    break;
                case "betrayal": // the giver turns out to work for the other side
                    b.Step(b.O(Choose, "{giver} [revela-se um traidor|tenta ficar com tudo]. Decidir o que fazer", b.Cast(Role.Giver)));
                    break;
                case "rival":    // another pirate wants the same prize
                    if (!b.Quest.Cast.ContainsKey(Role.Rival))
                        b.Quest.Cast[Role.Rival] = TextForge.Person(r, Faction.Irmandade, $"npc:{b.Quest.Id}:rival");
                    var rv = b.Quest.Cast[Role.Rival];
                    b.Vars["rival"] = rv.Title + " " + rv.Name; b.Vars["rival_name"] = rv.Name;
                    Insert(b, b.O(Defeat, "{rival} chegou primeiro! [Afastá-lo|Vencê-lo]", rv.Id),
                              b.O(Talk, "Fazer um acordo com {rival}", rv.Id, a: Approach.Talk));
                    break;
                case "trapped":  // the prize is booby-trapped
                    Insert(b, b.O(Scan, "Desarmar a armadilha", "trap", a: Approach.Stealth),
                              b.O(Escape, "Fugir antes da explosão", "trap"));
                    break;
                case "storm":    // a nebula storm on the way out
                    Insert(b, b.O(Escape, "Atravessar a tempestade de poeira estelar", "storm"));
                    break;
                default:         // someone saw you
                    Insert(b, b.O(Defeat, "Calar a testemunha antes que dê o alarme", "witness"),
                              b.O(Talk, "Comprar o silêncio da testemunha", "witness", a: Approach.Talk));
                    break;
            }
        }

        static void Insert(StepBuilder b, params Objective[] options)
        {
            var s = b.Step(options);
            var steps = b.Quest.Steps;
            steps.Remove(s);
            steps.Insert(System.Math.Max(0, steps.Count - 1), s);
            for (int i = 0; i < steps.Count; i++) steps[i].Id = "s" + i;
        }

        public static void Outcomes(Pattern p, StepBuilder b, Tension t, Location loc)
        {
            var win = new List<Effect>
            {
                StepBuilder.Pay(1f),
                Effect.Esteem(t.Party, 8 + 2 * b.Quest.Difficulty),
                Effect.Fame(2 + b.Quest.Difficulty)
            };
            if (t.Opponent != t.Party) win.Add(Effect.Esteem(t.Opponent, -(4 + 2 * b.Quest.Difficulty)));
            switch (p)
            {
                case Pattern.ConvoyRaid: win.Add(Effect.Fact(FactKinds.ConvoyLost, loc.Id, t.Opponent.ToString())); break;
                case Pattern.ShipTheftContract: win.Add(Effect.Fact(FactKinds.ShipStolen, loc.Id, t.Opponent.ToString())); break;
                case Pattern.MonsterHunt: win.Add(Effect.Fact(FactKinds.MonsterSlain, loc.Id)); win.Add(Effect.Item("monster-trophy")); break;
                case Pattern.LostTreasure: win.Add(Effect.Fact(FactKinds.TreasureTaken, loc.Id)); win.Add(Effect.Item(b.Quest.Legendary ? "legendary-artifact" : "treasure-chest")); break;
                case Pattern.Rebellion: win.Add(Effect.Fact(FactKinds.ColonyFreed, loc.Id, t.Opponent.ToString())); break;
                case Pattern.CaptainDuel: win.Add(Effect.Kill(b.Cast(Role.Rival))); break;
                case Pattern.Salvage: win.Add(Effect.Item("salvage-crate")); break;
                case Pattern.Heist: win.Add(Effect.Item("treasure-chest")); win.Add(Effect.Fact(FactKinds.NpcWronged, b.Cast(Role.Target))); break;
                case Pattern.Sabotage: win.Add(Effect.Fact("faction.sabotaged", loc.Id, t.Opponent.ToString())); break;
                case Pattern.BountyHunt: win.Add(Effect.Fact(Law.LawFacts.BountyClaimed, t.Subject)); if (!t.Subject.StartsWith("client:")) win.Add(Effect.Kill(t.Subject)); break;
            }
            b.Outcome("success", "[Missão cumprida.|Feito.|O teu nome corre pelos portos.] {giver} paga o combinado.", win.ToArray());

            // an alternative ending where the player sells out the giver to the other side
            if (t.Opponent != t.Party)
                b.Outcome("sellout", "Vendeste {giver} a {opp}. [Pagam bem, mas a Irmandade não esquece.|O ouro é bom; a fama nem tanto.]",
                    StepBuilder.Pay(0.7f), Effect.Esteem(t.Opponent, 10), Effect.Esteem(t.Party, -25), Effect.Fact(FactKinds.NpcWronged, b.Cast(Role.Giver)));

            if (p == Pattern.CaptainDuel)
                b.Outcome("alliance", "{rival} junta-se à tua frota como capitão.", Effect.Fame(5), Effect.Fact("crew.joined", b.Cast(Role.Rival)));

            b.Outcome("failed", "[Correu mal.|Falhaste.] {giver} não vai esquecer.", Effect.Esteem(t.Party, -6));
        }

        // targets must match the place named in the text, which the generator picked into Vars
        static string IdOf(StepBuilder b, WorldContext ctx, string varKey, Location near)
        {
            if (b.Vars.TryGetValue(varKey, out var name))
                foreach (var l in ctx.Locations) if (l.Name == name) return l.Id;
            return near.Id;
        }
    }
}
