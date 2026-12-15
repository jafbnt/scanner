using System.Text.Json.Serialization;
using Scanner;

var port = int.TryParse(Environment.GetEnvironmentVariable("SCANNER_PORT"), out var parsed) ? parsed : 7227;
var origins = (Environment.GetEnvironmentVariable("SCANNER_ORIGINS") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var fake = Environment.GetEnvironmentVariable("SCANNER_FAKE") == "1";
var underTest = AppDomain.CurrentDomain.GetAssemblies()
    .Any(a => a.GetName().Name == "Microsoft.AspNetCore.Mvc.Testing");

var builder = WebApplication.CreateBuilder(args);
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

app.MapGet("/api/health", () => Results.Ok(new { ok = true, fake }));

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

    if (!store.TryBegin(out var job))
        return Results.Conflict(new { error = "Já existe uma digitalização em andamento." });

    var command = new ScanCommand(req.DeviceId, req.Driver, req.Dpi, source, req.NativeUi ?? true);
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

app.MapGet("/api/scans/{id}/document", (string id, ScanStore store) =>
{
    var pdf = store.Pdf(id);
    if (pdf is null) return Results.NotFound(new { error = "Ainda não há páginas para montar o PDF." });
    return Results.File(pdf, "application/pdf", "digitalizacao.pdf");
});

app.MapFallbackToFile("index.html");

app.Lifetime.ApplicationStarted.Register(() =>
    Console.WriteLine(fake
        ? $"Modo de teste (sem scanner) em http://127.0.0.1:{port}"
        : $"Scanner em http://127.0.0.1:{port}"));

app.Run();

public sealed record ScanRequest(string DeviceId, string Driver, int Dpi, string? PaperSource, bool? NativeUi);

public partial class Program;
