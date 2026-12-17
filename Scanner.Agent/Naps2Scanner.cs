using System.Collections.Concurrent;
using System.Threading.Channels;
using NAPS2.Images;
using NAPS2.Images.Skia;
using NAPS2.Scan;

namespace Scanner;

// Roda na sessão de quem está logado. Um serviço do Windows (sessão 0) não enxerga o TWAIN.
public sealed class Naps2Scanner : IScanner, IDisposable
{
    // Buffer + encode fora do loop do TWAIN: o feeder não espera o JPEG (fluxo tipo Dynamic Web TWAIN).
    private const int PipelineBuffer = 6;
    private static readonly ImageSaveOptions JpegOptions = new() { Quality = 85 };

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

        using (NativeUiFocus.Attach(options))
            await ScanPipelinedAsync(options, onPage, ct).ConfigureAwait(false);
    }

    private async Task ScanPipelinedAsync(ScanOptions options, Func<byte[], Task> onPage, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = linked.Token;

        var channel = Channel.CreateBounded<(int Index, ProcessedImage Image)>(new BoundedChannelOptions(PipelineBuffer)
        {
            SingleWriter = true,
            SingleReader = false,
            FullMode = BoundedChannelFullMode.Wait,
        });

        var workers = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        var ready = new ConcurrentDictionary<int, byte[]>();
        var nextEmit = 0;
        var emitLock = new SemaphoreSlim(1, 1);
        var encodeErrors = new ConcurrentQueue<Exception>();

        async Task FlushReadyAsync()
        {
            await emitLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                while (ready.TryRemove(nextEmit, out var jpeg))
                {
                    nextEmit++;
                    await onPage(jpeg).ConfigureAwait(false);
                }
            }
            finally
            {
                emitLock.Release();
            }
        }

        async Task EncodeWorkerAsync()
        {
            try
            {
                await foreach (var (index, image) in channel.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
                {
                    try
                    {
                        using (image)
                        {
                            token.ThrowIfCancellationRequested();
                            using var encoded = image.SaveToMemoryStream(ImageFileFormat.Jpeg, JpegOptions);
                            ready[index] = encoded.ToArray();
                        }

                        await FlushReadyAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        encodeErrors.Enqueue(ex);
                        linked.Cancel();
                        throw;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // cancelamento do job / falha de encode
            }
        }

        var encodeTasks = Enumerable.Range(0, workers).Select(_ => Task.Run(EncodeWorkerAsync, CancellationToken.None)).ToArray();

        Exception? scanError = null;
        try
        {
            var index = 0;
            await foreach (var image in _controller.Scan(options, token).ConfigureAwait(false))
            {
                if (token.IsCancellationRequested)
                {
                    image.Dispose();
                    break;
                }

                try
                {
                    await channel.Writer.WriteAsync((index++, image), token).ConfigureAwait(false);
                }
                catch
                {
                    image.Dispose();
                    throw;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            scanError = new OperationCanceledException(ct);
        }
        catch (OperationCanceledException) when (!encodeErrors.IsEmpty)
        {
            // falha de encode cancelou o scan
        }
        catch (Exception ex)
        {
            scanError = ex;
            linked.Cancel();
        }
        finally
        {
            channel.Writer.TryComplete();
            try { await Task.WhenAll(encodeTasks).ConfigureAwait(false); }
            catch { /* agregado abaixo */ }

            while (channel.Reader.TryRead(out var leftover))
                leftover.Image.Dispose();
        }

        if (encodeErrors.TryPeek(out var encodeError))
            throw encodeError;
        if (scanError is not null)
            throw scanError;

        ct.ThrowIfCancellationRequested();
        await FlushReadyAsync().ConfigureAwait(false);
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
