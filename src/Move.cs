// The Move key: sends a file to a folder you choose, one after the other in the background. Undo brings it back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Threading;

namespace Declutr
{
    class Trip { public Item Item; public string From, To; public Status Before; public bool Failed; }

    class Mover
    {
        readonly Queue<Action> jobs = new Queue<Action>(); readonly Dispatcher ui; readonly Store store; bool going; public Action<int> Busy = n => { };
        public Mover(Dispatcher ui, Store store) { this.ui = ui; this.store = store; }

        void Add(Func<Action> job)
        {
            Busy(1);
            lock (jobs)
            {
                jobs.Enqueue(() => { Action then; try { then = job(); } catch (Exception e) { then = () => { throw new InvalidOperationException(e.Message, e); }; } ui.BeginInvoke(new Action(() => { try { then(); } finally { Busy(-1); } })); });
                if (going) return; going = true;
            }
            var t = new Thread(() => { while (true) { Action a; lock (jobs) { if (jobs.Count == 0) { going = false; return; } a = jobs.Dequeue(); } a(); } }); t.IsBackground = true; t.Start();
        }

        /// <summary>The file counts as gone from here at once. If it can't be moved, it comes back and "failed" says why.</summary>
        public Trip Send(Item i, string folder, Action<Fate> failed)
        {
            var t = new Trip { Item = i, From = i.Path, Before = i.Status }; i.Status = Status.Gone;
            Add(() =>
            {
                string to; Fate f = Recycle.MoveTo(i, folder, out to);
                if (f == Fate.Moved) { t.To = to; if (t.Before != Status.None) store.Set(i, Status.None); store.Set(At(t), Status.Filed); }
                return () => { if (f == Fate.Moved) { i.Status = Status.Gone; return; } t.Failed = true; i.Status = t.Before; if (f == Fate.Missing) i.Missing = true; failed(f); };
            });
            return t;
        }

        public void Back(Trip t, Action<bool> then)
        {
            Add(() =>
            {
                bool ok = t.Failed || t.To != null && Recycle.MoveBack(t.To, t.From);
                if (ok && !t.Failed) { store.Set(At(t), Status.None); if (t.Before != Status.None) store.Set(t.Item, t.Before); }
                return () => { if (ok) t.Item.Status = t.Before; then(ok); };
            });
        }
        static Item At(Trip t) { return new Item { Path = t.To, Size = t.Item.Size, Written = t.Item.Written, Video = t.Item.Video }; }
    }
}
