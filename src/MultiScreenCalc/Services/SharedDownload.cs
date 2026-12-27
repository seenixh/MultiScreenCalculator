using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MultiScreenCalc.Services;

/// <summary>
/// One download of a file at a time. Whoever wants a file that's being downloaded already (a click on Download and
/// install while the calculator is downloading the update by itself, or the other way around) waits for that download
/// and sees its progress. Canceling only stops the one who cancels; the download stops once nobody waits for it.
/// </summary>
internal sealed class SharedDownload
{
    private sealed class Running(string file) : IProgress<double>
    {
        public readonly string File = file;
        public readonly CancellationTokenSource Stop = new();
        public readonly List<IProgress<double>?> Waiting = new(); // (null: one that doesn't want the progress)
        public Task<string> Task = null!;
        private double _last;

        public void Report(double value)
        {
            IProgress<double>?[] all;
            lock (Waiting) { _last = value; all = Waiting.ToArray(); }
            foreach (var p in all) p?.Report(value);
        }

        public void Join(IProgress<double>? progress)
        {
            double last;
            lock (Waiting) { Waiting.Add(progress); last = _last; }
            if (last > 0) progress?.Report(last);
        }

        public void Leave(IProgress<double>? progress)
        {
            bool nobody;
            lock (Waiting) { Waiting.Remove(progress); nobody = Waiting.Count == 0; }
            if (nobody) Stop.Cancel();
        }
    }

    private readonly object _gate = new();
    private Running? _running;

    /// <summary>Joins the download of <paramref name="file"/>, or starts it with <paramref name="download"/> if there isn't one.</summary>
    public async Task<string> Get(string file, Func<IProgress<double>, CancellationToken, Task<string>> download,
                                  IProgress<double>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Running r;
        lock (_gate)
        {
            if (_running is { } now && now.File == file && !now.Task.IsCompleted && !now.Stop.IsCancellationRequested)
            {
                r = now;
                r.Join(progress);
            }
            else
            {
                r = new Running(file);
                r.Join(progress);
                r.Task = download(r, r.Stop.Token);
                r.Task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); // everyone may have left
                _running = r;
            }
        }
        try
        {
            return await r.Task.WaitAsync(ct);
        }
        finally
        {
            lock (_gate) r.Leave(progress); // (not while someone else is joining)
        }
    }
}
