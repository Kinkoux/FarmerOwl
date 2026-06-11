namespace KinkoCraft.FarmerOwl
{
	/// <summary>
	/// Game item ids and the localization keys this mod registers.
	/// </summary>
	internal static class Ids
	{
		// Existing game items we read from.
		public const ushort CleanerHouse = 1156; // we clone this for the Farmer Owl House
		public const ushort Compost = 280;
		public const ushort Hoe = 302;
		public const ushort ProHoe = 307;
		public const ushort WateringCan = 303;

		// Our custom shop item. High id to avoid clashing with the base game or other mods.
		public const ushort FarmerOwlHouse = 47801;

		// Internal marker placed on the spawned owl GameObject so the routing patches
		// only act on our owl, never the vanilla cleaner.
		public const string OwlMarker = "FarmerOwl_Helper";

		// Localization keys (registered in Localization.cs after the system initializes).
		public const string ItemNameKey = "ItemDataNameFarmerOwlHouse";
		public const string ItemDescrKey = "ItemDataDescrFarmerOwlHouse";
		public const string OwlTitleKey = "InteractiveNameFarmerOwl";

		// The text those keys resolve to (English).
		public const string HouseName = "Farmer Owl House";
		public const string HouseDescr = "A farmer owl that plows, plants seeds, waters, fertilizes and harvests your garden beds.";
		public const string OwlName = "Farmer Owl";
	}
}
