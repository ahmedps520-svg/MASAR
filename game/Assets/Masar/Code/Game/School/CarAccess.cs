using Masar.Vehicles;

namespace Masar.Game.School
{
    /// <summary>
    /// Which cars the player may drive (M5-5): the supercars (catalog flag needsLicence) need the
    /// driving-school licence, unless Settings > Driving school unlocks every car for testing.
    /// The driving tests themselves are always taken in the school car (the test sedan).
    /// </summary>
    public static class CarAccess
    {
        public const string SchoolCarId = "test_sedan";

        public static bool IsUnlocked(CarCatalog.Entry e) =>
            e != null && (!e.needsLicence || SchoolProgress.HasLicence || SettingsStore.Current.unlockAllCars);

        /// <summary>The car to load for an id: the entry if it is available and unlocked, else the school car.</summary>
        public static CarCatalog.Entry Resolve(CarCatalog catalog, string id)
        {
            if (catalog == null) return null;
            var e = catalog.FindOrDefault(id);
            return IsUnlocked(e) ? e : catalog.FindOrDefault(SchoolCarId);
        }
    }
}
