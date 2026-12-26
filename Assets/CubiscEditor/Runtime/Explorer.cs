using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // Use the system Explorer dialog without managed COM activation (including on IL2CPP).
        static class Explorer
        {
            [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,uint flags);
            [DllImport("ole32.dll")] static extern void CoUninitialize();
            [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint context,ref Guid iid,out IntPtr instance);
            [DllImport("user32.dll")] public static extern IntPtr GetActiveWindow();
            [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
            static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
            [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
            static extern int SHParseDisplayName(string name,IntPtr context,out IntPtr pidl,uint mask,IntPtr attributes);
            [DllImport("shell32.dll")] static extern int SHOpenFolderAndSelectItems(IntPtr pidl,uint count,IntPtr children,uint flags);
            [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
            static extern IntPtr ShellExecuteW(IntPtr owner,string op,string file,string args,string dir,int show);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint Release(IntPtr self);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetFlags(IntPtr self,uint flags);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Pass(IntPtr self,IntPtr arg);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Result(IntPtr self,out IntPtr item);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ItemName(IntPtr self,uint form,out IntPtr value);
            static IntPtr Slot(IntPtr obj,int slot)=>Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size);
            static void Free(IntPtr obj)
            {
                if(obj!=IntPtr.Zero)Marshal.GetDelegateForFunctionPointer<Release>(Slot(obj,2))(obj);
            }
            static void Check(int hr){if(hr<0)throw new IOException("Explorer 0x"+hr.ToString("X8"));}
            public static string PickDirectory(string initial,bool verifyOnly=false)
            {
                var cls=new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
                var iid=new Guid("D57C7288-D4AD-4768-BE02-9D969532D960");
                var shellItem=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                IntPtr d=IntPtr.Zero,init=IntPtr.Zero,picked=IntPtr.Zero,path=IntPtr.Zero;
                int com=CoInitializeEx(IntPtr.Zero,2);
                try
                {
                    Check(CoCreateInstance(ref cls,IntPtr.Zero,1,ref iid,out d));
                    // IFileDialog::SetOptions(FOLDERS | FILESYSTEM | PATHMUSTEXIST | NOCHANGEDIR)
                    Check(Marshal.GetDelegateForFunctionPointer<SetFlags>(Slot(d,9))(d,0x868));
                    if(SHCreateItemFromParsingName(initial,IntPtr.Zero,ref shellItem,out init)>=0)
                        Marshal.GetDelegateForFunctionPointer<Pass>(Slot(d,12))(d,init);
                    if(verifyOnly)
                    {
                        if(init==IntPtr.Zero)throw new IOException("Cannot resolve Explorer item");
                        Check(Marshal.GetDelegateForFunctionPointer<ItemName>(Slot(init,5))(init,0x80058000,out path));
                        return Marshal.PtrToStringUni(path);
                    }
                    int hr=Marshal.GetDelegateForFunctionPointer<Pass>(Slot(d,3))(d,GetActiveWindow());
                    if(hr==unchecked((int)0x800704C7))return null;
                    Check(hr);
                    Check(Marshal.GetDelegateForFunctionPointer<Result>(Slot(d,20))(d,out picked));
                    Check(Marshal.GetDelegateForFunctionPointer<ItemName>(Slot(picked,5))(picked,0x80058000,out path));
                    return Marshal.PtrToStringUni(path);
                }
                finally
                {
                    if(path!=IntPtr.Zero)Marshal.FreeCoTaskMem(path);
                    Free(picked);Free(init);Free(d);
                    if(com>=0)CoUninitialize();
                }
            }
            public static void LaunchPlayer(string file, string package)
            {
                // Use the configured binary directly, without a shell command or a file association.
                if (!ValidPlayer(file) || !File.Exists(package)) throw new FileNotFoundException(file);
                string args = "--play \"" + Path.GetFullPath(package) + "\" --test";
                var result = ShellExecuteW(GetActiveWindow(), "open", file, args, Path.GetDirectoryName(file), 1);
                if (result.ToInt64() <= 32)
                    throw new IOException(L("无法运行 Cubisc Player", "Could not start Cubisc Player"));
            }
            public static void Show(string path)
            {
                path=Path.GetFullPath(path);
                bool file=File.Exists(path);
                if(!file&&!Directory.Exists(path))throw new FileNotFoundException(L("找不到文件或目录","Cannot find file or folder"),path);
                if(file)
                {
                    int com=CoInitializeEx(IntPtr.Zero,2);
                    IntPtr item=IntPtr.Zero;
                    try
                    {
                        if(SHParseDisplayName(path,IntPtr.Zero,out item,0,IntPtr.Zero)>=0 &&
                            SHOpenFolderAndSelectItems(item,0,IntPtr.Zero,0)>=0)return;
                    }
                    finally
                    {
                        if(item!=IntPtr.Zero)Marshal.FreeCoTaskMem(item);
                        if(com>=0)CoUninitialize();
                    }
                }
                var result=ShellExecuteW(GetActiveWindow(),"open","explorer.exe",(file?"/select,":"")+"\""+path+"\"",null,1);
                if(result.ToInt64()<=32)throw new IOException(L("无法打开资源管理器","Explorer could not be opened"));
            }
        }
        static void Reveal(string path)=>Explorer.Show(path);
        void PickWorkspace()
        {
            string path=Explorer.PickDirectory(store.Root);
            if(!string.IsNullOrEmpty(path))ChangeWorkspace(path);
        }
    }
}
