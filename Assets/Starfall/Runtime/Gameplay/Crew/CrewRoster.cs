// The player's crew: people with names, a job aboard, a skill, a temperament and a loyalty that moves with what
// the captain does. They want wages every game day and a share of the loot; they like some deeds and hate
// others; when loyalty sinks too far some desert and, with enough of them unhappy, they mutiny.
// Pure C#: the server adapter pays wages from the wallet and feeds quest outcomes in.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;

namespace Starfall.Gameplay.Crews
{
    public enum CrewRole : byte { Artilheiro, Navegador, Contramestre, Engenheiro, Medico, Vigia, Cozinheiro, Abordador }

    [Flags]
    public enum Trait : byte
    {
        None = 0,
        Honrado = 1,      // hates betrayal and killing the helpless
        Ganancioso = 2,   // loves loot, hates going unpaid
        Sanguinario = 4,  // loves fights and kills, bored by talk
        Idealista = 8,    // loves freeing colonies and rescues, hates the Crown and the Company
        Cobarde = 16,     // hates danger, deserts first
        Leal = 32,        // loyalty falls slowly
    }

    [Serializable]
    public sealed class CrewMember
    {
        public string Id;
        public string Name;
        public CrewRole Role;
        public int Skill;          // 1..5
        public Trait Traits;
        public float Loyalty;      // 0..100
        public int Wage;           // coins per game day
        public double JoinedAt;
        public bool Has(Trait t) => (Traits & t) != 0;
    }

    public enum CrewEventKind : byte { Joined, Left, Deserted, Approved, Disapproved, Unpaid, Mutiny, Paid }

    public readonly struct CrewEvent
    {
        public readonly CrewEventKind Kind; public readonly string MemberId; public readonly string Text;
        public CrewEvent(CrewEventKind k, string id, string text) { Kind = k; MemberId = id; Text = text; }
    }

    public sealed class CrewRoster
    {
        public const int MaxCrew = 12;
        public const float DesertBelow = 12f;
        public const float MutinyAverage = 25f;
        public readonly List<CrewMember> Members = new();
        public int Capacity = MaxCrew;   // grows with the captain's Leadership talent
        public int LastPaidDay = -1;

        public float Morale
        {
            get
            {
                if (Members.Count == 0) return 50f;
                float s = 0; foreach (var m in Members) s += m.Loyalty;
                return s / Members.Count;
            }
        }

        /// <summary>Sum of skill for a role (0 if nobody does that job). Other systems turn it into bonuses: reload speed, scan range, repairs, healing...</summary>
        public int SkillIn(CrewRole role)
        {
            int s = 0; foreach (var m in Members) if (m.Role == role) s += m.Skill;
            return s;
        }

        /// <summary>A 0..1 multiplier from morale: unhappy crews work badly.</summary>
        public float Efficiency => Math.Clamp(0.5f + Morale / 100f, 0.5f, 1.25f);

        public int DailyWages { get { int w = 0; foreach (var m in Members) w += m.Wage; return w; } }

        public bool Hire(CrewMember c, double now, List<CrewEvent> log)
        {
            if (Members.Count >= Capacity || Members.Exists(m => m.Id == c.Id)) return false;
            c.JoinedAt = now;
            Members.Add(c);
            log?.Add(new CrewEvent(CrewEventKind.Joined, c.Id, $"{c.Name} juntou-se à tripulação ({CrewForge.RoleLabel(c.Role)})."));
            return true;
        }

        public bool Dismiss(string id, List<CrewEvent> log)
        {
            int i = Members.FindIndex(m => m.Id == id);
            if (i < 0) return false;
            var m = Members[i];
            Members.RemoveAt(i);
            foreach (var o in Members) Shift(o, -2f); // the rest notice
            log?.Add(new CrewEvent(CrewEventKind.Left, id, $"{m.Name} desembarcou."));
            return true;
        }

        /// <summary>Pays every game day that went by. Returns what was paid; unpaid days hurt loyalty.</summary>
        public int PayWages(int today, ref int wallet, List<CrewEvent> log)
        {
            if (LastPaidDay < 0) { LastPaidDay = today; return 0; }
            int paid = 0;
            while (LastPaidDay < today)
            {
                LastPaidDay++;
                int owed = DailyWages;
                if (owed == 0) continue;
                if (wallet >= owed)
                {
                    wallet -= owed; paid += owed;
                    foreach (var m in Members) Shift(m, m.Has(Trait.Ganancioso) ? 1.5f : 1f);
                }
                else
                {
                    foreach (var m in Members) Shift(m, m.Has(Trait.Ganancioso) ? -15f : -8f);
                    log?.Add(new CrewEvent(CrewEventKind.Unpaid, null, "Não houve dinheiro para os salários. A tripulação resmunga."));
                }
            }
            if (paid > 0) log?.Add(new CrewEvent(CrewEventKind.Paid, null, $"Salários pagos: {paid} moedas."));
            Settle(log);
            return paid;
        }

        /// <summary>The crew's cut of a reward (10%, 15% if greedy hands aboard). Paying it lifts loyalty.</summary>
        public int TakeShare(int reward)
        {
            if (Members.Count == 0 || reward <= 0) return 0;
            bool greedy = Members.Exists(m => m.Has(Trait.Ganancioso));
            int share = (int)(reward * (greedy ? 0.15f : 0.10f));
            foreach (var m in Members) Shift(m, m.Has(Trait.Ganancioso) ? 4f : 2f);
            return share;
        }

        /// <summary>How the crew feels about how a job ended.</summary>
        public void React(Quest q, Outcome o, List<CrewEvent> log)
        {
            if (Members.Count == 0 || o == null) return;
            string id = o.Id ?? "";
            bool betrayal = id.Contains("sellout") || id.Contains("betray") || id.Contains("trair") || id.Contains("vender");
            bool failed = id == "failed";
            bool freed = q.Pattern == Pattern.Rebellion || q.Pattern == Pattern.Rescue || id.Contains("free") || id.Contains("libert");
            bool violent = q.Pattern is Pattern.ConvoyRaid or Pattern.MonsterHunt or Pattern.CaptainDuel or Pattern.BountyHunt;
            bool talk = id == "alliance";
            bool tyranny = id.Contains("coroa") || id.Contains("kade");
            CrewMember loudestFor = null, loudestAgainst = null; float best = 0, worst = 0;
            foreach (var m in Members)
            {
                float d = failed ? -3f : 2f;
                if (betrayal) d += m.Has(Trait.Honrado) ? -12f : m.Has(Trait.Ganancioso) ? 3f : -3f;
                if (freed) d += m.Has(Trait.Idealista) ? 8f : m.Has(Trait.Honrado) ? 4f : 0f;
                if (violent) d += m.Has(Trait.Sanguinario) ? 5f : m.Has(Trait.Cobarde) ? -4f : 0f;
                if (talk) d += m.Has(Trait.Sanguinario) ? -3f : 2f;
                if (tyranny) d += m.Has(Trait.Idealista) ? -20f : 0f;
                if (q.Story) d += 2f;
                Shift(m, d);
                if (d > best) { best = d; loudestFor = m; }
                if (d < worst) { worst = d; loudestAgainst = m; }
            }
            if (loudestFor != null && best >= 5) log?.Add(new CrewEvent(CrewEventKind.Approved, loudestFor.Id, $"{loudestFor.Name} aprova: \"{CrewForge.Approve(loudestFor)}\""));
            if (loudestAgainst != null && worst <= -5) log?.Add(new CrewEvent(CrewEventKind.Disapproved, loudestAgainst.Id, $"{loudestAgainst.Name} não gostou: \"{CrewForge.Disapprove(loudestAgainst)}\""));
            Settle(log);
        }

        /// <summary>Danger felt aboard (ship badly damaged, boarded, robbed). Cowards suffer most.</summary>
        public void Hardship(float amount, List<CrewEvent> log)
        {
            foreach (var m in Members) Shift(m, -amount * (m.Has(Trait.Cobarde) ? 2f : m.Has(Trait.Sanguinario) ? 0.3f : 1f));
            Settle(log);
        }

        /// <summary>Desertions and mutiny. A mutiny returns true once and resets the crew to the unhappy core.</summary>
        public bool Settle(List<CrewEvent> log)
        {
            for (int i = Members.Count - 1; i >= 0; i--)
            {
                var m = Members[i];
                if (m.Loyalty >= DesertBelow) continue;
                Members.RemoveAt(i);
                log?.Add(new CrewEvent(CrewEventKind.Deserted, m.Id, $"{m.Name} desertou durante a noite."));
            }
            if (Members.Count >= 3 && Morale < MutinyAverage)
            {
                // the most loyal hands stay with the captain, the rest leave together
                Members.Sort((a, b) => b.Loyalty.CompareTo(a.Loyalty));
                int keep = Math.Max(1, Members.Count / 3);
                var leader = Members[Members.Count - 1];
                Members.RemoveRange(keep, Members.Count - keep);
                foreach (var m in Members) m.Loyalty = Math.Max(m.Loyalty, 40f);
                log?.Add(new CrewEvent(CrewEventKind.Mutiny, leader.Id, $"MOTIM! {leader.Name} levou metade da tripulação. Ficaram {Members.Count}."));
                return true;
            }
            return false;
        }

        static void Shift(CrewMember m, float d)
        {
            if (d < 0 && m.Has(Trait.Leal)) d *= 0.5f;
            m.Loyalty = Math.Clamp(m.Loyalty + d, 0f, 100f);
        }
    }

    public static class CrewForge
    {
        static readonly string[] First = { "Bento", "Inês", "Tomé", "Zuleica", "Orlando", "Mafalda", "Ruy", "Brites", "Tibúrcio", "Leonor", "Gaspar", "Ondina", "Vasco", "Yara", "Simão", "Quitéria", "Afonso", "Celeste", "Duarte", "Nádia" };
        static readonly string[] Nick = { "o Ruivo", "Mão-de-Ferro", "Sete-Vidas", "a Silenciosa", "Barbas", "Olho-de-Vidro", "Pé-Leve", "o Velho", "Faísca", "Âncora", "a Lebre", "Trovão", "Meia-Lua", "Cicatriz" };
        static readonly string[] Species = { "humano", "vélari", "felino", "anfíbio", "rochoso", "autómato" };

        public static string RoleLabel(CrewRole r) => r switch
        {
            CrewRole.Artilheiro => "artilheiro", CrewRole.Navegador => "navegador", CrewRole.Contramestre => "contramestre",
            CrewRole.Engenheiro => "engenheiro", CrewRole.Medico => "médico", CrewRole.Vigia => "vigia",
            CrewRole.Cozinheiro => "cozinheiro", _ => "abordador"
        };

        /// <summary>People looking for a berth at a port this game day. Better hands show up for famous captains.</summary>
        public static List<CrewMember> Candidates(string seed, string locationId, int epoch, float fame, int count = 3)
        {
            var r = Rng.Stream(seed, $"crew:{locationId}:{epoch}");
            var res = new List<CrewMember>();
            for (int i = 0; i < count; i++)
            {
                var role = (CrewRole)r.Int(0, 7);
                int skill = Math.Clamp(r.Int(1, 3) + (fame > 60 ? r.Int(0, 2) : fame > 25 ? r.Int(0, 1) : 0), 1, 5);
                Trait t = Trait.None;
                Trait[] all = { Trait.Honrado, Trait.Ganancioso, Trait.Sanguinario, Trait.Idealista, Trait.Cobarde, Trait.Leal };
                t |= r.Pick(all);
                if (r.Chance(0.35f)) t |= r.Pick(all);
                res.Add(new CrewMember
                {
                    Id = $"crew:{locationId}:{epoch}:{i}",
                    Name = r.Pick(First) + " " + r.Pick(Nick),
                    Role = role, Skill = skill, Traits = t,
                    Loyalty = 45f + r.Int(0, 20),
                    Wage = 8 + skill * skill * 4 + ((t & Trait.Ganancioso) != 0 ? 10 : 0),
                });
            }
            return res;
        }

        /// <summary>A named character from a story who joins for free, skilled and loyal.</summary>
        public static CrewMember Companion(CastMember npc)
        {
            string t = (npc.Title ?? "").ToLowerInvariant();
            var role = t.Contains("cozinh") ? CrewRole.Cozinheiro : t.Contains("cart") || t.Contains("naveg") ? CrewRole.Navegador :
                       t.Contains("arpo") || t.Contains("caç") || t.Contains("artil") ? CrewRole.Artilheiro : t.Contains("médic") || t.Contains("curand") ? CrewRole.Medico :
                       t.Contains("engen") || t.Contains("mecân") ? CrewRole.Engenheiro : CrewRole.Contramestre;
            return new CrewMember { Id = npc.Id, Name = npc.Name, Role = role, Skill = 5, Traits = Trait.Leal | Trait.Honrado, Loyalty = 80f, Wage = 0 };
        }

        public static string Describe(CrewMember m, Rng r)
        {
            var traits = new List<string>();
            foreach (Trait t in Enum.GetValues(typeof(Trait))) if (t != Trait.None && m.Has(t)) traits.Add(t.ToString().ToLowerInvariant());
            return $"{m.Name}, {RoleLabel(m.Role)} {r.Pick(Species)}, perícia {m.Skill}/5, {string.Join(" e ", traits)}. Pede {m.Wage} moedas por dia.";
        }

        public static string Approve(CrewMember m) =>
            m.Has(Trait.Idealista) ? "É por isto que voamos." :
            m.Has(Trait.Sanguinario) ? "Isso é que foi luta!" :
            m.Has(Trait.Ganancioso) ? "Ouro no porão, sorriso na cara." :
            m.Has(Trait.Honrado) ? "Fizeste o que estava certo, capitão." : "Bom trabalho, capitão.";

        public static string Disapprove(CrewMember m) =>
            m.Has(Trait.Honrado) ? "Não foi para isto que assinei." :
            m.Has(Trait.Cobarde) ? "Ainda nos matas a todos." :
            m.Has(Trait.Idealista) ? "Estamos a ficar iguais a eles." :
            m.Has(Trait.Ganancioso) ? "Tanto risco por tão pouco?" : "Hmpf.";
    }
}
