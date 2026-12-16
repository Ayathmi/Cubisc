using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Cubisc.Framework
{
    public static class CubiscApp
    {
        /// <summary>Each child scope has its own presentation, events and command handlers.</summary>
        public static Scope Create() => new Scope()
            .RegisterScoped(_ => new EventBus())
            .RegisterScoped(_ => new CommandBus())
            .RegisterScoped<IUIService>(_ => new UIService());

        public static Controller<TModel> Bind<TModel>(this Scope scope, Action<TModel> render) where TModel : class
        {
            if (render == null) throw new ArgumentNullException(nameof(render));
            var controller = new Controller<TModel>(scope, render);
            controller.Refresh();
            return scope.Own(controller);
        }

        public static Controller<TModel> Bind<TModel>(this Scope scope, IView<TModel> view) where TModel : class
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            return scope.Bind<TModel>(view.Render);
        }
    }

    public interface IView<in TModel>
    {
        void Render(TModel model);
    }

    /// <summary>Routes value commands and notifications into a bound model/view pair.</summary>
    public sealed class Controller<TModel> : IDisposable where TModel : class
    {
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private Action<TModel> _render;
        public TModel Model { get; }
        public EventBus Events { get; }
        public CommandBus Commands { get; }
        public IUIService UI { get; }

        internal Controller(Scope scope, Action<TModel> render)
        {
            Model = scope.Resolve<TModel>();
            Events = scope.Resolve<EventBus>();
            Commands = scope.Resolve<CommandBus>();
            UI = scope.Resolve<IUIService>();
            _render = render;
        }

        public void Refresh() => _render?.Invoke(Model);

        public void OnCommand<T>(Action<T> execute) where T : struct
        {
            Check(execute);
            _subscriptions.Add(Commands.Register<T>(cmd =>
            {
                execute(cmd);
                Refresh();
            }));
        }

        public void OnCommandAsync<T>(Func<T, CancellationToken, UniTask> execute) where T : struct
        {
            Check(execute);
            _subscriptions.Add(Commands.RegisterAsync<T>(async (cmd, cancellation) =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _lifetime.Token);
                await execute(cmd, linked.Token);
                linked.Token.ThrowIfCancellationRequested();
                Refresh();
            }));
        }

        public void OnEvent<T>(Action<T> receive) where T : struct
        {
            Check(receive);
            _subscriptions.Add(Events.Subscribe<T>(evt =>
            {
                receive(evt);
                Refresh();
            }));
        }

        private void Check(Delegate handler)
        {
            if (_render == null) throw new ObjectDisposedException(nameof(Controller<TModel>));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
        }

        public void Dispose()
        {
            if (_render == null) return;
            _render = null;
            for (int i = _subscriptions.Count - 1; i >= 0; i--) _subscriptions[i].Dispose();
            _subscriptions.Clear();
            try { _lifetime.Cancel(); }
            finally { _lifetime.Dispose(); }
        }
    }
}
