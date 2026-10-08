using VoidCat.Agl.Core.Geometry;
using VoidCat.Agl.Routing.Visibility;

namespace VoidCat.Agl.Routing.Rectilinear {
    /// <summary>
    /// This vertex class is used in rectilinear shortest paths
    /// </summary>
    public class VisibilityVertexRectilinear:VisibilityVertex {
        public VisibilityVertexRectilinear(Point point) : base(point) {}

        // VoidCat fork: the entries array is kept when a search ends (marked not live) and cleared when the next
        // search enters the vertex, instead of a new array per vertex per search. Reads see null when not live,
        // exactly as when upstream dropped the array.
        private VertexEntry[] vertexEntries;
        private bool vertexEntriesLive;

        public VertexEntry[] VertexEntries {
            get { return this.vertexEntriesLive ? this.vertexEntries : null; }
            set { this.vertexEntries = value; this.vertexEntriesLive = value != null; }
        }

        public void SetVertexEntry(VertexEntry entry) {
            if (this.vertexEntries == null) {
                this.vertexEntries = new VertexEntry[4];
            } else if (!this.vertexEntriesLive) {
                System.Array.Clear(this.vertexEntries, 0, 4);
            }
            this.vertexEntriesLive = true;
            this.vertexEntries[CompassVector.ToIndex(entry.Direction)] = entry;
        }

        public void RemoveVertexEntries() {
            this.vertexEntriesLive = false;
        }

        // VoidCat fork: per-worker vertex entries, so several path searches can run on one visibility graph at
        // once (MsmtRectilinearPath runs a stage's vertex pairs in parallel). Slot s is read and written only by the
        // search running in slot s; the slot array itself is created once, lock-free.
        // Kept and marked not live per slot, like the upstream entries above.
        internal const int MaxSearchSlots = 16;
        private sealed class Slots {
            internal readonly VertexEntry[][] Entries = new VertexEntry[MaxSearchSlots][];
            internal readonly bool[] Live = new bool[MaxSearchSlots];
        }
        private Slots slots;

        internal VertexEntry[] SlotEntries(int slot) {
            var s = this.slots;
            return s != null && s.Live[slot] ? s.Entries[slot] : null;
        }

        internal void SetSlotEntry(int slot, VertexEntry entry) {
            var s = this.slots;
            if (s == null) {
                System.Threading.Interlocked.CompareExchange(ref this.slots, new Slots(), null);
                s = this.slots;
            }
            var entries = s.Entries[slot];
            if (entries == null) {
                entries = s.Entries[slot] = new VertexEntry[4];
            } else if (!s.Live[slot]) {
                System.Array.Clear(entries, 0, 4);
            }
            s.Live[slot] = true;
            entries[CompassVector.ToIndex(entry.Direction)] = entry;
        }

        internal void RemoveSlotEntries(int slot) {
            var s = this.slots;
            if (s != null) s.Live[slot] = false;
        }

    }
}   
