// Hallow Files - folder sizes. On demand for one folder (right-click > Calculate folder size), or for every folder in the list
// (the optional Size column / "What's using space here"), one folder at a time on a background thread at Windows' background
// priority, cancelled the moment you leave the folder. Sizes are the files' real lengths (what Explorer's Properties calls "Size",
// not "Size on disk"); junctions and symbolic links are counted as nothing and never followed, so nothing is counted twice.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace HallowFiles
{
    public class SizeResult { public long Bytes; public int Files, Folders, Unreadable; public bool Cancelled; }

    public static class FolderSizer
    {
        // walks folder; progress(bytesSoFar) about 4 times a second
        public static SizeResult Compute(string folder, CancellationToken stop, Action<long> progress)
        {
            var r = new SizeResult(); var stack = new Stack<string>(); stack.Push(folder); var last = DateTime.UtcNow;
            while (stack.Count > 0)
            {
                if (stop.IsCancellationRequested) { r.Cancelled = true; return r; }
                var dir = stack.Pop();
                var err = DirLister.List(dir, stop, list =>
                {
                    foreach (var e in list)
                    {
                        if (e.IsDir) { if ((e.Attr & Native.AttrReparse) == 0) { r.Folders++; stack.Push(e.FullPath); } }
                        else { r.Files++; r.Bytes += e.Size; }
                    }
                }, 8192, 1000);
                if (err != null) r.Unreadable++;
                if (progress != null && (DateTime.UtcNow - last).TotalMilliseconds > 250) { last = DateTime.UtcNow; progress(r.Bytes); }
            }
            if (stop.IsCancellationRequested) r.Cancelled = true;
            return r;
        }
    }

    // the Size column: every folder of a model, in turn, cancellable
    public class SizeColumnJob
    {
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        public bool Running { get; private set; }
        public int Done, Total;
        public event Action Finished;
        public void Cancel() { cts.Cancel(); }
        public bool IsCancelled { get { return cts.IsCancellationRequested; } }
        public void Start(FolderModel m, Dispatcher ui)
        {
            var dirs = m.All.Where(e => e.IsDir && e.FolderSize < 0).ToList(); Total = dirs.Count; Running = true;
            foreach (var d in dirs) d.SizeKnown(-2);
            var stop = cts.Token;
            var t = new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
                foreach (var d in dirs)
                {
                    if (stop.IsCancellationRequested) break;
                    var dd = d;
                    var r = (d.Attr & Native.AttrReparse) != 0 ? new SizeResult() : FolderSizer.Compute(d.FullPath, stop, null);
                    if (r.Cancelled) break;
                    ui.BeginInvoke(new Action(() => { dd.SizeKnown(r.Bytes); Done++; }), DispatcherPriority.Background);
                }
                ui.BeginInvoke(new Action(() =>
                {
                    Running = false;
                    foreach (var d in dirs) if (d.FolderSize == -2) d.SizeKnown(-1);
                    var h = Finished; if (h != null) h();
                }), DispatcherPriority.Background);
            }) { IsBackground = true, Name = "folder sizes" };
            t.Start();
        }
    }
}
