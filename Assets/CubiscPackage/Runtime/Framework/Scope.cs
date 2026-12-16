using System;
using System.Collections.Generic;
using System.Threading;

namespace Cubisc.Framework
{
    /// <summary>Single-threaded IoC container. Factories are explicit and AOT-safe.</summary>
    public sealed class Scope : IDisposable
    {
        private enum Lifetime { Singleton, Scoped, Transient }

        private sealed class Binding
        {
            public Scope Owner;
            public Lifetime Lifetime;
            public Func<Scope, object> Factory;
            public bool Own;
        }

        private readonly Scope _parent;
        private readonly List<Scope> _children = new List<Scope>();
        private readonly Dictionary<Type, Binding> _bindings = new Dictionary<Type, Binding>();
        private readonly Dictionary<Binding, object> _cache = new Dictionary<Binding, object>();
        private readonly HashSet<Binding> _constructing = new HashSet<Binding>();
        private readonly List<IDisposable> _owned = new List<IDisposable>();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        public CancellationToken LifetimeToken { get; }
        public bool IsDisposed { get; private set; }

        public Scope() : this(null) { }

        private Scope(Scope parent)
        {
            _parent = parent;
            LifetimeToken = _lifetime.Token;
            parent?._children.Add(this);
        }

        public Scope CreateScope()
        {
            CheckActive();
            return new Scope(this);
        }

        /// <summary>External objects stay caller-owned unless ownership is explicitly transferred.</summary>
        public Scope RegisterInstance<T>(T instance, bool own = false) where T : class
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            Register<T>(_ => instance, Lifetime.Singleton, false);
            if (own && instance is IDisposable resource) Own(resource);
            return this;
        }

        public Scope RegisterSingleton<T>(Func<Scope, T> factory) where T : class =>
            Register(factory, Lifetime.Singleton);

        public Scope RegisterScoped<T>(Func<Scope, T> factory) where T : class =>
            Register(factory, Lifetime.Scoped);

        public Scope RegisterTransient<T>(Func<Scope, T> factory) where T : class =>
            Register(factory, Lifetime.Transient);

        private Scope Register<T>(Func<Scope, T> factory, Lifetime lifetime, bool own = true) where T : class
        {
            CheckActive();
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (_bindings.ContainsKey(typeof(T)))
                throw new InvalidOperationException($"Duplicate service in scope: {typeof(T)}");
            _bindings.Add(typeof(T), new Binding { Owner = this, Factory = factory, Lifetime = lifetime, Own = own });
            return this;
        }

        public T Resolve<T>() where T : class
        {
            CheckActive();
            for (Scope current = this; current != null; current = current._parent)
            {
                if (!current._bindings.TryGetValue(typeof(T), out var entry)) continue;
                // A singleton must never resolve a dependency through a shorter-lived child scope.
                var owner = entry.Lifetime == Lifetime.Singleton ? entry.Owner : this;
                return owner.Materialize<T>(entry);
            }
            throw new InvalidOperationException($"Missing service: {typeof(T)}");
        }

        private T Materialize<T>(Binding entry) where T : class
        {
            CheckActive();
            if (_cache.TryGetValue(entry, out object cached)) return (T)cached;
            if (!_constructing.Add(entry)) throw new InvalidOperationException($"Circular dependency: {typeof(T)}");
            try
            {
                var value = (T)entry.Factory(this) ??
                    throw new InvalidOperationException($"Null service: {typeof(T)}");
                if (entry.Own && value is IDisposable disposable) Own(disposable);
                if (entry.Lifetime != Lifetime.Transient) _cache.Add(entry, value);
                return value;
            }
            finally { _constructing.Remove(entry); }
        }

        public T Own<T>(T resource) where T : class, IDisposable
        {
            CheckActive();
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            for (int i = 0; i < _owned.Count; i++)
                if (ReferenceEquals(resource, _owned[i])) return resource;
            _owned.Add(resource);
            return resource;
        }

        private void CheckActive()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Scope));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            _parent?._children.Remove(this);
            List<Exception> errors = null;
            try { _lifetime.Cancel(); }
            catch (Exception e) { (errors ??= new List<Exception>()).Add(e); }
            while (_children.Count != 0)
                Release(_children[_children.Count - 1], ref errors);
            for (int i = _owned.Count - 1; i >= 0; i--) Release(_owned[i], ref errors);
            _owned.Clear();
            _cache.Clear();
            _bindings.Clear();
            _lifetime.Dispose();
            if (errors != null) throw new AggregateException(errors);
        }

        private static void Release(IDisposable resource, ref List<Exception> errors)
        {
            try { resource.Dispose(); }
            catch (Exception e) { (errors ??= new List<Exception>()).Add(e); }
        }
    }
}
