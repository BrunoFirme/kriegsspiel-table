using KTable.Core.Model;

namespace KTable.Core.Tests;

public sealed class TileIndexTests
{
    static string Written(string json)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ktable-tileindex-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "index.json");
        File.WriteAllText(path, json);
        return path;
    }

    static string Index(string level, int tileSize = 256, string ext = "webp") =>
        $$"""{ "tileSize": {{tileSize}}, "sourceW": 1024, "sourceH": 512, "ext": "{{ext}}", "levels": [ {{level}} ] }""";

    [Fact]
    public void A_map_s_tile_index_is_read_as_written()
    {
        var index = TileIndex.Load(Written(Index("""{ "level": 0, "w": 1024, "h": 512, "cols": 4, "rows": 2 }""")));
        var level = Assert.Single(index.Levels);
        Assert.Equal((4, 2, 1024, 512), (level.Cols, level.Rows, level.W, level.H));
        Assert.Empty(TileIndex.Load(Written("{}")).Levels);
    }

    [Theory]
    [InlineData("""{ "level": 0, "w": 1024, "h": 512, "cols": 2000000000, "rows": 2000000000 }""")]
    [InlineData("""{ "level": 0, "w": 1024, "h": 512, "cols": 2000, "rows": 2000 }""")]
    [InlineData("""{ "level": 0, "w": 1024, "h": 512, "cols": 0, "rows": 2 }""")]
    [InlineData("""{ "level": 0, "w": 1024, "h": 512, "cols": 4, "rows": -1 }""")]
    [InlineData("""{ "level": 0, "w": 1048576, "h": 1048576, "cols": 4, "rows": 2 }""")]
    [InlineData("""{ "level": -1, "w": 1024, "h": 512, "cols": 4, "rows": 2 }""")]
    [InlineData("null")]
    public void An_index_whose_numbers_describe_no_map_is_refused(string level)
    {
        Assert.Throws<InvalidDataException>(() => TileIndex.Load(Written(Index(level))));
    }

    static string Kept(string? whole, int tiled)
    {
        var sizes = Enumerable.Range(0, 4).Select(l => $"{{ \"level\": {l}, \"w\": {4096 >> l}, \"h\": {4096 >> l}, \"cols\": {16 >> l}, \"rows\": {16 >> l} }}");
        string kept = whole == null ? "" : $"\"whole\": \"{whole}\", ";
        return $"{{ \"tileSize\": 256, \"sourceW\": 4096, \"sourceH\": 4096, \"ext\": \"webp\", {kept}\"tiled\": {tiled}, \"levels\": [ {string.Join(", ", sizes)} ] }}";
    }

    [Fact]
    public void An_index_may_say_the_picture_is_kept_whole_and_from_which_size_tiles_begin()
    {
        var index = TileIndex.Load(Written(Kept("whole.jpg", 2)));
        Assert.Equal(("whole.jpg", 2), (index.Whole, index.Tiled));
        Assert.True(index.FromWhole(0) && index.FromWhole(1));
        Assert.False(index.FromWhole(2) || index.FromWhole(3));
        Assert.False(TileIndex.Load(Written(Kept(null, 0))).FromWhole(0));
    }

    [Theory]
    [InlineData("../whole.jpg", 2)]
    [InlineData("whole", 2)]
    [InlineData("whole.", 2)]
    [InlineData("picture.jpg", 2)]
    [InlineData("whole.jp/g", 2)]
    [InlineData("whole.toolong", 2)]
    [InlineData("whole.jpg", 0)]
    [InlineData("whole.jpg", 4)]
    [InlineData("whole.jpg", -1)]
    [InlineData(null, 2)]
    public void An_index_that_names_its_picture_oddly_or_begins_its_tiles_nowhere_is_refused(string? whole, int tiled)
    {
        Assert.Throws<InvalidDataException>(() => TileIndex.Load(Written(Kept(whole, tiled))));
    }

    [Theory]
    [InlineData(0, "webp")]
    [InlineData(1000000, "webp")]
    [InlineData(256, "")]
    [InlineData(256, "../x")]
    public void An_index_with_no_tile_size_or_an_odd_file_ending_is_refused(int tileSize, string ext)
    {
        Assert.Throws<InvalidDataException>(() => TileIndex.Load(Written(Index("""{ "level": 0, "w": 1024, "h": 512, "cols": 4, "rows": 2 }""", tileSize, ext))));
    }
}
