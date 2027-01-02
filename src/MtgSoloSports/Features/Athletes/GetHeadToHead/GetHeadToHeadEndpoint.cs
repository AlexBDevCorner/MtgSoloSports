using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Shared;

namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public static class GetHeadToHeadEndpoint
{
    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        MapHeadToHead(app);
        MapOpponents(app);
    }

    private static void MapHeadToHead(WebApplication app)
    {
        app.MapGet("/api/saves/{saveId:guid}/athletes/{athleteId:int}/head-to-head/{opponentId:int}", (
            Guid saveId,
            int athleteId,
            int opponentId,
            GetHeadToHeadHandler handler,
            CancellationToken cancellationToken) =>
        {
            ArgumentNullException.ThrowIfNull(handler);
            return GuardAsync(async () =>
            {
                GetHeadToHeadResponse response = await handler.HandleAsync(saveId, athleteId, opponentId, cancellationToken).ConfigureAwait(false);
                return Results.Ok(response);
            });
        });
    }

    private static void MapOpponents(WebApplication app)
    {
        app.MapGet("/api/saves/{saveId:guid}/athletes/{athleteId:int}/head-to-head/opponents", (
            Guid saveId,
            int athleteId,
            string? q,
            int? take,
            GetHeadToHeadHandler handler,
            CancellationToken cancellationToken) =>
        {
            ArgumentNullException.ThrowIfNull(handler);
            return GuardAsync(async () =>
            {
                GetHeadToHeadOpponentsResponse response = await handler.HandleOpponentsAsync(saveId, athleteId, q, take, cancellationToken).ConfigureAwait(false);
                return Results.Ok(response);
            });
        });
    }

    private static async Task<IResult> GuardAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = ValidationMessage(ex) });
        }
        catch (SaveNotFoundException)
        {
            return Results.NotFound();
        }
        catch (AthleteHeadToHeadNotFoundException)
        {
            return Results.NotFound();
        }
        catch (SaveCorruptionException)
        {
            return Results.Json(
                new { error = "The head-to-head comparison could not be loaded because the save data may be damaged." },
                statusCode: StatusCodes.Status500InternalServerError);
        }
        catch (InvalidOperationException)
        {
            return Results.BadRequest(new { error = "The head-to-head request is not valid for this save." });
        }
    }

    private static string ValidationMessage(ArgumentException exception)
    {
        string message = exception.Message;
        const string parameterSuffix = " (Parameter '";
        int suffixAt = message.LastIndexOf(parameterSuffix, StringComparison.Ordinal);
        return suffixAt > 0 ? message[..suffixAt] : message;
    }
}
