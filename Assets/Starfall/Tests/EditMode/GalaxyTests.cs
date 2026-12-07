// Edit-mode tests for the living galaxy simulation.
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class GalaxyTests
    {
        static WorldContext World(string seed = "tortuga-7")
        {
            var ctx = new WorldContext { UniverseSeed = seed, SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa, Danger = 0 });
            ctx.Locations.Add(new Location { Id = "planet:1", Name = "Drakis", Kind = LocationKind.Planet, Controller = Faction.Livre, Danger = 3 });
            ctx.Locations.Add(new Location { Id = "planet:2", Name = "Ossaria", Kind = LocationKind.Planet, Controller = Faction.Companhia, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Orvane", Kind = LocationKind.Station, Controller = Faction.Companhia, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "station:1", Name = "Fortaleza Kar", Kind = LocationKind.Station, Controller = Faction.Coroa, Danger = 2 });
            return ctx;
        }

        static string Run(string seed, int days)
        {
            var facts = new FactStore();
            var sim = new GalaxySim(World(seed), facts);
            sim.AdvanceTo(days * ReputationBook.SecondsPerGameDay);
            var sb = new System.Text.StringBuilder();
            foreach (var f in facts.All) sb.Append(f.Kind).Append(f.Subject).Append(f.Data).Append(';');
            return sb.ToString();
        }

        [Test]
        public void SimulationIsDeterministic()
        {
            var relations = Snapshot();
            string a = Run("tortuga-7", 3);
            Restore(relations);
            string b = Run("tortuga-7", 3);
            Restore(relations);
            Assert.IsNotEmpty(a);
            Assert.AreEqual(a, b);
        }

        [Test]
        public void GalaxyProducesEventsThatBecomeJobs()
        {
            var relations = Snapshot();
            var ctx = World();
            var facts = new FactStore();
            var sim = new GalaxySim(ctx, facts);
            sim.AdvanceTo(2 * ReputationBook.SecondsPerGameDay);
            Assert.IsTrue(facts.OfKind(SimFacts.ConvoyLaunched).Count > 0, "factions should launch convoys");
            var tensions = TensionFinder.Find(ctx, facts, 2 * ReputationBook.SecondsPerGameDay, 2);
            Assert.IsTrue(tensions.Exists(t => t.SourceFactId != null), "simulation facts should create tensions");
            Restore(relations);
        }

        [Test]
        public void FreeingAColonyChangesItsOwner()
        {
            var relations = Snapshot();
            var ctx = World();
            var facts = new FactStore();
            var sim = new GalaxySim(ctx, facts);
            facts.Add(FactKinds.ColonyFreed, "planet:2", 1, "client:1", "Companhia");
            sim.AdvanceTo(GalaxySim.StepSeconds + 1);
            Assert.AreEqual(Faction.Livre, sim.GetLocation("planet:2").Owner);
            Assert.AreEqual(Faction.Livre, ctx.Find("planet:2").Controller);
            Restore(relations);
        }

        [Test]
        public void LongDowntimeDoesNotReplayForever()
        {
            var sim = new GalaxySim(World(), new FactStore());
            sim.AdvanceTo(1000 * ReputationBook.SecondsPerGameDay);
            Assert.AreEqual((long)(1000 * ReputationBook.SecondsPerGameDay / GalaxySim.StepSeconds), sim.Step);
        }

        // relations are global; keep tests independent
        static float[] Snapshot()
        {
            var all = new System.Collections.Generic.List<Faction>(FactionRules.All);
            var v = new float[all.Count * all.Count];
            for (int i = 0; i < all.Count; i++) for (int j = 0; j < all.Count; j++) v[i * all.Count + j] = FactionRules.Relation(all[i], all[j]);
            return v;
        }
        static void Restore(float[] v)
        {
            var all = new System.Collections.Generic.List<Faction>(FactionRules.All);
            for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++) FactionRules.SetRelation(all[i], all[j], v[i * all.Count + j]);
        }
    }
}
