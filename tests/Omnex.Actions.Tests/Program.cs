using Omnex.Host;
using System.Text.Json;

var directory = Path.Combine(Path.GetTempPath(), "Omnex-actions-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var passed = 0;
void Check(bool value, string label) { if (!value) throw new Exception("FAIL " + label); Console.WriteLine("PASS " + label); passed++; }
void Reject(Action action, string label) { try { action(); } catch (ArgumentException) { Check(true, label); return; } throw new Exception("FAIL " + label); }
try {
    var actions = new Actions(directory);
    Check(actions.List().Length == 9, "Nine allowlisted controls");
    Check(actions.List().Single(x => x.Id == "memoryClean").Enabled, "Manual memory cleaning is advertised");
    Check(actions.List().Where(x => x.Id.StartsWith("app")).All(x => !x.Enabled), "Fresh install has no default applications");
    var exe = Path.Combine(directory, "Example.exe"); File.WriteAllText(exe, "test-only placeholder, never executed");
    for (var i = 1; i <= 4; i++) actions.Set("app" + i, exe);
    Check(new Actions(directory).List().Count(x => x.Id.StartsWith("app") && x.Enabled) == 4, "Four application assignments survive reload");
    actions.Clear("app4");
    Check(!new Actions(directory).Known("app4") && new Actions(directory).Known("app3"), "Clearing a slot persists without touching its neighbor");
    Reject(() => actions.Clear("volumeUp"), "Cannot clear a media action");
    Reject(() => actions.Set("cmd", exe), "Arbitrary ID rejected");
    Reject(() => actions.Set("app5", exe), "Fifth slot rejected");
    Reject(() => actions.Set("app1", Path.Combine(directory,"missing.exe")), "Missing executable rejected");
    var text = Path.Combine(directory,"file.txt"); File.WriteAllText(text,"test");
    Reject(() => actions.Set("app1", text), "Non executable rejected");
    File.Delete(exe);
    Check(!actions.Known("app1"), "Deleted executable cannot be invoked");
    File.WriteAllText(Path.Combine(directory,"apps.json"), JsonSerializer.Serialize(new Dictionary<string,string> { ["app1"] = Path.Combine(Environment.SystemDirectory,"notepad.exe") }));
    var migrated = new Actions(directory);
    Check(migrated.List().Length == 9 && migrated.List().Single(x=>x.Id=="app1").Enabled, "Legacy assignments preserved");
    File.WriteAllText(Path.Combine(directory,"apps.json"), "corrupt");
    Check(new Actions(directory).List().Where(x=>x.Id.StartsWith("app")).All(x=>!x.Enabled), "Corrupt settings fail closed");
    Check(MemoryCleaner.CanTrim(10, 2, "owner", 11, 2, "owner"), "Same user and session process is eligible");
    Check(!MemoryCleaner.CanTrim(10, 2, "owner", 10, 2, "owner"), "Host is never trimmed");
    Check(!MemoryCleaner.CanTrim(10, 2, "owner", 11, 3, "owner"), "Other user session is never trimmed");
    Check(!MemoryCleaner.CanTrim(10, 2, "owner", 11, 2, "other"), "Other user SID is never trimmed");
    Check(!MemoryCleaner.CanTrim(10, 0, "owner", 11, 0, "owner"), "Service session is never trimmed");
    Check(!MemoryCleaner.CanTrim(10, 2, "owner", 11, 2, null), "Unknown process owner fails closed");
    long now = 0;
    var cleaner = new MemoryCleaner(() => new MemoryCleanResult(100, 120, 2, 3), () => now);
    Check(cleaner.TryClean() is { BeforeUsedBytes: 100, AfterUsedBytes: 120, TrimmedProcesses: 2, SkippedProcesses: 3 }, "Actual measurement is preserved even if RAM use rises");
    Check(cleaner.TryClean() is null, "Immediate repeat is rate limited");
    now = 29999;
    Check(cleaner.TryClean() is null, "Cooldown lasts a full thirty seconds");
    now = 30000;
    Check(cleaner.TryClean() is not null, "Cleaning allowed at cooldown boundary");
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var concurrent = new MemoryCleaner(() => { entered.Set(); if (!release.Wait(5000)) throw new Exception("Worker test timed out"); return new(1, 1, 0, 0); }, () => 0);
    var running = Task.Run(() => concurrent.TryClean());
    try {
        Check(entered.Wait(5000), "First cleanup enters worker");
        Check(concurrent.TryClean() is null, "Concurrent cleanup is rejected while worker is active");
    } finally { release.Set(); }
    Check(running.GetAwaiter().GetResult() is not null, "First cleanup finishes normally");
    var fails = true; now = 0;
    var failure = new MemoryCleaner(() => { if (fails) throw new IOException("Read failed"); return new(1, 1, 0, 0); }, () => now);
    bool failed = false; try { failure.TryClean(); } catch(IOException) { failed = true; }
    Check(failed && failure.TryClean() is null, "Failed cleanup propagates error and still rate limits retries");
    fails = false; now = 30000;
    Check(failure.TryClean() is not null, "Failed worker releases concurrency guard");
    var candidates = new[] { new SweepCandidate(), new SweepCandidate(), new SweepCandidate() };
    var budgetAvailable = true;
    var sweep = MemoryCleaner.Sweep(candidates, candidate => { candidate.Visited = true; budgetAvailable = false; return true; }, () => budgetAvailable);
    Check(sweep is { Trimmed: 1, Skipped: 2 } && candidates[0].Visited && !candidates[1].Visited && !candidates[2].Visited, "Expired sweep budget prevents later process operations");
    Check(candidates.All(candidate => candidate.Disposed), "Sweep disposes even candidates skipped after budget expiry");
    Console.WriteLine($"{passed}/{passed} action checks passed");
} finally { Directory.Delete(directory, true); }

sealed class SweepCandidate : IDisposable {
    public bool Visited, Disposed;
    public void Dispose() => Disposed = true;
}
