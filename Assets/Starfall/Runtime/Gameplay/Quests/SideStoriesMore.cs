// Eight more hand-written side stories (chains 9 to 16), for the mid and late game: a rum war, a lighthouse for
// lost souls, the admiral's daughter, a nebula race, a miners' strike, a black-market heist, a hunter who hunts
// hunters, and an epilogue that opens after any ending of the main story.
using System.Collections.Generic;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Quests
{
    public sealed partial class SideStories
    {
        // ---------- 9. A Guerra do Rum (choose a side in a trade war) ----------
        void RumWar()
        {
            var dona = Npc("npc:side:dona-branca", "Dona Branca Alambique", "Destiladora", Faction.Irmandade);
            var feitor = Npc("npc:side:feitor-salgado", "Feitor Salgado", "Inspetor", Faction.Companhia);
            Location port = Place(LocationKind.FloatingPort, LocationKind.Station), farm = Place(LocationKind.Planet, LocationKind.Moon), depot = Place(LocationKind.Station, LocationKind.AsteroidBelt);
            var v = new Dictionary<string, string> { ["dona"] = dona.Title + " " + dona.Name, ["feitor"] = feitor.Title + " " + feitor.Name, ["port"] = port.Name, ["farm"] = farm.Name, ["depot"] = depot.Name };
            var c = Chain("rum", "A Guerra do Rum", "A Companhia quer o monopólio do rum estelar. Os piratas dizem que preferem morrer secos.",
                (j, s) => s.Fame >= 15);

            var b = Q(c, "1", "Cana-de-Estrela", "{dona} faz o melhor rum do sistema com cana que só cresce em {farm}. A Companhia queimou-lhe a última colheita.", farm, Faction.Irmandade, Faction.Companhia, 2500, 2, v);
            b.Step(b.O(GoTo, "Aterrar em {farm}", loc: farm.Id));
            b.Step(b.O(Retrieve, "Colher cana-de-estrela", "star-cane", count: 4));
            b.Step(b.O(Defeat, "Afastar os capatazes da Companhia", "company-guards", count: 3),
                   b.O(Escape, "Fugir com a colheita antes que cheguem", "company-guards", a: Approach.Stealth));
            b.Outcome("success", "A destilaria volta a fumegar. {dona} enche-te o porão de garrafas.", StepBuilder.Pay(1), Effect.Item("contraband-1"), Effect.Esteem(Faction.Irmandade, 5));
            Fail(b);

            b = Q(c, "2", "O Inspetor", "{feitor} chega a {port} com uma lei nova: rum só com selo da Companhia. Quem o tiver sem selo vai para as minas.", port, Faction.Irmandade, Faction.Companhia, 3000, 3, v);
            b.Step(b.O(Talk, "Ouvir o plano de {dona} em {port}", dona.Id, port.Id, Approach.Talk));
            b.Step(b.O(Retrieve, "Roubar os selos oficiais do depósito em {depot}", "company-seals", depot.Id, Approach.Stealth),
                   b.O(Talk, "Subornar um escrivão para falsificar selos", "clerk", depot.Id, Approach.Talk));
            b.Outcome("success", "Rum pirata com selo da Companhia. {feitor} fica furioso e sem provas.", StepBuilder.Pay(1), Effect.Esteem(Faction.Companhia, -6));
            Fail(b);

            b = Q(c, "3", "Última Rodada", "{feitor} oferece-te uma fortuna para lhe entregares a destilaria. {dona} confia em ti.", depot, Faction.Irmandade, Faction.Companhia, 6500, 4, v);
            b.Step(b.O(GoTo, "Ir ao encontro em {depot}", loc: depot.Id));
            b.Step(b.O(Choose, "Defender a destilaria ou vendê-la à Companhia", dona.Id));
            b.Outcome("protect", "Afundaste a escolta de {feitor}. O rum continua livre e o teu nome está em todos os rótulos.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 15), Effect.Esteem(Faction.Companhia, -15), Effect.Fame(5), Effect.Kill(feitor.Id));
            b.Outcome("betray", "Vendeste a destilaria. Ficaste rico; nas tavernas ninguém te serve um copo.",
                StepBuilder.Pay(2.5f), Effect.Esteem(Faction.Companhia, 15), Effect.Esteem(Faction.Irmandade, -20), Effect.Fact(FactKinds.NpcWronged, dona.Id));
            Fail(b);
        }

        // ---------- 10. O Farol das Almas (mystery, Vélari lore) ----------
        void Lighthouse()
        {
            var keeper = Npc("npc:side:ilidio", "Ilídio Pavio", "Faroleiro", Faction.Livre);
            Location neb = Place(LocationKind.Nebula), wreck = Place(LocationKind.Wreck, LocationKind.AsteroidBelt, LocationKind.Ruin), ruin = Place(LocationKind.Ruin, LocationKind.Planet);
            var v = new Dictionary<string, string> { ["keeper"] = keeper.Title + " " + keeper.Name, ["neb"] = neb.Name, ["wreck"] = wreck.Name, ["ruin"] = ruin.Name };
            var c = Chain("farol", "O Farol das Almas", "Há um farol aceso no meio de {neb}. Ninguém sabe quem o mantém nem para quem brilha.".Replace("{neb}", neb.Name),
                (j, s) => Did(j, StoryIds.Act1));

            var b = Q(c, "1", "A Luz na Névoa", "Dentro de {neb} há um farol de pedra Vélari. {keeper} diz que guia navios que já afundaram.", neb, Faction.Livre, Faction.Livre, 3000, 2, v);
            b.Step(b.O(GoTo, "Encontrar o farol em {neb}", loc: neb.Id));
            b.Step(b.O(Talk, "Falar com {keeper}", keeper.Id, a: Approach.Talk));
            b.Step(b.O(Scan, "Observar os navios fantasma que passam", "ghost-ships", count: 2, a: Approach.Stealth));
            b.Outcome("success", "Os navios fantasma seguem a luz para um sítio que não aparece nos mapas: {wreck}.", StepBuilder.Pay(1), Effect.Fact("lore.found", "farol-das-almas"));
            Fail(b);

            b = Q(c, "2", "O Cemitério de Velas", "Em {wreck} os navios fantasma pousam como pássaros. Um deles ainda tem tripulação viva, presa no tempo.", wreck, Faction.Livre, Faction.Livre, 3500, 3, v);
            b.Step(b.O(GoTo, "Chegar a {wreck}", loc: wreck.Id));
            b.Step(b.O(Board, "Abordar o navio preso no tempo", "time-ship"));
            b.Step(b.O(Retrieve, "Recolher o diário de bordo", "time-log"));
            b.Step(b.O(Defeat, "Calar os ecos que não querem que saias", "echoes", count: 3),
                   b.O(Escape, "Fugir antes que o tempo te prenda também", "echoes"));
            b.Outcome("success", "O diário fala de uma lente Vélari em {ruin} que acende o farol. Sem ela, a luz apaga-se para sempre.", StepBuilder.Pay(1), Effect.Item("time-log"));
            Fail(b);

            b = Q(c, "3", "Acender ou Apagar", "A lente está em {ruin}. Acender o farol liberta as almas; apagá-lo dá-te o poder de chamar os navios fantasma.", ruin, Faction.Livre, Faction.Livre, 7000, 4, v);
            b.Step(b.O(GoTo, "Explorar {ruin}", loc: ruin.Id));
            b.Step(b.O(Retrieve, "Encontrar a lente Vélari", "velari-lens"));
            b.Step(b.O(Choose, "Libertar as almas ou ficar com a lente", keeper.Id));
            b.Outcome("free", "O farol brilha como um sol pequeno e os navios fantasma partem em paz. {keeper} sorri pela primeira vez em cem anos.",
                StepBuilder.Pay(1), Effect.Fame(6), Effect.Esteem(Faction.Livre, 10), Effect.Fact("crew.joined", keeper.Id), Effect.Fact("lore.found", "almas-livres"));
            b.Outcome("keep", "Ficaste com a lente. Agora, quando a ergues, velas cinzentas aparecem no horizonte e esperam ordens.",
                StepBuilder.Pay(1.5f), Effect.Item("legendary-velari-lens"), Effect.Fame(8), Effect.Fact(FactKinds.NpcWronged, keeper.Id));
            Fail(b);
        }

        // ---------- 11. A Filha do Almirante ----------
        void AdmiralsDaughter()
        {
            var aurea = Npc("npc:side:aurea-kade", "Áurea Kade", "Tenente", Faction.Coroa);
            Location station = Place(LocationKind.Station, LocationKind.FloatingPort), prison = Place(LocationKind.Moon, LocationKind.Planet), meet = Place(LocationKind.AsteroidBelt, LocationKind.Nebula);
            var v = new Dictionary<string, string> { ["aurea"] = aurea.Title + " " + aurea.Name, ["station"] = station.Name, ["prison"] = prison.Name, ["meet"] = meet.Name };
            var c = Chain("filha", "A Filha do Almirante", "Corre o boato de que a filha do Almirante Kade odeia o pai mais do que os piratas o odeiam.",
                (j, s) => Did(j, StoryIds.Act1) && s.Fame >= 25);

            var b = Q(c, "1", "Uma Mensagem Cifrada", "Uma mensagem cifrada chega à tua nave: \"Sei o que o meu pai quer fazer com o astrolábio. Encontra-me em {station}. — A.\"", station, Faction.Irmandade, Faction.Coroa, 3500, 3, v);
            b.Step(b.O(GoTo, "Ir a {station} sem ser visto", loc: station.Id));
            b.Step(b.O(Talk, "Encontrar {aurea} às escondidas", aurea.Id, a: Approach.Stealth));
            b.Outcome("success", "{aurea} entrega-te os horários da frota do pai. Pede uma coisa em troca: tirar a mãe dela da prisão de {prison}.", StepBuilder.Pay(1), Effect.Item("fleet-schedules"));
            Fail(b);

            b = Q(c, "2", "A Prisão de {prison}", "A mãe de Áurea foi presa pelo próprio marido por traição. A prisão de {prison} é uma fortaleza.", prison, Faction.Livre, Faction.Coroa, 5000, 4, v);
            b.Step(b.O(GoTo, "Aterrar perto de {prison}", loc: prison.Id));
            b.Step(b.O(Defeat, "Abrir caminho pelos guardas", "prison-guards", count: 4),
                   b.O(Scan, "Estudar as rondas e entrar às escuras", "guard-rounds", count: 2, a: Approach.Stealth));
            b.Step(b.O(Escape, "Fugir com a prisioneira", "prison"));
            b.Outcome("success", "Mãe e filha abraçam-se no teu convés. A Coroa vai pôr a tua cara em todos os cartazes.", StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -15), Effect.Esteem(Faction.Livre, 8));
            Fail(b);

            b = Q(c, "3", "Sangue do Mesmo Sangue", "Kade sabe tudo. Oferece perdão total se lhe devolveres a filha em {meet}.", meet, Faction.Livre, Faction.Coroa, 8000, 5, v);
            b.Step(b.O(GoTo, "Ir ao encontro em {meet}", loc: meet.Id));
            b.Step(b.O(Choose, "Proteger Áurea ou entregá-la ao pai", aurea.Id));
            b.Outcome("protect", "Recusaste. {aurea} assume o leme da tua segunda nave e jura derrubar o pai contigo.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -20), Effect.Fame(8), Effect.Fact("crew.joined", aurea.Id), Effect.Fact("story.ally", "aurea"));
            b.Outcome("betray", "Entregaste-a. Kade cumpre a palavra: o teu registo fica limpo. O olhar dela vai perseguir-te.",
                StepBuilder.Pay(2), Effect.Esteem(Faction.Coroa, 30), Effect.Fact(FactKinds.NpcWronged, aurea.Id));
            Fail(b);
        }

        // ---------- 12. A Corrida das Nebulosas (reward: a racing sloop) ----------
        void NebulaRace()
        {
            var bookie = Npc("npc:side:zeferino", "Zeferino Aposta-Tudo", "Agenciador", Faction.Irmandade);
            var rival = Npc("npc:side:lince", "Capitã Lince", "Corredora", Faction.Livre);
            Location port = Place(LocationKind.FloatingPort), n1 = Place(LocationKind.Nebula), n2 = Place(LocationKind.AsteroidBelt, LocationKind.Nebula), n3 = Place(LocationKind.Moon, LocationKind.Planet);
            var v = new Dictionary<string, string> { ["bookie"] = bookie.Title + " " + bookie.Name, ["rival"] = rival.Title + " " + rival.Name, ["port"] = port.Name, ["n1"] = n1.Name, ["n2"] = n2.Name, ["n3"] = n3.Name };
            var c = Chain("corrida", "A Corrida das Nebulosas", "Todos os anos os capitães mais loucos correm pelas nebulosas. Este ano o prémio é uma chalupa de corrida.",
                (j, s) => s.Fame >= 20);

            var b = Q(c, "1", "Inscrição", "{bookie} só aceita quem prove que voa. Passa por {n1} e {n2} mais depressa do que os outros.", port, Faction.Irmandade, Faction.Irmandade, 2500, 2, v);
            b.Step(b.O(Talk, "Inscrever-te com {bookie} em {port}", bookie.Id, port.Id, Approach.Talk));
            b.Step(b.O(GoTo, "Passar por {n1}", loc: n1.Id));
            b.Step(b.O(GoTo, "Passar por {n2}", loc: n2.Id));
            b.Outcome("success", "Entraste na corrida. {rival} olha para a tua nave e ri-se.", StepBuilder.Pay(1), Effect.Fame(2));
            Fail(b);

            b = Q(c, "2", "Sabotagem", "Alguém cortou as velas de três corredores. {rival} jura que não foi ela.", n2, Faction.Livre, Faction.Irmandade, 3000, 3, v);
            b.Step(b.O(Scan, "Investigar as velas cortadas", "cut-sails", count: 2, a: Approach.Stealth));
            b.Step(b.O(Talk, "Confrontar {bookie}", bookie.Id, a: Approach.Talk),
                   b.O(Retrieve, "Encontrar as tesouras de plasma no porão de {bookie}", "plasma-shears", a: Approach.Stealth));
            b.Outcome("success", "Era {bookie}, que apostou contra todos. {rival} passa a respeitar-te.", StepBuilder.Pay(1), Effect.Fact(FactKinds.NpcWronged, bookie.Id));
            Fail(b);

            b = Q(c, "3", "A Grande Corrida", "Partida em {n1}, viragem em {n2}, meta em {n3}. Só {rival} está ao teu nível.", n3, Faction.Livre, Faction.Livre, 6000, 4, v);
            b.Step(b.O(GoTo, "Partida: {n1}", loc: n1.Id));
            b.Step(b.O(GoTo, "Viragem: {n2}", loc: n2.Id));
            b.Step(b.O(GoTo, "Meta: {n3}", loc: n3.Id));
            b.Outcome("success", "Ganhaste a Grande Corrida por um casco. {rival} oferece-te a mão e uma chalupa de corrida.",
                StepBuilder.Pay(1), Effect.Fame(10), new Effect { Kind = EffectKind.ShipReward, Key = "race-sloop", Value = "Chalupa|Lince Dourado" });
            Fail(b);
        }

        // ---------- 13. Os Mineiros de Ferro-Estelar (rebellion) ----------
        void Miners()
        {
            var lider = Npc("npc:side:custodia", "Custódia Picareta", "Mineira", Faction.Livre);
            var gerente = Npc("npc:side:gerente-orvalho", "Gerente Orvalho", "Administrador", Faction.Companhia);
            Location belt = Place(LocationKind.AsteroidBelt), station = Place(LocationKind.Station), moon = Place(LocationKind.Moon, LocationKind.Planet);
            var v = new Dictionary<string, string> { ["lider"] = lider.Title + " " + lider.Name, ["gerente"] = gerente.Title + " " + gerente.Name, ["belt"] = belt.Name, ["station"] = station.Name, ["moon"] = moon.Name };
            var c = Chain("mineiros", "Os Mineiros de Ferro-Estelar", "Em {belt} os mineiros da Companhia pararam de picar pedra. Dizem que vem aí sangue.".Replace("{belt}", belt.Name),
                (j, s) => s.Esteem(Faction.Livre) >= 10 || s.Fame >= 30);

            var b = Q(c, "1", "A Greve", "{lider} lidera a greve em {belt}. A Companhia cortou-lhes o ar e a comida.", belt, Faction.Livre, Faction.Companhia, 3000, 2, v);
            b.Step(b.O(GoTo, "Chegar a {belt}", loc: belt.Id));
            b.Step(b.O(Deliver, "Levar rações e oxigénio aos mineiros", "supplies", belt.Id));
            b.Outcome("success", "Os mineiros aguentam mais uma semana. {lider} pede mais: armas.", StepBuilder.Pay(1), Effect.Esteem(Faction.Livre, 6));
            Fail(b);

            b = Q(c, "2", "Picaretas e Blasters", "A Companhia guarda armas em {station}. Se os mineiros as tiverem, a greve vira revolta.", station, Faction.Livre, Faction.Companhia, 4000, 3, v);
            b.Step(b.O(GoTo, "Chegar a {station}", loc: station.Id));
            b.Step(b.O(Retrieve, "Roubar caixas de blasters do arsenal", "arms-crates", count: 3, a: Approach.Stealth),
                   b.O(Defeat, "Tomar o arsenal à força", "arsenal-guards", count: 4));
            b.Step(b.O(Deliver, "Entregar as armas em {belt}", "arms-crates", belt.Id));
            b.Outcome("success", "Os mineiros estão armados. {gerente} chama a frota.", StepBuilder.Pay(1), Effect.Esteem(Faction.Companhia, -10));
            Fail(b);

            b = Q(c, "3", "A Cintura Livre", "A frota de {gerente} cerca {belt}. É agora que se ganha ou se perde.", belt, Faction.Livre, Faction.Companhia, 8000, 5, v);
            b.Step(b.O(Defend, "Defender as minas durante o cerco", "siege", belt.Id, count: 3));
            b.Step(b.O(Defeat, "Afundar a nave-almirante de {gerente}", gerente.Id),
                   b.O(Talk, "Convencer {gerente} a render-se", gerente.Id, a: Approach.Talk));
            b.Outcome("success", "{belt} é livre. Os mineiros dão o teu nome ao veio mais rico.",
                StepBuilder.Pay(1), Effect.Fact(FactKinds.ColonyFreed, belt.Id), Effect.Esteem(Faction.Livre, 20), Effect.Esteem(Faction.Companhia, -15), Effect.Fame(8), Effect.Item("salvage-crate"));
            Fail(b);
        }

        // ---------- 14. O Mercado Negro de Vaharim (heist) ----------
        void BlackMarket()
        {
            var fence = Npc("npc:side:mirela", "Mirela Sete-Chaves", "Receptadora", Faction.Irmandade);
            var leiloeiro = Npc("npc:side:baltasar", "Baltasar Martelo", "Leiloeiro", Faction.Companhia);
            Location market = Place(LocationKind.FloatingPort, LocationKind.Station), vault = Place(LocationKind.Ruin, LocationKind.Wreck, LocationKind.Moon), hide = Place(LocationKind.Nebula, LocationKind.AsteroidBelt);
            var v = new Dictionary<string, string> { ["fence"] = fence.Title + " " + fence.Name, ["leil"] = leiloeiro.Title + " " + leiloeiro.Name, ["market"] = market.Name, ["vault"] = vault.Name, ["hide"] = hide.Name };
            var c = Chain("mercado", "O Mercado Negro de Vaharim", "Diz-se que no leilão secreto de {market} vai ser vendida a coroa do último rei Vaharim.".Replace("{market}", market.Name),
                (j, s) => s.Fame >= 35);

            var b = Q(c, "1", "Convite Falso", "{fence} quer a coroa Vaharim. Primeiro, precisas de um convite para o leilão.", market, Faction.Irmandade, Faction.Companhia, 3000, 3, v);
            b.Step(b.O(Talk, "Ouvir o plano de {fence}", fence.Id, a: Approach.Talk));
            b.Step(b.O(Retrieve, "Roubar um convite a um colecionador", "invite", a: Approach.Stealth),
                   b.O(Defeat, "Tirar o convite a um colecionador à força", "collector"));
            b.Outcome("success", "Tens o convite. {fence} desenha-te a planta do cofre de {vault}.", StepBuilder.Pay(1));
            Fail(b);

            b = Q(c, "2", "O Leilão", "O leilão de {leil} é em {market}. A coroa está em exposição só por uma noite.", market, Faction.Irmandade, Faction.Companhia, 4500, 4, v);
            b.Step(b.O(GoTo, "Entrar no leilão em {market}", loc: market.Id));
            b.Step(b.O(Scan, "Estudar os guardas e a coroa", "auction", count: 2, a: Approach.Stealth));
            b.Step(b.O(Retrieve, "Trocar a coroa por uma falsa", "vaharim-crown", a: Approach.Stealth),
                   b.O(Defeat, "Assaltar o leilão de blaster em punho", "auction-guards", count: 5));
            b.Step(b.O(Escape, "Fugir de {market}", "auction"));
            b.Outcome("success", "A coroa é tua. {leil} jura vingança e {fence} quer a sua parte em {hide}.", StepBuilder.Pay(1), Effect.Esteem(Faction.Companhia, -8), Effect.Fame(4));
            Fail(b);

            b = Q(c, "3", "Entre Ladrões", "Em {hide}, {fence} espera com a tripulação armada. Ninguém confia em ninguém.", hide, Faction.Irmandade, Faction.Irmandade, 9000, 4, v);
            b.Step(b.O(GoTo, "Ir ao encontro em {hide}", loc: hide.Id));
            b.Step(b.O(Choose, "Dividir com {fence} ou ficar com tudo", fence.Id));
            b.Outcome("share", "Dividiste a fortuna. {fence} passa a vender-te o melhor que lhe passa pelas mãos.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 10), Effect.Item("legendary-vaharim-crown"), Effect.Fact("crew.joined", fence.Id));
            b.Outcome("betray", "Ficaste com tudo e deixaste {fence} a flutuar numa cápsula. A Irmandade não esquece.",
                StepBuilder.Pay(2), Effect.Esteem(Faction.Irmandade, -15), Effect.Item("legendary-vaharim-crown"), Effect.Fact(FactKinds.NpcWronged, fence.Id));
            Fail(b);
        }

        // ---------- 15. O Caçador de Caçadores (late game duel) ----------
        void HunterOfHunters()
        {
            var hunter = Npc("npc:side:viuva-negra", "Graciosa Corvina, a Viúva", "Caçadora de Prémios", Faction.Companhia);
            Location w1 = Place(LocationKind.Planet, LocationKind.Moon), w2 = Place(LocationKind.Station, LocationKind.FloatingPort), arena = Place(LocationKind.Wreck, LocationKind.Ruin, LocationKind.AsteroidBelt);
            var v = new Dictionary<string, string> { ["hunter"] = hunter.Name, ["w1"] = w1.Name, ["w2"] = w2.Name, ["arena"] = arena.Name };
            var c = Chain("cacadora", "O Caçador de Caçadores", "Uma caçadora lendária aceitou um contrato com o teu nome. Nunca falhou um.",
                (j, s) => s.Fame >= 50);

            var b = Q(c, "1", "Cartas de Aviso", "{hunter} deixa-te cartas em cada porto: \"Conta os dias, capitão.\" A primeira veio de {w1}.", w1, Faction.Irmandade, Faction.Companhia, 4000, 4, v);
            b.Step(b.O(GoTo, "Seguir a pista até {w1}", loc: w1.Id));
            b.Step(b.O(Defeat, "Sobreviver à emboscada dos aprendizes dela", "hunter-apprentices", count: 4));
            b.Outcome("success", "Um aprendiz moribundo diz-te onde ela se abastece: {w2}.", StepBuilder.Pay(1), Effect.Fame(3));
            Fail(b);

            b = Q(c, "2", "Quem Caça Quem", "Em {w2} podes virar o jogo: descobrir quem pagou o contrato.", w2, Faction.Irmandade, Faction.Companhia, 5000, 4, v);
            b.Step(b.O(GoTo, "Chegar a {w2}", loc: w2.Id));
            b.Step(b.O(Scan, "Vigiar a nave de {hunter}", "hunter-ship", count: 2, a: Approach.Stealth));
            b.Step(b.O(Retrieve, "Roubar o contrato do cofre dela", "bounty-contract", a: Approach.Stealth));
            b.Outcome("success", "O contrato foi pago por alguém que conheces bem. {hunter} marca o duelo em {arena}.", StepBuilder.Pay(1), Effect.Item("bounty-contract"));
            Fail(b);

            b = Q(c, "3", "O Duelo de {arena}", "{hunter} espera-te sozinha em {arena}. Só um sai de lá.", arena, Faction.Irmandade, Faction.Companhia, 12000, 5, v);
            b.Step(b.O(GoTo, "Ir a {arena}", loc: arena.Id));
            b.Step(b.O(Defeat, "Vencer {hunter}", hunter.Id, count: 1),
                   b.O(Talk, "Mostrar-lhe quem a contratou e virá-la contra ele", hunter.Id, a: Approach.Talk));
            b.Outcome("success", "{hunter} caiu. Nenhum caçador vai aceitar o teu nome tão cedo.",
                StepBuilder.Pay(1), Effect.Kill(hunter.Id), Effect.Fame(12), Effect.Item("legendary-hunter-blaster"));
            b.Outcome("alliance", "{hunter} rasga o contrato e vai atrás de quem o pagou. Diz que um dia te devolve o favor.",
                StepBuilder.Pay(1), Effect.Fame(10), Effect.Fact("story.ally", "viuva"), Effect.Fact("crew.joined", hunter.Id));
            Fail(b);
        }

        // ---------- 16. A Última Âncora (epilogue after any ending) ----------
        void LastAnchor()
        {
            var isolda = ctx.People.TryGetValue(StoryIds.IsoldaId, out var iso) ? iso : Npc(StoryIds.IsoldaId, "Isolda Ventoforte", "Capitã", Faction.Irmandade);
            Location a1 = Place(LocationKind.Ruin, LocationKind.Planet), a2 = Place(LocationKind.Nebula), a3 = Place(LocationKind.Moon, LocationKind.Planet), a4 = Place(LocationKind.Wreck, LocationKind.AsteroidBelt);
            var v = new Dictionary<string, string> { ["isolda"] = isolda.Title + " " + isolda.Name, ["a1"] = a1.Name, ["a2"] = a2.Name, ["a3"] = a3.Name, ["a4"] = a4.Name };
            var c = Chain("ultima-ancora", "A Última Âncora", "Depois de tudo, o astrolábio ainda aponta para um sítio. Há uma Âncora que ninguém encontrou.",
                (j, s) => Did(j, StoryIds.Act3));

            var b = Q(c, "1", "O Ponteiro Teimoso", "O astrolábio gira sozinho e aponta para {a1}. {isolda} acha que é um aviso.", a1, Faction.Livre, Faction.Livre, 6000, 4, v);
            b.Step(b.O(GoTo, "Seguir o astrolábio até {a1}", loc: a1.Id));
            b.Step(b.O(Scan, "Ler as inscrições Vélari", "anchor-glyphs", count: 3, a: Approach.Stealth));
            b.Outcome("success", "As inscrições falam de uma quinta Âncora que segura o próprio céu. Fica em {a2}.", StepBuilder.Pay(1), Effect.Fact("lore.found", "quinta-ancora"));
            Fail(b);

            b = Q(c, "2", "O Céu Racha", "Em {a2} o céu tem fendas de luz. Coisas atravessam-nas.", a2, Faction.Livre, Faction.Livre, 7000, 5, v);
            b.Step(b.O(GoTo, "Entrar em {a2}", loc: a2.Id));
            b.Step(b.O(Defeat, "Destruir as criaturas que saem das fendas", "rift-beasts", count: 5));
            b.Step(b.O(Retrieve, "Recolher três fragmentos de céu", "sky-shard", count: 3));
            b.Outcome("success", "Os fragmentos mostram dois caminhos: {a3}, onde a Âncora pode ser reparada, e {a4}, onde pode ser tomada.", StepBuilder.Pay(1), Effect.Item("sky-shard"));
            Fail(b);

            b = Q(c, "3", "Os Guardiões", "Os últimos Vélari dormem em {a3} e {a4}. Acordam para quem chega.", a3, Faction.Livre, Faction.Livre, 8000, 5, v);
            b.Step(b.O(GoTo, "Acordar o guardião de {a3}", loc: a3.Id));
            b.Step(b.O(Talk, "Ouvir o último Vélari", "velari-guardian", a: Approach.Talk),
                   b.O(Defeat, "Vencer o guardião", "velari-guardian"));
            b.Step(b.O(GoTo, "Levar a resposta até {a4}", loc: a4.Id));
            b.Outcome("success", "O guardião entrega-te a chave da última Âncora. A decisão final é tua.", StepBuilder.Pay(1), Effect.Item("velari-key"));
            Fail(b);

            b = Q(c, "4", "A Última Âncora", "A quinta Âncora está diante de ti. Repará-la fecha o céu para sempre; tomá-la faz de ti dono das estrelas.", a4, Faction.Livre, Faction.Livre, 20000, 5, v);
            b.Step(b.O(Choose, "Reparar a Âncora ou tomá-la", "last-anchor"));
            b.Outcome("repair", "As fendas fecham-se. O céu fica inteiro e livre. {isolda} diz que és o melhor capitão que já conheceu.",
                StepBuilder.Pay(1), Effect.Fame(20), Effect.Esteem(Faction.Livre, 25), Effect.Fact("story.epilogue", "repaired"), Effect.Item("legendary-anchor-heart"));
            b.Outcome("claim", "Seguras a Âncora e as estrelas obedecem. Todos os portos baixam a bandeira quando passas.",
                StepBuilder.Pay(2), Effect.Fame(25), Effect.Fact("story.epilogue", "claimed"), Effect.Item("legendary-anchor-crown"));
            Fail(b);
        }
    }
}
