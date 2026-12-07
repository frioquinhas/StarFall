// What the generator knows about the place it is generating for: the locations nearby and the named people
// already living there. The Unity adapter builds it from the generated star system; tests build it by hand.
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    public sealed class WorldContext
    {
        public string UniverseSeed;
        public string SystemName;
        public readonly List<Location> Locations = new();
        /// <summary>Named NPCs that exist permanently (generated once, then remembered).</summary>
        public readonly Dictionary<string, CastMember> People = new();

        public Location Find(string id)
        {
            foreach (var l in Locations) if (l.Id == id) return l;
            return null;
        }

        public List<Location> OfKind(params LocationKind[] kinds)
        {
            var res = new List<Location>();
            foreach (var l in Locations)
                foreach (var k in kinds) if (l.Kind == k) { res.Add(l); break; }
            return res;
        }

        public List<Location> ControlledBy(Faction f)
        {
            var res = new List<Location>();
            foreach (var l in Locations) if (l.Controller == f) res.Add(l);
            return res;
        }
    }
}
