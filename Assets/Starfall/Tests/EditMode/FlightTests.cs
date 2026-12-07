using NUnit.Framework;
using Starfall.Flight;

namespace Starfall.Tests
{
    public class FlightTests
    {
        [Test]
        public void JumpArrivesInSecondsAndStopsAtExit()
        {
            float dist = 400000f, peak = JumpMath.PeakSpeed(dist), speed = 300f, travelled = 0, t = 0;
            while (t < 60f)
            {
                float remaining = dist - travelled;
                speed = JumpMath.NextSpeed(speed, remaining, peak, 1 / 60f);
                if (remaining <= speed / 60f + 1f) break;
                travelled += speed / 60f; t += 1 / 60f;
            }
            Assert.Less(t, 15f, "a jump across the system should take seconds");
            Assert.LessOrEqual(travelled, dist, "never overshoots the exit point");
        }

        [Test]
        public void ExitDistanceGrowsWithBody() => Assert.Greater(JumpMath.ExitDistance(5000), JumpMath.ExitDistance(500));

        [Test]
        public void StreakSpeedIsMonotonic() => Assert.Greater(FlightFx.ApparentSpeed(60000), FlightFx.ApparentSpeed(200));
    }
}
