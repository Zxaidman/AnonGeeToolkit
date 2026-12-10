using AnonGee.Core.Settings;

namespace AnonGee.Core.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "anongee-settings-" + Guid.NewGuid().ToString("N"));

    public sealed class Sample
    {
        public string Prefix { get; set; } = "L";

        public int Count { get; set; } = 1;
    }

    [Fact]
    public void Round_trips_and_defaults_when_missing()
    {
        var store = new JsonSettingsStore(_folder);
        Assert.Equal("L", store.Load<Sample>("AutoLevel").Prefix);

        store.Save("AutoLevel", new Sample { Prefix = "FL", Count = 4 });
        var loaded = store.Load<Sample>("AutoLevel");
        Assert.Equal("FL", loaded.Prefix);
        Assert.Equal(4, loaded.Count);
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Bad.json"), "{ not json");
        Assert.Equal(1, new JsonSettingsStore(_folder).Load<Sample>("Bad").Count);
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("a b")]
    public void Rejects_unsafe_keys(string key) =>
        Assert.Throws<ArgumentException>(() => new JsonSettingsStore(_folder).Load<Sample>(key));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
