// Hand-written side stories: eight chains of three or four quests, each with its own characters, a twist and
// a lasting reward (a companion, a ship, a legendary weapon, a new hideout, a title). They unlock as the player
// grows: some after the prologue, some with fame, some with standing in a faction, some after story beats.
// Places are drawn from the universe seed, so the stories travel across each universe's own worlds.
// Together with the main story they are the hand-made backbone (roughly 25-30 hours); generated jobs and the
// living galaxy fill the space between them without end.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Quests
{
    /// <summary>What a side story's unlock condition can look at.</summary>
    public struct SideContext
    {
        public float Fame;
        public IReadOnlyDictionary<Faction, Standing> Standing;
        public float Esteem(Faction f) => Standing != null && Standing.TryGetValue(f, out var s) ? s.Esteem : 0;
    }

    public sealed class SideChain
    {
        public string Id;
        public string Title;
        public string Teaser;                                   // rumour shown when it unlocks
        public Func<PlayerJournal, SideContext, bool> Unlock;
        public readonly List<Quest> Quests = new();             // in order
    }

    public sealed partial class SideStories
    {
        readonly WorldContext ctx;
        readonly List<SideChain> chains = new();
        readonly HashSet<string> usedPlaces = new();
        Rng r;

        public IReadOnlyList<SideChain> Chains => chains;

        public SideStories(WorldContext ctx)
        {
            this.ctx = ctx;
            r = Rng.Stream(ctx.UniverseSeed, "side-stories");
            Cook(); Cartographer(); GhostShip(); Orphans(); Tournament(); Library(); Inquisitor(); Leviathan();
            RumWar(); Lighthouse(); AdmiralsDaughter(); NebulaRace(); Miners(); BlackMarket(); HunterOfHunters(); LastAnchor();
            ExtraChains();
        }

        /// <summary>The next quest of every unlocked chain the player has not finished, as fresh copies.</summary>
        public List<Quest> Available(PlayerJournal j, SideContext sc)
        {
            var res = new List<Quest>();
            foreach (var c in chains)
            {
                if (!c.Unlock(j, sc)) continue;
                foreach (var q in c.Quests)
                {
                    if (j.Completed.Contains(q.Id)) continue;
                    if (!j.Active.Exists(a => a.Id == q.Id)) res.Add(StoryCampaign.Copy(q));
                    break;   // only the next one in the chain
                }
            }
            return res;
        }

        public SideChain ChainOf(string questId) => chains.Find(c => c.Quests.Exists(q => q.Id == questId));

        // ---------- helpers ----------

        static bool Did(PlayerJournal j, string id) => j.Completed.Contains(id);

        Location Place(params LocationKind[] kinds)
        {
            var pool = ctx.OfKind(kinds).FindAll(l => !usedPlaces.Contains(l.Id));
            if (pool.Count == 0) pool = ctx.OfKind(kinds);
            if (pool.Count == 0) pool = ctx.Locations;
            var l = r.Pick(pool); usedPlaces.Add(l.Id); return l;
        }

        CastMember Npc(string id, string name, string title, Faction f)
        {
            var p = new CastMember { Id = id, Name = name, Title = title, Faction = f };
            ctx.People[id] = p;
            return p;
        }

        SideChain Chain(string id, string title, string teaser, Func<PlayerJournal, SideContext, bool> unlock)
        {
            var c = new SideChain { Id = id, Title = title, Teaser = teaser, Unlock = unlock };
            chains.Add(c);
            return c;
        }

        StepBuilder Q(SideChain c, string id, string title, string brief, Location loc, Faction party, Faction opp, int reward, int difficulty, Dictionary<string, string> vars)
        {
            var q = new Quest
            {
                Id = "side:" + c.Id + ":" + id, Seed = Rng.Hash(ctx.UniverseSeed + "|side:" + c.Id + ":" + id), Story = true, LocationId = loc.Id,
                Pattern = Pattern.LostTreasure, Difficulty = difficulty, Reward = reward,
                Tension = new Tension { Kind = TensionKind.LostTreasure, Party = party, Opponent = opp, LocationId = loc.Id }
            };
            var v = new Dictionary<string, string>(vars) { ["loc"] = loc.Name, ["system"] = ctx.SystemName };
            var b = new StepBuilder(q, new Rng(q.Seed), v);
            q.Title = TextForge.Fill(b.Rng, title, v);
            q.Briefing = TextForge.Fill(b.Rng, brief, v);
            c.Quests.Add(q);
            return b;
        }

        static void Fail(StepBuilder b, string text = "Não correu bem. Podes tentar de novo.") => b.Outcome("failed", text);

        // ---------- 1. O Cozinheiro de Ferro (companion) ----------
        void Cook()
        {
            var cook = Npc("npc:side:sabugo", "Sabugo Mão-de-Ferro", "Cozinheiro", Faction.Livre);
            var hunter = Npc("npc:side:almeida", "Duarte Almeida", "Tenente", Faction.Coroa);
            Location port = Place(LocationKind.FloatingPort, LocationKind.Station), wild = Place(LocationKind.Planet, LocationKind.Moon), wild2 = Place(LocationKind.Planet, LocationKind.Ruin);
            var v = new Dictionary<string, string> { ["cook"] = cook.Title + " " + cook.Name, ["port"] = port.Name, ["wild"] = wild.Name, ["wild2"] = wild2.Name, ["hunter"] = hunter.Title + " " + hunter.Name };
            var c = Chain("cozinheiro", "O Cozinheiro de Ferro", "Na taverna fala-se de um cozinheiro com um braço de ferro que cozinha como um deus e foge como um rato.",
                (j, s) => Did(j, StoryIds.Prologue));

            var b = Q(c, "1", "Um Guisado de Leviatã", "{cook} promete juntar-se à tua tripulação se lhe trouxeres carne de besta de {wild} e ervas-de-gás das cavernas.", wild, Faction.Livre, Faction.Livre, 2500, 2, v);
            b.Step(b.O(GoTo, "Aterrar em {wild}", loc: wild.Id));
            b.Step(b.O(Defeat, "Caçar uma besta de {wild}", "beast", count: 2));
            b.Step(b.O(Retrieve, "Colher ervas-de-gás nas cavernas", "gas-herbs", count: 3, a: Approach.Stealth));
            b.Step(b.O(Deliver, "Levar tudo a {cook} em {port}", "ingredients", port.Id));
            b.Outcome("success", "O guisado é uma obra-prima. {cook} junta-se à tua tripulação. A moral a bordo sobe.", StepBuilder.Pay(1), Effect.Fact("crew.joined", cook.Id), Effect.Fame(2));
            Fail(b);

            b = Q(c, "2", "O Passado de Sabugo", "Um cartaz da Coroa com a cara de {cook}: desertor da Armada. {hunter} está em {port} a fazer perguntas.", port, Faction.Livre, Faction.Coroa, 3000, 3, v);
            b.Step(b.O(Talk, "Ouvir a história de {cook}", cook.Id, a: Approach.Talk));
            b.Step(b.O(Scan, "Descobrir o que {hunter} sabe", hunter.Id, a: Approach.Stealth),
                   b.O(Talk, "Enfrentar {hunter} cara a cara", hunter.Id, a: Approach.Talk));
            b.Step(b.O(Retrieve, "Roubar o processo de deserção da nave de {hunter}", "desertion-file"));
            b.Outcome("success", "O processo arde na fornalha da cozinha. Por agora, Sabugo está a salvo.", StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -5));
            Fail(b);

            b = Q(c, "3", "Lealdade ou Ouro", "{hunter} volta com uma frota e uma proposta: entrega {cook} e a tua cabeça deixa de ter preço.", wild2, Faction.Livre, Faction.Coroa, 6000, 4, v);
            b.Step(b.O(GoTo, "Ir ao encontro em {wild2}", loc: wild2.Id));
            b.Step(b.O(Choose, "Proteger {cook} ou entregá-lo à Coroa", cook.Id));
            b.Outcome("protect", "Afundaste a nave de {hunter}. Sabugo jura servir-te até ao fim. A tripulação nunca te viu tão leal.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -20), Effect.Kill(hunter.Id), Effect.Fact("crew.loyalty", cook.Id, "max"), Effect.Fame(6));
            b.Outcome("betray", "Entregaste Sabugo. A Coroa limpa o teu registo; a tripulação olha-te de lado.",
                StepBuilder.Pay(2), Effect.Esteem(Faction.Coroa, 25), Effect.Fact("crew.left", cook.Id), Effect.Fact(FactKinds.NpcWronged, cook.Id));
            Fail(b);
        }

        // ---------- 2. A Cartógrafa Cega (new hideout) ----------
        void Cartographer()
        {
            var lia = Npc("npc:side:lia", "Lia Astrolúcida", "Cartógrafa", Faction.Livre);
            Location port = Place(LocationKind.FloatingPort, LocationKind.Station), neb = Place(LocationKind.Nebula), belt = Place(LocationKind.AsteroidBelt, LocationKind.Nebula), far = Place(LocationKind.Planet, LocationKind.Moon);
            var v = new Dictionary<string, string> { ["lia"] = lia.Title + " " + lia.Name, ["port"] = port.Name, ["neb"] = neb.Name, ["belt"] = belt.Name, ["far"] = far.Name };
            var c = Chain("cartografa", "A Cartógrafa Cega", "Uma cartógrafa cega mapeia nebulosas pelo som e procura um capitão sem medo.",
                (j, s) => s.Fame >= 10);

            var b = Q(c, "1", "Ouvir as Estrelas", "{lia} não vê, mas ouve as nebulosas cantar. Precisa de alguém que a leve ao coração de {neb} com os sensores desligados.", neb, Faction.Livre, Faction.Livre, 3000, 2, v);
            b.Step(b.O(Talk, "Levar {lia} a bordo em {port}", lia.Id, port.Id, Approach.Talk));
            b.Step(b.O(GoTo, "Entrar em {neb}", loc: neb.Id));
            b.Step(b.O(Scan, "Gravar o canto da nebulosa em três pontos", "nebula-song", count: 3, a: Approach.Stealth));
            b.Outcome("success", "{lia} desenha a primeira carta. Diz que há mais duas peças desta música.", StepBuilder.Pay(1), Effect.Item("star-chart-1"));
            Fail(b);

            b = Q(c, "2", "A Segunda Voz", "A segunda voz vem de {belt}, onde os asteroides batem uns nos outros como sinos. Há contrabandistas que não gostam de visitas.", belt, Faction.Livre, Faction.Livre, 3500, 3, v);
            b.Step(b.O(GoTo, "Chegar a {belt}", loc: belt.Id));
            b.Step(b.O(Defeat, "Afastar os contrabandistas", "smugglers", count: 2),
                   b.O(Talk, "Convencer os contrabandistas a deixar-te passar", "smugglers", a: Approach.Talk));
            b.Step(b.O(Scan, "Gravar os sinos de pedra", "belt-song", count: 2, a: Approach.Stealth));
            b.Outcome("success", "A segunda carta encaixa na primeira como uma chave.", StepBuilder.Pay(1), Effect.Item("star-chart-2"));
            Fail(b);

            b = Q(c, "3", "A Enseada Silenciosa", "Juntas, as cartas mostram uma rota que nenhuma Coroa conhece: a Enseada Silenciosa, um porto escondido perto de {far}.", far, Faction.Irmandade, Faction.Coroa, 8000, 3, v);
            b.Step(b.O(GoTo, "Seguir a rota até {far}", loc: far.Id));
            b.Step(b.O(Escape, "Atravessar a passagem estreita sem tocar nas rochas", "silent-pass"));
            b.Step(b.O(Talk, "Reclamar a Enseada como teu esconderijo", "silent-cove", a: Approach.Talk));
            b.Outcome("success", "A Enseada Silenciosa é tua: um porto seguro onde nenhum caçador te encontra. {lia} fica lá a desenhar o resto da galáxia.",
                StepBuilder.Pay(1), Effect.Fact("hideout.unlocked", "enseada-silenciosa", far.Id), Effect.Esteem(Faction.Irmandade, 10), Effect.Fame(5));
            Fail(b);
        }

        // ---------- 3. A Viúva de Âmbar (ghost ship) ----------
        void GhostShip()
        {
            var ghost = Npc("npc:side:viuva", "Capitã Benedita Âmbar", "Fantasma", Faction.Irmandade);
            Location neb = Place(LocationKind.Nebula, LocationKind.Wreck, LocationKind.AsteroidBelt), ruin = Place(LocationKind.Ruin, LocationKind.Planet), port = Place(LocationKind.FloatingPort, LocationKind.Station);
            var v = new Dictionary<string, string> { ["ghost"] = ghost.Name, ["neb"] = neb.Name, ["ruin"] = ruin.Name, ["port"] = port.Name };
            var c = Chain("viuva", "A Viúva de Âmbar", "Pescadores de gás juram ter visto um galeão de velas rasgadas a navegar sozinho, com luzes acesas.",
                (j, s) => Did(j, StoryIds.Act1));

            var b = Q(c, "1", "Luzes na Névoa", "Um galeão sem tripulação deriva em {neb}, as lanternas acesas há cem anos. Ninguém que subiu a bordo voltou igual.", neb, Faction.Livre, Faction.Livre, 3000, 3, v);
            b.Step(b.O(GoTo, "Procurar o galeão em {neb}", loc: neb.Id));
            b.Step(b.O(Board, "Saltar para o convés da Viúva de Âmbar", "ghost-ship"));
            b.Step(b.O(Scan, "Ler o diário de bordo", "ghost-log", a: Approach.Stealth));
            b.Outcome("success", "O diário fala de um baú com o coração da capitã {ghost}, escondido em {ruin}.", StepBuilder.Pay(1), Effect.Item("ghost-log"));
            Fail(b);

            b = Q(c, "2", "O Coração no Baú", "O baú de {ghost} está em {ruin}, guardado pelos que juraram protegê-lo, mesmo depois de mortos.", ruin, Faction.Livre, Faction.Livre, 5000, 4, v);
            b.Step(b.O(GoTo, "Aterrar em {ruin}", loc: ruin.Id));
            b.Step(b.O(Defeat, "Vencer a guarda espectral", "spectral-guard", count: 3),
                   b.O(Board, "Esgueirar-te entre as sentinelas", "spectral-guard", a: Approach.Stealth));
            b.Step(b.O(Retrieve, "Recolher o baú", "heart-chest"));
            b.Outcome("success", "O baú bate como um coração vivo.", StepBuilder.Pay(1), Effect.Item("heart-chest"));
            Fail(b);

            b = Q(c, "3", "Descanso ou Comando", "Com o baú nas mãos, a Viúva de Âmbar volta a ti. {ghost} pede descanso. O galeão pede um capitão.", neb, Faction.Livre, Faction.Livre, 4000, 3, v);
            b.Step(b.O(Board, "Voltar à Viúva de Âmbar", "ghost-ship"));
            b.Step(b.O(Choose, "Libertar os espíritos ou ficar com o galeão fantasma", ghost.Id));
            b.Outcome("free", "As velas rasgadas acendem-se uma última vez e a Viúva desaparece em luz. A tua tripulação nunca mais teme a névoa.",
                StepBuilder.Pay(1), Effect.Fame(8), Effect.Fact("crew.morale", "ghost-freed"), Effect.Item("amber-charm"));
            b.Outcome("claim", "A Viúva de Âmbar é tua: um galeão que navega sozinho e assusta quem o vê.",
                Effect.Fame(10), new Effect { Kind = EffectKind.ShipReward, Key = "ghost-galleon", Value = "Galeao|Viúva de Âmbar" });
            Fail(b);
        }

        // ---------- 4. Os Órfãos da Companhia (liberate a colony) ----------
        void Orphans()
        {
            var kid = Npc("npc:side:pipa", "Pipa", "Ladra", Faction.Livre);
            var boss = Npc("npc:side:gaspar", "Gaspar Contaferro", "Intendente", Faction.Companhia);
            Location mine = Place(LocationKind.Planet, LocationKind.Moon, LocationKind.AsteroidBelt), station = Place(LocationKind.Station), port = Place(LocationKind.FloatingPort, LocationKind.Station);
            var v = new Dictionary<string, string> { ["kid"] = kid.Name, ["boss"] = boss.Title + " " + boss.Name, ["mine"] = mine.Name, ["station"] = station.Name, ["port"] = port.Name };
            var c = Chain("orfaos", "Os Órfãos da Companhia", "Uma miúda chamada Pipa roubou-te a bolsa no porto. Quando a apanhas, pede ajuda em vez de perdão.",
                (j, s) => s.Esteem(Faction.Companhia) < 0 || s.Fame >= 25);

            var b = Q(c, "1", "A Bolsa e a Miúda", "{kid} roubou-te a bolsa em {port}. Diz que foi para comprar ar para os miúdos das minas de {mine}.", port, Faction.Livre, Faction.Companhia, 1500, 1, v);
            b.Step(b.O(Defeat, "Apanhar {kid} pelas vielas do porto", kid.Id),
                   b.O(Talk, "Convencer {kid} a devolver a bolsa", kid.Id, a: Approach.Talk));
            b.Step(b.O(Talk, "Ouvir a história das minas", kid.Id, a: Approach.Talk));
            b.Outcome("success", "{kid} mostra-te o caminho para {mine}.", StepBuilder.Pay(1));
            Fail(b);

            b = Q(c, "2", "Ar Engarrafado", "Nas minas de {mine}, {boss} vende o ar às crianças que trabalham para ele. Precisam de garrafas de ar e de provas.", mine, Faction.Livre, Faction.Companhia, 4000, 3, v);
            b.Step(b.O(Retrieve, "Roubar garrafas de ar a um cargueiro da Companhia", "air-tanks", count: 3));
            b.Step(b.O(Deliver, "Levar o ar às minas de {mine}", "air-tanks", mine.Id));
            b.Step(b.O(Scan, "Fotografar os livros de contas de {boss}", "ledger", a: Approach.Stealth));
            b.Outcome("success", "Os miúdos respiram. Os livros de {boss} mostram que a Companhia sabe de tudo.", StepBuilder.Pay(1), Effect.Esteem(Faction.Livre, 10), Effect.Esteem(Faction.Companhia, -10));
            Fail(b);

            b = Q(c, "3", "Correntes Partidas", "É hora de acabar com {boss}. Os mineiros estão prontos para se revoltar se lhes deres armas e uma nave.", mine, Faction.Livre, Faction.Companhia, 9000, 4, v);
            b.Step(b.O(Deliver, "Levar armas aos mineiros", "rebel-arms", mine.Id));
            b.Step(b.O(Defeat, "Tomar o posto de {boss}", boss.Id),
                   b.O(Board, "Prender {boss} enquanto dorme", boss.Id, a: Approach.Stealth));
            b.Step(b.O(Defend, "Defender {mine} da frota de {station}", "company-fleet", count: 3));
            b.Outcome("success", "{mine} é livre. {kid} pinta o teu nome na parede da mina e jura ser tua grumete.",
                StepBuilder.Pay(1), Effect.Fact(FactKinds.ColonyFreed, mine.Id, "Companhia"), Effect.Fact("crew.joined", kid.Id), Effect.Esteem(Faction.Livre, 25), Effect.Esteem(Faction.Companhia, -30), Effect.Fame(10));
            Fail(b);
        }

        // ---------- 5. O Torneio dos Mil Canhões (title) ----------
        void Tournament()
        {
            var host = Npc("npc:side:bombarda", "Velha Bombarda", "Mestre do Torneio", Faction.Irmandade);
            var champ = Npc("npc:side:campeao", "Corisco Sete-Velas", "Campeão", Faction.Irmandade);
            Location port = Place(LocationKind.FloatingPort, LocationKind.Station), belt = Place(LocationKind.AsteroidBelt, LocationKind.Nebula);
            var v = new Dictionary<string, string> { ["host"] = host.Title + " " + host.Name, ["champ"] = champ.Title + " " + champ.Name, ["port"] = port.Name, ["belt"] = belt.Name };
            var c = Chain("torneio", "O Torneio dos Mil Canhões", "Em {port} vai haver torneio: corrida, canhões e pancadaria no convés. O vencedor ganha um título que todos os piratas respeitam.",
                (j, s) => s.Esteem(Faction.Irmandade) >= 15 || s.Fame >= 30);
            c.Teaser = TextForge.Fill(r, c.Teaser, v);

            var b = Q(c, "1", "A Corrida das Rochas", "Primeira prova: atravessar {belt} mais depressa do que todos os outros capitães.", belt, Faction.Irmandade, Faction.Irmandade, 3000, 2, v);
            b.Step(b.O(GoTo, "Inscrever-te com {host} em {port}", loc: port.Id));
            b.Step(b.O(Escape, "Cruzar a meta em {belt} entre os três primeiros", "race-finish"));
            b.Outcome("success", "Chegas em segundo, atrás de {champ}. Passas à próxima prova.", StepBuilder.Pay(1), Effect.Fame(3));
            Fail(b, "Ficaste para trás. Há torneio todos os anos.");

            b = Q(c, "2", "Mil Canhões", "Segunda prova: duelo de artilharia contra alvos e contra capitães. Cada tiro conta.", port, Faction.Irmandade, Faction.Irmandade, 3500, 3, v);
            b.Step(b.O(Defeat, "Acertar nos alvos flutuantes", "targets", count: 5));
            b.Step(b.O(Defeat, "Vencer dois capitães no duelo de canhões", "duelists", count: 2));
            b.Outcome("success", "Os canhões calam-se. Só falta a final contra {champ}.", StepBuilder.Pay(1), Effect.Fame(4));
            Fail(b);

            b = Q(c, "3", "A Final no Convés", "Final: abordagem e duelo no convés contra {champ}, diante de toda a Irmandade.", port, Faction.Irmandade, Faction.Irmandade, 7000, 4, v);
            b.Step(b.O(Board, "Abordar a nave de {champ}", champ.Id));
            b.Step(b.O(Defeat, "Vencer {champ} no duelo", champ.Id),
                   b.O(Talk, "Humilhar {champ} até ele se render", champ.Id, a: Approach.Talk));
            b.Outcome("success", "Ganhas o título de Rei dos Corsários. Em qualquer porto pirata, as bebidas são por conta da casa.",
                StepBuilder.Pay(1), Effect.Fact("title.earned", "rei-dos-corsarios"), Effect.Esteem(Faction.Irmandade, 20), Effect.Fame(15), Effect.Item("champion-cutlass"));
            Fail(b);
        }

        // ---------- 6. A Biblioteca Vélari (legendary weapon) ----------
        void Library()
        {
            var scholar = Npc("npc:side:teodoro", "Teodoro Pó-de-Livro", "Sábio", Faction.Livre);
            Location r1 = Place(LocationKind.Ruin, LocationKind.Planet), r2 = Place(LocationKind.Planet, LocationKind.Moon, LocationKind.Ruin), r3 = Place(LocationKind.Nebula, LocationKind.Ruin, LocationKind.Wreck);
            var v = new Dictionary<string, string> { ["scholar"] = scholar.Title + " " + scholar.Name, ["r1"] = r1.Name, ["r2"] = r2.Name, ["r3"] = r3.Name };
            var c = Chain("biblioteca", "A Biblioteca Vélari", "Um sábio meio louco paga bem por placas de cristal Vélari. Diz que juntas contam como se forja uma lâmina de luz.",
                (j, s) => Did(j, StoryIds.Act1));

            var b = Q(c, "1", "A Primeira Placa", "{scholar} sabe de uma placa de cristal em {r1}, numa sala que só abre quando a estrela está em cima.", r1, Faction.Livre, Faction.Livre, 3000, 3, v);
            b.Step(b.O(GoTo, "Aterrar em {r1}", loc: r1.Id));
            b.Step(b.O(Scan, "Resolver o enigma da luz", "light-puzzle", count: 3, a: Approach.Stealth));
            b.Step(b.O(Retrieve, "Recolher a placa de cristal", "crystal-1"));
            b.Outcome("success", "A placa canta quando lhe tocas.", StepBuilder.Pay(1), Effect.Item("crystal-1"));
            Fail(b);

            b = Q(c, "2", "A Segunda Placa", "A segunda placa está nas mãos de um colecionador da Coroa em {r2}.", r2, Faction.Livre, Faction.Coroa, 4000, 3, v);
            b.Step(b.O(GoTo, "Chegar a {r2}", loc: r2.Id));
            b.Step(b.O(Retrieve, "Roubar a placa da galeria", "crystal-2", a: Approach.Stealth),
                   b.O(Talk, "Comprar a placa com uma história bem contada", "crystal-2", a: Approach.Talk),
                   b.O(Defeat, "Levar a placa à força", "crystal-2"));
            b.Outcome("success", "Duas placas. {scholar} chora de alegria.", StepBuilder.Pay(1), Effect.Item("crystal-2"));
            Fail(b);

            b = Q(c, "3", "A Forja de Luz", "A última placa está na forja Vélari em {r3}. Com as três, {scholar} acredita que podes forjar a Lâmina de Luz.", r3, Faction.Livre, Faction.Livre, 6000, 5, v);
            b.Step(b.O(GoTo, "Encontrar a forja em {r3}", loc: r3.Id));
            b.Step(b.O(Defeat, "Vencer o guardião da forja", "forge-guardian"));
            b.Step(b.O(Retrieve, "Forjar a Lâmina de Luz Vélari", "velari-blade"));
            b.Outcome("success", "A Lâmina de Luz Vélari acende-se na tua mão: corta cascos como papel.", StepBuilder.Pay(1), Effect.Item("legendary-velari-blade"), Effect.Fame(10));
            Fail(b);
        }

        // ---------- 7. Contas com a Coroa (nemesis) ----------
        void Inquisitor()
        {
            var vespera = Npc("npc:side:vespera", "Vespera Lâmina-Fria", "Inquisidora", Faction.Coroa);
            Location fort = Place(LocationKind.Station, LocationKind.Moon), port = Place(LocationKind.FloatingPort, LocationKind.Station), neb = Place(LocationKind.Nebula, LocationKind.AsteroidBelt);
            var v = new Dictionary<string, string> { ["vespera"] = vespera.Title + " " + vespera.Name, ["fort"] = fort.Name, ["port"] = port.Name, ["neb"] = neb.Name };
            var c = Chain("inquisidora", "Contas com a Coroa", "A Coroa enviou uma inquisidora atrás de ti. Dizem que nunca perdeu um alvo.",
                (j, s) => s.Esteem(Faction.Coroa) <= -40);

            var b = Q(c, "1", "O Primeiro Aviso", "{vespera} queimou a taverna onde costumas beber em {port}. Deixou um bilhete com o teu nome.", port, Faction.Irmandade, Faction.Coroa, 2500, 3, v);
            b.Step(b.O(GoTo, "Voltar a {port}", loc: port.Id));
            b.Step(b.O(Talk, "Ajudar os sobreviventes e saber para onde ela foi", "survivors", a: Approach.Talk));
            b.Outcome("success", "Ela foi para {fort}. É uma armadilha, claro.", StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 5));
            Fail(b);

            b = Q(c, "2", "A Armadilha de {fort}", "{vespera} espera-te em {fort} com metade da guarnição. Também guarda lá os nomes de todos os teus contactos.", fort, Faction.Irmandade, Faction.Coroa, 6000, 4, v);
            b.Step(b.O(GoTo, "Chegar a {fort}", loc: fort.Id));
            b.Step(b.O(Board, "Entrar disfarçado de oficial", "fortress", a: Approach.Talk),
                   b.O(Defeat, "Atacar a fortaleza de frente", "garrison", count: 4));
            b.Step(b.O(Retrieve, "Queimar a lista de contactos", "contact-list"));
            b.Step(b.O(Escape, "Fugir antes que {vespera} feche o porto"));
            b.Outcome("success", "Os teus amigos estão a salvo. {vespera} jura que o próximo encontro é o último.", StepBuilder.Pay(1), Effect.Esteem(Faction.Coroa, -10), Effect.Fame(5));
            Fail(b);

            b = Q(c, "3", "Lâmina-Fria", "{vespera} quer acabar com isto em {neb}, só as duas naves, como nas histórias antigas.", neb, Faction.Irmandade, Faction.Coroa, 9000, 5, v);
            b.Step(b.O(GoTo, "Ir ao duelo em {neb}", loc: neb.Id));
            b.Step(b.O(Defeat, "Afundar a nave de {vespera}", vespera.Id),
                   b.O(Board, "Abordar e vencer {vespera} no convés", vespera.Id));
            b.Step(b.O(Choose, "Matar {vespera} ou poupá-la", vespera.Id));
            b.Outcome("kill", "A Inquisidora caiu. A Coroa vai precisar de muito tempo para encontrar outra igual.", StepBuilder.Pay(1), Effect.Kill(vespera.Id), Effect.Fame(12), Effect.Esteem(Faction.Coroa, -15));
            b.Outcome("spare", "Poupaste {vespera}. Ela vai-se embora sem uma palavra. Um dia, talvez, devolva o favor.", StepBuilder.Pay(1), Effect.Fame(8), Effect.Fact("npc.owes", vespera.Id));
            Fail(b);
        }

        // ---------- 8. O Leviatã de Cinza (boss hunt) ----------
        void Leviathan()
        {
            var old = Npc("npc:side:moura", "Moura Arpoeira", "Caçadora de Leviatãs", Faction.Livre);
            Location w1 = Place(LocationKind.Planet, LocationKind.Moon), neb = Place(LocationKind.Nebula), lair = Place(LocationKind.Ruin, LocationKind.Planet, LocationKind.Wreck);
            var v = new Dictionary<string, string> { ["old"] = old.Title + " " + old.Name, ["w1"] = w1.Name, ["neb"] = neb.Name, ["lair"] = lair.Name };
            var c = Chain("leviata", "O Leviatã de Cinza", "Uma velha arpoeira procura alguém louco o suficiente para caçar o maior monstro da galáxia.",
                (j, s) => s.Fame >= 40);

            var b = Q(c, "1", "O Rasto de Cinza", "{old} perdeu a perna para o Leviatã de Cinza. Em {w1} há cascos roídos e cinza ainda quente.", w1, Faction.Livre, Faction.Livre, 4000, 3, v);
            b.Step(b.O(GoTo, "Aterrar em {w1}", loc: w1.Id));
            b.Step(b.O(Scan, "Seguir o rasto de cinza", "ash-trail", count: 3, a: Approach.Stealth));
            b.Step(b.O(Defeat, "Matar as crias que seguem o Leviatã", "leviathan-spawn", count: 3));
            b.Outcome("success", "O rasto aponta para {neb}.", StepBuilder.Pay(1), Effect.Item("leviathan-scale"));
            Fail(b);

            b = Q(c, "2", "Arpões de Luz", "Para ferir o Leviatã precisas de arpões de luz. {old} sabe fazê-los, se lhe trouxeres núcleos de estrela de {neb}.", neb, Faction.Livre, Faction.Livre, 4500, 4, v);
            b.Step(b.O(GoTo, "Entrar em {neb}", loc: neb.Id));
            b.Step(b.O(Retrieve, "Recolher núcleos de estrela na tempestade", "star-core", count: 3));
            b.Step(b.O(Escape, "Fugir do Leviatã quando ele acordar", "leviathan"));
            b.Outcome("success", "Viste-o pela primeira vez: maior do que três galeões. {old} acaba os arpões.", StepBuilder.Pay(1), Effect.Item("light-harpoons"));
            Fail(b);

            b = Q(c, "3", "O Fim do Leviatã", "O covil do Leviatã de Cinza é em {lair}. É agora ou nunca.", lair, Faction.Livre, Faction.Livre, 15000, 5, v);
            b.Step(b.O(GoTo, "Chegar ao covil em {lair}", loc: lair.Id));
            b.Step(b.O(Defeat, "Cravar três arpões de luz no Leviatã", "leviathan", count: 3));
            b.Step(b.O(Defeat, "Matar o Leviatã de Cinza", "leviathan-boss"));
            b.Outcome("success", "O Leviatã de Cinza caiu. O teu nome entra nas canções de todos os portos.",
                StepBuilder.Pay(1), Effect.Fact(FactKinds.MonsterSlain, "leviata-de-cinza"), Effect.Item("legendary-leviathan-trophy"), Effect.Fame(20), Effect.Fact("crew.joined", old.Id));
            Fail(b);
        }
    }
}
