using System.Collections.Generic;
using VoidCat.Agl.Core.Geometry;

namespace VoidCat.Agl.Routing.Rectilinear {
    /// <summary>
    /// VoidCat fork: what a rectilinear path search used to allocate per search and per vertex expansion — its
    /// vertex entries (one object per expansion, ~2 million per Rectilinear re-route on a 107-event graph), its
    /// priority queue and its visited list — kept and reused. <see cref="MsmtRectilinearPath"/> keeps one per search
    /// slot and calls <see cref="Reset"/> when it starts an edge: every entry handed out for the previous edge is
    /// dead by then (the path was restored to points), and none is handed out twice within an edge, so a search
    /// sees exactly the entries it would have allocated. Not thread-safe: one search at a time per scratch.
    /// </summary>
    internal sealed class SearchScratch {
        private readonly List<VertexEntry> entries = new List<VertexEntry>();
        private int used;

        internal readonly VertexEntryQueue Queue = new VertexEntryQueue();
        internal readonly List<VisibilityVertexRectilinear> Visited = new List<VisibilityVertexRectilinear>();

        internal VertexEntry NewEntry(VisibilityVertexRectilinear vertex, VertexEntry prevEntry, double length, int numberOfBends, double cost, Direction direction) {
            VertexEntry entry;
            if (this.used < this.entries.Count) {
                entry = this.entries[this.used];
            } else {
                entry = new VertexEntry();
                this.entries.Add(entry);
            }
            this.used++;
            entry.Init(vertex, prevEntry, length, numberOfBends, cost, direction);
            return entry;
        }

        /// <summary>Every entry handed out so far may be handed out again.</summary>
        internal void Reset() {
            this.used = 0;
        }
    }
}
