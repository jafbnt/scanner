using System.Text.Json.Serialization;
using Scanner;

var port = int.TryParse(Environment.GetEnvironmentVariable("SCANNER_PORT"), out var parsed) ? parsed : 7227;
var origins = (Environment.GetEnvironmentVariable("SCANNER_ORIGINS") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var fake = Environment.GetEnvironmentVariable("SCANNER_FAKE") == "1";
var autoStart = args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
var underTest = AppDomain.CurrentDomain.GetAssemblies()
    .Any(a => a.GetName().Name == "Microsoft.AspNetCore.Mvc.Testing");

// Uma instância só — o auto-start no logon não deve abrir outro processo.
using var singleton = new Mutex(true, $@"Local\Scanner.Agent:{port}", out var createdNew);
if (!underTest && !createdNew)
{
    // WinExe não tem console: abre a UI pra o duplo clique não parecer “morto”.
    OpenUi(port);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.TimestampFormat = "HH:mm:ss ";
});
if (!underTest)
    builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddCors(o => o.AddDefaultPolicy(policy =>
{
    policy.AllowAnyHeader().AllowAnyMethod();
    if (origins.Length == 0) policy.SetIsOriginAllowed(_ => true);
    else policy.WithOrigins(origins);
}));
builder.Services.AddSingleton<ScanStore>();
builder.Services.AddSingleton<IScanner>(_ => fake ? new FakeScanner() : new Naps2Scanner());

var app = builder.Build();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
    await next();
});
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

var appVersion = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
app.MapGet("/api/health", () => Results.Ok(new { ok = true, fake, version = appVersion }));

app.MapGet("/api/scanners", async (IScanner scanner, CancellationToken ct) =>
    Results.Ok(await scanner.ListAsync(ct)));

app.MapPost("/api/scans", (ScanRequest req, IScanner scanner, ScanStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.DeviceId) || string.IsNullOrWhiteSpace(req.Driver))
        return Results.BadRequest(new { error = "Escolha um scanner." });
    if (req.Dpi is < 0 or > 1200)
        return Results.BadRequest(new { error = "DPI inválido." });
    var source = string.IsNullOrWhiteSpace(req.PaperSource) ? "auto" : req.PaperSource.Trim().ToLowerInvariant();
    if (source is not ("auto" or "flatbed" or "feeder" or "duplex"))
        return Results.BadRequest(new { error = "Origem do papel inválida." });
    var bitDepth = string.IsNullOrWhiteSpace(req.BitDepth) ? "color" : req.BitDepth.Trim().ToLowerInvariant();
    if (bitDepth is not ("color" or "gray" or "grayscale" or "bw" or "blackandwhite"))
        return Results.BadRequest(new { error = "Tipo de pixel inválido." });

    if (!store.TryBegin(out var job))
        return Results.Conflict(new { error = "Já existe uma digitalização em andamento." });

    var command = new ScanCommand(
        req.DeviceId,
        req.Driver,
        req.Dpi,
        source,
        req.NativeUi ?? true,
        bitDepth,
        req.ExcludeBlankPages ?? false);
    _ = Task.Run(async () =>
    {
        try
        {
            await scanner.ScanAsync(command, page =>
            {
                store.AddPage(job.Id, page);
                return Task.CompletedTask;
            }, store.Token(job.Id));
            store.Complete(job.Id);
        }
        catch (OperationCanceledException)
        {
            store.Fail(job.Id, "Digitalização cancelada.");
        }
        catch (Exception ex)
        {
            store.Fail(job.Id, ex.Message);
        }
        finally
        {
            store.Release();
        }
    });

    return Results.Json(new { job.Id, job.Status }, statusCode: StatusCodes.Status202Accepted);
});

app.MapGet("/api/scans/{id}", (string id, ScanStore store) =>
    store.Get(id) is { } job ? Results.Ok(job) : Results.NotFound(new { error = "Digitalização não encontrada." }));

app.MapDelete("/api/scans/{id}", (string id, ScanStore store) =>
{
    if (store.Get(id) is null) return Results.NotFound(new { error = "Digitalização não encontrada." });
    // shortcut: o cancelamento vale entre páginas; a janela do driver tem o cancelar dela.
    store.Cancel(id);
    return Results.NoContent();
});

app.MapGet("/api/scans/{id}/pages/{number:int}", (string id, int number, ScanStore store, HttpContext ctx) =>
{
    var page = store.Page(id, number);
    if (page is null) return Results.NotFound(new { error = "Página não encontrada." });
    ctx.Response.Headers.CacheControl = "no-store";
    return Results.File(page, "image/jpeg");
});

app.MapGet("/api/scans/{id}/document", (string id, ScanStore store, string? order) =>
{
    var pages = ParseOrder(order);
    var pdf = store.Pdf(id, pages);
    if (pdf is null) return Results.NotFound(new { error = "Ainda não há páginas para montar o PDF." });
    return Results.File(pdf, "application/pdf", "digitalizacao.pdf");
});

app.MapPost("/api/scans/{id}/document", (string id, DocumentOrder? body, ScanStore store) =>
{
    var pdf = store.Pdf(id, body?.Order);
    if (pdf is null) return Results.NotFound(new { error = "Ainda não há páginas para montar o PDF." });
    return Results.File(pdf, "application/pdf", "digitalizacao.pdf");
});

app.MapGet("/api/scans/{id}/pages/{number:int}/document", (string id, int number, ScanStore store) =>
{
    var pdf = store.PdfPage(id, number);
    if (pdf is null) return Results.NotFound(new { error = "Página não encontrada." });
    return Results.File(pdf, "application/pdf", $"imagem-{number:00}.pdf");
});

app.MapFallbackToFile("index.html");

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine(fake
        ? $"Modo de teste (sem scanner) em http://127.0.0.1:{port}"
        : $"Ged Web Scanner em http://127.0.0.1:{port}");
    if (!underTest && !autoStart)
        OpenUi(port);
});

app.Run();

static void OpenUi(int listenPort)
{
    try
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = $"http://127.0.0.1:{listenPort}/",
            UseShellExecute = true,
        });
    }
    catch
    {
        // sem browser padrão — o agente já está (ou ficará) escutando
    }
}

public sealed record ScanRequest(
    string DeviceId,
    string Driver,
    int Dpi,
    string? PaperSource,
    bool? NativeUi,
    string? BitDepth = null,
    bool? ExcludeBlankPages = null);

public sealed record DocumentOrder(int[]? Order);

public partial class Program
{
    private static int[]? ParseOrder(string? order)
    {
        if (string.IsNullOrWhiteSpace(order)) return null;
        var parts = order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var pages = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out pages[i]) || pages[i] < 1)
                return null;
        }
        return pages;
    }
}
