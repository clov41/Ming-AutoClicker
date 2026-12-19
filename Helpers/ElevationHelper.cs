using System;
using System.Diagnostics;
using System.Security.Principal;

namespace Ming_AutoClicker.Helpers;

/// <summary>
/// 判断并请求提升运行权限。
/// Windows 的 UIPI 会阻止普通权限进程把鼠标/键盘输入送进更高完整性级别（即以管理员运行）
/// 的窗口，这类目标只能通过以管理员身份重启本程序来操作。
/// </summary>
public static class ElevationHelper
{
    /// <summary>
    /// 提权重启时传给新实例的标记。新实例看到它会等待旧实例释放单实例互斥量后接管，
    /// 而不是弹出“程序已在运行”再退出。
    /// </summary>
    public const string ReplaceArgument = "--replace";

    /// <summary>当前进程是否以管理员身份运行。</summary>
    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 以管理员身份重新启动本程序。成功后调用方应关闭当前实例。
    /// 用户在 UAC 提示里点“否”时会返回 false 并给出原因。
    /// </summary>
    public static bool TryRestartElevated(out string error)
    {
        error = string.Empty;
        try
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                path = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(path))
            {
                error = "The application executable could not be located.";
                return false;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };
            var arguments = Environment.GetCommandLineArgs();
            startInfo.ArgumentList.Add(ReplaceArgument);
            for (var i = 1; i < arguments.Length; i++)
            {
                if (string.Equals(arguments[i], ReplaceArgument, StringComparison.OrdinalIgnoreCase)) continue;
                startInfo.ArgumentList.Add(arguments[i]);
            }

            Process.Start(startInfo);
            return true;
        }
        catch (Exception ex)
        {
            // 用户取消 UAC（Win32Exception 1223）或启动失败，都交给调用方展示。
            error = ex.Message;
            return false;
        }
    }
}
