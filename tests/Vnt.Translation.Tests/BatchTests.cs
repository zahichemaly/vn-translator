using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using Vnt.Translation.Http;
using Vnt.Translation.Providers;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

/// <summary>Batch mode through both providers, with answers in the shapes their batch APIs document.</summary>
[TestClass]
public sealed class BatchTests
{
    private const string Script = "scenario/ch01.ks";

    private static TranslateSetup Setup(Project project, ITranslationProvider provider) => new(
        project,
        new TranslationSettings { Provider = provider.Id, Model = "claude-opus-5-5", Concurrency = 1, BatchLines = 2, Prices = PriceTable.Find("claude-opus-5-5") },
        "claude-opus-5-5",
        provider,
        new ProviderConnection(null, "sk-test"),
        new PromptBuilder(new PromptInputs("Translate well.", null, null, [], []), [], 100, 3),
        _ => null,
        null);

    private static async Task<Project> ThreeLinesAsync(TempDirectory temp)
    {
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2), Unit("ch01#2", "三", order: 3));
        return project;
    }

    /// <summary>vnt's answer format for the lines of a user message.</summary>
    private static string Answer(string user) => new JsonObject
    {
        ["translations"] = new JsonArray(FakeTranslationProvider.ReadLines(user)
            .Select(l => (JsonNode)new JsonObject { ["n"] = l.N, ["text"] = FakeTranslationProvider.English(l) }).ToArray()),
    }.ToJsonString();

    private static JsonObject Message(string user) => new()
    {
        ["type"] = "message",
        ["model"] = "claude-opus-5-5",
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = Answer(user) }),
        ["stop_reason"] = "end_turn",
        ["usage"] = new JsonObject { ["input_tokens"] = 1000, ["output_tokens"] = 100 },
    };

    [TestMethod]
    public async Task AnthropicBatches_AreSubmittedCollectedAndCheckedLikeAnyAnswer()
    {
        using var temp = new TempDirectory();
        Project project = await ThreeLinesAsync(temp);
        JsonArray? submitted = null;
        int polls = 0;
        var handler = new FakeHttpHandler();
        handler.Respond = request =>
        {
            if (request.Method == HttpMethod.Post && request.Url.EndsWith("/v1/messages/batches", StringComparison.Ordinal))
            {
                submitted = (JsonArray)request.Json["requests"]!.DeepClone();
                return FakeHttpHandler.Json(200, """{"id": "msgbatch_1", "type": "message_batch", "processing_status": "in_progress", "request_counts": {"processing": 2, "succeeded": 0, "errored": 0, "canceled": 0, "expired": 0}, "results_url": null}""");
            }

            if (request.Url.EndsWith("/v1/messages/batches/msgbatch_1", StringComparison.Ordinal))
            {
                return ++polls == 1
                    ? FakeHttpHandler.Json(200, """{"id": "msgbatch_1", "processing_status": "in_progress", "request_counts": {"processing": 1, "succeeded": 1, "errored": 0, "canceled": 0, "expired": 0}}""")
                    : FakeHttpHandler.Json(200, """{"id": "msgbatch_1", "processing_status": "ended", "request_counts": {"processing": 0, "succeeded": 1, "errored": 1, "canceled": 0, "expired": 0}, "results_url": "https://api.anthropic.com/v1/messages/batches/msgbatch_1/results"}""");
            }

            if (request.Url.EndsWith("/results", StringComparison.Ordinal))
            {
                // The first request succeeded; the second errored, so its line is asked again as a normal request.
                string user = submitted![0]!["params"]!["messages"]![0]!["content"]!.GetValue<string>();
                string ok = new JsonObject { ["custom_id"] = "r1", ["result"] = new JsonObject { ["type"] = "succeeded", ["message"] = Message(user) } }.ToJsonString();
                const string failed = """{"custom_id": "r2", "result": {"type": "errored", "error": {"type": "error", "error": {"type": "overloaded_error", "message": "Overloaded"}}}}""";
                return FakeHttpHandler.Json(200, ok + "\n" + failed + "\n");
            }

            return FakeHttpHandler.Json(200, Message(request.Json["messages"]![0]!["content"]!.GetValue<string>()).ToJsonString());
        };
        var runner = new TranslationRunner(Setup(project, new AnthropicProvider(JsonHttp.Create(handler))), useCache: true);

        BatchJob job = (await runner.SubmitBatchAsync(new TranslateOptions(), CancellationToken.None))!;
        BatchStatus waiting = await runner.GetBatchStatusAsync(BatchJobs.Load(project.Root)!, CancellationToken.None);
        BatchStatus ended = await runner.GetBatchStatusAsync(job, CancellationToken.None);
        TranslateResult result = await runner.CollectBatchAsync(job, ended, CancellationToken.None);

        Assert.AreEqual("msgbatch_1", job.BatchId);
        Assert.AreEqual(2, submitted!.Count, "Three lines in batches of two.");
        Assert.IsFalse(submitted[0]!["params"]!.AsObject().ContainsKey("fallbacks"), "Fallbacks aren't available for batches.");
        Assert.IsFalse(waiting.Ended);
        Assert.AreEqual(1, waiting.Done);
        Assert.AreEqual("Overloaded", ended.Errors["r2"]);
        Assert.AreEqual(3, result.Translated);
        Assert.AreEqual(1, result.Requests, "Only the errored request's line was asked again.");
        Assert.AreEqual(0.009m, result.Cost, "$0.006 for the normal request (1,000 in, 100 out), plus half of $0.006 for the batch answer.");
        Assert.IsNull(BatchJobs.Load(project.Root), "The collected batch is forgotten.");
        Assert.IsTrue(ReadTranslationFile(project, Script).Units.All(u => u.Status == TranslationStatus.Machine));
    }

    [TestMethod]
    public async Task OpenAIBatches_UploadAFile_AndReadTheOutputFile()
    {
        using var temp = new TempDirectory();
        Project project = await ThreeLinesAsync(temp);
        var lines = new List<JsonObject>();
        var handler = new FakeHttpHandler();
        handler.Respond = request =>
        {
            if (request.Url.EndsWith("/v1/files", StringComparison.Ordinal))
            {
                lines.AddRange(request.Body!.Split('\n').Where(l => l.StartsWith("{\"custom_id\"", StringComparison.Ordinal)).Select(l => JsonNode.Parse(l)!.AsObject()));
                StringAssert.Contains(request.Body, "name=\"purpose\"");
                StringAssert.Contains(request.Body, "filename=\"vnt-batch.jsonl\"");
                return FakeHttpHandler.Json(200, """{"id": "file-in", "object": "file", "purpose": "batch"}""");
            }

            if (request.Method == HttpMethod.Post && request.Url.EndsWith("/v1/batches", StringComparison.Ordinal))
            {
                Assert.AreEqual("file-in", request.Json["input_file_id"]!.GetValue<string>());
                return FakeHttpHandler.Json(200, """{"id": "batch_1", "object": "batch", "status": "validating"}""");
            }

            if (request.Url.EndsWith("/v1/batches/batch_1", StringComparison.Ordinal))
            {
                return FakeHttpHandler.Json(200, """{"id": "batch_1", "status": "completed", "output_file_id": "file-out", "error_file_id": null, "request_counts": {"total": 2, "completed": 2, "failed": 0}}""");
            }

            string output = string.Join("\n", lines.Select(line => new JsonObject
            {
                ["custom_id"] = line["custom_id"]!.GetValue<string>(),
                ["response"] = new JsonObject
                {
                    ["status_code"] = 200,
                    ["body"] = new JsonObject
                    {
                        ["model"] = "gpt-5.1",
                        ["choices"] = new JsonArray(new JsonObject
                        {
                            ["message"] = new JsonObject { ["content"] = Answer(line["body"]!["messages"]![1]!["content"]!.GetValue<string>()) },
                            ["finish_reason"] = "stop",
                        }),
                        ["usage"] = new JsonObject { ["prompt_tokens"] = 100, ["completion_tokens"] = 10 },
                    },
                },
            }.ToJsonString()));
            return FakeHttpHandler.Json(200, output);
        };
        var runner = new TranslationRunner(Setup(project, OpenAICompatibleProvider.OpenAI(JsonHttp.Create(handler))), useCache: true);

        BatchJob job = (await runner.SubmitBatchAsync(new TranslateOptions(), CancellationToken.None))!;
        BatchStatus status = await runner.GetBatchStatusAsync(job, CancellationToken.None);
        TranslateResult result = await runner.CollectBatchAsync(job, status, CancellationToken.None);

        Assert.AreEqual(2, lines.Count);
        Assert.AreEqual("/v1/chat/completions", lines[0]["url"]!.GetValue<string>());
        Assert.AreEqual("https://api.openai.com/v1/files/file-out/content", handler.Requests[^1].Url);
        Assert.AreEqual(3, result.Translated);
        Assert.AreEqual(0, result.Requests, "Every answer came from the batch.");
    }

    [TestMethod]
    public async Task ABatchRequestWithoutAnAnswer_IsAskedAgain_AndItsLinesSayWhyWhenThatFails()
    {
        using var temp = new TempDirectory();
        Project project = await ThreeLinesAsync(temp);
        var provider = new FakeTranslationProvider();
        var runner = new TranslationRunner(Setup(project, provider), useCache: false);
        BatchJob job = (await runner.SubmitBatchAsync(new TranslateOptions(), CancellationToken.None))!;
        provider.BatchesEnded = true;
        provider.BatchErrors["r2"] = "expired";
        provider.Errors.Enqueue(new ProviderException("invalid key"));
        BatchStatus status = await runner.GetBatchStatusAsync(job, CancellationToken.None);

        await Assert.ThrowsExactlyAsync<VntException>(() => runner.CollectBatchAsync(job, status, CancellationToken.None));

        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.IsTrue(file.Units.Take(2).All(u => u.Status == TranslationStatus.Machine && u.Error is null), "The answered request was saved.");
        Assert.AreEqual("", file.Units[2].Translation);
        Assert.AreEqual(TranslationStatus.Untranslated, file.Units[2].Status);
        Assert.AreEqual("The batch request got no answer (expired), and asking again failed: Fake AI (tests): invalid key.", file.Units[2].Error);
        Assert.IsNotNull(BatchJobs.Load(project.Root), "The batch stays, to be collected again.");

        TranslateResult again = await runner.CollectBatchAsync(job, status, CancellationToken.None);

        Assert.AreEqual(3, again.Translated);
        TextUnit retried = ReadTranslationFile(project, Script).Units[2];
        Assert.AreEqual(TranslationStatus.Machine, retried.Status);
        Assert.IsNull(retried.Error, "Translated now: the error goes.");
    }
}
