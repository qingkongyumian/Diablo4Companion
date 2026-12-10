using System;
using System.Collections.Generic;

namespace D4Companion.Helpers
{
    /// <summary>Reuses objects while safely retiring checked-out objects after a reset.</summary>
    public class ObjectPool<T> where T : class
    {
        private readonly object _sync = new();
        private readonly Stack<T> _available = new();
        private readonly Dictionary<T, long> _borrowed = new(ReferenceEqualityComparer.Instance);
        private readonly Func<T> _objectGenerator;
        private long _generation;

        public ObjectPool(Func<T> objectGenerator)
        {
            _objectGenerator = objectGenerator ?? throw new ArgumentNullException(nameof(objectGenerator));
        }

        public T Get()
        {
            lock (_sync)
            {
                var item = _available.Count > 0 ? _available.Pop() : _objectGenerator();
                _borrowed.Add(item, _generation);
                return item;
            }
        }

        public void Return(T item)
        {
            bool dispose;
            lock (_sync)
            {
                if (!_borrowed.Remove(item, out long generation))
                    throw new InvalidOperationException("The object was not borrowed from this pool.");
                dispose = generation != _generation;
                if (!dispose) _available.Push(item);
            }
            if (dispose) (item as IDisposable)?.Dispose();
        }

        public void Clear()
        {
            List<T> retired;
            lock (_sync)
            {
                _generation++;
                retired = new List<T>(_available);
                _available.Clear();
            }
            foreach (var item in retired) (item as IDisposable)?.Dispose();
        }
    }
}
