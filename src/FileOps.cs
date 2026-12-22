// Hallow Files - real file operations through the Windows shell's IFileOperation: the same copy engine as Explorer, so
// the Recycle Bin, "Replace or skip" conflict dialogs, Windows' progress dialog, elevation prompts ("You'll need to provide
// administrator permission") and Explorer's own undo record (FOFX_ADDUNDORECORD - Ctrl+Z in Explorer) all come from Windows.
// Hallow adds a progress panel (from IFileOperationProgressSink) and its own undo for what it can safely reverse:
// renames, moves, new folders and copies (copies / new folders go back to the Recycle Bin, never deleted outright).
// Delete = Recycle Bin. Shift+Delete = permanent, and then Windows asks first.
// SAFETY: in test mode (HALLOW_FILES_TESTDIR) every source and destination must be inside the test folder, or nothing runs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace HallowFiles
{
    public enum OpKind { Copy, Move, Recycle, DeletePermanently, Rename, NewFolder }

    public class OpRequest
    {
        public OpKind Kind;
        public List<string> Sources = new List<string>();
        public string DestFolder;                 // copy / move / new folder
        public List<string> NewNames;             // rename (one per source) / new folder (one name)
        public IntPtr Owner;                      // the window Windows' dialogs belong to
        public bool NoUi;                         // tests: FOF_NO_UI (no dialogs at all)
        public bool Replace;                      // 1.3: the user already chose "Replace" for clashes (Hallow asked) - Windows doesn't ask again
        public string Title;                      // "Copying 3 items to Downloads"
        public bool Undoable = true;              // false for an undo itself
        public override string ToString() { return Kind + " " + Sources.Count + (DestFolder != null ? " -> dest" : ""); }
    }

    public class OpResult
    {
        public int Hr; public bool Aborted, Cancelled; public string Error;
        public readonly List<KeyValuePair<string, string>> Done = new List<KeyValuePair<string, string>>();   // source -> new path
        public int Failed;
        public bool Ok { get { return Hr == 0 && !Aborted && Failed == 0 && Error == null; } }
    }

    public interface IFileOpEngine { OpResult Run(OpRequest r, Operation progress); }

    // progress for the Hallow panel (written from the operation's thread, read by the UI)
    public class Operation
    {
        public string Title; public OpKind Kind; public int ItemsTotal;
        public volatile int ItemsDone; public volatile uint Total, Done;
        public volatile bool CancelRequested, Finished; public OpResult Result; public DateTime Started = DateTime.Now;
        public double Fraction { get { return Total == 0 ? (Finished ? 1 : 0) : Math.Min(1.0, (double)Done / Total); } }
        public string CurrentName;   // shown in the panel only (never in status.json)
    }

    public class ShellFileOps : IFileOpEngine
    {
        public const uint FOF_RENAMEONCOLLISION = 0x8, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOCONFIRMMKDIR = 0x200, FOF_NO_UI = 0x614,
            FOFX_SHOWELEVATIONPROMPT = 0x40000, FOFX_RECYCLEONDELETE = 0x80000, FOFX_ADDUNDORECORD = 0x20000000;

        public static uint Flags(OpRequest r)
        {
            if (r.NoUi) return FOF_NO_UI | (r.Kind == OpKind.Copy && SameFolder(r) ? FOF_RENAMEONCOLLISION : 0);
            uint undo = FOF_ALLOWUNDO | FOFX_ADDUNDORECORD | FOFX_SHOWELEVATIONPROMPT;
            switch (r.Kind)
            {
                case OpKind.Copy: return undo | FOF_NOCONFIRMMKDIR | (SameFolder(r) ? FOF_RENAMEONCOLLISION : 0) | (r.Replace ? FOF_NOCONFIRMATION : 0);
                case OpKind.Move: return undo | FOF_NOCONFIRMMKDIR;
                case OpKind.Recycle: return undo | FOFX_RECYCLEONDELETE;
                case OpKind.DeletePermanently: return FOFX_SHOWELEVATIONPROMPT;   // no ALLOWUNDO: Windows asks "permanently delete?"
                default: return undo;
            }
        }
        static bool SameFolder(OpRequest r) { return r.DestFolder != null && r.Sources.All(s => string.Equals(Path.GetDirectoryName(s), r.DestFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetDirectoryName(s), r.DestFolder, StringComparison.OrdinalIgnoreCase)); }

        // test mode: nothing outside the test folder, ever
        public static string SafetyCheck(OpRequest r)
        {
            if (!Paths.TestMode) return null;
            foreach (var s in r.Sources) if (!Paths.InTestDir(s)) return "Test mode: refused a path outside the test folder.";
            if (r.DestFolder != null && !Paths.InTestDir(r.DestFolder)) return "Test mode: refused a destination outside the test folder.";
            if (r.Kind == OpKind.Recycle) return "Test mode: the Recycle Bin is never used by tests.";
            return null;
        }

        // must run on an STA thread (Operations.Start does that)
        public OpResult Run(OpRequest r, Operation progress)
        {
            var res = new OpResult();
            var bad = SafetyCheck(r); if (bad != null) { res.Error = bad; res.Hr = -1; return res; }
            IFileOperation op = null; var sink = new Sink(progress, res, r); uint cookie = 0;
            var held = new List<object>();
            try
            {
                op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(Shell.CLSID_FileOperation));
                op.SetOperationFlags(Flags(r));
                if (r.Owner != IntPtr.Zero) op.SetOwnerWindow(r.Owner);
                cookie = op.Advise(sink);
                IShellItem dest = null;
                if (r.DestFolder != null) { dest = Shell.Item(r.DestFolder); if (dest == null) { res.Error = "The destination folder isn't there any more."; return res; } held.Add(dest); }
                if (r.Kind == OpKind.NewFolder)
                    op.NewItem(dest, Native.AttrDirectory, r.NewNames[0], null, null);
                else
                    for (int i = 0; i < r.Sources.Count; i++)
                    {
                        var it = Shell.Item(r.Sources[i]); if (it == null) { res.Failed++; continue; }
                        held.Add(it);
                        switch (r.Kind)
                        {
                            case OpKind.Copy: op.CopyItem(it, dest, null, null); break;
                            case OpKind.Move: op.MoveItem(it, dest, null, null); break;
                            case OpKind.Recycle: case OpKind.DeletePermanently: op.DeleteItem(it, null); break;
                            case OpKind.Rename: op.RenameItem(it, r.NewNames[i], null); break;
                        }
                    }
                res.Hr = op.PerformOperations();
                try { res.Aborted = op.GetAnyOperationsAborted(); } catch { }
                if (progress != null && progress.CancelRequested) res.Cancelled = true;
            }
            catch (Exception e) { res.Error = e.Message; if (res.Hr == 0) res.Hr = Marshal.GetHRForException(e); }
            finally
            {
                if (op != null) { try { if (cookie != 0) op.Unadvise(cookie); } catch { } Shell.Release(op); }
                foreach (var h in held) Shell.Release(h);
            }
            return res;
        }

        [ComVisible(true)]
        class Sink : IFileOperationProgressSink
        {
            readonly Operation p; readonly OpResult res; readonly HashSet<string> tops; readonly bool newItem;
            const int Cancel = unchecked((int)0x800704C7);   // HRESULT_FROM_WIN32(ERROR_CANCELLED)
            public Sink(Operation p, OpResult res, OpRequest r)
            {
                this.p = p; this.res = res; newItem = r.Kind == OpKind.NewFolder;
                tops = new HashSet<string>(r.Sources.Select(s => s.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            }
            int Go() { return p != null && p.CancelRequested ? Cancel : 0; }
            void Pre(IShellItem it) { if (p != null) try { var s = Shell.PathOf(it); p.CurrentName = s == null ? null : Path.GetFileName(s); } catch { } }
            // only the items that were asked for count (the copy engine also reports every file inside a copied folder)
            void Post(IShellItem it, int hr, IShellItem created)
            {
                var src = Shell.PathOf(it);
                if (!newItem && (src == null || !tops.Contains(src.TrimEnd('\\')))) return;
                if (p != null) p.ItemsDone++;
                if (hr < 0) { if (hr != Cancel && hr != unchecked((int)0x80270000)) res.Failed++; return; }
                if (hr == 0x00270001 || hr == 0x00270002) return;   // COPYENGINE_S_USER_IGNORED / skipped: nothing new
                var dst = Shell.PathOf(created);
                lock (res.Done) res.Done.Add(new KeyValuePair<string, string>(src, dst));
            }
            public int StartOperations() { return 0; }
            public int FinishOperations(int hr) { return 0; }
            public int PreRenameItem(uint f, IShellItem it, string n) { Pre(it); return Go(); }
            public int PostRenameItem(uint f, IShellItem it, string n, int hr, IShellItem c) { Post(it, hr, c); return Go(); }
            public int PreMoveItem(uint f, IShellItem it, IShellItem d, string n) { Pre(it); return Go(); }
            public int PostMoveItem(uint f, IShellItem it, IShellItem d, string n, int hr, IShellItem c) { Post(it, hr, c); return Go(); }
            public int PreCopyItem(uint f, IShellItem it, IShellItem d, string n) { Pre(it); return Go(); }
            public int PostCopyItem(uint f, IShellItem it, IShellItem d, string n, int hr, IShellItem c) { Post(it, hr, c); return Go(); }
            public int PreDeleteItem(uint f, IShellItem it) { Pre(it); return Go(); }
            public int PostDeleteItem(uint f, IShellItem it, int hr, IShellItem c) { Post(it, hr, c); return Go(); }
            public int PreNewItem(uint f, IShellItem d, string n) { return Go(); }
            public int PostNewItem(uint f, IShellItem d, string n, string t, uint a, int hr, IShellItem c) { Post(d, hr, c); return Go(); }
            public int UpdateProgress(uint total, uint done) { if (p != null) { p.Total = total; p.Done = done; } return Go(); }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }
    }

    // test double: records requests, does nothing on disk
    public class FakeFileOps : IFileOpEngine
    {
        public readonly List<OpRequest> Requests = new List<OpRequest>();
        public OpResult Run(OpRequest r, Operation progress)
        {
            lock (Requests) Requests.Add(r);
            var res = new OpResult();
            for (int i = 0; i < r.Sources.Count; i++) res.Done.Add(new KeyValuePair<string, string>(r.Sources[i], r.Kind == OpKind.Rename ? Path.Combine(Path.GetDirectoryName(r.Sources[i]), r.NewNames[i]) : r.DestFolder != null ? Path.Combine(r.DestFolder, Path.GetFileName(r.Sources[i])) : null));
            if (progress != null) { progress.ItemsDone = r.Sources.Count; progress.Total = 1; progress.Done = 1; }
            return res;
        }
    }

    public class UndoStep
    {
        public string Label;          // "Undo rename of 12 items"
        public OpRequest Reverse;     // run through the same engine
        public List<OpRequest> ReverseSteps;   // multi-step (two-phase renames)
        public Action<Action<OpResult>> Run;   // 1.11: an undo that isn't one engine request (a changed zip: the old one back from the Recycle Bin)
    }

    // runs operations one by one on STA threads, keeps them for the progress panel, builds undo steps
    public class Operations
    {
        public IFileOpEngine Engine;
        readonly Dispatcher ui;
        public readonly List<Operation> Running = new List<Operation>();
        public readonly List<Operation> Recent = new List<Operation>();
        public readonly Stack<UndoStep> Undo = new Stack<UndoStep>();
        public int Completed, ItemsDoneTotal;
        public event Action Changed;
        public event Action<OpKind, List<KeyValuePair<string, string>>> Finished;   // 1.2: on the UI thread, every source -> new path (tags follow renames / moves)
        public Operations(IFileOpEngine engine, Dispatcher dispatcher) { Engine = engine; ui = dispatcher; }

        public Operation Start(OpRequest r, Action<OpResult> done) { return Start(new List<OpRequest> { r }, done); }
        // several requests in a row on one thread (a two-phase rename); the result is the last one's, with every Done merged
        public Operation Start(List<OpRequest> steps, Action<OpResult> done)
        {
            var first = steps[0];
            if (Paths.TestMode) foreach (var s in steps) s.NoUi = true;   // developer tests: never a Windows dialog
            var op = new Operation { Title = first.Title ?? DefaultTitle(first), Kind = first.Kind, ItemsTotal = first.Sources.Count == 0 ? 1 : first.Sources.Count };
            lock (Running) Running.Add(op);
            Fire();
            var t = new Thread(() =>
            {
                OpResult last = null; var all = new List<KeyValuePair<string, string>>();
                foreach (var s in steps)
                {
                    try { last = Engine.Run(s, op); } catch (Exception e) { last = new OpResult { Error = e.Message, Hr = -1 }; }
                    all.AddRange(last.Done);
                    if (!last.Ok || op.CancelRequested) break;
                }
                op.Result = last; op.Finished = true;
                ui.BeginInvoke(new Action(() =>
                {
                    lock (Running) Running.Remove(op);
                    Recent.Insert(0, op); if (Recent.Count > 8) Recent.RemoveAt(Recent.Count - 1);
                    Completed++; ItemsDoneTotal += last.Done.Count;
                    if (first.Undoable) AddUndo(steps, last, all);
                    var fin = Finished; if (fin != null) try { fin(first.Kind, all); } catch { }
                    if (done != null) try { done(last); } catch { }
                    Fire();
                }));
            }) { IsBackground = true, Name = "file operation" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return op;
        }
        public static string DefaultTitle(OpRequest r)
        {
            var what = r.Sources.Count == 1 ? "\"" + Path.GetFileName(r.Sources[0].TrimEnd('\\')) + "\"" : r.Sources.Count + " items";
            var dn = r.DestFolder == null ? null : Path.GetFileName(r.DestFolder.TrimEnd('\\'));
            var to = r.DestFolder == null ? "" : " to " + (string.IsNullOrEmpty(dn) ? r.DestFolder : dn);
            switch (r.Kind)
            {
                case OpKind.Copy: return "Copying " + what + to;
                case OpKind.Move: return "Moving " + what + to;
                case OpKind.Recycle: return "Moving " + what + " to the Recycle Bin";
                case OpKind.DeletePermanently: return "Deleting " + what + " permanently";
                case OpKind.Rename: return "Renaming " + what;
                default: return "New folder";
            }
        }

        void AddUndo(List<OpRequest> steps, OpResult res, List<KeyValuePair<string, string>> done)
        {
            var r = steps[0];
            if (done.Count == 0) return;
            UndoStep u = null;
            switch (r.Kind)
            {
                case OpKind.Rename:
                    {
                        // original path -> final path: rename every final name back (two-phase if names swap)
                        var orig = steps.Count == 1 ? done : Chain(steps, done);
                        var pairs = orig.Where(p => p.Value != null && p.Key != null).ToList();
                        if (pairs.Count == 0) return;
                        u = new UndoStep { Label = "Undo rename" + (pairs.Count > 1 ? " of " + pairs.Count + " items" : ""), ReverseSteps = BulkRename.Steps(pairs.Select(p => new KeyValuePair<string, string>(p.Value, Path.GetFileName(p.Key))).ToList(), r.Owner, r.NoUi) };
                        break;
                    }
                case OpKind.Move:
                    {
                        // each moved item back to the folder it came from (grouped by folder)
                        var groups = done.Where(p => p.Value != null).GroupBy(p => Path.GetDirectoryName(p.Key), StringComparer.OrdinalIgnoreCase).ToList();
                        var list = groups.Select(g => new OpRequest { Kind = OpKind.Move, Sources = g.Select(p => p.Value).ToList(), DestFolder = g.Key, Owner = r.Owner, NoUi = r.NoUi, Undoable = false, Title = "Undoing a move" }).ToList();
                        if (list.Count > 0) u = new UndoStep { Label = "Undo move of " + Fmt.Count(done.Count, "item"), ReverseSteps = list };
                        break;
                    }
                case OpKind.Copy:
                case OpKind.NewFolder:
                    {
                        var made = done.Where(p => p.Value != null).Select(p => p.Value).ToList();
                        if (made.Count > 0 && !r.NoUi) u = new UndoStep { Label = r.Kind == OpKind.Copy ? "Undo copy (the copies go to the Recycle Bin)" : "Undo new folder", Reverse = new OpRequest { Kind = OpKind.Recycle, Sources = made, Owner = r.Owner, Undoable = false, Title = "Undoing" } };
                        break;
                    }
            }
            if (u != null) { Undo.Push(u); while (Undo.Count > 30) { var keep = Undo.Take(30).Reverse().ToList(); Undo.Clear(); foreach (var k in keep) Undo.Push(k); } }
        }
        // two-phase renames: original -> temp -> final becomes original -> final
        static List<KeyValuePair<string, string>> Chain(List<OpRequest> steps, List<KeyValuePair<string, string>> done)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in done) if (d.Key != null && d.Value != null) map[d.Key] = d.Value;
            var r = new List<KeyValuePair<string, string>>();
            foreach (var s in steps[0].Sources)
            {
                string mid, fin; if (!map.TryGetValue(s, out mid)) continue;
                r.Add(new KeyValuePair<string, string>(s, map.TryGetValue(mid, out fin) ? fin : mid));
            }
            return r;
        }
        public string UndoLabel { get { return Undo.Count == 0 ? null : Undo.Peek().Label; } }
        public bool UndoLast(Action<OpResult> done)
        {
            if (Undo.Count == 0) return false;
            var u = Undo.Pop();
            if (u.Run != null) { u.Run(done); return true; }
            Start(u.ReverseSteps ?? new List<OpRequest> { u.Reverse }, done);
            return true;
        }
        void Fire() { var h = Changed; if (h != null) h(); }
        public int RunningCount { get { lock (Running) return Running.Count; } }
    }
}
