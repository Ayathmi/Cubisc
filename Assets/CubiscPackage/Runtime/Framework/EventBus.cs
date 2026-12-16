using System;
using System.Collections.Generic;

namespace Cubisc.Framework
{
    /// <summary>
    /// Main-thread typed value events. Warmed Publish never boxes payloads, clones a listener
    /// list, allocates an enumerator or invokes an untyped delegate.
    /// </summary>
    public sealed class EventBus : IDisposable
    {
        private readonly Dictionary<Type, IDisposable> _channels = new Dictionary<Type, IDisposable>();
        private bool _closed;

        public IDisposable Subscribe<T>(Action<T> receive) where T : struct
        {
            if (_closed) throw new ObjectDisposedException(nameof(EventBus));
            if (receive == null) throw new ArgumentNullException(nameof(receive));
            if (!_channels.TryGetValue(typeof(T), out var channel))
            {
                channel = new Channel<T>();
                _channels.Add(typeof(T), channel);
            }
            return ((Channel<T>)channel).Add(receive);
        }

        public void Publish<T>(in T message) where T : struct
        {
            if (_closed) throw new ObjectDisposedException(nameof(EventBus));
            if (_channels.TryGetValue(typeof(T), out var channel))
                ((Channel<T>)channel).Publish(in message);
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            foreach (var channel in _channels.Values) channel.Dispose();
            _channels.Clear();
        }

        private sealed class Channel<T> : IDisposable where T : struct
        {
            private sealed class Slot : IDisposable
            {
                private Channel<T> _owner;
                public Action<T> Receive;

                public Slot(Channel<T> owner, Action<T> receive)
                {
                    _owner = owner;
                    Receive = receive;
                }

                public void Dispose()
                {
                    if (_owner == null) return;
                    var owner = _owner;
                    _owner = null;
                    Receive = null;
                    if (owner._depth == 0) owner._listeners.Remove(this);
                    else owner._dirty = true;
                }
            }

            private readonly List<Slot> _listeners = new List<Slot>();
            private int _depth;
            private bool _dirty;

            public IDisposable Add(Action<T> receive)
            {
                var slot = new Slot(this, receive);
                _listeners.Add(slot);
                return slot;
            }

            public void Publish(in T message)
            {
                _depth++;
                try
                {
                    // New subscribers start with the next dispatch. Unsubscription is immediate.
                    int end = _listeners.Count;
                    for (int i = 0; i < end; i++) _listeners[i].Receive?.Invoke(message);
                }
                finally
                {
                    if (--_depth == 0 && _dirty) Compact();
                }
            }

            private void Compact()
            {
                int next = 0;
                for (int i = 0; i < _listeners.Count; i++)
                    if (_listeners[i].Receive != null) _listeners[next++] = _listeners[i];
                _listeners.RemoveRange(next, _listeners.Count - next);
                _dirty = false;
            }

            public void Dispose()
            {
                for (int i = _listeners.Count - 1; i >= 0; i--) _listeners[i].Dispose();
            }
        }
    }
}
