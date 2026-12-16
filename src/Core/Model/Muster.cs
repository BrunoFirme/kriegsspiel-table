namespace KTable.Core.Model;

sealed class Muster
{
    const int FiledAfter = 64;
    const double Touching = 0.01;

    readonly List<PieceInstance> _pieces;
    Filed? _filed;
    int _asked;
    bool _oneByOne;

    public Muster(List<PieceInstance> pieces) => _pieces = pieces;

    public void Asked()
    {
        if (_filed != null || _oneByOne || ++_asked < FiledAfter) return;
        _filed = Filed.Of(_pieces);
        _oneByOne = _filed == null;
    }

    public void Settle()
    {
        _filed?.WriteTo(_pieces);
        _filed = null;
    }

    public bool Answers(string id, out PieceInstance? found)
    {
        found = _filed?.Find(id);
        return _filed != null;
    }

    public bool Has(string id) => _filed is { } f ? f.Find(id) != null : _pieces.Any(p => p.Id == id);

    public (PieceInstance Piece, int At)? Seek(string id)
    {
        if (_filed is { } f) return f.Seek(id);
        int at = _pieces.FindIndex(p => p.Id == id);
        return at < 0 ? null : (_pieces[at], at);
    }

    public int Near(Vec2 at) => _filed is { } f ? f.Near(at) : _pieces.Count(p => Touches(p, at));

    public void Add(PieceInstance p, int? index)
    {
        if (_filed is { } f) f.Add(p, index);
        else if (index is int i && i >= 0 && i <= _pieces.Count) _pieces.Insert(i, p);
        else _pieces.Add(p);
    }

    public void Take(PieceInstance p, int at)
    {
        if (_filed is { } f) f.Take(p);
        else _pieces.RemoveAt(at);
    }

    public PieceInstance? HolderOf(string child) => _filed is { } f ? f.HolderOf(child) : _pieces.FirstOrDefault(p => p.Attached?.Contains(child) == true);

    public PieceInstance? Unhook(string child, PieceInstance? leaving)
    {
        if (_filed is { } f) return f.Unhook(child, leaving);
        PieceInstance? holder = null;
        foreach (var x in _pieces)
        {
            bool holds = x == leaving ? x.Attached?.Contains(child) == true : x.Attached?.Remove(child) == true;
            if (holds) holder ??= x;
        }
        return holder;
    }

    public void Hold(PieceInstance parent, string child)
    {
        (parent.Attached ??= new()).Add(child);
        _filed?.Held(parent, child);
    }

    public void Unhold(PieceInstance parent, string child)
    {
        parent.Attached!.Remove(child);
        _filed?.Held(parent, child);
    }

    public PieceInstance? ReadyHolderOf(string id) => _filed is { } f ? f.ReadyHolderOf(id) : _pieces.FirstOrDefault(h => Readies(h, id));

    static bool Touches(PieceInstance p, Vec2 at) => (p.Pos - at).Length < Touching;

    static bool Readies(PieceInstance h, string id) => h.ReadyNow?.Id == id && h.Stowed?.Any(s => s.Id == id) != true;

    sealed class Filed
    {
        const int RowHolds = 512;
        const double FarCell = 4611686018427387904d;

        readonly List<List<PieceInstance>> _rows = new();
        readonly Dictionary<string, (PieceInstance Piece, List<PieceInstance> Row)> _byId;
        readonly Dictionary<string, List<PieceInstance>> _holding = new(StringComparer.Ordinal);
        readonly List<PieceInstance> _readying = new();
        Dictionary<(long, long), List<PieceInstance>>? _places;
        bool _changed;

        Filed(int room) => _byId = new(room, StringComparer.Ordinal);

        public static Filed? Of(List<PieceInstance> pieces)
        {
            var filed = new Filed(pieces.Count);
            foreach (var p in pieces)
                if (p?.Id == null || !filed.Enter(p)) return null;
            return filed;
        }

        public void WriteTo(List<PieceInstance> pieces)
        {
            if (!_changed) return;
            pieces.Clear();
            foreach (var row in _rows) pieces.AddRange(row);
        }

        public PieceInstance? Find(string id) => id != null && _byId.TryGetValue(id, out var at) ? at.Piece : null;

        public (PieceInstance Piece, int At)? Seek(string id) => Find(id) is { } p ? (p, Place(p)) : null;

        public int Near(Vec2 at)
        {
            if (Cell(at) is not var (x, z)) return 0;
            _places ??= Placed();
            int near = 0;
            for (long i = x - 1; i <= x + 1; i++)
                for (long j = z - 1; j <= z + 1; j++)
                    if (_places.TryGetValue((i, j), out var there)) near += there.Count(p => Touches(p, at));
            return near;
        }

        public void Add(PieceInstance p, int? index)
        {
            _changed = true;
            if (index is int i && i >= 0 && i < _byId.Count) Insert(p, i);
            else if (!Enter(p)) throw new InvalidOperationException($"two pieces named {p.Id}");
        }

        public void Take(PieceInstance p)
        {
            _changed = true;
            var row = _byId[p.Id].Row;
            row.RemoveAt(PlaceIn(row, p));
            if (row.Count == 0) _rows.Remove(row);
            _byId.Remove(p.Id);
            foreach (var child in p.Attached ?? [])
                if (child != null && _holding.TryGetValue(child, out var holding)) Drop(holding, p, child);
            if (p.ReadyNow != null) _readying.Remove(p);
            if (_places != null && Cell(p.Pos) is { } cell && _places.TryGetValue(cell, out var there)) there.Remove(p);
        }

        public PieceInstance? HolderOf(string child) => child != null && _holding.TryGetValue(child, out var holding) ? First(holding) : null;

        public PieceInstance? Unhook(string child, PieceInstance? leaving)
        {
            if (child == null || !_holding.TryGetValue(child, out var holding)) return null;
            var first = First(holding);
            foreach (var x in holding.ToArray())
            {
                if (x == leaving) continue;
                x.Attached.Remove(child);
                if (!x.Attached.Contains(child)) Drop(holding, x, child);
            }
            return first;
        }

        public void Held(PieceInstance parent, string child)
        {
            if (child == null) return;
            bool holds = parent.Attached?.Contains(child) == true;
            if (!_holding.TryGetValue(child, out var holding))
            {
                if (holds) _holding[child] = new() { parent };
            }
            else if (!holds) Drop(holding, parent, child);
            else if (!holding.Contains(parent)) holding.Add(parent);
        }

        public PieceInstance? ReadyHolderOf(string id) => _readying.Count == 0 ? null : First(_readying.Where(h => Readies(h, id)).ToList());

        void Drop(List<PieceInstance> holding, PieceInstance p, string child)
        {
            holding.Remove(p);
            if (holding.Count == 0) _holding.Remove(child);
        }

        bool Enter(PieceInstance p)
        {
            if (_rows.Count == 0 || _rows[^1].Count >= RowHolds) _rows.Add(new(RowHolds));
            if (!_byId.TryAdd(p.Id, (p, _rows[^1]))) return false;
            _rows[^1].Add(p);
            Note(p);
            return true;
        }

        void Insert(PieceInstance p, int at)
        {
            int r = 0;
            while (at > _rows[r].Count) at -= _rows[r++].Count;
            var row = _rows[r];
            _byId.Add(p.Id, (p, row));
            row.Insert(at, p);
            if (row.Count >= 2 * RowHolds) Split(r);
            Note(p);
        }

        void Split(int r)
        {
            var row = _rows[r];
            var upper = row.GetRange(RowHolds, row.Count - RowHolds);
            row.RemoveRange(RowHolds, row.Count - RowHolds);
            _rows.Insert(r + 1, upper);
            foreach (var p in upper) _byId[p.Id] = (p, upper);
        }

        void Note(PieceInstance p)
        {
            foreach (var child in p.Attached ?? [])
            {
                if (child == null) continue;
                if (!_holding.TryGetValue(child, out var holding)) _holding[child] = holding = new();
                if (holding.Count == 0 || holding[^1] != p) holding.Add(p);
            }
            if (p.ReadyNow != null) _readying.Add(p);
            if (_places != null && Cell(p.Pos) is { } cell) At(_places, cell).Add(p);
        }

        PieceInstance? First(List<PieceInstance> some) => some.Count < 2 ? some.FirstOrDefault() : some.MinBy(Place);

        int Place(PieceInstance p)
        {
            var row = _byId[p.Id].Row;
            int before = 0;
            foreach (var earlier in _rows)
            {
                if (earlier == row) break;
                before += earlier.Count;
            }
            return before + PlaceIn(row, p);
        }

        static int PlaceIn(List<PieceInstance> row, PieceInstance p)
        {
            for (int i = 0; i < row.Count; i++)
                if (row[i] == p) return i;
            return -1;
        }

        Dictionary<(long, long), List<PieceInstance>> Placed()
        {
            var places = new Dictionary<(long, long), List<PieceInstance>>();
            foreach (var row in _rows)
                foreach (var p in row)
                    if (Cell(p.Pos) is { } cell) At(places, cell).Add(p);
            return places;
        }

        static List<PieceInstance> At(Dictionary<(long, long), List<PieceInstance>> places, (long, long) cell) =>
            places.TryGetValue(cell, out var there) ? there : places[cell] = new();

        static (long X, long Z)? Cell(Vec2 at) => double.IsFinite(at.X) && double.IsFinite(at.Z) ? (Whole(at.X), Whole(at.Z)) : null;

        static long Whole(double v) => (long)Math.Clamp(Math.Floor(v), -FarCell, FarCell);
    }
}
