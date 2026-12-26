using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Cubisc.Player
{
    // Process a drop on the next Update. Do not create Unity objects inside the Win32 message loop.
    internal static class DesktopFiles
    {
        public static string StartupFile(string[] args)
        {
            int flag = Array.IndexOf(args, "--play");
            if (flag >= 0)
            {
                if (flag + 1 >= args.Length || !Supported(args[flag + 1]))
                    throw new ArgumentException("--play <game.cubisc | game.zip>");
                return Path.GetFullPath(args[flag + 1]);
            }
            return args.Length > 1 && Supported(args[1]) ? Path.GetFullPath(args[1]) : null;
        }

        public static bool Supported(string file) => file != null &&
            (file.EndsWith(".cubisc", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));

        public static string Pending;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr hwnd, bool accept);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint DragQueryFileW(IntPtr drop, uint i, StringBuilder path, uint n);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr Handler(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data);
        [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(IntPtr hwnd, Handler call, UIntPtr id, UIntPtr data);
        [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(IntPtr hwnd, Handler call, UIntPtr id);
        [DllImport("comctl32.dll")] static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        static readonly Handler Callback = OnMessage;
        static readonly UIntPtr HookId = new UIntPtr(0x435542u);
        static IntPtr window;

        [AOT.MonoPInvokeCallback(typeof(Handler))]
        static IntPtr OnMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
        {
            if (msg != 0x233) return DefSubclassProc(hwnd, msg, w, l);
            try
            {
                uint length = DragQueryFileW(w, 0, null, 0);
                if (length > 0 && length < 32768)
                {
                    var path = new StringBuilder((int)length + 1);
                    if (DragQueryFileW(w, 0, path, length + 1) == length) Pending = path.ToString();
                }
            }
            catch (Exception) { Pending = ""; }
            finally { DragFinish(w); }
            return IntPtr.Zero;
        }

        public static bool Listen()
        {
            if (window != IntPtr.Zero) return true;
            IntPtr hwnd = GetActiveWindow();
            if (hwnd == IntPtr.Zero || !SetWindowSubclass(hwnd, Callback, HookId, UIntPtr.Zero)) return false;
            window = hwnd;
            DragAcceptFiles(hwnd, true);
            return true;
        }

        public static void Close()
        {
            if (window == IntPtr.Zero) return;
            DragAcceptFiles(window, false);
            RemoveWindowSubclass(window, Callback, HookId);
            window = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        sealed class Picker
        {
            public int size;
            public IntPtr owner, instance, filter, custom;
            public int maxCustom, index = 1;
            public IntPtr file;
            public int max = 8192;
            public IntPtr name;
            public int nameSize;
            public IntPtr dir, title;
            public int flags = 0x0008180C;
            public short offset, ext;
            public IntPtr defExt, data, hook, template, reserved;
            public int reserved2, ex;
        }
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetOpenFileNameW([In, Out] Picker ofn);

        public static string Pick()
        {
            var p = new Picker { owner = GetActiveWindow() };
            p.size = Marshal.SizeOf(p);
            try
            {
                p.filter = Marshal.StringToHGlobalUni("Cubisc (*.cubisc, *.zip)\0*.cubisc;*.zip\0");
                p.file = Marshal.AllocHGlobal(p.max * 2);
                Marshal.WriteInt16(p.file, 0);
                return GetOpenFileNameW(p) ? Marshal.PtrToStringUni(p.file) : null;
            }
            finally { Marshal.FreeHGlobal(p.file); Marshal.FreeHGlobal(p.filter); }
        }

        // Per-user registration only on an explicit click. Leave OS UserChoice and other defaults alone.
        const string Extension = @"Software\Classes\.cubisc";
        const string Type = "Cubisc.Player.Game";
        const string Key = @"Software\Classes\" + Type;
        static readonly IntPtr User = new IntPtr(unchecked((int)0x80000001));
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHSetValueW(IntPtr key, string path, string name, uint type, string data, uint bytes);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHGetValueW(IntPtr key, string path, string name, out uint type, StringBuilder data, ref uint bytes);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHDeleteValueW(IntPtr key, string path, string name);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int evt, uint flags, IntPtr a, IntPtr b);
        static string Read(string key)
        {
            var result = new StringBuilder(32768);
            uint bytes = (uint)result.Capacity * 2;
            int code = SHGetValueW(User, key, null, out var kind, result, ref bytes);
            return code == 2 || code == 3 ? "" : code == 0 && kind == 1 ? result.ToString() : "?";
        }
        static void Set(string key, string value)
        {
            int error = value == null ? SHDeleteValueW(User, key, null)
                : SHSetValueW(User, key, null, 1, value, (uint)((value.Length + 1) * 2));
            if (error != 0 && !(value == null && error == 2)) throw new IOException("Windows registry · " + error);
        }
        static string Exe => "\"" + Path.GetFullPath(Environment.GetCommandLineArgs()[0]) + "\"";
        static string Command => Exe + " --play \"%1\"";
        const string Open = Key + @"\shell\open\command";
        public static bool Registered => Read(Extension) == Type && Read(Open) == Command;
        public static void Associate()
        {
            if (Registered)
            {
                Set(Extension, null);
                Set(Open, null);
                Set(Key + @"\DefaultIcon", null);
                Set(Key, null);
            }
            else
            {
                string prior = Read(Extension);
                if (prior != "" && prior != Type) throw new IOException("Windows · .cubisc → " + prior);
                Set(Key, "Cubisc Game");
                Set(Key + @"\DefaultIcon", Exe + ",0");
                Set(Open, Command);
                Set(Extension, Type);
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
#else
        public static bool Listen() => false;
        public static void Close() { }
        public static string Pick()
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanelWithFilters("Cubisc", "", new[]{"Cubisc", "cubisc,zip"});
#else
            throw new PlatformNotSupportedException("Use --play <game.cubisc>");
#endif
        }
#endif
    }
}
