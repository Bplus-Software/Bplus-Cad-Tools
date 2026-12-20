namespace BPlus.LiveMap.Core
{
    public static class UnitsSelection
    {
        public static bool Allowed(bool labels, bool scaledCopy, bool ambient, bool civilAvailable, int source)
        {
            if (ambient && !civilAvailable) return false;
            if (scaledCopy) return !labels && !ambient && source != UnitsMath.Meters && UnitsMath.Factor(source) > 0;
            if (labels) return source == UnitsMath.Meters;
            return ambient;
        }
    }
}
