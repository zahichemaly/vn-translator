using Vnt.Core;
using Vnt.Core.Projects;
using Vnt.Translation;

namespace Vnt.Workflows.Translation;

/// <summary>
/// <c>vnt translate --batch</c>: the checks around a provider's batch API. Submitting, polling and collecting are
/// <see cref="TranslationRunner"/>'s.
/// </summary>
public static class BatchWorkflow
{
    /// <summary>An error when the provider has no batch API.</summary>
    public static void RequireBatchMode(TranslateSetup setup)
    {
        if (setup.Provider is not IBatchProvider || setup.Provider.IsLocal)
        {
            throw new VntException(
                $"{setup.Provider.DisplayName} has no batch mode.",
                new VntFix(VntFixAction.Translate, "Run 'vnt translate' without --batch."));
        }
    }

    /// <summary>The batch waiting to be collected, whichever model submitted it; null when none is waiting.</summary>
    public static BatchJob? Waiting(Project project) => BatchJobs.Load(project.Root);

    /// <summary>
    /// The batch waiting to be collected, or null. An error when it was submitted with another model, which must collect it.
    /// </summary>
    public static BatchJob? FindWaiting(TranslateSetup setup)
    {
        BatchJob? job = BatchJobs.Load(setup.Project.Root);
        if (job is not null
            && (!string.Equals(job.Provider, setup.Provider.Id, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(job.Model, setup.Model, StringComparison.OrdinalIgnoreCase)))
        {
            throw new VntException(
                $"A batch for {job.Model} ({job.Provider}) is waiting. Collect it with that model first (vnt translate --batch --model {job.Model}), " +
                $"or delete cache/{BatchJobs.FileName} to drop it.");
        }

        return job;
    }
}
