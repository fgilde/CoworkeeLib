using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coworkee.Extraction;

/// <summary>Runs a queued extraction as the user who queued it (his access to the document is checked again). Never throws: a retry would ask the AI twice.</summary>
internal sealed class ExtractionJob(CoworkeeDbContext db, ExtractionRunner runner, TimeProvider clock, ILogger<ExtractionJob> logger) : IBackgroundJob<Guid>
{
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await db.Set<StoredExtraction>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) is not { Status: Contracts.Extraction.ExtractionStatus.Queued } stored)
        {
            return;
        }

        (stored.Status, stored.StartedAt) = (Contracts.Extraction.ExtractionStatus.Running, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            var options = stored.Options is null ? null : System.Text.Json.JsonSerializer.Deserialize<ExtractionOptions>(stored.Options, StoredExtraction.Json);
            var result = await runner.RunAsync(new DocumentSource(stored.SourceKind, stored.SourceId), stored.ReadSchema(), options, cancellationToken);
            if (result.IsSuccess)
            {
                stored.Complete(result.Value, clock.GetUtcNow());
            }
            else
            {
                stored.Fail(result.Error!.Message, clock.GetUtcNow());
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Extraction {ExtractionId} failed", id);
            stored.Fail("The extraction failed unexpectedly. Try again later.", clock.GetUtcNow());
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }
}

internal sealed class ExtractionQueuedHandler(IBackgroundJobs jobs) : IDomainEventHandler<ExtractionQueued>
{
    public Task HandleAsync(ExtractionQueued domainEvent, CancellationToken cancellationToken)
    {
        jobs.Enqueue<ExtractionJob, Guid>(domainEvent.ExtractionId);
        return Task.CompletedTask;
    }
}
