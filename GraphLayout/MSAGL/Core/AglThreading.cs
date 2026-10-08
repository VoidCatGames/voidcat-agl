using System;

namespace VoidCat.Agl.Core {
    /// <summary>
    /// VoidCat fork: worker threads the engine may use. Every parallel path gives the same result as the
    /// sequential one — the work is split so that no result depends on which thread did it or in what order
    /// (see each use). 1 (the default) runs the upstream sequential code.
    /// </summary>
    public static class AglThreading {
        private static int rectilinearPathSearchThreads = 1;

        /// <summary>The largest thread count the rectilinear path search accepts.</summary>
        public const int MaxRectilinearPathSearchThreads = 16;

        /// <summary>
        /// Threads for the rectilinear router's shortest-path search: a path's source/target vertex pairs are
        /// searched in parallel (MsmtRectilinearPath). 1 = sequential, as upstream. Clamped to 1..16.
        /// </summary>
        public static int RectilinearPathSearchThreads {
            get { return rectilinearPathSearchThreads; }
            set { rectilinearPathSearchThreads = Math.Max(1, Math.Min(MaxRectilinearPathSearchThreads, value)); }
        }

        private static int coneSpannerThreads = 1;

        /// <summary>
        /// Threads for the spline router's visibility graph: the cone spanner's sweep directions over the top-level
        /// obstacles run in parallel, each recording its edges, which are then added in direction order — the
        /// sequence of additions the sequential loop makes (ConeSpanner). 1 = sequential, as upstream. Clamped to 1..16.
        /// </summary>
        public static int ConeSpannerThreads {
            get { return coneSpannerThreads; }
            set { coneSpannerThreads = Math.Max(1, Math.Min(MaxRectilinearPathSearchThreads, value)); }
        }

        /// <summary>
        /// Runs body(0..count-1) on up to <paramref name="threads"/> threads, the calling thread included, each index
        /// once, taken in order. Returns when all are done; rethrows the exception of the lowest failing index.
        /// The caller makes the bodies independent and combines their results in index order.
        /// </summary>
        internal static void ForEachIndex(int count, int threads, Action<int> body) {
            threads = Math.Min(threads, count);
            if (threads <= 1) {
                for (var i = 0; i < count; i++) body(i);
                return;
            }
            var next = -1;
            var errors = new Exception[count];
            Action work = () => {
                while (true) {
                    var i = System.Threading.Interlocked.Increment(ref next);
                    if (i >= count) return;
                    try { body(i); } catch (Exception e) { errors[i] = e; }
                }
            };
            var tasks = new System.Threading.Tasks.Task[threads - 1];
            for (var t = 0; t < tasks.Length; t++) {
                tasks[t] = System.Threading.Tasks.Task.Factory.StartNew(work, System.Threading.CancellationToken.None,
                    System.Threading.Tasks.TaskCreationOptions.DenyChildAttach, System.Threading.Tasks.TaskScheduler.Default);
            }
            work();
            System.Threading.Tasks.Task.WaitAll(tasks);
            foreach (var e in errors) {
                if (e != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
            }
        }
    }
}
