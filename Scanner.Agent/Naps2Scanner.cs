using NAPS2.Images;
using NAPS2.Images.Skia;
using NAPS2.Scan;

namespace Scanner;

// Roda na sessão de quem está logado. Um serviço do Windows (sessão 0) não enxerga o TWAIN.
public sealed class Naps2Scanner : IScanner, IDisposable
{
    private readonly ScanningContext _context;
    private readonly ScanController _controller;
    private readonly string? _workerWarning;

    public Naps2Scanner()
    {
        _context = new ScanningContext(new SkiaImageContext());
        if (OperatingSystem.IsWindows())
        {
            try { _context.SetUpWin32Worker(); }
            catch (Exception ex) { _workerWarning = "twain: " + ex.Message; }
        }
        _controller = new ScanController(_context);
    }

    public async Task<ScannerList> ListAsync(CancellationToken ct)
    {
        var scanners = new List<ScannerDevice>();
        var warnings = new List<string>();
        if (_workerWarning is not null) warnings.Add(_workerWarning);

        foreach (var driver in Drivers())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var device in await _controller.GetDeviceList(driver))
                    scanners.Add(new ScannerDevice(device.ID, device.Name, device.Driver.ToString().ToLowerInvariant()));
            }
            catch (Exception ex)
            {
                warnings.Add($"{driver.ToString().ToLowerInvariant()}: {ex.Message}");
            }
        }

        return new ScannerList(scanners, warnings);
    }

    public async Task ScanAsync(ScanCommand command, Func<byte[], Task> onPage, CancellationToken ct)
    {
        if (!Enum.TryParse<Driver>(command.Driver, true, out var driver))
            throw new ArgumentException("Driver inválido.");

        var device = (await _controller.GetDeviceList(driver)).FirstOrDefault(d => d.ID == command.DeviceId)
            ?? throw new InvalidOperationException("Scanner não encontrado. Atualize a lista.");

        var options = new ScanOptions
        {
            Device = device,
            Driver = driver,
            Dpi = command.Dpi,
            PaperSource = Paper(command.PaperSource),
            UseNativeUI = command.NativeUi,
            BitDepth = Depth(command.BitDepth),
            ExcludeBlankPages = command.ExcludeBlankPages,
        };

        await foreach (var image in _controller.Scan(options, ct))
        {
            using (image)
            using (var encoded = image.SaveToMemoryStream(ImageFileFormat.Jpeg, new ImageSaveOptions { Quality = 85 }))
                await onPage(encoded.ToArray());
        }
    }

    public void Dispose() => _context.Dispose();

    private static IEnumerable<Driver> Drivers()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return Driver.Wia;
            yield return Driver.Twain;
            yield return Driver.Escl;
            yield break;
        }
        if (OperatingSystem.IsLinux())
        {
            yield return Driver.Sane;
            yield return Driver.Escl;
            yield break;
        }
        yield return Driver.Escl;
    }

    private static PaperSource Paper(string value) => value.ToLowerInvariant() switch
    {
        "flatbed" => PaperSource.Flatbed,
        "feeder" => PaperSource.Feeder,
        "duplex" => PaperSource.Duplex,
        "auto" or "" => PaperSource.Auto,
        _ => throw new ArgumentException("Origem do papel inválida."),
    };

    private static BitDepth Depth(string value) => value.ToLowerInvariant() switch
    {
        "bw" or "blackandwhite" => BitDepth.BlackAndWhite,
        "gray" or "grayscale" => BitDepth.Grayscale,
        "color" or "" => BitDepth.Color,
        _ => throw new ArgumentException("Tipo de pixel inválido."),
    };
}

public sealed class FakeScanner : IScanner
{
    private readonly byte[] _page = LoadPage();

    public Task<ScannerList> ListAsync(CancellationToken ct) =>
        Task.FromResult(new ScannerList(
            [new ScannerDevice("fake", "Emulador de teste", "twain")],
            ["Modo de teste, sem scanner de verdade."]));

    public async Task ScanAsync(ScanCommand command, Func<byte[], Task> onPage, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (command.DeviceId != "fake")
            throw new InvalidOperationException("Scanner não encontrado. Atualize a lista.");
        await onPage(_page);
    }

    private static byte[] LoadPage()
    {
        var name = typeof(FakeScanner).Assembly.GetManifestResourceNames().First(n => n.EndsWith("fake-page.jpg", StringComparison.Ordinal));
        using var stream = typeof(FakeScanner).Assembly.GetManifestResourceStream(name)!;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
}
