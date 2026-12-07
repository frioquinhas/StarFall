// Free, deterministic text: names and mission texts built from grammars with per-faction vocabulary.
// No language model, no cost per use. Every string comes from the quest's own random stream, so the
// same quest always reads the same way.
using System;
using System.Collections.Generic;
using System.Text;
using Starfall.Core;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    public static class TextForge
    {
        static readonly string[] Syl = { "ka", "vel", "or", "rin", "tha", "mar", "sel", "dra", "qui", "zen", "lo", "bar", "neth", "ys", "ca", "dor", "fen", "ira", "mo", "sab", "tor", "vex", "ul", "gar", "ae", "lis", "pha", "ro", "sti", "ven" };

        static readonly Dictionary<Faction, string[]> FirstNames = new()
        {
            { Faction.Coroa,     new[] { "Afonso", "Leonor", "Duarte", "Beatriz", "Henrique", "Filipa", "Sebastião", "Isabel" } },
            { Faction.Companhia, new[] { "Ambrósio", "Clotilde", "Gaspar", "Matilde", "Bartolomeu", "Ofélia", "Teodoro", "Adelaide" } },
            { Faction.Irmandade, new[] { "Rato", "Brasa", "Ossada", "Gaivota", "Fumo", "Dente", "Corisco", "Maré" } },
            { Faction.Livre,     new[] { "Tomé", "Inês", "Joaquim", "Rosa", "Simão", "Luz", "Vicente", "Aurora" } },
        };
        static readonly Dictionary<Faction, string[]> Titles = new()
        {
            { Faction.Coroa,     new[] { "Almirante", "Capitão-de-mar", "Governador", "Comandante", "Lorde" } },
            { Faction.Companhia, new[] { "Intendente", "Mercador", "Diretora", "Contabilista-mor", "Armador" } },
            { Faction.Irmandade, new[] { "Capitão", "Contramestre", "Corsária", "Velho", "Artilheiro" } },
            { Faction.Livre,     new[] { "Colono", "Ancião", "Mecânica", "Pescador de gás", "Prospetora" } },
        };
        static readonly string[] Epithets = { "o Rubro", "Mão-de-Ferro", "a Silenciosa", "Olho-de-Vidro", "o Breve", "Sete-Velas", "Barba-de-Cinza", "a Ruiva", "Dente-de-Ouro", "o Manco" };
        static readonly string[] ShipA = { "Fortuna", "Viúva", "Gaivota", "Sereia", "Tormenta", "Esperança", "Rainha", "Lança", "Pérola", "Andorinha" };
        static readonly string[] ShipB = { "Negra", "de Bronze", "Solar", "Errante", "das Marés", "Rubra", "do Norte", "Dourada", "Silenciosa", "Real" };
        static readonly string[] Treasures = { "a Coroa de Âmbar", "o Cofre dos Sete Ventos", "as Velas de Luz Vélari", "o Coração da Nebulosa", "a Bússola Sem Norte", "o Ouro do Almirante Afogado", "o Ídolo de Cristal Estelar" };
        static readonly string[] Goods = { "especiarias de gás", "cristais de salto", "rum de nebulosa", "armas de raios", "medicamentos", "minério de luz", "relíquias Vélari" };
        static readonly string[] Monsters = { "Leviatã de Poeira", "Serpente de Cinza", "Devorador de Cascos", "Mãe das Profundezas", "Besta de Âmbar", "Rainha dos Penhascos" };

        public static string Word(Rng r) { var s = ""; int n = r.Int(2, 3); for (int i = 0; i < n; i++) s += r.Pick(Syl); return Cap(s); }
        public static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        public static CastMember Person(Rng r, Faction f, string id)
        {
            string name = r.Pick(FirstNames[f]) + (r.Chance(0.5f) ? " " + r.Pick(Epithets) : " " + Word(r));
            return new CastMember { Id = id, Name = name, Title = r.Pick(Titles[f]), Faction = f, Created = true };
        }

        public static string ShipName(Rng r) => r.Pick(ShipA) + " " + r.Pick(ShipB);
        public static string Treasure(Rng r) => r.Pick(Treasures);
        public static string Good(Rng r) => r.Pick(Goods);
        public static string Monster(Rng r, string world) => r.Pick(Monsters) + " de " + world;

        /// <summary>Fills {key} placeholders. Variants separated by '|' inside [ ] are picked at random: "[olá|bom dia]".</summary>
        public static string Fill(Rng r, string template, IReadOnlyDictionary<string, string> vars)
        {
            var sb = new StringBuilder(template.Length + 32);
            for (int i = 0; i < template.Length; i++)
            {
                char c = template[i];
                if (c == '{')
                {
                    int end = template.IndexOf('}', i);
                    string key = template.Substring(i + 1, end - i - 1);
                    sb.Append(vars.TryGetValue(key, out var v) ? v : key);
                    i = end;
                }
                else if (c == '[')
                {
                    int end = template.IndexOf(']', i);
                    var options = template.Substring(i + 1, end - i - 1).Split('|');
                    sb.Append(Fill(r, options[Math.Min(options.Length - 1, (int)(r.Next() * options.Length))], vars));
                    i = end;
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string FactionName(Faction f) => FactionRules.Get(f).Label;
    }
}
