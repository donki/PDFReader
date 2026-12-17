namespace PDFReader.Services;

/// <summary>
/// A bounded cache that drops the entry used longest ago when it is full. Not thread safe: the
/// owner holds its own lock.
/// </summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map = [];
    private readonly LinkedList<(TKey Key, TValue Value)> _order = new(); // most recent first

    public LruCache(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        Capacity = capacity;
    }

    public int Capacity { get; }

    public int Count => _map.Count;

    public bool Contains(TKey key) => _map.ContainsKey(key);

    /// <summary>Looks an entry up and marks it as just used.</summary>
    public bool TryGet(TKey key, out TValue value)
    {
        if (_map.TryGetValue(key, out var node))
        {
            Touch(node);
            value = node.Value.Value;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>Marks an entry as just used, if it is there, so it is the last to go.</summary>
    public void Touch(TKey key)
    {
        if (_map.TryGetValue(key, out var node))
            Touch(node);
    }

    /// <summary>Stores an entry as the most recent; returns the keys dropped to make room for it.</summary>
    public List<TKey> Put(TKey key, TValue value)
    {
        if (_map.TryGetValue(key, out var existing))
        {
            _order.Remove(existing);
            _map.Remove(key);
        }

        _map[key] = _order.AddFirst((key, value));

        var dropped = new List<TKey>();
        while (_map.Count > Capacity)
        {
            var oldest = _order.Last!;
            _order.RemoveLast();
            _map.Remove(oldest.Value.Key);
            dropped.Add(oldest.Value.Key);
        }
        return dropped;
    }

    public void Clear()
    {
        _map.Clear();
        _order.Clear();
    }

    private void Touch(LinkedListNode<(TKey Key, TValue Value)> node)
    {
        if (node == _order.First)
            return;

        _order.Remove(node);
        _order.AddFirst(node);
    }
}
