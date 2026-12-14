#nullable enable
using System.Text.Json;
using Duelverse.DuelWorker;

var contentRoot = Path.Combine(AppContext.BaseDirectory, "Content", "packs");
var sharedScripts = Path.Combine(AppContext.BaseDirectory, "Content", "shared", "ignis");
bool testMode = Environment.GetEnvironmentVariable("DUELVERSE_WORKER_TEST_MODE") == "1";
for (int index = 0; index < args.Length; index++)
{
    switch (args[index])
    {
        case "--content-root" when index + 1 < args.Length:
            contentRoot = args[++index];
            break;
        case "--shared-scripts" when index + 1 < args.Length:
            sharedScripts = args[++index];
            break;
        case "--test-mode":
            testMode = true;
            break;
        default:
            Console.Error.WriteLine($"Unknown argument: {args[index]}");
            return 2;
    }
}

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
};
using var session = new DuelWorkerSession(contentRoot, sharedScripts, Console.Error.WriteLine, testMode);
Console.Error.WriteLine("DUEL_WORKER_READY 1");
string? line;
while ((line = Console.In.ReadLine()) != null)
{
    WorkerCommand? command = null;
    try
    {
        command = JsonSerializer.Deserialize<WorkerCommand>(line, jsonOptions)
            ?? throw new InvalidDataException("Empty worker command.");
        if (command.SchemaVersion != 1)
            throw new InvalidDataException($"Unsupported schemaVersion {command.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(command.CommandId) || string.IsNullOrWhiteSpace(command.RoomId))
            throw new InvalidDataException("commandId and roomId are required.");

        IReadOnlyList<WorkerEventBatch> batches = command.Type switch
        {
            "start" => session.Start(command),
            "resync" => session.Resync(command),
            "submit_response" => session.Submit(command),
            "stop" => Array.Empty<WorkerEventBatch>(),
            _ => throw new InvalidDataException($"Unsupported worker command type {command.Type}.")
        };
        foreach (var batch in batches)
        {
            batch.AckCommandId = command.CommandId;
            Console.Out.WriteLine(JsonSerializer.Serialize(batch, jsonOptions));
        }
        Console.Out.Flush();
        if (command.Type == "stop") break;
    }
    catch (Exception exception)
    {
        var batch = new WorkerEventBatch
        {
            BatchId = $"worker-error-{command?.CommandId ?? "unknown"}",
            RoomId = command?.RoomId ?? "",
            AckCommandId = command?.CommandId,
            Events =
            {
                new WorkerEvent
                {
                    Type = "worker_error",
                    WorkerError = new WorkerErrorEvent
                    {
                        Code = "worker_command_failed",
                        Message = exception.Message
                    }
                }
            }
        };
        Console.Out.WriteLine(JsonSerializer.Serialize(batch, jsonOptions));
        Console.Out.Flush();
    }
}
return 0;
