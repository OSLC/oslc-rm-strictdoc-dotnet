using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using StrictDocOslcRm.Services;

namespace StrictDocOslcRm.Tests;

public class StrictDocServiceCacheTests : IDisposable
{
    private readonly string _jsonPath;

    public StrictDocServiceCacheTests()
    {
        _jsonPath = Path.Combine(
            Path.GetTempPath(),
            "oslc-cache-tests-" + Guid.NewGuid().ToString("N") + ".json"
        );
        File.WriteAllText(
            _jsonPath,
            """
            {
              "DOCUMENTS": [
                {
                  "_NODE_TYPE": "DOCUMENT",
                  "MID": "DOC-1",
                  "TITLE": "Doc 1",
                  "NODES": [
                    { "_NODE_TYPE": "REQUIREMENT", "UID": "REQ-1", "TITLE": "R1", "STATEMENT": "S1" },
                    { "_NODE_TYPE": "REQUIREMENT", "UID": "REQ-2", "TITLE": "R2", "STATEMENT": "S2" }
                  ]
                }
              ]
            }
            """
        );
    }

    public void Dispose()
    {
        try
        {
            File.Delete(_jsonPath);
        }
        catch
        {
            // Best-effort cleanup of the temp file.
        }
    }

    private StrictDocService CreateService(IMemoryCache cache)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["StrictDoc:JsonFilePath"] = _jsonPath }
            )
            .Build();
        return new StrictDocService(cache, Substitute.For<ILogger<StrictDocService>>(), config);
    }

    private static async Task WaitForCompactionAsync(MemoryCache cache, int limit)
    {
        // Compaction after exceeding the size limit runs on a background thread; give it
        // a moment to settle before asserting the bound.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (cache.Count > limit && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    [Test]
    public async Task UidKeyedCache_IsBoundedBySizeLimit()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var service = CreateService(cache);

        // Flood with distinct nonexistent UIDs, as an attacker would via
        // /oslc/service_provider/{mid}/requirements/{uid}.
        for (var i = 0; i < 100; i++)
        {
            await service.GetRequirementByUidAsync("NOPE-" + i);
        }

        await WaitForCompactionAsync(cache, 10);
        await Assert.That(cache.Count <= 10).IsTrue();
    }

    [Test]
    public async Task HostDerivedBaseUrlCache_IsBoundedBySizeLimit()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 5 });
        var service = CreateService(cache);

        // Flood with distinct Host-derived base URLs; each caches a full requirements
        // list (Size = 2 requirements) plus the shared documents entry (Size = 1).
        for (var i = 0; i < 50; i++)
        {
            await service.GetAllRequirementsAsync("http://host-" + i + ".example.com");
        }

        await WaitForCompactionAsync(cache, 5);
        await Assert.That(cache.Count <= 5).IsTrue();
    }

    [Test]
    public async Task RepeatedLookups_AreCached()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 100 });
        var service = CreateService(cache);

        var first = await service.GetRequirementByUidAsync("REQ-1");
        var second = await service.GetRequirementByUidAsync("REQ-1");

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(second!.Identifier).IsEqualTo("REQ-1");
        await Assert.That(cache.Count).IsEqualTo(3); // documents + requirements list + the single requirement
    }
}
