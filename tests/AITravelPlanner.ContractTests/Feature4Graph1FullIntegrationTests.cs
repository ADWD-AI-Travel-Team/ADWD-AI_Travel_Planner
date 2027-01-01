using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using AITravelPlanner.Infrastructure.EventBus;
using AITravelPlanner.Infrastructure.Places;
using eShop.EventBus.Abstractions;
using Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace AITravelPlanner.ContractTests;

public sealed class Graph1EndToEndFactAttribute : FactAttribute
{
    public Graph1EndToEndFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GRAPH1_E2E_PYTHON"))
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GRAPH1_E2E_AMQP_URL")))
            Skip = "Set GRAPH1_E2E_PYTHON and GRAPH1_E2E_AMQP_URL for the isolated synthetic test.";
    }
}

public sealed class Feature4Graph1FullIntegrationTests(Graph1PostgresFixture fixture)
    : IClassFixture<Graph1PostgresFixture>
{
    private const string WorkerSecret = "synthetic-graph1-e2e-worker-secret";
    private static readonly string[] PlanningDates = ["2026-12-20"];

    [Graph1EndToEndFact]
    public async Task Core_consumer_does_not_republish_outbound_planning_commands()
    {
        var broker = new Uri(Environment.GetEnvironmentVariable("GRAPH1_E2E_AMQP_URL")!);
        Assert.True(broker.IsLoopback);
        var userInfo = broker.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = Uri.UnescapeDataString(userInfo[1]);
        var exchange = $"graph1-loop-test-{Guid.NewGuid():N}";
        const string coreQueue = "ai-travel-planner.integration-events";
        var observerQueue = $"{exchange}.observer";
        var routingKey = nameof(PlanningRequestedIntegrationEvent);

        var connectionFactory = new ConnectionFactory
        {
            HostName = broker.Host,
            Port = broker.Port,
            UserName = username,
            Password = password
        };
        await using var connection = await connectionFactory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true);
        await channel.QueueDeclareAsync(coreQueue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(coreQueue, exchange, routingKey);
        await channel.QueueDeclareAsync(observerQueue, durable: false, exclusive: true, autoDelete: true);
        await channel.QueueBindAsync(observerQueue, exchange, routingKey);

        await using var db = fixture.CreateDbContext();
        await using var host = new EndToEndHost(
            db.Database.GetConnectionString()!, broker, username, password, exchange);
        await using var scope = host.Services.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while ((await channel.QueueDeclarePassiveAsync(coreQueue, timeout.Token)).ConsumerCount == 0)
            await Task.Delay(50, timeout.Token);

        var publisher = scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>();
        await publisher.PublishAsync(
            new PlanningRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()), timeout.Token);

        while ((await channel.QueueDeclarePassiveAsync(observerQueue, timeout.Token)).MessageCount == 0)
            await Task.Delay(50, timeout.Token);
        await Task.Delay(TimeSpan.FromSeconds(2), timeout.Token);
        var observed = await channel.QueueDeclarePassiveAsync(observerQueue, timeout.Token);
        Assert.Equal(1u, observed.MessageCount);
        Assert.Equal(0u, (await channel.QueueDeclarePassiveAsync(coreQueue, timeout.Token)).MessageCount);
    }

    [Graph1EndToEndFact]
    public async Task Outbox_broker_and_python_worker_complete_a_synthetic_run()
    {
        var python = Environment.GetEnvironmentVariable("GRAPH1_E2E_PYTHON")!;
        var broker = new Uri(Environment.GetEnvironmentVariable("GRAPH1_E2E_AMQP_URL")!);
        var model = Environment.GetEnvironmentVariable("GRAPH1_E2E_MODEL") ?? "fake";
        var usePoDataset = Environment.GetEnvironmentVariable("GRAPH1_E2E_PO_DATASET") == "1";
        Assert.True(model is "fake" or "live", "GRAPH1_E2E_MODEL must be fake or live.");
        Assert.True(broker.IsLoopback);
        Assert.Equal("amqp", broker.Scheme);
        Assert.Equal("/", broker.AbsolutePath);
        var userInfo = broker.UserInfo.Split(':', 2);
        Assert.Equal(2, userInfo.Length);
        var exchange = $"graph1-e2e-{Guid.NewGuid():N}";

        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var generatedCertificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(
            generatedCertificate.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
        var certificatePath = Path.Combine(Path.GetTempPath(), $"graph1-e2e-{Guid.NewGuid():N}.pem");
        await File.WriteAllTextAsync(certificatePath, certificate.ExportCertificatePem());

        try
        {
            await using var db = fixture.CreateDbContext();
            Dictionary<string, string>? poNames = null;
            if (usePoDataset)
            {
                var dataset = Path.GetFullPath(Path.Combine(
                    AppContext.BaseDirectory, "..", "..", "..", "..", "..", "atp-data-export"));
                var placesPath = Path.Combine(dataset, "places.json");
                var menuPath = Path.Combine(dataset, "menu_items.json");
                await new PlaceDatasetImporter(db).ImportAsync(placesPath, menuPath, CancellationToken.None);
                using var placesDocument = JsonDocument.Parse(await File.ReadAllTextAsync(placesPath));
                poNames = placesDocument.RootElement.EnumerateArray().ToDictionary(
                    item => item.GetProperty("id").GetString()!,
                    item => item.GetProperty("name").GetString()!);
            }
            await using var host = new EndToEndHost(
                db.Database.GetConnectionString()!, broker, userInfo[0], userInfo[1], exchange);
            host.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
            host.StartServer();
            var addresses = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
            var coreUrl = Assert.Single(addresses.Addresses);
            Assert.StartsWith("https://127.0.0.1:", coreUrl);
            using var client = new HttpClient(new HttpClientHandler
            {
                UseCookies = false,
                UseProxy = false,
                ServerCertificateCustomValidationCallback = (_, peer, _, _) =>
                    peer is not null && peer.Thumbprint == certificate.Thumbprint
            })
            { BaseAddress = new Uri(coreUrl) };
            using var worker = StartWorker(python, broker, coreUrl, certificatePath, exchange, model);
            try
            {
                // Drain both redirected pipes while the worker runs: a full pipe can block process exit.
                var errors = worker.StandardError.ReadToEndAsync();
                var ready = await worker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
                var output = worker.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                Assert.Equal("READY", ready);
                using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/csrf");
                csrfRequest.Headers.Add("Cookie", fixture.SessionCookie);
                using var csrfResponse = await client.SendAsync(csrfRequest);
                Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
                using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
                var csrfToken = csrf.RootElement.GetProperty("requestToken").GetString()!;
                var cookies = string.Join("; ", csrfResponse.Headers.GetValues("Set-Cookie")
                    .Select(value => value.Split(';', 2)[0]).Append(fixture.SessionCookie));
                var submission = Guid.NewGuid();
                using var create = new HttpRequestMessage(HttpMethod.Post, "/agent/runs")
                {
                    Content = JsonContent.Create(new
                    {
                        dates = PlanningDates,
                        dailyWindow = new { startTime = "09:00", endTime = "21:00" },
                        startingPlaceId = "p001"
                    })
                };
                create.Headers.Add("Cookie", cookies);
                create.Headers.Add("Origin", "https://frontend.example");
                create.Headers.Add("X-CSRF-TOKEN", csrfToken);
                create.Headers.Add("Idempotency-Key", submission.ToString("D"));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(110));
                var createTask = client.SendAsync(create, deadline.Token);
                try
                {
                    Guid runId = Guid.Empty;
                    while (runId == Guid.Empty)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        runId = await db.PlanningSessions.AsNoTracking()
                            .Where(item => item.OwnerAccountId == fixture.AccountId && item.ClientSubmissionId == submission)
                            .Select(item => item.AgentRun == null ? Guid.Empty : item.AgentRun.RunId)
                            .SingleOrDefaultAsync(deadline.Token);
                        if (runId == Guid.Empty)
                            await Task.Delay(25, deadline.Token);
                    }

                    await using (var scope = host.Services.CreateAsyncScope())
                    {
                        var outbox = ActivatorUtilities.CreateInstance<OutboxProcessingBackgroundService>(scope.ServiceProvider);
                        await outbox.Execute(null!, deadline.Token);
                    }
                    await worker.WaitForExitAsync(deadline.Token);
                    await output.WaitAsync(deadline.Token);
                    var workerErrors = await errors.WaitAsync(deadline.Token);
                    Assert.True(worker.ExitCode == 0, $"Synthetic worker failed: {workerErrors}");
                    using var created = await createTask;
                    Assert.True(created.StatusCode == HttpStatusCode.Created
                        || (model == "live" && created.StatusCode == HttpStatusCode.Accepted));
                    if (created.StatusCode == HttpStatusCode.Created)
                    {
                        using var createdBody = JsonDocument.Parse(await created.Content.ReadAsStringAsync(deadline.Token));
                        Assert.Equal(8, createdBody.RootElement.GetProperty("candidates").GetArrayLength());
                    }

                    using var read = new HttpRequestMessage(HttpMethod.Get, $"/agent/runs/{runId:D}");
                    read.Headers.Add("Cookie", fixture.SessionCookie);
                    using var readResponse = await client.SendAsync(read, deadline.Token);
                    Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
                    using var readBody = JsonDocument.Parse(await readResponse.Content.ReadAsStringAsync(deadline.Token));
                    Assert.Equal("awaiting_candidate_confirmation", readBody.RootElement.GetProperty("status").GetString());
                    var candidates = readBody.RootElement.GetProperty("candidates");
                    Assert.Equal(8, candidates.GetArrayLength());
                    if (poNames is not null)
                    {
                        foreach (var candidate in candidates.EnumerateArray())
                            Assert.Equal(poNames[candidate.GetProperty("placeId").GetString()!],
                                candidate.GetProperty("name").GetString());
                    }
                    var selectedPlaceId = poNames is null ? "p001" : candidates[0].GetProperty("placeId").GetString()!;

                    using var confirm = new HttpRequestMessage(HttpMethod.Post, $"/agent/runs/{runId:D}/candidate-confirmations")
                    {
                        Content = JsonContent.Create(new { selectedPlaceIds = new[] { selectedPlaceId }, pinnedPlaceIds = Array.Empty<string>() })
                    };
                    confirm.Headers.Add("Cookie", cookies);
                    confirm.Headers.Add("Origin", "https://frontend.example");
                    confirm.Headers.Add("X-CSRF-TOKEN", csrfToken);
                    using var confirmed = await client.SendAsync(confirm, deadline.Token);
                    Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
                }
                finally
                {
                    await deadline.CancelAsync();
                    if (!createTask.IsCompleted)
                    {
                        try { await createTask; }
                        catch (OperationCanceledException) { }
                    }
                }
            }
            finally
            {
                if (!worker.HasExited)
                    worker.Kill(entireProcessTree: true);
            }
        }
        finally
        {
            File.Delete(certificatePath);
        }
    }

    private static Process StartWorker(
        string python, Uri broker, string coreUrl, string certificatePath, string exchange, string model)
    {
        var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "PlannerAgent"));
        var start = new ProcessStartInfo(python)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine("tests", "graph1_e2e_worker.py"));
        start.Environment["PYTHONPATH"] = directory;
        start.Environment["RABBITMQ_URL"] = broker.ToString();
        start.Environment["RABBITMQ_EXCHANGE"] = exchange;
        start.Environment["RABBITMQ_QUEUE"] = $"{exchange}.queue";
        start.Environment["RABBITMQ_DEAD_LETTER_QUEUE"] = $"{exchange}.dead";
        start.Environment["RABBITMQ_DEAD_LETTER_ROUTING_KEY"] = $"{exchange}.dead";
        start.Environment["GRAPH1_CORE_URL"] = coreUrl;
        start.Environment["GRAPH1_WORKER_SECRET"] = WorkerSecret;
        start.Environment["GEMINI_API_KEY"] = "synthetic-gemini-key";
        start.Environment["GEMINI_MODEL_NAME"] = "gemini-test";
        start.Environment["GRAPH1_E2E_MODEL"] = model;
        start.Environment["CORE_CA_FILE"] = certificatePath;
        return Process.Start(start) ?? throw new InvalidOperationException("The Graph 1 worker could not start.");
    }

    private sealed class EndToEndHost(
        string connectionString, Uri broker, string username, string password, string exchange)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["Auth:FrontendOrigin"] = "https://frontend.example",
                    ["Graph1:WorkerSecret"] = WorkerSecret,
                    ["MCP:SecretKey"] = "synthetic-distinct-mcp-secret",
                    ["RabbitMQ:HostName"] = broker.Host,
                    ["RabbitMQ:Port"] = broker.Port.ToString(),
                    ["RabbitMQ:UserName"] = Uri.UnescapeDataString(username),
                    ["RabbitMQ:Password"] = Uri.UnescapeDataString(password),
                    ["RabbitMQ:ExchangeName"] = exchange
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddHostedService<RabbitMqIntegrationEventConsumer>();
            });
        }
    }
}
