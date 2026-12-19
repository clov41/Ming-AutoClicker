using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ming_AutoClicker.Helpers
{
    /// <summary>
    /// 判断当前输入桌面是否可用。
    /// 锁屏、UAC 提权提示、Ctrl+Alt+Del 会让 Windows 切到安全桌面，
    /// 此时默认桌面上的进程既打不开输入桌面，也无法用 SetCursorPos 定位光标，
    /// 两者都会返回 ERROR_ACCESS_DENIED（5）。
    /// </summary>
    public static class DesktopStateProbe
    {
        private const uint DESKTOP_READOBJECTS = 0x0001;
        private const uint DESKTOP_SWITCHDESKTOP = 0x0100;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr OpenInputDesktop(uint flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint access);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseDesktop(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

        /// <summary>
        /// 能打开输入桌面说明当前就是用户桌面；打不开说明正显示安全桌面。
        /// 非 Windows 环境没有 user32，一律按可用处理，由调用方的重试兜底。
        /// </summary>
        public static bool IsInputDesktopAvailable()
        {
            try
            {
                var handle = OpenInputDesktop(0, false, DESKTOP_READOBJECTS | DESKTOP_SWITCHDESKTOP);
                if (handle == IntPtr.Zero) return false;
                CloseDesktop(handle);
                return true;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                return true;
            }
        }

        /// <summary>前台窗口所属进程名，用来指明是哪个程序挡住了输入。</summary>
        public static string? DescribeForegroundProcess()
        {
            try
            {
                var handle = Win32Api.GetForegroundWindow();
                if (handle == IntPtr.Zero) return null;
                if (GetWindowThreadProcessId(handle, out var processId) == 0 || processId == 0) return null;

                using var process = Process.GetProcessById((int)processId);
                return string.IsNullOrWhiteSpace(process.ProcessName) ? null : process.ProcessName;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
                or ArgumentException or InvalidOperationException or Win32Exception)
            {
                return null;
            }
        }
    }
}
