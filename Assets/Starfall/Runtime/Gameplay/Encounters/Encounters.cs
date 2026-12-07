// Things that happen on the way: distress calls (some are traps), derelicts, merchants in trouble, customs
// patrols, smugglers selling cheap, stardust storms, space-whale migrations, ghost lights in nebulae, and the
// legendary creatures of each universe. Each encounter is a short quest with choices, so the quest book, the
// crew and the reputation system all react to it without extra plumbing.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Gameplay.Quests;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Encounters
{
    public enum SpaceEventKind : byte { DistressCall, Derelict, MerchantInTrouble, Patrol, Smugglers, StardustStorm, WhaleMigration, GhostLights, Legend }

    /// <summary>What the encounter roll can look at for one player.</summary>
    public struct EncounterContext
    {
        public string PlayerId;
        public float Fame;
        public float Wanted;          // highest wanted stars with any lawful faction
        public Faction Lawman;        // the faction that patrols here
        public string NearLocationId; // closest known location (for flavour), may be null
        public bool InNebula;
    }

    /// <summary>A legendary creature: unique per universe, lives near one place, drops one legendary item.</summary>
    public sealed class Legend
    {
        public string Id, Name, Epithet, Lore, Weakness, LootItem, LocationId;
        public int Level;   // 1..5, also the fame needed / 10
    }

    public static class EncounterForge
    {
        public const double Lifetime = 600;   // seconds before an unanswered encounter passes by

        static readonly string[] LegendBody = { "Serpente", "Raia", "Leviatã", "Polvo", "Dragão", "Medusa", "Baleia", "Verme" };
        static readonly string[] LegendSkin = { "de Vidro", "de Cinza", "Estelar", "das Marés Negras", "de Coral Solar", "Sem-Olhos", "de Mil Dentes", "Cantora" };
        static readonly string[] LegendEpithet = { "a Que Come Velas", "o Último da Sua Espécie", "a Mãe das Nebulosas", "o Guardião do Abismo", "a Tempestade Viva", "o Que Sonha com Luz" };
        static readonly string[] LegendLore =
        {
            "Dizem que nasceu quando uma estrela morreu e que ainda guarda o seu calor dentro do peito.",
            "Os Vélari desenhavam-na nas paredes dos templos, sempre com um navio entre os dentes.",
            "Afundou uma armada inteira da Coroa numa só noite; só sobrou um grumete para contar.",
            "Canta numa frequência que faz tremer os cascos; quem a ouve sonha com ela durante semanas.",
            "Segue os comboios como um cão segue o dono, à espera de quem fique para trás.",
            "Não come carne: come luz. As naves que encontra ficam escuras e frias para sempre.",
        };
        static readonly string[] LegendWeak = { "as barbatanas dorsais", "o olho central", "as guelras de plasma", "a cauda de cristal", "o ventre luminoso", "os tentáculos-antena" };
        static readonly string[] LegendLoot = { "lamina-de-vidro-estelar", "coracao-de-estrela", "perola-negra-das-mares", "escama-real", "canto-engarrafado", "olho-do-abismo" };

        /// <summary>The five legends of a universe, placed in its wildest places.</summary>
        public static List<Legend> Legends(WorldContext ctx)
        {
            var r = Rng.Stream(ctx.UniverseSeed, "legends");
            var places = ctx.OfKind(LocationKind.Nebula, LocationKind.Ruin, LocationKind.AsteroidBelt, LocationKind.Wreck);
            if (places.Count == 0) places = ctx.Locations;
            var res = new List<Legend>();
            var usedNames = new HashSet<string>();
            for (int i = 0; i < 5 && places.Count > 0; i++)
            {
                string name;
                do name = r.Pick(LegendBody) + " " + r.Pick(LegendSkin); while (!usedNames.Add(name) && usedNames.Count < 60);
                res.Add(new Legend
                {
                    Id = "legend:" + i, Name = name, Epithet = r.Pick(LegendEpithet), Lore = r.Pick(LegendLore),
                    Weakness = r.Pick(LegendWeak), LootItem = "legendary-" + r.Pick(LegendLoot) + "-" + i,
                    LocationId = places[i % places.Count].Id, Level = i + 1,
                });
            }
            return res;
        }

        /// <summary>Chooses what happens. Returns null when nothing does (most of the time).</summary>
        public static SpaceEventKind? Roll(Rng r, EncounterContext ec)
        {
            var w = new List<(SpaceEventKind, float)>
            {
                (SpaceEventKind.DistressCall, 1f), (SpaceEventKind.Derelict, 1.2f), (SpaceEventKind.MerchantInTrouble, 1f),
                (SpaceEventKind.Patrol, ec.Wanted > 0 ? 2.5f : 0.6f), (SpaceEventKind.Smugglers, 0.8f),
                (SpaceEventKind.StardustStorm, ec.InNebula ? 2f : 0.5f), (SpaceEventKind.WhaleMigration, 0.5f),
                (SpaceEventKind.GhostLights, ec.InNebula ? 1.5f : 0.2f),
            };
            float total = 0; foreach (var (_, x) in w) total += x;
            float pick = r.Next() * total;
            foreach (var (k, x) in w) { pick -= x; if (pick <= 0) return k; }
            return SpaceEventKind.Derelict;
        }

        public static Quest Build(WorldContext ctx, SpaceEventKind kind, EncounterContext ec, int serial, double now, Legend legend = null)
        {
            var near = ec.NearLocationId != null ? ctx.Find(ec.NearLocationId) : null;
            var q = new Quest
            {
                Id = $"enc:{ec.PlayerId}:{serial}", Seed = Rng.Hash($"{ctx.UniverseSeed}|enc|{ec.PlayerId}|{serial}"),
                LocationId = near?.Id, Difficulty = 2, ExpiresAt = now + Lifetime,
                Tension = new Tension { Kind = TensionKind.Mystery, Party = Faction.Livre, Opponent = ec.Lawman, LocationId = near?.Id },
            };
            var r = new Rng(q.Seed);
            var v = new Dictionary<string, string>
            {
                ["loc"] = near?.Name ?? "espaço profundo", ["ship"] = TextForge.ShipName(r), ["law"] = FactionRules.Get(ec.Lawman).Label,
                ["captain"] = TextForge.Person(r, Faction.Livre, "x").Name, ["good"] = TextForge.Good(r), ["treasure"] = TextForge.Treasure(r),
            };
            var b = new StepBuilder(q, r, v);
            int baseCash = 600 + (int)(ec.Fame * 40) + r.Int(0, 400);
            switch (kind)
            {
                case SpaceEventKind.DistressCall:
                {
                    bool trap = r.Chance(0.35f);
                    q.Pattern = Pattern.Rescue;
                    Title(b, "Pedido de Socorro", "Um sinal fraco: \"Aqui {ship}, casco rachado, oxigénio a acabar. Alguém...?\"");
                    b.Step(b.O(Choose, "Responder ao pedido ou seguir viagem", "distress"));
                    if (trap)
                        b.Outcome("help", "Era uma armadilha! Piratas saíram de trás dos destroços. Lutaste e escapaste, com algum saque deles.",
                            Effect.Money(baseCash / 2), Effect.Fame(2), Effect.Fact("encounter.trap", ec.PlayerId));
                    else
                        b.Outcome("help", "Salvaste a tripulação do {ship}. O capitão {captain} jura pagar a dívida um dia.",
                            Effect.Money(baseCash / 3), Effect.Esteem(Faction.Livre, 6), Effect.Fame(3));
                    b.Outcome("loot", trap ? "Foste saquear a nave... e os piratas que a usavam como isco saquearam-te a ti primeiro. Escapaste por pouco."
                                           : "Esvaziaste o porão do {ship} e deixaste-os lá. A notícia vai espalhar-se.",
                        Effect.Money(trap ? 0 : baseCash), Effect.Esteem(Faction.Livre, trap ? 0 : -8), Effect.Fame(trap ? 0 : 2));
                    b.Outcome("ignored", "O sinal apagou-se atrás de ti.");
                    break;
                }
                case SpaceEventKind.Derelict:
                {
                    q.Pattern = Pattern.LostTreasure;
                    bool haunted = r.Chance(0.3f);
                    Title(b, "Destroço à Deriva", "Um casco antigo gira devagar, as velas solares rasgadas. Nenhum sinal de vida. {treasure|}".Replace("{treasure|}", haunted ? "Os sensores apanham... passos?" : "O porão parece intacto."));
                    b.Step(b.O(Board, "Abordar o destroço", "derelict"));
                    b.Step(b.O(Retrieve, "Revistar o porão", "derelict-cargo", count: 2));
                    if (haunted) b.Step(b.O(Defeat, "Sobreviver ao que vive lá dentro", "derelict-horror", count: 3));
                    b.Outcome("success", haunted ? "Trouxeste {treasure} de um navio onde ninguém devia ter estado." : "Encontraste {good} e {treasure} esquecidos há décadas.",
                        Effect.Money(baseCash), Effect.Item(haunted ? "cursed-relic" : "salvage-crate"), Effect.Fame(haunted ? 3 : 1));
                    b.Outcome("ignored", "O destroço perdeu-se no escuro.");
                    break;
                }
                case SpaceEventKind.MerchantInTrouble:
                {
                    q.Pattern = Pattern.ConvoyRaid;
                    Title(b, "Mercador Encurralado", "O mercante {ship} está a ser atacado por saqueadores perto de {loc}. Carrega {good}.");
                    b.Step(b.O(Choose, "Defender o mercador, juntar-te ao saque, ou passar ao largo", "merchant"));
                    b.Outcome("defend", "Afugentaste os saqueadores. O {ship} paga-te a escolta e fala bem de ti em todos os portos.",
                        Effect.Money(baseCash), Effect.Esteem(Faction.Companhia, 8), Effect.Esteem(Faction.Livre, 3), Effect.Fame(2));
                    b.Outcome("raid", "Juntaste-te ao saque. Ficaste com a melhor parte de {good}.",
                        Effect.Money(baseCash * 2), Effect.Esteem(Faction.Companhia, -12), Effect.Esteem(Faction.Irmandade, 5), Effect.Fact(FactKinds.ConvoyLost, near?.Id ?? "space"), Effect.Fame(3));
                    b.Outcome("ignored", "Os gritos no rádio calaram-se.");
                    break;
                }
                case SpaceEventKind.Patrol:
                {
                    q.Pattern = Pattern.Smuggling;
                    Title(b, "Inspeção da " + "{law}", ec.Wanted > 0 ? "Uma fragata da {law} corta-te o caminho: \"Nave pirata, desliga os motores e prepara-te para ser abordada!\""
                                                               : "Uma patrulha da {law} pede-te para parar: \"Inspeção de rotina, capitão.\"");
                    b.Step(b.O(Choose, "Subornar, entregar a carga, fugir ou lutar", "patrol"));
                    int bribe = 300 + (int)(ec.Wanted * 500);
                    b.Outcome("bribe", "O oficial guarda o saco de moedas e olha para o outro lado. (-" + bribe + " moedas)",
                        Effect.Money(-bribe), Effect.Fact("law.bribed", ec.Lawman.ToString(), bribe.ToString()));
                    b.Outcome("surrender", ec.Wanted > 0 ? "Entregaste a carga e pagaste a multa. A tua ficha fica um pouco mais limpa." : "Nada a declarar. Seguiste viagem.",
                        Effect.Money(ec.Wanted > 0 ? -bribe / 2 : 0), Effect.Esteem(ec.Lawman, ec.Wanted > 0 ? 6 : 1), Effect.Fact("law.cleared", ec.PlayerId, ec.Lawman.ToString()));
                    b.Outcome("flee", "Acendeste os motores e deixaste a patrulha a comer a tua poeira estelar.",
                        Effect.Esteem(ec.Lawman, -6), Effect.Fame(1));
                    b.Outcome("fight", "Disparaste primeiro. A fragata ficou a arder. A {law} não vai esquecer.",
                        Effect.Esteem(ec.Lawman, -20), Effect.Fame(5), Effect.Money(baseCash / 2));
                    b.Outcome("ignored", "Fingiste não ouvir. A patrulha anotou o nome da tua nave.", Effect.Esteem(ec.Lawman, -3));
                    break;
                }
                case SpaceEventKind.Smugglers:
                {
                    q.Pattern = Pattern.Smuggling;
                    int price = 200 + r.Int(0, 300);
                    Title(b, "Contrabandistas", "Uma chalupa sem bandeira encosta: \"Psst. {good} quentinho, metade do preço. Não fazes perguntas, não as faço eu.\"");
                    b.Step(b.O(Choose, "Comprar, denunciar ou recusar", "smugglers"));
                    b.Outcome("buy", "Compraste {good} por " + price + " moedas. Vale o triplo no porto certo.", Effect.Money(-price), Effect.Item("contraband-" + r.Int(1, 4)));
                    b.Outcome("report", "Denunciaste-os à {law}. Recebeste uma pequena recompensa e um olhar de desprezo na taverna.",
                        Effect.Money(price), Effect.Esteem(ec.Lawman, 5), Effect.Esteem(Faction.Irmandade, -6));
                    b.Outcome("ignored", "A chalupa desapareceu tão depressa como apareceu.");
                    break;
                }
                case SpaceEventKind.StardustStorm:
                {
                    q.Pattern = Pattern.LostTreasure;
                    Title(b, "Tempestade de Poeira Estelar", "Uma muralha de poeira dourada avança. Lá dentro, cristais de estrela valem fortunas... e rasgam velas como papel.");
                    b.Step(b.O(Choose, "Atravessar a tempestade ou contorná-la", "storm"));
                    bool lucky = r.Chance(0.6f);
                    b.Outcome("through", lucky ? "Saíste do outro lado com o porão a brilhar de cristais." : "A tempestade rasgou-te duas velas. Mas trouxeste alguns cristais.",
                        Effect.Money(lucky ? baseCash * 2 : baseCash / 2), Effect.Item("star-crystal"), Effect.Fame(lucky ? 2 : 1), Effect.Fact("ship.damaged", ec.PlayerId, lucky ? "light" : "heavy"));
                    b.Outcome("around", "Deste a volta. Mais lento, mas inteiro.");
                    b.Outcome("ignored", "A tempestade passou ao lado.");
                    break;
                }
                case SpaceEventKind.WhaleMigration:
                {
                    q.Pattern = Pattern.LostTreasure;
                    Title(b, "Migração de Baleias Estelares", "Dezenas de baleias estelares nadam em fila, a cantar. Os velhos dizem que levam a campos de coral solar.");
                    b.Step(b.O(Choose, "Segui-las, caçá-las ou só ver", "whales"));
                    b.Outcome("follow", "Seguiste o canto até um campo de coral solar que não vem em mapa nenhum.",
                        Effect.Money(baseCash), Effect.Item("solar-coral"), Effect.Fact("place.discovered", near?.Id ?? "space", "coral"), Effect.Fame(2));
                    b.Outcome("hunt", "Arpoaste uma baleia. O óleo vale muito, mas as Colónias Livres consideram-nas sagradas.",
                        Effect.Money(baseCash * 2), Effect.Esteem(Faction.Livre, -15), Effect.Fact(FactKinds.MonsterSlain, "baleia-estelar"));
                    b.Outcome("ignored", "Ficaste a ver até a última desaparecer. A tripulação ficou calada muito tempo.");
                    break;
                }
                case SpaceEventKind.GhostLights:
                {
                    q.Pattern = Pattern.Investigation;
                    bool real = r.Chance(0.5f);
                    Title(b, "Luzes Fantasma", "Luzes azuis dançam dentro da nebulosa, em padrões que parecem... mensagens.");
                    b.Step(b.O(Choose, "Seguir as luzes ou afastar-te", "ghost-lights"));
                    b.Outcome("follow", real ? "As luzes levaram-te a um santuário Vélari esquecido. Na parede, um mapa com uma estrela que não existe."
                                             : "Eram iscos de um bicho das nebulosas. Escapaste com o casco mordido e um dente como lembrança.",
                        Effect.Money(real ? baseCash : baseCash / 3), Effect.Item(real ? "velari-glyph" : "nebula-fang"), Effect.Fame(real ? 3 : 1),
                        Effect.Fact(real ? "lore.found" : "ship.damaged", real ? "velari-shrine" : ec.PlayerId, real ? null : "light"));
                    b.Outcome("ignored", "As luzes apagaram-se uma a uma.");
                    break;
                }
                case SpaceEventKind.Legend:
                {
                    q.Pattern = Pattern.MonsterHunt;
                    q.Legendary = true; q.Difficulty = Math.Clamp(legend.Level, 1, 5);
                    q.Id = $"enc:legend:{legend.Id}:{ec.PlayerId}:{serial}";
                    q.ExpiresAt = now + Lifetime * 2;
                    v["legend"] = legend.Name; v["epithet"] = legend.Epithet; v["weak"] = legend.Weakness;
                    Title(b, "{legend}, " + "{epithet}", "Os sensores enlouquecem. Algo enorme mexe-se perto de {loc}. " + legend.Lore + " Diz-se que o ponto fraco são {weak}.");
                    b.Step(b.O(Defeat, "Atingir {weak}", legend.Id + ":weak", count: 3));
                    b.Step(b.O(Defeat, "Abater {legend}", legend.Id));
                    b.Outcome("success", "{legend} caiu. O teu nome vai ser cantado em todos os portos de {system}.".Replace("{system}", ctx.SystemName),
                        Effect.Money(3000 * legend.Level), Effect.Item(legend.LootItem), Effect.Fame(8 + legend.Level * 3), Effect.Fact(FactKinds.MonsterSlain, legend.Id));
                    b.Outcome("ignored", "{legend} voltou a afundar-se no escuro. Ainda está lá fora.");
                    break;
                }
            }
            b.Outcome("failed", "Correu mal. Talvez para a próxima.");
            return q;
        }

        static void Title(StepBuilder b, string title, string brief)
        {
            b.Quest.Title = TextForge.Fill(b.Rng, title, b.Vars);
            b.Quest.Briefing = TextForge.Fill(b.Rng, brief, b.Vars);
        }

        /// <summary>The outcome ids a player can pick right now (for the UI and for chat commands).</summary>
        public static List<string> Choices(Quest q)
        {
            var res = new List<string>();
            foreach (var o in q.Outcomes) if (o.Id != "failed" && o.Id != "ignored" && o.Id != "success") res.Add(o.Id);
            return res;
        }
    }
}
