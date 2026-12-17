namespace Scanner;

public sealed record ScannerDevice(string Id, string Name, string Driver);

public sealed record ScannerList(IReadOnlyList<ScannerDevice> Scanners, IReadOnlyList<string> Warnings);

public sealed record ScanCommand(
    string DeviceId,
    string Driver,
    int Dpi,
    string PaperSource,
    bool NativeUi,
    string BitDepth,
    bool ExcludeBlankPages);

public sealed record JobView(string Id, string Status, string? Error, int PageCount);

public interface IScanner
{
    Task<ScannerList> ListAsync(CancellationToken ct);
    Task ScanAsync(ScanCommand command, Func<byte[], Task> onPage, CancellationToken ct);
}

public sealed class ScanStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Job> _jobs = new();
    private readonly SemaphoreSlim _one = new(1, 1);
    private long _seq;

    public bool TryBegin(out JobView job)
    {
        if (!_one.Wait(0))
        {
            job = null!;
            return false;
        }

        var created = new Job(Guid.NewGuid().ToString("N"), Interlocked.Increment(ref _seq));
        lock (_gate)
        {
            _jobs[created.Id] = created;
            while (_jobs.Count > 8)
            {
                var old = _jobs.Values.Where(j => j.Status != "running").MinBy(j => j.Seq);
                if (old is null) break;
                _jobs.Remove(old.Id);
                old.Cancel.Dispose();
            }
            job = created.View();
        }
        return true;
    }

    public void Release() => _one.Release();

    public void AddPage(string id, byte[] jpeg)
    {
        lock (_gate)
            if (_jobs.TryGetValue(id, out var job) && job.Status == "running")
                job.Pages.Add(jpeg);
    }

    public JobView? Get(string id)
    {
        lock (_gate)
            return _jobs.TryGetValue(id, out var job) ? job.View() : null;
    }

    public byte[]? Page(string id, int number)
    {
        lock (_gate)
        {
            if (!_jobs.TryGetValue(id, out var job) || number < 1 || number > job.Pages.Count)
                return null;
            return job.Pages[number - 1];
        }
    }

    public byte[]? Pdf(string id, IReadOnlyList<int>? order = null)
    {
        byte[][] pages;
        lock (_gate)
        {
            if (!_jobs.TryGetValue(id, out var job) || job.Pages.Count == 0)
                return null;
            if (order is null || order.Count == 0)
            {
                pages = job.Pages.ToArray();
            }
            else
            {
                pages = new byte[order.Count][];
                for (var i = 0; i < order.Count; i++)
                {
                    var n = order[i];
                    if (n < 1 || n > job.Pages.Count) return null;
                    pages[i] = job.Pages[n - 1];
                }
            }
        }
        return JpegPdf.Build(pages);
    }

    public byte[]? PdfPage(string id, int number)
    {
        lock (_gate)
        {
            if (!_jobs.TryGetValue(id, out var job) || number < 1 || number > job.Pages.Count)
                return null;
            return JpegPdf.Build([job.Pages[number - 1]]);
        }
    }

    public void Complete(string id)
    {
        lock (_gate)
            if (_jobs.TryGetValue(id, out var job) && job.Status == "running")
                job.Status = "completed";
    }

    public void Fail(string id, string error)
    {
        lock (_gate)
            if (_jobs.TryGetValue(id, out var job) && job.Status == "running")
            {
                job.Status = "failed";
                job.Error = error;
            }
    }

    public CancellationToken Token(string id)
    {
        lock (_gate)
            return _jobs.TryGetValue(id, out var job) ? job.Cancel.Token : CancellationToken.None;
    }

    public void Cancel(string id)
    {
        CancellationTokenSource? cancel;
        lock (_gate)
        {
            if (!_jobs.TryGetValue(id, out var job)) return;
            cancel = job.Cancel;
        }
        try { cancel.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private sealed class Job(string id, long seq)
    {
        public string Id { get; } = id;
        public long Seq { get; } = seq;
        public string Status { get; set; } = "running";
        public string? Error { get; set; }
        public List<byte[]> Pages { get; } = [];
        public CancellationTokenSource Cancel { get; } = new();
        public JobView View() => new(Id, Status, Error, Pages.Count);
    }
}
