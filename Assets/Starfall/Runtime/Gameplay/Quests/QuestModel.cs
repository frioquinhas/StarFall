// Data model for generated missions. Plain C#, serialisable, no Unity types.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    public enum LocationKind : byte { Planet, Moon, Station, FloatingPort, Nebula, Ruin, AsteroidBelt, Wreck, DeepSpace }

    [Serializable]
    public sealed class Location
    {
        public string Id;            // stable, e.g. "planet:3", "nebula:0"
        public string Name;
        public LocationKind Kind;
        public Faction Controller;
        public int Danger;           // 0 safe .. 3 deadly
        public override string ToString() => Name;
    }

    public enum TensionKind : byte
    {
        RichRoute,      // a faction moves valuables along a route
        ShipWanted,     // someone wants a particular ship
        Prisoner,       // someone is held captive
        MonsterThreat,  // a creature terrorises a world
        LostTreasure,   // history left treasure without an owner
        Shortage,       // a sector lacks or bans a good
        Mystery,        // a colony was destroyed or vanished
        Oppression,     // a faction crushes a colony
        Rivalry,        // a legendary captain challenges the player
        Revenge,        // a faction or NPC wants payback for something that happened
        Bounty          // a price on someone's head (a rival captain or another player)
    }

    [Serializable]
    public sealed class Tension
    {
        public TensionKind Kind;
        public Faction Party;        // who wants something done (the quest giver's side)
        public Faction Opponent;     // who stands in the way
        public string LocationId;
        public string Subject;       // free text key: a ship id, an NPC id, a good
        public float Weight = 1f;    // how pressing it is
        public string SourceFactId;  // the world fact it came from, if any
        public string ForPlayer;     // personal tension: only offered to this player
        public int Value;            // money at stake when known (a bounty's amount)
    }

    public enum Pattern : byte
    {
        ConvoyRaid, ShipTheftContract, Rescue, MonsterHunt, LostTreasure,
        Smuggling, Investigation, Rebellion, CaptainDuel, BountyHunt,
        Escort, Salvage, Sabotage, Heist   // added later: keep at the end, values are saved
    }

    public enum Role : byte { Giver, Target, Rival, Victim, Contact, Guardian, Culprit }

    public enum Approach : byte { Force, Stealth, Talk }

    public enum ObjectiveKind : byte
    {
        GoTo, Scan, Talk, Board, StealShip, Retrieve, Defeat, Deliver, Escape, Defend, Choose
    }

    [Serializable]
    public sealed class Objective
    {
        public ObjectiveKind Kind;
        public Approach Approach;
        public string TargetId;      // what must be acted on (cast id, item id, ship id) or null for "any"
        public string LocationId;
        public int Count = 1;
        public int Progress;
        public string Text;
        public bool Done => Progress >= Count;
    }

    /// <summary>One beat of a quest. Completing any one of its options completes the step (different approaches).</summary>
    [Serializable]
    public sealed class QuestStep
    {
        public string Id;
        public List<Objective> Options = new();
        public bool Optional;
        public string SubQuestId;    // a nested quest that unlocks this step
        public bool Done;
    }

    public enum EffectKind : byte { Money, Esteem, Fame, AddFact, KillNpc, Item, ShipReward }

    [Serializable]
    public struct Effect
    {
        public EffectKind Kind;
        public Faction Faction;
        public float Amount;
        public string Key;           // fact kind, item id, npc id
        public string Value;         // fact subject, extra data

        public static Effect Money(int amount) => new Effect { Kind = EffectKind.Money, Amount = amount };
        public static Effect Esteem(Faction f, float amount) => new Effect { Kind = EffectKind.Esteem, Faction = f, Amount = amount };
        public static Effect Fame(float amount) => new Effect { Kind = EffectKind.Fame, Amount = amount };
        public static Effect Fact(string kind, string subject, string data = null) => new Effect { Kind = EffectKind.AddFact, Key = kind, Value = subject + (data == null ? "" : "|" + data) };
        public static Effect Kill(string npcId) => new Effect { Kind = EffectKind.KillNpc, Key = npcId };
        public static Effect Item(string itemId) => new Effect { Kind = EffectKind.Item, Key = itemId };
    }

    [Serializable]
    public sealed class Outcome
    {
        public string Id;
        public string Text;
        public List<Effect> Effects = new();
    }

    public enum QuestState : byte { Offered, Active, Done, Failed, Expired }

    [Serializable]
    public sealed class CastMember
    {
        public string Id;            // stable npc id
        public string Name;
        public string Title;         // "Capitão", "Mercadora"...
        public Faction Faction;
        public bool Created;         // true if the generator invented them (they now exist permanently)
    }

    [Serializable]
    public sealed class Quest
    {
        public string Id;
        public uint Seed;
        public Pattern Pattern;
        public Tension Tension;
        public string LocationId;
        public Dictionary<Role, CastMember> Cast = new();
        public string Title;
        public string Briefing;
        public string Complication;
        public List<QuestStep> Steps = new();
        public List<Outcome> Outcomes = new();
        public int Reward;
        public int Difficulty;       // 1..5
        public bool Story;           // part of the main campaign
        public bool Legendary;       // unique per address, never offered again once done
        public string ParentId;      // set on sub-quests
        public int Depth;
        public QuestState State = QuestState.Offered;
        public double ExpiresAt = double.MaxValue;

        public QuestStep Current
        {
            get { foreach (var s in Steps) if (!s.Done && !s.Optional) return s; return null; }
        }
    }
}
