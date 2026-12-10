using System.IO;
using AnonGee.Core.Bridge;

namespace AnonGee.Core.Tests.Bridge;

/// <summary>Ported from tests/test_bridge.py JobStoreTests: the folder contract the macro and the listener share.</summary>
public sealed class JobStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "anongee-bridge-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void A_written_job_is_pending()
    {
        var store = new JobStore(_root);
        var path = store.WriteJob(BridgeEnvelope.NewJob("echo", id: "20260101-000000-0001"));
        Assert.True(File.Exists(path));
        Assert.Equal(["20260101-000000-0001"], store.Pending().Select(p => p.JobId));
        Assert.Empty(Directory.GetFiles(store.Outbox, "*" + BridgeContract.PartialSuffix));
    }

    [Fact]
    public void Pending_is_oldest_first()
    {
        var store = new JobStore(_root);
        store.WriteJob(BridgeEnvelope.NewJob("echo", id: "20260102-000000-0000"));
        store.WriteJob(BridgeEnvelope.NewJob("echo", id: "20260101-000000-0000"));
        Assert.Equal(["20260101-000000-0000", "20260102-000000-0000"], store.Pending().Select(p => p.JobId));
    }

    [Fact]
    public void A_job_can_be_claimed_once()
    {
        var store = new JobStore(_root);
        var path = store.WriteJob(BridgeEnvelope.NewJob("echo", id: "j1"));
        var running = JobStore.Claim(path);
        Assert.NotNull(running);
        Assert.EndsWith(BridgeContract.RunningSuffix, running, StringComparison.Ordinal);
        Assert.Null(JobStore.Claim(path));
    }

    [Fact]
    public void A_claimed_job_is_not_offered_again()
    {
        var store = new JobStore(_root);
        JobStore.Claim(store.WriteJob(BridgeEnvelope.NewJob("echo", id: "j1")));
        Assert.Empty(store.Pending());
        Assert.Equal(BridgeContract.StatusRunning, store.Recent().Single().Status);
    }

    [Fact]
    public void A_result_is_written_twice_and_the_tsv_is_ascii()
    {
        var store = new JobStore(_root);
        var job = BridgeEnvelope.NewJob("echo", id: "j1");
        var (json, tsv) = store.WriteResult(new BridgeResult(job, BridgeContract.StatusDone) { Note = "done — 3°" });
        Assert.True(File.Exists(json));
        Assert.True(File.Exists(tsv));
        Assert.All(File.ReadAllBytes(tsv), b => Assert.True(b < 128));
        Assert.Equal("done — 3°", store.ReadResult("j1")!["note"]!.GetValue<string>());
    }

    [Fact]
    public void Recent_reports_where_each_job_got_to()
    {
        var store = new JobStore(_root);
        store.WriteJob(BridgeEnvelope.NewJob("echo", id: "a"));
        var running = JobStore.Claim(store.WriteJob(BridgeEnvelope.NewJob("echo", id: "b")));
        store.WriteResult(new BridgeResult(BridgeEnvelope.NewJob("echo", id: "c"), BridgeContract.StatusDone));
        JobStore.Finish(running);
        var recent = store.Recent();
        Assert.Equal(["c", "a"], recent.Select(j => j.JobId));
        Assert.Equal([BridgeContract.StatusDone, BridgeContract.StatusQueued], recent.Select(j => j.Status));
        Assert.Equal("echo", recent[0].Command);
    }

    [Fact]
    public void A_job_id_that_cannot_name_a_file_is_refused()
    {
        var store = new JobStore(_root);
        Assert.Throws<ArgumentException>(() => store.WriteJob(BridgeEnvelope.NewJob("echo", id: string.Empty)));
    }

    [Fact]
    public void Nothing_pending_when_the_folders_do_not_exist()
    {
        Assert.Empty(new JobStore(_root).Pending());
        Assert.Empty(new JobStore(_root).Recent());
    }
}
