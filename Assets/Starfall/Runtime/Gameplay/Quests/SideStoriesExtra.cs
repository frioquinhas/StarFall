// Four more side stories (chains 17 to 20): a star circus with an escaped beast, the ghost of a shipwright who
// haunts a station forge, an island that walks between worlds, and a Crown prince who wants to turn pirate.
using System.Collections.Generic;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Quests
{
    public sealed partial class SideStories
    {
        void ExtraChains() { Circus(); ForgeGhost(); WalkingIsland(); CrownPrince(); }

        // ---------- 17. O Circo das Sete Luas ----------
        void Circus()
        {
            var master = Npc("npc:side:mestre-lantejoula", "Mestre Lantejoula", "Dono de Circo", Faction.Livre);
            var tamer = Npc("npc:side:zara-chicote", "Zara Chicote-Mudo", "Domadora", Faction.Livre);
            Location port = Place(LocationKind.FloatingPort, LocationKind.Station), wild = Place(LocationKind.Planet, LocationKind.Moon), belt = Place(LocationKind.AsteroidBelt, LocationKind.Wreck, LocationKind.Nebula);
            var v = new Dictionary<string, string> { ["master"] = master.Title + " " + master.Name, ["tamer"] = tamer.Title + " " + tamer.Name, ["port"] = port.Name, ["wild"] = wild.Name, ["belt"] = belt.Name };
            var c = Chain("circo", "O Circo das Sete Luas", "Um circo voador chegou ao sistema. Dizem que a estrela do espetáculo fugiu na primeira noite.",
                (j, s) => s.Fame >= 5);

            var b = Q(c, "1", "A Fera Fugiu", "{master} perdeu a atração principal: um grifo-de-cometa que fugiu para {wild}. Paga bem, mas quer o bicho vivo.", wild, Faction.Livre, Faction.Livre, 2500, 2, v);
            b.Step(b.O(GoTo, "Aterrar em {wild}", loc: wild.Id));
            b.Step(b.O(Scan, "Seguir o rasto de penas a arder", "comet-griffin", count: 2, a: Approach.Stealth));
            b.Step(b.O(Talk, "Acalmar o grifo com a canção que {tamer} te ensinou", "comet-griffin", a: Approach.Talk),
                   b.O(Defeat, "Atordoar o grifo à força", "comet-griffin", count: 1));
            b.Outcome("success", "O grifo volta ao circo. {tamer} olha para ele como quem olha para um preso.", StepBuilder.Pay(1), Effect.Fame(2));
            Fail(b);

            b = Q(c, "2", "Os Credores", "Os credores de {master} cercaram o circo em {port}. Se não pagar, levam os animais para uma arena em {belt}.", port, Faction.Livre, Faction.Livre, 3000, 3, v);
            b.Step(b.O(Talk, "Negociar com os credores em {port}", "creditors", port.Id, Approach.Talk),
                   b.O(Defeat, "Mostrar aos credores que o circo tem amigos", "creditors", port.Id, count: 3));
            b.Step(b.O(Defend, "Proteger o espetáculo da noite", "circus", port.Id, count: 2));
            b.Outcome("success", "O espetáculo enche. Os credores recebem e vão embora a resmungar.", StepBuilder.Pay(1), Effect.Esteem(Faction.Livre, 4));
            Fail(b);

            b = Q(c, "3", "A Última Função", "{tamer} quer libertar todos os animais no último espetáculo. {master} diz que sem eles o circo morre.", belt, Faction.Livre, Faction.Livre, 6000, 3, v);
            b.Step(b.O(GoTo, "Levar o circo a {belt}", loc: belt.Id));
            b.Step(b.O(Choose, "Libertar os animais ou salvar o circo", tamer.Id));
            b.Outcome("free", "Grifos, baleias de gás e serpentes de luz espalham-se pelo céu. {tamer} junta-se à tua tripulação para cuidar dos que ficam.",
                StepBuilder.Pay(1), Effect.Fame(5), Effect.Fact("crew.joined", tamer.Id), Effect.Fact(FactKinds.NpcWronged, master.Id));
            b.Outcome("show", "O circo sobrevive e põe o teu nome no cartaz. {tamer} desaparece nessa noite.",
                StepBuilder.Pay(2f), Effect.Fame(3), Effect.Esteem(Faction.Livre, 5));
            Fail(b);
        }

        // ---------- 18. O Fantasma da Forja ----------
        void ForgeGhost()
        {
            var ghost = Npc("npc:side:mestra-bigorna", "Mestra Bigorna", "Construtora de Navios", Faction.Companhia);
            var heir = Npc("npc:side:caio-bigorna", "Caio Bigorna", "Engenheiro", Faction.Companhia);
            Location station = Place(LocationKind.Station, LocationKind.FloatingPort), mine = Place(LocationKind.AsteroidBelt, LocationKind.Moon), ruin = Place(LocationKind.Ruin, LocationKind.Wreck);
            var v = new Dictionary<string, string> { ["ghost"] = ghost.Title + " " + ghost.Name, ["heir"] = heir.Title + " " + heir.Name, ["station"] = station.Name, ["mine"] = mine.Name, ["ruin"] = ruin.Name };
            var c = Chain("forja", "O Fantasma da Forja", "Os estivadores de {station} recusam o turno da noite: a forja acende-se sozinha e martela até de manhã.".Replace("{station}", station.Name),
                (j, s) => Did(j, StoryIds.Act1));

            var b = Q(c, "1", "Marteladas à Meia-Noite", "{heir} jura que o fantasma na forja de {station} é a mãe, {ghost}, morta num acidente que ninguém investigou.", station, Faction.Livre, Faction.Companhia, 3000, 2, v);
            b.Step(b.O(Talk, "Ouvir {heir} em {station}", heir.Id, station.Id, Approach.Talk));
            b.Step(b.O(Scan, "Passar a noite na forja", "forge-ghost", station.Id, Approach.Stealth, 3));
            b.Outcome("success", "O fantasma escreve na fuligem: “{mine}. Não foi acidente.”", StepBuilder.Pay(1), Effect.Fact("lore.found", "fantasma-da-forja"));
            Fail(b);

            b = Q(c, "2", "O Livro de Turnos", "Em {mine} está o livro de turnos do dia do acidente. A Companhia quer que continue perdido.", mine, Faction.Livre, Faction.Companhia, 3500, 3, v);
            b.Step(b.O(GoTo, "Chegar a {mine}", loc: mine.Id));
            b.Step(b.O(Retrieve, "Encontrar o livro de turnos", "shift-ledger", a: Approach.Stealth),
                   b.O(Defeat, "Arrancar o livro aos guardas da Companhia", "company-guards", count: 3));
            b.Outcome("success", "O livro mostra quem mandou cortar os cabos da grua: um diretor que hoje manda em {ruin}.", StepBuilder.Pay(1), Effect.Esteem(Faction.Companhia, -5));
            Fail(b);

            b = Q(c, "3", "A Última Peça", "O diretor esconde-se em {ruin}. {ghost} só descansa quando o navio que deixou a meio estiver acabado.", ruin, Faction.Livre, Faction.Companhia, 7000, 4, v);
            b.Step(b.O(GoTo, "Ir a {ruin}", loc: ruin.Id));
            b.Step(b.O(Defeat, "Enfrentar o diretor e os seus guarda-costas", "director-guards", count: 4),
                   b.O(Retrieve, "Roubar-lhe a confissão assinada", "confession", a: Approach.Stealth));
            b.Step(b.O(Deliver, "Levar a última peça à forja em {station}", "keel-piece", station.Id));
            b.Outcome("success", "A forja apaga-se. No cais está um navio novo, com o teu nome gravado na quilha. {heir} junta-se à tripulação.",
                StepBuilder.Pay(1), Effect.Fame(6), Effect.Fact("crew.joined", heir.Id), Effect.Item("legendary-bigorna-keel"));
            Fail(b);
        }

        // ---------- 19. A Ilha que Anda ----------
        void WalkingIsland()
        {
            var sage = Npc("npc:side:avo-raiz", "Avó Raiz", "Curandeira", Faction.Livre);
            Location a = Place(LocationKind.Planet, LocationKind.Moon), bl = Place(LocationKind.Nebula, LocationKind.AsteroidBelt), cz = Place(LocationKind.Planet, LocationKind.Moon, LocationKind.Ruin);
            var v = new Dictionary<string, string> { ["sage"] = sage.Title + " " + sage.Name, ["a"] = a.Name, ["b"] = bl.Name, ["c"] = cz.Name };
            var c = Chain("ilha", "A Ilha que Anda", "Há uma ilha de pedra e floresta que flutua entre os mundos. Ninguém a vê duas vezes no mesmo sítio.",
                (j, s) => s.Fame >= 25);

            var b = Q(c, "1", "Pegadas de Montanha", "{sage} vive nas costas de uma criatura do tamanho de uma ilha. A ilha está doente e só passa por {a} esta semana.", a, Faction.Livre, Faction.Livre, 4000, 3, v);
            b.Step(b.O(GoTo, "Apanhar a ilha em {a}", loc: a.Id));
            b.Step(b.O(Talk, "Encontrar {sage} entre as raízes", sage.Id, a.Id, Approach.Talk));
            b.Step(b.O(Retrieve, "Colher seiva das feridas da ilha", "island-sap", count: 3));
            b.Outcome("success", "A seiva está negra. {sage} diz que alguém anda a perfurar a ilha por dentro.", StepBuilder.Pay(1));
            Fail(b);

            b = Q(c, "2", "Os Perfuradores", "Mineiros sem bandeira abriram túneis na ilha quando ela passou por {b}. Querem o coração dela, um cristal do tamanho de um navio.", bl, Faction.Livre, Faction.Livre, 5000, 4, v);
            b.Step(b.O(GoTo, "Chegar a {b}", loc: bl.Id));
            b.Step(b.O(Defeat, "Expulsar os perfuradores", "drillers", count: 5),
                   b.O(Talk, "Convencer os perfuradores de que a ilha está viva", "drillers", a: Approach.Talk));
            b.Outcome("success", "Os túneis ficam vazios. A ilha estremece, como quem respira fundo.", StepBuilder.Pay(1), Effect.Fame(3));
            Fail(b);

            b = Q(c, "3", "O Coração da Ilha", "A ilha vai pousar em {c} para morrer ou para sarar. O cristal do coração vale uma frota; sem ele, a ilha nunca mais anda.", cz, Faction.Livre, Faction.Livre, 9000, 5, v);
            b.Step(b.O(GoTo, "Seguir a ilha até {c}", loc: cz.Id));
            b.Step(b.O(Defend, "Guardar a ilha enquanto sara", "island", cz.Id, count: 3));
            b.Step(b.O(Choose, "Deixar a ilha viver ou levar o coração", sage.Id));
            b.Outcome("protect", "A ilha levanta-se e parte, a cantar com uma voz de terramoto. Às vezes, quando estás perdido, aparece ao longe a mostrar o caminho.",
                StepBuilder.Pay(1), Effect.Fame(8), Effect.Esteem(Faction.Livre, 10), Effect.Fact("lore.found", "ilha-que-anda"), Effect.Fact("crew.joined", sage.Id));
            b.Outcome("claim", "O coração da ilha brilha no teu porão. A floresta seca em minutos e {sage} fica a olhar para ti até levantares voo.",
                StepBuilder.Pay(3f), Effect.Item("legendary-island-heart"), Effect.Fact(FactKinds.NpcWronged, sage.Id));
            Fail(b);
        }

        // ---------- 20. Sangue de Coroa ----------
        void CrownPrince()
        {
            var prince = Npc("npc:side:principe-tomas", "Tomás de Valcastelo", "Príncipe", Faction.Coroa);
            var guard = Npc("npc:side:capita-ferraz", "Capitã Ferraz", "Guarda Real", Faction.Coroa);
            Location palace = Place(LocationKind.Station, LocationKind.Planet), port = Place(LocationKind.FloatingPort, LocationKind.Station), hide = Place(LocationKind.Nebula, LocationKind.Ruin, LocationKind.Wreck);
            var v = new Dictionary<string, string> { ["prince"] = prince.Title + " " + prince.Name, ["guard"] = guard.Title + " " + guard.Name, ["palace"] = palace.Name, ["port"] = port.Name, ["hide"] = hide.Name };
            var c = Chain("principe", "Sangue de Coroa", "Um rapaz de mãos finas anda pelas tavernas a perguntar como se entra na Irmandade. Diz que se chama Tomás.",
                (j, s) => s.Fame >= 30);

            var b = Q(c, "1", "O Príncipe nas Tavernas", "{prince} quer fugir da Coroa e ser pirata. Primeiro tens de o tirar de {palace} sem que a guarda perceba.", palace, Faction.Irmandade, Faction.Coroa, 4000, 3, v);
            b.Step(b.O(GoTo, "Chegar a {palace}", loc: palace.Id));
            b.Step(b.O(Talk, "Fazer passar {prince} por grumete", prince.Id, palace.Id, Approach.Talk),
                   b.O(Escape, "Fugir com ele debaixo de fogo", "royal-guard", palace.Id));
            b.Outcome("success", "{prince} vomita na primeira manobra e ri-se como uma criança. A Coroa ainda não sabe.", StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -5));
            Fail(b);

            b = Q(c, "2", "A Guarda Real", "{guard} segue-vos. Não quer o príncipe morto, quer-te a ti enforcado. O rapaz está escondido em {port}.", port, Faction.Irmandade, Faction.Coroa, 5000, 4, v);
            b.Step(b.O(Defend, "Proteger {prince} em {port}", prince.Id, port.Id, count: 2));
            b.Step(b.O(Defeat, "Derrotar os homens de {guard}", "royal-guard", count: 4),
                   b.O(Talk, "Convencer {guard} de que o príncipe escolheu", guard.Id, a: Approach.Talk));
            b.Outcome("success", "{guard} recua, mas deixa um aviso: o rei paga o que for preciso para ter o filho de volta.", StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 6));
            Fail(b);

            b = Q(c, "3", "O Resgate", "O rei oferece um resgate que comprava um planeta. {prince} pede-te para não o venderes. Encontro final em {hide}.", hide, Faction.Irmandade, Faction.Coroa, 8000, 4, v);
            b.Step(b.O(GoTo, "Ir ao encontro em {hide}", loc: hide.Id));
            b.Step(b.O(Choose, "Proteger o príncipe ou vendê-lo ao rei", prince.Id));
            b.Outcome("protect", "Afundas o navio do resgate. {prince} queima a coroa ao pé do mastro e jura pela Irmandade. É o pior marinheiro que já tiveste, e o mais leal.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 15), Effect.Esteem(Faction.Coroa, -25), Effect.Fame(8), Effect.Fact("crew.joined", prince.Id));
            b.Outcome("ransom", "O rei paga e o príncipe volta para o palácio de olhos no chão. A Coroa perdoa-te uma parte dos crimes; a Irmandade não esquece.",
                StepBuilder.Pay(4f), Effect.Esteem(Faction.Coroa, 20), Effect.Esteem(Faction.Irmandade, -20), Effect.Fact(FactKinds.NpcWronged, prince.Id));
            Fail(b);
        }
    }
}
