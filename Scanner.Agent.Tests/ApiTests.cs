using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Scanner.Tests;

public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _client;

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("SCANNER_FAKE", "1");
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_retorna_versao()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/health", Json);
        Assert.True(json.GetProperty("ok").GetBoolean());
        Assert.Equal("1.0.0", json.GetProperty("version").GetString());
    }

    [Fact]
    public async Task Digitalizacao_devolve_pagina_e_pdf()
    {
        var list = await _client.GetFromJsonAsync<ScannerList>("/api/scanners", Json);
        var device = Assert.Single(list!.Scanners);

        var start = await _client.PostAsJsonAsync("/api/scans", new ScanRequest(device.Id, device.Driver, 200, "flatbed", false));
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var started = await start.Content.ReadFromJsonAsync<JobView>(Json);

        JobView? job = null;
        for (var i = 0; i < 40; i++)
        {
            job = await _client.GetFromJsonAsync<JobView>($"/api/scans/{started!.Id}", Json);
            if (job!.Status != "running") break;
            await Task.Delay(50);
        }

        Assert.Equal("completed", job!.Status);
        Assert.Equal(1, job.PageCount);

        var page = await _client.GetByteArrayAsync($"/api/scans/{job.Id}/pages/1");
        Assert.Equal(0xFF, page[0]);
        Assert.Equal(0xD8, page[1]);

        var pdf = await _client.GetByteArrayAsync($"/api/scans/{job.Id}/document");
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        Assert.True(pdf.AsSpan().IndexOf(page) >= 0);
    }
}
