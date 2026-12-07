// Edit-mode tests for the save format.
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Persistence;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Tests
{
    public class SaveTests
    {
        [Test]
        public void WorldSaveRoundTripsThroughJson()
        {
            var w = new WorldSave { Seed = "tortuga-7", GameTime = 1234 };
            w.Facts.Add(new WorldFact { Id = "fact:1", Seq = 1, Kind = FactKinds.ColonyFreed, Subject = "planet:2", At = 1000, CausedBy = "client:1" });
            w.Galaxy = new GalaxySim.Snapshot { Step = 9, Factions = new() { new FactionState { Id = Faction.Coroa, Treasury = 500, Fleet = 3 } }, Locations = new() { new LocationState { LocationId = "planet:2", Owner = Faction.Livre, Control = 40 } } };
            var p = new PlayerSave { Nick = "Pedro" };
            p.Completed.Add("story:prologo");
            p.Active.Add(new ActiveSave { Id = "side:rum:1", StepDone = { true, false }, Progress = { 1, 2 } });
            p.Standing.Add(new StandingSave { Faction = Faction.Coroa, Standing = new Standing { Esteem = -30, Fame = 12, Wanted = 2 } });
            p.Crew.Add(new CrewMember { Id = "crew:a", Name = "Bento o Ruivo", Role = CrewRole.Artilheiro, Skill = 3, Traits = Trait.Leal | Trait.Honrado, Loyalty = 70, Wage = 40 });
            w.Players.Add(p);

            var back = JsonUtility.FromJson<WorldSave>(JsonUtility.ToJson(w));
            Assert.AreEqual("tortuga-7", back.Seed);
            Assert.AreEqual(1, back.Facts.Count);
            Assert.AreEqual(FactKinds.ColonyFreed, back.Facts[0].Kind);
            Assert.AreEqual(Faction.Livre, back.Galaxy.Locations[0].Owner);
            var bp = back.Players[0];
            Assert.AreEqual("story:prologo", bp.Completed[0]);
            Assert.AreEqual(2, bp.Active[0].Progress[1]);
            Assert.AreEqual(-30, bp.Standing[0].Standing.Esteem);
            Assert.AreEqual(Trait.Leal | Trait.Honrado, bp.Crew[0].Traits);
        }
    }
}
