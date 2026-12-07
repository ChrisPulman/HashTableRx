// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

#if REACTIVE_TESTS
using ImmediateSequencer = System.Reactive.Concurrency.ImmediateScheduler;
#else
using ReactiveUI.Primitives.Concurrency;
#endif
using TUnit.Assertions;
using TUnit.Core;

namespace CP.Collections.Tests;

/// <summary>Verifies cleanup when source disposal invokes user callbacks.</summary>
public class DisposalTests
{
    /// <summary>Unmanaged disposal leaves the managed subscription slot and signal available.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnmanagedDisposalLeavesManagedResourcesAvailable()
    {
        using var table = new DerivedHashTable();
        using var signal = table.ManagedSignal;
        table.Add("A", 1);

        table.DisposeUnmanagedResources();

        var replayed = false;
        using var subscription = table.Source.Subscribe(new TestObserver<(string key, object? value)>(_ => replayed = true));
        await Assert.That(replayed).IsTrue();
        await Assert.That(table.IsDisposed).IsFalse();
    }

    /// <summary>Reentrant disposal leaves the signal alive until source cleanup returns.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task ReentrantDisposalKeepsSignalAliveDuringSourceCleanup()
    {
        var source = new CallbackObservable();
        var table = new HashTable(ImmediateSequencer.Instance, source);
        table.Add("A", 1);
        var replayed = false;
        source.OnDispose = () =>
        {
            table.Dispose();
            using var subscription = table.Source.Subscribe(new TestObserver<(string key, object? value)>(_ => replayed = true));
        };
        table.Dispose();
        await Assert.That(replayed).IsTrue();
        await Assert.That(table.IsDisposed).IsTrue();
        await Assert.That(() => table.Source.Subscribe(new TestObserver<(string key, object? value)>(static _ => { }))).Throws<ObjectDisposedException>();
    }

    /// <summary>Source callback exceptions still release the observable signal.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Test]
    public async Task ThrowingSourceCleanupStillDisposesSignal()
    {
        var source = new CallbackObservable();
        var table = new HashTable(ImmediateSequencer.Instance, source);
        source.OnDispose = static () => throw new InvalidOperationException("Cleanup failed.");
        await Assert.That(table.Dispose).Throws<InvalidOperationException>();
        await Assert.That(table.IsDisposed).IsTrue();
        await Assert.That(() => table.Source.Subscribe(new TestObserver<(string key, object? value)>(static _ => { }))).Throws<ObjectDisposedException>();
        table.Dispose();
    }

    /// <summary>Exposes protected cleanup for the unmanaged disposal test.</summary>
    private sealed class DerivedHashTable() : HashTable(ImmediateSequencer.Instance)
    {
        /// <summary>Gets the signal so the test can release it after checking the unmanaged path.</summary>
        internal IDisposable ManagedSignal => Subject;

        /// <summary>Runs the unmanaged disposal path.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void DisposeUnmanagedResources() => Dispose(disposing: false);
    }

    /// <summary>Supplies a subscription with configurable disposal behavior.</summary>
    private sealed class CallbackObservable : IObservable<(string key, object? value)>, IDisposable
    {
        /// <summary>Gets or sets the action invoked on disposal.</summary>
        internal Action OnDispose { get; set; } = static () => { };

        /// <summary>Provides a callback subscription.</summary>
        /// <param name="observer">The source observer.</param>
        /// <returns>This source's disposal callback.</returns>
        public IDisposable Subscribe(IObserver<(string key, object? value)> observer) => this;

        /// <summary>Invokes source cleanup.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => OnDispose();
    }
}
