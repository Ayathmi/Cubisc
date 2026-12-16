using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Cubisc.Framework.Tests
{
    public static class FrameworkChecks
    {
        private sealed class Counter { public int Value; }
        private sealed class Singleton { public Counter Counter; }
        private readonly struct Tick
        {
            public readonly int Delta;
            public Tick(int delta) { Delta = delta; }
        }

        private sealed class Resource : IDisposable
        {
            public Action Closing;
            public void Dispose() => Closing();
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Cubisc framework test failed: " + detail);
        }

        private static void Expect<T>(Action call) where T : Exception
        {
            try { call(); }
            catch (T) { return; }
            throw new InvalidOperationException("Missing " + typeof(T).Name);
        }

        public static string Run()
        {
            Services();
            Dispatch();
            Navigation();
            Mvc();
            long bytes = Measure();
            return $"Cubisc MVC PASS | IoC, disposal, navigation, typed dispatch, commands, UniTask, cancellation. 100000 publishes, 2 listeners: {bytes} bytes.";
        }

        private static void Services()
        {
            var trace = new List<int>();
            using var root = CubiscApp.Create();
            root.RegisterScoped(_ => new Counter());
            root.RegisterSingleton(s => new Singleton { Counter = s.Resolve<Counter>() });
            root.RegisterTransient(_ => new Resource { Closing = () => trace.Add(2) });
            root.RegisterInstance(new ResourceProxy { Value = 9 });
            var first = root.CreateScope();
            first.RegisterInstance(new ResourceProxy { Value = 7 });
            var second = root.CreateScope();
            Require(first.Resolve<ResourceProxy>().Value == 7 && second.Resolve<ResourceProxy>().Value == 9, "override");
            Require(first.Resolve<Counter>() == first.Resolve<Counter>(), "scoped reuse");
            Require(first.Resolve<Counter>() != second.Resolve<Counter>(), "scoped isolation");
            Require(first.Resolve<Singleton>().Counter == root.Resolve<Counter>(), "singleton factory ownership");
            Require(first.Resolve<Singleton>() == second.Resolve<Singleton>(), "singleton reuse");
            Require(first.Resolve<Resource>() != first.Resolve<Resource>(), "transient");
            Expect<InvalidOperationException>(() => first.RegisterInstance(new ResourceProxy()));
            second.RegisterScoped(s => s.Resolve<Resource>());
            Expect<InvalidOperationException>(() => second.Resolve<Resource>());
            first.Own(new Resource { Closing = () => trace.Add(1) });
            root.Own(new Resource { Closing = () => trace.Add(3) });
            root.Dispose();
            Require(first.LifetimeToken.IsCancellationRequested && second.IsDisposed, "child cancellation");
            Require(string.Join("", trace) == "1223", "reverse disposal");
            Expect<ObjectDisposedException>(() => first.Resolve<Counter>());
        }

        private sealed class ResourceProxy { public int Value; }

        private static void Dispatch()
        {
            using var bus = new EventBus();
            var trace = new List<int>();
            IDisposable later = null;
            var initial = bus.Subscribe<int>(v =>
            {
                trace.Add(v);
                if (v != 1) return;
                later.Dispose();
                bus.Subscribe<int>(delta => trace.Add(delta * 3));
                bus.Publish(2);
            });
            later = bus.Subscribe<int>(_ => trace.Add(-1));
            bus.Publish(1);
            initial.Dispose();
            bus.Publish(3);
            Require(string.Join("", trace) == "1269", "nested dispatch or unsubscribe");
            IDisposable throws = null;
            throws = bus.Subscribe<Tick>(_ =>
            {
                throws.Dispose();
                throw new FormatException();
            });
            Expect<FormatException>(() => bus.Publish(default(Tick)));
            bus.Publish(default(Tick));
            bus.Subscribe<byte>(_ => bus.Dispose());
            bus.Subscribe<byte>(_ => throw new InvalidOperationException("stale subscriber"));
            bus.Publish((byte)0);
            Expect<ObjectDisposedException>(() => bus.Publish(1));
        }

        private static void Navigation()
        {
            using var scope = CubiscApp.Create();
            var ui = scope.Resolve<IUIService>();
            bool home = true, workspace = true;
            ui.Register("home", show => home = show);
            var editor = ui.Register("editor", show => workspace = show);
            ui.Register("bad", visible => { if (visible) throw new FormatException(); });
            Require(!home && !workspace, "initial UI visibility");
            ui.Show("home");
            Expect<KeyNotFoundException>(() => ui.Show("missing"));
            Expect<FormatException>(() => ui.Show("bad"));
            Require(home && !workspace && ui.Active == "home", "screen rollback");
            ui.Show("editor");
            Require(!home && workspace, "screen switch");
            editor.Dispose();
            Require(ui.Active == null && !workspace && !ui.IsRegistered("editor"), "screen detach");
        }

        private static void Mvc()
        {
            using var app = CubiscApp.Create();
            var model = new Counter();
            app.RegisterInstance(model);
            int visible = -1;
            var presenter = app.Bind<Counter>(m => visible = m.Value);
            Require(visible == 0, "initial render");
            presenter.OnCommand<int>(delta => model.Value += delta);
            presenter.OnEvent<Tick>(tick => model.Value += tick.Delta);
            presenter.OnCommandAsync<Tick>((tick, token) =>
            {
                Require(token.CanBeCanceled, "missing cancellation token");
                model.Value += tick.Delta;
                return UniTask.CompletedTask;
            });
            var commands = app.Resolve<CommandBus>();
            commands.Execute(3);
            presenter.Events.Publish(new Tick(5));
            Require(visible == 8, "command + event");
            Expect<InvalidOperationException>(() => commands.Execute(new Tick(7)));
            Expect<InvalidOperationException>(() => commands.Register<Tick>(_ => { }));
            commands.ExecuteAsync(new Tick(2)).GetAwaiter().GetResult();
            Require(visible == 10, "async render");
            Expect<OperationCanceledException>(() =>
                commands.ExecuteAsync(new Tick(9), new CancellationToken(true)).GetAwaiter().GetResult());
            Require(visible == 10, "cancelled command");

            // No timer or Player loop is needed: manually release a suspended UniTask.
            var completion = new UniTaskCompletionSource();
            CancellationToken received = default;
            presenter.OnCommandAsync<long>((_, token) =>
            {
                received = token;
                return completion.Task;
            });
            var pending = commands.ExecuteAsync(0L);
            Require(pending.Status == UniTaskStatus.Pending, "command did not suspend");
            presenter.Dispose();
            Require(received.IsCancellationRequested, "in-flight command survived teardown");
            completion.TrySetResult();
            Require(pending.Status == UniTaskStatus.Canceled, "late command refreshed disposed view");
            Expect<OperationCanceledException>(() => pending.GetAwaiter().GetResult());
            presenter.Events.Publish(new Tick(11));
            Require(model.Value == 10, "released subscriptions");
            Expect<InvalidOperationException>(() => commands.Execute(4));
        }

        private static long Measure()
        {
            using var bus = new EventBus();
            int observed = 0;
            bus.Subscribe<Tick>(evt => observed += evt.Delta);
            bus.Subscribe<Tick>(evt => observed += evt.Delta * 2);
            var value = new Tick(1);
            for (int i = 0; i < 100000; i++) bus.Publish(in value);
            observed = 0;
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100000; i++) bus.Publish(in value);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(observed == 300000, "listener count");
            Require(bytes == 0, $"warm Publish allocated {bytes} bytes");
            return bytes;
        }
    }
}
