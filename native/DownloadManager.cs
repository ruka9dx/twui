using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Twui
{
    internal sealed class DownloadJob
    {
        public string Url;
        // File name only, used as the save dialog's
        // initial name in "ask" mode.
        public string SuggestedName;
        // Full path in "fixed folder" mode; unused
        // when AskPath is set.
        public string TargetPath;
        public bool AskPath;
        public long TotalBytes = -1;
        public long DoneBytes;
        public bool Done;
        public bool Failed;
        public bool Skipped;
        public string SavedPath;
    }

    // Sequential download queue with progress
    // events. Events are marshalled to the UI
    // thread of the control handed to the
    // constructor. "Ask" jobs pop a SaveFileDialog
    // (on the UI thread) when their turn comes.
    // Enqueue may be called from any thread; a
    // failing job (or a failing event handler, or
    // a vanished UI) must never strand the queue:
    // _running is only ever flipped under _sync,
    // together with the queue check that decides
    // whether a runner is needed.
    internal sealed class DownloadManager
    {
        private readonly Control _ui;
        private readonly Queue<DownloadJob> _queue =
            new Queue<DownloadJob>();
        private readonly object _sync = new object();
        private readonly HttpClient _http;
        private bool _running;

        // A server that stops sending mid-body
        // would otherwise hold the queue forever:
        // each read (and the wait for headers)
        // gets this long, then the job fails and
        // the queue moves on. It is an idle
        // timeout, not a total-size limit, so a
        // slow but progressing download is fine.
        private static readonly TimeSpan StallTimeout =
            TimeSpan.FromSeconds(60);

        public event Action<DownloadJob> JobStarted;
        public event Action<DownloadJob> JobProgress;
        public event Action<DownloadJob> JobFinished;
        public event Action QueueDrained;

        public DownloadManager(Control ui)
        {
            _ui = ui;
            _http = new HttpClient();
            _http.DefaultRequestHeaders.UserAgent
                .ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; " +
                    "Win64; x64) twui");
            _http.DefaultRequestHeaders.Referrer =
                new Uri("https://x.com/");
        }

        public void Enqueue(DownloadJob job)
        {
            if (job == null) return;
            bool start;
            lock (_sync)
            {
                _queue.Enqueue(job);
                start = !_running;
                if (start) _running = true;
            }
            if (start)
            {
                // RunAsync catches everything; the
                // continuation is a last resort so a
                // fault can never go unobserved and
                // leave _running stuck on.
                RunAsync().ContinueWith(
                    t =>
                    {
                        var ignored = t.Exception;
                        lock (_sync)
                        {
                            _running = false;
                        }
                    },
                    TaskContinuationOptions
                        .OnlyOnFaulted |
                    TaskContinuationOptions
                        .ExecuteSynchronously);
            }
        }

        private async Task RunAsync()
        {
            while (true)
            {
                DownloadJob job;
                lock (_sync)
                {
                    if (_queue.Count == 0)
                    {
                        // Atomic with Enqueue's
                        // check: a job added after
                        // this starts a new runner,
                        // one added before is seen
                        // here. No stranded jobs.
                        _running = false;
                        break;
                    }
                    job = _queue.Dequeue();
                }
                try
                {
                    await ProcessAsync(job)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // ProcessAsync already reports
                    // failures itself; this only
                    // guards the queue against an
                    // escape (e.g. from an event
                    // handler) stopping it for good.
                    job.Failed = true;
                }
            }
            RaiseDrained();
        }

        private async Task ProcessAsync(
            DownloadJob job)
        {
            string target = null;
            bool created = false;
            Raise(JobStarted, job);
            try
            {
                Uri uri;
                if (!Uri.TryCreate(job.Url,
                        UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp &&
                     uri.Scheme != Uri.UriSchemeHttps))
                {
                    job.Failed = true;
                    return;
                }
                target = job.TargetPath;
                if (job.AskPath)
                {
                    target = (string)_ui.Invoke(
                        new Func<string>(() =>
                            PickSavePath(
                                job.SuggestedName)));
                    if (target == null)
                    {
                        job.Skipped = true;
                        return;
                    }
                }
                if (string.IsNullOrEmpty(target))
                {
                    job.Failed = true;
                    return;
                }
                string dir =
                    Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                using (var headerTimeout =
                    new CancellationTokenSource(
                        StallTimeout))
                using (var resp = await _http.GetAsync(
                    uri,
                    HttpCompletionOption
                        .ResponseHeadersRead,
                    headerTimeout.Token)
                    .ConfigureAwait(false))
                {
                    // Headers are in; the body is
                    // governed by the per-read stall
                    // timeout below, not this one.
                    headerTimeout.CancelAfter(
                        Timeout.Infinite);
                    resp.EnsureSuccessStatusCode();
                    job.TotalBytes =
                        resp.Content.Headers
                            .ContentLength ?? -1;
                    using (var src = await resp.Content
                        .ReadAsStreamAsync()
                        .ConfigureAwait(false))
                    using (var dst = new FileStream(
                        target, FileMode.Create,
                        FileAccess.Write,
                        FileShare.None, 65536, true))
                    {
                        created = true;
                        var buf = new byte[65536];
                        int n;
                        long lastReport = 0;
                        while (true)
                        {
                            using (var readTimeout =
                                new CancellationTokenSource(
                                    StallTimeout))
                            {
                                n = await src.ReadAsync(
                                    buf, 0, buf.Length,
                                    readTimeout.Token)
                                    .ConfigureAwait(false);
                            }
                            if (n <= 0) break;
                            await dst.WriteAsync(
                                buf, 0, n)
                                .ConfigureAwait(false);
                            job.DoneBytes += n;
                            if (job.DoneBytes -
                                lastReport > 131072)
                            {
                                lastReport =
                                    job.DoneBytes;
                                Raise(JobProgress, job);
                            }
                        }
                    }
                }
                job.SavedPath = target;
                job.Done = true;
            }
            catch
            {
                job.Failed = true;
                if (created && target != null)
                {
                    // Do not leave a truncated file
                    // behind looking like a finished
                    // download.
                    try { File.Delete(target); }
                    catch { /* best-effort */ }
                }
            }
            finally
            {
                Raise(JobFinished, job);
            }
        }

        private string PickSavePath(string suggested)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = Loc.T("保存先を選択");
                // File name only: a suggested name
                // carrying separators or invalid
                // characters makes the dialog throw
                // or open in a surprising folder.
                string name = Path.GetFileName(
                    suggested ?? "");
                dlg.FileName = name.Length > 0
                    ? name : "download";
                dlg.Filter = Loc.T("すべてのファイル|*.*");
                return dlg.ShowDialog(_ui) ==
                    DialogResult.OK
                    ? dlg.FileName
                    : null;
            }
        }

        // Event handlers run on the UI thread;
        // a handler that throws, or a UI that has
        // already gone away, must not take the
        // queue down with it.
        private void Raise(
            Action<DownloadJob> handler,
            DownloadJob job)
        {
            if (handler == null) return;
            try
            {
                if (_ui == null || _ui.IsDisposed)
                {
                    return;
                }
                if (_ui.InvokeRequired)
                {
                    if (!_ui.IsHandleCreated) return;
                    _ui.BeginInvoke(new Action(
                        () =>
                        {
                            try { handler(job); }
                            catch { /* listener's bug */ }
                        }));
                }
                else
                {
                    handler(job);
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void RaiseDrained()
        {
            var handler = QueueDrained;
            if (handler == null) return;
            try
            {
                if (_ui == null || _ui.IsDisposed)
                {
                    return;
                }
                if (_ui.InvokeRequired)
                {
                    if (!_ui.IsHandleCreated) return;
                    _ui.BeginInvoke(new Action(
                        () =>
                        {
                            try { handler(); }
                            catch { /* listener's bug */ }
                        }));
                }
                else
                {
                    handler();
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        public static string UniquePath(
            string dir, string fileName)
        {
            string path = Path.Combine(dir, fileName);
            if (!File.Exists(path)) return path;
            string name =
                Path.GetFileNameWithoutExtension(
                    fileName);
            string ext = Path.GetExtension(fileName);
            for (int i = 2; ; i++)
            {
                path = Path.Combine(
                    dir, name + " (" + i + ")" + ext);
                if (!File.Exists(path)) return path;
            }
        }
    }
}
