using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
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
    internal sealed class DownloadManager
    {
        private readonly Control _ui;
        private readonly Queue<DownloadJob> _queue =
            new Queue<DownloadJob>();
        private readonly HttpClient _http;
        private bool _running;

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
            _queue.Enqueue(job);
            if (!_running)
            {
                _running = true;
                var ignored = RunAsync();
            }
        }

        private async Task RunAsync()
        {
            while (_queue.Count > 0)
            {
                var job = _queue.Dequeue();
                await ProcessAsync(job);
            }
            _running = false;
            RaiseDrained();
        }

        private async Task ProcessAsync(
            DownloadJob job)
        {
            Raise(JobStarted, job);
            try
            {
                string target = job.TargetPath;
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
                string dir =
                    Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                using (var resp = await _http.GetAsync(
                    job.Url,
                    HttpCompletionOption
                        .ResponseHeadersRead))
                {
                    resp.EnsureSuccessStatusCode();
                    job.TotalBytes =
                        resp.Content.Headers
                            .ContentLength ?? -1;
                    using (var src = await resp.Content
                        .ReadAsStreamAsync())
                    using (var dst = new FileStream(
                        target, FileMode.Create,
                        FileAccess.Write,
                        FileShare.None, 65536, true))
                    {
                        var buf = new byte[65536];
                        int n;
                        long lastReport = 0;
                        while ((n = await src.ReadAsync(
                            buf, 0, buf.Length)) > 0)
                        {
                            await dst.WriteAsync(
                                buf, 0, n);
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
                dlg.FileName = suggested;
                dlg.Filter = Loc.T("すべてのファイル|*.*");
                return dlg.ShowDialog(_ui) ==
                    DialogResult.OK
                    ? dlg.FileName
                    : null;
            }
        }

        private void Raise(
            Action<DownloadJob> handler,
            DownloadJob job)
        {
            if (handler == null) return;
            if (_ui.InvokeRequired)
            {
                _ui.BeginInvoke(new Action(
                    () => handler(job)));
            }
            else
            {
                handler(job);
            }
        }

        private void RaiseDrained()
        {
            var handler = QueueDrained;
            if (handler == null) return;
            if (_ui.InvokeRequired)
            {
                _ui.BeginInvoke(new Action(
                    () => handler()));
            }
            else
            {
                handler();
            }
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
