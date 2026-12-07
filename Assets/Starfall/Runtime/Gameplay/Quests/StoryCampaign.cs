// The main story, "O Astrolábio da Queda". The beats are written by hand; the places, the rival captain,
// the guardian and the Company intendant are drawn from the universe seed, so every universe tells its own
// version of the same legend. Story quests unlock in order: prologue -> act I -> four fragments (any order)
// plus the choice about Isolda -> act III with three endings.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Quests
{
    public static class StoryIds
    {
        public const string Prologue = "story:prologo";
        public const string Act1 = "story:ato1";
        public const string FragNebula = "story:ato2:nebulosa";
        public const string FragRuin = "story:ato2:ruina";
        public const string FragVault = "story:ato2:cofre";
        public const string FragCaptain = "story:ato2:capitao";
        public const string Isolda = "story:ato2:isolda";
        public const string Act3 = "story:ato3";
        public static readonly string[] Fragments = { FragNebula, FragRuin, FragVault, FragCaptain };

        // ending ids double as the subject of the StoryEnding fact read by TensionFinder
        public const string EndOpenSky = "ceu-aberto";
        public const string EndIronCrown = "coroa-de-ferro";
        public const string EndPirateRepublic = "republica-pirata";

        public const string IsoldaId = "npc:story:isolda";
        public const string KadeId = "npc:story:kade";
        public const string MareNegraId = "npc:story:mare-negra";
    }

    public sealed class StoryCampaign
    {
        readonly WorldContext ctx;
        readonly Dictionary<string, Quest> templates = new();

        public StoryCampaign(WorldContext ctx)
        {
            this.ctx = ctx;
            AddFixedCast();
            var r = Rng.Stream(ctx.UniverseSeed, "story");
            var places = PickPlaces(r);
            foreach (var q in BuildAll(r, places)) templates[q.Id] = q;
        }

        public IEnumerable<Quest> All => templates.Values;

        /// <summary>Story quests this player can start now. Returns fresh copies so each player keeps their own progress.</summary>
        public List<Quest> Available(PlayerJournal j)
        {
            var res = new List<Quest>();
            bool Done(string id) => j.Completed.Contains(id);
            bool Busy(string id) => j.Active.Exists(q => q.Id == id) || Done(id);
            void Offer(string id) { if (!Busy(id)) res.Add(Copy(templates[id])); }

            if (!Done(StoryIds.Prologue)) { Offer(StoryIds.Prologue); return res; }
            if (!Done(StoryIds.Act1)) { Offer(StoryIds.Act1); return res; }
            int frags = 0;
            foreach (var f in StoryIds.Fragments) { if (Done(f)) frags++; else Offer(f); }
            if (frags >= 2) Offer(StoryIds.Isolda);   // Isolda's fate is revealed halfway through act II
            if (frags == 4) Offer(StoryIds.Act3);
            return res;
        }

        void AddFixedCast()
        {
            ctx.People[StoryIds.IsoldaId] = new CastMember { Id = StoryIds.IsoldaId, Name = "Isolda Ventoforte", Title = "Capitã", Faction = Faction.Irmandade };
            ctx.People[StoryIds.KadeId] = new CastMember { Id = StoryIds.KadeId, Name = "Corvo Kade", Title = "Almirante", Faction = Faction.Coroa };
            ctx.People[StoryIds.MareNegraId] = new CastMember { Id = StoryIds.MareNegraId, Name = "Maré-Negra", Title = "Conselheira", Faction = Faction.Irmandade };
        }

        sealed class Places { public Location Crash, Port, Nebula, Ruin, Vault, Captain, Fortress, LostPort; }

        Places PickPlaces(Rng r)
        {
            var used = new HashSet<string>();
            Location Take(params LocationKind[] kinds)
            {
                var pool = ctx.OfKind(kinds).FindAll(l => !used.Contains(l.Id));
                if (pool.Count == 0) pool = ctx.Locations.FindAll(l => !used.Contains(l.Id));
                if (pool.Count == 0) pool = ctx.Locations;              // tiny test worlds reuse places
                var l = r.Pick(pool); used.Add(l.Id); return l;
            }
            var p = new Places();
            p.Crash = Take(LocationKind.Planet, LocationKind.Moon);
            p.Port = Take(LocationKind.FloatingPort, LocationKind.Station);
            p.Nebula = Take(LocationKind.Nebula);
            p.Ruin = Take(LocationKind.Ruin, LocationKind.Planet);
            p.Vault = Take(LocationKind.Station);
            p.Captain = Take(LocationKind.AsteroidBelt, LocationKind.FloatingPort, LocationKind.Planet);
            p.Fortress = Take(LocationKind.Station, LocationKind.Moon, LocationKind.Planet);
            p.LostPort = p.Nebula;   // the first Anchor sleeps in the heart of the largest nebula
            return p;
        }

        List<Quest> BuildAll(Rng r, Places p)
        {
            var list = new List<Quest>();
            var rival = TextForge.Person(r, Faction.Irmandade, "npc:story:rival");
            var intendant = TextForge.Person(r, Faction.Companhia, "npc:story:intendente");
            ctx.People[rival.Id] = rival; ctx.People[intendant.Id] = intendant;
            string guardian = TextForge.Monster(r, p.Ruin.Name);

            Quest New(string id, string title, string brief, Location loc, Faction party, Faction opp, out StepBuilder b)
            {
                var q = new Quest { Id = id, Seed = Rng.Hash(ctx.UniverseSeed + "|" + id), Story = true, LocationId = loc.Id, Difficulty = 2, Pattern = Pattern.LostTreasure,
                                    Tension = new Tension { Kind = TensionKind.LostTreasure, Party = party, Opponent = opp, LocationId = loc.Id } };
                q.Cast[Role.Giver] = ctx.People[StoryIds.MareNegraId];
                q.Cast[Role.Target] = ctx.People[StoryIds.KadeId];
                q.Cast[Role.Rival] = rival;
                var vars = new Dictionary<string, string>
                {
                    { "crash", p.Crash.Name }, { "port", p.Port.Name }, { "nebula", p.Nebula.Name }, { "ruin", p.Ruin.Name },
                    { "vault", p.Vault.Name }, { "captain_loc", p.Captain.Name }, { "fortress", p.Fortress.Name },
                    { "rival", rival.Title + " " + rival.Name }, { "intendant", intendant.Title + " " + intendant.Name }, { "guardian", guardian },
                    { "loc", loc.Name }, { "system", ctx.SystemName }
                };
                b = new StepBuilder(q, new Rng(q.Seed), vars);
                q.Title = title; q.Briefing = TextForge.Fill(b.Rng, brief, vars);
                return q;
            }

            // ---- Prologue: "Ninguém"
            var pro = New(StoryIds.Prologue, "Prólogo: Ninguém",
                "És grumete no galeão contrabandista Andorinha, da Capitã Isolda Ventoforte. A fragata do Almirante Corvo Kade emboscou-vos dentro da nebulosa. Isolda pôs-te nas mãos um disco de bronze partido e empurrou-te para o bote.",
                p.Crash, Faction.Irmandade, Faction.Coroa, out var b0);
            b0.Step(b0.O(Escape, "Fugir do Andorinha no bote salva-vidas", "lifeboat"));
            b0.Step(b0.O(GoTo, "Sobreviver à queda em {crash}", loc: p.Crash.Id));
            b0.Step(b0.O(StealShip, "Roubar uma nave para sair de {crash}", null, p.Crash.Id),
                    b0.O(StealShip, "Esgueirar-te para bordo de uma nave e tomar o leme", null, p.Crash.Id, Approach.Stealth));
            b0.Step(b0.O(GoTo, "Chegar ao porto de {port}", loc: p.Port.Id));
            b0.Outcome("success", "Tens uma nave roubada, um disco de bronze e nenhum nome. Por agora.", StepBuilder.Pay(0), Effect.Fame(3), Effect.Fact(FactKinds.StoryStep, StoryIds.Prologue));
            b0.Outcome("failed", "Ainda não saíste de {crash}.");
            pro.Reward = 500;
            list.Add(pro);

            // ---- Act I: "Bandeira Negra"
            var a1 = New(StoryIds.Act1, "Ato I: Bandeira Negra",
                "Em {port} dizem que a cabeça de Isolda valia uma fortuna, e que o disco que trazes é a razão. A Conselheira Maré-Negra só recebe piratas com nome.",
                p.Port, Faction.Irmandade, Faction.Companhia, out var b1);
            b1.Step(b1.O(Talk, "Recrutar tripulação na taverna de {port}", "crew", p.Port.Id, Approach.Talk, 3));
            b1.Step(b1.O(StealShip, "Roubar uma nave para ganhar fama"),
                    b1.O(Board, "Abordar e saquear um mercador", "merchant"));
            b1.Step(b1.O(Talk, "Audiência com a Conselheira Maré-Negra", StoryIds.MareNegraId, p.Port.Id, Approach.Talk));
            b1.Step(b1.O(Board, "Abordar o galeão da Companhia que leva o mapa estelar", "company-galleon"),
                    b1.O(StealShip, "Roubar o galeão inteiro, mapa incluído", "company-galleon", null, Approach.Stealth));
            b1.Step(b1.O(Deliver, "Levar o mapa a Maré-Negra", "star-map", p.Port.Id));
            b1.Outcome("success", "O mapa e o disco apontam para o Porto Perdido. Faltam quatro fragmentos do Astrolábio da Queda.",
                StepBuilder.Pay(1), Effect.Esteem(Faction.Irmandade, 15), Effect.Esteem(Faction.Companhia, -10), Effect.Fame(8), Effect.Fact(FactKinds.StoryStep, StoryIds.Act1));
            b1.Outcome("failed", "O galeão escapou. Maré-Negra não dá segundas oportunidades a qualquer um.");
            a1.Reward = 12000;
            list.Add(a1);

            // ---- Act II: four fragments, any order
            var f1 = New(StoryIds.FragNebula, "Fragmento: O Olho da Tempestade", "Um naufrágio Vélari repousa no olho de {nebula}, onde os sensores morrem e os relâmpagos estelares não param.", p.Nebula, Faction.Irmandade, Faction.Livre, out var bf1);
            bf1.Step(bf1.O(GoTo, "Entrar em {nebula}", loc: p.Nebula.Id));
            bf1.Step(bf1.O(Escape, "Atravessar a tempestade até ao olho", "storm"));
            bf1.Step(bf1.O(Board, "Explorar o naufrágio Vélari", "velari-wreck"));
            bf1.Step(bf1.O(Retrieve, "Recolher o fragmento", "fragment-1"));
            list.Add(Finish(bf1, StoryIds.FragNebula, 6000));

            var f2 = New(StoryIds.FragRuin, "Fragmento: O Guardião de {ruin}", "Em {ruin} há uma cidade Vélari enterrada. O {guardian} dorme por cima do fragmento.", p.Ruin, Faction.Irmandade, Faction.Livre, out var bf2);
            f2.Title = TextForge.Fill(bf2.Rng, f2.Title, bf2.Vars);
            bf2.Step(bf2.O(GoTo, "Aterrar em {ruin}", loc: p.Ruin.Id));
            bf2.Step(bf2.O(Scan, "Encontrar a entrada da cidade enterrada", "ruin-entrance", count: 2, a: Approach.Stealth));
            bf2.Step(bf2.O(Defeat, "Vencer o {guardian}", "guardian"),
                     bf2.O(Board, "Passar pelo {guardian} sem o acordar", "guardian", a: Approach.Stealth));
            bf2.Step(bf2.O(Retrieve, "Recolher o fragmento", "fragment-2"));
            list.Add(Finish(bf2, StoryIds.FragRuin, 9000, Effect.Item("legendary-artifact")));

            var f3 = New(StoryIds.FragVault, "Fragmento: O Cofre da Companhia", "{intendant} guarda o terceiro fragmento no cofre de {vault}. Entra a tiro, às escondidas ou disfarçado.", p.Vault, Faction.Irmandade, Faction.Companhia, out var bf3);
            bf3.Step(bf3.O(GoTo, "Chegar a {vault}", loc: p.Vault.Id));
            bf3.Step(bf3.O(Defeat, "Tomar a estação à força", "vault-guard", count: 5),
                     bf3.O(Board, "Entrar pelos dutos de ventilação", "vault", a: Approach.Stealth),
                     bf3.O(Talk, "Entrar disfarçado de inspetor da Companhia", "vault", a: Approach.Talk));
            bf3.Step(bf3.O(Retrieve, "Abrir o cofre e levar o fragmento", "fragment-3"));
            bf3.Step(bf3.O(Escape, "Fugir de {vault}"));
            list.Add(Finish(bf3, StoryIds.FragVault, 11000, Effect.Esteem(Faction.Companhia, -15)));

            var f4 = New(StoryIds.FragCaptain, "Fragmento: {rival}", "{rival} também procura o Porto Perdido e tem o quarto fragmento ao pescoço. Está em {captain_loc}.", p.Captain, Faction.Irmandade, Faction.Irmandade, out var bf4);
            f4.Title = TextForge.Fill(bf4.Rng, f4.Title, bf4.Vars);
            bf4.Step(bf4.O(GoTo, "Encontrar {rival} em {captain_loc}", loc: p.Captain.Id));
            bf4.Step(bf4.O(Defeat, "Afundar a nave de {rival}", rival.Id),
                     bf4.O(Retrieve, "Roubar o fragmento sem ser visto", "fragment-4", a: Approach.Stealth),
                     bf4.O(Talk, "Propor uma aliança a {rival}", rival.Id, a: Approach.Talk));
            bf4.Outcome("success", "O quarto fragmento é teu.", StepBuilder.Pay(1), Effect.Fame(6), Effect.Kill(rival.Id), Effect.Fact(FactKinds.StoryStep, StoryIds.FragCaptain));
            bf4.Outcome("alliance", "{rival} entrega o fragmento e junta-se à tua frota.", Effect.Fame(6), Effect.Fact("crew.joined", rival.Id), Effect.Fact(FactKinds.StoryStep, StoryIds.FragCaptain));
            bf4.Outcome("failed", "{rival} escapou com o fragmento.");
            f4.Reward = 8000;
            list.Add(f4);

            // ---- Isolda's fate
            var iso = New(StoryIds.Isolda, "Isolda Vive", "Isolda Ventoforte está viva, presa na fortaleza de Kade em {fortress}. Salvá-la vai custar caro. Deixá-la também.", p.Fortress, Faction.Irmandade, Faction.Coroa, out var bi);
            bi.Step(bi.O(GoTo, "Chegar a {fortress}", loc: p.Fortress.Id));
            bi.Step(bi.O(Choose, "Resgatar Isolda (Kade exige um fragmento) ou deixá-la", StoryIds.IsoldaId));
            bi.Outcome("rescue", "Isolda volta ao teu lado. Kade ficou com um fragmento e vais ter de o recuperar na batalha final.",
                Effect.Esteem(Faction.Irmandade, 20), Effect.Esteem(Faction.Coroa, -15), Effect.Fact("story.isolda", "rescued"));
            bi.Outcome("abandon", "Deixaste Isolda para trás. Ela não vai esquecer.", Effect.Fact("story.isolda", "abandoned"), Effect.Fact(FactKinds.NpcWronged, StoryIds.IsoldaId));
            bi.Outcome("failed", "A fortaleza resistiu.");
            list.Add(iso);

            // ---- Act III: "A Âncora", three endings
            var a3 = New(StoryIds.Act3, "Ato III: A Âncora",
                "O astrolábio completo aponta para o coração de {nebula}: o Porto Perdido, a primeira Âncora, ainda viva. A armada de Kade já lá está. A Queda não foi um acidente: os Vélari selaram as Âncoras para que nenhum poder controlasse todas as viagens, e a Coroa está a gastar o que resta.",
                p.LostPort, Faction.Irmandade, Faction.Coroa, out var b3);
            b3.Step(b3.O(GoTo, "Entrar no coração de {nebula}", loc: p.LostPort.Id));
            b3.Step(b3.O(Defeat, "Romper a armada de Kade", "kade-fleet", count: 4));
            b3.Step(b3.O(Board, "Abordar a nau-capitânia e enfrentar Kade no convés", StoryIds.KadeId));
            b3.Step(b3.O(Choose, "Decidir o destino da Âncora", "anchor"));
            b3.Outcome(StoryIds.EndOpenSky, "Céu Aberto: libertaste a Âncora. As Rotas Reais caem e qualquer nave pode saltar. A galáxia é livre, e está em guerra.",
                StepBuilder.Pay(1), Effect.Fame(30), Effect.Esteem(Faction.Livre, 40), Effect.Esteem(Faction.Coroa, -50), Effect.Kill(StoryIds.KadeId), Effect.Fact(FactKinds.StoryEnding, StoryIds.EndOpenSky));
            b3.Outcome(StoryIds.EndIronCrown, "Coroa de Ferro: entregaste a Âncora à Coroa. És almirante e estás perdoado. A Irmandade nunca te perdoará.",
                StepBuilder.Pay(2), Effect.Fame(20), Effect.Esteem(Faction.Coroa, 80), Effect.Esteem(Faction.Irmandade, -80), Effect.Fact(FactKinds.StoryEnding, StoryIds.EndIronCrown));
            b3.Outcome(StoryIds.EndPirateRepublic, "República Pirata: a Âncora é da Irmandade. Os piratas controlam os saltos, e a Coroa e a Companhia unem-se contra ti.",
                StepBuilder.Pay(1.5f), Effect.Fame(30), Effect.Esteem(Faction.Irmandade, 60), Effect.Esteem(Faction.Coroa, -60), Effect.Esteem(Faction.Companhia, -40), Effect.Kill(StoryIds.KadeId), Effect.Fact(FactKinds.StoryEnding, StoryIds.EndPirateRepublic));
            b3.Outcome("failed", "A armada de Kade era demasiado forte. Ainda.");
            a3.Reward = 50000; a3.Difficulty = 5; a3.Legendary = true;
            list.Add(a3);
            return list;
        }

        static Quest Finish(StepBuilder b, string factSubject, int reward, params Effect[] extra)
        {
            var effects = new List<Effect> { StepBuilder.Pay(1), Effect.Fame(5), Effect.Fact(FactKinds.StoryStep, factSubject) };
            effects.AddRange(extra);
            b.Outcome("success", "Mais um fragmento do Astrolábio da Queda.", effects.ToArray());
            b.Outcome("failed", "O fragmento continua perdido.");
            b.Quest.Reward = reward;
            return b.Quest;
        }

        /// <summary>Copies a template so each player has separate progress. Money shares are resolved here.</summary>
        internal static Quest Copy(Quest t)
        {
            var q = new Quest
            {
                Id = t.Id, Seed = t.Seed, Pattern = t.Pattern, Tension = t.Tension, LocationId = t.LocationId, Cast = new Dictionary<Role, CastMember>(t.Cast),
                Title = t.Title, Briefing = t.Briefing, Reward = t.Reward, Difficulty = t.Difficulty, Story = true, Legendary = t.Legendary
            };
            foreach (var s in t.Steps)
            {
                var ns = new QuestStep { Id = s.Id, Optional = s.Optional, SubQuestId = s.SubQuestId };
                foreach (var o in s.Options)
                    ns.Options.Add(new Objective { Kind = o.Kind, Approach = o.Approach, TargetId = o.TargetId, LocationId = o.LocationId, Count = o.Count, Text = o.Text });
                q.Steps.Add(ns);
            }
            foreach (var o in t.Outcomes)
            {
                var no = new Outcome { Id = o.Id, Text = o.Text };
                foreach (var e in o.Effects) no.Effects.Add(e.Kind == EffectKind.Money && e.Amount <= 0 ? Effect.Money((int)(-e.Amount * t.Reward)) : e);
                q.Outcomes.Add(no);
            }
            return q;
        }
    }
}
