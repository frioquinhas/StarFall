// Edit-mode tests for crew bonds (personal favours).
using NUnit.Framework;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class BondTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto Âmbar", Kind = LocationKind.FloatingPort, Controller = Faction.Livre });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre });
            return ctx;
        }

        [Test]
        public void IdsRoundTrip()
        {
            string id = BondRules.Id(CrewRole.Medico, "crew:abc:1");
            Assert.IsTrue(BondRules.TryParse(id, out var role, out string m));
            Assert.AreEqual(CrewRole.Medico, role);
            Assert.AreEqual("crew:abc:1", m);
            Assert.IsFalse(BondRules.TryParse("bond:9:x", out _, out _));
            Assert.IsFalse(BondRules.TryParse("bond:1:", out _, out _));
        }

        [Test]
        public void EveryRoleBuildsAFilledFavour()
        {
            var forge = new BondForge(World());
            foreach (CrewRole r in System.Enum.GetValues(typeof(CrewRole)))
                for (int i = 0; i < 6; i++)
                {
                    var q = forge.Build(BondRules.Id(r, "m" + i), i % 2 == 0 ? "Rita Fogaça" : null);
                    Assert.NotNull(q, r.ToString());
                    Assert.Greater(q.Steps.Count, 0);
                    StringAssert.DoesNotContain("{", q.Title + q.Briefing);
                    foreach (var st in q.Steps) foreach (var o in st.Options) StringAssert.DoesNotContain("{", o.Text);
                    var win = q.Outcomes.Find(o => o.Id == "success");
                    Assert.IsTrue(win.Effects.Exists(e => e.Kind == EffectKind.AddFact && e.Key == "crew.loyalty"));
                }
        }
    }
}
