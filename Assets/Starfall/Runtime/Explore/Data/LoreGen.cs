// Small grammars for names and lore: ruins, caves, wrecks, relics and monolith inscriptions.
// No language model: deterministic tables, so every player reads the same history in the same place.
using Starfall.Core;
using Starfall.Gen;

namespace Starfall.Explore
{
    public static class LoreGen
    {
        static readonly string[] Peoples = { "os Vaharim", "os Tecelões de Sol", "a Primeira Armada", "os Cantores de Coral", "os Ourives do Vazio", "a Ordem da Maré Alta", "os Lanterneiros", "os Filhos de Ossário" };
        static readonly string[] Eras = { "Era das Velas Brancas", "Era do Grande Silêncio", "Era das Marés de Fogo", "Era dos Faróis", "Era da Coroa Partida" };
        static readonly string[] Fates = { "desapareceram numa só noite", "fugiram de uma tempestade estelar", "foram engolidos pela areia", "partiram atrás de uma estrela que caía", "afundaram-se em guerras entre irmãos", "fecharam as portas e nunca mais as abriram" };
        static readonly string[] Places = { "Templo", "Cidadela", "Observatório", "Necrópole", "Farol", "Santuário", "Arquivo", "Mercado" };
        static readonly string[] Adjs = { "Afundado", "dos Ecos", "das Mil Velas", "Esquecido", "de Cinza", "Partido", "das Marés", "do Sol Velho" };
        static readonly string[] Captains = { "Malvina Corvo", "Josué Brandão", "Isolda Ferrugem", "Bartolo Seis-Dedos", "Nhara Vento-Frio", "Tibério Lanterna", "Ofélia Dentes-de-Ouro", "Amaro Caveira" };
        static readonly string[] Causes = { "uma tempestade de iões", "um motim a bordo", "fogo de canhões da Coroa", "um monstro das nuvens", "um erro de navegação", "a ganância do imediato" };
        static readonly string[] Ships = { "Andorinha Negra", "Rainha do Vazio", "Sete Mares", "Velha Teimosa", "Promessa de Prata", "Cauda de Cometa", "Viúva Alegre" };
        static readonly string[] RelicNouns = { "Máscara", "Coroa", "Lâmina", "Bússola", "Cálice", "Chave", "Esfera", "Lira", "Ampulheta", "Sino" };
        static readonly string[] RelicOf = { "do Sol Afogado", "dos Vaharim", "da Primeira Maré", "do Farol Cego", "das Mil Vozes", "do Vazio Cantante", "de Coral Eterno", "da Estrela Errante" };

        public static string RuinName(Rng r) => $"{r.Pick(Places)} {r.Pick(Adjs)}";
        public static string RuinLore(Rng r) => $"Construído por {r.Pick(Peoples)} na {r.Pick(Eras)}. Dizem que {r.Pick(Fates)}.";
        public static string CaveName(Rng r) => r.Pick(new[] { "Gruta", "Caverna", "Fenda", "Garganta" }) + " " + r.Pick(new[] { "dos Ecos", "do Cristal", "Funda", "do Lamento", "da Fera", "Azul", "das Raízes" });
        public static string WreckName(Rng r, out string lore)
        {
            var ship = r.Pick(Ships); var cap = r.Pick(Captains);
            lore = $"Aqui caiu a {ship}, comandada por {cap} e derrubada por {r.Pick(Causes)}. O porão ainda não foi todo saqueado.";
            return "Destroços da " + ship;
        }
        public static string OutpostName(Rng r) => "Posto " + SystemGenerator.Name(r, 2, 2) + " " + r.Pick(new[] { "abandonado", "de mineração", "de contrabando", "da Companhia", "de vigia" });
        public static string CacheLore(Rng r) => $"Um X de pedras. {r.Pick(Captains)} enterrou aqui parte do saque da {r.Pick(Ships)}.";
        public static string LairName(Rng r, string beast) => $"Covil de {beast}";
        public static string NestName(Rng r, string beast) => $"Ninho de {beast}";
        public static string Inscription(Rng r)
            => $"«Na {r.Pick(Eras)}, {r.Pick(Peoples)} ergueram esta pedra. Quem a ler saiba: {r.Pick(new[] { "o tesouro dorme onde a sombra do colosso cai ao meio-dia", "três luas apontam para a porta escondida", "nenhum navio que partiu daqui voltou", "o fogo do céu voltará", "a chave está no ventre da fera" })}.»";

        public static string RelicName(uint seed) { var r = new Rng(seed ^ 0xA5A5u); return $"{r.Pick(RelicNouns)} {r.Pick(RelicOf)}"; }
        public static Rarity RelicRarity(uint seed) => (Rarity)(2 + (seed % 3));   // relics are always Raro, Épico or Lendário
    }
}
