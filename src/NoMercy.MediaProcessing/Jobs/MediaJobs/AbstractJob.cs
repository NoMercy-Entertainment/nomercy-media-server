using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

public abstract class AbstractJob : IShouldQueue, IReportsProgress
{
    protected JobProgressHandle Progress { get; } = new();

    public void UseProgress(IJobProgress progress) => Progress.Use(progress);

    public abstract string QueueName { get; }
    public abstract int Priority { get; }

    public abstract Task Handle();

    public void Dispose() { }
}
