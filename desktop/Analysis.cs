using System.Text.Json;

namespace HexParty;

internal sealed partial class MainWindow
{
    private CancellationTokenSource? modelRun;
    private int briefId;
    private long previewExpires;
    private string? previewFacts;

    // The first message builds a preview locally. Only a second, matching
    // confirmation can run Codex, once, with exactly those previewed facts.
    private void PrepareAnalysis(JsonElement payload)
    {
        if (payload.Metric("id") is not int id || id < 1) return;
        if (modelRun != null) { Post(new { kind = "analysis", id, status = "busy" }); return; }
        previewFacts = null;
        try
        {
            briefId = id;
            previewFacts = AnalysisBrief.Build(payload.Prop("context"), currentPack?.Patch ?? Catalog.BuiltPatch, currentPack);
            previewExpires = Environment.TickCount64 + 90000;
            Post(new { kind = "analysisPreview", id, facts = previewFacts });
        }
        catch (Exception)
        {
            Post(new { kind = "analysis", id, status = "input" });
        }
    }

    private async Task ConfirmAnalysis(int id)
    {
        if (id <= 0 || id != briefId || previewFacts == null || modelRun != null || closing) return;
        var facts = previewFacts;
        previewFacts = null;
        if (Environment.TickCount64 >= previewExpires)
        {
            Post(new { kind = "analysis", id, status = "expired" });
            return;
        }
        using var run = modelRun = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            AnalysisAnswer response;
            if (smoke)
            {
                // Keep the real credentials, binary and network out of all standard tests.
                Interlocked.Increment(ref testAnalysisRuns);
                await Task.Delay(320, run.Token);
                response = new("ok", new("示例分析", "先比较两种选择。", "视阵容保留另一种打法。"));
            }
            else response = await Task.Run(() => LocalCodex.Analyze(facts, run.Token));
            if (!closing && id == briefId && modelRun == run)
                Post(new { kind = "analysis", id, status = response.Status, text = response.Text });
        }
        catch (Exception)
        {
            if (!closing && id == briefId && modelRun == run)
                Post(new { kind = "analysis", id, status = "unavailable" });
        }
        finally { if (modelRun == run) modelRun = null; }
    }

    private void ForgetAnalysis()
    {
        previewFacts = null;
        briefId = 0;
        modelRun?.Cancel();
    }

    private int testAnalysisRuns;
}
