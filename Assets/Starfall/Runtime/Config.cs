namespace Starfall
{
    // Global tuning. One unit is one metre.
    public static class Config
    {
        public const float WorldScale = 40f;    // system distances and planet sizes from the generator are multiplied by this (planets ~1-9 km radius, system ~1500 km)
        public const float PlanetScale = 64f;   // stars and planets are this much bigger than the generator's base size: rocky worlds ~80-240 km radius, ocean/green ~130-240 km, gas giants ~360-560 km, stars ~670-1430 km (gravity keeps the base size)
        public const float ShipUnit = 2.5f;     // ship models are designed 14 units long; this makes a corvette about 35 m
        public const float CharHeight = 1.8f;
        public const ushort DefaultPort = 7777;
        public const string DefaultSeed = "starfall";
    }
}
