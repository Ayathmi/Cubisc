using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Cubisc.Framework
{
    /// <summary>Exactly one handler per command type. Commands run on their caller's thread.</summary>
    public sealed class CommandBus : IDisposable
    {
        private readonly Dictionary<Type, Delegate> _handlers = new Dictionary<Type, Delegate>();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private bool _closed;

        public IDisposable Register<T>(Action<T> execute) where T : struct => Add<T>(execute);
        public IDisposable RegisterAsync<T>(Func<T, CancellationToken, UniTask> execute) where T : struct =>
            Add<T>(execute);

        private IDisposable Add<T>(Delegate execute)
        {
            if (_closed) throw new ObjectDisposedException(nameof(CommandBus));
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            if (_handlers.ContainsKey(typeof(T)))
                throw new InvalidOperationException($"Duplicate command handler: {typeof(T)}");
            _handlers.Add(typeof(T), execute);
            return new Registration(() => _handlers.Remove(typeof(T)));
        }

        private Delegate Find<T>()
        {
            if (_closed) throw new ObjectDisposedException(nameof(CommandBus));
            if (_handlers.TryGetValue(typeof(T), out var execute)) return execute;
            throw new InvalidOperationException($"Missing command handler: {typeof(T)}");
        }

        public void Execute<T>(T command) where T : struct
        {
            if (!(Find<T>() is Action<T> execute))
                throw new InvalidOperationException($"Use ExecuteAsync for {typeof(T)}");
            execute(command);
        }

        public async UniTask ExecuteAsync<T>(T command, CancellationToken cancellation = default) where T : struct
        {
            cancellation.ThrowIfCancellationRequested();
            Delegate handler = Find<T>();
            if (handler is Action<T> immediate)
            {
                immediate(command);
                return;
            }

            using var linked = cancellation.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellation, _lifetime.Token)
                : null;
            var token = linked?.Token ?? _lifetime.Token;
            await ((Func<T, CancellationToken, UniTask>)handler)(command, token);
            token.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _handlers.Clear();
            try { _lifetime.Cancel(); }
            finally { _lifetime.Dispose(); }
        }
    }

    internal sealed class Registration : IDisposable
    {
        private Action _remove;
        public Registration(Action remove) => _remove = remove;

        public void Dispose()
        {
            var callback = _remove;
            _remove = null;
            callback?.Invoke();
        }
    }
}
