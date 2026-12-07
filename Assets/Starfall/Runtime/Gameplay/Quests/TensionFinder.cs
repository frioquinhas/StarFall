// Finds what the world wants. Tensions come from two sources:
//  1. world facts (a convoy was lost -> revenge; a colony was destroyed -> mystery), so stories chain;
//  2. a seeded background per location (every port has its prisoners, rumours and rich routes),
//     so a brand-new universe already has adventures.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    public static class TensionFinder
    {
        public static List<Tension> Find(WorldContext ctx, FactStore facts, double now, int epoch)
        {
            var list = new List<Tension>();
            FromFacts(ctx, facts, now, list);
            foreach (var loc in ctx.Locations) Background(ctx, loc, epoch, list);
            return list;
        }

        static void FromFacts(WorldContext ctx, FactStore facts, double now, List<Tension> list)
        {
            const double window = 3 * ReputationBook.SecondsPerGameDay;
            var all = facts.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var f = all[i];
                if (now - f.At > window) break;   // facts are stored in time order; older ones have faded
                // recent facts weigh more
                float fresh = (float)System.Math.Max(0.2, 1.0 - (now - f.At) / window);
                switch (f.Kind)
                {
                    case FactKinds.ConvoyLost:
                        if (TryFaction(f.Data, out var victim))
                            list.Add(new Tension { Kind = TensionKind.Revenge, Party = victim, Opponent = Faction.Irmandade, LocationId = f.Subject, Subject = f.CausedBy, Weight = 2.5f * fresh, SourceFactId = f.Id });
                        break;
                    case FactKinds.ColonyLost:
                        list.Add(new Tension { Kind = TensionKind.Mystery, Party = Faction.Livre, Opponent = TryFaction(f.Data, out var culprit) ? culprit : Faction.Coroa, LocationId = f.Subject, Weight = 2f * fresh, SourceFactId = f.Id });
                        break;
                    case FactKinds.NpcWronged:
                        // the captain you robbed hires someone to get even: becomes a duel or a theft contract
                        list.Add(new Tension { Kind = TensionKind.Rivalry, Party = Faction.Irmandade, Opponent = Faction.Livre, LocationId = Pick(ctx, f.Subject), Subject = f.Subject, Weight = 2f * fresh, SourceFactId = f.Id });
                        break;
                    case FactKinds.ShipStolen:
                        if (TryFaction(f.Data, out var owner))
                            list.Add(new Tension { Kind = TensionKind.ShipWanted, Party = owner, Opponent = Faction.Irmandade, LocationId = f.Subject, Subject = f.CausedBy, Weight = 1.5f * fresh, SourceFactId = f.Id });
                        break;
                    case FactKinds.ColonyFreed:
                        if (TryFaction(f.Data, out var oppressor))
                            list.Add(new Tension { Kind = TensionKind.Revenge, Party = oppressor, Opponent = Faction.Livre, LocationId = f.Subject, Weight = 2f * fresh, SourceFactId = f.Id });
                        break;
                    case Galaxy.SimFacts.ConvoyLaunched:
                    {
                        var parts = (f.Data ?? "").Split('|');
                        if (parts.Length == 2 && System.Enum.TryParse(parts[1], out Faction owner2))
                            list.Add(new Tension { Kind = TensionKind.RichRoute, Party = Faction.Irmandade, Opponent = owner2, LocationId = f.Subject, Weight = 1.8f * fresh, SourceFactId = f.Id });
                        break;
                    }
                    case Galaxy.SimFacts.TerritoryChanged:
                    {
                        var parts = (f.Data ?? "").Split('>');
                        if (parts.Length == 2 && System.Enum.TryParse(parts[0], out Faction old) && System.Enum.TryParse(parts[1], out Faction now2))
                        {
                            bool conquest = old == Faction.Livre && (now2 == Faction.Coroa || now2 == Faction.Companhia);
                            list.Add(new Tension { Kind = conquest ? TensionKind.Oppression : TensionKind.Revenge, Party = old, Opponent = now2, LocationId = f.Subject, Weight = 2f * fresh, SourceFactId = f.Id });
                        }
                        break;
                    }
                    case Galaxy.SimFacts.Skirmish:
                    {
                        var parts = (f.Data ?? "").Split('>');
                        if (parts.Length == 2 && System.Enum.TryParse(parts[1], out Faction defender) && System.Enum.TryParse(parts[0], out Faction attacker))
                            list.Add(new Tension { Kind = TensionKind.Prisoner, Party = defender, Opponent = attacker, LocationId = f.Subject, Weight = 1.2f * fresh, SourceFactId = f.Id });
                        break;
                    }
                    case Rivals.RivalFacts.RaidedPlayer:
                    {
                        // the captain who robbed you: a personal score to settle at their hideout
                        var parts = (f.Data ?? "").Split('|');
                        string hideout = parts.Length > 1 && ctx.Find(parts[1]) != null ? parts[1] : Pick(ctx, parts[0]);
                        list.Add(new Tension { Kind = TensionKind.Rivalry, Party = Faction.Irmandade, Opponent = Faction.Irmandade, LocationId = hideout, Subject = parts[0], ForPlayer = f.Subject, Weight = 3f * fresh, SourceFactId = f.Id });
                        break;
                    }
                    case Law.LawFacts.BountyPosted:
                    {
                        if (ClaimedAfter(facts, f.Subject, f.At)) break;
                        var parts = (f.Data ?? "").Split('|');
                        if (parts.Length < 3 || !System.Enum.TryParse(parts[0], out Faction poster)) break;
                        string where = ctx.Find(parts[2]) != null ? parts[2] : Pick(ctx, f.Subject);
                        float amount = float.TryParse(parts[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : 5000;
                        list.Add(new Tension { Kind = TensionKind.Bounty, Party = poster, Opponent = Faction.Irmandade, LocationId = where, Subject = f.Subject, Weight = 1.5f + amount / 40000f, Value = (int)amount, SourceFactId = f.Id });
                        break;
                    }
                    case Galaxy.SimFacts.MonsterAttack:
                        list.Add(new Tension { Kind = TensionKind.MonsterThreat, Party = Faction.Livre, Opponent = Faction.Livre, LocationId = f.Subject, Weight = 2.2f * fresh, SourceFactId = f.Id });
                        break;
                }
            }
            // the ending never fades
            foreach (var f in facts.OfKind(FactKinds.StoryEnding)) StoryEndingTensions(ctx, f, list);
        }

        static void StoryEndingTensions(WorldContext ctx, WorldFact f, List<Tension> list)
        {
            // the server's ending reshapes what the galaxy fights about
            foreach (var loc in ctx.Locations)
            {
                switch (f.Subject)
                {
                    case "ceu-aberto":
                        if (loc.Controller == Faction.Coroa) list.Add(new Tension { Kind = TensionKind.Oppression, Party = Faction.Livre, Opponent = Faction.Coroa, LocationId = loc.Id, Weight = 1.2f, SourceFactId = f.Id });
                        break;
                    case "coroa-de-ferro":
                        if (loc.Controller == Faction.Irmandade) list.Add(new Tension { Kind = TensionKind.Revenge, Party = Faction.Irmandade, Opponent = Faction.Coroa, LocationId = loc.Id, Weight = 1.2f, SourceFactId = f.Id });
                        break;
                    case "republica-pirata":
                        if (loc.Kind == LocationKind.Station) list.Add(new Tension { Kind = TensionKind.RichRoute, Party = Faction.Irmandade, Opponent = Faction.Companhia, LocationId = loc.Id, Weight = 1.2f, SourceFactId = f.Id });
                        break;
                }
            }
        }

        static void Background(WorldContext ctx, Location loc, int epoch, List<Tension> list)
        {
            // what this place offers changes every epoch (game day), but is fixed within it
            var r = Rng.Stream(ctx.UniverseSeed, $"tension:{loc.Id}:{epoch}");
            int n = r.Int(1, 2);
            for (int i = 0; i < n; i++)
            {
                var kind = PickKind(r, loc);
                var t = new Tension { Kind = kind, LocationId = loc.Id, Weight = r.Range(0.6f, 1.2f) };
                switch (kind)
                {
                    case TensionKind.RichRoute: t.Party = Faction.Irmandade; t.Opponent = r.Chance(.6f) ? Faction.Companhia : Faction.Coroa; break;
                    case TensionKind.ShipWanted: t.Party = r.Chance(.5f) ? Faction.Irmandade : Faction.Livre; t.Opponent = r.Chance(.5f) ? Faction.Coroa : Faction.Companhia; break;
                    case TensionKind.Prisoner: t.Party = r.Chance(.6f) ? Faction.Irmandade : Faction.Livre; t.Opponent = Faction.Coroa; break;
                    case TensionKind.MonsterThreat: t.Party = Faction.Livre; t.Opponent = Faction.Livre; break;
                    case TensionKind.LostTreasure: t.Party = Faction.Irmandade; t.Opponent = Faction.Livre; break;
                    case TensionKind.Shortage: t.Party = r.Chance(.5f) ? Faction.Livre : Faction.Irmandade; t.Opponent = Faction.Coroa; break;
                    case TensionKind.Oppression: t.Party = Faction.Livre; t.Opponent = loc.Controller == Faction.Livre ? Faction.Coroa : loc.Controller; break;
                    default: t.Party = Faction.Irmandade; t.Opponent = Faction.Coroa; break;
                }
                list.Add(t);
            }
        }

        static TensionKind PickKind(Rng r, Location loc)
        {
            // each kind of place leans towards its own kind of trouble
            TensionKind[] pool = loc.Kind switch
            {
                LocationKind.Station => new[] { TensionKind.RichRoute, TensionKind.ShipWanted, TensionKind.Prisoner, TensionKind.Shortage },
                LocationKind.FloatingPort => new[] { TensionKind.ShipWanted, TensionKind.Rivalry, TensionKind.Shortage, TensionKind.LostTreasure },
                LocationKind.Nebula => new[] { TensionKind.LostTreasure, TensionKind.Mystery, TensionKind.Rivalry },
                LocationKind.Ruin or LocationKind.Wreck => new[] { TensionKind.LostTreasure, TensionKind.MonsterThreat, TensionKind.Mystery },
                LocationKind.AsteroidBelt => new[] { TensionKind.Shortage, TensionKind.RichRoute, TensionKind.LostTreasure },
                _ => loc.Danger >= 2
                    ? new[] { TensionKind.MonsterThreat, TensionKind.LostTreasure, TensionKind.Mystery }
                    : new[] { TensionKind.Oppression, TensionKind.Prisoner, TensionKind.Shortage, TensionKind.MonsterThreat }
            };
            return r.Pick(pool);
        }

        static bool ClaimedAfter(FactStore facts, string target, double at)
        {
            foreach (var c in facts.OfKind(Law.LawFacts.BountyClaimed)) if (c.Subject == target && c.At >= at) return true;
            return false;
        }

        static bool TryFaction(string data, out Faction f)
        {
            f = Faction.Livre;
            return !string.IsNullOrEmpty(data) && System.Enum.TryParse(data, out f);
        }

        static string Pick(WorldContext ctx, string seedKey)
        {
            var ports = ctx.OfKind(LocationKind.FloatingPort, LocationKind.Station);
            if (ports.Count == 0) ports = ctx.Locations;
            if (ports.Count == 0) return null;
            var r = Rng.Stream(ctx.UniverseSeed, "revenge-place:" + seedKey);
            return r.Pick(ports).Id;
        }
    }
}
