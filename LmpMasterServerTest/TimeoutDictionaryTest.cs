using LmpMasterServer.Structure;
using System.Diagnostics;

namespace LmpMasterServerTest;

public class TimeoutDictionaryTest
{
    [Test]
    public void TestTimeoutDictionaryInstancesAreIsolated()
    {
        var first = new TimeoutConcurrentDictionary<string, int>(5000);
        var second = new TimeoutConcurrentDictionary<string, int>(5000);

        Assert.That(first.TryAdd("key", 1), Is.True);
        Assert.That(second.TryAdd("key", 2), Is.True, "Separate instances must not share the same backing dictionary");
        Assert.That(first.TryGet("key", out var firstValue), Is.True);
        Assert.That(firstValue, Is.EqualTo(1));
        Assert.That(second.TryGet("key", out var secondValue), Is.True);
        Assert.That(secondValue, Is.EqualTo(2));
    }

    [Test]
    public void TestFailedTryAddDoesNotEvictExistingEntry()
    {
        const int timeoutMs = 2000;
        var dictionary = new TimeoutConcurrentDictionary<string, int>(timeoutMs);

        Assert.That(dictionary.TryAdd("key", 1), Is.True);
        Thread.Sleep(timeoutMs / 2);

        var failedTryAddWatch = Stopwatch.StartNew();
        Assert.That(dictionary.TryAdd("key", 2), Is.False);

        // Wait for the original entry to expire.
        var waitForExpiry = Stopwatch.StartNew();
        while (dictionary.TryGet("key", out _) && waitForExpiry.ElapsedMilliseconds < timeoutMs * 3)
            Thread.Sleep(10);
        Assert.That(dictionary.TryGet("key", out _), Is.False);

        // Add a new valid entry. If the failed TryAdd's timer had been started it would fire
        // around timeoutMs after the failed attempt and incorrectly evict this newer entry.
        Assert.That(dictionary.TryAdd("key", 3), Is.True);
        while (failedTryAddWatch.ElapsedMilliseconds < timeoutMs + 300)
            Thread.Sleep(10);

        Assert.That(dictionary.TryGet("key", out var value), Is.True, "Failed TryAdd must not evict a newer valid entry");
        Assert.That(value, Is.EqualTo(3));
    }
}
