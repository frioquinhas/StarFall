// Item definitions, stacks and the inventory. Pure data: no scene objects, so it is testable and
// the server and every client agree on what an item id means.
// Blasters and relics are unique: their stack carries a seed that the generators expand into stats and a name.
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Explore
{
    public enum ItemKind : byte { Recurso, Valioso, Consumivel, Blaster, Reliquia, Equipamento }
    public enum Rarity : byte { Comum, Invulgar, Raro, Epico, Lendario }

    public sealed class ItemDef
    {
        public ushort Id; public string Name, Desc; public ItemKind Kind; public Rarity Rarity;
        public int Value; public float Weight; public int MaxStack; public Color Tint;
        public float Heal;    // consumables
    }

    /// <summary>One inventory slot. Seed is only used by unique items (blasters, relics).</summary>
    [Serializable]
    public struct ItemStack : INetworkSerializeByMemcpy, IEquatable<ItemStack>
    {
        public ushort Id; public ushort Count; public uint Seed;
        public ItemStack(ushort id, int count, uint seed = 0) { Id = id; Count = (ushort)Mathf.Clamp(count, 0, ushort.MaxValue); Seed = seed; }
        public bool Empty => Id == 0 || Count == 0;
        public ItemDef Def => ItemDb.Get(Id);
        public bool Equals(ItemStack o) => Id == o.Id && Count == o.Count && Seed == o.Seed;
        public override bool Equals(object obj) => obj is ItemStack o && Equals(o);
        public override int GetHashCode() => (Id * 397) ^ Count ^ (int)Seed;

        /// <summary>Display name: unique items get their generated name.</summary>
        public string Name => Def == null ? "?" : Def.Kind switch { ItemKind.Blaster => BlasterGen.Make(Seed).Name, ItemKind.Reliquia => LoreGen.RelicName(Seed), ItemKind.Equipamento => GearGen.Make(Seed).Name, _ => Def.Name };
        public Rarity Rarity => Def == null ? Rarity.Comum : Def.Kind switch { ItemKind.Blaster => BlasterGen.Make(Seed).Rarity, ItemKind.Reliquia => LoreGen.RelicRarity(Seed), ItemKind.Equipamento => GearGen.Make(Seed).Rarity, _ => Def.Rarity };
        public int UnitValue => Def == null ? 0 : Def.Kind switch { ItemKind.Blaster => BlasterGen.Make(Seed).Value, ItemKind.Reliquia => 900 + (int)LoreGen.RelicRarity(Seed) * 1400, ItemKind.Equipamento => GearGen.Make(Seed).Value, _ => Def.Value };
    }

    public static class ItemDb
    {
        // ids are part of save data and network messages: never renumber, only add
        public const ushort Ferro = 1, Eter = 2, Ambar = 3, FibraVela = 4, GasImpulso = 5, Coral = 6, PoMeteoro = 7, Escama = 8, OssoAntigo = 9, Seiva = 10;
        public const ushort Dobrao = 20, JoiaNebulosa = 21, Idolo = 22, MapaRasgado = 23, Astrolabio = 24, PerolaVazio = 25;
        public const ushort KitMedico = 40, Racao = 41, CelulaFrio = 42, Tonico = 43;
        public const ushort Blaster = 100;
        public const ushort Reliquia = 200;
        public const ushort Equipamento = 300;
        public const ushort CoroaCorsario = 26, GarrafaMapa = 27, MoedaVaharim = 28, DenteColosso = 29, CaliceSrata = 30, CaixaMusica = 31, PenaFenix = 32;
        public const ushort Cogumelo = 11, SalNebular = 12, Bronze = 13;
        public const ushort Rum = 44, GranadaEter = 45;

        static readonly Dictionary<ushort, ItemDef> defs = new();
        public static IEnumerable<ItemDef> All => defs.Values;

        static ItemDb()
        {
            void Add(ushort id, string name, ItemKind k, Rarity r, int value, float w, int stack, uint tint, string desc, float heal = 0)
                => defs[id] = new ItemDef { Id = id, Name = name, Kind = k, Rarity = r, Value = value, Weight = w, MaxStack = stack, Tint = Gen.Colors.Hex(tint), Desc = desc, Heal = heal };

            Add(Ferro, "Minério de ferro-estelar", ItemKind.Recurso, Rarity.Comum, 12, 1.5f, 50, 0x8a7f78, "Pedra pesada com veios azulados. Os estaleiros compram-na sempre.");
            Add(Eter, "Cristal de éter", ItemKind.Recurso, Rarity.Invulgar, 45, .4f, 40, 0x8fd8ff, "Zumbe baixinho. Alimenta as velas solares quando moído.");
            Add(Ambar, "Âmbar solar", ItemKind.Recurso, Rarity.Invulgar, 60, .3f, 40, 0xffb347, "Resina fóssil que guarda luz de estrelas mortas.");
            Add(FibraVela, "Fibra de vela", ItemKind.Recurso, Rarity.Comum, 18, .2f, 60, 0xe9dcc0, "Fio de planta que se tece em velas que apanham vento estelar.");
            Add(GasImpulso, "Bilha de gás de impulso", ItemKind.Recurso, Rarity.Invulgar, 70, 1f, 20, 0xb7f06a, "Combustível dos motores de cauda. Não a deixes ao sol.");
            Add(Coral, "Coral luminoso", ItemKind.Recurso, Rarity.Raro, 120, .5f, 30, 0xd18cff, "Brilha mesmo longe do mar onde cresceu.");
            Add(PoMeteoro, "Pó de meteoro", ItemKind.Recurso, Rarity.Comum, 9, .2f, 99, 0xb0a090, "Areia de ferro caída do céu. Boa para pólvora de canhão.");
            Add(Escama, "Escama de fera", ItemKind.Recurso, Rarity.Invulgar, 55, .3f, 40, 0x6aa88a, "Dura como bronze. Os armeiros forram coletes com ela.");
            Add(OssoAntigo, "Osso de colosso", ItemKind.Recurso, Rarity.Raro, 240, 2f, 10, 0xeae2c8, "Fragmento de uma fera do tamanho de um galeão.");
            Add(Seiva, "Seiva fervente", ItemKind.Recurso, Rarity.Comum, 22, .5f, 40, 0xff7a3a, "Seiva quente de árvores vulcânicas. Cura queimaduras, dizem.");

            Add(Dobrao, "Dobrão de ouro", ItemKind.Valioso, Rarity.Comum, 1, .02f, 999, 0xffd700, "Moeda pirata antiga. Aceite em qualquer porto que não faça perguntas.");
            Add(JoiaNebulosa, "Joia de nebulosa", ItemKind.Valioso, Rarity.Raro, 650, .05f, 20, 0xff6fb5, "Pedra com uma nebulosa inteira presa lá dentro.");
            Add(Idolo, "Ídolo de bronze", ItemKind.Valioso, Rarity.Invulgar, 280, 1.2f, 10, 0xc08a3e, "Figura de um deus esquecido de olhos de vidro.");
            Add(MapaRasgado, "Mapa estelar rasgado", ItemKind.Valioso, Rarity.Raro, 400, .05f, 10, 0xd9c79a, "Metade de um mapa. Alguém marcou um X num mundo distante.");
            Add(Astrolabio, "Astrolábio de latão", ItemKind.Valioso, Rarity.Invulgar, 320, 1f, 5, 0xd8a648, "Instrumento de navegação dos primeiros piratas estelares.");
            Add(PerolaVazio, "Pérola do vazio", ItemKind.Valioso, Rarity.Epico, 2200, .05f, 5, 0x3b2a6e, "Negra como o espaço e fria ao toque. Os colecionadores matam por uma.");

            Add(KitMedico, "Kit médico", ItemKind.Consumivel, Rarity.Invulgar, 80, .5f, 10, 0xff5a5a, "Ligaduras, cola de pele e um gole de rum. Cura 45.", 45);
            Add(Racao, "Ração de bordo", ItemKind.Consumivel, Rarity.Comum, 10, .3f, 20, 0xc9a26b, "Bolacha dura e carne seca. Cura 12.", 12);
            Add(CelulaFrio, "Célula de arrefecimento", ItemKind.Consumivel, Rarity.Invulgar, 40, .3f, 20, 0x7fe6ff, "Arrefece o blaster de uma vez.");
            Add(Tonico, "Tónico de coral", ItemKind.Consumivel, Rarity.Raro, 160, .3f, 10, 0xd18cff, "Cura 30 e regenera durante algum tempo.", 30);

            Add(Cogumelo, "Cogumelo-lanterna", ItemKind.Recurso, Rarity.Comum, 16, .2f, 40, 0x9cf0e0, "Brilha no escuro durante semanas. Os taberneiros usam-no como candeeiro.");
            Add(SalNebular, "Sal nebular", ItemKind.Recurso, Rarity.Invulgar, 75, .3f, 40, 0xc9a2ff, "Cristais cor de lilás que se formam onde caiu poeira de nebulosa.");
            Add(Bronze, "Sucata de bronze antigo", ItemKind.Recurso, Rarity.Comum, 20, 1f, 30, 0xb8763a, "Engrenagens e placas de máquinas que já ninguém sabe construir.");
            Add(CoroaCorsario, "Coroa de corsário", ItemKind.Valioso, Rarity.Epico, 1800, .6f, 3, 0xffcc33, "Ouro amolgado e rubis. Pertenceu a um rei pirata cujo nome se perdeu.");
            Add(GarrafaMapa, "Garrafa com mensagem", ItemKind.Valioso, Rarity.Invulgar, 150, .4f, 10, 0x7fb07a, "Um pedido de socorro de há cem anos. Os colecionadores adoram.");
            Add(MoedaVaharim, "Moeda dos Vaharim", ItemKind.Valioso, Rarity.Raro, 340, .02f, 50, 0xd8e0ff, "Prata com uma estrela de oito pontas. Vale mais do que o peso.");
            Add(DenteColosso, "Dente de colosso", ItemKind.Valioso, Rarity.Epico, 1500, 3f, 3, 0xf0e6cc, "Do tamanho de um braço. Prova de que mataste uma lenda.");
            Add(CaliceSrata, "Cálice de prata", ItemKind.Valioso, Rarity.Invulgar, 220, .5f, 10, 0xcfd6dc, "Gravado com navios de vela solar.");
            Add(CaixaMusica, "Caixa de música estelar", ItemKind.Valioso, Rarity.Raro, 520, .7f, 5, 0xd9a85b, "Toca uma canção que nenhum vivo conhece.");
            Add(PenaFenix, "Pena de fénix solar", ItemKind.Valioso, Rarity.Lendario, 4200, .05f, 3, 0xff8a2a, "Ainda quente. Diz-se que só cai de aves que voam junto às estrelas.");
            Add(Rum, "Garrafa de rum", ItemKind.Consumivel, Rarity.Comum, 25, .6f, 10, 0x8a4a1f, "Cura 20. Um pirata sem rum é só um marinheiro.", 20);
            Add(GranadaEter, "Granada de éter", ItemKind.Consumivel, Rarity.Invulgar, 90, .5f, 8, 0x9be7ff, "Esfera de vidro com éter instável. T para lançar: rebenta ao tocar ou ao fim de três segundos.");
            Add(Equipamento, "Equipamento", ItemKind.Equipamento, Rarity.Comum, 0, 1.5f, 1, 0xaa8866, "Roupa e amuletos.");
            Add(Blaster, "Blaster", ItemKind.Blaster, Rarity.Comum, 0, 2f, 1, 0xd8a648, "Arma de energia.");
            Add(Reliquia, "Relíquia", ItemKind.Reliquia, Rarity.Raro, 0, .8f, 1, 0x9cf0e0, "Objeto de uma civilização desaparecida.");
        }

        public static ItemDef Get(ushort id) => defs.TryGetValue(id, out var d) ? d : null;

        public static Color RarityColor(Rarity r) => r switch
        {
            Rarity.Invulgar => new Color(.45f, .9f, .5f),
            Rarity.Raro => new Color(.4f, .7f, 1f),
            Rarity.Epico => new Color(.8f, .5f, 1f),
            Rarity.Lendario => new Color(1f, .72f, .25f),
            _ => new Color(.9f, .88f, .82f),
        };
        public static string RarityLabel(Rarity r) => r switch { Rarity.Invulgar => "Invulgar", Rarity.Raro => "Raro", Rarity.Epico => "Épico", Rarity.Lendario => "Lendário", _ => "Comum" };
    }

    /// <summary>A pirate's pockets: a fixed number of slots, a weight limit and a purse of credits.</summary>
    public sealed class Inventory
    {
        public const int DefaultSlots = 30;
        public const float DefaultMaxWeight = 60f;

        public readonly ItemStack[] Slots;
        public float MaxWeight;
        public int Credits;
        public int Equipped = -1;   // slot index of the drawn blaster, -1 for none
        public int Coat = -1, Charm = -1, Lamp = -1;   // slots of worn gear
        public event Action Changed;

        public Inventory(int slots = DefaultSlots, float maxWeight = DefaultMaxWeight) { Slots = new ItemStack[slots]; MaxWeight = maxWeight; }

        public float Weight { get { float w = 0; foreach (var s in Slots) if (!s.Empty && s.Def != null) w += s.Def.Weight * s.Count; return w; } }

        public int Count(ushort id) { int n = 0; foreach (var s in Slots) if (s.Id == id) n += s.Count; return n; }

        /// <summary>How many of this stack fit, given free slots, stack limits and weight.</summary>
        public int RoomFor(ItemStack st)
        {
            var d = st.Def; if (d == null || st.Empty) return 0;
            int byWeight = d.Weight <= 0 ? int.MaxValue : Mathf.FloorToInt((MaxWeight - Weight) / d.Weight + 1e-4f);
            int room = 0;
            foreach (var s in Slots)
            {
                if (s.Empty) room += d.MaxStack;
                else if (s.Id == st.Id && s.Seed == st.Seed && d.MaxStack > 1) room += Mathf.Max(0, d.MaxStack - s.Count);
                if (room >= st.Count) break;
            }
            return Mathf.Max(0, Mathf.Min(room, byWeight, st.Count));
        }

        /// <summary>Adds as much as fits. Returns the number added.</summary>
        public int Add(ItemStack st)
        {
            int want = RoomFor(st); if (want <= 0) return 0;
            var d = st.Def; int left = want;
            if (d.MaxStack > 1)
                for (int i = 0; i < Slots.Length && left > 0; i++)
                    if (!Slots[i].Empty && Slots[i].Id == st.Id && Slots[i].Seed == st.Seed)
                    {
                        int put = Mathf.Min(left, d.MaxStack - Slots[i].Count);
                        if (put > 0) { Slots[i].Count += (ushort)put; left -= put; }
                    }
            for (int i = 0; i < Slots.Length && left > 0; i++)
                if (Slots[i].Empty) { int put = Mathf.Min(left, d.MaxStack); Slots[i] = new ItemStack(st.Id, put, st.Seed); left -= put; }
            Changed?.Invoke();
            return want - left;
        }

        /// <summary>Removes up to count from one slot. Returns what was removed.</summary>
        public ItemStack Take(int slot, int count)
        {
            if (slot < 0 || slot >= Slots.Length || Slots[slot].Empty) return default;
            var s = Slots[slot]; int n = Mathf.Min(count, s.Count);
            var taken = new ItemStack(s.Id, n, s.Seed);
            s.Count -= (ushort)n; Slots[slot] = s.Count == 0 ? default : s;
            if (Slots[slot].Empty) { if (Equipped == slot) Equipped = -1; if (Coat == slot) Coat = -1; if (Charm == slot) Charm = -1; if (Lamp == slot) Lamp = -1; }
            Changed?.Invoke();
            return taken;
        }

        public bool TakeId(ushort id, int count)
        {
            if (Count(id) < count) return false;
            for (int i = 0; i < Slots.Length && count > 0; i++) if (Slots[i].Id == id) count -= Take(i, count).Count;
            return true;
        }

        public ItemStack EquippedBlaster => Equipped >= 0 && Equipped < Slots.Length && Slots[Equipped].Id == ItemDb.Blaster ? Slots[Equipped] : default;

        /// <summary>Sells everything that is not a blaster, consumable or relic. Returns credits gained.</summary>
        public int SellLoot(float priceFactor = 1f)
        {
            int gained = 0;
            for (int i = 0; i < Slots.Length; i++)
            {
                var s = Slots[i]; if (s.Empty) continue;
                var k = s.Def.Kind;
                if ((k == ItemKind.Recurso || k == ItemKind.Valioso) && !IsWorn(i)) { gained += Mathf.RoundToInt(s.UnitValue * s.Count * priceFactor); Slots[i] = default; }
            }
            Credits += gained;
            if (gained > 0) Changed?.Invoke();
            return gained;
        }

        public void Touch() => Changed?.Invoke();

        public GearSpec Worn(GearSlot slot)
        {
            int i = slot == GearSlot.Casaco ? Coat : slot == GearSlot.Amuleto ? Charm : Lamp;
            return i >= 0 && i < Slots.Length && Slots[i].Id == ItemDb.Equipamento ? GearGen.Make(Slots[i].Seed) : null;
        }
        public float Armor { get { var c = Worn(GearSlot.Casaco); return c != null ? c.Armor : 0; } }
        public float Regen { get { var c = Worn(GearSlot.Amuleto); return c != null ? c.Regen : 0; } }

        /// <summary>Wear a gear item in its slot (or take it off if it is already worn).</summary>
        public void Wear(int slot)
        {
            if (slot < 0 || slot >= Slots.Length || Slots[slot].Id != ItemDb.Equipamento) return;
            var g = GearGen.Make(Slots[slot].Seed);
            ref int target = ref Coat; if (g.Slot == GearSlot.Amuleto) target = ref Charm; else if (g.Slot == GearSlot.Lanterna) target = ref Lamp;
            target = target == slot ? -1 : slot;
            Changed?.Invoke();
        }
        public bool IsWorn(int slot) => slot >= 0 && (slot == Coat || slot == Charm || slot == Lamp);

        // ---- save format: "credits;equipped;id:count:seed,...;coat;charm;lamp" ----
        public string Serialize()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(Credits).Append(';').Append(Equipped).Append(';');
            for (int i = 0; i < Slots.Length; i++) { var s = Slots[i]; if (i > 0) sb.Append(','); sb.Append(s.Id).Append(':').Append(s.Count).Append(':').Append(s.Seed); }
            sb.Append(';').Append(Coat).Append(';').Append(Charm).Append(';').Append(Lamp);
            return sb.ToString();
        }

        public bool Deserialize(string data)
        {
            if (string.IsNullOrEmpty(data)) return false;
            var parts = data.Split(';'); if (parts.Length < 3) return false;
            if (!int.TryParse(parts[0], out var cr) || !int.TryParse(parts[1], out var eq)) return false;
            var items = parts[2].Split(',');
            Array.Clear(Slots, 0, Slots.Length);
            for (int i = 0; i < items.Length && i < Slots.Length; i++)
            {
                var f = items[i].Split(':'); if (f.Length < 3) continue;
                if (ushort.TryParse(f[0], out var id) && ushort.TryParse(f[1], out var n) && uint.TryParse(f[2], out var seed) && ItemDb.Get(id) != null)
                    Slots[i] = new ItemStack(id, n, seed);
            }
            Credits = Mathf.Max(0, cr); Equipped = eq >= 0 && eq < Slots.Length && Slots[eq].Id == ItemDb.Blaster ? eq : -1;
            int Gear(int idx) => parts.Length > idx && int.TryParse(parts[idx], out var v) && v >= 0 && v < Slots.Length && Slots[v].Id == ItemDb.Equipamento ? v : -1;
            Coat = Gear(3); Charm = Gear(4); Lamp = Gear(5);
            Changed?.Invoke();
            return true;
        }
    }
}
