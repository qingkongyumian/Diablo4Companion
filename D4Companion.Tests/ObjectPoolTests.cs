using D4Companion.Helpers;
using NUnit.Framework;
using System;

namespace D4Companion.Tests;

[TestFixture]
public class ObjectPoolTests
{
    private sealed class Engine : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Test]
    public void ClearRetiresIdleAndBorrowedEnginesWithoutReusingOldLanguage()
    {
        var pool = new ObjectPool<Engine>(() => new Engine());
        var borrowed = pool.Get();
        var idle = pool.Get();
        pool.Return(idle);

        pool.Clear();

        Assert.That(idle.Disposed, Is.True);
        Assert.That(borrowed.Disposed, Is.False, "A running OCR operation still owns this engine.");
        var fresh = pool.Get();
        Assert.That(fresh, Is.Not.SameAs(idle));
        Assert.That(fresh, Is.Not.SameAs(borrowed));
        pool.Return(borrowed);
        Assert.That(borrowed.Disposed, Is.True);
        pool.Return(fresh);
        Assert.That(pool.Get(), Is.SameAs(fresh));
        pool.Return(fresh);
        pool.Clear();
        Assert.That(fresh.Disposed, Is.True);
    }
}
