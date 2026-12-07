// Treasure maps: a rare find in chests and on the bodies of bosses that starts a personal treasure hunt. The map
// id holds everything needed to rebuild the hunt (so saves only keep the id): which old pirate buried it, where,
// how well it is guarded and what it pays. Three grades: torn, captain's and legendary.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using static Starfall.Gameplay.Quests.ObjectiveKind;

namespace Starfall.Gameplay.Treasure
{
    public enum MapGrade : byte { Rasgado, Capitao, Lendario }

    public static class MapRules
    {
        public const string Prefix = "map:";

        /// <summary>Chance that an opened container holds a map (before talents).</summary>
        public const float ContainerChance = 0.035f;
        /// <summary>Chance that a boss carries one.</summary>
        public const float BossChance = 0.3f;
        /// <summary>Tavern prices.</summary>
        public const int TornPrice = 2500, CaptainPrice = 9000;

        public static string Id(MapGrade g, uint serial) => $"{Prefix}{(int)g}:{serial}";

        public static bool TryParse(string id, out MapGrade g, out uint serial)
        {
            g = MapGrade.Rasgado; serial = 0;
            if (id == null || !id.StartsWith(Prefix)) return false;
            var a = id.Substring(Prefix.Length).Split(':');
            if (a.Length != 2 || !int.TryParse(a[0], out int gi) || gi < 0 || gi > 2 || !uint.TryParse(a[1], out serial)) return false;
            g = (MapGrade)gi;
            return true;
        }

        /// <summary>Grade of a fresh map: bosses drop better ones.</summary>
        public static MapGrade Roll(Rng r, bool fromBoss)
        {
            float x = r.Next();
            if (fromBoss) return x < 0.25f ? MapGrade.Lendario : x < 0.75f ? MapGrade.Capitao : MapGrade.Rasgado;
            return x < 0.05f ? MapGrade.Lendario : x < 0.35f ? MapGrade.Capitao : MapGrade.Rasgado;
        }

        public static string GradeLabel(MapGrade g) => g switch { MapGrade.Lendario => "Mapa lendário", MapGrade.Capitao => "Mapa de capitão", _ => "Mapa rasgado" };
    }

    public sealed class MapForge
    {
        readonly WorldContext ctx;
        public MapForge(WorldContext ctx) { this.ctx = ctx; }

        static readonly string[] Pirates =
        {
            "Velha Brasa", "Joana Sete-Luas", "o Capitão Sem-Sombra", "Bartolomeu Cinza-Estelar", "Mãe Ferrugem", "o Pálido Ezequiel",
            "Rosa dos Ventos-Mortos", "Tobias Olho-de-Cometa", "a Viúva do Farol", "Mestre Corvina", "Leonor Dente-de-Ouro", "o Barão Salgado",
        };

        static readonly string[] Hides = { "debaixo da pedra que parece uma caveira", "no fundo de uma cratera seca", "entre as raízes de uma árvore de vidro", "num casco de navio enterrado", "atrás de uma cascata de areia", "dentro de uma estátua partida" };
        static readonly string[] Riddles =
        {
            "Onde o sol nasce duas vezes, conta sete passos e cava.", "Segue o rasto das pedras queimadas até a bússola enlouquecer.",
            "O tesouro dorme onde a sombra do mastro toca o chão ao meio-dia.", "Três luas, três marcas, um só buraco.",
            "Quem ouvir o vento cantar o meu nome encontrou o sítio.", "Debaixo do olho do gigante, a terra está mole.",
        };

        /// <summary>Rebuilds the hunt for a map id, or null for a bad id or an empty world.</summary>
        public Quest Build(string id)
        {
            if (!MapRules.TryParse(id, out var grade, out uint serial)) return null;
            var r = Rng.Stream(ctx.UniverseSeed, id);
            var pool = ctx.OfKind(LocationKind.Planet, LocationKind.Moon, LocationKind.Ruin);
            if (pool.Count == 0) pool = ctx.Locations;
            if (pool.Count == 0) return null;
            var loc = r.Pick(pool);
            int tier = (int)grade;
            string pirate = r.Pick(Pirates);
            var q = new Quest
            {
                Id = id, Seed = Rng.Hash(ctx.UniverseSeed + "|" + id), Story = true, LocationId = loc.Id, Pattern = Pattern.LostTreasure,
                Difficulty = 1 + tier * 2, Reward = tier switch { 2 => 30000, 1 => 12000, _ => 4000 } + (int)(r.Next() * 2000),
                Tension = new Tension { Kind = TensionKind.LostTreasure, Party = Faction.Livre, Opponent = loc.Controller, LocationId = loc.Id }
            };
            var v = new Dictionary<string, string>
            {
                ["pirate"] = pirate, ["loc"] = loc.Name, ["system"] = ctx.SystemName, ["hide"] = r.Pick(Hides), ["riddle"] = r.Pick(Riddles),
                ["grade"] = MapRules.GradeLabel(grade).ToLowerInvariant(),
            };
            var b = new StepBuilder(q, new Rng(q.Seed), v);
            q.Title = TextForge.Fill(b.Rng, grade switch
            {
                MapGrade.Lendario => "O [Tesouro|Saque|Baú] Perdido de {pirate}",
                MapGrade.Capitao => "O [Esconderijo|Baú|Cofre] de {pirate}",
                _ => "Um Mapa [Rasgado|Manchado|Comido pelos ratos]",
            }, v);
            q.Briefing = TextForge.Fill(b.Rng, "Um {grade} com a marca de {pirate}. Aponta para {loc}, {hide}. Na margem, a letra tremida diz: “{riddle}”", v);

            b.Step(b.O(GoTo, "Chegar a {loc}", loc: loc.Id));
            b.Step(b.O(Scan, "Seguir as pistas do mapa em {loc}", "map-clues", loc.Id, Approach.Stealth, 1 + tier));
            if (tier > 0)
                b.Step(b.O(Defeat, "Vencer os guardiões do tesouro", "treasure-guards", loc.Id, count: 1 + tier * 2),
                       b.O(Scan, "Esperar que os guardiões adormeçam", "treasure-guards", loc.Id, Approach.Stealth, 2 + tier * 2));
            b.Step(b.O(Retrieve, "Abrir o baú de {pirate}", "treasure-chest", loc.Id));

            var win = new List<Effect> { Effect.Money(q.Reward), Effect.Item("treasure-chest"), Effect.Fame(1 + tier) };
            if (grade == MapGrade.Lendario) win.Add(Effect.Item("legendary-" + Slug(pirate) + "-relic"));
            b.Outcome("success", grade == MapGrade.Lendario
                ? "O baú de {pirate} range ao abrir. Ouro de três impérios, e por cima de tudo uma relíquia que ninguém vê há cem anos."
                : "O baú abre-se. {pirate} tinha bom gosto: moedas, joias e uma garrafa com outro mapa... vazio. Fica para a próxima.", win.ToArray());
            b.Outcome("failed", "Alguém chegou primeiro, ou o mapa mentia. Resta o buraco.");
            return q;
        }

        static string Slug(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s.ToLowerInvariant()) if (c >= 'a' && c <= 'z') sb.Append(c); else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            return sb.ToString().Trim('-');
        }
    }
}
