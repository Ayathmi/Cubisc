using System;
using System.Collections.Generic;

namespace Cubisc.Framework
{
    /// <summary>Exclusive screen navigation. Pass a UGUI page's GameObject.SetActive method.</summary>
    public interface IUIService : IDisposable
    {
        string Active { get; }
        bool IsRegistered(string key);
        IDisposable Register(string key, Action<bool> setVisible);
        void Show(string key);
        void Hide();
    }

    public sealed class UIService : IUIService
    {
        private readonly Dictionary<string, Action<bool>> _pages =
            new Dictionary<string, Action<bool>>(StringComparer.Ordinal);
        private bool _closed;
        private bool _navigating;
        public string Active { get; private set; }
        public bool IsRegistered(string key) => key != null && _pages.ContainsKey(key);

        public IDisposable Register(string key, Action<bool> setVisible)
        {
            CheckReady();
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Page ID required.", nameof(key));
            if (setVisible == null) throw new ArgumentNullException(nameof(setVisible));
            if (IsRegistered(key)) throw new InvalidOperationException($"Page already registered: {key}");
            _navigating = true;
            try { setVisible(false); }
            finally { _navigating = false; }
            _pages.Add(key, setVisible);
            return new Registration(() =>
            {
                if (_closed) return;
                if (Active == key) Hide();
                _pages.Remove(key);
            });
        }

        public void Show(string key)
        {
            CheckReady();
            if (key == null || !_pages.TryGetValue(key, out var enter))
                throw new KeyNotFoundException($"Unknown page: {key}");
            if (Active == key) return;
            _navigating = true;
            try
            {
                string previous = Active;
                if (previous != null) _pages[previous](false);
                Active = key;
                try { enter(true); }
                catch
                {
                    Active = previous;
                    try { enter(false); }
                    finally { if (previous != null) _pages[previous](true); }
                    throw;
                }
            }
            finally { _navigating = false; }
        }

        public void Hide()
        {
            CheckReady();
            if (Active == null) return;
            _navigating = true;
            try
            {
                _pages[Active](false);
                Active = null;
            }
            finally { _navigating = false; }
        }

        private void CheckReady()
        {
            if (_closed) throw new ObjectDisposedException(nameof(UIService));
            if (_navigating) throw new InvalidOperationException("Reentrant UI navigation.");
        }

        public void Dispose()
        {
            if (_closed) return;
            try { Hide(); }
            finally
            {
                _closed = true;
                Active = null;
                _pages.Clear();
            }
        }
    }
}
