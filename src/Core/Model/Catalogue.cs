namespace KTable.Core.Model;

public static class Catalogue
{
    public const int Any = 0, LaterOnly = 1, OldOnly = 2, ModernOnly = 3, Powder = 4, Pillory = 5;

    public const string Ground = "area", Run = "line";

    public sealed record Entry(string Id, string Name, double LongM = 0, double DeepM = 0, double ViewM = 7, int Era = Any, string? Class = null, string? With = null, string? Shape = null)
    {
        public bool Block => LongM > 0 && Shape == null;
        public string Laid => Class ?? Id;
    }

    public sealed record Section(string Id, string Name, string Tip, IReadOnlyList<Entry> Entries);

    public static readonly IReadOnlyList<Section> Sections =
    [
        new("homes", "Homes", "Houses and what stands with them",
        [
            new("house", "House", 12, 8, 19), new("farm", "Farmhouse", 18, 9, 26), new("inn", "Inn", 16, 10, 24), new("tavern", "Tavern", 12, 9, 19), new("shop", "Shop", 7, 10, 17), new("townhouse", "Town house", 11, 16, 22, LaterOnly), new("cottage", "Cottage", 6, 6, 11, LaterOnly),
            new("villa", "Villa", 18, 18, 27), new("domus", "Atrium house", 13, 24, 34, OldOnly), new("insula", "Block", 18, 20, 30, OldOnly), new("taberna", "Booth", 5, 7, 12, OldOnly),
            new("roundhouse", "Round house", 8, 8, 13, OldOnly), new("longhouse", "Long house", 16, 7, 23, OldOnly), new("greathouse", "Great house", 13, 13, 20, OldOnly),
            new("fisher", "Fisher's hut", 6.5, 5, 11), new("hut", "Hut", 6.5, 5, 11), new("cabin", "Timber house", 9, 7, 14, LaterOnly),
            new("stonehouse", "Stone house", 10, 7, 15, LaterOnly), new("shed", "Shed", 6, 4.5, 10), new("privy", "Privy", 1.4, 1.4, 5, LaterOnly),
        ]),
        new("farm", "Farm", "Farm buildings, stock and gear",
        [
            new("barn", "Barn", 18, 9, 26), new("stable", "Stable", 16, 8, 24), new("byre", "Byre", 16, 8, 24), new("granary", "Granary", 9, 6, 14), new("cartshed", "Cart shed", 12, 5, 18),
            new("dovecote", "Dovecote", 4.2, 4.2, 8, LaterOnly), new("coop", "Coop", 2.2, 1.6, 5), new("pigsty", "Pigsty", 3, 2, 6), new("silo", "Grain bin", 3.2, 3.2, 6, OldOnly),
            new("rick", "Rick", ViewM: 8), new("stooks", "Stooks", ViewM: 9), new("dungheap", "Dung heap", ViewM: 6), new("plough", "Plough", ViewM: 6), new("cart", "Cart", ViewM: 8),
            new("trough", "Trough", ViewM: 5), new("hive", "Hive", ViewM: 3), new("hens", "Hens", ViewM: 5), new("geese", "Geese", ViewM: 6), new("pigs", "Pigs", ViewM: 6),
            new("sheep", "Sheep", ViewM: 12), new("cattle", "Cattle", ViewM: 13), new("horses", "Horses", ViewM: 13), new("dog", "Dog", ViewM: 4), new("tractor", "Tractor", ViewM: 5, Era: ModernOnly),
        ]),
        new("trade", "Trade", "Workshops, stores and goods",
        [
            new("public", "Hall", 20, 13, 29), new("smithy", "Smithy", 10, 8, 16), new("bakery", "Bakery", 9, 8, 15), new("markethall", "Market hall", 18, 10, 26, LaterOnly), new("warehouse", "Warehouse", 22, 11, 31), new("customs", "Custom house", 12, 9, 18), new("ropewalk", "Ropewalk", 54, 4.5, 60, Powder),
            new("windmill", "Windmill", 8, 8, 20, LaterOnly, "mill", "mill"), new("watermill", "Watermill", 14, 9, 21, Any, "mill", "wheel"), new("basilica", "Basilica", 26, 12, 36, OldOnly),
            new("baths", "Baths", 26, 14, 36, OldOnly), new("kiln", "Kiln", 4.5, 4.5, 8), new("wheels", "Wheels", ViewM: 5), new("logs", "Logs", ViewM: 6), new("vats", "Vats", ViewM: 6),
            new("racks", "Drying racks", ViewM: 6), new("pits", "Tan pits", ViewM: 7), new("signboard", "Signboard", ViewM: 4), new("anvil", "Anvil", ViewM: 4),
            new("bedesten", "Covered bazaar", 32, 21, 42, LaterOnly), new("theatre", "Theatre", 64, 32, 72, OldOnly, Shape: Ground), new("drumtower", "Drum tower", 26, 17, 34, OldOnly),
            new("belltower", "Bell tower", 15, 15, 22, OldOnly),
        ]),
        new("market", "Market", "Stalls, wares and beasts of burden",
        [
            new("stall", "Stall", ViewM: 6), new("booth", "Market booth", ViewM: 6), new("trestle", "Trestle", ViewM: 5), new("rugs", "Rugs", ViewM: 6), new("baskets", "Baskets", ViewM: 5),
            new("parasol", "Parasol stall", ViewM: 6), new("hurdles", "Hurdle pen", ViewM: 9), new("kiosk", "Kiosk", ViewM: 5, Era: ModernOnly), new("barrow", "Barrow", ViewM: 4),
            new("barrels", "Barrels", ViewM: 4), new("crates", "Crates", ViewM: 4), new("sacks", "Sacks", ViewM: 4), new("jars", "Jars", ViewM: 4), new("donkeys", "Donkeys", ViewM: 6),
            new("camels", "Camels", ViewM: 9), new("hitch", "Hitching rail", ViewM: 5, Era: LaterOnly),
        ]),
        new("works", "Works", "Railway, industry, docks and airfield",
        [
            new("station", "Station", 44, 11, 60, ModernOnly), new("factory", "Factory", 46, 30, 62, ModernOnly), new("gasholder", "Gasholder", 20, 20, 30, ModernOnly),
            new("dockshed", "Dock shed", 44, 15, 60, ModernOnly), new("hangar", "Hangar", 42, 30, 58, ModernOnly), new("airstrip", "Airstrip", 400, 36, 420, ModernOnly, Shape: Ground),
            new("dockcrane", "Dock crane", ViewM: 34, Era: ModernOnly), new("steamer", "Steamer", ViewM: 56, Era: ModernOnly),
            new("goodsshed", "Goods shed", 38, 11, 48, ModernOnly), new("terrace", "Workers' row", 54, 8.5, 60, ModernOnly), new("flats", "Flats", 46, 12, 54, ModernOnly), new("elevator", "Elevator", 30, 12, 40, ModernOnly),
            new("powerhouse", "Power station", 54, 22, 70, ModernOnly), new("coolingtower", "Cooling tower", 26, 26, 38, ModernOnly),
            new("watertower", "Water tower", ViewM: 12, Era: ModernOnly), new("tramway", "Tramway", 60, ViewM: 66, Era: ModernOnly, Shape: Run), new("adcolumn", "Advertising column", ViewM: 4, Era: ModernOnly),
            new("schoolyard", "School yard", 60, 40, 70, ModernOnly, Shape: Ground), new("garage", "Garage", 12, 8, 18, ModernOnly),
            new("fuelpump", "Fuel pump", ViewM: 3, Era: ModernOnly), new("boulevard", "Boulevard", 60, ViewM: 66, Era: ModernOnly, Shape: Run),
            new("allotments", "Allotments", 72, 48, 80, ModernOnly, Shape: Ground),
            new("pitch", "Sports ground", 100, 62, 110, ModernOnly, Shape: Ground), new("plantation", "Plantation", 130, 84, 140, ModernOnly, Shape: Ground),
        ]),
        new("arms", "Arms", "Soldiers' buildings and gear",
        [
            new("barracks", "Barracks", 28, 9, 38), new("arsenal", "Arsenal", 18, 11, 26), new("magazine", "Magazine", 8, 6, 13), new("watchtower", "Watchtower", 5, 5, 9),
            new("keep", "Keep", 13, 13, 20), new("bridgetower", "Bridge tower", 9.6, 6, 14, LaterOnly, "gatehouse"), new("tent", "Tent", ViewM: 7), new("gun", "Gun", ViewM: 6, Era: Powder), new("shot", "Shot", ViewM: 3, Era: Powder),
            new("bunker", "Bunker", 6, 6, 12, ModernOnly), new("cave", "Cave mouth", 4, 3, 9, ModernOnly), new("rubble", "Rubble", 10, 8, 16, LaterOnly), new("crater", "Shell crater", ViewM: 6, Era: LaterOnly),
            new("bombcrater", "Bomb crater", ViewM: 16, Era: ModernOnly), new("shelter", "Air-raid shelter", ViewM: 6, Era: ModernOnly), new("gunpit", "Gun pit", ViewM: 12, Era: ModernOnly), new("roadblock", "Roadblock", ViewM: 9, Era: ModernOnly),
            new("minefield", "Minefield", 60, 26, 70, ModernOnly, Shape: Ground),
            new("sentrybox", "Sentry box", ViewM: 4, Era: LaterOnly), new("firetower", "Fire watchtower", ViewM: 6, Era: LaterOnly), new("flag", "Flag", ViewM: 12), new("stocks", "Stocks", ViewM: 5, Era: Pillory), new("gallows", "Gallows", ViewM: 7, Era: Pillory),
        ]),
        new("sacred", "Sacred", "Churches, temples and monuments",
        [
            new("church", "Church", 24, 11, 34), new("steeple", "Tower", 8, 8, 13, LaterOnly), new("shrine", "Shrine", ViewM: 5), new("cross", "Cross", ViewM: 9, Era: LaterOnly),
            new("marketcross", "Market cross", ViewM: 6, Era: Pillory), new("statue", "Statue", ViewM: 5), new("column", "Column", ViewM: 5), new("altar", "Altar", ViewM: 5, Era: OldOnly),
            new("obelisk", "Obelisk", ViewM: 5, Era: OldOnly), new("menhir", "Standing stone", ViewM: 5), new("mound", "Burial mound", ViewM: 16), new("tomb", "Tomb", 6, 6, 10), new("sphinx", "Sphinx", ViewM: 7, Era: OldOnly), new("paifang", "Memorial arch", ViewM: 13),
            new("rotunda", "Round temple", 24, 24, 32, OldOnly), new("mausoleum", "Mausoleum", 40, 40, 50, OldOnly),
            new("arch", "Triumphal arch", 14, 6, 18, OldOnly), new("colonnade", "Colonnade", 40, ViewM: 46, Era: OldOnly, Shape: Run),
            new("amphitheatre", "Amphitheatre", 88, 74, 100, OldOnly, Traces.Arena, Shape: Ground), new("circus", "Circus", 320, 80, 330, OldOnly, Shape: Ground),
            new("lantern", "Stone lantern", ViewM: 3), new("memorial", "War memorial", ViewM: 5), new("torii", "Shrine gate", ViewM: 9),
        ]),
        new("water", "Water", "Wells, basins and boats",
        [
            new("well", "Well", ViewM: 5), new("sweep", "Well sweep", ViewM: 11), new("pump", "Pump", ViewM: 5, Era: LaterOnly), new("fountain", "Fountain", ViewM: 7), new("cistern", "Cistern", ViewM: 7),
            new("wheel", "Waterwheel", ViewM: 8), new("boat", "Boat", ViewM: 8), new("ferryboat", "Ferry", ViewM: 10), new("nets", "Nets", ViewM: 7),
            new("ship", "Ship", ViewM: 36), new("slip", "Slip", ViewM: 30), new("quay", "Quay", 30, ViewM: 36, Shape: Run), new("mole", "Mole", 40, ViewM: 46, Shape: Run),
            new("causeway", "Causeway", 40, ViewM: 46, Shape: Run), new("dam", "Dam", 16, ViewM: 22, Shape: Run), new("steps", "Landing steps", ViewM: 9, Era: OldOnly), new("aqueduct", "Aqueduct", 60, ViewM: 66, Era: OldOnly, Shape: Run), new("qanat", "Qanat shaft", ViewM: 7,
                Era: OldOnly), new("windpump", "Wind pump", ViewM: 10, Era: LaterOnly), new("crane", "Crane", ViewM: 12, Era: Pillory), new("beacon", "Beacon",
                ViewM: 10),
            new(Watercourses.Weir, "Weir", 12, ViewM: 16, Shape: Run), new(Watercourses.Leat, "Mill leat", 40, ViewM: 46, Shape: Run), new(Watercourses.Channel, "Water channel", 30, ViewM: 34, Shape: Run),
        ]),
        new("green", "Green", "Trees, stones and things about the house",
        [
            new("tree", "Tree", ViewM: 10), new("rock", "Rock", ViewM: 6), new("woodpile", "Woodpile", ViewM: 5), new("bench", "Bench", ViewM: 4), new("washing", "Washing", ViewM: 7, Era: LaterOnly),
            new("sawpit", "Sawpit", ViewM: 9), new("clamp", "Charcoal clamp", ViewM: 8), new("peat", "Peat cutting", ViewM: 9), new("reeds", "Reed stacks", ViewM: 6),
            new("blocks", "Cut stone", ViewM: 6), new("quarry", "Quarry", 26, 15, 32, Shape: Ground), new("saltpans", "Salt pans", 24, 13, 30, Shape: Ground),
            new("meadow", "Water meadow", 44, 20, 50, Shape: Ground), new("adit", "Mine mouth", ViewM: 9), new("puddle", "Puddle", ViewM: 5), new("paving", "Paving", 30, ViewM: 34, Shape: Run), new("boardwalk", "Boardwalk", 30, ViewM: 34, Era: ModernOnly, Shape: Run), new("path", "Footpath", 30, ViewM: 34,
                Shape: Run), new("parterre", "Parterre", 70, 46, 80, LaterOnly, Shape: Ground),
            new("steppingstones", "Stepping stones", ViewM: 6, Era: OldOnly), new("gutter", "Gutter", 30, ViewM: 34, Shape: Run),
        ]),
        new("slope", "Slope", "Terraces, walls and stairs",
        [
            new("fieldterrace", "Terrace", 30, 6, 34, Class: Terraces.Terrace, Shape: Ground), new(Terraces.Wall, "Terrace wall", 30, ViewM: 34, Shape: Run),
            new(Grades.Stairs, "Stairs", 12, ViewM: 16, Shape: Run), new(Grades.Ramp, "Stepped ramp", 16, ViewM: 20, Shape: Run),
            new(Footings.Revetment, "Retaining wall", 20, ViewM: 24, Shape: Run),
        ]),
    ];

    public static readonly IReadOnlyList<Entry> All = Sections.SelectMany(s => s.Entries).ToList();

    public static Entry? Find(string? id) => All.FirstOrDefault(e => e.Id == id);

    public static bool Fits(Entry entry, bool ancient, bool modern = false, bool medieval = false) =>
        entry.Era == Any || entry.Era == (ancient ? OldOnly : LaterOnly) || modern && entry.Era == ModernOnly || !ancient && !modern && !medieval && entry.Era == Powder
        || !ancient && !modern && entry.Era == Pillory;

    public static IEnumerable<Section> Every(bool blocksOnly = false) =>
        Sections.Select(s => s with { Entries = s.Entries.Where(e => !blocksOnly || e.Block).OrderBy(e => EraOrder(e.Era)).ToList() }).Where(s => s.Entries.Count > 0);

    public static int EraOrder(int era) => era switch { Any => 0, OldOnly => 1, Pillory => 2, LaterOnly => 3, Powder => 4, _ => 5 };

    public static string? EraName(int era) => era switch
    {
        OldOnly => "Ancient", LaterOnly => "Medieval to modern", ModernOnly => "Modern", Powder => "Later", Pillory => "Medieval and later", _ => null,
    };

    public static IEnumerable<Section> For(bool ancient, bool blocksOnly = false, bool modern = false, bool medieval = false) =>
        Sections.Select(s => s with { Entries = s.Entries.Where(e => Fits(e, ancient, modern, medieval) && (!blocksOnly || e.Block)).ToList() })
            .Where(s => s.Entries.Count > 0);
}
